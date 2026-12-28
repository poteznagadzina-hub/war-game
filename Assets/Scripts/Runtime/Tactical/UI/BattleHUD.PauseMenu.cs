using UnityEngine;
using UnityEngine.UI;

namespace WarGame
{
    public partial class BattleHUD
    {
        private GameObject _pauseMenuRoot;
        private StyledButton _pauseRetryBtn;
        private StyledButton _pauseRestartBtn;
        private StyledButton _pauseLeaveBtn;
        private bool _capturedPauseMenuState;
        private bool _priorPauseMenuPaused;
        private float _priorPauseMenuTimeScale = 1f;

        public bool IsPauseMenuOpen => _pauseMenuRoot != null && _pauseMenuRoot.activeSelf;

        private void BuildTacticalPauseMenu(Transform canvasRoot)
        {
            _pauseMenuRoot = new GameObject("TacticalPauseMenuRoot");
            _pauseMenuRoot.transform.SetParent(canvasRoot, false);
            RectTransform fullRt = _pauseMenuRoot.AddComponent<RectTransform>();
            fullRt.anchorMin = Vector2.zero;
            fullRt.anchorMax = Vector2.one;
            fullRt.offsetMin = Vector2.zero;
            fullRt.offsetMax = Vector2.zero;

            Image dim = _pauseMenuRoot.AddComponent<Image>();
            dim.sprite = _white;
            dim.color = new Color(0.03f, 0.025f, 0.025f, 0.72f);

            RectTransform card = BloodlinesUIHelper.CreatePanel(_pauseMenuRoot.transform, "TacticalPauseCard", _theme, _white,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(-240f, -210f), new Vector2(240f, 210f), useMainMenuFrame: true, redOutline: true);

            BloodlinesUIHelper.CreateText(card, "Header", "Battle Paused", 30, TextAnchor.MiddleCenter,
                BloodlinesUIHelper.RedHover,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(24f, -64f), new Vector2(-24f, -12f),
                _displayFont, FontStyle.Normal, protectOverflow: true);

            BloodlinesUIHelper.CreateCloseButton(card, _theme, _white, ClosePauseMenu);

            GameObject stackGo = new GameObject("Buttons");
            stackGo.transform.SetParent(card, false);
            RectTransform stackRt = stackGo.AddComponent<RectTransform>();
            stackRt.anchorMin = new Vector2(0.12f, 0.08f);
            stackRt.anchorMax = new Vector2(0.88f, 0.78f);
            stackRt.offsetMin = Vector2.zero;
            stackRt.offsetMax = Vector2.zero;

            VerticalLayoutGroup vlg = stackGo.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 12f;
            vlg.childAlignment = TextAnchor.MiddleCenter;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;

            AddTacticalPauseBtn(stackRt, "ResumeBattleBtn", "Resume Game", 20, _displayFont, b3, true, 54f, ClosePauseMenu);
            _pauseRetryBtn = AddTacticalPauseBtn(stackRt, "BattleRetryBtn", "Retry Battle", 18, _bodyFont, b1, false, 48f, () =>
            {
                _capturedPauseMenuState = false;
                if (_pauseMenuRoot != null) _pauseMenuRoot.SetActive(false);
                _modalDismissed = false;
                BattleManager.Instance?.RetryActiveCampaignBattle();
            });
            _pauseRestartBtn = AddTacticalPauseBtn(stackRt, "BattleRestartBtn", "Restart Battle", 18, _bodyFont, b1, false, 48f, () =>
            {
                ClosePauseMenu();
                _modalDismissed = false;
                BattleManager mgr = BattleManager.Instance;
                if (mgr != null && !mgr.IsCampaignBattle)
                    mgr.SetupNewBattle(newMap: false);
            });
            AddTacticalPauseBtn(stackRt, "BattleOptionsBtn", "Options", 18, _bodyFont, b1, false, 48f, () =>
            {
                if (OptionsMenuUI.Instance != null)
                    OptionsMenuUI.Instance.Open();
                else
                    ToggleAudioSettings();
            });
            _pauseLeaveBtn = AddTacticalPauseBtn(stackRt, "BattleLeaveBtn", "Main Menu / Retreat", 17, _bodyFont, b1, false, 48f, () =>
            {
                ClosePauseMenu();
                _modalDismissed = false;
                BattleManager mgr = BattleManager.Instance;
                if (mgr == null) return;
                if (mgr.IsCampaignBattle)
                    mgr.CompleteCampaignBattleAndReturn();
                else
                    mgr.OpenMainMenu();
            });

            _pauseMenuRoot.SetActive(false);
        }

