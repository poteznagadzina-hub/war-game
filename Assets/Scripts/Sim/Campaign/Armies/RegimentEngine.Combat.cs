using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    public static partial class RegimentEngine
    {
        // ----------------------------------------------------------------
        // Campaign Regiment Merge
        // ----------------------------------------------------------------

        public static bool CanMergeRegiments(
            CampaignSquadEntry entryA,
            CampaignSquadEntry entryB,
            out string reason)
        {
            reason = null;
            if (entryA == null || entryB == null || ReferenceEquals(entryA, entryB))
            {
                reason = "Select two distinct regiments to merge.";
                return false;
            }
            if (entryA.loadout == null || entryB.loadout == null)
            {
                reason = "Invalid squad loadout.";
                return false;
            }
            if (entryA.loadout.unitType != entryB.loadout.unitType)
            {
                reason = "Only regiments of the same unit archetype can merge.";
                return false;
            }
            if (entryA.hpRatio < CadreSurvivalThreshold || entryB.hpRatio < CadreSurvivalThreshold)
            {
                reason = "Both regiments must have surviving cadres (>=10% strength).";
                return false;
            }
            if (entryA.hpRatio >= 0.99f && entryB.hpRatio >= 0.99f)
            {
                reason = "At least one regiment must be battered (<100% strength) to merge.";
                return false;
            }
            return true;
        }

        public static bool MergeRegiments(
            CampaignState state,
            CongiaWorldBlueprint world,
            LordState lord,
            int indexA,
            int indexB,
            out string reason)
        {
            reason = null;
            if (state == null || lord == null || lord.army == null || lord.army.squads == null)
            {
                reason = "Invalid warhost.";
                return false;
            }

            List<CampaignSquadEntry> squads = lord.army.squads;
            if (indexA < 0 || indexB < 0 || indexA >= squads.Count || indexB >= squads.Count || indexA == indexB)
            {
                reason = "Select two distinct regiments to merge.";
                return false;
            }

            CampaignSquadEntry entryA = squads[indexA];
            CampaignSquadEntry entryB = squads[indexB];
            if (!CanMergeRegiments(entryA, entryB, out reason))
                return false;

            RegimentRecord recA = EnsureRegiment(state, world, lord, entryA);
            RegimentRecord recB = EnsureRegiment(state, world, lord, entryB);

            float headScale = GetHeadcountScale(entryA.loadout.unitType);
            float menA = Clamp01(entryA.hpRatio) * headScale;
            float menB = Clamp01(entryB.hpRatio) * headScale;
            float totalMen = Math.Max(0.001f, menA + menB);

            float mergedXp = ((menA * recA.xp) + (menB * recB.xp)) / totalMen;
            float mergedHp = Clamp01(entryA.hpRatio + entryB.hpRatio);

            entryA.hpRatio = mergedHp;
            recA.xp = mergedXp;
            recA.rank = ComputeRank(mergedXp);
            recA.battlesFought += recB.battlesFought;
            recA.totalKills += recB.totalKills;
            recA.totalDamageDealt += recB.totalDamageDealt;
            if (recB.peakRank > recA.peakRank) recA.peakRank = recB.peakRank;
            if (recA.rank > recA.peakRank) recA.peakRank = recA.rank;

            // Union Battle Honors (deduplicated by battleTitle + year)
            if (recB.honors != null)
            {
                for (int i = 0; i < recB.honors.Count; i++)
                {
                    BattleHonorEntry h = recB.honors[i];
                    if (h != null && !HasHonor(recA, h.battleTitle, h.year))
                    {
                        recA.honors.Add(new BattleHonorEntry
                        {
                            battleTitle = h.battleTitle,
                            fiefName = h.fiefName,
                            year = h.year,
                            kind = h.kind,
                            traitUnlocked = h.traitUnlocked
                        });
                    }
                }
            }

            // Union Traits (capped at MaxTraitsPerRegiment = 3)
            if (recB.traits != null)
            {
                for (int i = 0; i < recB.traits.Count && recA.traits.Count < MaxTraitsPerRegiment; i++)
                {
                    RegimentTrait t = recB.traits[i];
                    if (t != RegimentTrait.None && !recA.traits.Contains(t))
                        recA.traits.Add(t);
                }
            }

            recB.isMerged = true;
            squads.RemoveAt(indexB);

            reason = $"Merged {recB.DisplayName} into {recA.DisplayName} ({Math.Round(mergedHp * 100f)}% HP, {recA.rank}, {recA.xp:0} XP).";
            return true;
        }

        // ----------------------------------------------------------------
        // Battle Outcome Processing (Live, Auto-Resolve & AI Clashes)
        // ----------------------------------------------------------------

        public const float RegularRankXpCap = SeasonedXpThreshold - 1f;

        public static void ProcessBattleSideOutcomes(
            CampaignState state,
            CongiaWorldBlueprint world,
            LordState lord,
            List<CampaignSquadEntry> preBattleEntries,
            List<float> preBattleStartHp,
            List<float> survivingHpRatios,
            List<SquadBattlePerformance> performances,
            bool sideWon,
            bool isLiveBattle,
            EncounterKind kind,
            string battleTitle,
            string fiefName,
            MapGenerationConfig terrain,
            bool isPlayerSide,
            bool awardEnemyEliteKillToPlayer,
            RegimentBattleSummary summary,
            BattleContextKind contextKind = BattleContextKind.FieldBattle,
            int enemySquadCount = 0)
        {
            if (state == null || preBattleEntries == null || preBattleEntries.Count == 0)
                return;

            bool isBanditOrSmuggler = contextKind == BattleContextKind.BanditSkirmish ||
                                      contextKind == BattleContextKind.SmugglerIntercept ||
                                      contextKind == BattleContextKind.RivalDuel;
            bool isSmallDeserter = contextKind == BattleContextKind.DeserterSkirmish && enemySquadCount > 0 && enemySquadCount < 6;
            bool capAtRegular = isBanditOrSmuggler || isSmallDeserter;
            bool allowHonors = contextKind == BattleContextKind.FieldBattle ||
                               contextKind == BattleContextKind.SiegeAssault ||
                               (contextKind == BattleContextKind.DeserterSkirmish && enemySquadCount >= 6);

            RegimentArchive archive = GetOrCreateArchive(state);
            int year = state.year;

            var perfByRegiment = new Dictionary<int, (int kills, float dmg)>();
            if (performances != null)
            {
                for (int i = 0; i < performances.Count; i++)
                {
                    SquadBattlePerformance p = performances[i];
                    if (p == null || p.regimentId <= 0) continue;
                    perfByRegiment.TryGetValue(p.regimentId, out var prev);
                    perfByRegiment[p.regimentId] = (prev.kills + Math.Max(0, p.kills), prev.dmg + Math.Max(0f, p.damageDealt));
                }
            }

            bool isSiege = kind == EncounterKind.SiegeAssault;
            bool isRiver = terrain != null &&
                           (terrain.riverMode != RiverMode.None || terrain.localTerrain.hasLocalRiver);
            bool isHighland = terrain != null && terrain.hillIntensity >= 0.45f;

            for (int i = 0; i < preBattleEntries.Count; i++)
            {
                CampaignSquadEntry entry = preBattleEntries[i];
                if (entry == null || entry.loadout == null) continue;

                RegimentRecord rec = EnsureRegiment(state, world, lord, entry);
                if (rec == null) continue;

                float startHp = (preBattleStartHp != null && i < preBattleStartHp.Count) ? Clamp01(preBattleStartHp[i]) : 1f;
                float endHp = (survivingHpRatios != null && i < survivingHpRatios.Count) ? Clamp01(survivingHpRatios[i]) : Clamp01(entry.hpRatio);

                perfByRegiment.TryGetValue(rec.regimentId, out var perf);

                if (endHp < CadreSurvivalThreshold)
                {
                    VeterancyRank rankAtDeath = rec.rank;
                    ArchiveFallenRegiment(archive, rec, lord, battleTitle, year);
                    if (isPlayerSide)
                        CampaignStatsTracker.RecordFallenRegiment(state, $"{rec.DisplayName} fell at {battleTitle}.");

                    if (summary != null)
                    {
                        if (isPlayerSide)
                            summary.fallen.Add(archive.fallenRegiments[archive.fallenRegiments.Count - 1]);

                        if (awardEnemyEliteKillToPlayer && !isPlayerSide &&
                            (rankAtDeath == VeterancyRank.Veteran || rankAtDeath == VeterancyRank.Guard))
                        {
                            float bonus = rankAtDeath == VeterancyRank.Guard ? EnemyGuardKillRenown : EnemyVeteranKillRenown;
                            summary.enemyGuardRenownBonus += bonus;
                            summary.destroyedEnemyEliteNames.Add($"{rec.DisplayName} ({rankAtDeath}, +{bonus:0} Renown)");
                        }
                    }
                    continue;
                }

                float hpLost = Math.Max(0f, startHp - endHp);
                float xpGain = ComputeBattleXp(sideWon, isLiveBattle, isSiege, hpLost, perf.kills, perf.dmg);
                VeterancyRank oldRank = rec.rank;

                if (capAtRegular)
                {
                    float allowedXp = Math.Max(rec.xp, RegularRankXpCap);
                    rec.xp = Math.Min(allowedXp, rec.xp + xpGain);
                }
                else
                {
                    rec.xp += xpGain;
                }
                rec.rank = ComputeRank(rec.xp);
                if (rec.rank > rec.peakRank) rec.peakRank = rec.rank;
                rec.battlesFought++;
                rec.totalKills += perf.kills;
                rec.totalDamageDealt += perf.dmg;

                if (isPlayerSide && rec.rank > oldRank)
                {
                    CampaignStatsTracker.RecordVeteranPromotion(state, $"{rec.DisplayName} promoted to {rec.rank}.");
                    if (summary != null)
                    {
                        summary.promotions.Add(new RegimentPromotionEntry
                        {
                            regimentId = rec.regimentId,
                            regimentName = rec.DisplayName,
                            oldRank = oldRank,
                            newRank = rec.rank,
                            xpGained = xpGain,
                            totalXp = rec.xp
                        });
                    }
                }

                if (allowHonors)
                {
                    TryGrantBattleHonorAndTrait(
                        rec, battleTitle, fiefName, year, kind, isSiege, isRiver, isHighland,
                        hpLost, sideWon, perf.kills, perf.dmg,
                        isPlayerSide ? summary : null);
                }
            }
        }

        public static void ArchiveFallenRegiment(
            RegimentArchive archive,
            RegimentRecord rec,
            LordState lord,
            string battleTitle,
            int year)
        {
            if (archive == null || rec == null || rec.isDestroyed) return;
            rec.isDestroyed = true;

            var honorsCopy = new List<BattleHonorEntry>();
            if (rec.honors != null)
            {
                for (int i = 0; i < rec.honors.Count; i++)
                {
                    BattleHonorEntry h = rec.honors[i];
                    if (h != null)
                        honorsCopy.Add(new BattleHonorEntry
                        {
                            battleTitle = h.battleTitle,
                            fiefName = h.fiefName,
                            year = h.year,
                            kind = h.kind,
                            traitUnlocked = h.traitUnlocked
                        });
                }
            }

            archive.fallenRegiments.Add(new FallenRegimentRecord
            {
                regimentId = rec.regimentId,
                name = rec.DisplayName,
                unitType = rec.unitType,
                ownerLordId = lord != null ? lord.id : rec.ownerLordId,
                ownerKingdomId = lord != null ? lord.kingdomId : rec.ownerKingdomId,
                originFiefName = rec.originFiefName,
                foundingYear = rec.foundingYear,
                peakRank = rec.peakRank,
                battlesFought = rec.battlesFought,
                totalKills = rec.totalKills,
                honors = honorsCopy,
                traits = rec.traits != null ? new List<RegimentTrait>(rec.traits) : new List<RegimentTrait>(),
                fellAtBattle = string.IsNullOrWhiteSpace(battleTitle) ? "the field" : battleTitle,
                fellYear = year
            });
        }

        private static float ComputeBattleXp(
            bool won,
            bool isLive,
            bool isSiege,
            float hpLost,
            int kills,
            float damageDealt)
        {
            float xp = isLive ? 35f : 30f;
            if (won) xp += isLive ? 20f : 18f;
            if (isSiege) xp += isLive ? 25f : 20f;
            if (kills > 0) xp += kills * 28f;
            if (damageDealt > 0f) xp += Math.Min(60f, damageDealt * 0.25f);
            if (hpLost >= 0.40f) xp += isLive ? 25f : 20f;
            return (float)Math.Round(xp, 1);
        }

        private static void TryGrantBattleHonorAndTrait(
            RegimentRecord rec,
            string battleTitle,
            string fiefName,
            int year,
            EncounterKind kind,
            bool isSiege,
            bool isRiver,
            bool isHighland,
            float hpLost,
            bool sideWon,
            int kills,
            float damageDealt,
            RegimentBattleSummary playerSummary)
        {
            string cleanFief = string.IsNullOrWhiteSpace(fiefName) ? "the frontier" : fiefName.Trim();
            string honorTitle = null;
            RegimentTrait candidateTrait = RegimentTrait.None;

            // Primary battle honor title reflects the defining battle context
            if (isSiege) honorTitle = $"Siege of {cleanFief}";
            else if (isRiver) honorTitle = $"Crossing of {cleanFief}";
            else if (isHighland) honorTitle = $"Heights of {cleanFief}";
            else if (hpLost >= 0.35f) honorTitle = $"Stand at {cleanFief}";
            else if (kills >= 2 || damageDealt >= 120f) honorTitle = string.IsNullOrWhiteSpace(battleTitle) ? $"Charge at {cleanFief}" : battleTitle;
            else if (rec.battlesFought >= 3) honorTitle = string.IsNullOrWhiteSpace(battleTitle) ? $"Defense of {cleanFief}" : battleTitle;
            else if (sideWon) honorTitle = string.IsNullOrWhiteSpace(battleTitle) ? $"Battle of {cleanFief}" : battleTitle;

            // Trait unlock falls through across all qualifying conditions not already owned
            if (isSiege && !rec.HasTrait(RegimentTrait.SiegeBreakers))
                candidateTrait = RegimentTrait.SiegeBreakers;
            else if (isRiver && !rec.HasTrait(RegimentTrait.RiverRats))
                candidateTrait = RegimentTrait.RiverRats;
            else if (isHighland && !rec.HasTrait(RegimentTrait.HighlandStalwarts))
                candidateTrait = RegimentTrait.HighlandStalwarts;
            else if (hpLost >= 0.35f && !rec.HasTrait(RegimentTrait.Steadfast))
                candidateTrait = RegimentTrait.Steadfast;
            else if ((kills >= 2 || damageDealt >= 120f) && !rec.HasTrait(RegimentTrait.ShockTroopers))
                candidateTrait = RegimentTrait.ShockTroopers;
            else if (rec.battlesFought >= 3 && !rec.HasTrait(RegimentTrait.FlankGuard))
                candidateTrait = RegimentTrait.FlankGuard;

            if (string.IsNullOrEmpty(honorTitle))
                return;

            RegimentTrait unlockedTrait = RegimentTrait.None;
            if (candidateTrait != RegimentTrait.None &&
                !rec.HasTrait(candidateTrait) &&
                rec.traits.Count < MaxTraitsPerRegiment)
            {
                rec.traits.Add(candidateTrait);
                unlockedTrait = candidateTrait;
            }

            if (!HasHonor(rec, honorTitle, year))
            {
                var entry = new BattleHonorEntry
                {
                    battleTitle = honorTitle,
                    fiefName = cleanFief,
                    year = year,
                    kind = kind,
                    traitUnlocked = unlockedTrait
                };
                rec.honors.Add(entry);

                if (playerSummary != null)
                {
                    playerSummary.honors.Add(new RegimentHonorCallout
                    {
                        regimentId = rec.regimentId,
                        regimentName = rec.DisplayName,
                        honorLabel = entry.DisplayLabel,
                        traitUnlocked = unlockedTrait
                    });
                }
            }
            else if (unlockedTrait != RegimentTrait.None && playerSummary != null)
            {
                playerSummary.honors.Add(new RegimentHonorCallout
                {
                    regimentId = rec.regimentId,
                    regimentName = rec.DisplayName,
                    honorLabel = $"{honorTitle}, {year}",
                    traitUnlocked = unlockedTrait
                });
            }
        }

        private static bool HasHonor(RegimentRecord rec, string title, int year)
        {
            if (rec?.honors == null) return false;
            for (int i = 0; i < rec.honors.Count; i++)
            {
                BattleHonorEntry h = rec.honors[i];
                if (h != null && h.year == year && string.Equals(h.battleTitle, title, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }
    }
}
