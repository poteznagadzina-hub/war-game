using UnityEngine;

namespace WarGame.Campaign
{
    /// <summary>
    /// Simulates deterministic daily inter-market trade flows across land, road, and sea edges,
    /// enforcing wars, embargoes, tariffs, trade pacts, seasonal route capacity, and siege blockades.
    /// Credits tariff revenue straight to importing kingdoms and sales tax on market turnover.
    /// </summary>
    public static class TradeFlowEngine
    {
        public static void DailyTick(CampaignState state, CongiaWorldBlueprint world)
        {
            if (state?.economy == null || !state.economy.initialized || world == null) return;

            EconomyState econ = state.economy;
            Season season = econ.currentSeason;

            for (int i = 0; i < econ.routes.Count; i++)
            {
                MarketRouteEdge edge = econ.routes[i];
                edge.currentFlowVolume = 0f;

                MarketState mA = econ.GetMarket(edge.fromMarketId);
                MarketState mB = econ.GetMarket(edge.toMarketId);
                if (mA == null || mB == null) continue;

                float seasonMult = WorldShockEngine.GetTradeCapacitySeasonMultiplier(season, edge.kind == TradeRouteKind.Sea);
                float blockadeMult = (mA.isBlockaded || mB.isBlockaded) ? 0.25f : 1.0f;
                float edgeCapacity = edge.baseCapacity * seasonMult * blockadeMult;
                if (edgeCapacity <= 0.1f) continue;

                float flowAB = ExecuteDirectionalFlow(state, econ, mA, mB, edge, edgeCapacity * 0.55f);
                float flowBA = ExecuteDirectionalFlow(state, econ, mB, mA, edge, edgeCapacity * 0.55f);
                edge.currentFlowVolume = flowAB + flowBA;
            }
        }

        private static float ExecuteDirectionalFlow(
            CampaignState state,
            EconomyState econ,
            MarketState fromM,
            MarketState toM,
            MarketRouteEdge edge,
            float maxQty)
        {
            float tariffRate = 0f;
            bool domestic = fromM.ownerKingdomId == toM.ownerKingdomId;
            if (!domestic)
            {
                KingdomState kFrom = state.GetKingdom(fromM.ownerKingdomId);
                KingdomState kTo = state.GetKingdom(toM.ownerKingdomId);
                if (kFrom == null || kTo == null) return 0f;

                if (kFrom.GetStance(kTo.id) == DiplomaticStance.War)
                    return 0f;

                KingdomTradeDeal deal = state.GetTradeDeal(kFrom.id, kTo.id);
                if (deal != null && deal.isEmbargo)
                    return 0f;

                KingdomTariffEntry teRev = kFrom.GetTariff(kTo.id);
                if (teRev != null && teRev.embargo)
                    return 0f;

                KingdomTariffEntry te = kTo.GetTariff(kFrom.id);
                if (te != null)
                {
                    if (te.embargo) return 0f;
                    tariffRate = Mathf.Clamp(te.rate, 0f, 0.75f);
                }

                // Active trade pact lowers effective friction and increases capacity
                if (deal != null && deal.isTradePact)
                {
                    tariffRate *= 0.55f;
                    maxQty *= 1.30f;
                }
            }

            float transportCost = edge.distance * (edge.kind == TradeRouteKind.Sea ? 0.025f : (edge.kind == TradeRouteKind.Road ? 0.04f : 0.07f));
            float remainingCap = maxQty;
            float totalMoved = 0f;

            KingdomFiscalState toFiscal = econ.GetKingdomFiscal(toM.ownerKingdomId);
            KingdomState toKingdom = state.GetKingdom(toM.ownerKingdomId);
            float salesTax = toFiscal != null ? Mathf.Clamp(toFiscal.salesTaxRate, 0f, 0.35f) : 0.05f;

            // Rotate starting index daily so every good gets fair transport share
            int count = fromM.goods.Count;
            if (count == 0) return 0f;
            int offset = (state.totalDays + edge.fromMarketId * 7) % count;

            for (int step = 0; step < count && remainingCap > 0.2f; step++)
            {
                MarketGoodState fg = fromM.goods[(offset + step) % count];
                if (fg.stock <= fg.targetStock * 0.35f) continue;

                MarketGoodState tg = toM.GetGood(fg.goodId);
                if (tg == null) continue;

                float margin = tg.price * (1f - tariffRate) - fg.price - transportCost;
                if (margin <= 0.18f) continue;

                float surplus = Mathf.Max(0f, fg.stock - fg.targetStock * 0.25f);
                float desire = Mathf.Max(0.4f, tg.targetStock * 1.15f - tg.stock);
                float qty = Mathf.Min(remainingCap, Mathf.Min(surplus * 0.32f, desire * 0.45f));
                if (qty < 0.15f) continue;

                fg.stock = Mathf.Max(0f, fg.stock - qty);
                fg.lastNetFlow -= qty;
                fg.lastTradeVolume += qty;

                tg.stock += qty;
                tg.lastNetFlow += qty;
                tg.lastTradeVolume += qty;

                float grossValue = qty * tg.price;
                fromM.rollingTurnoverDaily += qty * fg.price;
                toM.rollingTurnoverDaily += grossValue;

                if (!domestic && toKingdom != null && tariffRate > 0.001f)
                {
                    float tariffGold = grossValue * tariffRate * 0.12f;
                    toKingdom.treasury += tariffGold;
                    if (toFiscal != null)
                    {
                        toFiscal.accumulatingTariffRevenue += tariffGold;
                        toFiscal.cumulativeTradeVolume += grossValue;
                    }
                }
                if (toKingdom != null && toFiscal != null)
                {
                    float salesGold = grossValue * salesTax * 0.04f;
                    toKingdom.treasury += salesGold;
                    toFiscal.accumulatingTaxRevenue += salesGold;
                }

                remainingCap -= qty;
                totalMoved += qty;
            }

            return totalMoved;
        }

        public static bool HasActiveTradeDeal(CampaignState state, int kingdomA, int kingdomB)
        {
            if (state == null || state.tradeDeals == null || kingdomA == kingdomB) return false;
            KingdomTradeDeal d = state.GetTradeDeal(kingdomA, kingdomB);
            return d != null && d.isTradePact && !d.isEmbargo;
        }
    }
}
