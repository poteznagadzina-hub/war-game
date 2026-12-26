using System;
using UnityEngine;
using UnityEngine.UI;

namespace WarGame.Campaign
{
    /// <summary>
    /// Minimalist Bloodlines decision modal for Multi-Generational Grand Storyline beats
    /// (Era 1-4, Passing the Torch succession handoffs, recurring echoes, and endings).
    /// Card size 820x540 with full internal ScrollRect fits cleanly at 1280x720 even at XL (130%) font scale.
    /// </summary>
    public class GrandStoryEventModalUI : MonoBehaviour
    {
        private BloodlinesUITheme _theme;
        private CampaignManager _manager;
        private Font _displayFont;
        private Font _bodyFont;
        private Sprite _white;

        private GameObject _root;
        private RectTransform _contentRt;
        private ScrollRect _scrollRect;
        private Text _badgeText;
        private Text _titleText;
        private Text _threadText;
        private Text _bodyText;
        private RectTransform _choicesRoot;
        private StyledButton _focusMapBtn;
        private StyledButton _deferBtn;

        private GrandStoryEvent _activeEvent;
        private bool _isOpen;

        public bool IsOpen => _isOpen && _root != null && _root.activeSelf;
        public GrandStoryEvent ActiveEvent => _activeEvent;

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

        public void Open(GrandStoryEvent ev)
        {
            if (_root == null || ev == null) return;
            _activeEvent = ev;
            _isOpen = true;
            _root.SetActive(true);
            _root.transform.SetAsLastSibling();
            Populate(ev);
        }

        public void Close()
        {
            _isOpen = false;
            _activeEvent = null;
            if (_root != null) _root.SetActive(false);
        }

        private void BuildUI(Transform canvasRoot)
        {
            _root = new GameObject("GrandStoryEventModalRoot");
            _root.transform.SetParent(canvasRoot, false);
            RectTransform full = _root.AddComponent<RectTransform>();
            full.anchorMin = Vector2.zero;
            full.anchorMax = Vector2.one;
            full.offsetMin = Vector2.zero;
            full.offsetMax = Vector2.zero;

            Image dim = _root.AddComponent<Image>();
            dim.sprite = _white;
            dim.color = new Color(0.02f, 0.015f, 0.015f, 0.80f);

            // 820x540 card fits comfortably inside 1280x720 with margin at XL (130%) font scale
            RectTransform card = BloodlinesUIHelper.CreatePanel(_root.transform, "GrandStoryCard", _theme, _white,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(-410f, -270f), new Vector2(410f, 270f), useMainMenuFrame: true, redOutline: true);

            _badgeText = BloodlinesUIHelper.CreateText(card, "Badge", "DISPATCH", 12, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(24f, -34f), new Vector2(-64f, -12f),
                _bodyFont, FontStyle.Bold);
            FontSizeScaler.Attach(_badgeText, 12, protectOverflow: true);

            _titleText = BloodlinesUIHelper.CreateText(card, "Title", "", 28, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.RedHover,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(24f, -74f), new Vector2(-64f, -32f),
                _displayFont, FontStyle.Normal);
            FontSizeScaler.Attach(_titleText, 28, protectOverflow: true);

            BloodlinesUIHelper.CreateCloseButton(card, _theme, _white, Close);

            // Scrollable body containing prose, inherited thread note, and stacked choice buttons
            RectTransform bodyFrame = BloodlinesUIHelper.CreatePanel(card, "StoryBodyFrame", _theme, _white,
                new Vector2(0f, 0f), new Vector2(1f, 1f),
                new Vector2(22f, 66f), new Vector2(-22f, -82f), useMainMenuFrame: false, redOutline: false);

            _scrollRect = BloodlinesUIHelper.CreateScrollView(bodyFrame, "StoryScroll", 10f,
                Vector2.zero, Vector2.one, new Vector2(12f, 10f), new Vector2(-12f, -10f),
                out _contentRt);

            VerticalLayoutGroup vlg = _contentRt.GetComponent<VerticalLayoutGroup>();
            if (vlg != null)
            {
                vlg.padding = new RectOffset(8, 8, 8, 12);
                vlg.spacing = 10f;
                vlg.childControlWidth = true;
                vlg.childControlHeight = true;
                vlg.childForceExpandWidth = true;
                vlg.childForceExpandHeight = false;
            }

            _threadText = CreateAutoText(_contentRt, "ThreadNote", 13, BloodlinesUIHelper.GoldAccent, FontStyle.Italic);
            _bodyText = CreateAutoText(_contentRt, "BodyProse", 16, BloodlinesUIHelper.MainWhite, FontStyle.Normal);
            _bodyText.lineSpacing = 1.2f;

            // Choices container inside scroll content
            GameObject choicesGo = new GameObject("ChoicesContainer");
            choicesGo.transform.SetParent(_contentRt, false);
            _choicesRoot = choicesGo.AddComponent<RectTransform>();
            VerticalLayoutGroup cvlg = choicesGo.AddComponent<VerticalLayoutGroup>();
            cvlg.spacing = 10f;
            cvlg.padding = new RectOffset(0, 0, 8, 4);
            cvlg.childControlWidth = true;
            cvlg.childControlHeight = true;
            cvlg.childForceExpandWidth = true;
            cvlg.childForceExpandHeight = false;
            ContentSizeFitter csf = choicesGo.AddComponent<ContentSizeFitter>();
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            // Footer buttons
            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            _focusMapBtn = BloodlinesUIHelper.CreateButton(card, "FocusMapBtn", "Show on Map", 14, _bodyFont, b1, _white, false,
                new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(22f, 16f), new Vector2(180f, 54f),
                () =>
                {
                    if (_activeEvent != null && _activeEvent.focusFiefId > 0)
                        _manager?.FocusOnFief(_activeEvent.focusFiefId);
                });
            if (_focusMapBtn.label != null) FontSizeScaler.Attach(_focusMapBtn.label, 14, protectOverflow: true);

            _deferBtn = BloodlinesUIHelper.CreateButton(card, "DeferBtn", "Decide Later", 14, _bodyFont, b1, _white, false,
                new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-180f, 16f), new Vector2(-22f, 54f),
                Close);
            if (_deferBtn.label != null) FontSizeScaler.Attach(_deferBtn.label, 14, protectOverflow: true);
        }

