using System.Collections.Generic;
using UnityEngine;

namespace WarGame.Campaign
{
    /// <summary>
    /// Manages visible, raidable trade caravans and merchant ships moving along world coordinates
    /// for active LordTradeCharters and high-value inter-market shipments.
    /// </summary>
    public static class CaravanSystem
    {
        public const int MaxActiveCaravans = 36;
        public const float CharterLandCaravanBaseSpeed = 2.04f;
        public const float CharterSeaCaravanBaseSpeed = 2.88f;
        public const float MerchantLandCaravanBaseSpeed = 1.92f;
        public const float MerchantSeaCaravanBaseSpeed = 2.70f;
        public const float MinCaravanSpeedPerDay = 0.024f;
        public const float MaxCharterCaravanSpeedPerDay = 0.15f;
        public const float MaxMerchantCaravanSpeedPerDay = 0.132f;
        public const float DailyPiracyChanceFactor = 0.009f;

        public static void DailyTick(CampaignState state, CongiaWorldBlueprint world, System.Random rng)
        {
            if (state?.economy == null || !state.economy.initialized || world == null) return;
            EconomyState econ = state.economy;

            // 1. Advance active caravans
            for (int i = econ.caravans.Count - 1; i >= 0; i--)
            {
                TradeCaravan c = econ.caravans[i];
                if (c == null || c.state != CaravanState.InTransit)
                {
                    if (c != null && econ.caravans.Count > MaxActiveCaravans + 10)
                        econ.caravans.RemoveAt(i);
                    continue;
                }

                float seasonMult = WorldShockEngine.GetTradeCapacitySeasonMultiplier(econ.currentSeason, c.isSea);
                c.progress += c.speedPerDay * Mathf.Max(0.55f, seasonMult);

                FiefState orig = state.GetFief(c.originFiefId);
                FiefState dest = state.GetFief(c.destFiefId);
                CongiaFiefDef origDef = world.GetFief(c.originFiefId);
                CongiaFiefDef destDef = world.GetFief(c.destFiefId);
                if (origDef != null && destDef != null)
                {
                    float t = Mathf.Clamp01(c.progress);
                    c.worldX = Mathf.Lerp(origDef.worldX, destDef.worldX, t);
                    c.worldY = Mathf.Lerp(origDef.worldY, destDef.worldY, t);
                }

                // Nearby Road Bandits ambush (steals real trade-good cargo onto the band)
                if (RogueEconomyBridge.TryAmbushCaravan(state, world, c, rng, out _))
                {
                    continue;
                }

                // Random piracy/banditry check (reduced by escort power; scaled by 0.60x to match longer transit days)
                if (rng != null && c.progress > 0.15f && c.progress < 0.85f)
                {
                    float chance = c.riskLevel * DailyPiracyChanceFactor / Mathf.Max(0.5f, c.escortPower);
                    if (rng.NextDouble() < chance)
                    {
                        c.state = CaravanState.Lost;
                        continue;
                    }
                }

                if (c.progress >= 1.0f)
                {
                    CompleteCaravanArrival(state, world, econ, c, dest);
                }
            }

            // Trim old completed/raided entries
            for (int i = econ.caravans.Count - 1; i >= 0 && econ.caravans.Count > MaxActiveCaravans + 6; i--)
            {
                if (econ.caravans[i] == null || econ.caravans[i].state != CaravanState.InTransit)
                    econ.caravans.RemoveAt(i);
            }

            // 2. Spawn caravans for active trade charters that don't already have one in transit
            int activeCount = CountActive(econ);
            if (state.tradeCharters != null && activeCount < MaxActiveCaravans)
            {
                for (int i = 0; i < state.tradeCharters.Count && activeCount < MaxActiveCaravans; i++)
                {
                    LordTradeCharter ch = state.tradeCharters[i];
                    if (ch == null || !ch.isActive) continue;
                    if (HasActiveCharterCaravan(econ, ch.charterId)) continue;

                    SpawnCharterCaravan(state, world, econ, ch);
                    activeCount++;
                }
            }

            // 3. Spawn ambient high-value AI merchant caravans across profitable routes
            if (activeCount < MaxActiveCaravans && state.totalDays % 2 == 0)
            {
                List<ArbitrageOpportunity> opps = MarketPricingEngine.FindTopArbitrageOpportunities(state, world, -1, 10);
                for (int i = 0; i < opps.Count && activeCount < MaxActiveCaravans && i < 2; i++)
                {
                    ArbitrageOpportunity op = opps[i];
                    if (op.estimatedProfitPerUnit < 1.2f) continue;
                    if (SpawnMerchantCaravan(state, world, econ, op))
                        activeCount++;
                }
            }
        }

