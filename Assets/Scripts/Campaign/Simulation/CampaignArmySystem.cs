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
    public static class CampaignArmySystem
    {
        public const float BaseDailySpeedWorldUnits = 0.55f;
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
        public const float PavedRoadsCostMultiplier = 0.85f;
        public const int AiStrategicBrainIntervalDays = 3;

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
                if (lower.Contains("glacier")) cost = 1.48f;
                else if (lower.Contains("tundra")) cost = 1.32f;
                else if (lower.Contains("wetland") || lower.Contains("marsh") || lower.Contains("swamp")) cost = 1.30f;
                else if (lower.Contains("desert")) cost = 1.25f;
                else if (lower.Contains("rainforest")) cost = 1.22f;
                else if (lower.Contains("taiga")) cost = 1.18f;
                else if (lower.Contains("forest")) cost = 1.12f;
                else cost = 1.00f; // Grassland, Savanna, Shrubland
            }

            if (avgElevation > 50f)
            {
                cost += ClampFloat((avgElevation - 50f) / 100f, 0f, 0.45f) * 0.30f;
            }

            return cost;
        }

        /// <summary>
        /// Computes continuous live travel speed (world units / day) at the army's exact world position,
        /// scaling by cavalry ratio (up to +35% on land), tile terrain speed multiplier from CongiaTerrainGrid,
        /// PavedRoads/Mounts on land, and HarborWharf (+15%) / Naval (+20%) on sea.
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
                float shipyardBonus = GetBestSeaSpeedBonusPct(state, lord, curFief, lord != null && lord.army != null ? FindUpcomingPortFiefId(lord.army) : -1);
                if (shipyardBonus > 0f)
                    seaMult *= 1.0f + shipyardBonus;
                if (LordHasStrategicCategory(state, world, lord, StrategicGoodCategory.Naval))
                    seaMult *= 1.20f;

                speed *= seaMult;
            }
            else
            {
                if (terrain != null)
                {
                    speed *= terrain.GetLiveSpeedMultiplierAt(worldX, worldY, hasPavedRoads);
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

            return ClampFloat(speed, 0.20f, 2.50f);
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
                float shipyardBonus = GetBestSeaSpeedBonusPct(state, lord, fromState, toFiefId);
                if (shipyardBonus > 0f)
                {
                    speed *= 1.0f + shipyardBonus;
                }
                if (LordHasStrategicCategory(state, world, lord, StrategicGoodCategory.Naval))
                {
                    speed *= 1.20f;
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

            return ClampFloat(speed, 0.20f, 2.50f);
        }

        private static float GetBestSeaSpeedBonusPct(
            CampaignState state,
            LordState lord,
            FiefState curFief,
            int otherPortFiefId)
        {
            if (state == null) return 0f;
            float best = 0f;

            if (curFief != null && !curFief.IsOccupied && (lord == null || curFief.ownerKingdomId == lord.kingdomId))
            {
                float b = BuildingDatabase.ComputeFiefBuildingBonuses(curFief).seaSpeedBonusPct;
                if (b > best) best = b;
            }

            if (otherPortFiefId > 0)
            {
                FiefState pf = state.GetFief(otherPortFiefId);
                if (pf != null && !pf.IsOccupied && (lord == null || pf.ownerKingdomId == lord.kingdomId))
                {
                    float b = BuildingDatabase.ComputeFiefBuildingBonuses(pf).seaSpeedBonusPct;
                    if (b > best) best = b;
                }
            }

            if (lord != null && state.fiefs != null)
            {
                for (int i = 0; i < state.fiefs.Count; i++)
                {
                    FiefState f = state.fiefs[i];
                    if (f == null || f.ownerLordId != lord.id || f.IsOccupied) continue;
                    if (f.GetBuildingLevel(BuildingType.Shipyard) <= 0) continue;
                    float b = BuildingDatabase.ComputeFiefBuildingBonuses(f).seaSpeedBonusPct;
                    if (b > best) best = b;
                }
            }

            return best;
        }

        // =========================================================================
        // 2. FREE-ROAMING, PURSUIT & SETTLEMENT MOVE ORDERS
        // =========================================================================

        /// <summary>
        /// Orders a lord's warhost to march smoothly to any walkable world point, snap to a hostile
        /// settlement's gates for siege, or dynamically pursue a hostile army in real time.
        /// Uses CongiaTerrainGrid for smooth land + Ports-Only sea pathfinding when available,
        /// with full fallback to the fief graph when terrain is null.
        /// </summary>
        public static bool OrderArmyMoveToWorldPos(
            CampaignState state,
            CongiaWorldBlueprint world,
            CongiaTerrainGrid terrain,
            int lordId,
            float worldX,
            float worldY,
            int clickedFiefId,
            int clickedArmyLordId,
            out string reason)
        {
            reason = null;
            if (state == null || world == null)
            {
                reason = "Campaign world unavailable.";
                return false;
            }

            LordState lord = state.GetLord(lordId);
            if (lord == null || lord.army == null)
            {
                reason = "Lord army not found.";
                return false;
            }

            CampaignArmyState army = lord.army;
            if (!HasFightingStrength(army))
            {
                reason = "Army has no able forces to march.";
                return false;
            }

            EnsureArmyWorldPositionInitialized(world, army);
            if (army.waypoints == null) army.waypoints = new List<ArmyWaypoint>();
            if (army.pathFiefIds == null) army.pathFiefIds = new List<int>();

            // 1. Dynamic Pursuit if a hostile warring army was clicked
            if (clickedArmyLordId > 0 && clickedArmyLordId != lordId)
            {
                LordState targetLord = state.GetLord(clickedArmyLordId);
                if (targetLord != null && targetLord.army != null &&
                    HasFightingStrength(targetLord.army) &&
                    DiplomacyTradeSystem.AreAtWar(state, lord.kingdomId, targetLord.kingdomId))
                {
                    EnsureArmyWorldPositionInitialized(world, targetLord.army);

                    float pursueX = targetLord.army.worldX;
                    float pursueY = targetLord.army.worldY;
                    int pursueFiefId = targetLord.army.currentFiefId;

                    if (targetLord.army.isAtSea && terrain != null)
                    {
                        int landPort = FindUpcomingPortFiefId(targetLord.army);
                        if (landPort > 0 && terrain.TryGetPortPosition(landPort, out float px, out float py))
                        {
                            pursueX = px;
                            pursueY = py;
                            pursueFiefId = landPort;
                        }
                        else if (terrain.SnapToNearestWalkableLand(pursueX, pursueY, out float sx, out float sy, 32))
                        {
                            pursueX = sx;
                            pursueY = sy;
                        }
                    }

                    var newWaypoints = new List<ArmyWaypoint>(32);
                    var legacyPath = new List<int>();
                    if (!BuildWaypointsForOrder(state, world, terrain, army, lord.kingdomId, pursueX, pursueY, pursueFiefId, newWaypoints, legacyPath))
                    {
                        reason = $"No reachable route to intercept {targetLord.name}.";
                        return false;
                    }

                    if (army.isInSiege)
                        ReleaseSiegeByLord(state, lordId);

                    ApplyMovementOrder(army, newWaypoints, legacyPath, pursueX, pursueY, pursueFiefId, clickedArmyLordId);
                    reason = $"Pursuing {targetLord.name} of {targetLord.houseName}!";
                    return true;
                }
            }

            // 2. Hostile Settlement Snap (clicking within 3.0 world units of a hostile seat, or via UI fief march)
            float goalX = worldX;
            float goalY = worldY;
            int resolvedTargetFiefId = clickedFiefId;
            bool targetingHostileSeat = false;

            if (clickedFiefId > 0)
            {
                CongiaFiefDef clickedDef = world.GetFief(clickedFiefId);
                FiefState clickedState = state.GetFief(clickedFiefId);
                if (clickedDef != null && clickedState != null && IsHostileFiefForKingdom(state, lord.kingdomId, clickedState))
                {
                    float distToSeat = Distance2D(worldX, worldY, clickedDef.worldX, clickedDef.worldY);
                    if (distToSeat <= HostileSettlementSnapRadius)
                    {
                        goalX = clickedDef.worldX;
                        goalY = clickedDef.worldY;
                        resolvedTargetFiefId = clickedFiefId;
                        targetingHostileSeat = true;
                    }
                }
            }

            // 3. Snap open-land click to nearest walkable land & resolve province ID
            if (!targetingHostileSeat)
            {
                if (terrain != null)
                {
                    if (!terrain.SnapToNearestWalkableLand(goalX, goalY, out float snappedX, out float snappedY, 16))
                    {
                        reason = "Cannot march into open sea — select a landmass or port.";
                        return false;
                    }
                    goalX = snappedX;
                    goalY = snappedY;

                    TerrainTileSample sample = terrain.SampleAtWorldPos(goalX, goalY);
                    if (sample.isValid && sample.provinceId > 0)
                    {
                        resolvedTargetFiefId = sample.provinceId;
                    }
                    else if (resolvedTargetFiefId <= 0)
                    {
                        resolvedTargetFiefId = FindNearestFiefId(world, goalX, goalY);
                    }
                }
                else
                {
                    if (resolvedTargetFiefId > 0)
                    {
                        CongiaFiefDef fDef = world.GetFief(resolvedTargetFiefId);
                        if (fDef != null)
                        {
                            goalX = fDef.worldX;
                            goalY = fDef.worldY;
                        }
                    }
                    else
                    {
                        resolvedTargetFiefId = FindNearestFiefId(world, goalX, goalY);
                    }
                }
            }

            // Check if army is already at this exact destination
            float distFromCurrent = Distance2D(army.worldX, army.worldY, goalX, goalY);
            if (!army.isAtSea && distFromCurrent <= 0.45f)
            {
                if (targetingHostileSeat && resolvedTargetFiefId > 0)
                {
                    FiefState tf = state.GetFief(resolvedTargetFiefId);
                    CongiaFiefDef td = world.GetFief(resolvedTargetFiefId);
                    if (tf != null && td != null && IsHostileFiefForKingdom(state, lord.kingdomId, tf))
                    {
                        army.ClearMovementOrder();
                        army.currentFiefId = resolvedTargetFiefId;
                        army.worldX = td.worldX;
                        army.worldY = td.worldY;
                        if (tf.siege == null || !tf.siege.active)
                        {
                            TryInitiateSiege(state, world, lord, tf);
                            reason = $"Laying siege to {td.DisplayName}!";
                            return true;
                        }
                        reason = $"Already besieging {td.DisplayName}.";
                        return false;
                    }
                }

                if (army.isMoving)
                {
                    StopArmy(state, lordId);
                    reason = "Army halted at current position.";
                    return true;
                }

                CongiaFiefDef alreadyDef = resolvedTargetFiefId > 0 ? world.GetFief(resolvedTargetFiefId) : null;
                reason = alreadyDef != null
                    ? $"Army is already stationed at {alreadyDef.DisplayName}."
                    : "Army is already at that destination.";
                return false;
            }

            var waypoints = new List<ArmyWaypoint>(32);
            var fiefPath = new List<int>();
            if (!BuildWaypointsForOrder(state, world, terrain, army, lord.kingdomId, goalX, goalY, resolvedTargetFiefId, waypoints, fiefPath))
            {
                CongiaFiefDef failDef = resolvedTargetFiefId > 0 ? world.GetFief(resolvedTargetFiefId) : null;
                reason = failDef != null
                    ? $"No reachable route to {failDef.DisplayName}."
                    : "No reachable route to destination.";
                return false;
            }

            if (army.isInSiege)
                ReleaseSiegeByLord(state, lordId);

            ApplyMovementOrder(army, waypoints, fiefPath, goalX, goalY, resolvedTargetFiefId, -1);

            CongiaFiefDef destDef = resolvedTargetFiefId > 0 ? world.GetFief(resolvedTargetFiefId) : null;
            string destName = destDef != null ? destDef.DisplayName : "the frontier";
            bool hasSeaLeg = PathContainsSea(waypoints);

            if (targetingHostileSeat)
                reason = hasSeaLeg ? $"Sailing to besiege {destName}." : $"Marching to besiege {destName}.";
            else
                reason = hasSeaLeg ? $"Sailing toward {destName}." : $"Marching across {destName}.";

            return true;
        }

        /// <summary>
        /// Settlement-targeted move order using CongiaTerrainGrid (delegates to OrderArmyMoveToWorldPos).
        /// </summary>
        public static bool OrderArmyMove(
            CampaignState state,
            CongiaWorldBlueprint world,
            CongiaTerrainGrid terrain,
            int lordId,
            int targetFiefId,
            out string reason)
        {
            reason = null;
            if (state == null || world == null)
            {
                reason = "Campaign world unavailable.";
                return false;
            }

            CongiaFiefDef targetDef = world.GetFief(targetFiefId);
            if (targetDef == null)
            {
                reason = "Invalid destination fief.";
                return false;
            }

            bool ok = OrderArmyMoveToWorldPos(
                state,
                world,
                terrain,
                lordId,
                targetDef.worldX,
                targetDef.worldY,
                targetFiefId,
                -1,
                out reason);

            // Preserve legacy pathFiefIds contract for callers/tests inspecting pathFiefIds after OrderArmyMove
            if (ok)
            {
                LordState lord = state.GetLord(lordId);
                if (lord != null && lord.army != null && lord.army.isMoving &&
                    (lord.army.pathFiefIds == null || lord.army.pathFiefIds.Count == 0))
                {
                    if (lord.army.currentFiefId > 0 && lord.army.currentFiefId != targetFiefId)
                    {
                        lord.army.pathFiefIds = FindPath(state, world, lord.army.currentFiefId, targetFiefId, lord.kingdomId);
                    }
                    else
                    {
                        lord.army.pathFiefIds = new List<int> { targetFiefId };
                    }
                }
            }

            return ok;
        }

        /// <summary>
        /// Backwards-compatible 5-parameter OrderArmyMove overload (fief-graph fallback when terrain is omitted).
        /// </summary>
        public static bool OrderArmyMove(
            CampaignState state,
            CongiaWorldBlueprint world,
            int lordId,
            int targetFiefId,
            out string reason)
        {
            return OrderArmyMove(state, world, null, lordId, targetFiefId, out reason);
        }

        public static void StopArmy(CampaignState state, int lordId)
        {
            if (state == null || lordId <= 0) return;

            LordState lord = state.GetLord(lordId);
            if (lord == null || lord.army == null) return;

            lord.army.ClearMovementOrder();

            if (lord.army.isInSiege)
            {
                ReleaseSiegeByLord(state, lordId);
            }
        }

        // =========================================================================
        // 3. 60 FPS CONTINUOUS MOVEMENT & REAL-TIME ENCOUNTER TICK
        // =========================================================================

        /// <summary>
        /// Advances all moving armies continuously along their smooth waypoints (or legacy pathFiefIds),
        /// updates heading/walkCyclePhase/isAtSea/currentFiefId, executes dynamic pursuit re-pathing,
        /// initiates sieges upon reaching hostile settlement gates, and resolves open-field proximity
        /// encounters with exact midpoint battle coordinates.
        /// </summary>
        public static void TickContinuousMovement(
            CampaignState state,
            CongiaWorldBlueprint world,
            CongiaTerrainGrid terrain,
            float deltaDays,
            Random rng,
            Action<PendingEncounter> onEncounterTriggered,
            Action<int, int, int> onFiefOccupied)
        {
            if (state == null || world == null || deltaDays <= 0f)
                return;

            if (state.hasActiveEncounter)
                return;

            if (rng == null)
                rng = new Random(state.seed + state.totalDays * 31 + 7);

            // 0. Tick down post-battle disengage immunity for every lord & guard shattered/rebuilding hosts
            if (state.lords != null)
            {
                for (int i = 0; i < state.lords.Count; i++)
                {
                    LordState lord = state.lords[i];
                    if (lord == null || lord.army == null) continue;

                    if (lord.army.battleImmunityDays > 0f)
                    {
                        lord.army.battleImmunityDays = Math.Max(0f, lord.army.battleImmunityDays - deltaDays);
                    }

                    // Clear pursuit immediately if pursued target became shattered, rebuilding, or no longer at war
                    if (lord.army.pursuitTargetLordId > 0)
                    {
                        LordState prey = state.GetLord(lord.army.pursuitTargetLordId);
                        if (prey == null || prey.army == null ||
                            prey.army.GetActiveSquadCount() <= 0 ||
                            prey.army.rebuildDaysRemaining > 0f ||
                            !DiplomacyTradeSystem.AreAtWar(state, lord.kingdomId, prey.kingdomId))
                        {
                            lord.army.pursuitTargetLordId = -1;
                        }
                    }

                    // Shattered or rebuilding armies stay home and do not march
                    if (lord.army.rebuildDaysRemaining > 0f || lord.army.GetActiveSquadCount() <= 0)
                    {
                        if (lord.army.isMoving && !lord.army.isAtSea)
                        {
                            lord.army.ClearMovementOrder();
                        }
                    }
                }
            }

            // 1. Advance every moving army smoothly along its waypoint polyline
            AdvanceAllArmiesContinuous(state, world, terrain, deltaDays);

            // 2. Open-field proximity encounters (land-only, exact battleWorldX/Y midpoint)
            DetectAndResolveFieldClashes(state, world, terrain, rng, onEncounterTriggered);
        }

        // =========================================================================
        // 4. DAILY TICK: OPTIONAL MOVEMENT, SIEGES, PURSUIT/EVASION AI BRAIN
        // =========================================================================

        /// <summary>
        /// Full daily campaign army tick. When advanceMovement is true (e.g. headless day-step tests),
        /// advances continuous movement by 1.0 day first; when driven by 60 FPS TickRealTime, pass
        /// advanceMovement = false so armies never double-move.
        /// </summary>
        public static void DailyTick(
            CampaignState state,
            CongiaWorldBlueprint world,
            CongiaTerrainGrid terrain,
            Random rng,
            Action<PendingEncounter> onEncounterTriggered,
            Action<int, int, int> onFiefOccupied,
            bool advanceMovement = true)
        {
            if (state == null || world == null)
                return;

            if (state.hasActiveEncounter)
                return;

            if (rng == null)
                rng = new Random(state.seed + state.totalDays * 31 + 7);

            // 1. Advance movement + check clashes when running in day-stepped mode
            if (advanceMovement)
            {
                TickContinuousMovement(state, world, terrain, 1.0f, rng, onEncounterTriggered, onFiefOccupied);
                if (state.hasActiveEncounter)
                    return;
            }

            // 2. Initiate & progress sieges (wall integrity drain, starve-out occupation)
            TickSieges(state, world, rng, onFiefOccupied);

            // 3. Daily AI Tactical Pursuit & Evasion Reflex (12u intercept / 9u evade)
            RunAiTacticalPursuitAndEvasion(state, world, terrain);

            // 4. Strategic AI Lord Brain every 3 days for idle AI lords
            if (state.totalDays % AiStrategicBrainIntervalDays == 0)
            {
                RunAiLordStrategicBrain(state, world, terrain, rng);
            }
        }

        /// <summary>
        /// Backwards-compatible 5-parameter DailyTick overload (forwarding with terrain=null, advanceMovement=true).
        /// </summary>
        public static void DailyTick(
            CampaignState state,
            CongiaWorldBlueprint world,
            Random rng,
            Action<PendingEncounter> onEncounterTriggered,
            Action<int, int, int> onFiefOccupied)
        {
            DailyTick(state, world, null, rng, onEncounterTriggered, onFiefOccupied, true);
        }

        // =========================================================================
        // 5. SIEGE ASSAULT TRIGGER (WITH EXACT SETTLEMENT BATTLE COORDINATES)
        // =========================================================================

        public static bool TriggerSiegeAssault(
            CampaignState state,
            int attackerLordId,
            int fiefId,
            out PendingEncounter enc,
            out string reason)
        {
            return TriggerSiegeAssault(state, null, attackerLordId, fiefId, out enc, out reason);
        }

        public static bool TriggerSiegeAssault(
            CampaignState state,
            CongiaWorldBlueprint world,
            int attackerLordId,
            int fiefId,
            out PendingEncounter enc,
            out string reason)
        {
            enc = null;
            reason = null;

            if (state == null)
            {
                reason = "Campaign state unavailable.";
                return false;
            }

            if (state.hasActiveEncounter)
            {
                reason = "Another tactical encounter is already awaiting resolution.";
                return false;
            }

            LordState attacker = state.GetLord(attackerLordId);
            if (attacker == null || attacker.army == null)
            {
                reason = "Attacker army not found.";
                return false;
            }

            FiefState fief = state.GetFief(fiefId);
            if (fief == null)
            {
                reason = "Target fief not found.";
                return false;
            }

            CongiaFiefDef fDef = world != null ? world.GetFief(fiefId) : null;
            bool atFiefGates = !attacker.army.isMoving && !attacker.army.isAtSea &&
                               (attacker.army.currentFiefId == fiefId ||
                                (fDef != null && Distance2D(attacker.army.worldX, attacker.army.worldY, fDef.worldX, fDef.worldY) <= SiegeInitiationRadius + 0.5f) ||
                                (fief.siege != null && fief.siege.active && fief.siege.besiegingArmyLordId == attacker.id));

            if (!atFiefGates)
            {
                reason = "Army must be halted at the target fief to launch a siege assault.";
                return false;
            }

            if (!HasFightingStrength(attacker.army))
            {
                reason = "Army lacks able troops to storm the fortifications.";
                return false;
            }

            if (!IsHostileFiefForKingdom(state, attacker.kingdomId, fief))
            {
                reason = "Cannot assault a fief that is not controlled by a hostile kingdom.";
                return false;
            }

            // Ensure SiegeState is active so BattleBridge can inspect wallIntegrity
            if (fief.siege == null) fief.siege = new SiegeState();
            if (!fief.siege.active)
            {
                fief.siege.active = true;
                fief.siege.besiegingArmyLordId = attacker.id;
                fief.siege.besiegingKingdomId = attacker.kingdomId;
                fief.siege.daysBesieged = 0;
                fief.siege.siegeProgress = 0f;
                fief.siege.wallIntegrity = 100f;
            }
            attacker.army.isInSiege = true;
            attacker.army.currentFiefId = fiefId;

            int defenderLordId = FindStationedHostileLordId(state, attacker.kingdomId, fiefId, attacker.id);

            float bx = fDef != null ? fDef.worldX : attacker.army.worldX;
            float by = fDef != null ? fDef.worldY : attacker.army.worldY;
            bool hasPos = fDef != null || (Math.Abs(bx) > 0.001f || Math.Abs(by) > 0.001f);

            enc = new PendingEncounter
            {
                encounterId = state.AllocateId(),
                kind = EncounterKind.SiegeAssault,
                fiefId = fiefId,
                attackerLordId = attacker.id,
                defenderLordId = defenderLordId,
                isPlayerAttacker = attacker.isPlayer,
                resolved = false,
                battleWorldX = bx,
                battleWorldY = by,
                hasBattleWorldPos = hasPos
            };

            state.hasActiveEncounter = true;
            state.activeEncounter = enc;
            reason = "Siege assault launched!";
            return true;
        }

        // =========================================================================
        // 6. RETREAT HELPERS (SNAP RETREAT + SMOOTH AI FIELD RETREAT)
        // =========================================================================

        public static int RetreatArmyToNearestFriendlyFief(CampaignState state, CongiaWorldBlueprint world, LordState lord)
        {
            if (state == null || world == null || lord == null || lord.army == null)
                return -1;

            return RetreatArmyToNearestFriendlyFief(
                state,
                world,
                lord,
                lord.army.worldX,
                lord.army.worldY,
                MinSafeRetreatDistance);
        }

        /// <summary>
        /// Relocates a defeated army to the nearest friendly unoccupied fief strictly beyond
        /// <paramref name="minSafeDistance"/> (default 8.0 world units) of the battle/threat site when one exists.
        /// If no friendly fief exists further away, pushes the army at least 6.0 world units away from the threat
        /// clamped inside Congia world bounds so defeated armies never re-clash on the next frame.
        /// </summary>
        public static int RetreatArmyToNearestFriendlyFief(
            CampaignState state,
            CongiaWorldBlueprint world,
            LordState lord,
            float threatX,
            float threatY,
            float minSafeDistance = MinSafeRetreatDistance)
        {
            if (state == null || world == null || lord == null || lord.army == null)
                return -1;

            CampaignArmyState army = lord.army;
            if (army.isInSiege)
            {
                ReleaseSiegeByLord(state, lord.id);
            }

            float safeDist = Math.Max(MinFallbackPushDistance, minSafeDistance);
            int bestFiefId = FindSafeRetreatFiefId(
                state,
                world,
                lord,
                threatX,
                threatY,
                army.currentFiefId,
                preferFortified: false,
                minSafeDist: safeDist);

            army.ClearMovementOrder();
            army.isInSiege = false;
            army.isAtSea = false;

            if (bestFiefId > 0)
            {
                CongiaFiefDef dest = world.GetFief(bestFiefId);
                army.currentFiefId = bestFiefId;
                if (dest != null)
                {
                    army.worldX = dest.worldX;
                    army.worldY = dest.worldY;
                }
            }

            // Guarantee physical separation >= 6.0 world units if no distant friendly fief existed
            float sep = Distance2D(army.worldX, army.worldY, threatX, threatY);
            if (sep < MinFallbackPushDistance)
            {
                float dirX = army.worldX - threatX;
                float dirY = army.worldY - threatY;
                if (dirX * dirX + dirY * dirY < 0.0001f)
                {
                    // Deterministic outward direction toward map interior
                    dirX = threatX > world.worldWidth * 0.5f ? -1f : 1f;
                    dirY = threatY > world.worldHeight * 0.5f ? -0.35f : 0.35f;
                }
                float len = (float)Math.Sqrt(dirX * dirX + dirY * dirY);
                if (len < 0.0001f) { dirX = 1f; dirY = 0f; len = 1f; }
                float pushX = threatX + (dirX / len) * MinFallbackPushDistance;
                float pushY = threatY + (dirY / len) * MinFallbackPushDistance;
                army.worldX = ClampFloat(pushX, 2f, Math.Max(4f, world.worldWidth - 2f));
                army.worldY = ClampFloat(pushY, 2f, Math.Max(4f, world.worldHeight - 2f));
            }

            return bestFiefId;
        }

        /// <summary>
        /// Disengages a defeated AI army outside the encounter radius along a smooth path to its nearest
        /// safe friendly fief so the player sees defeated warhosts march home without re-clashing on the next frame.
        /// </summary>
        private static void RetreatAiArmySmoothly(
            CampaignState state,
            CongiaWorldBlueprint world,
            CongiaTerrainGrid terrain,
            LordState loser,
            float winnerX,
            float winnerY)
        {
            if (state == null || world == null || loser == null || loser.army == null)
                return;

            CampaignArmyState army = loser.army;
            if (army.isInSiege)
                ReleaseSiegeByLord(state, loser.id);

            int safeFiefId = FindSafeRetreatFiefId(state, world, loser, winnerX, winnerY, army.currentFiefId);
            if (safeFiefId <= 0)
            {
                RetreatArmyToNearestFriendlyFief(state, world, loser);
                return;
            }

            CongiaFiefDef safeDef = world.GetFief(safeFiefId);
            if (safeDef == null)
            {
                RetreatArmyToNearestFriendlyFief(state, world, loser);
                return;
            }

            if (terrain != null)
            {
                var retreatWps = new List<ArmyWaypoint>(32);
                if (terrain.TryFindSmoothPath(state, world, army.worldX, army.worldY, safeDef.worldX, safeDef.worldY, loser.kingdomId, retreatWps) &&
                    retreatWps.Count > 0)
                {
                    army.ClearMovementOrder();
                    army.waypoints = retreatWps;
                    army.waypointIndex = 0;
                    army.targetWorldX = safeDef.worldX;
                    army.targetWorldY = safeDef.worldY;
                    army.targetFiefId = safeFiefId;
                    army.isMoving = true;
                    army.isInSiege = false;
                    army.isAtSea = false;

                    // Immediate tactical disengagement push (2.8u along the retreat path) so loser exits the 2.0u clash radius cleanly
                    AdvanceArmyAlongWaypoints(army, 2.8f, terrain);

                    if (!army.HasActiveWaypoints)
                    {
                        army.isMoving = false;
                        army.isAtSea = false;
                        army.currentFiefId = safeFiefId;
                        army.worldX = safeDef.worldX;
                        army.worldY = safeDef.worldY;
                    }

                    // Verify disengagement truly cleared the encounter threshold; otherwise snap to safe fief
                    if (Distance2D(army.worldX, army.worldY, winnerX, winnerY) >= EncounterDistanceThreshold + 0.45f)
                    {
                        if (!army.isAtSea)
                        {
                            TerrainTileSample s = terrain.SampleAtWorldPos(army.worldX, army.worldY);
                            if (s.isValid && s.provinceId > 0) army.currentFiefId = s.provinceId;
                        }
                        return;
                    }
                }
            }

            // Fallback when terrain is null or boxed in against water
            RetreatArmyToNearestFriendlyFief(state, world, loser, winnerX, winnerY, MinSafeRetreatDistance);
        }

        private static int FindSafeRetreatFiefId(
            CampaignState state,
            CongiaWorldBlueprint world,
            LordState lord,
            float threatX,
            float threatY,
            int originFiefId,
            bool preferFortified = false,
            float minSafeDist = MinSafeRetreatDistance)
        {
            int bestFiefId = -1;
            float bestScore = float.MaxValue;
            int fallbackFiefId = -1;
            float fallbackMaxDistSq = -1f;

            float minSafeDistSq = minSafeDist * minSafeDist;

            if (state.fiefs != null)
            {
                for (int i = 0; i < state.fiefs.Count; i++)
                {
                    FiefState f = state.fiefs[i];
                    if (f == null || f.IsOccupied) continue;
                    if (f.ownerKingdomId != lord.kingdomId) continue;
                    if (f.siege != null && f.siege.active) continue;
                    if (f.fiefId == originFiefId) continue;

                    CongiaFiefDef def = world.GetFief(f.fiefId);
                    if (def == null) continue;

                    float dx = def.worldX - threatX;
                    float dy = def.worldY - threatY;
                    float rawDistSq = dx * dx + dy * dy;

                    if (rawDistSq > fallbackMaxDistSq)
                    {
                        fallbackMaxDistSq = rawDistSq;
                        fallbackFiefId = f.fiefId;
                    }

                    if (rawDistSq < minSafeDistSq) continue;

                    float dist = (float)Math.Sqrt(rawDistSq);
                    float score = dist;
                    if (f.ownerLordId == lord.id) score *= 0.85f;
                    if (preferFortified)
                    {
                        int fortLv = f.GetBuildingLevel(BuildingType.Fortifications);
                        score -= fortLv * 3.5f + (int)f.tier * 2.0f;
                    }

                    if (score < bestScore)
                    {
                        bestScore = score;
                        bestFiefId = f.fiefId;
                    }
                }
            }

            if (bestFiefId <= 0)
            {
                KingdomState k = state.GetKingdom(lord.kingdomId);
                if (k != null && k.capitalFiefId > 0 && k.capitalFiefId != originFiefId)
                    bestFiefId = k.capitalFiefId;
                else if (fallbackFiefId > 0)
                    bestFiefId = fallbackFiefId;
                else if (k != null && k.capitalFiefId > 0)
                    bestFiefId = k.capitalFiefId;
            }

            return bestFiefId;
        }

        // =========================================================================
        // INTERNAL CONTINUOUS MOVEMENT, PURSUIT, CLASH, SIEGE & AI LOGIC
        // =========================================================================

        private static bool BuildWaypointsForOrder(
            CampaignState state,
            CongiaWorldBlueprint world,
            CongiaTerrainGrid terrain,
            CampaignArmyState army,
            int movingKingdomId,
            float goalX,
            float goalY,
            int goalFiefId,
            List<ArmyWaypoint> outWaypoints,
            List<int> outLegacyFiefPath)
        {
            outWaypoints.Clear();
            outLegacyFiefPath.Clear();

            float pathStartX = army.worldX;
            float pathStartY = army.worldY;
            int startFiefId = army.currentFiefId > 0 ? army.currentFiefId : FindNearestFiefId(world, pathStartX, pathStartY);

            // If currently mid-ocean on a sea lane, finish landing at the current leg's port before continuing!
            if (army.isAtSea && terrain != null && !terrain.IsWalkableLandAtWorldPos(pathStartX, pathStartY) && army.HasActiveWaypoints)
            {
                int landingIdx = -1;
                for (int i = army.waypointIndex; i < army.waypoints.Count; i++)
                {
                    outWaypoints.Add(army.waypoints[i]);
                    if (!army.waypoints[i].isSea)
                    {
                        landingIdx = i;
                        break;
                    }
                }

                if (landingIdx >= 0)
                {
                    ArmyWaypoint landPort = army.waypoints[landingIdx];
                    pathStartX = landPort.x;
                    pathStartY = landPort.y;
                    if (landPort.portFiefId > 0) startFiefId = landPort.portFiefId;

                    if (Distance2D(pathStartX, pathStartY, goalX, goalY) <= 0.5f)
                        return outWaypoints.Count > 0;
                }
                else
                {
                    outWaypoints.Clear();
                }
            }

            if (terrain != null)
            {
                var segmentWps = new List<ArmyWaypoint>(32);
                if (terrain.TryFindSmoothPath(state, world, pathStartX, pathStartY, goalX, goalY, movingKingdomId, segmentWps) &&
                    segmentWps.Count > 0)
                {
                    outWaypoints.AddRange(segmentWps);
                    return true;
                }
            }

            // Fallback when terrain is null (headless legacy tests / missing .bytes): convert fief A* path into smooth waypoints
            int destFief = goalFiefId > 0 ? goalFiefId : FindNearestFiefId(world, goalX, goalY);
            if (startFiefId > 0 && destFief > 0 && startFiefId != destFief)
            {
                List<int> fiefPath = FindPath(state, world, startFiefId, destFief, movingKingdomId);
                if (fiefPath.Count > 0)
                {
                    outLegacyFiefPath.AddRange(fiefPath);
                    ConvertFiefPathToWaypoints(world, startFiefId, fiefPath, outWaypoints);
                    return outWaypoints.Count > 0;
                }
            }

            // Direct short-range fallback inside the same fief
            if (Distance2D(pathStartX, pathStartY, goalX, goalY) > 0.05f)
            {
                outWaypoints.Add(new ArmyWaypoint { x = goalX, y = goalY, isSea = false, portFiefId = -1 });
                if (destFief > 0) outLegacyFiefPath.Add(destFief);
                return true;
            }

            return outWaypoints.Count > 0;
        }

        private static void ConvertFiefPathToWaypoints(
            CongiaWorldBlueprint world,
            int startFiefId,
            List<int> fiefPath,
            List<ArmyWaypoint> outWaypoints)
        {
            int prevId = startFiefId;
            for (int i = 0; i < fiefPath.Count; i++)
            {
                int nextId = fiefPath[i];
                CongiaFiefDef prevDef = world.GetFief(prevId);
                CongiaFiefDef nextDef = world.GetFief(nextId);
                if (nextDef == null) continue;

                bool isSeaHop = false;
                if (prevDef != null)
                {
                    bool isRoad = prevDef.IsRoadNeighbor(nextId) || nextDef.IsRoadNeighbor(prevId);
                    bool isLand = prevDef.IsLandNeighbor(nextId) || nextDef.IsLandNeighbor(prevId);
                    isSeaHop = !isRoad && !isLand && (prevDef.IsSeaNeighbor(nextId) || nextDef.IsSeaNeighbor(prevId));
                }

                if (isSeaHop && prevDef != null)
                {
                    // Insert an ocean midpoint marked isSea=true, then land at the port settlement (isSea=false)
                    outWaypoints.Add(new ArmyWaypoint
                    {
                        x = (prevDef.worldX + nextDef.worldX) * 0.5f,
                        y = (prevDef.worldY + nextDef.worldY) * 0.5f,
                        isSea = true,
                        portFiefId = nextId
                    });
                }

                outWaypoints.Add(new ArmyWaypoint
                {
                    x = nextDef.worldX,
                    y = nextDef.worldY,
                    isSea = false,
                    portFiefId = isSeaHop ? nextId : -1
                });

                prevId = nextId;
            }
        }

        private static void ApplyMovementOrder(
            CampaignArmyState army,
            List<ArmyWaypoint> waypoints,
            List<int> legacyFiefPath,
            float targetWorldX,
            float targetWorldY,
            int targetFiefId,
            int pursuitTargetLordId)
        {
            army.waypoints = waypoints;
            army.waypointIndex = 0;
            army.pathFiefIds = legacyFiefPath ?? new List<int>();
            army.targetWorldX = targetWorldX;
            army.targetWorldY = targetWorldY;
            army.targetFiefId = targetFiefId;
            army.pursuitTargetLordId = pursuitTargetLordId;
            army.repathTimerDays = pursuitTargetLordId > 0 ? PursuitRepathIntervalDays : 0f;
            army.segmentProgress = 0f;
            army.isMoving = waypoints != null && waypoints.Count > 0;
            army.isInSiege = false;

            if (army.HasActiveWaypoints)
            {
                ArmyWaypoint first = army.waypoints[0];
                army.isAtSea = first.isSea;
                float dx = first.x - army.worldX;
                float dy = first.y - army.worldY;
                if (dx * dx + dy * dy > 0.0001f)
                {
                    army.headingDeg = (float)Math.Atan2(dy, dx) * RadToDeg;
                }
            }
        }

        private static void AdvanceAllArmiesContinuous(
            CampaignState state,
            CongiaWorldBlueprint world,
            CongiaTerrainGrid terrain,
            float deltaDays)
        {
            if (state.lords == null) return;

            for (int i = 0; i < state.lords.Count; i++)
            {
                LordState lord = state.lords[i];
                if (lord == null || lord.army == null || !lord.army.isMoving) continue;
                if (!HasFightingStrength(lord.army)) continue;

                CampaignArmyState army = lord.army;
                EnsureArmyWorldPositionInitialized(world, army);

                // Auto-upgrade legacy saves/orders that only have pathFiefIds without waypoints
                if (!army.HasActiveWaypoints)
                {
                    if (army.pathFiefIds != null && army.pathFiefIds.Count > 0)
                    {
                        if (army.waypoints == null) army.waypoints = new List<ArmyWaypoint>();
                        army.waypoints.Clear();
                        ConvertFiefPathToWaypoints(world, army.currentFiefId, army.pathFiefIds, army.waypoints);
                        army.waypointIndex = 0;
                    }
                    else
                    {
                        army.isMoving = false;
                        army.isAtSea = false;
                        army.pursuitTargetLordId = -1;
                        army.targetFiefId = -1;
                        continue;
                    }
                }

                // Dynamic Pursuit re-pathing every ~0.35 days
                if (army.pursuitTargetLordId > 0)
                {
                    if (!UpdateDynamicPursuit(state, world, terrain, lord, deltaDays))
                        continue;
                }

                float liveSpeed = ComputeLiveTileSpeed(state, world, terrain, lord, army.worldX, army.worldY, army.isAtSea);
                float moveBudget = liveSpeed * deltaDays;
                float distMoved = AdvanceArmyAlongWaypointsWithInterceptionCheck(state, world, terrain, lord, moveBudget);

                if (distMoved > 0f)
                {
                    army.walkCyclePhase += distMoved * WalkPhaseScale;
                    if (army.walkCyclePhase > 10000f)
                        army.walkCyclePhase -= 10000f;
                }

                // Update live currentFiefId when on land
                if (!army.isAtSea)
                {
                    if (terrain != null)
                    {
                        TerrainTileSample sample = terrain.SampleAtWorldPos(army.worldX, army.worldY);
                        if (sample.isValid && sample.provinceId > 0)
                        {
                            army.currentFiefId = sample.provinceId;
                        }
                    }
                    else if (army.pathFiefIds != null && army.pathFiefIds.Count > 0)
                    {
                        SyncLegacyPathFiefId(world, army);
                    }
                }

                // Keep legacy pathFiefIds trimmed cleanly when army reaches front step
                if (army.pathFiefIds != null && army.pathFiefIds.Count > 0 && army.pathFiefIds[0] == army.currentFiefId)
                {
                    army.pathFiefIds.RemoveAt(0);
                }

                // Arrival handling
                if (!army.HasActiveWaypoints)
                {
                    HandleArmyArrival(state, world, terrain, lord);
                }
            }
        }

        private static bool UpdateDynamicPursuit(
            CampaignState state,
            CongiaWorldBlueprint world,
            CongiaTerrainGrid terrain,
            LordState pursuer,
            float deltaDays)
        {
            CampaignArmyState army = pursuer.army;
            LordState prey = state.GetLord(army.pursuitTargetLordId);

            bool preyValid = prey != null &&
                             prey.army != null &&
                             HasFightingStrength(prey.army) &&
                             DiplomacyTradeSystem.AreAtWar(state, pursuer.kingdomId, prey.kingdomId);

            if (!preyValid)
            {
                army.pursuitTargetLordId = -1;
                if (!army.isAtSea)
                {
                    army.ClearMovementOrder();
                    return false;
                }
                return true;
            }

            army.repathTimerDays -= deltaDays;
            if (army.repathTimerDays > 0f || army.isAtSea)
                return true;

            army.repathTimerDays = PursuitRepathIntervalDays;

            float preyX = prey.army.worldX;
            float preyY = prey.army.worldY;
            if (Distance2D(preyX, preyY, army.targetWorldX, army.targetWorldY) <= PursuitRepathMoveDelta)
                return true;

            int preyFief = prey.army.currentFiefId;
            if (prey.army.isAtSea && terrain != null)
            {
                int portId = FindUpcomingPortFiefId(prey.army);
                if (portId > 0 && terrain.TryGetPortPosition(portId, out float px, out float py))
                {
                    preyX = px;
                    preyY = py;
                    preyFief = portId;
                }
                else if (terrain.SnapToNearestWalkableLand(preyX, preyY, out float sx, out float sy, 32))
                {
                    preyX = sx;
                    preyY = sy;
                }
            }

            var updatedWps = new List<ArmyWaypoint>(32);
            var updatedLegacy = new List<int>();
            if (BuildWaypointsForOrder(state, world, terrain, army, pursuer.kingdomId, preyX, preyY, preyFief, updatedWps, updatedLegacy))
            {
                army.waypoints = updatedWps;
                army.waypointIndex = 0;
                army.pathFiefIds = updatedLegacy;
                army.targetWorldX = preyX;
                army.targetWorldY = preyY;
                army.targetFiefId = preyFief;
            }
            else
            {
                army.pursuitTargetLordId = -1;
            }

            return true;
        }

        private static float AdvanceArmyAlongWaypointsWithInterceptionCheck(
            CampaignState state,
            CongiaWorldBlueprint world,
            CongiaTerrainGrid terrain,
            LordState lord,
            float moveBudget)
        {
            CampaignArmyState army = lord.army;
            float totalMoved = 0f;
            float remaining = moveBudget;
            int guard = 0;

            while (remaining > 0.0001f && army.HasActiveWaypoints && guard < 64)
            {
                guard++;
                ArmyWaypoint wp = army.waypoints[army.waypointIndex];
                float dx = wp.x - army.worldX;
                float dy = wp.y - army.worldY;
                float segDist = (float)Math.Sqrt(dx * dx + dy * dy);

                army.isAtSea = wp.isSea;
                if (segDist > 0.0001f)
                {
                    army.headingDeg = (float)Math.Atan2(dy, dx) * RadToDeg;
                }

                // Cap single sub-step at 1.25 units so fast armies never skip straight through an enemy's 2.0u bubble on a 1.0-day tick
                float stepLimit = Math.Min(remaining, 1.25f);

                if (segDist <= stepLimit)
                {
                    army.worldX = wp.x;
                    army.worldY = wp.y;
                    remaining -= segDist;
                    totalMoved += segDist;
                    army.waypointIndex++;

                    if (wp.portFiefId > 0)
                    {
                        army.currentFiefId = wp.portFiefId;
                    }

                    if (army.HasActiveWaypoints)
                    {
                        army.isAtSea = army.waypoints[army.waypointIndex].isSea;
                    }
                    else
                    {
                        army.isAtSea = false;
                    }
                }
                else
                {
                    float t = stepLimit / segDist;
                    army.worldX += dx * t;
                    army.worldY += dy * t;
                    remaining -= stepLimit;
                    totalMoved += stepLimit;
                }

                // Stop advancing further in this tick if we stepped inside a land enemy's encounter bubble
                if (!army.isAtSea && HasHostileLandArmyWithin(state, lord, EncounterDistanceThreshold))
                {
                    break;
                }
            }

            return totalMoved;
        }

        private static void AdvanceArmyAlongWaypoints(CampaignArmyState army, float distance, CongiaTerrainGrid terrain)
        {
            float remaining = distance;
            int guard = 0;
            while (remaining > 0.0001f && army.HasActiveWaypoints && guard < 64)
            {
                guard++;
                ArmyWaypoint wp = army.waypoints[army.waypointIndex];
                float dx = wp.x - army.worldX;
                float dy = wp.y - army.worldY;
                float segDist = (float)Math.Sqrt(dx * dx + dy * dy);

                army.isAtSea = wp.isSea;
                if (segDist > 0.0001f)
                    army.headingDeg = (float)Math.Atan2(dy, dx) * RadToDeg;

                if (segDist <= remaining)
                {
                    army.worldX = wp.x;
                    army.worldY = wp.y;
                    remaining -= segDist;
                    army.waypointIndex++;
                    if (wp.portFiefId > 0) army.currentFiefId = wp.portFiefId;
                    army.isAtSea = army.HasActiveWaypoints && army.waypoints[army.waypointIndex].isSea;
                }
                else
                {
                    float t = remaining / segDist;
                    army.worldX += dx * t;
                    army.worldY += dy * t;
                    remaining = 0f;
                }
            }
        }

        private static void HandleArmyArrival(
            CampaignState state,
            CongiaWorldBlueprint world,
            CongiaTerrainGrid terrain,
            LordState lord)
        {
            CampaignArmyState army = lord.army;

            // If pursuing a moving enemy who slipped further ahead, immediately re-path once instead of stalling
            if (army.pursuitTargetLordId > 0)
            {
                LordState prey = state.GetLord(army.pursuitTargetLordId);
                if (prey != null && prey.army != null && HasFightingStrength(prey.army) &&
                    DiplomacyTradeSystem.AreAtWar(state, lord.kingdomId, prey.kingdomId))
                {
                    float distToPrey = Distance2D(army.worldX, army.worldY, prey.army.worldX, prey.army.worldY);
                    if (distToPrey > EncounterDistanceThreshold)
                    {
                        var rePath = new List<ArmyWaypoint>(32);
                        var reLegacy = new List<int>();
                        if (BuildWaypointsForOrder(state, world, terrain, army, lord.kingdomId, prey.army.worldX, prey.army.worldY, prey.army.currentFiefId, rePath, reLegacy))
                        {
                            army.waypoints = rePath;
                            army.waypointIndex = 0;
                            army.pathFiefIds = reLegacy;
                            army.targetWorldX = prey.army.worldX;
                            army.targetWorldY = prey.army.worldY;
                            army.targetFiefId = prey.army.currentFiefId;
                            army.repathTimerDays = PursuitRepathIntervalDays;
                            return;
                        }
                    }
                }
            }

            int arrivedTargetFief = army.targetFiefId > 0 ? army.targetFiefId : army.currentFiefId;
            if (arrivedTargetFief <= 0 && terrain != null)
            {
                arrivedTargetFief = terrain.GetProvinceIdAtWorldPos(army.worldX, army.worldY);
            }
            if (arrivedTargetFief > 0)
            {
                army.currentFiefId = arrivedTargetFief;
            }

            army.ClearMovementOrder();
            army.isAtSea = false;

            // If destination was a hostile settlement within 2.0 world units, lay siege immediately!
            if (arrivedTargetFief > 0)
            {
                FiefState targetFief = state.GetFief(arrivedTargetFief);
                CongiaFiefDef targetDef = world.GetFief(arrivedTargetFief);
                if (targetFief != null && targetDef != null && IsHostileFiefForKingdom(state, lord.kingdomId, targetFief))
                {
                    float distToGates = Distance2D(army.worldX, army.worldY, targetDef.worldX, targetDef.worldY);
                    if (distToGates <= SiegeInitiationRadius)
                    {
                        army.currentFiefId = arrivedTargetFief;
                        TryInitiateSiege(state, world, lord, targetFief);
                    }
                }
            }
        }

        private static bool DetectAndResolveFieldClashes(
            CampaignState state,
            CongiaWorldBlueprint world,
            CongiaTerrainGrid terrain,
            Random rng,
            Action<PendingEncounter> onEncounterTriggered)
        {
            if (state.lords == null || state.lords.Count < 2) return false;

            float thresholdSq = EncounterDistanceThreshold * EncounterDistanceThreshold;

            for (int i = 0; i < state.lords.Count; i++)
            {
                LordState lordA = state.lords[i];
                if (lordA == null || lordA.army == null || lordA.army.isAtSea || !HasFightingStrength(lordA.army))
                    continue;

                for (int j = i + 1; j < state.lords.Count; j++)
                {
                    LordState lordB = state.lords[j];
                    if (lordB == null || lordB.army == null || lordB.army.isAtSea || !HasFightingStrength(lordB.army))
                        continue;

                    if (!CanEngageInOpenField(state, lordA, lordB))
                        continue;

                    CampaignArmyState armyA = lordA.army;
                    CampaignArmyState armyB = lordB.army;

                    bool sameFief = armyA.currentFiefId > 0 && armyA.currentFiefId == armyB.currentFiefId;
                    bool sameFiefStationed = !armyA.isMoving && !armyB.isMoving && sameFief;

                    float dx = armyA.worldX - armyB.worldX;
                    float dy = armyA.worldY - armyB.worldY;
                    float distSq = dx * dx + dy * dy;

                    // Stationed armies inside two distinct border castles shouldn't phantom-clash across borders
                    // unless they share the province or at least one army is marching in the field.
                    bool proximityClash = (armyA.isMoving || armyB.isMoving || sameFief) && distSq <= thresholdSq;
                    if (!sameFiefStationed && !proximityClash)
                        continue;

                    // Determine attacker vs defender
                    LordState attacker;
                    LordState defender;
                    if (armyA.pursuitTargetLordId == lordB.id && armyB.pursuitTargetLordId != lordA.id)
                    {
                        attacker = lordA;
                        defender = lordB;
                    }
                    else if (armyB.pursuitTargetLordId == lordA.id && armyA.pursuitTargetLordId != lordB.id)
                    {
                        attacker = lordB;
                        defender = lordA;
                    }
                    else if (armyA.isMoving && !armyB.isMoving)
                    {
                        attacker = lordA;
                        defender = lordB;
                    }
                    else if (armyB.isMoving && !armyA.isMoving)
                    {
                        attacker = lordB;
                        defender = lordA;
                    }
                    else
                    {
                        FiefState fA = state.GetFief(armyA.currentFiefId);
                        if (fA != null && fA.ownerKingdomId == lordB.kingdomId)
                        {
                            attacker = lordA;
                            defender = lordB;
                        }
                        else
                        {
                            attacker = lordB;
                            defender = lordA;
                        }
                    }

                    float midX = (armyA.worldX + armyB.worldX) * 0.5f;
                    float midY = (armyA.worldY + armyB.worldY) * 0.5f;

                    int battleFiefId = -1;
                    if (terrain != null)
                        battleFiefId = terrain.GetProvinceIdAtWorldPos(midX, midY);
                    if (battleFiefId <= 0)
                        battleFiefId = attacker.army.currentFiefId > 0
                            ? attacker.army.currentFiefId
                            : (defender.army.currentFiefId > 0
                                ? defender.army.currentFiefId
                                : FindNearestFiefId(world, midX, midY));

                    if (lordA.isPlayer || lordB.isPlayer)
                    {
                        var enc = new PendingEncounter
                        {
                            encounterId = state.AllocateId(),
                            kind = EncounterKind.FieldBattle,
                            fiefId = battleFiefId,
                            attackerLordId = attacker.id,
                            defenderLordId = defender.id,
                            isPlayerAttacker = attacker.isPlayer,
                            resolved = false,
                            battleWorldX = midX,
                            battleWorldY = midY,
                            hasBattleWorldPos = true
                        };

                        state.hasActiveEncounter = true;
                        state.activeEncounter = enc;
                        onEncounterTriggered?.Invoke(enc);
                        return true;
                    }

                    // AI vs AI clash: resolve directly & smoothly retreat defeated army
                    ResolveAiFieldBattle(state, world, terrain, attacker, defender, battleFiefId, rng);

                    if (!HasFightingStrength(lordA.army) || Distance2D(lordA.army.worldX, lordA.army.worldY, midX, midY) > EncounterDistanceThreshold)
                        break;
                }
            }

            return false;
        }

        private static void ResolveAiFieldBattle(
            CampaignState state,
            CongiaWorldBlueprint world,
            CongiaTerrainGrid terrain,
            LordState attacker,
            LordState defender,
            int battleFiefId,
            Random rng)
        {
            float atkPower = Math.Max(50f, attacker.army.GetCombatPower());
            float defPower = Math.Max(50f, defender.army.GetCombatPower());

            float atkRoll = atkPower * (0.85f + (float)rng.NextDouble() * 0.30f);
            float defRoll = defPower * (0.85f + (float)rng.NextDouble() * 0.30f);

            FiefState fief = state.GetFief(battleFiefId);
            if (fief != null && fief.ownerKingdomId == defender.kingdomId)
            {
                defRoll *= 1.08f;
            }

            bool attackerWon = atkRoll >= defRoll;
            LordState winner = attackerWon ? attacker : defender;
            LordState loser = attackerWon ? defender : attacker;

            float winPower = attackerWon ? atkPower : defPower;
            float losePower = attackerWon ? defPower : atkPower;
            float ratio = ClampFloat(losePower / Math.Max(50f, winPower), 0.25f, 1.35f);

            float winnerDmgBase = ClampFloat(0.08f + ratio * 0.16f, 0.06f, 0.34f);
            float loserDmgBase = ClampFloat(0.32f + (1f / Math.Max(0.4f, ratio)) * 0.20f, 0.32f, 0.72f);

            ApplyAiArmyCasualties(winner.army, winnerDmgBase, false, rng);
            ApplyAiArmyCasualties(loser.army, loserDmgBase, true, rng);

            winner.army.morale = Math.Min(100, winner.army.morale + 8);
            loser.army.morale = Math.Max(20, loser.army.morale - 18);

            // Clear winner's pursuit lock if it was chasing this defeated foe & grant post-battle grace
            if (winner.army.pursuitTargetLordId == loser.id)
                winner.army.pursuitTargetLordId = -1;
            winner.army.battleImmunityDays = Math.Max(winner.army.battleImmunityDays, 3.0f);

            float loot = Math.Min(180f, Math.Max(0f, loser.gold * 0.18f));
            loser.gold = Math.Max(0f, loser.gold - loot);
            winner.gold += loot;
            winner.renown += 6f;
            winner.influence += 4f;
            winner.imperialMerit += 5f;

            WarState war = DiplomacyTradeSystem.FindActiveWarBetween(state, winner.kingdomId, loser.kingdomId);
            if (war != null)
            {
                if (war.IsAttacker(winner.kingdomId))
                    war.attackerBattlesWon++;
                else if (war.IsDefender(winner.kingdomId))
                    war.defenderBattlesWon++;

                war.AddContribution(winner.id, 18f);
                fief?.AddWarContribution(winner.id, 10f);
                DiplomacyTradeSystem.RecalculateWarscore(state, world, war);
            }

            if (loser.army.GetActiveSquadCount() <= 0)
            {
                // Shattered AI warhost: relocate safely >= 12u away to home/capital to rebuild
                RetreatArmyToNearestFriendlyFief(state, world, loser, winner.army.worldX, winner.army.worldY, MinShatteredRelocateDistance);
                loser.army.battleImmunityDays = Math.Max(loser.army.battleImmunityDays, 12.0f);
                loser.army.rebuildDaysRemaining = Math.Max(loser.army.rebuildDaysRemaining, 14.0f);
            }
            else
            {
                loser.army.battleImmunityDays = Math.Max(loser.army.battleImmunityDays, 5.0f);
                RetreatAiArmySmoothly(state, world, terrain, loser, winner.army.worldX, winner.army.worldY);
            }

            if (winner.isRuler || loser.isRuler || (atkPower + defPower) >= 3200f)
            {
                CongiaFiefDef fDef = world.GetFief(battleFiefId);
                string place = fDef != null ? fDef.DisplayName : "the frontier";
                state.AddLog(
                    "War",
                    $"Battle of {place}: {winner.name} of {winner.houseName} defeated {loser.name} of {loser.houseName} (plundered {(int)loot} uncia).",
                    battleFiefId);
            }
        }

        private static void ApplyAiArmyCasualties(CampaignArmyState army, float baseDamage, bool isLoser, Random rng)
        {
            if (army == null) return;

            float cmdDmg = baseDamage * (0.45f + (float)rng.NextDouble() * 0.30f);
            army.commanderHpRatio = ClampFloat(army.commanderHpRatio - cmdDmg, 0.20f, 1f);

            if (army.squads == null || army.squads.Count == 0) return;

            for (int i = army.squads.Count - 1; i >= 0; i--)
            {
                CampaignSquadEntry sq = army.squads[i];
                if (sq == null || sq.loadout == null) continue;

                float variance = 0.70f + (float)rng.NextDouble() * 0.60f;
                sq.hpRatio -= baseDamage * variance;

                if (sq.hpRatio <= 0.05f)
                {
                    if (!isLoser && army.squads.Count == 1)
                    {
                        sq.hpRatio = 0.25f;
                    }
                    else
                    {
                        army.squads.RemoveAt(i);
                    }
                }
            }

            // Shatter defeated AI armies down to <= 1 critically wounded squad instead of leaving a 1-unit zombie
            if (isLoser && army.squads.Count <= 1)
            {
                if (army.squads.Count == 0 ||
                    army.squads[0] == null ||
                    army.squads[0].hpRatio <= 0.18f ||
                    army.GetCombatPower() < 120f)
                {
                    army.squads.Clear();
                }
            }
        }

        private static void TryInitiateSiege(CampaignState state, CongiaWorldBlueprint world, LordState lord, FiefState fief)
        {
            if (state == null || lord == null || lord.army == null || fief == null) return;
            if (!HasFightingStrength(lord.army)) return;
            if (!IsHostileFiefForKingdom(state, lord.kingdomId, fief)) return;

            if (fief.siege == null) fief.siege = new SiegeState();
            if (!fief.siege.active)
            {
                fief.siege.active = true;
                fief.siege.besiegingArmyLordId = lord.id;
                fief.siege.besiegingKingdomId = lord.kingdomId;
                fief.siege.daysBesieged = 0;
                fief.siege.siegeProgress = 0f;
                fief.siege.wallIntegrity = 100f;
                lord.army.isInSiege = true;

                if (lord.isPlayer || fief.ownerLordId == state.playerLordId ||
                    fief.tier == FiefTier.City || fief.tier == FiefTier.Capital)
                {
                    CongiaFiefDef def = world.GetFief(fief.fiefId);
                    string fName = def != null ? def.DisplayName : $"Fief {fief.fiefId}";
                    state.AddLog("War", $"{lord.name} of {lord.houseName} laid siege to {fName}.", fief.fiefId);
                }
            }
            else if (fief.siege.besiegingKingdomId == lord.kingdomId)
            {
                lord.army.isInSiege = true;
            }
        }

        private static void TickSieges(
            CampaignState state,
            CongiaWorldBlueprint world,
            Random rng,
            Action<int, int, int> onFiefOccupied)
        {
            if (state.fiefs == null) return;

            // Step A: Validate existing sieges
            for (int i = 0; i < state.fiefs.Count; i++)
            {
                FiefState fief = state.fiefs[i];
                if (fief == null || fief.siege == null || !fief.siege.active) continue;

                LordState besieger = state.GetLord(fief.siege.besiegingArmyLordId);
                CongiaFiefDef fDef = world.GetFief(fief.fiefId);
                bool closeEnough = besieger != null && besieger.army != null &&
                                   (besieger.army.currentFiefId == fief.fiefId ||
                                    (fDef != null && Distance2D(besieger.army.worldX, besieger.army.worldY, fDef.worldX, fDef.worldY) <= SiegeInitiationRadius + 0.6f));

                bool valid = besieger != null &&
                             besieger.army != null &&
                             !besieger.army.isMoving &&
                             !besieger.army.isAtSea &&
                             closeEnough &&
                             HasFightingStrength(besieger.army) &&
                             IsHostileFiefForKingdom(state, besieger.kingdomId, fief);

                if (!valid)
                {
                    if (besieger != null && besieger.army != null)
                        besieger.army.isInSiege = false;
                    ResetSiege(fief.siege);
                }
            }

            // Step B: Initiate sieges for halted warring armies positioned at hostile settlement gates
            if (state.lords != null)
            {
                for (int i = 0; i < state.lords.Count; i++)
                {
                    LordState lord = state.lords[i];
                    if (lord == null || lord.army == null || lord.army.isMoving || lord.army.isAtSea) continue;
                    if (lord.army.currentFiefId <= 0 || !HasFightingStrength(lord.army)) continue;

                    FiefState fief = state.GetFief(lord.army.currentFiefId);
                    CongiaFiefDef fDef = world.GetFief(lord.army.currentFiefId);
                    if (fief == null || fDef == null) continue;
                    if (!IsHostileFiefForKingdom(state, lord.kingdomId, fief)) continue;

                    // Only besiege when stationed at the settlement's gates (not camped in open countryside far away)
                    float distToSeat = Distance2D(lord.army.worldX, lord.army.worldY, fDef.worldX, fDef.worldY);
                    if (distToSeat > SiegeInitiationRadius + 0.5f) continue;

                    TryInitiateSiege(state, world, lord, fief);
                }
            }

            // Step C: Advance active sieges and resolve starve-out captures
            for (int i = 0; i < state.fiefs.Count; i++)
            {
                FiefState fief = state.fiefs[i];
                if (fief == null || fief.siege == null || !fief.siege.active) continue;

                LordState besieger = state.GetLord(fief.siege.besiegingArmyLordId);
                if (besieger == null || besieger.army == null)
                {
                    ResetSiege(fief.siege);
                    continue;
                }

                besieger.army.isInSiege = true;

                float attackerStrength = SumFriendlyArmyPowerAtFief(state, world, besieger.kingdomId, fief.fiefId);
                int fortLevel = fief.GetBuildingLevel(BuildingType.Fortifications);
                FiefBuildingBonuses bonuses = BuildingDatabase.ComputeFiefBuildingBonuses(fief);

                float garrisonDefense = Math.Max(35f, fief.garrisonStrength) * (1.0f + bonuses.defenseBonus * 1.4f);
                float tierResistance = fief.tier == FiefTier.Capital ? 0.35f : (fief.tier == FiefTier.City ? 0.20f : 0f);
                float fortResistance = 1.0f + fortLevel * 0.40f + tierResistance;

                float strengthRatio = ClampFloat(attackerStrength / Math.Max(120f, garrisonDefense * 2.8f), 0.35f, 3.2f);
                float dailyProgress = ClampFloat((6.8f * strengthRatio) / fortResistance, 2.0f, 18.0f);
                float wallDrain = ClampFloat((5.2f * strengthRatio) / (1.0f + fortLevel * 0.55f), 1.5f, 14.0f);

                fief.siege.daysBesieged++;
                fief.siege.siegeProgress = Math.Min(100f, fief.siege.siegeProgress + dailyProgress);
                fief.siege.wallIntegrity = Math.Max(0f, fief.siege.wallIntegrity - wallDrain);

                int garrisonAttrition = Math.Max(1, (int)Math.Round(fief.garrisonStrength * 0.028f));
                fief.garrisonStrength = Math.Max(0, fief.garrisonStrength - garrisonAttrition);
                fief.prosperity = Math.Max(5f, fief.prosperity - 0.15f);

                if (fief.garrisonStrength > 30 && besieger.army.squads != null)
                {
                    float attr = LordHasStrategicCategory(state, world, besieger, StrategicGoodCategory.Supply)
                        ? 0.0025f
                        : 0.0040f;
                    for (int s = 0; s < besieger.army.squads.Count; s++)
                    {
                        CampaignSquadEntry sq = besieger.army.squads[s];
                        if (sq != null && sq.hpRatio > 0.38f)
                            sq.hpRatio = Math.Max(0.38f, sq.hpRatio - attr);
                    }
                }

                bool aiBreachStorm = !besieger.isPlayer &&
                                     fief.ownerLordId != state.playerLordId &&
                                     fief.siege.wallIntegrity <= 35f &&
                                     strengthRatio >= 1.9f &&
                                     rng.NextDouble() < 0.35;

                if (fief.siege.siegeProgress >= 100f || fief.garrisonStrength <= 0 || aiBreachStorm)
                {
                    if (aiBreachStorm)
                    {
                        ApplyAiArmyCasualties(besieger.army, 0.12f, false, rng);
                    }
                    CompleteSiegeCapture(state, world, fief, besieger, onFiefOccupied);
                }
            }
        }

        private static void CompleteSiegeCapture(
            CampaignState state,
            CongiaWorldBlueprint world,
            FiefState fief,
            LordState besieger,
            Action<int, int, int> onFiefOccupied)
        {
            CongiaFiefDef def = world.GetFief(fief.fiefId);
            string fiefName = def != null ? def.DisplayName : $"Fief {fief.fiefId}";

            bool isLiberation = fief.IsOccupied &&
                                !DiplomacyTradeSystem.AreAtWar(state, besieger.kingdomId, fief.ownerKingdomId);

            int enemyKingdomId = isLiberation ? fief.occupierKingdomId : fief.ownerKingdomId;
            float pts = GetSiegeContributionPoints(fief.tier);

            if (isLiberation)
            {
                fief.occupierKingdomId = -1;
                fief.occupierLordId = -1;
                fief.garrisonStrength = Math.Max(25, fief.maxGarrison / 5);

                WarState war = DiplomacyTradeSystem.FindActiveWarBetween(state, besieger.kingdomId, enemyKingdomId);
                if (war != null)
                {
                    war.AddContribution(besieger.id, pts);
                    DiplomacyTradeSystem.RecalculateWarscore(state, world, war);
                }

                besieger.renown += pts * 0.25f;
                besieger.influence += pts * 0.20f;
                besieger.imperialMerit += pts * 0.25f;

                ClearAllBesiegersAtFief(state, fief.fiefId);
                ResetSiege(fief.siege);

                state.AddLog("War", $"{besieger.name} of {besieger.houseName} liberated {fiefName} from enemy occupation!", fief.fiefId);
                return;
            }

            fief.occupierKingdomId = besieger.kingdomId;
            fief.occupierLordId = besieger.id;
            fief.garrisonStrength = Math.Max(20, fief.maxGarrison / 6);

            fief.AddWarContribution(besieger.id, pts);
            WarState activeWar = DiplomacyTradeSystem.FindActiveWarBetween(state, besieger.kingdomId, fief.ownerKingdomId);
            if (activeWar != null)
            {
                activeWar.AddContribution(besieger.id, pts);
                DiplomacyTradeSystem.RecalculateWarscore(state, world, activeWar);
            }

            float plunder = 35f + pts * 2.5f;
            besieger.gold += plunder;
            besieger.renown += pts * 0.30f;
            besieger.influence += pts * 0.20f;
            besieger.imperialMerit += pts * 0.25f;

            ClearAllBesiegersAtFief(state, fief.fiefId);
            ResetSiege(fief.siege);

            KingdomState kBesieger = state.GetKingdom(besieger.kingdomId);
            string kLabel = kBesieger != null ? kBesieger.name : $"Kingdom {besieger.kingdomId}";
            state.AddLog(
                "War",
                $"{fiefName} has fallen to {besieger.name} of {besieger.houseName} ({kLabel}) after siege!",
                fief.fiefId);

            onFiefOccupied?.Invoke(fief.fiefId, besieger.kingdomId, besieger.id);
        }

        // =========================================================================
        // 7. DYNAMIC PURSUIT & EVASION + STRATEGIC AI BRAIN
        // =========================================================================

        private static void RunAiTacticalPursuitAndEvasion(
            CampaignState state,
            CongiaWorldBlueprint world,
            CongiaTerrainGrid terrain)
        {
            if (state.lords == null || state.lords.Count < 2) return;

            float pursuitRadiusSq = AiScanPursuitRadius * AiScanPursuitRadius;
            float evadeRadiusSq = AiScanEvadeRadius * AiScanEvadeRadius;

            for (int i = 0; i < state.lords.Count; i++)
            {
                LordState lord = state.lords[i];
                if (lord == null || lord.isPlayer || lord.army == null) continue;
                if (lord.army.isAtSea || !HasFightingStrength(lord.army)) continue;

                // Skip peacetime lords quickly
                if (DiplomacyTradeSystem.GetActiveWarsForKingdom(state, lord.kingdomId).Count == 0)
                    continue;

                float myPower = lord.army.GetCombatPower();
                float myHp = lord.army.GetAverageHpRatio();
                int mySquads = lord.army.GetActiveSquadCount();
                int minPursuitSquads = GetAiMinWarhostSquads(state, lord);

                LordState strongestThreat = null;
                float strongestThreatPower = 0f;

                LordState bestPrey = null;
                float bestPreyScore = float.MinValue;

                for (int j = 0; j < state.lords.Count; j++)
                {
                    if (i == j) continue;
                    LordState other = state.lords[j];
                    if (other == null || other.army == null || other.army.isAtSea || !HasFightingStrength(other.army))
                        continue;
                    if (!DiplomacyTradeSystem.AreAtWar(state, lord.kingdomId, other.kingdomId))
                        continue;

                    float dx = other.army.worldX - lord.army.worldX;
                    float dy = other.army.worldY - lord.army.worldY;
                    float distSq = dx * dx + dy * dy;
                    if (distSq > pursuitRadiusSq) continue;

                    float enemyPower = other.army.GetCombatPower();

                    // Evasion check within 8.0 units when outmatched (myPower <= 0.75x enemyPower)
                    if (distSq <= evadeRadiusSq && myPower <= enemyPower * AiEvadePowerRatio)
                    {
                        if (enemyPower > strongestThreatPower)
                        {
                            strongestThreatPower = enemyPower;
                            strongestThreat = other;
                        }
                    }
                    // Pursuit check within 11.0 units when superior & fielding a real warhost (>=4-5 squads) and target is not immune
                    else if (mySquads >= minPursuitSquads && myHp >= 0.50f &&
                             other.army.battleImmunityDays <= 0f &&
                             myPower >= enemyPower * AiPursuitPowerRatio)
                    {
                        float dist = (float)Math.Sqrt(distSq);
                        float score = (myPower - enemyPower) * 0.05f - dist * 2.5f;
                        if (score > bestPreyScore)
                        {
                            bestPreyScore = score;
                            bestPrey = other;
                        }
                    }
                }

                // Priority 1: Dynamic Evasion toward nearest friendly fortified fief
                if (strongestThreat != null)
                {
                    // If already moving toward a friendly fief safely farther from the threat, keep fleeing cleanly
                    if (lord.army.isMoving && lord.army.pursuitTargetLordId < 0 && lord.army.targetFiefId > 0)
                    {
                        FiefState curDest = state.GetFief(lord.army.targetFiefId);
                        if (curDest != null && curDest.ownerKingdomId == lord.kingdomId && !curDest.IsOccupied)
                        {
                            float destDistFromThreat = Distance2D(lord.army.targetWorldX, lord.army.targetWorldY,
                                strongestThreat.army.worldX, strongestThreat.army.worldY);
                            float curDistFromThreat = Distance2D(lord.army.worldX, lord.army.worldY,
                                strongestThreat.army.worldX, strongestThreat.army.worldY);
                            if (destDistFromThreat > curDistFromThreat + 2.0f)
                                continue;
                        }
                    }

                    int safeFortFiefId = FindSafeRetreatFiefId(
                        state, world, lord,
                        strongestThreat.army.worldX, strongestThreat.army.worldY,
                        lord.army.currentFiefId,
                        preferFortified: true);

                    if (safeFortFiefId > 0)
                    {
                        CongiaFiefDef safeDef = world.GetFief(safeFortFiefId);
                        if (safeDef != null)
                        {
                            OrderArmyMoveToWorldPos(state, world, terrain, lord.id, safeDef.worldX, safeDef.worldY, safeFortFiefId, -1, out _);
                        }
                    }
                    continue;
                }

                // Priority 2: Dynamic Pursuit of weaker enemy army within 12.0 units (unless currently winning a siege or already pursuing)
                if (bestPrey != null && !lord.army.isInSiege && lord.army.pursuitTargetLordId <= 0)
                {
                    // Cap dogpiling: at most 2 friendly AI armies actively pursuing the same enemy lord
                    if (CountFriendlyArmiesPursuingLord(state, lord.kingdomId, bestPrey.id, lord.id) < 2)
                    {
                        OrderArmyMoveToWorldPos(
                            state, world, terrain, lord.id,
                            bestPrey.army.worldX, bestPrey.army.worldY,
                            bestPrey.army.currentFiefId, bestPrey.id, out _);
                    }
                }
            }
        }

        private static void RunAiLordStrategicBrain(
            CampaignState state,
            CongiaWorldBlueprint world,
            CongiaTerrainGrid terrain,
            Random rng)
        {
            if (state.lords == null || state.fiefs == null) return;

            for (int i = 0; i < state.lords.Count; i++)
            {
                LordState lord = state.lords[i];
                if (lord == null || lord.isPlayer || lord.army == null) continue;
                if (lord.army.isMoving || lord.army.isInSiege || lord.army.isAtSea) continue;
                if (lord.army.currentFiefId <= 0) continue;

                // Keep shattered or rebuilding AI lords resting at home until rebuilt
                if (lord.army.rebuildDaysRemaining > 0f || lord.army.GetActiveSquadCount() <= 0)
                    continue;

                List<WarState> wars = DiplomacyTradeSystem.GetActiveWarsForKingdom(state, lord.kingdomId);
                float avgHp = lord.army.GetAverageHpRatio();
                int activeSquads = lord.army.GetActiveSquadCount();
                int minWarhostSquads = GetAiMinWarhostSquads(state, lord);

                if (wars.Count == 0)
                {
                    int homeFiefId = FindHomeFiefId(state, lord);
                    if (homeFiefId > 0 && lord.army.currentFiefId != homeFiefId)
                    {
                        OrderArmyMove(state, world, terrain, lord.id, homeFiefId, out _);
                    }
                    else if (avgHp >= 0.90f && activeSquads >= minWarhostSquads && rng.NextDouble() < 0.14)
                    {
                        List<FiefState> owned = state.GetFiefsOwnedByLord(lord.id);
                        if (owned.Count > 1)
                        {
                            FiefState patrol = owned[rng.Next(owned.Count)];
                            if (patrol.fiefId != lord.army.currentFiefId)
                                OrderArmyMove(state, world, terrain, lord.id, patrol.fiefId, out _);
                        }
                    }
                    continue;
                }

                // Wartime: weak (<4-5 squads) or battered (<50% HP) lords stay/rally at a safe friendly fief to muster a proper warhost
                if (activeSquads < minWarhostSquads || avgHp < 0.50f)
                {
                    FiefState curFief = state.GetFief(lord.army.currentFiefId);
                    bool alreadyInSafeFriendly = curFief != null &&
                                                 curFief.ownerKingdomId == lord.kingdomId &&
                                                 !curFief.IsOccupied &&
                                                 (curFief.siege == null || !curFief.siege.active);
                    if (!alreadyInSafeFriendly)
                    {
                        int safeHome = FindSafeFriendlyFiefId(state, world, lord);
                        if (safeHome > 0 && safeHome != lord.army.currentFiefId)
                        {
                            OrderArmyMove(state, world, terrain, lord.id, safeHome, out _);
                        }
                    }
                    continue;
                }

                float myPower = lord.army.GetCombatPower();

                // Priority 1: Relieve own/allied fief under siege
                int relieveTarget = FindBesiegedFriendlyFiefToRelieve(state, world, lord, myPower);
                if (relieveTarget > 0)
                {
                    OrderArmyMove(state, world, terrain, lord.id, relieveTarget, out _);
                    continue;
                }

                // Priority 2: Liberate lord's own enemy-occupied fief
                int liberateTarget = FindOccupiedOwnFief(state, lord);
                if (liberateTarget > 0)
                {
                    OrderArmyMove(state, world, terrain, lord.id, liberateTarget, out _);
                    continue;
                }

                // Priority 3: March to besiege a reachable weak enemy border fief
                int offensiveTarget = PickWeakEnemyBorderTarget(state, world, lord, myPower, rng);
                if (offensiveTarget > 0)
                {
                    OrderArmyMove(state, world, terrain, lord.id, offensiveTarget, out _);
                }
            }
        }

        private static int FindBesiegedFriendlyFiefToRelieve(
            CampaignState state,
            CongiaWorldBlueprint world,
            LordState lord,
            float myPower)
        {
            int bestId = -1;
            float bestScore = float.MinValue;

            for (int i = 0; i < state.fiefs.Count; i++)
            {
                FiefState f = state.fiefs[i];
                if (f == null || f.siege == null || !f.siege.active) continue;
                if (f.fiefId == lord.army.currentFiefId) continue;

                bool isFriendly = f.ownerKingdomId == lord.kingdomId ||
                                  DiplomacyTradeSystem.GetRelation(state, lord.kingdomId, f.ownerKingdomId) == DiplomaticStance.Ally ||
                                  DiplomacyTradeSystem.GetRelation(state, lord.kingdomId, f.ownerKingdomId) == DiplomaticStance.Suzerain ||
                                  DiplomacyTradeSystem.GetRelation(state, lord.kingdomId, f.ownerKingdomId) == DiplomaticStance.Vassal;
                if (!isFriendly) continue;
                if (!DiplomacyTradeSystem.AreAtWar(state, lord.kingdomId, f.siege.besiegingKingdomId)) continue;

                float dist = world.DistanceBetweenFiefs(lord.army.currentFiefId, f.fiefId);
                if (dist > 55f) continue;

                LordState besieger = state.GetLord(f.siege.besiegingArmyLordId);
                float enemyPower = (besieger != null && besieger.army != null) ? besieger.army.GetCombatPower() : 500f;
                if (myPower < enemyPower * 0.72f) continue;

                if (f.ownerLordId != lord.id && CountFriendlyArmiesTargetingFief(state, lord.kingdomId, f.fiefId, lord.id) >= 2)
                    continue;

                float score = (f.ownerLordId == lord.id ? 60f : 25f)
                              + (int)f.tier * 12f
                              - dist * 1.1f;

                if (score > bestScore)
                {
                    bestScore = score;
                    bestId = f.fiefId;
                }
            }

            return bestId;
        }

        private static int FindOccupiedOwnFief(CampaignState state, LordState lord)
        {
            for (int i = 0; i < state.fiefs.Count; i++)
            {
                FiefState f = state.fiefs[i];
                if (f != null && f.ownerLordId == lord.id && f.IsOccupied &&
                    f.fiefId != lord.army.currentFiefId &&
                    DiplomacyTradeSystem.AreAtWar(state, lord.kingdomId, f.occupierKingdomId))
                {
                    return f.fiefId;
                }
            }
            return -1;
        }

        private static int PickWeakEnemyBorderTarget(
            CampaignState state,
            CongiaWorldBlueprint world,
            LordState lord,
            float myPower,
            Random rng)
        {
            int bestId = -1;
            float bestScore = float.MinValue;

            for (int i = 0; i < state.fiefs.Count; i++)
            {
                FiefState f = state.fiefs[i];
                if (f == null || f.IsOccupied) continue;
                if (f.fiefId == lord.army.currentFiefId) continue;
                if (!DiplomacyTradeSystem.AreAtWar(state, lord.kingdomId, f.ownerKingdomId)) continue;

                if (f.siege != null && f.siege.active && f.siege.besiegingKingdomId == lord.kingdomId)
                    continue;

                float dist = world.DistanceBetweenFiefs(lord.army.currentFiefId, f.fiefId);
                if (dist > 85f) continue;

                bool isBorder = IsBorderFiefAgainstKingdom(state, world, f.fiefId, lord.kingdomId);
                int fortLevel = f.GetBuildingLevel(BuildingType.Fortifications);

                if (!lord.isRuler && myPower < 1800f && f.tier == FiefTier.Capital && fortLevel >= 2)
                    continue;

                int alreadyTargeting = CountFriendlyArmiesTargetingFief(state, lord.kingdomId, f.fiefId, lord.id);
                if (alreadyTargeting >= 2)
                    continue;

                float weaknessScore = 45f - (f.garrisonStrength * 0.08f) - fortLevel * 12f;
                float strategicValue = (lord.isRuler ? (int)f.tier * 10f : (f.tier == FiefTier.Town ? 10f : 5f));
                float borderBonus = isBorder ? 28f : 0f;
                float distancePenalty = dist * 0.95f;
                float spreadPenalty = alreadyTargeting * 28f;
                float jitter = (float)rng.NextDouble() * 14f;

                float score = weaknessScore + strategicValue + borderBonus - distancePenalty - spreadPenalty + jitter;
                if (score > bestScore)
                {
                    bestScore = score;
                    bestId = f.fiefId;
                }
            }

            return bestId;
        }

        private static int CountFriendlyArmiesTargetingFief(CampaignState state, int kingdomId, int fiefId, int excludeLordId)
        {
            if (state.lords == null) return 0;
            int count = 0;
            for (int i = 0; i < state.lords.Count; i++)
            {
                LordState l = state.lords[i];
                if (l == null || l.id == excludeLordId || l.kingdomId != kingdomId || l.army == null) continue;
                if (l.army.isMoving && l.army.targetFiefId == fiefId)
                    count++;
            }
            return count;
        }

        private static int CountFriendlyArmiesPursuingLord(CampaignState state, int kingdomId, int preyLordId, int excludeLordId)
        {
            if (state.lords == null) return 0;
            int count = 0;
            for (int i = 0; i < state.lords.Count; i++)
            {
                LordState l = state.lords[i];
                if (l == null || l.id == excludeLordId || l.kingdomId != kingdomId || l.army == null) continue;
                if (l.army.isMoving && l.army.pursuitTargetLordId == preyLordId)
                    count++;
            }
            return count;
        }

        private static bool CanEngageInOpenField(CampaignState state, LordState lordA, LordState lordB)
        {
            if (state == null || lordA == null || lordB == null || lordA.army == null || lordB.army == null)
                return false;
            if (!DiplomacyTradeSystem.AreAtWar(state, lordA.kingdomId, lordB.kingdomId))
                return false;
            if (!HasFightingStrength(lordA.army) || !HasFightingStrength(lordB.army))
                return false;

            bool aImmune = lordA.army.battleImmunityDays > 0f;
            bool bImmune = lordB.army.battleImmunityDays > 0f;
            if (aImmune || bImmune)
            {
                bool aPursuingVulnerableB = lordA.army.pursuitTargetLordId == lordB.id && !bImmune;
                bool bPursuingVulnerableA = lordB.army.pursuitTargetLordId == lordA.id && !aImmune;
                if (!aPursuingVulnerableB && !bPursuingVulnerableA)
                    return false;
            }

            return true;
        }

        private static int GetAiMinWarhostSquads(CampaignState state, LordState lord)
        {
            if (state == null || lord == null) return 4;
            if (lord.isRuler) return 5;
            int kingdomFiefs = state.GetFiefsOwnedByKingdom(lord.kingdomId).Count;
            return (kingdomFiefs <= 14 || lord.rank == NobleRank.Baron) ? 4 : 5;
        }

        private static bool HasHostileLandArmyWithin(CampaignState state, LordState movingLord, float radius)
        {
            if (state.lords == null || movingLord == null || movingLord.army == null) return false;
            float rSq = radius * radius;
            float ax = movingLord.army.worldX;
            float ay = movingLord.army.worldY;

            for (int i = 0; i < state.lords.Count; i++)
            {
                LordState other = state.lords[i];
                if (other == null || other.id == movingLord.id || other.army == null) continue;
                if (other.army.isAtSea) continue;
                if (!CanEngageInOpenField(state, movingLord, other)) continue;

                float dx = other.army.worldX - ax;
                float dy = other.army.worldY - ay;
                if (dx * dx + dy * dy <= rSq)
                    return true;
            }
            return false;
        }

        private static bool IsBorderFiefAgainstKingdom(CampaignState state, CongiaWorldBlueprint world, int fiefId, int attackingKingdomId)
        {
            CongiaFiefDef def = world.GetFief(fiefId);
            if (def == null) return false;

            if (AnyNeighborControlledBy(state, def.landNeighbors, attackingKingdomId)) return true;
            if (AnyNeighborControlledBy(state, def.roadNeighbors, attackingKingdomId)) return true;
            if (AnyNeighborControlledBy(state, def.seaNeighbors, attackingKingdomId)) return true;
            return false;
        }

        private static bool AnyNeighborControlledBy(CampaignState state, int[] neighbors, int kingdomId)
        {
            if (neighbors == null) return false;
            for (int i = 0; i < neighbors.Length; i++)
            {
                FiefState nb = state.GetFief(neighbors[i]);
                if (nb != null && nb.EffectiveControllerKingdomId == kingdomId)
                    return true;
            }
            return false;
        }

        private static int FindHomeFiefId(CampaignState state, LordState lord)
        {
            List<FiefState> owned = state.GetFiefsOwnedByLord(lord.id);
            FiefState best = null;
            int bestScore = -1;
            for (int i = 0; i < owned.Count; i++)
            {
                FiefState f = owned[i];
                if (f.IsOccupied) continue;
                int score = (int)f.tier * 100000 + f.population;
                if (score > bestScore)
                {
                    bestScore = score;
                    best = f;
                }
            }

            if (best != null) return best.fiefId;

            KingdomState k = state.GetKingdom(lord.kingdomId);
            return k != null ? k.capitalFiefId : -1;
        }

        private static int FindSafeFriendlyFiefId(CampaignState state, CongiaWorldBlueprint world, LordState lord)
        {
            int home = FindHomeFiefId(state, lord);
            if (home > 0)
            {
                FiefState hf = state.GetFief(home);
                if (hf != null && !hf.IsOccupied && (hf.siege == null || !hf.siege.active))
                    return home;
            }

            int bestId = -1;
            float bestDist = float.MaxValue;
            for (int i = 0; i < state.fiefs.Count; i++)
            {
                FiefState f = state.fiefs[i];
                if (f == null || f.IsOccupied || f.ownerKingdomId != lord.kingdomId) continue;
                if (f.siege != null && f.siege.active) continue;

                float d = world.DistanceBetweenFiefs(lord.army.currentFiefId, f.fiefId);
                if (d < bestDist)
                {
                    bestDist = d;
                    bestId = f.fiefId;
                }
            }
            return bestId;
        }

        private static float ComputeEdgeCost(
            CampaignState state,
            CongiaWorldBlueprint world,
            CongiaFiefDef curDef,
            CongiaFiefDef nbDef,
            int movingKingdomId,
            bool isGoal)
        {
            float dx = curDef.worldX - nbDef.worldX;
            float dy = curDef.worldY - nbDef.worldY;
            float dist = Math.Max(0.5f, (float)Math.Sqrt(dx * dx + dy * dy));

            bool isRoad = curDef.IsRoadNeighbor(nbDef.id) || nbDef.IsRoadNeighbor(curDef.id);
            bool isLand = curDef.IsLandNeighbor(nbDef.id) || nbDef.IsLandNeighbor(curDef.id);
            bool isSeaOnly = !isRoad && !isLand;

            float edgeMult = isRoad ? RoadCostMultiplier : (isLand ? LandCostMultiplier : SeaCostMultiplier);
            float biomeMult = isSeaOnly ? 1.0f : GetBiomeMovementCost(nbDef.biomeName, nbDef.avgElevation);

            float buildingMult = 1.0f;
            float passageMult = 1.0f;

            if (state != null)
            {
                FiefState curState = state.GetFief(curDef.id);
                FiefState nbState = state.GetFief(nbDef.id);

                if (!isSeaOnly)
                {
                    if ((curState != null && curState.HasBuilding(BuildingType.PavedRoads)) ||
                        (nbState != null && nbState.HasBuilding(BuildingType.PavedRoads)))
                    {
                        buildingMult = PavedRoadsCostMultiplier;
                    }
                }
                else
                {
                    if ((curState != null && curState.HasBuilding(BuildingType.HarborWharf)) ||
                        (nbState != null && nbState.HasBuilding(BuildingType.HarborWharf)))
                    {
                        buildingMult = 0.90f;
                    }
                }

                if (movingKingdomId > 0 && !isGoal && nbState != null)
                {
                    int controller = nbState.EffectiveControllerKingdomId;
                    if (controller == movingKingdomId)
                    {
                        passageMult = 0.96f;
                    }
                    else if (DiplomacyTradeSystem.AreAtWar(state, movingKingdomId, controller))
                    {
                        passageMult = 1.12f;
                    }
                    else
                    {
                        DiplomaticStance stance = DiplomacyTradeSystem.GetRelation(state, movingKingdomId, controller);
                        if (stance == DiplomaticStance.Ally || stance == DiplomaticStance.Suzerain || stance == DiplomaticStance.Vassal)
                            passageMult = 0.98f;
                        else
                            passageMult = 1.04f;
                    }
                }
            }

            return dist * edgeMult * biomeMult * buildingMult * passageMult;
        }

        private static float Heuristic(CongiaFiefDef a, CongiaFiefDef b)
        {
            float dx = a.worldX - b.worldX;
            float dy = a.worldY - b.worldY;
            return (float)Math.Sqrt(dx * dx + dy * dy) * 0.52f;
        }

        private static void CollectDistinctNeighbors(CongiaFiefDef f, List<int> buffer)
        {
            buffer.Clear();
            AppendUnique(f.roadNeighbors, buffer);
            AppendUnique(f.landNeighbors, buffer);
            AppendUnique(f.seaNeighbors, buffer);
        }

        private static void AppendUnique(int[] arr, List<int> buffer)
        {
            if (arr == null) return;
            for (int i = 0; i < arr.Length; i++)
            {
                int id = arr[i];
                if (id > 0 && !buffer.Contains(id))
                    buffer.Add(id);
            }
        }

        private static void ReconstructPath(Dictionary<int, int> cameFrom, int startFiefId, int goalFiefId, List<int> output)
        {
            output.Clear();
            int cur = goalFiefId;
            int safety = 0;
            while (cur != startFiefId && safety < 1000)
            {
                output.Add(cur);
                if (!cameFrom.TryGetValue(cur, out cur))
                {
                    output.Clear();
                    return;
                }
                safety++;
            }
            output.Reverse();
        }

        private static void EnsureArmyWorldPositionInitialized(CongiaWorldBlueprint world, CampaignArmyState army)
        {
            if (army == null || world == null) return;
            if (Math.Abs(army.worldX) < 0.001f && Math.Abs(army.worldY) < 0.001f && army.currentFiefId > 0)
            {
                CongiaFiefDef fDef = world.GetFief(army.currentFiefId);
                if (fDef != null)
                {
                    army.worldX = fDef.worldX;
                    army.worldY = fDef.worldY;
                }
            }
            else if (army.currentFiefId <= 0)
            {
                army.currentFiefId = FindNearestFiefId(world, army.worldX, army.worldY);
            }
        }

        private static void SyncLegacyPathFiefId(CongiaWorldBlueprint world, CampaignArmyState army)
        {
            if (world == null || army == null || army.pathFiefIds == null || army.pathFiefIds.Count == 0)
                return;

            int frontId = army.pathFiefIds[0];
            CongiaFiefDef frontDef = world.GetFief(frontId);
            if (frontDef != null && Distance2D(army.worldX, army.worldY, frontDef.worldX, frontDef.worldY) <= 0.6f)
            {
                army.currentFiefId = frontId;
                army.pathFiefIds.RemoveAt(0);
            }
        }

        private static int FindUpcomingPortFiefId(CampaignArmyState army)
        {
            if (army == null || !army.HasActiveWaypoints) return -1;
            for (int i = army.waypointIndex; i < army.waypoints.Count; i++)
            {
                if (army.waypoints[i].portFiefId > 0)
                    return army.waypoints[i].portFiefId;
                if (!army.waypoints[i].isSea)
                    break;
            }
            return -1;
        }

        private static bool PathContainsSea(List<ArmyWaypoint> waypoints)
        {
            if (waypoints == null) return false;
            for (int i = 0; i < waypoints.Count; i++)
            {
                if (waypoints[i].isSea) return true;
            }
            return false;
        }

        private static int FindNearestFiefId(CongiaWorldBlueprint world, float worldX, float worldY)
        {
            if (world == null || world.fiefs == null || world.fiefs.Count == 0) return -1;
            int bestId = world.fiefs[0].id;
            float bestDistSq = float.MaxValue;
            for (int i = 0; i < world.fiefs.Count; i++)
            {
                CongiaFiefDef f = world.fiefs[i];
                if (f == null) continue;
                float dx = f.worldX - worldX;
                float dy = f.worldY - worldY;
                float d2 = dx * dx + dy * dy;
                if (d2 < bestDistSq)
                {
                    bestDistSq = d2;
                    bestId = f.id;
                }
            }
            return bestId;
        }

        private static bool HasFightingStrength(CampaignArmyState army)
        {
            if (army == null) return false;
            if (army.rebuildDaysRemaining > 0f) return false;
            return army.GetActiveSquadCount() > 0;
        }

        private static float GetArmyCavalryRatio(CampaignArmyState army)
        {
            if (army == null || army.squads == null || army.squads.Count == 0)
                return 0f;

            int active = 0;
            int mounted = 0;
            for (int i = 0; i < army.squads.Count; i++)
            {
                CampaignSquadEntry sq = army.squads[i];
                if (sq == null || sq.loadout == null || sq.hpRatio <= 0.01f) continue;
                active++;
                if (sq.loadout.unitType == UnitType.Cavalry ||
                    sq.loadout.secondary == SecondaryType.LightSteed ||
                    sq.loadout.secondary == SecondaryType.Warhorse ||
                    sq.loadout.secondary == SecondaryType.BardedDestrier)
                {
                    mounted++;
                }
            }

            return active > 0 ? (float)mounted / active : 0f;
        }

        private static bool LordHasStrategicCategory(
            CampaignState state,
            CongiaWorldBlueprint world,
            LordState lord,
            StrategicGoodCategory targetCategory)
        {
            if (state == null || world == null || lord == null || targetCategory == StrategicGoodCategory.None)
                return false;

            if (state.fiefs != null)
            {
                for (int i = 0; i < state.fiefs.Count; i++)
                {
                    FiefState f = state.fiefs[i];
                    if (f == null || f.ownerLordId != lord.id || f.IsOccupied) continue;
                    CongiaFiefDef def = world.GetFief(f.fiefId);
                    if (def == null || def.localGoodIds == null) continue;
                    for (int g = 0; g < def.localGoodIds.Length; g++)
                    {
                        CongiaGoodDef good = world.GetGood(def.localGoodIds[g]);
                        if (good != null && good.GetCategory() == targetCategory)
                            return true;
                    }
                }
            }

            if (state.tradeCharters != null)
            {
                for (int i = 0; i < state.tradeCharters.Count; i++)
                {
                    LordTradeCharter c = state.tradeCharters[i];
                    if (c != null && c.isActive && c.lordId == lord.id && c.strategicCategory == targetCategory)
                        return true;
                }
            }

            return false;
        }

        private static bool IsHostileFiefForKingdom(CampaignState state, int kingdomId, FiefState fief)
        {
            if (fief == null || kingdomId <= 0) return false;
            if (!fief.IsOccupied)
                return DiplomacyTradeSystem.AreAtWar(state, kingdomId, fief.ownerKingdomId);
            return DiplomacyTradeSystem.AreAtWar(state, kingdomId, fief.occupierKingdomId);
        }

        private static int FindStationedHostileLordId(CampaignState state, int attackerKingdomId, int fiefId, int excludeLordId)
        {
            if (state.lords == null) return -1;
            for (int i = 0; i < state.lords.Count; i++)
            {
                LordState l = state.lords[i];
                if (l == null || l.id == excludeLordId || l.army == null) continue;
                if (l.army.isMoving || l.army.isAtSea || l.army.currentFiefId != fiefId) continue;
                if (!HasFightingStrength(l.army)) continue;
                if (DiplomacyTradeSystem.AreAtWar(state, attackerKingdomId, l.kingdomId))
                    return l.id;
            }
            return -1;
        }

        private static float SumFriendlyArmyPowerAtFief(CampaignState state, CongiaWorldBlueprint world, int kingdomId, int fiefId)
        {
            float total = 0f;
            if (state.lords == null) return 0f;

            CongiaFiefDef fDef = world != null ? world.GetFief(fiefId) : null;

            for (int i = 0; i < state.lords.Count; i++)
            {
                LordState l = state.lords[i];
                if (l == null || l.army == null || l.army.isMoving || l.army.isAtSea) continue;
                if (!HasFightingStrength(l.army)) continue;

                bool atFief = l.army.currentFiefId == fiefId ||
                              (fDef != null && Distance2D(l.army.worldX, l.army.worldY, fDef.worldX, fDef.worldY) <= SiegeInitiationRadius + 0.5f);
                if (!atFief) continue;

                bool sameOrAllied = l.kingdomId == kingdomId ||
                                    DiplomacyTradeSystem.GetRelation(state, kingdomId, l.kingdomId) == DiplomaticStance.Ally ||
                                    DiplomacyTradeSystem.GetRelation(state, kingdomId, l.kingdomId) == DiplomaticStance.Suzerain ||
                                    DiplomacyTradeSystem.GetRelation(state, kingdomId, l.kingdomId) == DiplomaticStance.Vassal;
                if (sameOrAllied)
                {
                    total += l.army.GetCombatPower();
                }
            }

            return Math.Max(100f, total);
        }

        private static void ReleaseSiegeByLord(CampaignState state, int lordId)
        {
            LordState lord = state.GetLord(lordId);
            if (lord != null && lord.army != null)
            {
                lord.army.isInSiege = false;
            }

            if (state.fiefs == null) return;
            for (int i = 0; i < state.fiefs.Count; i++)
            {
                FiefState f = state.fiefs[i];
                if (f != null && f.siege != null && f.siege.active && f.siege.besiegingArmyLordId == lordId)
                {
                    int replacementId = FindFriendlyReplacementBesieger(state, f.siege.besiegingKingdomId, f.fiefId, lordId);
                    if (replacementId > 0)
                    {
                        f.siege.besiegingArmyLordId = replacementId;
                    }
                    else
                    {
                        ResetSiege(f.siege);
                    }
                }
            }
        }

        private static int FindFriendlyReplacementBesieger(CampaignState state, int kingdomId, int fiefId, int excludeLordId)
        {
            if (state.lords == null) return -1;
            for (int i = 0; i < state.lords.Count; i++)
            {
                LordState l = state.lords[i];
                if (l == null || l.id == excludeLordId || l.kingdomId != kingdomId) continue;
                if (l.army == null || l.army.isMoving || l.army.isAtSea || l.army.currentFiefId != fiefId) continue;
                if (HasFightingStrength(l.army)) return l.id;
            }
            return -1;
        }

        private static void ClearAllBesiegersAtFief(CampaignState state, int fiefId)
        {
            if (state.lords == null) return;
            for (int i = 0; i < state.lords.Count; i++)
            {
                LordState l = state.lords[i];
                if (l != null && l.army != null && l.army.isInSiege && l.army.currentFiefId == fiefId)
                {
                    l.army.isInSiege = false;
                }
            }
        }

        private static void ResetSiege(SiegeState siege)
        {
            if (siege == null) return;
            siege.active = false;
            siege.besiegingArmyLordId = -1;
            siege.besiegingKingdomId = -1;
            siege.daysBesieged = 0;
            siege.siegeProgress = 0f;
            siege.wallIntegrity = 100f;
        }

        private static float GetSiegeContributionPoints(FiefTier tier)
        {
            switch (tier)
            {
                case FiefTier.Capital: return 65f;
                case FiefTier.City: return 40f;
                case FiefTier.Town: return 25f;
                default: return 15f;
            }
        }

        private static float Distance2D(float ax, float ay, float bx, float by)
        {
            float dx = bx - ax;
            float dy = by - ay;
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }

        private static float ClampFloat(float v, float min, float max)
        {
            if (v < min) return min;
            if (v > max) return max;
            return v;
        }

        // Minimal allocation binary min-heap for A* open set
        private sealed class MinHeap
        {
            private readonly List<(int node, float priority)> _items = new List<(int, float)>(64);

            public int Count => _items.Count;

            public void Push(int node, float priority)
            {
                _items.Add((node, priority));
                SiftUp(_items.Count - 1);
            }

            public int Pop()
            {
                int root = _items[0].node;
                int last = _items.Count - 1;
                _items[0] = _items[last];
                _items.RemoveAt(last);
                if (_items.Count > 0) SiftDown(0);
                return root;
            }

            private void SiftUp(int idx)
            {
                while (idx > 0)
                {
                    int parent = (idx - 1) >> 1;
                    if (_items[idx].priority >= _items[parent].priority) break;
                    var tmp = _items[idx];
                    _items[idx] = _items[parent];
                    _items[parent] = tmp;
                    idx = parent;
                }
            }

            private void SiftDown(int idx)
            {
                int count = _items.Count;
                while (true)
                {
                    int left = (idx << 1) + 1;
                    int right = left + 1;
                    int smallest = idx;

                    if (left < count && _items[left].priority < _items[smallest].priority)
                        smallest = left;
                    if (right < count && _items[right].priority < _items[smallest].priority)
                        smallest = right;

                    if (smallest == idx) break;
                    var tmp = _items[idx];
                    _items[idx] = _items[smallest];
                    _items[smallest] = tmp;
                    idx = smallest;
                }
            }
        }
    }
}
