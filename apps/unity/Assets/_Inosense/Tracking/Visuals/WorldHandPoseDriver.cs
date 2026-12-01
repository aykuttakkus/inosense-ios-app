using UnityEngine;

/// <summary>
/// Single runtime pose writer for world-landmark-driven hand rigging.
/// Runs after TrackingController (-10) and before RigBoneVisualizer (20).
/// Owns: scale application, wrist alignment, per-hand SMR split, bone rotations.
/// Does NOT draw markers/lines — that is RigBoneVisualizer's job.
/// </summary>
[DefaultExecutionOrder(10)]
public class WorldHandPoseDriver : MonoBehaviour
{
    [Header("Anchors (LeftRigAnchor / RightRigAnchor under Root)")]
    [SerializeField] internal Transform leftAnchor;
    [SerializeField] internal Transform rightAnchor;

    [Header("Rig roots — J_Left / J_Right (explicitly positioned each frame)")]
    [SerializeField] internal Transform leftRigRoot;
    [SerializeField] internal Transform rightRigRoot;

    [Header("Visual roots (toggled by this driver for per-hand visibility)")]
    [SerializeField] internal Transform leftVisualRoot;
    [SerializeField] internal Transform rightVisualRoot;

    [Header("Rig bones — 21 per side, MediaPipe order (bones[0] = J_Left_Hand / J_Right_Hand)")]
    [SerializeField] internal Transform[] leftBones  = new Transform[HandLandmarkId.Count];
    [SerializeField] internal Transform[] rightBones = new Transform[HandLandmarkId.Count];

    [Header("Display scale — sole owner; not applied elsewhere")]
    [SerializeField] internal float worldToDisplayScale = 25f;

    [Header("Pose smoothing")]
    [SerializeField] internal float lerpSpeed    = 15f;
    [SerializeField] internal float maxMoveSpeed = 25f;

    private WorldHandPoseSolver _leftSolver;
    private WorldHandPoseSolver _rightSolver;

    // Per-hand renderers created from the shared SMR in Awake.
    // Exposed internal for PlayMode tests.
    private SkinnedMeshRenderer _leftSMR;
    private SkinnedMeshRenderer _rightSMR;
    internal SkinnedMeshRenderer LeftSMR  => _leftSMR;
    internal SkinnedMeshRenderer RightSMR => _rightSMR;

    // World-space offset from rigRoot to bones[0] captured at rest pose (Awake).
    // Constant throughout lifetime since rigRoot.rotation is never driven by this component.
    private Vector3 _leftWristOffset;
    private Vector3 _rightWristOffset;

    // Injected by tests to skip Time.deltaTime.
    internal float _testDeltaTimeOverride;

    private const float MaxDeltaTime = 0.05f;

    private void Awake()
    {
        // Disable the rig's Animator so it does not fight our bone writes.
        // Moved from the removed legacy HandRigDriver.Awake (Spec-011 B2); this
        // component is now the sole rig driver and must own this setup.
        var animator = GetComponentInChildren<Animator>();
        if (animator != null) animator.enabled = false;

        _leftSolver  = new WorldHandPoseSolver();
        _rightSolver = new WorldHandPoseSolver();

        // Apply uniform rig scale — this component is the sole owner.
        if (leftRigRoot  != null) leftRigRoot.localScale  = Vector3.one * worldToDisplayScale;
        if (rightRigRoot != null) rightRigRoot.localScale = Vector3.one * worldToDisplayScale;

        // Capture wrist-bone → rig-root offsets AFTER scale is applied.
        // bones[0] = J_Left_Hand (child of J_Left); offset corrects wrist drift.
        _leftWristOffset  = CaptureWristOffset(leftRigRoot,  leftBones);
        _rightWristOffset = CaptureWristOffset(rightRigRoot, rightBones);

        // Split the asset's shared SMR into independent per-hand renderers.
        SetupSplitRenderers();

        Quaternion parentRot = transform.parent != null
            ? transform.parent.rotation
            : Quaternion.identity;

        _leftSolver.Initialize(leftBones,   parentRot);
        _rightSolver.Initialize(rightBones, parentRot);
    }

    private void LateUpdate()
    {
        float raw = _testDeltaTimeOverride > 0f ? _testDeltaTimeOverride : Time.deltaTime;
        float dt  = Mathf.Min(raw, MaxDeltaTime);

        var tc = TrackingController.Instance;
        TrackingFrame frame = tc != null ? tc.LastFrame : TrackingFrame.Stale;

        if (!frame.IsValid)
        {
            _leftSolver.ResetSafePose();
            _rightSolver.ResetSafePose();
            SetHandVisible(leftVisualRoot,  false);
            SetHandVisible(rightVisualRoot, false);
            if (_leftSMR  != null) _leftSMR.enabled  = false;
            if (_rightSMR != null) _rightSMR.enabled = false;
            return;
        }

        ApplyHand(frame.LeftHand,  leftAnchor,  leftRigRoot,  leftVisualRoot,  _leftSMR,
                  leftBones,  _leftSolver,  _leftWristOffset,  dt);
        ApplyHand(frame.RightHand, rightAnchor, rightRigRoot, rightVisualRoot, _rightSMR,
                  rightBones, _rightSolver, _rightWristOffset, dt);
    }

