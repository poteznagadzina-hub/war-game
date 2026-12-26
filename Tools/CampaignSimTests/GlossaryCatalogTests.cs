using System;
using System.Collections.Generic;
using WarGame.Campaign;

namespace CampaignSimTests
{
    public static class GlossaryCatalogTests
    {
        public static void Register(Action<string, Action> run, Func<CongiaWorldBlueprint> getWorld)
        {
            run("Glossary_AllCategoriesPopulatedAndUniqueIds", TestCategoriesAndUniqueIds);
            run("Glossary_ContentQualityAndNoPlaceholders", TestContentQualityAndSchema);
            run("Glossary_CrossLinkIntegrityAndNoSelfLinks", TestCrossLinkIntegrity);
            run("Glossary_SearchAndCategoryFilterCaseInsensitive", TestSearchAndCategoryFilter);
            run("Glossary_FeatureFlagDisabledBadgeResolution", () => TestFeatureFlagResolution(getWorld()));
        }

        private static void TestCategoriesAndUniqueIds()
        {
            IReadOnlyList<GlossaryEntry> all = GlossaryCatalog.All;
            TestAssert.True(all.Count >= 50, $"Expected rich Codex (>=50 entries), got {all.Count}");

            var seenIds = new HashSet<string>(StringComparer.Ordinal);
            var countsByCategory = new Dictionary<GlossaryCategory, int>();

            foreach (GlossaryCategory cat in GlossaryCatalog.Categories)
                countsByCategory[cat] = 0;

            for (int i = 0; i < all.Count; i++)
            {
                GlossaryEntry e = all[i];
                TestAssert.NotNull(e, $"Null entry at index {i}");
                TestAssert.True(!string.IsNullOrWhiteSpace(e.Id), $"Empty Id at index {i}");
                TestAssert.True(seenIds.Add(e.Id), $"Duplicate GlossaryEntry Id: '{e.Id}'");
                TestAssert.True(countsByCategory.ContainsKey(e.Category), $"Unlisted category on '{e.Id}': {e.Category}");
                countsByCategory[e.Category]++;
            }

            foreach (GlossaryCategory cat in GlossaryCatalog.Categories)
            {
                TestAssert.True(countsByCategory[cat] >= 5,
                    $"Category '{GlossaryCatalog.GetCategoryLabel(cat)}' has only {countsByCategory[cat]} entries (expected >=5)");
            }
        }

        private static void TestContentQualityAndSchema()
        {
            string[] forbidden = { "TODO", "TBD", "FIXME", "LOREM IPSUM", "PLACEHOLDER", "XXX" };

            IReadOnlyList<GlossaryEntry> all = GlossaryCatalog.All;
            for (int i = 0; i < all.Count; i++)
            {
                GlossaryEntry e = all[i];
                TestAssert.True(!string.IsNullOrWhiteSpace(e.Title), $"Missing Title on '{e.Id}'");
                TestAssert.True(!string.IsNullOrWhiteSpace(e.Summary), $"Missing Summary on '{e.Id}'");
                TestAssert.True(e.HowItWorks != null && e.HowItWorks.Length >= 3 && e.HowItWorks.Length <= 6,
                    $"Entry '{e.Id}' should have 3-6 HowItWorks bullets, got {e.HowItWorks?.Length ?? 0}");
                TestAssert.True(e.Tips != null && e.Tips.Length >= 1 && e.Tips.Length <= 2,
                    $"Entry '{e.Id}' should have 1-2 Tips, got {e.Tips?.Length ?? 0}");

                CheckNoForbidden(e.Id, "Title", e.Title, forbidden);
                CheckNoForbidden(e.Id, "Summary", e.Summary, forbidden);

                for (int b = 0; b < e.HowItWorks.Length; b++)
                {
                    TestAssert.True(!string.IsNullOrWhiteSpace(e.HowItWorks[b]),
                        $"Empty HowItWorks[{b}] on '{e.Id}'");
                    CheckNoForbidden(e.Id, $"HowItWorks[{b}]", e.HowItWorks[b], forbidden);
                }

                for (int t = 0; t < e.Tips.Length; t++)
                {
                    TestAssert.True(!string.IsNullOrWhiteSpace(e.Tips[t]),
                        $"Empty Tips[{t}] on '{e.Id}'");
                    CheckNoForbidden(e.Id, $"Tips[{t}]", e.Tips[t], forbidden);
                }
            }
        }

        private static void CheckNoForbidden(string id, string field, string text, string[] forbidden)
        {
            for (int i = 0; i < forbidden.Length; i++)
            {
                TestAssert.True(
                    text.IndexOf(forbidden[i], StringComparison.OrdinalIgnoreCase) < 0,
                    $"Forbidden placeholder '{forbidden[i]}' found in '{id}'.{field}");
            }
        }

