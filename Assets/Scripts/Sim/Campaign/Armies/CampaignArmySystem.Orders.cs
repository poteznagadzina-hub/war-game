using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    public static partial class CampaignArmySystem
    {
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
            if (lordId == state.playerLordId && CaptivitySystem.IsLordImprisoned(state, lordId))
            {
                reason = CaptivitySystem.GetImprisonmentBlockReason(state);
                return false;
            }
            if (lordId == state.playerLordId && PregnancyEngine.IsFemalePlayerLateTrimester(state))
            {
                reason = PregnancyEngine.GetFemalePlayerRestrictionReason(state);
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
            HouseCouncilAndManorEngine.ValidateAndPruneCouncil(state, lordId);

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

    }
}
