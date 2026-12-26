using System;
using System.Collections.Generic;
using WarGame.Campaign;

namespace CampaignSimTests
{
    internal static class ActionAlertsTests
    {
        public static void Register(Action<string, Action> run, Func<CongiaWorldBlueprint> getWorld)
        {
            run("Alerts_StrictPriorityOrdering", () => TestStrictPriorityOrdering(getWorld()));
            run("Alerts_FeatureFlagSuppression", () => TestFeatureFlagSuppression(getWorld()));
            run("Alerts_StateSignatureDismissalAndReemergence", () => TestStateSignatureDismissal(getWorld()));
            run("Alerts_RestoreAllDismissed", () => TestRestoreAllDismissed(getWorld()));
            run("Alerts_ProgressiveTabUnlockEvaluation", () => TestProgressiveTabUnlocks(getWorld()));
            run("Alerts_SaveLoadRoundTrip", () => TestSaveLoadRoundTrip(getWorld()));
            run("Alerts_NoFogLeakOnEnemySiege", () => TestNoFogLeakOnEnemySiege(getWorld()));
        }

        private static CampaignState CreateFreshCampaign(CongiaWorldBlueprint world)
        {
            int kingdomId = world.kingdoms[0].id;
            int fiefId = -1;
            for (int i = 0; i < world.fiefs.Count; i++)
            {
                if (world.fiefs[i] != null && world.fiefs[i].initialKingdomId == kingdomId)
                {
                    fiefId = world.fiefs[i].id;
                    break;
                }
            }
            CampaignState state = CampaignWorldInitializer.CreateNewCampaign(
                world, kingdomId, fiefId, "Aldric", "Vael", "#A90D01", 4242);
            DynastySystem.EnsureInitialized(state);
            return state;
        }

        private static void SeedMultiTierAlerts(CampaignState state, out int childId)
        {
            LordState player = state.GetPlayerLord();
            DynastyCharacter head = state.dynasty.GetHouseHead(player.id);
            List<FiefState> owned = state.GetFiefsOwnedByLord(player.id);

            // Urgent: siege on player fief + overdue loan
            if (owned.Count > 0)
            {
                owned[0].siege = new SiegeState { active = true, siegeProgress = 25f, wallIntegrity = 80f };
            }
            state.economy.loans.Add(new LoanState
            {
                loanId = 9001,
                borrowerKingdomId = player.kingdomId,
                borrowerLordId = player.id,
                remainingBalance = 500f,
                monthlyPayment = 100f,
                missedPayments = 1,
                status = LoanStatus.Active
            });

            // Action: unmarried ruler + child needing tutor
            if (head != null)
            {
                head.spouseCharId = -1;
            }
            childId = state.nextEntityId++;
            var child = new DynastyCharacter
            {
                charId = childId,
                firstName = "Cael",
                houseName = player.houseName,
                kingdomId = player.kingdomId,
                originHouseLordId = player.id,
                isAlive = true,
                age = 8,
                tutorTier = TutorTier.None
            };
            state.dynasty.characters.Add(child);
            if (head != null) head.childCharIds.Add(childId);

            // Opportunity: open tournament, spy network >= 25, university grant
            state.dynasty.tournaments.Add(new TournamentState
            {
                tournamentId = 8001,
                title = "Spring Lists",
                hostCityName = "Oakhaven",
                status = TournamentStatus.Open,
                entryFeeGold = 50f,
                prizePoolGold = 250f,
                closesDay = state.totalDays + 15,
                playerEntered = false
            });
            state.dynasty.intel.spyNetworks.Add(new SpyNetworkState
            {
                networkId = 7001,
                ownerKingdomId = player.kingdomId,
                targetKingdomId = state.kingdoms[1].id,
                isActive = true,
                strength = 30f
            });
            player.gold = 5000f;
            state.dynasty.universities.Add(new UniversityState
            {
                universityId = 6001,
                name = "Grand Academy",
                kind = UniversityKind.PlayerFounded,
                proposals = new List<ResearchProposal>
                {
                    new ResearchProposal
                    {
                        proposalId = 601,
                        title = "Metallurgy",
                        fundingCost = 400f,
                        statusLabel = "Open"
                    }
                }
            });
        }

