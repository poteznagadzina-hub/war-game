using UnityEngine;
using UnityEngine.UI;

namespace WarGame
{
    public partial class BattleHUD
    {
        // Outcome Modal
        private GameObject _outcomeModalRoot;
        private Text _modalTitle;
        private Text _modalBody;
        private GameObject _outcomeMenuBtnObj;
        private GameObject _outcomePlayAgainBtnObj;
        private StyledButton _outcomeRetryBtn;
        private StyledButton _returnToWorldMapBtn;

        private void BuildOutcomeModal(Transform root)
        {
            RectTransform modal = BloodlinesUIHelper.CreatePanel(root, "OutcomeModal", _theme, _white,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(-340f, -230f), new Vector2(340f, 230f), useMainMenuFrame: true, redOutline: true);
            _outcomeModalRoot = modal.gameObject;

            BloodlinesUIHelper.CreateCloseButton(modal, _theme, _white, () => _modalDismissed = true);

            _modalTitle = BloodlinesUIHelper.CreateText(modal, "ModalTitle", "Victory", 44, TextAnchor.MiddleCenter, BloodlinesUIHelper.RedHover,
                new Vector2(0f, 0.74f), new Vector2(1f, 0.95f), Vector2.zero, Vector2.zero,
                _displayFont, FontStyle.Normal, protectOverflow: true);

            BloodlinesUIHelper.CreateScrollView(modal, "ModalBodyScroll", 2f,
                new Vector2(0.06f, 0.23f), new Vector2(0.94f, 0.74f), Vector2.zero, Vector2.zero,
                out RectTransform bodyScrollContent);
            VerticalLayoutGroup bodyVlg = bodyScrollContent.GetComponent<VerticalLayoutGroup>();
            if (bodyVlg != null) bodyVlg.childControlHeight = true;

            _modalBody = BloodlinesUIHelper.CreateText(bodyScrollContent, "ModalBody", "", 16, TextAnchor.UpperCenter, BloodlinesUIHelper.MainWhite,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                _bodyFont, FontStyle.Normal);
            _modalBody.horizontalOverflow = HorizontalWrapMode.Wrap;
            _modalBody.verticalOverflow = VerticalWrapMode.Overflow;

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;

            BloodlinesUIHelper.CreateButton(modal, "InspectBtn", "Inspect Field", 14, _bodyFont, b1, _white, false,
                new Vector2(0.04f, 0.06f), new Vector2(0.24f, 0.20f), Vector2.zero, Vector2.zero,
                () => _modalDismissed = true);

            BloodlinesUIHelper.CreateButton(modal, "OutcomeSkillBtn", "Skill Tree", 14, _bodyFont, b1, _white, false,
                new Vector2(0.255f, 0.06f), new Vector2(0.455f, 0.20f), Vector2.zero, Vector2.zero,
                () =>
                {
                    if (BattleManager.Instance != null)
                        BattleManager.Instance.OpenSkillTree(BattleManager.Instance.Phase);
                });

            StyledButton menuOutBtn = BloodlinesUIHelper.CreateButton(modal, "MenuOutBtn", "Main Menu", 14, _bodyFont, b1, _white, false,
                new Vector2(0.47f, 0.06f), new Vector2(0.68f, 0.20f), Vector2.zero, Vector2.zero,
                () =>
                {
                    _modalDismissed = false;
                    BattleManager.Instance?.OpenMainMenu();
                });
            _outcomeMenuBtnObj = menuOutBtn.button.gameObject;

            StyledButton playAgainBtn = BloodlinesUIHelper.CreateButton(modal, "PlayAgainBtn", "Play Again", 20, _displayFont, b3, _white, true,
                new Vector2(0.695f, 0.06f), new Vector2(0.96f, 0.20f), Vector2.zero, Vector2.zero,
                () =>
                {
                    _modalDismissed = false;
                    BattleManager.Instance?.SetupNewBattle(newMap: true);
                });
            _outcomePlayAgainBtnObj = playAgainBtn.button.gameObject;

            _outcomeRetryBtn = BloodlinesUIHelper.CreateButton(modal, "OutcomeRetryBtn", "Retry Battle", 16, _displayFont, b1, _white, false,
                new Vector2(0.47f, 0.06f), new Vector2(0.69f, 0.20f), Vector2.zero, Vector2.zero,
                () =>
                {
                    _modalDismissed = false;
                    BattleManager.Instance?.RetryActiveCampaignBattle();
                });
            FontSizeScaler.Attach(_outcomeRetryBtn.label, 16);
            _outcomeRetryBtn.button.gameObject.SetActive(false);

            _returnToWorldMapBtn = BloodlinesUIHelper.CreateButton(modal, "ReturnToWorldMapBtn", "Continue to Campaign", 19, _displayFont, b3, _white, true,
                new Vector2(0.47f, 0.06f), new Vector2(0.96f, 0.20f), Vector2.zero, Vector2.zero,
                () =>
                {
                    _modalDismissed = false;
                    BattleManager.Instance?.CompleteCampaignBattleAndReturn();
                });
            FontSizeScaler.Attach(_returnToWorldMapBtn.label, 19);
            _returnToWorldMapBtn.button.gameObject.SetActive(false);

            _outcomeModalRoot.SetActive(false);
        }

