using UnityEngine;
using UnityEngine.UI;

namespace WarGame
{
    /// <summary>
    /// Synchronizes independent UI Scale (80% - 130%) across all active CanvasScaler components
    /// (Main Menu, Campaign, Tactical Battle) and triggers global FontSizeScaler refreshes
    /// whenever GameSettingsStore.OnSettingsChanged fires.
    /// </summary>
    public class UiScaleController : MonoBehaviour
    {
        public static readonly Vector2 BaseReferenceResolution = new Vector2(1920f, 1080f);

        private void OnEnable()
        {
            GameSettingsStore.OnSettingsChanged += HandleSettingsChanged;
        }

        private void OnDisable()
        {
            GameSettingsStore.OnSettingsChanged -= HandleSettingsChanged;
        }

        public void ApplyNow()
        {
            HandleSettingsChanged(GameSettingsStore.Current);
        }

        private void HandleSettingsChanged(GameSettingsData settings)
        {
            if (settings == null) return;
            ApplyCanvasScale(settings.uiScale);
            FontSizeScaler.ApplyToAllActive(settings.fontSizePreset);
        }

        public static void ApplyCanvasScale(float uiScale)
        {
            float clamped = Mathf.Clamp(uiScale, 0.80f, 1.30f);
            Vector2 scaledRef = new Vector2(BaseReferenceResolution.x / clamped, BaseReferenceResolution.y / clamped);

            CanvasScaler[] scalers = Object.FindObjectsByType<CanvasScaler>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < scalers.Length; i++)
            {
                CanvasScaler cs = scalers[i];
                if (cs == null || cs.uiScaleMode != CanvasScaler.ScaleMode.ScaleWithScreenSize)
                    continue;
                cs.referenceResolution = scaledRef;
            }
        }
    }
}
