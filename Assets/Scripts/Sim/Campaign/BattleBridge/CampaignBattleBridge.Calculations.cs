using System;
using System.Collections.Generic;
using System.Text;

namespace WarGame.Campaign
{
    public static partial class CampaignBattleBridge
    {
        // ----------------------------------------------------------------
        // Internal pure-C# helpers
        // ----------------------------------------------------------------

        private static string GetCleanBiomeName(int biomeId, string fallbackName)
        {
            switch (biomeId)
            {
                case 0: return "Marine";
                case 1: return "Hot Desert";
                case 2: return "Cold Desert";
                case 3: return "Savanna";
                case 4: return "Grassland";
                case 5: return "Tropical Seasonal Forest";
                case 6: return "Temperate Deciduous Forest";
                case 7: return "Tropical Rainforest";
                case 8: return "Temperate Rainforest";
                case 9: return "Taiga";
                case 10: return "Tundra";
                case 11: return "Glacier";
                case 12: return "Wetland";
                default: return !string.IsNullOrWhiteSpace(fallbackName) ? fallbackName.Trim() : "Grassland";
            }
        }

        private static float GetBiomePineRatio(int biomeId)
        {
            switch (biomeId)
            {
                case 9: return 0.90f;  // Taiga
                case 10: return 0.80f; // Tundra
                case 11: return 0.80f; // Glacier
                case 6: return 0.38f;  // Temperate Deciduous Forest
                case 8: return 0.38f;  // Temperate Rainforest
                case 5: return 0.05f;  // Tropical Seasonal Forest
                case 7: return 0.05f;  // Tropical Rainforest
                case 1: return 0.10f;  // Hot Desert
                case 2: return 0.10f;  // Cold Desert
                case 3: return 0.10f;  // Savanna
                case 12: return 0.25f; // Wetland
                case 4: return 0.20f;  // Grassland
                case 0: return 0.20f;  // Marine
                default: return 0.35f;
            }
        }

        private static float ComputePrincipalAxisDeg(
            int count,
            double sumX,
            double sumY,
            double sumXX,
            double sumYY,
            double sumXY,
            float defaultDeg)
        {
            if (count < 2) return defaultDeg;
            double muX = sumX / count;
            double muY = sumY / count;
            double cxx = sumXX / count - muX * muX;
            double cyy = sumYY / count - muY * muY;
            double cxy = sumXY / count - muX * muY;
            double diff = cxx - cyy;
            if (diff * diff + 4.0 * cxy * cxy < 1e-4) return defaultDeg;

            double deg = 0.5 * Math.Atan2(2.0 * cxy, diff) * (180.0 / Math.PI);
            if (deg < 0.0) deg += 180.0;
            return (float)deg;
        }

        private static float MapBiomeToForestDensity(int biomeId, string biomeName)
        {
            string b = (biomeName ?? string.Empty).Trim().ToLowerInvariant();

            if (!string.IsNullOrEmpty(b))
            {
                if (b.Contains("tropical rainforest")) return 0.60f;
                if (b.Contains("temperate rainforest")) return 0.56f;
                if (b.Contains("rainforest")) return 0.58f;
                if (b.Contains("deciduous")) return 0.48f;
                if (b.Contains("seasonal forest")) return 0.46f;
                if (b.Contains("temperate") && b.Contains("forest")) return 0.48f;
                if (b.Contains("forest")) return 0.47f;
                if (b.Contains("taiga")) return 0.38f;
                if (b.Contains("wetland") || b.Contains("marsh") || b.Contains("swamp")) return 0.25f;
                if (b.Contains("grassland") || b.Contains("steppe")) return 0.14f;
                if (b.Contains("savanna")) return 0.10f;
                if (b.Contains("tundra")) return 0.05f;
                if (b.Contains("cold desert")) return 0.04f;
                if (b.Contains("hot desert") || b.Contains("desert")) return 0.02f;
                if (b.Contains("glacier") || b.Contains("ice")) return 0.02f;
                if (b.Contains("marine")) return 0.06f;
            }

            switch (biomeId)
            {
                case 0: return 0.06f;  // Marine
                case 1: return 0.02f;  // Hot desert
                case 2: return 0.04f;  // Cold desert
                case 3: return 0.10f;  // Savanna
                case 4: return 0.14f;  // Grassland
                case 5: return 0.46f;  // Tropical seasonal forest
                case 6: return 0.48f;  // Temperate deciduous forest
                case 7: return 0.60f;  // Tropical rainforest
                case 8: return 0.56f;  // Temperate rainforest
                case 9: return 0.38f;  // Taiga
                case 10: return 0.05f; // Tundra
                case 11: return 0.02f; // Glacier
                case 12: return 0.25f; // Wetland
                default: return 0.18f;
            }
        }

