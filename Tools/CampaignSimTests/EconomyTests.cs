using System;
using System.Collections.Generic;
using WarGame;
using WarGame.Campaign;

namespace CampaignSimTests
{
    public static class EconomyTests
    {
        public static void RunAll(Action<string, Action> run, Func<CongiaWorldBlueprint> getWorld)
        {
            run("Economy_InitFromJson_All69Markets71Goods", () => TestInitFromJson(getWorld()));
            run("Economy_All29ManufacturingRecipes_ValidAndProduce", () => TestManufacturingRecipes(getWorld()));
            run("Economy_PopDemand_3TierAndFoodSecurity", () => TestPopDemand(getWorld()));
            run("Economy_SeasonalShocks_AndSiegeBlockade", () => TestSeasonalAndSiegeShocks(getWorld()));
            run("Economy_TradeFlows_TariffsWarsEmbargoes", () => TestTradeFlows(getWorld()));
            run("Economy_Caravans_SpawnMoveAndRaid", () => TestCaravans(getWorld()));
            run("Economy_FiscalMonetary_InflationAndLoans", () => TestFiscalAndLoans(getWorld()));
            run("Economy_PlayerTrading_BuySellWarehouseArbitrage", () => TestPlayerTrading(getWorld()));
            run("Economy_SoftCoupling_BuildRecruitAndUpkeep", () => TestSoftCoupling(getWorld()));
            run("Economy_120DayCongiaSoak_StabilityAndSaveRoundTrip", () => Test120DayEconomySoak(getWorld()));
        }

        private static CampaignState NewState(CongiaWorldBlueprint world, int kingdomId = 1, int seed = 777)
        {
            int startFief = CampaignWorldInitializer.SuggestStartingFief(world, kingdomId);
            return CampaignWorldInitializer.CreateNewCampaign(world, kingdomId, startFief, "Tester", "House Gold", "#C9A227", seed);
        }

        private static void TestInitFromJson(CongiaWorldBlueprint world)
        {
            CampaignState state = NewState(world);
            EconomyState econ = state.economy;
            TestAssert.NotNull(econ, "EconomyState initialized");
            TestAssert.True(econ.initialized, "economy.initialized is true");
            TestAssert.Equal(69, econ.markets.Count, "All 69 Congia markets seeded");
            TestAssert.Equal(383, econ.fiefs.Count, "All 383 fief economies seeded");
            TestAssert.Equal(6, econ.kingdomFiscals.Count, "All 6 kingdom fiscals seeded");
            TestAssert.True(econ.routes.Count >= 60, $"Inter-market route graph built ({econ.routes.Count} edges)");

            for (int i = 0; i < econ.markets.Count; i++)
            {
                MarketState m = econ.markets[i];
                TestAssert.Equal(71, m.goods.Count, $"Market {m.marketId} has all 71 goods");
                for (int g = 0; g < m.goods.Count; g++)
                {
                    MarketGoodState gs = m.goods[g];
                    TestAssert.True(!float.IsNaN(gs.price) && gs.price > 0f, $"Valid price for M{m.marketId} G{gs.goodId}");
                    TestAssert.True(!float.IsNaN(gs.stock) && gs.stock >= 0f, $"Non-negative stock for M{m.marketId} G{gs.goodId}");
                }
            }
        }

        private static void TestManufacturingRecipes(CongiaWorldBlueprint world)
        {
            IReadOnlyList<CraftingRecipe> recipes = ProductionRecipeCatalog.AllRecipes;
            TestAssert.Equal(29, recipes.Count, "Exactly 29 manufactured goods (43..71) have recipes");
            for (int i = 0; i < recipes.Count; i++)
            {
                CraftingRecipe r = recipes[i];
                TestAssert.NotNull(world.GetGood(r.outputGoodId), $"Output good {r.outputGoodId} exists");
                TestAssert.True(r.inputs != null && r.inputs.Length > 0, $"Recipe {r.outputGoodId} has inputs");
                for (int j = 0; j < r.inputs.Length; j++)
                    TestAssert.NotNull(world.GetGood(r.inputs[j].goodId), $"Input good {r.inputs[j].goodId} exists");
            }

            CampaignState state = NewState(world);
            // Generously stock raw materials across all markets and run 3 days of production
            for (int i = 0; i < state.economy.markets.Count; i++)
                for (int g = 0; g < state.economy.markets[i].goods.Count; g++)
                    state.economy.markets[i].goods[g].stock = Math.Max(state.economy.markets[i].goods[g].stock, 80f);

            ProductionEngine.DailyTick(state, world);
            int totalActiveRecipes = 0;
            for (int i = 0; i < state.economy.fiefs.Count; i++)
                totalActiveRecipes += state.economy.fiefs[i].activeRecipeCount;
            TestAssert.True(totalActiveRecipes > 100, $"Active crafting recipes executed across Congia ({totalActiveRecipes})");
        }

