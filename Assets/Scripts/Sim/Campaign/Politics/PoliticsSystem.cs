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
    public static partial class PoliticsSystem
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

    }
}
