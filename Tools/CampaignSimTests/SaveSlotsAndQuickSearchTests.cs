using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using WarGame.Campaign;

namespace CampaignSimTests
{
    internal static class SaveSlotsAndQuickSearchTests
    {
        public static void Register(Action<string, Action> run, Func<CongiaWorldBlueprint> getWorld)
        {
            run("SaveSlots_RollingAutosaveRotationPerCampaign", () => TestRollingAutosaveRotation(getWorld()));
            run("SaveSlots_DynastyGroupingAndSuccessionPersistence", () => TestDynastyGroupingAndSuccession(getWorld()));
            run("SaveSlots_CorruptResilienceAndLatestValidSave", () => TestCorruptResilience(getWorld()));
            run("QuickSearch_AllFiveCategoriesRankedAndCaseInsensitive", () => TestAllFiveCategories(getWorld()));
            run("QuickSearch_TradeGoodArbitrageUsesPerceivedPricesOnly", () => TestPerceivedTradeArbitrage(getWorld()));
            run("QuickSearch_FogOfWarExcludesEnemyArmiesAndRogueBands", () => TestFogOfWarIsolation(getWorld()));
        }

        private static CampaignSimulation CreateCampaign(
            CongiaWorldBlueprint world,
            string saveDir,
            int kingdomIdx,
            string lordName,
            string houseName,
            int seed)
        {
            var store = new CampaignSaveStore(saveDir);
            var sim = new CampaignSimulation(world, store);
            CongiaKingdomDef k = world.kingdoms[kingdomIdx % world.kingdoms.Count];
            int startFief = CampaignWorldInitializer.SuggestStartingFief(world, k.id);
            sim.StartNewCampaign(k.id, startFief, lordName, houseName, "#9E2A2B", seed, guidedQuestsEnabled: false);
            return sim;
        }

        private static void TestRollingAutosaveRotation(CongiaWorldBlueprint world)
        {
            string dir = Path.Combine(Application.persistentDataPath, "SaveSlots_Rolling_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                CampaignSimulation simA = CreateCampaign(world, dir, 0, "Aldric", "Vane", 101);
                CampaignSimulation simB = CreateCampaign(world, dir, 1, "Beric", "Kael", 202);
                CampaignSaveStore store = simA.SaveStore;

                string runA = CampaignRunRegistry.GetOrCreate(simA.State).campaignRunId;
                string runB = CampaignRunRegistry.GetOrCreate(simB.State).campaignRunId;
                TestAssert.True(runA != runB, "Distinct campaigns must have distinct CampaignRunIds");

                // Save Campaign B's manual save + autosave 1 first
                TestAssert.True(store.SaveManualSlot("b_manual", "B Manual", simB.State), "Save B manual");
                TestAssert.True(store.SaveRollingAutosave(simB.State, out string bAuto1), "Save B auto 1");
                TestAssert.Equal(CampaignSaveStore.GetRollingAutosaveSlotName(runB, 1), bAuto1, "B auto slot 1");

                // Rotate Campaign A through 5 autosaves: 1 -> 2 -> 3 -> overwrites 1 -> overwrites 2
                var order = new List<string>();
                for (int i = 1; i <= 5; i++)
                {
                    simA.State.totalDays = i * 30;
                    simA.State.day = 1;
                    simA.State.month = (i % 12) + 1;
                    simA.State.year = 576 + (i / 12);
                    TestAssert.True(store.SaveRollingAutosave(simA.State, out string written), $"Save A auto #{i}");
                    order.Add(written);
                }

                TestAssert.Equal(CampaignSaveStore.GetRollingAutosaveSlotName(runA, 1), order[0], "1st -> slot 1");
                TestAssert.Equal(CampaignSaveStore.GetRollingAutosaveSlotName(runA, 2), order[1], "2nd -> slot 2");
                TestAssert.Equal(CampaignSaveStore.GetRollingAutosaveSlotName(runA, 3), order[2], "3rd -> slot 3");
                TestAssert.Equal(CampaignSaveStore.GetRollingAutosaveSlotName(runA, 1), order[3], "4th overwrites oldest (slot 1)");
                TestAssert.Equal(CampaignSaveStore.GetRollingAutosaveSlotName(runA, 2), order[4], "5th overwrites next oldest (slot 2)");

                // Verify Campaign A has exactly 3 autosave files and Campaign B is completely untouched
                List<CampaignSaveGroup> groups = store.ListGroupedSaves();
                TestAssert.Equal(2, groups.Count, "Exactly 2 campaign groups");

                CampaignSaveGroup grpA = groups.Find(g => g.campaignRunId == runA);
                CampaignSaveGroup grpB = groups.Find(g => g.campaignRunId == runB);
                TestAssert.NotNull(grpA, "Group A present");
                TestAssert.NotNull(grpB, "Group B present");
                TestAssert.Equal(3, grpA.saves.Count, "Campaign A must keep strictly 3 rolling autosaves");
                TestAssert.Equal(2, grpB.saves.Count, "Campaign B saves (manual + auto 1) must be untouched");

                // Verify slot 2 is newest inside A (written on #5), then slot 1 (#4), then slot 3 (#3)
                TestAssert.Equal(2, grpA.saves[0].autosaveSlotIndex, "Newest autosave in A is slot 2");
                TestAssert.Equal(1, grpA.saves[1].autosaveSlotIndex, "Second newest in A is slot 1");
                TestAssert.Equal(3, grpA.saves[2].autosaveSlotIndex, "Oldest in A is slot 3");

                // Verify sidecar .meta.json files are excluded from ListSlots()
                List<string> rawSlots = store.ListSlots();
                for (int i = 0; i < rawSlots.Count; i++)
                {
                    TestAssert.True(!rawSlots[i].EndsWith(".meta", StringComparison.OrdinalIgnoreCase),
                        "ListSlots must exclude .meta.json sidecar files");
                }
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch { }
            }
        }

