using System;
using System.Collections.Generic;
using UnityEngine;
using WarGame;
using WarGame.Campaign;
using Random = System.Random;

namespace CampaignSimTests
{
    internal static class IntelAndSpyTests
    {
        public static void Register(Action<string, Action> run, Func<CongiaWorldBlueprint> getWorld)
        {
            run("Intel_HardShroud_PerceivedVsActualFiefFlip", () => TestHardShroudPerceivedOwnershipFlip(getWorld()));
            run("Intel_CavalryRatio_ScalesSightRadius", () => TestCavalrySightRadiusScaling(getWorld()));
            run("Intel_GhostMarker_CreationAndDecay", () => TestGhostMarkerCreationAndDecay(getWorld()));
            run("Intel_CourierDelay_Scales1To5Days", () => TestCourierDelayScaling(getWorld()));
            run("Intel_EconomicFog_StaleSnapshotAndRefresh", () => TestEconomicFogAndRefresh(getWorld()));
            run("Spy_NetworkStrength_Tiers25_55_80", () => TestSpyNetworkStrengthTiers(getWorld()));
            run("Spy_ActiveOp_RevealArmyOrders", () => TestRevealArmyOrdersOp(getWorld()));
            run("Spy_ActiveOp_BribeSiegeGates", () => TestBribeSiegeGatesOp(getWorld()));
            run("Spy_ActiveOp_BoostIntriguePlot", () => TestBoostIntriguePlotOp(getWorld()));
            run("Spy_ActiveOp_FeedFalseIntel_RedirectsAI", () => TestFeedFalseIntelRedirectsAi(getWorld()));
            run("Intel_SymmetricAI_NoStallWhenBlind", () => TestSymmetricAiNoStall(getWorld()));
            run("Spy_CounterIntel_DiscoveryAndDiplomaticFallout", () => TestCounterIntelDiscovery(getWorld()));
            run("Intel_SaveLoad_RoundTrip", () => TestSaveLoadRoundTrip(getWorld()));
        }

        private static CampaignState CreateFreshState(CongiaWorldBlueprint world, int seed = 7701)
        {
            int kId = 4; // Hazelshore (at war with K5 on Day 1)
            int fId = CampaignWorldInitializer.SuggestStartingFief(world, kId);
            var state = CampaignWorldInitializer.CreateNewCampaign(world, kId, fId, "Varyn", "House Vesper", "#3A6EA5", seed);
            DynastySystem.EnsureInitialized(state, new Random(seed));
            CampaignIntelEngine.EnsureInitialized(state, world);
            return state;
        }

        private static FiefState FindDistantForeignFief(CampaignState state, CongiaWorldBlueprint world, int myKingdomId, float minDist = 25f)
        {
            LordState player = state.GetPlayerLord();
            Vector2 pPos = new Vector2(player.army.worldX, player.army.worldY);
            for (int i = 0; i < state.fiefs.Count; i++)
            {
                FiefState f = state.fiefs[i];
                if (f == null || f.ownerKingdomId == myKingdomId) continue;
                if (CampaignIntelEngine.GetFiefVisibility(state, myKingdomId, f.fiefId) == IntelVisibility.Live) continue;
                CongiaFiefDef fd = world.GetFief(f.fiefId);
                if (fd == null) continue;
                if (Vector2.Distance(pPos, new Vector2(fd.worldX, fd.worldY)) >= minDist)
                    return f;
            }
            return null;
        }

        private static int FindOtherKingdomId(CampaignState state, int myKingdomId, bool preferAtWar = false)
        {
            int fallback = -1;
            for (int i = 0; i < state.kingdoms.Count; i++)
            {
                KingdomState k = state.kingdoms[i];
                if (k == null || k.id == myKingdomId) continue;
                if (preferAtWar && DiplomacyTradeSystem.AreAtWar(state, myKingdomId, k.id)) return k.id;
                if (fallback < 0) fallback = k.id;
            }
            return fallback;
        }