        private static bool IsWetlandBiome(int biomeId, string biomeName)
        {
            if (biomeId == 12) return true;
            string b = (biomeName ?? string.Empty).ToLowerInvariant();
            return b.Contains("wetland") || b.Contains("marsh") || b.Contains("swamp");
        }

        private static float ComputeDefenderFortificationBonus(CongiaFiefDef fiefDef, FiefState fiefState)
        {
            int fortLv = fiefState.GetBuildingLevel(BuildingType.Fortifications);
            float rawBonus = 0f;

            switch (fortLv)
            {
                case 1: rawBonus = 0.12f; break;
                case 2: rawBonus = 0.22f; break;
                case 3: rawBonus = 0.32f; break;
                default: rawBonus = 0f; break;
            }

            if (fiefDef != null)
            {
                if (fiefDef.hasWalls && fortLv == 0) rawBonus += 0.06f;
                if (fiefDef.hasCitadel) rawBonus += 0.05f;
            }

            if (rawBonus <= 0f && (fiefState.tier == FiefTier.City || fiefState.tier == FiefTier.Capital))
            {
                rawBonus = 0.05f;
            }

            float wallIntegrity = (fiefState.siege != null && fiefState.siege.active)
                ? Clamp(fiefState.siege.wallIntegrity, 0f, 100f)
                : 100f;
            float wallFactor = 0.25f + 0.75f * (wallIntegrity / 100f);

            return Clamp((float)Math.Round(rawBonus * wallFactor, 3), 0f, MaxFortificationBonus);
        }

        private static float ComputeGarrisonStartingHpRatio(FiefState fiefState)
        {
            if (fiefState == null) return 0.85f;
            int maxGar = fiefState.maxGarrison > 0
                ? fiefState.maxGarrison
                : BuildingDatabase.ComputeFiefMaxGarrison(fiefState);
            if (maxGar <= 0) return 0.85f;
            float fill = (float)fiefState.garrisonStrength / maxGar;
            return Clamp(0.35f + fill * 0.65f, 0.35f, 1.0f);
        }

