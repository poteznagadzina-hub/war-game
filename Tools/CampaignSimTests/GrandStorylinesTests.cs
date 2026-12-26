using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using WarGame.Campaign;

namespace CampaignSimTests
{
    internal static class GrandStorylinesTests
    {
        public static void Register(Action<string, Action> run, Func<CongiaWorldBlueprint> getWorld)
        {
            run("Storyline_HiddenDeterministicSelection", () => TestHiddenDeterministicSelection(getWorld()));
            run("Storyline_FeatureFlagPauseNonDestructive", () => TestFeatureFlagPauseNonDestructive(getWorld()));
            run("Storyline_IronLineage_CenturyProgressionAndAllEndings", () => TestIronLineageCenturyAndEndings(getWorld()));
            run("Storyline_CenturyLedger_CenturyProgressionAndAllEndings", () => TestCenturyLedgerCenturyAndEndings(getWorld()));
            run("Storyline_SuccessionHandoff_PassingTheTorch", () => TestSuccessionHandoffPassingTheTorch(getWorld()));
            run("Storyline_DisabledModules_NoSoftLockOrExceptions", () => TestDisabledModulesResilience(getWorld()));
            run("Storyline_SaveLoadRoundTrip_AndJsonAudit", () => TestSaveLoadRoundTripAndJsonAudit(getWorld()));
        }

        private static CampaignSimulation CreateSim(CongiaWorldBlueprint world, int seed, GrandStoryId? forceStory = null)
        {
            var sim = new CampaignSimulation(world);
            int kId = world.kingdoms != null && world.kingdoms.Count > 0 ? world.kingdoms[0].id : 1;
            int fId = world.GetKingdom(kId)?.capitalFiefId ?? (world.fiefs != null && world.fiefs.Count > 0 ? world.fiefs[0].id : 1);
            sim.StartNewCampaign(kId, fId, "Alden", "Valen", "#9C2E2E", seed);
            if (forceStory.HasValue)
                GrandStoryEngine.InitializeForNewCampaign(sim.State, world, forceStory.Value);
            return sim;
        }

        private static void AdvanceDays(CampaignSimulation sim, int days)
        {
            for (int i = 0; i < days; i++)
            {
                sim.State.AdvanceCalendarDay();
                GrandStoryEngine.DailyTick(sim.State, sim.World, sim.Rng);
            }
        }

        private static void TestHiddenDeterministicSelection(CongiaWorldBlueprint world)
        {
            CampaignSimulation a = CreateSim(world, 4242);
            CampaignSimulation b = CreateSim(world, 4242);

            GrandStoryState sa = a.GetGrandStoryState();
            GrandStoryState sb = b.GetGrandStoryState();

            TestAssert.Equal(false, sa.isRevealed, "Day 1 must be hidden (isRevealed=false)");
            TestAssert.Equal(0, sa.currentEra, "Day 1 currentEra must be 0");
            TestAssert.Equal(0, GrandStoryEngine.GetPendingCount(a.State), "Day 1 pending alert count must be 0");
            TestAssert.Equal(string.Empty, GrandStoryEngine.GetAlertBannerText(a.State), "Day 1 alert text must be empty");
            TestAssert.Equal(string.Empty, GrandStoryEngine.GetCompactSagaSummary(a.State), "Day 1 saga summary must be empty");

            TestAssert.Equal(sa.activeStory, sb.activeStory, "Same seed must select identical storyline");
            TestAssert.Equal(sa.storySeed, sb.storySeed, "Same seed must yield identical storySeed");
            TestAssert.Equal(sa.revealTargetYear, sb.revealTargetYear, "Same seed must yield identical revealTargetYear");
            TestAssert.True(sa.revealTargetYear >= sa.startYear + 5 && sa.revealTargetYear <= sa.startYear + 10,
                $"Reveal target year ({sa.revealTargetYear}) must fall within Years 5..10");

            bool sawIron = false;
            bool sawLedger = false;
            for (int seed = 1; seed <= 40; seed++)
            {
                CampaignSimulation s = CreateSim(world, seed * 17 + 3);
                GrandStoryId id = s.GetGrandStoryState().activeStory;
                if (id == GrandStoryId.IronLineage) sawIron = true;
                else if (id == GrandStoryId.CenturyLedger) sawLedger = true;
            }
            TestAssert.True(sawIron && sawLedger, "Both IronLineage and CenturyLedger must be reachable across seeds");
        }

