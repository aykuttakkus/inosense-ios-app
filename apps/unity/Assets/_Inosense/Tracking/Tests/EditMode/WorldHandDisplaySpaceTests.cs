// T001 — WorldHandDisplaySpace math contract.
// T002 — WorldHandVisualizer output regression (must match the helper).
using NUnit.Framework;
using UnityEngine;

public class WorldHandDisplaySpaceTests
{
    // ── T001 helpers ──────────────────────────────────────────────────────────

    private static Vector3[] MakeNorm(Vector3 wrist)
    {
        var a = new Vector3[HandLandmarkId.Count];
        for (int i = 0; i < a.Length; i++) a[i] = wrist;
        return a;
    }

    private static Vector3[] MakeWorld()
    {
        var a = new Vector3[HandLandmarkId.Count];
        for (int i = 0; i < a.Length; i++) a[i] = new Vector3(i * 0.01f, 0, 0);
        return a;
    }

    // ── T001: null / short / NaN guards ──────────────────────────────────────

    [Test]
    public void NullNormalized_ReturnsFalse()
    {
        bool ok = WorldHandDisplaySpace.TryBuildHandPoints(
            null, MakeWorld(), 25f, out _, out _);
        Assert.IsFalse(ok);
    }

    [Test]
    public void NullWorld_ReturnsFalse()
    {
        bool ok = WorldHandDisplaySpace.TryBuildHandPoints(
            MakeNorm(new Vector3(0.5f, 0.5f, 0)), null, 25f, out _, out _);
        Assert.IsFalse(ok);
    }

    [Test]
    public void ShortArrays_ReturnFalse()
    {
        var shortArr = new Vector3[5];
        bool ok = WorldHandDisplaySpace.TryBuildHandPoints(
            shortArr, shortArr, 25f, out _, out _);
        Assert.IsFalse(ok);
    }

    [Test]
    public void NaNInWorld_ReturnsFalse()
    {
        var world = MakeWorld();
        world[0] = new Vector3(float.NaN, 0, 0);
        bool ok = WorldHandDisplaySpace.TryBuildHandPoints(
            MakeNorm(Vector3.one * 0.5f), world, 25f, out _, out _);
        Assert.IsFalse(ok);
    }

    // ── T001: wrist + wrist-relative invariants ───────────────────────────────

    [Test]
    public void ValidInput_WristMatchesLegacyTransform()
    {
        var normWrist = new Vector3(0.6f, 0.4f, 0.1f);
        var norm      = MakeNorm(normWrist);
        bool ok = WorldHandDisplaySpace.TryBuildHandPoints(
            norm, MakeWorld(), 25f, out Vector3 wrist, out _);
        Assert.IsTrue(ok);
        Vector3 expected = WorldHandDisplaySpace.ApplyLegacyTransform(normWrist);
        Assert.That(Vector3.Distance(wrist, expected), Is.LessThan(1e-5f),
            $"Wrist={wrist} expected={expected}");
    }

    [Test]
    public void ValidInput_PointZeroIsZero()
    {
        bool ok = WorldHandDisplaySpace.TryBuildHandPoints(
            MakeNorm(Vector3.one * 0.5f), MakeWorld(), 25f, out _, out var pts);
        Assert.IsTrue(ok);
        Assert.That(pts[0].sqrMagnitude, Is.LessThan(1e-10f), "points[0] must be zero");
    }

    [Test]
    public void KnownWorldDelta_ProducesExpectedDisplayVector()
    {
        // world[1] - world[0] = (0.01, 0, 0)
        // display = WorldDeltaToDisplay((0.01, 0, 0), 25) = (0.01*25, 0, 0) = (0.25, 0, 0)
        var world = new Vector3[HandLandmarkId.Count];
        world[0] = Vector3.zero;
        world[1] = new Vector3(0.01f, 0, 0);
        for (int i = 2; i < world.Length; i++) world[i] = world[1];

        bool ok = WorldHandDisplaySpace.TryBuildHandPoints(
            MakeNorm(Vector3.one * 0.5f), world, 25f, out _, out var pts);
        Assert.IsTrue(ok);
        Vector3 expected = new Vector3(0.25f, 0f, 0f);
        Assert.That(Vector3.Distance(pts[1], expected), Is.LessThan(1e-5f),
            $"pts[1]={pts[1]} expected={expected}");
    }

    // ── T002: WorldHandVisualizer output regression ───────────────────────────

    [Test]
    public void WorldDeltaToDisplay_MatchesWorldHandVisualizer()
    {
        var delta   = new Vector3(0.05f, -0.03f, 0.07f);
        float scale = 25f;
        var helper  = WorldHandDisplaySpace.WorldDeltaToDisplay(delta, scale);
        var legacy  = WorldHandVisualizer.WorldDeltaToDisplay(delta, scale);
        Assert.That(Vector3.Distance(helper, legacy), Is.LessThan(1e-6f));
    }

    [Test]
    public void WorldDeltaToDisplay_AxisSignsAreCorrect()
    {
        // MediaPipe → display: x stays, y flips, z flips.
        var display = WorldHandDisplaySpace.WorldDeltaToDisplay(Vector3.one, 1f);
        Assert.That(display.x, Is.EqualTo(1f).Within(1e-6f));
        Assert.That(display.y, Is.EqualTo(-1f).Within(1e-6f));
        Assert.That(display.z, Is.EqualTo(-1f).Within(1e-6f));
    }

    [Test]
    public void WorldDeltaToDisplay_ScaleIsApplied()
    {
        float scale = 25f;
        var display = WorldHandDisplaySpace.WorldDeltaToDisplay(Vector3.one * 0.1f, scale);
        Assert.That(display.x, Is.EqualTo(0.1f * scale).Within(1e-5f));
    }
}
