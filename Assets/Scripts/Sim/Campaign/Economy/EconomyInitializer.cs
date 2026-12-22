using System;
using System.Collections.Generic;
using UnityEngine;

namespace WarGame.Campaign
{
    /// <summary>
    /// Initializes EconomyState from congia_world.json: seeds all 69 markets x 71 goods,
    /// builds land/road/sea inter-market trade route edges, initializes 383 fief economies,
    /// and seeds kingdom fiscal policies from CongiaKingdomDef.
    /// </summary>
    public static class EconomyInitializer
    {
        public static void Initialize(CongiaWorldBlueprint world, CampaignState state, System.Random rng)
        {
            if (world == null || state == null) return;

            EconomyState econ = new EconomyState
            {
                initialized = true,
                currentSeason = EconomyEnumHelpers.GetSeasonForMonth(state.month),
                globalPriceIndex = 1f,
                nextCaravanId = 1,
                nextLoanId = 1,
                lastHistorySnapshotDay = state.totalDays,
                playerCargoCapacity = 120f
            };

            // 1. Seed kingdom fiscal states from JSON tax rates & currency baselines
            for (int i = 0; i < state.kingdoms.Count; i++)
            {
                KingdomState ks = state.kingdoms[i];
                if (ks == null) continue;
                CongiaKingdomDef kDef = world.GetKingdom(ks.id);
                float sales = kDef != null ? Mathf.Clamp(kDef.salesTax, 0.01f, 0.35f) : 0.06f;
                float poll = kDef != null ? Mathf.Clamp(kDef.pollTax, 0.01f, 0.30f) : 0.05f;
                econ.kingdomFiscals.Add(new KingdomFiscalState
                {
                    kingdomId = ks.id,
                    salesTaxRate = sales,
                    pollTaxRate = poll,
                    landTaxRate = 0.08f,
                    currencyPolicy = CurrencyPolicy.Standard,
                    coinMintingRate = 0.20f,
                    moneySupplyIndex = 1.0f,
                    inflationRate = 0.0f,
                    creditRating = ks.politicalSystem == PoliticalSystemType.MerchantRepublic ? 84f : 72f
                });
            }

            // 2. Count market population scale (sub-linear so extreme outlier cities stay balanced)
            Dictionary<int, float> marketPopScale = new Dictionary<int, float>(world.markets.Count + 4);
            Dictionary<int, int> marketFiefCounts = new Dictionary<int, int>(world.markets.Count + 4);
            for (int i = 0; i < state.fiefs.Count; i++)
            {
                FiefState fs = state.fiefs[i];
                CongiaFiefDef fDef = world.GetFief(fs.fiefId);
                if (fDef == null) continue;
                int mId = fDef.marketId;
                float normPop = ComputeNormalizedPopScale(fs.population);
                float prev;
                marketPopScale.TryGetValue(mId, out prev);
                marketPopScale[mId] = prev + normPop;

                int c;
                marketFiefCounts.TryGetValue(mId, out c);
                marketFiefCounts[mId] = c + 1;

                econ.fiefs.Add(new FiefEconomyState
                {
                    fiefId = fs.fiefId,
                    marketId = mId,
                    devastation = 0f,
                    lootedCooldownDays = 0,
                    ruralFulfillment = 0.78f,
                    urbanFulfillment = 0.72f,
                    eliteFulfillment = 0.68f,
                    foodSecurity = 0.88f
                });
            }

            // 3. Seed all 69 markets x 71 goods from Congia JSON prices & stocks
            for (int i = 0; i < world.markets.Count; i++)
            {
                CongiaMarketDef mDef = world.markets[i];
                if (mDef == null) continue;
                FiefState centerFief = state.GetFief(mDef.centerFiefId);
                float popScale;
                if (!marketPopScale.TryGetValue(mDef.id, out popScale) || popScale < 1f)
                {
                    popScale = centerFief != null ? Mathf.Max(2f, ComputeNormalizedPopScale(centerFief.population)) : 2f;
                }

                MarketState ms = new MarketState
                {
                    marketId = mDef.id,
                    centerFiefId = mDef.centerFiefId,
                    ownerKingdomId = centerFief != null ? centerFief.ownerKingdomId : 0,
                    name = !string.IsNullOrEmpty(mDef.name) ? mDef.name : $"Market {mDef.id}",
                    isBlockaded = centerFief != null && centerFief.siege != null && centerFief.siege.active,
                    gdpIndex = popScale * 10f
                };

                for (int gIdx = 0; gIdx < world.goods.Count; gIdx++)
                {
                    CongiaGoodDef gDef = world.goods[gIdx];
                    if (gDef == null) continue;
                    MarketGoodPrice mgp = mDef.GetGoodPrice(gDef.id);
                    float baseVal = Mathf.Max(0.25f, gDef.baseValue);
                    float initPrice = (mgp != null && mgp.price > 0.01f) ? Mathf.Clamp(mgp.price, baseVal * 0.25f, baseVal * 4.5f) : baseVal;
                    float targetStock = ComputeTargetStock(gDef, popScale);
                    float initStock = (mgp != null && mgp.stock > 0f)
                        ? Mathf.Max(mgp.stock, targetStock * 0.25f)
                        : targetStock * (0.45f + (rng != null ? (float)rng.NextDouble() * 0.35f : 0.15f));

                    MarketGoodState gs = new MarketGoodState
                    {
                        goodId = gDef.id,
                        baseValue = baseVal,
                        price = initPrice,
                        prevPrice = initPrice,
                        stock = initStock,
                        targetStock = targetStock,
                        priceHistory = new float[MarketGoodState.HistoryLength]
                    };
                    for (int h = 0; h < MarketGoodState.HistoryLength; h++)
                        gs.priceHistory[h] = initPrice;
                    ms.goods.Add(gs);
                }

                ms.RebuildCache();
                econ.markets.Add(ms);
            }

            // 4. Build inter-market transport graph from road/land/sea fief adjacency
            BuildMarketRoutes(world, econ);

            econ.RebuildCaches();
            state.economy = econ;

            // Compute initial indices & GDP
            MarketPricingEngine.RefreshMarketIndices(state, world);
        }

