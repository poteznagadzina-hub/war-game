using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    public static partial class CampaignWorldInitializer
    {
        private static void EnsureKingdomDiplomacyAndTrade(CampaignState state)
        {
            // First propagate Suzerain <-> Vassal symmetrically
            for (int i = 0; i < state.kingdoms.Count; i++)
            {
                KingdomState ka = state.kingdoms[i];
                for (int j = 0; j < state.kingdoms.Count; j++)
                {
                    if (i == j) continue;
                    KingdomState kb = state.kingdoms[j];

                    DiplomaticStance aToB = ka.GetStance(kb.id);
                    DiplomaticStance bToA = kb.GetStance(ka.id);

                    if (aToB == DiplomaticStance.Suzerain)
                    {
                        kb.suzerainKingdomId = ka.id;
                        if (bToA != DiplomaticStance.Vassal)
                            kb.SetRelation(ka.id, DiplomaticStance.Vassal, GetInitialOpinionForStance(DiplomaticStance.Vassal));
                    }
                    else if (aToB == DiplomaticStance.Vassal)
                    {
                        ka.suzerainKingdomId = kb.id;
                        if (bToA != DiplomaticStance.Suzerain)
                            kb.SetRelation(ka.id, DiplomaticStance.Suzerain, GetInitialOpinionForStance(DiplomaticStance.Suzerain));
                    }
                    else if (aToB == DiplomaticStance.War && bToA != DiplomaticStance.War)
                    {
                        kb.SetRelation(ka.id, DiplomaticStance.War, -85);
                    }
                }
            }

            // Ensure every pair has relation, tariff, and KingdomTradeDeal
            for (int i = 0; i < state.kingdoms.Count; i++)
            {
                KingdomState ka = state.kingdoms[i];
                for (int j = 0; j < state.kingdoms.Count; j++)
                {
                    if (i == j) continue;
                    KingdomState kb = state.kingdoms[j];

                    if (ka.GetRelation(kb.id) == null)
                        ka.SetRelation(kb.id, DiplomaticStance.Neutral, 0);

                    DiplomaticStance stance = ka.GetStance(kb.id);
                    if (ka.GetTariff(kb.id) == null)
                    {
                        bool embargo = stance == DiplomaticStance.War;
                        float rate = embargo ? 1.0f : GetDefaultTariffRate(stance);
                        ka.SetTariff(kb.id, rate, embargo);
                    }

                    if (ka.id < kb.id)
                    {
                        KingdomTariffEntry ta = ka.GetTariff(kb.id);
                        KingdomTariffEntry tb = kb.GetTariff(ka.id);
                        bool isEmbargo = stance == DiplomaticStance.War ||
                                         (ta != null && ta.embargo) ||
                                         (tb != null && tb.embargo);
                        bool isPact = !isEmbargo && (stance == DiplomaticStance.Ally ||
                                                     stance == DiplomaticStance.Friendly ||
                                                     stance == DiplomaticStance.Suzerain ||
                                                     stance == DiplomaticStance.Vassal);
                        float avgRate = ((ta != null ? ta.rate : 0.10f) + (tb != null ? tb.rate : 0.10f)) * 0.5f;

                        state.tradeDeals.Add(new KingdomTradeDeal
                        {
                            kingdomA = ka.id,
                            kingdomB = kb.id,
                            isTradePact = isPact,
                            isEmbargo = isEmbargo,
                            tariffRate = isEmbargo ? 1.0f : avgRate,
                            expiresOnDay = -1
                        });
                    }
                }
            }
        }

        private static float GetDefaultTariffRate(DiplomaticStance stance)
        {
            switch (stance)
            {
                case DiplomaticStance.War: return 1.0f;
                case DiplomaticStance.Rival: return 0.22f;
                case DiplomaticStance.Suspicion: return 0.15f;
                case DiplomaticStance.Neutral: return 0.10f;
                case DiplomaticStance.Friendly: return 0.05f;
                case DiplomaticStance.Ally:
                case DiplomaticStance.Suzerain:
                case DiplomaticStance.Vassal: return 0.03f;
                default: return 0.10f;
            }
        }

        private static int GetInitialOpinionForStance(DiplomaticStance stance)
        {
            switch (stance)
            {
                case DiplomaticStance.Ally: return 75;
                case DiplomaticStance.Friendly: return 45;
                case DiplomaticStance.Suzerain:
                case DiplomaticStance.Vassal: return 35;
                case DiplomaticStance.Neutral: return 0;
                case DiplomaticStance.Suspicion: return -25;
                case DiplomaticStance.Rival: return -55;
                case DiplomaticStance.War: return -85;
                default: return 0;
            }
        }

        private static void PartitionKingdomIntoHouses(
            CongiaWorldBlueprint world,
            CampaignState state,
            KingdomState kingdom,
            CongiaKingdomDef kDef,
            int chosenKingdomId,
            int chosenStartingFiefId,
            Random rng,
            ref int nextLordId)
        {
            List<CongiaFiefDef> kingdomFiefs = world.GetFiefsForKingdom(kingdom.id);
            if (kingdomFiefs.Count == 0) return;

            var unassigned = new HashSet<int>();
            var fiefDefsById = new Dictionary<int, CongiaFiefDef>(kingdomFiefs.Count);
            for (int i = 0; i < kingdomFiefs.Count; i++)
            {
                CongiaFiefDef fd = kingdomFiefs[i];
                fiefDefsById[fd.id] = fd;
                if (kingdom.id == chosenKingdomId && fd.id == chosenStartingFiefId)
                    continue; // Already assigned to player
                unassigned.Add(fd.id);
            }

            if (unassigned.Count == 0)
            {
                // Edge case: 1-fief kingdom where player owns the sole fief
                LordState player = state.GetPlayerLord();
                if (player != null)
                {
                    player.isRuler = true;
                    player.rank = NobleRank.Sovereign;
                    kingdom.rulerLordId = player.id;
                }
                return;
            }

            // Target house count: 3..8 major Great Houses per kingdom (~30-34 across Congia)
            int minHouses = Math.Min(3, unassigned.Count);
            int maxHouses = Math.Min(8, unassigned.Count);
            int targetHouses = (int)Math.Round(unassigned.Count / 14.0);
            if (targetHouses < minHouses) targetHouses = minHouses;
            if (targetHouses > maxHouses) targetHouses = maxHouses;

            // Step A: Pick seeds (seed 0 = Ruler at capital or closest fief to capital; rest via farthest-point sampling,
            // preferring well-connected interior fiefs so houses don't stall on 1-fief dead ends)
            var seeds = new List<int>(targetHouses);
            int rulerSeed = PickRulerSeed(world, kingdom.capitalFiefId, unassigned);
            seeds.Add(rulerSeed);
            unassigned.Remove(rulerSeed);

            while (seeds.Count < targetHouses && unassigned.Count > 0)
            {
                int farthestId = -1;
                float bestScore = -1f;

                foreach (int candId in unassigned)
                {
                    CongiaFiefDef cf = fiefDefsById[candId];
                    float minDistSq = float.MaxValue;
                    for (int s = 0; s < seeds.Count; s++)
                    {
                        CongiaFiefDef sf = fiefDefsById[seeds[s]];
                        float dx = cf.worldX - sf.worldX;
                        float dy = cf.worldY - sf.worldY;
                        float d2 = dx * dx + dy * dy;
                        if (d2 < minDistSq) minDistSq = d2;
                    }

                    int sameKingdomDeg = CountSameKingdomNeighbors(cf, fiefDefsById);
                    float connectivityMult = sameKingdomDeg >= 2 ? 1.0f : (sameKingdomDeg == 1 ? 0.55f : 0.25f);
                    float score = (float)Math.Sqrt(minDistSq) * connectivityMult;

                    if (score > bestScore || (Math.Abs(score - bestScore) < 0.0001f && candId < farthestId))
                    {
                        bestScore = score;
                        farthestId = candId;
                    }
                }

                if (farthestId < 0) break;
                seeds.Add(farthestId);
                unassigned.Remove(farthestId);
            }

            // Step B: Balanced smallest-cluster-first BFS flood-fill over kingdom-internal neighbors
            int houseCount = seeds.Count;
            var clusters = new List<List<int>>(houseCount);
            var landQueues = new List<Queue<int>>(houseCount);
            var seaQueues = new List<Queue<int>>(houseCount);

            for (int h = 0; h < houseCount; h++)
            {
                int seedId = seeds[h];
                clusters.Add(new List<int> { seedId });
                var lq = new Queue<int>();
                var sq = new Queue<int>();
                lq.Enqueue(seedId);
                sq.Enqueue(seedId);
                landQueues.Add(lq);
                seaQueues.Add(sq);
            }

            // Always grow the smallest cluster that still has an unclaimed land neighbor (then sea neighbor)
            var order = new int[houseCount];
            for (int h = 0; h < houseCount; h++) order[h] = h;

            while (unassigned.Count > 0)
            {
                Array.Sort(order, (a, b) =>
                {
                    int cmp = clusters[a].Count.CompareTo(clusters[b].Count);
                    return cmp != 0 ? cmp : a.CompareTo(b);
                });

                bool claimedAny = false;
                for (int idx = 0; idx < houseCount && unassigned.Count > 0; idx++)
                {
                    int h = order[idx];
                    if (TryClaimNeighborFromQueue(landQueues[h], fiefDefsById, unassigned, clusters[h], seaQueues[h], useSea: false))
                    {
                        claimedAny = true;
                        break; // Re-sort so smallest cluster always expands next
                    }
                }

                if (claimedAny) continue;

                // Try sea neighbors across smallest clusters
                for (int idx = 0; idx < houseCount && unassigned.Count > 0; idx++)
                {
                    int h = order[idx];
                    if (TryClaimNeighborFromQueue(seaQueues[h], fiefDefsById, unassigned, clusters[h], landQueues[h], useSea: true))
                    {
                        claimedAny = true;
                        break;
                    }
                }

                if (!claimedAny) break;
            }

            // Final fallback: assign any disconnected kingdom enclave fief to the geographically nearest cluster
            if (unassigned.Count > 0)
            {
                var leftovers = new List<int>(unassigned);
                leftovers.Sort();
                for (int i = 0; i < leftovers.Count; i++)
                {
                    int fid = leftovers[i];
                    CongiaFiefDef ff = fiefDefsById[fid];
                    int bestCluster = 0;
                    float bestScore = float.MaxValue;

                    for (int h = 0; h < houseCount; h++)
                    {
                        float minDistSq = float.MaxValue;
                        for (int c = 0; c < clusters[h].Count; c++)
                        {
                            CongiaFiefDef cf = fiefDefsById[clusters[h][c]];
                            float dx = ff.worldX - cf.worldX;
                            float dy = ff.worldY - cf.worldY;
                            float d2 = dx * dx + dy * dy;
                            if (d2 < minDistSq) minDistSq = d2;
                        }

                        float sizePenalty = clusters[h].Count * 3.5f;
                        float totalScore = (float)Math.Sqrt(minDistSq) + sizePenalty;
                        if (totalScore < bestScore)
                        {
                            bestScore = totalScore;
                            bestCluster = h;
                        }
                    }

                    clusters[bestCluster].Add(fid);
                    unassigned.Remove(fid);
                }
            }

            // Step C: Instantiate Ruler (cluster 0) + AI Noble Houses (clusters 1..houseCount-1)
            string culture = kDef != null ? kDef.cultureName : string.Empty;
            var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int h = 0; h < houseCount; h++)
            {
                bool isRuler = (h == 0);
                List<int> ownedIds = clusters[h];
                int lordId = nextLordId++;

                PickCultureNameAndHouse(culture, kingdom.id, h, isRuler, rng, usedNames, out string lName, out string hName);

                int seatFiefId = PickBestSeatFief(ownedIds, fiefDefsById, isRuler ? kingdom.capitalFiefId : -1);
                CongiaFiefDef seatDef = fiefDefsById[seatFiefId];
                NobleRank rank = BuildingDatabase.GetRankForFiefCount(ownedIds.Count, isRuler);

                var lord = new LordState
                {
                    id = lordId,
                    name = lName,
                    houseName = hName,
                    bannerColorHex = isRuler ? kingdom.colorHex : HeraldicPalette[(lordId + kingdom.id * 3) % HeraldicPalette.Length],
                    kingdomId = kingdom.id,
                    isPlayer = false,
                    isRuler = isRuler,
                    rank = rank,
                    personality = PickPersonality(kingdom.politicalSystem, isRuler, rng),
                    gold = isRuler ? (1900f + rng.Next(0, 600)) : (650f + ownedIds.Count * 135f + rng.Next(0, 220)),
                    influence = isRuler ? (65f + rng.Next(0, 25)) : (18f + ownedIds.Count * 5f + rng.Next(0, 12)),
                    renown = isRuler ? (55f + rng.Next(0, 25)) : (12f + ownedIds.Count * 4f + rng.Next(0, 14)),
                    imperialMerit = isRuler ? 60f : (8f + ownedIds.Count * 3f + rng.Next(0, 10)),
                    factionId = -1,
                    profile = CharacterSystem.CreateRandomProfile(state.GetCalendar(), rng, isRuler)
                };

                int squadCount = isRuler
                    ? Math.Min(BuildingDatabase.GetRankSquadCap(rank), 9)
                    : Math.Min(BuildingDatabase.GetRankSquadCap(rank), Math.Max(6, Math.Min(9, 5 + ownedIds.Count / 4)));

                lord.army = BuildCultureWarhost(
                    kingdom.id,
                    kingdom.politicalSystem,
                    culture,
                    seatDef,
                    squadCount,
                    isRuler ? $"{kingdom.name} Royal Guard" : $"{hName} Retinue");

                state.lords.Add(lord);

                if (isRuler)
                    kingdom.rulerLordId = lord.id;

                for (int c = 0; c < ownedIds.Count; c++)
                {
                    FiefState fs = state.GetFief(ownedIds[c]);
                    if (fs != null)
                    {
                        fs.ownerLordId = lord.id;
                        fs.ownerKingdomId = kingdom.id;
                    }
                }
            }
        }

        private static bool TryClaimNeighborFromQueue(
            Queue<int> queue,
            Dictionary<int, CongiaFiefDef> kingdomFiefs,
            HashSet<int> unassigned,
            List<int> cluster,
            Queue<int> secondaryQueue,
            bool useSea)
        {
            while (queue.Count > 0)
            {
                int curId = queue.Peek();
                if (!kingdomFiefs.TryGetValue(curId, out CongiaFiefDef curDef))
                {
                    queue.Dequeue();
                    continue;
                }

                // Prefer roadNeighbors, then landNeighbors (or seaNeighbors when useSea)
                int claimed = -1;
                if (!useSea)
                {
                    claimed = FindFirstUnassigned(curDef.roadNeighbors, unassigned);
                    if (claimed < 0) claimed = FindFirstUnassigned(curDef.landNeighbors, unassigned);
                }
                else
                {
                    claimed = FindFirstUnassigned(curDef.seaNeighbors, unassigned);
                }

                if (claimed >= 0)
                {
                    unassigned.Remove(claimed);
                    cluster.Add(claimed);
                    queue.Enqueue(claimed);
                    secondaryQueue.Enqueue(claimed);
                    return true;
                }

                // No more unclaimed neighbors from curId
                queue.Dequeue();
            }

            return false;
        }

        private static int CountSameKingdomNeighbors(CongiaFiefDef f, Dictionary<int, CongiaFiefDef> kingdomFiefs)
        {
            if (f == null) return 0;
            int count = 0;
            if (f.landNeighbors != null)
            {
                for (int i = 0; i < f.landNeighbors.Length; i++)
                {
                    if (kingdomFiefs.ContainsKey(f.landNeighbors[i])) count++;
                }
            }
            if (f.seaNeighbors != null)
            {
                for (int i = 0; i < f.seaNeighbors.Length; i++)
                {
                    if (kingdomFiefs.ContainsKey(f.seaNeighbors[i])) count++;
                }
            }
            return count;
        }

        private static int FindFirstUnassigned(int[] neighbors, HashSet<int> unassigned)
        {
            if (neighbors == null) return -1;
            for (int i = 0; i < neighbors.Length; i++)
            {
                if (unassigned.Contains(neighbors[i]))
                    return neighbors[i];
            }
            return -1;
        }

        private static int PickRulerSeed(CongiaWorldBlueprint world, int capitalFiefId, HashSet<int> unassigned)
        {
            if (unassigned.Contains(capitalFiefId))
                return capitalFiefId;

            CongiaFiefDef cap = world.GetFief(capitalFiefId);
            int bestId = -1;
            float bestDistSq = float.MaxValue;
            foreach (int id in unassigned)
            {
                CongiaFiefDef fd = world.GetFief(id);
                if (cap == null || fd == null)
                {
                    if (bestId < 0 || id < bestId) bestId = id;
                    continue;
                }
                float dx = fd.worldX - cap.worldX;
                float dy = fd.worldY - cap.worldY;
                float d2 = dx * dx + dy * dy;
                if (d2 < bestDistSq)
                {
                    bestDistSq = d2;
                    bestId = id;
                }
            }
            return bestId;
        }

        private static int PickBestSeatFief(List<int> ownedIds, Dictionary<int, CongiaFiefDef> defs, int preferredCapitalId)
        {
            if (preferredCapitalId > 0 && ownedIds.Contains(preferredCapitalId))
                return preferredCapitalId;

            int bestId = ownedIds[0];
            int bestScore = -1;
            for (int i = 0; i < ownedIds.Count; i++)
            {
                CongiaFiefDef fd = defs[ownedIds[i]];
                int tierScore = (int)fd.GetFiefTier() * 100000 + fd.population;
                if (tierScore > bestScore)
                {
                    bestScore = tierScore;
                    bestId = fd.id;
                }
            }
            return bestId;
        }

    }
}
