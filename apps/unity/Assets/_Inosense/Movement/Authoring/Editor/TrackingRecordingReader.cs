using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace Inosense.Movement.Editor
{
    public readonly struct CsvFrame
    {
        public readonly long      TimestampMs;
        public readonly HandSide  HandSide;
        public readonly float[]   Angles;              // [10]
        public readonly Vector3[] WorldLandmarks;      // [21]
        public readonly Vector3[] NormalizedLandmarks; // [21]

        public CsvFrame(long ts, HandSide side, float[] angles,
                        Vector3[] worldLandmarks, Vector3[] normalizedLandmarks)
        {
            TimestampMs         = ts;
            HandSide            = side;
            Angles              = angles;
            WorldLandmarks      = worldLandmarks;
            NormalizedLandmarks = normalizedLandmarks;
        }
    }

    public readonly struct RecordingReadResult
    {
        public readonly bool      Success;
        public readonly string    Error;
        public readonly CsvFrame[] Frames;
        public readonly HandSide? LockedHandSide;
        public readonly long      TotalDurationMs;

        public static RecordingReadResult Fail(string error) =>
            new RecordingReadResult(false, error, null, null, 0);

        public static RecordingReadResult Ok(CsvFrame[] frames, HandSide side, long duration) =>
            new RecordingReadResult(true, null, frames, side, duration);

        private RecordingReadResult(bool ok, string err, CsvFrame[] frames,
                                    HandSide? side, long dur)
        {
            Success        = ok;
            Error          = err;
            Frames         = frames;
            LockedHandSide = side;
            TotalDurationMs = dur;
        }
    }

    // Reads the exact tracking CSV produced by TrackingRecordingSession.
    // Header: timestampMs, handSide, worldLm{0-20}XYZ (63), normalizedLm{0-20}XYZ (63),
    //         jointAngle{0-9} (10), distanceRatio_* (10), rootCurl_* (4) = 152 columns total.
    public static class TrackingRecordingReader
    {
        private static readonly string[] _expectedHeader = BuildExpectedHeader();

        public static RecordingReadResult Read(string path)
        {
            string[] lines;
            try { lines = File.ReadAllLines(path, Encoding.UTF8); }
            catch (Exception e) { return RecordingReadResult.Fail($"IOError: {e.Message}"); }

            if (lines.Length == 0) return RecordingReadResult.Fail("InvalidHeader");

            // Strip UTF-8 BOM if present.
            if (lines[0].Length > 0 && lines[0][0] == '﻿')
                lines[0] = lines[0].Substring(1);

            var header = lines[0].Split(',');
            if (!HeaderMatches(header, _expectedHeader))
                return RecordingReadResult.Fail("InvalidHeader");

            var frames  = new List<CsvFrame>();
            long? prevTs = null;
            HandSide? lockedSide = null;

            for (int i = 1; i < lines.Length; i++)
            {
                var line = lines[i];
                if (string.IsNullOrWhiteSpace(line)) continue;

                var cols = line.Split(',');
                if (cols.Length != 152) return RecordingReadResult.Fail("InvalidRow");

                if (!long.TryParse(cols[0], NumberStyles.Integer,
                        CultureInfo.InvariantCulture, out long ts))
                    return RecordingReadResult.Fail("InvalidRow");

                HandSide side;
                if      (cols[1] == "Right") side = HandSide.Right;
                else if (cols[1] == "Left")  side = HandSide.Left;
                else                          return RecordingReadResult.Fail("InvalidRow");

                // 21 world landmarks (cols 2..64)
                var wl = new Vector3[21];
                for (int lm = 0; lm < 21; lm++)
                {
                    int c = 2 + lm * 3;
                    if (!TryParseFiniteFloat(cols[c],     out float x) ||
                        !TryParseFiniteFloat(cols[c + 1], out float y) ||
                        !TryParseFiniteFloat(cols[c + 2], out float z))
                        return RecordingReadResult.Fail("InvalidRow");
                    wl[lm] = new Vector3(x, y, z);
                }

                // 21 normalized landmarks (cols 65..127)
                var nl = new Vector3[21];
                for (int lm = 0; lm < 21; lm++)
                {
                    int c = 65 + lm * 3;
                    if (!TryParseFiniteFloat(cols[c],     out float x) ||
                        !TryParseFiniteFloat(cols[c + 1], out float y) ||
                        !TryParseFiniteFloat(cols[c + 2], out float z))
                        return RecordingReadResult.Fail("InvalidRow");
                    nl[lm] = new Vector3(x, y, z);
                }

                // 10 written joint angles (cols 128..137)
                var written = new float[10];
                for (int j = 0; j < 10; j++)
                {
                    if (!TryParseFiniteFloat(cols[128 + j], out float a))
                        return RecordingReadResult.Fail("InvalidRow");
                    written[j] = a;
                }

                // 14 optional metric columns (cols 138..151): empty allowed; if present, finite.
                for (int m = 138; m < 152; m++)
                {
                    if (string.IsNullOrEmpty(cols[m])) continue;
                    if (!TryParseFiniteFloat(cols[m], out _))
                        return RecordingReadResult.Fail("InvalidMetric");
                }

                // Single hand side per recording.
                if (lockedSide == null)      lockedSide = side;
                else if (lockedSide != side) return RecordingReadResult.Fail("MixedHandSide");

                // Strictly increasing timestamps.
                if (prevTs.HasValue && ts <= prevTs.Value)
                    return RecordingReadResult.Fail("NonMonotonicTimestamp");
                prevTs = ts;

                // Written angles must match recomputed canonical angles (≤ 0.5°).
                var recomputed = JointAngleCalculator.Compute(wl);
                for (int j = 0; j < 10; j++)
                {
                    if (recomputed[j] == null ||
                        Mathf.Abs(recomputed[j].Value - written[j]) > 0.5f)
                        return RecordingReadResult.Fail("CorruptAngleData");
                }

                var angles = new float[10];
                for (int j = 0; j < 10; j++) angles[j] = recomputed[j]!.Value;
                frames.Add(new CsvFrame(ts, side, angles, wl, nl));
            }

            if (frames.Count == 0 || lockedSide == null)
                return RecordingReadResult.Fail("NoFrames");

            return RecordingReadResult.Ok(
                frames.ToArray(),
                lockedSide.Value,
                frames[frames.Count - 1].TimestampMs);
        }

        // ── Helpers ──────────────────────────────────────────────────────────

        private static string[] BuildExpectedHeader()
        {
            var f = new List<string> { "timestampMs", "handSide" };
            for (int i = 0; i < 21; i++) { f.Add($"worldLm{i}X"); f.Add($"worldLm{i}Y"); f.Add($"worldLm{i}Z"); }
            for (int i = 0; i < 21; i++) { f.Add($"normalizedLm{i}X"); f.Add($"normalizedLm{i}Y"); f.Add($"normalizedLm{i}Z"); }
            for (int i = 0; i < 10; i++) f.Add($"jointAngle{i}");
            f.Add("distanceRatio_ThumbTip_IndexTip");
            f.Add("distanceRatio_ThumbTip_MiddleTip");
            f.Add("distanceRatio_ThumbTip_RingTip");
            f.Add("distanceRatio_ThumbTip_PinkyTip");
            f.Add("distanceRatio_IndexTip_MiddleTip");
            f.Add("distanceRatio_IndexTip_RingTip");
            f.Add("distanceRatio_IndexTip_PinkyTip");
            f.Add("distanceRatio_MiddleTip_RingTip");
            f.Add("distanceRatio_MiddleTip_PinkyTip");
            f.Add("distanceRatio_RingTip_PinkyTip");
            f.Add("rootCurl_Index");
            f.Add("rootCurl_Middle");
            f.Add("rootCurl_Ring");
            f.Add("rootCurl_Pinky");
            return f.ToArray();
        }

        private static bool HeaderMatches(string[] actual, string[] expected)
        {
            if (actual.Length != expected.Length) return false;
            for (int i = 0; i < expected.Length; i++)
                if (actual[i] != expected[i]) return false;
            return true;
        }

        private static bool TryParseFiniteFloat(string s, out float v)
        {
            if (!float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v))
                return false;
            return float.IsFinite(v);
        }
    }
}
