using System;
using System.Collections.Generic;
using System.Text;

namespace WarGame.Campaign
{
    public static partial class CampaignBattleBridge
    {
        private static void CollectPreBattleActiveSquads(
            CampaignArmyState army,
            int maxCount,
            out List<CampaignSquadEntry> entries,
            out List<float> startHp)
        {
            entries = new List<CampaignSquadEntry>();
            startHp = new List<float>();
            if (army?.squads == null) return;
            for (int i = 0; i < army.squads.Count && entries.Count < maxCount; i++)
            {
                CampaignSquadEntry entry = army.squads[i];
                if (entry == null || entry.loadout == null || entry.hpRatio <= 0.01f) continue;
                entries.Add(entry);
                startHp.Add(Clamp01(entry.hpRatio));
            }
        }

        private static void ApplyArmyCasualties(
            CampaignArmyState army,
            List<float> survivingRatios,
            float survivingCommanderHpRatio,
            int maxMappedSquads,
            bool isPlayer,
            bool retreated,
            bool won,
            CampaignState state = null,
            CongiaWorldBlueprint world = null,
            LordState lord = null)
        {
            if (army == null) return;
            if (army.squads == null) army.squads = new List<CampaignSquadEntry>();

            int ratioIdx = 0;
            int ratioCount = survivingRatios != null ? Math.Min(survivingRatios.Count, maxMappedSquads) : 0;

            for (int i = 0; i < army.squads.Count && ratioIdx < ratioCount; i++)
            {
                CampaignSquadEntry entry = army.squads[i];
                if (entry == null || entry.loadout == null || entry.hpRatio <= 0.01f) continue;

                entry.hpRatio = Clamp01(survivingRatios[ratioIdx++]);
            }

            // Remove permanently destroyed regiments (<10% surviving strength)
            for (int i = army.squads.Count - 1; i >= 0; i--)
            {
                CampaignSquadEntry entry = army.squads[i];
                if (entry == null || entry.loadout == null || entry.hpRatio < DestroyedThreshold)
                {
                    army.squads.RemoveAt(i);
                }
            }

            // Defeated AI shatter rule: never leave a 1-unit critically wounded zombie standing on the map
            if (!isPlayer && !won)
            {
                if (army.squads.Count == 1 && army.squads[0].hpRatio <= 0.15f)
                {
                    army.squads.Clear();
                }
                else if (army.squads.Count <= 1)
                {
                    float remainingSquadPower = ComputeSquadOnlyCombatPower(army);
                    if (army.squads.Count == 0 || remainingSquadPower < 120f)
                    {
                        army.squads.Clear();
                    }
                }
            }

            // Update commander HP (recover to >= 0.25f on retreat or commander survival guard)
            float cmdHp = Clamp01(survivingCommanderHpRatio);
            if (retreated || isPlayer || cmdHp <= DestroyedThreshold)
            {
                cmdHp = Math.Max(0.25f, cmdHp);
            }
            army.commanderHpRatio = cmdHp;

            if (army.commander == null)
            {
                army.commander = EquipmentDatabase.CreateDefaultLoadout(UnitType.Commander, "Lord's Guard");
            }

            // Anti-soft-lock guarantee: ONLY for the player so defeated AI never conjures a 1-unit zombie
            if (isPlayer && army.squads.Count == 0 && army.commanderHpRatio > 0.02f)
            {
                var levy = new CampaignSquadEntry
                {
                    loadout = MakeLoadout("Battered Levy", UnitType.Infantry, WeaponType.ArmingSword, ArmorType.Light, SecondaryType.HeaterShield),
                    hpRatio = 0.25f,
                    originFiefId = army.currentFiefId,
                    originKingdomId = lord != null ? lord.kingdomId : -1
                };
                army.squads.Add(levy);
                if (state != null)
                {
                    RegimentEngine.AssignNewRegiment(state, world, lord, levy, army.currentFiefId, lord != null ? lord.kingdomId : -1);
                }
            }

            // Update morale
            int moraleDelta = won ? 12 : (retreated ? -10 : -18);
            army.morale = ClampInt(army.morale + moraleDelta, 25, 100);
        }

