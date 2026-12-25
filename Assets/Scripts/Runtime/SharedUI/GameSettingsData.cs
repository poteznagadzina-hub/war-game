using System;
using UnityEngine;

namespace WarGame
{
    /// <summary>
    /// Persistent player settings (Gameplay + UI accessibility) stored in PlayerPrefs.
    /// </summary>
    [Serializable]
    public sealed class GameSettingsData
    {
        public const string KeyUnlockAllTabsFromDayOne = "WarGame.Settings.UnlockAllTabsFromDayOne";
        public const string KeyUiFontScale = "WarGame.Settings.UiFontScale";

        public static readonly float[] FontScalePresets = { 1.0f, 1.15f, 1.30f };
        public static readonly string[] FontScaleLabels = { "M (100%)", "L (115%)", "XL (130%)" };

        public bool unlockAllTabsFromDayOne;
        public float uiFontScale = 1.0f;

        private static GameSettingsData _current;

        public static event Action OnSettingsChanged;

        public static GameSettingsData Current
        {
            get
            {
                if (_current == null)
                    _current = Load();
                return _current;
            }
        }

        public static bool UnlockAllTabsFromDayOne
        {
            get => Current.unlockAllTabsFromDayOne;
            set
            {
                GameSettingsData cur = Current;
                if (cur.unlockAllTabsFromDayOne == value) return;
                cur.unlockAllTabsFromDayOne = value;
                Save(cur);
                OnSettingsChanged?.Invoke();
            }
        }

        public static float UiFontScale
        {
            get => Mathf.Clamp(Current.uiFontScale, 0.9f, 1.4f);
            set
            {
                float clamped = Mathf.Clamp(value, 0.9f, 1.4f);
                GameSettingsData cur = Current;
                if (Mathf.Approximately(cur.uiFontScale, clamped)) return;
                cur.uiFontScale = clamped;
                Save(cur);
                FontSizeScaler.ApplyGlobalScale(clamped);
                OnSettingsChanged?.Invoke();
            }
        }

        public static GameSettingsData Load()
        {
            var data = new GameSettingsData();
            try
            {
                data.unlockAllTabsFromDayOne = PlayerPrefs.GetInt(KeyUnlockAllTabsFromDayOne, 0) != 0;
                data.uiFontScale = Mathf.Clamp(PlayerPrefs.GetFloat(KeyUiFontScale, 1.0f), 0.9f, 1.4f);
            }
            catch
            {
                data.unlockAllTabsFromDayOne = false;
                data.uiFontScale = 1.0f;
            }
            return data;
        }

        public static void Save(GameSettingsData data)
        {
            if (data == null) return;
            try
            {
                PlayerPrefs.SetInt(KeyUnlockAllTabsFromDayOne, data.unlockAllTabsFromDayOne ? 1 : 0);
                PlayerPrefs.SetFloat(KeyUiFontScale, Mathf.Clamp(data.uiFontScale, 0.9f, 1.4f));
                PlayerPrefs.Save();
            }
            catch
            {
                // Safe fallback outside full Unity runtime
            }
        }
    }
}
