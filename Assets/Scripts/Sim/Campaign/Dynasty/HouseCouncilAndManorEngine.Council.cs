using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    public static partial class HouseCouncilAndManorEngine
    {
        private static readonly string[] NotableMaleNames =
        {
            "Alden", "Bram", "Corin", "Darian", "Edric", "Faelan", "Garrick", "Henrik",
            "Ivo", "Joran", "Kenelm", "Loric", "Marek", "Nolan", "Oswin", "Perrin",
            "Rowan", "Soren", "Tobias", "Ulric", "Valen", "Willem"
        };

        private static readonly string[] NotableFemaleNames =
        {
            "Aela", "Brenna", "Clara", "Dalia", "Elise", "Freya", "Gwen", "Helena",
            "Iris", "Johanna", "Klara", "Linnea", "Maren", "Nadia", "Orla", "Petra",
            "Roslyn", "Sybil", "Tessa", "Vespera", "Willa", "Ysolde"
        };

        private static readonly string[] NotableEpithets =
        {
            "the Clerk", "of the Guild", "the Bailiff", "the Scribe", "the Surveyor",
            "the Steward", "the Chronicler", "the Herald", "the Constable", "the Factor",
            "the Reeve", "the Scholar", "the Mason", "the Archivist", "the Quartermaster"
        };

        private static readonly CharacterTrait[] NotableTraitPool =
        {
            CharacterTrait.Honorable, CharacterTrait.Deceitful, CharacterTrait.Paranoid,
            CharacterTrait.Ambitious, CharacterTrait.Charismatic, CharacterTrait.Chaste,
            CharacterTrait.Jealous, CharacterTrait.Vengeful
        };

        public static HouseCouncilBonuses ComputeCouncilBonuses(CampaignState state, int houseLordId)
        {
            if (state?.dynasty == null || houseLordId <= 0) return HouseCouncilBonuses.Identity;
            HouseManorState manor = state.dynasty.GetManor(houseLordId);
            if (manor == null) return HouseCouncilBonuses.Identity;

            int cap = ManorAndCouncilCatalog.GetCouncilSeatCapacity(manor.councilRoomLevel);
            bool active = IsManorActive(state, houseLordId);
            int seated = 0;
            float mPts = 0f, sPts = 0f, dPts = 0f, iPts = 0f, vPts = 0f, schPts = 0f;

            if (manor.councilMemberCharIds != null)
            {
                for (int i = 0; i < manor.councilMemberCharIds.Count; i++)
                {
                    DynastyCharacter c = state.dynasty.GetCharacter(manor.councilMemberCharIds[i]);
                    if (c == null || !c.isAlive) continue;
                    if (!active)
                    {
                        seated++;
                        continue;
                    }
                    if (seated >= cap) break;
                    if (!IsEligiblePresence(state, houseLordId, c, out _)) continue;
                    seated++;
                    mPts += ManorAndCouncilCatalog.ComputeStatBonusPoints(c.martial);
                    sPts += ManorAndCouncilCatalog.ComputeStatBonusPoints(c.stewardship);
                    dPts += ManorAndCouncilCatalog.ComputeStatBonusPoints(c.diplomacy);
                    iPts += ManorAndCouncilCatalog.ComputeStatBonusPoints(c.intrigue);
                    vPts += ManorAndCouncilCatalog.ComputeStatBonusPoints(c.valor);
                    schPts += ManorAndCouncilCatalog.ComputeScholarshipPoints(c);
                }
            }

            return HouseCouncilBonuses.FromPointSums(seated, cap, active, mPts, sPts, dPts, iPts, vPts, schPts);
        }

        public static bool IsMarriedOutToOtherHouse(CampaignState state, int houseLordId, DynastyCharacter c)
        {
            if (state?.dynasty == null || c == null || c.spouseCharId <= 0) return false;
            DynastyCharacter sp = state.dynasty.GetCharacter(c.spouseCharId);
            if (sp == null || !sp.isAlive) return false;
            if (sp.lordId == houseLordId) return false; // Spouse of this House Head stays here
            if (sp.lordId > 0 && sp.lordId != houseLordId) return true; // Married to another landed House Head

            if (c.originHouseLordId == houseLordId && !sp.isMinorSuitor &&
                sp.originHouseLordId > 0 && sp.originHouseLordId != houseLordId &&
                state.GetLord(sp.originHouseLordId) != null)
            {
                if (c.gender == Gender.Female && sp.gender == Gender.Male) return true;
                if (c.gender == sp.gender && c.charId > sp.charId) return true;
            }
            return false;
        }

        public static bool BelongsToHouseCourt(CampaignState state, int houseLordId, DynastyCharacter c)
        {
            if (state?.dynasty == null || c == null || houseLordId <= 0) return false;
            if (c.isLocalNotable) return c.originHouseLordId == houseLordId;

            DynastyCharacter head = state.dynasty.GetHouseHead(houseLordId);
            if (head != null && head.spouseCharId == c.charId && c.lordId <= 0) return true;

            if (c.originHouseLordId == houseLordId && c.lordId <= 0 && (head == null || c.charId != head.charId))
            {
                return !IsMarriedOutToOtherHouse(state, houseLordId, c);
            }

            // Resident consort/spouse of a house member
            if (c.lordId <= 0 && c.spouseCharId > 0)
            {
                DynastyCharacter sp = state.dynasty.GetCharacter(c.spouseCharId);
                if (sp != null && sp.isAlive && sp.originHouseLordId == houseLordId && !IsMarriedOutToOtherHouse(state, houseLordId, sp))
                {
                    if (c.isMinorSuitor || (c.gender == Gender.Female && sp.gender == Gender.Male) || (c.gender == sp.gender && c.charId < sp.charId))
                        return true;
                }
            }
            return false;
        }

        private static bool IsEligiblePresence(CampaignState state, int houseLordId, DynastyCharacter c, out string reason)
        {
            reason = null;
            if (c == null || !c.isAlive) { reason = "Character is deceased."; return false; }
            if (CaptivitySystem.IsCharacterImprisoned(state, c.charId)) { reason = "Currently held in captivity."; return false; }
            if (c.age < ManorAndCouncilCatalog.MinCouncilAge) { reason = $"Must be at least {ManorAndCouncilCatalog.MinCouncilAge} years old."; return false; }

            DynastyCharacter head = state.dynasty.GetHouseHead(houseLordId);
            if (c.lordId > 0 || (head != null && c.charId == head.charId)) { reason = "House Heads cannot occupy a council seat."; return false; }

            if (!BelongsToHouseCourt(state, houseLordId, c))
            {
                if (IsMarriedOutToOtherHouse(state, houseLordId, c))
                    reason = "Married out to another Great House's court.";
                else
                    reason = "Does not reside at this house's court.";
                return false;
            }

            if (UniversityAndTrainingEngine.GetActiveEnrollment(state, c.charId) != null)
            {
                reason = "Away studying at a Capital University.";
                return false;
            }

            if (c.isWarCompanion)
            {
                LordState lord = state.GetLord(houseLordId);
                if (lord?.army != null && lord.army.isMoving)
                {
                    reason = "Away marching on campaign as a War Companion.";
                    return false;
                }
            }

            return true;
        }

        public static bool CanSitOnCouncil(CampaignState state, int houseLordId, DynastyCharacter c, out string reason)
        {
            if (!IsEligiblePresence(state, houseLordId, c, out reason)) return false;
            if (c.isCouncilMember && c.councilHouseLordId != houseLordId)
            {
                reason = "Already serving on another house's council.";
                return false;
            }
            return true;
        }

        public static void ValidateAndPruneCouncil(CampaignState state, int houseLordId)
        {
            HouseManorState manor = state?.dynasty?.GetManor(houseLordId);
            if (manor?.councilMemberCharIds == null) return;

            int cap = ManorAndCouncilCatalog.GetCouncilSeatCapacity(manor.councilRoomLevel);
            for (int i = manor.councilMemberCharIds.Count - 1; i >= 0; i--)
            {
                int charId = manor.councilMemberCharIds[i];
                DynastyCharacter c = state.dynasty.GetCharacter(charId);
                bool keep = c != null && IsEligiblePresence(state, houseLordId, c, out _);
                if (!keep)
                {
                    manor.councilMemberCharIds.RemoveAt(i);
                    if (c != null && c.councilHouseLordId == houseLordId)
                    {
                        c.isCouncilMember = false;
                        c.councilHouseLordId = -1;
                    }
                }
            }

            // Trim excess seats if Council Room took sack damage
            while (manor.councilMemberCharIds.Count > cap)
            {
                int idx = manor.councilMemberCharIds.Count - 1;
                DynastyCharacter c = state.dynasty.GetCharacter(manor.councilMemberCharIds[idx]);
                manor.councilMemberCharIds.RemoveAt(idx);
                if (c != null && c.councilHouseLordId == houseLordId)
                {
                    c.isCouncilMember = false;
                    c.councilHouseLordId = -1;
                }
            }
        }

        public static bool AppointFamilyToCouncil(CampaignState state, int houseLordId, int charId, out string reason)
        {
            reason = null;
            if (state?.dynasty == null || houseLordId <= 0) { reason = "Invalid house."; return false; }
            HouseManorState manor = GetOrCreateManor(state, houseLordId);
            ValidateAndPruneCouncil(state, houseLordId);

            if (manor.councilMemberCharIds.Contains(charId)) { reason = "Already seated on the council."; return false; }
            int cap = ManorAndCouncilCatalog.GetCouncilSeatCapacity(manor.councilRoomLevel);
            if (manor.councilMemberCharIds.Count >= cap) { reason = $"Council Room full ({cap}/{cap}). Upgrade Council Room for more seats."; return false; }

            DynastyCharacter c = state.dynasty.GetCharacter(charId);
            if (!CanSitOnCouncil(state, houseLordId, c, out reason)) return false;

            manor.councilMemberCharIds.Add(c.charId);
            c.isCouncilMember = true;
            c.councilHouseLordId = houseLordId;
            return true;
        }

        public static bool DismissCouncilMember(CampaignState state, int houseLordId, int charId)
        {
            HouseManorState manor = state?.dynasty?.GetManor(houseLordId);
            if (manor?.councilMemberCharIds == null) return false;
            bool removed = manor.councilMemberCharIds.Remove(charId);
            DynastyCharacter c = state.dynasty.GetCharacter(charId);
            if (c != null && c.councilHouseLordId == houseLordId)
            {
                c.isCouncilMember = false;
                c.councilHouseLordId = -1;
            }
            return removed;
        }

        public static List<DynastyCharacter> GetEligibleFamilyForCouncil(CampaignState state, int houseLordId)
        {
            var result = new List<DynastyCharacter>();
            if (state?.dynasty?.characters == null || houseLordId <= 0) return result;
            HouseManorState manor = state.dynasty.GetManor(houseLordId);

            for (int i = 0; i < state.dynasty.characters.Count; i++)
            {
                DynastyCharacter c = state.dynasty.characters[i];
                if (c == null || !c.isAlive || c.isLocalNotable) continue;
                if (manor != null && manor.councilMemberCharIds != null && manor.councilMemberCharIds.Contains(c.charId)) continue;
                if (CanSitOnCouncil(state, houseLordId, c, out _))
                    result.Add(c);
            }
            return result;
        }

        public static LocalNotableCandidate GenerateNotableCandidate(CampaignState state, Random rng)
        {
            Gender g = rng.NextDouble() < 0.5 ? Gender.Male : Gender.Female;
            string name = g == Gender.Male
                ? NotableMaleNames[rng.Next(NotableMaleNames.Length)]
                : NotableFemaleNames[rng.Next(NotableFemaleNames.Length)];
            string epithet = NotableEpithets[rng.Next(NotableEpithets.Length)];

            int m = rng.Next(3, 6);
            int s = rng.Next(3, 6);
            int d = rng.Next(3, 6);
            int itr = rng.Next(3, 6);
            int v = rng.Next(3, 6);
            float edu = 25f + (float)rng.NextDouble() * 17f; // 25..42
            int totalPts = (m - 3) + (s - 3) + (d - 3) + (itr - 3) + (v - 3);
            float stipend = Math.Max(12f, Math.Min(24f, 12f + totalPts * 1.4f + (edu - 25f) * 0.2f));

            CharacterTrait traitA = NotableTraitPool[rng.Next(NotableTraitPool.Length)];
            bool hasTraitB = rng.NextDouble() < 0.45;
            CharacterTrait traitB = NotableTraitPool[rng.Next(NotableTraitPool.Length)];
            if (traitB == traitA) hasTraitB = false;

            return new LocalNotableCandidate
            {
                candidateId = state != null ? state.AllocateId() : rng.Next(10000, 999999),
                firstName = name,
                epithet = epithet,
                gender = g,
                age = rng.Next(24, 52),
                martial = m,
                stewardship = s,
                diplomacy = d,
                intrigue = itr,
                valor = v,
                education = (float)Math.Round(edu, 1),
                beauty = 38f + (float)rng.NextDouble() * 28f,
                monthlyStipend = (float)Math.Round(stipend),
                traitA = traitA,
                hasTraitB = hasTraitB,
                traitB = traitB
            };
        }

        private static void PopulateNotablePool(CampaignState state, HouseManorState manor, Random rng)
        {
            if (manor.notablePool == null) manor.notablePool = new List<LocalNotableCandidate>();
            manor.notablePool.Clear();
            for (int i = 0; i < ManorAndCouncilCatalog.NotablePoolSize; i++)
            {
                manor.notablePool.Add(GenerateNotableCandidate(state, rng));
            }
        }

        public static bool RefreshNotablePool(CampaignState state, int houseLordId, bool payGold, out string reason, Random rng = null)
        {
            reason = null;
            HouseManorState manor = GetOrCreateManor(state, houseLordId);
            LordState lord = state.GetLord(houseLordId);
            if (manor == null || lord == null) { reason = "House not found."; return false; }
            if (payGold && lord.gold < ManorAndCouncilCatalog.InviteNotablesGoldCost)
            {
                reason = $"Need {ManorAndCouncilCatalog.InviteNotablesGoldCost:0} uncia to summon local notables.";
                return false;
            }
            if (payGold) lord.gold -= ManorAndCouncilCatalog.InviteNotablesGoldCost;
            PopulateNotablePool(state, manor, rng ?? new Random(state.seed ^ state.totalDays * 131 ^ houseLordId));
            manor.lastNotableRefreshYear = state.year;
            return true;
        }

        public static bool HireLocalNotableToCouncil(CampaignState state, int houseLordId, int candidateId, out string reason)
        {
            reason = null;
            HouseManorState manor = GetOrCreateManor(state, houseLordId);
            LordState lord = state.GetLord(houseLordId);
            if (manor == null || lord == null) { reason = "House not found."; return false; }
            ValidateAndPruneCouncil(state, houseLordId);

            int cap = ManorAndCouncilCatalog.GetCouncilSeatCapacity(manor.councilRoomLevel);
            if (manor.councilMemberCharIds.Count >= cap) { reason = $"Council Room full ({cap}/{cap})."; return false; }

            LocalNotableCandidate cand = null;
            int candIdx = -1;
            if (manor.notablePool != null)
            {
                for (int i = 0; i < manor.notablePool.Count; i++)
                {
                    if (manor.notablePool[i] != null && manor.notablePool[i].candidateId == candidateId)
                    {
                        cand = manor.notablePool[i];
                        candIdx = i;
                        break;
                    }
                }
            }
            if (cand == null) { reason = "Candidate is no longer available."; return false; }
            if (lord.gold < cand.monthlyStipend) { reason = $"Need at least {cand.monthlyStipend:0} uncia to retain this notable."; return false; }

            lord.gold -= cand.monthlyStipend;
            DynastyCharacter ch = MaterializeNotable(state, lord, cand);
            manor.notablePool.RemoveAt(candIdx);
            manor.councilMemberCharIds.Add(ch.charId);
            ch.isCouncilMember = true;
            ch.councilHouseLordId = houseLordId;
            return true;
        }

        private static DynastyCharacter MaterializeNotable(CampaignState state, LordState lord, LocalNotableCandidate cand)
        {
            var ch = new DynastyCharacter
            {
                charId = state.AllocateId(),
                firstName = cand.firstName,
                houseName = cand.epithet,
                bannerColorHex = lord.bannerColorHex,
                kingdomId = lord.kingdomId,
                lordId = -1,
                originHouseLordId = lord.id,
                gender = cand.gender,
                age = cand.age,
                birthYear = state.year - cand.age,
                isAlive = true,
                isLocalNotable = true,
                monthlyStipend = cand.monthlyStipend,
                nobleRank = NobleRank.Baron,
                martial = cand.martial,
                stewardship = cand.stewardship,
                diplomacy = cand.diplomacy,
                intrigue = cand.intrigue,
                valor = cand.valor,
                education = cand.education,
                beauty = cand.beauty
            };
            ch.AddTrait(cand.traitA);
            if (cand.hasTraitB) ch.AddTrait(cand.traitB);
            ch.ClampStats();
            state.dynasty.characters.Add(ch);
            state.dynasty.InvalidateCaches();
            return ch;
        }

        private static void PayMonthlyNotableStipends(CampaignState state, LordState lord, HouseManorState manor)
        {
            if (manor.councilMemberCharIds == null || manor.councilMemberCharIds.Count == 0) return;
            for (int i = manor.councilMemberCharIds.Count - 1; i >= 0; i--)
            {
                DynastyCharacter c = state.dynasty.GetCharacter(manor.councilMemberCharIds[i]);
                if (c == null || !c.isAlive)
                {
                    manor.councilMemberCharIds.RemoveAt(i);
                    continue;
                }
                if (!c.isLocalNotable || c.monthlyStipend <= 0f) continue;

                if (lord.gold >= c.monthlyStipend)
                {
                    lord.gold -= c.monthlyStipend;
                }
                else
                {
                    manor.councilMemberCharIds.RemoveAt(i);
                    c.isCouncilMember = false;
                    c.councilHouseLordId = -1;
                    if (lord.isPlayer)
                    {
                        state.dynasty.AddDrama(state, "Manor", 1,
                            $"{c.FullName} resigned from your House Council.",
                            $"Treasury could not pay their monthly stipend of {c.monthlyStipend:0} uncia.",
                            c.charId, houseLordId: lord.id);
                    }
                }
            }
        }

        private static void AutoSeatAiFamily(CampaignState state, int houseLordId, HouseManorState manor)
        {
            int cap = ManorAndCouncilCatalog.GetCouncilSeatCapacity(manor.councilRoomLevel);
            if (manor.councilMemberCharIds.Count >= cap) return;
            List<DynastyCharacter> elig = GetEligibleFamilyForCouncil(state, houseLordId);
            for (int i = 0; i < elig.Count && manor.councilMemberCharIds.Count < cap; i++)
            {
                AppointFamilyToCouncil(state, houseLordId, elig[i].charId, out _);
            }
        }
    }
}