        private static void TestFeatureFlagPauseNonDestructive(CongiaWorldBlueprint world)
        {
            CampaignSimulation sim = CreateSim(world, 777, GrandStoryId.IronLineage);
            CampaignFeatureFlags flags = sim.GetFeatureFlags();
            flags.enableGrandStorylines = false;

            // Advance 20 years while disabled — nothing may trigger or reveal
            AdvanceDays(sim, 20 * GrandStoryEngine.DaysPerYear);
            GrandStoryState st = sim.GetGrandStoryState();
            TestAssert.Equal(false, st.isRevealed, "Disabled flag must block Gen 1 reveal");
            TestAssert.Equal(0, st.currentEra, "Disabled flag must leave era at 0");
            TestAssert.Equal(0, st.pendingEvents.Count, "Disabled flag must queue zero events");

            // Also confirm CampaignSimulation.AdvanceOneDay honors enableGrandStorylines = false
            sim.AdvanceOneDay();
            TestAssert.Equal(false, st.isRevealed, "AdvanceOneDay must also respect disabled flag");

            // Re-enable and run until Era 1 reveals via full CampaignSimulation.AdvanceOneDay
            flags.enableGrandStorylines = true;
            sim.AdvanceOneDay();
            TestAssert.Equal(true, st.isRevealed, "Re-enabling flag must reveal Era 1");
            GrandStoryEvent e1 = st.GetNextPendingEvent();
            TestAssert.NotNull(e1, "Era 1 event should be pending");
            TestAssert.True(sim.ResolveGrandStoryChoice(e1.eventId, 0, out _), "Era 1 choice should resolve");

            int savedEra = st.currentEra;
            HouseAlignment savedAlign = st.alignment;
            int savedFlagsCount = st.inheritedFlags.Count;
            int savedMilestones = st.milestones.Count;
            int savedEchoCount = st.echoCount;

            // Disable again, trigger succession & advance 20 years — state must stay frozen and intact
            flags.enableGrandStorylines = false;
            CharacterSystem.ReplaceDeadPlayerWithSuccessor(sim.State, world, sim.Rng);
            AdvanceDays(sim, 20 * GrandStoryEngine.DaysPerYear);

            TestAssert.Equal(savedEra, st.currentEra, "Era preserved while paused");
            TestAssert.Equal(savedAlign, st.alignment, "Alignment preserved while paused");
            TestAssert.Equal(savedFlagsCount, st.inheritedFlags.Count, "Inherited flags preserved while paused");
            TestAssert.Equal(savedMilestones, st.milestones.Count, "Milestones preserved while paused");
            TestAssert.Equal(savedEchoCount, st.echoCount, "Echo count preserved while paused");
            TestAssert.Equal(0, st.pendingEvents.Count, "No events fire while disabled");

            // Re-enable — resumes cleanly
            flags.enableGrandStorylines = true;
            AdvanceDays(sim, 360);
            TestAssert.True(st.pendingEvents.Count > 0, "Resuming re-enabled storyline fires pending succession/era/echo");
        }

        private static void TestIronLineageCenturyAndEndings(CongiaWorldBlueprint world)
        {
            RunCenturyPath(world, GrandStoryId.IronLineage, 0, GrandStoryEndingId.Iron_BrokenBanner, HouseAlignment.Defender);
            RunCenturyPath(world, GrandStoryId.IronLineage, 1, GrandStoryEndingId.Iron_SeveredRoot, HouseAlignment.Opportunist);
            RunCenturyPath(world, GrandStoryId.IronLineage, 2, GrandStoryEndingId.Iron_UsurpedCrown, HouseAlignment.Collaborator);
        }

        private static void TestCenturyLedgerCenturyAndEndings(CongiaWorldBlueprint world)
        {
            RunCenturyPath(world, GrandStoryId.CenturyLedger, 0, GrandStoryEndingId.Ledger_BurnTheVault, HouseAlignment.Defender);
            GrandStoryState oppState = RunCenturyPath(world, GrandStoryId.CenturyLedger, 1, GrandStoryEndingId.Ledger_ContinentalEmbargo, HouseAlignment.Opportunist);
            TestAssert.Approx(0f, oppState.syndicateDebtUncia, 0.01f, "Debt must be cleared after paying off/embargo");
            RunCenturyPath(world, GrandStoryId.CenturyLedger, 2, GrandStoryEndingId.Ledger_GrandDirector, HouseAlignment.Collaborator);
        }

