using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    public static partial class CampaignArmySystem
    {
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

                KnownArmyIntel strongestThreat = default;
                bool hasThreat = false;
                float strongestThreatPower = 0f;

                KnownArmyIntel bestPrey = default;
                bool hasPrey = false;
                float bestPreyScore = float.MinValue;

                List<KnownArmyIntel> knownEnemies = CampaignIntelEngine.GetAiKnownEnemyArmies(state, lord);
                for (int j = 0; j < knownEnemies.Count; j++)
                {
                    KnownArmyIntel ke = knownEnemies[j];
                    if (ke.lordId == lord.id) continue;
                    if (!ke.isDecoy && ke.lordId > 0)
                    {
                        LordState realOther = state.GetLord(ke.lordId);
                        if (realOther != null && realOther.army != null && realOther.army.battleImmunityDays > 0f)
                            continue;
                    }

                    float dx = ke.worldX - lord.army.worldX;
                    float dy = ke.worldY - lord.army.worldY;
                    float distSq = dx * dx + dy * dy;
                    if (!ke.isDecoy && distSq > pursuitRadiusSq) continue;
                    if (ke.isDecoy && distSq > (pursuitRadiusSq * 4.5f)) continue;

                    float enemyPower = ke.estPower;

                    // Evasion check within 8.0 units when outmatched (myPower <= 0.75x enemyPower)
                    if (distSq <= evadeRadiusSq && myPower <= enemyPower * AiEvadePowerRatio)
                    {
                        if (enemyPower > strongestThreatPower)
                        {
                            strongestThreatPower = enemyPower;
                            strongestThreat = ke;
                            hasThreat = true;
                        }
                    }
                    // Pursuit check when superior (or decoy signature lures warhost)
                    else if (mySquads >= minPursuitSquads && myHp >= 0.50f &&
                             (ke.isDecoy || myPower >= enemyPower * AiPursuitPowerRatio))
                    {
                        float dist = (float)Math.Sqrt(distSq);
                        float decoyBias = ke.isDecoy ? 24f : 0f;
                        float score = (myPower - enemyPower) * 0.05f - dist * 2.5f + decoyBias;
                        if (score > bestPreyScore)
                        {
                            bestPreyScore = score;
                            bestPrey = ke;
                            hasPrey = true;
                        }
                    }
                }

                // Priority 1: Dynamic Evasion toward nearest friendly fortified fief
                if (hasThreat)
                {
                    // If already moving toward a friendly fief safely farther from the threat, keep fleeing cleanly
                    if (lord.army.isMoving && lord.army.pursuitTargetLordId < 0 && lord.army.targetFiefId > 0)
                    {
                        FiefState curDest = state.GetFief(lord.army.targetFiefId);
                        if (curDest != null && curDest.ownerKingdomId == lord.kingdomId && !curDest.IsOccupied)
                        {
                            float destDistFromThreat = Distance2D(lord.army.targetWorldX, lord.army.targetWorldY,
                                strongestThreat.worldX, strongestThreat.worldY);
                            float curDistFromThreat = Distance2D(lord.army.worldX, lord.army.worldY,
                                strongestThreat.worldX, strongestThreat.worldY);
                            if (destDistFromThreat > curDistFromThreat + 2.0f)
                                continue;
                        }
                    }

                    int safeFortFiefId = FindSafeRetreatFiefId(
                        state, world, lord,
                        strongestThreat.worldX, strongestThreat.worldY,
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

                // Priority 2: Dynamic Pursuit of weaker known enemy army (or decoy signature)
                if (hasPrey && !lord.army.isInSiege && lord.army.pursuitTargetLordId <= 0)
                {
                    if (bestPrey.isDecoy)
                    {
                        int nearFief = FindNearestFiefId(world, bestPrey.worldX, bestPrey.worldY);
                        OrderArmyMoveToWorldPos(
                            state, world, terrain, lord.id,
                            bestPrey.worldX, bestPrey.worldY,
                            nearFief, -1, out _);
                    }
                    else if (CountFriendlyArmiesPursuingLord(state, lord.kingdomId, bestPrey.lordId, lord.id) < 2)
                    {
                        LordState targetLord = state.GetLord(bestPrey.lordId);
                        int tfId = targetLord?.army != null ? targetLord.army.currentFiefId : FindNearestFiefId(world, bestPrey.worldX, bestPrey.worldY);
                        OrderArmyMoveToWorldPos(
                            state, world, terrain, lord.id,
                            bestPrey.worldX, bestPrey.worldY,
                            tfId, bestPrey.isLive ? bestPrey.lordId : -1, out _);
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

                // Priority 3: March to besiege a reachable weak perceived enemy border fief
                int offensiveTarget = PickWeakEnemyBorderTarget(state, world, lord, myPower, rng);
                if (offensiveTarget > 0)
                {
                    OrderArmyMove(state, world, terrain, lord.id, offensiveTarget, out _);
                    continue;
                }

                // Priority 4 (Deterministic Fog Fallback): Patrol toward last-known threat or friendly border facing enemy
                int fallbackTarget = FindBlindAiFallbackTarget(state, world, lord);
                if (fallbackTarget > 0 && fallbackTarget != lord.army.currentFiefId)
                {
                    OrderArmyMove(state, world, terrain, lord.id, fallbackTarget, out _);
                }
            }
        }

        private static int FindBlindAiFallbackTarget(CampaignState state, CongiaWorldBlueprint world, LordState lord)
        {
            if (state == null || world == null || lord?.army == null) return -1;

            // 1. Move toward freshest known threat / decoy within intel snapshot
            FactionIntelSnapshot sn = CampaignIntelEngine.GetIntelState(state)?.GetSnapshot(lord.kingdomId);
            if (sn != null)
            {
                if (sn.decoys != null)
                {
                    for (int i = 0; i < sn.decoys.Count; i++)
                    {
                        DecoyArmyIntel dc = sn.decoys[i];
                        if (dc != null && dc.expiresOnDay >= state.totalDays && dc.fakeFiefId > 0)
                            return dc.fakeFiefId;
                    }
                }
                if (sn.ghostMarkers != null && sn.ghostMarkers.Count > 0)
                {
                    ArmyGhostMarker newest = null;
                    for (int i = 0; i < sn.ghostMarkers.Count; i++)
                    {
                        ArmyGhostMarker gm = sn.ghostMarkers[i];
                        if (gm == null || !DiplomacyTradeSystem.AreAtWar(state, lord.kingdomId, gm.kingdomId)) continue;
                        if (newest == null || gm.lastSeenDay > newest.lastSeenDay) newest = gm;
                    }
                    if (newest != null)
                    {
                        int nearId = FindNearestFiefId(world, newest.worldX, newest.worldY);
                        if (nearId > 0) return nearId;
                    }
                }
            }

            // 2. Otherwise march to closest perceived enemy border fief or friendly frontier fief
            int bestEnemyBorder = -1;
            float bestDist = float.MaxValue;
            int bestFriendlyBorder = -1;
            float bestFriendlyDist = float.MaxValue;
            for (int i = 0; i < state.fiefs.Count; i++)
            {
                FiefState f = state.fiefs[i];
                if (f == null || f.fiefId == lord.army.currentFiefId) continue;
                PerceivedFiefIntel pf = CampaignIntelEngine.GetPerceivedFief(state, lord.kingdomId, f.fiefId);
                int pOwner = pf != null ? pf.perceivedOwnerKingdomId : f.ownerKingdomId;
                float d = world.DistanceBetweenFiefs(lord.army.currentFiefId, f.fiefId);
                if (DiplomacyTradeSystem.AreAtWar(state, lord.kingdomId, pOwner) && d < bestDist)
                {
                    bestDist = d;
                    bestEnemyBorder = f.fiefId;
                }
                else if (pOwner == lord.kingdomId && IsBorderFiefAgainstAnyEnemy(state, world, f.fiefId, lord.kingdomId) && d < bestFriendlyDist)
                {
                    bestFriendlyDist = d;
                    bestFriendlyBorder = f.fiefId;
                }
            }
            if (bestEnemyBorder > 0) return bestEnemyBorder;
            if (bestFriendlyBorder > 0) return bestFriendlyBorder;

            // 3. Coastal / sea-lane fallback so blind AI warhosts never stall on shorelines under symmetric Fog of War
            int bestSeaTarget = -1;
            float bestSeaDist = float.MaxValue;
            CongiaFiefDef curDef = world.GetFief(lord.army.currentFiefId);
            if (curDef?.seaNeighbors != null && curDef.seaNeighbors.Length > 0)
            {
                for (int i = 0; i < curDef.seaNeighbors.Length; i++)
                {
                    int nbId = curDef.seaNeighbors[i];
                    FiefState nb = state.GetFief(nbId);
                    if (nb == null) continue;
                    if (DiplomacyTradeSystem.AreAtWar(state, lord.kingdomId, nb.EffectiveControllerKingdomId))
                        return nbId;
                }
            }
            for (int i = 0; i < state.fiefs.Count; i++)
            {
                FiefState f = state.fiefs[i];
                if (f == null || f.fiefId == lord.army.currentFiefId) continue;
                CongiaFiefDef fd = world.GetFief(f.fiefId);
                if (fd?.seaNeighbors == null || fd.seaNeighbors.Length == 0) continue;
                if (f.ownerKingdomId == lord.kingdomId)
                {
                    float d = world.DistanceBetweenFiefs(lord.army.currentFiefId, f.fiefId);
                    if (d < bestSeaDist) { bestSeaDist = d; bestSeaTarget = f.fiefId; }
                }
            }
            return bestSeaTarget;
        }

        private static bool IsBorderFiefAgainstAnyEnemy(CampaignState state, CongiaWorldBlueprint world, int fiefId, int kingdomId)
        {
            CongiaFiefDef def = world.GetFief(fiefId);
            if (def == null) return false;
            int[][] groups = { def.landNeighbors, def.roadNeighbors, def.seaNeighbors };
            for (int g = 0; g < groups.Length; g++)
            {
                int[] arr = groups[g];
                if (arr == null) continue;
                for (int i = 0; i < arr.Length; i++)
                {
                    FiefState nb = state.GetFief(arr[i]);
                    if (nb != null && DiplomacyTradeSystem.AreAtWar(state, kingdomId, nb.EffectiveControllerKingdomId))
                        return true;
                }
            }
            return false;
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
                if (f == null) continue;
                if (f.fiefId == lord.army.currentFiefId) continue;

                PerceivedFiefIntel pf = CampaignIntelEngine.GetPerceivedFief(state, lord.kingdomId, f.fiefId);
                int pOwnerK = pf != null ? pf.perceivedOwnerKingdomId : f.ownerKingdomId;
                int pOccK = pf != null ? pf.perceivedOccupierKingdomId : f.occupierKingdomId;
                if (pOccK > 0 && pOccK != pOwnerK) continue;
                if (!DiplomacyTradeSystem.AreAtWar(state, lord.kingdomId, pOwnerK)) continue;

                if (f.siege != null && f.siege.active && f.siege.besiegingKingdomId == lord.kingdomId)
                    continue;

                float dist = world.DistanceBetweenFiefs(lord.army.currentFiefId, f.fiefId);
                if (dist > 85f) continue;

                bool isBorder = IsBorderFiefAgainstKingdom(state, world, f.fiefId, lord.kingdomId);
                int fortLevel = (pf != null && pf.perceivedStructuresKnown) ? f.GetBuildingLevel(BuildingType.Fortifications) : 1;

                if (!lord.isRuler && myPower < 1800f && f.tier == FiefTier.Capital && fortLevel >= 2)
                    continue;

                int alreadyTargeting = CountFriendlyArmiesTargetingFief(state, lord.kingdomId, f.fiefId, lord.id);
                if (alreadyTargeting >= 2)
                    continue;

                int estGarrison = (pf != null && pf.hasGarrisonIntel && pf.perceivedGarrison >= 0)
                    ? pf.perceivedGarrison
                    : (f.tier == FiefTier.Capital ? 260 : (f.tier == FiefTier.City ? 180 : 100));
                float weaknessScore = 45f - (estGarrison * 0.08f) - fortLevel * 12f;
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

    }
}
