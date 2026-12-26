using System.Collections.Generic;
using UnityEngine;

namespace WarGame.Campaign
{
    public partial class EconomyLedgerUI
    {
        private void BuildTradingTab(CampaignState state, CongiaWorldBlueprint world, EconomyState econ, LordState player)
        {
            if (player == null) return;
            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;

            int fiefId = _selectedFiefId > 0 ? _selectedFiefId : (player.army != null ? player.army.currentFiefId : -1);
            FiefState fief = state.GetFief(fiefId);
            CongiaFiefDef fDef = world.GetFief(fiefId);
            MarketState market = fDef != null ? econ.GetMarket(fDef.marketId) : econ.GetMarket(_selectedMarketId);
            FiefEconomyState fe = fief != null ? econ.GetFiefEconomy(fief.fiefId) : null;

            float tariff = 0f;
            string blockReason = "No fief selected.";
            bool canTrade = fief != null && PlayerTradingSystem.CanTradeAtFief(state, player.id, fief.fiefId, out tariff, out blockReason);

            int tradeMktAge = market != null ? CampaignIntelEngine.GetMarketAgeDays(state, player.kingdomId, market.marketId) : 0;
            string tradeAgeTag = tradeMktAge > 0 ? $" [Reported {tradeMktAge}d ago]" : (tradeMktAge < 0 ? " [Unscouted]" : " [Live]");

            // Header bar: target storage toggle + quantity stepper
            RectTransform bar = AddRowBox(46f, new Color(0.11f, 0.11f, 0.11f, 0.92f));
            string mInfo = fDef != null && market != null
                ? $"{fDef.DisplayName} ({market.name}){tradeAgeTag} — Tariff: {tariff * 100f:0}%"
                : "Select a fief/market to trade";
            BloodlinesUIHelper.CreateText(bar, "TradeHdr", mInfo + (canTrade ? "" : $"\nLOCKED: {blockReason}"),
                13, TextAnchor.MiddleLeft, canTrade ? BloodlinesUIHelper.GoldAccent : BadRed,
                Vector2.zero, Vector2.one, new Vector2(12f, 2f), new Vector2(-390f, -2f), _bodyFont, FontStyle.Bold);

            BloodlinesUIHelper.CreateButton(bar, "StoreToggle", _tradeUseArmyCargo ? "Target: Army Cargo" : "Target: Warehouse",
                12, _bodyFont, b1, _white, _tradeUseArmyCargo,
                new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-380f, 6f), new Vector2(-216f, -6f),
                () => { _tradeUseArmyCargo = !_tradeUseArmyCargo; RefreshNow(); });

