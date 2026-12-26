using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using UnityEngine;
using WarGame;
using WarGame.Campaign;
using Random = System.Random;

namespace CampaignSimTests
{
    internal static class KingdomAiTests
    {
        public static void Register(Action<string, Action> run, Func<CongiaWorldBlueprint> getWorld)
        {
            run("KingdomAi_StaggeredScheduleAndPlayerIsolation", () => TestStaggeredScheduleAndPlayerIsolation(getWorld()));
            run("KingdomAi_GovernmentPostureDifferentiation", () => TestGovernmentPostureDifferentiation(getWorld()));
            run("KingdomAi_AntiDeathSpiralRecovery", () => TestAntiDeathSpiralRecovery(getWorld()));
            run("KingdomAi_GenerationalPacingAndAntiBlobCoalition", () => TestGenerationalPacingAndAntiBlobCoalition(getWorld()));
            run("KingdomAi_30YearHeadlessObserverTest_Seeded", () => Test30YearObserver(getWorld()));
            run("KingdomAi_FeatureFlagSafetyAndSaveLoadRoundTrip", () => TestFeatureFlagSafetyAndSaveLoad(getWorld()));
        }

        private static CampaignSimulation CreateSim(CongiaWorldBlueprint world, int kingdomId = 4, int seed = 8801, string saveDir = null)
        {
            var store = !string.IsNullOrEmpty(saveDir) ? new CampaignSaveStore(saveDir) : null;
            var sim = new CampaignSimulation(world, store);
            int startFief = CampaignWorldInitializer.SuggestStartingFief(world, kingdomId);
            sim.StartNewCampaign(kingdomId, startFief, "Observer", "House Watch", "#556677", seed);
            return sim;
        }

        private static void ClearWarsAndNeutralizeRelations(CampaignState state)
        {
            if (state.wars != null)
            {
                for (int i = 0; i < state.wars.Count; i++)
                {
                    if (state.wars[i] != null) state.wars[i].isActive = false;
                }
            }
            for (int i = 0; i < state.kingdoms.Count; i++)
            {
                KingdomState ka = state.kingdoms[i];
                if (ka == null) continue;
                ka.warExhaustion = 0f;
                ka.treasury = 2500f;
                for (int j = 0; j < state.kingdoms.Count; j++)
                {
                    KingdomState kb = state.kingdoms[j];
                    if (kb == null || ka.id == kb.id) continue;
                    if (ka.GetStance(kb.id) == DiplomaticStance.War)
                        ka.SetRelation(kb.id, DiplomaticStance.Neutral, 0);
                }
                LordState ruler = state.GetLord(ka.rulerLordId);
                if (ruler != null) ruler.personality = LordPersonality.Cautious;
            }
        }

