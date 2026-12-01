// T008 — PlayMode integration: canonical TrackingVisualizer prefab instantiated,
//         driver writes rig bones, RigBoneVisualizer markers/lines track bones ≤0.0001f.
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor;
#endif

public class WorldHandRigIntegrationTests
{
    private static readonly BindingFlags AnyInst =
        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

    private const string PrefabPath =
        "Assets/_Inosense/Tracking/Prefabs/TrackingVisualizer.prefab";

    private TrackingController  _tc;
    private GameObject          _prefabInstance;
    private WorldHandPoseDriver _driver;
    private RigBoneVisualizer   _rbv;
    private Transform[]         _leftBones;
    private Transform[]         _rightBones;

    // ── Setup / Teardown ──────────────────────────────────────────────────────

    [UnitySetUp]
    public IEnumerator SetUp()
    {
        // Destroy any stale TC singleton from prior tests.
        if (TrackingController.Instance != null)
        {
            Object.Destroy(TrackingController.Instance.gameObject);
            yield return null;
        }
        var extras = Object.FindObjectsByType<TrackingController>(
            FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (var e in extras) Object.Destroy(e.gameObject);
        if (extras.Length > 0) yield return null;

        // Create TC singleton.
        var tcGo = new GameObject("TC");
        _tc = tcGo.AddComponent<TrackingController>();
        typeof(TrackingController)
            .GetMethod("Awake", BindingFlags.NonPublic | BindingFlags.Instance)
            ?.Invoke(_tc, null);

        // Instantiate canonical prefab. AssetDatabase is available in Editor (PlayMode runner
        // runs inside the Unity Editor, so UNITY_EDITOR is always defined here).
#if UNITY_EDITOR
        var prefabAsset = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
#else
        GameObject prefabAsset = null;
#endif
        Assert.IsNotNull(prefabAsset, $"TrackingVisualizer prefab not found at: {PrefabPath}");
        _prefabInstance = Object.Instantiate(prefabAsset);

        // Awake has fired synchronously; serialized fields are populated.
        _driver = _prefabInstance.GetComponentInChildren<WorldHandPoseDriver>(true);
        Assert.IsNotNull(_driver, "WorldHandPoseDriver not found in prefab");

        _rbv = _prefabInstance.GetComponentInChildren<RigBoneVisualizer>(true);
        Assert.IsNotNull(_rbv, "RigBoneVisualizer not found in prefab");

        _leftBones  = (Transform[])typeof(WorldHandPoseDriver)
            .GetField("leftBones", AnyInst).GetValue(_driver);
        _rightBones = (Transform[])typeof(WorldHandPoseDriver)
            .GetField("rightBones", AnyInst).GetValue(_driver);
        Assert.That(_leftBones,  Has.Length.EqualTo(HandLandmarkId.Count), "leftBones must have 21 elements");
        Assert.That(_rightBones, Has.Length.EqualTo(HandLandmarkId.Count), "rightBones must have 21 elements");

        // Fix dt so smoothing is deterministic across test machines.
        typeof(WorldHandPoseDriver)
            .GetField("_testDeltaTimeOverride", AnyInst).SetValue(_driver, 0.05f);

        // First frame: Start() fires (RigBoneVisualizer creates markers),
        // TC sees stale → Driver hides sides → Visualizer hides markers.
        yield return null;
    }

    [UnityTearDown]
    public IEnumerator TearDown()
    {
        if (_tc             != null) Object.Destroy(_tc.gameObject);
        if (_prefabInstance != null) Object.Destroy(_prefabInstance);
        yield return null;
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    private Transform LeftVisualRoot =>
        (Transform)typeof(WorldHandPoseDriver)
            .GetField("leftVisualRoot", AnyInst).GetValue(_driver);

    private Transform RightVisualRoot =>
        (Transform)typeof(WorldHandPoseDriver)
            .GetField("rightVisualRoot", AnyInst).GetValue(_driver);

    // Per-hand split renderers (created in Awake, accessed via reflection).
    private SkinnedMeshRenderer LeftSMR =>
        (SkinnedMeshRenderer)typeof(WorldHandPoseDriver)
            .GetField("_leftSMR", AnyInst).GetValue(_driver);

    private SkinnedMeshRenderer RightSMR =>
        (SkinnedMeshRenderer)typeof(WorldHandPoseDriver)
            .GetField("_rightSMR", AnyInst).GetValue(_driver);

    // Markers are direct children of _rbv.transform, created in Start().
    private Transform GetMarker(string side, int i) =>
        _rbv.transform.Find($"RigMarker_{side}_{i:00}");

    // Lines are direct children of _rbv.transform, created in Start().
    private LineRenderer GetLine(string side, int i) =>
        _rbv.transform.Find($"RigLine_{side}_{i:00}")?.GetComponent<LineRenderer>();

    private static readonly (int a, int b)[] Connections = {
        (0,1),(1,2),(2,3),(3,4),(0,5),(5,6),(6,7),(7,8),
        (0,9),(9,10),(10,11),(11,12),(0,13),(13,14),(14,15),(15,16),
        (0,17),(17,18),(18,19),(19,20),(5,9),(9,13),(13,17)
    };

    private static Vector3[] MakeNorm() =>
        Fill(new Vector3[HandLandmarkId.Count], new Vector3(0.5f, 0.5f, 0));

    private static Vector3[] MakeWorld() =>
        Fill(new Vector3[HandLandmarkId.Count], Vector3.zero);

    private static Vector3[] Fill(Vector3[] a, Vector3 v)
    {
        for (int i = 0; i < a.Length; i++) a[i] = v + new Vector3(i * 0.005f, 0, 0);
        return a;
    }

    private static Vector3[] MakeThumbCurlWorld()
    {
        var w = new Vector3[HandLandmarkId.Count];
        for (int i = 0; i < HandLandmarkId.Count; i++) w[i] = new Vector3(i * 0.005f, 0, 0);
        // Thumb curled: joints 1-4 have increasing z-world offset.
        // WorldDeltaToDisplay maps z → -z, so this tests depth-direction preservation.
        w[1] = new Vector3(0.02f,  0.02f, 0.05f);
        w[2] = new Vector3(0.04f,  0.01f, 0.08f);
        w[3] = new Vector3(0.05f, -0.01f, 0.10f);
        w[4] = new Vector3(0.04f, -0.03f, 0.09f);
        return w;
    }

    private static float[] BuildBuffer(
        bool leftTracked, bool rightTracked,
        Vector3[] leftNorm,  Vector3[] leftWorld,
        Vector3[] rightNorm, Vector3[] rightWorld)
    {
        var buf = new float[BufferLayout.Size];
        buf[BufferLayout.LeftHandTracked]  = leftTracked  ? 1f : 0f;
        buf[BufferLayout.RightHandTracked] = rightTracked ? 1f : 0f;
        for (int i = 0; i < HandLandmarkId.Count; i++)
        {
            buf[BufferLayout.LeftNormLm   + i * 3 + 0] = leftNorm[i].x;
            buf[BufferLayout.LeftNormLm   + i * 3 + 1] = leftNorm[i].y;
            buf[BufferLayout.LeftNormLm   + i * 3 + 2] = leftNorm[i].z;
            buf[BufferLayout.LeftWorldLm  + i * 3 + 0] = leftWorld[i].x;
            buf[BufferLayout.LeftWorldLm  + i * 3 + 1] = leftWorld[i].y;
            buf[BufferLayout.LeftWorldLm  + i * 3 + 2] = leftWorld[i].z;
            buf[BufferLayout.RightNormLm  + i * 3 + 0] = rightNorm[i].x;
            buf[BufferLayout.RightNormLm  + i * 3 + 1] = rightNorm[i].y;
            buf[BufferLayout.RightNormLm  + i * 3 + 2] = rightNorm[i].z;
            buf[BufferLayout.RightWorldLm + i * 3 + 0] = rightWorld[i].x;
            buf[BufferLayout.RightWorldLm + i * 3 + 1] = rightWorld[i].y;
            buf[BufferLayout.RightWorldLm + i * 3 + 2] = rightWorld[i].z;
        }
        return buf;
    }

    private void AssertMarkersMatchBones(string side, Transform[] bones)
    {
        for (int i = 0; i < HandLandmarkId.Count; i++)
        {
            var marker = GetMarker(side, i);
            Assert.IsNotNull(marker, $"RigMarker_{side}_{i:00} not found under RigBonePreview");
            float d = Vector3.Distance(marker.position, bones[i].position);
            Assert.That(d, Is.LessThanOrEqualTo(0.0001f),
                $"RigMarker_{side}_{i:00} pos {marker.position} != bone[{i}] {bones[i].position} (d={d:F6})");
        }
    }

    private void AssertLinesMatchBones(string side, Transform[] bones)
    {
        for (int i = 0; i < Connections.Length; i++)
        {
            var lr = GetLine(side, i);
            Assert.IsNotNull(lr, $"RigLine_{side}_{i:00} LineRenderer not found");
            (int a, int b) = Connections[i];
            float d0 = Vector3.Distance(lr.GetPosition(0), bones[a].position);
            float d1 = Vector3.Distance(lr.GetPosition(1), bones[b].position);
            Assert.That(d0, Is.LessThanOrEqualTo(0.0001f),
                $"RigLine_{side}_{i:00} start {lr.GetPosition(0)} != bone[{a}] {bones[a].position} (d={d0:F6})");
            Assert.That(d1, Is.LessThanOrEqualTo(0.0001f),
                $"RigLine_{side}_{i:00} end {lr.GetPosition(1)} != bone[{b}] {bones[b].position} (d={d1:F6})");
        }
    }

    // ── Visibility tests ──────────────────────────────────────────────────────

    [UnityTest]
    public IEnumerator StaleFrame_HidesBothSides()
    {
        _tc.InjectStale();
        yield return null;
        Assert.IsFalse(LeftVisualRoot.gameObject.activeSelf,  "Left must hide on stale");
        Assert.IsFalse(RightVisualRoot.gameObject.activeSelf, "Right must hide on stale");
    }

    [UnityTest]
    public IEnumerator LeftTracked_ShowsLeft_HidesRight()
    {
        var buf = BuildBuffer(true, false, MakeNorm(), MakeWorld(), MakeNorm(), MakeWorld());
        _tc.InjectFrame(buf, 1);
        yield return null; // PlayMode test coroutine frame synchronization (yield 1)
        yield return null; // Driver.LateUpdate reads valid LastFrame → shows visual (yield 2)
        Assert.IsTrue(LeftVisualRoot.gameObject.activeSelf,   "Left must show when tracked");
        Assert.IsFalse(RightVisualRoot.gameObject.activeSelf, "Right must hide when untracked");
    }

    [UnityTest]
    public IEnumerator RightTracked_ShowsRight_HidesLeft()
    {
        var buf = BuildBuffer(false, true, MakeNorm(), MakeWorld(), MakeNorm(), MakeWorld());
        _tc.InjectFrame(buf, 1);
        yield return null; // PlayMode test coroutine frame synchronization (yield 1)
        yield return null; // Driver.LateUpdate reads valid LastFrame → shows visual (yield 2)
        Assert.IsFalse(LeftVisualRoot.gameObject.activeSelf,  "Left must hide when untracked");
        Assert.IsTrue(RightVisualRoot.gameObject.activeSelf,  "Right must show when tracked");
    }

    [UnityTest]
    public IEnumerator NaNWorldLandmarks_DoesNotThrow_AndHidesSide()
    {
        var world = MakeWorld();
        world[0] = new Vector3(float.NaN, 0, 0);
        var buf = BuildBuffer(true, false, MakeNorm(), world, MakeNorm(), MakeWorld());
        _tc.InjectFrame(buf, 1);
        yield return null; // PlayMode test coroutine frame synchronization (yield 1)
        yield return null; // Driver.LateUpdate: TryBuildHandPoints rejects NaN → hides side (yield 2)
        Assert.IsFalse(LeftVisualRoot.gameObject.activeSelf, "NaN input must hide the side");
    }

    [UnityTest]
    public IEnumerator BothTracked_BothVisible()
    {
        var buf = BuildBuffer(true, true, MakeNorm(), MakeWorld(), MakeNorm(), MakeWorld());
        _tc.InjectFrame(buf, 1);
        yield return null; // PlayMode test coroutine frame synchronization (yield 1)
        yield return null; // Driver.LateUpdate reads valid LastFrame → shows both sides (yield 2)
        Assert.IsTrue(LeftVisualRoot.gameObject.activeSelf,  "Left must be visible when tracked");
        Assert.IsTrue(RightVisualRoot.gameObject.activeSelf, "Right must be visible when tracked");
    }

    [UnityTest]
    public IEnumerator AfterValidFrame_AllBoneRotations_AreFinite()
    {
        var buf = BuildBuffer(true, true, MakeNorm(), MakeWorld(), MakeNorm(), MakeWorld());
        _tc.InjectFrame(buf, 1);
        yield return null; // PlayMode test coroutine frame synchronization (yield 1)
        yield return null; // Driver.LateUpdate applies bone rotations (yield 2)
        for (int i = 0; i < HandLandmarkId.Count; i++)
        {
            Quaternion q = _leftBones[i].rotation;
            Assert.IsTrue(float.IsFinite(q.x) && float.IsFinite(q.y) &&
                          float.IsFinite(q.z) && float.IsFinite(q.w),
                $"leftBones[{i}] rotation non-finite: {q}");
        }
    }

    [UnityTest]
    public IEnumerator DriverAndVisualizerExist_InScene_WithoutError()
    {
        yield return null;
        Assert.IsNotNull(_driver, "WorldHandPoseDriver must exist in prefab");
        Assert.IsNotNull(_rbv,    "RigBoneVisualizer must exist in prefab");
    }

    [UnityTest]
    public IEnumerator NewDriver_DrivesBothSides_WithNoLegacyWriter()
    {
        // Legacy HandRigDriver kaldırıldı (Spec-011 B2); WorldHandPoseDriver tek rig sürücüsüdür.
        var buf = BuildBuffer(true, true, MakeNorm(), MakeWorld(), MakeNorm(), MakeWorld());
        _tc.InjectFrame(buf, 1);
        yield return null; // PlayMode test coroutine frame synchronization (yield 1)
        yield return null; // Driver.LateUpdate reads valid LastFrame (yield 2)
        Assert.IsTrue(LeftVisualRoot.gameObject.activeSelf);
        Assert.IsTrue(RightVisualRoot.gameObject.activeSelf);
    }

    // ── Canonical marker/line ≤0.0001f position assertions ───────────────────

    [UnityTest]
    public IEnumerator LeftHand_AllMarkersAndLines_MatchRigBones()
    {
        var buf = BuildBuffer(true, false, MakeNorm(), MakeWorld(), MakeNorm(), MakeWorld());
        _tc.InjectFrame(buf, 1);
        yield return null; // PlayMode test coroutine frame synchronization (yield 1)
        yield return null; // Driver.LateUpdate → bones set; Visualizer.LateUpdate → markers set (yield 2)
        AssertMarkersMatchBones("L", _leftBones);
        AssertLinesMatchBones("L", _leftBones);
    }

    [UnityTest]
    public IEnumerator RightHand_AllMarkersAndLines_MatchRigBones()
    {
        var buf = BuildBuffer(false, true, MakeNorm(), MakeWorld(), MakeNorm(), MakeWorld());
        _tc.InjectFrame(buf, 1);
        yield return null; // PlayMode test coroutine frame synchronization (yield 1)
        yield return null; // Driver.LateUpdate → bones set; Visualizer.LateUpdate → markers set (yield 2)
        AssertMarkersMatchBones("R", _rightBones);
        AssertLinesMatchBones("R", _rightBones);
    }

    [UnityTest]
    public IEnumerator BothHands_AllMarkersAndLines_MatchRigBones()
    {
        var buf = BuildBuffer(true, true, MakeNorm(), MakeWorld(), MakeNorm(), MakeWorld());
        _tc.InjectFrame(buf, 1);
        yield return null; // PlayMode test coroutine frame synchronization (yield 1)
        yield return null; // Driver.LateUpdate → bones set; Visualizer.LateUpdate → markers set (yield 2)
        AssertMarkersMatchBones("L", _leftBones);
        AssertLinesMatchBones("L",   _leftBones);
        AssertMarkersMatchBones("R", _rightBones);
        AssertLinesMatchBones("R",   _rightBones);
    }

    // ── Scenario tests ────────────────────────────────────────────────────────

    [UnityTest]
    public IEnumerator ThumbCurl_PreservesWorldDepthDirection_AllBonesFinite_MarkersMatchBones()
    {
        var world = MakeThumbCurlWorld();
        var buf = BuildBuffer(true, false, MakeNorm(), world, MakeNorm(), MakeWorld());
        _tc.InjectFrame(buf, 1);
        yield return null; // PlayMode test coroutine frame synchronization (yield 1)
        yield return null; // Driver.LateUpdate applies thumb-curl pose (yield 2)

        // All bone rotations must be finite after a thumb-curl frame.
        for (int i = 0; i < HandLandmarkId.Count; i++)
        {
            Quaternion q = _leftBones[i].rotation;
            Assert.IsTrue(float.IsFinite(q.x) && float.IsFinite(q.y) &&
                          float.IsFinite(q.z) && float.IsFinite(q.w),
                $"Thumb-curl: leftBones[{i}] rotation non-finite: {q}");
        }

        // Markers must still track bones.
        AssertMarkersMatchBones("L", _leftBones);
        AssertLinesMatchBones("L",   _leftBones);
    }

    [UnityTest]
    public IEnumerator TrackingLoss_ThenReacquisition_DoesNotProduceNonFinitePose()
    {
        // 1. Valid frame → bones driven.
        var buf = BuildBuffer(true, false, MakeNorm(), MakeWorld(), MakeNorm(), MakeWorld());
        _tc.InjectFrame(buf, 1);
        yield return null;
        yield return null;

        // 2. Tracking loss → side hidden.
        _tc.InjectStale();
        yield return null; // PlayMode test coroutine frame synchronization (yield 1)
        yield return null; // Driver.LateUpdate reads stale LastFrame → hides side (yield 2)
        Assert.IsFalse(LeftVisualRoot.gameObject.activeSelf, "Must hide on tracking loss");

        // 3. Reacquisition → side visible, all rotations finite, markers match bones.
        _tc.InjectFrame(buf, 2);
        yield return null; // PlayMode test coroutine frame synchronization (yield 1)
        yield return null; // Driver.LateUpdate reads reacquired frame (yield 2)
        Assert.IsTrue(LeftVisualRoot.gameObject.activeSelf, "Must show on reacquisition");
        for (int i = 0; i < HandLandmarkId.Count; i++)
        {
            Quaternion q = _leftBones[i].rotation;
            Assert.IsTrue(float.IsFinite(q.x) && float.IsFinite(q.y) &&
                          float.IsFinite(q.z) && float.IsFinite(q.w),
                $"Reacquisition: leftBones[{i}] non-finite: {q}");
        }
        AssertMarkersMatchBones("L", _leftBones);
        AssertLinesMatchBones("L",   _leftBones);
    }

    [UnityTest]
    public IEnumerator FirstDrivenFrame_MarkersMatchBones_NotOneFrameBehind()
    {
        // The very first valid frame must produce markers matching bones immediately —
        // not lagging one frame behind due to ordering issues.
        var buf = BuildBuffer(true, false, MakeNorm(), MakeWorld(), MakeNorm(), MakeWorld());
        _tc.InjectFrame(buf, 1);
        yield return null; // PlayMode test coroutine frame synchronization (yield 1)
        yield return null; // Driver.LateUpdate → Visualizer.LateUpdate → markers match bones (yield 2)
        AssertMarkersMatchBones("L", _leftBones);
        AssertLinesMatchBones("L",   _leftBones);
    }

    // EndToEnd_NoLegacyPoseWriterIsEnabled kaldırıldı: legacy HandRigDriver sınıfı
    // Spec-011 B2'de tamamen silindiği için "disabled" iddiası konusuzdur; yokluğu
    // TrackingVisualizerPrefabTests (NoMissingScripts + rig kurulumu) doğrular.

    // ── Renderer split tests ──────────────────────────────────────────────────

    [UnityTest]
    public IEnumerator SplitRenderers_Created_InAwake()
    {
        yield return null;
        Assert.IsNotNull(LeftSMR,  "LeftSMR must be created in Awake");
        Assert.IsNotNull(RightSMR, "RightSMR must be created in Awake");
    }

    [UnityTest]
    public IEnumerator SplitRenderers_HaveUpdateWhenOffscreen()
    {
        yield return null;
        Assert.IsTrue(LeftSMR.updateWhenOffscreen,  "LeftSMR.updateWhenOffscreen must be true");
        Assert.IsTrue(RightSMR.updateWhenOffscreen, "RightSMR.updateWhenOffscreen must be true");
    }

    [UnityTest]
    public IEnumerator OriginalSharedSMR_IsDisabledAfterSplit()
    {
        yield return null;
        var allSMRs = _driver.GetComponentsInChildren<SkinnedMeshRenderer>(true);
        foreach (var smr in allSMRs)
            if (smr != LeftSMR && smr != RightSMR)
                Assert.IsFalse(smr.enabled,
                    $"Original SMR on '{smr.gameObject.name}' must be disabled after split");
    }

    [UnityTest]
    public IEnumerator LeftSMR_IsChildOfLeftVisualRoot()
    {
        yield return null;
        var leftVisRoot = (Transform)typeof(WorldHandPoseDriver)
            .GetField("leftVisualRoot", AnyInst).GetValue(_driver);
        Assert.IsNotNull(leftVisRoot, "leftVisualRoot must be wired");
        Assert.IsTrue(LeftSMR.transform.IsChildOf(leftVisRoot),
            "LeftSMR must be parented under leftVisualRoot");
    }

    [UnityTest]
    public IEnumerator RightSMR_IsChildOfRightVisualRoot()
    {
        yield return null;
        var rightVisRoot = (Transform)typeof(WorldHandPoseDriver)
            .GetField("rightVisualRoot", AnyInst).GetValue(_driver);
        Assert.IsNotNull(rightVisRoot, "rightVisualRoot must be wired");
        Assert.IsTrue(RightSMR.transform.IsChildOf(rightVisRoot),
            "RightSMR must be parented under rightVisualRoot");
    }

    [UnityTest]
    public IEnumerator LeftTracked_LeftSMR_Enabled_RightSMR_Disabled()
    {
        var buf = BuildBuffer(true, false, MakeNorm(), MakeWorld(), MakeNorm(), MakeWorld());
        _tc.InjectFrame(buf, 1);
        yield return null;
        yield return null;
        Assert.IsTrue(LeftSMR.enabled,   "LeftSMR must be enabled when left hand tracked");
        Assert.IsFalse(RightSMR.enabled, "RightSMR must be disabled when right hand not tracked");
    }

    [UnityTest]
    public IEnumerator RightTracked_RightSMR_Enabled_LeftSMR_Disabled()
    {
        var buf = BuildBuffer(false, true, MakeNorm(), MakeWorld(), MakeNorm(), MakeWorld());
        _tc.InjectFrame(buf, 1);
        yield return null;
        yield return null;
        Assert.IsFalse(LeftSMR.enabled,  "LeftSMR must be disabled when left hand not tracked");
        Assert.IsTrue(RightSMR.enabled,  "RightSMR must be enabled when right hand tracked");
    }

    [UnityTest]
    public IEnumerator BothTracked_BothSMRs_Enabled()
    {
        var buf = BuildBuffer(true, true, MakeNorm(), MakeWorld(), MakeNorm(), MakeWorld());
        _tc.InjectFrame(buf, 1);
        yield return null;
        yield return null;
        Assert.IsTrue(LeftSMR.enabled,  "LeftSMR must be enabled when left tracked");
        Assert.IsTrue(RightSMR.enabled, "RightSMR must be enabled when right tracked");
    }

    [UnityTest]
    public IEnumerator StaleFrame_BothSMRs_Disabled()
    {
        _tc.InjectStale();
        yield return null;
        yield return null;
        Assert.IsFalse(LeftSMR.enabled,  "LeftSMR must be disabled on stale frame");
        Assert.IsFalse(RightSMR.enabled, "RightSMR must be disabled on stale frame");
    }

    [UnityTest]
    public IEnumerator TrackingLoss_DisablesRendererAndVisualRoot_Together()
    {
        // Valid frame → show left.
        var buf = BuildBuffer(true, false, MakeNorm(), MakeWorld(), MakeNorm(), MakeWorld());
        _tc.InjectFrame(buf, 1);
        yield return null;
        yield return null;
        Assert.IsTrue(LeftSMR.enabled, "LeftSMR must be enabled on valid frame");

        // Tracking loss.
        _tc.InjectStale();
        yield return null;
        yield return null;
        Assert.IsFalse(LeftSMR.enabled, "LeftSMR must be disabled on tracking loss");
        Assert.IsFalse(LeftVisualRoot.gameObject.activeSelf,
            "leftVisualRoot must be inactive on tracking loss");
    }

    // ── Wrist alignment tests ─────────────────────────────────────────────────

    [UnityTest]
    public IEnumerator LeftHand_Bone0_ConvergesToWristDisplayPosition()
    {
        // norm[0] = (0.5, 0.5, 0) → ApplyLegacyTransform → wristDisplay = (0, 0, 0).
        // world[0] = (0, 0, 0) → all world deltas are relative to wrist, so points[0] = (0,0,0).
        var buf = BuildBuffer(true, false, MakeNorm(), MakeWorld(), MakeNorm(), MakeWorld());
        _tc.InjectFrame(buf, 1);
        yield return null; // sync
        yield return null; // LateUpdate #1
        yield return null; // LateUpdate #2
        yield return null; // LateUpdate #3 — smoothing converges within 0.02 of target

        Vector3 actual   = _leftBones[0].position;
        Vector3 expected = Vector3.zero; // wristDisplay from (0.5, 0.5, 0)
        float   d        = Vector3.Distance(actual, expected);
        Assert.That(d, Is.LessThanOrEqualTo(0.05f),
            $"bones[0] (J_Left_Hand) at {actual} must converge to wrist {expected} after 3 frames (d={d:F4}). " +
            "Wrist offset correction may be missing or incorrect.");
    }

    [UnityTest]
    public IEnumerator RightHand_Bone0_ConvergesToWristDisplayPosition()
    {
        var buf = BuildBuffer(false, true, MakeNorm(), MakeWorld(), MakeNorm(), MakeWorld());
        _tc.InjectFrame(buf, 1);
        yield return null;
        yield return null;
        yield return null;
        yield return null;

        Vector3 actual   = _rightBones[0].position;
        Vector3 expected = Vector3.zero;
        float   d        = Vector3.Distance(actual, expected);
        Assert.That(d, Is.LessThanOrEqualTo(0.05f),
            $"rightBones[0] (J_Right_Hand) at {actual} must converge to wrist {expected} (d={d:F4}).");
    }

    [UnityTest]
    public IEnumerator BothHands_Bone0_ConvergesToWristDisplayPosition()
    {
        var buf = BuildBuffer(true, true, MakeNorm(), MakeWorld(), MakeNorm(), MakeWorld());
        _tc.InjectFrame(buf, 1);
        yield return null;
        yield return null;
        yield return null;
        yield return null;

        float dL = Vector3.Distance(_leftBones[0].position,  Vector3.zero);
        float dR = Vector3.Distance(_rightBones[0].position, Vector3.zero);
        Assert.That(dL, Is.LessThanOrEqualTo(0.05f),
            $"leftBones[0] wrist drift {dL:F4} exceeds tolerance after 3 frames");
        Assert.That(dR, Is.LessThanOrEqualTo(0.05f),
            $"rightBones[0] wrist drift {dR:F4} exceeds tolerance after 3 frames");
    }

    [UnityTest]
    public IEnumerator LeftSMR_RootBone_IsLeftRigRoot()
    {
        yield return null;
        var leftRigRoot = (Transform)typeof(WorldHandPoseDriver)
            .GetField("leftRigRoot", AnyInst).GetValue(_driver);
        Assert.IsNotNull(leftRigRoot, "leftRigRoot must be wired");
        Assert.AreEqual(leftRigRoot, LeftSMR.rootBone,
            "LeftSMR.rootBone must be leftRigRoot (J_Left)");
    }

    [UnityTest]
    public IEnumerator RightSMR_RootBone_IsRightRigRoot()
    {
        yield return null;
        var rightRigRoot = (Transform)typeof(WorldHandPoseDriver)
            .GetField("rightRigRoot", AnyInst).GetValue(_driver);
        Assert.IsNotNull(rightRigRoot, "rightRigRoot must be wired");
        Assert.AreEqual(rightRigRoot, RightSMR.rootBone,
            "RightSMR.rootBone must be rightRigRoot (J_Right)");
    }

    [UnityTest]
    public IEnumerator LeftSMR_SharesMesh_WithOriginalAsset()
    {
        yield return null;
        Assert.IsNotNull(LeftSMR.sharedMesh, "LeftSMR.sharedMesh must not be null");
        Assert.IsNotNull(RightSMR.sharedMesh, "RightSMR.sharedMesh must not be null");
        Assert.AreEqual(LeftSMR.sharedMesh, RightSMR.sharedMesh,
            "Both per-hand SMRs must share the same mesh asset");
    }
}