        private static void TestDynastyGroupingAndSuccession(CongiaWorldBlueprint world)
        {
            string dir = Path.Combine(Application.persistentDataPath, "SaveSlots_Group_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                CampaignSimulation simA = CreateCampaign(world, dir, 0, "Aldric", "House Vane", 303);
                CampaignSimulation simB = CreateCampaign(world, dir, 2, "Cyrus", "House Thorne", 404);
                CampaignSaveStore store = simA.SaveStore;

                string runA = CampaignRunRegistry.GetOrCreate(simA.State).campaignRunId;
                string runB = CampaignRunRegistry.GetOrCreate(simB.State).campaignRunId;

                TestAssert.True(store.SaveManualSlot("vane_gen1", "Vane Gen 1", simA.State), "Save Vane gen 1");

                // Advance Campaign B so it was played after Vane Gen 1
                TestAssert.True(store.SaveManualSlot("thorne_1", "Thorne Y1", simB.State), "Save Thorne");

                // Simulate ruler succession in Campaign A with different ruler & shifted house name
                LordState player = simA.State.GetPlayerLord();
                player.name = "Garrick the Heir";
                player.houseName = "Cadet Branch Vane";
                simA.State.year = 598;
                simA.State.totalDays = 22 * 360;
                TestAssert.True(store.SaveManualSlot("vane_gen2", "Vane Gen 2", simA.State), "Save Vane gen 2");

                // Also round-trip load Vane Gen 2 and verify CampaignRunId persists
                CampaignState reloaded = store.LoadSlot("vane_gen2");
                TestAssert.NotNull(reloaded, "Reload Vane Gen 2");
                TestAssert.Equal(runA, CampaignRunRegistry.GetOrCreate(reloaded).campaignRunId,
                    "Reloaded save must preserve original CampaignRunId");

                List<CampaignSaveGroup> groups = store.ListGroupedSaves();
                TestAssert.Equal(2, groups.Count, "Two distinct dynasty groups");
                TestAssert.Equal(runA, groups[0].campaignRunId, "Newest-played dynasty (Vane) must sort first");
                TestAssert.Equal("House Vane", groups[0].houseName, "Original dynasty House Name must persist across succession");
                TestAssert.Equal(2, groups[0].saves.Count, "Both generations stay grouped under Vane");
                TestAssert.Equal("Vane Gen 2", groups[0].saves[0].saveName, "Newest save sorts first within group");
                TestAssert.Equal("Garrick the Heir", groups[0].saves[0].rulerName, "Metadata reflects successor ruler name");
                TestAssert.Equal("Vane Gen 1", groups[0].saves[1].saveName, "Older save sorts second within group");
                TestAssert.Equal(runB, groups[1].campaignRunId, "Older campaign (Thorne) sorts second");
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch { }
            }
        }

