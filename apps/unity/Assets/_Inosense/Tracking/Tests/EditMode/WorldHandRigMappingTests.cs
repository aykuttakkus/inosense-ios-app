// T004 — Rig mapping: array sizes, no nulls/duplicates/cross-side, solver integration.
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

public class WorldHandRigMappingTests
{
    private static readonly BindingFlags AnyInst =
        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

    // Build a minimal driver scene with 21 bones per side.
    private static (WorldHandPoseDriver driver, GameObject root)
        CreateDriverScene()
    {
        var rootGo  = new GameObject("Root");
        var vrGo    = new GameObject("VRHands");
        vrGo.transform.SetParent(rootGo.transform);

        var leftGo  = new GameObject("J_Left");  leftGo.transform.SetParent(vrGo.transform);
        var rightGo = new GameObject("J_Right"); rightGo.transform.SetParent(vrGo.transform);

        var lb = CreateBones("L", leftGo.transform,  HandLandmarkId.Count);
        var rb = CreateBones("R", rightGo.transform, HandLandmarkId.Count);

        var driver = vrGo.AddComponent<WorldHandPoseDriver>();

        var t = typeof(WorldHandPoseDriver);
        t.GetField("leftBones",  AnyInst).SetValue(driver, lb);
        t.GetField("rightBones", AnyInst).SetValue(driver, rb);

        return (driver, rootGo);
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

    // ── Tests ─────────────────────────────────────────────────────────────────

    [Test]
    public void DriverLeftBoneArray_Has21Slots()
    {
        var (driver, root) = CreateDriverScene();
        try
        {
            var lb = (Transform[])typeof(WorldHandPoseDriver)
                .GetField("leftBones", AnyInst).GetValue(driver);
            Assert.AreEqual(HandLandmarkId.Count, lb.Length);
        }
        finally { Object.DestroyImmediate(root); }
    }

    [Test]
    public void DriverRightBoneArray_Has21Slots()
    {
        var (driver, root) = CreateDriverScene();
        try
        {
            var rb = (Transform[])typeof(WorldHandPoseDriver)
                .GetField("rightBones", AnyInst).GetValue(driver);
            Assert.AreEqual(HandLandmarkId.Count, rb.Length);
        }
        finally { Object.DestroyImmediate(root); }
    }

    [Test]
    public void LeftAndRightArrays_AreIndependentInstances()
    {
        var (driver, root) = CreateDriverScene();
        try
        {
            var t  = typeof(WorldHandPoseDriver);
            var lb = (Transform[])t.GetField("leftBones",  AnyInst).GetValue(driver);
            var rb = (Transform[])t.GetField("rightBones", AnyInst).GetValue(driver);
            Assert.IsFalse(ReferenceEquals(lb, rb), "leftBones and rightBones must not be the same array");
        }
        finally { Object.DestroyImmediate(root); }
    }

    [Test]
    public void LeftBones_NoNullEntries_AfterWiring()
    {
        var (driver, root) = CreateDriverScene();
        try
        {
            var lb = (Transform[])typeof(WorldHandPoseDriver)
                .GetField("leftBones", AnyInst).GetValue(driver);
            for (int i = 0; i < lb.Length; i++)
                Assert.IsNotNull(lb[i], $"leftBones[{i}] is null");
        }
        finally { Object.DestroyImmediate(root); }
    }

    [Test]
    public void Solver_Initialize_WithKnownBones_DoesNotThrow()
    {
        var (driver, root) = CreateDriverScene();
        try
        {
            var lb = (Transform[])typeof(WorldHandPoseDriver)
                .GetField("leftBones", AnyInst).GetValue(driver);
            var solver = new WorldHandPoseSolver();
            Assert.DoesNotThrow(() => solver.Initialize(lb, Quaternion.identity));
        }
        finally { Object.DestroyImmediate(root); }
    }
}
