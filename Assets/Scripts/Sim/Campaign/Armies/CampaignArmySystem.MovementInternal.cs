using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    public static partial class CampaignArmySystem
    {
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

    }
}
