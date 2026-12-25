using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    public static partial class UniversityPatronageEngine
    {
        // ----------------------------------------------------------------
        // Research Proposals, Voting, Grants, Great Works & Faction Drama
        // ----------------------------------------------------------------

        public static void GenerateProposals(CampaignState state, UniversityState uni, Random rng)
        {
            if (state == null || uni == null) return;
            if (rng == null) rng = new Random(state.seed ^ uni.universityId * 71 ^ state.year * 17);
            uni.EnsureLists();
            uni.proposals.Clear();
            uni.lastProposalYear = state.year;

            float quality = ComputeQualityScore(state, uni);
            var availableByFaculty = new Dictionary<ResearchFaculty, List<ResearchProposalTemplate>>
            {
                { ResearchFaculty.MilitaryEngineering, new List<ResearchProposalTemplate>() },
                { ResearchFaculty.EconomyIndustry, new List<ResearchProposalTemplate>() },
                { ResearchFaculty.Medicine, new List<ResearchProposalTemplate>() },
                { ResearchFaculty.StatecraftLaw, new List<ResearchProposalTemplate>() }
            };

            for (int i = 0; i < UniversityPatronageCatalog.ResearchTemplates.Length; i++)
            {
                ResearchProposalTemplate tpl = UniversityPatronageCatalog.ResearchTemplates[i];
                if (HasUniversityOrActiveEffect(uni, tpl.effectKey)) continue;
                availableByFaculty[tpl.faculty].Add(tpl);
            }

            ResearchFaculty[] faculties =
            {
                ResearchFaculty.MilitaryEngineering,
                ResearchFaculty.EconomyIndustry,
                ResearchFaculty.Medicine,
                ResearchFaculty.StatecraftLaw
            };

            for (int f = 0; f < faculties.Length; f++)
            {
                List<ResearchProposalTemplate> pool = availableByFaculty[faculties[f]];
                if (pool.Count == 0) continue;

                // Prefer proposals matching university quality; high quality unlocks Tier 4-5 breakthroughs
                var eligible = new List<ResearchProposalTemplate>();
                for (int k = 0; k < pool.Count; k++)
                {
                    if (quality + 8f >= pool[k].minQuality)
                        eligible.Add(pool[k]);
                }
                if (eligible.Count == 0) eligible.Add(pool[0]);

                ResearchProposalTemplate pick = eligible[rng.Next(eligible.Count)];
                // Small chance at high quality to surface a breakthrough if available
                if (quality >= 62f && !pick.isBreakthrough && rng.NextDouble() < 0.35)
                {
                    for (int k = 0; k < eligible.Count; k++)
                    {
                        if (eligible[k].isBreakthrough) { pick = eligible[k]; break; }
                    }
                }

                uni.proposals.Add(new ResearchProposal
                {
                    proposalId = state.AllocateId(),
                    faculty = pick.faculty,
                    tier = pick.tier,
                    riskLevel = pick.defaultRisk,
                    isBreakthrough = pick.isBreakthrough,
                    title = pick.title,
                    effectKey = pick.effectKey,
                    effectSummary = pick.effectSummary,
                    fundingCost = pick.baseCost,
                    durationDays = pick.baseDays,
                    minQuality = pick.minQuality,
                    statusLabel = "Open"
                });
            }
        }

        private static bool HasUniversityOrActiveEffect(UniversityState uni, string effectKey)
        {
            if (uni.HasCompletedEffect(effectKey)) return true;
            if (uni.activeGrants != null)
            {
                for (int i = 0; i < uni.activeGrants.Count; i++)
                {
                    if (uni.activeGrants[i] != null &&
                        string.Equals(uni.activeGrants[i].effectKey, effectKey, StringComparison.Ordinal))
                        return true;
                }
            }
            return false;
        }

        public static bool VoteOnProposal(
            CampaignState state,
            int lordId,
            int universityId,
            int proposalId,
            bool support,
            out string reason)
        {
            reason = null;
            EnsureInitialized(state);
            UniversityState uni = state?.dynasty?.GetUniversity(universityId);
            if (uni == null) { reason = "University not found."; return false; }

            int stake = GetStakePercent(uni, lordId);
            if (stake <= 0) { reason = "You must hold patronage shares to vote on research proposals."; return false; }

            ResearchProposal prop = FindProposal(uni, proposalId);
            if (prop == null) { reason = "Proposal not found."; return false; }

            if (support) prop.votesYes += stake;
            else prop.votesNo += stake;
            prop.statusLabel = prop.votesYes >= 25f ? "Endorsed" : (prop.votesNo >= 25f ? "Opposed" : "Debated");
            reason = $"Cast {stake}% stake vote {(support ? "for" : "against")} \"{prop.title}\".";
            return true;
        }

        public static bool CanAiSelectProposal(CampaignState state, LordState lord, ResearchProposal prop)
        {
            if (prop == null) return false;
            if (lord == null || lord.isPlayer) return true;
            if (prop.riskLevel != ResearchRiskLevel.Radical) return true;
            DynastyCharacter head = state?.dynasty?.GetHouseHead(lord.id);
            return head != null && head.HasTrait(CharacterTrait.Ambitious);
        }

        public static bool FundResearchGrant(
            CampaignState state,
            int lordId,
            int universityId,
            int proposalId,
            out ActiveResearchGrant grant,
            out string reason)
        {
            grant = null;
            reason = null;
            EnsureInitialized(state);
            LordState lord = state?.GetLord(lordId);
            UniversityState uni = state?.dynasty?.GetUniversity(universityId);
            if (lord == null || uni == null) { reason = "Invalid house or university."; return false; }
            if (!HasControllingStake(uni, lordId))
            {
                reason = "Controlling stake (51%+) or ownership required to fund research grants.";
                return false;
            }
            if (uni.activeGrants.Count >= UniversityPatronageCatalog.MaxConcurrentGrants)
            {
                reason = $"Maximum concurrent grants ({UniversityPatronageCatalog.MaxConcurrentGrants}) already active.";
                return false;
            }

            ResearchProposal prop = FindProposal(uni, proposalId);
            if (prop == null) { reason = "Proposal not found."; return false; }
            if (!CanAiSelectProposal(state, lord, prop))
            {
                reason = "Stable AI rulers avoid Radical research unless Ambitious.";
                return false;
            }
            float scaledCost = FiscalMonetaryEngine.ScaleCost(state, prop.fundingCost, lord.kingdomId);
            if (lord.gold < scaledCost)
            {
                reason = $"Grant requires {scaledCost:0} uncia (have {lord.gold:0}).";
                return false;
            }

            float quality = ComputeQualityScore(state, uni);
            FacultyAppointment dean = uni.FindFaculty(FacultyRole.Dean);
            float deanSkill = dean != null ? dean.skillRating : 35f;

            float failChance = UniversityPatronageCatalog.GetBaseRiskFailureChance(prop.riskLevel);
            // High quality & skilled Dean noticeably lower failure odds
            failChance *= Math.Max(0.25f, 1.15f - quality * 0.008f - deanSkill * 0.002f);
            float pushbackChance = UniversityPatronageCatalog.GetBaseRiskPushbackChance(prop.riskLevel, prop.faculty);

            lord.gold -= scaledCost;
            if (lord.isPlayer && scaledCost > 0f)
                CampaignStatsTracker.RecordUniversityGrant(state, scaledCost, $"Funded grant \"{prop.title}\" ({scaledCost:0}u).", uni.fiefId);
            grant = new ActiveResearchGrant
            {
                grantId = state.AllocateId(),
                proposalId = prop.proposalId,
                faculty = prop.faculty,
                tier = prop.tier,
                riskLevel = prop.riskLevel,
                isBreakthrough = prop.isBreakthrough,
                title = prop.title,
                effectKey = prop.effectKey,
                effectSummary = prop.effectSummary,
                fundingSpent = scaledCost,
                daysCompleted = 0f,
                durationDays = Math.Max(30, prop.durationDays),
                progressBoostPct = Math.Max(0f, prop.votesYes * 0.004f),
                failureChance = Math.Max(0.02f, Math.Min(0.65f, failChance)),
                pushbackChance = Math.Max(0f, Math.Min(0.85f, pushbackChance)),
                sponsorLordId = lordId
            };
            uni.activeGrants.Add(grant);
            uni.proposals.Remove(prop);

            state.dynasty.AddDrama(state, "University", prop.isBreakthrough ? 2 : 1,
                $"Funded Grant: {prop.title} ({uni.name})",
                $"Faculty: {UniversityPatronageCatalog.GetFacultyLabel(prop.faculty)} • Tier {prop.tier} • Risk: {prop.riskLevel} ({grant.failureChance * 100f:0}% fail risk).",
                -1, -1, lordId);
            reason = $"Funded \"{prop.title}\" ({scaledCost:0}u, ~{grant.durationDays}d).";
            return true;
        }

        public static void ResolveCompletedGrant(
            CampaignState state,
            CongiaWorldBlueprint world,
            UniversityState uni,
            ActiveResearchGrant grant,
            Random rng,
            bool? forceSuccess = null,
            bool forcePushback = false)
        {
            if (state?.dynasty == null || uni == null || grant == null) return;
            if (rng == null) rng = new Random(state.seed ^ grant.grantId * 97 ^ state.totalDays);

            uni.activeGrants.Remove(grant);
            LordState sponsor = state.GetLord(grant.sponsorLordId);
            bool succeeded = forceSuccess.HasValue ? forceSuccess.Value : (rng.NextDouble() >= grant.failureChance);

            // Radical/Ambitious projects risk faction pushback regardless of outcome
            if (forcePushback || (grant.pushbackChance > 0f && rng.NextDouble() < grant.pushbackChance))
            {
                TriggerFactionPushback(state, world, uni, grant, rng);
            }

            if (!succeeded)
            {
                uni.scandalPenalty = Math.Min(25f, uni.scandalPenalty + 4f + grant.tier * 1.5f);
                uni.scandalDaysRemaining = Math.Max(uni.scandalDaysRemaining, 90);
                uni.prestigeXp = Math.Max(0f, uni.prestigeXp - (8f + grant.tier * 3f));
                AddUniversityEvent(state, uni, UniversityEventKind.GrantFailure,
                    $"Grant Failed: {grant.title}",
                    $"Wasted {grant.fundingSpent:0} uncia at {uni.name}. Scandal temporarily lowers academic quality (-{4f + grant.tier * 1.5f:0.#}).",
                    -1, -1, -1, 0f, FacultyRole.Dean);
                state.dynasty.AddDrama(state, "University", 2,
                    $"Academic Scandal: \"{grant.title}\" failed at {uni.name}.",
                    $"{grant.fundingSpent:0} uncia lost; temporary quality dip applied.",
                    -1, -1, grant.sponsorLordId);
                return;
            }

            var rec = new CompletedResearchRecord
            {
                effectKey = grant.effectKey,
                title = grant.title,
                faculty = grant.faculty,
                tier = grant.tier,
                isBreakthrough = grant.isBreakthrough,
                completedDay = state.totalDays,
                universityId = uni.universityId,
                universityName = uni.name,
                sponsorLordId = grant.sponsorLordId,
                effectSummary = grant.effectSummary
            };
            uni.completedResearch.Add(rec);
            if (state.dynasty.houseResearchUnlocks == null) state.dynasty.houseResearchUnlocks = new List<CompletedResearchRecord>();
            if (!HasHouseUnlock(state, grant.sponsorLordId, grant.effectKey))
                state.dynasty.houseResearchUnlocks.Add(rec);

            float xpGain = grant.isBreakthrough ? (60f + grant.tier * 18f) : (18f + grant.tier * 14f);
            uni.prestigeXp += xpGain;
            float renownGain = grant.isBreakthrough ? (30f + grant.tier * 8f) : (8f + grant.tier * 4f);
            if (sponsor != null) sponsor.renown += renownGain;

            FacultyAppointment dean = uni.FindFaculty(FacultyRole.Dean);
            string authorName = dean != null && !string.IsNullOrEmpty(dean.externalName) ? dean.externalName : "College Faculty";
            int authorCharId = dean != null && dean.isDynastyMember ? dean.charId : -1;

            if (grant.isBreakthrough)
            {
                AddUniversityEvent(state, uni, UniversityEventKind.Breakthrough,
                    $"BREAKTHROUGH: {grant.title}!",
                    $"{uni.name} unlocked {grant.effectSummary}",
                    authorCharId, -1, -1, 0f, FacultyRole.Dean);
                if (sponsor != null && sponsor.isPlayer)
                    state.dynasty.QueueUniversityToast($"Breakthrough: {grant.title}!", uni.fiefId);
            }

            // Tier 3+ grants and all breakthroughs are permanently archived as Great Works
            if (grant.tier >= 3 || grant.isBreakthrough)
            {
                float quality = ComputeQualityScore(state, uni);
                ArchiveGreatWork(state, uni, grant.title, authorName, authorCharId,
                    grant.faculty, grant.tier, quality, grant.sponsorLordId,
                    grant.isBreakthrough ? "Landmark Breakthrough" : "Commissioned Treatise");
            }
            else
            {
                CheckPrestigeTierUpgrade(state, uni, grant.sponsorLordId);
                state.dynasty.AddDrama(state, "University", 2,
                    $"Grant Completed: {grant.title}",
                    $"{uni.name}: {grant.effectSummary} (+{renownGain:0} Renown).",
                    authorCharId, -1, grant.sponsorLordId);
            }
        }

        public static ArchivedGreatWorkRecord ArchiveGreatWork(
            CampaignState state,
            UniversityState uni,
            string title,
            string authorName,
            int authorCharId,
            ResearchFaculty faculty,
            int tier,
            float qualityScore,
            int sponsorLordId,
            string originSummary)
        {
            if (state?.dynasty == null || uni == null) return null;
            uni.EnsureLists();

            float ceilingBonus = tier >= 5 ? 6.5f : (tier == 4 ? 5.0f : (tier == 3 ? 3.5f : 2.0f));
            float renownAward = 15f + tier * 9f;
            float xpAward = 25f + tier * 15f;

            var gw = new ArchivedGreatWorkRecord
            {
                workId = state.AllocateId(),
                universityId = uni.universityId,
                title = title,
                authorName = string.IsNullOrEmpty(authorName) ? "Anonymous Scholar" : authorName,
                authorCharId = authorCharId,
                faculty = faculty,
                tier = Math.Max(1, Math.Min(5, tier)),
                qualityScore = (float)Math.Round(qualityScore, 1),
                renownAwarded = renownAward,
                qualityCeilingBonus = ceilingBonus,
                archivedDay = state.totalDays,
                dateString = state.GetDateString(),
                originSummary = originSummary ?? "Archived Treatise"
            };
            uni.greatWorks.Add(gw);
            uni.greatWorksCeilingBonus += ceilingBonus;
            uni.prestigeXp += xpAward;

            LordState sponsor = state.GetLord(sponsorLordId);
            if (sponsor != null) sponsor.renown += renownAward;
            DynastyCharacter author = authorCharId > 0 ? state.dynasty.GetCharacter(authorCharId) : null;
            if (author != null) { author.renown += renownAward * 0.6f; author.ClampStats(); }

            CheckPrestigeTierUpgrade(state, uni, sponsorLordId);
            AddUniversityEvent(state, uni, UniversityEventKind.GreatWorkArchived,
                $"Great Work Archived: \"{title}\"",
                $"+{renownAward:0} House Renown, +{ceilingBonus:0.#} Quality Ceiling at {uni.name}.",
                authorCharId, -1, -1, 0f, FacultyRole.Dean);
            state.dynasty.AddDrama(state, "University", 2,
                $"Great Work Archived at {uni.name}: \"{title}\"",
                $"By {gw.authorName} (Tier {gw.tier}, +{renownAward:0} Renown, +{ceilingBonus:0.#} ceiling).",
                authorCharId, -1, sponsorLordId);
            if (sponsor != null && sponsor.isPlayer)
                state.dynasty.QueueUniversityToast($"Great Work: \"{title}\" archived!", uni.fiefId);
            return gw;
        }

        public static void CheckPrestigeTierUpgrade(CampaignState state, UniversityState uni, int notifyLordId)
        {
            if (uni == null || uni.prestigeTier >= UniversityPatronageCatalog.MaxPrestigeTier) return;
            while (uni.prestigeTier < UniversityPatronageCatalog.MaxPrestigeTier)
            {
                float needed = UniversityPatronageCatalog.GetTierXpThreshold(uni.prestigeTier + 1);
                if (uni.prestigeXp < needed) break;
                uni.prestigeTier++;
                uni.dailyProfessorUpkeep += 10f;
                uni.baseTuition += 20f;
                LordState lord = state.GetLord(notifyLordId);
                if (lord != null) lord.renown += 15f;
                state.dynasty.AddDrama(state, "University", 3,
                    $"{uni.name} rose to Prestige Tier {uni.prestigeTier}!",
                    $"International acclaim expands tuition demand and scholarly quality ceiling (+15 Renown).",
                    -1, -1, notifyLordId);
                if (lord != null && lord.isPlayer)
                    state.dynasty.QueueUniversityToast($"{uni.name} reached Prestige Tier {uni.prestigeTier}!", uni.fiefId);
            }
        }

        public static void TriggerFactionPushback(
            CampaignState state,
            CongiaWorldBlueprint world,
            UniversityState uni,
            ActiveResearchGrant grant,
            Random rng)
        {
            LordState sponsor = state?.GetLord(grant.sponsorLordId);
            KingdomState kingdom = sponsor != null ? state.GetKingdom(sponsor.kingdomId) : null;
            if (sponsor == null || kingdom == null) return;

            int angeredCount = 0;
            int factionLeaderId = -1;
            string factionName = "Conservative Lords";

            if (kingdom.factions != null)
            {
                for (int i = 0; i < kingdom.factions.Count; i++)
                {
                    PoliticalFaction fac = kingdom.factions[i];
                    if (fac == null || fac.memberLordIds == null || fac.memberLordIds.Count == 0) continue;
                    // Conservative pushback targets WarParty/Claimant/Independence blocs (not ReformistLeague/MerchantGuild)
                    bool conservative = fac.factionType == FactionType.WarParty ||
                                        fac.factionType == FactionType.ClaimantFaction ||
                                        fac.factionType == FactionType.IndependenceLeague;
                    if (!conservative && i > 0) continue;

                    factionName = fac.name;
                    factionLeaderId = fac.leaderLordId;
                    for (int m = 0; m < fac.memberLordIds.Count; m++)
                    {
                        int mid = fac.memberLordIds[m];
                        if (mid == sponsor.id) continue;
                        LordState member = state.GetLord(mid);
                        if (member == null) continue;
                        int penalty = grant.riskLevel == ResearchRiskLevel.Radical ? -14 : -8;
                        member.AdjustRelation(sponsor.id, penalty);
                        angeredCount++;
                    }
                    break;
                }
            }

            if (angeredCount == 0 && state.lords != null)
            {
                for (int i = 0; i < state.lords.Count; i++)
                {
                    LordState other = state.lords[i];
                    if (other == null || other.id == sponsor.id || other.kingdomId != kingdom.id) continue;
                    if (other.personality == LordPersonality.Honorable || other.personality == LordPersonality.Cautious)
                    {
                        other.AdjustRelation(sponsor.id, grant.riskLevel == ResearchRiskLevel.Radical ? -12 : -7);
                        if (factionLeaderId <= 0) factionLeaderId = other.id;
                        angeredCount++;
                    }
                }
            }

            string motionNote = string.Empty;
            if (grant.riskLevel == ResearchRiskLevel.Radical && factionLeaderId > 0 && world != null)
            {
                LordState leader = state.GetLord(factionLeaderId);
                if (leader != null && leader.influence >= 25f)
                {
                    PoliticalMotion hostile = new PoliticalMotion
                    {
                        kingdomId = kingdom.id,
                        proposerLordId = leader.id,
                        motionType = MotionType.TaxLawChange,
                        newTaxRate = Math.Min(0.35f, Math.Max(0.05f, kingdom.vassalTaxRate + 0.05f)),
                        summary = $"Conservative Censure over {uni.name}'s \"{grant.title}\""
                    };
                    if (PoliticsSystem.ProposeMotion(state, world, hostile, out _))
                        motionNote = " A hostile council motion was tabled in protest!";
                }
            }

            AddUniversityEvent(state, uni, UniversityEventKind.FactionPushback,
                $"Faction Pushback: {factionName}",
                $"\"{grant.title}\" angered {angeredCount} conservative lord(s) (-{(grant.riskLevel == ResearchRiskLevel.Radical ? 14 : 8)} rel.).{motionNote}",
                -1, kingdom.id, factionLeaderId, 0f, FacultyRole.Dean);
            state.dynasty.AddDrama(state, "University", 2,
                $"Conservative Pushback against {uni.name}",
                $"{factionName} objected to \"{grant.title}\" ({angeredCount} lords angered).{motionNote}",
                -1, -1, sponsor.id);
        }

        private static bool HasHouseUnlock(CampaignState state, int lordId, string effectKey)
        {
            if (state?.dynasty?.houseResearchUnlocks == null) return false;
            for (int i = 0; i < state.dynasty.houseResearchUnlocks.Count; i++)
            {
                CompletedResearchRecord r = state.dynasty.houseResearchUnlocks[i];
                if (r != null && r.sponsorLordId == lordId &&
                    string.Equals(r.effectKey, effectKey, StringComparison.Ordinal))
                    return true;
            }
            return false;
        }

        private static ResearchProposal FindProposal(UniversityState uni, int proposalId)
        {
            if (uni?.proposals == null) return null;
            for (int i = 0; i < uni.proposals.Count; i++)
            {
                if (uni.proposals[i] != null && uni.proposals[i].proposalId == proposalId)
                    return uni.proposals[i];
            }
            return null;
        }
    }
}
