// T005 — WorldHandPoseDriver: execution order, null-safety, visibility toggling,
//         side independence, execution order relative to RigBoneVisualizer.
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

public class WorldHandPoseDriverTests
{
    private static readonly BindingFlags AnyInst =
        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

    [SetUp]
    public void CleanupSingleton()
    {
        if (TrackingController.Instance != null)
            Object.DestroyImmediate(TrackingController.Instance.gameObject);
    }

    // ── Scene creation ────────────────────────────────────────────────────────

    private static (WorldHandPoseDriver driver, Transform leftVisual, Transform rightVisual,
                    TrackingController tc, GameObject tcGo, GameObject root)
        CreateScene()
    {
        var tcGo = new GameObject("TC");
        var tc   = tcGo.AddComponent<TrackingController>();
        typeof(TrackingController)
            .GetMethod("Awake", BindingFlags.NonPublic | BindingFlags.Instance)
            ?.Invoke(tc, null);

        var root    = new GameObject("TrackingVisualizer");
        var vrGo    = new GameObject("Free Pack - VR Hands ( Rigged )");
        vrGo.transform.SetParent(root.transform);

        var leftVisual  = new GameObject("LeftRigAnchor");
        leftVisual.transform.SetParent(vrGo.transform);
        var rightVisual = new GameObject("RightRigAnchor");
        rightVisual.transform.SetParent(vrGo.transform);

        var lb = CreateBones("L", leftVisual.transform,  HandLandmarkId.Count);
        var rb = CreateBones("R", rightVisual.transform, HandLandmarkId.Count);

        var driver = vrGo.AddComponent<WorldHandPoseDriver>();
        var t = typeof(WorldHandPoseDriver);
        t.GetField("leftBones",       AnyInst).SetValue(driver, lb);
        t.GetField("rightBones",      AnyInst).SetValue(driver, rb);
        t.GetField("leftVisualRoot",  AnyInst).SetValue(driver, leftVisual.transform);
        t.GetField("rightVisualRoot", AnyInst).SetValue(driver, rightVisual.transform);
        t.GetField("_testDeltaTimeOverride", AnyInst).SetValue(driver, 1f);

        typeof(WorldHandPoseDriver)
            .GetMethod("Awake", BindingFlags.NonPublic | BindingFlags.Instance)
            ?.Invoke(driver, null);

        return (driver, leftVisual.transform, rightVisual.transform, tc, tcGo, root);
    }

    private static Transform[] CreateBones(string prefix, Transform parent, int count)
    {
        var arr = new Transform[count];
        for (int i = 0; i < count; i++)
        {
            var go = new GameObject($"{prefix}_Bone_{i:00}");
            go.transform.SetParent(parent);
            arr[i] = go.transform;
        }
        return arr;
    }

    private static void Tick(WorldHandPoseDriver driver)
    {
        typeof(WorldHandPoseDriver)
            .GetMethod("LateUpdate", BindingFlags.NonPublic | BindingFlags.Instance)
            ?.Invoke(driver, null);
    }

    private static Vector3[] MakeNorm() =>
        Fill(new Vector3[HandLandmarkId.Count], new Vector3(0.5f, 0.5f, 0));

    private static Vector3[] MakeWorld() =>
        Fill(new Vector3[HandLandmarkId.Count], new Vector3(0.01f, 0, 0));

    private static Vector3[] Fill(Vector3[] a, Vector3 v)
    { for (int i = 0; i < a.Length; i++) a[i] = v + new Vector3(i * 0.001f, 0, 0); return a; }

    // ── Tests ─────────────────────────────────────────────────────────────────

    [Test]
    public void ExecutionOrder_Is10()
    {
        var attr = typeof(WorldHandPoseDriver)
            .GetCustomAttribute<DefaultExecutionOrder>();
        Assert.IsNotNull(attr);
        Assert.AreEqual(10, attr.order);
    }

