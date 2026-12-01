@preconcurrency import AVFoundation
import SwiftUI

struct QRScanner: UIViewRepresentable {
    let onCapture: (String) -> Void
    let onError: (ScannerError) -> Void
    var onStopped: (@MainActor @Sendable () -> Void)? = nil  // stopRunning tamamlandığında main actor'da çağrılır

    enum ScannerError {
        case cameraAccessDenied  // izin reddedildi veya kısıtlandı
        case cameraUnavailable   // cihaz, input veya output kurulamadı
    }

    func makeCoordinator() -> Coordinator { Coordinator(onCapture: onCapture, onStopped: onStopped) }

    func makeUIView(context: Context) -> CameraPreview {
        let view = CameraPreview()
        view.configure(delegate: context.coordinator, onError: onError)
        context.coordinator.cameraPreview = view
        return view
    }

    func updateUIView(_ uiView: CameraPreview, context: Context) {}

    static func dismantleUIView(_ uiView: CameraPreview, coordinator: Coordinator) {
        uiView.stop()
    }

    // MARK: -

    /// @MainActor + @preconcurrency: delegate queue .main olduğundan çağrılar
    /// zaten main thread'de gelir; Swift 6 bu köprüye güvenir.
    @MainActor
    final class Coordinator: NSObject, @preconcurrency AVCaptureMetadataOutputObjectsDelegate {
        private let onCapture: (String) -> Void
        private let onStopped: (@MainActor @Sendable () -> Void)?
        private var didCapture = false
        weak var cameraPreview: CameraPreview?

        init(onCapture: @escaping (String) -> Void,
             onStopped: (@MainActor @Sendable () -> Void)? = nil) {
            self.onCapture = onCapture
            self.onStopped = onStopped
        }

        func metadataOutput(_ output: AVCaptureMetadataOutput,
                            didOutput metadataObjects: [AVMetadataObject],
                            from connection: AVCaptureConnection) {
            guard !didCapture,
                  let obj = metadataObjects.first as? AVMetadataMachineReadableCodeObject,
                  let value = obj.stringValue else { return }
            didCapture = true
            cameraPreview?.stop(completion: onStopped)
            onCapture(value)
        }
    }
}

// MARK: -

final class CameraPreview: UIView {
    private let session = AVCaptureSession()
    private var previewLayer: AVCaptureVideoPreviewLayer?

    /// AVFoundation requestAccess callback'i @Sendable sınırını aştığından
    /// closure nonisolated(unsafe) olarak saklanır; yalnız main thread'den çağrılır.
    nonisolated(unsafe) private var storedOnError: ((QRScanner.ScannerError) -> Void)?

    override func layoutSubviews() {
        super.layoutSubviews()
        previewLayer?.frame = bounds
    }

    func configure(delegate: AVCaptureMetadataOutputObjectsDelegate,
                   onError: @escaping (QRScanner.ScannerError) -> Void) {
        storedOnError = onError
        switch AVCaptureDevice.authorizationStatus(for: .video) {
        case .authorized:
            setup(delegate: delegate)
        case .notDetermined:
            AVCaptureDevice.requestAccess(for: .video) { [weak self] granted in
                DispatchQueue.main.async {
                    if granted {
                        self?.setup(delegate: delegate)
                    } else {
                        self?.storedOnError?(.cameraAccessDenied)
                    }
                }
            }
        case .denied, .restricted:
            onError(.cameraAccessDenied)
        @unknown default:
            onError(.cameraUnavailable)
        }
    }

    func stop(completion: (@MainActor @Sendable () -> Void)? = nil) {
        DispatchQueue.global(qos: .userInitiated).async { [session] in
            session.stopRunning()
            if let completion {
                Task { @MainActor in completion() }
            }
        }
    }

    // MARK: -

    private func setup(delegate: AVCaptureMetadataOutputObjectsDelegate) {
        guard let device = AVCaptureDevice.default(for: .video) else {
            storedOnError?(.cameraUnavailable)
            return
        }
        guard let input = try? AVCaptureDeviceInput(device: device),
              session.canAddInput(input) else {
            storedOnError?(.cameraUnavailable)
            return
        }
        session.addInput(input)

        let output = AVCaptureMetadataOutput()
        guard session.canAddOutput(output) else {
            storedOnError?(.cameraUnavailable)
            return
        }
        session.addOutput(output)
        output.setMetadataObjectsDelegate(delegate, queue: .main)
        output.metadataObjectTypes = [.qr]

        let layer = AVCaptureVideoPreviewLayer(session: session)
        layer.videoGravity = .resizeAspectFill
        self.layer.addSublayer(layer)
        previewLayer = layer

        DispatchQueue.global(qos: .userInitiated).async { [session] in
            session.startRunning()
        }
    }
}
