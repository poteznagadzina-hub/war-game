using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using WarGame.Campaign;

namespace WarGame
{
    /// <summary>
    /// Global Bloodlines-styled hover tooltip with 0.25s delay, live Shift-to-expand
    /// math-breakdown rows, color-coded modifiers/caps, and dynamic screen-edge clamping.
    /// </summary>
    public class HoverTooltipUI : MonoBehaviour
    {
        public const float HoverDelaySeconds = 0.25f;
        private const float CursorOffsetX = 18f;
        private const float CursorOffsetY = -18f;
        private const float EdgePadding = 10f;
        private const float CompactMinWidth = 260f;
        private const float MaxTooltipWidth = 430f;

        public static HoverTooltipUI Instance { get; private set; }

        private BloodlinesUITheme _theme;
        private Font _bodyFont;
        private Sprite _white;
        private RectTransform _canvasRt;
        private Canvas _canvas;

        private RectTransform _panelRt;
        private GameObject _panelObj;
        private LayoutElement _panelWidthLimit;
        private Text _titleText;
        private Text _finalValueText;
        private Text _badgeText;
        private Text _summaryText;
        private GameObject _dividerObj;
        private GameObject _rowsRootObj;
        private readonly List<RowView> _rowPool = new List<RowView>(12);
        private Text _footerText;

        private TooltipTrigger _activeTrigger;
        private TooltipBreakdown _cachedBreakdown;
        private float _hoverTimer;
        private bool _isVisible;
        private bool _wasShiftHeld;
        private float _lastShiftRefreshTime;

        private struct RowView
        {
            public GameObject go;
            public Text label;
            public Text value;
        }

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

        public void Initialize(Transform canvasRoot, BloodlinesUITheme theme)
        {
            _theme = theme;
            _bodyFont = (theme != null && theme.bodyFont != null) ? theme.bodyFont : ProceduralArt.GetGameFont();
            _white = ProceduralArt.GetWhitePixel();
            _canvasRt = canvasRoot as RectTransform;
            _canvas = canvasRoot != null ? canvasRoot.GetComponentInParent<Canvas>() : null;

            BuildUI(canvasRoot);
            GameSettingsStore.OnSettingsChanged -= HandleSettingsChanged;
            GameSettingsStore.OnSettingsChanged += HandleSettingsChanged;
        }

        public void BeginHover(TooltipTrigger trigger)
        {
            if (trigger == null) return;
            if (_activeTrigger == trigger) return;

            _activeTrigger = trigger;
            _hoverTimer = 0f;
            _isVisible = false;
            _wasShiftHeld = IsShiftHeld();
            if (_panelObj != null) _panelObj.SetActive(false);
        }

        public void EndHover(TooltipTrigger trigger)
        {
            if (trigger != null && _activeTrigger != trigger) return;
            HideImmediate();
        }

        public void HideImmediate()
        {
            _activeTrigger = null;
            _cachedBreakdown = null;
            _hoverTimer = 0f;
            _isVisible = false;
            if (_panelObj != null) _panelObj.SetActive(false);
        }

        private void Update()
        {
            if (_activeTrigger == null || _panelObj == null)
            {
                if (_isVisible) HideImmediate();
                return;
            }

            if (!_activeTrigger.isActiveAndEnabled)
            {
                HideImmediate();
                return;
            }

            if (!_isVisible)
            {
                _hoverTimer += Time.unscaledDeltaTime;
                if (_hoverTimer >= HoverDelaySeconds)
                {
                    _isVisible = true;
                    _wasShiftHeld = IsShiftHeld();
                    _cachedBreakdown = _activeTrigger.Evaluate();
                    RenderBreakdown(_cachedBreakdown, _wasShiftHeld);
                    _panelObj.SetActive(true);
                    _panelRt.SetAsLastSibling();
                    RebuildAndClampPosition();
                }
                return;
            }

            bool shiftHeld = IsShiftHeld();
            if (shiftHeld != _wasShiftHeld || (shiftHeld && Time.unscaledTime - _lastShiftRefreshTime > 0.35f))
            {
                _wasShiftHeld = shiftHeld;
                _lastShiftRefreshTime = Time.unscaledTime;
                _cachedBreakdown = _activeTrigger.Evaluate();
                RenderBreakdown(_cachedBreakdown, shiftHeld);
                RebuildAndClampPosition();
            }
            else
            {
                ClampToCursor();
            }
        }

        private void HandleSettingsChanged(GameSettingsData _)
        {
            if (_isVisible && _cachedBreakdown != null)
            {
                RenderBreakdown(_cachedBreakdown, IsShiftHeld());
                RebuildAndClampPosition();
            }
        }

