using System;
using UnityEngine;

namespace Inosense.Movement
{
    public enum JointAngleId
    {
        ThumbMCP  = 0,
        ThumbIP   = 1,
        IndexPIP  = 2,
        IndexDIP  = 3,
        MiddlePIP = 4,
        MiddleDIP = 5,
        RingPIP   = 6,
        RingDIP   = 7,
        PinkyPIP  = 8,
        PinkyDIP  = 9,
    }

    public static class JointAngleCalculator
    {
        // Landmark index triplets (A, B, C) for each JointAngleId.
        // Flexion = 180 - interior_angle(A-B-C). Straight = 0 degrees, flexed increases.
        private static readonly (int A, int B, int C)[] _triplets =
        {
            (1,  2,  3),   // ThumbMCP
            (2,  3,  4),   // ThumbIP
            (5,  6,  7),   // IndexPIP
            (6,  7,  8),   // IndexDIP
            (9,  10, 11),  // MiddlePIP
            (10, 11, 12),  // MiddleDIP
            (13, 14, 15),  // RingPIP
            (14, 15, 16),  // RingDIP
            (17, 18, 19),  // PinkyPIP
            (18, 19, 20),  // PinkyDIP
        };

        private const float MinSegmentLength = 1e-4f;

        /// <summary>
        /// Computes all 10 canonical flexion angles from a 21-landmark world-coordinate array.
        /// Returns null per slot when geometry is invalid (NaN, Inf, degenerate segment).
        /// </summary>
        public static float?[] Compute(Vector3[] landmarks)
        {
            var result = new float?[10];
            if (landmarks == null || landmarks.Length < 21) return result;

            for (int i = 0; i < 10; i++)
            {
                var (a, b, c) = _triplets[i];
                result[i] = Flexion(landmarks[a], landmarks[b], landmarks[c]);
            }
            return result;
        }

        /// <summary>
        /// Computes a single flexion angle for the given joint ID.
        /// Returns null when geometry is invalid.
        /// </summary>
        public static float? Compute(JointAngleId id, Vector3[] landmarks)
        {
            if (landmarks == null || landmarks.Length < 21) return null;
            var (a, b, c) = _triplets[(int)id];
            return Flexion(landmarks[a], landmarks[b], landmarks[c]);
        }

        public static float? Flexion(Vector3 a, Vector3 b, Vector3 c)
        {
            if (!IsFinite(a) || !IsFinite(b) || !IsFinite(c)) return null;

            Vector3 ab = a - b;
            Vector3 cb = c - b;

            if (ab.magnitude < MinSegmentLength || cb.magnitude < MinSegmentLength) return null;

            Vector3 u = ab.normalized;
            Vector3 v = cb.normalized;

            float dot = Mathf.Clamp(Vector3.Dot(u, v), -1f, 1f);
            float interior = Mathf.Acos(dot) * Mathf.Rad2Deg;
            float flexion = Mathf.Clamp(180f - interior, 0f, 180f);

            if (!float.IsFinite(flexion)) return null;
            return flexion;
        }

        private static bool IsFinite(Vector3 v) =>
            float.IsFinite(v.x) && float.IsFinite(v.y) && float.IsFinite(v.z);
    }
}
