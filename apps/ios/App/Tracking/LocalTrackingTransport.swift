import Darwin
import Foundation
import InosenseCore
import UIKit

// MARK: - Dışarıdan alınan kontrol komutları
enum ControlCommand { case startGame }

enum ControlAckReason: String, Encodable {
    case accepted
    case invalidPhase
}

final class Streamer: @unchecked Sendable {

    private let server: WebSocketServer
    private let processingQueue: DispatchQueue

    // State — yalnızca processingQueue üzerinde erişilir
    private var streamId: String = UUID().uuidString
    private var sequence: Int = 0
    private var clientConnected: Bool = false
    private var inTrackingLostState: Bool = false
    private var trackingLostTimer: DispatchSourceTimer?
    private var isSending: Bool = false
    private var pendingOutbound: OutboundTrackingFrame?
    private var pendingTrackingLost: Bool = false

    // Hello el sıkışması için state
    private var connectionTokenVerifier: String? = nil
    private var expectedSessionId:       String? = nil
    private var waitingForHello:         Bool    = false
    private var helloTimeout:            DispatchSourceTimer? = nil

    // Kontrol mesajı callback — processingQueue üzerinde çağrılır
    var onControlCommand: ((ControlCommand) -> Void)? = nil

    init(server: WebSocketServer, processingQueue: DispatchQueue) {
        self.server = server
        self.processingQueue = processingQueue
    }

    // MARK: - Public

    func prepareStart(sessionId: String?, connectionTokenVerifier: String?) {
        dispatchPrecondition(condition: .onQueue(processingQueue))
        streamId = UUID().uuidString
        sequence = 0
        self.expectedSessionId = sessionId
        self.connectionTokenVerifier = connectionTokenVerifier
    }

    func startServer() async throws -> UInt16 {
        await server.configure(
            onConnect: { [weak self] in await self?.handleConnect() },
            onMessage: { [weak self] data in
                self?.processingQueue.async { [weak self] in self?.handleIncomingMessage(data) }
            },
            onDisconnect: { [weak self] in
                self?.processingQueue.async { [weak self] in self?.handleDisconnect() }
            }
        )
        return try await server.start()
    }

    func sendControlAck(command: String, accepted: Bool, reason: ControlAckReason) {
        guard clientConnected else { return }
        let msg = ControlAckMsg(command: command, accepted: accepted, reason: reason)
        guard let data = (try? JSONEncoder().encode(msg)) else {
            assertionFailure("JSON encode hatası [ControlAckMsg]")
            return
        }
        let task = Task { [weak self] in
            guard let self else { return }
            try? await self.server.send(data)
        }
        _ = task
    }

    // processingQueue üzerinde çağrılır; TrackingProcessor'dan gelen birleşik frame
    func onOutboundFrame(_ frame: OutboundTrackingFrame) {
        guard clientConnected else { return }

        if frame.leftHand != nil || frame.rightHand != nil {
            trackingLostTimer?.cancel()
            trackingLostTimer = nil
            inTrackingLostState = false
            pendingOutbound = frame
            if !isSending { drainPending() }
        } else if !inTrackingLostState && trackingLostTimer == nil {
            let timer = DispatchSource.makeTimerSource(queue: processingQueue)
            // Kısa MediaPipe boşluklarında el ekrandan kaybolmasın.
            timer.schedule(deadline: .now() + .milliseconds(300))
            timer.setEventHandler { [weak self] in
                guard let self else { return }
                self.trackingLostTimer = nil
                self.inTrackingLostState = true
                self.pendingOutbound = nil
                self.pendingTrackingLost = true
                if !self.isSending { self.drainPending() }
            }
            timer.resume()
            trackingLostTimer = timer
        }
    }

    func stop() {
        helloTimeout?.cancel()
        helloTimeout = nil
        waitingForHello = false
        trackingLostTimer?.cancel()
        trackingLostTimer = nil
        clientConnected = false
        inTrackingLostState = false
        pendingOutbound = nil
        pendingTrackingLost = false
        isSending = false
    }

    // MARK: - Private: bağlantı

    private func handleConnect() async {
        let rawOrientation = await MainActor.run { UIDevice.current.orientation }
        let imageOrientation = orientationString(rawOrientation)
        processingQueue.async { [weak self] in
            guard let self else { return }
            if self.connectionTokenVerifier != nil {
                self.sequence = 0
                self.waitingForHello = true
                self.startHelloTimeout()
            } else {
                self.sendStreamStartMsg(imageOrientation: imageOrientation)
            }
        }
    }

    private func handleDisconnect() {
        helloTimeout?.cancel()
        helloTimeout = nil
        waitingForHello = false
        trackingLostTimer?.cancel()
        trackingLostTimer = nil
        clientConnected = false
        inTrackingLostState = false
        pendingOutbound = nil
        pendingTrackingLost = false
        isSending = false
    }

    // MARK: - Private: hello el sıkışması