        private static void TestStaggeredScheduleAndPlayerIsolation(CongiaWorldBlueprint world)
        {
            CampaignSimulation sim = CreateSim(world, kingdomId: 4, seed: 1001);
            CampaignState st = sim.State;
            KingdomAiWorldState ws = KingdomAiRegistry.GetOrCreate(st);

            // Verify staggered tick assignment across all 6 kingdoms: 1, 6, 11, 16, 21, 26
            int[] expectedDays = { 1, 6, 11, 16, 21, 26 };
            var sortedKids = new List<int>();
            for (int i = 0; i < st.kingdoms.Count; i++) sortedKids.Add(st.kingdoms[i].id);
            sortedKids.Sort();
            TestAssert.Equal(6, sortedKids.Count, "6 kingdoms present");

            for (int i = 0; i < sortedKids.Count; i++)
            {
                KingdomAiProfile p = ws.GetProfile(sortedKids[i]);
                TestAssert.NotNull(p, $"Profile exists for K{sortedKids[i]}");
                TestAssert.Equal(expectedDays[i], p.assignedTickDay, $"K{sortedKids[i]} staggered tick day");
                TestAssert.Equal(0, p.totalMonthlyTicks, $"K{sortedKids[i]} starts at 0 ticks");
            }

            // Advance 1 full 30-day month (starts on Mar 1, steps through Mar 2..30 and Apr 1)
            // and verify each kingdom ticks strictly on its assigned calendar day, exactly once.
            var prevCounts = new Dictionary<int, int>();
            for (int i = 0; i < sortedKids.Count; i++) prevCounts[sortedKids[i]] = 0;

            for (int d = 0; d < 30; d++)
            {
                sim.AdvanceOneDay(advanceArmyMovement: false);
                for (int i = 0; i < sortedKids.Count; i++)
                {
                    int kid = sortedKids[i];
                    KingdomAiProfile p = ws.GetProfile(kid);
                    int delta = p.totalMonthlyTicks - prevCounts[kid];
                    int expectedDelta = (st.day == p.assignedTickDay) ? 1 : 0;
                    TestAssert.Equal(expectedDelta, delta,
                        $"K{kid} delta on step {d} (cal day={st.day}, assigned={p.assignedTickDay})");
                    prevCounts[kid] = p.totalMonthlyTicks;
                }
            }
            for (int i = 0; i < sortedKids.Count; i++)
            {
                KingdomAiProfile p = ws.GetProfile(sortedKids[i]);
                TestAssert.Equal(1, p.totalMonthlyTicks, $"K{sortedKids[i]} ticked exactly once in 30 days");
            }

            // Verify player-ruled kingdom & player-house isolation
            LordState player = st.GetPlayerLord();
            int playerKId = player.kingdomId;
            player.isRuler = true;
            st.GetKingdom(playerKId).rulerLordId = player.id;
            st.GetKingdom(playerKId).treasury = 0f;
            int playerSquadsBefore = player.army.squads.Count;
            while (player.army.squads.Count < 8)
            {
                player.army.squads.Add(new CampaignSquadEntry
                {
                    loadout = EquipmentDatabase.CreateDefaultLoadout(UnitType.Infantry, $"Guard {player.army.squads.Count}"),
                    hpRatio = 1f
                });
            }
            int inflatedPlayerSquads = player.army.squads.Count;
            KingdomAiProfile playerKProfile = ws.GetProfile(playerKId);
            int ticksBefore = playerKProfile.totalMonthlyTicks;

            // Advance another full 30 days: player-ruled kingdom MUST be skipped, player squads MUST NOT be disbanded
            for (int d = 0; d < 30; d++)
                sim.AdvanceOneDay(advanceArmyMovement: false);

            TestAssert.Equal(ticksBefore, playerKProfile.totalMonthlyTicks,
                "Player-ruled kingdom must be skipped by Autonomous Kingdom AI Director");
            TestAssert.Equal(inflatedPlayerSquads, player.army.squads.Count,
                "AI Director must never disband player squads");
            TestAssert.True(playerSquadsBefore > 0, "Sanity: player started with squads");
        }

