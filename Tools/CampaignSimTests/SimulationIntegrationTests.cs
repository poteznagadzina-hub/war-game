using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using WarGame;
using WarGame.Campaign;

namespace CampaignSimTests
{
    internal static class SimulationIntegrationTests
    {
        public static void Register(Action<string, Action> run, Func<CongiaWorldBlueprint> getWorld)
        {
            run("CampaignSim_RealTimeSpeeds_CalendarRollover_And30DayAutosave", () => TestSpeedsCalendarAndAutosave(getWorld()));
            run("CampaignSim_CouncilMotionWiring_AndIndependenceWar", () => TestCouncilWiringAndIndependence(getWorld()));
            run("CampaignSim_EncounterLifecycle_AutoResolveAndWithdraw", () => TestEncounterLifecycle(getWorld()));
            run("CampaignSim_120DayFullCongiaSoakTest_InvariantsAndReload", () => Test120DaySoak(getWorld()));
        }

        private static void TestSpeedsCalendarAndAutosave(CongiaWorldBlueprint world)
        {
            string saveDir = Path.Combine(Application.persistentDataPath, "SimAutosaveTest");
            var store = new CampaignSaveStore(saveDir);
            var sim = new CampaignSimulation(world, store);

            int stateChangedCalls = 0;
            sim.OnStateChanged += () => stateChangedCalls++;

            int startFief = CampaignWorldInitializer.SuggestStartingFief(world, 2);
            sim.StartNewCampaign(2, startFief, "Vance", "House Clock", "#3377AA", 501);
            TestAssert.True(sim.IsPaused && sim.SpeedLevel == 0, "Starts paused");

            // Paused -> TickRealTime does nothing
            sim.TickRealTime(0.25f);
            TestAssert.Equal(0, sim.State.totalDays, "No days elapsed while paused");

            // Speed 3 (4x) at 1.2 days/sec -> 0.25s => 1.2 days => 1 day advanced!
            sim.SetSpeed(3);
            TestAssert.True(!sim.IsPaused && sim.SpeedLevel == 3, "Speed 3 set");
            sim.TickRealTime(0.25f);
            TestAssert.Equal(1, sim.State.totalDays, "1 day elapsed on 0.25s at 4x");

            // Advance to day 30 -> triggers autosave AND month rollover (started Mar 1 -> Apr 1 on day 30)
            while (sim.State.totalDays < 30)
                sim.AdvanceOneDay();

            TestAssert.Equal(30, sim.State.totalDays, "totalDays == 30");
            TestAssert.Equal(4, sim.State.month, "Month rolled over from 3 to 4");
            TestAssert.Equal(1, sim.State.day, "Day rolled over to 1");
            TestAssert.True(store.HasAutosave(), "30-day periodic autosave written");

            var autosaved = store.LoadAutosave();
            TestAssert.NotNull(autosaved, "Autosave readable");
            TestAssert.Equal(30, autosaved.totalDays, "Autosave day == 30");

            // LoadCampaignState resumes paused with restored state
            TestAssert.True(sim.LoadCampaignState(autosaved), "LoadCampaignState succeeded");
            TestAssert.True(sim.IsPaused, "Loaded state starts paused");
            TestAssert.True(stateChangedCalls > 30, "OnStateChanged fired consistently");
        }

