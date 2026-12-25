using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

namespace WarGame.Campaign
{
    /// <summary>
    /// GPU-accelerated grand-strategy world map renderer for Congia.
    /// Renders the 4K antique parchment atlas through WarGame/CongiaWorldMap with a 512x3 dynamic LUT,
    /// zoom-adaptive CK3/Imperator watercolor borders, ornate parchment surround frame (double-rule checkered
    /// border, "CONGIA" swallowtail cartouche, 8-point compass rose, scale bar, burnt-edge vignette),
    /// O(1) pixel-exact province picking, 60 FPS free-roaming army/ship tokens with pooled dust & water-wake
    /// trails, split land/sea curved march paths, and zero-allocation pooled world-space overlays.
    /// </summary>
    public partial class WorldMapRenderer : MonoBehaviour
    {
        private const int LutWidth = 512;
        private const int LutHeight = 3;
        private const int MaxKingdomLabelSlots = 16;
        private const int DynamicSettlementLabelPoolSize = 48;
        private const int SiegeBadgePoolSize = 24;
        private const int TradeArcPoolSize = 24;
        private const int TradeArcSegments = 12;
        private const int TrailParticlePoolSize = 64;
        private const int PathSegmentPoolSize = 8;

        // Ornate surround frame extents around playable [0..worldWidth] x [0..worldHeight]
        public const float FrameMargin = 8.0f;

        // Z-plane layering (Camera at Z = -20 looking toward +Z)
        private const float SurroundZ = 2.2f;
        private const float QuadZ = 2.0f;
        private const float FrameOrnamentZ = 1.6f;
        private const float FrameTextZ = 1.55f;
        private const float TradeArcZ = 1.4f;
        private const float MarchPathZ = 1.2f;
        private const float SettlementZ = 1.0f;
        private const float KingdomLabelZ = 0.8f;
        private const float SettlementLabelZ = 0.6f;
        private const float SiegeZ = 0.5f;
        private const float TrailParticleZ = 0.42f;
        private const float AiArmyZ = 0.3f;
        private const float PlayerArmyZ = 0.1f;
        private const float FocusLabelZ = 0.0f;

        // Antique cartographic palette (harmonized with BattlefieldPainter.cs)
        private static readonly Color InkDark = new Color(0.16f, 0.11f, 0.07f, 0.92f);
        private static readonly Color FrameInk = new Color(0.20f, 0.14f, 0.09f, 1f);
        private static readonly Color PaperBase = new Color(0.89f, 0.82f, 0.65f, 1f);
        private static readonly Color RibbonFill = new Color(0.94f, 0.89f, 0.75f, 1f);
        private static readonly Color RibbonShade = new Color(0.80f, 0.72f, 0.55f, 1f);
        private static readonly Color CompassRed = new Color(0.55f, 0.22f, 0.16f, 1f);
        private static readonly Color KingdomInk = new Color(0.15f, 0.10f, 0.06f, 0.86f);
        private static readonly Color ParchmentHalo = new Color(0.95f, 0.90f, 0.76f, 0.72f);
        private static readonly Color FocusInk = new Color(0.99f, 0.95f, 0.84f, 0.98f);
        private static readonly Color FocusHalo = new Color(0.12f, 0.08f, 0.05f, 0.88f);
        private static readonly Color GoldHighlight = new Color(0.97f, 0.82f, 0.30f, 1f);
        private static readonly Color CapitalTint = new Color(0.98f, 0.84f, 0.32f, 1f);
        private static readonly Color PlayerSettlementTint = new Color(0.99f, 0.91f, 0.56f, 1f);
        private static readonly Color MarketSettlementTint = new Color(0.46f, 0.92f, 0.60f, 1f);
        private static readonly Color DefaultSettlementTint = new Color(0.92f, 0.86f, 0.72f, 0.94f);
        private static readonly Color LandPathGold = new Color(0.98f, 0.84f, 0.32f, 0.94f);
        private static readonly Color LandPathHostile = new Color(0.94f, 0.24f, 0.18f, 0.94f);
        private static readonly Color SeaPathBlue = new Color(0.32f, 0.68f, 0.92f, 0.92f);
        private static readonly Color HoverLandGold = new Color(0.96f, 0.90f, 0.56f, 0.78f);
        private static readonly Color HoverLandHostile = new Color(0.95f, 0.30f, 0.22f, 0.85f);
        private static readonly Color HoverSeaBlue = new Color(0.44f, 0.78f, 0.96f, 0.80f);
        private static readonly Color DustPuffTint = new Color(0.76f, 0.66f, 0.48f, 0.58f);
        private static readonly Color WakeRippleTint = new Color(0.92f, 0.96f, 0.98f, 0.68f);