        private static void TestGovernmentPostureDifferentiation(CongiaWorldBlueprint world)
        {
            CampaignSimulation sim = CreateSim(world, kingdomId: 3, seed: 2002);
            CampaignState st = sim.State;
            ClearWarsAndNeutralizeRelations(st);

            // Force uniform ruler personalities and clear dynasty traits so government type drives posture cleanly
            for (int i = 0; i < st.kingdoms.Count; i++)
            {
                KingdomState k = st.kingdoms[i];
                LordState ruler = st.GetLord(k.rulerLordId);
                if (ruler != null)
                {
                    ruler.personality = k.politicalSystem == PoliticalSystemType.MerchantRepublic ? LordPersonality.Mercantile
                        : (k.politicalSystem == PoliticalSystemType.NomadicClanMeritocracy ? LordPersonality.Warlike
                        : LordPersonality.Cautious);
                }
                DynastyCharacter head = st.dynasty != null ? st.dynasty.GetHouseHead(k.rulerLordId) : null;
                if (head != null)
                {
                    head.traits?.Clear();
                    head.martial = 5;
                    head.stewardship = 5;
                    head.diplomacy = 5;
                }
            }

            KingdomAiWorldState ws = KingdomAiRegistry.GetOrCreate(st);
            ws.threatSnapshot.Clear();

            KingdomStrategicPosture pBalbo = KingdomAiDirector.EvaluateStrategicPosture(st, world, st.GetKingdom(1), ws.GetProfile(1), ws, new Random(1));
            KingdomStrategicPosture pOtter = KingdomAiDirector.EvaluateStrategicPosture(st, world, st.GetKingdom(2), ws.GetProfile(2), ws, new Random(2));
            KingdomStrategicPosture pIppol = KingdomAiDirector.EvaluateStrategicPosture(st, world, st.GetKingdom(5), ws.GetProfile(5), ws, new Random(5));
            KingdomStrategicPosture pLedsia = KingdomAiDirector.EvaluateStrategicPosture(st, world, st.GetKingdom(6), ws.GetProfile(6), ws, new Random(6));

            TestAssert.Equal(KingdomStrategicPosture.Mercantile, pOtter, "Ottermarch (Merchant Republic) evaluates to Mercantile");
            TestAssert.True(pIppol == KingdomStrategicPosture.Opportunistic || pIppol == KingdomStrategicPosture.Expansionist,
                $"Ippolitana (Nomadic Meritocracy) evaluates to Opportunistic/Expansionist (got {pIppol})");
            TestAssert.Equal(KingdomStrategicPosture.Consolidating, pBalbo, "Balboland (Imperial Bureaucracy) evaluates to Consolidating");
            TestAssert.Equal(KingdomStrategicPosture.Consolidating, pLedsia, "Ledsia (Imperial Bureaucracy) evaluates to Consolidating");

            // Verify Ottermarch acts on trade diplomacy (Trade Pacts or Embargo against rival) under neutral peacetime
            KingdomState otter = st.GetKingdom(2);
            otter.SetRelation(1, DiplomaticStance.Rival, -55);
            otter.SetRelation(3, DiplomaticStance.Friendly, 40);
            KingdomAiProfile otterProf = ws.GetProfile(2);
            otterProf.posture = KingdomStrategicPosture.Mercantile;
            otterProf.primaryRivalKingdomId = 1;
            otterProf.lastDiplomacyActionDay = -9999;
            KingdomAiDiplomacy.ExecuteMonthlyDiplomacy(st, world, otter, otterProf, ws, isAtWar: false, new Random(11), null);
            TestAssert.True(otterProf.embargoesIssued > 0 || otterProf.tradePactsProposed > 0,
                "Mercantile Ottermarch executes trade warfare (embargo/pact) against rivals/partners");
        }

