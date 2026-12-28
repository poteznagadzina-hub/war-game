using UnityEngine;
using UnityEngine.UI;

namespace WarGame
{
    public partial class BattleHUD
    {
        // Top bar
        private Text _phaseText;
        private Text _clockText;
        private StyledButton _pauseBtn;
        private StyledButton _speed05Btn;
        private StyledButton _speed1Btn;
        private StyledButton _speed2Btn;
        private Image _muteIconImg;
        private GameObject _topMenuBtnObj;
        private GameObject _topNewFieldBtnObj;
        private GameObject _topRestartBtnObj;
        private StyledButton _topCampaignReturnBtn;

        // Live Balance-of-Power Bar (slim top-center, includes squad tally)
        private GameObject _bopBarRoot;
        private Image _bopPlayerFill;
        private Text _bopLabel;

        // Thin non-blocking Auto-Pause Top Banner
        private GameObject _autoPauseBannerRoot;
        private Text _autoPauseBannerText;
        private StyledButton _autoPauseStartBtn;

        private static void SetTopLayoutElement(GameObject go, float minW, float prefW, float flexW = 0f)
        {
            if (go == null) return;
            LayoutElement le = go.GetComponent<LayoutElement>();
            if (le == null) le = go.AddComponent<LayoutElement>();
            le.minWidth = minW;
            le.preferredWidth = prefW;
            le.flexibleWidth = flexW;
        }