        private static readonly Color[] FallbackKingdomPalette =
        {
            new Color(0.76f, 0.30f, 0.24f, 1f),
            new Color(0.28f, 0.48f, 0.72f, 1f),
            new Color(0.32f, 0.60f, 0.38f, 1f),
            new Color(0.78f, 0.62f, 0.24f, 1f),
            new Color(0.56f, 0.34f, 0.64f, 1f),
            new Color(0.26f, 0.60f, 0.62f, 1f),
            new Color(0.74f, 0.44f, 0.22f, 1f),
            new Color(0.58f, 0.52f, 0.32f, 1f)
        };

        // Cached procedural overlay sprites
        private static Sprite _capitalCrownSprite;
        private static Sprite _cityBastionSprite;
        private static Sprite _townKeepSprite;
        private static Sprite _villageDotSprite;
        private static Sprite _armyBannerSprite;
        private static Sprite _armyRimSprite;
        private static Sprite _armyShipSprite;
        private static Sprite _armyShipHullSprite;
        private static Sprite _siegeSwordsSprite;
        private static Sprite _marketRingSprite;
        private static Sprite _dustPuffSprite;
        private static Sprite _wakeRippleSprite;
        private static Sprite _ribbonCartoucheSprite;
        private static Sprite _compassRoseSprite;
        private static Sprite _scaleBarSprite;
        private static Texture2D _dashedLineTex;

        private CongiaWorldBlueprint _world;
        private Font _labelFont;
        private Font _displayFont;

        private float _worldWidth = 200f;
        private float _worldHeight = 100.8f;

        private GameObject _rootGo;
        private Mesh _quadMesh;
        private Mesh _surroundMesh;
        private Material _mapMaterial;
        private Material _surroundMaterial;
        private Material _lineMaterial;
        private Material _dashedLineMaterial;

        private Texture2D _parchmentTex;
        private Texture2D _provinceIdTex;
        private Texture2D _provinceLutTex;
        private Texture2D _surroundTex;
        private Color32[] _idPixels;
        private int _idTexW;
        private int _idTexH;
        private Color32[] _lutPixels;

        // Cached render arguments for MarkDirty() & LateUpdate LOD updates
        private CampaignState _lastState;
        private CampaignMapView _lastActiveView = CampaignMapView.Campaign;
        private MapMode _lastMapMode = MapMode.Political;
        private int _lastEconomyGoodId = -1;
        private int _lastSelectedFiefId = -1;
        private int _lastHoveredFiefId = -1;
        private int _lastPreviewKingdomId = -1;
        private int _lastOwnershipSignature = int.MinValue;
        private bool _isDirty = true;
        private bool _isInitialized;
        private int _fastTransformUpdatedFrame = -1;
        private bool _playerIsPursuing;

