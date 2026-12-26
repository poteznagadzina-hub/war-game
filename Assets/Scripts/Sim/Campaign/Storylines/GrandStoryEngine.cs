using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    /// <summary>
    /// Orchestrates hidden deterministic storyline selection, slow-burn 80-120+ year pacing,
    /// recurring echoes, non-destructive feature-flag pausing, ruler succession handoffs,
    /// House alignment shifts, Chronicle stamping, and module-flag fallback resilience.
    /// </summary>
    public static class GrandStoryEngine
    {
        public const int DaysPerYear = 360;
        public const int MinEchoCooldownDays = 4 * DaysPerYear; // 4 years
        public const int MaxEchoCooldownDays = 8 * DaysPerYear; // 8 years

        public static void InitializeForNewCampaign(CampaignState state, CongiaWorldBlueprint world, GrandStoryId? forceStory = null)
        {
            if (state == null) return;

            int storySeed = unchecked(state.seed * 16777619 ^ 0x47535452);
            if (storySeed == int.MinValue) storySeed = 1337;
            int absSeed = Math.Abs(storySeed);

            GrandStoryId chosen = forceStory.HasValue && forceStory.Value != GrandStoryId.None
                ? forceStory.Value
                : ((absSeed % 2 == 0) ? GrandStoryId.IronLineage : GrandStoryId.CenturyLedger);

            int startYear = state.year > 0 ? state.year : 1;
            int revealYear = startYear + 5 + ((absSeed / 7) % 6); // Years 5..10
            int era2Year = startYear + 25 + ((absSeed / 13) % 5);  // Years 25..29
            int era3Year = startYear + 55 + ((absSeed / 29) % 5);  // Years 55..59
            int era4Year = startYear + 85 + ((absSeed / 53) % 6);  // Years 85..90

            var story = new GrandStoryState
            {
                activeStory = chosen,
                isRevealed = false,
                isCompleted = false,
                endingId = GrandStoryEndingId.None,
                startYear = startYear,
                currentEra = 0,
                storySeed = storySeed,
                alignment = HouseAlignment.Neutral,
                crisisThreat = 0f,
                generationCount = 1,
                revealTargetYear = revealYear,
                era2TargetYear = era2Year,
                era3TargetYear = era3Year,
                era4TargetYear = era4Year,
                nextEchoEarliestDay = state.totalDays + MinEchoCooldownDays,
                lastEventDay = -9999,
                lastSuccessionHandoffDay = -9999
            };

            ResolveAnchors(state, world, story);
            CaptureObservedRuler(state, story);
            GrandStoryStateRegistry.Attach(state, story);
        }

        public static GrandStoryState EnsureInitialized(CampaignState state, CongiaWorldBlueprint world)
        {
            if (state == null) return new GrandStoryState();
            if (!GrandStoryStateRegistry.TryGet(state, out GrandStoryState story) ||
                story == null ||
                story.activeStory == GrandStoryId.None)
            {
                InitializeForNewCampaign(state, world);
                story = GrandStoryStateRegistry.GetOrCreate(state);
            }
            else
            {
                story.EnsureLists();
                ResolveAnchors(state, world, story);
                if (story.lastObservedPlayerLordId <= 0)
                    CaptureObservedRuler(state, story);
            }
            return story;
        }

        public static bool IsEnabled(CampaignState state)
        {
            return state != null && CampaignFeatureFlagsRegistry.Get(state).enableGrandStorylines;
        }

        public static int GetPendingCount(CampaignState state)
        {
            if (state == null || !IsEnabled(state)) return 0;
            if (!GrandStoryStateRegistry.TryGet(state, out GrandStoryState story) || story == null) return 0;
            if (!story.isRevealed || story.pendingEvents == null) return 0;
            return story.pendingEvents.Count;
        }

        public static string GetStoryTitle(GrandStoryState story)
        {
            if (story == null || !story.isRevealed) return "Hidden";
            return story.activeStory == GrandStoryId.IronLineage
                ? IronLineageStory.DisplayTitle
                : (story.activeStory == GrandStoryId.CenturyLedger ? CenturyLedgerStory.DisplayTitle : "Unknown");
        }

        public static string GetEndingTitle(GrandStoryEndingId endingId)
        {
            if (endingId == GrandStoryEndingId.Iron_BrokenBanner ||
                endingId == GrandStoryEndingId.Iron_SeveredRoot ||
                endingId == GrandStoryEndingId.Iron_UsurpedCrown)
                return IronLineageStory.GetEndingTitle(endingId);

            if (endingId == GrandStoryEndingId.Ledger_BurnTheVault ||
                endingId == GrandStoryEndingId.Ledger_ContinentalEmbargo ||
                endingId == GrandStoryEndingId.Ledger_GrandDirector)
                return CenturyLedgerStory.GetEndingTitle(endingId);

            return "Unresolved";
        }

        public static string GetAlertBannerText(CampaignState state)
        {
            if (state == null || !IsEnabled(state)) return string.Empty;
            if (!GrandStoryStateRegistry.TryGet(state, out GrandStoryState story) || story == null) return string.Empty;
            if (!story.isRevealed) return string.Empty;
            GrandStoryEvent ev = story.GetNextPendingEvent();
            if (ev == null) return string.Empty;

            if (ev.kind == GrandStoryEventKind.SuccessionHandoff)
                return "PASSING THE TORCH: Your Heir awaits a House stance — Click to Decide!";
            if (ev.kind == GrandStoryEventKind.Finale)
                return $"FINALE: {ev.title} — Click to Shape Congia's Fate!";
            if (ev.kind == GrandStoryEventKind.EraBeat)
                return $"URGENT DISPATCH: {ev.title} — Click to Review!";
            return $"DISPATCH: {ev.title} — Click to Review";
        }

        public static string GetCompactSagaSummary(CampaignState state)
        {
            if (state == null || !GrandStoryStateRegistry.TryGet(state, out GrandStoryState story) ||
                story == null || !story.isRevealed)
                return string.Empty;

            string title = GetStoryTitle(story);
            string status = story.isCompleted
                ? $"Ended ({GetEndingTitle(story.endingId)}, Y{story.endedYear})"
                : $"Era {Math.Max(1, story.currentEra)}/4 · Gen {Math.Max(1, story.generationCount)}";
            string debtPart = story.syndicateDebtUncia > 1f
                ? $" · Debt {story.syndicateDebtUncia:0}u"
                : string.Empty;
            string flagsPart = story.inheritedFlags != null && story.inheritedFlags.Count > 0
                ? $"\nThreads: {string.Join(", ", FormatFlagLabels(story.inheritedFlags, 4))}"
                : string.Empty;

            return $"<b>{title}</b>  [{status}]\n" +
                   $"Alignment: <b>{story.alignment}</b> · Threat: <b>{story.crisisThreat:0}/100</b>{debtPart}{flagsPart}";
        }

        public static bool DailyTick(
            CampaignState state,
            CongiaWorldBlueprint world,
            Random rng,
            Action<GrandStoryEvent> onEventQueued = null,
            Action<string, int> onNotify = null)
        {
            if (state == null) return false;
            CampaignFeatureFlags flags = CampaignFeatureFlagsRegistry.Get(state);
            if (!flags.enableGrandStorylines) return false;

            GrandStoryState story = EnsureInitialized(state, world);
            if (story.activeStory == GrandStoryId.None) return false;

            // Keep hidden until the Gen 1 clue beat fires in Years 5-10
            if (!story.isRevealed)
            {
                CaptureObservedRuler(state, story);
                if (state.year >= story.revealTargetYear && !story.HasPendingMajorEvent())
                {
                    story.isRevealed = true;
                    story.currentEra = 1;
                    GrandStoryEvent era1 = BuildEraEvent(state, world, story, 1, flags);
                    if (era1 != null)
                    {
                        EnqueueEvent(story, era1);
                        story.lastEventDay = state.totalDays;
                        story.nextEchoEarliestDay = state.totalDays + ComputeNextEchoCooldown(story, rng);
                        state.AddLog("Dispatch", $"Urgent border dispatch: {era1.title}.", era1.focusFiefId);
                        onEventQueued?.Invoke(era1);
                        onNotify?.Invoke($"Urgent Dispatch: {era1.title}", era1.focusFiefId);
                        return true;
                    }
                }
                return false;
            }

            if (story.isCompleted) return false;

            bool changed = false;

            // 1. Check Ruler Succession ("Passing the Torch")
            if (CheckSuccessionHandoff(state, world, story, onEventQueued, onNotify))
                changed = true;

            // 2. Check Major Era progression (never blocked by minor Echoes)
            if (!story.HasPendingMajorEvent())
            {
                int nextEra = 0;
                if (story.currentEra == 1 && story.era1CompletedDay > 0 && state.year >= story.era2TargetYear)
                    nextEra = 2;
                else if (story.currentEra == 2 && story.era2CompletedDay > 0 && state.year >= story.era3TargetYear)
                    nextEra = 3;
                else if (story.currentEra == 3 && story.era3CompletedDay > 0 && state.year >= story.era4TargetYear)
                    nextEra = 4;

                if (nextEra > 0)
                {
                    story.currentEra = nextEra;
                    GrandStoryEvent eraEv = BuildEraEvent(state, world, story, nextEra, flags);
                    if (eraEv != null)
                    {
                        EnqueueEvent(story, eraEv);
                        story.lastEventDay = state.totalDays;
                        story.nextEchoEarliestDay = state.totalDays + ComputeNextEchoCooldown(story, rng);
                        state.AddLog("Chronicle", $"{GetStoryTitle(story)} — Era {nextEra}: {eraEv.title}.", eraEv.focusFiefId);
                        onEventQueued?.Invoke(eraEv);
                        onNotify?.Invoke($"Grand Storyline: {eraEv.title}", eraEv.focusFiefId);
                        return true;
                    }
                }
            }

            // 3. Check recurring slow-burn Echo events (only when no other story decision awaits)
            if (story.pendingEvents.Count == 0 && state.totalDays >= story.nextEchoEarliestDay)
            {
                GrandStoryEvent echo = BuildEchoEvent(state, world, story, flags, story.echoCount);
                if (echo != null)
                {
                    EnqueueEvent(story, echo);
                    story.echoCount++;
                    story.lastEventDay = state.totalDays;
                    story.nextEchoEarliestDay = state.totalDays + ComputeNextEchoCooldown(story, rng);
                    onEventQueued?.Invoke(echo);
                    onNotify?.Invoke($"Dispatch: {echo.title}", echo.focusFiefId);
                    changed = true;
                }
            }

            return changed;
        }

        public static bool CheckSuccessionHandoff(
            CampaignState state,
            CongiaWorldBlueprint world,
            GrandStoryState story,
            Action<GrandStoryEvent> onEventQueued = null,
            Action<string, int> onNotify = null)
        {
            if (state == null || story == null) return false;
            if (!IsEnabled(state) || !story.isRevealed || story.isCompleted) return false;

            int curLordId = state.playerLordId;
            int curHeadCharId = GetLivingPlayerHeadCharId(state, curLordId);
            if (story.lastObservedPlayerLordId <= 0)
            {
                CaptureObservedRuler(state, story);
                return false;
            }

            bool lordChanged = curLordId > 0 && curLordId != story.lastObservedPlayerLordId;
            bool headChanged = curHeadCharId > 0 && story.lastObservedPlayerHeadCharId > 0 &&
                               curHeadCharId != story.lastObservedPlayerHeadCharId;
            if (!lordChanged && !headChanged) return false;

            string prevName = !string.IsNullOrEmpty(story.lastObservedPlayerName)
                ? story.lastObservedPlayerName
                : "your predecessor";
            string heirName = ResolveCurrentPlayerDisplayName(state, curLordId, curHeadCharId);

            story.generationCount = Math.Max(1, story.generationCount) + 1;
            story.lastObservedPlayerLordId = curLordId;
            story.lastObservedPlayerHeadCharId = curHeadCharId > 0 ? curHeadCharId : story.lastObservedPlayerHeadCharId;
            story.lastObservedPlayerName = heirName;
            story.lastSuccessionHandoffDay = state.totalDays;

            GrandStoryEvent handoff = BuildSuccessionHandoffEvent(state, story, prevName, heirName);
            EnqueueEvent(story, handoff);
            story.lastEventDay = state.totalDays;
            state.AddLog("Chronicle",
                $"Passing the Torch (Gen {story.generationCount}): {heirName} inherits {prevName}'s legacy regarding {GetStoryTitle(story)}.",
                story.anchorFiefId);
            onEventQueued?.Invoke(handoff);
            onNotify?.Invoke($"Passing the Torch: {heirName} must set House stance!", story.anchorFiefId);
            return true;
        }

        public static bool ResolveChoice(
            CampaignState state,
            CongiaWorldBlueprint world,
            int eventId,
            int choiceIndex,
            out string summary)
        {
            summary = null;
            if (state == null)
            {
                summary = "No active campaign.";
                return false;
            }
            if (!GrandStoryStateRegistry.TryGet(state, out GrandStoryState story) || story == null)
            {
                summary = "Storyline unavailable.";
                return false;
            }

            int evIdx = -1;
            for (int i = 0; i < story.pendingEvents.Count; i++)
            {
                if (story.pendingEvents[i] != null && story.pendingEvents[i].eventId == eventId)
                {
                    evIdx = i;
                    break;
                }
            }
            if (evIdx < 0)
            {
                summary = "Event is no longer pending.";
                return false;
            }

            GrandStoryEvent ev = story.pendingEvents[evIdx];
            if (ev.choices == null || choiceIndex < 0 || choiceIndex >= ev.choices.Count)
            {
                summary = "Invalid choice.";
                return false;
            }

            GrandStoryChoiceDef ch = ev.choices[choiceIndex];
            story.pendingEvents.RemoveAt(evIdx);

            LordState player = state.GetPlayerLord();
            if (player != null)
            {
                player.gold = Math.Max(0f, player.gold + ch.goldDelta);
                player.renown = Math.Max(0f, player.renown + ch.renownDelta);
                player.influence = Math.Max(0f, player.influence + ch.influenceDelta);
            }

            if (ch.debtDelta != 0f)
                story.syndicateDebtUncia = Math.Max(0f, story.syndicateDebtUncia + ch.debtDelta);
            if (ch.clearsDebt)
                story.syndicateDebtUncia = 0f;

            if (ch.fiefProsperityDelta != 0f && player != null)
            {
                var owned = state.GetFiefsOwnedByLord(player.id);
                if (owned != null && owned.Count > 0)
                    owned[0].prosperity = Math.Max(0f, Math.Min(100f, owned[0].prosperity + ch.fiefProsperityDelta));
            }

            ApplyAlignmentShift(story, ch.alignmentShift);
            story.crisisThreat = Math.Max(0f, Math.Min(100f, story.crisisThreat + ch.threatDelta));

            if (!string.IsNullOrEmpty(ch.removeFlag)) story.RemoveFlag(ch.removeFlag);
            if (!string.IsNullOrEmpty(ch.addFlag)) story.AddFlag(ch.addFlag);

            if (ch.triggerWarWithAnchor && player != null && story.anchorKingdomId > 0 &&
                player.kingdomId != story.anchorKingdomId)
            {
                DiplomacyTradeSystem.DeclareWar(state, world, player.kingdomId, story.anchorKingdomId,
                    "The Steel Crusade", out _, out _);
            }
            if (ch.triggerTruceWithAnchor && player != null && story.anchorKingdomId > 0 &&
                player.kingdomId != story.anchorKingdomId)
            {
                EnsureTruce(state, player.kingdomId, story.anchorKingdomId, 365 * 2);
            }

            if (ev.kind == GrandStoryEventKind.EraBeat)
            {
                if (ev.era == 1 && story.era1CompletedDay <= 0) story.era1CompletedDay = Math.Max(1, state.totalDays);
                else if (ev.era == 2 && story.era2CompletedDay <= 0) story.era2CompletedDay = Math.Max(1, state.totalDays);
                else if (ev.era == 3 && story.era3CompletedDay <= 0) story.era3CompletedDay = Math.Max(1, state.totalDays);
            }

            if (ev.kind == GrandStoryEventKind.Finale || ch.endingId != GrandStoryEndingId.None)
            {
                story.isCompleted = true;
                story.endingId = ch.endingId;
                story.endedYear = state.year;
                story.crisisThreat = 0f;
            }

            string logText = !string.IsNullOrEmpty(ch.chronicleLine)
                ? ch.chronicleLine
                : $"{ev.title}: chose {ch.label}.";
            string category = story.isCompleted ? "Saga" : (ev.IsMajor ? "Chronicle" : "Dispatch");
            state.AddLog(category, logText, ev.focusFiefId);

            if (ev.IsMajor)
            {
                story.AddMilestone(new GrandStoryMilestone
                {
                    day = state.totalDays,
                    year = state.year,
                    generation = Math.Max(1, story.generationCount),
                    era = ev.era,
                    kind = ev.kind,
                    headline = ev.title,
                    choiceLabel = ch.label,
                    resultingAlignment = story.alignment,
                    endingId = ch.endingId
                });
            }

            summary = story.isCompleted
                ? $"{GetStoryTitle(story)} concluded: {GetEndingTitle(story.endingId)}!"
                : $"{ev.title} — {ch.label} ({story.alignment}).";
            return true;
        }

        private static GrandStoryEvent BuildEraEvent(
            CampaignState state,
            CongiaWorldBlueprint world,
            GrandStoryState story,
            int era,
            CampaignFeatureFlags flags)
        {
            if (story.activeStory == GrandStoryId.IronLineage)
                return IronLineageStory.BuildEraEvent(state, world, story, era, flags);
            if (story.activeStory == GrandStoryId.CenturyLedger)
                return CenturyLedgerStory.BuildEraEvent(state, world, story, era, flags);
            return null;
        }

        private static GrandStoryEvent BuildEchoEvent(
            CampaignState state,
            CongiaWorldBlueprint world,
            GrandStoryState story,
            CampaignFeatureFlags flags,
            int variant)
        {
            if (story.activeStory == GrandStoryId.IronLineage)
                return IronLineageStory.BuildEchoEvent(state, world, story, flags, variant);
            if (story.activeStory == GrandStoryId.CenturyLedger)
                return CenturyLedgerStory.BuildEchoEvent(state, world, story, flags, variant);
            return null;
        }

        private static GrandStoryEvent BuildSuccessionHandoffEvent(
            CampaignState state,
            GrandStoryState story,
            string prevName,
            string heirName)
        {
            HouseAlignment prevAlign = story.alignment;
            HouseAlignment breakTarget = prevAlign == HouseAlignment.Defender
                ? HouseAlignment.Collaborator
                : (prevAlign == HouseAlignment.Collaborator ? HouseAlignment.Defender : HouseAlignment.Defender);
            string repudiateFlag = prevAlign == HouseAlignment.Collaborator
                ? (story.activeStory == GrandStoryId.IronLineage ? "iron_tribute_pact" : "ledger_silent_partner")
                : string.Empty;
            string breakNote = !string.IsNullOrEmpty(repudiateFlag) && story.HasFlag(repudiateFlag)
                ? "Repudiates inherited pact · "
                : string.Empty;

            string storyTitle = GetStoryTitle(story);
            string body = $"{prevName} is gone; {heirName} takes the House seal (Gen {story.generationCount}). Decide whether to honor, pivot, or break your predecessor's stance on {storyTitle}.";

            var ev = new GrandStoryEvent
            {
                eventId = story.AllocateEventId(),
                storyId = story.activeStory,
                kind = GrandStoryEventKind.SuccessionHandoff,
                era = Math.Max(1, story.currentEra),
                title = "Passing the Torch",
                body = body,
                threadNote = $"Inherited Stance: {prevAlign} · Active Threads: {story.inheritedFlags.Count}",
                focusFiefId = story.anchorFiefId,
                createdDay = state.totalDays,
                createdYear = state.year,
                predecessorName = prevName,
                heirName = heirName
            };

            ev.choices.Add(new GrandStoryChoiceDef
            {
                choiceIndex = 0,
                label = $"Honor {prevName}'s Stance",
                outcomePreview = $"<b>+8 Renown · +6 Influence · Keeps {prevAlign}</b>",
                alignmentShift = prevAlign == HouseAlignment.Neutral ? HouseAlignment.Defender : prevAlign,
                renownDelta = 8f,
                influenceDelta = 6f,
                addFlag = $"torch_honored_gen_{story.generationCount}",
                chronicleLine = $"{heirName} swore to honor {prevName}'s stance on {storyTitle}."
            });
            ev.choices.Add(new GrandStoryChoiceDef
            {
                choiceIndex = 1,
                label = "Pivot to Pragmatism",
                outcomePreview = "<b>-100 uncia · Threat +2 · Alignment: Opportunist</b>",
                alignmentShift = HouseAlignment.Opportunist,
                goldDelta = -100f,
                threatDelta = 2f,
                addFlag = $"torch_pivoted_gen_{story.generationCount}",
                chronicleLine = $"{heirName} pivoted the House toward cautious pragmatism regarding {storyTitle}."
            });
            ev.choices.Add(new GrandStoryChoiceDef
            {
                choiceIndex = 2,
                label = $"Break with {prevName}",
                outcomePreview = $"<b>-10 Renown · Threat +10 · {breakNote}Alignment: {breakTarget}</b>",
                alignmentShift = breakTarget,
                renownDelta = -10f,
                threatDelta = 10f,
                addFlag = $"torch_broken_gen_{story.generationCount}",
                removeFlag = repudiateFlag,
                chronicleLine = $"{heirName} broke openly with {prevName}'s policy on {storyTitle}, shifting to {breakTarget}."
            });
            return ev;
        }

        private static void ApplyAlignmentShift(GrandStoryState story, HouseAlignment shift)
        {
            if (story == null || shift == HouseAlignment.Neutral) return;
            if (shift == HouseAlignment.Defender) story.defenderScore++;
            else if (shift == HouseAlignment.Opportunist) story.opportunistScore++;
            else if (shift == HouseAlignment.Collaborator) story.collaboratorScore++;
            story.alignment = shift;
        }

        private static void EnqueueEvent(GrandStoryState story, GrandStoryEvent ev)
        {
            story.EnsureLists();
            if (story.pendingEvents.Count >= GrandStoryState.MaxPendingEvents)
            {
                // Prefer evicting an older Echo rather than an unresolved major Era/Succession/Finale beat
                int dropIdx = -1;
                for (int i = 0; i < story.pendingEvents.Count; i++)
                {
                    if (story.pendingEvents[i] != null && !story.pendingEvents[i].IsMajor)
                    {
                        dropIdx = i;
                        break;
                    }
                }
                if (dropIdx >= 0) story.pendingEvents.RemoveAt(dropIdx);
                else story.pendingEvents.RemoveAt(0);
            }
            story.pendingEvents.Add(ev);
        }

        private static void ResolveAnchors(CampaignState state, CongiaWorldBlueprint world, GrandStoryState story)
        {
            if (story.anchorKingdomId <= 0)
            {
                story.anchorKingdomId = story.activeStory == GrandStoryId.IronLineage
                    ? IronLineageStory.ResolveAnchorKingdom(state, world)
                    : CenturyLedgerStory.ResolveAnchorKingdom(state, world);
            }
            if (story.anchorFiefId <= 0)
            {
                story.anchorFiefId = story.activeStory == GrandStoryId.IronLineage
                    ? IronLineageStory.ResolveAnchorFief(world, story.anchorKingdomId)
                    : CenturyLedgerStory.ResolveAnchorFief(state, world, story.anchorKingdomId);
            }
        }

        private static void CaptureObservedRuler(CampaignState state, GrandStoryState story)
        {
            if (state == null || story == null) return;
            story.lastObservedPlayerLordId = state.playerLordId;
            story.lastObservedPlayerHeadCharId = GetLivingPlayerHeadCharId(state, state.playerLordId);
            story.lastObservedPlayerName = ResolveCurrentPlayerDisplayName(state, state.playerLordId, story.lastObservedPlayerHeadCharId);
        }

        private static int GetLivingPlayerHeadCharId(CampaignState state, int playerLordId)
        {
            if (state?.dynasty == null || playerLordId <= 0) return -1;
            DynastyCharacter head = state.dynasty.GetHouseHead(playerLordId);
            return head != null && head.isAlive ? head.charId : -1;
        }

        private static string ResolveCurrentPlayerDisplayName(CampaignState state, int lordId, int headCharId)
        {
            if (state?.dynasty != null && headCharId > 0)
            {
                DynastyCharacter h = state.dynasty.GetCharacter(headCharId);
                if (h != null && !string.IsNullOrEmpty(h.firstName)) return h.firstName;
            }
            LordState lord = state != null ? state.GetLord(lordId) : null;
            return lord != null && !string.IsNullOrEmpty(lord.name) ? lord.name : "The Ruler";
        }

        private static int ComputeNextEchoCooldown(GrandStoryState story, Random rng)
        {
            int span = MaxEchoCooldownDays - MinEchoCooldownDays + 1;
            int offset = rng != null
                ? rng.Next(0, span)
                : Math.Abs(unchecked(story.storySeed + story.echoCount * 7919)) % span;
            return MinEchoCooldownDays + offset;
        }

        private static void EnsureTruce(CampaignState state, int kA, int kB, int durationDays)
        {
            if (state == null || kA <= 0 || kB <= 0 || kA == kB) return;
            if (state.truces == null) state.truces = new List<TruceState>();
            int expiry = state.totalDays + Math.Max(30, durationDays);
            for (int i = 0; i < state.truces.Count; i++)
            {
                if (state.truces[i] != null && state.truces[i].Matches(kA, kB))
                {
                    state.truces[i].expiresOnDay = Math.Max(state.truces[i].expiresOnDay, expiry);
                    return;
                }
            }
            state.truces.Add(new TruceState { kingdomA = kA, kingdomB = kB, expiresOnDay = expiry });
        }

        private static List<string> FormatFlagLabels(List<string> flags, int maxCount)
        {
            var result = new List<string>(Math.Min(maxCount, flags.Count));
            int start = Math.Max(0, flags.Count - maxCount);
            for (int i = start; i < flags.Count; i++)
            {
                if (string.IsNullOrEmpty(flags[i])) continue;
                result.Add(flags[i].Replace('_', ' '));
            }
            return result;
        }
    }
}
