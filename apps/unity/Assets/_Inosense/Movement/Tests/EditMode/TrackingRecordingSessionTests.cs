using Inosense.Movement.Recording;
using NUnit.Framework;
using UnityEngine;

namespace Inosense.Movement.Tests.EditMode
{
    public class TrackingRecordingSessionTests
    {
        [Test]
        public void Recording_ValidTrackedHand_WritesCompleteCsv()
        {
            var landmarks = Collinear21();
            var hand = new HandData(true, landmarks, landmarks);
            var recording = new TrackingRecordingSession();

            recording.Start();

            Assert.That(recording.TryRecord(hand, HandSide.Right), Is.True);
            Assert.That(recording.LockedHandSide, Is.EqualTo(HandSide.Right));
            Assert.That(recording.SampleCount, Is.EqualTo(1));
            Assert.That(recording.Minimums[0], Is.EqualTo(0f).Within(0.5f));
            Assert.That(recording.MinimumThumbIndexRatio, Is.EqualTo(1f / 3f).Within(0.01f));

            string csv = recording.StopAndBuildCsv();
            StringAssert.Contains("timestampMs,handSide,worldLm0X", csv);
            StringAssert.Contains("jointAngle0", csv);
            StringAssert.Contains("distanceRatio_ThumbTip_IndexTip", csv);
            StringAssert.Contains("distanceRatio_ThumbTip_MiddleTip", csv);
            StringAssert.Contains("distanceRatio_RingTip_PinkyTip", csv);
            StringAssert.Contains("rootCurl_Middle", csv);
            StringAssert.Contains("rootCurl_Ring", csv);
            StringAssert.Contains("rootCurl_Pinky", csv);
            StringAssert.Contains("worldLm0X", csv);
            StringAssert.Contains("normalizedLm20Z", csv);
            StringAssert.Contains(",Right,", csv);

            var lines = csv.Trim().Split('\n');
            Assert.That(lines, Has.Length.EqualTo(2));
            Assert.That(lines[0].Split(','), Has.Length.EqualTo(152));
            Assert.That(lines[1].Split(','), Has.Length.EqualTo(152));
        }

        [Test]
        public void Recording_CopiesLandmarksBeforeTheNextTrackingFrame()
        {
            var normalized = Collinear21();
            var world = Collinear21();
            var hand = new HandData(true, normalized, world);
            var recording = new TrackingRecordingSession();
            recording.Start();

            Assert.That(recording.TryRecord(hand, HandSide.Right), Is.True);
            normalized[0] = new Vector3(99f, 99f, 99f);
            world[0] = new Vector3(88f, 88f, 88f);

            string csv = recording.StopAndBuildCsv();
            var row = csv.Trim().Split('\n')[1].Split(',');
            Assert.That(float.Parse(row[2], System.Globalization.CultureInfo.InvariantCulture),
                Is.EqualTo(0f));
            Assert.That(float.Parse(row[65], System.Globalization.CultureInfo.InvariantCulture),
                Is.EqualTo(0f));
        }

        [Test]
        public void Recording_LocksFirstHandSide()
        {
            var landmarks = Collinear21();
            var hand = new HandData(true, landmarks, landmarks);
            var recording = new TrackingRecordingSession();
            recording.Start();

            Assert.That(recording.TryRecord(hand, HandSide.Left), Is.True);
            Assert.That(recording.TryRecord(hand, HandSide.Right), Is.False);
            Assert.That(recording.SampleCount, Is.EqualTo(1));
        }

        private static Vector3[] Collinear21()
        {
            var landmarks = new Vector3[21];
            for (int i = 0; i < landmarks.Length; i++)
                landmarks[i] = new Vector3(i * 0.02f, 0f, 0f);
            return landmarks;
        }
    }
}