            BloodlinesUIHelper.CreateButton(bar, "QtyMinus", "-5", 12, _bodyFont, b1, _white, false,
                new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-206f, 6f), new Vector2(-156f, -6f),
                () => { _tradeQty = Mathf.Max(1f, _tradeQty - 5f); RefreshNow(); });
            BloodlinesUIHelper.CreateText(bar, "QtyLbl", $"Qty: {_tradeQty:0}", 13, TextAnchor.MiddleCenter,
                BloodlinesUIHelper.MainWhite, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-152f, 0f), new Vector2(-64f, 0f), _bodyFont, FontStyle.Bold);
            BloodlinesUIHelper.CreateButton(bar, "QtyPlus", "+5", 12, _bodyFont, b1, _white, false,
                new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-58f, 6f), new Vector2(-8f, -6f),
                () => { _tradeQty = Mathf.Min(50f, _tradeQty + 5f); RefreshNow(); });

            // Current cargo / warehouse summary
            List<WarehouseSlot> storage = _tradeUseArmyCargo ? econ.playerArmyCargo : (fe != null ? fe.warehouse : new List<WarehouseSlot>());
            RectTransform cargoHdr = AddRowBox(28f, new Color(0.16f, 0.08f, 0.06f, 0.90f));
            string storageLabel = _tradeUseArmyCargo
                ? $"ARMY CARGO ({econ.GetPlayerCargoUsed():0.#}/{econ.playerCargoCapacity:0})"
                : $"FIEF WAREHOUSE ({(fDef != null ? fDef.DisplayName : "N/A")})";
            BloodlinesUIHelper.CreateText(cargoHdr, "Lbl", storageLabel, 12, TextAnchor.MiddleLeft, BloodlinesUIHelper.GoldAccent,
                Vector2.zero, Vector2.one, new Vector2(12f, 0f), new Vector2(-12f, 0f), _bodyFont, FontStyle.Bold);

            if (storage != null && storage.Count > 0)
            {
                for (int i = 0; i < storage.Count; i++)
                {
                    WarehouseSlot slot = storage[i];
                    CongiaGoodDef gd = world.GetGood(slot.goodId);
                    float localP = market != null ? (market.GetGood(slot.goodId)?.price ?? 0f) : 0f;
                    RectTransform row = AddRowBox(32f, new Color(0.11f, 0.13f, 0.10f, 0.88f));
                    string txt = $"{(gd != null ? gd.name : $"#{slot.goodId}")}   Qty: {slot.quantity:0.#}   Avg Paid: {slot.avgPurchasePrice:0.00}   Local Price: {localP:0.00}";
                    BloodlinesUIHelper.CreateText(row, "SlotTxt", txt, 12, TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                        Vector2.zero, Vector2.one, new Vector2(12f, 0f), new Vector2(-180f, 0f), _bodyFont, FontStyle.Normal);

                    int gid = slot.goodId;
                    float avgCost = slot.avgPurchasePrice;
                    float availQty = slot.quantity;
                    StyledButton sellBtn = BloodlinesUIHelper.CreateButton(row, $"Sell{i}", "Sell", 12, _bodyFont, b3, _white, false,
                        new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-170f, 4f), new Vector2(-94f, -4f),
                        () => ExecuteSell(state, world, player.id, fiefId, gid));
                    TooltipTrigger.AttachDynamic(sellBtn.button.gameObject, () =>
                        MathBreakdownBuilder.BuildTradeSalePreview(state, world, player.id, fiefId, gid, Mathf.Min(_tradeQty, availQty), avgCost));
                    BloodlinesUIHelper.CreateButton(row, $"Xfer{i}", _tradeUseArmyCargo ? "To Fief" : "To Army", 11, _bodyFont, b1, _white, false,
                        new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-88f, 4f), new Vector2(-6f, -4f),
                        () => ExecuteTransfer(state, fiefId, gid));
                }
            }
            else
            {
                RectTransform empty = AddRowBox(28f, new Color(0.09f, 0.09f, 0.09f, 0.65f));
                BloodlinesUIHelper.CreateText(empty, "None", "Storage is empty.", 12, TextAnchor.MiddleCenter,
                    BloodlinesUIHelper.MutedGrey, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, _bodyFont, FontStyle.Italic);
            }

            if (market == null) return;

            // Market buy list (show stocked goods first)
            RectTransform buyHdr = AddRowBox(28f, new Color(0.16f, 0.08f, 0.06f, 0.90f));
            BloodlinesUIHelper.CreateText(buyHdr, "Lbl", $"BUY FROM {market.name.ToUpperInvariant()}", 12, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.GoldAccent, Vector2.zero, Vector2.one, new Vector2(12f, 0f), new Vector2(-12f, 0f), _bodyFont, FontStyle.Bold);

            int rowIdx = 0;
            for (int i = 0; i < market.goods.Count; i++)
            {
                MarketGoodState gs = market.goods[i];
                if (gs.stock < 1f) continue;
                CongiaGoodDef gd = world.GetGood(gs.goodId);
                if (gd == null) continue;
                Color bg = (rowIdx % 2 == 0) ? new Color(0.10f, 0.10f, 0.10f, 0.85f) : new Color(0.13f, 0.12f, 0.11f, 0.85f);
                RectTransform row = AddRowBox(30f, bg);

                float vsBase = gs.PriceVsBasePct * 100f;
                string txt = $"{gd.name,-24}  Price: {gs.price,6:0.00} ({vsBase,+4:0;-0;0}%)   Stock: {gs.stock:0.#}";
                BloodlinesUIHelper.CreateText(row, "GoodTxt", txt, 12, TextAnchor.MiddleLeft,
                    vsBase < -10f ? GoodGreen : (vsBase > 20f ? BadRed : BloodlinesUIHelper.MainWhite),
                    Vector2.zero, Vector2.one, new Vector2(12f, 0f), new Vector2(-126f, 0f), _bodyFont, FontStyle.Normal);

                int gid = gs.goodId;
                BloodlinesUIHelper.CreateButton(row, $"Buy{rowIdx}", $"Buy {_tradeQty:0}", 12, _bodyFont, b1, _white, false,
                    new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-118f, 3f), new Vector2(-8f, -3f),
                    () => ExecuteBuy(state, world, player.id, fiefId, gid));
                rowIdx++;
            }
        }

        private void ExecuteBuy(CampaignState state, CongiaWorldBlueprint world, int lordId, int fiefId, int goodId)
        {
            float cost; string reason;
            if (PlayerTradingSystem.BuyGood(state, world, lordId, fiefId, goodId, _tradeQty, _tradeUseArmyCargo, out cost, out reason))
            {
                CongiaGoodDef gd = world.GetGood(goodId);
                SetFeedback($"Bought {_tradeQty:0}x {(gd != null ? gd.name : goodId.ToString())} for {cost:0.#} uncia.", GoodGreen);
                _manager?.NotifyStateChanged();
            }
            else SetFeedback(reason ?? "Purchase failed.", BadRed);
            RefreshNow();
        }

        private void ExecuteSell(CampaignState state, CongiaWorldBlueprint world, int lordId, int fiefId, int goodId)
        {
            float rev, profit; string reason;
            if (PlayerTradingSystem.SellGood(state, world, lordId, fiefId, goodId, _tradeQty, _tradeUseArmyCargo, out rev, out profit, out reason))
            {
                SetFeedback($"Sold for {rev:0.#} uncia (Est. Profit: {profit:+0.#;-0.#;0}).", profit >= 0f ? GoodGreen : WarnAmber);
                _manager?.NotifyStateChanged();
            }
            else SetFeedback(reason ?? "Sale failed.", BadRed);
            RefreshNow();
        }

        private void ExecuteTransfer(CampaignState state, int fiefId, int goodId)
        {
            string reason;
            if (PlayerTradingSystem.TransferCargo(state, fiefId, goodId, _tradeQty, _tradeUseArmyCargo, out reason))
            {
                SetFeedback($"Transferred {_tradeQty:0} units.", GoodGreen);
            }
            else SetFeedback(reason ?? "Transfer failed.", BadRed);
            RefreshNow();
        }
    }
}