        private void BuildTopBar(Transform root)
        {
            RectTransform bar = BloodlinesUIHelper.CreatePanel(root, "TopBar", _theme, _white,
                new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(6f, -58f), new Vector2(-6f, -4f), useMainMenuFrame: false);

            // Left zone: Phase, Clock, Pause & Speed controls
            GameObject leftGo = new GameObject("TopBarLeft");
            leftGo.transform.SetParent(bar, false);
            RectTransform leftRt = leftGo.AddComponent<RectTransform>();
            leftRt.anchorMin = new Vector2(0f, 0f);
            leftRt.anchorMax = new Vector2(0.44f, 1f);
            leftRt.offsetMin = Vector2.zero;
            leftRt.offsetMax = Vector2.zero;

            HorizontalLayoutGroup leftHlg = leftGo.AddComponent<HorizontalLayoutGroup>();
            leftHlg.padding = new RectOffset(10, 6, 6, 6);
            leftHlg.spacing = 6f;
            leftHlg.childAlignment = TextAnchor.MiddleLeft;
            leftHlg.childControlWidth = true;
            leftHlg.childControlHeight = true;
            leftHlg.childForceExpandWidth = false;
            leftHlg.childForceExpandHeight = true;

            _phaseText = BloodlinesUIHelper.CreateText(leftRt, "PhaseText", "Deployment Phase", 22, TextAnchor.MiddleLeft, BloodlinesUIHelper.RedHover,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                _displayFont, FontStyle.Normal, protectOverflow: true);
            SetTopLayoutElement(_phaseText.gameObject, 105f, 190f, 1f);

            _clockText = BloodlinesUIHelper.CreateText(leftRt, "ClockText", "00:00", 19, TextAnchor.MiddleCenter, BloodlinesUIHelper.MainWhite,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                _bodyFont, FontStyle.Bold, protectOverflow: true);
            SetTopLayoutElement(_clockText.gameObject, 58f, 68f);

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;

            _pauseBtn = BloodlinesUIHelper.CreateButton(leftRt, "PauseBtn", "||", 15, _bodyFont, b1, _white, false,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                () => BattleManager.Instance?.ToggleBattlePause());
            SetTopLayoutElement(_pauseBtn.button.gameObject, 44f, 50f);

            _speed05Btn = BloodlinesUIHelper.CreateButton(leftRt, "Spd05", "0.5x", 14, _bodyFont, b1, _white, false,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                () => { if (BattleManager.Instance != null) { BattleManager.Instance.TimeScale = 0.5f; BattleManager.Instance.DismissAutoPauseBannerAndResume(); } });
            SetTopLayoutElement(_speed05Btn.button.gameObject, 44f, 50f);

            _speed1Btn = BloodlinesUIHelper.CreateButton(leftRt, "Spd1", "1x", 14, _bodyFont, b1, _white, false,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                () => { if (BattleManager.Instance != null) { BattleManager.Instance.TimeScale = 1f; BattleManager.Instance.DismissAutoPauseBannerAndResume(); } });
            SetTopLayoutElement(_speed1Btn.button.gameObject, 38f, 44f);

            _speed2Btn = BloodlinesUIHelper.CreateButton(leftRt, "Spd2", "2x", 14, _bodyFont, b1, _white, false,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                () => { if (BattleManager.Instance != null) { BattleManager.Instance.TimeScale = 2f; BattleManager.Instance.DismissAutoPauseBannerAndResume(); } });
            SetTopLayoutElement(_speed2Btn.button.gameObject, 38f, 44f);

            // Right zone: Commander, Options, Mute, Menu/NewField/Restart (or Campaign Return)
            GameObject rightGo = new GameObject("TopBarRight");
            rightGo.transform.SetParent(bar, false);
            RectTransform rightRt = rightGo.AddComponent<RectTransform>();
            rightRt.anchorMin = new Vector2(0.45f, 0f);
            rightRt.anchorMax = new Vector2(1f, 1f);
            rightRt.offsetMin = Vector2.zero;
            rightRt.offsetMax = Vector2.zero;

            HorizontalLayoutGroup rightHlg = rightGo.AddComponent<HorizontalLayoutGroup>();
            rightHlg.padding = new RectOffset(6, 10, 6, 6);
            rightHlg.spacing = 6f;
            rightHlg.childAlignment = TextAnchor.MiddleRight;
            rightHlg.childControlWidth = true;
            rightHlg.childControlHeight = true;
            rightHlg.childForceExpandWidth = false;
            rightHlg.childForceExpandHeight = true;

            StyledButton cmdBtn = BloodlinesUIHelper.CreateButton(rightRt, "CmdBtn", "Commander", 14, _bodyFont, b1, _white, false,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                () => _camCtrl?.FocusOnCommander());
            SetTopLayoutElement(cmdBtn.button.gameObject, 84f, 102f);

            StyledButton optionsTopBtn = BloodlinesUIHelper.CreateButton(rightRt, "OptionsTopBtn", "Options", 14, _bodyFont, b1, _white, false,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                () =>
                {
                    if (OptionsMenuUI.Instance != null) OptionsMenuUI.Instance.Open();
                    else ToggleAudioSettings();
                });
            SetTopLayoutElement(optionsTopBtn.button.gameObject, 68f, 82f);

            GameObject muteGo = new GameObject("MuteIconBtn");
            muteGo.transform.SetParent(rightRt, false);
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
            SetTopLayoutElement(muteGo, 34f, 36f);

            StyledButton topMenuBtn = BloodlinesUIHelper.CreateButton(rightRt, "MenuBtn", "Menu", 14, _bodyFont, b1, _white, false,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                () =>
                {
                    _modalDismissed = false;
                    BattleManager.Instance?.OpenMainMenu();
                });
            _topMenuBtnObj = topMenuBtn.button.gameObject;
            SetTopLayoutElement(_topMenuBtnObj, 60f, 74f);

            StyledButton topNewFieldBtn = BloodlinesUIHelper.CreateButton(rightRt, "NewFieldBtn", "New Field", 14, _bodyFont, b1, _white, false,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                () =>
                {
                    _modalDismissed = false;
                    BattleManager.Instance?.SetupNewBattle(newMap: true);
                });
            _topNewFieldBtnObj = topNewFieldBtn.button.gameObject;
            SetTopLayoutElement(_topNewFieldBtnObj, 82f, 96f);

            StyledButton topRestartBtn = BloodlinesUIHelper.CreateButton(rightRt, "RestartBtn", "Restart", 15, _bodyFont, b3, _white, true,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                () =>
                {
                    _modalDismissed = false;
                    BattleManager.Instance?.SetupNewBattle(newMap: false);
                });
            _topRestartBtnObj = topRestartBtn.button.gameObject;
            SetTopLayoutElement(_topRestartBtnObj, 72f, 86f);

            _topCampaignReturnBtn = BloodlinesUIHelper.CreateButton(rightRt, "CampaignReturnTopBtn", "Retreat to Map", 15, _bodyFont, b3, _white, true,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                () =>
                {
                    _modalDismissed = false;
                    BattleManager.Instance?.CompleteCampaignBattleAndReturn();
                });
            SetTopLayoutElement(_topCampaignReturnBtn.button.gameObject, 144f, 174f);
            _topCampaignReturnBtn.button.gameObject.SetActive(false);
        }

