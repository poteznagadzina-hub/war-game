using System;
using System.IO;
using WarGame.Campaign;

namespace CampaignSimTests
{
    internal static class TutorialScenarioTests
    {
        public static void Register(Action<string, Action> run, Func<CongiaWorldBlueprint> getWorld)
        {
            run("Tutorial_ScenarioFactory_DeterministicValidSandbox", () => TestScenarioFactoryDeterministic(getWorld()));
            run("Tutorial_StateTracker_FullCampaignAndBattleProgression", () => TestStateTrackerFullProgression(getWorld()));
            run("Tutorial_StateTracker_SkipAtAnyStepMarksCompleted", () => TestStateTrackerSkipAtAnyStep(getWorld()));
            run("Tutorial_RunSuppressesRollingAutosaveWrites", () => TestTutorialSuppressesAutosave(getWorld()));
        }

        private static void TestScenarioFactoryDeterministic(CongiaWorldBlueprint world)
        {
            TestAssert.NotNull(world, "world blueprint");

            CampaignState s1 = TutorialScenarioFactory.CreateTutorialScenario(world, null, out TutorialScenarioMetadata m1);
            CampaignState s2 = TutorialScenarioFactory.CreateTutorialScenario(world, null, out TutorialScenarioMetadata m2);

            TestAssert.True(TutorialRunRegistry.IsTutorialRun(s1), "state1 tagged as tutorial run");
            TestAssert.True(TutorialRunRegistry.IsTutorialRun(s2), "state2 tagged as tutorial run");
            TestAssert.True(m1.isTutorialRun, "metadata flagged as tutorial run");
            TestAssert.Equal(m1.homeFiefId, m2.homeFiefId, "deterministic homeFiefId");
            TestAssert.Equal(m1.marketFiefId, m2.marketFiefId, "deterministic marketFiefId");
            TestAssert.Equal(m1.banditFiefId, m2.banditFiefId, "deterministic banditFiefId");
            TestAssert.Equal(m1.banditBandId, m2.banditBandId, "deterministic banditBandId");

            LordState player = s1.GetPlayerLord();
            TestAssert.NotNull(player, "tutorial player lord");
            TestAssert.NotNull(player.army, "tutorial player army");
            TestAssert.Equal(m1.homeFiefId, player.army.currentFiefId, "player starts at home fief");
            TestAssert.True(player.army.squads != null && player.army.squads.Count >= 4, "player has ready 4+ squad warhost");
            TestAssert.True(player.army.supplies >= 100f, "player warhost well supplied");

            FiefState marketFief = s1.GetFief(m1.marketFiefId);
            CongiaFiefDef marketDef = world.GetFief(m1.marketFiefId);
            TestAssert.NotNull(marketFief, "market fief state");
            TestAssert.True(marketDef != null && marketDef.marketId > 0, "adjacent market fief has market");
            TestAssert.Equal(player.kingdomId, marketFief.ownerKingdomId, "market fief is friendly");

            RogueWorldState rogues = RogueStateRegistry.GetOrCreate(s1);
            TestAssert.Equal(1, rogues.bands.Count, "exactly 1 curated bandit band");
            TestAssert.Equal(0, rogues.hideouts.Count, "no distracting hideouts");
            RogueBandState band = rogues.bands[0];
            TestAssert.Equal(RogueBandKind.RoadBandits, band.kind, "band is RoadBandits");
            TestAssert.True(band.isSpotted, "tutorial bandit band is immediately visible");
            TestAssert.True(band.squads.Count < player.army.squads.Count, "bandit band is smaller & winnable");

            TestAssert.Equal(0, s1.wars.Count, "no distracting wars");
            TestAssert.Equal(0, s1.motions.Count, "no distracting council motions");
            TestAssert.True(!CampaignFeatureFlagsRegistry.Get(s1).enableGrandStorylines, "grand storylines suppressed");
            TestAssert.True(!QuestStateRegistry.GetOrCreate(s1).guidedQuestsEnabled, "regular guided quests suppressed");
            TestAssert.True(TutorialScenarioFactory.ShouldSuppressAutosave(s1), "ShouldSuppressAutosave returns true");
        }

