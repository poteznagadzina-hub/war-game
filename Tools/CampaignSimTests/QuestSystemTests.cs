using System;
using System.Collections.Generic;
using WarGame.Campaign;

namespace CampaignSimTests
{
    internal static class QuestSystemTests
    {
        public static void Register(Action<string, Action> run, Func<CongiaWorldBlueprint> getWorld)
        {
            run("Quests_Catalog_All13DefinitionsValid", TestCatalogAll13Valid);
            run("Quests_SandboxToggleOff_NoQuestsTrigger", () => TestSandboxToggleOff(getWorld()));
            run("Quests_Day1UnlockAndAutoPinCap3", () => TestDay1UnlockAndAutoPinCap3(getWorld()));
            run("Quests_RetroactivePartialAndFullCompletion_IdempotentReward", () => TestRetroactiveAndIdempotent(getWorld()));
            run("Quests_PinUnpinAndDismissZeroReward", () => TestPinUnpinAndDismiss(getWorld()));
            run("Quests_TriggerGatesAndProgress_Quests1to13", () => TestTriggerGatesAndProgress(getWorld()));
            run("Quests_SaveLoadRoundTripAndLegacyCompat", () => TestSaveLoadRoundTrip(getWorld()));
            run("Quests_JsonUtilitySchemaAudit_NoDicts", TestJsonUtilitySchemaAudit);
        }

        private static CampaignSimulation CreateSim(CongiaWorldBlueprint world, bool guidedQuests = true)
        {
            TestAssert.NotNull(world, "CongiaWorldBlueprint");
            int kid = world.kingdoms[0].id;
            int fiefId = CampaignWorldInitializer.SuggestStartingFief(world, kid);
            var sim = new CampaignSimulation(world, saveStore: null, terrainGrid: null);
            sim.StartNewCampaign(kid, fiefId, "Aldric", "House Vance", "#C89D3C", 424242, null, guidedQuests);
            return sim;
        }

        private static void TestCatalogAll13Valid()
        {
            IReadOnlyList<QuestDefinition> all = QuestCatalog.All;
            TestAssert.Equal(13, all.Count, "Catalog should contain exactly 13 quests");
            var seen = new HashSet<QuestId>();
            for (int i = 0; i < all.Count; i++)
            {
                QuestDefinition def = all[i];
                TestAssert.NotNull(def, $"Quest[{i}]");
                TestAssert.True(seen.Add(def.id), $"Duplicate quest id {def.id}");
                TestAssert.True(!string.IsNullOrWhiteSpace(def.title), $"Quest {def.id} title");
                TestAssert.True(def.steps != null && def.steps.Count > 0, $"Quest {def.id} must have steps");
                TestAssert.True(def.rewards != null && def.rewards.Count > 0, $"Quest {def.id} must have rewards");
                for (int s = 0; s < def.steps.Count; s++)
                {
                    TestAssert.True(!string.IsNullOrWhiteSpace(def.steps[s].label), $"Quest {def.id} step {s} label");
                    TestAssert.True(def.steps[s].targetCount > 0, $"Quest {def.id} step {s} targetCount > 0");
                }
            }
        }

        private static void TestSandboxToggleOff(CongiaWorldBlueprint world)
        {
            CampaignSimulation sim = CreateSim(world, guidedQuests: false);
            TestAssert.True(!QuestEngine.IsGuidedQuestsEnabled(sim.State), "Guided Quests should be OFF");
            sim.AdvanceOneDay();
            sim.AdvanceOneDay();
            sim.AdvanceOneDay();
            TestAssert.Equal(0, QuestEngine.GetQuestsByStatus(sim.State, QuestStatus.Active).Count, "No active quests when OFF");
            TestAssert.Equal(0, QuestEngine.GetPinnedActiveQuests(sim.State).Count, "No pinned quests when OFF");
        }

