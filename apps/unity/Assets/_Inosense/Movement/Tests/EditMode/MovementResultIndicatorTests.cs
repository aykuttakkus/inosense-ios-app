using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace Inosense.Movement.Tests.EditMode
{
    public class MovementResultIndicatorTests
    {
        private GameObject              _indicatorGo;
        private GameObject              _orchestratorGo;
        private GameObject              _correctState;
        private GameObject              _incorrectState;
        private Text                    _label;
        private MovementResultIndicator _indicator;
        private MovementOrchestrator    _orchestrator;
        private GameObject              _hierarchyRootGo;

        [SetUp]
        public void SetUp()
        {
            _orchestratorGo = new GameObject("Orchestrator");
            _orchestrator   = _orchestratorGo.AddComponent<MovementOrchestrator>();

            _indicatorGo    = new GameObject("Indicator");
            _indicator      = _indicatorGo.AddComponent<MovementResultIndicator>();

            _correctState   = new GameObject("CorrectState");
            _incorrectState = new GameObject("IncorrectState");
            var labelGo     = new GameObject("MovementName");
            _label          = labelGo.AddComponent<Text>();

            Set("_orchestrator",       _orchestrator);
            Set("_correctState",       _correctState);
            Set("_incorrectState",     _incorrectState);
            Set("_movementNameLabel",  _label);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var go in new[] { _indicatorGo, _orchestratorGo, _correctState,
                                       _incorrectState, _label != null ? _label.gameObject : null })
                if (go != null) Object.DestroyImmediate(go);
            if (_hierarchyRootGo != null) Object.DestroyImmediate(_hierarchyRootGo);
        }

        private void Set(string field, object value) =>
            typeof(MovementResultIndicator)
                .GetField(field, BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(_indicator, value);

        private void TriggerLateUpdate() =>
            typeof(MovementResultIndicator)
                .GetMethod("LateUpdate", BindingFlags.NonPublic | BindingFlags.Instance)
                .Invoke(_indicator, null);

        static Vector3[] Collinear21()
        {
            var lms = new Vector3[21];
            for (int i = 0; i < 21; i++) lms[i] = new Vector3(i * 0.02f, 0f, 0f);
            return lms;
        }

        private MovementDefinition InjectMatch(string name)
        {
            var def = ScriptableObject.CreateInstance<MovementDefinition>();
            def.name     = name;
            def.handSide = HandSide.Right;
            def.jointAngleRules = new MovementDefinition.JointAngleRule[10];
            for (int i = 0; i < 10; i++)
                def.jointAngleRules[i] = new MovementDefinition.JointAngleRule
                    { jointId = (JointAngleId)i, targetAngle = 0f, minusTolerance = 5f, plusTolerance = 5f };

            _hierarchyRootGo = new GameObject("root");
            var setGo   = new GameObject("set");
            setGo.transform.SetParent(_hierarchyRootGo.transform);
            var entryGo = new GameObject("entry");
            entryGo.transform.SetParent(setGo.transform);
            var entry   = entryGo.AddComponent<MovementEntry>();
            entry.SetDefinitionForTest(def);
            setGo.AddComponent<MovementSet>();

            _orchestrator.SetActiveRootForTest(_hierarchyRootGo.transform);

            var lms  = Collinear21();
            var hand = new HandData(true, lms, lms);
            _orchestrator.InjectFrameForTest(
                new TrackingFrame(true, HandData.Absent, hand));
            return def;
        }

        // ── tests ────────────────────────────────────────────────────────────

        [Test]
        public void NoMatch_ShowsIncorrectState_AndEmptyName()
        {
            TriggerLateUpdate();
            Assert.That(_incorrectState.activeSelf, Is.True);
            Assert.That(_correctState.activeSelf,   Is.False);
            Assert.That(_label.text, Is.Empty);
        }

        [Test]
        public void Match_ShowsCorrectState_AndAssetName()
        {
            var def = InjectMatch("Yumruk");
            TriggerLateUpdate();

            Assert.That(_correctState.activeSelf,   Is.True);
            Assert.That(_incorrectState.activeSelf, Is.False);
            Assert.That(_label.text, Is.EqualTo("Yumruk"));

            ScriptableObject.DestroyImmediate(def);
        }

        [Test]
        public void MatchThenNoMatch_TogglesBackAndClearsName()
        {
            var def = InjectMatch("Yumruk");
            TriggerLateUpdate();
            Assert.That(_correctState.activeSelf, Is.True);

            _orchestrator.InjectFrameForTest(TrackingFrame.Stale);
            TriggerLateUpdate();

            Assert.That(_correctState.activeSelf,   Is.False);
            Assert.That(_incorrectState.activeSelf, Is.True);
            Assert.That(_label.text, Is.Empty, "Name must clear when there is no match.");

            ScriptableObject.DestroyImmediate(def);
        }

        [Test]
        public void NullOrchestrator_ShowsIncorrectState()
        {
            Set("_orchestrator", null);
            TriggerLateUpdate();
            Assert.That(_incorrectState.activeSelf, Is.True);
            Assert.That(_correctState.activeSelf,   Is.False);
            Assert.That(_label.text, Is.Empty);
        }
    }
}
