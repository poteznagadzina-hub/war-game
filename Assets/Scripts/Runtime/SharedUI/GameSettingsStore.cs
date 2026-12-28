using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace WarGame
{
    /// <summary>
    /// JSON persistence and live event bus for GameSettingsData stored at
    /// Application.persistentDataPath/wargame_settings.json.
    /// Falls back gracefully to defaults if missing or corrupt.
    /// </summary>
    public static class GameSettingsStore
    {
        public const string FileName = "wargame_settings.json";

        private static GameSettingsData _current;
        private static bool _loaded;

        public static event Action<GameSettingsData> OnSettingsChanged;

        public static string SettingsFilePath => Path.Combine(Application.persistentDataPath, FileName);

        public static GameSettingsData Current
        {
            get
            {
                if (!_loaded || _current == null)
                    Load();
                return _current;
            }
        }

        public static GameSettingsData Load()
        {
            _loaded = true;
            try
            {
                string path = SettingsFilePath;
                if (File.Exists(path))
                {
                    string json = File.ReadAllText(path, Encoding.UTF8);
                    if (!string.IsNullOrWhiteSpace(json))
                    {
                        GameSettingsData parsed = JsonUtility.FromJson<GameSettingsData>(json);
                        if (parsed != null)
                        {
                            parsed.Clamp();
                            _current = parsed;
                            return _current;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[GameSettingsStore] Failed to read settings, falling back to defaults: {ex.Message}");
            }

            _current = CreateSafeDefaults();
            return _current;
        }

        public static void Save()
        {
            try
            {
                GameSettingsData data = Current;
                data.Clamp();

                string path = SettingsFilePath;
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    Directory.CreateDirectory(dir);

                string tempPath = path + ".tmp";
                string json = JsonUtility.ToJson(data, prettyPrint: true);
                File.WriteAllText(tempPath, json, Encoding.UTF8);
                if (File.Exists(path))
                    File.Delete(path);
                File.Move(tempPath, path);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[GameSettingsStore] Failed to save settings: {ex.Message}");
            }
        }

        public static void NotifyChanged(bool saveToDisk = true, bool applyDisplay = false)
        {
            GameSettingsData data = Current;
            data.Clamp();

            ApplyAudio(data);
            if (applyDisplay)
                ApplyDisplay(data);

            if (saveToDisk)
                Save();

            OnSettingsChanged?.Invoke(data);
        }

        public static void ResetToDefaults()
        {
            _current = CreateSafeDefaults();
            _loaded = true;
            NotifyChanged(saveToDisk: true, applyDisplay: true);
        }

        public static void MarkTutorialCompleted(bool saveToDisk = true)
        {
            GameSettingsData data = Current;
            if (data.tutorialCompleted && data.battleTutorialCompleted)
                return;
            data.tutorialCompleted = true;
            data.battleTutorialCompleted = true;
            NotifyChanged(saveToDisk: saveToDisk, applyDisplay: false);
        }

        public static void MarkBattleTutorialCompleted(bool saveToDisk = true)
        {
            GameSettingsData data = Current;
            if (data.battleTutorialCompleted)
                return;
            data.battleTutorialCompleted = true;
            NotifyChanged(saveToDisk: saveToDisk, applyDisplay: false);
        }

        public static void ApplyAllOnStartup()
        {
            GameSettingsData data = Load();
            ApplyAudio(data);
            ApplyDisplay(data);
            OnSettingsChanged?.Invoke(data);
        }

        public static void ApplyAudio(GameSettingsData data = null)
        {
            GameSettingsData s = data ?? Current;
            AudioListener.volume = s.muteAll ? 0f : Mathf.Clamp01(s.masterVolume);

            BattleManager bm = BattleManager.Instance;
            if (bm != null && bm.Audio != null)
            {
                bm.Audio.MusicVolume = Mathf.Clamp01(s.musicVolume);
                bm.Audio.SfxVolume = Mathf.Clamp01(s.sfxVolume);
                bm.Audio.IsMuted = s.muteAll;
            }
        }

        public static void ApplyDisplay(GameSettingsData data = null)
        {
            GameSettingsData s = data ?? Current;
            QualitySettings.vSyncCount = s.vSync ? 1 : 0;

            FullScreenMode mode = ToUnityFullScreenMode(s.windowMode);
            int w = Mathf.Max(640, s.resolutionWidth);
            int h = Mathf.Max(480, s.resolutionHeight);

            if (Screen.width != w || Screen.height != h || Screen.fullScreenMode != mode)
            {
                Screen.SetResolution(w, h, mode);
            }
        }

        public static FullScreenMode ToUnityFullScreenMode(WindowModeSetting mode)
        {
            switch (mode)
            {
                case WindowModeSetting.Borderless: return FullScreenMode.FullScreenWindow;
                case WindowModeSetting.Windowed: return FullScreenMode.Windowed;
                default: return FullScreenMode.ExclusiveFullScreen;
            }
        }

        private static GameSettingsData CreateSafeDefaults()
        {
            GameSettingsData d = GameSettingsData.CreateDefaults();
            d.resolutionWidth = Mathf.Max(1280, Screen.currentResolution.width > 0 ? Screen.currentResolution.width : Screen.width);
            d.resolutionHeight = Mathf.Max(720, Screen.currentResolution.height > 0 ? Screen.currentResolution.height : Screen.height);
            d.Clamp();
            return d;
        }
    }
}
