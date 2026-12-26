using System.Collections.Generic;

namespace WarGame.Campaign
{
    public static partial class GlossaryCatalog
    {
        private static void AddEconomyEntries(List<GlossaryEntry> list)
        {
            list.Add(new GlossaryEntry(
                "uncia-and-markets",
                "Uncia, Markets & Trade Goods",
                GlossaryCategory.Economy,
                "All trade, taxes, wages, and treaties clear in Uncia across 69 regional markets stocking 71 distinct goods.",
                new[]
                {
                    "Goods span 7 strategic categories: Food, Construction, Metal, Mounts, Luxury, Naval, and Supply.",
                    "Open the Economy Ledger using the top-right Economy Ledger button (or the Economy view context strip) to inspect Markets, Trading, Caravans, and Arbitrage.",
                    "The Treasury & Mint button opens fiscal policies, monthly budget ledgers, coinage settings, and banking loans."
                },
                new[]
                {
                    "Pair Economy View (F3) with the good filter dropdown to spot shortages across Congia visually before sending caravans.",
                    "Keep Construction and Luxury goods on hand if you plan to found a private university later."
                },
                new[] { "dynamic-pricing", "economic-fog", "caravans" }));

            list.Add(new GlossaryEntry(
                "dynamic-pricing",
                "Dynamic Pricing & Blockades",
                GlossaryCategory.Economy,
                "Every market recomputes prices daily from stock scarcity, supply-demand flow, kingdom inflation, and active blockades.",
                new[]
                {
                    "Prices are clamped between 0.20x and 5.50x each good's base value, adjusting 14% per day toward the target price.",
                    "Target formula combines stock scarcity (0.38x-3.80x), daily demand-to-supply flow pressure (0.72x-1.55x), kingdom inflation (0.85x-2.25x), and blockade surge (1.28x).",
                    "Market price histories record rolling 12-week snapshots sampled every 7 days."
                },
                new[]
                {
                    "Avoid dumping massive cargo loads into a single small market at once — rising stock crashes local prices rapidly.",
                    "Blockaded and war-torn cities spike sharply on food and metal prices, creating lucrative high-risk runs."
                },
                new[] { "uncia-and-markets", "coin-policy-inflation", "caravans" }));

            list.Add(new GlossaryEntry(
                "caravans",
                "Trade Caravans & Escorts",
                GlossaryCategory.Economy,
                "Merchant caravans physically haul goods along Congia's land and sea routes, earning charter profits while risking bandit ambushes.",
                new[]
                {
                    "Up to 36 active caravans operate simultaneously across the continent.",
                    "Hiring escort guards costs 25 uncia and reduces daily piracy and raiding risk (base risk factor 0.009 divided by escort power).",
                    "Caravan transit speed shifts with season for both land and sea lanes; raiding a caravan nets 45% of its purchase value plus real trade cargo."
                },
                new[]
                {
                    "Escort high-value Luxury or War-route caravans — 25 uncia is cheap insurance compared to losing a full cargo load.",
                    "Clear Road Bandits and Hideouts near your trade hubs so caravans complete routes without ambushes."
                },
                new[] { "frontier-rogues", "winter-and-seasons", "dynamic-pricing" }));

            list.Add(new GlossaryEntry(
                "warehouses-and-cargo",
                "Army Cargo & Market Warehouses",
                GlossaryCategory.Economy,
                "Players can trade directly between markets using army cargo space and stockpile goods in local warehouses for later sales or building.",
                new[]
                {
                    "Your army carries limited trade cargo alongside its supply train; buying low and selling high fuels personal arbitrage profits.",
                    "Captured bandit cargo transfers straight into available army cargo space; looted smuggler goods are flagged as Contraband.",
                    "Warehouse slots store goods safely inside markets to ride out seasonal price dips or accumulate university founding stock."
                },
                new[]
                {
                    "Leave spare cargo capacity before hunting bandits or smugglers so looted trade goods do not go to waste.",
                    "Stockpile cheap grain and construction material during peaceful summers before wartime price surges hit."
                },
                new[] { "uncia-and-markets", "smugglers-contraband", "university-stakes" }));

            list.Add(new GlossaryEntry(
                "fief-economy-taxes",
                "Fief Economy, Tithes & Tax Riots",
                GlossaryCategory.Economy,
                "Settlements generate tax, trade, and charter revenue each month while deducting crown tithes and garrison upkeep.",
                new[]
                {
                    "Net lord income equals tax + trade + charter income minus crown tithe (0%-50% of tax + trade) and garrison upkeep.",
                    "Prosperity at 70+ grows fief development; prosperity at 55+ drives population growth.",
                    "If loyalty drops below 15 at month's end, tax riots erupt: the garrison loses men, prosperity drops by 6, and loyalty resets to 30."
                },
                new[]
                {
                    "Balance tax rates with Courthouses and Temples so high tax revenue never triggers damaging monthly riots.",
                    "Protect high-prosperity hubs from bandits and raids — every point of prosperity boosts both trade income and growth."
                },
                new[] { "fief-buildings", "steward-ai", "coin-policy-inflation" }));

            list.Add(new GlossaryEntry(
                "steward-ai",
                "Steward AI Automation",
                GlossaryCategory.Economy,
                "Enable auto-management on any fief to let your steward construct priority buildings, invest surpluses, and calm unrest automatically.",
                new[]
                {
                    "The Steward AI runs every 10 days across all player fiefs marked for auto-management that are not occupied or besieged.",
                    "It protects a minimum gold reserve before spending, choosing priority buildings matched to lord personality and water access.",
                    "If fief loyalty falls below 45 and gold allows, the steward triggers an emergency Civic Festival (160 uncia)."
                },
                new[]
                {
                    "Turn Steward AI on for interior backline towns once your empire grows large, while keeping manual control of key border castles.",
                    "Watch your gold reserve during wartime so automatic construction never drains funds needed for wages or ransoms."
                },
                new[] { "fief-buildings", "fief-economy-taxes", "loans-and-defaults" }));

            list.Add(new GlossaryEntry(
                "loans-and-defaults",
                "Royal Loans, Credit Rating & Debt",
                GlossaryCategory.Economy,
                "Houses and realms can borrow from banking houses to fund wars or grand builds, repaying monthly installments based on credit rating.",
                new[]
                {
                    "Minimum loan size is 50 uncia with repayment terms from 3 to 36 months; early payoff is available anytime.",
                    "Lord credit limit starts at a 250 uncia floor (600 for kingdoms) and scales with fief count (+220 per fief), gold wealth (+45%), credit rating (0.35x-1.60x factor), and university bonuses.",
                    "Annual interest rate drops as credit rating climbs (floor 3%), and Merchant Republics begin at credit rating 84 instead of 72."
                },
                new[]
                {
                    "Avoid stacking debased coinage with heavy borrowing — debasement steadily damages credit rating and inflates future interest.",
                    "Use short-term loans to seize profitable wartime deals or retain a poached star Dean, then repay early once cash arrives."
                },
                new[] { "coin-policy-inflation", "government-types", "captivity-and-ransoms" }));

            list.Add(new GlossaryEntry(
                "coin-policy-inflation",
                "Coin Policy, Debasement & Inflation",
                GlossaryCategory.Economy,
                "Rulers choose between Sound, Standard, and Debased coinage to trade short-term minting revenue against long-term inflation and unrest.",
                new[]
                {
                    "Sound Coin: 0.65x minting revenue, -1% target inflation, slowly improves credit rating.",
                    "Standard Coin: 1.00x minting revenue, +1.5% target inflation baseline.",
                    "Debased Coin: 1.85x minting revenue, +9% target inflation (plus minting and war drag), erodes credit rating, and adds loyalty pressure.",
                    "Money supply index drifts between 0.75x and 2.50x; Debased coinage, sales tax >22%, or poll tax >18% trigger monthly loyalty penalties."
                },
                new[]
                {
                    "Use Debased Coin only as a brief wartime emergency lever — prolonged inflation drives up every market good and army cost.",
                    "Switching back to Sound Coin after peace slowly restores credit rating and cools runaway prices."
                },
                new[] { "dynamic-pricing", "loans-and-defaults", "fief-economy-taxes" }));
        }
    }
}