        private static void TestHardShroudPerceivedOwnershipFlip(CongiaWorldBlueprint world)
        {
            var state = CreateFreshState(world);
            LordState player = state.GetPlayerLord();
            FiefState remote = FindDistantForeignFief(state, world, player.kingdomId);
            TestAssert.NotNull(remote, "Distant shrouded fief exists");

            int originalOwner = remote.ownerKingdomId;
            int newOwner = FindOtherKingdomId(state, player.kingdomId, preferAtWar: false);
            if (newOwner == originalOwner) newOwner = 1;
            if (newOwner == originalOwner) newOwner = 2;

            TestAssert.Equal(IntelVisibility.HardShroud, CampaignIntelEngine.GetFiefVisibility(state, player.kingdomId, remote.fiefId), "Remote fief starts under Hard Shroud");

            // Flip owner under shroud
            remote.ownerKingdomId = newOwner;
            CampaignIntelEngine.DailyTick(state, world, new Random(1));

            PerceivedFiefIntel perceived = CampaignIntelEngine.GetPerceivedFief(state, player.kingdomId, remote.fiefId);
            TestAssert.Equal(originalOwner, perceived.perceivedOwnerKingdomId, "Shrouded fief still shows old owner");

            // Courier report arrives and reveals new owner
            CampaignIntelEngine.QueueFiefReport(state, world, player.kingdomId, remote, includeGarrison: true, includeStructures: true, "Test Scout", forcedDelayDays: 1);
            state.AdvanceCalendarDay();
            CampaignIntelEngine.DailyTick(state, world, new Random(2));

            PerceivedFiefIntel updated = CampaignIntelEngine.GetPerceivedFief(state, player.kingdomId, remote.fiefId);
            TestAssert.Equal(newOwner, updated.perceivedOwnerKingdomId, "Courier report updates perceived owner");
            TestAssert.True(updated.hasGarrisonIntel, "Garrison intel populated by scout report");
        }

        private static void TestCavalrySightRadiusScaling(CongiaWorldBlueprint world)
        {
            var infArmy = new CampaignArmyState();
            infArmy.squads.Add(new CampaignSquadEntry
            {
                hpRatio = 1f,
                loadout = new SquadLoadout { unitType = UnitType.Infantry, secondary = SecondaryType.None }
            });

            var cavArmy = new CampaignArmyState();
            cavArmy.squads.Add(new CampaignSquadEntry
            {
                hpRatio = 1f,
                loadout = new SquadLoadout { unitType = UnitType.Cavalry, secondary = SecondaryType.LightSteed }
            });

            float infSight = CampaignIntelEngine.ComputeArmySightRadius(infArmy);
            float cavSight = CampaignIntelEngine.ComputeArmySightRadius(cavArmy);
            TestAssert.True(cavSight > infSight * 1.4f, $"Cavalry sight ({cavSight:0.0}) should far exceed infantry ({infSight:0.0})");

            // Verify live visibility detection gap between infSight and cavSight
            var state = CreateFreshState(world);
            LordState player = state.GetPlayerLord();
            int enemyKId = FindOtherKingdomId(state, player.kingdomId, preferAtWar: true);
            LordState enemy = state.GetLordsInKingdom(enemyKId)[0];
            TestAssert.NotNull(enemy, "Enemy lord exists");

            // Move player & enemy to an isolated point away from all fiefs and other friendly lords
            for (int i = 0; i < state.lords.Count; i++)
            {
                if (state.lords[i] != null && !state.lords[i].isPlayer && state.lords[i].kingdomId == player.kingdomId && state.lords[i].army != null)
                {
                    state.lords[i].army.worldX = -50f;
                    state.lords[i].army.worldY = -50f;
                }
            }
            // Pick a guaranteed empty ocean point (outside any fief radius of 6.5)
            float bestX = 5f, bestY = 5f;
            for (float cy = 5f; cy <= 95f; cy += 10f)
            {
                for (float cx = 5f; cx <= 195f; cx += 10f)
                {
                    bool clear = true;
                    for (int i = 0; i < state.fiefs.Count; i++)
                    {
                        CongiaFiefDef fd = world.GetFief(state.fiefs[i].fiefId);
                        if (fd != null && Vector2.Distance(new Vector2(fd.worldX, fd.worldY), new Vector2(cx, cy)) < 18f)
                        {
                            clear = false;
                            break;
                        }
                    }
                    if (clear) { bestX = cx; bestY = cy; cx = 999f; cy = 999f; }
                }
            }
            player.army.worldX = bestX;
            player.army.worldY = bestY;
            player.army.squads = new List<CampaignSquadEntry>(infArmy.squads);
            enemy.army.worldX = bestX + (infSight + 1.5f);
            enemy.army.worldY = bestY;
            CampaignIntelEngine.RefreshAllLiveVision(state, world, false);
            TestAssert.True(!CampaignIntelEngine.IsEnemyArmyVisible(state, player.kingdomId, enemy.id),
                $"Infantry (sight {infSight:0.0}) cannot spot army at dist {infSight + 1.5f:0.0} from ({bestX},{bestY})");

            player.army.squads = new List<CampaignSquadEntry>(cavArmy.squads);
            CampaignIntelEngine.RefreshAllLiveVision(state, world, false);
            TestAssert.True(CampaignIntelEngine.IsEnemyArmyVisible(state, player.kingdomId, enemy.id),
                $"Cavalry (sight {cavSight:0.0}) spots same enemy army with outrider sight bonus");
        }

