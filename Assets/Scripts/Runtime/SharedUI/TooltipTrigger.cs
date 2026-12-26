using System;
using UnityEngine;
using UnityEngine.EventSystems;
using WarGame.Campaign;

namespace WarGame
{
    /// <summary>
    /// Attaches a hover tooltip (static text or dynamic Shift-expandable MathBreakdown)
    /// to any uGUI element with a raycastable Graphic.
    /// </summary>
    public class TooltipTrigger : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        public string staticTitle;
        public string staticSummary;
        public string staticHotkeyHint;
        public Func<TooltipBreakdown> DynamicProvider { get; set; }

        public bool IsHovered { get; private set; }

        public void OnPointerEnter(PointerEventData eventData)
        {
            IsHovered = true;
            HoverTooltipUI ui = HoverTooltipUI.Instance;
            if (ui != null)
                ui.BeginHover(this);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            ClearHover();
        }

        private void OnDisable()
        {
            ClearHover();
        }

        private void OnDestroy()
        {
            ClearHover();
        }

        private void ClearHover()
        {
            if (!IsHovered) return;
            IsHovered = false;
            HoverTooltipUI ui = HoverTooltipUI.Instance;
            if (ui != null)
                ui.EndHover(this);
        }

        public TooltipBreakdown Evaluate()
        {
            if (DynamicProvider != null)
            {
                TooltipBreakdown data = DynamicProvider.Invoke();
                if (data != null)
                {
                    if (string.IsNullOrEmpty(data.hotkeyHint) && !string.IsNullOrEmpty(staticHotkeyHint))
                        data.hotkeyHint = staticHotkeyHint;
                    return data;
                }
            }
            return TooltipBreakdown.Simple(staticTitle, staticSummary, staticHotkeyHint);
        }

        public static TooltipTrigger Attach(GameObject target, string title, string summary, string hotkeyHint = "")
        {
            if (target == null) return null;
            TooltipTrigger tr = target.GetComponent<TooltipTrigger>();
            if (tr == null) tr = target.AddComponent<TooltipTrigger>();
            tr.staticTitle = title ?? string.Empty;
            tr.staticSummary = summary ?? string.Empty;
            tr.staticHotkeyHint = hotkeyHint ?? string.Empty;
            tr.DynamicProvider = null;
            return tr;
        }

        public static TooltipTrigger AttachDynamic(GameObject target, Func<TooltipBreakdown> provider, string hotkeyHint = "")
        {
            if (target == null) return null;
            TooltipTrigger tr = target.GetComponent<TooltipTrigger>();
            if (tr == null) tr = target.AddComponent<TooltipTrigger>();
            tr.DynamicProvider = provider;
            tr.staticHotkeyHint = hotkeyHint ?? string.Empty;
            return tr;
        }
    }
}
