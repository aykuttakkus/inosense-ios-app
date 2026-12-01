using UnityEngine;

/// <summary>
/// Pure C# per-side pose solver. No MonoBehaviour, no scene dependency.
/// Testable without a running Unity scene.
/// Takes wrist-relative display-space points (from WorldHandDisplaySpace)
/// and a parent-rotation that transforms display-space into world-space.
/// Returns 21 bone world-space rotations; falls back to last-safe on bad input.
/// </summary>
public class WorldHandPoseSolver
{
    private const float DirEpsilonSq = 1e-8f;
    private const float FlipDotGuard = -0.2f;

    private Quaternion[] _restRotations = new Quaternion[HandLandmarkId.Count];
    private Vector3[]    _restForwards  = new Vector3[HandLandmarkId.Count];
    private Quaternion   _restPalmBasis;
    private Quaternion   _restWristRot;
    private bool         _palmBasisValid;

    private readonly Quaternion[] _lastSafe = new Quaternion[HandLandmarkId.Count];
    private Vector3               _lastPalmNormal;

    public WorldHandPoseSolver()
    {
        for (int i = 0; i < HandLandmarkId.Count; i++)
            _lastSafe[i] = Quaternion.identity;
        _lastPalmNormal = Vector3.zero;
    }

    // ── Initialization ────────────────────────────────────────────────────────

    /// <summary>
    /// Initialize from live Unity bone transforms captured at rest pose.
    /// Call once from Awake before any Solve calls.
    /// </summary>
    public void Initialize(Transform[] bones, Quaternion parentRotation)
    {
        if (bones == null || bones.Length < HandLandmarkId.Count) return;

        for (int i = 0; i < HandLandmarkId.Count; i++)
            _restRotations[i] = bones[i] != null ? bones[i].rotation : Quaternion.identity;

        for (int i = 1; i < HandLandmarkId.Count; i++)
        {
            if (IsTip(i)) continue;
            int next = i + 1;
            if (next >= HandLandmarkId.Count || bones[i] == null || bones[next] == null) continue;
            Vector3 d = bones[next].position - bones[i].position;
            if (d.sqrMagnitude > DirEpsilonSq)
                _restForwards[i] = d.normalized;
        }

        _palmBasisValid = CapturePalmBasis(bones, out _restPalmBasis, out _restWristRot);
    }

    /// <summary>
    /// Test-friendly initializer — bypasses Transform dependency.
    /// </summary>
    public void InitializeWithValues(
        Quaternion[] restRotations,
        Vector3[]    restForwards,
        Quaternion   restPalmBasis,
        Quaternion   restWristRot,
        bool         palmBasisValid)
    {
        _restRotations  = restRotations;
        _restForwards   = restForwards;
        _restPalmBasis  = restPalmBasis;
        _restWristRot   = restWristRot;
        _palmBasisValid = palmBasisValid;
    }

    // ── Per-frame solve ───────────────────────────────────────────────────────

    /// <summary>
    /// Solve one frame. displayPoints[21] are wrist-relative display-space positions
    /// (displayPoints[0] == Vector3.zero). parentRotation converts display-space to world-space.
    /// Returns array of 21 world-space bone rotations. Invalid segments → last-safe.
    /// </summary>
    public Quaternion[] Solve(Vector3[] displayPoints, Quaternion parentRotation)
    {
        var result = new Quaternion[HandLandmarkId.Count];

        result[0] = SolveWrist(displayPoints, parentRotation);

        for (int i = 1; i < HandLandmarkId.Count; i++)
        {
            result[i] = IsTip(i)
                ? _lastSafe[i]
                : SolveBone(i, displayPoints, parentRotation);
        }

        return result;
    }

    /// <summary>Call when tracking for this side is lost so the flip guard resets.</summary>
    public void ResetSafePose()
    {
        _lastPalmNormal = Vector3.zero;
    }

    // ── Internal ──────────────────────────────────────────────────────────────

