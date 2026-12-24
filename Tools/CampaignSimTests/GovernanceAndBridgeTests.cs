using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using WarGame;
using WarGame.Campaign;

namespace CampaignSimTests
{
    internal static class GovernanceAndBridgeTests
    {
        public static void Register(Action<string, Action> run, Func<CongiaWorldBlueprint> getWorld)
        {
            run("Governance_Buildings_SlotCaps_Upgrade_Demolish_Investments", () => TestBuildingsAndInvestments(getWorld()));
            run("Governance_Taxes_LoyaltyUnrest_StewardAI_MonthlyEconomy", () => TestTaxesUnrestStewardAndEconomy(getWorld()));
            run("Governance_Recruitment_Locks_StrategicDiscounts_Reinforce", () => TestRecruitmentAndDiscounts(getWorld()));
            run("BattleBridge_All13CongiaBiomes_TerrainMappingAndGarrison", () => TestTerrainMappingAndGarrison(getWorld()));
            run("BattleBridge_AutoResolve_ApplyOutcome_SiegeAndClanDuel", () => TestBattleBridgeOutcomes(getWorld()));
            run("SaveLoad_MidCampaignComplexState_FullRoundTrip", () => TestMidCampaignSaveLoadRoundTrip(getWorld()));
            run("EdgeCases_HarborWater_OccupiedLocks_GarrisonBounds_AntiSoftLock", () => TestGovernanceAndBridgeEdgeCases(getWorld()));
            run("ExtendedBuildings_Lv10_SeaSpeed_SupplyStock_And_OriginBonuses", () => TestExtendedBuildingsAndOriginBonuses(getWorld()));
        }

        private static void TestBuildingsAndInvestments(CongiaWorldBlueprint world)
        {
            int startFief = CampaignWorldInitializer.SuggestStartingFief(world, 4);
            var state = CampaignWorldInitializer.CreateNewCampaign(world, 4, startFief, "Steward", "House Builder", "#775533", 401);
            var player = state.GetPlayerLord();
            var fief = state.GetFief(startFief);
            player.gold = 10000f;

            // Verify tier slot caps
            TestAssert.Equal(3, BuildingDatabase.GetMaxBuildingSlots(FiefTier.Village), "Village slots=3");
            TestAssert.Equal(5, BuildingDatabase.GetMaxBuildingSlots(FiefTier.Town), "Town slots=5");
            TestAssert.Equal(7, BuildingDatabase.GetMaxBuildingSlots(FiefTier.City), "City slots=7");
            TestAssert.Equal(9, BuildingDatabase.GetMaxBuildingSlots(FiefTier.Capital), "Capital slots=9");

            // Clear pre-seeded buildings so we have deterministic slots
            fief.buildings.Clear();
            fief.tier = FiefTier.Village; // 3 slots max

            var rng = new System.Random(11);

            // Build Granary Lv1 -> upgrade Lv2 -> upgrade Lv3
            TestAssert.True(FiefGovernanceSystem.StartOrUpgradeBuilding(state, world, player.id, fief.fiefId, BuildingType.Granary, -1, out string m1),
                "Start Granary Lv1: " + m1);
            TestAssert.True(fief.hasActiveConstruction, "Construction active");
            int days1 = fief.activeConstruction.daysRemaining;
            for (int d = 0; d < days1; d++)
            {
                state.AdvanceCalendarDay();
                FiefGovernanceSystem.DailyTick(state, world, rng);
            }
            TestAssert.True(!fief.hasActiveConstruction, "Granary Lv1 completed");
            TestAssert.Equal(1, fief.GetBuildingLevel(BuildingType.Granary), "Granary Lv1 built");

            // Upgrade slot 0 -> Lv2
            TestAssert.True(FiefGovernanceSystem.StartOrUpgradeBuilding(state, world, player.id, fief.fiefId, BuildingType.Granary, 0, out string m2),
                "Upgrade Granary Lv2: " + m2);
            int days2 = fief.activeConstruction.daysRemaining;
            for (int d = 0; d < days2; d++)
            {
                state.AdvanceCalendarDay();
                FiefGovernanceSystem.DailyTick(state, world, rng);
            }
            TestAssert.Equal(2, fief.GetBuildingLevel(BuildingType.Granary), "Granary Lv2 upgraded");

            // Upgrade slot 0 -> Lv3
            TestAssert.True(FiefGovernanceSystem.StartOrUpgradeBuilding(state, world, player.id, fief.fiefId, BuildingType.Granary, 0, out string m3),
                "Upgrade Granary Lv3: " + m3);
            int days3 = fief.activeConstruction.daysRemaining;
            for (int d = 0; d < days3; d++)
            {
                state.AdvanceCalendarDay();
                FiefGovernanceSystem.DailyTick(state, world, rng);
            }
            TestAssert.Equal(3, fief.GetBuildingLevel(BuildingType.Granary), "Granary Lv3 upgraded");

            // Cannot upgrade beyond Lv3
            TestAssert.True(!FiefGovernanceSystem.StartOrUpgradeBuilding(state, world, player.id, fief.fiefId, BuildingType.Granary, 0, out _),
                "Cannot upgrade building past Lv3");

            // Fill remaining 2 Village slots (total 3), then verify 4th slot is rejected!
            fief.buildings.Add(new BuildingSlotState { buildingType = BuildingType.MarketHall, level = 1 });
            fief.buildings.Add(new BuildingSlotState { buildingType = BuildingType.Courthouse, level = 1 });
            TestAssert.True(!FiefGovernanceSystem.StartOrUpgradeBuilding(state, world, player.id, fief.fiefId, BuildingType.Temple, -1, out _),
                "Village cap of 3 slots enforced");

            // Demolish slot 2 (Courthouse) -> back to 2 slots
            TestAssert.True(FiefGovernanceSystem.DemolishBuilding(state, player.id, fief.fiefId, 2, out string dm), "Demolish: " + dm);
            TestAssert.Equal(2, fief.buildings.Count, "Slot count reduced after demolish");

            // Direct Investment + cooldown enforcement
            float prospBefore = fief.prosperity;
            TestAssert.True(FiefGovernanceSystem.PerformInvestment(state, world, player.id, fief.fiefId, InvestmentType.ProsperityGrant, out string invMsg),
                "ProsperityGrant: " + invMsg);
            TestAssert.True(fief.prosperity > prospBefore, "Prosperity increased");
            TestAssert.True(!FiefGovernanceSystem.PerformInvestment(state, world, player.id, fief.fiefId, InvestmentType.CivicFestival, out _),
                "Investment cooldown enforced on immediate retry");
        }

