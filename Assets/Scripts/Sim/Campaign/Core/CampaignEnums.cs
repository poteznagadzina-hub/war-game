using System;

namespace WarGame.Campaign
{
    public enum PoliticalSystemType
    {
        FeudalMonarchy,
        ImperialBureaucracy,
        MerchantRepublic,
        NomadicClanMeritocracy
    }

    public enum CampaignMapView
    {
        Campaign = 0,
        Politics = 1,
        Economy = 2
    }

    public enum MapMode
    {
        Political,
        FiefOwnership,
        Diplomacy,
        TradeProsperity,
        Terrain,
        PriceHeatmap,
        SupplyDeficit,
        TradeFlow,
        WarFronts,
        LoyaltyAndFactions
    }

    public enum FiefTier
    {
        Village,
        Town,
        City,
        Capital
    }

    public enum BuildingType
    {
        Granary,
        MarketHall,
        ResourceWorkshop,
        HarborWharf,
        Barracks,
        ArcheryGrounds,
        Stables,
        Fortifications,
        Courthouse,
        Temple,
        PavedRoads,
        Forge,
        Fletcher,
        TradePost,
        Shipyard,
        Farms
    }

    public enum BuildingCategory
    {
        Economy,
        Military,
        Civic
    }

    public enum InvestmentType
    {
        ProsperityGrant,
        LandDevelopment,
        CivicFestival,
        GarrisonDrill
    }

    public enum DiplomaticStance
    {
        War,
        Rival,
        Suspicion,
        Neutral,
        Friendly,
        Ally,
        Suzerain,
        Vassal
    }

    public enum MotionType
    {
        FiefGrant,
        DeclareWar,
        ProposePeace,
        TradePact,
        RecruitmentPact,
        TariffChange,
        Embargo,
        PoliticalLawReform,
        TaxLawChange
    }

    public enum NobleRank
    {
        Baron,
        Count,
        Duke,
        GrandDuke,
        Sovereign
    }

    public enum TaxPolicy
    {
        Low,
        Normal,
        High,
        Extortionate
    }

    public enum LordPersonality
    {
        Honorable,
        Ambitious,
        Mercantile,
        Warlike,
        Cautious
    }

    public enum StrategicGoodCategory
    {
        None,
        Food,
        Construction,
        Metal,
        Mounts,
        Luxury,
        Naval,
        Supply
    }

    public enum FactionType
    {
        WarParty,
        MerchantGuild,
        ReformistLeague,
        IndependenceLeague,
        ClaimantFaction
    }

    public enum EncounterKind
    {
        FieldBattle,
        SiegeAssault,
        ClanDuel
    }

    /// <summary>
    /// Pure-C# parsing and display-label helpers for campaign enums.
    /// Safe for both Unity runtime and headless .NET tests.
    /// </summary>
    public static class CampaignEnumHelpers
    {
        public static PoliticalSystemType ParsePoliticalSystem(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return PoliticalSystemType.FeudalMonarchy;
            string s = raw.Trim();
            if (Enum.TryParse(s, true, out PoliticalSystemType parsed)) return parsed;

            string lower = s.ToLowerInvariant();
            if (lower.Contains("imperial") || lower.Contains("bureau")) return PoliticalSystemType.ImperialBureaucracy;
            if (lower.Contains("merchant") || lower.Contains("republic")) return PoliticalSystemType.MerchantRepublic;
            if (lower.Contains("nomad") || lower.Contains("clan") || lower.Contains("merit")) return PoliticalSystemType.NomadicClanMeritocracy;
            return PoliticalSystemType.FeudalMonarchy;
        }

        public static FiefTier ParseFiefTier(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return FiefTier.Village;
            if (Enum.TryParse(raw.Trim(), true, out FiefTier parsed)) return parsed;

            string lower = raw.Trim().ToLowerInvariant();
            if (lower.Contains("capital")) return FiefTier.Capital;
            if (lower.Contains("city")) return FiefTier.City;
            if (lower.Contains("town") || lower.Contains("fort")) return FiefTier.Town;
            return FiefTier.Village;
        }