        // Cached lookups (reused, zero per-frame alloc)
        private readonly HashSet<int> _marketCenterFiefIds = new HashSet<int>();
        private readonly Dictionary<int, Vector2> _kingdomCentroids = new Dictionary<int, Vector2>(16);
        private readonly Dictionary<int, Color> _kingdomColorCache = new Dictionary<int, Color>(16);
        private readonly Dictionary<int, Color> _lordColorCache = new Dictionary<int, Color>(128);
        private readonly Dictionary<int, int> _fiefArmyStackCounts = new Dictionary<int, int>(64);
        private readonly Dictionary<int, int> _fiefArmyStackCursor = new Dictionary<int, int>(64);
        private readonly Dictionary<int, Vector2> _lastTrailPosByLord = new Dictionary<int, Vector2>(96);
        private readonly Dictionary<int, Vector2> _renderedBannerPosByLord = new Dictionary<int, Vector2>(96);
        private readonly Dictionary<int, Vector2> _centroidSum = new Dictionary<int, Vector2>(16);
        private readonly Dictionary<int, float> _centroidWeight = new Dictionary<int, float>(16);
        private readonly List<int> _activeKingdomIds = new List<int>(16);
        private readonly List<Rect> _placedLabelRects = new List<Rect>(48);
        private readonly Vector3[] _arcPointBuffer = new Vector3[TradeArcSegments];
        private readonly List<Vector3> _marchPointBuffer = new List<Vector3>(128);
        private readonly List<ArmyWaypoint> _hoverWaypointBuffer = new List<ArmyWaypoint>(128);
        private readonly List<int> _hoverPreviewPath = new List<int>(32);
        private bool _hoverPreviewHostile;

        // Pooled world-space objects
        private struct SettlementMarkerSlot
        {
            public int fiefId;
            public Vector2 worldPos;
            public FiefTier tier;
            public bool isMarketCenter;
            public GameObject go;
            public Transform tr;
            public SpriteRenderer icon;
            public SpriteRenderer marketRing;
        }

        private class HaloLabelSlot
        {
            public GameObject root;
            public Transform tr;
            public TextMesh mainText;
            public MeshRenderer mainRenderer;
            public TextMesh haloA;
            public TextMesh haloB;
            public string cachedText;
            public float baseWorldHeight;
            public int boundId;
        }

        private class ArmyBannerSlot
        {
            public GameObject root;
            public Transform tr;
            public SpriteRenderer rim;
            public SpriteRenderer shield;
            public SpriteRenderer icon;
            public TextMesh countText;
            public MeshRenderer countRenderer;
            public int boundLordId;
            public int cachedCount = -1;
            public bool isMoving;
            public bool isAtSea;
            public bool isPlayer;
            public bool isRuler;
            public Vector2 basePos;
            public float phase;
            public float walkCyclePhase;
            public float headingDeg;
        }

        private class SiegeBadgeSlot
        {
            public GameObject root;
            public Transform tr;
            public SpriteRenderer ring;
            public SpriteRenderer swords;
            public int boundFiefId;
        }

        private class TrailParticleSlot
        {
            public GameObject go;
            public Transform tr;
            public SpriteRenderer sr;
            public bool active;
            public bool isWake;
            public float age;
            public float lifetime;
            public float startScale;
            public float endScale;
            public Color baseColor;
        }

        private readonly List<SettlementMarkerSlot> _settlementMarkers = new List<SettlementMarkerSlot>(400);
        private readonly List<HaloLabelSlot> _kingdomLabels = new List<HaloLabelSlot>(MaxKingdomLabelSlots);
        private readonly List<HaloLabelSlot> _capitalLabels = new List<HaloLabelSlot>(8);
        private readonly List<HaloLabelSlot> _dynamicSettlementLabels = new List<HaloLabelSlot>(DynamicSettlementLabelPoolSize);
        private HaloLabelSlot _focusLabel;

        private readonly List<ArmyBannerSlot> _armyPool = new List<ArmyBannerSlot>(96);
        private readonly List<SiegeBadgeSlot> _siegePool = new List<SiegeBadgeSlot>(SiegeBadgePoolSize);
        private readonly List<LineRenderer> _tradeArcPool = new List<LineRenderer>(TradeArcPoolSize);
        private readonly List<TrailParticleSlot> _trailPool = new List<TrailParticleSlot>(TrailParticlePoolSize);
        private readonly List<LineRenderer> _playerPathSegments = new List<LineRenderer>(PathSegmentPoolSize);
        private readonly List<LineRenderer> _hoverPathSegments = new List<LineRenderer>(PathSegmentPoolSize);
        private int _trailCursor;

        private Transform _frameContainer;
        private Transform _settlementContainer;
        private Transform _labelContainer;
        private Transform _armyContainer;
        private Transform _trailContainer;
        private Transform _siegeContainer;
        private Transform _routeContainer;

        private SpriteRenderer _playerTargetRing;