        private StyledButton AddTacticalPauseBtn(Transform parent, string name, string label, int fontSize, Font font,
            BloodlinesButtonSprites set, bool activeRed, float height, UnityEngine.Events.UnityAction onClick)
        {
            StyledButton sb = BloodlinesUIHelper.CreateButton(parent, name, label, fontSize, font, set, _white, activeRed,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, onClick);
            if (sb.button != null)
            {
                LayoutElement le = sb.button.gameObject.AddComponent<LayoutElement>();
                le.preferredHeight = height;
                le.minHeight = height;
            }
            return sb;
        }

        public void OpenPauseMenu()
        {
            if (_pauseMenuRoot == null || _pauseMenuRoot.activeSelf) return;

            BattleManager mgr = BattleManager.Instance;
            if (mgr != null)
            {
                _capturedPauseMenuState = true;
                _priorPauseMenuPaused = mgr.IsPaused;
                _priorPauseMenuTimeScale = mgr.TimeScale;
                if (mgr.Phase == BattlePhase.Battle)
                    mgr.IsPaused = true;

                bool isCampaign = mgr.IsCampaignBattle;
                bool showRetry = isCampaign && mgr.CanRetryActiveBattle;
                if (_pauseRetryBtn.button != null) _pauseRetryBtn.button.gameObject.SetActive(showRetry);
                if (_pauseRestartBtn.button != null) _pauseRestartBtn.button.gameObject.SetActive(!isCampaign);
                if (_pauseLeaveBtn.label != null)
                    _pauseLeaveBtn.label.text = isCampaign ? "Retreat to Campaign" : "Main Menu";
            }
            else
            {
                _capturedPauseMenuState = false;
            }

            _pauseMenuRoot.SetActive(true);
            _pauseMenuRoot.transform.SetAsLastSibling();
        }

        public void ClosePauseMenu()
        {
            if (_pauseMenuRoot == null || !_pauseMenuRoot.activeSelf) return;
            _pauseMenuRoot.SetActive(false);

            if (_capturedPauseMenuState && BattleManager.Instance != null)
            {
                BattleManager.Instance.TimeScale = _priorPauseMenuTimeScale;
                if (BattleManager.Instance.Phase == BattlePhase.Battle)
                    BattleManager.Instance.IsPaused = _priorPauseMenuPaused;
            }
            _capturedPauseMenuState = false;
        }

        public void TogglePauseMenu()
        {
            if (IsPauseMenuOpen) ClosePauseMenu();
            else OpenPauseMenu();
        }

