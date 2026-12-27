using System.Collections.Generic;
using UnityEngine;

namespace WarGame
{
    /// <summary>
    /// Central coordinator for battle state, deployment, simulation ticks,
    /// Commander-only Fog of War intel, views, and win/loss resolution.
    /// </summary>
    public partial class BattleManager : MonoBehaviour
    {
        public static BattleManager Instance { get; private set; }

        public BattlefieldMap Map { get; private set; }
        public CourierSystem Couriers { get; private set; }
        public EnemyCommanderAI EnemyAI { get; private set; }
        public ProceduralAudio Audio { get; private set; }
        public FogOfWarRenderer FogRenderer { get; private set; }

        public FactionIntel PlayerIntel { get; private set; }
        public FactionIntel EnemyIntel { get; private set; }
        public ArmyPresetStore PresetStore { get; private set; }
        public SkillTreeStore Skills { get; private set; }
        public ArmyPreset ActivePlayerPreset { get; private set; }
        public ArmyPreset CreatorTargetPreset { get; set; }
        public MapArchetype? SelectedMapArchetype { get; set; } = null;
        public MapGenerationConfig MapConfig { get; } = new MapGenerationConfig();

        public BattlePhase Phase { get; private set; } = BattlePhase.MainMenu;
        public float BattleTime { get; private set; }
        public float TimeScale { get; set; } = 1f;
        public bool IsPaused { get; set; }
        public bool ShowAutoPauseBanner { get; private set; }
        public bool RevealAll { get; set; }
        public int LastBattlePointsAwarded { get; private set; }
        public bool LastBattleWasRetreat { get; private set; }

        public Campaign.CampaignBattleContext ActiveCampaignBattle { get; private set; }
        public bool IsCampaignBattle => ActiveCampaignBattle != null;
        public bool CanRetryActiveBattle => IsCampaignBattle && _campaignRetryEligible && _onCampaignBattleRetry != null;

        public readonly List<Squad> Squads = new List<Squad>();
        public readonly List<DispatchMessage> DispatchLog = new List<DispatchMessage>();
        public readonly List<Squad> SelectedSquads = new List<Squad>();

        private readonly Dictionary<UnitType, UnitArchetype> _archetypes = new Dictionary<UnitType, UnitArchetype>();
        private readonly Dictionary<int, SquadView> _squadViews = new Dictionary<int, SquadView>();
        private readonly Dictionary<int, GhostMarkerView> _ghostViews = new Dictionary<int, GhostMarkerView>();
        private readonly List<ArrowProjectile> _arrows = new List<ArrowProjectile>();

        private Transform _unitsContainer;
        private Transform _ghostsContainer;
        private Transform _fxContainer;
        private GameObject _deployZoneOverlay;
        private int _nextSquadId = 1;
        private int _nextSplitGroupId = 1;
        private bool _playerCommanderShocked;
        private bool _enemyCommanderShocked;
        private bool _battleOutcomeRewarded;
        private BattlePhase _skillTreeReturnPhase = BattlePhase.MainMenu;
        private System.Action<Campaign.CampaignBattleResult> _onCampaignBattleFinished;
        private bool _campaignRetryEligible;
        private System.Action _onCampaignBattleRetry;
        private readonly Dictionary<int, int> _campaignPlayerSlotBySquadId = new Dictionary<int, int>();
        private readonly Dictionary<int, int> _campaignEnemySlotBySquadId = new Dictionary<int, int>();
        private int _campaignPlayerCommanderId = -1;
        private int _campaignEnemyCommanderId = -1;

        private void Awake()
        {
            Instance = this;
        }

        public void Initialize(BattlefieldMap map, CourierSystem couriers, EnemyCommanderAI enemyAI,
            ProceduralAudio audio, FogOfWarRenderer fogRenderer)
        {
            Map = map;
            Couriers = couriers;
            EnemyAI = enemyAI;
            Audio = audio;
            FogRenderer = fogRenderer;

            LoadArchetypes();

            _unitsContainer = new GameObject("Units").transform;
            _unitsContainer.SetParent(transform, false);

            _ghostsContainer = new GameObject("GhostMarkers").transform;
            _ghostsContainer.SetParent(transform, false);

            _fxContainer = new GameObject("Projectiles").transform;
            _fxContainer.SetParent(transform, false);

            PlayerIntel = new FactionIntel(Faction.Player);
            EnemyIntel = new FactionIntel(Faction.Enemy);
            PresetStore = new ArmyPresetStore();
            Skills = new SkillTreeStore();
            ActivePlayerPreset = PresetStore.GetDefaultPreset();

            CreateDeployZoneOverlay();
            OpenMainMenu();
        }

