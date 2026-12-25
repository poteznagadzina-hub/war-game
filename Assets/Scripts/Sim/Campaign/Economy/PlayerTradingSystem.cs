using System.Collections.Generic;
using UnityEngine;

namespace WarGame.Campaign
{
    /// <summary>
    /// Handles manual player merchant trading between local markets and either
    /// Player Army Cargo or Fief Warehouses, enforcing war/embargo/tariff/sales-tax rules.
    /// </summary>
    public static class PlayerTradingSystem
    {
        public static bool CanTradeAtFief(CampaignState state, int lordId, int fiefId, out float tariffRate, out string reason)
        {
            tariffRate = 0f;
            reason = null;

            LordState lord = state?.GetLord(lordId);
            FiefState fief = state?.GetFief(fiefId);
            if (lord == null || fief == null) { reason = "Lord or fief not found."; return false; }

            if (fief.ownerKingdomId == lord.kingdomId) return true;

            KingdomState lk = state.GetKingdom(lord.kingdomId);
            KingdomState fk = state.GetKingdom(fief.ownerKingdomId);
            if (lk == null || fk == null) return true;

            if (lk.GetStance(fk.id) == DiplomaticStance.War)
            {
                reason = "Cannot trade in an enemy kingdom while at war.";
                return false;
            }

            KingdomTariffEntry te = fk.GetTariff(lk.id);
            if (te != null)
            {
                if (te.embargo)
                {
                    reason = $"{fk.name} has an embargo against your realm.";
                    return false;
                }
                tariffRate = Mathf.Clamp(te.rate, 0f, 0.75f);
            }

            if (TradeFlowEngine.HasActiveTradeDeal(state, lk.id, fk.id))
                tariffRate *= 0.55f;

            return true;
        }

        public static bool BuyGood(
            CampaignState state,
            CongiaWorldBlueprint world,
            int lordId,
            int fiefId,
            int goodId,
            float qty,
            bool toArmyCargo,
            out float totalCost,
            out string reason)
        {
            totalCost = 0f;
            reason = null;
            if (qty <= 0.01f) { reason = "Quantity must be positive."; return false; }
            if (state?.economy == null || world == null) { reason = "Economy not initialized."; return false; }

            float tariff;
            if (!CanTradeAtFief(state, lordId, fiefId, out tariff, out reason)) return false;

            LordState lord = state.GetLord(lordId);
            CongiaFiefDef fDef = world.GetFief(fiefId);
            FiefEconomyState fe = state.economy.GetFiefEconomy(fiefId);
            MarketState market = fDef != null ? state.economy.GetMarket(fDef.marketId) : null;
            MarketGoodState gs = market?.GetGood(goodId);
            if (lord == null || fe == null || market == null || gs == null)
            {
                reason = "Market good unavailable.";
                return false;
            }

            if (toArmyCargo)
            {
                float freeCap = Mathf.Max(0f, state.economy.playerCargoCapacity - state.economy.GetPlayerCargoUsed());
                if (qty > freeCap + 0.01f)
                {
                    reason = $"Insufficient army cargo space ({freeCap:0.#} free).";
                    return false;
                }
            }

            if (gs.stock < qty)
            {
                reason = $"Only {gs.stock:0.#} units in stock at {market.name}.";
                return false;
            }

            KingdomFiscalState kf = state.economy.GetKingdomFiscal(market.ownerKingdomId);
            float salesTax = kf != null ? Mathf.Clamp(kf.salesTaxRate, 0f, 0.35f) : 0.05f;
            float unitGross = gs.price * (1f + salesTax + tariff);
            totalCost = unitGross * qty;

            if (lord.gold < totalCost)
            {
                reason = $"Need {totalCost:0.#} uncia (have {lord.gold:0.#}).";
                return false;
            }

            lord.gold -= totalCost;
            gs.stock = Mathf.Max(0f, gs.stock - qty);
            gs.lastTradeVolume += qty;
            market.rollingTurnoverDaily += gs.price * qty;

            KingdomState mk = state.GetKingdom(market.ownerKingdomId);
            if (mk != null && kf != null)
            {
                float taxGold = gs.price * qty * salesTax;
                float tariffGold = gs.price * qty * tariff;
                mk.treasury += taxGold + tariffGold;
                kf.accumulatingTaxRevenue += taxGold;
                kf.accumulatingTariffRevenue += tariffGold;
            }

            List<WarehouseSlot> targetList = toArmyCargo ? state.economy.playerArmyCargo : fe.warehouse;
            AddCargoSlot(targetList, goodId, qty, unitGross);
            return true;
        }