        private static void TestTaxesUnrestStewardAndEconomy(CongiaWorldBlueprint world)
        {
            int startFief = CampaignWorldInitializer.SuggestStartingFief(world, 3);
            var state = CampaignWorldInitializer.CreateNewCampaign(world, 3, startFief, "Taxman", "House Ledger", "#664488", 402);
            var player = state.GetPlayerLord();
            var kingdom = state.GetKingdom(3);
            var fief = state.GetFief(startFief);

            // Set Extortionate taxes and low loyalty to verify tax unrest triggers (<15 -> resets to 30, garrison loss)
            TestAssert.True(FiefGovernanceSystem.SetTaxPolicy(state, player.id, fief.fiefId, TaxPolicy.Extortionate, out string tMsg), tMsg);
            TestAssert.Equal(TaxPolicy.Extortionate, fief.taxPolicy, "TaxPolicy.Extortionate");

            fief.buildings.Clear(); // remove Courthouse/Temple bonuses
            fief.loyalty = 16f;
            fief.garrisonStrength = 100;
            float treasuryBefore = kingdom.treasury;

            var econ = FiefGovernanceSystem.ComputeFiefMonthlyEconomy(state, world, fief);
            TestAssert.True(econ.taxIncome > 0f, "Monthly taxIncome positive");
            TestAssert.True(econ.crownTithe > 0f, "Vassal pays positive crownTithe");
            TestAssert.True(econ.loyaltyDelta < 0f, "Extortionate taxes cause negative loyaltyDelta");

            var rng = new System.Random(22);
            FiefGovernanceSystem.MonthlyTick(state, world, rng);
            TestAssert.True(kingdom.treasury > treasuryBefore, "Crown treasury grew from vassal tithes");
            TestAssert.Approx(30f, fief.loyalty, 0.5f, "Tax unrest (<15 loyalty) reset loyalty to 30");
            TestAssert.True(fief.garrisonStrength < 100, "Tax unrest caused garrison casualties");

            // Steward Auto-Manage test: enable steward, give player > 1000 gold, clear activeConstruction, advance 10 days -> Steward acts!
            fief.loyalty = 75f;
            fief.taxPolicy = TaxPolicy.Normal;
            fief.hasActiveConstruction = false;
            fief.lastInvestmentDay = -999;
            player.gold = 2000f;
            TestAssert.True(FiefGovernanceSystem.ToggleSteward(state, player.id, fief.fiefId, true), "ToggleSteward(true)");
            TestAssert.True(fief.stewardAutoManage, "stewardAutoManage enabled");

            bool stewardActed = false;
            for (int d = 0; d < 20; d++)
            {
                state.AdvanceCalendarDay();
                FiefGovernanceSystem.DailyTick(state, world, rng);
                if (fief.hasActiveConstruction || fief.lastInvestmentDay >= 0)
                {
                    stewardActed = true;
                    break;
                }
            }
            TestAssert.True(stewardActed, "Steward AI automatically started construction or investment when gold > 350");
        }

