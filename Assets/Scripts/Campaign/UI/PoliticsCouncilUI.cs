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
    public class PoliticsCouncilUI : MonoBehaviour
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

        private readonly StyledButton[] _motionTypeBtns = new StyledButton[5];
        private static readonly MotionType[] ProposableTypes =
        {
            MotionType.PoliticalLawReform,
            MotionType.TaxLawChange,
            MotionType.DeclareWar,
            MotionType.TradePact,
            MotionType.Embargo
        };
        private static readonly string[] ProposableLabels =
        {
            "Gov. Reform",
            "Tax Law",
            "Declare War",
            "Trade Pact",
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
                float x0 = 0.022f + i * 0.193f;
                float x1 = x0 + 0.184f;
                _motionTypeBtns[i] = BloodlinesUIHelper.CreateButton(right, $"MotionType_{i}", ProposableLabels[i], 13, _bodyFont, b1, _white, i == 0,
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

        // =====================================================================
        // REFRESH: HEADER & TABS
        // =====================================================================

        private void UpdateHeaderAndTabs(CampaignState state, LordState player, KingdomState kingdom)
        {
            string sysLabel = CampaignEnumHelpers.GetPoliticalSystemLabel(kingdom.politicalSystem);
            _headerSubtitle.text = $"{kingdom.name} ({sysLabel})  |  Treasury: {player.gold:0}u  |  Inf: {player.influence:0.#}  |  Renown: {player.renown:0.#}";

            int pendingCount = CountPendingMotionsAndChallenges(state, player, kingdom.id);
            _tabButtons[0].label.text = "Realm & Political System";
            _tabButtons[1].label.text = pendingCount > 0
                ? $"Motions, Grants & Challenges ({pendingCount})"
                : "Motions, Grants & Challenges";
            _tabButtons[2].label.text = "Lords, Factions & Sovereignty";

            for (int i = 0; i < _tabButtons.Length; i++)
                BloodlinesUIHelper.SetButtonActiveStyle(_tabButtons[i], _white, i == _activeTab);
        }

        private static int CountPendingMotionsAndChallenges(CampaignState state, LordState player, int kingdomId)
        {
            int count = 0;
            if (state.motions != null)
            {
                for (int i = 0; i < state.motions.Count; i++)
                {
                    PoliticalMotion m = state.motions[i];
                    if (m != null && !m.resolved && m.kingdomId == kingdomId)
                        count++;
                }
            }
            if (state.clanChallenges != null && player != null)
            {
                for (int i = 0; i < state.clanChallenges.Count; i++)
                {
                    ClanChallengeEvent ev = state.clanChallenges[i];
                    if (ev != null && !ev.resolved && (ev.targetLordId == player.id || ev.challengerLordId == player.id))
                        count++;
                }
            }
            return count;
        }

        // =====================================================================
        // REFRESH: TAB 0 — REALM & MOTION COMPOSER
        // =====================================================================

        private void RefreshTab0RealmAndComposer(CampaignState state, CongiaWorldBlueprint world, LordState player, KingdomState kingdom)
        {
            _realmCrestImg.color = ParseHexColor(kingdom.colorHex, BloodlinesUIHelper.MainRed);
            _realmTitleText.text = string.IsNullOrEmpty(kingdom.fullName) ? kingdom.name : kingdom.fullName;

            string sysName = CampaignEnumHelpers.GetPoliticalSystemLabel(kingdom.politicalSystem);
            _realmSystemTitleText.text = $"Active Government: {sysName}";
            _realmSystemRulesText.text = GetDetailedPoliticalSystemRules(kingdom.politicalSystem);

            LordState ruler = state.GetLord(kingdom.rulerLordId);
            string rulerStr = ruler != null
                ? ruler.FullTitle(kingdom.politicalSystem) + (ruler.isPlayer ? " (YOU)" : $" (Rel: {ruler.GetRelation(player.id):+0;-0;0})")
                : "Vacant";

            int fiefCount = state.GetFiefsOwnedByKingdom(kingdom.id).Count;
            int lordCount = state.GetLordsInKingdom(kingdom.id).Count;

            string suzerainStr = "Independent";
            if (kingdom.suzerainKingdomId > 0)
            {
                KingdomState suz = state.GetKingdom(kingdom.suzerainKingdomId);
                suzerainStr = suz != null ? $"Vassal of {suz.name}" : $"Vassal (#{kingdom.suzerainKingdomId})";
            }

            var vassalNames = new List<string>();
            if (state.kingdoms != null)
            {
                for (int i = 0; i < state.kingdoms.Count; i++)
                {
                    KingdomState k = state.kingdoms[i];
                    if (k != null && k.suzerainKingdomId == kingdom.id)
                        vassalNames.Add(k.name);
                }
            }
            string vassalStr = vassalNames.Count > 0 ? string.Join(", ", vassalNames) : "None";

            string electionNote = string.Empty;
            if (kingdom.politicalSystem == PoliticalSystemType.MerchantRepublic)
            {
                int daysToElec = Math.Max(0, kingdom.nextElectionDay - state.totalDays);
                electionNote = $"\n<b>Next Doge Election:</b> in {daysToElec} days";
            }

            _realmStatsText.text =
                $"<b>Sovereign / Head of State:</b> {rulerStr}\n" +
                $"<b>Vassal Tax Rate:</b> {Math.Round(kingdom.vassalTaxRate * 100f)}%   |   <b>Crown Treasury:</b> {kingdom.treasury:0} uncia\n" +
                $"<b>Realm Size:</b> {fiefCount} Fiefs   |   <b>Noble Houses:</b> {lordCount}   |   <b>War Exhaustion:</b> {kingdom.warExhaustion:0.#}%\n" +
                $"<b>Suzerainty:</b> {suzerainStr}\n" +
                $"<b>Vassal Realms:</b> {vassalStr}{electionNote}";

            int ownedFiefs = state.GetFiefsOwnedByLord(player.id).Count;
            int squadCap = BuildingDatabase.GetRankSquadCap(player.rank);
            int curSquads = player.army != null && player.army.squads != null ? player.army.squads.Count : 0;
            string rankTitle = CampaignEnumHelpers.GetRankTitle(player.rank, kingdom.politicalSystem);

            string domainLine = string.Empty;
            if (kingdom.politicalSystem == PoliticalSystemType.NomadicClanMeritocracy)
            {
                int domLimit = PoliticsSystem.GetClanDomainLimit(player);
                string col = ownedFiefs > domLimit ? "#EE4444" : "#E8C257";
                domainLine = $"\n<b>Clan Domain Limit:</b> <color={col}>{ownedFiefs} / {domLimit}</color> (2 + Renown/35; exceeding triggers Clan Challenges!)";
            }
            else if (kingdom.politicalSystem == PoliticalSystemType.ImperialBureaucracy)
            {
                domainLine = $"\n<b>Imperial Merit:</b> <color=#E8C257>{player.imperialMerit:0.#}</color> (grows monthly via fiefs & Courthouses)";
            }

            _playerStandingText.text =
                $"<b>Title & Rank:</b> {rankTitle} {player.name} of {player.houseName}   |   <b>Fiefs Held:</b> {ownedFiefs}\n" +
                $"<b>Warhost Capacity:</b> {curSquads} / {squadCap} Squads   |   <b>Personal Gold:</b> <color=#E8C257>{player.gold:0} uncia</color>\n" +
                $"<b>Influence:</b> {player.influence:0.#}   |   <b>Renown:</b> {player.renown:0.#}   |   <b>Imperial Merit:</b> {player.imperialMerit:0.#}{domainLine}";

            // Refresh Composer Buttons & Target Picker
            for (int i = 0; i < _motionTypeBtns.Length; i++)
                BloodlinesUIHelper.SetButtonActiveStyle(_motionTypeBtns[i], _white, ProposableTypes[i] == _composeType);

            RefreshComposerTargets(state, player, kingdom);
        }

        private void RefreshComposerTargets(CampaignState state, LordState player, KingdomState kingdom)
        {
            ClearChildren(_composeTargetContent);
            BloodlinesButtonSprites b2 = _theme != null ? _theme.button2 : default;

            if (_composeType == MotionType.PoliticalLawReform)
            {
                PoliticalSystemType[] allSystems =
                {
                    PoliticalSystemType.FeudalMonarchy,
                    PoliticalSystemType.ImperialBureaucracy,
                    PoliticalSystemType.MerchantRepublic,
                    PoliticalSystemType.NomadicClanMeritocracy
                };
                for (int i = 0; i < allSystems.Length; i++)
                {
                    PoliticalSystemType sys = allSystems[i];
                    bool isCurrent = sys == kingdom.politicalSystem;
                    bool selected = !isCurrent && sys == _composeSystem;
                    string tag = isCurrent ? " <color=#999999>(Current)</color>" : string.Empty;
                    string label = $"<b>{CampaignEnumHelpers.GetPoliticalSystemLabel(sys)}</b>{tag}\n<size=12><color=#C0C0C0>{CampaignEnumHelpers.GetPoliticalSystemSummary(sys)}</color></size>";

                    StyledButton btn = BloodlinesUIHelper.CreateButton(_composeTargetContent, $"SysOpt_{i}", label, 14, _bodyFont, b2, _white, selected,
                        Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                        () =>
                        {
                            _composeSystem = sys;
                            RefreshNow();
                        });
                    btn.button.interactable = !isCurrent;
                    SetRowHeight(btn.button.gameObject, 66f);
                }
            }
            else if (_composeType == MotionType.TaxLawChange)
            {
                float[] rates = { 0f, 0.05f, 0.10f, 0.15f, 0.20f, 0.25f, 0.35f };
                string[] notes =
                {
                    "0% — Tax-Free Nobility (Lords rejoice; Crown receives no tithe)",
                    "5% — Light Vassal Tithe (High noble support)",
                    "10% — Moderate Vassal Tithe",
                    "15% — Standard Feudal Tithe",
                    "20% — Heavy Crown Levy (Vassals resist; Sovereign favors)",
                    "25% — Severe Crown Levy",
                    "35% — Maximum War Tithe (Strong vassal opposition)"
                };
                for (int i = 0; i < rates.Length; i++)
                {
                    float r = rates[i];
                    bool isCurrent = Mathf.Abs(r - kingdom.vassalTaxRate) < 0.005f;
                    bool selected = Mathf.Abs(r - _composeTaxRate) < 0.005f;
                    string curTag = isCurrent ? " <color=#E8C257>(Current)</color>" : string.Empty;
                    StyledButton btn = BloodlinesUIHelper.CreateButton(_composeTargetContent, $"TaxOpt_{i}", notes[i] + curTag, 14, _bodyFont, b2, _white, selected,
                        Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                        () =>
                        {
                            _composeTaxRate = r;
                            RefreshNow();
                        });
                    SetRowHeight(btn.button.gameObject, 42f);
                }
            }
            else
            {
                // Foreign kingdom picker for DeclareWar, TradePact, Embargo
                if (state.kingdoms != null)
                {
                    for (int i = 0; i < state.kingdoms.Count; i++)
                    {
                        KingdomState k = state.kingdoms[i];
                        if (k == null || k.id == kingdom.id) continue;

                        int kid = k.id;
                        DiplomaticStance stance = DiplomacyTradeSystem.GetRelation(state, kingdom.id, kid);
                        bool atWar = DiplomacyTradeSystem.AreAtWar(state, kingdom.id, kid);
                        bool truce = DiplomacyTradeSystem.HasActiveTruce(state, kingdom.id, kid);
                        float tariff = DiplomacyTradeSystem.GetEffectiveTariff(state, kingdom.id, kid, out bool embargoed);
                        int kFiefs = state.GetFiefsOwnedByKingdom(kid).Count;

                        string statusTag = atWar ? "<color=#EE4444>AT WAR</color>"
                            : (truce ? "<color=#E8C257>TRUCE</color>"
                            : (embargoed ? "<color=#E88844>EMBARGO</color>"
                            : $"{stance}, Tariff {Math.Round(tariff * 100f)}%"));

                        bool selected = _composeTargetKingdomId == kid;
                        string lbl = $"<b>{k.name}</b> ({kFiefs} fiefs) — {statusTag}";
                        StyledButton btn = BloodlinesUIHelper.CreateButton(_composeTargetContent, $"KTarget_{kid}", lbl, 14, _bodyFont, b2, _white, selected,
                            Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                            () =>
                            {
                                _composeTargetKingdomId = kid;
                                RefreshNow();
                            });
                        SetRowHeight(btn.button.gameObject, 42f);
                    }
                }
            }

            // Update Motion Preview & Cost
            float cost = PoliticsSystem.GetMotionProposalCost(_composeType);
            bool hasInf = player.influence >= cost;
            string motionDesc = BuildComposerPreviewDescription(state, kingdom);
            string infColor = hasInf ? "#E8C257" : "#EE4444";

            _composePreviewText.text =
                $"<b>Draft Motion:</b> {motionDesc}\n" +
                $"<b>Cost:</b> <color={infColor}>{cost:0} Influence</color> (Have {player.influence:0.#})  |  Council deliberates for {PoliticsSystem.DefaultCouncilMotionDays} days.";

            bool targetValid = true;
            if (_composeType == MotionType.PoliticalLawReform && _composeSystem == kingdom.politicalSystem)
                targetValid = false;
            else if ((_composeType == MotionType.DeclareWar || _composeType == MotionType.TradePact || _composeType == MotionType.Embargo) &&
                     (_composeTargetKingdomId <= 0 || state.GetKingdom(_composeTargetKingdomId) == null))
                targetValid = false;

            _proposeSubmitBtn.button.interactable = hasInf && targetValid;
            _proposeSubmitBtn.label.text = $"Propose to Council ({cost:0} Inf)";
        }

        private string BuildComposerPreviewDescription(CampaignState state, KingdomState kingdom)
        {
            KingdomState tk = state.GetKingdom(_composeTargetKingdomId);
            string tkName = tk != null ? tk.name : "(Select a Kingdom)";
            switch (_composeType)
            {
                case MotionType.PoliticalLawReform:
                    return $"Reform {kingdom.name} to {CampaignEnumHelpers.GetPoliticalSystemLabel(_composeSystem)}";
                case MotionType.TaxLawChange:
                    return $"Set Vassal Tax Law to {Math.Round(_composeTaxRate * 100f)}% (currently {Math.Round(kingdom.vassalTaxRate * 100f)}%)";
                case MotionType.DeclareWar:
                    return $"Declare War on {tkName}";
                case MotionType.TradePact:
                    return $"Sign 0% Tariff Trade Pact with {tkName}";
                case MotionType.Embargo:
                    return $"Impose Trade Embargo on {tkName}";
                default:
                    return _composeType.ToString();
            }
        }

        private void EnsureValidComposeTargets()
        {
            if (_manager == null || _manager.State == null) return;
            CampaignState state = _manager.State;
            LordState player = state.GetPlayerLord();
            if (player == null) return;
            KingdomState myK = state.GetKingdom(player.kingdomId);
            if (myK == null) return;

            if (_composeSystem == myK.politicalSystem)
            {
                PoliticalSystemType[] all =
                {
                    PoliticalSystemType.FeudalMonarchy,
                    PoliticalSystemType.ImperialBureaucracy,
                    PoliticalSystemType.MerchantRepublic,
                    PoliticalSystemType.NomadicClanMeritocracy
                };
                for (int i = 0; i < all.Length; i++)
                {
                    if (all[i] != myK.politicalSystem)
                    {
                        _composeSystem = all[i];
                        break;
                    }
                }
            }

            if (_composeTargetKingdomId <= 0 || _composeTargetKingdomId == myK.id || state.GetKingdom(_composeTargetKingdomId) == null)
            {
                _composeTargetKingdomId = -1;
                if (state.kingdoms != null)
                {
                    for (int i = 0; i < state.kingdoms.Count; i++)
                    {
                        if (state.kingdoms[i] != null && state.kingdoms[i].id != myK.id)
                        {
                            _composeTargetKingdomId = state.kingdoms[i].id;
                            break;
                        }
                    }
                }
            }
        }

        private void OnProposeMotionClicked()
        {
            if (_manager == null || _manager.State == null || _manager.World == null) return;
            CampaignState state = _manager.State;
            LordState player = state.GetPlayerLord();
            if (player == null) return;

            var draft = new PoliticalMotion
            {
                kingdomId = player.kingdomId,
                proposerLordId = player.id,
                motionType = _composeType,
                targetSystem = _composeSystem,
                newTaxRate = _composeTaxRate,
                targetKingdomId = _composeTargetKingdomId,
                daysRemaining = PoliticsSystem.DefaultCouncilMotionDays
            };

            if (PoliticsSystem.ProposeMotion(state, _manager.World, draft, out string reason))
            {
                _activeTab = 1; // Jump directly to active motions feed so player sees it live
                SetStatus(reason);
                _manager.NotifyStateChanged(reason);
            }
            else
            {
                SetStatus(reason);
                RefreshNow();
            }
        }

        // =====================================================================
        // REFRESH: TAB 1 — ACTIVE MOTIONS, FIEF GRANTS & CLAN CHALLENGES
        // =====================================================================

        private void RefreshTab1MotionsAndChallenges(CampaignState state, CongiaWorldBlueprint world, LordState player, KingdomState kingdom)
        {
            ClearChildren(_motionsContent);

            int renderedItems = 0;

            // 1. Active Clan Challenges targeting (or involving) the player
            if (state.clanChallenges != null)
            {
                for (int i = 0; i < state.clanChallenges.Count; i++)
                {
                    ClanChallengeEvent ev = state.clanChallenges[i];
                    if (ev == null || ev.resolved) continue;
                    if (ev.targetLordId != player.id && ev.challengerLordId != player.id) continue;

                    BuildClanChallengeCard(state, world, player, kingdom, ev);
                    renderedItems++;
                }
            }

            // 2. Unresolved Political Motions for player's kingdom
            if (state.motions != null)
            {
                for (int i = 0; i < state.motions.Count; i++)
                {
                    PoliticalMotion m = state.motions[i];
                    if (m == null || m.resolved || m.kingdomId != kingdom.id) continue;

                    if (m.motionType == MotionType.FiefGrant)
                        BuildFiefGrantMotionCard(state, world, player, kingdom, m);
                    else
                        BuildYesNoMotionCard(state, player, kingdom, m);

                    renderedItems++;
                }
            }

            if (renderedItems == 0)
            {
                RectTransform emptyCard = CreateCardRow(_motionsContent, "NoActiveMotions", 96f, redOutline: false);
                BloodlinesUIHelper.CreateText(emptyCard, "EmptyTxt",
                    "<b>No active motions or challenges before the Council.</b>\n" +
                    "<color=#A8A8A8>Propose a Reform, Tax Law, War, Trade Pact, or Embargo in Tab 1 — or annex enemy fiefs in a Peace Treaty to trigger Fief Distribution.</color>",
                    15, TextAnchor.MiddleCenter, BloodlinesUIHelper.MainWhite,
                    Vector2.zero, Vector2.one, new Vector2(20f, 10f), new Vector2(-20f, -10f), _bodyFont, FontStyle.Normal);
            }

            // 3. Recent Resolved Motions (up to 4) for historical clarity
            if (state.motions != null)
            {
                var resolved = new List<PoliticalMotion>();
                for (int i = state.motions.Count - 1; i >= 0 && resolved.Count < 4; i--)
                {
                    PoliticalMotion m = state.motions[i];
                    if (m != null && m.resolved && m.kingdomId == kingdom.id)
                        resolved.Add(m);
                }

                if (resolved.Count > 0)
                {
                    RectTransform hdrRow = CreateCardRow(_motionsContent, "ResolvedHdr", 36f, redOutline: false);
                    BloodlinesUIHelper.CreateText(hdrRow, "Txt", "Recent Council Resolutions", 16, TextAnchor.MiddleLeft,
                        BloodlinesUIHelper.GoldAccent,
                        Vector2.zero, Vector2.one, new Vector2(14f, 0f), new Vector2(-14f, 0f), _bodyFont, FontStyle.Bold);

                    for (int i = 0; i < resolved.Count; i++)
                    {
                        PoliticalMotion rm = resolved[i];
                        RectTransform rRow = CreateCardRow(_motionsContent, $"Resolved_{rm.motionId}", 46f, redOutline: false);
                        BloodlinesUIHelper.CreateText(rRow, "Txt",
                            $"<color=#B8B8B8>[Resolved]</color> {rm.resolutionText}", 13, TextAnchor.MiddleLeft,
                            BloodlinesUIHelper.MainWhite,
                            Vector2.zero, Vector2.one, new Vector2(14f, 2f), new Vector2(-14f, -2f), _bodyFont, FontStyle.Normal);
                    }
                }
            }
        }

        private void BuildClanChallengeCard(CampaignState state, CongiaWorldBlueprint world, LordState player, KingdomState kingdom, ClanChallengeEvent ev)
        {
            LordState challenger = state.GetLord(ev.challengerLordId);
            CongiaFiefDef fDef = world.GetFief(ev.disputedFiefId);
            FiefState fState = state.GetFief(ev.disputedFiefId);

            string fiefName = fDef != null ? fDef.DisplayName : $"Fief #{ev.disputedFiefId}";
            string challName = challenger != null ? challenger.FullTitle(kingdom.politicalSystem) : $"Lord #{ev.challengerLordId}";
            string tierStr = fState != null ? fState.tier.ToString() : "Fief";
            int challPower = challenger != null && challenger.army != null ? Mathf.RoundToInt(challenger.army.GetCombatPower()) : 0;

            RectTransform card = CreateCardRow(_motionsContent, $"ClanChallenge_{ev.challengeId}", 154f, redOutline: true);

            BloodlinesUIHelper.CreateText(card, "Title",
                $"CLAN CHALLENGE — Disputed Fief: {fiefName} ({tierStr})", 20, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.RedHover,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(16f, -38f), new Vector2(-16f, -6f),
                _displayFont, FontStyle.Normal);

            BloodlinesUIHelper.CreateText(card, "Body",
                $"<b>Challenger:</b> {challName} (Warhost Power: {challPower})\n" +
                $"<b>Grievance:</b> {ev.summary}\n" +
                $"<b>Blood-Tribute Demand:</b> <color=#E8C257>{ev.bloodTributeCost:0} uncia</color> (Your Gold: {player.gold:0}u)",
                14, TextAnchor.UpperLeft, BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(16f, -102f), new Vector2(-16f, -40f),
                _bodyFont, FontStyle.Normal);

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;
            int cid = ev.challengeId;

            BloodlinesUIHelper.CreateButton(card, "DuelBtn", "Defend in Clan Duel", 15, _bodyFont, b3, _white, true,
                new Vector2(0.015f, 0f), new Vector2(0.34f, 0f), new Vector2(0f, 10f), new Vector2(0f, 48f),
                () => OnResolveClanChallengeClicked(cid, 0));

            StyledButton tribBtn = BloodlinesUIHelper.CreateButton(card, "TributeBtn", $"Pay Blood-Tribute ({ev.bloodTributeCost:0}u)", 14, _bodyFont, b1, _white, false,
                new Vector2(0.355f, 0f), new Vector2(0.68f, 0f), new Vector2(0f, 10f), new Vector2(0f, 48f),
                () => OnResolveClanChallengeClicked(cid, 1));
            tribBtn.button.interactable = player.gold >= ev.bloodTributeCost;

            BloodlinesUIHelper.CreateButton(card, "CedeBtn", "Cede Fief", 14, _bodyFont, b1, _white, false,
                new Vector2(0.695f, 0f), new Vector2(0.985f, 0f), new Vector2(0f, 10f), new Vector2(0f, 48f),
                () => OnResolveClanChallengeClicked(cid, 2));
        }

        private void OnResolveClanChallengeClicked(int challengeId, int choice)
        {
            if (_manager == null || _manager.Sim == null) return;
            if (_manager.Sim.ResolveClanChallenge(challengeId, choice, out string reason))
            {
                _manager.NotifyStateChanged(reason);
                if (choice == 0)
                {
                    Close(); // Let BattleEncounterModal take the foreground for the Clan Duel
                    EnsureEncounterModalShown();
                    return;
                }
                SetStatus(reason);
                RefreshNow();
            }
            else
            {
                SetStatus(reason);
                RefreshNow();
            }
        }

        private void BuildFiefGrantMotionCard(CampaignState state, CongiaWorldBlueprint world, LordState player, KingdomState kingdom, PoliticalMotion motion)
        {
            FiefState fief = state.GetFief(motion.targetFiefId);
            CongiaFiefDef fDef = world.GetFief(motion.targetFiefId);
            string fiefName = fDef != null ? fDef.DisplayName : $"Fief #{motion.targetFiefId}";
            string tierStr = fief != null ? fief.tier.ToString() : "Fief";
            string prospStr = fief != null ? $"Prosperity {fief.prosperity:0}" : "";

            int nomCount = motion.nomineeLordIds != null ? motion.nomineeLordIds.Count : 0;

            if (kingdom.politicalSystem == PoliticalSystemType.ImperialBureaucracy)
            {
                float cardHeight = 148f + Mathf.Max(1, nomCount) * 44f;
                RectTransform card = CreateCardRow(_motionsContent, $"Motion_{motion.motionId}", cardHeight, redOutline: true);

                BloodlinesUIHelper.CreateText(card, "Title",
                    $"[IMPERIAL DECREE] {fiefName} ({tierStr}, {prospStr}) — {motion.daysRemaining}d left",
                    19, TextAnchor.MiddleLeft, BloodlinesUIHelper.GoldAccent,
                    new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(16f, -36f), new Vector2(-16f, -6f),
                    _displayFont, FontStyle.Normal);

                BloodlinesUIHelper.CreateText(card, "Sub",
                    "Imperial Appointment Score = Imperial Merit + Ruler Relation + (Petition Inf x 2.5) + (Charter Gold / 15). Highest score wins upon decree.",
                    13, TextAnchor.MiddleLeft, BloodlinesUIHelper.MutedGrey,
                    new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(16f, -60f), new Vector2(-16f, -36f),
                    _bodyFont, FontStyle.Italic);

                // Find leading score
                float bestScore = float.MinValue;
                int bestNomId = -1;
                for (int n = 0; n < nomCount; n++)
                {
                    LordState nom = state.GetLord(motion.nomineeLordIds[n]);
                    if (nom == null) continue;
                    MotionVoteEntry pet = motion.GetLordVote(nom.id);
                    float sc = PoliticsSystem.ComputeImperialAppointmentScore(state, kingdom, nom,
                        pet != null ? pet.influenceSpent : 0f, pet != null ? pet.goldBid : 0f);
                    if (sc > bestScore) { bestScore = sc; bestNomId = nom.id; }
                }

                LordState ruler = state.GetLord(kingdom.rulerLordId);
                for (int n = 0; n < nomCount; n++)
                {
                    LordState nom = state.GetLord(motion.nomineeLordIds[n]);
                    if (nom == null) continue;
                    MotionVoteEntry pet = motion.GetLordVote(nom.id);
                    float petInf = pet != null ? pet.influenceSpent : 0f;
                    float chartGold = pet != null ? pet.goldBid : 0f;
                    float score = PoliticsSystem.ComputeImperialAppointmentScore(state, kingdom, nom, petInf, chartGold);
                    int rulerRel = ruler != null ? ruler.GetRelation(nom.id) : 0;
                    bool leading = nom.id == bestNomId;

                    float topY = -66f - n * 44f;
                    RectTransform row = CreateInnerStrip(card, $"Nom_{n}", topY - 38f, topY,
                        nom.isPlayer ? new Color(0.24f, 0.11f, 0.08f, 0.90f) : new Color(0.12f, 0.12f, 0.12f, 0.85f));

                    string leadTag = leading ? " <color=#66DD77>[LEADING]</color>" : string.Empty;
                    string youTag = nom.isPlayer ? " <color=#E8C257>(YOU)</color>" : string.Empty;
                    BloodlinesUIHelper.CreateText(row, "Info",
                        $"<b>{nom.FullTitle(kingdom.politicalSystem)}</b>{youTag}{leadTag}   |   Merit: {nom.imperialMerit:0.#}  |  Crown Rel: {rulerRel:+0;-0;0}  |  Petition: {petInf:0} Inf, Charter: {chartGold:0}u",
                        13, TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                        new Vector2(0f, 0f), new Vector2(0.78f, 1f), new Vector2(12f, 0f), Vector2.zero, _bodyFont, FontStyle.Normal);

                    BloodlinesUIHelper.CreateText(row, "Score", $"Score: {score:0.0}", 15, TextAnchor.MiddleRight,
                        leading ? new Color(0.45f, 0.92f, 0.52f, 1f) : BloodlinesUIHelper.GoldAccent,
                        new Vector2(0.78f, 0f), new Vector2(1f, 1f), Vector2.zero, new Vector2(-14f, 0f), _bodyFont, FontStyle.Bold);
                }

                BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
                BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;
                int mid = motion.motionId;

                StyledButton petBtn = BloodlinesUIHelper.CreateButton(card, "PetitionBtn", "Petition Crown (15 Inf)", 15, _bodyFont, b3, _white, true,
                    new Vector2(0.015f, 0f), new Vector2(0.36f, 0f), new Vector2(0f, 12f), new Vector2(0f, 52f),
                    () =>
                    {
                        if (PoliticsSystem.PetitionCrown(state, mid, player.id, 15f, out string reason))
                            _manager.NotifyStateChanged(reason);
                        SetStatus(reason);
                        RefreshNow();
                    });
                petBtn.button.interactable = player.influence >= 15f;

                StyledButton chartBtn = BloodlinesUIHelper.CreateButton(card, "CharterBtn", "Buy Imperial Charter (300u)", 15, _bodyFont, b1, _white, false,
                    new Vector2(0.38f, 0f), new Vector2(0.74f, 0f), new Vector2(0f, 12f), new Vector2(0f, 52f),
                    () =>
                    {
                        if (PoliticsSystem.BuyImperialCharter(state, mid, player.id, 300f, out string reason))
                            _manager.NotifyStateChanged(reason);
                        SetStatus(reason);
                        RefreshNow();
                    });
                chartBtn.button.interactable = player.gold >= 300f;

                MotionVoteEntry myPet = motion.GetLordVote(player.id);
                float myScore = PoliticsSystem.ComputeImperialAppointmentScore(state, kingdom, player,
                    myPet != null ? myPet.influenceSpent : 0f, myPet != null ? myPet.goldBid : 0f);
                BloodlinesUIHelper.CreateText(card, "MyImpScore", $"Your Score: {myScore:0.0}", 14, TextAnchor.MiddleRight,
                    BloodlinesUIHelper.GoldAccent,
                    new Vector2(0.75f, 0f), new Vector2(0.985f, 0f), new Vector2(0f, 12f), new Vector2(0f, 52f),
                    _bodyFont, FontStyle.Bold);
            }
            else if (kingdom.politicalSystem == PoliticalSystemType.MerchantRepublic)
            {
                float cardHeight = 224f;
                RectTransform card = CreateCardRow(_motionsContent, $"Motion_{motion.motionId}", cardHeight, redOutline: true);

                BloodlinesUIHelper.CreateText(card, "Title",
                    $"[SENATE SEALED AUCTION] {fiefName} ({tierStr}, {prospStr}) — {motion.daysRemaining}d left",
                    19, TextAnchor.MiddleLeft, BloodlinesUIHelper.GoldAccent,
                    new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(16f, -36f), new Vector2(-16f, -6f),
                    _displayFont, FontStyle.Normal);

                int sealedBidders = 0;
                if (motion.votes != null)
                {
                    for (int i = 0; i < motion.votes.Count; i++)
                    {
                        if (motion.votes[i] != null && motion.votes[i].optionIndex >= 0 && motion.votes[i].goldBid > 0f)
                            sealedBidders++;
                    }
                }

                MotionVoteEntry myBid = motion.GetLordVote(player.id);
                float myEscrow = myBid != null ? myBid.goldBid : 0f;
                float myInf = myBid != null ? myBid.influenceSpent : 0f;
                float myScore = myBid != null && myBid.optionIndex >= 0
                    ? PoliticsSystem.ComputeRepublicAuctionScore(state, kingdom, player, myEscrow, myInf)
                    : 0f;

                string myBidStr = myBid != null && myBid.optionIndex >= 0
                    ? $"<color=#66DD77>Escrowed {myEscrow:0}u + {myInf:0} Inf (Auction Score: {myScore:0.0})</color>"
                    : "<color=#C0C0C0>No bid submitted yet</color>";

                BloodlinesUIHelper.CreateText(card, "Info",
                    $"<b>Sealed Bids Filed:</b> {sealedBidders} Senator(s)   |   <b>Your Current Bid:</b> {myBidStr}\n" +
                    "<b>Rule:</b> Winning gold funds the Republic Treasury; <color=#66DD77>100% of losing bids are refunded</color> when the auction closes!\n" +
                    "Score = Gold Bid + (Influence x 12) + (Active Trade Charters x 80) + (Faction Allies x 50).",
                    13, TextAnchor.UpperLeft, BloodlinesUIHelper.MainWhite,
                    new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(16f, -104f), new Vector2(-16f, -38f),
                    _bodyFont, FontStyle.Normal);

                // Optional Influence commitment toggle
                int mid = motion.motionId;
                if (!_republicBidInfBonus.TryGetValue(mid, out float chosenInf))
                    chosenInf = 0f;

                BloodlinesUIHelper.CreateText(card, "InfLbl", "Optional Influence Bonus:", 13, TextAnchor.MiddleLeft,
                    BloodlinesUIHelper.GoldAccent,
                    new Vector2(0f, 1f), new Vector2(0.20f, 1f), new Vector2(16f, -144f), new Vector2(0f, -110f),
                    _bodyFont, FontStyle.Bold);

                BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
                BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;

                float[] infOpts = { 0f, 10f, 25f };
                for (int k = 0; k < infOpts.Length; k++)
                {
                    float iv = infOpts[k];
                    float x0 = 0.21f + k * 0.12f;
                    StyledButton ib = BloodlinesUIHelper.CreateButton(card, $"InfOpt_{k}", $"+{iv:0} Inf", 13, _bodyFont, b1, _white,
                        Mathf.Abs(chosenInf - iv) < 0.1f,
                        new Vector2(x0, 1f), new Vector2(x0 + 0.11f, 1f), new Vector2(0f, -144f), new Vector2(0f, -110f),
                        () =>
                        {
                            _republicBidInfBonus[mid] = iv;
                            RefreshNow();
                        });
                    ib.button.interactable = (player.influence + myInf) >= iv;
                }

                // 3 Sealed Bid Tiers: 200u, 450u, 800u
                float[] goldBids = { 200f, 450f, 800f };
                string[] bidLabels = { "Place Sealed Bid: 200u", "Place Sealed Bid: 450u", "Place Sealed Bid: 800u" };
                for (int b = 0; b < goldBids.Length; b++)
                {
                    float bidAmt = goldBids[b];
                    float x0 = 0.015f + b * 0.326f;
                    float x1 = x0 + 0.314f;
                    string lbl = chosenInf > 0f ? $"{bidLabels[b]} (+{chosenInf:0} Inf)" : bidLabels[b];
                    bool isCurrentBid = myBid != null && Mathf.Abs(myEscrow - bidAmt) < 1f;

                    StyledButton bidBtn = BloodlinesUIHelper.CreateButton(card, $"BidBtn_{b}", lbl, 14, _bodyFont, b == 2 ? b3 : b1, _white, isCurrentBid || b == 1,
                        new Vector2(x0, 0f), new Vector2(x1, 0f), new Vector2(0f, 12f), new Vector2(0f, 54f),
                        () =>
                        {
                            float infAmt = _republicBidInfBonus.TryGetValue(mid, out float v) ? v : 0f;
                            if (PoliticsSystem.SubmitRepublicBid(state, mid, player.id, bidAmt, infAmt, out string reason))
                                _manager.NotifyStateChanged(reason);
                            SetStatus(reason);
                            RefreshNow();
                        });
                    bidBtn.button.interactable = (player.gold + myEscrow) >= bidAmt && (player.influence + myInf) >= chosenInf;
                }
            }
            else
            {
                // FeudalMonarchy (or default council nominee vote)
                float cardHeight = 82f + Mathf.Max(1, nomCount) * 58f;
                RectTransform card = CreateCardRow(_motionsContent, $"Motion_{motion.motionId}", cardHeight, redOutline: true);

                BloodlinesUIHelper.CreateText(card, "Title",
                    $"[FEUDAL COUNCIL GRANT] {fiefName} ({tierStr}, {prospStr}) — {motion.daysRemaining}d left",
                    19, TextAnchor.MiddleLeft, BloodlinesUIHelper.GoldAccent,
                    new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(16f, -36f), new Vector2(-16f, -6f),
                    _displayFont, FontStyle.Normal);

                BloodlinesUIHelper.CreateText(card, "Sub",
                    "Vote for a nominee (0 Inf) or spend +15 Influence to rally council backing." +
                    (player.isRuler ? " As Sovereign, you may invoke Royal Veto (-18 relation with overruled lords)." : ""),
                    13, TextAnchor.MiddleLeft, BloodlinesUIHelper.MutedGrey,
                    new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(16f, -60f), new Vector2(-16f, -36f),
                    _bodyFont, FontStyle.Italic);

                // Compute tallies
                float[] tallies = new float[Mathf.Max(1, nomCount)];
                float totalWeight = 0f;
                if (motion.votes != null)
                {
                    for (int v = 0; v < motion.votes.Count; v++)
                    {
                        MotionVoteEntry entry = motion.votes[v];
                        if (entry == null || entry.optionIndex < 0 || entry.optionIndex >= nomCount) continue;
                        tallies[entry.optionIndex] += entry.weight;
                        totalWeight += entry.weight;
                    }
                }

                MotionVoteEntry playerVote = motion.GetLordVote(player.id);
                BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
                BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;
                int mid = motion.motionId;
                bool isSovereign = player.isRuler && kingdom.rulerLordId == player.id;

                for (int n = 0; n < nomCount; n++)
                {
                    int nomIdx = n;
                    LordState nom = state.GetLord(motion.nomineeLordIds[n]);
                    if (nom == null) continue;

                    float topY = -66f - n * 58f;
                    bool playerPickedThis = playerVote != null && playerVote.optionIndex == nomIdx;
                    RectTransform row = CreateInnerStrip(card, $"FeudalNom_{n}", topY - 52f, topY,
                        playerPickedThis ? new Color(0.26f, 0.10f, 0.08f, 0.92f) : new Color(0.12f, 0.12f, 0.12f, 0.85f));

                    float warContrib = fief != null ? fief.GetWarContribution(nom.id) : 0f;
                    float pct = totalWeight > 0.01f ? (tallies[n] / totalWeight) * 100f : 0f;
                    string youTag = nom.isPlayer ? " <color=#E8C257>(YOU)</color>" : string.Empty;
                    string pickedTag = playerPickedThis ? " <color=#66DD77>[YOUR VOTE]</color>" : string.Empty;

                    float infoRight = isSovereign ? 0.50f : 0.62f;
                    BloodlinesUIHelper.CreateText(row, "Info",
                        $"<b>{nom.FullTitle(kingdom.politicalSystem)}</b>{youTag}{pickedTag}\n" +
                        $"<color=#C0C0C0>War Contrib: {warContrib:0}  |  Votes: {tallies[n]:0.0} ({pct:0}%)</color>",
                        13, TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                        new Vector2(0f, 0f), new Vector2(infoRight, 1f), new Vector2(12f, 2f), new Vector2(-4f, -2f),
                        _bodyFont, FontStyle.Normal);

                    float btnW = isSovereign ? 0.155f : 0.18f;
                    float xVote = infoRight + 0.01f;
                    BloodlinesUIHelper.CreateButton(row, $"Vote_{n}", "Vote (0 Inf)", 13, _bodyFont, b1, _white, playerPickedThis && (playerVote == null || playerVote.influenceSpent < 1f),
                        new Vector2(xVote, 0.14f), new Vector2(xVote + btnW, 0.86f), Vector2.zero, Vector2.zero,
                        () =>
                        {
                            if (PoliticsSystem.CastVote(state, mid, player.id, nomIdx, 0f, out string reason))
                                _manager.NotifyStateChanged(reason);
                            SetStatus(reason);
                            RefreshNow();
                        });

                    float xBack = xVote + btnW + 0.008f;
                    float existingOnThis = playerPickedThis && playerVote != null ? playerVote.influenceSpent : 0f;
                    float priorInfTotal = playerVote != null ? playerVote.influenceSpent : 0f;
                    float targetBackInf = existingOnThis + 15f;

                    StyledButton backBtn = BloodlinesUIHelper.CreateButton(row, $"Back_{n}", "Back (+15 Inf)", 13, _bodyFont, b1, _white, playerPickedThis && existingOnThis >= 15f,
                        new Vector2(xBack, 0.14f), new Vector2(xBack + btnW, 0.86f), Vector2.zero, Vector2.zero,
                        () =>
                        {
                            if (PoliticsSystem.CastVote(state, mid, player.id, nomIdx, targetBackInf, out string reason))
                                _manager.NotifyStateChanged(reason);
                            SetStatus(reason);
                            RefreshNow();
                        });
                    backBtn.button.interactable = (player.influence + priorInfTotal) >= targetBackInf;

                    if (isSovereign)
                    {
                        float xVeto = xBack + btnW + 0.008f;
                        BloodlinesUIHelper.CreateButton(row, $"Veto_{n}", "Royal Veto", 13, _bodyFont, b3, _white, true,
                            new Vector2(xVeto, 0.14f), new Vector2(0.99f, 0.86f), Vector2.zero, Vector2.zero,
                            () =>
                            {
                                if (PoliticsSystem.RulerVetoOverride(state, mid, player.id, nomIdx, out string reason))
                                    _manager.NotifyStateChanged(reason);
                                SetStatus(reason);
                                RefreshNow();
                            });
                    }
                }
            }
        }

        private void BuildYesNoMotionCard(CampaignState state, LordState player, KingdomState kingdom, PoliticalMotion motion)
        {
            RectTransform card = CreateCardRow(_motionsContent, $"YesNo_{motion.motionId}", 142f, redOutline: false);

            LordState proposer = state.GetLord(motion.proposerLordId);
            string propName = proposer != null ? proposer.name : "Council";

            BloodlinesUIHelper.CreateText(card, "Title",
                $"[{motion.motionType}] {motion.summary}  —  {motion.daysRemaining}d remaining",
                17, TextAnchor.MiddleLeft, BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(16f, -34f), new Vector2(-16f, -6f),
                _bodyFont, FontStyle.Bold);

            float yesW = 0f;
            float noW = 0f;
            if (motion.votes != null)
            {
                for (int i = 0; i < motion.votes.Count; i++)
                {
                    MotionVoteEntry v = motion.votes[i];
                    if (v == null) continue;
                    if (v.optionIndex == 1) yesW += v.weight;
                    else noW += v.weight;
                }
            }
            float totalW = yesW + noW;
            float yesFrac = totalW > 0.001f ? yesW / totalW : 0.5f;

            MotionVoteEntry myVote = motion.GetLordVote(player.id);
            string myVoteTxt = myVote == null
                ? "Not yet voted"
                : $"{(myVote.optionIndex == 1 ? "<color=#66DD77>YES</color>" : "<color=#EE4444>NO</color>")} (Weight {myVote.weight:0.0}, {myVote.influenceSpent:0} Inf spent)";

            BloodlinesUIHelper.CreateText(card, "Sub",
                $"Proposed by {propName}   |   YES: <color=#66DD77>{yesW:0.0}</color> vs NO: <color=#EE4444>{noW:0.0}</color>   |   Your Ballot: {myVoteTxt}",
                13, TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(16f, -60f), new Vector2(-16f, -36f),
                _bodyFont, FontStyle.Normal);

            // Live Yes vs No Split Bar
            GameObject barBg = new GameObject("SplitBarBg");
            barBg.transform.SetParent(card, false);
            RectTransform barRt = barBg.AddComponent<RectTransform>();
            barRt.anchorMin = new Vector2(0.015f, 1f);
            barRt.anchorMax = new Vector2(0.985f, 1f);
            barRt.offsetMin = new Vector2(0f, -84f);
            barRt.offsetMax = new Vector2(0f, -66f);
            Image noImg = barBg.AddComponent<Image>();
            noImg.sprite = _white;
            noImg.color = new Color(0.58f, 0.11f, 0.09f, 0.95f);

            GameObject yesGo = new GameObject("YesFill");
            yesGo.transform.SetParent(barRt, false);
            RectTransform yesRt = yesGo.AddComponent<RectTransform>();
            yesRt.anchorMin = Vector2.zero;
            yesRt.anchorMax = new Vector2(Mathf.Clamp01(yesFrac), 1f);
            yesRt.offsetMin = Vector2.zero;
            yesRt.offsetMax = Vector2.zero;
            Image yesImg = yesGo.AddComponent<Image>();
            yesImg.sprite = _white;
            yesImg.color = new Color(0.24f, 0.64f, 0.30f, 0.95f);

            // 50% Center Threshold Tick
            GameObject tick = new GameObject("MidTick");
            tick.transform.SetParent(barRt, false);
            RectTransform tickRt = tick.AddComponent<RectTransform>();
            tickRt.anchorMin = new Vector2(0.5f, 0f);
            tickRt.anchorMax = new Vector2(0.5f, 1f);
            tickRt.offsetMin = new Vector2(-1f, -2f);
            tickRt.offsetMax = new Vector2(1f, 2f);
            Image tickImg = tick.AddComponent<Image>();
            tickImg.sprite = _white;
            tickImg.color = BloodlinesUIHelper.GoldAccent;

            // Vote Buttons
            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            int mid = motion.motionId;
            bool votedYes = myVote != null && myVote.optionIndex == 1;
            bool votedNo = myVote != null && myVote.optionIndex == 0;
            float priorInf = myVote != null ? myVote.influenceSpent : 0f;

            BloodlinesUIHelper.CreateButton(card, "VoteYes", "Vote YES", 14, _bodyFont, b1, _white, votedYes,
                new Vector2(0.015f, 0f), new Vector2(0.32f, 0f), new Vector2(0f, 10f), new Vector2(0f, 48f),
                () =>
                {
                    float keepInf = votedYes ? priorInf : 0f;
                    if (PoliticsSystem.CastVote(state, mid, player.id, 1, keepInf, out string reason))
                        _manager.NotifyStateChanged(reason);
                    SetStatus(reason);
                    RefreshNow();
                });

            BloodlinesUIHelper.CreateButton(card, "VoteNo", "Vote NO", 14, _bodyFont, b1, _white, votedNo,
                new Vector2(0.34f, 0f), new Vector2(0.645f, 0f), new Vector2(0f, 10f), new Vector2(0f, 48f),
                () =>
                {
                    float keepInf = votedNo ? priorInf : 0f;
                    if (PoliticsSystem.CastVote(state, mid, player.id, 0, keepInf, out string reason))
                        _manager.NotifyStateChanged(reason);
                    SetStatus(reason);
                    RefreshNow();
                });

            int boostOpt = myVote != null ? myVote.optionIndex : 1;
            string boostSide = boostOpt == 1 ? "YES" : "NO";
            float newInf = priorInf + 15f;
            StyledButton boostBtn = BloodlinesUIHelper.CreateButton(card, "BoostInf", $"Spend +15 Inf ({boostSide})", 14, _bodyFont, b1, _white, priorInf > 0f,
                new Vector2(0.665f, 0f), new Vector2(0.985f, 0f), new Vector2(0f, 10f), new Vector2(0f, 48f),
                () =>
                {
                    if (PoliticsSystem.CastVote(state, mid, player.id, boostOpt, newInf, out string reason))
                        _manager.NotifyStateChanged(reason);
                    SetStatus(reason);
                    RefreshNow();
                });
            boostBtn.button.interactable = (player.influence + priorInf) >= newInf;
        }

        // =====================================================================
        // REFRESH: TAB 2 — LORDS, FACTIONS & SOVEREIGNTY
        // =====================================================================

        private void RefreshTab2LordsFactionsSovereignty(CampaignState state, CongiaWorldBlueprint world, LordState player, KingdomState kingdom)
        {
            // 1. Peer Lord Roster
            ClearChildren(_lordsContent);
            List<LordState> peers = state.GetLordsInKingdom(kingdom.id);
            peers.Sort((a, b) =>
            {
                if (a.isRuler != b.isRuler) return b.isRuler.CompareTo(a.isRuler);
                if (a.isPlayer != b.isPlayer) return b.isPlayer.CompareTo(a.isPlayer);
                int fc = state.GetFiefsOwnedByLord(b.id).Count.CompareTo(state.GetFiefsOwnedByLord(a.id).Count);
                if (fc != 0) return fc;
                return a.id.CompareTo(b.id);
            });

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;

            for (int i = 0; i < peers.Count; i++)
            {
                LordState peer = peers[i];
                if (peer == null) continue;

                int fiefs = state.GetFiefsOwnedByLord(peer.id).Count;
                int power = peer.army != null ? Mathf.RoundToInt(peer.army.GetCombatPower()) : 0;
                int rel = peer.GetRelation(player.id);
                string relHex = rel >= 20 ? "#66DD77" : (rel <= -20 ? "#EE5555" : "#CCCCCC");
                string facName = GetFactionName(kingdom, peer.factionId);

                RectTransform row = CreateCardRow(_lordsContent, $"LordRow_{peer.id}", 70f, redOutline: peer.isPlayer || peer.isRuler);

                // Banner swatch
                GameObject sw = new GameObject("Banner");
                sw.transform.SetParent(row, false);
                RectTransform swRt = sw.AddComponent<RectTransform>();
                swRt.anchorMin = new Vector2(0f, 0.5f);
                swRt.anchorMax = new Vector2(0f, 0.5f);
                swRt.offsetMin = new Vector2(10f, -20f);
                swRt.offsetMax = new Vector2(22f, 20f);
                Image swImg = sw.AddComponent<Image>();
                swImg.sprite = _white;
                swImg.color = ParseHexColor(peer.bannerColorHex, BloodlinesUIHelper.GoldAccent);

                string badge = peer.isRuler ? " <color=#E8C257>[SOVEREIGN]</color>" : (peer.isPlayer ? " <color=#66DD77>[YOU]</color>" : string.Empty);
                string info =
                    $"<b>{peer.FullTitle(kingdom.politicalSystem)}</b>{badge}\n" +
                    $"<color=#C0C0C0>Fiefs: {fiefs}  |  Power: {power}  |  {peer.personality}  |  Faction: {facName}</color>" +
                    (peer.isPlayer ? "" : $"  |  Rel: <color={relHex}>{rel:+0;-0;0}</color>");

                float rightAnchor = peer.isPlayer ? 0.98f : 0.72f;
                BloodlinesUIHelper.CreateText(row, "Info", info, 13, TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                    new Vector2(0f, 0f), new Vector2(rightAnchor, 1f), new Vector2(30f, 4f), new Vector2(-6f, -4f),
                    _bodyFont, FontStyle.Normal);

                if (!peer.isPlayer)
                {
                    int targetId = peer.id;
                    StyledButton lobbyBtn = BloodlinesUIHelper.CreateButton(row, $"Lobby_{targetId}", "Lobby\n<size=11>(150u + 10 Inf)</size>", 12, _bodyFont, b1, _white, false,
                        new Vector2(0.73f, 0.12f), new Vector2(0.985f, 0.88f), Vector2.zero, Vector2.zero,
                        () =>
                        {
                            if (PoliticsSystem.LobbyLord(state, player.id, targetId, 150f, 10f, out string reason))
                                _manager.NotifyStateChanged(reason);
                            SetStatus(reason);
                            RefreshNow();
                        });
                    lobbyBtn.button.interactable = player.gold >= 150f && player.influence >= 10f;
                }
            }

            // 2. Factions Panel
            string myFac = GetFactionName(kingdom, player.factionId);
            _myFactionText.text = player.factionId > 0
                ? $"Current Faction: <color=#66DD77>{myFac}</color>"
                : "Current Faction: <color=#A8A8A8>Unaligned</color>";
            _leaveFactionBtn.button.interactable = player.factionId > 0;

            ClearChildren(_factionsListContent);
            FactionType[] allFacTypes =
            {
                FactionType.WarParty,
                FactionType.MerchantGuild,
                FactionType.ReformistLeague,
                FactionType.IndependenceLeague,
                FactionType.ClaimantFaction
            };
            string[] facHints =
            {
                "Favors aggressive wars & territorial expansion.",
                "Backs Trade Pacts, low tariffs & Senate bids.",
                "Supports Political System reforms in Council.",
                "Allied lords secede with you upon Independence!",
                "Rallies peers to back your Claim to the Throne."
            };

            BloodlinesButtonSprites b2 = _theme != null ? _theme.button2 : default;
            for (int i = 0; i < allFacTypes.Length; i++)
            {
                FactionType ft = allFacTypes[i];
                PoliticalFaction existing = FindFactionByType(kingdom, ft);
                bool isMember = existing != null && player.factionId == existing.factionId;
                int members = existing != null && existing.memberLordIds != null ? existing.memberLordIds.Count : 0;
                bool blockedForRuler = player.isRuler && (ft == FactionType.IndependenceLeague || ft == FactionType.ClaimantFaction);

                string verb = isMember ? "[MEMBER]" : (existing != null ? $"Join ({members})" : "Found");
                string lbl = $"<b>{CampaignEnumHelpers.GetFactionTypeLabel(ft)}</b> — <color=#E8C257>{verb}</color>\n<size=11><color=#BDBDBD>{facHints[i]}</color></size>";

                StyledButton fb = BloodlinesUIHelper.CreateButton(_factionsListContent, $"FacBtn_{i}", lbl, 13, _bodyFont, b2, _white, isMember,
                    Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                    () =>
                    {
                        if (PoliticsSystem.CreateOrJoinFaction(state, player.id, ft, null, out string reason))
                            _manager.NotifyStateChanged(reason);
                        SetStatus(reason);
                        RefreshNow();
                    });
                fb.button.interactable = !isMember && !blockedForRuler;
                SetRowHeight(fb.button.gameObject, 50f);
            }

            // 3. Sovereignty Panel
            if (player.isRuler)
            {
                _sovereigntyHeaderText.text = $"You reign as {CampaignEnumHelpers.GetRankTitle(player.rank, kingdom.politicalSystem)} of {kingdom.name}.";
                _throneSupportText.text = "Crown Authority: Sovereign (Full diplomatic & veto prerogatives)";
                _throneSupportFill.fillAmount = 1f;
                _claimThroneBtn.label.text = "Reigning Ruler";
                _claimThroneBtn.button.interactable = false;
                _declareIndBtn.button.interactable = false;
                _independenceNameInput.interactable = false;
                _sovereigntyNoteText.text = "As Sovereign, you execute wars, peace treaties, tariffs, and trade pacts directly from the Diplomacy screen.";
            }
            else
            {
                float ratio = PoliticsSystem.GetThroneSupportRatio(state, player.id, out int supporters, out int totalPeers);
                int pct = Mathf.RoundToInt(ratio * 100f);
                bool peaceful = ratio > 0.60f;
                int ownedCount = state.GetFiefsOwnedByLord(player.id).Count;

                _sovereigntyHeaderText.text = $"Vassal of {kingdom.name} ({ownedCount} owned fief{(ownedCount == 1 ? "" : "s")})";
                _throneSupportText.text = $"Throne Support: <color={(peaceful ? "#66DD77" : "#E8C257")}>{pct}%</color> ({supporters}/{totalPeers} peers) — {(peaceful ? "Peaceful takeover ready!" : ">60% peaceful, else Duel!")}";
                _throneSupportFill.fillAmount = Mathf.Clamp01(ratio);

                _claimThroneBtn.label.text = kingdom.politicalSystem == PoliticalSystemType.MerchantRepublic
                    ? "Run for Doge"
                    : "Claim Throne";
                _claimThroneBtn.button.interactable = true;

                _independenceNameInput.interactable = ownedCount > 0;
                _declareIndBtn.button.interactable = ownedCount > 0;

                PoliticalFaction myInd = FindFactionById(kingdom, player.factionId);
                int rebelAllies = (myInd != null && myInd.factionType == FactionType.IndependenceLeague)
                    ? Mathf.Max(0, myInd.memberLordIds.Count - 1)
                    : 0;
                _sovereigntyNoteText.text = rebelAllies > 0
                    ? $"Declaring Independence will pull {rebelAllies} Independence League ally lord(s) into your new kingdom and trigger an Independence War with {kingdom.name}!"
                    : $"Lobby peers or join the Independence League before seceding. Declaring Independence immediately starts war with {kingdom.name}.";
            }
        }

        private void OnLeaveFactionClicked()
        {
            if (_manager == null || _manager.State == null) return;
            LordState player = _manager.State.GetPlayerLord();
            if (player == null) return;

            if (PoliticsSystem.LeaveFaction(_manager.State, player.id))
            {
                _manager.NotifyStateChanged("Left political faction.");
                SetStatus("You have left your political faction.");
                RefreshNow();
            }
        }

        private void OnClaimThroneClicked()
        {
            if (_manager == null || _manager.State == null || _manager.World == null) return;
            CampaignState state = _manager.State;
            LordState player = state.GetPlayerLord();
            if (player == null) return;

            if (PoliticsSystem.ClaimThrone(state, _manager.World, player.id, out string reason))
            {
                _manager.NotifyStateChanged(reason);
                if (state.hasActiveEncounter && state.activeEncounter != null && !state.activeEncounter.resolved)
                {
                    Close();
                    EnsureEncounterModalShown();
                    return;
                }
                SetStatus(reason);
                RefreshNow();
            }
            else
            {
                SetStatus(reason);
                RefreshNow();
            }
        }

        private void OnDeclareIndependenceClicked()
        {
            if (_manager == null || _manager.Sim == null) return;
            string customName = _independenceNameInput != null ? _independenceNameInput.text : string.Empty;

            if (_manager.Sim.DeclareIndependence(customName, out int newKingdomId, out string reason))
            {
                _manager.NotifyStateChanged(reason);
                SetStatus(reason);
                if (_independenceNameInput != null)
                    _independenceNameInput.SetTextWithoutNotify(string.Empty);
                RefreshNow();
            }
            else
            {
                SetStatus(reason);
                RefreshNow();
            }
        }

        private void EnsureEncounterModalShown()
        {
            if (_manager == null || _manager.Sim == null || _manager.State == null) return;
            if (!_manager.State.hasActiveEncounter) return;
            _manager.Sim.SetPaused(true);
            if (_manager.EncounterModal != null && !_manager.EncounterModal.IsOpen)
            {
                CampaignBattleContext ctx = _manager.Sim.BuildActiveEncounterContext();
                if (ctx != null)
                    _manager.EncounterModal.ShowEncounter(ctx);
            }
        }

        // =====================================================================
        // HELPERS
        // =====================================================================

        private static string GetDetailedPoliticalSystemRules(PoliticalSystemType system)
        {
            switch (system)
            {
                case PoliticalSystemType.FeudalMonarchy:
                    return "Land Distribution: Feudal Council Vote (10 days). Peers vote weighted by Influence, Rank & war contribution.\n" +
                           "Sovereign Power: Ruler may invoke Royal Veto to award a fief directly (-18 relation with overruled voters).";
                case PoliticalSystemType.ImperialBureaucracy:
                    return "Land Distribution: Imperial Decree & Petitions (10 days). Ranked by Imperial Merit + Crown Relation + Petitions + Imperial Charters.\n" +
                           "Progression: Build Courthouses & hold fiefs to accumulate monthly Imperial Merit and outrank rivals.";
                case PoliticalSystemType.MerchantRepublic:
                    return "Land Distribution: Senatorial Sealed Auction (10 days). Bid uncia + Influence + Trade Charter & Faction bonuses.\n" +
                           "Treasury Rule: Winning gold enters the State Treasury; 100% of losing bids are refunded! Doge elected every 4 years (+20% trade income).";
                case PoliticalSystemType.NomadicClanMeritocracy:
                    return "Land Distribution: Right of Conquest! Conquerors seize annexed fiefs immediately with no council delay.\n" +
                           "Clan Domain Limit: Hold up to (2 + Renown / 35) fiefs; exceeding this limit provokes rival Clan Challenges (Duel, Blood-Tribute, or Cede).";
                default:
                    return CampaignEnumHelpers.GetPoliticalSystemSummary(system);
            }
        }

        private static string GetFactionName(KingdomState kingdom, int factionId)
        {
            PoliticalFaction f = FindFactionById(kingdom, factionId);
            return f != null ? f.name : "Unaligned";
        }

        private static PoliticalFaction FindFactionById(KingdomState kingdom, int factionId)
        {
            if (kingdom == null || kingdom.factions == null || factionId <= 0) return null;
            for (int i = 0; i < kingdom.factions.Count; i++)
            {
                if (kingdom.factions[i] != null && kingdom.factions[i].factionId == factionId)
                    return kingdom.factions[i];
            }
            return null;
        }

        private static PoliticalFaction FindFactionByType(KingdomState kingdom, FactionType type)
        {
            if (kingdom == null || kingdom.factions == null) return null;
            for (int i = 0; i < kingdom.factions.Count; i++)
            {
                if (kingdom.factions[i] != null && kingdom.factions[i].factionType == type)
                    return kingdom.factions[i];
            }
            return null;
        }

        private RectTransform CreateCardRow(Transform parent, string name, float height, bool redOutline)
        {
            RectTransform rt = BloodlinesUIHelper.CreatePanel(parent, name, _theme, _white,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, useMainMenuFrame: false, redOutline: redOutline);
            SetRowHeight(rt.gameObject, height);
            return rt;
        }

        private RectTransform CreateInnerStrip(Transform parent, string name, float bottomOffset, float topOffset, Color bgCol)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.015f, 1f);
            rt.anchorMax = new Vector2(0.985f, 1f);
            rt.offsetMin = new Vector2(0f, bottomOffset);
            rt.offsetMax = new Vector2(0f, topOffset);
            Image img = go.AddComponent<Image>();
            img.sprite = _white;
            img.color = bgCol;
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
