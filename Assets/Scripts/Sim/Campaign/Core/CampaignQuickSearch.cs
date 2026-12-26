using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    public enum QuickSearchCategory
    {
        Fief = 0,
        Kingdom = 1,
        Good = 2,
        Noble = 3,
        Army = 4
    }

    public sealed class GoodArbitrageSummary
    {
        public int goodId = -1;
        public string goodName = string.Empty;
        public bool hasScoutedPrices;

        public int bestBuyMarketId = -1;
        public int bestBuyFiefId = -1;
        public string bestBuyMarketName = string.Empty;
        public float bestBuyPrice;
        public int bestBuyAgeDays;

        public int bestSellMarketId = -1;
        public int bestSellFiefId = -1;
        public string bestSellMarketName = string.Empty;
        public float bestSellPrice;
        public int bestSellAgeDays;
    }

    public sealed class QuickSearchResult
    {
        public QuickSearchCategory category;
        public string categoryTag = string.Empty;
        public string title = string.Empty;
        public string subtitle = string.Empty;
        public string ageBadge = string.Empty;
        public int entityId = -1;
        public int goodId = -1;
        public int rankScore; // lower = better match
        public bool isSubRow;
        public bool isBuyRow;
        public bool isSellRow;
        public bool isPlaceholderRow;
        public CampaignActionRoute route;

        public bool IsSelectable => route != null && !isPlaceholderRow;
    }

    /// <summary>
    /// Pure-Sim, Fog-of-War safe unified spotlight search across all 383 fiefs, 6 kingdoms,
    /// 71 trade goods (with strictly perceived market arbitrage), living nobles, and player warhosts.
    /// Never leaks live unvisited market prices, shrouded enemy armies, hideouts, or rogue bands.
    /// </summary>
    public static class CampaignQuickSearch
    {
        public const int DefaultMaxResults = 25;
        public const string NoScoutedPricesText = "No scouted market prices yet";

        public static string FormatCategoryTag(QuickSearchCategory cat)
        {
            switch (cat)
            {
                case QuickSearchCategory.Fief: return "[Fief]";
                case QuickSearchCategory.Kingdom: return "[Kingdom]";
                case QuickSearchCategory.Good: return "[Good]";
                case QuickSearchCategory.Noble: return "[Noble]";
                case QuickSearchCategory.Army: return "[Army]";
                default: return "[Item]";
            }
        }

        public static string FormatStaleBadge(int ageDays)
        {
            return $"Stale: {Math.Max(0, ageDays)}d";
        }

        /// <summary>
        /// Computes Best Known Buy (min price) and Best Known Sell (max price) for a trade good
        /// STRICTLY from FactionIntelSnapshot.markets (PerceivedMarketSnapshot entries with lastReportedDay >= 0).
        /// Never reads live EconomyState.markets prices.
        /// </summary>
        public static GoodArbitrageSummary ComputeGoodArbitrage(
            CampaignState state,
            CongiaWorldBlueprint world,
            int viewerKingdomId,
            int goodId)
        {
            var summary = new GoodArbitrageSummary { goodId = goodId };
            CongiaGoodDef gDef = world != null ? world.GetGood(goodId) : null;
            if (gDef != null)
                summary.goodName = gDef.name ?? string.Empty;

            if (state == null || viewerKingdomId <= 0 || goodId <= 0)
                return summary;

            CampaignIntelState intel = CampaignIntelEngine.GetIntelState(state);
            FactionIntelSnapshot sn = intel != null ? intel.GetSnapshot(viewerKingdomId) : null;
            if (sn == null || sn.markets == null || sn.markets.Count == 0)
                return summary;

            bool found = false;
            for (int i = 0; i < sn.markets.Count; i++)
            {
                PerceivedMarketSnapshot mSnap = sn.markets[i];
                if (mSnap == null || mSnap.marketId <= 0 || mSnap.lastReportedDay < 0)
                    continue;

                PerceivedGoodPrice gp = mSnap.GetGood(goodId);
                if (gp == null || gp.price <= 0f || float.IsNaN(gp.price) || float.IsInfinity(gp.price))
                    continue;

                int ageDays = Math.Max(0, state.totalDays - mSnap.lastReportedDay);
                int centerFiefId = mSnap.centerFiefId;
                string mName = ResolveMarketName(world, mSnap.marketId, ref centerFiefId);

                if (!found)
                {
                    found = true;
                    summary.bestBuyMarketId = mSnap.marketId;
                    summary.bestBuyFiefId = centerFiefId;
                    summary.bestBuyMarketName = mName;
                    summary.bestBuyPrice = gp.price;
                    summary.bestBuyAgeDays = ageDays;

                    summary.bestSellMarketId = mSnap.marketId;
                    summary.bestSellFiefId = centerFiefId;
                    summary.bestSellMarketName = mName;
                    summary.bestSellPrice = gp.price;
                    summary.bestSellAgeDays = ageDays;
                }
                else
                {
                    if (gp.price < summary.bestBuyPrice ||
                        (Math.Abs(gp.price - summary.bestBuyPrice) < 0.0001f && mSnap.marketId < summary.bestBuyMarketId))
                    {
                        summary.bestBuyMarketId = mSnap.marketId;
                        summary.bestBuyFiefId = centerFiefId;
                        summary.bestBuyMarketName = mName;
                        summary.bestBuyPrice = gp.price;
                        summary.bestBuyAgeDays = ageDays;
                    }

                    if (gp.price > summary.bestSellPrice ||
                        (Math.Abs(gp.price - summary.bestSellPrice) < 0.0001f && mSnap.marketId < summary.bestSellMarketId))
                    {
                        summary.bestSellMarketId = mSnap.marketId;
                        summary.bestSellFiefId = centerFiefId;
                        summary.bestSellMarketName = mName;
                        summary.bestSellPrice = gp.price;
                        summary.bestSellAgeDays = ageDays;
                    }
                }
            }

            summary.hasScoutedPrices = found;
            return summary;
        }

        public static List<QuickSearchResult> Search(
            CampaignState state,
            CongiaWorldBlueprint world,
            string query,
            int maxResults = DefaultMaxResults)
        {
            var results = new List<QuickSearchResult>();
            if (state == null || maxResults <= 0)
                return results;

            string q = query != null ? query.Trim() : string.Empty;
            LordState player = state.GetPlayerLord();
            int viewerKingdomId = player != null ? player.kingdomId : -1;
            bool fogOn = CampaignFeatureFlagsRegistry.Get(state).enableFogOfWar;

            if (string.IsNullOrEmpty(q))
            {
                AppendEmptyQuerySuggestions(results, state, world, player, viewerKingdomId, fogOn, maxResults);
                return results;
            }

            string qLower = q.ToLowerInvariant();
            var topCandidates = new List<QuickSearchResult>(64);

            CollectArmyMatches(topCandidates, state, world, player, qLower);
            CollectKingdomMatches(topCandidates, state, qLower);
            CollectGoodMatches(topCandidates, state, world, viewerKingdomId, qLower);
            CollectFiefMatches(topCandidates, state, world, viewerKingdomId, fogOn, qLower);
            CollectNobleMatches(topCandidates, state, qLower);

            topCandidates.Sort(CompareResults);

            for (int i = 0; i < topCandidates.Count && results.Count < maxResults; i++)
            {
                QuickSearchResult item = topCandidates[i];
                results.Add(item);

                if (item.category == QuickSearchCategory.Good && !item.isSubRow && item.goodId > 0)
                {
                    AppendGoodArbitrageSubRows(results, state, world, viewerKingdomId, item.goodId, maxResults);
                }
            }

            return results;
        }

        private static void AppendEmptyQuerySuggestions(
            List<QuickSearchResult> results,
            CampaignState state,
            CongiaWorldBlueprint world,
            LordState player,
            int viewerKingdomId,
            bool fogOn,
            int maxResults)
        {
            if (player != null && player.army != null && results.Count < maxResults)
            {
                results.Add(BuildPlayerArmyResult(state, world, player, 0));
            }

            if (state.kingdoms != null)
            {
                for (int i = 0; i < state.kingdoms.Count && results.Count < maxResults; i++)
                {
                    KingdomState k = state.kingdoms[i];
                    if (k == null) continue;
                    results.Add(BuildKingdomResult(k, 10));
                }
            }

            if (player != null && state.fiefs != null)
            {
                for (int i = 0; i < state.fiefs.Count && results.Count < maxResults; i++)
                {
                    FiefState f = state.fiefs[i];
                    if (f == null || f.ownerLordId != player.id) continue;
                    results.Add(BuildFiefResult(state, world, f.fiefId, viewerKingdomId, fogOn, 20));
                }
            }
        }

        private static void CollectFiefMatches(
            List<QuickSearchResult> candidates,
            CampaignState state,
            CongiaWorldBlueprint world,
            int viewerKingdomId,
            bool fogOn,
            string qLower)
        {
            if (world != null && world.fiefs != null && world.fiefs.Count > 0)
            {
                for (int i = 0; i < world.fiefs.Count; i++)
                {
                    CongiaFiefDef fd = world.fiefs[i];
                    if (fd == null || string.IsNullOrEmpty(fd.name)) continue;

                    int score = ScoreMatch(fd.name, qLower);
                    if (score < 0 && !string.IsNullOrEmpty(fd.seatBurgName))
                        score = ScoreMatch(fd.seatBurgName, qLower);
                    if (score < 0) continue;

                    candidates.Add(BuildFiefResult(state, world, fd.id, viewerKingdomId, fogOn, score));
                }
            }
        }

        private static QuickSearchResult BuildFiefResult(
            CampaignState state,
            CongiaWorldBlueprint world,
            int fiefId,
            int viewerKingdomId,
            bool fogOn,
            int score)
        {
            CongiaFiefDef fd = world != null ? world.GetFief(fiefId) : null;
            FiefState fs = state.GetFief(fiefId);
            string fiefName = fd != null && !string.IsNullOrEmpty(fd.name) ? fd.name : $"Fief #{fiefId}";

            int ownerKId = fs != null ? fs.ownerKingdomId : (fd != null ? fd.initialKingdomId : -1);
            if (fogOn && viewerKingdomId > 0)
            {
                PerceivedFiefIntel perceived = CampaignIntelEngine.GetPerceivedFief(state, viewerKingdomId, fiefId);
                if (perceived != null && perceived.perceivedOwnerKingdomId > 0)
                    ownerKId = perceived.perceivedOwnerKingdomId;
            }

            KingdomState k = state.GetKingdom(ownerKId);
            string kName = k != null ? k.name : "Independent";

            return new QuickSearchResult
            {
                category = QuickSearchCategory.Fief,
                categoryTag = FormatCategoryTag(QuickSearchCategory.Fief),
                title = fiefName,
                subtitle = kName,
                entityId = fiefId,
                rankScore = score,
                route = CampaignActionRoute.SelectFief(fiefId, focusCamera: true)
            };
        }

        private static void CollectKingdomMatches(List<QuickSearchResult> candidates, CampaignState state, string qLower)
        {
            if (state.kingdoms == null) return;
            for (int i = 0; i < state.kingdoms.Count; i++)
            {
                KingdomState k = state.kingdoms[i];
                if (k == null) continue;
                int score = ScoreMatch(k.name, qLower);
                if (score < 0 && !string.IsNullOrEmpty(k.fullName))
                    score = ScoreMatch(k.fullName, qLower);
                if (score < 0) continue;

                candidates.Add(BuildKingdomResult(k, score));
            }
        }

        private static QuickSearchResult BuildKingdomResult(KingdomState k, int score)
        {
            string gov = FormatGovernmentLabel(k.politicalSystem);
            return new QuickSearchResult
            {
                category = QuickSearchCategory.Kingdom,
                categoryTag = FormatCategoryTag(QuickSearchCategory.Kingdom),
                title = !string.IsNullOrEmpty(k.name) ? k.name : (!string.IsNullOrEmpty(k.fullName) ? k.fullName : $"Kingdom #{k.id}"),
                subtitle = gov,
                entityId = k.id,
                rankScore = score,
                route = CampaignActionRoute.OpenDiplomacy(0, k.id)
            };
        }

        private static void CollectGoodMatches(
            List<QuickSearchResult> candidates,
            CampaignState state,
            CongiaWorldBlueprint world,
            int viewerKingdomId,
            string qLower)
        {
            if (world == null || world.goods == null) return;
            for (int i = 0; i < world.goods.Count; i++)
            {
                CongiaGoodDef g = world.goods[i];
                if (g == null || string.IsNullOrEmpty(g.name)) continue;

                int score = ScoreMatch(g.name, qLower);
                if (score < 0 && !string.IsNullOrEmpty(g.strategicCategory))
                {
                    int catScore = ScoreMatch(g.strategicCategory, qLower);
                    if (catScore >= 0) score = catScore + 30;
                }
                if (score < 0) continue;

                GoodArbitrageSummary arb = ComputeGoodArbitrage(state, world, viewerKingdomId, g.id);
                string subtitle = arb.hasScoutedPrices
                    ? $"Base {g.baseValue:0.#}u  |  Spread {Math.Max(0f, arb.bestSellPrice - arb.bestBuyPrice):0.#}u"
                    : NoScoutedPricesText;

                int jumpFief = arb.hasScoutedPrices && arb.bestBuyFiefId > 0 ? arb.bestBuyFiefId : -1;
                candidates.Add(new QuickSearchResult
                {
                    category = QuickSearchCategory.Good,
                    categoryTag = FormatCategoryTag(QuickSearchCategory.Good),
                    title = g.name,
                    subtitle = subtitle,
                    entityId = g.id,
                    goodId = g.id,
                    rankScore = score,
                    route = CampaignActionRoute.OpenMarketEconomy(jumpFief, g.id)
                });
            }
        }

        private static void AppendGoodArbitrageSubRows(
            List<QuickSearchResult> results,
            CampaignState state,
            CongiaWorldBlueprint world,
            int viewerKingdomId,
            int goodId,
            int maxResults)
        {
            if (results.Count >= maxResults) return;
            GoodArbitrageSummary arb = ComputeGoodArbitrage(state, world, viewerKingdomId, goodId);

            if (!arb.hasScoutedPrices)
            {
                results.Add(new QuickSearchResult
                {
                    category = QuickSearchCategory.Good,
                    categoryTag = "  •",
                    title = NoScoutedPricesText,
                    subtitle = "Visit or scout markets via caravans/spies",
                    goodId = goodId,
                    isSubRow = true,
                    isPlaceholderRow = true,
                    route = null
                });
                return;
            }

            results.Add(new QuickSearchResult
            {
                category = QuickSearchCategory.Good,
                categoryTag = "  BUY",
                title = $"Best Known Buy: {arb.bestBuyMarketName}",
                subtitle = $"{arb.bestBuyPrice:0.#} uncia",
                ageBadge = FormatStaleBadge(arb.bestBuyAgeDays),
                entityId = arb.bestBuyFiefId,
                goodId = goodId,
                isSubRow = true,
                isBuyRow = true,
                route = CampaignActionRoute.OpenMarketEconomy(arb.bestBuyFiefId, goodId)
            });

            if (results.Count >= maxResults) return;

            results.Add(new QuickSearchResult
            {
                category = QuickSearchCategory.Good,
                categoryTag = "  SELL",
                title = $"Best Known Sell: {arb.bestSellMarketName}",
                subtitle = $"{arb.bestSellPrice:0.#} uncia",
                ageBadge = FormatStaleBadge(arb.bestSellAgeDays),
                entityId = arb.bestSellFiefId,
                goodId = goodId,
                isSubRow = true,
                isSellRow = true,
                route = CampaignActionRoute.OpenMarketEconomy(arb.bestSellFiefId, goodId)
            });
        }

        private static void CollectNobleMatches(List<QuickSearchResult> candidates, CampaignState state, string qLower)
        {
            var seenLordIds = new HashSet<int>();

            if (state.lords != null)
            {
                for (int i = 0; i < state.lords.Count; i++)
                {
                    LordState l = state.lords[i];
                    if (l == null || string.IsNullOrEmpty(l.name)) continue;
                    seenLordIds.Add(l.id);

                    string fullLabel = string.IsNullOrEmpty(l.houseName) ? l.name : $"{l.name} {l.houseName}";
                    int score = ScoreMatch(l.name, qLower);
                    if (score < 0 && !string.IsNullOrEmpty(l.houseName))
                        score = ScoreMatch(l.houseName, qLower);
                    if (score < 0)
                        score = ScoreMatch(fullLabel, qLower);
                    if (score < 0) continue;

                    string role = l.isPlayer ? "Player" : (l.isRuler ? "Ruler" : "Lord");
                    string house = !string.IsNullOrEmpty(l.houseName) ? l.houseName : "Independent";

                    candidates.Add(new QuickSearchResult
                    {
                        category = QuickSearchCategory.Noble,
                        categoryTag = FormatCategoryTag(QuickSearchCategory.Noble),
                        title = l.name,
                        subtitle = $"{house}  |  {role}",
                        entityId = l.id,
                        rankScore = score,
                        route = CampaignActionRoute.OpenCharacterSheet(l.id)
                    });
                }
            }

            if (state.dynasty?.characters != null)
            {
                for (int i = 0; i < state.dynasty.characters.Count; i++)
                {
                    DynastyCharacter ch = state.dynasty.characters[i];
                    if (ch == null || !ch.isAlive) continue;
                    if (ch.lordId > 0 && seenLordIds.Contains(ch.lordId)) continue;

                    string first = ch.firstName ?? string.Empty;
                    string house = ch.houseName ?? string.Empty;
                    string full = string.IsNullOrEmpty(house) ? first : $"{first} {house}";
                    if (string.IsNullOrWhiteSpace(full)) continue;

                    int score = ScoreMatch(first, qLower);
                    if (score < 0 && !string.IsNullOrEmpty(house))
                        score = ScoreMatch(house, qLower);
                    if (score < 0)
                        score = ScoreMatch(full, qLower);
                    if (score < 0) continue;

                    string role = ch.isHeir ? "Heir" : (ch.isCouncilMember ? "Council" : "Noble");
                    candidates.Add(new QuickSearchResult
                    {
                        category = QuickSearchCategory.Noble,
                        categoryTag = FormatCategoryTag(QuickSearchCategory.Noble),
                        title = first,
                        subtitle = $"{(string.IsNullOrEmpty(house) ? "Court" : house)}  |  {role}",
                        entityId = ch.charId,
                        rankScore = score,
                        route = ch.lordId > 0
                            ? CampaignActionRoute.OpenCharacterSheet(ch.lordId)
                            : CampaignActionRoute.OpenDynasty(DynastyTab.FamilyTree, ch.charId)
                    });
                }
            }
        }

        private static void CollectArmyMatches(
            List<QuickSearchResult> candidates,
            CampaignState state,
            CongiaWorldBlueprint world,
            LordState player,
            string qLower)
        {
            // Fog-of-War Guard: ONLY index the player's own warhost(s).
            // Shrouded enemy armies, Bandit Hideouts, and rogue bands are NEVER indexed here.
            if (player == null || player.army == null) return;

            string armyTitle = BuildPlayerArmyTitle(player);
            int score = ScoreMatch(armyTitle, qLower);
            if (score < 0) score = ScoreMatch("warhost", qLower);
            if (score < 0) score = ScoreMatch("army", qLower);
            if (score < 0 && !string.IsNullOrEmpty(player.name)) score = ScoreMatch(player.name, qLower);
            if (score < 0 && !string.IsNullOrEmpty(player.houseName)) score = ScoreMatch(player.houseName, qLower);
            if (score < 0) return;

            candidates.Add(BuildPlayerArmyResult(state, world, player, score));
        }

        private static QuickSearchResult BuildPlayerArmyResult(
            CampaignState state,
            CongiaWorldBlueprint world,
            LordState player,
            int score)
        {
            CampaignArmyState army = player.army;
            int squads = army != null ? army.GetActiveSquadCount() : 0;
            string loc = "On Campaign";
            if (army != null)
            {
                if (army.isAtSea)
                {
                    loc = "At Sea";
                }
                else if (army.isMoving)
                {
                    loc = "Marching";
                }
                else if (army.currentFiefId > 0)
                {
                    CongiaFiefDef fd = world != null ? world.GetFief(army.currentFiefId) : null;
                    string fName = fd != null && !string.IsNullOrEmpty(fd.name) ? fd.name : $"Fief #{army.currentFiefId}";
                    loc = $"At {fName}";
                }
            }

            return new QuickSearchResult
            {
                category = QuickSearchCategory.Army,
                categoryTag = FormatCategoryTag(QuickSearchCategory.Army),
                title = BuildPlayerArmyTitle(player),
                subtitle = $"{loc}  |  {squads} Squads",
                entityId = player.id,
                rankScore = score,
                route = CampaignActionRoute.FocusArmy()
            };
        }

        private static string BuildPlayerArmyTitle(LordState player)
        {
            if (!string.IsNullOrEmpty(player.houseName))
                return $"{player.houseName} Warhost";
            if (!string.IsNullOrEmpty(player.name))
                return $"{player.name}'s Warhost";
            return "Player Warhost";
        }

        private static string ResolveMarketName(CongiaWorldBlueprint world, int marketId, ref int centerFiefId)
        {
            if (world != null)
            {
                CongiaMarketDef mDef = world.GetMarket(marketId);
                if (mDef != null)
                {
                    if (centerFiefId <= 0) centerFiefId = mDef.centerFiefId;
                    if (!string.IsNullOrEmpty(mDef.name)) return mDef.name;
                }
                if (centerFiefId > 0)
                {
                    CongiaFiefDef fd = world.GetFief(centerFiefId);
                    if (fd != null && !string.IsNullOrEmpty(fd.name)) return fd.name;
                }
            }
            return $"Market #{marketId}";
        }

        private static string FormatGovernmentLabel(PoliticalSystemType sys)
        {
            switch (sys)
            {
                case PoliticalSystemType.FeudalMonarchy: return "Feudal Monarchy";
                case PoliticalSystemType.ImperialBureaucracy: return "Imperial Bureaucracy";
                case PoliticalSystemType.MerchantRepublic: return "Merchant Republic";
                case PoliticalSystemType.NomadicClanMeritocracy: return "Nomadic Clans";
                default: return sys.ToString();
            }
        }

        private static int ScoreMatch(string candidate, string queryLower)
        {
            if (string.IsNullOrEmpty(candidate) || string.IsNullOrEmpty(queryLower))
                return -1;

            string lower = candidate.ToLowerInvariant();
            int idx = lower.IndexOf(queryLower, StringComparison.Ordinal);
            if (idx < 0) return -1;

            if (idx == 0)
                return lower.Length == queryLower.Length ? 0 : 10;

            char prev = lower[idx - 1];
            if (prev == ' ' || prev == '-' || prev == '_' || prev == '\'')
                return 25 + Math.Min(idx, 20);

            return 60 + Math.Min(idx, 40);
        }

        private static int CompareResults(QuickSearchResult a, QuickSearchResult b)
        {
            int cmpRank = a.rankScore.CompareTo(b.rankScore);
            if (cmpRank != 0) return cmpRank;
            int cmpCat = a.category.CompareTo(b.category);
            if (cmpCat != 0) return cmpCat;
            return string.Compare(a.title, b.title, StringComparison.OrdinalIgnoreCase);
        }
    }
}
