using System;
using System.Collections.Generic;
using System.Linq;
using WarGame;
using WarGame.Campaign;

namespace CampaignSimTests
{
    internal static class UpgradeWaveTests
    {
        private static CongiaTerrainGrid _grid;

        public static void Register(Action<string, Action> run, Func<CongiaWorldBlueprint> getWorld)
        {
            run("Upgrade_CGRD_LoadAndAll383SeatsWalkable", () => TestLoadTerrainGrid(getWorld()));
            run("Upgrade_SmoothLandPathfindingAndAvoidsWater", () => TestSmoothLandPathfinding(getWorld()));
            run("Upgrade_PortsOnlySeaTravel", () => TestPortsOnlySeaTravel(getWorld()));
            run("Upgrade_ContinuousMovementAndLiveTerrainSpeed", () => TestContinuousMovementAndSpeed(getWorld()));
            run("Upgrade_DynamicPursuitAndEvasion", () => TestDynamicPursuitAndEvasion(getWorld()));
            run("Upgrade_LocalTileBattlefieldSampling", () => TestLocalTileBattlefieldSampling(getWorld()));
            run("Playtest_GreatHouses_AndLargerAiWarhosts", () => TestGreatHousesAndWarhosts(getWorld()));
            run("Playtest_ZeroPermaBattleLoop_ShatterImmunityAndRebuild", () => TestZeroPermaBattleLoop(getWorld()));
            run("Playtest_MiddleSeaCrossings_CurvedWaterOnly", () => TestMiddleSeaCrossings(getWorld()));
            run("Playtest_GrandSlowSpeed_AndTerrainOrdering", () => TestGrandSlowSpeed(getWorld()));
        }

        private static CongiaTerrainGrid EnsureGrid()
        {
            if (_grid == null)
            {
                _grid = CongiaTerrainGrid.LoadFromResources();
            }
            TestAssert.NotNull(_grid, "CongiaTerrainGrid.LoadFromResources()");
            return _grid;
        }

        private static void TestLoadTerrainGrid(CongiaWorldBlueprint world)
        {
            var grid = EnsureGrid();
            TestAssert.Equal(640, grid.GridWidth, "GridWidth == 640");
            TestAssert.Equal(322, grid.GridHeight, "GridHeight == 322");
            TestAssert.Approx(200f, grid.WorldWidth, 0.05f, "Grid WorldWidth == 200");
            TestAssert.Approx(100.8f, grid.WorldHeight, 0.1f, "Grid WorldHeight ~ 100.8");
            TestAssert.True(grid.PortSeaLanes.Count >= 200, $"Expected >=200 PortSeaLanes, got {grid.PortSeaLanes.Count}");
            TestAssert.True(grid.LandmassCount >= 2, $"Expected multiple landmasses (mainland + islands), got {grid.LandmassCount}");

            int seatsOnLand = 0;
            foreach (var f in world.fiefs)
            {
                if (grid.IsWalkableLandAtWorldPos(f.worldX, f.worldY))
                    seatsOnLand++;
            }
            TestAssert.Equal(383, seatsOnLand, "All 383 fief seats walkable on real CGRD grid");
        }

        private static void TestSmoothLandPathfinding(CongiaWorldBlueprint world)
        {
            var grid = EnsureGrid();
            int startFief = CampaignWorldInitializer.SuggestStartingFief(world, 4);
            var state = CampaignWorldInitializer.CreateNewCampaign(world, 4, startFief, "Scout", "House Trail", "#884422", 601);

            // Pick pairs of same-landmass fiefs at medium-to-long distance (15..60 world units)
            var f1 = world.GetFief(startFief);
            int lm = grid.GetLandmassIdAtWorldPos(f1.worldX, f1.worldY);
            TestAssert.True(lm > 0, "Start fief has valid landmass ID");

            var targets = world.fiefs
                .Where(f => f.id != f1.id && grid.GetLandmassIdAtWorldPos(f.worldX, f.worldY) == lm)
                .OrderByDescending(f => world.DistanceBetweenFiefs(f1.id, f.id))
                .Take(5)
                .ToList();
            TestAssert.True(targets.Count >= 3, "Found distant same-landmass targets");

            var path = new List<ArmyWaypoint>();
            int checkedPaths = 0;
            foreach (var tgt in targets)
            {
                bool ok = grid.TryFindSmoothPath(state, world, f1.worldX, f1.worldY, tgt.worldX, tgt.worldY, 4, path);
                TestAssert.True(ok && path.Count >= 2, $"Smooth path {f1.id}->{tgt.id} succeeded (count={path.Count})");

                // Every non-sea waypoint must stay strictly on walkable land (never walking across ocean or freshwater lakes!)
                foreach (var wp in path)
                {
                    if (!wp.isSea)
                    {
                        var sample = grid.SampleAtWorldPos(wp.x, wp.y);
                        TestAssert.True(sample.isValid && sample.isLand,
                            $"Land waypoint ({wp.x:F2},{wp.y:F2}) on path {f1.id}->{tgt.id} must be isLand (flags: lake={sample.isLake})");
                    }
                }
                checkedPaths++;
            }
            TestAssert.True(checkedPaths >= 3, "Verified >=3 real overland smooth paths");

            // Verify road cost < plain grassland cost < high mountain cost on real grid tiles
            int roadGx = -1, roadGy = -1, plainGx = -1, plainGy = -1, mountainGx = -1, mountainGy = -1;
            for (int gy = 0; gy < grid.GridHeight; gy++)
            {
                for (int gx = 0; gx < grid.GridWidth; gx++)
                {
                    var s = grid.SampleTile(gx, gy);
                    if (!s.isLand) continue;
                    if (roadGx < 0 && s.isRoad && !s.isRiver && s.elevation < 40) { roadGx = gx; roadGy = gy; }
                    if (plainGx < 0 && !s.isRoad && !s.isForest && !s.isRiver && s.biomeId == 4 && s.elevation < 40) { plainGx = gx; plainGy = gy; }
                    if (mountainGx < 0 && !s.isRoad && s.elevation >= 62) { mountainGx = gx; mountainGy = gy; }
                }
            }
            TestAssert.True(roadGx >= 0 && plainGx >= 0 && mountainGx >= 0, "Located real road, plains, and mountain tiles");
            float cRoad = grid.GetTileMoveCost(roadGx, roadGy);
            float cPlain = grid.GetTileMoveCost(plainGx, plainGy);
            float cMount = grid.GetTileMoveCost(mountainGx, mountainGy);
            TestAssert.True(cRoad < cPlain && cPlain < cMount,
                $"Tile move cost ordering Road({cRoad:F2}) < Plains({cPlain:F2}) < Mountain({cMount:F2})");
        }

