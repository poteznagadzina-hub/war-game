using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    public sealed class ResearchProposalTemplate
    {
        public string effectKey;
        public ResearchFaculty faculty;
        public int tier; // 1..5
        public ResearchRiskLevel defaultRisk;
        public bool isBreakthrough;
        public string title;
        public string effectSummary;
        public float baseCost;
        public int baseDays;
        public float minQuality;
    }

    /// <summary>
    /// Balance constants, prestige thresholds, Manor Library synergy formulas,
    /// and the 4-faculty research grant & Tier 4-5 breakthrough catalog.
    /// </summary>
    public static class UniversityPatronageCatalog
    {
        public const int ControllingStakeThreshold = 51;
        public const int MaxPrestigeTier = 5;
        public const int MaxEndowmentLevel = 10;
        public const int MaxConcurrentGrants = 2;
        public const int MaxGraduatePoolSize = 6;
        public const int MaxForeignHeirs = 5;
        public const int MaxPendingEvents = 8;

        // Founding a Player University (high endgame gold + market goods sink)
        public const float FoundGoldCost = 12000f;
        public const float FoundConstructionQty = 40f;
        public const float FoundLuxuryQty = 25f;
        public const float FoundInitialDailyUpkeep = 35f;
        public const float FoundBaseTuition = 175f;
        public const float FoundBaseQualityCeiling = 55f;
        public const int MaxPlayerFoundedPerHouse = 1;

        // Endowment
        public const float EndowmentStepCost = 1500f;

        // Prestige XP thresholds for Tiers 1..5 (2-3 generations for PlayerFounded to reach T5)
        private static readonly float[] TierXpThresholds = { 0f, 120f, 320f, 620f, 1000f };

        public static readonly ResearchProposalTemplate[] ResearchTemplates =
        {
            // --- Military & Engineering (T1-T3 standard + T4-T5 breakthroughs) ---
            new ResearchProposalTemplate
            {
                effectKey = "mil_steel_tempering",
                faculty = ResearchFaculty.MilitaryEngineering, tier = 1, defaultRisk = ResearchRiskLevel.Cautious,
                title = "Crucible Steel Tempering",
                effectSummary = "+5% weapon damage & +4% armor protection for all squads.",
                baseCost = 650f, baseDays = 140, minQuality = 15f
            },
            new ResearchProposalTemplate
            {
                effectKey = "mil_courier_relays",
                faculty = ResearchFaculty.MilitaryEngineering, tier = 1, defaultRisk = ResearchRiskLevel.Cautious,
                title = "Imperial Dispatch Relays",
                effectSummary = "+12% courier speed in battle & +3% martial power.",
                baseCost = 600f, baseDays = 130, minQuality = 15f
            },
            new ResearchProposalTemplate
            {
                effectKey = "mil_siege_logistics",
                faculty = ResearchFaculty.MilitaryEngineering, tier = 2, defaultRisk = ResearchRiskLevel.Standard,
                title = "Siege Camp Supply Tables",
                effectSummary = "-25% siege supply attrition & +12% siege progress speed.",
                baseCost = 1100f, baseDays = 180, minQuality = 30f
            },
            new ResearchProposalTemplate
            {
                effectKey = "mil_torsion_ballistics",
                faculty = ResearchFaculty.MilitaryEngineering, tier = 3, defaultRisk = ResearchRiskLevel.Ambitious,
                title = "Torsion & Bow Ballistics Treatise",
                effectSummary = "+8% ranged damage, +6% ranged range & +10% siege wall drain.",
                baseCost = 1650f, baseDays = 210, minQuality = 48f
            },
            new ResearchProposalTemplate
            {
                effectKey = "bt_mil_ballistic_ordnance",
                faculty = ResearchFaculty.MilitaryEngineering, tier = 4, defaultRisk = ResearchRiskLevel.Ambitious,
                isBreakthrough = true,
                title = "BREAKTHROUGH: Standardized Ballistic Ordnance",
                effectSummary = "Elite tactical modifier: +10% weapon dmg, +10% ranged dmg & +6% martial power in live/auto battles.",
                baseCost = 2900f, baseDays = 270, minQuality = 65f
            },
            new ResearchProposalTemplate
            {
                effectKey = "bt_mil_field_engineering",
                faculty = ResearchFaculty.MilitaryEngineering, tier = 5, defaultRisk = ResearchRiskLevel.Radical,
                isBreakthrough = true,
                title = "BREAKTHROUGH: Counter-Bastion Field Engineering",
                effectSummary = "Master siegecraft: +28% siege speed, -30% enemy fortification bonus in assaults & +6% armor.",
                baseCost = 3800f, baseDays = 320, minQuality = 78f
            },

            // --- Economy & Industry (T1-T3 standard + T4-T5 breakthroughs) ---
            new ResearchProposalTemplate
            {
                effectKey = "eco_double_entry",
                faculty = ResearchFaculty.EconomyIndustry, tier = 1, defaultRisk = ResearchRiskLevel.Cautious,
                title = "Double-Entry Guild Ledgers",
                effectSummary = "+5% fief tax & trade income.",
                baseCost = 650f, baseDays = 140, minQuality = 15f
            },
            new ResearchProposalTemplate
            {
                effectKey = "eco_craft_standardization",
                faculty = ResearchFaculty.EconomyIndustry, tier = 2, defaultRisk = ResearchRiskLevel.Standard,
                title = "Workshop Pattern Standardization",
                effectSummary = "+8% artisan production recipe yield across owned fiefs.",
                baseCost = 1100f, baseDays = 180, minQuality = 30f
            },
            new ResearchProposalTemplate
            {
                effectKey = "eco_merchant_credit",
                faculty = ResearchFaculty.EconomyIndustry, tier = 3, defaultRisk = ResearchRiskLevel.Ambitious,
                title = "Chartered Bills of Exchange",
                effectSummary = "-2% loan APR, +20% credit limit & +5% trade income.",
                baseCost = 1600f, baseDays = 210, minQuality = 46f
            },
            new ResearchProposalTemplate
            {
                effectKey = "bt_eco_industrial_charter",
                faculty = ResearchFaculty.EconomyIndustry, tier = 4, defaultRisk = ResearchRiskLevel.Ambitious,
                isBreakthrough = true,
                title = "BREAKTHROUGH: Water-Driven Guild Mills",
                effectSummary = "Advanced industry tier: +16% production recipe yield & +7% tax/trade revenue.",
                baseCost = 2850f, baseDays = 265, minQuality = 64f
            },
            new ResearchProposalTemplate
            {
                effectKey = "bt_eco_guild_banking",
                faculty = ResearchFaculty.EconomyIndustry, tier = 5, defaultRisk = ResearchRiskLevel.Radical,
                isBreakthrough = true,
                title = "BREAKTHROUGH: Sovereign Reserve Banking",
                effectSummary = "Landmark finance: -4% loan APR, +40% credit limit & +10% tax/trade revenue.",
                baseCost = 3700f, baseDays = 310, minQuality = 76f
            },

            // --- Medicine (T1-T3 standard + T4-T5 breakthroughs) ---
            new ResearchProposalTemplate
            {
                effectKey = "med_midwifery_codex",
                faculty = ResearchFaculty.Medicine, tier = 1, defaultRisk = ResearchRiskLevel.Cautious,
                title = "Sanitary Midwifery & Court Medicine",
                effectSummary = "-60% pregnancy miscarriage & childbirth complication risk.",
                baseCost = 620f, baseDays = 140, minQuality = 15f
            },
            new ResearchProposalTemplate
            {
                effectKey = "med_herbal_pharmacopoeia",
                faculty = ResearchFaculty.Medicine, tier = 2, defaultRisk = ResearchRiskLevel.Standard,
                title = "Botanical Pharmacopoeia",
                effectSummary = "-18% Elder & Frail annual mortality.",
                baseCost = 1150f, baseDays = 185, minQuality = 30f
            },
            new ResearchProposalTemplate
            {
                effectKey = "med_anatomical_dissection",
                faculty = ResearchFaculty.Medicine, tier = 3, defaultRisk = ResearchRiskLevel.Radical,
                title = "Systematic Anatomical Inquiry",
                effectSummary = "-20% Elder/Frail mortality & -18% pregnancy risk (controversial!).",
                baseCost = 1700f, baseDays = 210, minQuality = 48f
            },
            new ResearchProposalTemplate
            {
                effectKey = "bt_med_longevity",
                faculty = ResearchFaculty.Medicine, tier = 4, defaultRisk = ResearchRiskLevel.Radical,
                isBreakthrough = true,
                title = "BREAKTHROUGH: Humoral Longevity Regimen",
                effectSummary = "Medical breakthrough: -35% Elder/Frail mortality, -25% pregnancy risk & +6 max natural age.",
                baseCost = 3000f, baseDays = 280, minQuality = 66f
            },

            // --- Statecraft & Law (T1-T3 standard + T4-T5 breakthroughs) ---
            new ResearchProposalTemplate
            {
                effectKey = "law_rhetoric_manuals",
                faculty = ResearchFaculty.StatecraftLaw, tier = 1, defaultRisk = ResearchRiskLevel.Cautious,
                title = "Oratory & Petition Rhetoric",
                effectSummary = "+12% noble lobbying gain & +1.5 monthly Influence.",
                baseCost = 650f, baseDays = 135, minQuality = 15f
            },
            new ResearchProposalTemplate
            {
                effectKey = "law_chancery_precedent",
                faculty = ResearchFaculty.StatecraftLaw, tier = 2, defaultRisk = ResearchRiskLevel.Standard,
                title = "Chancery Statute Compendium",
                effectSummary = "+15% council motion vote weight & +2.0 monthly Influence.",
                baseCost = 1150f, baseDays = 180, minQuality = 30f
            },
            new ResearchProposalTemplate
            {
                effectKey = "law_diplomatic_precedence",
                faculty = ResearchFaculty.StatecraftLaw, tier = 2, defaultRisk = ResearchRiskLevel.Standard,
                title = "Codified Diplomatic Precedence",
                effectSummary = "+8 House Approval on courtship gifts & proposals, +1.5 monthly Influence.",
                baseCost = 1050f, baseDays = 165, minQuality = 28f
            },
            new ResearchProposalTemplate
            {
                effectKey = "law_sovereign_treatise",
                faculty = ResearchFaculty.StatecraftLaw, tier = 3, defaultRisk = ResearchRiskLevel.Ambitious,
                title = "On Natural Rights & Estates",
                effectSummary = "+18% vote weight, +15% lobby gain & faction stability (may anger traditionalists).",
                baseCost = 1700f, baseDays = 215, minQuality = 48f
            },
            new ResearchProposalTemplate
            {
                effectKey = "bt_law_grand_codex",
                faculty = ResearchFaculty.StatecraftLaw, tier = 5, defaultRisk = ResearchRiskLevel.Radical,
                isBreakthrough = true,
                title = "BREAKTHROUGH: The Grand Codex of Congia",
                effectSummary = "Landmark realm law: +30% council vote weight, +25% lobby gain & +5.0 monthly Influence.",
                baseCost = 3600f, baseDays = 310, minQuality = 75f
            }
        };

        public static string[] GreatWorkPrefixes =
        {
            "The Grand", "On the Principles of", "Codex of", "Annotations on",
            "Complete Treatise of", "Summa of", "Annals of", "Treatise on"
        };

        public static string[] GraduateMaleNames =
        {
            "Anselm", "Bernard", "Caspar", "Damian", "Eustace", "Fabian", "Gervase", "Hugh",
            "Ignatius", "Julian", "Laurent", "Matthias", "Nicholas", "Odo", "Peter", "Quentin",
            "Raphael", "Sebastian", "Theodore", "Valentine", "Walter", "Zachary"
        };

        public static string[] GraduateFemaleNames =
        {
            "Beatrice", "Cecilia", "Dorothea", "Eleanor", "Felicity", "Giselle", "Heloise", "Isadora",
            "Juliana", "Katherine", "Lavinia", "Marguerite", "Natalia", "Octavia", "Philippa", "Rosamund",
            "Seraphina", "Theodora", "Ursula", "Vivienne"
        };

        public static string GetFacultyLabel(ResearchFaculty faculty)
        {
            switch (faculty)
            {
                case ResearchFaculty.MilitaryEngineering: return "Military & Engineering";
                case ResearchFaculty.EconomyIndustry: return "Economy & Industry";
                case ResearchFaculty.Medicine: return "Medicine";
                case ResearchFaculty.StatecraftLaw: return "Statecraft & Law";
                default: return faculty.ToString();
            }
        }

        public static string GetRoleLabel(FacultyRole role)
        {
            switch (role)
            {
                case FacultyRole.Dean: return "Dean";
                case FacultyRole.ChairMilitaryEngineering: return "Chair: Military & Eng.";
                case FacultyRole.ChairEconomyIndustry: return "Chair: Economy & Ind.";
                case FacultyRole.ChairMedicine: return "Chair: Medicine";
                case FacultyRole.ChairStatecraftLaw: return "Chair: Statecraft & Law";
                default: return role.ToString();
            }
        }

        public static FacultyRole GetChairRoleForFaculty(ResearchFaculty faculty)
        {
            switch (faculty)
            {
                case ResearchFaculty.MilitaryEngineering: return FacultyRole.ChairMilitaryEngineering;
                case ResearchFaculty.EconomyIndustry: return FacultyRole.ChairEconomyIndustry;
                case ResearchFaculty.Medicine: return FacultyRole.ChairMedicine;
                case ResearchFaculty.StatecraftLaw: return FacultyRole.ChairStatecraftLaw;
                default: return FacultyRole.ChairMilitaryEngineering;
            }
        }

        public static string GetRiskLabel(ResearchRiskLevel risk)
        {
            switch (risk)
            {
                case ResearchRiskLevel.Cautious: return "Cautious";
                case ResearchRiskLevel.Standard: return "Standard";
                case ResearchRiskLevel.Ambitious: return "Ambitious";
                case ResearchRiskLevel.Radical: return "Radical";
                default: return risk.ToString();
            }
        }

        public static float GetTierXpThreshold(int targetTier)
        {
            int idx = Math.Max(1, Math.Min(MaxPrestigeTier, targetTier)) - 1;
            return TierXpThresholds[idx];
        }

        public static float GetLibraryQualityBonus(int libraryLevel, bool isPlayerFounded)
        {
            int lv = Math.Max(0, Math.Min(ManorAndCouncilCatalog.MaxWingLevel, libraryLevel));
            return isPlayerFounded ? lv * 3.0f : lv * 1.0f;
        }

        public static float GetLibraryResearchSpeedPct(int libraryLevel, bool isPlayerFounded)
        {
            int lv = Math.Max(0, Math.Min(ManorAndCouncilCatalog.MaxWingLevel, libraryLevel));
            return isPlayerFounded ? lv * 0.04f : lv * 0.015f;
        }

        public static float GetBaseRiskFailureChance(ResearchRiskLevel risk)
        {
            switch (risk)
            {
                case ResearchRiskLevel.Cautious: return 0.04f;
                case ResearchRiskLevel.Standard: return 0.12f;
                case ResearchRiskLevel.Ambitious: return 0.24f;
                case ResearchRiskLevel.Radical: return 0.36f;
                default: return 0.12f;
            }
        }

        public static float GetBaseRiskPushbackChance(ResearchRiskLevel risk, ResearchFaculty faculty)
        {
            float baseCh = 0f;
            if (risk == ResearchRiskLevel.Ambitious) baseCh = 0.22f;
            else if (risk == ResearchRiskLevel.Radical) baseCh = 0.55f;
            else if (risk == ResearchRiskLevel.Standard) baseCh = 0.06f;

            if (faculty == ResearchFaculty.StatecraftLaw || faculty == ResearchFaculty.Medicine)
                baseCh *= 1.35f;
            return Math.Min(0.85f, baseCh);
        }

        public static float GetEndowmentDailyUpkeepDiscount(int endowmentLevel)
        {
            return Math.Max(0f, Math.Min(0.40f, endowmentLevel * 0.04f));
        }

        public static ResearchProposalTemplate FindTemplate(string effectKey)
        {
            if (string.IsNullOrEmpty(effectKey)) return null;
            for (int i = 0; i < ResearchTemplates.Length; i++)
            {
                if (string.Equals(ResearchTemplates[i].effectKey, effectKey, StringComparison.Ordinal))
                    return ResearchTemplates[i];
            }
            return null;
        }
    }
}
