using System;
using System.Collections.Generic;
using UnityEngine;
using Random = System.Random;

namespace WarGame.Campaign
{
    public static partial class CampaignIntelEngine
    {
        // =========================================================================
        // REPORT QUEUEING HOOKS (Caravans, Trade Pacts, Spy Networks, Allies)
        // =========================================================================

        public static void QueueFiefReport(
            CampaignState state,
            CongiaWorldBlueprint world,
            int observerKingdomId,
            FiefState fief,
            bool includeGarrison,
            bool includeStructures,
            string sourceLabel,
            int forcedDelayDays = -1)
        {
            if (state == null || world == null || fief == null || observerKingdomId <= 0) return;
            CongiaFiefDef fd = world.GetFief(fief.fiefId);
            float wx = fd != null ? fd.worldX : 0f;
            float wy = fd != null ? fd.worldY : 0f;
            int delay = forcedDelayDays >= 0 ? forcedDelayDays : ComputeCourierDelayDays(state, world, observerKingdomId, wx, wy);

            CampaignIntelState intel = GetIntelState(state);
            intel.pendingReports.Add(new PendingIntelReport
            {
                reportId = intel.nextReportId++,
                observerKingdomId = observerKingdomId,
                kind = IntelReportKind.FiefOwnership,
                createdDay = state.totalDays,
                arrivalDay = state.totalDays + delay,
                sourceLabel = sourceLabel ?? "Courier",
                fiefId = fief.fiefId,
                ownerKingdomId = fief.ownerKingdomId,
                ownerLordId = fief.ownerLordId,
                occupierKingdomId = fief.occupierKingdomId,
                occupierLordId = fief.occupierLordId,
                garrison = includeGarrison ? fief.garrisonStrength : -1,
                maxGarrison = includeGarrison ? fief.maxGarrison : -1,
                hasGarrisonIntel = includeGarrison,
                underSiege = fief.siege != null && fief.siege.active,
                structuresKnown = includeStructures
            });
        }

        public static void QueueArmySightingReport(
            CampaignState state,
            CongiaWorldBlueprint world,
            int observerKingdomId,
            LordState enemyLord,
            string sourceLabel,
            int forcedDelayDays = -1)
        {
            if (state == null || world == null || enemyLord?.army == null || observerKingdomId <= 0) return;
            int delay = forcedDelayDays >= 0
                ? forcedDelayDays
                : ComputeCourierDelayDays(state, world, observerKingdomId, enemyLord.army.worldX, enemyLord.army.worldY);

            int troops = enemyLord.army.GetActiveSquadCount() * 100 + (enemyLord.army.commanderHpRatio > 0.01f ? 40 : 0);
            CampaignIntelState intel = GetIntelState(state);
            intel.pendingReports.Add(new PendingIntelReport
            {
                reportId = intel.nextReportId++,
                observerKingdomId = observerKingdomId,
                kind = IntelReportKind.ArmySighting,
                createdDay = state.totalDays,
                arrivalDay = state.totalDays + delay,
                sourceLabel = sourceLabel ?? "Scout",
                armyLordId = enemyLord.id,
                armyKingdomId = enemyLord.kingdomId,
                armyLordName = enemyLord.name ?? $"Lord {enemyLord.id}",
                worldX = enemyLord.army.worldX,
                worldY = enemyLord.army.worldY,
                estPower = enemyLord.army.GetCombatPower(),
                estTroops = troops
            });
        }

