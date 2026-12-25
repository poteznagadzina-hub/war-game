using System;
using System.Collections.Generic;
using System.Text;

namespace WarGame.Campaign
{
    public static partial class CampaignBattleBridge
    {
        public static CampaignBattleResult AutoResolve(
            CampaignBattleContext ctx,
            SkillTreeStore skills,
            Random rng)
        {
            if (ctx == null)
                throw new ArgumentNullException(nameof(ctx));

            if (rng == null)
                rng = new Random(ctx.mapSeed != 0 ? ctx.mapSeed : 1337);

            float playerRawPower = ComputePresetCombatPower(
                ctx.playerPreset, ctx.playerSquadHpRatios, ctx.playerSquadOriginBonuses, ctx.playerSquadRegiments,
                ctx.playerCommanderHpRatio, ctx.terrainConfig, ctx.kind);
            float enemyRawPower = ComputePresetCombatPower(
                ctx.enemyPreset, ctx.enemySquadHpRatios, ctx.enemySquadOriginBonuses, ctx.enemySquadRegiments,
                ctx.enemyCommanderHpRatio, ctx.terrainConfig, ctx.kind);

            float skillBonusPct = ComputeSkillPowerBonusPct(skills);
            float fortBonus = Clamp(ctx.defenderFortificationBonus, 0f, MaxFortificationBonus);

            float pMartial = ctx.playerMartialPowerMult > 0.1f ? ctx.playerMartialPowerMult : 1f;
            float eMartial = ctx.enemyMartialPowerMult > 0.1f ? ctx.enemyMartialPowerMult : 1f;
            float playerEffPower = playerRawPower * (1f + skillBonusPct + ctx.playerValorCommanderBonusPct) * pMartial;
            float enemyEffPower = enemyRawPower * (1f + ctx.enemyValorCommanderBonusPct) * eMartial;

            if (ctx.playerIsAttacker)
                enemyEffPower *= (1f + fortBonus);
            else
                playerEffPower *= (1f + fortBonus);

            // Deterministic tactical variance (+/- 10%)
            float tacticalRoll = 0.90f + (float)rng.NextDouble() * 0.20f;
            float ratio = (playerEffPower * tacticalRoll) / Math.Max(1f, enemyEffPower);
            bool playerWon = ratio >= 1.0f;
            float dominance = playerWon ? ratio : (1f / Math.Max(0.08f, ratio));

            // Winner suffers lighter losses when dominant; loser suffers heavy casualties
            float winnerLossRate = Clamp(0.50f / (float)Math.Pow(dominance, 0.85), 0.06f, 0.56f);
            float loserLossRate = Clamp(0.56f + (dominance - 1f) * 0.22f, 0.56f, 0.95f);

            float playerLossRate = playerWon ? winnerLossRate : loserLossRate;
            float enemyLossRate = playerWon ? loserLossRate : winnerLossRate;

            List<float> survivingPlayer = SimulateSquadSurvivals(
                ctx.playerPreset, ctx.playerSquadHpRatios, playerLossRate, guaranteeOneSurvivor: playerWon, rng);
            List<float> survivingEnemy = SimulateSquadSurvivals(
                ctx.enemyPreset, ctx.enemySquadHpRatios, enemyLossRate, guaranteeOneSurvivor: false, rng);

            float playerCmdSurv = Clamp(
                ctx.playerCommanderHpRatio * (1f - playerLossRate * 0.52f * (0.85f + (float)rng.NextDouble() * 0.30f)),
                playerWon ? 0.35f : 0.15f,
                1f);
            float enemyCmdSurv = Clamp(
                ctx.enemyCommanderHpRatio * (1f - enemyLossRate * 0.52f * (0.85f + (float)rng.NextDouble() * 0.30f)),
                !playerWon ? 0.35f : 0.10f,
                1f);

            int pTotal = ctx.playerPreset != null && ctx.playerPreset.squads != null ? ctx.playerPreset.squads.Count : 0;
            int eTotal = ctx.enemyPreset != null && ctx.enemyPreset.squads != null ? ctx.enemyPreset.squads.Count : 0;
            float durationSec = Clamp(85f + (pTotal + eTotal) * 15f / Math.Max(0.75f, (float)Math.Sqrt(dominance)), 55f, 420f);
            int spAwarded = playerWon ? SkillTreeStore.PointsPerVictory : SkillTreeStore.PointsPerDefeat;

            ComputeRewards(
                ctx, playerWon, retreated: false, survivingPlayer, survivingEnemy,
                out int lootGold, out float renown, out float influence, out float merit, out float warscoreDelta);

            int pSurvCount = CountSurviving(survivingPlayer);
            int eSurvCount = CountSurviving(survivingEnemy);
            var playerPerfs = BuildAutoResolvePerformances(ctx.playerSquadRegiments, survivingPlayer, Math.Max(0, eTotal - eSurvCount), playerWon, dominance);
            var enemyPerfs = BuildAutoResolvePerformances(ctx.enemySquadRegiments, survivingEnemy, Math.Max(0, pTotal - pSurvCount), !playerWon, dominance);

            var sb = new StringBuilder();
            sb.Append(playerWon ? "Victory" : "Defeat");
            sb.Append(" at ");
            sb.Append(string.IsNullOrEmpty(ctx.battleTitle) ? "the field" : ctx.battleTitle);
            sb.Append("! Power: ");
            sb.Append((int)Math.Round(playerEffPower));
            sb.Append(" vs ");
            sb.Append((int)Math.Round(enemyEffPower));
            if (fortBonus > 0.005f || skillBonusPct > 0.005f)
            {
                sb.Append(" (");
                bool anyTag = false;
                if (skillBonusPct > 0.005f)
                {
                    sb.Append($"+{(int)Math.Round(skillBonusPct * 100f)}% Skills");
                    anyTag = true;
                }
                if (fortBonus > 0.005f)
                {
                    if (anyTag) sb.Append(", ");
                    sb.Append($"+{(int)Math.Round(fortBonus * 100f)}% Fortifications");
                }
                sb.Append(")");
            }
            sb.Append($". Squads intact: {pSurvCount}/{pTotal} vs {eSurvCount}/{eTotal}.");
            if (playerWon)
            {
                sb.Append($" Spoils: +{lootGold} uncia, +{renown:0.#} Renown, +{influence:0.#} Influence.");
            }
            else
            {
                sb.Append($" Recovered +{renown:0.#} Renown from hard-fought experience.");
            }

            // Simulate War Companion survival for auto-resolve
            var autoCompanions = new List<CampaignCompanionOutcome>();
            if (ctx.playerCompanions != null)
            {
                for (int i = 0; i < ctx.playerCompanions.Count; i++)
                {
                    CampaignCompanionUnit cu = ctx.playerCompanions[i];
                    if (cu == null) continue;
                    float hp = Clamp(1f - playerLossRate * (0.55f + (float)rng.NextDouble() * 0.45f), 0.12f, 1f);
                    autoCompanions.Add(new CampaignCompanionOutcome
                    {
                        charId = cu.charId,
                        survivingHpRatio = (float)Math.Round(hp, 3),
                        diedInBattle = false
                    });
                }
            }

            return new CampaignBattleResult
            {
                encounterId = ctx.encounterId,
                playerWon = playerWon,
                retreated = false,
                isLiveBattle = false,
                battleDurationSec = (float)Math.Round(durationSec, 1),
                skillPointsAwarded = spAwarded,
                survivingPlayerSquadHpRatios = survivingPlayer,
                survivingPlayerCommanderHpRatio = (float)Math.Round(playerCmdSurv, 3),
                survivingEnemySquadHpRatios = survivingEnemy,
                survivingEnemyCommanderHpRatio = (float)Math.Round(enemyCmdSurv, 3),
                playerSquadPerformances = playerPerfs,
                enemySquadPerformances = enemyPerfs,
                regimentSummary = new RegimentBattleSummary(),
                companionOutcomes = autoCompanions,
                lootGold = lootGold,
                renownGained = renown,
                influenceGained = influence,
                meritGained = merit,
                warscoreDelta = warscoreDelta,
                summaryText = sb.ToString()
            };
        }

