using System.Reflection;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Inosense.Movement.Editor.Tests
{
    public class MovementEditorWorkflowTests
    {
        private const string TempFolder = "Assets/__MovementWorkflowTest__";
        private MovementEditorWindow _window;

        [SetUp]
        public void SetUp()
        {
            _window = EditorWindow.GetWindow<MovementEditorWindow>("Movement Editor");
            if (!AssetDatabase.IsValidFolder(TempFolder))
                AssetDatabase.CreateFolder("Assets", "__MovementWorkflowTest__");
        }

        [TearDown]
        public void TearDown()
        {
            if (_window != null) { _window.Close(); _window = null; }
            if (AssetDatabase.IsValidFolder(TempFolder))
                AssetDatabase.DeleteAsset(TempFolder);
        }

        // ── reflection helpers ────────────────────────────────────────────────

        private object GetWorking() =>
            typeof(MovementEditorWindow).GetField("_working", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(_window);

        private bool HasWorking() =>
            (bool)typeof(MovementEditorWindow).GetField("_hasWorking", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(_window);

        private static T F<T>(object w, string name) => (T)w.GetType().GetField(name).GetValue(w);

        private void Invoke(string method, params object[] args) =>
            typeof(MovementEditorWindow)
                .GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(_window, args);

        private static Q Q<Q>(VisualElement root, string name) where Q : VisualElement => root.Q<Q>(name);

        private MovementDefinition MakeDefAsset(string name, HandSide side)
        {
            var def = ScriptableObject.CreateInstance<MovementDefinition>();
            def.handSide = side;
            def.jointAngleRules = new MovementDefinition.JointAngleRule[10];
            for (int i = 0; i < 10; i++)
                def.jointAngleRules[i] = new MovementDefinition.JointAngleRule
                    { jointId = (JointAngleId)i, targetAngle = i * 3f, minusTolerance = 10f, plusTolerance = 10f };
            AssetDatabase.CreateAsset(def, $"{TempFolder}/{name}.asset");
            return def;
        }

        // ── Helper: set Name field in working state ───────────────────────────

        private void SetWorkingName(string name)
        {
            var w = GetWorking();
            w.GetType().GetField("Name").SetValue(w, name);
            typeof(MovementEditorWindow).GetField("_working", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(_window, w);
        }

        // ── Create / open / edit / copy ───────────────────────────────────────

        [Test]
        public void NewMovement_CreatesWorkingState()
        {
            _window.OpenNewDefinition();
            Assert.That(HasWorking(), Is.True);
            Assert.That(F<HandSide>(GetWorking(), "Side"), Is.EqualTo(HandSide.Right));
        }

        [Test]
        public void NewMovement_AngleRuleActive_AllFalse()
        {
            _window.OpenNewDefinition();
            var active = F<bool[]>(GetWorking(), "AngleRuleActive");
            Assert.That(active, Is.Not.Null.And.Length.EqualTo(10));
            Assert.That(active, Is.All.False, "New definition starts with all angle rules inactive");
        }

        [Test]
        public void OpenExisting_NewFormatAsset_OnlySelectedAnglesActive()
        {
            // Create asset with jointAngleRules (new format)
            var def = ScriptableObject.CreateInstance<MovementDefinition>();
            def.handSide = HandSide.Right;
            def.jointAngleRules = new MovementDefinition.JointAngleRule[]
            {
                new MovementDefinition.JointAngleRule
                    { jointId = JointAngleId.ThumbIP, targetAngle = 25f, minusTolerance = 5f, plusTolerance = 5f }
            };
            AssetDatabase.CreateAsset(def, $"{TempFolder}/new-format.asset");

            Invoke("OpenExistingDefinition", def);

            var w      = GetWorking();
            var active = F<bool[]>(w, "AngleRuleActive");
            Assert.That(active[(int)JointAngleId.ThumbIP], Is.True,  "ThumbIP must be active");
            Assert.That(active[(int)JointAngleId.ThumbMCP], Is.False, "ThumbMCP must be inactive");
            Assert.That(F<float[]>(w, "TargetAngles")[(int)JointAngleId.ThumbIP],
                Is.EqualTo(25f).Within(1e-3f));
        }

        [Test]
        public void ManualEdit_ActiveAngle_UpdatesWorkingAnglesAndTolerances()
        {
            _window.OpenNewDefinition();
            var root = _window.rootVisualElement;

            // Must activate checkbox first to access fields
            root.Q<Toggle>("active-0").value = true;

            root.Q<FloatField>("target-0").value = 42f;
            root.Q<FloatField>("minus-0").value  = 7f;
            root.Q<FloatField>("plus-0").value   = 9f;

            var w = GetWorking();
            Assert.That(F<float[]>(w, "TargetAngles")[0],   Is.EqualTo(42f).Within(1e-3f));
            Assert.That(F<float[]>(w, "MinusTolerance")[0], Is.EqualTo(7f).Within(1e-3f));
            Assert.That(F<float[]>(w, "PlusTolerance")[0],  Is.EqualTo(9f).Within(1e-3f));
        }

        [Test]
        public void CopyOppositeHand_FlipsSideAndClearsAsset()
        {
            var def = MakeDefAsset("copy-src", HandSide.Right);
            def.distanceRules = new[] { new MovementDefinition.DistanceRule {
                pointA = HandLandmarkId.ThumbTip,
                pointB = HandLandmarkId.IndexTip,
                minRatio = 0f,
                maxRatio = 0.3f,
            } };
            Invoke("OpenExistingDefinition", def);
            Invoke("CopyOppositeHand");

            var w = GetWorking();
            Assert.That(F<HandSide>(w, "Side"), Is.EqualTo(HandSide.Left));
            Assert.That(F<MovementDefinition>(w, "OpenAsset"), Is.Null,
                "A copied movement is a new unsaved definition.");
            var rules = F<List<MovementDefinition.DistanceRule>>(w, "DistanceRules");
            Assert.That(rules, Has.Count.EqualTo(1));
            Assert.That(rules[0].pointA, Is.EqualTo(HandLandmarkId.ThumbTip));
        }

        [Test]
        public void CopyOppositeHand_CopiesAngleRuleActive()
        {
            var def = MakeDefAsset("copy-active-src", HandSide.Right);
            Invoke("OpenExistingDefinition", def);  // 10 jointAngleRules → all 10 active

            Invoke("CopyOppositeHand");

            var active = F<bool[]>(GetWorking(), "AngleRuleActive");
            Assert.That(active, Is.Not.Null.And.Length.EqualTo(10));
            Assert.That(active, Is.All.True, "Copied working state must keep same active flags");
        }

        // ── Create flow (D3.1 / D3.2) ─────────────────────────────────────────

        [Test]
        public void CreateLibraryOnly_CreatesAssetWithJointAngleRules()
        {
            _window.OpenNewDefinition();
            var root = _window.rootVisualElement;

            // Activate ThumbIP rule
            root.Q<Toggle>($"active-{(int)JointAngleId.ThumbIP}").value = true;
            root.Q<FloatField>($"target-{(int)JointAngleId.ThumbIP}").value = 20f;

            SetWorkingName("LibraryOnly");
            _window.CreateDefinitionLibraryOnly();

            var saved = F<MovementDefinition>(GetWorking(), "OpenAsset");
            Assert.That(saved, Is.Not.Null, "CreateDefinitionLibraryOnly must create and open the asset");
            try
            {
                Assert.That(saved.jointAngleRules, Is.Not.Null.And.Length.EqualTo(1));
                Assert.That(saved.jointAngleRules[0].jointId, Is.EqualTo(JointAngleId.ThumbIP));
                Assert.That(saved.jointAngleRules[0].targetAngle, Is.EqualTo(20f).Within(1e-3f));
            }
            finally { AssetDatabase.DeleteAsset(AssetDatabase.GetAssetPath(saved)); }
        }

        // ── Save existing asset (D3.3) ────────────────────────────────────────

        [Test]
        public void SaveDefinition_UpdatesExistingAsset()
        {
            var def = MakeDefAsset("updatable", HandSide.Right);
            Invoke("OpenExistingDefinition", def);

            // Opens with all 10 rules active; deactivate all then activate only ThumbIP.
            var root = _window.rootVisualElement;
            for (int i = 0; i < 10; i++)
                root.Q<Toggle>($"active-{i}").value = false;
            root.Q<Toggle>($"active-{(int)JointAngleId.ThumbIP}").value = true;
            root.Q<FloatField>($"target-{(int)JointAngleId.ThumbIP}").value = 35f;

            Invoke("SaveDefinition");

            Assert.That(def.jointAngleRules, Is.Not.Null.And.Length.EqualTo(1));
            Assert.That(def.jointAngleRules[0].jointId,     Is.EqualTo(JointAngleId.ThumbIP));
            Assert.That(def.jointAngleRules[0].targetAngle, Is.EqualTo(35f).Within(1e-3f));
        }

        // ── D5.4 — Kayıt doğrulama kapısı ────────────────────────────────────

        [Test]
        public void CreateLibraryOnly_Blocked_WhenNoRulesActive()
        {
            _window.OpenNewDefinition();
            SetWorkingName("NoRulesDef");
            // No angle, distance or finger rules active

            LogAssert.Expect(LogType.Assert, new Regex("Canceling DisplayDialog: Kayıt Engellendi"));
            _window.CreateDefinitionLibraryOnly();

            var saved = F<MovementDefinition>(GetWorking(), "OpenAsset");
            Assert.That(saved, Is.Null,
                "No asset must be created when no rules are active");
        }

        [Test]
        public void SaveDefinition_Blocked_WhenAllAnglesDeactivated()
        {
            var def = MakeDefAsset("no-rules-save", HandSide.Right);
            Invoke("OpenExistingDefinition", def);

            // Deactivate all 10 angle checkboxes.
            var root = _window.rootVisualElement;
            for (int i = 0; i < 10; i++)
                root.Q<Toggle>($"active-{i}").value = false;

            LogAssert.Expect(LogType.Assert, new Regex("Canceling DisplayDialog: Kayıt Engellendi"));
            Invoke("SaveDefinition");

            // Save was blocked; original 10 rules must remain untouched on the asset.
            Assert.That(def.jointAngleRules, Is.Not.Null.And.Length.EqualTo(10),
                "Asset must not be overwritten when save is blocked");
        }

    }
}
