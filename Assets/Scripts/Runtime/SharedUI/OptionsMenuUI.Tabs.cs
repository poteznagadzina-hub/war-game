using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace WarGame
{
    public partial class OptionsMenuUI
    {
        // Tab 1 — Display & Readability
        private readonly StyledButton[] _fontPresetBtns = new StyledButton[4];
        private Slider _uiScaleSlider;
        private Text _uiScaleValText;
        private Dropdown _windowModeDropdown;
        private Dropdown _resolutionDropdown;
        private StyledButton _vSyncBtn;

        // Tab 2 — Audio
        private Slider _masterVolSlider;
        private Text _masterVolValText;
        private Slider _musicVolSlider;
        private Text _musicVolValText;
        private Slider _sfxVolSlider;
        private Text _sfxVolValText;
        private StyledButton _muteAllBtn;
        private Text _trackNameText;

        // Tab 3 — Camera & Controls
        private Slider _panSpeedSlider;
        private Text _panSpeedValText;
        private Slider _zoomSensSlider;
        private Text _zoomSensValText;
        private StyledButton _edgeScrollBtn;
        private StyledButton _invertZoomBtn;

        // Tab 4 — Gameplay & Campaign Module Toggles
        private Dropdown _autosaveDropdown;
        private StyledButton _pausePopupsBtn;
        private StyledButton _autoPauseBattleBtn;
        private StyledButton _guidedQuestsBtn;
        private StyledButton _unlockAllTabsBtn;
        private StyledButton _fogToggleBtn;
        private StyledButton _spyToggleBtn;
        private StyledButton _roguesToggleBtn;
        private StyledButton _tournamentsToggleBtn;
        private StyledButton _universitiesToggleBtn;
        private StyledButton _grandStorylinesToggleBtn;

        private GameObject BuildDisplayTab(Transform parent)
        {
            GameObject root = CreateTabRoot(parent, "Tab_Display");
            AddSectionLabel(root.transform, "Readability");

            // Font Size Presets row
            RectTransform fontRow = CreateRow(root.transform, "FontPresetRow", 78f);
            Text fLbl = BloodlinesUIHelper.CreateText(fontRow, "Label", "Font Size Preset", 15, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.MainWhite, new Vector2(0f, 0.56f), new Vector2(1f, 1f),
                new Vector2(14f, 0f), new Vector2(-14f, -2f), _bodyFont, FontStyle.Bold);
            FontSizeScaler.Attach(fLbl, 15, protectOverflow: true);

            GameObject presetBar = new GameObject("PresetButtons");
            presetBar.transform.SetParent(fontRow, false);
            RectTransform pRt = presetBar.AddComponent<RectTransform>();
            pRt.anchorMin = new Vector2(0.02f, 0.08f);
            pRt.anchorMax = new Vector2(0.98f, 0.54f);
            pRt.offsetMin = Vector2.zero;
            pRt.offsetMax = Vector2.zero;

            HorizontalLayoutGroup hlg = presetBar.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 8f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            string[] names = { "Small (90%)", "Normal (100%)", "Large (115%)", "XL (130%)" };
            for (int i = 0; i < 4; i++)
            {
                FontSizePreset preset = (FontSizePreset)i;
                _fontPresetBtns[i] = BloodlinesUIHelper.CreateButton(pRt, $"FontBtn_{preset}", names[i], 14, _bodyFont,
                    b1, _white, false, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, () =>
                    {
                        if (_syncingUI) return;
                        GameSettingsStore.Current.fontSizePreset = preset;
                        GameSettingsStore.NotifyChanged(saveToDisk: true, applyDisplay: false);
                        SyncControlsFromSettings(GameSettingsStore.Current);
                    });
            }

            // UI Scale Slider (independent from Font Size)
            _uiScaleSlider = AddSliderRow(root.transform, "UiScaleRow", "UI Scale (Canvas)",
                UiScaleController.MinUiScale, UiScaleController.MaxUiScale, out _uiScaleValText, val =>
            {
                if (_syncingUI) return;
                float snapped = Mathf.Clamp(Mathf.Round(val * 20f) / 20f, UiScaleController.MinUiScale, UiScaleController.MaxUiScale);
                GameSettingsStore.Current.uiScale = snapped;
                _uiScaleValText.text = $"{Mathf.RoundToInt(snapped * 100f)}%";
                GameSettingsStore.NotifyChanged(saveToDisk: true, applyDisplay: false);
            });

            AddSectionLabel(root.transform, "Display");

            // Window Mode Dropdown
            RectTransform wmRow = CreateRow(root.transform, "WindowModeRow", 52f);
            Text wmLbl = BloodlinesUIHelper.CreateText(wmRow, "Label", "Window Mode", 15, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.MainWhite, new Vector2(0f, 0f), new Vector2(0.55f, 1f),
                new Vector2(14f, 0f), new Vector2(-8f, 0f), _bodyFont, FontStyle.Bold);
            FontSizeScaler.Attach(wmLbl, 15, protectOverflow: true);

            _windowModeDropdown = BloodlinesUIHelper.CreateDropdown(wmRow, "WindowModeDropdown", _theme, _white, _bodyFont,
                new List<string> { "Fullscreen", "Borderless", "Windowed" }, 14,
                new Vector2(0.56f, 0.14f), new Vector2(0.98f, 0.86f), Vector2.zero, Vector2.zero, idx =>
                {
                    if (_syncingUI) return;
                    GameSettingsStore.Current.windowMode = (WindowModeSetting)Mathf.Clamp(idx, 0, 2);
                    GameSettingsStore.NotifyChanged(saveToDisk: true, applyDisplay: true);
                });

            // Resolution Dropdown
            RectTransform resRow = CreateRow(root.transform, "ResolutionRow", 52f);
            Text resLbl = BloodlinesUIHelper.CreateText(resRow, "Label", "Resolution", 15, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.MainWhite, new Vector2(0f, 0f), new Vector2(0.55f, 1f),
                new Vector2(14f, 0f), new Vector2(-8f, 0f), _bodyFont, FontStyle.Bold);
            FontSizeScaler.Attach(resLbl, 15, protectOverflow: true);

            var resLabels = new List<string>(_resolutions.Count);
            for (int i = 0; i < _resolutions.Count; i++)
                resLabels.Add($"{_resolutions[i].x} × {_resolutions[i].y}");

            _resolutionDropdown = BloodlinesUIHelper.CreateDropdown(resRow, "ResolutionDropdown", _theme, _white, _bodyFont,
                resLabels, 14,
                new Vector2(0.56f, 0.14f), new Vector2(0.98f, 0.86f), Vector2.zero, Vector2.zero, idx =>
                {
                    if (_syncingUI || idx < 0 || idx >= _resolutions.Count) return;
                    GameSettingsStore.Current.resolutionWidth = _resolutions[idx].x;
                    GameSettingsStore.Current.resolutionHeight = _resolutions[idx].y;
                    GameSettingsStore.NotifyChanged(saveToDisk: true, applyDisplay: true);
                });

            // VSync Toggle
            _vSyncBtn = AddToggleRow(root.transform, "VSyncRow", "VSync", "Synchronize frame rate with display refresh.", () =>
            {
                if (_syncingUI) return;
                GameSettingsStore.Current.vSync = !GameSettingsStore.Current.vSync;
                GameSettingsStore.NotifyChanged(saveToDisk: true, applyDisplay: true);
                SyncControlsFromSettings(GameSettingsStore.Current);
            });

            return root;
        }

        private GameObject BuildAudioTab(Transform parent)
        {
            GameObject root = CreateTabRoot(parent, "Tab_Audio");
            AddSectionLabel(root.transform, "Volume Channels");

            _masterVolSlider = AddSliderRow(root.transform, "MasterVolRow", "Master Volume", 0f, 1f, out _masterVolValText, val =>
            {
                if (_syncingUI) return;
                GameSettingsStore.Current.masterVolume = val;
                _masterVolValText.text = $"{Mathf.RoundToInt(val * 100f)}%";
                GameSettingsStore.NotifyChanged(saveToDisk: true, applyDisplay: false);
            });

            _musicVolSlider = AddSliderRow(root.transform, "MusicVolRow", "Music Volume", 0f, 1f, out _musicVolValText, val =>
            {
                if (_syncingUI) return;
                GameSettingsStore.Current.musicVolume = val;
                _musicVolValText.text = $"{Mathf.RoundToInt(val * 100f)}%";
                GameSettingsStore.NotifyChanged(saveToDisk: true, applyDisplay: false);
            });

            _sfxVolSlider = AddSliderRow(root.transform, "SfxVolRow", "SFX Volume", 0f, 1f, out _sfxVolValText, val =>
            {
                if (_syncingUI) return;
                GameSettingsStore.Current.sfxVolume = val;
                _sfxVolValText.text = $"{Mathf.RoundToInt(val * 100f)}%";
                GameSettingsStore.NotifyChanged(saveToDisk: true, applyDisplay: false);
            });

            _muteAllBtn = AddToggleRow(root.transform, "MuteAllRow", "Mute All Audio", "Silences Master, Music, and SFX channels.", () =>
            {
                if (_syncingUI) return;
                GameSettingsStore.Current.muteAll = !GameSettingsStore.Current.muteAll;
                GameSettingsStore.NotifyChanged(saveToDisk: true, applyDisplay: false);
                SyncControlsFromSettings(GameSettingsStore.Current);
            });

            AddSectionLabel(root.transform, "Music Playback");
            RectTransform trackRow = CreateRow(root.transform, "TrackRow", 50f);
            _trackNameText = BloodlinesUIHelper.CreateText(trackRow, "TrackLbl", "Track: —", 15, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.MainWhite, new Vector2(0f, 0f), new Vector2(0.72f, 1f),
                new Vector2(14f, 0f), new Vector2(-8f, 0f), _bodyFont, FontStyle.Normal);
            FontSizeScaler.Attach(_trackNameText, 15, protectOverflow: true);

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesUIHelper.CreateButton(trackRow, "NextTrackBtn", "Next Track", 14, _bodyFont, b1, _white, false,
                new Vector2(0.74f, 0.14f), new Vector2(0.98f, 0.86f), Vector2.zero, Vector2.zero,
                () => BattleManager.Instance?.Audio?.NextMusicTrack());

            return root;
        }

        private GameObject BuildCameraTab(Transform parent)
        {
            GameObject root = CreateTabRoot(parent, "Tab_Camera");
            AddSectionLabel(root.transform, "World Map & Tactical Battle Camera");

            _panSpeedSlider = AddSliderRow(root.transform, "PanSpeedRow", "Pan Speed", 0.50f, 2.50f, out _panSpeedValText, val =>
            {
                if (_syncingUI) return;
                GameSettingsStore.Current.cameraPanSpeed = val;
                _panSpeedValText.text = $"{val:0.0}×";
                GameSettingsStore.NotifyChanged(saveToDisk: true, applyDisplay: false);
            });

            _zoomSensSlider = AddSliderRow(root.transform, "ZoomSensRow", "Zoom Sensitivity", 0.50f, 2.50f, out _zoomSensValText, val =>
            {
                if (_syncingUI) return;
                GameSettingsStore.Current.cameraZoomSensitivity = val;
                _zoomSensValText.text = $"{val:0.0}×";
                GameSettingsStore.NotifyChanged(saveToDisk: true, applyDisplay: false);
            });

            _edgeScrollBtn = AddToggleRow(root.transform, "EdgeScrollRow", "Edge Scrolling",
                "Pan the camera when the cursor nears the screen edge.", () =>
                {
                    if (_syncingUI) return;
                    GameSettingsStore.Current.edgeScrolling = !GameSettingsStore.Current.edgeScrolling;
                    GameSettingsStore.NotifyChanged(saveToDisk: true, applyDisplay: false);
                    SyncControlsFromSettings(GameSettingsStore.Current);
                });

            _invertZoomBtn = AddToggleRow(root.transform, "InvertZoomRow", "Invert Zoom",
                "Reverse mouse-wheel zoom direction on both maps.", () =>
                {
                    if (_syncingUI) return;
                    GameSettingsStore.Current.invertZoom = !GameSettingsStore.Current.invertZoom;
                    GameSettingsStore.NotifyChanged(saveToDisk: true, applyDisplay: false);
                    SyncControlsFromSettings(GameSettingsStore.Current);
                });

            return root;
        }

        private GameObject BuildGameplayTab(Transform parent)
        {
            GameObject root = CreateTabRoot(parent, "Tab_Gameplay");
            AddSectionLabel(root.transform, "General Gameplay");

            RectTransform autoRow = CreateRow(root.transform, "AutosaveRow", 52f);
            Text autoLbl = BloodlinesUIHelper.CreateText(autoRow, "Label", "Autosave Interval", 15, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.MainWhite, new Vector2(0f, 0f), new Vector2(0.55f, 1f),
                new Vector2(14f, 0f), new Vector2(-8f, 0f), _bodyFont, FontStyle.Bold);
            FontSizeScaler.Attach(autoLbl, 15, protectOverflow: true);

            _autosaveDropdown = BloodlinesUIHelper.CreateDropdown(autoRow, "AutosaveDropdown", _theme, _white, _bodyFont,
                new List<string> { "Off", "Monthly (30d)", "Quarterly (90d)", "Yearly (360d)" }, 14,
                new Vector2(0.56f, 0.14f), new Vector2(0.98f, 0.86f), Vector2.zero, Vector2.zero, idx =>
                {
                    if (_syncingUI) return;
                    GameSettingsStore.Current.autosaveInterval = (AutosaveIntervalSetting)Mathf.Clamp(idx, 0, 3);
                    GameSettingsStore.NotifyChanged(saveToDisk: true, applyDisplay: false);
                });

            _pausePopupsBtn = AddToggleRow(root.transform, "PausePopupsRow", "Pause on Major Popups",
                "Auto-pause campaign clock on encounters and urgent council/clan events.", () =>
                {
                    if (_syncingUI) return;
                    GameSettingsStore.Current.pauseOnMajorPopups = !GameSettingsStore.Current.pauseOnMajorPopups;
                    GameSettingsStore.NotifyChanged(saveToDisk: true, applyDisplay: false);
                    SyncControlsFromSettings(GameSettingsStore.Current);
                });

            _autoPauseBattleBtn = AddToggleRow(root.transform, "AutoPauseBattleRow", "Auto-Pause on Battle Start",
                "Start every live tactical battle paused to inspect terrain and issue opening orders.", () =>
                {
                    if (_syncingUI) return;
                    GameSettingsStore.Current.autoPauseBattleStart = !GameSettingsStore.Current.autoPauseBattleStart;
                    GameSettingsStore.NotifyChanged(saveToDisk: true, applyDisplay: false);
                    SyncControlsFromSettings(GameSettingsStore.Current);
                });

            _guidedQuestsBtn = AddToggleRow(root.transform, "GuidedQuestsRow", "Guided Quests",
                "Show quest guidance (hook ready for QuestEngine / QuestTrackerHUD).", () =>
                {
                    if (_syncingUI) return;
                    GameSettingsStore.Current.guidedQuestsEnabled = !GameSettingsStore.Current.guidedQuestsEnabled;
                    GameSettingsStore.NotifyChanged(saveToDisk: true, applyDisplay: false);
                    SyncControlsFromSettings(GameSettingsStore.Current);
                });

            _unlockAllTabsBtn = AddToggleRow(root.transform, "UnlockAllTabsRow", "Unlock All Tabs From Day One",
                "Veteran Override — show late-game Dynasty tabs unlocked immediately.", () =>
                {
                    if (_syncingUI) return;
                    GameSettingsStore.Current.unlockAllTabsFromDayOne = !GameSettingsStore.Current.unlockAllTabsFromDayOne;
                    GameSettingsStore.NotifyChanged(saveToDisk: true, applyDisplay: false);
                    SyncControlsFromSettings(GameSettingsStore.Current);
                });

            AddSectionLabel(root.transform, "Campaign Module Toggles (Non-Destructive)");

            _fogToggleBtn = AddToggleRow(root.transform, "FogToggleRow", "Fog of War",
                "Disabling pauses intel ticks & shroud overlays; save data is preserved.", () =>
                {
                    if (_syncingUI) return;
                    GameSettingsStore.Current.enableFogOfWar = !GameSettingsStore.Current.enableFogOfWar;
                    GameSettingsStore.NotifyChanged(saveToDisk: true, applyDisplay: false);
                    SyncControlsFromSettings(GameSettingsStore.Current);
                });

            _spyToggleBtn = AddToggleRow(root.transform, "SpyToggleRow", "Spy Networks",
                "Pauses spy network growth, reports, and counter-intel rolls.", () =>
                {
                    if (_syncingUI) return;
                    GameSettingsStore.Current.enableSpyNetworks = !GameSettingsStore.Current.enableSpyNetworks;
                    GameSettingsStore.NotifyChanged(saveToDisk: true, applyDisplay: false);
                    SyncControlsFromSettings(GameSettingsStore.Current);
                });

            _roguesToggleBtn = AddToggleRow(root.transform, "RoguesToggleRow", "Frontier Rogues",
                "Pauses bandits, deserters, smugglers, hideouts, and map markers.", () =>
                {
                    if (_syncingUI) return;
                    GameSettingsStore.Current.enableFrontierRogues = !GameSettingsStore.Current.enableFrontierRogues;
                    GameSettingsStore.NotifyChanged(saveToDisk: true, applyDisplay: false);
                    SyncControlsFromSettings(GameSettingsStore.Current);
                });

            _tournamentsToggleBtn = AddToggleRow(root.transform, "TournamentsToggleRow", "Regional Tournaments",
                "Pauses tournament scheduling, ticks, tooltips, and map markers.", () =>
                {
                    if (_syncingUI) return;
                    GameSettingsStore.Current.enableTournaments = !GameSettingsStore.Current.enableTournaments;
                    GameSettingsStore.NotifyChanged(saveToDisk: true, applyDisplay: false);
                    SyncControlsFromSettings(GameSettingsStore.Current);
                });

            _universitiesToggleBtn = AddToggleRow(root.transform, "UniversitiesToggleRow", "Universities",
                "Pauses university patronage, proposals, and research ticks.", () =>
                {
                    if (_syncingUI) return;
                    GameSettingsStore.Current.enableUniversities = !GameSettingsStore.Current.enableUniversities;
                    GameSettingsStore.NotifyChanged(saveToDisk: true, applyDisplay: false);
                    SyncControlsFromSettings(GameSettingsStore.Current);
                });

            _grandStorylinesToggleBtn = AddToggleRow(root.transform, "GrandStorylinesToggleRow", "Grand Storylines",
                "Pauses century-scale hidden storylines non-destructively; progress is preserved.", () =>
                {
                    if (_syncingUI) return;
                    GameSettingsStore.Current.enableGrandStorylines = !GameSettingsStore.Current.enableGrandStorylines;
                    GameSettingsStore.NotifyChanged(saveToDisk: true, applyDisplay: false);
                    SyncControlsFromSettings(GameSettingsStore.Current);
                });

            return root;
        }

        private void SyncControlsFromSettings(GameSettingsData s)
        {
            if (s == null) return;
            _syncingUI = true;

            // Tab 1 — Display
            for (int i = 0; i < 4; i++)
            {
                if (_fontPresetBtns[i].button != null)
                    BloodlinesUIHelper.SetButtonActiveStyle(_fontPresetBtns[i], _white, (int)s.fontSizePreset == i);
            }
            if (_uiScaleSlider != null) _uiScaleSlider.SetValueWithoutNotify(s.uiScale);
            if (_uiScaleValText != null) _uiScaleValText.text = $"{Mathf.RoundToInt(s.uiScale * 100f)}%";
            if (_windowModeDropdown != null) _windowModeDropdown.SetValueWithoutNotify(Mathf.Clamp((int)s.windowMode, 0, 2));
            if (_resolutionDropdown != null)
            {
                int resIdx = FindClosestResolutionIndex(s.resolutionWidth, s.resolutionHeight);
                _resolutionDropdown.SetValueWithoutNotify(resIdx);
            }
            SetToggleButtonState(_vSyncBtn, s.vSync);

            // Tab 2 — Audio
            if (_masterVolSlider != null) _masterVolSlider.SetValueWithoutNotify(s.masterVolume);
            if (_masterVolValText != null) _masterVolValText.text = $"{Mathf.RoundToInt(s.masterVolume * 100f)}%";
            if (_musicVolSlider != null) _musicVolSlider.SetValueWithoutNotify(s.musicVolume);
            if (_musicVolValText != null) _musicVolValText.text = $"{Mathf.RoundToInt(s.musicVolume * 100f)}%";
            if (_sfxVolSlider != null) _sfxVolSlider.SetValueWithoutNotify(s.sfxVolume);
            if (_sfxVolValText != null) _sfxVolValText.text = $"{Mathf.RoundToInt(s.sfxVolume * 100f)}%";
            SetToggleButtonState(_muteAllBtn, s.muteAll, "MUTED", "ACTIVE");
            if (_trackNameText != null)
            {
                string track = BattleManager.Instance?.Audio != null ? BattleManager.Instance.Audio.CurrentTrackName : "—";
                _trackNameText.text = $"Track: {track}";
            }

            // Tab 3 — Camera
            if (_panSpeedSlider != null) _panSpeedSlider.SetValueWithoutNotify(s.cameraPanSpeed);
            if (_panSpeedValText != null) _panSpeedValText.text = $"{s.cameraPanSpeed:0.0}×";
            if (_zoomSensSlider != null) _zoomSensSlider.SetValueWithoutNotify(s.cameraZoomSensitivity);
            if (_zoomSensValText != null) _zoomSensValText.text = $"{s.cameraZoomSensitivity:0.0}×";
            SetToggleButtonState(_edgeScrollBtn, s.edgeScrolling);
            SetToggleButtonState(_invertZoomBtn, s.invertZoom);

            // Tab 4 — Gameplay
            if (_autosaveDropdown != null) _autosaveDropdown.SetValueWithoutNotify(Mathf.Clamp((int)s.autosaveInterval, 0, 3));
            SetToggleButtonState(_pausePopupsBtn, s.pauseOnMajorPopups);
            SetToggleButtonState(_autoPauseBattleBtn, s.autoPauseBattleStart);
            SetToggleButtonState(_guidedQuestsBtn, s.guidedQuestsEnabled);
            SetToggleButtonState(_unlockAllTabsBtn, s.unlockAllTabsFromDayOne);
            SetToggleButtonState(_fogToggleBtn, s.enableFogOfWar);
            SetToggleButtonState(_spyToggleBtn, s.enableSpyNetworks);
            SetToggleButtonState(_roguesToggleBtn, s.enableFrontierRogues);
            SetToggleButtonState(_tournamentsToggleBtn, s.enableTournaments);
            SetToggleButtonState(_universitiesToggleBtn, s.enableUniversities);
            SetToggleButtonState(_grandStorylinesToggleBtn, s.enableGrandStorylines);

            _syncingUI = false;
        }

        private int FindClosestResolutionIndex(int w, int h)
        {
            int bestIdx = 0;
            int bestScore = int.MaxValue;
            for (int i = 0; i < _resolutions.Count; i++)
            {
                int score = Mathf.Abs(_resolutions[i].x - w) + Mathf.Abs(_resolutions[i].y - h);
                if (score < bestScore)
                {
                    bestScore = score;
                    bestIdx = i;
                }
            }
            return bestIdx;
        }
    }
}