        private static float ComputeSquadOnlyCombatPower(CampaignArmyState army)
        {
            if (army == null || army.squads == null || army.squads.Count == 0) return 0f;
            float power = 0f;
            for (int i = 0; i < army.squads.Count; i++)
            {
                CampaignSquadEntry entry = army.squads[i];
                if (entry == null || entry.loadout == null || entry.hpRatio <= 0.01f) continue;
                ComputedSquadStats st = EquipmentDatabase.ComputeStats(entry.loadout);
                float sqScore = (st.goldCost * 0.85f) + (st.maxHP * 0.55f) + (st.baseStrength * 3.0f) + (st.armor * 0.6f);
                power += sqScore * Clamp(entry.hpRatio, 0.05f, 1f);
            }
            return power;
        }

        private static string HandleDefeatedLordPostBattle(
            CampaignState state,
            CongiaWorldBlueprint world,
            LordState loser,
            LordState winner,
            int battleFiefId,
            float battleX,
            float battleY)
        {
            if (state == null || loser == null || loser.army == null) return string.Empty;

            CampaignArmyState army = loser.army;
            army.ClearMovementOrder();
            army.isInSiege = false;
            army.isAtSea = false;

            float refX = battleX;
            float refY = battleY;
            if (winner != null && winner.army != null && (Math.Abs(winner.army.worldX) > 0.001f || Math.Abs(winner.army.worldY) > 0.001f))
            {
                refX = winner.army.worldX;
                refY = winner.army.worldY;
            }

            bool isShatteredAi = !loser.isPlayer && army.GetActiveSquadCount() <= 0;
            if (isShatteredAi)
            {
                int destId = RelocateShatteredLordToHomeFief(state, world, loser, battleFiefId, refX, refY, minSafeDist: 12.0f);
                army.battleImmunityDays = Math.Max(army.battleImmunityDays, 12.0f);
                army.rebuildDaysRemaining = Math.Max(army.rebuildDaysRemaining, 14.0f);
                army.ClearMovementOrder();

                CongiaFiefDef destDef = (world != null && destId > 0) ? world.GetFief(destId) : null;
                string destName = destDef != null ? destDef.DisplayName : "their seat";
                return $"{loser.name}'s warhost was shattered and fell back to {destName} to reform!";
            }

            RetreatArmyToNearestFriendlyFief(state, world, loser, battleFiefId, refX, refY, minSeparationDist: 8.0f, fallbackPushDist: 6.0f);
            army.battleImmunityDays = Math.Max(army.battleImmunityDays, 5.0f);
            army.ClearMovementOrder();
            return $"{loser.name} retreated from the field.";
        }

        private static int RelocateShatteredLordToHomeFief(
            CampaignState state,
            CongiaWorldBlueprint world,
            LordState lord,
            int excludeFiefId,
            float dangerX,
            float dangerY,
            float minSafeDist)
        {
            CampaignArmyState army = lord.army;
            int bestFiefId = -1;
            float bestScore = float.MinValue;
            KingdomState ks = state.GetKingdom(lord.kingdomId);
            int capitalId = ks != null ? ks.capitalFiefId : -1;

            // Pass 1: Look for safest home/capital/friendly fief strictly >= minSafeDist (12u) away
            if (state.fiefs != null)
            {
                for (int i = 0; i < state.fiefs.Count; i++)
                {
                    FiefState cand = state.fiefs[i];
                    if (cand == null || cand.fiefId == excludeFiefId) continue;
                    if (cand.EffectiveControllerKingdomId != lord.kingdomId) continue;
                    if (cand.siege != null && cand.siege.active) continue;

                    CongiaFiefDef def = world != null ? world.GetFief(cand.fiefId) : null;
                    float dist = ComputeDist(def, dangerX, dangerY, 50f);
                    if (dist < minSafeDist) continue;

                    float score = 0f;
                    if (cand.ownerLordId == lord.id) score += 200f;
                    if (cand.fiefId == capitalId) score += 160f;
                    score += (int)cand.tier * 25f;
                    score += Math.Min(60f, dist);

                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestFiefId = cand.fiefId;
                    }
                }
            }

            // Pass 2: If no friendly fief is >= 12u away, pick the farthest friendly fief from danger
            if (bestFiefId < 0 && state.fiefs != null)
            {
                float farthest = -1f;
                for (int i = 0; i < state.fiefs.Count; i++)
                {
                    FiefState cand = state.fiefs[i];
                    if (cand == null || cand.EffectiveControllerKingdomId != lord.kingdomId) continue;
                    CongiaFiefDef def = world != null ? world.GetFief(cand.fiefId) : null;
                    float dist = ComputeDist(def, dangerX, dangerY, 0f);
                    if (dist > farthest)
                    {
                        farthest = dist;
                        bestFiefId = cand.fiefId;
                    }
                }
            }

