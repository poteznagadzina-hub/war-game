using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    public static partial class CampaignArmySystem
    {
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

    }
}
