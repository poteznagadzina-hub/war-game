using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace WarGame.Campaign
{
    /// <summary>
    /// Keyboard-first Spotlight Quick-Search modal triggered strictly by Ctrl+F or '/'
    /// (zero extra top-bar HUD clutter). Searches Fiefs, Kingdoms, Goods (with strictly
    /// perceived Buy/Sell arbitrage and "Stale: Xd" badges), Nobles, and player Warhosts.
    /// </summary>
    public class QuickSearchOverlayUI : MonoBehaviour
    {
        public static QuickSearchOverlayUI Instance { get; private set; }
        public static bool IsOpen => Instance != null && Instance._rootObj != null && Instance._rootObj.activeSelf;
        public static int LastEscHandledFrame { get; private set; } = -1;

        private CampaignManager _manager;
        private BloodlinesUITheme _theme;
        private Font _displayFont;
        private Font _bodyFont;
        private Sprite _white;

        private GameObject _rootObj;
        private InputField _searchInput;
        private ScrollRect _scrollRect;
        private RectTransform _resultsContent;
        private Text _hintText;
        private Text _emptyText;

        private readonly List<QuickSearchResult> _results = new List<QuickSearchResult>();
        private readonly List<Image> _rowBackgrounds = new List<Image>();
        private readonly List<RectTransform> _rowRects = new List<RectTransform>();
        private int _selectedIndex = -1;
        private bool _needsFocus;
        private bool _clearTriggerSlash;

        private static readonly Color RowNormal = new Color(0.11f, 0.10f, 0.10f, 0.94f);
        private static readonly Color RowSubNormal = new Color(0.085f, 0.085f, 0.09f, 0.94f);
        private static readonly Color RowSelected = new Color(0.42f, 0.11f, 0.08f, 0.96f);
        private static readonly Color RowPlaceholder = new Color(0.08f, 0.08f, 0.08f, 0.72f);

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
            if (Instance == this)
                Instance = null;
        }

        public void Initialize(Transform canvasRoot, BloodlinesUITheme theme, CampaignManager manager)
        {
            _manager = manager;
            _theme = theme;
            Font fallback = ProceduralArt.GetGameFont();
            _displayFont = theme != null && theme.displayFont != null ? theme.displayFont : fallback;
            _bodyFont = theme != null && theme.bodyFont != null ? theme.bodyFont : fallback;
            _white = ProceduralArt.GetWhitePixel();

            BuildUI(canvasRoot);
            _rootObj.SetActive(false);
        }

        public void Open(bool triggeredBySlash = false)
        {
            if (_rootObj == null || _manager == null || _manager.State == null) return;

            _rootObj.SetActive(true);
            _rootObj.transform.SetAsLastSibling();

            if (_searchInput != null)
            {
                _searchInput.SetTextWithoutNotify(string.Empty);
            }

            RefreshResults(string.Empty);
            _needsFocus = true;
            _clearTriggerSlash = triggeredBySlash;
        }

        public void Close()
        {
            if (_rootObj == null || !_rootObj.activeSelf) return;
            ClearSelectedInputIfOwned();
            _rootObj.SetActive(false);
            _needsFocus = false;
            _clearTriggerSlash = false;
        }

        private void Update()
        {
            if (_rootObj == null || !_rootObj.activeSelf) return;

            if (_needsFocus && _searchInput != null)
            {
                _needsFocus = false;
                if (EventSystem.current != null)
                    EventSystem.current.SetSelectedGameObject(_searchInput.gameObject);
                _searchInput.ActivateInputField();
                _searchInput.Select();
                if (_clearTriggerSlash)
                {
                    _clearTriggerSlash = false;
                    if (_searchInput.text == "/")
                        _searchInput.SetTextWithoutNotify(string.Empty);
                }
            }

            if (Input.GetKeyDown(KeyCode.Escape))
            {
                LastEscHandledFrame = Time.frameCount;
                Close();
                return;
            }

            if (Input.GetKeyDown(KeyCode.DownArrow))
            {
                MoveSelection(1);
            }
            else if (Input.GetKeyDown(KeyCode.UpArrow))
            {
                MoveSelection(-1);
            }
            else if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
            {
                ExecuteSelected();
            }
        }

        private void BuildUI(Transform canvasRoot)
        {
            _rootObj = new GameObject("QuickSearchOverlayRoot");
            _rootObj.transform.SetParent(canvasRoot, false);
            RectTransform full = _rootObj.AddComponent<RectTransform>();
            full.anchorMin = Vector2.zero;
            full.anchorMax = Vector2.one;
            full.offsetMin = Vector2.zero;
            full.offsetMax = Vector2.zero;

            // Clicking outside card closes cleanly
            Image dim = _rootObj.AddComponent<Image>();
            dim.sprite = _white;
            dim.color = new Color(0.02f, 0.02f, 0.02f, 0.58f);
            dim.raycastTarget = true;
            Button backdropBtn = _rootObj.AddComponent<Button>();
            backdropBtn.targetGraphic = dim;
            backdropBtn.transition = Selectable.Transition.None;
            backdropBtn.onClick.AddListener(Close);

            // Centered-upper Spotlight card (840x540 — clean fit at 1280x720 even at XL 130%)
            RectTransform card = BloodlinesUIHelper.CreatePanel(_rootObj.transform, "QuickSearchCard", _theme, _white,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(-420f, -240f), new Vector2(420f, 300f), useMainMenuFrame: true, redOutline: true);

            // Stop backdrop clicks when clicking inside card
            Image cardImg = card.GetComponent<Image>();
            if (cardImg != null) cardImg.raycastTarget = true;

            Text hdr = BloodlinesUIHelper.CreateText(card, "Header", "Quick Search  <color=#9E9E9E><size=14>(Ctrl+F / /)</size></color>",
                22, TextAnchor.MiddleLeft, BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(22f, -46f), new Vector2(-58f, -10f),
                _displayFont, FontStyle.Normal, protectOverflow: true);
            FontSizeScaler.Attach(hdr, 22, true);

            BloodlinesUIHelper.CreateCloseButton(card, _theme, _white, Close);

            _searchInput = BloodlinesUIHelper.CreateInputField(card, "SearchInput", _theme, _white, _bodyFont,
                "Search fiefs, kingdoms, goods, nobles, warhost...", 16,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(20f, -96f), new Vector2(-20f, -50f));
            _searchInput.characterLimit = 64;
            if (_searchInput.textComponent != null)
                FontSizeScaler.Attach(_searchInput.textComponent, 16, true);
            if (_searchInput.placeholder is Text phText)
                FontSizeScaler.Attach(phText, 16, true);
            _searchInput.onValueChanged.AddListener(OnQueryChanged);

            _scrollRect = BloodlinesUIHelper.CreateScrollView(card, "ResultsScroll", 4f,
                new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(20f, 40f), new Vector2(-20f, -106f),
                out _resultsContent);

            _emptyText = BloodlinesUIHelper.CreateText(card, "EmptyLbl", "No matching results.", 15,
                TextAnchor.MiddleCenter, BloodlinesUIHelper.MutedGrey,
                new Vector2(0.1f, 0.35f), new Vector2(0.9f, 0.6f), Vector2.zero, Vector2.zero,
                _bodyFont, FontStyle.Italic, protectOverflow: true);
            _emptyText.gameObject.SetActive(false);

            _hintText = BloodlinesUIHelper.CreateText(card, "HintStrip",
                "↑ / ↓ Navigate   •   Enter Jump   •   Esc Close   •   Markets reflect scouted intel only",
                12, TextAnchor.MiddleCenter, BloodlinesUIHelper.MutedGrey,
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(20f, 8f), new Vector2(-20f, 34f),
                _bodyFont, FontStyle.Normal, protectOverflow: true);
            FontSizeScaler.Attach(_hintText, 12, true);
        }

        private void OnQueryChanged(string rawQuery)
        {
            RefreshResults(rawQuery);
        }

        private void RefreshResults(string rawQuery)
        {
            ClearChildren(_resultsContent);
            _results.Clear();
            _rowBackgrounds.Clear();
            _rowRects.Clear();
            _selectedIndex = -1;

            if (_manager == null || _manager.State == null)
            {
                if (_emptyText != null) _emptyText.gameObject.SetActive(true);
                return;
            }

            List<QuickSearchResult> matches = CampaignQuickSearch.Search(
                _manager.State,
                _manager.World,
                rawQuery,
                CampaignQuickSearch.DefaultMaxResults);

            _results.AddRange(matches);

            if (_emptyText != null)
                _emptyText.gameObject.SetActive(_results.Count == 0);

            for (int i = 0; i < _results.Count; i++)
            {
                QuickSearchResult item = _results[i];
                BuildResultRow(i, item);
            }

            // Auto-select first selectable row
            for (int i = 0; i < _results.Count; i++)
            {
                if (_results[i].IsSelectable)
                {
                    _selectedIndex = i;
                    break;
                }
            }
            UpdateSelectionVisuals();

            if (_scrollRect != null)
                _scrollRect.verticalNormalizedPosition = 1f;
        }

        private void BuildResultRow(int index, QuickSearchResult item)
        {
            GameObject row = new GameObject($"SearchRow_{index}");
            row.transform.SetParent(_resultsContent, false);
            RectTransform rowRt = row.AddComponent<RectTransform>();
            LayoutElement le = row.AddComponent<LayoutElement>();
            le.preferredHeight = item.isSubRow ? 40f : 48f;
            le.minHeight = item.isSubRow ? 36f : 44f;

            Image bg = row.AddComponent<Image>();
            bg.sprite = _white;
            bg.color = item.isPlaceholderRow ? RowPlaceholder : (item.isSubRow ? RowSubNormal : RowNormal);
            _rowBackgrounds.Add(bg);
            _rowRects.Add(rowRt);

            if (item.IsSelectable)
            {
                Button btn = row.AddComponent<Button>();
                btn.targetGraphic = bg;
                btn.transition = Selectable.Transition.None;
                int capturedIdx = index;
                btn.onClick.AddListener(() =>
                {
                    _selectedIndex = capturedIdx;
                    UpdateSelectionVisuals();
                    ExecuteSelected();
                });
                row.AddComponent<UIButtonSound>();
            }

            float leftPad = item.isSubRow ? 34f : 12f;
            string tagColor = GetTagColorHex(item);
            string tagText = $"<color={tagColor}><b>{item.categoryTag}</b></color>";
            Text tagLbl = BloodlinesUIHelper.CreateText(row.transform, "Tag", tagText, item.isSubRow ? 12 : 13,
                TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(leftPad, 2f), new Vector2(leftPad + 88f, -2f),
                _bodyFont, FontStyle.Bold, protectOverflow: true);
            FontSizeScaler.Attach(tagLbl, item.isSubRow ? 12 : 13, true);

            float rightReserve = !string.IsNullOrEmpty(item.ageBadge) ? -112f : -12f;
            string titleColor = item.isPlaceholderRow ? "#9A9A9A" : "#EFECE6";
            string mainLine = item.isSubRow
                ? $"<color={titleColor}>{item.title}</color>  <color=#E8C257><b>{item.subtitle}</b></color>"
                : $"<color={titleColor}><b>{item.title}</b></color>\n<size=12><color=#B4AFA4>{item.subtitle}</color></size>";

            Text mainLbl = BloodlinesUIHelper.CreateText(row.transform, "Label", mainLine, item.isSubRow ? 13 : 14,
                TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(leftPad + 92f, 2f), new Vector2(rightReserve, -2f),
                _bodyFont, FontStyle.Normal, protectOverflow: true);
            FontSizeScaler.Attach(mainLbl, item.isSubRow ? 13 : 14, true);

            if (!string.IsNullOrEmpty(item.ageBadge))
            {
                Text ageLbl = BloodlinesUIHelper.CreateText(row.transform, "AgeBadge", item.ageBadge, 11,
                    TextAnchor.MiddleCenter, BloodlinesUIHelper.GoldAccent,
                    new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-104f, -13f), new Vector2(-10f, 13f),
                    _bodyFont, FontStyle.Bold, protectOverflow: true);
                FontSizeScaler.Attach(ageLbl, 11, true);
            }
        }

        private void MoveSelection(int delta)
        {
            if (_results.Count == 0) return;

            int start = _selectedIndex;
            int idx = _selectedIndex;
            for (int step = 0; step < _results.Count; step++)
            {
                idx += delta;
                if (idx < 0) idx = _results.Count - 1;
                if (idx >= _results.Count) idx = 0;
                if (_results[idx].IsSelectable)
                {
                    _selectedIndex = idx;
                    break;
                }
                if (idx == start) break;
            }

            UpdateSelectionVisuals();
            ScrollSelectedIntoView();
        }

        private void UpdateSelectionVisuals()
        {
            for (int i = 0; i < _rowBackgrounds.Count && i < _results.Count; i++)
            {
                Image bg = _rowBackgrounds[i];
                if (bg == null) continue;
                if (i == _selectedIndex && _results[i].IsSelectable)
                    bg.color = RowSelected;
                else if (_results[i].isPlaceholderRow)
                    bg.color = RowPlaceholder;
                else
                    bg.color = _results[i].isSubRow ? RowSubNormal : RowNormal;
            }
        }

        private void ScrollSelectedIntoView()
        {
            if (_scrollRect == null || _resultsContent == null || _selectedIndex < 0 || _selectedIndex >= _rowRects.Count)
                return;

            Canvas.ForceUpdateCanvases();
            RectTransform vp = _scrollRect.viewport;
            RectTransform row = _rowRects[_selectedIndex];
            if (vp == null || row == null) return;

            float contentH = _resultsContent.rect.height;
            float viewH = vp.rect.height;
            if (contentH <= viewH)
            {
                _scrollRect.verticalNormalizedPosition = 1f;
                return;
            }

            float rowTop = -row.anchoredPosition.y;
            float rowBottom = rowTop + row.rect.height;
            float currentTop = (1f - _scrollRect.verticalNormalizedPosition) * (contentH - viewH);
            float currentBottom = currentTop + viewH;

            if (rowTop < currentTop)
                _scrollRect.verticalNormalizedPosition = Mathf.Clamp01(1f - rowTop / (contentH - viewH));
            else if (rowBottom > currentBottom)
                _scrollRect.verticalNormalizedPosition = Mathf.Clamp01(1f - (rowBottom - viewH) / (contentH - viewH));
        }

        private void ExecuteSelected()
        {
            if (_selectedIndex < 0 || _selectedIndex >= _results.Count) return;
            QuickSearchResult item = _results[_selectedIndex];
            if (!item.IsSelectable || item.route == null) return;

            CampaignActionRoute route = item.route;
            Close();

            if (_manager != null && _manager.ActionRouter != null)
                _manager.ActionRouter.Dispatch(route);
            else
                CampaignActionRouter.Execute(route);
        }

        private static string GetTagColorHex(QuickSearchResult item)
        {
            if (item.isBuyRow) return "#6EDB96";
            if (item.isSellRow) return "#F2B84B";
            if (item.isPlaceholderRow) return "#888888";

            switch (item.category)
            {
                case QuickSearchCategory.Fief: return "#E8C257";
                case QuickSearchCategory.Kingdom: return "#7EC4F2";
                case QuickSearchCategory.Good: return "#75DF9E";
                case QuickSearchCategory.Noble: return "#D496F2";
                case QuickSearchCategory.Army: return "#F07058";
                default: return "#D2D2D2";
            }
        }

        private void ClearSelectedInputIfOwned()
        {
            if (EventSystem.current == null || _rootObj == null) return;
            GameObject sel = EventSystem.current.currentSelectedGameObject;
            if (sel != null && sel.transform.IsChildOf(_rootObj.transform))
                EventSystem.current.SetSelectedGameObject(null);
        }

        private static void ClearChildren(Transform parent)
        {
            if (parent == null) return;
            for (int i = parent.childCount - 1; i >= 0; i--)
                Destroy(parent.GetChild(i).gameObject);
        }
    }
}
