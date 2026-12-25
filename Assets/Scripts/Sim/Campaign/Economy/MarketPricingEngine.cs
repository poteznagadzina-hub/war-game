using System.Collections.Generic;
using UnityEngine;

namespace WarGame.Campaign
{
    /// <summary>
    /// Updates dynamic prices across all 69 markets x 71 goods using bounded elasticity,
    /// scarcity pressure, kingdom inflation, rolling 12-week price history, market indices,
    /// and live arbitrage scanning.
    /// </summary>
    public static class MarketPricingEngine
    {
        public const float MinPriceMult = 0.20f;
        public const float MaxPriceMult = 5.50f;
        private const float DailyAdjustmentRate = 0.14f;

        public static void DailyTick(CampaignState state, CongiaWorldBlueprint world)
        {
            if (state == null || world == null || state.economy == null || !state.economy.initialized) return;

            EconomyState econ = state.economy;
            bool takeSnapshot = (state.totalDays - econ.lastHistorySnapshotDay) >= 7;
            if (takeSnapshot) econ.lastHistorySnapshotDay = state.totalDays;

            for (int i = 0; i < econ.markets.Count; i++)
            {
                MarketState m = econ.markets[i];
                if (m == null) continue;
                KingdomFiscalState kf = econ.GetKingdomFiscal(m.ownerKingdomId);
                float inflationMult = kf != null ? Mathf.Clamp(1f + kf.inflationRate, 0.85f, 2.25f) : 1f;

                for (int g = 0; g < m.goods.Count; g++)
                {
                    MarketGoodState gs = m.goods[g];
                    gs.prevPrice = gs.price;
                    float baseVal = Mathf.Max(0.25f, gs.baseValue);

                    // Stock pressure: < targetStock raises price; > targetStock discounts price
                    float stockRatio = gs.targetStock > 0.01f ? gs.stock / gs.targetStock : 1f;
                    float stockFactor = Mathf.Clamp(1.35f / Mathf.Max(0.28f, stockRatio + 0.35f), 0.38f, 3.80f);

                    // Flow pressure: daily demand exceeding daily supply pushes price up
                    float flowBalance = (gs.dailyDemand + 0.5f) / (gs.dailySupply + 0.5f);
                    float flowFactor = Mathf.Clamp(Mathf.Pow(flowBalance, 0.28f), 0.72f, 1.55f);

                    float blockadeMult = m.isBlockaded ? 1.28f : 1f;
                    float targetPrice = Mathf.Clamp(
                        baseVal * stockFactor * flowFactor * inflationMult * blockadeMult,
                        baseVal * MinPriceMult,
                        baseVal * MaxPriceMult);

                    gs.price = Mathf.Lerp(gs.price, targetPrice, DailyAdjustmentRate);
                    if (float.IsNaN(gs.price) || float.IsInfinity(gs.price) || gs.price < 0.05f)
                        gs.price = baseVal;

                    if (takeSnapshot)
                        gs.RecordHistorySnapshot();
                }

                // Accumulate rolling monthly turnover
                m.totalTurnoverMonthly = m.totalTurnoverMonthly * 0.967f + m.rollingTurnoverDaily;
                m.rollingTurnoverDaily = 0f;
            }

            RefreshMarketIndices(state, world);
        }

        public static void RefreshMarketIndices(CampaignState state, CongiaWorldBlueprint world)
        {
            if (state == null || world == null || state.economy == null) return;
            EconomyState econ = state.economy;

            float worldPriceSum = 0f;
            int worldPriceCount = 0;
            float worldGdpSum = 0f;

            for (int i = 0; i < econ.markets.Count; i++)
            {
                MarketState m = econ.markets[i];
                if (m == null) continue;
                float foodRatioSum = 0f; int foodCnt = 0;
                float supRatioSum = 0f; int supCnt = 0;
                float mRatioSum = 0f; int mCnt = 0;

                for (int g = 0; g < m.goods.Count; g++)
                {
                    MarketGoodState gs = m.goods[g];
                    float ratio = gs.baseValue > 0.01f ? gs.price / gs.baseValue : 1f;
                    mRatioSum += ratio; mCnt++;
                    CongiaGoodDef gDef = world.GetGood(gs.goodId);
                    if (gDef == null) continue;
                    StrategicGoodCategory cat = gDef.GetCategory();
                    if (cat == StrategicGoodCategory.Food) { foodRatioSum += ratio; foodCnt++; }
                    else if (cat == StrategicGoodCategory.Supply || cat == StrategicGoodCategory.Construction)
                    {
                        supRatioSum += ratio; supCnt++;
                    }
                }

                m.foodPriceIndex = foodCnt > 0 ? foodRatioSum / foodCnt : 1f;
                m.supplyPriceIndex = supCnt > 0 ? supRatioSum / supCnt : 1f;
                m.gdpIndex = Mathf.Max(1f, m.totalTurnoverMonthly * 0.15f + (m.goods.Count > 0 ? 12f : 0f));

                if (mCnt > 0)
                {
                    worldPriceSum += mRatioSum / mCnt;
                    worldPriceCount++;
                }
                worldGdpSum += m.gdpIndex;
            }

            econ.globalPriceIndex = worldPriceCount > 0 ? worldPriceSum / worldPriceCount : 1f;
            econ.totalWorldGdp = worldGdpSum;
        }

