using System;

namespace WarGame.Campaign
{
    /// <summary>
    /// Pure-Sim state machine driving both the 4-step Campaign walkthrough and the 3-step
    /// Kriegsspiel Battle walkthrough, plus clean Skip() and completion flag tracking.
    /// </summary>
    public sealed class TutorialStateTracker
    {
        public const int CampaignStepCount = 4;
        public const int BattleStepCount = 3;

        public TutorialPhase Phase { get; private set; } = TutorialPhase.Inactive;
        public CampaignTutorialStep CampaignStep { get; private set; } = CampaignTutorialStep.InspectFief;
        public BattleTutorialStep BattleStep { get; private set; } = BattleTutorialStep.DeploymentPrep;

        public bool IsTutorialScenario { get; private set; }
        public bool EconomyViewEntered { get; private set; }
        public bool MarketPriceInspected { get; private set; }

        public bool TutorialCompleted { get; private set; }
        public bool BattleTutorialCompleted { get; private set; }
        public bool WasSkipped { get; private set; }

        public TutorialScenarioMetadata Metadata { get; private set; }

        public event Action<TutorialStateTracker> OnChanged;

        public bool IsActive => Phase == TutorialPhase.Campaign || Phase == TutorialPhase.Battle;

        public void StartCampaignTutorial(TutorialScenarioMetadata metadata)
        {
            Metadata = metadata;
            IsTutorialScenario = true;
            Phase = TutorialPhase.Campaign;
            CampaignStep = CampaignTutorialStep.InspectFief;
            BattleStep = BattleTutorialStep.DeploymentPrep;
            EconomyViewEntered = false;
            MarketPriceInspected = false;
            TutorialCompleted = false;
            BattleTutorialCompleted = false;
            WasSkipped = false;
            OnChanged?.Invoke(this);
        }

        public void StartBattleTutorial(bool isTutorialScenario)
        {
            IsTutorialScenario = isTutorialScenario;
            Phase = TutorialPhase.Battle;
            BattleStep = BattleTutorialStep.DeploymentPrep;
            WasSkipped = false;
            OnChanged?.Invoke(this);
        }

        public void NotifyFiefInspected(int fiefId)
        {
            if (Phase != TutorialPhase.Campaign) return;

            if (CampaignStep == CampaignTutorialStep.InspectFief && fiefId > 0)
            {
                CampaignStep = CampaignTutorialStep.MarchWarhost;
                OnChanged?.Invoke(this);
                return;
            }

            if (CampaignStep == CampaignTutorialStep.CheckMarket && EconomyViewEntered && fiefId > 0)
            {
                MarketPriceInspected = true;
                TryCompleteMarketStep();
            }
        }

        public void NotifyWarhostMarched(int targetFiefId)
        {
            if (Phase != TutorialPhase.Campaign || CampaignStep != CampaignTutorialStep.MarchWarhost)
                return;

            if (targetFiefId > 0 || Metadata == null || targetFiefId != Metadata.homeFiefId)
            {
                CampaignStep = CampaignTutorialStep.CheckMarket;
                OnChanged?.Invoke(this);
            }
        }

        public void NotifyEconomyViewEntered()
        {
            if (Phase != TutorialPhase.Campaign || CampaignStep != CampaignTutorialStep.CheckMarket)
                return;

            if (!EconomyViewEntered)
            {
                EconomyViewEntered = true;
                OnChanged?.Invoke(this);
            }
            TryCompleteMarketStep();
        }

        public void NotifyMarketPriceInspected()
        {
            if (Phase != TutorialPhase.Campaign || CampaignStep != CampaignTutorialStep.CheckMarket)
                return;

            if (!EconomyViewEntered)
                EconomyViewEntered = true;

            MarketPriceInspected = true;
            TryCompleteMarketStep();
        }

