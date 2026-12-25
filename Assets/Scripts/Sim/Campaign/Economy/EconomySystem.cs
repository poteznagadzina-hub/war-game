using UnityEngine;

namespace WarGame.Campaign
{
    /// <summary>
    /// Top-level coordinator for Congia's living economy system.
    /// Called from CampaignSimulation daily/monthly ticks and exposes soft real-goods
    /// coupling queries for construction, recruitment, and army upkeep.
    /// </summary>
    public static class EconomySystem
    {
        public static void EnsureInitialized(CampaignState state, CongiaWorldBlueprint world, System.Random rng = null)
        {
            if (state == null || world == null) return;
            if (state.economy == null || !state.economy.initialized || state.economy.markets == null || state.economy.markets.Count == 0)
            {
                EconomyInitializer.Initialize(world, state, rng ?? new System.Random(state.seed ^ 0x2F41));
            }
        }

        public static void DailyTick(CampaignState state, CongiaWorldBlueprint world, System.Random rng)
        {
            if (state == null || world == null) return;
            EnsureInitialized(state, world, rng);

            WorldShockEngine.DailyTick(state, world);
            ProductionEngine.DailyTick(state, world);
            PopulationDemandEngine.DailyTick(state, world);
            TradeFlowEngine.DailyTick(state, world);
            CaravanSystem.DailyTick(state, world, rng);
            MarketPricingEngine.DailyTick(state, world);
            FiscalMonetaryEngine.DailyTick(state, world);
        }

        public static void MonthlyTick(CampaignState state, CongiaWorldBlueprint world)
        {
            if (state?.economy == null || !state.economy.initialized) return;
            FiscalMonetaryEngine.MonthlyTick(state, world);
            BankingAndDebtEngine.MonthlyTick(state);
        }

        /// <summary>
        /// Soft goods coupling for building construction: queries local market Wood/Stone/Clay/Iron/Tools
        /// prices and gently drains stock. Never hard-locks the player if stock hits 0.
        /// </summary>
        public static float ApplyConstructionMarketCostAndDrain(
            CampaignState state,
            CongiaWorldBlueprint world,
            int fiefId,
            BuildingType type,
            bool consumeStock)
        {
            if (state?.economy == null || !state.economy.initialized || world == null) return 1f;
            int[] mats = type == BuildingType.HarborWharf ? new[] { 1, 2, 48, 32 } :
                         type == BuildingType.Fortifications ? new[] { 2, 1, 4, 58 } :
                         new[] { 1, 2, 41, 58 };

            float idxSum = 0f;
            int count = 0;
            CongiaFiefDef fDef = world.GetFief(fiefId);
            MarketState market = fDef != null ? state.economy.GetMarket(fDef.marketId) : null;
            if (market == null) return 1f;

            for (int i = 0; i < mats.Length; i++)
            {
                MarketGoodState gs = market.GetGood(mats[i]);
                if (gs == null) continue;
                float ratio = Mathf.Clamp(gs.price / Mathf.Max(0.25f, gs.baseValue), 0.7f, 1.85f);
                // Scarcity surcharge (never blocks building)
                if (gs.stock < 2f) ratio += 0.12f;
                idxSum += ratio;
                count++;
                if (consumeStock)
                    gs.stock = Mathf.Max(0f, gs.stock - 2.0f);
            }
            return count > 0 ? Mathf.Clamp(idxSum / count, 0.78f, 1.75f) : 1f;
        }

        /// <summary>
        /// Soft goods coupling for squad recruitment: queries local Arms/Leather/Cloth/Horses/Boots
        /// prices and gently drains stock when recruiting.
        /// </summary>
        public static float ApplyRecruitmentMarketCostAndDrain(
            CampaignState state,
            CongiaWorldBlueprint world,
            int fiefId,
            UnitType unitType,
            bool consumeStock)
        {
            if (state?.economy == null || !state.economy.initialized || world == null) return 1f;
            int[] gear = unitType == UnitType.Cavalry ? new[] { 18, 55, 59, 43 } :
                         unitType == UnitType.Archers ? new[] { 1, 43, 44, 54 } :
                         new[] { 59, 43, 44, 54 };

            CongiaFiefDef fDef = world.GetFief(fiefId);
            MarketState market = fDef != null ? state.economy.GetMarket(fDef.marketId) : null;
            if (market == null) return 1f;

            float idxSum = 0f;
            int count = 0;
            for (int i = 0; i < gear.Length; i++)
            {
                MarketGoodState gs = market.GetGood(gear[i]);
                if (gs == null) continue;
                float ratio = Mathf.Clamp(gs.price / Mathf.Max(0.25f, gs.baseValue), 0.72f, 1.85f);
                if (gs.stock < 1.5f) ratio += 0.10f;
                idxSum += ratio;
                count++;
                if (consumeStock)
                    gs.stock = Mathf.Max(0f, gs.stock - 1.2f);
            }
            return count > 0 ? Mathf.Clamp(idxSum / count, 0.80f, 1.70f) : 1f;
        }

