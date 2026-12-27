using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace WarGame.Campaign
{
    /// <summary>
    /// Shared input-focus guard blocking global campaign hotkeys (L, Space, F1-F3, Escape, etc.)
    /// whenever a uGUI InputField (including child text/caret objects) has focus.
    /// </summary>
    public static class CampaignInputGuard
    {
        public static bool IsTypingInInputField()
        {
            if (EventSystem.current == null) return false;
            GameObject selected = EventSystem.current.currentSelectedGameObject;
            if (selected == null) return false;
            InputField field = selected.GetComponentInParent<InputField>();
            return field != null && field.isFocused;
        }

        public static bool IsHotkeyBlocked()
        {
            return IsTypingInInputField() || QuickSearchOverlayUI.IsOpen || SaveSlotModalUI.IsOpen || DevToolsOverlayUI.IsOpen;
        }
    }
}