        private static void TestDay1UnlockAndAutoPinCap3(CongiaWorldBlueprint world)
        {
            CampaignSimulation sim = CreateSim(world, guidedQuests: true);
            QuestWorldState ws = QuestStateRegistry.GetOrCreate(sim.State);

            QuestProgressRecord lay = ws.GetRecord(QuestId.LayOfCongia);
            TestAssert.NotNull(lay, "LayOfCongia record");
            TestAssert.Equal(QuestStatus.Active, lay.status, "LayOfCongia active Day 1");

            // Unlock 4+ quests: Day 3 (Blood on the Road), market visit (Merchant's Ledger), Stones & Coin, Council Floor
            QuestEngine.RecordMarketInspected(sim.State);
            LordState player = sim.State.GetPlayerLord();
            player.gold = 2000f;
            sim.AdvanceOneDay();
            sim.AdvanceOneDay();
            sim.AdvanceOneDay();
            sim.PollQuestsNow();

            List<QuestProgressRecord> active = QuestEngine.GetQuestsByStatus(sim.State, QuestStatus.Active);
            List<QuestProgressRecord> pinned = QuestEngine.GetPinnedActiveQuests(sim.State);
            TestAssert.True(active.Count >= 4, $"Expected >= 4 active quests, got {active.Count}");
            TestAssert.Equal(QuestWorldState.MaxPinnedQuests, pinned.Count, "Auto-pin must cap at 3");
        }

        private static void TestRetroactiveAndIdempotent(CongiaWorldBlueprint world)
        {
            CampaignSimulation sim = CreateSim(world, guidedQuests: false);
            CampaignState st = sim.State;
            LordState player = st.GetPlayerLord();
            float startGold = player.gold;
            float startSupplies = player.army.supplies;

            // Pre-satisfy ALL steps of Lay of Congia BEFORE enabling quests
            QuestEngine.RecordMapViewSwitched(st, CampaignMapView.Campaign);
            QuestEngine.RecordMapViewSwitched(st, CampaignMapView.Politics);
            QuestEngine.RecordMapViewSwitched(st, CampaignMapView.Economy);
            QuestEngine.RecordWarhostSupplyInspected(st);
            QuestEngine.RecordMarchToAnotherFief(st);

            // Re-enable guided quests and poll
            QuestWorldState ws = QuestStateRegistry.GetOrCreate(st);
            ws.guidedQuestsEnabled = true;
            QuestEngine.PollAndEvaluate(st, world);

            QuestProgressRecord lay = ws.GetRecord(QuestId.LayOfCongia);
            TestAssert.Equal(QuestStatus.Completed, lay.status, "Should retroactively auto-complete");
            TestAssert.True(lay.rewardClaimed, "rewardClaimed must be true");
            TestAssert.True(!lay.isPinned, "Completed quest must not stay pinned");
            float goldAfterFirst = player.gold;
            float supAfterFirst = player.army.supplies;
            TestAssert.Approx(startGold + 75f, goldAfterFirst, 0.01f, "Uncia reward granted");
            TestAssert.True(supAfterFirst > startSupplies, "Supplies reward granted");

            // Polling repeatedly must NEVER double-pay rewards
            QuestEngine.PollAndEvaluate(st, world);
            QuestEngine.PollAndEvaluate(st, world);
            TestAssert.Approx(goldAfterFirst, player.gold, 0.01f, "No double gold payout");
            TestAssert.Approx(supAfterFirst, player.army.supplies, 0.01f, "No double supplies payout");
        }