        private static void TestRecruitmentAndDiscounts(CongiaWorldBlueprint world)
        {
            int startFief = CampaignWorldInitializer.SuggestStartingFief(world, 4);
            var state = CampaignWorldInitializer.CreateNewCampaign(world, 4, startFief, "Captain", "House Steel", "#335577", 403);
            var player = state.GetPlayerLord();
            var fief = state.GetFief(startFief);
            player.gold = 5000f;
            player.rank = NobleRank.Count; // Cap = 6 squads (player starts with 4)
            fief.buildings.Clear();

            // Cavalry should be locked without Stables!
            var cav = EquipmentDatabase.CreateDefaultLoadout(UnitType.Cavalry, "Test Knights");
            FiefGovernanceSystem.GetRecruitmentCost(state, world, player.id, fief.fiefId, cav, out bool cavUnlockedNoStables, out string cavLock);
            TestAssert.True(!cavUnlockedNoStables && !string.IsNullOrEmpty(cavLock), "Cavalry locked without Stables");

            // Add Stables Lv1 -> Cavalry unlocks!
            fief.buildings.Add(new BuildingSlotState { buildingType = BuildingType.Stables, level = 1 });
            int costNoMounts = FiefGovernanceSystem.GetRecruitmentCost(state, world, player.id, fief.fiefId, cav, out bool cavUnlocked, out _);
            TestAssert.True(cavUnlocked && costNoMounts > 0, "Cavalry unlocked with Stables");

            // Add Mounts good charter -> Cavalry gets strategic discount!
            var mountGood = world.goods.First(g => g.GetCategory() == StrategicGoodCategory.Mounts);
            state.tradeCharters.Add(new LordTradeCharter
            {
                charterId = state.AllocateId(),
                lordId = player.id,
                sourceFiefId = fief.fiefId,
                targetMarketId = world.markets[0].id,
                targetKingdomId = 4,
                goodId = mountGood.id,
                monthlyProfitEstimate = 50f,
                strategicCategory = StrategicGoodCategory.Mounts,
                isActive = true
            });
            int costWithMounts = FiefGovernanceSystem.GetRecruitmentCost(state, world, player.id, fief.fiefId, cav, out _, out _);
            TestAssert.True(costWithMounts < costNoMounts, $"Mounts strategic synergy discounted cavalry ({costWithMounts} < {costNoMounts})");

            // Recruit the cavalry squad
            int squadsBefore = player.army.squads.Count;
            TestAssert.True(FiefGovernanceSystem.RecruitSquad(state, world, player.id, fief.fiefId, cav, out string rMsg), "RecruitSquad: " + rMsg);
            TestAssert.Equal(squadsBefore + 1, player.army.squads.Count, "Squad recruited into Warhost");

            // Damage a squad and test ReinforceWarhost
            player.army.squads[0].hpRatio = 0.45f;
            TestAssert.True(FiefGovernanceSystem.ReinforceWarhost(state, player.id, fief.fiefId, out string rfMsg), "ReinforceWarhost: " + rfMsg);
            TestAssert.Approx(1.0f, player.army.squads[0].hpRatio, 0.01f, "Squad reinforced to full HP");
        }

        private static void TestTerrainMappingAndGarrison(CongiaWorldBlueprint world)
        {
            // Collect all distinct biomes present in Congia and verify all 13 biome IDs (0..12) map cleanly
            var seenBiomes = new HashSet<int>();
            foreach (var f in world.fiefs)
            {
                seenBiomes.Add(f.biomeId);
                var cfg = CampaignBattleBridge.BuildTerrainConfig(f);
                TestAssert.NotNull(cfg, $"TerrainConfig for fief {f.id}");
                TestAssert.True(!cfg.autoRandomize, $"Fief {f.id} autoRandomize must be false");
                TestAssert.True(cfg.forestDensity >= 0.01f && cfg.forestDensity <= 0.65f, $"Fief {f.id} forestDensity in bounds");
                TestAssert.True(cfg.hillIntensity >= 0.05f && cfg.hillIntensity <= 0.95f, $"Fief {f.id} hillIntensity in bounds");
                if (f.hasRiver) TestAssert.True(cfg.riverMode == RiverMode.Single || cfg.riverMode == RiverMode.Forked, $"River fief {f.id}");
                if (f.isCoastal) TestAssert.True(cfg.seaMode == SeaMode.Coast || cfg.seaMode == SeaMode.Bay, $"Coastal fief {f.id}");
            }
            // Also explicitly test all 13 synthetic biome IDs (0..12)
            string[] biomeNames = {
                "Marine", "Hot desert", "Cold desert", "Savanna", "Grassland", "Tropical seasonal forest",
                "Temperate deciduous forest", "Tropical rainforest", "Temperate rainforest", "Taiga",
                "Tundra", "Glacier", "Wetland"
            };
            for (int b = 0; b < 13; b++)
            {
                var synthetic = new CongiaFiefDef
                {
                    id = 10 + b, biomeId = b, biomeName = biomeNames[b],
                    avgElevation = 25f + b * 4f, hasRiver = (b % 2 == 0), isCoastal = (b % 3 == 0),
                    roadNeighbors = new[] { 1, 2 }
                };
                var cfg = CampaignBattleBridge.BuildTerrainConfig(synthetic);
                TestAssert.True(!cfg.autoRandomize && cfg.forestDensity >= 0.01f && cfg.forestDensity <= 0.65f,
                    $"Biome {b} ({biomeNames[b]}) mapped cleanly: forest={cfg.forestDensity}");
            }

            // Test Garrison generation scaling (small village vs fortified capital)
            var state = CampaignWorldInitializer.CreateNewCampaign(world, 1, CampaignWorldInitializer.SuggestStartingFief(world, 1), "G", "H", "#FFFFFF", 404);
            var capFief = state.GetFief(state.GetKingdom(1).capitalFiefId);
            var capPreset = CampaignBattleBridge.GenerateGarrisonPreset(world, capFief, state.GetKingdom(1));
            TestAssert.NotNull(capPreset, "Capital garrison preset");
            TestAssert.True(capPreset.squads.Count >= 4 && capPreset.squads.Count <= 8, $"Capital garrison 4..8 squads (got {capPreset.squads.Count})");
        }

