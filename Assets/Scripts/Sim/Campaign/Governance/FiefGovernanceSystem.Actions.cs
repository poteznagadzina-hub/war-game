using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    public static partial class FiefGovernanceSystem
    {
        // ----------------------------------------------------------------
        // Player & Lord Governance Actions
        // ----------------------------------------------------------------

        public static bool StartOrUpgradeBuilding(
            CampaignState state,
            CongiaWorldBlueprint world,
            int lordId,
            int fiefId,
            BuildingType type,
            int upgradeSlotIndex,
            out string reason)
        {
            reason = null;
            if (state == null || world == null)
            {
                reason = "Invalid campaign state.";
                return false;
            }

            LordState lord = state.GetLord(lordId);
            FiefState fief = state.GetFief(fiefId);
            CongiaFiefDef fDef = world.GetFief(fiefId);

            if (lord == null || fief == null || fDef == null)
            {
                reason = "Invalid lord or fief.";
                return false;
            }
            if (!DynastySystem.CanManageFief(state, lordId, fief))
            {
                reason = "You do not own or co-govern this fief.";
                return false;
            }
            if (fief.IsOccupied)
            {
                reason = "Cannot construct while the fief is occupied.";
                return false;
            }
            if (fief.siege != null && fief.siege.active)
            {
                reason = "Cannot construct while under siege.";
                return false;
            }
            if (fief.hasActiveConstruction)
            {
                reason = "A construction project is already underway here.";
                return false;
            }

            BuildingDefinition def = BuildingDatabase.GetDefinition(type);
            if (def.requiresWater && !fDef.HasWaterAccess)
            {
                reason = $"{def.displayName} requires a coastal or riverine fief.";
                return false;
            }

            int resolvedSlot = -1;
            int targetLevel = 1;

            if (upgradeSlotIndex >= 0)
            {
                if (upgradeSlotIndex >= fief.buildings.Count || fief.buildings[upgradeSlotIndex] == null)
                {
                    reason = "Invalid building slot index.";
                    return false;
                }
                BuildingSlotState slot = fief.buildings[upgradeSlotIndex];
                if (slot.buildingType != type)
                {
                    reason = $"Slot {upgradeSlotIndex} contains {slot.buildingType}, not {type}.";
                    return false;
                }
                int maxLv = def.MaxLevel;
                if (slot.level >= maxLv)
                {
                    reason = $"{def.displayName} is already at maximum level ({maxLv}).";
                    return false;
                }
                resolvedSlot = upgradeSlotIndex;
                targetLevel = slot.level + 1;
            }
            else
            {
                // Auto-detect existing slot of same type for seamless upgrades
                for (int i = 0; i < fief.buildings.Count; i++)
                {
                    if (fief.buildings[i] != null && fief.buildings[i].buildingType == type)
                    {
                        int maxLv = def.MaxLevel;
                        if (fief.buildings[i].level >= maxLv)
                        {
                            reason = $"{def.displayName} is already at maximum level ({maxLv}).";
                            return false;
                        }
                        resolvedSlot = i;
                        targetLevel = fief.buildings[i].level + 1;
                        break;
                    }
                }

                if (resolvedSlot < 0)
                {
                    int maxSlots = BuildingDatabase.GetMaxBuildingSlots(fief.tier);
                    if (fief.buildings.Count >= maxSlots)
                    {
                        reason = $"All {maxSlots} building slots are filled for this {fief.tier}.";
                        return false;
                    }
                }
            }

            BuildingLevelStats stats = def.GetLevel(targetLevel);
            var cats = GetLordStrategicCategories(state, world, lordId);
            float discountMult = cats.Contains(StrategicGoodCategory.Construction) ? 0.80f : 1.0f;

            HouseCouncilBonuses councilBonuses = HouseCouncilAndManorEngine.ComputeCouncilBonuses(state, lordId);
            float marketMatMult = EconomySystem.ApplyConstructionMarketCostAndDrain(state, world, fiefId, type, false);
            float stewardSpeedMult = CharacterSystem.GetStewardshipBuildSpeedMultiplier(lord) * councilBonuses.buildSpeedMult;
            int finalCost = Math.Max(10, (int)Math.Round(stats.cost * discountMult * marketMatMult * councilBonuses.buildCostMult));
            int finalDays = Math.Max(1, (int)Math.Round((stats.buildDays * discountMult) / stewardSpeedMult));

            if (lord.gold < finalCost)
            {
                reason = $"Requires {finalCost} uncia (have {(int)lord.gold}).";
                return false;
            }

            EconomySystem.ApplyConstructionMarketCostAndDrain(state, world, fiefId, type, true);
            lord.gold -= finalCost;
            fief.hasActiveConstruction = true;
            fief.activeConstruction = new ConstructionOrder
            {
                buildingType = type,
                targetSlotIndex = resolvedSlot,
                targetLevel = targetLevel,
                daysRemaining = finalDays,
                totalDays = finalDays
            };

            reason = $"Started {def.displayName} Lv {targetLevel} ({finalCost} uncia, {finalDays} days).";
            return true;
        }

        public static bool DemolishBuilding(
            CampaignState state,
            int lordId,
            int fiefId,
            int slotIndex,
            out string reason)
        {
            reason = null;
            if (state == null)
            {
                reason = "Invalid campaign state.";
                return false;
            }

            LordState lord = state.GetLord(lordId);
            FiefState fief = state.GetFief(fiefId);
            if (lord == null || fief == null)
            {
                reason = "Invalid lord or fief.";
                return false;
            }
            if (!DynastySystem.CanManageFief(state, lordId, fief))
            {
                reason = "You do not own or co-govern this fief.";
                return false;
            }
            if (fief.IsOccupied || (fief.siege != null && fief.siege.active))
            {
                reason = "Cannot demolish buildings while occupied or under siege.";
                return false;
            }
            if (slotIndex < 0 || slotIndex >= fief.buildings.Count || fief.buildings[slotIndex] == null)
            {
                reason = "Invalid building slot.";
                return false;
            }
            if (fief.hasActiveConstruction && fief.activeConstruction != null && fief.activeConstruction.targetSlotIndex == slotIndex)
            {
                reason = "Cannot demolish a building currently being upgraded.";
                return false;
            }

            BuildingSlotState slot = fief.buildings[slotIndex];
            BuildingDefinition def = BuildingDatabase.GetDefinition(slot.buildingType);
            BuildingLevelStats stats = def.GetLevel(slot.level);
            int refund = (int)Math.Round(stats.cost * 0.30f);

            fief.buildings.RemoveAt(slotIndex);
            if (fief.hasActiveConstruction && fief.activeConstruction != null && fief.activeConstruction.targetSlotIndex > slotIndex)
            {
                fief.activeConstruction.targetSlotIndex--;
            }

            lord.gold += refund;
            fief.maxGarrison = BuildingDatabase.ComputeFiefMaxGarrison(fief);
            if (fief.garrisonStrength > fief.maxGarrison)
                fief.garrisonStrength = fief.maxGarrison;

            reason = $"Demolished {def.displayName} Lv {slot.level} (recovered {refund} uncia).";
            return true;
        }

        public static bool PerformInvestment(
            CampaignState state,
            CongiaWorldBlueprint world,
            int lordId,
            int fiefId,
            InvestmentType type,
            out string reason)
        {
            reason = null;
            if (state == null || world == null)
            {
                reason = "Invalid campaign state.";
                return false;
            }

            LordState lord = state.GetLord(lordId);
            FiefState fief = state.GetFief(fiefId);
            if (lord == null || fief == null)
            {
                reason = "Invalid lord or fief.";
                return false;
            }
            if (!DynastySystem.CanManageFief(state, lordId, fief))
            {
                reason = "You do not own or co-govern this fief.";
                return false;
            }
            if (fief.IsOccupied || (fief.siege != null && fief.siege.active))
            {
                reason = "Cannot invest in an occupied or besieged fief.";
                return false;
            }

            InvestmentDefinition inv = BuildingDatabase.GetInvestment(type);
            int daysSince = state.totalDays - fief.lastInvestmentDay;
            if (daysSince < inv.cooldownDays)
            {
                int remaining = inv.cooldownDays - daysSince;
                reason = $"Investment on cooldown ({remaining} days remaining).";
                return false;
            }
            if (lord.gold < inv.cost)
            {
                reason = $"Requires {inv.cost} uncia (have {(int)lord.gold}).";
                return false;
            }

            lord.gold -= inv.cost;
            fief.lastInvestmentDay = state.totalDays;
            fief.prosperity = ClampFloat(fief.prosperity + inv.prosperityDelta, 0f, 100f);
            fief.development = ClampFloat(fief.development + inv.developmentDelta, 0f, 100f);
            fief.loyalty = ClampFloat(fief.loyalty + inv.loyaltyDelta, 0f, 100f);
            fief.maxGarrison = BuildingDatabase.ComputeFiefMaxGarrison(fief);
            if (inv.garrisonDelta > 0)
                fief.garrisonStrength = Math.Min(fief.maxGarrison, fief.garrisonStrength + inv.garrisonDelta);

            CongiaFiefDef fDef = world.GetFief(fiefId);
            string fname = fDef != null ? fDef.DisplayName : $"Fief #{fiefId}";
            if (lord.isPlayer)
                state.AddLog("Economy", $"Funded {inv.displayName} in {fname} ({inv.cost} uncia).", fiefId);

            reason = $"Completed {inv.displayName} in {fname}.";
            return true;
        }

        public static bool SetTaxPolicy(
            CampaignState state,
            int lordId,
            int fiefId,
            TaxPolicy policy,
            out string reason)
        {
            reason = null;
            if (state == null)
            {
                reason = "Invalid campaign state.";
                return false;
            }

            FiefState fief = state.GetFief(fiefId);
            if (fief == null)
            {
                reason = "Fief not found.";
                return false;
            }
            if (!DynastySystem.CanManageFief(state, lordId, fief))
            {
                reason = "You do not own or co-govern this fief.";
                return false;
            }
            if (fief.IsOccupied)
            {
                reason = "Cannot adjust taxes while occupied.";
                return false;
            }

            fief.taxPolicy = policy;
            reason = $"Tax policy set to {policy}.";
            return true;
        }

        public static bool ToggleSteward(CampaignState state, int lordId, int fiefId, bool enabled)
        {
            if (state == null) return false;
            FiefState fief = state.GetFief(fiefId);
            if (fief == null || !DynastySystem.CanManageFief(state, lordId, fief)) return false;
            fief.stewardAutoManage = enabled;
            return true;
        }

        // ----------------------------------------------------------------
        // Recruitment, Warhost Reinforcement & Garrison Transfer
        // ----------------------------------------------------------------

        public static bool CanRecruitOrReinforceAtFief(
            CampaignState state,
            int lordId,
            int fiefId,
            out float royaltyRate,
            out string blockReason)
        {
            royaltyRate = 0f;
            blockReason = null;

            if (state == null)
            {
                blockReason = "Invalid campaign state.";
                return false;
            }

            LordState lord = state.GetLord(lordId);
            FiefState fief = state.GetFief(fiefId);
            if (lord == null || fief == null)
            {
                blockReason = "Invalid lord or fief.";
                return false;
            }

            if (fief.IsOccupied || (fief.siege != null && fief.siege.active))
            {
                blockReason = "Cannot recruit or reinforce in an occupied or besieged fief.";
                return false;
            }

            int hostKingdomId = fief.EffectiveControllerKingdomId;
            if (DynastySystem.CanManageFief(state, lordId, fief) || hostKingdomId == lord.kingdomId)
            {
                royaltyRate = 0f;
                return true;
            }

            return DiplomacyTradeSystem.CanRecruitAtForeignKingdom(
                state, lord.kingdomId, hostKingdomId, out royaltyRate, out blockReason);
        }

        public static int GetRecruitmentCost(
            CampaignState state,
            CongiaWorldBlueprint world,
            int lordId,
            int fiefId,
            SquadLoadout loadout,
            out bool unlocked,
            out string lockReason)
        {
            return GetRecruitmentCost(state, world, lordId, fiefId, loadout, out _, out unlocked, out lockReason);
        }

        public static int GetRecruitmentCost(
            CampaignState state,
            CongiaWorldBlueprint world,
            int lordId,
            int fiefId,
            SquadLoadout loadout,
            out int royaltyFee,
            out bool unlocked,
            out string lockReason)
        {
            royaltyFee = 0;
            unlocked = false;
            lockReason = null;

            if (state == null || world == null || loadout == null)
            {
                lockReason = "Invalid recruitment request.";
                return 0;
            }

            FiefState fief = state.GetFief(fiefId);
            if (fief == null)
            {
                lockReason = "Fief not found.";
                return 0;
            }

            SquadLoadout clean = loadout.Clone();
            EquipmentDatabase.SanitizeLoadout(clean);
            ComputedSquadStats stats = EquipmentDatabase.ComputeStats(clean);

            FiefBuildingBonuses b = BuildingDatabase.ComputeFiefBuildingBonuses(fief);

            // Check military building unlock gates
            if (clean.unitType == UnitType.Archers && !b.unlocksArchers)
            {
                lockReason = "Requires Archery Grounds (Lv 1+) in this fief.";
            }
            else if (clean.unitType == UnitType.Cavalry && !b.unlocksCavalry)
            {
                lockReason = "Requires Stables (Lv 1+) in this fief.";
            }
            else if (clean.armor == ArmorType.Heavy && !b.unlocksHeavyArmor)
            {
                lockReason = "Requires Barracks (Lv 2+) in this fief for Heavy Plate Armor.";
            }
            else if (clean.secondary == SecondaryType.BardedDestrier && fief.GetBuildingLevel(BuildingType.Stables) < 2)
            {
                lockReason = "Requires Stables (Lv 2+) in this fief for Barded Destriers.";
            }
            else
            {
                unlocked = true;
            }

            // Compute cost with strategic resource synergies (Metal & Mounts)
            float cost = Math.Max(60f, stats.goldCost);
            HashSet<StrategicGoodCategory> cats = GetLordStrategicCategories(state, world, lordId);

            bool usesHeavyMetal = clean.armor == ArmorType.Heavy ||
                                  clean.weapon == WeaponType.Polearm ||
                                  clean.weapon == WeaponType.Greataxe;
            if (usesHeavyMetal && cats.Contains(StrategicGoodCategory.Metal))
                cost *= 0.85f;

            bool usesMounts = clean.unitType == UnitType.Cavalry ||
                              clean.secondary == SecondaryType.LightSteed ||
                              clean.secondary == SecondaryType.Warhorse ||
                              clean.secondary == SecondaryType.BardedDestrier;
            if (usesMounts && cats.Contains(StrategicGoodCategory.Mounts))
                cost *= 0.80f;

            float marketGearMult = EconomySystem.ApplyRecruitmentMarketCostAndDrain(state, world, fiefId, clean.unitType, false);
            int baseCost = Math.Max(40, (int)Math.Round(cost * marketGearMult));

            if (CanRecruitOrReinforceAtFief(state, lordId, fiefId, out float royaltyRate, out _))
            {
                royaltyFee = royaltyRate > 0f ? (int)Math.Round(baseCost * royaltyRate) : 0;
            }
            return baseCost + royaltyFee;
        }

        public static int GetReinforcementCost(
            CampaignState state,
            int lordId,
            int fiefId,
            out int royaltyFee,
            out float missingRatio)
        {
            royaltyFee = 0;
            missingRatio = 0f;
            if (state == null) return 0;

            LordState lord = state.GetLord(lordId);
            if (lord == null || lord.army == null) return 0;

            missingRatio = Math.Max(0f, 1f - lord.army.commanderHpRatio);
            if (lord.army.squads != null)
            {
                for (int i = 0; i < lord.army.squads.Count; i++)
                {
                    CampaignSquadEntry sq = lord.army.squads[i];
                    if (sq != null && sq.hpRatio > 0.01f && sq.hpRatio < 1f)
                        missingRatio += (1f - sq.hpRatio);
                }
            }

            if (missingRatio <= 0.005f) return 0;

            int baseCost = Math.Max(15, (int)Math.Ceiling(missingRatio * 55f));
            if (CanRecruitOrReinforceAtFief(state, lordId, fiefId, out float royaltyRate, out _))
            {
                royaltyFee = royaltyRate > 0f ? (int)Math.Round(baseCost * royaltyRate) : 0;
            }
            return baseCost + royaltyFee;
        }

        public static bool RecruitSquad(
            CampaignState state,
            CongiaWorldBlueprint world,
            int lordId,
            int fiefId,
            SquadLoadout loadout,
            out string reason)
        {
            reason = null;
            if (state == null || world == null || loadout == null)
            {
                reason = "Invalid recruitment request.";
                return false;
            }

            LordState lord = state.GetLord(lordId);
            FiefState fief = state.GetFief(fiefId);
            if (lord == null || fief == null)
            {
                reason = "Invalid lord or fief.";
                return false;
            }
            if (!CanRecruitOrReinforceAtFief(state, lordId, fiefId, out _, out string accessReason))
            {
                reason = accessReason;
                return false;
            }

            if (lord.army == null) lord.army = new CampaignArmyState();
            if (lord.army.squads == null) lord.army.squads = new List<CampaignSquadEntry>();

            if (!lord.isPlayer)
            {
                int cap = BuildingDatabase.GetRankSquadCap(lord.rank);
                if (lord.army.squads.Count >= cap)
                {
                    reason = $"Warhost is at maximum capacity ({cap} squads for rank {lord.rank}).";
                    return false;
                }
            }

            int cost = GetRecruitmentCost(state, world, lordId, fiefId, loadout, out int royaltyFee, out bool unlocked, out string lockReason);
            if (!unlocked)
            {
                reason = lockReason;
                return false;
            }
            if (lord.gold < cost)
            {
                reason = $"Requires {cost} uncia (have {(int)lord.gold}).";
                return false;
            }

            SquadLoadout clean = loadout.Clone();
            if (clean.unitType == UnitType.Commander)
                clean.unitType = UnitType.Infantry;
            EquipmentDatabase.SanitizeLoadout(clean);
            EconomySystem.ApplyRecruitmentMarketCostAndDrain(state, world, fiefId, clean.unitType, true);
            if (string.IsNullOrWhiteSpace(clean.squadName))
                clean.squadName = EquipmentDatabase.GetUnitClassLabel(clean.unitType);

            int hostKingdomId = fief.EffectiveControllerKingdomId;
            FiefBuildingBonuses townBonuses = BuildingDatabase.ComputeFiefBuildingBonuses(fief);
            var entry = new CampaignSquadEntry
            {
                loadout = clean,
                hpRatio = 1f,
                originFiefId = fiefId,
                originKingdomId = hostKingdomId
            };
            if (clean.unitType == UnitType.Infantry)
            {
                entry.weaponDamageBonusPct = townBonuses.weaponDamageBonusPct;
                entry.armorBonusPct = townBonuses.armorBonusPct;
            }
            else if (clean.unitType == UnitType.Archers)
            {
                entry.rangedDamageBonusPct = townBonuses.rangedDamageBonusPct;
                entry.rangedRangeBonusPct = townBonuses.rangedRangeBonusPct;
            }
            else if (clean.unitType == UnitType.Cavalry)
            {
                entry.cavalrySpeedBonusPct = townBonuses.cavalrySpeedBonusPct;
                entry.courierSpeedBonusPct = townBonuses.courierSpeedBonusPct;
            }

            // Additively stack host kingdom's pure-positive troop specialty
            NationSpecialtyDatabase.ApplySpecialtyToSquadEntry(entry, hostKingdomId);

            lord.gold -= cost;
            if (royaltyFee > 0)
            {
                KingdomState hostKingdom = state.GetKingdom(hostKingdomId);
                if (hostKingdom != null)
                    hostKingdom.treasury += royaltyFee;
            }
            lord.army.squads.Add(entry);
            RegimentRecord reg = RegimentEngine.AssignNewRegiment(state, world, lord, entry, fiefId, hostKingdomId);
            LogisticsSystem.EnsureInitialized(lord.army);

            string displayUnit = reg != null ? reg.DisplayName : clean.squadName;
            string royaltyNote = royaltyFee > 0 ? $" (incl. {royaltyFee}u royalty)" : string.Empty;
            if (lord.isPlayer)
            {
                CongiaFiefDef fDef = world.GetFief(fiefId);
                string fname = fDef != null ? fDef.DisplayName : $"Fief #{fiefId}";
                state.AddLog("Military", $"Recruited {displayUnit} in {fname} for {cost} uncia{royaltyNote}.", fiefId);
            }

            reason = $"Recruited {displayUnit} for {cost} uncia{royaltyNote}.";
            return true;
        }

        public static bool ReinforceWarhost(CampaignState state, int lordId, int fiefId, out string reason)
        {
            reason = null;
            if (state == null)
            {
                reason = "Invalid campaign state.";
                return false;
            }

            LordState lord = state.GetLord(lordId);
            FiefState fief = state.GetFief(fiefId);
            if (lord == null || fief == null)
            {
                reason = "Invalid lord or fief.";
                return false;
            }
            if (!CanRecruitOrReinforceAtFief(state, lordId, fiefId, out _, out string accessReason))
            {
                reason = accessReason;
                return false;
            }
            if (lord.army == null)
            {
                reason = "No active warhost.";
                return false;
            }

            int cost = GetReinforcementCost(state, lordId, fiefId, out int royaltyFee, out float missingRatio);
            if (missingRatio <= 0.005f)
            {
                reason = "Warhost is already at full strength.";
                return false;
            }

            if (lord.gold < cost)
            {
                reason = $"Requires {cost} uncia to reinforce wounded squads (have {(int)lord.gold}).";
                return false;
            }

            lord.gold -= cost;
            if (royaltyFee > 0)
            {
                KingdomState hostKingdom = state.GetKingdom(fief.EffectiveControllerKingdomId);
                if (hostKingdom != null)
                    hostKingdom.treasury += royaltyFee;
            }

            lord.army.commanderHpRatio = 1f;
            if (lord.army.squads != null)
            {
                for (int i = 0; i < lord.army.squads.Count; i++)
                {
                    CampaignSquadEntry sq = lord.army.squads[i];
                    if (sq != null && sq.hpRatio > 0.01f && sq.hpRatio < 1f)
                    {
                        float oldHp = sq.hpRatio;
                        sq.hpRatio = 1f;
                        RegimentEngine.ApplyReinforcementDilution(sq, oldHp, 1f);
                    }
                }
            }
            lord.army.morale = Math.Min(100, lord.army.morale + 10);

            string royaltyNote = royaltyFee > 0 ? $" (incl. {royaltyFee}u royalty)" : string.Empty;
            reason = $"Warhost reinforced to full strength for {cost} uncia{royaltyNote}.";
            return true;
        }

        public static bool TransferGarrison(
            CampaignState state,
            int lordId,
            int fiefId,
            int amount,
            out string reason)
        {
            reason = null;
            if (state == null)
            {
                reason = "Invalid campaign state.";
                return false;
            }
            if (amount == 0)
            {
                reason = "Transfer amount must be non-zero.";
                return false;
            }

            LordState lord = state.GetLord(lordId);
            FiefState fief = state.GetFief(fiefId);
            if (lord == null || fief == null)
            {
                reason = "Invalid lord or fief.";
                return false;
            }
            if (!DynastySystem.CanManageFief(state, lordId, fief))
            {
                reason = "You do not own or co-govern this fief.";
                return false;
            }
            if (fief.IsOccupied || (fief.siege != null && fief.siege.active))
            {
                reason = "Cannot transfer garrison while occupied or besieged.";
                return false;
            }

            fief.maxGarrison = BuildingDatabase.ComputeFiefMaxGarrison(fief);

            if (amount > 0)
            {
                int room = Math.Max(0, fief.maxGarrison - fief.garrisonStrength);
                if (room <= 0)
                {
                    reason = "Garrison is already at maximum capacity.";
                    return false;
                }
                int toAdd = Math.Min(amount, room);
                int cost = toAdd * 2;
                if (lord.gold < cost)
                {
                    reason = $"Requires {cost} uncia to muster {toAdd} garrison troops (have {(int)lord.gold}).";
                    return false;
                }

                lord.gold -= cost;
                fief.garrisonStrength += toAdd;
                reason = $"Mustered {toAdd} garrison troops for {cost} uncia ({fief.garrisonStrength}/{fief.maxGarrison}).";
                return true;
            }
            else
            {
                const int minGarrison = 20;
                int removable = Math.Max(0, fief.garrisonStrength - minGarrison);
                if (removable <= 0)
                {
                    reason = $"Garrison cannot be drawn below {minGarrison} defenders.";
                    return false;
                }
                int toRemove = Math.Min(-amount, removable);
                fief.garrisonStrength -= toRemove;

                // Channel withdrawn troops into wounded warhost squads first, refunding unused value
                float healPool = toRemove * 0.005f;
                if (lord.army != null && lord.army.squads != null)
                {
                    for (int i = 0; i < lord.army.squads.Count && healPool > 0.001f; i++)
                    {
                        CampaignSquadEntry sq = lord.army.squads[i];
                        if (sq == null || sq.hpRatio <= 0.01f || sq.hpRatio >= 1f) continue;
                        float oldHp = sq.hpRatio;
                        float needed = 1f - oldHp;
                        float used = Math.Min(needed, healPool);
                        sq.hpRatio = oldHp + used;
                        RegimentEngine.ApplyReinforcementDilution(sq, oldHp, sq.hpRatio);
                        healPool -= used;
                    }
                }

                int stipend = Math.Max(0, (int)Math.Round(toRemove * 0.5f));
                lord.gold += stipend;
                reason = $"Withdrew {toRemove} garrison troops (garrison {fief.garrisonStrength}/{fief.maxGarrison}).";
                return true;
            }
        }

    }
}
