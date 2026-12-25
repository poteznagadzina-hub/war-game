using System;
using System.IO;
using System.Text.RegularExpressions;
using UnityEngine;
using WarGame.Campaign;

namespace CampaignSimTests
{
    internal static class FeatureFlagsTests
    {
        public static void Register(Action<string, Action> run, Func<CongiaWorldBlueprint> getWorld)
        {
            run("FeatureFlags_DefaultsAllEnabled", () => TestDefaultsAllEnabled(getWorld()));
            run("FeatureFlags_DisableAllModules_SuppressesTicksNonDestructively", () => TestDisableAllSuppressesTicks(getWorld()));
            run("FeatureFlags_IndependentFogAndSpyToggles", () => TestIndependentFogAndSpies(getWorld()));
            run("FeatureFlags_SaveLoadRoundTrip_AndLegacyDefault", () => TestSaveLoadAndLegacy(getWorld()));
            run("FeatureFlags_AutosaveIntervalDays", () => TestAutosaveIntervals(getWorld()));
        }

        private static CampaignSimulation CreateSim(CongiaWorldBlueprint world, string saveDir = null, int seed = 4242)
        {
            var store = !string.IsNullOrEmpty(saveDir) ? new CampaignSaveStore(saveDir) : null;
            var sim = new CampaignSimulation(world, store);
            int startFief = CampaignWorldInitializer.SuggestStartingFief(world, 3);
            sim.StartNewCampaign(3, startFief, "Sir Aldric", "House Valen", "#9C2F28", seed);
            return sim;
        }

        private static void TestDefaultsAllEnabled(CongiaWorldBlueprint world)
        {
            var raw = new CampaignFeatureFlags();
            TestAssert.True(raw.enableFogOfWar, "default enableFogOfWar");
            TestAssert.True(raw.enableSpyNetworks, "default enableSpyNetworks");
            TestAssert.True(raw.enableFrontierRogues, "default enableFrontierRogues");
            TestAssert.True(raw.enableTournaments, "default enableTournaments");
            TestAssert.True(raw.enableUniversities, "default enableUniversities");

            CampaignSimulation sim = CreateSim(world);
            CampaignFeatureFlags flags = sim.GetFeatureFlags();
            TestAssert.NotNull(flags, "sim.GetFeatureFlags()");
            TestAssert.True(flags.enableFogOfWar && flags.enableSpyNetworks && flags.enableFrontierRogues &&
                            flags.enableTournaments && flags.enableUniversities,
                "New campaign should default all 5 modules to enabled");
        }

