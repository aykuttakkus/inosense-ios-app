using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;

namespace Inosense.Movement
{
    public class MovementOrchestrator : MonoBehaviour
    {
        [SerializeField] Transform _activeMovementSetsRoot;

        private MovementSet[] _sets;

#if UNITY_WEBGL && !UNITY_EDITOR
        private const float MovementRulePanelPublishInterval = 0.1f;
        private float _nextMovementRulePanelPublishAt;

        [DllImport("__Internal")]
        private static extern void InosenseBridge_PublishMovementRules(string payload);
#endif

        public Transform ActiveMovementSetsRoot => _activeMovementSetsRoot;
        public bool HasMatch { get; private set; }
        public MovementDefinition MatchedDefinition { get; private set; }
        // Read by diagnostics only. These describe the last active definition
        // evaluated during the current frame; they do not alter matching order.
        public MovementDefinition LastEvaluatedDefinition { get; private set; }
        public FailureReason LastFailureReason { get; private set; }

        private void Awake() => CacheSets();

        private void CacheSets()
        {
            if (_activeMovementSetsRoot == null) { _sets = System.Array.Empty<MovementSet>(); return; }
            var list = new List<MovementSet>();
            for (int i = 0; i < _activeMovementSetsRoot.childCount; i++)
            {
                var set = _activeMovementSetsRoot.GetChild(i).GetComponent<MovementSet>();
                if (set != null) list.Add(set);
            }
            _sets = list.ToArray();
        }

        private void LateUpdate()
        {
            var frame = TrackingController.Instance != null
                ? TrackingController.Instance.LastFrame
                : TrackingFrame.Stale;
            EvaluateFrame(frame);
            PublishMovementRulePanel(frame);
        }

        private void EvaluateFrame(TrackingFrame frame)
        {
            HasMatch = false;
            MatchedDefinition = null;
            LastEvaluatedDefinition = null;
            LastFailureReason = FailureReason.InvalidDefinition;

            if (_activeMovementSetsRoot == null ||
                !_activeMovementSetsRoot.gameObject.activeInHierarchy) return;

            if (_sets == null) return;

            for (int s = 0; s < _sets.Length; s++)
            {
                var set = _sets[s];
                if (set == null || !set.isActiveAndEnabled) continue;
                var entries = set.Entries;
                if (entries == null) continue;
                for (int e = 0; e < entries.Length; e++)
                {
                    var entry = entries[e];
                    if (entry == null || !entry.isActiveAndEnabled) continue;
                    var def = entry.Definition;
                    if (def == null) continue;
                    var result = MovementEvaluator.Evaluate(frame, def);
                    LastEvaluatedDefinition = def;
                    LastFailureReason = result.FailureReason;
                    if (result.IsCorrect)
                    {
                        HasMatch = true;
                        MatchedDefinition = def;
                        return;
                    }
                }
            }
        }

        private void PublishMovementRulePanel(TrackingFrame frame)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            if (Time.unscaledTime < _nextMovementRulePanelPublishAt) return;
            _nextMovementRulePanelPublishAt = Time.unscaledTime + MovementRulePanelPublishInterval;
            InosenseBridge_PublishMovementRules(BuildMovementRulePanelPayload(frame));
#endif
        }

        private string BuildMovementRulePanelPayload(TrackingFrame frame)
        {
            var movements = new List<MovementPanelMovement>();
            if (_activeMovementSetsRoot == null ||
                !_activeMovementSetsRoot.gameObject.activeInHierarchy ||
                _sets == null)
                return JsonUtility.ToJson(new MovementPanelPayload { movements = movements.ToArray() });

            for (int s = 0; s < _sets.Length; s++)
            {
                var set = _sets[s];
                if (set == null || !set.isActiveAndEnabled) continue;
                var entries = set.Entries;
                if (entries == null) continue;
                for (int e = 0; e < entries.Length; e++)
                {
                    var entry = entries[e];
                    if (entry == null || !entry.isActiveAndEnabled || entry.Definition == null) continue;
                    var definition = entry.Definition;
                    var report = MovementEvaluator.EvaluateDetailed(frame, definition);
                    var groups = new List<MovementPanelGroup>();
                    AddAngleGroup(groups, definition, report.AngleRulePassed);
                    AddDistanceGroup(groups, definition, report.DistanceRulePassed);
                    AddFlexionGroup(groups, definition, report.FlexionLimitPassed);
                    movements.Add(new MovementPanelMovement
                    {
                        name = definition.name,
                        groups = groups.ToArray(),
                    });
                }
            }

            return JsonUtility.ToJson(new MovementPanelPayload { movements = movements.ToArray() });
        }