        private static void TestBattleBridgeOutcomes(CongiaWorldBlueprint world)
        {
            // 1. SiegeAssault victory -> occupies fief + updates warscore + depletes garrison + applies casualties
            int startFief = CampaignWorldInitializer.SuggestStartingFief(world, 4);
            var state = CampaignWorldInitializer.CreateNewCampaign(world, 4, startFief, "Sieger", "House Ram", "#BB2222", 405);
            var player = state.GetPlayerLord();
            var enemyFief = state.fiefs.First(f => f.ownerKingdomId == 5);
            enemyFief.garrisonStrength = 120;
            enemyFief.siege.active = true;
            enemyFief.siege.besiegingArmyLordId = player.id;
            enemyFief.siege.besiegingKingdomId = 4;

            var encSiege = new PendingEncounter
            {
                encounterId = state.AllocateId(),
                kind = EncounterKind.SiegeAssault,
                fiefId = enemyFief.fiefId,
                attackerLordId = player.id,
                defenderLordId = -1,
                isPlayerAttacker = true
            };
            state.activeEncounter = encSiege;
            state.hasActiveEncounter = true;

            var ctx = CampaignBattleBridge.BuildBattleContext(state, world, encSiege);
            TestAssert.NotNull(ctx, "SiegeAssault BattleContext");
            TestAssert.Equal(EncounterKind.SiegeAssault, ctx.kind, "SiegeAssault kind");
            TestAssert.True(ctx.enemyPreset.squads.Count >= 2, "Garrison spawned into enemyPreset");

            var skills = new SkillTreeStore(Path.Combine(Application.persistentDataPath, "bridge_skills.json"));
            var res = CampaignBattleBridge.AutoResolve(ctx, skills, new System.Random(77));
            TestAssert.Equal(ctx.playerPreset.squads.Count, res.survivingPlayerSquadHpRatios.Count, "Surviving player ratio length matches");

            // Force victory to verify occupation + warscore + loot
            res.playerWon = true;
            res.retreated = false;
            res.lootGold = 250;
            res.survivingPlayerSquadHpRatios[0] = 0.0f; // destroy squad 0 to test pruning!
            int squadsBefore = player.army.squads.Count;
            float goldBefore = player.gold;

            CampaignBattleBridge.ApplyBattleOutcome(state, world, ctx, res);
            TestAssert.True(!state.hasActiveEncounter, "Encounter cleared after ApplyBattleOutcome");
            TestAssert.True(enemyFief.IsOccupied && enemyFief.occupierKingdomId == 4 && enemyFief.occupierLordId == player.id,
                "SiegeAssault victory occupied enemy fief");
            TestAssert.True(!enemyFief.siege.active, "Siege cleared on capture");
            TestAssert.Equal(squadsBefore - 1, player.army.squads.Count, "Destroyed squad pruned from Warhost");
            TestAssert.True(player.gold >= goldBefore + 250f, "Loot gold awarded");

            // 2. ClanDuel outcome -> transfers disputed fief on challenger win!
            int startFief5 = CampaignWorldInitializer.SuggestStartingFief(world, 5);
            var stateNomad = CampaignWorldInitializer.CreateNewCampaign(world, 5, startFief5, "Khan", "Clan Steppe", "#DDAA33", 406);
            var nomadPlayer = stateNomad.GetPlayerLord();
            var challenger = stateNomad.GetLordsInKingdom(5).First(l => l.id != nomadPlayer.id);
            var challenge = new ClanChallengeEvent
            {
                challengeId = stateNomad.AllocateId(),
                challengerLordId = challenger.id,
                targetLordId = nomadPlayer.id,
                disputedFiefId = startFief5,
                bloodTributeCost = 300f,
                resolved = false,
                summary = "Test Clan Duel"
            };
            stateNomad.clanChallenges.Add(challenge);
            TestAssert.True(PoliticsSystem.ResolveClanChallenge(stateNomad, world, challenge.challengeId, 0, out PendingEncounter duelEnc, out _),
                "Spawn ClanDuel");
            var duelCtx = CampaignBattleBridge.BuildBattleContext(stateNomad, world, duelEnc);
            var duelRes = CampaignBattleBridge.AutoResolve(duelCtx, skills, new System.Random(88));
            duelRes.playerWon = true;
            float renownBefore = nomadPlayer.renown;
            CampaignBattleBridge.ApplyBattleOutcome(stateNomad, world, duelCtx, duelRes);
            TestAssert.True(challenge.resolved, "ClanChallenge marked resolved after ClanDuel");
            TestAssert.Equal(nomadPlayer.id, stateNomad.GetFief(startFief5).ownerLordId, "Player kept disputed fief after winning ClanDuel");
            TestAssert.True(nomadPlayer.renown > renownBefore, "Player gained Renown after winning ClanDuel");
        }

