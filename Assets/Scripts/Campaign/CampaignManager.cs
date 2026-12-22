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
    public class CampaignManager : MonoBehaviour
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

        public MapMode ActiveMapMode { get; private set; } = MapMode.Political;
        public int SelectedFiefId { get; private set; } = -1;
        public int HoveredFiefId { get; private set; } = -1;
        public CampaignBattleResult LastAutoResolveResult { get; private set; }

        public CampaignSetupUI SetupUI { get; private set; }
        public CampaignHUD HudUI { get; private set; }
        public FiefInspectorPanel FiefPanel { get; private set; }
        public PoliticsCouncilUI PoliticsUI { get; private set; }
        public DiplomacyTradeUI DiplomacyUI { get; private set; }
        public WarhostRecruitmentUI WarhostUI { get; private set; }
        public BattleEncounterModal EncounterModal { get; private set; }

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
            }

            if (MapCamera != null)
            {
                MapCamera.ArmyPickerCallback = null;
                MapCamera.OnFiefHovered -= HandleFiefHovered;
                MapCamera.OnFiefClicked -= HandleFiefClicked;
                MapCamera.OnWorldRightClicked -= HandleWorldRightClicked;
                MapCamera.OnMouseWorldMoved -= HandleMouseWorldMoved;
                MapCamera.OnPauseToggleRequested -= HandlePauseToggleRequested;
                MapCamera.OnSpeedRequested -= HandleSpeedRequested;
                MapCamera.OnMapModeRequested -= SetMapMode;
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
            MapCamera.OnMapModeRequested += SetMapMode;
            MapCamera.OnFocusPlayerArmyRequested += FocusOnPlayerArmy;

            // 4. Build all 7 Bloodlines Campaign UI screens on the shared BattleCanvas (layered back-to-front)
            HudUI = gameObject.AddComponent<CampaignHUD>();
            HudUI.Initialize(canvasRoot, theme, this);

            FiefPanel = gameObject.AddComponent<FiefInspectorPanel>();
            FiefPanel.Initialize(canvasRoot, theme, this);

            SetupUI = gameObject.AddComponent<CampaignSetupUI>();
            SetupUI.Initialize(canvasRoot, theme, this);

            PoliticsUI = gameObject.AddComponent<PoliticsCouncilUI>();
            PoliticsUI.Initialize(canvasRoot, theme, this);

            DiplomacyUI = gameObject.AddComponent<DiplomacyTradeUI>();
            DiplomacyUI.Initialize(canvasRoot, theme, this);

            WarhostUI = gameObject.AddComponent<WarhostRecruitmentUI>();
            WarhostUI.Initialize(canvasRoot, theme, this);

            EncounterModal = gameObject.AddComponent<BattleEncounterModal>();
            EncounterModal.Initialize(canvasRoot, theme, this);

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

            // Escape closes open campaign drawers/modals (unless EncounterModal demands decision)
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (EncounterModal == null || !EncounterModal.IsOpen)
                {
                    if ((PoliticsUI != null && PoliticsUI.IsOpen) ||
                        (DiplomacyUI != null && DiplomacyUI.IsOpen) ||
                        (WarhostUI != null && WarhostUI.IsOpen) ||
                        (FiefPanel != null && FiefPanel.IsOpen))
                    {
                        CloseAllModals();
                    }
                }
            }

            // Advance real-time simulation clock when not blocked by an encounter modal
            float dt = Time.unscaledDeltaTime;
            bool encounterBlocking = (EncounterModal != null && EncounterModal.IsOpen) || State.hasActiveEncounter;
            if (!encounterBlocking)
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
                if (SetupUI != null && SetupUI.IsOpen) SetupUI.Close();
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

            if (SaveStore.HasAutosave())
            {
                if (LoadCampaignSlot(CampaignSaveStore.AutosaveSlotName))
                    return;
            }

            List<string> slots = SaveStore.ListSlots();
            for (int i = 0; i < slots.Count; i++)
            {
                if (LoadCampaignSlot(slots[i]))
                    return;
            }

            OpenCampaignSetup(showLoadTab: true);
        }

        public bool HasAnySavedCampaign()
        {
            if (SaveStore == null) return false;
            if (SaveStore.HasAutosave()) return true;
            List<string> slots = SaveStore.ListSlots();
            return slots != null && slots.Count > 0;
        }

        public void LaunchNewCampaign(
            int kingdomId,
            int startingFiefId,
            string lordName,
            string houseName,
            string bannerHex)
        {
            if (Sim == null) return;

            int seed = (Guid.NewGuid().GetHashCode() & 0x7FFFFFFF) % 8999999 + 100000;
            Sim.StartNewCampaign(kingdomId, startingFiefId, lordName, houseName, bannerHex, seed);

            SetupUI?.Close();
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

            SetupUI?.Close();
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

            bool ok = SaveStore.SaveSlot(slotName, State);
            if (ok)
                HudUI?.ShowToast($"Saved campaign to '{CampaignSaveStore.SanitizeSlotName(slotName)}'.", ToastGreen);
            else
                HudUI?.ShowToast($"Failed to save campaign slot '{slotName}'.", ToastRed);
            return ok;
        }

        public void SaveAutosave()
        {
            if (SaveStore != null && State != null)
                SaveStore.SaveAutosave(State);
        }

        public void ReturnToMainMenu()
        {
            if (State != null)
                SaveAutosave();

            Sim?.SetPaused(true);
            SetupUI?.Close();
            CloseAllModals();
            if (EncounterModal != null && EncounterModal.IsOpen) EncounterModal.Hide();

            MapRenderer?.ClearHoveredPathPreview();
            MapRenderer?.SetVisible(false);

            BattleManager.Instance?.OpenMainMenu();
        }

        // ----------------------------------------------------------------
        // Map Modes, Selection, Camera Focus & Army Commands
        // ----------------------------------------------------------------

        public void SetMapMode(MapMode mode)
        {
            ActiveMapMode = mode;
            _mapRefreshNeeded = true;
            RefreshCampaignMapVisuals();
            HudUI?.RefreshNow();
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

        // ----------------------------------------------------------------
        // Battle Encounter & Tactical Bridge Integration
        // ----------------------------------------------------------------

        public void LaunchTacticalBattleForActiveEncounter()
        {
            if (Sim == null || BattleManager.Instance == null) return;

            CampaignBattleContext ctx = Sim.BuildActiveEncounterContext();
            if (ctx == null)
            {
                EncounterModal?.Hide();
                return;
            }

            Sim.SetPaused(true);
            CloseAllModals();
            EncounterModal?.Hide();
            MapRenderer?.ClearHoveredPathPreview();
            MapRenderer?.SetVisible(false);

            _activeTacticalBattleCtx = ctx;
            BattleManager.Instance.StartCampaignBattle(ctx, OnTacticalBattleFinished);
        }

        private void OnTacticalBattleFinished(CampaignBattleResult result)
        {
            CampaignBattleContext ctx = _activeTacticalBattleCtx;
            _activeTacticalBattleCtx = null;

            MapRenderer?.SetVisible(true);

            if (Sim != null && ctx != null && result != null)
            {
                Sim.ApplyLiveBattleResult(ctx, result);
                SaveAutosave();

                Color color = result.playerWon ? ToastGreen : ToastRed;
                string summary = !string.IsNullOrEmpty(result.summaryText)
                    ? result.summaryText
                    : (result.playerWon ? "Victory on the field!" : "Warhost defeated.");
                HudUI?.ShowToast(summary, color);
            }

            RefreshCampaignMapVisuals();
            HudUI?.RefreshNow();
            if (FiefPanel != null && FiefPanel.IsOpen) FiefPanel.RefreshNow();
        }

        public void AutoResolveActiveEncounter()
        {
            if (Sim == null) return;

            CampaignBattleContext ctx = Sim.BuildActiveEncounterContext();
            if (ctx == null)
            {
                EncounterModal?.Hide();
                return;
            }

            SkillTreeStore skills = BattleManager.Instance != null ? BattleManager.Instance.Skills : null;
            CampaignBattleResult result = Sim.AutoResolveActiveEncounter(skills);
            LastAutoResolveResult = result;

            if (result != null)
            {
                EncounterModal?.ShowAutoResolveResult(ctx, result);
                SaveAutosave();
                HudUI?.ShowToast(result.playerWon ? "Auto-Resolve: Victory!" : "Auto-Resolve: Defeat.",
                    result.playerWon ? ToastGreen : ToastRed);
            }
            else
            {
                EncounterModal?.Hide();
            }

            RefreshCampaignMapVisuals();
            HudUI?.RefreshNow();
            if (FiefPanel != null && FiefPanel.IsOpen) FiefPanel.RefreshNow();
        }

        public void WithdrawActiveEncounter()
        {
            if (Sim == null) return;

            Sim.WithdrawFromActiveEncounter();
            EncounterModal?.Hide();
            NotifyStateChanged("Warhost withdrew to friendly territory.");
        }

        // ----------------------------------------------------------------
        // Modals, Skill Tree & UI Sync
        // ----------------------------------------------------------------

        public void OpenPoliticsModal(int tabIndex = 0)
        {
            if (State == null) return;
            DiplomacyUI?.Close();
            WarhostUI?.Close();
            PoliticsUI?.Open(tabIndex);
        }

        public void OpenDiplomacyModal(int tabIndex = 0, int focusKingdomId = -1)
        {
            if (State == null) return;
            PoliticsUI?.Close();
            WarhostUI?.Close();
            DiplomacyUI?.Open(tabIndex, focusKingdomId);
        }

        public void OpenWarhostModal()
        {
            if (State == null) return;
            PoliticsUI?.Close();
            DiplomacyUI?.Close();
            WarhostUI?.Open();
        }

        public void OpenSkillTreeFromCampaign()
        {
            Sim?.SetPaused(true);
            CloseAllModals();
            BattleManager.Instance?.OpenSkillTree(BattlePhase.CampaignMap);
        }

        public void CloseAllModals()
        {
            if (PoliticsUI != null && PoliticsUI.IsOpen) PoliticsUI.Close();
            if (DiplomacyUI != null && DiplomacyUI.IsOpen) DiplomacyUI.Close();
            if (WarhostUI != null && WarhostUI.IsOpen) WarhostUI.Close();
            if (FiefPanel != null && FiefPanel.IsOpen) FiefPanel.Hide();
            SelectedFiefId = -1;
            _mapRefreshNeeded = true;
        }

        public void NotifyStateChanged(string toastMsg = null)
        {
            _mapRefreshNeeded = true;

            BattleManager bm = BattleManager.Instance;
            if (bm != null && bm.Phase == BattlePhase.CampaignSetup)
                RefreshSetupMapVisuals();
            else if (bm != null && bm.Phase == BattlePhase.CampaignMap)
                RefreshCampaignMapVisuals();

            HudUI?.RefreshNow();
            if (FiefPanel != null && FiefPanel.IsOpen) FiefPanel.RefreshNow();
            if (PoliticsUI != null && PoliticsUI.IsOpen) PoliticsUI.RefreshNow();
            if (DiplomacyUI != null && DiplomacyUI.IsOpen) DiplomacyUI.RefreshNow();
            if (WarhostUI != null && WarhostUI.IsOpen) WarhostUI.RefreshNow();

            if (!string.IsNullOrEmpty(toastMsg))
                HudUI?.ShowToast(toastMsg, ToastGold);
        }

        // ----------------------------------------------------------------
        // Event Handlers from CampaignSimulation & WorldMapCameraController
        // ----------------------------------------------------------------

        private void HandleSimStateChanged()
        {
            _mapRefreshNeeded = true;
            HudUI?.RefreshNow();
            if (FiefPanel != null && FiefPanel.IsOpen) FiefPanel.RefreshNow();
            if (PoliticsUI != null && PoliticsUI.IsOpen) PoliticsUI.RefreshNow();
            if (DiplomacyUI != null && DiplomacyUI.IsOpen) DiplomacyUI.RefreshNow();
            if (WarhostUI != null && WarhostUI.IsOpen) WarhostUI.RefreshNow();
        }

        private void HandleArmiesMoved()
        {
            _armyVisualRefreshNeeded = true;
        }

        private void HandleEncounterTriggered(PendingEncounter encounter)
        {
            if (Sim == null || encounter == null) return;
            CampaignBattleContext ctx = Sim.BuildActiveEncounterContext();
            if (ctx == null) return;

            CloseAllModals();
            EncounterModal?.ShowEncounter(ctx);
            RefreshCampaignMapVisuals();
            HudUI?.RefreshNow();
        }

        private void HandleUrgentNotification(string message, int focusFiefId)
        {
            if (!string.IsNullOrEmpty(message))
                HudUI?.ShowToast(message, ToastGold);
        }

        private void HandleFiefHovered(int fiefId)
        {
            HoveredFiefId = fiefId > 0 ? fiefId : -1;
            _mapRefreshNeeded = true;

            BattleManager bm = BattleManager.Instance;
            if (bm != null && bm.Phase == BattlePhase.CampaignMap && State != null)
            {
                if (TerrainGrid == null)
                    UpdateHoverPathPreview(fiefId);
                else if (fiefId <= 0)
                    MapRenderer?.ClearHoveredPathPreview();

                HudUI?.RefreshNow();
            }
        }

        private void HandleFiefClicked(int fiefId)
        {
            BattleManager bm = BattleManager.Instance;
            if (bm == null) return;

            if (bm.Phase == BattlePhase.CampaignSetup)
            {
                if (fiefId > 0)
                {
                    SetupUI?.OnMapFiefClicked(fiefId);
                    RefreshSetupMapVisuals();
                }
                return;
            }

            if (bm.Phase == BattlePhase.CampaignMap)
            {
                SelectFief(fiefId, focusCamera: false);
            }
        }

        private void HandleWorldRightClicked(Vector2 worldPos, int fiefId, int clickedArmyLordId)
        {
            BattleManager bm = BattleManager.Instance;
            if (bm == null || bm.Phase != BattlePhase.CampaignMap) return;
            if (State == null) return;

            OrderPlayerArmyToWorldPos(worldPos, fiefId, clickedArmyLordId);
        }

        private void HandleMouseWorldMoved(Vector2 worldPos)
        {
            if (TerrainGrid == null || MapRenderer == null || State == null || World == null)
                return;

            BattleManager bm = BattleManager.Instance;
            if (bm == null || bm.Phase != BattlePhase.CampaignMap)
                return;

            if ((PoliticsUI != null && PoliticsUI.IsOpen) ||
                (DiplomacyUI != null && DiplomacyUI.IsOpen) ||
                (WarhostUI != null && WarhostUI.IsOpen) ||
                (EncounterModal != null && EncounterModal.IsOpen))
            {
                MapRenderer.ClearHoveredPathPreview();
                return;
            }

            float now = Time.unscaledTime;
            if (now - _lastHoverPathTime < HoverPathThrottleSeconds &&
                (worldPos - _lastHoverPathPos).sqrMagnitude < 0.16f)
                return;

            _lastHoverPathTime = now;
            _lastHoverPathPos = worldPos;

            LordState player = State.GetPlayerLord();
            if (player == null || player.army == null)
            {
                MapRenderer.ClearHoveredPathPreview();
                return;
            }

            // Check if hovering an enemy army for pursuit preview
            int hoveredArmyId = MapRenderer.TryPickArmyAtWorldPos(State, worldPos);
            float targetX = worldPos.x;
            float targetY = worldPos.y;
            bool hostile = false;

            if (hoveredArmyId > 0)
            {
                LordState hoveredLord = State.GetLord(hoveredArmyId);
                if (hoveredLord != null && hoveredLord.army != null &&
                    DiplomacyTradeSystem.AreAtWar(State, player.kingdomId, hoveredLord.kingdomId))
                {
                    targetX = hoveredLord.army.worldX;
                    targetY = hoveredLord.army.worldY;
                    hostile = true;
                }
            }
            else
            {
                if (!TerrainGrid.SnapToNearestWalkableLand(worldPos.x, worldPos.y, out targetX, out targetY, 6))
                {
                    MapRenderer.ClearHoveredPathPreview();
                    return;
                }

                int provId = TerrainGrid.GetProvinceIdAtWorldPos(targetX, targetY);
                if (provId > 0)
                {
                    FiefState dest = State.GetFief(provId);
                    if (dest != null && DiplomacyTradeSystem.AreAtWar(State, player.kingdomId, dest.EffectiveControllerKingdomId))
                    {
                        hostile = true;
                        CongiaFiefDef fDef = World.GetFief(provId);
                        if (fDef != null)
                        {
                            float dx = targetX - fDef.worldX;
                            float dy = targetY - fDef.worldY;
                            if (dx * dx + dy * dy <= 9.0f)
                            {
                                targetX = fDef.worldX;
                                targetY = fDef.worldY;
                            }
                        }
                    }
                }
            }

            float startX = player.army.worldX;
            float startY = player.army.worldY;
            if ((targetX - startX) * (targetX - startX) + (targetY - startY) * (targetY - startY) < 0.25f)
            {
                MapRenderer.ClearHoveredPathPreview();
                return;
            }

            _hoverWaypointBuffer.Clear();
            if (TerrainGrid.TryFindSmoothPath(State, World, startX, startY, targetX, targetY, player.kingdomId, _hoverWaypointBuffer) &&
                _hoverWaypointBuffer.Count > 0)
            {
                MapRenderer.SetHoveredWorldPathPreview(_hoverWaypointBuffer, hostile);
            }
            else
            {
                MapRenderer.ClearHoveredPathPreview();
            }
        }

        private void HandlePauseToggleRequested()
        {
            if (EncounterModal != null && EncounterModal.IsOpen) return;
            Sim?.TogglePause();
        }

        private void HandleSpeedRequested(int requestedKey)
        {
            if (EncounterModal != null && EncounterModal.IsOpen) return;
            // Keys 1/2/3/4 -> SpeedLevel 1 (1x), 2 (2x), 3 (4x)
            int speedLevel = Mathf.Clamp(requestedKey, 1, 3);
            Sim?.SetSpeed(speedLevel);
        }

        private void UpdateHoverPathPreview(int hoveredFiefId)
        {
            if (MapRenderer == null || State == null || World == null) return;

            if (hoveredFiefId <= 0 || (PoliticsUI != null && PoliticsUI.IsOpen) ||
                (DiplomacyUI != null && DiplomacyUI.IsOpen) ||
                (WarhostUI != null && WarhostUI.IsOpen) ||
                (EncounterModal != null && EncounterModal.IsOpen))
            {
                MapRenderer.ClearHoveredPathPreview();
                return;
            }

            LordState player = State.GetPlayerLord();
            if (player == null || player.army == null || player.army.currentFiefId <= 0 ||
                player.army.currentFiefId == hoveredFiefId)
            {
                MapRenderer.ClearHoveredPathPreview();
                return;
            }

            List<int> path = CampaignArmySystem.FindPath(State, World, player.army.currentFiefId, hoveredFiefId, player.kingdomId);
            if (path == null || path.Count == 0)
            {
                MapRenderer.ClearHoveredPathPreview();
                return;
            }

            // Prepend current fief for visual continuity
            var fullPath = new List<int>(path.Count + 1) { player.army.currentFiefId };
            fullPath.AddRange(path);

            FiefState dest = State.GetFief(hoveredFiefId);
            bool hostile = dest != null && DiplomacyTradeSystem.AreAtWar(State, player.kingdomId, dest.EffectiveControllerKingdomId);
            MapRenderer.SetHoveredPathPreview(fullPath, hostile);
        }

        private void RefreshSetupMapVisuals()
        {
            if (MapRenderer == null) return;
            int previewKingdom = SetupUI != null ? SetupUI.PreviewKingdomId : -1;
            int startFief = SetupUI != null ? SetupUI.SelectedStartingFiefId : -1;
            MapRenderer.RefreshVisuals(null, MapMode.Political, startFief, HoveredFiefId, previewKingdom);
        }

        private void RefreshCampaignMapVisuals()
        {
            if (MapRenderer == null) return;
            MapRenderer.RefreshVisuals(State, ActiveMapMode, SelectedFiefId, HoveredFiefId, -1);
        }
    }
}
