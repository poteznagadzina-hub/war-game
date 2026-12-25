using UnityEngine;

namespace WarGame.Campaign
{
    /// <summary>
    /// Top-level coordinator for Congia's living economy system.
    /// Called from CampaignSimulation daily/monthly ticks and exposes soft real-goods
    /// coupling queries for construction, recruitment, and army upkeep.
    /// </summary>
    public static class EconomySystem
    {
        public static void EnsureInitialized(CampaignState state, CongiaWorldBlueprint world, System.Random rng = null)
        {
            if (state == null || world == null) return;
            if (state.economy == null || !state.economy.initialized || state.economy.markets == null || state.economy.markets.Count == 0)
            {
                EconomyInitializer.Initialize(world, state, rng ?? new System.Random(state.seed ^ 0x2F41));
            }
        }

        public static void DailyTick(CampaignState state, CongiaWorldBlueprint world, System.Random rng)
        {
            if (state == null || world == null) return;
            EnsureInitialized(state, world, rng);

            WorldShockEngine.DailyTick(state, world);
            ProductionEngine.DailyTick(state, world);
            PopulationDemandEngine.DailyTick(state, world);
            TradeFlowEngine.DailyTick(state, world);
            CaravanSystem.DailyTick(state, world, rng);
            MarketPricingEngine.DailyTick(state, world);
            FiscalMonetaryEngine.DailyTick(state, world);
        }

        public static void MonthlyTick(CampaignState state, CongiaWorldBlueprint world)
        {
            if (state?.economy == null || !state.economy.initialized) return;
            FiscalMonetaryEngine.MonthlyTick(state, world);
            BankingAndDebtEngine.MonthlyTick(state);
        }

        /// <summary>
        /// Soft goods coupling for building construction: queries local market Wood/Stone/Clay/Iron/Tools
        /// prices and gently drains stock. Never hard-locks the player if stock hits 0.
        /// </summary>
        public static float ApplyConstructionMarketCostAndDrain(
            CampaignState state,
            CongiaWorldBlueprint world,
            int fiefId,
            BuildingType type,
            bool consumeStock)
        {
            if (state?.economy == null || !state.economy.initialized || world == null) return 1f;
            int[] mats = type == BuildingType.HarborWharf ? new[] { 1, 2, 48, 32 } :
                         type == BuildingType.Fortifications ? new[] { 2, 1, 4, 58 } :
                         new[] { 1, 2, 41, 58 };

            float idxSum = 0f;
            int count = 0;
            CongiaFiefDef fDef = world.GetFief(fiefId);
            MarketState market = fDef != null ? state.economy.GetMarket(fDef.marketId) : null;
            if (market == null) return 1f;

            for (int i = 0; i < mats.Length; i++)
            {
                MarketGoodState gs = market.GetGood(mats[i]);
                if (gs == null) continue;
                float ratio = Mathf.Clamp(gs.price / Mathf.Max(0.25f, gs.baseValue), 0.7f, 1.85f);
                // Scarcity surcharge (never blocks building)
                if (gs.stock < 2f) ratio += 0.12f;
                idxSum += ratio;
                count++;
                if (consumeStock)
                    gs.stock = Mathf.Max(0f, gs.stock - 2.0f);
            }
            return count > 0 ? Mathf.Clamp(idxSum / count, 0.78f, 1.75f) : 1f;
        }

        /// <summary>
        /// Soft goods coupling for squad recruitment: queries local Arms/Leather/Cloth/Horses/Boots
        /// prices and gently drains stock when recruiting.
        /// </summary>
        public static float ApplyRecruitmentMarketCostAndDrain(
            CampaignState state,
            CongiaWorldBlueprint world,
            int fiefId,
            UnitType unitType,
            bool consumeStock)
        {
            if (state?.economy == null || !state.economy.initialized || world == null) return 1f;
            int[] gear = unitType == UnitType.Cavalry ? new[] { 18, 55, 59, 43 } :
                         unitType == UnitType.Archers ? new[] { 1, 43, 44, 54 } :
                         new[] { 59, 43, 44, 54 };

            CongiaFiefDef fDef = world.GetFief(fiefId);
            MarketState market = fDef != null ? state.economy.GetMarket(fDef.marketId) : null;
            if (market == null) return 1f;

            float idxSum = 0f;
            int count = 0;
            for (int i = 0; i < gear.Length; i++)
            {
                MarketGoodState gs = market.GetGood(gear[i]);
                if (gs == null) continue;
                float ratio = Mathf.Clamp(gs.price / Mathf.Max(0.25f, gs.baseValue), 0.72f, 1.85f);
                if (gs.stock < 1.5f) ratio += 0.10f;
                idxSum += ratio;
                count++;
                if (consumeStock)
                    gs.stock = Mathf.Max(0f, gs.stock - 1.2f);
            }
            return count > 0 ? Mathf.Clamp(idxSum / count, 0.80f, 1.70f) : 1f;
        }

        public static float GetArmyUpkeepPriceMultiplier(CampaignState state, CongiaWorldBlueprint world, int fiefId)
        {
            if (state?.economy == null || !state.economy.initialized || world == null) return 1f;
            float foodIdx = MarketPricingEngine.GetCategoryPriceIndex(state, world, fiefId, StrategicGoodCategory.Food);
            float supIdx = MarketPricingEngine.GetCategoryPriceIndex(state, world, fiefId, StrategicGoodCategory.Supply);
            return Mathf.Clamp(foodIdx * 0.6f + supIdx * 0.4f, 0.75f, 1.95f);
        }

        /// <summary>
        /// Queries and optionally consumes stock across all goods matching a StrategicGoodCategory
        /// in the fief's regional market. Used for strict founding requirements (Construction &amp; Luxury).
        /// </summary>
        public static bool TryConsumeCategoryGoods(
            CampaignState state,
            CongiaWorldBlueprint world,
            int fiefId,
            StrategicGoodCategory category,
            float requiredQty,
            bool commit,
            out float avgPriceRatio,
            out float totalAvailable)
        {
            avgPriceRatio = 1f;
            totalAvailable = 0f;
            if (state?.economy == null || !state.economy.initialized || world == null) return false;
            CongiaFiefDef fDef = world.GetFief(fiefId);
            MarketState market = fDef != null ? state.economy.GetMarket(fDef.marketId) : null;
            if (market?.goods == null) return false;

            float ratioSum = 0f;
            int ratioCount = 0;
            for (int i = 0; i < market.goods.Count; i++)
            {
                MarketGoodState gs = market.goods[i];
                if (gs == null || gs.stock <= 0f) continue;
                CongiaGoodDef gDef = world.GetGood(gs.goodId);
                if (gDef == null || gDef.GetCategory() != category) continue;
                totalAvailable += gs.stock;
                ratioSum += Mathf.Clamp(gs.price / Mathf.Max(0.25f, gs.baseValue), 0.7f, 2.0f);
                ratioCount++;
            }

            if (ratioCount > 0) avgPriceRatio = ratioSum / ratioCount;
            if (totalAvailable + 0.001f < requiredQty) return false;
            if (!commit) return true;

            float rem = requiredQty;
            for (int i = 0; i < market.goods.Count && rem > 0.001f; i++)
            {
                MarketGoodState gs = market.goods[i];
                if (gs == null || gs.stock <= 0f) continue;
                CongiaGoodDef gDef = world.GetGood(gs.goodId);
                if (gDef == null || gDef.GetCategory() != category) continue;
                float take = Mathf.Min(rem, gs.stock);
                gs.stock = Mathf.Max(0f, gs.stock - take);
                rem -= take;
            }
            return true;
        }
    }
}
