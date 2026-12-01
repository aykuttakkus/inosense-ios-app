using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine.UIElements;

namespace Inosense.Movement.Editor.Tests
{
    public class MovementEditorFrameSelectionTests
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

        private static T Field<T>(string name) =>
            (T)typeof(MovementEditorWindow)
                .GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(null);

        private void SetField(string name, object value) =>
            typeof(MovementEditorWindow)
                .GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(_window, value);

        private object GetWorking() =>
            typeof(MovementEditorWindow)
                .GetField("_working", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(_window);

        private void Invoke(string method) =>
            typeof(MovementEditorWindow)
                .GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(_window, null);

        private static Q Element<Q>(VisualElement root, string name) where Q : VisualElement
            => root.Q<Q>(name);

        // ── Single-frame apply ────────────────────────────────────────────────

        [Test]
        public void SelectedFrame_AppliesTenTargetAngles()
        {
            _window.OpenNewDefinition(); // side = Right

            var angles = new[] { 5f, 10f, 15f, 20f, 25f, 30f, 35f, 40f, 45f, 50f };
            var csv = RecordingReadResult.Ok(
                new[] { new CsvFrame(100L, HandSide.Right, angles, new UnityEngine.Vector3[21], new UnityEngine.Vector3[21]) },
                HandSide.Right, 100L);

            SetField("_loadedCsv", csv);
            SetField("_selectedFrameIndex", 0);

            Invoke("ApplySelectedPose");

            var w = GetWorking();
            var targets = (float[])w.GetType().GetField("TargetAngles").GetValue(w);
            Assert.That(targets, Is.EqualTo(angles),
                "Applying a selected frame must set the 10 target angles.");
        }

        // ── Correct controls fully removed ────────────────────────────────────

        [Test]
        public void CorrectControls_AreAbsent()
        {
            _window.OpenNewDefinition();
            var root = _window.rootVisualElement;

            Assert.That(Element<DropdownField>(root, "correct-start"), Is.Null,
                "Correct start dropdown must be removed.");
            Assert.That(Element<DropdownField>(root, "correct-end"), Is.Null,
                "Correct end dropdown must be removed.");
            Assert.That(Element<Button>(root, "apply-correct"), Is.Null,
                "Apply-correct button must be removed.");
            Assert.That(Element<Label>(root, "correct-hint"), Is.Null,
                "Correct hint label must be removed.");
            Assert.That(Element<Label>(root, "stats-0"), Is.Null,
                "Per-joint statistic labels must be removed.");
        }

        // ── CSV selection workflow preserved ──────────────────────────────────

        [Test]
        public void CsvSelectionControls_ArePreserved()
        {
            _window.OpenNewDefinition();
            var root = _window.rootVisualElement;

            Assert.That(Element<Button>(root, "csv-import"), Is.Not.Null);
            Assert.That(Element<ListView>(root, "csv-list"), Is.Not.Null);
            Assert.That(Element<Button>(root, "apply-pose"), Is.Not.Null);
        }
    }
}