        public static bool RaidCaravan(
            CampaignState state,
            CongiaWorldBlueprint world,
            int raiderLordId,
            int caravanId,
            out float lootGold,
            out float lootQty,
            out string reason)
        {
            lootGold = 0f;
            lootQty = 0f;
            reason = null;

            if (state?.economy == null) { reason = "Economy not initialized."; return false; }
            LordState raider = state.GetLord(raiderLordId);
            if (raider == null) { reason = "Raider lord not found."; return false; }

            TradeCaravan c = FindCaravan(state.economy, caravanId);
            if (c == null || c.state != CaravanState.InTransit)
            {
                reason = "Caravan is no longer in transit.";
                return false;
            }
            if (c.ownerLordId == raiderLordId)
            {
                reason = "Cannot raid your own caravan.";
                return false;
            }

            c.state = CaravanState.Raided;
            lootGold = Mathf.Max(8f, c.purchaseValue * 0.45f);
            raider.gold += lootGold;

            // Player receives stolen goods into army cargo (if capacity allows)
            if (raiderLordId == state.playerLordId)
            {
                float freeCap = Mathf.Max(0f, state.economy.playerCargoCapacity - state.economy.GetPlayerCargoUsed());
                lootQty = Mathf.Min(freeCap, c.quantity * 0.70f);
                if (lootQty > 0.1f)
                    PlayerTradingSystem.AddCargoSlot(state.economy.playerArmyCargo, c.goodId, lootQty, 0f);
            }

            KingdomState rK = state.GetKingdom(raider.kingdomId);
            KingdomState oK = state.GetKingdom(c.ownerKingdomId);
            if (rK != null && oK != null && rK.id != oK.id)
            {
                DiplomaticStance stance = rK.GetStance(oK.id);
                if (stance == DiplomaticStance.War)
                {
                    // Add warscore against the caravan owner
                    for (int i = 0; i < state.wars.Count; i++)
                    {
                        WarState w = state.wars[i];
                        if (w == null || !w.isActive) continue;
                        if (w.IsAttacker(rK.id) && w.IsDefender(oK.id)) w.warscore = Mathf.Clamp(w.warscore + 2.5f, -100f, 100f);
                        else if (w.IsDefender(rK.id) && w.IsAttacker(oK.id)) w.warscore = Mathf.Clamp(w.warscore - 2.5f, -100f, 100f);
                    }
                }
                else
                {
                    KingdomRelationEntry rel = rK.GetRelation(oK.id);
                    if (rel != null) rel.opinion = Mathf.Clamp(rel.opinion - 18, -100, 100);
                    KingdomRelationEntry rel2 = oK.GetRelation(rK.id);
                    if (rel2 != null) rel2.opinion = Mathf.Clamp(rel2.opinion - 22, -100, 100);
                }
            }

            if (raiderLordId == state.playerLordId)
            {
                CongiaGoodDef gDef = world?.GetGood(c.goodId);
                string gName = gDef != null ? gDef.name : $"Good #{c.goodId}";
                state.AddLog("Economy", $"Raided a merchant {(c.isSea ? "ship" : "caravan")} carrying {gName}: seized {lootGold:0} uncia and {lootQty:0.#} units.", c.originFiefId);
            }
            return true;
        }

        public static bool ToggleEscortCaravan(CampaignState state, int lordId, int caravanId, out string reason)
        {
            reason = null;
            if (state?.economy == null) { reason = "Economy not initialized."; return false; }
            LordState lord = state.GetLord(lordId);
            TradeCaravan c = FindCaravan(state.economy, caravanId);
            if (lord == null || c == null || c.state != CaravanState.InTransit)
            {
                reason = "Caravan not available.";
                return false;
            }
            if (c.escortPower >= 2.2f)
            {
                c.escortPower = 1.0f;
                return true;
            }
            const float escortCost = 25f;
            if (lord.gold < escortCost) { reason = $"Need {escortCost:0} uncia to hire guards."; return false; }
            lord.gold -= escortCost;
            c.escortPower = 2.6f;
            c.riskLevel *= 0.45f;
            return true;
        }

        public static TradeCaravan FindCaravan(EconomyState econ, int caravanId)
        {
            if (econ?.caravans == null) return null;
            for (int i = 0; i < econ.caravans.Count; i++)
            {
                if (econ.caravans[i] != null && econ.caravans[i].caravanId == caravanId)
                    return econ.caravans[i];
            }
            return null;
        }

        private static void CompleteCaravanArrival(CampaignState state, CongiaWorldBlueprint world, EconomyState econ, TradeCaravan c, FiefState dest)
        {
            c.state = CaravanState.Arrived;
            MarketState dm = econ.GetMarket(c.destMarketId);
            if (dm != null)
            {
                MarketGoodState gs = dm.GetGood(c.goodId);
                if (gs != null)
                {
                    gs.stock += c.quantity;
                    gs.lastTradeVolume += c.quantity;
                    float saleValue = c.quantity * gs.price;
                    dm.rollingTurnoverDaily += saleValue;
                    if (c.ownerLordId > 0)
                    {
                        LordState lord = state.GetLord(c.ownerLordId);
                        if (lord != null) lord.gold += Mathf.Max(0f, (saleValue - c.purchaseValue) * 0.35f);
                    }
                }
            }
            CampaignIntelEngine.ReportCaravanIntel(state, world, c);
        }

