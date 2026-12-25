using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    public static partial class DiplomacyTradeSystem
    {
        // =========================================================================
        // 3. WARSCORE & PEACE TREATIES
        // =========================================================================

        public static float RecalculateWarscore(CampaignState state, CongiaWorldBlueprint world, WarState war)
        {
            if (state == null || war == null)
                return 0f;

            float battleScore = ClampFloat((war.attackerBattlesWon - war.defenderBattlesWon) * 6f, -40f, 40f);
            float occupationScore = 0f;

            if (state.fiefs != null)
            {
                for (int i = 0; i < state.fiefs.Count; i++)
                {
                    FiefState fief = state.fiefs[i];
                    if (fief == null || !fief.IsOccupied) continue;

                    float fiefValue = GetFiefWarscoreValue(fief.tier);
                    if (war.IsAttacker(fief.occupierKingdomId) && war.IsDefender(fief.ownerKingdomId))
                    {
                        occupationScore += fiefValue;
                    }
                    else if (war.IsDefender(fief.occupierKingdomId) && war.IsAttacker(fief.ownerKingdomId))
                    {
                        occupationScore -= fiefValue;
                    }
                }
            }

            float captiveScore = CaptivitySystem.ComputeCaptiveWarscoreForWar(state, war);
            war.warscore = (float)Math.Round(ClampFloat(battleScore + occupationScore + captiveScore, -100f, 100f), 1);
            return war.warscore;
        }

        public static float ComputePeaceTreatyCost(CampaignState state, CongiaWorldBlueprint world, PeaceTreatyDraft draft)
        {
            if (state == null || draft == null)
                return 0f;

            float totalCost = 0f;

            // Ceded fiefs: Village=8, Town=14, City=22, Capital=35 scaled by prosperity
            if (draft.cededFiefIds != null && draft.cededFiefIds.Count > 0)
            {
                var seenFiefs = new HashSet<int>();
                for (int i = 0; i < draft.cededFiefIds.Count; i++)
                {
                    int fid = draft.cededFiefIds[i];
                    if (!seenFiefs.Add(fid)) continue;

                    FiefState fief = state.GetFief(fid);
                    if (fief == null) continue;

                    float baseCost = GetFiefTreatyBaseCost(fief.tier);
                    float prospNorm = ClampFloat(fief.prosperity, 0f, 100f) / 100f;
                    float prospScale = 0.75f + prospNorm * 0.50f; // 0.75x at 0 prosperity, 1.00x at 50, 1.25x at 100
                    totalCost += baseCost * prospScale;
                }
            }

            // War reparations: reparationsPct * 100
            if (draft.reparationsPct > 0f)
            {
                float clampedPct = ClampFloat(draft.reparationsPct, 0f, 0.25f);
                totalCost += clampedPct * 100f;
            }

            // Tariff concession: +10
            if (draft.forceTariffConcession)
            {
                totalCost += 10f;
            }

            // Liberated vassals: +25 each
            if (draft.liberatedVassalKingdomIds != null && draft.liberatedVassalKingdomIds.Count > 0)
            {
                var seenVassals = new HashSet<int>();
                for (int i = 0; i < draft.liberatedVassalKingdomIds.Count; i++)
                {
                    int vid = draft.liberatedVassalKingdomIds[i];
                    if (vid <= 0 || !seenVassals.Add(vid)) continue;
                    KingdomState vk = state.GetKingdom(vid);
                    if (vk != null && vk.suzerainKingdomId > 0)
                    {
                        totalCost += 25f;
                    }
                }
            }

            // Truce-guarantee hostage ward: +12 WS
            PeaceTreatyCaptivityClause capClause = FindPendingCaptivityClause(state, draft.warId, draft.proposerKingdomId);
            if (capClause != null && capClause.demandedHostageCharId > 0)
            {
                totalCost += 12f;
            }

            return (float)Math.Round(totalCost, 1);
        }

        public static bool EvaluatePeaceAcceptance(
            CampaignState state,
            CongiaWorldBlueprint world,
            PeaceTreatyDraft draft,
            out float treatyCost,
            out float acceptanceScore)
        {
            treatyCost = 0f;
            acceptanceScore = -100f;

            if (state == null || draft == null)
                return false;

            WarState war = ResolveActiveWarForDraft(state, draft);
            if (war == null || !war.isActive)
                return false;

            RecalculateWarscore(state, world, war);
            treatyCost = ComputePeaceTreatyCost(state, world, draft);

            float proposerWarscore;
            if (war.IsAttacker(draft.proposerKingdomId))
                proposerWarscore = war.warscore;
            else if (war.IsDefender(draft.proposerKingdomId))
                proposerWarscore = -war.warscore;
            else
                return false;

            KingdomState targetKingdom = state.GetKingdom(draft.targetKingdomId);
            KingdomState proposerKingdom = state.GetKingdom(draft.proposerKingdomId);
            float targetExhaustion = targetKingdom != null ? ClampFloat(targetKingdom.warExhaustion, 0f, 100f) : 0f;
            float proposerExhaustion = proposerKingdom != null ? ClampFloat(proposerKingdom.warExhaustion, 0f, 100f) : 0f;

            LordState proposerRuler = proposerKingdom != null ? state.GetLord(proposerKingdom.rulerLordId) : null;
            float diploDealBonus = (CharacterSystem.GetDiplomacyDealChanceBonus(proposerRuler) * 100f) +
                                   (CharacterSystem.GetDiplomacyOpinionBonus(proposerRuler) * 0.5f);

            if (treatyCost <= 0.01f)
            {
                // White peace: readily accepted when both realms are exhausted or warscore is near even
                float whitePeaceScore = proposerWarscore + targetExhaustion * 0.5f + proposerExhaustion * 0.15f + 12f + diploDealBonus;
                acceptanceScore = (float)Math.Round(whitePeaceScore, 1);
                return acceptanceScore >= 0f;
            }

            float leverage = proposerWarscore + targetExhaustion * 0.5f + diploDealBonus;
            acceptanceScore = (float)Math.Round(leverage - treatyCost, 1);
            return acceptanceScore >= 0f;
        }

        public static bool ExecutePeaceTreaty(
            CampaignState state,
            CongiaWorldBlueprint world,
            PeaceTreatyDraft draft,
            Action<int, int, int> onFiefAnnexed,
            out List<int> annexedFiefIds,
            out string reason)
        {
            annexedFiefIds = new List<int>();
            reason = null;

            if (state == null || draft == null)
            {
                reason = "Invalid campaign state or peace treaty draft.";
                return false;
            }

            WarState war = ResolveActiveWarForDraft(state, draft);
            if (war == null || !war.isActive)
            {
                reason = "No active war found for this peace treaty.";
                return false;
            }

            int victorKingdomId = draft.proposerKingdomId;
            int loserKingdomId = draft.targetKingdomId;

            if (!war.InvolvesKingdom(victorKingdomId))
            {
                reason = "Proposing kingdom is not a belligerent in this war.";
                return false;
            }

            if (loserKingdomId <= 0 || !war.AreOpponents(victorKingdomId, loserKingdomId))
            {
                loserKingdomId = war.IsAttacker(victorKingdomId)
                    ? (war.defenderKingdomIds.Count > 0 ? war.defenderKingdomIds[0] : -1)
                    : (war.attackerKingdomIds.Count > 0 ? war.attackerKingdomIds[0] : -1);
            }

            KingdomState victor = state.GetKingdom(victorKingdomId);
            KingdomState loser = state.GetKingdom(loserKingdomId);
            if (victor == null || loser == null)
            {
                reason = "Belligerent kingdoms could not be resolved.";
                return false;
            }

            // 1. Transfer ceded fiefs (capturing occupyingLordId BEFORE clearing occupation!)
            var annexCallbacks = new List<(int fiefId, int kingdomId, int occupierLordId)>();
            var affectedKingdomIds = new HashSet<int>();
            var affectedLordIds = new HashSet<int>();

            if (draft.cededFiefIds != null && draft.cededFiefIds.Count > 0)
            {
                var seen = new HashSet<int>();
                for (int i = 0; i < draft.cededFiefIds.Count; i++)
                {
                    int fid = draft.cededFiefIds[i];
                    if (!seen.Add(fid)) continue;

                    FiefState fief = state.GetFief(fid);
                    if (fief == null) continue;
                    if (fief.ownerKingdomId == victorKingdomId) continue;
                    if (!war.AreOpponents(victorKingdomId, fief.ownerKingdomId)) continue;

                    // Capture occupyingLordId BEFORE clearing occupation
                    int capturedOccupierLordId = -1;
                    if (fief.occupierLordId > 0)
                    {
                        LordState occLord = state.GetLord(fief.occupierLordId);
                        if (occLord != null && occLord.kingdomId == victorKingdomId)
                        {
                            capturedOccupierLordId = fief.occupierLordId;
                        }
                    }

                    int previousKingdomId = fief.ownerKingdomId;
                    int previousLordId = fief.ownerLordId;
                    affectedKingdomIds.Add(previousKingdomId);
                    if (previousLordId > 0) affectedLordIds.Add(previousLordId);

                    fief.ownerKingdomId = victorKingdomId;
                    fief.ownerLordId = victor.rulerLordId; // Interim custodian; PoliticsSystem may immediately reassign/queue vote
                    fief.occupierKingdomId = -1;
                    fief.occupierLordId = -1;
                    ClearSiegeState(state, fief);
                    fief.loyalty = ClampFloat(fief.loyalty - 15f, 25f, 100f);
                    fief.garrisonStrength = Math.Max(30, Math.Min(fief.maxGarrison, Math.Max(fief.garrisonStrength, fief.maxGarrison / 4)));

                    annexedFiefIds.Add(fid);
                    annexCallbacks.Add((fid, victorKingdomId, capturedOccupierLordId));
                }
            }

            // Relocate capital if any losing kingdom lost its capital fief
            foreach (int kid in affectedKingdomIds)
            {
                KingdomState k = state.GetKingdom(kid);
                if (k == null) continue;
                FiefState cap = state.GetFief(k.capitalFiefId);
                if (cap == null || cap.ownerKingdomId != k.id)
                {
                    k.capitalFiefId = FindFallbackCapitalFiefId(state, k.id);
                }
            }

            // Refresh noble ranks for lords who lost fiefs
            foreach (int lid in affectedLordIds)
            {
                LordState l = state.GetLord(lid);
                if (l != null)
                {
                    int remaining = state.GetFiefsOwnedByLord(l.id).Count;
                    l.rank = BuildingDatabase.GetRankForFiefCount(remaining, l.isRuler);
                }
            }

            // 2. Clear all remaining war occupations & active sieges between belligerents of this war
            if (state.fiefs != null)
            {
                for (int i = 0; i < state.fiefs.Count; i++)
                {
                    FiefState fief = state.fiefs[i];
                    if (fief == null) continue;

                    if (fief.IsOccupied && war.AreOpponents(fief.ownerKingdomId, fief.occupierKingdomId))
                    {
                        fief.occupierKingdomId = -1;
                        fief.occupierLordId = -1;
                    }

                    if (fief.siege != null && fief.siege.active &&
                        war.AreOpponents(fief.ownerKingdomId, fief.siege.besiegingKingdomId))
                    {
                        ClearSiegeState(state, fief);
                    }
                }
            }

            // 3. Apply war reparations if stipulated
            int truceMonths = draft.truceMonths > 0 ? draft.truceMonths : DefaultTruceMonths;
            int truceDays = truceMonths * Calendar.DaysPerMonth;

            if (draft.reparationsPct > 0.001f)
            {
                int repMonths = draft.reparationsMonths > 0 ? draft.reparationsMonths : DefaultReparationsMonths;
                float clampedPct = ClampFloat(draft.reparationsPct, 0.01f, 0.25f);
                if (state.reparations == null) state.reparations = new List<ReparationState>();
                state.reparations.Add(new ReparationState
                {
                    payerKingdomId = loserKingdomId,
                    receiverKingdomId = victorKingdomId,
                    pct = clampedPct,
                    expiresOnDay = state.totalDays + repMonths * Calendar.DaysPerMonth
                });
            }

            // 4. Mark war inactive BEFORE checking whether pairs remain in other wars
            war.isActive = false;

            // 5. Restore peace relations, lift embargoes, apply optional tariff concession, add truces
            for (int a = 0; a < war.attackerKingdomIds.Count; a++)
            {
                int aid = war.attackerKingdomIds[a];
                KingdomState ka = state.GetKingdom(aid);
                if (ka == null) continue;

                for (int d = 0; d < war.defenderKingdomIds.Count; d++)
                {
                    int did = war.defenderKingdomIds[d];
                    KingdomState kd = state.GetKingdom(did);
                    if (kd == null) continue;

                    // Only restore peace if not still fighting in a separate active war
                    if (FindActiveWarBetween(state, aid, did) != null)
                        continue;

                    SetRelation(state, aid, did, DiplomaticStance.Neutral);

                    bool isPrimaryPair = (aid == victorKingdomId && did == loserKingdomId) ||
                                         (aid == loserKingdomId && did == victorKingdomId);

                    KingdomTradeDeal deal = GetOrCreateTradeDeal(state, aid, did);
                    if (draft.forceTariffConcession && isPrimaryPair)
                    {
                        ka.SetTariff(did, 0f, false);
                        kd.SetTariff(aid, 0f, false);
                        deal.isEmbargo = false;
                        deal.isTradePact = true;
                        deal.tariffRate = 0f;
                        deal.expiresOnDay = state.totalDays + truceDays;
                    }
                    else
                    {
                        ka.SetTariff(did, 0.10f, false);
                        kd.SetTariff(aid, 0.10f, false);
                        deal.isEmbargo = false;
                        deal.isTradePact = false;
                        deal.tariffRate = 0.10f;
                        deal.expiresOnDay = -1;
                    }

                    UpsertTruce(state, aid, did, state.totalDays + truceDays);
                }
            }

            // Ease war exhaustion slightly upon peace
            ReduceWarExhaustionForCoalition(state, war.attackerKingdomIds);
            ReduceWarExhaustionForCoalition(state, war.defenderKingdomIds);

            // 6. Liberate any selected vassal kingdoms
            var liberatedNames = new List<string>();
            if (draft.liberatedVassalKingdomIds != null && draft.liberatedVassalKingdomIds.Count > 0)
            {
                var seenVassals = new HashSet<int>();
                for (int i = 0; i < draft.liberatedVassalKingdomIds.Count; i++)
                {
                    int vid = draft.liberatedVassalKingdomIds[i];
                    if (vid <= 0 || !seenVassals.Add(vid)) continue;

                    KingdomState vassal = state.GetKingdom(vid);
                    if (vassal == null || vassal.suzerainKingdomId <= 0) continue;

                    int oldSuzerainId = vassal.suzerainKingdomId;
                    if (!war.AreOpponents(victorKingdomId, oldSuzerainId) && oldSuzerainId != loserKingdomId)
                        continue;

                    vassal.suzerainKingdomId = -1;
                    SetRelation(state, vassal.id, oldSuzerainId, DiplomaticStance.Neutral);
                    if (vassal.id != victorKingdomId)
                    {
                        SetRelation(state, vassal.id, victorKingdomId, DiplomaticStance.Friendly);
                    }
                    liberatedNames.Add(vassal.name);
                }
            }

            // 6b. Apply pending hostage ward / prisoner exchange clauses
            PeaceTreatyCaptivityClause capClause = FindPendingCaptivityClause(state, war.warId, victorKingdomId);
            if (capClause != null)
            {
                if (capClause.exchangeAllWarPrisoners)
                {
                    CaptivitySystem.ExchangeWarPrisoners(state, victorKingdomId, loserKingdomId);
                }
                if (capClause.demandedHostageCharId > 0)
                {
                    CaptivitySystem.CaptureNoble(state, capClause.demandedHostageCharId, victor.rulerLordId,
                        $"Peace of {war.name}", PrisonerCustodyMode.HonorableCustody,
                        isHostageWard: true, trucePartnerKingdomId: loserKingdomId,
                        truceExpiresOnDay: state.totalDays + truceDays, out _, out _);
                }
                ClearPendingCaptivityClause(state, war.warId, victorKingdomId);
            }

            // 7. Log Peace Treaty to chronicle
            var clauses = new List<string>();
            if (annexedFiefIds.Count > 0)
                clauses.Add($"{annexedFiefIds.Count} fief(s) ceded to {victor.name}");
            if (draft.reparationsPct > 0.001f)
                clauses.Add($"{Math.Round(ClampFloat(draft.reparationsPct, 0.01f, 0.25f) * 100f)}% war reparations");
            if (draft.forceTariffConcession)
                clauses.Add("0% tariff concession");
            if (liberatedNames.Count > 0)
                clauses.Add($"liberation of {string.Join(", ", liberatedNames)}");
            if (capClause != null && capClause.demandedHostageCharId > 0)
                clauses.Add("truce-guarantee hostage ward");
            if (capClause != null && capClause.exchangeAllWarPrisoners)
                clauses.Add("prisoner exchange");

            string clauseSummary = clauses.Count > 0 ? string.Join("; ", clauses) : "White Peace";
            string logText = $"Peace Treaty signed ending the {war.name}: {clauseSummary}. ({truceMonths}-month truce.)";
            state.AddLog("Diplomacy", logText, annexedFiefIds.Count > 0 ? annexedFiefIds[0] : victor.capitalFiefId);

            // 8. Invoke annexation callbacks after war state is cleanly finalized (preserving fief.warContributions!)
            for (int i = 0; i < annexCallbacks.Count; i++)
            {
                var item = annexCallbacks[i];
                onFiefAnnexed?.Invoke(item.fiefId, item.kingdomId, item.occupierLordId);
            }

            reason = logText;
            return true;
        }

        public static void SetPendingPeaceCaptivityClause(CampaignState state, int warId, int proposerKingdomId, int targetKingdomId, int demandedHostageCharId, bool exchangeAllWarPrisoners)
        {
            if (state?.dynasty == null || warId <= 0) return;
            if (state.dynasty.pendingPeaceClauses == null)
                state.dynasty.pendingPeaceClauses = new List<PeaceTreatyCaptivityClause>();
            ClearPendingCaptivityClause(state, warId, proposerKingdomId);
            if (demandedHostageCharId <= 0 && !exchangeAllWarPrisoners) return;
            state.dynasty.pendingPeaceClauses.Add(new PeaceTreatyCaptivityClause
            {
                warId = warId,
                proposerKingdomId = proposerKingdomId,
                targetKingdomId = targetKingdomId,
                demandedHostageCharId = demandedHostageCharId,
                exchangeAllWarPrisoners = exchangeAllWarPrisoners
            });
        }

        public static PeaceTreatyCaptivityClause FindPendingCaptivityClause(CampaignState state, int warId, int proposerKingdomId)
        {
            if (state?.dynasty?.pendingPeaceClauses == null || warId <= 0) return null;
            for (int i = 0; i < state.dynasty.pendingPeaceClauses.Count; i++)
            {
                PeaceTreatyCaptivityClause c = state.dynasty.pendingPeaceClauses[i];
                if (c != null && c.warId == warId && c.proposerKingdomId == proposerKingdomId)
                    return c;
            }
            return null;
        }

        public static void ClearPendingCaptivityClause(CampaignState state, int warId, int proposerKingdomId)
        {
            if (state?.dynasty?.pendingPeaceClauses == null) return;
            for (int i = state.dynasty.pendingPeaceClauses.Count - 1; i >= 0; i--)
            {
                PeaceTreatyCaptivityClause c = state.dynasty.pendingPeaceClauses[i];
                if (c == null || (c.warId == warId && c.proposerKingdomId == proposerKingdomId))
                    state.dynasty.pendingPeaceClauses.RemoveAt(i);
            }
        }
    }
}
