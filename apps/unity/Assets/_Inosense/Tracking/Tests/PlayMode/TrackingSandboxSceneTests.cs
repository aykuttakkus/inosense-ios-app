using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

// Bu testler TrackingSandbox sahnesi oluşturulduktan sonra aktif olur.
// Sahne BuildSettings'e eklenmiş olmalı.
public class TrackingSandboxSceneTests
{
    [UnityTest]
    public IEnumerator tc_10_TrackingSandbox_References_Intact()
    {
        yield return SceneManager.LoadSceneAsync(
            "Assets/_Inosense/Tracking/Scenes/TrackingSandbox.unity", LoadSceneMode.Single);
        yield return null;

        var tc = Object.FindFirstObjectByType<TrackingController>();
        Assert.IsNotNull(tc, "TrackingController TrackingSandbox'ta bulunamadı");

        // Hand-only teslim: sol + sağ WorldHandVisualizer korunur
        // (legacy HandVisualizer/ArmVisualizer Spec-011 B2'de kaldırıldı).
        var worldHvs = Object.FindObjectsByType<WorldHandVisualizer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        Assert.AreEqual(2, worldHvs.Length, "Hands3D_WorldPreview altında sol + sağ WorldHandVisualizer bekleniyor");

        var statsHud = Object.FindFirstObjectByType<TrackingStatsHud>();
        Assert.IsNotNull(statsHud, "TrackingStatsHud DEBUG altında bulunamadı");

        // Aktiflik (prefab testinden taşındı): teslimde yalnız düz world iskeleti aktif;
        // rig mesh ve RigBonePreview geliştirme aşamasında pasif.
        Transform root = worldHvs[0].transform;
        while (root != null && root.name != "TrackingVisualizer") root = root.parent;
        Assert.IsNotNull(root, "TrackingVisualizer kökü bulunamadı");

        var preview = root.Find("Hands3D_WorldPreview");
        Assert.IsNotNull(preview, "Hands3D_WorldPreview bulunamadı");
        Assert.IsTrue(preview.gameObject.activeSelf, "Hands3D_WorldPreview aktif olmalı");

        var rigBone = root.Find("RigBonePreview");
        Assert.IsNotNull(rigBone, "RigBonePreview bulunamadı");
        Assert.IsFalse(rigBone.gameObject.activeSelf, "RigBonePreview pasif olmalı (geliştirme aşaması)");

        var rig = root.Find("Free Pack - VR Hands ( Rigged )");
        Assert.IsNotNull(rig, "Rig mesh kökü bulunamadı");
        Assert.IsFalse(rig.gameObject.activeSelf, "Rig mesh pasif olmalı (geliştirme aşaması)");
    }
}