        private static void TestMidCampaignSaveLoadRoundTrip(CongiaWorldBlueprint world)
        {
            int startFief = CampaignWorldInitializer.SuggestStartingFief(world, 1);
            var state = CampaignWorldInitializer.CreateNewCampaign(world, 1, startFief, "Archivist", "House Vault", "#4466AA", 407);
            var player = state.GetPlayerLord();
            player.gold = 3456.5f;
            player.influence = 88.25f;
            player.army.squads[0].hpRatio = 0.63f;

            // Add active construction, active motion, active charter, and advance 15 days
            var fief = state.GetFief(startFief);
            fief.buildings.Clear();
            FiefGovernanceSystem.StartOrUpgradeBuilding(state, world, player.id, fief.fiefId, BuildingType.MarketHall, -1, out _);
            PoliticsSystem.QueueAnnexedFiefDistribution(state, world, world.fiefs.First(f => f.initialKingdomId != 1).id, 1, player.id);

            var srcDef = world.fiefs.First(f => f.initialKingdomId == 1 && f.localGoodIds.Length > 0);
            state.GetFief(srcDef.id).ownerLordId = player.id;
            var mkt = world.markets.First(m => world.GetFief(m.centerFiefId).initialKingdomId == 2);
            DiplomacyTradeSystem.SignKingdomTradePact(state, 1, 2, out _);
            DiplomacyTradeSystem.CreateTradeCharter(state, world, player.id, srcDef.id, mkt.id, srcDef.localGoodIds[0], out _, out _);

            for (int i = 0; i < 15; i++) state.AdvanceCalendarDay();

            string saveDir = Path.Combine(Application.persistentDataPath, "MidCampaignSaves");
            var store = new CampaignSaveStore(saveDir);
            TestAssert.True(store.SaveSlot("mid_campaign", state), "SaveSlot mid_campaign");
            var loaded = store.LoadSlot("mid_campaign");
            TestAssert.NotNull(loaded, "Loaded mid_campaign");

            TestAssert.Equal(state.totalDays, loaded.totalDays, "totalDays");
            TestAssert.Equal(state.GetDateString(), loaded.GetDateString(), "dateString");
            TestAssert.Approx(state.GetPlayerLord().gold, loaded.GetPlayerLord().gold, 0.01f, "player.gold");
            TestAssert.Approx(0.63f, loaded.GetPlayerLord().army.squads[0].hpRatio, 0.001f, "damaged squad hpRatio preserved");
            TestAssert.True(loaded.GetFief(startFief).hasActiveConstruction, "activeConstruction preserved");
            TestAssert.Equal(state.motions.Count, loaded.motions.Count, "motions.Count preserved");
            TestAssert.Equal(state.tradeCharters.Count, loaded.tradeCharters.Count, "tradeCharters.Count preserved");
            TestAssert.Equal(state.wars.Count, loaded.wars.Count, "wars.Count preserved");
        }

