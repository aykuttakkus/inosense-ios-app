using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Inosense.Movement.Editor.Tests
{
    public class MovementEditorWindowTests
    {
        private MovementEditorWindow _window;
        private readonly List<string> _tempPaths = new List<string>();

        [SetUp]
        public void SetUp()
        {
            _window = EditorWindow.GetWindow<MovementEditorWindow>("Movement Editor");
        }

        [TearDown]
        public void TearDown()
        {
            if (_window != null) { _window.Close(); _window = null; }
            foreach (var p in _tempPaths)
                if (p != null && File.Exists(p)) File.Delete(p);
            _tempPaths.Clear();
        }

        // ── Mevcut test ───────────────────────────────────────────────────────

        [Test]
        public void PreviewLifecycle_OpenCloseReopen_NoException()
        {
            Assert.DoesNotThrow(() =>
            {
                _window.Close();
                _window = null;
                var w = EditorWindow.GetWindow<MovementEditorWindow>("Movement Editor");
                w.Close();
                _window = null;
            });
        }

        // ── Karar 1: Editor initial state ─────────────────────────────────────

        [Test]
        public void NoWorkingDefinition_CsvControls_AreDisabled()
        {
            var root = _window.rootVisualElement;
            Assert.That(Q<Button>(root, "csv-import").enabledSelf, Is.False,
                "csv-import disabled without active definition");
            Assert.That(Q<ListView>(root, "csv-list").enabledSelf, Is.False,
                "csv-list disabled without active definition");
            Assert.That(Q<Button>(root, "apply-pose").enabledSelf, Is.False,
                "apply-pose disabled without active definition");
        }

        [Test]
        public void NewDefinition_EnablesCsvControls()
        {
            _window.OpenNewDefinition();
            var root = _window.rootVisualElement;
            Assert.That(Q<Button>(root, "csv-import").enabledSelf, Is.True,
                "csv-import enabled after new definition");
            Assert.That(Q<Button>(root, "apply-pose").enabledSelf, Is.False,
                "apply-pose still disabled — no frame selected");
        }

        [Test]
        public void EditorOpens_WithNoActiveDefinition()
        {
            _window.Close();
            _window = EditorWindow.GetWindow<MovementEditorWindow>("Movement Editor");
            Assert.That(Q<Button>(_window.rootVisualElement, "apply-pose").enabledSelf, Is.False,
                "apply-pose must be disabled after reopen — no active definition should auto-restore");
        }

        // ── CSV seçilmemiş durum ──────────────────────────────────────────────

        [Test]
        public void NewDefinition_NoCsv_CsvListDisabled()
        {
            _window.OpenNewDefinition();
            var root = _window.rootVisualElement;
            Assert.That(Q<Button>(root, "csv-import").enabledSelf, Is.True,
                "csv-import must be enabled with active definition");
            Assert.That(Q<ListView>(root, "csv-list").enabledSelf, Is.False,
                "csv-list must be disabled until CSV loaded successfully");
            Assert.That(Q<Button>(root, "apply-pose").enabledSelf, Is.False,
                "apply-pose disabled without loaded CSV");
        }

        [Test]
        public void CsvDeselected_ControlsDisabledAndListEmpty()
        {
            _window.OpenNewDefinition();
            var csvPath  = WriteTempCsv("deselect-test", 3, HandSide.Right);
            _window.LoadCsvDirect(csvPath);

            var root     = _window.rootVisualElement;
            var listView = Q<ListView>(root, "csv-list");

            Assert.That(listView.enabledSelf, Is.True,
                "csv-list enabled after successful CSV load");
            Assert.That(listView.itemsSource?.Count ?? 0, Is.EqualTo(3),
                "listView should have 3 items after load");

            _window.RefreshCsvList();

            Assert.That(listView.enabledSelf, Is.False,
                "csv-list disabled after CSV cleared");
            Assert.That(listView.itemsSource?.Count ?? 0, Is.EqualTo(0),
                "listView items cleared after deselect");
        }

        [Test]
        public void AfterRefresh_OldCsvDataCleared()
        {
            _window.OpenNewDefinition();
            var csvPath  = WriteTempCsv("refresh-test", 5, HandSide.Right);
            _window.LoadCsvDirect(csvPath);

            var root     = _window.rootVisualElement;
            var listView = Q<ListView>(root, "csv-list");
            Assert.That(listView.itemsSource?.Count ?? 0, Is.GreaterThan(0),
                "precondition: items loaded before refresh");

            _window.RefreshCsvList();

            Assert.That(listView.itemsSource?.Count ?? 0, Is.EqualTo(0),
                "items cleared after refresh");
        }

        [Test]
        public void AfterLoadCsv_FilenameLabel_ShowsFilename()
        {
            _window.OpenNewDefinition();
            var csvPath = WriteTempCsv("fn-test", 1, HandSide.Right);
            _window.LoadCsvDirect(csvPath);

            var label = Q<Label>(_window.rootVisualElement, "csv-filename");
            Assert.That(label, Is.Not.Null, "csv-filename label must exist");
            Assert.That(label.text, Is.Not.EqualTo("—"),
                "csv-filename must show actual filename after import");
            Assert.That(label.text, Does.EndWith(".csv"),
                "csv-filename must show .csv filename");
        }

        [Test]
        public void LoadCsvDirect_OldCaptureFormat_IsRejected()
        {
            _window.OpenNewDefinition();
            var capturePath = Path.Combine(
                Path.GetTempPath(), $"inosense_capture_{Guid.NewGuid():N}.csv");
            _tempPaths.Add(capturePath);

            var sb = new StringBuilder("timestampMs,handSide");
            for (int i = 0; i < 21; i++) sb.Append($",worldLm{i}X,worldLm{i}Y,worldLm{i}Z");
            for (int i = 0; i < 10; i++) sb.Append($",jointAngle{i}");
            sb.AppendLine(",palmMcpCurlIndex,palmMcpCurlMiddle,palmMcpCurlRing,palmMcpCurlPinky");
            sb.AppendLine(",spreadIndexMiddle,spreadMiddleRing,spreadRingPinky");
            sb.AppendLine(",thumbIndexSpread,thumbIndexPinch");
            File.WriteAllText(capturePath, sb.ToString(), Encoding.UTF8);

            _window.LoadCsvDirect(capturePath);

            var loaded = typeof(MovementEditorWindow)
                .GetField("_loadedCsv",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .GetValue(_window);
            Assert.That((bool)loaded.GetType().GetField("Success").GetValue(loaded), Is.False,
                "Old Capture CSV format must be rejected by TrackingRecordingReader");
        }

        // ── Karar 2: CSV satır formatı ────────────────────────────────────────

        [Test]
        public void CsvListView_ShowsTimestampAndAngles()
        {
            _window.OpenNewDefinition();
            var csvPath = WriteTempCsv("format-test", 2, HandSide.Right,
                startTs: 5042L, step: 1000L);
            _window.LoadCsvDirect(csvPath);

            var listView = Q<ListView>(_window.rootVisualElement, "csv-list");
            Assert.That(listView, Is.Not.Null, "csv-list must exist");
            Assert.That(listView.fixedItemHeight, Is.EqualTo(52),
                "fixedItemHeight must be 52 for 3-line rows");
            Assert.That(listView.itemsSource?.Count, Is.EqualTo(2),
                "itemsSource must have 2 frames");

            var item = (Label)listView.makeItem();
            listView.bindItem(item, 0);
            var text  = item.text;
            Assert.That(text, Is.Not.Null.And.Not.Empty, "bound item text must not be empty");

            var lines = text.Split('\n');
            Assert.That(lines.Length, Is.EqualTo(3),
                "each CSV item must have exactly 3 lines: timestamp + 5 angles + 5 angles");
            Assert.That(Regex.IsMatch(lines[0], @"^\d{2}:\d{2}\.\d{2}$"),
                $"line 0 must match mm:ss.ff format, got: '{lines[0]}'");

            var anglesLine1 = lines[1].Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var anglesLine2 = lines[2].Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            Assert.That(anglesLine1.Length, Is.EqualTo(5), "line 1 must have 5 angles (joints 0–4)");
            Assert.That(anglesLine2.Length, Is.EqualTo(5), "line 2 must have 5 angles (joints 5–9)");

            foreach (var part in anglesLine1)
                Assert.That(float.TryParse(part, NumberStyles.Float, CultureInfo.InvariantCulture, out _),
                    Is.True, $"angle '{part}' in line 1 is not a valid float");
            foreach (var part in anglesLine2)
                Assert.That(float.TryParse(part, NumberStyles.Float, CultureInfo.InvariantCulture, out _),
                    Is.True, $"angle '{part}' in line 2 is not a valid float");
        }

        // ── Neutral hand preview (Phase 3) ───────────────────────────────────

        [Test]
        public void OpenEditor_ShowsNeutralHand_NotCollapsed()
        {
            // Verify that InitPreview() applies the neutral pose immediately,
            // so the preview hand is visible (non-collapsed) even before any definition is loaded.
            var previewField = typeof(MovementEditorWindow)
                .GetField("_preview", BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.That(previewField, Is.Not.Null, "_preview field must exist");

            var preview = previewField.GetValue(_window) as MovementPreview;
            Assert.That(preview, Is.Not.Null, "Editor must initialize its MovementPreview.");
            var handRenderer = preview.HandRenderer;
            if (handRenderer == null)
            {
                // ReferenceHand prefab not found in test environment — skip visual check
                Assert.Inconclusive("ReferenceHand prefab not found; neutral-pose visual check skipped.");
                return;
            }

            var landmarksField = typeof(HandRenderer)
                .GetField("_landmarks", BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.That(landmarksField, Is.Not.Null, "_landmarks field must exist on HandRenderer");

            var landmarks = landmarksField.GetValue(handRenderer) as Transform[];
            Assert.That(landmarks, Is.Not.Null);
            Assert.That(landmarks.Length, Is.EqualTo(21));

            // Landmark 1 (ThumbProximal) must not be at origin in a neutral hand pose
            if (landmarks[1] != null)
            {
                Assert.That(landmarks[1].localPosition, Is.Not.EqualTo(Vector3.zero),
                    "Landmark 1 must be at non-zero position after neutral pose applied (not collapsed)");
            }
        }

        // ── Save gate (Phase 2) ───────────────────────────────────────────────

        [Test]
        public void Save_WithRoundTripError_IsBlocked()
        {
            // Test that the save gate mechanism works: 200° ThumbMCP fails round-trip.
            // The EditorHandAdapter applies 200° rotation; JointAngleCalculator computes
            // ~160° back (Vector3.Angle clamps to [0,180]). Error ≫ 0.5° → Validate returns false.
            var adapter = new MovementPreview();
            var angles  = new float[10];
            angles[0]   = 200f;
            bool valid  = adapter.Validate(angles, HandSide.Right, out float maxErr);
            Assert.That(valid,  Is.False,         "200° ThumbMCP must fail round-trip validation");
            Assert.That(maxErr, Is.GreaterThan(0.5f), "maxError must exceed 0.5°");
        }

        // ── No increment / decrement buttons (D2.3) ──────────────────────────

        [Test]
        public void IncrementDecrementButtons_DoNotExist()
        {
            _window.OpenNewDefinition();
            var root = _window.rootVisualElement;
            Assert.That(root.Q<Button>("inc-0"), Is.Null,
                "inc-0 button must not exist (removed in D2.3)");
            Assert.That(root.Q<Button>("dec-0"), Is.Null,
                "dec-0 button must not exist (removed in D2.3)");
        }

        // ── Checkbox (active toggle) behavior (D2.2) ─────────────────────────

        [Test]
        public void NewDefinition_AllAngles_StartInactive()
        {
            _window.OpenNewDefinition();
            var root = _window.rootVisualElement;
            for (int i = 0; i < 10; i++)
            {
                var toggle = Q<Toggle>(root, $"active-{i}");
                Assert.That(toggle, Is.Not.Null, $"active-{i} toggle must exist");
                Assert.That(toggle.value, Is.False, $"active-{i} must start inactive");
            }
        }

        [Test]
        public void ActivatingCheckbox_ShowsDetailFields()
        {
            _window.OpenNewDefinition();
            var root   = _window.rootVisualElement;
            var toggle = Q<Toggle>(root, "active-0");

            Assert.That(root.Q<VisualElement>("angle-detail-0").style.display.value,
                Is.EqualTo(DisplayStyle.None),
                "detail row must be hidden when inactive");

            toggle.value = true;

            Assert.That(root.Q<VisualElement>("angle-detail-0").style.display.value,
                Is.EqualTo(DisplayStyle.Flex),
                "detail row must be visible when active");
            Assert.That(Q<FloatField>(root, "target-0"), Is.Not.Null);
            Assert.That(Q<FloatField>(root, "minus-0"), Is.Not.Null);
            Assert.That(Q<FloatField>(root, "plus-0"),  Is.Not.Null);
        }

        [Test]
        public void DeactivatingCheckbox_HidesDetailFields()
        {
            _window.OpenNewDefinition();
            var root   = _window.rootVisualElement;
            var toggle = Q<Toggle>(root, "active-0");
            toggle.value = true;
            toggle.value = false;

            Assert.That(root.Q<VisualElement>("angle-detail-0").style.display.value,
                Is.EqualTo(DisplayStyle.None));
        }

        // ── Range label format (D2.2 — "Alt sınır – Üst sınır") ─────────────

        [Test]
        public void RangeLabel_ShowsDashFormat_WhenActive()
        {
            _window.OpenNewDefinition();
            var root = _window.rootVisualElement;
            Q<Toggle>(root, "active-0").value = true;

            Q<FloatField>(root, "target-0").value = 10f;
            Q<FloatField>(root, "minus-0").value  = 2f;
            Q<FloatField>(root, "plus-0").value   = 3f;

            var rangeLabel = Q<Label>(root, "range-0");
            Assert.That(rangeLabel, Is.Not.Null, "range-0 label must exist");
            Assert.That(rangeLabel.text, Does.Contain("8.0"),
                "range label must show lower = 10 − 2 = 8.0°");
            Assert.That(rangeLabel.text, Does.Contain("13.0"),
                "range label must show upper = 10 + 3 = 13.0°");
            Assert.That(rangeLabel.text, Does.Contain("–"),
                "range label must use dash (–), not ellipsis");
            Assert.That(rangeLabel.text, Does.Not.Contain("…"),
                "range label must not contain ellipsis character");
        }

        [Test]
        public void RangeLabel_UpdatesOnToleranceChange()
        {
            _window.OpenNewDefinition();
            var root = _window.rootVisualElement;
            Q<Toggle>(root, "active-0").value = true;

            Q<FloatField>(root, "target-0").value = 20f;
            Q<FloatField>(root, "minus-0").value  = 5f;
            Q<FloatField>(root, "plus-0").value   = 5f;

            var rangeLabel = Q<Label>(root, "range-0");
            Assert.That(rangeLabel.text, Does.Contain("15.0"));
            Assert.That(rangeLabel.text, Does.Contain("25.0"));

            Q<FloatField>(root, "minus-0").value = 10f;
            Assert.That(rangeLabel.text, Does.Contain("10.0"),
                "range label must update when minus tolerance changes");
        }

        // ── Parmak Durumu Kuralları UI (D2.5) ─────────────────────────────────

        [Test]
        public void AddFingerRuleButton_Exists()
        {
            _window.OpenNewDefinition();
            Assert.That(
                _window.rootVisualElement.Q<Button>("add-finger-rule"),
                Is.Not.Null, "add-finger-rule button must exist");
        }

        // ── Create / Save flow (D3) ───────────────────────────────────────────

        [Test]
        public void NewDefinition_ShowsCreateButton_NotSaveButton()
        {
            _window.OpenNewDefinition();
            var root = _window.rootVisualElement;
            var saveBtn   = root.Q<Button>("save-btn");
            var createBtn = root.Q<Button>("create-btn");
            Assert.That(saveBtn,   Is.Not.Null, "save-btn must exist in DOM");
            Assert.That(createBtn, Is.Not.Null, "create-btn must exist in DOM");
            Assert.That(saveBtn.style.display.value,
                Is.EqualTo(DisplayStyle.None),
                "save-btn must be hidden for new (unsaved) definition");
        }

        [Test]
        public void NoSetMembershipUI_InEditor()
        {
            var root = _window.rootVisualElement;
            Assert.That(root.Q<Button>("set-add"),    Is.Null, "Sete Ekle button must not exist");
            Assert.That(root.Q<Button>("set-remove"), Is.Null, "Setten Kaldır button must not exist");
            Assert.That(root.Q<VisualElement>("set-membership"), Is.Null, "set-membership section must not exist");
            Assert.That(root.Q<VisualElement>("create-confirm-panel"), Is.Null, "create-confirm-panel must not exist");
        }

        // ── Field width (D2.2 — narrow fixed-width fields) ───────────────────

        [Test]
        public void AngleFields_HaveNarrowFixedWidth()
        {
            _window.OpenNewDefinition();
            var root = _window.rootVisualElement;
            Q<Toggle>(root, "active-0").value = true;

            var target = Q<FloatField>(root, "target-0");
            var minus  = Q<FloatField>(root, "minus-0");
            var plus   = Q<FloatField>(root, "plus-0");

            // Width must be a fixed pixel value, not flexGrow
            Assert.That(target.style.width.value.value, Is.GreaterThan(0).And.LessThan(100),
                "target field must have narrow fixed width < 100px");
            Assert.That(minus.style.width.value.value,  Is.GreaterThan(0).And.LessThan(100),
                "minus field must have narrow fixed width < 100px");
            Assert.That(plus.style.width.value.value,   Is.GreaterThan(0).And.LessThan(100),
                "plus field must have narrow fixed width < 100px");
        }

        // ── D5.1 — İki bağımsız scroll kolonu ────────────────────────────────

        [Test]
        public void RightPanel_HasAngleRulesScrollColumn()
        {
            var col = _window.rootVisualElement.Q<VisualElement>("angle-rules-scroll");
            Assert.That(col, Is.Not.Null,
                "angle-rules-scroll must exist as an independent scroll column in the right panel");
        }

        [Test]
        public void RightPanel_HasOtherRulesScrollColumn()
        {
            var col = _window.rootVisualElement.Q<VisualElement>("other-rules-scroll");
            Assert.That(col, Is.Not.Null,
                "other-rules-scroll must exist as an independent scroll column in the right panel");
        }

        [Test]
        public void AngleRulesScroll_ContainsAngleToggle0()
        {
            var angleScroll = _window.rootVisualElement.Q<VisualElement>("angle-rules-scroll");
            Assert.That(angleScroll, Is.Not.Null);
            Assert.That(angleScroll.Q<Toggle>("active-0"), Is.Not.Null,
                "active-0 toggle must be inside angle-rules-scroll");
        }

        [Test]
        public void OtherRulesScroll_ContainsAddDistanceButton()
        {
            var otherScroll = _window.rootVisualElement.Q<VisualElement>("other-rules-scroll");
            Assert.That(otherScroll, Is.Not.Null);
            Assert.That(otherScroll.Q<Button>("add-distance-rule"), Is.Not.Null,
                "add-distance-rule must be inside other-rules-scroll");
        }

        // ── HAREKET KÜTÜPHANESİ sol sabit footer ─────────────────────────────

        [Test]
        public void LeftPanel_HasMovementLibraryFooter()
        {
            var footer = _window.rootVisualElement.Q<VisualElement>("movement-library-footer");
            Assert.That(footer, Is.Not.Null,
                "movement-library-footer must exist in the left panel");
        }

        [Test]
        public void MovementLibraryFooter_IsNotInsideScrollView()
        {
            var footer = _window.rootVisualElement.Q<VisualElement>("movement-library-footer");
            Assert.That(footer, Is.Not.Null, "movement-library-footer must exist");
            var parent = footer.parent;
            while (parent != null && parent != _window.rootVisualElement)
            {
                Assert.That(parent is ScrollView, Is.False,
                    $"movement-library-footer must not be inside a ScrollView (found {parent.GetType().Name})");
                parent = parent.parent;
            }
        }

        [Test]
        public void MovementLibraryFooter_ContainsSaveCreateDeleteButtons()
        {
            var footer = _window.rootVisualElement.Q<VisualElement>("movement-library-footer");
            Assert.That(footer, Is.Not.Null, "movement-library-footer must exist");
            Assert.That(footer.Q<Button>("save-btn"),   Is.Not.Null, "save-btn must be inside footer");
            Assert.That(footer.Q<Button>("create-btn"), Is.Not.Null, "create-btn must be inside footer");
            Assert.That(footer.Q<Button>("delete-btn"), Is.Not.Null, "delete-btn must be inside footer");
        }

        // ── D5.3 — Derece işareti kaldırıldı ─────────────────────────────────

        [Test]
        public void RangeLabel_HasNoDegreeOrBoundaryText()
        {
            _window.OpenNewDefinition();
            var root = _window.rootVisualElement;
            Q<Toggle>(root, "active-0").value = true;
            Q<FloatField>(root, "target-0").value = 10f;
            Q<FloatField>(root, "minus-0").value  = 2f;
            Q<FloatField>(root, "plus-0").value   = 3f;

            var rangeLabel = Q<Label>(root, "range-0");
            Assert.That(rangeLabel, Is.Not.Null, "range-0 must exist");
            Assert.That(rangeLabel.text, Does.Not.Contain("°"),
                "range label must not contain degree symbol");
            Assert.That(rangeLabel.text, Does.Not.Contain("Alt sınır"),
                "range label must not contain 'Alt sınır'");
            Assert.That(rangeLabel.text, Does.Not.Contain("Üst sınır"),
                "range label must not contain 'Üst sınır'");
            Assert.That(rangeLabel.text, Does.Contain("8.0"),
                "range label must show lower = 10 - 2 = 8.0");
            Assert.That(rangeLabel.text, Does.Contain("13.0"),
                "range label must show upper = 10 + 3 = 13.0");
            Assert.That(rangeLabel.text, Does.Contain("–"),
                "range label must use – separator");
        }

        // ── D5.5 — ValidateByRules JointAngleId kimliğiyle ───────────────────

        [Test]
        public void Preview_ValidateByRules_LastAngleOnly_PassesRoundTrip()
        {
            var preview = new MovementPreview();
            var rules = new[]
            {
                new MovementDefinition.JointAngleRule
                {
                    jointId        = JointAngleId.PinkyDIP, // index 9 — last slot
                    targetAngle    = 30f,
                    minusTolerance = 10f,
                    plusTolerance  = 10f,
                }
            };
            bool valid = preview.ValidateByRules(rules, HandSide.Right, out float maxErr);
            Assert.That(valid, Is.True,
                $"PinkyDIP=30° must pass ValidateByRules (maxErr={maxErr:F2}). " +
                "Compact-array validation would mis-map this to ThumbMCP.");
        }

        [Test]
        public void Preview_ValidateByRules_MiddleAngleOnly_PassesRoundTrip()
        {
            var preview = new MovementPreview();
            var rules = new[]
            {
                new MovementDefinition.JointAngleRule
                {
                    jointId        = JointAngleId.MiddlePIP, // index 4 — mid slot
                    targetAngle    = 45f,
                    minusTolerance = 10f,
                    plusTolerance  = 10f,
                }
            };
            bool valid = preview.ValidateByRules(rules, HandSide.Right, out float maxErr);
            Assert.That(valid, Is.True,
                $"MiddlePIP=45° must pass ValidateByRules (maxErr={maxErr:F2}).");
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private string WriteTempCsv(string captureId, int frameCount, HandSide side,
                                    long startTs = 0L, long step = 100L)
        {
            var neutralLm     = new MovementPreview().ApplyAngles(new float[10], HandSide.Right);
            var neutralAngles = JointAngleCalculator.Compute(neutralLm);
            var header        = BuildHeader();

            var sb = new StringBuilder();
            sb.AppendLine(header);
            for (int i = 0; i < frameCount; i++)
                sb.AppendLine(MakeRow(startTs + i * step, side, neutralLm, neutralAngles));

            var path = Path.Combine(
                Path.GetTempPath(), $"inosense_edtest_{Guid.NewGuid():N}.csv");
            File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
            _tempPaths.Add(path);
            return path;
        }

        private static string BuildHeader()
        {
            var sb = new StringBuilder("timestampMs,handSide");
            for (int i = 0; i < 21; i++) sb.Append($",worldLm{i}X,worldLm{i}Y,worldLm{i}Z");
            for (int i = 0; i < 21; i++) sb.Append($",normalizedLm{i}X,normalizedLm{i}Y,normalizedLm{i}Z");
            for (int i = 0; i < 10; i++) sb.Append($",jointAngle{i}");
            sb.Append(",distanceRatio_ThumbTip_IndexTip,distanceRatio_ThumbTip_MiddleTip");
            sb.Append(",distanceRatio_ThumbTip_RingTip,distanceRatio_ThumbTip_PinkyTip");
            sb.Append(",distanceRatio_IndexTip_MiddleTip,distanceRatio_IndexTip_RingTip");
            sb.Append(",distanceRatio_IndexTip_PinkyTip,distanceRatio_MiddleTip_RingTip");
            sb.Append(",distanceRatio_MiddleTip_PinkyTip,distanceRatio_RingTip_PinkyTip");
            sb.Append(",rootCurl_Index,rootCurl_Middle,rootCurl_Ring,rootCurl_Pinky");
            return sb.ToString();
        }

        private static string MakeRow(long ts, HandSide side, Vector3[] lm, float?[] angles)
        {
            var c  = CultureInfo.InvariantCulture;
            var sb = new StringBuilder();
            sb.Append(ts.ToString(c));
            sb.Append(',');
            sb.Append(side == HandSide.Right ? "Right" : "Left");
            for (int i = 0; i < 21; i++)
            {
                sb.Append(','); sb.Append(lm[i].x.ToString("F4", c));
                sb.Append(','); sb.Append(lm[i].y.ToString("F4", c));
                sb.Append(','); sb.Append(lm[i].z.ToString("F4", c));
            }
            for (int i = 0; i < 21; i++)
            {
                sb.Append(','); sb.Append(lm[i].x.ToString("F4", c));
                sb.Append(','); sb.Append(lm[i].y.ToString("F4", c));
                sb.Append(','); sb.Append(lm[i].z.ToString("F4", c));
            }
            for (int i = 0; i < 10; i++)
            {
                sb.Append(',');
                float val = (angles != null && i < angles.Length && angles[i].HasValue)
                    ? angles[i].Value : 0f;
                sb.Append(val.ToString("F4", c));
            }
            for (int i = 0; i < 14; i++) sb.Append(',');
            return sb.ToString();
        }

        private static T Q<T>(VisualElement root, string name) where T : VisualElement
            => root.Q<T>(name);

        // UIElements Button has no Click() method; invoke the clicked delegate via Clickable.
        private static void SimulateClick(Button btn)
        {
            // Button.clickable is a public property in Unity 6+
            var clickable = btn.clickable;
            Assert.That(clickable, Is.Not.Null, $"Button '{btn.name}' has no Clickable manipulator");

            // Clickable.clicked is 'public event Action clicked;' — backing field is private
            var clickedField = typeof(Clickable)
                .GetField("clicked", BindingFlags.NonPublic | BindingFlags.Instance);
            (clickedField?.GetValue(clickable) as Action)?.Invoke();
        }
    }
}