        private static void TestDisableAllSuppressesTicks(CongiaWorldBlueprint world)
        {
            CampaignSimulation sim = CreateSim(world);
            sim.AdvanceOneDay();

            CampaignState st = sim.State;
            CampaignIntelState intel = CampaignIntelEngine.GetIntelState(st);
            int intelRevBefore = intel.revision;
            int uniCountBefore = st.dynasty.universities != null ? st.dynasty.universities.Count : 0;
            int tourneyCountBefore = st.dynasty.tournaments != null ? st.dynasty.tournaments.Count : 0;
            int rogueBandCountBefore = RogueStateRegistry.TryGet(st, out RogueWorldState roguesBefore) && roguesBefore.bands != null
                ? roguesBefore.bands.Count : 0;
            int hideoutCountBefore = roguesBefore != null && roguesBefore.hideouts != null ? roguesBefore.hideouts.Count : 0;
            int spyCountBefore = intel.spyNetworks != null ? intel.spyNetworks.Count : 0;

            // Seed a sentinel spy network + university toast + tournament record
            int playerKId = st.GetPlayerLord().kingdomId;
            int targetKId = playerKId == 1 ? 2 : 1;
            var sentinelSpy = new SpyNetworkState
            {
                ownerKingdomId = playerKId,
                targetKingdomId = targetKId,
                strength = 42f,
                isActive = true
            };
            intel.spyNetworks.Add(sentinelSpy);
            spyCountBefore = intel.spyNetworks.Count;

            if (st.dynasty.pendingUniversityToasts != null)
            {
                st.dynasty.pendingUniversityToasts.Add(new UniversityToastEntry
                {
                    message = "Sentinel Uni Toast",
                    fiefId = st.GetPlayerLord().army.currentFiefId
                });
            }
            int toastCountBefore = st.dynasty.pendingUniversityToasts != null ? st.dynasty.pendingUniversityToasts.Count : 0;

            // Snapshot first rogue band coordinates (if any) to confirm continuous tick skips movement
            float bandXBefore = 0f, bandYBefore = 0f;
            bool hasBand = roguesBefore != null && roguesBefore.bands != null && roguesBefore.bands.Count > 0;
            if (hasBand)
            {
                bandXBefore = roguesBefore.bands[0].worldX;
                bandYBefore = roguesBefore.bands[0].worldY;
            }

            // Disable all 5 modules
            CampaignFeatureFlags flags = CampaignFeatureFlagsRegistry.Get(st);
            flags.enableFogOfWar = false;
            flags.enableSpyNetworks = false;
            flags.enableFrontierRogues = false;
            flags.enableTournaments = false;
            flags.enableUniversities = false;

            // Verify Fog OFF immediately exposes visibility queries without wiping snapshots
            int foreignFiefId = -1;
            for (int i = 0; i < st.fiefs.Count; i++)
            {
                if (st.fiefs[i].ownerKingdomId != playerKId)
                {
                    foreignFiefId = st.fiefs[i].fiefId;
                    break;
                }
            }
            TestAssert.True(foreignFiefId > 0, "Found foreign fief");
            TestAssert.Equal(IntelVisibility.Live, CampaignIntelEngine.GetFiefVisibility(st, playerKId, foreignFiefId),
                "Fog OFF should report Live visibility");

            for (int i = 0; i < st.lords.Count; i++)
            {
                if (st.lords[i].kingdomId != playerKId)
                {
                    TestAssert.True(CampaignIntelEngine.IsEnemyArmyVisible(st, playerKId, st.lords[i].id),
                        "Fog OFF should reveal enemy armies");
                    break;
                }
            }

            // Advance 45 days + continuous ticks
            sim.SetSpeed(2);
            for (int i = 0; i < 45; i++)
                sim.AdvanceOneDay();
            sim.TickRealTime(0.25f);

            TestAssert.Equal(intelRevBefore, intel.revision, "intel.revision must not change when Fog & Spies are OFF");
            TestAssert.Approx(42f, sentinelSpy.strength, 0.001f, "spy network strength must not grow when Spies OFF");
            TestAssert.Equal(spyCountBefore, intel.spyNetworks.Count, "existing spy networks preserved");
            TestAssert.Equal(uniCountBefore, st.dynasty.universities != null ? st.dynasty.universities.Count : 0,
                "existing universities preserved");
            TestAssert.Equal(tourneyCountBefore, st.dynasty.tournaments != null ? st.dynasty.tournaments.Count : 0,
                "tournaments preserved and no new tournaments spawned when OFF");
            TestAssert.Equal(toastCountBefore, st.dynasty.pendingUniversityToasts != null ? st.dynasty.pendingUniversityToasts.Count : 0,
                "university toasts not drained when Universities OFF");

            if (RogueStateRegistry.TryGet(st, out RogueWorldState roguesAfter))
            {
                TestAssert.Equal(rogueBandCountBefore, roguesAfter.bands != null ? roguesAfter.bands.Count : 0,
                    "rogue bands preserved and no spawns when OFF");
                TestAssert.Equal(hideoutCountBefore, roguesAfter.hideouts != null ? roguesAfter.hideouts.Count : 0,
                    "hideouts preserved when OFF");
                if (hasBand)
                {
                    TestAssert.Approx(bandXBefore, roguesAfter.bands[0].worldX, 0.0001f, "rogue band X frozen");
                    TestAssert.Approx(bandYBefore, roguesAfter.bands[0].worldY, 0.0001f, "rogue band Y frozen");
                }
            }
        }

        private static void TestIndependentFogAndSpies(CongiaWorldBlueprint world)
        {
            CampaignSimulation sim = CreateSim(world);
            sim.AdvanceOneDay();

            CampaignState st = sim.State;
            CampaignIntelState intel = CampaignIntelEngine.GetIntelState(st);
            int playerKId = st.GetPlayerLord().kingdomId;
            int targetKId = playerKId == 1 ? 2 : 1;

            var sentinelSpy = new SpyNetworkState
            {
                ownerKingdomId = playerKId,
                targetKingdomId = targetKId,
                strength = 30f,
                isActive = true
            };
            intel.spyNetworks.Add(sentinelSpy);

            // Fog ON, Spies OFF
            CampaignFeatureFlags flags = CampaignFeatureFlagsRegistry.Get(st);
            flags.enableFogOfWar = true;
            flags.enableSpyNetworks = false;

            int revBefore = intel.revision;
            for (int i = 0; i < 5; i++) sim.AdvanceOneDay();
            TestAssert.True(intel.revision > revBefore, "Fog ON must still tick intel revision when Spies OFF");
            TestAssert.Approx(30f, sentinelSpy.strength, 0.001f, "Spies OFF must freeze spy strength while Fog ON");

            // Fog OFF, Spies ON
            flags.enableFogOfWar = false;
            flags.enableSpyNetworks = true;
            int revMid = intel.revision;
            for (int i = 0; i < 5; i++) sim.AdvanceOneDay();
            TestAssert.Equal(revMid, intel.revision, "Fog OFF must skip fog revision ticks even while Spies ON");
            TestAssert.True(sentinelSpy.strength >= 30f, "Spies ON must not corrupt spy network");
        }

