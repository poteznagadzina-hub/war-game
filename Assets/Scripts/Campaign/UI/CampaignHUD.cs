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
    public class CampaignHUD : MonoBehaviour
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

            if (!isCampaignMap)
            {
                if (_saveModalRoot != null && _saveModalRoot.activeSelf)
                    _saveModalRoot.SetActive(false);
                _wasCampaignMap = false;
                return;
            }

            if (!_wasCampaignMap)
            {
                _wasCampaignMap = true;
                RefreshNow();
            }

            // Close Save Modal on Escape
            if (_saveModalRoot != null && _saveModalRoot.activeSelf && Input.GetKeyDown(KeyCode.Escape))
            {
                _saveModalRoot.SetActive(false);
            }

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

            _lordTitleText = BloodlinesUIHelper.CreateText(rbRt, "LordTitle", "Baron Aldric", 13,
                TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 0f), new Vector2(1f, 0.52f), new Vector2(26f, 2f), new Vector2(-6f, 0f),
                _bodyFont, FontStyle.Normal);
            _lordTitleText.raycastTarget = false;

            // 2) Resources Strip (Treasury + monthly net, Influence, Renown)
            _resourcesText = BloodlinesUIHelper.CreateText(bar, "ResourcesStrip", "", 14, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(404f, 4f), new Vector2(800f, -4f),
                _bodyFont, FontStyle.Bold);
            _resourcesText.raycastTarget = false;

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

            _speed1Btn = BloodlinesUIHelper.CreateButton(bar, "Speed1Btn", "1x", 15, _bodyFont, b1, _white, false,
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(1035f, -20f), new Vector2(1081f, 20f),
                () => _manager?.Sim?.SetSpeed(1));

            _speed2Btn = BloodlinesUIHelper.CreateButton(bar, "Speed2Btn", "2x", 15, _bodyFont, b1, _white, false,
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(1086f, -20f), new Vector2(1132f, 20f),
                () => _manager?.Sim?.SetSpeed(2));

            _speed4Btn = BloodlinesUIHelper.CreateButton(bar, "Speed4Btn", "4x", 15, _bodyFont, b1, _white, false,
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(1137f, -20f), new Vector2(1183f, 20f),
                () => _manager?.Sim?.SetSpeed(3));

            // 5) Right Action Drawer Buttons
            BloodlinesUIHelper.CreateButton(bar, "WarhostBtn", "Warhost", 15, _bodyFont, b1, _white, false,
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-706f, -21f), new Vector2(-590f, 21f),
                () => _manager?.OpenWarhostModal());

            _politicsBtn = BloodlinesUIHelper.CreateButton(bar, "PoliticsBtn", "Politics & Council", 15, _bodyFont, b1, _white, false,
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-582f, -21f), new Vector2(-390f, 21f),
                () => _manager?.OpenPoliticsModal(0));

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

            BloodlinesUIHelper.CreateButton(bar, "DiplomacyBtn", "Diplomacy & Trade", 15, _bodyFont, b1, _white, false,
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-382f, -21f), new Vector2(-196f, 21f),
                () => _manager?.OpenDiplomacyModal(0));

            BloodlinesUIHelper.CreateButton(bar, "SaveBtn", "Save", 15, _bodyFont, b1, _white, false,
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-188f, -21f), new Vector2(-102f, 21f),
                ToggleQuickSaveModal);

            BloodlinesUIHelper.CreateButton(bar, "MenuBtn", "Menu", 15, _bodyFont, b3, _white, false,
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-94f, -21f), new Vector2(-10f, 21f),
                () => _manager?.ReturnToMainMenu());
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
            uBtn.onClick.AddListener(() => _manager?.OpenPoliticsModal(1));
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

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesUIHelper.CreateButton(panel, "FocusArmyBtn", "Army", 12, _bodyFont, b1, _white, false,
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-72f, -30f), new Vector2(-8f, -6f),
                () => _manager?.FocusOnPlayerArmy());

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
            // Bottom-Right Map Mode Bar (5 crisp buttons)
            RectTransform modeBar = BloodlinesUIHelper.CreatePanel(parent, "MapModeBar", _theme, _white,
                new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(-586f, 8f), new Vector2(-8f, 56f), useMainMenuFrame: false, redOutline: false);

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
            AddMapModeButton(rowRt, MapMode.FiefOwnership, "Lords/Fiefs", b1);
            AddMapModeButton(rowRt, MapMode.Diplomacy, "Diplomacy", b1);
            AddMapModeButton(rowRt, MapMode.TradeProsperity, "Trade", b1);
            AddMapModeButton(rowRt, MapMode.Terrain, "Terrain", b1);

            // Hovered Fief Tooltip Card right above the Map Mode Bar (non-blocking raycasts!)
            _tooltipRt = BloodlinesUIHelper.CreatePanel(parent, "HoveredFiefTooltip", _theme, _white,
                new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(-438f, 64f), new Vector2(-8f, 244f), useMainMenuFrame: false, redOutline: true);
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
            BloodlinesUIHelper.CreateButton(card, "ResumeBtn", "Resume Campaign", 16, _bodyFont, b1, _white, false,
                new Vector2(0f, 0f), new Vector2(0.48f, 0f), new Vector2(26f, 18f), new Vector2(-8f, 62f),
                () => _saveModalRoot.SetActive(false));

            BloodlinesUIHelper.CreateButton(card, "ExitMenuBtn", "Return to Main Menu", 16, _bodyFont, b3, _white, true,
                new Vector2(0.52f, 0f), new Vector2(1f, 0f), new Vector2(8f, 18f), new Vector2(-26f, 62f),
                () =>
                {
                    _saveModalRoot.SetActive(false);
                    _manager?.ReturnToMainMenu();
                });
        }

        // =========================================================================
        // REFRESH LOGIC
        // =========================================================================

        private void RefreshTopBar(CampaignState state, CongiaWorldBlueprint world, LordState player, KingdomState kingdom)
        {
            if (kingdom != null)
            {
                _kingdomBadgeImg.color = ParseHexColor(kingdom.colorHex, BloodlinesUIHelper.MainRed);
                string sysShort = GetShortSystemTag(kingdom.politicalSystem);
                string kLabel = !string.IsNullOrEmpty(kingdom.fullName) ? kingdom.fullName : kingdom.name;
                _kingdomHeaderText.text = $"{kLabel}  <size=12><color=#C8C2B8>[{sysShort}]</color></size>";
            }
            else
            {
                _kingdomHeaderText.text = "Independent Domain";
            }

            if (player != null)
            {
                PoliticalSystemType pol = kingdom != null ? kingdom.politicalSystem : PoliticalSystemType.FeudalMonarchy;
                int fiefCount = state.GetFiefsOwnedByLord(player.id).Count;
                _lordTitleText.text = $"{player.FullTitle(pol)}  <color=#9E9E9E>({fiefCount} Fief{(fiefCount == 1 ? "" : "s")})</color>";

                float monthlyNet = ComputePlayerMonthlyNet(state, world, player);
                string netColor = monthlyNet >= 0f ? "#78D872" : "#E85C4E";
                string netSign = monthlyNet >= 0f ? "+" : "";
                string meritPart = (kingdom != null && kingdom.politicalSystem == PoliticalSystemType.ImperialBureaucracy)
                    ? $"   |   <color=#D6A4F2>Merit {player.imperialMerit:0.#}</color>"
                    : string.Empty;

                _resourcesText.text =
                    $"<color=#E8C257>{player.gold:N0} u</color> <size=12><color={netColor}>({netSign}{monthlyNet:0}/mo)</color></size>" +
                    $"   |   <color=#80E0FF>Inf {player.influence:0.#}</color>" +
                    $"   |   <color=#F0C878>Ren {player.renown:0.#}</color>{meritPart}";
            }

            _dateText.text = $"{state.GetDateString()}\n<size=12><color=#C8C2B8>{state.GetSeasonName()}</color></size>";

            if (_manager.Sim != null)
            {
                _lastSeenSpeedLevel = _manager.Sim.SpeedLevel;
            }
            RefreshSpeedButtons();
        }

        private void RefreshSpeedButtons()
        {
            int speed = _manager != null && _manager.Sim != null ? _manager.Sim.SpeedLevel : 0;
            bool paused = speed == 0;

            BloodlinesUIHelper.SetButtonActiveStyle(_pauseBtn, _white, paused);
            if (_pauseBtn.label != null) _pauseBtn.label.text = paused ? "Play" : "||";
            BloodlinesUIHelper.SetButtonActiveStyle(_speed1Btn, _white, speed == 1);
            BloodlinesUIHelper.SetButtonActiveStyle(_speed2Btn, _white, speed == 2);
            BloodlinesUIHelper.SetButtonActiveStyle(_speed4Btn, _white, speed == 3);
        }

        private void RefreshUrgentAlert(CampaignState state, CongiaWorldBlueprint world, LordState player, KingdomState kingdom)
        {
            if (player == null) return;

            int openMotions = 0;
            int urgentFiefGrants = 0;
            int openChallenges = 0;
            ClanChallengeEvent firstChallenge = null;
            PoliticalMotion firstFiefGrant = null;

            if (state.motions != null)
            {
                for (int i = 0; i < state.motions.Count; i++)
                {
                    PoliticalMotion m = state.motions[i];
                    if (m == null || m.resolved || m.kingdomId != player.kingdomId) continue;
                    openMotions++;
                    if (m.motionType == MotionType.FiefGrant && !m.HasLordVoted(player.id))
                    {
                        urgentFiefGrants++;
                        if (firstFiefGrant == null) firstFiefGrant = m;
                    }
                }
            }

            if (state.clanChallenges != null)
            {
                for (int i = 0; i < state.clanChallenges.Count; i++)
                {
                    ClanChallengeEvent ch = state.clanChallenges[i];
                    if (ch == null || ch.resolved) continue;
                    if (ch.targetLordId == player.id || ch.challengerLordId == player.id)
                    {
                        openChallenges++;
                        if (firstChallenge == null) firstChallenge = ch;
                    }
                }
            }

            int totalBadge = openMotions + openChallenges;
            if (_politicsBadgeObj != null)
            {
                _politicsBadgeObj.SetActive(totalBadge > 0);
                if (totalBadge > 0 && _politicsBadgeText != null)
                    _politicsBadgeText.text = totalBadge > 9 ? "9+" : totalBadge.ToString();
            }

            bool showUrgent = openChallenges > 0 || urgentFiefGrants > 0;
            if (_urgentBannerObj != null)
            {
                _urgentBannerObj.SetActive(showUrgent);
                if (showUrgent && _urgentBannerText != null)
                {
                    if (firstChallenge != null)
                    {
                        LordState chal = state.GetLord(firstChallenge.challengerLordId);
                        CongiaFiefDef fd = world != null ? world.GetFief(firstChallenge.disputedFiefId) : null;
                        string cName = chal != null ? chal.name : "A rival clan";
                        string fName = fd != null ? fd.DisplayName : "your fief";
                        _urgentBannerText.text = $"CLAN CHALLENGE: {cName} contests {fName} — Click to Respond!";
                    }
                    else if (firstFiefGrant != null)
                    {
                        string kindLabel = kingdom != null && kingdom.politicalSystem == PoliticalSystemType.MerchantRepublic
                            ? "SEALED AUCTION"
                            : (kingdom != null && kingdom.politicalSystem == PoliticalSystemType.ImperialBureaucracy
                                ? "IMPERIAL APPOINTMENT"
                                : "COUNCIL FIEF GRANT");
                        _urgentBannerText.text = $"{kindLabel}: {firstFiefGrant.summary} ({firstFiefGrant.daysRemaining}d) — Click to Participate!";
                    }
                }
            }

            UpdateToastVerticalPosition();
        }

        private void UpdateToastVerticalPosition()
        {
            if (_toastRt == null) return;
            bool urgentVisible = _urgentBannerObj != null && _urgentBannerObj.activeSelf;
            float topY = urgentVisible ? -122f : -72f;
            _toastRt.offsetMin = new Vector2(-330f, topY - 42f);
            _toastRt.offsetMax = new Vector2(330f, topY);
        }

        private void RefreshChronicle(CampaignState state, CongiaWorldBlueprint world, LordState player)
        {
            if (_armyStatusText != null && player != null && player.army != null)
            {
                int squads = player.army.GetActiveSquadCount();
                string supTag = LogisticsControlsUI.FormatCompactSupplyTag(state, world, player);
                if (player.army.isInSiege)
                {
                    CongiaFiefDef fd = world != null ? world.GetFief(player.army.currentFiefId) : null;
                    _armyStatusText.text = $"<color=#F07854>Besieging {(fd != null ? fd.DisplayName : "Fief")} ({squads} sq)</color> • {supTag}";
                }
                else if (player.army.isMoving)
                {
                    CongiaFiefDef dest = world != null ? world.GetFief(player.army.targetFiefId) : null;
                    _armyStatusText.text = $"<color=#E8C257>Marching -> {(dest != null ? dest.DisplayName : "...")} ({squads} sq)</color> • {supTag}";
                }
                else
                {
                    CongiaFiefDef cur = world != null ? world.GetFief(player.army.currentFiefId) : null;
                    _armyStatusText.text = $"At {(cur != null ? cur.DisplayName : "Camp")} ({squads} sq) • {supTag}";
                }
            }

            List<CampaignLogEntry> entries = state.chronicle;
            int total = entries != null ? entries.Count : 0;

            for (int i = 0; i < _chronicleRows.Count; i++)
            {
                ChronicleRowUI row = _chronicleRows[i];
                int entryIdx = total - 1 - i; // Newest on top
                if (entryIdx < 0 || entries[entryIdx] == null)
                {
                    row.go.SetActive(false);
                    row.focusFiefId = -1;
                    continue;
                }

                CampaignLogEntry entry = entries[entryIdx];
                row.go.SetActive(true);
                row.focusFiefId = entry.focusFiefId;
                row.btn.interactable = entry.focusFiefId > 0;

                string catHex = GetCategoryColorHex(entry.category);
                string pin = entry.focusFiefId > 0 ? " <color=#E8C257>[Go]</color>" : string.Empty;
                row.text.text = $"<color=#969088>{entry.dateString}</color> <color={catHex}><b>[{entry.category}]</b></color> {entry.text}{pin}";
            }
        }

        private void RefreshMapModeBar()
        {
            MapMode active = _manager != null ? _manager.ActiveMapMode : MapMode.Political;
            foreach (var kvp in _mapModeButtons)
            {
                BloodlinesUIHelper.SetButtonActiveStyle(kvp.Value, _white, kvp.Key == active);
            }
        }

        private void RefreshHoveredTooltip(CampaignState state, CongiaWorldBlueprint world, LordState player)
        {
            if (_tooltipObj == null) return;

            int hoveredId = _manager != null ? _manager.HoveredFiefId : -1;
            if (hoveredId <= 0 || world == null)
            {
                _tooltipObj.SetActive(false);
                return;
            }

            CongiaFiefDef fDef = world.GetFief(hoveredId);
            FiefState fState = state.GetFief(hoveredId);
            if (fDef == null || fState == null)
            {
                _tooltipObj.SetActive(false);
                return;
            }

            _tooltipObj.SetActive(true);
            bool fiefOpen = _manager.FiefPanel != null && _manager.FiefPanel.IsOpen;
            _lastFiefPanelOpen = fiefOpen;
            UpdateTooltipAnchor(fiefOpen);

            KingdomState ownerK = state.GetKingdom(fState.ownerKingdomId);
            LordState ownerL = state.GetLord(fState.ownerLordId);
            _tooltipSwatchImg.color = ownerK != null
                ? ParseHexColor(ownerK.colorHex, BloodlinesUIHelper.MainRed)
                : BloodlinesUIHelper.MutedGrey;

            string fiefTitle = !string.IsNullOrEmpty(fDef.fullName) ? fDef.fullName : fDef.name;
            _tooltipHeaderText.text = $"{fiefTitle}  <size=12><color=#C8C2B8>[{fState.tier}]</color></size>";

            var sb = new StringBuilder(256);
            sb.Append($"<b>Seat:</b> {fDef.DisplayName}  |  <b>Biome:</b> {fDef.biomeName}\n");

            string kName = ownerK != null ? ownerK.name : "Independent";
            string lName = ownerL != null ? (ownerL.isPlayer ? $"<color=#E8C257>{ownerL.name} (You)</color>" : $"{ownerL.name} ({ownerL.houseName})") : "Unclaimed";
            sb.Append($"<b>Realm:</b> {kName}  |  <b>Lord:</b> {lName}\n");

            if (fState.IsOccupied)
            {
                KingdomState occK = state.GetKingdom(fState.occupierKingdomId);
                sb.Append($"<color=#F05A4A><b>OCCUPIED by {(occK != null ? occK.name : "Hostile Force")}</b></color>\n");
            }
            else if (fState.siege != null && fState.siege.active)
            {
                sb.Append($"<color=#F08844><b>UNDER SIEGE</b> — {fState.siege.siegeProgress:0}% (Walls {fState.siege.wallIntegrity:0}%)</color>\n");
            }

            // Local goods
            if (fDef.localGoodIds != null && fDef.localGoodIds.Length > 0)
            {
                sb.Append("<b>Goods:</b> ");
                for (int i = 0; i < fDef.localGoodIds.Length; i++)
                {
                    CongiaGoodDef g = world.GetGood(fDef.localGoodIds[i]);
                    if (g == null) continue;
                    if (i > 0) sb.Append(", ");
                    sb.Append(g.name);
                }
                sb.Append('\n');
            }

            sb.Append($"<b>Garrison:</b> {fState.garrisonStrength}/{fState.maxGarrison}  |  <b>Prosperity:</b> {fState.prosperity:0}  |  <b>Loyalty:</b> {fState.loyalty:0}");
            _tooltipBodyText.text = sb.ToString();
        }

        private void UpdateTooltipAnchor(bool fiefPanelOpen)
        {
            if (_tooltipRt == null) return;
            if (fiefPanelOpen)
            {
                // Shift cleanly to the left of the 442px FiefInspectorPanel so they never overlap
                _tooltipRt.offsetMin = new Vector2(-890f, 64f);
                _tooltipRt.offsetMax = new Vector2(-460f, 244f);
            }
            else
            {
                _tooltipRt.offsetMin = new Vector2(-438f, 64f);
                _tooltipRt.offsetMax = new Vector2(-8f, 244f);
            }
        }

        // =========================================================================
        // QUICK SAVE / LOAD MODAL ACTIONS
        // =========================================================================

        private void ToggleQuickSaveModal()
        {
            if (_saveModalRoot == null) return;
            bool next = !_saveModalRoot.activeSelf;
            _saveModalRoot.SetActive(next);
            if (next)
            {
                _saveModalRoot.transform.SetAsLastSibling();
                if (_saveSlotInput != null && _manager?.State != null)
                {
                    string defName = !string.IsNullOrEmpty(_manager.State.saveName) ? _manager.State.saveName : "quicksave";
                    _saveSlotInput.text = CampaignSaveStore.SanitizeSlotName(defName);
                }
                RefreshQuickSaveModalList();
            }
        }

        private void OnSaveNamedSlotClicked()
        {
            if (_manager == null) return;
            string slot = _saveSlotInput != null ? _saveSlotInput.text.Trim() : string.Empty;
            if (string.IsNullOrEmpty(slot)) slot = "quicksave";
            if (_manager.State != null) _manager.State.saveName = slot;
            _manager.SaveCampaignSlot(slot);
            RefreshQuickSaveModalList();
        }

        private void RefreshQuickSaveModalList()
        {
            ClearChildren(_saveModalListContent);
            CampaignSaveStore store = _manager != null ? _manager.SaveStore : null;
            List<CampaignSaveSlotMeta> slots = store != null ? store.ListSlotMetadata() : new List<CampaignSaveSlotMeta>();

            if (_saveModalEmptyText != null)
                _saveModalEmptyText.gameObject.SetActive(slots.Count == 0);

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;

            for (int i = 0; i < slots.Count; i++)
            {
                CampaignSaveSlotMeta meta = slots[i];
                if (meta == null) continue;
                string slotName = meta.slotName;
                bool isAuto = string.Equals(slotName, CampaignSaveStore.AutosaveSlotName, StringComparison.OrdinalIgnoreCase);

                GameObject row = new GameObject($"QuickSaveRow_{i}");
                row.transform.SetParent(_saveModalListContent, false);
                LayoutElement le = row.AddComponent<LayoutElement>();
                le.preferredHeight = 62f;

                Image bg = row.AddComponent<Image>();
                bg.sprite = _white;
                bg.color = isAuto ? new Color(0.20f, 0.14f, 0.08f, 0.90f) : new Color(0.12f, 0.11f, 0.11f, 0.90f);

                string tag = isAuto ? "<color=#E8C257>[AUTO]</color> " : string.Empty;
                string timeStr = meta.lastWriteUtc > DateTime.MinValue ? meta.lastWriteUtc.ToLocalTime().ToString("MM-dd HH:mm") : "";
                string text = $"{tag}<b>{meta.saveName}</b>  <color=#E8C257>{meta.dateString}</color>\n" +
                              $"<size=12><color=#B0B0B0>{meta.playerName} ({meta.kingdomName})  |  {timeStr}</color></size>";

                BloodlinesUIHelper.CreateText(row.transform, "Info", text, 14, TextAnchor.MiddleLeft,
                    BloodlinesUIHelper.MainWhite,
                    new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(12f, 2f), new Vector2(-206f, -2f),
                    _bodyFont, FontStyle.Normal);

                BloodlinesUIHelper.CreateButton(row.transform, "LoadBtn", "Load", 14, _bodyFont, b3, _white, true,
                    new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-196f, -19f), new Vector2(-106f, 19f),
                    () =>
                    {
                        _saveModalRoot.SetActive(false);
                        _manager?.LoadCampaignSlot(slotName);
                    });

                BloodlinesUIHelper.CreateButton(row.transform, "DelBtn", "Delete", 13, _bodyFont, b1, _white, false,
                    new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-98f, -19f), new Vector2(-10f, 19f),
                    () =>
                    {
                        _manager?.SaveStore?.DeleteSlot(slotName);
                        RefreshQuickSaveModalList();
                    });
            }
        }

        private void OnChronicleRowClicked(int rowIdx)
        {
            if (rowIdx < 0 || rowIdx >= _chronicleRows.Count) return;
            int fid = _chronicleRows[rowIdx].focusFiefId;
            if (fid > 0)
            {
                _manager?.FocusOnFief(fid);
            }
        }

        // =========================================================================
        // HELPERS
        // =========================================================================

        private static float ComputePlayerMonthlyNet(CampaignState state, CongiaWorldBlueprint world, LordState player)
        {
            if (state == null || world == null || player == null) return 0f;
            float net = 0f;
            List<FiefState> owned = state.GetFiefsOwnedByLord(player.id);
            for (int i = 0; i < owned.Count; i++)
            {
                FiefEconomyBreakdown econ = FiefGovernanceSystem.ComputeFiefMonthlyEconomy(state, world, owned[i]);
                net += econ.netLordIncome;
            }
            net -= FiefGovernanceSystem.ComputeArmyMonthlyUpkeep(state, world, player);
            return net;
        }

        private static string GetShortSystemTag(PoliticalSystemType sys)
        {
            switch (sys)
            {
                case PoliticalSystemType.FeudalMonarchy: return "Feudal Monarchy";
                case PoliticalSystemType.ImperialBureaucracy: return "Imperial Bureaucracy";
                case PoliticalSystemType.MerchantRepublic: return "Merchant Republic";
                case PoliticalSystemType.NomadicClanMeritocracy: return "Nomadic Clans";
                default: return sys.ToString();
            }
        }

        private static string GetCategoryColorHex(string category)
        {
            if (string.IsNullOrEmpty(category)) return "#D2D2D2";
            switch (category)
            {
                case "War": return "#F05A4A";
                case "Battle": return "#F07058";
                case "Diplomacy": return "#7EC4F2";
                case "Politics": return "#D496F2";
                case "Trade": return "#6EDB96";
                case "Economy": return "#E8C257";
                case "Building": return "#C8B884";
                case "Military": return "#E89854";
                case "Unrest": return "#FF4D4D";
                default: return "#D2D2D2";
            }
        }

        private static Color ParseHexColor(string hex, Color fallback)
        {
            if (!string.IsNullOrEmpty(hex) && ColorUtility.TryParseHtmlString(hex, out Color parsed))
                return parsed;
            return fallback;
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
