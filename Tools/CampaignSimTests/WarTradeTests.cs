using System;
using System.Collections.Generic;
using System.Linq;
using WarGame;
using WarGame.Campaign;

namespace CampaignSimTests
{
    internal static class WarTradeTests
    {
        public static void Register(Action<string, Action> run, Func<CongiaWorldBlueprint> getWorld)
        {
            run("WarTrade_DiplomacyRelations_SuzeraintyAndCallToArms", () => TestDiplomacyAndCallToArms(getWorld()));
            run("WarTrade_AStarPathfinding_IslandSeaCrossingsAndRoads", () => TestPathfindingAndSeaCrossings(getWorld()));
            run("WarTrade_EndToEnd_WarMarchSiegeOccupationPeaceDistribution", () => TestFullWarToDistributionPipeline(getWorld()));
            run("WarTrade_PeaceTreaty_VassalLiberationAndReparations", () => TestVassalLiberationAndReparations(getWorld()));
            run("WarTrade_TwoTierTrade_PactsTariffsEmbargoesAndCharters", () => TestTwoTierTradeDeals(getWorld()));
            run("WarTrade_EdgeCases_TruceExpiry_CapitalRelocation_MultiFiefPeace", () => TestEdgeCasesTruceCapitalMultiFief(getWorld()));
        }

        private static void TestDiplomacyAndCallToArms(CongiaWorldBlueprint world)
        {
            // Real Congia IDs: 1=Balboland (Suzerain), 2=Ottermarch (MerchantRepublic), 3=Pikeland (Vassal of 1), 6=Ledsia (Vassal of 1)
            int startFief = CampaignWorldInitializer.SuggestStartingFief(world, 2);
            var state = CampaignWorldInitializer.CreateNewCampaign(world, 2, startFief, "Titus", "House Iron", "#556677", 301);

            // Verify Congia Day-1 Suzerainty: Balboland (1) -> Pikeland (3) & Ledsia (6)
            TestAssert.Equal(1, state.GetKingdom(3).suzerainKingdomId, "Pikeland (3) suzerain is Balboland (1)");
            TestAssert.Equal(1, state.GetKingdom(6).suzerainKingdomId, "Ledsia (6) suzerain is Balboland (1)");
            TestAssert.Equal(DiplomaticStance.Suzerain, DiplomacyTradeSystem.GetRelation(state, 1, 3), "Balboland->Pikeland Suzerain");
            TestAssert.Equal(DiplomaticStance.Vassal, DiplomacyTradeSystem.GetRelation(state, 3, 1), "Pikeland->Balboland Vassal");

            // Attacking Balboland's vassal Pikeland (3) from Ottermarch (2) MUST pull Suzerain Balboland (1) AND fellow vassal Ledsia (6)!
            bool declared = DiplomacyTradeSystem.DeclareWar(state, world, 2, 3, "War of the Northern Sea", out WarState war, out string msg);
            TestAssert.True(declared, "DeclareWar failed: " + msg);
            TestAssert.NotNull(war, "WarState created");
            TestAssert.True(war.IsAttacker(2), "Ottermarch (2) is attacker");
            TestAssert.True(war.IsDefender(3), "Pikeland (3) is defender");
            TestAssert.True(war.IsDefender(1), "Suzerain Balboland (1) pulled into defender coalition");
            TestAssert.True(war.IsDefender(6), "Fellow vassal Ledsia (6) pulled into defender coalition");
            TestAssert.True(DiplomacyTradeSystem.AreAtWar(state, 2, 1), "AreAtWar(2,1)");

            // Mutual embargoes active during war
            float tariff = DiplomacyTradeSystem.GetEffectiveTariff(state, 2, 3, out bool embargoed);
            TestAssert.True(embargoed && tariff >= 0.99f, "Warring realms are embargoed");

            // Reject duplicate war
            bool dup = DiplomacyTradeSystem.DeclareWar(state, world, 2, 3, null, out _, out _);
            TestAssert.True(!dup, "Cannot declare duplicate war");
        }