        private static void TestGhostMarkerCreationAndDecay(CongiaWorldBlueprint world)
        {
            var state = CreateFreshState(world);
            LordState player = state.GetPlayerLord();
            int enemyKId = FindOtherKingdomId(state, player.kingdomId, preferAtWar: true);
            LordState enemy = state.GetLordsInKingdom(enemyKId)[0];

            // Place enemy adjacent to player -> live vision
            enemy.army.worldX = player.army.worldX + 2f;
            enemy.army.worldY = player.army.worldY;
            if (enemy.army.GetActiveSquadCount() == 0)
            {
                enemy.army.squads.Add(new CampaignSquadEntry { hpRatio = 1f, loadout = new SquadLoadout { unitType = UnitType.Infantry } });
            }
            CampaignIntelEngine.RefreshAllLiveVision(state, world, false);
            TestAssert.True(CampaignIntelEngine.IsEnemyArmyVisible(state, player.kingdomId, enemy.id), "Enemy visible when adjacent");

            // Enemy leaves vision -> drops Ghost Marker
            enemy.army.worldX = 195f;
            enemy.army.worldY = 95f;
            CampaignIntelEngine.RefreshAllLiveVision(state, world, emitDepartureGhosts: true);

            List<ArmyGhostMarker> ghosts = CampaignIntelEngine.GetGhostMarkers(state, player.kingdomId);
            ArmyGhostMarker found = ghosts.Find(g => g.lordId == enemy.id);
            TestAssert.NotNull(found, "Ghost marker spawned on vision loss");
            int seenDay = found.lastSeenDay;

            // Advance 15 days -> Ghost Marker decays and vanishes
            for (int d = 0; d < CampaignIntelEngine.GhostMarkerMaxAgeDays + 1; d++)
            {
                state.AdvanceCalendarDay();
                CampaignIntelEngine.DailyTick(state, world, new Random(10 + d));
            }

            ghosts = CampaignIntelEngine.GetGhostMarkers(state, player.kingdomId);
            TestAssert.True(ghosts.Find(g => g.lordId == enemy.id) == null, $"Ghost marker from day {seenDay} decayed after 14+ days");
        }

        private static void TestCourierDelayScaling(CongiaWorldBlueprint world)
        {
            var state = CreateFreshState(world);
            LordState player = state.GetPlayerLord();
            int nearDelay = CampaignIntelEngine.ComputeCourierDelayDays(state, world, player.kingdomId, player.army.worldX + 2f, player.army.worldY);
            int farDelay = CampaignIntelEngine.ComputeCourierDelayDays(state, world, player.kingdomId, player.army.worldX + 160f, player.army.worldY + 80f);
            TestAssert.Equal(1, nearDelay, "Near sighting has 1-day courier delay");
            TestAssert.Equal(5, farDelay, "Far sighting capped at 5-day courier delay");

            FiefState remote = FindDistantForeignFief(state, world, player.kingdomId);
            int oldOwner = remote.ownerKingdomId;
            int flippedOwner = oldOwner == 1 ? 2 : 1;
            remote.ownerKingdomId = flippedOwner;

            CampaignIntelEngine.QueueFiefReport(state, world, player.kingdomId, remote, true, true, "Scout", forcedDelayDays: 3);
            for (int d = 0; d < 2; d++)
            {
                state.AdvanceCalendarDay();
                CampaignIntelEngine.DailyTick(state, world, new Random(d));
                TestAssert.Equal(oldOwner, CampaignIntelEngine.GetPerceivedFief(state, player.kingdomId, remote.fiefId).perceivedOwnerKingdomId,
                    $"Report must not arrive early on day +{d + 1}");
            }
            state.AdvanceCalendarDay();
            CampaignIntelEngine.DailyTick(state, world, new Random(9));
            TestAssert.Equal(flippedOwner, CampaignIntelEngine.GetPerceivedFief(state, player.kingdomId, remote.fiefId).perceivedOwnerKingdomId,
                "Report arrives on exact arrivalDay (+3)");
        }

