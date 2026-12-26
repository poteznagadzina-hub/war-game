using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace WarGame.Campaign
{
    /// <summary>
    /// Hidden multi-year strategic posture evaluated per kingdom by KingdomAiDirector.
    /// Never exposed directly in Runtime UI; players read intent from real actions only.
    /// </summary>
    public enum KingdomStrategicPosture
    {
        Expansionist = 0,
        Mercantile = 1,
        Consolidating = 2,
        Defensive = 3,
        Opportunistic = 4
    }

    /// <summary>
    /// Flat JsonUtility-compatible per-kingdom AI memory, hidden posture, cooldowns,
    /// rivalry targets, insolvency recovery state, and internal telemetry counters.
    /// </summary>
    [Serializable]
    public class KingdomAiProfile
    {
        public int kingdomId;
        public int assignedTickDay = 1;

        // Hidden strategic intent
        public KingdomStrategicPosture posture = KingdomStrategicPosture.Consolidating;
        public int postureLockedUntilDay;
        public int primaryRivalKingdomId = -1;
        public int secondaryRivalKingdomId = -1;
        public int coalitionTargetKingdomId = -1;
        public int lastEvaluatedDay = -1;

        // Generational pacing & module cooldowns (30 days/month, 360 days/year)
        public int consolidationUntilDay;
        public int lastMajorWarEndedDay = -1;
        public int lastOffensiveWarDeclaredDay = -9999;
        public int lastMotionProposedDay = -9999;
        public int lastSpyOpDay = -9999;
        public int lastUniversityActionDay = -9999;
        public int lastTournamentActionDay = -9999;
        public int lastMarriageCheckDay = -9999;
        public int lastRansomCheckDay = -9999;
        public int lastDiplomacyActionDay = -9999;
        public bool wasAtWarLastTick;

        // Fair economy & anti-death-spiral recovery state
        public bool inInsolvencyRecovery;
        public int insolvencyMonthsCount;
        public int emergencyFloorGrantsCount;
        public float lastEstimatedDailyNet;
        public int standingArmyCapSquads = 6;
        public float peacetimeReserveTarget = 1200f;

        // Internal telemetry (headless tests & diagnostics only; never exposed in UI)
        public int totalMonthlyTicks;
        public int offensiveWarsInitiated;
        public int coalitionWarsJoined;
        public int peaceTreatiesProposed;
        public int tradePactsProposed;
        public int embargoesIssued;
        public int tariffsAdjusted;
        public int loansTaken;
        public int debasementsTriggered;
        public int squadsDisbandedForDebt;
        public int marriagesArranged;
        public int ransomsExecuted;
        public int motionsProposed;
        public int spyActionsTaken;
        public int universityActionsTaken;
        public int tournamentsSponsored;

        public void CopyFrom(KingdomAiProfile other)
        {
            if (other == null) return;
            kingdomId = other.kingdomId;
            assignedTickDay = other.assignedTickDay;
            posture = other.posture;
            postureLockedUntilDay = other.postureLockedUntilDay;
            primaryRivalKingdomId = other.primaryRivalKingdomId;
            secondaryRivalKingdomId = other.secondaryRivalKingdomId;
            coalitionTargetKingdomId = other.coalitionTargetKingdomId;
            lastEvaluatedDay = other.lastEvaluatedDay;
            consolidationUntilDay = other.consolidationUntilDay;
            lastMajorWarEndedDay = other.lastMajorWarEndedDay;
            lastOffensiveWarDeclaredDay = other.lastOffensiveWarDeclaredDay;
            lastMotionProposedDay = other.lastMotionProposedDay;
            lastSpyOpDay = other.lastSpyOpDay;
            lastUniversityActionDay = other.lastUniversityActionDay;
            lastTournamentActionDay = other.lastTournamentActionDay;
            lastMarriageCheckDay = other.lastMarriageCheckDay;
            lastRansomCheckDay = other.lastRansomCheckDay;
            lastDiplomacyActionDay = other.lastDiplomacyActionDay;
            wasAtWarLastTick = other.wasAtWarLastTick;
            inInsolvencyRecovery = other.inInsolvencyRecovery;
            insolvencyMonthsCount = other.insolvencyMonthsCount;
            emergencyFloorGrantsCount = other.emergencyFloorGrantsCount;
            lastEstimatedDailyNet = other.lastEstimatedDailyNet;
            standingArmyCapSquads = other.standingArmyCapSquads;
            peacetimeReserveTarget = other.peacetimeReserveTarget;
            totalMonthlyTicks = other.totalMonthlyTicks;
            offensiveWarsInitiated = other.offensiveWarsInitiated;
            coalitionWarsJoined = other.coalitionWarsJoined;
            peaceTreatiesProposed = other.peaceTreatiesProposed;
            tradePactsProposed = other.tradePactsProposed;
            embargoesIssued = other.embargoesIssued;
            tariffsAdjusted = other.tariffsAdjusted;
            loansTaken = other.loansTaken;
            debasementsTriggered = other.debasementsTriggered;
            squadsDisbandedForDebt = other.squadsDisbandedForDebt;
            marriagesArranged = other.marriagesArranged;
            ransomsExecuted = other.ransomsExecuted;
            motionsProposed = other.motionsProposed;
            spyActionsTaken = other.spyActionsTaken;
            universityActionsTaken = other.universityActionsTaken;
            tournamentsSponsored = other.tournamentsSponsored;
        }
    }

    [Serializable]
    public class KingdomThreatEntry
    {
        public int kingdomId;
        public float fiefShare;
        public int ownedFiefCount;
        public int recentAnnexations;
        public bool coalitionThresholdExceeded;
    }

    [Serializable]
    public class KingdomFiefCountEntry
    {
        public int kingdomId;
        public int fiefCount;
        public int recordedDay;
    }

    /// <summary>
    /// Root side-car state for the Autonomous Kingdom AI Director.
    /// Attached to CampaignState via KingdomAiRegistry so CampaignState.cs stays untouched.
    /// </summary>
    [Serializable]
    public class KingdomAiWorldState
    {
        public const int CurrentVersion = 1;

        public int version = CurrentVersion;
        public bool initialized;
        public int lastBaselineRollDay = -1;
        public List<KingdomAiProfile> profiles = new List<KingdomAiProfile>();
        public List<KingdomThreatEntry> threatSnapshot = new List<KingdomThreatEntry>();
        public List<KingdomFiefCountEntry> baselineFiefCounts = new List<KingdomFiefCountEntry>();

        public void EnsureLists()
        {
            if (profiles == null) profiles = new List<KingdomAiProfile>();
            if (threatSnapshot == null) threatSnapshot = new List<KingdomThreatEntry>();
            if (baselineFiefCounts == null) baselineFiefCounts = new List<KingdomFiefCountEntry>();
        }

        public KingdomAiProfile GetProfile(int kingdomId)
        {
            if (profiles == null) return null;
            for (int i = 0; i < profiles.Count; i++)
            {
                if (profiles[i] != null && profiles[i].kingdomId == kingdomId)
                    return profiles[i];
            }
            return null;
        }

        public KingdomAiProfile GetOrCreateProfile(int kingdomId, int defaultTickDay = 1)
        {
            EnsureLists();
            KingdomAiProfile existing = GetProfile(kingdomId);
            if (existing != null) return existing;

            var created = new KingdomAiProfile
            {
                kingdomId = kingdomId,
                assignedTickDay = ClampTickDay(defaultTickDay)
            };
            profiles.Add(created);
            return created;
        }

        public KingdomThreatEntry GetThreatEntry(int kingdomId)
        {
            if (threatSnapshot == null) return null;
            for (int i = 0; i < threatSnapshot.Count; i++)
            {
                if (threatSnapshot[i] != null && threatSnapshot[i].kingdomId == kingdomId)
                    return threatSnapshot[i];
            }
            return null;
        }

        public int GetBaselineFiefCount(int kingdomId, int fallbackCount)
        {
            if (baselineFiefCounts == null) return fallbackCount;
            for (int i = 0; i < baselineFiefCounts.Count; i++)
            {
                if (baselineFiefCounts[i] != null && baselineFiefCounts[i].kingdomId == kingdomId)
                    return baselineFiefCounts[i].fiefCount;
            }
            return fallbackCount;
        }

        public void SetBaselineFiefCount(int kingdomId, int count, int day)
        {
            EnsureLists();
            for (int i = 0; i < baselineFiefCounts.Count; i++)
            {
                if (baselineFiefCounts[i] != null && baselineFiefCounts[i].kingdomId == kingdomId)
                {
                    baselineFiefCounts[i].fiefCount = count;
                    baselineFiefCounts[i].recordedDay = day;
                    return;
                }
            }
            baselineFiefCounts.Add(new KingdomFiefCountEntry
            {
                kingdomId = kingdomId,
                fiefCount = count,
                recordedDay = day
            });
        }

        public static int ComputeAssignedTickDay(int sortedKingdomIndex)
        {
            if (sortedKingdomIndex < 0) sortedKingdomIndex = 0;
            // First 6 kingdoms map deterministically to days 1, 6, 11, 16, 21, 26.
            if (sortedKingdomIndex < 6)
                return 1 + sortedKingdomIndex * 5;
            // Additional dynamic/rebel kingdoms spread across remaining days without piling onto day 1.
            return 1 + ((sortedKingdomIndex * 5 + (sortedKingdomIndex / 6) * 2) % Calendar.DaysPerMonth);
        }

        public static int ClampTickDay(int day)
        {
            if (day < 1) return 1;
            if (day > Calendar.DaysPerMonth) return Calendar.DaysPerMonth;
            return day;
        }
    }

    /// <summary>
    /// Side-car attachment table binding KingdomAiWorldState to CampaignState without
    /// modifying CampaignState.cs (&gt;1,000L).
    /// </summary>
    public static class KingdomAiRegistry
    {
        private static readonly ConditionalWeakTable<CampaignState, KingdomAiWorldState> Table =
            new ConditionalWeakTable<CampaignState, KingdomAiWorldState>();

        public static KingdomAiWorldState GetOrCreate(CampaignState state)
        {
            if (state == null) return new KingdomAiWorldState();
            KingdomAiWorldState ws = Table.GetValue(state, _ => new KingdomAiWorldState());
            ws.EnsureLists();
            return ws;
        }

        public static bool TryGet(CampaignState state, out KingdomAiWorldState ws)
        {
            ws = null;
            if (state == null) return false;
            return Table.TryGetValue(state, out ws) && ws != null;
        }

        public static void Attach(CampaignState state, KingdomAiWorldState ws)
        {
            if (state == null) return;
            KingdomAiWorldState clean = ws ?? new KingdomAiWorldState();
            clean.EnsureLists();
            Table.Remove(state);
            Table.Add(state, clean);
        }
    }
}
