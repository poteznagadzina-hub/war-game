using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    /// <summary>
    /// Adult career system (ages 16+): Warrior, Scientist, and Writer.
    /// Scientists & Writers periodically produce named Works/Discoveries scaled by Education,
    /// Degree, and University specialty, granting Renown, House Prestige, gold royalties, and rare kingdom buffs.
    /// </summary>
    public static class CareerAndWorksEngine
    {
        public const int MinCareerAge = 16;
        public const int WorkIntervalDays = 180;

        private static readonly string[] ScienceTitles =
        {
            "Treatise on Celestial Orbits", "Metallurgical Alloy Compendium", "Ballistics & Torsion Angles",
            "Cartographer's Tidal Atlas", "Foundations of Natural Optics", "Treatise on Siege Pulleys",
            "Botanical Pharmacopoeia", "Hydraulics of Harbor Locks"
        };

        private static readonly string[] WritingTitles =
        {
            "Chronicle of the Six Realms", "Odes of the Iron Coast", "Letters on Noble Statecraft",
            "Ballads of the Steppe Host", "The Mirror of Sovereign Virtues", "Dialogues of the Merchant Hall",
            "Elegies of the Old Houses", "Annals of the Congian Wars"
        };

        public static bool SetCareer(CampaignState state, int charId, ChildCareer career, out string reason)
        {
            reason = null;
            DynastyCharacter c = state?.dynasty?.GetCharacter(charId);
            if (c == null || !c.isAlive)
            {
                reason = "Invalid character.";
                return false;
            }
            if (career != ChildCareer.None && c.age < MinCareerAge)
            {
                reason = $"{c.firstName} must be at least age {MinCareerAge} to pursue a career.";
                return false;
            }

            c.career = career;
            if (c.lastWorkDay < 0) c.lastWorkDay = state.totalDays;
            reason = $"{c.firstName}'s career set to {career}.";
            return true;
        }

        public static void DailyTick(CampaignState state, Random rng)
        {
            if (state?.dynasty?.characters == null) return;
            if (rng == null) rng = new Random(state.seed + state.totalDays * 53 + 7);

            for (int i = 0; i < state.dynasty.characters.Count; i++)
            {
                DynastyCharacter c = state.dynasty.characters[i];
                if (c == null || !c.isAlive || c.age < MinCareerAge) continue;
                if (c.career != ChildCareer.Scientist && c.career != ChildCareer.Writer) continue;

                c.careerXp += 1.0f + c.education * 0.015f;
                if (state.totalDays - c.lastWorkDay >= WorkIntervalDays)
                {
                    ProduceWork(state, c, rng);
                }
            }
        }

        public static PublishedWorkRecord ProduceWork(CampaignState state, DynastyCharacter author, Random rng)
        {
            if (state?.dynasty == null || author == null) return null;
            if (rng == null) rng = new Random(state.seed + state.totalDays * 29 + author.charId);
            if (state.dynasty.publishedWorks == null) state.dynasty.publishedWorks = new List<PublishedWorkRecord>();

            author.lastWorkDay = state.totalDays;
            CapitalUniversityDef uni = author.universityKingdomId > 0
                ? UniversityCatalog.GetByKingdomId(author.universityKingdomId)
                : null;

            bool isScience = author.career == ChildCareer.Scientist;
            float specialtyBonus = 0f;
            if (uni != null)
            {
                if (isScience && (uni.field == UniversityField.NaturalScienceAndEngineering ||
                                  uni.field == UniversityField.AstronomyAndStrategy ||
                                  uni.field == UniversityField.CommerceAndBallistics))
                {
                    specialtyBonus = 18f;
                }
                else if (!isScience && (uni.field == UniversityField.ChivalricArtsAndRhetoric ||
                                        uni.field == UniversityField.ImperialLawAndSiegecraft ||
                                        uni.field == UniversityField.NavalCartographyAndPike))
                {
                    specialtyBonus = 18f;
                }
            }

            int libLv = HouseCouncilAndManorEngine.GetActiveLibraryLevel(state, author.originHouseLordId);
            float libBonus = ManorAndCouncilCatalog.GetLibraryWorkQualityBonus(libLv);
            float councilBonus = HouseCouncilAndManorEngine.ComputeCouncilBonuses(state, author.originHouseLordId).scholarshipWorkQualityBonus;
            float rawQuality = author.education * 0.55f + (int)author.degree * 9f + specialtyBonus + libBonus + councilBonus + (float)rng.NextDouble() * 20f;
            float quality = Math.Max(10f, Math.Min(100f, rawQuality));

            string qualityLabel = quality >= 78f ? "Masterpiece" : (quality >= 48f ? "Notable" : "Minor");
            string[] pool = isScience ? ScienceTitles : WritingTitles;
            string title = pool[rng.Next(pool.Length)];

            float renownGain = quality >= 78f ? 18f : (quality >= 48f ? 10f : 5f);
            float goldGain = quality >= 78f ? 220f : (quality >= 48f ? 110f : 45f);
            string buff = string.Empty;

            if (quality >= 78f)
            {
                KingdomState ks = state.GetKingdom(author.kingdomId);
                if (ks != null)
                {
                    buff = isScience ? "+Research Prestige (+5 House Influence)" : "+Realm Acclaim (+8 House Influence)";
                    LordState houseLord = state.GetLord(author.originHouseLordId);
                    if (houseLord != null) houseLord.influence += isScience ? 5f : 8f;
                }
            }

            author.renown += renownGain;
            author.ClampStats();
            LordState lord = state.GetLord(author.originHouseLordId);
            if (lord != null)
            {
                lord.renown += renownGain * 0.5f;
                lord.gold += goldGain;
            }

            var work = new PublishedWorkRecord
            {
                workId = state.AllocateId(),
                authorCharId = author.charId,
                houseLordId = author.originHouseLordId,
                career = author.career,
                title = title,
                qualityLabel = qualityLabel,
                qualityScore = (float)Math.Round(quality, 1),
                renownAwarded = renownGain,
                goldAwarded = goldGain,
                kingdomBuff = buff,
                publishedDay = state.totalDays,
                dateString = state.GetDateString()
            };
            state.dynasty.publishedWorks.Add(work);

            state.dynasty.AddDrama(state, "Career", quality >= 78f ? 2 : 1,
                $"{qualityLabel} {author.career} Work: \"{title}\" by {author.firstName}",
                $"+{renownGain:0.#} Renown, +{goldGain:0} uncia royalties. {buff}".Trim(),
                author.charId, -1, author.originHouseLordId);

            if (quality >= 78f && UniversityPatronageEngine.IsCharacterOnFaculty(state, author.charId, out UniversityState facUni, out FacultyAppointment facAppt))
            {
                ResearchFaculty rf = isScience ? ResearchFaculty.MilitaryEngineering : ResearchFaculty.StatecraftLaw;
                int tier = quality >= 90f ? 4 : 3;
                UniversityPatronageEngine.ArchiveGreatWork(state, facUni, title, author.FullName, author.charId,
                    rf, tier, quality, author.originHouseLordId,
                    $"Masterpiece by {UniversityPatronageCatalog.GetRoleLabel(facAppt.role)}");
            }
            return work;
        }
    }
}
