using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    public static partial class DiplomacyTradeSystem
    {
        // =========================================================================
        // 4. TWO-TIER TRADE DEALS (KINGDOM PACTS/TARIFFS + LORD TRADE CHARTERS)
        // =========================================================================

        public static bool SignKingdomTradePact(CampaignState state, int kingdomA, int kingdomB, out string reason)
        {
            reason = null;
            if (state == null || kingdomA <= 0 || kingdomB <= 0 || kingdomA == kingdomB)
            {
                reason = "Invalid kingdoms for trade pact.";
                return false;
            }

            KingdomState ka = state.GetKingdom(kingdomA);
            KingdomState kb = state.GetKingdom(kingdomB);
            if (ka == null || kb == null)
            {
                reason = "Kingdom not found.";
                return false;
            }

            if (AreAtWar(state, kingdomA, kingdomB))
            {
                reason = $"Cannot sign a trade pact while {ka.name} and {kb.name} are at war.";
                return false;
            }

            ka.SetTariff(kingdomB, 0f, false);
            kb.SetTariff(kingdomA, 0f, false);

            KingdomTradeDeal deal = GetOrCreateTradeDeal(state, kingdomA, kingdomB);
            deal.isTradePact = true;
            deal.isEmbargo = false;
            deal.tariffRate = 0f;
            deal.expiresOnDay = -1;

            // Improve diplomatic relation toward Friendly (preserve Ally/Suzerain/Vassal)
            DiplomaticStance current = GetRelation(state, kingdomA, kingdomB);
            if (current == DiplomaticStance.Rival ||
                current == DiplomaticStance.Suspicion ||
                current == DiplomaticStance.Neutral)
            {
                SetRelation(state, kingdomA, kingdomB, DiplomaticStance.Friendly);
            }
            ka.AdjustOpinion(kingdomB, 20);
            kb.AdjustOpinion(kingdomA, 20);

            reason = $"Kingdom Trade Pact signed between {ka.name} and {kb.name} (0% tariff).";
            state.AddLog("Trade", reason, ka.capitalFiefId);
            return true;
        }

        public static bool SignRecruitmentDeal(CampaignState state, int kingdomA, int kingdomB, out string reason)
        {
            reason = null;
            if (state == null || kingdomA <= 0 || kingdomB <= 0 || kingdomA == kingdomB)
            {
                reason = "Invalid kingdoms for recruitment deal.";
                return false;
            }

            KingdomState ka = state.GetKingdom(kingdomA);
            KingdomState kb = state.GetKingdom(kingdomB);
            if (ka == null || kb == null)
            {
                reason = "Kingdom not found.";
                return false;
            }

            if (AreAtWar(state, kingdomA, kingdomB))
            {
                reason = $"Cannot sign a recruitment deal while {ka.name} and {kb.name} are at war.";
                return false;
            }

            if (HasActiveEmbargo(state, kingdomA, kingdomB))
            {
                reason = $"Cannot sign a recruitment deal while an embargo stands between {ka.name} and {kb.name}.";
                return false;
            }

            DiplomaticStance stance = GetRelation(state, kingdomA, kingdomB);
            if (stance == DiplomaticStance.War || stance == DiplomaticStance.Rival || stance == DiplomaticStance.Suspicion)
            {
                reason = $"Cannot sign a recruitment deal with hostile relations ({stance}) between {ka.name} and {kb.name}.";
                return false;
            }

            KingdomTradeDeal deal = GetOrCreateTradeDeal(state, kingdomA, kingdomB);
            deal.isRecruitmentPact = true;
            deal.recruitmentRoyaltyRate = DefaultRecruitmentRoyaltyRate;
            deal.expiresOnDay = -1;

            reason = $"Recruitment Deal signed between {ka.name} and {kb.name} ({Math.Round(DefaultRecruitmentRoyaltyRate * 100f)}% royalty per recruit).";
            state.AddLog("Diplomacy", reason, ka.capitalFiefId);
            return true;
        }

        public static bool CancelRecruitmentDeal(CampaignState state, int kingdomA, int kingdomB, out string reason)
        {
            reason = null;
            if (state == null || kingdomA <= 0 || kingdomB <= 0 || kingdomA == kingdomB)
            {
                reason = "Invalid kingdoms for recruitment deal.";
                return false;
            }

            KingdomState ka = state.GetKingdom(kingdomA);
            KingdomState kb = state.GetKingdom(kingdomB);
            KingdomTradeDeal deal = state.GetTradeDeal(kingdomA, kingdomB);
            if (deal == null || !deal.isRecruitmentPact)
            {
                reason = "No active recruitment deal to cancel.";
                return false;
            }

            deal.isRecruitmentPact = false;
            deal.recruitmentRoyaltyRate = 0f;

            string aName = ka != null ? ka.name : $"Kingdom #{kingdomA}";
            string bName = kb != null ? kb.name : $"Kingdom #{kingdomB}";
            reason = $"Recruitment Deal cancelled between {aName} and {bName}. Previously recruited squads retain their specialties.";
            state.AddLog("Diplomacy", reason, ka != null ? ka.capitalFiefId : -1);
            return true;
        }

        public static bool SetKingdomTariff(
            CampaignState state,
            int fromKingdomId,
            int targetKingdomId,
            float rate,
            bool embargo,
            out string reason)
        {
            reason = null;
            if (state == null || fromKingdomId <= 0 || targetKingdomId <= 0 || fromKingdomId == targetKingdomId)
            {
                reason = "Invalid kingdoms for tariff policy.";
                return false;
            }

            KingdomState kFrom = state.GetKingdom(fromKingdomId);
            KingdomState kTarget = state.GetKingdom(targetKingdomId);
            if (kFrom == null || kTarget == null)
            {
                reason = "Kingdom not found.";
                return false;
            }

            if (!embargo && AreAtWar(state, fromKingdomId, targetKingdomId))
            {
                reason = "Cannot lift trade embargo while kingdoms are at war.";
                return false;
            }

            float clampedRate = embargo ? 1.0f : ClampFloat(rate, 0f, 1f);
            kFrom.SetTariff(targetKingdomId, clampedRate, embargo);

            KingdomTradeDeal deal = GetOrCreateTradeDeal(state, fromKingdomId, targetKingdomId);
            if (embargo)
            {
                deal.isEmbargo = true;
                deal.isTradePact = false;
                deal.isRecruitmentPact = false;
                deal.recruitmentRoyaltyRate = 0f;
                deal.tariffRate = 1.0f;
                deal.expiresOnDay = -1;

                int canceled = CancelChartersBetweenKingdoms(state, fromKingdomId, targetKingdomId);
                kFrom.AdjustOpinion(targetKingdomId, -15);
                kTarget.AdjustOpinion(fromKingdomId, -15);

                reason = $"{kFrom.name} imposed a Trade Embargo on {kTarget.name}" +
                         (canceled > 0 ? $" ({canceled} trade charter(s) canceled)." : ".");
                state.AddLog("Trade", reason, kFrom.capitalFiefId);
            }
            else
            {
                KingdomTariffEntry reverse = kTarget.GetTariff(fromKingdomId);
                bool reverseEmbargo = reverse != null && reverse.embargo;
                deal.isEmbargo = reverseEmbargo;

                if (clampedRate > 0.001f)
                {
                    deal.isTradePact = false;
                }

                float otherRate = reverse != null ? reverse.rate : clampedRate;
                deal.tariffRate = reverseEmbargo ? 1.0f : ClampFloat((clampedRate + otherRate) * 0.5f, 0f, 1f);

                reason = $"{kFrom.name} set tariff on {kTarget.name} to {Math.Round(clampedRate * 100f)}%.";
                state.AddLog("Trade", reason, kFrom.capitalFiefId);
            }

            return true;
        }

        public static float EstimateCharterProfit(
            CampaignState state,
            CongiaWorldBlueprint world,
            int sourceFiefId,
            int targetMarketId,
            int goodId,
            out float tariffRate,
            out bool blocked,
            out string blockReason)
        {
            tariffRate = 0f;
            blocked = false;
            blockReason = null;

            if (state == null || world == null)
            {
                blocked = true;
                blockReason = "Campaign world unavailable.";
                return 0f;
            }

            FiefState srcFief = state.GetFief(sourceFiefId);
            CongiaFiefDef srcDef = world.GetFief(sourceFiefId);
            if (srcFief == null || srcDef == null)
            {
                blocked = true;
                blockReason = "Invalid source fief.";
                return 0f;
            }

            CongiaMarketDef targetMarket = world.GetMarket(targetMarketId);
            if (targetMarket == null)
            {
                blocked = true;
                blockReason = "Invalid target market.";
                return 0f;
            }

            CongiaGoodDef good = world.GetGood(goodId);
            if (good == null)
            {
                blocked = true;
                blockReason = "Invalid trade good.";
                return 0f;
            }

            if (srcFief.IsOccupied || (srcFief.siege != null && srcFief.siege.active))
            {
                blocked = true;
                blockReason = "Source fief is occupied or under siege.";
                return 0f;
            }

            FiefState marketFief = state.GetFief(targetMarket.centerFiefId);
            CongiaFiefDef marketDef = world.GetFief(targetMarket.centerFiefId);
            if (marketFief == null || marketDef == null)
            {
                blocked = true;
                blockReason = "Target market settlement unavailable.";
                return 0f;
            }

            if (marketFief.siege != null && marketFief.siege.active)
            {
                blocked = true;
                blockReason = $"{targetMarket.name} is currently under siege.";
                return 0f;
            }

            int sourceKingdomId = srcFief.EffectiveControllerKingdomId;
            int targetKingdomId = marketFief.EffectiveControllerKingdomId;

            tariffRate = GetEffectiveTariff(state, sourceKingdomId, targetKingdomId, out bool isEmbargoed);
            if (isEmbargoed)
            {
                blocked = true;
                blockReason = AreAtWar(state, sourceKingdomId, targetKingdomId)
                    ? "Trade blocked by active war."
                    : "Trade blocked by Kingdom Embargo.";
                return 0f;
            }

            // Live Congia market prices (falls back cleanly to static JSON if economy uninitialized)
            float baseVal = Math.Max(1.0f, good.baseValue);
            float destPrice;
            float localPrice;
            if (state.economy != null && state.economy.initialized)
            {
                destPrice = MarketPricingEngine.GetLocalGoodPrice(state, world, targetMarket.centerFiefId, goodId);
                localPrice = MarketPricingEngine.GetLocalGoodPrice(state, world, sourceFiefId, goodId);
            }
            else
            {
                MarketGoodPrice destPriceEntry = targetMarket.GetGoodPrice(goodId);
                destPrice = (destPriceEntry != null && destPriceEntry.price > 0f) ? destPriceEntry.price : baseVal;
                CongiaMarketDef localMarket = world.GetMarket(srcDef.marketId);
                MarketGoodPrice localPriceEntry = localMarket != null ? localMarket.GetGoodPrice(goodId) : null;
                localPrice = (localPriceEntry != null && localPriceEntry.price > 0f) ? localPriceEntry.price : baseVal * 0.85f;
            }

            float priceRatio = ClampFloat(destPrice / baseVal, 0.35f, 3.5f);
            float arbitrageSpread = Math.Max(0f, destPrice - localPrice * 0.85f);

            float baseRevenue = (18f + (float)Math.Sqrt(baseVal) * 9.5f) * (0.65f + 0.55f * priceRatio)
                                + arbitrageSpread * 2.4f;

            // Local production specialization bonus
            bool isLocalGood = ContainsInt(srcDef.localGoodIds, goodId);
            float specialtyMult = isLocalGood ? 1.25f : 0.72f;

            // Distance factor between sourceFief and market centerFief
            float dist = world.DistanceBetweenFiefs(sourceFiefId, targetMarket.centerFiefId);
            float distMult = ClampFloat(0.85f + Math.Min(dist, 80f) * 0.0085f - Math.Max(0f, dist - 95f) * 0.0025f, 0.75f, 1.65f);

            // Building bonuses (ResourceWorkshop, MarketHall, HarborWharf, PavedRoads)
            FiefBuildingBonuses srcBonuses = BuildingDatabase.ComputeFiefBuildingBonuses(srcFief);
            float destMarketHallBonus = marketFief.GetBuildingLevel(BuildingType.MarketHall) * 0.08f;
            float buildingMult = 1.0f + srcBonuses.tradeBonusPct + destMarketHallBonus;

            // Combined prosperity factor
            float avgProsperity = (ClampFloat(srcFief.prosperity, 0f, 100f) + ClampFloat(marketFief.prosperity, 0f, 100f)) * 0.5f;
            float prosperityMult = 0.80f + (avgProsperity / 100f) * 0.45f;

            // Political system & strategic category multipliers
            float realmMult = 1.0f;
            KingdomState srcKingdom = state.GetKingdom(sourceKingdomId);
            if (srcKingdom != null && srcKingdom.politicalSystem == PoliticalSystemType.MerchantRepublic)
                realmMult *= 1.20f;

            StrategicGoodCategory category = good.GetCategory();
            if (category == StrategicGoodCategory.Luxury)
                realmMult *= 1.25f;
            if (category == StrategicGoodCategory.Naval && srcFief.HasBuilding(BuildingType.HarborWharf))
                realmMult *= 1.20f;

            float grossProfit = baseRevenue * specialtyMult * distMult * buildingMult * prosperityMult * realmMult;
            float netProfit = grossProfit * Math.Max(0f, 1f - tariffRate);

            return (float)Math.Round(Math.Max(0f, netProfit), 1);
        }

        public static int GetMaxChartersForLord(CampaignState state, int lordId)
        {
            if (state == null || lordId <= 0) return 2;
            LordState lord = state.GetLord(lordId);
            if (lord == null) return 2;

            int rankBase;
            switch (lord.rank)
            {
                case NobleRank.Baron: rankBase = 2; break;
                case NobleRank.Count: rankBase = 3; break;
                case NobleRank.Duke: rankBase = 4; break;
                case NobleRank.GrandDuke: rankBase = 5; break;
                case NobleRank.Sovereign: rankBase = 6; break;
                default: rankBase = 2; break;
            }

            int ownedCount = state.GetFiefsOwnedByLord(lordId).Count;
            int fiefBonus = ownedCount / 3;

            KingdomState k = state.GetKingdom(lord.kingdomId);
            int republicBonus = (k != null && k.politicalSystem == PoliticalSystemType.MerchantRepublic) ? 1 : 0;

            return Math.Min(10, rankBase + fiefBonus + republicBonus);
        }

        public static List<LordTradeCharter> GetActiveChartersForLord(CampaignState state, int lordId)
        {
            var result = new List<LordTradeCharter>();
            if (state == null || state.tradeCharters == null || lordId <= 0) return result;

            for (int i = 0; i < state.tradeCharters.Count; i++)
            {
                LordTradeCharter c = state.tradeCharters[i];
                if (c != null && c.isActive && c.lordId == lordId)
                    result.Add(c);
            }
            return result;
        }

        public static bool CreateTradeCharter(
            CampaignState state,
            CongiaWorldBlueprint world,
            int lordId,
            int sourceFiefId,
            int targetMarketId,
            int goodId,
            out LordTradeCharter charter,
            out string reason)
        {
            charter = null;
            reason = null;

            if (state == null || world == null)
            {
                reason = "Campaign world unavailable.";
                return false;
            }

            LordState lord = state.GetLord(lordId);
            if (lord == null)
            {
                reason = "Lord not found.";
                return false;
            }

            FiefState srcFief = state.GetFief(sourceFiefId);
            CongiaFiefDef srcDef = world.GetFief(sourceFiefId);
            if (srcFief == null || srcDef == null)
            {
                reason = "Source fief not found.";
                return false;
            }

            if (srcFief.ownerLordId != lordId)
            {
                reason = "You can only establish trade charters from fiefs you own.";
                return false;
            }

            CongiaMarketDef market = world.GetMarket(targetMarketId);
            CongiaGoodDef good = world.GetGood(goodId);
            if (market == null || good == null)
            {
                reason = "Invalid target market or trade good.";
                return false;
            }

            // Enforce active charter cap by rank + fief count
            List<LordTradeCharter> active = GetActiveChartersForLord(state, lordId);
            int cap = GetMaxChartersForLord(state, lordId);
            if (active.Count >= cap)
            {
                reason = $"Trade charter limit reached ({active.Count}/{cap}). Raise rank or expand your domain for more slots.";
                return false;
            }

            // Reject exact duplicate route
            for (int i = 0; i < active.Count; i++)
            {
                LordTradeCharter c = active[i];
                if (c.sourceFiefId == sourceFiefId && c.targetMarketId == targetMarketId && c.goodId == goodId)
                {
                    reason = "An active trade charter already operates on this exact route and good.";
                    return false;
                }
            }

            float profit = EstimateCharterProfit(state, world, sourceFiefId, targetMarketId, goodId, out float tariffRate, out bool blocked, out string blockReason);
            if (blocked)
            {
                reason = string.IsNullOrEmpty(blockReason) ? "Trade route is blocked." : blockReason;
                return false;
            }

            if (lord.gold < CharterSetupFee)
            {
                reason = $"Requires {CharterSetupFee:F0} uncia to establish a trade charter (have {(int)lord.gold}).";
                return false;
            }

            lord.gold -= CharterSetupFee;

            FiefState marketFief = state.GetFief(market.centerFiefId);
            int targetKingdomId = marketFief != null ? marketFief.EffectiveControllerKingdomId : -1;

            charter = new LordTradeCharter
            {
                charterId = state.AllocateId(),
                lordId = lordId,
                sourceFiefId = sourceFiefId,
                targetMarketId = targetMarketId,
                targetKingdomId = targetKingdomId,
                goodId = goodId,
                monthlyProfitEstimate = profit,
                strategicCategory = good.GetCategory(),
                isActive = true
            };

            if (state.tradeCharters == null) state.tradeCharters = new List<LordTradeCharter>();
            state.tradeCharters.Add(charter);

            reason = $"Established {good.name} charter from {srcDef.DisplayName} to {market.name} (~{profit:F1} uncia/mo, {Math.Round(tariffRate * 100f)}% tariff).";
            if (lord.isPlayer)
            {
                state.AddLog("Trade", reason, sourceFiefId);
            }
            return true;
        }

        public static bool CancelTradeCharter(CampaignState state, int lordId, int charterId)
        {
            if (state == null || state.tradeCharters == null || charterId <= 0)
                return false;

            for (int i = 0; i < state.tradeCharters.Count; i++)
            {
                LordTradeCharter c = state.tradeCharters[i];
                if (c != null && c.isActive && c.charterId == charterId && (lordId <= 0 || c.lordId == lordId))
                {
                    c.isActive = false;
                    return true;
                }
            }
            return false;
        }

        public static int CancelChartersBetweenKingdoms(CampaignState state, int kingdomA, int kingdomB)
        {
            if (state == null || state.tradeCharters == null || kingdomA <= 0 || kingdomB <= 0 || kingdomA == kingdomB)
                return 0;

            int canceled = 0;
            for (int i = 0; i < state.tradeCharters.Count; i++)
            {
                LordTradeCharter c = state.tradeCharters[i];
                if (c == null || !c.isActive) continue;

                FiefState src = state.GetFief(c.sourceFiefId);
                int srcKingdom = src != null ? src.EffectiveControllerKingdomId : -1;
                int dstKingdom = c.targetKingdomId;

                if ((srcKingdom == kingdomA && dstKingdom == kingdomB) ||
                    (srcKingdom == kingdomB && dstKingdom == kingdomA))
                {
                    c.isActive = false;
                    c.monthlyProfitEstimate = 0f;
                    canceled++;
                }
            }
            return canceled;
        }

    }
}
