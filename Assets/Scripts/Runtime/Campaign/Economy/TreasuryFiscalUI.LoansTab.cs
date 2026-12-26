using UnityEngine;

namespace WarGame.Campaign
{
    public partial class TreasuryFiscalUI
    {
        private void BuildLoansTab(CampaignState state, KingdomState kingdom, LordState player, KingdomFiscalState kf)
        {
            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;
            bool isRuler = kingdom.rulerLordId == player.id;
            int loanLordId = (_draftRoyalLoan && isRuler) ? -1 : player.id;

            float limit = BankingAndDebtEngine.GetCreditLimit(state, kingdom.id, loanLordId);
            float debt = BankingAndDebtEngine.GetActiveDebtTotal(state, kingdom.id, loanLordId);

            RectTransform summary = AddBox(58f, new Color(0.11f, 0.11f, 0.11f, 0.92f));
            BloodlinesUIHelper.CreateText(summary, "Credit",
                $"Credit Rating: {kf.creditRating:0}/100   |   Credit Limit: {limit:0} uncia   |   Active Debt: {debt:0} uncia   |   Available: {Mathf.Max(0f, limit - debt):0} uncia",
                14, TextAnchor.MiddleLeft, BloodlinesUIHelper.GoldAccent,
                Vector2.zero, Vector2.one, new Vector2(14f, 4f), new Vector2(-14f, -4f), _bodyFont, FontStyle.Bold);

            // Draft loan builder row
            RectTransform draft = AddBox(52f, new Color(0.10f, 0.12f, 0.11f, 0.90f));
            BloodlinesUIHelper.CreateButton(draft, "ScopeBtn", _draftRoyalLoan && isRuler ? "Royal Treasury" : "Personal Lord",
                12, _bodyFont, b1, _white, _draftRoyalLoan && isRuler,
                new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(10f, 8f), new Vector2(150f, -8f),
                () => { if (isRuler) _draftRoyalLoan = !_draftRoyalLoan; else SetFeedback("Only rulers can take royal treasury loans.", WarnAmber); RefreshNow(); });

            BloodlinesUIHelper.CreateButton(draft, "AmtMinus", "-100", 12, _bodyFont, b1, _white, false,
                new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(160f, 8f), new Vector2(214f, -8f),
                () => { _draftLoanAmount = Mathf.Max(100f, _draftLoanAmount - 100f); RefreshNow(); });
            BloodlinesUIHelper.CreateText(draft, "AmtLbl", $"{_draftLoanAmount:0} uncia", 13, TextAnchor.MiddleCenter,
                BloodlinesUIHelper.MainWhite, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(218f, 0f), new Vector2(318f, 0f), _bodyFont, FontStyle.Bold);
            BloodlinesUIHelper.CreateButton(draft, "AmtPlus", "+100", 12, _bodyFont, b1, _white, false,
                new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(322f, 8f), new Vector2(376f, -8f),
                () => { _draftLoanAmount = Mathf.Min(5000f, _draftLoanAmount + 100f); RefreshNow(); });

            BloodlinesUIHelper.CreateButton(draft, "TermBtn", $"{_draftLoanMonths} mo", 12, _bodyFont, b1, _white, false,
                new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(390f, 8f), new Vector2(464f, -8f),
                () => { _draftLoanMonths = _draftLoanMonths == 6 ? 12 : (_draftLoanMonths == 12 ? 24 : (_draftLoanMonths == 24 ? 36 : 6)); RefreshNow(); });

            StyledButton borrowBtn = BloodlinesUIHelper.CreateButton(draft, "BorrowBtn", "Issue Loan", 13, _bodyFont, b3, _white, true,
                new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-150f, 8f), new Vector2(-10f, -8f),
                () =>
                {
                    LoanState created; string reason;
                    if (BankingAndDebtEngine.TakeLoan(state, kingdom.id, loanLordId, _draftLoanAmount, _draftLoanMonths, out created, out reason))
                    {
                        SetFeedback($"Borrowed {_draftLoanAmount:0} uncia from {created.lenderName} ({created.interestRateAnnual * 100f:0.0}% APR, {created.monthlyPayment:0.#}/mo).", GoodGreen);
                        _manager?.NotifyStateChanged();
                    }
                    else SetFeedback(reason ?? "Loan denied.", BadRed);
                    RefreshNow();
                });
            TooltipTrigger.AttachDynamic(borrowBtn.button.gameObject, () =>
                MathBreakdownBuilder.BuildLoanPreview(state, kingdom.id, loanLordId, _draftLoanAmount, _draftLoanMonths));

            // Existing loans table
            RectTransform hdr = AddBox(28f, new Color(0.16f, 0.08f, 0.06f, 0.90f));
            BloodlinesUIHelper.CreateText(hdr, "Hdr", "ACTIVE & RECENT LOANS", 12, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.GoldAccent, Vector2.zero, Vector2.one, new Vector2(12f, 0f), new Vector2(-12f, 0f), _bodyFont, FontStyle.Bold);

            int shown = 0;
            for (int i = 0; i < state.economy.loans.Count; i++)
            {
                LoanState l = state.economy.loans[i];
                if (l == null) continue;
                bool relevant = (l.borrowerLordId == player.id) || (l.borrowerLordId <= 0 && l.borrowerKingdomId == kingdom.id);
                if (!relevant) continue;

                Color bg = l.status == LoanStatus.Defaulted ? new Color(0.20f, 0.08f, 0.08f, 0.90f) :
                           (l.status == LoanStatus.PaidOff ? new Color(0.09f, 0.14f, 0.09f, 0.78f) : new Color(0.11f, 0.11f, 0.11f, 0.88f));
                RectTransform row = AddBox(44f, bg);

                string scope = l.borrowerLordId > 0 ? "Personal" : "Royal";
                string txt = $"{l.lenderName} [{scope}] — {l.status}\n" +
                             $"Balance: {l.remainingBalance:0.#} uncia  |  Payment: {l.monthlyPayment:0.#}/mo ({l.monthsRemaining} mo left)  |  APR: {l.interestRateAnnual * 100f:0.0}%";
                BloodlinesUIHelper.CreateText(row, "LoanTxt", txt, 12, TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                    Vector2.zero, Vector2.one, new Vector2(12f, 2f), new Vector2(-148f, -2f), _bodyFont, FontStyle.Normal);

                if (l.status == LoanStatus.Active)
                {
                    int lid = l.loanId;
                    float bal = l.remainingBalance;
                    BloodlinesUIHelper.CreateButton(row, $"Pay{lid}", "Pay Off", 12, _bodyFont, b1, _white, false,
                        new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-138f, 6f), new Vector2(-8f, -6f),
                        () =>
                        {
                            string r;
                            if (BankingAndDebtEngine.RepayLoanEarly(state, lid, bal, out r))
                            {
                                SetFeedback("Loan repaid in full! Credit rating improved.", GoodGreen);
                                _manager?.NotifyStateChanged();
                            }
                            else SetFeedback(r ?? "Repayment failed.", BadRed);
                            RefreshNow();
                        });
                }
                shown++;
            }

            if (shown == 0)
            {
                RectTransform empty = AddBox(38f, new Color(0.09f, 0.09f, 0.09f, 0.65f));
                BloodlinesUIHelper.CreateText(empty, "None", "No active or recent loans.", 13,
                    TextAnchor.MiddleCenter, BloodlinesUIHelper.MutedGrey, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, _bodyFont, FontStyle.Italic);
            }
        }
    }
}
