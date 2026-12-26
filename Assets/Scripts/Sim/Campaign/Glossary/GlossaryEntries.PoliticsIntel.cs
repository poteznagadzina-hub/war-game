using System.Collections.Generic;

namespace WarGame.Campaign
{
    public static partial class GlossaryCatalog
    {
        private static void AddIntelAndRogueEntries(List<GlossaryEntry> list)
        {
            list.Add(new GlossaryEntry(
                "frontier-rogues",
                "Frontier Rogues & Hideouts",
                GlossaryCategory.IntelAndRogues,
                "Road Bandits, War Deserters, and Smugglers prowl Congia's frontier highways — hunting them yields gold, supplies, and cargo.",
                new[]
                {
                    "Strict global caps: 8 Road Bandits, 6 War Deserters, 5 Smugglers, 16 active bands total, and 6 hidden wilderness Hideouts.",
                    "Auto-despawn timers: Bandits 125 days, Deserters 100 days, Smugglers 75 days, Hideouts 200 days. AI warhosts ignore rogue bands.",
                    "Bandits drain nearby fief prosperity by -0.22/day and Hideouts by -0.30/day within radius 5.0 (soft floor 12), and ambush land caravans within radius 4.5.",
                    "Rogue battles cap regiment XP strictly at Regular rank (259 XP) — they cannot train Seasoned, Veteran, or Guard troops."
                },
                new[]
                {
                    "Clear Hideouts near your prosperous market towns quickly — leaving one active erodes months of economic growth.",
                    "Use early bandit sweeps to train fresh Recruit squads safely up to Regular rank and pocket free supplies."
                },
                new[] { "war-deserters", "smugglers-contraband", "veteran-regiments" },
                GlossaryFeatureFlag.FrontierRogues));

            list.Add(new GlossaryEntry(
                "war-deserters",
                "War Deserters & Press-Ganging",
                GlossaryCategory.IntelAndRogues,
                "Starving armies shed desperate War Deserters whom you can defeat and either scatter for loot or press-gang into your own ranks.",
                new[]
                {
                    "Starving armies are checked every 5 days for potential War Deserter spawns (global cap 6 bands).",
                    "Defeating a Deserter band unlocks an optional Press-Gang / Hire Survivors offer reflecting surviving enemy strength.",
                    "Deserter bands self-despawn after 100 days if left undisturbed."
                },
                new[]
                {
                    "Follow behind exhausted enemy armies after long winter sieges — cheap deserter cohorts plug front-line losses fast.",
                    "Watch your own supply train closely so your battered squads do not break off and turn into deserters."
                },
                new[] { "frontier-rogues", "supply-and-starvation", "veteran-regiments" },
                GlossaryFeatureFlag.FrontierRogues));

            list.Add(new GlossaryEntry(
                "smugglers-contraband",
                "Smugglers & Contraband",
                GlossaryCategory.IntelAndRogues,
                "High border tariffs and embargoes breed Luxury Smugglers; intercepting them presents three starkly different choices.",
                new[]
                {
                    "Smugglers spawn around border zones where tariffs reach 25% or higher, or where an active embargo stands (cap 5 bands, 75-day despawn).",
                    "Intercept options: Attack & Loot (seized cargo is flagged Contraband), Arrest & Hand Over (pays territory bounty, relation, and renown), or Take Bribe (quick cash with scandal discovery risk).",
                    "If a bribe scandal triggers, you suffer relation and renown penalties with the border realm."
                },
                new[]
                {
                    "Arresting smugglers is the safest route when courting favor with a neighboring lord or king.",
                    "Lower border tariffs below 25% after wartime if you want smuggling pressure to dry up along your trade corridors."
                },
                new[] { "frontier-rogues", "trade-pacts-embargoes", "warehouses-and-cargo" },
                GlossaryFeatureFlag.FrontierRogues));

            list.Add(new GlossaryEntry(
                "fog-of-war",
                "Campaign Fog & Hard Shroud",
                GlossaryCategory.IntelAndRogues,
                "Unseen parts of Congia sit behind Hard Shroud or Stale reports, keeping enemy movements and fief changes hidden until scouted.",
                new[]
                {
                    "Three visibility tiers: Hard Shroud (unknown), Stale (last reported snapshot), and Live (real-time sight).",
                    "Live vision radiates 6.5 world units from own/allied fiefs and 8.0 base units from armies — expanded by up to +65% with cavalry/outriders.",
                    "Distance-delayed courier intel takes 1 to 5 campaign days (+1 day per 35.0 world units from the source)."
                },
                new[]
                {
                    "Keep a nimble cavalry screen ahead of main invasion stacks to expand sight radius across foggy frontiers.",
                    "Read a settlement's intel age label before marching — a garrison count reported days ago may have doubled."
                },
                new[] { "ghost-markers", "economic-fog", "spy-networks" },
                GlossaryFeatureFlag.FogOfWar));

            list.Add(new GlossaryEntry(
                "ghost-markers",
                "Campaign Ghost Markers",
                GlossaryCategory.IntelAndRogues,
                "Enemy warhosts that vanish back into the fog leave fading Ghost Markers recording where and when they were last sighted.",
                new[]
                {
                    "Player ghost markers persist for up to 14 campaign days before fading out completely.",
                    "AI commanders evaluate fog symmetrically and act only on fresh ghost markers aged 6 days or newer.",
                    "Enemy spies can plant convincing phantom decoy armies inside your intel stream for 8 days."
                },
                new[]
                {
                    "Treat ghost markers older than 5-6 days as historical clues rather than confirmed army positions.",
                    "Cross-check suspicious lone army sightings with an active spy network before committing your main reserve."
                },
                new[] { "fog-of-war", "spy-ops", "tactical-fog" },
                GlossaryFeatureFlag.FogOfWar));

            list.Add(new GlossaryEntry(
                "economic-fog",
                "Economic Fog & Stale Prices",
                GlossaryCategory.IntelAndRogues,
                "Prices in distant markets stay frozen as stale snapshots until refreshed by live sight, passing caravans, trade pacts, or spies.",
                new[]
                {
                    "Markets outside live vision display their last reported price table along with report age in days.",
                    "Active Trade Pacts automatically sync partner market intelligence every 3 days.",
                    "Passing caravans and embedded Spy Networks push fresh price updates without sending your army across the map."
                },
                new[]
                {
                    "Sign Trade Pacts with key distant hubs solely for fresh 3-day price visibility if you run an arbitrage empire.",
                    "Verify stale high-price arbitrage spikes before loading an expensive caravan — wars or deliveries may have shifted prices."
                },
                new[] { "fog-of-war", "dynamic-pricing", "trade-pacts-embargoes" },
                GlossaryFeatureFlag.FogOfWar));

            list.Add(new GlossaryEntry(
                "spy-networks",
                "Spy Networks & Counter-Intel",
                GlossaryCategory.IntelAndRogues,
                "Embed networks inside rival realms to pierce fog, refresh market prices, and build Strength toward covert wartime sabotage.",
                new[]
                {
                    "Maximum active networks per lord: 2 to 8 (formula: 2 + floor(Intrigue / 6)). Deploying costs 60 uncia and starts at 12 Strength.",
                    "Intel thresholds: Border Intel at 25 Strength, Inland Intel at 55 Strength, and Movement/Orders tracking at 80 Strength.",
                    "Daily counter-intel discovery odds by posture: Passive 0.7%, Vigilant 2.0%, Purge 4.5% (modified by target Intrigue and exposure, clamped 0.2%-25%).",
                    "Caught networks lose 15 to 50 Strength immediately."
                },
                new[]
                {
                    "Raise your realm's counter-intel posture to Vigilant or Purge during high-stakes wars or active succession crises.",
                    "Let new networks climb past 55 Strength before burning points on operations so inland sight stays uninterrupted."
                },
                new[] { "spy-ops", "fog-of-war", "intrigue-plots" },
                GlossaryFeatureFlag.SpyNetworks));

            list.Add(new GlossaryEntry(
                "spy-ops",
                "Active Spy Operations",
                GlossaryCategory.IntelAndRogues,
                "Spend built-up network Strength on four decisive operations that expose enemy orders, breach walls, boost plots, or plant decoys.",
                new[]
                {
                    "Reveal Army Orders (min 25 Strength, costs 20): uncovers a target army's destination and orders for 7 days.",
                    "Bribe Siege Gates (min 25 Strength, costs 30): cuts walls -22%, adds +24% siege progress, and applies 1.45x daily siege speed for 10 days.",
                    "Boost Intrigue Plot (min 25 Strength, costs 25): adds +20% progress and +18% success chance to an active plot in that kingdom.",
                    "Feed False Intel (min 55 Strength, costs 30): injects a phantom warhost decoy inside the rival's intel map for 8 days."
                },
                new[]
                {
                    "Time Bribe Siege Gates right after surrounding a heavily fortified capital — shaving off 22% walls saves weeks of starvation.",
                    "Drop a Feed False Intel decoy on an opposite border right before your real invasion crosses the river."
                },
                new[] { "spy-networks", "sieges", "intrigue-plots" },
                GlossaryFeatureFlag.SpyNetworks));
        }