        private static void TestPathfindingAndSeaCrossings(CongiaWorldBlueprint world)
        {
            int startFief = CampaignWorldInitializer.SuggestStartingFief(world, 1);
            var state = CampaignWorldInitializer.CreateNewCampaign(world, 1, startFief, "Navigator", "House Sea", "#224499", 302);

            // Test A* pathfinding from mainland fief 1 (Maidenrill) to island fiefs (364, 365, 366, 381, 383)
            int[] islands = { 364, 365, 366, 381, 383 };
            foreach (int islandId in islands)
            {
                var path = CampaignArmySystem.FindPath(state, world, 1, islandId, 1);
                TestAssert.True(path != null && path.Count > 0, $"A* path from fief 1 to island {islandId} must exist");
                TestAssert.Equal(islandId, path[path.Count - 1], $"Path ends at island {islandId}");
                TestAssert.True(path[0] != 1, "Path excludes start fief");

                // Validate every hop in path is an actual land/road/sea neighbor
                int prev = 1;
                foreach (int step in path)
                {
                    var nbs = world.GetAllNeighbors(prev);
                    TestAssert.True(nbs.Contains(step), $"Hop {prev}->{step} is a valid map edge");
                    prev = step;
                }
            }
        }

        private static void TestFullWarToDistributionPipeline(CongiaWorldBlueprint world)
        {
            // Hazelshore (4, FeudalMonarchy) vs Ippolitana (5, NomadicClanMeritocracy) are at war on Day 1!
            int startFief = CampaignWorldInitializer.SuggestStartingFief(world, 4);
            var state = CampaignWorldInitializer.CreateNewCampaign(world, 4, startFief, "Gareth", "House Border", "#993322", 303);
            var player = state.GetPlayerLord();

            var activeWar = DiplomacyTradeSystem.FindActiveWarBetween(state, 4, 5);
            TestAssert.NotNull(activeWar, "Day-1 Hazelshore vs Ippolitana war active");

            // Pick an enemy fief in Ippolitana (5) directly reachable from player's starting fief (or nearest border fief)
            int targetEnemyFief = -1;
            int bestLen = int.MaxValue;
            foreach (var fDef in world.fiefs)
            {
                if (fDef.initialKingdomId != 5) continue;
                var p = CampaignArmySystem.FindPath(state, world, player.army.currentFiefId, fDef.id, 4);
                if (p.Count > 0 && p.Count < bestLen)
                {
                    bestLen = p.Count;
                    targetEnemyFief = fDef.id;
                }
            }
            TestAssert.True(targetEnemyFief > 0, "Found reachable enemy fief in Ippolitana");

            // Give player a strong warhost so siege succeeds cleanly, and clear AI armies out of that specific fief to test pure march+siege
            var targetFief = state.GetFief(targetEnemyFief);
            targetFief.garrisonStrength = 60;
            foreach (var l in state.lords)
            {
                if (l.kingdomId == 5 && l.army.currentFiefId == targetEnemyFief)
                {
                    int cap = state.GetKingdom(5).capitalFiefId;
                    l.army.currentFiefId = cap;
                    var capDef = world.GetFief(cap);
                    l.army.worldX = capDef.worldX;
                    l.army.worldY = capDef.worldY;
                }
            }

            // Order player army march
            bool ordered = CampaignArmySystem.OrderArmyMove(state, world, player.id, targetEnemyFief, out string ordMsg);
            TestAssert.True(ordered, "OrderArmyMove failed: " + ordMsg);
            TestAssert.True(player.army.isMoving && player.army.pathFiefIds.Count > 0, "Player army is moving along A* path");

            // Advance days until player arrives, besieges, and occupies targetEnemyFief (handling any AI field battle if intercepted)
            bool occupiedCallbackFired = false;
            int occupiedFiefFromCb = -1;
            int occupierLordFromCb = -1;
            var rng = new Random(404);

            for (int day = 0; day < 180 && !targetFief.IsOccupied; day++)
            {
                state.AdvanceCalendarDay();
                CampaignArmySystem.DailyTick(
                    state, world, rng,
                    onEncounterTriggered: enc =>
                    {
                        // Auto-resolve any intercepting enemy army with boosted player army so march continues
                        var ctx = CampaignBattleBridge.BuildBattleContext(state, world, enc);
                        var res = CampaignBattleBridge.AutoResolve(ctx, null, rng);
                        res.playerWon = true; // deterministic win for march pipeline test
                        CampaignBattleBridge.ApplyBattleOutcome(state, world, ctx, res);
                        if (player.army.currentFiefId != targetEnemyFief && !player.army.isMoving)
                            CampaignArmySystem.OrderArmyMove(state, world, player.id, targetEnemyFief, out _);
                    },
                    onFiefOccupied: (fid, kid, lid) =>
                    {
                        if (fid == targetEnemyFief)
                        {
                            occupiedCallbackFired = true;
                            occupiedFiefFromCb = fid;
                            occupierLordFromCb = lid;
                        }
                    });
            }

            TestAssert.True(targetFief.IsOccupied, "Target enemy fief became Occupied after march + siege");
            TestAssert.Equal(4, targetFief.occupierKingdomId, "Occupied by Hazelshore (4)");
            TestAssert.True(occupiedCallbackFired && occupiedFiefFromCb == targetEnemyFief, "onFiefOccupied fired");
            TestAssert.True(occupierLordFromCb > 0, "Occupier lord recorded");

            // Recalculate warscore and verify occupying targetEnemyFief strictly increased attacker warscore
            float ws = DiplomacyTradeSystem.RecalculateWarscore(state, world, activeWar);
            int savedOccupier = targetFief.occupierKingdomId;
            targetFief.occupierKingdomId = -1;
            float wsWithoutTarget = DiplomacyTradeSystem.RecalculateWarscore(state, world, activeWar);
            targetFief.occupierKingdomId = savedOccupier;
            DiplomacyTradeSystem.RecalculateWarscore(state, world, activeWar);
            TestAssert.True(ws > wsWithoutTarget, $"Occupation raised attacker warscore ({wsWithoutTarget} -> {ws})");

            // Negotiate & Execute Peace Treaty annexing targetEnemyFief, wired to PoliticsSystem.QueueAnnexedFiefDistribution!
            var draft = new PeaceTreatyDraft
            {
                warId = activeWar.warId,
                proposerKingdomId = 4,
                targetKingdomId = 5,
                cededFiefIds = new List<int> { targetEnemyFief },
                reparationsPct = 0.15f,
                reparationsMonths = 24,
                forceTariffConcession = true,
                truceMonths = 24
            };

            List<PoliticalMotion> queuedMotions = new List<PoliticalMotion>();
            bool peaceOk = DiplomacyTradeSystem.ExecutePeaceTreaty(
                state, world, draft,
                onFiefAnnexed: (fid, victorKid, occLordId) =>
                {
                    var m = PoliticsSystem.QueueAnnexedFiefDistribution(state, world, fid, victorKid, occLordId);
                    if (m != null) queuedMotions.Add(m);
                },
                out List<int> annexedIds,
                out string peaceMsg);

            TestAssert.True(peaceOk, "ExecutePeaceTreaty failed: " + peaceMsg);
            TestAssert.True(!activeWar.isActive, "War marked inactive after peace");
            TestAssert.True(DiplomacyTradeSystem.HasActiveTruce(state, 4, 5), "Truce active after peace");
            TestAssert.True(annexedIds.Contains(targetEnemyFief), "targetEnemyFief in annexedIds");
            TestAssert.Equal(4, targetFief.ownerKingdomId, "Fief transferred to Hazelshore (4)");
            TestAssert.True(!targetFief.IsOccupied, "Occupation cleared after peace");
            TestAssert.True(state.reparations.Any(r => r.payerKingdomId == 5 && r.receiverKingdomId == 4), "Reparations active");

            // PoliticsSystem queued a FeudalMonarchy FiefGrant motion for the annexed fief!
            TestAssert.Equal(1, queuedMotions.Count, "1 FiefGrant motion queued for annexed fief");
            TestAssert.Equal(targetEnemyFief, queuedMotions[0].targetFiefId, "Motion targets annexed fief");

            // Resolve the FiefGrant motion -> fief gets final owner in Kingdom 4!
            for (int d = 0; d < PoliticsSystem.FiefGrantMotionDays + 1; d++)
            {
                state.AdvanceCalendarDay();
                PoliticsSystem.DailyTick(state, world, rng, null);
            }
            TestAssert.True(queuedMotions[0].resolved, "Annexed fief distribution motion resolved");
            var finalOwner = state.GetLord(targetFief.ownerLordId);
            TestAssert.NotNull(finalOwner, "Final fief owner exists");
            TestAssert.Equal(4, finalOwner.kingdomId, "Final fief owner belongs to victor kingdom 4");
        }

