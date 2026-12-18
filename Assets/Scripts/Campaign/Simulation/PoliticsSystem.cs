using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    /// <summary>
    /// Pure-C# (ECall-free) political simulation covering all 4 political systems
    /// (FeudalMonarchy, ImperialBureaucracy, MerchantRepublic, NomadicClanMeritocracy),
    /// kingdom council motions, law/tax reforms, Doge elections, lobbying, factions,
    /// Clan Challenges, independence rebellions, and throne usurpation.
    /// </summary>
    public static class PoliticsSystem
    {
        public const int FiefGrantMotionDays = 10;
        public const int DefaultCouncilMotionDays = 7;
        public const int RepublicElectionIntervalDays = 1440; // 4 years * 360 days

        // ----------------------------------------------------------------
        // Annexed / Vacant Fief Distribution (All 4 Political Systems)
        // ----------------------------------------------------------------

        public static PoliticalMotion QueueAnnexedFiefDistribution(
            CampaignState state,
            CongiaWorldBlueprint world,
            int fiefId,
            int kingdomId,
            int occupyingLordId)
        {
            if (state == null || world == null) return null;

            KingdomState kingdom = state.GetKingdom(kingdomId);
            FiefState fief = state.GetFief(fiefId);
            if (kingdom == null || fief == null) return null;

            List<LordState> kLords = state.GetLordsInKingdom(kingdomId);
            if (kLords.Count == 0) return null;

            // Ensure fief belongs to this kingdom while pending distribution
            fief.ownerKingdomId = kingdomId;
            fief.occupierKingdomId = -1;
            fief.occupierLordId = -1;

            CongiaFiefDef fDef = world.GetFief(fiefId);
            string fiefName = fDef != null ? fDef.DisplayName : $"Fief #{fiefId}";

            // 4. NomadicClanMeritocracy: immediate Right of Conquest + Domain Limit Clan Challenge check
            if (kingdom.politicalSystem == PoliticalSystemType.NomadicClanMeritocracy)
            {
                LordState conqueror = ResolveNomadicConqueror(state, kingdom, fief, occupyingLordId, kLords);
                if (conqueror == null) return null;

                TransferFiefOwnership(state, fief, conqueror, kingdomId);
                fief.warContributions.Clear();

                state.AddLog(
                    "Politics",
                    $"By Right of Conquest, {conqueror.name} ({conqueror.houseName}) claims {fiefName} for {kingdom.name}.",
                    fiefId);

                TrySpawnClanChallengeIfOverDomainLimit(state, world, kingdom, conqueror, fief, kLords);
                return null;
            }

            // Avoid duplicate active FiefGrant motion for same fief
            if (state.motions != null)
            {
                for (int i = 0; i < state.motions.Count; i++)
                {
                    PoliticalMotion existing = state.motions[i];
                    if (existing != null && !existing.resolved &&
                        existing.motionType == MotionType.FiefGrant &&
                        existing.targetFiefId == fiefId)
                    {
                        return existing;
                    }
                }
            }

            // Temporarily hold fief under ruler until motion resolves
            if (kingdom.rulerLordId > 0)
                fief.ownerLordId = kingdom.rulerLordId;

            List<int> nominees = BuildFiefNominees(state, world, kingdom, fief, occupyingLordId, kLords);

            string summary;
            switch (kingdom.politicalSystem)
            {
                case PoliticalSystemType.ImperialBureaucracy:
                    summary = $"Imperial Appointment Review: {fiefName}";
                    break;
                case PoliticalSystemType.MerchantRepublic:
                    summary = $"Senatorial Sealed Auction: {fiefName}";
                    break;
                default:
                    summary = $"Feudal Council Grant: {fiefName}";
                    break;
            }

            var motion = new PoliticalMotion
            {
                motionId = state.AllocateId(),
                kingdomId = kingdomId,
                motionType = MotionType.FiefGrant,
                proposerLordId = kingdom.rulerLordId,
                targetFiefId = fiefId,
                targetKingdomId = -1,
                nomineeLordIds = nominees,
                votes = new List<MotionVoteEntry>(),
                daysRemaining = FiefGrantMotionDays,
                resolved = false,
                summary = summary,
                resolutionText = string.Empty
            };

            state.motions.Add(motion);
            state.AddLog("Politics", $"{summary} convened in {kingdom.name} ({FiefGrantMotionDays} days).", fiefId);
            return motion;
        }

        // ----------------------------------------------------------------
        // System-Specific Fief Distribution Actions
        // ----------------------------------------------------------------

        public static bool PetitionCrown(
            CampaignState state,
            int motionId,
            int lordId,
            float influenceAmount,
            out string reason)
        {
            reason = null;
            if (!ValidateFiefGrantAction(state, motionId, lordId, PoliticalSystemType.ImperialBureaucracy,
                out PoliticalMotion motion, out KingdomState kingdom, out LordState lord, out reason))
                return false;

            if (influenceAmount <= 0f)
            {
                reason = "Petition influence must be greater than zero.";
                return false;
            }
            if (lord.influence < influenceAmount)
            {
                reason = $"Requires {influenceAmount:0.#} Influence (have {lord.influence:0.#}).";
                return false;
            }

            int nomineeIdx = EnsureNomineeIndex(motion, lordId);
            lord.influence -= influenceAmount;

            MotionVoteEntry entry = motion.GetLordVote(lordId);
            if (entry != null)
            {
                entry.optionIndex = nomineeIdx;
                entry.influenceSpent += influenceAmount;
                entry.weight = ComputeImperialAppointmentScore(state, kingdom, lord, entry.influenceSpent, entry.goldBid);
            }
            else
            {
                motion.votes.Add(new MotionVoteEntry
                {
                    lordId = lordId,
                    optionIndex = nomineeIdx,
                    influenceSpent = influenceAmount,
                    goldBid = 0f,
                    weight = ComputeImperialAppointmentScore(state, kingdom, lord, influenceAmount, 0f)
                });
            }

            reason = $"Petitioned the Imperial Crown with {influenceAmount:0.#} Influence.";
            return true;
        }

        public static bool BuyImperialCharter(
            CampaignState state,
            int motionId,
            int lordId,
            float goldAmount,
            out string reason)
        {
            reason = null;
            if (!ValidateFiefGrantAction(state, motionId, lordId, PoliticalSystemType.ImperialBureaucracy,
                out PoliticalMotion motion, out KingdomState kingdom, out LordState lord, out reason))
                return false;

            if (goldAmount <= 0f)
            {
                reason = "Charter contribution must be greater than zero.";
                return false;
            }
            if (lord.gold < goldAmount)
            {
                reason = $"Requires {goldAmount:0} uncia (have {lord.gold:0}).";
                return false;
            }

            int nomineeIdx = EnsureNomineeIndex(motion, lordId);
            lord.gold -= goldAmount;
            kingdom.treasury += goldAmount;

            MotionVoteEntry entry = motion.GetLordVote(lordId);
            if (entry != null)
            {
                entry.optionIndex = nomineeIdx;
                entry.goldBid += goldAmount;
                entry.weight = ComputeImperialAppointmentScore(state, kingdom, lord, entry.influenceSpent, entry.goldBid);
            }
            else
            {
                motion.votes.Add(new MotionVoteEntry
                {
                    lordId = lordId,
                    optionIndex = nomineeIdx,
                    influenceSpent = 0f,
                    goldBid = goldAmount,
                    weight = ComputeImperialAppointmentScore(state, kingdom, lord, 0f, goldAmount)
                });
            }

            reason = $"Purchased an Imperial Charter for {goldAmount:0} uncia.";
            return true;
        }

        public static bool SubmitRepublicBid(
            CampaignState state,
            int motionId,
            int lordId,
            float goldBid,
            float influenceSpent,
            out string reason)
        {
            reason = null;
            if (!ValidateFiefGrantAction(state, motionId, lordId, PoliticalSystemType.MerchantRepublic,
                out PoliticalMotion motion, out KingdomState kingdom, out LordState lord, out reason))
                return false;

            if (goldBid < 0f || influenceSpent < 0f || (goldBid <= 0f && influenceSpent <= 0f))
            {
                reason = "Bid must commit positive gold or influence.";
                return false;
            }

            // Refund previous escrowed gold if raising/replacing an existing bid
            MotionVoteEntry existing = motion.GetLordVote(lordId);
            float priorGold = existing != null ? existing.goldBid : 0f;
            float priorInf = existing != null ? existing.influenceSpent : 0f;

            if (lord.gold + priorGold < goldBid)
            {
                reason = $"Requires {goldBid:0} uncia (available {lord.gold + priorGold:0}).";
                return false;
            }
            if (lord.influence + priorInf < influenceSpent)
            {
                reason = $"Requires {influenceSpent:0.#} Influence (available {lord.influence + priorInf:0.#}).";
                return false;
            }

            // Escrow gold & spend influence
            lord.gold = lord.gold + priorGold - goldBid;
            lord.influence = lord.influence + priorInf - influenceSpent;

            int nomineeIdx = EnsureNomineeIndex(motion, lordId);
            float score = ComputeRepublicAuctionScore(state, kingdom, lord, goldBid, influenceSpent);

            if (existing != null)
            {
                existing.optionIndex = nomineeIdx;
                existing.goldBid = goldBid;
                existing.influenceSpent = influenceSpent;
                existing.weight = score;
            }
            else
            {
                motion.votes.Add(new MotionVoteEntry
                {
                    lordId = lordId,
                    optionIndex = nomineeIdx,
                    goldBid = goldBid,
                    influenceSpent = influenceSpent,
                    weight = score
                });
            }

            reason = $"Submitted sealed Senate bid: {goldBid:0} uncia escrowed, {influenceSpent:0.#} Influence.";
            return true;
        }

        public static bool RulerVetoOverride(
            CampaignState state,
            int motionId,
            int rulerLordId,
            int chosenNomineeIndex,
            out string reason)
        {
            reason = null;
            if (state == null)
            {
                reason = "Invalid campaign state.";
                return false;
            }

            PoliticalMotion motion = FindMotion(state, motionId);
            if (motion == null || motion.resolved || motion.motionType != MotionType.FiefGrant)
            {
                reason = "No active fief grant motion found.";
                return false;
            }

            KingdomState kingdom = state.GetKingdom(motion.kingdomId);
            LordState ruler = state.GetLord(rulerLordId);
            if (kingdom == null || ruler == null || !ruler.isRuler || kingdom.rulerLordId != rulerLordId)
            {
                reason = "Only the kingdom's Sovereign may exercise royal veto override.";
                return false;
            }
            if (kingdom.politicalSystem != PoliticalSystemType.FeudalMonarchy)
            {
                reason = "Royal veto override is only available under a Feudal Monarchy.";
                return false;
            }
            if (chosenNomineeIndex < 0 || chosenNomineeIndex >= motion.nomineeLordIds.Count)
            {
                reason = "Invalid nominee index.";
                return false;
            }

            LordState winner = state.GetLord(motion.nomineeLordIds[chosenNomineeIndex]);
            FiefState fief = state.GetFief(motion.targetFiefId);
            if (winner == null || fief == null)
            {
                reason = "Invalid nominee or target fief.";
                return false;
            }

            // Apply tyranny relation penalty to lords who voted for someone else
            for (int i = 0; i < motion.votes.Count; i++)
            {
                MotionVoteEntry v = motion.votes[i];
                if (v == null || v.lordId == rulerLordId || v.optionIndex == chosenNomineeIndex) continue;
                LordState voter = state.GetLord(v.lordId);
                if (voter != null)
                    voter.AdjustRelation(rulerLordId, -18);
            }

            TransferFiefOwnership(state, fief, winner, kingdom.id);
            fief.warContributions.Clear();
            motion.resolved = true;
            motion.daysRemaining = 0;
            motion.resolutionText = $"Royal Veto: {ruler.name} overrode council and granted fief to {winner.name}.";

            state.AddLog("Politics", motion.resolutionText, fief.fiefId);
            reason = motion.resolutionText;
            return true;
        }

        public static bool ResolveClanChallenge(
            CampaignState state,
            CongiaWorldBlueprint world,
            int challengeId,
            int choice,
            out PendingEncounter duelEncounter,
            out string reason)
        {
            duelEncounter = null;
            reason = null;

            if (state == null || world == null)
            {
                reason = "Invalid campaign state.";
                return false;
            }

            ClanChallengeEvent ev = FindClanChallenge(state, challengeId);
            if (ev == null || ev.resolved)
            {
                reason = "Clan challenge not found or already resolved.";
                return false;
            }

            LordState challenger = state.GetLord(ev.challengerLordId);
            LordState target = state.GetLord(ev.targetLordId);
            FiefState fief = state.GetFief(ev.disputedFiefId);
            if (challenger == null || target == null || fief == null)
            {
                ev.resolved = true;
                reason = "Challenge parties no longer valid.";
                return false;
            }

            CongiaFiefDef fDef = world.GetFief(fief.fiefId);
            string fiefName = fDef != null ? fDef.DisplayName : $"Fief #{fief.fiefId}";

            if (choice == 0) // Defend in ClanDuel PendingEncounter
            {
                duelEncounter = new PendingEncounter
                {
                    encounterId = state.AllocateId(),
                    kind = EncounterKind.ClanDuel,
                    fiefId = ev.disputedFiefId,
                    attackerLordId = ev.challengerLordId,
                    defenderLordId = ev.targetLordId,
                    isPlayerAttacker = challenger.isPlayer,
                    resolved = false
                };

                if (challenger.isPlayer || target.isPlayer)
                {
                    // Leave ev.resolved == false so CampaignBattleBridge.ApplyBattleOutcome resolves it after the duel!
                    state.hasActiveEncounter = true;
                    state.activeEncounter = duelEncounter;
                    reason = $"Clan Duel declared over {fiefName} between {challenger.name} and {target.name}!";
                    state.AddLog("Politics", reason, fief.fiefId);
                    return true;
                }
                else
                {
                    // AI vs AI Clan Duel resolved immediately by combat power
                    float challengerPow = challenger.army != null ? challenger.army.GetCombatPower() : 100f;
                    float targetPow = target.army != null ? target.army.GetCombatPower() : 100f;
                    ev.resolved = true;
                    duelEncounter.resolved = true;

                    if (challengerPow > targetPow)
                    {
                        TransferFiefOwnership(state, fief, challenger, challenger.kingdomId);
                        challenger.renown += 12f;
                        reason = $"{challenger.name} defeated {target.name} in a Clan Duel and seized {fiefName}!";
                    }
                    else
                    {
                        target.renown += 12f;
                        reason = $"{target.name} defeated {challenger.name} in a Clan Duel and kept {fiefName}!";
                    }
                    state.AddLog("Politics", reason, fief.fiefId);
                    return true;
                }
            }
            else if (choice == 1) // Pay Blood Tribute
            {
                if (target.gold < ev.bloodTributeCost)
                {
                    reason = $"Requires {ev.bloodTributeCost:0} uncia for Blood Tribute (have {target.gold:0}).";
                    return false;
                }

                target.gold -= ev.bloodTributeCost;
                challenger.gold += ev.bloodTributeCost;
                challenger.AdjustRelation(target.id, 6);
                ev.resolved = true;

                reason = $"{target.name} paid {ev.bloodTributeCost:0} uncia Blood Tribute to {challenger.name} to retain {fiefName}.";
                state.AddLog("Politics", reason, fief.fiefId);
                return true;
            }
            else if (choice == 2) // Cede disputedFiefId to challenger
            {
                TransferFiefOwnership(state, fief, challenger, challenger.kingdomId);
                target.renown = Math.Max(0f, target.renown - 5f);
                challenger.AdjustRelation(target.id, 12);
                ev.resolved = true;

                reason = $"{target.name} ceded {fiefName} to {challenger.name} to satisfy the Kurultai.";
                state.AddLog("Politics", reason, fief.fiefId);
                return true;
            }

            reason = "Invalid clan challenge choice (expected 0=Duel, 1=BloodTribute, 2=CedeFief).";
            return false;
        }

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
            float weight = ComputeCouncilVoteWeight(state, kingdom, lord, influenceSpent);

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

        // ----------------------------------------------------------------
        // Internal Politics: Lobbying, Factions, Independence & Throne Claim
        // ----------------------------------------------------------------

        public static bool LobbyLord(
            CampaignState state,
            int actorLordId,
            int targetLordId,
            float goldGift,
            float influenceSpent,
            out string reason)
        {
            reason = null;
            if (state == null)
            {
                reason = "Invalid campaign state.";
                return false;
            }
            if (actorLordId == targetLordId)
            {
                reason = "Cannot lobby yourself.";
                return false;
            }
            if (goldGift < 0f || influenceSpent < 0f || (goldGift <= 0f && influenceSpent <= 0f))
            {
                reason = "Must offer gold or spend influence to lobby.";
                return false;
            }

            LordState actor = state.GetLord(actorLordId);
            LordState target = state.GetLord(targetLordId);
            if (actor == null || target == null)
            {
                reason = "Lord not found.";
                return false;
            }
            if (actor.gold < goldGift)
            {
                reason = $"Requires {goldGift:0} uncia (have {actor.gold:0}).";
                return false;
            }
            if (actor.influence < influenceSpent)
            {
                reason = $"Requires {influenceSpent:0.#} Influence (have {actor.influence:0.#}).";
                return false;
            }

            actor.gold -= goldGift;
            target.gold += goldGift;
            actor.influence -= influenceSpent;

            float rawGain = (goldGift / 25f) + (influenceSpent * 1.2f);
            if (target.personality == LordPersonality.Mercantile && goldGift > 0f) rawGain *= 1.25f;
            if (target.personality == LordPersonality.Honorable && influenceSpent > 0f) rawGain *= 1.20f;

            int delta = Math.Max(2, Math.Min(35, (int)Math.Round(rawGain)));
            target.AdjustRelation(actor.id, delta);
            actor.AdjustRelation(target.id, Math.Max(1, delta / 2));

            reason = $"Lobbied {target.name} (+{delta} relation, now {target.GetRelation(actor.id)}).";
            return true;
        }

        public static bool CreateOrJoinFaction(
            CampaignState state,
            int lordId,
            FactionType type,
            string customName,
            out string reason)
        {
            reason = null;
            if (state == null)
            {
                reason = "Invalid campaign state.";
                return false;
            }

            LordState lord = state.GetLord(lordId);
            if (lord == null)
            {
                reason = "Lord not found.";
                return false;
            }

            KingdomState kingdom = state.GetKingdom(lord.kingdomId);
            if (kingdom == null)
            {
                reason = "Kingdom not found.";
                return false;
            }

            if (lord.isRuler && (type == FactionType.IndependenceLeague || type == FactionType.ClaimantFaction))
            {
                reason = "The reigning Sovereign cannot join a rebel or claimant faction.";
                return false;
            }

            LeaveFaction(state, lordId);

            if (kingdom.factions == null) kingdom.factions = new List<PoliticalFaction>();

            // Join existing faction of matching type (unless a distinct custom name was specified and doesn't match)
            for (int i = 0; i < kingdom.factions.Count; i++)
            {
                PoliticalFaction f = kingdom.factions[i];
                if (f == null || f.factionType != type) continue;
                if (string.IsNullOrWhiteSpace(customName) ||
                    string.Equals(f.name, customName.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    if (!f.memberLordIds.Contains(lordId))
                        f.memberLordIds.Add(lordId);
                    lord.factionId = f.factionId;
                    reason = $"Joined {f.name}.";
                    return true;
                }
            }

            string fName = !string.IsNullOrWhiteSpace(customName)
                ? customName.Trim()
                : $"{kingdom.name} {CampaignEnumHelpers.GetFactionTypeLabel(type)}";

            var created = new PoliticalFaction
            {
                factionId = state.AllocateId(),
                kingdomId = kingdom.id,
                factionType = type,
                name = fName,
                leaderLordId = lordId,
                memberLordIds = new List<int> { lordId }
            };

            kingdom.factions.Add(created);
            lord.factionId = created.factionId;

            if (lord.isPlayer)
                state.AddLog("Politics", $"{lord.name} founded the {fName} in {kingdom.name}.");

            reason = $"Founded {fName}.";
            return true;
        }

        public static bool LeaveFaction(CampaignState state, int lordId)
        {
            if (state == null) return false;
            LordState lord = state.GetLord(lordId);
            if (lord == null || lord.factionId <= 0) return false;

            KingdomState kingdom = state.GetKingdom(lord.kingdomId);
            if (kingdom != null && kingdom.factions != null)
            {
                for (int i = kingdom.factions.Count - 1; i >= 0; i--)
                {
                    PoliticalFaction f = kingdom.factions[i];
                    if (f == null || f.factionId != lord.factionId) continue;

                    f.memberLordIds.Remove(lordId);
                    if (f.memberLordIds.Count == 0)
                    {
                        kingdom.factions.RemoveAt(i);
                    }
                    else if (f.leaderLordId == lordId)
                    {
                        f.leaderLordId = f.memberLordIds[0];
                    }
                    break;
                }
            }

            lord.factionId = -1;
            return true;
        }

        public static bool DeclareIndependence(
            CampaignState state,
            CongiaWorldBlueprint world,
            int lordId,
            string newKingdomName,
            out int newKingdomId,
            out string reason)
        {
            newKingdomId = -1;
            reason = null;

            if (state == null || world == null)
            {
                reason = "Invalid campaign state.";
                return false;
            }

            LordState lord = state.GetLord(lordId);
            if (lord == null)
            {
                reason = "Lord not found.";
                return false;
            }
            if (lord.isRuler)
            {
                reason = "You are already the sovereign ruler of your kingdom.";
                return false;
            }

            KingdomState oldKingdom = state.GetKingdom(lord.kingdomId);
            if (oldKingdom == null)
            {
                reason = "Origin kingdom not found.";
                return false;
            }

            List<FiefState> lordFiefs = state.GetFiefsOwnedByLord(lordId);
            if (lordFiefs.Count == 0)
            {
                reason = "Must hold at least one fief to declare independence.";
                return false;
            }

            // Keep kingdom IDs compact (< 255) so WorldMapRenderer's GPU LUT Row 2.r encodes cleanly!
            int maxId = 0;
            for (int i = 0; i < state.kingdoms.Count; i++)
            {
                if (state.kingdoms[i] != null && state.kingdoms[i].id > maxId)
                    maxId = state.kingdoms[i].id;
            }
            newKingdomId = maxId + 1;

            // Gather rebel lords: initiator + allied IndependenceLeague faction members
            var rebelLords = new List<LordState> { lord };
            PoliticalFaction indFaction = FindFaction(oldKingdom, lord.factionId);
            if (indFaction != null && indFaction.factionType == FactionType.IndependenceLeague)
            {
                for (int i = 0; i < indFaction.memberLordIds.Count; i++)
                {
                    int mid = indFaction.memberLordIds[i];
                    if (mid == lordId) continue;
                    LordState ally = state.GetLord(mid);
                    if (ally != null && !ally.isRuler && ally.kingdomId == oldKingdom.id)
                        rebelLords.Add(ally);
                }
            }

            // Pick best capital fief from lord's owned fiefs
            FiefState capFief = lordFiefs[0];
            for (int i = 1; i < lordFiefs.Count; i++)
            {
                if (lordFiefs[i].tier > capFief.tier ||
                    (lordFiefs[i].tier == capFief.tier && lordFiefs[i].population > capFief.population))
                    capFief = lordFiefs[i];
            }

            string kName = !string.IsNullOrWhiteSpace(newKingdomName)
                ? newKingdomName.Trim()
                : $"Free Realm of {lord.houseName}";

            var newKingdom = new KingdomState
            {
                id = newKingdomId,
                name = kName,
                fullName = kName.StartsWith("Kingdom", StringComparison.OrdinalIgnoreCase) ||
                           kName.StartsWith("Republic", StringComparison.OrdinalIgnoreCase) ||
                           kName.StartsWith("Empire", StringComparison.OrdinalIgnoreCase)
                    ? kName
                    : $"Kingdom of {kName}",
                colorHex = !string.IsNullOrEmpty(lord.bannerColorHex) ? lord.bannerColorHex : "#D95F02",
                politicalSystem = oldKingdom.politicalSystem,
                rulerLordId = lord.id,
                capitalFiefId = capFief.fiefId,
                suzerainKingdomId = -1,
                treasury = 500f,
                vassalTaxRate = 0.15f,
                warExhaustion = 0f,
                nextElectionDay = oldKingdom.politicalSystem == PoliticalSystemType.MerchantRepublic
                    ? state.totalDays + RepublicElectionIntervalDays
                    : 0
            };

            // Seed diplomacy & tariffs with all existing kingdoms
            for (int i = 0; i < state.kingdoms.Count; i++)
            {
                KingdomState other = state.kingdoms[i];
                if (other == null) continue;
                bool isOld = other.id == oldKingdom.id;
                DiplomaticStance stance = isOld ? DiplomaticStance.Rival : DiplomaticStance.Neutral;
                int opinion = isOld ? -80 : 0;
                float tariff = isOld ? 0.40f : 0.10f;

                newKingdom.SetRelation(other.id, stance, opinion);
                newKingdom.SetTariff(other.id, tariff, false);
                other.SetRelation(newKingdomId, stance, opinion);
                other.SetTariff(newKingdomId, tariff, false);

                state.tradeDeals.Add(new KingdomTradeDeal
                {
                    kingdomA = Math.Min(other.id, newKingdomId),
                    kingdomB = Math.Max(other.id, newKingdomId),
                    isTradePact = false,
                    isEmbargo = false,
                    tariffRate = tariff,
                    expiresOnDay = -1
                });
            }

            state.kingdoms.Add(newKingdom);

            // Transfer all rebel lords and their fiefs to the new kingdom
            int totalRebelFiefs = 0;
            for (int i = 0; i < rebelLords.Count; i++)
            {
                LordState rl = rebelLords[i];
                LeaveFaction(state, rl.id);
                rl.kingdomId = newKingdomId;

                List<FiefState> rf = state.GetFiefsOwnedByLord(rl.id);
                for (int f = 0; f < rf.Count; f++)
                {
                    rf[f].ownerKingdomId = newKingdomId;
                    rf[f].occupierKingdomId = -1;
                    rf[f].occupierLordId = -1;
                    totalRebelFiefs++;
                }

                if (rl.id == lordId)
                {
                    rl.isRuler = true;
                    rl.rank = NobleRank.Sovereign;
                }
                else
                {
                    rl.rank = BuildingDatabase.GetRankForFiefCount(rf.Count, false);
                }
            }

            // Old sovereign holds a fierce grudge
            LordState oldRuler = state.GetLord(oldKingdom.rulerLordId);
            if (oldRuler != null)
                oldRuler.AdjustRelation(lordId, -60);

            state.RebuildLookupCaches();
            reason = $"{lord.name} declared independence, founding {newKingdom.fullName} with {rebelLords.Count} house(s) and {totalRebelFiefs} fief(s)!";
            state.AddLog("Politics", reason, capFief.fiefId);
            return true;
        }

        public static float GetThroneSupportRatio(
            CampaignState state,
            int lordId,
            out int supporters,
            out int totalPeers)
        {
            supporters = 0;
            totalPeers = 0;
            if (state == null) return 0f;

            LordState claimant = state.GetLord(lordId);
            if (claimant == null) return 0f;

            KingdomState kingdom = state.GetKingdom(claimant.kingdomId);
            if (kingdom == null) return 0f;

            List<LordState> kLords = state.GetLordsInKingdom(kingdom.id);
            for (int i = 0; i < kLords.Count; i++)
            {
                LordState peer = kLords[i];
                if (peer == null || peer.id == kingdom.rulerLordId) continue;

                totalPeers++;
                if (peer.id == lordId)
                {
                    supporters++;
                    continue;
                }

                bool sameFaction = claimant.factionId > 0 && peer.factionId == claimant.factionId;
                int relClaimant = peer.GetRelation(lordId);
                int relRuler = peer.GetRelation(kingdom.rulerLordId);

                if (sameFaction || relClaimant > relRuler + 10)
                    supporters++;
            }

            return totalPeers > 0 ? (float)supporters / totalPeers : 1f;
        }

        public static bool ClaimThrone(
            CampaignState state,
            CongiaWorldBlueprint world,
            int lordId,
            out string reason)
        {
            reason = null;
            if (state == null || world == null)
            {
                reason = "Invalid campaign state.";
                return false;
            }

            LordState claimant = state.GetLord(lordId);
            if (claimant == null)
            {
                reason = "Lord not found.";
                return false;
            }

            KingdomState kingdom = state.GetKingdom(claimant.kingdomId);
            if (kingdom == null)
            {
                reason = "Kingdom not found.";
                return false;
            }
            if (claimant.isRuler || kingdom.rulerLordId == lordId)
            {
                reason = "You already rule this kingdom.";
                return false;
            }

            LordState oldRuler = state.GetLord(kingdom.rulerLordId);
            float supportRatio = GetThroneSupportRatio(state, lordId, out int supporters, out int totalPeers);

            // MerchantRepublic election win check OR >60% noble support -> peaceful throne assumption
            bool republicElectionWin = kingdom.politicalSystem == PoliticalSystemType.MerchantRepublic &&
                                       oldRuler != null &&
                                       ComputeDogeElectionScore(state, claimant) > ComputeDogeElectionScore(state, oldRuler) * 1.15f;

            if (supportRatio > 0.60f || republicElectionWin)
            {
                SwapKingdomRuler(state, kingdom, oldRuler, claimant);
                if (oldRuler != null)
                    oldRuler.AdjustRelation(claimant.id, -35);

                string how = republicElectionWin && supportRatio <= 0.60f
                    ? "by Senate acclaim"
                    : $"with {Math.Round(supportRatio * 100f)}% noble backing ({supporters}/{totalPeers})";

                reason = $"{claimant.name} peacefully assumed leadership of {kingdom.fullName} {how}!";
                state.AddLog("Politics", reason, kingdom.capitalFiefId);
                return true;
            }

            // Otherwise: spark a Claimant rebellion / ruler-swap duel challenge!
            CreateOrJoinFaction(state, lordId, FactionType.ClaimantFaction, $"{claimant.houseName} Claimants", out _);
            if (oldRuler != null)
                oldRuler.AdjustRelation(claimant.id, -45);

            int duelFiefId = kingdom.capitalFiefId > 0 ? kingdom.capitalFiefId
                : (claimant.army != null ? claimant.army.currentFiefId : -1);

            if (claimant.isPlayer || (oldRuler != null && oldRuler.isPlayer))
            {
                var challenge = new PendingEncounter
                {
                    encounterId = state.AllocateId(),
                    kind = EncounterKind.FieldBattle,
                    fiefId = duelFiefId,
                    attackerLordId = claimant.id,
                    defenderLordId = oldRuler != null ? oldRuler.id : -1,
                    isPlayerAttacker = claimant.isPlayer,
                    resolved = false
                };

                state.hasActiveEncounter = true;
                state.activeEncounter = challenge;

                reason = $"Support was {Math.Round(supportRatio * 100f)}% (<=60%) — Claimant rebellion sparked! Defeat {(oldRuler != null ? oldRuler.name : "the Crown")} to seize the throne.";
                state.AddLog("Politics", reason, duelFiefId);
                return true;
            }
            else
            {
                // AI vs AI claimant rebellion resolved militarily
                float claimantPow = claimant.army != null ? claimant.army.GetCombatPower() : 100f;
                float rulerPow = (oldRuler != null && oldRuler.army != null) ? oldRuler.army.GetCombatPower() : 120f;

                if (claimantPow * (1f + supportRatio * 0.5f) > rulerPow)
                {
                    SwapKingdomRuler(state, kingdom, oldRuler, claimant);
                    reason = $"Claimant rebellion succeeded! {claimant.name} overthrew {oldRuler?.name} in {kingdom.name}.";
                }
                else
                {
                    claimant.renown = Math.Max(0f, claimant.renown - 10f);
                    reason = $"Claimant rebellion by {claimant.name} was crushed by {oldRuler?.name} in {kingdom.name}.";
                }

                state.AddLog("Politics", reason, duelFiefId);
                return true;
            }
        }

        // ----------------------------------------------------------------
        // Scoring & Domain Limit Helpers
        // ----------------------------------------------------------------

        public static int GetClanDomainLimit(LordState lord)
        {
            if (lord == null) return 2;
            return 2 + (int)(Math.Max(0f, lord.renown) / 35f);
        }

        public static float ComputeImperialAppointmentScore(
            CampaignState state,
            KingdomState kingdom,
            LordState nominee,
            float petitionInfluence,
            float charterGold)
        {
            if (nominee == null) return 0f;
            LordState ruler = kingdom != null ? state.GetLord(kingdom.rulerLordId) : null;
            float rulerRelation = ruler != null ? ruler.GetRelation(nominee.id) : 0f;
            return nominee.imperialMerit + rulerRelation + (petitionInfluence * 2.5f) + (charterGold / 15f);
        }

        public static float ComputeRepublicAuctionScore(
            CampaignState state,
            KingdomState kingdom,
            LordState bidder,
            float goldBid,
            float influenceSpent)
        {
            if (bidder == null) return 0f;
            int charterCount = CountActiveTradeCharters(state, bidder.id);
            int factionSupport = CountFactionAllies(kingdom, bidder);
            return goldBid + (influenceSpent * 12f) + (charterCount * 80f) + (factionSupport * 50f);
        }

        // ----------------------------------------------------------------
        // Internal Resolution & AI Participation
        // ----------------------------------------------------------------

        private static void RunAiParticipationOnMotion(
            CampaignState state,
            CongiaWorldBlueprint world,
            PoliticalMotion motion,
            Random rng)
        {
            KingdomState kingdom = state.GetKingdom(motion.kingdomId);
            if (kingdom == null) return;

            List<LordState> kLords = state.GetLordsInKingdom(kingdom.id);

            if (motion.motionType == MotionType.FiefGrant)
            {
                switch (kingdom.politicalSystem)
                {
                    case PoliticalSystemType.ImperialBureaucracy:
                        RunAiImperialPetitions(state, kingdom, motion, rng);
                        break;

                    case PoliticalSystemType.MerchantRepublic:
                        RunAiRepublicBids(state, kingdom, motion, kLords, rng);
                        break;

                    default: // FeudalMonarchy
                        RunAiFeudalFiefVotes(state, kingdom, motion, kLords);
                        break;
                }
                return;
            }

            // General council Yes/No voting by AI lords
            for (int i = 0; i < kLords.Count; i++)
            {
                LordState lord = kLords[i];
                if (lord == null || lord.isPlayer || motion.HasLordVoted(lord.id)) continue;

                int option = EvaluateAiYesNoOption(state, kingdom, lord, motion);
                float infSpend = (lord.influence > 40f && option == 1) ? 5f : 0f;
                CastVote(state, motion.motionId, lord.id, option, infSpend, out _);
            }
        }

        private static void RunAiFeudalFiefVotes(
            CampaignState state,
            KingdomState kingdom,
            PoliticalMotion motion,
            List<LordState> kLords)
        {
            if (motion.nomineeLordIds == null || motion.nomineeLordIds.Count == 0) return;

            for (int i = 0; i < kLords.Count; i++)
            {
                LordState voter = kLords[i];
                if (voter == null || voter.isPlayer || motion.HasLordVoted(voter.id)) continue;

                int bestIdx = 0;
                float bestAppeal = float.MinValue;
                for (int n = 0; n < motion.nomineeLordIds.Count; n++)
                {
                    int nomId = motion.nomineeLordIds[n];
                    LordState nom = state.GetLord(nomId);
                    if (nom == null) continue;

                    float appeal = (nomId == voter.id ? 60f : voter.GetRelation(nomId));
                    if (voter.factionId > 0 && voter.factionId == nom.factionId) appeal += 25f;
                    appeal += nom.renown * 0.2f;
                    if (appeal > bestAppeal)
                    {
                        bestAppeal = appeal;
                        bestIdx = n;
                    }
                }

                float spend = (motion.nomineeLordIds[bestIdx] == voter.id && voter.influence >= 15f) ? 8f : 0f;
                CastVote(state, motion.motionId, voter.id, bestIdx, spend, out _);
            }
        }

        private static void RunAiImperialPetitions(
            CampaignState state,
            KingdomState kingdom,
            PoliticalMotion motion,
            Random rng)
        {
            if (motion.nomineeLordIds == null) return;
            for (int i = 0; i < motion.nomineeLordIds.Count; i++)
            {
                LordState nom = state.GetLord(motion.nomineeLordIds[i]);
                if (nom == null || nom.isPlayer || motion.HasLordVoted(nom.id)) continue;

                float inf = nom.influence >= 16f ? Math.Min(15f, nom.influence * 0.35f) : 0f;
                if (inf >= 2f)
                    PetitionCrown(state, motion.motionId, nom.id, (float)Math.Round(inf), out _);

                if (nom.gold >= 500f && (nom.personality == LordPersonality.Ambitious || nom.personality == LordPersonality.Mercantile || rng.Next(2) == 0))
                {
                    float charter = Math.Min(250f, (nom.gold - 300f) * 0.45f);
                    if (charter >= 50f)
                        BuyImperialCharter(state, motion.motionId, nom.id, (float)Math.Round(charter), out _);
                }

                // Ensure AI nominee isn't re-processed every day if they couldn't spend
                if (!motion.HasLordVoted(nom.id))
                {
                    motion.votes.Add(new MotionVoteEntry
                    {
                        lordId = nom.id,
                        optionIndex = i,
                        influenceSpent = 0f,
                        goldBid = 0f,
                        weight = ComputeImperialAppointmentScore(state, kingdom, nom, 0f, 0f)
                    });
                }
            }
        }

        private static void RunAiRepublicBids(
            CampaignState state,
            KingdomState kingdom,
            PoliticalMotion motion,
            List<LordState> kLords,
            Random rng)
        {
            FiefState fief = state.GetFief(motion.targetFiefId);
            float fiefValuation = fief != null ? (220f + (int)fief.tier * 160f + fief.prosperity * 2.5f) : 300f;

            for (int i = 0; i < kLords.Count; i++)
            {
                LordState lord = kLords[i];
                if (lord == null || lord.isPlayer || motion.HasLordVoted(lord.id)) continue;

                // Only wealthy or ambitious AI senators bid
                if (lord.gold < 350f)
                {
                    // Record 0-bid participation so they don't re-evaluate every tick
                    motion.votes.Add(new MotionVoteEntry { lordId = lord.id, optionIndex = -1, goldBid = 0f, influenceSpent = 0f, weight = 0f });
                    continue;
                }

                float appetite = lord.personality == LordPersonality.Mercantile ? 0.55f
                    : (lord.personality == LordPersonality.Ambitious ? 0.65f : 0.38f);
                float maxSpend = Math.Min((lord.gold - 200f) * appetite, fiefValuation * (0.75f + (float)rng.NextDouble() * 0.45f));
                float bid = Math.Max(80f, (float)Math.Round(maxSpend));
                float inf = lord.influence >= 20f ? Math.Min(10f, (float)Math.Round(lord.influence * 0.25f)) : 0f;

                if (!SubmitRepublicBid(state, motion.motionId, lord.id, bid, inf, out _))
                {
                    motion.votes.Add(new MotionVoteEntry { lordId = lord.id, optionIndex = -1, goldBid = 0f, influenceSpent = 0f, weight = 0f });
                }
            }
        }

        private static int EvaluateAiYesNoOption(
            CampaignState state,
            KingdomState kingdom,
            LordState lord,
            PoliticalMotion motion)
        {
            float score = 0f;

            // Relation to proposer & shared faction
            if (motion.proposerLordId > 0)
            {
                score += lord.GetRelation(motion.proposerLordId) * 0.45f;
                LordState proposer = state.GetLord(motion.proposerLordId);
                if (proposer != null && lord.factionId > 0 && lord.factionId == proposer.factionId)
                    score += 35f;
            }

            PoliticalFaction myFaction = FindFaction(kingdom, lord.factionId);

            switch (motion.motionType)
            {
                case MotionType.DeclareWar:
                    if (lord.personality == LordPersonality.Warlike) score += 28f;
                    if (lord.personality == LordPersonality.Cautious || lord.personality == LordPersonality.Mercantile) score -= 22f;
                    if (myFaction != null && myFaction.factionType == FactionType.WarParty) score += 35f;
                    if (myFaction != null && myFaction.factionType == FactionType.MerchantGuild) score -= 30f;
                    if (kingdom.warExhaustion > 45f) score -= 30f;
                    break;

                case MotionType.ProposePeace:
                    score += kingdom.warExhaustion * 0.7f;
                    if (lord.personality == LordPersonality.Cautious || lord.personality == LordPersonality.Mercantile) score += 22f;
                    if (lord.personality == LordPersonality.Warlike) score -= 18f;
                    break;

                case MotionType.TradePact:
                    score += 18f;
                    if (lord.personality == LordPersonality.Mercantile) score += 30f;
                    if (myFaction != null && myFaction.factionType == FactionType.MerchantGuild) score += 35f;
                    break;

                case MotionType.Embargo:
                    if (lord.personality == LordPersonality.Mercantile) score -= 28f;
                    if (lord.personality == LordPersonality.Warlike) score += 14f;
                    if (myFaction != null && myFaction.factionType == FactionType.MerchantGuild) score -= 35f;
                    break;

                case MotionType.TariffChange:
                    score += lord.personality == LordPersonality.Mercantile ? 15f : 5f;
                    break;

                case MotionType.PoliticalLawReform:
                    if (myFaction != null && myFaction.factionType == FactionType.ReformistLeague) score += 45f;
                    if (lord.isRuler) score -= 20f;
                    if (motion.targetSystem == PoliticalSystemType.MerchantRepublic && lord.personality == LordPersonality.Mercantile)
                        score += 25f;
                    if (motion.targetSystem == PoliticalSystemType.NomadicClanMeritocracy && lord.personality == LordPersonality.Warlike)
                        score += 25f;
                    if (lord.personality == LordPersonality.Cautious) score -= 15f;
                    break;

                case MotionType.TaxLawChange:
                    if (lord.isRuler)
                        score += motion.newTaxRate > kingdom.vassalTaxRate ? 35f : -25f;
                    else
                        score += motion.newTaxRate < kingdom.vassalTaxRate ? 35f : -30f;
                    break;
            }

            return score >= 0f ? 1 : 0;
        }

        private static void ResolveMotion(
            CampaignState state,
            CongiaWorldBlueprint world,
            PoliticalMotion motion,
            Action<PoliticalMotion> onMotionPassed)
        {
            motion.resolved = true;
            motion.daysRemaining = 0;

            KingdomState kingdom = state.GetKingdom(motion.kingdomId);
            if (kingdom == null)
            {
                motion.resolutionText = "Motion voided: kingdom no longer exists.";
                return;
            }

            if (motion.motionType == MotionType.FiefGrant)
            {
                ResolveFiefGrantMotion(state, world, kingdom, motion);
                return;
            }

            // Tally Yes (1) vs No (0)
            float yesWeight = 0f;
            float noWeight = 0f;
            int rulerOption = -1;

            for (int i = 0; i < motion.votes.Count; i++)
            {
                MotionVoteEntry v = motion.votes[i];
                if (v == null) continue;
                if (v.optionIndex == 1) yesWeight += v.weight;
                else noWeight += v.weight;

                if (v.lordId == kingdom.rulerLordId)
                    rulerOption = v.optionIndex;
            }

            bool passed = yesWeight > noWeight || (Math.Abs(yesWeight - noWeight) < 0.001f && rulerOption == 1);

            if (!passed)
            {
                motion.resolutionText = $"Rejected ({yesWeight:0.0} Yes vs {noWeight:0.0} No): {motion.summary}.";
                state.AddLog("Politics", motion.resolutionText, motion.targetFiefId);
                return;
            }

            // Apply internal reforms directly; delegate external war/peace/trade actions via callback
            if (motion.motionType == MotionType.PoliticalLawReform)
            {
                PoliticalSystemType oldSys = kingdom.politicalSystem;
                kingdom.politicalSystem = motion.targetSystem;
                if (kingdom.politicalSystem == PoliticalSystemType.MerchantRepublic)
                    kingdom.nextElectionDay = state.totalDays + RepublicElectionIntervalDays;

                motion.resolutionText = $"Passed ({yesWeight:0.0} vs {noWeight:0.0}): {kingdom.name} reformed from {CampaignEnumHelpers.GetPoliticalSystemLabel(oldSys)} to {CampaignEnumHelpers.GetPoliticalSystemLabel(kingdom.politicalSystem)}!";
                state.AddLog("Politics", motion.resolutionText);
            }
            else if (motion.motionType == MotionType.TaxLawChange)
            {
                float clampedRate = Math.Max(0f, Math.Min(0.40f, motion.newTaxRate));
                kingdom.vassalTaxRate = clampedRate;
                motion.resolutionText = $"Passed ({yesWeight:0.0} vs {noWeight:0.0}): {kingdom.name} vassal tax law set to {Math.Round(clampedRate * 100f)}%.";
                state.AddLog("Politics", motion.resolutionText);
            }
            else
            {
                motion.resolutionText = $"Passed ({yesWeight:0.0} vs {noWeight:0.0}): {motion.summary}.";
                state.AddLog("Politics", motion.resolutionText, motion.targetFiefId);
                onMotionPassed?.Invoke(motion);
            }
        }

        private static void ResolveFiefGrantMotion(
            CampaignState state,
            CongiaWorldBlueprint world,
            KingdomState kingdom,
            PoliticalMotion motion)
        {
            FiefState fief = state.GetFief(motion.targetFiefId);
            if (fief == null)
            {
                RefundAllRepublicEscrows(state, motion, -1);
                motion.resolutionText = "Fief grant voided: fief not found.";
                return;
            }

            CongiaFiefDef fDef = world.GetFief(fief.fiefId);
            string fiefName = fDef != null ? fDef.DisplayName : $"Fief #{fief.fiefId}";
            LordState winner = null;

            if (kingdom.politicalSystem == PoliticalSystemType.ImperialBureaucracy)
            {
                float bestScore = float.MinValue;
                for (int i = 0; i < motion.nomineeLordIds.Count; i++)
                {
                    int nid = motion.nomineeLordIds[i];
                    LordState nom = state.GetLord(nid);
                    if (nom == null || nom.kingdomId != kingdom.id) continue;

                    MotionVoteEntry pet = motion.GetLordVote(nid);
                    float inf = pet != null ? pet.influenceSpent : 0f;
                    float gold = pet != null ? pet.goldBid : 0f;
                    float score = ComputeImperialAppointmentScore(state, kingdom, nom, inf, gold);

                    if (score > bestScore)
                    {
                        bestScore = score;
                        winner = nom;
                    }
                }

                if (winner != null)
                {
                    TransferFiefOwnership(state, fief, winner, kingdom.id);
                    winner.imperialMerit += 5f;
                    motion.resolutionText = $"Imperial Decree: {winner.name} appointed governor of {fiefName} (Merit score {bestScore:0.0}).";
                }
            }
            else if (kingdom.politicalSystem == PoliticalSystemType.MerchantRepublic)
            {
                int winnerLordId = -1;
                float bestScore = float.MinValue;
                float winningGoldBid = 0f;

                // Evaluate all actual bidders first
                for (int i = 0; i < motion.votes.Count; i++)
                {
                    MotionVoteEntry v = motion.votes[i];
                    if (v == null || v.optionIndex < 0) continue;
                    LordState bidder = state.GetLord(v.lordId);
                    if (bidder == null || bidder.kingdomId != kingdom.id) continue;

                    float score = ComputeRepublicAuctionScore(state, kingdom, bidder, v.goldBid, v.influenceSpent);
                    if (score > bestScore)
                    {
                        bestScore = score;
                        winner = bidder;
                        winnerLordId = bidder.id;
                        winningGoldBid = v.goldBid;
                    }
                }

                // Fallback to first nominee if nobody bid
                if (winner == null && motion.nomineeLordIds.Count > 0)
                {
                    winner = state.GetLord(motion.nomineeLordIds[0]);
                    winnerLordId = winner != null ? winner.id : -1;
                }

                // Winner's escrowed gold goes to kingdom treasury; ALL losing bidders get 100% refunded!
                if (winningGoldBid > 0f)
                    kingdom.treasury += winningGoldBid;

                RefundAllRepublicEscrows(state, motion, winnerLordId);

                if (winner != null)
                {
                    TransferFiefOwnership(state, fief, winner, kingdom.id);
                    motion.resolutionText = $"Senate Auction Won: {winner.name} claimed {fiefName} (bid {winningGoldBid:0} uncia, score {bestScore:0.0}); losing bids refunded.";
                }
            }
            else // FeudalMonarchy (or fallback)
            {
                int nomCount = motion.nomineeLordIds != null ? motion.nomineeLordIds.Count : 0;
                if (nomCount > 0)
                {
                    var tallies = new float[nomCount];
                    int rulerChoice = -1;

                    for (int i = 0; i < motion.votes.Count; i++)
                    {
                        MotionVoteEntry v = motion.votes[i];
                        if (v == null || v.optionIndex < 0 || v.optionIndex >= nomCount) continue;
                        tallies[v.optionIndex] += v.weight;
                        if (v.lordId == kingdom.rulerLordId)
                            rulerChoice = v.optionIndex;
                    }

                    int winIdx = 0;
                    float topWeight = tallies[0];
                    for (int i = 1; i < nomCount; i++)
                    {
                        bool better = tallies[i] > topWeight ||
                                      (Math.Abs(tallies[i] - topWeight) < 0.001f && i == rulerChoice);
                        if (better)
                        {
                            topWeight = tallies[i];
                            winIdx = i;
                        }
                    }

                    winner = state.GetLord(motion.nomineeLordIds[winIdx]);
                    if (winner != null)
                    {
                        TransferFiefOwnership(state, fief, winner, kingdom.id);
                        motion.resolutionText = $"Council Decree: {fiefName} granted to {winner.name} ({topWeight:0.0} vote weight).";
                    }
                }
            }

            if (winner == null)
            {
                LordState ruler = state.GetLord(kingdom.rulerLordId);
                if (ruler != null)
                    TransferFiefOwnership(state, fief, ruler, kingdom.id);
                motion.resolutionText = $"{fiefName} reverted to the Crown of {kingdom.name}.";
            }

            fief.warContributions.Clear();
            state.AddLog("Politics", motion.resolutionText, fief.fiefId);
        }

        private static void RefundAllRepublicEscrows(CampaignState state, PoliticalMotion motion, int winnerLordId)
        {
            if (motion == null || motion.votes == null) return;
            for (int i = 0; i < motion.votes.Count; i++)
            {
                MotionVoteEntry v = motion.votes[i];
                if (v == null || v.lordId == winnerLordId || v.goldBid <= 0f) continue;

                LordState loser = state.GetLord(v.lordId);
                if (loser != null)
                    loser.gold += v.goldBid;
            }
        }

        private static void ConductRepublicDogeElection(CampaignState state, KingdomState kingdom)
        {
            List<LordState> kLords = state.GetLordsInKingdom(kingdom.id);
            if (kLords.Count == 0) return;

            LordState winner = null;
            float bestScore = float.MinValue;

            for (int i = 0; i < kLords.Count; i++)
            {
                LordState candidate = kLords[i];
                if (candidate == null) continue;
                float score = ComputeDogeElectionScore(state, candidate);
                if (score > bestScore)
                {
                    bestScore = score;
                    winner = candidate;
                }
            }

            if (winner == null) return;
            LordState oldRuler = state.GetLord(kingdom.rulerLordId);
            if (oldRuler == null || oldRuler.id != winner.id)
            {
                SwapKingdomRuler(state, kingdom, oldRuler, winner);
                state.AddLog("Politics", $"Republic Election: {winner.name} of {winner.houseName} has been elected Doge of {kingdom.name}!");
            }
            else
            {
                state.AddLog("Politics", $"Republic Election: Doge {winner.name} has been re-elected to lead {kingdom.name}.");
            }
        }

        private static float ComputeDogeElectionScore(CampaignState state, LordState lord)
        {
            if (lord == null) return 0f;
            int charters = CountActiveTradeCharters(state, lord.id);
            List<LordState> peers = state.GetLordsInKingdom(lord.kingdomId);
            float relSum = 0f;
            int count = 0;
            for (int i = 0; i < peers.Count; i++)
            {
                if (peers[i] != null && peers[i].id != lord.id)
                {
                    relSum += peers[i].GetRelation(lord.id);
                    count++;
                }
            }
            float avgRel = count > 0 ? relSum / count : 0f;
            float incumbentBonus = lord.isRuler ? 30f : 0f;
            return (lord.gold * 0.15f) + (lord.influence * 4f) + (lord.renown * 3f) + (charters * 40f) + (avgRel * 2f) + incumbentBonus;
        }

        private static List<int> BuildFiefNominees(
            CampaignState state,
            CongiaWorldBlueprint world,
            KingdomState kingdom,
            FiefState fief,
            int occupyingLordId,
            List<LordState> kLords)
        {
            var scored = new List<(int lordId, float score)>(kLords.Count);
            List<int> fiefNeighbors = world.GetAllNeighbors(fief.fiefId);
            LordState ruler = state.GetLord(kingdom.rulerLordId);

            for (int i = 0; i < kLords.Count; i++)
            {
                LordState lord = kLords[i];
                if (lord == null) continue;

                List<FiefState> owned = state.GetFiefsOwnedByLord(lord.id);
                bool hasAdjacent = false;
                for (int o = 0; o < owned.Count; o++)
                {
                    if (fiefNeighbors.Contains(owned[o].fiefId))
                    {
                        hasAdjacent = true;
                        break;
                    }
                }

                float lowFiefBonus = Math.Max(0, 6 - owned.Count) * 14f;
                float warContrib = fief.GetWarContribution(lord.id) * 2.5f + (lord.id == occupyingLordId ? 45f : 0f);

                float score;
                if (kingdom.politicalSystem == PoliticalSystemType.ImperialBureaucracy)
                {
                    float rulerRel = ruler != null ? ruler.GetRelation(lord.id) : 0f;
                    score = lord.imperialMerit * 1.4f + rulerRel + warContrib * 0.6f + lowFiefBonus;
                }
                else
                {
                    score = warContrib + lord.renown * 0.45f + (hasAdjacent ? 30f : 0f) + lowFiefBonus;
                }

                scored.Add((lord.id, score));
            }

            scored.Sort((a, b) =>
            {
                int cmp = b.score.CompareTo(a.score);
                return cmp != 0 ? cmp : a.lordId.CompareTo(b.lordId);
            });

            var nominees = new List<int>();
            int limit = Math.Min(3, scored.Count);
            for (int i = 0; i < limit; i++)
                nominees.Add(scored[i].lordId);

            // ImperialBureaucracy & MerchantRepublic: ensure player is eligible if in this kingdom
            if (kingdom.politicalSystem == PoliticalSystemType.ImperialBureaucracy ||
                kingdom.politicalSystem == PoliticalSystemType.MerchantRepublic)
            {
                LordState player = state.GetPlayerLord();
                if (player != null && player.kingdomId == kingdom.id && !nominees.Contains(player.id))
                    nominees.Add(player.id);
            }

            return nominees;
        }

        private static LordState ResolveNomadicConqueror(
            CampaignState state,
            KingdomState kingdom,
            FiefState fief,
            int occupyingLordId,
            List<LordState> kLords)
        {
            LordState occ = state.GetLord(occupyingLordId);
            if (occ != null && occ.kingdomId == kingdom.id)
                return occ;

            // Fallback: highest war contributor on fief within kingdom
            LordState best = null;
            float bestPts = -1f;
            if (fief.warContributions != null)
            {
                for (int i = 0; i < fief.warContributions.Count; i++)
                {
                    LordContributionEntry c = fief.warContributions[i];
                    if (c == null) continue;
                    LordState l = state.GetLord(c.lordId);
                    if (l != null && l.kingdomId == kingdom.id && c.points > bestPts)
                    {
                        bestPts = c.points;
                        best = l;
                    }
                }
            }
            if (best != null) return best;

            LordState ruler = state.GetLord(kingdom.rulerLordId);
            return ruler ?? (kLords.Count > 0 ? kLords[0] : null);
        }

        private static void TrySpawnClanChallengeIfOverDomainLimit(
            CampaignState state,
            CongiaWorldBlueprint world,
            KingdomState kingdom,
            LordState holder,
            FiefState newlyWonFief,
            List<LordState> kLords)
        {
            int limit = GetClanDomainLimit(holder);
            int ownedCount = state.GetFiefsOwnedByLord(holder.id).Count;
            if (ownedCount <= limit) return;

            // Find an ambitious/warlike AI rival in the same kingdom
            LordState challenger = null;
            float bestScore = float.MinValue;

            for (int i = 0; i < kLords.Count; i++)
            {
                LordState cand = kLords[i];
                if (cand == null || cand.id == holder.id || cand.isPlayer) continue;

                float sc = 0f;
                if (cand.personality == LordPersonality.Ambitious) sc += 35f;
                else if (cand.personality == LordPersonality.Warlike) sc += 30f;
                sc -= cand.GetRelation(holder.id) * 0.4f;
                sc += cand.renown * 0.3f;
                sc += Math.Max(0, 6 - state.GetFiefsOwnedByLord(cand.id).Count) * 8f;

                if (sc > bestScore)
                {
                    bestScore = sc;
                    challenger = cand;
                }
            }

            if (challenger == null) return;

            CongiaFiefDef fDef = world.GetFief(newlyWonFief.fiefId);
            string fiefName = fDef != null ? fDef.DisplayName : $"Fief #{newlyWonFief.fiefId}";
            float tributeCost = Math.Max(180f, (float)Math.Round(150f + (int)newlyWonFief.tier * 120f + newlyWonFief.prosperity * 2f));

            var challenge = new ClanChallengeEvent
            {
                challengeId = state.AllocateId(),
                challengerLordId = challenger.id,
                targetLordId = holder.id,
                disputedFiefId = newlyWonFief.fiefId,
                bloodTributeCost = tributeCost,
                resolved = false,
                summary = $"{challenger.name} ({challenger.houseName}) challenges {holder.name} for {fiefName} (Domain Limit {ownedCount}/{limit})!"
            };

            state.clanChallenges.Add(challenge);
            state.AddLog("Politics", challenge.summary, newlyWonFief.fiefId);
        }

        private static void TransferFiefOwnership(CampaignState state, FiefState fief, LordState newOwner, int kingdomId)
        {
            int previousOwnerId = fief.ownerLordId;
            fief.ownerKingdomId = kingdomId;
            fief.ownerLordId = newOwner.id;
            fief.occupierKingdomId = -1;
            fief.occupierLordId = -1;

            // Update noble ranks of both involved lords
            newOwner.rank = BuildingDatabase.GetRankForFiefCount(state.GetFiefsOwnedByLord(newOwner.id).Count, newOwner.isRuler);
            if (previousOwnerId > 0 && previousOwnerId != newOwner.id)
            {
                LordState prev = state.GetLord(previousOwnerId);
                if (prev != null)
                    prev.rank = BuildingDatabase.GetRankForFiefCount(state.GetFiefsOwnedByLord(prev.id).Count, prev.isRuler);
            }
        }

        private static void SwapKingdomRuler(CampaignState state, KingdomState kingdom, LordState oldRuler, LordState newRuler)
        {
            if (oldRuler != null && oldRuler.id != newRuler.id)
            {
                oldRuler.isRuler = false;
                oldRuler.rank = BuildingDatabase.GetRankForFiefCount(state.GetFiefsOwnedByLord(oldRuler.id).Count, false);
            }

            newRuler.isRuler = true;
            newRuler.rank = NobleRank.Sovereign;
            kingdom.rulerLordId = newRuler.id;
        }

        private static float ComputeCouncilVoteWeight(
            CampaignState state,
            KingdomState kingdom,
            LordState lord,
            float influenceSpent)
        {
            switch (kingdom.politicalSystem)
            {
                case PoliticalSystemType.ImperialBureaucracy:
                    return 1f + Math.Max(0f, lord.imperialMerit) * 0.06f + influenceSpent * 0.40f + (lord.isRuler ? 3.0f : 0f);
                case PoliticalSystemType.MerchantRepublic:
                    int charters = CountActiveTradeCharters(state, lord.id);
                    return 1f + Math.Max(0f, lord.gold) * 0.002f + influenceSpent * 0.35f + charters * 1.2f + (lord.isRuler ? 1.0f : 0f);
                case PoliticalSystemType.NomadicClanMeritocracy:
                    return 1f + Math.Max(0f, lord.renown) * 0.08f + influenceSpent * 0.35f + (lord.isRuler ? 1.5f : 0f);
                default: // FeudalMonarchy
                    return 1f + Math.Max(0f, lord.influence) * 0.05f + influenceSpent * 0.45f + (int)lord.rank * 0.6f + (lord.isRuler ? 1.5f : 0f);
            }
        }

        private static bool ValidateFiefGrantAction(
            CampaignState state,
            int motionId,
            int lordId,
            PoliticalSystemType requiredSystem,
            out PoliticalMotion motion,
            out KingdomState kingdom,
            out LordState lord,
            out string reason)
        {
            motion = null;
            kingdom = null;
            lord = null;
            reason = null;

            if (state == null)
            {
                reason = "Invalid campaign state.";
                return false;
            }

            motion = FindMotion(state, motionId);
            if (motion == null || motion.resolved || motion.motionType != MotionType.FiefGrant)
            {
                reason = "No active fief grant motion found.";
                return false;
            }

            kingdom = state.GetKingdom(motion.kingdomId);
            lord = state.GetLord(lordId);
            if (kingdom == null || lord == null)
            {
                reason = "Invalid kingdom or lord.";
                return false;
            }
            if (kingdom.politicalSystem != requiredSystem)
            {
                reason = $"This action requires {CampaignEnumHelpers.GetPoliticalSystemLabel(requiredSystem)}.";
                return false;
            }
            if (lord.kingdomId != kingdom.id)
            {
                reason = "Lord does not belong to this kingdom.";
                return false;
            }

            return true;
        }

        private static int EnsureNomineeIndex(PoliticalMotion motion, int lordId)
        {
            if (motion.nomineeLordIds == null)
                motion.nomineeLordIds = new List<int>();
            int idx = motion.nomineeLordIds.IndexOf(lordId);
            if (idx < 0)
            {
                motion.nomineeLordIds.Add(lordId);
                idx = motion.nomineeLordIds.Count - 1;
            }
            return idx;
        }

        private static int CountActiveTradeCharters(CampaignState state, int lordId)
        {
            if (state == null || state.tradeCharters == null) return 0;
            int count = 0;
            for (int i = 0; i < state.tradeCharters.Count; i++)
            {
                LordTradeCharter ch = state.tradeCharters[i];
                if (ch != null && ch.isActive && ch.lordId == lordId)
                    count++;
            }
            return count;
        }

        private static int CountFactionAllies(KingdomState kingdom, LordState lord)
        {
            if (kingdom == null || lord == null || lord.factionId <= 0) return 0;
            PoliticalFaction f = FindFaction(kingdom, lord.factionId);
            if (f == null || f.memberLordIds == null) return 0;
            return Math.Max(0, f.memberLordIds.Count - 1);
        }

        private static PoliticalMotion FindMotion(CampaignState state, int motionId)
        {
            if (state == null || state.motions == null) return null;
            for (int i = 0; i < state.motions.Count; i++)
            {
                if (state.motions[i] != null && state.motions[i].motionId == motionId)
                    return state.motions[i];
            }
            return null;
        }

        private static ClanChallengeEvent FindClanChallenge(CampaignState state, int challengeId)
        {
            if (state == null || state.clanChallenges == null) return null;
            for (int i = 0; i < state.clanChallenges.Count; i++)
            {
                if (state.clanChallenges[i] != null && state.clanChallenges[i].challengeId == challengeId)
                    return state.clanChallenges[i];
            }
            return null;
        }

        private static PoliticalFaction FindFaction(KingdomState kingdom, int factionId)
        {
            if (kingdom == null || kingdom.factions == null || factionId <= 0) return null;
            for (int i = 0; i < kingdom.factions.Count; i++)
            {
                if (kingdom.factions[i] != null && kingdom.factions[i].factionId == factionId)
                    return kingdom.factions[i];
            }
            return null;
        }

        private static string BuildDefaultMotionSummary(CampaignState state, PoliticalMotion draft)
        {
            KingdomState targetK = state.GetKingdom(draft.targetKingdomId);
            string tkName = targetK != null ? targetK.name : $"Kingdom #{draft.targetKingdomId}";

            switch (draft.motionType)
            {
                case MotionType.DeclareWar: return $"Declare War on {tkName}";
                case MotionType.ProposePeace: return $"Propose Peace with {tkName}";
                case MotionType.TradePact: return $"Sign Trade Pact with {tkName}";
                case MotionType.TariffChange: return $"Adjust Tariff on {tkName} to {Math.Round(draft.newTaxRate * 100f)}%";
                case MotionType.Embargo: return $"Impose Trade Embargo on {tkName}";
                case MotionType.PoliticalLawReform: return $"Reform Government to {CampaignEnumHelpers.GetPoliticalSystemLabel(draft.targetSystem)}";
                case MotionType.TaxLawChange: return $"Set Vassal Tax Law to {Math.Round(draft.newTaxRate * 100f)}%";
                default: return draft.motionType.ToString();
            }
        }
    }
}
