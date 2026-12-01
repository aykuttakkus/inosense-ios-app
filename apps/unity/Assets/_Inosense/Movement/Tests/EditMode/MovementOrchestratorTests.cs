using NUnit.Framework;
using UnityEngine;

namespace Inosense.Movement.Tests.EditMode
{
    public class MovementOrchestratorTests
    {
        private GameObject           _orchGo;
        private MovementOrchestrator _orchestrator;

        [SetUp]
        public void SetUp()
        {
            _orchGo       = new GameObject("TestOrchestrator");
            _orchestrator = _orchGo.AddComponent<MovementOrchestrator>();
        }

        [TearDown]
        public void TearDown()
        {
            if (_orchGo != null) Object.DestroyImmediate(_orchGo);
        }

        // ── helpers ──────────────────────────────────────────────────────────

        static Vector3[] Collinear21()
        {
            var lms = new Vector3[21];
            for (int i = 0; i < 21; i++) lms[i] = new Vector3(i * 0.02f, 0f, 0f);
            return lms;
        }

        static MovementDefinition MakeDef(float target = 0f, float tol = 5f,
            HandSide side = HandSide.Right)
        {
            var def = ScriptableObject.CreateInstance<MovementDefinition>();
            def.name     = $"def_{target}_{side}";
            def.handSide = side;
            def.jointAngleRules = new MovementDefinition.JointAngleRule[10];
            for (int i = 0; i < 10; i++)
                def.jointAngleRules[i] = new MovementDefinition.JointAngleRule
                    { jointId = (JointAngleId)i, targetAngle = target, minusTolerance = tol, plusTolerance = tol };
            return def;
        }

        static TrackingFrame RightHandFrame()
        {
            var lms  = Collinear21();
            var hand = new HandData(true, lms, lms);
            return new TrackingFrame(true, HandData.Absent, hand);
        }

        // Builds root → set[MovementSet] → entry[MovementEntry → def].
        // Caller owns destroy of returned root.
        static GameObject BuildSingleEntry(MovementDefinition def,
            bool setActive = true, bool entryActive = true)
        {
            var root     = new GameObject("root");
            var setGo    = new GameObject("set");
            setGo.transform.SetParent(root.transform);
            var entryGo  = new GameObject("entry");
            entryGo.transform.SetParent(setGo.transform);
            if (!entryActive) entryGo.SetActive(false);
            var entry = entryGo.AddComponent<MovementEntry>();
            entry.SetDefinitionForTest(def);
            if (!setActive) setGo.SetActive(false);
            setGo.AddComponent<MovementSet>();
            return root;
        }

        // ── tests ────────────────────────────────────────────────────────────

        [Test]
        public void NoRoot_HasNoMatch()
        {
            Assert.That(_orchestrator.HasMatch, Is.False);
            Assert.That(_orchestrator.MatchedDefinition, Is.Null);
        }

        [Test]
        public void StaleFrame_HasNoMatch()
        {
            var def  = MakeDef();
            var root = BuildSingleEntry(def);
            try
            {
                _orchestrator.SetActiveRootForTest(root.transform);
                _orchestrator.InjectFrameForTest(TrackingFrame.Stale);
                Assert.That(_orchestrator.HasMatch, Is.False);
                Assert.That(_orchestrator.MatchedDefinition, Is.Null);
            }
            finally { Object.DestroyImmediate(root); Object.DestroyImmediate(def); }
        }

