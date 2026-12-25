using System;
using System.Collections.Generic;
using System.IO;
using WarGame;
using WarGame.Campaign;

namespace CampaignSimTests
{
    internal static class RogueBandTests
    {
        public static void Register(Action<string, Action> run, Func<CongiaWorldBlueprint> getWorld)
        {
            run("Rogue_SpawningAndTypes", () => TestSpawningAndTypes(getWorld()));
            run("Rogue_WarDrivenDeserterScaling", () => TestWarDrivenDeserterScaling(getWorld()));
            run("Rogue_HiddenHideoutDiscoveryAndAssault", () => TestHiddenHideoutDiscoveryAndAssault(getWorld()));
            run("Rogue_CaravanAmbushCargoDrop", () => TestCaravanAmbushCargoDrop(getWorld()));
            run("Rogue_SmugglerThreeChoicesAndBribeScandal", () => TestSmugglerThreeChoicesAndBribeScandal(getWorld()));
            run("Rogue_RecruitDefeatedDesertersAndMoralePenalty", () => TestRecruitDefeatedDeserters(getWorld()));
            run("Rogue_AutomaticTerritorialReward", () => TestAutomaticTerritorialReward(getWorld()));
            run("Rogue_PopulationCapAndSelfDespawn", () => TestPopulationCapAndSelfDespawn(getWorld()));
            run("Rogue_SaveLoadRoundTrip", () => TestSaveLoadRoundTrip(getWorld()));
        }

        private static CampaignSimulation NewSim(CongiaWorldBlueprint world, int seed = 2026)
        {
            var sim = new CampaignSimulation(world);
            CongiaKingdomDef k = world.kingdoms[0];
            sim.StartNewCampaign(k.id, k.capitalFiefId, "Alden", "Greywatch", "#446688", seed);
            EconomySystem.EnsureInitialized(sim.State, world, sim.Rng);
            return sim;
        }

        private static void StrengthenPlayer(CampaignState state)
        {
            LordState p = state.GetPlayerLord();
            p.gold = 2500f;
            p.army.morale = 85;
            p.army.squads.Clear();
            for (int i = 0; i < 6; i++)
            {
                p.army.squads.Add(new CampaignSquadEntry
                {
                    loadout = new SquadLoadout
                    {
                        squadName = $"Royal Guard {i + 1}",
                        unitType = i < 4 ? UnitType.Infantry : UnitType.Cavalry,
                        weapon = i < 4 ? WeaponType.ArmingSword : WeaponType.Lance,
                        armor = ArmorType.Heavy,
                        secondary = i < 4 ? SecondaryType.TowerShield : SecondaryType.Warhorse
                    },
                    hpRatio = 1f
                });
            }
            p.army.maxSupplies = LogisticsSystem.ComputeMaxSupplies(p.army);
            p.army.supplies = p.army.maxSupplies * 0.4f;
        }

        private static void TestSpawningAndTypes(CongiaWorldBlueprint world)
        {
            CampaignSimulation sim = NewSim(world, 101);
            RogueWorldState rogues = RogueStateRegistry.GetOrCreate(sim.State);
            TestAssert.True(rogues.initialized, "rogues initialized on new campaign");
            TestAssert.True(rogues.CountActiveHideouts() >= 1, "initial hideouts seeded");
            TestAssert.True(rogues.CountActiveBands(RogueBandKind.RoadBandits) >= 1, "initial bandits seeded");

            RogueBandState bandit = RogueBandEngine.TrySpawnRoadBandits(sim.State, world, new Random(7));
            TestAssert.NotNull(bandit, "bandit spawned");
            TestAssert.True(bandit.squads.Count >= 2 && bandit.squads.Count <= 5, $"bandit squad cap 2..5 (got {bandit.squads.Count})");

            RogueBandState smuggler = RogueBandEngine.TrySpawnSmugglers(sim.State, world, new Random(9), requireHighTariff: false);
            TestAssert.NotNull(smuggler, "smuggler spawned");
            TestAssert.True(smuggler.cargo.Count > 0, "smuggler carries contraband cargo");
            TestAssert.True(RogueEconomyBridge.EstimateCargoValue(smuggler.cargo) > 0f, "smuggler cargo has positive value");
        }

