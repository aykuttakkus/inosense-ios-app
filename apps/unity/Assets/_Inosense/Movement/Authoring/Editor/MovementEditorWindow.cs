using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Inosense.Movement.Editor
{
    public class MovementEditorWindow : EditorWindow
    {
        [MenuItem("Tools/Movement Editor")]
        public static void Open() => GetWindow<MovementEditorWindow>("Movement Editor");

        // ── Working state ─────────────────────────────────────────────────────

        private struct WorkingDefinition
        {
            public string Name;
            public HandSide Side;
            public bool[] AngleRuleActive;    // length 10; true = rule is selected
            public float[] TargetAngles;
            public float[] MinusTolerance;
            public float[] PlusTolerance;
            public List<MovementDefinition.DistanceRule> DistanceRules;
            public List<FingerFlexionLimitRule> FingerFlexionLimitRules;
            public MovementDefinition OpenAsset;
        }

        [NonSerialized] private bool              _hasWorking;
        [NonSerialized] private WorkingDefinition _working;

        // ── Preview ───────────────────────────────────────────────────────────

        private MovementPreview _preview;

        // ── CSV state ─────────────────────────────────────────────────────────

        private RecordingReadResult _loadedCsv;
        private int            _selectedFrameIndex = -1;
        private readonly List<float?> _distancePreviewRatios = new List<float?>();
        private bool _distancePreviewApplied;
        private bool _distancePreviewMissingNormalized;

        // ── UI field references ───────────────────────────────────────────────

        private TextField    _nameField;
        private EnumField    _sideField;
        private ObjectField  _assetField;
        private Button       _importCsvBtn;
        private Label        _importedFileName;
        private Label        _csvSideLabel;
        private Label        _csvDurationLabel;
        private ListView     _csvListView;
        private Button       _applyPoseBtn;
        private Button       _saveBtn;
        private Button       _createBtn;
        private Button       _deleteBtn;

        // Per-angle row controls
        private readonly Toggle[]     _activeToggles = new Toggle[10];
        private readonly VisualElement[] _angleDetailRows = new VisualElement[10];
        private readonly FloatField[] _targetFields  = new FloatField[10];
        private readonly FloatField[] _minusFields   = new FloatField[10];
        private readonly FloatField[] _plusFields    = new FloatField[10];
        private readonly Label[]      _rangeLabels   = new Label[10];

        private VisualElement _distanceRulesContainer;
        private Button _addDistanceRuleBtn;
        private VisualElement _fingerRulesContainer;
        private Button _addFingerRuleBtn;

        // ── Constant data ─────────────────────────────────────────────────────

        private static readonly string[] JointNames = {
            "ThumbMCP",  "ThumbIP",
            "IndexPIP",  "IndexDIP",
            "MiddlePIP", "MiddleDIP",
            "RingPIP",   "RingDIP",
            "PinkyPIP",  "PinkyDIP",
        };

        private static readonly List<string> LandmarkNames = new List<string> {
            "Bilek", "Başparmak CMC", "Başparmak MCP", "Başparmak IP", "Başparmak Ucu",
            "İşaret MCP", "İşaret PIP", "İşaret DIP", "İşaret Parmağı Ucu",
            "Orta MCP", "Orta PIP", "Orta DIP", "Orta Parmak Ucu",
            "Yüzük MCP", "Yüzük PIP", "Yüzük DIP", "Yüzük Parmak Ucu",
            "Serçe MCP", "Serçe PIP", "Serçe DIP", "Serçe Parmak Ucu",
        };

        internal static readonly float[] DefaultMinusTolerances =
            { 30f, 25f, 30f, 20f, 30f, 20f, 45f, 25f, 30f, 25f };
        internal static readonly float[] DefaultPlusTolerances =
            { 30f, 25f, 30f, 20f, 30f, 20f, 45f, 25f, 30f, 25f };

        private static readonly string[] FingerNames = { "İşaret", "Orta", "Yüzük", "Serçe" };

        // ── Lifecycle ─────────────────────────────────────────────────────────

        private void OnEnable() => InitPreview();
        private void OnDisable() => DisposePreview();

        private void InitPreview()
        {
            _preview = new MovementPreview();
            _preview.Init();
        }

        private void DisposePreview()
        {
            _preview?.Dispose();
            _preview = null;
        }

        // ── CreateGUI ─────────────────────────────────────────────────────────

        public void CreateGUI()
        {
            rootVisualElement.style.flexDirection = FlexDirection.Row;
            rootVisualElement.style.height = new StyleLength(new Length(100, LengthUnit.Percent));

            rootVisualElement.Add(BuildLeftPanel());
            rootVisualElement.Add(BuildCenterPanel());
            rootVisualElement.Add(BuildRightPanel());

            RefreshAllEnabled();
        }

        // ── Left panel ────────────────────────────────────────────────────────

        private VisualElement BuildLeftPanel()
        {
            var panel = new VisualElement();
            panel.style.width = 260;
            panel.style.minWidth = 200;
            panel.style.borderRightWidth = 1;
            panel.style.borderRightColor = new StyleColor(new Color(0.3f, 0.3f, 0.3f));
            panel.style.overflow = Overflow.Hidden;

            var scroll = new ScrollView();
            scroll.style.flexGrow = 1;
            scroll.style.paddingLeft  = 4;
            scroll.style.paddingRight = 4;

            scroll.Add(SectionLabel("Hareket Tanımı"));

            var newBtn = new Button(OpenNewDefinition) { text = "Yeni Hareket Tanımı" };
            scroll.Add(newBtn);

            _nameField = new TextField("İsim");
            _nameField.RegisterValueChangedCallback(evt => {
                if (!_hasWorking) return;
                _working.Name = evt.newValue;
                RefreshPrimaryActionEnabled();
            });
            scroll.Add(_nameField);

            _sideField = new EnumField("El", HandSide.Right);
            _sideField.RegisterValueChangedCallback(evt => {
                if (!_hasWorking) return;
                _working.Side = (HandSide)evt.newValue;
                RefreshPreview();
                RefreshApplyPoseEnabled();
            });
            scroll.Add(_sideField);

            _assetField = new ObjectField("Tanım Asset");
            _assetField.objectType = typeof(MovementDefinition);
            scroll.Add(_assetField);

            var openAssetBtn = new Button(() => OpenExistingDefinition(_assetField?.value as MovementDefinition))
                { text = "Tanımı Aç" };
            scroll.Add(openAssetBtn);

            var copyBtn = new Button(CopyOppositeHand) { text = "Karşı Eli Kopyala" };
            scroll.Add(copyBtn);

            // ── CSV ────────────────────────────────────────────────────────
            scroll.Add(SectionLabel("KAYIT CSV"));

            _importCsvBtn = new Button(OnImportCsvClicked) { text = "CSV İçe Aktar" };
            _importCsvBtn.name = "csv-import";
            scroll.Add(_importCsvBtn);

            _importedFileName = new Label("—");
            _importedFileName.name = "csv-filename";
            scroll.Add(_importedFileName);

            _csvSideLabel     = new Label("El: —");
            _csvDurationLabel = new Label("Süre: —");
            scroll.Add(_csvSideLabel);
            scroll.Add(_csvDurationLabel);

            _csvListView = new ListView
            {
                style           = { height = 160, flexGrow = 0 },
                selectionType   = SelectionType.Single,
                fixedItemHeight = 52,
            };
            _csvListView.name = "csv-list";
            _csvListView.makeItem = () => {
                var lbl = new Label();
                lbl.style.whiteSpace = WhiteSpace.Normal;
                return lbl;
            };
            _csvListView.bindItem = (el, i) => {
                var lbl = (Label)el;
                if (!_loadedCsv.Success || _loadedCsv.Frames == null || i >= _loadedCsv.Frames.Length)
                { lbl.text = ""; return; }
                var f   = _loadedCsv.Frames[i];
                long ms = f.TimestampMs;
                int  mm = (int)(ms / 60000);
                int  ss = (int)(ms / 1000 % 60);
                int  ff = (int)(ms % 1000 / 10);
                var sb  = new System.Text.StringBuilder();
                sb.AppendFormat("{0:D2}:{1:D2}.{2:D2}\n", mm, ss, ff);
                for (int j = 0; j < 5;  j++) { if (j > 0) sb.Append(' '); sb.AppendFormat("{0:F1}", f.Angles[j]); }
                sb.Append('\n');
                for (int j = 5; j < 10; j++) { if (j > 5) sb.Append(' '); sb.AppendFormat("{0:F1}", f.Angles[j]); }
                lbl.text = sb.ToString();
            };
            _csvListView.selectionChanged += _ => {
                _selectedFrameIndex = _csvListView.selectedIndex;
                RefreshApplyPoseEnabled();
            };
            scroll.Add(_csvListView);

            _applyPoseBtn = new Button(ApplySelectedPose) { text = "Seçili Pozu Tanıma Uygula" };
            _applyPoseBtn.name = "apply-pose";
            scroll.Add(_applyPoseBtn);

            panel.Add(scroll);

            // ── Fixed bottom: HAREKET KÜTÜPHANESİ ────────────────────────────
            var libFooter = new VisualElement { name = "movement-library-footer" };
            libFooter.style.flexShrink    = 0;
            libFooter.style.borderTopWidth = 1;
            libFooter.style.borderTopColor = new StyleColor(new Color(0.4f, 0.4f, 0.4f));
            libFooter.style.paddingLeft   = 4;
            libFooter.style.paddingRight  = 4;
            libFooter.style.paddingTop    = 4;
            libFooter.style.paddingBottom = 4;

            libFooter.Add(SectionLabel("HAREKET KÜTÜPHANESİ"));

            _saveBtn = new Button(SaveDefinition)
                { text = "Değişiklikleri Kaydet", name = "save-btn" };
            libFooter.Add(_saveBtn);

            _createBtn = new Button(CreateDefinitionLibraryOnly)
                { text = "Hareketi Oluştur", name = "create-btn" };
            libFooter.Add(_createBtn);

            _deleteBtn = new Button(DeleteDefinition)
                { text = "Hareketi Sil", name = "delete-btn" };
            _deleteBtn.style.color = new StyleColor(new Color(1f, 0.4f, 0.4f));
            libFooter.Add(_deleteBtn);

            panel.Add(libFooter);
            return panel;
        }

        // ── Center panel (preview) ────────────────────────────────────────────

        private VisualElement BuildCenterPanel()
        {
            var panel = new VisualElement();
            panel.style.flexGrow = 1;
            panel.style.minWidth = 100;

            var container = new IMGUIContainer(DrawPreview);
            container.style.flexGrow = 1;
            panel.Add(container);
            return panel;
        }

        // ── Right panel ───────────────────────────────────────────────────────

        private VisualElement BuildRightPanel()
        {
            var panel = new VisualElement();
            panel.style.width = 580;
            panel.style.minWidth = 570;
            panel.style.flexDirection = FlexDirection.Column;
            panel.style.borderLeftWidth = 1;
            panel.style.borderLeftColor = new StyleColor(new Color(0.3f, 0.3f, 0.3f));
            panel.style.overflow = Overflow.Hidden;

            // ── Top rule area: two independent scroll columns ──────────────
            var rulesArea = new VisualElement();
            rulesArea.style.flexDirection = FlexDirection.Row;
            rulesArea.style.flexGrow = 1;
            rulesArea.style.minHeight = 100;
            rulesArea.style.overflow = Overflow.Hidden;

            // Left column: joint angle rules (narrower, no degree symbols)
            var angleScroll = new ScrollView();
            angleScroll.name = "angle-rules-scroll";
            angleScroll.style.minWidth = 240;
            angleScroll.style.maxWidth = 260;
            angleScroll.style.flexShrink = 0;
            angleScroll.style.borderRightWidth = 1;
            angleScroll.style.borderRightColor = new StyleColor(new Color(0.3f, 0.3f, 0.3f));
            angleScroll.style.paddingLeft  = 4;
            angleScroll.style.paddingRight = 4;
            angleScroll.Add(SectionLabel("EKLEM AÇISI KURALLARI"));

            for (int j = 0; j < 10; j++)
            {
                var idx = j;
                var block = new VisualElement();
                block.style.marginBottom = 2;

                var headerRow = new VisualElement();
                headerRow.style.flexDirection = FlexDirection.Row;
                headerRow.style.alignItems = Align.Center;

                _activeToggles[idx] = new Toggle();
                _activeToggles[idx].name = $"active-{idx}";
                _activeToggles[idx].value = false;
                _activeToggles[idx].RegisterValueChangedCallback(evt => {
                    if (!_hasWorking) return;
                    _working.AngleRuleActive[idx] = evt.newValue;
                    _angleDetailRows[idx].style.display =
                        evt.newValue ? DisplayStyle.Flex : DisplayStyle.None;
                    RefreshPreview();
                });
                headerRow.Add(_activeToggles[idx]);

                var nameLabel = new Label(JointNames[idx]);
                nameLabel.style.unityFontStyleAndWeight = FontStyle.Bold;
                nameLabel.style.marginLeft = 2;
                nameLabel.style.overflow = Overflow.Hidden;
                headerRow.Add(nameLabel);
                block.Add(headerRow);

                // Detail rows — no degree symbols (D5.3)
                var detail = new VisualElement();
                detail.name = $"angle-detail-{idx}";
                detail.style.display = DisplayStyle.None;
                detail.style.paddingLeft = 18;

                var targetRow = new VisualElement();
                targetRow.style.flexDirection = FlexDirection.Row;
                targetRow.style.alignItems = Align.Center;
                targetRow.style.marginBottom = 1;
                targetRow.Add(new Label("Hedef") { style = { minWidth = 36 } });

                _targetFields[idx] = new FloatField { value = 0f };
                _targetFields[idx].name = $"target-{idx}";
                _targetFields[idx].style.width = 52;
                _targetFields[idx].labelElement.style.display = DisplayStyle.None;
                _targetFields[idx].RegisterValueChangedCallback(evt => {
                    if (!_hasWorking || _working.TargetAngles == null) return;
                    _working.TargetAngles[idx] = evt.newValue;
                    RefreshRangeLabel(idx);
                    RefreshPreview();
                });
                targetRow.Add(_targetFields[idx]);
                detail.Add(targetRow);

                var tolRow = new VisualElement();
                tolRow.style.flexDirection = FlexDirection.Row;
                tolRow.style.alignItems = Align.Center;
                tolRow.style.marginBottom = 1;

                tolRow.Add(new Label("−") { style = { marginRight = 1 } });

                _minusFields[idx] = new FloatField { value = 0.5f };
                _minusFields[idx].name = $"minus-{idx}";
                _minusFields[idx].style.width = 52;
                _minusFields[idx].labelElement.style.display = DisplayStyle.None;
                _minusFields[idx].RegisterValueChangedCallback(evt => {
                    if (!_hasWorking || _working.MinusTolerance == null) return;
                    _working.MinusTolerance[idx] = Mathf.Max(evt.newValue, 0.01f);
                    RefreshRangeLabel(idx);
                });
                tolRow.Add(_minusFields[idx]);

                tolRow.Add(new Label("+") { style = { marginLeft = 2, marginRight = 1 } });

                _plusFields[idx] = new FloatField { value = 0.5f };
                _plusFields[idx].name = $"plus-{idx}";
                _plusFields[idx].style.width = 52;
                _plusFields[idx].labelElement.style.display = DisplayStyle.None;
                _plusFields[idx].RegisterValueChangedCallback(evt => {
                    if (!_hasWorking || _working.PlusTolerance == null) return;
                    _working.PlusTolerance[idx] = Mathf.Max(evt.newValue, 0.01f);
                    RefreshRangeLabel(idx);
                });
                tolRow.Add(_plusFields[idx]);
                detail.Add(tolRow);

                // Range label: "16.8 – 52.8" format, no degree or Alt/Üst sınır
                _rangeLabels[idx] = new Label("—");
                _rangeLabels[idx].name = $"range-{idx}";
                _rangeLabels[idx].style.color = new StyleColor(new Color(0.6f, 0.6f, 0.9f));
                _rangeLabels[idx].style.fontSize = 10;
                detail.Add(_rangeLabels[idx]);

                _angleDetailRows[idx] = detail;
                block.Add(detail);
                angleScroll.Add(block);
            }

            rulesArea.Add(angleScroll);

            // Right column: distance + finger state rules
            var otherScroll = new ScrollView();
            otherScroll.name = "other-rules-scroll";
            otherScroll.style.flexGrow = 1;
            otherScroll.style.minWidth = 320;
            otherScroll.style.paddingLeft  = 4;
            otherScroll.style.paddingRight = 4;

            otherScroll.Add(SectionLabel("DİĞER KURALLAR"));

            otherScroll.Add(SectionLabel("YAKINLIK KURALLARI"));
            _distanceRulesContainer = new VisualElement { name = "distance-rules" };
            otherScroll.Add(_distanceRulesContainer);
            _addDistanceRuleBtn = new Button(AddDistanceRule) {
                text = "Yakınlık Kuralı Ekle", name = "add-distance-rule"
            };
            otherScroll.Add(_addDistanceRuleBtn);
            RefreshDistanceRuleUi();

            otherScroll.Add(SectionLabel("PARMAK BÜKÜLME SINIRLARI"));
            _fingerRulesContainer = new VisualElement { name = "finger-rules" };
            otherScroll.Add(_fingerRulesContainer);
            _addFingerRuleBtn = new Button(AddFingerRule) {
                text = "Parmak Bükülme Sınırı Ekle", name = "add-finger-rule"
            };
            otherScroll.Add(_addFingerRuleBtn);
            RefreshFlexionLimitRuleUi();

            rulesArea.Add(otherScroll);
            panel.Add(rulesArea);
            return panel;
        }

        // ── Preview (IMGUI) ───────────────────────────────────────────────────

        private void DrawPreview()
        {
            if (_preview == null || !_preview.IsReady) return;

            var rect = GUILayoutUtility.GetRect(0f, 0f,
                GUILayout.ExpandWidth(true),
                GUILayout.ExpandHeight(true));

            var e = Event.current;
            if (e.type == EventType.MouseDrag && e.button == 0)
            {
                _preview.Orbit(e.delta.x, e.delta.y);
                Repaint();
                e.Use();
                return;
            }
            if (e.type == EventType.MouseDrag && (e.button == 1 || e.button == 2))
            {
                _preview.Pan(e.delta.x, e.delta.y);
                Repaint();
                e.Use();
                return;
            }
            if (e.type == EventType.ScrollWheel)
            {
                _preview.Zoom(e.delta.y);
                Repaint();
                e.Use();
                return;
            }
            if (e.type != EventType.Repaint) return;
            if (rect.width < 2 || rect.height < 2) return;

            if (_hasWorking)
                _preview.SetPose(_working.TargetAngles, _working.Side);

            GUI.DrawTexture(rect, _preview.Render(rect));
        }

        // ── Actions ───────────────────────────────────────────────────────────

        internal void OpenNewDefinition()
        {
            _hasWorking = true;
            _working = new WorkingDefinition
            {
                Name                   = "",
                Side                   = HandSide.Right,
                AngleRuleActive        = new bool[10],       // all inactive for new definition
                TargetAngles           = new float[10],
                MinusTolerance         = (float[])DefaultMinusTolerances.Clone(),
                PlusTolerance          = (float[])DefaultPlusTolerances.Clone(),
                DistanceRules          = new List<MovementDefinition.DistanceRule>(),
                FingerFlexionLimitRules = new List<FingerFlexionLimitRule>(),
                OpenAsset              = null,
            };
            SyncAllFields();
            _sideField?.SetEnabled(true);
            _nameField?.SetEnabled(true);
            RefreshAllEnabled();
            RefreshPreview();
        }

        private void OpenExistingDefinition(MovementDefinition def)
        {
            if (def == null) return;
            _hasWorking = true;

            var angleActive    = new bool[10];
            var targetAngles   = new float[10];
            var minusTolerance = FloatArray(10, 0.5f);
            var plusTolerance  = FloatArray(10, 0.5f);

            if (def.jointAngleRules != null)
            {
                foreach (var r in def.jointAngleRules)
                {
                    int i = (int)r.jointId;
                    if (i >= 0 && i < 10)
                    {
                        angleActive[i]    = true;
                        targetAngles[i]   = r.targetAngle;
                        minusTolerance[i] = r.minusTolerance;
                        plusTolerance[i]  = r.plusTolerance;
                    }
                }
            }

            _working = new WorkingDefinition
            {
                Name                    = def.name,
                Side                    = def.handSide,
                AngleRuleActive         = angleActive,
                TargetAngles            = targetAngles,
                MinusTolerance          = minusTolerance,
                PlusTolerance           = plusTolerance,
                DistanceRules           = def.distanceRules == null
                    ? new List<MovementDefinition.DistanceRule>()
                    : new List<MovementDefinition.DistanceRule>(def.distanceRules),
                FingerFlexionLimitRules = def.fingerFlexionLimitRules == null
                    ? new List<FingerFlexionLimitRule>()
                    : new List<FingerFlexionLimitRule>(def.fingerFlexionLimitRules),
                OpenAsset               = def,
            };
            SyncAllFields();
            _sideField?.SetEnabled(false);
            RefreshAllEnabled();
            RefreshPreview();
        }

        private void CopyOppositeHand()
        {
            if (!_hasWorking) return;

            var newSide = _working.Side == HandSide.Right ? HandSide.Left : HandSide.Right;
            _working = new WorkingDefinition
            {
                Name                    = _working.Name,
                Side                    = newSide,
                AngleRuleActive         = (bool[])_working.AngleRuleActive.Clone(),
                TargetAngles            = (float[])_working.TargetAngles.Clone(),
                MinusTolerance          = (float[])_working.MinusTolerance.Clone(),
                PlusTolerance           = (float[])_working.PlusTolerance.Clone(),
                DistanceRules           = new List<MovementDefinition.DistanceRule>(_working.DistanceRules),
                FingerFlexionLimitRules = new List<FingerFlexionLimitRule>(_working.FingerFlexionLimitRules),
                OpenAsset               = null,
            };
            SyncAllFields();
            _sideField?.SetEnabled(false);
            RefreshAllEnabled();
            RefreshPreview();
        }

        private void ApplySelectedPose()
        {
            if (!_loadedCsv.Success) return;
            if (_selectedFrameIndex < 0 || _loadedCsv.Frames == null ||
                _selectedFrameIndex >= _loadedCsv.Frames.Length) return;
            if (!_hasWorking) return;

            var frame = _loadedCsv.Frames[_selectedFrameIndex];
            Array.Copy(frame.Angles, _working.TargetAngles, 10);
            UpdateDistancePreviews(frame.NormalizedLandmarks);

            SyncAngleFields();
            RefreshDistanceRuleUi();
            RefreshFlexionLimitRuleUi();
            RefreshPreview();
            Repaint();
        }

        // Shared validation + preview check for all create/save paths (D5.4 + D5.5).
        private bool PassesSaveGate()
        {
            if (!ValidateDefinitionRules(out string ruleError))
            {
                EditorUtility.DisplayDialog("Kayıt Engellendi", ruleError, "Tamam");
                return false;
            }
            var activeRules = BuildActiveAngleRules();
            if (_preview != null && activeRules.Length > 0 &&
                !_preview.ValidateByRules(activeRules, _working.Side, out float maxErr))
            {
                EditorUtility.DisplayDialog("Kayıt Engellendi",
                    $"Canonical round-trip hatası: {maxErr:F2}° > 0.5°.\nHedef açıları gözden geçiriniz.",
                    "Tamam");
                return false;
            }
            return true;
        }

        // Saves an already-open asset. Does not change set membership.
        private void SaveDefinition()
        {
            if (!_hasWorking || string.IsNullOrEmpty(_working.Name)) return;
            if (!PassesSaveGate()) return;

            EnsureFolder("Assets/_Inosense/Movement/Data");
            EnsureFolder("Assets/_Inosense/Movement/Data/Definitions");

            if (_working.OpenAsset == null)
            {
                // Called directly (e.g. from tests) with no open asset — create.
                var path = AssetDatabase.GenerateUniqueAssetPath(
                    $"Assets/_Inosense/Movement/Data/Definitions/{_working.Name}.asset");
                var def = CreateInstance<MovementDefinition>();
                PopulateDefinition(def);
                AssetDatabase.CreateAsset(def, path);
                AssetDatabase.SaveAssets();
                _working.OpenAsset = def;
                _assetField?.SetValueWithoutNotify(def);
            }
            else
            {
                PopulateDefinition(_working.OpenAsset);
                EditorUtility.SetDirty(_working.OpenAsset);
                AssetDatabase.SaveAssets();
            }

            RefreshAllEnabled();
        }

        // Creates a new definition asset without adding to any set.
        internal void CreateDefinitionLibraryOnly()
        {
            if (!_hasWorking || string.IsNullOrEmpty(_working.Name)) return;
            if (!PassesSaveGate()) return;

            EnsureFolder("Assets/_Inosense/Movement/Data");
            EnsureFolder("Assets/_Inosense/Movement/Data/Definitions");

            var path = AssetDatabase.GenerateUniqueAssetPath(
                $"Assets/_Inosense/Movement/Data/Definitions/{_working.Name}.asset");
            var def = CreateInstance<MovementDefinition>();
            PopulateDefinition(def);
            AssetDatabase.CreateAsset(def, path);
            AssetDatabase.SaveAssets();
            _working.OpenAsset = def;
            _assetField?.SetValueWithoutNotify(def);
            RefreshAllEnabled();
        }


        private void DeleteDefinition()
        {
            if (!_hasWorking || _working.OpenAsset == null) return;

            if (!EditorUtility.DisplayDialog("Hareketi Sil",
                    $"'{_working.OpenAsset.name}' Çöp Kutusuna taşınacak. Devam?", "Sil", "İptal")) return;

            var assetPath = AssetDatabase.GetAssetPath(_working.OpenAsset);
            AssetDatabase.MoveAssetToTrash(assetPath);
            _working.OpenAsset = null;
            _hasWorking = false;
            RefreshAllEnabled();
        }

        // ── CSV handlers ──────────────────────────────────────────────────────

        internal void RefreshCsvList()
        {
            if (_importedFileName != null) _importedFileName.text = "—";
            ClearCsvSelectionUi();
        }

        private void OnImportCsvClicked()
        {
            string path = EditorUtility.OpenFilePanel("CSV İçe Aktar", "", "csv");
            if (string.IsNullOrEmpty(path)) return;
            LoadCsvDirect(path);
        }

        private void ClearCsvSelectionUi()
        {
            _loadedCsv          = default;
            _selectedFrameIndex = -1;
            ResetDistancePreview();
            RefreshCsvFrameList();
            UpdateCsvLabels();
            RefreshAllEnabled();
        }

        internal void LoadCsvDirect(string path)
        {
            _loadedCsv = TrackingRecordingReader.Read(path);
            if (!_loadedCsv.Success) { ClearCsvSelectionUi(); ShowCsvError(); return; }
            if (_importedFileName != null) _importedFileName.text = Path.GetFileName(path);
            _selectedFrameIndex = -1;
            ResetDistancePreview();
            UpdateCsvLabels();
            RefreshCsvFrameList();
            RefreshAllEnabled();
        }

        private void ShowCsvError()
        {
            if (_csvSideLabel != null) _csvSideLabel.text = "Geçersiz CSV — okunamadı";
        }

        private void UpdateCsvLabels()
        {
            if (_csvSideLabel != null)
                _csvSideLabel.text = _loadedCsv.Success
                    ? (_loadedCsv.LockedHandSide == HandSide.Right ? "El: Sağ" : "El: Sol")
                    : "El: —";
            if (_csvDurationLabel != null)
                _csvDurationLabel.text = _loadedCsv.Success
                    ? $"Süre: {_loadedCsv.TotalDurationMs / 1000f:F1}s"
                    : "Süre: —";
        }

        private void RefreshCsvFrameList()
        {
            if (_csvListView == null) return;
            _csvListView.itemsSource = (_loadedCsv.Success && _loadedCsv.Frames != null)
                ? (System.Collections.IList)_loadedCsv.Frames
                : new CsvFrame[0];
            _csvListView.Rebuild();
            _selectedFrameIndex = -1;
        }

        // ── Refresh helpers ───────────────────────────────────────────────────

        private void RefreshAllEnabled()
        {
            bool hw = _hasWorking;
            bool hasAsset = hw && _working.OpenAsset != null;

            _nameField?.SetEnabled(hw);
            _sideField?.SetEnabled(hw && !hasAsset);

            if (_saveBtn   != null) _saveBtn.style.display   = hasAsset        ? DisplayStyle.Flex : DisplayStyle.None;
            if (_createBtn != null) _createBtn.style.display = (hw && !hasAsset) ? DisplayStyle.Flex : DisplayStyle.None;

            _saveBtn?.SetEnabled(hasAsset && !string.IsNullOrEmpty(_working.Name));
            _deleteBtn?.SetEnabled(hasAsset);

            _importCsvBtn?.SetEnabled(hw);
            _csvListView?.SetEnabled(hw && _loadedCsv.Success);

            for (int i = 0; i < 10; i++)
            {
                _activeToggles[i]?.SetEnabled(hw);
                bool active = hw && _working.AngleRuleActive != null && _working.AngleRuleActive[i];
                _targetFields[i]?.SetEnabled(hw && active);
                _minusFields[i]?.SetEnabled(hw && active);
                _plusFields[i]?.SetEnabled(hw && active);
            }

            _addDistanceRuleBtn?.SetEnabled(hw);
            _addFingerRuleBtn?.SetEnabled(hw);
            RefreshDistanceRuleUi();
            RefreshFlexionLimitRuleUi();
            RefreshApplyPoseEnabled();
            RefreshPrimaryActionEnabled();
        }

        private void RefreshPrimaryActionEnabled()
        {
            bool hw = _hasWorking;
            bool hasAsset = hw && _working.OpenAsset != null;
            _saveBtn?.SetEnabled(hasAsset && !string.IsNullOrEmpty(_working.Name));
            _createBtn?.SetEnabled(hw && !hasAsset && !string.IsNullOrEmpty(_working.Name));
        }

        private void RefreshApplyPoseEnabled()
        {
            bool frameOk = _hasWorking &&
                           _loadedCsv.Success &&
                           _selectedFrameIndex >= 0 &&
                           _loadedCsv.Frames != null &&
                           _selectedFrameIndex < _loadedCsv.Frames.Length &&
                           _loadedCsv.LockedHandSide == _working.Side;
            _applyPoseBtn?.SetEnabled(frameOk);
        }

        private void RefreshPreview()
        {
            if (_hasWorking) _preview?.SetPose(_working.TargetAngles, _working.Side);
            Repaint();
        }

        // ── Field sync ────────────────────────────────────────────────────────

        private void SyncAllFields()
        {
            _nameField?.SetValueWithoutNotify(_working.Name ?? "");
            _sideField?.SetValueWithoutNotify(_working.Side);
            SyncAngleFields();
            ResetDistancePreview();
            RefreshDistanceRuleUi();
            RefreshFlexionLimitRuleUi();
        }

        private void SyncAngleFields()
        {
            for (int i = 0; i < 10; i++)
            {
                bool active = _hasWorking && _working.AngleRuleActive != null && _working.AngleRuleActive[i];
                _activeToggles[i]?.SetValueWithoutNotify(active);
                if (_angleDetailRows[i] != null)
                    _angleDetailRows[i].style.display = active ? DisplayStyle.Flex : DisplayStyle.None;

                _targetFields[i]?.SetValueWithoutNotify(_hasWorking ? _working.TargetAngles[i]   : 0f);
                _minusFields[i]?.SetValueWithoutNotify(_hasWorking  ? _working.MinusTolerance[i] : 0.5f);
                _plusFields[i]?.SetValueWithoutNotify(_hasWorking   ? _working.PlusTolerance[i]  : 0.5f);
                RefreshRangeLabel(i);
            }
        }

        private void RefreshRangeLabel(int idx)
        {
            if (_rangeLabels[idx] == null) return;
            if (!_hasWorking || _working.TargetAngles == null ||
                _working.AngleRuleActive == null || !_working.AngleRuleActive[idx])
            { _rangeLabels[idx].text = "—"; return; }
            float target = _working.TargetAngles[idx];
            float minus  = _working.MinusTolerance[idx];
            float plus   = _working.PlusTolerance[idx];
            _rangeLabels[idx].text = $"{target - minus:F1} – {target + plus:F1}";
        }

        // ── Utilities ─────────────────────────────────────────────────────────

        // Single validation gate for all create/save paths (D5.4).
        private bool ValidateDefinitionRules(out string error)
        {
            error = null;

            int angleCount = 0;
            if (_working.AngleRuleActive != null)
                for (int i = 0; i < 10; i++)
                    if (_working.AngleRuleActive[i]) angleCount++;

            int distanceCount = _working.DistanceRules?.Count ?? 0;
            int fingerCount   = _working.FingerFlexionLimitRules?.Count ?? 0;

            if (angleCount + distanceCount + fingerCount == 0)
            {
                error = "En az bir geçerli kural bulunmalıdır.";
                return false;
            }

            // Validate active angle rule numbers
            if (_working.AngleRuleActive != null)
            {
                for (int i = 0; i < 10; i++)
                {
                    if (!_working.AngleRuleActive[i]) continue;
                    float target = _working.TargetAngles  != null ? _working.TargetAngles[i]   : 0f;
                    float minus  = _working.MinusTolerance != null ? _working.MinusTolerance[i] : 0f;
                    float plus   = _working.PlusTolerance  != null ? _working.PlusTolerance[i]  : 0f;
                    if (!float.IsFinite(target) || !float.IsFinite(minus) || !float.IsFinite(plus))
                    { error = "Açı değerleri geçerli sayılar olmalıdır."; return false; }
                    if (minus <= 0f || plus <= 0f)
                    { error = "Tolerans değerleri sıfırdan büyük olmalıdır."; return false; }
                }
            }

            // Validate distance rules (existing check + duplicate check)
            if (!HasValidDistanceRules())
            {
                error = "Yakınlık kurallarında geçersiz nokta veya oran aralığı var.";
                return false;
            }
            if (_working.DistanceRules != null)
            {
                var seen = new System.Collections.Generic.HashSet<(int, int)>();
                foreach (var r in _working.DistanceRules)
                {
                    int a = System.Math.Min(r.pointA, r.pointB);
                    int b = System.Math.Max(r.pointA, r.pointB);
                    if (!seen.Add((a, b)))
                    { error = "Aynı landmark çiftiyle birden fazla yakınlık kuralı olamaz."; return false; }
                }
            }

            // Validate finger flexion limit rules (duplicate + max values)
            if (_working.FingerFlexionLimitRules != null)
            {
                var seen = new System.Collections.Generic.HashSet<FingerFlexionFinger>();
                foreach (var r in _working.FingerFlexionLimitRules)
                {
                    if (!FingerFlexionLimitCalculator.IsValid(r))
                    { error = "Parmak bükülme sınırı geçersiz."; return false; }
                    if (!seen.Add(r.finger))
                    { error = "Aynı parmak için birden fazla kural olamaz."; return false; }
                }
            }

            return true;
        }

        // Builds JointAngleRule[] from currently active working slots (D5.5).
        private MovementDefinition.JointAngleRule[] BuildActiveAngleRules()
        {
            if (!_hasWorking || _working.AngleRuleActive == null)
                return Array.Empty<MovementDefinition.JointAngleRule>();
            var rules = new System.Collections.Generic.List<MovementDefinition.JointAngleRule>();
            for (int i = 0; i < 10; i++)
            {
                if (!_working.AngleRuleActive[i]) continue;
                rules.Add(new MovementDefinition.JointAngleRule
                {
                    jointId        = (JointAngleId)i,
                    targetAngle    = _working.TargetAngles[i],
                    minusTolerance = _working.MinusTolerance[i],
                    plusTolerance  = _working.PlusTolerance[i],
                });
            }
            return rules.ToArray();
        }

        private void PopulateDefinition(MovementDefinition def)
        {
            def.name     = _working.Name;
            def.handSide = _working.Side;

            // Build selected angle rules (new format)
            var angleRules = new System.Collections.Generic.List<MovementDefinition.JointAngleRule>();
            for (int i = 0; i < 10; i++)
            {
                if (_working.AngleRuleActive != null && _working.AngleRuleActive[i])
                {
                    angleRules.Add(new MovementDefinition.JointAngleRule
                    {
                        jointId        = (JointAngleId)i,
                        targetAngle    = _working.TargetAngles[i],
                        minusTolerance = _working.MinusTolerance[i],
                        plusTolerance  = _working.PlusTolerance[i],
                    });
                }
            }
            def.jointAngleRules = angleRules.ToArray();

            def.distanceRules = _working.DistanceRules == null
                ? Array.Empty<MovementDefinition.DistanceRule>()
                : _working.DistanceRules.ToArray();

            def.fingerFlexionLimitRules = _working.FingerFlexionLimitRules == null
                ? Array.Empty<FingerFlexionLimitRule>()
                : _working.FingerFlexionLimitRules.ToArray();
        }

        // ── Distance-rule authoring ───────────────────────────────────────────

        private void AddDistanceRule()
        {
            if (!_hasWorking) return;
            _working.DistanceRules ??= new List<MovementDefinition.DistanceRule>();
            _working.DistanceRules.Add(new MovementDefinition.DistanceRule {
                pointA = HandLandmarkId.ThumbTip,
                pointB = HandLandmarkId.IndexTip,
                minRatio = 0f,
                maxRatio = 1f,
            });
            ResetDistancePreview();
            RefreshDistanceRuleUi();
            RefreshAllEnabled();
        }

        private void RemoveDistanceRule(int index)
        {
            if (!_hasWorking || _working.DistanceRules == null ||
                index < 0 || index >= _working.DistanceRules.Count) return;
            _working.DistanceRules.RemoveAt(index);
            ResetDistancePreview();
            RefreshDistanceRuleUi();
            RefreshAllEnabled();
        }

        private void RefreshDistanceRuleUi()
        {
            if (_distanceRulesContainer == null) return;
            _distanceRulesContainer.Clear();
            if (!_hasWorking || _working.DistanceRules == null) return;

            for (int i = 0; i < _working.DistanceRules.Count; i++)
            {
                int index = i;
                var rule  = _working.DistanceRules[index];
                var block = new VisualElement { name = $"distance-rule-{index}" };
                block.style.marginBottom  = 6;
                block.style.paddingBottom = 4;
                block.style.borderBottomWidth = 1;
                block.style.borderBottomColor = new StyleColor(new Color(0.25f, 0.25f, 0.25f));
                block.Add(new Label($"Yakınlık Kuralı {index + 1}") {
                    style = { unityFontStyleAndWeight = FontStyle.Bold }
                });

                var pointA = new PopupField<string>("Nokta A", LandmarkNames, SafeLandmarkIndex(rule.pointA));
                pointA.name = $"distance-point-a-{index}";
                pointA.SetEnabled(_hasWorking);
                pointA.RegisterValueChangedCallback(evt =>
                    UpdateDistanceRule(index, r => { r.pointA = LandmarkNames.IndexOf(evt.newValue); return r; }));
                block.Add(pointA);

                var pointB = new PopupField<string>("Nokta B", LandmarkNames, SafeLandmarkIndex(rule.pointB));
                pointB.name = $"distance-point-b-{index}";
                pointB.SetEnabled(_hasWorking);
                pointB.RegisterValueChangedCallback(evt =>
                    UpdateDistanceRule(index, r => { r.pointB = LandmarkNames.IndexOf(evt.newValue); return r; }));
                block.Add(pointB);

                var min = new FloatField("Min oran") { value = rule.minRatio, name = $"distance-min-{index}" };
                min.SetEnabled(_hasWorking);
                min.RegisterValueChangedCallback(evt =>
                    UpdateDistanceRule(index, r => { r.minRatio = evt.newValue; return r; }));
                block.Add(min);

                var max = new FloatField("Max oran") { value = rule.maxRatio, name = $"distance-max-{index}" };
                max.SetEnabled(_hasWorking);
                max.RegisterValueChangedCallback(evt =>
                    UpdateDistanceRule(index, r => { r.maxRatio = evt.newValue; return r; }));
                block.Add(max);

                var preview = new Label(DistancePreviewText(index)) { name = $"distance-preview-{index}" };
                preview.style.color = new StyleColor(new Color(0.6f, 0.8f, 1f));
                block.Add(preview);

                var remove = new Button(() => RemoveDistanceRule(index)) {
                    text = "Kuralı Sil", name = $"remove-distance-rule-{index}"
                };
                remove.SetEnabled(_hasWorking);
                block.Add(remove);
                _distanceRulesContainer.Add(block);
            }
        }

        private void UpdateDistanceRule(int index,
            Func<MovementDefinition.DistanceRule, MovementDefinition.DistanceRule> update)
        {
            if (!_hasWorking || _working.DistanceRules == null ||
                index < 0 || index >= _working.DistanceRules.Count) return;
            _working.DistanceRules[index] = update(_working.DistanceRules[index]);
            ResetDistancePreview();
            RefreshDistanceRuleUi();
            RefreshAllEnabled();
        }

        private void UpdateDistancePreviews(Vector3[] normalizedLandmarks)
        {
            _distancePreviewRatios.Clear();
            _distancePreviewApplied = true;
            _distancePreviewMissingNormalized = normalizedLandmarks == null;
            if (_working.DistanceRules == null) return;
            foreach (var rule in _working.DistanceRules)
            {
                _distancePreviewRatios.Add(
                    NormalizedLandmarkDistance.TryGetRatio(normalizedLandmarks,
                        rule.pointA, rule.pointB, out float ratio) ? ratio : null);
            }
        }

        private void ResetDistancePreview()
        {
            _distancePreviewRatios.Clear();
            _distancePreviewApplied = false;
            _distancePreviewMissingNormalized = false;
        }

        private string DistancePreviewText(int index)
        {
            if (!_distancePreviewApplied) return "Seçili CSV frame oranı: —";
            if (_distancePreviewMissingNormalized) return "Normalized landmark verisi yok";
            if (index >= _distancePreviewRatios.Count || !_distancePreviewRatios[index].HasValue)
                return "Seçili CSV frame oranı: geçersiz";
            return $"Seçili CSV frame oranı: {_distancePreviewRatios[index].Value:F4}";
        }

        private bool HasValidDistanceRules()
        {
            if (_working.DistanceRules == null) return true;
            foreach (var rule in _working.DistanceRules)
                if (!NormalizedLandmarkDistance.IsValidRule(rule)) return false;
            return true;
        }

        // ── Finger flexion limit rule authoring (D9.3) ───────────────────────

        private void AddFingerRule()
        {
            if (!_hasWorking) return;
            _working.FingerFlexionLimitRules ??= new List<FingerFlexionLimitRule>();
            var nextFinger = FindUnusedFinger();
            if (nextFinger == null)
            {
                EditorUtility.DisplayDialog("Kural Eklenemez",
                    "Her parmak için en fazla bir kural eklenebilir.", "Tamam");
                return;
            }
            _working.FingerFlexionLimitRules.Add(new FingerFlexionLimitRule {
                finger = nextFinger.Value,
                mcpMax = 15f,
                pipMax = 15f,
                dipMax = 15f,
            });
            RefreshFlexionLimitRuleUi();
            RefreshAllEnabled();
        }

        private FingerFlexionFinger? FindUnusedFinger()
        {
            var used = new System.Collections.Generic.HashSet<FingerFlexionFinger>();
            if (_working.FingerFlexionLimitRules != null)
                foreach (var r in _working.FingerFlexionLimitRules) used.Add(r.finger);
            foreach (FingerFlexionFinger f in Enum.GetValues(typeof(FingerFlexionFinger)))
                if (!used.Contains(f)) return f;
            return null;
        }

        private void RemoveFingerRule(int index)
        {
            if (!_hasWorking || _working.FingerFlexionLimitRules == null ||
                index < 0 || index >= _working.FingerFlexionLimitRules.Count) return;
            _working.FingerFlexionLimitRules.RemoveAt(index);
            RefreshFlexionLimitRuleUi();
            RefreshAllEnabled();
        }

        private void RefreshFlexionLimitRuleUi()
        {
            if (_fingerRulesContainer == null) return;
            _fingerRulesContainer.Clear();
            if (!_hasWorking || _working.FingerFlexionLimitRules == null) return;

            for (int i = 0; i < _working.FingerFlexionLimitRules.Count; i++)
            {
                int index = i;
                var rule  = _working.FingerFlexionLimitRules[index];
                var block = new VisualElement { name = $"finger-rule-{index}" };
                block.style.marginBottom  = 6;
                block.style.paddingBottom = 4;
                block.style.borderBottomWidth = 1;
                block.style.borderBottomColor = new StyleColor(new Color(0.25f, 0.25f, 0.25f));

                var fingerPopup = new PopupField<string>("Parmak", new List<string>(FingerNames), (int)rule.finger);
                fingerPopup.name = $"finger-name-{index}";
                fingerPopup.SetEnabled(_hasWorking);
                fingerPopup.RegisterValueChangedCallback(evt => {
                    UpdateFlexionLimitRule(index, r => {
                        r.finger = (FingerFlexionFinger)FingerNamesIndexOf(evt.newValue);
                        return r;
                    });
                });
                block.Add(fingerPopup);

                block.Add(MakeFlexionMaxRow("MCP max", $"finger-mcpmax-{index}", rule.mcpMax,
                    (r, v) => { r.mcpMax = Mathf.Max(0f, v); return r; }, index));
                block.Add(MakeFlexionMaxRow("PIP max", $"finger-pipmax-{index}", rule.pipMax,
                    (r, v) => { r.pipMax = Mathf.Max(0f, v); return r; }, index));
                block.Add(MakeFlexionMaxRow("DIP max", $"finger-dipmax-{index}", rule.dipMax,
                    (r, v) => { r.dipMax = Mathf.Max(0f, v); return r; }, index));

                var previewLbl = new Label(FingerFlexionPreviewText(rule.finger)) {
                    name = $"finger-preview-{index}"
                };
                previewLbl.style.color    = new StyleColor(new Color(0.6f, 0.8f, 1f));
                previewLbl.style.fontSize = 10;
                block.Add(previewLbl);

                var removeBtn = new Button(() => RemoveFingerRule(index)) {
                    text = "Kuralı Sil", name = $"remove-finger-rule-{index}"
                };
                removeBtn.SetEnabled(_hasWorking);
                block.Add(removeBtn);

                _fingerRulesContainer.Add(block);
            }
        }

        private void UpdateFlexionLimitRule(int index, Func<FingerFlexionLimitRule, FingerFlexionLimitRule> update)
        {
            if (!_hasWorking || _working.FingerFlexionLimitRules == null ||
                index < 0 || index >= _working.FingerFlexionLimitRules.Count) return;
            _working.FingerFlexionLimitRules[index] = update(_working.FingerFlexionLimitRules[index]);
        }

        private string FingerFlexionPreviewText(FingerFlexionFinger finger)
        {
            if (!_loadedCsv.Success || _selectedFrameIndex < 0 ||
                _loadedCsv.Frames == null || _selectedFrameIndex >= _loadedCsv.Frames.Length)
                return "MCP: —  PIP: —  DIP: —";
            var worldLms = _loadedCsv.Frames[_selectedFrameIndex].WorldLandmarks;
            if (worldLms == null || worldLms.Length < 21) return "MCP: veri yok";
            var (mcp, pip, dip) = FingerFlexionLimitCalculator.ComputeAllFlexions(finger, worldLms);
            if (!mcp.HasValue || !pip.HasValue || !dip.HasValue) return "MCP: geçersiz";
            return $"MCP: {mcp.Value:F1}°  PIP: {pip.Value:F1}°  DIP: {dip.Value:F1}°";
        }

        private VisualElement MakeFlexionMaxRow(string labelText, string fieldName, float value,
            Func<FingerFlexionLimitRule, float, FingerFlexionLimitRule> apply, int ruleIndex)
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems    = Align.Center;
            var lbl = new Label(labelText);
            lbl.style.minWidth = 60;
            row.Add(lbl);
            var field = new FloatField { value = value };
            field.name  = fieldName;
            field.style.width = 52;
            field.labelElement.style.display = DisplayStyle.None;
            field.SetEnabled(_hasWorking);
            field.RegisterValueChangedCallback(evt => {
                UpdateFlexionLimitRule(ruleIndex, r => apply(r, evt.newValue));
            });
            row.Add(field);
            row.Add(new Label("°") { style = { marginLeft = 2 } });
            return row;
        }

        private static int FingerNamesIndexOf(string name)
        {
            for (int i = 0; i < FingerNames.Length; i++)
                if (FingerNames[i] == name) return i;
            return 0;
        }

        // ── Static helpers ────────────────────────────────────────────────────

        private static int SafeLandmarkIndex(int landmarkId) =>
            NormalizedLandmarkDistance.IsLandmarkId(landmarkId) ? landmarkId : 0;

        private static void EnsureFolder(string assetPath)
        {
            if (AssetDatabase.IsValidFolder(assetPath)) return;
            var parts = assetPath.Split('/');
            for (int i = 1; i < parts.Length; i++)
            {
                var parent = string.Join("/", parts, 0, i);
                var child  = parts[i];
                var full   = $"{parent}/{child}";
                if (!AssetDatabase.IsValidFolder(full))
                    AssetDatabase.CreateFolder(parent, child);
            }
        }

        private static float[] FloatArray(int n, float v)
        {
            var a = new float[n];
            for (int i = 0; i < n; i++) a[i] = v;
            return a;
        }

        private static VisualElement SectionLabel(string text)
        {
            var el = new Label(text);
            el.style.unityFontStyleAndWeight = FontStyle.Bold;
            el.style.marginTop    = 6;
            el.style.marginBottom = 2;
            el.style.borderBottomWidth = 1;
            el.style.borderBottomColor = new StyleColor(new Color(0.4f, 0.4f, 0.4f));
            return el;
        }
    }
}