        private static void TestStrictPriorityOrdering(CongiaWorldBlueprint world)
        {
            CampaignState state = CreateFreshCampaign(world);
            SeedMultiTierAlerts(state, out _);

            List<CampaignAlertItem> alerts = CampaignAlertEvaluator.EvaluateAlerts(
                state, world, CampaignFeatureFlags.CreateDefaults());

            TestAssert.True(alerts.Count >= 6, $"Expected >= 6 simultaneous alerts, got {alerts.Count}");

            int lastSev = -1;
            bool sawUrgent = false, sawAction = false, sawOpp = false;
            for (int i = 0; i < alerts.Count; i++)
            {
                int cur = (int)alerts[i].severity;
                TestAssert.True(cur >= lastSev, $"Alert ordering violated at index {i}: {alerts[i].kind} ({cur} < {lastSev})");
                lastSev = cur;
                if (alerts[i].severity == AlertSeverity.Urgent) sawUrgent = true;
                else if (alerts[i].severity == AlertSeverity.Action) sawAction = true;
                else if (alerts[i].severity == AlertSeverity.Opportunity) sawOpp = true;
            }
            TestAssert.True(sawUrgent && sawAction && sawOpp, "Expected all three severity tiers to be present.");
        }

        private static void TestFeatureFlagSuppression(CongiaWorldBlueprint world)
        {
            CampaignState state = CreateFreshCampaign(world);
            SeedMultiTierAlerts(state, out _);

            var allOff = new CampaignFeatureFlags
            {
                enableTournaments = false,
                enableSpyNetworks = false,
                enableUniversities = false
            };

            List<CampaignAlertItem> alerts = CampaignAlertEvaluator.EvaluateAlerts(state, world, allOff);
            for (int i = 0; i < alerts.Count; i++)
            {
                AlertKind k = alerts[i].kind;
                TestAssert.True(k != AlertKind.RegionalTournamentOpen, "Tournament alert leaked while flag OFF.");
                TestAssert.True(k != AlertKind.SpyNetworkReady, "Spy alert leaked while flag OFF.");
                TestAssert.True(k != AlertKind.UniversityGrantReady, "University alert leaked while flag OFF.");
            }
            TestAssert.True(alerts.Exists(a => a.kind == AlertKind.LoanDefaultRisk), "Urgent loan alert should remain visible.");
            TestAssert.True(alerts.Exists(a => a.kind == AlertKind.ChildNeedsTutor), "Action tutor alert should remain visible.");
        }

        private static void TestStateSignatureDismissal(CongiaWorldBlueprint world)
        {
            CampaignState state = CreateFreshCampaign(world);
            SeedMultiTierAlerts(state, out int child1Id);

            List<CampaignAlertItem> before = CampaignAlertEvaluator.EvaluateAlerts(state, world, CampaignFeatureFlags.CreateDefaults());
            CampaignAlertItem tutor1 = before.Find(a => a.kind == AlertKind.ChildNeedsTutor && a.entityId == child1Id);
            TestAssert.NotNull(tutor1, "Expected ChildNeedsTutor alert for first child.");

            CampaignAlertEvaluator.DismissAlert(state, tutor1.stateSignature);

            List<CampaignAlertItem> afterDismiss = CampaignAlertEvaluator.EvaluateAlerts(state, world, CampaignFeatureFlags.CreateDefaults());
            TestAssert.True(!afterDismiss.Exists(a => a.stateSignature == tutor1.stateSignature),
                "Dismissed alert should stay hidden on subsequent evaluations.");

            // Mutate underlying state: a SECOND child now needs a tutor -> new signature surfaces!
            LordState player = state.GetPlayerLord();
            DynastyCharacter head = state.dynasty.GetHouseHead(player.id);
            int child2Id = state.nextEntityId++;
            state.dynasty.characters.Add(new DynastyCharacter
            {
                charId = child2Id,
                firstName = "Lyra",
                houseName = player.houseName,
                kingdomId = player.kingdomId,
                originHouseLordId = player.id,
                isAlive = true,
                age = 7,
                tutorTier = TutorTier.None
            });
            if (head != null) head.childCharIds.Add(child2Id);

            List<CampaignAlertItem> afterNewChild = CampaignAlertEvaluator.EvaluateAlerts(state, world, CampaignFeatureFlags.CreateDefaults());
            TestAssert.True(!afterNewChild.Exists(a => a.entityId == child1Id && a.kind == AlertKind.ChildNeedsTutor),
                "Original dismissed child alert should stay hidden.");
            TestAssert.True(afterNewChild.Exists(a => a.entityId == child2Id && a.kind == AlertKind.ChildNeedsTutor),
                "New child reaching tutoring age should generate a new signature and surface.");
        }

