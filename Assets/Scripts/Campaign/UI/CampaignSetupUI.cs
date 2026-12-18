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
    public class CampaignSetupUI : MonoBehaviour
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
                new Vector2(14f, 136f), new Vector2(-14f, -396f), useMainMenuFrame: false);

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

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;

            // Suggested Starter Fief Button
            BloodlinesUIHelper.CreateButton(rightPanel, "SuggestFiefBtn", "Suggested Starter Fief", 15, _bodyFont, b1, _white, false,
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(16f, 82f), new Vector2(-16f, 126f),
                OnSuggestStarterClicked);

            // Begin Campaign Primary Crimson Button
            _beginCampaignBtn = BloodlinesUIHelper.CreateButton(rightPanel, "BeginCampaignBtn", "Begin Campaign", 26,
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

        // =========================================================================
        // DATA REFRESH & INTERACTION
        // =========================================================================

        private void SetActiveTab(bool showLoadTab)
        {
            _showingLoadTab = showLoadTab;
            if (_newCampaignRoot != null) _newCampaignRoot.SetActive(!showLoadTab);
            if (_loadTabRoot != null) _loadTabRoot.SetActive(showLoadTab);

            BloodlinesUIHelper.SetButtonActiveStyle(_tabNewBtn, _white, !showLoadTab);
            BloodlinesUIHelper.SetButtonActiveStyle(_tabLoadBtn, _white, showLoadTab);

            if (showLoadTab)
            {
                RefreshSaveList();
            }
            else
            {
                RefreshKingdomSelectionStyles();
                RefreshRightPanel();
                SyncMapPreview(focusCamera: false);
            }
        }

        private void EnsureDefaultSelection()
        {
            CongiaWorldBlueprint world = _manager != null ? _manager.World : null;
            if (world == null || world.kingdoms == null || world.kingdoms.Count == 0) return;

            if (PreviewKingdomId <= 0 || world.GetKingdom(PreviewKingdomId) == null)
            {
                PreviewKingdomId = world.kingdoms[0].id;
            }

            if (SelectedStartingFiefId <= 0 || !IsFiefInKingdom(world, SelectedStartingFiefId, PreviewKingdomId))
            {
                SelectedStartingFiefId = CampaignWorldInitializer.SuggestStartingFief(world, PreviewKingdomId);
            }
        }

        private void RebuildKingdomList()
        {
            ClearChildren(_kingdomListContent);
            _kingdomButtons.Clear();

            CongiaWorldBlueprint world = _manager != null ? _manager.World : null;
            if (world == null || world.kingdoms == null) return;

            BloodlinesButtonSprites b2 = _theme != null ? _theme.button2 : default;

            for (int i = 0; i < world.kingdoms.Count; i++)
            {
                CongiaKingdomDef k = world.kingdoms[i];
                if (k == null) continue;

                int kid = k.id;
                PoliticalSystemType pol = k.GetPoliticalSystem();
                string polLabel = CampaignEnumHelpers.GetPoliticalSystemLabel(pol);
                string polShort = GetShortPoliticalRule(pol);
                int provCount = world.GetFiefsForKingdom(kid).Count;
                string diploSummary = BuildInitialDiplomacySummary(world, k);

                bool isSelected = kid == PreviewKingdomId;
                StyledButton btn = BloodlinesUIHelper.CreateButton(_kingdomListContent, $"KingdomCard_{kid}", "", 14,
                    _bodyFont, b2, _white, isSelected, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                    () => SelectKingdom(kid));

                LayoutElement le = btn.button.gameObject.AddComponent<LayoutElement>();
                le.preferredHeight = 128f;

                RectTransform rt = btn.button.GetComponent<RectTransform>();

                // Kingdom color swatch strip on left
                GameObject sw = new GameObject("Swatch");
                sw.transform.SetParent(rt, false);
                RectTransform swRt = sw.AddComponent<RectTransform>();
                swRt.anchorMin = new Vector2(0f, 0f);
                swRt.anchorMax = new Vector2(0f, 1f);
                swRt.offsetMin = new Vector2(8f, 10f);
                swRt.offsetMax = new Vector2(20f, -10f);
                Image swImg = sw.AddComponent<Image>();
                swImg.sprite = _white;
                swImg.color = ParseHexColor(k.colorHex, BloodlinesUIHelper.GoldAccent);
                swImg.raycastTarget = false;

                string titleStr = $"<b>{(!string.IsNullOrEmpty(k.fullName) ? k.fullName : k.name)}</b>";
                Text titleTxt = BloodlinesUIHelper.CreateText(rt, "Name", titleStr, 16, TextAnchor.UpperLeft,
                    BloodlinesUIHelper.MainWhite,
                    new Vector2(0f, 0.72f), new Vector2(1f, 1f), new Vector2(28f, 0f), new Vector2(-10f, -8f),
                    _bodyFont, FontStyle.Bold);
                titleTxt.raycastTarget = false;

                string badgeColor = GetPoliticalBadgeHex(pol);
                string bodyStr =
                    $"<color={badgeColor}><b>[{polLabel}]</b></color>  <color=#B8B2A6>{provCount} Fiefs  |  {k.cultureName}</color>\n" +
                    $"<size=12><color=#C8C2B8>{polShort}</color></size>\n" +
                    $"<size=12>{diploSummary}</size>";

                Text bodyTxt = BloodlinesUIHelper.CreateText(rt, "Details", bodyStr, 13, TextAnchor.UpperLeft,
                    BloodlinesUIHelper.MainWhite,
                    new Vector2(0f, 0f), new Vector2(1f, 0.74f), new Vector2(28f, 6f), new Vector2(-10f, -2f),
                    _bodyFont, FontStyle.Normal);
                bodyTxt.raycastTarget = false;

                _kingdomButtons.Add((kid, btn));
            }
        }

        private void SelectKingdom(int kingdomId)
        {
            CongiaWorldBlueprint world = _manager != null ? _manager.World : null;
            if (world == null) return;

            PreviewKingdomId = kingdomId;
            SelectedStartingFiefId = CampaignWorldInitializer.SuggestStartingFief(world, kingdomId);
            SetFiefNotice("Suggested frontier domain selected. Click any non-capital province on the map to customize.",
                BloodlinesUIHelper.MutedGrey);

            RefreshKingdomSelectionStyles();
            RefreshRightPanel();
            SyncMapPreview(focusCamera: true);
        }

        private void RefreshKingdomSelectionStyles()
        {
            for (int i = 0; i < _kingdomButtons.Count; i++)
            {
                var item = _kingdomButtons[i];
                BloodlinesUIHelper.SetButtonActiveStyle(item.btn, _white, item.kingdomId == PreviewKingdomId);
            }
        }

        private void RefreshBannerSwatchHighlights()
        {
            for (int i = 0; i < _bannerSwatchOutlines.Count; i++)
            {
                var item = _bannerSwatchOutlines[i];
                bool selected = string.Equals(item.hex, _selectedBannerHex, StringComparison.OrdinalIgnoreCase);
                item.outlineImg.color = selected ? BloodlinesUIHelper.GoldAccent : new Color(0.20f, 0.20f, 0.20f, 0.85f);
            }
        }

        private void RefreshRightPanel()
        {
            CongiaWorldBlueprint world = _manager != null ? _manager.World : null;
            if (world == null) return;

            CongiaKingdomDef kDef = world.GetKingdom(PreviewKingdomId);
            if (kDef != null)
            {
                PoliticalSystemType pol = kDef.GetPoliticalSystem();
                _selKingdomSwatch.color = ParseHexColor(kDef.colorHex, BloodlinesUIHelper.MainRed);
                _selKingdomTitle.text = !string.IsNullOrEmpty(kDef.fullName) ? kDef.fullName : kDef.name;
                _selKingdomRules.text =
                    $"<color={GetPoliticalBadgeHex(pol)}><b>{CampaignEnumHelpers.GetPoliticalSystemLabel(pol)}</b></color>\n" +
                    CampaignEnumHelpers.GetPoliticalSystemSummary(pol);
            }

            CongiaFiefDef fDef = world.GetFief(SelectedStartingFiefId);
            if (fDef != null)
            {
                FiefTier tier = fDef.GetFiefTier();
                float dev = fDef.development <= 1.05f ? fDef.development * 100f : fDef.development;
                float prosp = fDef.prosperity <= 1.05f ? fDef.prosperity * 100f : fDef.prosperity;

                _fiefHeaderText.text = $"{(!string.IsNullOrEmpty(fDef.fullName) ? fDef.fullName : fDef.name)}  [{tier}]";

                var flags = new List<string>();
                if (fDef.isCoastal) flags.Add("Coastal");
                if (fDef.hasRiver) flags.Add("River");
                if (fDef.hasWalls) flags.Add("Walled");
                if (fDef.hasCitadel) flags.Add("Citadel");
                if (fDef.hasTemple) flags.Add("Temple");
                string geoTags = flags.Count > 0 ? string.Join(" • ", flags) : "Inland";

                _fiefMetaText.text =
                    $"<b>Seat Burg:</b> {fDef.DisplayName}   |   <b>Biome:</b> {fDef.biomeName}\n" +
                    $"<b>Population:</b> {fDef.population:N0}   |   <b>Features:</b> {geoTags}\n" +
                    $"<b>Dev:</b> {dev:0}   |   <b>Prosperity:</b> {prosp:0}   |   <b>Roads:</b> {(fDef.roadNeighbors != null ? fDef.roadNeighbors.Length : 0)}";

                var gsb = new StringBuilder();
                gsb.Append("<b>Local Goods:</b> ");
                if (fDef.localGoodIds != null && fDef.localGoodIds.Length > 0)
                {
                    for (int i = 0; i < fDef.localGoodIds.Length; i++)
                    {
                        CongiaGoodDef good = world.GetGood(fDef.localGoodIds[i]);
                        if (good == null) continue;
                        if (i > 0) gsb.Append(", ");
                        StrategicGoodCategory cat = good.GetCategory();
                        gsb.Append(cat != StrategicGoodCategory.None ? $"{good.name} <color=#E8C257>[{cat}]</color>" : good.name);
                    }
                    gsb.Append("\n<size=12><color=#B8B2A6>");
                    gsb.Append(BuildingDatabase.GetStrategicSynergySummary(world, fDef.localGoodIds));
                    gsb.Append("</color></size>");
                }
                else
                {
                    gsb.Append("Local Subsistence");
                }
                _fiefGoodsText.text = gsb.ToString();
            }
            else
            {
                _fiefHeaderText.text = "No Starting Fief Selected";
                _fiefMetaText.text = "Select a kingdom or click a province on the map.";
                _fiefGoodsText.text = string.Empty;
            }

            if (_beginCampaignBtn.button != null)
            {
                _beginCampaignBtn.button.interactable = kDef != null && fDef != null;
            }
        }

        private void RefreshSaveList()
        {
            ClearChildren(_saveListContent);
            CampaignSaveStore store = _manager != null ? _manager.SaveStore : null;
            List<CampaignSaveSlotMeta> slots = store != null ? store.ListSlotMetadata() : new List<CampaignSaveSlotMeta>();

            if (_saveEmptyText != null)
            {
                _saveEmptyText.gameObject.SetActive(slots.Count == 0);
            }

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;

            for (int i = 0; i < slots.Count; i++)
            {
                CampaignSaveSlotMeta meta = slots[i];
                if (meta == null) continue;

                string slotName = meta.slotName;
                bool isAuto = string.Equals(slotName, CampaignSaveStore.AutosaveSlotName, StringComparison.OrdinalIgnoreCase);

                GameObject row = new GameObject($"SaveRow_{i}");
                row.transform.SetParent(_saveListContent, false);
                LayoutElement le = row.AddComponent<LayoutElement>();
                le.preferredHeight = 76f;

                Image bg = row.AddComponent<Image>();
                bg.sprite = _white;
                bg.color = isAuto
                    ? new Color(0.19f, 0.14f, 0.08f, 0.90f)
                    : new Color(0.12f, 0.11f, 0.11f, 0.90f);

                string tag = isAuto ? "<color=#E8C257>[AUTOSAVE]</color> " : string.Empty;
                string timeStr = meta.lastWriteUtc > DateTime.MinValue
                    ? meta.lastWriteUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm")
                    : string.Empty;
                string lordStr = !string.IsNullOrEmpty(meta.playerName) ? meta.playerName : "Lord";
                string realmStr = !string.IsNullOrEmpty(meta.kingdomName) ? meta.kingdomName : "Congia";

                string info =
                    $"{tag}<b>{meta.saveName}</b>   <color=#9E9E9E>({slotName})</color>\n" +
                    $"<color=#D8D2C8>{lordStr} of {realmStr}</color>  |  <color=#E8C257>{meta.dateString}</color>  |  <color=#8E8E8E>{timeStr}</color>";

                BloodlinesUIHelper.CreateText(row.transform, "Info", info, 15, TextAnchor.MiddleLeft,
                    BloodlinesUIHelper.MainWhite,
                    new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(14f, 4f), new Vector2(-240f, -4f),
                    _bodyFont, FontStyle.Normal);

                BloodlinesUIHelper.CreateButton(row.transform, "LoadBtn", "Load", 16, _bodyFont, b3, _white, true,
                    new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-224f, -22f), new Vector2(-118f, 22f),
                    () => _manager?.LoadCampaignSlot(slotName));

                BloodlinesUIHelper.CreateButton(row.transform, "DelBtn", "Delete", 14, _bodyFont, b1, _white, false,
                    new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-110f, -22f), new Vector2(-12f, 22f),
                    () =>
                    {
                        _manager?.SaveStore?.DeleteSlot(slotName);
                        RefreshSaveList();
                    });
            }
        }

        private void OnSuggestStarterClicked()
        {
            CongiaWorldBlueprint world = _manager != null ? _manager.World : null;
            if (world == null || PreviewKingdomId <= 0) return;

            SelectedStartingFiefId = CampaignWorldInitializer.SuggestStartingFief(world, PreviewKingdomId);
            SetFiefNotice("Selected the recommended frontier starting domain for this realm.", BloodlinesUIHelper.GoldAccent);
            RefreshRightPanel();
            SyncMapPreview(focusCamera: false);
            if (SelectedStartingFiefId > 0)
            {
                _manager?.FocusOnFief(SelectedStartingFiefId);
            }
        }

        private void OnBeginCampaignClicked()
        {
            if (_manager == null || PreviewKingdomId <= 0) return;

            string lordName = _lordNameInput != null ? _lordNameInput.text.Trim() : string.Empty;
            string houseName = _houseNameInput != null ? _houseNameInput.text.Trim() : string.Empty;
            if (string.IsNullOrEmpty(lordName)) lordName = "Aldric";
            if (string.IsNullOrEmpty(houseName)) houseName = "House Vance";

            _manager.LaunchNewCampaign(PreviewKingdomId, SelectedStartingFiefId, lordName, houseName, _selectedBannerHex);
        }

        private void SyncMapPreview(bool focusCamera)
        {
            if (_manager == null) return;
            _manager.MapRenderer?.RefreshVisuals(null, MapMode.Political, SelectedStartingFiefId, _manager.HoveredFiefId, PreviewKingdomId);
            if (focusCamera && PreviewKingdomId > 0)
            {
                _manager.FocusOnKingdom(PreviewKingdomId);
            }
        }

        private void UpdateMapHoverHint(int hoveredFiefId)
        {
            CongiaWorldBlueprint world = _manager != null ? _manager.World : null;
            if (world == null || hoveredFiefId <= 0)
            {
                _mapHoverHintText.text = "Pan: WASD / Right-Drag   |   Zoom: Scroll   |   Click a Congia province to select Realm & Starting Fief";
                return;
            }

            CongiaFiefDef fDef = world.GetFief(hoveredFiefId);
            if (fDef == null)
            {
                _mapHoverHintText.text = "Pan: WASD / Right-Drag   |   Zoom: Scroll   |   Click a Congia province to select";
                return;
            }

            CongiaKingdomDef kDef = world.GetKingdom(fDef.initialKingdomId);
            string kName = kDef != null ? kDef.name : "Independent";
            bool isCap = kDef != null && (fDef.id == kDef.capitalFiefId || fDef.GetFiefTier() == FiefTier.Capital);
            string capTag = isCap ? " <color=#E8C257>[Capital — selects realm]</color>" : " <color=#8CD97A>[Click to start here]</color>";

            _mapHoverHintText.text = $"<b>{fDef.DisplayName}</b> ({fDef.GetFiefTier()})  —  {kName}  |  {fDef.biomeName}{capTag}";
        }

        private void SetFiefNotice(string text, Color color)
        {
            if (_fiefNoticeText == null) return;
            _fiefNoticeText.text = text;
            _fiefNoticeText.color = color;
        }

        // =========================================================================
        // HELPERS
        // =========================================================================

        private static bool IsFiefInKingdom(CongiaWorldBlueprint world, int fiefId, int kingdomId)
        {
            if (world == null || fiefId <= 0) return false;
            CongiaFiefDef f = world.GetFief(fiefId);
            return f != null && f.initialKingdomId == kingdomId;
        }

        private static string BuildInitialDiplomacySummary(CongiaWorldBlueprint world, CongiaKingdomDef k)
        {
            var parts = new List<string>();

            // Check active wars
            if (world.activeWars != null)
            {
                for (int i = 0; i < world.activeWars.Count; i++)
                {
                    CongiaActiveWarDef w = world.activeWars[i];
                    if (w == null) continue;
                    bool inAtk = ArrayContains(w.attackerKingdomIds, k.id);
                    bool inDef = ArrayContains(w.defenderKingdomIds, k.id);
                    if (inAtk || inDef)
                    {
                        parts.Add($"<color=#E8554A>At War ({w.name})</color>");
                    }
                }
            }

            // Check suzerains / vassals / allies
            int vassals = 0;
            string suzerainName = null;
            if (k.diplomacyRelations != null)
            {
                for (int i = 0; i < k.diplomacyRelations.Count; i++)
                {
                    KingdomDiplomacyEntry rel = k.diplomacyRelations[i];
                    if (rel == null) continue;
                    DiplomaticStance st = rel.GetStance();
                    if (st == DiplomaticStance.Suzerain)
                    {
                        vassals++;
                    }
                    else if (st == DiplomaticStance.Vassal)
                    {
                        CongiaKingdomDef suz = world.GetKingdom(rel.targetKingdomId);
                        if (suz != null) suzerainName = suz.name;
                    }
                }
            }

            if (vassals > 0) parts.Add($"<color=#E8C257>{vassals} Vassal{(vassals > 1 ? "s" : "")}</color>");
            if (!string.IsNullOrEmpty(suzerainName)) parts.Add($"<color=#9AC4E8>Vassal of {suzerainName}</color>");

            return parts.Count > 0 ? string.Join("  |  ", parts) : "<color=#8CD97A>At Peace</color>";
        }

        private static string GetShortPoliticalRule(PoliticalSystemType sys)
        {
            switch (sys)
            {
                case PoliticalSystemType.FeudalMonarchy:
                    return "Council votes by Influence; Sovereign holds Royal Veto.";
                case PoliticalSystemType.ImperialBureaucracy:
                    return "Crown appoints fiefs by Merit; Petition or buy Charters.";
                case PoliticalSystemType.MerchantRepublic:
                    return "Sealed gold auctions (losers refunded); elected Doge; +20% trade.";
                case PoliticalSystemType.NomadicClanMeritocracy:
                    return "Right of Conquest; rivals issue Clan Duels over Domain Limit.";
                default:
                    return string.Empty;
            }
        }

        private static string GetPoliticalBadgeHex(PoliticalSystemType sys)
        {
            switch (sys)
            {
                case PoliticalSystemType.FeudalMonarchy: return "#E8C257";
                case PoliticalSystemType.ImperialBureaucracy: return "#C985E8";
                case PoliticalSystemType.MerchantRepublic: return "#68D49B";
                case PoliticalSystemType.NomadicClanMeritocracy: return "#E88B54";
                default: return "#D2D2D2";
            }
        }

        private static bool ArrayContains(int[] arr, int val)
        {
            if (arr == null) return false;
            for (int i = 0; i < arr.Length; i++)
                if (arr[i] == val) return true;
            return false;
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