        public static void QueueMarketReport(
            CampaignState state,
            CongiaWorldBlueprint world,
            int observerKingdomId,
            int marketId,
            string sourceLabel,
            int forcedDelayDays = -1)
        {
            if (state?.economy == null || world == null || observerKingdomId <= 0 || marketId <= 0) return;
            MarketState m = state.economy.GetMarket(marketId);
            if (m == null) return;
            CongiaFiefDef fd = world.GetFief(m.centerFiefId);
            float wx = fd != null ? fd.worldX : 0f;
            float wy = fd != null ? fd.worldY : 0f;
            int delay = forcedDelayDays >= 0 ? forcedDelayDays : ComputeCourierDelayDays(state, world, observerKingdomId, wx, wy);

            var goodsCopy = new List<PerceivedGoodPrice>(m.goods != null ? m.goods.Count : 0);
            if (m.goods != null)
            {
                for (int i = 0; i < m.goods.Count; i++)
                {
                    MarketGoodState g = m.goods[i];
                    if (g == null) continue;
                    goodsCopy.Add(new PerceivedGoodPrice
                    {
                        goodId = g.goodId,
                        price = g.price,
                        baseValue = g.baseValue,
                        stock = g.stock,
                        targetStock = g.targetStock,
                        dailySupply = g.dailySupply,
                        dailyDemand = g.dailyDemand
                    });
                }
            }

            CampaignIntelState intel = GetIntelState(state);
            intel.pendingReports.Add(new PendingIntelReport
            {
                reportId = intel.nextReportId++,
                observerKingdomId = observerKingdomId,
                kind = IntelReportKind.MarketSnapshot,
                createdDay = state.totalDays,
                arrivalDay = state.totalDays + delay,
                sourceLabel = sourceLabel ?? "Caravan",
                marketId = m.marketId,
                fiefId = m.centerFiefId,
                isBlockaded = m.isBlockaded,
                foodPriceIndex = m.foodPriceIndex,
                supplyPriceIndex = m.supplyPriceIndex,
                totalTurnoverMonthly = m.totalTurnoverMonthly,
                marketGoods = goodsCopy
            });
        }

        public static void QueueArmyOrderReveal(
            CampaignState state,
            CongiaWorldBlueprint world,
            int observerKingdomId,
            LordState targetArmyLord,
            int durationDays,
            string sourceLabel,
            int forcedDelayDays = 0)
        {
            if (state == null || world == null || targetArmyLord?.army == null || observerKingdomId <= 0) return;
            CampaignIntelState intel = GetIntelState(state);
            int delay = forcedDelayDays >= 0
                ? forcedDelayDays
                : ComputeCourierDelayDays(state, world, observerKingdomId, targetArmyLord.army.worldX, targetArmyLord.army.worldY);

            intel.pendingReports.Add(new PendingIntelReport
            {
                reportId = intel.nextReportId++,
                observerKingdomId = observerKingdomId,
                kind = IntelReportKind.ArmyOrders,
                createdDay = state.totalDays,
                arrivalDay = state.totalDays + delay,
                sourceLabel = sourceLabel ?? "Spy Network",
                armyLordId = targetArmyLord.id,
                armyKingdomId = targetArmyLord.kingdomId,
                armyLordName = targetArmyLord.name ?? $"Lord {targetArmyLord.id}",
                worldX = targetArmyLord.army.worldX,
                worldY = targetArmyLord.army.worldY,
                estPower = targetArmyLord.army.GetCombatPower(),
                destFiefId = targetArmyLord.army.targetFiefId,
                destWorldX = targetArmyLord.army.targetWorldX,
                destWorldY = targetArmyLord.army.targetWorldY,
                orderDurationDays = Math.Max(1, durationDays)
            });
            if (delay == 0) DeliverDueReports(state, intel);
        }

        public static void ReportCaravanIntel(CampaignState state, CongiaWorldBlueprint world, TradeCaravan caravan)
        {
            if (state == null || world == null || caravan == null || caravan.ownerKingdomId <= 0) return;
            LordState player = state.GetPlayerLord();
            // Queue rich market & fief intel for the caravan's kingdom (prioritize player kingdom to keep saves lean)
            if (player == null || caravan.ownerKingdomId != player.kingdomId) return;

            EnsureInitialized(state, world);
            if (caravan.destMarketId > 0)
                QueueMarketReport(state, world, caravan.ownerKingdomId, caravan.destMarketId, "Caravan");
            FiefState dest = state.GetFief(caravan.destFiefId);
            if (dest != null)
                QueueFiefReport(state, world, caravan.ownerKingdomId, dest, includeGarrison: false, includeStructures: true, "Caravan");

            // Report any enemy armies near the caravan's destination
            if (state.lords != null)
            {
                for (int i = 0; i < state.lords.Count; i++)
                {
                    LordState l = state.lords[i];
                    if (l == null || l.army == null || l.kingdomId == caravan.ownerKingdomId) continue;
                    if (Vector2.Distance(new Vector2(l.army.worldX, l.army.worldY), new Vector2(caravan.worldX, caravan.worldY)) <= 8.0f)
                        QueueArmySightingReport(state, world, caravan.ownerKingdomId, l, "Caravan");
                }
            }
        }

