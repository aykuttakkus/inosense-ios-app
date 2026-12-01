using System.Linq;
using System.Reflection;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;

namespace Inosense.Movement.Editor.Tests
{
    public class MovementEditorStateTests
    {
        private MovementEditorWindow _window;
        private string _createdAssetPath;

        [SetUp]
        public void SetUp() =>
            _window = EditorWindow.GetWindow<MovementEditorWindow>("Movement Editor");

        [TearDown]
        public void TearDown()
        {
            if (_window != null) { _window.Close(); _window = null; }
            if (!string.IsNullOrEmpty(_createdAssetPath))
            {
                AssetDatabase.DeleteAsset(_createdAssetPath);
                _createdAssetPath = null;
            }
        }

        private static readonly FieldInfo WorkingField =
            typeof(MovementEditorWindow).GetField("_working", BindingFlags.Instance | BindingFlags.NonPublic);

        private object GetWorking() => WorkingField.GetValue(_window);
        private void   SetWorking(object w) => WorkingField.SetValue(_window, w);
        private static T F<T>(object w, string name) => (T)w.GetType().GetField(name).GetValue(w);

        private void Invoke(string method, params object[] args) =>
            typeof(MovementEditorWindow)
                .GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
                .Invoke(_window, args);

        // ── Working state only carries required fields ────────────────────────

        [Test]
        public void WorkingState_CarriesRequiredFields()
        {
            var wType = typeof(MovementEditorWindow)
                .GetNestedType("WorkingDefinition", BindingFlags.NonPublic);
            Assert.That(wType, Is.Not.Null);

            var fields = wType.GetFields(BindingFlags.Instance | BindingFlags.Public)
                .Select(f => f.Name).OrderBy(n => n).ToArray();

            Assert.That(fields, Is.EquivalentTo(new[]
            {
                "AngleRuleActive", "DistanceRules", "FingerFlexionLimitRules",
                "MinusTolerance", "Name", "OpenAsset", "PlusTolerance", "Side", "TargetAngles"
            }));
        }

        // ── New → activate rule → create → reopen round-trip ──────────────────

        [Test]
        public void CreateLibraryOnly_AndReopen_RoundTripsJointAngleRules()
        {
            _window.OpenNewDefinition();

            var w = GetWorking();
            w.GetType().GetField("Name").SetValue(w, "RoundTripDef");
            w.GetType().GetField("Side").SetValue(w, HandSide.Left);
            SetWorking(w);

            // Activate ThumbMCP (index 0) with specific values
            var w2      = GetWorking();
            var active  = F<bool[]>(w2, "AngleRuleActive");
            active[0]   = true;
            var targets = F<float[]>(w2, "TargetAngles");
            targets[0]  = 30f;
            F<float[]>(w2, "MinusTolerance")[0] = 12f;
            F<float[]>(w2, "PlusTolerance")[0]  = 14f;
            SetWorking(w2);

            _window.CreateDefinitionLibraryOnly();

            var saved = F<MovementDefinition>(GetWorking(), "OpenAsset");
            Assert.That(saved, Is.Not.Null, "CreateDefinitionLibraryOnly must create and open the asset.");
            _createdAssetPath = AssetDatabase.GetAssetPath(saved);

            Assert.That(saved.handSide, Is.EqualTo(HandSide.Left));
            Assert.That(saved.jointAngleRules, Is.Not.Null.And.Length.EqualTo(1));
            Assert.That(saved.jointAngleRules[0].jointId,       Is.EqualTo(JointAngleId.ThumbMCP));
            Assert.That(saved.jointAngleRules[0].targetAngle,   Is.EqualTo(30f).Within(1e-2f));
            Assert.That(saved.jointAngleRules[0].minusTolerance, Is.EqualTo(12f).Within(1e-2f));
            Assert.That(saved.jointAngleRules[0].plusTolerance,  Is.EqualTo(14f).Within(1e-2f));
            Assert.That(saved.distanceRules, Is.Empty);
            Assert.That(saved.fingerFlexionLimitRules, Is.Empty);

            // Reopen and confirm round-trip
            Invoke("OpenExistingDefinition", saved);
            var wr      = GetWorking();
            var activeR = F<bool[]>(wr, "AngleRuleActive");
            Assert.That(F<string>(wr, "Name"),   Is.EqualTo(saved.name));
            Assert.That(F<HandSide>(wr, "Side"), Is.EqualTo(HandSide.Left));
            Assert.That(activeR[0], Is.True,  "ThumbMCP must be active after reopen");
            Assert.That(activeR[1], Is.False, "ThumbIP must be inactive after reopen");
            Assert.That(F<float[]>(wr, "TargetAngles")[0],    Is.EqualTo(30f).Within(1e-2f));
            Assert.That(F<float[]>(wr, "MinusTolerance")[0],  Is.EqualTo(12f).Within(1e-2f));
            Assert.That(F<float[]>(wr, "PlusTolerance")[0],   Is.EqualTo(14f).Within(1e-2f));
            Assert.That(F<List<MovementDefinition.DistanceRule>>(wr, "DistanceRules"), Is.Empty);
        }
    }
}
