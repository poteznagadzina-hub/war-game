using UnityEngine;

namespace WarGame.Campaign
{
    /// <summary>
    /// Merchant Guild and Royal Banking loans: credit limit calculation, loan issuance,
    /// monthly amortization payments, early payoff, credit rating, and default handling.
    /// </summary>
    public static class BankingAndDebtEngine
    {
        private static readonly string[] LenderNames =
        {
            "Order of the Golden Scales",
            "Congian Merchant Guild",
            "Harbor Bankers Consortium",
            "Silver Vault of Maidenrill"
        };

        public static float GetCreditLimit(CampaignState state, int kingdomId, int lordId)
        {
            if (state?.economy == null) return 0f;
            KingdomFiscalState kf = state.economy.GetKingdomFiscal(kingdomId);
            float ratingFactor = kf != null ? Mathf.Clamp(kf.creditRating / 75f, 0.35f, 1.6f) : 1f;

            if (lordId > 0)
            {
                int fiefCount = state.GetFiefsOwnedByLord(lordId).Count;
                LordState lord = state.GetLord(lordId);
                float wealth = lord != null ? Mathf.Max(0f, lord.gold) : 0f;
                float creditBonus = UniversityPatronageEngine.GetHouseBonuses(state, lordId).creditLimitBonusPct;
                return Mathf.Max(250f, (300f + fiefCount * 220f + wealth * 0.45f) * ratingFactor * (1f + creditBonus));
            }

            int kFiefs = 0;
            for (int i = 0; i < state.fiefs.Count; i++)
                if (state.fiefs[i] != null && state.fiefs[i].ownerKingdomId == kingdomId) kFiefs++;
            return Mathf.Max(600f, (800f + kFiefs * 140f) * ratingFactor);
        }

        public static float GetActiveDebtTotal(CampaignState state, int kingdomId, int lordId)
        {
            if (state?.economy?.loans == null) return 0f;
            float sum = 0f;
            for (int i = 0; i < state.economy.loans.Count; i++)
            {
                LoanState l = state.economy.loans[i];
                if (l == null || l.status != LoanStatus.Active) continue;
                if (lordId > 0 && l.borrowerLordId == lordId) sum += l.remainingBalance;
                else if (lordId <= 0 && l.borrowerLordId <= 0 && l.borrowerKingdomId == kingdomId) sum += l.remainingBalance;
            }
            return sum;
        }

        public static bool TakeLoan(
            CampaignState state,
            int kingdomId,
            int lordId,
            float amount,
            int termMonths,
            out LoanState createdLoan,
            out string reason)
        {
            createdLoan = null;
            reason = null;

            if (state?.economy == null) { reason = "Economy not initialized."; return false; }
            if (amount < 50f) { reason = "Minimum loan size is 50 uncia."; return false; }
            termMonths = Mathf.Clamp(termMonths, 3, 36);

            float limit = GetCreditLimit(state, kingdomId, lordId);
            float currentDebt = GetActiveDebtTotal(state, kingdomId, lordId);
            if (currentDebt + amount > limit)
            {
                reason = $"Exceeds credit limit ({Mathf.Max(0f, limit - currentDebt):0} uncia remaining).";
                return false;
            }

            KingdomFiscalState kf = state.economy.GetKingdomFiscal(kingdomId);
            float rating = kf != null ? kf.creditRating : 70f;
            float apr = Mathf.Clamp(0.24f - rating * 0.0018f, 0.06f, 0.22f);
            if (lordId > 0)
            {
                float aprCut = UniversityPatronageEngine.GetHouseBonuses(state, lordId).bankingAprReduction;
                apr = Mathf.Max(0.03f, apr - aprCut);
            }
            float totalDue = amount * (1f + apr * (termMonths / 12f));
            float monthlyPayment = totalDue / termMonths;

            createdLoan = new LoanState
            {
                loanId = state.economy.nextLoanId++,
                borrowerKingdomId = kingdomId,
                borrowerLordId = lordId,
                lenderName = LenderNames[(state.economy.nextLoanId + kingdomId) % LenderNames.Length],
                principal = amount,
                remainingBalance = totalDue,
                interestRateAnnual = apr,
                monthlyPayment = monthlyPayment,
                monthsRemaining = termMonths,
                missedPayments = 0,
                status = LoanStatus.Active
            };
            state.economy.loans.Add(createdLoan);

            if (lordId > 0)
            {
                LordState lord = state.GetLord(lordId);
                if (lord != null) lord.gold += amount;
            }
            else
            {
                KingdomState ks = state.GetKingdom(kingdomId);
                if (ks != null) ks.treasury += amount;
            }
            return true;
        }