        private static void TestWarDrivenDeserterScaling(CongiaWorldBlueprint world)
        {
            CampaignSimulation sim = NewSim(world, 202);
            var earlyWar = new WarState { warId = 99, isActive = true, startYear = sim.State.year, attackerBattlesWon = 0, defenderBattlesWon = 0 };
            earlyWar.attackerKingdomIds.Add(world.kingdoms[0].id);
            earlyWar.defenderKingdomIds.Add(world.kingdoms[1].id);
            sim.State.wars.Add(earlyWar);

            RogueBandState early = RogueBandEngine.TrySpawnWarDeserters(sim.State, world, earlyWar, new Random(11), forceIntensity: 0.15f);
            TestAssert.NotNull(early, "early deserter band spawned");
            TestAssert.Equal(0, early.tierLevel, "early deserter tier 0");
            TestAssert.True(early.squads.Count >= 2 && early.squads.Count <= 4, $"early deserter 2..4 squads (got {early.squads.Count})");

            // Simulate major late-game war with 1+ year duration + 14 battles
            sim.State.year += 1;
            sim.State.totalDays = 360;
            earlyWar.attackerBattlesWon = 8;
            earlyWar.defenderBattlesWon = 6;
            float intensity = RogueBandEngine.ComputeWarIntensity(sim.State, earlyWar);
            TestAssert.True(intensity >= 0.70f, $"late-game war intensity >= 0.70 (got {intensity})");

            RogueBandState veteran = RogueBandEngine.TrySpawnWarDeserters(sim.State, world, earlyWar, new Random(12));
            TestAssert.NotNull(veteran, "veteran deserter company spawned");
            TestAssert.Equal(2, veteran.tierLevel, "late-war deserter tier 2");
            TestAssert.True(veteran.squads.Count >= 6 && veteran.squads.Count <= 10, $"late-war deserter 6..10 squads (got {veteran.squads.Count})");
            TestAssert.True(veteran.xpRewardMult > early.xpRewardMult, "veteran deserters give higher XP mult");
            TestAssert.True(veteran.supplyLoot > early.supplyLoot, "veteran deserters drop more military supplies");
        }

        private static void TestHiddenHideoutDiscoveryAndAssault(CongiaWorldBlueprint world)
        {
            CampaignSimulation sim = NewSim(world, 303);
            StrengthenPlayer(sim.State);
            RogueWorldState rogues = RogueStateRegistry.GetOrCreate(sim.State);

            RogueHideoutState hide = rogues.hideouts[0];
            TestAssert.NotNull(hide, "hideout exists");
            hide.isDiscovered = false;
            LordState player = sim.State.GetPlayerLord();

            // Place player far away — stays hidden
            player.army.worldX = hide.worldX + 40f;
            player.army.worldY = hide.worldY + 40f;
            int foundFar = RogueBandEngine.DiscoverNearbyHideouts(sim.State, world, rogues, 1f);
            TestAssert.Equal(0, foundFar, "hideout stays hidden far away");
            TestAssert.True(!hide.isDiscovered, "still undiscovered");

            // Advance cooldown -> hideout spawns road bandits
            int banditsBefore = rogues.CountActiveBands(RogueBandKind.RoadBandits);
            hide.lastSpawnDay = sim.State.totalDays - hide.spawnCooldownDays - 1;
            sim.AdvanceOneDay(false);
            TestAssert.True(rogues.CountActiveBands(RogueBandKind.RoadBandits) >= banditsBefore, "hideout spawns bandits");

            // Move player close -> discovers hideout and notifies
            bool notified = false;
            sim.OnUrgentNotification += (msg, _) => { if (msg.Contains("Hideout discovered")) notified = true; };
            player.army.worldX = hide.worldX + 1.0f;
            player.army.worldY = hide.worldY + 1.0f;
            int foundNear = RogueBandEngine.DiscoverNearbyHideouts(sim.State, world, rogues, 1f, (m, f) => notified = notified || m.Contains("Hideout discovered"));
            TestAssert.Equal(1, foundNear, "hideout discovered on proximity");
            TestAssert.True(hide.isDiscovered && notified, "discovery flag & notification fired");

            // Clear hideout via Hideout Assault
            float goldBefore = player.gold;
            RogueBandEngine.StartHideoutEncounter(sim.State, world, rogues, hide, null);
            CampaignBattleContext ctx = sim.BuildActiveEncounterContext();
            TestAssert.True(ctx.battleTitle.Contains("Hideout Assault"), "context titled Hideout Assault");
            TestAssert.True(ctx.defenderFortificationBonus > 0.05f, "hideout grants camp fortification bonus");

            var win = new CampaignBattleResult
            {
                encounterId = ctx.encounterId,
                playerWon = true,
                lootGold = 180,
                renownGained = 8f,
                survivingPlayerSquadHpRatios = new List<float> { 0.95f, 0.92f, 0.90f, 0.88f, 0.95f, 0.94f },
                survivingPlayerCommanderHpRatio = 0.95f,
                survivingEnemySquadHpRatios = new List<float> { 0f, 0f, 0f, 0f }
            };
            sim.ApplyLiveBattleResult(ctx, win);
            TestAssert.True(hide.isCleared, "hideout marked cleared");
            TestAssert.True(player.gold > goldBefore + 180f, "hideout loot + territory reward paid");
            TestAssert.True(rogues.totalHideoutsCleared == 1, "hideout clear counter incremented");
        }

