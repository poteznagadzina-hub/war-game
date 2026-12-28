using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace WarGame
{
    /// <summary>
    /// Renders the Bloodlines-styled Main Menu and Custom Battle Preset Picker screens.
    /// </summary>
    public class MainMenuUI : MonoBehaviour
    {
        private BloodlinesUITheme _theme;
        private BattleHUD _hud;
        private Font _displayFont;
        private Font _bodyFont;
        private Sprite _white;

        private GameObject _mainMenuRoot;
        private GameObject _presetPickerRoot;

        private RectTransform _presetListContent;
        private RectTransform _presetDetailContent;
        private Text _selectedPresetHeader;
        private Text _selectedPresetSummary;
        private Text _enemyBenchmarkNote;
        private StyledButton _presetSkillBtn;
        private StyledButton _continueCampaignBtn;
        private StyledButton _tutorialBtn;

        // Inline Map Generator Controls
        private StyledButton _autoRandomBtn;
        private StyledButton _riverModeBtn;
        private StyledButton _seaModeBtn;
        private Slider _forestSlider;
        private Text _forestValText;
        private Slider _hillSlider;
        private Text _hillValText;
        private Slider _roadSlider;
        private Text _roadValText;
        private Slider _chaosSlider;
        private Text _chaosValText;
        private Slider _lakeSlider;
        private Text _lakeValText;
        private bool _syncingMapUI;
        private StyledButton _customMapBtn;
        private CustomMapStore _customMapStore;
        private List<CustomMapMetadata> _savedCustomMaps = new List<CustomMapMetadata>();
        private string _selectedCustomMapId;

        private readonly List<StyledButton> _presetListButtons = new List<StyledButton>();
        private List<ArmyPreset> _cachedPresets = new List<ArmyPreset>();
        private ArmyPreset _selectedPreset;
        private BattlePhase _lastPhase = (BattlePhase)(-1);

        public void Initialize(Transform canvasRoot, BloodlinesUITheme theme, BattleHUD hud)
        {
            _theme = theme;
            _hud = hud;
            _customMapStore = new CustomMapStore();
            Font fallback = ProceduralArt.GetGameFont();
            _displayFont = theme != null && theme.displayFont != null ? theme.displayFont : fallback;
            _bodyFont = theme != null && theme.bodyFont != null ? theme.bodyFont : fallback;
            _white = ProceduralArt.GetWhitePixel();

            BuildMainMenu(canvasRoot);
            BuildPresetPicker(canvasRoot);
        }

        private void Update()
        {
            BattleManager mgr = BattleManager.Instance;
            if (mgr == null) return;

            bool isMain = mgr.Phase == BattlePhase.MainMenu && !BattleBootstrap.IsMapCreatorOpen;
            bool isPick = mgr.Phase == BattlePhase.PresetSelect;

            _mainMenuRoot.SetActive(isMain);
            _presetPickerRoot.SetActive(isPick);

            if (isMain && _lastPhase != BattlePhase.MainMenu)
            {
                RefreshMainMenuCampaignButtons();
            }

            if (isPick && _lastPhase != BattlePhase.PresetSelect)
            {
                RefreshPresetPicker(mgr);
            }
            _lastPhase = mgr.Phase;
        }

        private void OnEnable()
        {
            SaveSlotModalUI.OnSavesChanged += RefreshMainMenuCampaignButtons;
        }

        private void OnDisable()
        {
            SaveSlotModalUI.OnSavesChanged -= RefreshMainMenuCampaignButtons;
        }

        private void RefreshMainMenuCampaignButtons()
        {
            if (_continueCampaignBtn.button != null)
            {
                Campaign.CampaignManager cm = Campaign.CampaignManager.Instance;
                bool hasValidSave = cm != null && cm.HasAnyValidSavedCampaign();
                _continueCampaignBtn.button.gameObject.SetActive(true);
                _continueCampaignBtn.button.interactable = hasValidSave;
                if (_continueCampaignBtn.label != null)
                {
                    _continueCampaignBtn.label.color = hasValidSave
                        ? BloodlinesUIHelper.MainWhite
                        : BloodlinesUIHelper.MutedGrey;
                }
            }

            if (_tutorialBtn.button != null)
            {
                bool completed = GameSettingsStore.Current.tutorialCompleted;
                BloodlinesUIHelper.SetButtonActiveStyle(_tutorialBtn, _white, !completed);
                if (_tutorialBtn.label != null)
                {
                    _tutorialBtn.label.text = completed ? "Tutorial (Replay)" : "Tutorial (5 min)";
                    _tutorialBtn.label.color = completed
                        ? BloodlinesUIHelper.MutedGrey
                        : BloodlinesUIHelper.GoldAccent;
                }
            }
        }

        private void BuildMainMenu(Transform root)
        {
            _mainMenuRoot = new GameObject("MainMenuRoot");
            _mainMenuRoot.transform.SetParent(root, false);
            RectTransform fullRt = _mainMenuRoot.AddComponent<RectTransform>();
            fullRt.anchorMin = Vector2.zero;
            fullRt.anchorMax = Vector2.one;
            fullRt.offsetMin = Vector2.zero;
            fullRt.offsetMax = Vector2.zero;

            Image dim = _mainMenuRoot.AddComponent<Image>();
            dim.sprite = _white;
            dim.color = new Color(0.04f, 0.03f, 0.03f, 0.68f);

            RectTransform card = BloodlinesUIHelper.CreatePanel(_mainMenuRoot.transform, "MainMenuCard", _theme, _white,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(-330f, -372f), new Vector2(330f, 372f), useMainMenuFrame: true, redOutline: true);

            BloodlinesUIHelper.CreateText(card, "Title", "Oakhaven Kriegsspiel", 48, TextAnchor.MiddleCenter, BloodlinesUIHelper.RedHover,
                new Vector2(0f, 0.82f), new Vector2(1f, 0.96f), Vector2.zero, Vector2.zero, _displayFont, FontStyle.Normal, protectOverflow: true);

            BloodlinesUIHelper.CreateText(card, "Subtitle", "Medieval Command, Couriers & Tactical Battle Simulator", 17, TextAnchor.MiddleCenter, BloodlinesUIHelper.MainWhite,
                new Vector2(0.06f, 0.74f), new Vector2(0.94f, 0.83f), Vector2.zero, Vector2.zero, _bodyFont, FontStyle.Normal, protectOverflow: true);

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;

            GameObject btnStackGo = new GameObject("MainMenuButtons");
            btnStackGo.transform.SetParent(card, false);
            RectTransform stackRt = btnStackGo.AddComponent<RectTransform>();
            stackRt.anchorMin = new Vector2(0.13f, 0.06f);
            stackRt.anchorMax = new Vector2(0.87f, 0.73f);
            stackRt.offsetMin = Vector2.zero;
            stackRt.offsetMax = Vector2.zero;

            VerticalLayoutGroup vlg = btnStackGo.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 7f;
            vlg.childAlignment = TextAnchor.MiddleCenter;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            StyledButton worldCampaignBtn = BloodlinesUIHelper.CreateButton(stackRt, "WorldCampaignBtn", "World Campaign (Congia)", 24, _displayFont, b3, _white, true,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                () => Campaign.CampaignManager.Instance?.OpenCampaignSetup(false));
            AddMenuButtonHeight(worldCampaignBtn, 54f);

            _continueCampaignBtn = BloodlinesUIHelper.CreateButton(stackRt, "ContinueCampaignBtn", "Resume Game", 22, _displayFont, b1, _white, false,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                () => Campaign.CampaignManager.Instance?.ContinueLatestCampaign());
            AddMenuButtonHeight(_continueCampaignBtn, 46f);
            if (_continueCampaignBtn.button != null)
                _continueCampaignBtn.button.interactable = false;

            StyledButton loadGameBtn = BloodlinesUIHelper.CreateButton(stackRt, "LoadGameBtn", "Load Game", 21, _displayFont, b1, _white, false,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                () => SaveSlotModalUI.Instance?.OpenLoadMode());
            AddMenuButtonHeight(loadGameBtn, 42f);

            bool tutDone = GameSettingsStore.Current.tutorialCompleted;
            _tutorialBtn = BloodlinesUIHelper.CreateButton(stackRt, "TutorialBtn",
                tutDone ? "Tutorial (Replay)" : "Tutorial (5 min)", 20, _displayFont,
                tutDone ? b1 : b3, _white, !tutDone,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                () => Campaign.CampaignManager.Instance?.LaunchTutorialScenario());
            AddMenuButtonHeight(_tutorialBtn, 40f);
            if (_tutorialBtn.label != null)
            {
                _tutorialBtn.label.color = tutDone ? BloodlinesUIHelper.MutedGrey : BloodlinesUIHelper.GoldAccent;
                FontSizeScaler.Attach(_tutorialBtn.label, 20, protectOverflow: true);
            }

            StyledButton customBattleBtn = BloodlinesUIHelper.CreateButton(stackRt, "PlayCustomBtn", "Play Custom Battle", 21, _displayFont, b1, _white, false,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                () => BattleManager.Instance?.OpenPresetSelect());
            AddMenuButtonHeight(customBattleBtn, 42f);

            StyledButton armyCreatorBtn = BloodlinesUIHelper.CreateButton(stackRt, "ArmyCreatorBtn", "Army Creator", 20, _displayFont, b1, _white, false,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                () => BattleManager.Instance?.OpenArmyCreator(null));
            AddMenuButtonHeight(armyCreatorBtn, 42f);

            StyledButton mapCreatorBtn = BloodlinesUIHelper.CreateButton(stackRt, "MapCreatorBtn", "Map Creator", 20, _displayFont, b1, _white, false,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                () => BattleBootstrap.OpenMapCreator());
            AddMenuButtonHeight(mapCreatorBtn, 42f);

            StyledButton optionsBtn = BloodlinesUIHelper.CreateButton(stackRt, "OptionsBtn", "Options", 20, _displayFont, b1, _white, false,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                () =>
                {
                    if (OptionsMenuUI.Instance != null)
                        OptionsMenuUI.Instance.Open();
                    else
                        _hud?.ToggleAudioSettings();
                });
            AddMenuButtonHeight(optionsBtn, 40f);

            StyledButton exitBtn = BloodlinesUIHelper.CreateButton(stackRt, "ExitBtn", "Exit", 18, _displayFont, b1, _white, false,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                () =>
                {
#if UNITY_EDITOR
                    UnityEditor.EditorApplication.isPlaying = false;
#else
                    Application.Quit();
#endif
                });
            AddMenuButtonHeight(exitBtn, 38f);
        }

        private static void AddMenuButtonHeight(StyledButton btn, float height)
        {
            if (btn.button == null) return;
            LayoutElement le = btn.button.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = height;
            le.minHeight = height;
        }

        private void BuildPresetPicker(Transform root)
        {
            _presetPickerRoot = new GameObject("PresetPickerRoot");
            _presetPickerRoot.transform.SetParent(root, false);
            RectTransform fullRt = _presetPickerRoot.AddComponent<RectTransform>();
            fullRt.anchorMin = Vector2.zero;
            fullRt.anchorMax = Vector2.one;
            fullRt.offsetMin = Vector2.zero;
            fullRt.offsetMax = Vector2.zero;

            Image dim = _presetPickerRoot.AddComponent<Image>();
            dim.sprite = _white;
            dim.color = new Color(0.04f, 0.03f, 0.03f, 0.72f);

            RectTransform card = BloodlinesUIHelper.CreatePanel(_presetPickerRoot.transform, "PresetCard", _theme, _white,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(-620f, -380f), new Vector2(620f, 380f), useMainMenuFrame: true, redOutline: true);

            BloodlinesUIHelper.CreateText(card, "Header", "Choose Your Warhost", 38, TextAnchor.MiddleCenter, BloodlinesUIHelper.RedHover,
                new Vector2(0f, 0.88f), new Vector2(1f, 0.98f), Vector2.zero, Vector2.zero, _displayFont, FontStyle.Normal);

            BloodlinesUIHelper.CreateCloseButton(card, _theme, _white, () => BattleManager.Instance?.OpenMainMenu());

            // Inline Map Generator Panel (Forests, Hills, Roads, Chaos, Lakes, Rivers + Auto-Randomize)
            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;

            RectTransform mapPanel = BloodlinesUIHelper.CreatePanel(card, "MapGenPanel", _theme, _white,
                new Vector2(0.03f, 0.655f), new Vector2(0.97f, 0.880f), Vector2.zero, Vector2.zero, false);

            BloodlinesUIHelper.CreateText(mapPanel, "MapGenHdr", "Map Generator", 17, TextAnchor.MiddleLeft, BloodlinesUIHelper.GoldAccent,
                new Vector2(0.015f, 0.72f), new Vector2(0.22f, 0.97f), Vector2.zero, Vector2.zero, _bodyFont, FontStyle.Bold);

            _customMapBtn = BloodlinesUIHelper.CreateButton(mapPanel, "CustomMapBtn", "Map: Procedural", 12, _bodyFont, b1, _white, false,
                new Vector2(0.225f, 0.72f), new Vector2(0.545f, 0.96f), Vector2.zero, Vector2.zero,
                CycleSelectedCustomMap);

            _autoRandomBtn = BloodlinesUIHelper.CreateButton(mapPanel, "AutoRandBtn", "Auto-Randomize: ON", 13, _bodyFont, b1, _white, true,
                new Vector2(0.56f, 0.72f), new Vector2(0.775f, 0.96f), Vector2.zero, Vector2.zero,
                () =>
                {
                    BattleManager mgr = BattleManager.Instance;
                    if (mgr == null) return;
                    _selectedCustomMapId = null;
                    mgr.SelectedMapArchetype = null;
                    mgr.MapConfig.autoRandomize = !mgr.MapConfig.autoRandomize;
                    SyncMapControlsUI(mgr);
                });

            BloodlinesUIHelper.CreateButton(mapPanel, "RandNowBtn", "Randomize Now", 13, _bodyFont, b1, _white, false,
                new Vector2(0.79f, 0.72f), new Vector2(0.985f, 0.96f), Vector2.zero, Vector2.zero,
                () =>
                {
                    BattleManager mgr = BattleManager.Instance;
                    if (mgr == null) return;
                    _selectedCustomMapId = null;
                    mgr.SelectedMapArchetype = null;
                    mgr.MapConfig.RandomizeValues(new System.Random(System.Guid.NewGuid().GetHashCode()));
                    SyncMapControlsUI(mgr);
                });

            // Row 1: Forests (0..65%), Hills (0..100%), Roads (0..100%)
            _forestSlider = CreateLabeledMapSlider(mapPanel, "Forests", 0.015f, 0.33f, 0.37f, 0.68f, 0f, 0.65f, false, out _forestValText, val =>
            {
                if (_syncingMapUI || BattleManager.Instance == null) return;
                BattleManager.Instance.SelectedMapArchetype = null;
                BattleManager.Instance.MapConfig.autoRandomize = false;
                BattleManager.Instance.MapConfig.forestDensity = val;
                SyncMapControlsUI(BattleManager.Instance);
            });

            _hillSlider = CreateLabeledMapSlider(mapPanel, "Hills", 0.345f, 0.66f, 0.37f, 0.68f, 0f, 1f, false, out _hillValText, val =>
            {
                if (_syncingMapUI || BattleManager.Instance == null) return;
                BattleManager.Instance.SelectedMapArchetype = null;
                BattleManager.Instance.MapConfig.autoRandomize = false;
                BattleManager.Instance.MapConfig.hillIntensity = val;
                SyncMapControlsUI(BattleManager.Instance);
            });

            _roadSlider = CreateLabeledMapSlider(mapPanel, "Roads", 0.675f, 0.985f, 0.37f, 0.68f, 0f, 1f, false, out _roadValText, val =>
            {
                if (_syncingMapUI || BattleManager.Instance == null) return;
                BattleManager.Instance.SelectedMapArchetype = null;
                BattleManager.Instance.MapConfig.autoRandomize = false;
                BattleManager.Instance.MapConfig.roadDensity = val;
                SyncMapControlsUI(BattleManager.Instance);
            });

            // Row 2: Chaos/Twist (0..100%), Lakes (-1..3), Rivers cycle button, Sea cycle button
            _chaosSlider = CreateLabeledMapSlider(mapPanel, "Chaos/Twist", 0.015f, 0.325f, 0.04f, 0.35f, 0f, 1f, false, out _chaosValText, val =>
            {
                if (_syncingMapUI || BattleManager.Instance == null) return;
                BattleManager.Instance.SelectedMapArchetype = null;
                BattleManager.Instance.MapConfig.autoRandomize = false;
                BattleManager.Instance.MapConfig.twistChaos = val;
                SyncMapControlsUI(BattleManager.Instance);
            });

            _lakeSlider = CreateLabeledMapSlider(mapPanel, "Lakes", 0.340f, 0.585f, 0.04f, 0.35f, -1f, 3f, true, out _lakeValText, val =>
            {
                if (_syncingMapUI || BattleManager.Instance == null) return;
                BattleManager.Instance.SelectedMapArchetype = null;
                BattleManager.Instance.MapConfig.autoRandomize = false;
                BattleManager.Instance.MapConfig.lakeSetting = Mathf.RoundToInt(val);
                SyncMapControlsUI(BattleManager.Instance);
            });

            _riverModeBtn = BloodlinesUIHelper.CreateButton(mapPanel, "RiverModeBtn", "Rivers: Random", 13, _bodyFont, b1, _white, false,
                new Vector2(0.600f, 0.05f), new Vector2(0.788f, 0.33f), Vector2.zero, Vector2.zero,
                () =>
                {
                    BattleManager mgr = BattleManager.Instance;
                    if (mgr == null) return;
                    mgr.SelectedMapArchetype = null;
                    mgr.MapConfig.autoRandomize = false;
                    int next = ((int)mgr.MapConfig.riverMode + 1) % 4;
                    mgr.MapConfig.riverMode = (RiverMode)next;
                    SyncMapControlsUI(mgr);
                });

            _seaModeBtn = BloodlinesUIHelper.CreateButton(mapPanel, "SeaModeBtn", "Sea: Auto", 13, _bodyFont, b1, _white, false,
                new Vector2(0.800f, 0.05f), new Vector2(0.985f, 0.33f), Vector2.zero, Vector2.zero,
                () =>
                {
                    BattleManager mgr = BattleManager.Instance;
                    if (mgr == null) return;
                    mgr.SelectedMapArchetype = null;
                    mgr.MapConfig.autoRandomize = false;
                    int next = ((int)mgr.MapConfig.seaMode + 1) % 5;
                    mgr.MapConfig.seaMode = (SeaMode)next;
                    SyncMapControlsUI(mgr);
                });

            // Left preset list
            RectTransform leftBox = BloodlinesUIHelper.CreatePanel(card, "PresetListBox", _theme, _white,
                new Vector2(0.03f, 0.125f), new Vector2(0.38f, 0.642f), Vector2.zero, Vector2.zero, false);
            BloodlinesUIHelper.CreateNoticeHeader(leftBox, "Hdr", "Army Presets", _theme, _white, _displayFont,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(8f, -44f), new Vector2(-8f, -8f), 22);
            BloodlinesUIHelper.CreateScrollView(leftBox, "PresetScroll", 8f,
                new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(10f, 10f), new Vector2(-10f, -52f),
                out _presetListContent);

            // Right preset breakdown
            RectTransform rightBox = BloodlinesUIHelper.CreatePanel(card, "PresetDetailBox", _theme, _white,
                new Vector2(0.40f, 0.125f), new Vector2(0.97f, 0.642f), Vector2.zero, Vector2.zero, false);

            _selectedPresetHeader = BloodlinesUIHelper.CreateText(rightBox, "SelHeader", "Balanced Host", 28, TextAnchor.MiddleLeft, BloodlinesUIHelper.RedHover,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(16f, -48f), new Vector2(-16f, -8f), _displayFont, FontStyle.Normal);

            _selectedPresetSummary = BloodlinesUIHelper.CreateText(rightBox, "SelSummary", "", 16, TextAnchor.MiddleLeft, BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(16f, -76f), new Vector2(-16f, -46f), _bodyFont, FontStyle.Bold);

            _enemyBenchmarkNote = BloodlinesUIHelper.CreateText(rightBox, "EnemyNote",
                "Opposing Force: Iron Baron's Garrison (Fixed 1180g | Adaptive Map Strategy AI)",
                14, TextAnchor.MiddleLeft, BloodlinesUIHelper.MutedGrey,
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(16f, 8f), new Vector2(-16f, 36f), _bodyFont, FontStyle.Italic);

            BloodlinesUIHelper.CreateScrollView(rightBox, "DetailScroll", 6f,
                new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(14f, 42f), new Vector2(-14f, -82f),
                out _presetDetailContent);

            // Bottom action buttons

            BloodlinesUIHelper.CreateButton(card, "BackBtn", "Back", 17, _bodyFont, b1, _white, false,
                new Vector2(0.03f, 0.03f), new Vector2(0.19f, 0.11f), Vector2.zero, Vector2.zero,
                () => BattleManager.Instance?.OpenMainMenu());

            _presetSkillBtn = BloodlinesUIHelper.CreateButton(card, "SkillTreePickBtn", "Skill Tree (3 SP)", 16, _bodyFont, b1, _white, false,
                new Vector2(0.21f, 0.03f), new Vector2(0.41f, 0.11f), Vector2.zero, Vector2.zero,
                () => BattleManager.Instance?.OpenSkillTree(BattlePhase.PresetSelect));

            BloodlinesUIHelper.CreateButton(card, "EditPresetBtn", "Edit in Army Creator", 17, _bodyFont, b1, _white, false,
                new Vector2(0.43f, 0.03f), new Vector2(0.68f, 0.11f), Vector2.zero, Vector2.zero,
                () =>
                {
                    if (_selectedPreset != null)
                        BattleManager.Instance?.OpenArmyCreator(_selectedPreset.Clone(_selectedPreset.isBuiltIn));
                });

            BloodlinesUIHelper.CreateButton(card, "DeployBtn", "Deploy Army", 26, _displayFont, b3, _white, true,
                new Vector2(0.70f, 0.03f), new Vector2(0.97f, 0.11f), Vector2.zero, Vector2.zero,
                () =>
                {
                    if (_selectedPreset == null) return;
                    int gold = EquipmentDatabase.ComputePresetGoldCost(_selectedPreset);
                    if (gold > EquipmentDatabase.DefaultGoldBudget || _selectedPreset.squads.Count == 0 ||
                        _selectedPreset.squads.Count > EquipmentDatabase.MaxCombatSquads)
                        return;

                    if (!string.IsNullOrEmpty(_selectedCustomMapId) && _customMapStore != null)
                    {
                        MapLayout customLayout = _customMapStore.LoadMap(_selectedCustomMapId, out _, out _, out _);
                        if (customLayout != null)
                        {
                            BattleBootstrap.LaunchSkirmishWithCustomMap(customLayout, _selectedPreset);
                            return;
                        }
                    }
                    BattleManager.Instance?.StartDeploymentWithPreset(_selectedPreset);
                });
        }

        private Slider CreateLabeledMapSlider(Transform parent, string label,
            float x0, float x1, float y0, float y1,
            float minVal, float maxVal, bool wholeNums,
            out Text valText, UnityEngine.Events.UnityAction<float> onChanged)
        {
            GameObject box = new GameObject($"MapCtrl_{label}");
            box.transform.SetParent(parent, false);
            RectTransform rt = box.AddComponent<RectTransform>();
            rt.anchorMin = new Vector2(x0, y0);
            rt.anchorMax = new Vector2(x1, y1);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            valText = BloodlinesUIHelper.CreateText(rt, "Lbl", label, 13, TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 0.52f), new Vector2(1f, 1f), new Vector2(2f, 0f), new Vector2(-2f, 0f), _bodyFont, FontStyle.Bold);

            Slider sl = BloodlinesUIHelper.CreateSlider(rt, "Slider", _theme, _white,
                new Vector2(0f, 0.04f), new Vector2(1f, 0.52f), onChanged);
            sl.minValue = minVal;
            sl.maxValue = maxVal;
            sl.wholeNumbers = wholeNums;
            return sl;
        }

        private void RefreshPresetPicker(BattleManager mgr)
        {
            if (_customMapStore != null)
            {
                _savedCustomMaps = _customMapStore.ListMaps();
                if (!string.IsNullOrEmpty(_selectedCustomMapId) && !_savedCustomMaps.Exists(m => m.id == _selectedCustomMapId))
                    _selectedCustomMapId = null;
            }
            SyncMapControlsUI(mgr);
            if (_presetSkillBtn.label != null && mgr.Skills != null)
                _presetSkillBtn.label.text = $"Skill Tree ({mgr.Skills.AvailablePoints} SP)";
            ClearChildren(_presetListContent);
            _presetListButtons.Clear();

            _cachedPresets = mgr.PresetStore.GetAllPresets();
            if (_cachedPresets.Count == 0) return;

            if (_selectedPreset == null || !_cachedPresets.Exists(p => p.id == _selectedPreset.id))
                _selectedPreset = _cachedPresets[0];

            BloodlinesButtonSprites b2 = _theme != null ? _theme.button2 : default;

            for (int i = 0; i < _cachedPresets.Count; i++)
            {
                ArmyPreset p = _cachedPresets[i];
                int gold = EquipmentDatabase.ComputePresetGoldCost(p);
                int count = p.squads != null ? p.squads.Count : 0;
                string tag = p.isBuiltIn ? "Built-in" : "Custom";
                string label = $"{p.presetName}\n<size=13>{tag}  |  {count} Squads  |  {gold}g</size>";

                bool isSel = p.id == _selectedPreset.id;
                StyledButton btn = BloodlinesUIHelper.CreateButton(_presetListContent, $"PresetBtn_{i}", label, 16, _bodyFont,
                    b2, _white, isSel, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                    () =>
                    {
                        _selectedPreset = p;
                        RefreshPresetSelectionStyles();
                        RefreshPresetDetails();
                    });

                LayoutElement le = btn.button.gameObject.AddComponent<LayoutElement>();
                le.preferredHeight = 62f;
                _presetListButtons.Add(btn);
            }

            RefreshPresetDetails();
        }

        private void SyncMapControlsUI(BattleManager mgr)
        {
            if (mgr == null || mgr.MapConfig == null) return;
            _syncingMapUI = true;
            MapGenerationConfig cfg = mgr.MapConfig;

            _forestSlider.SetValueWithoutNotify(cfg.forestDensity);
            _hillSlider.SetValueWithoutNotify(cfg.hillIntensity);
            _roadSlider.SetValueWithoutNotify(cfg.roadDensity);
            _chaosSlider.SetValueWithoutNotify(cfg.twistChaos);
            _lakeSlider.SetValueWithoutNotify(cfg.lakeSetting);

            _forestValText.text = cfg.autoRandomize
                ? $"Forests: Auto ({Mathf.RoundToInt(cfg.forestDensity * 100f)}%)"
                : $"Forests: {Mathf.RoundToInt(cfg.forestDensity * 100f)}%";
            _hillValText.text = cfg.autoRandomize
                ? $"Hills: Auto ({Mathf.RoundToInt(cfg.hillIntensity * 100f)}%)"
                : $"Hills: {Mathf.RoundToInt(cfg.hillIntensity * 100f)}%";
            _roadValText.text = cfg.autoRandomize
                ? $"Roads: Auto ({Mathf.RoundToInt(cfg.roadDensity * 100f)}%)"
                : $"Roads: {Mathf.RoundToInt(cfg.roadDensity * 100f)}%";
            _chaosValText.text = cfg.autoRandomize
                ? $"River/Path Chaos: Auto ({Mathf.RoundToInt(cfg.twistChaos * 100f)}%)"
                : $"River/Path Chaos: {Mathf.RoundToInt(cfg.twistChaos * 100f)}%";
            _lakeValText.text = cfg.autoRandomize
                ? "Lakes: Auto"
                : (cfg.lakeSetting < 0 ? "Lakes: Random" : $"Lakes: {cfg.lakeSetting}");

            string riverTxt = cfg.autoRandomize
                ? "Rivers: Auto"
                : $"Rivers: {(cfg.riverMode == RiverMode.Forked ? "Forked (Y)" : cfg.riverMode.ToString())}";
            _riverModeBtn.label.text = riverTxt;

            string seaLabel = cfg.seaMode == SeaMode.GreatSea ? "Great Sea" : cfg.seaMode.ToString();
            _seaModeBtn.label.text = cfg.autoRandomize ? "Sea: Auto" : $"Sea: {seaLabel}";

            _autoRandomBtn.label.text = cfg.autoRandomize ? "Auto-Randomize: ON" : "Auto-Randomize: OFF (Locked)";
            BloodlinesUIHelper.SetButtonActiveStyle(_autoRandomBtn, _white, cfg.autoRandomize && string.IsNullOrEmpty(_selectedCustomMapId));

            if (_customMapBtn.button != null && _customMapBtn.label != null)
            {
                bool hasCustom = !string.IsNullOrEmpty(_selectedCustomMapId);
                CustomMapMetadata selMeta = hasCustom ? _savedCustomMaps.Find(m => m.id == _selectedCustomMapId) : null;
                if (selMeta != null)
                {
                    _customMapBtn.label.text = $"Map: {selMeta.name}";
                    BloodlinesUIHelper.SetButtonActiveStyle(_customMapBtn, _white, true);
                }
                else
                {
                    _selectedCustomMapId = null;
                    _customMapBtn.label.text = _savedCustomMaps.Count > 0 ? $"Map: Procedural ({_savedCustomMaps.Count} saved)" : "Map: Procedural";
                    BloodlinesUIHelper.SetButtonActiveStyle(_customMapBtn, _white, false);
                }
            }
            _syncingMapUI = false;
        }

        private void CycleSelectedCustomMap()
        {
            if (_customMapStore != null)
                _savedCustomMaps = _customMapStore.ListMaps();

            if (_savedCustomMaps.Count == 0)
            {
                _selectedCustomMapId = null;
            }
            else if (string.IsNullOrEmpty(_selectedCustomMapId))
            {
                _selectedCustomMapId = _savedCustomMaps[0].id;
            }
            else
            {
                int idx = _savedCustomMaps.FindIndex(m => m.id == _selectedCustomMapId);
                if (idx < 0 || idx + 1 >= _savedCustomMaps.Count)
                    _selectedCustomMapId = null;
                else
                    _selectedCustomMapId = _savedCustomMaps[idx + 1].id;
            }
            SyncMapControlsUI(BattleManager.Instance);
        }

        private void RefreshPresetSelectionStyles()
        {
            for (int i = 0; i < _presetListButtons.Count && i < _cachedPresets.Count; i++)
            {
                BloodlinesUIHelper.SetButtonActiveStyle(_presetListButtons[i], _white, _cachedPresets[i].id == _selectedPreset.id);
            }
        }

        private void RefreshPresetDetails()
        {
            ClearChildren(_presetDetailContent);
            if (_selectedPreset == null) return;

            int totalGold = EquipmentDatabase.ComputePresetGoldCost(_selectedPreset);
            int squadCount = _selectedPreset.squads != null ? _selectedPreset.squads.Count : 0;
            bool valid = totalGold <= EquipmentDatabase.DefaultGoldBudget && squadCount > 0 && squadCount <= EquipmentDatabase.MaxCombatSquads;

            _selectedPresetHeader.text = _selectedPreset.presetName;
            _selectedPresetSummary.text = valid
                ? $"Gold Spent: {totalGold} / {EquipmentDatabase.DefaultGoldBudget}g   |   Combat Squads: {squadCount} / {EquipmentDatabase.MaxCombatSquads}"
                : $"INVALID BUDGET: {totalGold}/{EquipmentDatabase.DefaultGoldBudget}g, Squads: {squadCount}/{EquipmentDatabase.MaxCombatSquads}";
            _selectedPresetSummary.color = valid ? BloodlinesUIHelper.GoldAccent : BloodlinesUIHelper.RedHover;

            if (_selectedPreset.commander != null)
            {
                AddDetailRow(_selectedPreset.commander, isCommander: true);
            }

            if (_selectedPreset.squads != null)
            {
                for (int i = 0; i < _selectedPreset.squads.Count; i++)
                {
                    AddDetailRow(_selectedPreset.squads[i], isCommander: false);
                }
            }
        }

        private void AddDetailRow(SquadLoadout loadout, bool isCommander)
        {
            ComputedSquadStats s = EquipmentDatabase.ComputeStats(loadout);
            GameObject row = new GameObject("DetailRow");
            row.transform.SetParent(_presetDetailContent, false);
            LayoutElement le = row.AddComponent<LayoutElement>();
            le.preferredHeight = 52f;

            Image bg = row.AddComponent<Image>();
            bg.sprite = _white;
            bg.color = isCommander ? new Color(0.24f, 0.10f, 0.08f, 0.85f) : new Color(0.14f, 0.13f, 0.13f, 0.85f);

            string cls = EquipmentDatabase.GetUnitClassLabel(loadout.unitType);
            string costStr = isCommander ? $"Upgrade {s.goldCost}g" : $"{s.goldCost}g";
            string text = $"<b>{loadout.squadName}</b> ({cls}) — <color=#E8C257>{costStr}</color>\n" +
                          $"<color=#B0B0B0>{s.gearSummary}  |  HP {s.maxHP:0}  Str {s.baseStrength:0}  Arm {s.armor:0}  AP {s.armorPiercing * 100f:0}%  Spd {s.moveSpeed:0.0}</color>";

            BloodlinesUIHelper.CreateText(row.transform, "Txt", text, 14, TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                Vector2.zero, Vector2.one, new Vector2(10f, 2f), new Vector2(-10f, -2f), _bodyFont, FontStyle.Normal);
        }

        private static void ClearChildren(Transform parent)
        {
            if (parent == null) return;
            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                Destroy(parent.GetChild(i).gameObject);
            }
        }
    }
}
