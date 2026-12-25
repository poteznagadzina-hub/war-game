using UnityEngine;

namespace WarGame.Campaign
{
    /// <summary>
    /// Kingdom-level fiscal budget (sales/poll/land/tariff taxes), coinage & seigniorage
    /// tied to Silver/Gold/Coins market supply, currency debasement, and inflation tracking.
    /// </summary>
    public static class FiscalMonetaryEngine
    {
        public static void DailyTick(CampaignState state, CongiaWorldBlueprint world)
        {
            if (state?.economy == null || !state.economy.initialized || world == null) return;
            EconomyState econ = state.economy;

            for (int i = 0; i < state.kingdoms.Count; i++)
            {
                KingdomState ks = state.kingdoms[i];
                if (ks == null) continue;
                KingdomFiscalState kf = econ.GetKingdomFiscal(ks.id);
                if (kf == null) continue;

                float policyTargetInflation = 0.0f;
                float policyMintMult = 1.0f;
                switch (kf.currencyPolicy)
                {
                    case CurrencyPolicy.Sound:
                        policyTargetInflation = -0.01f;
                        policyMintMult = 0.65f;
                        break;
                    case CurrencyPolicy.Standard:
                        policyTargetInflation = 0.015f;
                        policyMintMult = 1.0f;
                        break;
                    case CurrencyPolicy.Debased:
                        policyTargetInflation = 0.09f;
                        policyMintMult = 1.85f;
                        break;
                }

                // Minting uses real bullion/Coins availability from kingdom's capital market
                float bullionBoost = 1.0f;
                FiefState cap = state.GetFief(ks.capitalFiefId);
                if (cap != null)
                {
                    CongiaFiefDef cDef = world.GetFief(cap.fiefId);
                    MarketState cm = cDef != null ? econ.GetMarket(cDef.marketId) : null;
                    if (cm != null)
                    {
                        MarketGoodState coins = cm.GetGood(62);
                        MarketGoodState silver = cm.GetGood(7);
                        MarketGoodState gold = cm.GetGood(8);
                        float stockSignal = (coins != null ? coins.StockRatio : 0.8f) * 0.5f +
                                            (silver != null ? silver.StockRatio : 0.8f) * 0.3f +
                                            (gold != null ? gold.StockRatio : 0.8f) * 0.2f;
                        bullionBoost = Mathf.Clamp(0.55f + stockSignal * 0.45f, 0.5f, 1.8f);
                    }
                }

                float dailyMint = kf.coinMintingRate * policyMintMult * bullionBoost * 2.2f;
                ks.treasury += dailyMint;
                kf.accumulatingMintingRevenue += dailyMint;

                // Money supply & inflation drift slowly toward policy + minting target
                float warDrag = ks.warExhaustion * 0.002f;
                float targetInflation = Mathf.Clamp(
                    policyTargetInflation + kf.coinMintingRate * (kf.currencyPolicy == CurrencyPolicy.Debased ? 0.14f : 0.045f) + warDrag,
                    -0.05f, 0.55f);

                kf.inflationRate = Mathf.Lerp(kf.inflationRate, targetInflation, 0.025f);
                kf.moneySupplyIndex = Mathf.Clamp(kf.moneySupplyIndex * (1f + kf.inflationRate * 0.002f), 0.75f, 2.5f);

                // Heavy debasement hurts credit rating slowly
                if (kf.currencyPolicy == CurrencyPolicy.Debased)
                    kf.creditRating = Mathf.Max(15f, kf.creditRating - 0.08f);
                else if (kf.currencyPolicy == CurrencyPolicy.Sound)
                    kf.creditRating = Mathf.Min(98f, kf.creditRating + 0.04f);
            }
        }