    private func startHelloTimeout() {
        let timer = DispatchSource.makeTimerSource(queue: processingQueue)
        timer.schedule(deadline: .now() + 5.0)
        timer.setEventHandler { [weak self] in
            guard let self, waitingForHello else { return }
            waitingForHello = false
            helloTimeout = nil
            Task { [weak self] in await self?.server.closeActiveConnection() }
        }
        timer.resume()
        helloTimeout = timer
    }

    private func handleIncomingMessage(_ data: Data) {
        if !waitingForHello && clientConnected {
            struct ControlMsg: Decodable {
                let type: String
                let command: String?
            }
            if let msg = try? JSONDecoder().decode(ControlMsg.self, from: data),
               msg.type == "control" {
                guard let cmdStr = msg.command,
                      let cmd = parseControlCommand(cmdStr) else { return }
                onControlCommand?(cmd)
            }
            return
        }

        guard waitingForHello else { return }

        struct HelloMsg: Decodable {
            let type: String
            let protocolVersion: Int
            let sessionId: String
            let token: String
        }

        func reject() {
            waitingForHello = false
            helloTimeout?.cancel(); helloTimeout = nil
            Task { [weak self] in await self?.server.closeActiveConnection() }
        }

        guard let msg = try? JSONDecoder().decode(HelloMsg.self, from: data),
              msg.type == "hello",
              msg.protocolVersion == TrackingProtocol.protocolVersion,
              msg.sessionId == expectedSessionId,
              msg.token.hasPrefix("ct1_"),
              let verifier = connectionTokenVerifier,
              timingSafeStringEqual(computeConnectionVerifier(for: msg.token), verifier)
        else { reject(); return }

        waitingForHello = false
        helloTimeout?.cancel(); helloTimeout = nil

        let sid = expectedSessionId ?? ""
        struct HelloAckMsg: Encodable {
            let type = "hello_ack"
            let protocolVersion = TrackingProtocol.protocolVersion
            let sessionId: String
        }
        guard let ackData = try? JSONEncoder().encode(HelloAckMsg(sessionId: sid)) else { return }

        isSending = true
        Task { [weak self] in
            guard let self else { return }
            try? await server.send(ackData)
            let rawOrientation = await MainActor.run { UIDevice.current.orientation }
            let imageOrientation = orientationString(rawOrientation)
            processingQueue.async { self.sendStreamStartMsg(imageOrientation: imageOrientation) }
        }
    }

    // MARK: - Private: stream start

    private func sendStreamStartMsg(imageOrientation: String) {
        let msg = StreamStartMsg(
            streamId: streamId,
            nextSequence: sequence,
            imageOrientation: imageOrientation
        )
        guard let data = try? JSONEncoder().encode(msg) else { return }
        isSending = true
        Task { [weak self] in
            guard let self else { return }
            do {
                try await self.server.send(data)
                self.processingQueue.async { [weak self] in
                    guard let self else { return }
                    self.clientConnected = true
                    self.isSending = false
                    self.drainPending()
                }
            } catch {
                self.processingQueue.async { [weak self] in self?.isSending = false }
            }
        }
    }

    // MARK: - Private: gönderme kuyruğu

    private func drainPending() {
        if pendingTrackingLost {
            pendingTrackingLost = false
            isSending = true
            let seq = sequence; sequence += 1
            let msg = TrackingLostMsg(streamId: streamId, sequence: seq, timestamp: nowMs())
            guard let data = (try? JSONEncoder().encode(msg)) else {
                assertionFailure("JSON encode hatası [TrackingLostMsg]")
                isSending = false
                return
            }
            Task { [weak self] in
                guard let self else { return }
                try? await self.server.send(data)
                self.processingQueue.async { [weak self] in self?.drainPending() }
            }
        } else if let frame = pendingOutbound {
            pendingOutbound = nil
            isSending = true
            let seq = sequence; sequence += 1
            guard let data = MediapipeMsgV2.encode(
                frame: frame, streamId: streamId, sequence: seq
            ) else {
                assertionFailure("JSON encode hatası [MediapipeMsgV2]")
                isSending = false
                return
            }
            Task { [weak self] in
                guard let self else { return }
                try? await self.server.send(data)
                self.processingQueue.async { [weak self] in self?.drainPending() }
            }
        } else {
            isSending = false
        }
    }

    private func nowMs() -> Int {
        Int(clock_gettime_nsec_np(CLOCK_MONOTONIC_RAW) / 1_000_000)
    }

    private func orientationString(_ o: UIDeviceOrientation) -> String {
        switch o {
        case .portrait: return "portrait"
        case .portraitUpsideDown: return "portrait_upside_down"
        case .landscapeLeft: return "landscape_left"
        case .landscapeRight: return "landscape_right"
        default: return "portrait"
        }
    }
}

private func parseControlCommand(_ s: String) -> ControlCommand? {
    switch s {
    case "startGame": return .startGame
    default:          return nil
    }
}