        public static float GetLocalGoodPrice(CampaignState state, CongiaWorldBlueprint world, int fiefId, int goodId)
        {
            if (state?.economy != null && state.economy.initialized && world != null)
            {
                CongiaFiefDef fDef = world.GetFief(fiefId);
                if (fDef != null)
                {
                    MarketState m = state.economy.GetMarket(fDef.marketId);
                    MarketGoodState gs = m?.GetGood(goodId);
                    if (gs != null && gs.price > 0.01f) return gs.price;
                }
            }
            CongiaGoodDef gDef = world?.GetGood(goodId);
            return gDef != null ? Mathf.Max(0.25f, gDef.baseValue) : 1f;
        }

        public static float GetCategoryPriceIndex(CampaignState state, CongiaWorldBlueprint world, int fiefId, StrategicGoodCategory cat)
        {
            if (state?.economy == null || !state.economy.initialized || world == null) return 1f;
            CongiaFiefDef fDef = world.GetFief(fiefId);
            if (fDef == null) return 1f;
            MarketState m = state.economy.GetMarket(fDef.marketId);
            if (m == null) return 1f;
            if (cat == StrategicGoodCategory.Food) return Mathf.Clamp(m.foodPriceIndex, 0.5f, 2.5f);
            if (cat == StrategicGoodCategory.Supply || cat == StrategicGoodCategory.Construction)
                return Mathf.Clamp(m.supplyPriceIndex, 0.5f, 2.5f);

            float sum = 0f; int cnt = 0;
            for (int i = 0; i < m.goods.Count; i++)
            {
                MarketGoodState gs = m.goods[i];
                CongiaGoodDef gDef = world.GetGood(gs.goodId);
                if (gDef == null || gDef.GetCategory() != cat) continue;
                sum += gs.price / Mathf.Max(0.25f, gs.baseValue);
                cnt++;
            }
            return cnt > 0 ? Mathf.Clamp(sum / cnt, 0.5f, 2.5f) : 1f;
        }

        public static List<ArbitrageOpportunity> FindTopArbitrageOpportunities(
            CampaignState state,
            CongiaWorldBlueprint world,
            int originKingdomId,
            int maxResults = 25,
            int filterGoodId = -1)
        {
            List<ArbitrageOpportunity> results = new List<ArbitrageOpportunity>(maxResults + 4);
            if (state?.economy == null || !state.economy.initialized || world == null) return results;
            EconomyState econ = state.economy;

            for (int i = 0; i < econ.routes.Count; i++)
            {
                MarketRouteEdge edge = econ.routes[i];
                EvaluateEdge(state, world, econ, originKingdomId, edge.fromMarketId, edge.toMarketId, edge, filterGoodId, results);
                EvaluateEdge(state, world, econ, originKingdomId, edge.toMarketId, edge.fromMarketId, edge, filterGoodId, results);
            }

            results.Sort((a, b) => b.estimatedProfitPerUnit.CompareTo(a.estimatedProfitPerUnit));
            if (results.Count > maxResults)
                results.RemoveRange(maxResults, results.Count - maxResults);
            return results;
        }

        public static List<ArbitrageOpportunity> FindTopPerceivedArbitrageOpportunities(
            CampaignState state,
            CongiaWorldBlueprint world,
            int viewerKingdomId,
            int maxResults = 25,
            int filterGoodId = -1)
        {
            List<ArbitrageOpportunity> results = new List<ArbitrageOpportunity>(maxResults + 4);
            if (state?.economy == null || !state.economy.initialized || world == null) return results;
            EconomyState econ = state.economy;

            for (int i = 0; i < econ.routes.Count; i++)
            {
                MarketRouteEdge edge = econ.routes[i];
                EvaluateEdge(state, world, econ, viewerKingdomId, edge.fromMarketId, edge.toMarketId, edge, filterGoodId, results, usePerceivedPrices: true);
                EvaluateEdge(state, world, econ, viewerKingdomId, edge.toMarketId, edge.fromMarketId, edge, filterGoodId, results, usePerceivedPrices: true);
            }

            results.Sort((a, b) => b.estimatedProfitPerUnit.CompareTo(a.estimatedProfitPerUnit));
            if (results.Count > maxResults)
                results.RemoveRange(maxResults, results.Count - maxResults);
            return results;
        }

