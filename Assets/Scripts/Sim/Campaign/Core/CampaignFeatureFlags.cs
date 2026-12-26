using System;
using System.Runtime.CompilerServices;

namespace WarGame.Campaign
{
    /// <summary>
    /// Non-destructive campaign module toggles controlling daily simulation ticks, spawns,
    /// and world-map overlays. Disabling a module pauses its execution without deleting any
    /// existing save data, so toggling it back on resumes seamlessly.
    /// </summary>
    [Serializable]
    public class CampaignFeatureFlags
    {
        public bool enableFogOfWar = true;
        public bool enableSpyNetworks = true;
        public bool enableFrontierRogues = true;
        public bool enableTournaments = true;
        public bool enableUniversities = true;
        public bool enableGrandStorylines = true;

        public CampaignFeatureFlags Clone()
        {
            return new CampaignFeatureFlags
            {
                enableFogOfWar = enableFogOfWar,
                enableSpyNetworks = enableSpyNetworks,
                enableFrontierRogues = enableFrontierRogues,
                enableTournaments = enableTournaments,
                enableUniversities = enableUniversities,
                enableGrandStorylines = enableGrandStorylines
            };
        }

        public void CopyFrom(CampaignFeatureFlags other)
        {
            if (other == null) return;
            enableFogOfWar = other.enableFogOfWar;
            enableSpyNetworks = other.enableSpyNetworks;
            enableFrontierRogues = other.enableFrontierRogues;
            enableTournaments = other.enableTournaments;
            enableUniversities = other.enableUniversities;
            enableGrandStorylines = other.enableGrandStorylines;
        }

        public void ResetDefaults()
        {
            enableFogOfWar = true;
            enableSpyNetworks = true;
            enableFrontierRogues = true;
            enableTournaments = true;
            enableUniversities = true;
            enableGrandStorylines = true;
        }

        public static CampaignFeatureFlags CreateDefaults() => new CampaignFeatureFlags();
    }

    /// <summary>
    /// Side-car attachment table binding CampaignFeatureFlags to CampaignState without
    /// modifying CampaignState.cs (&gt;1,000L).
    /// </summary>
    public static class CampaignFeatureFlagsRegistry
    {
        private static readonly ConditionalWeakTable<CampaignState, CampaignFeatureFlags> Table =
            new ConditionalWeakTable<CampaignState, CampaignFeatureFlags>();

        public static CampaignFeatureFlags Get(CampaignState state)
        {
            if (state == null) return CampaignFeatureFlags.CreateDefaults();
            return Table.GetValue(state, _ => CampaignFeatureFlags.CreateDefaults());
        }

        public static bool TryGet(CampaignState state, out CampaignFeatureFlags flags)
        {
            if (state == null)
            {
                flags = null;
                return false;
            }
            return Table.TryGetValue(state, out flags);
        }

        public static void Set(CampaignState state, CampaignFeatureFlags flags)
        {
            if (state == null) return;
            CampaignFeatureFlags target = Table.GetValue(state, _ => CampaignFeatureFlags.CreateDefaults());
            if (flags != null)
                target.CopyFrom(flags);
            else
                target.ResetDefaults();
        }
    }
}
