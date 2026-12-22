using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace WarGame.Campaign
{
    public partial class DiplomacyTradeUI
    {
        // =====================================================================
        // TAB 2 — TWO-TIER TRADE & CONGIA MARKETS
        // =====================================================================

        private void RefreshTab2TradeAndMarkets(CampaignState state, CongiaWorldBlueprint world, LordState player, KingdomState myKingdom)
        {
            // 1. Top Summary: Strategic Goods & Charter Cap
            HashSet<StrategicGoodCategory> cats = FiefGovernanceSystem.GetLordStrategicCategories(state, world, player.id);
            List<LordTradeCharter> activeCharters = DiplomacyTradeSystem.GetActiveChartersForLord(state, player.id);
            int maxCharters = DiplomacyTradeSystem.GetMaxChartersForLord(state, player.id);

            float totalCharterIncome = 0f;
            for (int i = 0; i < activeCharters.Count; i++)
                totalCharterIncome += activeCharters[i].monthlyProfitEstimate;

            _charterCapSummaryText.text =
                $"Active Lord Trade Charters: {activeCharters.Count} / {maxCharters}   |   " +
                $"Est. Charter Revenue: <color=#66DD77>+{totalCharterIncome:0.#} uncia/mo</color>   |   " +
                $"Treasury: <color=#E8C257>{player.gold:0}u</color>";

            string stratStr = cats.Count > 0
                ? BuildingDatabase.GetStrategicSynergySummary(cats)
                : "None active yet — hold fiefs or establish Trade Charters in Food, Construction, Metal, Mounts, Luxury, Naval, or Supply goods!";
            _strategicGoodsSummaryText.text = $"<b>Active Strategic Good Bonuses:</b> {stratStr}";

            // 2. Active Lord Trade Charters List
            ClearChildren(_activeChartersContent);
            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesButtonSprites b2 = _theme != null ? _theme.button2 : default;

            if (activeCharters.Count == 0)
            {
                RectTransform empty = CreateCardRow(_activeChartersContent, "NoCharters", 70f, false);
                BloodlinesUIHelper.CreateText(empty, "Txt",
                    "You have no active Trade Charters.\nUse the composer on the right to export your fiefs' Congia goods for monthly profit & strategic bonuses!",
                    13, TextAnchor.MiddleCenter, BloodlinesUIHelper.MutedGrey,
                    Vector2.zero, Vector2.one, new Vector2(10f, 4f), new Vector2(-10f, -4f), _bodyFont, FontStyle.Italic);
            }
            else
            {
                for (int i = 0; i < activeCharters.Count; i++)
                {
                    LordTradeCharter ch = activeCharters[i];
                    int chId = ch.charterId;
                    CongiaFiefDef srcDef = world.GetFief(ch.sourceFiefId);
                    CongiaMarketDef mktDef = world.GetMarket(ch.targetMarketId);
                    CongiaGoodDef goodDef = world.GetGood(ch.goodId);
                    KingdomState dstK = state.GetKingdom(ch.targetKingdomId);

                    string srcName = srcDef != null ? srcDef.DisplayName : $"Fief #{ch.sourceFiefId}";
                    string mktName = mktDef != null ? mktDef.name : $"Market #{ch.targetMarketId}";
                    string goodName = goodDef != null ? goodDef.name : $"Good #{ch.goodId}";
                    string dstKName = dstK != null ? dstK.name : "";
                    string tagStr = ch.strategicCategory != StrategicGoodCategory.None
                        ? $" <color=#88CCEE>[{ch.strategicCategory}]</color>"
                        : string.Empty;

                    RectTransform row = CreateCardRow(_activeChartersContent, $"Charter_{chId}", 64f, false);
                    BloodlinesUIHelper.CreateText(row, "Info",
                        $"<b>{goodName}</b>{tagStr} — <color=#66DD77>+{ch.monthlyProfitEstimate:0.#} u/mo</color>\n" +
                        $"<size=12><color=#C0C0C0>{srcName}  ->  {mktName} ({dstKName})</color></size>",
                        13, TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                        new Vector2(0f, 0f), new Vector2(0.76f, 1f), new Vector2(10f, 2f), new Vector2(-4f, -2f),
                        _bodyFont, FontStyle.Normal);

                    BloodlinesUIHelper.CreateButton(row, $"Cancel_{chId}", "Cancel", 13, _bodyFont, b1, _white, false,
                        new Vector2(0.77f, 0.16f), new Vector2(0.98f, 0.84f), Vector2.zero, Vector2.zero,
                        () =>
                        {
                            if (DiplomacyTradeSystem.CancelTradeCharter(state, player.id, chId))
                            {
                                _manager.NotifyStateChanged($"Canceled {goodName} trade charter.");
                                SetStatus($"Canceled {goodName} charter to {mktName}.");
                                RefreshNow();
                            }
                        });
                }
            }

            // 3. Kingdom Trade Pacts & Embargoes Strip
            var pacts = new List<string>();
            var embargoes = new List<string>();
            if (state.kingdoms != null)
            {
                for (int i = 0; i < state.kingdoms.Count; i++)
                {
                    KingdomState other = state.kingdoms[i];
                    if (other == null || other.id == myKingdom.id) continue;
                    DiplomacyTradeSystem.GetEffectiveTariff(state, myKingdom.id, other.id, out bool isEmb);
                    KingdomTradeDeal deal = state.GetTradeDeal(myKingdom.id, other.id);
                    if (isEmb)
                        embargoes.Add(other.name);
                    else if (deal != null && deal.isTradePact)
                        pacts.Add(other.name);
                }
            }
            _kingdomDealsSummaryText.text =
                $"<color=#66DD77>Trade Pacts (0% Tariff):</color> {(pacts.Count > 0 ? string.Join(", ", pacts) : "None")}\n" +
                $"<color=#EE5555>Embargoes / War Blocks:</color> {(embargoes.Count > 0 ? string.Join(", ", embargoes) : "None")}";

            // 4. New Charter Composer: Step 1 (Source Owned Fiefs)
            ClearChildren(_sourceFiefsContent);
            List<FiefState> ownedFiefs = state.GetFiefsOwnedByLord(player.id);
            ownedFiefs.RemoveAll(f => f == null || f.IsOccupied || (f.siege != null && f.siege.active));

            if (ownedFiefs.Count == 0)
            {
                _selectedSourceFiefId = -1;
                _selectedGoodId = -1;
                _selectedTargetMarketId = -1;
                ClearChildren(_localGoodsContent);
                ClearChildren(_targetMarketsContent);
                _charterPreviewText.text = "You must hold at least one unoccupied, unbesieged fief to establish a Trade Charter.";
                _establishCharterBtn.button.interactable = false;
                return;
            }

            if (!ownedFiefs.Exists(f => f.fiefId == _selectedSourceFiefId))
                _selectedSourceFiefId = ownedFiefs[0].fiefId;

            for (int i = 0; i < ownedFiefs.Count; i++)
            {
                FiefState f = ownedFiefs[i];
                int fid = f.fiefId;
                CongiaFiefDef fDef = world.GetFief(fid);
                string fName = fDef != null ? fDef.DisplayName : $"Fief #{fid}";
                int gCount = fDef != null && fDef.localGoodIds != null ? fDef.localGoodIds.Length : 0;
                bool isSel = fid == _selectedSourceFiefId;

                StyledButton fb = BloodlinesUIHelper.CreateButton(_sourceFiefsContent, $"SrcF_{fid}",
                    $"<b>{fName}</b> <size=11>({f.tier}, {gCount} goods)</size>", 13, _bodyFont, b2, _white, isSel,
                    Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                    () =>
                    {
                        _selectedSourceFiefId = fid;
                        _selectedGoodId = -1;
                        RefreshNow();
                    });
                fb.label.alignment = TextAnchor.MiddleLeft;
                SetRowHeight(fb.button.gameObject, 36f);
            }

            // 5. Step 2: Local Congia Goods of selected source fief
            ClearChildren(_localGoodsContent);
            CongiaFiefDef selFiefDef = world.GetFief(_selectedSourceFiefId);
            var candidateGoodIds = new List<int>();
            if (selFiefDef != null && selFiefDef.localGoodIds != null && selFiefDef.localGoodIds.Length > 0)
            {
                for (int i = 0; i < selFiefDef.localGoodIds.Length; i++)
                {
                    if (!candidateGoodIds.Contains(selFiefDef.localGoodIds[i]))
                        candidateGoodIds.Add(selFiefDef.localGoodIds[i]);
                }
            }
            else if (world.goods != null)
            {
                for (int i = 0; i < Math.Min(6, world.goods.Count); i++)
                    candidateGoodIds.Add(world.goods[i].id);
            }

            if (!candidateGoodIds.Contains(_selectedGoodId))
                _selectedGoodId = candidateGoodIds.Count > 0 ? candidateGoodIds[0] : -1;

            for (int i = 0; i < candidateGoodIds.Count; i++)
            {
                int gid = candidateGoodIds[i];
                CongiaGoodDef gDef = world.GetGood(gid);
                if (gDef == null) continue;
                StrategicGoodCategory cat = gDef.GetCategory();
                string catTag = cat != StrategicGoodCategory.None ? $" <color=#88CCEE>[{cat}]</color>" : "";
                bool isSel = gid == _selectedGoodId;

                StyledButton gb = BloodlinesUIHelper.CreateButton(_localGoodsContent, $"Good_{gid}",
                    $"<b>{gDef.name}</b>{catTag} <size=11>(Base {gDef.baseValue:0.#}u)</size>", 13, _bodyFont, b2, _white, isSel,
                    Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                    () =>
                    {
                        _selectedGoodId = gid;
                        RefreshNow();
                    });
                gb.label.alignment = TextAnchor.MiddleLeft;
                SetRowHeight(gb.button.gameObject, 36f);
            }

            // 6. Step 3: Target Congia Markets (evaluated & sorted by profit desc, unblocked first)
            ClearChildren(_targetMarketsContent);
            var evaluated = new List<MarketEvalRow>();
            if (world.markets != null && _selectedGoodId > 0)
            {
                for (int i = 0; i < world.markets.Count; i++)
                {
                    CongiaMarketDef mkt = world.markets[i];
                    if (mkt == null) continue;
                    float est = DiplomacyTradeSystem.EstimateCharterProfit(
                        state, world, _selectedSourceFiefId, mkt.id, _selectedGoodId,
                        out float tariff, out bool blocked, out string blockReason);
                    float dist = world.DistanceBetweenFiefs(_selectedSourceFiefId, mkt.centerFiefId);
                    FiefState mFief = state.GetFief(mkt.centerFiefId);
                    int mKid = mFief != null ? mFief.EffectiveControllerKingdomId : -1;
                    KingdomState mK = state.GetKingdom(mKid);

                    evaluated.Add(new MarketEvalRow
                    {
                        market = mkt,
                        kingdomName = mK != null ? mK.name : "Neutral",
                        profit = est,
                        tariff = tariff,
                        distance = dist,
                        blocked = blocked,
                        blockReason = blockReason
                    });
                }
            }

            evaluated.Sort((a, b) =>
            {
                if (a.blocked != b.blocked) return a.blocked.CompareTo(b.blocked);
                int cmp = b.profit.CompareTo(a.profit);
                return cmp != 0 ? cmp : a.distance.CompareTo(b.distance);
            });

            if (!evaluated.Exists(m => m.market.id == _selectedTargetMarketId))
                _selectedTargetMarketId = evaluated.Count > 0 ? evaluated[0].market.id : -1;

            // Render top 30 markets (keeps scroll crisp and shows best profitable + blocked examples)
            int renderLimit = Math.Min(35, evaluated.Count);
            MarketEvalRow selectedRow = default;
            bool hasSelectedRow = false;

            for (int i = 0; i < evaluated.Count; i++)
            {
                if (evaluated[i].market.id == _selectedTargetMarketId)
                {
                    selectedRow = evaluated[i];
                    hasSelectedRow = true;
                    break;
                }
            }

            for (int i = 0; i < renderLimit; i++)
            {
                MarketEvalRow item = evaluated[i];
                int mktId = item.market.id;
                bool isSel = mktId == _selectedTargetMarketId;

                string profitPart = item.blocked
                    ? $"<color=#EE5555>BLOCKED ({item.blockReason})</color>"
                    : $"<color=#66DD77>+{item.profit:0.#} u/mo</color>  |  Tariff {Math.Round(item.tariff * 100f)}%";

                string lbl = $"<b>{item.market.name}</b> ({item.kingdomName}) — {profitPart}  <size=11><color=#A8A8A8>| Dist {item.distance:0.0}</color></size>";
                StyledButton mb = BloodlinesUIHelper.CreateButton(_targetMarketsContent, $"Mkt_{mktId}", lbl, 12, _bodyFont, b2, _white, isSel,
                    Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                    () =>
                    {
                        _selectedTargetMarketId = mktId;
                        RefreshNow();
                    });
                mb.label.alignment = TextAnchor.MiddleLeft;
                SetRowHeight(mb.button.gameObject, 36f);
            }

            // 7. Route Preview & Establish Button
            CongiaGoodDef selGood = world.GetGood(_selectedGoodId);
            bool underCap = activeCharters.Count < maxCharters;
            bool hasGold = player.gold >= DiplomacyTradeSystem.CharterSetupFee;

            if (!hasSelectedRow || selGood == null || selFiefDef == null)
            {
                _charterPreviewText.text = "Select a source fief, local Congia good, and target market.";
                _establishCharterBtn.button.interactable = false;
            }
            else if (selectedRow.blocked)
            {
                _charterPreviewText.text =
                    $"<b>Route Blocked:</b> {selFiefDef.DisplayName} ({selGood.name}) -> {selectedRow.market.name} — <color=#EE5555>{selectedRow.blockReason}</color>";
                _establishCharterBtn.button.interactable = false;
            }
            else
            {
                string warn = !underCap
                    ? " <color=#EE5555>(Charter cap reached!)</color>"
                    : (!hasGold ? $" <color=#EE5555>(Need {DiplomacyTradeSystem.CharterSetupFee:0}u!)</color>" : "");

                _charterPreviewText.text =
                    $"<b>Route:</b> {selFiefDef.DisplayName} -> {selectedRow.market.name} ({selectedRow.kingdomName})  |  <b>Good:</b> {selGood.name}\n" +
                    $"<b>Est. Profit:</b> <color=#66DD77>+{selectedRow.profit:0.#} uncia/mo</color> (Tariff {Math.Round(selectedRow.tariff * 100f)}%)  |  Setup: {DiplomacyTradeSystem.CharterSetupFee:0}u{warn}";
                _establishCharterBtn.button.interactable = underCap && hasGold;
            }
        }

        private void OnEstablishCharterClicked()
        {
            if (_manager == null || _manager.State == null || _manager.World == null) return;
            LordState player = _manager.State.GetPlayerLord();
            if (player == null) return;

            if (DiplomacyTradeSystem.CreateTradeCharter(
                _manager.State, _manager.World, player.id,
                _selectedSourceFiefId, _selectedTargetMarketId, _selectedGoodId,
                out LordTradeCharter created, out string reason))
            {
                _manager.NotifyStateChanged(reason);
                SetStatus(reason);
                RefreshNow();
            }
            else
            {
                SetStatus(reason);
                RefreshNow();
            }
        }

        private struct MarketEvalRow
        {
            public CongiaMarketDef market;
            public string kingdomName;
            public float profit;
            public float tariff;
            public float distance;
            public bool blocked;
            public string blockReason;
        }

        // =====================================================================
        // HELPERS
        // =====================================================================

        private static int GetPrimaryEnemyKingdomId(WarState war, int myKingdomId)
        {
            if (war == null) return -1;
            List<int> enemies = war.IsAttacker(myKingdomId) ? war.defenderKingdomIds : war.attackerKingdomIds;
            return enemies != null && enemies.Count > 0 ? enemies[0] : -1;
        }

        private static WarState FindActiveWarById(CampaignState state, int warId)
        {
            if (state == null || state.wars == null) return null;
            for (int i = 0; i < state.wars.Count; i++)
            {
                if (state.wars[i] != null && state.wars[i].isActive && state.wars[i].warId == warId)
                    return state.wars[i];
            }
            return null;
        }

        private static List<FiefState> GetEligibleOccupiedFiefs(CampaignState state, WarState war, int myKingdomId)
        {
            var list = new List<FiefState>();
            if (state == null || state.fiefs == null || war == null) return list;
            bool amAttacker = war.IsAttacker(myKingdomId);

            for (int i = 0; i < state.fiefs.Count; i++)
            {
                FiefState f = state.fiefs[i];
                if (f == null || !f.IsOccupied) continue;
                if (!war.AreOpponents(myKingdomId, f.ownerKingdomId)) continue;
                bool occupiedByMySide = amAttacker
                    ? war.IsAttacker(f.occupierKingdomId)
                    : war.IsDefender(f.occupierKingdomId);
                if (occupiedByMySide)
                    list.Add(f);
            }
            return list;
        }

        private static List<KingdomState> GetEligibleEnemyVassals(CampaignState state, WarState war, int myKingdomId, int enemyLeaderId)
        {
            var list = new List<KingdomState>();
            if (state == null || state.kingdoms == null || war == null) return list;

            for (int i = 0; i < state.kingdoms.Count; i++)
            {
                KingdomState k = state.kingdoms[i];
                if (k == null || k.suzerainKingdomId <= 0 || k.id == myKingdomId) continue;
                if (war.AreOpponents(myKingdomId, k.suzerainKingdomId) || k.suzerainKingdomId == enemyLeaderId)
                    list.Add(k);
            }
            return list;
        }

        private static void CountOccupiedFiefsForWar(CampaignState state, WarState war, out int atkOcc, out int defOcc)
        {
            atkOcc = 0;
            defOcc = 0;
            if (state == null || state.fiefs == null || war == null) return;
            for (int i = 0; i < state.fiefs.Count; i++)
            {
                FiefState f = state.fiefs[i];
                if (f == null || !f.IsOccupied) continue;
                if (war.IsAttacker(f.occupierKingdomId) && war.IsDefender(f.ownerKingdomId))
                    atkOcc++;
                else if (war.IsDefender(f.occupierKingdomId) && war.IsAttacker(f.ownerKingdomId))
                    defOcc++;
            }
        }

        private static List<string> GetVassalNames(CampaignState state, int suzerainId)
        {
            var names = new List<string>();
            if (state == null || state.kingdoms == null) return names;
            for (int i = 0; i < state.kingdoms.Count; i++)
            {
                KingdomState k = state.kingdoms[i];
                if (k != null && k.suzerainKingdomId == suzerainId)
                    names.Add(k.name);
            }
            return names;
        }

        private static string JoinKingdomNames(CampaignState state, List<int> ids)
        {
            if (ids == null || ids.Count == 0) return "None";
            var names = new List<string>(ids.Count);
            for (int i = 0; i < ids.Count; i++)
            {
                KingdomState k = state.GetKingdom(ids[i]);
                names.Add(k != null ? k.name : $"#{ids[i]}");
            }
            return string.Join(", ", names);
        }

        private static string ColorStance(DiplomaticStance stance)
        {
            switch (stance)
            {
                case DiplomaticStance.War: return "<color=#EE4444>War</color>";
                case DiplomaticStance.Rival: return "<color=#E88855>Rival</color>";
                case DiplomaticStance.Suspicion: return "<color=#D8B066>Suspicion</color>";
                case DiplomaticStance.Friendly: return "<color=#77CC88>Friendly</color>";
                case DiplomaticStance.Ally: return "<color=#55EE77>Ally</color>";
                case DiplomaticStance.Suzerain: return "<color=#E8C257>Suzerain</color>";
                case DiplomaticStance.Vassal: return "<color=#88CCEE>Vassal</color>";
                default: return "<color=#CCCCCC>Neutral</color>";
            }
        }

        private void AddSectionHeader(Transform parent, string title)
        {
            GameObject go = new GameObject("SecHdr");
            go.transform.SetParent(parent, false);
            SetRowHeight(go, 24f);
            BloodlinesUIHelper.CreateText(go.transform, "Txt", title, 14, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.GoldAccent,
                Vector2.zero, Vector2.one, new Vector2(4f, 0f), new Vector2(-4f, 0f), _bodyFont, FontStyle.Bold);
        }

        private RectTransform CreateCardRow(Transform parent, string name, float height, bool redOutline)
        {
            RectTransform rt = BloodlinesUIHelper.CreatePanel(parent, name, _theme, _white,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, useMainMenuFrame: false, redOutline: redOutline);
            SetRowHeight(rt.gameObject, height);
            return rt;
        }

        private static void SetRowHeight(GameObject go, float height)
        {
            LayoutElement le = go.GetComponent<LayoutElement>();
            if (le == null) le = go.AddComponent<LayoutElement>();
            le.minHeight = height;
            le.preferredHeight = height;
            RectTransform rt = go.GetComponent<RectTransform>();
            if (rt != null)
                rt.sizeDelta = new Vector2(rt.sizeDelta.x, height);
        }

        private static GameObject CreateStretchContainer(Transform parent, string name)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            return go;
        }

        private void SetStatus(string msg)
        {
            if (_statusText != null)
                _statusText.text = msg ?? string.Empty;
            _statusTimer = string.IsNullOrEmpty(msg) ? 0f : 6f;
        }

        private static Color ParseHexColor(string hex, Color fallback)
        {
            if (!string.IsNullOrEmpty(hex) && ColorUtility.TryParseHtmlString(hex, out Color parsed))
                return parsed;
            return fallback;
        }

        private static bool IsTypingInInputField()
        {
            if (EventSystem.current == null || EventSystem.current.currentSelectedGameObject == null)
                return false;
            return EventSystem.current.currentSelectedGameObject.GetComponent<InputField>() != null;
        }

        private static void ClearChildren(Transform parent)
        {
            if (parent == null) return;
            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                Transform child = parent.GetChild(i);
                child.gameObject.SetActive(false);
                child.SetParent(null, false);
                Destroy(child.gameObject);
            }
        }
    }
}
