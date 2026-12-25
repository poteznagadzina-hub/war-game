using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    public enum UniversityKind
    {
        Capital = 0,
        PlayerFounded = 1
    }

    public enum ResearchFaculty
    {
        MilitaryEngineering = 0,
        EconomyIndustry = 1,
        Medicine = 2,
        StatecraftLaw = 3
    }

    public enum ResearchRiskLevel
    {
        Cautious = 0,
        Standard = 1,
        Ambitious = 2,
        Radical = 3
    }

    public enum FacultyRole
    {
        Dean = 0,
        ChairMilitaryEngineering = 1,
        ChairEconomyIndustry = 2,
        ChairMedicine = 3,
        ChairStatecraftLaw = 4
    }

    public enum UniversityEventKind
    {
        ScholarPoaching = 0,
        GrantFailure = 1,
        FactionPushback = 2,
        Breakthrough = 3,
        GreatWorkArchived = 4,
        ForeignHeirBond = 5,
        ForeignHeirSecret = 6
    }

    [Serializable]
    public class UniversityStakeEntry
    {
        public int lordId = -1;
        public int percent; // 0..100
        public float totalInvested;
        public float dividendsReceived;
    }

    [Serializable]
    public class FacultyAppointment
    {
        public FacultyRole role;
        public int charId = -1; // >0 when dynasty member appointed
        public bool isDynastyMember;
        public string externalName = string.Empty;
        public float skillRating = 45f; // 1..100
        public float dailyWage = 6f;
        public int appointedDay;
        public float renownGenerated;
    }

    [Serializable]
    public class ResearchProposal
    {
        public int proposalId;
        public ResearchFaculty faculty;
        public int tier = 1; // 1..5
        public ResearchRiskLevel riskLevel = ResearchRiskLevel.Standard;
        public bool isBreakthrough;
        public string title = string.Empty;
        public string effectKey = string.Empty;
        public string effectSummary = string.Empty;
        public float fundingCost = 400f;
        public int durationDays = 180;
        public float minQuality = 20f;
        public float votesYes;
        public float votesNo;
        public string statusLabel = "Open";
    }

    [Serializable]
    public class ActiveResearchGrant
    {
        public int grantId;
        public int proposalId;
        public ResearchFaculty faculty;
        public int tier = 1;
        public ResearchRiskLevel riskLevel = ResearchRiskLevel.Standard;
        public bool isBreakthrough;
        public string title = string.Empty;
        public string effectKey = string.Empty;
        public string effectSummary = string.Empty;
        public float fundingSpent;
        public float daysCompleted;
        public int durationDays = 180;
        public float progressBoostPct;
        public float failureChance;
        public float pushbackChance;
        public int sponsorLordId = -1;
    }

    [Serializable]
    public class CompletedResearchRecord
    {
        public string effectKey = string.Empty;
        public string title = string.Empty;
        public ResearchFaculty faculty;
        public int tier = 1;
        public bool isBreakthrough;
        public int completedDay;
        public int universityId = -1;
        public string universityName = string.Empty;
        public int sponsorLordId = -1;
        public string effectSummary = string.Empty;
    }

    [Serializable]
    public class ArchivedGreatWorkRecord
    {
        public int workId;
        public int universityId = -1;
        public string title = string.Empty;
        public string authorName = string.Empty;
        public int authorCharId = -1;
        public ResearchFaculty faculty;
        public int tier = 3;
        public float qualityScore;
        public float renownAwarded;
        public float qualityCeilingBonus;
        public int archivedDay;
        public string dateString = string.Empty;
        public string originSummary = string.Empty;
    }

    [Serializable]
    public class UniversityGraduateCandidate
    {
        public int candidateId;
        public string firstName = string.Empty;
        public string epithet = string.Empty;
        public Gender gender;
        public int age = 24;
        public ResearchFaculty faculty;
        public EducationDegree degree = EducationDegree.Scholar;
        public int martial = 4;
        public int stewardship = 4;
        public int diplomacy = 4;
        public int intrigue = 4;
        public int valor = 4;
        public float education = 65f;
        public float monthlyStipend = 22f;
        public float recruitCost = 180f;
        public float tutorDiscountPct = 0.25f;
        public int spawnedDay;
    }

    [Serializable]
    public class ForeignHeirEnrollment
    {
        public int studentCharId = -1;
        public int originLordId = -1;
        public int originKingdomId = -1;
        public int daysEnrolled;
        public int durationDays = 360;
        public float tuitionPaidTotal;
        public int lastBondDay = -999;
        public int lastSecretCheckDay = -999;
    }

    [Serializable]
    public class UniversityPendingEvent
    {
        public int eventId;
        public int universityId = -1;
        public UniversityEventKind kind;
        public string headline = string.Empty;
        public string details = string.Empty;
        public int targetCharId = -1;
        public int rivalKingdomId = -1;
        public int rivalLordId = -1;
        public float retentionCost;
        public FacultyRole facultyRole;
        public int createdDay;
        public bool resolved;
        public string resolutionSummary = string.Empty;
    }

    [Serializable]
    public class UniversityToastEntry
    {
        public string message = string.Empty;
        public int fiefId = -1;
    }

    /// <summary>
    /// Persistent state for a single Capital University or Player-Founded University.
    /// 100% flat and Unity JsonUtility-compatible.
    /// </summary>
    [Serializable]
    public class UniversityState
    {
        public int universityId;
        public UniversityKind kind = UniversityKind.Capital;
        public int capitalKingdomId = -1; // 1..6 for Capital Universities, -1 for PlayerFounded
        public int fiefId = -1;
        public int founderLordId = -1;
        public string name = string.Empty;
        public string specialtyTitle = string.Empty;

        public int prestigeTier = 1; // 1..5
        public float prestigeXp;
        public int endowmentLevel; // 0..10
        public float endowmentFund;
        public float baseQualityCeiling = 55f;
        public float greatWorksCeilingBonus;
        public float scandalPenalty;
        public int scandalDaysRemaining;

        public float baseTuition = 240f;
        public float dailyProfessorUpkeep = 35f;
        public float tuitionPool;
        public float lastMonthRevenue;
        public float lastMonthDividends;
        public float lastMonthUpkeep;
        public float lastMonthNetProfit;

        public int lastProposalYear = -1;
        public int lastGraduateDay = -999;
        public int lastPoachingCheckDay = -999;
        public int lastForeignHeirCheckDay = -999;

        public List<UniversityStakeEntry> stakes = new List<UniversityStakeEntry>();
        public List<FacultyAppointment> faculty = new List<FacultyAppointment>();
        public List<ResearchProposal> proposals = new List<ResearchProposal>();
        public List<ActiveResearchGrant> activeGrants = new List<ActiveResearchGrant>();
        public List<CompletedResearchRecord> completedResearch = new List<CompletedResearchRecord>();
        public List<ArchivedGreatWorkRecord> greatWorks = new List<ArchivedGreatWorkRecord>();
        public List<UniversityGraduateCandidate> graduatePool = new List<UniversityGraduateCandidate>();
        public List<ForeignHeirEnrollment> foreignHeirs = new List<ForeignHeirEnrollment>();
        public List<UniversityPendingEvent> pendingEvents = new List<UniversityPendingEvent>();

        public void EnsureLists()
        {
            if (stakes == null) stakes = new List<UniversityStakeEntry>();
            if (faculty == null) faculty = new List<FacultyAppointment>();
            if (proposals == null) proposals = new List<ResearchProposal>();
            if (activeGrants == null) activeGrants = new List<ActiveResearchGrant>();
            if (completedResearch == null) completedResearch = new List<CompletedResearchRecord>();
            if (greatWorks == null) greatWorks = new List<ArchivedGreatWorkRecord>();
            if (graduatePool == null) graduatePool = new List<UniversityGraduateCandidate>();
            if (foreignHeirs == null) foreignHeirs = new List<ForeignHeirEnrollment>();
            if (pendingEvents == null) pendingEvents = new List<UniversityPendingEvent>();
        }

        public UniversityStakeEntry FindStake(int lordId)
        {
            if (stakes == null || lordId <= 0) return null;
            for (int i = 0; i < stakes.Count; i++)
            {
                if (stakes[i] != null && stakes[i].lordId == lordId)
                    return stakes[i];
            }
            return null;
        }

        public FacultyAppointment FindFaculty(FacultyRole role)
        {
            if (faculty == null) return null;
            for (int i = 0; i < faculty.Count; i++)
            {
                if (faculty[i] != null && faculty[i].role == role)
                    return faculty[i];
            }
            return null;
        }

        public bool HasCompletedEffect(string effectKey)
        {
            if (completedResearch == null || string.IsNullOrEmpty(effectKey)) return false;
            for (int i = 0; i < completedResearch.Count; i++)
            {
                if (completedResearch[i] != null &&
                    string.Equals(completedResearch[i].effectKey, effectKey, StringComparison.Ordinal))
                    return true;
            }
            return false;
        }

        public int CountUnresolvedEvents()
        {
            if (pendingEvents == null) return 0;
            int count = 0;
            for (int i = 0; i < pendingEvents.Count; i++)
            {
                if (pendingEvents[i] != null && !pendingEvents[i].resolved)
                    count++;
            }
            return count;
        }
    }

    /// <summary>
    /// Computed non-serialized aggregate of a House's University research buffs & breakthroughs.
    /// </summary>
    public struct UniversityBonusSummary
    {
        // Military & Engineering
        public float weaponDamageBonusPct;
        public float armorBonusPct;
        public float rangedDamageBonusPct;
        public float rangedRangeBonusPct;
        public float courierSpeedBonusPct;
        public float martialPowerBonusPct;
        public float siegeProgressMult;
        public float siegeSupplyAttritionMult;
        public bool hasBallisticOrdnanceBreakthrough;
        public bool hasFieldEngineeringBreakthrough;

        // Economy & Industry
        public float productionYieldMult;
        public float taxTradeBonusMult;
        public float bankingAprReduction;
        public float creditLimitBonusPct;
        public bool hasIndustrialCharterBreakthrough;
        public bool hasGuildBankingBreakthrough;

        // Medicine
        public float elderMortalityMult;
        public float pregnancyRiskMult;
        public int maxNaturalAgeBonus;
        public bool hasLongevityMedicineBreakthrough;

        // Statecraft & Law
        public float councilVoteWeightMult;
        public float lobbyGainMult;
        public float monthlyInfluenceBonus;
        public float factionStabilityBonus;
        public float courtshipHouseApprovalBonus;
        public bool hasGrandCodexBreakthrough;

        public int completedCount;
        public int breakthroughCount;

        public static UniversityBonusSummary Identity => new UniversityBonusSummary
        {
            siegeProgressMult = 1f,
            siegeSupplyAttritionMult = 1f,
            productionYieldMult = 1f,
            taxTradeBonusMult = 1f,
            elderMortalityMult = 1f,
            pregnancyRiskMult = 1f,
            councilVoteWeightMult = 1f,
            lobbyGainMult = 1f
        };

        public bool HasAny => completedCount > 0 || breakthroughCount > 0;
    }
}
