using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    public struct FiefEconomyBreakdown
    {
        public float taxIncome;
        public float tradeIncome;
        public float charterIncome;
        public float crownTithe;
        public float garrisonUpkeep;
        public float netLordIncome;
        public float loyaltyDelta;
        public float prosperityDelta;
        public float constructionDiscountPct;
        public float recruitDiscountPct;

        public float GrossIncome => taxIncome + tradeIncome + charterIncome;
    }

    /// <summary>
    /// Pure-C# (ECall-free) fief economy, construction, garrison regeneration, army healing,
    /// recruitment, investments, tax policy, and Steward AI system.
    /// </summary>
    public static class FiefGovernanceSystem
    {
        public const float PlayerStewardGoldReserve = 350f;
        public const float AiStewardGoldThreshold = 420f;
        public const int StewardIntervalDays = 10;

        // ----------------------------------------------------------------
        // Strategic Resource Synergies & Economy Queries
        // ----------------------------------------------------------------

        public static HashSet<StrategicGoodCategory> GetLordStrategicCategories(
            CampaignState state,
            CongiaWorldBlueprint world,
            int lordId)
        {
            var categories = new HashSet<StrategicGoodCategory>();
            if (state == null || world == null || lordId <= 0)
                return categories;

            if (state.fiefs != null)
            {
                for (int i = 0; i < state.fiefs.Count; i++)
                {
                    FiefState f = state.fiefs[i];
                    if (f == null || f.ownerLordId != lordId || f.IsOccupied) continue;

                    CongiaFiefDef def = world.GetFief(f.fiefId);
                    if (def == null || def.localGoodIds == null) continue;

                    for (int g = 0; g < def.localGoodIds.Length; g++)
                    {
                        CongiaGoodDef good = world.GetGood(def.localGoodIds[g]);
                        if (good == null) continue;
                        StrategicGoodCategory cat = good.GetCategory();
                        if (cat != StrategicGoodCategory.None)
                            categories.Add(cat);
                    }
                }
            }

            if (state.tradeCharters != null)
            {
                for (int i = 0; i < state.tradeCharters.Count; i++)
                {
                    LordTradeCharter ch = state.tradeCharters[i];
                    if (ch == null || !ch.isActive || ch.lordId != lordId) continue;

                    if (ch.strategicCategory != StrategicGoodCategory.None)
                    {
                        categories.Add(ch.strategicCategory);
                    }
                    else
                    {
                        CongiaGoodDef good = world.GetGood(ch.goodId);
                        if (good != null)
                        {
                            StrategicGoodCategory cat = good.GetCategory();
                            if (cat != StrategicGoodCategory.None)
                                categories.Add(cat);
                        }
                    }
                }
            }

            return categories;
        }

        public static FiefEconomyBreakdown ComputeFiefMonthlyEconomy(
            CampaignState state,
            CongiaWorldBlueprint world,
            FiefState fief)
        {
            var econ = new FiefEconomyBreakdown();
            if (state == null || world == null || fief == null)
                return econ;

            CongiaFiefDef fDef = world.GetFief(fief.fiefId);
            KingdomState kingdom = state.GetKingdom(fief.ownerKingdomId);
            LordState owner = state.GetLord(fief.ownerLordId);
            FiefBuildingBonuses b = BuildingDatabase.ComputeFiefBuildingBonuses(fief);
            HashSet<StrategicGoodCategory> lordCats = GetLordStrategicCategories(state, world, fief.ownerLordId);

            bool hasFood = lordCats.Contains(StrategicGoodCategory.Food);
            bool hasConstruction = lordCats.Contains(StrategicGoodCategory.Construction);
            bool hasMetal = lordCats.Contains(StrategicGoodCategory.Metal);
            bool hasMounts = lordCats.Contains(StrategicGoodCategory.Mounts);
            bool hasLuxury = lordCats.Contains(StrategicGoodCategory.Luxury);
            bool hasNaval = lordCats.Contains(StrategicGoodCategory.Naval);
            bool hasSupply = lordCats.Contains(StrategicGoodCategory.Supply);

            econ.constructionDiscountPct = hasConstruction ? 0.20f : 0f;
            econ.recruitDiscountPct = (hasMetal ? 0.15f : 0f) + (hasMounts ? 0.10f : 0f);

            bool isOccupied = fief.IsOccupied;
            bool isBesieged = fief.siege != null && fief.siege.active;
            bool isMerchantRepublic = kingdom != null && kingdom.politicalSystem == PoliticalSystemType.MerchantRepublic;

            // Loyalty & prosperity monthly deltas
            float taxLoyalty = BuildingDatabase.GetTaxLoyaltyDelta(fief.taxPolicy);
            float loyaltyReversion = fief.loyalty < 65f ? 1.5f : (fief.loyalty > 85f ? -0.75f : 0f);
            econ.loyaltyDelta = taxLoyalty
                                + (b.loyaltyBonus * 0.25f)
                                + loyaltyReversion
                                - (isOccupied ? 6.0f : 0f)
                                - (isBesieged ? 4.0f : 0f);

            float taxProspPenalty = fief.taxPolicy == TaxPolicy.Extortionate ? 1.8f
                : (fief.taxPolicy == TaxPolicy.High ? 0.5f : 0f);
            econ.prosperityDelta = 0.4f
                                   + b.prosperityPerMonth
                                   + (hasFood ? 1.5f : 0f)
                                   - taxProspPenalty
                                   - (isOccupied ? 4.5f : 0f)
                                   - (isBesieged ? 3.5f : 0f);

            if (isOccupied)
            {
                // Occupied fiefs generate no revenue or garrison upkeep for their dispossessed owner
                return econ;
            }

            // 1. Tax Income
            float tierBase;
            switch (fief.tier)
            {
                case FiefTier.Capital: tierBase = 120f; break;
                case FiefTier.City: tierBase = 74f; break;
                case FiefTier.Town: tierBase = 42f; break;
                default: tierBase = 22f; break;
            }

            float baseEconomic = tierBase + fief.development * 0.55f + fief.prosperity * 0.45f;
            float taxRateMult = BuildingDatabase.GetTaxRate(fief.taxPolicy);
            float loyaltyEff = 0.55f + 0.45f * Clamp01(fief.loyalty / 100f);
            float siegePenalty = isBesieged ? 0.45f : 1.0f;

            econ.taxIncome = (baseEconomic + b.taxBonusFlat) * (1f + b.taxBonusPct) * taxRateMult * loyaltyEff * siegePenalty;

            // 2. Trade Income (scales with local goods, roads, water access, MarketHall/HarborWharf, and realm trade openness)
            int localGoodsCount = (fDef != null && fDef.localGoodIds != null) ? fDef.localGoodIds.Length : 0;
            int roadCount = (fDef != null && fDef.roadNeighbors != null) ? fDef.roadNeighbors.Length : 0;
            bool hasWater = fDef != null && fDef.HasWaterAccess;

            float baseTrade = (localGoodsCount * 8f)
                              + (fief.prosperity * 0.35f)
                              + (hasWater ? 12f : 0f)
                              + Math.Min(15f, roadCount * 3f);

            float tradeOpenness = ComputeKingdomTradeOpenness(state, kingdom);
            float navalMult = (hasNaval && fief.HasBuilding(BuildingType.HarborWharf)) ? 0.20f : 0f;
            float republicMult = isMerchantRepublic ? 1.20f : 1.0f;

            econ.tradeIncome = baseTrade * (1f + b.tradeBonusPct + navalMult) * tradeOpenness * republicMult * siegePenalty;

            // 3. Charter Income (active charters sourced from this fief, net of effective tariff/embargo)
            float charterSum = 0f;
            if (state.tradeCharters != null)
            {
                for (int i = 0; i < state.tradeCharters.Count; i++)
                {
                    LordTradeCharter ch = state.tradeCharters[i];
                    if (ch == null || !ch.isActive) continue;
                    if (ch.sourceFiefId != fief.fiefId || ch.lordId != fief.ownerLordId) continue;

                    float effectiveTariff = GetEffectiveTariffRate(state, fief.ownerKingdomId, ch.targetKingdomId, out bool embargoed);
                    if (embargoed) continue;

                    float profit = Math.Max(0f, ch.monthlyProfitEstimate) * (1f - effectiveTariff);
                    profit *= (1f + b.tradeBonusPct * 0.5f);
                    if (hasLuxury) profit *= 1.25f;
                    if (isMerchantRepublic) profit *= 1.20f;
                    charterSum += profit;
                }
            }
            econ.charterIncome = charterSum * siegePenalty;

            // 4. Crown Vassal Tithe (ruler keeps 100% of own demesne)
            if (owner != null && !owner.isRuler && kingdom != null)
            {
                float titheRate = ClampFloat(kingdom.vassalTaxRate, 0f, 0.50f);
                econ.crownTithe = (econ.taxIncome + econ.tradeIncome) * titheRate;
            }

            // 5. Garrison Upkeep
            float upkeepMult = hasSupply ? 0.85f : 1.0f;
            econ.garrisonUpkeep = fief.garrisonStrength * 0.08f * upkeepMult;

            // 6. Net Lord Income
            econ.netLordIncome = econ.taxIncome + econ.tradeIncome + econ.charterIncome - econ.crownTithe - econ.garrisonUpkeep;

            return econ;
        }

        public static float ComputeArmyMonthlyUpkeep(
            CampaignState state,
            CongiaWorldBlueprint world,
            LordState lord)
        {
            if (state == null || lord == null || lord.army == null || lord.army.squads == null)
                return 0f;

            HashSet<StrategicGoodCategory> cats = GetLordStrategicCategories(state, world, lord.id);
            float supplyMult = cats.Contains(StrategicGoodCategory.Supply) ? 0.85f : 1.0f;

            float upkeep = 0f;
            for (int i = 0; i < lord.army.squads.Count; i++)
            {
                CampaignSquadEntry sq = lord.army.squads[i];
                if (sq == null || sq.loadout == null || sq.hpRatio <= 0.01f) continue;
                ComputedSquadStats st = EquipmentDatabase.ComputeStats(sq.loadout);
                upkeep += Math.Max(8f, st.goldCost * 0.08f);
            }

            return upkeep * supplyMult;
        }

        // ----------------------------------------------------------------
        // Daily & Monthly Simulation Ticks
        // ----------------------------------------------------------------

        public static void DailyTick(CampaignState state, CongiaWorldBlueprint world, Random rng)
        {
            if (state == null || world == null) return;
            if (rng == null) rng = new Random(state.seed + state.totalDays * 31);

            // Cache strategic categories per lord for this tick
            var foodLords = new HashSet<int>();
            if (state.lords != null)
            {
                for (int i = 0; i < state.lords.Count; i++)
                {
                    LordState l = state.lords[i];
                    if (l == null) continue;
                    var cats = GetLordStrategicCategories(state, world, l.id);
                    if (cats.Contains(StrategicGoodCategory.Food))
                        foodLords.Add(l.id);
                }
            }

            // 1. Advance construction & garrison regen across all fiefs
            if (state.fiefs != null)
            {
                for (int i = 0; i < state.fiefs.Count; i++)
                {
                    FiefState f = state.fiefs[i];
                    if (f == null) continue;

                    bool underSiege = f.siege != null && f.siege.active;
                    if (f.IsOccupied || underSiege)
                        continue;

                    // Advance active construction
                    if (f.hasActiveConstruction && f.activeConstruction != null)
                    {
                        f.activeConstruction.daysRemaining--;
                        if (f.activeConstruction.daysRemaining <= 0)
                        {
                            CompleteConstruction(state, world, f);
                        }
                    }

                    // Regenerate garrison toward maxGarrison (+25% with Food synergy)
                    f.maxGarrison = BuildingDatabase.ComputeFiefMaxGarrison(f);
                    if (f.garrisonStrength < f.maxGarrison)
                    {
                        float dailyGain = Math.Max(2f, f.maxGarrison / 60f);
                        if (foodLords.Contains(f.ownerLordId))
                            dailyGain *= 1.25f;
                        int add = Math.Max(1, (int)Math.Round(dailyGain));
                        f.garrisonStrength = Math.Min(f.maxGarrison, f.garrisonStrength + add);
                    }
                }
            }

            // 2. Tick AI rebuild timers, reform shattered AI hosts, heal stationed friendly armies & muster AI reinforcements
            if (state.lords != null)
            {
                bool aiMusterWindow = state.totalDays > 0 && state.totalDays % 5 == 0;
                for (int i = 0; i < state.lords.Count; i++)
                {
                    LordState lord = state.lords[i];
                    if (lord == null || lord.army == null) continue;

                    bool wasRebuilding = lord.army.rebuildDaysRemaining > 0f;
                    if (wasRebuilding)
                        lord.army.rebuildDaysRemaining = Math.Max(0f, lord.army.rebuildDaysRemaining - 1f);
                    bool justFinishedRebuild = wasRebuilding && lord.army.rebuildDaysRemaining <= 0f;

                    if (lord.army.isMoving || lord.army.isInSiege) continue;

                    FiefState curFief = state.GetFief(lord.army.currentFiefId);
                    if (curFief == null || curFief.IsOccupied) continue;
                    if (curFief.siege != null && curFief.siege.active) continue;
                    if (!IsFriendlyFiefForLord(state, lord, curFief)) continue;

                    bool hasMilitaryInfra = curFief.HasBuilding(BuildingType.Barracks) ||
                                            curFief.HasBuilding(BuildingType.Fortifications);
                    float healRate = hasMilitaryInfra ? 0.10f : 0.05f;

                    if (lord.army.commanderHpRatio < 1f)
                        lord.army.commanderHpRatio = Math.Min(1f, lord.army.commanderHpRatio + healRate);

                    if (lord.army.squads != null)
                    {
                        for (int s = 0; s < lord.army.squads.Count; s++)
                        {
                            CampaignSquadEntry sq = lord.army.squads[s];
                            if (sq != null && sq.hpRatio > 0.01f && sq.hpRatio < 1f)
                                sq.hpRatio = Math.Min(1f, sq.hpRatio + healRate);
                        }
                    }

                    if (lord.army.morale < 100)
                        lord.army.morale = Math.Min(100, lord.army.morale + 2);

                    // AI warhost reform & accelerated mustering so defeated AI returns with a real army
                    if (!lord.isPlayer && lord.army.rebuildDaysRemaining <= 0f)
                    {
                        int rankCap = BuildingDatabase.GetRankSquadCap(lord.rank);
                        int targetSize = lord.isRuler ? Math.Min(rankCap, 9) : Math.Min(rankCap, 7);
                        int activeSquads = lord.army.GetActiveSquadCount();

                        if (justFinishedRebuild && activeSquads < Math.Min(rankCap, 5))
                        {
                            ReformShatteredAiWarhost(state, world, lord, curFief, Math.Min(rankCap, 5));
                            activeSquads = lord.army.GetActiveSquadCount();
                        }

                        if (aiMusterWindow && activeSquads < targetSize && lord.gold > 180f)
                        {
                            List<FiefState> owned = state.GetFiefsOwnedByLord(lord.id);
                            int toRecruit = Math.Min(2, targetSize - activeSquads);
                            for (int r = 0; r < toRecruit && lord.gold > 180f; r++)
                            {
                                if (!TryAiRecruitSquad(state, world, lord, owned, rng))
                                    break;
                            }
                        }
                    }
                }
            }

            // 3. Run Steward AI every 10 days
            if (state.totalDays > 0 && state.totalDays % StewardIntervalDays == 0)
            {
                RunStewardAI(state, world, rng);
            }
        }

        public static void MonthlyTick(CampaignState state, CongiaWorldBlueprint world, Random rng)
        {
            if (state == null || world == null) return;
            if (rng == null) rng = new Random(state.seed + state.totalDays * 97);

            // 1. Process all fief monthly economics, tithes, population, prosperity, development, loyalty & unrest
            if (state.fiefs != null)
            {
                for (int i = 0; i < state.fiefs.Count; i++)
                {
                    FiefState f = state.fiefs[i];
                    if (f == null) continue;

                    FiefEconomyBreakdown econ = ComputeFiefMonthlyEconomy(state, world, f);
                    LordState owner = state.GetLord(f.ownerLordId);
                    KingdomState kingdom = state.GetKingdom(f.ownerKingdomId);

                    if (!f.IsOccupied)
                    {
                        if (owner != null)
                            owner.gold += econ.netLordIncome;

                        if (kingdom != null && econ.crownTithe > 0f)
                            kingdom.treasury += econ.crownTithe;
                    }

                    // Update prosperity, development, population, and loyalty
                    f.prosperity = ClampFloat(f.prosperity + econ.prosperityDelta, 5f, 100f);

                    if (!f.IsOccupied && f.prosperity >= 70f)
                        f.development = ClampFloat(f.development + 0.35f, 5f, 100f);
                    else if (f.IsOccupied)
                        f.development = ClampFloat(f.development - 0.25f, 5f, 100f);

                    if (!f.IsOccupied && (f.siege == null || !f.siege.active))
                    {
                        if (f.prosperity >= 55f)
                        {
                            int popGain = Math.Max(5, (int)Math.Round(f.population * 0.003f));
                            f.population += popGain;
                        }
                    }
                    else
                    {
                        int popLoss = Math.Max(5, (int)Math.Round(f.population * 0.006f));
                        f.population = Math.Max(200, f.population - popLoss);
                    }

                    f.loyalty = ClampFloat(f.loyalty + econ.loyaltyDelta, 0f, 100f);

                    // Minor tax unrest penalty if loyalty falls below 15
                    if (!f.IsOccupied && f.loyalty < 15f)
                    {
                        f.loyalty = 30f;
                        int garrisonLoss = Math.Max(15, f.garrisonStrength / 4);
                        f.garrisonStrength = Math.Max(10, f.garrisonStrength - garrisonLoss);
                        f.prosperity = Math.Max(5f, f.prosperity - 6f);

                        CongiaFiefDef fDef = world.GetFief(f.fiefId);
                        string fname = fDef != null ? fDef.DisplayName : $"Fief #{f.fiefId}";
                        if (owner != null && owner.isPlayer)
                        {
                            state.AddLog(
                                "Unrest",
                                $"Tax riots erupt in {fname}! Garrison lost {garrisonLoss} men; loyalty stabilized at 30.",
                                f.fiefId);
                        }
                    }

                    f.maxGarrison = BuildingDatabase.ComputeFiefMaxGarrison(f);
                    if (f.garrisonStrength > f.maxGarrison)
                        f.garrisonStrength = f.maxGarrison;
                }
            }

            // 2. Suzerain vassal tribute between kingdoms (10% of positive vassal treasury surplus)
            if (state.kingdoms != null)
            {
                for (int i = 0; i < state.kingdoms.Count; i++)
                {
                    KingdomState k = state.kingdoms[i];
                    if (k == null || k.suzerainKingdomId <= 0) continue;
                    KingdomState suzerain = state.GetKingdom(k.suzerainKingdomId);
                    if (suzerain == null || k.treasury <= 200f) continue;

                    float tribute = Math.Min(k.treasury - 200f, k.treasury * 0.06f);
                    if (tribute > 1f)
                    {
                        k.treasury -= tribute;
                        suzerain.treasury += tribute;
                    }
                }
            }

            // 3. Process per-lord army upkeep, Influence, Renown, ImperialMerit, and Rank promotion
            if (state.lords != null)
            {
                for (int i = 0; i < state.lords.Count; i++)
                {
                    LordState lord = state.lords[i];
                    if (lord == null) continue;

                    float armyUpkeep = ComputeArmyMonthlyUpkeep(state, world, lord);
                    lord.gold -= armyUpkeep;
                    if (lord.gold < 0f)
                    {
                        lord.gold = 0f;
                        if (lord.army != null)
                            lord.army.morale = Math.Max(20, lord.army.morale - 8);
                    }

                    List<FiefState> owned = state.GetFiefsOwnedByLord(lord.id);
                    int fiefCount = owned.Count;
                    int courthouseLevels = 0;
                    for (int f = 0; f < owned.Count; f++)
                    {
                        if (!owned[f].IsOccupied)
                            courthouseLevels += owned[f].GetBuildingLevel(BuildingType.Courthouse);
                    }

                    var cats = GetLordStrategicCategories(state, world, lord.id);
                    float luxuryInf = cats.Contains(StrategicGoodCategory.Luxury) ? 1.0f : 0f;

                    // Influence, Renown & Imperial Merit
                    lord.influence += 1.5f + fiefCount * 0.75f + (int)lord.rank * 0.6f + courthouseLevels * 0.8f + luxuryInf;
                    lord.renown += 0.5f + fiefCount * 0.25f + (lord.isRuler ? 1.0f : 0f);

                    KingdomState kingdom = state.GetKingdom(lord.kingdomId);
                    if (kingdom != null && kingdom.politicalSystem == PoliticalSystemType.ImperialBureaucracy)
                    {
                        lord.imperialMerit += 1.0f + fiefCount * 0.4f + courthouseLevels * 0.6f + (lord.isRuler ? 1.5f : 0f);
                    }

                    // Auto-update NobleRank
                    NobleRank expectedRank = BuildingDatabase.GetRankForFiefCount(fiefCount, lord.isRuler);
                    if (expectedRank != lord.rank)
                    {
                        NobleRank previous = lord.rank;
                        lord.rank = expectedRank;
                        if (lord.isPlayer)
                        {
                            PoliticalSystemType polSys = kingdom != null ? kingdom.politicalSystem : PoliticalSystemType.FeudalMonarchy;
                            string verb = expectedRank > previous ? "elevated" : "reduced";
                            string newTitle = CampaignEnumHelpers.GetRankTitle(expectedRank, polSys);
                            state.AddLog(
                                "Realm",
                                $"{lord.name} of {lord.houseName} has been {verb} to the rank of {newTitle} (Warhost cap: {BuildingDatabase.GetRankSquadCap(expectedRank)} squads).");
                        }
                    }

                    // AI replenishment & recruitment if under strength and wealthy
                    if (!lord.isPlayer && lord.gold > 480f && lord.army != null && !lord.army.isMoving && !lord.army.isInSiege)
                    {
                        TryAiRecruitSquad(state, world, lord, owned, rng);
                    }
                }
            }
        }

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
            if (fief.ownerLordId != lordId)
            {
                reason = "You do not own this fief.";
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

            int maxLv = def.MaxLevel;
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

            int finalCost = Math.Max(10, (int)Math.Round(stats.cost * discountMult));
            int finalDays = Math.Max(1, (int)Math.Round(stats.buildDays * discountMult));

            if (lord.gold < finalCost)
            {
                reason = $"Requires {finalCost} uncia (have {(int)lord.gold}).";
                return false;
            }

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
            if (fief.ownerLordId != lordId)
            {
                reason = "You do not own this fief.";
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
            if (fief.ownerLordId != lordId)
            {
                reason = "You do not own this fief.";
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
            if (fief.ownerLordId != lordId)
            {
                reason = "You do not own this fief.";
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
            if (fief == null || fief.ownerLordId != lordId) return false;
            fief.stewardAutoManage = enabled;
            return true;
        }

        // ----------------------------------------------------------------
        // Recruitment, Warhost Reinforcement & Garrison Transfer
        // ----------------------------------------------------------------

        public static int GetRecruitmentCost(
            CampaignState state,
            CongiaWorldBlueprint world,
            int lordId,
            int fiefId,
            SquadLoadout loadout,
            out bool unlocked,
            out string lockReason)
        {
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

            return Math.Max(40, (int)Math.Round(cost));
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
            if (fief.IsOccupied || (fief.siege != null && fief.siege.active))
            {
                reason = "Cannot recruit from an occupied or besieged fief.";
                return false;
            }
            if (fief.ownerLordId != lordId && fief.ownerKingdomId != lord.kingdomId)
            {
                reason = "You can only recruit in your own or allied kingdom fiefs.";
                return false;
            }

            if (lord.army == null) lord.army = new CampaignArmyState();
            if (lord.army.squads == null) lord.army.squads = new List<CampaignSquadEntry>();

            int cap = BuildingDatabase.GetRankSquadCap(lord.rank);
            if (lord.army.squads.Count >= cap)
            {
                reason = $"Warhost is at maximum capacity ({cap} squads for rank {lord.rank}).";
                return false;
            }

            int cost = GetRecruitmentCost(state, world, lordId, fiefId, loadout, out bool unlocked, out string lockReason);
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
            if (string.IsNullOrWhiteSpace(clean.squadName))
                clean.squadName = EquipmentDatabase.GetUnitClassLabel(clean.unitType);

            var newEntry = new CampaignSquadEntry
            {
                loadout = clean,
                hpRatio = 1f
            };
            StampRecruitOriginBonuses(newEntry, fief);

            lord.gold -= cost;
            lord.army.squads.Add(newEntry);

            if (lord.isPlayer)
            {
                CongiaFiefDef fDef = world.GetFief(fiefId);
                string fname = fDef != null ? fDef.DisplayName : $"Fief #{fiefId}";
                state.AddLog("Military", $"Recruited {clean.squadName} in {fname} for {cost} uncia.", fiefId);
            }

            reason = $"Recruited {clean.squadName} for {cost} uncia.";
            return true;
        }

        public static SquadOriginBonuses ComputeSquadOriginBonusesForFief(FiefState fief, SquadLoadout loadout)
        {
            var result = new SquadOriginBonuses();
            if (fief == null || loadout == null) return result;

            FiefBuildingBonuses b = BuildingDatabase.ComputeFiefBuildingBonuses(fief);
            result.courierSpeedBonusPct = b.courierSpeedBonusPct;

            if (loadout.unitType == UnitType.Infantry)
            {
                result.weaponDamageBonusPct = b.weaponDamageBonusPct;
                result.armorBonusPct = b.armorBonusPct;
            }
            else if (loadout.unitType == UnitType.Archers)
            {
                result.rangedDamageBonusPct = b.rangedDamageBonusPct;
                result.rangedRangeBonusPct = b.rangedRangeBonusPct;
            }
            else if (loadout.unitType == UnitType.Cavalry)
            {
                result.cavalrySpeedBonusPct = b.cavalrySpeedBonusPct;
                result.armorBonusPct = b.armorBonusPct;
                if (loadout.weapon == WeaponType.HorseBow)
                {
                    result.rangedDamageBonusPct = b.rangedDamageBonusPct;
                    result.rangedRangeBonusPct = b.rangedRangeBonusPct;
                }
                else
                {
                    result.weaponDamageBonusPct = b.weaponDamageBonusPct;
                }
            }

            return result;
        }

        public static void StampRecruitOriginBonuses(CampaignSquadEntry entry, FiefState fief)
        {
            if (entry == null || fief == null) return;
            entry.SetOriginBonuses(fief.fiefId, ComputeSquadOriginBonusesForFief(fief, entry.loadout));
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
            if (fief.IsOccupied || (fief.siege != null && fief.siege.active))
            {
                reason = "Cannot reinforce in an occupied or besieged fief.";
                return false;
            }
            if (fief.ownerLordId != lordId && fief.ownerKingdomId != lord.kingdomId)
            {
                reason = "Must reinforce at a friendly fief.";
                return false;
            }
            if (lord.army == null)
            {
                reason = "No active warhost.";
                return false;
            }

            float missingRatio = Math.Max(0f, 1f - lord.army.commanderHpRatio);
            if (lord.army.squads != null)
            {
                for (int i = 0; i < lord.army.squads.Count; i++)
                {
                    CampaignSquadEntry sq = lord.army.squads[i];
                    if (sq != null && sq.hpRatio > 0.01f && sq.hpRatio < 1f)
                        missingRatio += (1f - sq.hpRatio);
                }
            }

            if (missingRatio <= 0.005f)
            {
                reason = "Warhost is already at full strength.";
                return false;
            }

            int cost = Math.Max(15, (int)Math.Ceiling(missingRatio * 55f));
            if (lord.gold < cost)
            {
                reason = $"Requires {cost} uncia to reinforce wounded squads (have {(int)lord.gold}).";
                return false;
            }

            lord.gold -= cost;
            lord.army.commanderHpRatio = 1f;
            if (lord.army.squads != null)
            {
                for (int i = 0; i < lord.army.squads.Count; i++)
                {
                    if (lord.army.squads[i] != null && lord.army.squads[i].hpRatio > 0.01f)
                        lord.army.squads[i].hpRatio = 1f;
                }
            }
            lord.army.morale = Math.Min(100, lord.army.morale + 10);

            reason = $"Warhost reinforced to full strength for {cost} uncia.";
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
            if (fief.ownerLordId != lordId)
            {
                reason = "You do not own this fief.";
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
                        float needed = 1f - sq.hpRatio;
                        float used = Math.Min(needed, healPool);
                        sq.hpRatio += used;
                        healPool -= used;
                    }
                }

                int stipend = Math.Max(0, (int)Math.Round(toRemove * 0.5f));
                lord.gold += stipend;
                reason = $"Withdrew {toRemove} garrison troops (garrison {fief.garrisonStrength}/{fief.maxGarrison}).";
                return true;
            }
        }

        // ----------------------------------------------------------------
        // Internal Helpers & Steward AI
        // ----------------------------------------------------------------

        private static void CompleteConstruction(CampaignState state, CongiaWorldBlueprint world, FiefState f)
        {
            ConstructionOrder order = f.activeConstruction;
            f.hasActiveConstruction = false;

            int maxLv = BuildingDatabase.GetMaxBuildingLevel(order.buildingType);
            if (order.targetSlotIndex >= 0 && order.targetSlotIndex < f.buildings.Count && f.buildings[order.targetSlotIndex] != null)
            {
                f.buildings[order.targetSlotIndex].level = Math.Min(maxLv, order.targetLevel);
            }
            else
            {
                // Upgrade existing if same type already present, else add new slot
                bool upgraded = false;
                for (int i = 0; i < f.buildings.Count; i++)
                {
                    if (f.buildings[i] != null && f.buildings[i].buildingType == order.buildingType)
                    {
                        f.buildings[i].level = Math.Min(maxLv, order.targetLevel);
                        upgraded = true;
                        break;
                    }
                }
                if (!upgraded && f.buildings.Count < BuildingDatabase.GetMaxBuildingSlots(f.tier))
                {
                    f.buildings.Add(new BuildingSlotState
                    {
                        buildingType = order.buildingType,
                        level = Math.Max(1, Math.Min(maxLv, order.targetLevel))
                    });
                }
            }

            f.maxGarrison = BuildingDatabase.ComputeFiefMaxGarrison(f);

            if (f.ownerLordId == state.playerLordId)
            {
                BuildingDefinition def = BuildingDatabase.GetDefinition(order.buildingType);
                CongiaFiefDef fDef = world.GetFief(f.fiefId);
                string fname = fDef != null ? fDef.DisplayName : $"Fief #{f.fiefId}";
                state.AddLog("Building", $"Completed {def.displayName} Lv {order.targetLevel} in {fname}.", f.fiefId);
            }
        }

        private static void RunStewardAI(CampaignState state, CongiaWorldBlueprint world, Random rng)
        {
            if (state.lords == null) return;

            for (int i = 0; i < state.lords.Count; i++)
            {
                LordState lord = state.lords[i];
                if (lord == null) continue;

                if (lord.isPlayer)
                {
                    if (lord.gold <= PlayerStewardGoldReserve) continue;
                    List<FiefState> owned = state.GetFiefsOwnedByLord(lord.id);
                    for (int f = 0; f < owned.Count && lord.gold > PlayerStewardGoldReserve; f++)
                    {
                        FiefState fief = owned[f];
                        if (!fief.stewardAutoManage || fief.IsOccupied || (fief.siege != null && fief.siege.active))
                            continue;
                        TryStewardActionForFief(state, world, lord, fief, PlayerStewardGoldReserve, rng);
                    }
                }
                else
                {
                    if (lord.gold < AiStewardGoldThreshold) continue;
                    List<FiefState> owned = state.GetFiefsOwnedByLord(lord.id);
                    if (owned.Count == 0) continue;

                    // Pick 1 eligible AI fief per 10-day cycle so AI scales steadily without burning all gold in 1 tick
                    int startIdx = rng.Next(owned.Count);
                    for (int offset = 0; offset < owned.Count; offset++)
                    {
                        FiefState fief = owned[(startIdx + offset) % owned.Count];
                        if (fief.IsOccupied || (fief.siege != null && fief.siege.active))
                            continue;
                        if (TryStewardActionForFief(state, world, lord, fief, 220f, rng))
                            break;
                    }
                }
            }
        }

        private static bool TryStewardActionForFief(
            CampaignState state,
            CongiaWorldBlueprint world,
            LordState lord,
            FiefState fief,
            float reserveGold,
            Random rng)
        {
            CongiaFiefDef fDef = world.GetFief(fief.fiefId);
            if (fDef == null) return false;

            // Emergency festival if loyalty is dangerously low
            if (fief.loyalty < 45f && lord.gold - 160f >= reserveGold)
            {
                if (PerformInvestment(state, world, lord.id, fief.fiefId, InvestmentType.CivicFestival, out _))
                    return true;
            }

            if (!fief.hasActiveConstruction)
            {
                BuildingType[] priority = GetStewardBuildingPriority(lord.personality, fDef.HasWaterAccess);
                for (int p = 0; p < priority.Length; p++)
                {
                    BuildingType bType = priority[p];
                    int curLv = fief.GetBuildingLevel(bType);
                    if (curLv >= BuildingDatabase.GetMaxBuildingLevel(bType)) continue;

                    // Skip new building if all slots full
                    if (curLv == 0 && fief.buildings.Count >= BuildingDatabase.GetMaxBuildingSlots(fief.tier))
                        continue;

                    BuildingLevelStats nextStats = BuildingDatabase.GetLevelStats(bType, curLv + 1);
                    if (lord.gold - nextStats.cost < reserveGold) continue;

                    if (StartOrUpgradeBuilding(state, world, lord.id, fief.fiefId, bType, -1, out _))
                        return true;
                }
            }

            // Surplus gold investment
            if (lord.gold > reserveGold + 350f)
            {
                InvestmentType invType = fief.prosperity < 75f
                    ? InvestmentType.ProsperityGrant
                    : (rng.Next(2) == 0 ? InvestmentType.LandDevelopment : InvestmentType.GarrisonDrill);

                if (PerformInvestment(state, world, lord.id, fief.fiefId, invType, out _))
                    return true;
            }

            return false;
        }

        private static BuildingType[] GetStewardBuildingPriority(LordPersonality personality, bool hasWater)
        {
            switch (personality)
            {
                case LordPersonality.Mercantile:
                    return hasWater
                        ? new[] { BuildingType.MarketHall, BuildingType.TradePost, BuildingType.Shipyard, BuildingType.HarborWharf, BuildingType.Farms, BuildingType.ResourceWorkshop, BuildingType.PavedRoads, BuildingType.Granary, BuildingType.Courthouse }
                        : new[] { BuildingType.MarketHall, BuildingType.TradePost, BuildingType.ResourceWorkshop, BuildingType.Farms, BuildingType.PavedRoads, BuildingType.Granary, BuildingType.Courthouse, BuildingType.Barracks };
                case LordPersonality.Warlike:
                    return new[] { BuildingType.Barracks, BuildingType.Forge, BuildingType.Stables, BuildingType.Fletcher, BuildingType.Fortifications, BuildingType.ArcheryGrounds, BuildingType.Granary, BuildingType.MarketHall };
                case LordPersonality.Cautious:
                    return new[] { BuildingType.Fortifications, BuildingType.Farms, BuildingType.Granary, BuildingType.Courthouse, BuildingType.Barracks, BuildingType.Forge, BuildingType.Temple, BuildingType.MarketHall };
                default:
                    return hasWater
                        ? new[] { BuildingType.Granary, BuildingType.Farms, BuildingType.MarketHall, BuildingType.TradePost, BuildingType.Shipyard, BuildingType.HarborWharf, BuildingType.Barracks, BuildingType.Forge, BuildingType.Courthouse, BuildingType.Fortifications }
                        : new[] { BuildingType.Granary, BuildingType.Farms, BuildingType.MarketHall, BuildingType.TradePost, BuildingType.ResourceWorkshop, BuildingType.Barracks, BuildingType.Forge, BuildingType.Fletcher, BuildingType.Courthouse, BuildingType.Fortifications };
            }
        }

        private static void ReformShatteredAiWarhost(
            CampaignState state,
            CongiaWorldBlueprint world,
            LordState lord,
            FiefState homeFief,
            int minimumSquads)
        {
            if (lord == null || lord.army == null) return;
            if (lord.army.squads == null) lord.army.squads = new List<CampaignSquadEntry>();

            // Prune dead stubs first
            for (int i = lord.army.squads.Count - 1; i >= 0; i--)
            {
                if (lord.army.squads[i] == null || lord.army.squads[i].loadout == null || lord.army.squads[i].hpRatio <= 0.01f)
                    lord.army.squads.RemoveAt(i);
            }

            lord.army.commanderHpRatio = 1f;
            lord.army.morale = Math.Max(lord.army.morale, 80);

            int cap = BuildingDatabase.GetRankSquadCap(lord.rank);
            int target = Math.Min(cap, Math.Max(1, minimumSquads));

            KingdomState kingdom = state.GetKingdom(lord.kingdomId);
            bool isNomadic = kingdom != null && kingdom.politicalSystem == PoliticalSystemType.NomadicClanMeritocracy;

            int idx = 0;
            while (lord.army.squads.Count < target)
            {
                SquadLoadout sq;
                if (isNomadic)
                {
                    sq = (idx % 3 == 0)
                        ? EquipmentDatabase.CreateDefaultLoadout(UnitType.Cavalry, "Clan Lancers")
                        : (idx % 3 == 1
                            ? new SquadLoadout { squadName = "Steppe Horsebows", unitType = UnitType.Cavalry, weapon = WeaponType.HorseBow, armor = ArmorType.Light, secondary = SecondaryType.LightSteed }
                            : EquipmentDatabase.CreateDefaultLoadout(UnitType.Infantry, "Steppe Spearmen"));
                }
                else
                {
                    int mod = idx % 4;
                    if (mod == 0 || mod == 1)
                        sq = EquipmentDatabase.CreateDefaultLoadout(UnitType.Infantry, $"{lord.houseName} Footmen");
                    else if (mod == 2)
                        sq = EquipmentDatabase.CreateDefaultLoadout(UnitType.Archers, $"{lord.houseName} Bowmen");
                    else
                        sq = EquipmentDatabase.CreateDefaultLoadout(UnitType.Cavalry, $"{lord.houseName} Horsemen");
                }

                EquipmentDatabase.SanitizeLoadout(sq);
                lord.army.squads.Add(new CampaignSquadEntry { loadout = sq, hpRatio = 1f });

                // Spend a modest levy contribution if affordable (never blocks reforming a defeated house)
                if (lord.gold > 250f)
                    lord.gold = Math.Max(150f, lord.gold - 85f);

                idx++;
            }
        }

        private static bool TryAiRecruitSquad(
            CampaignState state,
            CongiaWorldBlueprint world,
            LordState lord,
            List<FiefState> owned,
            Random rng)
        {
            int cap = BuildingDatabase.GetRankSquadCap(lord.rank);
            if (lord.army.squads.Count >= cap) return false;

            // Find an owned fief (prefer one with military buildings)
            FiefState bestFief = null;
            for (int i = 0; i < owned.Count; i++)
            {
                FiefState f = owned[i];
                if (f.IsOccupied || (f.siege != null && f.siege.active)) continue;
                if (bestFief == null || f.HasBuilding(BuildingType.Barracks) || f.HasBuilding(BuildingType.Stables))
                    bestFief = f;
            }
            if (bestFief == null) return false;

            SquadLoadout candidate;
            int roll = rng.Next(3);
            if (roll == 0 && bestFief.HasBuilding(BuildingType.Stables))
                candidate = EquipmentDatabase.CreateDefaultLoadout(UnitType.Cavalry, "House Lancers");
            else if (roll == 1 && bestFief.HasBuilding(BuildingType.ArcheryGrounds))
                candidate = EquipmentDatabase.CreateDefaultLoadout(UnitType.Archers, "Levy Bowmen");
            else
                candidate = EquipmentDatabase.CreateDefaultLoadout(UnitType.Infantry, "House Footmen");

            return RecruitSquad(state, world, lord.id, bestFief.fiefId, candidate, out _);
        }

        private static float ComputeKingdomTradeOpenness(CampaignState state, KingdomState kingdom)
        {
            if (state == null || kingdom == null || state.kingdoms == null || state.kingdoms.Count <= 1)
                return 1.0f;

            float sum = 0f;
            int partners = 0;
            for (int i = 0; i < state.kingdoms.Count; i++)
            {
                KingdomState other = state.kingdoms[i];
                if (other == null || other.id == kingdom.id) continue;

                partners++;
                float tariff = GetEffectiveTariffRate(state, kingdom.id, other.id, out bool embargoed);
                if (embargoed)
                {
                    sum += 0.65f; // Embargo depresses external trade flow
                }
                else
                {
                    KingdomTradeDeal deal = state.GetTradeDeal(kingdom.id, other.id);
                    float pactBonus = (deal != null && deal.isTradePact) ? 0.12f : 0f;
                    sum += Math.Max(0.75f, 1.05f - tariff * 0.45f + pactBonus);
                }
            }

            return partners > 0 ? ClampFloat(sum / partners, 0.70f, 1.25f) : 1.0f;
        }

        internal static float GetEffectiveTariffRate(
            CampaignState state,
            int fromKingdomId,
            int toKingdomId,
            out bool isEmbargoed)
        {
            isEmbargoed = false;
            if (fromKingdomId == toKingdomId || fromKingdomId <= 0 || toKingdomId <= 0)
                return 0f;

            if (state.AreKingdomsAtWar(fromKingdomId, toKingdomId))
            {
                isEmbargoed = true;
                return 1.0f;
            }

            KingdomTradeDeal deal = state.GetTradeDeal(fromKingdomId, toKingdomId);
            if (deal != null && deal.isEmbargo)
            {
                isEmbargoed = true;
                return 1.0f;
            }

            KingdomState kFrom = state.GetKingdom(fromKingdomId);
            KingdomState kTo = state.GetKingdom(toKingdomId);
            KingdomTariffEntry tFrom = kFrom != null ? kFrom.GetTariff(toKingdomId) : null;
            KingdomTariffEntry tTo = kTo != null ? kTo.GetTariff(fromKingdomId) : null;

            if ((tFrom != null && tFrom.embargo) || (tTo != null && tTo.embargo))
            {
                isEmbargoed = true;
                return 1.0f;
            }

            if (deal != null && deal.isTradePact)
                return Math.Min(deal.tariffRate, 0.03f);

            float rate = 0.10f;
            if (tTo != null) rate = tTo.rate;
            else if (tFrom != null) rate = tFrom.rate;
            else if (deal != null) rate = deal.tariffRate;

            return ClampFloat(rate, 0f, 0.90f);
        }

        private static bool IsFriendlyFiefForLord(CampaignState state, LordState lord, FiefState fief)
        {
            if (fief.ownerKingdomId == lord.kingdomId) return true;
            KingdomState k = state.GetKingdom(lord.kingdomId);
            if (k == null) return false;
            DiplomaticStance stance = k.GetStance(fief.ownerKingdomId);
            return stance == DiplomaticStance.Ally ||
                   stance == DiplomaticStance.Friendly ||
                   stance == DiplomaticStance.Suzerain ||
                   stance == DiplomaticStance.Vassal;
        }

        private static float Clamp01(float v) => v < 0f ? 0f : (v > 1f ? 1f : v);
        private static float ClampFloat(float v, float min, float max) => v < min ? min : (v > max ? max : v);
    }
}
