using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    public static partial class PoliticsSystem
    {
        // ----------------------------------------------------------------
        // Kingdom Council Motions, Reforms & Voting
        // ----------------------------------------------------------------

        public static float GetMotionProposalCost(MotionType type)
        {
            switch (type)
            {
                case MotionType.PoliticalLawReform: return 40f;
                case MotionType.DeclareWar:
                case MotionType.ProposePeace: return 30f;
                case MotionType.TaxLawChange:
                case MotionType.Embargo:
                case MotionType.RecruitmentPact:
                case MotionType.TradePact: return 25f;
                default: return 20f;
            }
        }

        public static bool ProposeMotion(
            CampaignState state,
            CongiaWorldBlueprint world,
            PoliticalMotion draft,
            out string reason)
        {
            reason = null;
            if (state == null || draft == null)
            {
                reason = "Invalid motion draft.";
                return false;
            }

            KingdomState kingdom = state.GetKingdom(draft.kingdomId);
            LordState proposer = state.GetLord(draft.proposerLordId);
            if (kingdom == null || proposer == null)
            {
                reason = "Invalid kingdom or proposer.";
                return false;
            }
            if (proposer.kingdomId != kingdom.id)
            {
                reason = "Proposer does not belong to this kingdom.";
                return false;
            }

            // Validate motion-specific fields
            switch (draft.motionType)
            {
                case MotionType.PoliticalLawReform:
                    if (draft.targetSystem == kingdom.politicalSystem)
                    {
                        reason = $"{kingdom.name} already follows {CampaignEnumHelpers.GetPoliticalSystemLabel(draft.targetSystem)}.";
                        return false;
                    }
                    break;

                case MotionType.TaxLawChange:
                    if (draft.newTaxRate < 0f || draft.newTaxRate > 0.40f)
                    {
                        reason = "Vassal tax rate must be between 0% and 40%.";
                        return false;
                    }
                    break;

                case MotionType.DeclareWar:
                case MotionType.TradePact:
                case MotionType.RecruitmentPact:
                case MotionType.TariffChange:
                case MotionType.Embargo:
                    if (draft.targetKingdomId <= 0 || draft.targetKingdomId == kingdom.id || state.GetKingdom(draft.targetKingdomId) == null)
                    {
                        reason = "Invalid target kingdom.";
                        return false;
                    }
                    if (draft.motionType == MotionType.DeclareWar && state.AreKingdomsAtWar(kingdom.id, draft.targetKingdomId))
                    {
                        reason = "Already at war with target kingdom.";
                        return false;
                    }
                    if (draft.motionType == MotionType.DeclareWar && state.HasActiveTruce(kingdom.id, draft.targetKingdomId))
                    {
                        reason = "Cannot propose war during an active truce.";
                        return false;
                    }
                    if (draft.motionType == MotionType.RecruitmentPact)
                    {
                        if (DiplomacyTradeSystem.AreAtWar(state, kingdom.id, draft.targetKingdomId))
                        {
                            reason = "Cannot propose a recruitment deal while at war.";
                            return false;
                        }
                        if (DiplomacyTradeSystem.HasActiveEmbargo(state, kingdom.id, draft.targetKingdomId))
                        {
                            reason = "Cannot propose a recruitment deal during an embargo.";
                            return false;
                        }
                        DiplomaticStance recStance = DiplomacyTradeSystem.GetRelation(state, kingdom.id, draft.targetKingdomId);
                        if (recStance == DiplomaticStance.Rival || recStance == DiplomaticStance.Suspicion)
                        {
                            reason = $"Cannot propose a recruitment deal with a hostile realm ({recStance}).";
                            return false;
                        }
                    }
                    break;

                case MotionType.ProposePeace:
                    if (draft.targetKingdomId <= 0 && (draft.peaceDraft == null || draft.peaceDraft.targetKingdomId <= 0))
                    {
                        reason = "Peace motion requires a target kingdom or PeaceTreatyDraft.";
                        return false;
                    }
                    break;
            }

            // Prevent duplicate identical active motion in same kingdom
            if (state.motions != null)
            {
                for (int i = 0; i < state.motions.Count; i++)
                {
                    PoliticalMotion m = state.motions[i];
                    if (m == null || m.resolved) continue;
                    if (m.kingdomId == kingdom.id && m.motionType == draft.motionType &&
                        m.targetKingdomId == draft.targetKingdomId && m.targetFiefId == draft.targetFiefId)
                    {
                        reason = "An identical motion is already before the council.";
                        return false;
                    }
                }
            }

            float cost = GetMotionProposalCost(draft.motionType);
            if (proposer.influence < cost)
            {
                reason = $"Requires {cost:0} Influence to propose {draft.motionType} (have {proposer.influence:0.#}).";
                return false;
            }

            proposer.influence -= cost;

            var motion = new PoliticalMotion
            {
                motionId = state.AllocateId(),
                kingdomId = kingdom.id,
                motionType = draft.motionType,
                proposerLordId = proposer.id,
                targetFiefId = draft.targetFiefId,
                targetKingdomId = draft.targetKingdomId,
                targetSystem = draft.targetSystem,
                newTaxRate = draft.newTaxRate,
                peaceDraft = draft.peaceDraft ?? new PeaceTreatyDraft(),
                nomineeLordIds = draft.nomineeLordIds != null ? new List<int>(draft.nomineeLordIds) : new List<int>(),
                votes = new List<MotionVoteEntry>(),
                daysRemaining = draft.daysRemaining > 0 ? draft.daysRemaining : DefaultCouncilMotionDays,
                resolved = false,
                summary = string.IsNullOrWhiteSpace(draft.summary) ? BuildDefaultMotionSummary(state, draft) : draft.summary.Trim(),
                resolutionText = string.Empty
            };

            state.motions.Add(motion);

            // Auto-cast proposer's Yes vote for non-FiefGrant motions
            if (motion.motionType != MotionType.FiefGrant)
            {
                CastVote(state, motion.motionId, proposer.id, 1, 0f, out _);
            }

            // Sync draft motionId back so caller can inspect it immediately
            draft.motionId = motion.motionId;

            state.AddLog("Politics", $"{proposer.name} proposed before {kingdom.name}: {motion.summary}.", motion.targetFiefId);
            reason = $"Motion proposed ({cost:0} Influence spent).";
            return true;
        }

        public static bool CastVote(
            CampaignState state,
            int motionId,
            int lordId,
            int optionIndex,
            float influenceSpent,
            out string reason)
        {
            reason = null;
            if (state == null)
            {
                reason = "Invalid campaign state.";
                return false;
            }

            PoliticalMotion motion = FindMotion(state, motionId);
            if (motion == null || motion.resolved)
            {
                reason = "Motion not found or already resolved.";
                return false;
            }

            KingdomState kingdom = state.GetKingdom(motion.kingdomId);
            LordState lord = state.GetLord(lordId);
            if (kingdom == null || lord == null)
            {
                reason = "Invalid kingdom or lord.";
                return false;
            }
            if (lord.kingdomId != kingdom.id)
            {
                reason = "Lord does not belong to this kingdom.";
                return false;
            }
            if (influenceSpent < 0f)
            {
                reason = "Influence spent cannot be negative.";
                return false;
            }

            if (motion.motionType == MotionType.FiefGrant)
            {
                if (motion.nomineeLordIds == null || optionIndex < 0 || optionIndex >= motion.nomineeLordIds.Count)
                {
                    reason = "Invalid nominee option index.";
                    return false;
                }
            }
            else
            {
                if (optionIndex != 0 && optionIndex != 1)
                {
                    reason = "Vote option must be 1 (Yes) or 0 (No).";
                    return false;
                }
            }

            MotionVoteEntry existing = motion.GetLordVote(lordId);
            float priorInf = existing != null ? existing.influenceSpent : 0f;
            if (lord.influence + priorInf < influenceSpent)
            {
                reason = $"Not enough Influence (need {influenceSpent:0.#}, available {lord.influence + priorInf:0.#}).";
                return false;
            }

            lord.influence = lord.influence + priorInf - influenceSpent;
            float weight = ComputeCouncilVoteWeight(state, kingdom, lord, influenceSpent)
                * HouseCouncilAndManorEngine.ComputeCouncilBonuses(state, lord.id).motionVoteWeightMult
                * UniversityPatronageEngine.GetHouseBonuses(state, lord.id).councilVoteWeightMult;

            if (existing != null)
            {
                existing.optionIndex = optionIndex;
                existing.influenceSpent = influenceSpent;
                existing.weight = weight;
            }
            else
            {
                motion.votes.Add(new MotionVoteEntry
                {
                    lordId = lordId,
                    optionIndex = optionIndex,
                    weight = weight,
                    goldBid = 0f,
                    influenceSpent = influenceSpent
                });
            }

            reason = $"Vote recorded (weight {weight:0.0}).";
            return true;
        }

        // ----------------------------------------------------------------
        // Daily Politics Tick (AI Votes/Bids/Petitions, Resolution, Elections)
        // ----------------------------------------------------------------

        public static void DailyTick(
            CampaignState state,
            CongiaWorldBlueprint world,
            Random rng,
            Action<PoliticalMotion> onMotionPassed)
        {
            if (state == null || world == null) return;
            if (rng == null) rng = new Random(state.seed + state.totalDays * 53);

            // 1. Process active motions
            if (state.motions != null)
            {
                for (int i = 0; i < state.motions.Count; i++)
                {
                    PoliticalMotion motion = state.motions[i];
                    if (motion == null || motion.resolved) continue;

                    RunAiParticipationOnMotion(state, world, motion, rng);

                    motion.daysRemaining--;
                    if (motion.daysRemaining <= 0)
                    {
                        ResolveMotion(state, world, motion, onMotionPassed);
                    }
                }
            }

            // 2. MerchantRepublic 4-year Doge Elections
            if (state.kingdoms != null)
            {
                for (int i = 0; i < state.kingdoms.Count; i++)
                {
                    KingdomState kingdom = state.kingdoms[i];
                    if (kingdom == null || kingdom.politicalSystem != PoliticalSystemType.MerchantRepublic)
                        continue;

                    if (kingdom.nextElectionDay <= 0)
                    {
                        kingdom.nextElectionDay = state.totalDays + RepublicElectionIntervalDays;
                    }
                    else if (state.totalDays >= kingdom.nextElectionDay)
                    {
                        ConductRepublicDogeElection(state, kingdom);
                        kingdom.nextElectionDay = state.totalDays + RepublicElectionIntervalDays;
                    }
                }
            }

            // 3. Auto-resolve AI-only ClanChallengeEvents (never auto-resolves player challenges)
            if (state.clanChallenges != null)
            {
                for (int i = 0; i < state.clanChallenges.Count; i++)
                {
                    ClanChallengeEvent ev = state.clanChallenges[i];
                    if (ev == null || ev.resolved) continue;

                    LordState target = state.GetLord(ev.targetLordId);
                    LordState challenger = state.GetLord(ev.challengerLordId);
                    if (target == null || challenger == null)
                    {
                        ev.resolved = true;
                        continue;
                    }
                    if (target.isPlayer || challenger.isPlayer)
                        continue;

                    int aiChoice = (target.personality == LordPersonality.Warlike || target.gold < ev.bloodTributeCost)
                        ? 0
                        : (target.gold > ev.bloodTributeCost * 1.6f ? 1 : 2);
                    ResolveClanChallenge(state, world, ev.challengeId, aiChoice, out _, out _);
                }
            }
        }

    }
}