        private static void TestCorruptResilience(CongiaWorldBlueprint world)
        {
            string dir = Path.Combine(Application.persistentDataPath, "SaveSlots_Corrupt_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                CampaignSimulation sim = CreateCampaign(world, dir, 0, "Elena", "Valen", 505);
                CampaignSaveStore store = sim.SaveStore;

                // 1. Valid save
                TestAssert.True(store.SaveManualSlot("good_save", "Good Save", sim.State), "Save valid slot");

                // 2. Truncated save WITH intact sidecar (newer timestamp on disk)
                TestAssert.True(store.SaveManualSlot("trunc_with_meta", "Truncated Meta Save", sim.State), "Save slot to corrupt");
                string truncPath = store.GetSlotFilePath("trunc_with_meta");
                string raw = File.ReadAllText(truncPath);
                File.WriteAllText(truncPath, raw.Substring(0, Math.Max(32, raw.Length / 3)));
                File.SetLastWriteTimeUtc(truncPath, DateTime.UtcNow.AddMinutes(5));

                // 3. Raw empty file without sidecar
                string emptyPath = store.GetSlotFilePath("empty_save");
                File.WriteAllText(emptyPath, string.Empty);

                // 4. Raw plain-text garbage without sidecar
                string garbagePath = store.GetSlotFilePath("garbage_save");
                File.WriteAllText(garbagePath, "not a json save file at all!!!");

                // 5. Truncated JSON without sidecar (tests PureJsonReader silent-stop guard)
                string cutNoMetaPath = store.GetSlotFilePath("cut_nometa");
                File.WriteAllText(cutNoMetaPath, "{ \"saveName\": \"broken\", \"kingdoms\": [");

                List<SaveSlotMetadata> all = store.ListAllSlotMetadata();
                TestAssert.Equal(5, all.Count, "All 5 files surfaced cleanly without throwing");

                SaveSlotMetadata good = all.Find(m => m.slotId == "good_save");
                SaveSlotMetadata tm = all.Find(m => m.slotId == "trunc_with_meta");
                SaveSlotMetadata em = all.Find(m => m.slotId == "empty_save");
                SaveSlotMetadata gb = all.Find(m => m.slotId == "garbage_save");
                SaveSlotMetadata cm = all.Find(m => m.slotId == "cut_nometa");

                TestAssert.True(good != null && !good.isCorrupt, "Valid save not marked corrupt");
                TestAssert.True(tm != null && tm.isCorrupt, "Truncated save with sidecar flagged corrupt");
                TestAssert.True(em != null && em.isCorrupt, "Empty save flagged corrupt");
                TestAssert.True(gb != null && gb.isCorrupt, "Garbage save flagged corrupt");
                TestAssert.True(cm != null && cm.isCorrupt, "Truncated save without sidecar flagged corrupt");

                // LoadSlot must return null instead of throwing or returning partial CampaignState
                TestAssert.True(store.LoadSlot("cut_nometa") == null, "LoadSlot returns null on truncated JSON");
                TestAssert.True(store.LoadSlot("garbage_save") == null, "LoadSlot returns null on garbage JSON");

                // GetLatestValidSave skips all corrupt files and returns good_save
                SaveSlotMetadata latest = store.GetLatestValidSave();
                TestAssert.NotNull(latest, "GetLatestValidSave finds valid save");
                TestAssert.Equal("good_save", latest.slotId, "GetLatestValidSave skips newer corrupt saves");

                // Deleting the only valid save makes GetLatestValidSave return null
                TestAssert.True(store.DeleteSlot("good_save"), "Delete valid save");
                TestAssert.True(store.GetLatestValidSave() == null, "GetLatestValidSave returns null when only corrupt saves exist");
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch { }
            }
        }