        private static void BuildPresetFromLord(
            CampaignState state,
            CongiaWorldBlueprint world,
            LordState lord,
            string fallbackName,
            out ArmyPreset preset,
            out List<float> hpRatios,
            out List<SquadOriginBonuses> originBonuses,
            out List<SquadRegimentSnapshot> regimentSnapshots,
            out float commanderHpRatio,
            out float courierSpeedBonusPct)
        {
            hpRatios = new List<float>();
            originBonuses = new List<SquadOriginBonuses>();
            regimentSnapshots = new List<SquadRegimentSnapshot>();
            courierSpeedBonusPct = 0f;

            if (lord == null || lord.army == null)
            {
                preset = new ArmyPreset
                {
                    id = "fallback_warhost",
                    presetName = fallbackName,
                    isBuiltIn = false,
                    commander = EquipmentDatabase.CreateDefaultLoadout(UnitType.Commander, "Warband Captain"),
                    squads = new List<SquadLoadout>
                    {
                        EquipmentDatabase.CreateDefaultLoadout(UnitType.Infantry, "Levy Footmen"),
                        EquipmentDatabase.CreateDefaultLoadout(UnitType.Archers, "Levy Bowmen")
                    }
                };
                hpRatios.Add(0.85f);
                hpRatios.Add(0.85f);
                originBonuses.Add(default);
                originBonuses.Add(default);
                regimentSnapshots.Add(new SquadRegimentSnapshot());
                regimentSnapshots.Add(new SquadRegimentSnapshot());
                commanderHpRatio = 1f;
                return;
            }

            // Courier speed bonus: best of lord's owned unoccupied fief Stables and recruited cavalry origin bonuses
            if (state != null && state.fiefs != null)
            {
                for (int i = 0; i < state.fiefs.Count; i++)
                {
                    FiefState f = state.fiefs[i];
                    if (f == null || f.ownerLordId != lord.id || f.IsOccupied) continue;
                    float fBonus = BuildingDatabase.ComputeFiefBuildingBonuses(f).courierSpeedBonusPct;
                    if (fBonus > courierSpeedBonusPct)
                        courierSpeedBonusPct = fBonus;
                }
            }

            CampaignArmyState army = lord.army;
            string hostName = !string.IsNullOrEmpty(lord.houseName) ? $"{lord.houseName} Warhost" : fallbackName;

            preset = new ArmyPreset
            {
                id = $"lord_{lord.id}",
                presetName = hostName,
                isBuiltIn = false,
                commander = army.commander != null
                    ? army.commander.Clone()
                    : EquipmentDatabase.CreateDefaultLoadout(UnitType.Commander, $"{lord.name}'s Guard"),
                squads = new List<SquadLoadout>()
            };
            EquipmentDatabase.SanitizeLoadout(preset.commander);
            commanderHpRatio = Clamp(army.commanderHpRatio > 0.01f ? army.commanderHpRatio : 0.25f, 0.15f, 1f);

            UniversityBonusSummary uniMil = UniversityPatronageEngine.GetHouseBonuses(state, lord.id);
            courierSpeedBonusPct += uniMil.courierSpeedBonusPct;

            if (army.squads != null)
            {
                for (int i = 0; i < army.squads.Count && preset.squads.Count < EquipmentDatabase.MaxCombatSquads; i++)
                {
                    CampaignSquadEntry entry = army.squads[i];
                    if (entry == null || entry.loadout == null || entry.hpRatio <= 0.01f) continue;

                    SquadRegimentSnapshot regSnap = RegimentEngine.BuildBattleSnapshot(state, world, lord, entry);
                    SquadLoadout clone = entry.loadout.Clone();
                    EquipmentDatabase.SanitizeLoadout(clone);
                    if (regSnap != null && regSnap.IsValid && !string.IsNullOrEmpty(regSnap.regimentName))
                        clone.squadName = regSnap.regimentName;
                    preset.squads.Add(clone);
                    hpRatios.Add(Clamp(entry.hpRatio, 0.05f, 1f));
                    originBonuses.Add(new SquadOriginBonuses
                    {
                        originKingdomId = entry.originKingdomId,
                        weaponDamageBonusPct = entry.weaponDamageBonusPct + uniMil.weaponDamageBonusPct,
                        armorBonusPct = entry.armorBonusPct + uniMil.armorBonusPct,
                        rangedDamageBonusPct = entry.rangedDamageBonusPct + uniMil.rangedDamageBonusPct,
                        rangedRangeBonusPct = entry.rangedRangeBonusPct + uniMil.rangedRangeBonusPct,
                        cavalrySpeedBonusPct = entry.cavalrySpeedBonusPct,
                        courierSpeedBonusPct = entry.courierSpeedBonusPct + uniMil.courierSpeedBonusPct,
                        maxHpBonusPct = entry.maxHpBonusPct,
                        orgBonusPct = entry.orgBonusPct,
                        chargeBonusPct = entry.chargeBonusPct,
                        fireRateBonusPct = entry.fireRateBonusPct
                    });
                    regimentSnapshots.Add(regSnap ?? new SquadRegimentSnapshot());
                    if (entry.courierSpeedBonusPct > courierSpeedBonusPct)
                        courierSpeedBonusPct = entry.courierSpeedBonusPct;
                }
            }

            // Guarantee at least 1 combat squad so live tactical battles never auto-terminate on frame 0
            if (preset.squads.Count == 0)
            {
                SquadLoadout levy = MakeLoadout("Battered Retinue", UnitType.Infantry, WeaponType.ArmingSword, ArmorType.Light, SecondaryType.HeaterShield);
                preset.squads.Add(levy);
                hpRatios.Add(0.35f);
                originBonuses.Add(default);
                regimentSnapshots.Add(new SquadRegimentSnapshot());
            }
        }

