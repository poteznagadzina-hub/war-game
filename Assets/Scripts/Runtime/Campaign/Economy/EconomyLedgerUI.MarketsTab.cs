using UnityEngine;
using UnityEngine.UI;

namespace WarGame.Campaign
{
    public partial class EconomyLedgerUI
    {
        private void BuildMarketsTab(CampaignState state, CongiaWorldBlueprint world, EconomyState econ)
        {
            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            MarketState market = econ.GetMarket(_selectedMarketId);
            if (market == null && econ.markets.Count > 0)
            {
                market = econ.markets[0];
                _selectedMarketId = market.marketId;
            }

            // Market switcher + filter toolbar
            RectTransform bar = AddRowBox(42f, new Color(0.11f, 0.11f, 0.11f, 0.92f));
            BloodlinesUIHelper.CreateButton(bar, "PrevMkt", "< Prev Market", 13, _bodyFont, b1, _white, false,
                new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(6f, 4f), new Vector2(126f, -4f),
                () => CycleMarket(econ, -1));

            LordState viewer = state.GetPlayerLord();
            int viewerKId = viewer != null ? viewer.kingdomId : -1;
            int mktAge = (market != null && viewerKId > 0) ? CampaignIntelEngine.GetMarketAgeDays(state, viewerKId, market.marketId) : 0;
            PerceivedMarketSnapshot pms = (market != null && viewerKId > 0 && mktAge != 0)
                ? CampaignIntelEngine.GetPerceivedMarket(state, world, viewerKId, market.marketId)
                : null;
            bool isStaleView = market != null && viewerKId > 0 && mktAge != 0;
            string intelBadge = !isStaleView
                ? " [Live]"
                : (mktAge > 0 ? $" [Reported {mktAge}d ago]" : " [Unscouted]");

            string mTitle = market != null
                ? $"{market.name}{(market.isBlockaded && !isStaleView ? " [BLOCKADED]" : "")}{intelBadge}  (Food {(pms != null ? pms.foodPriceIndex : market.foodPriceIndex):0.00}x | Supply {(pms != null ? pms.supplyPriceIndex : market.supplyPriceIndex):0.00}x)"
                : "No Market";
            BloodlinesUIHelper.CreateText(bar, "MktTitle", mTitle, 14, TextAnchor.MiddleCenter,
                market != null && market.isBlockaded && !isStaleView ? BadRed : (isStaleView ? WarnAmber : BloodlinesUIHelper.GoldAccent),
                new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(134f, 0f), new Vector2(-134f, 0f),
                _bodyFont, FontStyle.Bold);

            BloodlinesUIHelper.CreateButton(bar, "NextMkt", "Next Market >", 13, _bodyFont, b1, _white, false,
                new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-126f, 4f), new Vector2(-6f, -4f),
                () => CycleMarket(econ, 1));

            // Filter row
            RectTransform filterRow = AddRowBox(36f, new Color(0.08f, 0.08f, 0.08f, 0.85f));
            AddFilterBtn(filterRow, "All", -1, 6f, 64f);
            AddFilterBtn(filterRow, "Food", (int)StrategicGoodCategory.Food, 74f, 66f);
            AddFilterBtn(filterRow, "Supply", (int)StrategicGoodCategory.Supply, 144f, 76f);
            AddFilterBtn(filterRow, "Metal", (int)StrategicGoodCategory.Metal, 224f, 66f);
            AddFilterBtn(filterRow, "Const.", (int)StrategicGoodCategory.Construction, 294f, 72f);
            AddFilterBtn(filterRow, "Mounts", (int)StrategicGoodCategory.Mounts, 370f, 76f);
            AddFilterBtn(filterRow, "Luxury", (int)StrategicGoodCategory.Luxury, 450f, 76f);

            BloodlinesUIHelper.CreateButton(filterRow, "ShortToggle", _onlyShortages ? "[x] Shortages" : "[ ] Shortages",
                12, _bodyFont, b1, _white, _onlyShortages,
                new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-240f, 4f), new Vector2(-126f, -4f),
                () => { _onlyShortages = !_onlyShortages; if (_onlyShortages) _onlySurpluses = false; RefreshNow(); });

