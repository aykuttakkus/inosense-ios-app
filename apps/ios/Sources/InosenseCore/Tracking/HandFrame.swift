import Foundation

public struct LandmarkPoint: Equatable, Sendable {
    public let x: Float
    public let y: Float
    public let z: Float

    public init(x: Float, y: Float, z: Float) {
        self.x = x
        self.y = y
        self.z = z
    }
}

public struct DetectedHand: Equatable, Sendable {
    public let landmarks: [LandmarkPoint]       // her zaman 21 normalized eleman
    public let worldLandmarks: [LandmarkPoint]  // her zaman 21 world eleman; cihaz içi analiz için
    // MediaPipe ham etiketi; ön/arka kamera mirroring düzeltmesi yapılmamıştır
    public let handedness: String

    /// World landmark[0] bilek noktası; geriye uyumluluk için korunur.
    public var wristWorld: LandmarkPoint { worldLandmarks[0] }

    /// landmarks.count != 21, worldLandmarks.count != 21 veya herhangi bir koordinat finite değilse nil döner.
    public init?(landmarks: [LandmarkPoint], worldLandmarks: [LandmarkPoint], handedness: String) {
        guard landmarks.count == 21,
              worldLandmarks.count == 21,
              landmarks.allSatisfy({ $0.x.isFinite && $0.y.isFinite && $0.z.isFinite }),
              worldLandmarks.allSatisfy({ $0.x.isFinite && $0.y.isFinite && $0.z.isFinite })
        else { return nil }
        self.landmarks = landmarks
        self.worldLandmarks = worldLandmarks
        self.handedness = handedness
    }
}

public struct HandFrame: Equatable, Sendable {
    public let left: DetectedHand?
    public let right: DetectedHand?
    public let timestampMs: Int    // MediaPipe callback'teki timestampInMilliseconds
    /// Oriented image aspect ratio (width/height). Normalized landmark x/y koordinatlarını
    /// piksel cinsinden eşit metriğe dönüştürmek için dist2D hesabında kullanılır.
    /// Portre iPhone (1280×720, .right orientation): 720/1280 ≈ 0.5625.
    public let imageAspect: Float

    public init(left: DetectedHand?, right: DetectedHand?, timestampMs: Int,
                imageAspect: Float = 1.0) {
        self.left = left
        self.right = right
        self.timestampMs = timestampMs
        self.imageAspect = imageAspect
    }
}

public struct LandmarkSerializer {
    private let posixLocale = Locale(identifier: "en_US_POSIX")

    public init() {}

    public func formatPoint(_ point: LandmarkPoint) -> String {
        let x = String(format: "%.4f", locale: posixLocale, point.x)
        let y = String(format: "%.4f", locale: posixLocale, point.y)
        let z = String(format: "%.4f", locale: posixLocale, point.z)
        return "\(x),\(y),\(z)"
    }

    public func formatLandmarks(_ hand: DetectedHand) -> String {
        hand.landmarks.map { formatPoint($0) }.joined(separator: "|")
    }
}