        private static void TestStateTrackerFullProgression(CongiaWorldBlueprint world)
        {
            TutorialScenarioFactory.CreateTutorialScenario(world, null, out TutorialScenarioMetadata meta);

            var tracker = new TutorialStateTracker();
            tracker.StartCampaignTutorial(meta);

            TestAssert.Equal(TutorialPhase.Campaign, tracker.Phase, "starts in Campaign phase");
            TestAssert.Equal(CampaignTutorialStep.InspectFief, tracker.CampaignStep, "starts at InspectFief");

            // Out-of-order signals must not skip steps.
            tracker.NotifyWarhostMarched(meta.marketFiefId);
            tracker.NotifyEconomyViewEntered();
            tracker.NotifyBanditsEngaged();
            TestAssert.Equal(CampaignTutorialStep.InspectFief, tracker.CampaignStep, "out-of-order calls ignored on step 1");

            // Step 1 -> 2
            tracker.NotifyFiefInspected(meta.homeFiefId);
            TestAssert.Equal(CampaignTutorialStep.MarchWarhost, tracker.CampaignStep, "InspectFief -> MarchWarhost");

            // Step 2 -> 3
            tracker.NotifyWarhostMarched(meta.marketFiefId);
            TestAssert.Equal(CampaignTutorialStep.CheckMarket, tracker.CampaignStep, "MarchWarhost -> CheckMarket");

            // Step 3 requires Economy view + price inspection.
            tracker.NotifyEconomyViewEntered();
            TestAssert.Equal(CampaignTutorialStep.CheckMarket, tracker.CampaignStep, "entering Economy view alone keeps step 3 active");
            tracker.NotifyMarketPriceInspected();
            TestAssert.Equal(CampaignTutorialStep.EngageBandits, tracker.CampaignStep, "CheckMarket -> EngageBandits");

            // Step 4 -> Battle Phase
            tracker.NotifyBanditsEngaged();
            TestAssert.Equal(TutorialPhase.Battle, tracker.Phase, "EngageBandits enters Battle phase");
            TestAssert.Equal(BattleTutorialStep.DeploymentPrep, tracker.BattleStep, "starts at DeploymentPrep");

            // Out-of-order battle calls must not skip steps.
            tracker.NotifyBattleOrderIssued();
            tracker.NotifyBattleUnpaused();
            TestAssert.Equal(BattleTutorialStep.DeploymentPrep, tracker.BattleStep, "out-of-order battle calls ignored");

            // Battle Step 1 -> 2 -> 3 -> Complete
            tracker.NotifyBattleEntered(isPaused: true);
            TestAssert.Equal(BattleTutorialStep.SelectSquad, tracker.BattleStep, "DeploymentPrep -> SelectSquad");
            tracker.NotifyBattleSquadSelected();
            TestAssert.Equal(BattleTutorialStep.IssueOrder, tracker.BattleStep, "SelectSquad -> IssueOrder");
            tracker.NotifyBattleOrderIssued();
            TestAssert.Equal(BattleTutorialStep.UnpauseCourier, tracker.BattleStep, "IssueOrder -> UnpauseCourier");
            tracker.NotifyBattleUnpaused();
            TestAssert.Equal(BattleTutorialStep.Done, tracker.BattleStep, "UnpauseCourier -> Done");
            TestAssert.Equal(TutorialPhase.Complete, tracker.Phase, "battle completion marks tutorial Complete");
            TestAssert.True(tracker.BattleTutorialCompleted, "BattleTutorialCompleted true");
            TestAssert.True(tracker.TutorialCompleted, "TutorialCompleted true");
        }

        private static void TestStateTrackerSkipAtAnyStep(CongiaWorldBlueprint world)
        {
            TutorialScenarioFactory.CreateTutorialScenario(world, null, out TutorialScenarioMetadata meta);

            // Skip from Campaign Step 1
            var t1 = new TutorialStateTracker();
            t1.StartCampaignTutorial(meta);
            t1.Skip();
            AssertSkippedComplete(t1, "skip at Campaign step 1");

            // Skip from Campaign Step 3
            var t2 = new TutorialStateTracker();
            t2.StartCampaignTutorial(meta);
            t2.NotifyFiefInspected(meta.homeFiefId);
            t2.NotifyWarhostMarched(meta.marketFiefId);
            t2.Skip();
            AssertSkippedComplete(t2, "skip at Campaign step 3");

            // Skip from Battle Step 2
            var t3 = new TutorialStateTracker();
            t3.StartBattleTutorial(isTutorialScenario: false);
            t3.NotifyBattleEntered(isPaused: true);
            t3.NotifyBattleSquadSelected();
            t3.Skip();
            AssertSkippedComplete(t3, "skip at Battle step 2");
        }

        private static void AssertSkippedComplete(TutorialStateTracker tracker, string label)
        {
            TestAssert.Equal(TutorialPhase.Skipped, tracker.Phase, label + " phase");
            TestAssert.True(tracker.WasSkipped, label + " WasSkipped");
            TestAssert.True(tracker.TutorialCompleted, label + " TutorialCompleted");
            TestAssert.True(tracker.BattleTutorialCompleted, label + " BattleTutorialCompleted");
            TestAssert.True(!tracker.IsActive, label + " no longer active");
            TestAssert.True(tracker.BuildCurrentStepView() == null, label + " step view cleared");
        }

        private static void TestTutorialSuppressesAutosave(CongiaWorldBlueprint world)
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "WarGameTutorialAutosaveTest_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                var saveStore = new CampaignSaveStore(tempDir);
                var sim = new CampaignSimulation(world, saveStore);
                sim.AutosaveIntervalDays = 30; // simulate player's normal monthly autosave setting

                CampaignState tutState = TutorialScenarioFactory.CreateTutorialScenario(world, null, out _);
                TestAssert.True(sim.LoadCampaignState(tutState), "load tutorial state into sim");
                TutorialScenarioFactory.ConfigureSimulationForTutorial(sim);

                TestAssert.Equal(0, sim.AutosaveIntervalDays, "ConfigureSimulationForTutorial sets AutosaveIntervalDays=0");
                TestAssert.True(TutorialScenarioFactory.ShouldSuppressAutosave(sim.State), "ShouldSuppressAutosave true on sim state");

                // Advance 65 days (would normally trigger 2+ monthly autosaves).
                for (int d = 0; d < 65; d++)
                    sim.AdvanceOneDay();

                var slots = saveStore.ListAllSlotMetadata();
                TestAssert.Equal(0, slots.Count, "zero autosave or manual slots written during tutorial run");
            }
            finally
            {
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, recursive: true);
            }
        }
    }
}
