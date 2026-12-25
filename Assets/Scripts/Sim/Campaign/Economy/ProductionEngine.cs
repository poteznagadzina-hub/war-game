using System.Collections.Generic;
using UnityEngine;

namespace WarGame.Campaign
{
    /// <summary>
    /// Simulates daily extraction for all 42 raw goods (IDs 1..42) and artisan crafting
    /// for all 29 manufactured goods (IDs 43..71) across all 383 Congia fiefs.
    /// </summary>
    public static class ProductionEngine
    {
        public static void DailyTick(CampaignState state, CongiaWorldBlueprint world)
        {
            if (state == null || world == null || state.economy == null || !state.economy.initialized) return;

            EconomyState econ = state.economy;
            Season season = econ.currentSeason;
            float agSeasonMult = WorldShockEngine.GetAgricultureSeasonMultiplier(season);

            // Reset daily supply/demand counters on all markets
            for (int i = 0; i < econ.markets.Count; i++)
            {
                MarketState m = econ.markets[i];
                if (m == null) continue;
                for (int g = 0; g < m.goods.Count; g++)
                {
                    MarketGoodState gs = m.goods[g];
                    gs.dailySupply = 0f;
                    gs.dailyDemand = 0f;
                    gs.lastNetFlow = 0f;
                }
            }

            // Produce raw & manufactured goods for every fief into its regional market
            IReadOnlyList<CraftingRecipe> recipes = ProductionRecipeCatalog.AllRecipes;
            for (int i = 0; i < state.fiefs.Count; i++)
            {
                FiefState fs = state.fiefs[i];
                if (fs == null) continue;
                CongiaFiefDef fDef = world.GetFief(fs.fiefId);
                if (fDef == null) continue;
                FiefEconomyState fe = econ.GetFiefEconomy(fs.fiefId);
                MarketState market = econ.GetMarket(fDef.marketId);
                if (fe == null || market == null) continue;

                fe.localOutputValue = 0f;
                fe.activeRecipeCount = 0;
                fe.starvedRecipeCount = 0;
                if (fe.lastGoodOutputs == null) fe.lastGoodOutputs = new List<GoodOutputEntry>(8);
                fe.lastGoodOutputs.Clear();

                float devPenalty = 1f - fe.devastation * 0.72f;
                if (fs.siege != null && fs.siege.active) devPenalty *= 0.40f;
                if (fs.IsOccupied) devPenalty *= 0.72f;
                float devMult = 0.65f + (fs.development / 100f) * 0.85f;
                float prosMult = 0.75f + (fs.prosperity / 100f) * 0.50f;
                float popScale = EconomyInitializer.ComputeNormalizedPopScale(fs.population);
                float ruralShare = fs.population > 0 ? Mathf.Clamp((float)fDef.ruralPop / fs.population, 0.25f, 0.96f) : 0.85f;
                float urbanShare = 1f - ruralShare;
                FiefBuildingBonuses b = BuildingDatabase.ComputeFiefBuildingBonuses(fs);

                // 1. Staple baseline extraction (ensures world never instantly starves of Grain/Wood/Fish/Cattle)
                float ruralForce = popScale * ruralShare * devPenalty * devMult;
                ProduceRaw(market, world, fe, 9, ruralForce * 0.36f * agSeasonMult *
                    ProductionRecipeCatalog.GetBiomeExtractionMultiplier(9, fDef.biomeId, fDef.hasRiver, fDef.isCoastal, fDef.avgElevation));
                ProduceRaw(market, world, fe, 1, ruralForce * 0.24f *
                    ProductionRecipeCatalog.GetBiomeExtractionMultiplier(1, fDef.biomeId, fDef.hasRiver, fDef.isCoastal, fDef.avgElevation));
                if (fDef.HasWaterAccess)
                {
                    ProduceRaw(market, world, fe, 11, ruralForce * 0.22f *
                        ProductionRecipeCatalog.GetBiomeExtractionMultiplier(11, fDef.biomeId, fDef.hasRiver, fDef.isCoastal, fDef.avgElevation));
                }
                ProduceRaw(market, world, fe, 10, ruralForce * 0.14f * (0.7f + 0.3f * agSeasonMult) *
                    ProductionRecipeCatalog.GetBiomeExtractionMultiplier(10, fDef.biomeId, fDef.hasRiver, fDef.isCoastal, fDef.avgElevation));
                ProduceRaw(market, world, fe, 16, ruralForce * (fDef.isCoastal ? 0.10f : 0.03f));

                // 2. Specialized local extraction from Congia JSON localGoodIds
                if (fDef.localGoodIds != null)
                {
                    float granaryBoost = fs.GetBuildingLevel(BuildingType.Granary) * 0.14f;
                    float workshopBoost = fs.GetBuildingLevel(BuildingType.ResourceWorkshop) * 0.16f;
                    for (int k = 0; k < fDef.localGoodIds.Length; k++)
                    {
                        int gid = fDef.localGoodIds[k];
                        if (gid <= 0 || ProductionRecipeCatalog.IsManufactured(gid)) continue;
                        CongiaGoodDef gDef = world.GetGood(gid);
                        if (gDef == null) continue;
                        float biomeMult = ProductionRecipeCatalog.GetBiomeExtractionMultiplier(gid, fDef.biomeId, fDef.hasRiver, fDef.isCoastal, fDef.avgElevation);
                        float seasonal = gDef.GetCategory() == StrategicGoodCategory.Food ? agSeasonMult : 1.0f;
                        float bBoost = gDef.GetCategory() == StrategicGoodCategory.Food ? (1f + granaryBoost) : (1f + workshopBoost);
                        float baseQty = popScale * (0.18f + 0.12f * ruralShare) * devPenalty * devMult * prosMult * biomeMult * seasonal * bBoost;
                        baseQty /= Mathf.Max(0.85f, Mathf.Pow(gDef.baseValue, 0.38f));
                        ProduceRaw(market, world, fe, gid, baseQty);
                    }
                }

                // 3. Artisan crafting for all 29 manufactured goods (43..71)
                float tierScore = (int)fs.tier;
                float urbanForce = popScale * (0.20f + urbanShare * 1.6f) * (1f + fDef.burgCount * 0.06f) * devPenalty * devMult * prosMult;
                if (b.tradeBonusPct > 0f) urbanForce *= (1f + b.tradeBonusPct * 0.25f);

                for (int r = 0; r < recipes.Count; r++)
                {
                    CraftingRecipe rec = recipes[r];
                    if (fs.tier < rec.requiredTier) continue;
                    if (rec.requiresWater && !fDef.HasWaterAccess) continue;

                    // Local specialization: prefer goods in localGoodIds, plus matching bonus buildings or cities
                    bool isLocalSpec = HasLocalGood(fDef, rec.outputGoodId);
                    int bonusLv = rec.hasBonusBuilding ? fs.GetBuildingLevel(rec.bonusBuilding) : 0;
                    if (!isLocalSpec && bonusLv <= 0 && fs.tier < FiefTier.City && ((fs.fiefId + rec.outputGoodId) % 4 != 0))
                        continue;

                    float scale = urbanForce * rec.outputQty * rec.urbanAffinity * 0.085f;
                    if (isLocalSpec) scale *= 1.65f;
                    if (bonusLv > 0) scale *= (1f + bonusLv * 0.30f);
                    scale *= UniversityPatronageEngine.GetHouseBonuses(state, fs.ownerLordId).productionYieldMult;
                    if (scale < 0.02f) continue;

                    // Check input stock availability (soft throttling so inputs never drop below 0)
                    float availRatio = 1f;
                    for (int inp = 0; inp < rec.inputs.Length; inp++)
                    {
                        MarketGoodState inGs = market.GetGood(rec.inputs[inp].goodId);
                        float needed = scale * rec.inputs[inp].qty;
                        if (inGs == null || needed <= 0f) continue;
                        if (inGs.stock < needed)
                        {
                            float ratio = Mathf.Max(0f, inGs.stock / needed);
                            if (ratio < availRatio) availRatio = ratio;
                        }
                    }

                    if (availRatio < 0.12f)
                    {
                        fe.starvedRecipeCount++;
                        continue;
                    }

                    float actualOutput = scale * availRatio;
                    for (int inp = 0; inp < rec.inputs.Length; inp++)
                    {
                        MarketGoodState inGs = market.GetGood(rec.inputs[inp].goodId);
                        if (inGs == null) continue;
                        float consumed = actualOutput * rec.inputs[inp].qty;
                        inGs.stock = Mathf.Max(0f, inGs.stock - consumed);
                        inGs.dailyDemand += consumed;
                    }

                    MarketGoodState outGs = market.GetGood(rec.outputGoodId);
                    if (outGs != null)
                    {
                        outGs.stock += actualOutput;
                        outGs.dailySupply += actualOutput;
                        fe.activeRecipeCount++;
                        fe.localOutputValue += actualOutput * outGs.price;
                        RecordTopOutput(fe, rec.outputGoodId, actualOutput);
                    }
                }
            }
        }

