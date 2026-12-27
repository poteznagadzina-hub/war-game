using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;
using WarGame;

namespace WarGame.Campaign
{
    /// <summary>
    /// Compact, self-contained Developer Tools / Debug Overlay toggled via F12.
    /// Provides Economy & Dynasty cheats, coroutine-sliced Time Skip & non-destructive Fog bypass,
    /// Crisis/Unrest triggers, Grand Storyline beat testing, and a read-only Kingdom AI Posture peek.
    /// Gated by UNITY_EDITOR / DEVELOPMENT_BUILD or explicit runtime opt-in via DevToolsOverlayUI.RuntimeEnabled.
    /// </summary>
    public class DevToolsOverlayUI : MonoBehaviour
    {
        public static DevToolsOverlayUI Instance { get; private set; }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private static bool _runtimeEnabled = true;
#else
        private static bool _runtimeEnabled = false;
#endif
        public static bool RuntimeEnabled
        {
            get => _runtimeEnabled;
            set
            {
                _runtimeEnabled = value;
                if (!value && Instance != null && Instance._isOpen)
                    Instance.Close();
            }
        }

        public static bool IsOpen => Instance != null && Instance._isOpen;
        public static bool IsSkippingTime => Instance != null && Instance._skipRoutine != null;

        private enum DevTab
        {
            Economy = 0,
            TimeWorld = 1,
            CrisisAI = 2
        }

        private const int DaysPerMonth = 30;
        private const int DaysPerYear = 360;
        private const int SkipDaysPerFrame = 6;
        private const float RefreshIntervalSec = 0.35f;

        private CampaignManager _manager;
        private BloodlinesUITheme _theme;
        private Font _displayFont;
        private Font _bodyFont;
        private Sprite _white;
        private BloodlinesButtonSprites _btnGrey;
        private BloodlinesButtonSprites _btnRed;

        private GameObject _rootObj;
        private bool _isOpen;
        private DevTab _activeTab = DevTab.Economy;
        private float _nextRefreshTime;

        // Tab buttons & containers
        private readonly StyledButton[] _tabButtons = new StyledButton[3];
        private readonly GameObject[] _tabPages = new GameObject[3];

        // Dynamic read-only labels
        private Text _statusBannerText;
        private Text _economyInfoText;
        private Text _timeInfoText;
        private Text _fogStatusText;
        private StyledButton _fogToggleBtn;
        private StyledButton _cancelSkipBtn;
        private Text _fiefInfoText;
        private Text _storyInfoText;
        private Text _aiPosturesText;

        // Non-destructive Fog of War bypass state
        private bool _fogBypassActive;
        private bool _savedFogFlagValue = true;
        private CampaignState _fogOverrideState;

        // Coroutine time-skip state
        private Coroutine _skipRoutine;
        private int _skipTargetDays;
        private int _skipCompletedDays;

        public void Initialize(Transform canvasRoot, BloodlinesUITheme theme, CampaignManager manager)
        {
            Instance = this;
            _theme = theme;
            _manager = manager;

            Font fallback = ProceduralArt.GetGameFont();
            _displayFont = theme != null && theme.displayFont != null ? theme.displayFont : fallback;
            _bodyFont = theme != null && theme.bodyFont != null ? theme.bodyFont : fallback;
            _white = ProceduralArt.GetWhitePixel();
            _btnGrey = theme != null ? theme.button1 : default;
            _btnRed = theme != null ? theme.button3 : default;

            BuildUI(canvasRoot);
            if (_rootObj != null)
                _rootObj.SetActive(false);
        }

        private void OnDestroy()
        {
            StopTimeSkip();
            RestoreFogOverride();
            if (Instance == this)
                Instance = null;
        }

        private void Update()
        {
            if (!_isOpen) return;
            if (!_runtimeEnabled)
            {
                Close();
                return;
            }

            if (Time.unscaledTime >= _nextRefreshTime)
            {
                _nextRefreshTime = Time.unscaledTime + RefreshIntervalSec;
                RefreshActiveView();
            }
        }

        public void Toggle()
        {
            if (!_runtimeEnabled) return;
            if (_isOpen) Close();
            else Open();
        }

        public void Open()
        {
            if (!_runtimeEnabled || _rootObj == null) return;
            _isOpen = true;
            _rootObj.SetActive(true);
            _rootObj.transform.SetAsLastSibling();
            SelectTab(_activeTab);
            RefreshActiveView();
        }

        public void Close()
        {
            _isOpen = false;
            if (_rootObj != null)
                _rootObj.SetActive(false);
        }

