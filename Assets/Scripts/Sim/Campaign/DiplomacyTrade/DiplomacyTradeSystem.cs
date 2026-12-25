using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    /// <summary>
    /// Pure-C# (ECall-free) diplomacy, warfare, warscore, peace-treaty, and two-tier trade simulation.
    /// Manages kingdom-to-kingdom relations (including asymmetric Suzerain/Vassal ties), call-to-arms coalitions,
    /// tariffs/embargoes/trade pacts, personal lord trade charters, and daily AI diplomatic decisions.
    /// </summary>
    public static partial class DiplomacyTradeSystem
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

        public const float AllyRecruitmentRoyaltyRate = 0.05f;
        public const float DefaultRecruitmentRoyaltyRate = 0.15f;

        public static bool HasActiveEmbargo(CampaignState state, int kingdomA, int kingdomB)
        {
            if (state == null || kingdomA <= 0 || kingdomB <= 0 || kingdomA == kingdomB)
                return false;

            KingdomState ka = state.GetKingdom(kingdomA);
            KingdomState kb = state.GetKingdom(kingdomB);
            KingdomTariffEntry ta = ka != null ? ka.GetTariff(kingdomB) : null;
            KingdomTariffEntry tb = kb != null ? kb.GetTariff(kingdomA) : null;
            KingdomTradeDeal deal = state.GetTradeDeal(kingdomA, kingdomB);

            return (deal != null && deal.isEmbargo) ||
                   (ta != null && ta.embargo) ||
                   (tb != null && tb.embargo);
        }

        public static bool HasActiveRecruitmentDeal(CampaignState state, int kingdomA, int kingdomB)
        {
            if (state == null || kingdomA <= 0 || kingdomB <= 0 || kingdomA == kingdomB)
                return false;

            if (AreAtWar(state, kingdomA, kingdomB) || HasActiveEmbargo(state, kingdomA, kingdomB))
                return false;

            DiplomaticStance stance = GetRelation(state, kingdomA, kingdomB);
            if (stance == DiplomaticStance.War || stance == DiplomaticStance.Rival || stance == DiplomaticStance.Suspicion)
                return false;

            KingdomTradeDeal deal = state.GetTradeDeal(kingdomA, kingdomB);
            return deal != null && deal.isRecruitmentPact &&
                   (deal.expiresOnDay < 0 || deal.expiresOnDay > state.totalDays);
        }

        public static bool AreVisionAllied(CampaignState state, int kingdomA, int kingdomB)
        {
            if (state == null || kingdomA <= 0 || kingdomB <= 0) return false;
            if (kingdomA == kingdomB) return true;
            if (AreAtWar(state, kingdomA, kingdomB)) return false;
            DiplomaticStance stance = GetRelation(state, kingdomA, kingdomB);
            return stance == DiplomaticStance.Ally ||
                   stance == DiplomaticStance.Suzerain ||
                   stance == DiplomaticStance.Vassal;
        }

        public static void RecordSpyDiscoveryIncident(
            CampaignState state,
            int spyKingdomId,
            int targetKingdomId,
            float strengthBurned,
            string detail)
        {
            if (state == null || spyKingdomId <= 0 || targetKingdomId <= 0 || spyKingdomId == targetKingdomId)
                return;

            KingdomState spyK = state.GetKingdom(spyKingdomId);
            KingdomState tgtK = state.GetKingdom(targetKingdomId);
            int penalty = Math.Max(12, Math.Min(30, (int)Math.Round(10f + strengthBurned * 0.45f)));

            if (tgtK != null)
            {
                KingdomRelationEntry r = tgtK.GetRelation(spyKingdomId);
                if (r != null)
                {
                    r.opinion = Math.Max(-100, Math.Min(100, r.opinion - penalty));
                    if (r.stance != DiplomaticStance.War)
                    {
                        if (r.opinion <= -45) r.stance = DiplomaticStance.Rival;
                        else if (r.opinion <= -15 && (r.stance == DiplomaticStance.Neutral || r.stance == DiplomaticStance.Friendly))
                            r.stance = DiplomaticStance.Suspicion;
                    }
                }
            }

            if (spyK != null)
            {
                KingdomRelationEntry r = spyK.GetRelation(targetKingdomId);
                if (r != null)
                {
                    r.opinion = Math.Max(-100, Math.Min(100, r.opinion - Math.Max(8, penalty / 2)));
                    if (r.stance != DiplomaticStance.War && r.opinion <= -50)
                        r.stance = DiplomaticStance.Rival;
                }
            }

            LordState spyRuler = spyK != null ? state.GetLord(spyK.rulerLordId) : null;
            LordState tgtRuler = tgtK != null ? state.GetLord(tgtK.rulerLordId) : null;
            if (spyRuler != null && tgtRuler != null)
            {
                tgtRuler.AdjustRelation(spyRuler.id, -penalty);
                spyRuler.AdjustRelation(tgtRuler.id, -Math.Max(6, penalty / 2));
            }

            string logMsg = !string.IsNullOrEmpty(detail)
                ? $"Diplomatic Incident: {detail} (-{penalty} relation)"
                : $"Diplomatic Incident: {spyK?.name ?? "Rival"} spies caught in {tgtK?.name ?? "realm"} (-{penalty} relation).";
            state.AddLog("Diplomacy", logMsg);
        }

        public static bool CanRecruitAtForeignKingdom(
            CampaignState state,
            int lordKingdomId,
            int hostKingdomId,
            out float royaltyRate,
            out string blockReason)
        {
            royaltyRate = 0f;
            blockReason = null;

            if (state == null || hostKingdomId <= 0)
            {
                blockReason = "Invalid host kingdom.";
                return false;
            }

            if (lordKingdomId == hostKingdomId)
                return true;

            KingdomState hostK = state.GetKingdom(hostKingdomId);
            string hostName = hostK != null ? hostK.name : $"Kingdom #{hostKingdomId}";

            if (AreAtWar(state, lordKingdomId, hostKingdomId))
            {
                blockReason = $"At war with {hostName}.";
                return false;
            }

            if (HasActiveEmbargo(state, lordKingdomId, hostKingdomId))
            {
                blockReason = $"Blocked by trade embargo with {hostName}.";
                return false;
            }

            DiplomaticStance stance = GetRelation(state, lordKingdomId, hostKingdomId);
            switch (stance)
            {
                case DiplomaticStance.Suzerain:
                case DiplomaticStance.Vassal:
                    royaltyRate = 0f;
                    return true;

                case DiplomaticStance.Ally:
                    royaltyRate = AllyRecruitmentRoyaltyRate;
                    return true;

                case DiplomaticStance.Neutral:
                case DiplomaticStance.Friendly:
                {
                    if (HasActiveRecruitmentDeal(state, lordKingdomId, hostKingdomId))
                    {
                        KingdomTradeDeal deal = state.GetTradeDeal(lordKingdomId, hostKingdomId);
                        float rate = deal != null && deal.recruitmentRoyaltyRate > 0f
                            ? ClampFloat(deal.recruitmentRoyaltyRate, 0f, 0.50f)
                            : DefaultRecruitmentRoyaltyRate;
                        royaltyRate = rate;
                        return true;
                    }
                    blockReason = $"Requires an active Recruitment Deal with {hostName} ({stance}).";
                    return false;
                }

                case DiplomaticStance.War:
                case DiplomaticStance.Rival:
                case DiplomaticStance.Suspicion:
                default:
                    blockReason = $"Recruitment blocked by hostile relations with {hostName} ({stance}).";
                    return false;
            }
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
                    deal.isRecruitmentPact = false;
                    deal.recruitmentRoyaltyRate = 0f;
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

        public static bool BreakTruceAndDeclareWar(
            CampaignState state,
            CongiaWorldBlueprint world,
            int attackerKingdomId,
            int defenderKingdomId,
            string customWarName,
            Random rng,
            out WarState createdWar,
            out int hostagesExecuted,
            out string reason)
        {
            createdWar = null;
            hostagesExecuted = 0;
            reason = null;

            if (state == null || attackerKingdomId <= 0 || defenderKingdomId <= 0 || attackerKingdomId == defenderKingdomId)
            {
                reason = "Invalid kingdoms for truce break.";
                return false;
            }
            if (!HasActiveTruce(state, attackerKingdomId, defenderKingdomId))
            {
                return DeclareWar(state, world, attackerKingdomId, defenderKingdomId, customWarName, out createdWar, out reason);
            }

            // Expire matching truce early
            if (state.truces != null)
            {
                for (int i = state.truces.Count - 1; i >= 0; i--)
                {
                    if (state.truces[i] != null && state.truces[i].Matches(attackerKingdomId, defenderKingdomId))
                        state.truces.RemoveAt(i);
                }
            }

            hostagesExecuted = CaptivitySystem.HandleTruceBroken(state, attackerKingdomId, defenderKingdomId, rng);
            bool ok = DeclareWar(state, world, attackerKingdomId, defenderKingdomId, customWarName, out createdWar, out reason);
            if (ok)
            {
                reason = $"TRUCE BROKEN (-{CaptivitySystem.TruceBreakRenownPenalty:0} Renown)! " +
                         (hostagesExecuted > 0 ? $"{hostagesExecuted} hostage(s) executed! " : "") + reason;
                state.AddLog("Diplomacy", reason);
            }
            return ok;
        }

    }
}
