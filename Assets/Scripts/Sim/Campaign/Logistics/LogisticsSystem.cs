using System;

namespace WarGame.Campaign
{
    /// <summary>
    /// Pure-C# (ECall-free) campaign logistics system handling army supply reserves,
    /// daily consumption scaled by soldier headcount (0 while stationed in a city/fief),
    /// starvation attrition/morale penalties, purchasing supplies at friendly or trade-pact fiefs,
    /// and plundering hostile territories at war.
    /// </summary>
    public static class LogisticsSystem
    {
        public const int CommanderGuardSoldiers = 12;
        public const int InfantrySoldiersPerSquad = 40;
        public const int ArchersSoldiersPerSquad = 32;
        public const int CavalrySoldiersPerSquad = 24;

        public const float DailySupplyPerSoldier = 0.05f;
        public const float CapacityPerSoldier = 1.25f;
        public const float MinMaxSupplies = 100f;

        public const float BaseSupplyUnitPrice = 1.5f;
        public const float GranaryPriceDiscountPct = 0.10f;
        public const float ForeignTreasurySharePct = 0.50f;

        public const int ZeroSupplyMoralePenaltyPerDay = 6;
        public const float ZeroSupplyAttritionRatioPerDay = 0.04f;
        public const int MinMoraleFromStarvation = 10;
        public const float MinSquadHpFromStarvation = 0.05f;
        public const float MinCommanderHpFromStarvation = 0.15f;

        public const int PlunderCooldownDays = 14;
        public const float PlunderLoyaltyPenalty = 12f;
        public const float PlunderProsperityPenalty = 4f;
        public const float PlunderBaseSupplyYield = 35f;
        public const float PlunderBaseGoldLoot = 45f;
        public const float PlunderAdjacencyRadius = 4.5f;

        public static int GetSoldierCount(CampaignArmyState army)
        {
            if (army == null) return 0;

            int total = 0;
            if (army.commander != null && army.commanderHpRatio > 0.01f)
            {
                float ratio = Clamp01(army.commanderHpRatio);
                total += Math.Max(1, (int)Math.Round(CommanderGuardSoldiers * ratio));
            }

            if (army.squads != null)
            {
                for (int i = 0; i < army.squads.Count; i++)
                {
                    CampaignSquadEntry sq = army.squads[i];
                    if (sq == null || sq.loadout == null || sq.hpRatio <= 0.01f)
                        continue;

                    int baseCount = GetBaseSoldiersForUnitType(sq.loadout.unitType);
                    float ratio = Clamp01(sq.hpRatio);
                    total += Math.Max(1, (int)Math.Round(baseCount * ratio));
                }
            }

            return total;
        }

        public static int GetBaseSoldiersForUnitType(UnitType unitType)
        {
            switch (unitType)
            {
                case UnitType.Commander: return CommanderGuardSoldiers;
                case UnitType.Archers: return ArchersSoldiersPerSquad;
                case UnitType.Cavalry: return CavalrySoldiersPerSquad;
                default: return InfantrySoldiersPerSquad;
            }
        }

        public static float ComputeMaxSupplies(CampaignArmyState army)
        {
            int soldiers = GetSoldierCount(army);
            float scaled = (float)Math.Ceiling(soldiers * CapacityPerSoldier);
            return Math.Max(MinMaxSupplies, scaled);
        }

        public static void SeedStartingSupplies(CampaignArmyState army)
        {
            if (army == null) return;
            float cap = ComputeMaxSupplies(army);
            army.maxSupplies = cap;
            army.supplies = cap;
        }

        public static void EnsureInitialized(CampaignArmyState army)
        {
            if (army == null) return;

            float requiredCap = ComputeMaxSupplies(army);
            if (army.maxSupplies <= 0.01f)
            {
                army.maxSupplies = requiredCap;
                army.supplies = requiredCap;
                return;
            }

            if (army.maxSupplies < requiredCap)
                army.maxSupplies = requiredCap;

            if (army.supplies < 0f)
                army.supplies = 0f;
            else if (army.supplies > army.maxSupplies)
                army.supplies = army.maxSupplies;
        }

        public static bool IsStationedInCity(CampaignState state, CongiaWorldBlueprint world, LordState lord, out int fiefId)
        {
            return CampaignArmySystem.IsStationedInCity(state, world, lord, out fiefId);
        }

        public static float ComputeDailyConsumption(CampaignState state, CongiaWorldBlueprint world, LordState lord)
        {
            if (lord == null || lord.army == null) return 0f;
            if (lord.army.rebuildDaysRemaining > 0f) return 0f;

            if (IsStationedInCity(state, world, lord, out _))
                return 0f;

            int soldiers = GetSoldierCount(lord.army);
            return soldiers * DailySupplyPerSoldier;
        }

