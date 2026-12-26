using UnityEngine;
using UnityEngine.UI;

namespace WarGame.Campaign
{
    /// <summary>
    /// Compact cursor-adjacent March Preview pill shown when hovering a target fief with a player warhost.
    /// Pill ONLY — does not draw any extra route line on the world map.
    /// Uses pure MarchPreviewCalculator (fog-safe: never reveals shrouded enemy forces or hideouts).
    /// </summary>
    public class WorldMapMarchPreviewPill : MonoBehaviour
    {
        private const float CursorOffsetX = 18f;
        private const float CursorOffsetY = 20f;
        private const float EdgePadding = 10f;

        private BloodlinesUITheme _theme;
        private Font _bodyFont;
        private Sprite _white;
        private RectTransform _canvasRt;
        private Canvas _canvas;

        private RectTransform _pillRt;
        private GameObject _pillObj;
        private Text _summaryText;
        private Text _warningText;

        private MarchPreviewData _currentData;
        private bool _isVisible;

        private void OnDestroy()
        {
            GameSettingsStore.OnSettingsChanged -= HandleSettingsChanged;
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

        public void ShowPreview(MarchPreviewData data)
        {
            if (_pillObj == null) return;
            if (data == null || !data.isValid)
            {
                Hide();
                return;
            }

            _currentData = data;
            _summaryText.text = data.summaryLine;

            bool showWarn = data.runsDryMidMarch && !string.IsNullOrEmpty(data.warningLine);
            _warningText.gameObject.SetActive(showWarn);
            if (showWarn)
                _warningText.text = data.warningLine;

            if (!_isVisible)
            {
                _isVisible = true;
                _pillObj.SetActive(true);
                _pillRt.SetAsLastSibling();
            }

            RebuildAndClamp();
        }

        public void Hide()
        {
            _currentData = null;
            _isVisible = false;
            if (_pillObj != null && _pillObj.activeSelf)
                _pillObj.SetActive(false);
        }

        private void Update()
        {
            if (!_isVisible || _pillObj == null || _currentData == null) return;

            if (_currentData.runsDryMidMarch && _warningText != null && _warningText.gameObject.activeSelf)
            {
                float pulse = 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 6.5f);
                _warningText.color = Color.Lerp(new Color(0.95f, 0.25f, 0.20f, 1f), new Color(1f, 0.65f, 0.55f, 1f), pulse);
            }

            ClampToCursor();
        }

        private void HandleSettingsChanged(GameSettingsData _)
        {
            if (_isVisible && _currentData != null)
                RebuildAndClamp();
        }

        private void BuildUI(Transform canvasRoot)
        {
            _pillRt = BloodlinesUIHelper.CreatePanel(canvasRoot, "MarchPreviewCursorPill", _theme, _white,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(280f, 34f), useMainMenuFrame: false, redOutline: true);
            _pillObj = _pillRt.gameObject;
            _pillRt.pivot = new Vector2(0f, 0f);

            CanvasGroup cg = _pillObj.AddComponent<CanvasGroup>();
            cg.blocksRaycasts = false;
            cg.interactable = false;

            VerticalLayoutGroup vlg = _pillObj.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(10, 10, 5, 5);
            vlg.spacing = 2f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            ContentSizeFitter csf = _pillObj.AddComponent<ContentSizeFitter>();
            csf.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            _summaryText = CreateText(_pillRt, "Summary", "", 11, BloodlinesUIHelper.GoldAccent, FontStyle.Bold);
            _warningText = CreateText(_pillRt, "Warning", "", 10, new Color(0.95f, 0.28f, 0.22f, 1f), FontStyle.Bold);
            _warningText.gameObject.SetActive(false);

            _pillObj.SetActive(false);
        }

        private Text CreateText(Transform parent, string name, string content, int baseSize, Color color, FontStyle style)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            Text t = go.AddComponent<Text>();
            t.font = _bodyFont;
            t.text = content;
            t.fontSize = baseSize;
            t.alignment = TextAnchor.MiddleLeft;
            t.color = color;
            t.fontStyle = style;
            t.supportRichText = false;
            t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            FontSizeScaler.Attach(t, baseSize, protectOverflow: false);
            return t;
        }

        private void RebuildAndClamp()
        {
            if (_pillRt == null) return;
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(_pillRt);
            ClampToCursor();
        }

        private void ClampToCursor()
        {
            if (_pillRt == null || _canvasRt == null) return;

            Camera uiCam = (_canvas != null && _canvas.renderMode != RenderMode.ScreenSpaceOverlay)
                ? _canvas.worldCamera
                : null;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_canvasRt, Input.mousePosition, uiCam, out Vector2 localMouse);

            Rect bounds = _canvasRt.rect;
            Vector2 size = _pillRt.rect.size;
            if (size.x < 10f) size.x = 240f;
            if (size.y < 10f) size.y = 28f;

            float x = localMouse.x + CursorOffsetX;
            float y = localMouse.y + CursorOffsetY;

            if (x + size.x > bounds.xMax - EdgePadding)
                x = localMouse.x - CursorOffsetX - size.x;
            if (y + size.y > bounds.yMax - EdgePadding)
                y = localMouse.y - CursorOffsetY - size.y;

            x = Mathf.Clamp(x, bounds.xMin + EdgePadding, bounds.xMax - EdgePadding - size.x);
            y = Mathf.Clamp(y, bounds.yMin + EdgePadding, bounds.yMax - EdgePadding - size.y);

            _pillRt.anchoredPosition = new Vector2(x, y);
        }
    }
}