        private void BuildBalanceOfPowerBar(Transform root)
        {
            _bopBarRoot = new GameObject("BalanceOfPowerBar");
            _bopBarRoot.transform.SetParent(root, false);
            RectTransform rt = _bopBarRoot.AddComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 1f);
            rt.anchorMax = new Vector2(0.5f, 1f);
            rt.offsetMin = new Vector2(-260f, -88f);
            rt.offsetMax = new Vector2(260f, -62f);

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

            _bopLabel = BloodlinesUIHelper.CreateText(bRt, "BopLabel", "Ours 0/0 (50%)  •  Balance of Power  •  (50%) Enemy 0/0", 12,
                TextAnchor.MiddleCenter, BloodlinesUIHelper.MainWhite,
                Vector2.zero, Vector2.one, new Vector2(8f, 0f), new Vector2(-8f, 0f),
                _bodyFont, FontStyle.Bold, protectOverflow: true);
            _bopLabel.raycastTarget = false;
            _bopLabel.resizeTextForBestFit = true;
            _bopLabel.resizeTextMinSize = 9;
            _bopLabel.resizeTextMaxSize = 13;
        }

        private void BuildAutoPauseBanner(Transform root)
        {
            _autoPauseBannerRoot = new GameObject("AutoPauseBanner");
            _autoPauseBannerRoot.transform.SetParent(root, false);
            RectTransform rt = _autoPauseBannerRoot.AddComponent<RectTransform>();
            // Clamped between LeftRoster (6..274) and RightPanel (W-300..W-6) so it never overlaps at any aspect/scale.
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.offsetMin = new Vector2(282f, -126f);
            rt.offsetMax = new Vector2(-308f, -92f);

            Image bg = _autoPauseBannerRoot.AddComponent<Image>();
            bg.sprite = _white;
            bg.color = new Color(0.08f, 0.06f, 0.05f, 0.88f);
            bg.raycastTarget = false;

            // Subtle gold top hairline for readability without blocking map clicks.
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
                _bodyFont, FontStyle.Bold, protectOverflow: true);
            _autoPauseBannerText.raycastTarget = false;
            _autoPauseBannerText.resizeTextForBestFit = true;
            _autoPauseBannerText.resizeTextMinSize = 10;
            _autoPauseBannerText.resizeTextMaxSize = 14;

            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;
            _autoPauseStartBtn = BloodlinesUIHelper.CreateButton(rt, "AutoPauseStartBtn", "Start", 14,
                _bodyFont, b3, _white, true,
                new Vector2(0.85f, 0.12f), new Vector2(0.985f, 0.88f), Vector2.zero, Vector2.zero,
                () => BattleManager.Instance?.DismissAutoPauseBannerAndResume());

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
                int pActive = mgr.CountActiveCombatSquads(Faction.Player);
                int pTotal = mgr.CountTotalCombatSquads(Faction.Player);
                int eActive = mgr.CountActiveCombatSquads(Faction.Enemy);
                int eTotal = mgr.CountTotalCombatSquads(Faction.Enemy);
                _bopLabel.text = $"Ours {pActive}/{pTotal} ({pPct}%)  •  Balance of Power  •  ({100 - pPct}%) Enemy {eActive}/{eTotal}";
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