        private static void TestVassalLiberationAndReparations(CongiaWorldBlueprint world)
        {
            // Ottermarch (2) attacks Balboland (1) -> pulls vassals Pikeland (3) & Ledsia (6), then liberates Pikeland (3)
            int startFief = CampaignWorldInitializer.SuggestStartingFief(world, 2);
            var state = CampaignWorldInitializer.CreateNewCampaign(world, 2, startFief, "Liberator", "House Free", "#4477AA", 304);

            TestAssert.True(DiplomacyTradeSystem.DeclareWar(state, world, 2, 1, "Liberation War", out WarState war, out string msg), msg);
            TestAssert.Equal(1, state.GetKingdom(3).suzerainKingdomId, "Pikeland (3) starts as Balboland vassal");

            var draft = new PeaceTreatyDraft
            {
                warId = war.warId,
                proposerKingdomId = 2,
                targetKingdomId = 1,
                liberatedVassalKingdomIds = new List<int> { 3 },
                reparationsPct = 0.20f,
                reparationsMonths = 12,
                truceMonths = 12
            };
            float cost = DiplomacyTradeSystem.ComputePeaceTreatyCost(state, world, draft);
            TestAssert.True(cost >= 44f, $"Treaty cost includes vassal liberation (25) + 20% reps (20): got {cost}");

            bool ok = DiplomacyTradeSystem.ExecutePeaceTreaty(state, world, draft, null, out _, out string pMsg);
            TestAssert.True(ok, "Liberation peace treaty failed: " + pMsg);
            TestAssert.Equal(-1, state.GetKingdom(3).suzerainKingdomId, "Pikeland suzerain cleared after liberation");
            TestAssert.Equal(DiplomaticStance.Neutral, DiplomacyTradeSystem.GetRelation(state, 1, 3), "Balboland-Pikeland stance Neutral");
        }

