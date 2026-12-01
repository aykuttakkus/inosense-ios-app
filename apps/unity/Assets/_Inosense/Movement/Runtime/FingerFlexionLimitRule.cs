using System;
using UnityEngine;

namespace Inosense.Movement
{
    public enum FingerFlexionFinger { Index, Middle, Ring, Pinky }

    [Serializable]
    public struct FingerFlexionLimitRule
    {
        public FingerFlexionFinger finger;
        public float mcpMax;
        public float pipMax;
        public float dipMax;
    }

    // Single shared calculator used by both Editor and Runtime.
    // MCP flexion = Avuç/Wrist → 0 → 1
    // PIP flexion = 0 → 1 → 2
    // DIP flexion = 1 → 2 → 3
    // Rule passes when all three measured flexions are <= their respective max.
    public static class FingerFlexionLimitCalculator
    {
        // Wrist, MCP, PIP, DIP, Tip indices per finger.
        private static readonly (int A, int B, int C, int D, int E)[] _quintets =
        {
            (0,  5,  6,  7,  8),  // Index:  Wrist→IndexMCP→IndexPIP→IndexDIP→IndexTip
            (0,  9, 10, 11, 12),  // Middle: Wrist→MiddleMCP→MiddlePIP→MiddleDIP→MiddleTip
            (0, 13, 14, 15, 16),  // Ring:   Wrist→RingMCP→RingPIP→RingDIP→RingTip
            (0, 17, 18, 19, 20),  // Pinky:  Wrist→PinkyMCP→PinkyPIP→PinkyDIP→PinkyTip
        };

        // Returns (mcp, pip, dip) flexion values for the selected finger.
        public static (float? mcp, float? pip, float? dip) ComputeAllFlexions(
            FingerFlexionFinger finger, Vector3[] worldLandmarks)
        {
            if (worldLandmarks == null || worldLandmarks.Length < 21)
                return (null, null, null);
            var (a, b, c, d, e) = _quintets[(int)finger];
            return (
                JointAngleCalculator.Flexion(worldLandmarks[a], worldLandmarks[b], worldLandmarks[c]),
                JointAngleCalculator.Flexion(worldLandmarks[b], worldLandmarks[c], worldLandmarks[d]),
                JointAngleCalculator.Flexion(worldLandmarks[c], worldLandmarks[d], worldLandmarks[e])
            );
        }

        public static bool Evaluate(FingerFlexionLimitRule rule, Vector3[] worldLandmarks)
        {
            var (mcp, pip, dip) = ComputeAllFlexions(rule.finger, worldLandmarks);
            if (!mcp.HasValue || !pip.HasValue || !dip.HasValue) return false;
            return mcp.Value <= rule.mcpMax
                && pip.Value <= rule.pipMax
                && dip.Value <= rule.dipMax;
        }

        // All-three-zero is treated as missing/legacy data — rejected as invalid.
        public static bool IsValid(FingerFlexionLimitRule rule)
        {
            if (rule.mcpMax == 0f && rule.pipMax == 0f && rule.dipMax == 0f) return false;
            return rule.mcpMax >= 0f && float.IsFinite(rule.mcpMax)
                && rule.pipMax >= 0f && float.IsFinite(rule.pipMax)
                && rule.dipMax >= 0f && float.IsFinite(rule.dipMax);
        }
    }
}
