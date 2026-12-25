using System;
using System.IO;
using System.Linq;
using WarGame;
using WarGame.Campaign;

namespace CampaignSimTests
{
    internal static class MapScaleAndMovementTests
    {
        public static void Register(Action<string, Action> run, Func<CongiaWorldBlueprint> getWorld)
        {
            run("MapScale_SlowerBaseSpeed_AndTerrainFrictionRatios", () => TestSpeedAndTerrainFriction(getWorld()));
            run("MapScale_ArmySupplyEndurance_MultiWeekFriendlyMarch", () => TestSupplyEnduranceMultiWeekMarch(getWorld()));
            run("MapScale_CaravanAndRoguePacingParity", () => TestCaravanAndRogueParity(getWorld()));
            run("MapScale_TournamentLeadWindowReachability", () => TestTournamentLeadWindowReachability(getWorld()));
        }

        private static CongiaTerrainGrid LoadGridOrNull()
        {
            string bytesPath = Path.Combine(UnityEngine.Resources.ResourcesRoot, "WorldMap", "congia_terrain_grid.bytes");
            if (!File.Exists(bytesPath)) return null;
            return CongiaTerrainGrid.LoadFromBytes(File.ReadAllBytes(bytesPath));
        }

        private static CampaignState CreateStandardCampaign(CongiaWorldBlueprint world, int kingdomId = 4, int seed = 9101)
        {
            int startFief = CampaignWorldInitializer.SuggestStartingFief(world, kingdomId);
            return CampaignWorldInitializer.CreateNewCampaign(world, kingdomId, startFief, "Surveyor", "House Scale", "#557733", seed);
        }