        private void RefreshOutcomeModal(BattleManager mgr)
        {
            bool show = (mgr.Phase == BattlePhase.Victory || mgr.Phase == BattlePhase.Defeat) && !_modalDismissed;
            _outcomeModalRoot.SetActive(show);
            if (!show) return;

            _modalTitle.text = mgr.Phase == BattlePhase.Victory ? "Victory" : "Defeat";
            _modalTitle.color = mgr.Phase == BattlePhase.Victory
                ? new Color(0.85f, 0.80f, 0.52f, 1f)
                : BloodlinesUIHelper.RedHover;

            int mins = Mathf.FloorToInt(mgr.BattleTime / 60f);
            int secs = Mathf.FloorToInt(mgr.BattleTime % 60f);
            int pActive = mgr.CountActiveCombatSquads(Faction.Player);
            int pTotal = mgr.CountTotalCombatSquads(Faction.Player);
            int eActive = mgr.CountActiveCombatSquads(Faction.Enemy);
            int eTotal = mgr.CountTotalCombatSquads(Faction.Enemy);

            bool isCampaign = mgr.IsCampaignBattle;
            bool showRetry = isCampaign && mgr.CanRetryActiveBattle;
            if (_outcomeMenuBtnObj != null) _outcomeMenuBtnObj.SetActive(!isCampaign);
            if (_outcomePlayAgainBtnObj != null) _outcomePlayAgainBtnObj.SetActive(!isCampaign);
            if (_outcomeRetryBtn.button != null) _outcomeRetryBtn.button.gameObject.SetActive(showRetry);

            if (_returnToWorldMapBtn.button != null)
            {
                _returnToWorldMapBtn.button.gameObject.SetActive(isCampaign);
                RectTransform rRt = _returnToWorldMapBtn.button.GetComponent<RectTransform>();
                if (rRt != null)
                {
                    rRt.anchorMin = new Vector2(showRetry ? 0.705f : 0.47f, 0.06f);
                    rRt.anchorMax = new Vector2(0.96f, 0.20f);
                }
            }

            string titleLine = isCampaign && !string.IsNullOrEmpty(mgr.ActiveCampaignBattle.battleTitle)
                ? $"{mgr.ActiveCampaignBattle.battleTitle}\n"
                : "";

            string spLine = mgr.LastBattlePointsAwarded > 0 && mgr.Skills != null
                ? $"Skill Points Pending: +{mgr.LastBattlePointsAwarded} SP  (Available: {mgr.Skills.AvailablePoints} SP)\n\n"
                : "";

            _modalBody.text =
                titleLine +
                $"Battle Duration: {mins:00}:{secs:00}\n\n" +
                spLine +
                $"Your Combat Squads Intact: {pActive} / {pTotal}\n" +
                $"Enemy Combat Squads Intact: {eActive} / {eTotal}\n\n" +
                $"Couriers Sent: {mgr.Couriers.PlayerCouriersSent}  |  Delivered: {mgr.Couriers.PlayerCouriersDelivered}\n" +
                $"Couriers Lost: {mgr.Couriers.PlayerCouriersIntercepted}  |  Enemy Riders Intercepted: {mgr.Couriers.EnemyCouriersIntercepted}\n\n" +
                (isCampaign
                    ? "Proceed to the Campaign summary to review and commit casualties, honors, and spoils."
                    : "Fog of War is lifted so you may inspect the battlefield.");
        }
    }
}