        public void OpenMainMenu()
        {
            ActiveCampaignBattle = null;
            _onCampaignBattleFinished = null;
            _campaignRetryEligible = false;
            _onCampaignBattleRetry = null;
            ShowAutoPauseBanner = false;
            _campaignPlayerSlotBySquadId.Clear();
            _campaignEnemySlotBySquadId.Clear();
            _campaignPlayerCommanderId = -1;
            _campaignEnemyCommanderId = -1;

            ClearBattleObjects();
            Couriers.ResetAll();
            SelectedSquads.Clear();
            DispatchLog.Clear();
            if (_deployZoneOverlay != null) _deployZoneOverlay.SetActive(false);
            Map?.SetVisualActive(true);

            Phase = BattlePhase.MainMenu;
            BattleTime = 0f;
            IsPaused = true;
            RevealAll = true;
            Audio?.SetMusicPhase(BattlePhase.Deployment);
            FogRenderer?.RefreshNow();
        }

        public void SetCampaignPhase(BattlePhase phase)
        {
            if (phase != BattlePhase.CampaignSetup && phase != BattlePhase.CampaignMap)
                return;

            ActiveCampaignBattle = null;
            _onCampaignBattleFinished = null;
            _campaignRetryEligible = false;
            _onCampaignBattleRetry = null;
            ShowAutoPauseBanner = false;
            _campaignPlayerSlotBySquadId.Clear();
            _campaignEnemySlotBySquadId.Clear();
            _campaignPlayerCommanderId = -1;
            _campaignEnemyCommanderId = -1;

            ClearBattleObjects();
            Couriers?.ResetAll();
            SelectedSquads.Clear();
            DispatchLog.Clear();
            if (_deployZoneOverlay != null) _deployZoneOverlay.SetActive(false);
            Map?.SetVisualActive(false);

            Phase = phase;
            BattleTime = 0f;
            IsPaused = true;
            RevealAll = true;
            FogRenderer?.RefreshNow();
        }

        public void OpenPresetSelect()
        {
            Phase = BattlePhase.PresetSelect;
        }

        public void OpenArmyCreator(ArmyPreset preset = null)
        {
            CreatorTargetPreset = preset != null ? preset : PresetStore.GetDefaultPreset();
            Phase = BattlePhase.ArmyCreator;
        }

        public void OpenSkillTree(BattlePhase returnPhase)
        {
            _skillTreeReturnPhase = returnPhase == BattlePhase.SkillTree ? BattlePhase.MainMenu : returnPhase;
            if (_deployZoneOverlay != null) _deployZoneOverlay.SetActive(false);
            Phase = BattlePhase.SkillTree;
        }

        public void CloseSkillTree()
        {
            if (_skillTreeReturnPhase == BattlePhase.Deployment && _deployZoneOverlay != null)
                _deployZoneOverlay.SetActive(true);
            Phase = _skillTreeReturnPhase;
        }

        public void StartDeploymentWithPreset(ArmyPreset preset)
        {
            ActivePlayerPreset = preset != null ? preset.Clone(false) : PresetStore.GetDefaultPreset();
            SetupNewBattle(newMap: true);
        }

        private void LoadArchetypes()
        {
            _archetypes.Clear();
            foreach (UnitType ut in new[] { UnitType.Infantry, UnitType.Archers, UnitType.Cavalry, UnitType.Commander })
            {
                UnitArchetype asset = Resources.Load<UnitArchetype>($"Units/{ut}");
                _archetypes[ut] = asset != null ? asset : UnitArchetype.CreateDefault(ut);
            }
        }

