using UnityEngine;
using WarGame.Campaign;

namespace WarGame
{
    public partial class BattleHUD
    {
        private TutorialStateTracker _battleTutorialTracker;
        private bool _battleTutorialActiveForCurrentBattle;
        private bool _battleTutorialAutoPausedOnce;
        private bool _battleTutorialDismissed;
        private int _baselinePlayerCouriersSent;
        private int _baselineCommanderOrderId;
        private BattlePhase _lastTutorialBattlePhase = (BattlePhase)(-1);

        private RectTransform GetStartBattleButtonRect()
        {
            return _startBattleBtnObj != null ? _startBattleBtnObj.GetComponent<RectTransform>() : null;
        }

        private RectTransform GetPauseButtonRect()
        {
            return _pauseBtn.button != null ? _pauseBtn.button.GetComponent<RectTransform>() : null;
        }

        private void UpdateBattleTutorial(BattleManager mgr)
        {
            if (mgr == null) return;

            BattlePhase phase = mgr.Phase;
            bool inBattleFlow = phase == BattlePhase.Deployment || phase == BattlePhase.Battle;
            bool enteringNewDeployment = phase == BattlePhase.Deployment && _lastTutorialBattlePhase != BattlePhase.Deployment;
            bool enteringBattlePhase = phase == BattlePhase.Battle && _lastTutorialBattlePhase != BattlePhase.Battle;

            if (enteringNewDeployment)
            {
                BeginBattleTutorialIfEligible(mgr);
            }
            else if (enteringBattlePhase && !_battleTutorialActiveForCurrentBattle)
            {
                BeginBattleTutorialIfEligible(mgr);
            }

            if (!inBattleFlow)
            {
                if (_battleTutorialActiveForCurrentBattle)
                {
                    _battleTutorialActiveForCurrentBattle = false;
                    _battleTutorialTracker = null;
                    _battleTutorialDismissed = false;
                    _battleTutorialAutoPausedOnce = false;
                }
                _lastTutorialBattlePhase = phase;
                return;
            }

            _lastTutorialBattlePhase = phase;

            if (!_battleTutorialActiveForCurrentBattle || _battleTutorialDismissed || _battleTutorialTracker == null)
                return;

            // Enforce battle-start auto-pause so Step 1/3 is always taught while paused.
            if (enteringBattlePhase && !_battleTutorialAutoPausedOnce)
            {
                _battleTutorialAutoPausedOnce = true;
                mgr.IsPaused = true;
                _baselinePlayerCouriersSent = mgr.Couriers != null ? mgr.Couriers.PlayerCouriersSent : 0;
                Squad cmd = mgr.GetCommander(Faction.Player);
                _baselineCommanderOrderId = (cmd != null && cmd.CurrentOrder != null) ? cmd.CurrentOrder.orderId : -1;
                _battleTutorialTracker.NotifyBattleEntered(isPaused: true);
                PushBattleTutorialCard();
                return;
            }

            if (phase == BattlePhase.Deployment)
            {
                PushBattleTutorialCard();
                return;
            }

            if (_battleTutorialTracker.Phase != TutorialPhase.Battle)
                return;

            switch (_battleTutorialTracker.BattleStep)
            {
                case BattleTutorialStep.DeploymentPrep:
                    _battleTutorialTracker.NotifyBattleEntered(mgr.IsPaused);
                    PushBattleTutorialCard();
                    break;

                case BattleTutorialStep.SelectSquad:
                    if (HasSelectedFriendlySquad(mgr))
                    {
                        _battleTutorialTracker.NotifyBattleSquadSelected();
                        PushBattleTutorialCard();
                    }
                    break;

                case BattleTutorialStep.IssueOrder:
                    if (HasIssuedNewPlayerOrder(mgr))
                    {
                        _battleTutorialTracker.NotifyBattleOrderIssued();
                        PushBattleTutorialCard();
                    }
                    break;

                case BattleTutorialStep.UnpauseCourier:
                    if (!mgr.IsPaused)
                    {
                        _battleTutorialTracker.NotifyBattleUnpaused();
                        GameSettingsStore.MarkBattleTutorialCompleted(saveToDisk: true);
                        _battleTutorialDismissed = true;
                        TutorialOverlayCardUI.Instance?.ShowTransientTip(
                            "Courier Dispatched!",
                            "Watch the moving dot ride from HQ to turn the dashed line solid. Use <b>Flanking</b>, <b>High Ground</b>, and the <b>Retreat</b> button when needed.",
                            isBattleLayout: true,
                            durationSec: 4.5f);
                    }
                    break;
            }
        }

