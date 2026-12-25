using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    public static partial class CampaignBattleBridge
    {
        public static bool TryGetActiveRogueEncounter(CampaignState state, int encounterId, out RogueWorldState rogues, out RoguePendingEncounter rEnc)
        {
            rogues = null;
            rEnc = null;
            if (state == null || !RogueStateRegistry.TryGet(state, out rogues) || rogues?.activeEncounter == null)
                return false;
            if (rogues.activeEncounter.encounterId != encounterId)
                return false;
            rEnc = rogues.activeEncounter;
            return true;
        }

        private static CampaignBattleContext BuildRogueBattleContext(
            CampaignState state,
            CongiaWorldBlueprint world,
            PendingEncounter encounter,
            CongiaTerrainGrid terrain,
            RogueWorldState rogues,
            RoguePendingEncounter rEnc)
        {
            LordState player = state.GetPlayerLord();
            CongiaFiefDef fDef = world != null ? world.GetFief(rEnc.fiefId) : null;
            float bx = rEnc.battleWorldX;
            float by = rEnc.battleWorldY;

            MapGenerationConfig terrainCfg = terrain != null
                ? BuildLocalTerrainConfig(terrain, world, bx, by, rEnc.fiefId, rEnc.isHideoutAssault)
                : BuildTerrainConfig(fDef);

            int coordHash = unchecked(
                (int)Math.Round(bx * 100f) ^
                ((int)Math.Round(by * 100f) * 397) ^
                (rEnc.encounterId * 4999) ^
                (state.seed * 73856093));
            int mapSeed = (coordHash & 0x7FFFFFFF) % 8999999 + 100000;

            string title;
            ArmyPreset enemyPreset = new ArmyPreset
            {
                id = rEnc.isHideoutAssault ? $"hideout_{rEnc.hideoutId}" : $"rogue_{rEnc.bandId}",
                isBuiltIn = false,
                squads = new List<SquadLoadout>()
            };
            var enemyRatios = new List<float>();
            var enemyOrigins = new List<SquadOriginBonuses>();
            float fortBonus = 0f;
            float enemyCmdHp = 1f;

            if (rEnc.isHideoutAssault)
            {
                RogueHideoutState h = rogues.GetHideout(rEnc.hideoutId);
                string hName = h != null ? h.name : "Bandit Hideout";
                title = $"Hideout Assault: {hName}";
                fortBonus = Clamp(0.08f + (h != null ? h.tier * 0.04f : 0.04f), 0f, MaxFortificationBonus);
                enemyPreset.presetName = $"{hName} Raiders";
                enemyPreset.commander = h?.commander != null
                    ? h.commander.Clone()
                    : MakeLoadout("Hideout Chieftain", UnitType.Commander, WeaponType.ArmingSword, ArmorType.Light, SecondaryType.FootGuard);
                enemyCmdHp = h != null ? Clamp(h.commanderHpRatio, 0.2f, 1f) : 1f;

                if (h?.garrisonSquads != null)
                {
                    for (int i = 0; i < h.garrisonSquads.Count; i++)
                    {
                        CampaignSquadEntry sq = h.garrisonSquads[i];
                        if (sq?.loadout == null) continue;
                        SquadLoadout clone = sq.loadout.Clone();
                        EquipmentDatabase.SanitizeLoadout(clone);
                        enemyPreset.squads.Add(clone);
                        enemyRatios.Add(Clamp(sq.hpRatio, 0.1f, 1f));
                        enemyOrigins.Add(default);
                    }
                }
                if (terrainCfg.forestDensity < 0.30f) terrainCfg.forestDensity = 0.38f;
            }
            else
            {
                RogueBandState b = rogues.GetBand(rEnc.bandId);
                string bName = b != null ? b.name : "Outlaw Band";
                string prefix = rEnc.kind == RogueBandKind.WarDeserters ? "Skirmish vs Deserters"
                    : (rEnc.kind == RogueBandKind.Smugglers ? "Smuggler Intercept" : "Bandit Skirmish");
                title = $"{prefix}: {bName}";
                enemyPreset.presetName = bName;
                enemyPreset.commander = b?.commander != null
                    ? b.commander.Clone()
                    : MakeLoadout("Outlaw Leader", UnitType.Commander, WeaponType.ArmingSword, ArmorType.Light, SecondaryType.FootGuard);
                enemyCmdHp = b != null ? Clamp(b.commanderHpRatio, 0.2f, 1f) : 1f;

                if (b?.squads != null)
                {
                    for (int i = 0; i < b.squads.Count && enemyPreset.squads.Count < EquipmentDatabase.MaxCombatSquads; i++)
                    {
                        CampaignSquadEntry sq = b.squads[i];
                        if (sq?.loadout == null) continue;
                        SquadLoadout clone = sq.loadout.Clone();
                        EquipmentDatabase.SanitizeLoadout(clone);
                        enemyPreset.squads.Add(clone);
                        enemyRatios.Add(Clamp(sq.hpRatio, 0.1f, 1f));
                        enemyOrigins.Add(default);
                    }
                }
            }

            if (enemyPreset.squads.Count == 0)
            {
                enemyPreset.squads.Add(MakeLoadout("Outlaw Skirmishers", UnitType.Infantry, WeaponType.ArmingSword, ArmorType.Light, SecondaryType.Buckler));
                enemyRatios.Add(0.8f);
                enemyOrigins.Add(default);
            }

            EquipmentDatabase.SanitizeLoadout(enemyPreset.commander);

            BattleContextKind rogueContext = rEnc.kind == RogueBandKind.WarDeserters
                ? BattleContextKind.DeserterSkirmish
                : (rEnc.kind == RogueBandKind.Smugglers ? BattleContextKind.SmugglerIntercept : BattleContextKind.BanditSkirmish);
            var ctx = new CampaignBattleContext
            {
                encounterId = encounter.encounterId,
                kind = EncounterKind.FieldBattle,
                contextKind = rogueContext,
                fiefId = rEnc.fiefId,
                battleTitle = title,
                attackerLordId = player != null ? player.id : -1,
                defenderLordId = -1,
                playerIsAttacker = true,
                terrainConfig = terrainCfg,
                mapSeed = mapSeed,
                defenderFortificationBonus = fortBonus,
                battleWorldX = bx,
                battleWorldY = by,
                hasBattleWorldPos = true,
                enemyPreset = enemyPreset,
                enemySquadHpRatios = enemyRatios,
                enemySquadOriginBonuses = enemyOrigins,
                enemyCommanderHpRatio = enemyCmdHp,
                enemyDefenderLordSquadCount = enemyPreset.squads.Count
            };

            BuildPresetFromLord(
                state,
                world,
                player,
                "Player Warhost",
                out ctx.playerPreset,
                out ctx.playerSquadHpRatios,
                out ctx.playerSquadOriginBonuses,
                out ctx.playerSquadRegiments,
                out ctx.playerCommanderHpRatio,
                out ctx.playerCourierSpeedBonusPct);

            HouseCouncilBonuses pCouncil = player != null ? HouseCouncilAndManorEngine.ComputeCouncilBonuses(state, player.id) : HouseCouncilBonuses.Identity;
            ctx.playerMartialPowerMult = CharacterSystem.GetMartialPowerMultiplier(player) * pCouncil.warhostCombatPowerMult;
            ctx.playerValorRenownMult = CharacterSystem.GetValorRenownMultiplier(player) * pCouncil.battleRenownMult;
            ctx.playerValorCommanderBonusPct = CharacterSystem.GetValorCommanderBonusPct(player) + pCouncil.commanderCombatBonus;
            ctx.playerCompanions = CollectPlayerCompanions(state, player);
            ctx.playerCommanderCharId = (state?.dynasty != null && player != null)
                ? (state.dynasty.GetHouseHead(player.id)?.charId ?? -1)
                : -1;

            return ctx;
        }

        private static void ApplyRogueBattleOutcome(
            CampaignState state,
            CongiaWorldBlueprint world,
            CampaignBattleContext ctx,
            CampaignBattleResult result,
            RogueWorldState rogues,
            RoguePendingEncounter rEnc)
        {
            LordState player = state.GetPlayerLord();
            int enemySquadCount = ctx?.enemyPreset?.squads != null ? ctx.enemyPreset.squads.Count : 0;
            if (player?.army != null)
            {
                if (result.regimentSummary == null) result.regimentSummary = new RegimentBattleSummary();
                CollectPreBattleActiveSquads(player.army, EquipmentDatabase.MaxCombatSquads,
                    out List<CampaignSquadEntry> rEntries, out List<float> rStartHp);
                RegimentEngine.ProcessBattleSideOutcomes(
                    state, world, player, rEntries, rStartHp, result.survivingPlayerSquadHpRatios,
                    result.playerSquadPerformances, result.playerWon, result.isLiveBattle,
                    ctx.kind, ctx.battleTitle, string.Empty, ctx.terrainConfig,
                    isPlayerSide: true, awardEnemyEliteKillToPlayer: false, summary: result.regimentSummary,
                    contextKind: ctx.contextKind, enemySquadCount: enemySquadCount);

                ApplyArmyCasualties(
                    player.army,
                    result.survivingPlayerSquadHpRatios,
                    result.survivingPlayerCommanderHpRatio,
                    maxMappedSquads: int.MaxValue,
                    isPlayer: true,
                    retreated: result.retreated,
                    won: result.playerWon);
            }

            RogueBandState band = rEnc.bandId > 0 ? rogues.GetBand(rEnc.bandId) : null;
            RogueHideoutState hide = rEnc.hideoutId > 0 ? rogues.GetHideout(rEnc.hideoutId) : null;

            var summary = new RoguePostBattleSummary
            {
                encounterId = rEnc.encounterId,
                bandId = rEnc.bandId,
                hideoutId = rEnc.hideoutId,
                isHideoutAssault = rEnc.isHideoutAssault,
                rogueKind = rEnc.kind
            };

            string extraLog;
            if (result.playerWon)
            {
                int tier = rEnc.isHideoutAssault ? (hide != null ? hide.tier : 1) : (band != null ? band.tierLevel : 0);
                float xpMult = band != null ? Math.Max(1f, band.xpRewardMult) : (rEnc.isHideoutAssault ? 1.4f : 1f);
                int baseLoot = (int)Math.Round(rEnc.isHideoutAssault ? (hide != null ? hide.unciaLoot : 150f) : (band != null ? band.unciaLoot : 50f));
                float supplyRaw = rEnc.isHideoutAssault ? (hide != null ? hide.supplyLoot : 30f) : (band != null ? band.supplyLoot : 12f);
                List<RogueCargoItem> srcCargo = rEnc.isHideoutAssault ? hide?.cargo : band?.cargo;

                if (player != null)
                {
                    player.gold += Math.Max(baseLoot, result.lootGold);
                    float renownGain = Math.Max(2f, result.renownGained * xpMult);
                    player.renown += renownGain;
                    player.influence += Math.Max(0f, result.influenceGained);
                    player.imperialMerit += Math.Max(0f, result.meritGained);
                    result.lootGold = Math.Max(baseLoot, result.lootGold);
                    result.renownGained = renownGain;

                    if (player.army != null && supplyRaw > 0f)
                    {
                        float maxSup = Math.Max(player.army.maxSupplies, LogisticsSystem.ComputeMaxSupplies(player.army));
                        player.army.maxSupplies = maxSup;
                        float before = player.army.supplies;
                        player.army.supplies = Math.Min(maxSup, player.army.supplies + supplyRaw);
                        summary.supplyLootGained = player.army.supplies - before;
                    }
                }

                // Transfer stolen / smuggled trade good cargo straight into player army cargo (Smuggler loot flagged Contraband)
                RogueEconomyBridge.TransferCargoToPlayer(state, srcCargo, summary.recoveredCargo, markContraband: rEnc.kind == RogueBandKind.Smugglers);

                // Clear deserter morale penalty progress on victory
                RogueBandEngine.AwardCombatXpToDeserters(state, 55f * xpMult);

                // Automatic territorial reward (no fief bounty UI)
                string territoryNote = DiplomacyTradeSystem.ApplyRogueClearTerritoryReward(
                    state, world, rEnc.fiefId, rEnc.kind, rEnc.isHideoutAssault, tier, arrestedSmugglers: false,
                    out summary.territoryLordId, out summary.territoryKingdomId, out summary.territoryLordName,
                    out summary.territoryRewardUncia, out summary.territoryRelationGain, out summary.territoryRenownGain);
                CampaignStatsTracker.RecordBanditBounty(state, summary.territoryRewardUncia + result.lootGold, clearedBand: true);

                if (rEnc.isHideoutAssault && hide != null)
                {
                    hide.isCleared = true;
                    rogues.totalHideoutsCleared++;
                }
                else if (band != null)
                {
                    band.status = RogueBandStatus.Defeated;
                    rogues.totalBandsCleared++;
                    if (band.sourceHideoutId > 0)
                    {
                        RogueHideoutState parent = rogues.GetHideout(band.sourceHideoutId);
                        if (parent != null && parent.activeBandCount > 0) parent.activeBandCount--;
                    }

                    // Build optional Press-Gang / Hire Survivors offer for defeated War Deserters
                    if (band.kind == RogueBandKind.WarDeserters)
                    {
                        summary.deserterOffer = BuildDeserterRecruitOffer(band, result.survivingEnemySquadHpRatios);
                    }
                }

                extraLog = territoryNote;
                if (summary.supplyLootGained > 0.1f)
                    extraLog += $" +{summary.supplyLootGained:0.#} supplies.";
                if (summary.recoveredCargo.Count > 0)
                    extraLog += $" Recovered {summary.recoveredCargo.Count} cargo lot(s).";
            }
            else
            {
                if (band != null)
                {
                    band.status = RogueBandStatus.Active;
                    band.disengageImmunityDays = 4.0f;
                    band.lastActivityDay = state.totalDays;
                }
                if (hide != null)
                {
                    hide.disengageImmunityDays = 4.0f;
                    hide.lastActivityDay = state.totalDays;
                }
                if (player != null)
                {
                    player.renown += Math.Max(0.5f, result.renownGained * 0.5f);
                    RetreatArmyToNearestFriendlyFief(state, world, player, rEnc.fiefId, rEnc.battleWorldX, rEnc.battleWorldY, 6.0f, 5.0f);
                }
                extraLog = "The outlaws held their ground and your warhost fell back.";
            }

            rogues.lastSummary = summary;
            rogues.activeEncounter = null;
            state.hasActiveEncounter = false;
            if (state.activeEncounter != null) state.activeEncounter.resolved = true;

            ApplyCompanionOutcomes(state, ctx, result);
            string logCat = rEnc.kind == RogueBandKind.Smugglers ? "Smuggler" : "Bandit";
            state.AddLog(logCat, $"{(result.playerWon ? "Victory" : "Repulsed")} in {ctx.battleTitle}. {extraLog}", rEnc.fiefId);
        }

        public static bool ResolveSmugglerEncounterChoice(
            CampaignState state,
            CongiaWorldBlueprint world,
            SmugglerChoice choice,
            Random rng,
            out RoguePostBattleSummary summary,
            out string message)
        {
            summary = null;
            message = null;
            if (state == null || !RogueStateRegistry.TryGet(state, out RogueWorldState rogues) || rogues.activeEncounter == null)
            {
                message = "No active smuggler encounter.";
                return false;
            }

            RoguePendingEncounter rEnc = rogues.activeEncounter;
            if (rEnc.kind != RogueBandKind.Smugglers || !rEnc.awaitingSmugglerChoice)
            {
                message = "This encounter is not awaiting a smuggler parley choice.";
                return false;
            }

            RogueBandState band = rogues.GetBand(rEnc.bandId);
            LordState player = state.GetPlayerLord();
            if (player == null)
            {
                message = "Player lord not found.";
                return false;
            }

            if (choice == SmugglerChoice.AttackAndLoot)
            {
                rEnc.awaitingSmugglerChoice = false;
                message = "You drew steel and moved to seize the smugglers' cargo!";
                return true;
            }

            summary = new RoguePostBattleSummary
            {
                encounterId = rEnc.encounterId,
                bandId = rEnc.bandId,
                hideoutId = -1,
                isHideoutAssault = false,
                rogueKind = RogueBandKind.Smugglers
            };

            if (choice == SmugglerChoice.ArrestAndHandOver)
            {
                summary.smugglerArrested = true;
                string tNote = DiplomacyTradeSystem.ApplyRogueClearTerritoryReward(
                    state, world, rEnc.fiefId, RogueBandKind.Smugglers, false,
                    band != null ? band.tierLevel : 0, arrestedSmugglers: true,
                    out summary.territoryLordId, out summary.territoryKingdomId, out summary.territoryLordName,
                    out summary.territoryRewardUncia, out summary.territoryRelationGain, out summary.territoryRenownGain);

                // Ensure the displayed arrest bonus meets or exceeds preview estimate
                if (summary.territoryRewardUncia < rEnc.smugglerArrestRewardUncia)
                {
                    int topUp = rEnc.smugglerArrestRewardUncia - summary.territoryRewardUncia;
                    player.gold += topUp;
                    summary.territoryRewardUncia = rEnc.smugglerArrestRewardUncia;
                }

                if (band != null) band.status = RogueBandStatus.Arrested;
                rogues.totalBandsCleared++;
                message = $"Smugglers arrested and handed over to authorities. {tNote}";
                state.AddLog("Smuggler", message, rEnc.fiefId);
            }
            else
            {
                // Take a Bribe / Cut
                summary.smugglerBribed = true;
                int bribe = Math.Max(45, rEnc.smugglerBribeUncia);
                player.gold += bribe;
                rogues.totalBribesTaken++;
                if (band != null)
                {
                    band.bribedByPlayer = true;
                    band.status = RogueBandStatus.Bribed;
                }

                bool exposed = DiplomacyTradeSystem.ApplySmugglerBribeDiscoveryRoll(
                    state, world, rEnc.fiefId, rEnc.smugglerBribeDiscoveryChance, rng,
                    out summary.territoryLordId, out summary.territoryLordName,
                    out summary.smugglerPenaltyRelation, out summary.smugglerPenaltyRenown);

                summary.smugglerScandalTriggered = exposed;
                if (exposed)
                {
                    rogues.totalScandalsExposed++;
                    message = $"Took {bribe} uncia bribe — EXPOSED! {summary.territoryLordName} condemned you (-{summary.smugglerPenaltyRelation} rel, -{summary.smugglerPenaltyRenown:0.#} Renown).";
                }
                else
                {
                    message = $"Accepted {bribe} uncia hush money and let the smugglers slip past.";
                    state.AddLog("Smuggler", message, rEnc.fiefId);
                }
            }

            rogues.lastSummary = summary;
            rogues.activeEncounter = null;
            state.hasActiveEncounter = false;
            if (state.activeEncounter != null) state.activeEncounter.resolved = true;
            return true;
        }

        private static DeserterRecruitOffer BuildDeserterRecruitOffer(RogueBandState band, List<float> survivingEnemyRatios)
        {
            if (band?.squads == null || survivingEnemyRatios == null) return null;
            var survivors = new List<CampaignSquadEntry>();
            int totalCost = 0;

            int count = Math.Min(band.squads.Count, survivingEnemyRatios.Count);
            for (int i = 0; i < count; i++)
            {
                float hp = survivingEnemyRatios[i];
                if (hp <= 0.05f) continue;
                CampaignSquadEntry src = band.squads[i];
                if (src?.loadout == null) continue;

                SquadLoadout clone = src.loadout.Clone();
                EquipmentDatabase.SanitizeLoadout(clone);
                ComputedSquadStats st = EquipmentDatabase.ComputeStats(clone);
                totalCost += Math.Max(15, (int)Math.Round(st.goldCost * 0.35f));
                survivors.Add(new CampaignSquadEntry
                {
                    loadout = clone,
                    hpRatio = Math.Max(0.35f, Math.Min(1f, hp))
                });
            }

            if (survivors.Count == 0) return null;
            return new DeserterRecruitOffer
            {
                bandId = band.bandId,
                offeredSquads = survivors,
                hireCostUncia = totalCost,
                moralePenalty = Math.Max(6, band.moralePenaltyOnRecruit),
                xpToClearPenalty = 100f,
                claimed = false
            };
        }
    }
}