        public void SetupNewBattle(bool newMap = false)
        {
            ActiveCampaignBattle = null;
            _onCampaignBattleFinished = null;
            _campaignRetryEligible = false;
            _onCampaignBattleRetry = null;
            ShowAutoPauseBanner = false;
            _campaignPlayerSlotBySquadId.Clear();
            _campaignEnemySlotBySquadId.Clear();
            _campaignPlayerCommanderId = -1;
            _campaignEnemyCommanderId = -1;

            ClearBattleObjects();
            Map?.SetVisualActive(true);

            if (newMap && Map != null)
            {
                int prevSeed = Map.CurrentSeed;
                int nextSeed = (System.Guid.NewGuid().GetHashCode() & 0x7FFFFFFF) % 8999999 + 100000;
                if (nextSeed == prevSeed) nextSeed = (nextSeed + 7919) % 8999999 + 100000;
                if (SelectedMapArchetype.HasValue)
                    Map.Regenerate(nextSeed, SelectedMapArchetype);
                else
                    Map.Regenerate(nextSeed, MapConfig);
            }

            Phase = BattlePhase.Deployment;
            BattleTime = 0f;
            IsPaused = false;
            TimeScale = 1f;
            RevealAll = false;
            _playerCommanderShocked = false;
            _enemyCommanderShocked = false;
            _battleOutcomeRewarded = false;
            LastBattlePointsAwarded = 0;
            LastBattleWasRetreat = false;
            _nextSquadId = 1;
            _nextSplitGroupId = 1;

            DispatchLog.Clear();
            SelectedSquads.Clear();
            Couriers.ResetAll();
            EnemyAI.ResetAI(Map);

            SpawnArmies();

            PlayerIntel.SeedInitialDeployment(Squads, 0f);
            EnemyIntel.SeedInitialDeployment(Squads, 0f);

            if (_deployZoneOverlay != null) _deployZoneOverlay.SetActive(true);

            Audio?.SetMusicPhase(BattlePhase.Deployment);
            string fieldName = Map != null && Map.Layout != null ? Map.Layout.Title : "the battlefield";
            LogDispatch($"Deployment Phase at {fieldName}: Arrange squads in the western zone, then press Start Battle.", new Color(0.95f, 0.85f, 0.55f));
            RefreshVisuals();
            FogRenderer?.RefreshNow();
        }

        public void RetryActiveCampaignBattle()
        {
            if (!CanRetryActiveBattle) return;
            System.Action retry = _onCampaignBattleRetry;
            retry?.Invoke();
        }

        public void AwardDeferredCampaignSkillPoints(bool playerWon)
        {
            if (Skills != null)
            {
                Skills.AwardBattleOutcome(playerWon);
            }
        }

        public void StartCampaignBattle(
            Campaign.CampaignBattleContext ctx,
            System.Action<Campaign.CampaignBattleResult> onFinished,
            bool retryEligible = false,
            System.Action onRetry = null)
        {
            if (ctx == null) return;

            ActiveCampaignBattle = ctx;
            _onCampaignBattleFinished = onFinished;
            _campaignRetryEligible = retryEligible;
            _onCampaignBattleRetry = onRetry;
            ShowAutoPauseBanner = false;
            _campaignPlayerSlotBySquadId.Clear();
            _campaignEnemySlotBySquadId.Clear();
            _campaignPlayerCommanderId = -1;
            _campaignEnemyCommanderId = -1;

            ClearBattleObjects();

            if (Map != null)
            {
                Map.SetVisualActive(true);
                MapGenerationConfig cfg = ctx.terrainConfig != null
                    ? ctx.terrainConfig
                    : new MapGenerationConfig { autoRandomize = false };
                Map.Regenerate(ctx.mapSeed, cfg, ctx.battleTitle, updateVisual: true);
            }

            Phase = BattlePhase.Deployment;
            BattleTime = 0f;
            IsPaused = false;
            TimeScale = 1f;
            RevealAll = false;
            _playerCommanderShocked = false;
            _enemyCommanderShocked = false;
            _battleOutcomeRewarded = false;
            LastBattlePointsAwarded = 0;
            _nextSquadId = 1;
            _nextSplitGroupId = 1;

            DispatchLog.Clear();
            SelectedSquads.Clear();
            Couriers.ResetAll();
            EnemyAI.ResetAI(Map);

            SpawnCampaignArmies(ctx);

            PlayerIntel.SeedInitialDeployment(Squads, 0f);
            EnemyIntel.SeedInitialDeployment(Squads, 0f);

            if (_deployZoneOverlay != null) _deployZoneOverlay.SetActive(true);

            Audio?.SetMusicPhase(BattlePhase.Deployment);
            string fieldName = !string.IsNullOrEmpty(ctx.battleTitle)
                ? ctx.battleTitle
                : (Map != null && Map.Layout != null ? Map.Layout.Title : "the battlefield");
            string fortNote = (ctx.kind == Campaign.EncounterKind.SiegeAssault && ctx.defenderFortificationBonus > 0.005f)
                ? $" Defender fortifications: +{Mathf.RoundToInt(ctx.defenderFortificationBonus * 100f)}%."
                : "";
            LogDispatch($"Campaign Battle at {fieldName}:{fortNote} Arrange squads in the western zone, then press Start Battle.", new Color(0.95f, 0.85f, 0.55f));
            RefreshVisuals();
            FogRenderer?.RefreshNow();
        }