        public static float ComputeDaysRemaining(CampaignState state, CongiaWorldBlueprint world, LordState lord)
        {
            if (lord == null || lord.army == null) return 0f;
            EnsureInitialized(lord.army);

            float consumption = ComputeDailyConsumption(state, world, lord);
            if (consumption <= 0.0001f) return float.PositiveInfinity;
            return lord.army.supplies / consumption;
        }

        public static void DailyTick(CampaignState state, CongiaWorldBlueprint world)
        {
            if (state == null || state.lords == null) return;
            if (state.hasActiveEncounter) return;

            for (int i = 0; i < state.lords.Count; i++)
            {
                LordState lord = state.lords[i];
                if (lord == null || lord.army == null) continue;
                if (lord.army.rebuildDaysRemaining > 0f) continue;

                CampaignArmyState army = lord.army;
                EnsureInitialized(army);

                float consumption = ComputeDailyConsumption(state, world, lord);
                if (consumption <= 0.0001f)
                    continue;

                float prevSupplies = army.supplies;
                army.supplies = Math.Max(0f, army.supplies - consumption);

                if (army.supplies <= 0.001f)
                {
                    army.supplies = 0f;
                    ApplyStarvationPenalty(state, lord, prevSupplies > 0.001f);
                }
            }
        }

        public static bool CanBuySuppliesAtFief(
            CampaignState state,
            CongiaWorldBlueprint world,
            int lordId,
            int fiefId,
            out float unitPrice,
            out string reason)
        {
            unitPrice = BaseSupplyUnitPrice;
            reason = null;

            if (state == null)
            {
                reason = "Campaign state unavailable.";
                return false;
            }

            LordState lord = state.GetLord(lordId);
            if (lord == null || lord.army == null)
            {
                reason = "Lord army not found.";
                return false;
            }

            FiefState fief = state.GetFief(fiefId);
            if (fief == null)
            {
                reason = "Target fief not found.";
                return false;
            }

            EnsureInitialized(lord.army);

            CongiaFiefDef fDef = world != null ? world.GetFief(fiefId) : null;
            string fName = fDef != null ? fDef.DisplayName : $"Fief #{fiefId}";

            if (lord.army.isAtSea || lord.army.isMoving)
            {
                reason = "Army must be halted at the fief to buy supplies.";
                return false;
            }

            bool atFief = lord.army.currentFiefId == fiefId ||
                          (fDef != null && Distance2D(lord.army.worldX, lord.army.worldY, fDef.worldX, fDef.worldY) <= CampaignArmySystem.SiegeInitiationRadius + 0.5f);
            if (!atFief)
            {
                reason = $"Army must be at {fName} to buy supplies.";
                return false;
            }

            if (fief.siege != null && fief.siege.active)
            {
                reason = $"Cannot buy supplies at {fName} while it is under siege.";
                return false;
            }

            int controllerId = fief.EffectiveControllerKingdomId;
            KingdomState controller = state.GetKingdom(controllerId);
            string controllerName = controller != null ? controller.name : $"Kingdom #{controllerId}";

            if (controllerId != lord.kingdomId)
            {
                if (DiplomacyTradeSystem.AreAtWar(state, lord.kingdomId, controllerId))
                {
                    reason = $"Cannot buy supplies at {fName}: at war with {controllerName}.";
                    return false;
                }

                DiplomaticStance stance = DiplomacyTradeSystem.GetRelation(state, lord.kingdomId, controllerId);
                bool isAllied = stance == DiplomaticStance.Ally ||
                                stance == DiplomaticStance.Suzerain ||
                                stance == DiplomaticStance.Vassal;

                if (!isAllied && !DiplomacyTradeSystem.HasActiveTradeAgreement(state, lord.kingdomId, controllerId))
                {
                    reason = $"Cannot buy supplies at {fName}: no active trade agreement with {controllerName}.";
                    return false;
                }
            }

            float price = BaseSupplyUnitPrice;
            if (fief.HasBuilding(BuildingType.Granary))
            {
                price *= (1f - GranaryPriceDiscountPct);
            }
            int farmStockBonus = BuildingDatabase.ComputeFiefBuildingBonuses(fief).supplyStockBonus;
            if (farmStockBonus > 0)
            {
                float farmDiscount = Math.Min(0.25f, farmStockBonus * 0.0005f);
                price *= (1f - farmDiscount);
            }

            if (controllerId != lord.kingdomId)
            {
                float tariff = DiplomacyTradeSystem.GetEffectiveTariff(state, lord.kingdomId, controllerId, out bool embargoed);
                if (embargoed)
                {
                    reason = $"Cannot buy supplies at {fName}: trade embargo in force with {controllerName}.";
                    return false;
                }
                price *= (1f + Math.Max(0f, tariff));
            }

            unitPrice = (float)Math.Round(price, 2);

            if (lord.army.supplies >= lord.army.maxSupplies - 0.01f)
            {
                reason = "Army supplies are already full.";
                return false;
            }

            return true;
        }