        private static void TestCouncilWiringAndIndependence(CongiaWorldBlueprint world)
        {
            var sim = new CampaignSimulation(world, null);
            int startFief = CampaignWorldInitializer.SuggestStartingFief(world, 4);
            sim.StartNewCampaign(4, startFief, "Councilor", "House Pact", "#AA4422", 502);

            var player = sim.State.GetPlayerLord();
            player.influence = 300f;

            // Propose TradePact with Kingdom 2 (Ottermarch) through PoliticsSystem; CampaignSimulation.AdvanceOneDay must wire passed motion -> DiplomacyTradeSystem!
            var pactDraft = new PoliticalMotion
            {
                kingdomId = 4,
                motionType = MotionType.TradePact,
                proposerLordId = player.id,
                targetKingdomId = 2
            };
            TestAssert.True(PoliticsSystem.ProposeMotion(sim.State, world, pactDraft, out string pMsg), "Propose TradePact: " + pMsg);
            var motion = sim.State.motions.Last();
            foreach (var l in sim.State.GetLordsInKingdom(4))
            {
                l.influence = Math.Max(l.influence, 40f);
                PoliticsSystem.CastVote(sim.State, motion.motionId, l.id, 1, 20f, out _);
            }
            for (int d = 0; d < PoliticsSystem.DefaultCouncilMotionDays + 2; d++)
                sim.AdvanceOneDay();

            TestAssert.True(motion.resolved, "TradePact motion resolved");
            float effTariff = DiplomacyTradeSystem.GetEffectiveTariff(sim.State, 4, 2, out bool emb);
            TestAssert.True(!emb && effTariff <= 0.001f, $"Passed TradePact motion wired to DiplomacyTradeSystem (tariff={effTariff})");

            // DeclareIndependence via CampaignSimulation -> spawns rebel kingdom AND automatic War of Independence!
            bool urgentFired = false;
            sim.OnUrgentNotification += (msg, fid) =>
            {
                if (msg != null && msg.IndexOf("Independence", StringComparison.OrdinalIgnoreCase) >= 0)
                    urgentFired = true;
            };
            TestAssert.True(sim.DeclareIndependence("Free Hazel", out int rebelKid, out string indMsg), "DeclareIndependence: " + indMsg);
            TestAssert.True(rebelKid > 6 && rebelKid < 255, "Valid rebel kingdom ID");
            TestAssert.True(DiplomacyTradeSystem.AreAtWar(sim.State, 4, rebelKid), "War of Independence automatically declared against former liege!");
            TestAssert.True(urgentFired, "Urgent notification fired for Independence");
        }

        private static void TestEncounterLifecycle(CongiaWorldBlueprint world)
        {
            var sim = new CampaignSimulation(world, null);
            int startFief = CampaignWorldInitializer.SuggestStartingFief(world, 5);
            sim.StartNewCampaign(5, startFief, "Subutai", "Clan Duel", "#CCAA22", 503);
            var player = sim.State.GetPlayerLord();
            var rival = sim.State.GetLordsInKingdom(5).First(l => l.id != player.id);

            // Spawn a ClanChallenge and resolve via CampaignSimulation.ResolveClanChallenge(0 = ClanDuel)
            var ch = new ClanChallengeEvent
            {
                challengeId = sim.State.AllocateId(),
                challengerLordId = rival.id,
                targetLordId = player.id,
                disputedFiefId = startFief,
                bloodTributeCost = 200f,
                resolved = false,
                summary = "Steppe Challenge"
            };
            sim.State.clanChallenges.Add(ch);

            bool encEventFired = false;
            sim.OnEncounterTriggered += _ => encEventFired = true;
            sim.SetSpeed(2);

            TestAssert.True(sim.ResolveClanChallenge(ch.challengeId, 0, out string rMsg), "ResolveClanChallenge(0): " + rMsg);
            TestAssert.True(sim.IsPaused, "AutoPauseOnEncounter paused simulation");
            TestAssert.True(encEventFired, "OnEncounterTriggered fired");
            TestAssert.NotNull(sim.BuildActiveEncounterContext(), "BuildActiveEncounterContext returned valid context");

            // Test WithdrawFromActiveEncounter on ClanDuel -> concedes fief cleanly without crashing
            sim.WithdrawFromActiveEncounter();
            TestAssert.True(!sim.State.hasActiveEncounter, "Active encounter cleared on withdraw");
            TestAssert.Equal(rival.id, sim.State.GetFief(startFief).ownerLordId, "Withdrawing from ClanDuel ceded disputed fief");
        }

