namespace WarGame.Campaign
{
    public enum Gender
    {
        Male = 0,
        Female = 1
    }

    public enum CharacterTrait
    {
        Lustful = 0,
        Chaste = 1,
        Honorable = 2,
        Deceitful = 3,
        Paranoid = 4,
        Fertile = 5,
        Barren = 6,
        Jealous = 7,
        Ambitious = 8,
        Charismatic = 9,
        Vengeful = 10
    }

    public enum BondType
    {
        Spouse = 0,
        Betrothed = 1,
        Lover = 2,
        ExSpouse = 3,
        Rival = 4,
        Friend = 5,
        Nemesis = 6,
        Betrayer = 7
    }

    public enum SecretKind
    {
        Affair = 0,
        BastardParentage = 1,
        MurderPlot = 2,
        DefectionPlot = 3,
        Embezzlement = 4
    }

    public enum PlotKind
    {
        Blackmail = 0,
        Slander = 1,
        Assassination = 2,
        Defection = 3,
        Sabotage = 4,
        BreakAlliance = 5,
        RescuePrisoner = 6
    }

    public enum DivorceReason
    {
        Infidelity = 0,
        Barrenness = 1,
        Incompatibility = 2,
        Politics = 3
    }

    public enum DynastyTab
    {
        FamilyTree = 0,
        CourtBonds = 1,
        MarriagesAndBall = 2,
        Intrigue = 3,
        DramaLog = 4,
        Education = 5,
        Careers = 6,
        ManorAndCouncil = 7,
        PrisonersAndHostages = 8,
        CourtshipAndTournaments = 9
    }

    public enum ManorWingType
    {
        CouncilRoom = 0,
        Library = 1,
        BanquetHall = 2
    }

    public enum BallChoiceAction
    {
        Flirt = 0,
        Toast = 1,
        Slander = 2,
        BrokerBetrothal = 3,
        UncoverRumor = 4,
        ChallengeDuel = 5
    }

    public enum UniversityField
    {
        ImperialLawAndSiegecraft = 0,
        CommerceAndBallistics = 1,
        NavalCartographyAndPike = 2,
        ChivalricArtsAndRhetoric = 3,
        AstronomyAndStrategy = 4,
        NaturalScienceAndEngineering = 5
    }

    public enum EducationDegree
    {
        None = 0,
        Initiate = 1,
        Scholar = 2,
        Magister = 3,
        ArchScholar = 4
    }

    public enum TrainingTrack
    {
        None = 0,
        Martial = 1,
        Stewardship = 2,
        Diplomacy = 3,
        Intrigue = 4,
        Valor = 5,
        Scholarship = 6
    }

    public enum TutorTier
    {
        None = 0,
        ApprenticeTutor = 1,
        CourtTutor = 2,
        GrandMaster = 3
    }

    public enum ChildCareer
    {
        None = 0,
        Warrior = 1,
        Scientist = 2,
        Writer = 3
    }

    public enum PregnancyStatus
    {
        Conceived = 0,
        Revealed = 1,
        LateTrimester = 2,
        Delivered = 3,
        Miscarried = 4
    }

    public enum PrisonerCustodyMode
    {
        Dungeon = 0,
        HonorableCustody = 1
    }

    public enum RansomCounterOfferKind
    {
        None = 0,
        PrisonerSwap = 1,
        DebtIOU = 2,
        TariffWaiver = 3,
        MinorFiefCession = 4
    }
}