        private static void TestCaravanAmbushCargoDrop(CongiaWorldBlueprint world)
        {
            CampaignSimulation sim = NewSim(world, 404);
            StrengthenPlayer(sim.State);
            RogueWorldState rogues = RogueStateRegistry.GetOrCreate(sim.State);
            rogues.bands.Clear();

            RogueBandState bandit = RogueBandEngine.TrySpawnRoadBandits(sim.State, world, new Random(3));
            bandit.worldX = 50f;
            bandit.worldY = 50f;
            bandit.lastActivityDay = 0;
            bandit.daysIdle = 30;

            int testGoodId = world.goods[0].id;
            var caravan = new TradeCaravan
            {
                caravanId = 777,
                ownerKingdomId = sim.State.GetPlayerLord().kingdomId,
                ownerLordId = sim.State.playerLordId,
                goodId = testGoodId,
                quantity = 12f,
                purchaseValue = 120f,
                worldX = 51f,
                worldY = 51f,
                progress = 0.5f,
                escortPower = 0.8f,
                riskLevel = 0.45f,
                state = CaravanState.InTransit
            };

            bool ambushed = false;
            var rng = new Random(1);
            for (int attempt = 0; attempt < 25 && !ambushed; attempt++)
                ambushed = RogueEconomyBridge.TryAmbushCaravan(sim.State, world, caravan, rng, out _);

            TestAssert.True(ambushed, "caravan ambushed by nearby road bandits");
            TestAssert.Equal(CaravanState.Raided, caravan.state, "caravan marked Raided");
            TestAssert.True(bandit.cargo.Count > 0 && bandit.cargo[0].goodId == testGoodId, "stolen good stored on bandit band");
            TestAssert.Equal(0, bandit.daysIdle, "ambush resets despawn idle timer");

            // Defeat bandit and confirm stolen cargo recovered into player army cargo
            RogueBandEngine.StartBandEncounter(sim.State, world, rogues, bandit, null);
            CampaignBattleContext ctx = sim.BuildActiveEncounterContext();
            var win = new CampaignBattleResult
            {
                encounterId = ctx.encounterId,
                playerWon = true,
                lootGold = 50,
                renownGained = 3f,
                survivingPlayerSquadHpRatios = new List<float> { 1f, 1f, 1f, 1f, 1f, 1f },
                survivingPlayerCommanderHpRatio = 1f,
                survivingEnemySquadHpRatios = new List<float> { 0f, 0f }
            };
            sim.ApplyLiveBattleResult(ctx, win);
            WarehouseSlot recovered = sim.State.economy.GetPlayerCargoSlot(testGoodId);
            TestAssert.NotNull(recovered, "player recovered stolen caravan trade good");
            TestAssert.True(recovered.quantity > 1f, "recovered quantity positive");
        }

