using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    /// <summary>
    /// Pure-Sim searchable catalog of core WarGame / Congia terms for the '?' Glossary modal.
    /// </summary>
    public static class GlossaryCatalog
    {
        private static readonly GlossaryEntry[] Entries =
        {
            new GlossaryEntry(
                "uncia",
                "Uncia",
                GlossaryCategory.Economy,
                "The standard silver-weight currency of Congia used to pay taxes, army upkeep, bribes, ransoms, and trade goods."),
            new GlossaryEntry(
                "hard_shroud",
                "Hard Shroud",
                GlossaryCategory.Intel,
                "Fog-of-war state covering distant foreign provinces outside your realm and spy reach. Shrouded armies, sieges, and hideouts remain hidden."),
            new GlossaryEntry(
                "ghost_markers",
                "Ghost Markers",
                GlossaryCategory.Intel,
                "Faded last-known army markers left behind when an enemy warhost leaves sight or a courier report arrives late."),
            new GlossaryEntry(
                "courier_delay",
                "Courier Delay",
                GlossaryCategory.Intel,
                "Distance-based lag between an event occurring and your court learning of it. Both tactical field orders and campaign spy dispatches travel by rider."),
            new GlossaryEntry(
                "battle_honors",
                "Battle Honors",
                GlossaryCategory.Warfare,
                "Permanent citations inscribed on a surviving regiment after notable victories, unlocking Veterancy ranks and specialized traits."),
            new GlossaryEntry(
                "regency",
                "Regency",
                GlossaryCategory.Dynasty,
                "Emergency rule assumed by your House Council while your lord is imprisoned or incapable, restricting field commands until freed."),
            new GlossaryEntry(
                "honorable_custody",
                "Honorable Custody",
                GlossaryCategory.Dynasty,
                "Upgraded captivity costing 4 uncia/day that restores prisoner health (+2/day) and preserves diplomatic standing compared to the dungeon."),
            new GlossaryEntry(
                "debased_coin",
                "Debased Coin",
                GlossaryCategory.Economy,
                "Minting currency with less silver raises quick treasury cash but drives inflation, market price spikes, and unrest across the realm."),
            new GlossaryEntry(
                "contraband",
                "Contraband",
                GlossaryCategory.Economy,
                "Illicit luxury cargo seized from smugglers. Gifting contraband grants reduced courtship gains and risks scandal if discovered."),
            new GlossaryEntry(
                "pass_of_arms",
                "Pass-of-Arms",
                GlossaryCategory.Warfare,
                "A formal tournament joust bout where stance and effort choices trade victory odds against injury risk, renown, and courtship appeal."),
            new GlossaryEntry(
                "spy_strength",
                "Spy Strength",
                GlossaryCategory.Intel,
                "Infiltration rating (0-100) in a rival kingdom. Unlocks border intel at 25+, inland/all-market intel at 55+, and army movements at 80+."),
            new GlossaryEntry(
                "breakthroughs",
                "Breakthroughs",
                GlossaryCategory.Dynasty,
                "Rare high-tier discoveries from funded university research grants that confer permanent realm-wide military, economic, or legal bonuses."),
            new GlossaryEntry(
                "great_works",
                "Great Works",
                GlossaryCategory.Dynasty,
                "Monumental scholarly achievements unlocked at prestigious universities, elevating quality ceilings and leaving a lasting legacy."),
            new GlossaryEntry(
                "steward_ai",
                "Steward AI",
                GlossaryCategory.Economy,
                "Automated fief governor running every 10 days to invest surplus gold reserves into buildings and prosperity while protecting your treasury."),
            new GlossaryEntry(
                "economic_fog",
                "Economic Fog",
                GlossaryCategory.Intel,
                "Foreign market prices freeze at your last caravan, trade pact, or spy report. Check the 'Stale: Xd' badge before planning arbitrage trades."),
            new GlossaryEntry(
                "warscore",
                "Warscore",
                GlossaryCategory.Warfare,
                "Balance of victory in a formal war earned from battles, occupied fiefs, and captured nobles (ruler +25, heir +10, capped at 35 from captives).")
        };

        public static IReadOnlyList<GlossaryEntry> All => Entries;

        public static string GetCategoryLabel(GlossaryCategory category)
        {
            switch (category)
            {
                case GlossaryCategory.Warfare: return "Warfare";
                case GlossaryCategory.Economy: return "Economy";
                case GlossaryCategory.Dynasty: return "Dynasty";
                case GlossaryCategory.Intel: return "Intel";
                default: return "All";
            }
        }

        public static List<GlossaryEntry> Filter(string query, GlossaryCategory category = GlossaryCategory.All)
        {
            string trimmed = string.IsNullOrWhiteSpace(query) ? string.Empty : query.Trim().ToLowerInvariant();
            var results = new List<GlossaryEntry>(Entries.Length);

            for (int i = 0; i < Entries.Length; i++)
            {
                GlossaryEntry entry = Entries[i];
                if (category != GlossaryCategory.All && entry.category != category)
                    continue;

                if (trimmed.Length > 0)
                {
                    bool titleMatch = entry.title != null && entry.title.ToLowerInvariant().Contains(trimmed);
                    bool bodyMatch = entry.body != null && entry.body.ToLowerInvariant().Contains(trimmed);
                    if (!titleMatch && !bodyMatch)
                        continue;
                }

                results.Add(entry);
            }

            return results;
        }
    }
}