        internal static float ComputePresetCombatPower(
            ArmyPreset preset,
            List<float> hpRatios,
            List<SquadOriginBonuses> originBonuses,
            List<SquadRegimentSnapshot> regimentSnapshots,
            float commanderHpRatio,
            MapGenerationConfig terrain,
            EncounterKind kind)
        {
            if (preset == null) return 50f;

            float total = 0f;
            float forestDensity = terrain != null ? terrain.forestDensity : 0.20f;
            float hillIntensity = terrain != null ? terrain.hillIntensity : 0.30f;
            bool isSiege = kind == EncounterKind.SiegeAssault;
            bool isRiver = terrain != null && (terrain.riverMode != RiverMode.None || terrain.localTerrain.hasLocalRiver);
            bool isHighland = hillIntensity >= 0.45f;

            if (preset.commander != null)
            {
                ComputedSquadStats cs = EquipmentDatabase.ComputeStats(preset.commander);
                float cmdScore = 70f + cs.maxHP * 0.45f + cs.baseStrength * 2.8f + cs.armor * 0.65f + cs.goldCost * 0.35f;
                total += cmdScore * Clamp(commanderHpRatio, 0.10f, 1f);
            }

            if (preset.squads != null)
            {
                for (int i = 0; i < preset.squads.Count; i++)
                {
                    SquadLoadout sl = preset.squads[i];
                    if (sl == null) continue;

                    float ratio = (hpRatios != null && i < hpRatios.Count) ? Clamp(hpRatios[i], 0f, 1f) : 1f;
                    if (ratio <= 0.01f) continue;

                    ComputedSquadStats st = EquipmentDatabase.ComputeStats(sl);
                    float fireRateMult = 1f;
                    float orgBonusScore = 0f;
                    float chargeBonusScore = 0f;
                    SquadOriginBonuses ob = (originBonuses != null && i < originBonuses.Count) ? originBonuses[i] : default;
                    RegimentModifiers rm = (regimentSnapshots != null && i < regimentSnapshots.Count && regimentSnapshots[i] != null)
                        ? regimentSnapshots[i].modifiers
                        : default;

                    ComputeCappedCombatModifiers(
                        ob, rm, 1f, 0f, 0f, isSiege, isRiver, isHighland,
                        out float cappedAtkPct, out float cappedArmorPct, out _);

                    if (cappedAtkPct != 0f)
                    {
                        st.baseStrength *= 1f + cappedAtkPct;
                        st.meleeStrength *= 1f + cappedAtkPct;
                    }
                    if (cappedArmorPct != 0f)
                    {
                        st.armor *= 1f + cappedArmorPct;
                    }
                    if (ob.rangedRangeBonusPct > 0f && st.attackRange > 0.1f) st.attackRange *= 1f + ob.rangedRangeBonusPct;
                    if (ob.cavalrySpeedBonusPct > 0f && st.isMounted) st.moveSpeed *= 1f + ob.cavalrySpeedBonusPct;
                    if (ob.maxHpBonusPct > 0f) st.maxHP *= 1f + ob.maxHpBonusPct;
                    if (ob.orgBonusPct != 0f)
                    {
                        st.maxOrg = Math.Max(15f, st.maxOrg * (1f + ob.orgBonusPct));
                        orgBonusScore += st.maxOrg * ob.orgBonusPct * 0.18f;
                    }
                    if (ob.chargeBonusPct > 0f)
                    {
                        st.chargeBonus *= 1f + ob.chargeBonusPct;
                        chargeBonusScore += st.chargeBonus * 6f * ob.chargeBonusPct;
                    }
                    if (ob.fireRateBonusPct > 0f && st.attackRange > 0.1f && st.fireCooldown > 0.01f)
                    {
                        st.fireCooldown /= 1f + ob.fireRateBonusPct;
                        fireRateMult = 1f + ob.fireRateBonusPct * 0.45f;
                    }
                    if (rm.HasAny)
                    {
                        if (rm.maxOrgBonusPct > 0f)
                        {
                            st.maxOrg *= 1f + rm.maxOrgBonusPct;
                            orgBonusScore += st.maxOrg * rm.maxOrgBonusPct * 0.22f;
                        }
                        if (rm.orgRecoveryBonusPct > 0f)
                            orgBonusScore += st.maxOrg * rm.orgRecoveryBonusPct * 0.08f;
                        if (rm.chargeBonusPct > 0f)
                        {
                            st.chargeBonus *= 1f + rm.chargeBonusPct;
                            chargeBonusScore += st.chargeBonus * 6f * rm.chargeBonusPct;
                        }
                        if (rm.flankDefensePct > 0f)
                            orgBonusScore += 14f * rm.flankDefensePct;
                    }

                    float sqScore =
                        st.maxHP * 0.55f +
                        st.baseStrength * 3.4f * fireRateMult +
                        st.meleeStrength * 1.15f +
                        st.armor * 0.75f +
                        (st.shieldBlockMelee + st.shieldBlockRanged) * 32f +
                        st.armorPiercing * 26f +
                        orgBonusScore +
                        chargeBonusScore +
                        st.goldCost * 0.45f;

                    // Terrain synergy modifiers matching live tactical rules
                    if (st.isMounted)
                    {
                        if (forestDensity >= 0.36f) sqScore *= 0.84f;
                        else if (forestDensity <= 0.16f && hillIntensity <= 0.35f) sqScore *= 1.14f;
                    }
                    else if (sl.unitType == UnitType.Archers && hillIntensity >= 0.48f)
                    {
                        sqScore *= 1.12f;
                    }
                    else if (sl.unitType == UnitType.Infantry && forestDensity >= 0.36f)
                    {
                        sqScore *= 1.05f;
                    }

                    // Scale by effective HP factor (matches Squad.ComputeEffectiveStrength curve)
                    float effectiveFactor = 0.25f + 0.75f * ratio;
                    total += sqScore * effectiveFactor;
                }
            }

            return Math.Max(40f, total);
        }