        public static float ComputeNormalizedPopScale(int rawPopulation)
        {
            if (rawPopulation <= 0) return 0.6f;
            // Sub-linear scaling keeps Congia's 0..9.99M population range smoothly playable (~0.6..26)
            return Mathf.Clamp(Mathf.Pow(rawPopulation / 2500f, 0.36f), 0.6f, 26f);
        }

        private static float ComputeTargetStock(CongiaGoodDef gDef, float marketPopScale)
        {
            StrategicGoodCategory cat = gDef.GetCategory();
            float catMult = 1.0f;
            switch (cat)
            {
                case StrategicGoodCategory.Food: catMult = 3.2f; break;
                case StrategicGoodCategory.Construction: catMult = 2.2f; break;
                case StrategicGoodCategory.Supply: catMult = 1.8f; break;
                case StrategicGoodCategory.Metal: catMult = 1.4f; break;
                case StrategicGoodCategory.Mounts: catMult = 0.9f; break;
                case StrategicGoodCategory.Luxury: catMult = 0.7f; break;
                case StrategicGoodCategory.Naval: catMult = 0.45f; break;
            }
            if (ProductionRecipeCatalog.IsManufactured(gDef.id))
                catMult *= 0.85f;
            return Mathf.Max(6f, marketPopScale * 6.5f * catMult / Mathf.Max(0.75f, Mathf.Sqrt(gDef.baseValue)));
        }

