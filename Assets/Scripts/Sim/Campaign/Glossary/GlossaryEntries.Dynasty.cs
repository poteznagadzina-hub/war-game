using System.Collections.Generic;

namespace WarGame.Campaign
{
    public static partial class GlossaryCatalog
    {
        private static void AddDynastyEntries(List<GlossaryEntry> list)
        {
            list.Add(new GlossaryEntry(
                "lifecycle-and-succession",
                "Life Stages, Aging & Succession",
                GlossaryCategory.DynastyAndCourt,
                "Nobles progress from childhood to elder years, raising heirs who inherit the house title, lands, and treasury upon the ruler's death.",
                new[]
                {
                    "Key age milestones: 6+ eligible for tutors, 12+ universities, 14+ war and tournament companions, 16+ adulthood/careers/House Council, and 18+ marriage.",
                    "Annual natural mortality rises with age: 2% at 58+, 6% at 65+, 18% at 75+, and 45% at 85+.",
                    "Pregnancy lasts 270 days (revealed at day 60, late trimester at day 180; Spend Time cooldown 45 days; mother fertility ages 18-45, max 8 children).",
                    "If the inheriting heir is under 16, a parent, spouse, or adult sibling leads under Minority Regency until adulthood."
                },
                new[]
                {
                    "Arrange marriages and start raising heirs in your 20s and 30s — waiting until late 50s risks sudden dynasty crises.",
                    "Keep at least one adult sibling or trusted spouse ready in case your ruler dies while your heir is still young."
                },
                new[] { "education-and-companions", "regency", "legacy-summary" }));

            list.Add(new GlossaryEntry(
                "education-and-companions",
                "Education, Training & Age-14+ Companions",
                GlossaryCategory.DynastyAndCourt,
                "Educating children from age 6 shapes future stats, while youth aged 14+ can join you directly in battle and tournaments as companions.",
                new[]
                {
                    "Assigning tutors begins at age 6; enrollment at capital or founded universities opens at age 12.",
                    "Personal self-training runs on a 14-day cooldown.",
                    "Starting at age 14, eligible dynasty members can ride in your warhost as battle companions and enter regional tournaments."
                },
                new[]
                {
                    "Bring your 14+ heir on safe skirmishes and tournaments to build martial skill, traits, and renown before succession.",
                    "Pair scholarly education with a high-prestige university to groom future Deans or House Council ministers."
                },
                new[] { "lifecycle-and-succession", "tournaments", "capital-universities" }));

            list.Add(new GlossaryEntry(
                "tournaments",
                "Regional Tournaments & Pass-of-Arms",
                GlossaryCategory.DynastyAndCourt,
                "Kingdoms host 8-competitor seasonal brackets where nobles aged 14+ clash in interactive Pass-of-Arms bouts for glory, prizes, and favor.",
                new[]
                {
                    "Each tournament stays open for 48 days with an 8-competitor knockout bracket (minimum age 14).",
                    "Interactive Pass-of-Arms bouts pit timing and stance/effort choices against rivals, building up to 3 Momentum.",
                    "Timing needle speed runs at 1.00x normally and accelerates to 1.45x in Nomadic Clan Meritocracy tournaments.",
                    "Feudal Joust victories amplify courtship favor impressions (1.50x multiplier)."
                },
                new[]
                {
                    "Compete in tournaments actively when courting a noble prospect — a Feudal Joust win dramatically speeds approval.",
                    "Build momentum cautiously in early passes instead of spending high effort on bad matchups."
                },
                new[] { "active-courtship", "education-and-companions", "renown-and-traits" },
                GlossaryFeatureFlag.Tournaments));

            list.Add(new GlossaryEntry(
                "active-courtship",
                "Active Courtship, Gifts & Elopement",
                GlossaryCategory.DynastyAndCourt,
                "Winning a noble hand involves wooing prospects across multi-stage courtship, buying luxury gifts, or risking a scandalous elopement.",
                new[]
                {
                    "Each suitor may pursue at most 2 active courtships at a time.",
                    "Luxury gifts, court balls, and tournament dedications lift prospect impression and House approval.",
                    "Elopement unlocks when the prospect's House approval is 35 or lower: it pays zero dowry but inflicts severe relation penalties and risks a Blood Feud.",
                    "Standard marriage and remarriage enforce a 21-day cooldown."
                },
                new[]
                {
                    "Invest in gifts and tournaments to secure a blessed alliance instead of eloping unless you are prepared for a bitter feud.",
                    "Focus on 1 strong match at a time to avoid stretching gold and rival duels across two prospects."
                },
                new[] { "rival-duels", "court-balls", "secrets-and-feuds" }));

            list.Add(new GlossaryEntry(
                "rival-duels",
                "Rival Suitors & First-Blood Duels",
                GlossaryCategory.DynastyAndCourt,
                "Desirable noble prospects attract competing suitors whom you can challenge to First-Blood Duels to win clear favor.",
                new[]
                {
                    "Up to 2 rival suitors can contest the same noble prospect simultaneously.",
                    "Challenging a rival triggers a First-Blood Duel — the loser suffers wounds lasting 25 days.",
                    "Winning clears rivals and boosts standing with the prospect without committing full murder."
                },
                new[]
                {
                    "Never challenge a high-martial rival right before a major campaign — 25 days wounded hurts when war breaks out.",
                    "If outmatched in steel, outspend rivals via luxury gifts, balls, and tournament appearances instead."
                },
                new[] { "active-courtship", "tournaments", "secrets-and-feuds" }));

            list.Add(new GlossaryEntry(
                "house-council-manor",
                "House Council & Manor Wings",
                GlossaryCategory.DynastyAndCourt,
                "Your ancestral Manor houses upgradeable wings that unlock council seats, amplify court balls, and boost every pillar of your realm.",
                new[]
                {
                    "Manor wings upgrade from Level 1 to Level 10, granting scaling bonuses across martial, stewardship, diplomacy, intrigue, valor, and scholarship.",
                    "House Council seats require minimum age 16; invite new notables from a pool of 4 candidates for 40 uncia.",
                    "Relocating your family Manor to a new holding costs 250 uncia and 10 Influence."
                },
                new[]
                {
                    "Fill every Council seat as soon as relatives turn 16 or notables arrive — empty seats leave free multipliers unused.",
                    "Prioritize upgrading Manor wings tied to your playstyle: Intrigue for plots, Banquet Hall for balls, or Stewardship for taxes."
                },
                new[] { "court-balls", "great-works", "intrigue-plots" }));

            list.Add(new GlossaryEntry(
                "court-balls",
                "Court Balls & Feasts",
                GlossaryCategory.DynastyAndCourt,
                "Hosting a themed Court Ball gathers rival Houses under your roof to forge bonds, impress suitors, and gather juicy court whispers.",
                new[]
                {
                    "Hosting costs 150 uncia base plus 25 uncia for each invited House.",
                    "Higher Banquet Hall Manor levels unlock grander ball themes with stronger impression and renown bonuses.",
                    "Multi-stage ball choices improve relationships, raise courtship approval, and uncover diplomatic drama."
                },
                new[]
                {
                    "Invite only key allies, marriage targets, and swing voters to keep per-House hosting costs efficient.",
                    "Host a ball immediately before major council votes or marriage proposals for maximum leverage."
                },
                new[] { "house-council-manor", "active-courtship", "council-motions" }));

            list.Add(new GlossaryEntry(
                "intrigue-plots",
                "Intrigue Plots & Caps",
                GlossaryCategory.DynastyAndCourt,
                "Shadow schemes let cunning rulers undermine rivals, sabotage sieges, rescue prisoners, or eliminate enemies without open war.",
                new[]
                {
                    "7 Plot kinds: Assassination, Defection, Sabotage, Slander (-12 target Renown), Blackmail, Break Alliance, and Rescue Prisoner.",
                    "Final plot success chance is strictly clamped between 15% and 90%.",
                    "Spy networks targeting the victim's realm can run Boost Intrigue Plot to add +20% progress and +18% success odds.",
                    "Paranoid targets impose a -15 penalty on hostile plot rolls (Rescue Prisoner ignores this penalty)."
                },
                new[]
                {
                    "Use Boost Intrigue Plot right before executing a delicate Assassination or Rescue Prisoner attempt.",
                    "Blackmail and Slander carry softer backlash than murder when you only need a rival weakened for a council vote."
                },
                new[] { "secrets-and-feuds", "spy-ops", "captivity-and-ransoms" }));

            list.Add(new GlossaryEntry(
                "secrets-and-feuds",
                "Secrets & Blood Feuds",
                GlossaryCategory.DynastyAndCourt,
                "Hidden scandals create potent blackmail leverage, while executions, dungeon deaths, and elopements ignite generational Blood Feuds.",
                new[]
                {
                    "Secrets discovered via Court Balls, intrigue, or foreign heirs at universities can be leveraged or exposed to tank prestige.",
                    "Blood Feuds erupt from executing truce hostages, letting nobles die in harsh dungeons, or eloping without House blessing.",
                    "Active feuds poison relations across noble houses and sustain persistent diplomatic hostility."
                },
                new[]
                {
                    "Keep noble captives in Honorable Custody if you want to avoid sparking a lifelong Blood Feud from a dungeon death.",
                    "Expose rival secrets strategically during elections or right before proposing a war motion."
                },
                new[] { "intrigue-plots", "captivity-and-ransoms", "active-courtship" }));

            list.Add(new GlossaryEntry(
                "renown-and-traits",
                "Renown, Bonds & Character Traits",
                GlossaryCategory.DynastyAndCourt,
                "House Renown drives Kurultai prestige and marriage standing, while personal bonds and traits shape AI behavior and event odds.",
                new[]
                {
                    "Renown grows from battlefield victories, wiping enemy Veteran (+5) or Guard (+12) regiments, tournament wins, breakthroughs, and quests.",
                    "Renown drops from Slander plots (-12), breaking truces that endanger hostages (-25), or humiliating scandals.",
                    "Character traits modify intrigue defense (e.g., Paranoid -15), radical research willingness (Ambitious), diplomacy, and combat valor."
                },
                new[]
                {
                    "High Renown is essential in Nomadic Clan Meritocracies, where Kurultai votes weigh reputation directly.",
                    "Check a rival's traits before plotting, courting, or proposing high-stakes research."
                },
                new[] { "government-types", "tournaments", "veteran-regiments" }));
        }
    }
}
