using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace WarGame.Campaign
{
    /// <summary>
    /// Bloodlines-styled Congia World Campaign Setup & Save Loader screen.
    /// Keeps the center of the screen completely non-blocking so the player can freely pan,
    /// zoom, and click Congia fiefs directly on the live world map.
    /// </summary>
    public partial class CampaignSetupUI : MonoBehaviour
    {
        private static readonly string[] BannerHexOptions =
        {
            "#B8251E", // Crimson
            "#2B5B84", // Royal Azure
            "#C89D3C", // Sovereign Gold
            "#356B45", // Verdant
            "#6F3C74", // Imperial Violet
            "#C4652A"  // Burnished Ochre
        };

        private static readonly string[] BannerColorNames =
        {
            "Crimson", "Azure", "Gold", "Verdant", "Violet", "Ochre"
        };

        private BloodlinesUITheme _theme;
        private CampaignManager _manager;
        private Font _displayFont;
        private Font _bodyFont;
        private Sprite _white;

        private GameObject _root;
        private GameObject _newCampaignRoot;
        private GameObject _loadTabRoot;

        private StyledButton _tabNewBtn;
        private StyledButton _tabLoadBtn;

        // Left Kingdom Picker
        private RectTransform _kingdomListContent;
        private readonly List<(int kingdomId, StyledButton btn)> _kingdomButtons = new List<(int, StyledButton)>();

        // Right Lord & Starting Fief Panel
        private InputField _lordNameInput;
        private InputField _houseNameInput;
        private readonly List<(string hex, Image outlineImg)> _bannerSwatchOutlines = new List<(string, Image)>();
        private string _selectedBannerHex = "#C89D3C";

        private Image _selKingdomSwatch;
        private Text _selKingdomTitle;
        private Text _selKingdomRules;

        private Text _fiefHeaderText;
        private Text _fiefMetaText;
        private Text _fiefGoodsText;
        private Text _fiefNoticeText;
        private Toggle _guidedQuestsToggle;
        private StyledButton _beginCampaignBtn;

        // Bottom-center live hover hint
        private Text _mapHoverHintText;
        private int _lastHoveredFiefId = -1;

        // Load Save Tab
        private RectTransform _saveListContent;
        private Text _saveEmptyText;

        private bool _isOpen;
        private bool _showingLoadTab;

        public bool IsOpen => _isOpen && _root != null && _root.activeSelf;
        public int PreviewKingdomId { get; private set; } = -1;
        public int SelectedStartingFiefId { get; private set; } = -1;

        public void Initialize(Transform canvasRoot, BloodlinesUITheme theme, CampaignManager manager)
        {
            _theme = theme;
            _manager = manager;

            Font fallback = ProceduralArt.GetGameFont();
            _displayFont = theme != null && theme.displayFont != null ? theme.displayFont : fallback;
            _bodyFont = theme != null && theme.bodyFont != null ? theme.bodyFont : fallback;
            _white = ProceduralArt.GetWhitePixel();

            BuildUI(canvasRoot);
            Close();
        }

        public void Open(bool showLoadTab = false)
        {
            if (_root == null) return;

            _isOpen = true;
            _root.SetActive(true);
            _root.transform.SetAsLastSibling();

            EnsureDefaultSelection();
            RebuildKingdomList();
            if (_guidedQuestsToggle != null)
                _guidedQuestsToggle.SetIsOnWithoutNotify(_manager == null || _manager.GuidedQuestsEnabledForNewCampaign);
            SetActiveTab(showLoadTab);

            if (!showLoadTab)
            {
                RefreshRightPanel();
                SyncMapPreview(focusCamera: false);
            }
        }

        public void Close()
        {
            _isOpen = false;
            if (_root != null)
            {
                _root.SetActive(false);
            }
        }

        public void OnMapFiefClicked(int fiefId)
        {
            if (!IsOpen || _showingLoadTab) return;
            CongiaWorldBlueprint world = _manager != null ? _manager.World : null;
            if (world == null || fiefId <= 0) return;

            CongiaFiefDef fDef = world.GetFief(fiefId);
            if (fDef == null || fDef.initialKingdomId <= 0) return;

            CongiaKingdomDef kDef = world.GetKingdom(fDef.initialKingdomId);
            if (kDef == null) return;

            bool isCapital = fDef.id == kDef.capitalFiefId || fDef.GetFiefTier() == FiefTier.Capital;
            bool changedKingdom = PreviewKingdomId != kDef.id;

            PreviewKingdomId = kDef.id;

            if (!isCapital)
            {
                SelectedStartingFiefId = fDef.id;
                SetFiefNotice($"Selected {fDef.DisplayName} as your starting domain.", BloodlinesUIHelper.GoldAccent);
            }
            else
            {
                if (changedKingdom || !IsFiefInKingdom(world, SelectedStartingFiefId, kDef.id))
                {
                    SelectedStartingFiefId = CampaignWorldInitializer.SuggestStartingFief(world, kDef.id);
                }
                SetFiefNotice(
                    $"{fDef.DisplayName} is the royal capital (held by the Sovereign). Choose any non-capital province or use Suggested Starter.",
                    new Color(0.95f, 0.65f, 0.35f, 1f));
            }

            RefreshKingdomSelectionStyles();
            RefreshRightPanel();
            SyncMapPreview(focusCamera: false);
        }

        private void Update()
        {
            if (!_isOpen || _root == null) return;

            BattleManager bm = BattleManager.Instance;
            if (bm != null && bm.Phase != BattlePhase.CampaignSetup)
            {
                _root.SetActive(false);
                _isOpen = false;
                return;
            }

            if (_showingLoadTab || _manager == null || _mapHoverHintText == null) return;

            int hovered = _manager.HoveredFiefId;
            if (hovered != _lastHoveredFiefId)
            {
                _lastHoveredFiefId = hovered;
                UpdateMapHoverHint(hovered);
            }
        }

        // =========================================================================
        // UI CONSTRUCTION
        // =========================================================================

        private void BuildUI(Transform canvasRoot)
        {
            _root = new GameObject("CampaignSetupRoot");
            _root.transform.SetParent(canvasRoot, false);
            RectTransform fullRt = _root.AddComponent<RectTransform>();
            fullRt.anchorMin = Vector2.zero;
            fullRt.anchorMax = Vector2.one;
            fullRt.offsetMin = Vector2.zero;
            fullRt.offsetMax = Vector2.zero;
            // IMPORTANT: No Image on _root so the live Congia world map remains 100% clickable & pannable in the center!

            BuildTopHeader(_root.transform);
            BuildNewCampaignPanels(_root.transform);
            BuildLoadSaveTab(_root.transform);
        }

        private void BuildTopHeader(Transform parent)
        {
            RectTransform bar = BloodlinesUIHelper.CreatePanel(parent, "SetupTopBar", _theme, _white,
                new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(8f, -68f), new Vector2(-8f, -6f), useMainMenuFrame: false, redOutline: true);

            BloodlinesUIHelper.CreateText(bar, "Title", "Congia World Campaign (576 AE)", 32, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.RedHover,
                new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(20f, 2f), new Vector2(580f, -2f),
                _displayFont, FontStyle.Normal);

            BloodlinesUIHelper.CreateText(bar, "SubHint", "Click any province on the live map to choose your Realm & Starting Fief",
                14, TextAnchor.MiddleLeft, BloodlinesUIHelper.MutedGrey,
                new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(540f, 0f), new Vector2(1290f, 0f),
                _bodyFont, FontStyle.Italic);

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;

            _tabNewBtn = BloodlinesUIHelper.CreateButton(bar, "TabNewBtn", "New Campaign", 16, _bodyFont, b1, _white, true,
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-590f, -21f), new Vector2(-422f, 21f),
                () => SetActiveTab(false));

            _tabLoadBtn = BloodlinesUIHelper.CreateButton(bar, "TabLoadBtn", "Load Save", 16, _bodyFont, b1, _white, false,
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-414f, -21f), new Vector2(-264f, 21f),
                () => SetActiveTab(true));

            BloodlinesUIHelper.CreateButton(bar, "BackToMenuBtn", "Back to Main Menu", 15, _bodyFont, b3, _white, false,
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-248f, -21f), new Vector2(-14f, 21f),
                () => _manager?.ReturnToMainMenu());
        }

        private void BuildNewCampaignPanels(Transform parent)
        {
            _newCampaignRoot = new GameObject("NewCampaignTabRoot");
            _newCampaignRoot.transform.SetParent(parent, false);
            RectTransform rt = _newCampaignRoot.AddComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            // LEFT PANEL — Kingdom Picker (compact 416px wide so Congia map is wide open in center)
            RectTransform leftPanel = BloodlinesUIHelper.CreatePanel(_newCampaignRoot.transform, "KingdomPickerPanel", _theme, _white,
                new Vector2(0f, 0f), new Vector2(0f, 1f),
                new Vector2(10f, 14f), new Vector2(426f, -76f), useMainMenuFrame: false, redOutline: false);

            BloodlinesUIHelper.CreateNoticeHeader(leftPanel, "KingdomsHdr", "Realms of Congia", _theme, _white, _displayFont,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(8f, -44f), new Vector2(-8f, -6f), 22);

            BloodlinesUIHelper.CreateScrollView(leftPanel, "KingdomScroll", 8f,
                new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(10f, 10f), new Vector2(-10f, -50f),
                out _kingdomListContent);

            // RIGHT PANEL — Lord & Starting Fief (compact 420px wide)
            RectTransform rightPanel = BloodlinesUIHelper.CreatePanel(_newCampaignRoot.transform, "LordSetupPanel", _theme, _white,
                new Vector2(1f, 0f), new Vector2(1f, 1f),
                new Vector2(-430f, 14f), new Vector2(-10f, -76f), useMainMenuFrame: false, redOutline: true);

            BloodlinesUIHelper.CreateNoticeHeader(rightPanel, "LordHdr", "Found Your House", _theme, _white, _displayFont,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(8f, -44f), new Vector2(-8f, -6f), 22);

            // Lord Name
            BloodlinesUIHelper.CreateText(rightPanel, "LordNameLbl", "Lord Name", 14, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(16f, -74f), new Vector2(-16f, -52f),
                _bodyFont, FontStyle.Bold);

            _lordNameInput = BloodlinesUIHelper.CreateInputField(rightPanel, "LordNameInput", _theme, _white, _bodyFont,
                "Enter Lord Name...", 16,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(16f, -114f), new Vector2(-16f, -76f));
            _lordNameInput.characterLimit = 24;
            _lordNameInput.text = "Aldric";

            // House Name
            BloodlinesUIHelper.CreateText(rightPanel, "HouseNameLbl", "Noble House / Clan Name", 14, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(16f, -144f), new Vector2(-16f, -122f),
                _bodyFont, FontStyle.Bold);

            _houseNameInput = BloodlinesUIHelper.CreateInputField(rightPanel, "HouseNameInput", _theme, _white, _bodyFont,
                "Enter House Name...", 16,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(16f, -184f), new Vector2(-16f, -146f));
            _houseNameInput.characterLimit = 28;
            _houseNameInput.text = "House Vance";

            // Banner Color Swatches (6 options)
            BloodlinesUIHelper.CreateText(rightPanel, "BannerLbl", "House Banner Tincture", 14, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(16f, -214f), new Vector2(-16f, -192f),
                _bodyFont, FontStyle.Bold);

            BuildBannerSwatches(rightPanel);

            // Selected Kingdom Box
            RectTransform kBox = BloodlinesUIHelper.CreatePanel(rightPanel, "SelKingdomBox", _theme, _white,
                new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(14f, -386f), new Vector2(-14f, -274f), useMainMenuFrame: false);

            GameObject kSwatchGo = new GameObject("KingdomSwatch");
            kSwatchGo.transform.SetParent(kBox, false);
            RectTransform ksRt = kSwatchGo.AddComponent<RectTransform>();
            ksRt.anchorMin = new Vector2(0f, 0f);
            ksRt.anchorMax = new Vector2(0f, 1f);
            ksRt.offsetMin = new Vector2(8f, 10f);
            ksRt.offsetMax = new Vector2(20f, -10f);
            _selKingdomSwatch = kSwatchGo.AddComponent<Image>();
            _selKingdomSwatch.sprite = _white;
            _selKingdomSwatch.color = BloodlinesUIHelper.MainRed;

            _selKingdomTitle = BloodlinesUIHelper.CreateText(kBox, "SelKingdomTitle", "Kingdom", 17, TextAnchor.UpperLeft,
                BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 0.62f), new Vector2(1f, 1f), new Vector2(30f, 0f), new Vector2(-10f, -8f),
                _bodyFont, FontStyle.Bold);

            _selKingdomRules = BloodlinesUIHelper.CreateText(kBox, "SelKingdomRules", "", 13, TextAnchor.UpperLeft,
                BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 0f), new Vector2(1f, 0.64f), new Vector2(30f, 6f), new Vector2(-10f, 0f),
                _bodyFont, FontStyle.Normal);

            // Starting Fief Readout Box
            RectTransform fBox = BloodlinesUIHelper.CreatePanel(rightPanel, "StartingFiefBox", _theme, _white,
                new Vector2(0f, 0f), new Vector2(1f, 1f),
                new Vector2(14f, 168f), new Vector2(-14f, -396f), useMainMenuFrame: false);

            BloodlinesUIHelper.CreateNoticeHeader(fBox, "StartFiefHdr", "Starting Domain", _theme, _white, _displayFont,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(6f, -38f), new Vector2(-6f, -6f), 19);

            _fiefHeaderText = BloodlinesUIHelper.CreateText(fBox, "FiefHeader", "Select a fief", 18, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(14f, -72f), new Vector2(-14f, -40f),
                _bodyFont, FontStyle.Bold);

            _fiefMetaText = BloodlinesUIHelper.CreateText(fBox, "FiefMeta", "", 14, TextAnchor.UpperLeft,
                BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(14f, -168f), new Vector2(-14f, -74f),
                _bodyFont, FontStyle.Normal);

            _fiefGoodsText = BloodlinesUIHelper.CreateText(fBox, "FiefGoods", "", 13, TextAnchor.UpperLeft,
                new Color(0.84f, 0.88f, 0.72f, 1f),
                new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(14f, 52f), new Vector2(-14f, -172f),
                _bodyFont, FontStyle.Normal);

            _fiefNoticeText = BloodlinesUIHelper.CreateText(fBox, "FiefNotice",
                "Click any non-capital province of your realm on the map to change starting fief.",
                12, TextAnchor.LowerLeft, BloodlinesUIHelper.MutedGrey,
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(14f, 8f), new Vector2(-14f, 48f),
                _bodyFont, FontStyle.Italic);

            BuildGuidedQuestsToggle(rightPanel);

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;

            // Suggested Starter Fief Button
            BloodlinesUIHelper.CreateButton(rightPanel, "SuggestFiefBtn", "Suggested Starter Fief", 15, _bodyFont, b1, _white, false,
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(16f, 82f), new Vector2(-16f, 126f),
                OnSuggestStarterClicked);

            // Step 1 -> Step 2 Character Creation Crimson Button
            _beginCampaignBtn = BloodlinesUIHelper.CreateButton(rightPanel, "BeginCampaignBtn", "Next: Create Character →", 20,
                _displayFont, b3, _white, true,
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(16f, 14f), new Vector2(-16f, 72f),
                OnBeginCampaignClicked);

            // BOTTOM-CENTER NON-BLOCKING MAP HINT STRIP
            GameObject hintGo = new GameObject("MapHoverHintPill");
            hintGo.transform.SetParent(_newCampaignRoot.transform, false);
            RectTransform hRt = hintGo.AddComponent<RectTransform>();
            hRt.anchorMin = new Vector2(0.5f, 0f);
            hRt.anchorMax = new Vector2(0.5f, 0f);
            hRt.offsetMin = new Vector2(-360f, 14f);
            hRt.offsetMax = new Vector2(360f, 52f);
            Image hintBg = hintGo.AddComponent<Image>();
            hintBg.sprite = _white;
            hintBg.color = new Color(0.06f, 0.05f, 0.05f, 0.84f);
            hintBg.raycastTarget = false;

            _mapHoverHintText = BloodlinesUIHelper.CreateText(hRt, "HintText",
                "Pan: WASD / Right-Drag   |   Zoom: Scroll   |   Click a Congia province to select",
                14, TextAnchor.MiddleCenter, BloodlinesUIHelper.MainWhite,
                Vector2.zero, Vector2.one, new Vector2(12f, 2f), new Vector2(-12f, -2f),
                _bodyFont, FontStyle.Normal);
            _mapHoverHintText.raycastTarget = false;
        }

        private void BuildBannerSwatches(Transform parent)
        {
            _bannerSwatchOutlines.Clear();
            GameObject row = new GameObject("BannerSwatchRow");
            row.transform.SetParent(parent, false);
            RectTransform rowRt = row.AddComponent<RectTransform>();
            rowRt.anchorMin = new Vector2(0f, 1f);
            rowRt.anchorMax = new Vector2(1f, 1f);
            rowRt.offsetMin = new Vector2(16f, -264f);
            rowRt.offsetMax = new Vector2(-16f, -218f);

            HorizontalLayoutGroup hlg = row.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 8f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;

            for (int i = 0; i < BannerHexOptions.Length; i++)
            {
                string hex = BannerHexOptions[i];
                string cname = BannerColorNames[i];

                GameObject outer = new GameObject($"Swatch_{cname}");
                outer.transform.SetParent(rowRt, false);
                Image outline = outer.AddComponent<Image>();
                outline.sprite = _white;
                outline.color = Color.clear;

                GameObject inner = new GameObject("Fill");
                inner.transform.SetParent(outer.transform, false);
                RectTransform inRt = inner.AddComponent<RectTransform>();
                inRt.anchorMin = Vector2.zero;
                inRt.anchorMax = Vector2.one;
                inRt.offsetMin = new Vector2(3f, 3f);
                inRt.offsetMax = new Vector2(-3f, -3f);

                Image fillImg = inner.AddComponent<Image>();
                fillImg.sprite = _white;
                fillImg.color = ParseHexColor(hex, BloodlinesUIHelper.GoldAccent);

                Button btn = outer.AddComponent<Button>();
                btn.targetGraphic = fillImg;
                btn.onClick.AddListener(() =>
                {
                    _selectedBannerHex = hex;
                    RefreshBannerSwatchHighlights();
                });
                outer.AddComponent<UIButtonSound>();

                Text lbl = BloodlinesUIHelper.CreateText(inRt, "Lbl", cname, 11, TextAnchor.MiddleCenter,
                    Color.white, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, _bodyFont, FontStyle.Bold);
                lbl.raycastTarget = false;

                _bannerSwatchOutlines.Add((hex, outline));
            }

            RefreshBannerSwatchHighlights();
        }

        private void BuildLoadSaveTab(Transform parent)
        {
            _loadTabRoot = new GameObject("LoadSaveTabRoot");
            _loadTabRoot.transform.SetParent(parent, false);
            RectTransform full = _loadTabRoot.AddComponent<RectTransform>();
            full.anchorMin = Vector2.zero;
            full.anchorMax = Vector2.one;
            full.offsetMin = new Vector2(0f, 0f);
            full.offsetMax = new Vector2(0f, -72f);

            Image dim = _loadTabRoot.AddComponent<Image>();
            dim.sprite = _white;
            dim.color = new Color(0.03f, 0.03f, 0.03f, 0.72f);

            RectTransform card = BloodlinesUIHelper.CreatePanel(_loadTabRoot.transform, "LoadSaveCard", _theme, _white,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(-460f, -340f), new Vector2(460f, 340f), useMainMenuFrame: true, redOutline: true);

            BloodlinesUIHelper.CreateText(card, "Header", "Load Saved Campaign", 34, TextAnchor.MiddleCenter,
                BloodlinesUIHelper.RedHover,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(20f, -66f), new Vector2(-20f, -12f),
                _displayFont, FontStyle.Normal);

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesUIHelper.CreateButton(card, "RefreshSavesBtn", "Refresh", 14, _bodyFont, b1, _white, false,
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-124f, -58f), new Vector2(-22f, -20f),
                RefreshSaveList);

            BloodlinesUIHelper.CreateScrollView(card, "SaveListScroll", 8f,
                new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(24f, 68f), new Vector2(-24f, -76f),
                out _saveListContent);

            _saveEmptyText = BloodlinesUIHelper.CreateText(card, "NoSavesText",
                "No saved Congia campaigns found yet.\nSwitch to New Campaign to begin your conquest.",
                17, TextAnchor.MiddleCenter, BloodlinesUIHelper.MutedGrey,
                new Vector2(0.1f, 0.3f), new Vector2(0.9f, 0.7f), Vector2.zero, Vector2.zero,
                _bodyFont, FontStyle.Italic);

            BloodlinesUIHelper.CreateButton(card, "SwitchNewBtn", "Start New Campaign Instead", 16, _bodyFont, b1, _white, false,
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(-160f, 16f), new Vector2(160f, 56f),
                () => SetActiveTab(false));

            _loadTabRoot.SetActive(false);
        }

        private void BuildGuidedQuestsToggle(Transform parent)
        {
            GameObject row = new GameObject("GuidedQuestsToggleRow");
            row.transform.SetParent(parent, false);
            RectTransform rowRt = row.AddComponent<RectTransform>();
            rowRt.anchorMin = new Vector2(0f, 0f);
            rowRt.anchorMax = new Vector2(1f, 0f);
            rowRt.offsetMin = new Vector2(16f, 134f);
            rowRt.offsetMax = new Vector2(-16f, 162f);

            Image rowBg = row.AddComponent<Image>();
            rowBg.sprite = _white;
            rowBg.color = new Color(0.11f, 0.10f, 0.10f, 0.78f);

            GameObject boxGo = new GameObject("Checkbox");
            boxGo.transform.SetParent(rowRt, false);
            RectTransform bRt = boxGo.AddComponent<RectTransform>();
            bRt.anchorMin = new Vector2(0f, 0.5f);
            bRt.anchorMax = new Vector2(0f, 0.5f);
            bRt.offsetMin = new Vector2(8f, -10f);
            bRt.offsetMax = new Vector2(28f, 10f);
            Image boxImg = boxGo.AddComponent<Image>();
            boxImg.sprite = _white;
            boxImg.color = new Color(0.22f, 0.20f, 0.20f, 1f);

            GameObject checkGo = new GameObject("Checkmark");
            checkGo.transform.SetParent(bRt, false);
            RectTransform cRt = checkGo.AddComponent<RectTransform>();
            cRt.anchorMin = Vector2.zero;
            cRt.anchorMax = Vector2.one;
            cRt.offsetMin = new Vector2(3f, 3f);
            cRt.offsetMax = new Vector2(-3f, -3f);
            Image checkImg = checkGo.AddComponent<Image>();
            checkImg.sprite = _white;
            checkImg.color = BloodlinesUIHelper.GoldAccent;

            _guidedQuestsToggle = row.AddComponent<Toggle>();
            _guidedQuestsToggle.targetGraphic = boxImg;
            _guidedQuestsToggle.graphic = checkImg;
            _guidedQuestsToggle.isOn = _manager == null || _manager.GuidedQuestsEnabledForNewCampaign;
            _guidedQuestsToggle.onValueChanged.AddListener(on =>
            {
                if (_manager != null) _manager.GuidedQuestsEnabledForNewCampaign = on;
            });

            Text lbl = BloodlinesUIHelper.CreateText(rowRt, "Label", "Guided Quests (contextual mechanics checklist)", 12,
                TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(36f, 0f), new Vector2(-8f, 0f),
                _bodyFont, FontStyle.Bold);
            lbl.raycastTarget = false;
        }

    }
}
