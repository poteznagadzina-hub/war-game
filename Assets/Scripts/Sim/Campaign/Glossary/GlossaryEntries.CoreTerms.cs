using System.Collections.Generic;

namespace WarGame.Campaign
{
    public static partial class GlossaryCatalog
    {
        private static void AddCoreTermEntries(List<GlossaryEntry> list)
        {
            list.Add(new GlossaryEntry(
                "term-uncia",
                "Uncia",
                GlossaryCategory.Economy,
                "The standard silver-weight currency of Congia used to pay taxes, army upkeep, bribes, ransoms, and trade goods.",
                new[]
                {
                    "All 69 regional markets quote the 71 trade goods directly in Uncia.",
                    "Kingdom treasuries collect taxes, tariffs, and minting output in Uncia, while lord wealth pays wages, buildings, and bribes.",
                    "Supply purchases cost a base 1.5 Uncia per unit (-10% with a local Granary)."
                },
                new[] { "Compare market prices in Uncia across regions before committing cargo or caravan capital." },
                new[] { "uncia-and-markets", "dynamic-pricing" }));

            list.Add(new GlossaryEntry(
                "term-hard-shroud",
                "Hard Shroud",
                GlossaryCategory.IntelAndRogues,
                "Fog-of-war state covering distant foreign provinces outside your realm and spy reach. Shrouded armies, sieges, and hideouts remain hidden.",
                new[]
                {
                    "Campaign provinces sit in one of three visibility states: Hard Shroud, Stale, or Live.",
                    "Live vision covers 6.5 world units around own/allied fiefs and 8.0 base units around armies (+65% max from cavalry).",
                    "Intel from distant sightings arrives via courier delay taking 1-5 campaign days."
                },
                new[] { "Screen frontiers with cavalry or embed spy networks to lift Hard Shroud before invading." },
                new[] { "fog-of-war", "spy-networks" },
                GlossaryFeatureFlag.FogOfWar));

            list.Add(new GlossaryEntry(
                "term-ghost-markers",
                "Ghost Markers",
                GlossaryCategory.IntelAndRogues,
                "Faded last-known army markers left behind when an enemy warhost leaves sight or a courier report arrives late.",
                new[]
                {
                    "Campaign Ghost Markers remain visible for up to 14 days (AI commanders act only on fresh ghosts aged <=6 days).",
                    "Tactical battle Ghost Markers display seconds elapsed since an enemy squad slipped out of line of sight.",
                    "Spy networks can plant phantom decoy markers inside rival intel for 8 days."
                },
                new[] { "Treat older Ghost Markers as approximate leads rather than guaranteed positions." },
                new[] { "ghost-markers", "tactical-fog" },
                GlossaryFeatureFlag.FogOfWar));

            list.Add(new GlossaryEntry(
                "term-courier-delay",
                "Courier Delay",
                GlossaryCategory.IntelAndRogues,
                "Distance-based lag between an event occurring and your court learning of it. Both tactical field orders and campaign spy dispatches travel by rider.",
                new[]
                {
                    "Campaign courier intel reports take 1 to 5 days (+1 extra day per 35.0 world units of distance).",
                    "Tactical mounted couriers ride physically at 11.5 world units/s (Road 1.30x, Bridge 1.25x, Forest/Ford 0.65x, River 0.20x).",
                    "Enemy squads can intercept tactical couriers within their radius + 1.4 units."
                },
                new[] { "Keep commanders closer to active wings and guard rear approaches against enemy rider-hunters." },
                new[] { "courier-delay", "fog-of-war" }));

            list.Add(new GlossaryEntry(
                "term-battle-honors",
                "Battle Honors",
                GlossaryCategory.Warfare,
                "Permanent citations inscribed on a surviving regiment after notable victories, unlocking Veterancy ranks and specialized traits.",
                new[]
                {
                    "Regiments can hold up to 3 permanent combat traits earned alongside Battle Honors.",
                    "Available traits: Siege Breakers, River Rats, Highland Stalwarts, Steadfast, Shock Troopers, and Flank Guard.",
                    "Honors persist as long as at least a 10% cadre survives battle; wiped banners enter the Fallen Memorial."
                },
                new[] { "Protect honored regiments from dipping below 10% strength so their legacy survives." },
                new[] { "battle-honors", "veteran-regiments", "fallen-memorial" }));

            list.Add(new GlossaryEntry(
                "term-regency",
                "Regency",
                GlossaryCategory.DynastyAndCourt,
                "Emergency rule assumed by your House Council while your lord is imprisoned or incapable, restricting field commands until freed.",
                new[]
                {
                    "Imprisoned lords cannot march or lead armies personally until released, ransomed, or rescued.",
                    "Heirs inheriting under age 16 enter Minority Regency guided by an adult parent, spouse, or sibling.",
                    "When treasury runway drops below 30 days during Regency, non-essential Honorable Custody and private university upkeeps pause."
                },
                new[] { "Keep your lord safe from encirclement and maintain a spy network for emergency Rescue Prisoner plots." },
                new[] { "regency", "captivity-and-ransoms" }));

            list.Add(new GlossaryEntry(
                "term-honorable-custody",
                "Honorable Custody",
                GlossaryCategory.DynastyAndCourt,
                "Upgraded captivity costing 4 uncia/day that restores prisoner health (+2/day) and preserves diplomatic standing compared to the dungeon.",
                new[]
                {
                    "Costs 4 Uncia per day and restores +2.0 HP/day, versus free Dungeons that drain -2.0 HP/day.",
                    "Truce-guarantee hostage wards are held in Honorable Custody and never consume base 5-cell capacity.",
                    "Dungeon deaths risk sparking permanent Blood Feuds between noble houses."
                },
                new[] { "Always place captured Rulers and Heirs in Honorable Custody to protect high ransom and warscore leverage." },
                new[] { "captivity-and-ransoms", "hostages-and-truces" }));

            list.Add(new GlossaryEntry(
                "term-debased-coin",
                "Debased Coin",
                GlossaryCategory.Economy,
                "Minting currency with less silver raises quick treasury cash but drives inflation, market price spikes, and unrest across the realm.",
                new[]
                {
                    "Debased coinage multiplies minting revenue by 1.85x while raising target inflation to +9% (plus extra minting and war drag).",
                    "Debasement steadily erodes kingdom credit rating and raises monthly loyalty unrest alongside heavy sales (>22%) or poll (>18%) taxes.",
                    "Money supply index drifts between 0.75x and 2.50x."
                },
                new[] { "Reserve Debased Coin for short wartime emergencies, then return to Sound Coin to rebuild credit." },
                new[] { "coin-policy-inflation", "loans-and-defaults" }));

            list.Add(new GlossaryEntry(
                "term-contraband",
                "Contraband",
                GlossaryCategory.Economy,
                "Illicit luxury cargo seized from smugglers. Gifting contraband grants reduced courtship gains and risks scandal if discovered.",
                new[]
                {
                    "Smugglers spawn along borders where tariffs reach 25%+ or active embargoes stand (cap 5 bands, 75-day despawn).",
                    "Choosing Attack & Loot transfers seized smuggler cargo into army space flagged as Contraband.",
                    "Arresting smugglers instead grants a clean bounty, relation gain, and renown."
                },
                new[] { "Hand smugglers over to local authorities whenever you want safe reputation instead of illicit cargo." },
                new[] { "smugglers-contraband", "warehouses-and-cargo" },
                GlossaryFeatureFlag.FrontierRogues));

            list.Add(new GlossaryEntry(
                "term-pass-of-arms",
                "Pass-of-Arms",
                GlossaryCategory.Warfare,
                "A formal tournament joust bout where stance and effort choices trade victory odds against injury risk, renown, and courtship appeal.",
                new[]
                {
                    "Tournaments open for 48 days with 8-competitor brackets for nobles aged 14+.",
                    "Timing needle moves at 1.00x default speed (1.45x in Nomadic Clan Meritocracy tournaments); Momentum caps at 3.",
                    "Feudal Joust victories multiply courtship impression gains by 1.50x."
                },
                new[] { "Build Momentum safely on early passes before spending high effort in final rounds." },
                new[] { "tournaments", "active-courtship" },
                GlossaryFeatureFlag.Tournaments));

            list.Add(new GlossaryEntry(
                "term-spy-strength",
                "Spy Strength",
                GlossaryCategory.IntelAndRogues,
                "Infiltration rating (0-100) in a rival kingdom. Unlocks border intel at 25+, inland/all-market intel at 55+, and army movements at 80+.",
                new[]
                {
                    "Deploying a network costs 60 Uncia and begins at 12 Strength (lord cap 2-8 networks based on Intrigue).",
                    "Strength powers active operations: Reveal Orders (20), Boost Plot (25), Bribe Siege Gates (30), and Feed False Intel (30, requires 55+).",
                    "Counter-intel discovery burns 15-50 Strength immediately."
                },
                new[] { "Keep Strength comfortably above 55 before firing ops if you rely on steady inland market updates." },
                new[] { "spy-networks", "spy-ops" },
                GlossaryFeatureFlag.SpyNetworks));

            list.Add(new GlossaryEntry(
                "term-breakthroughs",
                "Breakthroughs",
                GlossaryCategory.DynastyAndCourt,
                "Rare high-tier discoveries from funded university research grants that confer permanent realm-wide military, economic, or legal bonuses.",
                new[]
                {
                    "Completed Breakthroughs award 60 + (18 x tier) university XP and 30 + (8 x tier) Renown.",
                    "All Breakthroughs and Tier 3+ grants are archived permanently as Great Works.",
                    "Each university can fund up to 2 concurrent grants across Cautious, Standard, Ambitious, and Radical risk tiers."
                },
                new[] { "Raise endowment and seat high-skill Deans to push proposal quality past breakthrough thresholds." },
                new[] { "research-grants", "great-works" },
                GlossaryFeatureFlag.Universities));

            list.Add(new GlossaryEntry(
                "term-great-works",
                "Great Works",
                GlossaryCategory.DynastyAndCourt,
                "Monumental scholarly achievements unlocked at prestigious universities, elevating quality ceilings and leaving a lasting legacy.",
                new[]
                {
                    "Produced both by Tier 3+ / Breakthrough university grants and by adult nobles aged 16+ pursuing careers (every ~180 days).",
                    "Archived permanently across generations to bolster house prestige and scholarly ceilings.",
                    "Manor Library upgrades reinforce Great Work quality alongside university prestige."
                },
                new[] { "Keep talented younger nobles active in careers after 16 to steadily build your Great Works archive." },
                new[] { "great-works", "research-grants" }));

            list.Add(new GlossaryEntry(
                "term-steward-ai",
                "Steward AI",
                GlossaryCategory.Economy,
                "Automated fief governor running every 10 days to invest surplus gold reserves into buildings and prosperity while protecting your treasury.",
                new[]
                {
                    "Runs automatically every 10 campaign days on non-occupied, unbesieged player fiefs with auto-management enabled.",
                    "Chooses priority buildings matching lord personality and water access while respecting a minimum gold reserve.",
                    "Triggers an emergency Civic Festival (160 Uncia) whenever loyalty drops below 45 and gold allows."
                },
                new[] { "Enable Steward AI on safe interior towns so you can focus manual planning on frontline castles." },
                new[] { "steward-ai", "fief-buildings" }));

            list.Add(new GlossaryEntry(
                "term-economic-fog",
                "Economic Fog",
                GlossaryCategory.IntelAndRogues,
                "Foreign market prices freeze at your last caravan, trade pact, or spy report. Check report age before planning arbitrage trades.",
                new[]
                {
                    "Distant markets retain stale price snapshots until refreshed by live vision, passing caravans, trade pacts, or spies.",
                    "Active Trade Pacts automatically sync partner market intelligence every 3 campaign days.",
                    "Markets blockaded during war can spike to 1.28x price surges unseen under stale intel."
                },
                new[] { "Sign Trade Pacts with key distant hubs to keep high-value arbitrage routes fresh every 3 days." },
                new[] { "economic-fog", "dynamic-pricing" },
                GlossaryFeatureFlag.FogOfWar));

            list.Add(new GlossaryEntry(
                "term-warscore",
                "Warscore",
                GlossaryCategory.Warfare,
                "Balance of victory in a formal war earned from battles, occupied fiefs, and captured nobles (ruler +25, heir +10, capped at 35 from captives).",
                new[]
                {
                    "Ranges from -100 to +100: field battle wins grant +/-6 (clamped +/-40 total from battles).",
                    "Occupied settlements contribute warscore scaled by tier and prosperity (0.75x to 1.25x).",
                    "High-value captives add +25 for a Ruler and +10 for an Heir (cap 35 per side); hostage treaty clauses add +12 leverage."
                },
                new[] { "Capturing the enemy ruler often unlocks decisive peace terms faster than lengthy multi-castle sieges." },
                new[] { "warscore-and-peace", "captivity-and-ransoms" }));
        }
    }
}