        private float _lastLodZoom = -1f;
        private Vector2 _lastLabelCamPos = new Vector2(-9999f, -9999f);
        private float _lastLabelCamZoom = -1f;
        private bool _forceLabelRebuild = true;

        public CongiaWorldBlueprint World => _world;
        public float WorldWidth => _worldWidth;
        public float WorldHeight => _worldHeight;
        public MapMode CurrentMapMode => _lastMapMode;
        public int SelectedFiefId => _lastSelectedFiefId;
        public int HoveredFiefId => _lastHoveredFiefId;
        public bool IsInitialized => _isInitialized;
        public bool IsVisible => _rootGo != null && _rootGo.activeSelf;

        public void Initialize(CongiaWorldBlueprint world, BloodlinesUITheme theme = null)
        {
            if (_isInitialized)
            {
                Cleanup();
            }

            _world = world ?? CongiaWorldBlueprint.LoadFromResources();
            _labelFont = (theme != null && theme.bodyFont != null) ? theme.bodyFont : ProceduralArt.GetGameFont();
            _displayFont = (theme != null && theme.displayFont != null) ? theme.displayFont : _labelFont;

            if (_world != null)
            {
                _world.BuildLookupCache();
                _worldWidth = _world.worldWidth > 1f ? _world.worldWidth : 200f;
                _worldHeight = _world.worldHeight > 1f ? _world.worldHeight : 100.8f;

                _marketCenterFiefIds.Clear();
                if (_world.markets != null)
                {
                    for (int i = 0; i < _world.markets.Count; i++)
                    {
                        if (_world.markets[i] != null && _world.markets[i].centerFiefId > 0)
                            _marketCenterFiefIds.Add(_world.markets[i].centerFiefId);
                    }
                }
            }

            EnsureProceduralSprites();
            LoadMapTexturesAndCreateMaterial();

            _rootGo = new GameObject("CongiaWorldMapRoot");
            _rootGo.transform.SetParent(transform, false);

            CreateWorldQuad();
            CreateOverlayContainers();
            BuildOrnateSurroundFrame();
            BuildSettlementMarkers();
            BuildLabelPools();
            BuildSiegePool();
            BuildTournamentPool();
            BuildTradeArcPool();
            BuildMarchPathRenderers();
            BuildTrailParticlePool();
            InitIntelFog();

            ComputeKingdomCentroids(null);

            _isInitialized = true;
            _isDirty = true;
            _forceLabelRebuild = true;

            // Render initial political preview immediately so setup screen is live on frame 1
            RefreshVisuals(null, MapMode.Political, -1, -1, -1);
        }

        public void MarkDirty()
        {
            _isDirty = true;
            _forceLabelRebuild = true;
        }

        public void SetVisible(bool visible)
        {
            if (_rootGo != null && _rootGo.activeSelf != visible)
            {
                _rootGo.SetActive(visible);
                if (visible)
                {
                    _lastLodZoom = -1f;
                    _forceLabelRebuild = true;
                }
            }
        }

        public int GetFiefAtWorldPos(Vector2 worldPos)
        {
            if (!_isInitialized || _idPixels == null || _idTexW <= 0 || _idTexH <= 0)
                return 0;

            if (worldPos.x < 0f || worldPos.x > _worldWidth || worldPos.y < 0f || worldPos.y > _worldHeight)
                return 0;

            float u = worldPos.x / _worldWidth;
            float v = worldPos.y / _worldHeight;
            int px = Mathf.Clamp(Mathf.FloorToInt(u * _idTexW), 0, _idTexW - 1);
            int py = Mathf.Clamp(Mathf.FloorToInt(v * _idTexH), 0, _idTexH - 1);

            Color32 sample = _idPixels[py * _idTexW + px];
            if (sample.a <= 191)
                return 0;

            return sample.r + (sample.g << 8);
        }

        public bool TryGetFiefWorldPos(int fiefId, out Vector2 worldPos)
        {
            if (_world != null && fiefId > 0)
            {
                CongiaFiefDef def = _world.GetFief(fiefId);
                if (def != null)
                {
                    worldPos = new Vector2(def.worldX, def.worldY);
                    return true;
                }
            }
            worldPos = new Vector2(_worldWidth * 0.5f, _worldHeight * 0.5f);
            return false;
        }