        public static float GetArmyUpkeepPriceMultiplier(CampaignState state, CongiaWorldBlueprint world, int fiefId)
        {
            if (state?.economy == null || !state.economy.initialized || world == null) return 1f;
            float foodIdx = MarketPricingEngine.GetCategoryPriceIndex(state, world, fiefId, StrategicGoodCategory.Food);
            float supIdx = MarketPricingEngine.GetCategoryPriceIndex(state, world, fiefId, StrategicGoodCategory.Supply);
            return Mathf.Clamp(foodIdx * 0.6f + supIdx * 0.4f, 0.75f, 1.95f);
        }

        /// <summary>
        /// Queries and optionally consumes stock across all goods matching a StrategicGoodCategory
        /// in the fief's regional market. Used for strict founding requirements (Construction &amp; Luxury).
        /// </summary>
        public static bool TryConsumeCategoryGoods(
            CampaignState state,
            CongiaWorldBlueprint world,
            int fiefId,
            StrategicGoodCategory category,
            float requiredQty,
            bool commit,
            out float avgPriceRatio,
            out float totalAvailable)
        {
            avgPriceRatio = 1f;
            totalAvailable = 0f;
            if (state?.economy == null || !state.economy.initialized || world == null) return false;
            CongiaFiefDef fDef = world.GetFief(fiefId);
            MarketState market = fDef != null ? state.economy.GetMarket(fDef.marketId) : null;
            if (market?.goods == null) return false;

            float ratioSum = 0f;
            int ratioCount = 0;
            for (int i = 0; i < market.goods.Count; i++)
            {
                MarketGoodState gs = market.goods[i];
                if (gs == null || gs.stock <= 0f) continue;
                CongiaGoodDef gDef = world.GetGood(gs.goodId);
                if (gDef == null || gDef.GetCategory() != category) continue;
                totalAvailable += gs.stock;
                ratioSum += Mathf.Clamp(gs.price / Mathf.Max(0.25f, gs.baseValue), 0.7f, 2.0f);
                ratioCount++;
            }

            if (ratioCount > 0) avgPriceRatio = ratioSum / ratioCount;
            if (totalAvailable + 0.001f < requiredQty) return false;
            if (!commit) return true;

            float rem = requiredQty;
            for (int i = 0; i < market.goods.Count && rem > 0.001f; i++)
            {
                MarketGoodState gs = market.goods[i];
                if (gs == null || gs.stock <= 0f) continue;
                CongiaGoodDef gDef = world.GetGood(gs.goodId);
                if (gDef == null || gDef.GetCategory() != category) continue;
                float take = Mathf.Min(rem, gs.stock);
                gs.stock = Mathf.Max(0f, gs.stock - take);
                rem -= take;
            }
            return true;
        }

        /// <summary>
        /// Lists StrategicGoodCategory.Luxury goods stored in player army cargo or player-owned fief warehouses.
        /// </summary>
        public static System.Collections.Generic.List<LuxuryGiftOption> GetAvailableLuxurySlots(
            CampaignState state,
            CongiaWorldBlueprint world,
            int lordId)
        {
            var list = new System.Collections.Generic.List<LuxuryGiftOption>();
            if (state?.economy == null || world == null) return list;

            if (state.economy.playerArmyCargo != null)
            {
                for (int i = 0; i < state.economy.playerArmyCargo.Count; i++)
                {
                    WarehouseSlot slot = state.economy.playerArmyCargo[i];
                    if (slot == null || slot.quantity < 0.99f) continue;
                    CongiaGoodDef gd = world.GetGood(slot.goodId);
                    if (gd == null || gd.GetCategory() != StrategicGoodCategory.Luxury) continue;
                    list.Add(new LuxuryGiftOption
                    {
                        goodId = slot.goodId,
                        goodName = gd.name,
                        availableQty = slot.quantity,
                        baseValue = gd.baseValue,
                        fromArmyCargo = true,
                        sourceFiefId = -1,
                        sourceLabel = slot.isContraband ? "Army Cargo (Contraband)" : "Army Cargo",
                        isContraband = slot.isContraband
                    });
                }
            }

            if (state.fiefs != null && lordId > 0)
            {
                for (int f = 0; f < state.fiefs.Count; f++)
                {
                    FiefState fs = state.fiefs[f];
                    if (fs == null || fs.ownerLordId != lordId) continue;
                    FiefEconomyState fe = state.economy.GetFiefEconomy(fs.fiefId);
                    if (fe?.warehouse == null) continue;
                    CongiaFiefDef fDef = world.GetFief(fs.fiefId);
                    string fName = fDef != null ? fDef.DisplayName : $"Fief #{fs.fiefId}";
                    for (int i = 0; i < fe.warehouse.Count; i++)
                    {
                        WarehouseSlot slot = fe.warehouse[i];
                        if (slot == null || slot.quantity < 0.99f) continue;
                        CongiaGoodDef gd = world.GetGood(slot.goodId);
                        if (gd == null || gd.GetCategory() != StrategicGoodCategory.Luxury) continue;
                        list.Add(new LuxuryGiftOption
                        {
                            goodId = slot.goodId,
                            goodName = gd.name,
                            availableQty = slot.quantity,
                            baseValue = gd.baseValue,
                            fromArmyCargo = false,
                            sourceFiefId = fs.fiefId,
                            sourceLabel = slot.isContraband ? $"{fName} Warehouse (Contraband)" : $"{fName} Warehouse",
                            isContraband = slot.isContraband
                        });
                    }
                }
            }
            return list;
        }