        public static void MonthlyTick(CampaignState state, CongiaWorldBlueprint world)
        {
            if (state?.economy == null || !state.economy.initialized || world == null) return;
            EconomyState econ = state.economy;

            // Compute monthly poll & land taxes directly from fief populations & wealth
            for (int i = 0; i < state.kingdoms.Count; i++)
            {
                KingdomState ks = state.kingdoms[i];
                if (ks == null) continue;
                KingdomFiscalState kf = econ.GetKingdomFiscal(ks.id);
                if (kf == null) continue;

                float pollAndLand = 0f;
                float gdpSum = 0f;
                for (int f = 0; f < state.fiefs.Count; f++)
                {
                    FiefState fs = state.fiefs[f];
                    if (fs == null || fs.ownerKingdomId != ks.id) continue;
                    FiefEconomyState fe = econ.GetFiefEconomy(fs.fiefId);
                    float devMult = fe != null ? (1f - fe.devastation * 0.65f) : 1f;
                    float popNorm = EconomyInitializer.ComputeNormalizedPopScale(fs.population);
                    pollAndLand += popNorm * (kf.pollTaxRate * 6.5f + kf.landTaxRate * (2.5f + (fs.development / 100f) * 5.0f)) * devMult;
                    if (fe != null) gdpSum += fe.localOutputValue * 30f;
                }

                ks.treasury += pollAndLand;
                kf.accumulatingTaxRevenue += pollAndLand;
                kf.monthlyGdp = gdpSum;

                // Roll monthly accumulators into visible budget snapshot
                kf.lastMonthTaxRevenue = kf.accumulatingTaxRevenue;
                kf.lastMonthTariffRevenue = kf.accumulatingTariffRevenue;
                kf.lastMonthMintingRevenue = kf.accumulatingMintingRevenue;
                kf.lastMonthUpkeepExpense = kf.accumulatingUpkeepExpense;
                kf.lastMonthDebtService = kf.accumulatingDebtService;
                kf.lastMonthNetBudget = kf.lastMonthTaxRevenue + kf.lastMonthTariffRevenue + kf.lastMonthMintingRevenue
                                        - kf.lastMonthUpkeepExpense - kf.lastMonthDebtService;

                kf.accumulatingTaxRevenue = 0f;
                kf.accumulatingTariffRevenue = 0f;
                kf.accumulatingMintingRevenue = 0f;
                kf.accumulatingUpkeepExpense = 0f;
                kf.accumulatingDebtService = 0f;

                // High tax/inflation loyalty pressure
                if (kf.currencyPolicy == CurrencyPolicy.Debased || kf.salesTaxRate > 0.22f || kf.pollTaxRate > 0.18f)
                {
                    for (int f = 0; f < state.fiefs.Count; f++)
                    {
                        FiefState fs = state.fiefs[f];
                        if (fs != null && fs.ownerKingdomId == ks.id)
                            fs.loyalty = Mathf.Max(0f, fs.loyalty - 1.5f);
                    }
                }
            }
        }

        public static bool SetKingdomFiscalPolicy(
            CampaignState state,
            int kingdomId,
            float salesTax,
            float pollTax,
            float landTax,
            float mintingRate,
            CurrencyPolicy policy,
            out string reason)
        {
            reason = null;
            if (state?.economy == null) { reason = "Economy not initialized."; return false; }
            KingdomFiscalState kf = state.economy.GetKingdomFiscal(kingdomId);
            if (kf == null) { reason = "Kingdom fiscal state not found."; return false; }

            kf.salesTaxRate = Mathf.Clamp(salesTax, 0f, 0.35f);
            kf.pollTaxRate = Mathf.Clamp(pollTax, 0f, 0.30f);
            kf.landTaxRate = Mathf.Clamp(landTax, 0f, 0.30f);
            kf.coinMintingRate = Mathf.Clamp(mintingRate, 0f, 1.0f);
            kf.currencyPolicy = policy;
            return true;
        }

        public const float MinInflationMultiplier = 0.85f;
        public const float MaxInflationMultiplier = 2.25f;

        /// <summary>
        /// Lightweight inflation scalar for fixed uncia sinks and prizes (universities, manors,
        /// tournaments, ransoms). Returns 1.0f when the economy is uninitialized.
        /// </summary>
        public static float GetMonetaryInflationMultiplier(CampaignState state, int kingdomId = -1)
        {
            if (state?.economy == null || !state.economy.initialized) return 1.0f;
            EconomyState econ = state.economy;

            if (kingdomId > 0)
            {
                KingdomFiscalState kf = econ.GetKingdomFiscal(kingdomId);
                if (kf != null)
                {
                    float raw = kf.moneySupplyIndex * (1f + Mathf.Max(-0.10f, kf.inflationRate));
                    return Mathf.Clamp(raw, MinInflationMultiplier, MaxInflationMultiplier);
                }
            }

            if (econ.kingdomFiscals == null || econ.kingdomFiscals.Count == 0) return 1.0f;
            float sum = 0f;
            int cnt = 0;
            for (int i = 0; i < econ.kingdomFiscals.Count; i++)
            {
                KingdomFiscalState kf = econ.kingdomFiscals[i];
                if (kf == null) continue;
                sum += kf.moneySupplyIndex * (1f + Mathf.Max(-0.10f, kf.inflationRate));
                cnt++;
            }
            if (cnt == 0) return 1.0f;
            return Mathf.Clamp(sum / cnt, MinInflationMultiplier, MaxInflationMultiplier);
        }

        public static float ScaleCost(CampaignState state, float baseCost, int kingdomId = -1)
        {
            if (baseCost <= 0f) return 0f;
            return (float)System.Math.Round(baseCost * GetMonetaryInflationMultiplier(state, kingdomId));
        }
    }
}
