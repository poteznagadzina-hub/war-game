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
        BreakAlliance = 5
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
        DramaLog = 4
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
}
