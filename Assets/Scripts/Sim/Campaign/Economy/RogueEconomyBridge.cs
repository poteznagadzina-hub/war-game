using System;
using System.Collections.Generic;
using UnityEngine;

namespace WarGame.Campaign
{
    public struct SmugglerBorderZone
    {
        public int fiefId;
        public int kingdomAId;
        public int kingdomBId;
        public float worldX;
        public float worldY;
        public float tariffRate;
        public bool isEmbargoed;
    }

    /// <summary>
    /// Connects Frontier Bandits, Hideouts &amp; Smugglers with Congia's living economy:
    /// caravan ambushes with real trade-good cargo drops, daily nearby fief prosperity drain,
    /// and high-tariff / embargo border zone detection for Luxury smuggler spawning.
    /// </summary>
    public static class RogueEconomyBridge
    {
        public const float CaravanAmbushRadius = 4.5f;
        public const float ProsperityDrainRadius = 5.0f;
        public const float HighTariffThreshold = 0.25f;
        public const float DailyBanditProsperityDrain = 0.22f;
        public const float DailyHideoutProsperityDrain = 0.30f;
        public const float ProsperitySoftFloor = 12f;

        /// <summary>
        /// Checks whether an active Road Bandits band intercepts the given caravan in transit.
        /// If ambushed, transfers a portion of the caravan's actual good into the bandit band's cargo,
        /// resets the bandit's despawn timer, and returns true so CaravanSystem marks it Raided.
        /// </summary>
        public static bool TryAmbushCaravan(
            CampaignState state,
            CongiaWorldBlueprint world,
            TradeCaravan caravan,
            System.Random rng,
            out RogueBandState ambusher)
        {
            ambusher = null;
            if (state == null || caravan == null || caravan.state != CaravanState.InTransit || caravan.isSea)
                return false;
            if (!RogueStateRegistry.TryGet(state, out RogueWorldState rogues) || rogues.bands == null || rogues.bands.Count == 0)
                return false;

            float radiusSq = CaravanAmbushRadius * CaravanAmbushRadius;
            RogueBandState best = null;
            float bestDistSq = radiusSq;

            for (int i = 0; i < rogues.bands.Count; i++)
            {
                RogueBandState b = rogues.bands[i];
                if (b == null || b.kind != RogueBandKind.RoadBandits || b.status != RogueBandStatus.Active)
                    continue;

                float dx = b.worldX - caravan.worldX;
                float dy = b.worldY - caravan.worldY;
                float dSq = dx * dx + dy * dy;
                if (dSq <= bestDistSq)
                {
                    bestDistSq = dSq;
                    best = b;
                }
            }

            if (best == null) return false;

            float escort = Mathf.Max(0.5f, caravan.escortPower);
            float chance = Mathf.Clamp((0.18f + caravan.riskLevel * 0.35f) / escort, 0.05f, 0.45f);
            double roll = rng != null ? rng.NextDouble() : 0.0;
            if (roll >= chance) return false;

            // Transfer stolen trade good cargo directly onto the bandit band
            float stolenQty = Mathf.Max(1f, caravan.quantity * 0.65f);
            float unitVal = caravan.quantity > 0.01f
                ? Mathf.Max(1f, caravan.purchaseValue / caravan.quantity)
                : 4f;

            AddCargoToList(best.cargo, caravan.goodId, stolenQty, unitVal);
            best.unciaLoot += Mathf.Max(6f, caravan.purchaseValue * 0.25f);
            best.lastActivityDay = state.totalDays;
            best.daysIdle = 0;
            rogues.totalCaravansAmbushed++;

            caravan.state = CaravanState.Raided;
            ambusher = best;

            LordState player = state.GetPlayerLord();
            if (player != null && (caravan.ownerLordId == player.id || caravan.ownerKingdomId == player.kingdomId))
            {
                CongiaGoodDef gDef = world != null ? world.GetGood(caravan.goodId) : null;
                string gName = gDef != null ? gDef.name : $"Good #{caravan.goodId}";
                state.AddLog(
                    "Bandit",
                    $"{best.name} ambushed a caravan carrying {stolenQty:0.#} {gName} near {GetFiefName(world, best.currentFiefId)}.",
                    best.currentFiefId);
            }

            return true;
        }