        public Vector2 GetKingdomCentroid(int kingdomId)
        {
            if (_kingdomCentroids.TryGetValue(kingdomId, out Vector2 c))
                return c;

            if (_world != null)
            {
                CongiaKingdomDef kDef = _world.GetKingdom(kingdomId);
                if (kDef != null && TryGetFiefWorldPos(kDef.capitalFiefId, out Vector2 capPos))
                    return capPos;
            }

            return new Vector2(_worldWidth * 0.5f, _worldHeight * 0.5f);
        }

        /// <summary>
        /// Picks the closest active non-player army banner within maxRadius (scaled gently with camera zoom),
        /// prioritizing hostile armies currently at war with the player's kingdom. Returns lordId or -1.
        /// </summary>
        public int TryPickArmyAtWorldPos(CampaignState state, Vector2 worldPos, float maxRadius = 2.6f)
        {
            if (!_isInitialized || state == null || state.lords == null)
                return -1;

            Camera cam = Camera.main;
            float zoom = cam != null ? cam.orthographicSize : (_lastLodZoom > 0f ? _lastLodZoom : 28f);
            float zoomScale = ComputeZoomCurve(zoom, 0.56f, 1.32f);
            float effRadius = Mathf.Max(0.75f, maxRadius * zoomScale);
            float effRadiusSq = effRadius * effRadius;

            LordState player = state.GetPlayerLord();
            int playerKingdomId = player != null ? player.kingdomId : -1;

            int bestHostileId = -1;
            float bestHostileDistSq = effRadiusSq;
            int bestAnyId = -1;
            float bestAnyDistSq = effRadiusSq;

            for (int i = 0; i < state.lords.Count; i++)
            {
                LordState lord = state.lords[i];
                if (lord == null || lord.isPlayer || lord.army == null) continue;
                if (lord.army.GetActiveSquadCount() <= 0 && lord.army.commanderHpRatio <= 0.01f) continue;
                if (playerKingdomId > 0 &&
                    CampaignFeatureFlagsRegistry.Get(state).enableFogOfWar &&
                    !CampaignIntelEngine.IsEnemyArmyVisible(state, playerKingdomId, lord.id)) continue;

                float dx = lord.army.worldX - worldPos.x;
                float dy = lord.army.worldY - worldPos.y;
                float dSq = dx * dx + dy * dy;

                if (_renderedBannerPosByLord.TryGetValue(lord.id, out Vector2 bannerPos))
                {
                    float bx = bannerPos.x - worldPos.x;
                    float by = bannerPos.y - worldPos.y;
                    float bSq = bx * bx + by * by;
                    if (bSq < dSq) dSq = bSq;
                }

                if (dSq > effRadiusSq) continue;

                bool hostile = playerKingdomId > 0 && state.AreKingdomsAtWar(playerKingdomId, lord.kingdomId);
                if (hostile && dSq < bestHostileDistSq)
                {
                    bestHostileDistSq = dSq;
                    bestHostileId = lord.id;
                }
                else if (dSq < bestAnyDistSq)
                {
                    bestAnyDistSq = dSq;
                    bestAnyId = lord.id;
                }
            }

            return bestHostileId > 0 ? bestHostileId : bestAnyId;
        }

        public void SetHoveredWorldPathPreview(IList<ArmyWaypoint> waypoints, bool hostile)
        {
            _hoverPreviewPath.Clear();
            _hoverWaypointBuffer.Clear();
            _hoverPreviewHostile = hostile;

            if (waypoints != null)
            {
                for (int i = 0; i < waypoints.Count; i++)
                    _hoverWaypointBuffer.Add(waypoints[i]);
            }

            UpdateHoverPathVisual();
        }

