using System;
using System.Collections.Generic;
using System.Linq;
using WarGame;
using WarGame.Campaign;

namespace CampaignSimTests
{
    internal static class TooltipsAndGlossaryTests
    {
        public static void Register(Action<string, Action> run, Func<CongiaWorldBlueprint> getWorld)
        {
            run("Tooltip_TreasuryIncome_RowSumMatchesActualNet", () => TestTreasuryIncome(getWorld()));
            run("Tooltip_CourtshipAndIntrigue_MatchesEngineAndShowsCap", () => TestCourtshipAndIntrigue(getWorld()));
            run("Tooltip_ArmyStrengthAndRegiment_Shows45Cap", () => TestArmyStrengthAnd45Cap(getWorld()));
            run("Tooltip_MarketPrice_UsesPerceivedFogAndShowsStaleAge", () => TestMarketPriceFogAndStale(getWorld()));
            run("Tooltip_ActionPreviews_MatchNetDeltas", () => TestActionPreviews(getWorld()));
            run("MarchPreview_TerrainDaysAndSupplyBurn_MatchSim", () => TestMarchPreviewTerrainAndBurn(getWorld()));
            run("MarchPreview_SupplyExhaustionFlag_AndNoFogLeak", () => TestMarchPreviewDryOutAndNoLeak(getWorld()));
            run("Glossary_AllCoreTermsPresent_SearchAndCategoryFilter", TestGlossaryCatalog);
        }

        private static CampaignState CreateFreshCampaign(CongiaWorldBlueprint world)
        {
            TestAssert.NotNull(world, "world");
            int kId = world.kingdoms[0].id;
            int fId = world.kingdoms[0].capitalFiefId;
            var state = CampaignWorldInitializer.CreateNewCampaign(world, kId, fId, "Aldric", "TestHouse", "#A90D01", 4242);
            EconomySystem.EnsureInitialized(state, world);
            DynastySystem.EnsureInitialized(state);
            CampaignIntelEngine.EnsureInitialized(state, world);
            return state;
        }

        private static void TestTreasuryIncome(CongiaWorldBlueprint world)
        {
            CampaignState state = CreateFreshCampaign(world);
            LordState player = state.GetPlayerLord();
            TestAssert.NotNull(player, "player");

            TooltipBreakdown tb = MathBreakdownBuilder.BuildTreasuryIncome(state, world, player);
            TestAssert.True(tb.HasBreakdownRows, "Treasury breakdown must contain rows");

            float expected = 0f;
            List<FiefState> owned = state.GetFiefsOwnedByLord(player.id);
            for (int i = 0; i < owned.Count; i++)
                expected += FiefGovernanceSystem.ComputeFiefMonthlyEconomy(state, world, owned[i]).netLordIncome;
            expected -= FiefGovernanceSystem.ComputeArmyMonthlyUpkeep(state, world, player);

            TestAssert.Approx(expected, tb.SumIncludedRows(), 0.05f, "sum of included Treasury rows matches net income");
            TestAssert.Approx(expected, tb.finalNumericValue, 0.05f, "Treasury finalNumericValue matches net income");
        }

        private static void TestCourtshipAndIntrigue(CongiaWorldBlueprint world)
        {
            CampaignState state = CreateFreshCampaign(world);
            LordState player = state.GetPlayerLord();
            DynastyCharacter pHead = state.dynasty.GetHouseHead(player.id);
            TestAssert.NotNull(pHead, "player dynasty head");

            // Intrigue: high progress + secrecy + big spy boost must hit 90% hard cap
            var plot = new IntriguePlot
            {
                plotId = state.AllocateId(),
                kind = PlotKind.Slander,
                plotterCharId = pHead.charId,
                plotterHouseLordId = player.id,
                targetCharId = pHead.charId,
                progress = 100f,
                secrecy = 100f,
                spySuccessBoost = 0.50f,
                isActive = true
            };
            float expectedChance = IntrigueAndSecretsEngine.ComputePlotSuccessChance(state, plot);
            TooltipBreakdown itb = MathBreakdownBuilder.BuildIntrigueOdds(state, plot);
            TestAssert.Approx(expectedChance * 100f, itb.finalNumericValue, 0.05f, "Intrigue tooltip matches engine chance");
            TestAssert.True(itb.isCapHit, "Intrigue tooltip should flag cap hit");
            TestAssert.True(itb.rows.Any(r => r.tone == BreakdownTone.Cap && r.valueText.Contains("90%")), "Intrigue cap row should explicitly cite 90%");

            // Courtship: find an eligible target and start a courtship
            DynastyCharacter prospect = state.dynasty.characters.FirstOrDefault(c =>
                c != null && c.isAlive && c.charId != pHead.charId && c.age >= 18 && c.originHouseLordId != player.id);
            if (prospect != null)
            {
                if (CourtshipEngine.StartCourtship(state, pHead.charId, prospect.charId, new Random(7), out ActiveCourtshipRecord rec, out _))
                {
                    TooltipBreakdown cAff = MathBreakdownBuilder.BuildCourtshipApproval(state, world, rec.courtshipId, forHouseApproval: false);
                    TooltipBreakdown cHouse = MathBreakdownBuilder.BuildCourtshipApproval(state, world, rec.courtshipId, forHouseApproval: true);
                    TestAssert.Approx(rec.personalAffection, cAff.finalNumericValue, 0.1f, "Personal Affection matches record");
                    TestAssert.Approx(rec.houseApproval, cHouse.finalNumericValue, 0.1f, "House Approval matches record");
                    TestAssert.True(cHouse.HasBreakdownRows, "House Approval has modifier rows");
                }
            }
        }

