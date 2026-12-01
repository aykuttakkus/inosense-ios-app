using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine.UIElements;

namespace Inosense.Movement.Editor.Tests
{
    public class MovementEditorPreviewCompositionTests
    {
        private MovementEditorWindow _window;

        [SetUp]
        public void SetUp() =>
            _window = EditorWindow.GetWindow<MovementEditorWindow>("Movement Editor");

        [TearDown]
        public void TearDown()
        {
            if (_window != null) { _window.Close(); _window = null; }
        }

        // ── Overlay type and fields removed ───────────────────────────────────

        [Test]
        public void ToleranceOverlayRenderer_TypeIsRemoved()
        {
            var t = typeof(MovementEditorWindow).Assembly
                .GetType("Inosense.Movement.Editor.ToleranceFingerOverlayRenderer");
            Assert.That(t, Is.Null, "The tolerance silhouette renderer must be removed.");
        }

        [Test]
        public void Window_HasNoOverlayOrFingerToggleFields()
        {
            var fieldTypes = typeof(MovementEditorWindow)
                .GetFields(BindingFlags.Instance | BindingFlags.NonPublic)
                .Select(f => f.Name)
                .ToArray();

            Assert.That(fieldTypes, Has.None.Contains("_overlayRenderer"));
            Assert.That(fieldTypes, Has.None.Contains("_fingerToggles"));
            Assert.That(fieldTypes, Has.None.Contains("_selectedFingerGroups"));
        }

        // ── Single target-hand preview ────────────────────────────────────────

        [Test]
        public void Preview_HasSingleTargetHand()
        {
            var preview = typeof(MovementEditorWindow)
                .GetField("_preview", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(_window) as MovementPreview;

            Assert.That(preview, Is.Not.Null, "The window must own a MovementPreview.");
            Assert.That(preview.IsReady, Is.True);
            Assert.That(preview.HandRenderer, Is.Not.Null,
                "Exactly one target-hand renderer drives the preview.");
        }

        [Test]
        public void Ui_HasNoFingerToggleControls()
        {
            _window.OpenNewDefinition();
            var toggles = _window.rootVisualElement.Query<Toggle>().ToList();
            // The 10 angle-active checkboxes (active-0…active-9) are the only Toggles.
            // Old finger-overlay toggles (_fingerToggles) must be absent.
            Assert.That(toggles.Count, Is.EqualTo(10),
                "Only the 10 angle-active checkboxes may exist; old finger-overlay toggles must be absent.");
            Assert.That(toggles.All(t => t.name != null && t.name.StartsWith("active-")), Is.True,
                "Every Toggle must be an angle-active checkbox (active-N), not a finger-overlay toggle.");
        }
    }
}