        private static List<SquadBattlePerformance> BuildAutoResolvePerformances(
            List<SquadRegimentSnapshot> regs,
            List<float> surviving,
            int enemyDestroyed,
            bool sideWon,
            float dominance)
        {
            var list = new List<SquadBattlePerformance>();
            if (regs == null || regs.Count == 0) return list;

            int activeCount = Math.Max(1, CountSurviving(surviving));
            int remainingKills = enemyDestroyed;
            float baseDmg = sideWon ? Clamp(45f * dominance, 30f, 140f) : 25f;

            for (int i = 0; i < regs.Count; i++)
            {
                SquadRegimentSnapshot r = regs[i];
                if (r == null || !r.IsValid) continue;
                float endHp = (surviving != null && i < surviving.Count) ? surviving[i] : 0f;
                int kills = 0;
                if (endHp >= RegimentEngine.CadreSurvivalThreshold && remainingKills > 0)
                {
                    kills = Math.Max(sideWon && dominance >= 1.45f ? 1 : 0, remainingKills / activeCount);
                    if (kills > remainingKills) kills = remainingKills;
                    remainingKills -= kills;
                }
                list.Add(new SquadBattlePerformance
                {
                    regimentId = r.regimentId,
                    kills = kills,
                    damageDealt = endHp >= RegimentEngine.CadreSurvivalThreshold ? baseDmg : baseDmg * 0.4f
                });
            }
            return list;
        }

