import AVFoundation
import InosenseCore
import MediaPipeTasksVision
import UIKit

enum TrackingError: LocalizedError {
    case modelNotFound
    case initFailed(String)

    var errorDescription: String? {
        switch self {
        case .modelNotFound:
            return "Hand landmarker modeli uygulama paketinde bulunamadı."
        case .initFailed(let msg):
            return "MediaPipe başlatma hatası: \(msg)"
        }
    }
}

// Tüm değiştirilebilir state processingQueue üzerinde korunur.
// @unchecked Sendable: seri kuyruk disiplini manuel olarak sağlanır.
final class HandTracker: NSObject, @unchecked Sendable {

    let processingQueue: DispatchQueue

    private var landmarker: HandLandmarker?
    // delegate weak tutulduğundan burada güçlü referans zorunlu
    private var landmarkerBridge: LandmarkerBridge?

    // Oturum yönetimi — eski oturumdan gelen callback'leri reddeder
    private var sessionID: Int = 0

    // Frame monotonluk kontrolü
    private var lastTimestampMs: Int = -1

    // timestamp → oriented image aspect eşlemesi (processingQueue)
    private var pendingImageAspects: [Int: Float] = [:]

    // processingQueue üzerinde çağrılır; WebSocket adımında bağlanacak
    var onLandmarkFrame: ((HandFrame) -> Void)?

    init(processingQueue: DispatchQueue) {
        self.processingQueue = processingQueue
        super.init()
    }

    // MARK: - processingQueue üzerinde çağrılır

    func start() throws {
        sessionID += 1
        lastTimestampMs = -1
        guard let modelPath = Bundle.main.path(forResource: "hand_landmarker", ofType: "task") else {
            throw TrackingError.modelNotFound
        }

        let sid = sessionID
        let bridge = LandmarkerBridge { [weak self] left, right, ts in
            // Callback MediaPipe'ın kendi queue'sundan gelir; processingQueue'ya aktar
            self?.processingQueue.async { [weak self] in
                guard let self else { return }
                let aspect = self.pendingImageAspects.removeValue(forKey: ts) ?? 1.0
                let frame = HandFrame(left: left, right: right, timestampMs: ts, imageAspect: aspect)
                self.handleResult(frame: frame, forSession: sid)
            }
        }
        landmarkerBridge = bridge

        let options = HandLandmarkerOptions()
        options.baseOptions.modelAssetPath = modelPath
        options.baseOptions.delegate = .CPU
        options.runningMode = .liveStream
        options.numHands = 2
        options.minHandDetectionConfidence = 0.5
        options.minHandPresenceConfidence = 0.5
        options.minTrackingConfidence = 0.5
        options.handLandmarkerLiveStreamDelegate = bridge

        landmarker = try HandLandmarker(options: options)
    }

    func detectAsync(sampleBuffer: CMSampleBuffer, orientation: UIImage.Orientation) {
        let pts = CMSampleBufferGetPresentationTimeStamp(sampleBuffer)
        guard pts.isValid, pts.seconds.isFinite else { return }
        let timestampMs = Int(pts.seconds * 1000.0)
        guard timestampMs > lastTimestampMs else { return }
        lastTimestampMs = timestampMs

        guard let landmarker else { return }

        // Oriented image aspect hesabı — normalized x/y dist2D düzeltmesi için
        if let pixelBuffer = CMSampleBufferGetImageBuffer(sampleBuffer) {
            let rawWidth  = CVPixelBufferGetWidth(pixelBuffer)
            let rawHeight = CVPixelBufferGetHeight(pixelBuffer)
            if rawWidth > 0 && rawHeight > 0 {
                let isRotated = orientation == .right || orientation == .left
                             || orientation == .rightMirrored || orientation == .leftMirrored
                let aspect: Float = isRotated
                    ? Float(rawHeight) / Float(rawWidth)    // portre: 720/1280 ≈ 0.5625
                    : Float(rawWidth)  / Float(rawHeight)   // yatay:  1280/720 ≈ 1.778
                // Eski kayıtları temizle; callback dönmeyen frame'lerin birikmesini engelle
                let cutoff = timestampMs - 2000
                pendingImageAspects = pendingImageAspects.filter { $0.key >= cutoff }
                pendingImageAspects[timestampMs] = aspect
            }
        }

        guard let mpImage = try? MPImage(sampleBuffer: sampleBuffer, orientation: orientation) else { return }
        try? landmarker.detectAsync(image: mpImage, timestampInMilliseconds: timestampMs)
    }

    func stop() {
        sessionID += 1
        landmarker = nil
        landmarkerBridge = nil
        lastTimestampMs = -1
        pendingImageAspects.removeAll()
    }

    // MARK: - Özel, yalnızca processingQueue

    private func handleResult(frame: HandFrame, forSession sid: Int) {
        guard sid == sessionID else { return }
        onLandmarkFrame?(frame)
    }
}

// MARK: - LandmarkerBridge

// MediaPipe'ın private queue'sundan callback alır ve processingQueue'ya aktarır.
// HandLandmarker delegate'i weak tuttuğundan HandTracker güçlü referans saklar.
private final class LandmarkerBridge: NSObject, @unchecked Sendable, HandLandmarkerLiveStreamDelegate {

    // Ham el verisi + timestamp iletilir; HandFrame HandTracker.processingQueue'sunda aspect ile inşa edilir
    private let onResult: (DetectedHand?, DetectedHand?, Int) -> Void

    init(onResult: @escaping (DetectedHand?, DetectedHand?, Int) -> Void) {
        self.onResult = onResult
    }

    func handLandmarker(
        _ handLandmarker: HandLandmarker,
        didFinishDetection result: HandLandmarkerResult?,
        timestampInMilliseconds: Int,
        error: Error?
    ) {
        var left: DetectedHand? = nil
        var right: DetectedHand? = nil

        if let result {
            for i in 0..<result.handedness.count {
                guard i < result.landmarks.count,
                      i < result.worldLandmarks.count,
                      result.worldLandmarks[i].count == 21 else { continue }

                let landmarks = result.landmarks[i].map {
                    LandmarkPoint(x: $0.x, y: $0.y, z: $0.z)
                }
                let worldLandmarks = result.worldLandmarks[i].map {
                    LandmarkPoint(x: $0.x, y: $0.y, z: $0.z)
                }
                guard let label = result.handedness[i].first?.categoryName,
                      label == "Left" || label == "Right" else { continue }

                guard let hand = DetectedHand(landmarks: landmarks,
                                              worldLandmarks: worldLandmarks,
                                              handedness: label) else { continue }

                if label == "Left" {
                    left = hand
                } else {
                    right = hand
                }
            }
        }

        // Koordinat değerleri loglanmaz; HandFrame aspect ile tracker'da kurulur
        onResult(left, right, timestampInMilliseconds)
    }
}
