namespace WarGame.Campaign
{
    public enum Season
    {
        Spring = 0,
        Summer = 1,
        Autumn = 2,
        Winter = 3
    }

    public enum PopStratum
    {
        Rural = 0,
        Urban = 1,
        Elite = 2
    }

    public enum CaravanState
    {
        InTransit = 0,
        Arrived = 1,
        Raided = 2,
        Lost = 3
    }

    public enum CurrencyPolicy
    {
        Sound = 0,
        Standard = 1,
        Debased = 2
    }

    public enum LoanStatus
    {
        Active = 0,
        PaidOff = 1,
        Defaulted = 2
    }

    public enum TradeRouteKind
    {
        Land = 0,
        Road = 1,
        Sea = 2
    }

    public enum EconomyTab
    {
        Markets = 0,
        Arbitrage = 1,
        Warehouse = 2,
        Caravans = 3
    }

    public static class EconomyEnumHelpers
    {
        public static Season GetSeasonForMonth(int month)
        {
            if (month >= 3 && month <= 5) return Season.Spring;
            if (month >= 6 && month <= 8) return Season.Summer;
            if (month >= 9 && month <= 11) return Season.Autumn;
            return Season.Winter;
        }

        public static string GetSeasonLabel(Season season)
        {
            switch (season)
            {
                case Season.Spring: return "Spring";
                case Season.Summer: return "Summer";
                case Season.Autumn: return "Autumn";
                case Season.Winter: return "Winter";
                default: return "Spring";
            }
        }

        public static string GetCurrencyPolicyLabel(CurrencyPolicy policy)
        {
            switch (policy)
            {
                case CurrencyPolicy.Sound: return "Sound Coin";
                case CurrencyPolicy.Standard: return "Standard";
                case CurrencyPolicy.Debased: return "Debased";
                default: return "Standard";
            }
        }
    }
}