        public void SetHoveredPathPreview(IList<int> pathFiefIds, bool isHostile = false)
        {
            _hoverWaypointBuffer.Clear();
            _hoverPreviewPath.Clear();
            _hoverPreviewHostile = isHostile;

            if (pathFiefIds != null)
            {
                for (int i = 0; i < pathFiefIds.Count; i++)
                {
                    _hoverPreviewPath.Add(pathFiefIds[i]);
                    if (TryGetFiefWorldPos(pathFiefIds[i], out Vector2 pt))
                    {
                        _hoverWaypointBuffer.Add(new ArmyWaypoint { x = pt.x, y = pt.y, isSea = false, portFiefId = -1 });
                    }
                }
            }

            UpdateHoverPathVisual();
        }

        public void ClearHoveredPathPreview()
        {
            if (_hoverPreviewPath.Count > 0 || _hoverWaypointBuffer.Count > 0)
            {
                _hoverPreviewPath.Clear();
                _hoverWaypointBuffer.Clear();
                UpdateHoverPathVisual();
            }
        }

        /// <summary>
        /// High-frequency 60 FPS army/ship transform, animation, trail particle, and live path update.
        /// Performs ZERO shader LUT rebuilds and ZERO managed heap allocations.
        /// </summary>
        public void RefreshArmyTransformsFast(CampaignState state, float deltaRealSeconds)
        {
            if (!_isInitialized || _rootGo == null || !_rootGo.activeSelf)
                return;

            _fastTransformUpdatedFrame = Time.frameCount;

            if (state == null || state.lords == null)
            {
                TickTrailParticles(deltaRealSeconds);
                return;
            }

            _lastState = state;
            if (_kingdomColorCache.Count == 0)
            {
                RebuildColorCaches(state);
            }

            float zoom = _lastLodZoom > 0f ? _lastLodZoom : (Camera.main != null ? Camera.main.orthographicSize : 28f);
            UpdateArmyBannersInternal(state, _lastMapMode, zoom, emitTrails: true);
            UpdateIntelFogOverlays(state, zoom);
            TickTrailParticles(deltaRealSeconds);
            UpdatePlayerMarchPath(state, zoom);
        }

        public void RefreshVisuals(
            CampaignState state,
            MapMode mode,
            int selectedFiefId,
            int hoveredFiefId,
            int previewKingdomId = -1,
            CampaignMapView activeView = CampaignMapView.Campaign,
            int economyGoodId = -1)
        {
            if (!_isInitialized) return;

            bool focusOrModeChanged =
                _lastState != state ||
                _lastActiveView != activeView ||
                _lastMapMode != mode ||
                _lastEconomyGoodId != economyGoodId ||
                _lastSelectedFiefId != selectedFiefId ||
                _lastHoveredFiefId != hoveredFiefId ||
                _lastPreviewKingdomId != previewKingdomId;

            _lastState = state;
            _lastActiveView = activeView;
            _lastMapMode = mode;
            _lastEconomyGoodId = economyGoodId;
            _lastSelectedFiefId = selectedFiefId;
            _lastHoveredFiefId = hoveredFiefId;
            _lastPreviewKingdomId = previewKingdomId;

            UpdateShaderModeUniforms(mode);
            RebuildColorCaches(state);
            UpdateProvinceLUT(state, mode, selectedFiefId, hoveredFiefId, previewKingdomId);

            int ownershipSig = ComputeOwnershipSignature(state);
            if (_isDirty || ownershipSig != _lastOwnershipSignature)
            {
                _lastOwnershipSignature = ownershipSig;
                ComputeKingdomCentroids(state);
                UpdateKingdomLabels(state);
            }

            float zoom = _lastLodZoom > 0f ? _lastLodZoom : (Camera.main != null ? Camera.main.orthographicSize : 28f);
            UpdateSettlementTints(state, mode);
            UpdateSiegeBadges(state);
            UpdateTournamentMarkers(state, zoom);
            UpdateArmyBannersInternal(state, mode, zoom, emitTrails: false);
            UpdateIntelFogOverlays(state, zoom);
            UpdatePlayerMarchPath(state, zoom);
            UpdateTradeArcs(state, mode);
            UpdateCaravanOverlays(state, zoom);
            UpdateRogueOverlays(state, zoom);
            UpdateFocusLabel(state, selectedFiefId, hoveredFiefId);

            _isDirty = false;
            _lastLodZoom = -1f; // Re-apply zoom LOD cleanly on next LateUpdate
            if (focusOrModeChanged)
            {
                _forceLabelRebuild = true;
            }
        }