        internal static float ComputeSkillPowerBonusPct(SkillTreeStore skills)
        {
            if (skills == null) return 0f;

            float auraBonus = (skills.GetAuraStrengthMultiplier() - 1f) * 0.65f;
            float disciplineBonus = (1f - skills.GetOrgDamageMultiplier()) * 0.35f;
            float tacticBonus = (skills.HasCustomPathDrawing ? 0.03f : 0f) + skills.GetMaxSplitGeneration() * 0.03f;
            float visionBonus = (skills.GetVisionRangeMultiplier() - 1f) * 0.08f;

            return Clamp(auraBonus + disciplineBonus + tacticBonus + visionBonus, 0f, 0.40f);
        }

        private static List<float> SimulateSquadSurvivals(
            ArmyPreset preset,
            List<float> inputRatios,
            float baseLossRate,
            bool guaranteeOneSurvivor,
            Random rng)
        {
            int count = preset != null && preset.squads != null
                ? preset.squads.Count
                : (inputRatios != null ? inputRatios.Count : 0);

            var result = new List<float>(count);
            int healthiestIdx = -1;
            float bestStartHp = -1f;

            for (int i = 0; i < count; i++)
            {
                float startHp = (inputRatios != null && i < inputRatios.Count) ? Clamp01(inputRatios[i]) : 1f;
                if (startHp > bestStartHp)
                {
                    bestStartHp = startHp;
                    healthiestIdx = i;
                }

                if (startHp <= DestroyedThreshold)
                {
                    result.Add(0f);
                    continue;
                }

                float roleMult = 1.0f;
                if (preset != null && preset.squads != null && i < preset.squads.Count && preset.squads[i] != null)
                {
                    UnitType ut = preset.squads[i].unitType;
                    if (ut == UnitType.Infantry) roleMult = 1.12f;
                    else if (ut == UnitType.Archers) roleMult = 0.78f;
                    else if (ut == UnitType.Cavalry) roleMult = 1.00f;
                }

                float jitter = 0.80f + (float)rng.NextDouble() * 0.40f;
                float loss = baseLossRate * roleMult * jitter;
                float remaining = startHp * (1f - loss);
                if (remaining <= DestroyedThreshold) remaining = 0f;
                result.Add((float)Math.Round(Clamp01(remaining), 3));
            }

            if (guaranteeOneSurvivor && count > 0 && CountSurviving(result) == 0 && healthiestIdx >= 0)
            {
                result[healthiestIdx] = 0.18f;
            }

            return result;
        }

        public const float MaxEffectiveCombatBonusPct = 0.45f;
        public const float MinIncomingDamageMult = 0.15f;