        private static void TestGovernanceAndBridgeEdgeCases(CongiaWorldBlueprint world)
        {
            // 1. HarborWharf requires coastal or river access
            var landlockedDef = world.fiefs.First(f => !f.isCoastal && !f.hasRiver);
            var waterDef = world.fiefs.First(f => f.isCoastal || f.hasRiver);
            var state = CampaignWorldInitializer.CreateNewCampaign(world, landlockedDef.initialKingdomId, landlockedDef.id, "Edge", "House Test", "#556677", 408);
            var player = state.GetPlayerLord();
            player.gold = 5000f;

            var llFief = state.GetFief(landlockedDef.id);
            llFief.buildings.Clear();
            bool harborOnLandlocked = FiefGovernanceSystem.StartOrUpgradeBuilding(state, world, player.id, llFief.fiefId, BuildingType.HarborWharf, -1, out string llReason);
            TestAssert.True(!harborOnLandlocked && !string.IsNullOrEmpty(llReason), "HarborWharf rejected on landlocked riverless fief");

            var wFief = state.GetFief(waterDef.id);
            wFief.ownerKingdomId = player.kingdomId;
            wFief.ownerLordId = player.id;
            wFief.buildings.Clear();
            bool harborOnWater = FiefGovernanceSystem.StartOrUpgradeBuilding(state, world, player.id, wFief.fiefId, BuildingType.HarborWharf, -1, out string wReason);
            TestAssert.True(harborOnWater, "HarborWharf allowed on coastal/river fief: " + wReason);

            // 2. Occupied fief blocks construction and investment
            llFief.occupierKingdomId = (player.kingdomId == 1 ? 2 : 1);
            TestAssert.True(!FiefGovernanceSystem.StartOrUpgradeBuilding(state, world, player.id, llFief.fiefId, BuildingType.Granary, -1, out _),
                "Construction blocked on occupied fief");
            TestAssert.True(!FiefGovernanceSystem.PerformInvestment(state, world, player.id, llFief.fiefId, InvestmentType.ProsperityGrant, out _),
                "Investment blocked on occupied fief");
            llFief.occupierKingdomId = -1;

            // 3. TransferGarrison bounds
            llFief.garrisonStrength = 50;
            llFief.maxGarrison = 200;
            player.army.currentFiefId = llFief.fiefId;
            TestAssert.True(FiefGovernanceSystem.TransferGarrison(state, player.id, llFief.fiefId, 20, out string tgMsg), "TransferGarrison +20: " + tgMsg);
            TestAssert.True(llFief.garrisonStrength <= llFief.maxGarrison, "Garrison bounded by maxGarrison");

            // 4. Anti-soft-lock on total player wipe in ApplyBattleOutcome
            var enemyLord = state.lords.First(l => l.kingdomId != player.kingdomId);
            var wipeEnc = new PendingEncounter
            {
                encounterId = state.AllocateId(),
                kind = EncounterKind.FieldBattle,
                fiefId = llFief.fiefId,
                attackerLordId = player.id,
                defenderLordId = enemyLord.id,
                isPlayerAttacker = true
            };
            state.activeEncounter = wipeEnc;
            state.hasActiveEncounter = true;
            var ctx = CampaignBattleBridge.BuildBattleContext(state, world, wipeEnc);
            var wipeRes = new CampaignBattleResult
            {
                encounterId = ctx.encounterId,
                playerWon = false,
                retreated = false,
                survivingPlayerCommanderHpRatio = 0f,
                survivingPlayerSquadHpRatios = ctx.playerSquadHpRatios.Select(_ => 0f).ToList(),
                survivingEnemyCommanderHpRatio = 0.8f,
                survivingEnemySquadHpRatios = ctx.enemySquadHpRatios.Select(_ => 0.7f).ToList(),
                summaryText = "Catastrophic Defeat"
            };
            CampaignBattleBridge.ApplyBattleOutcome(state, world, ctx, wipeRes);
            TestAssert.True(player.army.commanderHpRatio >= 0.25f, $"Anti-soft-lock recovered commander HP >= 0.25 (got {player.army.commanderHpRatio})");
            TestAssert.True(player.army.GetActiveSquadCount() >= 1, $"Anti-soft-lock preserved/spawned at least 1 battered levy squad (got {player.army.GetActiveSquadCount()})");
            TestAssert.NotNull(world.GetFief(player.army.currentFiefId), "Defeated player retreated to valid fief");
        }