        private static void Test120DaySoak(CongiaWorldBlueprint world)
        {
            string saveDir = Path.Combine(Application.persistentDataPath, "SoakSaves");
            var store = new CampaignSaveStore(saveDir);
            var sim = new CampaignSimulation(world, store);
            var skills = new SkillTreeStore(Path.Combine(Application.persistentDataPath, "soak_skills.json"));

            int startFief = CampaignWorldInitializer.SuggestStartingFief(world, 4); // Hazelshore (active Day-1 war!)
            sim.StartNewCampaign(4, startFief, "SoakLord", "House Endurance", "#992233", 2026);
            sim.State.GetFief(startFief).stewardAutoManage = true;

            int autoResolvedEncounters = 0;
            for (int day = 0; day < 120; day++)
            {
                if (sim.State.hasActiveEncounter)
                {
                    sim.AutoResolveActiveEncounter(skills);
                    autoResolvedEncounters++;
                }
                sim.AdvanceOneDay();
            }

            // Verify invariants across entire Congia world after 120 simulated days!
            TestAssert.Equal(120, sim.State.totalDays, "120 days simulated");
            TestAssert.Equal(383, sim.State.fiefs.Count, "All 383 fiefs intact");
            TestAssert.True(sim.State.chronicle.Count > 0, "Chronicle recorded events");

            foreach (var k in sim.State.kingdoms)
            {
                TestAssert.True(!float.IsNaN(k.treasury) && !float.IsInfinity(k.treasury), $"Kingdom {k.id} treasury finite");
                TestAssert.True(!float.IsNaN(k.warExhaustion) && k.warExhaustion >= 0f && k.warExhaustion <= 100.1f,
                    $"Kingdom {k.id} warExhaustion in [0..100]");
            }

            foreach (var f in sim.State.fiefs)
            {
                TestAssert.NotNull(sim.State.GetKingdom(f.ownerKingdomId), $"Fief {f.fiefId} valid ownerKingdom");
                TestAssert.NotNull(sim.State.GetLord(f.ownerLordId), $"Fief {f.fiefId} valid ownerLord");
                TestAssert.True(f.garrisonStrength >= 0 && f.maxGarrison > 0, $"Fief {f.fiefId} valid garrison");
                TestAssert.True(!float.IsNaN(f.loyalty) && f.loyalty >= 0f && f.loyalty <= 100.1f, $"Fief {f.fiefId} loyalty valid");
                TestAssert.True(!float.IsNaN(f.prosperity) && f.prosperity >= 0f && f.prosperity <= 100.1f, $"Fief {f.fiefId} prosperity valid");
            }

            foreach (var l in sim.State.lords)
            {
                TestAssert.True(!float.IsNaN(l.gold) && !float.IsInfinity(l.gold), $"Lord {l.id} gold finite");
                TestAssert.True(!float.IsNaN(l.influence) && !float.IsInfinity(l.influence), $"Lord {l.id} influence finite");
                TestAssert.NotNull(world.GetFief(l.army.currentFiefId), $"Lord {l.id} army on valid fief");
            }

            // Reload Day-120 autosave and verify state integrity
            TestAssert.True(store.HasAutosave(), "Day-120 autosave exists");
            var reloaded = store.LoadAutosave();
            TestAssert.NotNull(reloaded, "Day-120 autosave reloaded");
            TestAssert.Equal(120, reloaded.totalDays, "Reloaded totalDays == 120");
            TestAssert.Equal(383, reloaded.fiefs.Count, "Reloaded fiefs == 383");
            Console.WriteLine($"  (Soak stats: 120d complete, chronicle={sim.State.chronicle.Count}, motions={sim.State.motions.Count}, wars={sim.State.wars.Count}, encountersResolved={autoResolvedEncounters})");
        }
    }
}