        public static void QueueTradePactMarketIntel(CampaignState state, CongiaWorldBlueprint world)
        {
            if (state?.economy == null || world == null) return;
            LordState player = state.GetPlayerLord();
            if (player == null || player.kingdomId <= 0) return;
            CampaignIntelState intel = GetIntelState(state);
            if (state.totalDays - intel.lastTradePactSyncDay < TradePactSyncIntervalDays) return;
            intel.lastTradePactSyncDay = state.totalDays;

            if (state.kingdoms == null) return;
            for (int i = 0; i < state.kingdoms.Count; i++)
            {
                KingdomState k = state.kingdoms[i];
                if (k == null || k.id == player.kingdomId) continue;
                if (!DiplomacyTradeSystem.HasActiveTradeAgreement(state, player.kingdomId, k.id)) continue;

                for (int m = 0; m < state.economy.markets.Count; m++)
                {
                    MarketState mk = state.economy.markets[m];
                    if (mk != null && mk.ownerKingdomId == k.id)
                        QueueMarketReport(state, world, player.kingdomId, mk.marketId, "Trade Pact");
                }
            }
        }

        public static void ApplyMarketSnapshotNow(CampaignState state, int viewerKingdomId, int marketId, string sourceLabel)
        {
            if (state?.economy == null) return;
            MarketState m = state.economy.GetMarket(marketId);
            if (m == null) return;
            FactionIntelSnapshot sn = GetIntelState(state).GetOrCreateSnapshot(viewerKingdomId);
            PerceivedMarketSnapshot ps = BuildMarketSnapshot(m, state.totalDays, sourceLabel);
            PerceivedMarketSnapshot existing = sn.GetOrCreateMarket(m.marketId, m.centerFiefId);
            CopyMarketSnapshot(ps, existing);
        }

        // =========================================================================
        // INTERNAL VISION, DELIVERY, & MAINTENANCE
        // =========================================================================

        private static void SeedInitialFiefKnowledge(CampaignState state, FactionIntelSnapshot sn, int kingdomId)
        {
            if (state.fiefs == null) return;
            for (int i = 0; i < state.fiefs.Count; i++)
            {
                FiefState f = state.fiefs[i];
                if (f == null) continue;
                bool friendly = f.ownerKingdomId == kingdomId || DiplomacyTradeSystem.AreVisionAllied(state, kingdomId, f.ownerKingdomId);
                PerceivedFiefIntel p = sn.GetOrCreateFief(f.fiefId);
                p.perceivedOwnerKingdomId = f.ownerKingdomId;
                p.perceivedOwnerLordId = f.ownerLordId;
                p.perceivedOccupierKingdomId = f.occupierKingdomId;
                p.perceivedOccupierLordId = f.occupierLordId;
                p.hasGarrisonIntel = friendly;
                p.perceivedGarrison = friendly ? f.garrisonStrength : -1;
                p.perceivedMaxGarrison = f.maxGarrison;
                p.perceivedUnderSiege = friendly && f.siege != null && f.siege.active;
                p.perceivedStructuresKnown = friendly;
                p.lastReportedDay = friendly ? state.totalDays : -1;
                p.sourceLabel = friendly ? "Live" : "Initial Map";
            }
        }