        private static void TestEconomicFogAndRefresh(CongiaWorldBlueprint world)
        {
            var state = CreateFreshState(world);
            LordState player = state.GetPlayerLord();
            MarketState foreignMkt = null;
            for (int i = 0; i < state.economy.markets.Count; i++)
            {
                MarketState m = state.economy.markets[i];
                if (m != null && m.ownerKingdomId != player.kingdomId &&
                    !DiplomacyTradeSystem.AreAtWar(state, player.kingdomId, m.ownerKingdomId) &&
                    CampaignIntelEngine.GetFiefVisibility(state, player.kingdomId, m.centerFiefId) != IntelVisibility.Live)
                {
                    foreignMkt = m;
                    break;
                }
            }
            TestAssert.NotNull(foreignMkt, "Foreign un-scouted market exists");
            int goodId = foreignMkt.goods[0].goodId;
            float snapPrice = CampaignIntelEngine.GetPerceivedMarket(state, world, player.kingdomId, foreignMkt.marketId).GetGood(goodId).price;

            // Mutate live market price & advance 4 days
            foreignMkt.goods[0].price = snapPrice * 2.1f;
            for (int d = 0; d < 4; d++)
            {
                state.AdvanceCalendarDay();
                CampaignIntelEngine.DailyTick(state, world, new Random(20 + d));
            }
            float stillStale = CampaignIntelEngine.GetPerceivedMarket(state, world, player.kingdomId, foreignMkt.marketId).GetGood(goodId).price;
            TestAssert.Approx(snapPrice, stillStale, 0.01f, "Un-scouted market price stays stale");
            TestAssert.True(CampaignIntelEngine.GetMarketAgeDays(state, player.kingdomId, foreignMkt.marketId) >= 4, "Market age tracks elapsed days");

            // Caravan arrival refreshes snapshot after courier delay
            var caravan = new TradeCaravan
            {
                ownerKingdomId = player.kingdomId,
                destMarketId = foreignMkt.marketId,
                destFiefId = foreignMkt.centerFiefId,
                worldX = 0f,
                worldY = 0f
            };
            CampaignIntelEngine.ReportCaravanIntel(state, world, caravan);
            for (int d = 0; d < 5; d++)
            {
                state.AdvanceCalendarDay();
                CampaignIntelEngine.DailyTick(state, world, new Random(40 + d));
            }
            float refreshed = CampaignIntelEngine.GetPerceivedMarket(state, world, player.kingdomId, foreignMkt.marketId).GetGood(goodId).price;
            TestAssert.Approx(snapPrice * 2.1f, refreshed, 0.05f, "Caravan report refreshes stale market price");

            // Trade pact sync also queues refresh
            foreignMkt.goods[0].price = snapPrice * 3.0f;
            DiplomacyTradeSystem.SetRelation(state, player.kingdomId, foreignMkt.ownerKingdomId, DiplomaticStance.Friendly);
            var existingDeal = state.GetTradeDeal(player.kingdomId, foreignMkt.ownerKingdomId);
            if (existingDeal == null)
            {
                existingDeal = new KingdomTradeDeal { kingdomA = player.kingdomId, kingdomB = foreignMkt.ownerKingdomId, isTradePact = true, expiresOnDay = state.totalDays + 90 };
                state.tradeDeals.Add(existingDeal);
            }
            else
            {
                existingDeal.isTradePact = true;
                existingDeal.isEmbargo = false;
                existingDeal.expiresOnDay = state.totalDays + 90;
            }
            CampaignIntelEngine.GetIntelState(state).lastTradePactSyncDay = -999;
            CampaignIntelEngine.QueueTradePactMarketIntel(state, world);
            for (int d = 0; d < 5; d++)
            {
                state.AdvanceCalendarDay();
                CampaignIntelEngine.DailyTick(state, world, new Random(55 + d));
            }
            float pactPrice = CampaignIntelEngine.GetPerceivedMarket(state, world, player.kingdomId, foreignMkt.marketId).GetGood(goodId).price;
            TestAssert.Approx(snapPrice * 3.0f, pactPrice, 0.05f, "Trade Pact refreshes foreign market snapshot");
        }

