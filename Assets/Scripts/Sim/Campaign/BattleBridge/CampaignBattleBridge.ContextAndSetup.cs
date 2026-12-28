using System;
using System.Collections.Generic;
using System.Text;

namespace WarGame.Campaign
{
    public static partial class CampaignBattleBridge
    {
        /// Builds a scaled tactical ArmyPreset (2..8 combat squads + Castellan commander)
        /// reflecting fief garrison strength, military buildings, and kingdom culture.
        /// </summary>
        public static ArmyPreset GenerateGarrisonPreset(CongiaWorldBlueprint world, FiefState fief, KingdomState kingdom)
        {
            CongiaFiefDef fiefDef = (world != null && fief != null) ? world.GetFief(fief.fiefId) : null;
            CongiaKingdomDef kingdomDef = (world != null && kingdom != null) ? world.GetKingdom(kingdom.id) : null;

            string fiefName = fiefDef != null ? fiefDef.DisplayName : (fief != null ? $"Fief {fief.fiefId}" : "Stronghold");
            string culture = kingdomDef != null ? (kingdomDef.cultureName ?? string.Empty) : string.Empty;
            string cLower = culture.ToLowerInvariant();
            PoliticalSystemType polSys = kingdom != null ? kingdom.politicalSystem : PoliticalSystemType.FeudalMonarchy;

            bool isNomadic = polSys == PoliticalSystemType.NomadicClanMeritocracy || cLower.Contains("hetall") || cLower.Contains("nomad");
            bool isMerchant = polSys == PoliticalSystemType.MerchantRepublic;
            bool isImperial = polSys == PoliticalSystemType.ImperialBureaucracy;
            bool isNaval = cLower.Contains("angshire") || cLower.Contains("naval");

            int garrisonStrength = fief != null ? Math.Max(0, fief.garrisonStrength) : 140;
            int fortLv = fief != null ? fief.GetBuildingLevel(BuildingType.Fortifications) : 0;
            int barracksLv = fief != null ? fief.GetBuildingLevel(BuildingType.Barracks) : 0;
            int archeryLv = fief != null ? fief.GetBuildingLevel(BuildingType.ArcheryGrounds) : 0;
            int stablesLv = fief != null ? fief.GetBuildingLevel(BuildingType.Stables) : 0;

            int squadCount = ClampInt(2 + (int)Math.Floor(garrisonStrength / 95.0), 2, 8);
            if (fief != null && fief.tier == FiefTier.Capital && garrisonStrength >= 450)
                squadCount = Math.Max(squadCount, 7);

            ArmorType cmdArmor = (fortLv >= 2 || barracksLv >= 2) ? ArmorType.Heavy : ArmorType.Medium;
            SecondaryType cmdSecondary = (isNomadic && stablesLv >= 1) ? SecondaryType.Warhorse : SecondaryType.FootGuard;
            WeaponType cmdWeapon = isNomadic ? WeaponType.ArmingSword : WeaponType.ArmingSword;
            if (isNomadic && cmdSecondary == SecondaryType.Warhorse) cmdWeapon = WeaponType.Lance;

            SquadLoadout commander = MakeLoadout(
                $"Castellan of {fiefName}",
                UnitType.Commander,
                cmdWeapon,
                cmdArmor,
                cmdSecondary);

            // Quality tiers derived from Barracks & Fortifications
            ArmorType infArmor = (barracksLv >= 2 || fortLv >= 2)
                ? ArmorType.Heavy
                : ((barracksLv >= 1 || fortLv >= 1) ? ArmorType.Medium : ArmorType.Light);

            ArmorType archerArmor = (archeryLv >= 2 || fortLv >= 2) ? ArmorType.Medium : ArmorType.Light;
            ArmorType cavArmor = stablesLv >= 2 ? ArmorType.Heavy : (stablesLv >= 1 ? ArmorType.Medium : ArmorType.Light);

            // Compose a balanced garrison roster pool tailored to buildings & culture
            var pool = new List<SquadLoadout>(10);

            // 1. Core gatehouse infantry
            if (fortLv >= 1 || barracksLv >= 1)
            {
                SecondaryType shield = (fortLv >= 2 || isImperial || isMerchant) ? SecondaryType.TowerShield : SecondaryType.HeaterShield;
                string infName = isImperial ? "Citadel Legionaries"
                    : isMerchant ? "Civic Wall Guard"
                    : isNaval ? "Harbor Wardens"
                    : isNomadic ? "Ordu Camp Guard"
                    : "Keep Men-at-Arms";
                pool.Add(MakeLoadout(infName, UnitType.Infantry, WeaponType.ArmingSword, infArmor, shield));
            }
            else
            {
                pool.Add(MakeLoadout("Town Watch", UnitType.Infantry, WeaponType.ArmingSword, ArmorType.Light, SecondaryType.HeaterShield));
            }

            // 2. Rampart archers / crossbowmen
            if (archeryLv >= 1 || fortLv >= 1)
            {
                bool useCrossbow = archeryLv >= 2 || isMerchant || isImperial || fortLv >= 2;
                if (useCrossbow)
                {
                    SecondaryType sec = (fortLv >= 1 || archeryLv >= 1) ? SecondaryType.Pavise : SecondaryType.Buckler;
                    pool.Add(MakeLoadout("Rampart Arbalests", UnitType.Archers, WeaponType.Crossbow, archerArmor, sec));
                }
                else
                {
                    pool.Add(MakeLoadout("Wall Longbowmen", UnitType.Archers, WeaponType.Longbow, archerArmor, SecondaryType.None));
                }
            }
            else
            {
                pool.Add(MakeLoadout("Militia Bowmen", UnitType.Archers, WeaponType.Shortbow, ArmorType.Light, SecondaryType.Buckler));
            }

            // 3. Gatehouse polearm / anti-cavalry defenders
            string poleName = isNaval ? "Boarding Halberds"
                : isMerchant ? "Guild Halberdiers"
                : isImperial ? "Praetorian Pikes"
                : "Gatehouse Halberds";
            pool.Add(MakeLoadout(poleName, UnitType.Infantry, WeaponType.Polearm, infArmor,
                barracksLv >= 1 ? SecondaryType.HeaterShield : SecondaryType.None));

            // 4. Sally-out cavalry if Stables built or Nomadic culture
            if (stablesLv >= 1 || isNomadic)
            {
                if (isNomadic)
                {
                    pool.Add(MakeLoadout("Garrison Horsebows", UnitType.Cavalry, WeaponType.HorseBow,
                        stablesLv >= 2 ? ArmorType.Medium : ArmorType.Light,
                        stablesLv >= 2 ? SecondaryType.Warhorse : SecondaryType.LightSteed));
                }
                else
                {
                    WeaponType cavWep = stablesLv >= 2 ? WeaponType.Lance : WeaponType.CavalrySaber;
                    SecondaryType mount = stablesLv >= 3 ? SecondaryType.BardedDestrier
                        : (stablesLv >= 2 ? SecondaryType.Warhorse : SecondaryType.LightSteed);
                    pool.Add(MakeLoadout("Sally Outriders", UnitType.Cavalry, cavWep, cavArmor, mount));
                }
            }

            // 5. Additional wall archers / crossbows
            if (archeryLv >= 1)
            {
                if (isNaval || (!isMerchant && !isImperial && archeryLv == 1))
                    pool.Add(MakeLoadout("Tower Longbows", UnitType.Archers, WeaponType.Longbow, archerArmor, SecondaryType.None));
                else
                    pool.Add(MakeLoadout("Battlement Crossbows", UnitType.Archers, WeaponType.Crossbow, archerArmor, SecondaryType.Pavise));
            }
            else
            {
                pool.Add(MakeLoadout("Levy Skirmishers", UnitType.Archers, WeaponType.Shortbow, ArmorType.Light, SecondaryType.None));
            }

            // 6. Heavy shock infantry / reserve shieldwall
            if (isNaval && barracksLv >= 1)
                pool.Add(MakeLoadout("Dockside Axemen", UnitType.Infantry, WeaponType.Greataxe, infArmor, SecondaryType.None));
            else
                pool.Add(MakeLoadout("Inner Keep Guard", UnitType.Infantry, WeaponType.ArmingSword, infArmor,
                    fortLv >= 1 ? SecondaryType.TowerShield : SecondaryType.HeaterShield));

            // 7. Second cavalry / elite reserve
            if (stablesLv >= 2 || isNomadic)
            {
                pool.Add(MakeLoadout(isNomadic ? "Clan Guard Lancers" : "Garrison Lancers",
                    UnitType.Cavalry, WeaponType.Lance,
                    stablesLv >= 2 ? ArmorType.Heavy : ArmorType.Medium,
                    stablesLv >= 3 ? SecondaryType.BardedDestrier : SecondaryType.Warhorse));
            }
            else
            {
                pool.Add(MakeLoadout("Reserve Pikemen", UnitType.Infantry, WeaponType.Polearm, infArmor, SecondaryType.None));
            }

            // 8. Final bastion sharpshooters
            pool.Add(MakeLoadout("Citadel Marksmen", UnitType.Archers,
                (archeryLv >= 1 || fortLv >= 2) ? WeaponType.Crossbow : WeaponType.Longbow,
                archerArmor,
                (archeryLv >= 1 || fortLv >= 2) ? SecondaryType.Pavise : SecondaryType.None));

            var squads = new List<SquadLoadout>(squadCount);
            for (int i = 0; i < squadCount; i++)
            {
                SquadLoadout clone = pool[i % pool.Count].Clone();
                EquipmentDatabase.SanitizeLoadout(clone);
                squads.Add(clone);
            }

            return new ArmyPreset
            {
                id = $"garrison_{(fief != null ? fief.fiefId : 0)}",
                presetName = $"{fiefName} Garrison",
                isBuiltIn = false,
                commander = commander,
                squads = squads
            };
        }