    private Quaternion SolveWrist(Vector3[] pts, Quaternion parentRot)
    {
        if (!_palmBasisValid || pts == null || pts.Length < HandLandmarkId.Count)
            return _lastSafe[0];

        Vector3 fwdLocal = pts[HandLandmarkId.MiddleMcp];
        Vector3 refLocal = pts[HandLandmarkId.IndexMcp] - pts[HandLandmarkId.PinkyMcp];

        if (!IsFiniteV(fwdLocal) || !IsFiniteV(refLocal) ||
            fwdLocal.sqrMagnitude < DirEpsilonSq || refLocal.sqrMagnitude < DirEpsilonSq)
            return _lastSafe[0];

        Vector3 worldFwd = (parentRot * fwdLocal).normalized;
        Vector3 worldRef = (parentRot * refLocal).normalized;

        Vector3 palmNormal = Vector3.Cross(worldFwd, worldRef);
        if (!IsFiniteV(palmNormal) || palmNormal.sqrMagnitude < DirEpsilonSq)
            return _lastSafe[0];
        palmNormal = palmNormal.normalized;

        // Flip guard: reject sudden reversal (e.g., hand flip artifact)
        if (_lastPalmNormal != Vector3.zero && Vector3.Dot(palmNormal, _lastPalmNormal) < FlipDotGuard)
            return _lastSafe[0];
        _lastPalmNormal = palmNormal;

        Vector3 up = Vector3.Cross(palmNormal, worldFwd);
        if (!IsFiniteV(up) || up.sqrMagnitude < DirEpsilonSq) return _lastSafe[0];
        up = up.normalized;

        Quaternion liveBasis = Quaternion.LookRotation(worldFwd, up);
        if (!IsFiniteQ(liveBasis)) return _lastSafe[0];

        Quaternion rotation = liveBasis * Quaternion.Inverse(_restPalmBasis) * _restWristRot;
        if (!IsFiniteQ(rotation)) return _lastSafe[0];

        _lastSafe[0] = rotation;
        return rotation;
    }

    private Quaternion SolveBone(int i, Vector3[] pts, Quaternion parentRot)
    {
        if (pts == null || pts.Length < HandLandmarkId.Count) return _lastSafe[i];

        Vector3 localDir = pts[i + 1] - pts[i];
        if (!IsFiniteV(localDir) || localDir.sqrMagnitude < DirEpsilonSq)
            return _lastSafe[i];

        Vector3 worldDir  = (parentRot * localDir).normalized;
        Vector3 restFwd   = _restForwards != null && i < _restForwards.Length
            ? _restForwards[i]
            : Vector3.forward;

        if (restFwd.sqrMagnitude < DirEpsilonSq) return _lastSafe[i];

        Quaternion delta = Quaternion.FromToRotation(restFwd, worldDir);
        if (!IsFiniteQ(delta)) return _lastSafe[i];

        Quaternion restRot = _restRotations != null && i < _restRotations.Length
            ? _restRotations[i]
            : Quaternion.identity;

        Quaternion rotation = delta * restRot;
        if (!IsFiniteQ(rotation)) return _lastSafe[i];

        _lastSafe[i] = rotation;
        return rotation;
    }

    private static bool CapturePalmBasis(Transform[] bones, out Quaternion palmBasis, out Quaternion wristRot)
    {
        palmBasis = Quaternion.identity;
        wristRot  = Quaternion.identity;

        if (bones == null || bones.Length < HandLandmarkId.Count) return false;
        if (bones[0] == null || bones[5] == null || bones[9] == null || bones[17] == null)
            return false;

        wristRot = bones[0].rotation;

        Vector3 fwd = bones[9].position - bones[0].position;
        if (fwd.sqrMagnitude < DirEpsilonSq) return false;
        fwd = fwd.normalized;

        Vector3 palmRef = bones[5].position - bones[17].position;
        if (palmRef.sqrMagnitude < DirEpsilonSq) return false;
        palmRef = palmRef.normalized;

        Vector3 normal = Vector3.Cross(fwd, palmRef);
        if (!IsFiniteV(normal) || normal.sqrMagnitude < DirEpsilonSq) return false;
        normal = normal.normalized;

        Vector3 up = Vector3.Cross(normal, fwd);
        if (!IsFiniteV(up) || up.sqrMagnitude < DirEpsilonSq) return false;
        up = up.normalized;

        palmBasis = Quaternion.LookRotation(fwd, up);
        return IsFiniteQ(palmBasis);
    }

    private static bool IsTip(int i) =>
        i == HandLandmarkId.ThumbTip  ||
        i == HandLandmarkId.IndexTip  ||
        i == HandLandmarkId.MiddleTip ||
        i == HandLandmarkId.RingTip   ||
        i == HandLandmarkId.PinkyTip;

    private static bool IsFiniteV(Vector3 v) =>
        float.IsFinite(v.x) && float.IsFinite(v.y) && float.IsFinite(v.z);

    private static bool IsFiniteQ(Quaternion q) =>
        float.IsFinite(q.x) && float.IsFinite(q.y) && float.IsFinite(q.z) && float.IsFinite(q.w);
}