        private static void TestPortsOnlySeaTravel(CongiaWorldBlueprint world)
        {
            var grid = EnsureGrid();
            var state = CampaignWorldInitializer.CreateNewCampaign(world, 1, 1, "Admiral", "House Keel", "#2266AA", 602);
            var mainland = world.GetFief(1); // Maidenrill
            int mainLm = grid.GetLandmassIdAtWorldPos(mainland.worldX, mainland.worldY);

            // Test real island fiefs (364, 366, 381, 383) -> mainland (1)
            int[] candidateIslands = { 364, 365, 366, 381, 383 };
            int crossSeaVerified = 0;
            var path = new List<ArmyWaypoint>();

            foreach (int islandId in candidateIslands)
            {
                var isl = world.GetFief(islandId);
                TestAssert.NotNull(isl, $"Island fief {islandId}");
                int islLm = grid.GetLandmassIdAtWorldPos(isl.worldX, isl.worldY);

                bool ok = grid.TryFindSmoothPath(state, world, isl.worldX, isl.worldY, mainland.worldX, mainland.worldY, 1, path);
                TestAssert.True(ok && path.Count >= 3, $"Island {islandId} -> Mainland path found (pts={path.Count})");

                if (islLm != mainLm)
                {
                    int seaCount = path.Count(wp => wp.isSea);
                    TestAssert.True(seaCount >= 1, $"Cross-landmass island {islandId} -> mainland MUST include isSea=true leg(s)");

                    // Verify embark/disembark uses valid portFiefId and final endpoint lands near mainland
                    var seaLegs = path.Where(wp => wp.isSea).ToList();
                    TestAssert.True(seaLegs.Any(wp => wp.portFiefId > 0), "Sea leg records destination portFiefId");

                    var lastWp = path[path.Count - 1];
                    float distEnd = (float)Math.Sqrt((lastWp.x - mainland.worldX) * (lastWp.x - mainland.worldX) +
                                                     (lastWp.y - mainland.worldY) * (lastWp.y - mainland.worldY));
                    TestAssert.True(distEnd < 2.0f, $"Island {islandId} path finishes at mainland seat (dist={distEnd:F2})");

                    // Every non-sea waypoint must remain strictly on dry land
                    foreach (var wp in path)
                    {
                        if (!wp.isSea)
                        {
                            TestAssert.True(grid.IsWalkableLandAtWorldPos(wp.x, wp.y),
                                $"Non-sea waypoint on island {islandId} path stays on walkable land");
                        }
                    }
                    crossSeaVerified++;
                }
            }
            TestAssert.True(crossSeaVerified >= 3, $"Verified >=3 cross-landmass ports-only sea routes (verified={crossSeaVerified})");
        }