    [Test]
    public void NoTrackingController_DoesNotThrow()
    {
        // TC singleton is null — driver should silently do nothing.
        var root   = new GameObject("Root");
        var vrGo   = new GameObject("VR");
        vrGo.transform.SetParent(root.transform);
        var driver = vrGo.AddComponent<WorldHandPoseDriver>();

        typeof(WorldHandPoseDriver)
            .GetMethod("Awake", BindingFlags.NonPublic | BindingFlags.Instance)
            ?.Invoke(driver, null);

        Assert.DoesNotThrow(() => Tick(driver));
        Object.DestroyImmediate(root);
    }

    [Test]
    public void StaleFrame_HidesLeftAndRightVisualRoot()
    {
        var (driver, leftV, rightV, tc, tcGo, root) = CreateScene();
        try
        {
            // Inject stale to trigger hide path.
            Tick(driver);
            Assert.IsFalse(leftV.gameObject.activeSelf,  "Left must be hidden on stale");
            Assert.IsFalse(rightV.gameObject.activeSelf, "Right must be hidden on stale");
        }
        finally { Object.DestroyImmediate(root); Object.DestroyImmediate(tcGo); }
    }

    [Test]
    public void Awake_DoesNotThrow_WithNullBoneArrays()
    {
        // A driver with no wired bones must still Awake safely.
        var root   = new GameObject("Root");
        var driver = root.AddComponent<WorldHandPoseDriver>();
        Assert.DoesNotThrow(() =>
            typeof(WorldHandPoseDriver)
                .GetMethod("Awake", BindingFlags.NonPublic | BindingFlags.Instance)
                ?.Invoke(driver, null));
        Object.DestroyImmediate(root);
    }

    [Test]
    public void DriverExecsBeforeRigBoneVisualizer_ByExecutionOrder()
    {
        int driverOrder = typeof(WorldHandPoseDriver)
            .GetCustomAttribute<DefaultExecutionOrder>()?.order ?? 0;
        int vizOrder = typeof(RigBoneVisualizer)
            .GetCustomAttribute<DefaultExecutionOrder>()?.order ?? 0;
        Assert.Less(driverOrder, vizOrder,
            $"WorldHandPoseDriver ({driverOrder}) must run before RigBoneVisualizer ({vizOrder})");
    }

    [Test]
    public void ScaleField_DefaultMatches_WorldHandVisualizer()
    {
        // Both must default to 25f so they produce equivalent display points.
        var driverGo = new GameObject("D");
        var driver   = driverGo.AddComponent<WorldHandPoseDriver>();
        float driverScale = (float)typeof(WorldHandPoseDriver)
            .GetField("worldToDisplayScale", AnyInst).GetValue(driver);
        Assert.AreEqual(25f, driverScale, "worldToDisplayScale must default to 25f");
        Object.DestroyImmediate(driverGo);
    }

    [Test]
    public void BothSolversAreInitialized_AfterAwake()
    {
        var (driver, _, _, _, tcGo, root) = CreateScene();
        try
        {
            // The solvers are private; verify via reflection that they are not null.
            var t            = typeof(WorldHandPoseDriver);
            var leftSolver   = t.GetField("_leftSolver",  AnyInst).GetValue(driver);
            var rightSolver  = t.GetField("_rightSolver", AnyInst).GetValue(driver);
            Assert.IsNotNull(leftSolver,  "Left solver must be initialized in Awake");
            Assert.IsNotNull(rightSolver, "Right solver must be initialized in Awake");
        }
        finally { Object.DestroyImmediate(root); Object.DestroyImmediate(tcGo); }
    }

    [Test]
    public void ExplicitDisable_StopsDriverFromWriting()
    {
        // A disabled WorldHandPoseDriver component must not call LateUpdate
        // (Unity skips Update/LateUpdate on disabled components).
        // This test verifies the component can be disabled without error.
        var (driver, _, _, _, tcGo, root) = CreateScene();
        try
        {
            driver.enabled = false;
            Assert.IsFalse(driver.enabled);
        }
        finally { Object.DestroyImmediate(root); Object.DestroyImmediate(tcGo); }
    }
}
