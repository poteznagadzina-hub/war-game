using System;
using System.Collections.Generic;
using UnityEngine;
using Random = System.Random;

namespace WarGame.Campaign
{
    /// <summary>
    /// Kingdom-level Spy Networks &amp; Counter-Intelligence engine:
    /// - Capacity &amp; daily strength growth scaled by House Council Spymaster / Cunning (intriguePts)
    /// - Strength (0-100) Tier unlocks: 25+ border, 55+ inland/capital/markets, 80+ army movements
    /// - Passive / Vigilant / Purge Counter-Intel postures with discovery &amp; diplomatic fallout
    /// - 4 Active Ops spending Strength: Reveal Army Orders, Bribe Siege Gates, Boost Intrigue Plot, Feed False Intel
    /// </summary>
    public static class SpyNetworkEngine
    {
        public const float BorderTierStrength = 25f;
        public const float InlandTierStrength = 55f;
        public const float MovementTierStrength = 80f;

        public const float DeployGoldCost = 60f;
        public const float RevealOrdersCost = 20f;
        public const float BribeGatesCost = 30f;
        public const float BoostPlotCost = 25f;
        public const float FeedFalseIntelCost = 30f;
        public const float FeedFalseIntelMinStrength = 55f;

        public const int RevealOrdersDurationDays = 7;
        public const int DecoyDurationDays = 8;
        public const int SiegeSabotageDurationDays = 10;
        public const int SpyReportIntervalDays = 2;

        public static int GetMaxNetworksForLord(CampaignState state, int lordId)
        {
            float intriguePts = HouseCouncilAndManorEngine.ComputeCouncilBonuses(state, lordId).intriguePts;
            return Math.Max(2, Math.Min(8, 2 + (int)Math.Floor(intriguePts / 6f)));
        }

        public static int CountActiveNetworks(CampaignState state, int ownerKingdomId)
        {
            CampaignIntelState intel = CampaignIntelEngine.GetIntelState(state);
            if (intel?.spyNetworks == null) return 0;
            int count = 0;
            for (int i = 0; i < intel.spyNetworks.Count; i++)
            {
                SpyNetworkState n = intel.spyNetworks[i];
                if (n != null && n.isActive && n.ownerKingdomId == ownerKingdomId) count++;
            }
            return count;
        }

        public static SpyNetworkState GetNetwork(CampaignState state, int ownerKingdomId, int targetKingdomId)
        {
            CampaignIntelState intel = CampaignIntelEngine.GetIntelState(state);
            if (intel?.spyNetworks == null) return null;
            for (int i = 0; i < intel.spyNetworks.Count; i++)
            {
                SpyNetworkState n = intel.spyNetworks[i];
                if (n != null && n.ownerKingdomId == ownerKingdomId && n.targetKingdomId == targetKingdomId)
                    return n;
            }
            return null;
        }

        public static CounterIntelPosture GetCounterIntelPosture(CampaignState state, int kingdomId)
        {
            CampaignIntelState intel = CampaignIntelEngine.GetIntelState(state);
            if (intel?.counterIntel == null) return CounterIntelPosture.Passive;
            for (int i = 0; i < intel.counterIntel.Count; i++)
            {
                if (intel.counterIntel[i] != null && intel.counterIntel[i].kingdomId == kingdomId)
                    return intel.counterIntel[i].posture;
            }
            return CounterIntelPosture.Passive;
        }

        public static void SetCounterIntelPosture(CampaignState state, int kingdomId, CounterIntelPosture posture)
        {
            if (state == null || kingdomId <= 0) return;
            CampaignIntelState intel = CampaignIntelEngine.GetIntelState(state);
            for (int i = 0; i < intel.counterIntel.Count; i++)
            {
                if (intel.counterIntel[i] != null && intel.counterIntel[i].kingdomId == kingdomId)
                {
                    intel.counterIntel[i].posture = posture;
                    return;
                }
            }
            intel.counterIntel.Add(new KingdomCounterIntelState { kingdomId = kingdomId, posture = posture });
        }