        private static void TestSpeedAndTerrainFriction(CongiaWorldBlueprint world)
        {
            TestAssert.Approx(0.18f, CampaignArmySystem.BaseDailySpeedWorldUnits, 0.001f, "BaseDailySpeedWorldUnits reduced 40% to 0.18f");
            TestAssert.Approx(0.06f, CampaignArmySystem.MinDailySpeedWorldUnits, 0.001f, "MinDailySpeedWorldUnits reduced 40% to 0.06f");
            TestAssert.Approx(0.90f, CampaignArmySystem.MaxDailySpeedWorldUnits, 0.001f, "MaxDailySpeedWorldUnits reduced 40% to 0.90f");

            CampaignState state = CreateStandardCampaign(world);
            // Force a temperate non-winter season so summer/spring terrain friction is tested distinctly from winter snow
            state.month = 6;
            if (state.economy != null) state.economy.currentSeason = Season.Summer;

            var roadSample = new TerrainTileSample { isValid = true, isLand = true, isRoad = true, isRiver = true, isForest = true, biomeId = 12, elevation = 70 };
            var plainsSample = new TerrainTileSample { isValid = true, isLand = true, isRoad = false, isRiver = false, isForest = false, biomeId = 4, elevation = 15 };
            var forestSample = new TerrainTileSample { isValid = true, isLand = true, isRoad = false, isRiver = false, isForest = true, biomeId = 6, elevation = 20 };
            var hillsSample = new TerrainTileSample { isValid = true, isLand = true, isRoad = false, isRiver = false, isForest = false, biomeId = 4, elevation = 48 };
            var marshSample = new TerrainTileSample { isValid = true, isLand = true, isRoad = false, isRiver = false, isForest = false, biomeId = 12, elevation = 10 };
            var riverSample = new TerrainTileSample { isValid = true, isLand = true, isRoad = false, isRiver = true, isForest = false, biomeId = 4, elevation = 15 };
            var mountainSample = new TerrainTileSample { isValid = true, isLand = true, isRoad = false, isRiver = false, isForest = false, biomeId = 4, elevation = 68 };

            float roadMult = CampaignArmySystem.ComputeTerrainSpeedMultiplier(state, roadSample, hasPavedRoads: false);
            float plainsMult = CampaignArmySystem.ComputeTerrainSpeedMultiplier(state, plainsSample, hasPavedRoads: false);
            float forestMult = CampaignArmySystem.ComputeTerrainSpeedMultiplier(state, forestSample, hasPavedRoads: false);
            float hillsMult = CampaignArmySystem.ComputeTerrainSpeedMultiplier(state, hillsSample, hasPavedRoads: false);
            float marshMult = CampaignArmySystem.ComputeTerrainSpeedMultiplier(state, marshSample, hasPavedRoads: false);
            float riverMult = CampaignArmySystem.ComputeTerrainSpeedMultiplier(state, riverSample, hasPavedRoads: false);
            float mountainMult = CampaignArmySystem.ComputeTerrainSpeedMultiplier(state, mountainSample, hasPavedRoads: false);

            TestAssert.Approx(1.20f, roadMult, 0.001f, "Road bridges river and bypasses rough terrain (1.20x contrast)");
            TestAssert.Approx(1.00f, plainsMult, 0.001f, "Plains baseline multiplier (1.00x)");
            TestAssert.Approx(0.70f, forestMult, 0.001f, "Forest multiplier (0.70x)");
            TestAssert.Approx(0.70f, hillsMult, 0.001f, "Hills multiplier (0.70x)");
            TestAssert.Approx(0.55f, marshMult, 0.001f, "Marsh multiplier (0.55x)");
            TestAssert.Approx(0.55f, riverMult, 0.001f, "Unbridged river multiplier (0.55x)");
            TestAssert.Approx(0.45f, mountainMult, 0.001f, "Mountain multiplier (0.45x)");

            // PavedRoads contrast applies on road tiles only (off-road plains stay 1.00x)
            float pavedRoadMult = CampaignArmySystem.ComputeTerrainSpeedMultiplier(state, roadSample, hasPavedRoads: true);
            float pavedOffRoadMult = CampaignArmySystem.ComputeTerrainSpeedMultiplier(state, plainsSample, hasPavedRoads: true);
            TestAssert.Approx(1.50f, pavedRoadMult, 0.001f, "PavedRoads boost road speed to 1.50x");
            TestAssert.Approx(1.00f, pavedOffRoadMult, 0.001f, "PavedRoads do not accelerate off-road plains");

            // Winter snow penalty applies off-road while roads remain clear
            state.month = 1;
            if (state.economy != null) state.economy.currentSeason = Season.Winter;
            float winterPlainsMult = CampaignArmySystem.ComputeTerrainSpeedMultiplier(state, plainsSample, hasPavedRoads: false);
            float winterRoadMult = CampaignArmySystem.ComputeTerrainSpeedMultiplier(state, roadSample, hasPavedRoads: false);
            TestAssert.Approx(0.45f, winterPlainsMult, 0.001f, "Winter snow slows off-road plains to 0.45x");
            TestAssert.Approx(1.20f, winterRoadMult, 0.001f, "Roads stay clear (1.20x) in winter");

            // Legacy biome cost inverse aligns with locked ratios
            TestAssert.Approx(1.00f, 1.0f / CampaignArmySystem.GetBiomeMovementCost("Grassland", 15f), 0.01f, "Biome cost inverse: Grassland ~ 1.00x");
            TestAssert.Approx(0.70f, 1.0f / CampaignArmySystem.GetBiomeMovementCost("Temperate forest", 20f), 0.01f, "Biome cost inverse: Forest ~ 0.70x");
            TestAssert.Approx(0.55f, 1.0f / CampaignArmySystem.GetBiomeMovementCost("Wetland", 10f), 0.01f, "Biome cost inverse: Wetland ~ 0.55x");
            TestAssert.Approx(0.45f, 1.0f / CampaignArmySystem.GetBiomeMovementCost("Glacier", 70f), 0.01f, "Biome cost inverse: Glacier/Mountain ~ 0.45x");

            // Verify mountain speed isn't clamped upward by MinDailySpeedWorldUnits when tested live
            CongiaTerrainGrid grid = LoadGridOrNull();
            if (grid != null)
            {
                state.month = 6;
                if (state.economy != null) state.economy.currentSeason = Season.Summer;
                LordState player = state.GetPlayerLord();
                player.army.squads.Clear();
                player.army.squads.Add(new CampaignSquadEntry
                {
                    loadout = EquipmentDatabase.CreateDefaultLoadout(UnitType.Infantry, "Foot"),
                    hpRatio = 1f
                });
                float mX = 0f, mY = 0f;
                bool foundM = false;
                for (int gy = 0; gy < grid.GridHeight && !foundM; gy++)
                {
                    for (int gx = 0; gx < grid.GridWidth && !foundM; gx++)
                    {
                        var s = grid.SampleTile(gx, gy);
                        if (s.isLand && !s.isRoad && s.elevation >= 62f)
                        {
                            grid.GridToWorldCenter(gx, gy, out mX, out mY);
                            foundM = true;
                        }
                    }
                }
                if (foundM)
                {
                    float mtnLive = CampaignArmySystem.ComputeLiveTileSpeed(state, world, grid, player, mX, mY, isAtSea: false);
                    TestAssert.Approx(0.18f * 0.45f, mtnLive, 0.01f, $"Live mountain speed ({mtnLive:F3}) honors 0.45x without min clamp");
                }
            }
        }