            if (bestFiefId < 0 && capitalId > 0) bestFiefId = capitalId;

            if (bestFiefId > 0)
            {
                army.currentFiefId = bestFiefId;
                CongiaFiefDef destDef = world != null ? world.GetFief(bestFiefId) : null;
                if (destDef != null)
                {
                    army.worldX = destDef.worldX;
                    army.worldY = destDef.worldY;
                }
            }

            EnsureMinimumSeparationFromDanger(world, army, dangerX, dangerY, minSafeDist);
            return bestFiefId;
        }

        private static float ComputeGarrisonSurvivalAverage(CampaignBattleContext ctx, CampaignBattleResult result)
        {
            List<float> defRatios = ctx.playerIsAttacker
                ? result.survivingEnemySquadHpRatios
                : result.survivingPlayerSquadHpRatios;

            if (defRatios == null || defRatios.Count == 0) return 0.50f;

            int startIdx = (ctx.playerIsAttacker && ctx.enemyDefenderLordSquadCount > 0 && ctx.enemyDefenderLordSquadCount < defRatios.Count)
                ? ctx.enemyDefenderLordSquadCount
                : 0;

            float sum = 0f;
            int n = 0;
            for (int i = startIdx; i < defRatios.Count; i++)
            {
                sum += Clamp01(defRatios[i]);
                n++;
            }
            return n > 0 ? sum / n : 0.50f;
        }

        private static void ClearSiegeState(FiefState fief)
        {
            if (fief == null || fief.siege == null) return;
            fief.siege.active = false;
            fief.siege.besiegingArmyLordId = -1;
            fief.siege.besiegingKingdomId = -1;
            fief.siege.daysBesieged = 0;
            fief.siege.siegeProgress = 0f;
        }

        private static WarState FindActiveWar(CampaignState state, int kingdomA, int kingdomB)
        {
            if (state == null || state.wars == null) return null;
            for (int i = 0; i < state.wars.Count; i++)
            {
                WarState w = state.wars[i];
                if (w != null && w.isActive && w.AreOpponents(kingdomA, kingdomB))
                    return w;
            }
            return null;
        }

        private static ClanChallengeEvent FindMatchingClanChallenge(CampaignState state, CampaignBattleContext ctx)
        {
            if (state == null || state.clanChallenges == null) return null;

            // Prefer exact match on challenger + target + fief
            for (int i = 0; i < state.clanChallenges.Count; i++)
            {
                ClanChallengeEvent ch = state.clanChallenges[i];
                if (ch == null || ch.resolved) continue;
                if (ch.disputedFiefId == ctx.fiefId &&
                    ch.challengerLordId == ctx.attackerLordId &&
                    ch.targetLordId == ctx.defenderLordId)
                {
                    return ch;
                }
            }

            // Fallback: any unresolved challenge on this fief or involving both lords
            for (int i = 0; i < state.clanChallenges.Count; i++)
            {
                ClanChallengeEvent ch = state.clanChallenges[i];
                if (ch == null || ch.resolved) continue;
                if (ch.disputedFiefId == ctx.fiefId ||
                    (ch.challengerLordId == ctx.attackerLordId && ch.targetLordId == ctx.defenderLordId))
                {
                    return ch;
                }
            }

            return null;
        }

