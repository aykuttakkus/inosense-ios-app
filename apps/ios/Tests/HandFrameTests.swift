import Testing
@testable import InosenseCore

private func validLandmarks(_ count: Int = 21) -> [LandmarkPoint] {
    (0..<count).map { _ in LandmarkPoint(x: 0.5, y: 0.5, z: 0.0) }
}

private func validWorldLandmarks() -> [LandmarkPoint] {
    (0..<21).map { _ in LandmarkPoint(x: 0.1, y: 0.2, z: 0.3) }
}

@Test func twoHandFrameCarriesBothHands() {
    let left = DetectedHand(landmarks: validLandmarks(), worldLandmarks: validWorldLandmarks(), handedness: "Left")!
    let right = DetectedHand(landmarks: validLandmarks(), worldLandmarks: validWorldLandmarks(), handedness: "Right")!
    let frame = HandFrame(left: left, right: right, timestampMs: 1000)
    #expect(frame.left != nil)
    #expect(frame.right != nil)
    #expect(frame.left?.handedness == "Left")
    #expect(frame.right?.handedness == "Right")
    #expect(frame.timestampMs == 1000)
}

@Test func singleHandFrameRightSideIsNil() {
    let left = DetectedHand(landmarks: validLandmarks(), worldLandmarks: validWorldLandmarks(), handedness: "Left")!
    let frame = HandFrame(left: left, right: nil, timestampMs: 2000)
    #expect(frame.left != nil)
    #expect(frame.right == nil)
}

@Test func emptyHandFrameHasBothNil() {
    let frame = HandFrame(left: nil, right: nil, timestampMs: 3000)
    #expect(frame.left == nil)
    #expect(frame.right == nil)
}

@Test func detectedHandHasExact21Landmarks() {
    let hand = DetectedHand(landmarks: validLandmarks(), worldLandmarks: validWorldLandmarks(), handedness: "Right")!
    #expect(hand.landmarks.count == 21)
    #expect(hand.worldLandmarks.count == 21)
}

@Test func invalidHandIsExcluded() {
    // Yanlış normalized landmark sayısı
    let tooFew = DetectedHand(landmarks: validLandmarks(20), worldLandmarks: validWorldLandmarks(), handedness: "Left")
    #expect(tooFew == nil)

    // Yanlış world landmark sayısı
    let tooFewWorld = DetectedHand(landmarks: validLandmarks(), worldLandmarks: Array(validWorldLandmarks().dropLast()), handedness: "Left")
    #expect(tooFewWorld == nil)

    // NaN normalized landmark koordinatı
    let nanPoint = LandmarkPoint(x: .nan, y: 0.5, z: 0.0)
    let nanLandmarks = [nanPoint] + validLandmarks(20)
    let nanHand = DetectedHand(landmarks: nanLandmarks, worldLandmarks: validWorldLandmarks(), handedness: "Left")
    #expect(nanHand == nil)

    // NaN world landmark koordinatı (index 0 — bilek)
    let nanWorldPoint = LandmarkPoint(x: .nan, y: 0.0, z: 0.0)
    let nanWorldLandmarks = [nanWorldPoint] + validWorldLandmarks().dropLast()
    let nanWorldHand = DetectedHand(landmarks: validLandmarks(), worldLandmarks: nanWorldLandmarks, handedness: "Left")
    #expect(nanWorldHand == nil)
}

@Test func wristWorldIsWorldLandmarkZero() {
    let world = validWorldLandmarks()
    let hand = DetectedHand(landmarks: validLandmarks(), worldLandmarks: world, handedness: "Right")!
    #expect(hand.wristWorld == world[0])
}

private func landmark(_ x: Float, _ y: Float, _ z: Float) -> LandmarkPoint {
    LandmarkPoint(x: x, y: y, z: z)
}

private func validHand() -> DetectedHand {
    let points = (0..<21).map { _ in landmark(0.5, 0.5, 0.0) }
    return DetectedHand(
        landmarks: points,
        worldLandmarks: validWorldLandmarks(),
        handedness: "Right"
    )!
}

@Test func formatPointProducesCorrectString() {
    let serializer = LandmarkSerializer()
    #expect(serializer.formatPoint(landmark(0.1234, 0.5678, 0.0012)) == "0.1234,0.5678,0.0012")
}

@Test func formatPointNegativeValues() {
    let serializer = LandmarkSerializer()
    #expect(serializer.formatPoint(landmark(-0.1234, 0.5678, -0.0012)) == "-0.1234,0.5678,-0.0012")
}

@Test func formatLandmarks21PointsJoinedByPipe() {
    let serializer = LandmarkSerializer()
    let result = serializer.formatLandmarks(validHand())
    let pipeCount = result.filter { $0 == "|" }.count
    #expect(pipeCount == 20)
}

@Test func formatLandmarksFourDecimalPlaces() {
    let serializer = LandmarkSerializer()
    let result = serializer.formatPoint(landmark(0.5, 0.5, 0.5))
    let components = result.split(separator: ",")
    #expect(components.count == 3)
    for component in components {
        let parts = component.split(separator: ".")
        #expect(parts.count == 2)
        #expect(parts[1].count == 4)
    }
}