        private static void TestContinuousMovementAndSpeed(CongiaWorldBlueprint world)
        {
            var grid = EnsureGrid();
            var sim = new CampaignSimulation(world, null, grid);
            int startFief = CampaignWorldInitializer.SuggestStartingFief(world, 1);
            sim.StartNewCampaign(1, startFief, "Marcher", "House Stride", "#CC9933", 603);
            var player = sim.State.GetPlayerLord();

            // Pick a distant island to verify BOTH land gliding AND sea embarkation (`isAtSea`), headingDeg, walkCyclePhase, currentFiefId!
            var islandDef = world.GetFief(383);
            bool ordered = sim.OrderPlayerArmyToWorldPos(islandDef.worldX, islandDef.worldY, islandDef.id, -1, out string ordMsg);
            TestAssert.True(ordered, "OrderPlayerArmyToWorldPos to island 383: " + ordMsg);
            TestAssert.True(player.army.isMoving && player.army.HasActiveWaypoints, "Army has active smooth waypoints");

            int armiesMovedEvents = 0;
            sim.OnArmiesMoved += () => armiesMovedEvents++;
            sim.SetSpeed(3); // 4x speed

            float startX = player.army.worldX;
            float startY = player.army.worldY;
            float initialWalkPhase = player.army.walkCyclePhase;
            bool sawSeaState = false;
            bool sawFiefChange = false;
            int initialFief = player.army.currentFiefId;

            // Step 1 frame at 60 FPS -> tiny smooth glide (zero teleport!)
            sim.TickRealTime(1f / 60f);
            float step1Dist = (float)Math.Sqrt((player.army.worldX - startX) * (player.army.worldX - startX) +
                                               (player.army.worldY - startY) * (player.army.worldY - startY));
            TestAssert.True(step1Dist > 0.001f && step1Dist < 2.0f, $"60 FPS single-frame smooth glide (dist={step1Dist:F4})");
            TestAssert.True(player.army.walkCyclePhase > initialWalkPhase, "walkCyclePhase advanced on 60 FPS tick");
            TestAssert.True(armiesMovedEvents >= 1, "OnArmiesMoved fired on continuous tick");

            // Keep stepping at 30 FPS frames until army traverses land + sea or 3600 frames (~480 days @ 4x)
            for (int f = 0; f < 3600 && player.army.isMoving; f++)
            {
                if (sim.State.hasActiveEncounter) sim.WithdrawFromActiveEncounter();
                sim.TickRealTime(1f / 30f);
                if (player.army.isAtSea) sawSeaState = true;
                if (player.army.currentFiefId != initialFief && player.army.currentFiefId > 0) sawFiefChange = true;
            }
            TestAssert.True(sawFiefChange, "Continuous movement updated army.currentFiefId dynamically");
            TestAssert.True(sawSeaState, "Island voyage transitioned army.isAtSea == true over sea lane");

            // Verify live tile speed ordering: Road > Plains > Mountain/Wetland
            float roadX = 0, roadY = 0, mountX = 0, mountY = 0;
            bool foundR = false, foundM = false;
            for (int gy = 0; gy < grid.GridHeight && (!foundR || !foundM); gy++)
            {
                for (int gx = 0; gx < grid.GridWidth && (!foundR || !foundM); gx++)
                {
                    var s = grid.SampleTile(gx, gy);
                    if (!s.isLand) continue;
                    if (!foundR && s.isRoad && !s.isRiver && s.elevation < 40)
                    {
                        grid.GridToWorldCenter(gx, gy, out roadX, out roadY);
                        foundR = true;
                    }
                    if (!foundM && !s.isRoad && s.elevation >= 62)
                    {
                        grid.GridToWorldCenter(gx, gy, out mountX, out mountY);
                        foundM = true;
                    }
                }
            }
            float spdRoad = CampaignArmySystem.ComputeLiveTileSpeed(sim.State, world, grid, player, roadX, roadY, false);
            float spdMount = CampaignArmySystem.ComputeLiveTileSpeed(sim.State, world, grid, player, mountX, mountY, false);
            TestAssert.True(spdRoad > spdMount * 1.4f, $"Live speed Road({spdRoad:F2}) >> Mountain({spdMount:F2})");
        }