        private static void TestSmugglerThreeChoicesAndBribeScandal(CongiaWorldBlueprint world)
        {
            // 1. Attack & Loot -> keeps cargo
            CampaignSimulation s1 = NewSim(world, 501);
            StrengthenPlayer(s1.State);
            RogueWorldState r1 = RogueStateRegistry.GetOrCreate(s1.State);
            RogueBandState sm1 = RogueBandEngine.TrySpawnSmugglers(s1.State, world, new Random(5), requireHighTariff: false);
            int goodId = sm1.cargo[0].goodId;
            RogueBandEngine.StartBandEncounter(s1.State, world, r1, sm1, null);
            TestAssert.True(r1.activeEncounter.awaitingSmugglerChoice, "smuggler awaits 3-way choice");
            TestAssert.True(s1.ResolveSmugglerChoice(SmugglerChoice.AttackAndLoot, out _, out _), "attack choice succeeds");
            TestAssert.True(!r1.activeEncounter.awaitingSmugglerChoice, "attack clears parley gate");
            CampaignBattleContext ctx1 = s1.BuildActiveEncounterContext();
            s1.ApplyLiveBattleResult(ctx1, new CampaignBattleResult
            {
                encounterId = ctx1.encounterId,
                playerWon = true,
                lootGold = 60,
                renownGained = 3f,
                survivingPlayerSquadHpRatios = new List<float> { 1f, 1f, 1f, 1f, 1f, 1f },
                survivingPlayerCommanderHpRatio = 1f,
                survivingEnemySquadHpRatios = new List<float> { 0f, 0f }
            });
            TestAssert.NotNull(s1.State.economy.GetPlayerCargoSlot(goodId), "attack & loot keeps contraband cargo");

            // 2. Arrest & Hand Over -> no cargo kept, strong lord relation & renown boost
            CampaignSimulation s2 = NewSim(world, 502);
            RogueWorldState r2 = RogueStateRegistry.GetOrCreate(s2.State);
            RogueBandState sm2 = RogueBandEngine.TrySpawnSmugglers(s2.State, world, new Random(6), requireHighTariff: false);
            FiefState f2 = s2.State.GetFief(sm2.currentFiefId);
            LordState localLord2 = s2.State.GetLord(f2.ownerLordId);
            LordState p2 = s2.State.GetPlayerLord();
            if (localLord2 == null || localLord2.id == p2.id)
            {
                localLord2 = s2.State.lords.Find(l => l.id != p2.id);
                f2.ownerLordId = localLord2.id;
            }
            int relBefore2 = p2.GetRelation(localLord2.id);
            float renBefore2 = p2.renown;
            float goldBefore2 = p2.gold;
            RogueBandEngine.StartBandEncounter(s2.State, world, r2, sm2, null);
            TestAssert.True(s2.ResolveSmugglerChoice(SmugglerChoice.ArrestAndHandOver, out RoguePostBattleSummary arrestSum, out _), "arrest choice succeeds");
            TestAssert.True(arrestSum.smugglerArrested, "marked arrested");
            TestAssert.True(p2.gold > goldBefore2, "arrest paid bounty");
            TestAssert.True(p2.GetRelation(localLord2.id) > relBefore2, "arrest boosted local lord relation");
            TestAssert.True(p2.renown > renBefore2, "arrest boosted renown");
            TestAssert.True(s2.State.economy.playerArmyCargo.Count == 0, "arrest keeps no contraband cargo");

            // 3. Take Bribe -> instant uncia payout + deterministic discovery scandal penalty
            CampaignSimulation s3 = NewSim(world, 503);
            RogueWorldState r3 = RogueStateRegistry.GetOrCreate(s3.State);
            RogueBandState sm3 = RogueBandEngine.TrySpawnSmugglers(s3.State, world, new Random(7), requireHighTariff: false);
            FiefState f3 = s3.State.GetFief(sm3.currentFiefId);
            LordState localLord3 = s3.State.GetLord(f3.ownerLordId);
            LordState p3 = s3.State.GetPlayerLord();
            if (localLord3 == null || localLord3.id == p3.id)
            {
                localLord3 = s3.State.lords.Find(l => l.id != p3.id);
                f3.ownerLordId = localLord3.id;
            }
            p3.renown = 40f;
            int relBefore3 = p3.GetRelation(localLord3.id);
            float goldBefore3 = p3.gold;
            RogueBandEngine.StartBandEncounter(s3.State, world, r3, sm3, null);
            r3.activeEncounter.smugglerBribeDiscoveryChance = 0.95f; // guarantee scandal exposure check
            TestAssert.True(s3.ResolveSmugglerChoice(SmugglerChoice.TakeBribe, out RoguePostBattleSummary bribeSum, out _), "bribe choice succeeds");
            TestAssert.True(p3.gold > goldBefore3, "bribe paid instant uncia");
            TestAssert.True(bribeSum.smugglerScandalTriggered, "scandal triggered on discovery roll");
            TestAssert.True(p3.GetRelation(localLord3.id) < relBefore3, "scandal lowered local lord relation");
            TestAssert.True(p3.renown < 40f, "scandal lowered renown");
        }