        private static void SeedInitialMarketKnowledge(CampaignState state, CongiaWorldBlueprint world, FactionIntelSnapshot sn, int kingdomId)
        {
            if (state.economy?.markets == null) return;
            LordState player = state.GetPlayerLord();
            bool isPlayerKingdom = player != null && player.kingdomId == kingdomId;
            if (!isPlayerKingdom) return; // AI kingdoms skip per-good market copies

            for (int i = 0; i < state.economy.markets.Count; i++)
            {
                MarketState m = state.economy.markets[i];
                if (m == null) continue;
                bool friendly = m.ownerKingdomId == kingdomId || DiplomacyTradeSystem.AreVisionAllied(state, kingdomId, m.ownerKingdomId);
                PerceivedMarketSnapshot ps = sn.GetOrCreateMarket(m.marketId, m.centerFiefId);
                CopyMarketSnapshot(BuildMarketSnapshot(m, state.totalDays, friendly ? "Live" : "Initial Ledger"), ps);
            }
        }

        public static void RefreshAllLiveVision(CampaignState state, CongiaWorldBlueprint world, bool emitDepartureGhosts)
        {
            if (state?.kingdoms == null || world == null) return;
            CampaignIntelState intel = GetIntelState(state);
            LordState player = state.GetPlayerLord();
            int playerKId = player != null ? player.kingdomId : -1;

            for (int kIdx = 0; kIdx < state.kingdoms.Count; kIdx++)
            {
                KingdomState k = state.kingdoms[kIdx];
                if (k == null || k.id <= 0) continue;
                FactionIntelSnapshot sn = intel.GetOrCreateSnapshot(k.id);

                var prevLiveEnemies = new HashSet<int>(sn.liveEnemyLordIds);
                sn.liveFiefIds.Clear();
                sn.liveEnemyLordIds.Clear();
                var liveFiefSet = new HashSet<int>();
                var liveEnemySet = new HashSet<int>();

                // Gather vision emitters (own + allied fiefs and armies)
                var fiefEmitters = new List<Vector2>(32);
                if (state.fiefs != null)
                {
                    for (int i = 0; i < state.fiefs.Count; i++)
                    {
                        FiefState f = state.fiefs[i];
                        if (f == null) continue;
                        if (f.EffectiveControllerKingdomId == k.id ||
                            DiplomacyTradeSystem.AreVisionAllied(state, k.id, f.EffectiveControllerKingdomId))
                        {
                            liveFiefSet.Add(f.fiefId);
                            CongiaFiefDef fd = world.GetFief(f.fiefId);
                            if (fd != null) fiefEmitters.Add(new Vector2(fd.worldX, fd.worldY));
                        }
                    }
                }

                var armyEmitters = new List<Vector3>(16); // x, y, radiusSq
                if (state.lords != null)
                {
                    for (int i = 0; i < state.lords.Count; i++)
                    {
                        LordState l = state.lords[i];
                        if (l == null || l.army == null) continue;
                        if (l.kingdomId == k.id || DiplomacyTradeSystem.AreVisionAllied(state, k.id, l.kingdomId))
                        {
                            float r = ComputeArmySightRadius(l.army);
                            armyEmitters.Add(new Vector3(l.army.worldX, l.army.worldY, r * r));
                        }
                    }
                }

                float fiefRadSq = LiveFiefVisionRadius * LiveFiefVisionRadius;

                // Evaluate fief visibility
                if (state.fiefs != null)
                {
                    for (int i = 0; i < state.fiefs.Count; i++)
                    {
                        FiefState f = state.fiefs[i];
                        if (f == null) continue;
                        if (!liveFiefSet.Contains(f.fiefId))
                        {
                            CongiaFiefDef fd = world.GetFief(f.fiefId);
                            if (fd != null && IsPointSeen(fd.worldX, fd.worldY, fiefEmitters, fiefRadSq, armyEmitters))
                                liveFiefSet.Add(f.fiefId);
                        }

                        if (liveFiefSet.Contains(f.fiefId))
                        {
                            PerceivedFiefIntel p = sn.GetOrCreateFief(f.fiefId);
                            p.perceivedOwnerKingdomId = f.ownerKingdomId;
                            p.perceivedOwnerLordId = f.ownerLordId;
                            p.perceivedOccupierKingdomId = f.occupierKingdomId;
                            p.perceivedOccupierLordId = f.occupierLordId;
                            p.perceivedGarrison = f.garrisonStrength;
                            p.perceivedMaxGarrison = f.maxGarrison;
                            p.hasGarrisonIntel = true;
                            p.perceivedUnderSiege = f.siege != null && f.siege.active;
                            p.perceivedStructuresKnown = true;
                            p.lastReportedDay = state.totalDays;
                            p.sourceLabel = "Live";
                        }
                    }
                }

                // Refresh live markets for player kingdom
                if (k.id == playerKId && state.economy?.markets != null)
                {
                    for (int i = 0; i < state.economy.markets.Count; i++)
                    {
                        MarketState m = state.economy.markets[i];
                        if (m != null && liveFiefSet.Contains(m.centerFiefId))
                            CopyMarketSnapshot(BuildMarketSnapshot(m, state.totalDays, "Live"), sn.GetOrCreateMarket(m.marketId, m.centerFiefId));
                    }
                }

                // Evaluate enemy army visibility
                if (state.lords != null)
                {
                    for (int i = 0; i < state.lords.Count; i++)
                    {
                        LordState other = state.lords[i];
                        if (other == null || other.army == null) continue;
                        if (other.kingdomId == k.id || DiplomacyTradeSystem.AreVisionAllied(state, k.id, other.kingdomId))
                            continue;
                        if (IsPointSeen(other.army.worldX, other.army.worldY, fiefEmitters, fiefRadSq, armyEmitters))
                        {
                            liveEnemySet.Add(other.id);
                            RemoveGhostMarker(sn, other.id);
                        }
                    }
                }

                // Spawn Ghost Markers for armies that just exited live vision
                if (emitDepartureGhosts && state.lords != null)
                {
                    foreach (int lordId in prevLiveEnemies)
                    {
                        if (liveEnemySet.Contains(lordId)) continue;
                        LordState departed = state.GetLord(lordId);
                        if (departed?.army == null || departed.army.GetActiveSquadCount() <= 0) continue;
                        int troops = departed.army.GetActiveSquadCount() * 100 + (departed.army.commanderHpRatio > 0.01f ? 40 : 0);
                        UpsertGhostMarker(sn, departed.id, departed.kingdomId, departed.name,
                            departed.army.worldX, departed.army.worldY, state.totalDays,
                            departed.army.GetCombatPower(), troops, "Last Seen");
                    }
                }

                sn.liveFiefIds.AddRange(liveFiefSet);
                sn.liveEnemyLordIds.AddRange(liveEnemySet);
                sn.SyncLiveSets();
            }
        }