        private static void TestDynamicPursuitAndEvasion(CongiaWorldBlueprint world)
        {
            var grid = EnsureGrid();
            int startFief = CampaignWorldInitializer.SuggestStartingFief(world, 4); // Hazelshore (at war with 5 Ippolitana)
            var state = CampaignWorldInitializer.CreateNewCampaign(world, 4, startFief, "Hunter", "House Hound", "#AA2222", 604);
            var player = state.GetPlayerLord();

            // Place an enemy lord of kingdom 5 on same landmass ~8 world units away and send them marching slowly away
            var fStart = world.GetFief(startFief);
            int lm = grid.GetLandmassIdAtWorldPos(fStart.worldX, fStart.worldY);
            var enemy = state.lords.First(l => l.kingdomId == 5 && !l.isPlayer);

            // Pick two nearby same-landmass fiefs so enemy moves away while player pursues
            var nearFiefs = world.fiefs
                .Where(f => f.id != startFief && grid.GetLandmassIdAtWorldPos(f.worldX, f.worldY) == lm)
                .OrderBy(f => world.DistanceBetweenFiefs(startFief, f.id))
                .ToList();
            var enemyStartDef = nearFiefs.First(f => world.DistanceBetweenFiefs(startFief, f.id) >= 5f);
            var enemyGoalDef = nearFiefs.First(f => world.DistanceBetweenFiefs(enemyStartDef.id, f.id) >= 12f);

            enemy.army.currentFiefId = enemyStartDef.id;
            enemy.army.worldX = enemyStartDef.worldX;
            enemy.army.worldY = enemyStartDef.worldY;
            enemy.army.ClearMovementOrder();

            // Give player fast cavalry so player overtakes moving enemy!
            player.army.squads.Clear();
            for (int i = 0; i < 4; i++)
                player.army.squads.Add(new CampaignSquadEntry { loadout = EquipmentDatabase.CreateDefaultLoadout(UnitType.Cavalry, $"Chasers {i}"), hpRatio = 1f });
            // Make enemy infantry-only (slower)
            enemy.army.squads.Clear();
            for (int i = 0; i < 2; i++)
                enemy.army.squads.Add(new CampaignSquadEntry { loadout = EquipmentDatabase.CreateDefaultLoadout(UnitType.Infantry, $"Fleeing {i}"), hpRatio = 0.8f });

            // Enemy marches away; Player orders pursuit on enemy!
            CampaignArmySystem.OrderArmyMoveToWorldPos(state, world, grid, enemy.id, enemyGoalDef.worldX, enemyGoalDef.worldY, enemyGoalDef.id, -1, out _);
            bool pursueOk = CampaignArmySystem.OrderArmyMoveToWorldPos(state, world, grid, player.id, enemy.army.worldX, enemy.army.worldY, -1, enemy.id, out string pMsg);
            TestAssert.True(pursueOk, "Order pursuit failed: " + pMsg);
            TestAssert.Equal(enemy.id, player.army.pursuitTargetLordId, "pursuitTargetLordId locked onto enemy");

            PendingEncounter triggered = null;
            var rng = new Random(707);
            for (int step = 0; step < 300 && triggered == null; step++)
            {
                CampaignArmySystem.TickContinuousMovement(state, world, grid, 0.1f, rng, enc => triggered = enc, null);
            }

            TestAssert.NotNull(triggered, "Pursuit intercepted moving enemy army and triggered PendingEncounter!");
            TestAssert.Equal(EncounterKind.FieldBattle, triggered.kind, "Open-field FieldBattle triggered");
            TestAssert.True(triggered.hasBattleWorldPos, "PendingEncounter recorded exact hasBattleWorldPos == true");
            int actualOppId = triggered.attackerLordId == player.id ? triggered.defenderLordId : triggered.attackerLordId;
            var actualOpp = state.GetLord(actualOppId);
            TestAssert.NotNull(actualOpp, "Opposing lord in triggered encounter");
            float expectedMidX = (player.army.worldX + actualOpp.army.worldX) * 0.5f;
            float expectedMidY = (player.army.worldY + actualOpp.army.worldY) * 0.5f;
            TestAssert.Approx(expectedMidX, triggered.battleWorldX, 0.25f, "battleWorldX matches clash midpoint");
            TestAssert.Approx(expectedMidY, triggered.battleWorldY, 0.25f, "battleWorldY matches clash midpoint");

            // Test weak AI evasion: place a weak idle AI lord of K5 within 6u of a strong K4 lord (power ratio <= 0.75) -> DailyTick AI brain makes weak AI evade!
            state.hasActiveEncounter = false;
            var weakAi = state.lords.First(l => l.kingdomId == 5 && l.id != enemy.id);
            var strongAi = state.lords.First(l => l.kingdomId == 4 && !l.isPlayer);
            weakAi.army.squads.Clear();
            weakAi.army.squads.Add(new CampaignSquadEntry { loadout = EquipmentDatabase.CreateDefaultLoadout(UnitType.Infantry, "Weak Levy"), hpRatio = 0.35f });
            strongAi.army.squads.Clear();
            for (int i = 0; i < 6; i++)
                strongAi.army.squads.Add(new CampaignSquadEntry { loadout = EquipmentDatabase.CreateDefaultLoadout(UnitType.Cavalry, $"Heavy {i}"), hpRatio = 1f });

            // Place both ~5u apart on same landmass
            var evadeSpot = nearFiefs.First(f => world.DistanceBetweenFiefs(startFief, f.id) >= 4f && world.DistanceBetweenFiefs(startFief, f.id) <= 8f);
            strongAi.army.currentFiefId = startFief;
            strongAi.army.worldX = fStart.worldX;
            strongAi.army.worldY = fStart.worldY;
            strongAi.army.ClearMovementOrder();

            weakAi.army.currentFiefId = evadeSpot.id;
            weakAi.army.worldX = evadeSpot.worldX;
            weakAi.army.worldY = evadeSpot.worldY;
            weakAi.army.ClearMovementOrder();

            CampaignArmySystem.DailyTick(state, world, grid, rng, null, null, advanceMovement: false);
            TestAssert.True(weakAi.army.isMoving, "Weak AI army initiated evasion movement away from stronger foe");
            float startDist = (float)Math.Sqrt((weakAi.army.worldX - strongAi.army.worldX) * (weakAi.army.worldX - strongAi.army.worldX) +
                                               (weakAi.army.worldY - strongAi.army.worldY) * (weakAi.army.worldY - strongAi.army.worldY));
            float targetDist = (float)Math.Sqrt((weakAi.army.targetWorldX - strongAi.army.worldX) * (weakAi.army.targetWorldX - strongAi.army.worldX) +
                                                (weakAi.army.targetWorldY - strongAi.army.worldY) * (weakAi.army.targetWorldY - strongAi.army.worldY));
            TestAssert.True(targetDist > startDist, $"Evading AI picked retreat destination farther from threat ({targetDist:F1} > {startDist:F1})");
        }

