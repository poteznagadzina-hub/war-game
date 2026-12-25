using System;
using System.Collections.Generic;
using UnityEngine;
using Random = System.Random;

namespace WarGame.Campaign
{
    /// <summary>
    /// Core Campaign Fog of War engine:
    /// - Hard Shroud &amp; per-faction perceived fief ownership snapshots
    /// - Immediate live vision (own/allied fiefs + cavalry/outrider-scaled army sight radius)
    /// - Distance-delayed courier report queue (1-5 campaign days)
    /// - Ghost markers decaying after 14 days
    /// - Stale per-market price snapshots refreshed by caravans, trade pacts, and spy networks
    /// - Symmetric AI fog queries and decoy/false-intel injection hooks
    /// </summary>
    public static partial class CampaignIntelEngine
    {
        public const float LiveFiefVisionRadius = 6.5f;
        public const float BaseArmyVisionRadius = 8.0f;
        public const float MaxCavalryVisionBonus = 0.65f;
        public const int GhostMarkerMaxAgeDays = 14;
        public const int AiFreshGhostMaxAgeDays = 6;
        public const int TradePactSyncIntervalDays = 3;
        public const float DistancePerExtraCourierDay = 35.0f;
        public const int MinCourierDelayDays = 1;
        public const int MaxCourierDelayDays = 5;

        public static CampaignIntelState GetIntelState(CampaignState state)
        {
            if (state == null) return null;
            if (state.dynasty == null) state.dynasty = new DynastyState();
            if (state.dynasty.intel == null) state.dynasty.intel = new CampaignIntelState();
            return state.dynasty.intel;
        }

        public static void EnsureInitialized(CampaignState state, CongiaWorldBlueprint world)
        {
            if (state == null) return;
            CampaignIntelState intel = GetIntelState(state);
            if (intel.initialized && intel.snapshots != null && intel.snapshots.Count > 0)
            {
                intel.RebuildCaches();
                return;
            }

            intel.initialized = true;
            intel.RebuildCaches();

            if (state.kingdoms != null)
            {
                for (int i = 0; i < state.kingdoms.Count; i++)
                {
                    KingdomState k = state.kingdoms[i];
                    if (k == null || k.id <= 0) continue;
                    FactionIntelSnapshot sn = intel.GetOrCreateSnapshot(k.id);
                    SeedInitialFiefKnowledge(state, sn, k.id);
                    SeedInitialMarketKnowledge(state, world, sn, k.id);
                }
            }

            RefreshAllLiveVision(state, world, emitDepartureGhosts: false);
            intel.revision++;
        }

        public static void DailyTick(CampaignState state, CongiaWorldBlueprint world, Random rng)
        {
            if (state == null || world == null) return;
            CampaignFeatureFlags flags = CampaignFeatureFlagsRegistry.Get(state);
            if (!flags.enableFogOfWar && !flags.enableSpyNetworks)
                return;

            EnsureInitialized(state, world);
            CampaignIntelState intel = GetIntelState(state);

            // 1. Spy networks growth, tier reports, and counter-intel discovery rolls
            if (flags.enableSpyNetworks)
                SpyNetworkEngine.DailyTick(state, world, rng);

            if (!flags.enableFogOfWar)
                return;

            // 2. Deliver due courier reports (1-5 day distance-delayed queue)
            DeliverDueReports(state, intel);

            // 3. Refresh live vision for all kingdoms & drop Ghost Markers when enemies leave vision
            RefreshAllLiveVision(state, world, emitDepartureGhosts: true);

            // 4. Prune expired Ghost Markers, revealed orders, decoys, and siege sabotages
            PruneExpiredEntries(state, intel);

            intel.revision++;
        }

        public static float ComputeArmySightRadius(CampaignArmyState army)
        {
            if (army == null) return BaseArmyVisionRadius;
            float cavRatio = CampaignArmySystem.GetArmyCavalryRatio(army);
            return BaseArmyVisionRadius * (1f + cavRatio * MaxCavalryVisionBonus);
        }