        private void UpdateShaderModeUniforms(MapMode mode)
        {
            if (_mapMaterial == null) return;

            float adaptiveMode = mode == MapMode.Political
                ? 1.0f
                : (mode == MapMode.FiefOwnership ? 2.0f : 0.0f);
            _mapMaterial.SetFloat("_UseZoomAdaptive", adaptiveMode);
        }

        private int ComputeOwnershipSignature(CampaignState state)
        {
            unchecked
            {
                int h = 17;
                if (state != null && state.fiefs != null)
                {
                    int playerKId = GetPlayerKingdomId(state);
                    CampaignIntelState intel = CampaignIntelEngine.GetIntelState(state);
                    h = h * 31 + (intel != null ? intel.revision : 0);
                    h = h * 31 + (state.kingdoms != null ? state.kingdoms.Count : 0);
                    bool fogEnabled = CampaignFeatureFlagsRegistry.Get(state).enableFogOfWar;
                    for (int i = 0; i < state.fiefs.Count; i++)
                    {
                        FiefState f = state.fiefs[i];
                        if (f == null) continue;
                        int pOwner = f.ownerKingdomId;
                        if (fogEnabled && playerKId > 0)
                        {
                            PerceivedFiefIntel pf = CampaignIntelEngine.GetPerceivedFief(state, playerKId, f.fiefId);
                            if (pf != null) pOwner = pf.perceivedOwnerKingdomId;
                        }
                        h = h * 31 + (f.fiefId * 13 + pOwner);
                    }
                }
                else if (_world != null && _world.fiefs != null)
                {
                    h = h * 31 + _world.fiefs.Count;
                }
                return h;
            }
        }

        private void LateUpdate()
        {
            if (!_isInitialized || _rootGo == null || !_rootGo.activeSelf)
                return;

            if (_isDirty)
            {
                RefreshVisuals(_lastState, _lastMapMode, _lastSelectedFiefId, _lastHoveredFiefId, _lastPreviewKingdomId);
            }

            Camera cam = Camera.main;
            if (cam == null) return;

            float zoom = Mathf.Max(MinLodZoom, cam.orthographicSize);
            float zoomNorm = Mathf.InverseLerp(MinLodZoom, MaxLodZoom, zoom);

            // Push live camera zoom norm into CongiaWorldMap.shader for CK3/Imperator zoom-adaptive borders
            if (_mapMaterial != null)
            {
                _mapMaterial.SetFloat("_CameraZoomNorm", zoomNorm);
            }

            Vector3 camPos = cam.transform.position;

            // 1. Scale markers, kingdom labels, banners, paths, and focus label smoothly with zoom
            if (Mathf.Abs(zoom - _lastLodZoom) > 0.04f)
            {
                _lastLodZoom = zoom;
                ApplyZoomLod(zoom);
            }

            // 2. Refresh pooled frustum-culled settlement labels when camera shifts significantly
            float moveDistSq = (camPos.x - _lastLabelCamPos.x) * (camPos.x - _lastLabelCamPos.x) +
                               (camPos.y - _lastLabelCamPos.y) * (camPos.y - _lastLabelCamPos.y);
            if (_forceLabelRebuild || moveDistSq > 6.25f || Mathf.Abs(zoom - _lastLabelCamZoom) > zoom * 0.08f)
            {
                _lastLabelCamPos = new Vector2(camPos.x, camPos.y);
                _lastLabelCamZoom = zoom;
                _forceLabelRebuild = false;
                UpdateDynamicSettlementLabels(cam, zoom);
            }

            // 3. Lightweight idle animations (siege rings, target/pursuit reticle, fallback army bob & trail fade)
            AnimateLiveOverlays(zoom);

            // 4. Trade caravan & merchant ship markers
            CampaignState liveSt = CampaignManager.Instance != null ? CampaignManager.Instance.State : null;
            UpdateCaravanOverlays(liveSt, zoom);
            UpdateRogueOverlays(liveSt, zoom);
        }

    }
}