        public static bool BuySupplies(
            CampaignState state,
            CongiaWorldBlueprint world,
            int lordId,
            int fiefId,
            float requestedAmount,
            out float purchasedAmount,
            out float totalCost,
            out string reason)
        {
            purchasedAmount = 0f;
            totalCost = 0f;

            if (!CanBuySuppliesAtFief(state, world, lordId, fiefId, out float unitPrice, out reason))
                return false;

            LordState lord = state.GetLord(lordId);
            FiefState fief = state.GetFief(fiefId);
            CampaignArmyState army = lord.army;

            float space = Math.Max(0f, army.maxSupplies - army.supplies);
            float desired = requestedAmount <= 0f ? space : Math.Min(requestedAmount, space);
            if (desired <= 0.01f)
            {
                reason = "Army supplies are already full.";
                return false;
            }

            float maxAffordable = unitPrice > 0.001f ? lord.gold / unitPrice : desired;
            float amount = Math.Min(desired, maxAffordable);
            if (amount < 1f && space >= 1f && maxAffordable < 1f)
            {
                reason = $"Not enough gold to buy supplies ({unitPrice:0.##} gold/unit).";
                return false;
            }
            if (amount <= 0.01f)
            {
                reason = "Not enough gold to buy supplies.";
                return false;
            }

            purchasedAmount = (float)Math.Round(amount, 1);
            totalCost = (float)Math.Round(purchasedAmount * unitPrice, 2);
            if (totalCost > lord.gold)
                totalCost = lord.gold;

            lord.gold = Math.Max(0f, lord.gold - totalCost);
            army.supplies = Math.Min(army.maxSupplies, army.supplies + purchasedAmount);

            int controllerId = fief.EffectiveControllerKingdomId;
            if (controllerId != lord.kingdomId)
            {
                KingdomState controller = state.GetKingdom(controllerId);
                if (controller != null)
                    controller.treasury += totalCost * ForeignTreasurySharePct;
            }

            CongiaFiefDef fDef = world != null ? world.GetFief(fiefId) : null;
            string fName = fDef != null ? fDef.DisplayName : $"Fief #{fiefId}";
            reason = $"Purchased {purchasedAmount:0.#} supplies at {fName} for {totalCost:0.#} gold.";

            if (lord.isPlayer)
                state.AddLog("Logistics", reason, fiefId);

            return true;
        }

        public static bool CanPlunderFief(
            CampaignState state,
            CongiaWorldBlueprint world,
            int lordId,
            int fiefId,
            out int cooldownRemainingDays,
            out string reason)
        {
            cooldownRemainingDays = 0;
            reason = null;

            if (state == null)
            {
                reason = "Campaign state unavailable.";
                return false;
            }

            LordState lord = state.GetLord(lordId);
            if (lord == null || lord.army == null)
            {
                reason = "Lord army not found.";
                return false;
            }

            FiefState fief = state.GetFief(fiefId);
            if (fief == null)
            {
                reason = "Target fief not found.";
                return false;
            }

            if (lord.army.isAtSea)
            {
                reason = "Cannot plunder while embarked at sea.";
                return false;
            }

            if (lord.army.isMoving)
            {
                reason = "Halt your army before plundering.";
                return false;
            }

            if (GetSoldierCount(lord.army) <= 0)
            {
                reason = "Army lacks able troops to plunder.";
                return false;
            }

            if (!CampaignArmySystem.IsHostileFiefForKingdom(state, lord.kingdomId, fief))
            {
                reason = "Can only plunder territories controlled by a kingdom at war with yours.";
                return false;
            }

            CongiaFiefDef fDef = world != null ? world.GetFief(fiefId) : null;
            string fName = fDef != null ? fDef.DisplayName : $"Fief #{fiefId}";

            if (!IsArmyInOrAdjacentToFief(world, lord.army, fiefId, fDef))
            {
                reason = $"Army must be in or adjacent to {fName} to plunder it.";
                return false;
            }

            int elapsed = state.totalDays - fief.lastPlunderedDay;
            if (elapsed < PlunderCooldownDays)
            {
                cooldownRemainingDays = PlunderCooldownDays - elapsed;
                reason = $"{fName} was recently plundered ({cooldownRemainingDays}d cooldown remaining).";
                return false;
            }

            return true;
        }

