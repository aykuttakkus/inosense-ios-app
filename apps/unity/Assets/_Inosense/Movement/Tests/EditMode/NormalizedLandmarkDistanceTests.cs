using NUnit.Framework;
using UnityEngine;

namespace Inosense.Movement.Tests.EditMode
{
    public class NormalizedLandmarkDistanceTests
    {
        private static Vector3[] Landmarks(float thumbX = 0.2f, float indexX = 0.4f)
        {
            var landmarks = new Vector3[HandLandmarkId.Count];
            landmarks[HandLandmarkId.IndexMcp] = new Vector3(0f, 0f, 0f);
            landmarks[HandLandmarkId.PinkyMcp] = new Vector3(1f, 0f, 0f);
            landmarks[HandLandmarkId.ThumbTip] = new Vector3(thumbX, 0f, 0f);
            landmarks[HandLandmarkId.IndexTip] = new Vector3(indexX, 0f, 0f);
            return landmarks;
        }

        [Test]
        public void TryGetRatio_UsesTipDistanceDividedByPalmWidth()
        {
            Assert.That(NormalizedLandmarkDistance.TryGetRatio(Landmarks(),
                HandLandmarkId.ThumbTip, HandLandmarkId.IndexTip, out float ratio), Is.True);
            Assert.That(ratio, Is.EqualTo(0.2f).Within(0.0001f));
        }

        [Test]
        public void TryGetRatio_ZeroPalmWidth_ReturnsFalse()
        {
            var landmarks = Landmarks();
            landmarks[HandLandmarkId.PinkyMcp] = landmarks[HandLandmarkId.IndexMcp];

            Assert.That(NormalizedLandmarkDistance.TryGetRatio(landmarks,
                HandLandmarkId.ThumbTip, HandLandmarkId.IndexTip, out _), Is.False);
        }

        [Test]
        public void IsValidRule_RejectsSameEndpointAndInvertedRange()
        {
            var rule = new MovementDefinition.DistanceRule {
                pointA = HandLandmarkId.ThumbTip,
                pointB = HandLandmarkId.ThumbTip,
                minRatio = 0.3f,
                maxRatio = 0.2f,
            };
            Assert.That(NormalizedLandmarkDistance.IsValidRule(rule), Is.False);
        }
    }
}