        private void TryCompleteMarketStep()
        {
            if (EconomyViewEntered && MarketPriceInspected)
            {
                CampaignStep = CampaignTutorialStep.EngageBandits;
                OnChanged?.Invoke(this);
            }
        }

        public void NotifyBanditsEngaged()
        {
            if (Phase != TutorialPhase.Campaign || CampaignStep != CampaignTutorialStep.EngageBandits)
                return;

            CampaignStep = CampaignTutorialStep.Done;
            Phase = TutorialPhase.Battle;
            BattleStep = BattleTutorialStep.DeploymentPrep;
            OnChanged?.Invoke(this);
        }

        public void NotifyBattleEntered(bool isPaused)
        {
            if (Phase != TutorialPhase.Battle) return;

            if (BattleStep == BattleTutorialStep.DeploymentPrep)
            {
                BattleStep = BattleTutorialStep.SelectSquad;
                OnChanged?.Invoke(this);
            }
        }

        public void NotifyBattleSquadSelected()
        {
            if (Phase != TutorialPhase.Battle || BattleStep != BattleTutorialStep.SelectSquad)
                return;

            BattleStep = BattleTutorialStep.IssueOrder;
            OnChanged?.Invoke(this);
        }

        public void NotifyBattleOrderIssued()
        {
            if (Phase != TutorialPhase.Battle || BattleStep != BattleTutorialStep.IssueOrder)
                return;

            BattleStep = BattleTutorialStep.UnpauseCourier;
            OnChanged?.Invoke(this);
        }

        public void NotifyBattleUnpaused()
        {
            if (Phase != TutorialPhase.Battle || BattleStep != BattleTutorialStep.UnpauseCourier)
                return;

            BattleStep = BattleTutorialStep.Done;
            BattleTutorialCompleted = true;
            if (IsTutorialScenario)
                TutorialCompleted = true;

            Phase = TutorialPhase.Complete;
            OnChanged?.Invoke(this);
        }

        public void MarkTutorialSkirmishFinished()
        {
            if (!IsTutorialScenario && Phase == TutorialPhase.Inactive)
                return;

            CampaignStep = CampaignTutorialStep.Done;
            BattleStep = BattleTutorialStep.Done;
            TutorialCompleted = true;
            BattleTutorialCompleted = true;
            Phase = TutorialPhase.Complete;
            OnChanged?.Invoke(this);
        }

        public void Skip()
        {
            if (Phase == TutorialPhase.Skipped) return;

            WasSkipped = true;
            TutorialCompleted = true;
            BattleTutorialCompleted = true;
            Phase = TutorialPhase.Skipped;
            OnChanged?.Invoke(this);
        }

        public TutorialStepView BuildCurrentStepView()
        {
            if (Phase == TutorialPhase.Campaign)
                return BuildCampaignStepView();

            if (Phase == TutorialPhase.Battle)
                return BuildBattleStepView();

            return null;
        }