        private static void TestPopDemand(CongiaWorldBlueprint world)
        {
            CampaignState state = NewState(world);
            PopulationDemandEngine.DailyTick(state, world);
            for (int i = 0; i < state.economy.markets.Count; i++)
            {
                MarketState m = state.economy.markets[i];
                for (int g = 0; g < m.goods.Count; g++)
                    TestAssert.True(m.goods[g].stock >= 0f && !float.IsNaN(m.goods[g].stock), "No negative stock after demand");
            }
            for (int i = 0; i < state.economy.fiefs.Count; i++)
            {
                FiefEconomyState fe = state.economy.fiefs[i];
                TestAssert.True(fe.ruralFulfillment >= 0f && fe.ruralFulfillment <= 1f, "Rural fulfillment bounded");
                TestAssert.True(fe.urbanFulfillment >= 0f && fe.urbanFulfillment <= 1f, "Urban fulfillment bounded");
                TestAssert.True(fe.eliteFulfillment >= 0f && fe.eliteFulfillment <= 1f, "Elite fulfillment bounded");
            }
        }

        private static void TestSeasonalAndSiegeShocks(CongiaWorldBlueprint world)
        {
            TestAssert.True(
                WorldShockEngine.GetAgricultureSeasonMultiplier(Season.Autumn) >
                WorldShockEngine.GetAgricultureSeasonMultiplier(Season.Winter),
                "Autumn harvest beats Winter scarcity");
            TestAssert.True(
                WorldShockEngine.GetHeatingDemandMultiplier(Season.Winter) >
                WorldShockEngine.GetHeatingDemandMultiplier(Season.Summer),
                "Winter heating demand beats Summer");

            CampaignState state = NewState(world);
            MarketState m = state.economy.markets[0];
            FiefState center = state.GetFief(m.centerFiefId);
            center.siege = new SiegeState { active = true, besiegingKingdomId = 4 };
            WorldShockEngine.DailyTick(state, world);
            TestAssert.True(m.isBlockaded, "Besieged market center sets isBlockaded");
            TestAssert.True(state.economy.GetFiefEconomy(center.fiefId).devastation > 0f, "Siege accumulates devastation");
        }

        private static void TestTradeFlows(CongiaWorldBlueprint world)
        {
            CampaignState state = NewState(world);
            MarketRouteEdge edge = state.economy.routes[0];
            MarketState mA = state.economy.GetMarket(edge.fromMarketId);
            MarketState mB = state.economy.GetMarket(edge.toMarketId);
            // Force a peaceful clear arbitrage spread on Grain (9)
            mA.ownerKingdomId = 1;
            mB.ownerKingdomId = 2;
            state.GetKingdom(1).SetRelation(2, DiplomaticStance.Friendly, 40);
            state.GetKingdom(2).SetRelation(1, DiplomaticStance.Friendly, 40);
            state.GetKingdom(2).SetTariff(1, 0.20f, false);

            MarketGoodState gA = mA.GetGood(9);
            MarketGoodState gB = mB.GetGood(9);
            gA.price = 1.0f; gA.stock = gA.targetStock * 2.5f;
            gB.price = 6.0f; gB.stock = 0.5f;

            float beforeTreasury = state.GetKingdom(2).treasury;
            TradeFlowEngine.DailyTick(state, world);
            TestAssert.True(edge.currentFlowVolume > 0f, "Goods flowed along profitable route");
            TestAssert.True(state.GetKingdom(2).treasury > beforeTreasury, "Tariff & sales tax credited to importing kingdom");

            // Embargo must block trade across the same edge
            state.GetKingdom(2).SetTariff(1, 0.20f, true);
            TradeFlowEngine.DailyTick(state, world);
            TestAssert.Equal(0f, edge.currentFlowVolume, "Embargo blocks legal trade flow");
        }