        private void BuildUI(Transform canvasRoot)
        {
            _panelRt = BloodlinesUIHelper.CreatePanel(canvasRoot, "GlobalHoverTooltip", _theme, _white,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(320f, 90f), useMainMenuFrame: false, redOutline: true);
            _panelObj = _panelRt.gameObject;
            _panelRt.pivot = new Vector2(0f, 1f);

            CanvasGroup cg = _panelObj.AddComponent<CanvasGroup>();
            cg.blocksRaycasts = false;
            cg.interactable = false;

            VerticalLayoutGroup vlg = _panelObj.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(12, 12, 9, 9);
            vlg.spacing = 4f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            ContentSizeFitter csf = _panelObj.AddComponent<ContentSizeFitter>();
            csf.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            _panelWidthLimit = _panelObj.AddComponent<LayoutElement>();
            _panelWidthLimit.minWidth = CompactMinWidth;
            _panelWidthLimit.preferredWidth = 340f;

            // Header row: Title + Final Value
            GameObject hdrGo = CreateLayoutRow(_panelRt, "HeaderRow", HorizontalAlignment.Left, 6f);
            _titleText = CreateScalableText(hdrGo.transform, "Title", "", 13, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.GoldAccent, FontStyle.Bold, 1f);
            _finalValueText = CreateScalableText(hdrGo.transform, "FinalVal", "", 13, TextAnchor.MiddleRight,
                BloodlinesUIHelper.MainWhite, FontStyle.Bold, 0f);
            _badgeText = CreateScalableText(_panelRt, "Badge", "", 10, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.GoldAccent, FontStyle.Bold, 0f);
            _badgeText.gameObject.SetActive(false);

            _summaryText = CreateScalableText(_panelRt, "Summary", "", 11, TextAnchor.UpperLeft,
                BloodlinesUIHelper.MainWhite, FontStyle.Normal, 0f);

            // Divider
            _dividerObj = new GameObject("Divider");
            _dividerObj.transform.SetParent(_panelRt, false);
            LayoutElement divLe = _dividerObj.AddComponent<LayoutElement>();
            divLe.preferredHeight = 1f;
            divLe.minHeight = 1f;
            Image divImg = _dividerObj.AddComponent<Image>();
            divImg.sprite = _white;
            divImg.color = new Color(0.65f, 0.45f, 0.25f, 0.55f);
            divImg.raycastTarget = false;

            // Expandable rows container
            _rowsRootObj = new GameObject("BreakdownRows");
            _rowsRootObj.transform.SetParent(_panelRt, false);
            VerticalLayoutGroup rowsVlg = _rowsRootObj.AddComponent<VerticalLayoutGroup>();
            rowsVlg.spacing = 2f;
            rowsVlg.childControlWidth = true;
            rowsVlg.childControlHeight = true;
            rowsVlg.childForceExpandWidth = true;
            rowsVlg.childForceExpandHeight = false;

            // Footer cue / hotkey hint
            _footerText = CreateScalableText(_panelRt, "Footer", "", 10, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.MutedGrey, FontStyle.Italic, 0f);

            _panelObj.SetActive(false);
        }

        private void RenderBreakdown(TooltipBreakdown data, bool expanded)
        {
            if (data == null) return;

            float scale = FontSizeScaler.GetMultiplier(GameSettingsStore.Current.fontSizePreset);
            _panelWidthLimit.minWidth = CompactMinWidth * Mathf.Lerp(1f, 1.15f, Mathf.Clamp01(scale - 1f));
            _panelWidthLimit.preferredWidth = Mathf.Min(MaxTooltipWidth, (expanded ? 370f : 320f) * scale);

            _titleText.text = data.title ?? string.Empty;
            _finalValueText.text = data.finalValueText ?? string.Empty;
            _finalValueText.gameObject.SetActive(!string.IsNullOrEmpty(data.finalValueText));

            bool hasBadge = !string.IsNullOrEmpty(data.badgeText);
            _badgeText.gameObject.SetActive(hasBadge);
            if (hasBadge)
            {
                _badgeText.text = data.badgeText;
                _badgeText.color = GetToneColor(data.badgeTone);
            }

            bool hasSummary = !string.IsNullOrEmpty(data.summary);
            _summaryText.gameObject.SetActive(hasSummary);
            if (hasSummary) _summaryText.text = data.summary;

            bool showRows = expanded && data.HasBreakdownRows;
            _dividerObj.SetActive(showRows);
            _rowsRootObj.SetActive(showRows);

            if (showRows)
            {
                EnsureRowPool(data.rows.Count);
                for (int i = 0; i < _rowPool.Count; i++)
                {
                    if (i < data.rows.Count)
                    {
                        BreakdownRow row = data.rows[i];
                        RowView rv = _rowPool[i];
                        rv.go.SetActive(true);
                        rv.label.text = row.label ?? string.Empty;
                        rv.label.color = row.tone == BreakdownTone.Cap || row.tone == BreakdownTone.Warning
                            ? GetToneColor(row.tone)
                            : BloodlinesUIHelper.MainWhite;
                        rv.value.text = row.valueText ?? string.Empty;
                        rv.value.color = GetToneColor(row.tone);
                    }
                    else
                    {
                        _rowPool[i].go.SetActive(false);
                    }
                }
            }

            string footer = string.Empty;
            if (!string.IsNullOrEmpty(data.hotkeyHint))
                footer = $"Shortcut: [{data.hotkeyHint}]";

            if (data.HasBreakdownRows && !expanded)
                footer = string.IsNullOrEmpty(footer) ? "Hold [Shift] for breakdown" : $"{footer}  ·  Hold [Shift] for breakdown";
            else if (data.HasBreakdownRows && expanded)
                footer = string.IsNullOrEmpty(footer) ? "Release [Shift] to collapse" : $"{footer}  ·  Release [Shift] to collapse";

            _footerText.gameObject.SetActive(!string.IsNullOrEmpty(footer));
            _footerText.text = footer;
        }