        /// <summary>
        /// Lightly drains prosperity on fiefs near active Road Bandits or active Hideouts.
        /// Soft-floored so early-game bands remain meaningful nuisances without ruining kingdoms.
        /// </summary>
        public static void ApplyDailyProsperityDrain(
            CampaignState state,
            CongiaWorldBlueprint world,
            RogueWorldState rogues)
        {
            if (state?.fiefs == null || world == null || rogues == null) return;

            float radiusSq = ProsperityDrainRadius * ProsperityDrainRadius;

            for (int i = 0; i < state.fiefs.Count; i++)
            {
                FiefState fief = state.fiefs[i];
                if (fief == null || fief.prosperity <= ProsperitySoftFloor) continue;
                CongiaFiefDef fDef = world.GetFief(fief.fiefId);
                if (fDef == null) continue;

                float drain = 0f;
                for (int b = 0; b < rogues.bands.Count; b++)
                {
                    RogueBandState band = rogues.bands[b];
                    if (band == null || band.kind != RogueBandKind.RoadBandits || band.status != RogueBandStatus.Active)
                        continue;
                    float dx = band.worldX - fDef.worldX;
                    float dy = band.worldY - fDef.worldY;
                    if (dx * dx + dy * dy <= radiusSq)
                        drain += DailyBanditProsperityDrain;
                }

                for (int h = 0; h < rogues.hideouts.Count; h++)
                {
                    RogueHideoutState hide = rogues.hideouts[h];
                    if (hide == null || hide.isCleared) continue;
                    float dx = hide.worldX - fDef.worldX;
                    float dy = hide.worldY - fDef.worldY;
                    if (dx * dx + dy * dy <= radiusSq)
                        drain += DailyHideoutProsperityDrain;
                }

                if (drain > 0f)
                {
                    fief.prosperity = Mathf.Max(ProsperitySoftFloor, fief.prosperity - Mathf.Min(0.65f, drain));
                }
            }
        }

        /// <summary>
        /// Identifies land border fiefs between kingdoms experiencing active embargoes or high tariffs (>= 0.25).
        /// Falls back to any peaceful cross-kingdom border if none are heavily tariffed yet.
        /// </summary>
        public static List<SmugglerBorderZone> FindSmugglerBorderZones(
            CampaignState state,
            CongiaWorldBlueprint world,
            bool requireHighTariffOrEmbargo = true)
        {
            var zones = new List<SmugglerBorderZone>();
            if (state?.fiefs == null || world == null) return zones;

            for (int i = 0; i < state.fiefs.Count; i++)
            {
                FiefState fs = state.fiefs[i];
                if (fs == null) continue;
                CongiaFiefDef fd = world.GetFief(fs.fiefId);
                if (fd == null || fd.landNeighbors == null || fd.landNeighbors.Length == 0) continue;

                int kA = fs.EffectiveControllerKingdomId;
                if (kA <= 0) continue;

                for (int n = 0; n < fd.landNeighbors.Length; n++)
                {
                    FiefState nb = state.GetFief(fd.landNeighbors[n]);
                    if (nb == null) continue;
                    int kB = nb.EffectiveControllerKingdomId;
                    if (kB <= 0 || kB == kA) continue;
                    if (DiplomacyTradeSystem.AreAtWar(state, kA, kB)) continue;

                    float tariff = DiplomacyTradeSystem.GetEffectiveTariff(state, kA, kB, out bool embargo);
                    bool highTariff = embargo || tariff >= HighTariffThreshold;
                    if (requireHighTariffOrEmbargo && !highTariff) continue;

                    CongiaFiefDef nbDef = world.GetFief(nb.fiefId);
                    float mx = nbDef != null ? (fd.worldX + nbDef.worldX) * 0.5f : fd.worldX;
                    float my = nbDef != null ? (fd.worldY + nbDef.worldY) * 0.5f : fd.worldY;

                    zones.Add(new SmugglerBorderZone
                    {
                        fiefId = fs.fiefId,
                        kingdomAId = kA,
                        kingdomBId = kB,
                        worldX = mx,
                        worldY = my,
                        tariffRate = tariff,
                        isEmbargoed = embargo
                    });
                    break; // one border entry per fief
                }
            }

            return zones;
        }

