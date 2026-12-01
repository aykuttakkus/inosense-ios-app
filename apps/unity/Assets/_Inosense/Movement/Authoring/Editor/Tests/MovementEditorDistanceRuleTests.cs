using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Inosense.Movement.Editor.Tests
{
    public class MovementEditorDistanceRuleTests
    {
        private MovementEditorWindow _window;

        [SetUp]
        public void SetUp() => _window = EditorWindow.GetWindow<MovementEditorWindow>("Movement Editor");

        [TearDown]
        public void TearDown()
        {
            if (_window != null) _window.Close();
        }

        private object Working() => typeof(MovementEditorWindow)
            .GetField("_working", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(_window);

        private static T Field<T>(object target, string name) =>
            (T)target.GetType().GetField(name).GetValue(target);

        private void Invoke(string name) => typeof(MovementEditorWindow)
            .GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(_window, null);

        private static Vector3[] Normalized21()
        {
            var landmarks = new Vector3[HandLandmarkId.Count];
            landmarks[HandLandmarkId.PinkyMcp] = new Vector3(1f, 0f, 0f);
            landmarks[HandLandmarkId.ThumbTip] = new Vector3(0.2f, 0f, 0f);
            landmarks[HandLandmarkId.IndexTip] = new Vector3(0.4f, 0f, 0f);
            return landmarks;
        }

        [Test]
        public void AddDistanceRule_AddsEditableThumbIndexRule()
        {
            _window.OpenNewDefinition();
            Invoke("AddDistanceRule");

            var rules = Field<List<MovementDefinition.DistanceRule>>(Working(), "DistanceRules");
            Assert.That(rules, Has.Count.EqualTo(1));
            Assert.That(rules[0].pointA, Is.EqualTo(HandLandmarkId.ThumbTip));
            Assert.That(rules[0].pointB, Is.EqualTo(HandLandmarkId.IndexTip));
            Assert.That(rules[0].minRatio, Is.EqualTo(0f));
            Assert.That(rules[0].maxRatio, Is.EqualTo(1f));
        }

        [Test]
        public void ApplySelectedPose_ShowsRatioWithoutChangingManualThresholds()
        {
            _window.OpenNewDefinition();
            Invoke("AddDistanceRule");
            var rules = Field<List<MovementDefinition.DistanceRule>>(Working(), "DistanceRules");
            rules[0] = new MovementDefinition.DistanceRule {
                pointA = HandLandmarkId.ThumbTip,
                pointB = HandLandmarkId.IndexTip,
                minRatio = 0.12f,
                maxRatio = 0.34f,
            };

            var frame = new CsvFrame(0L, HandSide.Right, new float[10], new Vector3[21], Normalized21());
            var result = RecordingReadResult.Ok(new[] { frame }, HandSide.Right, 0L);
            typeof(MovementEditorWindow).GetField("_loadedCsv", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(_window, result);
            typeof(MovementEditorWindow).GetField("_selectedFrameIndex", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(_window, 0);

            Invoke("ApplySelectedPose");

            Assert.That(rules[0].minRatio, Is.EqualTo(0.12f));
            Assert.That(rules[0].maxRatio, Is.EqualTo(0.34f));
            var previews = (List<float?>)typeof(MovementEditorWindow)
                .GetField("_distancePreviewRatios", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(_window);
            Assert.That(previews[0], Is.EqualTo(0.2f).Within(0.0001f));
        }

        [Test]
        public void SaveDefinition_PersistsDistanceRules()
        {
            _window.OpenNewDefinition();
            Invoke("AddDistanceRule");
            var working = Working();
            working.GetType().GetField("Name").SetValue(working, "DistanceRuleRoundTrip");
            typeof(MovementEditorWindow).GetField("_working", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(_window, working);

            Invoke("SaveDefinition");

            var saved = Field<MovementDefinition>(Working(), "OpenAsset");
            try
            {
                Assert.That(saved.distanceRules, Has.Length.EqualTo(1));
                Assert.That(saved.distanceRules[0].pointA, Is.EqualTo(HandLandmarkId.ThumbTip));
            }
            finally
            {
                if (saved != null) AssetDatabase.DeleteAsset(AssetDatabase.GetAssetPath(saved));
            }
        }

        [Test]
        public void InvalidDistanceRule_IsRejectedBeforeSave()
        {
            _window.OpenNewDefinition();
            Invoke("AddDistanceRule");
            var rules = Field<List<MovementDefinition.DistanceRule>>(Working(), "DistanceRules");
            rules[0] = new MovementDefinition.DistanceRule {
                pointA = HandLandmarkId.ThumbTip,
                pointB = HandLandmarkId.ThumbTip,
                minRatio = 0.4f,
                maxRatio = 0.1f,
            };

            var isValid = (bool)typeof(MovementEditorWindow)
                .GetMethod("HasValidDistanceRules", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(_window, null);
            Assert.That(isValid, Is.False);
        }

        [Test]
        public void ApplySelectedPose_NullNormalizedLandmarks_MarksDistancePreviewMissing()
        {
            _window.OpenNewDefinition();
            Invoke("AddDistanceRule");
            var frame = new CsvFrame(0L, HandSide.Right, new float[10], new Vector3[21], null);
            var result = RecordingReadResult.Ok(new[] { frame }, HandSide.Right, 0L);
            typeof(MovementEditorWindow).GetField("_loadedCsv", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(_window, result);
            typeof(MovementEditorWindow).GetField("_selectedFrameIndex", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(_window, 0);

            Invoke("ApplySelectedPose");

            Assert.That((bool)typeof(MovementEditorWindow)
                .GetField("_distancePreviewMissingNormalized", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(_window), Is.True);
        }
    }
}
