using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    [Serializable]
    public class CapitalUniversityDef
    {
        public int kingdomId;
        public string nationName;
        public string capitalName;
        public string universityName;
        public UniversityField field;
        public string specialtyTitle;
        public string description;
        public float baseTuition;
        public int durationDays;
        public TrainingTrack primaryTrack;
        public TrainingTrack secondaryTrack;
    }

    /// <summary>
    /// Lore-based catalog of Congia's 6 capital universities.
    /// Each capital specializes in disciplines matching its kingdom's culture, economy, and military traditions.
    /// </summary>
    public static class UniversityCatalog
    {
        private static readonly List<CapitalUniversityDef> Catalog = new List<CapitalUniversityDef>
        {
            new CapitalUniversityDef
            {
                kingdomId = 1,
                nationName = "Balboland",
                capitalName = "Cletia",
                universityName = "Imperial College of Cletia",
                field = UniversityField.ImperialLawAndSiegecraft,
                specialtyTitle = "Imperial Law & Siegecraft",
                description = "Codifies imperial statutes, civic administration, and legionary siege engineering.",
                baseTuition = 260f,
                durationDays = 360,
                primaryTrack = TrainingTrack.Stewardship,
                secondaryTrack = TrainingTrack.Martial
            },
            new CapitalUniversityDef
            {
                kingdomId = 2,
                nationName = "Ottermarch",
                capitalName = "Edwinia",
                universityName = "Merchant Guild Academy of Edwinia",
                field = UniversityField.CommerceAndBallistics,
                specialtyTitle = "Commerce, Banking & Crossbow Ballistics",
                description = "Masters ledger accounting, banking charters, and guild-forged torsion ballistics.",
                baseTuition = 240f,
                durationDays = 360,
                primaryTrack = TrainingTrack.Stewardship,
                secondaryTrack = TrainingTrack.Scholarship
            },
            new CapitalUniversityDef
            {
                kingdomId = 3,
                nationName = "Pikeland",
                capitalName = "Rotheland",
                universityName = "Maritime Lyceum of Rotheland",
                field = UniversityField.NavalCartographyAndPike,
                specialtyTitle = "Naval Cartography & Pike Tactics",
                description = "Charts sea lanes, tidal tables, and disciplined coastal pike formations.",
                baseTuition = 220f,
                durationDays = 360,
                primaryTrack = TrainingTrack.Martial,
                secondaryTrack = TrainingTrack.Diplomacy
            },
            new CapitalUniversityDef
            {
                kingdomId = 4,
                nationName = "Hazelshore",
                capitalName = "Chilmarch",
                universityName = "Chivalric Court Hall of Chilmarch",
                field = UniversityField.ChivalricArtsAndRhetoric,
                specialtyTitle = "Chivalric Arts & Rhetoric",
                description = "Trains noble heirs in courtly statecraft, oratory, heraldry, and mounted valor.",
                baseTuition = 250f,
                durationDays = 360,
                primaryTrack = TrainingTrack.Diplomacy,
                secondaryTrack = TrainingTrack.Valor
            },
            new CapitalUniversityDef
            {
                kingdomId = 5,
                nationName = "Ippolitana",
                capitalName = "Sottostagno",
                universityName = "Steppe Observatory of Sottostagno",
                field = UniversityField.AstronomyAndStrategy,
                specialtyTitle = "Astronomy, Horse Breeding & Strategy",
                description = "Studies celestial navigation, steppe cavalry lineages, and fluid campaign maneuver.",
                baseTuition = 230f,
                durationDays = 360,
                primaryTrack = TrainingTrack.Valor,
                secondaryTrack = TrainingTrack.Martial
            },
            new CapitalUniversityDef
            {
                kingdomId = 6,
                nationName = "Ledsia",
                capitalName = "Elmgate",
                universityName = "Royal Foundry Institute of Elmgate",
                field = UniversityField.NaturalScienceAndEngineering,
                specialtyTitle = "Natural Science, Metallurgy & Engineering",
                description = "Pioneers alchemy, metallurgy, structural mechanics, and systematic natural inquiry.",
                baseTuition = 270f,
                durationDays = 360,
                primaryTrack = TrainingTrack.Scholarship,
                secondaryTrack = TrainingTrack.Intrigue
            }
        };

        public static IReadOnlyList<CapitalUniversityDef> GetAll() => Catalog;

        public static CapitalUniversityDef GetByKingdomId(int kingdomId)
        {
            for (int i = 0; i < Catalog.Count; i++)
            {
                if (Catalog[i].kingdomId == kingdomId) return Catalog[i];
            }
            return null;
        }

        public static bool IsUniversityCapital(CampaignState state, int fiefId, out CapitalUniversityDef uni)
        {
            uni = null;
            if (state == null || fiefId <= 0 || state.kingdoms == null) return false;
            for (int i = 0; i < state.kingdoms.Count; i++)
            {
                KingdomState k = state.kingdoms[i];
                if (k != null && k.capitalFiefId == fiefId)
                {
                    uni = GetByKingdomId(k.id);
                    return uni != null;
                }
            }
            return false;
        }

        public static string GetDegreeLabel(EducationDegree degree)
        {
            switch (degree)
            {
                case EducationDegree.Initiate: return "Initiate";
                case EducationDegree.Scholar: return "Scholar";
                case EducationDegree.Magister: return "Magister";
                case EducationDegree.ArchScholar: return "Arch-Scholar";
                default: return "Unlettered";
            }
        }
    }
}
