using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    public static partial class DiplomacyTradeSystem
    {
        // =========================================================================
        // 5. DAILY DIPLOMACY & AI TICK
        // =========================================================================

        public static void DailyTick(
            CampaignState state,
            CongiaWorldBlueprint world,
            Random rng,
            Action<int, int, int> onFiefAnnexed)
        {
            if (state == null || world == null)
                return;

            if (rng == null)
                rng = new Random(state.seed + state.totalDays * 17 + 1);

            // 1. Expire finished truces
            if (state.truces != null)
            {
                for (int i = state.truces.Count - 1; i >= 0; i--)
                {
                    TruceState t = state.truces[i];
                    if (t == null || t.expiresOnDay <= state.totalDays)
                    {
                        state.truces.RemoveAt(i);
                    }
                }
            }

            // 2. Expire finished reparations & collect monthly payments on day 1
            if (state.reparations != null)
            {
                for (int i = state.reparations.Count - 1; i >= 0; i--)
                {
                    ReparationState rep = state.reparations[i];
                    if (rep == null || rep.expiresOnDay <= state.totalDays)
                    {
                        state.reparations.RemoveAt(i);
                        continue;
                    }

                    if (state.day == 1 && state.totalDays > 0)
                    {
                        KingdomState payer = state.GetKingdom(rep.payerKingdomId);
                        KingdomState receiver = state.GetKingdom(rep.receiverKingdomId);
                        if (payer != null && receiver != null && payer.treasury > 10f)
                        {
                            int payerFiefCount = Math.Max(1, state.GetFiefsOwnedByKingdom(payer.id).Count);
                            float due = payerFiefCount * 14f * ClampFloat(rep.pct, 0.01f, 0.25f);
                            float paid = Math.Min(due, payer.treasury * 0.35f);
                            payer.treasury -= paid;
                            receiver.treasury += paid;
                        }
                    }
                }
            }

            // Expire fixed-duration tariff concessions / trade deals
            if (state.tradeDeals != null)
            {
                for (int i = 0; i < state.tradeDeals.Count; i++)
                {
                    KingdomTradeDeal deal = state.tradeDeals[i];
                    if (deal != null && deal.expiresOnDay > 0 && deal.expiresOnDay <= state.totalDays)
                    {
                        deal.expiresOnDay = -1;
                        if (deal.isTradePact && !deal.isEmbargo)
                        {
                            deal.isTradePact = false;
                            deal.tariffRate = 0.10f;
                            KingdomState ka = state.GetKingdom(deal.kingdomA);
                            KingdomState kb = state.GetKingdom(deal.kingdomB);
                            ka?.SetTariff(deal.kingdomB, 0.10f, false);
                            kb?.SetTariff(deal.kingdomA, 0.10f, false);
                        }
                    }
                }
            }

            // 3. Update active war warscores & war exhaustion across all kingdoms
            var kingdomsInWar = new HashSet<int>();
            if (state.wars != null)
            {
                for (int i = 0; i < state.wars.Count; i++)
                {
                    WarState war = state.wars[i];
                    if (war == null || !war.isActive) continue;

                    RecalculateWarscore(state, world, war);

                    for (int a = 0; a < war.attackerKingdomIds.Count; a++)
                    {
                        int kid = war.attackerKingdomIds[a];
                        kingdomsInWar.Add(kid);
                        ApplyDailyWarExhaustion(state, kid, war.warscore);
                    }
                    for (int d = 0; d < war.defenderKingdomIds.Count; d++)
                    {
                        int kid = war.defenderKingdomIds[d];
                        kingdomsInWar.Add(kid);
                        ApplyDailyWarExhaustion(state, kid, -war.warscore);
                    }
                }
            }

            if (state.kingdoms != null)
            {
                for (int i = 0; i < state.kingdoms.Count; i++)
                {
                    KingdomState k = state.kingdoms[i];
                    if (k != null && !kingdomsInWar.Contains(k.id) && k.warExhaustion > 0f)
                    {
                        k.warExhaustion = Math.Max(0f, k.warExhaustion - 0.35f);
                    }
                }
            }

            // 4. Refresh active trade charter profit estimates & cancel charters invalidated by war/embargo/loss of fief
            RefreshTradeCharters(state, world);
            CampaignIntelEngine.QueueTradePactMarketIntel(state, world);

            // 5. AI Kingdom Diplomacy cadence
            if (state.totalDays > 0 && state.totalDays % 7 == 0)
            {
                RunAiPeaceNegotiations(state, world, rng, onFiefAnnexed);
            }

            if (state.totalDays > 0 && state.totalDays % 14 == 0)
            {
                RunAiTradePacts(state, rng);
                RunAiRecruitmentDeals(state, rng);
            }

            if (state.totalDays >= 21 && state.totalDays % 21 == 0)
            {
                // Yield offensive war declarations to Autonomous Kingdom AI Director when active
                // so Consolidation Cooldowns, hidden postures, and war-chest gates stay authoritative.
                bool directorActive = KingdomAiRegistry.TryGet(state, out KingdomAiWorldState aiWs) &&
                                      aiWs != null && aiWs.initialized;
                if (!directorActive)
                {
                    RunAiWarDeclarations(state, world, rng);
                }
            }
        }

        // =========================================================================
        // INTERNAL HELPERS
        // =========================================================================

        private static void SetStanceWithOpinionFloor(KingdomState k, int otherKingdomId, DiplomaticStance stance)
        {
            KingdomRelationEntry existing = k.GetRelation(otherKingdomId);
            int op = existing != null ? existing.opinion : 0;

            switch (stance)
            {
                case DiplomaticStance.War:
                    op = Math.Min(op, -80);
                    break;
                case DiplomaticStance.Rival:
                    op = Math.Min(op, -45);
                    break;
                case DiplomaticStance.Suspicion:
                    op = Math.Min(op, -20);
                    break;
                case DiplomaticStance.Neutral:
                    if (op < -30) op = -10;
                    break;
                case DiplomaticStance.Friendly:
                    op = Math.Max(op, 35);
                    break;
                case DiplomaticStance.Ally:
                    op = Math.Max(op, 65);
                    break;
                case DiplomaticStance.Suzerain:
                case DiplomaticStance.Vassal:
                    op = Math.Max(op, 25);
                    break;
            }

            k.SetRelation(otherKingdomId, stance, op);
        }

        private static float GetDefaultTariffForStance(DiplomaticStance stance)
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

        private static void PullVassalsIntoCoalition(CampaignState state, List<int> coalition, List<int> opposing)
        {
            if (state.kingdoms == null) return;
            bool added = true;
            while (added)
            {
                added = false;
                for (int i = 0; i < state.kingdoms.Count; i++)
                {
                    KingdomState k = state.kingdoms[i];
                    if (k == null || coalition.Contains(k.id) || opposing.Contains(k.id)) continue;
                    if (k.suzerainKingdomId > 0 && coalition.Contains(k.suzerainKingdomId))
                    {
                        coalition.Add(k.id);
                        added = true;
                    }
                }
            }
        }

        private static void AddUnique(List<int> list, int id)
        {
            if (id > 0 && !list.Contains(id))
                list.Add(id);
        }

        private static string JoinKingdomNames(CampaignState state, List<int> ids)
        {
            var names = new List<string>(ids.Count);
            for (int i = 0; i < ids.Count; i++)
            {
                KingdomState k = state.GetKingdom(ids[i]);
                names.Add(k != null ? k.name : $"Kingdom {ids[i]}");
            }
            return string.Join(", ", names);
        }

        private static float GetFiefWarscoreValue(FiefTier tier)
        {
            switch (tier)
            {
                case FiefTier.Capital: return 20f;
                case FiefTier.City: return 10f;
                case FiefTier.Town: return 6f;
                default: return 3f;
            }
        }

        private static float GetFiefTreatyBaseCost(FiefTier tier)
        {
            switch (tier)
            {
                case FiefTier.Capital: return 35f;
                case FiefTier.City: return 22f;
                case FiefTier.Town: return 14f;
                default: return 8f;
            }
        }

        private static WarState ResolveActiveWarForDraft(CampaignState state, PeaceTreatyDraft draft)
        {
            if (state == null || state.wars == null || draft == null)
                return null;

            if (draft.warId > 0)
            {
                for (int i = 0; i < state.wars.Count; i++)
                {
                    WarState w = state.wars[i];
                    if (w != null && w.warId == draft.warId)
                        return w;
                }
            }

            return FindActiveWarBetween(state, draft.proposerKingdomId, draft.targetKingdomId);
        }

        private static KingdomTradeDeal GetOrCreateTradeDeal(CampaignState state, int kingdomA, int kingdomB)
        {
            KingdomTradeDeal deal = state.GetTradeDeal(kingdomA, kingdomB);
            if (deal != null) return deal;

            if (state.tradeDeals == null) state.tradeDeals = new List<KingdomTradeDeal>();
            deal = new KingdomTradeDeal
            {
                kingdomA = Math.Min(kingdomA, kingdomB),
                kingdomB = Math.Max(kingdomA, kingdomB),
                isTradePact = false,
                isEmbargo = false,
                tariffRate = 0.10f,
                expiresOnDay = -1
            };
            state.tradeDeals.Add(deal);
            return deal;
        }

        private static void UpsertTruce(CampaignState state, int kingdomA, int kingdomB, int expiresOnDay)
        {
            if (state.truces == null) state.truces = new List<TruceState>();
            for (int i = 0; i < state.truces.Count; i++)
            {
                TruceState existing = state.truces[i];
                if (existing != null && existing.Matches(kingdomA, kingdomB))
                {
                    if (expiresOnDay > existing.expiresOnDay)
                        existing.expiresOnDay = expiresOnDay;
                    return;
                }
            }

            state.truces.Add(new TruceState
            {
                kingdomA = Math.Min(kingdomA, kingdomB),
                kingdomB = Math.Max(kingdomA, kingdomB),
                expiresOnDay = expiresOnDay
            });
        }

        private static void ClearSiegeState(CampaignState state, FiefState fief)
        {
            if (fief == null || fief.siege == null) return;
            if (fief.siege.besiegingArmyLordId > 0)
            {
                LordState besieger = state.GetLord(fief.siege.besiegingArmyLordId);
                if (besieger != null && besieger.army != null && besieger.army.currentFiefId == fief.fiefId)
                {
                    besieger.army.isInSiege = false;
                }
            }
            fief.siege.active = false;
            fief.siege.besiegingArmyLordId = -1;
            fief.siege.besiegingKingdomId = -1;
            fief.siege.daysBesieged = 0;
            fief.siege.siegeProgress = 0f;
            fief.siege.wallIntegrity = 100f;
        }

        private static int FindFallbackCapitalFiefId(CampaignState state, int kingdomId)
        {
            List<FiefState> owned = state.GetFiefsOwnedByKingdom(kingdomId);
            if (owned.Count == 0) return -1;

            FiefState best = owned[0];
            int bestScore = (int)best.tier * 1000000 + best.population;
            for (int i = 1; i < owned.Count; i++)
            {
                int score = (int)owned[i].tier * 1000000 + owned[i].population;
                if (score > bestScore)
                {
                    bestScore = score;
                    best = owned[i];
                }
            }
            return best.fiefId;
        }

        private static void ReduceWarExhaustionForCoalition(CampaignState state, List<int> kingdomIds)
        {
            if (kingdomIds == null) return;
            for (int i = 0; i < kingdomIds.Count; i++)
            {
                KingdomState k = state.GetKingdom(kingdomIds[i]);
                if (k != null)
                {
                    k.warExhaustion = (float)Math.Round(k.warExhaustion * 0.65f, 1);
                }
            }
        }

        private static void ApplyDailyWarExhaustion(CampaignState state, int kingdomId, float sideWarscore)
        {
            KingdomState k = state.GetKingdom(kingdomId);
            if (k == null) return;

            float delta = 0.18f;
            if (sideWarscore < -15f)
                delta += 0.14f;
            else if (sideWarscore < 0f)
                delta += 0.06f;

            List<FiefState> owned = state.GetFiefsOwnedByKingdom(kingdomId);
            if (owned.Count > 0)
            {
                int occupiedCount = 0;
                for (int i = 0; i < owned.Count; i++)
                {
                    if (owned[i].IsOccupied) occupiedCount++;
                }
                delta += ((float)occupiedCount / owned.Count) * 0.45f;
            }

            k.warExhaustion = ClampFloat(k.warExhaustion + delta, 0f, 100f);
        }

        private static void RefreshTradeCharters(CampaignState state, CongiaWorldBlueprint world)
        {
            if (state.tradeCharters == null) return;

            for (int i = 0; i < state.tradeCharters.Count; i++)
            {
                LordTradeCharter c = state.tradeCharters[i];
                if (c == null || !c.isActive) continue;

                FiefState src = state.GetFief(c.sourceFiefId);
                if (src == null || src.ownerLordId != c.lordId)
                {
                    c.isActive = false;
                    c.monthlyProfitEstimate = 0f;
                    continue;
                }

                CongiaMarketDef market = world.GetMarket(c.targetMarketId);
                if (market != null)
                {
                    FiefState mf = state.GetFief(market.centerFiefId);
                    if (mf != null) c.targetKingdomId = mf.EffectiveControllerKingdomId;
                }

                float profit = EstimateCharterProfit(state, world, c.sourceFiefId, c.targetMarketId, c.goodId, out _, out bool blocked, out _);
                if (blocked)
                {
                    c.monthlyProfitEstimate = 0f;
                    if (AreAtWar(state, src.EffectiveControllerKingdomId, c.targetKingdomId))
                    {
                        c.isActive = false;
                    }
                    else
                    {
                        GetEffectiveTariff(state, src.EffectiveControllerKingdomId, c.targetKingdomId, out bool emb);
                        if (emb) c.isActive = false;
                    }
                }
                else
                {
                    c.monthlyProfitEstimate = profit;
                }
            }
        }

        private static void RunAiPeaceNegotiations(
            CampaignState state,
            CongiaWorldBlueprint world,
            Random rng,
            Action<int, int, int> onFiefAnnexed)
        {
            if (state.wars == null || state.wars.Count == 0) return;

            for (int i = 0; i < state.wars.Count; i++)
            {
                WarState war = state.wars[i];
                if (war == null || !war.isActive) continue;
                if (war.attackerKingdomIds.Count == 0 || war.defenderKingdomIds.Count == 0) continue;

                int atkLeaderId = war.attackerKingdomIds[0];
                int defLeaderId = war.defenderKingdomIds[0];
                KingdomState atkLeader = state.GetKingdom(atkLeaderId);
                KingdomState defLeader = state.GetKingdom(defLeaderId);
                if (atkLeader == null || defLeader == null) continue;

                // Never auto-settle wars if the player directly rules either war leader
                LordState atkRuler = state.GetLord(atkLeader.rulerLordId);
                LordState defRuler = state.GetLord(defLeader.rulerLordId);
                if ((atkRuler != null && atkRuler.isPlayer) || (defRuler != null && defRuler.isPlayer))
                    continue;

                float absWs = Math.Abs(war.warscore);
                bool decisive = absWs >= 55f;
                bool bothExhausted = atkLeader.warExhaustion >= 42f && defLeader.warExhaustion >= 42f;
                bool oneExhaustedAndLosing =
                    (war.warscore >= 25f && defLeader.warExhaustion >= 32f) ||
                    (war.warscore <= -25f && atkLeader.warExhaustion >= 32f);
                bool deepStalemate = atkLeader.warExhaustion >= 65f || defLeader.warExhaustion >= 65f;

                if (!decisive && !bothExhausted && !oneExhaustedAndLosing && !deepStalemate)
                    continue;

                // Slight randomness so peace doesn't trigger identically on the same day every war
                if (!decisive && rng.NextDouble() > 0.45)
                    continue;

                bool attackerWinning = war.warscore >= 0f;
                int proposerId = attackerWinning ? atkLeaderId : defLeaderId;
                int targetId = attackerWinning ? defLeaderId : atkLeaderId;
                KingdomState targetK = state.GetKingdom(targetId);

                var draft = new PeaceTreatyDraft
                {
                    warId = war.warId,
                    proposerKingdomId = proposerId,
                    targetKingdomId = targetId,
                    truceMonths = DefaultTruceMonths
                };

                float proposerWs = attackerWinning ? war.warscore : -war.warscore;
                float budget = Math.Max(0f, proposerWs + (targetK != null ? targetK.warExhaustion * 0.5f : 0f) - 4f);

                // If ahead meaningfully, demand up to 3 occupied enemy fiefs within budget
                if (proposerWs >= 14f && state.fiefs != null)
                {
                    var occupiedEnemyFiefs = new List<FiefState>();
                    for (int f = 0; f < state.fiefs.Count; f++)
                    {
                        FiefState fs = state.fiefs[f];
                        if (fs != null && fs.IsOccupied &&
                            fs.occupierKingdomId == proposerId &&
                            war.AreOpponents(proposerId, fs.ownerKingdomId))
                        {
                            occupiedEnemyFiefs.Add(fs);
                        }
                    }

                    // Prefer lower-cost or frontier occupied fiefs so deals fit cleanly
                    occupiedEnemyFiefs.Sort((a, b) => ((int)b.tier).CompareTo((int)a.tier));

                    float used = 0f;
                    for (int f = 0; f < occupiedEnemyFiefs.Count && draft.cededFiefIds.Count < 3; f++)
                    {
                        FiefState cand = occupiedEnemyFiefs[f];
                        // Avoid annexing the very last fief of a major kingdom unless total collapse
                        if (state.GetFiefsOwnedByKingdom(cand.ownerKingdomId).Count - draft.cededFiefIds.Count <= 1 && proposerWs < 85f)
                            continue;

                        float fCost = GetFiefTreatyBaseCost(cand.tier) * (0.75f + (ClampFloat(cand.prosperity, 0f, 100f) / 100f) * 0.50f);
                        if (used + fCost <= budget)
                        {
                            draft.cededFiefIds.Add(cand.fiefId);
                            used += fCost;
                        }
                    }

                    if (proposerWs >= 25f && used + 10f <= budget)
                    {
                        draft.reparationsPct = 0.10f;
                        draft.reparationsMonths = DefaultReparationsMonths;
                        used += 10f;
                    }
                    if (proposerWs >= 35f && used + 10f <= budget)
                    {
                        draft.forceTariffConcession = true;
                    }
                }

                if (EvaluatePeaceAcceptance(state, world, draft, out _, out _))
                {
                    ExecutePeaceTreaty(state, world, draft, onFiefAnnexed, out _, out _);
                }
            }
        }

        private static void RunAiTradePacts(CampaignState state, Random rng)
        {
            if (state.kingdoms == null || state.kingdoms.Count < 2) return;

            for (int i = 0; i < state.kingdoms.Count; i++)
            {
                KingdomState ka = state.kingdoms[i];
                if (ka == null) continue;
                LordState ra = state.GetLord(ka.rulerLordId);
                if (ra != null && ra.isPlayer) continue;

                for (int j = i + 1; j < state.kingdoms.Count; j++)
                {
                    KingdomState kb = state.kingdoms[j];
                    if (kb == null) continue;
                    LordState rb = state.GetLord(kb.rulerLordId);
                    if (rb != null && rb.isPlayer) continue;

                    if (AreAtWar(state, ka.id, kb.id)) continue;

                    KingdomTradeDeal deal = state.GetTradeDeal(ka.id, kb.id);
                    if (deal != null && (deal.isTradePact || deal.isEmbargo)) continue;

                    DiplomaticStance stance = GetRelation(state, ka.id, kb.id);
                    bool friendlyEnough = stance == DiplomaticStance.Friendly ||
                                          stance == DiplomaticStance.Ally ||
                                          stance == DiplomaticStance.Suzerain ||
                                          stance == DiplomaticStance.Vassal;
                    bool merchantOpportunity = stance == DiplomaticStance.Neutral &&
                                               (ka.politicalSystem == PoliticalSystemType.MerchantRepublic ||
                                                kb.politicalSystem == PoliticalSystemType.MerchantRepublic);

                    if (!friendlyEnough && !merchantOpportunity) continue;

                    double chance = (ka.politicalSystem == PoliticalSystemType.MerchantRepublic ||
                                     kb.politicalSystem == PoliticalSystemType.MerchantRepublic) ? 0.35 : 0.16;
                    chance += CharacterSystem.GetDiplomacyDealChanceBonus(ra) * 0.5 +
                              CharacterSystem.GetDiplomacyDealChanceBonus(rb) * 0.5;
                    chance = Math.Max(0.05, Math.Min(0.85, chance));

                    if (rng.NextDouble() < chance)
                    {
                        SignKingdomTradePact(state, ka.id, kb.id, out _);
                        return; // At most one AI trade pact signed per biweekly cycle
                    }
                }
            }
        }

        private static void RunAiRecruitmentDeals(CampaignState state, Random rng)
        {
            if (state.kingdoms == null || state.kingdoms.Count < 2) return;

            for (int i = 0; i < state.kingdoms.Count; i++)
            {
                KingdomState ka = state.kingdoms[i];
                if (ka == null) continue;
                LordState ra = state.GetLord(ka.rulerLordId);
                if (ra != null && ra.isPlayer) continue;

                for (int j = i + 1; j < state.kingdoms.Count; j++)
                {
                    KingdomState kb = state.kingdoms[j];
                    if (kb == null) continue;
                    LordState rb = state.GetLord(kb.rulerLordId);
                    if (rb != null && rb.isPlayer) continue;

                    if (AreAtWar(state, ka.id, kb.id) || HasActiveEmbargo(state, ka.id, kb.id)) continue;

                    KingdomTradeDeal deal = state.GetTradeDeal(ka.id, kb.id);
                    if (deal != null && (deal.isRecruitmentPact || deal.isEmbargo)) continue;

                    DiplomaticStance stance = GetRelation(state, ka.id, kb.id);
                    if (stance != DiplomaticStance.Friendly) continue;

                    bool warlike = (ra != null && ra.personality == LordPersonality.Warlike) ||
                                   (rb != null && rb.personality == LordPersonality.Warlike);
                    double chance = warlike ? 0.30 : 0.16;

                    if (rng.NextDouble() < chance)
                    {
                        SignRecruitmentDeal(state, ka.id, kb.id, out _);
                        return; // At most one AI recruitment deal signed per biweekly cycle
                    }
                }
            }
        }

        private static void RunAiWarDeclarations(CampaignState state, CongiaWorldBlueprint world, Random rng)
        {
            if (state.kingdoms == null || state.kingdoms.Count < 2) return;

            int activeWars = 0;
            if (state.wars != null)
            {
                for (int i = 0; i < state.wars.Count; i++)
                {
                    if (state.wars[i] != null && state.wars[i].isActive) activeWars++;
                }
            }
            if (activeWars >= MaxSimultaneousAiWars) return;

            for (int i = 0; i < state.kingdoms.Count; i++)
            {
                KingdomState attacker = state.kingdoms[i];
                if (attacker == null || attacker.suzerainKingdomId > 0) continue; // Vassals don't launch independent foreign wars
                if (attacker.warExhaustion > 15f) continue;
                if (GetActiveWarsForKingdom(state, attacker.id).Count > 0) continue;

                LordState ruler = state.GetLord(attacker.rulerLordId);
                if (ruler == null || ruler.isPlayer) continue;

                List<FiefState> attackerFiefs = state.GetFiefsOwnedByKingdom(attacker.id);
                if (attackerFiefs.Count < 4) continue;

                double aggression = 0.06;
                if (ruler.personality == LordPersonality.Warlike) aggression = 0.18;
                else if (ruler.personality == LordPersonality.Ambitious) aggression = 0.13;
                else if (ruler.personality == LordPersonality.Cautious || ruler.personality == LordPersonality.Mercantile) aggression = 0.03;

                if (rng.NextDouble() > aggression) continue;

                // Pick a hostile neighboring Rival/Suspicion kingdom with no active truce
                int bestTargetId = -1;
                float bestScore = float.MinValue;

                for (int j = 0; j < state.kingdoms.Count; j++)
                {
                    KingdomState target = state.kingdoms[j];
                    if (target == null || target.id == attacker.id) continue;
                    if (AreAtWar(state, attacker.id, target.id)) continue;
                    if (HasActiveTruce(state, attacker.id, target.id)) continue;

                    DiplomaticStance stance = GetRelation(state, attacker.id, target.id);
                    if (stance != DiplomaticStance.Rival && stance != DiplomaticStance.Suspicion) continue;
                    if (!KingdomsShareBorder(state, world, attacker.id, target.id)) continue;

                    int targetFiefCount = state.GetFiefsOwnedByKingdom(target.id).Count;
                    if (targetFiefCount <= 0) continue;

                    float score = (stance == DiplomaticStance.Rival ? 25f : 10f)
                                  + (attackerFiefs.Count - targetFiefCount) * 0.4f
                                  + (GetActiveWarsForKingdom(state, target.id).Count > 0 ? 18f : 0f)
                                  + (float)rng.NextDouble() * 8f;

                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestTargetId = target.id;
                    }
                }

                if (bestTargetId > 0)
                {
                    if (DeclareWar(state, world, attacker.id, bestTargetId, null, out _, out _))
                        return;
                }
            }
        }

        private static bool KingdomsShareBorder(CampaignState state, CongiaWorldBlueprint world, int kingdomA, int kingdomB)
        {
            if (state.fiefs == null) return false;
            for (int i = 0; i < state.fiefs.Count; i++)
            {
                FiefState f = state.fiefs[i];
                if (f == null || f.ownerKingdomId != kingdomA) continue;

                CongiaFiefDef def = world.GetFief(f.fiefId);
                if (def == null) continue;

                if (HasNeighborOwnedBy(state, def.landNeighbors, kingdomB) ||
                    HasNeighborOwnedBy(state, def.seaNeighbors, kingdomB))
                {
                    return true;
                }
            }
            return false;
        }

        private static bool HasNeighborOwnedBy(CampaignState state, int[] neighbors, int targetKingdomId)
        {
            if (neighbors == null) return false;
            for (int i = 0; i < neighbors.Length; i++)
            {
                FiefState nb = state.GetFief(neighbors[i]);
                if (nb != null && nb.ownerKingdomId == targetKingdomId)
                    return true;
            }
            return false;
        }

        private static bool ContainsInt(int[] arr, int value)
        {
            if (arr == null) return false;
            for (int i = 0; i < arr.Length; i++)
            {
                if (arr[i] == value) return true;
            }
            return false;
        }

        private static float ClampFloat(float v, float min, float max)
        {
            if (v < min) return min;
            if (v > max) return max;
            return v;
        }
    }
}