        public static int ComputeCourierDelayDays(CampaignState state, CongiaWorldBlueprint world, int observerKingdomId, float worldX, float worldY)
        {
            Vector2 refPos = GetObserverReferencePos(state, world, observerKingdomId, worldX, worldY);
            float dist = Vector2.Distance(new Vector2(worldX, worldY), refPos);
            int delay = 1 + (int)Math.Round(dist / DistancePerExtraCourierDay);
            return Math.Max(MinCourierDelayDays, Math.Min(MaxCourierDelayDays, delay));
        }

        public static IntelVisibility GetFiefVisibility(CampaignState state, int viewerKingdomId, int fiefId)
        {
            if (state == null || viewerKingdomId <= 0 || fiefId <= 0) return IntelVisibility.Live;
            if (!CampaignFeatureFlagsRegistry.Get(state).enableFogOfWar) return IntelVisibility.Live;
            CampaignIntelState intel = GetIntelState(state);
            if (intel == null || !intel.initialized) return IntelVisibility.Live;

            FactionIntelSnapshot sn = intel.GetSnapshot(viewerKingdomId);
            if (sn == null) return IntelVisibility.HardShroud;

            if (sn.IsFiefLive(fiefId)) return IntelVisibility.Live;

            PerceivedFiefIntel pf = sn.GetFief(fiefId);
            if (sn.IsFiefSpyRevealed(fiefId)) return IntelVisibility.Stale;
            if (pf != null && pf.lastReportedDay >= 0 && pf.sourceLabel != "Initial Map")
                return IntelVisibility.Stale;
            return IntelVisibility.HardShroud;
        }

        public static bool IsEnemyArmyVisible(CampaignState state, int viewerKingdomId, int enemyLordId)
        {
            if (state == null || viewerKingdomId <= 0 || enemyLordId <= 0) return true;
            if (!CampaignFeatureFlagsRegistry.Get(state).enableFogOfWar) return true;
            LordState enemy = state.GetLord(enemyLordId);
            if (enemy == null) return false;
            if (enemy.kingdomId == viewerKingdomId) return true;
            if (DiplomacyTradeSystem.AreVisionAllied(state, viewerKingdomId, enemy.kingdomId)) return true;

            CampaignIntelState intel = GetIntelState(state);
            if (intel == null || !intel.initialized) return true;
            FactionIntelSnapshot sn = intel.GetSnapshot(viewerKingdomId);
            if (sn == null) return false;
            return sn.IsEnemyLordLive(enemyLordId) || sn.IsLordSpyRevealed(enemyLordId);
        }

        public static PerceivedFiefIntel GetPerceivedFief(CampaignState state, int viewerKingdomId, int fiefId)
        {
            if (state == null || fiefId <= 0) return null;
            CampaignIntelState intel = GetIntelState(state);
            FactionIntelSnapshot sn = intel != null ? intel.GetSnapshot(viewerKingdomId) : null;
            PerceivedFiefIntel p = sn?.GetFief(fiefId);
            if (p != null) return p;

            FiefState actual = state.GetFief(fiefId);
            if (actual == null) return null;
            return new PerceivedFiefIntel
            {
                fiefId = actual.fiefId,
                perceivedOwnerKingdomId = actual.ownerKingdomId,
                perceivedOwnerLordId = actual.ownerLordId,
                perceivedOccupierKingdomId = actual.occupierKingdomId,
                perceivedOccupierLordId = actual.occupierLordId,
                perceivedGarrison = -1,
                perceivedMaxGarrison = actual.maxGarrison,
                hasGarrisonIntel = false,
                perceivedUnderSiege = false,
                perceivedStructuresKnown = false,
                lastReportedDay = -999,
                sourceLabel = "Unscouted"
            };
        }