        private static GrandStoryState RunCenturyPath(
            CongiaWorldBlueprint world,
            GrandStoryId storyId,
            int choiceIdx,
            GrandStoryEndingId expectedEnding,
            HouseAlignment expectedAlign)
        {
            CampaignSimulation sim = CreateSim(world, 9001 + (int)storyId * 100 + choiceIdx, storyId);
            GrandStoryState st = sim.GetGrandStoryState();
            int seenEchoes = 0;
            int lastEchoDay = -99999;
            bool sawEra1 = false, sawEra2 = false, sawEra3 = false, sawEra4 = false;

            // Step year-by-year up to 115 years using direct DailyTick to stay fast & deterministic
            int maxDays = 115 * GrandStoryEngine.DaysPerYear;
            for (int d = 0; d < maxDays && !st.isCompleted; d++)
            {
                sim.State.AdvanceCalendarDay();
                GrandStoryEngine.DailyTick(sim.State, world, sim.Rng);

                while (st.pendingEvents.Count > 0)
                {
                    GrandStoryEvent ev = st.GetNextPendingEvent();
                    if (ev.kind == GrandStoryEventKind.Echo)
                    {
                        if (lastEchoDay > 0)
                        {
                            int gap = ev.createdDay - lastEchoDay;
                            TestAssert.True(gap >= GrandStoryEngine.MinEchoCooldownDays - 1,
                                $"Echo spam detected ({storyId}): gap={gap}d < {GrandStoryEngine.MinEchoCooldownDays}d");
                        }
                        lastEchoDay = ev.createdDay;
                        seenEchoes++;
                    }
                    else if (ev.kind == GrandStoryEventKind.EraBeat)
                    {
                        if (ev.era == 1) sawEra1 = true;
                        else if (ev.era == 2) sawEra2 = true;
                        else if (ev.era == 3) sawEra3 = true;
                    }
                    else if (ev.kind == GrandStoryEventKind.Finale)
                    {
                        sawEra4 = true;
                    }

                    int pick = Math.Min(choiceIdx, ev.choices.Count - 1);
                    TestAssert.True(sim.ResolveGrandStoryChoice(ev.eventId, pick, out _),
                        $"Choice {pick} failed for {ev.title}");

                    if (storyId == GrandStoryId.CenturyLedger && ev.kind == GrandStoryEventKind.EraBeat &&
                        ev.era == 1 && choiceIdx == 1)
                    {
                        TestAssert.Approx(350f, st.syndicateDebtUncia, 0.01f,
                            "Taking the Century Ledger war chest must record 350 uncia debt");
                    }
                }
            }

            TestAssert.True(sawEra1 && sawEra2 && sawEra3 && sawEra4,
                $"{storyId} path {choiceIdx} must traverse Era 1 -> 2 -> 3 -> 4");
            TestAssert.True(seenEchoes >= 3,
                $"{storyId} path {choiceIdx} should fire recurring echoes over 100 years (got {seenEchoes})");
            TestAssert.Equal(true, st.isCompleted, $"{storyId} must complete within 115 years");
            TestAssert.Equal(expectedEnding, st.endingId, $"{storyId} ending mismatch for choice {choiceIdx}");
            TestAssert.Equal(expectedAlign, st.alignment, $"{storyId} final alignment mismatch");
            TestAssert.True(st.milestones.Count >= 4, $"{storyId} must record at least 4 major milestones");
            TestAssert.True(sim.State.chronicle.Exists(c => c.category == "Saga"),
                $"{storyId} ending must be stamped in Chronicle");
            return st;
        }