        private void Populate(GrandStoryEvent ev)
        {
            GrandStoryState story = _manager != null && _manager.State != null
                ? GrandStoryStateRegistry.GetOrCreate(_manager.State)
                : null;

            string badge;
            if (ev.kind == GrandStoryEventKind.SuccessionHandoff)
                badge = $"PASSING THE TORCH · GENERATION {(story != null ? story.generationCount : 2)}";
            else if (ev.kind == GrandStoryEventKind.Finale)
                badge = $"FINALE · ERA IV · {GrandStoryEngine.GetStoryTitle(story).ToUpperInvariant()}";
            else if (ev.kind == GrandStoryEventKind.EraBeat)
                badge = ev.era == 1
                    ? "ERA I · URGENT DISPATCH"
                    : $"ERA {ToRoman(ev.era)} · {GrandStoryEngine.GetStoryTitle(story).ToUpperInvariant()}";
            else
                badge = $"ECHO · {GrandStoryEngine.GetStoryTitle(story).ToUpperInvariant()}";

            _badgeText.text = badge;
            _titleText.text = ev.title ?? string.Empty;

            bool hasThread = !string.IsNullOrEmpty(ev.threadNote);
            _threadText.gameObject.SetActive(hasThread);
            _threadText.text = hasThread ? ev.threadNote : string.Empty;

            _bodyText.text = ev.body ?? string.Empty;

            if (_focusMapBtn.button != null)
                _focusMapBtn.button.gameObject.SetActive(ev.focusFiefId > 0);

            ClearChildren(_choicesRoot);
            if (ev.choices != null)
            {
                for (int i = 0; i < ev.choices.Count; i++)
                {
                    GrandStoryChoiceDef ch = ev.choices[i];
                    if (ch == null) continue;
                    BuildChoiceButton(ev.eventId, ch);
                }
            }

            Canvas.ForceUpdateCanvases();
            if (_scrollRect != null) _scrollRect.verticalNormalizedPosition = 1f;
        }