        /// <summary>
        /// Helper used by BattleManager.CompleteCampaignBattleAndReturn() to package live
        /// tactical survivors with the exact same reward & summary math as AutoResolve.
        /// </summary>
        public static CampaignBattleResult BuildLiveBattleResult(
            CampaignBattleContext ctx,
            bool playerWon,
            bool retreated,
            float battleDurationSec,
            int skillPointsAwarded,
            List<float> survivingPlayerSquadHpRatios,
            float survivingPlayerCommanderHpRatio,
            List<float> survivingEnemySquadHpRatios,
            float survivingEnemyCommanderHpRatio,
            List<CampaignCompanionOutcome> companionOutcomes = null,
            List<TacticalNobleCaptureTelemetry> nobleTelemetry = null,
            List<SquadBattlePerformance> playerSquadPerformances = null,
            List<SquadBattlePerformance> enemySquadPerformances = null)
        {
            if (ctx == null)
                throw new ArgumentNullException(nameof(ctx));

            List<float> pRatios = survivingPlayerSquadHpRatios ?? new List<float>();
            List<float> eRatios = survivingEnemySquadHpRatios ?? new List<float>();

            ComputeRewards(
                ctx, playerWon, retreated, pRatios, eRatios,
                out int lootGold, out float renown, out float influence, out float merit, out float warscoreDelta);

            int pSurv = CountSurviving(pRatios);
            int eSurv = CountSurviving(eRatios);
            string outcomeLabel = playerWon ? "Victory" : (retreated ? "Tactical Retreat" : "Defeat");
            string title = string.IsNullOrEmpty(ctx.battleTitle) ? "the field" : ctx.battleTitle;

            string summary = playerWon
                ? $"{outcomeLabel} at {title}! Squads intact: {pSurv}/{pRatios.Count} vs {eSurv}/{eRatios.Count}. Spoils: +{lootGold} uncia, +{renown:0.#} Renown, +{influence:0.#} Influence."
                : $"{outcomeLabel} at {title}. Squads intact: {pSurv}/{pRatios.Count} vs {eSurv}/{eRatios.Count}.";

            return new CampaignBattleResult
            {
                encounterId = ctx.encounterId,
                playerWon = playerWon,
                retreated = retreated,
                isLiveBattle = true,
                battleDurationSec = Math.Max(0f, battleDurationSec),
                skillPointsAwarded = skillPointsAwarded,
                survivingPlayerSquadHpRatios = pRatios,
                survivingPlayerCommanderHpRatio = Clamp01(survivingPlayerCommanderHpRatio),
                survivingEnemySquadHpRatios = eRatios,
                survivingEnemyCommanderHpRatio = Clamp01(survivingEnemyCommanderHpRatio),
                playerSquadPerformances = playerSquadPerformances ?? new List<SquadBattlePerformance>(),
                enemySquadPerformances = enemySquadPerformances ?? new List<SquadBattlePerformance>(),
                regimentSummary = new RegimentBattleSummary(),
                companionOutcomes = companionOutcomes ?? new List<CampaignCompanionOutcome>(),
                nobleTelemetry = nobleTelemetry ?? new List<TacticalNobleCaptureTelemetry>(),
                lootGold = lootGold,
                renownGained = renown,
                influenceGained = influence,
                meritGained = merit,
                warscoreDelta = warscoreDelta,
                summaryText = summary
            };
        }

