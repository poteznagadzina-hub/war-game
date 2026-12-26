using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace WarGame.Campaign
{
    /// <summary>
    /// Grand-strategy Bloodlines HUD active exclusively during BattlePhase.CampaignMap.
    /// Provides the Top Strategic Bar, Quick Save/Load Modal, Bottom-Right Map Mode Bar &
    /// Hovered Fief Tooltip, Bottom-Left Chronicle Ticker, and Top-Center Toast / Urgent Alert Banner.
    /// </summary>
    public partial class CampaignHUD : MonoBehaviour
    {
        private const int MaxChronicleRows = 6;
        private const float ToastDurationSec = 4.2f;
        private const float ToastFadeSec = 0.8f;

        private BloodlinesUITheme _theme;
        private CampaignManager _manager;
        private Font _displayFont;
        private Font _bodyFont;
        private Sprite _white;

        private GameObject _hudRoot;

        // Top Strategic Bar
        private Image _kingdomBadgeImg;
        private Text _kingdomHeaderText;
        private Text _lordTitleText;
        private Text _resourcesText;
        private Text _dateText;
        private StyledButton _pauseBtn;
        private StyledButton _speed1Btn;
        private StyledButton _speed2Btn;
        private StyledButton _speed4Btn;
        private StyledButton _politicsBtn;
        private GameObject _politicsBadgeObj;
        private Text _politicsBadgeText;

        // Top-Center Urgent Alert & Toast
        private GameObject _urgentBannerObj;
        private Image _urgentBannerOutline;
        private Text _urgentBannerText;
        private RectTransform _toastRt;
        private CanvasGroup _toastGroup;
        private Image _toastAccentImg;
        private Text _toastText;
        private float _toastTimer;

        // Bottom-Left Chronicle Ticker
        private class ChronicleRowUI
        {
            public GameObject go;
            public Button btn;
            public Image bg;
            public Text text;
            public int focusFiefId;
        }
        private readonly List<ChronicleRowUI> _chronicleRows = new List<ChronicleRowUI>(MaxChronicleRows);
        private Text _armyStatusText;

        // Bottom-Right Map Mode Bar & Hovered Fief Tooltip
        private readonly Dictionary<MapMode, StyledButton> _mapModeButtons = new Dictionary<MapMode, StyledButton>();
        private RectTransform _tooltipRt;
        private GameObject _tooltipObj;
        private Image _tooltipSwatchImg;
        private Text _tooltipHeaderText;
        private Text _tooltipBodyText;

        // Quick Save/Load Modal (parented directly to canvasRoot so it stacks cleanly above all panels)
        private GameObject _saveModalRoot;
        private InputField _saveSlotInput;
        private RectTransform _saveModalListContent;
        private Text _saveModalEmptyText;

        private bool _wasCampaignMap;
        private int _lastSeenSpeedLevel = -1;
        private bool _lastFiefPanelOpen;

        public void Initialize(Transform canvasRoot, BloodlinesUITheme theme, CampaignManager manager)
        {
            _theme = theme;
            _manager = manager;

            Font fallback = ProceduralArt.GetGameFont();
            _displayFont = theme != null && theme.displayFont != null ? theme.displayFont : fallback;
            _bodyFont = theme != null && theme.bodyFont != null ? theme.bodyFont : fallback;
            _white = ProceduralArt.GetWhitePixel();

            BuildHUD(canvasRoot);
            BuildQuickSaveModal(canvasRoot);
            BuildCampaignPauseMenu(canvasRoot);

            _hudRoot.SetActive(false);
            _saveModalRoot.SetActive(false);
        }

        public void RefreshNow()
        {
            if (_hudRoot == null || _manager == null || _manager.State == null) return;

            CampaignState state = _manager.State;
            CongiaWorldBlueprint world = _manager.World;
            LordState player = state.GetPlayerLord();
            KingdomState kingdom = player != null ? state.GetKingdom(player.kingdomId) : null;

            RefreshTopBar(state, world, player, kingdom);
            RefreshUrgentAlert(state, world, player, kingdom);
            _manager.AlertsUI?.RefreshNow();
            RefreshChronicle(state, world, player);
            RefreshMapModeBar();
            RefreshHoveredTooltip(state, world, player);
        }

        public void ShowToast(string message, Color color)
        {
            if (_toastRt == null || _toastText == null || string.IsNullOrEmpty(message)) return;

            _toastText.text = message;
            _toastText.color = Color.Lerp(BloodlinesUIHelper.MainWhite, color, 0.35f);
            if (_toastAccentImg != null) _toastAccentImg.color = color;

            _toastTimer = ToastDurationSec;
            _toastRt.gameObject.SetActive(true);
            if (_toastGroup != null) _toastGroup.alpha = 1f;
            UpdateToastVerticalPosition();
        }

        private void Update()
        {
            BattleManager bm = BattleManager.Instance;
            bool isCampaignMap = bm != null && bm.Phase == BattlePhase.CampaignMap && _manager != null && _manager.State != null;

            if (_hudRoot != null && _hudRoot.activeSelf != isCampaignMap)
            {
                _hudRoot.SetActive(isCampaignMap);
            }
            _manager?.AlertsUI?.SetVisible(isCampaignMap);

            if (!isCampaignMap)
            {
                if (_saveModalRoot != null && _saveModalRoot.activeSelf)
                    _saveModalRoot.SetActive(false);
                if (_pauseMenuRoot != null && _pauseMenuRoot.activeSelf)
                    _pauseMenuRoot.SetActive(false);
                _wasCampaignMap = false;
                return;
            }

            if (!_wasCampaignMap)
            {
                _wasCampaignMap = true;
                RefreshNow();
            }

            // Escape precedence is handled centrally in CampaignManager.Update() to avoid double-triggers.

            // Keep speed button highlights synced even if hotkeys toggled pause/speed without advancing a day
            if (_manager.Sim != null && _manager.Sim.SpeedLevel != _lastSeenSpeedLevel)
            {
                _lastSeenSpeedLevel = _manager.Sim.SpeedLevel;
                RefreshSpeedButtons();
            }

            // Reposition hover tooltip cleanly whenever FiefInspectorPanel opens/closes
            bool fiefOpen = _manager.FiefPanel != null && _manager.FiefPanel.IsOpen;
            if (fiefOpen != _lastFiefPanelOpen)
            {
                _lastFiefPanelOpen = fiefOpen;
                UpdateTooltipAnchor(fiefOpen);
            }

            // Animate pulsing urgent alert outline
            if (_urgentBannerObj != null && _urgentBannerObj.activeSelf && _urgentBannerOutline != null)
            {
                float pulse = 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 4.5f);
                _urgentBannerOutline.color = Color.Lerp(BloodlinesUIHelper.MainRed, BloodlinesUIHelper.GoldAccent, pulse);
            }

            // Animate transient toast fade-out
            if (_toastTimer > 0f && _toastRt != null && _toastRt.gameObject.activeSelf)
            {
                _toastTimer -= Time.unscaledDeltaTime;
                if (_toastTimer <= 0f)
                {
                    _toastRt.gameObject.SetActive(false);
                }
                else if (_toastGroup != null)
                {
                    _toastGroup.alpha = _toastTimer < ToastFadeSec ? Mathf.Clamp01(_toastTimer / ToastFadeSec) : 1f;
                }
            }
        }

        // =========================================================================
        // UI CONSTRUCTION
        // =========================================================================

        private void BuildHUD(Transform canvasRoot)
        {
            _hudRoot = new GameObject("CampaignHUDRoot");
            _hudRoot.transform.SetParent(canvasRoot, false);
            RectTransform rootRt = _hudRoot.AddComponent<RectTransform>();
            rootRt.anchorMin = Vector2.zero;
            rootRt.anchorMax = Vector2.one;
            rootRt.offsetMin = Vector2.zero;
            rootRt.offsetMax = Vector2.zero;

            BuildTopStrategicBar(_hudRoot.transform);
            BuildTopCenterBanners(_hudRoot.transform);
            BuildChronicleTicker(_hudRoot.transform);
            BuildMapModeAndTooltip(_hudRoot.transform);
        }

        private void BuildTopStrategicBar(Transform parent)
        {
            RectTransform bar = BloodlinesUIHelper.CreatePanel(parent, "TopStrategicBar", _theme, _white,
                new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(6f, -64f), new Vector2(-6f, -4f), useMainMenuFrame: false, redOutline: false);

            // 1) Left: Kingdom badge + FullName + Political System + Lord Rank & Name (clickable -> Focus Player Army)
            GameObject realmBtnGo = new GameObject("RealmFocusBtn");
            realmBtnGo.transform.SetParent(bar, false);
            RectTransform rbRt = realmBtnGo.AddComponent<RectTransform>();
            rbRt.anchorMin = new Vector2(0f, 0f);
            rbRt.anchorMax = new Vector2(0f, 1f);
            rbRt.offsetMin = new Vector2(8f, 4f);
            rbRt.offsetMax = new Vector2(394f, -4f);

            Image rbImg = realmBtnGo.AddComponent<Image>();
            rbImg.sprite = _white;
            rbImg.color = new Color(0.11f, 0.10f, 0.10f, 0.72f);
            Button realmBtn = realmBtnGo.AddComponent<Button>();
            realmBtn.targetGraphic = rbImg;
            realmBtn.onClick.AddListener(() => _manager?.FocusOnPlayerArmy());
            realmBtnGo.AddComponent<UIButtonSound>();
            TooltipTrigger.Attach(realmBtnGo, "Focus Warhost", "Center camera on your active warhost.", "Home");

            GameObject badgeGo = new GameObject("KingdomColorBadge");
            badgeGo.transform.SetParent(rbRt, false);
            RectTransform bRt = badgeGo.AddComponent<RectTransform>();
            bRt.anchorMin = new Vector2(0f, 0f);
            bRt.anchorMax = new Vector2(0f, 1f);
            bRt.offsetMin = new Vector2(4f, 6f);
            bRt.offsetMax = new Vector2(18f, -6f);
            _kingdomBadgeImg = badgeGo.AddComponent<Image>();
            _kingdomBadgeImg.sprite = _white;
            _kingdomBadgeImg.color = BloodlinesUIHelper.MainRed;
            _kingdomBadgeImg.raycastTarget = false;

            _kingdomHeaderText = BloodlinesUIHelper.CreateText(rbRt, "KingdomHeader", "Realm of Congia", 15,
                TextAnchor.MiddleLeft, BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 0.50f), new Vector2(1f, 1f), new Vector2(26f, 0f), new Vector2(-6f, -2f),
                _bodyFont, FontStyle.Bold);
            _kingdomHeaderText.raycastTarget = false;

            GameObject titleBtnGo = new GameObject("LordTitleProfileBtn");
            titleBtnGo.transform.SetParent(rbRt, false);
            RectTransform tbRt = titleBtnGo.AddComponent<RectTransform>();
            tbRt.anchorMin = new Vector2(0f, 0f);
            tbRt.anchorMax = new Vector2(1f, 0.52f);
            tbRt.offsetMin = new Vector2(24f, 1f);
            tbRt.offsetMax = new Vector2(-4f, 0f);
            Image tbImg = titleBtnGo.AddComponent<Image>();
            tbImg.sprite = _white;
            tbImg.color = new Color(0f, 0f, 0f, 0.01f);
            Button titleBtn = titleBtnGo.AddComponent<Button>();
            titleBtn.targetGraphic = tbImg;
            titleBtn.onClick.AddListener(() =>
            {
                LordState p = _manager?.State?.GetPlayerLord();
                if (p != null) _manager.OpenCharacterSheet(p.id);
            });
            titleBtnGo.AddComponent<UIButtonSound>();

            _lordTitleText = BloodlinesUIHelper.CreateText(tbRt, "LordTitle", "Baron Aldric", 13,
                TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                Vector2.zero, Vector2.one, new Vector2(2f, 0f), new Vector2(-2f, 0f),
                _bodyFont, FontStyle.Normal);
            _lordTitleText.raycastTarget = false;

            // 2) Resources Strip (Treasury + monthly net, Influence, Renown)
            _resourcesText = BloodlinesUIHelper.CreateText(bar, "ResourcesStrip", "", 14, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(404f, 4f), new Vector2(800f, -4f),
                _bodyFont, FontStyle.Bold);
            _resourcesText.raycastTarget = true;
            TooltipTrigger.AttachDynamic(_resourcesText.gameObject, () =>
            {
                if (_manager == null || _manager.State == null || _manager.World == null) return null;
                return MathBreakdownBuilder.BuildTreasuryIncome(_manager.State, _manager.World, _manager.State.GetPlayerLord());
            });

            // 3) Calendar Date & Season
            _dateText = BloodlinesUIHelper.CreateText(bar, "CalendarDate", "1 Mar, 576 AE\nSpring", 14,
                TextAnchor.MiddleCenter, BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(804f, 4f), new Vector2(972f, -4f),
                _bodyFont, FontStyle.Bold);
            _dateText.raycastTarget = false;

            // 4) Speed Controls (Pause, 1x, 2x, 4x)
            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;

            _pauseBtn = BloodlinesUIHelper.CreateButton(bar, "SpeedPauseBtn", "||", 15, _bodyFont, b1, _white, true,
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(978f, -20f), new Vector2(1030f, 20f),
                () => _manager?.Sim?.TogglePause());
            TooltipTrigger.Attach(_pauseBtn.button.gameObject, "Pause / Resume", "Toggle the campaign simulation clock.", "Space");

            _speed1Btn = BloodlinesUIHelper.CreateButton(bar, "Speed1Btn", "1x", 15, _bodyFont, b1, _white, false,
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(1035f, -20f), new Vector2(1081f, 20f),
                () => _manager?.Sim?.SetSpeed(1));
            TooltipTrigger.Attach(_speed1Btn.button.gameObject, "Speed 1x", "Normal campaign pace.", "1");

            _speed2Btn = BloodlinesUIHelper.CreateButton(bar, "Speed2Btn", "2x", 15, _bodyFont, b1, _white, false,
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(1086f, -20f), new Vector2(1132f, 20f),
                () => _manager?.Sim?.SetSpeed(2));
            TooltipTrigger.Attach(_speed2Btn.button.gameObject, "Speed 2x", "Double campaign pace.", "2");

            _speed4Btn = BloodlinesUIHelper.CreateButton(bar, "Speed4Btn", "4x", 15, _bodyFont, b1, _white, false,
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(1137f, -20f), new Vector2(1183f, 20f),
                () => _manager?.Sim?.SetSpeed(3));
            TooltipTrigger.Attach(_speed4Btn.button.gameObject, "Speed 4x", "Rapid campaign pace.", "3");

            // 5) Right Action Drawer Buttons
            Transform hudParent = bar.parent != null ? bar.parent : bar;
            StyledButton dynBtn = BloodlinesUIHelper.CreateButton(hudParent, "DynastyBtn", "Dynasty & Court", 14, _bodyFont, b1, _white, false,
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-446f, -106f), new Vector2(-304f, -68f),
                () => _manager?.OpenDynastyModal(0));
            TooltipTrigger.Attach(dynBtn.button.gameObject, "Dynasty & Court", "Manage family, marriages, intrigue, spy networks, and universities.");

            StyledButton ecoBtn = BloodlinesUIHelper.CreateButton(hudParent, "EconomyBtn", "Economy Ledger", 14, _bodyFont, b1, _white, false,
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-298f, -106f), new Vector2(-156f, -68f),
                () => _manager?.OpenEconomyModal(0));
            TooltipTrigger.Attach(ecoBtn.button.gameObject, "Grand Ledger", "Inspect markets, arbitrage opportunities, trade cargo, and caravans.", "L");

            StyledButton trsBtn = BloodlinesUIHelper.CreateButton(hudParent, "TreasuryBtn", "Treasury & Mint", 14, _bodyFont, b1, _white, false,
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-150f, -106f), new Vector2(-10f, -68f),
                () => _manager?.OpenTreasuryModal(0));
            TooltipTrigger.Attach(trsBtn.button.gameObject, "Treasury & Mint", "Configure taxes, currency debasement, and banking loans.");

            StyledButton warBtn = BloodlinesUIHelper.CreateButton(bar, "WarhostBtn", "Warhost", 15, _bodyFont, b1, _white, false,
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-746f, -21f), new Vector2(-630f, 21f),
                () => _manager?.OpenWarhostModal());
            TooltipTrigger.Attach(warBtn.button.gameObject, "Warhost", "Inspect regiments, veterans, battle honors, and recruit troops.");

            StyledButton glossaryBtn = BloodlinesUIHelper.CreateButton(bar, "GlossaryBtn", "?", 16, _bodyFont, b1, _white, false,
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-622f, -21f), new Vector2(-588f, 21f),
                () => _manager?.ToggleGlossaryModal());
            TooltipTrigger.Attach(glossaryBtn.button.gameObject, "Glossary & Reference", "Search definitions for campaign rules, economy, dynasty, and intel.");

            _politicsBtn = BloodlinesUIHelper.CreateButton(bar, "PoliticsBtn", "Politics & Council", 15, _bodyFont, b1, _white, false,
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-580f, -21f), new Vector2(-390f, 21f),
                () => _manager?.OpenPoliticsModal(0));
            TooltipTrigger.Attach(_politicsBtn.button.gameObject, "Politics & Council", "Vote on realm motions, factions, and fief grants.");

            // Live notification badge on Politics & Council button
            _politicsBadgeObj = new GameObject("PoliticsCountBadge");
            _politicsBadgeObj.transform.SetParent(_politicsBtn.button.transform, false);
            RectTransform pbRt = _politicsBadgeObj.AddComponent<RectTransform>();
            pbRt.anchorMin = new Vector2(1f, 1f);
            pbRt.anchorMax = new Vector2(1f, 1f);
            pbRt.offsetMin = new Vector2(-24f, -16f);
            pbRt.offsetMax = new Vector2(6f, 10f);
            Image pbImg = _politicsBadgeObj.AddComponent<Image>();
            pbImg.sprite = _white;
            pbImg.color = BloodlinesUIHelper.RedHover;
            pbImg.raycastTarget = false;
            _politicsBadgeText = BloodlinesUIHelper.CreateText(pbRt, "Count", "1", 12, TextAnchor.MiddleCenter,
                Color.white, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, _bodyFont, FontStyle.Bold);
            _politicsBadgeText.raycastTarget = false;
            _politicsBadgeObj.SetActive(false);

            StyledButton dipBtn = BloodlinesUIHelper.CreateButton(bar, "DiplomacyBtn", "Diplomacy & Trade", 15, _bodyFont, b1, _white, false,
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-382f, -21f), new Vector2(-196f, 21f),
                () => _manager?.OpenDiplomacyModal(0));
            TooltipTrigger.Attach(dipBtn.button.gameObject, "Diplomacy & Trade", "Manage relations, wars, peace treaties, and trade pacts.");

            StyledButton saveBtn = BloodlinesUIHelper.CreateButton(bar, "SaveBtn", "Save", 15, _bodyFont, b1, _white, false,
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-188f, -21f), new Vector2(-102f, 21f),
                ToggleQuickSaveModal);
            TooltipTrigger.Attach(saveBtn.button.gameObject, "Save / Load", "Open campaign save slots and quicksave menu.");

            StyledButton menuBtn = BloodlinesUIHelper.CreateButton(bar, "MenuBtn", "Menu", 15, _bodyFont, b3, _white, false,
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-94f, -21f), new Vector2(-10f, 21f),
                TogglePauseMenu);
            TooltipTrigger.Attach(menuBtn.button.gameObject, "Pause / Menu", "Open pause, options, save, and main menu.", "Esc");
        }

        private void BuildTopCenterBanners(Transform parent)
        {
            // Urgent pulsing alert pill (Fief Grant / Sealed Auction / Clan Challenge)
            _urgentBannerObj = new GameObject("UrgentPoliticsAlertPill");
            _urgentBannerObj.transform.SetParent(parent, false);
            RectTransform uRt = _urgentBannerObj.AddComponent<RectTransform>();
            uRt.anchorMin = new Vector2(0.5f, 1f);
            uRt.anchorMax = new Vector2(0.5f, 1f);
            uRt.offsetMin = new Vector2(-330f, -114f);
            uRt.offsetMax = new Vector2(330f, -72f);

            _urgentBannerOutline = _urgentBannerObj.AddComponent<Image>();
            _urgentBannerOutline.sprite = _white;
            _urgentBannerOutline.color = BloodlinesUIHelper.GoldAccent;

            GameObject uInner = new GameObject("Inner");
            uInner.transform.SetParent(uRt, false);
            RectTransform uiRt = uInner.AddComponent<RectTransform>();
            uiRt.anchorMin = Vector2.zero;
            uiRt.anchorMax = Vector2.one;
            uiRt.offsetMin = new Vector2(2f, 2f);
            uiRt.offsetMax = new Vector2(-2f, -2f);
            Image uBg = uInner.AddComponent<Image>();
            uBg.sprite = _white;
            uBg.color = new Color(0.24f, 0.05f, 0.04f, 0.94f);

            Button uBtn = _urgentBannerObj.AddComponent<Button>();
            uBtn.targetGraphic = uBg;
            uBtn.onClick.AddListener(() =>
            {
                if (_manager == null || _manager.State == null) return;
                CampaignActionRoute route = CaptivitySystem.IsPlayerImprisoned(_manager.State)
                    ? CampaignActionRoute.OpenDynasty(DynastyTab.PrisonersAndHostages)
                    : (_manager.Sim != null && _manager.Sim.GetPendingGrandStoryCount() > 0
                        ? CampaignActionRoute.OpenGrandStory()
                        : CampaignActionRoute.OpenPolitics(1));
                if (_manager.ActionRouter != null)
                    _manager.ActionRouter.Dispatch(route);
                else
                    CampaignActionRouter.Execute(route);
            });
            UIButtonSound sfx = _urgentBannerObj.AddComponent<UIButtonSound>();
            sfx.soundKind = UIButtonSoundKind.Confirm;

            _urgentBannerText = BloodlinesUIHelper.CreateText(uiRt, "AlertText", "", 15, TextAnchor.MiddleCenter,
                BloodlinesUIHelper.GoldAccent,
                Vector2.zero, Vector2.one, new Vector2(14f, 2f), new Vector2(-14f, -2f),
                _bodyFont, FontStyle.Bold);
            _urgentBannerText.raycastTarget = false;
            _urgentBannerObj.SetActive(false);

            // Transient Toast Banner
            GameObject toastGo = new GameObject("CampaignToastBanner");
            toastGo.transform.SetParent(parent, false);
            _toastRt = toastGo.AddComponent<RectTransform>();
            _toastRt.anchorMin = new Vector2(0.5f, 1f);
            _toastRt.anchorMax = new Vector2(0.5f, 1f);
            _toastRt.offsetMin = new Vector2(-320f, -116f);
            _toastRt.offsetMax = new Vector2(320f, -74f);

            _toastGroup = toastGo.AddComponent<CanvasGroup>();
            _toastGroup.blocksRaycasts = false;
            _toastGroup.interactable = false;

            Image tBg = toastGo.AddComponent<Image>();
            tBg.sprite = _white;
            tBg.color = new Color(0.08f, 0.07f, 0.07f, 0.92f);
            tBg.raycastTarget = false;

            GameObject accent = new GameObject("Accent");
            accent.transform.SetParent(_toastRt, false);
            RectTransform aRt = accent.AddComponent<RectTransform>();
            aRt.anchorMin = new Vector2(0f, 0f);
            aRt.anchorMax = new Vector2(0f, 1f);
            aRt.offsetMin = Vector2.zero;
            aRt.offsetMax = new Vector2(6f, 0f);
            _toastAccentImg = accent.AddComponent<Image>();
            _toastAccentImg.sprite = _white;
            _toastAccentImg.color = BloodlinesUIHelper.GoldAccent;
            _toastAccentImg.raycastTarget = false;

            _toastText = BloodlinesUIHelper.CreateText(_toastRt, "ToastText", "", 15, TextAnchor.MiddleCenter,
                BloodlinesUIHelper.MainWhite,
                Vector2.zero, Vector2.one, new Vector2(14f, 4f), new Vector2(-12f, -4f),
                _bodyFont, FontStyle.Bold);
            _toastText.raycastTarget = false;
            toastGo.SetActive(false);
        }

        private void BuildChronicleTicker(Transform parent)
        {
            RectTransform panel = BloodlinesUIHelper.CreatePanel(parent, "ChroniclePanel", _theme, _white,
                new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(8f, 8f), new Vector2(506f, 224f), useMainMenuFrame: false, redOutline: false);

            // Top row: Chronicle Header + Player Army Status + Focus button
            BloodlinesUIHelper.CreateText(panel, "ChronHdr", "Chronicle of Congia", 18, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.RedHover,
                new Vector2(0f, 1f), new Vector2(0.45f, 1f), new Vector2(12f, -32f), new Vector2(0f, -4f),
                _displayFont, FontStyle.Normal);

            _armyStatusText = BloodlinesUIHelper.CreateText(panel, "ArmyStatus", "Warhost Ready", 12,
                TextAnchor.MiddleRight, BloodlinesUIHelper.GoldAccent,
                new Vector2(0.42f, 1f), new Vector2(1f, 1f), new Vector2(0f, -32f), new Vector2(-78f, -4f),
                _bodyFont, FontStyle.Bold);
            _armyStatusText.resizeTextForBestFit = true;
            _armyStatusText.resizeTextMinSize = 9;
            _armyStatusText.resizeTextMaxSize = 12;
            _armyStatusText.raycastTarget = true;
            TooltipTrigger.AttachDynamic(_armyStatusText.gameObject, () =>
            {
                if (_manager == null || _manager.State == null || _manager.World == null) return null;
                LordState p = _manager.State.GetPlayerLord();
                if (p != null && p.army != null && p.army.isInSiege && p.army.currentFiefId > 0)
                    return MathBreakdownBuilder.BuildSiegeProgress(_manager.State, _manager.World, p.army.currentFiefId);
                return MathBreakdownBuilder.BuildArmyStrength(_manager.State, _manager.World, p);
            });

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            StyledButton focusArmyBtn = BloodlinesUIHelper.CreateButton(panel, "FocusArmyBtn", "Army", 12, _bodyFont, b1, _white, false,
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-72f, -30f), new Vector2(-8f, -6f),
                () => _manager?.FocusOnPlayerArmy());
            TooltipTrigger.Attach(focusArmyBtn.button.gameObject, "Focus Warhost", "Center camera on your warhost.", "Home");

            // 6 pooled clickable chronicle rows
            _chronicleRows.Clear();
            float topY = -36f;
            float rowH = 28f;
            for (int i = 0; i < MaxChronicleRows; i++)
            {
                int idx = i;
                GameObject rowGo = new GameObject($"ChronRow_{i}");
                rowGo.transform.SetParent(panel, false);
                RectTransform rRt = rowGo.AddComponent<RectTransform>();
                rRt.anchorMin = new Vector2(0f, 1f);
                rRt.anchorMax = new Vector2(1f, 1f);
                rRt.offsetMin = new Vector2(8f, topY - (i + 1) * rowH);
                rRt.offsetMax = new Vector2(-8f, topY - i * rowH - 2f);

                Image rBg = rowGo.AddComponent<Image>();
                rBg.sprite = _white;
                rBg.color = (i % 2 == 0) ? new Color(0.11f, 0.10f, 0.10f, 0.72f) : new Color(0.08f, 0.08f, 0.08f, 0.52f);

                Button btn = rowGo.AddComponent<Button>();
                btn.targetGraphic = rBg;
                btn.onClick.AddListener(() => OnChronicleRowClicked(idx));

                Text txt = BloodlinesUIHelper.CreateText(rRt, "Txt", "", 12, TextAnchor.MiddleLeft,
                    BloodlinesUIHelper.MainWhite,
                    Vector2.zero, Vector2.one, new Vector2(8f, 1f), new Vector2(-8f, -1f),
                    _bodyFont, FontStyle.Normal);
                txt.raycastTarget = false;

                rowGo.SetActive(false);
                _chronicleRows.Add(new ChronicleRowUI
                {
                    go = rowGo,
                    btn = btn,
                    bg = rBg,
                    text = txt,
                    focusFiefId = -1
                });
            }
        }

        private void BuildMapModeAndTooltip(Transform parent)
        {
            // Bottom-Right Map Mode Bar (8 crisp buttons)
            RectTransform modeBar = BloodlinesUIHelper.CreatePanel(parent, "MapModeBar", _theme, _white,
                new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(-600f, 8f), new Vector2(-8f, 52f), useMainMenuFrame: false, redOutline: false);

            GameObject row = new GameObject("Buttons");
            row.transform.SetParent(modeBar, false);
            RectTransform rowRt = row.AddComponent<RectTransform>();
            rowRt.anchorMin = Vector2.zero;
            rowRt.anchorMax = Vector2.one;
            rowRt.offsetMin = new Vector2(8f, 6f);
            rowRt.offsetMax = new Vector2(-8f, -6f);

            HorizontalLayoutGroup hlg = row.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 6f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;

            _mapModeButtons.Clear();
            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;

            AddMapModeButton(rowRt, MapMode.Political, "Political", b1);
            AddMapModeButton(rowRt, MapMode.WarFronts, "War Fronts", b1);
            AddMapModeButton(rowRt, MapMode.Terrain, "Terrain", b1);
            AddMapModeButton(rowRt, MapMode.Diplomacy, "Diplomacy", b1);
            AddMapModeButton(rowRt, MapMode.FiefOwnership, "Lords/Fiefs", b1);
            AddMapModeButton(rowRt, MapMode.LoyaltyAndFactions, "Loyalty", b1);
            AddMapModeButton(rowRt, MapMode.TradeProsperity, "Trade", b1);
            AddMapModeButton(rowRt, MapMode.PriceHeatmap, "Prices", b1);
            AddMapModeButton(rowRt, MapMode.SupplyDeficit, "Deficits", b1);
            AddMapModeButton(rowRt, MapMode.TradeFlow, "Flows", b1);

            BuildViewSwitcherAndContextStrip(parent);

            // Hovered Fief Tooltip Card right above the View Strip & Legend (non-blocking raycasts!)
            _tooltipRt = BloodlinesUIHelper.CreatePanel(parent, "HoveredFiefTooltip", _theme, _white,
                new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(-438f, 172f), new Vector2(-8f, 348f), useMainMenuFrame: false, redOutline: true);
            _tooltipObj = _tooltipRt.gameObject;

            CanvasGroup cg = _tooltipObj.AddComponent<CanvasGroup>();
            cg.blocksRaycasts = false;
            cg.interactable = false;

            GameObject sw = new GameObject("Swatch");
            sw.transform.SetParent(_tooltipRt, false);
            RectTransform swRt = sw.AddComponent<RectTransform>();
            swRt.anchorMin = new Vector2(0f, 0f);
            swRt.anchorMax = new Vector2(0f, 1f);
            swRt.offsetMin = new Vector2(8f, 10f);
            swRt.offsetMax = new Vector2(16f, -10f);
            _tooltipSwatchImg = sw.AddComponent<Image>();
            _tooltipSwatchImg.sprite = _white;
            _tooltipSwatchImg.raycastTarget = false;

            _tooltipHeaderText = BloodlinesUIHelper.CreateText(_tooltipRt, "Header", "", 16, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(24f, -34f), new Vector2(-10f, -6f),
                _bodyFont, FontStyle.Bold);
            _tooltipHeaderText.raycastTarget = false;

            _tooltipBodyText = BloodlinesUIHelper.CreateText(_tooltipRt, "Body", "", 13, TextAnchor.UpperLeft,
                BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(24f, 8f), new Vector2(-10f, -36f),
                _bodyFont, FontStyle.Normal);
            _tooltipBodyText.raycastTarget = false;

            _tooltipObj.SetActive(false);
        }

        private void AddMapModeButton(Transform parent, MapMode mode, string label, BloodlinesButtonSprites sprites)
        {
            StyledButton sb = BloodlinesUIHelper.CreateButton(parent, $"Mode_{mode}", label, 13, _bodyFont,
                sprites, _white, mode == MapMode.Political, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                () => _manager?.SetMapMode(mode));
            _mapModeButtons[mode] = sb;
        }

        private void BuildQuickSaveModal(Transform canvasRoot)
        {
            _saveModalRoot = new GameObject("QuickSaveModalRoot");
            _saveModalRoot.transform.SetParent(canvasRoot, false);
            RectTransform full = _saveModalRoot.AddComponent<RectTransform>();
            full.anchorMin = Vector2.zero;
            full.anchorMax = Vector2.one;
            full.offsetMin = Vector2.zero;
            full.offsetMax = Vector2.zero;

            Image dim = _saveModalRoot.AddComponent<Image>();
            dim.sprite = _white;
            dim.color = new Color(0.03f, 0.03f, 0.03f, 0.72f);

            RectTransform card = BloodlinesUIHelper.CreatePanel(_saveModalRoot.transform, "SaveModalCard", _theme, _white,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(-410f, -310f), new Vector2(410f, 310f), useMainMenuFrame: true, redOutline: true);

            BloodlinesUIHelper.CreateText(card, "Header", "Save & Load Campaign", 32, TextAnchor.MiddleCenter,
                BloodlinesUIHelper.RedHover,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(20f, -64f), new Vector2(-20f, -10f),
                _displayFont, FontStyle.Normal);

            BloodlinesUIHelper.CreateCloseButton(card, _theme, _white, () => _saveModalRoot.SetActive(false));

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;

            // Save Slot Row
            BloodlinesUIHelper.CreateText(card, "SlotLbl", "Save Slot Name", 14, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(26f, -92f), new Vector2(-26f, -70f),
                _bodyFont, FontStyle.Bold);

            _saveSlotInput = BloodlinesUIHelper.CreateInputField(card, "SaveSlotInput", _theme, _white, _bodyFont,
                "Enter save slot name...", 15,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(26f, -134f), new Vector2(-340f, -94f));
            _saveSlotInput.characterLimit = 40;

            BloodlinesUIHelper.CreateButton(card, "SaveNamedBtn", "Save Slot", 15, _bodyFont, b3, _white, true,
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-330f, -134f), new Vector2(-196f, -94f),
                OnSaveNamedSlotClicked);

            BloodlinesUIHelper.CreateButton(card, "QuickAutosaveBtn", "Quicksave", 15, _bodyFont, b1, _white, false,
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-188f, -134f), new Vector2(-26f, -94f),
                () =>
                {
                    if (_manager != null)
                    {
                        _manager.SaveAutosave();
                        ShowToast("Campaign quicksaved to Autosave.", new Color(0.45f, 0.86f, 0.50f, 1f));
                        RefreshQuickSaveModalList();
                    }
                });

            // Existing Saves List
            BloodlinesUIHelper.CreateNoticeHeader(card, "SavedHdr", "Existing Campaign Saves", _theme, _white, _displayFont,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(24f, -182f), new Vector2(-24f, -146f), 20);

            BloodlinesUIHelper.CreateScrollView(card, "SaveModalScroll", 6f,
                new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(26f, 76f), new Vector2(-26f, -190f),
                out _saveModalListContent);

            _saveModalEmptyText = BloodlinesUIHelper.CreateText(card, "EmptyLbl",
                "No saved campaign slots yet.", 15, TextAnchor.MiddleCenter, BloodlinesUIHelper.MutedGrey,
                new Vector2(0.1f, 0.25f), new Vector2(0.9f, 0.55f), Vector2.zero, Vector2.zero,
                _bodyFont, FontStyle.Italic);

            // Footer Buttons
            BloodlinesUIHelper.CreateButton(card, "ResumeBtn", "Resume Campaign", 15, _bodyFont, b1, _white, false,
                new Vector2(0f, 0f), new Vector2(0.36f, 0f), new Vector2(26f, 18f), new Vector2(-6f, 62f),
                () => _saveModalRoot.SetActive(false));

            BloodlinesUIHelper.CreateButton(card, "OptionsBtn", "Options", 15, _bodyFont, b1, _white, false,
                new Vector2(0.37f, 0f), new Vector2(0.60f, 0f), new Vector2(4f, 18f), new Vector2(-4f, 62f),
                () => OptionsMenuUI.Instance?.Open(3));

            BloodlinesUIHelper.CreateButton(card, "ExitMenuBtn", "Return to Main Menu", 15, _bodyFont, b3, _white, true,
                new Vector2(0.61f, 0f), new Vector2(1f, 0f), new Vector2(6f, 18f), new Vector2(-26f, 62f),
                () =>
                {
                    _saveModalRoot.SetActive(false);
                    _manager?.ReturnToMainMenu();
                });
        }

    }
}