        private static void TestSuccessionHandoffPassingTheTorch(CongiaWorldBlueprint world)
        {
            CampaignSimulation sim = CreateSim(world, 31337, GrandStoryId.IronLineage);
            GrandStoryState st = sim.GetGrandStoryState();

            // Advance until Era 1 reveals and swear tribute pact (Collaborator)
            while (!st.isRevealed)
            {
                sim.State.AdvanceCalendarDay();
                GrandStoryEngine.DailyTick(sim.State, world, sim.Rng);
            }
            GrandStoryEvent e1 = st.GetNextPendingEvent();
            TestAssert.True(sim.ResolveGrandStoryChoice(e1.eventId, 2, out _), "Choose Collaborator in Era 1");
            st.AddFlag("iron_tribute_pact");
            TestAssert.Equal(HouseAlignment.Collaborator, st.alignment, "Initial alignment Collaborator");

            // Path A: Dynasty Heir succession (same lordId, new DynastyCharacter head)
            DynastyCharacter currentHead = sim.State.dynasty?.GetHouseHead(sim.State.playerLordId);
            TestAssert.NotNull(currentHead, "Player dynasty head must exist");
            var heir = new DynastyCharacter
            {
                charId = sim.State.AllocateId(),
                firstName = "Marcus",
                houseName = currentHead.houseName,
                kingdomId = currentHead.kingdomId,
                lordId = -1,
                originHouseLordId = sim.State.playerLordId,
                gender = Gender.Male,
                age = 24,
                birthYear = sim.State.year - 24,
                isAlive = true,
                isHeir = true,
                fatherCharId = currentHead.charId
            };
            currentHead.childCharIds.Add(heir.charId);
            sim.State.dynasty.characters.Add(heir);
            sim.State.dynasty.InvalidateCaches();
            LifecycleAndSuccessionEngine.KillCharacter(sim.State, currentHead, "died in test", sim.Rng);

            GrandStoryEngine.DailyTick(sim.State, world, sim.Rng);
            GrandStoryEvent torchA = st.GetNextPendingEvent();
            TestAssert.NotNull(torchA, "Dynasty succession must fire Passing the Torch");
            TestAssert.Equal(GrandStoryEventKind.SuccessionHandoff, torchA.kind, "Event must be SuccessionHandoff");
            TestAssert.Equal(2, st.generationCount, "Generation must increment to 2");

            // Break with predecessor (choice 2): flips Collaborator -> Defender & repudiates tribute pact
            TestAssert.True(sim.ResolveGrandStoryChoice(torchA.eventId, 2, out _), "Break choice must succeed");
            TestAssert.Equal(HouseAlignment.Defender, st.alignment, "Break must flip Collaborator -> Defender");
            TestAssert.Equal(false, st.HasFlag("iron_tribute_pact"), "Break must repudiate iron_tribute_pact");
            TestAssert.Equal(true, st.HasFlag("iron_quiet_contact"), "Other inherited flags must survive");

            // Path B: Legacy Lord replacement succession (new playerLordId)
            CharacterSystem.ReplaceDeadPlayerWithSuccessor(sim.State, world, sim.Rng);
            sim.PollGrandStoryNow();
            GrandStoryEvent torchB = st.GetNextPendingEvent();
            TestAssert.NotNull(torchB, "Lord replacement succession must fire Passing the Torch");
            TestAssert.Equal(3, st.generationCount, "Generation must increment to 3");

            // Honor predecessor (choice 0): keeps Defender
            TestAssert.True(sim.ResolveGrandStoryChoice(torchB.eventId, 0, out _), "Honor choice must succeed");
            TestAssert.Equal(HouseAlignment.Defender, st.alignment, "Honor must keep Defender alignment");
            TestAssert.Equal(true, st.HasFlag("torch_honored_gen_3"), "Honor must stamp torch_honored_gen_3");
        }

        private static void TestDisabledModulesResilience(CongiaWorldBlueprint world)
        {
            foreach (GrandStoryId storyId in new[] { GrandStoryId.IronLineage, GrandStoryId.CenturyLedger })
            {
                CampaignSimulation sim = CreateSim(world, 555 + (int)storyId, storyId);
                CampaignFeatureFlags flags = sim.GetFeatureFlags();
                flags.enableFrontierRogues = false;
                flags.enableTournaments = false;
                flags.enableUniversities = false;
                flags.enableSpyNetworks = false;
                flags.enableGrandStorylines = true;

                GrandStoryState st = sim.GetGrandStoryState();
                bool sawFallback = false;
                int maxDays = 115 * GrandStoryEngine.DaysPerYear;
                for (int d = 0; d < maxDays && !st.isCompleted; d++)
                {
                    sim.State.AdvanceCalendarDay();
                    GrandStoryEngine.DailyTick(sim.State, world, sim.Rng);
                    while (st.pendingEvents.Count > 0)
                    {
                        GrandStoryEvent ev = st.GetNextPendingEvent();
                        if (ev.usedFallback) sawFallback = true;
                        TestAssert.True(sim.ResolveGrandStoryChoice(ev.eventId, 0, out _),
                            $"Fallback resolve failed for {storyId} / {ev.title}");
                    }
                }

                TestAssert.Equal(true, st.isCompleted, $"{storyId} must reach an ending even with 4 modules disabled");
                TestAssert.Equal(true, sawFallback, $"{storyId} must mark fallback beats when optional modules are off");
            }
        }

        private static void TestSaveLoadRoundTripAndJsonAudit(CongiaWorldBlueprint world)
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "WarGameStorySaveTest_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                var store = new CampaignSaveStore(tempDir);