        private static void BuildMarketRoutes(CongiaWorldBlueprint world, EconomyState econ)
        {
            Dictionary<long, MarketRouteEdge> edgeMap = new Dictionary<long, MarketRouteEdge>(256);

            void TryAdd(int mA, int mB, TradeRouteKind kind)
            {
                if (mA <= 0 || mB <= 0 || mA == mB) return;
                if (mA > mB) { int t = mA; mA = mB; mB = t; }
                long key = ((long)mA << 32) | (uint)mB;

                CongiaMarketDef defA = world.GetMarket(mA);
                CongiaMarketDef defB = world.GetMarket(mB);
                if (defA == null || defB == null) return;
                CongiaFiefDef fA = world.GetFief(defA.centerFiefId);
                CongiaFiefDef fB = world.GetFief(defB.centerFiefId);
                if (fA == null || fB == null) return;

                float dist = Mathf.Max(2f, Vector2.Distance(new Vector2(fA.worldX, fA.worldY), new Vector2(fB.worldX, fB.worldY)));
                float cap = kind == TradeRouteKind.Sea ? 26f : (kind == TradeRouteKind.Road ? 22f : 12f);

                MarketRouteEdge existing;
                if (edgeMap.TryGetValue(key, out existing))
                {
                    // Upgrade Land -> Road -> Sea if a better transport link exists
                    if (cap > existing.baseCapacity)
                    {
                        existing.kind = kind;
                        existing.baseCapacity = cap;
                        existing.distance = dist;
                    }
                    return;
                }

                edgeMap[key] = new MarketRouteEdge
                {
                    fromMarketId = mA,
                    toMarketId = mB,
                    kind = kind,
                    distance = dist,
                    baseCapacity = cap
                };
            }

            for (int i = 0; i < world.fiefs.Count; i++)
            {
                CongiaFiefDef f = world.fiefs[i];
                if (f == null || f.marketId <= 0) continue;

                if (f.roadNeighbors != null)
                {
                    for (int j = 0; j < f.roadNeighbors.Length; j++)
                    {
                        CongiaFiefDef nb = world.GetFief(f.roadNeighbors[j]);
                        if (nb != null && nb.marketId != f.marketId)
                            TryAdd(f.marketId, nb.marketId, TradeRouteKind.Road);
                    }
                }
                if (f.landNeighbors != null)
                {
                    for (int j = 0; j < f.landNeighbors.Length; j++)
                    {
                        CongiaFiefDef nb = world.GetFief(f.landNeighbors[j]);
                        if (nb != null && nb.marketId != f.marketId)
                            TryAdd(f.marketId, nb.marketId, TradeRouteKind.Land);
                    }
                }
                if (f.seaNeighbors != null)
                {
                    for (int j = 0; j < f.seaNeighbors.Length; j++)
                    {
                        CongiaFiefDef nb = world.GetFief(f.seaNeighbors[j]);
                        if (nb != null && nb.marketId != f.marketId)
                            TryAdd(f.marketId, nb.marketId, TradeRouteKind.Sea);
                    }
                }
            }

            // Ensure isolated markets (if any) connect to nearest market center
            HashSet<int> connected = new HashSet<int>();
            foreach (MarketRouteEdge e in edgeMap.Values)
            {
                connected.Add(e.fromMarketId);
                connected.Add(e.toMarketId);
            }
            for (int i = 0; i < world.markets.Count; i++)
            {
                CongiaMarketDef m = world.markets[i];
                if (m == null || connected.Contains(m.id)) continue;
                CongiaFiefDef mf = world.GetFief(m.centerFiefId);
                if (mf == null) continue;
                int bestId = -1;
                float bestDist = float.MaxValue;
                for (int j = 0; j < world.markets.Count; j++)
                {
                    CongiaMarketDef o = world.markets[j];
                    if (o == null || o.id == m.id) continue;
                    CongiaFiefDef of = world.GetFief(o.centerFiefId);
                    if (of == null) continue;
                    float d = Vector2.Distance(new Vector2(mf.worldX, mf.worldY), new Vector2(of.worldX, of.worldY));
                    if (d < bestDist) { bestDist = d; bestId = o.id; }
                }
                if (bestId > 0)
                    TryAdd(m.id, bestId, (mf.isCoastal ? TradeRouteKind.Sea : TradeRouteKind.Land));
            }

            econ.routes.Clear();
            econ.routes.AddRange(edgeMap.Values);
        }
    }
}