        private static void TestAllFiveCategories(CongiaWorldBlueprint world)
        {
            string dir = Path.Combine(Application.persistentDataPath, "QS_Cats_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                CampaignSimulation sim = CreateCampaign(world, dir, 0, "Quicksilver", "Starcrest", 606);
                CampaignState st = sim.State;

                // 1. Fief (383 fiefs)
                CongiaFiefDef sampleFief = world.fiefs[10];
                List<QuickSearchResult> fiefRes = CampaignQuickSearch.Search(st, world, sampleFief.name.ToUpperInvariant());
                TestAssert.True(fiefRes.Exists(r => r.category == QuickSearchCategory.Fief && r.entityId == sampleFief.id && r.categoryTag == "[Fief]"),
                    $"Fief search finds {sampleFief.name}");

                // 2. Kingdom (6 kingdoms)
                KingdomState sampleK = st.kingdoms[0];
                List<QuickSearchResult> kRes = CampaignQuickSearch.Search(st, world, sampleK.name.ToLowerInvariant());
                TestAssert.True(kRes.Exists(r => r.category == QuickSearchCategory.Kingdom && r.entityId == sampleK.id && r.categoryTag == "[Kingdom]"),
                    $"Kingdom search finds {sampleK.name}");

                // 3. Good (71 goods)
                CongiaGoodDef sampleGood = world.goods.Find(g => g != null && g.name.IndexOf("Silk", StringComparison.OrdinalIgnoreCase) >= 0) ?? world.goods[0];
                List<QuickSearchResult> gRes = CampaignQuickSearch.Search(st, world, sampleGood.name.ToLowerInvariant());
                TestAssert.True(gRes.Exists(r => r.category == QuickSearchCategory.Good && !r.isSubRow && r.goodId == sampleGood.id && r.categoryTag == "[Good]"),
                    $"Good search finds {sampleGood.name}");

                // 4. Noble (living lord)
                List<QuickSearchResult> nRes = CampaignQuickSearch.Search(st, world, "quicksil");
                TestAssert.True(nRes.Exists(r => r.category == QuickSearchCategory.Noble && r.categoryTag == "[Noble]" && r.title == "Quicksilver"),
                    "Noble search finds player lord Quicksilver");

                // 5. Army (player warhost)
                List<QuickSearchResult> aRes = CampaignQuickSearch.Search(st, world, "warhost");
                TestAssert.True(aRes.Exists(r => r.category == QuickSearchCategory.Army && r.categoryTag == "[Army]"),
                    "Army search finds player warhost");

                // Ranking check: prefix match ranks ahead of mid-string match
                string oldName0 = world.fiefs[0].name;
                string oldName1 = world.fiefs[1].name;
                world.fiefs[0].name = "Zebraton";
                world.fiefs[1].name = "AlphaZebra";
                try
                {
                    List<QuickSearchResult> rankRes = CampaignQuickSearch.Search(st, world, "zebra");
                    int idxPrefix = rankRes.FindIndex(r => r.title == "Zebraton");
                    int idxMid = rankRes.FindIndex(r => r.title == "AlphaZebra");
                    TestAssert.True(idxPrefix >= 0 && idxMid >= 0 && idxPrefix < idxMid,
                        "Prefix match must rank ahead of mid-string match");
                }
                finally
                {
                    world.fiefs[0].name = oldName0;
                    world.fiefs[1].name = oldName1;
                }

                // Top-25 hard cap check
                List<QuickSearchResult> broadRes = CampaignQuickSearch.Search(st, world, "a", 25);
                TestAssert.True(broadRes.Count <= 25, $"Results capped at 25 (got {broadRes.Count})");
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch { }
            }
        }

