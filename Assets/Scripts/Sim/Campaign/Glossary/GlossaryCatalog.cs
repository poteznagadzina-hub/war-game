using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    /// <summary>
    /// Headless registry and search/filter engine for the WarGame In-Game Glossary / Codex.
    /// All entries are populated from split partial files under Assets/Scripts/Sim/Campaign/Glossary/.
    /// </summary>
    public static partial class GlossaryCatalog
    {
        private static readonly GlossaryCategory[] OrderedCategories =
        {
            GlossaryCategory.WorldAndMap,
            GlossaryCategory.Warfare,
            GlossaryCategory.IntelAndRogues,
            GlossaryCategory.Economy,
            GlossaryCategory.DynastyAndCourt,
            GlossaryCategory.PoliticsAndCaptivity,
            GlossaryCategory.UniversitiesAndLegacy
        };

        private static readonly List<GlossaryEntry> Entries = BuildAllEntries();
        private static readonly Dictionary<string, GlossaryEntry> ById = BuildIndex(Entries);

        public static IReadOnlyList<GlossaryCategory> Categories => OrderedCategories;
        public static IReadOnlyList<GlossaryEntry> All => Entries;

        public static GlossaryEntry GetById(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            GlossaryEntry found;
            return ById.TryGetValue(id, out found) ? found : null;
        }

        public static string GetCategoryLabel(GlossaryCategory category)
        {
            switch (category)
            {
                case GlossaryCategory.WorldAndMap: return "World & Map";
                case GlossaryCategory.Warfare: return "Warfare";
                case GlossaryCategory.IntelAndRogues: return "Intel & Rogues";
                case GlossaryCategory.Economy: return "Economy";
                case GlossaryCategory.DynastyAndCourt: return "Dynasty & Court";
                case GlossaryCategory.PoliticsAndCaptivity: return "Politics & Captivity";
                case GlossaryCategory.UniversitiesAndLegacy: return "Universities & Legacy";
                default: return category.ToString();
            }
        }

        public static string GetFeatureFlagLabel(GlossaryFeatureFlag flag)
        {
            switch (flag)
            {
                case GlossaryFeatureFlag.FogOfWar: return "Fog of War";
                case GlossaryFeatureFlag.SpyNetworks: return "Spy Networks";
                case GlossaryFeatureFlag.FrontierRogues: return "Frontier Rogues";
                case GlossaryFeatureFlag.Tournaments: return "Tournaments";
                case GlossaryFeatureFlag.Universities: return "Universities";
                default: return string.Empty;
            }
        }

        public static bool IsFeatureFlagDisabled(CampaignState state, GlossaryFeatureFlag flag)
        {
            if (flag == GlossaryFeatureFlag.None || state == null)
                return false;

            CampaignFeatureFlags flags = CampaignFeatureFlagsRegistry.Get(state);
            if (flags == null) return false;

            switch (flag)
            {
                case GlossaryFeatureFlag.FogOfWar: return !flags.enableFogOfWar;
                case GlossaryFeatureFlag.SpyNetworks: return !flags.enableSpyNetworks;
                case GlossaryFeatureFlag.FrontierRogues: return !flags.enableFrontierRogues;
                case GlossaryFeatureFlag.Tournaments: return !flags.enableTournaments;
                case GlossaryFeatureFlag.Universities: return !flags.enableUniversities;
                default: return false;
            }
        }

        /// <summary>
        /// Filters entries by optional category and case-insensitive substring query across
        /// Title, Summary, and HowItWorks bullet text.
        /// </summary>
        public static List<GlossaryEntry> Filter(GlossaryCategory? category, string query)
        {
            string trimmed = query != null ? query.Trim() : string.Empty;
            bool hasQuery = trimmed.Length > 0;
            var results = new List<GlossaryEntry>(Entries.Count);

            for (int i = 0; i < Entries.Count; i++)
            {
                GlossaryEntry e = Entries[i];
                if (category.HasValue && e.Category != category.Value)
                    continue;

                if (hasQuery && !MatchesQuery(e, trimmed))
                    continue;

                results.Add(e);
            }

            return results;
        }

        /// <summary>
        /// Backwards-compatible overload matching earlier tooltip/glossary callers.
        /// </summary>
        public static List<GlossaryEntry> Filter(string query, GlossaryCategory category = GlossaryCategory.All)
        {
            return Filter(category == GlossaryCategory.All ? (GlossaryCategory?)null : category, query);
        }

        public static bool MatchesQuery(GlossaryEntry entry, string query)
        {
            if (entry == null) return false;
            if (string.IsNullOrWhiteSpace(query)) return true;

            string q = query.Trim();
            if (ContainsIgnoreCase(entry.Title, q)) return true;
            if (ContainsIgnoreCase(entry.Summary, q)) return true;

            if (entry.HowItWorks != null)
            {
                for (int i = 0; i < entry.HowItWorks.Length; i++)
                {
                    if (ContainsIgnoreCase(entry.HowItWorks[i], q))
                        return true;
                }
            }

            return false;
        }

        private static bool ContainsIgnoreCase(string source, string needle)
        {
            return !string.IsNullOrEmpty(source) &&
                   source.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static List<GlossaryEntry> BuildAllEntries()
        {
            var list = new List<GlossaryEntry>(84);
            AddCoreTermEntries(list);
            AddWorldEntries(list);
            AddWarfareEntries(list);
            AddIntelAndRogueEntries(list);
            AddEconomyEntries(list);
            AddDynastyEntries(list);
            AddPoliticsAndCaptivityEntries(list);
            AddUniversityAndLegacyEntries(list);
            return list;
        }

        private static Dictionary<string, GlossaryEntry> BuildIndex(List<GlossaryEntry> entries)
        {
            var map = new Dictionary<string, GlossaryEntry>(entries.Count, StringComparer.Ordinal);
            for (int i = 0; i < entries.Count; i++)
            {
                GlossaryEntry e = entries[i];
                if (e != null && !string.IsNullOrEmpty(e.Id) && !map.ContainsKey(e.Id))
                    map[e.Id] = e;
            }
            return map;
        }
    }
}