        /// <summary>
        /// Packages player and enemy presets, HP ratios, Congia terrain config (local 9x9 tile
        /// sampling when CongiaTerrainGrid is supplied), and fortification bonuses for a
        /// FieldBattle, SiegeAssault (garrison + stationed defender if any), or ClanDuel.
        /// </summary>
        public static CampaignBattleContext BuildBattleContext(
            CampaignState state,
            CongiaWorldBlueprint world,
            PendingEncounter encounter,
            CongiaTerrainGrid terrain = null)
        {
            if (encounter == null)
                throw new ArgumentNullException(nameof(encounter));

            if (TryGetActiveRogueEncounter(state, encounter.encounterId, out RogueWorldState rogues, out RoguePendingEncounter rEnc))
            {
                return BuildRogueBattleContext(state, world, encounter, terrain, rogues, rEnc);
            }

            CongiaFiefDef fiefDef = world != null ? world.GetFief(encounter.fiefId) : null;
            FiefState fiefState = state != null ? state.GetFief(encounter.fiefId) : null;

            LordState attacker = state != null ? state.GetLord(encounter.attackerLordId) : null;
            LordState defender = (state != null && encounter.defenderLordId >= 0)
                ? state.GetLord(encounter.defenderLordId)
                : null;
            LordState playerLord = state != null ? state.GetPlayerLord() : null;

            bool playerIsAttacker = encounter.isPlayerAttacker;
            if (attacker != null && attacker.isPlayer) playerIsAttacker = true;
            else if (defender != null && defender.isPlayer) playerIsAttacker = false;

            // Resolve exact battle world coordinates (bx, by)
            float bx = 0f;
            float by = 0f;
            bool hasExactCoords = false;
            if (encounter.hasBattleWorldPos)
            {
                bx = encounter.battleWorldX;
                by = encounter.battleWorldY;
                hasExactCoords = true;
            }
            else if (encounter.kind != EncounterKind.SiegeAssault)
            {
                bool hasAttPos = attacker != null && attacker.army != null &&
                                 (Math.Abs(attacker.army.worldX) > 0.001f || Math.Abs(attacker.army.worldY) > 0.001f);
                bool hasDefPos = defender != null && defender.army != null &&
                                 (Math.Abs(defender.army.worldX) > 0.001f || Math.Abs(defender.army.worldY) > 0.001f);
                if (hasAttPos && hasDefPos)
                {
                    bx = (attacker.army.worldX + defender.army.worldX) * 0.5f;
                    by = (attacker.army.worldY + defender.army.worldY) * 0.5f;
                    hasExactCoords = true;
                }
                else if (hasAttPos)
                {
                    bx = attacker.army.worldX;
                    by = attacker.army.worldY;
                    hasExactCoords = true;
                }
                else if (hasDefPos)
                {
                    bx = defender.army.worldX;
                    by = defender.army.worldY;
                    hasExactCoords = true;
                }
            }

            if (!hasExactCoords && fiefDef != null)
            {
                bx = fiefDef.worldX;
                by = fiefDef.worldY;
            }

            bool isSiege = encounter.kind == EncounterKind.SiegeAssault;
            MapGenerationConfig terrainCfg = terrain != null
                ? BuildLocalTerrainConfig(terrain, world, bx, by, encounter.fiefId, isSiege)
                : BuildTerrainConfig(fiefDef);
            Season battleSeason = state != null ? EconomyEnumHelpers.GetSeasonForMonth(state.month) : Season.Spring;
            BattleBiome resolvedBiome = terrain != null
                ? BattleBiomeRules.ResolveBiome(terrain.SampleAtWorldPos(bx, by), battleSeason)
                : BattleBiomeRules.ResolveBiome(terrainCfg.localTerrain.dominantBiomeId, battleSeason);
            terrainCfg.Biome = resolvedBiome;
            LocalTerrainSnapshot ltBiome = terrainCfg.localTerrain;
            ltBiome.Biome = resolvedBiome;
            terrainCfg.localTerrain = ltBiome;

            // Derive coordinate-sensitive deterministic mapSeed so battles at different corners
            // of the same province generate distinct local battlefields
            int baseSeed = state != null ? state.seed : 1337;
            int coordHash = unchecked(
                (int)Math.Round(bx * 100f) ^
                ((int)Math.Round(by * 100f) * 397) ^
                (encounter.fiefId * 7919) ^
                encounter.encounterId ^
                (baseSeed * 73856093));
            int mapSeed = (coordHash & 0x7FFFFFFF) % 8999999 + 100000;

            string seatName = fiefDef != null ? fiefDef.DisplayName : $"Fief {encounter.fiefId}";
            string fullPlace = fiefDef != null && !string.IsNullOrEmpty(fiefDef.fullName) ? fiefDef.fullName : seatName;

            string title;
            switch (encounter.kind)
            {
                case EncounterKind.SiegeAssault:
                    title = $"Assault on {seatName}";
                    break;
                case EncounterKind.ClanDuel:
                    title = $"Clan Duel for {seatName}";
                    break;
                default:
                    if (terrain != null || encounter.hasBattleWorldPos)
                    {
                        float distToSeat = 999f;
                        if (fiefDef != null)
                        {
                            float ddx = bx - fiefDef.worldX;
                            float ddy = by - fiefDef.worldY;
                            distToSeat = (float)Math.Sqrt(ddx * ddx + ddy * ddy);
                        }

                        if (distToSeat <= 3.5f || terrainCfg.localTerrain.isNearSettlement)
                        {
                            title = $"Battle near {seatName}";
                        }
                        else
                        {
                            int combinedSquads = (attacker?.army != null ? attacker.army.GetActiveSquadCount() : 0) +
                                                 (defender?.army != null ? defender.army.GetActiveSquadCount() : 0);
                            title = combinedSquads >= 9 ? $"Battle of {fullPlace}" : $"Skirmish in {fullPlace}";
                        }
                    }
                    else
                    {
                        title = $"Battle of {fullPlace}";
                    }
                    break;
            }

            float fortBonus = 0f;
            if (isSiege && fiefState != null)
            {
                fortBonus = ComputeDefenderFortificationBonus(fiefDef, fiefState);
            }

            var ctx = new CampaignBattleContext
            {
                encounterId = encounter.encounterId,
                kind = encounter.kind,
                contextKind = encounter.kind == EncounterKind.SiegeAssault
                    ? BattleContextKind.SiegeAssault
                    : (encounter.kind == EncounterKind.ClanDuel ? BattleContextKind.RivalDuel : BattleContextKind.FieldBattle),
                fiefId = encounter.fiefId,
                battleTitle = title,
                attackerLordId = encounter.attackerLordId,
                defenderLordId = encounter.defenderLordId,
                playerIsAttacker = playerIsAttacker,
                terrainConfig = terrainCfg,
                mapSeed = mapSeed,
                defenderFortificationBonus = fortBonus,
                battleWorldX = bx,
                battleWorldY = by,
                hasBattleWorldPos = hasExactCoords || fiefDef != null,
                enemyGarrisonStrength = 0,
                enemyDefenderLordSquadCount = 0
            };

            // Build player army preset + ratios + origin bonuses + regiment snapshots
            LordState resolvedPlayer = playerIsAttacker ? (attacker ?? playerLord) : (defender ?? playerLord);
            BuildPresetFromLord(
                state,
                world,
                resolvedPlayer,
                "Player Warhost",
                out ctx.playerPreset,
                out ctx.playerSquadHpRatios,
                out ctx.playerSquadOriginBonuses,
                out ctx.playerSquadRegiments,
                out ctx.playerCommanderHpRatio,
                out ctx.playerCourierSpeedBonusPct);

            // Build enemy army preset + ratios + origin bonuses according to encounter kind
            if (encounter.kind == EncounterKind.SiegeAssault)
            {
                int defKingdomId = fiefState != null
                    ? fiefState.EffectiveControllerKingdomId
                    : (defender != null ? defender.kingdomId : 0);
                KingdomState defKingdom = state != null ? state.GetKingdom(defKingdomId) : null;

                if (playerIsAttacker)
                {
                    ctx.enemyGarrisonStrength = fiefState != null ? Math.Max(0, fiefState.garrisonStrength) : 120;
                    ArmyPreset garrisonPreset = GenerateGarrisonPreset(world, fiefState, defKingdom);
                    float garrisonHpRatio = ComputeGarrisonStartingHpRatio(fiefState);

                    if (defender != null && defender.army != null && defender.army.GetActiveSquadCount() > 0)
                    {
                        BuildPresetFromLord(
                            state,
                            world,
                            defender,
                            $"{defender.houseName} Garrison Force",
                            out ArmyPreset defPreset,
                            out List<float> defRatios,
                            out List<SquadOriginBonuses> defOrigins,
                            out List<SquadRegimentSnapshot> defRegs,
                            out float defCmdHp,
                            out float defCourierBonus);

                        ctx.enemyDefenderLordSquadCount = defPreset.squads.Count;
                        ctx.enemyCommanderHpRatio = defCmdHp;
                        ctx.enemyCourierSpeedBonusPct = defCourierBonus;

                        // Append garrison squads into remaining slots up to MaxCombatSquads (10)
                        int room = Math.Max(0, EquipmentDatabase.MaxCombatSquads - defPreset.squads.Count);
                        int addCount = Math.Min(room, garrisonPreset.squads.Count);
                        for (int i = 0; i < addCount; i++)
                        {
                            SquadLoadout gSquad = garrisonPreset.squads[i].Clone();
                            defPreset.squads.Add(gSquad);
                            defRatios.Add(garrisonHpRatio);
                            defOrigins.Add(NationSpecialtyDatabase.GetSpecialtyForUnit(defKingdomId, gSquad.unitType));
                            defRegs.Add(new SquadRegimentSnapshot());
                        }

                        ctx.enemyPreset = defPreset;
                        ctx.enemySquadHpRatios = defRatios;
                        ctx.enemySquadOriginBonuses = defOrigins;
                        ctx.enemySquadRegiments = defRegs;
                    }
                    else
                    {
                        ctx.defenderLordId = -1;
                        ctx.enemyDefenderLordSquadCount = 0;
                        ctx.enemyPreset = garrisonPreset;
                        ctx.enemySquadHpRatios = new List<float>(garrisonPreset.squads.Count);
                        ctx.enemySquadOriginBonuses = new List<SquadOriginBonuses>(garrisonPreset.squads.Count);
                        ctx.enemySquadRegiments = new List<SquadRegimentSnapshot>(garrisonPreset.squads.Count);
                        for (int i = 0; i < garrisonPreset.squads.Count; i++)
                        {
                            ctx.enemySquadHpRatios.Add(garrisonHpRatio);
                            ctx.enemySquadOriginBonuses.Add(NationSpecialtyDatabase.GetSpecialtyForUnit(defKingdomId, garrisonPreset.squads[i].unitType));
                            ctx.enemySquadRegiments.Add(new SquadRegimentSnapshot());
                        }
                        ctx.enemyCommanderHpRatio = Math.Max(0.50f, garrisonHpRatio);
                        ctx.enemyCourierSpeedBonusPct = fiefState != null
                            ? BuildingDatabase.ComputeFiefBuildingBonuses(fiefState).courierSpeedBonusPct
                            : 0f;
                    }
                }
                else
                {
                    // Player is defending their fief against besieging enemy lord
                    LordState enemyAttacker = attacker;
                    BuildPresetFromLord(
                        state,
                        world,
                        enemyAttacker,
                        enemyAttacker != null ? $"{enemyAttacker.houseName} Besiegers" : "Besieging Host",
                        out ctx.enemyPreset,
                        out ctx.enemySquadHpRatios,
                        out ctx.enemySquadOriginBonuses,
                        out ctx.enemySquadRegiments,
                        out ctx.enemyCommanderHpRatio,
                        out ctx.enemyCourierSpeedBonusPct);
                    ctx.enemyDefenderLordSquadCount = ctx.enemyPreset.squads.Count;
                    ctx.enemyGarrisonStrength = 0;
                }
            }
            else
            {
                // FieldBattle or ClanDuel
                LordState enemyLord = playerIsAttacker ? defender : attacker;
                if (enemyLord != null)
                {
                    BuildPresetFromLord(
                        state,
                        world,
                        enemyLord,
                        $"{enemyLord.houseName} Warhost",
                        out ctx.enemyPreset,
                        out ctx.enemySquadHpRatios,
                        out ctx.enemySquadOriginBonuses,
                        out ctx.enemySquadRegiments,
                        out ctx.enemyCommanderHpRatio,
                        out ctx.enemyCourierSpeedBonusPct);
                    ctx.enemyDefenderLordSquadCount = ctx.enemyPreset.squads.Count;
                }
                else
                {
                    int fallbackKingdomId = fiefState != null ? fiefState.EffectiveControllerKingdomId : 0;
                    KingdomState fallbackKingdom = state != null ? state.GetKingdom(fallbackKingdomId) : null;
                    ArmyPreset fallback = GenerateGarrisonPreset(world, fiefState, fallbackKingdom);
                    ctx.enemyPreset = fallback;
                    ctx.enemySquadHpRatios = new List<float>(fallback.squads.Count);
                    ctx.enemySquadOriginBonuses = new List<SquadOriginBonuses>(fallback.squads.Count);
                    ctx.enemySquadRegiments = new List<SquadRegimentSnapshot>(fallback.squads.Count);
                    for (int i = 0; i < fallback.squads.Count; i++)
                    {
                        ctx.enemySquadHpRatios.Add(0.85f);
                        ctx.enemySquadOriginBonuses.Add(NationSpecialtyDatabase.GetSpecialtyForUnit(fallbackKingdomId, fallback.squads[i].unitType));
                        ctx.enemySquadRegiments.Add(new SquadRegimentSnapshot());
                    }
                    ctx.enemyCommanderHpRatio = 1f;
                }
            }

            LordState pLord = playerIsAttacker ? attacker : defender;
            LordState eLord = playerIsAttacker ? defender : attacker;
            HouseCouncilBonuses pCouncil = pLord != null ? HouseCouncilAndManorEngine.ComputeCouncilBonuses(state, pLord.id) : HouseCouncilBonuses.Identity;
            HouseCouncilBonuses eCouncil = eLord != null ? HouseCouncilAndManorEngine.ComputeCouncilBonuses(state, eLord.id) : HouseCouncilBonuses.Identity;
            UniversityBonusSummary pUni = pLord != null ? UniversityPatronageEngine.GetHouseBonuses(state, pLord.id) : UniversityBonusSummary.Identity;
            UniversityBonusSummary eUni = eLord != null ? UniversityPatronageEngine.GetHouseBonuses(state, eLord.id) : UniversityBonusSummary.Identity;
            ctx.playerMartialPowerMult = CharacterSystem.GetMartialPowerMultiplier(pLord) * pCouncil.warhostCombatPowerMult * (1f + pUni.martialPowerBonusPct);
            ctx.enemyMartialPowerMult = CharacterSystem.GetMartialPowerMultiplier(eLord) * eCouncil.warhostCombatPowerMult * (1f + eUni.martialPowerBonusPct);
            ctx.playerValorRenownMult = CharacterSystem.GetValorRenownMultiplier(pLord) * pCouncil.battleRenownMult;
            ctx.playerValorCommanderBonusPct = CharacterSystem.GetValorCommanderBonusPct(pLord) + pCouncil.commanderCombatBonus;
            ctx.enemyValorCommanderBonusPct = CharacterSystem.GetValorCommanderBonusPct(eLord) + eCouncil.commanderCombatBonus;
            if (isSiege)
            {
                UniversityBonusSummary attUni = playerIsAttacker ? pUni : eUni;
                if (attUni.hasFieldEngineeringBreakthrough && ctx.defenderFortificationBonus > 0f)
                {
                    ctx.defenderFortificationBonus = (float)Math.Round(ctx.defenderFortificationBonus * 0.70f, 3);
                }
            }

            // Populate up to 3 living War Companion children (age 14+) and commander noble IDs
            ctx.playerCompanions = CollectPlayerCompanions(state, pLord);
            ctx.playerCommanderCharId = (state?.dynasty != null && pLord != null)
                ? (state.dynasty.GetHouseHead(pLord.id)?.charId ?? -1)
                : -1;
            ctx.enemyCommanderCharId = (state?.dynasty != null && eLord != null)
                ? (state.dynasty.GetHouseHead(eLord.id)?.charId ?? -1)
                : -1;

            PendingRivalDuelRecord rivalDuel = CourtshipEngine.FindPendingRivalDuel(state, encounter.encounterId);
            if (rivalDuel != null)
            {
                DynastyCharacter rChar = state.dynasty?.GetCharacter(rivalDuel.rivalCharId);
                ctx.isNonLethalFirstBloodDuel = true;
                ctx.contextKind = BattleContextKind.RivalDuel;
                ctx.rivalCourtshipId = rivalDuel.courtshipId;
                ctx.rivalSuitorCharId = rivalDuel.rivalCharId;
                ctx.rivalSuitorHouseLordId = rivalDuel.rivalHouseLordId;
                ctx.playerCommanderCharId = rivalDuel.challengerCharId;
                ctx.enemyCommanderCharId = rivalDuel.rivalCharId;
                ctx.battleTitle = $"First-Blood Duel vs {rChar?.FullName ?? "Rival Suitor"}";
                ctx.playerCompanions.Clear();
            }

            return ctx;
        }

