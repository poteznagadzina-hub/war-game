using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace WarGame.Campaign
{
    public enum QuestId
    {
        LayOfCongia = 1,
        BloodOnTheRoad = 2,
        MerchantsLedger = 3,
        NameWorthMarrying = 4,
        StonesAndCoin = 5,
        UnderOneRoof = 6,
        NextGeneration = 7,
        MasksAndWhispers = 8,
        CouncilFloor = 9,
        SteelAndChains = 10,
        EyesInTheDark = 11,
        HallsOfLearning = 12,
        CrownOfCongia = 13
    }

    public enum QuestStatus
    {
        Locked = 0,
        Active = 1,
        Completed = 2,
        Dismissed = 3
    }

    public enum QuestRewardKind
    {
        Uncia = 0,
        Supplies = 1,
        Renown = 2,
        LuxuryGood = 3
    }

    public enum QuestActionTargetKind
    {
        None = 0,
        // Map view switches
        SwitchViewCampaign = 1,
        SwitchViewPolitics = 2,
        SwitchViewEconomy = 3,
        // Modal/panel openers
        OpenWarhost = 10,
        OpenEconomyMarkets = 11,
        OpenEconomyArbitrage = 12,
        OpenEconomyCaravans = 13,
        OpenTreasuryFiscal = 14,
        OpenTreasuryLoans = 15,
        OpenPlayerFief = 16,
        OpenDynastyFamily = 17,
        OpenDynastyCourtship = 18,
        OpenDynastyTournaments = 19,
        OpenDynastyManor = 20,
        OpenDynastyEducation = 21,
        OpenDynastyBalls = 22,
        OpenDynastyIntrigue = 23,
        OpenDynastySpyNetworks = 24,
        OpenDynastyPrisoners = 25,
        OpenDynastyUniversities = 26,
        OpenPoliticsRealm = 27,
        OpenPoliticsMotions = 28,
        OpenPoliticsFactions = 29,
        OpenDiplomacyTrade = 30,
        OpenDiplomacyWars = 31,
        // World camera jumps (Fog of War guarded)
        FocusPlayerArmy = 40,
        FocusNeighborFief = 41,
        FocusOwnedFief = 42,
        FocusActiveTournament = 43,
        FocusVisibleBandit = 44,
        FocusVisibleSmuggler = 45,
        FocusDiscoveredHideout = 46,
        FocusActiveSiege = 47,
        FocusEnemyBorder = 48
    }

    [Serializable]
    public class QuestRewardDef
    {
        public QuestRewardKind kind;
        public float amount;

        public QuestRewardDef() { }

        public QuestRewardDef(QuestRewardKind kind, float amount)
        {
            this.kind = kind;
            this.amount = amount;
        }

        public string FormatBadge()
        {
            switch (kind)
            {
                case QuestRewardKind.Uncia:
                    return $"+{amount:0} u";
                case QuestRewardKind.Supplies:
                    return $"+{amount:0} sup";
                case QuestRewardKind.Renown:
                    return $"+{amount:0} Ren";
                case QuestRewardKind.LuxuryGood:
                    int cnt = Math.Max(1, (int)Math.Round(amount));
                    return cnt == 1 ? "+1 Luxury" : $"+{cnt} Luxury";
                default:
                    return string.Empty;
            }
        }
    }

    [Serializable]
    public class QuestStepDef
    {
        public string label = string.Empty;
        public int targetCount = 1;
        public bool isOptional;
        public QuestActionTargetKind actionTarget = QuestActionTargetKind.None;

        public QuestStepDef() { }

        public QuestStepDef(string label, int targetCount, QuestActionTargetKind actionTarget, bool isOptional = false)
        {
            this.label = label ?? string.Empty;
            this.targetCount = Math.Max(1, targetCount);
            this.actionTarget = actionTarget;
            this.isOptional = isOptional;
        }
    }

    [Serializable]
    public class QuestDefinition
    {
        public QuestId id;
        public string title = string.Empty;
        public List<QuestStepDef> steps = new List<QuestStepDef>();
        public List<QuestRewardDef> rewards = new List<QuestRewardDef>();

        public string FormatRewardsSummary()
        {
            if (rewards == null || rewards.Count == 0) return string.Empty;
            var parts = new List<string>(rewards.Count);
            for (int i = 0; i < rewards.Count; i++)
            {
                if (rewards[i] != null) parts.Add(rewards[i].FormatBadge());
            }
            return string.Join("  ", parts);
        }
    }

    [Serializable]
    public class QuestStepProgress
    {
        public int stepIndex;
        public int current;
        public int target = 1;
        public bool completed;
    }

    [Serializable]
    public class QuestProgressRecord
    {
        public QuestId questId;
        public QuestStatus status = QuestStatus.Locked;
        public bool isPinned;
        public int unlockedDay = -1;
        public int completedDay = -1;
        public int dismissedDay = -1;
        public bool rewardClaimed;
        public List<QuestStepProgress> steps = new List<QuestStepProgress>();

        public void EnsureLists()
        {
            if (steps == null) steps = new List<QuestStepProgress>();
        }
    }

    /// <summary>
    /// Flat JsonUtility-compatible counters for one-shot UI inspections and player actions
    /// that are not otherwise permanently recorded inside CampaignState.
    /// </summary>
    [Serializable]
    public class QuestEventCounters
    {
        public bool visitedViewCampaign;
        public bool visitedViewPolitics;
        public bool visitedViewEconomy;
        public int startFiefId = -1;
        public bool marchedToAnotherFief;
        public bool inspectedWarhostSupply;
        public bool inspectedMarketEconomy;
        public bool inspectedFiscalOrLoans;
        public bool inspectedFactions;
        public bool inspectedUniversity;
        public int smugglerEncountersResolved;
        public int councilMotionsLobbied;
        public int tradePactsOrTariffsSigned;
        public int buildingsStarted;
        public int stewardToggles;
        public int caravansDispatched;
        public int profitableSales;
        public int siegesInitiated;
        public int fieldBattlesWon;
        public int desertersHired;
        public int spyOpsExecuted;
        public int tournamentsEntered;
        public int courtshipGiftsOrDedications;
        public int rivalDuelsResolved;
        public int ballsHostedOrAttended;
        public int secretsUncovered;
        public int plotsInitiated;
        public int researchGrantsFunded;
        public int peaceTreatiesSigned;
        public int independenceDeclared;
        public int childAtWarOrTournament;
        public int ransomOrCaptiveNegotiated;
        public int veteranXpEarned;
        public int hideoutsCleared;

        public int VisitedMapViewCount =>
            (visitedViewCampaign ? 1 : 0) +
            (visitedViewPolitics ? 1 : 0) +
            (visitedViewEconomy ? 1 : 0);
    }

    /// <summary>
    /// Root serializable quest state side-car attached to CampaignState via ConditionalWeakTable.
    /// </summary>
    [Serializable]
    public class QuestWorldState
    {
        public const int MaxPinnedQuests = 3;

        public bool guidedQuestsEnabled = true;
        public bool trackerCollapsed;
        public int lastEvaluatedDay = -1;
        public List<QuestProgressRecord> quests = new List<QuestProgressRecord>();
        public List<QuestId> pinnedOrder = new List<QuestId>();
        public QuestEventCounters counters = new QuestEventCounters();

        public void EnsureLists()
        {
            if (quests == null) quests = new List<QuestProgressRecord>();
            if (pinnedOrder == null) pinnedOrder = new List<QuestId>();
            if (counters == null) counters = new QuestEventCounters();
            for (int i = 0; i < quests.Count; i++)
                quests[i]?.EnsureLists();
        }

        public QuestProgressRecord GetRecord(QuestId id)
        {
            if (quests == null) return null;
            for (int i = 0; i < quests.Count; i++)
            {
                if (quests[i] != null && quests[i].questId == id)
                    return quests[i];
            }
            return null;
        }

        public QuestProgressRecord GetOrCreateRecord(QuestId id)
        {
            EnsureLists();
            QuestProgressRecord rec = GetRecord(id);
            if (rec != null) return rec;
            rec = new QuestProgressRecord { questId = id, status = QuestStatus.Locked };
            quests.Add(rec);
            return rec;
        }
    }

    /// <summary>
    /// Side-car registry binding QuestWorldState to CampaignState without modifying CampaignState.cs.
    /// Mirrors CampaignStatsTracker and RogueStateRegistry.
    /// </summary>
    public static class QuestStateRegistry
    {
        private static readonly ConditionalWeakTable<CampaignState, QuestWorldState> Table =
            new ConditionalWeakTable<CampaignState, QuestWorldState>();

        public static QuestWorldState GetOrCreate(CampaignState state)
        {
            if (state == null) return new QuestWorldState();
            QuestWorldState ws = Table.GetValue(state, _ => new QuestWorldState());
            ws.EnsureLists();
            return ws;
        }

        public static bool TryGet(CampaignState state, out QuestWorldState questState)
        {
            questState = null;
            if (state == null) return false;
            if (Table.TryGetValue(state, out questState) && questState != null)
            {
                questState.EnsureLists();
                return true;
            }
            return false;
        }

        public static void Attach(CampaignState state, QuestWorldState data)
        {
            if (state == null) return;
            QuestWorldState clean = data ?? new QuestWorldState();
            clean.EnsureLists();
            Table.Remove(state);
            Table.Add(state, clean);
        }
    }
}