        private static void TestSpyNetworkStrengthTiers(CongiaWorldBlueprint world)
        {
            var state = CreateFreshState(world);
            LordState player = state.GetPlayerLord();
            player.gold = 1000f;
            int targetKId = FindOtherKingdomId(state, player.kingdomId, preferAtWar: true);

            // Base growth vs High House Council Cunning/Intrigue scaling
            float baseGrowth = SpyNetworkEngine.ComputeDailyGrowth(state, player.kingdomId, targetKId);
            DynastyCharacter pHead = state.dynasty.GetHouseHead(player.id);
            pHead.intrigue = 15;
            float boostedGrowth = SpyNetworkEngine.ComputeDailyGrowth(state, player.kingdomId, targetKId);
            TestAssert.True(boostedGrowth > baseGrowth, "Higher intrigue scales daily spy growth");

            TestAssert.True(SpyNetworkEngine.DeployNetwork(state, player.id, targetKId, out SpyNetworkState net, out string err), err);
            net.strength = 26f;
            TestAssert.True(net.HasBorderTier && !net.HasInlandTier && !net.HasMovementTier, "Tier 25 unlocks Border only");

            net.strength = 60f;
            TestAssert.True(net.HasBorderTier && net.HasInlandTier && !net.HasMovementTier, "Tier 55 unlocks Inland/Capital/Markets");

            net.strength = 85f;
            TestAssert.True(net.HasMovementTier, "Tier 80 unlocks enemy army movements");
            CampaignIntelEngine.DailyTick(state, world, new Random(77));
            FactionIntelSnapshot sn = CampaignIntelEngine.GetIntelState(state).GetSnapshot(player.kingdomId);
            TestAssert.True(sn.spyRevealedFiefIds.Count > 0, "80+ network lifts shroud on target fiefs");
            TestAssert.True(sn.spyRevealedLordIds.Count > 0, "80+ network tracks enemy lords");
        }

        private static void TestRevealArmyOrdersOp(CongiaWorldBlueprint world)
        {
            var state = CreateFreshState(world);
            LordState player = state.GetPlayerLord();
            player.gold = 500f;
            int targetKId = FindOtherKingdomId(state, player.kingdomId, preferAtWar: true);
            LordState enemy = state.GetLordsInKingdom(targetKId)[0];
            enemy.army.targetFiefId = player.army.currentFiefId;
            enemy.army.targetWorldX = player.army.worldX;
            enemy.army.targetWorldY = player.army.worldY;

            SpyNetworkEngine.DeployNetwork(state, player.id, targetKId, out SpyNetworkState net, out _);
            net.strength = 40f;
            TestAssert.True(SpyNetworkEngine.ExecuteRevealArmyOrders(state, world, player.kingdomId, targetKId, enemy.id, out string msg), msg);
            state.AdvanceCalendarDay();
            CampaignIntelEngine.DailyTick(state, world, new Random(88));

            ArmyOrderReveal reveal = CampaignIntelEngine.GetRevealedOrder(state, player.kingdomId, enemy.id);
            TestAssert.NotNull(reveal, "Revealed enemy army orders stored");
            TestAssert.Equal(player.army.currentFiefId, reveal.destFiefId, "Revealed destination matches enemy order");
        }