        public static float ComputeDailyGrowth(CampaignState state, int ownerKingdomId, int targetKingdomId)
        {
            int actorLordId = GetRulerOrPlayerLordId(state, ownerKingdomId);
            HouseCouncilBonuses bonuses = HouseCouncilAndManorEngine.ComputeCouncilBonuses(state, actorLordId);
            DynastyCharacter head = state?.dynasty?.GetHouseHead(actorLordId);
            float rulerIntrigue = head != null ? head.intrigue : 4f;
            CounterIntelPosture posture = GetCounterIntelPosture(state, targetKingdomId);
            float drag = posture == CounterIntelPosture.Purge ? 1.55f : (posture == CounterIntelPosture.Vigilant ? 0.95f : 0.45f);
            float raw = 1.8f + bonuses.intriguePts * 0.18f + rulerIntrigue * 0.08f - drag;
            return Math.Max(0.25f, raw);
        }

        public static float GetCounterIntelDiscoveryChance(CampaignState state, SpyNetworkState net)
        {
            if (state == null || net == null || !net.isActive) return 0f;
            CounterIntelPosture posture = GetCounterIntelPosture(state, net.targetKingdomId);
            float baseChance = posture == CounterIntelPosture.Purge ? 0.045f : (posture == CounterIntelPosture.Vigilant ? 0.020f : 0.007f);
            int targetRulerId = GetRulerOrPlayerLordId(state, net.targetKingdomId);
            float targetIntrigue = HouseCouncilAndManorEngine.ComputeCouncilBonuses(state, targetRulerId).intriguePts;
            float exposureMult = 0.65f + (net.strength / 100f) * 0.85f;
            return Math.Max(0.002f, Math.Min(0.25f, (baseChance + targetIntrigue * 0.0012f) * exposureMult));
        }

        public static bool DeployNetwork(
            CampaignState state, int actorLordId, int targetKingdomId,
            out SpyNetworkState network, out string reason)
        {
            network = null;
            if (state == null) { reason = "State unavailable."; return false; }
            LordState actor = state.GetLord(actorLordId);
            KingdomState target = state.GetKingdom(targetKingdomId);
            if (actor == null || target == null || actor.kingdomId == targetKingdomId)
            {
                reason = "Select a valid foreign kingdom.";
                return false;
            }

            SpyNetworkState existing = GetNetwork(state, actor.kingdomId, targetKingdomId);
            if (existing != null && existing.isActive)
            {
                network = existing;
                reason = $"Spy network already active in {target.name}.";
                return false;
            }

            int maxNets = GetMaxNetworksForLord(state, actorLordId);
            if (CountActiveNetworks(state, actor.kingdomId) >= maxNets)
            {
                reason = $"Spy network capacity reached ({maxNets}/{maxNets}). Appoint a stronger Spymaster on your House Council.";
                return false;
            }

            if (actor.gold < DeployGoldCost)
            {
                reason = $"Deploying spies requires {DeployGoldCost:0} uncia.";
                return false;
            }
            actor.gold -= DeployGoldCost;

            CampaignIntelState intel = CampaignIntelEngine.GetIntelState(state);
            if (existing != null)
            {
                existing.isActive = true;
                existing.deployedDay = state.totalDays;
                existing.strength = Math.Max(existing.strength, 12f);
                existing.lastStatusMessage = $"Re-activated in {target.name}.";
                network = existing;
            }
            else
            {
                network = new SpyNetworkState
                {
                    networkId = intel.nextNetworkId++,
                    ownerKingdomId = actor.kingdomId,
                    targetKingdomId = targetKingdomId,
                    isActive = true,
                    strength = 12f,
                    deployedDay = state.totalDays,
                    lastStatusMessage = $"Agents deployed in {target.name}."
                };
                intel.spyNetworks.Add(network);
            }

            intel.revision++;
            reason = $"Deployed spy network in {target.name} (-{DeployGoldCost:0}u).";
            return true;
        }

        public static bool RecallNetwork(CampaignState state, int actorKingdomId, int targetKingdomId, out string reason)
        {
            SpyNetworkState net = GetNetwork(state, actorKingdomId, targetKingdomId);
            if (net == null || !net.isActive)
            {
                reason = "No active spy network in that kingdom.";
                return false;
            }
            net.isActive = false;
            net.lastStatusMessage = "Agents recalled.";
            CampaignIntelEngine.GetIntelState(state).revision++;
            reason = "Spy network recalled.";
            return true;
        }

