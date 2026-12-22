using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    /// <summary>
    /// Pure-C# (ECall-free) diplomacy, warfare, warscore, peace-treaty, and two-tier trade simulation.
    /// Manages kingdom-to-kingdom relations (including asymmetric Suzerain/Vassal ties), call-to-arms coalitions,
    /// tariffs/embargoes/trade pacts, personal lord trade charters, and daily AI diplomatic decisions.
    /// </summary>
    public static class DiplomacyTradeSystem
    {
        public const float CharterSetupFee = 120f;
        public const int DefaultTruceMonths = 24;
        public const int DefaultReparationsMonths = 24;
        public const int MaxSimultaneousAiWars = 2;

        // =========================================================================
        // 1. DIPLOMATIC RELATIONS & TARIFFS
        // =========================================================================

        public static DiplomaticStance GetRelation(CampaignState state, int kingdomA, int kingdomB)
        {
            if (state == null || kingdomA <= 0 || kingdomB <= 0)
                return DiplomaticStance.Neutral;
            if (kingdomA == kingdomB)
                return DiplomaticStance.Ally;

            KingdomState ka = state.GetKingdom(kingdomA);
            return ka != null ? ka.GetStance(kingdomB) : DiplomaticStance.Neutral;
        }

        /// <summary>
        /// Sets the diplomatic stance between kingdomA and kingdomB.
        /// Symmetric for War/Neutral/Friendly/Ally/Rival/Suspicion;
        /// Asymmetric for Suzerain (A is suzerain of B -> B is Vassal of A) and Vassal (A is vassal of B -> B is Suzerain of A).
        /// </summary>
        public static void SetRelation(CampaignState state, int kingdomA, int kingdomB, DiplomaticStance stance)
        {
            if (state == null || kingdomA <= 0 || kingdomB <= 0 || kingdomA == kingdomB)
                return;

            KingdomState ka = state.GetKingdom(kingdomA);
            KingdomState kb = state.GetKingdom(kingdomB);
            if (ka == null || kb == null)
                return;

            if (stance == DiplomaticStance.Suzerain)
            {
                // kingdomA becomes suzerain of kingdomB
                if (ka.suzerainKingdomId == kingdomB) ka.suzerainKingdomId = -1;
                kb.suzerainKingdomId = kingdomA;
                SetStanceWithOpinionFloor(ka, kingdomB, DiplomaticStance.Suzerain);
                SetStanceWithOpinionFloor(kb, kingdomA, DiplomaticStance.Vassal);
                return;
            }

            if (stance == DiplomaticStance.Vassal)
            {
                // kingdomA becomes vassal of kingdomB
                if (kb.suzerainKingdomId == kingdomA) kb.suzerainKingdomId = -1;
                ka.suzerainKingdomId = kingdomB;
                SetStanceWithOpinionFloor(ka, kingdomB, DiplomaticStance.Vassal);
                SetStanceWithOpinionFloor(kb, kingdomA, DiplomaticStance.Suzerain);
                return;
            }

            // Symmetric stance: clear any suzerainty link between these two kingdoms
            if (ka.suzerainKingdomId == kingdomB) ka.suzerainKingdomId = -1;
            if (kb.suzerainKingdomId == kingdomA) kb.suzerainKingdomId = -1;

            SetStanceWithOpinionFloor(ka, kingdomB, stance);
            SetStanceWithOpinionFloor(kb, kingdomA, stance);
        }

        public static bool AreAtWar(CampaignState state, int kingdomA, int kingdomB)
        {
            if (state == null || kingdomA <= 0 || kingdomB <= 0 || kingdomA == kingdomB)
                return false;

            if (state.AreKingdomsAtWar(kingdomA, kingdomB))
                return true;

            KingdomState kb = state.GetKingdom(kingdomB);
            return kb != null && kb.IsAtWarWith(kingdomA);
        }

        public static bool HasActiveTruce(CampaignState state, int kingdomA, int kingdomB)
        {
            if (state == null || kingdomA <= 0 || kingdomB <= 0 || kingdomA == kingdomB)
                return false;

            return state.HasActiveTruce(kingdomA, kingdomB);
        }

        public static float GetEffectiveTariff(CampaignState state, int fromKingdomId, int toKingdomId, out bool isEmbargoed)
        {
            isEmbargoed = false;
            if (state == null || fromKingdomId <= 0 || toKingdomId <= 0 || fromKingdomId == toKingdomId)
                return 0f;

            if (AreAtWar(state, fromKingdomId, toKingdomId))
            {
                isEmbargoed = true;
                return 1.0f;
            }

            KingdomState kFrom = state.GetKingdom(fromKingdomId);
            KingdomState kTo = state.GetKingdom(toKingdomId);
            KingdomTariffEntry tFrom = kFrom != null ? kFrom.GetTariff(toKingdomId) : null;
            KingdomTariffEntry tTo = kTo != null ? kTo.GetTariff(fromKingdomId) : null;
            KingdomTradeDeal deal = state.GetTradeDeal(fromKingdomId, toKingdomId);

            if ((deal != null && deal.isEmbargo) ||
                (tFrom != null && tFrom.embargo) ||
                (tTo != null && tTo.embargo))
            {
                isEmbargoed = true;
                return 1.0f;
            }

            if (deal != null && deal.isTradePact && (deal.expiresOnDay < 0 || deal.expiresOnDay > state.totalDays))
            {
                return ClampFloat(deal.tariffRate, 0f, 1f);
            }

            if (tFrom != null && tTo != null)
            {
                return ClampFloat((tFrom.rate + tTo.rate) * 0.5f, 0f, 1f);
            }

            if (tTo != null) return ClampFloat(tTo.rate, 0f, 1f);
            if (tFrom != null) return ClampFloat(tFrom.rate, 0f, 1f);
            if (deal != null) return ClampFloat(deal.tariffRate, 0f, 1f);

            return GetDefaultTariffForStance(GetRelation(state, fromKingdomId, toKingdomId));
        }

        public static bool HasActiveTradeAgreement(CampaignState state, int kingdomA, int kingdomB)
        {
            if (state == null || kingdomA <= 0 || kingdomB <= 0 || kingdomA == kingdomB)
                return false;

            if (AreAtWar(state, kingdomA, kingdomB))
                return false;

            KingdomState ka = state.GetKingdom(kingdomA);
            KingdomState kb = state.GetKingdom(kingdomB);
            KingdomTariffEntry ta = ka != null ? ka.GetTariff(kingdomB) : null;
            KingdomTariffEntry tb = kb != null ? kb.GetTariff(kingdomA) : null;
            KingdomTradeDeal deal = state.GetTradeDeal(kingdomA, kingdomB);

            if ((deal != null && deal.isEmbargo) ||
                (ta != null && ta.embargo) ||
                (tb != null && tb.embargo))
                return false;

            return deal != null && deal.isTradePact &&
                   (deal.expiresOnDay < 0 || deal.expiresOnDay > state.totalDays);
        }

        public static WarState FindActiveWarBetween(CampaignState state, int kingdomA, int kingdomB)
        {
            if (state == null || state.wars == null || kingdomA <= 0 || kingdomB <= 0 || kingdomA == kingdomB)
                return null;

            for (int i = 0; i < state.wars.Count; i++)
            {
                WarState w = state.wars[i];
                if (w != null && w.isActive && w.AreOpponents(kingdomA, kingdomB))
                    return w;
            }
            return null;
        }

        public static List<WarState> GetActiveWarsForKingdom(CampaignState state, int kingdomId)
        {
            if (state == null || kingdomId <= 0)
                return new List<WarState>();

            return state.GetActiveWarsForKingdom(kingdomId);
        }

        // =========================================================================
        // 2. WARS & CALL-TO-ARMS
        // =========================================================================

        public static bool DeclareWar(
            CampaignState state,
            CongiaWorldBlueprint world,
            int attackerKingdomId,
            int defenderKingdomId,
            string customWarName,
            out WarState createdWar,
            out string reason)
        {
            createdWar = null;
            reason = null;

            if (state == null)
            {
                reason = "Campaign state unavailable.";
                return false;
            }
            if (attackerKingdomId <= 0 || defenderKingdomId <= 0)
            {
                reason = "Invalid kingdom identifier.";
                return false;
            }
            if (attackerKingdomId == defenderKingdomId)
            {
                reason = "A kingdom cannot declare war on itself.";
                return false;
            }

            KingdomState attacker = state.GetKingdom(attackerKingdomId);
            KingdomState defender = state.GetKingdom(defenderKingdomId);
            if (attacker == null || defender == null)
            {
                reason = "One or both kingdoms do not exist.";
                return false;
            }

            if (AreAtWar(state, attackerKingdomId, defenderKingdomId))
            {
                reason = $"{attacker.name} and {defender.name} are already at war.";
                return false;
            }

            if (HasActiveTruce(state, attackerKingdomId, defenderKingdomId))
            {
                reason = $"An active truce prevents {attacker.name} from attacking {defender.name}.";
                return false;
            }

            // Build coalitions: Defender suzerain/vassals first (defensive priority), then Attacker suzerain/vassals, then Allies.
            var attackers = new List<int> { attackerKingdomId };
            var defenders = new List<int> { defenderKingdomId };

            // Defender's suzerain answers defensive call (unless attacker IS the suzerain)
            if (defender.suzerainKingdomId > 0 && defender.suzerainKingdomId != attackerKingdomId)
            {
                AddUnique(defenders, defender.suzerainKingdomId);
            }

            // All vassals of anyone on the defender side join defenders (except the attacker itself)
            PullVassalsIntoCoalition(state, defenders, attackers);

            // Attacker's suzerain joins attackers unless already defending or the target
            if (attacker.suzerainKingdomId > 0 &&
                attacker.suzerainKingdomId != defenderKingdomId &&
                !defenders.Contains(attacker.suzerainKingdomId))
            {
                AddUnique(attackers, attacker.suzerainKingdomId);
            }

            // All vassals of anyone on the attacker side join attackers (unless already defending)
            PullVassalsIntoCoalition(state, attackers, defenders);

            // Defensive allies of defender (and defender's suzerain)
            int defenderSuzerain = defender.suzerainKingdomId;
            if (state.kingdoms != null)
            {
                for (int i = 0; i < state.kingdoms.Count; i++)
                {
                    KingdomState k = state.kingdoms[i];
                    if (k == null || attackers.Contains(k.id) || defenders.Contains(k.id)) continue;

                    bool alliedToDef = GetRelation(state, defenderKingdomId, k.id) == DiplomaticStance.Ally ||
                                       (defenderSuzerain > 0 && GetRelation(state, defenderSuzerain, k.id) == DiplomaticStance.Ally);

                    if (alliedToDef && !AreAtWar(state, defenderKingdomId, k.id))
                    {
                        AddUnique(defenders, k.id);
                    }
                }
            }
            PullVassalsIntoCoalition(state, defenders, attackers);

            // Offensive allies of attacker (provided no active truce with defender and not already at war with attacker)
            if (state.kingdoms != null)
            {
                for (int i = 0; i < state.kingdoms.Count; i++)
                {
                    KingdomState k = state.kingdoms[i];
                    if (k == null || attackers.Contains(k.id) || defenders.Contains(k.id)) continue;

                    bool alliedToAtk = GetRelation(state, attackerKingdomId, k.id) == DiplomaticStance.Ally;
                    if (alliedToAtk && !AreAtWar(state, attackerKingdomId, k.id) && !HasActiveTruce(state, k.id, defenderKingdomId))
                    {
                        AddUnique(attackers, k.id);
                    }
                }
            }
            PullVassalsIntoCoalition(state, attackers, defenders);

            // Create WarState
            string warName = !string.IsNullOrWhiteSpace(customWarName)
                ? customWarName.Trim()
                : $"{attacker.name}-{defender.name} War";

            var war = new WarState
            {
                warId = state.AllocateId(),
                name = warName,
                startYear = state.year,
                attackerKingdomIds = attackers,
                defenderKingdomIds = defenders,
                warscore = 0f,
                attackerBattlesWon = 0,
                defenderBattlesWon = 0,
                isActive = true
            };

            if (state.wars == null) state.wars = new List<WarState>();
            state.wars.Add(war);

            // Apply War relations, mutual embargoes, and cancel active trade charters between all hostile pairs
            int canceledCharters = 0;
            for (int a = 0; a < attackers.Count; a++)
            {
                int aid = attackers[a];
                KingdomState ka = state.GetKingdom(aid);
                if (ka == null) continue;

                for (int d = 0; d < defenders.Count; d++)
                {
                    int did = defenders[d];
                    KingdomState kd = state.GetKingdom(did);
                    if (kd == null) continue;

                    SetRelation(state, aid, did, DiplomaticStance.War);
                    ka.SetTariff(did, 1.0f, true);
                    kd.SetTariff(aid, 1.0f, true);

                    KingdomTradeDeal deal = GetOrCreateTradeDeal(state, aid, did);
                    deal.isEmbargo = true;
                    deal.isTradePact = false;
                    deal.tariffRate = 1.0f;
                    deal.expiresOnDay = -1;

                    canceledCharters += CancelChartersBetweenKingdoms(state, aid, did);
                }
            }

            string atkNames = JoinKingdomNames(state, attackers);
            string defNames = JoinKingdomNames(state, defenders);
            string charterNote = canceledCharters > 0 ? $" {canceledCharters} cross-border trade charter(s) suspended." : string.Empty;
            state.AddLog(
                "War",
                $"{war.name} declared! {atkNames} marched against {defNames}; wartime trade embargoes enacted.{charterNote}",
                defender.capitalFiefId);

            createdWar = war;
            reason = $"{war.name} declared ({atkNames} vs {defNames}).";
            return true;
        }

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

            war.warscore = (float)Math.Round(ClampFloat(battleScore + occupationScore, -100f, 100f), 1);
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

            if (treatyCost <= 0.01f)
            {
                // White peace: readily accepted when both realms are exhausted or warscore is near even
                float whitePeaceScore = proposerWarscore + targetExhaustion * 0.5f + proposerExhaustion * 0.15f + 12f;
                acceptanceScore = (float)Math.Round(whitePeaceScore, 1);
                return acceptanceScore >= 0f;
            }

            float leverage = proposerWarscore + targetExhaustion * 0.5f;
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

        // =========================================================================
        // 4. TWO-TIER TRADE DEALS (KINGDOM PACTS/TARIFFS + LORD TRADE CHARTERS)
        // =========================================================================

        public static bool SignKingdomTradePact(CampaignState state, int kingdomA, int kingdomB, out string reason)
        {
            reason = null;
            if (state == null || kingdomA <= 0 || kingdomB <= 0 || kingdomA == kingdomB)
            {
                reason = "Invalid kingdoms for trade pact.";
                return false;
            }

            KingdomState ka = state.GetKingdom(kingdomA);
            KingdomState kb = state.GetKingdom(kingdomB);
            if (ka == null || kb == null)
            {
                reason = "Kingdom not found.";
                return false;
            }

            if (AreAtWar(state, kingdomA, kingdomB))
            {
                reason = $"Cannot sign a trade pact while {ka.name} and {kb.name} are at war.";
                return false;
            }

            ka.SetTariff(kingdomB, 0f, false);
            kb.SetTariff(kingdomA, 0f, false);

            KingdomTradeDeal deal = GetOrCreateTradeDeal(state, kingdomA, kingdomB);
            deal.isTradePact = true;
            deal.isEmbargo = false;
            deal.tariffRate = 0f;
            deal.expiresOnDay = -1;

            // Improve diplomatic relation toward Friendly (preserve Ally/Suzerain/Vassal)
            DiplomaticStance current = GetRelation(state, kingdomA, kingdomB);
            if (current == DiplomaticStance.Rival ||
                current == DiplomaticStance.Suspicion ||
                current == DiplomaticStance.Neutral)
            {
                SetRelation(state, kingdomA, kingdomB, DiplomaticStance.Friendly);
            }
            ka.AdjustOpinion(kingdomB, 20);
            kb.AdjustOpinion(kingdomA, 20);

            reason = $"Kingdom Trade Pact signed between {ka.name} and {kb.name} (0% tariff).";
            state.AddLog("Trade", reason, ka.capitalFiefId);
            return true;
        }

        public static bool SetKingdomTariff(
            CampaignState state,
            int fromKingdomId,
            int targetKingdomId,
            float rate,
            bool embargo,
            out string reason)
        {
            reason = null;
            if (state == null || fromKingdomId <= 0 || targetKingdomId <= 0 || fromKingdomId == targetKingdomId)
            {
                reason = "Invalid kingdoms for tariff policy.";
                return false;
            }

            KingdomState kFrom = state.GetKingdom(fromKingdomId);
            KingdomState kTarget = state.GetKingdom(targetKingdomId);
            if (kFrom == null || kTarget == null)
            {
                reason = "Kingdom not found.";
                return false;
            }

            if (!embargo && AreAtWar(state, fromKingdomId, targetKingdomId))
            {
                reason = "Cannot lift trade embargo while kingdoms are at war.";
                return false;
            }

            float clampedRate = embargo ? 1.0f : ClampFloat(rate, 0f, 1f);
            kFrom.SetTariff(targetKingdomId, clampedRate, embargo);

            KingdomTradeDeal deal = GetOrCreateTradeDeal(state, fromKingdomId, targetKingdomId);
            if (embargo)
            {
                deal.isEmbargo = true;
                deal.isTradePact = false;
                deal.tariffRate = 1.0f;
                deal.expiresOnDay = -1;

                int canceled = CancelChartersBetweenKingdoms(state, fromKingdomId, targetKingdomId);
                kFrom.AdjustOpinion(targetKingdomId, -15);
                kTarget.AdjustOpinion(fromKingdomId, -15);

                reason = $"{kFrom.name} imposed a Trade Embargo on {kTarget.name}" +
                         (canceled > 0 ? $" ({canceled} trade charter(s) canceled)." : ".");
                state.AddLog("Trade", reason, kFrom.capitalFiefId);
            }
            else
            {
                KingdomTariffEntry reverse = kTarget.GetTariff(fromKingdomId);
                bool reverseEmbargo = reverse != null && reverse.embargo;
                deal.isEmbargo = reverseEmbargo;

                if (clampedRate > 0.001f)
                {
                    deal.isTradePact = false;
                }

                float otherRate = reverse != null ? reverse.rate : clampedRate;
                deal.tariffRate = reverseEmbargo ? 1.0f : ClampFloat((clampedRate + otherRate) * 0.5f, 0f, 1f);

                reason = $"{kFrom.name} set tariff on {kTarget.name} to {Math.Round(clampedRate * 100f)}%.";
                state.AddLog("Trade", reason, kFrom.capitalFiefId);
            }

            return true;
        }

        public static float EstimateCharterProfit(
            CampaignState state,
            CongiaWorldBlueprint world,
            int sourceFiefId,
            int targetMarketId,
            int goodId,
            out float tariffRate,
            out bool blocked,
            out string blockReason)
        {
            tariffRate = 0f;
            blocked = false;
            blockReason = null;

            if (state == null || world == null)
            {
                blocked = true;
                blockReason = "Campaign world unavailable.";
                return 0f;
            }

            FiefState srcFief = state.GetFief(sourceFiefId);
            CongiaFiefDef srcDef = world.GetFief(sourceFiefId);
            if (srcFief == null || srcDef == null)
            {
                blocked = true;
                blockReason = "Invalid source fief.";
                return 0f;
            }

            CongiaMarketDef targetMarket = world.GetMarket(targetMarketId);
            if (targetMarket == null)
            {
                blocked = true;
                blockReason = "Invalid target market.";
                return 0f;
            }

            CongiaGoodDef good = world.GetGood(goodId);
            if (good == null)
            {
                blocked = true;
                blockReason = "Invalid trade good.";
                return 0f;
            }

            if (srcFief.IsOccupied || (srcFief.siege != null && srcFief.siege.active))
            {
                blocked = true;
                blockReason = "Source fief is occupied or under siege.";
                return 0f;
            }

            FiefState marketFief = state.GetFief(targetMarket.centerFiefId);
            CongiaFiefDef marketDef = world.GetFief(targetMarket.centerFiefId);
            if (marketFief == null || marketDef == null)
            {
                blocked = true;
                blockReason = "Target market settlement unavailable.";
                return 0f;
            }

            if (marketFief.siege != null && marketFief.siege.active)
            {
                blocked = true;
                blockReason = $"{targetMarket.name} is currently under siege.";
                return 0f;
            }

            int sourceKingdomId = srcFief.EffectiveControllerKingdomId;
            int targetKingdomId = marketFief.EffectiveControllerKingdomId;

            tariffRate = GetEffectiveTariff(state, sourceKingdomId, targetKingdomId, out bool isEmbargoed);
            if (isEmbargoed)
            {
                blocked = true;
                blockReason = AreAtWar(state, sourceKingdomId, targetKingdomId)
                    ? "Trade blocked by active war."
                    : "Trade blocked by Kingdom Embargo.";
                return 0f;
            }

            // Real Congia market prices + base value + arbitrage spread
            MarketGoodPrice destPriceEntry = targetMarket.GetGoodPrice(goodId);
            float baseVal = Math.Max(1.0f, good.baseValue);
            float destPrice = (destPriceEntry != null && destPriceEntry.price > 0f) ? destPriceEntry.price : baseVal;

            CongiaMarketDef localMarket = world.GetMarket(srcDef.marketId);
            MarketGoodPrice localPriceEntry = localMarket != null ? localMarket.GetGoodPrice(goodId) : null;
            float localPrice = (localPriceEntry != null && localPriceEntry.price > 0f) ? localPriceEntry.price : baseVal * 0.85f;

            float priceRatio = ClampFloat(destPrice / baseVal, 0.35f, 3.5f);
            float arbitrageSpread = Math.Max(0f, destPrice - localPrice * 0.85f);

            float baseRevenue = (18f + (float)Math.Sqrt(baseVal) * 9.5f) * (0.65f + 0.55f * priceRatio)
                                + arbitrageSpread * 2.4f;

            // Local production specialization bonus
            bool isLocalGood = ContainsInt(srcDef.localGoodIds, goodId);
            float specialtyMult = isLocalGood ? 1.25f : 0.72f;

            // Distance factor between sourceFief and market centerFief
            float dist = world.DistanceBetweenFiefs(sourceFiefId, targetMarket.centerFiefId);
            float distMult = ClampFloat(0.85f + Math.Min(dist, 80f) * 0.0085f - Math.Max(0f, dist - 95f) * 0.0025f, 0.75f, 1.65f);

            // Building bonuses (ResourceWorkshop, MarketHall, HarborWharf, PavedRoads)
            FiefBuildingBonuses srcBonuses = BuildingDatabase.ComputeFiefBuildingBonuses(srcFief);
            float destMarketHallBonus = marketFief.GetBuildingLevel(BuildingType.MarketHall) * 0.08f;
            float buildingMult = 1.0f + srcBonuses.tradeBonusPct + destMarketHallBonus;

            // Combined prosperity factor
            float avgProsperity = (ClampFloat(srcFief.prosperity, 0f, 100f) + ClampFloat(marketFief.prosperity, 0f, 100f)) * 0.5f;
            float prosperityMult = 0.80f + (avgProsperity / 100f) * 0.45f;

            // Political system & strategic category multipliers
            float realmMult = 1.0f;
            KingdomState srcKingdom = state.GetKingdom(sourceKingdomId);
            if (srcKingdom != null && srcKingdom.politicalSystem == PoliticalSystemType.MerchantRepublic)
                realmMult *= 1.20f;

            StrategicGoodCategory category = good.GetCategory();
            if (category == StrategicGoodCategory.Luxury)
                realmMult *= 1.25f;
            if (category == StrategicGoodCategory.Naval && srcFief.HasBuilding(BuildingType.HarborWharf))
                realmMult *= 1.20f;

            float grossProfit = baseRevenue * specialtyMult * distMult * buildingMult * prosperityMult * realmMult;
            float netProfit = grossProfit * Math.Max(0f, 1f - tariffRate);

            return (float)Math.Round(Math.Max(0f, netProfit), 1);
        }

        public static int GetMaxChartersForLord(CampaignState state, int lordId)
        {
            if (state == null || lordId <= 0) return 2;
            LordState lord = state.GetLord(lordId);
            if (lord == null) return 2;

            int rankBase;
            switch (lord.rank)
            {
                case NobleRank.Baron: rankBase = 2; break;
                case NobleRank.Count: rankBase = 3; break;
                case NobleRank.Duke: rankBase = 4; break;
                case NobleRank.GrandDuke: rankBase = 5; break;
                case NobleRank.Sovereign: rankBase = 6; break;
                default: rankBase = 2; break;
            }

            int ownedCount = state.GetFiefsOwnedByLord(lordId).Count;
            int fiefBonus = ownedCount / 3;

            KingdomState k = state.GetKingdom(lord.kingdomId);
            int republicBonus = (k != null && k.politicalSystem == PoliticalSystemType.MerchantRepublic) ? 1 : 0;

            return Math.Min(10, rankBase + fiefBonus + republicBonus);
        }

        public static List<LordTradeCharter> GetActiveChartersForLord(CampaignState state, int lordId)
        {
            var result = new List<LordTradeCharter>();
            if (state == null || state.tradeCharters == null || lordId <= 0) return result;

            for (int i = 0; i < state.tradeCharters.Count; i++)
            {
                LordTradeCharter c = state.tradeCharters[i];
                if (c != null && c.isActive && c.lordId == lordId)
                    result.Add(c);
            }
            return result;
        }

        public static bool CreateTradeCharter(
            CampaignState state,
            CongiaWorldBlueprint world,
            int lordId,
            int sourceFiefId,
            int targetMarketId,
            int goodId,
            out LordTradeCharter charter,
            out string reason)
        {
            charter = null;
            reason = null;

            if (state == null || world == null)
            {
                reason = "Campaign world unavailable.";
                return false;
            }

            LordState lord = state.GetLord(lordId);
            if (lord == null)
            {
                reason = "Lord not found.";
                return false;
            }

            FiefState srcFief = state.GetFief(sourceFiefId);
            CongiaFiefDef srcDef = world.GetFief(sourceFiefId);
            if (srcFief == null || srcDef == null)
            {
                reason = "Source fief not found.";
                return false;
            }

            if (srcFief.ownerLordId != lordId)
            {
                reason = "You can only establish trade charters from fiefs you own.";
                return false;
            }

            CongiaMarketDef market = world.GetMarket(targetMarketId);
            CongiaGoodDef good = world.GetGood(goodId);
            if (market == null || good == null)
            {
                reason = "Invalid target market or trade good.";
                return false;
            }

            // Enforce active charter cap by rank + fief count
            List<LordTradeCharter> active = GetActiveChartersForLord(state, lordId);
            int cap = GetMaxChartersForLord(state, lordId);
            if (active.Count >= cap)
            {
                reason = $"Trade charter limit reached ({active.Count}/{cap}). Raise rank or expand your domain for more slots.";
                return false;
            }

            // Reject exact duplicate route
            for (int i = 0; i < active.Count; i++)
            {
                LordTradeCharter c = active[i];
                if (c.sourceFiefId == sourceFiefId && c.targetMarketId == targetMarketId && c.goodId == goodId)
                {
                    reason = "An active trade charter already operates on this exact route and good.";
                    return false;
                }
            }

            float profit = EstimateCharterProfit(state, world, sourceFiefId, targetMarketId, goodId, out float tariffRate, out bool blocked, out string blockReason);
            if (blocked)
            {
                reason = string.IsNullOrEmpty(blockReason) ? "Trade route is blocked." : blockReason;
                return false;
            }

            if (lord.gold < CharterSetupFee)
            {
                reason = $"Requires {CharterSetupFee:F0} uncia to establish a trade charter (have {(int)lord.gold}).";
                return false;
            }

            lord.gold -= CharterSetupFee;

            FiefState marketFief = state.GetFief(market.centerFiefId);
            int targetKingdomId = marketFief != null ? marketFief.EffectiveControllerKingdomId : -1;

            charter = new LordTradeCharter
            {
                charterId = state.AllocateId(),
                lordId = lordId,
                sourceFiefId = sourceFiefId,
                targetMarketId = targetMarketId,
                targetKingdomId = targetKingdomId,
                goodId = goodId,
                monthlyProfitEstimate = profit,
                strategicCategory = good.GetCategory(),
                isActive = true
            };

            if (state.tradeCharters == null) state.tradeCharters = new List<LordTradeCharter>();
            state.tradeCharters.Add(charter);

            reason = $"Established {good.name} charter from {srcDef.DisplayName} to {market.name} (~{profit:F1} uncia/mo, {Math.Round(tariffRate * 100f)}% tariff).";
            if (lord.isPlayer)
            {
                state.AddLog("Trade", reason, sourceFiefId);
            }
            return true;
        }

        public static bool CancelTradeCharter(CampaignState state, int lordId, int charterId)
        {
            if (state == null || state.tradeCharters == null || charterId <= 0)
                return false;

            for (int i = 0; i < state.tradeCharters.Count; i++)
            {
                LordTradeCharter c = state.tradeCharters[i];
                if (c != null && c.isActive && c.charterId == charterId && (lordId <= 0 || c.lordId == lordId))
                {
                    c.isActive = false;
                    return true;
                }
            }
            return false;
        }

        public static int CancelChartersBetweenKingdoms(CampaignState state, int kingdomA, int kingdomB)
        {
            if (state == null || state.tradeCharters == null || kingdomA <= 0 || kingdomB <= 0 || kingdomA == kingdomB)
                return 0;

            int canceled = 0;
            for (int i = 0; i < state.tradeCharters.Count; i++)
            {
                LordTradeCharter c = state.tradeCharters[i];
                if (c == null || !c.isActive) continue;

                FiefState src = state.GetFief(c.sourceFiefId);
                int srcKingdom = src != null ? src.EffectiveControllerKingdomId : -1;
                int dstKingdom = c.targetKingdomId;

                if ((srcKingdom == kingdomA && dstKingdom == kingdomB) ||
                    (srcKingdom == kingdomB && dstKingdom == kingdomA))
                {
                    c.isActive = false;
                    c.monthlyProfitEstimate = 0f;
                    canceled++;
                }
            }
            return canceled;
        }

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

            // 5. AI Kingdom Diplomacy cadence
            if (state.totalDays > 0 && state.totalDays % 7 == 0)
            {
                RunAiPeaceNegotiations(state, world, rng, onFiefAnnexed);
            }

            if (state.totalDays > 0 && state.totalDays % 14 == 0)
            {
                RunAiTradePacts(state, rng);
            }

            if (state.totalDays >= 21 && state.totalDays % 21 == 0)
            {
                RunAiWarDeclarations(state, world, rng);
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

                    if (rng.NextDouble() < chance)
                    {
                        SignKingdomTradePact(state, ka.id, kb.id, out _);
                        return; // At most one AI trade pact signed per biweekly cycle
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
