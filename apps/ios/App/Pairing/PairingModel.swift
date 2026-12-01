import AVFoundation
import Foundation
import InosenseCore
import SwiftUI

// PAIRING_API_BASE_URL değeri SessionCoordinator.swift'teki AppConfig tarafından okunur.

@MainActor
final class PairingModel: ObservableObject {
    @Published var isSessionRunning = false
    @Published var statusMessage: String?
    @Published var isStatusError = false
    @Published var isShowingQRScanner = false
    @Published var selectedCamera: AVCaptureDevice.Position = .back {
        didSet {
            let p = processor
            processingQueue.async { p?.reset() }
        }
    }
    @Published var cameraPermission: AVAuthorizationStatus = .notDetermined

    // Depolanan özellikler — SessionCoordinator.swift extension'ından erişilebildiği için
    // internal (private değil)
    let processingQueue = DispatchQueue(
        label: "inosense.handtracking",
        qos: .userInteractive
    )
    let camera: Camera
    let service: HandTracker
    var wsServer: WebSocketServer?
    var streamer: Streamer?
    var wsServerInitError: Error?

    var pendingPairingInfo: QRParser.PairingInfo?
    var sessionId: String?
    var phoneAccessToken: String?
    var connectionTokenVerifier: String?
    var pairingClient: PairingClient?
    var sheetDismissed = false
    var scannerStopped = false
    var stoppedByBackground = false

    var processor: TrackingProcessor?
    var sessionGeneration: Int = 0
    var sessionTask: Task<Void, Never>?

    init() {
        let q = processingQueue
        camera = Camera(processingQueue: q)
        service = HandTracker(processingQueue: q)
        do {
            let srv = try WebSocketServer()
            wsServer = srv
            streamer = Streamer(server: srv, processingQueue: q)
        } catch {
            wsServerInitError = error
        }
    }

    // MARK: - Kamera izni

    func checkCameraPermission() {
        let status = AVCaptureDevice.authorizationStatus(for: .video)
        switch status {
        case .authorized:
            cameraPermission = .authorized
        case .notDetermined:
            AVCaptureDevice.requestAccess(for: .video) { [weak self] granted in
                Task { @MainActor [weak self] in
                    self?.cameraPermission = granted ? .authorized : .denied
                }
            }
        default:
            cameraPermission = .denied
        }
    }

    // MARK: - QR ile Bağlan

    func openQRScanner() {
        guard AppConfig.pairingAPIBaseURL != nil else {
            statusMessage = "Pairing API adresi yapılandırılmamış."
            isStatusError = true
            return
        }
        pendingPairingInfo = nil
        sheetDismissed = false
        scannerStopped = false
        isStatusError = false
        statusMessage = nil
        isShowingQRScanner = true
    }

    func handleQRCapture(_ urlString: String) {
        switch Result(catching: { try QRParser.parse(urlString) }) {
        case .success(let info):
            pendingPairingInfo = info
        case .failure:
            pendingPairingInfo = nil
            statusMessage = "Geçersiz QR kodu."
            isStatusError = true
        }
        isShowingQRScanner = false
    }

    func onSheetDismissed() {
        sheetDismissed = true
        maybeStart()
    }

    func onScannerStopped() {
        scannerStopped = true
        maybeStart()
    }
}
