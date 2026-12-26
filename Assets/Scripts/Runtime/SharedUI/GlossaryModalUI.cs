using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using WarGame.Campaign;

namespace WarGame
{
    /// <summary>
    /// 2-pane searchable Bloodlines-styled In-Game Glossary / Codex modal.
    /// Left pane: live search InputField, category filter buttons, scrollable entry list.
    /// Right pane: scrollable detail card with Back history, Title, Category/FeatureFlag badge,
    /// Summary, How It Works bullets, Strategy Tips callout, and clickable Related Topics chips.
    /// Wired into FontSizeScaler and safe at 1280x720 even at XL (130%) font scale.
    /// </summary>
    public sealed class GlossaryModalUI : MonoBehaviour
    {
        public static GlossaryModalUI Instance { get; private set; }
        public bool IsOpen => _modalRoot != null && _modalRoot.activeSelf;

        private BloodlinesUITheme _theme;
        private Sprite _white;
        private Font _displayFont;
        private Font _bodyFont;
        private Func<CampaignState> _stateProvider;

        private GameObject _modalRoot;
        private InputField _searchInput;
        private Text _resultCountText;
        private RectTransform _entryListContent;
        private ScrollRect _entryListScroll;
        private RectTransform _detailContent;
        private ScrollRect _detailScroll;

        private StyledButton _backBtn;
        private Text _detailTitleText;
        private Text _detailBadgeText;
        private Image _detailBadgeBg;
        private Text _detailFlagBadgeText;
        private GameObject _detailFlagBadgeObj;
        private Text _detailSummaryText;
        private Text _detailHowText;
        private Text _detailTipsText;
        private RectTransform _relatedGridRt;
        private GameObject _relatedSectionObj;
        private GameObject _emptyStateObj;
        private GameObject _detailBodyObj;

        private readonly List<StyledButton> _categoryButtons = new List<StyledButton>(8);
        private readonly List<GlossaryCategory?> _categoryValues = new List<GlossaryCategory?>(8);
        private readonly List<GameObject> _entryRowObjects = new List<GameObject>(72);
        private readonly List<StyledButton> _entryRowButtons = new List<StyledButton>(72);
        private readonly List<string> _entryRowIds = new List<string>(72);
        private readonly List<GameObject> _relatedChipObjects = new List<GameObject>(6);
        private readonly List<string> _history = new List<string>(16);

        private GlossaryCategory? _activeCategory = null;
        private string _searchQuery = string.Empty;
        private string _selectedEntryId = string.Empty;
        private bool _built;