        private static void TestRestoreAllDismissed(CongiaWorldBlueprint world)
        {
            CampaignState state = CreateFreshCampaign(world);
            SeedMultiTierAlerts(state, out _);

            List<CampaignAlertItem> all = CampaignAlertEvaluator.EvaluateAlerts(state, world, CampaignFeatureFlags.CreateDefaults());
            int initialCount = all.Count;
            CampaignAlertEvaluator.DismissAlert(state, all[0].stateSignature);
            CampaignAlertEvaluator.DismissAlert(state, all[1].stateSignature);

            TestAssert.Equal(2, CampaignAlertEvaluator.CountDismissedActive(state, world, CampaignFeatureFlags.CreateDefaults()),
                "Active dismissed count should equal 2.");
            TestAssert.Equal(initialCount - 2,
                CampaignAlertEvaluator.EvaluateAlerts(state, world, CampaignFeatureFlags.CreateDefaults()).Count,
                "Visible alert count should decrease by 2.");

            CampaignAlertEvaluator.RestoreAllDismissed(state);
            TestAssert.Equal(0, CampaignAlertEvaluator.CountDismissedActive(state, world, CampaignFeatureFlags.CreateDefaults()),
                "Dismissed count should reset to 0 after RestoreAllDismissed.");
            TestAssert.Equal(initialCount,
                CampaignAlertEvaluator.EvaluateAlerts(state, world, CampaignFeatureFlags.CreateDefaults()).Count,
                "All alerts should reappear immediately after RestoreAllDismissed.");
        }

        private static void TestProgressiveTabUnlocks(CongiaWorldBlueprint world)
        {
            CampaignState state = CreateFreshCampaign(world);
            LordState player = state.GetPlayerLord();
            DynastyCharacter head = state.dynasty.GetHouseHead(player.id);

            // Simulate strict Day 1 unlanded, unmarried, poor, peaceful, no captives, no spies
            List<FiefState> owned = state.GetFiefsOwnedByLord(player.id);
            for (int i = 0; i < owned.Count; i++) owned[i].ownerLordId = -1;
            if (head != null) { head.spouseCharId = -1; head.childCharIds.Clear(); }
            state.dynasty.characters.RemoveAll(c => c != null && c.charId != head?.charId && c.originHouseLordId == player.id);
            state.dynasty.captives.Clear();
            state.dynasty.plots.Clear();
            state.dynasty.bonds.Clear();
            state.dynasty.intel.spyNetworks.Clear();
            state.dynasty.universities.Clear();
            state.dynasty.enrollments.Clear();
            state.wars.Clear();
            player.gold = 200f;

            var day1 = CampaignAlertEvaluator.EvaluateTabUnlocks(state, unlockAllFromDayOne: false);
            TestAssert.True(!day1[ProgressiveTabId.ManorAndCouncil].isUnlocked, "Manor/Council should start locked.");
            TestAssert.True(!day1[ProgressiveTabId.PrisonersAndHostages].isUnlocked, "Prisoners should start locked.");
            TestAssert.True(!day1[ProgressiveTabId.SpyNetworks].isUnlocked, "Spy Networks should start locked.");
            TestAssert.True(!day1[ProgressiveTabId.Universities].isUnlocked, "Universities should start locked.");

            // Veteran override unlocks all 4
            var veteran = CampaignAlertEvaluator.EvaluateTabUnlocks(state, unlockAllFromDayOne: true);
            TestAssert.True(veteran[ProgressiveTabId.ManorAndCouncil].isUnlocked, "Veteran override unlocks Manor.");
            TestAssert.True(veteran[ProgressiveTabId.PrisonersAndHostages].isUnlocked, "Veteran override unlocks Prisoners.");
            TestAssert.True(veteran[ProgressiveTabId.SpyNetworks].isUnlocked, "Veteran override unlocks Spies.");
            TestAssert.True(veteran[ProgressiveTabId.Universities].isUnlocked, "Veteran override unlocks Universities.");

            // Unlock each progressively
            if (owned.Count > 0) owned[0].ownerLordId = player.id;
            TestAssert.True(CampaignAlertEvaluator.EvaluateSingleTab(state, ProgressiveTabId.ManorAndCouncil).isUnlocked,
                "Owning a fief unlocks Manor & Council.");

            state.dynasty.captives.Add(new CaptivityRecord
            {
                recordId = 1,
                captiveCharId = 99999,
                captorHouseLordId = player.id,
                isActive = true
            });
            TestAssert.True(CampaignAlertEvaluator.EvaluateSingleTab(state, ProgressiveTabId.PrisonersAndHostages).isUnlocked,
                "Holding a captive unlocks Prisoners & Hostages.");

            state.wars.Add(new WarState
            {
                warId = 1,
                isActive = true,
                attackerKingdomIds = new List<int> { player.kingdomId },
                defenderKingdomIds = new List<int> { state.kingdoms[1].id }
            });
            TestAssert.True(CampaignAlertEvaluator.EvaluateSingleTab(state, ProgressiveTabId.SpyNetworks).isUnlocked,
                "Active war unlocks Spy Networks.");

            player.gold = CampaignAlertEvaluator.UniversityWealthUnlockThreshold + 50f;
            TestAssert.True(CampaignAlertEvaluator.EvaluateSingleTab(state, ProgressiveTabId.Universities).isUnlocked,
                "Mid-game wealth unlocks Universities.");
        }

