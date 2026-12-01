using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace Inosense.Movement.Tests.EditMode
{
    public class TrackingSandboxIndicatorHierarchyTests
    {
        private const string ScenePath = "Assets/_Inosense/Tracking/Scenes/TrackingSandbox.unity";

        private static Transform FindDeep(Transform t, string name)
        {
            if (t.name == name) return t;
            foreach (Transform c in t)
            {
                var r = FindDeep(c, name);
                if (r != null) return r;
            }
            return null;
        }

        private static Transform Indicator(UnityEngine.SceneManagement.Scene scene)
        {
            foreach (var root in scene.GetRootGameObjects())
            {
                var comp = root.GetComponentInChildren<MovementResultIndicator>(true);
                if (comp != null) return comp.transform;
            }
            return null;
        }

        [Test]
        public void Indicator_HasHierarchyAuthoredStatesAndLabel()
        {
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
            try
            {
                var indicator = Indicator(scene);
                Assert.That(indicator, Is.Not.Null, "Indicator must exist in TrackingSandbox.");

                var incorrect = indicator.Find("IncorrectState");
                var correct   = indicator.Find("CorrectState");
                // The label is a sibling under MovementHud; the indicator holds
                // an explicit serialized reference to its Text component.
                var nameGo    = indicator.parent.Find("MovementName");

                Assert.That(incorrect, Is.Not.Null, "IncorrectState child must exist.");
                Assert.That(correct,   Is.Not.Null, "CorrectState child must exist.");
                Assert.That(nameGo,    Is.Not.Null, "MovementName must exist under MovementHud.");

                // Default edit-mode view: incorrect state visible, correct hidden.
                Assert.That(incorrect.gameObject.activeSelf, Is.True);
                Assert.That(correct.gameObject.activeSelf,   Is.False);

                // Each state carries an Image with a sprite + a distinct color — all
                // authored in the scene (no code generates these).
                var incImg = incorrect.Find("Image").GetComponent<Image>();
                var corImg = correct.Find("Image").GetComponent<Image>();
                Assert.That(incImg, Is.Not.Null);
                Assert.That(corImg, Is.Not.Null);
                Assert.That(incImg.sprite, Is.Not.Null, "IncorrectState image sprite must be assigned.");
                Assert.That(corImg.sprite, Is.Not.Null, "CorrectState image sprite must be assigned.");
                // red-dominant vs green-dominant
                Assert.That(incImg.color.r, Is.GreaterThan(incImg.color.g), "IncorrectState must be reddish.");
                Assert.That(corImg.color.g, Is.GreaterThan(corImg.color.r), "CorrectState must be greenish.");

                // Image stretches to fill the state (anchors authored in scene).
                var rt = incImg.rectTransform;
                Assert.That(rt.anchorMin, Is.EqualTo(Vector2.zero));
                Assert.That(rt.anchorMax, Is.EqualTo(Vector2.one));

                // Movement name label authored with a font.
                var text = nameGo.Find("Text").GetComponent<Text>();
                Assert.That(text, Is.Not.Null, "MovementName must carry a Text.");
                Assert.That(text.font, Is.Not.Null, "Text font must be assigned in the scene.");

                var result = indicator.GetComponent<MovementResultIndicator>();
                Assert.That(result, Is.Not.Null, "Indicator must carry MovementResultIndicator.");

                var serializedResult = new UnityEditor.SerializedObject(result);
                Assert.That(serializedResult.FindProperty("_correctState").objectReferenceValue,
                    Is.EqualTo(correct.gameObject));
                Assert.That(serializedResult.FindProperty("_incorrectState").objectReferenceValue,
                    Is.EqualTo(incorrect.gameObject));
                Assert.That(serializedResult.FindProperty("_movementNameLabel").objectReferenceValue,
                    Is.EqualTo(text));
            }
            finally { EditorSceneManager.CloseScene(scene, removeScene: true); }
        }
    }
}
