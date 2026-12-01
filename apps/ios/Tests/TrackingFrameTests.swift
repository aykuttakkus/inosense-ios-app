import Foundation
import Testing
@testable import InosenseCore

// MARK: - tf_01: DetectedHand world landmark sayısı ve formatı

@Suite struct WorldHandLandmarkTests {

    @Test func tf_01_WorldLandmarks_Count_Is21() {
        let lm    = Array(repeating: LandmarkPoint(x: 0.5, y: 0.5, z: 0), count: 21)
        let world = (0..<21).map { i in LandmarkPoint(x: Float(i) * 0.01, y: 0.0, z: 0.0) }
        let hand = DetectedHand(landmarks: lm, worldLandmarks: world, handedness: "Left")!
        #expect(hand.worldLandmarks.count == 21, "21 world landmark bekleniyor")
    }

    @Test func tf_02_WorldLandmarks_AllFinite() {
        let lm    = Array(repeating: LandmarkPoint(x: 0.5, y: 0.5, z: 0), count: 21)
        let world = (0..<21).map { i in
            LandmarkPoint(x: Float(i) * 0.001, y: Float(i) * 0.002, z: Float(i) * -0.001)
        }
        let hand = DetectedHand(landmarks: lm, worldLandmarks: world, handedness: "Right")!
        for (i, w) in hand.worldLandmarks.enumerated() {
            #expect(w.x.isFinite && w.y.isFinite && w.z.isFinite,
                    "World landmark \(i) finite olmalı")
        }
    }

    @Test func tf_03_WorldLandmarks_NaN_RejectsHand() {
        let lm    = Array(repeating: LandmarkPoint(x: 0.5, y: 0.5, z: 0), count: 21)
        var world = Array(repeating: LandmarkPoint(x: 0, y: 0, z: 0), count: 21)
        world[5]  = LandmarkPoint(x: Float.nan, y: 0, z: 0)
        let hand  = DetectedHand(landmarks: lm, worldLandmarks: world, handedness: "Left")
        #expect(hand == nil, "NaN world landmark → DetectedHand nil olmalı")
    }

    @Test func tf_04_WristWorld_Is_WorldLandmark_Index0() {
        let lm    = Array(repeating: LandmarkPoint(x: 0.5, y: 0.5, z: 0), count: 21)
        var world = Array(repeating: LandmarkPoint(x: 0, y: 0, z: 0), count: 21)
        world[0]  = LandmarkPoint(x: 0.12, y: 0.34, z: 0.56)
        let hand  = DetectedHand(landmarks: lm, worldLandmarks: world, handedness: "Right")!
        #expect(hand.wristWorld.x == 0.12)
        #expect(hand.wristWorld.y == 0.34)
        #expect(hand.wristWorld.z == 0.56)
        #expect(hand.wristWorld == hand.worldLandmarks[0], "wristWorld = worldLandmarks[0]")
    }
}

// MARK: - tf_09–11: OutboundTrackingFrame yapısı (hand-only, Spec-011)

@Suite struct OutboundTrackingFrameTests {

    private func makeHand() -> DetectedHand {
        let lm    = Array(repeating: LandmarkPoint(x: 0.5, y: 0.5, z: 0), count: 21)
        let world = Array(repeating: LandmarkPoint(x: 0.01, y: 0.01, z: 0.01), count: 21)
        return DetectedHand(landmarks: lm, worldLandmarks: world, handedness: "Right")!
    }

    @Test func tf_09_OutboundFrame_HoldsLeftHandOnly() {
        let frame = OutboundTrackingFrame(
            leftHand: makeHand(), rightHand: nil,
            timestampMs: 3000, imageAspect: 0.5625
        )
        #expect(frame.leftHand != nil)
        #expect(frame.rightHand == nil)
        #expect(frame.timestampMs == 3000)
        #expect(frame.imageAspect == 0.5625)
    }

    @Test func tf_10_OutboundFrame_BothHandsNil() {
        let frame = OutboundTrackingFrame(
            leftHand: nil, rightHand: nil,
            timestampMs: 4000
        )
        #expect(frame.leftHand == nil)
        #expect(frame.rightHand == nil)
        #expect(frame.timestampMs == 4000)
    }

    @Test func tf_11_OutboundFrame_PreservesHandTimestamp() {
        let frame = OutboundTrackingFrame(leftHand: makeHand(), rightHand: makeHand(),
                                          timestampMs: 100)
        #expect(frame.timestampMs == 100)
        #expect(frame.leftHand != nil)
        #expect(frame.rightHand != nil)
    }
}
