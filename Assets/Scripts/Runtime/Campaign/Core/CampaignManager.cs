using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace WarGame.Campaign
{
    /// <summary>
    /// Top-level Unity MonoBehaviour orchestrating the Congia Grand Strategy Campaign:
    /// owns CampaignSimulation, WorldMapRenderer, WorldMapCameraController, CampaignSaveStore,
    /// BattleManager transitions, and all 7 Bloodlines Campaign UI screens.
    /// </summary>
    public partial class CampaignManager : MonoBehaviour
    {
        public static CampaignManager Instance { get; private set; }

        public CongiaWorldBlueprint World { get; private set; }
        public CongiaTerrainGrid TerrainGrid { get; private set; }
        public CampaignSimulation Sim { get; private set; }
        public CampaignState State => Sim?.State;
        public CampaignSaveStore SaveStore { get; private set; }
        public WorldMapRenderer MapRenderer { get; private set; }
        public WorldMapCameraController MapCamera { get; private set; }
        public BloodlinesUITheme Theme { get; private set; }

        public CampaignMapView ActiveView { get; private set; } = CampaignMapView.Campaign;
        public MapMode ActiveMapMode { get; private set; } = MapMode.Political;
        public int SelectedEconomyGoodId { get; private set; } = -1;
        public int SelectedFiefId { get; private set; } = -1;
        public int HoveredFiefId { get; private set; } = -1;
        public CampaignBattleResult LastAutoResolveResult { get; private set; }

        private readonly Dictionary<CampaignMapView, MapMode> _lastModeByView = new Dictionary<CampaignMapView, MapMode>
        {
            { CampaignMapView.Campaign, MapMode.Political },
            { CampaignMapView.Politics, MapMode.Diplomacy },
            { CampaignMapView.Economy, MapMode.TradeProsperity }
        };

        public CampaignSetupUI SetupUI { get; private set; }
        public CampaignHUD HudUI { get; private set; }
        public FiefInspectorPanel FiefPanel { get; private set; }
        public PoliticsCouncilUI PoliticsUI { get; private set; }
        public DiplomacyTradeUI DiplomacyUI { get; private set; }
        public WarhostRecruitmentUI WarhostUI { get; private set; }
        public BattleEncounterModal EncounterModal { get; private set; }
        public EconomyLedgerUI EconomyUI { get; private set; }
        public TreasuryFiscalUI TreasuryUI { get; private set; }
        public DynastyCourtUI DynastyUI { get; private set; }
        public TournamentMiniGameUI TournamentMiniGame { get; private set; }
        public CharacterCreationUI CharacterCreation { get; private set; }
        public CharacterSheetUI CharacterSheet { get; private set; }
        public LegacySummaryUI LegacySummary { get; private set; }
        public CampaignActionRouter ActionRouter { get; private set; }
        public ActionAlertsDropdownUI AlertsUI { get; private set; }
        public HoverTooltipUI TooltipUI { get; private set; }
        public GlossaryModalUI GlossaryUI { get; private set; }
        public DevToolsOverlayUI DevToolsUI { get; private set; }
        public WorldMapMarchPreviewPill MarchPreviewPill { get; private set; }

        private BattleHUD _battleHud;
        private CampaignBattleContext _activeTacticalBattleCtx;
        private BattlePhase _lastObservedPhase = (BattlePhase)(-1);
        private bool _isInitialized;
        private bool _mapRefreshNeeded;
        private bool _armyVisualRefreshNeeded;
        private int _lastPlayerArmyFiefId = -1;

        private readonly List<ArmyWaypoint> _hoverWaypointBuffer = new List<ArmyWaypoint>(48);
        private float _lastHoverPathTime = -10f;
        private Vector2 _lastHoverPathPos;
        private const float HoverPathThrottleSeconds = 0.08f;

        private static readonly Color ToastGold = new Color(0.95f, 0.82f, 0.36f, 1f);
        private static readonly Color ToastRed = new Color(0.92f, 0.32f, 0.26f, 1f);
        private static readonly Color ToastGreen = new Color(0.45f, 0.86f, 0.50f, 1f);

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;

            if (Sim != null)
            {
                Sim.OnStateChanged -= HandleSimStateChanged;
                Sim.OnArmiesMoved -= HandleArmiesMoved;
                Sim.OnEncounterTriggered -= HandleEncounterTriggered;
                Sim.OnUrgentNotification -= HandleUrgentNotification;
                Sim.OnPlayerDiedNatural -= HandlePlayerDiedNatural;
                Sim.OnGrandStoryEventQueued -= HandleGrandStoryEventQueued;
            }

            GameSettingsStore.OnSettingsChanged -= HandleGameSettingsChanged;

            if (MapCamera != null)
            {
                MapCamera.ArmyPickerCallback = null;
                MapCamera.OnFiefHovered -= HandleFiefHovered;
                MapCamera.OnFiefClicked -= HandleFiefClicked;
                MapCamera.OnWorldRightClicked -= HandleWorldRightClicked;
                MapCamera.OnMouseWorldMoved -= HandleMouseWorldMoved;
                MapCamera.OnPauseToggleRequested -= HandlePauseToggleRequested;
                MapCamera.OnSpeedRequested -= HandleSpeedRequested;
                MapCamera.OnViewRequested -= SetMapView;
                MapCamera.OnFocusPlayerArmyRequested -= FocusOnPlayerArmy;
            }
        }

        public void Initialize(Transform canvasRoot, BloodlinesUITheme theme, BattleHUD battleHud)
        {
            if (_isInitialized) return;

            Instance = this;
            Theme = theme;
            _battleHud = battleHud;

            // 1. Load static Congia world blueprint
            World = CongiaWorldBlueprint.LoadFromResources();
            if (World == null)
            {
                string fallbackPath = Path.Combine(Application.dataPath, "Resources", "WorldMap", "congia_world.json");
                World = CongiaWorldBlueprint.LoadFromFile(fallbackPath);
            }

            if (World == null)
            {
                Debug.LogError("[CampaignManager] Failed to load Assets/Resources/WorldMap/congia_world.json!");
                World = new CongiaWorldBlueprint();
                World.BuildLookupCache();
            }

            // 1b. Load 640x322 terrain grid & port sea-lane graph (optional graceful fallback if missing)
            TerrainGrid = CongiaTerrainGrid.LoadFromResources();
            if (TerrainGrid == null)
            {
                string gridFallbackPath = Path.Combine(Application.dataPath, "Resources", "WorldMap", "congia_terrain_grid.bytes");
                TerrainGrid = CongiaTerrainGrid.LoadFromFile(gridFallbackPath);
            }

            // 2. Initialize SaveStore & pure-C# CampaignSimulation
            SaveStore = new CampaignSaveStore();
            Sim = new CampaignSimulation(World, SaveStore, TerrainGrid);
            Sim.OnStateChanged += HandleSimStateChanged;
            Sim.OnArmiesMoved += HandleArmiesMoved;
            Sim.OnEncounterTriggered += HandleEncounterTriggered;
            Sim.OnUrgentNotification += HandleUrgentNotification;
            Sim.OnPlayerDiedNatural += HandlePlayerDiedNatural;
            Sim.OnGrandStoryEventQueued += HandleGrandStoryEventQueued;

            // 3. Initialize GPU WorldMapRenderer & WorldMapCameraController
            MapRenderer = gameObject.AddComponent<WorldMapRenderer>();
            MapRenderer.Initialize(World, theme);
            MapRenderer.SetVisible(false);

            MapCamera = gameObject.AddComponent<WorldMapCameraController>();
            MapCamera.Initialize(World, MapRenderer);
            MapCamera.ArmyPickerCallback = pos => MapRenderer != null ? MapRenderer.TryPickArmyAtWorldPos(State, pos) : -1;
            MapCamera.OnFiefHovered += HandleFiefHovered;
            MapCamera.OnFiefClicked += HandleFiefClicked;
            MapCamera.OnWorldRightClicked += HandleWorldRightClicked;
            MapCamera.OnMouseWorldMoved += HandleMouseWorldMoved;
            MapCamera.OnPauseToggleRequested += HandlePauseToggleRequested;
            MapCamera.OnSpeedRequested += HandleSpeedRequested;
            MapCamera.OnViewRequested += SetMapView;
            MapCamera.OnFocusPlayerArmyRequested += FocusOnPlayerArmy;

            // 4. Build all Bloodlines Campaign UI screens on the shared BattleCanvas (layered back-to-front)
            HudUI = gameObject.AddComponent<CampaignHUD>();
            HudUI.Initialize(canvasRoot, theme, this);

            FiefPanel = gameObject.AddComponent<FiefInspectorPanel>();
            FiefPanel.Initialize(canvasRoot, theme, this);

            SetupUI = gameObject.AddComponent<CampaignSetupUI>();
            SetupUI.Initialize(canvasRoot, theme, this);

            CharacterCreation = gameObject.AddComponent<CharacterCreationUI>();
            CharacterCreation.Initialize(canvasRoot, theme, this);

            PoliticsUI = gameObject.AddComponent<PoliticsCouncilUI>();
            PoliticsUI.Initialize(canvasRoot, theme, this);

            DiplomacyUI = gameObject.AddComponent<DiplomacyTradeUI>();
            DiplomacyUI.Initialize(canvasRoot, theme, this);

            WarhostUI = gameObject.AddComponent<WarhostRecruitmentUI>();
            WarhostUI.Initialize(canvasRoot, theme, this);

            EncounterModal = gameObject.AddComponent<BattleEncounterModal>();
            EncounterModal.Initialize(canvasRoot, theme, this);

            EconomyUI = gameObject.AddComponent<EconomyLedgerUI>();
            EconomyUI.Initialize(canvasRoot, theme, this);

            TreasuryUI = gameObject.AddComponent<TreasuryFiscalUI>();
            TreasuryUI.Initialize(canvasRoot, theme, this);

            DynastyUI = gameObject.AddComponent<DynastyCourtUI>();
            DynastyUI.Initialize(canvasRoot, theme, this);

            TournamentMiniGame = gameObject.AddComponent<TournamentMiniGameUI>();
            TournamentMiniGame.Initialize(canvasRoot, theme, this);

            CharacterSheet = gameObject.AddComponent<CharacterSheetUI>();
            CharacterSheet.Initialize(canvasRoot, theme, this);

            LegacySummary = gameObject.AddComponent<LegacySummaryUI>();
            LegacySummary.Initialize(canvasRoot, theme, this);

            ActionRouter = new CampaignActionRouter(this);

            AlertsUI = gameObject.AddComponent<ActionAlertsDropdownUI>();
            AlertsUI.Initialize(canvasRoot, theme, this);

            InitializeQuestUI(canvasRoot, theme);
            InitializeGrandStoryUI(canvasRoot, theme);

            MarchPreviewPill = gameObject.AddComponent<WorldMapMarchPreviewPill>();
            MarchPreviewPill.Initialize(canvasRoot, theme);

            GlossaryUI = gameObject.AddComponent<GlossaryModalUI>();
            GlossaryUI.Initialize(canvasRoot, theme);

            TooltipUI = gameObject.AddComponent<HoverTooltipUI>();
            TooltipUI.Initialize(canvasRoot, theme);

            InitializeQuickSearchUI(canvasRoot, theme);

            DevToolsUI = gameObject.AddComponent<DevToolsOverlayUI>();
            DevToolsUI.Initialize(canvasRoot, theme, this);

            GameSettingsStore.OnSettingsChanged += HandleGameSettingsChanged;
            ApplySettingsToCampaign(GameSettingsStore.Current, refreshVisuals: false);

            _isInitialized = true;
        }

        private void Update()
        {
            if (!_isInitialized) return;

            BattleManager bm = BattleManager.Instance;
            if (bm == null) return;

            BattlePhase phase = bm.Phase;
            bool isSetup = phase == BattlePhase.CampaignSetup;
            bool isMap = phase == BattlePhase.CampaignMap;
            bool showWorldMap = isSetup || isMap;

            if (phase != _lastObservedPhase)
            {
                OnPhaseTransition(_lastObservedPhase, phase);
                _lastObservedPhase = phase;
            }

            if (MapRenderer != null && MapRenderer.IsVisible != showWorldMap)
            {
                MapRenderer.SetVisible(showWorldMap);
            }

            if (isSetup)
            {
                if (_mapRefreshNeeded)
                {
                    RefreshSetupMapVisuals();
                    _mapRefreshNeeded = false;
                }
                return;
            }

            if (!isMap || Sim == null || State == null)
                return;

            // Developer Tools / Debug Overlay (F12) — guarded against active InputField typing
            if (DevToolsUI != null && DevToolsOverlayUI.RuntimeEnabled &&
                !CampaignInputGuard.IsTypingInInputField() && Input.GetKeyDown(KeyCode.F12))
            {
                DevToolsUI.Toggle();
            }

            // Escape precedence: InputField/ModalEsc -> DevTools -> OptionsMenu -> QuickSearch -> Glossary -> AlertsDropdown -> EncounterModal -> TournamentMiniGame -> SaveModal -> PauseMenu -> Drawers -> Open PauseMenu
            bool escConsumedThisFrame = QuickSearchOverlayUI.LastEscHandledFrame == Time.frameCount ||
                                        SaveSlotModalUI.LastEscHandledFrame == Time.frameCount;
            if (!escConsumedThisFrame && !CampaignInputGuard.IsTypingInInputField() && Input.GetKeyDown(KeyCode.Escape))
            {
                if (DevToolsOverlayUI.IsOpen)
                {
                    DevToolsUI.Close();
                }
                else if (OptionsMenuUI.IsOpen)
                {
                    OptionsMenuUI.Instance.Close();
                }
                else if (QuickSearchOverlayUI.IsOpen)
                {
                    QuickSearchOverlayUI.Instance.Close();
                }
                else if (GlossaryUI != null && GlossaryUI.IsOpen)
                {
                    GlossaryUI.Close();
                }
                else if (AlertsUI != null && AlertsUI.IsOpen)
                {
                    AlertsUI.Close();
                }
                else if (EncounterModal != null && EncounterModal.IsOpen)
                {
                    // Decision required — ignore Escape
                }
                else if (TournamentMiniGame != null && TournamentMiniGame.IsOpen)
                {
                    TournamentMiniGame.Close();
                }
                else if (HudUI != null && HudUI.IsSaveModalOpen)
                {
                    HudUI.CloseSaveModal();
                }
                else if (HudUI != null && HudUI.IsPauseMenuOpen)
                {
                    HudUI.ClosePauseMenu();
                }
                else if ((PoliticsUI != null && PoliticsUI.IsOpen) ||
                         (DiplomacyUI != null && DiplomacyUI.IsOpen) ||
                         (WarhostUI != null && WarhostUI.IsOpen) ||
                         (EconomyUI != null && EconomyUI.IsOpen) ||
                         (TreasuryUI != null && TreasuryUI.IsOpen) ||
                         (DynastyUI != null && DynastyUI.IsOpen) ||
                         (CharacterSheet != null && CharacterSheet.IsOpen) ||
                         (QuestJournal != null && QuestJournal.IsOpen) ||
                         (GrandStoryModal != null && GrandStoryModal.IsOpen) ||
                         (FiefPanel != null && FiefPanel.IsOpen))
                {
                    CloseAllModals();
                }
                else
                {
                    HudUI?.OpenPauseMenu();
                }
            }

            HandleQuickSearchHotkeyInput();
            HandleQuestHotkeyInput();
            FlushQueuedPopupsIfReady();

            // Advance real-time simulation clock when not blocked by an encounter, pause menu, or options/search/save modal
            float dt = Time.unscaledDeltaTime;
            bool uiBlocking = (EncounterModal != null && EncounterModal.IsOpen) ||
                              (GrandStoryModal != null && GrandStoryModal.IsOpen) ||
                              State.hasActiveEncounter ||
                              OptionsMenuUI.IsOpen ||
                              QuickSearchOverlayUI.IsOpen ||
                              SaveSlotModalUI.IsOpen ||
                              (HudUI != null && HudUI.IsPauseMenuOpen);
            if (!uiBlocking)
            {
                Sim.TickRealTime(dt);
            }

            if (_mapRefreshNeeded)
            {
                RefreshCampaignMapVisuals();
                _mapRefreshNeeded = false;
            }

            // Smooth 60 FPS army/ship transforms, stride/wave bob, dust/wake trails, and active march curve
            if (MapRenderer != null)
            {
                MapRenderer.RefreshArmyTransformsFast(State, _armyVisualRefreshNeeded ? dt : dt);
                if (_armyVisualRefreshNeeded)
                {
                    _armyVisualRefreshNeeded = false;
                    LordState p = State.GetPlayerLord();
                    if (p != null && p.army != null && p.army.currentFiefId != _lastPlayerArmyFiefId)
                    {
                        _lastPlayerArmyFiefId = p.army.currentFiefId;
                        HudUI?.RefreshNow();
                    }
                }
            }
        }

        private void OnPhaseTransition(BattlePhase from, BattlePhase to)
        {
            if (to == BattlePhase.CampaignSetup)
            {
                MapRenderer?.SetVisible(true);
                MapRenderer?.ClearHoveredPathPreview();
                MarchPreviewPill?.Hide();
                TooltipUI?.HideImmediate();
                _mapRefreshNeeded = true;
            }
            else if (to == BattlePhase.CampaignMap)
            {
                MapRenderer?.SetVisible(true);
                _mapRefreshNeeded = true;
                HudUI?.RefreshNow();
            }
            else
            {
                MapRenderer?.SetVisible(false);
                MapRenderer?.ClearHoveredPathPreview();
                MarchPreviewPill?.Hide();
                TooltipUI?.HideImmediate();
                if (SetupUI != null && SetupUI.IsOpen) SetupUI.Close();
                if (CharacterCreation != null && CharacterCreation.IsOpen) CharacterCreation.Close();
                if (LegacySummary != null && LegacySummary.IsOpen) LegacySummary.Close();
                if (to != BattlePhase.SkillTree)
                {
                    CloseAllModals();
                    if (EncounterModal != null && EncounterModal.IsOpen) EncounterModal.Hide();
                }
            }
        }

        // ----------------------------------------------------------------
        // Campaign Entry, Save/Load & Main Menu Flow
        // ----------------------------------------------------------------

        public void OpenCampaignSetup(bool showLoadTab = false)
        {
            Sim?.SetPaused(true);
            CloseAllModals();
            if (EncounterModal != null && EncounterModal.IsOpen) EncounterModal.Hide();

            SelectedFiefId = -1;
            HoveredFiefId = -1;
            ActiveMapMode = MapMode.Political;

            BattleManager.Instance?.SetCampaignPhase(BattlePhase.CampaignSetup);
            MapRenderer?.SetVisible(true);
            MapCamera?.ResetOverview();

            SetupUI?.Open(showLoadTab);
            RefreshSetupMapVisuals();
        }

        public void ContinueLatestCampaign()
        {
            if (SaveStore == null) return;

            SaveSlotMetadata latest = SaveStore.GetLatestValidSave();
            if (latest != null && LoadCampaignSlot(latest.slotId))
                return;

            List<SaveSlotMetadata> all = SaveStore.ListAllSlotMetadata();
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i] == null || all[i].isCorrupt) continue;
                if (LoadCampaignSlot(all[i].slotId))
                    return;
            }

            if (SaveSlotModalUI.Instance != null)
                SaveSlotModalUI.Instance.OpenLoadMode();
            else
                OpenCampaignSetup(showLoadTab: true);
        }

        public bool HasAnySavedCampaign()
        {
            return HasAnyValidSavedCampaign();
        }

        public void LaunchNewCampaign(
            int kingdomId,
            int startingFiefId,
            string lordName,
            string houseName,
            string bannerHex,
            CharacterCreationRequest playerCharacter = null,
            bool? guidedQuestsEnabled = null)
        {
            if (Sim == null) return;

            int seed = (Guid.NewGuid().GetHashCode() & 0x7FFFFFFF) % 8999999 + 100000;
            bool questsOn = guidedQuestsEnabled.HasValue ? guidedQuestsEnabled.Value : GameSettingsStore.Current.guidedQuestsEnabled;
            Sim.StartNewCampaign(kingdomId, startingFiefId, lordName, houseName, bannerHex, seed, playerCharacter, questsOn);
            ApplySettingsToCampaign(GameSettingsStore.Current, refreshVisuals: false);

            SetupUI?.Close();
            CharacterCreation?.Close();
            LegacySummary?.Close();
            CleanupTutorialOverlay();
            CloseAllModals();
            if (EncounterModal != null && EncounterModal.IsOpen) EncounterModal.Hide();

            ActiveMapMode = MapMode.Political;
            SelectedFiefId = -1;
            HoveredFiefId = -1;

            BattleManager.Instance?.SetCampaignPhase(BattlePhase.CampaignMap);
            MapRenderer?.SetVisible(true);
            RefreshCampaignMapVisuals();
            FocusOnPlayerArmy();

            SaveAutosave();
            HudUI?.RefreshNow();
            RefreshQuestUI();
            HudUI?.ShowToast($"Campaign begun! Space to unpause, RMB to march.", ToastGold);
        }

        public bool LoadCampaignSlot(string slotName)
        {
            if (SaveStore == null || Sim == null) return false;

            CampaignState loaded = SaveStore.LoadSlot(slotName);
            if (loaded == null)
            {
                HudUI?.ShowToast($"Failed to load save '{slotName}'.", ToastRed);
                return false;
            }

            if (!Sim.LoadCampaignState(loaded))
                return false;

            ApplySettingsToCampaign(GameSettingsStore.Current, refreshVisuals: false, syncFeatureFlags: false);
            GameSettingsStore.Current.CopyFeatureFlagsFrom(CampaignFeatureFlagsRegistry.Get(loaded));

            SetupUI?.Close();
            CharacterCreation?.Close();
            LegacySummary?.Close();
            CloseAllModals();
            if (EncounterModal != null && EncounterModal.IsOpen) EncounterModal.Hide();

            ActiveMapMode = MapMode.Political;
            SelectedFiefId = -1;
            HoveredFiefId = -1;

            BattleManager.Instance?.SetCampaignPhase(BattlePhase.CampaignMap);
            MapRenderer?.SetVisible(true);
            RefreshCampaignMapVisuals();
            FocusOnPlayerArmy();
            HudUI?.RefreshNow();
            RefreshQuestUI();

            // Resume any unresolved encounter stored in the save
            if (State != null && State.hasActiveEncounter && State.activeEncounter != null && !State.activeEncounter.resolved)
            {
                CampaignBattleContext ctx = Sim.BuildActiveEncounterContext();
                if (ctx != null)
                    EncounterModal?.ShowEncounter(ctx);
            }

            HudUI?.ShowToast($"Loaded campaign '{loaded.saveName}'.", ToastGreen);
            return true;
        }

        public bool SaveCampaignSlot(string slotName)
        {
            if (SaveStore == null || State == null) return false;

            bool fogGuard = DevToolsUI != null && DevToolsUI.BeginSaveSafeFogGuard(State);
            bool ok = SaveStore.SaveSlot(slotName, State);
            if (fogGuard) DevToolsUI.EndSaveSafeFogGuard(State, true);

            if (ok)
                HudUI?.ShowToast($"Saved campaign to '{CampaignSaveStore.SanitizeSlotName(slotName)}'.", ToastGreen);
            else
                HudUI?.ShowToast($"Failed to save campaign slot '{slotName}'.", ToastRed);
            return ok;
        }

        public void SaveAutosave()
        {
            if (SaveStore == null || State == null || IsTutorialRun) return;
            bool fogGuard = DevToolsUI != null && DevToolsUI.BeginSaveSafeFogGuard(State);
            SaveStore.SaveAutosave(State);
            if (fogGuard) DevToolsUI.EndSaveSafeFogGuard(State, true);
        }

        public void ReturnToMainMenu()
        {
            if (State != null && !IsTutorialRun)
                SaveAutosave();

            CleanupTutorialOverlay();
            DevToolsUI?.ResetSessionOverrides();
            DevToolsUI?.Close();
            Sim?.SetPaused(true);
            SetupUI?.Close();
            CharacterCreation?.Close();
            LegacySummary?.Close();
            CloseAllModals();
            if (EncounterModal != null && EncounterModal.IsOpen) EncounterModal.Hide();

            MapRenderer?.ClearHoveredPathPreview();
            MapRenderer?.SetVisible(false);

            BattleManager.Instance?.OpenMainMenu();
        }

        // ----------------------------------------------------------------
        // Map Modes, Selection, Camera Focus & Army Commands
        // ----------------------------------------------------------------

        public void SetMapView(CampaignMapView view)
        {
            ActiveView = view;
            if (!_lastModeByView.TryGetValue(view, out MapMode mode))
            {
                mode = CampaignEnumHelpers.GetDefaultMapModeForView(view);
                _lastModeByView[view] = mode;
            }
            ActiveMapMode = mode;
            _mapRefreshNeeded = true;
            RefreshCampaignMapVisuals();
            HudUI?.RefreshNow();
            RecordQuestMapView(view);
            NotifyTutorialMapViewChanged(view);
        }

        public void SetMapMode(MapMode mode)
        {
            ActiveMapMode = mode;
            ActiveView = CampaignEnumHelpers.GetViewForMapMode(mode);
            _lastModeByView[ActiveView] = mode;
            _mapRefreshNeeded = true;
            RefreshCampaignMapVisuals();
            HudUI?.RefreshNow();
            RecordQuestMapView(ActiveView);
            NotifyTutorialMapViewChanged(ActiveView);
        }

        public void SetSelectedEconomyGood(int goodId)
        {
            SelectedEconomyGoodId = goodId;
            _mapRefreshNeeded = true;
            RefreshCampaignMapVisuals();
            HudUI?.RefreshNow();
            NotifyTutorialEconomyGoodSelected();
        }

        public void SelectFief(int fiefId, bool focusCamera = false)
        {
            if (fiefId <= 0 || World == null || World.GetFief(fiefId) == null)
            {
                SelectedFiefId = -1;
                FiefPanel?.Hide();
                _mapRefreshNeeded = true;
                return;
            }

            SelectedFiefId = fiefId;
            FiefPanel?.ShowFief(fiefId);
            NotifyTutorialFiefSelected(fiefId);

            if (focusCamera)
                FocusOnFief(fiefId);

            _mapRefreshNeeded = true;
            RefreshCampaignMapVisuals();
        }

        public void FocusOnPlayerArmy()
        {
            if (MapCamera == null || State == null) return;
            LordState player = State.GetPlayerLord();
            if (player == null || player.army == null) return;

            if (player.army.worldX > 0.01f || player.army.worldY > 0.01f)
                MapCamera.FocusOnWorldPos(new Vector2(player.army.worldX, player.army.worldY), 22f);
            else if (player.army.currentFiefId > 0)
                MapCamera.FocusOnFief(player.army.currentFiefId, 22f);
        }

        public void FocusOnFief(int fiefId)
        {
            if (fiefId > 0)
                MapCamera?.FocusOnFief(fiefId, 22f);
        }

        public void FocusOnKingdom(int kingdomId)
        {
            if (kingdomId > 0)
                MapCamera?.FocusOnKingdom(kingdomId);
        }

        public void OrderPlayerArmyToFief(int targetFiefId)
        {
            if (State == null || World == null || targetFiefId <= 0) return;

            CongiaFiefDef fDef = World.GetFief(targetFiefId);
            if (fDef != null && Sim != null)
            {
                OrderPlayerArmyToWorldPos(new Vector2(fDef.worldX, fDef.worldY), targetFiefId, -1);
                return;
            }

            bool ok = CampaignArmySystem.OrderArmyMove(State, World, State.playerLordId, targetFiefId, out string reason);
            if (ok)
            {
                MapRenderer?.ClearHoveredPathPreview();
                NotifyStateChanged(reason);
            }
            else if (!string.IsNullOrEmpty(reason))
            {
                HudUI?.ShowToast(reason, ToastRed);
            }
        }

        public void OrderPlayerArmyToWorldPos(Vector2 worldPos, int clickedFiefId, int clickedArmyLordId)
        {
            if (State == null || Sim == null) return;

            bool ok = Sim.OrderPlayerArmyToWorldPos(worldPos.x, worldPos.y, clickedFiefId, clickedArmyLordId, out string reason);
            if (ok)
            {
                MapRenderer?.ClearHoveredPathPreview();
                MapRenderer?.RefreshArmyTransformsFast(State, 0f);
                NotifyStateChanged(reason);
                NotifyTutorialArmyOrdered(clickedFiefId);
            }
            else if (!string.IsNullOrEmpty(reason))
            {
                HudUI?.ShowToast(reason, ToastRed);
            }
        }

        public void TriggerPlayerSiegeAssault(int fiefId)
        {
            if (State == null || Sim == null) return;

            bool ok = CampaignArmySystem.TriggerSiegeAssault(State, State.playerLordId, fiefId, out PendingEncounter enc, out string reason);
            if (!ok || enc == null)
            {
                if (!string.IsNullOrEmpty(reason))
                    HudUI?.ShowToast(reason, ToastRed);
                return;
            }

            Sim.SetPaused(true);
            State.hasActiveEncounter = true;
            State.activeEncounter = enc;

            CampaignBattleContext ctx = Sim.BuildActiveEncounterContext();
            if (ctx != null)
            {
                CloseAllModals();
                EncounterModal?.ShowEncounter(ctx);
            }
            NotifyStateChanged();
        }

        public void BuySuppliesAtFief(int fiefId, float requestedAmount = 0f)
        {
            if (State == null || Sim == null) return;

            bool ok = Sim.BuySuppliesAtFief(fiefId, requestedAmount, out _, out _, out string reason);
            if (ok)
            {
                NotifyStateChanged();
                if (!string.IsNullOrEmpty(reason))
                    HudUI?.ShowToast(reason, ToastGreen);
            }
            else if (!string.IsNullOrEmpty(reason))
            {
                HudUI?.ShowToast(reason, ToastRed);
            }
        }

        public void PlunderFief(int fiefId)
        {
            if (State == null || Sim == null) return;

            bool ok = Sim.PlunderFief(fiefId, out _, out _, out string reason);
            if (ok)
            {
                NotifyStateChanged();
                if (!string.IsNullOrEmpty(reason))
                    HudUI?.ShowToast(reason, ToastGold);
            }
            else if (!string.IsNullOrEmpty(reason))
            {
                HudUI?.ShowToast(reason, ToastRed);
            }
        }

        private void HandleGameSettingsChanged(GameSettingsData settings)
        {
            ApplySettingsToCampaign(settings, refreshVisuals: true, syncFeatureFlags: true);
        }

        private void ApplySettingsToCampaign(GameSettingsData settings, bool refreshVisuals, bool syncFeatureFlags = true)
        {
            if (settings == null) return;

            if (Sim != null)
            {
                Sim.AutosaveIntervalDays = IsTutorialRun ? 0 : settings.GetAutosaveIntervalDays();
                Sim.AutoPauseOnEncounter = settings.pauseOnMajorPopups || IsTutorialRun;
            }

            if (syncFeatureFlags && State != null && !IsTutorialRun)
            {
                CampaignFeatureFlagsRegistry.Set(State, settings.ToFeatureFlags());
            }

            GuidedQuestsEnabledForNewCampaign = settings.guidedQuestsEnabled;
            if (State != null)
            {
                QuestStateRegistry.GetOrCreate(State).guidedQuestsEnabled = !IsTutorialRun && settings.guidedQuestsEnabled;
                if (refreshVisuals)
                    RefreshQuestUI();
            }

            if (refreshVisuals && State != null)
            {
                _mapRefreshNeeded = true;
                MapRenderer?.MarkDirty();
                HudUI?.RefreshNow();
            }
        }
    }
}