        private static void AddAngleGroup(List<MovementPanelGroup> groups, MovementDefinition definition,
            bool[] passed)
        {
            var rules = definition.jointAngleRules;
            if (rules == null || rules.Length == 0) return;
            var items = new MovementPanelItem[rules.Length];
            for (int i = 0; i < rules.Length; i++)
                items[i] = new MovementPanelItem
                {
                    label = rules[i].jointId.ToString(),
                    passed = IsPassed(passed, i),
                };
            groups.Add(new MovementPanelGroup { label = "Angle", items = items });
        }

        private static void AddDistanceGroup(List<MovementPanelGroup> groups, MovementDefinition definition,
            bool[] passed)
        {
            var rules = definition.distanceRules;
            if (rules == null || rules.Length == 0) return;
            var items = new MovementPanelItem[rules.Length];
            for (int i = 0; i < rules.Length; i++)
                items[i] = new MovementPanelItem
                {
                    label = LandmarkLabel(rules[i].pointA) + " ↔ " + LandmarkLabel(rules[i].pointB),
                    passed = IsPassed(passed, i),
                };
            groups.Add(new MovementPanelGroup { label = "Distance", items = items });
        }

        private static void AddFlexionGroup(List<MovementPanelGroup> groups, MovementDefinition definition,
            bool[] passed)
        {
            var rules = definition.fingerFlexionLimitRules;
            if (rules == null || rules.Length == 0) return;
            var items = new MovementPanelItem[rules.Length];
            for (int i = 0; i < rules.Length; i++)
                items[i] = new MovementPanelItem
                {
                    label = rules[i].finger.ToString(),
                    passed = IsPassed(passed, i),
                };
            groups.Add(new MovementPanelGroup { label = "Flexion", items = items });
        }

        private static bool IsPassed(bool[] passed, int index) =>
            passed != null && index >= 0 && index < passed.Length && passed[index];

        private static string LandmarkLabel(int landmark) => landmark switch
        {
            HandLandmarkId.Wrist => "Wrist",
            HandLandmarkId.ThumbCmc => "Thumb CMC",
            HandLandmarkId.ThumbMcp => "Thumb MCP",
            HandLandmarkId.ThumbIp => "Thumb IP",
            HandLandmarkId.ThumbTip => "Thumb tip",
            HandLandmarkId.IndexMcp => "Index MCP",
            HandLandmarkId.IndexPip => "Index PIP",
            HandLandmarkId.IndexDip => "Index DIP",
            HandLandmarkId.IndexTip => "Index tip",
            HandLandmarkId.MiddleMcp => "Middle MCP",
            HandLandmarkId.MiddlePip => "Middle PIP",
            HandLandmarkId.MiddleDip => "Middle DIP",
            HandLandmarkId.MiddleTip => "Middle tip",
            HandLandmarkId.RingMcp => "Ring MCP",
            HandLandmarkId.RingPip => "Ring PIP",
            HandLandmarkId.RingDip => "Ring DIP",
            HandLandmarkId.RingTip => "Ring tip",
            HandLandmarkId.PinkyMcp => "Pinky MCP",
            HandLandmarkId.PinkyPip => "Pinky PIP",
            HandLandmarkId.PinkyDip => "Pinky DIP",
            HandLandmarkId.PinkyTip => "Pinky tip",
            _ => "Landmark " + landmark,
        };

        [System.Serializable]
        private sealed class MovementPanelPayload
        {
            public MovementPanelMovement[] movements;
        }

        [System.Serializable]
        private sealed class MovementPanelMovement
        {
            public string name;
            public MovementPanelGroup[] groups;
        }

        [System.Serializable]
        private sealed class MovementPanelGroup
        {
            public string label;
            public MovementPanelItem[] items;
        }

        [System.Serializable]
        private sealed class MovementPanelItem
        {
            public string label;
            public bool passed;
        }

#if UNITY_EDITOR
        public void SetActiveRootForTest(Transform root)
        {
            _activeMovementSetsRoot = root;
            CacheSets();
            foreach (var set in _sets)
                set.RebuildEntriesForTest();
        }

        public void InjectFrameForTest(TrackingFrame frame) => EvaluateFrame(frame);

        public string BuildMovementRulePanelPayloadForTest(TrackingFrame frame) =>
            BuildMovementRulePanelPayload(frame);
#endif
    }
}
