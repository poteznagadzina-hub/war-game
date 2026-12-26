using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using WarGame.Campaign;

namespace WarGame
{
    /// <summary>
    /// Searchable '?' Glossary reference modal displaying core WarGame terms
    /// with live case-insensitive search, category filter pills, and scrollable entries.
    /// </summary>
    public class GlossaryModalUI : MonoBehaviour
    {
        private BloodlinesUITheme _theme;
        private Font _displayFont;
        private Font _bodyFont;
        private Sprite _white;

        private GameObject _modalRoot;
        private RectTransform _cardRt;
        private InputField _searchInput;
        private RectTransform _listContent;
        private Text _countText;
        private readonly Dictionary<GlossaryCategory, StyledButton> _categoryButtons = new Dictionary<GlossaryCategory, StyledButton>();
        private GlossaryCategory _activeCategory = GlossaryCategory.All;

        public bool IsOpen => _modalRoot != null && _modalRoot.activeSelf;

        public bool IsSearchFocused =>
            _searchInput != null && _searchInput.isFocused;

        private void OnDestroy()
        {
            GameSettingsStore.OnSettingsChanged -= HandleSettingsChanged;
        }

        public void Initialize(Transform canvasRoot, BloodlinesUITheme theme)
        {
            _theme = theme;
            Font fallback = ProceduralArt.GetGameFont();
            _displayFont = theme != null && theme.displayFont != null ? theme.displayFont : fallback;
            _bodyFont = theme != null && theme.bodyFont != null ? theme.bodyFont : fallback;
            _white = ProceduralArt.GetWhitePixel();

            BuildUI(canvasRoot);
            GameSettingsStore.OnSettingsChanged -= HandleSettingsChanged;
            GameSettingsStore.OnSettingsChanged += HandleSettingsChanged;
            _modalRoot.SetActive(false);
        }

        public void Toggle()
        {
            if (IsOpen) Close();
            else Open();
        }

        public void Open(string initialQuery = null)
        {
            if (_modalRoot == null) return;
            _modalRoot.SetActive(true);
            _modalRoot.transform.SetAsLastSibling();
            if (initialQuery != null && _searchInput != null)
                _searchInput.text = initialQuery;

            FitCardToViewport();
            RefreshList();

            if (_searchInput != null && EventSystem.current != null)
            {
                EventSystem.current.SetSelectedGameObject(_searchInput.gameObject);
                _searchInput.ActivateInputField();
            }
        }

        public void Close()
        {
            if (_searchInput != null && _searchInput.isFocused && EventSystem.current != null)
            {
                EventSystem.current.SetSelectedGameObject(null);
            }
            if (_modalRoot != null)
                _modalRoot.SetActive(false);
        }

        private void HandleSettingsChanged(GameSettingsData _)
        {
            if (IsOpen)
            {
                FitCardToViewport();
                RefreshList();
            }
        }

        private void FitCardToViewport()
        {
            if (_cardRt == null || _modalRoot == null) return;
            RectTransform parentRt = _modalRoot.transform as RectTransform;
            float pw = parentRt != null && parentRt.rect.width > 100f ? parentRt.rect.width : 1280f;
            float ph = parentRt != null && parentRt.rect.height > 100f ? parentRt.rect.height : 720f;
            float w = Mathf.Min(900f, pw - 40f);
            float h = Mathf.Min(600f, ph - 40f);
            _cardRt.offsetMin = new Vector2(-w * 0.5f, -h * 0.5f);
            _cardRt.offsetMax = new Vector2(w * 0.5f, h * 0.5f);
        }

