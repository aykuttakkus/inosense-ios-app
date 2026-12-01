using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace Inosense.Movement.Recording
{
    public sealed class TrackingRecordingSession
    {
        private const long MinSampleIntervalMs = 33;
        private static readonly TipPair[] _tipPairs =
        {
            new TipPair(4,  8,  "ThumbTip_IndexTip"),
            new TipPair(4, 12, "ThumbTip_MiddleTip"),
            new TipPair(4, 16, "ThumbTip_RingTip"),
            new TipPair(4, 20, "ThumbTip_PinkyTip"),
            new TipPair(8, 12, "IndexTip_MiddleTip"),
            new TipPair(8, 16, "IndexTip_RingTip"),
            new TipPair(8, 20, "IndexTip_PinkyTip"),
            new TipPair(12, 16, "MiddleTip_RingTip"),
            new TipPair(12, 20, "MiddleTip_PinkyTip"),
            new TipPair(16, 20, "RingTip_PinkyTip"),
        };

        private static readonly FingerFlexionFinger[] _fingerFlexionFingers =
        {
            FingerFlexionFinger.Index,
            FingerFlexionFinger.Middle,
            FingerFlexionFinger.Ring,
            FingerFlexionFinger.Pinky,
        };

        private readonly List<Sample> _samples = new List<Sample>();
        private readonly Stopwatch _clock = new Stopwatch();
        private readonly float[] _minimums = new float[10];
        private readonly float[] _maximums = new float[10];

        private long _lastSampleAtMs = -1;
        private float _minimumThumbIndexRatio;
        private float _maximumThumbIndexRatio;

        public bool IsRecording { get; private set; }
        public HandSide? LockedHandSide { get; private set; }
        public int SampleCount => _samples.Count;
        public IReadOnlyList<float> Minimums => _minimums;
        public IReadOnlyList<float> Maximums => _maximums;
        public float MinimumThumbIndexRatio => _minimumThumbIndexRatio;
        public float MaximumThumbIndexRatio => _maximumThumbIndexRatio;

        public void Start()
        {
            _samples.Clear();
            Array.Fill(_minimums, float.PositiveInfinity);
            Array.Fill(_maximums, float.NegativeInfinity);
            _minimumThumbIndexRatio = float.PositiveInfinity;
            _maximumThumbIndexRatio = float.NegativeInfinity;
            _lastSampleAtMs = -1;
            LockedHandSide = null;
            _clock.Restart();
            IsRecording = true;
        }

        public string StopAndBuildCsv()
        {
            if (!IsRecording) return null;

            IsRecording = false;
            _clock.Stop();
            return _samples.Count == 0 ? null : BuildCsv(_samples);
        }

        public bool TryRecord(HandData hand, HandSide handSide)
        {
            if (!IsRecording || !hand.IsTracked ||
                !NormalizedLandmarkDistance.HasFiniteLandmarks(hand.NormalizedLandmarks) ||
                !NormalizedLandmarkDistance.HasFiniteLandmarks(hand.WorldLandmarks)) return false;
            if (LockedHandSide.HasValue && LockedHandSide.Value != handSide) return false;

            float?[] angles = JointAngleCalculator.Compute(hand.WorldLandmarks);
            if (!HasTenValidAngles(angles)) return false;

            long nowMs = _clock.ElapsedMilliseconds;
            if (_lastSampleAtMs >= 0 && nowMs - _lastSampleAtMs < MinSampleIntervalMs) return false;

            LockedHandSide ??= handSide;
            _lastSampleAtMs = nowMs;
            var values = new float[10];
            for (int i = 0; i < values.Length; i++)
            {
                values[i] = angles[i]!.Value;
                _minimums[i] = Math.Min(_minimums[i], values[i]);
                _maximums[i] = Math.Max(_maximums[i], values[i]);
            }

            var ratios = new float?[_tipPairs.Length];
            for (int i = 0; i < _tipPairs.Length; i++)
            {
                var pair = _tipPairs[i];
                if (NormalizedLandmarkDistance.TryGetRatio(
                        hand.NormalizedLandmarks, pair.PointA, pair.PointB, out float ratio))
                    ratios[i] = ratio;
            }

            if (ratios[0].HasValue)
            {
                _minimumThumbIndexRatio = Math.Min(_minimumThumbIndexRatio, ratios[0].Value);
                _maximumThumbIndexRatio = Math.Max(_maximumThumbIndexRatio, ratios[0].Value);
            }

            var rootCurls = new float?[_fingerFlexionFingers.Length];
            for (int i = 0; i < _fingerFlexionFingers.Length; i++)
                rootCurls[i] = FingerFlexionLimitCalculator.ComputeAllFlexions(
                    _fingerFlexionFingers[i], hand.WorldLandmarks).mcp;

            _samples.Add(new Sample(nowMs, handSide, values, ratios, rootCurls,
                CloneLandmarks(hand.WorldLandmarks), CloneLandmarks(hand.NormalizedLandmarks)));
            return true;
        }

        public static bool HasTenValidAngles(float?[] angles)
        {
            if (angles == null || angles.Length < 10) return false;
            for (int i = 0; i < 10; i++)
                if (!angles[i].HasValue || !float.IsFinite(angles[i]!.Value)) return false;
            return true;
        }

        public static string BuildCsv(IReadOnlyList<Sample> samples)
        {
            if (samples == null || samples.Count == 0) return null;

            var builder = new StringBuilder("timestampMs,handSide");
            AppendLandmarkHeader(builder, "worldLm");
            AppendLandmarkHeader(builder, "normalizedLm");
            for (int i = 0; i < 10; i++) builder.Append($",jointAngle{i}");
            for (int i = 0; i < _tipPairs.Length; i++)
                builder.Append($",distanceRatio_{_tipPairs[i].Name}");
            for (int i = 0; i < _fingerFlexionFingers.Length; i++)
                builder.Append($",rootCurl_{_fingerFlexionFingers[i]}");
            builder.AppendLine();

            var culture = CultureInfo.InvariantCulture;
            foreach (Sample sample in samples)
            {
                builder.Append(sample.TimestampMs.ToString(culture));
                builder.Append(',');
                builder.Append(sample.HandSide == HandSide.Right ? "Right" : "Left");
                AppendLandmarks(builder, sample.WorldLandmarks, culture);
                AppendLandmarks(builder, sample.NormalizedLandmarks, culture);
                for (int i = 0; i < 10; i++)
                {
                    builder.Append(',');
                    builder.Append(sample.Angles[i].ToString("R", culture));
                }
                for (int i = 0; i < sample.TipRatios.Length; i++)
                    AppendNullable(builder, sample.TipRatios[i], culture);
                for (int i = 0; i < sample.RootCurls.Length; i++)
                    AppendNullable(builder, sample.RootCurls[i], culture);
                builder.AppendLine();
            }
            return builder.ToString();
        }

        private static Vector3[] CloneLandmarks(Vector3[] landmarks)
        {
            var copy = new Vector3[HandLandmarkId.Count];
            Array.Copy(landmarks, copy, HandLandmarkId.Count);
            return copy;
        }

        private static void AppendLandmarkHeader(StringBuilder builder, string prefix)
        {
            for (int i = 0; i < HandLandmarkId.Count; i++)
                builder.Append($",{prefix}{i}X,{prefix}{i}Y,{prefix}{i}Z");
        }

        private static void AppendLandmarks(StringBuilder builder, Vector3[] landmarks,
            CultureInfo culture)
        {
            for (int i = 0; i < HandLandmarkId.Count; i++)
            {
                var point = landmarks[i];
                builder.Append(',').Append(point.x.ToString("R", culture));
                builder.Append(',').Append(point.y.ToString("R", culture));
                builder.Append(',').Append(point.z.ToString("R", culture));
            }
        }

        private static void AppendNullable(StringBuilder builder, float? value, CultureInfo culture)
        {
            builder.Append(',');
            if (value.HasValue) builder.Append(value.Value.ToString("R", culture));
        }

        private readonly struct TipPair
        {
            public readonly int PointA;
            public readonly int PointB;
            public readonly string Name;

            public TipPair(int pointA, int pointB, string name)
            {
                PointA = pointA;
                PointB = pointB;
                Name = name;
            }
        }

        public readonly struct Sample
        {
            public readonly long TimestampMs;
            public readonly HandSide HandSide;
            public readonly float[] Angles;
            public readonly float?[] TipRatios;
            public readonly float?[] RootCurls;
            public readonly Vector3[] WorldLandmarks;
            public readonly Vector3[] NormalizedLandmarks;

            public Sample(long timestampMs, HandSide handSide, float[] angles, float?[] tipRatios,
                float?[] rootCurls, Vector3[] worldLandmarks, Vector3[] normalizedLandmarks)
            {
                TimestampMs = timestampMs;
                HandSide = handSide;
                Angles = angles;
                TipRatios = tipRatios;
                RootCurls = rootCurls;
                WorldLandmarks = worldLandmarks;
                NormalizedLandmarks = normalizedLandmarks;
            }
        }
    }
}