        private static readonly Color BackdropCol = new Color(0.02f, 0.015f, 0.015f, 0.78f);
        private static readonly Color PaneBgCol = new Color(0.085f, 0.072f, 0.068f, 0.96f);
        private static readonly Color TipBoxCol = new Color(0.16f, 0.125f, 0.07f, 0.92f);
        private static readonly Color BadgeCol = new Color(0.24f, 0.17f, 0.10f, 0.95f);
        private static readonly Color DisabledFlagCol = new Color(0.32f, 0.30f, 0.30f, 0.92f);
        private static readonly Color DividerCol = new Color(0.45f, 0.36f, 0.22f, 0.55f);

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }
            Instance = this;
        }

        private void OnDestroy()
        {
            GameSettingsStore.OnSettingsChanged -= HandleSettingsChanged;
            if (Instance == this)
                Instance = null;
        }

        public void Initialize(Transform canvasRoot, BloodlinesUITheme theme, Func<CampaignState> stateProvider = null)
        {
            if (canvasRoot == null) return;
            _theme = theme;
            _white = ProceduralArt.GetWhitePixel();
            Font fallback = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (fallback == null) fallback = Font.CreateDynamicFontFromOSFont("Arial", 16);
            _displayFont = theme != null && theme.displayFont != null ? theme.displayFont : fallback;
            _bodyFont = theme != null && theme.bodyFont != null ? theme.bodyFont : fallback;
            _stateProvider = stateProvider;

            if (!_built)
            {
                BuildUI(canvasRoot);
                _built = true;
            }

            GameSettingsStore.OnSettingsChanged -= HandleSettingsChanged;
            GameSettingsStore.OnSettingsChanged += HandleSettingsChanged;
            _modalRoot.SetActive(false);
        }

        public void Open(string initialEntryId = null)
        {
            if (_modalRoot == null) return;

            _modalRoot.SetActive(true);
            _modalRoot.transform.SetAsLastSibling();
            _history.Clear();

            if (!string.IsNullOrEmpty(initialEntryId))
            {
                GlossaryEntry target = GlossaryCatalog.GetById(initialEntryId);
                if (target != null)
                {
                    _activeCategory = null;
                    _searchQuery = string.Empty;
                    if (_searchInput != null) _searchInput.SetTextWithoutNotify(string.Empty);
                    _selectedEntryId = target.Id;
                }
            }
            else if (string.IsNullOrEmpty(_selectedEntryId) && GlossaryCatalog.All.Count > 0)
            {
                _selectedEntryId = GlossaryCatalog.All[0].Id;
            }

            RefreshCategoryStyles();
            RebuildEntryList();
            ShowEntry(_selectedEntryId, pushHistory: false);
            ApplyFontScale();
        }

        public void Close()
        {
            if (_modalRoot != null)
                _modalRoot.SetActive(false);
        }

        public void Toggle()
        {
            if (_modalRoot != null && _modalRoot.activeSelf)
                Close();
            else
                Open();
        }

        public void SelectEntry(string entryId)
        {
            if (string.IsNullOrEmpty(entryId)) return;
            if (GlossaryCatalog.GetById(entryId) == null) return;

            bool push = !string.IsNullOrEmpty(_selectedEntryId) && _selectedEntryId != entryId;
            ShowEntry(entryId, push);

            // If jumping via Related Topics to an entry hidden by current filters, reveal it cleanly
            if (!IsEntryInCurrentRows(entryId))
            {
                _activeCategory = null;
                _searchQuery = string.Empty;
                if (_searchInput != null) _searchInput.SetTextWithoutNotify(string.Empty);
                RefreshCategoryStyles();
                RebuildEntryList();
            }
            else
            {
                RefreshEntryRowStyles();
            }
        }

        public void NavigateBack()
        {
            while (_history.Count > 0)
            {
                int lastIdx = _history.Count - 1;
                string prevId = _history[lastIdx];
                _history.RemoveAt(lastIdx);
                if (GlossaryCatalog.GetById(prevId) != null)
                {
                    ShowEntry(prevId, pushHistory: false);
                    if (!IsEntryInCurrentRows(prevId))
                    {
                        _activeCategory = null;
                        _searchQuery = string.Empty;
                        if (_searchInput != null) _searchInput.SetTextWithoutNotify(string.Empty);
                        RefreshCategoryStyles();
                        RebuildEntryList();
                    }
                    else
                    {
                        RefreshEntryRowStyles();
                    }
                    return;
                }
            }
            UpdateBackButtonState();
        }

        private void Update()
        {
            if (_modalRoot == null || !_modalRoot.activeSelf) return;
            if (CampaignInputGuard.IsTypingInInputField()) return;

            // Only self-close on Escape when CampaignManager is NOT driving centralized Escape precedence
            if (CampaignManager.Instance == null && Input.GetKeyDown(KeyCode.Escape))
            {
                if (OptionsMenuUI.IsOpen) return;
                Close();
            }
        }

        private void HandleSettingsChanged(GameSettingsData settings)
        {
            if (_modalRoot != null)
                ApplyFontScale();
        }

        private void ApplyFontScale()
        {
            if (_modalRoot == null) return;
            FontSizeScaler.ApplyToHierarchy(_modalRoot, GameSettingsStore.Current.fontSizePreset);
        }

        private CampaignState ResolveState()
        {
            if (_stateProvider != null)
                return _stateProvider();
            CampaignManager mgr = CampaignManager.Instance;
            return mgr != null ? mgr.State : null;
        }

        // ----------------------------------------------------------------
        // UI Construction (1280x720 + XL 130% Safe)
        // ----------------------------------------------------------------

        private void BuildUI(Transform canvasRoot)
        {
            _modalRoot = new GameObject("GlossaryCodexModal");
            _modalRoot.transform.SetParent(canvasRoot, false);
            RectTransform rootRt = _modalRoot.AddComponent<RectTransform>();
            rootRt.anchorMin = Vector2.zero;
            rootRt.anchorMax = Vector2.one;
            rootRt.offsetMin = Vector2.zero;
            rootRt.offsetMax = Vector2.zero;

            Image backdrop = _modalRoot.AddComponent<Image>();
            backdrop.sprite = _white;
            backdrop.color = BackdropCol;
            backdrop.raycastTarget = true;

            RectTransform card = BloodlinesUIHelper.CreatePanel(
                _modalRoot.transform, "GlossaryCard", _theme, _white,
                new Vector2(0.05f, 0.05f), new Vector2(0.95f, 0.95f),
                Vector2.zero, Vector2.zero, useMainMenuFrame: false, redOutline: true);

            BloodlinesUIHelper.CreateNoticeHeader(
                card, "Header", "Codex & Glossary", _theme, _white, _displayFont,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(14f, -66f), new Vector2(-62f, -10f), 26);

            BloodlinesUIHelper.CreateCloseButton(card, _theme, _white, Close);

            // Split container below header
            GameObject splitGo = new GameObject("CodexSplit");
            splitGo.transform.SetParent(card, false);
            RectTransform splitRt = splitGo.AddComponent<RectTransform>();
            splitRt.anchorMin = Vector2.zero;
            splitRt.anchorMax = Vector2.one;
            splitRt.offsetMin = new Vector2(16f, 16f);
            splitRt.offsetMax = new Vector2(-16f, -74f);

            BuildLeftPane(splitRt);
            BuildRightPane(splitRt);
        }

        private void BuildLeftPane(RectTransform parent)
        {
            GameObject leftGo = new GameObject("LeftPane");
            leftGo.transform.SetParent(parent, false);
            RectTransform leftRt = leftGo.AddComponent<RectTransform>();
            leftRt.anchorMin = new Vector2(0f, 0f);
            leftRt.anchorMax = new Vector2(0.36f, 1f);
            leftRt.offsetMin = Vector2.zero;
            leftRt.offsetMax = new Vector2(-8f, 0f);

            Image leftBg = leftGo.AddComponent<Image>();
            leftBg.sprite = _white;
            leftBg.color = PaneBgCol;

            Outline leftOutline = leftGo.AddComponent<Outline>();
            leftOutline.effectColor = DividerCol;
            leftOutline.effectDistance = new Vector2(1f, -1f);

            // Search box
            _searchInput = BloodlinesUIHelper.CreateInputField(
                leftRt, "GlossarySearchInput", _theme, _white, _bodyFont,
                "Search mechanics, numbers, rules...", 15,
                new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(12f, -54f), new Vector2(-12f, -12f));
            _searchInput.characterLimit = 64;
            _searchInput.onValueChanged.AddListener(OnSearchChanged);

            // 2-column category filter container ("All" + 7 categories = 4 rows x 2 cols, proportional anchors)
            GameObject catGridGo = new GameObject("CategoryFilters");
            catGridGo.transform.SetParent(leftRt, false);
            RectTransform catRt = catGridGo.AddComponent<RectTransform>();
            catRt.anchorMin = new Vector2(0f, 1f);
            catRt.anchorMax = new Vector2(1f, 1f);
            catRt.offsetMin = new Vector2(12f, -214f);
            catRt.offsetMax = new Vector2(-12f, -62f);

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            _categoryButtons.Clear();
            _categoryValues.Clear();
            AddCategoryButton(catRt, 0, null, "All Topics", b1);
            IReadOnlyList<GlossaryCategory> cats = GlossaryCatalog.Categories;
            for (int i = 0; i < cats.Count; i++)
            {
                AddCategoryButton(catRt, i + 1, cats[i], GlossaryCatalog.GetCategoryLabel(cats[i]), b1);
            }

            // Result count line
            _resultCountText = BloodlinesUIHelper.CreateText(
                leftRt, "ResultCount", "", 13, TextAnchor.MiddleLeft, BloodlinesUIHelper.MutedGrey,
                new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(14f, -242f), new Vector2(-14f, -218f), _bodyFont, FontStyle.Italic);

            // Scrollable entry list
            _entryListScroll = BloodlinesUIHelper.CreateScrollView(
                leftRt, "EntryListScroll", 5f,
                new Vector2(0f, 0f), new Vector2(1f, 1f),
                new Vector2(12f, 12f), new Vector2(-12f, -246f),
                out _entryListContent);
        }

        private void AddCategoryButton(Transform parent, int index, GlossaryCategory? category, string label, BloodlinesButtonSprites sprites)
        {
            int col = index % 2;
            int row = index / 2;
            float xMin = col == 0 ? 0f : 0.5f;
            float xMax = col == 0 ? 0.5f : 1f;
            float yMax = 1f - row * 0.25f;
            float yMin = yMax - 0.25f;
            Vector2 offMin = new Vector2(col == 0 ? 0f : 3f, 2f);
            Vector2 offMax = new Vector2(col == 0 ? -3f : 0f, -2f);

            StyledButton sb = BloodlinesUIHelper.CreateButton(
                parent, "Cat_" + (category.HasValue ? category.Value.ToString() : "All"),
                label, 13, _bodyFont, sprites, _white, !category.HasValue,
                new Vector2(xMin, yMin), new Vector2(xMax, yMax), offMin, offMax,
                () => OnCategoryClicked(category));

            if (sb.label != null)
            {
                sb.label.resizeTextForBestFit = true;
                sb.label.resizeTextMinSize = 10;
                sb.label.resizeTextMaxSize = 14;
            }
            _categoryButtons.Add(sb);
            _categoryValues.Add(category);
        }

        private void BuildRightPane(RectTransform parent)
        {
            GameObject rightGo = new GameObject("RightPane");
            rightGo.transform.SetParent(parent, false);
            RectTransform rightRt = rightGo.AddComponent<RectTransform>();
            rightRt.anchorMin = new Vector2(0.36f, 0f);
            rightRt.anchorMax = new Vector2(1f, 1f);
            rightRt.offsetMin = new Vector2(8f, 0f);
            rightRt.offsetMax = Vector2.zero;

            Image rightBg = rightGo.AddComponent<Image>();
            rightBg.sprite = _white;
            rightBg.color = PaneBgCol;

            Outline rightOutline = rightGo.AddComponent<Outline>();
            rightOutline.effectColor = DividerCol;
            rightOutline.effectDistance = new Vector2(1f, -1f);

            // Top bar inside right pane (Back button + Category/Flag badges)
            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            _backBtn = BloodlinesUIHelper.CreateButton(
                rightRt, "BackBtn", "< Back", 14, _bodyFont, b1, _white, false,
                new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(18f, -52f), new Vector2(118f, -14f),
                NavigateBack);

            // Category badge
            GameObject catBadgeGo = new GameObject("CategoryBadge");
            catBadgeGo.transform.SetParent(rightRt, false);
            RectTransform cbRt = catBadgeGo.AddComponent<RectTransform>();
            cbRt.anchorMin = new Vector2(0f, 1f);
            cbRt.anchorMax = new Vector2(0f, 1f);
            cbRt.offsetMin = new Vector2(132f, -49f);
            cbRt.offsetMax = new Vector2(360f, -17f);
            _detailBadgeBg = catBadgeGo.AddComponent<Image>();
            _detailBadgeBg.sprite = _white;
            _detailBadgeBg.color = BadgeCol;
            _detailBadgeText = BloodlinesUIHelper.CreateText(
                cbRt, "Label", "", 13, TextAnchor.MiddleCenter, BloodlinesUIHelper.GoldAccent,
                Vector2.zero, Vector2.one, new Vector2(8f, 0f), new Vector2(-8f, 0f), _bodyFont, FontStyle.Bold);
            _detailBadgeText.resizeTextForBestFit = true;
            _detailBadgeText.resizeTextMinSize = 10;
            _detailBadgeText.resizeTextMaxSize = 14;

            // Optional [Disabled in Current Options] badge
            _detailFlagBadgeObj = new GameObject("DisabledFlagBadge");
            _detailFlagBadgeObj.transform.SetParent(rightRt, false);
            RectTransform fbRt = _detailFlagBadgeObj.AddComponent<RectTransform>();
            fbRt.anchorMin = new Vector2(0f, 1f);
            fbRt.anchorMax = new Vector2(0f, 1f);
            fbRt.offsetMin = new Vector2(372f, -49f);
            fbRt.offsetMax = new Vector2(690f, -17f);
            Image fbImg = _detailFlagBadgeObj.AddComponent<Image>();
            fbImg.sprite = _white;
            fbImg.color = DisabledFlagCol;
            _detailFlagBadgeText = BloodlinesUIHelper.CreateText(
                fbRt, "FlagLabel", "[Disabled in Current Options]", 13, TextAnchor.MiddleCenter,
                new Color(0.84f, 0.80f, 0.78f, 1f),
                Vector2.zero, Vector2.one, new Vector2(8f, 0f), new Vector2(-8f, 0f), _bodyFont, FontStyle.Italic);
            _detailFlagBadgeText.resizeTextForBestFit = true;
            _detailFlagBadgeText.resizeTextMinSize = 10;
            _detailFlagBadgeText.resizeTextMaxSize = 14;
            _detailFlagBadgeObj.SetActive(false);

            // Detail scroll view
            _detailScroll = BloodlinesUIHelper.CreateScrollView(
                rightRt, "DetailScroll", 14f,
                new Vector2(0f, 0f), new Vector2(1f, 1f),
                new Vector2(20f, 16f), new Vector2(-18f, -62f),
                out _detailContent);

            VerticalLayoutGroup vlg = _detailContent.GetComponent<VerticalLayoutGroup>();
            if (vlg != null)
            {
                vlg.childControlHeight = true;
                vlg.childControlWidth = true;
                vlg.childForceExpandWidth = true;
                vlg.padding = new RectOffset(4, 16, 4, 24);
            }

            // Empty search state
            _emptyStateObj = new GameObject("EmptyState");
            _emptyStateObj.transform.SetParent(_detailContent, false);
            Text emptyTxt = _emptyStateObj.AddComponent<Text>();
            emptyTxt.font = _bodyFont;
            emptyTxt.fontSize = 17;
            emptyTxt.color = BloodlinesUIHelper.MutedGrey;
            emptyTxt.alignment = TextAnchor.MiddleLeft;
            emptyTxt.text = "No Codex entries match your current filter. Try clearing the search box or switching to All Topics.";
            emptyTxt.horizontalOverflow = HorizontalWrapMode.Wrap;
            emptyTxt.verticalOverflow = VerticalWrapMode.Overflow;
            _emptyStateObj.SetActive(false);

            // Body container holding Title, Summary, How It Works, Tips, Related Topics
            _detailBodyObj = new GameObject("DetailBody");
            _detailBodyObj.transform.SetParent(_detailContent, false);
            VerticalLayoutGroup bodyVlg = _detailBodyObj.AddComponent<VerticalLayoutGroup>();
            bodyVlg.spacing = 14f;
            bodyVlg.childControlWidth = true;
            bodyVlg.childControlHeight = true;
            bodyVlg.childForceExpandWidth = true;
            bodyVlg.childForceExpandHeight = false;

            _detailTitleText = CreateWrappingText(_detailBodyObj.transform, "Title", 28, _displayFont, FontStyle.Bold, BloodlinesUIHelper.GoldAccent);
            _detailSummaryText = CreateWrappingText(_detailBodyObj.transform, "Summary", 17, _bodyFont, FontStyle.Bold, BloodlinesUIHelper.MainWhite);

            // Divider line
            GameObject div = new GameObject("Divider");
            div.transform.SetParent(_detailBodyObj.transform, false);
            Image divImg = div.AddComponent<Image>();
            divImg.sprite = _white;
            divImg.color = DividerCol;
            LayoutElement divLe = div.AddComponent<LayoutElement>();
            divLe.preferredHeight = 2f;
            divLe.minHeight = 2f;

            CreateWrappingText(_detailBodyObj.transform, "HowHeader", 16, _displayFont, FontStyle.Bold, BloodlinesUIHelper.GoldAccent).text = "HOW IT WORKS";
            _detailHowText = CreateWrappingText(_detailBodyObj.transform, "HowBody", 16, _bodyFont, FontStyle.Normal, BloodlinesUIHelper.MainWhite);

            // Strategy Tips callout box
            GameObject tipBox = new GameObject("TipsCallout");
            tipBox.transform.SetParent(_detailBodyObj.transform, false);
            Image tipBg = tipBox.AddComponent<Image>();
            tipBg.sprite = _white;
            tipBg.color = TipBoxCol;
            Outline tipOutline = tipBox.AddComponent<Outline>();
            tipOutline.effectColor = BloodlinesUIHelper.GoldAccent;
            tipOutline.effectDistance = new Vector2(1f, -1f);
            VerticalLayoutGroup tipVlg = tipBox.AddComponent<VerticalLayoutGroup>();
            tipVlg.padding = new RectOffset(14, 14, 12, 12);
            tipVlg.spacing = 6f;
            tipVlg.childControlWidth = true;
            tipVlg.childControlHeight = true;
            tipVlg.childForceExpandWidth = true;
            tipVlg.childForceExpandHeight = false;

            CreateWrappingText(tipBox.transform, "TipsHeader", 15, _displayFont, FontStyle.Bold, BloodlinesUIHelper.GoldAccent).text = "STRATEGY TIPS";
            _detailTipsText = CreateWrappingText(tipBox.transform, "TipsBody", 15, _bodyFont, FontStyle.Normal, BloodlinesUIHelper.MainWhite);

            // Related Topics section
            _relatedSectionObj = new GameObject("RelatedSection");
            _relatedSectionObj.transform.SetParent(_detailBodyObj.transform, false);
            VerticalLayoutGroup relVlg = _relatedSectionObj.AddComponent<VerticalLayoutGroup>();
            relVlg.spacing = 8f;
            relVlg.childControlWidth = true;
            relVlg.childControlHeight = true;
            relVlg.childForceExpandWidth = true;
            relVlg.childForceExpandHeight = false;

            CreateWrappingText(_relatedSectionObj.transform, "RelatedHeader", 16, _displayFont, FontStyle.Bold, BloodlinesUIHelper.GoldAccent).text = "RELATED TOPICS";

            GameObject chipsGo = new GameObject("RelatedChipsGrid");
            chipsGo.transform.SetParent(_relatedSectionObj.transform, false);
            _relatedGridRt = chipsGo.AddComponent<RectTransform>();
            GridLayoutGroup chipGrid = chipsGo.AddComponent<GridLayoutGroup>();
            chipGrid.cellSize = new Vector2(300f, 38f);
            chipGrid.spacing = new Vector2(8f, 8f);
            chipGrid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            chipGrid.constraintCount = 2;
            chipGrid.childAlignment = TextAnchor.UpperLeft;
        }

        private Text CreateWrappingText(Transform parent, string name, int size, Font font, FontStyle style, Color color)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            Text txt = go.AddComponent<Text>();
            txt.font = font;
            txt.fontSize = size;
            txt.fontStyle = style;
            txt.color = color;
            txt.supportRichText = true;
            txt.alignment = TextAnchor.UpperLeft;
            txt.horizontalOverflow = HorizontalWrapMode.Wrap;
            txt.verticalOverflow = VerticalWrapMode.Overflow;
            txt.lineSpacing = 1.18f;
            txt.raycastTarget = false;
            return txt;
        }

        // ----------------------------------------------------------------
        // Events & Dynamic Refresh
        // ----------------------------------------------------------------

        private void OnSearchChanged(string value)
        {
            _searchQuery = value ?? string.Empty;
            RebuildEntryList();
        }

        private void OnCategoryClicked(GlossaryCategory? category)
        {
            _activeCategory = category;
            RefreshCategoryStyles();
            RebuildEntryList();
        }

        private void RefreshCategoryStyles()
        {
            for (int i = 0; i < _categoryButtons.Count; i++)
            {
                bool active = _categoryValues[i] == _activeCategory;
                BloodlinesUIHelper.SetButtonActiveStyle(_categoryButtons[i], _white, active);
            }
        }

        private void RebuildEntryList()
        {
            for (int i = 0; i < _entryRowObjects.Count; i++)
            {
                if (_entryRowObjects[i] != null) Destroy(_entryRowObjects[i]);
            }
            _entryRowObjects.Clear();
            _entryRowButtons.Clear();
            _entryRowIds.Clear();

            List<GlossaryEntry> matches = GlossaryCatalog.Filter(_activeCategory, _searchQuery);
            CampaignState state = ResolveState();
            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;

            if (_resultCountText != null)
            {
                _resultCountText.text = matches.Count == 1
                    ? "1 matching entry"
                    : $"{matches.Count} matching entries";
            }

            for (int i = 0; i < matches.Count; i++)
            {
                GlossaryEntry entry = matches[i];
                string capturedId = entry.Id;
                bool disabled = GlossaryCatalog.IsFeatureFlagDisabled(state, entry.FeatureFlagTag);
                string label = disabled ? entry.Title + "  [Off]" : entry.Title;

                StyledButton sb = BloodlinesUIHelper.CreateButton(
                    _entryListContent, "Entry_" + entry.Id, label, 14, _bodyFont, b1, _white,
                    entry.Id == _selectedEntryId,
                    new Vector2(0f, 1f), new Vector2(1f, 1f),
                    Vector2.zero, new Vector2(0f, 38f),
                    () => SelectEntry(capturedId));

                RectTransform rowRt = sb.button != null ? sb.button.GetComponent<RectTransform>() : null;
                if (rowRt != null)
                {
                    rowRt.sizeDelta = new Vector2(0f, 38f);
                    _entryRowObjects.Add(rowRt.gameObject);
                }
                if (sb.label != null)
                {
                    sb.label.alignment = TextAnchor.MiddleLeft;
                    RectTransform lrt = sb.label.rectTransform;
                    lrt.offsetMin = new Vector2(12f, 2f);
                    lrt.offsetMax = new Vector2(-10f, -2f);
                    sb.label.resizeTextForBestFit = true;
                    sb.label.resizeTextMinSize = 10;
                    sb.label.resizeTextMaxSize = 15;
                    if (disabled && entry.Id != _selectedEntryId)
                        sb.label.color = BloodlinesUIHelper.MutedGrey;
                }
                _entryRowButtons.Add(sb);
                _entryRowIds.Add(entry.Id);
            }

            if (_entryListScroll != null)
                _entryListScroll.verticalNormalizedPosition = 1f;

            if (matches.Count == 0)
            {
                _detailBodyObj.SetActive(false);
                _emptyStateObj.SetActive(true);
                _detailBadgeText.text = "No Matches";
                if (_detailFlagBadgeObj != null) _detailFlagBadgeObj.SetActive(false);
                UpdateBackButtonState();
            }
            else if (!IsEntryInCurrentRows(_selectedEntryId))
            {
                ShowEntry(matches[0].Id, pushHistory: false);
                RefreshEntryRowStyles();
            }
            else
            {
                ShowEntry(_selectedEntryId, pushHistory: false);
            }

            ApplyFontScale();
        }

        private bool IsEntryInCurrentRows(string entryId)
        {
            if (string.IsNullOrEmpty(entryId)) return false;
            for (int i = 0; i < _entryRowIds.Count; i++)
            {
                if (_entryRowIds[i] == entryId) return true;
            }
            return false;
        }

        private void RefreshEntryRowStyles()
        {
            CampaignState state = ResolveState();
            for (int i = 0; i < _entryRowButtons.Count; i++)
            {
                bool active = _entryRowIds[i] == _selectedEntryId;
                BloodlinesUIHelper.SetButtonActiveStyle(_entryRowButtons[i], _white, active);
                GlossaryEntry e = GlossaryCatalog.GetById(_entryRowIds[i]);
                bool disabled = e != null && GlossaryCatalog.IsFeatureFlagDisabled(state, e.FeatureFlagTag);
                if (_entryRowButtons[i].label != null)
                {
                    _entryRowButtons[i].label.color = active
                        ? Color.white
                        : (disabled ? BloodlinesUIHelper.MutedGrey : BloodlinesUIHelper.MainWhite);
                }
            }
        }

        private void ShowEntry(string entryId, bool pushHistory)
        {
            GlossaryEntry entry = GlossaryCatalog.GetById(entryId);
            if (entry == null) return;

            if (pushHistory && !string.IsNullOrEmpty(_selectedEntryId) && _selectedEntryId != entryId)
            {
                _history.Add(_selectedEntryId);
                if (_history.Count > 24) _history.RemoveAt(0);
            }
            _selectedEntryId = entry.Id;

            if (_emptyStateObj != null) _emptyStateObj.SetActive(false);
            if (_detailBodyObj != null) _detailBodyObj.SetActive(true);

            _detailTitleText.text = entry.Title;
            _detailBadgeText.text = GlossaryCatalog.GetCategoryLabel(entry.Category);
            _detailSummaryText.text = entry.Summary;

            bool flagDisabled = GlossaryCatalog.IsFeatureFlagDisabled(ResolveState(), entry.FeatureFlagTag);
            if (_detailFlagBadgeObj != null)
            {
                _detailFlagBadgeObj.SetActive(flagDisabled);
                if (flagDisabled && _detailFlagBadgeText != null)
                {
                    string flagName = GlossaryCatalog.GetFeatureFlagLabel(entry.FeatureFlagTag);
                    _detailFlagBadgeText.text = string.IsNullOrEmpty(flagName)
                        ? "[Disabled in Current Options]"
                        : $"[Disabled in Current Options: {flagName}]";
                }
            }

            _detailHowText.text = FormatBullets(entry.HowItWorks, "•  ");
            _detailTipsText.text = FormatBullets(entry.Tips, "▸  ");
            RebuildRelatedChips(entry.RelatedIds);
            UpdateBackButtonState();

            if (_detailScroll != null)
                _detailScroll.verticalNormalizedPosition = 1f;

            LayoutRebuilder.ForceRebuildLayoutImmediate(_detailContent);
            ApplyFontScale();
        }

        private void RebuildRelatedChips(string[] relatedIds)
        {
            for (int i = 0; i < _relatedChipObjects.Count; i++)
            {
                if (_relatedChipObjects[i] != null) Destroy(_relatedChipObjects[i]);
            }
            _relatedChipObjects.Clear();

            if (relatedIds == null || relatedIds.Length == 0)
            {
                _relatedSectionObj.SetActive(false);
                return;
            }

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            int added = 0;
            for (int i = 0; i < relatedIds.Length; i++)
            {
                GlossaryEntry rel = GlossaryCatalog.GetById(relatedIds[i]);
                if (rel == null) continue;
                string targetId = rel.Id;
                StyledButton chip = BloodlinesUIHelper.CreateButton(
                    _relatedGridRt, "Rel_" + targetId, "→  " + rel.Title, 14, _bodyFont, b1, _white, false,
                    new Vector2(0f, 1f), new Vector2(0f, 1f), Vector2.zero, new Vector2(280f, 38f),
                    () => SelectEntry(targetId));

                if (chip.button != null)
                    _relatedChipObjects.Add(chip.button.gameObject);
                if (chip.label != null)
                {
                    chip.label.resizeTextForBestFit = true;
                    chip.label.resizeTextMinSize = 10;
                    chip.label.resizeTextMaxSize = 14;
                }
                added++;
            }

            _relatedSectionObj.SetActive(added > 0);
        }

        private void UpdateBackButtonState()
        {
            if (_backBtn.button != null)
                _backBtn.button.interactable = _history.Count > 0;
            if (_backBtn.label != null)
                _backBtn.label.color = _history.Count > 0 ? BloodlinesUIHelper.MainWhite : BloodlinesUIHelper.MutedGrey;
        }

        private static string FormatBullets(string[] items, string prefix)
        {
            if (items == null || items.Length == 0) return string.Empty;
            var sb = new System.Text.StringBuilder(256);
            for (int i = 0; i < items.Length; i++)
            {
                if (i > 0) sb.Append('\n').Append('\n');
                sb.Append(prefix).Append(items[i]);
            }
            return sb.ToString();
        }
    }
}