        private static void RetreatArmyToNearestFriendlyFief(
            CampaignState state,
            CongiaWorldBlueprint world,
            LordState lord,
            int excludeFiefId,
            float dangerX,
            float dangerY,
            float minSeparationDist = 8.0f,
            float fallbackPushDist = 6.0f)
        {
            if (state == null || lord == null || lord.army == null) return;

            CampaignArmyState army = lord.army;
            army.ClearMovementOrder();
            army.isInSiege = false;
            army.isAtSea = false;

            float originX = Math.Abs(dangerX) > 0.001f || Math.Abs(dangerY) > 0.001f ? dangerX : army.worldX;
            float originY = Math.Abs(dangerX) > 0.001f || Math.Abs(dangerY) > 0.001f ? dangerY : army.worldY;
            if (world != null && excludeFiefId > 0 && Math.Abs(originX) < 0.001f && Math.Abs(originY) < 0.001f)
            {
                CongiaFiefDef ex = world.GetFief(excludeFiefId);
                if (ex != null)
                {
                    originX = ex.worldX;
                    originY = ex.worldY;
                }
            }

            // Pass 1: Nearest friendly unbesieged fief strictly >= minSeparationDist (8u) away from danger
            int bestFiefId = -1;
            float bestScore = float.MaxValue;

            if (state.fiefs != null)
            {
                for (int i = 0; i < state.fiefs.Count; i++)
                {
                    FiefState cand = state.fiefs[i];
                    if (cand == null || cand.fiefId == excludeFiefId) continue;
                    if (cand.EffectiveControllerKingdomId != lord.kingdomId) continue;
                    if (cand.siege != null && cand.siege.active) continue;

                    CongiaFiefDef def = world != null ? world.GetFief(cand.fiefId) : null;
                    float dist = ComputeDist(def, originX, originY, 50f);
                    if (dist < minSeparationDist) continue;

                    // Slight preference for own demesne fiefs
                    float score = cand.ownerLordId == lord.id ? dist * 0.85f : dist;
                    if (score < bestScore)
                    {
                        bestScore = score;
                        bestFiefId = cand.fiefId;
                    }
                }
            }

            // Pass 2: If no friendly fief exists >= minSeparationDist away, pick the farthest friendly fief
            if (bestFiefId < 0 && state.fiefs != null)
            {
                float farthest = -1f;
                for (int i = 0; i < state.fiefs.Count; i++)
                {
                    FiefState cand = state.fiefs[i];
                    if (cand == null || cand.fiefId == excludeFiefId) continue;
                    if (cand.EffectiveControllerKingdomId != lord.kingdomId) continue;

                    CongiaFiefDef def = world != null ? world.GetFief(cand.fiefId) : null;
                    float dist = ComputeDist(def, originX, originY, 0f);
                    if (dist > farthest)
                    {
                        farthest = dist;
                        bestFiefId = cand.fiefId;
                    }
                }
            }

            // Fallback: kingdom capital even if under siege or excluded
            if (bestFiefId < 0)
            {
                KingdomState ks = state.GetKingdom(lord.kingdomId);
                if (ks != null && ks.capitalFiefId > 0 && ks.capitalFiefId != excludeFiefId)
                    bestFiefId = ks.capitalFiefId;
            }

            // Final fallback: any fief owned by this lord
            if (bestFiefId < 0)
            {
                List<FiefState> owned = state.GetFiefsOwnedByLord(lord.id);
                for (int i = 0; i < owned.Count; i++)
                {
                    if (owned[i].fiefId != excludeFiefId)
                    {
                        bestFiefId = owned[i].fiefId;
                        break;
                    }
                }
                if (bestFiefId < 0 && owned.Count > 0)
                    bestFiefId = owned[0].fiefId;
            }

            if (bestFiefId > 0)
            {
                army.currentFiefId = bestFiefId;
                CongiaFiefDef destDef = world != null ? world.GetFief(bestFiefId) : null;
                if (destDef != null)
                {
                    army.worldX = destDef.worldX;
                    army.worldY = destDef.worldY;
                }
            }

            EnsureMinimumSeparationFromDanger(world, army, originX, originY, fallbackPushDist);
        }

        private static float ComputeDist(CongiaFiefDef def, float x, float y, float fallback)
        {
            if (def == null) return fallback;
            float dx = def.worldX - x;
            float dy = def.worldY - y;
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }

        private static void EnsureMinimumSeparationFromDanger(
            CongiaWorldBlueprint world,
            CampaignArmyState army,
            float dangerX,
            float dangerY,
            float minDist)
        {
            if (army == null || minDist <= 0f) return;
            if (Math.Abs(dangerX) < 0.001f && Math.Abs(dangerY) < 0.001f) return;

            float dx = army.worldX - dangerX;
            float dy = army.worldY - dangerY;
            float dist = (float)Math.Sqrt(dx * dx + dy * dy);
            if (dist >= minDist) return;

            float dirX, dirY;
            if (dist > 0.01f)
            {
                dirX = dx / dist;
                dirY = dy / dist;
            }
            else
            {
                // Push toward map center so army never gets shoved off the border
                float mapCx = world != null ? world.worldWidth * 0.5f : 100f;
                float mapCy = world != null ? world.worldHeight * 0.5f : 50.4f;
                float toCx = mapCx - dangerX;
                float toCy = mapCy - dangerY;
                float cLen = (float)Math.Sqrt(toCx * toCx + toCy * toCy);
                if (cLen > 0.01f) { dirX = toCx / cLen; dirY = toCy / cLen; }
                else { dirX = 1f; dirY = 0f; }
            }

            float maxW = world != null && world.worldWidth > 10f ? world.worldWidth - 2f : 198f;
            float maxH = world != null && world.worldHeight > 10f ? world.worldHeight - 2f : 98.8f;
            army.worldX = Clamp(dangerX + dirX * minDist, 2f, maxW);
            army.worldY = Clamp(dangerY + dirY * minDist, 2f, maxH);
        }

