using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public class WorldHandVisualizerTests
{
    private GameObject _controllerGo;
    private GameObject _visualizerGo;

    [SetUp]
    public void SetUp()
    {
        if (TrackingController.Instance != null)
            Object.DestroyImmediate(TrackingController.Instance.gameObject);

        _controllerGo = new GameObject("TrackingController");
        _controllerGo.AddComponent<TrackingController>();
        _visualizerGo = new GameObject("WorldHandVisualizer");
        _visualizerGo.AddComponent<WorldHandVisualizer>();
    }

    [TearDown]
    public void TearDown()
    {
        Object.DestroyImmediate(_controllerGo);
        Object.DestroyImmediate(_visualizerGo);
    }

    [Test]
    public void WorldDeltaToDisplay_MapsDepthToUnityZ()
    {
        Vector3 result = WorldHandVisualizer.WorldDeltaToDisplay(new Vector3(0.02f, 0.03f, -0.04f), 25f);
        Assert.That(result.x, Is.EqualTo(0.5f).Within(0.0001f));
        Assert.That(result.y, Is.EqualTo(-0.75f).Within(0.0001f));
        Assert.That(result.z, Is.EqualTo(1.0f).Within(0.0001f));
    }

    [UnityTest]
    public IEnumerator TrackingLoss_HidesWorldLines()
    {
        yield return null; // Start creates the lines
        foreach (var line in _visualizerGo.GetComponentsInChildren<LineRenderer>())
            Assert.IsFalse(line.enabled, "Tracking yokken world çizgileri gizli olmalı");
    }

    [UnityTest]
    public IEnumerator BriefTrackingLoss_HoldsSkeleton_WithoutKeepingTrackingFrameValid()
    {
        yield return null; // Start creates the lines
        var controller = _controllerGo.GetComponent<TrackingController>();
        var buffer = new float[BufferLayout.Size];
        buffer[BufferLayout.RightHandTracked] = 1f;
        buffer[BufferLayout.RightNormLm] = 0.5f;
        buffer[BufferLayout.RightNormLm + 1] = 0.5f;
        controller.InjectFrame(buffer, 1);
        yield return null;

        var lines = _visualizerGo.GetComponentsInChildren<LineRenderer>();
        Assert.Greater(lines.Length, 0);
        foreach (var line in lines) Assert.IsTrue(line.enabled);

        controller.InjectStale();
        yield return null;
        Assert.IsFalse(controller.LastFrame.IsValid, "Hareket değerlendirmesi eski frame'i geçerli saymamalı");
        foreach (var line in lines) Assert.IsTrue(line.enabled, "Kısa boşlukta iskelet görünür kalmalı");

        yield return new WaitForSecondsRealtime(0.8f);
        foreach (var line in lines) Assert.IsFalse(line.enabled, "Uzun kayıpta iskelet gizlenmeli");
    }
}
