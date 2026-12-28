using System;
using System.Runtime.CompilerServices;

namespace WarGame.Campaign
{
    public enum TutorialPhase
    {
        Inactive = 0,
        Campaign = 1,
        Battle = 2,
        Skipped = 3,
        Complete = 4
    }

    public enum CampaignTutorialStep
    {
        InspectFief = 0,
        MarchWarhost = 1,
        CheckMarket = 2,
        EngageBandits = 3,
        Done = 4
    }

    public enum BattleTutorialStep
    {
        DeploymentPrep = 0,
        SelectSquad = 1,
        IssueOrder = 2,
        UnpauseCourier = 3,
        Done = 4
    }

    public enum TutorialHighlightTarget
    {
        None = 0,
        HomeFief = 1,
        NeighborFief = 2,
        EconomyViewButton = 3,
        BanditBand = 4,
        StartBattleButton = 5,
        FriendlySquad = 6,
        PausePlayButton = 7
    }

    /// <summary>
    /// Metadata attached to a CampaignState via ConditionalWeakTable so CampaignState.cs (>1,000L)
    /// stays untouched while clearly tagging tutorial sandbox runs.
    /// </summary>
    [Serializable]
    public class TutorialScenarioMetadata
    {
        public bool isTutorialRun;
        public int seed;
        public int kingdomId = -1;
        public int homeFiefId = -1;
        public int marketFiefId = -1;
        public int banditFiefId = -1;
        public int banditBandId = -1;
        public float banditWorldX;
        public float banditWorldY;
        public string homeFiefName = string.Empty;
        public string marketFiefName = string.Empty;
        public string banditBandName = string.Empty;
    }

    /// <summary>
    /// Descriptor for rendering a single compact step card in TutorialOverlayCardUI.
    /// </summary>
    public sealed class TutorialStepView
    {
        public TutorialPhase phase;
        public int stepNumber;
        public int totalSteps;
        public string title = string.Empty;
        public string instruction = string.Empty;
        public string hint = string.Empty;
        public TutorialHighlightTarget highlightTarget;
        public bool showSkipButton = true;
    }

    /// <summary>
    /// Sidecar registry tagging tutorial CampaignStates without modifying CampaignState.cs.
    /// </summary>
    public static class TutorialRunRegistry
    {
        private static readonly ConditionalWeakTable<CampaignState, TutorialScenarioMetadata> Table =
            new ConditionalWeakTable<CampaignState, TutorialScenarioMetadata>();

        public static void Attach(CampaignState state, TutorialScenarioMetadata metadata)
        {
            if (state == null || metadata == null) return;
            Table.Remove(state);
            Table.Add(state, metadata);
        }

        public static bool TryGet(CampaignState state, out TutorialScenarioMetadata metadata)
        {
            metadata = null;
            if (state == null) return false;
            return Table.TryGetValue(state, out metadata) && metadata != null;
        }

        public static bool IsTutorialRun(CampaignState state)
        {
            return TryGet(state, out TutorialScenarioMetadata meta) && meta.isTutorialRun;
        }

        public static void Clear(CampaignState state)
        {
            if (state == null) return;
            Table.Remove(state);
        }
    }
}
