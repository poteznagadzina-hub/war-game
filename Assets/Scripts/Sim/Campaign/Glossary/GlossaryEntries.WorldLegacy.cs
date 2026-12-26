using System.Collections.Generic;

namespace WarGame.Campaign
{
    public static partial class GlossaryCatalog
    {
        private static void AddWorldEntries(List<GlossaryEntry> list)
        {
            list.Add(new GlossaryEntry(
                "congia-world",
                "The Continent of Congia",
                GlossaryCategory.WorldAndMap,
                "Congia is a living grand-strategy continent of 6 rival realms, 383 settlements, 69 markets, and 71 trade goods.",
                new[]
                {
                    "Settlements are organized into 4 tiers: 6 Capitals, 172 Cities, 186 Towns, and 19 Villages.",
                    "Terrain spans 8 biomes: temperate rainforest (120 fiefs), temperate deciduous forest (111), grassland (84), taiga (32), cold desert (18), wetland (8), glacier (6), and tundra (4).",
                    "Each campaign opens with 1 active border war already underway, while all other realms maneuver through diplomacy, trade, and intrigue.",
                    "Real-time campaign pacing lets you pause or run at 1x, 2x, or 4x speed using Space or the top bar speed controls."
                },
                new[]
                {
                    "Click your kingdom emblem in the top-left corner at any time to snap the camera back to your warhost.",
                    "Use the terrain and supply views before launching a campaign across northern glaciers or wetlands."
                },
                new[] { "kingdoms-of-congia", "map-views", "movement-terrain" }));

            list.Add(new GlossaryEntry(
                "kingdoms-of-congia",
                "Six Kingdoms & Specialties",
                GlossaryCategory.WorldAndMap,
                "Six distinct nations dominate Congia, each with its own starting government, capital university, and native troop specialty.",
                new[]
                {
                    "Balboland (Imperial Bureaucracy, capital Cletia) — Imperial Legions: infantry gain +12% health, +15% organization, and +10% armor.",
                    "Ottermarch (Merchant Republic, capital Edwinia) — Crossbow Guilds: archers gain +16% damage, +14% fire rate, and +8% range.",
                    "Pikeland (Feudal Monarchy, capital Rotheland) — Yeomen & Pike: infantry gain +14% damage and +10% health; archers gain +12% range.",
                    "Hazelshore (Feudal Monarchy, capital Chilmarch) — Shock Knights: cavalry gain +20% charge, +12% armor, and +8% health.",
                    "Ippolitana (Nomadic Clan Meritocracy, capital Sottostagno) — Outriders: cavalry gain +22% speed, +22% courier speed, and +12% charge.",
                    "Ledsia (Imperial Bureaucracy, capital Elmgate) — Iron Vanguard: infantry gain +16% damage, +14% armor, and +10% organization."
                },
                new[]
                {
                    "Troop specialties are stamped permanently onto squads at recruitment, so recruiting archers in Ottermarch or knights in Hazelshore pays off all campaign.",
                    "A recruitment pact with a foreign realm lets you mix their signature troops into your own warhost."
                },
                new[] { "government-types", "capital-universities", "nation-specialties" }));

            list.Add(new GlossaryEntry(
                "government-types",
                "Government Types & Rank Ladders",
                GlossaryCategory.WorldAndMap,
                "Each realm runs under one of four political systems that govern fief appointments, elections, titles, and trade bonuses.",
                new[]
                {
                    "Feudal Monarchy (Baron -> Count -> Duke -> Grand Duke -> Sovereign): influence-weighted Council of Lords votes on grants, wars, and taxes; sovereign holds veto power.",
                    "Imperial Bureaucracy (Magistrate -> Prefect -> Governor -> Archon -> Emperor): the ruler appoints fiefs directly by Imperial Merit while lords petition the throne.",
                    "Merchant Republic (Factor -> Syndic -> Patrician -> Grand Senator -> Doge): Patrician Senate uses gold bids, elects a Doge every 4 years (1,440 days; first election on day 360), starts with 84 credit rating (vs 72), earns +20% trade charter profits, and signs trade pacts more eagerly.",
                    "Nomadic Clan Meritocracy (Chieftain -> Bey -> Noyan -> Orkhan -> Khagan): renown-weighted Kurultai assembly where rivals may issue Clan Duels for contested fiefs or pay Blood Tribute."
                },
                new[]
                {
                    "Watch the calendar if playing inside a Merchant Republic — elections reward wealth and senate favor every 4 years.",
                    "Law reform motions can switch a kingdom's government system, but cost 40 Influence and provoke ideological opposition."
                },
                new[] { "council-motions", "kingdom-factions", "kingdoms-of-congia" }));

            list.Add(new GlossaryEntry(
                "map-views",
                "Strategic Map Views (F1-F3)",
                GlossaryCategory.WorldAndMap,
                "Three view groups organize Congia into 10 tactical, diplomatic, and economic overlays switched via F1-F3 or number keys 1-3.",
                new[]
                {
                    "Campaign View (F1 / 1): Political borders, War Fronts (besieged, occupied, enemy, allied), and antique parchment Terrain relief.",
                    "Politics View (F2 / 2): Diplomacy stances, Lords & Fief Ownership (gold highlight marks your demesne), and Loyalty & Factions.",
                    "Economy View (F3 / 3): Trade & Prosperity, Price Heatmap, Supply Deficit, and Trade Flows — with an optional good filter dropdown.",
                    "Each view updates the context strip KPIs at the top edge (wars/sieges/supply, influence/motions/factions, or gold/caravans)."
                },
                new[]
                {
                    "Check Supply Deficit before marching into winter so you spot starving frontiers ahead of time.",
                    "Switch to Price Heatmap with a specific good selected to uncover profitable arbitrage legs."
                },
                new[] { "congia-world", "dynamic-pricing", "economic-fog" }));

            list.Add(new GlossaryEntry(
                "movement-terrain",
                "Campaign Movement & Terrain Friction",
                GlossaryCategory.WorldAndMap,
                "Armies march freely across land and between ports by sea, slowed heavily by forests, marshes, rivers, mountains, and winter snow.",
                new[]
                {
                    "Base army speed is 0.18 world units per day, clamped between 0.06 and 0.90 after all modifiers.",
                    "Live terrain speed multipliers: Roads 1.20x, Open Plains 1.00x, Desert 0.75x, Forests & Hills 0.70x, Marshes & Unbridged Rivers 0.55x, and Mountains/Glaciers/Tundra/Winter Snow 0.45x.",
                    "Hills start at elevation 40 and mountains at elevation 62; paved roads and bridge crossings cut pathing cost substantially.",
                    "Building travel bonuses contribute up to +25% speed, and Shipyards speed up voyages between ports along open-water sea lanes (0.90x cruise speed)."
                },
                new[]
                {
                    "Follow road highways whenever possible — roads beat cross-country marching through woods or hills by roughly 70%.",
                    "Sea lanes are ports-only; commit to a crossing carefully because an army mid-ocean must land at its port before changing course."
                },
                new[] { "winter-and-seasons", "supply-and-starvation", "fief-buildings" }));

            list.Add(new GlossaryEntry(
                "winter-and-seasons",
                "Seasons & Winter Campaigns",
                GlossaryCategory.WorldAndMap,
                "Seasons cycle every year across Congia, slowing armies during winter and shifting caravan capacity across land and sea.",
                new[]
                {
                    "During Winter, armies suffer snow movement friction capped at 0.45x speed across affected terrain — matching glacier and mountain marching rates.",
                    "Trade capacity and caravan travel speed flex by season, with sea and land routes responding differently to harsh weather.",
                    "The active season displays continuously beneath the calendar date on the top strategic bar."
                },
                new[]
                {
                    "Stage sieges and long offensive pushes in Spring or Summer; use Winter to reinforce, build fief infrastructure, and prepare finances.",
                    "Always pack extra supply before a winter march, because slower daily movement dramatically raises total food burned per leg."
                },
                new[] { "movement-terrain", "supply-and-starvation", "caravans" }));

            list.Add(new GlossaryEntry(
                "supply-and-starvation",
                "Supply Burn, Starvation & Plunder",
                GlossaryCategory.WorldAndMap,
                "Every soldier consumes daily provisions from your army train; hitting zero supply quickly erodes morale, health, and cohesion.",
                new[]
                {
                    "Headcount per unit: Commander Guard 12, Infantry squad 40, Archers 32, Cavalry 24. Daily burn is 0.05 supply per soldier.",
                    "Carry capacity is 1.69 supply per soldier (minimum 135 total), bought at a base price of 1.5 uncia per unit (-10% with a local Granary; 50% of foreign purchases go to the host treasury).",
                    "At zero supply, starvation inflicts -6 morale/day (floor 10), -4% squad HP/day (floor 5%), and -2% commander HP/day (floor 15%), and can trigger War Deserters.",
                    "Plundering nearby enemy settlements (radius 4.5) yields base 35 supplies and 45 uncia on a 14-day cooldown, at the cost of -12 loyalty and -4 prosperity."
                },
                new[]
                {
                    "Keep at least 15-20 days of supply when crossing enemy territory, especially when marching into mountain passes or winter.",
                    "Build Farms and Granaries in border staging fiefs so retreating armies can restock cheaply and quickly."
                },
                new[] { "movement-terrain", "war-deserters", "fief-buildings" }));

            list.Add(new GlossaryEntry(
                "fief-buildings",
                "Fief Buildings & Direct Investments",
                GlossaryCategory.WorldAndMap,
                "Developing your holdings unlocks troop classes, strengthens garrisons, speeds travel, and compounds monthly tax and trade income.",
                new[]
                {
                    "Standard buildings (Lv 1-3): Granary (180/360/650u), Market Hall (240/480/820u), Resource Workshop (220/440/760u), Harbor Wharf (280/540/900u, water only), Barracks (200/420/740u, Lv 2 unlocks heavy armor), Archery Grounds (190/380/680u), Fortifications (300/620/1,050u, +20%/+40%/+65% defense), Courthouse (210/430/740u), Temple (200/400/700u), and Paved Roads (220/450/780u, +15%/+30%/+45% speed).",
                    "Extended buildings (Lv 1-10): Stables (unlocks Cavalry and boosts courier/horse speed), Forge (infantry weapon & armor bonuses), Fletcher (archer damage & range), Trade Post, Shipyard (water only, boosts fleet speed), and Farms (expands local supply stock).",
                    "Direct Investments give immediate bursts on cooldown: Prosperity Grant (250u, +10 Pros/+4 Loy, 30d), Land Development (350u, +8 Dev/+3 Pros, 45d), Civic Festival (160u, +15 Loy/+2 Pros, 30d), and Garrison Drill (200u, +75 Garrison/+2 Loy, 25d)."
                },
                new[]
                {
                    "Prioritize Market Hall, Trade Post, and Paved Roads in safe interior hubs; concentrate Fortifications, Barracks, and Farms on contested borders.",
                    "A Civic Festival is the fastest emergency fix when heavy taxes or recent plundering push loyalty dangerously low."
                },
                new[] { "fief-economy-taxes", "steward-ai", "supply-and-starvation" }));
        }