        /// <summary>
        /// Applies a CampaignBattleResult back onto CampaignState:
        /// updates squad casualties (anti-soft-lock guaranteed), awards gold/renown/influence/merit,
        /// updates active WarState, resolves SiegeAssault occupation/breakage, retreats losers,
        /// resolves ClanDuel challenges, clears active encounter, and writes a chronicle entry.
        /// </summary>
        public static void ApplyBattleOutcome(
            CampaignState state,
            CongiaWorldBlueprint world,
            CampaignBattleContext ctx,
            CampaignBattleResult result)
        {
            if (state == null || ctx == null || result == null) return;

            if (TryGetActiveRogueEncounter(state, ctx.encounterId, out RogueWorldState rogues, out RoguePendingEncounter rEnc))
            {
                ApplyRogueBattleOutcome(state, world, ctx, result, rogues, rEnc);
                return;
            }

            LordState attacker = state.GetLord(ctx.attackerLordId);
            LordState defender = ctx.defenderLordId >= 0 ? state.GetLord(ctx.defenderLordId) : null;
            LordState playerLord = state.GetPlayerLord();
            if (playerLord == null)
                playerLord = ctx.playerIsAttacker ? attacker : defender;

            LordState enemyLord = ctx.playerIsAttacker ? defender : attacker;
            FiefState fief = state.GetFief(ctx.fiefId);
            CongiaFiefDef fiefDef = world != null ? world.GetFief(ctx.fiefId) : null;
            string fiefName = fiefDef != null ? fiefDef.DisplayName : (fief != null ? $"Fief {fief.fiefId}" : "the field");

            bool attackerWon = ctx.playerIsAttacker ? result.playerWon : !result.playerWon;
            LordState winnerLord = attackerWon ? attacker : defender;
            LordState loserLord = attackerWon ? defender : attacker;

            // 0a. Non-lethal First-Blood Rival Suitor Duel: no warhost casualties, regiment loss, fief transfer, or captures
            if (ctx.isNonLethalFirstBloodDuel)
            {
                CourtshipEngine.ResolveFirstBloodDuelOutcome(state, ctx, result);
                if (playerLord != null && result.playerWon)
                    playerLord.renown += Math.Max(4f, result.renownGained * 0.5f);
                state.hasActiveEncounter = false;
                if (state.activeEncounter != null)
                    state.activeEncounter.resolved = true;
                state.AddLog("Duel", result.summaryText ?? "First-Blood Rival Duel concluded.", ctx.fiefId);
                return;
            }

            // 0b. Process persistent Regiment XP, Battle Honors, Traits, Fallen Memorial & Enemy Elite Kill Renown BEFORE pruning squads
            if (result.regimentSummary == null) result.regimentSummary = new RegimentBattleSummary();
            string resolvedBattleTitle = string.IsNullOrEmpty(ctx.battleTitle) ? $"Battle of {fiefName}" : ctx.battleTitle;

            int enemyLordLimit = (ctx.kind == EncounterKind.SiegeAssault && ctx.playerIsAttacker && ctx.enemyDefenderLordSquadCount > 0)
                ? ctx.enemyDefenderLordSquadCount
                : int.MaxValue;

            int enemySquadCount = ctx.enemyPreset?.squads != null ? ctx.enemyPreset.squads.Count : 0;
            CampaignStatsTracker.RecordBattleOutcome(state, result.playerWon);

            if (playerLord != null && playerLord.army != null)
            {
                CollectPreBattleActiveSquads(playerLord.army, EquipmentDatabase.MaxCombatSquads,
                    out List<CampaignSquadEntry> pEntries, out List<float> pStartHp);
                RegimentEngine.ProcessBattleSideOutcomes(
                    state, world, playerLord, pEntries, pStartHp, result.survivingPlayerSquadHpRatios,
                    result.playerSquadPerformances, result.playerWon, result.isLiveBattle,
                    ctx.kind, resolvedBattleTitle, fiefName, ctx.terrainConfig,
                    isPlayerSide: true, awardEnemyEliteKillToPlayer: false, summary: result.regimentSummary,
                    contextKind: ctx.contextKind, enemySquadCount: enemySquadCount);
            }

            if (enemyLord != null && enemyLord.army != null)
            {
                int eCap = Math.Min(EquipmentDatabase.MaxCombatSquads, enemyLordLimit);
                CollectPreBattleActiveSquads(enemyLord.army, eCap,
                    out List<CampaignSquadEntry> eEntries, out List<float> eStartHp);
                RegimentEngine.ProcessBattleSideOutcomes(
                    state, world, enemyLord, eEntries, eStartHp, result.survivingEnemySquadHpRatios,
                    result.enemySquadPerformances, !result.playerWon, result.isLiveBattle,
                    ctx.kind, resolvedBattleTitle, fiefName, ctx.terrainConfig,
                    isPlayerSide: false, awardEnemyEliteKillToPlayer: true, summary: result.regimentSummary,
                    contextKind: ctx.contextKind, enemySquadCount: ctx.playerPreset?.squads?.Count ?? 0);
            }

            if (result.regimentSummary.enemyGuardRenownBonus > 0.01f && playerLord != null)
            {
                float valorMult = ctx.playerValorRenownMult > 0.1f ? ctx.playerValorRenownMult : 1f;
                float scaledBonus = (float)Math.Round(result.regimentSummary.enemyGuardRenownBonus * valorMult, 1);
                result.regimentSummary.enemyGuardRenownBonus = scaledBonus;
                result.renownGained = (float)Math.Round(result.renownGained + scaledBonus, 1);
            }

            // 1. Apply squad HP ratios & casualties to player and enemy armies
            if (playerLord != null && playerLord.army != null)
            {
                ApplyArmyCasualties(
                    playerLord.army,
                    result.survivingPlayerSquadHpRatios,
                    result.survivingPlayerCommanderHpRatio,
                    maxMappedSquads: int.MaxValue,
                    isPlayer: true,
                    retreated: result.retreated,
                    won: result.playerWon,
                    state: state,
                    world: world,
                    lord: playerLord);
            }

            if (enemyLord != null && enemyLord.army != null)
            {
                ApplyArmyCasualties(
                    enemyLord.army,
                    result.survivingEnemySquadHpRatios,
                    result.survivingEnemyCommanderHpRatio,
                    maxMappedSquads: enemyLordLimit,
                    isPlayer: false,
                    retreated: !result.playerWon && result.retreated,
                    won: !result.playerWon,
                    state: state,
                    world: world,
                    lord: enemyLord);
            }

            // 2. Award gold, renown, influence, and imperial merit
            if (result.playerWon)
            {
                if (playerLord != null)
                {
                    playerLord.gold += Math.Max(0, result.lootGold);
                    playerLord.renown += Math.Max(0f, result.renownGained);
                    playerLord.influence += Math.Max(0f, result.influenceGained);
                    playerLord.imperialMerit += Math.Max(0f, result.meritGained);
                }
                if (enemyLord != null)
                {
                    enemyLord.renown += 1.5f;
                    enemyLord.influence += 0.5f;
                    enemyLord.imperialMerit += 1.0f;
                }
            }
            else
            {
                if (playerLord != null)
                {
                    playerLord.renown += Math.Max(1.0f, result.renownGained);
                    playerLord.influence += Math.Max(0.5f, result.influenceGained);
                    playerLord.imperialMerit += Math.Max(0.5f, result.meritGained);
                }
                if (enemyLord != null)
                {
                    enemyLord.gold += Math.Max(80, result.lootGold > 0 ? result.lootGold : 140);
                    enemyLord.renown += 9f;
                    enemyLord.influence += 5f;
                    enemyLord.imperialMerit += 7f;
                }
            }

            ApplyCompanionOutcomes(state, ctx, result);

            // 3. Update active WarState (battlesWon + warscore + contribution)
            int attackerKingdomId = attacker != null ? attacker.kingdomId : -1;
            int defenderKingdomId = defender != null
                ? defender.kingdomId
                : (fief != null ? fief.EffectiveControllerKingdomId : -1);

            WarState activeWar = null;
            if (ctx.kind != EncounterKind.ClanDuel && attackerKingdomId > 0 && defenderKingdomId > 0 && attackerKingdomId != defenderKingdomId)
            {
                activeWar = FindActiveWar(state, attackerKingdomId, defenderKingdomId);
                if (activeWar != null)
                {
                    int winnerKingdomId = attackerWon ? attackerKingdomId : defenderKingdomId;
                    float wsMag = Math.Abs(result.warscoreDelta);
                    if (wsMag < 0.5f) wsMag = ctx.kind == EncounterKind.SiegeAssault ? 9f : 6f;

                    if (activeWar.IsAttacker(winnerKingdomId))
                    {
                        activeWar.attackerBattlesWon++;
                        activeWar.warscore = Clamp(activeWar.warscore + wsMag, -100f, 100f);
                    }
                    else if (activeWar.IsDefender(winnerKingdomId))
                    {
                        activeWar.defenderBattlesWon++;
                        activeWar.warscore = Clamp(activeWar.warscore - wsMag, -100f, 100f);
                    }

                    if (winnerLord != null)
                    {
                        activeWar.AddContribution(winnerLord.id, ctx.kind == EncounterKind.SiegeAssault ? 35f : 20f);
                    }
                }
            }

            // 4. Post-battle winner disengage grace & encounter-kind specific resolution
            float refBattleX = ctx.hasBattleWorldPos
                ? ctx.battleWorldX
                : (winnerLord != null && winnerLord.army != null && (Math.Abs(winnerLord.army.worldX) > 0.001f || Math.Abs(winnerLord.army.worldY) > 0.001f)
                    ? winnerLord.army.worldX
                    : (fiefDef != null ? fiefDef.worldX : 0f));
            float refBattleY = ctx.hasBattleWorldPos
                ? ctx.battleWorldY
                : (winnerLord != null && winnerLord.army != null && (Math.Abs(winnerLord.army.worldX) > 0.001f || Math.Abs(winnerLord.army.worldY) > 0.001f)
                    ? winnerLord.army.worldY
                    : (fiefDef != null ? fiefDef.worldY : 0f));

            if (winnerLord != null && winnerLord.army != null)
            {
                if (winnerLord.army.pursuitTargetLordId >= 0)
                {
                    winnerLord.army.ClearMovementOrder();
                }
                else
                {
                    winnerLord.army.pursuitTargetLordId = -1;
                }
                winnerLord.army.battleImmunityDays = Math.Max(winnerLord.army.battleImmunityDays, 3.0f);
            }

            string extraLog = string.Empty;

            if (ctx.kind == EncounterKind.SiegeAssault && fief != null)
            {
                if (attackerWon)
                {
                    ClearSiegeState(fief);
                    if (attacker != null)
                    {
                        if (attacker.army != null) attacker.army.isInSiege = false;

                        if (fief.ownerKingdomId == attacker.kingdomId)
                        {
                            // Liberated friendly fief from enemy occupation
                            fief.occupierKingdomId = -1;
                            fief.occupierLordId = -1;
                            extraLog = $"{fiefName} was liberated for the realm!";
                        }
                        else
                        {
                            fief.occupierKingdomId = attacker.kingdomId;
                            fief.occupierLordId = attacker.id;
                            extraLog = $"{fiefName} fell and is now occupied by {attacker.houseName}!";
                        }

                        fief.AddWarContribution(attacker.id, 45f);
                        activeWar?.AddContribution(attacker.id, 25f);
                    }

                    // Deplete fief garrison sharply on fall
                    fief.garrisonStrength = Math.Max(0, Math.Min(15, fief.garrisonStrength / 8));
                    fief.loyalty = Clamp(fief.loyalty - 8f, 10f, 100f);

                    if (defender != null)
                    {
                        string defNote = HandleDefeatedLordPostBattle(state, world, defender, attacker, ctx.fiefId, refBattleX, refBattleY);
                        if (!string.IsNullOrEmpty(defNote))
                            extraLog = string.IsNullOrEmpty(extraLog) ? defNote : $"{extraLog} {defNote}";
                    }
                    if (attacker != null)
                    {
                        List<CapturedNobleOutcome> siegeCaps = RollSiegeFallCaptures(state, fief, attacker, fiefName, null);
                        if (siegeCaps.Count > 0)
                        {
                            if (result.capturedNobles == null) result.capturedNobles = new List<CapturedNobleOutcome>();
                            result.capturedNobles.AddRange(siegeCaps);
                            extraLog += $" Captured {siegeCaps.Count} resident noble(s)!";
                        }
                    }
                }
                else
                {
                    // Defender held the walls — break siege and retreat/shatter attacker
                    ClearSiegeState(fief);

                    // Deplete garrison proportionally to defender losses (keeping at least 20%)
                    float survAvg = ComputeGarrisonSurvivalAverage(ctx, result);
                    int survivingGar = (int)Math.Round(fief.garrisonStrength * Clamp(survAvg, 0.20f, 1.0f));
                    fief.garrisonStrength = Math.Max(Math.Min(fief.garrisonStrength, 25), survivingGar);

                    extraLog = $"The siege of {fiefName} was broken!";
                    if (attacker != null)
                    {
                        if (attacker.army != null) attacker.army.isInSiege = false;
                        string attNote = HandleDefeatedLordPostBattle(state, world, attacker, defender, ctx.fiefId, refBattleX, refBattleY);
                        if (!string.IsNullOrEmpty(attNote))
                            extraLog = $"{extraLog} {attNote}";
                    }
                }
            }
            else if (ctx.kind == EncounterKind.FieldBattle)
            {
                if (loserLord != null)
                {
                    if (fief != null && fief.siege != null && fief.siege.active && fief.siege.besiegingArmyLordId == loserLord.id)
                    {
                        ClearSiegeState(fief);
                    }
                    extraLog = HandleDefeatedLordPostBattle(state, world, loserLord, winnerLord, ctx.fiefId, refBattleX, refBattleY);
                }
            }
            else if (ctx.kind == EncounterKind.ClanDuel)
            {
                ClanChallengeEvent challenge = FindMatchingClanChallenge(state, ctx);
                int disputedId = (challenge != null && challenge.disputedFiefId > 0) ? challenge.disputedFiefId : ctx.fiefId;
                FiefState disputedFief = state.GetFief(disputedId) ?? fief;
                CongiaFiefDef disputedDef = world != null ? world.GetFief(disputedId) : fiefDef;
                string disputedName = disputedDef != null ? disputedDef.DisplayName : fiefName;

                if (attackerWon && attacker != null)
                {
                    if (disputedFief != null)
                    {
                        disputedFief.ownerLordId = attacker.id;
                        disputedFief.ownerKingdomId = attacker.kingdomId;
                        disputedFief.occupierKingdomId = -1;
                        disputedFief.occupierLordId = -1;
                    }

                    RefreshLordRank(state, attacker);
                    if (defender != null)
                    {
                        RefreshLordRank(state, defender);
                        HandleDefeatedLordPostBattle(state, world, defender, attacker, disputedId, refBattleX, refBattleY);
                    }

                    extraLog = $"{attacker.name} claimed {disputedName} by right of Clan Duel!";
                    if (challenge != null)
                    {
                        challenge.resolved = true;
                        challenge.summary = extraLog;
                    }
                }
                else
                {
                    if (defender != null)
                    {
                        defender.renown += 12f;
                    }
                    if (attacker != null)
                    {
                        HandleDefeatedLordPostBattle(state, world, attacker, defender, disputedId, refBattleX, refBattleY);
                    }

                    string defName = defender != null ? defender.name : "The defender";
                    extraLog = $"{defName} retained {disputedName} and earned +12 Renown in the Clan Duel!";
                    if (challenge != null)
                    {
                        challenge.resolved = true;
                        challenge.summary = extraLog;
                    }
                }
            }

            // 5. Evaluate Battlefield Capture (strict live Kriegsspiel or auto-resolve cavalry roll)
            string battleName = string.IsNullOrEmpty(ctx.battleTitle) ? $"Battle of {fiefName}" : ctx.battleTitle;
            var battleCaps = ApplyBattleCaptures(state, world, ctx, result, winnerLord, loserLord, battleName, null);
            if (battleCaps != null && battleCaps.Count > 0)
            {
                extraLog += $" Captured: {string.Join(", ", battleCaps.ConvertAll(c => c.name))}.";
            }

            // 5b. Recruited deserters gain discipline XP & heavy battle losses can spawn new War Deserters
            if (result.playerWon)
                RogueBandEngine.AwardCombatXpToDeserters(state, 60f);
            int pLostSq = Math.Max(0, (result.survivingPlayerSquadHpRatios?.Count ?? 0) - CountSurviving(result.survivingPlayerSquadHpRatios));
            int eLostSq = Math.Max(0, (result.survivingEnemySquadHpRatios?.Count ?? 0) - CountSurviving(result.survivingEnemySquadHpRatios));
            if (pLostSq + eLostSq >= 2)
                RogueBandEngine.TrySpawnPostBattleDeserters(state, world, ctx.fiefId, activeWar, pLostSq + eLostSq, null);

            // 6. Clear active encounter and record chronicle entry
            state.hasActiveEncounter = false;
            if (state.activeEncounter != null)
            {
                state.activeEncounter.resolved = true;
            }

            string pOutcome = result.playerWon ? "Victory" : (result.retreated ? "Retreat" : "Defeat");
            string spoilsNote = result.playerWon
                ? $" (+{result.lootGold} uncia, +{result.renownGained:0.#} Renown)"
                : string.Empty;
            string logText = string.IsNullOrEmpty(extraLog)
                ? $"{pOutcome} at {battleName}{spoilsNote}."
                : $"{pOutcome} at {battleName}{spoilsNote}. {extraLog}";

            state.AddLog("Battle", logText, ctx.fiefId);
        }

    }
}