        private void BuildAudioSettingsModal(Transform root)
        {
            RectTransform modal = BloodlinesUIHelper.CreatePanel(root, "AudioSettingsModal", _theme, _white,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(-280f, -210f), new Vector2(280f, 210f), useMainMenuFrame: true, redOutline: true);
            _settingsModalRoot = modal.gameObject;

            BloodlinesUIHelper.CreateText(modal, "SettingsTitle", "Audio Settings", 34, TextAnchor.MiddleCenter, BloodlinesUIHelper.RedHover,
                new Vector2(0f, 0.78f), new Vector2(1f, 0.96f), Vector2.zero, Vector2.zero,
                _displayFont, FontStyle.Normal, protectOverflow: true);

            BloodlinesUIHelper.CreateCloseButton(modal, _theme, _white, () => _settingsModalRoot.SetActive(false));

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;

            _trackNameText = BloodlinesUIHelper.CreateText(modal, "TrackLabel", "Track: Silverbrook", 16, TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                new Vector2(0.08f, 0.65f), new Vector2(0.66f, 0.76f), Vector2.zero, Vector2.zero,
                _bodyFont, FontStyle.Bold, protectOverflow: true);

            BloodlinesUIHelper.CreateButton(modal, "NextTrackBtn", "Next Track", 14, _bodyFont, b1, _white, false,
                new Vector2(0.68f, 0.65f), new Vector2(0.92f, 0.76f), Vector2.zero, Vector2.zero,
                () => BattleManager.Instance?.Audio?.NextMusicTrack());

            _musicPctText = BloodlinesUIHelper.CreateText(modal, "MusicLbl", "Music Volume: 45%", 16, TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                new Vector2(0.08f, 0.52f), new Vector2(0.78f, 0.61f), Vector2.zero, Vector2.zero,
                _bodyFont, FontStyle.Normal, protectOverflow: true);
            _musicSlider = BloodlinesUIHelper.CreateSlider(modal, "MusicSlider", _theme, _white,
                new Vector2(0.08f, 0.42f), new Vector2(0.78f, 0.51f),
                val => { if (BattleManager.Instance?.Audio != null) BattleManager.Instance.Audio.MusicVolume = val; });
            _musicMuteIcon = CreateSmallIconToggle(modal, "MusicMuteBtn",
                new Vector2(0.82f, 0.41f), new Vector2(0.92f, 0.53f),
                () => { if (BattleManager.Instance?.Audio != null) BattleManager.Instance.Audio.IsMusicMuted = !BattleManager.Instance.Audio.IsMusicMuted; });

            _sfxPctText = BloodlinesUIHelper.CreateText(modal, "SfxLbl", "SFX Volume: 80%", 16, TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                new Vector2(0.08f, 0.30f), new Vector2(0.78f, 0.39f), Vector2.zero, Vector2.zero,
                _bodyFont, FontStyle.Normal, protectOverflow: true);
            _sfxSlider = BloodlinesUIHelper.CreateSlider(modal, "SfxSlider", _theme, _white,
                new Vector2(0.08f, 0.20f), new Vector2(0.78f, 0.29f),
                val => { if (BattleManager.Instance?.Audio != null) BattleManager.Instance.Audio.SfxVolume = val; });
            _sfxMuteIcon = CreateSmallIconToggle(modal, "SfxMuteBtn",
                new Vector2(0.82f, 0.19f), new Vector2(0.92f, 0.31f),
                () => { if (BattleManager.Instance?.Audio != null) BattleManager.Instance.Audio.IsSfxMuted = !BattleManager.Instance.Audio.IsSfxMuted; });

            BloodlinesUIHelper.CreateButton(modal, "ResetAudioBtn", "Reset", 16, _bodyFont, b1, _white, false,
                new Vector2(0.08f, 0.05f), new Vector2(0.47f, 0.15f), Vector2.zero, Vector2.zero,
                () =>
                {
                    ProceduralAudio a = BattleManager.Instance?.Audio;
                    if (a != null) { a.MusicVolume = 0.45f; a.SfxVolume = 0.80f; a.IsMuted = false; }
                });

            BloodlinesUIHelper.CreateButton(modal, "CloseAudioBtn", "Apply", 20, _displayFont, b3, _white, true,
                new Vector2(0.53f, 0.05f), new Vector2(0.92f, 0.15f), Vector2.zero, Vector2.zero,
                () => _settingsModalRoot.SetActive(false));

            _settingsModalRoot.SetActive(false);
        }

        private void RefreshAudioSettingsModal(BattleManager mgr)
        {
            if (_settingsModalRoot == null || !_settingsModalRoot.activeSelf || mgr.Audio == null) return;

            ProceduralAudio audio = mgr.Audio;
            _trackNameText.text = $"Track: {audio.CurrentTrackName}";
            _musicSlider.SetValueWithoutNotify(audio.MusicVolume);
            _sfxSlider.SetValueWithoutNotify(audio.SfxVolume);

            _musicPctText.text = audio.IsMusicMuted
                ? "Music volume: muted"
                : $"Music volume: {Mathf.RoundToInt(audio.MusicVolume * 100f)}%";
            _sfxPctText.text = audio.IsSfxMuted
                ? "SFX volume: muted"
                : $"SFX volume: {Mathf.RoundToInt(audio.SfxVolume * 100f)}%";

            if (_theme != null)
            {
                _musicMuteIcon.sprite = audio.IsMusicMuted ? _theme.soundOffGrey : _theme.soundOnRed;
                _sfxMuteIcon.sprite = audio.IsSfxMuted ? _theme.soundOffGrey : _theme.soundOnRed;
            }
        }
    }
}
