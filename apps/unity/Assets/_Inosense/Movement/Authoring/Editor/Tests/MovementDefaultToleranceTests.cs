using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Inosense.Movement.Editor.Tests
{
    public class MovementDefaultToleranceTests
    {
        private MovementEditorWindow _window;

        private static readonly float[] Approved =
            { 30f, 25f, 30f, 20f, 30f, 20f, 45f, 25f, 30f, 25f };

        [SetUp]
        public void SetUp() =>
            _window = EditorWindow.GetWindow<MovementEditorWindow>("Movement Editor");

        [TearDown]
        public void TearDown()
        {
            if (_window != null) { _window.Close(); _window = null; }
        }

        private object GetWorking() =>
            typeof(MovementEditorWindow)
                .GetField("_working", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(_window);

        private static float[] Field(object working, string name) =>
            (float[])working.GetType().GetField(name).GetValue(working);

        // ── Approved table ────────────────────────────────────────────────────

        [Test]
        public void DefaultTolerances_MatchApprovedResearchTable()
        {
            Assert.That(MovementEditorWindow.DefaultMinusTolerances, Is.EqualTo(Approved));
            Assert.That(MovementEditorWindow.DefaultPlusTolerances,  Is.EqualTo(Approved));
        }

        [Test]
        public void NewMovement_StartsWithApprovedTolerances()
        {
            _window.OpenNewDefinition();
            var w = GetWorking();

            Assert.That(Field(w, "MinusTolerance"), Is.EqualTo(Approved));
            Assert.That(Field(w, "PlusTolerance"),  Is.EqualTo(Approved));
        }

        // ── CSV frame apply preserves tolerances ──────────────────────────────

        [Test]
        public void ApplyCsvFrame_ChangesTargetsButKeepsTolerances()
        {
            _window.OpenNewDefinition();

            var angles = new[] { 5f, 10f, 15f, 20f, 25f, 30f, 35f, 40f, 45f, 50f };
            var csv = RecordingReadResult.Ok(
                new[] { new CsvFrame(100L, HandSide.Right, angles, new Vector3[21], new Vector3[21]) },
                HandSide.Right, 100L);

            typeof(MovementEditorWindow)
                .GetField("_loadedCsv", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(_window, csv);
            typeof(MovementEditorWindow)
                .GetField("_selectedFrameIndex", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(_window, 0);

            typeof(MovementEditorWindow)
                .GetMethod("ApplySelectedPose", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(_window, null);

            var w = GetWorking();
            Assert.That(Field(w, "TargetAngles"), Is.EqualTo(angles),
                "CSV frame must set the target angles.");
            Assert.That(Field(w, "MinusTolerance"), Is.EqualTo(Approved),
                "CSV frame apply must not overwrite tolerances.");
            Assert.That(Field(w, "PlusTolerance"), Is.EqualTo(Approved),
                "CSV frame apply must not overwrite tolerances.");
        }
    }
}
