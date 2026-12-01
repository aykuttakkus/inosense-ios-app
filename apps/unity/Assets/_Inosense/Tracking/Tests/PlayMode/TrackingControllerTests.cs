using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public class TrackingControllerTests
{
    private GameObject _go;
    private TrackingController _tc;

    [SetUp]
    public void SetUp()
    {
        // TrackingSandbox.unity has a TrackingController in the scene. When PlayMode
        // tests enter Play Mode that scene loads and its TC.Awake sets Instance.
        // Destroy it first so the test can create its own singleton cleanly.
        if (TrackingController.Instance != null)
            Object.DestroyImmediate(TrackingController.Instance.gameObject);

        _go = new GameObject("TC");
        _tc = _go.AddComponent<TrackingController>();
    }

    [TearDown]
    public void TearDown()
    {
        Object.DestroyImmediate(_go);
    }

    // ── Yardımcılar ───────────────────────────────────────────────────────

    private static float[] MakeHandBuf(
        float lx = 0.3f, float ly = 0.4f, float lz = 0.01f,
        float lwx = 0.1f, float lwy = 0.2f, float lwz = 0.05f)
    {
        var b = new float[BufferLayout.Size];
        b[BufferLayout.LeftHandTracked] = 1f;
        for (int i = 0; i < HandLandmarkId.Count; i++)
        {
            b[BufferLayout.LeftNormLm  + i * 3]     = lx;
            b[BufferLayout.LeftNormLm  + i * 3 + 1] = ly;
            b[BufferLayout.LeftNormLm  + i * 3 + 2] = lz;
            b[BufferLayout.LeftWorldLm + i * 3]     = lwx;
            b[BufferLayout.LeftWorldLm + i * 3 + 1] = lwy;
            b[BufferLayout.LeftWorldLm + i * 3 + 2] = lwz;
        }
        return b;
    }

    // ── tc_01: InjectFrame → IsValid = true ──────────────────────────────

    [UnityTest]
    public IEnumerator tc_01_InjectFrame_SetsIsValid()
    {
        yield return null; // Awake
        _tc.InjectFrame(MakeHandBuf(), 1);
        yield return null;
        Assert.IsTrue(_tc.LastFrame.IsValid, "InjectFrame sonrası IsValid true olmalı");
    }

    // ── tc_02: Sol el IsTracked ──────────────────────────────────────────

    [UnityTest]
    public IEnumerator tc_02_LeftHand_IsTracked()
    {
        yield return null;
        _tc.InjectFrame(MakeHandBuf(), 1);
        yield return null;
        Assert.IsTrue(_tc.LastFrame.LeftHand.IsTracked, "Sol el IsTracked olmalı");
        Assert.IsFalse(_tc.LastFrame.RightHand.IsTracked, "Sağ el IsTracked olmamalı");
    }

    // ── tc_03: Buffer indeks — Normalized landmark ────────────────────────

    [UnityTest]
    public IEnumerator tc_03_LeftNormLandmark_IndexMapsCorrectly()
    {
        yield return null;
        var buf = MakeHandBuf(lx: 0.7f, ly: 0.8f, lz: 0.02f);
        _tc.InjectFrame(buf, 1);
        yield return null;

        var lm = _tc.LastFrame.LeftHand.NormalizedLandmarks[0];
        Assert.AreEqual(buf[BufferLayout.LeftNormLm],     lm.x, 1e-5f, "NormLm[0].x");
        Assert.AreEqual(buf[BufferLayout.LeftNormLm + 1], lm.y, 1e-5f, "NormLm[0].y");
        Assert.AreEqual(buf[BufferLayout.LeftNormLm + 2], lm.z, 1e-5f, "NormLm[0].z");
    }

    // ── tc_04: Buffer indeks — World landmark ────────────────────────────

    [UnityTest]
    public IEnumerator tc_04_LeftWorldLandmark_IndexMapsCorrectly()
    {
        yield return null;
        var buf = MakeHandBuf(lwx: 0.11f, lwy: 0.22f, lwz: 0.33f);
        _tc.InjectFrame(buf, 1);
        yield return null;

        var wrist = _tc.LastFrame.LeftHand.WorldLandmarks[HandLandmarkId.Wrist];
        Assert.AreEqual(buf[BufferLayout.LeftWorldLm],     wrist.x, 1e-5f, "WorldLm[0].x");
        Assert.AreEqual(buf[BufferLayout.LeftWorldLm + 1], wrist.y, 1e-5f, "WorldLm[0].y");
        Assert.AreEqual(buf[BufferLayout.LeftWorldLm + 2], wrist.z, 1e-5f, "WorldLm[0].z");
    }

    // ── tc_07: InjectStale → IsValid = false ────────────────────────────

    [UnityTest]
    public IEnumerator tc_07_InjectStale_SetsIsValidFalse()
    {
        yield return null;
        _tc.InjectFrame(MakeHandBuf(), 1);
        yield return null;
        Assert.IsTrue(_tc.LastFrame.IsValid, "precondition");

        _tc.InjectStale();
        yield return null;
        Assert.IsFalse(_tc.LastFrame.IsValid, "Stale sonrası IsValid false olmalı");
    }

    // ── tc_08: Aynı revision dedup ──────────────────────────────────────

    [UnityTest]
    public IEnumerator tc_08_SameRevision_Deduped()
    {
        yield return null;
        _tc.InjectFrame(MakeHandBuf(), 1);
        yield return null;
        Assert.IsTrue(_tc.LastFrame.LeftHand.IsTracked, "precondition: sol el açık");

        // Aynı revision ile boş buffer — işlenmemeli
        _tc.InjectFrame(new float[BufferLayout.Size], 1);
        yield return null;
        Assert.IsTrue(_tc.LastFrame.LeftHand.IsTracked, "Aynı revision işlenmemeli");
    }

    // ── tc_09: Singleton ihlali ──────────────────────────────────────────

    [UnityTest]
    public IEnumerator tc_09_DuplicateSingleton_LogsError()
    {
        yield return null;
        var go2 = new GameObject("TC2");
        LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("Singleton"));
        go2.AddComponent<TrackingController>();
        yield return null;
        Object.DestroyImmediate(go2);
    }
}