        private static void TestPerceivedTradeArbitrage(CongiaWorldBlueprint world)
        {
            string dir = Path.Combine(Application.persistentDataPath, "QS_Arb_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                CampaignSimulation sim = CreateCampaign(world, dir, 0, "Marcus", "Aurelian", 707);
                CampaignState st = sim.State;
                LordState player = st.GetPlayerLord();
                int viewerKId = player.kingdomId;

                CongiaGoodDef silk = world.goods.Find(g => g != null && g.name.IndexOf("Silk", StringComparison.OrdinalIgnoreCase) >= 0) ?? world.goods[0];
                TestAssert.NotNull(silk, "Good exists");

                // Advance clock to day 50
                st.totalDays = 50;

                // Clear perceived market snapshots to verify "No scouted market prices yet"
                CampaignIntelState intel = CampaignIntelEngine.GetIntelState(st);
                FactionIntelSnapshot sn = intel.GetOrCreateSnapshot(viewerKId);
                sn.markets.Clear();
                sn.RebuildCaches();

                // Set wild live prices in economy to prove they NEVER leak
                TestAssert.True(st.economy.markets.Count >= 3, "At least 3 markets exist");
                MarketState m0 = st.economy.markets[0];
                MarketState m1 = st.economy.markets[1];
                MarketState m2 = st.economy.markets[2];

                MarketGoodState g0 = m0.GetGood(silk.id);
                MarketGoodState g1 = m1.GetGood(silk.id);
                MarketGoodState g2 = m2.GetGood(silk.id);
                if (g0 != null) g0.price = 1f;     // unvisited live bait (must be IGNORED)
                if (g1 != null) g1.price = 9999f;  // unvisited live bait (must be IGNORED)
                if (g2 != null) g2.price = 12345f; // unvisited live bait (must be IGNORED)

                GoodArbitrageSummary emptyArb = CampaignQuickSearch.ComputeGoodArbitrage(st, world, viewerKId, silk.id);
                TestAssert.True(!emptyArb.hasScoutedPrices, "No perceived data -> hasScoutedPrices == false");

                List<QuickSearchResult> emptyRes = CampaignQuickSearch.Search(st, world, silk.name);
                TestAssert.True(emptyRes.Exists(r => r.isPlaceholderRow && r.title == CampaignQuickSearch.NoScoutedPricesText),
                    "Unscouted good displays 'No scouted market prices yet'");

                // Seed ONLY perceived snapshots for m0 (buy=18u, day 46 -> Stale: 4d) and m1 (sell=74u, day 38 -> Stale: 12d)
                // Leave m2 UNVISITED even though its live price is 12345u!
                sn.markets.Add(new PerceivedMarketSnapshot
                {
                    marketId = m0.marketId,
                    centerFiefId = m0.centerFiefId,
                    lastReportedDay = 46,
                    goods = new List<PerceivedGoodPrice> { new PerceivedGoodPrice { goodId = silk.id, price = 18f } }
                });
                sn.markets.Add(new PerceivedMarketSnapshot
                {
                    marketId = m1.marketId,
                    centerFiefId = m1.centerFiefId,
                    lastReportedDay = 38,
                    goods = new List<PerceivedGoodPrice> { new PerceivedGoodPrice { goodId = silk.id, price = 74f } }
                });
                sn.RebuildCaches();

                GoodArbitrageSummary arb = CampaignQuickSearch.ComputeGoodArbitrage(st, world, viewerKId, silk.id);
                TestAssert.True(arb.hasScoutedPrices, "Perceived arbitrage populated");
                TestAssert.Equal(m0.marketId, arb.bestBuyMarketId, "Min-buy comes strictly from perceived m0");
                TestAssert.Approx(18f, arb.bestBuyPrice, 0.01f, "Buy price matches perceived 18u");
                TestAssert.Equal(4, arb.bestBuyAgeDays, "Buy age is 50 - 46 = 4d");

                TestAssert.Equal(m1.marketId, arb.bestSellMarketId, "Max-sell comes strictly from perceived m1 (ignoring live m2=12345u)");
                TestAssert.Approx(74f, arb.bestSellPrice, 0.01f, "Sell price matches perceived 74u");
                TestAssert.Equal(12, arb.bestSellAgeDays, "Sell age is 50 - 38 = 12d");

                List<QuickSearchResult> res = CampaignQuickSearch.Search(st, world, silk.name);
                QuickSearchResult buyRow = res.Find(r => r.isBuyRow && r.goodId == silk.id);
                QuickSearchResult sellRow = res.Find(r => r.isSellRow && r.goodId == silk.id);
                TestAssert.NotNull(buyRow, "Buy sub-row emitted");
                TestAssert.NotNull(sellRow, "Sell sub-row emitted");
                TestAssert.Equal("Stale: 4d", buyRow.ageBadge, "Buy row badge is Stale: 4d");
                TestAssert.Equal("Stale: 12d", sellRow.ageBadge, "Sell row badge is Stale: 12d");
                TestAssert.Equal(CampaignActionTarget.FocusMarketEconomy, buyRow.route.target, "Buy row jumps to Economy View");
                TestAssert.Equal(m0.centerFiefId, buyRow.route.entityId, "Buy row focuses best-buy market fief");
                TestAssert.Equal(silk.id, buyRow.route.goodId, "Buy row selects trade good filter");
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch { }
            }
        }