        public static DiplomaticStance ParseDiplomaticStance(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return DiplomaticStance.Neutral;
            string s = raw.Trim();
            if (Enum.TryParse(s, true, out DiplomaticStance parsed)) return parsed;

            string lower = s.ToLowerInvariant();
            if (lower == "enemy" || lower == "war" || lower == "atwar") return DiplomaticStance.War;
            if (lower == "rival") return DiplomaticStance.Rival;
            if (lower == "suspicion" || lower == "suspicious") return DiplomaticStance.Suspicion;
            if (lower == "friendly") return DiplomaticStance.Friendly;
            if (lower == "ally" || lower == "allied") return DiplomaticStance.Ally;
            if (lower == "suzerain" || lower == "overlord") return DiplomaticStance.Suzerain;
            if (lower == "vassal" || lower == "tributary") return DiplomaticStance.Vassal;
            return DiplomaticStance.Neutral;
        }

        public static StrategicGoodCategory ParseGoodCategory(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return StrategicGoodCategory.None;
            if (Enum.TryParse(raw.Trim(), true, out StrategicGoodCategory parsed)) return parsed;

            string lower = raw.Trim().ToLowerInvariant();
            if (lower.Contains("food") || lower.Contains("aquatic")) return StrategicGoodCategory.Food;
            if (lower.Contains("construct") || lower.Contains("timber") || lower.Contains("stone")) return StrategicGoodCategory.Construction;
            if (lower.Contains("metal") || lower.Contains("ore") || lower.Contains("weapon")) return StrategicGoodCategory.Metal;
            if (lower.Contains("mount") || lower.Contains("horse")) return StrategicGoodCategory.Mounts;
            if (lower.Contains("luxur") || lower.Contains("silk") || lower.Contains("spice")) return StrategicGoodCategory.Luxury;
            if (lower.Contains("naval") || lower.Contains("ship")) return StrategicGoodCategory.Naval;
            if (lower.Contains("supply") || lower.Contains("cloth") || lower.Contains("tool")) return StrategicGoodCategory.Supply;
            return StrategicGoodCategory.None;
        }

        public static string GetPoliticalSystemLabel(PoliticalSystemType system)
        {
            switch (system)
            {
                case PoliticalSystemType.FeudalMonarchy: return "Feudal Monarchy";
                case PoliticalSystemType.ImperialBureaucracy: return "Imperial Bureaucracy";
                case PoliticalSystemType.MerchantRepublic: return "Merchant Republic";
                case PoliticalSystemType.NomadicClanMeritocracy: return "Nomadic Clan Meritocracy";
                default: return system.ToString();
            }
        }

        public static string GetPoliticalSystemSummary(PoliticalSystemType system)
        {
            switch (system)
            {
                case PoliticalSystemType.FeudalMonarchy:
                    return "Influence-weighted Council of Lords votes on fief grants, wars, and taxes; sovereign holds veto power.";
                case PoliticalSystemType.ImperialBureaucracy:
                    return "Ruler appoints fiefs by Imperial Merit; lords petition the throne and climb ministerial ranks.";
                case PoliticalSystemType.MerchantRepublic:
                    return "Patrician Senate votes via gold bids; elected Doge serves fixed terms; +20% trade charter profits.";
                case PoliticalSystemType.NomadicClanMeritocracy:
                    return "Renown-weighted Kurultai assembly; rivals may issue Clan Duels for contested fiefs or pay Blood Tribute.";
                default:
                    return string.Empty;
            }
        }