        [Test]
        public void EmptySet_HasNoMatch()
        {
            var root  = new GameObject("root");
            var setGo = new GameObject("set");
            setGo.transform.SetParent(root.transform);
            setGo.AddComponent<MovementSet>();
            try
            {
                _orchestrator.SetActiveRootForTest(root.transform);
                _orchestrator.InjectFrameForTest(RightHandFrame());
                Assert.That(_orchestrator.HasMatch, Is.False);
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void NullDefinitionInEntry_IsSkipped()
        {
            var matching = MakeDef(target: 0f);
            var root  = new GameObject("root");
            var setGo = new GameObject("set");
            setGo.transform.SetParent(root.transform);
            var nullEntryGo = new GameObject("null-entry");
            nullEntryGo.transform.SetParent(setGo.transform);
            nullEntryGo.AddComponent<MovementEntry>(); // definition not set → null
            var matchEntryGo = new GameObject("match-entry");
            matchEntryGo.transform.SetParent(setGo.transform);
            var matchEntry = matchEntryGo.AddComponent<MovementEntry>();
            matchEntry.SetDefinitionForTest(matching);
            setGo.AddComponent<MovementSet>();
            try
            {
                _orchestrator.SetActiveRootForTest(root.transform);
                _orchestrator.InjectFrameForTest(RightHandFrame());
                Assert.That(_orchestrator.HasMatch, Is.True);
                Assert.That(_orchestrator.MatchedDefinition, Is.SameAs(matching));
            }
            finally { Object.DestroyImmediate(root); Object.DestroyImmediate(matching); }
        }

        [Test]
        public void FirstMatchingDefinition_Wins_SameSet()
        {
            var a = MakeDef(target: 0f);
            var b = MakeDef(target: 0f);
            var root  = new GameObject("root");
            var setGo = new GameObject("set");
            setGo.transform.SetParent(root.transform);
            var eaGo = new GameObject("entry-a");
            eaGo.transform.SetParent(setGo.transform);
            var ea = eaGo.AddComponent<MovementEntry>();
            ea.SetDefinitionForTest(a);
            var ebGo = new GameObject("entry-b");
            ebGo.transform.SetParent(setGo.transform);
            var eb = ebGo.AddComponent<MovementEntry>();
            eb.SetDefinitionForTest(b);
            setGo.AddComponent<MovementSet>();
            try
            {
                _orchestrator.SetActiveRootForTest(root.transform);
                _orchestrator.InjectFrameForTest(RightHandFrame());
                Assert.That(_orchestrator.HasMatch, Is.True);
                Assert.That(_orchestrator.MatchedDefinition, Is.SameAs(a),
                    "When several match, the first in hierarchy order wins.");
            }
            finally { Object.DestroyImmediate(root); Object.DestroyImmediate(a); Object.DestroyImmediate(b); }
        }

        [Test]
        public void NonMatchingBeforeMatching_SelectsTheMatching()
        {
            var outOfRange = MakeDef(target: 30f);
            var matching   = MakeDef(target: 0f);
            var root  = new GameObject("root");
            var setGo = new GameObject("set");
            setGo.transform.SetParent(root.transform);
            var e1Go = new GameObject("e1");
            e1Go.transform.SetParent(setGo.transform);
            var e1 = e1Go.AddComponent<MovementEntry>();
            e1.SetDefinitionForTest(outOfRange);
            var e2Go = new GameObject("e2");
            e2Go.transform.SetParent(setGo.transform);
            var e2 = e2Go.AddComponent<MovementEntry>();
            e2.SetDefinitionForTest(matching);
            setGo.AddComponent<MovementSet>();
            try
            {
                _orchestrator.SetActiveRootForTest(root.transform);
                _orchestrator.InjectFrameForTest(RightHandFrame());
                Assert.That(_orchestrator.MatchedDefinition, Is.SameAs(matching));
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(outOfRange);
                Object.DestroyImmediate(matching);
            }
        }

        [Test]
        public void NoneCorrect_HasNoMatch()
        {
            var def  = MakeDef(target: 30f);
            var root = BuildSingleEntry(def);
            try
            {
                _orchestrator.SetActiveRootForTest(root.transform);
                _orchestrator.InjectFrameForTest(RightHandFrame());
                Assert.That(_orchestrator.HasMatch, Is.False);
                Assert.That(_orchestrator.MatchedDefinition, Is.Null);
            }
            finally { Object.DestroyImmediate(root); Object.DestroyImmediate(def); }
        }

        [Test]
        public void MatchClearsThenRematchesOnLaterFrame()
        {
            var def  = MakeDef(target: 0f);
            var root = BuildSingleEntry(def);
            try
            {
                _orchestrator.SetActiveRootForTest(root.transform);

                _orchestrator.InjectFrameForTest(RightHandFrame());
                Assert.That(_orchestrator.HasMatch, Is.True, "initial match");

                _orchestrator.InjectFrameForTest(TrackingFrame.Stale);
                Assert.That(_orchestrator.HasMatch, Is.False, "match cleared when frame goes stale");

                _orchestrator.InjectFrameForTest(RightHandFrame());
                Assert.That(_orchestrator.HasMatch, Is.True, "re-matches on a later valid frame");
            }
            finally { Object.DestroyImmediate(root); Object.DestroyImmediate(def); }
        }

        [Test]
        public void DisabledSet_ProducesNoMatch()
        {
            var def  = MakeDef(target: 0f);
            var root = BuildSingleEntry(def, setActive: false);
            try
            {
                _orchestrator.SetActiveRootForTest(root.transform);
                _orchestrator.InjectFrameForTest(RightHandFrame());
                Assert.That(_orchestrator.HasMatch, Is.False,
                    "A disabled set must not produce a match.");
            }
            finally { Object.DestroyImmediate(root); Object.DestroyImmediate(def); }
        }

        [Test]
        public void DisabledEntry_ProducesNoMatch()
        {
            var def  = MakeDef(target: 0f);
            var root = BuildSingleEntry(def, entryActive: false);
            try
            {
                _orchestrator.SetActiveRootForTest(root.transform);
                _orchestrator.InjectFrameForTest(RightHandFrame());
                Assert.That(_orchestrator.HasMatch, Is.False,
                    "A disabled entry must not produce a match.");
            }
            finally { Object.DestroyImmediate(root); Object.DestroyImmediate(def); }
        }

        // ── Runtime aktif-pasif (cache sonrası toggle) ───────────────────────

        [Test]
        public void DisabledRootAfterCache_ProducesNoMatch()
        {
            var def     = MakeDef(target: 0f);
            var root    = new GameObject("root");
            var setGo   = new GameObject("set");
            setGo.transform.SetParent(root.transform);
            var entryGo = new GameObject("entry");
            entryGo.transform.SetParent(setGo.transform);
            var entry   = entryGo.AddComponent<MovementEntry>();
            entry.SetDefinitionForTest(def);
            setGo.AddComponent<MovementSet>();
            try
            {
                _orchestrator.SetActiveRootForTest(root.transform);
                _orchestrator.InjectFrameForTest(RightHandFrame());
                Assert.That(_orchestrator.HasMatch, Is.True, "precondition: match before disable");

                root.SetActive(false);
                _orchestrator.InjectFrameForTest(RightHandFrame());
                Assert.That(_orchestrator.HasMatch, Is.False,
                    "Root disabled at runtime must produce no match.");
            }
            finally { Object.DestroyImmediate(root); Object.DestroyImmediate(def); }
        }

        [Test]
        public void DisabledSetAfterCache_ProducesNoMatch()
        {
            var def     = MakeDef(target: 0f);
            var root    = new GameObject("root");
            var setGo   = new GameObject("set");
            setGo.transform.SetParent(root.transform);
            var entryGo = new GameObject("entry");
            entryGo.transform.SetParent(setGo.transform);
            var entry   = entryGo.AddComponent<MovementEntry>();
            entry.SetDefinitionForTest(def);
            setGo.AddComponent<MovementSet>();
            try
            {
                _orchestrator.SetActiveRootForTest(root.transform);
                _orchestrator.InjectFrameForTest(RightHandFrame());
                Assert.That(_orchestrator.HasMatch, Is.True, "precondition: match before disable");

                setGo.SetActive(false);
                _orchestrator.InjectFrameForTest(RightHandFrame());
                Assert.That(_orchestrator.HasMatch, Is.False,
                    "Set disabled at runtime must produce no match.");
            }
            finally { Object.DestroyImmediate(root); Object.DestroyImmediate(def); }
        }

        [Test]
        public void DisabledEntryAfterCache_ProducesNoMatch()
        {
            var def     = MakeDef(target: 0f);
            var root    = new GameObject("root");
            var setGo   = new GameObject("set");
            setGo.transform.SetParent(root.transform);
            var entryGo = new GameObject("entry");
            entryGo.transform.SetParent(setGo.transform);
            var entry   = entryGo.AddComponent<MovementEntry>();
            entry.SetDefinitionForTest(def);
            setGo.AddComponent<MovementSet>();
            try
            {
                _orchestrator.SetActiveRootForTest(root.transform);
                _orchestrator.InjectFrameForTest(RightHandFrame());
                Assert.That(_orchestrator.HasMatch, Is.True, "precondition: match before disable");

                entryGo.SetActive(false);
                _orchestrator.InjectFrameForTest(RightHandFrame());
                Assert.That(_orchestrator.HasMatch, Is.False,
                    "Entry disabled at runtime must produce no match.");
            }
            finally { Object.DestroyImmediate(root); Object.DestroyImmediate(def); }
        }

        [Test]
        public void InitiallyDisabledEntry_EnabledAfterCache_Matches()
        {
            var def     = MakeDef(target: 0f);
            var root    = new GameObject("root");
            var setGo   = new GameObject("set");
            setGo.transform.SetParent(root.transform);
            var entryGo = new GameObject("entry");
            entryGo.SetActive(false);
            entryGo.transform.SetParent(setGo.transform);
            var entry   = entryGo.AddComponent<MovementEntry>();
            entry.SetDefinitionForTest(def);
            setGo.AddComponent<MovementSet>();
            try
            {
                _orchestrator.SetActiveRootForTest(root.transform);
                _orchestrator.InjectFrameForTest(RightHandFrame());
                Assert.That(_orchestrator.HasMatch, Is.False,
                    "precondition: initially disabled entry must produce no match");

                entryGo.SetActive(true);
                _orchestrator.InjectFrameForTest(RightHandFrame());
                Assert.That(_orchestrator.HasMatch, Is.True,
                    "Entry enabled at runtime must match without cache rebuild.");
                Assert.That(_orchestrator.MatchedDefinition, Is.SameAs(def));
            }
            finally { Object.DestroyImmediate(root); Object.DestroyImmediate(def); }
        }

        [Test]
        public void FirstSetWins_WhenMultipleSetsMatch()
        {
            var defA = MakeDef(target: 0f);
            var defB = MakeDef(target: 0f);
            var root   = new GameObject("root");
            var set1Go = new GameObject("set1");
            set1Go.transform.SetParent(root.transform);
            var e1Go = new GameObject("e1");
            e1Go.transform.SetParent(set1Go.transform);
            var e1 = e1Go.AddComponent<MovementEntry>();
            e1.SetDefinitionForTest(defA);
            set1Go.AddComponent<MovementSet>();
            var set2Go = new GameObject("set2");
            set2Go.transform.SetParent(root.transform);
            var e2Go = new GameObject("e2");
            e2Go.transform.SetParent(set2Go.transform);
            var e2 = e2Go.AddComponent<MovementEntry>();
            e2.SetDefinitionForTest(defB);
            set2Go.AddComponent<MovementSet>();
            try
            {
                _orchestrator.SetActiveRootForTest(root.transform);
                _orchestrator.InjectFrameForTest(RightHandFrame());
                Assert.That(_orchestrator.HasMatch, Is.True);
                Assert.That(_orchestrator.MatchedDefinition, Is.SameAs(defA),
                    "First set in hierarchy order wins when multiple sets match.");
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(defA);
                Object.DestroyImmediate(defB);
            }
        }

        [Test]
        public void MovementRulePanelPayload_ReportsEachAngleIndependently()
        {
            var def = ScriptableObject.CreateInstance<MovementDefinition>();
            def.name = "panel-definition";
            def.handSide = HandSide.Right;
            def.jointAngleRules = new[]
            {
                new MovementDefinition.JointAngleRule
                {
                    jointId = JointAngleId.ThumbMCP, targetAngle = 0f,
                    minusTolerance = 5f, plusTolerance = 5f,
                },
                new MovementDefinition.JointAngleRule
                {
                    jointId = JointAngleId.ThumbIP, targetAngle = 30f,
                    minusTolerance = 5f, plusTolerance = 5f,
                },
            };
            def.distanceRules = System.Array.Empty<MovementDefinition.DistanceRule>();
            def.fingerFlexionLimitRules = System.Array.Empty<FingerFlexionLimitRule>();
            var root = BuildSingleEntry(def);
            try
            {
                _orchestrator.SetActiveRootForTest(root.transform);
                _orchestrator.InjectFrameForTest(RightHandFrame());
                string payload = _orchestrator.BuildMovementRulePanelPayloadForTest(RightHandFrame());

                StringAssert.Contains("\"name\":\"panel-definition\"", payload);
                StringAssert.Contains("\"label\":\"ThumbMCP\",\"passed\":true", payload);
                StringAssert.Contains("\"label\":\"ThumbIP\",\"passed\":false", payload);
                Assert.That(_orchestrator.HasMatch, Is.False,
                    "Payload üretimi genel eşleşme sonucunu değiştirmemelidir.");
            }
            finally { Object.DestroyImmediate(root); Object.DestroyImmediate(def); }
        }
    }
}
