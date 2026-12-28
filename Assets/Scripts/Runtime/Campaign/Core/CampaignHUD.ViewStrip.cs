using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace WarGame.Campaign
{
    public partial class CampaignHUD
    {
        private readonly Dictionary<CampaignMapView, StyledButton> _viewButtons = new Dictionary<CampaignMapView, StyledButton>();
        private RectTransform _viewSwitcherRt;
        private RectTransform _contextStripRt;
        private Text _contextKpiText;
        private StyledButton _contextActionBtn;
        private GameObject _goodFilterObj;
        private Text _goodFilterText;
        private RectTransform _legendRt;
        private Text _legendText;

        private void BuildViewSwitcherAndContextStrip(Transform parent)
        {
            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;

            // 1. 3-View Pill Switcher above the bottom-right sub-mode bar
            _viewSwitcherRt = BloodlinesUIHelper.CreatePanel(parent, "CampaignViewSwitcher", _theme, _white,
                new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(-600f, 56f), new Vector2(-8f, 92f), useMainMenuFrame: false, redOutline: true);

            GameObject vRow = new GameObject("ViewBtns");
            vRow.transform.SetParent(_viewSwitcherRt, false);
            RectTransform vRt = vRow.AddComponent<RectTransform>();
            vRt.anchorMin = Vector2.zero;
            vRt.anchorMax = Vector2.one;
            vRt.offsetMin = new Vector2(6f, 4f);
            vRt.offsetMax = new Vector2(-6f, -4f);
            HorizontalLayoutGroup vHlg = vRow.AddComponent<HorizontalLayoutGroup>();
            vHlg.spacing = 6f;
            vHlg.childControlWidth = true;
            vHlg.childControlHeight = true;
            vHlg.childForceExpandWidth = true;
            vHlg.childForceExpandHeight = true;

            _viewButtons.Clear();
            AddViewButton(vRt, CampaignMapView.Campaign, "Campaign", "War fronts, armies, and sieges map view.", "F1", b3);
            AddViewButton(vRt, CampaignMapView.Politics, "Politics", "Diplomacy, lords, and realm loyalty map view.", "F2", b3);
            AddViewButton(vRt, CampaignMapView.Economy, "Economy", "Trade prosperity, prices, deficits, and flow map view.", "F3", b3);

            // 2. Compact Contextual KPI Strip (with Economy Good Filter & Quick Modal Button)
            _contextStripRt = BloodlinesUIHelper.CreatePanel(parent, "ViewContextStrip", _theme, _white,
                new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(-600f, 96f), new Vector2(-8f, 134f), useMainMenuFrame: false, redOutline: false);

            _contextKpiText = BloodlinesUIHelper.CreateText(_contextStripRt, "Kpi", "", 11, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 0f), new Vector2(0.62f, 1f), new Vector2(10f, 2f), new Vector2(-4f, -2f),
                _bodyFont, FontStyle.Normal);

            // Economy-only Trade Good cycler
            _goodFilterObj = new GameObject("GoodFilter");
            _goodFilterObj.transform.SetParent(_contextStripRt, false);
            RectTransform gfRt = _goodFilterObj.AddComponent<RectTransform>();
            gfRt.anchorMin = new Vector2(0.56f, 0.14f);
            gfRt.anchorMax = new Vector2(0.84f, 0.86f);
            gfRt.offsetMin = Vector2.zero;
            gfRt.offsetMax = Vector2.zero;

            BloodlinesUIHelper.CreateButton(gfRt, "PrevGood", "<", 11, _bodyFont, b1, _white, false,
                new Vector2(0f, 0f), new Vector2(0.18f, 1f), Vector2.zero, Vector2.zero,
                () => CycleEconomyGood(-1));
            _goodFilterText = BloodlinesUIHelper.CreateText(gfRt, "GoodLbl", "All Goods", 10, TextAnchor.MiddleCenter,
                BloodlinesUIHelper.GoldAccent,
                new Vector2(0.18f, 0f), new Vector2(0.82f, 1f), Vector2.zero, Vector2.zero,
                _bodyFont, FontStyle.Bold);
            BloodlinesUIHelper.CreateButton(gfRt, "NextGood", ">", 11, _bodyFont, b1, _white, false,
                new Vector2(0.82f, 0f), new Vector2(1f, 1f), Vector2.zero, Vector2.zero,
                () => CycleEconomyGood(1));

            _contextActionBtn = BloodlinesUIHelper.CreateButton(_contextStripRt, "CtxAction", "Warhost", 11, _bodyFont,
                b1, _white, false,
                new Vector2(0.85f, 0.14f), new Vector2(0.99f, 0.86f), Vector2.zero, Vector2.zero,
                OnContextActionClicked);

            // 3. Dynamic Legend Strip
            _legendRt = BloodlinesUIHelper.CreatePanel(parent, "MapModeLegend", _theme, _white,
                new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(-600f, 138f), new Vector2(-8f, 166f), useMainMenuFrame: false, redOutline: false);
            _legendText = BloodlinesUIHelper.CreateText(_legendRt, "LegendTxt", "", 11, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.MainWhite,
                Vector2.zero, Vector2.one, new Vector2(10f, 0f), new Vector2(-10f, 0f),
                _bodyFont, FontStyle.Normal);
            _legendText.raycastTarget = false;
        }

        private void AddViewButton(Transform parent, CampaignMapView view, string label, string tipSummary, string hotkey, BloodlinesButtonSprites sprites)
        {
            StyledButton sb = BloodlinesUIHelper.CreateButton(parent, $"View_{view}", label, 13, _bodyFont,
                sprites, _white, view == CampaignMapView.Campaign, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                () => _manager?.SetMapView(view));
            TooltipTrigger.Attach(sb.button.gameObject, $"{label} View", tipSummary, hotkey);
            _viewButtons[view] = sb;
        }

        public RectTransform GetViewButtonRect(CampaignMapView view)
        {
            if (_viewButtons.TryGetValue(view, out StyledButton sb) && sb.button != null)
                return sb.button.GetComponent<RectTransform>();
            return null;
        }

        private void CycleEconomyGood(int delta)
        {
            if (_manager == null || _manager.World?.goods == null || _manager.World.goods.Count == 0) return;
            List<CongiaGoodDef> goods = _manager.World.goods;
            int curId = _manager.SelectedEconomyGoodId;
            int curIdx = -1; // -1 represents All Goods
            for (int i = 0; i < goods.Count; i++)
            {
                if (goods[i] != null && goods[i].id == curId) { curIdx = i; break; }
            }

            int total = goods.Count + 1;
            int nextSlot = ((curIdx + 1) + delta + total) % total; // 0 = All Goods, 1..N = goods[i-1]
            int nextGoodId = nextSlot == 0 ? -1 : goods[nextSlot - 1].id;
            _manager.SetSelectedEconomyGood(nextGoodId);
        }

        private void OnContextActionClicked()
        {
            if (_manager == null) return;
            switch (_manager.ActiveView)
            {
                case CampaignMapView.Politics:
                    _manager.OpenPoliticsModal(0);
                    break;
                case CampaignMapView.Economy:
                    _manager.OpenEconomyModal(0);
                    break;
                case CampaignMapView.Campaign:
                default:
                    _manager.OpenWarhostModal();
                    break;
            }
        }

        private void RefreshViewChrome(CampaignState state, CongiaWorldBlueprint world, LordState player)
        {
            CampaignMapView activeView = _manager != null ? _manager.ActiveView : CampaignMapView.Campaign;
            MapMode activeMode = _manager != null ? _manager.ActiveMapMode : MapMode.Political;

            foreach (var kvp in _viewButtons)
                BloodlinesUIHelper.SetButtonActiveStyle(kvp.Value, _white, kvp.Key == activeView);

            // Show only the active View's sub-modes inside the bottom-right sub-mode bar
            MapMode[] allowed = CampaignEnumHelpers.GetModesForView(activeView);
            foreach (var kvp in _mapModeButtons)
            {
                bool inView = Array.IndexOf(allowed, kvp.Key) >= 0;
                kvp.Value.button.gameObject.SetActive(inView);
                if (inView)
                    BloodlinesUIHelper.SetButtonActiveStyle(kvp.Value, _white, kvp.Key == activeMode);
            }

            // Update Context Strip KPIs & Economy Good Filter
            bool isEconomy = activeView == CampaignMapView.Economy;
            if (_goodFilterObj != null) _goodFilterObj.SetActive(isEconomy);

            if (_contextKpiText != null && state != null)
            {
                if (activeView == CampaignMapView.Campaign)
                {
                    int activeWars = 0;
                    if (state.wars != null)
                        for (int i = 0; i < state.wars.Count; i++) if (state.wars[i] != null && state.wars[i].isActive) activeWars++;
                    int sieges = 0;
                    if (state.fiefs != null)
                        for (int i = 0; i < state.fiefs.Count; i++) if (state.fiefs[i]?.siege != null && state.fiefs[i].siege.active) sieges++;
                    int soldiers = player?.army != null ? LogisticsSystem.GetSoldierCount(player.army) : 0;
                    float daysSup = player?.army != null ? LogisticsSystem.ComputeDaysRemaining(state, world, player) : 0f;
                    _contextKpiText.text = $"<b>Wars:</b> {activeWars}  •  <b>Sieges:</b> {sieges}  •  <b>Host:</b> {soldiers}  •  <b>Supply:</b> {daysSup:0}d";
                    if (_contextActionBtn.label != null) _contextActionBtn.label.text = "Warhost";
                }
                else if (activeView == CampaignMapView.Politics)
                {
                    int openMotions = 0;
                    if (state.motions != null && player != null)
                        for (int i = 0; i < state.motions.Count; i++) if (state.motions[i] != null && !state.motions[i].resolved && state.motions[i].kingdomId == player.kingdomId) openMotions++;
                    KingdomState k = player != null ? state.GetKingdom(player.kingdomId) : null;
                    int factions = k?.factions != null ? k.factions.Count : 0;
                    _contextKpiText.text = $"<b>Inf:</b> {(player != null ? player.influence : 0f):0}  •  <b>Motions:</b> {openMotions}  •  <b>Factions:</b> {factions}";
                    if (_contextActionBtn.label != null) _contextActionBtn.label.text = "Council";
                }
                else
                {
                    int caravans = 0;
                    if (state.economy?.caravans != null)
                        for (int i = 0; i < state.economy.caravans.Count; i++) if (state.economy.caravans[i] != null && state.economy.caravans[i].state == CaravanState.InTransit) caravans++;
                    _contextKpiText.text = $"<b>Gold:</b> {(player != null ? player.gold : 0f):0}u  •  <b>Caravans:</b> {caravans}";
                    if (_contextActionBtn.label != null) _contextActionBtn.label.text = "Ledger";
                    if (_goodFilterText != null)
                    {
                        int gid = _manager != null ? _manager.SelectedEconomyGoodId : -1;
                        CongiaGoodDef gDef = (gid > 0 && world != null) ? world.GetGood(gid) : null;
                        _goodFilterText.text = gDef != null ? gDef.name : "All Goods";
                    }
                }
            }

            if (_legendText != null)
            {
                _legendText.text = BuildLegendText(activeMode, world, _manager != null ? _manager.SelectedEconomyGoodId : -1);
            }
        }

        private static string BuildLegendText(MapMode mode, CongiaWorldBlueprint world, int goodId)
        {
            string goodTag = string.Empty;
            if (goodId > 0 && world != null)
            {
                CongiaGoodDef g = world.GetGood(goodId);
                if (g != null) goodTag = $" ({g.name})";
            }

            switch (mode)
            {
                case MapMode.Political:
                    return "<b>Legend:</b> Realm colors  •  Full army banners & siege alerts";
                case MapMode.WarFronts:
                    return "<b>War Fronts:</b> <color=#F08A28>■</color> Besieged  <color=#E04630>■</color> Occupied  <color=#A8322D>■</color> Enemy  <color=#3A72A8>■</color> Allied  <color=#A89F8D>■</color> Peace";
                case MapMode.Terrain:
                    return "<b>Terrain:</b> Antique parchment relief  •  Rivers, roads & mountain passes";
                case MapMode.Diplomacy:
                    return "<b>Diplomacy:</b> Green Ally/Friendly  •  Red War/Rival  •  Grey Neutral";
                case MapMode.FiefOwnership:
                    return "<b>Lords/Fiefs:</b> Vassal colors  •  Gold highlight marks your demesne";
                case MapMode.LoyaltyAndFactions:
                    return "<b>Loyalty:</b> <color=#D1332E>■</color> Unrest  <color=#E6B838>■</color> Wavering  <color=#38AD66>■</color> Loyal  <color=#A040B0>■</color> Rebel Faction";
                case MapMode.TradeProsperity:
                    return "<b>Trade:</b> <color=#D6BF8F>■</color> Poor  <color=#E6B338>■</color> Developing  <color=#2EA861>■</color> Prosperous  •  Rings = Markets";
                case MapMode.PriceHeatmap:
                    return $"<b>Prices{goodTag}:</b> <color=#33B86B>■</color> Cheap  <color=#EBCC47>■</color> Fair  <color=#DB382E>■</color> Expensive  <color=#73737A>■</color> Unavailable";
                case MapMode.SupplyDeficit:
                    return $"<b>Supply{goodTag}:</b> <color=#D12E2E>■</color> Deficit  <color=#EBB83D>■</color> Tight  <color=#2EAD6B>■</color> Surplus  <color=#73737A>■</color> Unavailable";
                case MapMode.TradeFlow:
                    return "<b>Trade Flows:</b> <color=#424D61>■</color> Low  →  <color=#38D1EB>■</color> High monthly turnover";
                default:
                    return string.Empty;
            }
        }
    }
}