        /// <summary>
        /// Combines NationSpecialty, SkillTree, Martial/Valor, Regiment Rank/Traits, and University Breakthrough
        /// bonuses additively with strict balance caps (max +45% effective attack/armor, 15% incoming damage floor).
        /// </summary>
        public static void ComputeCappedCombatModifiers(
            SquadOriginBonuses origin,
            RegimentModifiers reg,
            float martialMult,
            float valorBonusPct,
            float skillBonusPct,
            bool isSiege,
            bool isRiver,
            bool isHighland,
            out float attackBonusPct,
            out float armorBonusPct,
            out float incomingDamageMult)
        {
            float rawAtk =
                origin.weaponDamageBonusPct +
                origin.rangedDamageBonusPct * 0.5f +
                reg.attackBonusPct +
                (isSiege ? reg.siegeAttackBonusPct : 0f) +
                (isHighland ? reg.highlandBonusPct : 0f) +
                (martialMult - 1f) +
                valorBonusPct +
                skillBonusPct;

            float rawArm =
                origin.armorBonusPct +
                reg.defenseBonusPct +
                (isRiver ? reg.riverPenaltyReductionPct * 0.12f : 0f) +
                (isHighland ? reg.highlandBonusPct * 0.5f : 0f) +
                skillBonusPct * 0.5f;

            attackBonusPct = Clamp(rawAtk, -0.35f, MaxEffectiveCombatBonusPct);
            armorBonusPct = Clamp(rawArm, -0.35f, MaxEffectiveCombatBonusPct);

            float damageReduction = Clamp(armorBonusPct * 0.85f + reg.flankDefensePct * 0.25f, -0.50f, 1f - MinIncomingDamageMult);
            incomingDamageMult = Clamp(1f - damageReduction, MinIncomingDamageMult, 1.50f);
        }

        private static void ComputeRewards(
            CampaignBattleContext ctx,
            bool playerWon,
            bool retreated,
            List<float> survivingPlayer,
            List<float> survivingEnemy,
            out int lootGold,
            out float renown,
            out float influence,
            out float merit,
            out float warscoreDelta)
        {
            int enemyCount = ctx.enemyPreset != null && ctx.enemyPreset.squads != null
                ? Math.Max(1, ctx.enemyPreset.squads.Count)
                : Math.Max(1, survivingEnemy.Count);
            int playerCount = ctx.playerPreset != null && ctx.playerPreset.squads != null
                ? Math.Max(1, ctx.playerPreset.squads.Count)
                : Math.Max(1, survivingPlayer.Count);

            int enemyDestroyed = 0;
            for (int i = 0; i < survivingEnemy.Count; i++)
            {
                if (survivingEnemy[i] <= DestroyedThreshold) enemyDestroyed++;
            }

            if (playerWon)
            {
                float siegeGoldBonus = ctx.kind == EncounterKind.SiegeAssault
                    ? (120f + ctx.enemyGarrisonStrength * 0.35f)
                    : 0f;
                lootGold = (int)Math.Round(85f + enemyCount * 32f + enemyDestroyed * 18f + siegeGoldBonus);
                renown = (float)Math.Round(Clamp(6f + enemyCount * 2.0f + (ctx.kind == EncounterKind.ClanDuel ? 8f : 0f), 6f, 30f), 1);
                influence = (float)Math.Round(Clamp(4f + enemyCount * 1.3f + (ctx.kind == EncounterKind.SiegeAssault ? 4f : 0f), 4f, 20f), 1);
                merit = (float)Math.Round(Clamp(5f + enemyCount * 1.6f + (ctx.kind == EncounterKind.SiegeAssault ? 5f : 0f), 5f, 24f), 1);
                warscoreDelta = !ctx.IsFormalWarBattle
                    ? 0f
                    : (float)Math.Round(Clamp(4f + enemyCount * 0.9f + (ctx.kind == EncounterKind.SiegeAssault ? 4f : 0f), 4f, 14f), 1);
            }
            else
            {
                lootGold = 0;
                renown = retreated ? 1.5f : 2.5f;
                influence = 1.0f;
                merit = 1.5f;
                warscoreDelta = !ctx.IsFormalWarBattle
                    ? 0f
                    : -(float)Math.Round(Clamp(4f + playerCount * 0.85f, 4f, 12f), 1);
            }

            float valorMult = ctx.playerValorRenownMult > 0.1f ? ctx.playerValorRenownMult : 1f;
            renown = (float)Math.Round(renown * valorMult, 1);
        }

    }
}