        private void BuildChoiceButton(int eventId, GrandStoryChoiceDef ch)
        {
            int choiceIdx = ch.choiceIndex;
            GameObject btnGo = new GameObject($"Choice_{choiceIdx}");
            btnGo.transform.SetParent(_choicesRoot, false);

            LayoutElement le = btnGo.AddComponent<LayoutElement>();
            le.minHeight = 68f;
            le.preferredHeight = 76f;

            Image bg = btnGo.AddComponent<Image>();
            bg.sprite = _white;
            bg.color = GetChoiceAccentBg(ch.alignmentShift);

            Button btn = btnGo.AddComponent<Button>();
            btn.targetGraphic = bg;
            ColorBlock cb = btn.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = new Color(1.18f, 1.12f, 1.05f, 1f);
            cb.pressedColor = new Color(0.85f, 0.80f, 0.75f, 1f);
            btn.colors = cb;
            btn.onClick.AddListener(() =>
            {
                _manager?.ResolveGrandStoryChoice(eventId, choiceIdx);
            });
            UIButtonSound sfx = btnGo.AddComponent<UIButtonSound>();
            sfx.soundKind = UIButtonSoundKind.Confirm;

            // Left accent bar indicating House alignment path
            GameObject bar = new GameObject("AccentBar");
            bar.transform.SetParent(btnGo.transform, false);
            RectTransform barRt = bar.AddComponent<RectTransform>();
            barRt.anchorMin = new Vector2(0f, 0f);
            barRt.anchorMax = new Vector2(0f, 1f);
            barRt.offsetMin = Vector2.zero;
            barRt.offsetMax = new Vector2(6f, 0f);
            Image barImg = bar.AddComponent<Image>();
            barImg.sprite = _white;
            barImg.color = GetChoiceAccentBar(ch.alignmentShift);
            barImg.raycastTarget = false;

            Text lbl = BloodlinesUIHelper.CreateText(btnGo.transform, "ChoiceLabel", $"<b>{ch.label}</b>", 16,
                TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 0.48f), new Vector2(1f, 1f), new Vector2(18f, 0f), new Vector2(-14f, -4f),
                _bodyFont, FontStyle.Bold);
            lbl.raycastTarget = false;
            FontSizeScaler.Attach(lbl, 16, protectOverflow: true);

            Text prev = BloodlinesUIHelper.CreateText(btnGo.transform, "OutcomePreview", ch.outcomePreview ?? string.Empty, 13,
                TextAnchor.MiddleLeft, BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 0f), new Vector2(1f, 0.50f), new Vector2(18f, 4f), new Vector2(-14f, 0f),
                _bodyFont, FontStyle.Normal);
            prev.raycastTarget = false;
            FontSizeScaler.Attach(prev, 13, protectOverflow: true);
        }

        private Text CreateAutoText(Transform parent, string name, int baseSize, Color color, FontStyle style)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            Text txt = go.AddComponent<Text>();
            txt.font = _bodyFont;
            txt.fontSize = baseSize;
            txt.fontStyle = style;
            txt.color = color;
            txt.alignment = TextAnchor.UpperLeft;
            txt.supportRichText = true;
            txt.horizontalOverflow = HorizontalWrapMode.Wrap;
            txt.verticalOverflow = VerticalWrapMode.Overflow;
            txt.raycastTarget = false;
            FontSizeScaler.Attach(txt, baseSize, protectOverflow: false);
            return txt;
        }

        private static Color GetChoiceAccentBg(HouseAlignment shift)
        {
            switch (shift)
            {
                case HouseAlignment.Defender: return new Color(0.11f, 0.14f, 0.18f, 0.94f);
                case HouseAlignment.Opportunist: return new Color(0.16f, 0.13f, 0.08f, 0.94f);
                case HouseAlignment.Collaborator: return new Color(0.19f, 0.09f, 0.10f, 0.94f);
                default: return new Color(0.13f, 0.12f, 0.12f, 0.92f);
            }
        }

        private static Color GetChoiceAccentBar(HouseAlignment shift)
        {
            switch (shift)
            {
                case HouseAlignment.Defender: return new Color(0.45f, 0.72f, 0.96f, 1f);
                case HouseAlignment.Opportunist: return BloodlinesUIHelper.GoldAccent;
                case HouseAlignment.Collaborator: return BloodlinesUIHelper.RedHover;
                default: return BloodlinesUIHelper.MutedGrey;
            }
        }

        private static string ToRoman(int era)
        {
            switch (era)
            {
                case 1: return "I";
                case 2: return "II";
                case 3: return "III";
                case 4: return "IV";
                default: return era.ToString();
            }
        }

        private static void ClearChildren(Transform parent)
        {
            if (parent == null) return;
            for (int i = parent.childCount - 1; i >= 0; i--)
                Destroy(parent.GetChild(i).gameObject);
        }
    }
}
