using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    /// <summary>
    /// Fair macro budgeting, peacetime standing army caps, capped debt/currency policy,
    /// and anti-death-spiral insolvency recovery for AI kingdoms.
    /// Zero hidden income multipliers or free armies — only a minimal anti-deadlock floor
    /// strictly after excess troops are stood down and non-essential spending is paused.
    /// </summary>
    public static class KingdomAiEconomy
    {
        public const float EmergencyTreasuryFloor = 50f;
        public const float MaxInflationBeforeSoundMoney = 0.08f;
        public const float MaxInflationForDebasement = 0.12f;
        public const float MaxMoneySupplyForDebasement = 1.35f;
        public const float MaxDebtToAnnualIncomeRatio = 0.45f;
        public const int MinEscortSquadsPerLord = 2;
        public const float DailyUpkeepPerSquadEstimate = 4.0f;

        /// <summary>
        /// Evaluates kingdom & AI-lord finances, updates reserve targets and standing army caps,
        /// enforces anti-hyperinflation policy, manages Steward AI toggling, and triggers
        /// anti-death-spiral recovery when treasury &lt;= 0 with negative net cashflow.
        /// </summary>
        public static void EvaluateMonthlyEconomy(
            CampaignState state,
            CongiaWorldBlueprint world,
            KingdomState kingdom,
            KingdomAiProfile profile,
            bool isAtWar,
            Random rng)
        {
            if (state == null || world == null || kingdom == null || profile == null)
                return;

            List<FiefState> kFiefs = state.GetFiefsOwnedByKingdom(kingdom.id);
            List<LordState> kLords = state.GetLordsInKingdom(kingdom.id);
            int fiefCount = kFiefs.Count;

            // 1. Compute real gross monthly revenue from fiefs (no AI cheats)
            float monthlyCrownTithe = 0f;
            float monthlyGrossRealmIncome = 0f;
            for (int i = 0; i < kFiefs.Count; i++)
            {
                FiefState fs = kFiefs[i];
                if (fs == null || fs.IsOccupied) continue;
                FiefEconomyBreakdown econ = FiefGovernanceSystem.ComputeFiefMonthlyEconomy(state, world, fs);
                monthlyGrossRealmIncome += Math.Max(0f, econ.taxIncome);
                monthlyCrownTithe += Math.Max(0f, econ.crownTithe);
            }

            // Include estimated monthly debt service from active kingdom loans
            float monthlyDebtService = ComputeKingdomMonthlyDebtService(state, kingdom.id);
            float totalActiveDebt = ComputeKingdomActiveDebt(state, kingdom.id);

            // Include ruler's own army upkeep estimate on crown budget
            LordState ruler = state.GetLord(kingdom.rulerLordId);
            float rulerDailyUpkeep = ruler != null && !ruler.isPlayer ? EstimateLordDailyArmyUpkeep(ruler) : 0f;
            float estimatedDailyNet = (monthlyCrownTithe - monthlyDebtService) / Calendar.DaysPerMonth - rulerDailyUpkeep;
            profile.lastEstimatedDailyNet = estimatedDailyNet;

            // 2. Macro reserve target scaled by realm size & government philosophy
            float basePerFief = kingdom.politicalSystem == PoliticalSystemType.MerchantRepublic ? 38f
                : (kingdom.politicalSystem == PoliticalSystemType.ImperialBureaucracy ? 30f
                : (kingdom.politicalSystem == PoliticalSystemType.NomadicClanMeritocracy ? 18f : 24f));
            profile.peacetimeReserveTarget = Math.Max(600f, Math.Min(4500f, 550f + fiefCount * basePerFief));

            // 3. Peacetime standing army cap per lord so upkeep never swallows > ~60% of income
            float sustainableDailyForArmy = Math.Max(MinEscortSquadsPerLord * DailyUpkeepPerSquadEstimate,
                (monthlyGrossRealmIncome / Math.Max(1, kLords.Count)) / Calendar.DaysPerMonth * 0.60f);
            int computedCap = (int)Math.Floor(sustainableDailyForArmy / DailyUpkeepPerSquadEstimate);
            profile.standingArmyCapSquads = Math.Max(MinEscortSquadsPerLord, Math.Min(9, computedCap));

            // 4. Anti-death-spiral check: treasury <= 0 AND negative daily net (or deep ruler insolvency)
            bool rulerInsolvent = ruler != null && !ruler.isPlayer && ruler.gold <= 0f && estimatedDailyNet < 0f;
            bool kingdomInsolvent = kingdom.treasury <= 0f && estimatedDailyNet < 0f;

            if (kingdomInsolvent || rulerInsolvent)
            {
                profile.inInsolvencyRecovery = true;
                profile.insolvencyMonthsCount++;
                profile.posture = KingdomStrategicPosture.Consolidating;
                profile.postureLockedUntilDay = Math.Max(profile.postureLockedUntilDay, state.totalDays + 180);

                ApplyInsolvencyRecovery(state, world, kingdom, profile, kFiefs, kLords, isAtWar);
                return;
            }

            // Exit recovery only when treasury & cashflow are genuinely healthy again
            if (profile.inInsolvencyRecovery)
            {
                float exitTreasury = Math.Max(150f, profile.peacetimeReserveTarget * 0.25f);
                if (kingdom.treasury >= exitTreasury && estimatedDailyNet >= 0f)
                {
                    profile.inInsolvencyRecovery = false;
                    profile.insolvencyMonthsCount = 0;
                }
                else
                {
                    profile.posture = KingdomStrategicPosture.Consolidating;
                    ToggleAiStewards(kFiefs, state, enable: false);
                    RestoreSoundCurrencyIfNeeded(state, kingdom);
                    if (!isAtWar)
                        TrimExcessPeacetimeSquads(state, kingdom, profile, kLords, aggressive: true);
                    return;
                }
            }

            // 5. Healthy economy: manage debt, currency policy, standing cap & Steward AI
            float annualGross = Math.Max(1000f, monthlyCrownTithe * Calendar.MonthsPerYear);
            ManageCurrencyAndDebt(state, kingdom, profile, isAtWar, annualGross, totalActiveDebt);

            if (!isAtWar)
                TrimExcessPeacetimeSquads(state, kingdom, profile, kLords, aggressive: false);

            // Fair resupply: stationed AI armies pay normal uncia market price via LogisticsSystem.BuySupplies
            ResupplyStationedAiArmies(state, world, kLords);

            // Enable Steward AI on AI-owned fiefs only when surplus exceeds reserve target
            bool allowStewardSpending = kingdom.treasury >= profile.peacetimeReserveTarget &&
                                        !profile.inInsolvencyRecovery &&
                                        estimatedDailyNet >= -2f;
            ToggleAiStewards(kFiefs, state, allowStewardSpending);
        }

        private static void ApplyInsolvencyRecovery(
            CampaignState state,
            CongiaWorldBlueprint world,
            KingdomState kingdom,
            KingdomAiProfile profile,
            List<FiefState> kFiefs,
            List<LordState> kLords,
            bool isAtWar)
        {
            // Step 1: Pause non-essential municipal/steward spending on AI fiefs (never player fiefs)
            ToggleAiStewards(kFiefs, state, enable: false);

            // Step 2: Restore non-debased currency so inflation cannot compound insolvency
            RestoreSoundCurrencyIfNeeded(state, kingdom);

            // Step 3: Stand down excess peacetime squads on AI lords until cashflow stabilizes
            TrimExcessPeacetimeSquads(state, kingdom, profile, kLords, aggressive: true);

            // Recompute net after downsizing
            float monthlyTithe = 0f;
            for (int i = 0; i < kFiefs.Count; i++)
            {
                FiefState fs = kFiefs[i];
                if (fs == null || fs.IsOccupied) continue;
                monthlyTithe += Math.Max(0f, FiefGovernanceSystem.ComputeFiefMonthlyEconomy(state, world, fs).crownTithe);
            }
            float monthlyDebt = ComputeKingdomMonthlyDebtService(state, kingdom.id);
            LordState ruler = state.GetLord(kingdom.rulerLordId);
            float rulerUpkeep = ruler != null && !ruler.isPlayer ? EstimateLordDailyArmyUpkeep(ruler) : 0f;
            profile.lastEstimatedDailyNet = (monthlyTithe - monthlyDebt) / Calendar.DaysPerMonth - rulerUpkeep;

            // Step 4: Minimal emergency insolvency floor (ONLY enough to avoid permanent 0-uncia deadlock,
            // never enough to recruit squads or finance offensive wars)
            if (kingdom.treasury <= 0f)
            {
                kingdom.treasury = EmergencyTreasuryFloor;
                profile.emergencyFloorGrantsCount++;
            }
            if (ruler != null && !ruler.isPlayer && ruler.gold <= 0f && !isAtWar)
            {
                ruler.gold = EmergencyTreasuryFloor * 0.5f;
            }
        }

        private static void ManageCurrencyAndDebt(
            CampaignState state,
            KingdomState kingdom,
            KingdomAiProfile profile,
            bool isAtWar,
            float annualGross,
            float totalActiveDebt)
        {
            KingdomFiscalState kf = state.economy != null ? state.economy.GetKingdomFiscal(kingdom.id) : null;

            if (kf != null)
            {
                bool inflationTooHigh = kf.inflationRate >= MaxInflationBeforeSoundMoney ||
                                        kf.moneySupplyIndex >= MaxMoneySupplyForDebasement;

                if (!isAtWar || inflationTooHigh)
                {
                    if (kf.currencyPolicy == CurrencyPolicy.Debased)
                    {
                        RestoreSoundCurrencyIfNeeded(state, kingdom);
                    }
                }
                else if (isAtWar &&
                         kingdom.treasury < 250f &&
                         kf.inflationRate < MaxInflationForDebasement &&
                         kf.moneySupplyIndex < MaxMoneySupplyForDebasement &&
                         kf.currencyPolicy != CurrencyPolicy.Debased)
                {
                    // Capped crisis lever during wartime only
                    FiscalMonetaryEngine.SetKingdomFiscalPolicy(
                        state, kingdom.id,
                        Math.Max(0.05f, Math.Min(0.18f, kf.salesTaxRate)),
                        0.08f,
                        0.10f,
                        0.35f,
                        CurrencyPolicy.Debased,
                        out _);
                    profile.debasementsTriggered++;
                }
            }

            // Measured wartime/crisis loan usage (never runaway debt loops)
            bool hasOverdueLoan = HasOverdueKingdomLoan(state, kingdom.id);
            float maxDebt = annualGross * MaxDebtToAnnualIncomeRatio;
            if (isAtWar && !hasOverdueLoan && kingdom.treasury < 300f && totalActiveDebt + 400f <= maxDebt)
            {
                LordState ruler = state.GetLord(kingdom.rulerLordId);
                if (ruler != null && !ruler.isPlayer)
                {
                    if (BankingAndDebtEngine.TakeLoan(state, kingdom.id, ruler.id, 400f, 12, out LoanState loan, out _) && loan != null)
                    {
                        kingdom.treasury += 400f;
                        ruler.gold = Math.Max(0f, ruler.gold - 400f);
                        profile.loansTaken++;
                    }
                }
            }

            // Early repayment when treasury comfortably exceeds reserve target
            if (!isAtWar && kingdom.treasury > profile.peacetimeReserveTarget * 1.35f && state.economy?.loans != null)
            {
                for (int i = 0; i < state.economy.loans.Count; i++)
                {
                    LoanState loan = state.economy.loans[i];
                    if (loan == null || loan.borrowerKingdomId != kingdom.id || loan.status != LoanStatus.Active)
                        continue;
                    if (loan.remainingBalance <= 0f) continue;
                    float spare = kingdom.treasury - profile.peacetimeReserveTarget * 1.1f;
                    if (spare <= 50f) break;
                    float pay = Math.Min(spare, loan.remainingBalance);
                    if (BankingAndDebtEngine.RepayLoanEarly(state, loan.loanId, pay, out _))
                    {
                        kingdom.treasury -= pay;
                    }
                }
            }
        }

        private static void RestoreSoundCurrencyIfNeeded(CampaignState state, KingdomState kingdom)
        {
            KingdomFiscalState kf = state.economy != null ? state.economy.GetKingdomFiscal(kingdom.id) : null;
            if (kf == null) return;
            if (kf.currencyPolicy == CurrencyPolicy.Debased)
            {
                FiscalMonetaryEngine.SetKingdomFiscalPolicy(
                    state, kingdom.id,
                    Math.Max(0.05f, Math.Min(0.15f, kf.salesTaxRate)),
                    0.06f,
                    0.08f,
                    0.10f,
                    CurrencyPolicy.Sound,
                    out _);
            }
        }

        private static void TrimExcessPeacetimeSquads(
            CampaignState state,
            KingdomState kingdom,
            KingdomAiProfile profile,
            List<LordState> kLords,
            bool aggressive)
        {
            int targetCap = aggressive ? MinEscortSquadsPerLord : profile.standingArmyCapSquads;
            for (int i = 0; i < kLords.Count; i++)
            {
                LordState lord = kLords[i];
                if (lord == null || lord.isPlayer || lord.army == null || lord.army.squads == null)
                    continue;
                if (lord.army.isInSiege) continue;

                // Only downsize aggressively to minimum escort floor during kingdom insolvency recovery.
                // In healthy peacetime, trim only squads strictly above the sustainable standing army cap.
                int capForLord = aggressive ? MinEscortSquadsPerLord : Math.Max(4, targetCap);

                while (lord.army.squads.Count > capForLord)
                {
                    // Remove lowest-HP squad first so veterans stay intact when possible
                    int weakestIdx = 0;
                    float weakestHp = float.MaxValue;
                    for (int s = 0; s < lord.army.squads.Count; s++)
                    {
                        CampaignSquadEntry sq = lord.army.squads[s];
                        float hp = sq != null ? sq.hpRatio : 0f;
                        if (hp < weakestHp)
                        {
                            weakestHp = hp;
                            weakestIdx = s;
                        }
                    }
                    lord.army.squads.RemoveAt(weakestIdx);
                    profile.squadsDisbandedForDebt++;

                    // In non-aggressive mode stop once lord has room or kingdom is solvent
                    if (!aggressive && lord.gold > 250f && lord.army.squads.Count <= targetCap)
                        break;
                }
            }
        }

        private static void ResupplyStationedAiArmies(
            CampaignState state,
            CongiaWorldBlueprint world,
            List<LordState> kLords)
        {
            for (int i = 0; i < kLords.Count; i++)
            {
                LordState lord = kLords[i];
                if (lord == null || lord.isPlayer || lord.army == null) continue;
                if (lord.army.maxSupplies <= 0.1f) continue;
                if (lord.army.supplies >= lord.army.maxSupplies * 0.85f) continue;
                if (lord.gold < 20f) continue;

                if (LogisticsSystem.IsStationedInCity(state, world, lord, out int stationedFiefId))
                {
                    float needed = lord.army.maxSupplies - lord.army.supplies;
                    LogisticsSystem.BuySupplies(state, world, lord.id, stationedFiefId, needed, out _, out _, out _);
                }
            }
        }

        private static void ToggleAiStewards(List<FiefState> kFiefs, CampaignState state, bool enable)
        {
            for (int i = 0; i < kFiefs.Count; i++)
            {
                FiefState fs = kFiefs[i];
                if (fs == null || fs.IsOccupied) continue;
                LordState owner = state.GetLord(fs.ownerLordId);
                if (owner == null || owner.isPlayer) continue;
                fs.stewardAutoManage = enable;
            }
        }

        public static float EstimateLordDailyArmyUpkeep(LordState lord)
        {
            if (lord?.army?.squads == null) return 0f;
            float sum = 0f;
            for (int i = 0; i < lord.army.squads.Count; i++)
            {
                CampaignSquadEntry sq = lord.army.squads[i];
                if (sq == null || sq.hpRatio <= 0.01f) continue;
                sum += DailyUpkeepPerSquadEstimate;
            }
            return sum;
        }

        public static float ComputeKingdomMonthlyDebtService(CampaignState state, int kingdomId)
        {
            if (state?.economy?.loans == null) return 0f;
            float sum = 0f;
            for (int i = 0; i < state.economy.loans.Count; i++)
            {
                LoanState loan = state.economy.loans[i];
                if (loan == null || loan.borrowerKingdomId != kingdomId || loan.status != LoanStatus.Active)
                    continue;
                if (loan.monthlyPayment > 0f)
                    sum += loan.monthlyPayment;
                else
                    sum += loan.remainingBalance / Math.Max(1, loan.monthsRemaining);
            }
            return sum;
        }

        public static float ComputeKingdomActiveDebt(CampaignState state, int kingdomId)
        {
            if (state?.economy?.loans == null) return 0f;
            float sum = 0f;
            for (int i = 0; i < state.economy.loans.Count; i++)
            {
                LoanState loan = state.economy.loans[i];
                if (loan == null || loan.borrowerKingdomId != kingdomId || loan.status != LoanStatus.Active)
                    continue;
                sum += Math.Max(0f, loan.remainingBalance);
            }
            return sum;
        }

        private static bool HasOverdueKingdomLoan(CampaignState state, int kingdomId)
        {
            if (state?.economy?.loans == null) return false;
            for (int i = 0; i < state.economy.loans.Count; i++)
            {
                LoanState loan = state.economy.loans[i];
                if (loan != null && loan.borrowerKingdomId == kingdomId &&
                    (loan.status == LoanStatus.Defaulted || loan.missedPayments > 0))
                {
                    return true;
                }
            }
            return false;
        }
    }
}
