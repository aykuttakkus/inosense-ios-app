// TrackingVisualizer.prefab durum doğrulaması (Spec-011 B2 sonrası, hand-only).
// Legacy Hands/Arms ve HandRigDriver kaldırıldı; world/rig hattı korunur.
// Aktiflik (preview aktif, rig+RigBonePreview pasif) sahne override kararıdır ve
// TrackingSandboxSceneTests tarafından doğrulanır; burada yapı/varlık/bağlantı test edilir.
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public class TrackingVisualizerPrefabTests
{
    private const string PrefabPath =
        "Assets/_Inosense/Tracking/Prefabs/TrackingVisualizer.prefab";

    private static GameObject _prefabRoot;

    [OneTimeSetUp]
    public void LoadPrefab()
    {
        _prefabRoot = PrefabUtility.LoadPrefabContents(PrefabPath);
        Assert.IsNotNull(_prefabRoot, $"Cannot load prefab at {PrefabPath}");
    }

    [OneTimeTearDown]
    public void UnloadPrefab()
    {
        if (_prefabRoot != null)
            PrefabUtility.UnloadPrefabContents(_prefabRoot);
    }

    // ── Legacy kaldırma doğrulaması ───────────────────────────────────────────

    [Test]
    public void Hands_Removed()
    {
        Assert.IsNull(_prefabRoot.transform.Find("Hands"),
            "'Hands' (legacy normalized) prefab'tan kaldırılmış olmalı");
    }

    [Test]
    public void Arms_Removed()
    {
        Assert.IsNull(_prefabRoot.transform.Find("Arms"),
            "'Arms' (pose/arm görseli) prefab'tan kaldırılmış olmalı");
    }

    [Test]
    public void HandRigDriver_Removed_NoMissingScripts()
    {
        // Silinen HandRigDriver tipine referans veremeyiz; Missing Script (null MonoBehaviour)
        // taraması hem kaldırıldığını hem kırık GUID olmadığını kanıtlar.
        var missing = new List<string>();
        foreach (var t in _prefabRoot.GetComponentsInChildren<Transform>(true))
        {
            var comps = t.GetComponents<Component>();
            for (int i = 0; i < comps.Length; i++)
                if (comps[i] == null) missing.Add(t.name);
        }
        Assert.IsEmpty(missing,
            "Prefab'ta Missing Script olmamalı (kaldırılan component'lerden artık kalmamalı): "
            + string.Join(", ", missing));
    }

    // ── Korunan world preview yapısı ──────────────────────────────────────────

    [Test]
    public void Hands3D_WorldPreview_Exists_WithTwoWorldHandVisualizers()
    {
        var preview = _prefabRoot.transform.Find("Hands3D_WorldPreview");
        Assert.IsNotNull(preview, "'Hands3D_WorldPreview' bulunamadı");
        var whvs = preview.GetComponentsInChildren<WorldHandVisualizer>(true);
        Assert.AreEqual(2, whvs.Length,
            "Hands3D_WorldPreview altında sol + sağ WorldHandVisualizer bekleniyor");
    }

    [Test]
    public void RigBonePreview_Exists_WithRigBoneVisualizer()
    {
        var preview = _prefabRoot.transform.Find("RigBonePreview");
        Assert.IsNotNull(preview, "'RigBonePreview' bulunamadı");
        Assert.IsNotNull(preview.GetComponent<RigBoneVisualizer>(),
            "RigBoneVisualizer component'i RigBonePreview üzerinde bulunamadı");
    }

    // ── Korunan rig sürücüsü ve bağlantıları ──────────────────────────────────

    [Test]
    public void WorldHandPoseDriver_IsEnabled()
    {
        var driver = GetDriver();
        Assert.IsTrue(driver.enabled, "WorldHandPoseDriver enabled olmalı");
    }

    [Test]
    public void WorldHandPoseDriver_LeftAndRightBonesWired_NoNulls()
    {
        var driver = GetDriver();
        var anyInst = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        var lb = (Transform[])typeof(WorldHandPoseDriver).GetField("leftBones",  anyInst).GetValue(driver);
        var rb = (Transform[])typeof(WorldHandPoseDriver).GetField("rightBones", anyInst).GetValue(driver);

        Assert.IsNotNull(lb, "leftBones array is null");
        Assert.IsNotNull(rb, "rightBones array is null");
        Assert.AreEqual(HandLandmarkId.Count, lb.Length, "leftBones must have 21 slots");
        Assert.AreEqual(HandLandmarkId.Count, rb.Length, "rightBones must have 21 slots");

        for (int i = 0; i < lb.Length; i++)
            Assert.IsNotNull(lb[i], $"leftBones[{i}] is null");
        for (int i = 0; i < rb.Length; i++)
            Assert.IsNotNull(rb[i], $"rightBones[{i}] is null");
    }

    [Test]
    public void WorldHandPoseDriver_LeftRigRoot_IsWired()
    {
        var driver = GetDriver();
        var val = (Transform)GetRigRootField("leftRigRoot").GetValue(driver);
        Assert.IsNotNull(val, "WorldHandPoseDriver.leftRigRoot must be wired to J_Left");
        Assert.AreEqual("J_Left", val.name, "leftRigRoot must point to J_Left");
    }

    [Test]
    public void WorldHandPoseDriver_RightRigRoot_IsWired()
    {
        var driver = GetDriver();
        var val = (Transform)GetRigRootField("rightRigRoot").GetValue(driver);
        Assert.IsNotNull(val, "WorldHandPoseDriver.rightRigRoot must be wired to J_Right");
        Assert.AreEqual("J_Right", val.name, "rightRigRoot must point to J_Right");
    }

    [Test]
    public void JLeft_HasUniformRigScale25()
    {
        var (_, _, jLeft, _) = FindRigRoots();
        Assert.IsNotNull(jLeft, "J_Left not found under Root");
        Vector3 s = jLeft.localScale;
        Assert.That(s.x, Is.EqualTo(25f).Within(0.001f), "J_Left.localScale.x must be 25");
        Assert.That(s.y, Is.EqualTo(25f).Within(0.001f), "J_Left.localScale.y must be 25");
        Assert.That(s.z, Is.EqualTo(25f).Within(0.001f), "J_Left.localScale.z must be 25");
    }

    [Test]
    public void JRight_HasUniformRigScale25()
    {
        var (_, _, _, jRight) = FindRigRoots();
        Assert.IsNotNull(jRight, "J_Right not found under Root");
        Vector3 s = jRight.localScale;
        Assert.That(s.x, Is.EqualTo(25f).Within(0.001f), "J_Right.localScale.x must be 25");
        Assert.That(s.y, Is.EqualTo(25f).Within(0.001f), "J_Right.localScale.y must be 25");
        Assert.That(s.z, Is.EqualTo(25f).Within(0.001f), "J_Right.localScale.z must be 25");
    }

    [Test]
    public void BothSides_RigScale_EqualAndFinite()
    {
        var (_, _, jLeft, jRight) = FindRigRoots();
        Assert.IsNotNull(jLeft,  "J_Left not found under Root");
        Assert.IsNotNull(jRight, "J_Right not found under Root");
        Vector3 ls = jLeft.localScale;
        Vector3 rs = jRight.localScale;
        Assert.That(float.IsFinite(ls.x) && float.IsFinite(ls.y) && float.IsFinite(ls.z),
            "J_Left.localScale must be finite");
        Assert.That(float.IsFinite(rs.x) && float.IsFinite(rs.y) && float.IsFinite(rs.z),
            "J_Right.localScale must be finite");
        Assert.That(ls.x, Is.EqualTo(rs.x).Within(0.001f), "left/right rig scale.x must match");
        Assert.That(ls.y, Is.EqualTo(rs.y).Within(0.001f), "left/right rig scale.y must match");
        Assert.That(ls.z, Is.EqualTo(rs.z).Within(0.001f), "left/right rig scale.z must match");
    }

    [Test]
    public void AllSkinnedMeshRenderers_HaveUpdateWhenOffscreen_True()
    {
        var smrs = _prefabRoot.GetComponentsInChildren<SkinnedMeshRenderer>(true);
        Assert.Greater(smrs.Length, 0, "No SkinnedMeshRenderer found in prefab");
        foreach (var smr in smrs)
            Assert.IsTrue(smr.updateWhenOffscreen,
                $"{smr.gameObject.name} SkinnedMeshRenderer.updateWhenOffscreen must be true");
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    private (Transform leftAnchor, Transform rightAnchor, Transform jLeft, Transform jRight)
        FindRigRoots()
    {
        var vrHands = FindVRHands();
        Assert.IsNotNull(vrHands, "VR Hands GO not found");
        var rootTfm = vrHands.transform.Find("Root");
        Assert.IsNotNull(rootTfm, "'Root' not found under VR Hands");

        var leftAnchor  = rootTfm.Find("LeftRigAnchor");
        var rightAnchor = rootTfm.Find("RightRigAnchor");
        Assert.IsNotNull(leftAnchor,  "LeftRigAnchor not found under Root");
        Assert.IsNotNull(rightAnchor, "RightRigAnchor not found under Root");

        var jLeft  = rootTfm.Find("J_Left");
        var jRight = rootTfm.Find("J_Right");

        return (leftAnchor, rightAnchor, jLeft, jRight);
    }

    private WorldHandPoseDriver GetDriver()
    {
        var vrHands = FindVRHands();
        Assert.IsNotNull(vrHands, "VR Hands GO not found");
        var driver = vrHands.GetComponent<WorldHandPoseDriver>();
        Assert.IsNotNull(driver, "WorldHandPoseDriver not found");
        return driver;
    }

    private static FieldInfo GetRigRootField(string fieldName)
    {
        var field = typeof(WorldHandPoseDriver).GetField(fieldName,
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.IsNotNull(field, $"{fieldName} field not found on WorldHandPoseDriver");
        return field;
    }

    private GameObject FindVRHands()
    {
        foreach (Transform child in _prefabRoot.transform)
            if (child.name == "Free Pack - VR Hands ( Rigged )")
                return child.gameObject;
        return null;
    }
}
