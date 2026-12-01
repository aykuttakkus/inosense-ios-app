// T000 — Baseline audit: class existence, execution orders, delegate wiring.
using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

public class WorldHandAuditTests
{
    [Test]
    public void WorldHandDisplaySpace_ClassIsAccessible()
    {
        // Verify the static class compiles and both public methods exist.
        var delta  = new Vector3(1f, 2f, 3f);
        var result = WorldHandDisplaySpace.WorldDeltaToDisplay(delta, 1f);
        Assert.That(float.IsFinite(result.x), "WorldDeltaToDisplay returned non-finite x");
    }

    [Test]
    public void WorldHandPoseSolver_IsNotMonoBehaviour()
    {
        // The solver must be a plain C# class so it can be unit-tested without a scene.
        Assert.IsFalse(typeof(WorldHandPoseSolver).IsSubclassOf(typeof(MonoBehaviour)));
        Assert.IsFalse(typeof(WorldHandPoseSolver).IsSubclassOf(typeof(Component)));
    }

    [Test]
    public void WorldHandPoseDriver_ExecutionOrder_Is10()
    {
        var attr = typeof(WorldHandPoseDriver)
            .GetCustomAttribute<DefaultExecutionOrder>();
        Assert.IsNotNull(attr, "WorldHandPoseDriver must have [DefaultExecutionOrder]");
        Assert.AreEqual(10, attr.order);
    }

    [Test]
    public void RigBoneVisualizer_ExecutionOrder_Is20()
    {
        var attr = typeof(RigBoneVisualizer)
            .GetCustomAttribute<DefaultExecutionOrder>();
        Assert.IsNotNull(attr, "RigBoneVisualizer must have [DefaultExecutionOrder]");
        Assert.AreEqual(20, attr.order);
    }

    [Test]
    public void WorldHandVisualizer_WorldDeltaToDisplay_DelegatesToHelper()
    {
        // WorldHandVisualizer.WorldDeltaToDisplay must produce the same result as the helper.
        var delta   = new Vector3(0.3f, -0.1f, 0.5f);
        float scale = 25f;
        var fromHelper   = WorldHandDisplaySpace.WorldDeltaToDisplay(delta, scale);
        var fromLegacy   = WorldHandVisualizer.WorldDeltaToDisplay(delta, scale);
        Assert.That(Vector3.Distance(fromHelper, fromLegacy), Is.LessThan(1e-6f),
            "WorldHandVisualizer.WorldDeltaToDisplay must delegate to WorldHandDisplaySpace");
    }
}