        private static void AddUniversityAndLegacyEntries(List<GlossaryEntry> list)
        {
            list.Add(new GlossaryEntry(
                "capital-universities",
                "Capital Universities",
                GlossaryCategory.UniversitiesAndLegacy,
                "Each of Congia's six kingdoms anchors a prestigious capital university specializing in a distinct scholarly tradition.",
                new[]
                {
                    "Balboland — Imperial College of Cletia (Imperial Law & Siegecraft).",
                    "Ottermarch — Merchant Guild Academy of Edwinia (Commerce, Banking & Crossbow Ballistics).",
                    "Pikeland — Maritime Lyceum of Rotheland (Naval Cartography & Pike Tactics).",
                    "Hazelshore — Chivalric Court Hall of Chilmarch (Chivalric Arts & Rhetoric).",
                    "Ippolitana — Steppe Observatory of Sottostagno (Astronomy, Horse Breeding & Strategy).",
                    "Ledsia — Royal Foundry Institute of Elmgate (Natural Science, Metallurgy & Engineering)."
                },
                new[]
                {
                    "Match your heir's intended role to a university's specialty before enrolling them from age 12 onward.",
                    "Acquiring shares in a foreign capital university gives access to its talent pool and dividends even outside your home realm."
                },
                new[] { "university-stakes", "education-and-companions", "kingdoms-of-congia" },
                GlossaryFeatureFlag.Universities));

            list.Add(new GlossaryEntry(
                "university-stakes",
                "University Founding & Ownership Stakes",
                GlossaryCategory.UniversitiesAndLegacy,
                "Wealthy houses can buy controlling stakes in universities or charter one private academy of their own.",
                new[]
                {
                    "Controlling any university requires a 51% ownership stake or higher; prestige rises up to Tier 5 and endowment up to Level 10 (1,500 uncia per step).",
                    "Houses may found at most 1 private university at a cost of 12,000 uncia, 40 Construction goods, and 25 Luxury goods.",
                    "Newly founded universities begin with 35 uncia/day upkeep, 175 uncia base tuition, and a base quality ceiling of 55.",
                    "During Regency when house treasury runway falls under 30 days, private university daily upkeep pauses automatically."
                },
                new[]
                {
                    "Stockpile Construction and Luxury goods in advance before founding — paying inflated market prices adds thousands of uncia.",
                    "Raise endowment levels steadily to reduce upkeep burden and push quality ceilings toward landmark breakthroughs."
                },
                new[] { "capital-universities", "deans-and-faculties", "research-grants" },
                GlossaryFeatureFlag.Universities));

            list.Add(new GlossaryEntry(
                "deans-and-faculties",
                "Deans & Four Research Faculties",
                GlossaryCategory.UniversitiesAndLegacy,
                "Universities operate under a Dean and four specialized faculty chairs that shape proposal quality, wages, and house bonuses.",
                new[]
                {
                    "The four faculties are Military Engineering, Economy & Industry, Medicine, and Statecraft & Law.",
                    "Appointing skilled scholars to the Dean seat and faculty chairs elevates research quality and boosts the chance of breakthrough proposals.",
                    "University talent pools maintain up to 6 graduates ready for recruitment into courts, councils, or estates."
                },
                new[]
                {
                    "Poaching checks can target your top scholars — keep an emergency reserve to pay retention fees before losing a star Dean.",
                    "Invest in Economy & Industry chairs early for compounding tax, trade, and banking credit bonuses."
                },
                new[] { "university-stakes", "research-grants", "poaching-and-heirs" },
                GlossaryFeatureFlag.Universities));

            list.Add(new GlossaryEntry(
                "research-grants",
                "Research Grants, Radical Backlash & Breakthroughs",
                GlossaryCategory.UniversitiesAndLegacy,
                "Patrons sponsor up to two active research projects at a time, trading higher gold cost and political risk for landmark breakthroughs.",
                new[]
                {
                    "Each university supports up to 2 concurrent grants across 4 risk tiers: Cautious, Standard, Ambitious, and Radical.",
                    "Breakthroughs award 60 + (18 x tier) university XP and 30 + (8 x tier) Renown (standard grants award 18 + 14 x tier XP and 8 + 4 x tier Renown).",
                    "Tier 3+ projects and all Breakthroughs are permanently archived as Great Works.",
                    "Ambitious and Radical grants risk conservative lord backlash: Radical hits conservative lords for -14 relation (-12 secondary), while Ambitious hits -8 (-7 secondary), and Radical grants may trigger hostile council pushback."
                },
                new[]
                {
                    "Wait until your realm's loyalty and relations are solid before sponsoring a Radical grant.",
                    "Only stable AI rulers with the Ambitious trait gamble on Radical grants — watch rivals for backlash openings to lobby against them."
                },
                new[] { "deans-and-faculties", "great-works", "kingdom-factions" },
                GlossaryFeatureFlag.Universities));

            list.Add(new GlossaryEntry(
                "poaching-and-heirs",
                "Foreign Heirs & Scholar Poaching",
                GlossaryCategory.UniversitiesAndLegacy,
                "Prestigious universities attract up to five visiting foreign heirs while exposing renowned faculty to rival poaching attempts.",
                new[]
                {
                    "Up to 5 foreign heirs can enroll concurrently at a university, creating opportunities for cross-kingdom bonds or compromising secrets.",
                    "Every 120 days, rival realms may attempt to poach a star scholar from a university you own or control.",
                    "Retaining a targeted scholar costs 250 + (6.5 x skill rating) uncia; refusing lets the rival claim their talent."
                },
                new[]
                {
                    "Hosting foreign heirs turns your university into a quiet diplomatic hub that improves relations and builds future marriage bridges.",
                    "Keep a modest treasury cushion around every 4-month mark if you rely on high-skill faculty."
                },
                new[] { "deans-and-faculties", "secrets-and-feuds", "capital-universities" },
                GlossaryFeatureFlag.Universities));

            list.Add(new GlossaryEntry(
                "great-works",
                "Great Works & Careers",
                GlossaryCategory.UniversitiesAndLegacy,
                "Adult nobles aged 16+ pursue lifelong careers that produce Great Works alongside landmark university treatises and breakthroughs.",
                new[]
                {
                    "Characters can enter a career track starting at age 16, generating new career works roughly every 180 days.",
                    "High-tier (Tier 3+) research grants and all Breakthroughs also enter your realm's permanent archive of Great Works.",
                    "Completed works elevate family prestige and endure across generational transitions."
                },
                new[]
                {
                    "Avoid letting talented younger siblings sit idle after 16 — careers steadily compound renown over decades.",
                    "Pair scholarly Manor wings with university patronage to maximize Great Work quality."
                },
                new[] { "research-grants", "house-council-manor", "legacy-summary" }));

            list.Add(new GlossaryEntry(
                "contextual-quests",
                "Contextual Quests & Journal (J)",
                GlossaryCategory.UniversitiesAndLegacy,
                "Thirteen guided quests introduce Congia's major systems naturally, awarding uncia, supplies, renown, and luxury goods.",
                new[]
                {
                    "Press J (or click the Journal badge) to open the Quest Journal, switch between Active, Completed, and Dismissed tabs, and pin objectives on the HUD.",
                    "The 13 quests span the whole campaign: The Lay of Congia, Blood on the Road, The Merchant's Ledger, A Name Worth Marrying, Stones & Coin, Under One Roof, The Next Generation, Masks & Whispers, The Council Floor, Steel & Chains, Eyes in the Dark, Halls of Learning, and Crown of Congia.",
                    "Dismissing a quest never locks its underlying mechanic — quests only guide discovery and grant bonus rewards."
                },
                new[]
                {
                    "Follow the early economic and frontier quests to fund your first army upgrades and caravan escorts safely.",
                    "Pin quests whose mechanics you are actively learning so you can jump straight to the right panel from the map."
                },
                new[] { "feature-flags", "map-views", "legacy-summary" }));

            list.Add(new GlossaryEntry(
                "legacy-summary",
                "Legacy Summary & Playing On",
                GlossaryCategory.UniversitiesAndLegacy,
                "When your ruler dies, the Legacy Summary records their reign and hands control directly to your house's successor noble.",
                new[]
                {
                    "The summary displays your late ruler's final age, years reigned, realm, cause of death, and character backstory.",
                    "You can click Continue as Successor Noble to resume the same living world, treaties, wars, regiments, and buildings under your heir — or return to the main menu.",
                    "If the heir is under age 16, a Minority Regency bridges governance until they come of age."
                },
                new[]
                {
                    "Train your heir early via tutors, universities, and age-14+ campaigns so succession strengthens rather than stalls your realm.",
                    "Always keep your Dynasty tree healthy with backups in case illness, assassination, or battle cuts short a reign."
                },
                new[] { "lifecycle-and-succession", "regency", "contextual-quests" }));

            list.Add(new GlossaryEntry(
                "feature-flags",
                "Campaign Feature Flags",
                GlossaryCategory.UniversitiesAndLegacy,
                "Five non-destructive module toggles in Options let you pause major campaign systems anytime without losing save data.",
                new[]
                {
                    "Toggleable modules (all enabled by default): Fog of War, Spy Networks, Frontier Rogues, Tournaments, and Universities.",
                    "Disabling a module pauses its daily ticks, spawns, and map overlays immediately without deleting existing progress.",
                    "Codex entries tied to a disabled module show a muted [Disabled in Current Options] badge so you always know what is active."
                },
                new[]
                {
                    "New players can temporarily disable Spy Networks or Frontier Rogues to master warfare and trade before enabling full complexity.",
                    "You can safely re-enable any paused module later in the same campaign — stored data resumes intact."
                },
                new[] { "contextual-quests", "fog-of-war", "frontier-rogues" }));
        }
    }
}
