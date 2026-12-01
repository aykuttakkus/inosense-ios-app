// T006 — RigBoneVisualizer: execution order, topology, no TrackingController dependency.
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

public class RigBoneVisualizerTests
{
    // ── Tests ─────────────────────────────────────────────────────────────────

    [Test]
    public void ExecutionOrder_Is20()
    {
        var attr = typeof(RigBoneVisualizer)
            .GetCustomAttribute<DefaultExecutionOrder>();
        Assert.IsNotNull(attr, "RigBoneVisualizer must have [DefaultExecutionOrder]");
        Assert.AreEqual(20, attr.order);
    }

    [Test]
    public void ConnectionCount_Is23()
    {
        // 23 connections: 5 chains of 4 + 3 palm cross-links = 20 + 3 = 23.
        var connField = typeof(RigBoneVisualizer)
            .GetField("Connections",
                BindingFlags.NonPublic | BindingFlags.Static);
        Assert.IsNotNull(connField, "RigBoneVisualizer.Connections field not found");
        var connections = connField.GetValue(null) as System.Array;
        Assert.IsNotNull(connections);
        Assert.AreEqual(23, connections.Length, "Must have exactly 23 bone connections");
    }

    [Test]
    public void AllConnectionPairs_AreValidLandmarkIndices()
    {
        var connField = typeof(RigBoneVisualizer)
            .GetField("Connections", BindingFlags.NonPublic | BindingFlags.Static);
        var connections = connField?.GetValue(null);
        Assert.IsNotNull(connections);

        // Extract pairs using reflection to avoid exposing the internal type.
        var arr = (System.Array)connections;
        var pairType = arr.GetType().GetElementType();
        var fieldA   = pairType.GetField("a") ?? pairType.GetField("Item1");
        var fieldB   = pairType.GetField("b") ?? pairType.GetField("Item2");
        Assert.IsNotNull(fieldA, "Cannot find 'a' field on connection tuple");
        Assert.IsNotNull(fieldB, "Cannot find 'b' field on connection tuple");

        for (int i = 0; i < arr.Length; i++)
        {
            var elem = arr.GetValue(i);
            int a = (int)fieldA.GetValue(elem);
            int b = (int)fieldB.GetValue(elem);
            Assert.That(a, Is.InRange(0, HandLandmarkId.Count - 1), $"Connection[{i}].a = {a} out of range");
            Assert.That(b, Is.InRange(0, HandLandmarkId.Count - 1), $"Connection[{i}].b = {b} out of range");
        }
    }

    [Test]
    public void VisualizerType_HasNoDirectReference_ToTrackingController()
    {
        // Static type check: RigBoneVisualizer must not hold a reference to TrackingController.
        var fields = typeof(RigBoneVisualizer).GetFields(
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        foreach (var f in fields)
            Assert.AreNotEqual(typeof(TrackingController), f.FieldType,
                $"RigBoneVisualizer field '{f.Name}' must not be TrackingController");
    }

    [Test]
    public void VisualizerType_HasNoDirectReference_ToHandData()
    {
        var fields = typeof(RigBoneVisualizer).GetFields(
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        foreach (var f in fields)
            Assert.AreNotEqual(typeof(HandData), f.FieldType,
                $"RigBoneVisualizer field '{f.Name}' must not be HandData");
    }

    [Test]
    public void BoneArraySize_DefaultIs21PerSide()
    {
        var vizGo  = new GameObject("Viz");
        var rbv    = vizGo.AddComponent<RigBoneVisualizer>();
        var anyInst = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        var lb = (Transform[])typeof(RigBoneVisualizer).GetField("leftBones",  anyInst).GetValue(rbv);
        var rb = (Transform[])typeof(RigBoneVisualizer).GetField("rightBones", anyInst).GetValue(rbv);
        Assert.AreEqual(HandLandmarkId.Count, lb.Length, "leftBones default size must be 21");
        Assert.AreEqual(HandLandmarkId.Count, rb.Length, "rightBones default size must be 21");
        Object.DestroyImmediate(vizGo);
    }

    [Test]
    public void DriverExecutesBefore_Visualizer_ByExecutionOrder()
    {
        int driverOrder = typeof(WorldHandPoseDriver)
            .GetCustomAttribute<DefaultExecutionOrder>()?.order ?? 0;
        int vizOrder = typeof(RigBoneVisualizer)
            .GetCustomAttribute<DefaultExecutionOrder>()?.order ?? 0;
        Assert.Less(driverOrder, vizOrder,
            "WorldHandPoseDriver must execute before RigBoneVisualizer");
    }
}