        private static void TestSaveLoadRoundTrip(CongiaWorldBlueprint world)
        {
            CampaignState state = CreateFreshCampaign(world);
            const string sigA = "ChildNeedsTutor:childId=42";
            const string sigB = "EmptyCouncilSeat:count=2";

            CampaignAlertEvaluator.DismissAlert(state, sigA);
            CampaignAlertEvaluator.DismissAlert(state, sigB);
            CampaignAlertEvaluator.MarkTabSeenUnlocked(state, ProgressiveTabId.ManorAndCouncil);

            string json = CampaignSaveStore.SerializeToJson(state, prettyPrint: true);
            CampaignState loaded = CampaignSaveStore.DeserializeFromJson(json);

            TestAssert.NotNull(loaded, "Deserialized CampaignState should not be null.");
            TestAssert.True(CampaignAlertEvaluator.IsAlertDismissed(loaded, sigA), "Signature A should persist across save/load.");
            TestAssert.True(CampaignAlertEvaluator.IsAlertDismissed(loaded, sigB), "Signature B should persist across save/load.");
            TestAssert.True(!CampaignAlertEvaluator.IsAlertDismissed(loaded, "Other:id=1"), "Undismissed signature should remain false.");

            CampaignAlertStateData loadedData = CampaignAlertTracker.GetOrCreate(loaded);
            TestAssert.True(loadedData.seenUnlockedTabs.Contains((int)ProgressiveTabId.ManorAndCouncil),
                "Seen-unlocked tab state should persist across save/load.");
        }

        private static void TestNoFogLeakOnEnemySiege(CongiaWorldBlueprint world)
        {
            CampaignState state = CreateFreshCampaign(world);
            LordState player = state.GetPlayerLord();

            FiefState enemyFief = null;
            for (int i = 0; i < state.fiefs.Count; i++)
            {
                if (state.fiefs[i] != null && state.fiefs[i].ownerKingdomId != player.kingdomId)
                {
                    enemyFief = state.fiefs[i];
                    break;
                }
            }
            TestAssert.NotNull(enemyFief, "Expected at least one enemy fief.");
            enemyFief.siege = new SiegeState { active = true, siegeProgress = 50f, wallIntegrity = 40f };

            List<CampaignAlertItem> alerts = CampaignAlertEvaluator.EvaluateAlerts(state, world, CampaignFeatureFlags.CreateDefaults());
            TestAssert.True(!alerts.Exists(a => a.kind == AlertKind.FiefUnderSiege && a.entityId == enemyFief.fiefId),
                "Alert evaluator must never leak Fog-of-War siege intel on non-owned fiefs.");
        }
    }
}
