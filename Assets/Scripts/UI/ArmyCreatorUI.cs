using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace WarGame
{
    /// <summary>
    /// Bloodlines-styled Army Creator allowing the player to manage presets,
    /// add/duplicate/remove squads within the 1200g / 10-squad limit, and
    /// customize each squad's Weapon, Armor, and Shield/Mount with live stat preview.
    /// </summary>
    public class ArmyCreatorUI : MonoBehaviour
    {
        private BloodlinesUITheme _theme;
        private Font _displayFont;
        private Font _bodyFont;
        private Sprite _white;

        private GameObject _rootObj;
        private BattlePhase _lastPhase = (BattlePhase)(-1);

        // Working state
        private ArmyPreset _workingPreset;
        private int _selectedSquadIdx = -1; // -1 = Commander, 0..N-1 = combat squad
        private string _statusMessage = "";
        private float _statusTimer;

        // Top Bar UI
        private InputField _presetNameInput;
        private Text _budgetText;
        private Text _squadCountText;
        private Text _statusText;
        private StyledButton _deletePresetBtn;
        private StyledButton _playBattleBtn;

        // Left Column UI
        private RectTransform _presetsContent;
        private RectTransform _rosterContent;
        private StyledButton _addInfBtn;
        private StyledButton _addRngBtn;
        private StyledButton _addCavBtn;
        private StyledButton _dupSquadBtn;
        private StyledButton _remSquadBtn;

        // Center Column UI
        private InputField _squadNameInput;
        private Text _squadClassText;
        private Text _squadCostText;
        private readonly StyledButton[] _weaponBtns = new StyledButton[4];
        private readonly StyledButton[] _armorBtns = new StyledButton[3];
        private readonly StyledButton[] _secondaryBtns = new StyledButton[4];
        private Text _gearNoteText;

        // Right Column UI
        private Text _statsBodyText;
        private Image _hpPreviewBar;
        private Image _armorPreviewBar;
        private Image _orgPreviewBar;
        private Image _speedPreviewBar;

        public void Initialize(Transform canvasRoot, BloodlinesUITheme theme)
        {
            _theme = theme;
            Font fallback = ProceduralArt.GetGameFont();
            _displayFont = theme != null && theme.displayFont != null ? theme.displayFont : fallback;
            _bodyFont = theme != null && theme.bodyFont != null ? theme.bodyFont : fallback;
            _white = ProceduralArt.GetWhitePixel();

            BuildUI(canvasRoot);
        }

        private void Update()
        {
            BattleManager mgr = BattleManager.Instance;
            if (mgr == null) return;

            bool active = mgr.Phase == BattlePhase.ArmyCreator;
            _rootObj.SetActive(active);
            if (!active)
            {
                _lastPhase = mgr.Phase;
                return;
            }

            if (_lastPhase != BattlePhase.ArmyCreator)
            {
                LoadFromTargetPreset(mgr);
            }
            _lastPhase = mgr.Phase;

            if (_statusTimer > 0f)
            {
                _statusTimer -= Time.unscaledDeltaTime;
                if (_statusTimer <= 0f)
                {
                    _statusMessage = "";
                    _statusText.text = "";
                }
            }
        }

        private void LoadFromTargetPreset(BattleManager mgr)
        {
            ArmyPreset src = mgr.CreatorTargetPreset ?? mgr.PresetStore.GetDefaultPreset();
            _workingPreset = src.Clone(false);
            _selectedSquadIdx = _workingPreset.squads.Count > 0 ? 0 : -1;
            _presetNameInput.SetTextWithoutNotify(_workingPreset.presetName);
            RefreshAll(mgr);
        }

        private void BuildUI(Transform canvasRoot)
        {
            _rootObj = new GameObject("ArmyCreatorRoot");
            _rootObj.transform.SetParent(canvasRoot, false);
            RectTransform fullRt = _rootObj.AddComponent<RectTransform>();
            fullRt.anchorMin = Vector2.zero;
            fullRt.anchorMax = Vector2.one;
            fullRt.offsetMin = Vector2.zero;
            fullRt.offsetMax = Vector2.zero;

            Image dim = _rootObj.AddComponent<Image>();
            dim.sprite = _white;
            dim.color = new Color(0.04f, 0.03f, 0.03f, 0.78f);

            BuildTopBar(_rootObj.transform);
            BuildLeftColumn(_rootObj.transform);
            BuildCenterColumn(_rootObj.transform);
            BuildRightColumn(_rootObj.transform);

            _rootObj.SetActive(false);
        }

        private void BuildTopBar(Transform root)
        {
            RectTransform bar = BloodlinesUIHelper.CreatePanel(root, "CreatorTopBar", _theme, _white,
                new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(12f, -72f), new Vector2(-12f, -10f), useMainMenuFrame: false, redOutline: true);

            BloodlinesUIHelper.CreateText(bar, "Title", "Army Creator", 32, TextAnchor.MiddleLeft, BloodlinesUIHelper.RedHover,
                new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(18f, 0f), new Vector2(230f, 0f), _displayFont, FontStyle.Normal);

            _presetNameInput = BloodlinesUIHelper.CreateInputField(bar, "PresetNameInput", _theme, _white, _bodyFont,
                "Preset Name...", 16,
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(238f, -20f), new Vector2(510f, 20f));
            _presetNameInput.onEndEdit.AddListener(val =>
            {
                if (_workingPreset != null && !string.IsNullOrWhiteSpace(val))
                    _workingPreset.presetName = val.Trim();
            });

            _budgetText = BloodlinesUIHelper.CreateText(bar, "BudgetText", "Gold: 0 / 1200", 19, TextAnchor.MiddleCenter, BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 0.5f), new Vector2(0f, 1f), new Vector2(520f, -6f), new Vector2(735f, 0f), _bodyFont, FontStyle.Bold);

            _squadCountText = BloodlinesUIHelper.CreateText(bar, "SquadCountText", "Squads: 0 / 10", 16, TextAnchor.MiddleCenter, BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 0f), new Vector2(0f, 0.5f), new Vector2(520f, 4f), new Vector2(735f, 0f), _bodyFont, FontStyle.Normal);

            _statusText = BloodlinesUIHelper.CreateText(bar, "StatusText", "", 15, TextAnchor.MiddleLeft, BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(745f, 0f), new Vector2(-640f, 0f), _bodyFont, FontStyle.Italic);

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;

            BloodlinesUIHelper.CreateButton(bar, "NewBtn", "New", 15, _bodyFont, b1, _white, false,
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-630f, -20f), new Vector2(-556f, 20f),
                OnNewPresetClicked);

            BloodlinesUIHelper.CreateButton(bar, "CopyBtn", "Copy", 15, _bodyFont, b1, _white, false,
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-548f, -20f), new Vector2(-470f, 20f),
                OnCopyPresetClicked);

            BloodlinesUIHelper.CreateButton(bar, "SaveBtn", "Save", 15, _bodyFont, b1, _white, false,
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-462f, -20f), new Vector2(-382f, 20f),
                OnSavePresetClicked);

            _deletePresetBtn = BloodlinesUIHelper.CreateButton(bar, "DeleteBtn", "Delete", 15, _bodyFont, b1, _white, false,
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-374f, -20f), new Vector2(-290f, 20f),
                OnDeletePresetClicked);

            _playBattleBtn = BloodlinesUIHelper.CreateButton(bar, "PlayBtn", "Deploy Battle", 22, _displayFont, b3, _white, true,
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-280f, -22f), new Vector2(-112f, 22f),
                OnDeployClicked);

            BloodlinesUIHelper.CreateButton(bar, "MenuBtn", "Menu", 15, _bodyFont, b1, _white, false,
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-102f, -20f), new Vector2(-16f, 20f),
                () => BattleManager.Instance?.OpenMainMenu());
        }

        private void BuildLeftColumn(Transform root)
        {
            RectTransform col = BloodlinesUIHelper.CreatePanel(root, "LeftCol", _theme, _white,
                new Vector2(0f, 0f), new Vector2(0f, 1f),
                new Vector2(12f, 14f), new Vector2(430f, -82f), useMainMenuFrame: false);

            // Top: Presets Library
            BloodlinesUIHelper.CreateNoticeHeader(col, "PresetsHdr", "Saved Presets", _theme, _white, _displayFont,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, -44f), new Vector2(-10f, -8f), 20);

            BloodlinesUIHelper.CreateScrollView(col, "PresetsScroll", 6f,
                new Vector2(0f, 0.67f), new Vector2(1f, 1f), new Vector2(12f, 6f), new Vector2(-12f, -50f),
                out _presetsContent);

            // Middle: Current Army Roster
            BloodlinesUIHelper.CreateNoticeHeader(col, "RosterHdr", "Army Roster", _theme, _white, _displayFont,
                new Vector2(0f, 0.67f), new Vector2(1f, 0.67f), new Vector2(10f, -38f), new Vector2(-10f, -2f), 20);

            BloodlinesUIHelper.CreateScrollView(col, "RosterScroll", 6f,
                new Vector2(0f, 0f), new Vector2(1f, 0.67f), new Vector2(12f, 108f), new Vector2(-12f, -44f),
                out _rosterContent);

            // Bottom: Add / Duplicate / Remove squad buttons
            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            _addInfBtn = BloodlinesUIHelper.CreateButton(col, "AddInf", "+ Footmen", 14, _bodyFont, b1, _white, false,
                new Vector2(0f, 0f), new Vector2(0.33f, 0f), new Vector2(12f, 56f), new Vector2(-3f, 98f),
                () => AddSquad(UnitType.Infantry));

            _addRngBtn = BloodlinesUIHelper.CreateButton(col, "AddRng", "+ Ranged", 14, _bodyFont, b1, _white, false,
                new Vector2(0.33f, 0f), new Vector2(0.67f, 0f), new Vector2(3f, 56f), new Vector2(-3f, 98f),
                () => AddSquad(UnitType.Archers));

            _addCavBtn = BloodlinesUIHelper.CreateButton(col, "AddCav", "+ Horsemen", 14, _bodyFont, b1, _white, false,
                new Vector2(0.67f, 0f), new Vector2(1f, 0f), new Vector2(3f, 56f), new Vector2(-12f, 98f),
                () => AddSquad(UnitType.Cavalry));

            _dupSquadBtn = BloodlinesUIHelper.CreateButton(col, "DupSquad", "Duplicate Squad", 14, _bodyFont, b1, _white, false,
                new Vector2(0f, 0f), new Vector2(0.5f, 0f), new Vector2(12f, 12f), new Vector2(-4f, 50f),
                DuplicateSelectedSquad);

            _remSquadBtn = BloodlinesUIHelper.CreateButton(col, "RemSquad", "Remove Squad", 14, _bodyFont, b1, _white, false,
                new Vector2(0.5f, 0f), new Vector2(1f, 0f), new Vector2(4f, 12f), new Vector2(-12f, 50f),
                RemoveSelectedSquad);
        }

        private void BuildCenterColumn(Transform root)
        {
            RectTransform col = BloodlinesUIHelper.CreatePanel(root, "CenterCol", _theme, _white,
                new Vector2(0f, 0f), new Vector2(1f, 1f),
                new Vector2(442f, 14f), new Vector2(-442f, -82f), useMainMenuFrame: false);

            BloodlinesUIHelper.CreateNoticeHeader(col, "CompHdr", "Squad Gear Composer", _theme, _white, _displayFont,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(12f, -46f), new Vector2(-12f, -8f), 24);

            // Squad Name + Class + Cost
            BloodlinesUIHelper.CreateText(col, "NameLbl", "Squad Name:", 16, TextAnchor.MiddleLeft, BloodlinesUIHelper.MutedGrey,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(20f, -96f), new Vector2(140f, -56f), _bodyFont, FontStyle.Normal);

            _squadNameInput = BloodlinesUIHelper.CreateInputField(col, "SquadNameInput", _theme, _white, _bodyFont,
                "Squad Name...", 17,
                new Vector2(0f, 1f), new Vector2(0.58f, 1f), new Vector2(142f, -98f), new Vector2(-8f, -56f));
            _squadNameInput.onEndEdit.AddListener(val =>
            {
                SquadLoadout sel = GetSelectedLoadout();
                if (sel != null && !string.IsNullOrWhiteSpace(val))
                {
                    sel.squadName = val.Trim();
                    RefreshRosterList();
                }
            });

            _squadClassText = BloodlinesUIHelper.CreateText(col, "ClassLbl", "Footmen", 18, TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                new Vector2(0.59f, 1f), new Vector2(0.80f, 1f), new Vector2(0f, -98f), new Vector2(0f, -56f), _bodyFont, FontStyle.Bold);

            _squadCostText = BloodlinesUIHelper.CreateText(col, "CostLbl", "145g", 20, TextAnchor.MiddleRight, BloodlinesUIHelper.GoldAccent,
                new Vector2(0.80f, 1f), new Vector2(1f, 1f), new Vector2(0f, -98f), new Vector2(-22f, -56f), _bodyFont, FontStyle.Bold);

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;

            // Slot 1: Weapon
            BloodlinesUIHelper.CreateText(col, "WepHdr", "1. Primary Weapon", 22, TextAnchor.MiddleLeft, BloodlinesUIHelper.RedHover,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(20f, -148f), new Vector2(-20f, -112f), _displayFont, FontStyle.Normal);
            for (int i = 0; i < 4; i++)
            {
                int idx = i;
                float xMin = 0.02f + i * 0.245f;
                float xMax = xMin + 0.23f;
                _weaponBtns[i] = BloodlinesUIHelper.CreateButton(col, $"WepBtn_{i}", "", 14, _bodyFont, b1, _white, false,
                    new Vector2(xMin, 1f), new Vector2(xMax, 1f), new Vector2(0f, -222f), new Vector2(0f, -152f),
                    () => OnWeaponClicked(idx));
            }

            // Slot 2: Armor
            BloodlinesUIHelper.CreateText(col, "ArmHdr", "2. Armor", 22, TextAnchor.MiddleLeft, BloodlinesUIHelper.RedHover,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(20f, -278f), new Vector2(-20f, -242f), _displayFont, FontStyle.Normal);
            for (int i = 0; i < 3; i++)
            {
                int idx = i;
                float xMin = 0.02f + i * 0.325f;
                float xMax = xMin + 0.31f;
                _armorBtns[i] = BloodlinesUIHelper.CreateButton(col, $"ArmBtn_{i}", "", 14, _bodyFont, b1, _white, false,
                    new Vector2(xMin, 1f), new Vector2(xMax, 1f), new Vector2(0f, -352f), new Vector2(0f, -282f),
                    () => OnArmorClicked(idx));
            }

            // Slot 3: Shield / Mount
            BloodlinesUIHelper.CreateText(col, "SecHdr", "3. Shield / Mount", 22, TextAnchor.MiddleLeft, BloodlinesUIHelper.RedHover,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(20f, -408f), new Vector2(-20f, -372f), _displayFont, FontStyle.Normal);
            for (int i = 0; i < 4; i++)
            {
                int idx = i;
                float xMin = 0.02f + i * 0.245f;
                float xMax = xMin + 0.23f;
                _secondaryBtns[i] = BloodlinesUIHelper.CreateButton(col, $"SecBtn_{i}", "", 14, _bodyFont, b1, _white, false,
                    new Vector2(xMin, 1f), new Vector2(xMax, 1f), new Vector2(0f, -482f), new Vector2(0f, -412f),
                    () => OnSecondaryClicked(idx));
            }

            // Gear Notes Box
            RectTransform noteBox = BloodlinesUIHelper.CreatePanel(col, "GearNoteBox", _theme, _white,
                new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(18f, 18f), new Vector2(-18f, -504f), false);
            _gearNoteText = BloodlinesUIHelper.CreateText(noteBox, "GearNoteText", "", 15, TextAnchor.UpperLeft, BloodlinesUIHelper.MainWhite,
                Vector2.zero, Vector2.one, new Vector2(16f, 14f), new Vector2(-16f, -14f), _bodyFont, FontStyle.Normal);
        }

        private void BuildRightColumn(Transform root)
        {
            RectTransform col = BloodlinesUIHelper.CreatePanel(root, "RightCol", _theme, _white,
                new Vector2(1f, 0f), new Vector2(1f, 1f),
                new Vector2(-430f, 14f), new Vector2(-12f, -82f), useMainMenuFrame: false);

            BloodlinesUIHelper.CreateNoticeHeader(col, "StatsHdr", "Squad Stats Preview", _theme, _white, _displayFont,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, -44f), new Vector2(-10f, -8f), 22);

            BloodlinesUIHelper.CreateText(col, "Bar1Lbl", "Hit Points (Manpower)", 14, TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(16f, -76f), new Vector2(-16f, -52f), _bodyFont, FontStyle.Bold);
            _hpPreviewBar = BloodlinesUIHelper.CreateProgressBar(col, "HpBar", _theme, _white,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(16f, -94f), new Vector2(-16f, -76f), false, Color.white);

            BloodlinesUIHelper.CreateText(col, "Bar2Lbl", "Armor Mitigation", 14, TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(16f, -124f), new Vector2(-16f, -100f), _bodyFont, FontStyle.Bold);
            _armorPreviewBar = BloodlinesUIHelper.CreateProgressBar(col, "ArmBar", _theme, _white,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(16f, -142f), new Vector2(-16f, -124f), true, BloodlinesUIHelper.GoldAccent);

            BloodlinesUIHelper.CreateText(col, "Bar3Lbl", "Organisation (Morale)", 14, TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(16f, -172f), new Vector2(-16f, -148f), _bodyFont, FontStyle.Bold);
            _orgPreviewBar = BloodlinesUIHelper.CreateProgressBar(col, "OrgBar", _theme, _white,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(16f, -190f), new Vector2(-16f, -172f), true, BloodlinesUIHelper.OrgCyanTint);

            BloodlinesUIHelper.CreateText(col, "Bar4Lbl", "Mobility (Speed)", 14, TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(16f, -220f), new Vector2(-16f, -196f), _bodyFont, FontStyle.Bold);
            _speedPreviewBar = BloodlinesUIHelper.CreateProgressBar(col, "SpdBar", _theme, _white,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(16f, -238f), new Vector2(-16f, -220f), true, new Color(0.55f, 0.90f, 0.55f, 1f));

            _statsBodyText = BloodlinesUIHelper.CreateText(col, "StatsBody", "", 15, TextAnchor.UpperLeft, BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(18f, 16f), new Vector2(-18f, -254f), _bodyFont, FontStyle.Normal);
        }

        private SquadLoadout GetSelectedLoadout()
        {
            if (_workingPreset == null) return null;
            if (_selectedSquadIdx < 0) return _workingPreset.commander;
            if (_selectedSquadIdx >= 0 && _selectedSquadIdx < _workingPreset.squads.Count)
                return _workingPreset.squads[_selectedSquadIdx];
            return _workingPreset.commander;
        }

        private void RefreshAll(BattleManager mgr)
        {
            RefreshTopBar(mgr);
            RefreshPresetsList(mgr);
            RefreshRosterList();
            RefreshComposerAndStats();
        }

        private void RefreshTopBar(BattleManager mgr)
        {
            if (_workingPreset == null) return;
            int totalGold = EquipmentDatabase.ComputePresetGoldCost(_workingPreset);
            int count = _workingPreset.squads.Count;
            bool overBudget = totalGold > EquipmentDatabase.DefaultGoldBudget;
            bool validCount = count >= 1 && count <= EquipmentDatabase.MaxCombatSquads;

            _budgetText.text = $"Gold: {totalGold} / {EquipmentDatabase.DefaultGoldBudget}";
            _budgetText.color = overBudget ? BloodlinesUIHelper.RedHover : BloodlinesUIHelper.GoldAccent;

            _squadCountText.text = $"Combat Squads: {count} / {EquipmentDatabase.MaxCombatSquads}";
            _squadCountText.color = validCount ? BloodlinesUIHelper.MainWhite : BloodlinesUIHelper.RedHover;

            _deletePresetBtn.button.interactable = !_workingPreset.isBuiltIn;
            _playBattleBtn.button.interactable = !overBudget && validCount;
        }

        private void RefreshPresetsList(BattleManager mgr)
        {
            ClearChildren(_presetsContent);
            List<ArmyPreset> all = mgr.PresetStore.GetAllPresets();
            BloodlinesButtonSprites b2 = _theme != null ? _theme.button2 : default;

            for (int i = 0; i < all.Count; i++)
            {
                ArmyPreset p = all[i];
                int g = EquipmentDatabase.ComputePresetGoldCost(p);
                string tag = p.isBuiltIn ? "Built-in" : "Custom";
                bool active = _workingPreset != null && p.id == _workingPreset.id;

                StyledButton btn = BloodlinesUIHelper.CreateButton(_presetsContent, $"Pre_{i}",
                    $"{p.presetName}  <color=#C0C0C0>({tag}, {p.squads.Count} sq, {g}g)</color>",
                    14, _bodyFont, b2, _white, active, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                    () =>
                    {
                        _workingPreset = p.Clone(false);
                        _selectedSquadIdx = _workingPreset.squads.Count > 0 ? 0 : -1;
                        _presetNameInput.SetTextWithoutNotify(_workingPreset.presetName);
                        RefreshAll(BattleManager.Instance);
                    });
                btn.button.gameObject.AddComponent<LayoutElement>().preferredHeight = 40f;
            }
        }

        private void RefreshRosterList()
        {
            ClearChildren(_rosterContent);
            if (_workingPreset == null) return;
            BloodlinesButtonSprites b2 = _theme != null ? _theme.button2 : default;

            // Commander row (-1)
            if (_workingPreset.commander != null)
            {
                ComputedSquadStats cs = EquipmentDatabase.ComputeStats(_workingPreset.commander);
                string cmdLabel = $"[CMD] {_workingPreset.commander.squadName} — <color=#E8C257>+{cs.goldCost}g</color>\n<size=12>{cs.gearSummary}</size>";
                StyledButton cmdBtn = BloodlinesUIHelper.CreateButton(_rosterContent, "CmdRow", cmdLabel, 14, _bodyFont,
                    b2, _white, _selectedSquadIdx == -1, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                    () =>
                    {
                        _selectedSquadIdx = -1;
                        RefreshRosterList();
                        RefreshComposerAndStats();
                    });
                cmdBtn.button.gameObject.AddComponent<LayoutElement>().preferredHeight = 50f;
            }

            // Combat squads (0..N-1)
            for (int i = 0; i < _workingPreset.squads.Count; i++)
            {
                int idx = i;
                SquadLoadout sl = _workingPreset.squads[i];
                ComputedSquadStats ss = EquipmentDatabase.ComputeStats(sl);
                string cls = EquipmentDatabase.GetUnitClassLabel(sl.unitType);
                string label = $"{sl.squadName} ({cls}) — <color=#E8C257>{ss.goldCost}g</color>\n<size=12>{ss.gearSummary}</size>";

                StyledButton sqBtn = BloodlinesUIHelper.CreateButton(_rosterContent, $"SquadRow_{i}", label, 14, _bodyFont,
                    b2, _white, _selectedSquadIdx == idx, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                    () =>
                    {
                        _selectedSquadIdx = idx;
                        RefreshRosterList();
                        RefreshComposerAndStats();
                    });
                sqBtn.button.gameObject.AddComponent<LayoutElement>().preferredHeight = 50f;
            }

            bool canAdd = _workingPreset.squads.Count < EquipmentDatabase.MaxCombatSquads;
            _addInfBtn.button.interactable = canAdd;
            _addRngBtn.button.interactable = canAdd;
            _addCavBtn.button.interactable = canAdd;
            _dupSquadBtn.button.interactable = canAdd && _selectedSquadIdx >= 0;
            _remSquadBtn.button.interactable = _selectedSquadIdx >= 0 && _workingPreset.squads.Count > 1;
        }

        private void RefreshComposerAndStats()
        {
            SquadLoadout sel = GetSelectedLoadout();
            if (sel == null) return;

            EquipmentDatabase.SanitizeLoadout(sel);
            ComputedSquadStats stats = EquipmentDatabase.ComputeStats(sel);

            _squadNameInput.SetTextWithoutNotify(sel.squadName);
            _squadClassText.text = EquipmentDatabase.GetUnitClassLabel(sel.unitType);
            _squadCostText.text = sel.unitType == UnitType.Commander
                ? $"Base Free (+{stats.goldCost}g)"
                : $"{stats.goldCost}g";

            // Weapons
            WeaponType[] weapons = EquipmentDatabase.GetWeaponsFor(sel.unitType);
            for (int i = 0; i < _weaponBtns.Length; i++)
            {
                bool active = i < weapons.Length;
                _weaponBtns[i].button.gameObject.SetActive(active);
                if (!active) continue;

                WeaponType w = weapons[i];
                int cost = EquipmentDatabase.GetWeaponCost(w);
                string costStr = cost > 0 ? $"\n<color=#E8C257>+{cost}g</color>" : "\n<color=#A0A0A0>Base</color>";
                _weaponBtns[i].label.text = EquipmentDatabase.GetWeaponName(w) + costStr;
                BloodlinesUIHelper.SetButtonActiveStyle(_weaponBtns[i], _white, sel.weapon == w);
            }

            // Armors
            ArmorType[] armors = EquipmentDatabase.GetArmorsFor(sel.unitType);
            for (int i = 0; i < _armorBtns.Length; i++)
            {
                ArmorType a = armors[i];
                int cost = EquipmentDatabase.GetArmorCost(a);
                string costStr = cost > 0 ? $"\n<color=#E8C257>+{cost}g</color>" : "\n<color=#A0A0A0>Base</color>";
                _armorBtns[i].label.text = EquipmentDatabase.GetArmorName(a) + costStr;
                BloodlinesUIHelper.SetButtonActiveStyle(_armorBtns[i], _white, sel.armor == a);
            }

            // Secondaries
            SecondaryType[] secs = EquipmentDatabase.GetSecondariesFor(sel.unitType);
            for (int i = 0; i < _secondaryBtns.Length; i++)
            {
                bool active = i < secs.Length;
                _secondaryBtns[i].button.gameObject.SetActive(active);
                if (!active) continue;

                SecondaryType sc = secs[i];
                bool compat = EquipmentDatabase.IsSecondaryCompatible(sel.unitType, sel.weapon, sc);
                _secondaryBtns[i].button.interactable = compat;
                int cost = EquipmentDatabase.GetSecondaryCost(sc);
                string costStr = !compat
                    ? "\n<color=#777777>Incompatible</color>"
                    : (cost > 0 ? $"\n<color=#E8C257>+{cost}g</color>" : "\n<color=#A0A0A0>Base</color>");
                _secondaryBtns[i].label.text = EquipmentDatabase.GetSecondaryName(sc) + costStr;
                BloodlinesUIHelper.SetButtonActiveStyle(_secondaryBtns[i], _white, compat && sel.secondary == sc);
            }

            // Tactical Notes
            string rangedNote = stats.attackRange > 0.1f
                ? $"Fires to {stats.attackRange:0}u every {stats.fireCooldown:0.1f}s" + (stats.isMounted ? " (360° mounted skirmish)" : "")
                : "Melee combat squad";
            _gearNoteText.text =
                $"<b>Weapon Trait:</b> {EquipmentDatabase.GetWeaponNote(sel.weapon)}\n" +
                $"<b>Role & Forest:</b> {rangedNote} | Forest Speed: {stats.forestSpeedMult * 100f:0}%, Combat: {stats.forestCombatMult * 100f:0}%\n" +
                $"<b>Shield Rule:</b> Frontal Shield Block applies only to Front impacts; Flanking & Rear strikes bypass shields!";

            // Live Stats Preview
            _hpPreviewBar.fillAmount = Mathf.Clamp01(stats.maxHP / 160f);
            _armorPreviewBar.fillAmount = Mathf.Clamp01(stats.armor / 90f);
            _orgPreviewBar.fillAmount = Mathf.Clamp01(stats.maxOrg / 135f);
            _speedPreviewBar.fillAmount = Mathf.Clamp01(stats.moveSpeed / 7.2f);

            string rangeLine = stats.attackRange > 0.1f
                ? $"Ranged Power: {stats.baseStrength:0.0}  |  Range: {stats.attackRange:0}u  |  Reload: {stats.fireCooldown:0.1f}s"
                : "Ranged Power: None (Melee Squad)";

            _statsBodyText.text =
                $"<b>HP (Manpower):</b> {stats.maxHP:0}\n" +
                $"<b>Melee Strength:</b> {stats.meleeStrength:0.0}   |   <b>Charge:</b> {stats.chargeBonus:0.2}x\n" +
                $"<b>{rangeLine}</b>\n" +
                $"<b>Armor Rating:</b> {stats.armor:0}   |   <b>Armor-Piercing:</b> {stats.armorPiercing * 100f:0}%\n" +
                $"<b>Frontal Shield Block:</b> Melee {stats.shieldBlockMelee * 100f:0}%  |  Arrows {stats.shieldBlockRanged * 100f:0}%\n" +
                $"<b>Anti-Cavalry Bonus:</b> {(stats.antiCavalryBonus > 1.05f ? "+45% vs Mounted + Charge Brace" : "Standard")}\n" +
                $"<b>Organisation:</b> {stats.maxOrg:0}   |   <b>Vision Range:</b> {stats.visionRange:0}u\n" +
                $"<b>Move Speed:</b> {stats.moveSpeed:0.1} u/s   |   <b>Turn:</b> {stats.turnSpeedDeg:0}°/s";
        }

        private void OnWeaponClicked(int idx)
        {
            SquadLoadout sel = GetSelectedLoadout();
            if (sel == null) return;
            WeaponType[] weapons = EquipmentDatabase.GetWeaponsFor(sel.unitType);
            if (idx < 0 || idx >= weapons.Length) return;

            sel.weapon = weapons[idx];
            EquipmentDatabase.SanitizeLoadout(sel);
            RefreshTopBar(BattleManager.Instance);
            RefreshRosterList();
            RefreshComposerAndStats();
        }

        private void OnArmorClicked(int idx)
        {
            SquadLoadout sel = GetSelectedLoadout();
            if (sel == null) return;
            ArmorType[] armors = EquipmentDatabase.GetArmorsFor(sel.unitType);
            if (idx < 0 || idx >= armors.Length) return;

            sel.armor = armors[idx];
            RefreshTopBar(BattleManager.Instance);
            RefreshRosterList();
            RefreshComposerAndStats();
        }

        private void OnSecondaryClicked(int idx)
        {
            SquadLoadout sel = GetSelectedLoadout();
            if (sel == null) return;
            SecondaryType[] secs = EquipmentDatabase.GetSecondariesFor(sel.unitType);
            if (idx < 0 || idx >= secs.Length) return;
            if (!EquipmentDatabase.IsSecondaryCompatible(sel.unitType, sel.weapon, secs[idx])) return;

            sel.secondary = secs[idx];
            RefreshTopBar(BattleManager.Instance);
            RefreshRosterList();
            RefreshComposerAndStats();
        }

        private void AddSquad(UnitType type)
        {
            if (_workingPreset == null || _workingPreset.squads.Count >= EquipmentDatabase.MaxCombatSquads) return;
            int idx = _workingPreset.squads.Count + 1;
            string defaultName = $"{idx}. {EquipmentDatabase.GetUnitClassLabel(type)}";
            _workingPreset.squads.Add(EquipmentDatabase.CreateDefaultLoadout(type, defaultName));
            _selectedSquadIdx = _workingPreset.squads.Count - 1;
            RefreshAll(BattleManager.Instance);
        }

        private void DuplicateSelectedSquad()
        {
            if (_workingPreset == null || _workingPreset.squads.Count >= EquipmentDatabase.MaxCombatSquads) return;
            if (_selectedSquadIdx < 0 || _selectedSquadIdx >= _workingPreset.squads.Count) return;

            SquadLoadout clone = _workingPreset.squads[_selectedSquadIdx].Clone();
            clone.squadName = $"{clone.squadName} II";
            _workingPreset.squads.Add(clone);
            _selectedSquadIdx = _workingPreset.squads.Count - 1;
            RefreshAll(BattleManager.Instance);
        }

        private void RemoveSelectedSquad()
        {
            if (_workingPreset == null || _workingPreset.squads.Count <= 1) return;
            if (_selectedSquadIdx < 0 || _selectedSquadIdx >= _workingPreset.squads.Count) return;

            _workingPreset.squads.RemoveAt(_selectedSquadIdx);
            _selectedSquadIdx = Mathf.Clamp(_selectedSquadIdx, 0, _workingPreset.squads.Count - 1);
            RefreshAll(BattleManager.Instance);
        }

        private void OnNewPresetClicked()
        {
            BattleManager mgr = BattleManager.Instance;
            if (mgr == null) return;
            _workingPreset = mgr.PresetStore.CreateBlankCustomPreset("Custom Warhost");
            _selectedSquadIdx = 0;
            _presetNameInput.SetTextWithoutNotify(_workingPreset.presetName);
            SetStatus("Created new custom preset.");
            RefreshAll(mgr);
        }

        private void OnCopyPresetClicked()
        {
            BattleManager mgr = BattleManager.Instance;
            if (mgr == null || _workingPreset == null) return;
            _workingPreset = _workingPreset.Clone(asCustom: true);
            _presetNameInput.SetTextWithoutNotify(_workingPreset.presetName);
            SetStatus("Duplicated preset as custom draft.");
            RefreshAll(mgr);
        }

        private void OnSavePresetClicked()
        {
            BattleManager mgr = BattleManager.Instance;
            if (mgr == null || _workingPreset == null) return;

            if (!string.IsNullOrWhiteSpace(_presetNameInput.text))
                _workingPreset.presetName = _presetNameInput.text.Trim();

            bool wasBuiltIn = _workingPreset.isBuiltIn;
            ArmyPreset saved = mgr.PresetStore.SaveCustomPreset(_workingPreset);
            _workingPreset = saved.Clone(false);
            _presetNameInput.SetTextWithoutNotify(_workingPreset.presetName);

            SetStatus(wasBuiltIn
                ? $"Saved copy as custom preset '{_workingPreset.presetName}'."
                : $"Saved preset '{_workingPreset.presetName}'.");
            RefreshAll(mgr);
        }

        private void OnDeletePresetClicked()
        {
            BattleManager mgr = BattleManager.Instance;
            if (mgr == null || _workingPreset == null || _workingPreset.isBuiltIn) return;

            string deletedName = _workingPreset.presetName;
            mgr.PresetStore.DeleteCustomPreset(_workingPreset.id);
            _workingPreset = mgr.PresetStore.GetDefaultPreset();
            _selectedSquadIdx = 0;
            _presetNameInput.SetTextWithoutNotify(_workingPreset.presetName);
            SetStatus($"Deleted '{deletedName}'.");
            RefreshAll(mgr);
        }

        private void OnDeployClicked()
        {
            BattleManager mgr = BattleManager.Instance;
            if (mgr == null || _workingPreset == null) return;

            int gold = EquipmentDatabase.ComputePresetGoldCost(_workingPreset);
            if (gold > EquipmentDatabase.DefaultGoldBudget)
            {
                SetStatus($"Over {EquipmentDatabase.DefaultGoldBudget}g budget! Remove gear or squads.");
                return;
            }
            if (_workingPreset.squads.Count == 0 || _workingPreset.squads.Count > EquipmentDatabase.MaxCombatSquads)
            {
                SetStatus("Army must have 1 to 10 combat squads.");
                return;
            }

            if (!string.IsNullOrWhiteSpace(_presetNameInput.text))
                _workingPreset.presetName = _presetNameInput.text.Trim();

            if (!_workingPreset.isBuiltIn)
            {
                _workingPreset = mgr.PresetStore.SaveCustomPreset(_workingPreset).Clone(false);
            }

            mgr.StartDeploymentWithPreset(_workingPreset);
        }

        private void SetStatus(string msg)
        {
            _statusMessage = msg;
            _statusTimer = 4f;
            if (_statusText != null) _statusText.text = msg;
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