        public static void DailyTick(CampaignState state, CongiaWorldBlueprint world, Random rng)
        {
            if (state == null || world == null) return;
            if (rng == null) rng = new Random(state.seed + state.totalDays * 41 + 19);
            CampaignIntelState intel = CampaignIntelEngine.GetIntelState(state);

            // Daily Counter-Intel upkeep
            if (state.kingdoms != null)
            {
                for (int i = 0; i < state.kingdoms.Count; i++)
                {
                    KingdomState k = state.kingdoms[i];
                    if (k == null) continue;
                    CounterIntelPosture p = GetCounterIntelPosture(state, k.id);
                    float upkeep = p == CounterIntelPosture.Purge ? 22f : (p == CounterIntelPosture.Vigilant ? 10f : 0f);
                    if (upkeep > 0f) k.treasury = Math.Max(0f, k.treasury - upkeep);
                }
            }

            // Reset spy reveal lists
            for (int i = 0; i < intel.snapshots.Count; i++)
            {
                FactionIntelSnapshot sn = intel.snapshots[i];
                if (sn == null) continue;
                sn.spyRevealedFiefIds.Clear();
                sn.spyRevealedLordIds.Clear();
            }

            for (int i = 0; i < intel.spyNetworks.Count; i++)
            {
                SpyNetworkState net = intel.spyNetworks[i];
                if (net == null) continue;
                if (!net.isActive)
                {
                    net.strength = Math.Max(0f, net.strength - 0.5f);
                    continue;
                }

                // 1. Growth
                float growth = ComputeDailyGrowth(state, net.ownerKingdomId, net.targetKingdomId);
                net.strength = Math.Min(100f, net.strength + growth);

                // 2. Counter-Intel discovery roll
                if (rng.NextDouble() < GetCounterIntelDiscoveryChance(state, net))
                {
                    TriggerCounterIntelDiscovery(state, net, 30f, "Routine counter-intel sweep", out _);
                    if (!net.isActive) continue;
                }

                // 3. Apply spy coverage tiers + queue delayed reports
                ApplyNetworkCoverage(state, world, intel, net);
            }

            for (int i = 0; i < intel.snapshots.Count; i++)
                intel.snapshots[i]?.SyncLiveSets();
        }

        public static bool TriggerCounterIntelDiscovery(
            CampaignState state, SpyNetworkState net, float strengthBurn, string cause, out string message)
        {
            message = string.Empty;
            if (state == null || net == null || !net.isActive) return false;
            float burn = Math.Max(15f, Math.Min(50f, strengthBurn));
            net.strength = Math.Max(0f, net.strength - burn);
            net.timesCaught++;
            net.lastCaughtDay = state.totalDays;
            if (net.strength < 5f) net.isActive = false;

            KingdomState spyK = state.GetKingdom(net.ownerKingdomId);
            KingdomState tgtK = state.GetKingdom(net.targetKingdomId);
            message = $"{spyK?.name ?? "Spy"} network caught in {tgtK?.name ?? "rival realm"} ({cause}): -{burn:0} Strength.";
            net.lastStatusMessage = message;

            DiplomacyTradeSystem.RecordSpyDiscoveryIncident(state, net.ownerKingdomId, net.targetKingdomId, burn, message);
            CampaignIntelEngine.GetIntelState(state).revision++;
            return true;
        }

        // =========================================================================
        // 4 ACTIVE SPY OPERATIONS (SPEND NETWORK STRENGTH)
        // =========================================================================

        public static bool ExecuteRevealArmyOrders(
            CampaignState state, CongiaWorldBlueprint world, int ownerKingdomId, int targetKingdomId,
            int targetLordId, out string reason)
        {
            SpyNetworkState net = ValidateOp(state, ownerKingdomId, targetKingdomId, BorderTierStrength, RevealOrdersCost, out reason);
            if (net == null) return false;

            LordState targetArmy = targetLordId > 0 ? state.GetLord(targetLordId) : FindBestEnemyArmyInKingdom(state, targetKingdomId);
            if (targetArmy?.army == null)
            {
                reason = "No active enemy army found in that kingdom.";
                return false;
            }

            net.strength -= RevealOrdersCost;
            int delay = CampaignIntelEngine.ComputeCourierDelayDays(state, world, ownerKingdomId, targetArmy.army.worldX, targetArmy.army.worldY);
            // Active op reports arrive rapidly (0-1 day max) for responsive play
            int opDelay = Math.Min(1, delay - 1);
            CampaignIntelEngine.QueueArmyOrderReveal(state, world, ownerKingdomId, targetArmy, RevealOrdersDurationDays, "Spy Orders Intercept", opDelay);
            net.lastStatusMessage = $"Intercepted orders for {targetArmy.name}.";
            CampaignIntelEngine.GetIntelState(state).revision++;
            reason = $"Revealed orders for {targetArmy.name} for {RevealOrdersDurationDays} days (-{RevealOrdersCost:0} Strength).";
            return true;
        }

