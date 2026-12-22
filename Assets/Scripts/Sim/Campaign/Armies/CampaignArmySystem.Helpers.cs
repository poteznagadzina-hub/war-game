using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    public static partial class CampaignArmySystem
    {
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

        private static float GetLordSeaSpeedBonusPct(CampaignState state, LordState lord)
        {
            if (state == null || lord == null || state.fiefs == null)
                return 0f;

            float best = 0f;
            for (int i = 0; i < state.fiefs.Count; i++)
            {
                FiefState f = state.fiefs[i];
                if (f == null || f.ownerLordId != lord.id || f.IsOccupied) continue;

                FiefBuildingBonuses b = BuildingDatabase.ComputeFiefBuildingBonuses(f);
                if (b.seaSpeedBonusPct > best)
                    best = b.seaSpeedBonusPct;
            }
            return best;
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

        public static bool IsHostileFiefForKingdom(CampaignState state, int kingdomId, FiefState fief)
        {
            if (fief == null || kingdomId <= 0) return false;
            if (!fief.IsOccupied)
                return DiplomacyTradeSystem.AreAtWar(state, kingdomId, fief.ownerKingdomId);
            return DiplomacyTradeSystem.AreAtWar(state, kingdomId, fief.occupierKingdomId);
        }

        /// <summary>
        /// Returns true when the lord's army is halted inside a non-hostile fief (city/town/village/capital),
        /// not moving, not at sea, and not actively besieging a settlement.
        /// </summary>
        public static bool IsStationedInCity(CampaignState state, CongiaWorldBlueprint world, LordState lord, out int stationedFiefId)
        {
            stationedFiefId = -1;
            if (state == null || lord == null || lord.army == null)
                return false;

            CampaignArmyState army = lord.army;
            if (army.isMoving || army.isAtSea || army.isInSiege || army.currentFiefId <= 0)
                return false;

            FiefState fief = state.GetFief(army.currentFiefId);
            if (fief == null)
                return false;

            if (IsHostileFiefForKingdom(state, lord.kingdomId, fief))
                return false;

            if (world != null)
            {
                CongiaFiefDef fDef = world.GetFief(army.currentFiefId);
                if (fDef != null && Distance2D(army.worldX, army.worldY, fDef.worldX, fDef.worldY) > SiegeInitiationRadius + 0.5f)
                    return false;
            }

            stationedFiefId = fief.fiefId;
            return true;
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
