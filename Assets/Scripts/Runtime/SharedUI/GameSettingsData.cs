using System;
using UnityEngine;
using WarGame.Campaign;

namespace WarGame
{
    public enum FontSizePreset
    {
        Small = 0,   // 90%
        Normal = 1,  // 100%
        Large = 2,   // 115%
        XL = 3       // 130%
    }

    public enum WindowModeSetting
    {
        Fullscreen = 0,
        Borderless = 1,
        Windowed = 2
    }

    public enum AutosaveIntervalSetting
    {
        Off = 0,
        Monthly = 1,
        Quarterly = 2,
        Yearly = 3
    }

    /// <summary>
    /// Serializable user preferences persisted to Application.persistentDataPath/wargame_settings.json.
    /// Uses flat public fields for 100% Unity JsonUtility compatibility.
    /// </summary>
    [Serializable]
    public class GameSettingsData
    {
        // Tab 1 — Display & Readability
        public FontSizePreset fontSizePreset = FontSizePreset.Normal;
        public float uiScale = 1.0f;
        public WindowModeSetting windowMode = WindowModeSetting.Fullscreen;
        public int resolutionWidth = 1920;
        public int resolutionHeight = 1080;
        public bool vSync = true;

        // Tab 2 — Audio
        public float masterVolume = 1.0f;
        public float musicVolume = 0.45f;
        public float sfxVolume = 0.80f;
        public bool muteAll = false;

        // Tab 3 — Camera & Controls
        public float cameraPanSpeed = 1.0f;
        public float cameraZoomSensitivity = 1.0f;
        public bool edgeScrolling = false;
        public bool invertZoom = false;

        // Tab 4 — Gameplay & Campaign Module Toggles
        public AutosaveIntervalSetting autosaveInterval = AutosaveIntervalSetting.Monthly;
        public bool pauseOnMajorPopups = true;
        public bool autoPauseBattleStart = true;
        public bool guidedQuestsEnabled = true;
        public bool unlockAllTabsFromDayOne = false;

        public bool enableFogOfWar = true;
        public bool enableSpyNetworks = true;
        public bool enableFrontierRogues = true;
        public bool enableTournaments = true;
        public bool enableUniversities = true;
        public bool enableGrandStorylines = true;

        // Tutorial completion flags
        public bool tutorialCompleted = false;
        public bool battleTutorialCompleted = false;

        public static GameSettingsData CreateDefaults() => new GameSettingsData();

        public void Clamp()
        {
            if ((int)fontSizePreset < 0 || (int)fontSizePreset > 3)
                fontSizePreset = FontSizePreset.Normal;
            if ((int)windowMode < 0 || (int)windowMode > 2)
                windowMode = WindowModeSetting.Fullscreen;
            if ((int)autosaveInterval < 0 || (int)autosaveInterval > 3)
                autosaveInterval = AutosaveIntervalSetting.Monthly;

            uiScale = Mathf.Clamp(uiScale, UiScaleController.MinUiScale, UiScaleController.MaxUiScale);
            if (resolutionWidth < 640) resolutionWidth = 1280;
            if (resolutionHeight < 480) resolutionHeight = 720;

            masterVolume = Mathf.Clamp01(masterVolume);
            musicVolume = Mathf.Clamp01(musicVolume);
            sfxVolume = Mathf.Clamp01(sfxVolume);

            cameraPanSpeed = Mathf.Clamp(cameraPanSpeed, 0.50f, 2.50f);
            cameraZoomSensitivity = Mathf.Clamp(cameraZoomSensitivity, 0.50f, 2.50f);
        }

        public int GetAutosaveIntervalDays()
        {
            switch (autosaveInterval)
            {
                case AutosaveIntervalSetting.Off: return 0;
                case AutosaveIntervalSetting.Quarterly: return 90;
                case AutosaveIntervalSetting.Yearly: return 360;
                default: return 30;
            }
        }

        public CampaignFeatureFlags ToFeatureFlags()
        {
            return new CampaignFeatureFlags
            {
                enableFogOfWar = enableFogOfWar,
                enableSpyNetworks = enableSpyNetworks,
                enableFrontierRogues = enableFrontierRogues,
                enableTournaments = enableTournaments,
                enableUniversities = enableUniversities,
                enableGrandStorylines = enableGrandStorylines
            };
        }

        public void CopyFeatureFlagsFrom(CampaignFeatureFlags flags)
        {
            if (flags == null) return;
            enableFogOfWar = flags.enableFogOfWar;
            enableSpyNetworks = flags.enableSpyNetworks;
            enableFrontierRogues = flags.enableFrontierRogues;
            enableTournaments = flags.enableTournaments;
            enableUniversities = flags.enableUniversities;
            enableGrandStorylines = flags.enableGrandStorylines;
        }
    }
}
