using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace WarGame.Campaign
{
    public enum GrandStoryId
    {
        None = 0,
        IronLineage = 1,
        CenturyLedger = 2
    }

    public enum HouseAlignment
    {
        Neutral = 0,
        Defender = 1,
        Opportunist = 2,
        Collaborator = 3
    }

    public enum GrandStoryEventKind
    {
        EraBeat = 0,
        Echo = 1,
        SuccessionHandoff = 2,
        Finale = 3
    }

    public enum GrandStoryEndingId
    {
        None = 0,
        // Iron Lineage endings
        Iron_BrokenBanner = 1,
        Iron_SeveredRoot = 2,
        Iron_UsurpedCrown = 3,
        // Century Ledger endings
        Ledger_BurnTheVault = 4,
        Ledger_ContinentalEmbargo = 5,
        Ledger_GrandDirector = 6
    }

    /// <summary>
    /// Flat JsonUtility-compatible choice definition attached to a pending GrandStoryEvent.
    /// Carries concrete mechanical previews and deterministic effects.
    /// </summary>
    [Serializable]
    public class GrandStoryChoiceDef
    {
        public int choiceIndex;
        public string label = string.Empty;
        public string outcomePreview = string.Empty;
        public HouseAlignment alignmentShift = HouseAlignment.Neutral;
        public float threatDelta;
        public float goldDelta;
        public float renownDelta;
        public float influenceDelta;
        public float debtDelta;
        public float fiefProsperityDelta;
        public bool clearsDebt;
        public bool triggerWarWithAnchor;
        public bool triggerTruceWithAnchor;
        public bool usedFallback;
        public string addFlag = string.Empty;
        public string removeFlag = string.Empty;
        public GrandStoryEndingId endingId = GrandStoryEndingId.None;
        public string chronicleLine = string.Empty;
    }

    /// <summary>
    /// Pending or resolved narrative decision beat presented via GrandStoryEventModalUI.
    /// </summary>
    [Serializable]
    public class GrandStoryEvent
    {
        public int eventId;
        public GrandStoryId storyId = GrandStoryId.None;
        public GrandStoryEventKind kind = GrandStoryEventKind.Echo;
        public int era;
        public string title = string.Empty;
        public string body = string.Empty;
        public string threadNote = string.Empty;
        public int focusFiefId = -1;
        public int createdDay;
        public int createdYear;
        public string predecessorName = string.Empty;
        public string heirName = string.Empty;
        public bool usedFallback;
        public List<GrandStoryChoiceDef> choices = new List<GrandStoryChoiceDef>();

        public bool IsMajor =>
            kind == GrandStoryEventKind.EraBeat ||
            kind == GrandStoryEventKind.SuccessionHandoff ||
            kind == GrandStoryEventKind.Finale;

        public void EnsureLists()
        {
            if (choices == null) choices = new List<GrandStoryChoiceDef>();
        }
    }

    /// <summary>
    /// Persistent historical record stamped on era decisions, succession pivots, and endings.
    /// </summary>
    [Serializable]
    public class GrandStoryMilestone
    {
        public int day;
        public int year;
        public int generation = 1;
        public int era;
        public GrandStoryEventKind kind;
        public string headline = string.Empty;
        public string choiceLabel = string.Empty;
        public HouseAlignment resultingAlignment;
        public GrandStoryEndingId endingId;
    }

    /// <summary>
    /// Flat JsonUtility-compatible multi-generational storyline state attached to CampaignState
    /// via GrandStoryStateRegistry so CampaignState.cs (>1,000L) stays untouched.
    /// </summary>
    [Serializable]
    public class GrandStoryState
    {
        public const int MaxPendingEvents = 3;
        public const int MaxMilestones = 64;
        public const int MaxInheritedFlags = 32;

        // Core identity & spoiler gate
        public GrandStoryId activeStory = GrandStoryId.None;
        public bool isRevealed;
        public bool isCompleted;
        public GrandStoryEndingId endingId = GrandStoryEndingId.None;
        public int startYear = 1;
        public int endedYear;
        public int currentEra; // 0 = dormant/hidden, 1..4 = active era
        public int storySeed;

        // House alignment, threat & inherited threads
        public HouseAlignment alignment = HouseAlignment.Neutral;
        public int defenderScore;
        public int opportunistScore;
        public int collaboratorScore;
        public float crisisThreat;
        public int generationCount = 1;
        public float syndicateDebtUncia;
        public int anchorKingdomId = -1;
        public int anchorFiefId = -1;
        public List<string> inheritedFlags = new List<string>();

        // Pacing & cooldowns (totalDays)
        public int nextEventId = 1;
        public int revealTargetYear;
        public int era2TargetYear;
        public int era3TargetYear;
        public int era4TargetYear;
        public int nextEchoEarliestDay;
        public int era1CompletedDay;
        public int era2CompletedDay;
        public int era3CompletedDay;
        public int lastEventDay = -9999;
        public int lastSuccessionHandoffDay = -9999;
        public int echoCount;

        // Succession tracking (avoids modifying Dynasty/Character engines)
        public int lastObservedPlayerLordId = -1;
        public int lastObservedPlayerHeadCharId = -1;
        public string lastObservedPlayerName = string.Empty;

        // Queued decisions & history
        public List<GrandStoryEvent> pendingEvents = new List<GrandStoryEvent>();
        public List<GrandStoryMilestone> milestones = new List<GrandStoryMilestone>();

        public void EnsureLists()
        {
            if (inheritedFlags == null) inheritedFlags = new List<string>();
            if (pendingEvents == null) pendingEvents = new List<GrandStoryEvent>();
            if (milestones == null) milestones = new List<GrandStoryMilestone>();
            for (int i = 0; i < pendingEvents.Count; i++)
            {
                pendingEvents[i]?.EnsureLists();
            }
        }

        public bool HasFlag(string flag)
        {
            if (string.IsNullOrEmpty(flag) || inheritedFlags == null) return false;
            for (int i = 0; i < inheritedFlags.Count; i++)
            {
                if (string.Equals(inheritedFlags[i], flag, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        public void AddFlag(string flag)
        {
            if (string.IsNullOrEmpty(flag)) return;
            EnsureLists();
            if (HasFlag(flag)) return;
            inheritedFlags.Add(flag);
            if (inheritedFlags.Count > MaxInheritedFlags)
                inheritedFlags.RemoveAt(0);
        }

        public void RemoveFlag(string flag)
        {
            if (string.IsNullOrEmpty(flag) || inheritedFlags == null) return;
            for (int i = inheritedFlags.Count - 1; i >= 0; i--)
            {
                if (string.Equals(inheritedFlags[i], flag, StringComparison.OrdinalIgnoreCase))
                    inheritedFlags.RemoveAt(i);
            }
        }

        public int AllocateEventId()
        {
            int id = nextEventId > 0 ? nextEventId : 1;
            nextEventId = id + 1;
            return id;
        }

        public void AddMilestone(GrandStoryMilestone ms)
        {
            if (ms == null) return;
            EnsureLists();
            milestones.Add(ms);
            if (milestones.Count > MaxMilestones)
                milestones.RemoveRange(0, milestones.Count - MaxMilestones);
        }

        public bool HasPendingMajorEvent()
        {
            if (pendingEvents == null) return false;
            for (int i = 0; i < pendingEvents.Count; i++)
            {
                if (pendingEvents[i] != null && pendingEvents[i].IsMajor)
                    return true;
            }
            return false;
        }

        public GrandStoryEvent GetNextPendingEvent()
        {
            if (pendingEvents == null || pendingEvents.Count == 0) return null;
            // Major beats (Finale > SuccessionHandoff > EraBeat) take priority over minor Echoes
            GrandStoryEvent best = null;
            int bestPrio = -1;
            for (int i = 0; i < pendingEvents.Count; i++)
            {
                GrandStoryEvent e = pendingEvents[i];
                if (e == null) continue;
                int prio = e.kind == GrandStoryEventKind.Finale ? 4
                    : (e.kind == GrandStoryEventKind.SuccessionHandoff ? 3
                        : (e.kind == GrandStoryEventKind.EraBeat ? 2 : 1));
                if (prio > bestPrio)
                {
                    bestPrio = prio;
                    best = e;
                }
            }
            return best;
        }
    }

    /// <summary>
    /// Side-car attachment table binding GrandStoryState to CampaignState without
    /// modifying CampaignState.cs (&gt;1,000L).
    /// </summary>
    public static class GrandStoryStateRegistry
    {
        private static readonly ConditionalWeakTable<CampaignState, GrandStoryState> Table =
            new ConditionalWeakTable<CampaignState, GrandStoryState>();

        public static GrandStoryState GetOrCreate(CampaignState state)
        {
            if (state == null) return new GrandStoryState();
            GrandStoryState gs = Table.GetValue(state, _ => new GrandStoryState());
            gs.EnsureLists();
            return gs;
        }

        public static bool TryGet(CampaignState state, out GrandStoryState story)
        {
            if (state == null)
            {
                story = null;
                return false;
            }
            bool ok = Table.TryGetValue(state, out story);
            if (ok && story != null) story.EnsureLists();
            return ok;
        }

        public static void Attach(CampaignState state, GrandStoryState story)
        {
            if (state == null) return;
            GrandStoryState target = story ?? new GrandStoryState();
            target.EnsureLists();
            Table.Remove(state);
            Table.Add(state, target);
        }
    }
}
