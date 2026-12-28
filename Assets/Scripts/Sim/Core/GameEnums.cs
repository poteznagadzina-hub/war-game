namespace WarGame
{
    public enum Faction
    {
        Player,
        Enemy
    }

    public enum UnitType
    {
        Infantry,
        Archers,
        Cavalry,
        Commander
    }

    public enum BattleBiome
    {
        Temperate = 0,
        Desert = 1,
        Snow = 2,
        Marsh = 3
    }

    public enum TerrainType
    {
        Plains,
        Road,
        Forest,
        Hill,
        River,
        Bridge,
        Ford,
        DeepSnow,
        FrozenWater,
        SandDune,
        Bog
    }

    public enum OrderStance
    {
        Hold,
        Advance,
        Retreat
    }

    public enum SquadState
    {
        Idle,
        Moving,
        Engaged,
        Routing,
        Destroyed
    }

    public enum BattlePhase
    {
        MainMenu,
        PresetSelect,
        ArmyCreator,
        SkillTree,
        Deployment,
        Battle,
        Victory,
        Defeat,
        CampaignSetup,
        CampaignMap
    }

    public enum WeaponType
    {
        ArmingSword,
        Polearm,
        Greataxe,
        Longbow,
        Crossbow,
        Shortbow,
        Lance,
        CavalrySaber,
        HorseBow
    }

    public enum ArmorType
    {
        Light,
        Medium,
        Heavy
    }

    public enum SecondaryType
    {
        None,
        Buckler,
        HeaterShield,
        TowerShield,
        Pavise,
        FootGuard,
        LightSteed,
        Warhorse,
        BardedDestrier
    }

    public enum CourierType
    {
        Order,
        Report
    }

    public enum ImpactArc
    {
        Front,
        Flank,
        Rear
    }

    public enum MapArchetype
    {
        RiverCrossing,
        HighlandRidge,
        WoodedValley,
        OpenSteppe,
        TwinDefiles
    }

    public enum SkillId
    {
        InspiringBanner,
        IronDiscipline,
        CustomPathDrawing,
        UnitSplitting,
        EagleEye,
        Charisma
    }

    public enum SquadOrderType
    {
        MoveOrAttack,
        Split,
        Merge,
        SearchAndDestroy,
        AreaProtection
    }

    public enum AreaOrderPhase
    {
        None,
        TransitToArea,
        ActiveInArea,
        Returning
    }
}