        public static int GetFiefIntelAgeDays(CampaignState state, int viewerKingdomId, int fiefId)
        {
            if (state == null) return 0;
            if (GetFiefVisibility(state, viewerKingdomId, fiefId) == IntelVisibility.Live) return 0;
            PerceivedFiefIntel p = GetPerceivedFief(state, viewerKingdomId, fiefId);
            if (p == null || p.lastReportedDay < 0) return -1;
            return Math.Max(0, state.totalDays - p.lastReportedDay);
        }

        public static PerceivedMarketSnapshot GetPerceivedMarket(CampaignState state, CongiaWorldBlueprint world, int viewerKingdomId, int marketId)
        {
            if (state?.economy == null || marketId <= 0) return null;
            CampaignIntelState intel = GetIntelState(state);
            FactionIntelSnapshot sn = intel != null ? intel.GetSnapshot(viewerKingdomId) : null;
            PerceivedMarketSnapshot snap = sn?.GetMarket(marketId);
            if (snap != null) return snap;

            MarketState m = state.economy.GetMarket(marketId);
            if (m == null) return null;
            // Only fall back to live data for own/allied markets or before intel init
            if (!intel.initialized || m.ownerKingdomId == viewerKingdomId ||
                DiplomacyTradeSystem.AreVisionAllied(state, viewerKingdomId, m.ownerKingdomId))
            {
                return BuildMarketSnapshot(m, state.totalDays, "Live");
            }
            return null;
        }

        public static int GetMarketAgeDays(CampaignState state, int viewerKingdomId, int marketId)
        {
            if (state?.economy == null || marketId <= 0) return -1;
            CampaignIntelState intel = GetIntelState(state);
            if (intel == null || !intel.initialized) return 0;
            MarketState m = state.economy.GetMarket(marketId);
            if (m != null && (m.ownerKingdomId == viewerKingdomId ||
                DiplomacyTradeSystem.AreVisionAllied(state, viewerKingdomId, m.ownerKingdomId)))
                return 0;
            FactionIntelSnapshot sn = intel.GetSnapshot(viewerKingdomId);
            if (m != null && sn != null && sn.IsFiefLive(m.centerFiefId)) return 0;
            PerceivedMarketSnapshot snap = sn?.GetMarket(marketId);
            if (snap == null || snap.lastReportedDay < 0) return -1;
            return Math.Max(0, state.totalDays - snap.lastReportedDay);
        }

        public static List<ArmyGhostMarker> GetGhostMarkers(CampaignState state, int viewerKingdomId)
        {
            CampaignIntelState intel = GetIntelState(state);
            FactionIntelSnapshot sn = intel?.GetSnapshot(viewerKingdomId);
            return sn != null ? sn.ghostMarkers : new List<ArmyGhostMarker>();
        }

        public static ArmyOrderReveal GetRevealedOrder(CampaignState state, int viewerKingdomId, int targetLordId)
        {
            if (state == null) return null;
            FactionIntelSnapshot sn = GetIntelState(state)?.GetSnapshot(viewerKingdomId);
            if (sn?.revealedOrders == null) return null;
            for (int i = 0; i < sn.revealedOrders.Count; i++)
            {
                ArmyOrderReveal r = sn.revealedOrders[i];
                if (r != null && r.targetLordId == targetLordId && r.expiresOnDay >= state.totalDays)
                    return r;
            }
            return null;
        }

        public static float GetSiegeSabotageMultiplier(CampaignState state, int fiefId)
        {
            CampaignIntelState intel = GetIntelState(state);
            if (intel?.siegeSabotages == null || state == null) return 1f;
            float best = 1f;
            for (int i = 0; i < intel.siegeSabotages.Count; i++)
            {
                SiegeSabotageEntry e = intel.siegeSabotages[i];
                if (e != null && e.fiefId == fiefId && e.expiresOnDay >= state.totalDays)
                    best = Math.Max(best, e.dailyMultiplier);
            }
            return best;
        }

