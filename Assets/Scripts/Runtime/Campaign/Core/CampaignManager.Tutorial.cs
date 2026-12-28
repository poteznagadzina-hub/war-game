using UnityEngine;

namespace WarGame.Campaign
{
    public partial class CampaignManager
    {
        private const float TutorialDoubleClickWindowSec = 0.38f;

        public bool IsTutorialRun => State != null && TutorialRunRegistry.IsTutorialRun(State);
        public TutorialStateTracker ActiveTutorialTracker { get; private set; }

        private int _lastTutorialClickFiefId = -1;
        private float _lastTutorialClickTime = -10f;
        private bool _tutorialSkippedExploring;

        public void LaunchTutorialScenario()
        {
            if (Sim == null || World == null) return;

            TutorialScenarioMetadata meta;
            CampaignState tutState = TutorialScenarioFactory.CreateTutorialScenario(World, TerrainGrid, out meta);
            if (!Sim.LoadCampaignState(tutState)) return;

            TutorialScenarioFactory.ConfigureSimulationForTutorial(Sim);

            _tutorialSkippedExploring = false;
            _lastTutorialClickFiefId = -1;
            _lastTutorialClickTime = -10f;

            SetupUI?.Close();
            CharacterCreation?.Close();
            LegacySummary?.Close();
            CloseAllModals();
            if (EncounterModal != null && EncounterModal.IsOpen) EncounterModal.Hide();

            ActiveMapMode = MapMode.Political;
            ActiveView = CampaignMapView.Campaign;
            SelectedFiefId = -1;
            HoveredFiefId = -1;

            BattleManager.Instance?.SetCampaignPhase(BattlePhase.CampaignMap);
            MapRenderer?.SetVisible(true);
            RefreshCampaignMapVisuals();
            FocusOnPlayerArmy();
            HudUI?.RefreshNow();
            RefreshQuestUI();

            ActiveTutorialTracker = new TutorialStateTracker();
            ActiveTutorialTracker.OnChanged += OnTutorialTrackerChanged;
            ActiveTutorialTracker.StartCampaignTutorial(meta);
            RefreshTutorialOverlay();

            HudUI?.ShowToast("Tutorial sandbox ready! Follow the compact card above.", ToastGold);
        }

        private void OnTutorialTrackerChanged(TutorialStateTracker tracker)
        {
            RefreshTutorialOverlay();
        }

        private void RefreshTutorialOverlay()
        {
            TutorialOverlayCardUI overlay = TutorialOverlayCardUI.Instance;
            if (overlay == null) return;

            if (ActiveTutorialTracker == null || !IsTutorialRun)
            {
                overlay.Hide();
                return;
            }

            if (ActiveTutorialTracker.Phase == TutorialPhase.Campaign)
            {
                TutorialStepView view = ActiveTutorialTracker.BuildCurrentStepView();
                overlay.ShowStep(view, isBattleLayout: false, HandleTutorialSkipClicked);

                RectTransform highlight = null;
                if (view != null && view.highlightTarget == TutorialHighlightTarget.EconomyViewButton && HudUI != null)
                {
                    highlight = HudUI.GetViewButtonRect(CampaignMapView.Economy);
                }
                overlay.SetHighlightTarget(highlight);
            }
            else if (ActiveTutorialTracker.Phase == TutorialPhase.Complete)
            {
                overlay.ShowCompleteCard(
                    onStartRealCampaign: () =>
                    {
                        CleanupTutorialOverlay();
                        OpenCampaignSetup(false);
                    },
                    onMainMenu: () =>
                    {
                        CleanupTutorialOverlay();
                        ReturnToMainMenu();
                    });
            }
            else if (ActiveTutorialTracker.Phase == TutorialPhase.Skipped && !_tutorialSkippedExploring)
            {
                overlay.ShowSkippedChoice(
                    onKeepExploring: () =>
                    {
                        _tutorialSkippedExploring = true;
                        overlay.Hide();
                    },
                    onMainMenu: () =>
                    {
                        CleanupTutorialOverlay();
                        ReturnToMainMenu();
                    });
            }
        }

        private void HandleTutorialSkipClicked()
        {
            GameSettingsStore.MarkTutorialCompleted(saveToDisk: true);
            if (ActiveTutorialTracker != null)
            {
                ActiveTutorialTracker.Skip();
            }
            else
            {
                TutorialOverlayCardUI.Instance?.Hide();
            }
        }