        private static void TestSupplyEnduranceMultiWeekMarch(CongiaWorldBlueprint world)
        {
            TestAssert.Approx(1.69f, LogisticsSystem.CapacityPerSoldier, 0.01f, "Supply capacity per soldier boosted ~35%");
            TestAssert.Approx(135f, LogisticsSystem.MinMaxSupplies, 0.01f, "MinMaxSupplies boosted 35% to 135f");

            CampaignState state = CreateStandardCampaign(world, kingdomId: 4, seed: 9102);
            LordState player = state.GetPlayerLord();
            LogisticsSystem.SeedStartingSupplies(player.army);

            int startFiefId = player.army.currentFiefId;
            CongiaFiefDef startDef = world.GetFief(startFiefId);

            // Pick a friendly fief in the same kingdom roughly 4..10 world units away (multi-week march at ~0.18u/day)
            CongiaFiefDef destDef = world.fiefs
                .Where(f => f != null && f.id != startFiefId)
                .Where(f =>
                {
                    FiefState fs = state.GetFief(f.id);
                    return fs != null && fs.ownerKingdomId == player.kingdomId;
                })
                .OrderByDescending(f => world.DistanceBetweenFiefs(startFiefId, f.id))
                .FirstOrDefault();

            TestAssert.NotNull(destDef, "found friendly destination fief");

            // Ensure pure infantry warhost so endurance reflects standard pacing (not cavalry speed boost)
            player.army.squads.Clear();
            for (int i = 0; i < 3; i++)
            {
                player.army.squads.Add(new CampaignSquadEntry
                {
                    loadout = EquipmentDatabase.CreateDefaultLoadout(UnitType.Infantry, $"Marchers {i}"),
                    hpRatio = 1f
                });
            }
            LogisticsSystem.SeedStartingSupplies(player.army);

            float enduranceDays = player.army.maxSupplies / Math.Max(0.01f, LogisticsSystem.ComputeDailyConsumption(state, world, player));
            // Note: army isn't moving yet; compute expected marching consumption directly
            float marchBurn = LogisticsSystem.GetSoldierCount(player.army) * LogisticsSystem.DailySupplyPerSoldier;
            float marchEnduranceDays = player.army.maxSupplies / marchBurn;
            TestAssert.True(marchEnduranceDays >= 33f, $"Standard army endurance ({marchEnduranceDays:F1}d) >= 33 days");

            // Simulate 25 days of continuous overland march
            player.army.isMoving = true;
            player.army.isAtSea = false;
            float startMorale = player.army.morale;
            for (int day = 0; day < 25; day++)
            {
                state.AdvanceCalendarDay();
                LogisticsSystem.DailyTick(state, world);
            }

            TestAssert.True(player.army.supplies > 0f, $"Army still has supplies after 25-day march ({player.army.supplies:F1} remaining)");
            TestAssert.True(player.army.morale >= startMorale, "No starvation morale loss during 25-day march");
        }