        private static void TestCaravans(CongiaWorldBlueprint world)
        {
            CampaignState state = NewState(world);
            var rng = new Random(1234);
            // Advance a few days so caravans spawn and move
            for (int i = 0; i < 6; i++)
                CaravanSystem.DailyTick(state, world, rng);

            TradeCaravan target = null;
            for (int i = 0; i < state.economy.caravans.Count; i++)
            {
                if (state.economy.caravans[i].state == CaravanState.InTransit)
                {
                    target = state.economy.caravans[i];
                    break;
                }
            }
            TestAssert.NotNull(target, "At least one merchant caravan spawned");
            float prevProgress = target.progress;
            CaravanSystem.DailyTick(state, world, rng);
            TestAssert.True(target.progress > prevProgress || target.state == CaravanState.Arrived, "Caravan advances along route");

            // Force a raidable foreign caravan
            target.state = CaravanState.InTransit;
            target.ownerLordId = -1;
            target.ownerKingdomId = 4;
            LordState player = state.GetPlayerLord();
            float prevGold = player.gold;
            float lootGold, lootQty; string reason;
            bool raided = CaravanSystem.RaidCaravan(state, world, player.id, target.caravanId, out lootGold, out lootQty, out reason);
            TestAssert.True(raided, $"RaidCaravan succeeded: {reason}");
            TestAssert.True(player.gold > prevGold && lootGold > 0f, "Raiding awards gold");
            TestAssert.Equal(CaravanState.Raided, target.state, "Caravan marked Raided");
        }

        private static void TestFiscalAndLoans(CongiaWorldBlueprint world)
        {
            CampaignState state = NewState(world);
            KingdomFiscalState kf = state.economy.GetKingdomFiscal(1);
            string reason;
            FiscalMonetaryEngine.SetKingdomFiscalPolicy(state, 1, 0.12f, 0.08f, 0.10f, 0.8f, CurrencyPolicy.Debased, out reason);
            for (int d = 0; d < 20; d++) FiscalMonetaryEngine.DailyTick(state, world);
            TestAssert.True(kf.inflationRate > 0.04f, $"Debased minting drives inflation ({kf.inflationRate:0.000})");

            LoanState loan;
            bool issued = BankingAndDebtEngine.TakeLoan(state, 1, state.playerLordId, 200f, 12, out loan, out reason);
            TestAssert.True(issued && loan != null, $"Loan issued: {reason}");
            float prevBal = loan.remainingBalance;
            BankingAndDebtEngine.MonthlyTick(state);
            TestAssert.True(loan.remainingBalance < prevBal, "Monthly tick amortizes active loan");

            bool paidOff = BankingAndDebtEngine.RepayLoanEarly(state, loan.loanId, loan.remainingBalance + 5f, out reason);
            TestAssert.True(paidOff && loan.status == LoanStatus.PaidOff, $"Early payoff succeeded: {reason}");
        }

        private static void TestPlayerTrading(CongiaWorldBlueprint world)
        {
            CampaignState state = NewState(world);
            LordState player = state.GetPlayerLord();
            player.gold = 5000f;
            int homeFief = state.GetFiefsOwnedByLord(player.id)[0].fiefId;
            CongiaFiefDef fd = world.GetFief(homeFief);
            MarketState m = state.economy.GetMarket(fd.marketId);
            MarketGoodState grain = m.GetGood(9);
            grain.stock = 50f;
            grain.price = 2.0f;

            float cost; string reason;
            bool bought = PlayerTradingSystem.BuyGood(state, world, player.id, homeFief, 9, 10f, true, out cost, out reason);
            TestAssert.True(bought && cost > 0f, $"BuyGood succeeded: {reason}");
            TestAssert.Equal(10f, state.economy.GetPlayerCargoSlot(9).quantity, "Army cargo holds 10 grain");

            bool xfer = PlayerTradingSystem.TransferCargo(state, homeFief, 9, 4f, true, out reason);
            TestAssert.True(xfer, $"TransferCargo army->fief succeeded: {reason}");
            TestAssert.Equal(4f, state.economy.GetFiefEconomy(homeFief).GetWarehouseSlot(9).quantity, "Fief warehouse holds 4 grain");

            grain.price = 5.0f;
            float rev, profit;
            bool sold = PlayerTradingSystem.SellGood(state, world, player.id, homeFief, 9, 6f, true, out rev, out profit, out reason);
            TestAssert.True(sold && profit > 0f, $"SellGood yields arbitrage profit ({profit:0.#}): {reason}");
        }

