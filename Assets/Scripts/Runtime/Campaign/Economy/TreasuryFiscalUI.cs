using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace WarGame.Campaign
{
    /// <summary>
    /// Bloodlines-styled Kingdom Treasury &amp; Fiscal Policy modal:
    /// Tab 0 = Fiscal Policy &amp; Monthly Budget Ledger (Sales/Poll/Land taxes, Minting, Debasement, Inflation)
    /// Tab 1 = Banking &amp; Loans (Credit Rating, Take Loan, Early Repay, Active Debt Schedule)
    /// </summary>
    public partial class TreasuryFiscalUI : MonoBehaviour
    {
        public bool IsOpen { get; private set; }

        private CampaignManager _manager;
        private BloodlinesUITheme _theme;
        private Sprite _white;
        private Font _displayFont;
        private Font _bodyFont;

        private GameObject _rootObj;
        private RectTransform _contentRt;
        private Text _feedbackText;
        private readonly List<StyledButton> _tabButtons = new List<StyledButton>(2);
        private int _activeTab;
        private float _draftLoanAmount = 300f;
        private int _draftLoanMonths = 12;
        private bool _draftRoyalLoan;

        private static readonly Color GoodGreen = new Color(0.42f, 0.85f, 0.48f, 1f);
        private static readonly Color WarnAmber = new Color(0.95f, 0.78f, 0.30f, 1f);
        private static readonly Color BadRed = new Color(0.92f, 0.34f, 0.28f, 1f);

        public void Initialize(Transform canvasRoot, BloodlinesUITheme theme, CampaignManager manager)
        {
            _manager = manager;
            _theme = theme;
            _white = ProceduralArt.GetWhitePixel();
            _displayFont = theme != null && theme.displayFont != null ? theme.displayFont : ProceduralArt.GetGameFont();
            _bodyFont = theme != null && theme.bodyFont != null ? theme.bodyFont : ProceduralArt.GetGameFont();

            RectTransform panel = BloodlinesUIHelper.CreatePanel(canvasRoot, "TreasuryFiscalPanel", _theme, _white,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(-460f, -330f), new Vector2(460f, 330f), useMainMenuFrame: false, redOutline: true);
            _rootObj = panel.gameObject;

            BloodlinesUIHelper.CreateNoticeHeader(panel, "Header", "TREASURY, MINT & BANKING",
                _theme, _white, _displayFont, 21, new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(14f, -54f), new Vector2(-56f, -10f));
            BloodlinesUIHelper.CreateCloseButton(panel, _theme, _white, Close);

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            _tabButtons.Clear();
            string[] names = { "Fiscal Policy & Budget", "Banking & Loans" };
            for (int i = 0; i < names.Length; i++)
            {
                int idx = i;
                StyledButton sb = BloodlinesUIHelper.CreateButton(panel, $"TreasTab{i}", names[i], 15, _bodyFont,
                    b1, _white, i == 0,
                    new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(18f + i * 444f, -100f), new Vector2(452f + i * 444f, -64f),
                    () => { _activeTab = idx; RefreshNow(); });
                _tabButtons.Add(sb);
            }

            BloodlinesUIHelper.CreateScrollView(panel, "TreasuryScroll", 8f,
                new Vector2(0f, 0f), new Vector2(1f, 1f),
                new Vector2(16f, 44f), new Vector2(-16f, -108f), out _contentRt);

            _feedbackText = BloodlinesUIHelper.CreateText(panel, "Feedback", "", 13, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.MainWhite, new Vector2(0f, 0f), new Vector2(1f, 0f),
                new Vector2(20f, 10f), new Vector2(-20f, 38f), _bodyFont, FontStyle.Italic);

            _rootObj.SetActive(false);
            IsOpen = false;
        }

        public void Open(int tabIndex = 0)
        {
            if (_rootObj == null) return;
            _activeTab = Mathf.Clamp(tabIndex, 0, 1);
            IsOpen = true;
            _rootObj.SetActive(true);
            _rootObj.transform.SetAsLastSibling();
            RefreshNow();
        }

        public void Close()
        {
            IsOpen = false;
            if (_rootObj != null) _rootObj.SetActive(false);
        }

        public void RefreshNow()
        {
            if (!IsOpen || _contentRt == null || _manager?.State == null || _manager?.World == null) return;
            CampaignState state = _manager.State;
            EconomySystem.EnsureInitialized(state, _manager.World);
            LordState player = state.GetPlayerLord();
            KingdomState kingdom = player != null ? state.GetKingdom(player.kingdomId) : null;
            if (kingdom == null) return;
            KingdomFiscalState kf = state.economy.GetKingdomFiscal(kingdom.id);
            if (kf == null) return;

            for (int i = 0; i < _tabButtons.Count; i++)
                BloodlinesUIHelper.SetButtonActiveStyle(_tabButtons[i], _white, i == _activeTab);

            for (int i = _contentRt.childCount - 1; i >= 0; i--)
                Destroy(_contentRt.GetChild(i).gameObject);

            if (_activeTab == 0) BuildFiscalTab(state, kingdom, player, kf);
            else BuildLoansTab(state, kingdom, player, kf);

            LayoutRebuilder.ForceRebuildLayoutImmediate(_contentRt);
        }

        private void BuildFiscalTab(CampaignState state, KingdomState kingdom, LordState player, KingdomFiscalState kf)
        {
            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            bool isRuler = kingdom.rulerLordId == player.id;

            // Kingdom summary card
            RectTransform sum = AddBox(84f, new Color(0.11f, 0.11f, 0.11f, 0.92f));
            Color inflCol = kf.inflationRate > 0.10f ? BadRed : (kf.inflationRate > 0.04f ? WarnAmber : GoodGreen);
            string summaryText =
                $"{kingdom.fullName} Treasury: {kingdom.treasury:0.#} uncia     |     Your Personal Gold: {player.gold:0.#} uncia\n" +
                $"Inflation: {kf.inflationRate * 100f:+0.0;-0.0;0.0}%     |     Money Supply Index: {kf.moneySupplyIndex:0.00}x     |     Credit Rating: {kf.creditRating:0}/100\n" +
                $"Currency Standard: {EconomyEnumHelpers.GetCurrencyPolicyLabel(kf.currencyPolicy)}     |     Monthly GDP: {kf.monthlyGdp:0} uncia";
            BloodlinesUIHelper.CreateText(sum, "SumTxt", summaryText, 14, TextAnchor.MiddleLeft, inflCol,
                Vector2.zero, Vector2.one, new Vector2(16f, 6f), new Vector2(-16f, -6f), _bodyFont, FontStyle.Bold);

            // Monthly budget ledger
            RectTransform led = AddBox(108f, new Color(0.10f, 0.12f, 0.11f, 0.90f));
            string ledger =
                "LAST MONTH FISCAL LEDGER\n" +
                $"  Tax Revenue (Sales/Poll/Land):  +{kf.lastMonthTaxRevenue:0.#} uncia      |   Upkeep Expense:  -{kf.lastMonthUpkeepExpense:0.#} uncia\n" +
                $"  Customs & Tariffs:              +{kf.lastMonthTariffRevenue:0.#} uncia      |   Debt Service:    -{kf.lastMonthDebtService:0.#} uncia\n" +
                $"  Minting & Seigniorage:          +{kf.lastMonthMintingRevenue:0.#} uncia      |   NET BALANCE:     {kf.lastMonthNetBudget:+0.#;-0.#;0} uncia";
            BloodlinesUIHelper.CreateText(led, "LedgerTxt", ledger, 13, TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                Vector2.zero, Vector2.one, new Vector2(16f, 6f), new Vector2(-16f, -6f), _bodyFont, FontStyle.Normal);

            // Tax & Minting sliders
            AddStepperRow(state, kingdom.id, kf, "Sales Tax Rate", kf.salesTaxRate * 100f, "%", isRuler,
                -0.02f, 0.02f, (d) => kf.salesTaxRate = Mathf.Clamp(kf.salesTaxRate + d, 0f, 0.35f));
            AddStepperRow(state, kingdom.id, kf, "Poll Tax Rate", kf.pollTaxRate * 100f, "%", isRuler,
                -0.02f, 0.02f, (d) => kf.pollTaxRate = Mathf.Clamp(kf.pollTaxRate + d, 0f, 0.30f));
            AddStepperRow(state, kingdom.id, kf, "Land Tax Rate", kf.landTaxRate * 100f, "%", isRuler,
                -0.02f, 0.02f, (d) => kf.landTaxRate = Mathf.Clamp(kf.landTaxRate + d, 0f, 0.30f));
            AddStepperRow(state, kingdom.id, kf, "Coin Minting Rate", kf.coinMintingRate * 100f, "%", isRuler,
                -0.10f, 0.10f, (d) => kf.coinMintingRate = Mathf.Clamp(kf.coinMintingRate + d, 0f, 1.0f));

            // Currency policy row
            RectTransform polRow = AddBox(46f, new Color(0.11f, 0.11f, 0.11f, 0.88f));
            BloodlinesUIHelper.CreateText(polRow, "PolLbl", "Currency Policy:", 14, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.GoldAccent, Vector2.zero, Vector2.one, new Vector2(14f, 0f), new Vector2(-460f, 0f), _bodyFont, FontStyle.Bold);

            CurrencyPolicy[] policies = { CurrencyPolicy.Sound, CurrencyPolicy.Standard, CurrencyPolicy.Debased };
            for (int i = 0; i < policies.Length; i++)
            {
                CurrencyPolicy p = policies[i];
                bool active = kf.currencyPolicy == p;
                BloodlinesUIHelper.CreateButton(polRow, $"Cur{i}", EconomyEnumHelpers.GetCurrencyPolicyLabel(p),
                    12, _bodyFont, b1, _white, active,
                    new Vector2(1f, 0f), new Vector2(1f, 1f),
                    new Vector2(-450f + i * 148f, 6f), new Vector2(-310f + i * 148f, -6f),
                    () =>
                    {
                        if (!isRuler) { SetFeedback("Only the realm's Sovereign can alter coinage policy.", WarnAmber); return; }
                        string r;
                        FiscalMonetaryEngine.SetKingdomFiscalPolicy(state, kingdom.id, kf.salesTaxRate, kf.pollTaxRate, kf.landTaxRate, kf.coinMintingRate, p, out r);
                        SetFeedback($"Currency standard set to {EconomyEnumHelpers.GetCurrencyPolicyLabel(p)}.", GoodGreen);
                        RefreshNow();
                    });
            }

            if (!isRuler)
            {
                RectTransform note = AddBox(32f, new Color(0.15f, 0.11f, 0.06f, 0.85f));
                BloodlinesUIHelper.CreateText(note, "Note", "Viewing realm budget as a vassal lord. Claim the throne to change tax/coinage rates.",
                    12, TextAnchor.MiddleCenter, WarnAmber, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, _bodyFont, FontStyle.Italic);
            }
        }

        private void AddStepperRow(CampaignState state, int kingdomId, KingdomFiscalState kf,
            string label, float displayPct, string unit, bool canEdit, float minusDelta, float plusDelta, System.Action<float> apply)
        {
            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            RectTransform row = AddBox(40f, new Color(0.10f, 0.10f, 0.10f, 0.86f));
            BloodlinesUIHelper.CreateText(row, "Lbl", label, 14, TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                Vector2.zero, Vector2.one, new Vector2(14f, 0f), new Vector2(-240f, 0f), _bodyFont, FontStyle.Normal);
            BloodlinesUIHelper.CreateButton(row, "Minus", "-", 14, _bodyFont, b1, _white, false,
                new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-220f, 5f), new Vector2(-170f, -5f),
                () => { if (!canEdit) { SetFeedback("Ruler authority required.", WarnAmber); return; } apply(minusDelta); RefreshNow(); });
            BloodlinesUIHelper.CreateText(row, "Val", $"{displayPct:0.0}{unit}", 14, TextAnchor.MiddleCenter,
                BloodlinesUIHelper.GoldAccent, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-164f, 0f), new Vector2(-64f, 0f), _bodyFont, FontStyle.Bold);
            BloodlinesUIHelper.CreateButton(row, "Plus", "+", 14, _bodyFont, b1, _white, false,
                new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-58f, 5f), new Vector2(-8f, -5f),
                () => { if (!canEdit) { SetFeedback("Ruler authority required.", WarnAmber); return; } apply(plusDelta); RefreshNow(); });
        }

        private RectTransform AddBox(float height, Color bgColor)
        {
            GameObject go = new GameObject("Box");
            go.transform.SetParent(_contentRt, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            Image img = go.AddComponent<Image>();
            img.sprite = _white;
            img.color = bgColor;
            LayoutElement le = go.AddComponent<LayoutElement>();
            le.preferredHeight = height;
            le.minHeight = height;
            return rt;
        }

        private void SetFeedback(string msg, Color color)
        {
            if (_feedbackText == null) return;
            _feedbackText.color = color;
            _feedbackText.text = msg;
        }
    }
}