        public static bool ExecuteBribeSiegeGates(
            CampaignState state, int ownerKingdomId, int targetKingdomId, int fiefId, out string reason)
        {
            SpyNetworkState net = ValidateOp(state, ownerKingdomId, targetKingdomId, BorderTierStrength, BribeGatesCost, out reason);
            if (net == null) return false;

            FiefState fief = fiefId > 0 ? state.GetFief(fiefId) : FindBesiegedFiefInKingdom(state, targetKingdomId);
            if (fief == null || fief.ownerKingdomId != targetKingdomId || fief.siege == null || !fief.siege.active)
            {
                reason = "Target kingdom has no actively besieged fief selected.";
                return false;
            }

            net.strength -= BribeGatesCost;
            fief.siege.wallIntegrity = Math.Max(0f, fief.siege.wallIntegrity - 22f);
            fief.siege.siegeProgress = Math.Min(100f, fief.siege.siegeProgress + 24f);

            CampaignIntelState intel = CampaignIntelEngine.GetIntelState(state);
            intel.siegeSabotages.Add(new SiegeSabotageEntry
            {
                fiefId = fief.fiefId,
                attackerKingdomId = ownerKingdomId,
                dailyMultiplier = 1.45f,
                appliedDay = state.totalDays,
                expiresOnDay = state.totalDays + SiegeSabotageDurationDays
            });
            net.lastStatusMessage = $"Gate guards bribed at fief #{fief.fiefId}.";
            intel.revision++;
            reason = $"Bribed siege gates! Walls -22%, siege progress +24%, and 1.45x daily siege speed (-{BribeGatesCost:0} Strength).";
            return true;
        }

        public static bool ExecuteBoostIntriguePlot(
            CampaignState state, int ownerKingdomId, int targetKingdomId, int plotId, out string reason)
        {
            SpyNetworkState net = ValidateOp(state, ownerKingdomId, targetKingdomId, BorderTierStrength, BoostPlotCost, out reason);
            if (net == null) return false;

            IntriguePlot plot = plotId > 0 ? FindActivePlot(state, plotId) : FindActivePlotTargetingKingdom(state, targetKingdomId);
            if (plot == null || !plot.isActive)
            {
                reason = "No active Dynasty plot targeting that kingdom.";
                return false;
            }

            net.strength -= BoostPlotCost;
            plot.progress = Math.Min(100f, plot.progress + 20f);
            plot.spySuccessBoost = Math.Min(0.35f, plot.spySuccessBoost + 0.18f);
            net.lastStatusMessage = $"Boosted plot: {plot.summary}.";
            CampaignIntelEngine.GetIntelState(state).revision++;
            reason = $"Spy network boosted '{plot.summary}' (+20% progress, +18% success odds, -{BoostPlotCost:0} Strength).";
            return true;
        }

        public static bool ExecuteFeedFalseIntel(
            CampaignState state, CongiaWorldBlueprint world, int ownerKingdomId, int targetKingdomId,
            int decoyFiefId, float fakePower, out DecoyArmyIntel decoy, out string reason)
        {
            decoy = null;
            SpyNetworkState net = ValidateOp(state, ownerKingdomId, targetKingdomId, FeedFalseIntelMinStrength, FeedFalseIntelCost, out reason);
            if (net == null) return false;

            int resolvedFiefId = decoyFiefId > 0 ? decoyFiefId : FindDecoyAnchorFiefId(state, targetKingdomId);
            CongiaFiefDef fd = world != null ? world.GetFief(resolvedFiefId) : null;
            float wx = fd != null ? fd.worldX : 100f;
            float wy = fd != null ? fd.worldY : 50f;

            net.strength -= FeedFalseIntelCost;
            CampaignIntelState intel = CampaignIntelEngine.GetIntelState(state);
            FactionIntelSnapshot enemySn = intel.GetOrCreateSnapshot(targetKingdomId);
            decoy = new DecoyArmyIntel
            {
                decoyId = intel.nextDecoyId++,
                sourceKingdomId = ownerKingdomId,
                targetKingdomId = targetKingdomId,
                fakeFiefId = resolvedFiefId,
                worldX = wx,
                worldY = wy,
                fakePower = Math.Max(400f, fakePower > 0f ? fakePower : 2200f),
                createdDay = state.totalDays,
                expiresOnDay = state.totalDays + DecoyDurationDays,
                label = "Phantom Warhost"
            };
            enemySn.decoys.Add(decoy);
            net.lastStatusMessage = $"Fed false army intel near {(fd != null ? fd.DisplayName : "frontier")}.";
            intel.revision++;
            reason = $"Planted phantom warhost decoy inside target's intel for {DecoyDurationDays} days (-{FeedFalseIntelCost:0} Strength).";
            return true;
        }

