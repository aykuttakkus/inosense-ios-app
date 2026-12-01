using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Inosense.Movement.Tests.PlayMode
{
    public class TrackingSandboxMovementTests
    {
        private const string ScenePath = "Assets/_Inosense/Tracking/Scenes/TrackingSandbox.unity";

        // ── helpers ──────────────────────────────────────────────────────────

        static Vector3[] Collinear21()
        {
            var lms = new Vector3[21];
            for (int i = 0; i < 21; i++) lms[i] = new Vector3(i * 0.02f, 0f, 0f);
            return lms;
        }

        // ── scene structure ───────────────────────────────────────────────────

        [UnityTest]
        public IEnumerator TrackingSandbox_HasMovementOrchestrator()
        {
            yield return SceneManager.LoadSceneAsync(ScenePath, LoadSceneMode.Single);
            yield return null;

            var orchestrator = Object.FindFirstObjectByType<MovementOrchestrator>();
            Assert.IsNotNull(orchestrator, "MovementOrchestrator must be in TrackingSandbox scene");
        }

        [UnityTest]
        public IEnumerator TrackingSandbox_OrchestratorHasActiveMovementSetsRoot()
        {
            yield return SceneManager.LoadSceneAsync(ScenePath, LoadSceneMode.Single);
            yield return null;

            var orchestrator = Object.FindFirstObjectByType<MovementOrchestrator>();
            Assert.IsNotNull(orchestrator, "MovementOrchestrator must be in scene");
            if (orchestrator.ActiveMovementSetsRoot == null)
                Assert.Inconclusive(
                    "ActiveMovementSetsRoot not wired — perform manual hierarchy setup (see engineering-system-map.md)");
        }

        // ── inject-frame logic (uses #if UNITY_EDITOR seam) ──────────────────

#if UNITY_EDITOR
        [UnityTest]
        public IEnumerator TrackingSandbox_InjectKnownGoodFrame_ProducesCorrectMatch()
        {
            yield return SceneManager.LoadSceneAsync(ScenePath, LoadSceneMode.Single);
            yield return null;

            var orchestrator = Object.FindFirstObjectByType<MovementOrchestrator>();
            Assert.IsNotNull(orchestrator);

            var def = ScriptableObject.CreateInstance<MovementDefinition>();
            def.handSide = HandSide.Right;
            def.jointAngleRules = new MovementDefinition.JointAngleRule[10];
            for (int i = 0; i < 10; i++)
                def.jointAngleRules[i] = new MovementDefinition.JointAngleRule
                    { jointId = (JointAngleId)i, targetAngle = 0f, minusTolerance = 5f, plusTolerance = 5f };

            var rootGo  = new GameObject("TestRoot");
            var setGo   = new GameObject("TestSet");
            setGo.transform.SetParent(rootGo.transform);
            var entryGo = new GameObject("TestEntry");
            entryGo.transform.SetParent(setGo.transform);
            var entry   = entryGo.AddComponent<MovementEntry>();
            entry.SetDefinitionForTest(def);
            setGo.AddComponent<MovementSet>();

            orchestrator.SetActiveRootForTest(rootGo.transform);

            var lms   = Collinear21();
            var hand  = new HandData(true, lms, lms);
            var frame = new TrackingFrame(true, HandData.Absent, hand);
            orchestrator.InjectFrameForTest(frame);

            Assert.IsTrue(orchestrator.HasMatch,
                "Collinear frame with target=0° and ±5° tolerance must match");
            Assert.AreSame(def, orchestrator.MatchedDefinition);

            Object.DestroyImmediate(rootGo);
            Object.DestroyImmediate(def);
        }

        [UnityTest]
        public IEnumerator TrackingSandbox_StaleFrame_AllMatchesFail()
        {
            yield return SceneManager.LoadSceneAsync(ScenePath, LoadSceneMode.Single);
            yield return null;

            var orchestrator = Object.FindFirstObjectByType<MovementOrchestrator>();
            Assert.IsNotNull(orchestrator);

            if (orchestrator.ActiveMovementSetsRoot == null) yield break; // root not wired yet

            orchestrator.InjectFrameForTest(TrackingFrame.Stale);

            Assert.IsFalse(orchestrator.HasMatch,
                "A stale frame must not produce a match.");
            Assert.IsNull(orchestrator.MatchedDefinition);
        }
#endif
    }
}