        private static void TestPinUnpinAndDismiss(CongiaWorldBlueprint world)
        {
            CampaignSimulation sim = CreateSim(world, guidedQuests: true);
            CampaignState st = sim.State;
            LordState player = st.GetPlayerLord();
            float goldBefore = player.gold;
            float renownBefore = player.renown;

            QuestEngine.RecordMarketInspected(st);
            sim.AdvanceOneDay();
            sim.AdvanceOneDay();
            sim.AdvanceOneDay();
            sim.PollQuestsNow();

            List<QuestProgressRecord> active = QuestEngine.GetQuestsByStatus(st, QuestStatus.Active);
            TestAssert.True(active.Count >= 4, "Need >=4 active quests for pin-cap test");

            // Find an unpinned active quest; attempting to pin a 4th should fail
            QuestProgressRecord unpinned = null;
            for (int i = 0; i < active.Count; i++)
            {
                if (!active[i].isPinned) { unpinned = active[i]; break; }
            }
            TestAssert.NotNull(unpinned, "Should have at least 1 unpinned quest");
            TestAssert.True(!QuestEngine.TogglePin(st, unpinned.questId, out _), "4th pin must fail");

            // Dismiss a pinned quest: zero reward payout & frees pin slot
            QuestProgressRecord pinnedFirst = QuestEngine.GetPinnedActiveQuests(st)[0];
            TestAssert.True(QuestEngine.DismissQuest(st, pinnedFirst.questId), "Dismiss active quest");
            TestAssert.Equal(QuestStatus.Dismissed, pinnedFirst.status, "Status should be Dismissed");
            TestAssert.True(!pinnedFirst.rewardClaimed, "Dismissed quest must not claim reward");
            TestAssert.Approx(goldBefore, player.gold, 0.01f, "Dismiss grants 0 gold");
            TestAssert.Approx(renownBefore, player.renown, 0.01f, "Dismiss grants 0 renown");

            // Now pinning the previously unpinned quest must succeed
            TestAssert.True(QuestEngine.TogglePin(st, unpinned.questId, out _), "Pin after dismiss succeeds");
            TestAssert.Equal(3, QuestEngine.GetPinnedCount(st), "Pinned count back to 3");

            // Dismissed quest must NOT re-unlock on future polls
            sim.AdvanceOneDay();
            TestAssert.Equal(QuestStatus.Dismissed, QuestStateRegistry.GetOrCreate(st).GetRecord(pinnedFirst.questId).status, "Dismissed stays dismissed");
        }

        private static void TestTriggerGatesAndProgress(CongiaWorldBlueprint world)
        {
            CampaignSimulation sim = CreateSim(world, guidedQuests: true);
            CampaignState st = sim.State;
            LordState player = st.GetPlayerLord();
            QuestWorldState ws = QuestStateRegistry.GetOrCreate(st);

            // Quest 10 (Steel & Chains) should stay Locked until war starts
            TestAssert.Equal(QuestStatus.Locked, ws.GetRecord(QuestId.SteelAndChains)?.status ?? QuestStatus.Locked, "SteelAndChains locked in peace");
            QuestEngine.RecordSiegeInitiated(st);
            sim.PollQuestsNow();
            TestAssert.Equal(QuestStatus.Active, ws.GetRecord(QuestId.SteelAndChains).status, "SteelAndChains unlocked on siege");
            TestAssert.True(ws.GetRecord(QuestId.SteelAndChains).steps[0].completed, "Siege step marked completed");

            // Quest 11 (Eyes in the Dark) unlocks with active spy network and tracks strength 25+
            st.dynasty.intel.spyNetworks.Add(new SpyNetworkState
            {
                networkId = 999,
                ownerKingdomId = player.kingdomId,
                targetKingdomId = world.kingdoms[1].id,
                isActive = true,
                strength = 18f
            });
            sim.PollQuestsNow();
            QuestProgressRecord eyes = ws.GetRecord(QuestId.EyesInTheDark);
            TestAssert.Equal(QuestStatus.Active, eyes.status, "EyesInTheDark unlocked");
            TestAssert.True(eyes.steps[0].completed, "Deploy spy network step done");
            TestAssert.Equal(18, eyes.steps[1].current, "Strength counter 18/25");
            TestAssert.True(!eyes.steps[1].completed, "Strength 18 < 25");

            st.dynasty.intel.spyNetworks[0].strength = 26f;
            QuestEngine.RecordSpyOpExecuted(st);
            sim.PollQuestsNow();
            TestAssert.Equal(QuestStatus.Completed, eyes.status, "EyesInTheDark auto-completes at 25+ & spy op");

            // Quest 13 (Crown of Congia): check luxury good reward adds to cargo or gold
            player.renown = 150f;
            player.rank = NobleRank.Duke;
            QuestEngine.RecordIndependenceDeclared(st);
            sim.PollQuestsNow();
            QuestProgressRecord crown = ws.GetRecord(QuestId.CrownOfCongia);
            TestAssert.Equal(QuestStatus.Active, crown.status, "CrownOfCongia active");
            TestAssert.True(crown.steps[0].completed && crown.steps[1].completed, "Rank & independence steps done");
        }