        public static int GetPendingReportCount(CampaignState state, int viewerKingdomId)
        {
            CampaignIntelState intel = GetIntelState(state);
            if (intel?.pendingReports == null) return 0;
            int count = 0;
            for (int i = 0; i < intel.pendingReports.Count; i++)
            {
                if (intel.pendingReports[i] != null && intel.pendingReports[i].observerKingdomId == viewerKingdomId)
                    count++;
            }
            return count;
        }

        public static List<KnownArmyIntel> GetAiKnownEnemyArmies(CampaignState state, LordState aiLord)
        {
            var results = new List<KnownArmyIntel>();
            if (state == null || aiLord == null || state.lords == null) return results;

            CampaignIntelState intel = GetIntelState(state);
            FactionIntelSnapshot sn = intel != null && intel.initialized ? intel.GetSnapshot(aiLord.kingdomId) : null;
            if (sn == null)
            {
                // Fallback when intel hasn't been initialized yet
                for (int i = 0; i < state.lords.Count; i++)
                {
                    LordState other = state.lords[i];
                    if (other == null || other.id == aiLord.id || other.army == null || other.army.isAtSea) continue;
                    if (!DiplomacyTradeSystem.AreAtWar(state, aiLord.kingdomId, other.kingdomId)) continue;
                    results.Add(new KnownArmyIntel
                    {
                        lordId = other.id,
                        kingdomId = other.kingdomId,
                        worldX = other.army.worldX,
                        worldY = other.army.worldY,
                        estPower = other.army.GetCombatPower(),
                        isLive = true
                    });
                }
                return results;
            }

            // 1. Live or spy-revealed enemy armies
            for (int i = 0; i < state.lords.Count; i++)
            {
                LordState other = state.lords[i];
                if (other == null || other.id == aiLord.id || other.army == null || other.army.isAtSea) continue;
                if (!DiplomacyTradeSystem.AreAtWar(state, aiLord.kingdomId, other.kingdomId)) continue;
                if (other.army.GetActiveSquadCount() <= 0 || other.army.rebuildDaysRemaining > 0f) continue;

                bool live = sn.IsEnemyLordLive(other.id);
                bool spy = sn.IsLordSpyRevealed(other.id);
                if (!live && !spy) continue;

                results.Add(new KnownArmyIntel
                {
                    lordId = other.id,
                    kingdomId = other.kingdomId,
                    worldX = other.army.worldX,
                    worldY = other.army.worldY,
                    estPower = other.army.GetCombatPower(),
                    isLive = live,
                    ageDays = 0
                });
            }

            // 2. Fresh ghost markers (<= 6d)
            for (int i = 0; i < sn.ghostMarkers.Count; i++)
            {
                ArmyGhostMarker gm = sn.ghostMarkers[i];
                if (gm == null || !DiplomacyTradeSystem.AreAtWar(state, aiLord.kingdomId, gm.kingdomId)) continue;
                int age = state.totalDays - gm.lastSeenDay;
                if (age > AiFreshGhostMaxAgeDays) continue;
                if (sn.IsEnemyLordLive(gm.lordId) || sn.IsLordSpyRevealed(gm.lordId)) continue;
                results.Add(new KnownArmyIntel
                {
                    lordId = gm.lordId,
                    kingdomId = gm.kingdomId,
                    worldX = gm.worldX,
                    worldY = gm.worldY,
                    estPower = gm.estPower,
                    isLive = false,
                    ageDays = Math.Max(0, age)
                });
            }

            // 3. Active false-intel decoys planted against this kingdom
            for (int i = 0; i < sn.decoys.Count; i++)
            {
                DecoyArmyIntel dc = sn.decoys[i];
                if (dc == null || dc.expiresOnDay < state.totalDays) continue;
                results.Add(new KnownArmyIntel
                {
                    lordId = -1000 - dc.decoyId,
                    kingdomId = dc.sourceKingdomId,
                    worldX = dc.worldX,
                    worldY = dc.worldY,
                    estPower = dc.fakePower,
                    isLive = false,
                    isDecoy = true,
                    ageDays = 0
                });
            }

            return results;
        }

    }
}