        private void BuildUI(Transform canvasRoot)
        {
            _modalRoot = new GameObject("GlossaryModalRoot");
            _modalRoot.transform.SetParent(canvasRoot, false);
            RectTransform full = _modalRoot.AddComponent<RectTransform>();
            full.anchorMin = Vector2.zero;
            full.anchorMax = Vector2.one;
            full.offsetMin = Vector2.zero;
            full.offsetMax = Vector2.zero;

            Image dim = _modalRoot.AddComponent<Image>();
            dim.sprite = _white;
            dim.color = new Color(0.03f, 0.03f, 0.03f, 0.72f);

            _cardRt = BloodlinesUIHelper.CreatePanel(_modalRoot.transform, "GlossaryCard", _theme, _white,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(-450f, -300f), new Vector2(450f, 300f), useMainMenuFrame: true, redOutline: true);

            Text header = BloodlinesUIHelper.CreateText(_cardRt, "Header", "Field Glossary & Reference", 28,
                TextAnchor.MiddleCenter, BloodlinesUIHelper.RedHover,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(20f, -58f), new Vector2(-56f, -10f),
                _displayFont, FontStyle.Normal);
            FontSizeScaler.Attach(header, 28, protectOverflow: true);

            BloodlinesUIHelper.CreateCloseButton(_cardRt, _theme, _white, Close);

            // Search input
            _searchInput = BloodlinesUIHelper.CreateInputField(_cardRt, "GlossarySearchInput", _theme, _white, _bodyFont,
                "Search terms or keywords (e.g. shroud, uncia, cap)...", 14,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(24f, -104f), new Vector2(-140f, -66f));
            _searchInput.characterLimit = 64;
            FontSizeScaler.Attach(_searchInput.textComponent, 14, protectOverflow: false);
            if (_searchInput.placeholder is Text phTxt)
                FontSizeScaler.Attach(phTxt, 14, protectOverflow: false);
            _searchInput.onValueChanged.AddListener(_ => RefreshList());

            _countText = BloodlinesUIHelper.CreateText(_cardRt, "CountText", "", 12, TextAnchor.MiddleRight,
                BloodlinesUIHelper.GoldAccent,
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-132f, -104f), new Vector2(-24f, -66f),
                _bodyFont, FontStyle.Bold);
            FontSizeScaler.Attach(_countText, 12, protectOverflow: true);

            // Category filter pill row
            GameObject pillRow = new GameObject("CategoryPills");
            pillRow.transform.SetParent(_cardRt, false);
            RectTransform prRt = pillRow.AddComponent<RectTransform>();
            prRt.anchorMin = new Vector2(0f, 1f);
            prRt.anchorMax = new Vector2(1f, 1f);
            prRt.offsetMin = new Vector2(24f, -144f);
            prRt.offsetMax = new Vector2(-24f, -110f);

            HorizontalLayoutGroup hlg = pillRow.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 6f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;

            _categoryButtons.Clear();
            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            GlossaryCategory[] cats =
            {
                GlossaryCategory.All,
                GlossaryCategory.Warfare,
                GlossaryCategory.Economy,
                GlossaryCategory.Dynasty,
                GlossaryCategory.Intel
            };
            for (int i = 0; i < cats.Length; i++)
            {
                GlossaryCategory cat = cats[i];
                StyledButton sb = BloodlinesUIHelper.CreateButton(prRt, $"Cat_{cat}", GlossaryCatalog.GetCategoryLabel(cat),
                    13, _bodyFont, b1, _white, cat == GlossaryCategory.All,
                    Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                    () => SelectCategory(cat));
                if (sb.label != null) FontSizeScaler.Attach(sb.label, 13, protectOverflow: true);
                _categoryButtons[cat] = sb;
            }

            // Scrollable glossary entries
            BloodlinesUIHelper.CreateScrollView(_cardRt, "GlossaryScroll", 6f,
                new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(24f, 18f), new Vector2(-24f, -152f),
                out _listContent);
        }

        private void SelectCategory(GlossaryCategory cat)
        {
            _activeCategory = cat;
            foreach (var kvp in _categoryButtons)
            {
                BloodlinesUIHelper.SetButtonActiveStyle(kvp.Value, _white, kvp.Key == _activeCategory);
            }
            RefreshList();
        }

