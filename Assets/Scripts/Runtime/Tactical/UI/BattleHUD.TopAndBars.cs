using UnityEngine;
using UnityEngine.UI;

namespace WarGame
{
    public partial class BattleHUD
    {
        // Top bar
        private Text _phaseText;
        private Text _clockText;
        private Text _tallyText;
        private StyledButton _pauseBtn;
        private StyledButton _speed05Btn;
        private StyledButton _speed1Btn;
        private StyledButton _speed2Btn;
        private Image _muteIconImg;
        private GameObject _topMenuBtnObj;
        private GameObject _topNewFieldBtnObj;
        private GameObject _topRestartBtnObj;
        private StyledButton _topCampaignReturnBtn;

        // Live Balance-of-Power Bar (slim top-center)
        private GameObject _bopBarRoot;
        private Image _bopPlayerFill;
        private Text _bopLabel;

        // Thin non-blocking Auto-Pause Top Banner
        private GameObject _autoPauseBannerRoot;
        private Text _autoPauseBannerText;
        private StyledButton _autoPauseStartBtn;

        private void BuildTopBar(Transform root)
        {
            RectTransform bar = BloodlinesUIHelper.CreatePanel(root, "TopBar", _theme, _white,
                new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(6f, -60f), new Vector2(-6f, -4f), useMainMenuFrame: false);

            _phaseText = BloodlinesUIHelper.CreateText(bar, "PhaseText", "Deployment Phase", 26, TextAnchor.MiddleLeft, BloodlinesUIHelper.RedHover,
                new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(18f, 0f), new Vector2(300f, 0f),
                _displayFont, FontStyle.Normal);

            _clockText = BloodlinesUIHelper.CreateText(bar, "ClockText", "00:00", 22, TextAnchor.MiddleCenter, BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(300f, 0f), new Vector2(390f, 0f),
                _bodyFont, FontStyle.Bold);

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;

            _pauseBtn = BloodlinesUIHelper.CreateButton(bar, "PauseBtn", "||", 16, _bodyFont, b1, _white, false,
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(400f, -20f), new Vector2(462f, 20f),
                () => BattleManager.Instance?.ToggleBattlePause());

            _speed05Btn = BloodlinesUIHelper.CreateButton(bar, "Spd05", "0.5x", 15, _bodyFont, b1, _white, false,
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(468f, -20f), new Vector2(530f, 20f),
                () => { if (BattleManager.Instance != null) { BattleManager.Instance.TimeScale = 0.5f; BattleManager.Instance.DismissAutoPauseBannerAndResume(); } });

            _speed1Btn = BloodlinesUIHelper.CreateButton(bar, "Spd1", "1x", 15, _bodyFont, b1, _white, false,
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(536f, -20f), new Vector2(592f, 20f),
                () => { if (BattleManager.Instance != null) { BattleManager.Instance.TimeScale = 1f; BattleManager.Instance.DismissAutoPauseBannerAndResume(); } });

            _speed2Btn = BloodlinesUIHelper.CreateButton(bar, "Spd2", "2x", 15, _bodyFont, b1, _white, false,
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(598f, -20f), new Vector2(654f, 20f),
                () => { if (BattleManager.Instance != null) { BattleManager.Instance.TimeScale = 2f; BattleManager.Instance.DismissAutoPauseBannerAndResume(); } });

            _tallyText = BloodlinesUIHelper.CreateText(bar, "TallyText", "Ours: 7/7  |  Enemy: 7/7", 19, TextAnchor.MiddleCenter, BloodlinesUIHelper.MainWhite,
                new Vector2(0.5f, 0f), new Vector2(0.5f, 1f), new Vector2(-170f, 0f), new Vector2(150f, 0f),
                _bodyFont, FontStyle.Bold);

            BloodlinesUIHelper.CreateButton(bar, "CmdBtn", "Commander", 15, _bodyFont, b1, _white, false,
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-636f, -20f), new Vector2(-516f, 20f),
                () => _camCtrl?.FocusOnCommander());

            BloodlinesUIHelper.CreateButton(bar, "OptionsTopBtn", "Options", 15, _bodyFont, b1, _white, false,
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-508f, -20f), new Vector2(-422f, 20f),
                () =>
                {
                    if (OptionsMenuUI.Instance != null) OptionsMenuUI.Instance.Open();
                    else ToggleAudioSettings();
                });

