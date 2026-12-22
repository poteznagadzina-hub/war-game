using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    /// <summary>
    /// Handles yearly aging, betrothals auto-marrying at age 18, legitimate & affair births,
    /// natural mortality, heir succession, and regency notices when heirs are underage (&lt; 16).
    /// </summary>
    public static class LifecycleAndSuccessionEngine
    {
        public static void DailyTick(CampaignState state, CongiaWorldBlueprint world, Random rng)
        {
            if (state?.dynasty == null) return;
            if (state.year > state.dynasty.lastAgedYear)
            {
                ProcessYearlyAging(state, world, rng);
            }
        }

        public static void ProcessYearlyAging(CampaignState state, CongiaWorldBlueprint world, Random rng)
        {
            if (state?.dynasty == null) return;
            if (rng == null) rng = new Random(state.seed + state.year * 97);
            state.dynasty.lastAgedYear = state.year;

            // 1. Age all living characters
            var toDie = new List<DynastyCharacter>();
            for (int i = 0; i < state.dynasty.characters.Count; i++)
            {
                DynastyCharacter c = state.dynasty.characters[i];
                if (c == null || !c.isAlive) continue;
                c.age++;

                // Natural death check (starts slowly at 60, rises sharply past 75)
                double deathChance = 0.0;
                if (c.age >= 85) deathChance = 0.45;
                else if (c.age >= 75) deathChance = 0.18;
                else if (c.age >= 65) deathChance = 0.06;
                else if (c.age >= 58) deathChance = 0.02;

                if (deathChance > 0.0 && rng.NextDouble() < deathChance)
                    toDie.Add(c);
            }

            // 2. Auto-marry active betrothals once both reach age 18
            if (state.dynasty.marriages != null)
            {
                for (int i = 0; i < state.dynasty.marriages.Count; i++)
                {
                    MarriageContract m = state.dynasty.marriages[i];
                    if (m == null || !m.isActive || !m.isBetrothal) continue;
                    DynastyCharacter a = state.dynasty.GetCharacter(m.charAId);
                    DynastyCharacter b = state.dynasty.GetCharacter(m.charBId);
                    if (a == null || b == null || !a.isAlive || !b.isAlive)
                    {
                        m.isActive = false;
                        continue;
                    }
                    if (a.age >= 18 && b.age >= 18)
                    {
                        MarriageAndDivorceEngine.CompleteWedding(state, m);
                    }
                }
            }

            // 3. Married births (snapshot count so new children don't mutate iteration)
            if (state.dynasty.marriages != null)
            {
                for (int i = 0; i < state.dynasty.marriages.Count; i++)
                {
                    MarriageContract m = state.dynasty.marriages[i];
                    if (m == null || !m.isActive || m.isBetrothal) continue;
                    DynastyCharacter a = state.dynasty.GetCharacter(m.charAId);
                    DynastyCharacter b = state.dynasty.GetCharacter(m.charBId);
                    if (a == null || b == null || !a.isAlive || !b.isAlive) continue;

                    DynastyCharacter mother = a.gender == Gender.Female ? a : (b.gender == Gender.Female ? b : null);
                    DynastyCharacter father = a.gender == Gender.Male ? a : (b.gender == Gender.Male ? b : null);
                    if (mother == null || father == null) continue;
                    if (mother.age < 18 || mother.age > 42 || father.age < 18 || mother.childCharIds.Count >= 6) continue;

                    float chance = (mother.fertility + father.fertility) * 0.14f;
                    if (mother.HasTrait(CharacterTrait.Fertile) || father.HasTrait(CharacterTrait.Fertile)) chance += 0.10f;
                    if (mother.HasTrait(CharacterTrait.Lustful) || father.HasTrait(CharacterTrait.Lustful)) chance += 0.05f;
                    if (mother.HasTrait(CharacterTrait.Chaste) && father.HasTrait(CharacterTrait.Chaste)) chance *= 0.6f;
                    if (mother.HasTrait(CharacterTrait.Barren) || father.HasTrait(CharacterTrait.Barren)) chance = 0.01f;

                    if (rng.NextDouble() < chance)
                    {
                        SpawnLegitimateChild(state, mother, father, rng);
                    }
                }
            }

            // 4. Affair illegitimate births
            if (state.dynasty.bonds != null)
            {
                for (int i = 0; i < state.dynasty.bonds.Count; i++)
                {
                    CharacterBond b = state.dynasty.bonds[i];
                    if (b == null || !b.HasBond(BondType.Lover)) continue;
                    DynastyCharacter ca = state.dynasty.GetCharacter(b.charAId);
                    DynastyCharacter cb = state.dynasty.GetCharacter(b.charBId);
                    if (ca == null || cb == null || !ca.isAlive || !cb.isAlive) continue;
                    if (ca.gender == cb.gender) continue;

                    DynastyCharacter mother = ca.gender == Gender.Female ? ca : cb;
                    DynastyCharacter father = ca.gender == Gender.Male ? ca : cb;
                    if (mother.age < 18 || mother.age > 42 || mother.childCharIds.Count >= 6) continue;
                    if (rng.NextDouble() < 0.09f)
                    {
                        IntrigueAndSecretsEngine.SpawnAffairChild(state, mother, father, rng, out _, out _);
                    }
                }
            }

            // 5. Apply deaths & succession
            for (int i = 0; i < toDie.Count; i++)
            {
                KillCharacter(state, toDie[i], "passed away of natural causes", rng);
            }
        }

        public static DynastyCharacter SpawnLegitimateChild(
            CampaignState state,
            DynastyCharacter mother,
            DynastyCharacter father,
            Random rng)
        {
            if (state?.dynasty == null || mother == null || father == null) return null;
            Gender cg = rng.Next(2) == 0 ? Gender.Male : Gender.Female;
            int houseLordId = father.lordId > 0 ? father.lordId : (mother.lordId > 0 ? mother.lordId : father.originHouseLordId);
            string houseName = father.lordId > 0 ? father.houseName : (mother.lordId > 0 ? mother.houseName : father.houseName);
            string bannerHex = father.lordId > 0 ? father.bannerColorHex : mother.bannerColorHex;

            var child = new DynastyCharacter
            {
                charId = state.AllocateId(),
                firstName = DynastyInitializer.PickName(cg, rng),
                houseName = houseName,
                bannerColorHex = bannerHex,
                kingdomId = father.kingdomId > 0 ? father.kingdomId : mother.kingdomId,
                lordId = -1,
                originHouseLordId = houseLordId,
                gender = cg,
                age = 0,
                birthYear = state.year,
                isAlive = true,
                fertility = (float)Math.Round(0.4 + rng.NextDouble() * 0.5, 2),
                fatherCharId = father.charId,
                motherCharId = mother.charId
            };

            // Mark as heir if house currently has no living legitimate heir
            if (!HasLivingHeir(state, houseLordId))
                child.isHeir = true;

            father.childCharIds.Add(child.charId);
            mother.childCharIds.Add(child.charId);
            state.dynasty.characters.Add(child);
            state.dynasty.InvalidateCaches();

            BondAndTraitEngine.AdjustBond(state, father.charId, child.charId, dAffection: 60, dTrust: 55, dRespect: 25, syncLordRelation: false);
            BondAndTraitEngine.AdjustBond(state, mother.charId, child.charId, dAffection: 65, dTrust: 60, dRespect: 25, syncLordRelation: false);

            state.dynasty.AddDrama(state, "Succession", 1,
                $"Birth in {houseName}: {child.firstName} was born!",
                $"Parents: {father.firstName} & {mother.firstName}.",
                child.charId, father.charId, houseLordId);
            return child;
        }

        public static void KillCharacter(CampaignState state, DynastyCharacter victim, string cause, Random rng)
        {
            if (state?.dynasty == null || victim == null || !victim.isAlive) return;

            victim.isAlive = false;
            victim.deathYear = state.year;

            // End active marriage contract if any
            MarriageContract m = MarriageAndDivorceEngine.GetActiveMarriageForChar(state, victim.charId, includeBetrothal: true);
            if (m != null)
            {
                m.isActive = false;
                m.endedDay = state.totalDays;
                int otherId = m.GetOtherChar(victim.charId);
                DynastyCharacter other = state.dynasty.GetCharacter(otherId);
                if (other != null && other.spouseCharId == victim.charId)
                    other.spouseCharId = -1;
            }
            victim.spouseCharId = -1;

            int inheritedLordId = victim.lordId;
            victim.lordId = -1;

            state.dynasty.AddDrama(state, "Succession", inheritedLordId > 0 ? 3 : 1,
                $"Death of {victim.FullName} (age {victim.age})",
                $"{victim.firstName} {cause}.",
                victim.charId, -1, inheritedLordId > 0 ? inheritedLordId : victim.originHouseLordId);

            if (inheritedLordId > 0)
            {
                HandleSuccession(state, inheritedLordId, victim);
            }
            state.dynasty.InvalidateCaches();
        }

        public static DynastyCharacter HandleSuccession(CampaignState state, int lordId, DynastyCharacter deceased)
        {
            if (state?.dynasty == null || lordId <= 0) return null;
            DynastyCharacter heir = FindBestHeir(state, lordId, deceased);
            LordState lord = state.GetLord(lordId);

            if (heir == null)
            {
                state.dynasty.AddDrama(state, "Succession", 3,
                    $"House Crisis: {deceased?.houseName ?? "Noble House"} has no eligible heir!",
                    "A distant cousin is sought to hold the seat.", -1, -1, lordId);
                return null;
            }

            heir.lordId = lordId;
            heir.isHeir = false;
            heir.originHouseLordId = lordId;
            if (lord != null)
            {
                lord.name = heir.firstName;
                if (!string.IsNullOrEmpty(heir.houseName)) lord.houseName = heir.houseName;
            }

            // Pick next heir in line
            DynastyCharacter nextHeir = FindBestHeir(state, lordId, heir);
            if (nextHeir != null) nextHeir.isHeir = true;

            string regencyNote = string.Empty;
            if (heir.age < 16)
            {
                DynastyCharacter regent = FindRegent(state, heir, deceased);
                heir.regentCharId = regent != null ? regent.charId : -1;
                regencyNote = regent != null
                    ? $" Regency established under {regent.FullName} until age 16."
                    : " A Council Regency rules until age 16.";
            }

            state.dynasty.AddDrama(state, "Succession", 3,
                $"Succession: {heir.FullName} inherits the seat of {lord?.houseName ?? heir.houseName}!",
                $"Age {heir.age}.{regencyNote}",
                heir.charId, deceased?.charId ?? -1, lordId);
            state.dynasty.RebuildCaches();
            return heir;
        }

        public static DynastyCharacter FindBestHeir(CampaignState state, int lordId, DynastyCharacter currentHead)
        {
            if (state?.dynasty?.characters == null) return null;
            DynastyCharacter best = null;
            int bestPriority = -1;

            for (int i = 0; i < state.dynasty.characters.Count; i++)
            {
                DynastyCharacter c = state.dynasty.characters[i];
                if (c == null || !c.isAlive || c == currentHead) continue;
                if (c.originHouseLordId != lordId && (currentHead == null || !currentHead.childCharIds.Contains(c.charId))) continue;

                int prio = -1;
                if (c.isHeir && (!c.isBastard || c.isLegitimized)) prio = 100;
                else if (currentHead != null && currentHead.childCharIds.Contains(c.charId) && !c.isBastard) prio = 80;
                else if (currentHead != null && currentHead.childCharIds.Contains(c.charId) && c.isLegitimized) prio = 70;
                else if (currentHead != null && currentHead.siblingCharIds.Contains(c.charId)) prio = 50;
                else if (c.originHouseLordId == lordId && !c.isBastard) prio = 30;
                else if (c.originHouseLordId == lordId) prio = 15;

                if (prio < 0) continue;
                if (prio > bestPriority || (prio == bestPriority && (best == null || c.age > best.age)))
                {
                    bestPriority = prio;
                    best = c;
                }
            }
            return best;
        }

        private static DynastyCharacter FindRegent(CampaignState state, DynastyCharacter heir, DynastyCharacter deceased)
        {
            if (heir.motherCharId > 0)
            {
                DynastyCharacter m = state.dynasty.GetCharacter(heir.motherCharId);
                if (m != null && m.isAlive && m.age >= 16) return m;
            }
            if (heir.fatherCharId > 0)
            {
                DynastyCharacter f = state.dynasty.GetCharacter(heir.fatherCharId);
                if (f != null && f.isAlive && f.age >= 16) return f;
            }
            if (deceased != null && deceased.siblingCharIds != null)
            {
                for (int i = 0; i < deceased.siblingCharIds.Count; i++)
                {
                    DynastyCharacter s = state.dynasty.GetCharacter(deceased.siblingCharIds[i]);
                    if (s != null && s.isAlive && s.age >= 16) return s;
                }
            }
            return null;
        }

        private static bool HasLivingHeir(CampaignState state, int houseLordId)
        {
            if (state?.dynasty?.characters == null) return false;
            for (int i = 0; i < state.dynasty.characters.Count; i++)
            {
                DynastyCharacter c = state.dynasty.characters[i];
                if (c != null && c.isAlive && c.isHeir && c.originHouseLordId == houseLordId)
                    return true;
            }
            return false;
        }
    }
}