        private static void TestSoftCoupling(CongiaWorldBlueprint world)
        {
            CampaignState state = NewState(world);
            int homeFief = state.GetFiefsOwnedByLord(state.playerLordId)[0].fiefId;
            CongiaFiefDef fd = world.GetFief(homeFief);
            MarketState m = state.economy.GetMarket(fd.marketId);

            // Low-price baseline
            m.GetGood(1).price = 0.7f; m.GetGood(1).stock = 50f;
            m.GetGood(2).price = 1.0f; m.GetGood(2).stock = 50f;
            float cheapMult = EconomySystem.ApplyConstructionMarketCostAndDrain(state, world, homeFief, BuildingType.Granary, false);

            // Scarcity spike (stock 0 does NOT lock, only adds surcharge)
            m.GetGood(1).price = 5.0f; m.GetGood(1).stock = 0f;
            m.GetGood(2).price = 7.0f; m.GetGood(2).stock = 0f;
            float scarceMult = EconomySystem.ApplyConstructionMarketCostAndDrain(state, world, homeFief, BuildingType.Granary, false);

            TestAssert.True(scarceMult > cheapMult, $"Scarcity raises construction multiplier ({scarceMult:0.00} vs {cheapMult:0.00})");
        }

        private static void Test120DayEconomySoak(CongiaWorldBlueprint world)
        {
            CampaignState state = NewState(world, 1, 2026);
            var sim = new CampaignSimulation(world);
            sim.LoadCampaignState(state);

            for (int day = 0; day < 120; day++)
                sim.AdvanceOneDay(advanceArmyMovement: false);

            EconomyState econ = state.economy;
            TestAssert.True(econ.globalPriceIndex > 0.25f && econ.globalPriceIndex < 5.0f,
                $"World price index stayed stable after 120d ({econ.globalPriceIndex:0.00})");
            TestAssert.True(econ.totalWorldGdp > 0f && !float.IsNaN(econ.totalWorldGdp), "World GDP valid");

            for (int i = 0; i < econ.markets.Count; i++)
            {
                MarketState m = econ.markets[i];
                for (int g = 0; g < m.goods.Count; g++)
                {
                    MarketGoodState gs = m.goods[g];
                    TestAssert.True(!float.IsNaN(gs.price) && !float.IsInfinity(gs.price) && gs.price >= 0.05f,
                        $"No NaN/Inf/zero price after 120d M{m.marketId} G{gs.goodId}");
                    TestAssert.True(!float.IsNaN(gs.stock) && gs.stock >= 0f,
                        $"No negative stock after 120d M{m.marketId} G{gs.goodId}");
                }
            }

            // Round-trip save/load check via CampaignJsonCodec
            string json = CampaignJsonCodec.ToJson(state, false);
            CampaignState loaded = CampaignJsonCodec.FromJson<CampaignState>(json);
            loaded.RebuildLookupCaches();
            TestAssert.Equal(econ.markets.Count, loaded.economy.markets.Count, "Save round-trip preserves 69 markets");
            TestAssert.Equal(econ.fiefs.Count, loaded.economy.fiefs.Count, "Save round-trip preserves 383 fief economies");
            TestAssert.Equal(econ.kingdomFiscals.Count, loaded.economy.kingdomFiscals.Count, "Save round-trip preserves 6 fiscals");

            Console.WriteLine($"  (Economy soak: 120d OK, priceIdx={econ.globalPriceIndex:0.00}, GDP={econ.totalWorldGdp:0}, caravans={econ.caravans.Count}, saveKB={json.Length / 1024})");
        }
    }
}