        private TutorialStepView BuildCampaignStepView()
        {
            string homeName = Metadata != null && !string.IsNullOrEmpty(Metadata.homeFiefName)
                ? Metadata.homeFiefName
                : "your starting fief";
            string marketName = Metadata != null && !string.IsNullOrEmpty(Metadata.marketFiefName)
                ? Metadata.marketFiefName
                : "a market fief";
            string banditName = Metadata != null && !string.IsNullOrEmpty(Metadata.banditBandName)
                ? Metadata.banditBandName
                : "Bandit Raiders";

            switch (CampaignStep)
            {
                case CampaignTutorialStep.InspectFief:
                    return new TutorialStepView
                    {
                        phase = TutorialPhase.Campaign,
                        stepNumber = 1,
                        totalSteps = CampaignStepCount,
                        title = "Inspect Your Fief",
                        instruction = $"Click {homeName} to open its inspector (taxes, garrison & buildings).",
                        hint = "Hold Shift on numbers for full math breakdowns.",
                        highlightTarget = TutorialHighlightTarget.HomeFief
                    };

                case CampaignTutorialStep.MarchWarhost:
                    return new TutorialStepView
                    {
                        phase = TutorialPhase.Campaign,
                        stepNumber = 2,
                        totalSteps = CampaignStepCount,
                        title = "March Your Warhost",
                        instruction = $"Select your warhost and <b>Double-click to move</b> to {marketName}.",
                        hint = "Tip: Right-clicking a fief also issues a march order.",
                        highlightTarget = TutorialHighlightTarget.NeighborFief
                    };

                case CampaignTutorialStep.CheckMarket:
                    return new TutorialStepView
                    {
                        phase = TutorialPhase.Campaign,
                        stepNumber = 3,
                        totalSteps = CampaignStepCount,
                        title = "Check the Market (F3)",
                        instruction = EconomyViewEntered
                            ? "Click a market fief or cycle a trade good to inspect local prices."
                            : "Switch to <b>Economy View (F3)</b> to inspect local market prices.",
                        hint = "Hold Shift on numbers for math.",
                        highlightTarget = TutorialHighlightTarget.EconomyViewButton
                    };

                case CampaignTutorialStep.EngageBandits:
                default:
                    return new TutorialStepView
                    {
                        phase = TutorialPhase.Campaign,
                        stepNumber = 4,
                        totalSteps = CampaignStepCount,
                        title = "Engage the Bandits",
                        instruction = $"<b>Double-click</b> the {banditName} band to launch your first Kriegsspiel battle.",
                        hint = "Retry Battle is always enabled during this tutorial skirmish.",
                        highlightTarget = TutorialHighlightTarget.BanditBand
                    };
            }
        }

        private TutorialStepView BuildBattleStepView()
        {
            switch (BattleStep)
            {
                case BattleTutorialStep.DeploymentPrep:
                    return new TutorialStepView
                    {
                        phase = TutorialPhase.Battle,
                        stepNumber = 1,
                        totalSteps = BattleStepCount,
                        title = "Deploy & Begin Battle",
                        instruction = "Arrange your line or click <b>Start Battle</b> to begin (auto-paused).",
                        hint = "You can pause anytime with [Space].",
                        highlightTarget = TutorialHighlightTarget.StartBattleButton
                    };

                case BattleTutorialStep.SelectSquad:
                    return new TutorialStepView
                    {
                        phase = TutorialPhase.Battle,
                        stepNumber = 1,
                        totalSteps = BattleStepCount,
                        title = "Select a Squad (Paused)",
                        instruction = "Click any friendly squad to see its <b>Front / Flank / Rear arcs</b> and <b>HQ courier line</b>.",
                        hint = "The battle starts paused so you can plan your opening move.",
                        highlightTarget = TutorialHighlightTarget.FriendlySquad
                    };

                case BattleTutorialStep.IssueOrder:
                    return new TutorialStepView
                    {
                        phase = TutorialPhase.Battle,
                        stepNumber = 2,
                        totalSteps = BattleStepCount,
                        title = "Issue an Order (Paused)",
                        instruction = "<b>Right-click</b> on the field while paused to see the <b>dashed pending order preview</b>.",
                        hint = "Orders stay pending until your mounted courier delivers them.",
                        highlightTarget = TutorialHighlightTarget.None
                    };

                case BattleTutorialStep.UnpauseCourier:
                default:
                    return new TutorialStepView
                    {
                        phase = TutorialPhase.Battle,
                        stepNumber = 3,
                        totalSteps = BattleStepCount,
                        title = "Unpause & Watch the Courier",
                        instruction = "Press <b>[Space]</b> (or click Play) to watch the <b>moving courier dot</b> ride from HQ and flip the line solid.",
                        hint = "Use Flanking, High Ground & the Retreat button to win cleanly.",
                        highlightTarget = TutorialHighlightTarget.PausePlayButton
                    };
            }
        }
    }
}