        private void EnsureRowPool(int needed)
        {
            while (_rowPool.Count < needed)
            {
                GameObject rowGo = CreateLayoutRow(_rowsRootObj.transform, $"Row_{_rowPool.Count}", HorizontalAlignment.Left, 10f);
                Text lbl = CreateScalableText(rowGo.transform, "Lbl", "", 11, TextAnchor.MiddleLeft,
                    BloodlinesUIHelper.MainWhite, FontStyle.Normal, 1f);
                Text val = CreateScalableText(rowGo.transform, "Val", "", 11, TextAnchor.MiddleRight,
                    BloodlinesUIHelper.GoldAccent, FontStyle.Bold, 0f);
                _rowPool.Add(new RowView { go = rowGo, label = lbl, value = val });
            }
        }

        private void RebuildAndClampPosition()
        {
            if (_panelRt == null) return;
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(_panelRt);
            ClampToCursor();
        }

        private void ClampToCursor()
        {
            if (_panelRt == null || _canvasRt == null) return;

            Camera uiCam = (_canvas != null && _canvas.renderMode != RenderMode.ScreenSpaceOverlay)
                ? _canvas.worldCamera
                : null;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_canvasRt, Input.mousePosition, uiCam, out Vector2 localMouse);

            Rect bounds = _canvasRt.rect;
            Vector2 size = _panelRt.rect.size;
            if (size.x < 10f) size.x = 300f;
            if (size.y < 10f) size.y = 80f;

            float x = localMouse.x + CursorOffsetX;
            float y = localMouse.y + CursorOffsetY;

            // Flip left/up when hitting right or bottom edge (clamped cleanly at 1280x720)
            if (x + size.x > bounds.xMax - EdgePadding)
                x = localMouse.x - CursorOffsetX - size.x;
            if (y - size.y < bounds.yMin + EdgePadding)
                y = localMouse.y - CursorOffsetY + size.y;

            x = Mathf.Clamp(x, bounds.xMin + EdgePadding, bounds.xMax - EdgePadding - size.x);
            y = Mathf.Clamp(y, bounds.yMin + EdgePadding + size.y, bounds.yMax - EdgePadding);

            _panelRt.anchoredPosition = new Vector2(x, y);
        }

        private GameObject CreateLayoutRow(Transform parent, string name, HorizontalAlignment _, float spacing)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            HorizontalLayoutGroup hlg = go.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = spacing;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;
            return go;
        }

        private Text CreateScalableText(Transform parent, string name, string content, int baseSize, TextAnchor align, Color color, FontStyle style, float flexWidth)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            Text t = go.AddComponent<Text>();
            t.font = _bodyFont;
            t.text = content;
            t.fontSize = baseSize;
            t.alignment = align;
            t.color = color;
            t.fontStyle = style;
            t.supportRichText = true;
            t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            if (flexWidth > 0f)
            {
                LayoutElement le = go.AddComponent<LayoutElement>();
                le.flexibleWidth = flexWidth;
            }
            FontSizeScaler.Attach(t, baseSize, protectOverflow: false);
            return t;
        }

        private static bool IsShiftHeld()
        {
            return Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
        }

        private static Color GetToneColor(BreakdownTone tone)
        {
            switch (tone)
            {
                case BreakdownTone.Positive: return new Color(0.47f, 0.85f, 0.45f, 1f);
                case BreakdownTone.Negative: return new Color(0.92f, 0.36f, 0.31f, 1f);
                case BreakdownTone.Cap: return BloodlinesUIHelper.GoldAccent;
                case BreakdownTone.Warning: return new Color(0.96f, 0.65f, 0.28f, 1f);
                case BreakdownTone.Muted: return BloodlinesUIHelper.MutedGrey;
                default: return BloodlinesUIHelper.MainWhite;
            }
        }

        private enum HorizontalAlignment { Left }
    }
}