            GameObject muteGo = new GameObject("MuteIconBtn");
            muteGo.transform.SetParent(bar, false);
            RectTransform muteRt = muteGo.AddComponent<RectTransform>();
            muteRt.anchorMin = new Vector2(1f, 0.5f);
            muteRt.anchorMax = new Vector2(1f, 0.5f);
            muteRt.offsetMin = new Vector2(-414f, -20f);
            muteRt.offsetMax = new Vector2(-374f, 20f);
            _muteIconImg = muteGo.AddComponent<Image>();
            _muteIconImg.sprite = _theme != null && _theme.soundOnRed != null ? _theme.soundOnRed : _white;
            _muteIconImg.preserveAspect = true;
            Button muteBtn = muteGo.AddComponent<Button>();
            muteBtn.targetGraphic = _muteIconImg;
            muteBtn.onClick.AddListener(() =>
            {
                BattleManager mgr = BattleManager.Instance;
                if (mgr != null && mgr.Audio != null) mgr.Audio.IsMuted = !mgr.Audio.IsMuted;
            });
            muteGo.AddComponent<UIButtonSound>();

            StyledButton topMenuBtn = BloodlinesUIHelper.CreateButton(bar, "MenuBtn", "Menu", 15, _bodyFont, b1, _white, false,
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-366f, -20f), new Vector2(-272f, 20f),
                () =>
                {
                    _modalDismissed = false;
                    BattleManager.Instance?.OpenMainMenu();
                });
            _topMenuBtnObj = topMenuBtn.button.gameObject;

            StyledButton topNewFieldBtn = BloodlinesUIHelper.CreateButton(bar, "NewFieldBtn", "New Field", 15, _bodyFont, b1, _white, false,
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-264f, -21f), new Vector2(-146f, 21f),
                () =>
                {
                    _modalDismissed = false;
                    BattleManager.Instance?.SetupNewBattle(newMap: true);
                });
            _topNewFieldBtnObj = topNewFieldBtn.button.gameObject;

            StyledButton topRestartBtn = BloodlinesUIHelper.CreateButton(bar, "RestartBtn", "Restart", 16, _bodyFont, b3, _white, true,
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-138f, -21f), new Vector2(-14f, 21f),
                () =>
                {
                    _modalDismissed = false;
                    BattleManager.Instance?.SetupNewBattle(newMap: false);
                });
            _topRestartBtnObj = topRestartBtn.button.gameObject;

            _topCampaignReturnBtn = BloodlinesUIHelper.CreateButton(bar, "CampaignReturnTopBtn", "Retreat to Map", 16, _bodyFont, b3, _white, true,
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-232f, -21f), new Vector2(-14f, 21f),
                () =>
                {
                    _modalDismissed = false;
                    BattleManager.Instance?.CompleteCampaignBattleAndReturn();
                });
            _topCampaignReturnBtn.button.gameObject.SetActive(false);
        }

        private void BuildBalanceOfPowerBar(Transform root)
        {
            _bopBarRoot = new GameObject("BalanceOfPowerBar");
            _bopBarRoot.transform.SetParent(root, false);
            RectTransform rt = _bopBarRoot.AddComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 1f);
            rt.anchorMax = new Vector2(0.5f, 1f);
            rt.offsetMin = new Vector2(-210f, -86f);
            rt.offsetMax = new Vector2(210f, -66f);

            Image frameBg = _bopBarRoot.AddComponent<Image>();
            frameBg.sprite = _white;
            frameBg.color = new Color(0.06f, 0.05f, 0.05f, 0.90f);
            frameBg.raycastTarget = false;

            GameObject barBg = new GameObject("BopEnemyBg");
            barBg.transform.SetParent(rt, false);
            RectTransform bRt = barBg.AddComponent<RectTransform>();
            bRt.anchorMin = Vector2.zero;
            bRt.anchorMax = Vector2.one;
            bRt.offsetMin = new Vector2(2f, 2f);
            bRt.offsetMax = new Vector2(-2f, -2f);
            Image enemyImg = barBg.AddComponent<Image>();
            enemyImg.sprite = _white;
            enemyImg.color = new Color(0.68f, 0.16f, 0.14f, 0.95f);
            enemyImg.raycastTarget = false;

            GameObject fillGo = new GameObject("BopPlayerFill");
            fillGo.transform.SetParent(bRt, false);
            RectTransform fRt = fillGo.AddComponent<RectTransform>();
            fRt.anchorMin = Vector2.zero;
            fRt.anchorMax = Vector2.one;
            fRt.offsetMin = Vector2.zero;
            fRt.offsetMax = Vector2.zero;
            _bopPlayerFill = fillGo.AddComponent<Image>();
            _bopPlayerFill.sprite = _white;
            _bopPlayerFill.type = Image.Type.Filled;
            _bopPlayerFill.fillMethod = Image.FillMethod.Horizontal;
            _bopPlayerFill.fillOrigin = (int)Image.OriginHorizontal.Left;
            _bopPlayerFill.fillAmount = 0.5f;
            _bopPlayerFill.color = new Color(0.24f, 0.56f, 0.84f, 0.98f);
            _bopPlayerFill.raycastTarget = false;

            GameObject tickGo = new GameObject("BopMidTick");
            tickGo.transform.SetParent(bRt, false);
            RectTransform tRt = tickGo.AddComponent<RectTransform>();
            tRt.anchorMin = new Vector2(0.5f, 0f);
            tRt.anchorMax = new Vector2(0.5f, 1f);
            tRt.offsetMin = new Vector2(-1f, 0f);
            tRt.offsetMax = new Vector2(1f, 0f);
            Image tickImg = tickGo.AddComponent<Image>();
            tickImg.sprite = _white;
            tickImg.color = BloodlinesUIHelper.GoldAccent;
            tickImg.raycastTarget = false;

            _bopLabel = BloodlinesUIHelper.CreateText(bRt, "BopLabel", "50%  •  Balance of Power  •  50%", 11,
                TextAnchor.MiddleCenter, BloodlinesUIHelper.MainWhite,
                Vector2.zero, Vector2.one, new Vector2(6f, 0f), new Vector2(-6f, 0f),
                _bodyFont, FontStyle.Bold);
            _bopLabel.raycastTarget = false;
            _bopLabel.resizeTextForBestFit = true;
            _bopLabel.resizeTextMinSize = 9;
            _bopLabel.resizeTextMaxSize = 12;
            FontSizeScaler.Attach(_bopLabel, 11);
        }

        private void BuildAutoPauseBanner(Transform root)
        {
            _autoPauseBannerRoot = new GameObject("AutoPauseBanner");
            _autoPauseBannerRoot.transform.SetParent(root, false);
            RectTransform rt = _autoPauseBannerRoot.AddComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 1f);
            rt.anchorMax = new Vector2(0.5f, 1f);
            rt.offsetMin = new Vector2(-390f, -126f);
            rt.offsetMax = new Vector2(390f, -92f);

            Image bg = _autoPauseBannerRoot.AddComponent<Image>();
            bg.sprite = _white;
            bg.color = new Color(0.08f, 0.06f, 0.05f, 0.88f);
            bg.raycastTarget = false;

            // Subtle gold top/bottom hairline for readability without blocking map clicks.
            GameObject topLine = new GameObject("TopGoldLine");
            topLine.transform.SetParent(rt, false);
            RectTransform tlRt = topLine.AddComponent<RectTransform>();
            tlRt.anchorMin = new Vector2(0f, 1f);
            tlRt.anchorMax = Vector2.one;
            tlRt.offsetMin = new Vector2(0f, -2f);
            tlRt.offsetMax = Vector2.zero;
            Image tlImg = topLine.AddComponent<Image>();
            tlImg.sprite = _white;
            tlImg.color = BloodlinesUIHelper.GoldAccent;
            tlImg.raycastTarget = false;

            _autoPauseBannerText = BloodlinesUIHelper.CreateText(rt, "AutoPauseBannerText",
                "PAUSED — Inspect terrain & issue orders · [Space] to start", 14,
                TextAnchor.MiddleCenter, BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 0f), new Vector2(0.84f, 1f), new Vector2(12f, 2f), new Vector2(-6f, -2f),
                _bodyFont, FontStyle.Bold);
            _autoPauseBannerText.raycastTarget = false;
            _autoPauseBannerText.resizeTextForBestFit = true;
            _autoPauseBannerText.resizeTextMinSize = 10;
            _autoPauseBannerText.resizeTextMaxSize = 14;
            FontSizeScaler.Attach(_autoPauseBannerText, 14);

            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;
            _autoPauseStartBtn = BloodlinesUIHelper.CreateButton(rt, "AutoPauseStartBtn", "Start", 14,
                _bodyFont, b3, _white, true,
                new Vector2(0.85f, 0.12f), new Vector2(0.985f, 0.88f), Vector2.zero, Vector2.zero,
                () => BattleManager.Instance?.DismissAutoPauseBannerAndResume());
            FontSizeScaler.Attach(_autoPauseStartBtn.label, 14);

            _autoPauseBannerRoot.SetActive(false);
        }

        private void RefreshTopBar(BattleManager mgr)
        {
            _phaseText.text = mgr.Phase == BattlePhase.Deployment ? "Deployment Phase"
                : mgr.Phase == BattlePhase.Battle ? (mgr.IsPaused ? "Battle (Paused)" : "Battle Joined")
                : mgr.Phase == BattlePhase.Victory ? "Victory" : "Defeat";

            int mins = Mathf.FloorToInt(mgr.BattleTime / 60f);
            int secs = Mathf.FloorToInt(mgr.BattleTime % 60f);
            _clockText.text = $"{mins:00}:{secs:00}";

            int pActive = mgr.CountActiveCombatSquads(Faction.Player);
            int pTotal = mgr.CountTotalCombatSquads(Faction.Player);
            int eActive = mgr.CountActiveCombatSquads(Faction.Enemy);
            int eTotal = mgr.CountTotalCombatSquads(Faction.Enemy);
            _tallyText.text = $"Ours: {pActive}/{pTotal}  |  Enemy: {eActive}/{eTotal}";

            BloodlinesUIHelper.SetButtonActiveStyle(_pauseBtn, _white, mgr.IsPaused);
            if (_pauseBtn.label != null) _pauseBtn.label.text = mgr.IsPaused ? "Play" : "||";
            BloodlinesUIHelper.SetButtonActiveStyle(_speed05Btn, _white, Mathf.Approximately(mgr.TimeScale, 0.5f) && !mgr.IsPaused);
            BloodlinesUIHelper.SetButtonActiveStyle(_speed1Btn, _white, Mathf.Approximately(mgr.TimeScale, 1f) && !mgr.IsPaused);
            BloodlinesUIHelper.SetButtonActiveStyle(_speed2Btn, _white, Mathf.Approximately(mgr.TimeScale, 2f) && !mgr.IsPaused);

            if (mgr.Audio != null && _theme != null)
            {
                _muteIconImg.sprite = mgr.Audio.IsMuted ? _theme.soundOffRed : _theme.soundOnRed;
            }

            bool isCampaign = mgr.IsCampaignBattle;
            if (_topMenuBtnObj != null) _topMenuBtnObj.SetActive(!isCampaign);
            if (_topNewFieldBtnObj != null) _topNewFieldBtnObj.SetActive(!isCampaign);
            if (_topRestartBtnObj != null) _topRestartBtnObj.SetActive(!isCampaign);
            if (_topCampaignReturnBtn.button != null)
            {
                _topCampaignReturnBtn.button.gameObject.SetActive(isCampaign);
                if (isCampaign && _topCampaignReturnBtn.label != null)
                {
                    _topCampaignReturnBtn.label.text = (mgr.Phase == BattlePhase.Victory || mgr.Phase == BattlePhase.Defeat)
                        ? "Return to Map"
                        : "Retreat to Map";
                }
            }
        }

        private void RefreshBalanceOfPowerBar(BattleManager mgr)
        {
            if (_bopBarRoot == null) return;
            bool show = mgr.Phase == BattlePhase.Deployment || mgr.Phase == BattlePhase.Battle;
            _bopBarRoot.SetActive(show);
            if (!show) return;

            float pPow = mgr.ComputeLiveArmyPower(Faction.Player);
            float ePow = mgr.ComputeLiveArmyPower(Faction.Enemy);
            float sum = Mathf.Max(1f, pPow + ePow);
            float share = Mathf.Clamp01(pPow / sum);
            if (_bopPlayerFill != null) _bopPlayerFill.fillAmount = share;
            if (_bopLabel != null)
            {
                int pPct = Mathf.RoundToInt(share * 100f);
                _bopLabel.text = $"{pPct}%  •  Balance of Power  •  {100 - pPct}%";
            }
        }

        private void RefreshAutoPauseBanner(BattleManager mgr)
        {
            if (_autoPauseBannerRoot == null) return;
            bool show = mgr.Phase == BattlePhase.Battle && mgr.IsPaused && mgr.ShowAutoPauseBanner;
            _autoPauseBannerRoot.SetActive(show);
        }
    }
}