        private static void TestAntiDeathSpiralRecovery(CongiaWorldBlueprint world)
        {
            CampaignSimulation sim = CreateSim(world, kingdomId: 4, seed: 3003);
            CampaignState st = sim.State;
            ClearWarsAndNeutralizeRelations(st);

            // Pick AI kingdom 3 (Pikeland) and force severe insolvency with oversized peacetime squads & steward ON
            KingdomState k3 = st.GetKingdom(3);
            k3.treasury = 0f;
            LordState k3Ruler = st.GetLord(k3.rulerLordId);
            k3Ruler.gold = 0f;
            while (k3Ruler.army.squads.Count < 10)
            {
                k3Ruler.army.squads.Add(new CampaignSquadEntry
                {
                    loadout = EquipmentDatabase.CreateDefaultLoadout(UnitType.Infantry, $"Excess {k3Ruler.army.squads.Count}"),
                    hpRatio = 0.9f
                });
            }
            int squadsBefore = k3Ruler.army.squads.Count;

            List<FiefState> k3Fiefs = st.GetFiefsOwnedByKingdom(3);
            for (int i = 0; i < k3Fiefs.Count; i++) k3Fiefs[i].stewardAutoManage = true;

            KingdomFiscalState kf3 = st.economy.GetKingdomFiscal(3);
            if (kf3 != null) kf3.currencyPolicy = CurrencyPolicy.Debased;

            // Run economy directly on a mocked zero-income check or tick with huge debt service so net < 0
            st.economy.loans.Add(new LoanState
            {
                loanId = st.AllocateId(),
                borrowerKingdomId = 3,
                borrowerLordId = k3Ruler.id,
                principal = 20000f,
                remainingBalance = 20000f,
                monthsRemaining = 2,
                status = LoanStatus.Active
            });

            KingdomAiProfile prof = KingdomAiRegistry.GetOrCreate(st).GetOrCreateProfile(3, 11);
            prof.posture = KingdomStrategicPosture.Expansionist;

            KingdomAiEconomy.EvaluateMonthlyEconomy(st, world, k3, prof, isAtWar: false, new Random(7));

            TestAssert.True(prof.inInsolvencyRecovery, "Insolvent kingdom entered recovery mode");
            TestAssert.Equal(KingdomStrategicPosture.Consolidating, prof.posture, "Recovery locks Consolidating posture");
            TestAssert.True(k3Ruler.army.squads.Count < squadsBefore && k3Ruler.army.squads.Count <= KingdomAiEconomy.MinEscortSquadsPerLord,
                $"Excess AI squads disbanded ({squadsBefore} -> {k3Ruler.army.squads.Count})");
            TestAssert.True(prof.squadsDisbandedForDebt > 0, "squadsDisbandedForDebt recorded");
            TestAssert.True(k3.treasury > 0f && k3.treasury <= KingdomAiEconomy.EmergencyTreasuryFloor + 0.01f,
                $"Emergency floor strictly bounded (got {k3.treasury:0.##}, max {KingdomAiEconomy.EmergencyTreasuryFloor})");
            TestAssert.True(prof.emergencyFloorGrantsCount == 1, "Emergency floor applied once");
            if (kf3 != null)
                TestAssert.True(kf3.currencyPolicy != CurrencyPolicy.Debased, "Debased currency reverted during recovery");

            bool anyAiStewardOn = false;
            for (int i = 0; i < k3Fiefs.Count; i++)
            {
                LordState owner = st.GetLord(k3Fiefs[i].ownerLordId);
                if (owner != null && !owner.isPlayer && k3Fiefs[i].stewardAutoManage)
                    anyAiStewardOn = true;
            }
            TestAssert.True(!anyAiStewardOn, "AI Steward auto-spending paused during recovery");
        }