        private static bool IsPointSeen(float px, float py, List<Vector2> fiefEmitters, float fiefRadSq, List<Vector3> armyEmitters)
        {
            for (int i = 0; i < fiefEmitters.Count; i++)
            {
                float dx = px - fiefEmitters[i].x;
                float dy = py - fiefEmitters[i].y;
                if (dx * dx + dy * dy <= fiefRadSq) return true;
            }
            for (int i = 0; i < armyEmitters.Count; i++)
            {
                float dx = px - armyEmitters[i].x;
                float dy = py - armyEmitters[i].y;
                if (dx * dx + dy * dy <= armyEmitters[i].z) return true;
            }
            return false;
        }

        private static void DeliverDueReports(CampaignState state, CampaignIntelState intel)
        {
            if (intel.pendingReports == null || intel.pendingReports.Count == 0) return;
            for (int i = intel.pendingReports.Count - 1; i >= 0; i--)
            {
                PendingIntelReport r = intel.pendingReports[i];
                if (r == null) { intel.pendingReports.RemoveAt(i); continue; }
                if (r.arrivalDay > state.totalDays) continue;

                FactionIntelSnapshot sn = intel.GetOrCreateSnapshot(r.observerKingdomId);
                switch (r.kind)
                {
                    case IntelReportKind.FiefOwnership:
                        PerceivedFiefIntel pf = sn.GetOrCreateFief(r.fiefId);
                        pf.perceivedOwnerKingdomId = r.ownerKingdomId;
                        pf.perceivedOwnerLordId = r.ownerLordId;
                        pf.perceivedOccupierKingdomId = r.occupierKingdomId;
                        pf.perceivedOccupierLordId = r.occupierLordId;
                        if (r.hasGarrisonIntel)
                        {
                            pf.hasGarrisonIntel = true;
                            pf.perceivedGarrison = r.garrison;
                            pf.perceivedMaxGarrison = r.maxGarrison;
                        }
                        pf.perceivedUnderSiege = r.underSiege;
                        if (r.structuresKnown) pf.perceivedStructuresKnown = true;
                        pf.lastReportedDay = r.createdDay;
                        pf.sourceLabel = r.sourceLabel;
                        break;

                    case IntelReportKind.ArmySighting:
                        if (!sn.IsEnemyLordLive(r.armyLordId))
                        {
                            UpsertGhostMarker(sn, r.armyLordId, r.armyKingdomId, r.armyLordName,
                                r.worldX, r.worldY, r.createdDay, r.estPower, r.estTroops, r.sourceLabel);
                        }
                        break;

                    case IntelReportKind.MarketSnapshot:
                        PerceivedMarketSnapshot ms = sn.GetOrCreateMarket(r.marketId, r.fiefId);
                        ms.lastReportedDay = r.createdDay;
                        ms.isBlockaded = r.isBlockaded;
                        ms.foodPriceIndex = r.foodPriceIndex;
                        ms.supplyPriceIndex = r.supplyPriceIndex;
                        ms.totalTurnoverMonthly = r.totalTurnoverMonthly;
                        ms.sourceLabel = r.sourceLabel;
                        ms.goods = r.marketGoods != null ? new List<PerceivedGoodPrice>(r.marketGoods) : new List<PerceivedGoodPrice>();
                        break;

                    case IntelReportKind.ArmyOrders:
                        UpsertOrderReveal(sn, r.armyLordId, r.armyKingdomId, r.destFiefId, r.destWorldX, r.destWorldY,
                            state.totalDays, state.totalDays + Math.Max(1, r.orderDurationDays));
                        break;
                }

                intel.lastCourierArrivedDay = state.totalDays;
                intel.lastCourierSummary = $"{r.sourceLabel}: {r.kind}";
                intel.pendingReports.RemoveAt(i);
            }
        }