        /// <summary>
        /// Ensures any temporary Fog reveal override is cleared when switching campaigns or exiting.
        /// </summary>
        public void ResetSessionOverrides()
        {
            StopTimeSkip();
            RestoreFogOverride();
        }

        /// <summary>
        /// Temporarily restores the true Fog of War feature flag before writing a save file
        /// so a debug reveal toggle can never corrupt persisted campaign saves.
        /// </summary>
        public bool BeginSaveSafeFogGuard(CampaignState state)
        {
            if (!_fogBypassActive || state == null || !ReferenceEquals(state, _fogOverrideState))
                return false;

            CampaignFeatureFlags flags = CampaignFeatureFlagsRegistry.Get(state);
            flags.enableFogOfWar = _savedFogFlagValue;
            return true;
        }

        public void EndSaveSafeFogGuard(CampaignState state, bool hadOverride)
        {
            if (!hadOverride || !_fogBypassActive || state == null || !ReferenceEquals(state, _fogOverrideState))
                return;

            CampaignFeatureFlags flags = CampaignFeatureFlagsRegistry.Get(state);
            flags.enableFogOfWar = false;
        }

        // =========================================================================
        // UI CONSTRUCTION (Compact for 1280x720)
        // =========================================================================

        private void BuildUI(Transform canvasRoot)
        {
            _rootObj = new GameObject("DevToolsOverlayRoot");
            _rootObj.transform.SetParent(canvasRoot, false);
            RectTransform rootRt = _rootObj.AddComponent<RectTransform>();
            rootRt.anchorMin = Vector2.zero;
            rootRt.anchorMax = Vector2.one;
            rootRt.offsetMin = Vector2.zero;
            rootRt.offsetMax = Vector2.zero;

            RectTransform panelRt = BloodlinesUIHelper.CreatePanel(
                _rootObj.transform,
                "DevToolsPanel",
                _theme,
                _white,
                new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f),
                new Vector2(-315f, -275f),
                new Vector2(315f, 275f),
                useMainMenuFrame: true,
                redOutline: true);

            // Title & Close button
            BloodlinesUIHelper.CreateText(
                panelRt, "Title", "Developer Tools  [F12]", 22, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(18f, -44f), new Vector2(-56f, -10f),
                _displayFont, FontStyle.Normal);

            BloodlinesUIHelper.CreateCloseButton(panelRt, _theme, _white, Close);

            // Tab bar
            RectTransform tabBar = new GameObject("TabBar").AddComponent<RectTransform>();
            tabBar.SetParent(panelRt, false);
            tabBar.anchorMin = new Vector2(0f, 1f);
            tabBar.anchorMax = new Vector2(1f, 1f);
            tabBar.offsetMin = new Vector2(16f, -84f);
            tabBar.offsetMax = new Vector2(-16f, -50f);

            HorizontalLayoutGroup hlg = tabBar.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 6f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;

            _tabButtons[0] = BloodlinesUIHelper.CreateButton(tabBar, "TabEconomy", "Economy & Dynasty", 13, _bodyFont,
                _btnGrey, _white, true, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, () => SelectTab(DevTab.Economy));
            _tabButtons[1] = BloodlinesUIHelper.CreateButton(tabBar, "TabTimeWorld", "Time & World", 13, _bodyFont,
                _btnGrey, _white, false, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, () => SelectTab(DevTab.TimeWorld));
            _tabButtons[2] = BloodlinesUIHelper.CreateButton(tabBar, "TabCrisisAI", "Crisis, Story & AI", 13, _bodyFont,
                _btnGrey, _white, false, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, () => SelectTab(DevTab.CrisisAI));

            // Content host
            RectTransform contentHost = new GameObject("ContentHost").AddComponent<RectTransform>();
            contentHost.SetParent(panelRt, false);
            contentHost.anchorMin = new Vector2(0f, 0f);
            contentHost.anchorMax = new Vector2(1f, 1f);
            contentHost.offsetMin = new Vector2(16f, 40f);
            contentHost.offsetMax = new Vector2(-16f, -92f);

            _tabPages[0] = BuildEconomyTab(contentHost);
            _tabPages[1] = BuildTimeWorldTab(contentHost);
            _tabPages[2] = BuildCrisisAiTab(contentHost);

            // Bottom status bar
            _statusBannerText = BloodlinesUIHelper.CreateText(
                panelRt, "StatusBanner", "Ready. Press F12 or Esc to close.", 12, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.MutedGrey,
                new Vector2(0f, 0f), new Vector2(1f, 0f),
                new Vector2(18f, 10f), new Vector2(-18f, 34f),
                _bodyFont, FontStyle.Italic);