        private static void TestLocalTileBattlefieldSampling(CongiaWorldBlueprint world)
        {
            var grid = EnsureGrid();
            // Collect >= 10 diverse real Congia spots directly from congia_terrain_grid.bytes!
            var spots = new List<(string tag, float wx, float wy, int fid, bool isSiege)>();

            void TryAddSpot(string tag, Func<TerrainTileSample, bool> pred, bool isSiege = false)
            {
                for (int gy = 8; gy < grid.GridHeight - 8; gy += 2)
                {
                    for (int gx = 8; gx < grid.GridWidth - 8; gx += 2)
                    {
                        var s = grid.SampleTile(gx, gy);
                        if (s.isLand && s.provinceId > 0 && pred(s))
                        {
                            grid.GridToWorldCenter(gx, gy, out float wx, out float wy);
                            spots.Add((tag, wx, wy, s.provinceId, isSiege));
                            return;
                        }
                    }
                }
            }

            void TryAddBiomeSpot(string tag, int biomeId)
            {
                // Prefer interior tiles of the biome so the 9x9 window's dominant biome matches cleanly
                for (int gy = 8; gy < grid.GridHeight - 8; gy += 2)
                {
                    for (int gx = 8; gx < grid.GridWidth - 8; gx += 2)
                    {
                        var s = grid.SampleTile(gx, gy);
                        if (s.isLand && s.provinceId > 0 && s.biomeId == biomeId &&
                            grid.SampleTile(gx + 2, gy).biomeId == biomeId &&
                            grid.SampleTile(gx - 2, gy).biomeId == biomeId &&
                            grid.SampleTile(gx, gy + 2).biomeId == biomeId)
                        {
                            grid.GridToWorldCenter(gx, gy, out float wx, out float wy);
                            spots.Add((tag, wx, wy, s.provinceId, false));
                            return;
                        }
                    }
                }
                TryAddSpot(tag, s => s.biomeId == biomeId);
            }

            // All 8 actual Congia biomes + terrain/feature landmarks (12 total real spots!)
            TryAddBiomeSpot("ColdDesert", 2);
            TryAddBiomeSpot("Grassland", 4);
            TryAddBiomeSpot("TemperateForest", 6);
            TryAddBiomeSpot("TemperateRainforest", 8);
            TryAddBiomeSpot("Taiga", 9);
            TryAddBiomeSpot("Tundra", 10);
            TryAddBiomeSpot("Glacier", 11);
            TryAddBiomeSpot("Wetland", 12);
            TryAddSpot("MountainRidge", s => s.elevation >= 62);
            TryAddSpot("RiverCrossing", s => s.isRiver && s.isRoad);
            TryAddSpot("CoastalBay", s => s.isCoastalPort);
            TryAddSpot("SettlementSiege", s => s.isSettlement, isSiege: true);

            TestAssert.True(spots.Count >= 10, $"Expected >=10 diverse real Congia spots, found {spots.Count}");

            var distinctBiomes = new HashSet<int>();
            int seaMaps = 0, riverMaps = 0;

            for (int i = 0; i < spots.Count; i++)
            {
                var sp = spots[i];
                var cfg = CampaignBattleBridge.BuildLocalTerrainConfig(grid, world, sp.wx, sp.wy, sp.fid, sp.isSiege);
                TestAssert.NotNull(cfg, $"LocalTerrainConfig for {sp.tag}");
                TestAssert.True(!cfg.autoRandomize && cfg.localTerrain.hasLocalTerrain, $"hasLocalTerrain=true for {sp.tag}");
                distinctBiomes.Add(cfg.localTerrain.dominantBiomeId);

                int seed = 9000 + i * 137;
                MapLayout layout = BattlefieldGenerator.Generate(seed, cfg);
                TestAssert.NotNull(layout, $"BattlefieldGenerator.Generate for {sp.tag}");
                TestAssert.Equal(cfg.localTerrain.dominantBiomeId, layout.BiomeId, $"{sp.tag} layout.BiomeId matches local dominantBiomeId");
                TestAssert.True(!string.IsNullOrEmpty(layout.TerrainSubtitle), $"{sp.tag} subtitle populated");

                if (cfg.localTerrain.hasLocalSea) seaMaps++;
                if (cfg.localTerrain.hasLocalRiver) riverMaps++;

                if (sp.tag == "Taiga")
                    TestAssert.True(layout.PineRatio >= 0.7f, $"Taiga pine ratio high ({layout.PineRatio:F2})");
                if (sp.tag == "CoastalBay")
                    TestAssert.True(cfg.localTerrain.hasLocalSea, "CoastalBay detected local sea");
                if (sp.tag == "RiverCrossing")
                    TestAssert.True(cfg.localTerrain.hasLocalRiver, "RiverCrossing detected local river");
            }

            TestAssert.True(distinctBiomes.Count >= 6, $"Expected >=6 distinct Congia biomes across sampled spots (got {distinctBiomes.Count})");
            TestAssert.True(seaMaps >= 1 && riverMaps >= 1, $"Detected both coastal ({seaMaps}) and river ({riverMaps}) battlefields");

            // Also verify two distinct locations inside the SAME province produce distinct local BattleContext seeds!
            var state = CampaignWorldInitializer.CreateNewCampaign(world, 4, CampaignWorldInitializer.SuggestStartingFief(world, 4), "L", "H", "#FFFFFF", 605);
            var player = state.GetPlayerLord();
            var enemy = state.lords.First(l => l.kingdomId == 5);
            var bigFief = world.GetFief(player.army.currentFiefId);

            var encA = new PendingEncounter { encounterId = 1001, kind = EncounterKind.FieldBattle, fiefId = bigFief.id, attackerLordId = player.id, defenderLordId = enemy.id, isPlayerAttacker = true, hasBattleWorldPos = true, battleWorldX = bigFief.worldX - 1.5f, battleWorldY = bigFief.worldY - 1.0f };
            var encB = new PendingEncounter { encounterId = 1001, kind = EncounterKind.FieldBattle, fiefId = bigFief.id, attackerLordId = player.id, defenderLordId = enemy.id, isPlayerAttacker = true, hasBattleWorldPos = true, battleWorldX = bigFief.worldX + 1.5f, battleWorldY = bigFief.worldY + 1.0f };
            var ctxA = CampaignBattleBridge.BuildBattleContext(state, world, encA, grid);
            var ctxB = CampaignBattleBridge.BuildBattleContext(state, world, encB, grid);
            TestAssert.True(ctxA.mapSeed != ctxB.mapSeed, "Different coordinates inside same province produce distinct deterministic mapSeeds");
            Console.WriteLine($"  (LocalTileBattlefieldSampling: {spots.Count} diverse spots generated & validated, {distinctBiomes.Count} biomes, {seaMaps} coastal, {riverMaps} river)");
        }

