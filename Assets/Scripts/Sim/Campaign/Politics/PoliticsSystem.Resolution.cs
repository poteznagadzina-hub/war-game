using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    public static partial class PoliticsSystem
    {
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
                LordState proposer = state.GetLord(motion.proposerLordId);
                int diploBonus = CharacterSystem.GetDiplomacyOpinionBonus(proposer);
                score += (lord.GetRelation(motion.proposerLordId) + diploBonus) * 0.45f;
                if (proposer != null && lord.factionId > 0 && lord.factionId == proposer.factionId)
                    score += 35f;
            }

            // Ruler's Intrigue resists hostile law reforms and faction pressure motions
            if (motion.motionType == MotionType.PoliticalLawReform || motion.motionType == MotionType.TaxLawChange)
            {
                LordState ruler = state.GetLord(kingdom.rulerLordId);
                if (ruler != null && motion.proposerLordId != ruler.id)
                {
                    float resist = CharacterSystem.GetIntrigueResistanceMultiplier(ruler);
                    if (score > 0f) score *= resist;
                }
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
                case MotionType.RecruitmentPact:
                    score += 16f + (lord.personality == LordPersonality.Warlike || lord.personality == LordPersonality.Ambitious ? 26f : 0f) + (myFaction != null && myFaction.factionType == FactionType.WarParty ? 28f : 0f);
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
                case MotionType.RecruitmentPact: return $"Sign Recruitment Deal with {tkName}";
                case MotionType.TariffChange: return $"Adjust Tariff on {tkName} to {Math.Round(draft.newTaxRate * 100f)}%";
                case MotionType.Embargo: return $"Impose Trade Embargo on {tkName}";
                case MotionType.PoliticalLawReform: return $"Reform Government to {CampaignEnumHelpers.GetPoliticalSystemLabel(draft.targetSystem)}";
                case MotionType.TaxLawChange: return $"Set Vassal Tax Law to {Math.Round(draft.newTaxRate * 100f)}%";
                default: return draft.motionType.ToString();
            }
        }
    }
}
