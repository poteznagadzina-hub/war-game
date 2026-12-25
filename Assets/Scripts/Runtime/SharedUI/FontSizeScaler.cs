using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace WarGame
{
    /// <summary>
    /// Registers uGUI Text elements with their baseline font size and applies the player's
    /// selected UI Font Scale (e.g., 100% / 115% / 130%) cleanly at runtime.
    /// </summary>
    public sealed class FontSizeScaler : MonoBehaviour
    {
        private Text _text;
        private int _baseFontSize;
        private bool _initialized;

        private static readonly List<FontSizeScaler> ActiveScalers = new List<FontSizeScaler>(64);

        public static FontSizeScaler Register(Text text, int baseFontSize = -1)
        {
            if (text == null) return null;
            FontSizeScaler existing = text.GetComponent<FontSizeScaler>();
            if (existing != null)
            {
                if (baseFontSize > 0) existing._baseFontSize = baseFontSize;
                existing.ApplyScale(GameSettingsData.UiFontScale);
                return existing;
            }

            FontSizeScaler scaler = text.gameObject.AddComponent<FontSizeScaler>();
            scaler._text = text;
            scaler._baseFontSize = baseFontSize > 0 ? baseFontSize : text.fontSize;
            scaler._initialized = true;
            scaler.ApplyScale(GameSettingsData.UiFontScale);
            return scaler;
        }

        public static void ApplyGlobalScale(float scale)
        {
            for (int i = ActiveScalers.Count - 1; i >= 0; i--)
            {
                FontSizeScaler s = ActiveScalers[i];
                if (s == null || s._text == null)
                {
                    ActiveScalers.RemoveAt(i);
                    continue;
                }
                s.ApplyScale(scale);
            }
        }

        private void Awake()
        {
            if (_text == null) _text = GetComponent<Text>();
            if (!_initialized && _text != null)
            {
                _baseFontSize = _text.fontSize;
                _initialized = true;
            }
        }

        private void OnEnable()
        {
            if (!ActiveScalers.Contains(this))
                ActiveScalers.Add(this);
            ApplyScale(GameSettingsData.UiFontScale);
        }

        private void OnDisable()
        {
            ActiveScalers.Remove(this);
        }

        public void ApplyScale(float scale)
        {
            if (_text == null) return;
            int scaled = Mathf.Max(8, Mathf.RoundToInt(_baseFontSize * Mathf.Clamp(scale, 0.9f, 1.4f)));
            _text.fontSize = scaled;
            if (_text.resizeTextForBestFit)
                _text.resizeTextMaxSize = scaled;
        }
    }
}