        private static void TestSaveLoadAndLegacy(CongiaWorldBlueprint world)
        {
            string saveDir = Path.Combine(Application.persistentDataPath, "FeatureFlagsSaveTest");
            CampaignSimulation sim = CreateSim(world, saveDir);
            sim.AdvanceOneDay();

            CampaignState st = sim.State;
            int uniCountBefore = st.dynasty.universities != null ? st.dynasty.universities.Count : 0;

            var flags = CampaignFeatureFlagsRegistry.Get(st);
            flags.enableFogOfWar = false;
            flags.enableSpyNetworks = true;
            flags.enableFrontierRogues = false;
            flags.enableTournaments = false;
            flags.enableUniversities = true;

            TestAssert.True(sim.SaveStore.SaveSlot("flags_slot", st), "SaveSlot flags_slot");

            CampaignState loaded = sim.SaveStore.LoadSlot("flags_slot");
            TestAssert.NotNull(loaded, "LoadSlot flags_slot");
            CampaignFeatureFlags loadedFlags = CampaignFeatureFlagsRegistry.Get(loaded);
            TestAssert.True(!loadedFlags.enableFogOfWar, "loaded enableFogOfWar == false");
            TestAssert.True(loadedFlags.enableSpyNetworks, "loaded enableSpyNetworks == true");
            TestAssert.True(!loadedFlags.enableFrontierRogues, "loaded enableFrontierRogues == false");
            TestAssert.True(!loadedFlags.enableTournaments, "loaded enableTournaments == false");
            TestAssert.True(loadedFlags.enableUniversities, "loaded enableUniversities == true");
            TestAssert.Equal(uniCountBefore, loaded.dynasty.universities != null ? loaded.dynasty.universities.Count : 0,
                "Universities preserved across save/load");

            // Toggle all back ON and ensure ticks resume cleanly
            loadedFlags.ResetDefaults();
            sim.LoadCampaignState(loaded);
            int revBefore = CampaignIntelEngine.GetIntelState(sim.State).revision;
            sim.AdvanceOneDay();
            TestAssert.True(CampaignIntelEngine.GetIntelState(sim.State).revision > revBefore,
                "Re-enabling Fog of War resumes intel ticks");

            // Legacy JSON without "featureFlags" defaults all modules to true
            string json = CampaignSaveStore.SerializeToJson(st, prettyPrint: false);
            string stripped = Regex.Replace(json, ",?\"featureFlags\":\\{[^}]*\\}", string.Empty);
            TestAssert.True(!stripped.Contains("\"featureFlags\""), "Stripped featureFlags from legacy JSON test");
            CampaignState legacyLoaded = CampaignSaveStore.DeserializeFromJson(stripped);
            TestAssert.NotNull(legacyLoaded, "Deserialize legacy JSON");
            CampaignFeatureFlags legacyFlags = CampaignFeatureFlagsRegistry.Get(legacyLoaded);
            TestAssert.True(legacyFlags.enableFogOfWar && legacyFlags.enableSpyNetworks &&
                            legacyFlags.enableFrontierRogues && legacyFlags.enableTournaments &&
                            legacyFlags.enableUniversities,
                "Legacy save without featureFlags must default all 5 modules to enabled");
        }

        private static void TestAutosaveIntervals(CongiaWorldBlueprint world)
        {
            string offDir = Path.Combine(Application.persistentDataPath, "AutosaveOffTest");
            CampaignSimulation simOff = CreateSim(world, offDir);
            simOff.AutosaveIntervalDays = 0;
            for (int i = 0; i < 35; i++) simOff.AdvanceOneDay();
            TestAssert.True(!simOff.SaveStore.HasAutosave(), "AutosaveIntervalDays=0 must not autosave");

            string qDir = Path.Combine(Application.persistentDataPath, "AutosaveQuarterlyTest");
            CampaignSimulation simQ = CreateSim(world, qDir);
            simQ.AutosaveIntervalDays = 90;
            for (int i = 0; i < 89; i++) simQ.AdvanceOneDay();
            TestAssert.True(!simQ.SaveStore.HasAutosave(), "AutosaveIntervalDays=90 must not autosave at day 89");
            simQ.AdvanceOneDay();
            TestAssert.True(simQ.SaveStore.HasAutosave(), "AutosaveIntervalDays=90 must autosave at day 90");
        }
    }
}