        private static void TestGenerationalPacingAndAntiBlobCoalition(CongiaWorldBlueprint world)
        {
            CampaignSimulation sim = CreateSim(world, kingdomId: 4, seed: 4004);
            CampaignState st = sim.State;
            ClearWarsAndNeutralizeRelations(st);
            KingdomAiWorldState ws = KingdomAiRegistry.GetOrCreate(st);

            // Part A: Consolidation Cooldown blocks offensive war even with huge treasury & Expansionist posture
            KingdomState k5 = st.GetKingdom(5);
            k5.treasury = 50000f;
            k5.warExhaustion = 0f;
            KingdomAiProfile p5 = ws.GetProfile(5);
            p5.posture = KingdomStrategicPosture.Expansionist;
            p5.consolidationUntilDay = st.totalDays + KingdomAiDiplomacy.ConsolidationCooldownMinDays;
            p5.lastOffensiveWarDeclaredDay = -9999;

            TestAssert.True(!KingdomAiDiplomacy.CanInitiateOffensiveWar(st, world, k5, p5, isAtWar: false),
                "Consolidation Cooldown must block offensive war");

            // Regression: legacy DiplomacyTradeSystem.DailyTick on day 21 multiples MUST yield to active Director
            st.GetKingdom(5).SetRelation(4, DiplomaticStance.Rival, -70);
            st.GetLord(st.GetKingdom(5).rulerLordId).personality = LordPersonality.Warlike;
            int warsBeforeLegacyTick = st.wars.Count;
            for (int tick = 1; tick <= 20; tick++)
            {
                st.totalDays = tick * 21;
                DiplomacyTradeSystem.DailyTick(st, world, new Random(tick + 100), null);
            }
            TestAssert.Equal(warsBeforeLegacyTick, st.wars.Count,
                "Legacy DiplomacyTradeSystem.DailyTick must not bypass KingdomAiDirector to declare wars");

            // Once past cooldown + spacing, war gate opens cleanly
            st.totalDays = p5.consolidationUntilDay + 1;
            TestAssert.True(KingdomAiDiplomacy.CanInitiateOffensiveWar(st, world, k5, p5, isAtWar: false),
                "Offensive war gate opens after Consolidation Cooldown expires");

            // Part B: Anti-blob coalition triggers when one kingdom crosses 30% continental fief share (~115/383)
            int blobId = 1;
            int targetCount = (int)Math.Ceiling(st.fiefs.Count * 0.34);
            int assigned = 0;
            for (int i = 0; i < st.fiefs.Count && assigned < targetCount; i++)
            {
                if (st.fiefs[i].ownerKingdomId != blobId)
                {
                    st.fiefs[i].ownerKingdomId = blobId;
                    assigned++;
                }
            }
            // Keep K2 & K4 alive with remaining fiefs, free vassalage so they react independently
            st.GetKingdom(2).suzerainKingdomId = -1;
            st.GetKingdom(4).suzerainKingdomId = -1;

            KingdomAiDiplomacy.RefreshThreatSnapshot(st, ws);
            KingdomThreatEntry blobThreat = ws.GetThreatEntry(blobId);
            TestAssert.NotNull(blobThreat, "Threat entry for blob exists");
            TestAssert.True(blobThreat.coalitionThresholdExceeded,
                $"Blob fief share {blobThreat.fiefShare:0.00} exceeds coalition threshold {KingdomAiDiplomacy.CoalitionFiefShareThreshold:0.00}");

            KingdomAiProfile p2 = ws.GetProfile(2);
            KingdomAiProfile p4 = ws.GetProfile(4);
            p2.coalitionTargetKingdomId = blobId;
            p4.coalitionTargetKingdomId = blobId;
            int opBefore = st.GetKingdom(2).GetRelation(4).opinion;

            KingdomAiDiplomacy.ExecuteMonthlyDiplomacy(st, world, st.GetKingdom(2), p2, ws, isAtWar: false, new Random(19), null);
            TestAssert.Equal(blobId, p2.coalitionTargetKingdomId, "Neighbor flagged blob as coalitionTargetKingdomId");
            TestAssert.Equal(KingdomStrategicPosture.Defensive, p2.posture, "Threatened neighbor locked Defensive coalition posture");
            TestAssert.True(st.GetKingdom(2).GetRelation(4).opinion > opBefore,
                "Threatened neighbors improved mutual opinion for coalition pushback");
            TestAssert.True(st.GetKingdom(2).GetTariff(blobId).embargo,
                "Threatened neighbor imposed embargo against runaway blob");
        }