        private static void TestBribeSiegeGatesOp(CongiaWorldBlueprint world)
        {
            var state = CreateFreshState(world);
            LordState player = state.GetPlayerLord();
            player.gold = 500f;
            int targetKId = FindOtherKingdomId(state, player.kingdomId, preferAtWar: true);
            FiefState targetFief = state.GetFiefsOwnedByKingdom(targetKId)[0];
            targetFief.siege.active = true;
            targetFief.siege.besiegingArmyLordId = player.id;
            targetFief.siege.besiegingKingdomId = player.kingdomId;
            targetFief.siege.wallIntegrity = 100f;
            targetFief.siege.siegeProgress = 10f;

            SpyNetworkEngine.DeployNetwork(state, player.id, targetKId, out SpyNetworkState net, out _);
            net.strength = 50f;
            TestAssert.True(SpyNetworkEngine.ExecuteBribeSiegeGates(state, player.kingdomId, targetKId, targetFief.fiefId, out string msg), msg);
            TestAssert.True(targetFief.siege.wallIntegrity < 85f, "Wall integrity immediately cut by gate bribery");
            TestAssert.True(targetFief.siege.siegeProgress > 30f, "Siege progress immediately boosted");
            TestAssert.True(CampaignIntelEngine.GetSiegeSabotageMultiplier(state, targetFief.fiefId) > 1.2f, "Daily siege multiplier active");
        }

        private static void TestBoostIntriguePlotOp(CongiaWorldBlueprint world)
        {
            var state = CreateFreshState(world);
            LordState player = state.GetPlayerLord();
            player.gold = 500f;
            int targetKId = FindOtherKingdomId(state, player.kingdomId, preferAtWar: true);
            LordState enemy = state.GetLordsInKingdom(targetKId)[0];
            DynastyCharacter enemyChar = state.dynasty.GetHouseHead(enemy.id);
            TestAssert.True(IntrigueAndSecretsEngine.StartPlot(state, player.id, PlotKind.Slander, enemyChar.charId, -1, out IntriguePlot plot, out _), "Plot started");
            float prevProg = plot.progress;

            SpyNetworkEngine.DeployNetwork(state, player.id, targetKId, out SpyNetworkState net, out _);
            net.strength = 50f;
            TestAssert.True(SpyNetworkEngine.ExecuteBoostIntriguePlot(state, player.kingdomId, targetKId, plot.plotId, out string msg), msg);
            TestAssert.True(plot.progress > prevProg + 15f, "Plot progress boosted");
            TestAssert.True(plot.spySuccessBoost >= 0.17f, "Plot spySuccessBoost increased");
        }

        private static void TestFeedFalseIntelRedirectsAi(CongiaWorldBlueprint world)
        {
            var state = CreateFreshState(world);
            LordState player = state.GetPlayerLord();
            player.gold = 500f;
            int targetKId = FindOtherKingdomId(state, player.kingdomId, preferAtWar: true);
            LordState aiLord = state.GetLordsInKingdom(targetKId)[0];
            aiLord.army.isMoving = false;
            aiLord.army.isInSiege = false;
            aiLord.army.isAtSea = false;
            aiLord.army.rebuildDaysRemaining = 0f;
            while (aiLord.army.squads.Count < 6)
                aiLord.army.squads.Add(new CampaignSquadEntry { hpRatio = 1f, loadout = new SquadLoadout { unitType = UnitType.Infantry } });

            FiefState decoyFief = state.GetFiefsOwnedByKingdom(targetKId)[0];
            SpyNetworkEngine.DeployNetwork(state, player.id, targetKId, out SpyNetworkState net, out _);
            net.strength = 75f;
            TestAssert.True(SpyNetworkEngine.ExecuteFeedFalseIntel(state, world, player.kingdomId, targetKId, decoyFief.fiefId, 600f, out DecoyArmyIntel decoy, out string msg), msg);
            TestAssert.NotNull(decoy, "Decoy planted");

            List<KnownArmyIntel> aiSees = CampaignIntelEngine.GetAiKnownEnemyArmies(state, aiLord);
            TestAssert.True(aiSees.Exists(e => e.isDecoy), "AI perception contains phantom decoy");

            CampaignArmySystem.DailyTick(state, world, null, new Random(101), null, null, advanceMovement: false);
            TestAssert.True(aiLord.army.isMoving, "AI warhost reacts and marches toward planted false intel");
        }