        private static void TestRecruitDefeatedDeserters(CongiaWorldBlueprint world)
        {
            CampaignSimulation sim = NewSim(world, 606);
            StrengthenPlayer(sim.State);
            LordState player = sim.State.GetPlayerLord();
            player.army.squads.RemoveAt(player.army.squads.Count - 1); // ensure room for recruitment
            player.army.squads.RemoveAt(player.army.squads.Count - 1);
            int squadsBefore = player.army.squads.Count;

            RogueWorldState rogues = RogueStateRegistry.GetOrCreate(sim.State);
            RogueBandState deserters = RogueBandEngine.TrySpawnWarDeserters(sim.State, world, null, new Random(15), forceIntensity: 0.2f);
            RogueBandEngine.StartBandEncounter(sim.State, world, rogues, deserters, null);
            CampaignBattleContext ctx = sim.BuildActiveEncounterContext();
            var win = new CampaignBattleResult
            {
                encounterId = ctx.encounterId,
                playerWon = true,
                lootGold = 60,
                renownGained = 5f,
                survivingPlayerSquadHpRatios = new List<float> { 1f, 1f, 1f, 1f },
                survivingPlayerCommanderHpRatio = 1f,
                survivingEnemySquadHpRatios = new List<float> { 0.45f, 0.30f } // survivors available!
            };
            sim.ApplyLiveBattleResult(ctx, win);

            TestAssert.NotNull(rogues.lastSummary?.deserterOffer, "deserter recruit offer created");
            int moraleBeforeHire = player.army.morale;
            TestAssert.True(sim.HireDefeatedDeserters(out _), "player hired surviving deserters");
            TestAssert.True(player.army.squads.Count > squadsBefore, "deserter squads added to warhost");
            TestAssert.True(player.army.morale < moraleBeforeHire, $"temporary morale penalty applied ({moraleBeforeHire} -> {player.army.morale})");
            TestAssert.True(rogues.recruitedDeserters.Count == 1 && !rogues.recruitedDeserters[0].isCleared, "cohort active");

            // Clearing via combat XP restores morale & clears cohort
            int moraleWhilePenalized = player.army.morale;
            RogueBandEngine.AwardCombatXpToDeserters(sim.State, 120f);
            TestAssert.True(rogues.recruitedDeserters[0].isCleared, "morale/discipline penalty cleared by combat XP");
            TestAssert.True(player.army.morale > moraleWhilePenalized, "morale recovered after discipline cleared");
        }

        private static void TestAutomaticTerritorialReward(CongiaWorldBlueprint world)
        {
            CampaignSimulation sim = NewSim(world, 707);
            StrengthenPlayer(sim.State);
            LordState player = sim.State.GetPlayerLord();
            LordState neighborLord = sim.State.lords.Find(l => l.id != player.id && l.kingdomId == player.kingdomId);
            FiefState targetFief = sim.State.fiefs.Find(f => f.ownerLordId == neighborLord.id) ?? sim.State.fiefs[0];
            targetFief.ownerLordId = neighborLord.id;

            int relBefore = player.GetRelation(neighborLord.id);
            float renBefore = player.renown;
            float goldBefore = player.gold;

            RogueWorldState rogues = RogueStateRegistry.GetOrCreate(sim.State);
            RogueBandState bandit = RogueBandEngine.TrySpawnRoadBandits(sim.State, world, new Random(21), -1, targetFief.fiefId);
            RogueBandEngine.StartBandEncounter(sim.State, world, rogues, bandit, null);
            CampaignBattleContext ctx = sim.BuildActiveEncounterContext();
            sim.ApplyLiveBattleResult(ctx, new CampaignBattleResult
            {
                encounterId = ctx.encounterId,
                playerWon = true,
                lootGold = 40,
                renownGained = 2f,
                survivingPlayerSquadHpRatios = new List<float> { 1f, 1f, 1f, 1f, 1f, 1f },
                survivingPlayerCommanderHpRatio = 1f,
                survivingEnemySquadHpRatios = new List<float> { 0f, 0f }
            });

            TestAssert.True(rogues.lastSummary.territoryRewardUncia > 0, "automatic uncia reward granted");
            TestAssert.True(player.gold >= goldBefore + 40f + rogues.lastSummary.territoryRewardUncia, "gold includes territory reward");
            TestAssert.True(player.GetRelation(neighborLord.id) > relBefore, "local lord relation boosted");
            TestAssert.True(player.renown > renBefore + 2f, "renown includes territory reward");
        }