        public static bool SellGood(
            CampaignState state,
            CongiaWorldBlueprint world,
            int lordId,
            int fiefId,
            int goodId,
            float qty,
            bool fromArmyCargo,
            out float netRevenue,
            out float estimatedProfit,
            out string reason)
        {
            netRevenue = 0f;
            estimatedProfit = 0f;
            reason = null;
            if (qty <= 0.01f) { reason = "Quantity must be positive."; return false; }
            if (state?.economy == null || world == null) { reason = "Economy not initialized."; return false; }

            float tariff;
            if (!CanTradeAtFief(state, lordId, fiefId, out tariff, out reason)) return false;

            LordState lord = state.GetLord(lordId);
            CongiaFiefDef fDef = world.GetFief(fiefId);
            FiefEconomyState fe = state.economy.GetFiefEconomy(fiefId);
            MarketState market = fDef != null ? state.economy.GetMarket(fDef.marketId) : null;
            MarketGoodState gs = market?.GetGood(goodId);
            if (lord == null || fe == null || market == null || gs == null)
            {
                reason = "Market good unavailable.";
                return false;
            }

            List<WarehouseSlot> srcList = fromArmyCargo ? state.economy.playerArmyCargo : fe.warehouse;
            WarehouseSlot slot = FindSlot(srcList, goodId);
            if (slot == null || slot.quantity < qty)
            {
                reason = "Not enough units in storage.";
                return false;
            }

            KingdomFiscalState kf = state.economy.GetKingdomFiscal(market.ownerKingdomId);
            float salesTax = kf != null ? Mathf.Clamp(kf.salesTaxRate, 0f, 0.35f) : 0.05f;
            float unitNet = gs.price * Mathf.Max(0.2f, 1f - salesTax - tariff);
            netRevenue = unitNet * qty;
            estimatedProfit = (unitNet - slot.avgPurchasePrice) * qty;

            slot.quantity = Mathf.Max(0f, slot.quantity - qty);
            if (slot.quantity <= 0.01f) srcList.Remove(slot);

            lord.gold += netRevenue;
            if (estimatedProfit > 0f)
                CampaignStatsTracker.RecordTradeProfit(state, estimatedProfit);
            gs.stock += qty;
            gs.lastTradeVolume += qty;
            market.rollingTurnoverDaily += gs.price * qty;

            KingdomState mk = state.GetKingdom(market.ownerKingdomId);
            if (mk != null && kf != null)
            {
                float taxGold = gs.price * qty * salesTax;
                float tariffGold = gs.price * qty * tariff;
                mk.treasury += taxGold + tariffGold;
                kf.accumulatingTaxRevenue += taxGold;
                kf.accumulatingTariffRevenue += tariffGold;
            }
            return true;
        }

        public static bool TransferCargo(CampaignState state, int fiefId, int goodId, float qty, bool armyToFief, out string reason)
        {
            reason = null;
            if (state?.economy == null || qty <= 0.01f) { reason = "Invalid transfer."; return false; }
            FiefEconomyState fe = state.economy.GetFiefEconomy(fiefId);
            if (fe == null) { reason = "Fief economy not found."; return false; }

            List<WarehouseSlot> src = armyToFief ? state.economy.playerArmyCargo : fe.warehouse;
            List<WarehouseSlot> dst = armyToFief ? fe.warehouse : state.economy.playerArmyCargo;
            WarehouseSlot slot = FindSlot(src, goodId);
            if (slot == null || slot.quantity < qty) { reason = "Not enough units to transfer."; return false; }

            if (!armyToFief)
            {
                float freeCap = Mathf.Max(0f, state.economy.playerCargoCapacity - state.economy.GetPlayerCargoUsed());
                if (qty > freeCap + 0.01f) { reason = $"Insufficient army cargo space ({freeCap:0.#} free)."; return false; }
            }

            float avg = slot.avgPurchasePrice;
            bool contra = slot.isContraband;
            slot.quantity -= qty;
            if (slot.quantity <= 0.01f) src.Remove(slot);
            AddCargoSlot(dst, goodId, qty, avg, contra);
            return true;
        }

        public static void AddCargoSlot(List<WarehouseSlot> list, int goodId, float qty, float unitCost, bool isContraband = false)
        {
            if (list == null || qty <= 0f) return;
            WarehouseSlot slot = FindSlotByOrigin(list, goodId, isContraband);
            if (slot == null)
            {
                list.Add(new WarehouseSlot
                {
                    goodId = goodId,
                    quantity = qty,
                    avgPurchasePrice = unitCost,
                    isContraband = isContraband
                });
                return;
            }
            float newQty = slot.quantity + qty;
            slot.avgPurchasePrice = newQty > 0.001f
                ? (slot.quantity * slot.avgPurchasePrice + qty * unitCost) / newQty
                : unitCost;
            slot.quantity = newQty;
        }

        private static WarehouseSlot FindSlot(List<WarehouseSlot> list, int goodId)
        {
            if (list == null) return null;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] != null && list[i].goodId == goodId)
                    return list[i];
            }
            return null;
        }

        private static WarehouseSlot FindSlotByOrigin(List<WarehouseSlot> list, int goodId, bool isContraband)
        {
            if (list == null) return null;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] != null && list[i].goodId == goodId && list[i].isContraband == isContraband)
                    return list[i];
            }
            return null;
        }
    }
}
