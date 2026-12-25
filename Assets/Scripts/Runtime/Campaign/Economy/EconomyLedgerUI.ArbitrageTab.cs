using System.Collections.Generic;
using UnityEngine;

namespace WarGame.Campaign
{
    public partial class EconomyLedgerUI
    {
        private void BuildArbitrageTab(CampaignState state, CongiaWorldBlueprint world, EconomyState econ, LordState player)
        {
            int viewerK = player != null ? player.kingdomId : -1;
            List<ArbitrageOpportunity> opps = MarketPricingEngine.FindTopArbitrageOpportunities(state, world, viewerK, 30);

            RectTransform info = AddRowBox(34f, new Color(0.11f, 0.11f, 0.11f, 0.90f));
            BloodlinesUIHelper.CreateText(info, "Info",
                $"Top {opps.Count} live arbitrage routes across Congia (net of tariffs & transport cost).",
                13, TextAnchor.MiddleLeft, BloodlinesUIHelper.GoldAccent,
                Vector2.zero, Vector2.one, new Vector2(14f, 0f), new Vector2(-14f, 0f), _bodyFont, FontStyle.Bold);

            if (opps.Count == 0)
            {
                RectTransform empty = AddRowBox(42f, new Color(0.10f, 0.10f, 0.10f, 0.7f));
                BloodlinesUIHelper.CreateText(empty, "Empty", "No high-margin routes currently open (check wars/embargoes).",
                    13, TextAnchor.MiddleCenter, BloodlinesUIHelper.MutedGrey, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, _bodyFont, FontStyle.Italic);
                return;
            }

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            for (int i = 0; i < opps.Count; i++)
            {
                ArbitrageOpportunity op = opps[i];
                CongiaGoodDef gDef = world.GetGood(op.goodId);
                string gName = gDef != null ? gDef.name : $"Good #{op.goodId}";
                string mode = op.isSea ? "SEA" : "LAND";
                Color bg = (i % 2 == 0) ? new Color(0.10f, 0.10f, 0.10f, 0.88f) : new Color(0.13f, 0.12f, 0.11f, 0.88f);
                RectTransform row = AddRowBox(42f, bg);

                int buyAge = viewerK > 0 ? CampaignIntelEngine.GetMarketAgeDays(state, viewerK, op.buyMarketId) : 0;
                int sellAge = viewerK > 0 ? CampaignIntelEngine.GetMarketAgeDays(state, viewerK, op.sellMarketId) : 0;
                string buyAgeTag = buyAge > 0 ? $" [{buyAge}d ago]" : (buyAge < 0 ? " [?]" : "");
                string sellAgeTag = sellAge > 0 ? $" [{sellAge}d ago]" : (sellAge < 0 ? " [?]" : "");

                string txt = $"{gName} [{mode}]  |  {op.buyMarketName} ({op.buyPrice:0.00}){buyAgeTag} -> {op.sellMarketName} ({op.sellPrice:0.00}){sellAgeTag}\n" +
                             $"Stock: {op.availableStock:0.#}   Tariff: {op.tariffRate * 100f:0}%   Est. Profit: +{op.estimatedProfitPerUnit:0.00}/u ({op.estimatedMarginPct * 100f:0}%)";
                Color rowCol = (buyAge != 0 || sellAge != 0) ? WarnAmber : (op.estimatedMarginPct >= 0.45f ? GoodGreen : BloodlinesUIHelper.MainWhite);
                BloodlinesUIHelper.CreateText(row, "RouteTxt", txt, 12, TextAnchor.MiddleLeft,
                    rowCol,
                    Vector2.zero, Vector2.one, new Vector2(12f, 2f), new Vector2(-148f, -2f), _bodyFont, FontStyle.Normal);

                int buyMId = op.buyMarketId;
                BloodlinesUIHelper.CreateButton(row, $"Inspect{i}", "Open Buy Mkt", 12, _bodyFont, b1, _white, false,
                    new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-138f, 6f), new Vector2(-8f, -6f),
                    () =>
                    {
                        _selectedMarketId = buyMId;
                        MarketState bm = econ.GetMarket(buyMId);
                        if (bm != null) _selectedFiefId = bm.centerFiefId;
                        SwitchTab(2);
                    });
            }
        }
    }
}
