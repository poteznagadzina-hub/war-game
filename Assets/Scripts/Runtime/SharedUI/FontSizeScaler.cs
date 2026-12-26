using UnityEngine;
using UnityEngine.UI;

namespace WarGame
{
    /// <summary>
    /// Attaches to uGUI Text elements and caches their immutable base font size so repeated
    /// FontSizePreset changes (Small 85% / Normal 100% / Large 115% / XL 130%) never compound.
    /// Also applies safe best-fit clamping on fixed-height button and tab header labels.
    /// </summary>
    [DisallowMultipleComponent]
    public class FontSizeScaler : MonoBehaviour
    {
        [SerializeField] private int _baseFontSize;
        [SerializeField] private bool _initialized;
        [SerializeField] private bool _protectOverflow;

        private Text _text;

        public int BaseFontSize => _baseFontSize;

        public static float GetMultiplier(FontSizePreset preset)
        {
            switch (preset)
            {
                case FontSizePreset.Small: return 0.85f;
                case FontSizePreset.Large: return 1.15f;
                case FontSizePreset.XL: return 1.30f;
                default: return 1.00f;
            }
        }

        public static FontSizeScaler Attach(Text text, int baseSize, bool protectOverflow = false)
        {
            if (text == null) return null;
            FontSizeScaler scaler = text.GetComponent<FontSizeScaler>();
            if (scaler == null)
                scaler = text.gameObject.AddComponent<FontSizeScaler>();

            scaler.Configure(text, baseSize, protectOverflow);
            scaler.Apply(GetMultiplier(GameSettingsStore.Current.fontSizePreset));
            return scaler;
        }

        public static void ApplyToAllActive(FontSizePreset preset)
        {
            float mult = GetMultiplier(preset);
            Text[] texts = Object.FindObjectsByType<Text>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < texts.Length; i++)
            {
                Text t = texts[i];
                if (t == null) continue;
                FontSizeScaler scaler = t.GetComponent<FontSizeScaler>();
                if (scaler == null)
                {
                    scaler = t.gameObject.AddComponent<FontSizeScaler>();
                    scaler.Configure(t, t.fontSize, t.resizeTextForBestFit);
                }
                scaler.Apply(mult);
            }
        }

        public void Configure(Text text, int baseSize, bool protectOverflow)
        {
            _text = text;
            if (!_initialized)
            {
                _baseFontSize = Mathf.Max(8, baseSize > 0 ? baseSize : (text != null ? text.fontSize : 14));
                _initialized = true;
            }
            if (protectOverflow)
                _protectOverflow = true;
        }

        public void SetOverflowProtection(bool protectOverflow)
        {
            _protectOverflow = protectOverflow;
            Apply(GetMultiplier(GameSettingsStore.Current.fontSizePreset));
        }

        public void Apply(float multiplier)
        {
            if (_text == null)
                _text = GetComponent<Text>();
            if (_text == null) return;

            if (!_initialized)
            {
                _baseFontSize = Mathf.Max(8, _text.fontSize);
                _initialized = true;
            }

            int scaled = Mathf.Clamp(Mathf.RoundToInt(_baseFontSize * multiplier), 8, 96);
            _text.fontSize = scaled;

            if (_protectOverflow || _text.resizeTextForBestFit)
            {
                _text.resizeTextForBestFit = true;
                _text.resizeTextMinSize = Mathf.Max(8, Mathf.Min(scaled, Mathf.RoundToInt(_baseFontSize * 0.65f)));
                _text.resizeTextMaxSize = Mathf.Max(_text.resizeTextMinSize, scaled);
            }
        }
    }
}
