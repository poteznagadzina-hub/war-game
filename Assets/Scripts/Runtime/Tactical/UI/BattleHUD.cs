using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace WarGame
{
    /// <summary>
    /// In-battle Bloodlines HUD (Top Bar, scrollable Army Roster up to 11 squads,
    /// Bottom Squad & Gear Inspector, Terrain/Dispatch Right Panel, Audio Settings Modal,
    /// and Victory/Defeat Outcome Modal).
    /// </summary>
    public class BattleHUD : MonoBehaviour
    {
        private BattleInputController _input;
        private CameraController2D _camCtrl;
        private BloodlinesUITheme _theme;
        private Font _displayFont;
        private Font _bodyFont;
        private Sprite _white;

        public Transform CanvasTransform { get; private set; }

        private GameObject _battleHudRoot;

        // Top bar
        private Text _phaseText;
        private Text _clockText;
        private Text _tallyText;
        private StyledButton _pauseBtn;
        private StyledButton _speed05Btn;
        private StyledButton _speed1Btn;
        private StyledButton _speed2Btn;
        private Image _muteIconImg;
        private GameObject _topMenuBtnObj;
        private GameObject _topNewFieldBtnObj;
        private GameObject _topRestartBtnObj;
        private StyledButton _topCampaignReturnBtn;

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
        private Text _controlsBodyText;

        // Audio Settings Modal (shared across Main Menu & Battle)
        private GameObject _settingsModalRoot;
        private Text _trackNameText;
        private Slider _musicSlider;
        private Text _musicPctText;
        private Image _musicMuteIcon;
        private Slider _sfxSlider;
        private Text _sfxPctText;
        private Image _sfxMuteIcon;

        // Outcome Modal
        private GameObject _outcomeModalRoot;
        private Text _modalTitle;
        private Text _modalBody;
        private GameObject _outcomeMenuBtnObj;
        private GameObject _outcomePlayAgainBtnObj;
        private StyledButton _returnToWorldMapBtn;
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
            scaler.referenceResolution = new Vector2(1920f, 1080f);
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
            BuildLeftRoster(_battleHudRoot.transform);
            BuildRightPanel(_battleHudRoot.transform);
            BuildBottomBar(_battleHudRoot.transform);
            BuildOutcomeModal(_battleHudRoot.transform);

            // Audio modal lives directly on Canvas so Main Menu can open it too
            BuildAudioSettingsModal(CanvasTransform);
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
            RefreshAudioSettingsModal(mgr);

            if (!showBattleHud) return;

            RefreshTopBar(mgr);
            RefreshRoster(mgr);
            RefreshBottomBar(mgr);
            RefreshRightPanel(mgr);
            RefreshOutcomeModal(mgr);
        }

        private void BuildTopBar(Transform root)
        {
            RectTransform bar = BloodlinesUIHelper.CreatePanel(root, "TopBar", _theme, _white,
                new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(6f, -60f), new Vector2(-6f, -4f), useMainMenuFrame: false);

            _phaseText = BloodlinesUIHelper.CreateText(bar, "PhaseText", "Deployment Phase", 26, TextAnchor.MiddleLeft, BloodlinesUIHelper.RedHover,
                new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(18f, 0f), new Vector2(300f, 0f),
                _displayFont, FontStyle.Normal);

            _clockText = BloodlinesUIHelper.CreateText(bar, "ClockText", "00:00", 22, TextAnchor.MiddleCenter, BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(300f, 0f), new Vector2(390f, 0f),
                _bodyFont, FontStyle.Bold);

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;

            _pauseBtn = BloodlinesUIHelper.CreateButton(bar, "PauseBtn", "||", 16, _bodyFont, b1, _white, false,
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(400f, -20f), new Vector2(462f, 20f),
                () =>
                {
                    if (BattleManager.Instance != null && BattleManager.Instance.Phase == BattlePhase.Battle)
                        BattleManager.Instance.IsPaused = !BattleManager.Instance.IsPaused;
                });

            _speed05Btn = BloodlinesUIHelper.CreateButton(bar, "Spd05", "0.5x", 15, _bodyFont, b1, _white, false,
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(468f, -20f), new Vector2(530f, 20f),
                () => { if (BattleManager.Instance != null) { BattleManager.Instance.TimeScale = 0.5f; BattleManager.Instance.IsPaused = false; } });

            _speed1Btn = BloodlinesUIHelper.CreateButton(bar, "Spd1", "1x", 15, _bodyFont, b1, _white, false,
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(536f, -20f), new Vector2(592f, 20f),
                () => { if (BattleManager.Instance != null) { BattleManager.Instance.TimeScale = 1f; BattleManager.Instance.IsPaused = false; } });

            _speed2Btn = BloodlinesUIHelper.CreateButton(bar, "Spd2", "2x", 15, _bodyFont, b1, _white, false,
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(598f, -20f), new Vector2(654f, 20f),
                () => { if (BattleManager.Instance != null) { BattleManager.Instance.TimeScale = 2f; BattleManager.Instance.IsPaused = false; } });

            _tallyText = BloodlinesUIHelper.CreateText(bar, "TallyText", "Ours: 7/7  |  Enemy: 7/7", 19, TextAnchor.MiddleCenter, BloodlinesUIHelper.MainWhite,
                new Vector2(0.5f, 0f), new Vector2(0.5f, 1f), new Vector2(-170f, 0f), new Vector2(150f, 0f),
                _bodyFont, FontStyle.Bold);

            BloodlinesUIHelper.CreateButton(bar, "CmdBtn", "Commander", 15, _bodyFont, b1, _white, false,
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-636f, -20f), new Vector2(-516f, 20f),
                () => _camCtrl?.FocusOnCommander());

            BloodlinesUIHelper.CreateButton(bar, "AudioBtn", "Audio", 15, _bodyFont, b1, _white, false,
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-508f, -20f), new Vector2(-422f, 20f),
                ToggleAudioSettings);

            // Quick mute icon button
            GameObject muteGo = new GameObject("MuteIconBtn");
            muteGo.transform.SetParent(bar, false);
            RectTransform muteRt = muteGo.AddComponent<RectTransform>();
            muteRt.anchorMin = new Vector2(1f, 0.5f);
            muteRt.anchorMax = new Vector2(1f, 0.5f);
            muteRt.offsetMin = new Vector2(-414f, -20f);
            muteRt.offsetMax = new Vector2(-374f, 20f);
            _muteIconImg = muteGo.AddComponent<Image>();
            _muteIconImg.sprite = _theme != null && _theme.soundOnRed != null ? _theme.soundOnRed : _white;
            _muteIconImg.preserveAspect = true;
            Button muteBtn = muteGo.AddComponent<Button>();
            muteBtn.targetGraphic = _muteIconImg;
            muteBtn.onClick.AddListener(() =>
            {
                BattleManager mgr = BattleManager.Instance;
                if (mgr != null && mgr.Audio != null) mgr.Audio.IsMuted = !mgr.Audio.IsMuted;
            });
            muteGo.AddComponent<UIButtonSound>();

            StyledButton topMenuBtn = BloodlinesUIHelper.CreateButton(bar, "MenuBtn", "Menu", 15, _bodyFont, b1, _white, false,
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-366f, -20f), new Vector2(-272f, 20f),
                () =>
                {
                    _modalDismissed = false;
                    BattleManager.Instance?.OpenMainMenu();
                });
            _topMenuBtnObj = topMenuBtn.button.gameObject;

            StyledButton topNewFieldBtn = BloodlinesUIHelper.CreateButton(bar, "NewFieldBtn", "New Field", 15, _bodyFont, b1, _white, false,
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-264f, -21f), new Vector2(-146f, 21f),
                () =>
                {
                    _modalDismissed = false;
                    BattleManager.Instance?.SetupNewBattle(newMap: true);
                });
            _topNewFieldBtnObj = topNewFieldBtn.button.gameObject;

            StyledButton topRestartBtn = BloodlinesUIHelper.CreateButton(bar, "RestartBtn", "Restart", 16, _bodyFont, b3, _white, true,
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-138f, -21f), new Vector2(-14f, 21f),
                () =>
                {
                    _modalDismissed = false;
                    BattleManager.Instance?.SetupNewBattle(newMap: false);
                });
            _topRestartBtnObj = topRestartBtn.button.gameObject;

            _topCampaignReturnBtn = BloodlinesUIHelper.CreateButton(bar, "CampaignReturnTopBtn", "Retreat to Map", 16, _bodyFont, b3, _white, true,
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-232f, -21f), new Vector2(-14f, 21f),
                () =>
                {
                    _modalDismissed = false;
                    BattleManager.Instance?.CompleteCampaignBattleAndReturn();
                });
            _topCampaignReturnBtn.button.gameObject.SetActive(false);
        }

        private void BuildLeftRoster(Transform root)
        {
            RectTransform panel = BloodlinesUIHelper.CreatePanel(root, "LeftRoster", _theme, _white,
                new Vector2(0f, 0f), new Vector2(0f, 1f),
                new Vector2(6f, 128f), new Vector2(288f, -68f), useMainMenuFrame: false);

            BloodlinesUIHelper.CreateNoticeHeader(panel, "Header", "Army Roster", _theme, _white, _displayFont,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(8f, -42f), new Vector2(-8f, -6f), 22);

            BloodlinesUIHelper.CreateScrollView(panel, "RosterScroll", 6f,
                new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(10f, 10f), new Vector2(-10f, -48f),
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
                le.preferredHeight = 72f;

                RectTransform rt = cardBtn.button.GetComponent<RectTransform>();

                Text title = BloodlinesUIHelper.CreateText(rt, "Title", "", 15, TextAnchor.UpperLeft, BloodlinesUIHelper.MainWhite,
                    new Vector2(0f, 0.52f), new Vector2(1f, 1f), new Vector2(10f, 0f), new Vector2(-10f, -5f),
                    _bodyFont, FontStyle.Bold);

                Text status = BloodlinesUIHelper.CreateText(rt, "Status", "", 12, TextAnchor.MiddleLeft, BloodlinesUIHelper.MutedGrey,
                    new Vector2(0f, 0.28f), new Vector2(1f, 0.58f), new Vector2(10f, 0f), new Vector2(-10f, 0f),
                    _bodyFont, FontStyle.Normal);

                Image hpFill = BloodlinesUIHelper.CreateProgressBar(rt, "HPBar", _theme, _white,
                    new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(10f, 15f), new Vector2(-10f, 23f),
                    isSegmented: false, fillTint: Color.white);
                Image orgFill = BloodlinesUIHelper.CreateProgressBar(rt, "OrgBar", _theme, _white,
                    new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(10f, 5f), new Vector2(-10f, 13f),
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
                new Vector2(-316f, 128f), new Vector2(-6f, -68f), useMainMenuFrame: false);

            BloodlinesUIHelper.CreateNoticeHeader(panel, "TerrainHdr", "Terrain", _theme, _white, _displayFont,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(8f, -40f), new Vector2(-8f, -6f), 22);

            _terrainTitle = BloodlinesUIHelper.CreateText(panel, "TerrainTitle", "Open Plains", 18, TextAnchor.MiddleLeft, BloodlinesUIHelper.RedHover,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(14f, -70f), new Vector2(-14f, -42f),
                _bodyFont, FontStyle.Bold);

            _terrainDesc = BloodlinesUIHelper.CreateText(panel, "TerrainDesc", "", 14, TextAnchor.UpperLeft, BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(14f, -120f), new Vector2(-14f, -70f),
                _bodyFont, FontStyle.Normal);

            BloodlinesUIHelper.CreateNoticeHeader(panel, "LogHdr", "Courier Dispatch", _theme, _white, _displayFont,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(8f, -158f), new Vector2(-8f, -124f), 22);

            _dispatchText = BloodlinesUIHelper.CreateText(panel, "DispatchBody", "", 13, TextAnchor.UpperLeft, BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(14f, 128f), new Vector2(-14f, -162f),
                _bodyFont, FontStyle.Normal);

            BloodlinesUIHelper.CreateText(panel, "ControlsHdr", "Controls", 20, TextAnchor.MiddleLeft, BloodlinesUIHelper.RedHover,
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(14f, 98f), new Vector2(-14f, 126f),
                _displayFont, FontStyle.Normal);

            _controlsBodyText = BloodlinesUIHelper.CreateText(panel, "ControlsBody",
                "LMB: Select / Box / Deploy Drag\nRMB Drag: Order + Facing | RMB Enemy: Attack\n[1] Hold  [2] Advance  [3] Retreat\nSpace: Pause | WASD/Wheel: Camera | Tab: Cmd",
                12, TextAnchor.UpperLeft, BloodlinesUIHelper.MutedGrey,
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(14f, 8f), new Vector2(-14f, 96f),
                _bodyFont, FontStyle.Normal);
        }

        private void BuildBottomBar(Transform root)
        {
            RectTransform bar = BloodlinesUIHelper.CreatePanel(root, "BottomBar", _theme, _white,
                new Vector2(0f, 0f), new Vector2(1f, 0f),
                new Vector2(6f, 6f), new Vector2(-6f, 120f), useMainMenuFrame: false);

            _selectedTitle = BloodlinesUIHelper.CreateText(bar, "SelTitle", "No Squad Selected", 22, TextAnchor.MiddleLeft, BloodlinesUIHelper.RedHover,
                new Vector2(0f, 0.56f), new Vector2(0.41f, 1f), new Vector2(18f, 0f), new Vector2(0f, -4f),
                _displayFont, FontStyle.Normal);

            _selectedStats = BloodlinesUIHelper.CreateText(bar, "SelStats", "Click a friendly squad on the map or in the Army Roster.", 13, TextAnchor.UpperLeft, BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 0f), new Vector2(0.41f, 0.58f), new Vector2(18f, 6f), new Vector2(0f, 0f),
                _bodyFont, FontStyle.Normal);

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;

            _splitBtn = BloodlinesUIHelper.CreateButton(bar, "SplitBtn", "[X] Split", 14, _bodyFont, b1, _white, false,
                new Vector2(0.42f, 0.52f), new Vector2(0.515f, 0.88f), Vector2.zero, Vector2.zero,
                () => BattleManager.Instance?.RequestSplitSelectedSquads());

            _mergeBtn = BloodlinesUIHelper.CreateButton(bar, "MergeBtn", "[M] Merge", 14, _bodyFont, b1, _white, false,
                new Vector2(0.42f, 0.12f), new Vector2(0.515f, 0.48f), Vector2.zero, Vector2.zero,
                () => BattleManager.Instance?.RequestMergeSelectedSquads());

            _stanceHoldBtn = BloodlinesUIHelper.CreateButton(bar, "StanceHold", "[1] Move / Hold", 14, _bodyFont, b1, _white, false,
                new Vector2(0.53f, 0.52f), new Vector2(0.675f, 0.88f), Vector2.zero, Vector2.zero,
                () => { if (_input != null) { _input.ActiveStance = OrderStance.Hold; _input.ActiveAreaOrderMode = SquadOrderType.MoveOrAttack; } });

            _stanceAdvBtn = BloodlinesUIHelper.CreateButton(bar, "StanceAdv", "[2] Attack / Advance", 14, _bodyFont, b1, _white, false,
                new Vector2(0.685f, 0.52f), new Vector2(0.835f, 0.88f), Vector2.zero, Vector2.zero,
                () => { if (_input != null) { _input.ActiveStance = OrderStance.Advance; _input.ActiveAreaOrderMode = SquadOrderType.MoveOrAttack; } });

            _stanceRetBtn = BloodlinesUIHelper.CreateButton(bar, "StanceRet", "[3] Retreat / Rally", 14, _bodyFont, b1, _white, false,
                new Vector2(0.845f, 0.52f), new Vector2(0.985f, 0.88f), Vector2.zero, Vector2.zero,
                () => { if (_input != null) { _input.ActiveStance = OrderStance.Retreat; _input.ActiveAreaOrderMode = SquadOrderType.MoveOrAttack; } });

            _areaSdBtn = BloodlinesUIHelper.CreateButton(bar, "AreaSdBtn", "[4] Search & Destroy (Draw)", 13, _bodyFont, b1, _white, false,
                new Vector2(0.53f, 0.12f), new Vector2(0.752f, 0.48f), Vector2.zero, Vector2.zero,
                () =>
                {
                    if (_input == null) return;
                    _input.ActiveAreaOrderMode = _input.ActiveAreaOrderMode == SquadOrderType.SearchAndDestroy
                        ? SquadOrderType.MoveOrAttack
                        : SquadOrderType.SearchAndDestroy;
                });

            _areaProtectBtn = BloodlinesUIHelper.CreateButton(bar, "AreaProtectBtn", "[5] Protect Area (Draw)", 13, _bodyFont, b1, _white, false,
                new Vector2(0.762f, 0.12f), new Vector2(0.985f, 0.48f), Vector2.zero, Vector2.zero,
                () =>
                {
                    if (_input == null) return;
                    _input.ActiveAreaOrderMode = _input.ActiveAreaOrderMode == SquadOrderType.AreaProtection
                        ? SquadOrderType.MoveOrAttack
                        : SquadOrderType.AreaProtection;
                });

            StyledButton startBtn = BloodlinesUIHelper.CreateButton(bar, "StartBattleBtn", "Start Battle", 28, _displayFont, b3, _white, true,
                new Vector2(0.75f, 0.14f), new Vector2(0.985f, 0.86f), Vector2.zero, Vector2.zero,
                () => BattleManager.Instance?.StartBattle());
            _startBattleBtnObj = startBtn.button.gameObject;
        }

        private void BuildAudioSettingsModal(Transform root)
        {
            RectTransform modal = BloodlinesUIHelper.CreatePanel(root, "AudioSettingsModal", _theme, _white,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(-280f, -210f), new Vector2(280f, 210f), useMainMenuFrame: true, redOutline: true);
            _settingsModalRoot = modal.gameObject;

            BloodlinesUIHelper.CreateText(modal, "SettingsTitle", "Audio Settings", 34, TextAnchor.MiddleCenter, BloodlinesUIHelper.RedHover,
                new Vector2(0f, 0.78f), new Vector2(1f, 0.96f), Vector2.zero, Vector2.zero,
                _displayFont, FontStyle.Normal);

            BloodlinesUIHelper.CreateCloseButton(modal, _theme, _white, () => _settingsModalRoot.SetActive(false));

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;

            _trackNameText = BloodlinesUIHelper.CreateText(modal, "TrackLabel", "Track: Silverbrook", 16, TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                new Vector2(0.08f, 0.65f), new Vector2(0.66f, 0.76f), Vector2.zero, Vector2.zero,
                _bodyFont, FontStyle.Bold);

            BloodlinesUIHelper.CreateButton(modal, "NextTrackBtn", "Next Track", 14, _bodyFont, b1, _white, false,
                new Vector2(0.68f, 0.65f), new Vector2(0.92f, 0.76f), Vector2.zero, Vector2.zero,
                () => BattleManager.Instance?.Audio?.NextMusicTrack());

            _musicPctText = BloodlinesUIHelper.CreateText(modal, "MusicLbl", "Music Volume: 45%", 16, TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                new Vector2(0.08f, 0.52f), new Vector2(0.78f, 0.61f), Vector2.zero, Vector2.zero,
                _bodyFont, FontStyle.Normal);
            _musicSlider = BloodlinesUIHelper.CreateSlider(modal, "MusicSlider", _theme, _white,
                new Vector2(0.08f, 0.42f), new Vector2(0.78f, 0.51f),
                val => { if (BattleManager.Instance?.Audio != null) BattleManager.Instance.Audio.MusicVolume = val; });
            _musicMuteIcon = CreateSmallIconToggle(modal, "MusicMuteBtn",
                new Vector2(0.82f, 0.41f), new Vector2(0.92f, 0.53f),
                () => { if (BattleManager.Instance?.Audio != null) BattleManager.Instance.Audio.IsMusicMuted = !BattleManager.Instance.Audio.IsMusicMuted; });

            _sfxPctText = BloodlinesUIHelper.CreateText(modal, "SfxLbl", "SFX Volume: 80%", 16, TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                new Vector2(0.08f, 0.30f), new Vector2(0.78f, 0.39f), Vector2.zero, Vector2.zero,
                _bodyFont, FontStyle.Normal);
            _sfxSlider = BloodlinesUIHelper.CreateSlider(modal, "SfxSlider", _theme, _white,
                new Vector2(0.08f, 0.20f), new Vector2(0.78f, 0.29f),
                val => { if (BattleManager.Instance?.Audio != null) BattleManager.Instance.Audio.SfxVolume = val; });
            _sfxMuteIcon = CreateSmallIconToggle(modal, "SfxMuteBtn",
                new Vector2(0.82f, 0.19f), new Vector2(0.92f, 0.31f),
                () => { if (BattleManager.Instance?.Audio != null) BattleManager.Instance.Audio.IsSfxMuted = !BattleManager.Instance.Audio.IsSfxMuted; });

            BloodlinesUIHelper.CreateButton(modal, "ResetAudioBtn", "Reset", 16, _bodyFont, b1, _white, false,
                new Vector2(0.08f, 0.05f), new Vector2(0.47f, 0.15f), Vector2.zero, Vector2.zero,
                () =>
                {
                    ProceduralAudio a = BattleManager.Instance?.Audio;
                    if (a != null) { a.MusicVolume = 0.45f; a.SfxVolume = 0.80f; a.IsMuted = false; }
                });

            BloodlinesUIHelper.CreateButton(modal, "CloseAudioBtn", "Apply", 20, _displayFont, b3, _white, true,
                new Vector2(0.53f, 0.05f), new Vector2(0.92f, 0.15f), Vector2.zero, Vector2.zero,
                () => _settingsModalRoot.SetActive(false));

            _settingsModalRoot.SetActive(false);
        }

        private void BuildOutcomeModal(Transform root)
        {
            RectTransform modal = BloodlinesUIHelper.CreatePanel(root, "OutcomeModal", _theme, _white,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(-330f, -225f), new Vector2(330f, 225f), useMainMenuFrame: true, redOutline: true);
            _outcomeModalRoot = modal.gameObject;

            BloodlinesUIHelper.CreateCloseButton(modal, _theme, _white, () => _modalDismissed = true);

            _modalTitle = BloodlinesUIHelper.CreateText(modal, "ModalTitle", "Victory", 44, TextAnchor.MiddleCenter, BloodlinesUIHelper.RedHover,
                new Vector2(0f, 0.72f), new Vector2(1f, 0.95f), Vector2.zero, Vector2.zero,
                _displayFont, FontStyle.Normal);

            _modalBody = BloodlinesUIHelper.CreateText(modal, "ModalBody", "", 17, TextAnchor.MiddleCenter, BloodlinesUIHelper.MainWhite,
                new Vector2(0.08f, 0.25f), new Vector2(0.92f, 0.72f), Vector2.zero, Vector2.zero,
                _bodyFont, FontStyle.Normal);

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;

            BloodlinesUIHelper.CreateButton(modal, "InspectBtn", "Inspect Field", 14, _bodyFont, b1, _white, false,
                new Vector2(0.05f, 0.06f), new Vector2(0.27f, 0.20f), Vector2.zero, Vector2.zero,
                () => _modalDismissed = true);

            BloodlinesUIHelper.CreateButton(modal, "OutcomeSkillBtn", "Skill Tree", 14, _bodyFont, b1, _white, false,
                new Vector2(0.285f, 0.06f), new Vector2(0.50f, 0.20f), Vector2.zero, Vector2.zero,
                () =>
                {
                    if (BattleManager.Instance != null)
                        BattleManager.Instance.OpenSkillTree(BattleManager.Instance.Phase);
                });

            StyledButton menuOutBtn = BloodlinesUIHelper.CreateButton(modal, "MenuOutBtn", "Main Menu", 14, _bodyFont, b1, _white, false,
                new Vector2(0.515f, 0.06f), new Vector2(0.72f, 0.20f), Vector2.zero, Vector2.zero,
                () =>
                {
                    _modalDismissed = false;
                    BattleManager.Instance?.OpenMainMenu();
                });
            _outcomeMenuBtnObj = menuOutBtn.button.gameObject;

            StyledButton playAgainBtn = BloodlinesUIHelper.CreateButton(modal, "PlayAgainBtn", "Play Again", 21, _displayFont, b3, _white, true,
                new Vector2(0.735f, 0.06f), new Vector2(0.95f, 0.20f), Vector2.zero, Vector2.zero,
                () =>
                {
                    _modalDismissed = false;
                    BattleManager.Instance?.SetupNewBattle(newMap: true);
                });
            _outcomePlayAgainBtnObj = playAgainBtn.button.gameObject;

            _returnToWorldMapBtn = BloodlinesUIHelper.CreateButton(modal, "ReturnToWorldMapBtn", "Return to World Map", 21, _displayFont, b3, _white, true,
                new Vector2(0.515f, 0.06f), new Vector2(0.95f, 0.20f), Vector2.zero, Vector2.zero,
                () =>
                {
                    _modalDismissed = false;
                    BattleManager.Instance?.CompleteCampaignBattleAndReturn();
                });
            _returnToWorldMapBtn.button.gameObject.SetActive(false);

            _outcomeModalRoot.SetActive(false);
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

        private void RefreshTopBar(BattleManager mgr)
        {
            _phaseText.text = mgr.Phase == BattlePhase.Deployment ? "Deployment Phase"
                : mgr.Phase == BattlePhase.Battle ? (mgr.IsPaused ? "Battle (Paused)" : "Battle Joined")
                : mgr.Phase == BattlePhase.Victory ? "Victory" : "Defeat";

            int mins = Mathf.FloorToInt(mgr.BattleTime / 60f);
            int secs = Mathf.FloorToInt(mgr.BattleTime % 60f);
            _clockText.text = $"{mins:00}:{secs:00}";

            int pActive = mgr.CountActiveCombatSquads(Faction.Player);
            int pTotal = mgr.CountTotalCombatSquads(Faction.Player);
            int eActive = mgr.CountActiveCombatSquads(Faction.Enemy);
            int eTotal = mgr.CountTotalCombatSquads(Faction.Enemy);
            _tallyText.text = $"Ours: {pActive}/{pTotal}  |  Enemy: {eActive}/{eTotal}";

            BloodlinesUIHelper.SetButtonActiveStyle(_pauseBtn, _white, mgr.IsPaused);
            _pauseBtn.label.text = mgr.IsPaused ? "Play" : "||";
            BloodlinesUIHelper.SetButtonActiveStyle(_speed05Btn, _white, Mathf.Approximately(mgr.TimeScale, 0.5f) && !mgr.IsPaused);
            BloodlinesUIHelper.SetButtonActiveStyle(_speed1Btn, _white, Mathf.Approximately(mgr.TimeScale, 1f) && !mgr.IsPaused);
            BloodlinesUIHelper.SetButtonActiveStyle(_speed2Btn, _white, Mathf.Approximately(mgr.TimeScale, 2f) && !mgr.IsPaused);

            if (mgr.Audio != null && _theme != null)
            {
                _muteIconImg.sprite = mgr.Audio.IsMuted ? _theme.soundOffRed : _theme.soundOnRed;
            }

            bool isCampaign = mgr.IsCampaignBattle;
            if (_topMenuBtnObj != null) _topMenuBtnObj.SetActive(!isCampaign);
            if (_topNewFieldBtnObj != null) _topNewFieldBtnObj.SetActive(!isCampaign);
            if (_topRestartBtnObj != null) _topRestartBtnObj.SetActive(!isCampaign);
            if (_topCampaignReturnBtn.button != null)
            {
                _topCampaignReturnBtn.button.gameObject.SetActive(isCampaign);
                if (isCampaign && _topCampaignReturnBtn.label != null)
                {
                    _topCampaignReturnBtn.label.text = (mgr.Phase == BattlePhase.Victory || mgr.Phase == BattlePhase.Defeat)
                        ? "Return to Map"
                        : "Retreat to Map";
                }
            }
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

            // Hide unused roster slots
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
                    $"LMB: Select / Box / Deploy Drag\n{rmbLine}\n[1] Hold  [2] Advance  [3] Retreat{extra}\nSpace: Pause | WASD/Wheel: Camera | Tab: Cmd";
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
            _dispatchText.text = sb.ToString();
        }

        private void RefreshAudioSettingsModal(BattleManager mgr)
        {
            if (_settingsModalRoot == null || !_settingsModalRoot.activeSelf || mgr.Audio == null) return;

            ProceduralAudio audio = mgr.Audio;
            _trackNameText.text = $"Track: {audio.CurrentTrackName}";
            _musicSlider.SetValueWithoutNotify(audio.MusicVolume);
            _sfxSlider.SetValueWithoutNotify(audio.SfxVolume);

            _musicPctText.text = audio.IsMusicMuted
                ? "Music volume: muted"
                : $"Music volume: {Mathf.RoundToInt(audio.MusicVolume * 100f)}%";
            _sfxPctText.text = audio.IsSfxMuted
                ? "SFX volume: muted"
                : $"SFX volume: {Mathf.RoundToInt(audio.SfxVolume * 100f)}%";

            if (_theme != null)
            {
                _musicMuteIcon.sprite = audio.IsMusicMuted ? _theme.soundOffGrey : _theme.soundOnRed;
                _sfxMuteIcon.sprite = audio.IsSfxMuted ? _theme.soundOffGrey : _theme.soundOnRed;
            }
        }

        private void RefreshOutcomeModal(BattleManager mgr)
        {
            bool show = (mgr.Phase == BattlePhase.Victory || mgr.Phase == BattlePhase.Defeat) && !_modalDismissed;
            _outcomeModalRoot.SetActive(show);
            if (!show) return;

            _modalTitle.text = mgr.Phase == BattlePhase.Victory ? "Victory" : "Defeat";
            _modalTitle.color = mgr.Phase == BattlePhase.Victory
                ? new Color(0.85f, 0.80f, 0.52f, 1f)
                : BloodlinesUIHelper.RedHover;

            int mins = Mathf.FloorToInt(mgr.BattleTime / 60f);
            int secs = Mathf.FloorToInt(mgr.BattleTime % 60f);
            int pActive = mgr.CountActiveCombatSquads(Faction.Player);
            int pTotal = mgr.CountTotalCombatSquads(Faction.Player);
            int eActive = mgr.CountActiveCombatSquads(Faction.Enemy);
            int eTotal = mgr.CountTotalCombatSquads(Faction.Enemy);

            bool isCampaign = mgr.IsCampaignBattle;
            if (_outcomeMenuBtnObj != null) _outcomeMenuBtnObj.SetActive(!isCampaign);
            if (_outcomePlayAgainBtnObj != null) _outcomePlayAgainBtnObj.SetActive(!isCampaign);
            if (_returnToWorldMapBtn.button != null) _returnToWorldMapBtn.button.gameObject.SetActive(isCampaign);

            string titleLine = isCampaign && !string.IsNullOrEmpty(mgr.ActiveCampaignBattle.battleTitle)
                ? $"{mgr.ActiveCampaignBattle.battleTitle}\n"
                : "";

            string spLine = mgr.LastBattlePointsAwarded > 0 && mgr.Skills != null
                ? $"Skill Points Earned: +{mgr.LastBattlePointsAwarded} SP  (Available: {mgr.Skills.AvailablePoints} SP)\n\n"
                : "";

            _modalBody.text =
                titleLine +
                $"Battle Duration: {mins:00}:{secs:00}\n\n" +
                spLine +
                $"Your Combat Squads Intact: {pActive} / {pTotal}\n" +
                $"Enemy Combat Squads Intact: {eActive} / {eTotal}\n\n" +
                $"Couriers Sent: {mgr.Couriers.PlayerCouriersSent}  |  Delivered: {mgr.Couriers.PlayerCouriersDelivered}\n" +
                $"Couriers Lost: {mgr.Couriers.PlayerCouriersIntercepted}  |  Enemy Riders Intercepted: {mgr.Couriers.EnemyCouriersIntercepted}\n\n" +
                (isCampaign
                    ? "Return to the Congia World Map to record casualties, spoils, and territory changes."
                    : "Fog of War is lifted so you may inspect the battlefield.");
        }
    }
}