        private static void TestArmyStrengthAnd45Cap(CongiaWorldBlueprint world)
        {
            CampaignState state = CreateFreshCampaign(world);
            LordState player = state.GetPlayerLord();
            TestAssert.NotNull(player?.army, "player army");
            if (player.army.squads.Count == 0)
            {
                player.army.squads.Add(new CampaignSquadEntry
                {
                    loadout = EquipmentDatabase.CreateDefaultLoadout(UnitType.Infantry, "Guard Foot"),
                    hpRatio = 1f,
                    originKingdomId = player.kingdomId
                });
            }

            // Stack huge martial + valor to guarantee +45% additive cap
            if (player.profile == null) player.profile = new CharacterProfile();
            if (player.profile.attributes == null) player.profile.attributes = new CharacterAttributes();
            player.profile.attributes.martial = 18;
            player.profile.attributes.valor = 18;

            CampaignSquadEntry sq = player.army.squads[0];
            RegimentRecord reg = RegimentEngine.EnsureRegiment(state, world, player, sq);
            RegimentEngine.SetXpDirect(reg, RegimentEngine.GuardXpThreshold + 100f);

            TooltipBreakdown rtb = MathBreakdownBuilder.BuildRegimentStrength(state, world, player, sq);
            TestAssert.True(rtb.isCapHit, "Regiment tooltip should hit +45% additive cap under stacked bonuses");
            TestAssert.True(rtb.rows.Any(r => r.tone == BreakdownTone.Cap && r.valueText.Contains("+45%")), "Cap row should explicitly mention +45%");
            TestAssert.Approx(CampaignBattleBridge.MaxEffectiveCombatBonusPct * 100f, rtb.finalNumericValue, 0.05f, "Regiment final atk bonus clamped to +45%");

            TooltipBreakdown atb = MathBreakdownBuilder.BuildArmyStrength(state, world, player);
            TestAssert.True(atb.HasBreakdownRows, "Army strength tooltip should contain rows");
            TestAssert.Approx(player.army.GetCombatPower(), atb.finalNumericValue, 0.1f, "Army combat power parity");
        }

        private static void TestMarketPriceFogAndStale(CongiaWorldBlueprint world)
        {
            CampaignState state = CreateFreshCampaign(world);
            LordState player = state.GetPlayerLord();
            MarketState foreign = state.economy.markets.FirstOrDefault(m => m != null && m.ownerKingdomId != player.kingdomId && m.goods.Count > 0);
            TestAssert.NotNull(foreign, "foreign market");
            MarketGoodState gs = foreign.goods[0];

            // Record a stale snapshot 9 days old, then drastically mutate live price
            state.totalDays = 20;
            CampaignIntelEngine.ApplyMarketSnapshotNow(state, player.kingdomId, foreign.marketId, "Caravan");
            float snapPrice = gs.price;
            state.totalDays = 29;
            gs.price = snapPrice * 2.5f + 50f;

            int age = CampaignIntelEngine.GetMarketAgeDays(state, player.kingdomId, foreign.marketId);
            TestAssert.True(age >= 9, $"Expected stale age >= 9, got {age}");

            TooltipBreakdown mtb = MathBreakdownBuilder.BuildMarketPrice(state, world, player.kingdomId, foreign.marketId, gs.goodId);
            TestAssert.True(mtb.badgeText.Contains($"Stale: {age}d"), $"Expected Stale: {age}d badge, got '{mtb.badgeText}'");
            TestAssert.True(Math.Abs(mtb.finalNumericValue - gs.price) > 10f, "Fogged market tooltip must NOT leak live mutated price");
            TestAssert.Approx(snapPrice, mtb.finalNumericValue, 0.05f, "Fogged market tooltip must report perceived snapshot price");
        }