        private static void TestFogOfWarIsolation(CongiaWorldBlueprint world)
        {
            string dir = Path.Combine(Application.persistentDataPath, "QS_Fog_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                CampaignSimulation sim = CreateCampaign(world, dir, 0, "Seraph", "Dawn", 808);
                CampaignState st = sim.State;
                CampaignFeatureFlagsRegistry.Get(st).enableFogOfWar = true;

                // Ensure an enemy lord exists with a sentinel warhost house name
                LordState player = st.GetPlayerLord();
                LordState enemy = st.lords.Find(l => l != null && l.kingdomId != player.kingdomId);
                TestAssert.NotNull(enemy, "Enemy lord exists");
                enemy.houseName = "ZZX_HIDDEN_ENEMY_HOST";

                // Plant an undiscovered Bandit Hideout and a hidden Rogue Band with sentinel names
                RogueWorldState rogues = RogueStateRegistry.GetOrCreate(st);
                rogues.hideouts.Add(new RogueHideoutState
                {
                    hideoutId = 9991,
                    name = "ZZX_SECRET_HIDEOUT",
                    isDiscovered = false,
                    isCleared = false
                });
                rogues.bands.Add(new RogueBandState
                {
                    bandId = 9992,
                    name = "ZZX_ROGUE_RAIDERS",
                    status = RogueBandStatus.Active
                });

                List<QuickSearchResult> r1 = CampaignQuickSearch.Search(st, world, "ZZX_HIDDEN_ENEMY_HOST");
                List<QuickSearchResult> r2 = CampaignQuickSearch.Search(st, world, "ZZX_SECRET_HIDEOUT");
                List<QuickSearchResult> r3 = CampaignQuickSearch.Search(st, world, "ZZX_ROGUE_RAIDERS");
                List<QuickSearchResult> r4 = CampaignQuickSearch.Search(st, world, "ZZX_");

                TestAssert.True(!r1.Exists(r => r.category == QuickSearchCategory.Army), "Shrouded enemy warhost excluded from [Army] search");
                TestAssert.Equal(0, r2.Count, "Undiscovered bandit hideout excluded from search");
                TestAssert.Equal(0, r3.Count, "Hidden rogue band excluded from search");
                TestAssert.True(!r4.Exists(r => r.category == QuickSearchCategory.Army), "Broad sentinel prefix matches zero enemy armies");
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch { }
            }
        }
    }
}