        private void CleanupTutorialOverlay()
        {
            if (ActiveTutorialTracker != null)
            {
                ActiveTutorialTracker.OnChanged -= OnTutorialTrackerChanged;
                ActiveTutorialTracker = null;
            }
            _tutorialSkippedExploring = false;
            TutorialOverlayCardUI.Instance?.Hide();
        }

        private bool TryHandleTutorialDoubleClick(int clickedFiefId)
        {
            if (!IsTutorialRun || ActiveTutorialTracker == null || ActiveTutorialTracker.Phase != TutorialPhase.Campaign)
                return false;

            float now = Time.unscaledTime;
            bool isDoubleClick = clickedFiefId > 0 &&
                                 clickedFiefId == _lastTutorialClickFiefId &&
                                 (now - _lastTutorialClickTime) <= TutorialDoubleClickWindowSec;

            _lastTutorialClickFiefId = clickedFiefId;
            _lastTutorialClickTime = now;

            if (!isDoubleClick) return false;

            TutorialScenarioMetadata meta = ActiveTutorialTracker.Metadata;
            if (ActiveTutorialTracker.CampaignStep == CampaignTutorialStep.MarchWarhost && clickedFiefId > 0)
            {
                if (meta == null || clickedFiefId != meta.homeFiefId)
                {
                    OrderPlayerArmyToFief(clickedFiefId);
                    if (Sim != null && Sim.IsPaused) Sim.SetPaused(false);
                    ActiveTutorialTracker.NotifyWarhostMarched(clickedFiefId);
                    return true;
                }
            }
            else if (ActiveTutorialTracker.CampaignStep == CampaignTutorialStep.EngageBandits && meta != null)
            {
                if (clickedFiefId == meta.banditFiefId && Sim != null)
                {
                    if (Sim.OrderPlayerInterceptRogue(meta.banditBandId, -1, out string msg))
                    {
                        if (Sim.IsPaused) Sim.SetPaused(false);
                        HudUI?.ShowToast(msg, ToastGold);
                        RefreshCampaignMapVisuals();
                        ActiveTutorialTracker.NotifyBanditsEngaged();
                        return true;
                    }
                }
            }

            return false;
        }

        private void NotifyTutorialFiefSelected(int fiefId)
        {
            if (!IsTutorialRun || ActiveTutorialTracker == null) return;
            ActiveTutorialTracker.NotifyFiefInspected(fiefId);
        }

        private void NotifyTutorialMapViewChanged(CampaignMapView view)
        {
            if (!IsTutorialRun || ActiveTutorialTracker == null) return;
            if (view == CampaignMapView.Economy)
                ActiveTutorialTracker.NotifyEconomyViewEntered();
        }

        private void NotifyTutorialEconomyGoodSelected()
        {
            if (!IsTutorialRun || ActiveTutorialTracker == null) return;
            ActiveTutorialTracker.NotifyMarketPriceInspected();
        }

        private void NotifyTutorialArmyOrdered(int clickedFiefId)
        {
            if (!IsTutorialRun || ActiveTutorialTracker == null) return;
            ActiveTutorialTracker.NotifyWarhostMarched(clickedFiefId);
        }

        private void NotifyTutorialRogueIntercepted(int bandId)
        {
            if (!IsTutorialRun || ActiveTutorialTracker == null) return;
            TutorialScenarioMetadata meta = ActiveTutorialTracker.Metadata;
            if (meta == null || bandId == meta.banditBandId)
            {
                ActiveTutorialTracker.NotifyBanditsEngaged();
            }
        }

        private void NotifyTutorialBattleLaunched()
        {
            if (!IsTutorialRun || ActiveTutorialTracker == null) return;
            ActiveTutorialTracker.NotifyBanditsEngaged();
            TutorialOverlayCardUI.Instance?.Hide();
        }

        private void NotifyTutorialBattleCommitted()
        {
            if (!IsTutorialRun) return;
            GameSettingsStore.MarkTutorialCompleted(saveToDisk: true);
            if (ActiveTutorialTracker != null)
            {
                ActiveTutorialTracker.MarkTutorialSkirmishFinished();
                RefreshTutorialOverlay();
            }
        }
    }
}