        private static void TestTwoTierTradeDeals(CongiaWorldBlueprint world)
        {
            // Kingdom 1 (Balboland) & Kingdom 2 (Pikeland) are peaceful suzerain/vassal -> ideal for trade tests
            int startFief = CampaignWorldInitializer.SuggestStartingFief(world, 1);
            var state = CampaignWorldInitializer.CreateNewCampaign(world, 1, startFief, "Merchant", "House Coin", "#D4AF37", 305);
            var player = state.GetPlayerLord();
            player.gold = 2000f;

            // Find a player-owned fief with local goods (ensure starting fief has a good or pick one with local goods)
            CongiaFiefDef srcDef = world.GetFief(startFief);
            if (srcDef.localGoodIds == null || srcDef.localGoodIds.Length == 0)
            {
                srcDef = world.fiefs.First(f => f.initialKingdomId == 1 && f.localGoodIds != null && f.localGoodIds.Length > 0);
                state.GetFief(srcDef.id).ownerLordId = player.id;
            }
            int goodId = srcDef.localGoodIds[0];

            // Find a foreign market in Kingdom 2 (Pikeland)
            CongiaMarketDef targetMarket = world.markets.First(m => world.GetFief(m.centerFiefId).initialKingdomId == 2);

            // Tier 1: Sign Kingdom Trade Pact between K1 and K2 -> 0% tariff
            TestAssert.True(DiplomacyTradeSystem.SignKingdomTradePact(state, 1, 2, out string pactMsg), "SignKingdomTradePact: " + pactMsg);
            float tPact = DiplomacyTradeSystem.GetEffectiveTariff(state, 1, 2, out bool embPact);
            TestAssert.True(!embPact && tPact <= 0.001f, $"Trade pact gives 0% tariff (got {tPact})");

            // Estimate profit under 0% tariff
            float profitAt0 = DiplomacyTradeSystem.EstimateCharterProfit(state, world, srcDef.id, targetMarket.id, goodId,
                out float effRate0, out bool blocked0, out string blockR0);
            TestAssert.True(!blocked0 && profitAt0 > 0f, $"Charter profit positive under Trade Pact (profit={profitAt0}, reason={blockR0})");
            TestAssert.Approx(0f, effRate0, 0.001f, "Effective tariff 0% under Trade Pact");

            // Tier 2: Establish personal LordTradeCharter
            float goldBefore = player.gold;
            TestAssert.True(DiplomacyTradeSystem.CreateTradeCharter(state, world, player.id, srcDef.id, targetMarket.id, goodId,
                out LordTradeCharter charter, out string chMsg), "CreateTradeCharter: " + chMsg);
            TestAssert.NotNull(charter, "Charter created");
            TestAssert.True(charter.isActive && charter.monthlyProfitEstimate > 0f, "Charter active with positive profit");
            TestAssert.Approx(goldBefore - DiplomacyTradeSystem.CharterSetupFee, player.gold, 0.01f, "Charter setup fee deducted");

            // Verify strategic category from charter is unlocked via FiefGovernanceSystem.GetLordStrategicCategories!
            var cats = FiefGovernanceSystem.GetLordStrategicCategories(state, world, player.id);
            if (charter.strategicCategory != StrategicGoodCategory.None)
            {
                TestAssert.True(cats.Contains(charter.strategicCategory),
                    $"Strategic good category {charter.strategicCategory} unlocked via active Trade Charter");
            }

            // Tier 1 Embargo between K1 and K2 MUST cancel active cross-realm charters!
            TestAssert.True(DiplomacyTradeSystem.SetKingdomTariff(state, 1, 2, 1.0f, true, out string embMsg), "SetKingdomTariff embargo: " + embMsg);
            float tEmb = DiplomacyTradeSystem.GetEffectiveTariff(state, 1, 2, out bool isEmb);
            TestAssert.True(isEmb && tEmb >= 0.99f, "Embargo effective tariff = 1.0");
            TestAssert.True(!charter.isActive, "Embargo cancelled cross-realm LordTradeCharter!");

            // Attempting new charter during embargo must be blocked
            DiplomacyTradeSystem.EstimateCharterProfit(state, world, srcDef.id, targetMarket.id, goodId, out _, out bool blockedEmb, out _);
            TestAssert.True(blockedEmb, "New charter blocked during embargo");
        }