        private static void PruneExpiredEntries(CampaignState state, CampaignIntelState intel)
        {
            for (int i = 0; i < intel.snapshots.Count; i++)
            {
                FactionIntelSnapshot sn = intel.snapshots[i];
                if (sn == null) continue;
                sn.ghostMarkers.RemoveAll(g => g == null || (state.totalDays - g.lastSeenDay) > GhostMarkerMaxAgeDays);
                sn.revealedOrders.RemoveAll(r => r == null || r.expiresOnDay < state.totalDays);
                sn.decoys.RemoveAll(d => d == null || d.expiresOnDay < state.totalDays);
            }
            intel.siegeSabotages.RemoveAll(s => s == null || s.expiresOnDay < state.totalDays);
        }

        private static void UpsertGhostMarker(
            FactionIntelSnapshot sn, int lordId, int kingdomId, string lordName,
            float wx, float wy, int day, float estPower, int estTroops, string source)
        {
            for (int i = 0; i < sn.ghostMarkers.Count; i++)
            {
                ArmyGhostMarker gm = sn.ghostMarkers[i];
                if (gm != null && gm.lordId == lordId)
                {
                    if (day < gm.lastSeenDay) return;
                    gm.kingdomId = kingdomId;
                    gm.lordName = lordName ?? gm.lordName;
                    gm.worldX = wx;
                    gm.worldY = wy;
                    gm.lastSeenDay = day;
                    gm.estPower = estPower;
                    gm.estTroops = estTroops;
                    gm.sourceLabel = source ?? gm.sourceLabel;
                    return;
                }
            }
            sn.ghostMarkers.Add(new ArmyGhostMarker
            {
                lordId = lordId,
                kingdomId = kingdomId,
                lordName = lordName ?? $"Lord {lordId}",
                worldX = wx,
                worldY = wy,
                lastSeenDay = day,
                estPower = estPower,
                estTroops = estTroops,
                sourceLabel = source ?? "Scout"
            });
        }

