using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    /// <summary>
    /// Handles marriage & betrothal proposals, dowry, diplomatic alliances/truces,
    /// divorce fallout, and spouse fief co-governance queries (CanManageFief / GetSpouseLordId).
    /// </summary>
    public static class MarriageAndDivorceEngine
    {
        public static MarriageContract GetActiveMarriageForChar(CampaignState state, int charId, bool includeBetrothal = false)
        {
            if (state?.dynasty?.marriages == null || charId <= 0) return null;
            for (int i = 0; i < state.dynasty.marriages.Count; i++)
            {
                MarriageContract m = state.dynasty.marriages[i];
                if (m == null || !m.isActive || m.isDivorced) continue;
                if (!includeBetrothal && m.isBetrothal) continue;
                if (m.Involves(charId)) return m;
            }
            return null;
        }

        public static MarriageContract GetActiveMarriageForLord(CampaignState state, int lordId, bool includeBetrothal = false)
        {
            if (state?.dynasty == null || lordId <= 0) return null;
            DynastyCharacter head = state.dynasty.GetHouseHead(lordId);
            if (head == null) return null;
            return GetActiveMarriageForChar(state, head.charId, includeBetrothal);
        }

        /// <summary>
        /// Returns the lordId of the active married spouse of lordId, if that spouse is alive and landed (lordId > 0).
        /// Returns -1 for unmarried, betrothed-only, divorced, or consort-only spouses.
        /// </summary>
        public static int GetSpouseLordId(CampaignState state, int lordId)
        {
            if (state?.dynasty == null || lordId <= 0) return -1;
            DynastyCharacter head = state.dynasty.GetHouseHead(lordId);
            if (head == null || !head.isAlive) return -1;

            MarriageContract m = GetActiveMarriageForChar(state, head.charId, includeBetrothal: false);
            if (m == null) return -1;

            int spouseCharId = m.GetOtherChar(head.charId);
            DynastyCharacter spouse = state.dynasty.GetCharacter(spouseCharId);
            if (spouse == null || !spouse.isAlive) return -1;

            return spouse.lordId > 0 && spouse.lordId != lordId ? spouse.lordId : -1;
        }

        /// <summary>
        /// True when lordId owns the fief OR is actively married to the fief's owner (and not at war across kingdoms).
        /// Immediately returns false after divorce, death, or for betrothals/strangers.
        /// </summary>
        public static bool CanManageFief(CampaignState state, int lordId, FiefState fief)
        {
            if (state == null || fief == null || lordId <= 0) return false;
            if (fief.ownerLordId == lordId) return true;

            int spouseLordId = GetSpouseLordId(state, lordId);
            if (spouseLordId <= 0 || fief.ownerLordId != spouseLordId) return false;

            LordState a = state.GetLord(lordId);
            LordState b = state.GetLord(spouseLordId);
            if (a != null && b != null && a.kingdomId != b.kingdomId &&
                DiplomacyTradeSystem.AreAtWar(state, a.kingdomId, b.kingdomId))
            {
                return false;
            }
            return true;
        }

        public static bool AreCloseKin(DynastyCharacter a, DynastyCharacter b)
        {
            if (a == null || b == null) return false;
            if (a.charId == b.charId) return true;
            if (a.fatherCharId == b.charId || a.motherCharId == b.charId) return true;
            if (b.fatherCharId == a.charId || b.motherCharId == a.charId) return true;
            if (a.siblingCharIds != null && a.siblingCharIds.Contains(b.charId)) return true;
            if (b.siblingCharIds != null && b.siblingCharIds.Contains(a.charId)) return true;
            if (a.fatherCharId > 0 && a.fatherCharId == b.fatherCharId) return true;
            if (a.motherCharId > 0 && a.motherCharId == b.motherCharId) return true;
            return false;
        }

        public static float ComputeMarriageAcceptance(
            CampaignState state,
            int proposerLordId,
            int charAId,
            int charBId,
            float dowry,
            SkillTreeStore skills,
            out string breakdown)
        {
            breakdown = "";
            if (state?.dynasty == null) return 0f;

            DynastyCharacter a = state.dynasty.GetCharacter(charAId);
            DynastyCharacter b = state.dynasty.GetCharacter(charBId);
            if (a == null || b == null || !a.isAlive || !b.isAlive)
            {
                breakdown = "Invalid character.";
                return 0f;
            }

            float score = 40f;
            var notes = new List<string>();

            // Bond & relation
            CharacterBond bond = state.dynasty.FindBond(charAId, charBId);
            if (bond != null)
            {
                float bondMod = bond.affection * 0.25f + bond.trust * 0.20f + bond.respect * 0.20f - bond.rivalry * 0.35f;
                if (bond.HasBond(BondType.Lover)) { bondMod += 10f; notes.Add("Lover +10"); }
                else if (bond.HasBond(BondType.Friend)) { bondMod += 6f; notes.Add("Friend +6"); }
                score += bondMod;
                notes.Add($"Bond {FormatSigned(bondMod)}");
            }

            ActiveCourtshipRecord courtRec = CourtshipEngine.FindActiveCourtship(state, charAId, charBId);
            if (courtRec != null)
            {
                float cMod = courtRec.personalAffection * 0.20f + courtRec.houseApproval * 0.30f;
                if (cMod > 0.5f)
                {
                    score += cMod;
                    notes.Add($"Courtship {FormatSigned(cMod)}");
                }
            }

            // House heads relation if cross-house
            int houseA = a.originHouseLordId > 0 ? a.originHouseLordId : a.lordId;
            int houseB = b.originHouseLordId > 0 ? b.originHouseLordId : b.lordId;
            if (houseA > 0 && houseB > 0 && houseA != houseB)
            {
                LordState la = state.GetLord(houseA);
                LordState lb = state.GetLord(houseB);
                if (la != null && lb != null)
                {
                    float relMod = lb.GetRelation(la.id) * 0.28f;
                    if (Math.Abs(relMod) > 0.5f)
                    {
                        score += relMod;
                        notes.Add($"House Rel {FormatSigned(relMod)}");
                    }

                    if (la.kingdomId != lb.kingdomId)
                    {
                        DiplomaticStance st = DiplomacyTradeSystem.GetRelation(state, la.kingdomId, lb.kingdomId);
                        if (st == DiplomaticStance.War) { score -= 55f; notes.Add("At War -55"); }
                        else if (st == DiplomaticStance.Ally) { score += 18f; notes.Add("Allied +18"); }
                        else if (st == DiplomaticStance.Friendly) { score += 10f; notes.Add("Friendly +10"); }
                        else if (st == DiplomaticStance.Rival) { score -= 18f; notes.Add("Rival Realm -18"); }
                    }
                    else
                    {
                        score += 8f;
                        notes.Add("Same Realm +8");
                    }
                }
            }

            // Traits
            float compat = BondAndTraitEngine.ComputeTraitCompatibility(a, b);
            if (Math.Abs(compat) > 0.5f)
            {
                score += compat;
                notes.Add($"Traits {FormatSigned(compat)}");
            }

            // Dowry
            if (dowry > 0f)
            {
                float dowryBonus = Math.Min(35f, dowry / 15f);
                score += dowryBonus;
                notes.Add($"Dowry +{Math.Round(dowryBonus)}");
            }

            // Age gap
            int gap = Math.Abs(a.age - b.age);
            if (gap > 15)
            {
                float pen = Math.Min(20f, (gap - 15) * 0.8f);
                score -= pen;
                notes.Add($"Age Gap -{Math.Round(pen)}");
            }

            // Optional Charisma SkillTree bonus
            if (skills != null && proposerLordId == state.playerLordId)
            {
                float chBonus = skills.GetCharismaAcceptanceBonus() * 100f;
                if (chBonus > 0.1f)
                {
                    score += chBonus;
                    notes.Add($"Charisma +{Math.Round(chBonus)}");
                }
            }

            // Beauty, Education & Renown quality adjustments
            float beautyMod = ((a.beauty + b.beauty) * 0.5f - 50f) * 0.20f;
            float eduMod = ((a.education + b.education) * 0.5f - 35f) * 0.16f;
            float manorAcc = ManorAndCouncilCatalog.GetBanquetMarriageAcceptanceBonus(HouseCouncilAndManorEngine.GetActiveBanquetHallLevel(state, proposerLordId))
                + HouseCouncilAndManorEngine.ComputeCouncilBonuses(state, proposerLordId).marriageAcceptanceBonus;
            if (Math.Abs(beautyMod) > 0.5f) { score += beautyMod; notes.Add($"Beauty {FormatSigned(beautyMod)}"); }
            if (Math.Abs(eduMod) > 0.5f) { score += eduMod; notes.Add($"Edu {FormatSigned(eduMod)}"); }
            if (manorAcc > 0.1f) { score += manorAcc; notes.Add($"Manor/Council +{manorAcc:0.#}"); }

            float clamped = Math.Max(0f, Math.Min(100f, score));
            breakdown = string.Join(" | ", notes);
            return clamped;
        }

        public static bool CheckRankEligibility(
            CampaignState state,
            DynastyCharacter candidate,
            DynastyCharacter target,
            float dowry,
            out float missingScore,
            out string explanation)
        {
            missingScore = 0f;
            explanation = "Eligible match.";
            if (state == null || candidate == null || target == null)
            {
                explanation = "Invalid candidates.";
                return false;
            }

            NobleRank targetRank = target.lordId > 0
                ? (state.GetLord(target.lordId)?.rank ?? target.nobleRank)
                : target.nobleRank;

            if (targetRank <= NobleRank.Baron)
            {
                return true;
            }

            float reqBeauty = 0f, reqEdu = 0f, reqRenown = 0f;
            switch (targetRank)
            {
                case NobleRank.Count: reqBeauty = 45f; reqEdu = 25f; reqRenown = 10f; break;
                case NobleRank.Duke: reqBeauty = 60f; reqEdu = 45f; reqRenown = 28f; break;
                case NobleRank.GrandDuke: reqBeauty = 70f; reqEdu = 60f; reqRenown = 50f; break;
                case NobleRank.Sovereign: reqBeauty = 78f; reqEdu = 70f; reqRenown = 75f; break;
            }

            CharacterBond bond = state.dynasty?.FindBond(candidate.charId, target.charId);
            float courtshipOffset = bond != null ? Math.Max(0f, bond.affection * 0.25f) : 0f;
            ActiveCourtshipRecord activeCourt = CourtshipEngine.FindActiveCourtship(state, candidate.charId, target.charId);
            if (activeCourt != null)
            {
                courtshipOffset += activeCourt.personalAffection * 0.22f + activeCourt.houseApproval * 0.28f;
            }
            float dowryOffset = Math.Min(28f, Math.Max(0f, dowry) / 30f);
            float totalOffset = courtshipOffset + dowryOffset;

            float shortB = Math.Max(0f, reqBeauty - candidate.beauty);
            float shortE = Math.Max(0f, reqEdu - candidate.education);
            float shortR = Math.Max(0f, reqRenown - candidate.renown);
            float rawGap = shortB + shortE + shortR;

            missingScore = Math.Max(0f, rawGap - totalOffset);
            if (missingScore > 0.01f)
            {
                explanation = $"Rank {targetRank} requires Beauty {reqBeauty:0} ({candidate.beauty:0}), Edu {reqEdu:0} ({candidate.education:0}), Renown {reqRenown:0} ({candidate.renown:0}). Short by {missingScore:0} pts (after +{totalOffset:0} dowry/courtship offset).";
                return false;
            }
            explanation = totalOffset > 0.5f && rawGap > 0f
                ? $"Eligible via dowry/courtship offset (+{totalOffset:0} pts)."
                : $"Meets {targetRank} house standing.";
            return true;
        }

        public static void ComputeMarriageSettlement(
            CampaignState state,
            DynastyCharacter a,
            DynastyCharacter b,
            int proposerLordId,
            out float goldReward,
            out float renownReward,
            out float influenceReward)
        {
            goldReward = 0f;
            renownReward = 0f;
            influenceReward = 0f;
            if (state == null || a == null || b == null) return;

            int houseA = a.originHouseLordId > 0 ? a.originHouseLordId : a.lordId;
            DynastyCharacter ownChar = houseA == proposerLordId ? a : b;
            DynastyCharacter spouse = ownChar == a ? b : a;

            NobleRank spRank = spouse.lordId > 0
                ? (state.GetLord(spouse.lordId)?.rank ?? spouse.nobleRank)
                : spouse.nobleRank;

            int rankMult = (int)spRank + 1; // 1..5
            float qualityFactor = 0.6f + (ownChar.beauty * 0.005f) + (ownChar.education * 0.005f) + (int)ownChar.degree * 0.1f;

            renownReward = (float)Math.Round(6f * rankMult * qualityFactor, 1);
            influenceReward = (float)Math.Round(4f * rankMult * qualityFactor, 1);
            if (spRank >= NobleRank.Count)
            {
                goldReward = (float)Math.Round(85f * rankMult * qualityFactor, 0);
            }
        }

        public static bool CourtOrWoo(
            CampaignState state,
            int actorCharId,
            int targetCharId,
            Random rng,
            SkillTreeStore skills,
            out string reason)
        {
            const int CooldownDays = 21;
            reason = null;
            if (state?.dynasty == null)
            {
                reason = "Dynasty state unavailable.";
                return false;
            }
            DynastyCharacter actor = state.dynasty.GetCharacter(actorCharId);
            DynastyCharacter target = state.dynasty.GetCharacter(targetCharId);
            if (actor == null || target == null || !actor.isAlive || !target.isAlive || actor.charId == target.charId)
            {
                reason = "Invalid courtship target.";
                return false;
            }
            int cdLeft = (actor.lastCourtedDay + CooldownDays) - state.totalDays;
            if (cdLeft > 0)
            {
                reason = $"{actor.firstName} can court again in {cdLeft} days.";
                return false;
            }
            if (rng == null) rng = new Random(state.seed + state.totalDays * 41 + actor.charId);
            actor.lastCourtedDay = state.totalDays;

            float charm = (actor.beauty - 45f) * 0.004f + (actor.education - 30f) * 0.002f
                + (actor.HasTrait(CharacterTrait.Charismatic) ? 0.12f : 0f)
                + (skills != null && actor.lordId == state.playerLordId ? skills.GetCharismaAcceptanceBonus() * 0.4f : 0f);
            float banquetCharm = ManorAndCouncilCatalog.GetBanquetCourtshipCharmMult(HouseCouncilAndManorEngine.GetActiveBanquetHallLevel(state, actor.originHouseLordId));
            bool success = rng.NextDouble() <= Math.Max(0.20f, Math.Min(0.95f, (0.58f + charm) * banquetCharm));
            if (success)
            {
                BondAndTraitEngine.AdjustBond(state, actor.charId, target.charId, dAffection: 16, dTrust: 10, dRespect: 8, dRivalry: -6, skills: skills, syncLordRelation: false);
                reason = $"Courtship succeeded! {target.firstName} grew fond of {actor.firstName} (+Affection, +Marriage Acceptance).";
            }
            else
            {
                BondAndTraitEngine.AdjustBond(state, actor.charId, target.charId, dAffection: 3, dRespect: -2, syncLordRelation: false);
                reason = $"{target.firstName} remained reserved after {actor.firstName}'s courtship attempt.";
            }
            return true;
        }

        public static bool ProposeMarriage(
            CampaignState state,
            CongiaWorldBlueprint world,
            int proposerLordId,
            int charAId,
            int charBId,
            float dowry,
            bool isBetrothal,
            Random rng,
            SkillTreeStore skills,
            out MarriageContract contract,
            out string reason,
            bool forceAccept = false)
        {
            contract = null;
            reason = null;
            if (state?.dynasty == null)
            {
                reason = "Dynasty system unavailable.";
                return false;
            }

            DynastyCharacter a = state.dynasty.GetCharacter(charAId);
            DynastyCharacter b = state.dynasty.GetCharacter(charBId);
            if (a == null || b == null || !a.isAlive || !b.isAlive)
            {
                reason = "Both candidates must be living characters.";
                return false;
            }
            if (AreCloseKin(a, b))
            {
                reason = "Close kin cannot be wed or betrothed.";
                return false;
            }
            if (GetActiveMarriageForChar(state, a.charId, includeBetrothal: true) != null)
            {
                reason = $"{a.FullName} is already married or betrothed.";
                return false;
            }
            if (GetActiveMarriageForChar(state, b.charId, includeBetrothal: true) != null)
            {
                reason = $"{b.FullName} is already married or betrothed.";
                return false;
            }

            float safeDowry = Math.Max(0f, dowry);
            LordState proposer = state.GetLord(proposerLordId);
            if (proposer != null && proposer.gold < safeDowry)
            {
                reason = $"Requires {safeDowry:0} uncia dowry (have {proposer.gold:0}).";
                return false;
            }

            // Strict Beauty/Education/Renown rank gating (with dowry/courtship offset) unless forced
            if (!forceAccept)
            {
                if (!CheckRankEligibility(state, a, b, safeDowry, out _, out string gateMsg))
                {
                    reason = gateMsg;
                    return false;
                }
            }

            bool mustBetroth = isBetrothal || a.age < 18 || b.age < 18;
            float acceptPct = ComputeMarriageAcceptance(state, proposerLordId, charAId, charBId, safeDowry, skills, out _);
            double roll = rng != null ? rng.NextDouble() * 100.0 : 50.0;

            if (!forceAccept && roll > acceptPct)
            {
                BondAndTraitEngine.AdjustBond(state, a.charId, b.charId, dAffection: -6, dRespect: -5, dRivalry: 6, skills: skills);
                state.dynasty.AddDrama(state, "Marriage", 1,
                    $"Marriage offer between {a.FullName} and {b.FullName} was declined.",
                    $"Acceptance chance was {acceptPct:0}%.", a.charId, b.charId, proposerLordId);
                reason = $"Proposal declined ({acceptPct:0}% chance).";
                return false;
            }

            int houseA = a.originHouseLordId > 0 ? a.originHouseLordId : a.lordId;
            int houseB = b.originHouseLordId > 0 ? b.originHouseLordId : b.lordId;
            LordState la = state.GetLord(houseA);
            LordState lb = state.GetLord(houseB);

            if (proposer != null && safeDowry > 0f)
            {
                proposer.gold -= safeDowry;
                LordState receiver = (houseA == proposerLordId) ? lb : la;
                if (receiver != null && receiver.id != proposer.id)
                    receiver.gold += safeDowry;
            }

            contract = new MarriageContract
            {
                contractId = state.AllocateId(),
                charAId = a.charId,
                charBId = b.charId,
                houseALordId = houseA,
                houseBLordId = houseB,
                kingdomAId = a.kingdomId,
                kingdomBId = b.kingdomId,
                dowryGold = safeDowry,
                isBetrothal = mustBetroth,
                isActive = true,
                isDivorced = false,
                createdDay = state.totalDays,
                marriedDay = mustBetroth ? -1 : state.totalDays
            };

            state.dynasty.marriages.Add(contract);

            if (mustBetroth)
            {
                BondAndTraitEngine.AddBondTag(state, a.charId, b.charId, BondType.Betrothed);
                BondAndTraitEngine.AdjustBond(state, a.charId, b.charId, dAffection: 10, dTrust: 12, dRespect: 10, skills: skills);
                state.dynasty.AddDrama(state, "Marriage", 1,
                    $"Betrothal sealed between {a.FullName} and {b.FullName}.",
                    $"Dowry: {safeDowry:0} uncia. They will wed upon reaching age 18.",
                    a.charId, b.charId, proposerLordId);
                reason = $"Betrothal sealed between {a.FullName} and {b.FullName}.";
            }
            else
            {
                CompleteWedding(state, contract, skills);
                reason = $"Wedding celebrated! {a.FullName} wed {b.FullName}.";
                if (contract.formedAlliance)
                    reason += " Diplomatic alliance forged!";
                if (a.lordId > 0 && b.lordId > 0)
                    reason += " Spouse fief co-governance unlocked!";
            }

            return true;
        }

        public static void CompleteWedding(CampaignState state, MarriageContract contract, SkillTreeStore skills = null)
        {
            if (state?.dynasty == null || contract == null) return;
            DynastyCharacter a = state.dynasty.GetCharacter(contract.charAId);
            DynastyCharacter b = state.dynasty.GetCharacter(contract.charBId);
            if (a == null || b == null) return;

            contract.isBetrothal = false;
            contract.marriedDay = state.totalDays;
            a.spouseCharId = b.charId;
            b.spouseCharId = a.charId;

            BondAndTraitEngine.RemoveBondTag(state, a.charId, b.charId, BondType.Betrothed);
            BondAndTraitEngine.AddBondTag(state, a.charId, b.charId, BondType.Spouse);
            BondAndTraitEngine.AdjustBond(state, a.charId, b.charId, dAffection: 22, dTrust: 20, dRespect: 18, dRivalry: -15, skills: skills);

            // Elevate house & kingdom diplomacy
            if (contract.kingdomAId > 0 && contract.kingdomBId > 0 && contract.kingdomAId != contract.kingdomBId)
            {
                if (!DiplomacyTradeSystem.AreAtWar(state, contract.kingdomAId, contract.kingdomBId))
                {
                    DiplomaticStance cur = DiplomacyTradeSystem.GetRelation(state, contract.kingdomAId, contract.kingdomBId);
                    bool majorUnion = a.lordId > 0 || b.lordId > 0 || a.isHeir || b.isHeir || contract.dowryGold >= 200f;
                    if (majorUnion && cur != DiplomaticStance.Ally && cur != DiplomaticStance.Suzerain && cur != DiplomaticStance.Vassal)
                    {
                        DiplomacyTradeSystem.SetRelation(state, contract.kingdomAId, contract.kingdomBId, DiplomaticStance.Ally);
                        contract.formedAlliance = true;
                    }
                    else if (cur == DiplomaticStance.Neutral || cur == DiplomaticStance.Suspicion || cur == DiplomaticStance.Rival)
                    {
                        DiplomacyTradeSystem.SetRelation(state, contract.kingdomAId, contract.kingdomBId, DiplomaticStance.Friendly);
                    }

                    // Ensure a short goodwill truce exists so newlyweds do not immediately go to war
                    if (!DiplomacyTradeSystem.HasActiveTruce(state, contract.kingdomAId, contract.kingdomBId))
                    {
                        if (state.truces == null) state.truces = new List<TruceState>();
                        state.truces.Add(new TruceState
                        {
                            kingdomA = contract.kingdomAId,
                            kingdomB = contract.kingdomBId,
                            expiresOnDay = state.totalDays + 180
                        });
                    }
                }
            }

            // Award one-time Marriage Settlement bonus scaled by spouse rank & child stats
            string settlementNote = string.Empty;
            int awardLordId = contract.houseALordId > 0 ? contract.houseALordId : contract.houseBLordId;
            if (awardLordId > 0)
            {
                ComputeMarriageSettlement(state, a, b, awardLordId, out float sGold, out float sRenown, out float sInf);
                LordState awardLord = state.GetLord(awardLordId);
                if (awardLord != null)
                {
                    awardLord.gold += sGold;
                    awardLord.renown += sRenown;
                    awardLord.influence += sInf;
                    settlementNote = $" Settlement: +{sRenown:0.#} Renown, +{sInf:0.#} Influence" + (sGold > 0f ? $", +{sGold:0} uncia bride-price." : ".");
                }
            }

            state.dynasty.AddDrama(state, "Marriage", 2,
                $"Grand Wedding: {a.FullName} married {b.FullName}!",
                (contract.formedAlliance ? "A royal alliance now binds their two realms." : "Two noble houses are now united in marriage.") + settlementNote,
                a.charId, b.charId, contract.houseALordId);
            if (contract.houseALordId > 0) HouseCouncilAndManorEngine.ValidateAndPruneCouncil(state, contract.houseALordId);
            if (contract.houseBLordId > 0 && contract.houseBLordId != contract.houseALordId) HouseCouncilAndManorEngine.ValidateAndPruneCouncil(state, contract.houseBLordId);
        }

        public static bool BreakBetrothal(CampaignState state, int actorLordId, int contractId, out string reason)
        {
            reason = null;
            MarriageContract m = FindContract(state, contractId);
            if (m == null || !m.isActive || !m.isBetrothal)
            {
                reason = "Active betrothal not found.";
                return false;
            }

            m.isActive = false;
            m.endedDay = state.totalDays;
            BondAndTraitEngine.RemoveBondTag(state, m.charAId, m.charBId, BondType.Betrothed);
            BondAndTraitEngine.AddBondTag(state, m.charAId, m.charBId, BondType.Rival);
            BondAndTraitEngine.AdjustBond(state, m.charAId, m.charBId, dAffection: -25, dTrust: -30, dRespect: -20, dRivalry: 35);

            DynastyCharacter a = state.dynasty.GetCharacter(m.charAId);
            DynastyCharacter b = state.dynasty.GetCharacter(m.charBId);
            state.dynasty.AddDrama(state, "Marriage", 2,
                $"Betrothal Broken: {a?.FullName} & {b?.FullName}.",
                "House honor was bruised and bitter rivalry followed.",
                m.charAId, m.charBId, actorLordId);

            reason = "Betrothal broken (-Trust, +Rivalry).";
            return true;
        }

        public static bool Divorce(
            CampaignState state,
            CongiaWorldBlueprint world,
            int initiatorLordId,
            int contractId,
            DivorceReason divorceReason,
            out string reason)
        {
            reason = null;
            MarriageContract m = FindContract(state, contractId);
            if (m == null || !m.isActive || m.isBetrothal)
            {
                reason = "Active marriage not found.";
                return false;
            }

            LordState initiator = state.GetLord(initiatorLordId);
            float goldCost = 180f;
            float infCost = 12f;
            int scandalSeverity = 2;

            switch (divorceReason)
            {
                case DivorceReason.Infidelity:
                    bool provenAffair = HasDiscoveredAffairForContract(state, m);
                    goldCost = provenAffair ? 40f : 120f;
                    infCost = provenAffair ? 4f : 10f;
                    scandalSeverity = 3;
                    break;
                case DivorceReason.Barrenness:
                    goldCost = 150f;
                    infCost = 14f;
                    break;
                case DivorceReason.Incompatibility:
                    goldCost = 200f;
                    infCost = 16f;
                    break;
                case DivorceReason.Politics:
                    goldCost = 260f;
                    infCost = 20f;
                    scandalSeverity = 3;
                    break;
            }

            if (initiator != null)
            {
                if (initiator.gold < goldCost)
                {
                    reason = $"Divorce settlement requires {goldCost:0} uncia (have {initiator.gold:0}).";
                    return false;
                }
                initiator.gold -= goldCost;
                initiator.influence = Math.Max(0f, initiator.influence - infCost);
            }

            m.isActive = false;
            m.isDivorced = true;
            m.divorceReason = divorceReason;
            m.endedDay = state.totalDays;

            DynastyCharacter a = state.dynasty.GetCharacter(m.charAId);
            DynastyCharacter b = state.dynasty.GetCharacter(m.charBId);
            if (a != null && a.spouseCharId == m.charBId) a.spouseCharId = -1;
            if (b != null && b.spouseCharId == m.charAId) b.spouseCharId = -1;

            BondAndTraitEngine.RemoveBondTag(state, m.charAId, m.charBId, BondType.Spouse);
            BondAndTraitEngine.AddBondTag(state, m.charAId, m.charBId, BondType.ExSpouse);
            BondAndTraitEngine.AddBondTag(state, m.charAId, m.charBId,
                divorceReason == DivorceReason.Infidelity || divorceReason == DivorceReason.Politics ? BondType.Nemesis : BondType.Rival);
            BondAndTraitEngine.AdjustBond(state, m.charAId, m.charBId, dAffection: -50, dTrust: -45, dRespect: -30, dRivalry: 50);

            // Break diplomatic alliance formed by this marriage
            if (m.kingdomAId > 0 && m.kingdomBId > 0 && m.kingdomAId != m.kingdomBId)
            {
                DiplomaticStance cur = DiplomacyTradeSystem.GetRelation(state, m.kingdomAId, m.kingdomBId);
                if (m.formedAlliance || cur == DiplomaticStance.Ally)
                {
                    DiplomaticStance next = divorceReason == DivorceReason.Incompatibility
                        ? DiplomaticStance.Suspicion
                        : DiplomaticStance.Rival;
                    DiplomacyTradeSystem.SetRelation(state, m.kingdomAId, m.kingdomBId, next);
                }
            }

            // House feud opinion penalty
            if (m.houseALordId > 0 && m.houseBLordId > 0 && m.houseALordId != m.houseBLordId)
            {
                LordState la = state.GetLord(m.houseALordId);
                LordState lb = state.GetLord(m.houseBLordId);
                if (la != null && lb != null)
                {
                    la.AdjustRelation(lb.id, -30);
                    lb.AdjustRelation(la.id, -30);
                }
            }

            state.dynasty.AddDrama(state, "Divorce", scandalSeverity,
                $"Scandalous Divorce ({divorceReason}): {a?.FullName} & {b?.FullName}.",
                $"Cost {goldCost:0} uncia, {infCost:0} influence. Alliance broken and spouse fief access revoked.",
                m.charAId, m.charBId, initiatorLordId);

            reason = $"Divorce finalized ({divorceReason}). Spouse fief access revoked" +
                     (m.formedAlliance ? " and alliance broken." : ".");
            return true;
        }

        private static bool HasDiscoveredAffairForContract(CampaignState state, MarriageContract m)
        {
            if (state?.dynasty?.secrets == null || m == null) return false;
            for (int i = 0; i < state.dynasty.secrets.Count; i++)
            {
                SecretRecord s = state.dynasty.secrets[i];
                if (s != null && s.isDiscovered && s.kind == SecretKind.Affair &&
                    (s.subjectCharId == m.charAId || s.subjectCharId == m.charBId ||
                     s.partnerCharId == m.charAId || s.partnerCharId == m.charBId))
                {
                    return true;
                }
            }
            return false;
        }

        public static MarriageContract FindContract(CampaignState state, int contractId)
        {
            if (state?.dynasty?.marriages == null) return null;
            for (int i = 0; i < state.dynasty.marriages.Count; i++)
            {
                if (state.dynasty.marriages[i] != null && state.dynasty.marriages[i].contractId == contractId)
                    return state.dynasty.marriages[i];
            }
            return null;
        }

        private static string FormatSigned(float v) => v >= 0f ? $"+{Math.Round(v)}" : $"{Math.Round(v)}";
    }
}
