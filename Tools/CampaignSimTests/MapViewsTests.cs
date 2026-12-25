using System;
using System.Collections.Generic;
using WarGame.Campaign;

namespace CampaignSimTests
{
    internal static class MapViewsTests
    {
        public static void Register(Action<string, Action> run, Func<CongiaWorldBlueprint> getWorld)
        {
            run("MapViews_AllModesMapToValidViewAndLabels", () => TestModeViewMappings());
            run("MapViews_EachViewHasDefaultInsideItsModesList", () => TestViewDefaultsAndLists());
            run("MapViews_PerGoodPriceAndStockFilterLookupsSafe", () => TestPerGoodHeatmapLookups(getWorld()));
        }

        private static void TestModeViewMappings()
        {
            Array modes = Enum.GetValues(typeof(MapMode));
            foreach (MapMode m in modes)
            {
                string lbl = CampaignEnumHelpers.GetMapModeLabel(m);
                TestAssert.True(!string.IsNullOrWhiteSpace(lbl), $"MapMode {m} should have a non-empty label");

                CampaignMapView view = CampaignEnumHelpers.GetViewForMapMode(m);
                MapMode[] list = CampaignEnumHelpers.GetModesForView(view);
                TestAssert.True(Array.IndexOf(list, m) >= 0, $"Mode {m} must appear in GetModesForView({view})");
            }

            TestAssert.Equal(CampaignMapView.Campaign, CampaignEnumHelpers.GetViewForMapMode(MapMode.WarFronts), "WarFronts belongs to Campaign view");
            TestAssert.Equal(CampaignMapView.Politics, CampaignEnumHelpers.GetViewForMapMode(MapMode.LoyaltyAndFactions), "LoyaltyAndFactions belongs to Politics view");
            TestAssert.Equal(CampaignMapView.Economy, CampaignEnumHelpers.GetViewForMapMode(MapMode.PriceHeatmap), "PriceHeatmap belongs to Economy view");
        }

        private static void TestViewDefaultsAndLists()
        {
            Array views = Enum.GetValues(typeof(CampaignMapView));
            TestAssert.Equal(3, views.Length, "Expected exactly 3 CampaignMapView values");

            foreach (CampaignMapView v in views)
            {
                TestAssert.True(!string.IsNullOrWhiteSpace(CampaignEnumHelpers.GetViewLabel(v)), $"View {v} must have label");
                MapMode[] list = CampaignEnumHelpers.GetModesForView(v);
                TestAssert.True(list != null && list.Length >= 3, $"View {v} should have at least 3 sub-modes");
                MapMode def = CampaignEnumHelpers.GetDefaultMapModeForView(v);
                TestAssert.True(Array.IndexOf(list, def) >= 0, $"Default mode {def} must belong to {v}");
            }
        }

        private static void TestPerGoodHeatmapLookups(CongiaWorldBlueprint world)
        {
            int kId = world.kingdoms[0].id;
            int fId = CampaignWorldInitializer.SuggestStartingFief(world, kId);
            CampaignState state = CampaignWorldInitializer.CreateNewCampaign(world, kId, fId, "Alden", "House Test", "#8E3B2E", 9911);
            EconomySystem.EnsureInitialized(state, world, new Random(9911));

            TestAssert.True(world.goods != null && world.goods.Count > 0, "Congia goods list must be non-empty");
            int testGoodId = world.goods[0].id;
            int foundCount = 0;
            for (int i = 0; i < state.economy.markets.Count; i++)
            {
                MarketState ms = state.economy.markets[i];
                if (ms == null) continue;
                MarketGoodState gs = ms.GetGood(testGoodId);
                if (gs != null)
                {
                    foundCount++;
                    TestAssert.True(!float.IsNaN(gs.PriceVsBasePct) && !float.IsInfinity(gs.PriceVsBasePct), "PriceVsBasePct must be finite");
                    TestAssert.True(!float.IsNaN(gs.StockRatio) && gs.StockRatio >= 0f, "StockRatio must be valid non-negative");
                }
            }
            TestAssert.True(foundCount > 0, "At least one market must trade the sample good");
        }
    }
}
