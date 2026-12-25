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
    public partial class DiplomacyTradeUI : MonoBehaviour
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
        private StyledButton _recruitDealBtn;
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
        private int _peaceDemandedHostageCharId = -1;
        private bool _peaceExchangePrisoners;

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

            _recruitDealBtn = BloodlinesUIHelper.CreateButton(right, "RecruitDealBtn", "Sign Recruitment Deal", 13, _bodyFont, b1, _white, false,
                new Vector2(0.03f, 0f), new Vector2(0.57f, 0f), new Vector2(0f, 16f), new Vector2(0f, 64f),
                OnRecruitmentDealClicked);

            _focusMapBtn = BloodlinesUIHelper.CreateButton(right, "FocusMapBtn", "Focus Capital", 13, _bodyFont, b1, _white, false,
                new Vector2(0.59f, 0f), new Vector2(0.97f, 0f), new Vector2(0f, 16f), new Vector2(0f, 64f),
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

    }
}