        // =========================================================================
        // INTERNAL HELPERS
        // =========================================================================

        private static void ApplyNetworkCoverage(CampaignState state, CongiaWorldBlueprint world, CampaignIntelState intel, SpyNetworkState net)
        {
            if (net.strength < BorderTierStrength) return;
            FactionIntelSnapshot sn = intel.GetOrCreateSnapshot(net.ownerKingdomId);
            KingdomState targetK = state.GetKingdom(net.targetKingdomId);
            bool queueNow = (state.totalDays - net.lastReportDay) >= SpyReportIntervalDays;
            if (queueNow) net.lastReportDay = state.totalDays;

            if (state.fiefs != null)
            {
                for (int i = 0; i < state.fiefs.Count; i++)
                {
                    FiefState f = state.fiefs[i];
                    if (f == null || f.EffectiveControllerKingdomId != net.targetKingdomId) continue;
                    bool isBorder = IsBorderFief(state, world, f.fiefId, net.targetKingdomId);
                    bool isCapital = targetK != null && targetK.capitalFiefId == f.fiefId;
                    bool covered = (net.HasBorderTier && isBorder) || (net.HasInlandTier && (isCapital || true));
                    if (!covered) continue;
                    if (net.HasInlandTier || isBorder)
                    {
                        if (!sn.spyRevealedFiefIds.Contains(f.fiefId)) sn.spyRevealedFiefIds.Add(f.fiefId);
                        if (queueNow)
                            CampaignIntelEngine.QueueFiefReport(state, world, net.ownerKingdomId, f, includeGarrison: true, includeStructures: net.HasInlandTier, "Spy Network");
                    }
                }
            }

            if (queueNow && state.economy?.markets != null)
            {
                for (int i = 0; i < state.economy.markets.Count; i++)
                {
                    MarketState m = state.economy.markets[i];
                    if (m == null || m.ownerKingdomId != net.targetKingdomId) continue;
                    if (net.HasInlandTier || (net.HasBorderTier && IsBorderFief(state, world, m.centerFiefId, net.targetKingdomId)))
                        CampaignIntelEngine.QueueMarketReport(state, world, net.ownerKingdomId, m.marketId, "Spy Network");
                }
            }

            if (net.HasInlandTier && state.dynasty?.captives != null)
            {
                for (int i = 0; i < state.dynasty.captives.Count; i++)
                {
                    CaptivityRecord cap = state.dynasty.captives[i];
                    if (cap == null || !cap.isActive) continue;
                    if (cap.captorKingdomId != net.targetKingdomId) continue;
                    if (cap.holdingFiefId > 0 && !sn.spyRevealedFiefIds.Contains(cap.holdingFiefId))
                        sn.spyRevealedFiefIds.Add(cap.holdingFiefId);
                }
            }

            if (net.HasMovementTier && state.lords != null)
            {
                for (int i = 0; i < state.lords.Count; i++)
                {
                    LordState l = state.lords[i];
                    if (l == null || l.army == null || l.kingdomId != net.targetKingdomId) continue;
                    if (!sn.spyRevealedLordIds.Contains(l.id)) sn.spyRevealedLordIds.Add(l.id);
                    if (queueNow)
                        CampaignIntelEngine.QueueArmySightingReport(state, world, net.ownerKingdomId, l, "Spy Network");
                }
            }
        }