        public static bool PlunderFief(
            CampaignState state,
            CongiaWorldBlueprint world,
            int lordId,
            int fiefId,
            out float gainedSupplies,
            out float gainedGold,
            out string reason)
        {
            gainedSupplies = 0f;
            gainedGold = 0f;

            if (!CanPlunderFief(state, world, lordId, fiefId, out _, out reason))
                return false;

            LordState lord = state.GetLord(lordId);
            FiefState fief = state.GetFief(fiefId);
            CampaignArmyState army = lord.army;
            EnsureInitialized(army);

            float tierMult = GetTierPlunderMultiplier(fief.tier);
            float prospFactor = 0.6f + Math.Max(0f, Math.Min(100f, fief.prosperity)) / 100f * 0.8f;
            float granaryBonus = 1f + fief.GetBuildingLevel(BuildingType.Granary) * 0.2f;

            float rawSupplies = PlunderBaseSupplyYield * tierMult * prospFactor * granaryBonus;
            float space = Math.Max(0f, army.maxSupplies - army.supplies);
            gainedSupplies = (float)Math.Round(Math.Min(rawSupplies, space), 1);
            gainedGold = (float)Math.Round(PlunderBaseGoldLoot * tierMult * prospFactor, 1);

            army.supplies = Math.Min(army.maxSupplies, army.supplies + gainedSupplies);
            lord.gold += gainedGold;

            fief.lastPlunderedDay = state.totalDays;
            fief.loyalty = Math.Max(0f, fief.loyalty - PlunderLoyaltyPenalty);
            fief.prosperity = Math.Max(0f, fief.prosperity - PlunderProsperityPenalty);
            fief.AddWarContribution(lord.id, 10f);
            HouseCouncilAndManorEngine.ApplyManorSackDamage(state, fiefId);

            CongiaFiefDef fDef = world != null ? world.GetFief(fiefId) : null;
            string fName = fDef != null ? fDef.DisplayName : $"Fief #{fiefId}";
            reason = $"Plundered {fName}: +{gainedSupplies:0.#} supplies, +{gainedGold:0.#} gold.";

            if (lord.isPlayer)
                state.AddLog("Logistics", reason, fiefId);

            return true;
        }

        private static bool IsArmyInOrAdjacentToFief(
            CongiaWorldBlueprint world,
            CampaignArmyState army,
            int targetFiefId,
            CongiaFiefDef targetDef)
        {
            if (army == null) return false;
            if (army.currentFiefId == targetFiefId)
                return true;

            if (world != null && army.currentFiefId > 0)
            {
                CongiaFiefDef curDef = world.GetFief(army.currentFiefId);
                if (curDef != null &&
                    (curDef.IsLandNeighbor(targetFiefId) || curDef.IsRoadNeighbor(targetFiefId) || curDef.IsSeaNeighbor(targetFiefId)))
                    return true;
            }

            if (targetDef != null &&
                (targetDef.IsLandNeighbor(army.currentFiefId) || targetDef.IsRoadNeighbor(army.currentFiefId) || targetDef.IsSeaNeighbor(army.currentFiefId)))
                return true;

            if (targetDef != null && Distance2D(army.worldX, army.worldY, targetDef.worldX, targetDef.worldY) <= PlunderAdjacencyRadius)
                return true;

            return false;
        }

        private static void ApplyStarvationPenalty(CampaignState state, LordState lord, bool justRanOut)
        {
            CampaignArmyState army = lord.army;
            army.morale = Math.Max(MinMoraleFromStarvation, army.morale - ZeroSupplyMoralePenaltyPerDay);

            if (army.commander != null && army.commanderHpRatio > 0.01f)
            {
                army.commanderHpRatio = Math.Max(MinCommanderHpFromStarvation, army.commanderHpRatio - ZeroSupplyAttritionRatioPerDay * 0.5f);
            }

            if (army.squads != null)
            {
                for (int s = 0; s < army.squads.Count; s++)
                {
                    CampaignSquadEntry sq = army.squads[s];
                    if (sq == null || sq.loadout == null || sq.hpRatio <= 0.01f) continue;
                    sq.hpRatio = Math.Max(MinSquadHpFromStarvation, sq.hpRatio - ZeroSupplyAttritionRatioPerDay);
                }
            }

            if (lord.isPlayer && (justRanOut || state.totalDays % 5 == 0))
            {
                state.AddLog(
                    "Logistics",
                    "Your warhost is out of supplies! Troops suffer starvation attrition and morale loss.",
                    army.currentFiefId);
            }
        }

        private static float GetTierPlunderMultiplier(FiefTier tier)
        {
            switch (tier)
            {
                case FiefTier.Capital: return 1.6f;
                case FiefTier.City: return 1.35f;
                case FiefTier.Town: return 1.1f;
                default: return 0.85f;
            }
        }

        private static float Distance2D(float ax, float ay, float bx, float by)
        {
            float dx = ax - bx;
            float dy = ay - by;
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }

        private static float Clamp01(float v)
        {
            if (v < 0f) return 0f;
            if (v > 1f) return 1f;
            return v;
        }
    }
}