        private static void EvaluateEdge(
            CampaignState state,
            CongiaWorldBlueprint world,
            EconomyState econ,
            int viewerKingdomId,
            int buyMId,
            int sellMId,
            MarketRouteEdge edge,
            int filterGoodId,
            List<ArbitrageOpportunity> outList,
            bool usePerceivedPrices = false)
        {
            MarketState buyM = econ.GetMarket(buyMId);
            MarketState sellM = econ.GetMarket(sellMId);
            if (buyM == null || sellM == null) return;

            KingdomState buyK = state.GetKingdom(buyM.ownerKingdomId);
            KingdomState sellK = state.GetKingdom(sellM.ownerKingdomId);
            if (viewerKingdomId > 0)
            {
                KingdomState viewerK = state.GetKingdom(viewerKingdomId);
                if (viewerK != null)
                {
                    if (buyM.ownerKingdomId != viewerKingdomId && viewerK.GetStance(buyM.ownerKingdomId) == DiplomaticStance.War) return;
                    if (sellM.ownerKingdomId != viewerKingdomId && viewerK.GetStance(sellM.ownerKingdomId) == DiplomaticStance.War) return;
                }
            }

            PerceivedMarketSnapshot buySnap = null;
            PerceivedMarketSnapshot sellSnap = null;
            int buyAge = 0;
            int sellAge = 0;
            if (usePerceivedPrices && viewerKingdomId > 0)
            {
                buySnap = CampaignIntelEngine.GetPerceivedMarket(state, world, viewerKingdomId, buyMId);
                sellSnap = CampaignIntelEngine.GetPerceivedMarket(state, world, viewerKingdomId, sellMId);
                if (buySnap == null || sellSnap == null) return;
                buyAge = Mathf.Max(0, state.totalDays - buySnap.lastReportedDay);
                sellAge = Mathf.Max(0, state.totalDays - sellSnap.lastReportedDay);
            }

            float tariff = 0f;
            if (sellK != null && buyK != null && sellK.id != buyK.id)
            {
                KingdomTariffEntry te = sellK.GetTariff(buyK.id);
                if (te != null)
                {
                    if (te.embargo) return;
                    tariff = Mathf.Clamp(te.rate, 0f, 0.75f);
                }
            }

            float transportCostPerUnit = edge.distance * (edge.kind == TradeRouteKind.Sea ? 0.03f : (edge.kind == TradeRouteKind.Road ? 0.045f : 0.075f));

            for (int g = 0; g < buyM.goods.Count; g++)
            {
                MarketGoodState bg = buyM.goods[g];
                if (filterGoodId > 0 && bg.goodId != filterGoodId) continue;

                float buyPrice;
                float buyStock;
                float sellPrice;
                if (usePerceivedPrices && buySnap != null && sellSnap != null)
                {
                    PerceivedGoodPrice pbg = FindPerceivedGood(buySnap, bg.goodId);
                    PerceivedGoodPrice psg = FindPerceivedGood(sellSnap, bg.goodId);
                    if (pbg == null || psg == null) continue;
                    if (pbg.stock < 4f) continue;
                    buyPrice = pbg.price;
                    buyStock = pbg.stock;
                    sellPrice = psg.price;
                }
                else
                {
                    if (bg.stock < 4f) continue;
                    MarketGoodState sg = sellM.GetGood(bg.goodId);
                    if (sg == null) continue;
                    buyPrice = bg.price;
                    buyStock = bg.stock;
                    sellPrice = sg.price;
                }

                float netSell = sellPrice * (1f - tariff) - transportCostPerUnit;
                float profit = netSell - buyPrice;
                if (profit <= 0.35f) continue;

                float margin = buyPrice > 0.01f ? profit / buyPrice : 0f;
                if (margin < 0.12f) continue;

                outList.Add(new ArbitrageOpportunity
                {
                    goodId = bg.goodId,
                    buyMarketId = buyM.marketId,
                    sellMarketId = sellM.marketId,
                    buyMarketName = buyM.name,
                    sellMarketName = sellM.name,
                    buyPrice = buyPrice,
                    sellPrice = sellPrice,
                    availableStock = buyStock,
                    tariffRate = tariff,
                    estimatedMarginPct = margin,
                    estimatedProfitPerUnit = profit,
                    isSea = edge.kind == TradeRouteKind.Sea,
                    distance = edge.distance,
                    buyAgeDays = buyAge,
                    sellAgeDays = sellAge,
                    isStale = buyAge > 0 || sellAge > 0
                });
            }
        }

        private static PerceivedGoodPrice FindPerceivedGood(PerceivedMarketSnapshot snap, int goodId)
        {
            if (snap?.goods == null) return null;
            for (int i = 0; i < snap.goods.Count; i++)
            {
                if (snap.goods[i] != null && snap.goods[i].goodId == goodId)
                    return snap.goods[i];
            }
            return null;
        }
    }
}