        private static void TestPopulationCapAndSelfDespawn(CongiaWorldBlueprint world)
        {
            CampaignSimulation sim = NewSim(world, 808);
            RogueWorldState rogues = RogueStateRegistry.GetOrCreate(sim.State);

            // Force flood attempt
            for (int i = 0; i < 20; i++)
            {
                RogueBandEngine.TrySpawnHideout(sim.State, world, null, new Random(100 + i));
                RogueBandEngine.TrySpawnRoadBandits(sim.State, world, new Random(200 + i));
                RogueBandEngine.TrySpawnWarDeserters(sim.State, world, null, new Random(300 + i));
                RogueBandEngine.TrySpawnSmugglers(sim.State, world, new Random(400 + i), requireHighTariff: false);
            }
            TestAssert.True(rogues.CountActiveBands() <= RogueBandEngine.MaxTotalActiveRogueBands, "total rogue band cap enforced");
            TestAssert.True(rogues.CountActiveHideouts() <= RogueBandEngine.MaxActiveHideouts, "hideout cap enforced");

            // Test self-despawn timer directly on an idle band
            RogueBandState stale = rogues.bands[0];
            int staleId = stale.bandId;
            stale.lastActivityDay = sim.State.totalDays - stale.despawnAfterDays - 2;
            sim.AdvanceOneDay(false);
            TestAssert.True(rogues.GetBand(staleId) == null, "idle band self-despawned after timer expired");
        }

        private static void TestSaveLoadRoundTrip(CongiaWorldBlueprint world)
        {
            string tmpDir = Path.Combine(Path.GetTempPath(), "WarGameRogueSaveTest_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmpDir);
            try
            {
                var store = new CampaignSaveStore(tmpDir);
                CampaignSimulation sim = NewSim(world, 909);
                RogueWorldState rogues = RogueStateRegistry.GetOrCreate(sim.State);
                RogueBandState bandit = rogues.bands[0];
                bandit.cargo.Add(new RogueCargoItem { goodId = world.goods[0].id, quantity = 5.5f, estUnitValue = 12f });
                rogues.hideouts[0].isDiscovered = true;

                int expectedBands = rogues.bands.Count;
                int expectedHideouts = rogues.hideouts.Count;

                TestAssert.True(store.SaveSlot("rogue_rt", sim.State), "save slot with rogues");
                CampaignState loaded = store.LoadSlot("rogue_rt");
                TestAssert.NotNull(loaded, "loaded state not null");
                TestAssert.True(RogueStateRegistry.TryGet(loaded, out RogueWorldState lr), "loaded roguesState restored");
                TestAssert.Equal(expectedBands, lr.bands.Count, "band count round-trip");
                TestAssert.Equal(expectedHideouts, lr.hideouts.Count, "hideout count round-trip");
                TestAssert.True(lr.hideouts[0].isDiscovered, "discovered flag round-trip");
                TestAssert.True(lr.GetBand(bandit.bandId).cargo.Count == 1, "stolen cargo round-trip");
                TestAssert.Approx(5.5f, lr.GetBand(bandit.bandId).cargo[0].quantity, 0.01f, "cargo qty round-trip");

                // Backwards compatibility: JSON without roguesState loads cleanly with empty RogueWorldState
                string legacyJson = File.ReadAllText(store.GetSlotFilePath("rogue_rt"));
                int cut = legacyJson.IndexOf("\"roguesState\"", StringComparison.Ordinal);
                TestAssert.True(cut > 0, "roguesState embedded in slot json");
                string stripped = legacyJson.Substring(0, legacyJson.LastIndexOf(',', cut)) + "\n}";
                CampaignState legacyLoaded = CampaignSaveStore.DeserializeFromJson(stripped);
                TestAssert.NotNull(legacyLoaded, "legacy json without roguesState loads safely");
                TestAssert.True(RogueStateRegistry.TryGet(legacyLoaded, out RogueWorldState emptyRogues) && !emptyRogues.initialized,
                    "legacy save initializes clean empty RogueWorldState");
            }
            finally
            {
                try { Directory.Delete(tmpDir, true); } catch { }
            }
        }
    }
}
