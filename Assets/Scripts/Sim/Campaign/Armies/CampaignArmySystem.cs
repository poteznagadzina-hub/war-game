using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    /// <summary>
    /// Pure-C# (ECall-free) campaign army pathfinding, 60 FPS free-roaming continuous movement,
    /// Ports-Only sea travel, open-field encounter detection with exact battle coordinates,
    /// AI field battle resolution, siege progression, and dynamic Pursuit &amp; Evasion AI.
    /// Maintains 100% backwards compatibility with legacy fief-to-fief callers and saves.
    /// </summary>
    public static partial class CampaignArmySystem
    {
        public const float BaseDailySpeedWorldUnits = 0.18f;
        public const float MinDailySpeedWorldUnits = 0.06f;
        public const float MaxDailySpeedWorldUnits = 0.90f;
        public const float EncounterDistanceThreshold = 2.0f;
        public const float HostileSettlementSnapRadius = 3.0f;
        public const float SiegeInitiationRadius = 2.0f;
        public const float PursuitRepathIntervalDays = 0.5f;
        public const float PursuitRepathMoveDelta = 0.8f;
        public const float AiScanPursuitRadius = 11.0f;
        public const float AiScanEvadeRadius = 8.0f;
        public const float AiPursuitPowerRatio = 1.15f;
        public const float AiEvadePowerRatio = 0.75f;
        public const float MinSafeRetreatDistance = 8.0f;
        public const float MinShatteredRelocateDistance = 12.0f;
        public const float MinFallbackPushDistance = 6.0f;

        public const float RoadCostMultiplier = 0.65f;
        public const float LandCostMultiplier = 1.00f;
        public const float SeaCostMultiplier = 1.25f;
        public const float PavedRoadsCostMultiplier = 0.80f;
        public const int AiStrategicBrainIntervalDays = 3;

        // Terrain friction speed multipliers (applied in ComputeLiveTileSpeed; inverse used in GetBiomeMovementCost)
        public const float TerrainRoadPlainsSpeedMult = 1.00f;
        public const float TerrainForestHillsSpeedMult = 0.70f;
        public const float TerrainMarshRiverSpeedMult = 0.55f;
        public const float TerrainMountainSnowSpeedMult = 0.45f;
        public const float TerrainDesertSpeedMult = 0.75f;
        public const float HillElevationThreshold = 40f;
        public const float MountainElevationThreshold = 62f;

        private const float RadToDeg = (float)(180.0 / Math.PI);
        private const float WalkPhaseScale = 2.8f;

        // =========================================================================
        // 1. A* FIEF GRAPH PATHFINDING ACROSS ALL 383 FIEFS (LEGACY & FALLBACK)
        // =========================================================================

        /// <summary>
        /// Computes an optimal A* fief-graph path across land, road (0.65x), and sea (1.25x) edges
        /// weighted by Euclidean distance, biome cost, and PavedRoads (0.85x) building bonus.
        /// Returns fief IDs excluding startFiefId and ending at goalFiefId, or an empty list if unreachable.
        /// </summary>
        public static List<int> FindPath(
            CampaignState state,
            CongiaWorldBlueprint world,
            int startFiefId,
            int goalFiefId,
            int movingKingdomId)
        {
            var result = new List<int>();
            if (world == null || startFiefId <= 0 || goalFiefId <= 0 || startFiefId == goalFiefId)
                return result;

            CongiaFiefDef startDef = world.GetFief(startFiefId);
            CongiaFiefDef goalDef = world.GetFief(goalFiefId);
            if (startDef == null || goalDef == null)
                return result;

            var open = new MinHeap();
            var gScore = new Dictionary<int, float>(128);
            var cameFrom = new Dictionary<int, int>(128);
            var closed = new HashSet<int>();

            gScore[startFiefId] = 0f;
            float startH = Heuristic(startDef, goalDef);
            open.Push(startFiefId, startH);

            var neighborScratch = new List<int>(16);

            while (open.Count > 0)
            {
                int current = open.Pop();
                if (current == goalFiefId)
                {
                    ReconstructPath(cameFrom, startFiefId, goalFiefId, result);
                    return result;
                }

                if (!closed.Add(current))
                    continue;

                CongiaFiefDef curDef = world.GetFief(current);
                if (curDef == null) continue;

                float curG = gScore[current];
                CollectDistinctNeighbors(curDef, neighborScratch);

                for (int i = 0; i < neighborScratch.Count; i++)
                {
                    int nbId = neighborScratch[i];
                    if (closed.Contains(nbId)) continue;

                    CongiaFiefDef nbDef = world.GetFief(nbId);
                    if (nbDef == null) continue;

                    float stepCost = ComputeEdgeCost(state, world, curDef, nbDef, movingKingdomId, nbId == goalFiefId);
                    float tentativeG = curG + stepCost;

                    if (!gScore.TryGetValue(nbId, out float existingG) || tentativeG < existingG)
                    {
                        cameFrom[nbId] = current;
                        gScore[nbId] = tentativeG;
                        float fScore = tentativeG + Heuristic(nbDef, goalDef);
                        open.Push(nbId, fScore);
                    }
                }
            }

            return result; // Unreachable
        }

        public static float GetBiomeMovementCost(string biomeName, float avgElevation)
        {
            float cost = 1.0f;
            if (!string.IsNullOrEmpty(biomeName))
            {
                string lower = biomeName.ToLowerInvariant();
                if (lower.Contains("glacier") || lower.Contains("tundra")) cost = 1.0f / TerrainMountainSnowSpeedMult; // ~2.22x cost -> 0.45x speed
                else if (lower.Contains("wetland") || lower.Contains("marsh") || lower.Contains("swamp")) cost = 1.0f / TerrainMarshRiverSpeedMult; // ~1.82x cost -> 0.55x speed
                else if (lower.Contains("desert")) cost = 1.0f / TerrainDesertSpeedMult; // ~1.33x cost -> 0.75x speed
                else if (lower.Contains("rainforest") || lower.Contains("taiga") || lower.Contains("forest")) cost = 1.0f / TerrainForestHillsSpeedMult; // ~1.43x cost -> 0.70x speed
                else cost = 1.00f; // Grassland, Savanna, Shrubland
            }

            if (avgElevation >= MountainElevationThreshold)
            {
                cost = Math.Max(cost, 1.0f / TerrainMountainSnowSpeedMult);
            }
            else if (avgElevation >= HillElevationThreshold)
            {
                cost = Math.Max(cost, 1.0f / TerrainForestHillsSpeedMult);
            }

            return cost;
        }

        /// <summary>
        /// Evaluates live land terrain friction multiplier directly from a TerrainTileSample and campaign season:
        /// Roads 1.20x (bridge rivers and bypass off-road friction; PavedRoads adds /0.80x), Plains 1.00x baseline,
        /// Forests/Hills 0.70x, Marshes/Unbridged Rivers 0.55x, Mountains/Glacier/Tundra/Winter Snow 0.45x.
        /// </summary>
        public static float ComputeTerrainSpeedMultiplier(CampaignState state, TerrainTileSample sample, bool hasPavedRoads)
        {
            if (!sample.isValid || !sample.isLand)
                return TerrainRoadPlainsSpeedMult;

            if (sample.isRoad)
            {
                float roadMult = TerrainRoadPlainsSpeedMult * 1.20f;
                if (hasPavedRoads)
                    roadMult /= PavedRoadsCostMultiplier;
                return roadMult;
            }

            float mult = TerrainRoadPlainsSpeedMult;
            bool isWinter = false;
            if (state != null)
            {
                Season season = (state.economy != null && state.economy.initialized)
                    ? state.economy.currentSeason
                    : EconomyEnumHelpers.GetSeasonForMonth(state.month);
                isWinter = season == Season.Winter;
            }

            if (sample.elevation >= MountainElevationThreshold ||
                sample.biomeId == 10 || sample.biomeId == 11 ||
                isWinter)
            {
                mult = Math.Min(mult, TerrainMountainSnowSpeedMult);
            }
            else if (sample.biomeId == 12 || sample.isRiver)
            {
                mult = Math.Min(mult, TerrainMarshRiverSpeedMult);
            }
            else if (sample.isForest ||
                     sample.biomeId == 6 || sample.biomeId == 7 || sample.biomeId == 8 || sample.biomeId == 9 ||
                     sample.elevation >= HillElevationThreshold)
            {
                mult = Math.Min(mult, TerrainForestHillsSpeedMult);
            }
            else if (sample.biomeId == 1 || sample.biomeId == 2)
            {
                mult = Math.Min(mult, TerrainDesertSpeedMult);
            }

            return mult;
        }

        /// <summary>
        /// Computes continuous live travel speed (world units / day) at the army's exact world position,
        /// scaling by cavalry ratio (up to +35% on land), terrain friction multiplier (road/plains 1.0x,
        /// forest/hills 0.70x, marsh/river 0.55x, mountain/winter 0.45x), PavedRoads/Mounts on land,
        /// and HarborWharf (+15%) / Naval (+20%) on sea.
        /// </summary>
        public static float ComputeLiveTileSpeed(
            CampaignState state,
            CongiaWorldBlueprint world,
            CongiaTerrainGrid terrain,
            LordState lord,
            float worldX,
            float worldY,
            bool isAtSea)
        {
            float speed = BaseDailySpeedWorldUnits;

            // Cavalry ratio bonus (up to +35%)
            if (lord != null && lord.army != null)
            {
                float cavRatio = GetArmyCavalryRatio(lord.army);
                if (!isAtSea)
                {
                    speed *= 1.0f + cavRatio * 0.35f;
                }
            }

            int provinceId = -1;
            if (terrain != null && !isAtSea)
            {
                provinceId = terrain.GetProvinceIdAtWorldPos(worldX, worldY);
            }
            if (provinceId <= 0 && lord != null && lord.army != null)
            {
                provinceId = lord.army.currentFiefId;
            }

            FiefState curFief = (state != null && provinceId > 0) ? state.GetFief(provinceId) : null;
            bool hasPavedRoads = curFief != null && curFief.HasBuilding(BuildingType.PavedRoads);

            if (isAtSea)
            {
                float seaMult = terrain != null
                    ? terrain.GetLiveSpeedMultiplierAt(worldX, worldY, false)
                    : (1.0f / SeaCostMultiplier);
                // Keep open-water cruising speed cleanly bounded around 0.80..0.95 before harbor/naval bonuses
                if (seaMult > 1.0f) seaMult = 0.90f;

                bool hasHarbor = curFief != null && curFief.HasBuilding(BuildingType.HarborWharf);
                if (!hasHarbor && state != null && lord != null && lord.army != null && lord.army.HasActiveWaypoints)
                {
                    int nextPort = FindUpcomingPortFiefId(lord.army);
                    if (nextPort > 0)
                    {
                        FiefState pf = state.GetFief(nextPort);
                        if (pf != null && pf.HasBuilding(BuildingType.HarborWharf))
                            hasHarbor = true;
                    }
                }

                if (hasHarbor)
                    seaMult *= 1.15f;
                if (LordHasStrategicCategory(state, world, lord, StrategicGoodCategory.Naval))
                    seaMult *= 1.20f;
                float shipyardBonus = GetLordSeaSpeedBonusPct(state, lord);
                if (shipyardBonus > 0f)
                    seaMult *= 1.0f + shipyardBonus;

                speed *= seaMult;
            }
            else
            {
                if (terrain != null)
                {
                    TerrainTileSample sample = terrain.SampleAtWorldPos(worldX, worldY);
                    speed *= ComputeTerrainSpeedMultiplier(state, sample, hasPavedRoads);
                }
                else
                {
                    // Legacy/headless fallback without terrain grid
                    CongiaFiefDef curDef = world != null && provinceId > 0 ? world.GetFief(provinceId) : null;
                    if (curDef != null)
                    {
                        float biomeCost = GetBiomeMovementCost(curDef.biomeName, curDef.avgElevation);
                        speed /= biomeCost;
                    }
                    if (hasPavedRoads)
                        speed /= PavedRoadsCostMultiplier;
                }

                if (curFief != null)
                {
                    FiefBuildingBonuses b = BuildingDatabase.ComputeFiefBuildingBonuses(curFief);
                    if (b.travelSpeedBonus > 0f)
                        speed *= 1.0f + Math.Min(0.25f, b.travelSpeedBonus * 0.35f);
                }

                if (LordHasStrategicCategory(state, world, lord, StrategicGoodCategory.Mounts))
                {
                    speed *= 1.10f;
                }
            }

            return ClampFloat(speed, MinDailySpeedWorldUnits, MaxDailySpeedWorldUnits);
        }

        public static float ComputeDailyTravelSpeed(
            CampaignState state,
            CongiaWorldBlueprint world,
            LordState lord,
            int fromFiefId,
            int toFiefId)
        {
            float speed = BaseDailySpeedWorldUnits;

            // Cavalry ratio bonus (up to +35% for mounted steppe warhosts)
            if (lord != null && lord.army != null)
            {
                float cavRatio = GetArmyCavalryRatio(lord.army);
                speed *= 1.0f + cavRatio * 0.35f;
            }

            CongiaFiefDef fromDef = world != null ? world.GetFief(fromFiefId) : null;
            CongiaFiefDef toDef = world != null ? world.GetFief(toFiefId) : null;
            FiefState fromState = state != null ? state.GetFief(fromFiefId) : null;
            FiefState toState = state != null ? state.GetFief(toFiefId) : null;

            bool isRoad = fromDef != null && toDef != null &&
                          (fromDef.IsRoadNeighbor(toFiefId) || toDef.IsRoadNeighbor(fromFiefId));
            bool isLand = fromDef != null && toDef != null &&
                          (fromDef.IsLandNeighbor(toFiefId) || toDef.IsLandNeighbor(fromFiefId));
            bool isSeaOnly = !isRoad && !isLand &&
                             fromDef != null && toDef != null &&
                             (fromDef.IsSeaNeighbor(toFiefId) || toDef.IsSeaNeighbor(fromFiefId));

            if (isRoad)
            {
                speed /= RoadCostMultiplier;
            }
            else if (isSeaOnly)
            {
                speed /= SeaCostMultiplier;
                if ((fromState != null && fromState.HasBuilding(BuildingType.HarborWharf)) ||
                    (toState != null && toState.HasBuilding(BuildingType.HarborWharf)))
                {
                    speed *= 1.15f;
                }
                if (LordHasStrategicCategory(state, world, lord, StrategicGoodCategory.Naval))
                {
                    speed *= 1.20f;
                }
                float shipyardBonus = GetLordSeaSpeedBonusPct(state, lord);
                if (shipyardBonus > 0f)
                {
                    speed *= 1.0f + shipyardBonus;
                }
            }

            if (!isSeaOnly && toDef != null)
            {
                float biomeCost = GetBiomeMovementCost(toDef.biomeName, toDef.avgElevation);
                speed /= biomeCost;
            }

            if (!isSeaOnly)
            {
                bool hasPaved = (fromState != null && fromState.HasBuilding(BuildingType.PavedRoads)) ||
                                (toState != null && toState.HasBuilding(BuildingType.PavedRoads));
                if (hasPaved)
                {
                    speed /= PavedRoadsCostMultiplier;
                }

                if (fromState != null)
                {
                    FiefBuildingBonuses b = BuildingDatabase.ComputeFiefBuildingBonuses(fromState);
                    speed *= 1.0f + Math.Min(0.45f, b.travelSpeedBonus * 0.5f);
                }

                if (LordHasStrategicCategory(state, world, lord, StrategicGoodCategory.Mounts))
                {
                    speed *= 1.10f;
                }
            }

            return ClampFloat(speed, MinDailySpeedWorldUnits, MaxDailySpeedWorldUnits);
        }

    }
}