        private static void Test30YearObserver(CongiaWorldBlueprint world)
        {
            const int years = 30;
            const int totalSimDays = years * 360; // 10,800 days
            const int seed = 202601;

            var sw = Stopwatch.StartNew();
            CampaignSimulation sim = CreateSim(world, kingdomId: 4, seed: seed);
            var skills = new SkillTreeStore(Path.Combine(Application.persistentDataPath, "observer_skills.json"));
            CampaignState st = sim.State;
            KingdomAiWorldState ws = KingdomAiRegistry.GetOrCreate(st);

            // Make player a passive observer in a quiet vassal role (AI kingdoms remain fully autonomous)
            int startWars = st.wars.Count;
            int minTreasuryObserved = int.MaxValue;
            int maxSimultaneousZeroTreasuryMonths = 0;
            var zeroTreasuryStreak = new Dictionary<int, int>();

            for (int d = 0; d < totalSimDays; d++)
            {
                if (st.hasActiveEncounter)
                    sim.AutoResolveActiveEncounter(skills);

                sim.AdvanceOneDay();

                if ((d + 1) % 360 == 0)
                    CampaignSaveStore.PruneMultiGenHistory(st);

                if (d + 1 == 360 || (d + 1) % (360 * 5) == 0)
                {
                    int yr = (d + 1) / 360;
                    int chars = st.dynasty?.characters != null ? st.dynasty.characters.Count : 0;
                    int bonds = st.dynasty?.bonds != null ? st.dynasty.bonds.Count : 0;
                    int tourneys = st.dynasty?.tournaments != null ? st.dynasty.tournaments.Count : 0;
                    Console.WriteLine($"    [Y{yr} @ {sw.Elapsed.TotalSeconds:0.0}s] wars={st.wars.Count}, chars={chars}, bonds={bonds}, tourneys={tourneys}, motions={st.motions.Count}");
                }

                // Track consecutive months a kingdom stays deadlocked at 0 uncia
                if (st.day == 28)
                {
                    for (int i = 0; i < st.kingdoms.Count; i++)
                    {
                        KingdomState k = st.kingdoms[i];
                        if (k == null) continue;
                        if (KingdomAiDiplomacy.GetOwnedFiefCount(st, k.id) <= 0) continue;

                        if ((int)k.treasury < minTreasuryObserved)
                            minTreasuryObserved = (int)k.treasury;

                        zeroTreasuryStreak.TryGetValue(k.id, out int streak);
                        if (k.treasury <= 0.01f) streak++;
                        else streak = 0;
                        zeroTreasuryStreak[k.id] = streak;
                        if (streak > maxSimultaneousZeroTreasuryMonths)
                            maxSimultaneousZeroTreasuryMonths = streak;
                    }
                }
            }
            sw.Stop();

            int totalWarsRecorded = st.wars.Count;
            int peaceTreatiesSigned = 0;
            int offensiveWarsByDirector = 0;
            int floorGrantsTotal = 0;
            int marriagesTotal = 0;
            int maxFiefsOwned = 0;
            float maxInflation = 0f;
            int livingRulers = 0;

            for (int i = 0; i < st.wars.Count; i++)
                if (st.wars[i] != null && !st.wars[i].isActive) peaceTreatiesSigned++;

            for (int i = 0; i < st.kingdoms.Count; i++)
            {
                KingdomState k = st.kingdoms[i];
                if (k == null) continue;
                TestAssert.True(!float.IsNaN(k.treasury) && !float.IsInfinity(k.treasury), $"K{k.id} treasury finite after 30y");

                int fCount = KingdomAiDiplomacy.GetOwnedFiefCount(st, k.id);
                if (fCount > maxFiefsOwned) maxFiefsOwned = fCount;
                if (fCount > 0)
                {
                    LordState ruler = st.GetLord(k.rulerLordId);
                    TestAssert.NotNull(ruler, $"Surviving K{k.id} has a valid ruler after 30y");
                    livingRulers++;
                }

                KingdomAiProfile p = ws.GetProfile(k.id);
                if (p != null)
                {
                    offensiveWarsByDirector += p.offensiveWarsInitiated + p.coalitionWarsJoined;
                    floorGrantsTotal += p.emergencyFloorGrantsCount;
                    marriagesTotal += p.marriagesArranged;
                }

                KingdomFiscalState kf = st.economy?.GetKingdomFiscal(k.id);
                if (kf != null && kf.inflationRate > maxInflation)
                    maxInflation = kf.inflationRate;
            }

            float maxFiefShare = (float)maxFiefsOwned / Math.Max(1, st.fiefs.Count);
            float priceIdx = st.economy != null ? st.economy.globalPriceIndex : 1f;

            Console.WriteLine(
                $"  (30y Observer: {sw.Elapsed.TotalSeconds:0.0}s | wars={totalWarsRecorded} (start={startWars}, dirInit={offensiveWarsByDirector}), " +
                $"peaces={peaceTreatiesSigned}, maxShare={maxFiefShare:0.0%}, livingRulers={livingRulers}, " +
                $"priceIdx={priceIdx:0.00}, maxInfl={maxInflation:0.00}, marriages={marriagesTotal}, floorGrants={floorGrantsTotal}, max0Streak={maxSimultaneousZeroTreasuryMonths}m)");

            TestAssert.Equal(totalSimDays, st.totalDays, "30 years (10,800 days) simulated");
            TestAssert.Equal(383, st.fiefs.Count, "All 383 Congia fiefs intact");
            TestAssert.True(offensiveWarsByDirector >= 2,
                $"KingdomAiDirector must drive generational wars directly (dirInit={offensiveWarsByDirector})");
            TestAssert.True(totalWarsRecorded >= startWars + 2 && peaceTreatiesSigned >= 2,
                $"World stayed alive with multiple wars & peaces over 30y (wars={totalWarsRecorded}, peaces={peaceTreatiesSigned})");
            TestAssert.True(maxFiefShare < 0.70f,
                $"No single kingdom conquered Congia (max share={maxFiefShare:0.0%})");
            TestAssert.True(maxSimultaneousZeroTreasuryMonths < 12,
                $"No kingdom stayed permanently deadlocked at 0 uncia (max streak={maxSimultaneousZeroTreasuryMonths} months)");
            TestAssert.True(livingRulers >= 2, $"Multiple kingdoms remain ruled after 30y ({livingRulers})");
            TestAssert.True(!float.IsNaN(priceIdx) && priceIdx > 0.2f && priceIdx < 6.0f,
                $"Economy price index stable after 30y ({priceIdx:0.00})");
            TestAssert.True(maxInflation < 0.45f,
                $"No runaway Debased Coin hyperinflation (maxInflation={maxInflation:0.00})");
        }