        /// <summary>
        /// Consumes StrategicGoodCategory.Luxury goods from player army cargo or an owned fief warehouse for courtship gifts.
        /// Rejects non-luxury goods and insufficient quantity.
        /// </summary>
        public static bool TryConsumeLuxuryGoodForGift(
            CampaignState state,
            CongiaWorldBlueprint world,
            int lordId,
            int goodId,
            float qty,
            bool fromArmyCargo,
            int sourceFiefId,
            out CongiaGoodDef goodDef,
            out string reason)
        {
            return TryConsumeLuxuryGoodForGift(
                state, world, lordId, goodId, qty, fromArmyCargo, sourceFiefId,
                out goodDef, out _, out reason);
        }

        public static bool TryConsumeLuxuryGoodForGift(
            CampaignState state,
            CongiaWorldBlueprint world,
            int lordId,
            int goodId,
            float qty,
            bool fromArmyCargo,
            int sourceFiefId,
            out CongiaGoodDef goodDef,
            out bool consumedContraband,
            out string reason)
        {
            goodDef = null;
            consumedContraband = false;
            reason = null;
            if (state?.economy == null || world == null)
            {
                reason = "Economy state unavailable.";
                return false;
            }
            if (qty <= 0f)
            {
                reason = "Gift quantity must be positive.";
                return false;
            }
            goodDef = world.GetGood(goodId);
            if (goodDef == null || goodDef.GetCategory() != StrategicGoodCategory.Luxury)
            {
                reason = "Only Luxury trade goods can be offered as courtship gifts.";
                return false;
            }

            System.Collections.Generic.List<WarehouseSlot> src;
            if (fromArmyCargo)
            {
                src = state.economy.playerArmyCargo;
            }
            else
            {
                FiefState fs = state.GetFief(sourceFiefId);
                if (fs == null || (lordId > 0 && fs.ownerLordId != lordId))
                {
                    reason = "Source warehouse fief is not owned by your house.";
                    return false;
                }
                FiefEconomyState fe = state.economy.GetFiefEconomy(sourceFiefId);
                src = fe?.warehouse;
            }
            if (src == null)
            {
                reason = "Source inventory unavailable.";
                return false;
            }

            WarehouseSlot slot = null;
            for (int i = 0; i < src.Count; i++)
            {
                if (src[i] != null && src[i].goodId == goodId && src[i].quantity + 0.001f >= qty)
                {
                    // Prefer legitimate goods first if both exist
                    if (!src[i].isContraband) { slot = src[i]; break; }
                    if (slot == null) slot = src[i];
                }
            }
            if (slot == null)
            {
                reason = $"Not enough {goodDef.name} in {(fromArmyCargo ? "army cargo" : "warehouse")} (need {qty:0.#}).";
                return false;
            }

            consumedContraband = slot.isContraband;
            slot.quantity = Mathf.Max(0f, slot.quantity - qty);
            if (slot.quantity <= 0.01f) src.Remove(slot);
            return true;
        }

        /// <summary>
        /// Charges a flat tournament entry fee (zero betting/wagering).
        /// </summary>
        public static bool ChargeTournamentEntryFee(CampaignState state, int lordId, float entryFee, out string reason)
        {
            reason = null;
            LordState lord = state?.GetLord(lordId);
            if (lord == null)
            {
                reason = "House treasury unavailable.";
                return false;
            }
            float safeFee = Mathf.Max(0f, entryFee);
            if (lord.gold + 0.001f < safeFee)
            {
                reason = $"Requires {safeFee:0} uncia tournament entry fee (have {lord.gold:0}).";
                return false;
            }
            lord.gold -= safeFee;
            if (lord.isPlayer && safeFee > 0f)
                CampaignStatsTracker.RecordTournamentFee(state, safeFee, $"Paid {safeFee:0}u tournament entry fee.");
            return true;
        }

        /// <summary>
        /// Pays out fixed tournament prize pool + optional Merchant Civic sponsor bonus (zero betting).
        /// </summary>
        public static void AwardTournamentPrize(
            CampaignState state,
            int lordId,
            float fixedPrizeGold,
            float merchantSponsorBonusGold,
            float renownBonus,
            float influenceBonus,
            float meritBonus)
        {
            LordState lord = state?.GetLord(lordId);
            if (lord == null) return;
            float totalGold = Mathf.Max(0f, fixedPrizeGold) + Mathf.Max(0f, merchantSponsorBonusGold);
            lord.gold += totalGold;
            if (lord.isPlayer && totalGold > 0f)
                CampaignStatsTracker.RecordTournamentPrize(state, totalGold, $"Won {totalGold:0}u tournament purse.");
            lord.renown += Mathf.Max(0f, renownBonus);
            lord.influence += Mathf.Max(0f, influenceBonus);
            lord.imperialMerit += Mathf.Max(0f, meritBonus);
        }
    }
}
