using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace WarGame.Campaign
{
    /// <summary>
    /// Bloodlines-styled Politics & Council modal (3 tabs):
    /// Tab 0: Realm & Political System + Propose Council Motion composer
    /// Tab 1: Active Motions, Fief Grants (Feudal/Imperial/Republic tailored) & Nomadic Clan Challenges
    /// Tab 2: Peer Lords Roster (Lobby), Factions & Sovereignty (Declare Independence / Claim Throne)
    /// </summary>
    public partial class PoliticsCouncilUI : MonoBehaviour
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

        // Tab 0: Realm Overview + Motion Proposal Composer
        private Image _realmCrestImg;
        private Text _realmTitleText;
        private Text _realmSystemTitleText;
        private Text _realmSystemRulesText;
        private Text _realmStatsText;
        private Text _playerStandingText;

        private readonly StyledButton[] _motionTypeBtns = new StyledButton[6];
        private static readonly MotionType[] ProposableTypes =
        {
            MotionType.PoliticalLawReform,
            MotionType.TaxLawChange,
            MotionType.DeclareWar,
            MotionType.TradePact,
            MotionType.RecruitmentPact,
            MotionType.Embargo
        };
        private static readonly string[] ProposableLabels =
        {
            "Gov. Reform",
            "Tax Law",
            "Declare War",
            "Trade Pact",
            "Recruit Deal",
            "Embargo"
        };

        private MotionType _composeType = MotionType.PoliticalLawReform;
        private PoliticalSystemType _composeSystem = PoliticalSystemType.MerchantRepublic;
        private float _composeTaxRate = 0.10f;
        private int _composeTargetKingdomId = -1;

        private RectTransform _composeTargetContent;
        private Text _composePreviewText;
        private StyledButton _proposeSubmitBtn;

        // Tab 1: Active Motions, Grants & Clan Challenges
        private RectTransform _motionsContent;
        private readonly Dictionary<int, float> _republicBidInfBonus = new Dictionary<int, float>();

        // Tab 2: Lords, Factions & Sovereignty
        private RectTransform _lordsContent;
        private Text _myFactionText;
        private StyledButton _leaveFactionBtn;
        private RectTransform _factionsListContent;
        private Text _sovereigntyHeaderText;
        private Text _throneSupportText;
        private Image _throneSupportFill;
        private StyledButton _claimThroneBtn;
        private InputField _independenceNameInput;
        private StyledButton _declareIndBtn;
        private Text _sovereigntyNoteText;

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

        public void Open(int tabIndex = 0)
        {
            if (_rootObj == null) return;
            _activeTab = Mathf.Clamp(tabIndex, 0, 2);
            _rootObj.SetActive(true);
            _rootObj.transform.SetAsLastSibling();
            SetStatus(string.Empty);
            EnsureValidComposeTargets();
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
            KingdomState kingdom = state.GetKingdom(player.kingdomId);
            if (kingdom == null) return;

            UpdateHeaderAndTabs(state, player, kingdom);

            for (int i = 0; i < _tabPages.Length; i++)
            {
                if (_tabPages[i] != null)
                    _tabPages[i].SetActive(i == _activeTab);
            }

            if (_activeTab == 0)
                RefreshTab0RealmAndComposer(state, world, player, kingdom);
            else if (_activeTab == 1)
                RefreshTab1MotionsAndChallenges(state, world, player, kingdom);
            else
                RefreshTab2LordsFactionsSovereignty(state, world, player, kingdom);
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
            _rootObj = new GameObject("PoliticsCouncilModal");
            _rootObj.transform.SetParent(canvasRoot, false);
            RectTransform full = _rootObj.AddComponent<RectTransform>();
            full.anchorMin = Vector2.zero;
            full.anchorMax = Vector2.one;
            full.offsetMin = Vector2.zero;
            full.offsetMax = Vector2.zero;

            Image dim = _rootObj.AddComponent<Image>();
            dim.sprite = _white;
            dim.color = new Color(0.03f, 0.02f, 0.02f, 0.80f);

            RectTransform card = BloodlinesUIHelper.CreatePanel(_rootObj.transform, "PoliticsCard", _theme, _white,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(-680f, -410f), new Vector2(680f, 410f), useMainMenuFrame: true, redOutline: true);

            // Title & Close
            BloodlinesUIHelper.CreateText(card, "Title", "Realm Politics & High Council", 34, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.RedHover,
                new Vector2(0f, 1f), new Vector2(0.60f, 1f), new Vector2(24f, -58f), new Vector2(0f, -10f),
                _displayFont, FontStyle.Normal);

            _headerSubtitle = BloodlinesUIHelper.CreateText(card, "HeaderSub", "", 15, TextAnchor.MiddleRight,
                BloodlinesUIHelper.GoldAccent,
                new Vector2(0.45f, 1f), new Vector2(1f, 1f), new Vector2(0f, -56f), new Vector2(-66f, -14f),
                _bodyFont, FontStyle.Bold);

            BloodlinesUIHelper.CreateCloseButton(card, _theme, _white, Close);

            // Tab Bar
            BloodlinesButtonSprites b2 = _theme != null ? _theme.button2 : default;
            string[] tabTitles =
            {
                "Realm & Political System",
                "Motions, Grants & Challenges",
                "Lords, Factions & Sovereignty"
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

            // Tab Content Host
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

            // Footer Status Strip
            RectTransform footer = BloodlinesUIHelper.CreatePanel(card, "FooterStrip", _theme, _white,
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(18f, 10f), new Vector2(-18f, 40f), false);
            _statusText = BloodlinesUIHelper.CreateText(footer, "StatusText", "", 14, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.GoldAccent,
                Vector2.zero, Vector2.one, new Vector2(12f, 0f), new Vector2(-12f, 0f), _bodyFont, FontStyle.Bold);

            _rootObj.SetActive(false);
        }

        private GameObject BuildTab0(Transform parent)
        {
            GameObject page = CreateStretchContainer(parent, "Tab0_Realm");

            // Left Column: Realm & Standing
            RectTransform left = BloodlinesUIHelper.CreatePanel(page.transform, "RealmLeft", _theme, _white,
                new Vector2(0f, 0f), new Vector2(0.515f, 1f), Vector2.zero, new Vector2(-6f, 0f), false);

            BloodlinesUIHelper.CreateNoticeHeader(left, "RealmHdr", "Kingdom & Governance Law", _theme, _white, _displayFont,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, -44f), new Vector2(-10f, -8f), 21);

            // Kingdom Crest + Name
            GameObject crestGo = new GameObject("Crest");
            crestGo.transform.SetParent(left, false);
            RectTransform crestRt = crestGo.AddComponent<RectTransform>();
            crestRt.anchorMin = new Vector2(0f, 1f);
            crestRt.anchorMax = new Vector2(0f, 1f);
            crestRt.offsetMin = new Vector2(16f, -92f);
            crestRt.offsetMax = new Vector2(54f, -54f);
            _realmCrestImg = crestGo.AddComponent<Image>();
            _realmCrestImg.sprite = _white;

            _realmTitleText = BloodlinesUIHelper.CreateText(left, "RealmTitle", "", 22, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(66f, -96f), new Vector2(-16f, -50f),
                _displayFont, FontStyle.Normal);

            // Political System Callout Box
            RectTransform sysBox = BloodlinesUIHelper.CreatePanel(left, "SysBox", _theme, _white,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(14f, -248f), new Vector2(-14f, -102f), false, redOutline: true);

            _realmSystemTitleText = BloodlinesUIHelper.CreateText(sysBox, "SysTitle", "", 18, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.RedHover,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(14f, -34f), new Vector2(-14f, -6f),
                _bodyFont, FontStyle.Bold);

            _realmSystemRulesText = BloodlinesUIHelper.CreateText(sysBox, "SysRules", "", 14, TextAnchor.UpperLeft,
                BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(14f, 10f), new Vector2(-14f, -38f),
                _bodyFont, FontStyle.Normal);

            // Realm Metrics Box
            RectTransform realmBox = BloodlinesUIHelper.CreatePanel(left, "RealmMetrics", _theme, _white,
                new Vector2(0f, 0.34f), new Vector2(1f, 1f), new Vector2(14f, 6f), new Vector2(-14f, -258f), false);

            _realmStatsText = BloodlinesUIHelper.CreateText(realmBox, "RealmStats", "", 14, TextAnchor.UpperLeft,
                BloodlinesUIHelper.MainWhite,
                Vector2.zero, Vector2.one, new Vector2(14f, 10f), new Vector2(-14f, -10f), _bodyFont, FontStyle.Normal);

            // Player Standing Box
            RectTransform standingBox = BloodlinesUIHelper.CreatePanel(left, "PlayerStanding", _theme, _white,
                new Vector2(0f, 0f), new Vector2(1f, 0.34f), new Vector2(14f, 12f), new Vector2(-14f, -4f), false);

            BloodlinesUIHelper.CreateText(standingBox, "StandingHdr", "Your Political Standing", 16, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(14f, -30f), new Vector2(-14f, -4f),
                _bodyFont, FontStyle.Bold);

            _playerStandingText = BloodlinesUIHelper.CreateText(standingBox, "StandingBody", "", 14, TextAnchor.UpperLeft,
                BloodlinesUIHelper.MainWhite,
                Vector2.zero, Vector2.one, new Vector2(14f, 8f), new Vector2(-14f, -32f), _bodyFont, FontStyle.Normal);

            // Right Column: Propose Council Motion Composer
            RectTransform right = BloodlinesUIHelper.CreatePanel(page.transform, "ComposerRight", _theme, _white,
                new Vector2(0.515f, 0f), new Vector2(1f, 1f), new Vector2(6f, 0f), Vector2.zero, false);

            BloodlinesUIHelper.CreateNoticeHeader(right, "CompHdr", "Propose Council Motion", _theme, _white, _displayFont,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, -44f), new Vector2(-10f, -8f), 21);

            BloodlinesUIHelper.CreateText(right, "Step1Lbl", "1. Select Motion Type", 15, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(14f, -76f), new Vector2(-14f, -50f),
                _bodyFont, FontStyle.Bold);

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;
            for (int i = 0; i < ProposableTypes.Length; i++)
            {
                int idx = i;
                float x0 = 0.018f + i * 0.162f;
                float x1 = x0 + 0.155f;
                _motionTypeBtns[i] = BloodlinesUIHelper.CreateButton(right, $"MotionType_{i}", ProposableLabels[i], 11, _bodyFont, b1, _white, i == 0,
                    new Vector2(x0, 1f), new Vector2(x1, 1f), new Vector2(0f, -120f), new Vector2(0f, -80f),
                    () =>
                    {
                        _composeType = ProposableTypes[idx];
                        EnsureValidComposeTargets();
                        RefreshNow();
                    });
            }

            BloodlinesUIHelper.CreateText(right, "Step2Lbl", "2. Select Policy / Target Realm", 15, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(14f, -152f), new Vector2(-14f, -126f),
                _bodyFont, FontStyle.Bold);

            RectTransform targetBox = BloodlinesUIHelper.CreatePanel(right, "TargetBox", _theme, _white,
                new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(14f, 146f), new Vector2(-14f, -156f), false);

            BloodlinesUIHelper.CreateScrollView(targetBox, "TargetScroll", 6f,
                Vector2.zero, Vector2.one, new Vector2(8f, 8f), new Vector2(-8f, -8f), out _composeTargetContent);

            // Preview + Submit Footer
            RectTransform previewBox = BloodlinesUIHelper.CreatePanel(right, "PreviewBox", _theme, _white,
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(14f, 66f), new Vector2(-14f, 138f), false);

            _composePreviewText = BloodlinesUIHelper.CreateText(previewBox, "PreviewTxt", "", 14, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.MainWhite,
                Vector2.zero, Vector2.one, new Vector2(12f, 4f), new Vector2(-12f, -4f), _bodyFont, FontStyle.Normal);

            _proposeSubmitBtn = BloodlinesUIHelper.CreateButton(right, "ProposeSubmitBtn", "Propose to Council", 22, _displayFont, b3, _white, true,
                new Vector2(0.14f, 0f), new Vector2(0.86f, 0f), new Vector2(0f, 12f), new Vector2(0f, 58f),
                OnProposeMotionClicked);

            return page;
        }

        private GameObject BuildTab1(Transform parent)
        {
            GameObject page = CreateStretchContainer(parent, "Tab1_Motions");

            RectTransform panel = BloodlinesUIHelper.CreatePanel(page.transform, "MotionsPanel", _theme, _white,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, false);

            BloodlinesUIHelper.CreateNoticeHeader(panel, "MotionsHdr", "Active Council Motions, Fief Grants & Clan Challenges",
                _theme, _white, _displayFont,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, -44f), new Vector2(-10f, -8f), 21);

            BloodlinesUIHelper.CreateScrollView(panel, "MotionsScroll", 10f,
                Vector2.zero, Vector2.one, new Vector2(12f, 12f), new Vector2(-12f, -52f), out _motionsContent);

            return page;
        }

        private GameObject BuildTab2(Transform parent)
        {
            GameObject page = CreateStretchContainer(parent, "Tab2_Lords");

            // Left: Peer Lord Roster
            RectTransform left = BloodlinesUIHelper.CreatePanel(page.transform, "LordsCol", _theme, _white,
                new Vector2(0f, 0f), new Vector2(0.575f, 1f), Vector2.zero, new Vector2(-6f, 0f), false);

            BloodlinesUIHelper.CreateNoticeHeader(left, "LordsHdr", "Peer Lords of the Realm", _theme, _white, _displayFont,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, -44f), new Vector2(-10f, -8f), 21);

            BloodlinesUIHelper.CreateScrollView(left, "LordsScroll", 8f,
                Vector2.zero, Vector2.one, new Vector2(12f, 12f), new Vector2(-12f, -52f), out _lordsContent);

            // Right Top: Factions
            RectTransform facBox = BloodlinesUIHelper.CreatePanel(page.transform, "FactionsBox", _theme, _white,
                new Vector2(0.575f, 0.45f), new Vector2(1f, 1f), new Vector2(6f, 4f), Vector2.zero, false);

            BloodlinesUIHelper.CreateNoticeHeader(facBox, "FacHdr", "Political Factions", _theme, _white, _displayFont,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, -42f), new Vector2(-10f, -8f), 20);

            _myFactionText = BloodlinesUIHelper.CreateText(facBox, "MyFacTxt", "", 14, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 1f), new Vector2(0.72f, 1f), new Vector2(14f, -80f), new Vector2(0f, -46f),
                _bodyFont, FontStyle.Bold);

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;

            _leaveFactionBtn = BloodlinesUIHelper.CreateButton(facBox, "LeaveFacBtn", "Leave Faction", 13, _bodyFont, b1, _white, false,
                new Vector2(0.73f, 1f), new Vector2(0.97f, 1f), new Vector2(0f, -78f), new Vector2(0f, -48f),
                OnLeaveFactionClicked);

            BloodlinesUIHelper.CreateScrollView(facBox, "FacScroll", 6f,
                Vector2.zero, Vector2.one, new Vector2(12f, 10f), new Vector2(-12f, -86f), out _factionsListContent);

            // Right Bottom: Sovereignty & Throne
            RectTransform sovBox = BloodlinesUIHelper.CreatePanel(page.transform, "SovereigntyBox", _theme, _white,
                new Vector2(0.575f, 0f), new Vector2(1f, 0.45f), new Vector2(6f, 0f), new Vector2(0f, -4f), false, redOutline: true);

            BloodlinesUIHelper.CreateNoticeHeader(sovBox, "SovHdr", "Sovereignty & Crown Ambitions", _theme, _white, _displayFont,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, -42f), new Vector2(-10f, -8f), 20);

            _sovereigntyHeaderText = BloodlinesUIHelper.CreateText(sovBox, "SovSub", "", 14, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(14f, -72f), new Vector2(-14f, -46f),
                _bodyFont, FontStyle.Bold);

            _throneSupportText = BloodlinesUIHelper.CreateText(sovBox, "ThroneSupTxt", "", 13, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(14f, -96f), new Vector2(-14f, -74f),
                _bodyFont, FontStyle.Normal);

            _throneSupportFill = BloodlinesUIHelper.CreateProgressBar(sovBox, "ThroneSupBar", _theme, _white,
                new Vector2(0f, 1f), new Vector2(0.56f, 1f), new Vector2(14f, -120f), new Vector2(-6f, -100f),
                isSegmented: true, fillTint: BloodlinesUIHelper.GoldAccent);

            _claimThroneBtn = BloodlinesUIHelper.CreateButton(sovBox, "ClaimThroneBtn", "Claim Throne", 15, _bodyFont, b1, _white, true,
                new Vector2(0.57f, 1f), new Vector2(0.97f, 1f), new Vector2(0f, -128f), new Vector2(0f, -92f),
                OnClaimThroneClicked);

            BloodlinesUIHelper.CreateText(sovBox, "IndLbl", "Secede & Found New Realm:", 13, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.MutedGrey,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(14f, -158f), new Vector2(-14f, -134f),
                _bodyFont, FontStyle.Bold);

            _independenceNameInput = BloodlinesUIHelper.CreateInputField(sovBox, "IndNameInput", _theme, _white, _bodyFont,
                "New Kingdom Name (optional)...", 14,
                new Vector2(0f, 1f), new Vector2(0.56f, 1f), new Vector2(14f, -198f), new Vector2(-6f, -162f));

            _declareIndBtn = BloodlinesUIHelper.CreateButton(sovBox, "DeclareIndBtn", "Declare Independence", 15, _bodyFont, b3, _white, true,
                new Vector2(0.57f, 1f), new Vector2(0.97f, 1f), new Vector2(0f, -200f), new Vector2(0f, -160f),
                OnDeclareIndependenceClicked);

            _sovereigntyNoteText = BloodlinesUIHelper.CreateText(sovBox, "SovNote", "", 12, TextAnchor.UpperLeft,
                BloodlinesUIHelper.MutedGrey,
                new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(14f, 8f), new Vector2(-14f, -206f),
                _bodyFont, FontStyle.Italic);

            return page;
        }

    }
}
