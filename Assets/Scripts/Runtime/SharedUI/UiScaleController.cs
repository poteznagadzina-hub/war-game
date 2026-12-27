using UnityEngine;
using UnityEngine.UI;

namespace WarGame
{
    /// <summary>
    /// Synchronizes independent UI Scale (90% - 115%) across all active CanvasScaler components
    /// (Main Menu, Campaign, Tactical Battle) and triggers global FontSizeScaler refreshes
    /// whenever GameSettingsStore.OnSettingsChanged fires.
    /// </summary>
    public class UiScaleController : MonoBehaviour
    {
        public const float MinUiScale = 0.90f;
        public const float MaxUiScale = 1.15f;
        public const float DefaultUiScale = 1.00f;
        public static readonly Vector2 BaseReferenceResolution = new Vector2(1600f, 900f);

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
            float clamped = Mathf.Clamp(uiScale, MinUiScale, MaxUiScale);
            Vector2 scaledRef = new Vector2(BaseReferenceResolution.x / clamped, BaseReferenceResolution.y / clamped);

            CanvasScaler[] scalers = Object.FindObjectsByType<CanvasScaler>(FindObjectsInactive.Include);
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