            BloodlinesUIHelper.CreateButton(filterRow, "SurpToggle", _onlySurpluses ? "[x] Surpluses" : "[ ] Surpluses",
                12, _bodyFont, b1, _white, _onlySurpluses,
                new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-120f, 4f), new Vector2(-6f, -4f),
                () => { _onlySurpluses = !_onlySurpluses; if (_onlySurpluses) _onlyShortages = false; RefreshNow(); });

            if (market == null) return;

            if (isStaleView && pms == null)
            {
                RectTransform fogRow = AddRowBox(44f, new Color(0.11f, 0.10f, 0.09f, 0.85f));
                BloodlinesUIHelper.CreateText(fogRow, "Fog", "Market prices unknown. Send a caravan, sign a Trade Pact, or deploy a Spy Network (25+ border / 55+ all) to gather price reports.",
                    12, TextAnchor.MiddleCenter, WarnAmber, Vector2.zero, Vector2.one, new Vector2(16f, 0f), new Vector2(-16f, 0f), _bodyFont, FontStyle.Italic);
                return;
            }

            // Column headers
            RectTransform hdr = AddRowBox(26f, new Color(0.16f, 0.08f, 0.06f, 0.90f));
            BloodlinesUIHelper.CreateText(hdr, "Cols",
                "GOOD                        CAT           PRICE      VS BASE    STOCK/TGT     SUP/DEM     TREND / AGE",
                12, TextAnchor.MiddleLeft, BloodlinesUIHelper.GoldAccent,
                Vector2.zero, Vector2.one, new Vector2(12f, 0f), new Vector2(-12f, 0f), _bodyFont, FontStyle.Bold);

            int shown = 0;
            for (int i = 0; i < market.goods.Count; i++)
            {
                MarketGoodState gs = market.goods[i];
                CongiaGoodDef gDef = world.GetGood(gs.goodId);
                if (gDef == null) continue;
                StrategicGoodCategory cat = gDef.GetCategory();
                if (_categoryFilter >= 0 && (int)cat != _categoryFilter) continue;

                PerceivedGoodPrice pg = isStaleView && pms != null ? pms.GetGood(gs.goodId) : null;
                float dPrice = pg != null ? pg.price : gs.price;
                float dBase = pg != null ? pg.baseValue : gs.baseValue;
                float dStock = pg != null ? pg.stock : gs.stock;
                float dTgt = pg != null ? pg.targetStock : gs.targetStock;
                float dSup = pg != null ? pg.dailySupply : gs.dailySupply;
                float dDem = pg != null ? pg.dailyDemand : gs.dailyDemand;

                float ratio = dTgt > 0.001f ? dStock / dTgt : (dStock > 0f ? 2f : 0f);
                if (_onlyShortages && ratio >= 0.65f) continue;
                if (_onlySurpluses && ratio <= 1.35f) continue;

                Color bg = (shown % 2 == 0) ? new Color(0.10f, 0.10f, 0.10f, 0.85f) : new Color(0.13f, 0.12f, 0.11f, 0.85f);
                RectTransform row = AddRowBox(30f, bg);

                float vsBase = dBase > 0.0001f ? ((dPrice - dBase) / dBase) * 100f : 0f;
                Color pCol = isStaleView ? WarnAmber : (vsBase > 20f ? BadRed : (vsBase < -15f ? GoodGreen : BloodlinesUIHelper.MainWhite));
                string badge = ratio < 0.45f ? " [SHORT]" : (ratio > 1.6f ? " [SURP]" : "");
                string nameTxt = $"{gDef.name}{badge}";
                if (nameTxt.Length > 26) nameTxt = nameTxt.Substring(0, 26);

                string tail = isStaleView ? $"({mktAge}d ago)" : BuildSparkline(gs.priceHistory);
                string line = $"{nameTxt,-27} {cat,-12} {dPrice,6:0.00}   {vsBase,+5:0.0;-0.0;0.0}%   {dStock,5:0.0}/{dTgt,-5:0.0}   {dSup,4:0.0}/{dDem,-4:0.0}   {tail}";
                Text dataTxt = BloodlinesUIHelper.CreateText(row, "Data", line, 12, TextAnchor.MiddleLeft, pCol,
                    Vector2.zero, Vector2.one, new Vector2(12f, 0f), new Vector2(-12f, 0f), _bodyFont, FontStyle.Normal);
                dataTxt.raycastTarget = true;
                int capturedMktId = market.marketId;
                int capturedGoodId = gs.goodId;
                TooltipTrigger.AttachDynamic(dataTxt.gameObject, () => MathBreakdownBuilder.BuildMarketPrice(state, world, viewerKId, capturedMktId, capturedGoodId));
                shown++;
            }

            if (shown == 0)
            {
                RectTransform empty = AddRowBox(38f, new Color(0.10f, 0.10f, 0.10f, 0.7f));
                BloodlinesUIHelper.CreateText(empty, "Empty", "No goods match the current filter.", 13,
                    TextAnchor.MiddleCenter, BloodlinesUIHelper.MutedGrey, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, _bodyFont, FontStyle.Italic);
            }
        }

        private void AddFilterBtn(RectTransform parent, string label, int catValue, float x, float width)
        {
            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            bool active = _categoryFilter == catValue;
            BloodlinesUIHelper.CreateButton(parent, $"Cat{catValue}", label, 12, _bodyFont, b1, _white, active,
                new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(x, 4f), new Vector2(x + width, -4f),
                () => { _categoryFilter = catValue; RefreshNow(); });
        }

        private void CycleMarket(EconomyState econ, int dir)
        {
            if (econ.markets == null || econ.markets.Count == 0) return;
            int idx = 0;
            for (int i = 0; i < econ.markets.Count; i++)
            {
                if (econ.markets[i].marketId == _selectedMarketId) { idx = i; break; }
            }
            idx = (idx + dir + econ.markets.Count) % econ.markets.Count;
            _selectedMarketId = econ.markets[idx].marketId;
            _selectedFiefId = econ.markets[idx].centerFiefId;
            RefreshNow();
        }
    }
}
