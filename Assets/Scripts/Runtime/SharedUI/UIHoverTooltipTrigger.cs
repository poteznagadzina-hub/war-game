using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace WarGame
{
    /// <summary>
    /// Lightweight reusable hover tooltip trigger that displays a crisp 1-line floating
    /// pill anchored near the hovered UI element and clamped cleanly inside the canvas.
    /// </summary>
    public sealed class UIHoverTooltipTrigger : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        public string tooltipText = string.Empty;

        private static GameObject _tooltipObj;
        private static RectTransform _tooltipRt;
        private static RectTransform _canvasRt;
        private static Text _tooltipLabel;

        private bool _isHovering;

        public static UIHoverTooltipTrigger Attach(GameObject target, string text)
        {
            if (target == null) return null;
            UIHoverTooltipTrigger trigger = target.GetComponent<UIHoverTooltipTrigger>();
            if (trigger == null)
                trigger = target.AddComponent<UIHoverTooltipTrigger>();
            trigger.tooltipText = text ?? string.Empty;
            return trigger;
        }

        public static void HideSharedTooltip()
        {
            if (_tooltipObj != null && _tooltipObj.activeSelf)
                _tooltipObj.SetActive(false);
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (string.IsNullOrEmpty(tooltipText)) return;
            _isHovering = true;
            Show(eventData != null ? eventData.position : (Vector2)Input.mousePosition);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            _isHovering = false;
            HideSharedTooltip();
        }

        private void OnDisable()
        {
            if (_isHovering)
            {
                _isHovering = false;
                HideSharedTooltip();
            }
        }

        private void Update()
        {
            if (_isHovering && _tooltipObj != null && _tooltipObj.activeSelf)
                PositionNearScreenPoint(Input.mousePosition);
        }

        private void Show(Vector2 screenPos)
        {
            EnsureTooltipCreated();
            if (_tooltipObj == null || _tooltipLabel == null) return;

            _tooltipLabel.text = tooltipText;
            _tooltipObj.SetActive(true);
            _tooltipObj.transform.SetAsLastSibling();

            LayoutRebuilder.ForceRebuildLayoutImmediate(_tooltipRt);
            PositionNearScreenPoint(screenPos);
        }

        private void EnsureTooltipCreated()
        {
            if (_tooltipObj != null) return;

            Canvas canvas = GetComponentInParent<Canvas>();
            if (canvas == null)
                canvas = FindAnyObjectByType<Canvas>();
            if (canvas == null) return;

            _canvasRt = canvas.rootCanvas.GetComponent<RectTransform>();

            _tooltipObj = new GameObject("SharedHoverTooltip");
            _tooltipObj.transform.SetParent(_canvasRt, false);
            _tooltipRt = _tooltipObj.AddComponent<RectTransform>();
            _tooltipRt.pivot = new Vector2(0f, 1f);
            _tooltipRt.sizeDelta = new Vector2(280f, 28f);

            CanvasGroup cg = _tooltipObj.AddComponent<CanvasGroup>();
            cg.blocksRaycasts = false;
            cg.interactable = false;

            Image bg = _tooltipObj.AddComponent<Image>();
            bg.sprite = ProceduralArt.GetWhitePixel();
            bg.color = new Color(0.08f, 0.07f, 0.07f, 0.96f);
            bg.raycastTarget = false;

            Outline outline = _tooltipObj.AddComponent<Outline>();
            outline.effectColor = BloodlinesUIHelper.GoldAccent;
            outline.effectDistance = new Vector2(1f, -1f);

            ContentSizeFitter csf = _tooltipObj.AddComponent<ContentSizeFitter>();
            csf.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            HorizontalLayoutGroup hlg = _tooltipObj.AddComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(10, 10, 5, 5);
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            GameObject lblGo = new GameObject("Text");
            lblGo.transform.SetParent(_tooltipObj.transform, false);
            _tooltipLabel = lblGo.AddComponent<Text>();
            _tooltipLabel.font = ProceduralArt.GetGameFont();
            _tooltipLabel.fontSize = 12;
            _tooltipLabel.fontStyle = FontStyle.Normal;
            _tooltipLabel.color = BloodlinesUIHelper.MainWhite;
            _tooltipLabel.alignment = TextAnchor.MiddleLeft;
            _tooltipLabel.horizontalOverflow = HorizontalWrapMode.Overflow;
            _tooltipLabel.verticalOverflow = VerticalWrapMode.Overflow;
            _tooltipLabel.raycastTarget = false;

            FontSizeScaler.Attach(_tooltipLabel, 12, protectOverflow: false);
            _tooltipObj.SetActive(false);
        }

        private static void PositionNearScreenPoint(Vector2 screenPos)
        {
            if (_tooltipRt == null || _canvasRt == null) return;
            Canvas rootCanvas = _canvasRt.GetComponent<Canvas>();
            Camera cam = rootCanvas != null && rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay
                ? rootCanvas.worldCamera
                : null;

            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_canvasRt, screenPos, cam, out Vector2 localPt))
                return;

            Vector2 size = _tooltipRt.rect.size;
            Rect bounds = _canvasRt.rect;

            float x = localPt.x + 14f;
            float y = localPt.y - 16f;

            if (x + size.x > bounds.xMax - 8f)
                x = bounds.xMax - size.x - 8f;
            if (x < bounds.xMin + 8f)
                x = bounds.xMin + 8f;

            if (y - size.y < bounds.yMin + 8f)
                y = localPt.y + size.y + 14f;
            if (y > bounds.yMax - 8f)
                y = bounds.yMax - 8f;

            _tooltipRt.anchoredPosition = new Vector2(x, y);
        }
    }
}
