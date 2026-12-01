using System;
using System.Globalization;
using System.IO;
using System.Text;
using NUnit.Framework;
using UnityEngine;

namespace Inosense.Movement.Editor.Tests
{
    public class TrackingRecordingReaderTests
    {
        private string    _tempDir;
        private Vector3[] _neutralLm;
        private float?[]  _neutralAngles;
        private string    _header;

        [SetUp]
        public void SetUp()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), $"inosense_trr_test_{Guid.NewGuid():N}");
            Directory.CreateDirectory(_tempDir);

            _neutralLm     = new MovementPreview().ApplyAngles(new float[10], HandSide.Right);
            _neutralAngles = JointAngleCalculator.Compute(_neutralLm);
            _header        = BuildHeader();
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, recursive: true);
        }

        // ── Valid CSV ──────────────────────────────────────────────────────────

        [Test]
        public void ValidCsv_ReturnsSuccess()
        {
            var path = WriteCsv(new[] {
                MakeRow(0,   HandSide.Right, _neutralLm, _neutralAngles),
                MakeRow(100, HandSide.Right, _neutralLm, _neutralAngles),
            });
            var result = TrackingRecordingReader.Read(path);

            Assert.That(result.Success,         Is.True, result.Error);
            Assert.That(result.LockedHandSide,  Is.EqualTo(HandSide.Right));
            Assert.That(result.Frames.Length,   Is.EqualTo(2));
            Assert.That(result.TotalDurationMs, Is.EqualTo(100L));
        }

        [Test]
        public void ValidCsv_NormalizedLandmarksPresent()
        {
            var normalized = (Vector3[])_neutralLm.Clone();
            var path = WriteCsv(new[] {
                MakeRow(0, HandSide.Right, _neutralLm, _neutralAngles, normalized),
            });
            var result = TrackingRecordingReader.Read(path);

            Assert.That(result.Success, Is.True, result.Error);
            Assert.That(result.Frames[0].NormalizedLandmarks, Is.Not.Null);
            Assert.That(result.Frames[0].NormalizedLandmarks[HandLandmarkId.ThumbTip],
                Is.EqualTo(normalized[HandLandmarkId.ThumbTip]));
        }

        [Test]
        public void TotalDurationMs_IsLastFrameTimestamp()
        {
            var path = WriteCsv(new[] {
                MakeRow(0,   HandSide.Right, _neutralLm, _neutralAngles),
                MakeRow(100, HandSide.Right, _neutralLm, _neutralAngles),
                MakeRow(200, HandSide.Right, _neutralLm, _neutralAngles),
            });
            var result = TrackingRecordingReader.Read(path);
            Assert.That(result.Success,         Is.True, result.Error);
            Assert.That(result.TotalDurationMs, Is.EqualTo(200L));
        }

        // ── Wrong header (Capture format rejected) ─────────────────────────────

        [Test]
        public void CaptureV1Header_Fails_InvalidHeader()
        {
            var captureHeader = BuildCaptureV1Header();
            var path = WriteRaw(captureHeader + "\n");
            Assert.That(TrackingRecordingReader.Read(path).Error, Is.EqualTo("InvalidHeader"));
        }

        [Test]
        public void EmptyFile_Fails_InvalidHeader()
            => Assert.That(TrackingRecordingReader.Read(WriteRaw("")).Error, Is.EqualTo("InvalidHeader"));

        [Test]
        public void WrongFieldName_Fails_InvalidHeader()
        {
            var bad = _header.Replace("timestampMs", "timestamp");
            Assert.That(TrackingRecordingReader.Read(WriteRaw(bad + "\n")).Error, Is.EqualTo("InvalidHeader"));
        }

        [Test]
        public void WrongFieldOrder_Fails_InvalidHeader()
        {
            var bad = "handSide,timestampMs" + _header.Substring("timestampMs,handSide".Length);
            Assert.That(TrackingRecordingReader.Read(WriteRaw(bad + "\n")).Error, Is.EqualTo("InvalidHeader"));
        }

        [Test]
        public void HeaderOnly_NoDataRows_Fails_NoFrames()
            => Assert.That(TrackingRecordingReader.Read(WriteCsv(Array.Empty<string>())).Error,
                Is.EqualTo("NoFrames"));

        // ── MixedHandSide / NonMonotonic ───────────────────────────────────────

        [Test]
        public void MixedHandSide_Fails()
        {
            var path = WriteCsv(new[] {
                MakeRow(0,   HandSide.Right, _neutralLm, _neutralAngles),
                MakeRow(100, HandSide.Left,  _neutralLm, _neutralAngles),
            });
            Assert.That(TrackingRecordingReader.Read(path).Error, Is.EqualTo("MixedHandSide"));
        }

        [Test]
        public void NonMonotonicTimestamp_Fails()
        {
            var path = WriteCsv(new[] {
                MakeRow(100, HandSide.Right, _neutralLm, _neutralAngles),
                MakeRow(50,  HandSide.Right, _neutralLm, _neutralAngles),
            });
            Assert.That(TrackingRecordingReader.Read(path).Error, Is.EqualTo("NonMonotonicTimestamp"));
        }

        // ── Non-finite landmarks ───────────────────────────────────────────────

        [Test]
        public void NaNWorldLandmark_Fails_InvalidRow()
        {
            var lm = (Vector3[])_neutralLm.Clone();
            lm[0] = new Vector3(float.NaN, 0, 0);
            Assert.That(TrackingRecordingReader.Read(
                WriteCsv(new[] { MakeRow(0, HandSide.Right, lm, _neutralAngles) })).Error,
                Is.EqualTo("InvalidRow"));
        }

        [Test]
        public void NaNNormalizedLandmark_Fails_InvalidRow()
        {
            var normalized = (Vector3[])_neutralLm.Clone();
            normalized[0] = new Vector3(float.NaN, 0f, 0f);
            Assert.That(TrackingRecordingReader.Read(
                WriteCsv(new[] { MakeRow(0, HandSide.Right, _neutralLm, _neutralAngles, normalized) })).Error,
                Is.EqualTo("InvalidRow"));
        }

        // ── CorruptAngleData + 0.5° boundary ───────────────────────────────────

        [Test]
        public void CorruptAngle_Fails_CorruptAngleData()
        {
            var angles = CloneAngles(_neutralAngles);
            angles[0] = 90f;
            Assert.That(TrackingRecordingReader.Read(
                WriteCsv(new[] { MakeRow(0, HandSide.Right, _neutralLm, angles) })).Error,
                Is.EqualTo("CorruptAngleData"));
        }

        [Test]
        public void AngleDiff_AboveHalfDegree_Fails_CorruptAngleData()
        {
            var angles = CloneAngles(_neutralAngles);
            angles[0] = _neutralAngles[0].GetValueOrDefault() + 0.51f;
            Assert.That(TrackingRecordingReader.Read(
                WriteCsv(new[] { MakeRow(0, HandSide.Right, _neutralLm, angles) })).Error,
                Is.EqualTo("CorruptAngleData"));
        }

        [Test]
        public void AngleDiff_BelowHalfDegree_Succeeds()
        {
            var angles = CloneAngles(_neutralAngles);
            angles[0] = _neutralAngles[0].GetValueOrDefault() + 0.49f;
            Assert.That(TrackingRecordingReader.Read(
                WriteCsv(new[] { MakeRow(0, HandSide.Right, _neutralLm, angles) })).Success,
                Is.True);
        }

        // ── Column count ───────────────────────────────────────────────────────

        [Test]
        public void ExtraColumn_Fails_InvalidRow()
        {
            var row = MakeRow(0, HandSide.Right, _neutralLm, _neutralAngles) + ",extra";
            Assert.That(TrackingRecordingReader.Read(WriteCsv(new[] { row })).Error,
                Is.EqualTo("InvalidRow"));
        }

        [Test]
        public void MissingColumn_Fails_InvalidRow()
        {
            var row = MakeRow(0, HandSide.Right, _neutralLm, _neutralAngles);
            row = row.Substring(0, row.LastIndexOf(','));
            Assert.That(TrackingRecordingReader.Read(WriteCsv(new[] { row })).Error,
                Is.EqualTo("InvalidRow"));
        }

        // ── Metric columns ─────────────────────────────────────────────────────

        [Test]
        public void MetricFieldsEmpty_Success()
        {
            Assert.That(TrackingRecordingReader.Read(
                WriteCsv(new[] { MakeRow(0, HandSide.Right, _neutralLm, _neutralAngles) })).Success,
                Is.True);
        }

        [Test]
        public void MetricFieldNonFinite_Fails_InvalidMetric()
        {
            var cols = MakeRow(0, HandSide.Right, _neutralLm, _neutralAngles).Split(',');
            cols[151] = "NaN";
            Assert.That(TrackingRecordingReader.Read(
                WriteCsv(new[] { string.Join(",", cols) })).Error,
                Is.EqualTo("InvalidMetric"));
        }

        // ── I/O safety ─────────────────────────────────────────────────────────

        [Test]
        public void NonExistentFile_DoesNotThrow_ReturnsFailure()
        {
            RecordingReadResult result = default;
            Assert.DoesNotThrow(() =>
                result = TrackingRecordingReader.Read(Path.Combine(_tempDir, "nope.csv")));
            Assert.That(result.Success, Is.False);
        }

        [Test]
        public void Read_StoresRecomputedAngles_NotWrittenAngles()
        {
            var angles = CloneAngles(_neutralAngles);
            angles[0] = _neutralAngles[0].GetValueOrDefault() + 0.3f;
            var path = WriteCsv(new[] { MakeRow(0, HandSide.Right, _neutralLm, angles) });
            var result = TrackingRecordingReader.Read(path);

            Assert.That(result.Success, Is.True, result.Error);
            float stored = result.Frames[0].Angles[0];
            float recomp = _neutralAngles[0].GetValueOrDefault();
            Assert.That(Mathf.Abs(stored - recomp), Is.LessThan(0.01f));
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        // Builds the exact tracking CSV header (152 columns).
        private static string BuildHeader()
        {
            var sb = new StringBuilder("timestampMs,handSide");
            for (int i = 0; i < 21; i++) sb.Append($",worldLm{i}X,worldLm{i}Y,worldLm{i}Z");
            for (int i = 0; i < 21; i++) sb.Append($",normalizedLm{i}X,normalizedLm{i}Y,normalizedLm{i}Z");
            for (int i = 0; i < 10; i++) sb.Append($",jointAngle{i}");
            sb.Append(",distanceRatio_ThumbTip_IndexTip,distanceRatio_ThumbTip_MiddleTip");
            sb.Append(",distanceRatio_ThumbTip_RingTip,distanceRatio_ThumbTip_PinkyTip");
            sb.Append(",distanceRatio_IndexTip_MiddleTip,distanceRatio_IndexTip_RingTip");
            sb.Append(",distanceRatio_IndexTip_PinkyTip,distanceRatio_MiddleTip_RingTip");
            sb.Append(",distanceRatio_MiddleTip_PinkyTip,distanceRatio_RingTip_PinkyTip");
            sb.Append(",rootCurl_Index,rootCurl_Middle,rootCurl_Ring,rootCurl_Pinky");
            return sb.ToString();
        }

        private static string BuildCaptureV1Header()
        {
            var sb = new StringBuilder("timestampMs,handSide");
            for (int i = 0; i < 21; i++) sb.Append($",worldLm{i}X,worldLm{i}Y,worldLm{i}Z");
            for (int i = 0; i < 10; i++) sb.Append($",jointAngle{i}");
            sb.Append(",palmMcpCurlIndex,palmMcpCurlMiddle,palmMcpCurlRing,palmMcpCurlPinky");
            sb.Append(",spreadIndexMiddle,spreadMiddleRing,spreadRingPinky");
            sb.Append(",thumbIndexSpread,thumbIndexPinch");
            return sb.ToString();
        }

        private string MakeRow(long ts, HandSide side, Vector3[] worldLm, float?[] angles,
            Vector3[] normalizedLm = null)
        {
            var c  = CultureInfo.InvariantCulture;
            var sb = new StringBuilder();
            sb.Append(ts.ToString(c));
            sb.Append(',');
            sb.Append(side == HandSide.Right ? "Right" : "Left");

            for (int i = 0; i < 21; i++)
            {
                sb.Append(','); sb.Append(worldLm[i].x.ToString("F4", c));
                sb.Append(','); sb.Append(worldLm[i].y.ToString("F4", c));
                sb.Append(','); sb.Append(worldLm[i].z.ToString("F4", c));
            }

            var nl = normalizedLm ?? worldLm;
            for (int i = 0; i < 21; i++)
            {
                sb.Append(','); sb.Append(nl[i].x.ToString("F4", c));
                sb.Append(','); sb.Append(nl[i].y.ToString("F4", c));
                sb.Append(','); sb.Append(nl[i].z.ToString("F4", c));
            }

            for (int i = 0; i < 10; i++)
            {
                sb.Append(',');
                float val = (angles != null && i < angles.Length && angles[i].HasValue)
                    ? angles[i].Value : 0f;
                sb.Append(val.ToString("F4", c));
            }

            // 14 optional metric columns: empty
            for (int i = 0; i < 14; i++) sb.Append(',');
            return sb.ToString();
        }

        private string WriteCsv(string[] dataRows)
        {
            var sb = new StringBuilder();
            sb.AppendLine(_header);
            foreach (var row in dataRows) sb.AppendLine(row);
            return WriteRaw(sb.ToString());
        }

        private string WriteRaw(string content)
        {
            var path = Path.Combine(_tempDir, $"{Guid.NewGuid():N}.csv");
            File.WriteAllText(path, content, Encoding.UTF8);
            return path;
        }

        private static float?[] CloneAngles(float?[] src)
        {
            var dst = new float?[src.Length];
            Array.Copy(src, dst, src.Length);
            return dst;
        }
    }
}