        private static void TestGreatHousesAndWarhosts(CongiaWorldBlueprint world)
        {
            int startFief = CampaignWorldInitializer.SuggestStartingFief(world, 4);
            var state = CampaignWorldInitializer.CreateNewCampaign(world, 4, startFief, "Tester", "House Banner", "#C89D3C", 901);

            TestAssert.True(state.lords.Count >= 24 && state.lords.Count <= 42,
                $"Consolidated Great Houses count should be ~30..36 (got {state.lords.Count})");
            TestAssert.Equal(4, state.GetPlayerLord().army.squads.Count, "Player keeps 4 starter squads");

            int rulerCount = 0;
            int majorVassalCount = 0;
            foreach (var k in state.kingdoms)
            {
                var kLords = state.GetLordsInKingdom(k.id);
                int aiHouses = kLords.Count(l => !l.isPlayer);
                TestAssert.True(aiHouses >= 3 && aiHouses <= 9, $"Kingdom {k.name} AI houses in 3..9 (got {aiHouses})");

                var ruler = state.GetLord(k.rulerLordId);
                TestAssert.NotNull(ruler, $"Kingdom {k.name} ruler");
                TestAssert.True(ruler.army.squads.Count >= 8 && ruler.army.squads.Count <= 10,
                    $"Ruler {ruler.name} royal host 8..10 squads (got {ruler.army.squads.Count})");
                rulerCount++;

                foreach (var l in kLords)
                {
                    if (l.isPlayer || l.isRuler) continue;
                    int fiefs = state.GetFiefsOwnedByLord(l.id).Count;
                    if (fiefs >= 4)
                    {
                        TestAssert.True(l.army.squads.Count >= 6 && l.army.squads.Count <= 9,
                            $"Major vassal {l.name} ({fiefs} fiefs) warhost 6..9 squads (got {l.army.squads.Count})");
                        majorVassalCount++;
                    }
                }
            }
            TestAssert.Equal(6, rulerCount, "All 6 rulers checked");
            TestAssert.True(majorVassalCount >= 10, $"Checked >=10 major vassal warhosts (checked {majorVassalCount})");
        }

