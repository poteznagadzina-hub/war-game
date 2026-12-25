using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    /// <summary>
    /// Deterministically seeds multi-generational families (parents, grandparents, spouse, siblings,
    /// children/heirs, traits, fertility, and initial 5-axis bonds) for all Great Houses in CampaignState.
    /// </summary>
    public static class DynastyInitializer
    {
        private static readonly string[] MaleNames =
        {
            "Aldous", "Cedric", "Godfrey", "Julian", "Reginald", "Alistair", "Edmund", "Oswald",
            "Roland", "Gideon", "Benedict", "Laurence", "Percival", "Humphrey", "Geoffrey",
            "Gareth", "Bram", "Tristan", "Caleb", "Roderick", "Willem", "Hadrian", "Cormac",
            "Duncan", "Soren", "Alaric", "Dorian", "Bertram", "Hector", "Leander", "Torin", "Eirik"
        };

        private static readonly string[] FemaleNames =
        {
            "Eleanor", "Helena", "Beatrice", "Clara", "Margery", "Phillipa", "Matilda", "Rosalind",
            "Constance", "Evelyn", "Agnes", "Isolde", "Sybil", "Mabel", "Rowena", "Elspeth",
            "Morwen", "Freya", "Aveline", "Tamsin", "Linnea", "Brianna", "Maren", "Sabine",
            "Gwendolyn", "Yvette", "Celine", "Aurelia", "Nadia", "Astrid", "Signe", "Ingrid"
        };

        private static readonly string[] SpouseHouses =
        {
            "House Montfort", "House Valere", "House Thornwall", "House Bellcourt",
            "House Brightwater", "House Greystone", "House Oakhart", "House Coldwell",
            "House Ravenswood", "House Redcliffe", "House Silverford", "House Hawthorne"
        };

        private static readonly CharacterTrait[] AllTraits =
        {
            CharacterTrait.Lustful, CharacterTrait.Chaste, CharacterTrait.Honorable,
            CharacterTrait.Deceitful, CharacterTrait.Paranoid, CharacterTrait.Fertile,
            CharacterTrait.Barren, CharacterTrait.Jealous, CharacterTrait.Ambitious,
            CharacterTrait.Charismatic, CharacterTrait.Vengeful
        };

        public static void Initialize(CampaignState state, Random rng)
        {
            if (state == null) return;
            if (state.dynasty == null) state.dynasty = new DynastyState();
            if (state.dynasty.initialized && state.dynasty.characters != null && state.dynasty.characters.Count > 0)
            {
                state.dynasty.RebuildCaches();
                return;
            }

            if (rng == null) rng = new Random(state.seed ^ 0x4D9A21);
            if (state.lords == null || state.lords.Count == 0) return;

            state.dynasty.characters.Clear();
            state.dynasty.bonds.Clear();
            state.dynasty.marriages.Clear();
            state.dynasty.secrets.Clear();
            state.dynasty.plots.Clear();
            state.dynasty.dramaLog.Clear();
            state.dynasty.pregnancies.Clear();
            state.dynasty.enrollments.Clear();
            state.dynasty.publishedWorks.Clear();
            state.dynasty.manors.Clear();
            if (state.dynasty.universities != null) state.dynasty.universities.Clear();
            if (state.dynasty.houseResearchUnlocks != null) state.dynasty.houseResearchUnlocks.Clear();
            if (state.dynasty.pendingUniversityToasts != null) state.dynasty.pendingUniversityToasts.Clear();
            state.dynasty.lastSpendTimeDay = -999;
            state.dynasty.hasActiveBall = false;
            state.dynasty.lastAgedYear = state.year;

            var headsByLordId = new Dictionary<int, DynastyCharacter>(state.lords.Count);

            for (int i = 0; i < state.lords.Count; i++)
            {
                LordState lord = state.lords[i];
                if (lord == null) continue;

                bool isPlayer = lord.isPlayer;
                Gender headGender = isPlayer
                    ? (lord.profile != null && lord.profile.gender == CharacterGender.Female ? Gender.Female : Gender.Male)
                    : (rng.Next(100) < 75 ? Gender.Male : Gender.Female);
                int headAge = isPlayer
                    ? (lord.profile != null ? Math.Max(18, lord.profile.GetAge(state.GetCalendar())) : 27)
                    : (lord.isRuler ? rng.Next(32, 56) : rng.Next(22, 54));

                var head = CreateCharacter(
                    state, rng,
                    firstName: ExtractFirstName(lord.name),
                    houseName: string.IsNullOrEmpty(lord.houseName) ? $"House {lord.name}" : lord.houseName,
                    bannerHex: string.IsNullOrEmpty(lord.bannerColorHex) ? "#8E3B2E" : lord.bannerColorHex,
                    kingdomId: lord.kingdomId,
                    lordId: lord.id,
                    originHouseLordId: lord.id,
                    gender: headGender,
                    age: headAge,
                    isAlive: true);
                head.nobleRank = lord.isRuler ? NobleRank.Sovereign : lord.rank;
                head.renown = Math.Max(head.renown, lord.renown);
                if (lord.profile?.attributes != null)
                {
                    head.martial = lord.profile.attributes.martial;
                    head.stewardship = lord.profile.attributes.stewardship;
                    head.diplomacy = lord.profile.attributes.diplomacy;
                    head.intrigue = lord.profile.attributes.intrigue;
                    head.valor = lord.profile.attributes.valor;
                    head.ClampStats();
                }

                // Seed trait leaning from lord personality
                SeedPersonalityTrait(head, lord.personality);
                state.dynasty.characters.Add(head);
                headsByLordId[lord.id] = head;

                // Generation -2: Paternal grandparents (for rulers and player -> 3 full generations visible)
                int gpFatherId = -1;
                int gpMotherId = -1;
                if (isPlayer || lord.isRuler)
                {
                    int gfAge = headAge + rng.Next(46, 56);
                    int gmAge = headAge + rng.Next(44, 53);
                    var gf = CreateCharacter(state, rng, PickName(Gender.Male, rng), head.houseName, head.bannerColorHex,
                        lord.kingdomId, -1, lord.id, Gender.Male, gfAge, isAlive: false);
                    var gm = CreateCharacter(state, rng, PickName(Gender.Female, rng), PickSpouseHouse(rng), head.bannerColorHex,
                        lord.kingdomId, -1, lord.id, Gender.Female, gmAge, isAlive: false);
                    gf.spouseCharId = gm.charId;
                    gm.spouseCharId = gf.charId;
                    state.dynasty.characters.Add(gf);
                    state.dynasty.characters.Add(gm);
                    gpFatherId = gf.charId;
                    gpMotherId = gm.charId;
                }

                // Generation -1: Parents
                int fatherAge = headAge + rng.Next(21, 30);
                int motherAge = headAge + rng.Next(19, 27);
                bool fatherAlive = fatherAge < 64 && rng.Next(100) < (isPlayer ? 55 : 42);
                bool motherAlive = motherAge < 66 && rng.Next(100) < (isPlayer ? 70 : 52);

                var father = CreateCharacter(state, rng, PickName(Gender.Male, rng), head.houseName, head.bannerColorHex,
                    lord.kingdomId, -1, lord.id, Gender.Male, fatherAge, fatherAlive);
                father.fatherCharId = gpFatherId;
                father.motherCharId = gpMotherId;

                var mother = CreateCharacter(state, rng, PickName(Gender.Female, rng), PickSpouseHouse(rng), head.bannerColorHex,
                    lord.kingdomId, -1, lord.id, Gender.Female, motherAge, motherAlive);

                father.spouseCharId = mother.charId;
                mother.spouseCharId = father.charId;
                father.childCharIds.Add(head.charId);
                mother.childCharIds.Add(head.charId);
                head.fatherCharId = father.charId;
                head.motherCharId = mother.charId;

                state.dynasty.characters.Add(father);
                state.dynasty.characters.Add(mother);

                // Siblings (1-2 for player/rulers, 0-2 for others)
                int sibCount = isPlayer ? 2 : rng.Next(0, 3);
                for (int s = 0; s < sibCount; s++)
                {
                    Gender sg = (s % 2 == 0) ? (headGender == Gender.Male ? Gender.Female : Gender.Male) : (rng.Next(2) == 0 ? Gender.Male : Gender.Female);
                    int sAge = Math.Max(14, headAge + rng.Next(-8, 6));
                    var sib = CreateCharacter(state, rng, PickName(sg, rng), head.houseName, head.bannerColorHex,
                        lord.kingdomId, -1, lord.id, sg, sAge, isAlive: true);
                    sib.fatherCharId = father.charId;
                    sib.motherCharId = mother.charId;
                    father.childCharIds.Add(sib.charId);
                    mother.childCharIds.Add(sib.charId);
                    head.siblingCharIds.Add(sib.charId);
                    sib.siblingCharIds.Add(head.charId);
                    state.dynasty.characters.Add(sib);

                    if (fatherAlive) AddFamilyBond(state, father.charId, sib.charId, 45, 50, 30);
                    if (motherAlive) AddFamilyBond(state, mother.charId, sib.charId, 55, 55, 25);
                    AddFamilyBond(state, head.charId, sib.charId, rng.Next(15, 60), rng.Next(10, 55), rng.Next(10, 45));
                }

                // Parents' bond with head
                if (fatherAlive) AddFamilyBond(state, father.charId, head.charId, rng.Next(30, 75), rng.Next(35, 80), rng.Next(40, 80));
                if (motherAlive) AddFamilyBond(state, mother.charId, head.charId, rng.Next(45, 85), rng.Next(45, 85), rng.Next(30, 70));

                // Spouse & Children (player starts unmarried for immediate agency; ~62% of AI houses married)
                bool giveSpouse = !isPlayer && (lord.isRuler ? rng.Next(100) < 82 : rng.Next(100) < 62);
                if (giveSpouse)
                {
                    Gender spGender = headGender == Gender.Male ? Gender.Female : Gender.Male;
                    int spAge = Math.Max(18, Math.Min(60, headAge + rng.Next(-6, 5)));
                    string spHouse = PickSpouseHouse(rng);
                    var spouse = CreateCharacter(state, rng, PickName(spGender, rng), spHouse, head.bannerColorHex,
                        lord.kingdomId, -1, lord.id, spGender, spAge, isAlive: true);
                    spouse.spouseCharId = head.charId;
                    head.spouseCharId = spouse.charId;
                    state.dynasty.characters.Add(spouse);

                    state.dynasty.marriages.Add(new MarriageContract
                    {
                        contractId = state.AllocateId(),
                        charAId = head.charId,
                        charBId = spouse.charId,
                        houseALordId = lord.id,
                        houseBLordId = -1,
                        kingdomAId = lord.kingdomId,
                        kingdomBId = lord.kingdomId,
                        dowryGold = rng.Next(80, 260),
                        isBetrothal = false,
                        isActive = true,
                        createdDay = 0,
                        marriedDay = 0
                    });

                    var spBond = BondAndTraitEngine.GetOrCreateBond(state, head.charId, spouse.charId);
                    spBond.affection = rng.Next(15, 78);
                    spBond.trust = rng.Next(10, 75);
                    spBond.respect = rng.Next(15, 75);
                    spBond.rivalry = rng.Next(0, 20);
                    spBond.AddBond(BondType.Spouse);

                    // 0-4 Children/Heirs
                    int maxPossible = Math.Max(0, Math.Min(4, (Math.Min(headAge, spAge) - 18) / 2));
                    int childCount = maxPossible > 0 ? rng.Next(0, maxPossible + 1) : 0;
                    if (childCount == 0 && headAge >= 28 && rng.Next(100) < 65) childCount = 1;

                    DynastyCharacter heir = null;
                    for (int c = 0; c < childCount; c++)
                    {
                        Gender cg = rng.Next(2) == 0 ? Gender.Male : Gender.Female;
                        int maxChildAge = Math.Max(1, Math.Min(headAge, spAge) - 17);
                        int cAge = Math.Max(1, maxChildAge - c * rng.Next(2, 4));
                        var child = CreateCharacter(state, rng, PickName(cg, rng), head.houseName, head.bannerColorHex,
                            lord.kingdomId, -1, lord.id, cg, cAge, isAlive: true);
                        child.fatherCharId = headGender == Gender.Male ? head.charId : spouse.charId;
                        child.motherCharId = headGender == Gender.Female ? head.charId : spouse.charId;
                        head.childCharIds.Add(child.charId);
                        spouse.childCharIds.Add(child.charId);
                        state.dynasty.characters.Add(child);

                        AddFamilyBond(state, head.charId, child.charId, rng.Next(45, 90), rng.Next(40, 85), rng.Next(25, 70));
                        AddFamilyBond(state, spouse.charId, child.charId, rng.Next(50, 95), rng.Next(45, 90), rng.Next(25, 65));

                        if (heir == null || child.age > heir.age)
                            heir = child;
                    }
                    if (heir != null) heir.isHeir = true;
                }
            }

            // Initialize bonds between Great House heads synced from LordState.relations
            for (int i = 0; i < state.lords.Count; i++)
            {
                LordState la = state.lords[i];
                if (la == null || !headsByLordId.TryGetValue(la.id, out DynastyCharacter ca)) continue;

                for (int j = i + 1; j < state.lords.Count; j++)
                {
                    LordState lb = state.lords[j];
                    if (lb == null || !headsByLordId.TryGetValue(lb.id, out DynastyCharacter cb)) continue;

                    int rel = la.GetRelation(lb.id);
                    if (rel == 0 && la.kingdomId != lb.kingdomId) continue;

                    var bond = BondAndTraitEngine.GetOrCreateBond(state, ca.charId, cb.charId);
                    bond.affection = Clamp100(rel + rng.Next(-12, 13));
                    bond.trust = Clamp100(rel + rng.Next(-15, 16));
                    bond.respect = Clamp100((int)(rel * 0.8f) + rng.Next(-10, 18));
                    bond.fear = rel < -25 ? rng.Next(10, 45) : rng.Next(0, 12);
                    bond.rivalry = rel < 0 ? Clamp100(-rel + rng.Next(-5, 15)) : rng.Next(0, 12);
                    bond.ClampAxes();
                    BondAndTraitEngine.UpdateDynamicBondTags(bond);
                }
            }

            SeedMinorNobleSuitors(state, rng);

            state.dynasty.initialized = true;
            state.dynasty.RebuildCaches();
            HouseCouncilAndManorEngine.EnsureManorsInitialized(state, rng);

            state.dynasty.AddDrama(state, "Succession", 1,
                "The Great Houses of Congia gather their courts for the new season.",
                $"Seeded {state.lords.Count} Great Houses and {state.dynasty.characters.Count} noble characters across all 6 kingdoms.");
        }

        private static void SeedMinorNobleSuitors(CampaignState state, Random rng)
        {
            if (state.kingdoms == null || state.kingdoms.Count == 0) return;
            NobleRank[] tiers = { NobleRank.Baron, NobleRank.Count, NobleRank.Duke, NobleRank.GrandDuke };
            for (int ki = 0; ki < state.kingdoms.Count; ki++)
            {
                KingdomState k = state.kingdoms[ki];
                if (k == null) continue;
                for (int r = 0; r < tiers.Length; r++)
                {
                    NobleRank rank = tiers[r];
                    for (int g = 0; g < 2; g++)
                    {
                        Gender gender = g == 0 ? Gender.Male : Gender.Female;
                        int age = rng.Next(17, 30);
                        var suitor = CreateCharacter(
                            state, rng,
                            firstName: PickName(gender, rng),
                            houseName: PickSpouseHouse(rng),
                            bannerHex: string.IsNullOrEmpty(k.colorHex) ? "#7A5B48" : k.colorHex,
                            kingdomId: k.id,
                            lordId: -1,
                            originHouseLordId: -1,
                            gender: gender,
                            age: age,
                            isAlive: true);
                        suitor.isMinorSuitor = true;
                        suitor.nobleRank = rank;
                        suitor.beauty = 40f + r * 10f + rng.Next(-10, 22);
                        suitor.education = 25f + r * 14f + rng.Next(-8, 18);
                        suitor.renown = 10f + r * 20f + rng.Next(0, 18);
                        if (r >= 2) suitor.degree = rng.Next(2) == 0 ? EducationDegree.Scholar : EducationDegree.Magister;
                        suitor.universityKingdomId = k.id;
                        suitor.ClampStats();
                        state.dynasty.characters.Add(suitor);
                    }
                }
            }
        }

        private static DynastyCharacter CreateCharacter(
            CampaignState state,
            Random rng,
            string firstName,
            string houseName,
            string bannerHex,
            int kingdomId,
            int lordId,
            int originHouseLordId,
            Gender gender,
            int age,
            bool isAlive)
        {
            var c = new DynastyCharacter
            {
                charId = state.AllocateId(),
                firstName = firstName,
                houseName = houseName,
                bannerColorHex = bannerHex,
                kingdomId = kingdomId,
                lordId = lordId,
                originHouseLordId = originHouseLordId,
                gender = gender,
                age = Math.Max(0, age),
                birthYear = state.year - Math.Max(0, age),
                deathYear = isAlive ? -1 : state.year - rng.Next(1, 12),
                isAlive = isAlive,
                fertility = (float)Math.Round(0.35 + rng.NextDouble() * 0.55, 2),
                beauty = rng.Next(28, 86),
                education = age >= 18 ? rng.Next(18, 62) : rng.Next(5, 28),
                renown = lordId > 0 ? rng.Next(12, 42) : rng.Next(0, 16),
                martial = rng.Next(2, 7),
                stewardship = rng.Next(2, 7),
                diplomacy = rng.Next(2, 7),
                intrigue = rng.Next(2, 7),
                valor = rng.Next(2, 7)
            };
            c.ClampStats();

            AssignRandomTraits(c, rng);
            return c;
        }

        private static void AssignRandomTraits(DynastyCharacter c, Random rng)
        {
            int count = rng.Next(1, 3);
            for (int attempts = 0; attempts < 10 && c.traits.Count < count; attempts++)
            {
                CharacterTrait t = AllTraits[rng.Next(AllTraits.Length)];
                if (IsConflictingTrait(c, t)) continue;
                c.AddTrait(t);
                if (t == CharacterTrait.Fertile) c.fertility = Math.Min(1f, c.fertility + 0.30f);
                if (t == CharacterTrait.Barren) c.fertility = 0.02f;
            }
        }

        private static bool IsConflictingTrait(DynastyCharacter c, CharacterTrait t)
        {
            if (t == CharacterTrait.Lustful && c.HasTrait(CharacterTrait.Chaste)) return true;
            if (t == CharacterTrait.Chaste && c.HasTrait(CharacterTrait.Lustful)) return true;
            if (t == CharacterTrait.Honorable && c.HasTrait(CharacterTrait.Deceitful)) return true;
            if (t == CharacterTrait.Deceitful && c.HasTrait(CharacterTrait.Honorable)) return true;
            if (t == CharacterTrait.Fertile && c.HasTrait(CharacterTrait.Barren)) return true;
            if (t == CharacterTrait.Barren && c.HasTrait(CharacterTrait.Fertile)) return true;
            return false;
        }

        private static void SeedPersonalityTrait(DynastyCharacter c, LordPersonality p)
        {
            switch (p)
            {
                case LordPersonality.Honorable:
                    if (!c.HasTrait(CharacterTrait.Deceitful)) c.AddTrait(CharacterTrait.Honorable);
                    break;
                case LordPersonality.Cautious:
                    c.AddTrait(CharacterTrait.Paranoid);
                    break;
                case LordPersonality.Ambitious:
                    c.AddTrait(CharacterTrait.Ambitious);
                    break;
                case LordPersonality.Warlike:
                    c.AddTrait(CharacterTrait.Vengeful);
                    break;
                case LordPersonality.Mercantile:
                    c.AddTrait(CharacterTrait.Charismatic);
                    break;
            }
        }

        private static void AddFamilyBond(CampaignState state, int a, int b, int aff, int trust, int resp)
        {
            var bond = BondAndTraitEngine.GetOrCreateBond(state, a, b);
            if (bond == null) return;
            bond.affection = aff;
            bond.trust = trust;
            bond.respect = resp;
            bond.ClampAxes();
            BondAndTraitEngine.UpdateDynamicBondTags(bond);
        }

        public static string PickName(Gender gender, Random rng)
        {
            string[] pool = gender == Gender.Male ? MaleNames : FemaleNames;
            return pool[rng.Next(pool.Length)];
        }

        private static string PickSpouseHouse(Random rng) => SpouseHouses[rng.Next(SpouseHouses.Length)];

        private static string ExtractFirstName(string fullName)
        {
            if (string.IsNullOrWhiteSpace(fullName)) return "Aldric";
            int space = fullName.IndexOf(' ');
            return space > 0 ? fullName.Substring(0, space) : fullName;
        }

        private static int Clamp100(int v) => v < -100 ? -100 : (v > 100 ? 100 : v);
    }
}
