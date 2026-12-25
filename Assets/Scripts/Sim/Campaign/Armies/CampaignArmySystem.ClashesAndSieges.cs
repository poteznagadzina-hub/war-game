using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    public static partial class CampaignArmySystem
    {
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

            // Snapshot pre-battle regiments for AI veterancy, honors, and Fallen Memorial
            var winPreEntries = SnapshotSquadEntries(winner.army);
            var winStartHp = SnapshotSquadHp(winPreEntries);
            var losePreEntries = SnapshotSquadEntries(loser.army);
            var loseStartHp = SnapshotSquadHp(losePreEntries);
            for (int w = 0; w < winPreEntries.Count; w++) RegimentEngine.EnsureRegiment(state, world, winner, winPreEntries[w]);
            for (int l = 0; l < losePreEntries.Count; l++) RegimentEngine.EnsureRegiment(state, world, loser, losePreEntries[l]);

            var winEndHp = ApplyAiArmyCasualties(winner.army, winnerDmgBase, false, rng, winPreEntries);
            var loseEndHp = ApplyAiArmyCasualties(loser.army, loserDmgBase, true, rng, losePreEntries);

            CongiaFiefDef clashFiefDef = world != null ? world.GetFief(battleFiefId) : null;
            string clashPlace = clashFiefDef != null ? clashFiefDef.DisplayName : "the frontier";
            string clashTitle = $"Battle of {clashPlace}";
            MapGenerationConfig clashTerrain = CampaignBattleBridge.BuildTerrainConfig(clashFiefDef);

            RegimentEngine.ProcessBattleSideOutcomes(
                state, world, winner, winPreEntries, winStartHp, winEndHp, null,
                sideWon: true, isLiveBattle: false, EncounterKind.FieldBattle, clashTitle, clashPlace,
                clashTerrain, isPlayerSide: false, awardEnemyEliteKillToPlayer: false, summary: null);
            RegimentEngine.ProcessBattleSideOutcomes(
                state, world, loser, losePreEntries, loseStartHp, loseEndHp, null,
                sideWon: false, isLiveBattle: false, EncounterKind.FieldBattle, clashTitle, clashPlace,
                clashTerrain, isPlayerSide: false, awardEnemyEliteKillToPlayer: false, summary: null);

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

            bool loserShattered = loser.army.GetActiveSquadCount() <= 0;
            if (loserShattered)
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

            if (state.dynasty != null && !CaptivitySystem.IsLordImprisoned(state, loser.id))
            {
                float cavRatio = GetArmyCavalryRatio(winner.army);
                float defeatMargin = ClampFloat(1f - ratio, 0f, 1f);
                float capChance = CampaignBattleBridge.ComputeAutoResolveCaptureChance(defeatMargin, cavRatio, loserShattered);
                DynastyCharacter loserHead = state.dynasty.GetHouseHead(loser.id);
                if (loserHead != null && rng.NextDouble() <= capChance)
                {
                    CongiaFiefDef cDef = world.GetFief(battleFiefId);
                    CaptivitySystem.CaptureNoble(state, loserHead.charId, winner.id,
                        cDef != null ? cDef.DisplayName : "the frontier",
                        PrisonerCustodyMode.Dungeon, isHostageWard: false, -1, -1, out _, out _);
                }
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

        private static List<CampaignSquadEntry> SnapshotSquadEntries(CampaignArmyState army)
        {
            var list = new List<CampaignSquadEntry>();
            if (army?.squads == null) return list;
            for (int i = 0; i < army.squads.Count; i++)
            {
                CampaignSquadEntry sq = army.squads[i];
                if (sq != null && sq.loadout != null && sq.hpRatio > 0.01f)
                    list.Add(sq);
            }
            return list;
        }

        private static List<float> SnapshotSquadHp(List<CampaignSquadEntry> entries)
        {
            var list = new List<float>(entries.Count);
            for (int i = 0; i < entries.Count; i++)
                list.Add(entries[i].hpRatio);
            return list;
        }

        private static List<float> ApplyAiArmyCasualties(
            CampaignArmyState army,
            float baseDamage,
            bool isLoser,
            Random rng,
            List<CampaignSquadEntry> preEntries = null)
        {
            var endHpMap = new Dictionary<CampaignSquadEntry, float>();
            if (army == null) return new List<float>();

            float cmdDmg = baseDamage * (0.45f + (float)rng.NextDouble() * 0.30f);
            army.commanderHpRatio = ClampFloat(army.commanderHpRatio - cmdDmg, 0.20f, 1f);

            if (army.squads != null && army.squads.Count > 0)
            {
                for (int i = army.squads.Count - 1; i >= 0; i--)
                {
                    CampaignSquadEntry sq = army.squads[i];
                    if (sq == null || sq.loadout == null) continue;

                    float variance = 0.70f + (float)rng.NextDouble() * 0.60f;
                    sq.hpRatio -= baseDamage * variance;

                    if (sq.hpRatio < RegimentEngine.CadreSurvivalThreshold)
                    {
                        if (!isLoser && army.squads.Count == 1)
                        {
                            sq.hpRatio = 0.25f;
                            endHpMap[sq] = sq.hpRatio;
                        }
                        else
                        {
                            endHpMap[sq] = 0f;
                            army.squads.RemoveAt(i);
                        }
                    }
                    else
                    {
                        endHpMap[sq] = ClampFloat(sq.hpRatio, 0f, 1f);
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
                        for (int i = 0; i < army.squads.Count; i++)
                        {
                            if (army.squads[i] != null) endHpMap[army.squads[i]] = 0f;
                        }
                        army.squads.Clear();
                    }
                }
            }

            if (preEntries == null) return new List<float>();
            var endRatios = new List<float>(preEntries.Count);
            for (int i = 0; i < preEntries.Count; i++)
            {
                endRatios.Add(endHpMap.TryGetValue(preEntries[i], out float hp) ? hp : 0f);
            }
            return endRatios;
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

                UniversityBonusSummary besiegerUni = UniversityPatronageEngine.GetHouseBonuses(state, besieger.id);
                float strengthRatio = ClampFloat(attackerStrength / Math.Max(120f, garrisonDefense * 2.8f), 0.35f, 3.2f);
                float sabotageMult = CampaignIntelEngine.GetSiegeSabotageMultiplier(state, fief.fiefId);
                float totalSiegeMult = besiegerUni.siegeProgressMult * sabotageMult;
                float dailyProgress = ClampFloat(((6.8f * strengthRatio) / fortResistance) * totalSiegeMult, 2.0f, 28.0f);
                float wallDrain = ClampFloat(((5.2f * strengthRatio) / (1.0f + fortLevel * 0.55f)) * totalSiegeMult, 1.5f, 22.0f);

                fief.siege.daysBesieged++;
                fief.siege.siegeProgress = Math.Min(100f, fief.siege.siegeProgress + dailyProgress);
                fief.siege.wallIntegrity = Math.Max(0f, fief.siege.wallIntegrity - wallDrain);

                int garrisonAttrition = Math.Max(1, (int)Math.Round(fief.garrisonStrength * 0.028f));
                fief.garrisonStrength = Math.Max(0, fief.garrisonStrength - garrisonAttrition);
                fief.prosperity = Math.Max(5f, fief.prosperity - 0.15f);

                if (fief.garrisonStrength > 30 && besieger.army.squads != null)
                {
                    float attr = (LordHasStrategicCategory(state, world, besieger, StrategicGoodCategory.Supply)
                        ? 0.0025f
                        : 0.0040f) * besiegerUni.siegeSupplyAttritionMult;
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

            var siegePreEntries = SnapshotSquadEntries(besieger.army);
            var siegeHp = SnapshotSquadHp(siegePreEntries);
            for (int i = 0; i < siegePreEntries.Count; i++)
                RegimentEngine.EnsureRegiment(state, world, besieger, siegePreEntries[i]);
            RegimentEngine.ProcessBattleSideOutcomes(
                state, world, besieger, siegePreEntries, siegeHp, siegeHp, null,
                sideWon: true, isLiveBattle: false, EncounterKind.SiegeAssault,
                $"Siege of {fiefName}", fiefName, CampaignBattleBridge.BuildTerrainConfig(def),
                isPlayerSide: besieger.isPlayer, awardEnemyEliteKillToPlayer: false, summary: null);

            int enemyKingdomId = isLiberation ? fief.occupierKingdomId : fief.ownerKingdomId;
            float pts = GetSiegeContributionPoints(fief.tier);
            WorldShockEngine.ApplyDevastation(state, fief.fiefId, isLiberation ? 0.08f : 0.18f);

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

            CampaignBattleBridge.RollSiegeFallCaptures(state, fief, besieger, fiefName, null);

            onFiefOccupied?.Invoke(fief.fiefId, besieger.kingdomId, besieger.id);
        }

    }
}