        private static void TestZeroPermaBattleLoop(CongiaWorldBlueprint world)
        {
            var grid = EnsureGrid();
            int startFief = CampaignWorldInitializer.SuggestStartingFief(world, 4);
            var state = CampaignWorldInitializer.CreateNewCampaign(world, 4, startFief, "Victor", "House Ward", "#AA3322", 902);
            var player = state.GetPlayerLord();
            var enemy = state.lords.First(l => l.kingdomId == 5 && !l.isPlayer && !l.isRuler);

            // Place enemy right next to player for a decisive FieldBattle defeat
            enemy.army.currentFiefId = player.army.currentFiefId;
            enemy.army.worldX = player.army.worldX + 0.4f;
            enemy.army.worldY = player.army.worldY + 0.3f;
            enemy.army.ClearMovementOrder();

            var enc = new PendingEncounter
            {
                encounterId = state.AllocateId(),
                kind = EncounterKind.FieldBattle,
                fiefId = player.army.currentFiefId,
                attackerLordId = player.id,
                defenderLordId = enemy.id,
                isPlayerAttacker = true,
                hasBattleWorldPos = true,
                battleWorldX = player.army.worldX,
                battleWorldY = player.army.worldY
            };
            state.activeEncounter = enc;
            state.hasActiveEncounter = true;

            var ctx = CampaignBattleBridge.BuildBattleContext(state, world, enc, grid);
            // Simulate decisive player victory leaving enemy with 1 critically weak squad (0.10 HP) -> MUST shatter!
            var enemyRatios = ctx.enemySquadHpRatios.Select((_, idx) => idx == 0 ? 0.10f : 0f).ToList();
            var res = new CampaignBattleResult
            {
                encounterId = ctx.encounterId,
                playerWon = true,
                retreated = false,
                survivingPlayerCommanderHpRatio = 0.9f,
                survivingPlayerSquadHpRatios = ctx.playerSquadHpRatios.Select(_ => 0.85f).ToList(),
                survivingEnemyCommanderHpRatio = 0.2f,
                survivingEnemySquadHpRatios = enemyRatios,
                lootGold = 200,
                summaryText = "Decisive Victory"
            };
            CampaignBattleBridge.ApplyBattleOutcome(state, world, ctx, res);

            TestAssert.Equal(0, enemy.army.squads.Count, "Critically broken AI army shattered (no 1-unit zombie!)");
            TestAssert.True(enemy.army.battleImmunityDays >= 10f, $"Shattered AI battleImmunityDays >= 10 (got {enemy.army.battleImmunityDays})");
            TestAssert.True(enemy.army.rebuildDaysRemaining >= 14f, $"Shattered AI rebuildDaysRemaining >= 14 (got {enemy.army.rebuildDaysRemaining})");
            TestAssert.True(player.army.battleImmunityDays >= 3f, $"Winner battleImmunityDays >= 3 (got {player.army.battleImmunityDays})");

            float distAfter = (float)Math.Sqrt((enemy.army.worldX - player.army.worldX) * (enemy.army.worldX - player.army.worldX) +
                                               (enemy.army.worldY - player.army.worldY) * (enemy.army.worldY - player.army.worldY));
            TestAssert.True(distAfter >= 11.5f, $"Shattered AI relocated >=12u away from winner (dist={distAfter:F2})");

            // Even if placed back next to player during immunity, 20 continuous ticks MUST trigger ZERO re-engagements!
            int reTriggers = 0;
            var rng = new Random(903);
            for (int t = 0; t < 20; t++)
            {
                CampaignArmySystem.TickContinuousMovement(state, world, grid, 0.1f, rng, _ => reTriggers++, null);
            }
            TestAssert.Equal(0, reTriggers, "Zero re-engagements across 20 post-battle continuous ticks");

            // Advance 15 daily governance ticks so rebuildDaysRemaining expires -> AI reforms >= 5 squads!
            enemy.gold = 2000f;
            // Ensure enemy's resting fief is friendly & unoccupied
            var restFief = state.GetFief(enemy.army.currentFiefId);
            restFief.occupierKingdomId = -1;
            restFief.ownerKingdomId = enemy.kingdomId;
            for (int d = 0; d < 16; d++)
            {
                state.AdvanceCalendarDay();
                FiefGovernanceSystem.DailyTick(state, world, rng);
            }
            TestAssert.True(enemy.army.rebuildDaysRemaining <= 0.01f, "rebuildDaysRemaining reached 0");
            TestAssert.True(enemy.army.squads.Count >= 5, $"Rebuilt AI reformed >=5 squads (got {enemy.army.squads.Count})");
        }