                // 1) Hidden Day-1 round-trip
                CampaignSimulation hiddenSim = CreateSim(world, 8080, GrandStoryId.CenturyLedger);
                TestAssert.True(store.SaveSlot("hidden_slot", hiddenSim.State), "Save hidden slot");
                CampaignState loadedHidden = store.LoadSlot("hidden_slot");
                TestAssert.NotNull(loadedHidden, "Loaded hidden slot");
                GrandStoryState hs = GrandStoryEngine.EnsureInitialized(loadedHidden, world);
                TestAssert.Equal(GrandStoryId.CenturyLedger, hs.activeStory, "Hidden activeStory round-trip");
                TestAssert.Equal(false, hs.isRevealed, "Hidden isRevealed round-trip");

                // 2) Mid-crisis round-trip with pending event, debt, flags, milestones, and disabled flag
                CampaignSimulation midSim = CreateSim(world, 2026, GrandStoryId.CenturyLedger);
                GrandStoryState ms = midSim.GetGrandStoryState();
                while (!ms.isRevealed)
                {
                    midSim.State.AdvanceCalendarDay();
                    GrandStoryEngine.DailyTick(midSim.State, world, midSim.Rng);
                }
                GrandStoryEvent e1 = ms.GetNextPendingEvent();
                TestAssert.True(midSim.ResolveGrandStoryChoice(e1.eventId, 1, out _), "Take Century Ledger loan");
                midSim.State.AddLog("Chronicle", "Round-trip chronicle marker.");
                midSim.GetFeatureFlags().enableGrandStorylines = false;
                int expectedCooldown = ms.nextEchoEarliestDay;

                TestAssert.True(store.SaveSlot("mid_slot", midSim.State), "Save mid slot");
                CampaignState loadedMid = store.LoadSlot("mid_slot");
                TestAssert.NotNull(loadedMid, "Loaded mid slot");
                GrandStoryState lms = GrandStoryStateRegistry.GetOrCreate(loadedMid);

                TestAssert.Equal(true, lms.isRevealed, "Mid isRevealed round-trip");
                TestAssert.Equal(1, lms.currentEra, "Mid currentEra round-trip");
                TestAssert.Equal(HouseAlignment.Opportunist, lms.alignment, "Mid alignment round-trip");
                TestAssert.Approx(350f, lms.syndicateDebtUncia, 0.01f, "Mid debt round-trip");
                TestAssert.Equal(true, lms.HasFlag("ledger_favor_owed"), "Mid inherited flag round-trip");
                TestAssert.Equal(expectedCooldown, lms.nextEchoEarliestDay, "Mid cooldown round-trip");
                TestAssert.Equal(1, lms.milestones.Count, "Mid milestones round-trip");
                TestAssert.Equal(false, CampaignFeatureFlagsRegistry.Get(loadedMid).enableGrandStorylines,
                    "Feature flag enableGrandStorylines=false round-trip");
                TestAssert.True(loadedMid.chronicle.Exists(c => c.text == "Round-trip chronicle marker."),
                    "Chronicle entry preserved");

                // 3) JsonUtility schema audit (no Dictionary or jagged arrays in serialized fields)
                AuditTypeRecursive(typeof(GrandStoryState), new HashSet<Type>());
                AuditTypeRecursive(typeof(GrandStoryEvent), new HashSet<Type>());
                AuditTypeRecursive(typeof(GrandStoryChoiceDef), new HashSet<Type>());
                AuditTypeRecursive(typeof(GrandStoryMilestone), new HashSet<Type>());
            }
            finally
            {
                try { Directory.Delete(tempDir, true); } catch { }
            }
        }

        private static void AuditTypeRecursive(Type t, HashSet<Type> visited)
        {
            if (t == null || t.IsPrimitive || t == typeof(string) || t.IsEnum) return;
            if (!visited.Add(t)) return;

            FieldInfo[] fields = t.GetFields(BindingFlags.Public | BindingFlags.Instance);
            for (int i = 0; i < fields.Length; i++)
            {
                Type ft = fields[i].FieldType;
                if (typeof(IDictionary).IsAssignableFrom(ft))
                    throw new Exception($"JsonUtility incompatible Dictionary field {t.Name}.{fields[i].Name}");
                if (ft.IsArray && ft.GetElementType().IsArray)
                    throw new Exception($"JsonUtility incompatible jagged array {t.Name}.{fields[i].Name}");
                if (ft.IsGenericType && ft.GetGenericTypeDefinition() == typeof(List<>))
                    AuditTypeRecursive(ft.GetGenericArguments()[0], visited);
                else if (ft.IsArray)
                    AuditTypeRecursive(ft.GetElementType(), visited);
                else if (ft.IsClass && ft.Namespace == "WarGame.Campaign")
                    AuditTypeRecursive(ft, visited);
            }
        }
    }
}