        public static bool RepayLoanEarly(CampaignState state, int loanId, float payment, out string reason)
        {
            reason = null;
            if (state?.economy?.loans == null) { reason = "No loans found."; return false; }
            LoanState loan = null;
            for (int i = 0; i < state.economy.loans.Count; i++)
            {
                if (state.economy.loans[i] != null && state.economy.loans[i].loanId == loanId)
                {
                    loan = state.economy.loans[i];
                    break;
                }
            }
            if (loan == null || loan.status != LoanStatus.Active) { reason = "Loan is not active."; return false; }

            float actual = Mathf.Min(payment, loan.remainingBalance);
            if (actual <= 0.01f) { reason = "Invalid payment amount."; return false; }

            if (loan.borrowerLordId > 0)
            {
                LordState lord = state.GetLord(loan.borrowerLordId);
                if (lord == null || lord.gold < actual) { reason = "Insufficient gold."; return false; }
                lord.gold -= actual;
            }
            else
            {
                KingdomState ks = state.GetKingdom(loan.borrowerKingdomId);
                if (ks == null || ks.treasury < actual) { reason = "Insufficient treasury funds."; return false; }
                ks.treasury -= actual;
            }

            loan.remainingBalance = Mathf.Max(0f, loan.remainingBalance - actual);
            if (loan.remainingBalance <= 0.5f)
            {
                loan.remainingBalance = 0f;
                loan.monthsRemaining = 0;
                loan.status = LoanStatus.PaidOff;
                KingdomFiscalState kf = state.economy.GetKingdomFiscal(loan.borrowerKingdomId);
                if (kf != null) kf.creditRating = Mathf.Min(100f, kf.creditRating + 4f);
            }
            return true;
        }

        public static void MonthlyTick(CampaignState state)
        {
            if (state?.economy?.loans == null) return;
            EconomyState econ = state.economy;

            for (int i = 0; i < econ.loans.Count; i++)
            {
                LoanState loan = econ.loans[i];
                if (loan == null || loan.status != LoanStatus.Active) continue;

                KingdomFiscalState kf = econ.GetKingdomFiscal(loan.borrowerKingdomId);
                float due = Mathf.Min(loan.monthlyPayment, loan.remainingBalance);
                bool paid = false;

                if (loan.borrowerLordId > 0)
                {
                    LordState lord = state.GetLord(loan.borrowerLordId);
                    if (lord != null && lord.gold >= due)
                    {
                        lord.gold -= due;
                        paid = true;
                    }
                }
                else
                {
                    KingdomState ks = state.GetKingdom(loan.borrowerKingdomId);
                    if (ks != null && ks.treasury >= due)
                    {
                        ks.treasury -= due;
                        paid = true;
                    }
                }

                if (paid)
                {
                    loan.remainingBalance = Mathf.Max(0f, loan.remainingBalance - due);
                    loan.monthsRemaining = Mathf.Max(0, loan.monthsRemaining - 1);
                    if (kf != null) kf.accumulatingDebtService += due;
                    if (loan.remainingBalance <= 0.5f)
                    {
                        loan.remainingBalance = 0f;
                        loan.status = LoanStatus.PaidOff;
                        if (kf != null) kf.creditRating = Mathf.Min(100f, kf.creditRating + 3f);
                    }
                }
                else
                {
                    loan.missedPayments++;
                    loan.remainingBalance *= 1.03f; // late penalty compounding
                    if (kf != null) kf.creditRating = Mathf.Max(10f, kf.creditRating - 10f);
                    if (loan.missedPayments >= 3)
                    {
                        loan.status = LoanStatus.Defaulted;
                        if (kf != null) kf.creditRating = Mathf.Max(5f, kf.creditRating - 20f);
                    }
                }
            }
        }
    }
}