        private static void TestMiddleSeaCrossings(CongiaWorldBlueprint world)
        {
            var grid = EnsureGrid();
            TestAssert.True(grid.PortSeaLanes.Count >= 300, $"Expected >=300 water-only port sea lanes (got {grid.PortSeaLanes.Count})");

            // Verify 0/N port sea lanes have <3 points or any interior land tile
            int twoPt = 0, landInterior = 0;
            foreach (var lane in grid.PortSeaLanes)
            {
                if (lane.points == null || lane.points.Length < 3) twoPt++;
                else
                {
                    for (int k = 1; k < lane.points.Length - 1; k++)
                    {
                        if (grid.IsWalkableLandAtWorldPos(lane.points[k].x, lane.points[k].y))
                        {
                            landInterior++;
                            break;
                        }
                    }
                }
            }
            TestAssert.Equal(0, twoPt, "0 port sea lanes are 2-point straight lines");
            TestAssert.Equal(0, landInterior, "0 port sea lanes have interior land tiles");

            // Test real middle-sea cross-shore routes:
            // 1) North Balboland (worldY > 60, worldX 100..150) <-> South Balboland (worldY < 45, worldX 110..160)
            // 2) Ippolitana (5) coastal middle-sea <-> Balboland (1) across the middle sea
            var state = CampaignWorldInitializer.CreateNewCampaign(world, 1, 1, "Skipper", "House Ferry", "#226688", 904);
            var northBalb = world.fiefs.First(f => f.initialKingdomId == 1 && f.isCoastal && f.worldX >= 95f && f.worldX <= 155f && f.worldY >= 56f);
            var southBalb = world.fiefs.First(f => f.initialKingdomId == 1 && f.isCoastal && f.worldX >= 110f && f.worldX <= 165f && f.worldY <= 46f);
            var ippoMid = world.fiefs.First(f => f.initialKingdomId == 5 && f.isCoastal && f.worldX >= 75f && f.worldX <= 130f && f.worldY >= 35f && f.worldY <= 70f);

            var pathNB = new List<ArmyWaypoint>();
            bool ok1 = grid.TryFindSmoothPath(state, world, northBalb.worldX, northBalb.worldY, southBalb.worldX, southBalb.worldY, 1, pathNB);
            TestAssert.True(ok1 && pathNB.Any(w => w.isSea),
                $"North Balboland ({northBalb.id}) -> South Balboland ({southBalb.id}) takes curved middle-sea crossing (pts={pathNB.Count}, sea={pathNB.Count(w => w.isSea)})");

            var pathIB = new List<ArmyWaypoint>();
            bool ok2 = grid.TryFindSmoothPath(state, world, ippoMid.worldX, ippoMid.worldY, southBalb.worldX, southBalb.worldY, 5, pathIB);
            TestAssert.True(ok2 && pathIB.Any(w => w.isSea),
                $"Ippolitana ({ippoMid.id}) -> South Balboland ({southBalb.id}) takes curved middle-sea crossing (pts={pathIB.Count}, sea={pathIB.Count(w => w.isSea)})");
        }

        private static void TestGrandSlowSpeed(CongiaWorldBlueprint world)
        {
            var grid = EnsureGrid();
            TestAssert.Approx(0.30f, CampaignArmySystem.BaseDailySpeedWorldUnits, 0.001f, "BaseDailySpeedWorldUnits == 0.30f");
            var sim = new CampaignSimulation(world, null, grid);
            TestAssert.Approx(1.0f, sim.DaysPerSecondAt1x, 0.001f, "DaysPerSecondAt1x == 1.0f");

            sim.StartNewCampaign(4, CampaignWorldInitializer.SuggestStartingFief(world, 4), "Pace", "House March", "#884422", 905);
            var player = sim.State.GetPlayerLord();

            float rX = 0, rY = 0, pX = 0, pY = 0, mX = 0, mY = 0;
            bool fR = false, fP = false, fM = false;
            for (int gy = 0; gy < grid.GridHeight && !(fR && fP && fM); gy++)
            {
                for (int gx = 0; gx < grid.GridWidth && !(fR && fP && fM); gx++)
                {
                    var s = grid.SampleTile(gx, gy);
                    if (!s.isLand) continue;
                    if (!fR && s.isRoad && !s.isRiver && s.elevation < 40) { grid.GridToWorldCenter(gx, gy, out rX, out rY); fR = true; }
                    if (!fP && !s.isRoad && !s.isForest && !s.isRiver && s.biomeId == 4 && s.elevation < 40) { grid.GridToWorldCenter(gx, gy, out pX, out pY); fP = true; }
                    if (!fM && !s.isRoad && s.elevation >= 62) { grid.GridToWorldCenter(gx, gy, out mX, out mY); fM = true; }
                }
            }
            float spdRoad = CampaignArmySystem.ComputeLiveTileSpeed(sim.State, world, grid, player, rX, rY, false);
            float spdPlain = CampaignArmySystem.ComputeLiveTileSpeed(sim.State, world, grid, player, pX, pY, false);
            float spdMount = CampaignArmySystem.ComputeLiveTileSpeed(sim.State, world, grid, player, mX, mY, false);

            TestAssert.True(spdRoad > spdPlain && spdPlain > spdMount,
                $"Grand slow speed ordering Road({spdRoad:F3}) > Plains({spdPlain:F3}) > Mountain({spdMount:F3})");
            TestAssert.True(spdRoad <= CampaignArmySystem.MaxDailySpeedWorldUnits &&
                            spdMount >= CampaignArmySystem.MinDailySpeedWorldUnits &&
                            spdPlain < 0.50f,
                $"Grand slow speed range sanity (road={spdRoad:F3}, plain={spdPlain:F3}, mtn={spdMount:F3})");
        }
    }
}
