using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace WarGame
{
    /// <summary>
    /// In-battle Bloodlines HUD (core init, update loop, scrollable Army Roster,
    /// Bottom Squad & Gear Inspector, and Right Terrain/Dispatch Panel).
    /// Top bar, Balance-of-Power bar, auto-pause banner, Outcome Modal, Audio Modal,
    /// and Tactical Pause Menu live in partial files.
    /// </summary>
    public partial class BattleHUD : MonoBehaviour
    {
        private BattleInputController _input;
        private CameraController2D _camCtrl;
        private BloodlinesUITheme _theme;
        private Font _displayFont;
        private Font _bodyFont;
        private Sprite _white;

        public Transform CanvasTransform { get; private set; }

        private GameObject _battleHudRoot;

        // Left Roster (supports up to 11 squads: 1 Commander + 10 combat squads inside ScrollRect)
        private class RosterRowUI
        {
            public int squadId;
            public StyledButton card;
            public Text title;
            public Text status;
            public Image hpFill;
            public Image orgFill;
        }
        private readonly List<RosterRowUI> _rosterRows = new List<RosterRowUI>();
        private RectTransform _rosterContent;

        // Bottom Bar
        private Text _selectedTitle;
        private Text _selectedStats;
        private StyledButton _splitBtn;
        private StyledButton _mergeBtn;
        private StyledButton _stanceHoldBtn;
        private StyledButton _stanceAdvBtn;
        private StyledButton _stanceRetBtn;
        private StyledButton _areaSdBtn;
        private StyledButton _areaProtectBtn;
        private GameObject _startBattleBtnObj;

        // Right Panel
        private Text _terrainTitle;
        private Text _terrainDesc;
        private Text _dispatchText;
        private RectTransform _dispatchScrollContent;
        private string _lastDispatchRendered;
        private Text _controlsBodyText;

        // Audio Settings Modal (shared across Main Menu & Battle via PR #12 partial)
        private GameObject _settingsModalRoot;
        private Text _trackNameText;
        private Slider _musicSlider;
        private Text _musicPctText;
        private Image _musicMuteIcon;
        private Slider _sfxSlider;
        private Text _sfxPctText;
        private Image _sfxMuteIcon;

        private bool _modalDismissed;
        private BattlePhase _lastPhase = (BattlePhase)(-1);

        public void Initialize(BattleInputController input, CameraController2D camCtrl, BloodlinesUITheme theme = null)
        {
            _input = input;
            _camCtrl = camCtrl;
            _theme = theme != null ? theme : BloodlinesUITheme.LoadTheme();

            Font fallback = ProceduralArt.GetGameFont();
            _displayFont = _theme != null && _theme.displayFont != null ? _theme.displayFont : fallback;
            _bodyFont = _theme != null && _theme.bodyFont != null ? _theme.bodyFont : fallback;
            _white = ProceduralArt.GetWhitePixel();

            GameObject canvasGo = new GameObject("BattleCanvas");
            canvasGo.transform.SetParent(transform, false);
            Canvas canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;

            CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = UiScaleController.BaseReferenceResolution;
            scaler.matchWidthOrHeight = 0.5f;

            canvasGo.AddComponent<GraphicRaycaster>();
            CanvasTransform = canvasGo.transform;

            _battleHudRoot = new GameObject("InBattleHUDRoot");
            _battleHudRoot.transform.SetParent(CanvasTransform, false);
            RectTransform hudRt = _battleHudRoot.AddComponent<RectTransform>();
            hudRt.anchorMin = Vector2.zero;
            hudRt.anchorMax = Vector2.one;
            hudRt.offsetMin = Vector2.zero;
            hudRt.offsetMax = Vector2.zero;

            BuildTopBar(_battleHudRoot.transform);
            BuildBalanceOfPowerBar(_battleHudRoot.transform);
            BuildAutoPauseBanner(_battleHudRoot.transform);
            BuildLeftRoster(_battleHudRoot.transform);
            BuildRightPanel(_battleHudRoot.transform);
            BuildBottomBar(_battleHudRoot.transform);
            BuildOutcomeModal(_battleHudRoot.transform);

            // Audio modal & tactical pause menu live directly on Canvas so they layer cleanly
            BuildAudioSettingsModal(CanvasTransform);
            BuildTacticalPauseMenu(CanvasTransform);
        }

        public void ToggleAudioSettings()
        {
            if (_settingsModalRoot != null)
            {
                _settingsModalRoot.SetActive(!_settingsModalRoot.activeSelf);
                if (_settingsModalRoot.activeSelf)
                {
                    _settingsModalRoot.transform.SetAsLastSibling();
                }
            }
        }

        private void Update()
        {
            BattleManager mgr = BattleManager.Instance;
            if (mgr == null) return;

            bool showBattleHud = mgr.Phase == BattlePhase.Deployment ||
                                 mgr.Phase == BattlePhase.Battle ||
                                 mgr.Phase == BattlePhase.Victory ||
                                 mgr.Phase == BattlePhase.Defeat;

            if (_lastPhase != mgr.Phase && mgr.Phase == BattlePhase.Deployment)
            {
                _modalDismissed = false;
            }
            _lastPhase = mgr.Phase;

            _battleHudRoot.SetActive(showBattleHud);
            if (!showBattleHud && _pauseMenuRoot != null && _pauseMenuRoot.activeSelf)
                _pauseMenuRoot.SetActive(false);

            RefreshAudioSettingsModal(mgr);
            UpdateBattleTutorial(mgr);

            if (!showBattleHud) return;

            RefreshTopBar(mgr);
            RefreshBalanceOfPowerBar(mgr);
            RefreshAutoPauseBanner(mgr);
            RefreshRoster(mgr);
            RefreshBottomBar(mgr);
            RefreshRightPanel(mgr);
            RefreshOutcomeModal(mgr);
        }

        private void BuildLeftRoster(Transform root)
        {
            RectTransform panel = BloodlinesUIHelper.CreatePanel(root, "LeftRoster", _theme, _white,
                new Vector2(0f, 0f), new Vector2(0f, 1f),
                new Vector2(6f, 128f), new Vector2(274f, -64f), useMainMenuFrame: false);

            BloodlinesUIHelper.CreateNoticeHeader(panel, "Header", "Army Roster", _theme, _white, _displayFont,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(8f, -40f), new Vector2(-8f, -6f), 21);

            BloodlinesUIHelper.CreateScrollView(panel, "RosterScroll", 6f,
                new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(10f, 10f), new Vector2(-10f, -46f),
                out _rosterContent);

            EnsureRosterRowCount(EquipmentDatabase.MaxCombatSquads + 1);
        }

        private void EnsureRosterRowCount(int needed)
        {
            BloodlinesButtonSprites b2 = _theme != null ? _theme.button2 : default;
            while (_rosterRows.Count < needed)
            {
                int slotIdx = _rosterRows.Count;
                StyledButton cardBtn = BloodlinesUIHelper.CreateButton(_rosterContent, $"RosterSlot_{slotIdx}", "", 14, _bodyFont,
                    b2, _white, false, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                    () => OnRosterSlotClicked(slotIdx));

                LayoutElement le = cardBtn.button.gameObject.AddComponent<LayoutElement>();
                le.preferredHeight = 76f;

                RectTransform rt = cardBtn.button.GetComponent<RectTransform>();

                Text title = BloodlinesUIHelper.CreateText(rt, "Title", "", 15, TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                    new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, -26f), new Vector2(-10f, -4f),
                    _bodyFont, FontStyle.Bold, protectOverflow: true);

                Text status = BloodlinesUIHelper.CreateText(rt, "Status", "", 12, TextAnchor.MiddleLeft, BloodlinesUIHelper.MutedGrey,
                    new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, -46f), new Vector2(-10f, -26f),
                    _bodyFont, FontStyle.Normal, protectOverflow: true);

                Image hpFill = BloodlinesUIHelper.CreateProgressBar(rt, "HPBar", _theme, _white,
                    new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(10f, 16f), new Vector2(-10f, 24f),
                    isSegmented: false, fillTint: Color.white);
                Image orgFill = BloodlinesUIHelper.CreateProgressBar(rt, "OrgBar", _theme, _white,
                    new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(10f, 6f), new Vector2(-10f, 14f),
                    isSegmented: true, fillTint: BloodlinesUIHelper.OrgCyanTint);

                _rosterRows.Add(new RosterRowUI
                {
                    squadId = -1,
                    card = cardBtn,
                    title = title,
                    status = status,
                    hpFill = hpFill,
                    orgFill = orgFill
                });
            }
        }

        private void BuildRightPanel(Transform root)
        {
            RectTransform panel = BloodlinesUIHelper.CreatePanel(root, "RightPanel", _theme, _white,
                new Vector2(1f, 0f), new Vector2(1f, 1f),
                new Vector2(-300f, 128f), new Vector2(-6f, -64f), useMainMenuFrame: false);

            BloodlinesUIHelper.CreateNoticeHeader(panel, "TerrainHdr", "Terrain", _theme, _white, _displayFont,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(8f, -38f), new Vector2(-8f, -6f), 21);

            _terrainTitle = BloodlinesUIHelper.CreateText(panel, "TerrainTitle", "Open Plains", 17, TextAnchor.MiddleLeft, BloodlinesUIHelper.RedHover,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(12f, -66f), new Vector2(-12f, -40f),
                _bodyFont, FontStyle.Bold, protectOverflow: true);

            _terrainDesc = BloodlinesUIHelper.CreateText(panel, "TerrainDesc", "", 13, TextAnchor.UpperLeft, BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(12f, -124f), new Vector2(-12f, -68f),
                _bodyFont, FontStyle.Normal, protectOverflow: true);

            BloodlinesUIHelper.CreateNoticeHeader(panel, "LogHdr", "Courier Dispatch", _theme, _white, _displayFont,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(8f, -160f), new Vector2(-8f, -128f), 21);

            BloodlinesUIHelper.CreateScrollView(panel, "DispatchScroll", 2f,
                new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(10f, 128f), new Vector2(-10f, -164f),
                out _dispatchScrollContent);
            VerticalLayoutGroup dispatchVlg = _dispatchScrollContent.GetComponent<VerticalLayoutGroup>();
            if (dispatchVlg != null) dispatchVlg.childControlHeight = true;

            _dispatchText = BloodlinesUIHelper.CreateText(_dispatchScrollContent, "DispatchBody", "", 13, TextAnchor.UpperLeft, BloodlinesUIHelper.MainWhite,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                _bodyFont, FontStyle.Normal);
            _dispatchText.horizontalOverflow = HorizontalWrapMode.Wrap;
            _dispatchText.verticalOverflow = VerticalWrapMode.Overflow;

            BloodlinesUIHelper.CreateText(panel, "ControlsHdr", "Controls", 19, TextAnchor.MiddleLeft, BloodlinesUIHelper.RedHover,
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(12f, 94f), new Vector2(-12f, 120f),
                _displayFont, FontStyle.Normal, protectOverflow: true);

            _controlsBodyText = BloodlinesUIHelper.CreateText(panel, "ControlsBody",
                "LMB: Select / Box / Deploy Drag\nRMB Drag: Order + Facing | RMB Enemy: Attack\n[1] Hold  [2] Advance  [3] Retreat\nSpace: Pause | Esc: Menu | Tab: Cmd",
                12, TextAnchor.UpperLeft, BloodlinesUIHelper.MutedGrey,
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(12f, 6f), new Vector2(-12f, 92f),
                _bodyFont, FontStyle.Normal, protectOverflow: true);
        }

        private void BuildBottomBar(Transform root)
        {
            RectTransform bar = BloodlinesUIHelper.CreatePanel(root, "BottomBar", _theme, _white,
                new Vector2(0f, 0f), new Vector2(1f, 0f),
                new Vector2(6f, 6f), new Vector2(-6f, 122f), useMainMenuFrame: false);

            _selectedTitle = BloodlinesUIHelper.CreateText(bar, "SelTitle", "No Squad Selected", 20, TextAnchor.MiddleLeft, BloodlinesUIHelper.RedHover,
                new Vector2(0f, 0.60f), new Vector2(0.41f, 0.96f), new Vector2(16f, 0f), new Vector2(0f, 0f),
                _displayFont, FontStyle.Normal, protectOverflow: true);

            _selectedStats = BloodlinesUIHelper.CreateText(bar, "SelStats", "Click a friendly squad on the map or in the Army Roster.", 13, TextAnchor.UpperLeft, BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 0.05f), new Vector2(0.41f, 0.58f), new Vector2(16f, 0f), new Vector2(0f, 0f),
                _bodyFont, FontStyle.Normal, protectOverflow: true);

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;

            _splitBtn = BloodlinesUIHelper.CreateButton(bar, "SplitBtn", "[X] Split", 14, _bodyFont, b1, _white, false,
                new Vector2(0.42f, 0.53f), new Vector2(0.515f, 0.90f), Vector2.zero, Vector2.zero,
                () => BattleManager.Instance?.RequestSplitSelectedSquads());

            _mergeBtn = BloodlinesUIHelper.CreateButton(bar, "MergeBtn", "[M] Merge", 14, _bodyFont, b1, _white, false,
                new Vector2(0.42f, 0.10f), new Vector2(0.515f, 0.47f), Vector2.zero, Vector2.zero,
                () => BattleManager.Instance?.RequestMergeSelectedSquads());

            _stanceHoldBtn = BloodlinesUIHelper.CreateButton(bar, "StanceHold", "[1] Move / Hold", 14, _bodyFont, b1, _white, false,
                new Vector2(0.53f, 0.53f), new Vector2(0.675f, 0.90f), Vector2.zero, Vector2.zero,
                () => { if (_input != null) { _input.ActiveStance = OrderStance.Hold; _input.ActiveAreaOrderMode = SquadOrderType.MoveOrAttack; } });

            _stanceAdvBtn = BloodlinesUIHelper.CreateButton(bar, "StanceAdv", "[2] Attack / Advance", 14, _bodyFont, b1, _white, false,
                new Vector2(0.685f, 0.53f), new Vector2(0.835f, 0.90f), Vector2.zero, Vector2.zero,
                () => { if (_input != null) { _input.ActiveStance = OrderStance.Advance; _input.ActiveAreaOrderMode = SquadOrderType.MoveOrAttack; } });

            _stanceRetBtn = BloodlinesUIHelper.CreateButton(bar, "StanceRet", "[3] Retreat", 14, _bodyFont, b1, _white, false,
                new Vector2(0.845f, 0.53f), new Vector2(0.99f, 0.90f), Vector2.zero, Vector2.zero,
                () =>
                {
                    if (_input != null)
                    {
                        _input.ActiveStance = OrderStance.Retreat;
                        _input.ActiveAreaOrderMode = SquadOrderType.MoveOrAttack;
                    }
                    BattleManager mgr = BattleManager.Instance;
                    if (mgr != null && mgr.Phase == BattlePhase.Battle && mgr.SelectedSquads.Count > 0)
                    {
                        mgr.IssuePlayerRetreatOrders(mgr.SelectedSquads);
                    }
                });

            _areaSdBtn = BloodlinesUIHelper.CreateButton(bar, "AreaSdBtn", "[4] Search & Destroy", 13, _bodyFont, b1, _white, false,
                new Vector2(0.53f, 0.10f), new Vector2(0.752f, 0.47f), Vector2.zero, Vector2.zero,
                () =>
                {
                    if (_input == null) return;
                    _input.ActiveAreaOrderMode = _input.ActiveAreaOrderMode == SquadOrderType.SearchAndDestroy
                        ? SquadOrderType.MoveOrAttack
                        : SquadOrderType.SearchAndDestroy;
                });

            _areaProtectBtn = BloodlinesUIHelper.CreateButton(bar, "AreaProtectBtn", "[5] Protect Area", 13, _bodyFont, b1, _white, false,
                new Vector2(0.762f, 0.10f), new Vector2(0.99f, 0.47f), Vector2.zero, Vector2.zero,
                () =>
                {
                    if (_input == null) return;
                    _input.ActiveAreaOrderMode = _input.ActiveAreaOrderMode == SquadOrderType.AreaProtection
                        ? SquadOrderType.MoveOrAttack
                        : SquadOrderType.AreaProtection;
                });

            StyledButton startBtn = BloodlinesUIHelper.CreateButton(bar, "StartBattleBtn", "Start Battle", 28, _displayFont, b3, _white, true,
                new Vector2(0.75f, 0.14f), new Vector2(0.99f, 0.86f), Vector2.zero, Vector2.zero,
                () => BattleManager.Instance?.StartBattle());
            _startBattleBtnObj = startBtn.button.gameObject;
        }

        private Image CreateSmallIconToggle(Transform parent, string name,
            Vector2 anchorMin, Vector2 anchorMax, UnityEngine.Events.UnityAction onClick)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            Image img = go.AddComponent<Image>();
            img.sprite = _theme != null && _theme.soundOnRed != null ? _theme.soundOnRed : _white;
            img.preserveAspect = true;

            Button btn = go.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.onClick.AddListener(onClick);
            go.AddComponent<UIButtonSound>();
            return img;
        }

        private void OnRosterSlotClicked(int slotIdx)
        {
            BattleManager mgr = BattleManager.Instance;
            if (mgr == null || slotIdx < 0 || slotIdx >= _rosterRows.Count) return;

            int id = _rosterRows[slotIdx].squadId;
            Squad sq = mgr.FindSquad(id);
            if (sq == null || !sq.IsAlive) return;

            if (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift))
                mgr.ToggleSelectSquad(sq);
            else
                mgr.SelectSingleSquad(sq);

            if (mgr.PlayerIntel.FriendlyReports.TryGetValue(id, out SquadReport rep))
                _camCtrl?.FocusOn(rep.position);
            else
                _camCtrl?.FocusOn(sq.Position);
        }

        private void RefreshRoster(BattleManager mgr)
        {
            int playerCount = 0;
            for (int i = 0; i < mgr.Squads.Count; i++)
                if (mgr.Squads[i].Faction == Faction.Player) playerCount++;
            EnsureRosterRowCount(playerCount);

            int row = 0;
            for (int i = 0; i < mgr.Squads.Count && row < _rosterRows.Count; i++)
            {
                Squad s = mgr.Squads[i];
                if (s.Faction != Faction.Player) continue;

                RosterRowUI ui = _rosterRows[row++];
                ui.card.button.gameObject.SetActive(true);
                ui.squadId = s.SquadId;
                bool isSelected = mgr.SelectedSquads.Contains(s);
                BloodlinesUIHelper.SetButtonActiveStyle(ui.card, _white, isSelected);

                SquadReport rep = (mgr.Phase == BattlePhase.Deployment || mgr.RevealAll)
                    ? s.CreateReport(mgr.BattleTime, true)
                    : (mgr.PlayerIntel.FriendlyReports.TryGetValue(s.SquadId, out SquadReport r) ? r : null);

                bool pending = mgr.PlayerIntel.PendingOrders.ContainsKey(s.SquadId);
                string courierTag = pending ? " [Rider]" : "";
                ui.title.text = $"{s.SquadName}{courierTag}";

                if (rep == null)
                {
                    ui.status.text = "No report";
                    ui.hpFill.fillAmount = 0f;
                    ui.orgFill.fillAmount = 0f;
                    continue;
                }

                if (!rep.isAlive)
                {
                    ui.status.text = "DESTROYED";
                    ui.status.color = BloodlinesUIHelper.RedHover;
                }
                else if (s.HasEscapedBorder)
                {
                    ui.status.text = "WITHDRAWN";
                    ui.status.color = new Color(0.90f, 0.78f, 0.42f);
                }
                else if (rep.state == SquadState.Routing)
                {
                    int age = Mathf.Max(0, Mathf.RoundToInt(mgr.BattleTime - rep.timestamp));
                    ui.status.text = rep.isLiveVisible ? "ROUTING!" : $"ROUT ({age}s ago)";
                    ui.status.color = new Color(0.95f, 0.45f, 0.25f);
                }
                else if (rep.isLiveVisible || mgr.Phase == BattlePhase.Deployment)
                {
                    ui.status.text = $"{EquipmentDatabase.GetWeaponName(s.Loadout.weapon)} | LIVE";
                    ui.status.color = new Color(0.58f, 0.88f, 0.54f);
                }
                else
                {
                    int age = Mathf.Max(0, Mathf.RoundToInt(mgr.BattleTime - rep.timestamp));
                    ui.status.text = $"{EquipmentDatabase.GetWeaponName(s.Loadout.weapon)} | {age}s ago";
                    ui.status.color = new Color(0.90f, 0.76f, 0.42f);
                }

                ui.hpFill.fillAmount = Mathf.Clamp01(rep.hp / Mathf.Max(1f, rep.maxHP));
                ui.orgFill.fillAmount = Mathf.Clamp01(rep.org / Mathf.Max(1f, rep.maxOrg));
            }

            for (int r = row; r < _rosterRows.Count; r++)
            {
                _rosterRows[r].card.button.gameObject.SetActive(false);
            }
        }

        private void RefreshBottomBar(BattleManager mgr)
        {
            bool isDeploy = mgr.Phase == BattlePhase.Deployment;
            _startBattleBtnObj.SetActive(isDeploy);

            _stanceHoldBtn.button.gameObject.SetActive(!isDeploy);
            _stanceAdvBtn.button.gameObject.SetActive(!isDeploy);
            _stanceRetBtn.button.gameObject.SetActive(!isDeploy);
            _areaSdBtn.button.gameObject.SetActive(!isDeploy);
            _areaProtectBtn.button.gameObject.SetActive(!isDeploy);

            bool hasSplitSkill = mgr.Skills != null && mgr.Skills.GetMaxSplitGeneration() > 0;
            bool hasMergeSkill = mgr.Skills != null && mgr.Skills.CanMergeSquads;
            _splitBtn.button.gameObject.SetActive(hasSplitSkill);
            _mergeBtn.button.gameObject.SetActive(hasMergeSkill);

            if (hasSplitSkill)
            {
                bool anyCanSplit = false;
                for (int i = 0; i < mgr.SelectedSquads.Count; i++)
                {
                    if (mgr.CanSplitSquad(mgr.SelectedSquads[i], out _))
                    {
                        anyCanSplit = true;
                        break;
                    }
                }
                _splitBtn.button.interactable = anyCanSplit;
            }
            if (hasMergeSkill)
            {
                _mergeBtn.button.interactable = mgr.TryFindMergePair(mgr.SelectedSquads, out _, out _, out _);
            }

            if (!isDeploy && _input != null)
            {
                bool normalOrderMode = _input.ActiveAreaOrderMode == SquadOrderType.MoveOrAttack;
                BloodlinesUIHelper.SetButtonActiveStyle(_stanceHoldBtn, _white, normalOrderMode && _input.ActiveStance == OrderStance.Hold);
                BloodlinesUIHelper.SetButtonActiveStyle(_stanceAdvBtn, _white, normalOrderMode && _input.ActiveStance == OrderStance.Advance);
                BloodlinesUIHelper.SetButtonActiveStyle(_stanceRetBtn, _white, normalOrderMode && _input.ActiveStance == OrderStance.Retreat);
                BloodlinesUIHelper.SetButtonActiveStyle(_areaSdBtn, _white, _input.ActiveAreaOrderMode == SquadOrderType.SearchAndDestroy);
                BloodlinesUIHelper.SetButtonActiveStyle(_areaProtectBtn, _white, _input.ActiveAreaOrderMode == SquadOrderType.AreaProtection);
            }

            if (mgr.SelectedSquads.Count == 0)
            {
                _selectedTitle.text = isDeploy ? "Deployment: Drag Squads" : "No Squad Selected";
                _selectedStats.text = isDeploy
                    ? "Drag blue counters inside the western zone; right-click-drag to aim starting facing."
                    : "Left-click or box-select squads (or click the Army Roster). Right-click-drag to dispatch courier orders.";
                return;
            }

            if (mgr.SelectedSquads.Count > 1)
            {
                _selectedTitle.text = $"{mgr.SelectedSquads.Count} Squads Selected";
                _selectedStats.text = (!isDeploy && _input != null && _input.ActiveAreaOrderMode != SquadOrderType.MoveOrAttack)
                    ? "Right-click-drag to draw target area (Esc or [1-3] cancels)."
                    : "Right-click or right-click-drag on the map to dispatch couriers in line formation.";
                return;
            }

            Squad s = mgr.SelectedSquads[0];
            SquadReport rep = (isDeploy || mgr.RevealAll)
                ? s.CreateReport(mgr.BattleTime, true)
                : (mgr.PlayerIntel.FriendlyReports.TryGetValue(s.SquadId, out SquadReport r) ? r : null);

            if (rep == null)
            {
                _selectedTitle.text = s.SquadName;
                _selectedStats.text = "Awaiting courier report...";
                return;
            }

            string intelNote = (rep.isLiveVisible || isDeploy)
                ? "LIVE"
                : $"Reported {Mathf.Max(0, Mathf.RoundToInt(mgr.BattleTime - rep.timestamp))}s ago";

            float effStr = s.ComputeEffectiveStrength(s.Stats.attackRange > 0.1f, null, mgr.Map);
            TerrainType terr = mgr.Map.GetTerrain(rep.position);
            string pendingNote = mgr.PlayerIntel.PendingOrders.ContainsKey(s.SquadId) ? " | Courier en route" : "";
            string areaLabel = s.GetAreaOrderStatusLabel();
            string areaNote = !string.IsNullOrEmpty(areaLabel) ? $"  |  Order: {areaLabel}" : "";

            _selectedTitle.text = $"{s.SquadName} ({s.Stats.gearSummary})";
            _selectedStats.text =
                $"{intelNote}{pendingNote}  |  HP: {Mathf.CeilToInt(rep.hp)}/{Mathf.RoundToInt(rep.maxHP)}  |  " +
                $"Str: {effStr:0.0}  |  Org: {Mathf.CeilToInt(rep.org)}/{Mathf.RoundToInt(rep.maxOrg)}  |  " +
                $"Arm: {s.Stats.armor:0}  AP: {s.Stats.armorPiercing * 100f:0}%  Blk: {s.Stats.shieldBlockRanged * 100f:0}%\n" +
                $"State: {rep.state} ({rep.stance}){areaNote}  |  Terrain: {BattlefieldMap.GetTerrainDisplayName(terr)}";
        }

        private void RefreshRightPanel(BattleManager mgr)
        {
            if (_input != null && mgr.Map != null)
            {
                Vector2 wp = _input.MouseWorldPos;
                if (wp.x >= 0f && wp.x <= BattlefieldMap.MapWidth && wp.y >= 0f && wp.y <= BattlefieldMap.MapHeight)
                {
                    TerrainType t = mgr.Map.GetTerrain(wp);
                    string feature = mgr.Map.GetFeatureName(wp);
                    string terrainName = BattlefieldMap.GetTerrainDisplayName(t);
                    _terrainTitle.text = string.IsNullOrEmpty(feature) ? terrainName : $"{feature}: {terrainName}";
                    _terrainDesc.text = BattlefieldMap.GetTerrainEffectSummary(t);
                }
            }

            if (_controlsBodyText != null && mgr.Skills != null)
            {
                string rmbLine = mgr.Skills.HasCustomPathDrawing
                    ? "RMB Drag: Draw Path | RMB Enemy: Attack"
                    : "RMB Drag: Order + Facing | RMB Enemy: Attack";
                string extra = mgr.Skills.CanMergeSquads
                    ? " | [X] Split | [M] Merge"
                    : (mgr.Skills.GetMaxSplitGeneration() > 0 ? " | [X] Split" : "");
                _controlsBodyText.text =
                    $"LMB: Select / Box / Deploy Drag\n{rmbLine}\n[1] Hold  [2] Advance  [3] Retreat{extra}\nSpace: Pause | Esc: Menu | Tab: Cmd";
            }

            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            int limit = Mathf.Min(11, mgr.DispatchLog.Count);
            for (int i = 0; i < limit; i++)
            {
                DispatchMessage msg = mgr.DispatchLog[i];
                int m = Mathf.FloorToInt(msg.battleTime / 60f);
                int s = Mathf.FloorToInt(msg.battleTime % 60f);
                string hex = ColorUtility.ToHtmlStringRGB(msg.color);
                sb.AppendLine($"<color=#{hex}>[{m:00}:{s:00}] {msg.text}</color>");
            }
            string renderedDispatch = sb.ToString();
            if (renderedDispatch != _lastDispatchRendered)
            {
                _lastDispatchRendered = renderedDispatch;
                _dispatchText.text = renderedDispatch;
                if (_dispatchScrollContent != null)
                {
                    LayoutRebuilder.ForceRebuildLayoutImmediate(_dispatchScrollContent);
                }
            }
        }
    }
}