        private static void TestSymmetricAiNoStall(CongiaWorldBlueprint world)
        {
            var state = CreateFreshState(world);
            LordState player = state.GetPlayerLord();
            int enemyKId = FindOtherKingdomId(state, player.kingdomId, preferAtWar: true);
            LordState aiLord = state.GetLordsInKingdom(enemyKId)[0];
            aiLord.army.isMoving = false;
            aiLord.army.isInSiege = false;
            aiLord.army.isAtSea = false;
            aiLord.army.rebuildDaysRemaining = 0f;
            while (aiLord.army.squads.Count < 6)
                aiLord.army.squads.Add(new CampaignSquadEntry { hpRatio = 1f, loadout = new SquadLoadout { unitType = UnitType.Infantry } });

            // Strip all live/ghost enemy vision from AI snapshot
            FactionIntelSnapshot sn = CampaignIntelEngine.GetIntelState(state).GetSnapshot(enemyKId);
            sn.liveEnemyLordIds.Clear();
            sn.spyRevealedLordIds.Clear();
            sn.ghostMarkers.Clear();
            sn.decoys.Clear();
            sn.SyncLiveSets();

            state.totalDays = CampaignArmySystem.AiStrategicBrainIntervalDays;
            CampaignArmySystem.DailyTick(state, world, null, new Random(202), null, null, advanceMovement: false);
            TestAssert.True(aiLord.army.isMoving, "Blind AI warhost uses fallback rule and never stalls");
        }

        private static void TestCounterIntelDiscovery(CongiaWorldBlueprint world)
        {
            var state = CreateFreshState(world);
            LordState player = state.GetPlayerLord();
            player.gold = 500f;
            int targetKId = FindOtherKingdomId(state, player.kingdomId, preferAtWar: false);

            SpyNetworkEngine.DeployNetwork(state, player.id, targetKId, out SpyNetworkState net, out _);
            net.strength = 60f;
            SpyNetworkEngine.SetCounterIntelPosture(state, targetKId, CounterIntelPosture.Purge);
            float passiveRisk = SpyNetworkEngine.GetCounterIntelDiscoveryChance(state, net);
            SpyNetworkEngine.SetCounterIntelPosture(state, targetKId, CounterIntelPosture.Passive);
            float lowRisk = SpyNetworkEngine.GetCounterIntelDiscoveryChance(state, net);
            TestAssert.True(passiveRisk > lowRisk * 3f, "Purge posture raises counter-intel discovery risk");

            int opBefore = state.GetKingdom(targetKId).GetRelation(player.kingdomId).opinion;
            TestAssert.True(SpyNetworkEngine.TriggerCounterIntelDiscovery(state, net, 30f, "Test Sweep", out _), "Discovery triggered");
            int opAfter = state.GetKingdom(targetKId).GetRelation(player.kingdomId).opinion;
            TestAssert.Approx(30f, net.strength, 0.1f, "Network strength burned on discovery");
            TestAssert.True(opAfter < opBefore, $"Diplomatic opinion dropped ({opBefore} -> {opAfter})");
        }

        private static void TestSaveLoadRoundTrip(CongiaWorldBlueprint world)
        {
            var state = CreateFreshState(world);
            LordState player = state.GetPlayerLord();
            player.gold = 500f;
            int targetKId = FindOtherKingdomId(state, player.kingdomId, preferAtWar: true);
            SpyNetworkEngine.DeployNetwork(state, player.id, targetKId, out SpyNetworkState net, out _);
            net.strength = 65f;
            SpyNetworkEngine.SetCounterIntelPosture(state, targetKId, CounterIntelPosture.Vigilant);
            FiefState remote = FindDistantForeignFief(state, world, player.kingdomId);
            CampaignIntelEngine.QueueFiefReport(state, world, player.kingdomId, remote, true, true, "SaveTest", forcedDelayDays: 4);

            string json = CampaignSaveStore.SerializeToJson(state, prettyPrint: false);
            CampaignState loaded = CampaignSaveStore.DeserializeFromJson(json);
            TestAssert.NotNull(loaded, "Loaded campaign state");
            TestAssert.NotNull(loaded.dynasty.intel, "Intel state restored");
            SpyNetworkState loadedNet = SpyNetworkEngine.GetNetwork(loaded, player.kingdomId, targetKId);
            TestAssert.NotNull(loadedNet, "Spy network restored");
            TestAssert.Approx(65f, loadedNet.strength, 0.1f, "Spy network strength preserved");
            TestAssert.Equal(CounterIntelPosture.Vigilant, SpyNetworkEngine.GetCounterIntelPosture(loaded, targetKId), "Counter-Intel posture preserved");
            TestAssert.True(CampaignIntelEngine.GetPendingReportCount(loaded, player.kingdomId) >= 1, "Pending courier reports preserved");
        }
    }
}