        private static void TestEdgeCasesTruceCapitalMultiFief(CongiaWorldBlueprint world)
        {
            // Hazelshore (4) vs Ippolitana (5): annex Ippolitana's CAPITAL + 1 more fief, verify capital relocates & truce blocks re-declaring war until expiry!
            int startFief = CampaignWorldInitializer.SuggestStartingFief(world, 4);
            var state = CampaignWorldInitializer.CreateNewCampaign(world, 4, startFief, "Conqueror", "House Crown", "#AA2222", 309);
            var war = DiplomacyTradeSystem.FindActiveWarBetween(state, 4, 5);
            TestAssert.NotNull(war, "Day-1 war active");

            var k5 = state.GetKingdom(5);
            int oldCapId = k5.capitalFiefId;
            int secondFiefId = state.fiefs.First(f => f.ownerKingdomId == 5 && f.fiefId != oldCapId).fiefId;

            // Occupy both fiefs by player
            var player = state.GetPlayerLord();
            foreach (int fid in new[] { oldCapId, secondFiefId })
            {
                var fs = state.GetFief(fid);
                fs.occupierKingdomId = 4;
                fs.occupierLordId = player.id;
                fs.AddWarContribution(player.id, 50f);
            }

            var draft = new PeaceTreatyDraft
            {
                warId = war.warId,
                proposerKingdomId = 4,
                targetKingdomId = 5,
                cededFiefIds = new List<int> { oldCapId, secondFiefId },
                truceMonths = 12
            };
            int annexedCallbackCount = 0;
            bool ok = DiplomacyTradeSystem.ExecutePeaceTreaty(
                state, world, draft,
                onFiefAnnexed: (fid, vKid, occLord) =>
                {
                    annexedCallbackCount++;
                    PoliticsSystem.QueueAnnexedFiefDistribution(state, world, fid, vKid, occLord);
                },
                out List<int> annexed, out string msg);

            TestAssert.True(ok, "Multi-fief capital annexation peace failed: " + msg);
            TestAssert.Equal(2, annexed.Count, "2 fiefs annexed");
            TestAssert.Equal(2, annexedCallbackCount, "onFiefAnnexed fired twice");
            TestAssert.True(k5.capitalFiefId != oldCapId, "Defeated kingdom's capital relocated away from annexed capital");
            TestAssert.Equal(5, state.GetFief(k5.capitalFiefId).ownerKingdomId, "Relocated capital belongs to kingdom 5");

            // Truce must block immediate re-declaration of war
            TestAssert.True(DiplomacyTradeSystem.HasActiveTruce(state, 4, 5), "12-month truce active");
            bool blockedByTruce = DiplomacyTradeSystem.DeclareWar(state, world, 4, 5, null, out _, out string truceReason);
            TestAssert.True(!blockedByTruce && !string.IsNullOrEmpty(truceReason), "War blocked during active truce");

            // Advance past truce expiry -> DeclareWar now allowed!
            state.totalDays += 12 * 30 + 5;
            DiplomacyTradeSystem.DailyTick(state, world, new Random(19), null);
            TestAssert.True(!DiplomacyTradeSystem.HasActiveTruce(state, 4, 5), "Truce expired");
            bool allowedAfterTruce = DiplomacyTradeSystem.DeclareWar(state, world, 4, 5, "Second War", out _, out string war2Msg);
            TestAssert.True(allowedAfterTruce, "DeclareWar allowed after truce expired: " + war2Msg);
        }
    }
}
