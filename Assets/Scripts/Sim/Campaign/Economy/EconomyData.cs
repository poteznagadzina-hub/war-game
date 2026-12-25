using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    [Serializable]
    public class MarketGoodState
    {
        public const int HistoryLength = 12;

        public int goodId;
        public float price;
        public float prevPrice;
        public float baseValue;
        public float stock;
        public float targetStock;
        public float dailySupply;
        public float dailyDemand;
        public float lastNetFlow;
        public float lastTradeVolume;
        public float[] priceHistory = new float[HistoryLength];

        public float PriceDeltaPct => prevPrice > 0.0001f ? (price - prevPrice) / prevPrice : 0f;
        public float PriceVsBasePct => baseValue > 0.0001f ? (price - baseValue) / baseValue : 0f;
        public float StockRatio => targetStock > 0.001f ? stock / targetStock : (stock > 0f ? 2f : 0f);

        public void RecordHistorySnapshot()
        {
            if (priceHistory == null || priceHistory.Length != HistoryLength)
            {
                priceHistory = new float[HistoryLength];
                for (int i = 0; i < HistoryLength; i++) priceHistory[i] = price;
                return;
            }
            for (int i = 0; i < HistoryLength - 1; i++)
                priceHistory[i] = priceHistory[i + 1];
            priceHistory[HistoryLength - 1] = price;
        }
    }

    [Serializable]
    public class MarketState
    {
        public int marketId;
        public int centerFiefId;
        public int ownerKingdomId;
        public string name;
        public bool isBlockaded;
        public float totalTurnoverMonthly;
        public float gdpIndex;
        public float foodPriceIndex = 1f;
        public float supplyPriceIndex = 1f;
        public float rollingTurnoverDaily;
        public List<MarketGoodState> goods = new List<MarketGoodState>();

        [NonSerialized] private Dictionary<int, MarketGoodState> _goodCache;

        public void RebuildCache()
        {
            _goodCache = new Dictionary<int, MarketGoodState>(goods != null ? goods.Count : 72);
            if (goods == null) return;
            for (int i = 0; i < goods.Count; i++)
            {
                if (goods[i] != null)
                    _goodCache[goods[i].goodId] = goods[i];
            }
        }

        public MarketGoodState GetGood(int goodId)
        {
            if (_goodCache == null || (goods != null && _goodCache.Count != goods.Count))
                RebuildCache();
            MarketGoodState result;
            return _goodCache.TryGetValue(goodId, out result) ? result : null;
        }
    }

    [Serializable]
    public class MarketRouteEdge
    {
        public int fromMarketId;
        public int toMarketId;
        public TradeRouteKind kind;
        public float distance;
        public float baseCapacity;
        public float currentFlowVolume;
    }

    [Serializable]
    public class GoodOutputEntry
    {
        public int goodId;
        public float amount;
    }

    [Serializable]
    public class WarehouseSlot
    {
        public int goodId;
        public float quantity;
        public float avgPurchasePrice;
        public bool isContraband;
    }

    [Serializable]
    public class FiefEconomyState
    {
        public int fiefId;
        public int marketId;
        public float devastation;
        public int lootedCooldownDays;
        public float ruralFulfillment = 0.75f;
        public float urbanFulfillment = 0.70f;
        public float eliteFulfillment = 0.65f;
        public float foodSecurity = 0.85f;
        public float localOutputValue;
        public int activeRecipeCount;
        public int starvedRecipeCount;
        public List<GoodOutputEntry> lastGoodOutputs = new List<GoodOutputEntry>();
        public List<WarehouseSlot> warehouse = new List<WarehouseSlot>();

        public WarehouseSlot GetWarehouseSlot(int goodId)
        {
            if (warehouse == null) return null;
            for (int i = 0; i < warehouse.Count; i++)
            {
                if (warehouse[i] != null && warehouse[i].goodId == goodId)
                    return warehouse[i];
            }
            return null;
        }
    }

    [Serializable]
    public class KingdomFiscalState
    {
        public int kingdomId;
        public float salesTaxRate = 0.06f;
        public float pollTaxRate = 0.05f;
        public float landTaxRate = 0.08f;
        public CurrencyPolicy currencyPolicy = CurrencyPolicy.Standard;
        public float coinMintingRate = 0.25f;
        public float moneySupplyIndex = 1.0f;
        public float inflationRate = 0.0f;
        public float creditRating = 75f;
        public float lastMonthTaxRevenue;
        public float lastMonthTariffRevenue;
        public float lastMonthMintingRevenue;
        public float lastMonthUpkeepExpense;
        public float lastMonthDebtService;
        public float lastMonthNetBudget;
        public float accumulatingTaxRevenue;
        public float accumulatingTariffRevenue;
        public float accumulatingMintingRevenue;
        public float accumulatingUpkeepExpense;
        public float accumulatingDebtService;
        public float cumulativeTradeVolume;
        public float monthlyGdp;
    }

    [Serializable]
    public class LoanState
    {
        public int loanId;
        public int borrowerKingdomId;
        public int borrowerLordId = -1;
        public string lenderName;
        public float principal;
        public float remainingBalance;
        public float interestRateAnnual;
        public float monthlyPayment;
        public int monthsRemaining;
        public int missedPayments;
        public LoanStatus status = LoanStatus.Active;
    }

    [Serializable]
    public class TradeCaravan
    {
        public int caravanId;
        public int ownerKingdomId;
        public int ownerLordId = -1;
        public int linkedCharterId = -1;
        public int originMarketId;
        public int destMarketId;
        public int originFiefId;
        public int destFiefId;
        public int goodId;
        public float quantity;
        public float purchaseValue;
        public bool isSea;
        public float worldX;
        public float worldY;
        public float progress;
        public float speedPerDay = 0.08f;
        public float riskLevel = 0.1f;
        public float escortPower = 1.0f;
        public CaravanState state = CaravanState.InTransit;
    }

    public struct ArbitrageOpportunity
    {
        public int goodId;
        public int buyMarketId;
        public int sellMarketId;
        public string buyMarketName;
        public string sellMarketName;
        public float buyPrice;
        public float sellPrice;
        public float availableStock;
        public float tariffRate;
        public float estimatedMarginPct;
        public float estimatedProfitPerUnit;
        public bool isSea;
        public float distance;
        public int buyAgeDays;
        public int sellAgeDays;
        public bool isStale;
    }

    /// <summary>
    /// Root dynamic economy state attached to CampaignState.
    /// 100% Unity JsonUtility-compatible (flat lists, no Dictionaries or jagged arrays).
    /// </summary>
    [Serializable]
    public class EconomyState
    {
        public bool initialized;
        public Season currentSeason = Season.Spring;
        public float globalPriceIndex = 1f;
        public float totalWorldGdp;
        public int nextCaravanId = 1;
        public int nextLoanId = 1;
        public int lastHistorySnapshotDay = -1;
        public float playerCargoCapacity = 120f;

        public List<MarketState> markets = new List<MarketState>();
        public List<MarketRouteEdge> routes = new List<MarketRouteEdge>();
        public List<FiefEconomyState> fiefs = new List<FiefEconomyState>();
        public List<KingdomFiscalState> kingdomFiscals = new List<KingdomFiscalState>();
        public List<LoanState> loans = new List<LoanState>();
        public List<TradeCaravan> caravans = new List<TradeCaravan>();
        public List<WarehouseSlot> playerArmyCargo = new List<WarehouseSlot>();

        [NonSerialized] private Dictionary<int, MarketState> _marketCache;
        [NonSerialized] private Dictionary<int, FiefEconomyState> _fiefEconCache;
        [NonSerialized] private Dictionary<int, KingdomFiscalState> _fiscalCache;

        public void RebuildCaches()
        {
            _marketCache = new Dictionary<int, MarketState>(markets != null ? markets.Count : 72);
            if (markets != null)
            {
                for (int i = 0; i < markets.Count; i++)
                {
                    MarketState m = markets[i];
                    if (m != null)
                    {
                        m.RebuildCache();
                        _marketCache[m.marketId] = m;
                    }
                }
            }

            _fiefEconCache = new Dictionary<int, FiefEconomyState>(fiefs != null ? fiefs.Count : 400);
            if (fiefs != null)
            {
                for (int i = 0; i < fiefs.Count; i++)
                {
                    if (fiefs[i] != null)
                        _fiefEconCache[fiefs[i].fiefId] = fiefs[i];
                }
            }

            _fiscalCache = new Dictionary<int, KingdomFiscalState>(kingdomFiscals != null ? kingdomFiscals.Count : 8);
            if (kingdomFiscals != null)
            {
                for (int i = 0; i < kingdomFiscals.Count; i++)
                {
                    if (kingdomFiscals[i] != null)
                        _fiscalCache[kingdomFiscals[i].kingdomId] = kingdomFiscals[i];
                }
            }
        }

        public MarketState GetMarket(int marketId)
        {
            if (_marketCache == null || (markets != null && _marketCache.Count != markets.Count))
                RebuildCaches();
            MarketState m;
            return _marketCache.TryGetValue(marketId, out m) ? m : null;
        }

        public FiefEconomyState GetFiefEconomy(int fiefId)
        {
            if (_fiefEconCache == null || (fiefs != null && _fiefEconCache.Count != fiefs.Count))
                RebuildCaches();
            FiefEconomyState fe;
            return _fiefEconCache.TryGetValue(fiefId, out fe) ? fe : null;
        }

        public KingdomFiscalState GetKingdomFiscal(int kingdomId)
        {
            if (_fiscalCache == null || (kingdomFiscals != null && _fiscalCache.Count != kingdomFiscals.Count))
                RebuildCaches();
            KingdomFiscalState kf;
            return _fiscalCache.TryGetValue(kingdomId, out kf) ? kf : null;
        }

        public WarehouseSlot GetPlayerCargoSlot(int goodId)
        {
            if (playerArmyCargo == null) return null;
            for (int i = 0; i < playerArmyCargo.Count; i++)
            {
                if (playerArmyCargo[i] != null && playerArmyCargo[i].goodId == goodId)
                    return playerArmyCargo[i];
            }
            return null;
        }

        public float GetPlayerCargoUsed()
        {
            float sum = 0f;
            if (playerArmyCargo == null) return 0f;
            for (int i = 0; i < playerArmyCargo.Count; i++)
            {
                if (playerArmyCargo[i] != null && playerArmyCargo[i].quantity > 0f)
                    sum += playerArmyCargo[i].quantity;
            }
            return sum;
        }
    }
}