        public void CompleteCampaignBattleAndReturn()
        {
            if (ActiveCampaignBattle == null) return;

            Campaign.CampaignBattleContext ctx = ActiveCampaignBattle;
            System.Action<Campaign.CampaignBattleResult> callback = _onCampaignBattleFinished;

            bool playerWon = Phase == BattlePhase.Victory;
            bool retreated = (Phase != BattlePhase.Victory && Phase != BattlePhase.Defeat) || LastBattleWasRetreat;

            int pCount = ctx.playerPreset != null && ctx.playerPreset.squads != null ? ctx.playerPreset.squads.Count : 0;
            int eCount = ctx.enemyPreset != null && ctx.enemyPreset.squads != null ? ctx.enemyPreset.squads.Count : 0;

            var survivingPlayer = new List<float>(pCount);
            for (int i = 0; i < pCount; i++) survivingPlayer.Add(0f);

            var survivingEnemy = new List<float>(eCount);
            for (int i = 0; i < eCount; i++) survivingEnemy.Add(0f);

            float survivingPlayerCmd = 0f;
            float survivingEnemyCmd = 0f;

            var companionHpByChar = new Dictionary<int, float>();
            var playerPerfByReg = new Dictionary<int, Campaign.SquadBattlePerformance>();
            var enemyPerfByReg = new Dictionary<int, Campaign.SquadBattlePerformance>();
            for (int i = 0; i < Squads.Count; i++)
            {
                Squad s = Squads[i];
                if (s == null) continue;

                // Aggregate kills & damage across split halves even if a half was destroyed
                if (s.RegimentId > 0 && (s.BattleKills > 0 || s.BattleDamageDealt > 0.01f))
                {
                    var perfDict = s.Faction == Faction.Player ? playerPerfByReg : enemyPerfByReg;
                    if (!perfDict.TryGetValue(s.RegimentId, out Campaign.SquadBattlePerformance perf))
                    {
                        perf = new Campaign.SquadBattlePerformance { regimentId = s.RegimentId };
                        perfDict[s.RegimentId] = perf;
                    }
                    perf.kills += s.BattleKills;
                    perf.damageDealt += s.BattleDamageDealt;
                }

                if (!s.IsAlive) continue;

                float hpFrac = Mathf.Clamp01(s.CurrentHP / Mathf.Max(1f, s.Archetype.maxHP));
                if (s.CompanionChildCharId > 0)
                {
                    float weighted = hpFrac * Mathf.Clamp01(s.SizeScale);
                    companionHpByChar.TryGetValue(s.CompanionChildCharId, out float prev);
                    companionHpByChar[s.CompanionChildCharId] = Mathf.Clamp01(prev + weighted);
                }
                else if (s.SquadId == _campaignPlayerCommanderId ||
                    (s.Faction == Faction.Player && s.Archetype.unitType == UnitType.Commander))
                {
                    survivingPlayerCmd = Mathf.Max(survivingPlayerCmd, hpFrac);
                }
                else if (s.SquadId == _campaignEnemyCommanderId ||
                         (s.Faction == Faction.Enemy && s.Archetype.unitType == UnitType.Commander))
                {
                    survivingEnemyCmd = Mathf.Max(survivingEnemyCmd, hpFrac);
                }
                else if (_campaignPlayerSlotBySquadId.TryGetValue(s.SquadId, out int pSlot) && pSlot >= 0 && pSlot < pCount)
                {
                    float weighted = hpFrac * Mathf.Clamp01(s.SizeScale);
                    survivingPlayer[pSlot] = Mathf.Clamp01(survivingPlayer[pSlot] + weighted);
                }
                else if (_campaignEnemySlotBySquadId.TryGetValue(s.SquadId, out int eSlot) && eSlot >= 0 && eSlot < eCount)
                {
                    float weighted = hpFrac * Mathf.Clamp01(s.SizeScale);
                    survivingEnemy[eSlot] = Mathf.Clamp01(survivingEnemy[eSlot] + weighted);
                }
            }

            var playerHostiles = new List<Vector2>();
            var enemyHostiles = new List<Vector2>();
            for (int i = 0; i < Squads.Count; i++)
            {
                Squad s = Squads[i];
                if (s == null || !s.IsAlive || s.HasEscapedBorder) continue;
                if (s.Faction == Faction.Player) enemyHostiles.Add(s.Position);
                else playerHostiles.Add(s.Position);
            }

            var nobleTelemetry = new List<Campaign.TacticalNobleCaptureTelemetry>();
            var capturedCompanionIds = new HashSet<int>();
            for (int i = 0; i < Squads.Count; i++)
            {
                Squad s = Squads[i];
                if (s == null || s.NobleCharId <= 0) continue;
                bool isPlayerSide = s.Faction == Faction.Player;
                float hpRatio = s.IsAlive ? Mathf.Clamp01(s.CurrentHP / Mathf.Max(1f, s.Archetype.maxHP)) : 0f;
                float orgRatio = s.IsAlive ? Mathf.Clamp01(s.CurrentOrg / Mathf.Max(1f, s.Archetype.maxOrg)) : 0f;
                int sides = Campaign.CampaignBattleBridge.CountEncircledSides(
                    s.Position.x, s.Position.y, isPlayerSide ? playerHostiles : enemyHostiles);

                var tel = new Campaign.TacticalNobleCaptureTelemetry
                {
                    charId = s.NobleCharId,
                    isPlayerSide = isPlayerSide,
                    isCommander = s.Archetype.unitType == UnitType.Commander,
                    hpRatio = hpRatio,
                    orgRatio = orgRatio,
                    shatteredOrRouting = !s.IsAlive || s.State == SquadState.Routing || orgRatio <= 0.01f,
                    escapedMapBorder = s.HasEscapedBorder,
                    posX = s.Position.x,
                    posY = s.Position.y,
                    encircledSides = sides
                };
                nobleTelemetry.Add(tel);
                bool onLosingSide = playerWon ? !isPlayerSide : isPlayerSide;
                if (onLosingSide && s.CompanionChildCharId > 0 && Campaign.CampaignBattleBridge.EvaluateLiveNobleCaptured(tel, out _))
                {
                    capturedCompanionIds.Add(s.CompanionChildCharId);
                }
            }

            var companionOutcomes = new List<Campaign.CampaignCompanionOutcome>();
            if (ctx.playerCompanions != null)
            {
                for (int i = 0; i < ctx.playerCompanions.Count; i++)
                {
                    Campaign.CampaignCompanionUnit cu = ctx.playerCompanions[i];
                    if (cu == null || cu.charId <= 0) continue;
                    bool alive = companionHpByChar.TryGetValue(cu.charId, out float chp) && chp > 0.001f;
                    bool cap = capturedCompanionIds.Contains(cu.charId);
                    companionOutcomes.Add(new Campaign.CampaignCompanionOutcome
                    {
                        charId = cu.charId,
                        survivingHpRatio = alive ? chp : 0f,
                        diedInBattle = !alive && !cap,
                        captured = cap
                    });
                }
            }

            var playerPerfs = new List<Campaign.SquadBattlePerformance>(playerPerfByReg.Values);
            var enemyPerfs = new List<Campaign.SquadBattlePerformance>(enemyPerfByReg.Values);

            Campaign.CampaignBattleResult result = Campaign.CampaignBattleBridge.BuildLiveBattleResult(
                ctx,
                playerWon,
                retreated,
                BattleTime,
                LastBattlePointsAwarded,
                survivingPlayer,
                survivingPlayerCmd,
                survivingEnemy,
                survivingEnemyCmd,
                companionOutcomes,
                nobleTelemetry,
                playerPerfs,
                enemyPerfs);

            ActiveCampaignBattle = null;
            _onCampaignBattleFinished = null;
            _campaignRetryEligible = false;
            _onCampaignBattleRetry = null;
            ShowAutoPauseBanner = false;
            _campaignPlayerSlotBySquadId.Clear();
            _campaignEnemySlotBySquadId.Clear();
            _campaignPlayerCommanderId = -1;
            _campaignEnemyCommanderId = -1;

            ClearBattleObjects();
            Couriers?.ResetAll();
            SelectedSquads.Clear();
            DispatchLog.Clear();
            if (_deployZoneOverlay != null) _deployZoneOverlay.SetActive(false);
            Map?.SetVisualActive(false);

            Phase = BattlePhase.CampaignMap;
            BattleTime = 0f;
            IsPaused = true;
            RevealAll = true;
            FogRenderer?.RefreshNow();

            callback?.Invoke(result);
        }

        private void ClearBattleObjects()
        {
            foreach (var kvp in _squadViews)
            {
                if (kvp.Value != null) Destroy(kvp.Value.gameObject);
            }
            _squadViews.Clear();

            foreach (var kvp in _ghostViews)
            {
                if (kvp.Value != null) Destroy(kvp.Value.gameObject);
            }
            _ghostViews.Clear();

            for (int i = 0; i < _arrows.Count; i++)
            {
                if (_arrows[i] != null) Destroy(_arrows[i].gameObject);
            }
            _arrows.Clear();

            Squads.Clear();
        }

    }
}
