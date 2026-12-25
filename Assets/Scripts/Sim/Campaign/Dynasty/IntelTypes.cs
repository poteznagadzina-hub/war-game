using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    public enum IntelVisibility
    {
        HardShroud = 0,
        Stale = 1,
        Live = 2
    }

    public enum IntelReportKind
    {
        FiefOwnership = 0,
        ArmySighting = 1,
        MarketSnapshot = 2,
        ArmyOrders = 3
    }

    public enum CounterIntelPosture
    {
        Passive = 0,
        Vigilant = 1,
        Purge = 2
    }

    public enum SpyOpKind
    {
        RevealArmyOrders = 0,
        BribeSiegeGates = 1,
        BoostIntriguePlot = 2,
        FeedFalseIntel = 3
    }

    [Serializable]
    public class PerceivedFiefIntel
    {
        public int fiefId = -1;
        public int perceivedOwnerKingdomId = -1;
        public int perceivedOwnerLordId = -1;
        public int perceivedOccupierKingdomId = -1;
        public int perceivedOccupierLordId = -1;
        public int perceivedGarrison = -1; // -1 = unknown
        public int perceivedMaxGarrison = -1;
        public bool hasGarrisonIntel;
        public bool perceivedUnderSiege;
        public bool perceivedStructuresKnown;
        public int lastReportedDay = -999;
        public string sourceLabel = "Initial Map";
    }

    [Serializable]
    public class PerceivedGoodPrice
    {
        public int goodId = -1;
        public float price;
        public float baseValue;
        public float stock;
        public float targetStock;
        public float dailySupply;
        public float dailyDemand;
    }

    [Serializable]
    public class PerceivedMarketSnapshot
    {
        public int marketId = -1;
        public int centerFiefId = -1;
        public int lastReportedDay = -999;
        public bool isBlockaded;
        public float foodPriceIndex = 1f;
        public float supplyPriceIndex = 1f;
        public float totalTurnoverMonthly;
        public string sourceLabel = "Initial Ledger";
        public List<PerceivedGoodPrice> goods = new List<PerceivedGoodPrice>();

        public PerceivedGoodPrice GetGood(int goodId)
        {
            if (goods == null) return null;
            for (int i = 0; i < goods.Count; i++)
            {
                if (goods[i] != null && goods[i].goodId == goodId)
                    return goods[i];
            }
            return null;
        }
    }

    [Serializable]
    public class ArmyGhostMarker
    {
        public int lordId = -1;
        public int kingdomId = -1;
        public string lordName = string.Empty;
        public float worldX;
        public float worldY;
        public int lastSeenDay = -999;
        public float estPower;
        public int estTroops;
        public string sourceLabel = "Scout";
    }

    [Serializable]
    public class ArmyOrderReveal
    {
        public int targetLordId = -1;
        public int targetKingdomId = -1;
        public int destFiefId = -1;
        public float destWorldX;
        public float destWorldY;
        public int revealedOnDay;
        public int expiresOnDay;
    }

    [Serializable]
    public class DecoyArmyIntel
    {
        public int decoyId;
        public int sourceKingdomId = -1;
        public int targetKingdomId = -1;
        public int fakeFiefId = -1;
        public float worldX;
        public float worldY;
        public float fakePower;
        public int createdDay;
        public int expiresOnDay;
        public string label = "Phantom Warhost";
    }

    [Serializable]
    public class SiegeSabotageEntry
    {
        public int fiefId = -1;
        public int attackerKingdomId = -1;
        public float dailyMultiplier = 1.45f;
        public int appliedDay;
        public int expiresOnDay;
    }

    [Serializable]
    public class PendingIntelReport
    {
        public int reportId;
        public int observerKingdomId = -1;
        public IntelReportKind kind;
        public int createdDay;
        public int arrivalDay;
        public string sourceLabel = "Courier";

        // Fief payload
        public int fiefId = -1;
        public int ownerKingdomId = -1;
        public int ownerLordId = -1;
        public int occupierKingdomId = -1;
        public int occupierLordId = -1;
        public int garrison = -1;
        public int maxGarrison = -1;
        public bool hasGarrisonIntel;
        public bool underSiege;
        public bool structuresKnown;

        // Army sighting / order payload
        public int armyLordId = -1;
        public int armyKingdomId = -1;
        public string armyLordName = string.Empty;
        public float worldX;
        public float worldY;
        public float estPower;
        public int estTroops;
        public int destFiefId = -1;
        public float destWorldX;
        public float destWorldY;
        public int orderDurationDays;

        // Market payload
        public int marketId = -1;
        public bool isBlockaded;
        public float foodPriceIndex = 1f;
        public float supplyPriceIndex = 1f;
        public float totalTurnoverMonthly;
        public List<PerceivedGoodPrice> marketGoods = new List<PerceivedGoodPrice>();
    }

    [Serializable]
    public class SpyNetworkState
    {
        public int networkId;
        public int ownerKingdomId = -1;
        public int targetKingdomId = -1;
        public bool isActive;
        public float strength; // 0..100
        public int deployedDay;
        public int lastReportDay = -999;
        public int lastCaughtDay = -999;
        public int timesCaught;
        public string lastStatusMessage = string.Empty;

        public bool HasBorderTier => isActive && strength >= SpyNetworkEngine.BorderTierStrength;
        public bool HasInlandTier => isActive && strength >= SpyNetworkEngine.InlandTierStrength;
        public bool HasMovementTier => isActive && strength >= SpyNetworkEngine.MovementTierStrength;
    }

    [Serializable]
    public class KingdomCounterIntelState
    {
        public int kingdomId = -1;
        public CounterIntelPosture posture = CounterIntelPosture.Passive;
    }

    [Serializable]
    public class FactionIntelSnapshot
    {
        public int kingdomId = -1;
        public List<PerceivedFiefIntel> fiefs = new List<PerceivedFiefIntel>();
        public List<PerceivedMarketSnapshot> markets = new List<PerceivedMarketSnapshot>();
        public List<ArmyGhostMarker> ghostMarkers = new List<ArmyGhostMarker>();
        public List<ArmyOrderReveal> revealedOrders = new List<ArmyOrderReveal>();
        public List<DecoyArmyIntel> decoys = new List<DecoyArmyIntel>();
        public List<int> liveFiefIds = new List<int>();
        public List<int> liveEnemyLordIds = new List<int>();
        public List<int> spyRevealedFiefIds = new List<int>();
        public List<int> spyRevealedLordIds = new List<int>();

        [NonSerialized] private Dictionary<int, PerceivedFiefIntel> _fiefMap;
        [NonSerialized] private Dictionary<int, PerceivedMarketSnapshot> _marketMap;
        [NonSerialized] private HashSet<int> _liveFiefSet;
        [NonSerialized] private HashSet<int> _liveEnemySet;
        [NonSerialized] private HashSet<int> _spyFiefSet;
        [NonSerialized] private HashSet<int> _spyLordSet;

        public void RebuildCaches()
        {
            if (fiefs == null) fiefs = new List<PerceivedFiefIntel>();
            if (markets == null) markets = new List<PerceivedMarketSnapshot>();
            if (ghostMarkers == null) ghostMarkers = new List<ArmyGhostMarker>();
            if (revealedOrders == null) revealedOrders = new List<ArmyOrderReveal>();
            if (decoys == null) decoys = new List<DecoyArmyIntel>();
            if (liveFiefIds == null) liveFiefIds = new List<int>();
            if (liveEnemyLordIds == null) liveEnemyLordIds = new List<int>();
            if (spyRevealedFiefIds == null) spyRevealedFiefIds = new List<int>();
            if (spyRevealedLordIds == null) spyRevealedLordIds = new List<int>();

            _fiefMap = new Dictionary<int, PerceivedFiefIntel>(fiefs.Count + 8);
            for (int i = 0; i < fiefs.Count; i++)
            {
                if (fiefs[i] != null && fiefs[i].fiefId > 0)
                    _fiefMap[fiefs[i].fiefId] = fiefs[i];
            }

            _marketMap = new Dictionary<int, PerceivedMarketSnapshot>(markets.Count + 8);
            for (int i = 0; i < markets.Count; i++)
            {
                if (markets[i] != null && markets[i].marketId > 0)
                    _marketMap[markets[i].marketId] = markets[i];
            }

            _liveFiefSet = new HashSet<int>(liveFiefIds);
            _liveEnemySet = new HashSet<int>(liveEnemyLordIds);
            _spyFiefSet = new HashSet<int>(spyRevealedFiefIds);
            _spyLordSet = new HashSet<int>(spyRevealedLordIds);
        }

        public PerceivedFiefIntel GetFief(int fiefId)
        {
            if (_fiefMap == null) RebuildCaches();
            return _fiefMap.TryGetValue(fiefId, out PerceivedFiefIntel p) ? p : null;
        }

        public PerceivedFiefIntel GetOrCreateFief(int fiefId)
        {
            if (_fiefMap == null) RebuildCaches();
            if (_fiefMap.TryGetValue(fiefId, out PerceivedFiefIntel p)) return p;
            p = new PerceivedFiefIntel { fiefId = fiefId };
            fiefs.Add(p);
            _fiefMap[fiefId] = p;
            return p;
        }

        public PerceivedMarketSnapshot GetMarket(int marketId)
        {
            if (_marketMap == null) RebuildCaches();
            return _marketMap.TryGetValue(marketId, out PerceivedMarketSnapshot m) ? m : null;
        }

        public PerceivedMarketSnapshot GetOrCreateMarket(int marketId, int centerFiefId)
        {
            if (_marketMap == null) RebuildCaches();
            if (_marketMap.TryGetValue(marketId, out PerceivedMarketSnapshot m)) return m;
            m = new PerceivedMarketSnapshot { marketId = marketId, centerFiefId = centerFiefId };
            markets.Add(m);
            _marketMap[marketId] = m;
            return m;
        }

        public bool IsFiefLive(int fiefId)
        {
            if (_liveFiefSet == null) RebuildCaches();
            return _liveFiefSet.Contains(fiefId);
        }

        public bool IsEnemyLordLive(int lordId)
        {
            if (_liveEnemySet == null) RebuildCaches();
            return _liveEnemySet.Contains(lordId);
        }

        public bool IsFiefSpyRevealed(int fiefId)
        {
            if (_spyFiefSet == null) RebuildCaches();
            return _spyFiefSet.Contains(fiefId);
        }

        public bool IsLordSpyRevealed(int lordId)
        {
            if (_spyLordSet == null) RebuildCaches();
            return _spyLordSet.Contains(lordId);
        }

        public void SyncLiveSets()
        {
            _liveFiefSet = new HashSet<int>(liveFiefIds);
            _liveEnemySet = new HashSet<int>(liveEnemyLordIds);
            _spyFiefSet = new HashSet<int>(spyRevealedFiefIds);
            _spyLordSet = new HashSet<int>(spyRevealedLordIds);
        }
    }

    [Serializable]
    public class CampaignIntelState
    {
        public bool initialized;
        public int revision;
        public int lastTradePactSyncDay = -999;
        public int nextReportId = 1;
        public int nextNetworkId = 1;
        public int nextDecoyId = 1;
        public int lastCourierArrivedDay = -999;
        public string lastCourierSummary = string.Empty;

        public List<FactionIntelSnapshot> snapshots = new List<FactionIntelSnapshot>();
        public List<PendingIntelReport> pendingReports = new List<PendingIntelReport>();
        public List<SpyNetworkState> spyNetworks = new List<SpyNetworkState>();
        public List<KingdomCounterIntelState> counterIntel = new List<KingdomCounterIntelState>();
        public List<SiegeSabotageEntry> siegeSabotages = new List<SiegeSabotageEntry>();

        [NonSerialized] private Dictionary<int, FactionIntelSnapshot> _snapshotMap;

        public void RebuildCaches()
        {
            if (snapshots == null) snapshots = new List<FactionIntelSnapshot>();
            if (pendingReports == null) pendingReports = new List<PendingIntelReport>();
            if (spyNetworks == null) spyNetworks = new List<SpyNetworkState>();
            if (counterIntel == null) counterIntel = new List<KingdomCounterIntelState>();
            if (siegeSabotages == null) siegeSabotages = new List<SiegeSabotageEntry>();

            _snapshotMap = new Dictionary<int, FactionIntelSnapshot>(snapshots.Count + 8);
            for (int i = 0; i < snapshots.Count; i++)
            {
                FactionIntelSnapshot sn = snapshots[i];
                if (sn == null || sn.kingdomId <= 0) continue;
                sn.RebuildCaches();
                _snapshotMap[sn.kingdomId] = sn;
            }
        }

        public FactionIntelSnapshot GetSnapshot(int kingdomId)
        {
            if (kingdomId <= 0) return null;
            if (_snapshotMap == null) RebuildCaches();
            return _snapshotMap.TryGetValue(kingdomId, out FactionIntelSnapshot sn) ? sn : null;
        }

        public FactionIntelSnapshot GetOrCreateSnapshot(int kingdomId)
        {
            if (kingdomId <= 0) return null;
            if (_snapshotMap == null) RebuildCaches();
            if (_snapshotMap.TryGetValue(kingdomId, out FactionIntelSnapshot sn)) return sn;
            sn = new FactionIntelSnapshot { kingdomId = kingdomId };
            sn.RebuildCaches();
            snapshots.Add(sn);
            _snapshotMap[kingdomId] = sn;
            return sn;
        }
    }

    public struct KnownArmyIntel
    {
        public int lordId;
        public int kingdomId;
        public float worldX;
        public float worldY;
        public float estPower;
        public bool isLive;
        public bool isDecoy;
        public int ageDays;
    }
}
