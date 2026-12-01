import Foundation
import InosenseCore

// Hand frame'lerini gecikmeden yayınlar (hand-only, Spec-011).
// Bu katman gesture/angle/kinematic hesap yapmaz.
final class TrackingProcessor: @unchecked Sendable {
    private let queue: DispatchQueue
    private weak var streamer: Streamer?

    private var currentPhase: PairingPhase = .awaitingGameStart

    init(queue: DispatchQueue) { self.queue = queue }

    func start(streamer: Streamer) {
        dispatchPrecondition(condition: .onQueue(queue))
        self.streamer = streamer
    }

    func reset() {
        dispatchPrecondition(condition: .onQueue(queue))
        currentPhase = .awaitingGameStart
    }

    func handleFrame(_ frame: HandFrame) {
        dispatchPrecondition(condition: .onQueue(queue))
        publish(frame)
    }

    func handleControlCommand(_ command: ControlCommand) {
        dispatchPrecondition(condition: .onQueue(queue))
        guard let streamer else { return }
        switch command {
        case .startGame:
            guard currentPhase == .awaitingGameStart else {
                streamer.sendControlAck(command: "startGame", accepted: false, reason: .invalidPhase)
                return
            }
            currentPhase = .trackingActive
            streamer.sendControlAck(command: "startGame", accepted: true, reason: .accepted)
        }
    }

    private func publish(_ frame: HandFrame) {
        let outbound = OutboundTrackingFrame(
            leftHand: frame.left,
            rightHand: frame.right,
            timestampMs: frame.timestampMs,
            imageAspect: frame.imageAspect
        )
        streamer?.onOutboundFrame(outbound)
    }
}

enum PairingPhase: Equatable {
    case awaitingGameStart
    case trackingActive
}