        public static string GetRankTitle(NobleRank rank, PoliticalSystemType system = PoliticalSystemType.FeudalMonarchy)
        {
            switch (system)
            {
                case PoliticalSystemType.ImperialBureaucracy:
                    switch (rank)
                    {
                        case NobleRank.Baron: return "Magistrate";
                        case NobleRank.Count: return "Prefect";
                        case NobleRank.Duke: return "Governor";
                        case NobleRank.GrandDuke: return "Archon";
                        case NobleRank.Sovereign: return "Emperor";
                    }
                    break;
                case PoliticalSystemType.MerchantRepublic:
                    switch (rank)
                    {
                        case NobleRank.Baron: return "Factor";
                        case NobleRank.Count: return "Syndic";
                        case NobleRank.Duke: return "Patrician";
                        case NobleRank.GrandDuke: return "Grand Senator";
                        case NobleRank.Sovereign: return "Doge";
                    }
                    break;
                case PoliticalSystemType.NomadicClanMeritocracy:
                    switch (rank)
                    {
                        case NobleRank.Baron: return "Chieftain";
                        case NobleRank.Count: return "Bey";
                        case NobleRank.Duke: return "Noyan";
                        case NobleRank.GrandDuke: return "Orkhan";
                        case NobleRank.Sovereign: return "Khagan";
                    }
                    break;
            }

            switch (rank)
            {
                case NobleRank.Baron: return "Baron";
                case NobleRank.Count: return "Count";
                case NobleRank.Duke: return "Duke";
                case NobleRank.GrandDuke: return "Grand Duke";
                case NobleRank.Sovereign: return "Sovereign";
                default: return rank.ToString();
            }
        }

        public static string GetViewLabel(CampaignMapView view)
        {
            switch (view)
            {
                case CampaignMapView.Campaign: return "Campaign";
                case CampaignMapView.Politics: return "Politics";
                case CampaignMapView.Economy: return "Economy";
                default: return view.ToString();
            }
        }

        public static MapMode GetDefaultMapModeForView(CampaignMapView view)
        {
            switch (view)
            {
                case CampaignMapView.Politics: return MapMode.Diplomacy;
                case CampaignMapView.Economy: return MapMode.TradeProsperity;
                case CampaignMapView.Campaign:
                default: return MapMode.Political;
            }
        }

        public static CampaignMapView GetViewForMapMode(MapMode mode)
        {
            switch (mode)
            {
                case MapMode.Diplomacy:
                case MapMode.FiefOwnership:
                case MapMode.LoyaltyAndFactions:
                    return CampaignMapView.Politics;
                case MapMode.TradeProsperity:
                case MapMode.PriceHeatmap:
                case MapMode.SupplyDeficit:
                case MapMode.TradeFlow:
                    return CampaignMapView.Economy;
                case MapMode.Political:
                case MapMode.WarFronts:
                case MapMode.Terrain:
                default:
                    return CampaignMapView.Campaign;
            }
        }

        public static MapMode[] GetModesForView(CampaignMapView view)
        {
            switch (view)
            {
                case CampaignMapView.Politics:
                    return new[] { MapMode.Diplomacy, MapMode.FiefOwnership, MapMode.LoyaltyAndFactions };
                case CampaignMapView.Economy:
                    return new[] { MapMode.TradeProsperity, MapMode.PriceHeatmap, MapMode.SupplyDeficit, MapMode.TradeFlow };
                case CampaignMapView.Campaign:
                default:
                    return new[] { MapMode.Political, MapMode.WarFronts, MapMode.Terrain };
            }
        }

        public static string GetMapModeLabel(MapMode mode)
        {
            switch (mode)
            {
                case MapMode.Political: return "Political";
                case MapMode.FiefOwnership: return "Lords/Fiefs";
                case MapMode.Diplomacy: return "Diplomacy";
                case MapMode.TradeProsperity: return "Trade & Prosperity";
                case MapMode.Terrain: return "Terrain";
                case MapMode.PriceHeatmap: return "Price Heatmap";
                case MapMode.SupplyDeficit: return "Supply Deficit";
                case MapMode.TradeFlow: return "Trade Flows";
                case MapMode.WarFronts: return "War Fronts";
                case MapMode.LoyaltyAndFactions: return "Loyalty & Factions";
                default: return mode.ToString();
            }
        }

        public static string GetFactionTypeLabel(FactionType type)
        {
            switch (type)
            {
                case FactionType.WarParty: return "War Party";
                case FactionType.MerchantGuild: return "Merchant Guild";
                case FactionType.ReformistLeague: return "Reformist League";
                case FactionType.IndependenceLeague: return "Independence League";
                case FactionType.ClaimantFaction: return "Claimant Faction";
                default: return type.ToString();
            }
        }
    }
}