            SelectTab(DevTab.Economy);
        }

        private GameObject BuildEconomyTab(Transform parent)
        {
            GameObject page = CreateTabPage(parent, "EconomyPage");
            RectTransform rt = page.GetComponent<RectTransform>();

            BloodlinesUIHelper.CreateNoticeHeader(rt, "EconHdr", "Treasury, Renown & Warhost", _theme, _white, _displayFont,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -32f), new Vector2(0f, 0f), 17);

            _economyInfoText = BloodlinesUIHelper.CreateText(rt, "EconInfo", "", 14, TextAnchor.UpperLeft,
                BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(6f, -138f), new Vector2(-6f, -40f),
                _bodyFont, FontStyle.Normal);

            // Button row 1
            BloodlinesUIHelper.CreateButton(rt, "Add1kUncia", "+1,000 Uncia", 14, _bodyFont, _btnGrey, _white, false,
                new Vector2(0f, 1f), new Vector2(0.49f, 1f), new Vector2(0f, -186f), new Vector2(0f, -148f),
                () => AddPlayerGold(1000f));

            BloodlinesUIHelper.CreateButton(rt, "Add10kUncia", "+10,000 Uncia", 14, _bodyFont, _btnRed, _white, true,
                new Vector2(0.51f, 1f), new Vector2(1f, 1f), new Vector2(0f, -186f), new Vector2(0f, -148f),
                () => AddPlayerGold(10000f));

            // Button row 2
            BloodlinesUIHelper.CreateButton(rt, "Add500Renown", "+500 Renown", 14, _bodyFont, _btnGrey, _white, false,
                new Vector2(0f, 1f), new Vector2(0.49f, 1f), new Vector2(0f, -234f), new Vector2(0f, -196f),
                () => AddPlayerRenown(500f));

            BloodlinesUIHelper.CreateButton(rt, "RefillWarhost", "Refill Warhost Supply & Morale", 13, _bodyFont, _btnGrey, _white, false,
                new Vector2(0.51f, 1f), new Vector2(1f, 1f), new Vector2(0f, -234f), new Vector2(0f, -196f),
                RefillPlayerWarhost);

            BloodlinesUIHelper.CreateText(rt, "EconNote",
                "Changes apply directly to the active player lord & warhost without altering campaign save schemas.",
                12, TextAnchor.UpperLeft, BloodlinesUIHelper.MutedGrey,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(6f, -296f), new Vector2(-6f, -248f),
                _bodyFont, FontStyle.Italic);

