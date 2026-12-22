using UnityEngine;

namespace WarGame.Campaign
{
    /// <summary>
    /// Applies seasonal agricultural/winter/trade-wind cycles, war devastation recovery/accumulation,
    /// and active siege market blockades across all fiefs and markets.
    /// </summary>
    public static class WorldShockEngine
    {
        public static void DailyTick(CampaignState state, CongiaWorldBlueprint world)
        {
            if (state == null || state.economy == null || !state.economy.initialized) return;

            EconomyState econ = state.economy;
            econ.currentSeason = EconomyEnumHelpers.GetSeasonForMonth(state.month);

            // Reset blockade flags before recomputing from live sieges
            for (int i = 0; i < econ.markets.Count; i++)
            {
                MarketState m = econ.markets[i];
                if (m == null) continue;
                FiefState center = state.GetFief(m.centerFiefId);
                m.ownerKingdomId = center != null ? center.ownerKingdomId : m.ownerKingdomId;
                m.isBlockaded = center != null && center.siege != null && center.siege.active;
            }

            // Update fief devastation, siege shocks, and loot cooldowns
            for (int i = 0; i < state.fiefs.Count; i++)
            {
                FiefState fs = state.fiefs[i];
                if (fs == null) continue;
                FiefEconomyState fe = econ.GetFiefEconomy(fs.fiefId);
                if (fe == null) continue;

                if (fe.lootedCooldownDays > 0)
                    fe.lootedCooldownDays--;

                bool underSiege = fs.siege != null && fs.siege.active;
                if (underSiege)
                {
                    fe.devastation = Mathf.Clamp01(fe.devastation + 0.008f);
                }
                else if (fe.devastation > 0f)
                {
                    float recovery = fs.IsOccupied ? 0.001f : 0.004f;
                    // Prosperous/developed fiefs rebuild faster (development is 0..100)
                    recovery *= (0.75f + (fs.development / 100f) * 0.5f);
                    fe.devastation = Mathf.Max(0f, fe.devastation - recovery);
                }
            }
        }

        public static void ApplyDevastation(CampaignState state, int fiefId, float delta)
        {
            if (state == null || state.economy == null || delta <= 0f) return;
            FiefEconomyState fe = state.economy.GetFiefEconomy(fiefId);
            if (fe != null)
                fe.devastation = Mathf.Clamp01(fe.devastation + delta);
        }

        public static float GetAgricultureSeasonMultiplier(Season season)
        {
            switch (season)
            {
                case Season.Spring: return 1.05f;
                case Season.Summer: return 1.15f;
                case Season.Autumn: return 1.45f;
                case Season.Winter: return 0.55f;
                default: return 1.0f;
            }
        }

        public static float GetHeatingDemandMultiplier(Season season)
        {
            switch (season)
            {
                case Season.Spring: return 1.0f;
                case Season.Summer: return 0.70f;
                case Season.Autumn: return 1.15f;
                case Season.Winter: return 1.60f;
                default: return 1.0f;
            }
        }

        public static float GetTradeCapacitySeasonMultiplier(Season season, bool isSea)
        {
            switch (season)
            {
                case Season.Spring: return isSea ? 0.95f : 0.90f;
                case Season.Summer: return isSea ? 1.20f : 1.15f;
                case Season.Autumn: return 1.05f;
                case Season.Winter: return isSea ? 0.60f : 0.72f;
                default: return 1.0f;
            }
        }

        public static float GetConstructionSeasonMultiplier(Season season)
        {
            switch (season)
            {
                case Season.Spring: return 1.15f;
                case Season.Summer: return 1.20f;
                case Season.Autumn: return 0.95f;
                case Season.Winter: return 0.65f;
                default: return 1.0f;
            }
        }
    }
}
