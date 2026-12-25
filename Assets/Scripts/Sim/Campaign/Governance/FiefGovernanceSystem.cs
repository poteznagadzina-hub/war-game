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
    public static partial class FiefGovernanceSystem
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

            float stewardTaxMult = CharacterSystem.GetStewardshipTaxMultiplier(owner);
            float councilStewMult = owner != null ? HouseCouncilAndManorEngine.ComputeCouncilBonuses(state, owner.id).taxAndTradeIncomeMult : 1f;
            float uniEcoMult = owner != null ? UniversityPatronageEngine.GetHouseBonuses(state, owner.id).taxTradeBonusMult : 1f;
            econ.taxIncome = (baseEconomic + b.taxBonusFlat) * (1f + b.taxBonusPct) * taxRateMult * loyaltyEff * siegePenalty * stewardTaxMult * councilStewMult * uniEcoMult;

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

            econ.tradeIncome = baseTrade * (1f + b.tradeBonusPct + navalMult) * tradeOpenness * republicMult * siegePenalty * councilStewMult * uniEcoMult;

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

            int refFiefId = lord.army.currentFiefId > 0 ? lord.army.currentFiefId : -1;
            float econMult = refFiefId > 0 ? EconomySystem.GetArmyUpkeepPriceMultiplier(state, world, refFiefId) : 1f;
            return upkeep * supplyMult * econMult;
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
                        dailyGain *= HouseCouncilAndManorEngine.ComputeCouncilBonuses(state, f.ownerLordId).garrisonRegenMult;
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
                            {
                                float oldHp = sq.hpRatio;
                                sq.hpRatio = Math.Min(1f, sq.hpRatio + healRate);
                                RegimentEngine.ApplyReinforcementDilution(sq, oldHp, sq.hpRatio);
                            }
                        }
                    }

                    if (lord.army.morale < 100)
                    {
                        float councilMorale = HouseCouncilAndManorEngine.ComputeCouncilBonuses(state, lord.id).stationedMoraleRecoveryBonus;
                        int moraleGain = Math.Max(1, (int)Math.Round(2f * CharacterSystem.GetMartialMoraleMultiplier(lord) + councilMorale));
                        lord.army.morale = Math.Min(100, lord.army.morale + moraleGain);
                    }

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
                    float uniInf = UniversityPatronageEngine.GetHouseBonuses(state, lord.id).monthlyInfluenceBonus;
                    lord.influence += 1.5f + fiefCount * 0.75f + (int)lord.rank * 0.6f + courthouseLevels * 0.8f + luxuryInf + uniInf;
                    lord.renown += (0.5f + fiefCount * 0.25f + (lord.isRuler ? 1.0f : 0f)) * CharacterSystem.GetValorRenownMultiplier(lord);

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
                                $"{lord.name} of {lord.houseName} has been {verb} to the rank of {newTitle}.");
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

    }
}