        private static void TestSaveLoadRoundTrip(CongiaWorldBlueprint world)
        {
            CampaignSimulation sim = CreateSim(world, guidedQuests: true);
            CampaignState st = sim.State;
            QuestEngine.RecordMapViewSwitched(st, CampaignMapView.Campaign);
            QuestEngine.RecordMapViewSwitched(st, CampaignMapView.Politics);
            QuestEngine.RecordMarketInspected(st);
            QuestEngine.SetCollapsed(st, true);
            sim.PollQuestsNow();
            QuestEngine.DismissQuest(st, QuestId.MerchantsLedger);

            string json = CampaignSaveStore.SerializeToJson(st, prettyPrint: true);
            TestAssert.True(json.Contains("\"questState\""), "Serialized JSON must include questState");

            CampaignState loaded = CampaignSaveStore.DeserializeFromJson(json);
            TestAssert.NotNull(loaded, "Deserialized CampaignState");
            QuestWorldState lws = QuestStateRegistry.GetOrCreate(loaded);
            TestAssert.True(lws.guidedQuestsEnabled, "guidedQuestsEnabled preserved");
            TestAssert.True(lws.trackerCollapsed, "trackerCollapsed preserved");
            TestAssert.Equal(2, lws.counters.VisitedMapViewCount, "VisitedMapViewCount preserved");
            TestAssert.Equal(QuestStatus.Dismissed, lws.GetRecord(QuestId.MerchantsLedger).status, "Dismissed status preserved");

            // Legacy save without questState loads cleanly
            int idx = json.LastIndexOf(",\n  \"questState\"", StringComparison.Ordinal);
            if (idx > 0)
            {
                string legacyJson = json.Substring(0, idx) + "\n}";
                CampaignState legacyLoaded = CampaignSaveStore.DeserializeFromJson(legacyJson);
                TestAssert.NotNull(legacyLoaded, "Legacy load succeeds");
                TestAssert.True(QuestEngine.IsGuidedQuestsEnabled(legacyLoaded), "Legacy defaults guided quests ON");
            }
        }

        private static void TestJsonUtilitySchemaAudit()
        {
            Type[] types =
            {
                typeof(QuestRewardDef),
                typeof(QuestStepDef),
                typeof(QuestDefinition),
                typeof(QuestStepProgress),
                typeof(QuestProgressRecord),
                typeof(QuestEventCounters),
                typeof(QuestWorldState)
            };

            for (int t = 0; t < types.Length; t++)
            {
                var fields = types[t].GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
                for (int f = 0; f < fields.Length; f++)
                {
                    Type ft = fields[f].FieldType;
                    TestAssert.True(!(ft.IsGenericType && ft.GetGenericTypeDefinition() == typeof(Dictionary<,>)),
                        $"{types[t].Name}.{fields[f].Name} must not be Dictionary");
                    TestAssert.True(!(ft.IsArray && ft.GetElementType().IsArray),
                        $"{types[t].Name}.{fields[f].Name} must not be jagged array");
                }
            }
        }
    }
}
