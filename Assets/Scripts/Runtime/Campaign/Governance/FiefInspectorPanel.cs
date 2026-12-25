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
    public partial class FiefInspectorPanel : MonoBehaviour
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

            bool isDirectlyOwned = player != null && fief.ownerLordId == player.id;
            bool isSpouseOwned = player != null && !isDirectlyOwned && DynastySystem.CanManageFief(state, player.id, fief);
            bool isPlayerOwned = isDirectlyOwned || isSpouseOwned;
            bool underSiege = fief.siege != null && fief.siege.active;
            bool playerBesieging = IsPlayerEligibleToAssault(state, fief, player);

            // Auto-close build picker if fief is no longer eligible for construction
            if (_showBuildPicker && (!isPlayerOwned || fief.IsOccupied || underSiege || fief.hasActiveConstruction))
            {
                _showBuildPicker = false;
            }

            // 1. Always update Fixed Header (lightweight, outside ScrollView)
            UpdateFixedHeader(fief, fDef, ownerKingdom, isSpouseOwned);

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
                BuildLocalOrFoundUniversityCard(state, world, fief, player);
                BuildHouseManorCard(state, fief, player);

                if (isPlayerOwned && !fief.IsOccupied)
                {
                    BuildTaxAndStewardCard(state, fief, player);

                    if (fief.hasActiveConstruction && fief.activeConstruction != null)
                    {
                        BuildActiveConstructionCard(fief);
                    }

                    BuildBuildingSlotsCard(state, world, fief, fDef, player, econ, underSiege);
                    BuildInvestmentsCard(state, world, fief, player, underSiege);
                    BuildWarhostRegimentsPreviewCard(state, world, fief, player);
                    LogisticsControlsUI.BuildFiefLogisticsCard(_bodyContent, state, world, fief, player, _theme, _white, _bodyFont, _manager);
                    BuildPlayerShortcutsCard(fief, player);
                }
                else
                {
                    LogisticsControlsUI.BuildFiefLogisticsCard(_bodyContent, state, world, fief, player, _theme, _white, _bodyFont, _manager);
                    BuildForeignActionsCard(state, fief, player, ownerKingdom);
                    if (AreForeignStructuresKnown(state, fief, player))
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

            bool shouldShow = _showBuildPicker && player != null && DynastySystem.CanManageFief(state, player.id, fief) &&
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
                int maxLv = def.MaxLevel;
                int targetLv = Math.Min(maxLv, curLv + 1);
                BuildingLevelStats lvStats = def.GetLevel(targetLv);

                int finalCost = Math.Max(10, (int)Math.Round(lvStats.cost * discountMult));
                int finalDays = Math.Max(1, (int)Math.Round(lvStats.buildDays * discountMult));

                bool maxed = curLv >= maxLv;
                bool missingWater = def.requiresWater && !fDef.HasWaterAccess;
                bool slotsFull = curLv == 0 && builtCount >= maxSlots;
                bool canAfford = player.gold >= finalCost;
                bool canBuild = !maxed && !missingWater && !slotsFull && canAfford;

                string costBadge;
                if (maxed) costBadge = $"<color=#8CD97A>[MAX LV {maxLv}]</color>";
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

        private void UpdateFixedHeader(FiefState fief, CongiaFiefDef fDef, KingdomState ownerKingdom, bool isSpouseOwned = false)
        {
            _headerSwatchImg.color = ownerKingdom != null
                ? ParseHexColor(ownerKingdom.colorHex, BloodlinesUIHelper.MainRed)
                : BloodlinesUIHelper.MutedGrey;

            string fiefTitle = !string.IsNullOrEmpty(fDef.fullName) ? fDef.fullName : fDef.name;
            _headerTitleText.text = isSpouseOwned ? $"{fiefTitle}  <size=14><color=#E8C257>[Spouse's Fief]</color></size>" : fiefTitle;

            var geoTags = new List<string>();
            if (isSpouseOwned) geoTags.Add("<color=#E8C257>[Spouse's Fief]</color>");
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
                string garLabel = FormatGarrisonReadout(state, fief, player, out float garFill, out string staleBadge);
                if (_liveGarrisonText != null)
                    _liveGarrisonText.text = string.IsNullOrEmpty(staleBadge) ? garLabel : $"{garLabel}  {staleBadge}";
                if (_liveGarrisonFill != null)
                    _liveGarrisonFill.fillAmount = garFill;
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
                if (player != null)
                {
                    h = h * 31 + (int)CampaignIntelEngine.GetFiefVisibility(state, player.kingdomId, fief.fiefId);
                    h = h * 31 + (AreForeignStructuresKnown(state, fief, player) ? 1 : 0);
                }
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
                h = HashManorState(state, player, h);
                h = HashUniversityState(state, fief, player, h);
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
                    h = h * 31 + (DiplomacyTradeSystem.HasActiveTradeAgreement(state, player.kingdomId, fief.EffectiveControllerKingdomId) ? 1 : 0);
                    h = h * 31 + (fief.lastPlunderedDay + LogisticsSystem.PlunderCooldownDays > state.totalDays ? 1 : 0);
                    if (player.army != null)
                    {
                        h = h * 31 + (int)Math.Floor(player.army.supplies);
                        h = h * 31 + (player.army.supplies >= player.army.maxSupplies - 0.01f ? 1 : 0);
                        h = h * 31 + (player.army.isMoving ? 1 : 0);
                        if (player.army.squads != null)
                        {
                            h = h * 31 + player.army.squads.Count;
                            for (int s = 0; s < player.army.squads.Count; s++)
                            {
                                CampaignSquadEntry sq = player.army.squads[s];
                                if (sq == null) continue;
                                h = h * 31 + (int)Math.Round(sq.hpRatio * 100f);
                                RegimentRecord rec = RegimentEngine.GetRegiment(sq);
                                if (rec != null)
                                    h = h * 31 + (int)Math.Round(rec.xp);
                            }
                        }
                    }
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

    }
}