        private void BeginBattleTutorialIfEligible(BattleManager mgr)
        {
            CampaignManager cm = CampaignManager.Instance;
            bool isTutorialScenario = cm != null && cm.IsTutorialRun;
            bool isFirstCampaignBattle = mgr.IsCampaignBattle && !GameSettingsStore.Current.battleTutorialCompleted;

            _battleTutorialDismissed = false;
            _battleTutorialAutoPausedOnce = false;

            if (!isTutorialScenario && !isFirstCampaignBattle)
            {
                _battleTutorialActiveForCurrentBattle = false;
                _battleTutorialTracker = null;
                return;
            }

            _battleTutorialActiveForCurrentBattle = true;

            if (isTutorialScenario && cm.ActiveTutorialTracker != null)
            {
                _battleTutorialTracker = cm.ActiveTutorialTracker;
                _battleTutorialTracker.StartBattleTutorial(isTutorialScenario: true);
            }
            else
            {
                _battleTutorialTracker = new TutorialStateTracker();
                _battleTutorialTracker.StartBattleTutorial(isTutorialScenario: false);
            }

            _baselinePlayerCouriersSent = mgr.Couriers != null ? mgr.Couriers.PlayerCouriersSent : 0;
            Squad cmd = mgr.GetCommander(Faction.Player);
            _baselineCommanderOrderId = (cmd != null && cmd.CurrentOrder != null) ? cmd.CurrentOrder.orderId : -1;
            PushBattleTutorialCard();
        }

        private void PushBattleTutorialCard()
        {
            TutorialOverlayCardUI overlay = TutorialOverlayCardUI.Instance;
            if (overlay == null || _battleTutorialTracker == null) return;

            TutorialStepView view = _battleTutorialTracker.BuildCurrentStepView();
            if (view == null)
            {
                overlay.Hide();
                return;
            }

            overlay.ShowStep(view, isBattleLayout: true, HandleBattleTutorialSkipped);

            RectTransform highlight = null;
            if (view.highlightTarget == TutorialHighlightTarget.StartBattleButton)
                highlight = GetStartBattleButtonRect();
            else if (view.highlightTarget == TutorialHighlightTarget.PausePlayButton)
                highlight = GetPauseButtonRect();

            overlay.SetHighlightTarget(highlight);
        }

        private void HandleBattleTutorialSkipped()
        {
            _battleTutorialDismissed = true;
            _battleTutorialTracker?.Skip();
            GameSettingsStore.MarkTutorialCompleted(saveToDisk: true);
            TutorialOverlayCardUI.Instance?.Hide();
        }

        private static bool HasSelectedFriendlySquad(BattleManager mgr)
        {
            if (mgr == null || mgr.SelectedSquads == null || mgr.SelectedSquads.Count == 0)
                return false;

            for (int i = 0; i < mgr.SelectedSquads.Count; i++)
            {
                Squad s = mgr.SelectedSquads[i];
                if (s != null && s.Faction == Faction.Player && s.IsAlive)
                    return true;
            }
            return false;
        }

        private bool HasIssuedNewPlayerOrder(BattleManager mgr)
        {
            if (mgr == null) return false;
            if (mgr.Couriers != null && mgr.Couriers.PlayerCouriersSent > _baselinePlayerCouriersSent)
                return true;
            if (mgr.PlayerIntel != null && mgr.PlayerIntel.PendingOrders != null && mgr.PlayerIntel.PendingOrders.Count > 0)
                return true;

            Squad cmd = mgr.GetCommander(Faction.Player);
            if (cmd != null && cmd.CurrentOrder != null && cmd.CurrentOrder.orderId != _baselineCommanderOrderId)
                return true;

            return false;
        }
    }
}