        private static void AddPoliticsAndCaptivityEntries(List<GlossaryEntry> list)
        {
            list.Add(new GlossaryEntry(
                "captivity-and-ransoms",
                "Capture, Custody & Ransoms",
                GlossaryCategory.PoliticsAndCaptivity,
                "Defeated nobles and besieged residents can be taken prisoner — choose between humane Honorable Custody, harsh Dungeons, or ransom.",
                new[]
                {
                    "Base prisoner capacity is 5 cells (truce hostage wards do not consume standard cell slots). Siege capture chance for residents is 45% (encirclement radius 10).",
                    "Honorable Custody costs 4 uncia/day upkeep and restores +2.0 HP/day; Dungeons are free but drain -2.0 HP/day (death spawns a Blood Feud).",
                    "Escape attempts follow a 14-day cooldown. Captives count toward warscore: +25 for a Ruler, +10 for an Heir (capped 35 per side).",
                    "Supports ransom counter-offers and structured Debt IOUs when the paying family lacks immediate coin."
                },
                new[]
                {
                    "Keep Rulers and Heirs in Honorable Custody — their massive warscore leverage and hefty ransom far outweigh 4 uncia/day.",
                    "Check a rival's treasury before pricing ransom demands; accepting a Debt IOU captures steady future payouts."
                },
                new[] { "hostages-and-truces", "regency", "warscore-and-peace" }));

            list.Add(new GlossaryEntry(
                "hostages-and-truces",
                "Hostage Wards & Truce-Breaking",
                GlossaryCategory.PoliticsAndCaptivity,
                "Peace treaties can place noble wards in Honorable Custody to guarantee truces — breaking that peace carries brutal penalties.",
                new[]
                {
                    "Truce-guarantee hostage wards add +12 warscore leverage in peace negotiations and automatically release when the truce expires.",
                    "Hostage wards stay in Honorable Custody and never count against the captor's base 5-cell limit.",
                    "Declaring war while a hostage is held risks a 75% chance of execution, plus -25 Renown and -20 Influence."
                },
                new[]
                {
                    "Demand a hostage ward from aggressive neighbors you need locked into peace while you rebuild.",
                    "Never break a truce lightly while a beloved heir sits in rival custody — wait for the treaty day to tick out."
                },
                new[] { "captivity-and-ransoms", "warscore-and-peace", "secrets-and-feuds" }));

            list.Add(new GlossaryEntry(
                "regency",
                "Regency Restrictions",
                GlossaryCategory.PoliticsAndCaptivity,
                "When a ruler is imprisoned or a child under 16 inherits the throne, a Regency governs the realm under strict wartime limits.",
                new[]
                {
                    "Imprisoned rulers cannot march or lead armies personally until ransomed, freed, or rescued via intrigue plot.",
                    "Child heirs under age 16 enter Minority Regency led by an adult parent, spouse, or sibling until turning 16.",
                    "When house treasury runway drops below 30 days under Regency, non-essential Honorable Custody and private university upkeeps pause automatically."
                },
                new[]
                {
                    "Protect your ruler's flank in decisive battles — capture instantly benches your commander skills and triggers Regency.",
                    "Keep a trusted Spy Network or loyal spymaster ready to fire a Rescue Prisoner plot if ransom talks stall."
                },
                new[] { "captivity-and-ransoms", "lifecycle-and-succession", "intrigue-plots" }));

            list.Add(new GlossaryEntry(
                "kingdom-factions",
                "Kingdom Factions",
                GlossaryCategory.PoliticsAndCaptivity,
                "Inside every kingdom, lords coalesce into five political factions that push policy, trade, independence, or rival claimants.",
                new[]
                {
                    "The 5 faction types are War Party, Merchant Guild, Reformist League, Independence League, and Claimant Faction.",
                    "Faction activity and loyalty are visible on the Politics View (F2) under Loyalty & Factions.",
                    "Unpopular taxes, debased coinage, lost wars, or Radical university research drive unhappy lords straight into hostile factions."
                },
                new[]
                {
                    "Keep an eye on Independence Leagues and Claimant Factions when loyalty slips — quell unrest early with gifts, festivals, or favorable grants.",
                    "Align with a strong faction during council votes to push major laws through against stubborn opposition."
                },
                new[] { "council-motions", "government-types", "research-grants" }));

            list.Add(new GlossaryEntry(
                "council-motions",
                "Council Motions & Influence Costs",
                GlossaryCategory.PoliticsAndCaptivity,
                "Major realm decrees pass through timed Council Motions funded by personal Influence and decided by your government's voting rules.",
                new[]
                {
                    "Voting duration: Fief Grant motions run 10 days; standard Council Motions run 7 days.",
                    "Influence costs: Political Law Reform 40, Declare War / Propose Peace 30, Tax Law / Embargo / Recruitment Pact / Trade Pact 25.",
                    "Who carries the vote depends on government type: Influence in Feudal Monarchies, Imperial Merit in Bureaucracies, gold bids in Merchant Republics, or Renown in Kurultais."
                },
                new[]
                {
                    "Save at least 30-40 Influence before big shifts so you can propose peace or war the moment an opening appears.",
                    "Host a Court Ball or lobby rival houses before initiating expensive Political Law Reform votes."
                },
                new[] { "government-types", "kingdom-factions", "trade-pacts-embargoes" }));

            list.Add(new GlossaryEntry(
                "trade-pacts-embargoes",
                "Trade Pacts, Tariffs & Embargoes",
                GlossaryCategory.PoliticsAndCaptivity,
                "Kingdoms regulate cross-border commerce using custom tariffs (0%-100%), zero-tariff Trade Pacts, Recruitment Pacts, and full Embargoes.",
                new[]
                {
                    "Trade Pacts lock tariffs at 0% between two kingdoms and sync partner market intel every 3 days (unavailable while at war).",
                    "Custom tariffs range from 0% to 100%; setting 25% or higher encourages Luxury Smugglers to spawn along shared borders.",
                    "Embargoes enforce 100% tariffs and cancel existing Trade and Recruitment Pacts; embargoes cannot be lifted while kingdoms remain at war.",
                    "Recruitment Pacts let allied houses recruit signature foreign troop specialties — blocked during active embargoes."
                },
                new[]
                {
                    "Use Trade Pacts with Merchant Republics to profit from their extra trade stability and zero-tariff corridors.",
                    "Impose targeted Embargoes on hostile rivals to choke their market supply — just expect smuggler traffic to spike."
                },
                new[] { "economic-fog", "smugglers-contraband", "nation-specialties" }));
        }
    }
}