        public const int MinWarCompanionAge = 14;
        public const int MaxWarCompanions = 3;

        public static List<CampaignCompanionUnit> CollectPlayerCompanions(CampaignState state, LordState playerLord)
        {
            var list = new List<CampaignCompanionUnit>();
            if (state?.dynasty?.characters == null || playerLord == null) return list;
            DynastyCharacter pHead = state.dynasty.GetHouseHead(playerLord.id);
            if (pHead == null) return list;

            for (int i = 0; i < state.dynasty.characters.Count && list.Count < MaxWarCompanions; i++)
            {
                DynastyCharacter c = state.dynasty.characters[i];
                if (c == null || !c.isAlive || !c.isWarCompanion || c.age < MinWarCompanionAge) continue;
                bool isChild = (pHead.childCharIds != null && pHead.childCharIds.Contains(c.charId))
                               || c.originHouseLordId == playerLord.id;
                if (!isChild || c.charId == pHead.charId) continue;

                SquadLoadout loadout = MakeLoadout(
                    $"{c.firstName}'s Guard",
                    c.valor >= 5 ? UnitType.Cavalry : UnitType.Infantry,
                    c.valor >= 5 ? WeaponType.Lance : WeaponType.ArmingSword,
                    c.martial >= 5 ? ArmorType.Heavy : ArmorType.Medium,
                    c.valor >= 5 ? SecondaryType.Warhorse : SecondaryType.HeaterShield);

                list.Add(new CampaignCompanionUnit
                {
                    charId = c.charId,
                    name = c.firstName,
                    martial = c.martial,
                    valor = c.valor,
                    loadout = loadout
                });
            }
            return list;
        }

        /// <summary>
        /// Deterministic, transparent tactical auto-resolve using EquipmentDatabase.ComputeStats
        /// combat power, terrain factors, defenderFortificationBonus, and SkillTree bonuses.
        /// Pure and side-effect-free (does not mutate CampaignState or SkillTreeStore).
        /// </summary>
    }
}