    private void ApplyHand(
        HandData            hand,
        Transform           anchor,
        Transform           rigRoot,
        Transform           visRoot,
        SkinnedMeshRenderer smr,
        Transform[]         bones,
        WorldHandPoseSolver solver,
        Vector3             wristOffset,
        float               dt)
    {
        if (!hand.IsTracked || hand.NormalizedLandmarks == null || hand.WorldLandmarks == null)
        {
            solver.ResetSafePose();
            SetHandVisible(visRoot, false);
            if (smr != null) smr.enabled = false;
            return;
        }

        if (!WorldHandDisplaySpace.TryBuildHandPoints(
                hand.NormalizedLandmarks, hand.WorldLandmarks, worldToDisplayScale,
                out Vector3 wristDisplay, out Vector3[] displayPoints))
        {
            SetHandVisible(visRoot, false);
            if (smr != null) smr.enabled = false;
            return;
        }

        SetHandVisible(visRoot, true);
        if (smr != null) smr.enabled = true;

        Vector3 wristWorld = transform.parent != null
            ? transform.parent.TransformPoint(wristDisplay)
            : wristDisplay;

        // Smooth-move anchor for visual position indicator.
        if (anchor != null)
        {
            Vector3 anchorTarget = Vector3.MoveTowards(anchor.position, wristWorld, maxMoveSpeed * dt);
            anchor.position = Vector3.Lerp(anchor.position, anchorTarget, dt * lerpSpeed);
        }

        // Position rig root so bones[0] (J_Left_Hand / J_Right_Hand) lands at wristWorld.
        // wristOffset = bones[0] - rigRoot at rest, constant because rigRoot.rotation is never driven.
        if (rigRoot != null)
        {
            Vector3 rigTarget = wristWorld - wristOffset;
            Vector3 rigSmooth = Vector3.MoveTowards(rigRoot.position, rigTarget, maxMoveSpeed * dt);
            rigRoot.position  = Vector3.Lerp(rigRoot.position, rigSmooth, dt * lerpSpeed);
        }

        // Solve bone rotations from wrist-relative display-space points.
        Quaternion parentRot = transform.parent != null
            ? transform.parent.rotation
            : Quaternion.identity;

        Quaternion[] rotations = solver.Solve(displayPoints, parentRot);

        if (bones == null) return;
        for (int i = 0; i < HandLandmarkId.Count; i++)
        {
            if (i >= bones.Length || bones[i] == null) continue;
            bones[i].rotation = Quaternion.Slerp(bones[i].rotation, rotations[i], dt * lerpSpeed);
        }
    }

    // ── Renderer split ────────────────────────────────────────────────────────

    /// <summary>
    /// Splits the asset's single shared SMR (both hands in one mesh) into two independent
    /// per-hand SkinnedMeshRenderers. Unused-side bone slots point to a dummy transform at
    /// y = -50000 so those vertices render far off-screen. Original SMR is disabled.
    /// </summary>
    private void SetupSplitRenderers()
    {
        if (_leftSMR != null) return;  // Guard against double setup.

        var original = GetComponentInChildren<SkinnedMeshRenderer>(true);
        if (original == null)
        {
            Debug.LogWarning("[WorldHandPoseDriver] No SkinnedMeshRenderer found — skipping renderer split.");
            return;
        }

        var origBones = original.bones;
        if (origBones == null || origBones.Length < 45)
        {
            Debug.LogWarning($"[WorldHandPoseDriver] Unexpected SMR bone count {origBones?.Length}; skipping split.");
            return;
        }

        // Dummy transform: vertices deformed to this bone render at y = -50000 (off-screen).
        var dummyGO = new GameObject("_BonesOff");
        dummyGO.transform.SetParent(transform, false);
        dummyGO.transform.position = new Vector3(0f, -50000f, 0f);
        Transform dummyOff = dummyGO.transform;

        // Left SMR: real Root (index 0) + J_Left subtree (indices 1–22); dummy for J_Right (23–44).
        var leftBoneArr = (Transform[])origBones.Clone();
        for (int i = 23; i < origBones.Length; i++)
            leftBoneArr[i] = dummyOff;

        // Right SMR: real Root (index 0) + J_Right subtree (23–44); dummy for J_Left (1–22).
        var rightBoneArr = (Transform[])origBones.Clone();
        for (int i = 1; i <= 22; i++)
            rightBoneArr[i] = dummyOff;

        // Parent each renderer under the matching visual root so deactivating the visual root
        // also deactivates the renderer (belt-and-suspenders with explicit .enabled control).
        Transform leftParent  = leftVisualRoot  != null ? leftVisualRoot  : transform;
        Transform rightParent = rightVisualRoot != null ? rightVisualRoot : transform;

        _leftSMR  = CreateHandRenderer("HandRenderer_L", leftParent,  original, leftBoneArr,  leftRigRoot);
        _rightSMR = CreateHandRenderer("HandRenderer_R", rightParent, original, rightBoneArr, rightRigRoot);

        original.enabled = false;  // Shared SMR replaced by per-hand renderers.
    }

    private static SkinnedMeshRenderer CreateHandRenderer(
        string              name,
        Transform           parent,
        SkinnedMeshRenderer source,
        Transform[]         bones,
        Transform           rootBone)
    {
        var go  = new GameObject(name);
        go.layer = source.gameObject.layer;
        go.transform.SetParent(parent, false);
        var smr = go.AddComponent<SkinnedMeshRenderer>();
        smr.sharedMesh          = source.sharedMesh;
        smr.sharedMaterial      = source.sharedMaterial;
        smr.bones               = bones;
        smr.rootBone            = rootBone;
        smr.updateWhenOffscreen = true;
        smr.enabled             = false;  // Enabled by ApplyHand on first valid frame.
        return smr;
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    private static Vector3 CaptureWristOffset(Transform rigRoot, Transform[] bones)
    {
        if (rigRoot == null || bones == null || bones.Length == 0 || bones[0] == null)
            return Vector3.zero;
        return bones[0].position - rigRoot.position;
    }

    private static void SetHandVisible(Transform visRoot, bool visible)
    {
        if (visRoot == null) return;
        if (visRoot.gameObject.activeSelf != visible)
            visRoot.gameObject.SetActive(visible);
    }
}