            return page;
        }

        private GameObject BuildTimeWorldTab(Transform parent)
        {
            GameObject page = CreateTabPage(parent, "TimeWorldPage");
            RectTransform rt = page.GetComponent<RectTransform>();

            BloodlinesUIHelper.CreateNoticeHeader(rt, "TimeHdr", "Calendar Fast-Forward", _theme, _white, _displayFont,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -32f), new Vector2(0f, 0f), 17);

            _timeInfoText = BloodlinesUIHelper.CreateText(rt, "TimeInfo", "", 14, TextAnchor.UpperLeft,
                BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(6f, -94f), new Vector2(-6f, -40f),
                _bodyFont, FontStyle.Normal);

            BloodlinesUIHelper.CreateButton(rt, "Skip1M", "Skip +1 Month", 13, _bodyFont, _btnGrey, _white, false,
                new Vector2(0f, 1f), new Vector2(0.32f, 1f), new Vector2(0f, -142f), new Vector2(0f, -104f),
                () => StartTimeSkip(DaysPerMonth, "1 Month"));

            BloodlinesUIHelper.CreateButton(rt, "Skip1Y", "Skip +1 Year", 13, _bodyFont, _btnGrey, _white, false,
                new Vector2(0.34f, 1f), new Vector2(0.66f, 1f), new Vector2(0f, -142f), new Vector2(0f, -104f),
                () => StartTimeSkip(DaysPerYear, "1 Year"));

            BloodlinesUIHelper.CreateButton(rt, "Skip5Y", "Skip +5 Years", 13, _bodyFont, _btnRed, _white, true,
                new Vector2(0.68f, 1f), new Vector2(1f, 1f), new Vector2(0f, -142f), new Vector2(0f, -104f),
                () => StartTimeSkip(DaysPerYear * 5, "5 Years"));

            _cancelSkipBtn = BloodlinesUIHelper.CreateButton(rt, "CancelSkip", "Stop Active Time Skip", 13, _bodyFont, _btnGrey, _white, false,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -186f), new Vector2(0f, -150f),
                StopTimeSkip);
            _cancelSkipBtn.button.interactable = false;

            BloodlinesUIHelper.CreateNoticeHeader(rt, "FogHdr", "Fog of War / Hard Shroud", _theme, _white, _displayFont,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -242f), new Vector2(0f, -210f), 17);

            _fogStatusText = BloodlinesUIHelper.CreateText(rt, "FogInfo", "", 13, TextAnchor.UpperLeft,
                BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(6f, -304f), new Vector2(-6f, -250f),
                _bodyFont, FontStyle.Normal);

            _fogToggleBtn = BloodlinesUIHelper.CreateButton(rt, "ToggleFog", "Reveal All Fog / Hard Shroud", 14, _bodyFont, _btnGrey, _white, false,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -352f), new Vector2(0f, -312f),
                ToggleFogReveal);

            return page;
        }

        private GameObject BuildCrisisAiTab(Transform parent)
        {
            GameObject page = CreateTabPage(parent, "CrisisAiPage");
            RectTransform rt = page.GetComponent<RectTransform>();

            BloodlinesUIHelper.CreateScrollView(rt, "CrisisScroll", 6f,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, out RectTransform content);

            // Section 1: Selected Fief Unrest / Revolt
            AddScrollHeader(content, "FiefHdr", "Selected Fief Crisis", 28f);
            _fiefInfoText = AddScrollText(content, "FiefInfo", "", 13, 46f, BloodlinesUIHelper.MainWhite);

            RectTransform fiefRow = AddScrollRow(content, "FiefBtnRow", 36f);
            BloodlinesUIHelper.CreateButton(fiefRow, "AddUnrestBtn", "+50 Unrest (-50 Loyalty)", 13, _bodyFont, _btnGrey, _white, false,
                new Vector2(0f, 0f), new Vector2(0.49f, 1f), Vector2.zero, Vector2.zero,
                AddUnrestToSelectedFief);
            BloodlinesUIHelper.CreateButton(fiefRow, "TriggerRevoltBtn", "Trigger Revolt", 13, _bodyFont, _btnRed, _white, true,
                new Vector2(0.51f, 0f), new Vector2(1f, 1f), Vector2.zero, Vector2.zero,
                TriggerRevoltOnSelectedFief);

            // Section 2: Grand Storyline Debug
            AddScrollHeader(content, "StoryHdr", "Grand Storyline Debug", 28f);
            _storyInfoText = AddScrollText(content, "StoryInfo", "", 12, 66f, BloodlinesUIHelper.MainWhite);

            RectTransform storyRow = AddScrollRow(content, "StoryBtnRow", 36f);
            BloodlinesUIHelper.CreateButton(storyRow, "AdvanceStoryBtn", "Advance Next Grand Storyline Beat", 13, _bodyFont, _btnRed, _white, true,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                AdvanceNextGrandStoryBeat);

            // Section 3: Kingdom AI Postures Peek
            AddScrollHeader(content, "AiHdr", "Peek Kingdom AI Postures (Debug Only)", 28f);
            _aiPosturesText = AddScrollText(content, "AiPostures", "", 12, 160f, BloodlinesUIHelper.MainWhite);

            return page;
        }

        private GameObject CreateTabPage(Transform parent, string name)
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

        private void AddScrollHeader(Transform content, string name, string title, float height)
        {
            RectTransform hdr = BloodlinesUIHelper.CreateNoticeHeader(content, name, title, _theme, _white, _displayFont,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, 16);
            LayoutElement le = hdr.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = height;
        }

        private Text AddScrollText(Transform content, string name, string text, int fontSize, float height, Color color)
        {
            Text t = BloodlinesUIHelper.CreateText(content, name, text, fontSize, TextAnchor.UpperLeft, color,
                Vector2.zero, Vector2.one, new Vector2(4f, 0f), new Vector2(-4f, 0f), _bodyFont, FontStyle.Normal);
            t.verticalOverflow = VerticalWrapMode.Overflow;
            LayoutElement le = t.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = height;
            return t;
        }

        private RectTransform AddScrollRow(Transform content, string name, float height)
        {
            GameObject row = new GameObject(name);
            row.transform.SetParent(content, false);
            RectTransform rt = row.AddComponent<RectTransform>();
            LayoutElement le = row.AddComponent<LayoutElement>();
            le.preferredHeight = height;
            return rt;
        }

        private void SelectTab(DevTab tab)
        {
            _activeTab = tab;
            int idx = (int)tab;
            for (int i = 0; i < _tabPages.Length; i++)
            {
                if (_tabPages[i] != null)
                    _tabPages[i].SetActive(i == idx);
                BloodlinesUIHelper.SetButtonActiveStyle(_tabButtons[i], _white, i == idx);
            }
            RefreshActiveView();
        }

        // =========================================================================
        // REFRESH READ-ONLY LABELS
        // =========================================================================

        private void RefreshActiveView()
        {
            CampaignState state = _manager != null ? _manager.State : null;
            if (state == null)
            {
                SetStatus("No active campaign loaded.");
                return;
            }

            if (_activeTab == DevTab.Economy)
                RefreshEconomyInfo(state);
            else if (_activeTab == DevTab.TimeWorld)
                RefreshTimeWorldInfo(state);
            else
                RefreshCrisisAiInfo(state);
        }

        private void RefreshEconomyInfo(CampaignState state)
        {
            if (_economyInfoText == null) return;
            LordState player = state.GetPlayerLord();
            if (player == null)
            {
                _economyInfoText.text = "No player lord found.";
                return;
            }

            float curSup = player.army != null ? player.army.supplies : 0f;
            float maxSup = player.army != null && player.army.maxSupplies > 0f ? player.army.maxSupplies : 100f;
            int morale = player.army != null ? player.army.morale : 0;
            int squads = player.army != null ? player.army.GetActiveSquadCount() : 0;

            _economyInfoText.text =
                $"Lord: <b>{player.name}</b> ({player.houseName})\n" +
                $"Treasury: <color=#EBBE57><b>{player.gold:N0} Uncia</b></color>   ·   Renown: <b>{player.renown:N0}</b>\n" +
                $"Warhost: <b>{squads}</b> active squads   ·   Supplies: <b>{curSup:0}/{maxSup:0}</b>   ·   Morale: <b>{morale}%</b>";
        }

        private void RefreshTimeWorldInfo(CampaignState state)
        {
            if (_timeInfoText != null)
            {
                string skipStr = _skipRoutine != null
                    ? $"\n<color=#EBBE57>Skipping: {_skipCompletedDays} / {_skipTargetDays} days...</color>"
                    : "\nSimulation idle for fast-forward.";
                _timeInfoText.text =
                    $"Date: <b>Year {state.year}, Month {state.month}, Day {state.day}</b>  (Total Day {state.totalDays}){skipStr}";
            }

            if (_cancelSkipBtn.button != null)
                _cancelSkipBtn.button.interactable = _skipRoutine != null;

            CampaignFeatureFlags flags = CampaignFeatureFlagsRegistry.Get(state);
            if (_fogStatusText != null)
            {
                string status = _fogBypassActive
                    ? "<color=#73DC80><b>REVEALED (Debug Override Active)</b></color>"
                    : (flags.enableFogOfWar ? "<b>Enabled (Normal Fog & Hard Shroud)</b>" : "Disabled in Options");
                _fogStatusText.text =
                    $"Current Fog State: {status}\n" +
                    "Save-safe: temporary override is automatically reverted during saves and menu exits.";
            }

            if (_fogToggleBtn.label != null)
            {
                _fogToggleBtn.label.text = _fogBypassActive
                    ? "Restore Fog of War / Hard Shroud"
                    : "Reveal All Fog / Hard Shroud";
            }
            BloodlinesUIHelper.SetButtonActiveStyle(_fogToggleBtn, _white, _fogBypassActive);
        }

        private void RefreshCrisisAiInfo(CampaignState state)
        {
            // 1. Selected Fief
            if (_fiefInfoText != null)
            {
                int fiefId = _manager != null ? _manager.SelectedFiefId : -1;
                FiefState fief = fiefId > 0 ? state.GetFief(fiefId) : null;
                if (fief == null)
                {
                    _fiefInfoText.text = "<i>No fief selected. Click a fief on the map to target unrest/revolt triggers.</i>";
                }
                else
                {
                    CongiaFiefDef def = _manager.World != null ? _manager.World.GetFief(fiefId) : null;
                    string fiefName = def != null ? def.DisplayName : $"Fief #{fiefId}";
                    KingdomState ownerK = state.GetKingdom(fief.ownerKingdomId);
                    string kName = ownerK != null ? ownerK.name : $"K#{fief.ownerKingdomId}";
                    _fiefInfoText.text =
                        $"Target: <b>{fiefName}</b> (#{fiefId})  ·  Owner: {kName}\n" +
                        $"Loyalty: <b>{fief.loyalty:0.0}</b> (riot < 15)  ·  Garrison: <b>{fief.garrisonStrength}/{fief.maxGarrison}</b>  ·  Prosperity: <b>{fief.prosperity:0.0}</b>";
                }
            }

            // 2. Grand Storyline Read-Only Info
            if (_storyInfoText != null)
            {
                GrandStoryState story = GrandStoryEngine.EnsureInitialized(state, _manager.World);
                if (story == null || story.activeStory == GrandStoryId.None)
                {
                    _storyInfoText.text = "Grand Storylines: <i>None initialized.</i>";
                }
                else
                {
                    string enabledTag = GrandStoryEngine.IsEnabled(state) ? "Enabled" : "Paused by Flag";
                    string revealedTag = story.isRevealed ? "Revealed" : $"Hidden (target Y{story.revealTargetYear})";
                    string endTag = story.isCompleted ? $"Completed ({GrandStoryEngine.GetEndingTitle(story.endingId)})" : "Active";
                    int pending = story.pendingEvents != null ? story.pendingEvents.Count : 0;
                    _storyInfoText.text =
                        $"Rolled Story: <color=#EBBE57><b>{story.activeStory}</b></color>  [{revealedTag} · {enabledTag}]\n" +
                        $"Era: <b>{story.currentEra}/4</b>  ·  Gen: <b>{story.generationCount}</b>  ·  Alignment: <b>{story.alignment}</b>  ·  Threat: <b>{story.crisisThreat:0}/100</b>\n" +
                        $"Status: <b>{endTag}</b>  ·  Pending Beats: <b>{pending}</b>  ·  Echoes: <b>{story.echoCount}</b>";
                }
            }

            // 3. Kingdom AI Postures Read-Only List
            if (_aiPosturesText != null)
            {
                var sb = new StringBuilder(512);
                KingdomAiWorldState aiWorld = KingdomAiRegistry.GetOrCreate(state);
                List<KingdomState> kingdoms = state.kingdoms;
                if (kingdoms == null || kingdoms.Count == 0)
                {
                    sb.Append("<i>No kingdoms present.</i>");
                }
                else
                {
                    for (int i = 0; i < kingdoms.Count; i++)
                    {
                        KingdomState k = kingdoms[i];
                        if (k == null) continue;
                        KingdomAiProfile prof = aiWorld != null ? aiWorld.GetProfile(k.id) : null;
                        string posture = prof != null ? prof.posture.ToString() : "Uninitialized";
                        int wars = state.GetActiveWarsForKingdom(k.id).Count;
                        string recTag = (prof != null && prof.inInsolvencyRecovery) ? " <color=#E86050>[INSOLVENT]</color>" : string.Empty;
                        sb.Append("• <b>").Append(k.name).Append("</b>  —  ")
                          .Append("<color=#EBBE57>").Append(posture).Append("</color>")
                          .Append("  |  Treasury: <b>").Append(k.treasury.ToString("N0")).Append("u</b>")
                          .Append("  |  Wars: <b>").Append(wars).Append("</b>")
                          .Append(recTag).Append('\n');
                    }
                }
                _aiPosturesText.text = sb.ToString();
            }
        }

        // =========================================================================
        // ACTIONS: ECONOMY & DYNASTY
        // =========================================================================

        private void AddPlayerGold(float amount)
        {
            CampaignState state = _manager != null ? _manager.State : null;
            LordState player = state != null ? state.GetPlayerLord() : null;
            if (player == null) return;

            player.gold += amount;
            _manager.HudUI?.RefreshNow();
            RefreshEconomyInfo(state);
            SetStatus($"+{amount:N0} Uncia granted (now {player.gold:N0}).");
        }

        private void AddPlayerRenown(float amount)
        {
            CampaignState state = _manager != null ? _manager.State : null;
            LordState player = state != null ? state.GetPlayerLord() : null;
            if (player == null) return;

            player.renown += amount;
            _manager.HudUI?.RefreshNow();
            RefreshEconomyInfo(state);
            SetStatus($"+{amount:N0} Renown granted (now {player.renown:N0}).");
        }

        private void RefillPlayerWarhost()
        {
            CampaignState state = _manager != null ? _manager.State : null;
            LordState player = state != null ? state.GetPlayerLord() : null;
            if (player == null || player.army == null)
            {
                SetStatus("No active player warhost to refill.");
                return;
            }

            if (player.army.maxSupplies <= 0f)
                player.army.maxSupplies = 100f;
            player.army.supplies = player.army.maxSupplies;
            player.army.morale = 100;

            _manager.HudUI?.RefreshNow();
            RefreshEconomyInfo(state);
            SetStatus($"Warhost refilled: Supplies {player.army.supplies:0}/{player.army.maxSupplies:0}, Morale 100%.");
        }

        // =========================================================================
        // ACTIONS: TIME & WORLD
        // =========================================================================

        private void StartTimeSkip(int days, string label)
        {
            if (_manager == null || _manager.Sim == null || _manager.State == null) return;
            StopTimeSkip();
            _skipTargetDays = days;
            _skipCompletedDays = 0;
            _skipRoutine = StartCoroutine(SkipDaysRoutine(days, label));
            RefreshTimeWorldInfo(_manager.State);
        }

        private void StopTimeSkip()
        {
            if (_skipRoutine != null)
            {
                StopCoroutine(_skipRoutine);
                _skipRoutine = null;
                SetStatus($"Time skip stopped at {_skipCompletedDays}/{_skipTargetDays} days.");
                if (_manager != null && _manager.State != null)
                    RefreshTimeWorldInfo(_manager.State);
            }
        }

        private IEnumerator SkipDaysRoutine(int totalDays, string label)
        {
            CampaignSimulation sim = _manager.Sim;
            bool wasPaused = sim.IsPaused;
            sim.SetPaused(true);

            while (_skipCompletedDays < totalDays)
            {
                if (_manager == null || _manager.Sim == null || _manager.State == null)
                    break;

                int batch = Mathf.Min(SkipDaysPerFrame, totalDays - _skipCompletedDays);
                for (int i = 0; i < batch; i++)
                {
                    sim.AdvanceOneDay();
                    _skipCompletedDays++;
                    if (_manager.State.hasActiveEncounter)
                    {
                        SetStatus($"Time skip paused at day {_skipCompletedDays}/{totalDays} (encounter triggered).");
                        _skipRoutine = null;
                        _manager.RefreshCampaignMapVisuals();
                        _manager.HudUI?.RefreshNow();
                        RefreshTimeWorldInfo(_manager.State);
                        yield break;
                    }
                }

                if (_isOpen && _activeTab == DevTab.TimeWorld)
                    RefreshTimeWorldInfo(_manager.State);

                yield return null;
            }

            _skipRoutine = null;
            if (!wasPaused)
                sim.SetPaused(false);

            if (_manager != null && _manager.State != null)
            {
                _manager.RefreshCampaignMapVisuals();
                _manager.HudUI?.RefreshNow();
                if (_isOpen) RefreshActiveView();
            }
            SetStatus($"Skipped +{label} ({_skipCompletedDays} days).");
        }

        private void ToggleFogReveal()
        {
            CampaignState state = _manager != null ? _manager.State : null;
            if (state == null) return;

            if (!_fogBypassActive)
            {
                CampaignFeatureFlags flags = CampaignFeatureFlagsRegistry.Get(state);
                _savedFogFlagValue = flags.enableFogOfWar;
                _fogOverrideState = state;
                _fogBypassActive = true;
                flags.enableFogOfWar = false;
                SetStatus("All Fog of War & Hard Shroud temporarily revealed (save-safe).");
            }
            else
            {
                RestoreFogOverride();
                SetStatus("Fog of War & Hard Shroud restored.");
            }

            _manager.MapRenderer?.MarkDirty();
            _manager.RefreshCampaignMapVisuals();
            RefreshTimeWorldInfo(state);
        }

        private void RestoreFogOverride()
        {
            if (!_fogBypassActive) return;
            if (_fogOverrideState != null)
            {
                CampaignFeatureFlags flags = CampaignFeatureFlagsRegistry.Get(_fogOverrideState);
                flags.enableFogOfWar = _savedFogFlagValue;
            }
            _fogBypassActive = false;
            _fogOverrideState = null;
            _manager?.MapRenderer?.MarkDirty();
        }

        // =========================================================================
        // ACTIONS: CRISIS, STORYLINES & AI
        // =========================================================================

        private void AddUnrestToSelectedFief()
        {
            CampaignState state = _manager != null ? _manager.State : null;
            if (state == null) return;
            int fiefId = _manager.SelectedFiefId;
            FiefState fief = fiefId > 0 ? state.GetFief(fiefId) : null;
            if (fief == null)
            {
                SetStatus("Select a fief on the map first.");
                return;
            }

            fief.loyalty = Mathf.Clamp(fief.loyalty - 50f, 0f, 100f);
            CongiaFiefDef def = _manager.World != null ? _manager.World.GetFief(fiefId) : null;
            string fname = def != null ? def.DisplayName : $"Fief #{fiefId}";

            _manager.FiefPanel?.ShowFief(fiefId);
            _manager.RefreshCampaignMapVisuals();
            _manager.HudUI?.RefreshNow();
            RefreshCrisisAiInfo(state);
            SetStatus($"+50 Unrest applied to {fname} (Loyalty now {fief.loyalty:0.0}).");
        }

        private void TriggerRevoltOnSelectedFief()
        {
            CampaignState state = _manager != null ? _manager.State : null;
            if (state == null) return;
            int fiefId = _manager.SelectedFiefId;
            FiefState fief = fiefId > 0 ? state.GetFief(fiefId) : null;
            if (fief == null)
            {
                SetStatus("Select a fief on the map first.");
                return;
            }

            CongiaFiefDef def = _manager.World != null ? _manager.World.GetFief(fiefId) : null;
            string fname = def != null ? def.DisplayName : $"Fief #{fiefId}";

            // Mirror FiefGovernanceSystem.MonthlyTick tax-riot revolt resolution immediately
            int garrisonLoss = Math.Max(15, fief.garrisonStrength / 4);
            fief.garrisonStrength = Math.Max(10, fief.garrisonStrength - garrisonLoss);
            fief.prosperity = Math.Max(5f, fief.prosperity - 6f);
            fief.loyalty = 30f;

            state.AddLog(
                "Unrest",
                $"[DevTools] Revolt erupted in {fname}! Garrison lost {garrisonLoss} men; loyalty reset to 30.",
                fiefId);

            _manager.FiefPanel?.ShowFief(fiefId);
            _manager.RefreshCampaignMapVisuals();
            _manager.HudUI?.RefreshNow();
            RefreshCrisisAiInfo(state);
            SetStatus($"Revolt triggered in {fname}: -{garrisonLoss} garrison, -6 prosperity.");
        }

        private void AdvanceNextGrandStoryBeat()
        {
            if (_manager == null || _manager.Sim == null || _manager.State == null) return;
            CampaignState state = _manager.State;
            GrandStoryState story = GrandStoryEngine.EnsureInitialized(state, _manager.World);
            if (story == null || story.activeStory == GrandStoryId.None)
            {
                SetStatus("No Grand Storyline initialized.");
                return;
            }
            if (story.isCompleted)
            {
                SetStatus($"Storyline already completed: {GrandStoryEngine.GetEndingTitle(story.endingId)}.");
                return;
            }
            if (!GrandStoryEngine.IsEnabled(state))
            {
                SetStatus("Grand Storylines are currently disabled by feature flags.");
                return;
            }

            if (story.pendingEvents != null && story.pendingEvents.Count > 0)
            {
                _manager.OpenPendingGrandStory();
                SetStatus("Opened already-pending Grand Storyline beat.");
                RefreshCrisisAiInfo(state);
                return;
            }

            // Force target year to current year so DailyTick emits the next era beat cleanly without advancing calendar
            if (!story.isRevealed)
            {
                story.revealTargetYear = state.year;
            }
            else if (story.currentEra == 1)
            {
                if (story.era1CompletedDay <= 0) story.era1CompletedDay = Math.Max(1, state.totalDays);
                story.era2TargetYear = state.year;
            }
            else if (story.currentEra == 2)
            {
                if (story.era2CompletedDay <= 0) story.era2CompletedDay = Math.Max(1, state.totalDays);
                story.era3TargetYear = state.year;
            }
            else if (story.currentEra == 3)
            {
                if (story.era3CompletedDay <= 0) story.era3CompletedDay = Math.Max(1, state.totalDays);
                story.era4TargetYear = state.year;
            }
            else
            {
                // Era 4 active -> trigger next echo beat immediately
                story.nextEchoEarliestDay = state.totalDays;
            }

            bool queued = false;
            GrandStoryEngine.DailyTick(
                state,
                _manager.World,
                _manager.Sim.Rng,
                ev => { if (ev != null) queued = true; },
                null);

            if (queued)
            {
                _manager.OpenPendingGrandStory();
                SetStatus($"Advanced Grand Storyline ({story.activeStory}) to Era {story.currentEra}.");
            }
            else
            {
                SetStatus($"No new beat queued for {story.activeStory} (Era {story.currentEra}).");
            }

            _manager.HudUI?.RefreshNow();
            RefreshCrisisAiInfo(state);
        }

        private void SetStatus(string msg)
        {
            if (_statusBannerText != null)
                _statusBannerText.text = msg;
        }
    }
}
