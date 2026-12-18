using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace WarGame.Campaign
{
    /// <summary>
    /// Bloodlines-styled Diplomacy, Warfare & Two-Tier Trade modal (3 tabs):
    /// Tab 0: Kingdoms & Diplomacy (War, Trade Pacts, Tariffs, Embargoes — Sovereign direct or Vassal Council Motion)
    /// Tab 1: Active Wars & Interactive Peace Treaty Negotiator (Annex Occupied Fiefs, Reparations, Concessions, Liberate Vassals, Truce)
    /// Tab 2: Two-Tier Trade & Congia Markets (Strategic Goods bonuses, Active Lord Charters, New Charter Composer)
    /// </summary>
    public class DiplomacyTradeUI : MonoBehaviour
    {
        private BloodlinesUITheme _theme;
        private CampaignManager _manager;
        private Font _displayFont;
        private Font _bodyFont;
        private Sprite _white;

        private GameObject _rootObj;
        private Text _headerSubtitle;
        private Text _statusText;
        private float _statusTimer;

        private readonly StyledButton[] _tabButtons = new StyledButton[3];
        private readonly GameObject[] _tabPages = new GameObject[3];
        private int _activeTab;

        // Tab 0: Kingdoms & Diplomacy
        private int _selectedKingdomId = -1;
        private RectTransform _kingdomListContent;
        private Image _dossierCrestImg;
        private Text _dossierTitleText;
        private Text _dossierBodyText;
        private Text _dossierAuthorityNote;
        private StyledButton _warActionBtn;
        private StyledButton _tradePactBtn;
        private StyledButton _tariffCycleBtn;
        private StyledButton _embargoToggleBtn;
        private StyledButton _focusMapBtn;

        private static readonly float[] TariffCycleSteps = { 0f, 0.05f, 0.15f, 0.30f };

        // Tab 1: Active Wars & Peace Treaty Negotiator
        private int _selectedWarId = -1;
        private RectTransform _warsListContent;
        private Text _peaceHeaderText;
        private RectTransform _peaceBuilderContent;
        private Text _peaceEvalText;
        private StyledButton _peaceSubmitBtn;

        private readonly HashSet<int> _peaceSelectedFiefs = new HashSet<int>();
        private float _peaceReparationsPct;
        private bool _peaceForceTariff;
        private readonly HashSet<int> _peaceLiberatedVassals = new HashSet<int>();
        private int _peaceTruceMonths = 24;

        // Tab 2: Two-Tier Trade & Congia Markets
        private Text _strategicGoodsSummaryText;
        private Text _charterCapSummaryText;
        private RectTransform _activeChartersContent;
        private Text _kingdomDealsSummaryText;

        private int _selectedSourceFiefId = -1;
        private int _selectedGoodId = -1;
        private int _selectedTargetMarketId = -1;
        private RectTransform _sourceFiefsContent;
        private RectTransform _localGoodsContent;
        private RectTransform _targetMarketsContent;
        private Text _charterPreviewText;
        private StyledButton _establishCharterBtn;

        public bool IsOpen => _rootObj != null && _rootObj.activeSelf;

        public void Initialize(Transform canvasRoot, BloodlinesUITheme theme, CampaignManager manager)
        {
            _theme = theme;
            _manager = manager;
            Font fallback = ProceduralArt.GetGameFont();
            _displayFont = theme != null && theme.displayFont != null ? theme.displayFont : fallback;
            _bodyFont = theme != null && theme.bodyFont != null ? theme.bodyFont : fallback;
            _white = ProceduralArt.GetWhitePixel();

            BuildUI(canvasRoot);
        }

        public void Open(int tabIndex = 0, int focusKingdomId = -1)
        {
            if (_rootObj == null) return;
            _activeTab = Mathf.Clamp(tabIndex, 0, 2);
            if (focusKingdomId > 0)
            {
                _selectedKingdomId = focusKingdomId;
                TryAutoSelectWarWithKingdom(focusKingdomId);
            }
            _rootObj.SetActive(true);
            _rootObj.transform.SetAsLastSibling();
            SetStatus(string.Empty);
            RefreshNow();
        }

        public void Close()
        {
            if (_rootObj != null)
                _rootObj.SetActive(false);
        }

        public void RefreshNow()
        {
            if (!IsOpen || _manager == null || _manager.State == null || _manager.World == null)
                return;

            CampaignState state = _manager.State;
            CongiaWorldBlueprint world = _manager.World;
            LordState player = state.GetPlayerLord();
            if (player == null) return;
            KingdomState myKingdom = state.GetKingdom(player.kingdomId);
            if (myKingdom == null) return;

            UpdateHeaderAndTabs(state, player, myKingdom);

            for (int i = 0; i < _tabPages.Length; i++)
            {
                if (_tabPages[i] != null)
                    _tabPages[i].SetActive(i == _activeTab);
            }

            if (_activeTab == 0)
                RefreshTab0Kingdoms(state, world, player, myKingdom);
            else if (_activeTab == 1)
                RefreshTab1WarsAndPeace(state, world, player, myKingdom);
            else
                RefreshTab2TradeAndMarkets(state, world, player, myKingdom);
        }

        private void Update()
        {
            if (!IsOpen) return;

            if (_statusTimer > 0f)
            {
                _statusTimer -= Time.unscaledDeltaTime;
                if (_statusTimer <= 0f && _statusText != null)
                    _statusText.text = string.Empty;
            }

            if (Input.GetKeyDown(KeyCode.Escape) && !IsTypingInInputField())
            {
                Close();
            }
        }

        // =====================================================================
        // UI CONSTRUCTION
        // =====================================================================

        private void BuildUI(Transform canvasRoot)
        {
            _rootObj = new GameObject("DiplomacyTradeModal");
            _rootObj.transform.SetParent(canvasRoot, false);
            RectTransform full = _rootObj.AddComponent<RectTransform>();
            full.anchorMin = Vector2.zero;
            full.anchorMax = Vector2.one;
            full.offsetMin = Vector2.zero;
            full.offsetMax = Vector2.zero;

            Image dim = _rootObj.AddComponent<Image>();
            dim.sprite = _white;
            dim.color = new Color(0.03f, 0.02f, 0.02f, 0.80f);

            RectTransform card = BloodlinesUIHelper.CreatePanel(_rootObj.transform, "DiplomacyCard", _theme, _white,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(-680f, -410f), new Vector2(680f, 410f), useMainMenuFrame: true, redOutline: true);

            BloodlinesUIHelper.CreateText(card, "Title", "Diplomacy, Treaties & Congia Trade", 34, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.RedHover,
                new Vector2(0f, 1f), new Vector2(0.58f, 1f), new Vector2(24f, -58f), new Vector2(0f, -10f),
                _displayFont, FontStyle.Normal);

            _headerSubtitle = BloodlinesUIHelper.CreateText(card, "HeaderSub", "", 15, TextAnchor.MiddleRight,
                BloodlinesUIHelper.GoldAccent,
                new Vector2(0.45f, 1f), new Vector2(1f, 1f), new Vector2(0f, -56f), new Vector2(-66f, -14f),
                _bodyFont, FontStyle.Bold);

            BloodlinesUIHelper.CreateCloseButton(card, _theme, _white, Close);

            BloodlinesButtonSprites b2 = _theme != null ? _theme.button2 : default;
            string[] tabTitles =
            {
                "Kingdoms & Diplomacy",
                "Active Wars & Peace Treaties",
                "Two-Tier Trade & Congia Markets"
            };
            for (int i = 0; i < 3; i++)
            {
                int idx = i;
                float x0 = 0.018f + i * 0.324f;
                float x1 = x0 + 0.314f;
                _tabButtons[i] = BloodlinesUIHelper.CreateButton(card, $"TabBtn_{i}", tabTitles[i], 16, _bodyFont, b2, _white, i == 0,
                    new Vector2(x0, 1f), new Vector2(x1, 1f), new Vector2(0f, -106f), new Vector2(0f, -64f),
                    () =>
                    {
                        _activeTab = idx;
                        RefreshNow();
                    });
            }

            GameObject host = new GameObject("TabHost");
            host.transform.SetParent(card, false);
            RectTransform hostRt = host.AddComponent<RectTransform>();
            hostRt.anchorMin = Vector2.zero;
            hostRt.anchorMax = Vector2.one;
            hostRt.offsetMin = new Vector2(18f, 44f);
            hostRt.offsetMax = new Vector2(-18f, -114f);

            _tabPages[0] = BuildTab0(hostRt);
            _tabPages[1] = BuildTab1(hostRt);
            _tabPages[2] = BuildTab2(hostRt);

            RectTransform footer = BloodlinesUIHelper.CreatePanel(card, "FooterStrip", _theme, _white,
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(18f, 10f), new Vector2(-18f, 40f), false);
            _statusText = BloodlinesUIHelper.CreateText(footer, "StatusText", "", 14, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.GoldAccent,
                Vector2.zero, Vector2.one, new Vector2(12f, 0f), new Vector2(-12f, 0f), _bodyFont, FontStyle.Bold);

            _rootObj.SetActive(false);
        }

        private GameObject BuildTab0(Transform parent)
        {
            GameObject page = CreateStretchContainer(parent, "Tab0_Kingdoms");

            // Left: Kingdom Roster
            RectTransform left = BloodlinesUIHelper.CreatePanel(page.transform, "KingdomsCol", _theme, _white,
                new Vector2(0f, 0f), new Vector2(0.57f, 1f), Vector2.zero, new Vector2(-6f, 0f), false);

            BloodlinesUIHelper.CreateNoticeHeader(left, "KHdr", "Active Kingdoms of Congia", _theme, _white, _displayFont,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, -44f), new Vector2(-10f, -8f), 21);

            BloodlinesUIHelper.CreateScrollView(left, "KingdomsScroll", 8f,
                Vector2.zero, Vector2.one, new Vector2(12f, 12f), new Vector2(-12f, -52f), out _kingdomListContent);

            // Right: Selected Kingdom Dossier & Actions
            RectTransform right = BloodlinesUIHelper.CreatePanel(page.transform, "DossierCol", _theme, _white,
                new Vector2(0.57f, 0f), new Vector2(1f, 1f), new Vector2(6f, 0f), Vector2.zero, false);

            BloodlinesUIHelper.CreateNoticeHeader(right, "DHdr", "Diplomatic Dossier & Actions", _theme, _white, _displayFont,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, -44f), new Vector2(-10f, -8f), 21);

            GameObject crestGo = new GameObject("DossierCrest");
            crestGo.transform.SetParent(right, false);
            RectTransform cRt = crestGo.AddComponent<RectTransform>();
            cRt.anchorMin = new Vector2(0f, 1f);
            cRt.anchorMax = new Vector2(0f, 1f);
            cRt.offsetMin = new Vector2(16f, -94f);
            cRt.offsetMax = new Vector2(54f, -56f);
            _dossierCrestImg = crestGo.AddComponent<Image>();
            _dossierCrestImg.sprite = _white;

            _dossierTitleText = BloodlinesUIHelper.CreateText(right, "DossierTitle", "", 22, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(66f, -96f), new Vector2(-16f, -52f),
                _displayFont, FontStyle.Normal);

            RectTransform bodyBox = BloodlinesUIHelper.CreatePanel(right, "DossierBodyBox", _theme, _white,
                new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(14f, 246f), new Vector2(-14f, -104f), false);

            _dossierBodyText = BloodlinesUIHelper.CreateText(bodyBox, "DossierBody", "", 14, TextAnchor.UpperLeft,
                BloodlinesUIHelper.MainWhite,
                Vector2.zero, Vector2.one, new Vector2(14f, 10f), new Vector2(-14f, -10f), _bodyFont, FontStyle.Normal);

            _dossierAuthorityNote = BloodlinesUIHelper.CreateText(right, "AuthNote", "", 13, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(16f, 206f), new Vector2(-16f, 238f),
                _bodyFont, FontStyle.Italic);

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;

            _warActionBtn = BloodlinesUIHelper.CreateButton(right, "WarBtn", "Declare War", 16, _bodyFont, b3, _white, true,
                new Vector2(0.03f, 0f), new Vector2(0.49f, 0f), new Vector2(0f, 144f), new Vector2(0f, 198f),
                OnWarActionClicked);

            _tradePactBtn = BloodlinesUIHelper.CreateButton(right, "TradePactBtn", "Sign Trade Pact", 15, _bodyFont, b1, _white, false,
                new Vector2(0.51f, 0f), new Vector2(0.97f, 0f), new Vector2(0f, 144f), new Vector2(0f, 198f),
                OnTradePactClicked);

            _tariffCycleBtn = BloodlinesUIHelper.CreateButton(right, "TariffBtn", "Cycle Tariff (0/5/15/30%)", 14, _bodyFont, b1, _white, false,
                new Vector2(0.03f, 0f), new Vector2(0.49f, 0f), new Vector2(0f, 80f), new Vector2(0f, 134f),
                OnCycleTariffClicked);

            _embargoToggleBtn = BloodlinesUIHelper.CreateButton(right, "EmbargoBtn", "Toggle Embargo", 14, _bodyFont, b1, _white, false,
                new Vector2(0.51f, 0f), new Vector2(0.97f, 0f), new Vector2(0f, 80f), new Vector2(0f, 134f),
                OnToggleEmbargoClicked);

            _focusMapBtn = BloodlinesUIHelper.CreateButton(right, "FocusMapBtn", "Focus Capital on World Map", 14, _bodyFont, b1, _white, false,
                new Vector2(0.03f, 0f), new Vector2(0.97f, 0f), new Vector2(0f, 16f), new Vector2(0f, 64f),
                () =>
                {
                    if (_selectedKingdomId > 0)
                    {
                        _manager.FocusOnKingdom(_selectedKingdomId);
                        Close();
                    }
                });

            return page;
        }

        private GameObject BuildTab1(Transform parent)
        {
            GameObject page = CreateStretchContainer(parent, "Tab1_WarsPeace");

            // Left: Active Wars
            RectTransform left = BloodlinesUIHelper.CreatePanel(page.transform, "WarsCol", _theme, _white,
                new Vector2(0f, 0f), new Vector2(0.43f, 1f), Vector2.zero, new Vector2(-6f, 0f), false);

            BloodlinesUIHelper.CreateNoticeHeader(left, "WarsHdr", "Active Wars in Congia", _theme, _white, _displayFont,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, -44f), new Vector2(-10f, -8f), 21);

            BloodlinesUIHelper.CreateScrollView(left, "WarsScroll", 8f,
                Vector2.zero, Vector2.one, new Vector2(12f, 12f), new Vector2(-12f, -52f), out _warsListContent);

            // Right: Peace Treaty Negotiator
            RectTransform right = BloodlinesUIHelper.CreatePanel(page.transform, "PeaceCol", _theme, _white,
                new Vector2(0.43f, 0f), new Vector2(1f, 1f), new Vector2(6f, 0f), Vector2.zero, false, redOutline: true);

            BloodlinesUIHelper.CreateNoticeHeader(right, "PeaceHdr", "Peace Treaty Negotiator", _theme, _white, _displayFont,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, -44f), new Vector2(-10f, -8f), 21);

            _peaceHeaderText = BloodlinesUIHelper.CreateText(right, "PeaceSub", "", 14, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(14f, -84f), new Vector2(-14f, -48f),
                _bodyFont, FontStyle.Bold);

            BloodlinesUIHelper.CreateScrollView(right, "PeaceBuilderScroll", 8f,
                Vector2.zero, Vector2.one, new Vector2(12f, 128f), new Vector2(-12f, -88f), out _peaceBuilderContent);

            // Evaluation & Submit Footer
            RectTransform evalBox = BloodlinesUIHelper.CreatePanel(right, "EvalBox", _theme, _white,
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(12f, 66f), new Vector2(-12f, 122f), false);

            _peaceEvalText = BloodlinesUIHelper.CreateText(evalBox, "EvalTxt", "", 14, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.MainWhite,
                Vector2.zero, Vector2.one, new Vector2(12f, 4f), new Vector2(-12f, -4f), _bodyFont, FontStyle.Bold);

            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;
            _peaceSubmitBtn = BloodlinesUIHelper.CreateButton(right, "PeaceSubmitBtn", "Sign Peace Treaty", 21, _displayFont, b3, _white, true,
                new Vector2(0.14f, 0f), new Vector2(0.86f, 0f), new Vector2(0f, 12f), new Vector2(0f, 58f),
                OnSubmitPeaceTreatyClicked);

            return page;
        }

        private GameObject BuildTab2(Transform parent)
        {
            GameObject page = CreateStretchContainer(parent, "Tab2_Trade");

            // Top Summary Strip (Strategic Goods & Active Charter Cap)
            RectTransform topBar = BloodlinesUIHelper.CreatePanel(page.transform, "TradeTopBar", _theme, _white,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -86f), Vector2.zero, false, redOutline: true);

            _charterCapSummaryText = BloodlinesUIHelper.CreateText(topBar, "CharterCapTxt", "", 15, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(14f, -32f), new Vector2(-14f, -4f),
                _bodyFont, FontStyle.Bold);

            _strategicGoodsSummaryText = BloodlinesUIHelper.CreateText(topBar, "StratGoodsTxt", "", 13, TextAnchor.UpperLeft,
                BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(14f, 6f), new Vector2(-14f, -34f),
                _bodyFont, FontStyle.Normal);

            // Left Column: Active Lord Charters + Kingdom Pacts/Embargoes
            RectTransform left = BloodlinesUIHelper.CreatePanel(page.transform, "ActiveChartersCol", _theme, _white,
                new Vector2(0f, 0f), new Vector2(0.45f, 1f), Vector2.zero, new Vector2(-6f, -94f), false);

            BloodlinesUIHelper.CreateNoticeHeader(left, "ActChHdr", "Your Active Trade Charters", _theme, _white, _displayFont,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, -42f), new Vector2(-10f, -8f), 20);

            BloodlinesUIHelper.CreateScrollView(left, "ActiveChartersScroll", 7f,
                new Vector2(0f, 0.25f), new Vector2(1f, 1f), new Vector2(10f, 6f), new Vector2(-10f, -48f),
                out _activeChartersContent);

            RectTransform dealsBox = BloodlinesUIHelper.CreatePanel(left, "KingdomDealsBox", _theme, _white,
                new Vector2(0f, 0f), new Vector2(1f, 0.25f), new Vector2(10f, 10f), new Vector2(-10f, -4f), false);

            BloodlinesUIHelper.CreateText(dealsBox, "DealsHdr", "Kingdom Trade Pacts & Embargoes", 13, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, -24f), new Vector2(-10f, -2f),
                _bodyFont, FontStyle.Bold);

            _kingdomDealsSummaryText = BloodlinesUIHelper.CreateText(dealsBox, "DealsTxt", "", 12, TextAnchor.UpperLeft,
                BloodlinesUIHelper.MainWhite,
                Vector2.zero, Vector2.one, new Vector2(10f, 4f), new Vector2(-10f, -26f), _bodyFont, FontStyle.Normal);

            // Right Column: Create New Trade Charter Composer
            RectTransform right = BloodlinesUIHelper.CreatePanel(page.transform, "NewCharterCol", _theme, _white,
                new Vector2(0.45f, 0f), new Vector2(1f, 1f), new Vector2(6f, 0f), new Vector2(0f, -94f), false);

            BloodlinesUIHelper.CreateNoticeHeader(right, "NewChHdr", "Establish New Lord Trade Charter", _theme, _white, _displayFont,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, -42f), new Vector2(-10f, -8f), 20);

            // Top Half of Right Col split into Step 1 (Source Fief) and Step 2 (Local Goods)
            BloodlinesUIHelper.CreateText(right, "S1Lbl", "1. Source Owned Fief", 14, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 1f), new Vector2(0.50f, 1f), new Vector2(12f, -72f), new Vector2(-6f, -48f),
                _bodyFont, FontStyle.Bold);

            BloodlinesUIHelper.CreateText(right, "S2Lbl", "2. Local Congia Export Good", 14, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.GoldAccent,
                new Vector2(0.50f, 1f), new Vector2(1f, 1f), new Vector2(6f, -72f), new Vector2(-12f, -48f),
                _bodyFont, FontStyle.Bold);

            RectTransform fiefBox = BloodlinesUIHelper.CreatePanel(right, "SrcFiefBox", _theme, _white,
                new Vector2(0f, 0.60f), new Vector2(0.50f, 1f), new Vector2(12f, 4f), new Vector2(-4f, -74f), false);
            BloodlinesUIHelper.CreateScrollView(fiefBox, "SrcFiefScroll", 5f,
                Vector2.zero, Vector2.one, new Vector2(6f, 6f), new Vector2(-6f, -6f), out _sourceFiefsContent);

            RectTransform goodsBox = BloodlinesUIHelper.CreatePanel(right, "LocalGoodsBox", _theme, _white,
                new Vector2(0.50f, 0.60f), new Vector2(1f, 1f), new Vector2(4f, 4f), new Vector2(-12f, -74f), false);
            BloodlinesUIHelper.CreateScrollView(goodsBox, "GoodsScroll", 5f,
                Vector2.zero, Vector2.one, new Vector2(6f, 6f), new Vector2(-6f, -6f), out _localGoodsContent);

            // Step 3: Target Congia Markets
            BloodlinesUIHelper.CreateText(right, "S3Lbl", "3. Target Congia Market (Sorted by Live Estimated Profit)", 14, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 0.60f), new Vector2(1f, 0.60f), new Vector2(12f, -26f), new Vector2(-12f, -2f),
                _bodyFont, FontStyle.Bold);

            RectTransform mktBox = BloodlinesUIHelper.CreatePanel(right, "MarketsBox", _theme, _white,
                new Vector2(0f, 0f), new Vector2(1f, 0.60f), new Vector2(12f, 108f), new Vector2(-12f, -28f), false);
            BloodlinesUIHelper.CreateScrollView(mktBox, "MarketsScroll", 5f,
                Vector2.zero, Vector2.one, new Vector2(6f, 6f), new Vector2(-6f, -6f), out _targetMarketsContent);

            // Bottom Preview & Submit
            RectTransform prevBox = BloodlinesUIHelper.CreatePanel(right, "ChPrevBox", _theme, _white,
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(12f, 56f), new Vector2(-12f, 102f), false);
            _charterPreviewText = BloodlinesUIHelper.CreateText(prevBox, "PrevTxt", "", 13, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.MainWhite,
                Vector2.zero, Vector2.one, new Vector2(10f, 2f), new Vector2(-10f, -2f), _bodyFont, FontStyle.Normal);

            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;
            _establishCharterBtn = BloodlinesUIHelper.CreateButton(right, "EstablishBtn",
                $"Establish Charter ({DiplomacyTradeSystem.CharterSetupFee:0}u)", 19, _displayFont, b3, _white, true,
                new Vector2(0.16f, 0f), new Vector2(0.84f, 0f), new Vector2(0f, 10f), new Vector2(0f, 50f),
                OnEstablishCharterClicked);

            return page;
        }

        // =====================================================================
        // HEADER & TABS
        // =====================================================================

        private void UpdateHeaderAndTabs(CampaignState state, LordState player, KingdomState myKingdom)
        {
            List<WarState> myWars = DiplomacyTradeSystem.GetActiveWarsForKingdom(state, myKingdom.id);
            string roleTag = player.isRuler ? "Sovereign" : "Vassal";
            _headerSubtitle.text = $"{myKingdom.name} ({roleTag})  |  Gold: {player.gold:0}u  |  Inf: {player.influence:0.#}  |  Active Wars: {myWars.Count}";

            _tabButtons[0].label.text = "Kingdoms & Diplomacy";
            _tabButtons[1].label.text = myWars.Count > 0
                ? $"Active Wars & Peace ({myWars.Count})"
                : "Active Wars & Peace";
            _tabButtons[2].label.text = "Two-Tier Trade & Markets";

            for (int i = 0; i < _tabButtons.Length; i++)
                BloodlinesUIHelper.SetButtonActiveStyle(_tabButtons[i], _white, i == _activeTab);
        }

        // =====================================================================
        // TAB 0 — KINGDOMS & DIPLOMACY
        // =====================================================================

        private void RefreshTab0Kingdoms(CampaignState state, CongiaWorldBlueprint world, LordState player, KingdomState myKingdom)
        {
            ClearChildren(_kingdomListContent);
            if (state.kingdoms == null || state.kingdoms.Count == 0) return;

            // Ensure valid selected kingdom (prefer a foreign kingdom first)
            if (_selectedKingdomId <= 0 || state.GetKingdom(_selectedKingdomId) == null)
            {
                _selectedKingdomId = myKingdom.id;
                for (int i = 0; i < state.kingdoms.Count; i++)
                {
                    if (state.kingdoms[i] != null && state.kingdoms[i].id != myKingdom.id)
                    {
                        _selectedKingdomId = state.kingdoms[i].id;
                        break;
                    }
                }
            }

            // Sort: active kingdoms with fiefs first, own kingdom at top, then by fief count desc
            var sorted = new List<KingdomState>(state.kingdoms);
            sorted.Sort((a, b) =>
            {
                if (a == null || b == null) return 0;
                bool aOwn = a.id == myKingdom.id;
                bool bOwn = b.id == myKingdom.id;
                if (aOwn != bOwn) return bOwn.CompareTo(aOwn);
                int af = state.GetFiefsOwnedByKingdom(a.id).Count;
                int bf = state.GetFiefsOwnedByKingdom(b.id).Count;
                if (af != bf) return bf.CompareTo(af);
                return a.id.CompareTo(b.id);
            });

            BloodlinesButtonSprites b2 = _theme != null ? _theme.button2 : default;

            for (int i = 0; i < sorted.Count; i++)
            {
                KingdomState k = sorted[i];
                if (k == null) continue;
                int kid = k.id;
                int fiefCount = state.GetFiefsOwnedByKingdom(kid).Count;
                bool isSelf = kid == myKingdom.id;
                bool isSelected = kid == _selectedKingdomId;

                string relBadge;
                string tradeBadge;
                if (isSelf)
                {
                    relBadge = "<color=#66DD77>YOUR REALM</color>";
                    tradeBadge = $"Tax {Math.Round(k.vassalTaxRate * 100f)}%";
                }
                else
                {
                    DiplomaticStance stance = DiplomacyTradeSystem.GetRelation(state, myKingdom.id, kid);
                    KingdomRelationEntry relEntry = myKingdom.GetRelation(kid);
                    int op = relEntry != null ? relEntry.opinion : 0;
                    bool atWar = DiplomacyTradeSystem.AreAtWar(state, myKingdom.id, kid);
                    bool truce = DiplomacyTradeSystem.HasActiveTruce(state, myKingdom.id, kid);
                    relBadge = atWar
                        ? "<color=#EE4444>AT WAR</color>"
                        : $"{ColorStance(stance)} ({op:+0;-0;0})" + (truce ? " <color=#E8C257>[Truce]</color>" : "");

                    float effTariff = DiplomacyTradeSystem.GetEffectiveTariff(state, myKingdom.id, kid, out bool embargoed);
                    KingdomTradeDeal deal = state.GetTradeDeal(myKingdom.id, kid);
                    if (embargoed)
                        tradeBadge = "<color=#EE6644>EMBARGO</color>";
                    else if (deal != null && deal.isTradePact)
                        tradeBadge = "<color=#66DD77>Trade Pact (0%)</color>";
                    else
                        tradeBadge = $"Tariff {Math.Round(effTariff * 100f)}%";
                }

                string suzInfo = string.Empty;
                if (k.suzerainKingdomId > 0)
                {
                    KingdomState suz = state.GetKingdom(k.suzerainKingdomId);
                    suzInfo = suz != null ? $"  |  Vassal of {suz.name}" : "";
                }

                RectTransform row = CreateCardRow(_kingdomListContent, $"KRow_{kid}", 72f, redOutline: isSelected);

                GameObject crest = new GameObject("Crest");
                crest.transform.SetParent(row, false);
                RectTransform crRt = crest.AddComponent<RectTransform>();
                crRt.anchorMin = new Vector2(0f, 0.5f);
                crRt.anchorMax = new Vector2(0f, 0.5f);
                crRt.offsetMin = new Vector2(10f, -22f);
                crRt.offsetMax = new Vector2(24f, 22f);
                Image crImg = crest.AddComponent<Image>();
                crImg.sprite = _white;
                crImg.color = ParseHexColor(k.colorHex, BloodlinesUIHelper.MainRed);

                string label =
                    $"<b>{k.name}</b>  <color=#B8B8B8>({CampaignEnumHelpers.GetPoliticalSystemLabel(k.politicalSystem)})</color>  —  {relBadge}\n" +
                    $"<size=12><color=#C0C0C0>Fiefs: {fiefCount}  |  Treasury: {k.treasury:0}u  |  {tradeBadge}{suzInfo}</color></size>";

                StyledButton btn = BloodlinesUIHelper.CreateButton(row, $"SelK_{kid}", label, 13, _bodyFont, b2, _white, isSelected,
                    Vector2.zero, Vector2.one, new Vector2(30f, 4f), new Vector2(-6f, -4f),
                    () =>
                    {
                        _selectedKingdomId = kid;
                        RefreshNow();
                    });
                btn.label.alignment = TextAnchor.MiddleLeft;
            }

            // Refresh Dossier
            KingdomState sel = state.GetKingdom(_selectedKingdomId);
            if (sel == null) return;

            bool selfSelected = sel.id == myKingdom.id;
            _dossierCrestImg.color = ParseHexColor(sel.colorHex, BloodlinesUIHelper.MainRed);
            _dossierTitleText.text = string.IsNullOrEmpty(sel.fullName) ? sel.name : sel.fullName;

            LordState selRuler = state.GetLord(sel.rulerLordId);
            string rulerName = selRuler != null ? selRuler.FullTitle(sel.politicalSystem) : "Vacant";
            CongiaFiefDef capDef = world.GetFief(sel.capitalFiefId);
            string capName = capDef != null ? capDef.DisplayName : "None";
            int selFiefs = state.GetFiefsOwnedByKingdom(sel.id).Count;

            string suzStr = "Independent Sovereign";
            if (sel.suzerainKingdomId > 0)
            {
                KingdomState suz = state.GetKingdom(sel.suzerainKingdomId);
                suzStr = suz != null ? $"Vassal of {suz.name}" : $"Vassal (#{sel.suzerainKingdomId})";
            }
            var vassals = GetVassalNames(state, sel.id);
            string vassalStr = vassals.Count > 0 ? string.Join(", ", vassals) : "None";

            string relDetail;
            if (selfSelected)
            {
                relDetail = "This is your own realm.";
            }
            else
            {
                DiplomaticStance stance = DiplomacyTradeSystem.GetRelation(state, myKingdom.id, sel.id);
                KingdomRelationEntry re = myKingdom.GetRelation(sel.id);
                int op = re != null ? re.opinion : 0;
                bool truce = DiplomacyTradeSystem.HasActiveTruce(state, myKingdom.id, sel.id);
                float tariff = DiplomacyTradeSystem.GetEffectiveTariff(state, myKingdom.id, sel.id, out bool emb);
                KingdomTradeDeal deal = state.GetTradeDeal(myKingdom.id, sel.id);
                string tradeLine = emb ? "<color=#EE5555>EMBARGOED (Trade Blocked)</color>"
                    : (deal != null && deal.isTradePact ? "<color=#66DD77>Active Trade Pact (0% Tariff)</color>"
                    : $"Effective Tariff: {Math.Round(tariff * 100f)}%");
                relDetail = $"<b>Relation with {myKingdom.name}:</b> {ColorStance(stance)} (Opinion {op:+0;-0;0})" +
                            (truce ? " — <color=#E8C257>ACTIVE TRUCE</color>" : "") +
                            $"\n<b>Trade Status:</b> {tradeLine}";
            }

            List<WarState> selWars = DiplomacyTradeSystem.GetActiveWarsForKingdom(state, sel.id);
            string warLine = selWars.Count > 0
                ? string.Join(", ", selWars.ConvertAll(w => w.name))
                : "At Peace";

            _dossierBodyText.text =
                $"<b>Government:</b> {CampaignEnumHelpers.GetPoliticalSystemLabel(sel.politicalSystem)}\n" +
                $"<b>Ruler:</b> {rulerName}\n" +
                $"<b>Capital:</b> {capName}   |   <b>Fiefs:</b> {selFiefs}   |   <b>Treasury:</b> {sel.treasury:0}u\n" +
                $"<b>War Exhaustion:</b> {sel.warExhaustion:0.#}%\n" +
                $"<b>Suzerain:</b> {suzStr}\n" +
                $"<b>Vassals:</b> {vassalStr}\n" +
                $"<b>Current Wars:</b> {warLine}\n\n" +
                relDetail;

            _dossierAuthorityNote.text = player.isRuler
                ? "Authority: Sovereign — Diplomatic edicts execute immediately."
                : "Authority: Vassal — Diplomatic actions submit a Kingdom Council Motion (requires Influence).";

            // Configure Action Buttons
            if (selfSelected)
            {
                _warActionBtn.label.text = "Own Realm";
                _warActionBtn.button.interactable = false;
                _tradePactBtn.label.text = "Trade Pact";
                _tradePactBtn.button.interactable = false;
                _tariffCycleBtn.label.text = "Cycle Tariff";
                _tariffCycleBtn.button.interactable = false;
                _embargoToggleBtn.label.text = "Toggle Embargo";
                _embargoToggleBtn.button.interactable = false;
            }
            else
            {
                bool atWar = DiplomacyTradeSystem.AreAtWar(state, myKingdom.id, sel.id);
                bool truce = DiplomacyTradeSystem.HasActiveTruce(state, myKingdom.id, sel.id);
                KingdomTradeDeal deal = state.GetTradeDeal(myKingdom.id, sel.id);
                KingdomTariffEntry myTar = myKingdom.GetTariff(sel.id);
                bool myEmbargo = myTar != null && myTar.embargo;
                float curTariff = myTar != null ? myTar.rate : DiplomacyTradeSystem.GetEffectiveTariff(state, myKingdom.id, sel.id, out _);
                float nextTariff = GetNextTariffStep(curTariff);

                if (atWar)
                {
                    _warActionBtn.label.text = "Negotiate Peace ->";
                    _warActionBtn.button.interactable = true;
                }
                else
                {
                    _warActionBtn.label.text = player.isRuler
                        ? (truce ? "War Blocked (Truce)" : "Declare War")
                        : (truce ? "Truce Active" : $"Propose War ({PoliticsSystem.GetMotionProposalCost(MotionType.DeclareWar):0} Inf)");
                    _warActionBtn.button.interactable = !truce;
                }

                bool alreadyPact = deal != null && deal.isTradePact && !deal.isEmbargo;
                _tradePactBtn.label.text = alreadyPact
                    ? "Trade Pact Active"
                    : (player.isRuler
                        ? "Sign Trade Pact (0%)"
                        : $"Propose Trade Pact ({PoliticsSystem.GetMotionProposalCost(MotionType.TradePact):0} Inf)");
                _tradePactBtn.button.interactable = !atWar && !alreadyPact;

                _tariffCycleBtn.label.text = player.isRuler
                    ? $"Cycle Tariff: {Math.Round(curTariff * 100f)}% -> {Math.Round(nextTariff * 100f)}%"
                    : $"Propose Tariff -> {Math.Round(nextTariff * 100f)}%";
                _tariffCycleBtn.button.interactable = !atWar;

                _embargoToggleBtn.label.text = player.isRuler
                    ? (myEmbargo ? "Lift Embargo" : "Impose Embargo")
                    : (myEmbargo ? "Propose Lift Embargo" : $"Propose Embargo ({PoliticsSystem.GetMotionProposalCost(MotionType.Embargo):0} Inf)");
                _embargoToggleBtn.button.interactable = !atWar;
            }
        }

        private void OnWarActionClicked()
        {
            if (!TryGetDiplomacyPair(out CampaignState state, out LordState player, out KingdomState myK, out KingdomState targetK))
                return;

            if (DiplomacyTradeSystem.AreAtWar(state, myK.id, targetK.id))
            {
                TryAutoSelectWarWithKingdom(targetK.id);
                _activeTab = 1;
                RefreshNow();
                return;
            }

            if (player.isRuler)
            {
                if (DiplomacyTradeSystem.DeclareWar(state, _manager.World, myK.id, targetK.id, null, out WarState war, out string reason))
                {
                    if (war != null) SelectWar(war.warId);
                    _manager.NotifyStateChanged(reason);
                }
                SetStatus(reason);
                RefreshNow();
            }
            else
            {
                var motion = new PoliticalMotion
                {
                    kingdomId = myK.id,
                    proposerLordId = player.id,
                    motionType = MotionType.DeclareWar,
                    targetKingdomId = targetK.id
                };
                if (PoliticsSystem.ProposeMotion(state, _manager.World, motion, out string reason))
                    _manager.NotifyStateChanged(reason);
                SetStatus(reason);
                RefreshNow();
            }
        }

        private void OnTradePactClicked()
        {
            if (!TryGetDiplomacyPair(out CampaignState state, out LordState player, out KingdomState myK, out KingdomState targetK))
                return;

            if (player.isRuler)
            {
                if (DiplomacyTradeSystem.SignKingdomTradePact(state, myK.id, targetK.id, out string reason))
                    _manager.NotifyStateChanged(reason);
                SetStatus(reason);
                RefreshNow();
            }
            else
            {
                var motion = new PoliticalMotion
                {
                    kingdomId = myK.id,
                    proposerLordId = player.id,
                    motionType = MotionType.TradePact,
                    targetKingdomId = targetK.id
                };
                if (PoliticsSystem.ProposeMotion(state, _manager.World, motion, out string reason))
                    _manager.NotifyStateChanged(reason);
                SetStatus(reason);
                RefreshNow();
            }
        }

        private void OnCycleTariffClicked()
        {
            if (!TryGetDiplomacyPair(out CampaignState state, out LordState player, out KingdomState myK, out KingdomState targetK))
                return;

            KingdomTariffEntry cur = myK.GetTariff(targetK.id);
            float curRate = cur != null ? cur.rate : DiplomacyTradeSystem.GetEffectiveTariff(state, myK.id, targetK.id, out _);
            float nextRate = GetNextTariffStep(curRate);

            if (player.isRuler)
            {
                if (DiplomacyTradeSystem.SetKingdomTariff(state, myK.id, targetK.id, nextRate, embargo: false, out string reason))
                    _manager.NotifyStateChanged(reason);
                SetStatus(reason);
                RefreshNow();
            }
            else
            {
                var motion = new PoliticalMotion
                {
                    kingdomId = myK.id,
                    proposerLordId = player.id,
                    motionType = MotionType.TariffChange,
                    targetKingdomId = targetK.id,
                    newTaxRate = nextRate
                };
                if (PoliticsSystem.ProposeMotion(state, _manager.World, motion, out string reason))
                    _manager.NotifyStateChanged(reason);
                SetStatus(reason);
                RefreshNow();
            }
        }

        private void OnToggleEmbargoClicked()
        {
            if (!TryGetDiplomacyPair(out CampaignState state, out LordState player, out KingdomState myK, out KingdomState targetK))
                return;

            KingdomTariffEntry cur = myK.GetTariff(targetK.id);
            bool currentlyEmbargoed = cur != null && cur.embargo;

            if (player.isRuler)
            {
                bool nextEmb = !currentlyEmbargoed;
                float nextRate = nextEmb ? 1.0f : 0.10f;
                if (DiplomacyTradeSystem.SetKingdomTariff(state, myK.id, targetK.id, nextRate, nextEmb, out string reason))
                    _manager.NotifyStateChanged(reason);
                SetStatus(reason);
                RefreshNow();
            }
            else
            {
                PoliticalMotion motion = currentlyEmbargoed
                    ? new PoliticalMotion
                    {
                        kingdomId = myK.id,
                        proposerLordId = player.id,
                        motionType = MotionType.TariffChange,
                        targetKingdomId = targetK.id,
                        newTaxRate = 0.10f,
                        summary = $"Lift Trade Embargo on {targetK.name}"
                    }
                    : new PoliticalMotion
                    {
                        kingdomId = myK.id,
                        proposerLordId = player.id,
                        motionType = MotionType.Embargo,
                        targetKingdomId = targetK.id
                    };

                if (PoliticsSystem.ProposeMotion(state, _manager.World, motion, out string reason))
                    _manager.NotifyStateChanged(reason);
                SetStatus(reason);
                RefreshNow();
            }
        }

        private bool TryGetDiplomacyPair(out CampaignState state, out LordState player, out KingdomState myK, out KingdomState targetK)
        {
            state = _manager != null ? _manager.State : null;
            player = state != null ? state.GetPlayerLord() : null;
            myK = (state != null && player != null) ? state.GetKingdom(player.kingdomId) : null;
            targetK = state != null ? state.GetKingdom(_selectedKingdomId) : null;
            return state != null && player != null && myK != null && targetK != null && myK.id != targetK.id;
        }

        private static float GetNextTariffStep(float currentRate)
        {
            for (int i = 0; i < TariffCycleSteps.Length; i++)
            {
                if (TariffCycleSteps[i] > currentRate + 0.01f)
                    return TariffCycleSteps[i];
            }
            return TariffCycleSteps[0];
        }

        // =====================================================================
        // TAB 1 — ACTIVE WARS & PEACE TREATY NEGOTIATOR
        // =====================================================================

        private void RefreshTab1WarsAndPeace(CampaignState state, CongiaWorldBlueprint world, LordState player, KingdomState myKingdom)
        {
            ClearChildren(_warsListContent);

            var activeWars = new List<WarState>();
            if (state.wars != null)
            {
                for (int i = 0; i < state.wars.Count; i++)
                {
                    if (state.wars[i] != null && state.wars[i].isActive)
                        activeWars.Add(state.wars[i]);
                }
            }

            // Sort player's kingdom wars first
            activeWars.Sort((a, b) =>
            {
                bool aMine = a.InvolvesKingdom(myKingdom.id);
                bool bMine = b.InvolvesKingdom(myKingdom.id);
                if (aMine != bMine) return bMine.CompareTo(aMine);
                return a.warId.CompareTo(b.warId);
            });

            // Validate selected war
            WarState selectedWar = null;
            for (int i = 0; i < activeWars.Count; i++)
            {
                if (activeWars[i].warId == _selectedWarId)
                {
                    selectedWar = activeWars[i];
                    break;
                }
            }
            if (selectedWar == null && activeWars.Count > 0)
            {
                selectedWar = activeWars[0];
                SelectWar(selectedWar.warId);
            }

            if (activeWars.Count == 0)
            {
                RectTransform emptyRow = CreateCardRow(_warsListContent, "NoWars", 80f, redOutline: false);
                BloodlinesUIHelper.CreateText(emptyRow, "Txt",
                    "Congia is currently at peace.\nNo active wars exist between any realms.", 14,
                    TextAnchor.MiddleCenter, BloodlinesUIHelper.MutedGrey,
                    Vector2.zero, Vector2.one, new Vector2(12f, 6f), new Vector2(-12f, -6f), _bodyFont, FontStyle.Italic);
            }
            else
            {
                BloodlinesButtonSprites b2 = _theme != null ? _theme.button2 : default;
                for (int i = 0; i < activeWars.Count; i++)
                {
                    WarState war = activeWars[i];
                    DiplomacyTradeSystem.RecalculateWarscore(state, world, war);
                    bool involvesMe = war.InvolvesKingdom(myKingdom.id);
                    bool isSel = selectedWar != null && war.warId == selectedWar.warId;

                    CountOccupiedFiefsForWar(state, war, out int atkOcc, out int defOcc);
                    string atkStr = JoinKingdomNames(state, war.attackerKingdomIds);
                    string defStr = JoinKingdomNames(state, war.defenderKingdomIds);

                    RectTransform card = CreateCardRow(_warsListContent, $"WarRow_{war.warId}", 122f, redOutline: isSel || involvesMe);

                    int wid = war.warId;
                    StyledButton selBtn = BloodlinesUIHelper.CreateButton(card, "SelBtn", "", 13, _bodyFont, b2, _white, isSel,
                        Vector2.zero, Vector2.one, new Vector2(4f, 4f), new Vector2(-4f, -4f),
                        () =>
                        {
                            SelectWar(wid);
                            RefreshNow();
                        });
                    selBtn.label.text = string.Empty;

                    string tag = involvesMe ? " <color=#EE4444>[YOUR WAR]</color>" : " <color=#A0A0A0>[Foreign]</color>";
                    BloodlinesUIHelper.CreateText(card, "WTitle", $"<b>{war.name}</b>{tag}  <size=12>(Since {war.startYear} AE)</size>",
                        15, TextAnchor.MiddleLeft, BloodlinesUIHelper.GoldAccent,
                        new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(14f, -30f), new Vector2(-14f, -6f),
                        _bodyFont, FontStyle.Normal).raycastTarget = false;

                    BloodlinesUIHelper.CreateText(card, "WSides",
                        $"<color=#E88866>Atk:</color> {atkStr}  vs  <color=#88B8EE>Def:</color> {defStr}",
                        12, TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                        new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(14f, -54f), new Vector2(-14f, -32f),
                        _bodyFont, FontStyle.Normal).raycastTarget = false;

                    // Visual Warscore Bar (-100..+100)
                    BuildWarscoreBar(card, war.warscore, -80f, -60f);

                    string wsTxt = war.warscore >= 0f
                        ? $"<color=#E88866>Attacker +{war.warscore:0.#}%</color>"
                        : $"<color=#88B8EE>Defender +{-war.warscore:0.#}%</color>";

                    BloodlinesUIHelper.CreateText(card, "WStats",
                        $"Warscore: {wsTxt}   |   Battles: {war.attackerBattlesWon}-{war.defenderBattlesWon}   |   Occupied: {atkOcc} / {defOcc}",
                        12, TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                        new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(14f, 8f), new Vector2(-14f, 34f),
                        _bodyFont, FontStyle.Normal).raycastTarget = false;
                }
            }

            // Refresh Right Side: Peace Treaty Negotiator
            RefreshPeaceNegotiator(state, world, player, myKingdom, selectedWar);
        }

        private void BuildWarscoreBar(Transform parent, float warscore, float bottomOffset, float topOffset)
        {
            GameObject bg = new GameObject("WarscoreBar");
            bg.transform.SetParent(parent, false);
            RectTransform bgRt = bg.AddComponent<RectTransform>();
            bgRt.anchorMin = new Vector2(0.03f, 1f);
            bgRt.anchorMax = new Vector2(0.97f, 1f);
            bgRt.offsetMin = new Vector2(0f, bottomOffset);
            bgRt.offsetMax = new Vector2(0f, topOffset);
            Image bgImg = bg.AddComponent<Image>();
            bgImg.sprite = _white;
            bgImg.color = new Color(0.10f, 0.10f, 0.12f, 0.95f);
            bgImg.raycastTarget = false;

            float norm = Mathf.Clamp(warscore / 100f, -1f, 1f);
            GameObject fill = new GameObject("Fill");
            fill.transform.SetParent(bgRt, false);
            RectTransform fRt = fill.AddComponent<RectTransform>();
            if (norm >= 0f)
            {
                fRt.anchorMin = new Vector2(0.5f, 0f);
                fRt.anchorMax = new Vector2(0.5f + norm * 0.5f, 1f);
            }
            else
            {
                fRt.anchorMin = new Vector2(0.5f + norm * 0.5f, 0f);
                fRt.anchorMax = new Vector2(0.5f, 1f);
            }
            fRt.offsetMin = Vector2.zero;
            fRt.offsetMax = Vector2.zero;
            Image fImg = fill.AddComponent<Image>();
            fImg.sprite = _white;
            fImg.color = norm >= 0f ? new Color(0.76f, 0.16f, 0.10f, 1f) : new Color(0.22f, 0.48f, 0.78f, 1f);
            fImg.raycastTarget = false;

            // Center 0% Divider
            GameObject mid = new GameObject("CenterLine");
            mid.transform.SetParent(bgRt, false);
            RectTransform mRt = mid.AddComponent<RectTransform>();
            mRt.anchorMin = new Vector2(0.5f, 0f);
            mRt.anchorMax = new Vector2(0.5f, 1f);
            mRt.offsetMin = new Vector2(-1f, -2f);
            mRt.offsetMax = new Vector2(1f, 2f);
            Image mImg = mid.AddComponent<Image>();
            mImg.sprite = _white;
            mImg.color = BloodlinesUIHelper.GoldAccent;
            mImg.raycastTarget = false;
        }

        private void RefreshPeaceNegotiator(CampaignState state, CongiaWorldBlueprint world, LordState player, KingdomState myKingdom, WarState war)
        {
            ClearChildren(_peaceBuilderContent);

            if (war == null || !war.InvolvesKingdom(myKingdom.id))
            {
                _peaceHeaderText.text = war == null
                    ? "Select an active war involving your realm to negotiate terms."
                    : $"{war.name} — Foreign Conflict (Your realm is not a belligerent).";
                _peaceEvalText.text = "No negotiable war selected.";
                _peaceSubmitBtn.button.interactable = false;
                _peaceSubmitBtn.label.text = player.isRuler ? "Sign Peace Treaty" : "Propose Peace in Council";
                return;
            }

            int enemyLeaderId = GetPrimaryEnemyKingdomId(war, myKingdom.id);
            KingdomState enemyLeader = state.GetKingdom(enemyLeaderId);
            string enemyName = enemyLeader != null ? enemyLeader.name : "Enemy Coalition";
            float myWarscore = war.IsAttacker(myKingdom.id) ? war.warscore : -war.warscore;
            float enemyExh = enemyLeader != null ? enemyLeader.warExhaustion : 0f;

            _peaceHeaderText.text = $"{war.name}  |  vs {enemyName}  |  Your Warscore: {myWarscore:+0.#;-0.#;0}%  |  Enemy Exhaustion: {enemyExh:0.#}%";

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesButtonSprites b2 = _theme != null ? _theme.button2 : default;

            // Section 1: Occupied Enemy Fiefs eligible to annex
            AddSectionHeader(_peaceBuilderContent, "1. Annex Occupied Enemy Fiefs");
            var eligibleFiefs = GetEligibleOccupiedFiefs(state, war, myKingdom.id);

            // Prune any no-longer-valid selections
            _peaceSelectedFiefs.RemoveWhere(fid => !eligibleFiefs.Exists(f => f.fiefId == fid));

            if (eligibleFiefs.Count == 0)
            {
                RectTransform noneRow = CreateCardRow(_peaceBuilderContent, "NoOccFiefs", 40f, false);
                BloodlinesUIHelper.CreateText(noneRow, "Txt",
                    "No enemy fiefs are currently occupied by your coalition. Siege & occupy fiefs on the map to demand them in peace!",
                    13, TextAnchor.MiddleLeft, BloodlinesUIHelper.MutedGrey,
                    Vector2.zero, Vector2.one, new Vector2(12f, 2f), new Vector2(-12f, -2f), _bodyFont, FontStyle.Italic);
            }
            else
            {
                for (int i = 0; i < eligibleFiefs.Count; i++)
                {
                    FiefState f = eligibleFiefs[i];
                    int fid = f.fiefId;
                    CongiaFiefDef fDef = world.GetFief(fid);
                    string fName = fDef != null ? fDef.DisplayName : $"Fief #{fid}";
                    LordState occLord = state.GetLord(f.occupierLordId);
                    string occName = occLord != null ? occLord.name : "Coalition";
                    KingdomState origK = state.GetKingdom(f.ownerKingdomId);
                    string origName = origK != null ? origK.name : "";

                    var singleDraft = new PeaceTreatyDraft { cededFiefIds = new List<int> { fid } };
                    float fCost = DiplomacyTradeSystem.ComputePeaceTreatyCost(state, world, singleDraft);

                    bool checkedOn = _peaceSelectedFiefs.Contains(fid);
                    string mark = checkedOn ? "<color=#66DD77>[X]</color>" : "<color=#888888>[ ]</color>";
                    string lbl = $"{mark} <b>{fName}</b> ({f.tier}, {origName})  —  <color=#E8C257>Cost: {fCost:0.#} WS</color>  |  Occupier: {occName}";

                    StyledButton fBtn = BloodlinesUIHelper.CreateButton(_peaceBuilderContent, $"Annex_{fid}", lbl, 13, _bodyFont, b2, _white, checkedOn,
                        Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                        () =>
                        {
                            if (!_peaceSelectedFiefs.Add(fid))
                                _peaceSelectedFiefs.Remove(fid);
                            RefreshNow();
                        });
                    fBtn.label.alignment = TextAnchor.MiddleLeft;
                    SetRowHeight(fBtn.button.gameObject, 42f);
                }
            }

            // Section 2: War Reparations (0% / 10% / 20% for 24 months)
            AddSectionHeader(_peaceBuilderContent, "2. War Reparations (24 Months)");
            RectTransform repRow = CreateCardRow(_peaceBuilderContent, "RepRow", 46f, false);
            float[] repVals = { 0f, 0.10f, 0.20f };
            string[] repLabels = { "None (0 WS)", "10% Income (10 WS)", "20% Income (20 WS)" };
            for (int i = 0; i < repVals.Length; i++)
            {
                float rv = repVals[i];
                float x0 = 0.015f + i * 0.326f;
                BloodlinesUIHelper.CreateButton(repRow, $"Rep_{i}", repLabels[i], 13, _bodyFont, b1, _white,
                    Mathf.Abs(_peaceReparationsPct - rv) < 0.005f,
                    new Vector2(x0, 0.12f), new Vector2(x0 + 0.314f, 0.88f), Vector2.zero, Vector2.zero,
                    () =>
                    {
                        _peaceReparationsPct = rv;
                        RefreshNow();
                    });
            }

            // Section 3: Trade Concessions / Lift Embargo
            AddSectionHeader(_peaceBuilderContent, "3. Commercial Concessions");
            string tcMark = _peaceForceTariff ? "<color=#66DD77>[X]</color>" : "<color=#888888>[ ]</color>";
            StyledButton tcBtn = BloodlinesUIHelper.CreateButton(_peaceBuilderContent, "TariffConcBtn",
                $"{tcMark} Force Trade Concessions & Lift Embargo (0% tariff for truce duration) — <color=#E8C257>10 WS</color>",
                13, _bodyFont, b2, _white, _peaceForceTariff,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                () =>
                {
                    _peaceForceTariff = !_peaceForceTariff;
                    RefreshNow();
                });
            tcBtn.label.alignment = TextAnchor.MiddleLeft;
            SetRowHeight(tcBtn.button.gameObject, 42f);

            // Section 4: Liberate Enemy Vassal Kingdoms
            var enemyVassals = GetEligibleEnemyVassals(state, war, myKingdom.id, enemyLeaderId);
            _peaceLiberatedVassals.RemoveWhere(vid => !enemyVassals.Exists(v => v.id == vid));
            if (enemyVassals.Count > 0)
            {
                AddSectionHeader(_peaceBuilderContent, "4. Liberate Enemy Vassal Kingdoms");
                for (int i = 0; i < enemyVassals.Count; i++)
                {
                    KingdomState vk = enemyVassals[i];
                    int vid = vk.id;
                    KingdomState suz = state.GetKingdom(vk.suzerainKingdomId);
                    bool selected = _peaceLiberatedVassals.Contains(vid);
                    string mark = selected ? "<color=#66DD77>[X]</color>" : "<color=#888888>[ ]</color>";
                    string lbl = $"{mark} Liberate <b>{vk.name}</b> from {(suz != null ? suz.name : "Suzerain")} — <color=#E8C257>25 WS</color>";

                    StyledButton vBtn = BloodlinesUIHelper.CreateButton(_peaceBuilderContent, $"LibV_{vid}", lbl, 13, _bodyFont, b2, _white, selected,
                        Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                        () =>
                        {
                            if (!_peaceLiberatedVassals.Add(vid))
                                _peaceLiberatedVassals.Remove(vid);
                            RefreshNow();
                        });
                    vBtn.label.alignment = TextAnchor.MiddleLeft;
                    SetRowHeight(vBtn.button.gameObject, 42f);
                }
            }

            // Section 5: Truce Duration (12 / 24 / 36 months)
            AddSectionHeader(_peaceBuilderContent, "5. Truce Duration");
            RectTransform truceRow = CreateCardRow(_peaceBuilderContent, "TruceRow", 46f, false);
            int[] truceOpts = { 12, 24, 36 };
            for (int i = 0; i < truceOpts.Length; i++)
            {
                int months = truceOpts[i];
                float x0 = 0.015f + i * 0.326f;
                BloodlinesUIHelper.CreateButton(truceRow, $"Truce_{months}", $"{months} Months", 13, _bodyFont, b1, _white,
                    _peaceTruceMonths == months,
                    new Vector2(x0, 0.12f), new Vector2(x0 + 0.314f, 0.88f), Vector2.zero, Vector2.zero,
                    () =>
                    {
                        _peaceTruceMonths = months;
                        RefreshNow();
                    });
            }

            // Live Peace Acceptance Evaluation
            PeaceTreatyDraft draft = BuildCurrentPeaceDraft(war, myKingdom.id, enemyLeaderId);
            bool accepted = DiplomacyTradeSystem.EvaluatePeaceAcceptance(state, world, draft, out float treatyCost, out float acceptanceScore);

            string verdict = accepted
                ? "<color=#66DD77>LIKELY TO ACCEPT</color>"
                : "<color=#EE4444>UNLIKELY TO ACCEPT</color>";

            _peaceEvalText.text =
                $"Total Treaty Cost: <color=#E8C257>{treatyCost:0.#} WS</color>   |   Your Warscore: {myWarscore:+0.#;-0.#;0}%   |   Balance: {acceptanceScore:+0.#;-0.#;0.#}\n" +
                $"Enemy Response Verdict: {verdict}";

            if (player.isRuler)
            {
                _peaceSubmitBtn.label.text = accepted ? "Sign Peace Treaty" : "Enemy Refuses Terms";
                _peaceSubmitBtn.button.interactable = true; // Allow click so refusal explanation displays cleanly in status
            }
            else
            {
                float costInf = PoliticsSystem.GetMotionProposalCost(MotionType.ProposePeace);
                _peaceSubmitBtn.label.text = $"Propose Peace in Council ({costInf:0} Inf)";
                _peaceSubmitBtn.button.interactable = player.influence >= costInf;
            }
        }

        private void OnSubmitPeaceTreatyClicked()
        {
            if (_manager == null || _manager.State == null || _manager.World == null || _manager.Sim == null)
                return;

            CampaignState state = _manager.State;
            CongiaWorldBlueprint world = _manager.World;
            LordState player = state.GetPlayerLord();
            if (player == null) return;
            KingdomState myKingdom = state.GetKingdom(player.kingdomId);
            if (myKingdom == null) return;

            WarState war = FindActiveWarById(state, _selectedWarId);
            if (war == null || !war.InvolvesKingdom(myKingdom.id))
            {
                SetStatus("Selected war is no longer active.");
                RefreshNow();
                return;
            }

            int enemyLeaderId = GetPrimaryEnemyKingdomId(war, myKingdom.id);
            PeaceTreatyDraft draft = BuildCurrentPeaceDraft(war, myKingdom.id, enemyLeaderId);
            bool accepted = DiplomacyTradeSystem.EvaluatePeaceAcceptance(state, world, draft, out float cost, out float score);

            if (player.isRuler)
            {
                if (!accepted)
                {
                    SetStatus($"Enemy refuses these terms (Treaty Cost {cost:0.#} WS exceeds leverage by {-score:0.#}). Trim demands or win more warscore!");
                    RefreshNow();
                    return;
                }

                if (_manager.Sim.ExecutePeaceTreaty(draft, out List<int> annexed, out string reason))
                {
                    ResetPeaceDraftSelections();
                    _selectedWarId = -1;
                    string extra = (annexed != null && annexed.Count > 0)
                        ? $" Check Politics Council for distribution of {annexed.Count} annexed fief(s)!"
                        : "";
                    _manager.NotifyStateChanged(reason + extra);
                    SetStatus(reason + extra);
                    RefreshNow();
                }
                else
                {
                    SetStatus(reason);
                    RefreshNow();
                }
            }
            else
            {
                KingdomState enemyK = state.GetKingdom(enemyLeaderId);
                string summary = $"Propose Peace in {war.name} with {(enemyK != null ? enemyK.name : "enemy")} ({draft.cededFiefIds.Count} fief(s), {Math.Round(draft.reparationsPct * 100f)}% rep)";
                var motion = new PoliticalMotion
                {
                    kingdomId = myKingdom.id,
                    proposerLordId = player.id,
                    motionType = MotionType.ProposePeace,
                    targetKingdomId = enemyLeaderId,
                    peaceDraft = draft,
                    summary = summary
                };
                if (PoliticsSystem.ProposeMotion(state, world, motion, out string reason))
                {
                    _manager.NotifyStateChanged(reason);
                    SetStatus(reason + " Vote on it in Politics & Council!");
                }
                else
                {
                    SetStatus(reason);
                }
                RefreshNow();
            }
        }

        private PeaceTreatyDraft BuildCurrentPeaceDraft(WarState war, int proposerKingdomId, int targetKingdomId)
        {
            return new PeaceTreatyDraft
            {
                warId = war.warId,
                proposerKingdomId = proposerKingdomId,
                targetKingdomId = targetKingdomId,
                cededFiefIds = new List<int>(_peaceSelectedFiefs),
                reparationsPct = _peaceReparationsPct,
                reparationsMonths = _peaceReparationsPct > 0.001f ? DiplomacyTradeSystem.DefaultReparationsMonths : 0,
                forceTariffConcession = _peaceForceTariff,
                liberatedVassalKingdomIds = new List<int>(_peaceLiberatedVassals),
                truceMonths = _peaceTruceMonths
            };
        }

        private void SelectWar(int warId)
        {
            if (_selectedWarId != warId)
            {
                _selectedWarId = warId;
                ResetPeaceDraftSelections();
            }
        }

        private void ResetPeaceDraftSelections()
        {
            _peaceSelectedFiefs.Clear();
            _peaceReparationsPct = 0f;
            _peaceForceTariff = false;
            _peaceLiberatedVassals.Clear();
            _peaceTruceMonths = 24;
        }

        private void TryAutoSelectWarWithKingdom(int otherKingdomId)
        {
            if (_manager == null || _manager.State == null) return;
            LordState player = _manager.State.GetPlayerLord();
            if (player == null) return;
            WarState w = DiplomacyTradeSystem.FindActiveWarBetween(_manager.State, player.kingdomId, otherKingdomId);
            if (w != null) SelectWar(w.warId);
        }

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
