using System.Collections.Generic;

namespace WarGame.Campaign
{
    public static partial class GlossaryCatalog
    {
        private static void AddWarfareEntries(List<GlossaryEntry> list)
        {
            list.Add(new GlossaryEntry(
                "courier-delay",
                "Order Courier Delay & Interception",
                GlossaryCategory.Warfare,
                "Tactical orders never teleport — mounted couriers physically ride from your commander to each squad and can be intercepted by enemies.",
                new[]
                {
                    "Base mounted courier speed is 11.5 world units per second, modified by terrain: Road 1.30x, Bridge 1.25x, Forest/Ford 0.65x, River 0.20x, and uphill cap 0.72x.",
                    "Orders take effect once the rider reaches within the target squad's radius + 1.0 unit; enemy squads intercept any rider passing within their radius + 1.4 units.",
                    "Couriers attempt safe pathing around visible enemy threats, and Ippolitanan outrider bonuses plus Stables accelerate mounted messengers."
                },
                new[]
                {
                    "Keep your commander forward enough behind the line to cut round-trip lag, without exposing them to flanking cavalry.",
                    "Push light cavalry behind enemy lines to intercept rival couriers and leave opposing regiments blind to changing orders."
                },
                new[] { "area-orders", "tactical-fog", "nation-specialties" }));

            list.Add(new GlossaryEntry(
                "area-orders",
                "Stances, Formations & Area Orders",
                GlossaryCategory.Warfare,
                "Control squads with Hold/Advance/Retreat stances, polygon area orders, and mid-battle split/merge commands.",
                new[]
                {
                    "Tactical hotkeys: 1 = Hold stance, 2 = Advance stance, 3 = Retreat stance; Space pauses or resumes live tactical time.",
                    "Search & Destroy orders push a squad into an Advance patrol polygon: Moving -> Fighting/Searching -> Returning.",
                    "Area Protection orders anchor a squad in a Hold zone: Moving -> Intercepting/Guarding any threat entering the polygon.",
                    "Squads march at a 0.60x tactical movement scale and can be split or merged dynamically during battle to plug gaps."
                },
                new[]
                {
                    "Use Area Protection on cavalry reserves behind archers so they automatically intercept flankers without constant micromanagement.",
                    "Issue simple, early waypoints so courier delay completes before enemy charges make contact."
                },
                new[] { "courier-delay", "flanking-and-charges", "morale-and-routing" }));

            list.Add(new GlossaryEntry(
                "flanking-and-charges",
                "Flanking, Rear Arcs & Cavalry Charges",
                GlossaryCategory.Warfare,
                "Hitting a squad's flank or rear — especially with a built-up charge — multiplies both health loss and shattering organization damage.",
                new[]
                {
                    "Impact arcs split at 130 degrees: side hits count as Flank and hits behind 130 degrees count as Rear.",
                    "Melee multipliers: Flank 1.45x HP / 2.0x Org; Rear 1.85x HP / 2.8x Org. Ranged fire: Flank 1.25x HP / 1.5x Org; Rear 1.5x HP / 2.0x Org.",
                    "Charge momentum builds up to 1.0 (+0.42/sec on straight runs over >=0.7x terrain) and triggers at >=0.55; against braced anti-cavalry defenders, charge impact drops to 0.55x.",
                    "Being attacked by multiple enemy squads in melee adds +1.4 flat organization damage every 0.40-second combat tick."
                },
                new[]
                {
                    "Pin enemy infantry with a sturdy front line before cycling cavalry into their flank — head-on charges into pikes waste momentum.",
                    "Rotate exposed squads early to face flanking threats; even absorbing hits on the front saves massive organization loss."
                },
                new[] { "elevation-and-terrain", "morale-and-routing", "unit-counters" }));

            list.Add(new GlossaryEntry(
                "elevation-and-terrain",
                "Elevation, Forests & River Crossings",
                GlossaryCategory.Warfare,
                "High ground grants sharper combat power and wider sight, forests shelter troops from arrows, and fords punish waders heavily.",
                new[]
                {
                    "Attacking downhill with an elevation lead above +0.18 grants a +20% combat strength bonus.",
                    "Holding a Hill expands vision range by +35% (1.35x), extending command awareness across valleys.",
                    "Forests cut incoming arrow damage by 35% (0.65x multiplier), though they slow cavalry to 0.45x movement speed.",
                    "Melee squads fighting inside Fords suffer a -25% wading penalty (cut in half by the River Rats regiment trait)."
                },
                new[]
                {
                    "Never attack uphill across an unbridged ford — the combined downhill bonus and wading penalty will shred veteran infantry.",
                    "Park archers near hill crests or edge-of-forest cover to force opponents to cross open ground under fire."
                },
                new[] { "flanking-and-charges", "tactical-fog", "battle-honors" }));

            list.Add(new GlossaryEntry(
                "unit-counters",
                "Unit Counters & Effective Strength",
                GlossaryCategory.Warfare,
                "Unit strength scales dynamically with remaining health and organization, while tactical matchups strongly favor smart arms pairing.",
                new[]
                {
                    "Effective strength scales smoothly with HP (0.30x-1.00x) and Organization (0.55x-1.00x), so fresh organized troops outfight battered mobs.",
                    "Mounted units attacking Archers in melee gain a +35% combat bonus.",
                    "Anti-cavalry weapons punish mounted charges strongly; even standard infantry gain +10% against low-momentum horsemen.",
                    "Troops fighting inside their Commander's aura benefit from bonus strength unlocked through the Commander Skill Tree."
                },
                new[]
                {
                    "Keep infantry screening your archers at all times — unguarded ranged units melt under even modest light cavalry.",
                    "Cycle tired, low-organization units out of melee to let their recovery restore combat strength."
                },
                new[] { "flanking-and-charges", "commander-skills", "morale-and-routing" }));

            list.Add(new GlossaryEntry(
                "morale-and-routing",
                "Organization, Routing & Rallying",
                GlossaryCategory.Warfare,
                "Battles are decided when lines break — once a squad's organization hits zero it routs, fleeing until it recovers enough nerve to rally.",
                new[]
                {
                    "A squad breaks and enters Routing the moment its organization drops to 0.",
                    "Routing squads drop all charge momentum and run toward safety until organization climbs back to at least 35% of maximum.",
                    "On the campaign map, field-battle winners gain +8 army morale while losers suffer -18 morale (floor 20).",
                    "Starving armies lose -6 morale each day until resupplied."
                },
                new[]
                {
                    "Focus concentrated missile fire, flank hits, and multi-unit encirclements to shatter key enemy regiments rather than chasing full health kills.",
                    "Guard a wavering wing with a veteran Steadfast regiment or commander aura before a local rout cascades."
                },
                new[] { "flanking-and-charges", "veteran-regiments", "battle-honors" }));

            list.Add(new GlossaryEntry(
                "tactical-fog",
                "Tactical Fog & Battle Ghost Markers",
                GlossaryCategory.Warfare,
                "You only see enemy formations within your units' line of sight; lost contacts leave aging ghost markers where they were last spotted.",
                new[]
                {
                    "Vision range originates from living, non-routing units and commanders; Hills boost sight by +35%.",
                    "Forests and steep high ground obstruct line of sight, letting ambushers approach unseen.",
                    "When an enemy slips out of sight, a fading ghost marker stays behind showing seconds elapsed since last contact."
                },
                new[]
                {
                    "Screen advancing infantry with fast cavalry outriders on hills to expose hidden flanks early.",
                    "Assume a ghost marker has moved if it is older than a few seconds — cavalry can reposition well before a fresh report arrives."
                },
                new[] { "courier-delay", "elevation-and-terrain", "ghost-markers" }));

            list.Add(new GlossaryEntry(
                "sieges",
                "Sieges, Breaches & Garrison Attrition",
                GlossaryCategory.Warfare,
                "Besieging an enemy settlement starves its garrison daily and batters down its walls until it surrenders or falls to storm.",
                new[]
                {
                    "Armies initiate a siege within 2.0 world units of a hostile settlement; walls start at 100% integrity.",
                    "Garrisons lose 2.8% strength per day (minimum 1 soldier), while wall integrity drains based on attacker-to-defender strength ratio (0.35x-3.2x).",
                    "AI besiegers launch an automatic storm assault once walls drop to 35% or lower if they hold a strong advantage.",
                    "Spy networks can Bribe Siege Gates to drop walls by 22%, add +24% siege progress, and speed daily siege work by 1.45x for 10 days."
                },
                new[]
                {
                    "Watch enemy armies while besieging — starving defenders make juicy targets, but a relief force catches attackers out of position.",
                    "Fortifications add +20%/+40%/+65% defense bonuses, buying vital weeks for allies to lift a siege."
                },
                new[] { "warscore-and-peace", "spy-ops", "captivity-and-ransoms" }));

            list.Add(new GlossaryEntry(
                "warscore-and-peace",
                "Warscore & Peace Treaties",
                GlossaryCategory.Warfare,
                "Wars are settled by warscore (-100 to +100), war exhaustion, and treaty clauses including fiefs, reparations, tariffs, and hostages.",
                new[]
                {
                    "Field victories contribute +/-6 warscore per win (clamped to +/-40 total from battles alone).",
                    "Occupied settlements add warscore scaled by tier and prosperity (0.75x at 0 prosperity up to 1.25x at 100).",
                    "High-value captives add +25 warscore for a Ruler and +10 for an Heir, capped at 35 per side.",
                    "Peace treaties support 1%-25% war reparations, tariff concessions, truce lengths, and truce-guarantee hostage wards (+12 warscore leverage)."
                },
                new[]
                {
                    "Capturing the enemy sovereign or heir often flips a stalled war immediately without grinding down every castle.",
                    "Watch war exhaustion on both sides — even moderate leverage closes a profitable peace once the rival realm grows weary."
                },
                new[] { "sieges", "captivity-and-ransoms", "trade-pacts-embargoes" }));

            list.Add(new GlossaryEntry(
                "veteran-regiments",
                "Veteran Regiments & XP Dilution",
                GlossaryCategory.Warfare,
                "Every squad persists as a named regiment climbing a five-rank ladder — but diluting survivors with raw recruits lowers their XP.",
                new[]
                {
                    "5 Ranks: Recruit (0 XP), Regular (100 XP: +5% Org/+4% Atk/+3% Def/+5% Rec), Seasoned (260 XP: +10%/+9%/+7%/+12%), Veteran (500 XP: +16%/+15%/+12%/+20%), and Guard (850 XP: +24%/+22%/+18%/+30%).",
                    "Reinforcement XP Dilution formula: new XP = (surviving ratio x current XP) / new ratio.",
                    "Fighting Frontier Rogues caps regiment progression strictly at Regular rank (259 XP) — higher tiers require real wars.",
                    "Two battered (<100%), surviving (>=10%) regiments of the same archetype can merge on the campaign map; wiping enemy Veteran or Guard units awards +5 or +12 Renown."
                },
                new[]
                {
                    "Avoid blindly reinforcing a heavily battered Guard regiment from 15% to 100% — it will wipe out years of hard-won veterancy.",
                    "Merge two depleted veteran regiments of the same type instead of diluting both with raw peasants."
                },
                new[] { "battle-honors", "fallen-memorial", "frontier-rogues" }));

            list.Add(new GlossaryEntry(
                "battle-honors",
                "Battle Honors & Regiment Traits",
                GlossaryCategory.Warfare,
                "Heroic performance unlocks named Battle Honors and up to three permanent combat traits for surviving regiments.",
                new[]
                {
                    "Maximum 3 traits per regiment, permanently attached to its lineage record.",
                    "Siege Breakers: +15% siege attack, +10% Org recovery. River Rats: -50% ford wading penalty, +8% defense. Highland Stalwarts: +12% combat strength on hills.",
                    "Steadfast: +15% max Org, +20% Org recovery. Shock Troopers: +18% charge bonus, +8% attack. Flank Guard: +30% flank defense."
                },
                new[]
                {
                    "Deploy River Rats regiments specifically to seize crossings and Flank Guard infantry on exposed wings.",
                    "A regiment keeps its Battle Honors even if reinforced back from a 10% cadre, making surviving veterans irreplaceable."
                },
                new[] { "veteran-regiments", "fallen-memorial", "elevation-and-terrain" }));

            list.Add(new GlossaryEntry(
                "fallen-memorial",
                "Cadre Survival & Fallen Memorial",
                GlossaryCategory.Warfare,
                "Regiments battered to 10% or above survive as a cadre to rebuild, while wiped units are enshrined forever in the Fallen Memorial.",
                new[]
                {
                    "Cadre survival threshold is exactly 10% remaining strength — keeping at least a tenth of the unit alive preserves its name, rank, and honors.",
                    "Regiments falling below 10% in battle are destroyed and recorded permanently in the Fallen Regiments Memorial with their peak rank, battle honors, and traits.",
                    "Open Warhost -> Memorial to inspect fallen banners from past campaigns."
                },
                new[]
                {
                    "Pull cherished Guard or honored regiments out of doomed flanks before they dip under 10% strength.",
                    "Even a tiny surviving cadre can rebuild later, whereas a total wipeout permanently retires the banner."
                },
                new[] { "veteran-regiments", "battle-honors", "morale-and-routing" }));

            list.Add(new GlossaryEntry(
                "nation-specialties",
                "Nation Military Specialties",
                GlossaryCategory.Warfare,
                "Recruiting troops inside a kingdom stamps that nation's signature combat strengths permanently onto the regiment.",
                new[]
                {
                    "Balboland boosts Infantry durability/org/armor; Ottermarch boosts Crossbow damage/fire rate/range; Pikeland boosts Infantry damage/HP and Archer range.",
                    "Hazelshore boosts Cavalry charge/armor/HP; Ippolitana boosts Cavalry speed/courier speed/charge; Ledsia boosts Infantry damage/armor/org.",
                    "Nation bonuses stack additively with local fief Forge, Fletcher, and Stables bonuses."
                },
                new[]
                {
                    "Build Forges in Ledsia/Balboland, Fletchers in Ottermarch, and Stables in Hazelshore or Ippolitana for elite stacked recruits.",
                    "Sign Recruitment Pacts with allies whose troop strengths plug gaps in your own nation's roster."
                },
                new[] { "kingdoms-of-congia", "fief-buildings", "veteran-regiments" }));

            list.Add(new GlossaryEntry(
                "commander-skills",
                "Commander Skill Tree",
                GlossaryCategory.Warfare,
                "Your commander earns skill points from every battle to unlock lasting tactical, courier, vision, and diplomacy upgrades.",
                new[]
                {
                    "Commanders start with 3 skill points, earn +2 per victory and +1 per defeat, up to a lifetime cap of 57 points.",
                    "Each 10-level branch follows escalating point costs: 1, 1, 1, 2, 2, 2, 3, 3, 4, 5.",
                    "Bonuses strengthen commander aura combat power, squad vision range, courier speed, charisma acceptance, trade agreement odds, and relation gains."
                },
                new[]
                {
                    "Spend early points on cheap level 1-3 upgrades for faster immediate impact before climbing into costly level 7-10 tiers.",
                    "Even losing a tough battle awards +1 point, so your commander keeps growing through rough early wars."
                },
                new[] { "unit-counters", "tactical-fog", "courier-delay" }));
        }
    }
}
