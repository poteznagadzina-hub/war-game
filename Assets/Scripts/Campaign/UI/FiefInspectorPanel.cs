using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace WarGame.Campaign
{
    /// <summary>
    /// Right-side Bloodlines drawer (~444px wide) displaying complete strategic, economic,
    /// construction, investment, siege, and diplomatic controls for any inspected Congia fief,
    /// paired with a dedicated side-by-side Building Construction sub-panel for silky-smooth scrolling.
    /// </summary>
    public class FiefInspectorPanel : MonoBehaviour
    {
        private static readonly Color ToastRed = new Color(0.92f, 0.32f, 0.26f, 1f);

        private BloodlinesUITheme _theme;
        private CampaignManager _manager;
        private Font _displayFont;
        private Font _bodyFont;
        private Sprite _white;

        // Main Inspector Drawer
        private GameObject _panelRoot;
        private Image _headerSwatchImg;
        private Text _headerTitleText;
        private Text _headerSubText;
        private ScrollRect _scrollRect;
        private RectTransform _bodyContent;

        // Dedicated Side-by-Side Building Construction Sub-Panel
        private GameObject _buildMenuRoot;
        private Text _buildMenuSubText;
        private ScrollRect _buildScrollRect;
        private RectTransform _buildListContent;

        // Lightweight in-place live references (updated without destroying/rebuilding scroll content)
        private Text _liveGarrisonText;
        private Image _liveGarrisonFill;
        private Text _liveSiegeText;
        private Image _liveSiegeFill;
        private Text _liveEconomyStatsText;
        private readonly List<(InvestmentDefinition def, Text label, Button button)> _liveInvestmentButtons
            = new List<(InvestmentDefinition, Text, Button)>(4);

        private bool _isOpen;
        private int _inspectedFiefId = -1;
        private bool _showBuildPicker;

        private bool _hasBodySignature;
        private int _lastBodySignature;
        private bool _hasBuildMenuSignature;
        private int _lastBuildMenuSignature;

        public bool IsOpen => _isOpen && _panelRoot != null && _panelRoot.activeSelf;
        public int InspectedFiefId => _inspectedFiefId;

        public void Initialize(Transform canvasRoot, BloodlinesUITheme theme, CampaignManager manager)
        {
            _theme = theme;
            _manager = manager;

            Font fallback = ProceduralArt.GetGameFont();
            _displayFont = theme != null && theme.displayFont != null ? theme.displayFont : fallback;
            _bodyFont = theme != null && theme.bodyFont != null ? theme.bodyFont : fallback;
            _white = ProceduralArt.GetWhitePixel();

            BuildUI(canvasRoot);
            Hide();
        }

        public void ShowFief(int fiefId)
        {
            if (_panelRoot == null || fiefId <= 0)
            {
                Hide();
                return;
            }

            bool switchedFief = _inspectedFiefId != fiefId || !_isOpen;
            _inspectedFiefId = fiefId;
            if (switchedFief)
            {
                _showBuildPicker = false;
                _hasBodySignature = false;
                _hasBuildMenuSignature = false;
                if (_buildMenuRoot != null) _buildMenuRoot.SetActive(false);
            }

            _isOpen = true;
            _panelRoot.SetActive(true);
            RefreshInternal(forceRebuild: switchedFief, resetBodyScroll: switchedFief, resetBuildScroll: switchedFief);
        }

        public void Hide()
        {
            _isOpen = false;
            _inspectedFiefId = -1;
            _showBuildPicker = false;
            _hasBodySignature = false;
            _hasBuildMenuSignature = false;
            ClearLiveRefs();

            if (_panelRoot != null)
            {
                _panelRoot.SetActive(false);
            }
            if (_buildMenuRoot != null)
            {
                _buildMenuRoot.SetActive(false);
            }
        }

        public void RefreshNow()
        {
            RefreshInternal(forceRebuild: false, resetBodyScroll: false, resetBuildScroll: false);
        }

        private void RefreshInternal(bool forceRebuild, bool resetBodyScroll, bool resetBuildScroll)
        {
            if (!IsOpen || _manager == null || _manager.State == null || _manager.World == null)
                return;

            CampaignState state = _manager.State;
            CongiaWorldBlueprint world = _manager.World;
            FiefState fief = state.GetFief(_inspectedFiefId);
            CongiaFiefDef fDef = world.GetFief(_inspectedFiefId);

            if (fief == null || fDef == null)
            {
                Hide();
                return;
            }

            LordState player = state.GetPlayerLord();
            KingdomState ownerKingdom = state.GetKingdom(fief.ownerKingdomId);
            LordState ownerLord = state.GetLord(fief.ownerLordId);
            FiefEconomyBreakdown econ = FiefGovernanceSystem.ComputeFiefMonthlyEconomy(state, world, fief);

            bool isPlayerOwned = player != null && fief.ownerLordId == player.id;
            bool underSiege = fief.siege != null && fief.siege.active;
            bool playerBesieging = IsPlayerEligibleToAssault(state, fief, player);

            // Auto-close build picker if fief is no longer eligible for construction
            if (_showBuildPicker && (!isPlayerOwned || fief.IsOccupied || underSiege || fief.hasActiveConstruction))
            {
                _showBuildPicker = false;
            }

            // 1. Always update Fixed Header (lightweight, outside ScrollView)
            UpdateFixedHeader(fief, fDef, ownerKingdom);

            // 2. Check lightweight UI state signature before rebuilding Inspector ScrollView
            int bodySig = ComputeBodySignature(state, fief, player, underSiege, playerBesieging);
            bool needBodyRebuild = forceRebuild || !_hasBodySignature || bodySig != _lastBodySignature;

            if (needBodyRebuild)
            {
                float savedY = _bodyContent != null ? _bodyContent.anchoredPosition.y : 0f;

                ClearLiveRefs();
                ClearChildren(_bodyContent);

                BuildOwnershipAndSiegeCard(state, world, fief, fDef, player, ownerKingdom, ownerLord, underSiege);
                BuildEconomyAndGoodsCard(state, world, fief, fDef, econ);

                if (isPlayerOwned && !fief.IsOccupied)
                {
                    BuildTaxAndStewardCard(state, fief, player);

                    if (fief.hasActiveConstruction && fief.activeConstruction != null)
                    {
                        BuildActiveConstructionCard(fief);
                    }

                    BuildBuildingSlotsCard(state, world, fief, fDef, player, econ, underSiege);
                    BuildInvestmentsCard(state, world, fief, player, underSiege);
                    BuildPlayerShortcutsCard(fief, player);
                }
                else
                {
                    BuildForeignActionsCard(state, fief, player, ownerKingdom);
                    BuildForeignStructuresIntelCard(fief);
                }

                RebuildLayoutAndRestoreScrollY(_scrollRect, _bodyContent, savedY, resetBodyScroll);
                _lastBodySignature = bodySig;
                _hasBodySignature = true;
            }
            else
            {
                // Skip full rebuild so mousewheel/drag scrolling is NEVER interrupted by background ticks;
                // smoothly update live numbers in-place instead.
                UpdateLiveInspectorWidgets(state, fief, player, econ, underSiege);
            }

            // 3. Dedicated Side-by-Side Building Construction Sub-Panel
            RefreshBuildMenuSubPanel(state, world, fief, fDef, player, econ, underSiege, forceRebuild, resetBuildScroll);
        }

        private void Update()
        {
            if (!_isOpen || _panelRoot == null) return;
            BattleManager bm = BattleManager.Instance;
            if (bm != null && bm.Phase != BattlePhase.CampaignMap)
            {
                Hide();
            }
        }

        // =========================================================================
        // BASE FRAME & DEDICATED BUILD MENU SUB-PANEL CONSTRUCTION
        // =========================================================================

        private void BuildUI(Transform canvasRoot)
        {
            RectTransform drawer = BloodlinesUIHelper.CreatePanel(canvasRoot, "FiefInspectorDrawer", _theme, _white,
                new Vector2(1f, 0f), new Vector2(1f, 1f),
                new Vector2(-452f, 64f), new Vector2(-8f, -70f), useMainMenuFrame: false, redOutline: true);
            _panelRoot = drawer.gameObject;

            // Fixed Header Box
            GameObject hdr = new GameObject("HeaderArea");
            hdr.transform.SetParent(drawer, false);
            RectTransform hRt = hdr.AddComponent<RectTransform>();
            hRt.anchorMin = new Vector2(0f, 1f);
            hRt.anchorMax = new Vector2(1f, 1f);
            hRt.offsetMin = new Vector2(6f, -92f);
            hRt.offsetMax = new Vector2(-6f, -6f);

            Image hBg = hdr.AddComponent<Image>();
            hBg.sprite = _white;
            hBg.color = new Color(0.11f, 0.05f, 0.05f, 0.92f);

            GameObject sw = new GameObject("RealmSwatch");
            sw.transform.SetParent(hRt, false);
            RectTransform swRt = sw.AddComponent<RectTransform>();
            swRt.anchorMin = new Vector2(0f, 0f);
            swRt.anchorMax = new Vector2(0f, 1f);
            swRt.offsetMin = new Vector2(4f, 6f);
            swRt.offsetMax = new Vector2(14f, -6f);
            _headerSwatchImg = sw.AddComponent<Image>();
            _headerSwatchImg.sprite = _white;

            _headerTitleText = BloodlinesUIHelper.CreateText(hRt, "FiefTitle", "Fief", 25, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.RedHover,
                new Vector2(0f, 0.48f), new Vector2(1f, 1f), new Vector2(22f, 0f), new Vector2(-50f, -4f),
                _displayFont, FontStyle.Normal);

            _headerSubText = BloodlinesUIHelper.CreateText(hRt, "FiefSub", "", 12, TextAnchor.UpperLeft,
                BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 0f), new Vector2(1f, 0.50f), new Vector2(22f, 4f), new Vector2(-50f, -2f),
                _bodyFont, FontStyle.Normal);

            BloodlinesUIHelper.CreateCloseButton(drawer, _theme, _white, OnCloseClicked);

            // Scrollable Inspector Body
            _scrollRect = BloodlinesUIHelper.CreateScrollView(drawer, "InspectorScroll", 8f,
                new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(10f, 10f), new Vector2(-10f, -98f),
                out _bodyContent);

            // Dedicated Side-by-Side Building Construction Sub-Panel (anchored left of drawer, own ScrollView + Scrollbar)
            RectTransform buildPanel = BloodlinesUIHelper.CreatePanel(canvasRoot, "FiefBuildMenuPanel", _theme, _white,
                new Vector2(1f, 0f), new Vector2(1f, 1f),
                new Vector2(-916f, 64f), new Vector2(-460f, -70f), useMainMenuFrame: false, redOutline: true);
            _buildMenuRoot = buildPanel.gameObject;

            GameObject bHdr = new GameObject("BuildHeaderArea");
            bHdr.transform.SetParent(buildPanel, false);
            RectTransform bhRt = bHdr.AddComponent<RectTransform>();
            bhRt.anchorMin = new Vector2(0f, 1f);
            bhRt.anchorMax = new Vector2(1f, 1f);
            bhRt.offsetMin = new Vector2(6f, -86f);
            bhRt.offsetMax = new Vector2(-6f, -6f);

            Image bhBg = bHdr.AddComponent<Image>();
            bhBg.sprite = _white;
            bhBg.color = new Color(0.14f, 0.05f, 0.05f, 0.94f);

            BloodlinesUIHelper.CreateText(bhRt, "BuildTitle", "Construct Structure", 25, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.RedHover,
                new Vector2(0f, 0.48f), new Vector2(1f, 1f), new Vector2(14f, 0f), new Vector2(-50f, -4f),
                _displayFont, FontStyle.Normal);

            _buildMenuSubText = BloodlinesUIHelper.CreateText(bhRt, "BuildSub", "", 12, TextAnchor.UpperLeft,
                BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 0f), new Vector2(1f, 0.50f), new Vector2(14f, 4f), new Vector2(-50f, -2f),
                _bodyFont, FontStyle.Bold);

            BloodlinesUIHelper.CreateCloseButton(buildPanel, _theme, _white, OnCloseBuildMenuClicked);

            _buildScrollRect = BloodlinesUIHelper.CreateScrollView(buildPanel, "BuildCatalogScroll", 6f,
                new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(10f, 10f), new Vector2(-10f, -92f),
                out _buildListContent);

            VerticalLayoutGroup buildVlg = _buildListContent.GetComponent<VerticalLayoutGroup>();
            if (buildVlg != null)
            {
                buildVlg.childControlWidth = true;
                buildVlg.childControlHeight = true;
                buildVlg.childForceExpandWidth = true;
                buildVlg.childForceExpandHeight = false;
                buildVlg.padding = new RectOffset(0, 0, 2, 10);
            }

            ContentSizeFitter buildCsf = _buildListContent.GetComponent<ContentSizeFitter>();
            if (buildCsf != null)
            {
                buildCsf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
                buildCsf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            }

            _buildMenuRoot.SetActive(false);
        }

        private void OnCloseClicked()
        {
            Hide();
            if (_manager != null && _manager.SelectedFiefId >= 0)
            {
                _manager.SelectFief(-1);
            }
        }

        private void OnCloseBuildMenuClicked()
        {
            _showBuildPicker = false;
            if (_buildMenuRoot != null) _buildMenuRoot.SetActive(false);
            RefreshInternal(forceRebuild: true, resetBodyScroll: false, resetBuildScroll: false);
        }

        private void ToggleBuildMenu()
        {
            _showBuildPicker = !_showBuildPicker;
            if (!_showBuildPicker && _buildMenuRoot != null)
            {
                _buildMenuRoot.SetActive(false);
            }
            RefreshInternal(forceRebuild: true, resetBodyScroll: false, resetBuildScroll: _showBuildPicker);
        }

        // =========================================================================
        // DEDICATED BUILDING CONSTRUCTION SUB-PANEL REFRESH
        // =========================================================================

        private void RefreshBuildMenuSubPanel(
            CampaignState state,
            CongiaWorldBlueprint world,
            FiefState fief,
            CongiaFiefDef fDef,
            LordState player,
            FiefEconomyBreakdown econ,
            bool underSiege,
            bool forceRebuild,
            bool resetScroll)
        {
            if (_buildMenuRoot == null) return;

            bool shouldShow = _showBuildPicker && player != null && fief.ownerLordId == player.id &&
                              !fief.IsOccupied && !underSiege && !fief.hasActiveConstruction;

            if (!shouldShow)
            {
                if (_buildMenuRoot.activeSelf) _buildMenuRoot.SetActive(false);
                _hasBuildMenuSignature = false;
                return;
            }

            if (!_buildMenuRoot.activeSelf)
            {
                _buildMenuRoot.SetActive(true);
                forceRebuild = true;
            }

            int builtCount = fief.buildings != null ? fief.buildings.Count : 0;
            int maxSlots = BuildingDatabase.GetMaxBuildingSlots(fief.tier);
            string discTag = econ.constructionDiscountPct > 0.01f
                ? $"  •  <color=#8CD97A>-{Mathf.RoundToInt(econ.constructionDiscountPct * 100f)}% Synergy</color>"
                : string.Empty;

            if (_buildMenuSubText != null)
            {
                _buildMenuSubText.text =
                    $"{fDef.DisplayName}  •  Slots {builtCount}/{maxSlots}  •  Treasury: <color=#E8C257>{player.gold:N0}u</color>{discTag}";
            }

            int buildSig = ComputeBuildMenuSignature(fief, fDef, player, econ, underSiege);
            if (!forceRebuild && _hasBuildMenuSignature && buildSig == _lastBuildMenuSignature)
            {
                // Nothing affecting the 11 buildings changed — leave ScrollView completely untouched!
                return;
            }

            float savedBuildY = _buildListContent != null ? _buildListContent.anchoredPosition.y : 0f;
            ClearChildren(_buildListContent);

            IReadOnlyList<BuildingDefinition> all = BuildingDatabase.GetAllBuildings();
            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            float discountMult = 1f - econ.constructionDiscountPct;
            int fiefId = fief.fiefId;

            for (int i = 0; i < all.Count; i++)
            {
                BuildingDefinition def = all[i];
                int curLv = fief.GetBuildingLevel(def.buildingType);
                int targetLv = Math.Min(BuildingDatabase.MaxBuildingLevel, curLv + 1);
                BuildingLevelStats lvStats = def.GetLevel(targetLv);

                int finalCost = Math.Max(10, (int)Math.Round(lvStats.cost * discountMult));
                int finalDays = Math.Max(1, (int)Math.Round(lvStats.buildDays * discountMult));

                bool maxed = curLv >= BuildingDatabase.MaxBuildingLevel;
                bool missingWater = def.requiresWater && !fDef.HasWaterAccess;
                bool slotsFull = curLv == 0 && builtCount >= maxSlots;
                bool canAfford = player.gold >= finalCost;
                bool canBuild = !maxed && !missingWater && !slotsFull && canAfford;

                string costBadge;
                if (maxed) costBadge = "<color=#8CD97A>[MAX LV 3]</color>";
                else if (missingWater) costBadge = "<color=#F05A4A>[Requires Coast or River]</color>";
                else if (slotsFull) costBadge = "<color=#F05A4A>[All Slots Filled]</color>";
                else
                {
                    string actionTag = curLv > 0 ? $" <color=#7EC4F2>[Upgrade -> Lv {targetLv}]</color>" : string.Empty;
                    costBadge = $"<color={(canAfford ? "#E8C257" : "#F05A4A")}>{finalCost}u  •  {finalDays}d</color>{actionTag}";
                }

                string catHex = GetBuildingCategoryHex(def.category);
                string bonusSummary = FormatBuildingBonusSummary(def, lvStats);
                string label =
                    $"<b>{def.displayName}</b>  <size=11><color={catHex}>[{def.category}]</color></size>   —   {costBadge}\n" +
                    $"<size=12><color=#E8E2D6>{bonusSummary}</color></size>\n" +
                    $"<size=11><color=#9E9890>{def.description}</color></size>";

                BuildingType capturedType = def.buildingType;
                StyledButton btn = BloodlinesUIHelper.CreateButton(_buildListContent, $"BuildOpt_{def.buildingType}", label, 13,
                    _bodyFont, b1, _white, false,
                    Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                    () =>
                    {
                        if (FiefGovernanceSystem.StartOrUpgradeBuilding(state, world, player.id, fiefId, capturedType, -1, out string reason))
                        {
                            _showBuildPicker = false;
                            if (_buildMenuRoot != null) _buildMenuRoot.SetActive(false);
                            _hasBodySignature = false;
                            _hasBuildMenuSignature = false;
                            _manager?.NotifyStateChanged(reason);
                        }
                        else
                        {
                            _manager?.HudUI?.ShowToast(reason, ToastRed);
                        }
                    });

                RectTransform btnRt = btn.button.GetComponent<RectTransform>();
                btnRt.anchorMin = new Vector2(0f, 1f);
                btnRt.anchorMax = new Vector2(1f, 1f);
                btnRt.pivot = new Vector2(0.5f, 1f);
                btnRt.sizeDelta = new Vector2(0f, 76f);

                LayoutElement le = btn.button.gameObject.AddComponent<LayoutElement>();
                le.minHeight = 76f;
                le.preferredHeight = 76f;
                le.flexibleHeight = 0f;

                btn.label.alignment = TextAnchor.MiddleLeft;
                btn.label.raycastTarget = false;
                btn.button.interactable = canBuild;

                BuildCatalogScrollForwarder scrollFwd = btn.button.gameObject.AddComponent<BuildCatalogScrollForwarder>();
                scrollFwd.target = _buildScrollRect;
            }

            RebuildLayoutAndRestoreScrollY(_buildScrollRect, _buildListContent, savedBuildY, resetScroll);
            _lastBuildMenuSignature = buildSig;
            _hasBuildMenuSignature = true;
        }

        // =========================================================================
        // HEADER & IN-PLACE LIVE UPDATES
        // =========================================================================

        private void UpdateFixedHeader(FiefState fief, CongiaFiefDef fDef, KingdomState ownerKingdom)
        {
            _headerSwatchImg.color = ownerKingdom != null
                ? ParseHexColor(ownerKingdom.colorHex, BloodlinesUIHelper.MainRed)
                : BloodlinesUIHelper.MutedGrey;

            string fiefTitle = !string.IsNullOrEmpty(fDef.fullName) ? fDef.fullName : fDef.name;
            _headerTitleText.text = fiefTitle;

            var geoTags = new List<string>();
            geoTags.Add($"<color=#E8C257>[{fief.tier}]</color>");
            geoTags.Add($"Seat: {fDef.DisplayName}");
            geoTags.Add(fDef.biomeName);
            if (fDef.isCoastal) geoTags.Add("<color=#7EC4F2>[Coastal]</color>");
            if (fDef.hasRiver) geoTags.Add("<color=#7EC4F2>[River]</color>");
            if (fDef.hasWalls) geoTags.Add("[Walls]");
            if (fDef.hasCitadel) geoTags.Add("[Citadel]");
            _headerSubText.text = string.Join("  •  ", geoTags);
        }

        private void UpdateLiveInspectorWidgets(
            CampaignState state,
            FiefState fief,
            LordState player,
            FiefEconomyBreakdown econ,
            bool underSiege)
        {
            if (_liveGarrisonText != null || _liveGarrisonFill != null)
            {
                FiefBuildingBonuses b = BuildingDatabase.ComputeFiefBuildingBonuses(fief);
                int maxGar = Math.Max(1, fief.maxGarrison > 0 ? fief.maxGarrison : BuildingDatabase.ComputeFiefMaxGarrison(fief));
                string defTag = b.defenseBonus > 0.005f ? $"  |  Fort Bonus: <color=#8CD97A>+{Mathf.RoundToInt(b.defenseBonus * 100f)}%</color>" : "";
                if (_liveGarrisonText != null)
                    _liveGarrisonText.text = $"<b>Garrison:</b> {fief.garrisonStrength} / {maxGar}{defTag}";
                if (_liveGarrisonFill != null)
                    _liveGarrisonFill.fillAmount = Mathf.Clamp01((float)fief.garrisonStrength / maxGar);
            }

            if (underSiege && fief.siege != null)
            {
                if (_liveSiegeText != null)
                {
                    LordState besieger = state.GetLord(fief.siege.besiegingArmyLordId);
                    KingdomState besiegerK = state.GetKingdom(fief.siege.besiegingKingdomId);
                    string bName = besieger != null ? $"{besieger.name} ({besiegerK?.name ?? "Hostile"})" : (besiegerK?.name ?? "Besiegers");
                    _liveSiegeText.text =
                        $"<color=#F07848><b>UNDER SIEGE</b></color> by {bName}  —  Day {fief.siege.daysBesieged}  (Walls {fief.siege.wallIntegrity:0}%)";
                }
                if (_liveSiegeFill != null)
                {
                    _liveSiegeFill.fillAmount = Mathf.Clamp01(fief.siege.siegeProgress / 100f);
                }
            }

            if (_liveEconomyStatsText != null)
            {
                string prospSign = econ.prosperityDelta >= 0f ? "+" : "";
                string loySign = econ.loyaltyDelta >= 0f ? "+" : "";
                string loyColor = fief.loyalty < 30f ? "#F05A4A" : (fief.loyalty >= 70f ? "#78D872" : "#E8C257");
                _liveEconomyStatsText.text =
                    $"<b>Pop:</b> {fief.population:N0}   |   <b>Dev:</b> {fief.development:0.0}\n" +
                    $"<b>Prosperity:</b> {fief.prosperity:0.0} <size=12>({prospSign}{econ.prosperityDelta:0.0}/mo)</size>   |   " +
                    $"<b>Loyalty:</b> <color={loyColor}>{fief.loyalty:0.0}</color> <size=12>({loySign}{econ.loyaltyDelta:0.0}/mo)</size>";
            }

            if (player != null && _liveInvestmentButtons.Count > 0)
            {
                int daysSince = state.totalDays - fief.lastInvestmentDay;
                for (int i = 0; i < _liveInvestmentButtons.Count; i++)
                {
                    var entry = _liveInvestmentButtons[i];
                    if (entry.label == null || entry.button == null) continue;
                    int cdRem = Math.Max(0, entry.def.cooldownDays - daysSince);
                    bool ready = !underSiege && cdRem <= 0 && player.gold >= entry.def.cost;
                    string statusStr = cdRem > 0
                        ? $"<color=#E88868>CD: {cdRem}d</color>"
                        : $"<color={(player.gold >= entry.def.cost ? "#E8C257" : "#F05A4A")}>{entry.def.cost}u</color>";
                    entry.label.text = $"<b>{entry.def.displayName}</b>  {statusStr}\n<size=11><color=#C8C2B8>{FormatInvestmentEffect(entry.def)}</color></size>";
                    entry.button.interactable = ready;
                }
            }
        }

        private void ClearLiveRefs()
        {
            _liveGarrisonText = null;
            _liveGarrisonFill = null;
            _liveSiegeText = null;
            _liveSiegeFill = null;
            _liveEconomyStatsText = null;
            _liveInvestmentButtons.Clear();
        }

        // =========================================================================
        // LIGHTWEIGHT UI STATE SIGNATURES
        // =========================================================================

        private int ComputeBodySignature(
            CampaignState state,
            FiefState fief,
            LordState player,
            bool underSiege,
            bool playerBesieging)
        {
            unchecked
            {
                int h = 17;
                h = h * 31 + fief.fiefId;
                h = h * 31 + (_showBuildPicker ? 1 : 0);
                h = h * 31 + fief.ownerKingdomId;
                h = h * 31 + fief.ownerLordId;
                h = h * 31 + fief.occupierKingdomId;
                h = h * 31 + fief.occupierLordId;
                h = h * 31 + (int)fief.tier;
                h = h * 31 + (int)fief.taxPolicy;
                h = h * 31 + (fief.stewardAutoManage ? 1 : 0);
                h = h * 31 + fief.lastInvestmentDay;

                // Track investment cooldown active/ready transitions without rebuilding every day while on cooldown
                int daysSince = state.totalDays - fief.lastInvestmentDay;
                IReadOnlyList<InvestmentDefinition> invs = BuildingDatabase.GetAllInvestments();
                for (int i = 0; i < invs.Count; i++)
                {
                    bool onCd = daysSince < invs[i].cooldownDays;
                    h = h * 31 + (onCd ? 1 : 0);
                }

                if (fief.buildings != null)
                {
                    h = h * 31 + fief.buildings.Count;
                    for (int i = 0; i < fief.buildings.Count; i++)
                    {
                        BuildingSlotState slot = fief.buildings[i];
                        if (slot == null) continue;
                        h = h * 31 + ((int)slot.buildingType * 7 + slot.level);
                    }
                }

                h = h * 31 + (fief.hasActiveConstruction ? 1 : 0);
                if (fief.hasActiveConstruction && fief.activeConstruction != null)
                {
                    h = h * 31 + (int)fief.activeConstruction.buildingType;
                    h = h * 31 + fief.activeConstruction.targetLevel;
                    h = h * 31 + fief.activeConstruction.daysRemaining;
                    h = h * 31 + fief.activeConstruction.targetSlotIndex;
                }

                h = h * 31 + (underSiege ? 1 : 0);
                h = h * 31 + (playerBesieging ? 1 : 0);
                if (underSiege && fief.siege != null)
                {
                    h = h * 31 + fief.siege.besiegingArmyLordId;
                    h = h * 31 + (int)(fief.siege.siegeProgress / 5f);
                }

                if (player != null)
                {
                    h = h * 31 + (int)Math.Floor(player.gold / 10f);
                    bool armyHere = player.army != null && player.army.currentFiefId == fief.fiefId && !player.army.isMoving;
                    h = h * 31 + (armyHere ? 1 : 0);
                    h = h * 31 + (int)DiplomacyTradeSystem.GetRelation(state, player.kingdomId, fief.ownerKingdomId);
                }

                return h;
            }
        }

        private static int ComputeBuildMenuSignature(
            FiefState fief,
            CongiaFiefDef fDef,
            LordState player,
            FiefEconomyBreakdown econ,
            bool underSiege)
        {
            unchecked
            {
                int h = 23;
                h = h * 31 + fief.fiefId;
                h = h * 31 + fief.ownerLordId;
                h = h * 31 + (fief.IsOccupied ? 1 : 0);
                h = h * 31 + (underSiege ? 1 : 0);
                h = h * 31 + (fief.hasActiveConstruction ? 1 : 0);
                h = h * 31 + (int)fief.tier;
                h = h * 31 + (fDef.HasWaterAccess ? 1 : 0);
                h = h * 31 + Mathf.RoundToInt(econ.constructionDiscountPct * 100f);

                if (fief.buildings != null)
                {
                    h = h * 31 + fief.buildings.Count;
                    for (int i = 0; i < fief.buildings.Count; i++)
                    {
                        BuildingSlotState slot = fief.buildings[i];
                        if (slot == null) continue;
                        h = h * 31 + ((int)slot.buildingType * 7 + slot.level);
                    }
                }

                if (player != null)
                {
                    h = h * 31 + (int)Math.Floor(player.gold / 10f);
                }

                return h;
            }
        }

        // =========================================================================
        // SECTION CARDS
        // =========================================================================

        private void BuildOwnershipAndSiegeCard(
            CampaignState state,
            CongiaWorldBlueprint world,
            FiefState fief,
            CongiaFiefDef fDef,
            LordState player,
            KingdomState ownerKingdom,
            LordState ownerLord,
            bool underSiege)
        {
            bool playerBesieging = IsPlayerEligibleToAssault(state, fief, player);
            float cardHeight = 136f;
            if (fief.IsOccupied) cardHeight += 28f;
            if (underSiege) cardHeight += playerBesieging ? 104f : 62f;

            RectTransform card = CreateSectionCard("OwnershipCard", cardHeight);

            string realmName = ownerKingdom != null ? (!string.IsNullOrEmpty(ownerKingdom.fullName) ? ownerKingdom.fullName : ownerKingdom.name) : "Independent";
            string stanceTag = string.Empty;
            if (player != null && ownerKingdom != null)
            {
                if (ownerKingdom.id == player.kingdomId)
                {
                    stanceTag = " <color=#E8C257>[Your Realm]</color>";
                }
                else
                {
                    DiplomaticStance st = DiplomacyTradeSystem.GetRelation(state, player.kingdomId, ownerKingdom.id);
                    string stColor = st == DiplomaticStance.War ? "#F05A4A"
                        : (st == DiplomaticStance.Ally || st == DiplomaticStance.Friendly || st == DiplomaticStance.Suzerain || st == DiplomaticStance.Vassal ? "#78D872" : "#B8B2A6");
                    stanceTag = $" <color={stColor}>[{st}]</color>";
                }
            }

            PoliticalSystemType pol = ownerKingdom != null ? ownerKingdom.politicalSystem : PoliticalSystemType.FeudalMonarchy;
            string lordLine;
            if (ownerLord == null)
            {
                lordLine = "<b>Lord:</b> Unclaimed";
            }
            else if (ownerLord.isPlayer)
            {
                lordLine = $"<b>Lord:</b> <color=#E8C257>{ownerLord.FullTitle(pol)} (You)</color>";
            }
            else
            {
                int rel = player != null ? ownerLord.GetRelation(player.id) : 0;
                string relCol = rel >= 20 ? "#78D872" : (rel <= -20 ? "#F05A4A" : "#C8C2B8");
                string relSign = rel > 0 ? "+" : "";
                lordLine = $"<b>Lord:</b> {ownerLord.FullTitle(pol)}  <color={relCol}>({relSign}{rel})</color>";
            }

            float yCursor = -8f;
            BloodlinesUIHelper.CreateText(card, "RealmLine", $"<b>Realm:</b> {realmName}{stanceTag}", 14,
                TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, yCursor - 22f), new Vector2(-10f, yCursor),
                _bodyFont, FontStyle.Normal);
            yCursor -= 22f;

            BloodlinesUIHelper.CreateText(card, "LordLine", lordLine, 13,
                TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, yCursor - 22f), new Vector2(-10f, yCursor),
                _bodyFont, FontStyle.Normal);
            yCursor -= 24f;

            if (fief.IsOccupied)
            {
                KingdomState occK = state.GetKingdom(fief.occupierKingdomId);
                LordState occL = state.GetLord(fief.occupierLordId);
                string occStr = occL != null
                    ? $"OCCUPIED by {(occK != null ? occK.name : "Hostile")} ({occL.houseName})"
                    : $"OCCUPIED by {(occK != null ? occK.name : "Hostile Force")}";

                GameObject occBgGo = new GameObject("OccupierBadge");
                occBgGo.transform.SetParent(card, false);
                RectTransform oRt = occBgGo.AddComponent<RectTransform>();
                oRt.anchorMin = new Vector2(0f, 1f);
                oRt.anchorMax = new Vector2(1f, 1f);
                oRt.offsetMin = new Vector2(10f, yCursor - 24f);
                oRt.offsetMax = new Vector2(-10f, yCursor);
                Image oImg = occBgGo.AddComponent<Image>();
                oImg.sprite = _white;
                oImg.color = new Color(0.45f, 0.08f, 0.06f, 0.90f);

                BloodlinesUIHelper.CreateText(oRt, "Txt", occStr, 13, TextAnchor.MiddleCenter,
                    BloodlinesUIHelper.GoldAccent, Vector2.zero, Vector2.one, new Vector2(6f, 0f), new Vector2(-6f, 0f),
                    _bodyFont, FontStyle.Bold);
                yCursor -= 28f;
            }

            // Garrison Bar
            FiefBuildingBonuses b = BuildingDatabase.ComputeFiefBuildingBonuses(fief);
            int maxGar = Math.Max(1, fief.maxGarrison > 0 ? fief.maxGarrison : BuildingDatabase.ComputeFiefMaxGarrison(fief));
            string defTag = b.defenseBonus > 0.005f ? $"  |  Fort Bonus: <color=#8CD97A>+{Mathf.RoundToInt(b.defenseBonus * 100f)}%</color>" : "";

            _liveGarrisonText = BloodlinesUIHelper.CreateText(card, "GarLbl",
                $"<b>Garrison:</b> {fief.garrisonStrength} / {maxGar}{defTag}", 13, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, yCursor - 20f), new Vector2(-10f, yCursor),
                _bodyFont, FontStyle.Normal);
            yCursor -= 22f;

            _liveGarrisonFill = BloodlinesUIHelper.CreateProgressBar(card, "GarrisonBar", _theme, _white,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, yCursor - 14f), new Vector2(-10f, yCursor),
                isSegmented: false, fillTint: new Color(0.75f, 0.24f, 0.18f, 1f));
            _liveGarrisonFill.fillAmount = Mathf.Clamp01((float)fief.garrisonStrength / maxGar);
            yCursor -= 20f;

            // Road / Sea connectivity line
            int landNb = fDef.landNeighbors != null ? fDef.landNeighbors.Length : 0;
            int roadNb = fDef.roadNeighbors != null ? fDef.roadNeighbors.Length : 0;
            int seaNb = fDef.seaNeighbors != null ? fDef.seaNeighbors.Length : 0;
            BloodlinesUIHelper.CreateText(card, "ConnLine",
                $"<color=#A8A29A>Neighbors: {landNb} Land  |  {roadNb} Road  |  {seaNb} Sea Lanes</color>", 12,
                TextAnchor.MiddleLeft, BloodlinesUIHelper.MutedGrey,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, yCursor - 18f), new Vector2(-10f, yCursor),
                _bodyFont, FontStyle.Normal);
            yCursor -= 22f;

            // Active Siege Block
            if (underSiege)
            {
                LordState besieger = state.GetLord(fief.siege.besiegingArmyLordId);
                KingdomState besiegerK = state.GetKingdom(fief.siege.besiegingKingdomId);
                string bName = besieger != null ? $"{besieger.name} ({besiegerK?.name ?? "Hostile"})" : (besiegerK?.name ?? "Besiegers");

                _liveSiegeText = BloodlinesUIHelper.CreateText(card, "SiegeTitle",
                    $"<color=#F07848><b>UNDER SIEGE</b></color> by {bName}  —  Day {fief.siege.daysBesieged}  (Walls {fief.siege.wallIntegrity:0}%)",
                    12, TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                    new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, yCursor - 22f), new Vector2(-10f, yCursor),
                    _bodyFont, FontStyle.Bold);
                yCursor -= 24f;

                _liveSiegeFill = BloodlinesUIHelper.CreateProgressBar(card, "SiegeBar", _theme, _white,
                    new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, yCursor - 14f), new Vector2(-10f, yCursor),
                    isSegmented: true, fillTint: new Color(0.95f, 0.45f, 0.18f, 1f));
                _liveSiegeFill.fillAmount = Mathf.Clamp01(fief.siege.siegeProgress / 100f);
                yCursor -= 20f;

                if (playerBesieging)
                {
                    BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;
                    int targetId = fief.fiefId;
                    BloodlinesUIHelper.CreateButton(card, "AssaultNowBtn", "Assault Now!", 18, _displayFont, b3, _white, true,
                        new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, yCursor - 38f), new Vector2(-10f, yCursor - 2f),
                        () => _manager?.TriggerPlayerSiegeAssault(targetId));
                }
            }
        }

        private void BuildEconomyAndGoodsCard(
            CampaignState state,
            CongiaWorldBlueprint world,
            FiefState fief,
            CongiaFiefDef fDef,
            FiefEconomyBreakdown econ)
        {
            RectTransform card = CreateSectionCard("EconomyCard", 198f);

            BloodlinesUIHelper.CreateText(card, "Hdr", "Economy & Local Goods", 16, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, -26f), new Vector2(-10f, -4f),
                _bodyFont, FontStyle.Bold);

            string prospSign = econ.prosperityDelta >= 0f ? "+" : "";
            string loySign = econ.loyaltyDelta >= 0f ? "+" : "";
            string loyColor = fief.loyalty < 30f ? "#F05A4A" : (fief.loyalty >= 70f ? "#78D872" : "#E8C257");

            string statsBlock =
                $"<b>Pop:</b> {fief.population:N0}   |   <b>Dev:</b> {fief.development:0.0}\n" +
                $"<b>Prosperity:</b> {fief.prosperity:0.0} <size=12>({prospSign}{econ.prosperityDelta:0.0}/mo)</size>   |   " +
                $"<b>Loyalty:</b> <color={loyColor}>{fief.loyalty:0.0}</color> <size=12>({loySign}{econ.loyaltyDelta:0.0}/mo)</size>";

            _liveEconomyStatsText = BloodlinesUIHelper.CreateText(card, "Stats", statsBlock, 13, TextAnchor.UpperLeft,
                BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, -68f), new Vector2(-10f, -28f),
                _bodyFont, FontStyle.Normal);

            // Local Congia Goods
            var gsb = new StringBuilder();
            gsb.Append("<b>Local Goods:</b> ");
            if (fDef.localGoodIds != null && fDef.localGoodIds.Length > 0)
            {
                for (int i = 0; i < fDef.localGoodIds.Length; i++)
                {
                    CongiaGoodDef g = world.GetGood(fDef.localGoodIds[i]);
                    if (g == null) continue;
                    if (i > 0) gsb.Append(", ");
                    StrategicGoodCategory cat = g.GetCategory();
                    gsb.Append(cat != StrategicGoodCategory.None ? $"{g.name} <color=#E8C257>[{cat}]</color>" : g.name);
                }
            }
            else
            {
                gsb.Append("Subsistence Farming");
            }

            BloodlinesUIHelper.CreateText(card, "Goods", gsb.ToString(), 12, TextAnchor.UpperLeft,
                new Color(0.86f, 0.90f, 0.78f, 1f),
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, -108f), new Vector2(-10f, -70f),
                _bodyFont, FontStyle.Normal);

            // Monthly Net Economy Breakdown
            string netCol = econ.netLordIncome >= 0f ? "#78D872" : "#F05A4A";
            string netSign = econ.netLordIncome >= 0f ? "+" : "";
            string discNote = string.Empty;
            if (econ.constructionDiscountPct > 0.01f || econ.recruitDiscountPct > 0.01f)
            {
                var dParts = new List<string>();
                if (econ.constructionDiscountPct > 0.01f) dParts.Add($"Build -{Mathf.RoundToInt(econ.constructionDiscountPct * 100f)}%");
                if (econ.recruitDiscountPct > 0.01f) dParts.Add($"Recruit -{Mathf.RoundToInt(econ.recruitDiscountPct * 100f)}%");
                discNote = $"\n<size=11><color=#7EC4F2>Synergies Active: {string.Join("  |  ", dParts)}</color></size>";
            }

            string econBreakdown = fief.IsOccupied
                ? "<color=#F05A4A>Fief is occupied — generates no monthly income.</color>"
                : $"Tax <color=#8CD97A>+{econ.taxIncome:0.0}</color>  |  Trade <color=#8CD97A>+{econ.tradeIncome:0.0}</color>  |  Charters <color=#8CD97A>+{econ.charterIncome:0.0}</color>\n" +
                  $"Crown Tithe <color=#E88868>-{econ.crownTithe:0.0}</color>  |  Garrison <color=#E88868>-{econ.garrisonUpkeep:0.0}</color>\n" +
                  $"<b>Monthly Net: <color={netCol}>{netSign}{econ.netLordIncome:0.0} uncia/mo</color></b>{discNote}";

            BloodlinesUIHelper.CreateText(card, "Breakdown", econBreakdown, 12, TextAnchor.UpperLeft,
                BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(10f, 6f), new Vector2(-10f, -110f),
                _bodyFont, FontStyle.Normal);
        }

        private void BuildTaxAndStewardCard(CampaignState state, FiefState fief, LordState player)
        {
            RectTransform card = CreateSectionCard("TaxStewardCard", 112f);

            BloodlinesUIHelper.CreateText(card, "Hdr", "Taxation & Steward", 15, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, -24f), new Vector2(-10f, -4f),
                _bodyFont, FontStyle.Bold);

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;

            // Tax Policy 4-button row
            GameObject taxRow = new GameObject("TaxRow");
            taxRow.transform.SetParent(card, false);
            RectTransform trRt = taxRow.AddComponent<RectTransform>();
            trRt.anchorMin = new Vector2(0f, 1f);
            trRt.anchorMax = new Vector2(1f, 1f);
            trRt.offsetMin = new Vector2(10f, -62f);
            trRt.offsetMax = new Vector2(-10f, -28f);

            HorizontalLayoutGroup hlg = taxRow.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 4f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;

            TaxPolicy[] policies = { TaxPolicy.Low, TaxPolicy.Normal, TaxPolicy.High, TaxPolicy.Extortionate };
            string[] labels = { "Low", "Normal", "High", "Extort" };
            int fiefId = fief.fiefId;

            for (int i = 0; i < policies.Length; i++)
            {
                TaxPolicy pol = policies[i];
                bool active = fief.taxPolicy == pol;
                BloodlinesUIHelper.CreateButton(trRt, $"Tax_{pol}", labels[i], 13, _bodyFont, b1, _white, active,
                    Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                    () =>
                    {
                        if (FiefGovernanceSystem.SetTaxPolicy(state, player.id, fiefId, pol, out string reason))
                        {
                            _hasBodySignature = false;
                            _manager?.NotifyStateChanged(reason);
                        }
                        else
                        {
                            _manager?.HudUI?.ShowToast(reason, ToastRed);
                        }
                    });
            }

            // Steward Auto-Manage Toggle
            bool stewardOn = fief.stewardAutoManage;
            string stLabel = stewardOn
                ? "Steward Auto-Manage: ON (Builds & Invests > 350u)"
                : "Steward Auto-Manage: OFF (Click to Enable)";
            BloodlinesUIHelper.CreateButton(card, "StewardToggleBtn", stLabel, 13, _bodyFont, b1, _white, stewardOn,
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(10f, 8f), new Vector2(-10f, 42f),
                () =>
                {
                    bool next = !fief.stewardAutoManage;
                    if (FiefGovernanceSystem.ToggleSteward(state, player.id, fiefId, next))
                    {
                        _hasBodySignature = false;
                        _manager?.NotifyStateChanged(next ? "Steward assigned to auto-manage fief." : "Steward auto-management disabled.");
                    }
                });
        }

        private void BuildActiveConstructionCard(FiefState fief)
        {
            RectTransform card = CreateSectionCard("ActiveConstructionCard", 64f);
            ConstructionOrder ord = fief.activeConstruction;
            BuildingDefinition def = BuildingDatabase.GetDefinition(ord.buildingType);
            int total = Math.Max(1, ord.totalDays);
            float pct = Mathf.Clamp01((float)(total - ord.daysRemaining) / total);

            BloodlinesUIHelper.CreateText(card, "Lbl",
                $"<color=#E8C257><b>Constructing:</b></color> {def.displayName} Lv {ord.targetLevel}   ({ord.daysRemaining} / {total} days left)",
                13, TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, -28f), new Vector2(-10f, -6f),
                _bodyFont, FontStyle.Bold);

            Image fill = BloodlinesUIHelper.CreateProgressBar(card, "BuildProgress", _theme, _white,
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(10f, 12f), new Vector2(-10f, 26f),
                isSegmented: true, fillTint: BloodlinesUIHelper.GoldAccent);
            fill.fillAmount = pct;
        }

        private void BuildBuildingSlotsCard(
            CampaignState state,
            CongiaWorldBlueprint world,
            FiefState fief,
            CongiaFiefDef fDef,
            LordState player,
            FiefEconomyBreakdown econ,
            bool underSiege)
        {
            int maxSlots = BuildingDatabase.GetMaxBuildingSlots(fief.tier);
            int rows = (maxSlots + 1) / 2;
            float cellH = 68f;
            float spacing = 6f;
            float totalH = 38f + rows * cellH + Math.Max(0, rows - 1) * spacing + 10f;

            RectTransform card = CreateSectionCard("BuildingSlotsCard", totalH);

            int builtCount = fief.buildings != null ? fief.buildings.Count : 0;
            BloodlinesUIHelper.CreateText(card, "Hdr",
                $"Buildings ({builtCount} / {maxSlots} — {fief.tier})", 15, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, -30f), new Vector2(-130f, -4f),
                _bodyFont, FontStyle.Bold);

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            StyledButton catalogBtn = BloodlinesUIHelper.CreateButton(card, "OpenBuildMenuBtn",
                _showBuildPicker ? "Close Menu" : "Build Menu", 12, _bodyFont, b1, _white, _showBuildPicker,
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-124f, -30f), new Vector2(-8f, -5f),
                ToggleBuildMenu);
            catalogBtn.button.interactable = !fief.hasActiveConstruction && !underSiege;

            GameObject gridGo = new GameObject("SlotsGrid");
            gridGo.transform.SetParent(card, false);
            RectTransform gRt = gridGo.AddComponent<RectTransform>();
            gRt.anchorMin = new Vector2(0f, 0f);
            gRt.anchorMax = new Vector2(1f, 1f);
            gRt.offsetMin = new Vector2(8f, 8f);
            gRt.offsetMax = new Vector2(-8f, -34f);

            GridLayoutGroup glg = gridGo.AddComponent<GridLayoutGroup>();
            glg.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            glg.constraintCount = 2;
            glg.cellSize = new Vector2(188f, cellH);
            glg.spacing = new Vector2(6f, spacing);
            glg.childAlignment = TextAnchor.UpperLeft;

            float discountMult = 1f - econ.constructionDiscountPct;
            int fiefId = fief.fiefId;

            for (int i = 0; i < maxSlots; i++)
            {
                bool hasBuilding = fief.buildings != null && i < fief.buildings.Count && fief.buildings[i] != null;
                if (hasBuilding)
                {
                    int slotIdx = i;
                    BuildingSlotState slot = fief.buildings[i];
                    BuildingDefinition def = BuildingDatabase.GetDefinition(slot.buildingType);

                    GameObject cell = new GameObject($"Slot_{i}_{slot.buildingType}");
                    cell.transform.SetParent(gRt, false);
                    Image cBg = cell.AddComponent<Image>();
                    cBg.sprite = _white;
                    cBg.color = new Color(0.15f, 0.13f, 0.12f, 0.92f);

                    BloodlinesUIHelper.CreateText(cell.transform, "Name",
                        $"<b>{def.displayName}</b> <color=#E8C257>Lv {slot.level}</color>", 12, TextAnchor.UpperLeft,
                        BloodlinesUIHelper.MainWhite,
                        new Vector2(0f, 0.56f), new Vector2(1f, 1f), new Vector2(6f, 0f), new Vector2(-28f, -4f),
                        _bodyFont, FontStyle.Bold);

                    // Demolish [X] button
                    bool upgradingThis = fief.hasActiveConstruction && fief.activeConstruction != null &&
                                         fief.activeConstruction.targetSlotIndex == slotIdx;
                    StyledButton delBtn = BloodlinesUIHelper.CreateButton(cell.transform, "Del", "X", 11, _bodyFont, b1, _white, false,
                        new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-24f, -24f), new Vector2(-3f, -3f),
                        () =>
                        {
                            if (FiefGovernanceSystem.DemolishBuilding(state, player.id, fiefId, slotIdx, out string reason))
                            {
                                _hasBodySignature = false;
                                _hasBuildMenuSignature = false;
                                _manager?.NotifyStateChanged(reason);
                            }
                            else
                            {
                                _manager?.HudUI?.ShowToast(reason, ToastRed);
                            }
                        });
                    delBtn.button.interactable = !underSiege && !upgradingThis;

                    // Upgrade button or MAX badge
                    if (slot.level < BuildingDatabase.MaxBuildingLevel)
                    {
                        BuildingLevelStats nextLv = def.GetLevel(slot.level + 1);
                        int upCost = Math.Max(10, (int)Math.Round(nextLv.cost * discountMult));
                        bool canAfford = player.gold >= upCost && !fief.hasActiveConstruction && !underSiege;
                        StyledButton upBtn = BloodlinesUIHelper.CreateButton(cell.transform, "Upgrade",
                            $"Upgrade Lv {slot.level + 1} ({upCost}u)", 11, _bodyFont, b1, _white, canAfford,
                            new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(5f, 5f), new Vector2(-5f, 32f),
                            () =>
                            {
                                if (FiefGovernanceSystem.StartOrUpgradeBuilding(state, world, player.id, fiefId, slot.buildingType, slotIdx, out string reason))
                                {
                                    _showBuildPicker = false;
                                    if (_buildMenuRoot != null) _buildMenuRoot.SetActive(false);
                                    _hasBodySignature = false;
                                    _hasBuildMenuSignature = false;
                                    _manager?.NotifyStateChanged(reason);
                                }
                                else
                                {
                                    _manager?.HudUI?.ShowToast(reason, ToastRed);
                                }
                            });
                        upBtn.button.interactable = !fief.hasActiveConstruction && !underSiege;
                    }
                    else
                    {
                        BloodlinesUIHelper.CreateText(cell.transform, "MaxLbl", "<color=#8CD97A>MAX LEVEL (Lv 3)</color>",
                            11, TextAnchor.MiddleCenter, BloodlinesUIHelper.MainWhite,
                            new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(5f, 6f), new Vector2(-5f, 30f),
                            _bodyFont, FontStyle.Bold);
                    }
                }
                else
                {
                    StyledButton emptyBtn = BloodlinesUIHelper.CreateButton(gRt, $"EmptySlot_{i}", "+ Build Structure", 13,
                        _bodyFont, b1, _white, _showBuildPicker, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                        ToggleBuildMenu);
                    emptyBtn.button.interactable = !fief.hasActiveConstruction && !underSiege;
                }
            }
        }

        private void BuildInvestmentsCard(
            CampaignState state,
            CongiaWorldBlueprint world,
            FiefState fief,
            LordState player,
            bool underSiege)
        {
            RectTransform card = CreateSectionCard("InvestmentsCard", 174f);

            BloodlinesUIHelper.CreateText(card, "Hdr", "Direct Investments", 15, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, -24f), new Vector2(-10f, -4f),
                _bodyFont, FontStyle.Bold);

            GameObject gridGo = new GameObject("InvestGrid");
            gridGo.transform.SetParent(card, false);
            RectTransform gRt = gridGo.AddComponent<RectTransform>();
            gRt.anchorMin = new Vector2(0f, 0f);
            gRt.anchorMax = new Vector2(1f, 1f);
            gRt.offsetMin = new Vector2(8f, 8f);
            gRt.offsetMax = new Vector2(-8f, -28f);

            GridLayoutGroup glg = gridGo.AddComponent<GridLayoutGroup>();
            glg.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            glg.constraintCount = 2;
            glg.cellSize = new Vector2(188f, 64f);
            glg.spacing = new Vector2(6f, 6f);

            IReadOnlyList<InvestmentDefinition> invs = BuildingDatabase.GetAllInvestments();
            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            int fiefId = fief.fiefId;

            for (int i = 0; i < invs.Count; i++)
            {
                InvestmentDefinition inv = invs[i];
                int daysSince = state.totalDays - fief.lastInvestmentDay;
                int cdRem = Math.Max(0, inv.cooldownDays - daysSince);
                bool ready = !underSiege && cdRem <= 0 && player.gold >= inv.cost;

                string effect = FormatInvestmentEffect(inv);
                string statusStr = cdRem > 0
                    ? $"<color=#E88868>CD: {cdRem}d</color>"
                    : $"<color={(player.gold >= inv.cost ? "#E8C257" : "#F05A4A")}>{inv.cost}u</color>";

                string btnText = $"<b>{inv.displayName}</b>  {statusStr}\n<size=11><color=#C8C2B8>{effect}</color></size>";
                InvestmentType capturedType = inv.investmentType;

                StyledButton btn = BloodlinesUIHelper.CreateButton(gRt, $"Inv_{inv.investmentType}", btnText, 12,
                    _bodyFont, b1, _white, false, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                    () =>
                    {
                        if (FiefGovernanceSystem.PerformInvestment(state, world, player.id, fiefId, capturedType, out string reason))
                        {
                            _hasBodySignature = false;
                            _hasBuildMenuSignature = false;
                            _manager?.NotifyStateChanged(reason);
                        }
                        else
                        {
                            _manager?.HudUI?.ShowToast(reason, ToastRed);
                        }
                    });
                btn.button.interactable = ready;
                _liveInvestmentButtons.Add((inv, btn.label, btn.button));
            }
        }

        private void BuildPlayerShortcutsCard(FiefState fief, LordState player)
        {
            bool armyHere = player != null && player.army != null && player.army.currentFiefId == fief.fiefId && !player.army.isMoving;
            RectTransform card = CreateSectionCard("ShortcutsCard", armyHere ? 56f : 102f);

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;
            int fiefId = fief.fiefId;

            BloodlinesUIHelper.CreateButton(card, "WarhostShortcutBtn", "Manage Warhost / Recruit", 13, _bodyFont, b3, _white, true,
                new Vector2(0f, 1f), new Vector2(0.52f, 1f), new Vector2(8f, -46f), new Vector2(-4f, -8f),
                () => _manager?.OpenWarhostModal());

            BloodlinesUIHelper.CreateButton(card, "TradeCharterBtn", "New Trade Charter", 13, _bodyFont, b1, _white, false,
                new Vector2(0.52f, 1f), new Vector2(1f, 1f), new Vector2(4f, -46f), new Vector2(-8f, -8f),
                () => _manager?.OpenDiplomacyModal(2));

            if (!armyHere)
            {
                BloodlinesUIHelper.CreateButton(card, "MarchHomeBtn", "March Warhost Here", 13, _bodyFont, b1, _white, false,
                    new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(8f, 8f), new Vector2(-8f, 44f),
                    () => _manager?.OrderPlayerArmyToFief(fiefId));
            }
        }

        private void BuildForeignActionsCard(
            CampaignState state,
            FiefState fief,
            LordState player,
            KingdomState ownerKingdom)
        {
            if (player == null) return;

            bool sameKingdom = fief.ownerKingdomId == player.kingdomId;
            bool atWar = DiplomacyTradeSystem.AreAtWar(state, player.kingdomId, fief.EffectiveControllerKingdomId);
            bool atWarWithOwner = DiplomacyTradeSystem.AreAtWar(state, player.kingdomId, fief.ownerKingdomId);
            bool canTrade = !atWarWithOwner && !sameKingdom && fief.ownerKingdomId > 0;
            bool canAssaultWithoutActiveSiege = !(fief.siege != null && fief.siege.active) &&
                                                IsPlayerEligibleToAssault(state, fief, player);

            var actions = new List<(string label, bool red, Action callback)>();
            int fiefId = fief.fiefId;
            int targetKid = fief.ownerKingdomId;

            actions.Add((atWar ? "March Army to Attack" : "March Army Here", atWar, () => _manager?.OrderPlayerArmyToFief(fiefId)));

            if (canAssaultWithoutActiveSiege)
            {
                actions.Add(("Launch Siege Assault!", true, () => _manager?.TriggerPlayerSiegeAssault(fiefId)));
            }

            if (!sameKingdom && targetKid > 0)
            {
                actions.Add(("Diplomacy", false, () => _manager?.OpenDiplomacyModal(0, targetKid)));
            }

            if (canTrade)
            {
                actions.Add(("Open Trade Charter", false, () => _manager?.OpenDiplomacyModal(2, targetKid)));
            }

            if (sameKingdom && fief.ownerLordId != player.id)
            {
                actions.Add(("Inspect Lord in Council", false, () => _manager?.OpenPoliticsModal(2)));
            }

            float btnH = 38f;
            float spacing = 6f;
            float totalH = 34f + actions.Count * (btnH + spacing) + 6f;
            RectTransform card = CreateSectionCard("ForeignActionsCard", totalH);

            BloodlinesUIHelper.CreateText(card, "Hdr", "Strategic Actions", 15, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, -24f), new Vector2(-10f, -4f),
                _bodyFont, FontStyle.Bold);

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;
            float y = -30f;

            for (int i = 0; i < actions.Count; i++)
            {
                var act = actions[i];
                BloodlinesButtonSprites set = act.red ? b3 : b1;
                BloodlinesUIHelper.CreateButton(card, $"Act_{i}", act.label, 14, _bodyFont, set, _white, act.red,
                    new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, y - btnH), new Vector2(-10f, y),
                    () => act.callback?.Invoke());
                y -= (btnH + spacing);
            }
        }

        private void BuildForeignStructuresIntelCard(FiefState fief)
        {
            int count = fief.buildings != null ? fief.buildings.Count : 0;
            int maxSlots = BuildingDatabase.GetMaxBuildingSlots(fief.tier);
            float height = count > 0 ? (42f + Mathf.CeilToInt(count / 2f) * 24f + 8f) : 64f;

            RectTransform card = CreateSectionCard("ForeignBuildingsCard", height);
            BloodlinesUIHelper.CreateText(card, "Hdr", $"Known Structures ({count} / {maxSlots})", 14,
                TextAnchor.MiddleLeft, BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, -24f), new Vector2(-10f, -4f),
                _bodyFont, FontStyle.Bold);

            if (count == 0)
            {
                BloodlinesUIHelper.CreateText(card, "None", "No major fortifications or guild halls observed.", 12,
                    TextAnchor.MiddleLeft, BloodlinesUIHelper.MutedGrey,
                    new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(10f, 6f), new Vector2(-10f, -26f),
                    _bodyFont, FontStyle.Italic);
                return;
            }

            var sb = new StringBuilder();
            for (int i = 0; i < count; i++)
            {
                BuildingSlotState slot = fief.buildings[i];
                if (slot == null) continue;
                BuildingDefinition def = BuildingDatabase.GetDefinition(slot.buildingType);
                if (i > 0) sb.Append(i % 2 == 0 ? "\n" : "   •   ");
                sb.Append($"{def.displayName} <color=#E8C257>Lv {slot.level}</color>");
            }

            BloodlinesUIHelper.CreateText(card, "List", sb.ToString(), 12, TextAnchor.UpperLeft,
                BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(10f, 6f), new Vector2(-10f, -28f),
                _bodyFont, FontStyle.Normal);
        }

        // =========================================================================
        // HELPERS
        // =========================================================================

        private RectTransform CreateSectionCard(string name, float preferredHeight, bool highlightRed = false)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(_bodyContent, false);
            RectTransform rt = go.AddComponent<RectTransform>();

            LayoutElement le = go.AddComponent<LayoutElement>();
            le.preferredHeight = preferredHeight;

            Image bg = go.AddComponent<Image>();
            bg.sprite = _white;
            bg.color = highlightRed
                ? new Color(0.16f, 0.08f, 0.07f, 0.94f)
                : new Color(0.10f, 0.095f, 0.095f, 0.90f);

            return rt;
        }

        private static void RebuildLayoutAndRestoreScrollY(
            ScrollRect scrollRect,
            RectTransform content,
            float savedPixelY,
            bool resetToTop)
        {
            if (scrollRect == null || content == null) return;

            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(content);
            Canvas.ForceUpdateCanvases();

            float viewportH = scrollRect.viewport != null ? scrollRect.viewport.rect.height : 0f;
            float contentH = content.rect.height;
            float maxScrollY = Mathf.Max(0f, contentH - viewportH);

            if (resetToTop)
            {
                scrollRect.StopMovement();
                content.anchoredPosition = new Vector2(content.anchoredPosition.x, 0f);
            }
            else
            {
                float clampedY = Mathf.Clamp(savedPixelY, 0f, maxScrollY);
                content.anchoredPosition = new Vector2(content.anchoredPosition.x, clampedY);
            }

            if (scrollRect.verticalScrollbar != null)
            {
                float curY = content.anchoredPosition.y;
                float normY = maxScrollY > 0.001f ? Mathf.Clamp01(1f - (curY / maxScrollY)) : 1f;
                scrollRect.verticalScrollbar.SetValueWithoutNotify(normY);
            }

            scrollRect.Rebuild(CanvasUpdate.PostLayout);
        }

        private static bool IsPlayerEligibleToAssault(CampaignState state, FiefState fief, LordState player)
        {
            if (state == null || fief == null || player == null || player.army == null) return false;
            if (player.army.isMoving || player.army.currentFiefId != fief.fiefId) return false;
            if (player.army.GetActiveSquadCount() <= 0 && player.army.commanderHpRatio <= 0.01f) return false;
            if (fief.siege != null && fief.siege.active && fief.siege.besiegingArmyLordId == player.id) return true;
            return DiplomacyTradeSystem.AreAtWar(state, player.kingdomId, fief.EffectiveControllerKingdomId);
        }

        private static string GetBuildingCategoryHex(BuildingCategory cat)
        {
            switch (cat)
            {
                case BuildingCategory.Economy: return "#E8C257";
                case BuildingCategory.Military: return "#F07854";
                case BuildingCategory.Civic: return "#7EC4F2";
                default: return "#B8B2A6";
            }
        }

        private static string FormatBuildingBonusSummary(BuildingDefinition def, BuildingLevelStats s)
        {
            var parts = new List<string>();
            if (s.taxBonusFlat > 0f) parts.Add($"+{s.taxBonusFlat:0} Tax");
            if (s.taxBonusPct > 0f) parts.Add($"+{Mathf.RoundToInt(s.taxBonusPct * 100f)}% Tax");
            if (s.tradeBonusPct > 0f) parts.Add($"+{Mathf.RoundToInt(s.tradeBonusPct * 100f)}% Trade");
            if (s.prosperityPerMonth > 0f) parts.Add($"+{s.prosperityPerMonth:0.0} Prosp/mo");
            if (s.loyaltyBonus > 0f) parts.Add($"+{s.loyaltyBonus:0} Loy");
            if (s.maxGarrisonBonus > 0) parts.Add($"+{s.maxGarrisonBonus} Gar");
            if (s.defenseBonus > 0f) parts.Add($"+{Mathf.RoundToInt(s.defenseBonus * 100f)}% Fort");
            if (s.travelSpeedBonus > 0f) parts.Add($"+{Mathf.RoundToInt(s.travelSpeedBonus * 100f)}% Speed");
            if (s.unlocksArchers) parts.Add("Unlocks Archers");
            if (s.unlocksCavalry) parts.Add("Unlocks Cavalry");
            if (s.unlocksHeavyArmor) parts.Add("Unlocks Plate");
            else if (def.buildingType == BuildingType.Barracks && s.level == 1) parts.Add("Plate at Lv2");
            return parts.Count > 0 ? string.Join(", ", parts) : def.description;
        }

        private static string FormatInvestmentEffect(InvestmentDefinition inv)
        {
            var parts = new List<string>();
            if (inv.prosperityDelta > 0f) parts.Add($"+{inv.prosperityDelta:0} Prosp");
            if (inv.developmentDelta > 0f) parts.Add($"+{inv.developmentDelta:0} Dev");
            if (inv.loyaltyDelta > 0f) parts.Add($"+{inv.loyaltyDelta:0} Loy");
            if (inv.garrisonDelta > 0) parts.Add($"+{inv.garrisonDelta} Gar");
            return string.Join(", ", parts);
        }

        private static Color ParseHexColor(string hex, Color fallback)
        {
            if (!string.IsNullOrEmpty(hex) && ColorUtility.TryParseHtmlString(hex, out Color parsed))
                return parsed;
            return fallback;
        }

        private static void ClearChildren(Transform parent)
        {
            if (parent == null) return;
            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                Transform child = parent.GetChild(i);
                child.SetParent(null, false);
                Destroy(child.gameObject);
            }
        }

        private sealed class BuildCatalogScrollForwarder : MonoBehaviour, IScrollHandler
        {
            public ScrollRect target;

            public void OnScroll(PointerEventData eventData)
            {
                if (target != null && target.isActiveAndEnabled)
                {
                    target.OnScroll(eventData);
                }
            }
        }
    }
}