        private static void RefreshLordRank(CampaignState state, LordState lord)
        {
            if (state == null || lord == null) return;
            int fiefCount = state.GetFiefsOwnedByLord(lord.id).Count;
            lord.rank = BuildingDatabase.GetRankForFiefCount(fiefCount, lord.isRuler);
        }

        private static int CountSurviving(List<float> ratios)
        {
            if (ratios == null) return 0;
            int count = 0;
            for (int i = 0; i < ratios.Count; i++)
            {
                if (ratios[i] > DestroyedThreshold) count++;
            }
            return count;
        }

        private static SquadLoadout MakeLoadout(string name, UnitType unitType, WeaponType weapon, ArmorType armor, SecondaryType secondary)
        {
            var loadout = new SquadLoadout
            {
                squadName = name,
                unitType = unitType,
                weapon = weapon,
                armor = armor,
                secondary = secondary
            };
            EquipmentDatabase.SanitizeLoadout(loadout);
            return loadout;
        }

        private static float Clamp(float v, float min, float max)
        {
            if (v < min) return min;
            if (v > max) return max;
            return v;
        }

        private static float Clamp01(float v) => Clamp(v, 0f, 1f);

        private static void ApplyCompanionOutcomes(
            CampaignState state,
            CampaignBattleContext ctx,
            CampaignBattleResult result)
        {
            if (state?.dynasty == null || ctx?.playerCompanions == null || ctx.playerCompanions.Count == 0)
                return;

            var outcomeByChar = new Dictionary<int, CampaignCompanionOutcome>();
            if (result?.companionOutcomes != null)
            {
                for (int i = 0; i < result.companionOutcomes.Count; i++)
                {
                    CampaignCompanionOutcome o = result.companionOutcomes[i];
                    if (o != null && o.charId > 0) outcomeByChar[o.charId] = o;
                }
            }

            float xpMult = result != null && result.isLiveBattle ? 1.6f : 1.0f;
            float baseRenown = result != null && result.playerWon ? 10f : 4f;

            for (int i = 0; i < ctx.playerCompanions.Count; i++)
            {
                CampaignCompanionUnit cu = ctx.playerCompanions[i];
                if (cu == null || cu.charId <= 0) continue;
                DynastyCharacter c = state.dynasty.GetCharacter(cu.charId);
                if (c == null || !c.isAlive) continue;

                outcomeByChar.TryGetValue(cu.charId, out CampaignCompanionOutcome o);
                if (o != null && o.captured)
                {
                    c.isWounded = true;
                    c.woundedUntilDay = state.totalDays + 30;
                    continue;
                }
                bool died = o != null && (o.diedInBattle || o.survivingHpRatio <= 0.001f);
                if (died)
                {
                    c.isWarCompanion = false;
                    LifecycleAndSuccessionEngine.KillCharacter(state, c, $"fell in battle at {ctx.battleTitle}", null);
                    continue;
                }

                float renownGain = (float)Math.Round(baseRenown * xpMult, 1);
                c.renown += renownGain;
                c.AddAttributeXp(TrainingTrack.Martial, 38f * xpMult);
                c.AddAttributeXp(TrainingTrack.Valor, 42f * xpMult);
                if (o != null && o.survivingHpRatio < 0.35f)
                {
                    c.isWounded = true;
                    c.woundedUntilDay = state.totalDays + 45;
                }

                state.dynasty.AddDrama(state, "War", 1,
                    $"{c.firstName} fought at {ctx.battleTitle} (+{renownGain:0.#} Renown).",
                    o != null && o.survivingHpRatio < 0.35f
                        ? "Wounded in the fighting and recovering."
                        : "Gained battlefield Martial and Valor experience.",
                    c.charId, -1, c.originHouseLordId);
            }
        }

        private static int ClampInt(int v, int min, int max)
        {
            if (v < min) return min;
            if (v > max) return max;
            return v;
        }
    }
}