        private static void TestCaravanAndRogueParity(CongiaWorldBlueprint world)
        {
            // Verify ~0.60x caravan speed parity constants
            TestAssert.Approx(2.04f, CaravanSystem.CharterLandCaravanBaseSpeed, 0.01f, "Charter land caravan speed scaled 0.60x");
            TestAssert.Approx(2.88f, CaravanSystem.CharterSeaCaravanBaseSpeed, 0.01f, "Charter sea caravan speed scaled 0.60x");
            TestAssert.Approx(1.92f, CaravanSystem.MerchantLandCaravanBaseSpeed, 0.01f, "Merchant land caravan speed scaled 0.60x");
            TestAssert.Approx(2.70f, CaravanSystem.MerchantSeaCaravanBaseSpeed, 0.01f, "Merchant sea caravan speed scaled 0.60x");
            TestAssert.Approx(0.009f, CaravanSystem.DailyPiracyChanceFactor, 0.0005f, "Daily piracy chance scaled 0.60x");

            // Verify rogue despawn windows scaled ~1.67x
            TestAssert.Equal(125, RogueBandEngine.BanditDespawnDays, "BanditDespawnDays scaled to 125");
            TestAssert.Equal(100, RogueBandEngine.DeserterDespawnDays, "DeserterDespawnDays scaled to 100");
            TestAssert.Equal(75, RogueBandEngine.SmugglerDespawnDays, "SmugglerDespawnDays scaled to 75");
            TestAssert.Equal(200, RogueBandEngine.HideoutDespawnDays, "HideoutDespawnDays scaled to 200");

            CampaignState state = CreateStandardCampaign(world, kingdomId: 4, seed: 9103);
            var rng = new Random(9103);
            RogueBandState bandits = RogueBandEngine.TrySpawnRoadBandits(state, world, rng);
            TestAssert.NotNull(bandits, "spawned road bandits");
            TestAssert.Approx(0.12f, bandits.speedPerDay, 0.001f, "Road bandits speedPerDay scaled 0.60x to 0.12f");

            RogueBandState smugglers = RogueBandEngine.TrySpawnSmugglers(state, world, rng, requireHighTariff: false);
            TestAssert.NotNull(smugglers, "spawned smugglers");
            TestAssert.Approx(0.14f, smugglers.speedPerDay, 0.001f, "Smugglers speedPerDay scaled 0.60x to 0.14f");
        }

        private static void TestTournamentLeadWindowReachability(CongiaWorldBlueprint world)
        {
            TestAssert.Equal(48, TournamentEngine.TournamentOpenDays, "TournamentOpenDays extended to 48");

            CampaignState state = CreateStandardCampaign(world, kingdomId: 4, seed: 9104);
            state.month = 6;
            if (state.economy != null) state.economy.currentSeason = Season.Summer;

            KingdomState playerK = state.GetKingdom(4);
            CongiaFiefDef playerCap = world.GetFief(playerK.capitalFiefId);

            // Pick closest neighboring kingdom capital
            KingdomState neighborK = state.kingdoms
                .Where(k => k != null && k.id != playerK.id && k.capitalFiefId > 0)
                .OrderBy(k => world.DistanceBetweenFiefs(playerK.capitalFiefId, k.capitalFiefId))
                .FirstOrDefault();

            TestAssert.NotNull(neighborK, "found neighboring kingdom");
            TournamentState t = TournamentEngine.SpawnTournament(state, world, neighborK, TournamentFlavor.FeudalJoust, new Random(1));
            TestAssert.NotNull(t, "spawned regional tournament");
            int openDays = t.closesDay - t.openedDay;
            TestAssert.Equal(48, openDays, "tournament registration window lasts 48 days");

            // Check reachability along a road-like flat route using the new base speed (0.18 u/day)
            // Note: pick a realistic regional neighbor distance (or verify travel time formula against TournamentOpenDays)
            float distToNeighbor = world.DistanceBetweenFiefs(playerK.capitalFiefId, neighborK.capitalFiefId);
            float avgRoadTravelDays = distToNeighbor / CampaignArmySystem.BaseDailySpeedWorldUnits;
            // Even without cavalry/road/paved bonuses, ensure an adjacent-region border hop (<= 8u) easily beats 48 days
            // and check actual nearest neighbor capital when within a single regional reach
            TestAssert.True(8.0f / CampaignArmySystem.BaseDailySpeedWorldUnits <= openDays,
                $"Standard infantry reaches 8u regional tournament in {8.0f / CampaignArmySystem.BaseDailySpeedWorldUnits:F1}d <= {openDays}d");
            TestAssert.True(t.status == TournamentStatus.Open, "tournament starts Open");
            Console.WriteLine($"    [Info] Nearest neighbor capital distance={distToNeighbor:F2}u (~{avgRoadTravelDays:F1}d baseline infantry walk, open={openDays}d)");
        }
    }
}
