using UnityEngine;

namespace WarGame.Campaign
{
    /// <summary>
    /// Simulates 3-tier population consumption (Rural/Peasants, Urban/Burghers, Elite/Garrison)
    /// across Food, Supply, Construction, Luxury, Metal, Mounts, and Naval goods,
    /// feeding fulfillment back into fief loyalty, prosperity, and development.
    /// </summary>
    public static class PopulationDemandEngine
    {
        private static readonly int[] RuralBasket = { 9, 10, 11, 16, 1, 44, 58, 67, 64 };
        private static readonly float[] RuralWeights = { 0.42f, 0.14f, 0.12f, 0.08f, 0.24f, 0.10f, 0.05f, 0.07f, 0.06f };

        private static readonly int[] UrbanBasket = { 9, 66, 13, 45, 46, 47, 54, 49, 50, 69, 70, 56, 48 };
        private static readonly float[] UrbanWeights = { 0.18f, 0.08f, 0.08f, 0.10f, 0.07f, 0.05f, 0.07f, 0.05f, 0.03f, 0.08f, 0.06f, 0.05f, 0.04f };

        private static readonly int[] EliteBasket = { 26, 27, 63, 71, 51, 3, 59, 18, 55, 68, 25, 23, 29, 39, 40 };
        private static readonly float[] EliteWeights = { 0.05f, 0.04f, 0.03f, 0.03f, 0.03f, 0.04f, 0.07f, 0.06f, 0.04f, 0.05f, 0.03f, 0.02f, 0.05f, 0.04f, 0.04f };

        public static void DailyTick(CampaignState state, CongiaWorldBlueprint world)
        {
            if (state == null || world == null || state.economy == null || !state.economy.initialized) return;

            EconomyState econ = state.economy;
            float heatMult = WorldShockEngine.GetHeatingDemandMultiplier(econ.currentSeason);
            float buildMult = WorldShockEngine.GetConstructionSeasonMultiplier(econ.currentSeason);

            for (int i = 0; i < state.fiefs.Count; i++)
            {
                FiefState fs = state.fiefs[i];
                if (fs == null) continue;
                CongiaFiefDef fDef = world.GetFief(fs.fiefId);
                if (fDef == null) continue;
                FiefEconomyState fe = econ.GetFiefEconomy(fs.fiefId);
                MarketState market = econ.GetMarket(fDef.marketId);
                if (fe == null || market == null) continue;

                float popScale = EconomyInitializer.ComputeNormalizedPopScale(fs.population);
                float ruralShare = fs.population > 0 ? Mathf.Clamp((float)fDef.ruralPop / fs.population, 0.25f, 0.96f) : 0.85f;
                float urbanShare = 1f - ruralShare;
                float prosperityMult = 0.70f + (fs.prosperity / 100f) * 0.65f;
                float garrisonScale = Mathf.Clamp(fs.garrisonStrength / 160f, 0.1f, 3.0f);

                float ruralFoodRatio;
                fe.ruralFulfillment = ConsumeBasket(market, RuralBasket, RuralWeights,
                    popScale * ruralShare * 0.82f, heatMult, buildMult, true, out ruralFoodRatio);

                float urbanFoodRatio;
                fe.urbanFulfillment = ConsumeBasket(market, UrbanBasket, UrbanWeights,
                    popScale * (0.14f + urbanShare * 1.15f) * prosperityMult, heatMult, buildMult, true, out urbanFoodRatio);

                float eliteIgnored;
                fe.eliteFulfillment = ConsumeBasket(market, EliteBasket, EliteWeights,
                    (popScale * 0.09f * prosperityMult + garrisonScale * 0.45f), heatMult, buildMult, false, out eliteIgnored);

                fe.foodSecurity = Mathf.Clamp01(ruralFoodRatio * 0.65f + urbanFoodRatio * 0.35f);

                // Gentle daily feedback into loyalty, prosperity (0..100), and development (0..100)
                if (fe.foodSecurity < 0.45f)
                {
                    fs.loyalty = Mathf.Max(0f, fs.loyalty - (0.45f - fe.foodSecurity) * 0.65f);
                    fs.prosperity = Mathf.Max(5f, fs.prosperity - 0.18f);
                }
                else if (fe.ruralFulfillment > 0.75f && fe.urbanFulfillment > 0.65f)
                {
                    fs.loyalty = Mathf.Min(100f, fs.loyalty + 0.08f);
                    fs.prosperity = Mathf.Min(100f, fs.prosperity + 0.07f);
                }

                if (fe.eliteFulfillment > 0.60f && fe.urbanFulfillment > 0.65f)
                {
                    fs.development = Mathf.Min(100f, fs.development + 0.025f);
                }
            }
        }

        private static float ConsumeBasket(
            MarketState market,
            int[] goodIds,
            float[] weights,
            float demandScale,
            float heatMult,
            float buildMult,
            bool trackFood,
            out float foodRatio)
        {
            float totalWanted = 0f;
            float totalGot = 0f;
            float foodWanted = 0f;
            float foodGot = 0f;

            for (int i = 0; i < goodIds.Length; i++)
            {
                int gid = goodIds[i];
                MarketGoodState gs = market.GetGood(gid);
                if (gs == null) continue;

                float mod = 1f;
                if (gid == 1 || gid == 29 || gid == 34 || gid == 35 || gid == 69) mod = heatMult;
                else if (gid == 2 || gid == 3 || gid == 41 || gid == 46 || gid == 47) mod = buildMult;

                float wanted = Mathf.Max(0.005f, demandScale * weights[i] * mod);
                float got = Mathf.Min(gs.stock, wanted);
                gs.stock = Mathf.Max(0f, gs.stock - got);
                gs.dailyDemand += wanted;
                market.rollingTurnoverDaily += got * gs.price;

                totalWanted += wanted;
                totalGot += got;

                if (trackFood && (gid == 9 || gid == 10 || gid == 11 || gid == 64 || gid == 66))
                {
                    foodWanted += wanted;
                    foodGot += got;
                }
            }

            foodRatio = foodWanted > 0.001f ? Mathf.Clamp01(foodGot / foodWanted) : 1f;
            return totalWanted > 0.001f ? Mathf.Clamp01(totalGot / totalWanted) : 1f;
        }
    }
}