        private static void TestExtendedBuildingsAndOriginBonuses(CongiaWorldBlueprint world)
        {
            var landlockedDef = world.fiefs.First(f => !f.isCoastal && !f.hasRiver);
            var waterDef = world.fiefs.First(f => f.isCoastal || f.hasRiver);
            var state = CampaignWorldInitializer.CreateNewCampaign(world, waterDef.initialKingdomId, waterDef.id, "Master", "House Forge", "#AA4422", 409);
            var player = state.GetPlayerLord();
            player.gold = 250000f;
            player.rank = NobleRank.Sovereign; // Cap = 10 squads

            var fief = state.GetFief(waterDef.id);
            fief.tier = FiefTier.Capital; // 9 slots
            fief.buildings.Clear();

            var rng = new System.Random(99);

            // 1. All 10 legacy buildings (excluding Stables) remain capped at Lv 3
            BuildingType[] lv3Types = {
                BuildingType.Granary, BuildingType.MarketHall, BuildingType.ResourceWorkshop, BuildingType.HarborWharf,
                BuildingType.Barracks, BuildingType.ArcheryGrounds, BuildingType.Fortifications, BuildingType.Courthouse,
                BuildingType.Temple, BuildingType.PavedRoads
            };
            foreach (var bt in lv3Types)
            {
                TestAssert.Equal(3, BuildingDatabase.GetMaxBuildingLevel(bt), $"{bt} max level must stay 3");
            }

            // 2. Stables + 5 new specialist buildings support Lv 1-10
            BuildingType[] lv10Types = {
                BuildingType.Stables, BuildingType.Forge, BuildingType.Fletcher,
                BuildingType.TradePost, BuildingType.Shipyard, BuildingType.Farms
            };
            foreach (var bt in lv10Types)
            {
                TestAssert.Equal(10, BuildingDatabase.GetMaxBuildingLevel(bt), $"{bt} max level must be 10");
                TestAssert.True(FiefGovernanceSystem.StartOrUpgradeBuilding(state, world, player.id, fief.fiefId, bt, -1, out string startMsg),
                    $"Build {bt} Lv1: {startMsg}");
                int d1 = fief.activeConstruction.daysRemaining;
                for (int d = 0; d < d1; d++)
                {
                    state.AdvanceCalendarDay();
                    FiefGovernanceSystem.DailyTick(state, world, rng);
                }
                TestAssert.Equal(1, fief.GetBuildingLevel(bt), $"{bt} completed Lv1");

                // Upgrade all the way from Lv2 through Lv10
                for (int targetLv = 2; targetLv <= 10; targetLv++)
                {
                    TestAssert.True(FiefGovernanceSystem.StartOrUpgradeBuilding(state, world, player.id, fief.fiefId, bt, -1, out string upMsg),
                        $"Upgrade {bt} Lv{targetLv}: {upMsg}");
                    int days = fief.activeConstruction.daysRemaining;
                    for (int d = 0; d < days; d++)
                    {
                        state.AdvanceCalendarDay();
                        FiefGovernanceSystem.DailyTick(state, world, rng);
                    }
                    TestAssert.Equal(targetLv, fief.GetBuildingLevel(bt), $"{bt} reached Lv{targetLv}");
                }

                // Upgrading past Lv10 must fail
                TestAssert.True(!FiefGovernanceSystem.StartOrUpgradeBuilding(state, world, player.id, fief.fiefId, bt, -1, out _),
                    $"{bt} cannot upgrade past Lv10");
            }

            // 3. Shipyard requires water access
            var llFief = state.GetFief(landlockedDef.id);
            llFief.ownerKingdomId = player.kingdomId;
            llFief.ownerLordId = player.id;
            llFief.buildings.Clear();
            TestAssert.True(!FiefGovernanceSystem.StartOrUpgradeBuilding(state, world, player.id, llFief.fiefId, BuildingType.Shipyard, -1, out string shipErr) &&
                !string.IsNullOrEmpty(shipErr), "Shipyard rejected on landlocked riverless fief");

            // 4. Farms supplyStockBonus & TradePost/Shipyard income/bonus aggregation
            FiefBuildingBonuses agg = BuildingDatabase.ComputeFiefBuildingBonuses(fief);
            TestAssert.Equal(250, agg.supplyStockBonus, "Farms Lv10 supplyStockBonus = 250");
            TestAssert.Approx(0.50f, agg.seaSpeedBonusPct, 0.001f, "Shipyard Lv10 seaSpeedBonusPct = 0.50");
            TestAssert.Approx(0.40f, agg.weaponDamageBonusPct, 0.001f, "Forge Lv10 weaponDamageBonusPct = 0.40");
            TestAssert.Approx(0.40f, agg.armorBonusPct, 0.001f, "Forge Lv10 armorBonusPct = 0.40");
            TestAssert.Approx(0.40f, agg.rangedDamageBonusPct, 0.001f, "Fletcher Lv10 rangedDamageBonusPct = 0.40");
            TestAssert.Approx(0.30f, agg.rangedRangeBonusPct, 0.001f, "Fletcher Lv10 rangedRangeBonusPct = 0.30");
            TestAssert.Approx(0.40f, agg.cavalrySpeedBonusPct, 0.001f, "Stables Lv10 cavalrySpeedBonusPct = 0.40");
            TestAssert.Approx(0.50f, agg.courierSpeedBonusPct, 0.001f, "Stables Lv10 courierSpeedBonusPct = 0.50");

            // 5. Shipyard boosts sea speed in CampaignArmySystem (live + daily)
            float seaSpeedWithShipyard = CampaignArmySystem.ComputeLiveTileSpeed(state, world, null, player, waterDef.worldX, waterDef.worldY, isAtSea: true);
            var shipSlot = fief.buildings.First(b => b.buildingType == BuildingType.Shipyard);
            fief.buildings.Remove(shipSlot);
            float seaSpeedNoShipyard = CampaignArmySystem.ComputeLiveTileSpeed(state, world, null, player, waterDef.worldX, waterDef.worldY, isAtSea: true);
            fief.buildings.Add(shipSlot);
            TestAssert.True(seaSpeedWithShipyard > seaSpeedNoShipyard * 1.45f,
                $"Shipyard Lv10 boosted live sea speed ({seaSpeedWithShipyard:0.000} vs {seaSpeedNoShipyard:0.000})");

            // Also verify TradePost increases economy income
            var econWithTrade = FiefGovernanceSystem.ComputeFiefMonthlyEconomy(state, world, fief);
            var tradeSlot = fief.buildings.First(b => b.buildingType == BuildingType.TradePost);
            fief.buildings.Remove(tradeSlot);
            var econNoTrade = FiefGovernanceSystem.ComputeFiefMonthlyEconomy(state, world, fief);
            fief.buildings.Add(tradeSlot);
            TestAssert.True(econWithTrade.taxIncome > econNoTrade.taxIncome && econWithTrade.tradeIncome > econNoTrade.tradeIncome,
                "TradePost boosted both tax and trade income");

            // 6. Recruit Infantry (Forge), Archers (Fletcher), Cavalry (Stables) & check save/load + BattleBridge
            fief.buildings.Add(new BuildingSlotState { buildingType = BuildingType.ArcheryGrounds, level = 1 });
            player.army.squads.Clear();

            var inf = EquipmentDatabase.CreateDefaultLoadout(UnitType.Infantry, "Forged Guard");
            var arc = EquipmentDatabase.CreateDefaultLoadout(UnitType.Archers, "Fletched Bowmen");
            var cav = EquipmentDatabase.CreateDefaultLoadout(UnitType.Cavalry, "Swift Lancers");
            TestAssert.True(FiefGovernanceSystem.RecruitSquad(state, world, player.id, fief.fiefId, inf, out string mInf), "Recruit Inf: " + mInf);
            TestAssert.True(FiefGovernanceSystem.RecruitSquad(state, world, player.id, fief.fiefId, arc, out string mArc), "Recruit Arc: " + mArc);
            TestAssert.True(FiefGovernanceSystem.RecruitSquad(state, world, player.id, fief.fiefId, cav, out string mCav), "Recruit Cav: " + mCav);

            // Round-trip through save/load
            string saveDir = Path.Combine(Application.persistentDataPath, "ExtBuildingSaves");
            var store = new CampaignSaveStore(saveDir);
            TestAssert.True(store.SaveSlot("ext_buildings", state), "SaveSlot ext_buildings");
            var loaded = store.LoadSlot("ext_buildings");
            TestAssert.NotNull(loaded, "LoadSlot ext_buildings");

            var loadedPlayer = loaded.GetPlayerLord();
            var infSpec = NationSpecialtyDatabase.GetSpecialtyForUnit(loadedPlayer.kingdomId, UnitType.Infantry);
            var arcSpec = NationSpecialtyDatabase.GetSpecialtyForUnit(loadedPlayer.kingdomId, UnitType.Archers);
            var cavSpec = NationSpecialtyDatabase.GetSpecialtyForUnit(loadedPlayer.kingdomId, UnitType.Cavalry);

            TestAssert.Equal(3, loadedPlayer.army.squads.Count, "All 3 recruited squads persisted");
            TestAssert.Equal(fief.fiefId, loadedPlayer.army.squads[0].originFiefId, "originFiefId persisted");
            TestAssert.Equal(loadedPlayer.kingdomId, loadedPlayer.army.squads[0].originKingdomId, "originKingdomId persisted");
            TestAssert.Approx(0.40f + infSpec.weaponDamageBonusPct, loadedPlayer.army.squads[0].weaponDamageBonusPct, 0.001f, "Infantry weaponDamageBonusPct persisted");
            TestAssert.Approx(0.40f + infSpec.armorBonusPct, loadedPlayer.army.squads[0].armorBonusPct, 0.001f, "Infantry armorBonusPct persisted");
            TestAssert.Approx(0.40f + arcSpec.rangedDamageBonusPct, loadedPlayer.army.squads[1].rangedDamageBonusPct, 0.001f, "Archer rangedDamageBonusPct persisted");
            TestAssert.Approx(0.30f + arcSpec.rangedRangeBonusPct, loadedPlayer.army.squads[1].rangedRangeBonusPct, 0.001f, "Archer rangedRangeBonusPct persisted");
            TestAssert.Approx(0.40f + cavSpec.cavalrySpeedBonusPct, loadedPlayer.army.squads[2].cavalrySpeedBonusPct, 0.001f, "Cavalry cavalrySpeedBonusPct persisted");
            TestAssert.Approx(0.50f + cavSpec.courierSpeedBonusPct, loadedPlayer.army.squads[2].courierSpeedBonusPct, 0.001f, "Cavalry courierSpeedBonusPct persisted");

            // Propagate through CampaignBattleBridge.BuildBattleContext
            var enemy = loaded.lords.First(l => l.kingdomId != loadedPlayer.kingdomId);
            var enc = new PendingEncounter
            {
                encounterId = loaded.AllocateId(),
                kind = EncounterKind.FieldBattle,
                fiefId = fief.fiefId,
                attackerLordId = loadedPlayer.id,
                defenderLordId = enemy.id,
                isPlayerAttacker = true
            };
            var ctx = CampaignBattleBridge.BuildBattleContext(loaded, world, enc);
            TestAssert.Equal(3, ctx.playerSquadOriginBonuses.Count, "Context has 3 origin bonus entries");
            TestAssert.Approx(0.40f + infSpec.weaponDamageBonusPct, ctx.playerSquadOriginBonuses[0].weaponDamageBonusPct, 0.001f, "Context Inf weaponDamageBonusPct");
            TestAssert.Approx(0.40f + arcSpec.rangedDamageBonusPct, ctx.playerSquadOriginBonuses[1].rangedDamageBonusPct, 0.001f, "Context Arc rangedDamageBonusPct");
            TestAssert.Approx(0.40f + cavSpec.cavalrySpeedBonusPct, ctx.playerSquadOriginBonuses[2].cavalrySpeedBonusPct, 0.001f, "Context Cav cavalrySpeedBonusPct");
            TestAssert.Approx(0.50f + cavSpec.courierSpeedBonusPct, ctx.playerCourierSpeedBonusPct, 0.001f, "Context playerCourierSpeedBonusPct");
        }
    }
}
