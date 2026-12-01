using UnityEngine;

/// <summary>
/// Single authority for world-landmark → display-space conversion.
/// All callers (WorldHandVisualizer, WorldHandPoseDriver) MUST use this class.
/// No duplicate math elsewhere.
/// </summary>
public static class WorldHandDisplaySpace
{
    /// <summary>
    /// Converts MediaPipe world-landmark metres to TrackingSandbox display space.
    /// Identical to WorldHandVisualizer.WorldDeltaToDisplay (that method now delegates here).
    /// </summary>
    public static Vector3 WorldDeltaToDisplay(Vector3 delta, float scale) =>
        new Vector3(delta.x, -delta.y, -delta.z) * scale;

    /// <summary>
    /// Maps a normalized landmark (0..1 image space) to the display-space wrist anchor.
    /// Single authority for this transform; raw world preview and the rig both call this.
    /// Numerically identical to the legacy HandVisualizer.ApplyLegacyTransform formula.
    /// </summary>
    public static Vector3 ApplyLegacyTransform(Vector3 normalized) =>
        new Vector3(
            (normalized.x - 0.5f) * 10f,
            (normalized.y - 0.5f) * -10f,
            normalized.z * -1.5f
        );

    /// <summary>
    /// Builds the full 21-point display-space hand from normalized+world landmark arrays.
    /// wrist: absolute display position from normalized[0] via ApplyLegacyTransform.
    /// points[i]: wrist-relative display delta from WorldLandmarks.
    /// points[0] == Vector3.zero (wrist anchor is the reference).
    /// Returns false without touching out params if input is invalid/non-finite.
    /// </summary>
    public static bool TryBuildHandPoints(
        Vector3[] normalized,
        Vector3[] world,
        float scale,
        out Vector3 wrist,
        out Vector3[] points)
    {
        wrist  = Vector3.zero;
        points = null;

        if (normalized == null || world == null) return false;
        if (normalized.Length < HandLandmarkId.Count || world.Length < HandLandmarkId.Count)
            return false;

        for (int i = 0; i < HandLandmarkId.Count; i++)
        {
            if (!IsFiniteV(normalized[i]) || !IsFiniteV(world[i])) return false;
        }

        wrist = ApplyLegacyTransform(normalized[HandLandmarkId.Wrist]);

        Vector3 wristWorld = world[HandLandmarkId.Wrist];
        points = new Vector3[HandLandmarkId.Count];
        for (int i = 0; i < HandLandmarkId.Count; i++)
            points[i] = WorldDeltaToDisplay(world[i] - wristWorld, scale);
        // points[0] == (0,0,0) by construction

        return true;
    }

    public static bool IsFiniteV(Vector3 v) =>
        float.IsFinite(v.x) && float.IsFinite(v.y) && float.IsFinite(v.z);
}
