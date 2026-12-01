import Foundation
import InosenseCore

// mediapipe payload — hand-only, protocolVersion üretilen sabitten (Spec-011)
struct MediapipeMsgV2: Encodable {
    let type = "mediapipe"
    let protocolVersion = TrackingProtocol.protocolVersion
    let streamId: String
    let sequence: Int
    let timestamp: Int
    let leftHand: HandPayload
    let rightHand: HandPayload

    static func encode(frame: OutboundTrackingFrame, streamId: String, sequence: Int) -> Data? {
        let msg = MediapipeMsgV2(
            streamId: streamId,
            sequence: sequence,
            timestamp: frame.timestampMs,
            leftHand: HandPayload(hand: frame.leftHand),
            rightHand: HandPayload(hand: frame.rightHand)
        )
        return try? JSONEncoder().encode(msg)
    }
}

struct HandPayload: Encodable {
    let detected: Bool
    let normalized: [LandmarkXYZ]
    let world: [LandmarkXYZ]

    init(hand: DetectedHand?) {
        detected = hand != nil
        if let h = hand {
            normalized = h.landmarks.map      { LandmarkXYZ($0) }
            world      = h.worldLandmarks.map { LandmarkXYZ($0) }
        } else {
            normalized = []
            world      = []
        }
    }
}

struct LandmarkXYZ: Encodable {
    let x: Float
    let y: Float
    let z: Float

    init(_ p: LandmarkPoint) { x = p.x; y = p.y; z = p.z }
}


struct StreamStartMsg: Encodable {
    let type = "stream_start"
    let protocolVersion = TrackingProtocol.protocolVersion
    let streamId: String
    let nextSequence: Int
    let reason = "initial"
    let cameraFacing = "back"
    let imageOrientation: String
    let handednessCorrected = false
}

struct TrackingLostMsg: Encodable {
    let type = "tracking_lost"
    let protocolVersion = TrackingProtocol.protocolVersion
    let streamId: String
    let sequence: Int
    let timestamp: Int
}

struct ControlAckMsg: Encodable {
    let type = "control_ack"
    let command: String
    let accepted: Bool
    let reason: ControlAckReason
}