        private void RefreshList()
        {
            if (_listContent == null) return;
            for (int i = _listContent.childCount - 1; i >= 0; i--)
                Destroy(_listContent.GetChild(i).gameObject);

            string query = _searchInput != null ? _searchInput.text : string.Empty;
            List<GlossaryEntry> matches = GlossaryCatalog.Filter(query, _activeCategory);

            if (_countText != null)
                _countText.text = $"{matches.Count} / {GlossaryCatalog.All.Count} terms";

            if (matches.Count == 0)
            {
                GameObject emptyGo = new GameObject("NoResults");
                emptyGo.transform.SetParent(_listContent, false);
                LayoutElement le = emptyGo.AddComponent<LayoutElement>();
                le.preferredHeight = 64f;
                Text t = BloodlinesUIHelper.CreateText(emptyGo.transform, "Msg",
                    "No glossary entries match your search.", 14, TextAnchor.MiddleCenter, BloodlinesUIHelper.MutedGrey,
                    Vector2.zero, Vector2.one, new Vector2(12f, 4f), new Vector2(-12f, -4f), _bodyFont, FontStyle.Italic);
                FontSizeScaler.Attach(t, 14, protectOverflow: false);
                return;
            }

            float scale = FontSizeScaler.GetMultiplier(GameSettingsStore.Current.fontSizePreset);
            for (int i = 0; i < matches.Count; i++)
            {
                GlossaryEntry entry = matches[i];
                GameObject row = new GameObject($"GlossaryRow_{entry.id}");
                row.transform.SetParent(_listContent, false);
                Image bg = row.AddComponent<Image>();
                bg.sprite = _white;
                bg.color = (i % 2 == 0) ? new Color(0.11f, 0.10f, 0.10f, 0.90f) : new Color(0.08f, 0.08f, 0.08f, 0.78f);

                VerticalLayoutGroup vlg = row.AddComponent<VerticalLayoutGroup>();
                vlg.padding = new RectOffset(14, 14, 8, 8);
                vlg.spacing = 3f;
                vlg.childControlWidth = true;
                vlg.childControlHeight = true;
                vlg.childForceExpandWidth = true;
                vlg.childForceExpandHeight = false;

                LayoutElement rowLe = row.AddComponent<LayoutElement>();
                rowLe.minHeight = 52f * scale;

                string catHex = GetCategoryHex(entry.category);
                Text titleTxt = BloodlinesUIHelper.CreateText(row.transform, "Title",
                    $"<b>{entry.title}</b>   <color={catHex}>[{GlossaryCatalog.GetCategoryLabel(entry.category)}]</color>",
                    14, TextAnchor.MiddleLeft, BloodlinesUIHelper.GoldAccent,
                    Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, _bodyFont, FontStyle.Normal);
                titleTxt.verticalOverflow = VerticalWrapMode.Overflow;
                titleTxt.raycastTarget = false;
                FontSizeScaler.Attach(titleTxt, 14, protectOverflow: false);

                Text bodyTxt = BloodlinesUIHelper.CreateText(row.transform, "Body",
                    entry.body, 12, TextAnchor.UpperLeft, BloodlinesUIHelper.MainWhite,
                    Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, _bodyFont, FontStyle.Normal);
                bodyTxt.verticalOverflow = VerticalWrapMode.Overflow;
                bodyTxt.raycastTarget = false;
                FontSizeScaler.Attach(bodyTxt, 12, protectOverflow: false);
            }

            LayoutRebuilder.ForceRebuildLayoutImmediate(_listContent);
        }

        private static string GetCategoryHex(GlossaryCategory cat)
        {
            switch (cat)
            {
                case GlossaryCategory.Warfare: return "#F07058";
                case GlossaryCategory.Economy: return "#E8C257";
                case GlossaryCategory.Dynasty: return "#D496F2";
                case GlossaryCategory.Intel: return "#7EC4F2";
                default: return "#B0B0B0";
            }
        }
    }
}