        /// <summary>
        /// Builds a contraband cargo bundle prioritizing Luxury goods and high-margin arbitrage commodities.
        /// </summary>
        public static List<RogueCargoItem> GenerateSmugglerLuxuryCargo(
            CampaignState state,
            CongiaWorldBlueprint world,
            int originFiefId,
            System.Random rng)
        {
            var result = new List<RogueCargoItem>();
            if (world?.goods == null || world.goods.Count == 0) return result;

            var luxuryGoods = new List<CongiaGoodDef>();
            for (int i = 0; i < world.goods.Count; i++)
            {
                CongiaGoodDef g = world.goods[i];
                if (g == null) continue;
                StrategicGoodCategory cat = CampaignEnumHelpers.ParseGoodCategory(g.strategicCategory);
                if (cat == StrategicGoodCategory.Luxury)
                    luxuryGoods.Add(g);
            }

            // Prefer Luxury goods first; optionally mix in a top arbitrage good
            int pickCount = 1 + (rng != null && rng.NextDouble() < 0.55 ? 1 : 0);
            if (luxuryGoods.Count > 0)
            {
                for (int i = 0; i < pickCount; i++)
                {
                    int idx = rng != null ? rng.Next(luxuryGoods.Count) : (i % luxuryGoods.Count);
                    CongiaGoodDef g = luxuryGoods[idx];
                    float unitVal = state?.economy != null && state.economy.initialized
                        ? Mathf.Max(4f, MarketPricingEngine.GetLocalGoodPrice(state, world, originFiefId, g.id))
                        : Mathf.Max(6f, g.baseValue);
                    float qty = rng != null ? (4f + rng.Next(5)) : 6f;
                    AddCargoToList(result, g.id, qty, unitVal);
                }
                return result;
            }

            if (state?.economy != null && state.economy.initialized)
            {
                List<ArbitrageOpportunity> opps = MarketPricingEngine.FindTopArbitrageOpportunities(state, world, -1, 5);
                if (opps.Count > 0)
                {
                    ArbitrageOpportunity top = opps[rng != null ? rng.Next(opps.Count) : 0];
                    AddCargoToList(result, top.goodId, 6f, Mathf.Max(4f, top.sellPrice));
                    return result;
                }
            }

            CongiaGoodDef fallback = world.goods[0];
            AddCargoToList(result, fallback.id, 6f, Mathf.Max(3f, fallback.baseValue));
            return result;
        }

        public static void AddCargoToList(List<RogueCargoItem> cargo, int goodId, float quantity, float unitValue)
        {
            if (cargo == null || quantity <= 0.01f) return;
            for (int i = 0; i < cargo.Count; i++)
            {
                if (cargo[i] != null && cargo[i].goodId == goodId)
                {
                    float totalQty = cargo[i].quantity + quantity;
                    cargo[i].estUnitValue = (cargo[i].quantity * cargo[i].estUnitValue + quantity * unitValue) / Mathf.Max(0.01f, totalQty);
                    cargo[i].quantity = totalQty;
                    return;
                }
            }
            cargo.Add(new RogueCargoItem { goodId = goodId, quantity = quantity, estUnitValue = unitValue });
        }

        public static float EstimateCargoValue(List<RogueCargoItem> cargo)
        {
            if (cargo == null) return 0f;
            float sum = 0f;
            for (int i = 0; i < cargo.Count; i++)
            {
                if (cargo[i] != null && cargo[i].quantity > 0f)
                    sum += cargo[i].quantity * Mathf.Max(1f, cargo[i].estUnitValue);
            }
            return sum;
        }

        public static float TransferCargoToPlayer(
            CampaignState state,
            List<RogueCargoItem> sourceCargo,
            List<RogueCargoItem> transferredOut,
            bool markContraband = false)
        {
            float totalQty = 0f;
            if (state?.economy == null || sourceCargo == null) return 0f;
            if (state.economy.playerArmyCargo == null)
                state.economy.playerArmyCargo = new List<WarehouseSlot>();

            for (int i = 0; i < sourceCargo.Count; i++)
            {
                RogueCargoItem item = sourceCargo[i];
                if (item == null || item.quantity <= 0.01f) continue;

                float freeCap = Mathf.Max(0f, state.economy.playerCargoCapacity - state.economy.GetPlayerCargoUsed());
                if (freeCap <= 0.05f) break;

                float take = Mathf.Min(freeCap, item.quantity);
                PlayerTradingSystem.AddCargoSlot(state.economy.playerArmyCargo, item.goodId, take, 0f, markContraband);
                transferredOut?.Add(new RogueCargoItem { goodId = item.goodId, quantity = take, estUnitValue = item.estUnitValue });
                totalQty += take;
            }
            return totalQty;
        }

        private static string GetFiefName(CongiaWorldBlueprint world, int fiefId)
        {
            CongiaFiefDef def = world != null && fiefId > 0 ? world.GetFief(fiefId) : null;
            return def != null ? def.DisplayName : $"Fief #{fiefId}";
        }
    }
}