        private static bool IsBorderFief(CampaignState state, CongiaWorldBlueprint world, int fiefId, int ownerKingdomId)
        {
            CongiaFiefDef fd = world.GetFief(fiefId);
            if (fd == null) return false;
            return HasForeignNeighbor(state, fd.landNeighbors, ownerKingdomId) ||
                   HasForeignNeighbor(state, fd.roadNeighbors, ownerKingdomId) ||
                   HasForeignNeighbor(state, fd.seaNeighbors, ownerKingdomId);
        }

        private static bool HasForeignNeighbor(CampaignState state, int[] neighbors, int ownerKingdomId)
        {
            if (neighbors == null) return false;
            for (int i = 0; i < neighbors.Length; i++)
            {
                FiefState nb = state.GetFief(neighbors[i]);
                if (nb != null && nb.EffectiveControllerKingdomId != ownerKingdomId) return true;
            }
            return false;
        }

        private static SpyNetworkState ValidateOp(
            CampaignState state, int ownerKingdomId, int targetKingdomId, float minStrength, float cost, out string reason)
        {
            reason = null;
            if (state == null) { reason = "State unavailable."; return null; }
            SpyNetworkState net = GetNetwork(state, ownerKingdomId, targetKingdomId);
            if (net == null || !net.isActive) { reason = "No active spy network in that kingdom."; return null; }
            if (net.strength < minStrength) { reason = $"Requires Network Strength {minStrength:0}+ (currently {net.strength:0})."; return null; }
            if (net.strength < cost) { reason = $"Requires {cost:0} Network Strength (currently {net.strength:0})."; return null; }
            return net;
        }

        private static int GetRulerOrPlayerLordId(CampaignState state, int kingdomId)
        {
            LordState player = state?.GetPlayerLord();
            if (player != null && player.kingdomId == kingdomId) return player.id;
            KingdomState k = state?.GetKingdom(kingdomId);
            return k != null ? k.rulerLordId : -1;
        }

        private static LordState FindBestEnemyArmyInKingdom(CampaignState state, int kingdomId)
        {
            if (state?.lords == null) return null;
            LordState best = null;
            float bestPow = -1f;
            for (int i = 0; i < state.lords.Count; i++)
            {
                LordState l = state.lords[i];
                if (l == null || l.army == null || l.kingdomId != kingdomId) continue;
                float p = l.army.GetCombatPower();
                if (p > bestPow) { bestPow = p; best = l; }
            }
            return best;
        }

        private static FiefState FindBesiegedFiefInKingdom(CampaignState state, int kingdomId)
        {
            if (state?.fiefs == null) return null;
            for (int i = 0; i < state.fiefs.Count; i++)
            {
                FiefState f = state.fiefs[i];
                if (f != null && f.ownerKingdomId == kingdomId && f.siege != null && f.siege.active) return f;
            }
            return null;
        }

        private static IntriguePlot FindActivePlot(CampaignState state, int plotId)
        {
            if (state?.dynasty?.plots == null) return null;
            for (int i = 0; i < state.dynasty.plots.Count; i++)
            {
                IntriguePlot p = state.dynasty.plots[i];
                if (p != null && p.plotId == plotId && p.isActive) return p;
            }
            return null;
        }

        private static IntriguePlot FindActivePlotTargetingKingdom(CampaignState state, int targetKingdomId)
        {
            if (state?.dynasty?.plots == null) return null;
            for (int i = 0; i < state.dynasty.plots.Count; i++)
            {
                IntriguePlot p = state.dynasty.plots[i];
                if (p == null || !p.isActive) continue;
                if (p.kind == PlotKind.RescuePrisoner && p.targetHouseLordId > 0)
                {
                    LordState captor = state.GetLord(p.targetHouseLordId);
                    if (captor != null && captor.kingdomId == targetKingdomId) return p;
                }
                DynastyCharacter tgt = state.dynasty.GetCharacter(p.targetCharId);
                if (tgt != null && tgt.kingdomId == targetKingdomId) return p;
            }
            return null;
        }

        private static int FindDecoyAnchorFiefId(CampaignState state, int targetKingdomId)
        {
            KingdomState k = state?.GetKingdom(targetKingdomId);
            if (k != null && k.capitalFiefId > 0) return k.capitalFiefId;
            if (state?.fiefs != null)
            {
                for (int i = 0; i < state.fiefs.Count; i++)
                {
                    if (state.fiefs[i] != null && state.fiefs[i].ownerKingdomId == targetKingdomId)
                        return state.fiefs[i].fiefId;
                }
            }
            return -1;
        }
    }
}