        private static void RemoveGhostMarker(FactionIntelSnapshot sn, int lordId)
        {
            sn.ghostMarkers.RemoveAll(g => g != null && g.lordId == lordId);
        }

        private static void UpsertOrderReveal(
            FactionIntelSnapshot sn, int lordId, int kingdomId, int destFiefId,
            float destX, float destY, int revealedDay, int expiresDay)
        {
            for (int i = 0; i < sn.revealedOrders.Count; i++)
            {
                ArmyOrderReveal r = sn.revealedOrders[i];
                if (r != null && r.targetLordId == lordId)
                {
                    r.targetKingdomId = kingdomId;
                    r.destFiefId = destFiefId;
                    r.destWorldX = destX;
                    r.destWorldY = destY;
                    r.revealedOnDay = revealedDay;
                    r.expiresOnDay = expiresDay;
                    return;
                }
            }
            sn.revealedOrders.Add(new ArmyOrderReveal
            {
                targetLordId = lordId,
                targetKingdomId = kingdomId,
                destFiefId = destFiefId,
                destWorldX = destX,
                destWorldY = destY,
                revealedOnDay = revealedDay,
                expiresOnDay = expiresDay
            });
        }

        private static Vector2 GetObserverReferencePos(CampaignState state, CongiaWorldBlueprint world, int observerKingdomId, float fallbackX, float fallbackY)
        {
            LordState player = state.GetPlayerLord();
            if (player != null && player.kingdomId == observerKingdomId && player.army != null)
                return new Vector2(player.army.worldX, player.army.worldY);

            KingdomState k = state.GetKingdom(observerKingdomId);
            if (k != null && k.capitalFiefId > 0)
            {
                CongiaFiefDef cap = world.GetFief(k.capitalFiefId);
                if (cap != null) return new Vector2(cap.worldX, cap.worldY);
            }
            return new Vector2(fallbackX, fallbackY);
        }

        private static PerceivedMarketSnapshot BuildMarketSnapshot(MarketState m, int day, string source)
        {
            var snap = new PerceivedMarketSnapshot
            {
                marketId = m.marketId,
                centerFiefId = m.centerFiefId,
                lastReportedDay = day,
                isBlockaded = m.isBlockaded,
                foodPriceIndex = m.foodPriceIndex,
                supplyPriceIndex = m.supplyPriceIndex,
                totalTurnoverMonthly = m.totalTurnoverMonthly,
                sourceLabel = source ?? "Live",
                goods = new List<PerceivedGoodPrice>(m.goods != null ? m.goods.Count : 0)
            };
            if (m.goods != null)
            {
                for (int i = 0; i < m.goods.Count; i++)
                {
                    MarketGoodState g = m.goods[i];
                    if (g == null) continue;
                    snap.goods.Add(new PerceivedGoodPrice
                    {
                        goodId = g.goodId,
                        price = g.price,
                        baseValue = g.baseValue,
                        stock = g.stock,
                        targetStock = g.targetStock,
                        dailySupply = g.dailySupply,
                        dailyDemand = g.dailyDemand
                    });
                }
            }
            return snap;
        }

        private static void CopyMarketSnapshot(PerceivedMarketSnapshot src, PerceivedMarketSnapshot dst)
        {
            dst.centerFiefId = src.centerFiefId;
            dst.lastReportedDay = src.lastReportedDay;
            dst.isBlockaded = src.isBlockaded;
            dst.foodPriceIndex = src.foodPriceIndex;
            dst.supplyPriceIndex = src.supplyPriceIndex;
            dst.totalTurnoverMonthly = src.totalTurnoverMonthly;
            dst.sourceLabel = src.sourceLabel;
            dst.goods = src.goods != null ? new List<PerceivedGoodPrice>(src.goods) : new List<PerceivedGoodPrice>();
        }
    }
}
