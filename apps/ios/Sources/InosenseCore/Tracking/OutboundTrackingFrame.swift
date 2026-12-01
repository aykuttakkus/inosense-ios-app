import Foundation

/// TrackingProcessor'ın HandFrame'den ürettiği hand-only çıktı (Spec-011).
/// Streamer bu modeli alır ve WebSocket payload'ına dönüştürür.
/// Unity'deki TrackingFrame ile aynı adı taşımaz; iOS'ta OutboundTrackingFrame kullanılır.
public struct OutboundTrackingFrame: Equatable, Sendable {
    public let leftHand: DetectedHand?
    public let rightHand: DetectedHand?
    public let timestampMs: Int
    /// HandFrame'den gelen aspect; Streamer serialize sırasında gerekebilir.
    public let imageAspect: Float

    public init(leftHand: DetectedHand?, rightHand: DetectedHand?,
                timestampMs: Int, imageAspect: Float = 1.0) {
        self.leftHand = leftHand
        self.rightHand = rightHand
        self.timestampMs = timestampMs
        self.imageAspect = imageAspect
    }
}