        private static void TestCrossLinkIntegrity()
        {
            IReadOnlyList<GlossaryEntry> all = GlossaryCatalog.All;
            for (int i = 0; i < all.Count; i++)
            {
                GlossaryEntry e = all[i];
                TestAssert.True(e.RelatedIds != null && e.RelatedIds.Length >= 2 && e.RelatedIds.Length <= 4,
                    $"Entry '{e.Id}' should have 2-4 RelatedIds, got {e.RelatedIds?.Length ?? 0}");

                var uniqueLinks = new HashSet<string>(StringComparer.Ordinal);
                for (int r = 0; r < e.RelatedIds.Length; r++)
                {
                    string targetId = e.RelatedIds[r];
                    TestAssert.True(!string.IsNullOrWhiteSpace(targetId),
                        $"Empty RelatedId on '{e.Id}'");
                    TestAssert.True(!string.Equals(targetId, e.Id, StringComparison.Ordinal),
                        $"Self-link detected on '{e.Id}'");
                    TestAssert.True(uniqueLinks.Add(targetId),
                        $"Duplicate RelatedId '{targetId}' on '{e.Id}'");
                    TestAssert.NotNull(GlossaryCatalog.GetById(targetId),
                        $"Dead RelatedId '{targetId}' on '{e.Id}'");
                }
            }
        }

        private static void TestSearchAndCategoryFilter()
        {
            // Case-insensitive title match
            List<GlossaryEntry> courierHits = GlossaryCatalog.Filter(null, "cOuRiEr");
            TestAssert.True(courierHits.Exists(e => e.Id == "courier-delay"),
                "Case-insensitive title search 'cOuRiEr' should match courier-delay");

            // Case-insensitive Summary/HowItWorks body match (numeric/rule constant)
            List<GlossaryEntry> dilutionHits = GlossaryCatalog.Filter(GlossaryCategory.Warfare, "850 xp");
            TestAssert.True(dilutionHits.Exists(e => e.Id == "veteran-regiments"),
                "Body search '850 xp' in Warfare should match veteran-regiments");

            // Category scoping excludes matches from other categories
            List<GlossaryEntry> wrongCat = GlossaryCatalog.Filter(GlossaryCategory.Economy, "850 xp");
            TestAssert.Equal(0, wrongCat.Count,
                "Search '850 xp' scoped to Economy should return 0 entries");

            // Category filter alone returns only matching category
            List<GlossaryEntry> dynastyAll = GlossaryCatalog.Filter(GlossaryCategory.DynastyAndCourt, "");
            TestAssert.True(dynastyAll.Count >= 5, "DynastyAndCourt filter should return >=5 entries");
            for (int i = 0; i < dynastyAll.Count; i++)
            {
                TestAssert.Equal(GlossaryCategory.DynastyAndCourt, dynastyAll[i].Category,
                    $"Entry '{dynastyAll[i].Id}' leaked into DynastyAndCourt filter");
            }

            // Missing query returns empty list
            List<GlossaryEntry> none = GlossaryCatalog.Filter(null, "zzzz-nonexistent-mechanic-9999");
            TestAssert.Equal(0, none.Count, "Nonsense query should return 0 entries");
        }

        private static void TestFeatureFlagResolution(CongiaWorldBlueprint world)
        {
            int startFief = CampaignWorldInitializer.SuggestStartingFief(world, 1);
            CampaignState state = CampaignWorldInitializer.CreateNewCampaign(world, 1, startFief, "Test Chronicler", "House Codex", "#C89D3C", 1234);
            TestAssert.True(!GlossaryCatalog.IsFeatureFlagDisabled(state, GlossaryFeatureFlag.None),
                "None flag must never report disabled");
            TestAssert.True(!GlossaryCatalog.IsFeatureFlagDisabled(state, GlossaryFeatureFlag.FrontierRogues),
                "FrontierRogues defaults to enabled");

            CampaignFeatureFlags flags = CampaignFeatureFlagsRegistry.Get(state);
            flags.enableFrontierRogues = false;
            flags.enableSpyNetworks = false;
            flags.enableUniversities = false;
            flags.enableTournaments = false;
            flags.enableFogOfWar = false;

            TestAssert.True(GlossaryCatalog.IsFeatureFlagDisabled(state, GlossaryFeatureFlag.FrontierRogues),
                "FrontierRogues disabled check");
            TestAssert.True(GlossaryCatalog.IsFeatureFlagDisabled(state, GlossaryFeatureFlag.SpyNetworks),
                "SpyNetworks disabled check");
            TestAssert.True(GlossaryCatalog.IsFeatureFlagDisabled(state, GlossaryFeatureFlag.Universities),
                "Universities disabled check");
            TestAssert.True(GlossaryCatalog.IsFeatureFlagDisabled(state, GlossaryFeatureFlag.Tournaments),
                "Tournaments disabled check");
            TestAssert.True(GlossaryCatalog.IsFeatureFlagDisabled(state, GlossaryFeatureFlag.FogOfWar),
                "FogOfWar disabled check");

            TestAssert.True(!GlossaryCatalog.IsFeatureFlagDisabled(null, GlossaryFeatureFlag.FogOfWar),
                "Null state must safely return false");
        }
    }
}