        private static void TestActionPreviews(CongiaWorldBlueprint world)
        {
            CampaignState state = CreateFreshCampaign(world);
            LordState player = state.GetPlayerLord();
            KingdomState foreignK = state.kingdoms.FirstOrDefault(k => k != null && k.id != player.kingdomId);
            TestAssert.NotNull(foreignK, "foreign kingdom");

            // Bribe Gates preview
            TooltipBreakdown bribe = MathBreakdownBuilder.BuildBribeGatesPreview(state, player.kingdomId, foreignK.id);
            TestAssert.True(bribe.finalValueText.Contains(SpyNetworkEngine.BribeGatesCost.ToString("0")), "Bribe gates cost shown");

            // Ransom preview
            DynastyCharacter pHead = state.dynasty.GetHouseHead(player.id);
            float rPrice = CaptivitySystem.ComputeRansomPrice(state, pHead);
            TooltipBreakdown ransomPay = MathBreakdownBuilder.BuildRansomPreview(state, pHead.charId, playerPays: true);
            TestAssert.Approx(-rPrice, ransomPay.finalNumericValue, 0.05f, "Ransom pay delta matches ComputeRansomPrice");

            // Loan preview
            TooltipBreakdown loan = MathBreakdownBuilder.BuildLoanPreview(state, player.kingdomId, player.id, 300f, 12);
            TestAssert.True(loan.HasBreakdownRows && loan.finalNumericValue < 0f, "Loan preview reports negative total interest cost");

            // Fund Grant preview
            var prop = new ResearchProposal { title = "Ballistics", fundingCost = 250f, durationDays = 90, riskLevel = ResearchRiskLevel.Ambitious, isBreakthrough = true, effectSummary = "+Siege" };
            TooltipBreakdown grant = MathBreakdownBuilder.BuildFundGrantPreview(prop);
            TestAssert.Approx(-250f, grant.finalNumericValue, 0.05f, "Fund grant preview delta matches cost");
            TestAssert.True(grant.rows.Any(r => r.tone == BreakdownTone.Cap), "Breakthrough grant row flagged");

            // Trade Sale preview parity vs actual SellGood
            int fId = player.army.currentFiefId;
            CongiaFiefDef fd = world.GetFief(fId);
            MarketState ms = state.economy.GetMarket(fd.marketId);
            int gid = ms.goods[0].goodId;
            float avgPaid = ms.goods[0].price * 0.7f;
            state.economy.playerArmyCargo.Add(new WarehouseSlot { goodId = gid, quantity = 5f, avgPurchasePrice = avgPaid });
            TooltipBreakdown saleTip = MathBreakdownBuilder.BuildTradeSalePreview(state, world, player.id, fId, gid, 2f, avgPaid);
            bool sold = PlayerTradingSystem.SellGood(state, world, player.id, fId, gid, 2f, true, out _, out float actualProfit, out _);
            TestAssert.True(sold, "Test SellGood should succeed");
            TestAssert.Approx(actualProfit, saleTip.finalNumericValue, 0.25f, "Trade sale preview matches actual profit delta");
        }