        private static void SpawnCharterCaravan(CampaignState state, CongiaWorldBlueprint world, EconomyState econ, LordTradeCharter ch)
        {
            CongiaFiefDef origDef = world.GetFief(ch.sourceFiefId);
            CongiaMarketDef targetMarket = world.GetMarket(ch.targetMarketId);
            CongiaFiefDef destDef = targetMarket != null ? world.GetFief(targetMarket.centerFiefId) : null;
            LordState owner = state.GetLord(ch.lordId);
            if (origDef == null || destDef == null || owner == null) return;

            float dist = Mathf.Max(4f, Vector2.Distance(new Vector2(origDef.worldX, origDef.worldY), new Vector2(destDef.worldX, destDef.worldY)));
            bool isSea = origDef.isCoastal && destDef.isCoastal;
            float speed = Mathf.Clamp(
                (isSea ? SeaCaravanSpeedOrCharter(true) : SeaCaravanSpeedOrCharter(false)) / dist,
                MinCaravanSpeedPerDay,
                MaxCharterCaravanSpeedPerDay);
            float p = MarketPricingEngine.GetLocalGoodPrice(state, world, ch.sourceFiefId, ch.goodId);

            econ.caravans.Add(new TradeCaravan
            {
                caravanId = econ.nextCaravanId++,
                ownerKingdomId = owner.kingdomId,
                ownerLordId = owner.id,
                linkedCharterId = ch.charterId,
                originMarketId = origDef.marketId,
                destMarketId = destDef.marketId,
                originFiefId = origDef.id,
                destFiefId = destDef.id,
                goodId = ch.goodId,
                quantity = 8f,
                purchaseValue = p * 8f,
                isSea = isSea,
                worldX = origDef.worldX,
                worldY = origDef.worldY,
                progress = 0f,
                speedPerDay = speed,
                riskLevel = isSea ? 0.14f : 0.10f,
                escortPower = 1.4f,
                state = CaravanState.InTransit
            });
        }

        private static float SeaCaravanSpeedOrCharter(bool isSea) =>
            isSea ? CharterSeaCaravanBaseSpeed : CharterLandCaravanBaseSpeed;

        private static bool SpawnMerchantCaravan(CampaignState state, CongiaWorldBlueprint world, EconomyState econ, ArbitrageOpportunity op)
        {
            MarketState bm = econ.GetMarket(op.buyMarketId);
            MarketState sm = econ.GetMarket(op.sellMarketId);
            if (bm == null || sm == null) return false;
            CongiaFiefDef origDef = world.GetFief(bm.centerFiefId);
            CongiaFiefDef destDef = world.GetFief(sm.centerFiefId);
            if (origDef == null || destDef == null) return false;
            MarketGoodState bg = bm.GetGood(op.goodId);
            if (bg == null || bg.stock < 6f) return false;

            float qty = Mathf.Min(10f, bg.stock * 0.25f);
            bg.stock = Mathf.Max(0f, bg.stock - qty);
            float speed = Mathf.Clamp(
                (op.isSea ? MerchantSeaCaravanBaseSpeed : MerchantLandCaravanBaseSpeed) / Mathf.Max(4f, op.distance),
                MinCaravanSpeedPerDay,
                MaxMerchantCaravanSpeedPerDay);

            econ.caravans.Add(new TradeCaravan
            {
                caravanId = econ.nextCaravanId++,
                ownerKingdomId = bm.ownerKingdomId,
                ownerLordId = -1,
                linkedCharterId = -1,
                originMarketId = bm.marketId,
                destMarketId = sm.marketId,
                originFiefId = origDef.id,
                destFiefId = destDef.id,
                goodId = op.goodId,
                quantity = qty,
                purchaseValue = qty * bg.price,
                isSea = op.isSea,
                worldX = origDef.worldX,
                worldY = origDef.worldY,
                progress = 0f,
                speedPerDay = speed,
                riskLevel = op.isSea ? 0.18f : 0.12f,
                escortPower = 1.0f,
                state = CaravanState.InTransit
            });
            return true;
        }

        private static int CountActive(EconomyState econ)
        {
            int count = 0;
            for (int i = 0; i < econ.caravans.Count; i++)
                if (econ.caravans[i] != null && econ.caravans[i].state == CaravanState.InTransit) count++;
            return count;
        }

        private static bool HasActiveCharterCaravan(EconomyState econ, int charterId)
        {
            for (int i = 0; i < econ.caravans.Count; i++)
            {
                TradeCaravan c = econ.caravans[i];
                if (c != null && c.state == CaravanState.InTransit && c.linkedCharterId == charterId)
                    return true;
            }
            return false;
        }
    }
}
