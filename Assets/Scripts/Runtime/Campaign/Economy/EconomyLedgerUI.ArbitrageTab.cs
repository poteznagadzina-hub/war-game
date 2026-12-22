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

                string txt = $"{gName} [{mode}]  |  {op.buyMarketName} ({op.buyPrice:0.00}) -> {op.sellMarketName} ({op.sellPrice:0.00})\n" +
                             $"Stock: {op.availableStock:0.#}   Tariff: {op.tariffRate * 100f:0}%   Est. Profit: +{op.estimatedProfitPerUnit:0.00}/u ({op.estimatedMarginPct * 100f:0}%)";
                BloodlinesUIHelper.CreateText(row, "RouteTxt", txt, 12, TextAnchor.MiddleLeft,
                    op.estimatedMarginPct >= 0.45f ? GoodGreen : BloodlinesUIHelper.MainWhite,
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