        private static void TestMarchPreviewTerrainAndBurn(CongiaWorldBlueprint world)
        {
            CampaignState state = CreateFreshCampaign(world);
            LordState player = state.GetPlayerLord();
            int startId = player.army.currentFiefId;
            CongiaFiefDef startDef = world.GetFief(startId);
            TestAssert.NotNull(startDef, "start fief");

            int destId = world.fiefs.FirstOrDefault(f => f != null && f.id != startId && f.id > 0 && CampaignArmySystem.FindPath(state, world, startId, f.id, player.kingdomId).Count > 0)?.id ?? -1;
            TestAssert.True(destId > 0, "reachable destination fief");

            player.army.supplies = 500f;
            MarchPreviewData preview = MarchPreviewCalculator.CalculateToFief(state, world, null, player, destId);
            TestAssert.True(preview.isValid, "March preview must be valid for reachable fief");
            TestAssert.True(preview.travelDays >= 1, "Travel days >= 1");

            int soldiers = LogisticsSystem.GetSoldierCount(player.army);
            float expectedBurn = soldiers * LogisticsSystem.DailySupplyPerSoldier * preview.travelDays;
            TestAssert.Approx(expectedBurn, preview.totalSupplyBurn, 0.05f, "Supply burn matches soldiers * DailySupplyPerSoldier * days");
            TestAssert.True(!preview.runsDryMidMarch, "500 supplies should not flag dry-out on short march");

            // Mountain terrain speed must be slower than Plains speed constant
            TestAssert.True(CampaignArmySystem.GetBiomeMovementCost("Grassland", 80f) > CampaignArmySystem.GetBiomeMovementCost("Grassland", 10f), "Mountains slower than plains");
        }

        private static void TestMarchPreviewDryOutAndNoLeak(CongiaWorldBlueprint world)
        {
            CampaignState state = CreateFreshCampaign(world);
            LordState player = state.GetPlayerLord();
            int startId = player.army.currentFiefId;
            int destId = world.fiefs.FirstOrDefault(f => f != null && f.id != startId && CampaignArmySystem.FindPath(state, world, startId, f.id, player.kingdomId).Count >= 2)?.id ?? -1;
            TestAssert.True(destId > 0, "multi-hop destination fief");

            player.army.supplies = 1f;
            MarchPreviewData before = MarchPreviewCalculator.CalculateToFief(state, world, null, player, destId);
            TestAssert.True(before.isValid && before.runsDryMidMarch, "Low supply march must flag runsDryMidMarch");
            TestAssert.True(!string.IsNullOrEmpty(before.warningLine), "Warning line must be populated when running dry");

            // Mutate a shrouded foreign army onto the destination fief and confirm zero fog leak
            LordState enemy = state.lords.FirstOrDefault(l => l != null && l.kingdomId != player.kingdomId && l.army != null);
            if (enemy != null)
            {
                enemy.army.currentFiefId = destId;
                CongiaFiefDef dd = world.GetFief(destId);
                enemy.army.worldX = dd.worldX;
                enemy.army.worldY = dd.worldY;
            }
            MarchPreviewData after = MarchPreviewCalculator.CalculateToFief(state, world, null, player, destId);
            TestAssert.Equal(before.travelDays, after.travelDays, "March preview travelDays invariant under shrouded enemy move");
            TestAssert.Equal(before.summaryLine, after.summaryLine, "March preview summary invariant under shrouded enemy move");
            TestAssert.Equal(before.warningLine, after.warningLine, "March preview warning invariant under shrouded enemy move");
        }

        private static void TestGlossaryCatalog()
        {
            string[] required =
            {
                "Uncia", "Hard Shroud", "Ghost Markers", "Courier Delay",
                "Battle Honors", "Regency", "Honorable Custody", "Debased Coin",
                "Contraband", "Pass-of-Arms", "Spy Strength", "Breakthroughs",
                "Great Works", "Steward AI", "Economic Fog", "Warscore"
            };

            TestAssert.True(GlossaryCatalog.All.Count >= required.Length, "GlossaryCatalog contains all 16 core terms");
            foreach (string term in required)
            {
                GlossaryEntry entry = GlossaryCatalog.All.FirstOrDefault(e => string.Equals(e.title, term, StringComparison.OrdinalIgnoreCase));
                TestAssert.NotNull(entry, $"Glossary term '{term}'");
                TestAssert.True(!string.IsNullOrWhiteSpace(entry.body), $"Glossary body non-empty for '{term}'");
            }

            List<GlossaryEntry> shroudHits = GlossaryCatalog.Filter("SHROUD", GlossaryCategory.All);
            TestAssert.True(shroudHits.Any(e => e.title == "Hard Shroud"), "Case-insensitive search matches title/body");

            List<GlossaryEntry> intelHits = GlossaryCatalog.Filter("", GlossaryCategory.Intel);
            TestAssert.True(intelHits.Count >= 4 && intelHits.All(e => e.category == GlossaryCategory.Intel), "Category filter strictly returns Intel entries");

            List<GlossaryEntry> ecoMatch = GlossaryCatalog.Filter("uncia", GlossaryCategory.Warfare);
            TestAssert.Equal(0, ecoMatch.Count, "Cross-category filter excludes Uncia from Warfare");
        }
    }
}