        private static void TestFeatureFlagSafetyAndSaveLoad(CongiaWorldBlueprint world)
        {
            // 1. Audit JsonUtility compatibility on KingdomAiWorldState
            AuditFlatJsonCompatibility(typeof(KingdomAiWorldState), new HashSet<Type>(), "KingdomAiWorldState");

            // 2. Disable all 5 optional feature flags and simulate 1 full year with zero exceptions
            string saveDir = Path.Combine(Application.persistentDataPath, "KingdomAiSaves");
            CampaignSimulation sim = CreateSim(world, kingdomId: 4, seed: 5005, saveDir: saveDir);
            sim.AutosaveIntervalDays = 0;
            CampaignState st = sim.State;
            CampaignFeatureFlags flags = CampaignFeatureFlagsRegistry.Get(st);
            flags.enableFogOfWar = false;
            flags.enableSpyNetworks = false;
            flags.enableFrontierRogues = false;
            flags.enableTournaments = false;
            flags.enableUniversities = false;

            int tourneysBefore = st.dynasty.tournaments != null ? st.dynasty.tournaments.Count : 0;
            for (int d = 0; d < 360; d++)
                sim.AdvanceOneDay(advanceArmyMovement: false);

            KingdomAiWorldState ws = KingdomAiRegistry.GetOrCreate(st);
            int totalSpy = 0, totalUni = 0, totalTourney = 0;
            for (int i = 0; i < ws.profiles.Count; i++)
            {
                totalSpy += ws.profiles[i].spyActionsTaken;
                totalUni += ws.profiles[i].universityActionsTaken;
                totalTourney += ws.profiles[i].tournamentsSponsored;
            }
            TestAssert.Equal(0, totalSpy, "No AI spy actions when enableSpyNetworks=false");
            TestAssert.Equal(0, totalUni, "No AI university actions when enableUniversities=false");
            TestAssert.Equal(0, totalTourney, "No AI tournaments when enableTournaments=false");
            TestAssert.Equal(tourneysBefore, st.dynasty.tournaments != null ? st.dynasty.tournaments.Count : 0,
                "Tournament count unchanged when disabled");

            // 3. Mutate distinctive state on K1 and round-trip Save/Load
            KingdomAiProfile orig = ws.GetProfile(1);
            orig.posture = KingdomStrategicPosture.Defensive;
            orig.assignedTickDay = 1;
            orig.consolidationUntilDay = st.totalDays + 1440;
            orig.primaryRivalKingdomId = 5;
            orig.coalitionTargetKingdomId = 4;
            orig.inInsolvencyRecovery = true;
            orig.emergencyFloorGrantsCount = 3;

            TestAssert.True(sim.SaveStore.SaveSlot("ai_slot", st), "SaveSlot ai_slot");
            CampaignState loaded = sim.SaveStore.LoadSlot("ai_slot");
            TestAssert.NotNull(loaded, "LoadSlot ai_slot");
            KingdomAiWorldState loadedWs = KingdomAiRegistry.GetOrCreate(loaded);
            KingdomAiProfile lp = loadedWs.GetProfile(1);
            TestAssert.NotNull(lp, "Loaded K1 AI profile");
            TestAssert.Equal(orig.posture, lp.posture, "posture preserved");
            TestAssert.Equal(orig.assignedTickDay, lp.assignedTickDay, "assignedTickDay preserved");
            TestAssert.Equal(orig.consolidationUntilDay, lp.consolidationUntilDay, "consolidationUntilDay preserved");
            TestAssert.Equal(orig.primaryRivalKingdomId, lp.primaryRivalKingdomId, "primaryRivalKingdomId preserved");
            TestAssert.Equal(orig.coalitionTargetKingdomId, lp.coalitionTargetKingdomId, "coalitionTargetKingdomId preserved");
            TestAssert.Equal(orig.inInsolvencyRecovery, lp.inInsolvencyRecovery, "inInsolvencyRecovery preserved");
            TestAssert.Equal(orig.emergencyFloorGrantsCount, lp.emergencyFloorGrantsCount, "emergencyFloorGrantsCount preserved");

            // 4. Legacy save JSON without "kingdomAiState" loads cleanly
            string json = CampaignSaveStore.SerializeToJson(st, prettyPrint: false);
            int keyIdx = json.IndexOf(",\"kingdomAiState\":", StringComparison.Ordinal);
            TestAssert.True(keyIdx > 0, "Serialized JSON contains kingdomAiState");
            string stripped = json.Substring(0, keyIdx) + "}";
            CampaignState legacyLoaded = CampaignSaveStore.DeserializeFromJson(stripped);
            TestAssert.NotNull(legacyLoaded, "Legacy JSON deserializes cleanly");
            KingdomAiDirector.EnsureInitialized(legacyLoaded, world, new Random(1));
            TestAssert.Equal(6, KingdomAiRegistry.GetOrCreate(legacyLoaded).profiles.Count,
                "Legacy save initializes all 6 kingdom AI profiles cleanly");
        }

        private static void AuditFlatJsonCompatibility(Type t, HashSet<Type> visited, string path)
        {
            if (t == null || t.IsPrimitive || t.IsEnum || t == typeof(string)) return;
            if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(List<>))
            {
                Type elem = t.GetGenericArguments()[0];
                TestAssert.True(!elem.IsArray && !(elem.IsGenericType && elem.GetGenericTypeDefinition() == typeof(List<>)),
                    $"Nested List unsupported at {path}");
                AuditFlatJsonCompatibility(elem, visited, path + "<>");
                return;
            }
            if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(Dictionary<,>))
                throw new Exception($"Dictionary unsupported by JsonUtility at {path}");
            if (!visited.Add(t)) return;
            TestAssert.True(Attribute.IsDefined(t, typeof(SerializableAttribute)), $"Missing [Serializable] at {path}");
            foreach (FieldInfo fi in t.GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                if (fi.IsInitOnly || fi.IsLiteral || Attribute.IsDefined(fi, typeof(NonSerializedAttribute))) continue;
                AuditFlatJsonCompatibility(fi.FieldType, visited, path + "." + fi.Name);
            }
        }
    }
}
