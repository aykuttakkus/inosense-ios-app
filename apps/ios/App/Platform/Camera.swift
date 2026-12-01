import AVFoundation
import UIKit

enum CameraError: LocalizedError {
    case deviceUnavailable
    case configurationFailed
    case accessDenied

    var errorDescription: String? {
        switch self {
        case .deviceUnavailable: return "Kamera kullanılamıyor."
        case .configurationFailed: return "Kamera yapılandırması başarısız."
        case .accessDenied: return "Kamera erişimi reddedildi."
        }
    }
}

// QR tarayıcıdan bağımsız, el takibine özel AVCaptureSession.
// Kamera callback'leri processingQueue üzerinde tetiklenir.
// @unchecked Sendable: orientation yazma (main) ve okuma (processingQueue) manuel seri disiplinle yönetilir.
final class Camera: NSObject, @unchecked Sendable, AVCaptureVideoDataOutputSampleBufferDelegate {

    private let session = AVCaptureSession()
    private let processingQueue: DispatchQueue
    private var onFrame: ((CMSampleBuffer, UIImage.Orientation) -> Void)?

    // Main thread'de yazılır, processingQueue'da okunur.
    // UIDeviceOrientation NSUInteger → ARM64'te hizalı okuma atomiktir.
    private var currentDeviceOrientation: UIDeviceOrientation = .portrait
    private var configuredPosition: AVCaptureDevice.Position?

    init(processingQueue: DispatchQueue) {
        self.processingQueue = processingQueue
        super.init()
    }

    func configure(onFrame: @escaping (CMSampleBuffer, UIImage.Orientation) -> Void) {
        self.onFrame = onFrame
    }

    // MARK: - processingQueue üzerinden çağrılır

    func start(position: AVCaptureDevice.Position = .back) throws {
        guard AVCaptureDevice.authorizationStatus(for: .video) == .authorized else {
            throw CameraError.accessDenied
        }
        guard !session.isRunning else { return }

        // Aynı kamera için önceki yapılandırma mevcutsa yeniden ekleme; sadece başlat
        if !session.inputs.isEmpty && configuredPosition == position {
            // UIDevice MainActor üzerinde; session.startRunning processingQueue'da kalır
            DispatchQueue.main.async { [weak self] in
                self?.startOrientationObserver()
                self?.currentDeviceOrientation = UIDevice.current.orientation
            }
            session.startRunning()
            return
        }

        // Farklı kamera veya ilk yapılandırma: mevcut input/output'ları temizle
        session.beginConfiguration()
        for input in session.inputs   { session.removeInput(input) }
        for output in session.outputs { session.removeOutput(output) }

        session.sessionPreset = .hd1280x720

        guard let device = AVCaptureDevice.default(.builtInWideAngleCamera, for: .video, position: position) else {
            session.commitConfiguration()
            throw CameraError.deviceUnavailable
        }

        let input = try AVCaptureDeviceInput(device: device)
        guard session.canAddInput(input) else {
            session.commitConfiguration()
            throw CameraError.configurationFailed
        }
        session.addInput(input)

        let output = AVCaptureVideoDataOutput()
        output.alwaysDiscardsLateVideoFrames = true
        // MediaPipe kCVPixelFormatType_32BGRA gerektirir
        output.videoSettings = [
            kCVPixelBufferPixelFormatTypeKey as String: kCVPixelFormatType_32BGRA
        ]
        output.setSampleBufferDelegate(self, queue: processingQueue)

        guard session.canAddOutput(output) else {
            session.commitConfiguration()
            throw CameraError.configurationFailed
        }
        session.addOutput(output)

        // Ön kamera buffer'ı yatay aynalıdır; MediaPipe'a ulaşmadan önce düzelt.
        // automaticallyAdjustsVideoMirroring kapatılmazsa sistem elle yapılan ayarı ezer.
        if let conn = output.connection(with: .video),
           conn.isVideoMirroringSupported {
            conn.automaticallyAdjustsVideoMirroring = false
            conn.isVideoMirrored = false
        }

        session.commitConfiguration()
        configuredPosition = position

        DispatchQueue.main.async { [weak self] in
            self?.startOrientationObserver()
            self?.currentDeviceOrientation = UIDevice.current.orientation
        }
        session.startRunning()
    }

    func stop() {
        session.stopRunning()
        DispatchQueue.main.async { [weak self] in self?.stopOrientationObserver() }
    }

    // MARK: - Orientation gözlemcisi (MainActor)

    @MainActor private func startOrientationObserver() {
        UIDevice.current.beginGeneratingDeviceOrientationNotifications()
        NotificationCenter.default.addObserver(
            self,
            selector: #selector(handleOrientationChange),
            name: UIDevice.orientationDidChangeNotification,
            object: nil
        )
    }

    @MainActor private func stopOrientationObserver() {
        NotificationCenter.default.removeObserver(self, name: UIDevice.orientationDidChangeNotification, object: nil)
        UIDevice.current.endGeneratingDeviceOrientationNotifications()
    }

    @MainActor @objc private func handleOrientationChange() {
        currentDeviceOrientation = UIDevice.current.orientation
    }

    // MARK: - AVCaptureVideoDataOutputSampleBufferDelegate (processingQueue)

    func captureOutput(
        _ output: AVCaptureOutput,
        didOutput sampleBuffer: CMSampleBuffer,
        from connection: AVCaptureConnection
    ) {
        let orientation = imageOrientation(for: currentDeviceOrientation)
        onFrame?(sampleBuffer, orientation)
    }

    // Ön ve arka kamera için aynı orientation tablosu kullanılır.
    // Ön kamera aynalaması AVCaptureConnection.isVideoMirrored ile buffer seviyesinde yapılır.
    private func imageOrientation(for deviceOrientation: UIDeviceOrientation) -> UIImage.Orientation {
        switch deviceOrientation {
        case .portrait:            return .right
        case .portraitUpsideDown:  return .left
        case .landscapeLeft:       return .up
        case .landscapeRight:      return .down
        default:                   return .right
        }
    }
}

