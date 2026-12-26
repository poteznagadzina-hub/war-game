using System;

namespace WarGame.Campaign
{
    /// <summary>
    /// Top-level Codex categories for the In-Game Glossary.
    /// Includes backwards-compatible aliases (All, Dynasty, Intel) for earlier tooltip callers.
    /// </summary>
    public enum GlossaryCategory
    {
        WorldAndMap = 0,
        Warfare = 1,
        IntelAndRogues = 2,
        Economy = 3,
        DynastyAndCourt = 4,
        PoliticsAndCaptivity = 5,
        UniversitiesAndLegacy = 6,
        All = 99,
        Intel = IntelAndRogues,
        Dynasty = DynastyAndCourt
    }

    /// <summary>
    /// Links a Codex entry to an optional CampaignFeatureFlags module toggle so players see
    /// a muted notice whenever that system is disabled in their current campaign options.
    /// </summary>
    public enum GlossaryFeatureFlag
    {
        None = 0,
        FogOfWar = 1,
        SpyNetworks = 2,
        FrontierRogues = 3,
        Tournaments = 4,
        Universities = 5
    }

    /// <summary>
    /// Immutable player-facing Codex entry describing a verified WarGame mechanic.
    /// </summary>
    [Serializable]
    public sealed class GlossaryEntry
    {
        public string Id { get; }
        public string Title { get; }
        public GlossaryCategory Category { get; }
        public string Summary { get; }
        public string[] HowItWorks { get; }
        public string[] Tips { get; }
        public string[] RelatedIds { get; }
        public GlossaryFeatureFlag FeatureFlagTag { get; }

        // Backwards-compatible accessors for callers expecting the compact tooltip schema
        public string id => Id;
        public string title => Title;
        public GlossaryCategory category => Category;
        public string body => Summary;

        public GlossaryEntry(
            string id,
            string title,
            GlossaryCategory category,
            string summary,
            string[] howItWorks,
            string[] tips,
            string[] relatedIds,
            GlossaryFeatureFlag featureFlagTag = GlossaryFeatureFlag.None)
        {
            Id = id ?? string.Empty;
            Title = title ?? string.Empty;
            Category = category;
            Summary = summary ?? string.Empty;
            HowItWorks = howItWorks ?? Array.Empty<string>();
            Tips = tips ?? Array.Empty<string>();
            RelatedIds = relatedIds ?? Array.Empty<string>();
            FeatureFlagTag = featureFlagTag;
        }
    }
}
