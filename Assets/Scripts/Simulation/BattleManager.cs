using System.Collections.Generic;
using UnityEngine;

namespace WarGame
{
    /// <summary>
    /// Central coordinator for battle state, deployment, simulation ticks,
    /// Commander-only Fog of War intel, views, and win/loss resolution.
    /// </summary>
    public class BattleManager : MonoBehaviour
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
        public bool RevealAll { get; set; }
        public int LastBattlePointsAwarded { get; private set; }

        public Campaign.CampaignBattleContext ActiveCampaignBattle { get; private set; }
        public bool IsCampaignBattle => ActiveCampaignBattle != null;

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

        public void StartCampaignBattle(
            Campaign.CampaignBattleContext ctx,
            System.Action<Campaign.CampaignBattleResult> onFinished)
        {
            if (ctx == null) return;

            ActiveCampaignBattle = ctx;
            _onCampaignBattleFinished = onFinished;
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
            bool retreated = Phase != BattlePhase.Victory && Phase != BattlePhase.Defeat;

            int pCount = ctx.playerPreset != null && ctx.playerPreset.squads != null ? ctx.playerPreset.squads.Count : 0;
            int eCount = ctx.enemyPreset != null && ctx.enemyPreset.squads != null ? ctx.enemyPreset.squads.Count : 0;

            var survivingPlayer = new List<float>(pCount);
            for (int i = 0; i < pCount; i++) survivingPlayer.Add(0f);

            var survivingEnemy = new List<float>(eCount);
            for (int i = 0; i < eCount; i++) survivingEnemy.Add(0f);

            float survivingPlayerCmd = 0f;
            float survivingEnemyCmd = 0f;

            for (int i = 0; i < Squads.Count; i++)
            {
                Squad s = Squads[i];
                if (s == null || !s.IsAlive) continue;

                float hpFrac = Mathf.Clamp01(s.CurrentHP / Mathf.Max(1f, s.Archetype.maxHP));
                if (s.SquadId == _campaignPlayerCommanderId ||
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

            Campaign.CampaignBattleResult result = Campaign.CampaignBattleBridge.BuildLiveBattleResult(
                ctx,
                playerWon,
                retreated,
                BattleTime,
                LastBattlePointsAwarded,
                survivingPlayer,
                survivingPlayerCmd,
                survivingEnemy,
                survivingEnemyCmd);

            ActiveCampaignBattle = null;
            _onCampaignBattleFinished = null;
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

        private void SpawnArmies()
        {
            ArmyPreset playerPreset = ActivePlayerPreset ?? PresetStore.GetDefaultPreset();
            ArmyPreset enemyPreset = ArmyPresetStore.CreateBenchmarkEnemyPreset();

            SpawnArmyFromPreset(playerPreset, Faction.Player, BattlefieldMap.PlayerDeployRect, 0f);
            SpawnEnemyAdapted(enemyPreset, BattlefieldMap.EnemyDeployRect);
        }

        private void SpawnEnemyAdapted(ArmyPreset enemyPreset, Rect deployRect)
        {
            TacticalMapAnalysis analysis = EnemyAI != null && EnemyAI.Analysis != null
                ? EnemyAI.Analysis
                : TacticalMapAnalysis.Analyze(Map);

            float cmdY = analysis != null
                ? Mathf.Clamp(analysis.BestCommanderOverlook.y, deployRect.yMin + 6f, deployRect.yMax - 6f)
                : deployRect.center.y;
            float cmdX = deployRect.xMax - 7.5f;
            SquadLoadout cmdLoadout = enemyPreset.commander ?? EquipmentDatabase.CreateDefaultLoadout(UnitType.Commander, "Iron Baron");
            SpawnSquadFromLoadout(cmdLoadout, Faction.Enemy, SafeSpawn(new Vector2(cmdX, cmdY), deployRect), 180f);

            var infantry = new List<SquadLoadout>();
            var ranged = new List<SquadLoadout>();
            var cavalry = new List<SquadLoadout>();

            if (enemyPreset.squads != null)
            {
                for (int i = 0; i < enemyPreset.squads.Count; i++)
                {
                    SquadLoadout sl = enemyPreset.squads[i];
                    if (sl == null) continue;
                    if (sl.unitType == UnitType.Infantry) infantry.Add(sl);
                    else if (sl.unitType == UnitType.Archers) ranged.Add(sl);
                    else if (sl.unitType == UnitType.Cavalry) cavalry.Add(sl);
                }
            }

            float flankY = analysis != null ? analysis.PreferredFlankY : 50f;
            float objY = analysis != null ? Mathf.Clamp(analysis.PrimaryObjective.y, deployRect.yMin + 8f, deployRect.yMax - 8f) : 32f;

            // Place Polearms toward open cavalry flank, other Infantry near primary objective & secondary flank
            float infX = deployRect.xMin + 4.0f;
            for (int i = 0; i < infantry.Count; i++)
            {
                float y;
                if (infantry[i].weapon == WeaponType.Polearm)
                    y = Mathf.Clamp(Mathf.Lerp(objY, flankY, 0.45f), deployRect.yMin + 6f, deployRect.yMax - 6f);
                else if (i == 0)
                    y = Mathf.Clamp(objY + 5f, deployRect.yMin + 6f, deployRect.yMax - 6f);
                else
                    y = Mathf.Clamp(objY - 6f, deployRect.yMin + 6f, deployRect.yMax - 6f);

                SpawnSquadFromLoadout(infantry[i], Faction.Enemy, SafeSpawn(new Vector2(infX, y), deployRect), 180f);
            }

            // Place Archers/Crossbows behind Infantry aligned with BestArcherHighGround
            float rngX = deployRect.xMax - 11.5f;
            float archerCenterY = analysis != null
                ? Mathf.Clamp(analysis.BestArcherHighGround.y, deployRect.yMin + 8f, deployRect.yMax - 8f)
                : 32f;
            for (int i = 0; i < ranged.Count; i++)
            {
                float offset = ranged.Count > 1 ? (i == 0 ? 5.5f : -5.5f) : 0f;
                float y = Mathf.Clamp(archerCenterY + offset, deployRect.yMin + 5f, deployRect.yMax - 5f);
                SpawnSquadFromLoadout(ranged[i], Faction.Enemy, SafeSpawn(new Vector2(rngX, y), deployRect), 180f);
            }

            // Place Cavalry on open flank wing (first squad) and opposite wing (second squad)
            float cavX = deployRect.xMin + 7.5f;
            for (int i = 0; i < cavalry.Count; i++)
            {
                float y = i == 0
                    ? Mathf.Clamp(flankY, deployRect.yMin + 4f, deployRect.yMax - 4f)
                    : Mathf.Clamp(64f - flankY, deployRect.yMin + 4f, deployRect.yMax - 4f);
                SpawnSquadFromLoadout(cavalry[i], Faction.Enemy, SafeSpawn(new Vector2(cavX, y), deployRect), 180f);
            }
        }

        private void SpawnArmyFromPreset(ArmyPreset preset, Faction faction, Rect deployRect, float facingDeg)
        {
            bool isWest = faction == Faction.Player;
            float cmdX = isWest ? deployRect.xMin + 7.5f : deployRect.xMax - 7.5f;
            SquadLoadout cmdLoadout = preset.commander ?? EquipmentDatabase.CreateDefaultLoadout(UnitType.Commander, isWest ? "Lord's Guard" : "Iron Baron");
            SpawnSquadFromLoadout(cmdLoadout, faction, SafeSpawn(new Vector2(cmdX, deployRect.center.y), deployRect), facingDeg);

            var infantry = new List<SquadLoadout>();
            var ranged = new List<SquadLoadout>();
            var cavalry = new List<SquadLoadout>();

            if (preset.squads != null)
            {
                for (int i = 0; i < preset.squads.Count; i++)
                {
                    SquadLoadout sl = preset.squads[i];
                    if (sl == null) continue;
                    if (sl.unitType == UnitType.Infantry) infantry.Add(sl);
                    else if (sl.unitType == UnitType.Archers) ranged.Add(sl);
                    else if (sl.unitType == UnitType.Cavalry) cavalry.Add(sl);
                }
            }

            float infX = isWest ? deployRect.xMax - 4.0f : deployRect.xMin + 4.0f;
            float rngX = isWest ? deployRect.xMin + 11.5f : deployRect.xMax - 11.5f;
            float cavX = isWest ? deployRect.xMax - 7.5f : deployRect.xMin + 7.5f;

            SpawnFormationColumn(infantry, faction, deployRect, infX, deployRect.yMin + 10f, deployRect.yMax - 10f, facingDeg);
            SpawnFormationColumn(ranged, faction, deployRect, rngX, deployRect.yMin + 12f, deployRect.yMax - 12f, facingDeg);
            SpawnFormationColumn(cavalry, faction, deployRect, cavX, deployRect.yMin + 4.5f, deployRect.yMax - 4.5f, facingDeg);
        }

        private void SpawnFormationColumn(List<SquadLoadout> list, Faction faction, Rect deployRect, float xPos, float minY, float maxY, float facingDeg)
        {
            int count = list.Count;
            if (count == 0) return;

            for (int i = 0; i < count; i++)
            {
                float y = count == 1 ? (minY + maxY) * 0.5f : Mathf.Lerp(maxY, minY, (float)i / (count - 1));
                Vector2 pos = SafeSpawn(new Vector2(xPos, y), deployRect);
                SpawnSquadFromLoadout(list[i], faction, pos, facingDeg);
            }
        }

        private Vector2 SafeSpawn(Vector2 desired, Rect deployZone)
        {
            if (Map == null) return desired;
            Vector2 open = Map.FindOpenGround(desired, 3.5f);
            open.x = Mathf.Clamp(open.x, deployZone.xMin + 1f, deployZone.xMax - 1f);
            open.y = Mathf.Clamp(open.y, deployZone.yMin + 1f, deployZone.yMax - 1f);
            return Map.ClampToMapAndPassable(open, desired);
        }

        private void SpawnCampaignArmies(Campaign.CampaignBattleContext ctx)
        {
            ArmyPreset playerPreset = ctx.playerPreset ?? (ActivePlayerPreset ?? PresetStore.GetDefaultPreset());
            ArmyPreset enemyPreset = ctx.enemyPreset ?? ArmyPresetStore.CreateBenchmarkEnemyPreset();

            // 1. Spawn Player army (West) with slot tracking and starting HP ratios
            Rect pRect = BattlefieldMap.PlayerDeployRect;
            float pCmdX = pRect.xMin + 7.5f;
            SquadLoadout pCmdLoadout = playerPreset.commander ?? EquipmentDatabase.CreateDefaultLoadout(UnitType.Commander, "Lord's Guard");
            Squad pCmd = SpawnSquadFromLoadout(pCmdLoadout, Faction.Player, SafeSpawn(new Vector2(pCmdX, pRect.center.y), pRect), 0f);
            _campaignPlayerCommanderId = pCmd.SquadId;
            ApplyStartingHpRatio(pCmd, ctx.playerCommanderHpRatio);

            var pInf = new List<(int idx, SquadLoadout sl)>();
            var pRng = new List<(int idx, SquadLoadout sl)>();
            var pCav = new List<(int idx, SquadLoadout sl)>();
            if (playerPreset.squads != null)
            {
                for (int i = 0; i < playerPreset.squads.Count; i++)
                {
                    SquadLoadout sl = playerPreset.squads[i];
                    if (sl == null) continue;
                    if (sl.unitType == UnitType.Infantry) pInf.Add((i, sl));
                    else if (sl.unitType == UnitType.Archers) pRng.Add((i, sl));
                    else if (sl.unitType == UnitType.Cavalry) pCav.Add((i, sl));
                    else pInf.Add((i, sl));
                }
            }

            SpawnCampaignPlayerColumn(pInf, pRect, pRect.xMax - 4.0f, pRect.yMin + 10f, pRect.yMax - 10f, ctx.playerSquadHpRatios);
            SpawnCampaignPlayerColumn(pRng, pRect, pRect.xMin + 11.5f, pRect.yMin + 12f, pRect.yMax - 12f, ctx.playerSquadHpRatios);
            SpawnCampaignPlayerColumn(pCav, pRect, pRect.xMax - 7.5f, pRect.yMin + 4.5f, pRect.yMax - 4.5f, ctx.playerSquadHpRatios);

            // 2. Spawn Enemy army (East) adapted to tactical terrain with slot tracking and starting HP ratios
            Rect eRect = BattlefieldMap.EnemyDeployRect;
            TacticalMapAnalysis analysis = EnemyAI != null && EnemyAI.Analysis != null
                ? EnemyAI.Analysis
                : TacticalMapAnalysis.Analyze(Map);

            float eCmdY = analysis != null
                ? Mathf.Clamp(analysis.BestCommanderOverlook.y, eRect.yMin + 6f, eRect.yMax - 6f)
                : eRect.center.y;
            float eCmdX = eRect.xMax - 7.5f;
            SquadLoadout eCmdLoadout = enemyPreset.commander ?? EquipmentDatabase.CreateDefaultLoadout(UnitType.Commander, "Enemy Commander");
            Squad eCmd = SpawnSquadFromLoadout(eCmdLoadout, Faction.Enemy, SafeSpawn(new Vector2(eCmdX, eCmdY), eRect), 180f);
            _campaignEnemyCommanderId = eCmd.SquadId;
            ApplyStartingHpRatio(eCmd, ctx.enemyCommanderHpRatio);

            var eInf = new List<(int idx, SquadLoadout sl)>();
            var eRng = new List<(int idx, SquadLoadout sl)>();
            var eCav = new List<(int idx, SquadLoadout sl)>();
            if (enemyPreset.squads != null)
            {
                for (int i = 0; i < enemyPreset.squads.Count; i++)
                {
                    SquadLoadout sl = enemyPreset.squads[i];
                    if (sl == null) continue;
                    if (sl.unitType == UnitType.Infantry) eInf.Add((i, sl));
                    else if (sl.unitType == UnitType.Archers) eRng.Add((i, sl));
                    else if (sl.unitType == UnitType.Cavalry) eCav.Add((i, sl));
                    else eInf.Add((i, sl));
                }
            }

            float flankY = analysis != null ? analysis.PreferredFlankY : 50f;
            float objY = analysis != null ? Mathf.Clamp(analysis.PrimaryObjective.y, eRect.yMin + 8f, eRect.yMax - 8f) : 32f;

            float eInfX = eRect.xMin + 4.0f;
            for (int i = 0; i < eInf.Count; i++)
            {
                float y;
                if (eInf.Count <= 3)
                {
                    if (eInf[i].sl.weapon == WeaponType.Polearm)
                        y = Mathf.Clamp(Mathf.Lerp(objY, flankY, 0.45f), eRect.yMin + 6f, eRect.yMax - 6f);
                    else if (i == 0)
                        y = Mathf.Clamp(objY + 5f, eRect.yMin + 6f, eRect.yMax - 6f);
                    else
                        y = Mathf.Clamp(objY - 6f * i, eRect.yMin + 6f, eRect.yMax - 6f);
                }
                else
                {
                    y = Mathf.Lerp(eRect.yMax - 8f, eRect.yMin + 8f, (float)i / (eInf.Count - 1));
                }

                Squad sq = SpawnSquadFromLoadout(eInf[i].sl, Faction.Enemy, SafeSpawn(new Vector2(eInfX, y), eRect), 180f);
                _campaignEnemySlotBySquadId[sq.SquadId] = eInf[i].idx;
                ApplyStartingHpRatio(sq, GetRatioOrDefault(ctx.enemySquadHpRatios, eInf[i].idx));
            }

            float eRngX = eRect.xMax - 11.5f;
            float archerCenterY = analysis != null
                ? Mathf.Clamp(analysis.BestArcherHighGround.y, eRect.yMin + 8f, eRect.yMax - 8f)
                : 32f;
            for (int i = 0; i < eRng.Count; i++)
            {
                float y = eRng.Count == 1
                    ? archerCenterY
                    : (eRng.Count == 2
                        ? Mathf.Clamp(archerCenterY + (i == 0 ? 5.5f : -5.5f), eRect.yMin + 5f, eRect.yMax - 5f)
                        : Mathf.Lerp(eRect.yMax - 10f, eRect.yMin + 10f, (float)i / (eRng.Count - 1)));
                Squad sq = SpawnSquadFromLoadout(eRng[i].sl, Faction.Enemy, SafeSpawn(new Vector2(eRngX, y), eRect), 180f);
                _campaignEnemySlotBySquadId[sq.SquadId] = eRng[i].idx;
                ApplyStartingHpRatio(sq, GetRatioOrDefault(ctx.enemySquadHpRatios, eRng[i].idx));
            }

            float eCavX = eRect.xMin + 7.5f;
            for (int i = 0; i < eCav.Count; i++)
            {
                float y = eCav.Count == 1
                    ? Mathf.Clamp(flankY, eRect.yMin + 4f, eRect.yMax - 4f)
                    : (eCav.Count == 2
                        ? (i == 0
                            ? Mathf.Clamp(flankY, eRect.yMin + 4f, eRect.yMax - 4f)
                            : Mathf.Clamp(64f - flankY, eRect.yMin + 4f, eRect.yMax - 4f))
                        : Mathf.Lerp(eRect.yMax - 4.5f, eRect.yMin + 4.5f, (float)i / (eCav.Count - 1)));
                Squad sq = SpawnSquadFromLoadout(eCav[i].sl, Faction.Enemy, SafeSpawn(new Vector2(eCavX, y), eRect), 180f);
                _campaignEnemySlotBySquadId[sq.SquadId] = eCav[i].idx;
                ApplyStartingHpRatio(sq, GetRatioOrDefault(ctx.enemySquadHpRatios, eCav[i].idx));
            }

            // 3. Apply fortification defense bonus to defending faction during SiegeAssault
            if (ctx.kind == Campaign.EncounterKind.SiegeAssault && ctx.defenderFortificationBonus > 0.001f)
            {
                Faction defenderFaction = ctx.playerIsAttacker ? Faction.Enemy : Faction.Player;
                float bonus = Mathf.Clamp(ctx.defenderFortificationBonus, 0f, 0.35f);
                for (int i = 0; i < Squads.Count; i++)
                {
                    Squad s = Squads[i];
                    if (s == null || s.Faction != defenderFaction || s.Archetype == null) continue;

                    s.Archetype.baseStrength *= (1f + bonus * 0.85f);
                    s.Archetype.meleeStrength *= (1f + bonus * 0.85f);
                    if (s.Archetype.attackRange > 0.1f)
                    {
                        s.Archetype.attackRange *= (1f + bonus * 0.30f);
                    }
                    if (s.Archetype.unitType == UnitType.Commander)
                    {
                        s.Archetype.commanderAuraOrgPerSec *= (1f + bonus * 1.20f);
                        s.Archetype.commanderAuraRadius *= (1f + bonus * 0.40f);
                    }
                }
            }
        }

        private void SpawnCampaignPlayerColumn(
            List<(int idx, SquadLoadout sl)> list,
            Rect deployRect,
            float xPos,
            float minY,
            float maxY,
            List<float> hpRatios)
        {
            int count = list.Count;
            if (count == 0) return;

            for (int i = 0; i < count; i++)
            {
                float y = count == 1 ? (minY + maxY) * 0.5f : Mathf.Lerp(maxY, minY, (float)i / (count - 1));
                Vector2 pos = SafeSpawn(new Vector2(xPos, y), deployRect);
                Squad sq = SpawnSquadFromLoadout(list[i].sl, Faction.Player, pos, 0f);
                _campaignPlayerSlotBySquadId[sq.SquadId] = list[i].idx;
                ApplyStartingHpRatio(sq, GetRatioOrDefault(hpRatios, list[i].idx));
            }
        }

        private static float GetRatioOrDefault(List<float> ratios, int index)
        {
            if (ratios == null || index < 0 || index >= ratios.Count) return 1f;
            return ratios[index];
        }

        private static void ApplyStartingHpRatio(Squad s, float hpRatio)
        {
            if (s == null) return;
            float clamped = Mathf.Clamp(hpRatio, 0.05f, 1f);
            float desired = s.Archetype.maxHP * clamped;
            float missing = s.CurrentHP - desired;
            if (missing > 0.01f)
            {
                s.ApplyDamage(missing, 0f, s.Position, allowRout: false);
            }
        }

        private Squad SpawnSquadFromLoadout(SquadLoadout loadout, Faction faction, Vector2 pos, float headingDeg)
        {
            Squad s = new Squad(_nextSquadId++, faction, loadout, pos, headingDeg);
            RegisterSquadAndViews(s);
            return s;
        }

        private void RegisterSquadAndViews(Squad s)
        {
            Squads.Add(s);

            GameObject viewObj = new GameObject($"SquadView_{s.SquadId}_{s.SquadName}");
            viewObj.transform.SetParent(_unitsContainer, false);
            SquadView sv = viewObj.AddComponent<SquadView>();
            sv.Initialize(s);
            _squadViews[s.SquadId] = sv;

            GameObject ghostObj = new GameObject($"GhostView_{s.SquadId}_{s.SquadName}");
            ghostObj.transform.SetParent(_ghostsContainer, false);
            GhostMarkerView gv = ghostObj.AddComponent<GhostMarkerView>();
            gv.Initialize(s.SquadId, s.Faction, s.Archetype.unitType);
            _ghostViews[s.SquadId] = gv;
        }

        private void UnregisterSquadAndViews(Squad s)
        {
            if (s == null) return;
            SelectedSquads.Remove(s);
            Squads.Remove(s);

            if (_squadViews.TryGetValue(s.SquadId, out SquadView sv))
            {
                if (sv != null) Destroy(sv.gameObject);
                _squadViews.Remove(s.SquadId);
            }
            if (_ghostViews.TryGetValue(s.SquadId, out GhostMarkerView gv))
            {
                if (gv != null) Destroy(gv.gameObject);
                _ghostViews.Remove(s.SquadId);
            }

            PlayerIntel?.FriendlyReports.Remove(s.SquadId);
            PlayerIntel?.ClearAllPendingForSquad(s.SquadId);
        }

        private void CreateDeployZoneOverlay()
        {
            _deployZoneOverlay = new GameObject("DeploymentZoneOverlay");
            _deployZoneOverlay.transform.SetParent(transform, false);

            Rect r = BattlefieldMap.PlayerDeployRect;
            Vector3 center = new Vector3(r.center.x, r.center.y, 0.4f);

            GameObject fill = new GameObject("Fill");
            fill.transform.SetParent(_deployZoneOverlay.transform, false);
            fill.transform.position = center;
            fill.transform.localScale = new Vector3(r.width, r.height, 1f);
            SpriteRenderer fillSr = fill.AddComponent<SpriteRenderer>();
            fillSr.sprite = ProceduralArt.GetWhitePixel();
            fillSr.color = new Color(0.20f, 0.45f, 0.72f, 0.12f);
            fillSr.sortingOrder = -2;

            GameObject border = new GameObject("Border");
            border.transform.SetParent(_deployZoneOverlay.transform, false);
            border.transform.position = center;
            border.transform.localScale = new Vector3(r.width, r.height * 0.5f, 1f);
            SpriteRenderer borderSr = border.AddComponent<SpriteRenderer>();
            borderSr.sprite = ProceduralArt.GetSelectionFrameSprite();
            borderSr.color = new Color(0.22f, 0.55f, 0.88f, 0.75f);
            borderSr.sortingOrder = -1;
        }

        public void StartBattle()
        {
            if (Phase != BattlePhase.Deployment) return;
            Phase = BattlePhase.Battle;
            IsPaused = false;
            if (_deployZoneOverlay != null) _deployZoneOverlay.SetActive(false);

            PlayerIntel.SeedInitialDeployment(Squads, 0f);
            EnemyIntel.SeedInitialDeployment(Squads, 0f);
            RefreshIntelFromCommanders();

            Audio?.PlayHorn();
            Audio?.SetMusicPhase(BattlePhase.Battle);
            LogDispatch("Battle commenced! Dispatch couriers to command distant squads.", new Color(0.98f, 0.86f, 0.45f));
        }

        private void Update()
        {
            if (Phase == BattlePhase.CampaignSetup || Phase == BattlePhase.CampaignMap)
                return;

            if (Phase == BattlePhase.Battle && !IsPaused)
            {
                float dt = Mathf.Min(Time.deltaTime, 0.05f) * TimeScale;
                BattleTime += dt;

                RefreshIntelFromCommanders();

                for (int i = 0; i < Squads.Count; i++)
                {
                    Squads[i].TickSimulation(dt, this);
                }

                Couriers.Tick(dt, this);
                TickPendingMerges();
                EnemyAI.Tick(dt, this);
                UpdateArrows(dt);
                CheckCommanderLoss();
                CheckVictoryCondition();
            }
            else
            {
                if (Phase == BattlePhase.Deployment)
                {
                    PlayerIntel.SeedInitialDeployment(Squads, 0f);
                }
                UpdateArrows(0f);
            }

            RefreshVisuals();
        }

        private void RefreshIntelFromCommanders()
        {
            PlayerIntel.RefreshFromCommanderLoS(GetCommander(Faction.Player), Squads, Map, BattleTime, RevealAll);
            EnemyIntel.RefreshFromCommanderLoS(GetCommander(Faction.Enemy), Squads, Map, BattleTime, false);
        }

        private void UpdateArrows(float dt)
        {
            for (int i = _arrows.Count - 1; i >= 0; i--)
            {
                ArrowProjectile ap = _arrows[i];
                if (ap == null || ap.Tick(dt, this))
                {
                    if (ap != null) Destroy(ap.gameObject);
                    _arrows.RemoveAt(i);
                }
            }
        }

        public void SpawnArrowVolley(Vector2 from, Vector2 to, bool visibleInFoW)
        {
            GameObject go = new GameObject("ArrowVolley");
            go.transform.SetParent(_fxContainer, false);
            ArrowProjectile ap = go.AddComponent<ArrowProjectile>();
            ap.Initialize(from, to, visibleInFoW);
            _arrows.Add(ap);
        }

        public void IssuePlayerOrders(List<Squad> selected, Vector2 destination, float facingDeg, bool hasCustomFacing, OrderStance stance, int targetEnemyId)
        {
            if (Phase != BattlePhase.Battle || selected == null || selected.Count == 0) return;

            Squad playerCmd = GetCommander(Faction.Player);
            bool cmdAlive = playerCmd != null && playerCmd.IsAlive && playerCmd.State != SquadState.Routing;

            // Compute lateral formation spread perpendicular to facing
            float rad = facingDeg * Mathf.Deg2Rad;
            Vector2 right = new Vector2(Mathf.Sin(rad), -Mathf.Cos(rad));

            int count = selected.Count;
            for (int i = 0; i < count; i++)
            {
                Squad s = selected[i];
                if (s == null || s.Faction != Faction.Player || !s.IsAlive || s.State == SquadState.Routing)
                    continue;

                float lateralOffset = count > 1 ? (i - (count - 1) * 0.5f) * 5.2f : 0f;
                Vector2 slotPos = Map.ClampToMapAndPassable(destination + right * lateralOffset, destination);

                SquadOrder order = new SquadOrder
                {
                    orderId = Couriers.AllocateOrderId(),
                    destination = slotPos,
                    targetFacingDeg = facingDeg,
                    hasCustomFacing = hasCustomFacing,
                    stance = stance,
                    targetEnemyId = targetEnemyId
                };

                if (s.Archetype.unitType == UnitType.Commander)
                {
                    // Commander responds instantaneously
                    s.ApplyOrder(order, Map);
                    LogDispatch($"Commander moving ({stance}).", new Color(0.98f, 0.90f, 0.55f));
                }
                else
                {
                    if (!cmdAlive)
                    {
                        LogDispatch("Cannot dispatch courier — Commander is incapacitated!", new Color(0.95f, 0.38f, 0.32f));
                        continue;
                    }
                    Couriers.DispatchOrder(Faction.Player, playerCmd, s, order, this);
                }
            }
        }

        public void IssuePlayerCustomPathOrders(List<Squad> selected, List<Vector2> path, float finalFacingDeg, OrderStance stance)
        {
            if (Phase != BattlePhase.Battle || selected == null || selected.Count == 0 || path == null || path.Count == 0)
                return;

            Squad playerCmd = GetCommander(Faction.Player);
            bool cmdAlive = playerCmd != null && playerCmd.IsAlive && playerCmd.State != SquadState.Routing;

            int count = selected.Count;
            for (int i = 0; i < count; i++)
            {
                Squad s = selected[i];
                if (s == null || s.Faction != Faction.Player || !s.IsAlive || s.State == SquadState.Routing)
                    continue;

                float lateralOffset = count > 1 ? (i - (count - 1) * 0.5f) * 4.8f : 0f;
                Vector2[] squadPath = new Vector2[path.Count];
                for (int p = 0; p < path.Count; p++)
                {
                    Vector2 tan;
                    if (p < path.Count - 1) tan = (path[p + 1] - path[p]);
                    else if (p > 0) tan = (path[p] - path[p - 1]);
                    else tan = Vector2.right;

                    Vector2 nrm = tan.sqrMagnitude > 0.001f ? new Vector2(tan.y, -tan.x).normalized : Vector2.down;
                    Vector2 pt = path[p] + nrm * lateralOffset;
                    squadPath[p] = Map != null ? Map.ClampToMapAndPassable(pt, path[p]) : pt;
                }

                SquadOrder order = new SquadOrder
                {
                    orderId = Couriers.AllocateOrderId(),
                    orderType = SquadOrderType.MoveOrAttack,
                    destination = squadPath[squadPath.Length - 1],
                    customWaypoints = squadPath,
                    targetFacingDeg = finalFacingDeg,
                    hasCustomFacing = true,
                    stance = stance,
                    targetEnemyId = -1
                };

                if (s.Archetype.unitType == UnitType.Commander)
                {
                    s.ApplyOrder(order, Map);
                    LogDispatch($"Commander marching along custom route ({stance}).", new Color(0.98f, 0.90f, 0.55f));
                }
                else
                {
                    if (!cmdAlive)
                    {
                        LogDispatch("Cannot dispatch courier — Commander is incapacitated!", new Color(0.95f, 0.38f, 0.32f));
                        continue;
                    }
                    Couriers.DispatchOrder(Faction.Player, playerCmd, s, order, this);
                }
            }
        }

        public void IssuePlayerAreaOrders(List<Squad> selected, SquadOrderType areaOrderType, List<Vector2> areaVertices)
        {
            if (Phase != BattlePhase.Battle || selected == null || selected.Count == 0) return;
            if (areaOrderType != SquadOrderType.SearchAndDestroy && areaOrderType != SquadOrderType.AreaProtection) return;
            if (areaVertices == null || areaVertices.Count < 3) return;

            Vector2[] poly = areaVertices.ToArray();
            Vector2 center = Squad.ComputePolygonCentroid(poly);
            float radius = Mathf.Max(2.5f, Squad.ComputePolygonRadius(poly, center));

            Vector2 baseAnchor = Map != null ? Map.ClampToMapAndPassable(center, center) : center;
            if (Map != null && !Map.IsPassable(baseAnchor))
            {
                baseAnchor = Map.FindOpenGround(center, Mathf.Max(4f, radius));
            }

            Squad playerCmd = GetCommander(Faction.Player);
            bool cmdAlive = playerCmd != null && playerCmd.IsAlive && playerCmd.State != SquadState.Routing;
            string modeName = areaOrderType == SquadOrderType.SearchAndDestroy ? "Search & Destroy" : "Area Protection";
            OrderStance stance = areaOrderType == SquadOrderType.SearchAndDestroy ? OrderStance.Advance : OrderStance.Hold;

            int count = selected.Count;
            for (int i = 0; i < count; i++)
            {
                Squad s = selected[i];
                if (s == null || s.Faction != Faction.Player || !s.IsAlive || s.State == SquadState.Routing)
                    continue;

                Vector2 toArea = baseAnchor - s.Position;
                float facingDeg = toArea.sqrMagnitude > 0.01f ? Mathf.Atan2(toArea.y, toArea.x) * Mathf.Rad2Deg : s.HeadingDeg;
                float rad = facingDeg * Mathf.Deg2Rad;
                Vector2 right = new Vector2(Mathf.Sin(rad), -Mathf.Cos(rad));
                float lateralOffset = count > 1 ? (i - (count - 1) * 0.5f) * 4.5f : 0f;

                Vector2 candidateAnchor = baseAnchor + right * lateralOffset;
                if (!Squad.IsPointInArea(candidateAnchor, poly, center, radius, 0.5f))
                    candidateAnchor = baseAnchor;
                Vector2 slotAnchor = Map != null ? Map.ClampToMapAndPassable(candidateAnchor, baseAnchor) : candidateAnchor;

                SquadOrder order = new SquadOrder
                {
                    orderId = Couriers.AllocateOrderId(),
                    orderType = areaOrderType,
                    destination = slotAnchor,
                    targetFacingDeg = facingDeg,
                    hasCustomFacing = true,
                    stance = stance,
                    targetEnemyId = -1,
                    areaVertices = (Vector2[])poly.Clone(),
                    areaCenter = center,
                    areaRadius = radius
                };

                if (s.Archetype.unitType == UnitType.Commander)
                {
                    s.ApplyOrder(order, Map);
                    LogDispatch($"Commander executing {modeName}.", new Color(0.98f, 0.90f, 0.55f));
                }
                else
                {
                    if (!cmdAlive)
                    {
                        LogDispatch("Cannot dispatch courier — Commander is incapacitated!", new Color(0.95f, 0.38f, 0.32f));
                        continue;
                    }
                    Couriers.DispatchOrder(Faction.Player, playerCmd, s, order, this);
                }
            }
        }

        public bool CanSplitSquad(Squad s, out string reason)
        {
            if (Skills == null || Skills.GetMaxSplitGeneration() <= 0)
            {
                reason = "Unlock Unit Splitting in the Skill Tree.";
                return false;
            }
            if (s == null || s.Faction != Faction.Player || !s.IsAlive)
            {
                reason = "Select an active friendly squad.";
                return false;
            }
            if (s.Archetype.unitType == UnitType.Commander)
            {
                reason = "Commander squad cannot split.";
                return false;
            }
            if (s.State == SquadState.Routing || s.IsInMelee)
            {
                reason = "Cannot split while routing or engaged in melee.";
                return false;
            }
            if (s.CurrentHP < s.Archetype.maxHP * 0.40f)
            {
                reason = "Requires >= 40% HP to split.";
                return false;
            }
            if (s.SplitGeneration >= Skills.GetMaxSplitGeneration())
            {
                reason = Skills.Profile.unitSplittingLv < 2
                    ? "Max splits reached (Lv 2 allows 2nd split)."
                    : "Detachment cannot split further.";
                return false;
            }
            reason = null;
            return true;
        }

        public void RequestSplitSelectedSquads()
        {
            if (Phase != BattlePhase.Deployment && Phase != BattlePhase.Battle) return;
            if (SelectedSquads.Count == 0) return;

            if (Skills == null || Skills.GetMaxSplitGeneration() <= 0)
            {
                LogDispatch("Unit Splitting is not unlocked in the Skill Tree.", new Color(0.95f, 0.72f, 0.42f));
                return;
            }

            var snapshot = new List<Squad>(SelectedSquads);
            Squad playerCmd = GetCommander(Faction.Player);
            bool cmdAlive = playerCmd != null && playerCmd.IsAlive && playerCmd.State != SquadState.Routing;

            for (int i = 0; i < snapshot.Count; i++)
            {
                Squad s = snapshot[i];
                if (!CanSplitSquad(s, out string reason))
                {
                    if (snapshot.Count == 1)
                        LogDispatch(reason, new Color(0.95f, 0.72f, 0.42f));
                    continue;
                }

                if (Phase == BattlePhase.Deployment)
                {
                    ExecuteSplitSquad(s);
                }
                else
                {
                    if (!cmdAlive)
                    {
                        LogDispatch("Cannot dispatch split courier — Commander incapacitated!", new Color(0.95f, 0.38f, 0.32f));
                        return;
                    }
                    SquadOrder splitOrder = new SquadOrder
                    {
                        orderId = Couriers.AllocateOrderId(),
                        orderType = SquadOrderType.Split,
                        destination = s.Position,
                        stance = s.ActiveStance,
                        targetEnemyId = -1
                    };
                    Couriers.DispatchOrder(Faction.Player, playerCmd, s, splitOrder, this);
                }
            }
        }

        public Squad ExecuteSplitSquad(Squad parent)
        {
            if (parent == null || !parent.IsAlive || parent.State == SquadState.Routing || parent.IsInMelee)
                return null;
            if (parent.CurrentHP < parent.Archetype.maxHP * 0.35f)
                return null;
            int maxGen = Skills != null ? Skills.GetMaxSplitGeneration() : 1;
            if (parent.SplitGeneration >= maxGen)
                return null;

            bool wasSelected = SelectedSquads.Contains(parent);
            float orgPenalty = Skills != null ? Skills.GetSplitOrgPenalty() : 10f;
            DetachmentStatResult dStats = SkillTreeStore.ComputeDetachmentStats(
                parent.Archetype.maxHP, parent.CurrentHP, parent.CurrentOrg,
                parent.Stats.baseStrength, parent.Stats.meleeStrength,
                parent.Archetype.width, parent.Archetype.depth, parent.Archetype.turnSpeedDeg,
                orgPenalty);

            int newGen = parent.SplitGeneration + 1;
            float newScale = parent.SizeScale * 0.5f;
            string prefix = string.IsNullOrEmpty(parent.SplitLineage)
                ? $"G{_nextSplitGroupId++}."
                : parent.SplitLineage;
            string linA = prefix + "A";
            string linB = prefix + "B";

            string baseName = parent.SquadName;
            string nameA = baseName + " A";
            string nameB = baseName + " B";

            float rad = parent.HeadingDeg * Mathf.Deg2Rad;
            Vector2 side = new Vector2(-Mathf.Sin(rad), Mathf.Cos(rad));
            float sep = Mathf.Max(1.9f, dStats.width * 0.65f);

            Vector2 posA = parent.Position + side * sep;
            Vector2 posB = parent.Position - side * sep;
            if (Phase == BattlePhase.Deployment)
            {
                Rect r = BattlefieldMap.PlayerDeployRect;
                posA = new Vector2(Mathf.Clamp(posA.x, r.xMin + 1.5f, r.xMax - 1.5f), Mathf.Clamp(posA.y, r.yMin + 1.5f, r.yMax - 1.5f));
                posB = new Vector2(Mathf.Clamp(posB.x, r.xMin + 1.5f, r.xMax - 1.5f), Mathf.Clamp(posB.y, r.yMin + 1.5f, r.yMax - 1.5f));
            }
            if (Map != null)
            {
                posA = Map.ClampToMapAndPassable(posA, parent.Position);
                posB = Map.ClampToMapAndPassable(posB, parent.Position);
            }

            Squad childA = new Squad(_nextSquadId++, nameA, parent, dStats, posA, parent.HeadingDeg, newGen, linA, newScale);
            Squad childB = new Squad(_nextSquadId++, nameB, parent, dStats, posB, parent.HeadingDeg, newGen, linB, newScale);

            UnregisterSquadAndViews(parent);
            RegisterSquadAndViews(childA);
            RegisterSquadAndViews(childB);

            if (_campaignPlayerSlotBySquadId.TryGetValue(parent.SquadId, out int pSplitSlot))
            {
                _campaignPlayerSlotBySquadId.Remove(parent.SquadId);
                _campaignPlayerSlotBySquadId[childA.SquadId] = pSplitSlot;
                _campaignPlayerSlotBySquadId[childB.SquadId] = pSplitSlot;
            }
            else if (_campaignEnemySlotBySquadId.TryGetValue(parent.SquadId, out int eSplitSlot))
            {
                _campaignEnemySlotBySquadId.Remove(parent.SquadId);
                _campaignEnemySlotBySquadId[childA.SquadId] = eSplitSlot;
                _campaignEnemySlotBySquadId[childB.SquadId] = eSplitSlot;
            }

            if (wasSelected)
            {
                SelectedSquads.Add(childA);
                SelectedSquads.Add(childB);
            }

            if (Phase == BattlePhase.Deployment)
            {
                PlayerIntel.SeedInitialDeployment(Squads, BattleTime);
            }
            else
            {
                PlayerIntel.FriendlyReports[childA.SquadId] = childA.CreateReport(BattleTime, IsInPlayerCommanderLoS(childA.Position));
                PlayerIntel.FriendlyReports[childB.SquadId] = childB.CreateReport(BattleTime, IsInPlayerCommanderLoS(childB.Position));
            }

            LogDispatch($"{baseName} split into {nameA} and {nameB}!", new Color(0.95f, 0.85f, 0.55f));
            Audio?.PlayHorn();
            return childA;
        }

        public bool TryFindMergePair(List<Squad> selected, out Squad a, out Squad b, out string reason)
        {
            a = null;
            b = null;
            if (Skills == null || !Skills.CanMergeSquads)
            {
                reason = "Requires Unit Splitting Lv 2.";
                return false;
            }
            if (selected == null || selected.Count == 0)
            {
                reason = "Select detachment(s) to merge.";
                return false;
            }

            if (selected.Count >= 2)
            {
                for (int i = 0; i < selected.Count; i++)
                {
                    for (int j = i + 1; j < selected.Count; j++)
                    {
                        if (Squad.AreMergeSisters(selected[i], selected[j]) &&
                            selected[i].IsAlive && selected[j].IsAlive &&
                            selected[i].State != SquadState.Routing && selected[j].State != SquadState.Routing &&
                            !selected[i].IsInMelee && !selected[j].IsInMelee)
                        {
                            a = selected[i];
                            b = selected[j];
                            reason = null;
                            return true;
                        }
                    }
                }
                reason = "Selected units are not eligible sister detachments.";
                return false;
            }

            Squad s = selected[0];
            if (s != null && s.IsAlive && s.SplitGeneration > 0 && s.State != SquadState.Routing && !s.IsInMelee)
            {
                Squad bestPartner = null;
                float bestDist = 18f;
                for (int i = 0; i < Squads.Count; i++)
                {
                    Squad cand = Squads[i];
                    if (Squad.AreMergeSisters(s, cand) && cand.IsAlive &&
                        cand.State != SquadState.Routing && !cand.IsInMelee)
                    {
                        float d = Vector2.Distance(s.Position, cand.Position);
                        if (d < bestDist)
                        {
                            bestDist = d;
                            bestPartner = cand;
                        }
                    }
                }
                if (bestPartner != null)
                {
                    a = s;
                    b = bestPartner;
                    reason = null;
                    return true;
                }
            }

            reason = "No matching sister detachment within 18u.";
            return false;
        }

        public void RequestMergeSelectedSquads()
        {
            if (Phase != BattlePhase.Deployment && Phase != BattlePhase.Battle) return;
            if (!TryFindMergePair(SelectedSquads, out Squad a, out Squad b, out string reason))
            {
                if (!string.IsNullOrEmpty(reason) && SelectedSquads.Count > 0)
                    LogDispatch(reason, new Color(0.95f, 0.72f, 0.42f));
                return;
            }

            if (Phase == BattlePhase.Deployment)
            {
                ExecuteMergeSquads(a, b);
                return;
            }

            Squad playerCmd = GetCommander(Faction.Player);
            if (playerCmd == null || !playerCmd.IsAlive || playerCmd.State == SquadState.Routing)
            {
                LogDispatch("Cannot dispatch merge couriers — Commander incapacitated!", new Color(0.95f, 0.38f, 0.32f));
                return;
            }

            Vector2 midpoint = Map != null ? Map.ClampToMapAndPassable((a.Position + b.Position) * 0.5f, a.Position) : (a.Position + b.Position) * 0.5f;
            Couriers.DispatchOrder(Faction.Player, playerCmd, a, new SquadOrder
            {
                orderId = Couriers.AllocateOrderId(),
                orderType = SquadOrderType.Merge,
                mergePartnerId = b.SquadId,
                destination = midpoint,
                stance = OrderStance.Hold,
                targetEnemyId = -1
            }, this);
            Couriers.DispatchOrder(Faction.Player, playerCmd, b, new SquadOrder
            {
                orderId = Couriers.AllocateOrderId(),
                orderType = SquadOrderType.Merge,
                mergePartnerId = a.SquadId,
                destination = midpoint,
                stance = OrderStance.Hold,
                targetEnemyId = -1
            }, this);
        }

        public Squad BeginOrCompleteMerge(Squad squad, int partnerId)
        {
            Squad partner = FindSquad(partnerId);
            if (squad == null || partner == null || !Squad.AreMergeSisters(squad, partner) ||
                !squad.IsAlive || !partner.IsAlive ||
                squad.State == SquadState.Routing || partner.State == SquadState.Routing ||
                squad.IsInMelee || partner.IsInMelee)
            {
                if (squad != null) squad.PendingMergePartnerId = -1;
                return squad;
            }

            if (Vector2.Distance(squad.Position, partner.Position) <= 4.2f)
            {
                return ExecuteMergeSquads(squad, partner);
            }

            squad.PendingMergePartnerId = partnerId;
            squad.ApplyOrder(new SquadOrder
            {
                orderId = Couriers.AllocateOrderId(),
                orderType = SquadOrderType.Merge,
                mergePartnerId = partnerId,
                destination = partner.Position,
                stance = OrderStance.Hold,
                targetEnemyId = -1
            }, Map);
            return squad;
        }

        private void TickPendingMerges()
        {
            for (int i = 0; i < Squads.Count; i++)
            {
                Squad a = Squads[i];
                if (a == null || !a.IsAlive || a.PendingMergePartnerId < 0) continue;
                Squad b = FindSquad(a.PendingMergePartnerId);
                if (b == null || !b.IsAlive || b.State == SquadState.Routing || b.IsInMelee ||
                    a.State == SquadState.Routing || a.IsInMelee || !Squad.AreMergeSisters(a, b))
                {
                    a.PendingMergePartnerId = -1;
                    continue;
                }

                if (Vector2.Distance(a.Position, b.Position) <= 4.2f)
                {
                    ExecuteMergeSquads(a, b);
                    return;
                }
            }
        }

        public Squad ExecuteMergeSquads(Squad a, Squad b)
        {
            if (a == null || b == null || !Squad.AreMergeSisters(a, b)) return null;

            bool selectMerged = SelectedSquads.Contains(a) || SelectedSquads.Contains(b);
            Vector2 mid = (a.Position + b.Position) * 0.5f;
            if (Map != null) mid = Map.ClampToMapAndPassable(mid, a.Position);

            int mergedGen = Mathf.Max(0, a.SplitGeneration - 1);
            string mergedLineage = mergedGen > 0 && a.SplitLineage.Length > 1
                ? a.SplitLineage.Substring(0, a.SplitLineage.Length - 1)
                : "";
            float mergedScale = Mathf.Min(1f, a.SizeScale + b.SizeScale);

            string cleanName = a.SquadName;
            if (cleanName.EndsWith(" A") || cleanName.EndsWith(" B"))
                cleanName = cleanName.Substring(0, cleanName.Length - 2);

            Squad reunited = new Squad(_nextSquadId++, cleanName, a, b, mid, a.HeadingDeg, mergedGen, mergedLineage, mergedScale);

            UnregisterSquadAndViews(a);
            UnregisterSquadAndViews(b);
            RegisterSquadAndViews(reunited);

            if (_campaignPlayerSlotBySquadId.TryGetValue(a.SquadId, out int pMergeSlot))
            {
                _campaignPlayerSlotBySquadId.Remove(a.SquadId);
                _campaignPlayerSlotBySquadId.Remove(b.SquadId);
                _campaignPlayerSlotBySquadId[reunited.SquadId] = pMergeSlot;
            }
            else if (_campaignEnemySlotBySquadId.TryGetValue(a.SquadId, out int eMergeSlot))
            {
                _campaignEnemySlotBySquadId.Remove(a.SquadId);
                _campaignEnemySlotBySquadId.Remove(b.SquadId);
                _campaignEnemySlotBySquadId[reunited.SquadId] = eMergeSlot;
            }

            if (selectMerged)
            {
                SelectedSquads.Add(reunited);
            }

            if (Phase == BattlePhase.Deployment)
            {
                PlayerIntel.SeedInitialDeployment(Squads, BattleTime);
            }
            else
            {
                PlayerIntel.FriendlyReports[reunited.SquadId] = reunited.CreateReport(BattleTime, IsInPlayerCommanderLoS(reunited.Position));
            }

            LogDispatch($"Detachments reunited as {reunited.SquadName}!", new Color(0.65f, 0.92f, 0.65f));
            Audio?.PlayHorn();
            return reunited;
        }

        public void OnSquadRouted(Squad s)
        {
            if (s.Faction == Faction.Player)
            {
                if (s.InOwnCommanderLoS || s.Archetype.unitType == UnitType.Commander)
                {
                    LogDispatch($"WARNING: {s.SquadName} has broken and is routing!", new Color(0.95f, 0.40f, 0.30f));
                    Audio?.PlayRoutAlert();
                }
                else
                {
                    s.TrySendUrgentReport(this, $"URGENT: {s.SquadName} has broken and is routing!");
                }
            }
            else if (s.InOwnCommanderLoS || IsInPlayerCommanderLoS(s.Position))
            {
                LogDispatch($"{s.SquadName} has broken and routed!", new Color(0.60f, 0.92f, 0.55f));
            }
        }

        public void OnSquadDestroyed(Squad s)
        {
            if (s.Faction == Faction.Player && IsInPlayerCommanderLoS(s.Position))
            {
                LogDispatch($"LOST: {s.SquadName} has been destroyed!", new Color(0.95f, 0.28f, 0.28f));
            }
            else if (s.Faction == Faction.Enemy && IsInPlayerCommanderLoS(s.Position))
            {
                LogDispatch($"{s.SquadName} has been annihilated!", new Color(0.60f, 0.95f, 0.55f));
            }
        }

        public void OnSquadRallied(Squad s)
        {
            if (s.Faction == Faction.Player && IsInPlayerCommanderLoS(s.Position))
            {
                LogDispatch($"{s.SquadName} has rallied and reformed!", new Color(0.65f, 0.90f, 0.95f));
            }
        }

        private void CheckCommanderLoss()
        {
            Squad playerCmd = GetCommander(Faction.Player);
            if (!_playerCommanderShocked && (playerCmd == null || !playerCmd.IsAlive || playerCmd.State == SquadState.Routing))
            {
                _playerCommanderShocked = true;
                for (int i = 0; i < Squads.Count; i++)
                {
                    if (Squads[i].Faction == Faction.Player && Squads[i].SquadId != playerCmd?.SquadId)
                        Squads[i].ApplyCommanderLostShock();
                }
                LogDispatch("CRITICAL: Your Commander has fallen/routed! Army morale shaken & couriers halted!", new Color(1f, 0.30f, 0.25f));
                Audio?.PlayRoutAlert();
            }

            Squad enemyCmd = GetCommander(Faction.Enemy);
            if (!_enemyCommanderShocked && (enemyCmd == null || !enemyCmd.IsAlive || enemyCmd.State == SquadState.Routing))
            {
                _enemyCommanderShocked = true;
                for (int i = 0; i < Squads.Count; i++)
                {
                    if (Squads[i].Faction == Faction.Enemy && Squads[i].SquadId != enemyCmd?.SquadId)
                        Squads[i].ApplyCommanderLostShock();
                }
                if (enemyCmd != null && IsInPlayerCommanderLoS(enemyCmd.Position))
                {
                    LogDispatch("Enemy Commander has fallen/routed! Their command is in chaos!", new Color(0.55f, 0.96f, 0.55f));
                }
            }
        }

        private void CheckVictoryCondition()
        {
            int playerCombatActive = CountActiveCombatSquads(Faction.Player);
            int enemyCombatActive = CountActiveCombatSquads(Faction.Enemy);

            if (enemyCombatActive == 0)
            {
                Phase = BattlePhase.Victory;
                RevealAll = true;
                IsPaused = true;
                if (!_battleOutcomeRewarded && Skills != null)
                {
                    _battleOutcomeRewarded = true;
                    LastBattlePointsAwarded = Skills.AwardBattleOutcome(true);
                }
                RefreshIntelFromCommanders();
                Audio?.PlayHorn();
                Audio?.SetMusicPhase(BattlePhase.Victory);
                LogDispatch($"VICTORY! +{LastBattlePointsAwarded} Skill Points earned!", new Color(0.55f, 0.98f, 0.55f));
            }
            else if (playerCombatActive == 0)
            {
                Phase = BattlePhase.Defeat;
                RevealAll = true;
                IsPaused = true;
                if (!_battleOutcomeRewarded && Skills != null)
                {
                    _battleOutcomeRewarded = true;
                    LastBattlePointsAwarded = Skills.AwardBattleOutcome(false);
                }
                RefreshIntelFromCommanders();
                Audio?.PlayRoutAlert();
                Audio?.SetMusicPhase(BattlePhase.Defeat);
                LogDispatch($"DEFEAT — +{LastBattlePointsAwarded} Skill Point earned from battle.", new Color(0.98f, 0.35f, 0.35f));
            }
        }

        public int CountActiveCombatSquads(Faction faction)
        {
            int count = 0;
            for (int i = 0; i < Squads.Count; i++)
            {
                Squad s = Squads[i];
                if (s.Faction == faction && s.Archetype.unitType != UnitType.Commander &&
                    s.IsAlive && s.State != SquadState.Routing)
                {
                    count++;
                }
            }
            return count;
        }

        public int CountTotalCombatSquads(Faction faction)
        {
            int count = 0;
            for (int i = 0; i < Squads.Count; i++)
            {
                if (Squads[i].Faction == faction && Squads[i].Archetype.unitType != UnitType.Commander)
                    count++;
            }
            return count;
        }

        public Squad GetCommander(Faction faction)
        {
            for (int i = 0; i < Squads.Count; i++)
            {
                if (Squads[i].Faction == faction && Squads[i].Archetype.unitType == UnitType.Commander)
                    return Squads[i];
            }
            return null;
        }

        public Squad FindSquad(int id)
        {
            for (int i = 0; i < Squads.Count; i++)
            {
                if (Squads[i].SquadId == id) return Squads[i];
            }
            return null;
        }

        public FactionIntel GetIntel(Faction f) => f == Faction.Player ? PlayerIntel : EnemyIntel;

        public bool IsInPlayerCommanderLoS(Vector2 pos)
        {
            if (RevealAll) return true;
            Squad cmd = GetCommander(Faction.Player);
            if (cmd == null || !cmd.IsAlive) return false;
            return Map.HasLineOfSight(cmd.Position, pos, cmd.GetEffectiveVisionRange(Map));
        }

        public void SelectSingleSquad(Squad s)
        {
            SelectedSquads.Clear();
            if (s != null && s.Faction == Faction.Player)
            {
                SelectedSquads.Add(s);
            }
        }

        public void ToggleSelectSquad(Squad s)
        {
            if (s == null || s.Faction != Faction.Player) return;
            if (SelectedSquads.Contains(s))
                SelectedSquads.Remove(s);
            else
                SelectedSquads.Add(s);
        }

        public void LogDispatch(string text, Color color)
        {
            DispatchLog.Insert(0, new DispatchMessage
            {
                battleTime = BattleTime,
                text = text,
                color = color
            });
            if (DispatchLog.Count > 50)
            {
                DispatchLog.RemoveAt(DispatchLog.Count - 1);
            }
        }

        private void RefreshVisuals()
        {
            for (int i = 0; i < Squads.Count; i++)
            {
                Squad s = Squads[i];
                bool isSelected = SelectedSquads.Contains(s);
                bool liveVisible = Phase == BattlePhase.Deployment
                    ? s.Faction == Faction.Player
                    : RevealAll || IsSquadLiveVisibleToPlayer(s);

                if (_squadViews.TryGetValue(s.SquadId, out SquadView sv) && sv != null)
                {
                    sv.Refresh(s, liveVisible, isSelected, this);
                }

                if (_ghostViews.TryGetValue(s.SquadId, out GhostMarkerView gv) && gv != null)
                {
                    SquadReport rep = GetPlayerReportFor(s);
                    bool showGhost = Phase == BattlePhase.Battle && !liveVisible && rep != null;
                    gv.Refresh(rep, showGhost, isSelected, BattleTime);
                }
            }
        }

        private bool IsSquadLiveVisibleToPlayer(Squad s)
        {
            if (!s.IsAlive) return false;
            var dict = s.Faction == Faction.Player ? PlayerIntel.FriendlyReports : PlayerIntel.EnemyReports;
            return dict.TryGetValue(s.SquadId, out SquadReport rep) && rep.isLiveVisible;
        }

        private SquadReport GetPlayerReportFor(Squad s)
        {
            var dict = s.Faction == Faction.Player ? PlayerIntel.FriendlyReports : PlayerIntel.EnemyReports;
            return dict.TryGetValue(s.SquadId, out SquadReport rep) ? rep : null;
        }
    }
}