        private static void ProduceRaw(MarketState market, CongiaWorldBlueprint world, FiefEconomyState fe, int goodId, float amount)
        {
            if (amount <= 0.001f) return;
            MarketGoodState gs = market.GetGood(goodId);
            if (gs == null) return;
            // Soft diminishing storage cap so isolated surplus towns don't overflow stock infinitely
            if (gs.stock > gs.targetStock * 4.5f)
                amount *= 0.25f;
            gs.stock += amount;
            gs.dailySupply += amount;
            fe.localOutputValue += amount * gs.price;
            RecordTopOutput(fe, goodId, amount);
        }

        private static bool HasLocalGood(CongiaFiefDef fDef, int goodId)
        {
            if (fDef.localGoodIds == null) return false;
            for (int i = 0; i < fDef.localGoodIds.Length; i++)
            {
                if (fDef.localGoodIds[i] == goodId) return true;
            }
            return false;
        }

        private static void RecordTopOutput(FiefEconomyState fe, int goodId, float amount)
        {
            if (amount <= 0.01f) return;
            for (int i = 0; i < fe.lastGoodOutputs.Count; i++)
            {
                if (fe.lastGoodOutputs[i].goodId == goodId)
                {
                    fe.lastGoodOutputs[i].amount += amount;
                    return;
                }
            }
            if (fe.lastGoodOutputs.Count < 8)
            {
                fe.lastGoodOutputs.Add(new GoodOutputEntry { goodId = goodId, amount = amount });
            }
            else
            {
                int minIdx = 0;
                for (int i = 1; i < fe.lastGoodOutputs.Count; i++)
                {
                    if (fe.lastGoodOutputs[i].amount < fe.lastGoodOutputs[minIdx].amount)
                        minIdx = i;
                }
                if (amount > fe.lastGoodOutputs[minIdx].amount)
                {
                    fe.lastGoodOutputs[minIdx].goodId = goodId;
                    fe.lastGoodOutputs[minIdx].amount = amount;
                }
            }
        }
    }
}
