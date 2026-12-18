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
    public class WorldMapRenderer : MonoBehaviour
    {
        private const int LutWidth = 512;
        private const int LutHeight = 3;
        private const int MaxKingdomLabelSlots = 16;
        private const int DynamicSettlementLabelPoolSize = 32;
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
        private MapMode _lastMapMode = MapMode.Political;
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
            BuildTradeArcPool();
            BuildMarchPathRenderers();
            BuildTrailParticlePool();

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
            float zoomScale = Mathf.Lerp(0.72f, 1.75f, Mathf.InverseLerp(6f, 56f, zoom));
            float effRadius = Mathf.Max(0.8f, maxRadius * zoomScale);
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
            TickTrailParticles(deltaRealSeconds);
            UpdatePlayerMarchPath(state, zoom);
        }

        public void RefreshVisuals(CampaignState state, MapMode mode, int selectedFiefId, int hoveredFiefId, int previewKingdomId = -1)
        {
            if (!_isInitialized) return;

            bool focusOrModeChanged =
                _lastState != state ||
                _lastMapMode != mode ||
                _lastSelectedFiefId != selectedFiefId ||
                _lastHoveredFiefId != hoveredFiefId ||
                _lastPreviewKingdomId != previewKingdomId;

            _lastState = state;
            _lastMapMode = mode;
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
            UpdateArmyBannersInternal(state, mode, zoom, emitTrails: false);
            UpdatePlayerMarchPath(state, zoom);
            UpdateTradeArcs(state, mode);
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
                    h = h * 31 + (state.kingdoms != null ? state.kingdoms.Count : 0);
                    for (int i = 0; i < state.fiefs.Count; i++)
                    {
                        FiefState f = state.fiefs[i];
                        if (f != null)
                            h = h * 31 + (f.fiefId * 13 + f.ownerKingdomId);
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

            float zoom = Mathf.Max(4f, cam.orthographicSize);
            float zoomNorm = Mathf.InverseLerp(6f, 56f, zoom);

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
        }

        private void LoadMapTexturesAndCreateMaterial()
        {
            _parchmentTex = Resources.Load<Texture2D>("WorldMap/congia_parchment");
            _provinceIdTex = Resources.Load<Texture2D>("WorldMap/congia_province_id");

            if (_provinceIdTex != null)
            {
                _idTexW = _provinceIdTex.width;
                _idTexH = _provinceIdTex.height;
                try
                {
                    _idPixels = _provinceIdTex.GetPixels32();
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[WorldMapRenderer] congia_province_id is not readable; province picking disabled: {ex.Message}");
                    _idPixels = null;
                }
            }
            else
            {
                Debug.LogWarning("[WorldMapRenderer] Missing Resources/WorldMap/congia_province_id texture.");
            }

            // 512x3 Point-filtered LINEAR LUT: Row 0 & Row 1 carry sRGB tint bytes, Row 2 carries exact integer IDs/flags
            _provinceLutTex = new Texture2D(LutWidth, LutHeight, TextureFormat.RGBA32, mipChain: false, linear: true);
            _provinceLutTex.filterMode = FilterMode.Point;
            _provinceLutTex.wrapMode = TextureWrapMode.Clamp;
            _lutPixels = new Color32[LutWidth * LutHeight];

            Shader mapShader = Shader.Find("WarGame/CongiaWorldMap");
            if (mapShader == null)
            {
                mapShader = Resources.Load<Shader>("Shaders/CongiaWorldMap");
            }
            if (mapShader == null)
            {
                Debug.LogWarning("[WorldMapRenderer] WarGame/CongiaWorldMap shader not found; falling back to Unlit/Texture.");
                mapShader = Shader.Find("Unlit/Texture");
            }

            _mapMaterial = new Material(mapShader);
            if (_parchmentTex != null) _mapMaterial.SetTexture("_MainTex", _parchmentTex);
            if (_provinceIdTex != null) _mapMaterial.SetTexture("_ProvinceIdTex", _provinceIdTex);
            _mapMaterial.SetTexture("_ProvinceLUT", _provinceLutTex);
            _mapMaterial.SetFloat("_CameraZoomNorm", 0.70f);
            _mapMaterial.SetFloat("_UseZoomAdaptive", 1.0f);

            Shader spriteShader = Shader.Find("Sprites/Default");
            _lineMaterial = new Material(spriteShader);
            _dashedLineMaterial = new Material(spriteShader);
            if (_dashedLineTex != null)
            {
                _dashedLineMaterial.mainTexture = _dashedLineTex;
            }
        }

        private void CreateWorldQuad()
        {
            GameObject quadGo = new GameObject("CongiaWorldQuad");
            quadGo.transform.SetParent(_rootGo.transform, false);
            quadGo.transform.position = new Vector3(0f, 0f, QuadZ);

            _quadMesh = new Mesh
            {
                name = "CongiaWorldQuadMesh",
                vertices = new[]
                {
                    new Vector3(0f, 0f, 0f),
                    new Vector3(_worldWidth, 0f, 0f),
                    new Vector3(_worldWidth, _worldHeight, 0f),
                    new Vector3(0f, _worldHeight, 0f)
                },
                uv = new[]
                {
                    new Vector2(0f, 0f),
                    new Vector2(1f, 0f),
                    new Vector2(1f, 1f),
                    new Vector2(0f, 1f)
                },
                triangles = new[] { 0, 2, 1, 0, 3, 2 }
            };
            _quadMesh.RecalculateBounds();

            MeshFilter mf = quadGo.AddComponent<MeshFilter>();
            mf.sharedMesh = _quadMesh;

            MeshRenderer mr = quadGo.AddComponent<MeshRenderer>();
            mr.sharedMaterial = _mapMaterial;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.sortingOrder = 0;
        }

        private void CreateOverlayContainers()
        {
            _frameContainer = CreateChildContainer("CartographicFrame");
            _routeContainer = CreateChildContainer("Routes");
            _settlementContainer = CreateChildContainer("Settlements");
            _labelContainer = CreateChildContainer("Labels");
            _trailContainer = CreateChildContainer("Trails");
            _siegeContainer = CreateChildContainer("Sieges");
            _armyContainer = CreateChildContainer("Armies");
        }

        private Transform CreateChildContainer(string objName)
        {
            GameObject go = new GameObject(objName);
            go.transform.SetParent(_rootGo.transform, false);
            return go.transform;
        }

        /// <summary>
        /// Builds the ornate antique cartographic surround framing [-8..worldWidth+8] x [-8..worldHeight+8]:
        /// aged parchment backing with burnt ragged outer edge, double-rule checkered latitude/longitude border,
        /// arched swallowtail "CONGIA" title cartouche, 8-point compass rose, and km scale bar.
        /// Sits outside/behind [0..worldWidth] x [0..worldHeight] so zero Congia land is ever clipped.
        /// </summary>
        private void BuildOrnateSurroundFrame()
        {
            float x0 = -FrameMargin;
            float x1 = _worldWidth + FrameMargin;
            float y0 = -FrameMargin;
            float y1 = _worldHeight + FrameMargin;
            float sheetW = x1 - x0;
            float sheetH = y1 - y0;

            // 1. Procedural parchment margin + double-rule checkered border + burnt outer edge at Z = 2.2f
            const int texW = 1080;
            const int texH = 584;
            _surroundTex = new Texture2D(texW, texH, TextureFormat.RGBA32, mipChain: true);
            _surroundTex.filterMode = FilterMode.Bilinear;
            _surroundTex.wrapMode = TextureWrapMode.Clamp;

            Color32[] pixels = new Color32[texW * texH];
            var nz = new SeededNoise(57601);
            float mw = _worldWidth;
            float mh = _worldHeight;
            float cx = mw * 0.5f;
            float cy = mh * 0.5f;
            float rx = sheetW * 0.52f;
            float ry = sheetH * 0.52f;

            Parallel.For(0, texH, py =>
            {
                float wy = y0 + (py + 0.5f) / texH * sheetH;
                int row = py * texW;
                for (int px = 0; px < texW; px++)
                {
                    float wx = x0 + (px + 0.5f) / texW * sheetW;
                    float dxOut = Math.Max(-wx, wx - mw);
                    float dyOut = Math.Max(-wy, wy - mh);
                    float dout = Math.Max(dxOut, dyOut);

                    // Pixels well inside the playable quad are hidden behind CongiaWorldQuad at Z = 2.0f
                    if (dout < -0.5f)
                    {
                        pixels[row + px] = new Color32(204, 184, 142, 255);
                        continue;
                    }

                    // Aged antique parchment mottling & paper fiber
                    float mott = nz.Fbm(wx * 0.055f + 7f, wy * 0.055f + 13f, 3);
                    float fib = nz.Fbm(wx * 0.55f + 31f, wy * 0.14f + 41f, 2);
                    float stain = Math.Max(0f, nz.Fbm(wx * 0.025f + 91f, wy * 0.025f + 19f, 3) - 0.58f) * 2.2f;
                    float paperScale = (0.87f + 0.11f * mott) * (0.97f + 0.05f * fib) * (1f - 0.12f * stain);

                    float r = PaperBase.r * 0.92f * paperScale;
                    float g = PaperBase.g * 0.88f * paperScale;
                    float b = PaperBase.b * 0.82f * paperScale;

                    // Double-rule checkered cartographic border right outside [0..worldWidth] x [0..worldHeight]
                    if (dout >= -0.05f && dout < 2.25f)
                    {
                        float borderA = LineCov(Math.Abs(dout - 0.12f), 0.14f);
                        if (dout > 0.65f && dout < 1.45f)
                        {
                            float along = dxOut > dyOut ? wy : wx;
                            int cell = (int)Math.Floor(along / 10.0);
                            if ((cell & 1) == 0)
                            {
                                borderA = Math.Max(borderA, 0.86f);
                            }
                            else
                            {
                                r = r + (RibbonFill.r - r) * 0.65f;
                                g = g + (RibbonFill.g - g) * 0.65f;
                                b = b + (RibbonFill.b - b) * 0.65f;
                            }
                        }

                        borderA = Math.Max(borderA, LineCov(Math.Abs(dout - 0.65f), 0.06f));
                        borderA = Math.Max(borderA, LineCov(Math.Abs(dout - 1.45f), 0.06f));
                        borderA = Math.Max(borderA, LineCov(Math.Abs(dout - 1.95f), 0.06f));

                        if (borderA > 0f)
                        {
                            r = r + (FrameInk.r - r) * borderA;
                            g = g + (FrameInk.g - g) * borderA;
                            b = b + (FrameInk.b - b) * borderA;
                        }
                    }

                    // Noise-ragged burnt antique parchment edge + soft radial vignette
                    float ex = Math.Min(wx - x0, x1 - wx);
                    float ey = Math.Min(wy - y0, y1 - wy);
                    float edge = Math.Min(ex, ey) + (nz.Fbm(wx * 0.22f, wy * 0.22f + 77f, 3) - 0.5f) * 2.4f;
                    float burn = 1f - SmoothStep01(0.0f, 3.8f, edge);

                    float cxn = (wx - cx) / rx;
                    float cyn = (wy - cy) / ry;
                    float vig = SmoothStep01(0.65f, 1.32f, (float)Math.Sqrt(cxn * cxn + cyn * cyn));

                    float dark = (1f - 0.58f * burn) * (1f - 0.24f * vig);
                    r *= dark;
                    g *= dark;
                    b *= dark;

                    pixels[row + px] = new Color32(
                        (byte)(Mathf.Clamp01(r) * 255f + 0.5f),
                        (byte)(Mathf.Clamp01(g) * 255f + 0.5f),
                        (byte)(Mathf.Clamp01(b) * 255f + 0.5f),
                        255);
                }
            });

            _surroundTex.SetPixels32(pixels);
            _surroundTex.Apply(updateMipmaps: true, makeNoLongerReadable: true);

            Shader unlitShader = Shader.Find("Unlit/Texture");
            _surroundMaterial = new Material(unlitShader);
            _surroundMaterial.mainTexture = _surroundTex;

            GameObject sheetGo = new GameObject("ParchmentSurroundSheet");
            sheetGo.transform.SetParent(_frameContainer, false);
            sheetGo.transform.position = new Vector3(0f, 0f, SurroundZ);

            _surroundMesh = new Mesh
            {
                name = "CongiaSurroundMesh",
                vertices = new[]
                {
                    new Vector3(x0, y0, 0f),
                    new Vector3(x1, y0, 0f),
                    new Vector3(x1, y1, 0f),
                    new Vector3(x0, y1, 0f)
                },
                uv = new[]
                {
                    new Vector2(0f, 0f),
                    new Vector2(1f, 0f),
                    new Vector2(1f, 1f),
                    new Vector2(0f, 1f)
                },
                triangles = new[] { 0, 2, 1, 0, 3, 2 }
            };
            _surroundMesh.RecalculateBounds();

            sheetGo.AddComponent<MeshFilter>().sharedMesh = _surroundMesh;
            MeshRenderer sheetMr = sheetGo.AddComponent<MeshRenderer>();
            sheetMr.sharedMaterial = _surroundMaterial;
            sheetMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            sheetMr.receiveShadows = false;
            sheetMr.sortingOrder = -2;

            // 2. Scrolled Swallowtail Title Cartouche along the top margin ("C O N G I A")
            GameObject ribbonGo = new GameObject("TitleCartoucheRibbon");
            ribbonGo.transform.SetParent(_frameContainer, false);
            ribbonGo.transform.position = new Vector3(_worldWidth * 0.5f, _worldHeight + 4.55f, FrameOrnamentZ);
            ribbonGo.transform.localScale = Vector3.one;
            SpriteRenderer ribbonSr = ribbonGo.AddComponent<SpriteRenderer>();
            ribbonSr.sprite = _ribbonCartoucheSprite;
            ribbonSr.sortingOrder = 2;

            GameObject titleGo = new GameObject("TitleCartoucheText");
            titleGo.transform.SetParent(_frameContainer, false);
            titleGo.transform.position = new Vector3(_worldWidth * 0.5f, _worldHeight + 4.95f, FrameTextZ);
            TextMesh titleTm = ConfigureTextMeshWithFont(titleGo, _displayFont, 72, 2.75f / 7.2f, new Color(0.17f, 0.11f, 0.06f, 0.95f), FontStyle.Bold, 3, out _);
            titleTm.text = "C O N G I A";

            // 3. Ornate 8-Point Compass Rose in the wide-open SE ocean corner
            Vector2 compassPos = new Vector2(_worldWidth - 11.5f, 10.5f);
            GameObject compassGo = new GameObject("CompassRose");
            compassGo.transform.SetParent(_frameContainer, false);
            compassGo.transform.position = new Vector3(compassPos.x, compassPos.y, FrameOrnamentZ);
            compassGo.transform.localScale = new Vector3(12.2f, 12.2f, 1f);
            SpriteRenderer compassSr = compassGo.AddComponent<SpriteRenderer>();
            compassSr.sprite = _compassRoseSprite;
            compassSr.sortingOrder = 2;

            CreateFrameCardinalText("Compass_N", "N", compassPos + new Vector2(0f, 6.85f), 1.65f, CompassRed);
            CreateFrameCardinalText("Compass_S", "S", compassPos + new Vector2(0f, -6.75f), 1.15f, FrameInk);
            CreateFrameCardinalText("Compass_E", "E", compassPos + new Vector2(6.85f, 0f), 1.15f, FrameInk);
            CreateFrameCardinalText("Compass_W", "W", compassPos + new Vector2(-6.85f, 0f), 1.15f, FrameInk);

            // 4. Cartographic Scale Bar in the lower-left parchment margin
            GameObject scaleGo = new GameObject("CartographicScaleBar");
            scaleGo.transform.SetParent(_frameContainer, false);
            scaleGo.transform.position = new Vector3(24f, -4.75f, FrameOrnamentZ);
            scaleGo.transform.localScale = Vector3.one;
            SpriteRenderer scaleSr = scaleGo.AddComponent<SpriteRenderer>();
            scaleSr.sprite = _scaleBarSprite;
            scaleSr.sortingOrder = 2;

            GameObject scaleLblGo = new GameObject("ScaleBarCaption");
            scaleLblGo.transform.SetParent(_frameContainer, false);
            scaleLblGo.transform.position = new Vector3(24f, -3.20f, FrameTextZ);
            TextMesh scaleTm = ConfigureTextMeshWithFont(scaleLblGo, _labelFont, 48, 1.35f / 4.8f, new Color(0.20f, 0.14f, 0.08f, 0.90f), FontStyle.Bold, 3, out _);
            scaleTm.text = "0          150          300 km";
        }

        private void CreateFrameCardinalText(string objName, string letter, Vector2 pos, float worldHeight, Color col)
        {
            GameObject go = new GameObject(objName);
            go.transform.SetParent(_frameContainer, false);
            go.transform.position = new Vector3(pos.x, pos.y, FrameTextZ);
            TextMesh tm = ConfigureTextMeshWithFont(go, _labelFont, 48, worldHeight / 4.8f, col, FontStyle.Bold, 3, out _);
            tm.text = letter;
        }

        private void BuildSettlementMarkers()
        {
            _settlementMarkers.Clear();
            if (_world == null || _world.fiefs == null) return;

            for (int i = 0; i < _world.fiefs.Count; i++)
            {
                CongiaFiefDef def = _world.fiefs[i];
                if (def == null || def.id <= 0) continue;

                FiefTier tier = def.GetFiefTier();
                bool isMarket = _marketCenterFiefIds.Contains(def.id);

                GameObject go = new GameObject($"Fief_{def.id}");
                go.transform.SetParent(_settlementContainer, false);
                go.transform.position = new Vector3(def.worldX, def.worldY, SettlementZ);

                SpriteRenderer icon = go.AddComponent<SpriteRenderer>();
                icon.sprite = GetSpriteForTier(tier);
                icon.color = tier == FiefTier.Capital ? CapitalTint : DefaultSettlementTint;
                icon.sortingOrder = tier == FiefTier.Capital ? 8 : (tier == FiefTier.City ? 6 : 5);

                SpriteRenderer ring = null;
                if (isMarket)
                {
                    GameObject ringGo = new GameObject("MarketRing");
                    ringGo.transform.SetParent(go.transform, false);
                    ringGo.transform.localPosition = new Vector3(0f, 0f, 0.02f);
                    ringGo.transform.localScale = new Vector3(1.65f, 1.65f, 1f);
                    ring = ringGo.AddComponent<SpriteRenderer>();
                    ring.sprite = _marketRingSprite;
                    ring.color = new Color(0.95f, 0.80f, 0.30f, 0.85f);
                    ring.sortingOrder = 4;
                    ringGo.SetActive(false);
                }

                _settlementMarkers.Add(new SettlementMarkerSlot
                {
                    fiefId = def.id,
                    worldPos = new Vector2(def.worldX, def.worldY),
                    tier = tier,
                    isMarketCenter = isMarket,
                    go = go,
                    tr = go.transform,
                    icon = icon,
                    marketRing = ring
                });
            }
        }

        private void BuildLabelPools()
        {
            _kingdomLabels.Clear();
            for (int i = 0; i < MaxKingdomLabelSlots; i++)
            {
                HaloLabelSlot slot = CreateHaloLabel($"KingdomLabel_{i}", 64, 2.2f, KingdomInk, ParchmentHalo, 10, KingdomLabelZ, FontStyle.Bold);
                slot.root.SetActive(false);
                _kingdomLabels.Add(slot);
            }

            _capitalLabels.Clear();
            if (_world != null && _world.fiefs != null)
            {
                for (int i = 0; i < _world.fiefs.Count; i++)
                {
                    CongiaFiefDef f = _world.fiefs[i];
                    if (f == null || f.GetFiefTier() != FiefTier.Capital) continue;

                    HaloLabelSlot slot = CreateHaloLabel($"CapitalLabel_{f.id}", 48, 1.05f, InkDark, ParchmentHalo, 12, SettlementLabelZ, FontStyle.Bold);
                    slot.boundId = f.id;
                    SetHaloLabelText(slot, f.DisplayName);
                    slot.tr.position = new Vector3(f.worldX, f.worldY + 1.45f, SettlementLabelZ);
                    _capitalLabels.Add(slot);
                }
            }

            _dynamicSettlementLabels.Clear();
            for (int i = 0; i < DynamicSettlementLabelPoolSize; i++)
            {
                HaloLabelSlot slot = CreateHaloLabel($"CityLabel_{i}", 42, 0.72f, InkDark, ParchmentHalo, 12, SettlementLabelZ, FontStyle.Normal);
                slot.root.SetActive(false);
                _dynamicSettlementLabels.Add(slot);
            }

            _focusLabel = CreateHaloLabel("FocusFiefLabel", 52, 0.96f, FocusInk, FocusHalo, 30, FocusLabelZ, FontStyle.Bold);
            _focusLabel.root.SetActive(false);
        }

        private HaloLabelSlot CreateHaloLabel(
            string objName,
            int fontSize,
            float baseWorldHeight,
            Color textColor,
            Color haloColor,
            int sortingOrder,
            float zPos,
            FontStyle style)
        {
            float charSize = baseWorldHeight / (fontSize * 0.1f);

            GameObject root = new GameObject(objName);
            root.transform.SetParent(_labelContainer, false);
            root.transform.position = new Vector3(0f, 0f, zPos);

            TextMesh mainTm = ConfigureTextMesh(root, fontSize, charSize, textColor, style, sortingOrder + 1, out MeshRenderer mainMr);

            GameObject h1Go = new GameObject("HaloA");
            h1Go.transform.SetParent(root.transform, false);
            h1Go.transform.localPosition = new Vector3(0.055f * baseWorldHeight, -0.055f * baseWorldHeight, 0.02f);
            TextMesh h1 = ConfigureTextMesh(h1Go, fontSize, charSize, haloColor, style, sortingOrder, out _);

            GameObject h2Go = new GameObject("HaloB");
            h2Go.transform.SetParent(root.transform, false);
            h2Go.transform.localPosition = new Vector3(-0.045f * baseWorldHeight, 0.045f * baseWorldHeight, 0.02f);
            TextMesh h2 = ConfigureTextMesh(h2Go, fontSize, charSize, haloColor, style, sortingOrder, out _);

            return new HaloLabelSlot
            {
                root = root,
                tr = root.transform,
                mainText = mainTm,
                mainRenderer = mainMr,
                haloA = h1,
                haloB = h2,
                cachedText = string.Empty,
                baseWorldHeight = baseWorldHeight,
                boundId = -1
            };
        }

        private TextMesh ConfigureTextMesh(
            GameObject go,
            int fontSize,
            float charSize,
            Color color,
            FontStyle style,
            int sortingOrder,
            out MeshRenderer mr)
        {
            return ConfigureTextMeshWithFont(go, _labelFont, fontSize, charSize, color, style, sortingOrder, out mr);
        }

        private static TextMesh ConfigureTextMeshWithFont(
            GameObject go,
            Font font,
            int fontSize,
            float charSize,
            Color color,
            FontStyle style,
            int sortingOrder,
            out MeshRenderer mr)
        {
            TextMesh tm = go.AddComponent<TextMesh>();
            tm.font = font;
            tm.fontSize = fontSize;
            tm.characterSize = charSize;
            tm.fontStyle = style;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.color = color;

            mr = go.GetComponent<MeshRenderer>();
            if (font != null && font.material != null)
            {
                mr.sharedMaterial = font.material;
            }
            mr.sortingOrder = sortingOrder;
            return tm;
        }

        private static void SetHaloLabelText(HaloLabelSlot slot, string text)
        {
            if (slot == null) return;
            string safe = text ?? string.Empty;
            if (slot.cachedText == safe) return;
            slot.cachedText = safe;
            slot.mainText.text = safe;
            slot.haloA.text = safe;
            slot.haloB.text = safe;
        }

        private void BuildSiegePool()
        {
            _siegePool.Clear();
            for (int i = 0; i < SiegeBadgePoolSize; i++)
            {
                GameObject root = new GameObject($"SiegeBadge_{i}");
                root.transform.SetParent(_siegeContainer, false);

                GameObject ringGo = new GameObject("Ring");
                ringGo.transform.SetParent(root.transform, false);
                ringGo.transform.localScale = new Vector3(2.2f, 2.2f, 1f);
                SpriteRenderer ringSr = ringGo.AddComponent<SpriteRenderer>();
                ringSr.sprite = ProceduralArt.GetCircleRingSprite();
                ringSr.color = new Color(0.92f, 0.20f, 0.16f, 0.88f);
                ringSr.sortingOrder = 15;

                GameObject swordsGo = new GameObject("Swords");
                swordsGo.transform.SetParent(root.transform, false);
                swordsGo.transform.localPosition = new Vector3(0.55f, 0.55f, -0.02f);
                swordsGo.transform.localScale = new Vector3(1.15f, 1.15f, 1f);
                SpriteRenderer swordsSr = swordsGo.AddComponent<SpriteRenderer>();
                swordsSr.sprite = _siegeSwordsSprite;
                swordsSr.color = Color.white;
                swordsSr.sortingOrder = 16;

                root.SetActive(false);
                _siegePool.Add(new SiegeBadgeSlot
                {
                    root = root,
                    tr = root.transform,
                    ring = ringSr,
                    swords = swordsSr,
                    boundFiefId = -1
                });
            }
        }

        private void BuildTradeArcPool()
        {
            _tradeArcPool.Clear();
            for (int i = 0; i < TradeArcPoolSize; i++)
            {
                GameObject go = new GameObject($"TradeArc_{i}");
                go.transform.SetParent(_routeContainer, false);
                LineRenderer lr = go.AddComponent<LineRenderer>();
                lr.useWorldSpace = true;
                lr.sharedMaterial = _lineMaterial;
                lr.positionCount = TradeArcSegments;
                lr.numCapVertices = 2;
                lr.sortingOrder = 3;
                lr.enabled = false;
                _tradeArcPool.Add(lr);
            }
        }

        private void BuildMarchPathRenderers()
        {
            _playerPathSegments.Clear();
            for (int i = 0; i < PathSegmentPoolSize; i++)
            {
                GameObject pathGo = new GameObject($"PlayerMarchSeg_{i}");
                pathGo.transform.SetParent(_routeContainer, false);
                LineRenderer lr = pathGo.AddComponent<LineRenderer>();
                lr.useWorldSpace = true;
                lr.sharedMaterial = _dashedLineMaterial;
                lr.textureMode = LineTextureMode.Tile;
                lr.numCornerVertices = 2;
                lr.startColor = LandPathGold;
                lr.endColor = LandPathGold;
                lr.startWidth = 0.28f;
                lr.endWidth = 0.24f;
                lr.sortingOrder = 6;
                lr.enabled = false;
                _playerPathSegments.Add(lr);
            }

            GameObject ringGo = new GameObject("PlayerTargetRing");
            ringGo.transform.SetParent(_routeContainer, false);
            _playerTargetRing = ringGo.AddComponent<SpriteRenderer>();
            _playerTargetRing.sprite = ProceduralArt.GetCircleRingSprite();
            _playerTargetRing.color = LandPathGold;
            _playerTargetRing.sortingOrder = 7;
            ringGo.SetActive(false);

            _hoverPathSegments.Clear();
            for (int i = 0; i < PathSegmentPoolSize; i++)
            {
                GameObject hoverGo = new GameObject($"HoverMarchSeg_{i}");
                hoverGo.transform.SetParent(_routeContainer, false);
                LineRenderer lr = hoverGo.AddComponent<LineRenderer>();
                lr.useWorldSpace = true;
                lr.sharedMaterial = _dashedLineMaterial;
                lr.textureMode = LineTextureMode.Tile;
                lr.numCornerVertices = 2;
                lr.startWidth = 0.22f;
                lr.endWidth = 0.18f;
                lr.sortingOrder = 6;
                lr.enabled = false;
                _hoverPathSegments.Add(lr);
            }
        }

        private void BuildTrailParticlePool()
        {
            _trailPool.Clear();
            _trailCursor = 0;
            for (int i = 0; i < TrailParticlePoolSize; i++)
            {
                GameObject go = new GameObject($"TrailPuff_{i}");
                go.transform.SetParent(_trailContainer, false);
                SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = _dustPuffSprite;
                sr.color = DustPuffTint;
                sr.sortingOrder = 14;
                go.SetActive(false);

                _trailPool.Add(new TrailParticleSlot
                {
                    go = go,
                    tr = go.transform,
                    sr = sr,
                    active = false
                });
            }
        }

        private void EmitTrailParticle(Vector2 pos, float headingDeg, bool isSea, float zoomScale)
        {
            if (_trailPool.Count == 0) return;

            TrailParticleSlot p = _trailPool[_trailCursor];
            _trailCursor = (_trailCursor + 1) % _trailPool.Count;

            float rad = headingDeg * Mathf.Deg2Rad;
            Vector2 back = new Vector2(-Mathf.Cos(rad), -Mathf.Sin(rad));
            Vector2 spawnPos = pos + back * (isSea ? 0.35f : 0.28f) * zoomScale;

            p.active = true;
            p.isWake = isSea;
            p.age = 0f;
            p.lifetime = isSea ? 1.60f : 1.10f;
            p.startScale = (isSea ? 0.55f : 0.34f) * zoomScale;
            p.endScale = (isSea ? 1.65f : 0.88f) * zoomScale;
            p.baseColor = isSea ? WakeRippleTint : DustPuffTint;

            p.sr.sprite = isSea ? _wakeRippleSprite : _dustPuffSprite;
            p.sr.color = p.baseColor;
            p.tr.position = new Vector3(spawnPos.x, spawnPos.y, TrailParticleZ);
            p.tr.rotation = isSea ? Quaternion.Euler(0f, 0f, headingDeg) : Quaternion.Euler(0f, 0f, (pos.x * 53f + pos.y * 37f) % 360f);
            p.tr.localScale = new Vector3(p.startScale, p.startScale, 1f);
            if (!p.go.activeSelf) p.go.SetActive(true);
        }

        private void TickTrailParticles(float dt)
        {
            if (dt <= 0f) return;
            float clampedDt = Mathf.Min(dt, 0.1f);

            for (int i = 0; i < _trailPool.Count; i++)
            {
                TrailParticleSlot p = _trailPool[i];
                if (!p.active) continue;

                p.age += clampedDt;
                if (p.age >= p.lifetime)
                {
                    p.active = false;
                    p.go.SetActive(false);
                    continue;
                }

                float u = p.age / p.lifetime;
                float s = Mathf.Lerp(p.startScale, p.endScale, u);
                float alpha = p.baseColor.a * (1f - u) * (1f - u * 0.35f);

                p.tr.localScale = new Vector3(s, s, 1f);
                p.sr.color = new Color(p.baseColor.r, p.baseColor.g, p.baseColor.b, alpha);
            }
        }

        private ArmyBannerSlot EnsureArmyPoolSlot(int index)
        {
            while (_armyPool.Count <= index)
            {
                int slotIdx = _armyPool.Count;
                GameObject root = new GameObject($"ArmyBanner_{slotIdx}");
                root.transform.SetParent(_armyContainer, false);

                GameObject rimGo = new GameObject("Rim");
                rimGo.transform.SetParent(root.transform, false);
                rimGo.transform.localPosition = new Vector3(0f, 0f, 0.02f);
                rimGo.transform.localScale = new Vector3(1.30f, 1.30f, 1f);
                SpriteRenderer rimSr = rimGo.AddComponent<SpriteRenderer>();
                rimSr.sprite = _armyRimSprite;
                rimSr.color = GoldHighlight;
                rimSr.sortingOrder = 18;

                GameObject shieldGo = new GameObject("Shield");
                shieldGo.transform.SetParent(root.transform, false);
                SpriteRenderer shieldSr = shieldGo.AddComponent<SpriteRenderer>();
                shieldSr.sprite = _armyBannerSprite;
                shieldSr.sortingOrder = 19;

                GameObject iconGo = new GameObject("Emblem");
                iconGo.transform.SetParent(root.transform, false);
                iconGo.transform.localPosition = new Vector3(0f, 0.06f, -0.01f);
                iconGo.transform.localScale = new Vector3(0.56f, 0.56f, 1f);
                SpriteRenderer iconSr = iconGo.AddComponent<SpriteRenderer>();
                iconSr.sprite = ProceduralArt.GetUnitIconSprite(UnitType.Infantry);
                iconSr.color = new Color(0.98f, 0.94f, 0.84f, 0.96f);
                iconSr.sortingOrder = 20;

                GameObject cntGo = new GameObject("Strength");
                cntGo.transform.SetParent(root.transform, false);
                cntGo.transform.localPosition = new Vector3(0f, -0.82f, -0.02f);
                TextMesh tm = ConfigureTextMesh(cntGo, 36, 0.14f, FocusInk, FontStyle.Bold, 21, out MeshRenderer cntMr);

                root.SetActive(false);
                _armyPool.Add(new ArmyBannerSlot
                {
                    root = root,
                    tr = root.transform,
                    rim = rimSr,
                    shield = shieldSr,
                    icon = iconSr,
                    countText = tm,
                    countRenderer = cntMr,
                    boundLordId = -1,
                    cachedCount = -1,
                    phase = (slotIdx * 0.73f) % 6.283f
                });
            }
            return _armyPool[index];
        }

        private void RebuildColorCaches(CampaignState state)
        {
            _kingdomColorCache.Clear();
            _lordColorCache.Clear();

            if (state != null && state.kingdoms != null)
            {
                for (int i = 0; i < state.kingdoms.Count; i++)
                {
                    KingdomState k = state.kingdoms[i];
                    if (k == null) continue;
                    Color fallback = FallbackKingdomPalette[Mathf.Abs(k.id) % FallbackKingdomPalette.Length];
                    _kingdomColorCache[k.id] = ParseHexColor(k.colorHex, fallback);
                }
            }
            else if (_world != null && _world.kingdoms != null)
            {
                for (int i = 0; i < _world.kingdoms.Count; i++)
                {
                    CongiaKingdomDef k = _world.kingdoms[i];
                    if (k == null) continue;
                    Color fallback = FallbackKingdomPalette[Mathf.Abs(k.id) % FallbackKingdomPalette.Length];
                    _kingdomColorCache[k.id] = ParseHexColor(k.colorHex, fallback);
                }
            }

            if (state != null && state.lords != null)
            {
                for (int i = 0; i < state.lords.Count; i++)
                {
                    LordState lord = state.lords[i];
                    if (lord == null) continue;
                    Color kCol = GetCachedKingdomColor(lord.kingdomId);
                    Color fallback = ShiftColorDeterministically(kCol, lord.id);
                    _lordColorCache[lord.id] = ParseHexColor(lord.bannerColorHex, fallback);
                }
            }
        }

        private Color GetCachedKingdomColor(int kingdomId)
        {
            if (_kingdomColorCache.TryGetValue(kingdomId, out Color c))
                return c;
            return FallbackKingdomPalette[Mathf.Abs(kingdomId) % FallbackKingdomPalette.Length];
        }

        private Color GetCachedLordColor(int lordId, int fallbackKingdomId)
        {
            if (_lordColorCache.TryGetValue(lordId, out Color c))
                return c;
            return ShiftColorDeterministically(GetCachedKingdomColor(fallbackKingdomId), lordId);
        }

        private void UpdateProvinceLUT(CampaignState state, MapMode mode, int selectedFiefId, int hoveredFiefId, int previewKingdomId)
        {
            if (_provinceLutTex == null || _lutPixels == null) return;

            Array.Clear(_lutPixels, 0, _lutPixels.Length);

            int playerLordId = state != null ? state.playerLordId : -1;
            int playerKingdomId = -1;
            if (state != null)
            {
                LordState player = state.GetPlayerLord();
                if (player != null) playerKingdomId = player.kingdomId;
            }

            // Diplomacy mode reference kingdom: previewKingdomId > selected fief's kingdom > player's kingdom
            int diplomacyRefKingdomId = previewKingdomId > 0 ? previewKingdomId : playerKingdomId;
            if (previewKingdomId <= 0 && selectedFiefId > 0)
            {
                if (state != null)
                {
                    FiefState selFief = state.GetFief(selectedFiefId);
                    if (selFief != null && selFief.ownerKingdomId > 0)
                        diplomacyRefKingdomId = selFief.ownerKingdomId;
                }
                else if (_world != null)
                {
                    CongiaFiefDef selDef = _world.GetFief(selectedFiefId);
                    if (selDef != null && selDef.initialKingdomId > 0)
                        diplomacyRefKingdomId = selDef.initialKingdomId;
                }
            }

            if (state != null && state.fiefs != null)
            {
                for (int i = 0; i < state.fiefs.Count; i++)
                {
                    FiefState fief = state.fiefs[i];
                    if (fief == null || fief.fiefId <= 0 || fief.fiefId >= LutWidth)
                        continue;

                    int fid = fief.fiefId;
                    Color fillColor;
                    byte fillAlpha;

                    ComputeLiveFiefFill(state, fief, mode, playerLordId, diplomacyRefKingdomId, previewKingdomId, out fillColor, out fillAlpha);

                    _lutPixels[fid] = ToColor32WithAlpha(fillColor, fillAlpha);

                    if (fief.occupierKingdomId > 0 && fief.occupierKingdomId != fief.ownerKingdomId)
                    {
                        Color occCol = mode == MapMode.FiefOwnership && fief.occupierLordId > 0
                            ? GetCachedLordColor(fief.occupierLordId, fief.occupierKingdomId)
                            : GetCachedKingdomColor(fief.occupierKingdomId);
                        _lutPixels[LutWidth + fid] = ToColor32WithAlpha(occCol, 255);
                    }

                    byte flags = 0;
                    bool isPlayerOwned = (playerLordId > 0 && fief.ownerLordId == playerLordId) ||
                                         (previewKingdomId > 0 && fief.ownerKingdomId == previewKingdomId);
                    if (isPlayerOwned) flags |= 1;
                    if (fid == hoveredFiefId) flags |= 2;
                    if (fid == selectedFiefId) flags |= 4;

                    _lutPixels[LutWidth * 2 + fid] = new Color32(
                        (byte)Mathf.Clamp(fief.ownerKingdomId, 0, 255),
                        (byte)(fief.ownerLordId > 0 ? (fief.ownerLordId & 0xFF) : 0),
                        flags,
                        255);
                }
            }
            else if (_world != null && _world.fiefs != null)
            {
                for (int i = 0; i < _world.fiefs.Count; i++)
                {
                    CongiaFiefDef def = _world.fiefs[i];
                    if (def == null || def.id <= 0 || def.id >= LutWidth)
                        continue;

                    int fid = def.id;
                    Color fillColor;
                    byte fillAlpha;

                    ComputeBlueprintFiefFill(def, mode, diplomacyRefKingdomId, previewKingdomId, out fillColor, out fillAlpha);

                    _lutPixels[fid] = ToColor32WithAlpha(fillColor, fillAlpha);

                    byte flags = 0;
                    if (previewKingdomId > 0 && def.initialKingdomId == previewKingdomId) flags |= 1;
                    if (fid == hoveredFiefId) flags |= 2;
                    if (fid == selectedFiefId) flags |= 4;

                    _lutPixels[LutWidth * 2 + fid] = new Color32(
                        (byte)Mathf.Clamp(def.initialKingdomId, 0, 255),
                        0,
                        flags,
                        255);
                }
            }

            _provinceLutTex.SetPixels32(_lutPixels);
            _provinceLutTex.Apply(updateMipmaps: false, makeNoLongerReadable: false);
        }

        private void ComputeLiveFiefFill(
            CampaignState state,
            FiefState fief,
            MapMode mode,
            int playerLordId,
            int diplomacyRefKingdomId,
            int previewKingdomId,
            out Color fillColor,
            out byte fillAlpha)
        {
            switch (mode)
            {
                case MapMode.Political:
                {
                    Color kCol = GetCachedKingdomColor(fief.ownerKingdomId);
                    float shade = 0.94f + (((fief.fiefId * 37) % 13) / 12f) * 0.12f;
                    fillColor = new Color(
                        Mathf.Clamp01(kCol.r * shade),
                        Mathf.Clamp01(kCol.g * shade),
                        Mathf.Clamp01(kCol.b * shade),
                        1f);
                    fillAlpha = (previewKingdomId > 0 && fief.ownerKingdomId != previewKingdomId) ? (byte)175 : (byte)232;
                    return;
                }

                case MapMode.FiefOwnership:
                {
                    Color lCol = GetCachedLordColor(fief.ownerLordId, fief.ownerKingdomId);
                    if (playerLordId > 0 && fief.ownerLordId == playerLordId)
                    {
                        fillColor = Color.Lerp(lCol, GoldHighlight, 0.26f);
                        fillAlpha = 248;
                    }
                    else
                    {
                        fillColor = lCol;
                        fillAlpha = 228;
                    }
                    return;
                }

                case MapMode.Diplomacy:
                {
                    ComputeDiplomacyColor(state, diplomacyRefKingdomId, fief.ownerKingdomId, out fillColor, out fillAlpha);
                    return;
                }

                case MapMode.TradeProsperity:
                {
                    float score = Mathf.Clamp01((fief.prosperity * 0.0065f) + (fief.development * 0.0035f));
                    if (_marketCenterFiefIds.Contains(fief.fiefId) || fief.HasBuilding(BuildingType.MarketHall))
                        score = Mathf.Clamp01(score + 0.12f);

                    Color low = new Color(0.84f, 0.75f, 0.56f, 1f);
                    Color mid = new Color(0.90f, 0.70f, 0.22f, 1f);
                    Color high = new Color(0.18f, 0.66f, 0.38f, 1f);
                    fillColor = score < 0.5f
                        ? Color.Lerp(low, mid, score * 2f)
                        : Color.Lerp(mid, high, (score - 0.5f) * 2f);
                    fillAlpha = 228;
                    return;
                }

                case MapMode.Terrain:
                default:
                {
                    fillColor = new Color(0.92f, 0.88f, 0.78f, 1f);
                    fillAlpha = 20; // ~0.08 so 4K antique watercolor parchment shines cleanly
                    return;
                }
            }
        }

        private void ComputeBlueprintFiefFill(
            CongiaFiefDef def,
            MapMode mode,
            int diplomacyRefKingdomId,
            int previewKingdomId,
            out Color fillColor,
            out byte fillAlpha)
        {
            switch (mode)
            {
                case MapMode.Diplomacy:
                {
                    if (diplomacyRefKingdomId <= 0 || def.initialKingdomId == diplomacyRefKingdomId)
                    {
                        fillColor = new Color(0.18f, 0.62f, 0.36f, 1f);
                        fillAlpha = 236;
                        return;
                    }
                    CongiaKingdomDef refK = _world != null ? _world.GetKingdom(diplomacyRefKingdomId) : null;
                    DiplomaticStance stance = refK != null ? refK.GetInitialStanceToward(def.initialKingdomId) : DiplomaticStance.Neutral;
                    GetStanceColor(stance, false, out fillColor, out fillAlpha);
                    return;
                }

                case MapMode.TradeProsperity:
                {
                    float score = Mathf.Clamp01(def.prosperity * 0.65f + def.development * 0.35f);
                    Color low = new Color(0.84f, 0.75f, 0.56f, 1f);
                    Color mid = new Color(0.90f, 0.70f, 0.22f, 1f);
                    Color high = new Color(0.18f, 0.66f, 0.38f, 1f);
                    fillColor = score < 0.5f
                        ? Color.Lerp(low, mid, score * 2f)
                        : Color.Lerp(mid, high, (score - 0.5f) * 2f);
                    fillAlpha = 224;
                    return;
                }

                case MapMode.Terrain:
                {
                    fillColor = new Color(0.92f, 0.88f, 0.78f, 1f);
                    fillAlpha = 20;
                    return;
                }

                case MapMode.Political:
                case MapMode.FiefOwnership:
                default:
                {
                    Color kCol = GetCachedKingdomColor(def.initialKingdomId);
                    float shade = 0.94f + (((def.id * 37) % 13) / 12f) * 0.12f;
                    fillColor = new Color(
                        Mathf.Clamp01(kCol.r * shade),
                        Mathf.Clamp01(kCol.g * shade),
                        Mathf.Clamp01(kCol.b * shade),
                        1f);
                    if (previewKingdomId > 0 && def.initialKingdomId == previewKingdomId)
                    {
                        fillColor = Color.Lerp(fillColor, GoldHighlight, 0.15f);
                        fillAlpha = 244;
                    }
                    else
                    {
                        fillAlpha = previewKingdomId > 0 ? (byte)165 : (byte)230;
                    }
                    return;
                }
            }
        }

        private static void ComputeDiplomacyColor(CampaignState state, int refKingdomId, int targetKingdomId, out Color color, out byte alpha)
        {
            if (refKingdomId <= 0 || targetKingdomId <= 0)
            {
                color = new Color(0.60f, 0.57f, 0.52f, 1f);
                alpha = 145;
                return;
            }

            if (refKingdomId == targetKingdomId)
            {
                color = new Color(0.18f, 0.62f, 0.36f, 1f);
                alpha = 240;
                return;
            }

            bool atWar = state.AreKingdomsAtWar(refKingdomId, targetKingdomId);
            KingdomState refK = state.GetKingdom(refKingdomId);
            DiplomaticStance stance = refK != null ? refK.GetStance(targetKingdomId) : DiplomaticStance.Neutral;
            GetStanceColor(stance, atWar, out color, out alpha);
        }

        private static void GetStanceColor(DiplomaticStance stance, bool atWar, out Color color, out byte alpha)
        {
            if (atWar || stance == DiplomaticStance.War)
            {
                color = new Color(0.82f, 0.19f, 0.16f, 1f);
                alpha = 242;
                return;
            }

            switch (stance)
            {
                case DiplomaticStance.Ally:
                case DiplomaticStance.Suzerain:
                case DiplomaticStance.Vassal:
                    color = new Color(0.28f, 0.72f, 0.44f, 1f);
                    alpha = 228;
                    break;
                case DiplomaticStance.Friendly:
                    color = new Color(0.26f, 0.70f, 0.80f, 1f);
                    alpha = 218;
                    break;
                case DiplomaticStance.Suspicion:
                case DiplomaticStance.Rival:
                    color = new Color(0.88f, 0.48f, 0.18f, 1f);
                    alpha = 226;
                    break;
                case DiplomaticStance.Neutral:
                default:
                    color = new Color(0.60f, 0.58f, 0.53f, 1f);
                    alpha = 145;
                    break;
            }
        }

        private void ComputeKingdomCentroids(CampaignState state)
        {
            _centroidSum.Clear();
            _centroidWeight.Clear();
            _kingdomCentroids.Clear();
            _activeKingdomIds.Clear();

            if (_world == null) return;

            if (state != null && state.fiefs != null)
            {
                for (int i = 0; i < state.fiefs.Count; i++)
                {
                    FiefState f = state.fiefs[i];
                    if (f == null || f.ownerKingdomId <= 0) continue;
                    CongiaFiefDef def = _world.GetFief(f.fiefId);
                    if (def == null) continue;

                    float w = f.tier == FiefTier.Capital ? 3.5f : (f.tier == FiefTier.City ? 1.6f : 1.0f);
                    AccumulateCentroid(f.ownerKingdomId, new Vector2(def.worldX, def.worldY), w);
                }
            }
            else if (_world.fiefs != null)
            {
                for (int i = 0; i < _world.fiefs.Count; i++)
                {
                    CongiaFiefDef def = _world.fiefs[i];
                    if (def == null || def.initialKingdomId <= 0) continue;

                    FiefTier tier = def.GetFiefTier();
                    float w = tier == FiefTier.Capital ? 3.5f : (tier == FiefTier.City ? 1.6f : 1.0f);
                    AccumulateCentroid(def.initialKingdomId, new Vector2(def.worldX, def.worldY), w);
                }
            }

            for (int i = 0; i < _activeKingdomIds.Count; i++)
            {
                int kid = _activeKingdomIds[i];
                float totalW = _centroidWeight[kid];
                if (totalW <= 0.001f) continue;

                Vector2 avg = _centroidSum[kid] / totalW;
                Vector2 nearest = avg;
                float bestSq = float.MaxValue;

                if (state != null && state.fiefs != null)
                {
                    for (int j = 0; j < state.fiefs.Count; j++)
                    {
                        FiefState f = state.fiefs[j];
                        if (f == null || f.ownerKingdomId != kid) continue;
                        CongiaFiefDef def = _world.GetFief(f.fiefId);
                        if (def == null) continue;
                        float dSq = (def.worldX - avg.x) * (def.worldX - avg.x) + (def.worldY - avg.y) * (def.worldY - avg.y);
                        if (dSq < bestSq)
                        {
                            bestSq = dSq;
                            nearest = new Vector2(def.worldX, def.worldY);
                        }
                    }
                }
                else if (_world.fiefs != null)
                {
                    for (int j = 0; j < _world.fiefs.Count; j++)
                    {
                        CongiaFiefDef def = _world.fiefs[j];
                        if (def == null || def.initialKingdomId != kid) continue;
                        float dSq = (def.worldX - avg.x) * (def.worldX - avg.x) + (def.worldY - avg.y) * (def.worldY - avg.y);
                        if (dSq < bestSq)
                        {
                            bestSq = dSq;
                            nearest = new Vector2(def.worldX, def.worldY);
                        }
                    }
                }

                Vector2 finalPos = GetFiefAtWorldPos(avg) > 0 ? Vector2.Lerp(avg, nearest, 0.25f) : nearest;
                _kingdomCentroids[kid] = finalPos;
            }
        }

        private void AccumulateCentroid(int kingdomId, Vector2 pos, float weight)
        {
            if (_centroidSum.TryGetValue(kingdomId, out Vector2 sum))
            {
                _centroidSum[kingdomId] = sum + pos * weight;
                _centroidWeight[kingdomId] += weight;
            }
            else
            {
                _centroidSum[kingdomId] = pos * weight;
                _centroidWeight[kingdomId] = weight;
                _activeKingdomIds.Add(kingdomId);
            }
        }

        private void UpdateKingdomLabels(CampaignState state)
        {
            int used = 0;
            for (int i = 0; i < _activeKingdomIds.Count && used < _kingdomLabels.Count; i++)
            {
                int kid = _activeKingdomIds[i];
                if (!_kingdomCentroids.TryGetValue(kid, out Vector2 pos))
                    continue;

                string kingdomName = null;
                if (state != null)
                {
                    KingdomState k = state.GetKingdom(kid);
                    if (k != null) kingdomName = k.name;
                }
                if (string.IsNullOrEmpty(kingdomName) && _world != null)
                {
                    CongiaKingdomDef def = _world.GetKingdom(kid);
                    if (def != null) kingdomName = def.name;
                }
                if (string.IsNullOrEmpty(kingdomName))
                    continue;

                HaloLabelSlot slot = _kingdomLabels[used++];
                slot.boundId = kid;
                slot.tr.position = new Vector3(pos.x, pos.y, KingdomLabelZ);
                SetHaloLabelText(slot, FormatSpacedUppercase(kingdomName));
                slot.root.SetActive(true);
            }

            for (int i = used; i < _kingdomLabels.Count; i++)
            {
                _kingdomLabels[i].boundId = -1;
                _kingdomLabels[i].root.SetActive(false);
            }
        }

        private void UpdateSettlementTints(CampaignState state, MapMode mode)
        {
            int playerLordId = state != null ? state.playerLordId : -1;
            bool showMarketRings = (mode == MapMode.TradeProsperity);

            for (int i = 0; i < _settlementMarkers.Count; i++)
            {
                SettlementMarkerSlot m = _settlementMarkers[i];
                bool isPlayer = false;
                if (state != null && playerLordId > 0)
                {
                    FiefState fs = state.GetFief(m.fiefId);
                    isPlayer = fs != null && fs.ownerLordId == playerLordId;
                }

                if (m.tier == FiefTier.Capital)
                    m.icon.color = CapitalTint;
                else if (showMarketRings && m.isMarketCenter)
                    m.icon.color = MarketSettlementTint;
                else if (isPlayer)
                    m.icon.color = PlayerSettlementTint;
                else
                    m.icon.color = DefaultSettlementTint;

                if (m.marketRing != null)
                {
                    m.marketRing.gameObject.SetActive(showMarketRings);
                }
            }
        }

        private void UpdateSiegeBadges(CampaignState state)
        {
            int used = 0;
            if (state != null && state.fiefs != null && _world != null)
            {
                for (int i = 0; i < state.fiefs.Count && used < _siegePool.Count; i++)
                {
                    FiefState f = state.fiefs[i];
                    if (f == null || f.siege == null || !f.siege.active) continue;

                    CongiaFiefDef def = _world.GetFief(f.fiefId);
                    if (def == null) continue;

                    SiegeBadgeSlot slot = _siegePool[used++];
                    slot.boundFiefId = f.fiefId;
                    slot.tr.position = new Vector3(def.worldX, def.worldY, SiegeZ);
                    slot.root.SetActive(true);
                }
            }

            if (used > 0)
            {
                float zRef = _lastLodZoom > 0f ? _lastLodZoom : (Camera.main != null ? Camera.main.orthographicSize : 28f);
                float siegeScale = Mathf.Lerp(0.85f, 2.20f, Mathf.InverseLerp(6f, 56f, zRef));
                for (int i = 0; i < used; i++)
                {
                    _siegePool[i].tr.localScale = new Vector3(siegeScale, siegeScale, 1f);
                }
            }

            for (int i = used; i < _siegePool.Count; i++)
            {
                _siegePool[i].boundFiefId = -1;
                _siegePool[i].root.SetActive(false);
            }
        }

        private void UpdateArmyBannersInternal(CampaignState state, MapMode mode, float zoom, bool emitTrails)
        {
            _fiefArmyStackCounts.Clear();
            _fiefArmyStackCursor.Clear();
            _renderedBannerPosByLord.Clear();

            if (state == null || state.lords == null)
            {
                for (int i = 0; i < _armyPool.Count; i++)
                    _armyPool[i].root.SetActive(false);
                return;
            }

            // First pass: count stationary land armies sharing a fief for clean radial fan-out
            for (int i = 0; i < state.lords.Count; i++)
            {
                LordState lord = state.lords[i];
                if (lord == null || lord.army == null) continue;
                if (!lord.isPlayer && lord.army.GetActiveSquadCount() <= 0 && lord.army.commanderHpRatio <= 0.01f) continue;

                if (!lord.army.isMoving && !lord.army.isAtSea && lord.army.currentFiefId > 0)
                {
                    if (_fiefArmyStackCounts.TryGetValue(lord.army.currentFiefId, out int c))
                        _fiefArmyStackCounts[lord.army.currentFiefId] = c + 1;
                    else
                        _fiefArmyStackCounts[lord.army.currentFiefId] = 1;
                }
            }

            float zNorm = Mathf.InverseLerp(6f, 56f, zoom);
            float aiScale = Mathf.Lerp(0.95f, 2.55f, zNorm);
            float playerScale = aiScale * 1.24f;
            float trailZoomScale = Mathf.Lerp(0.65f, 1.45f, zNorm);
            bool showAiCount = zoom <= 32f;
            float unscaledTime = Time.unscaledTime;

            int used = 0;
            for (int i = 0; i < state.lords.Count; i++)
            {
                LordState lord = state.lords[i];
                if (lord == null || lord.army == null) continue;

                int squadCount = lord.army.GetActiveSquadCount();
                if (!lord.isPlayer && squadCount <= 0 && lord.army.commanderHpRatio <= 0.01f)
                    continue;

                ArmyBannerSlot slot = EnsureArmyPoolSlot(used++);
                slot.boundLordId = lord.id;
                slot.isPlayer = lord.isPlayer;
                slot.isRuler = lord.isRuler;
                slot.isMoving = lord.army.isMoving;
                slot.isAtSea = lord.army.isAtSea;
                slot.walkCyclePhase = lord.army.walkCyclePhase;
                slot.headingDeg = lord.army.headingDeg;

                Vector2 rawPos = new Vector2(lord.army.worldX, lord.army.worldY);
                if (rawPos.sqrMagnitude < 0.01f && lord.army.currentFiefId > 0)
                {
                    TryGetFiefWorldPos(lord.army.currentFiefId, out rawPos);
                }

                Vector2 renderPos = rawPos;
                if (!lord.army.isMoving && !lord.army.isAtSea && lord.army.currentFiefId > 0 &&
                    _fiefArmyStackCounts.TryGetValue(lord.army.currentFiefId, out int totalAtFief) &&
                    totalAtFief > 1)
                {
                    _fiefArmyStackCursor.TryGetValue(lord.army.currentFiefId, out int idx);
                    _fiefArmyStackCursor[lord.army.currentFiefId] = idx + 1;
                    float angle = (idx / (float)totalAtFief) * Mathf.PI * 2f + 0.5f;
                    renderPos += new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * 1.15f;
                }
                else
                {
                    renderPos += new Vector2(0f, lord.army.isAtSea ? 0.15f : 0.48f);
                }

                slot.basePos = renderPos;
                _renderedBannerPosByLord[lord.id] = renderPos;

                Color bannerColor = (mode == MapMode.FiefOwnership || lord.isPlayer)
                    ? GetCachedLordColor(lord.id, lord.kingdomId)
                    : GetCachedKingdomColor(lord.kingdomId);
                slot.shield.color = bannerColor;

                bool showRim = lord.isPlayer || lord.isRuler;
                slot.rim.enabled = showRim;
                if (showRim)
                {
                    slot.rim.color = lord.isPlayer ? GoldHighlight : new Color(0.92f, 0.85f, 0.65f, 0.85f);
                }

                int baseOrder = lord.isPlayer ? 24 : 18;
                slot.rim.sortingOrder = baseOrder;
                slot.shield.sortingOrder = baseOrder + 1;
                slot.icon.sortingOrder = baseOrder + 2;
                slot.countRenderer.sortingOrder = baseOrder + 3;

                float s = lord.isPlayer ? playerScale : aiScale;
                slot.tr.localScale = new Vector3(s, s, 1f);
                slot.countRenderer.enabled = lord.isPlayer || showAiCount;

                // Switch seamlessly between heraldic land banner & sailing ship caravel
                ApplyArmyTokenPose(slot, s, unscaledTime);

                // Compact combat strength badge (allocates string ONLY when integer changes)
                int estTroops = Mathf.RoundToInt(squadCount * 100 * Mathf.Max(0.2f, lord.army.GetAverageHpRatio())) +
                                (lord.army.commanderHpRatio > 0.01f ? Mathf.RoundToInt(40 * lord.army.commanderHpRatio) : 0);
                if (slot.cachedCount != estTroops)
                {
                    slot.cachedCount = estTroops;
                    slot.countText.text = estTroops.ToString();
                }

                if (!slot.root.activeSelf)
                    slot.root.SetActive(true);

                // Emit pooled dust puffs (land) or expanding water wake ripples (sea) behind moving armies
                if (emitTrails && lord.army.isMoving)
                {
                    float step = lord.army.isAtSea ? 0.92f : 0.82f;
                    if (_lastTrailPosByLord.TryGetValue(lord.id, out Vector2 prevTrail))
                    {
                        float dSq = (rawPos - prevTrail).sqrMagnitude;
                        if (dSq >= step * step)
                        {
                            EmitTrailParticle(rawPos, lord.army.headingDeg, lord.army.isAtSea, trailZoomScale);
                            _lastTrailPosByLord[lord.id] = rawPos;
                        }
                    }
                    else
                    {
                        _lastTrailPosByLord[lord.id] = rawPos;
                    }
                }
                else if (!lord.army.isMoving)
                {
                    _lastTrailPosByLord[lord.id] = rawPos;
                }
            }

            for (int i = used; i < _armyPool.Count; i++)
            {
                _armyPool[i].boundLordId = -1;
                if (_armyPool[i].root.activeSelf)
                    _armyPool[i].root.SetActive(false);
            }
        }

        private static void ApplyArmyTokenPose(ArmyBannerSlot slot, float scaleFactor, float unscaledTime)
        {
            float z = slot.isPlayer ? PlayerArmyZ : AiArmyZ;

            if (slot.isAtSea)
            {
                if (slot.shield.sprite != _armyShipSprite)
                {
                    slot.shield.sprite = _armyShipSprite;
                    slot.icon.sprite = _armyShipHullSprite;
                    slot.icon.transform.localPosition = Vector3.zero;
                    slot.icon.transform.localScale = Vector3.one;
                    slot.icon.color = Color.white;
                }

                bool facingLeft = Mathf.Cos(slot.headingDeg * Mathf.Deg2Rad) < -0.12f;
                slot.shield.flipX = facingLeft;
                slot.icon.flipX = facingLeft;
                slot.rim.flipX = facingLeft;

                float waveRock = Mathf.Sin(unscaledTime * 2.8f + slot.phase) * 7.5f;
                float waveBob = Mathf.Sin(unscaledTime * 3.4f + slot.phase) * 0.08f * scaleFactor;
                Quaternion rockRot = Quaternion.Euler(0f, 0f, waveRock);

                slot.shield.transform.localRotation = rockRot;
                slot.icon.transform.localRotation = rockRot;
                slot.rim.transform.localRotation = rockRot;
                slot.tr.position = new Vector3(slot.basePos.x, slot.basePos.y + waveBob, z);
            }
            else
            {
                Sprite desiredEmblem = ProceduralArt.GetUnitIconSprite((slot.isPlayer || slot.isRuler) ? UnitType.Commander : UnitType.Infantry);
                if (slot.shield.sprite != _armyBannerSprite || slot.icon.sprite != desiredEmblem)
                {
                    slot.shield.sprite = _armyBannerSprite;
                    slot.icon.sprite = desiredEmblem;
                    slot.icon.transform.localPosition = new Vector3(0f, 0.06f, -0.01f);
                    slot.icon.transform.localScale = new Vector3(0.56f, 0.56f, 1f);
                    slot.icon.color = new Color(0.98f, 0.94f, 0.84f, 0.96f);
                }

                slot.shield.flipX = false;
                slot.icon.flipX = false;
                slot.rim.flipX = false;

                if (slot.isMoving)
                {
                    float phase = slot.walkCyclePhase > 0.001f ? slot.walkCyclePhase : (unscaledTime * 5.5f + slot.phase);
                    float strideBob = Mathf.Abs(Mathf.Sin(phase)) * 0.11f * scaleFactor;
                    float cosH = Mathf.Cos(slot.headingDeg * Mathf.Deg2Rad);
                    float leanDeg = -cosH * 6.5f + Mathf.Sin(phase) * 3.2f;
                    Quaternion strideRot = Quaternion.Euler(0f, 0f, leanDeg);

                    slot.shield.transform.localRotation = strideRot;
                    slot.icon.transform.localRotation = strideRot;
                    slot.rim.transform.localRotation = strideRot;
                    slot.tr.position = new Vector3(slot.basePos.x, slot.basePos.y + strideBob, z);
                }
                else
                {
                    slot.shield.transform.localRotation = Quaternion.identity;
                    slot.icon.transform.localRotation = Quaternion.identity;
                    slot.rim.transform.localRotation = Quaternion.identity;
                    slot.tr.position = new Vector3(slot.basePos.x, slot.basePos.y, z);
                }
            }
        }

        private void UpdatePlayerMarchPath(CampaignState state, float zoom)
        {
            if (_playerPathSegments.Count == 0) return;

            LordState player = state != null ? state.GetPlayerLord() : null;
            if (player == null || player.army == null || !player.army.isMoving)
            {
                DisableLinePool(_playerPathSegments);
                _playerIsPursuing = false;
                if (_playerTargetRing != null) _playerTargetRing.gameObject.SetActive(false);
                return;
            }

            CampaignArmyState army = player.army;
            bool isPursuing = army.pursuitTargetLordId > 0;
            bool isHostileTarget = isPursuing;
            if (!isHostileTarget && army.targetFiefId > 0)
            {
                FiefState tf = state.GetFief(army.targetFiefId);
                if (tf != null && state.AreKingdomsAtWar(player.kingdomId, tf.ownerKingdomId))
                    isHostileTarget = true;
            }
            _playerIsPursuing = isPursuing;

            float zNorm = Mathf.InverseLerp(6f, 56f, zoom);
            float lineW = Mathf.Lerp(0.18f, 0.54f, zNorm);
            Color landColor = isHostileTarget ? LandPathHostile : LandPathGold;

            Vector2 finalTargetPos = new Vector2(army.worldX, army.worldY);
            int usedSegments = 0;

            if (army.HasActiveWaypoints)
            {
                usedSegments = RenderWaypointRuns(
                    _playerPathSegments,
                    new Vector2(army.worldX, army.worldY),
                    army.waypoints,
                    army.waypointIndex,
                    landColor,
                    SeaPathBlue,
                    lineW,
                    MarchPathZ,
                    out finalTargetPos);
            }
            else if (army.pathFiefIds != null && army.pathFiefIds.Count > 0)
            {
                // Legacy fief-to-fief fallback
                _marchPointBuffer.Clear();
                _marchPointBuffer.Add(new Vector3(army.worldX, army.worldY, MarchPathZ));
                for (int i = 0; i < army.pathFiefIds.Count; i++)
                {
                    if (TryGetFiefWorldPos(army.pathFiefIds[i], out Vector2 pt))
                    {
                        _marchPointBuffer.Add(new Vector3(pt.x, pt.y, MarchPathZ));
                        finalTargetPos = pt;
                    }
                }

                if (_marchPointBuffer.Count >= 2)
                {
                    LineRenderer lr = _playerPathSegments[0];
                    lr.startColor = landColor;
                    lr.endColor = landColor;
                    lr.startWidth = lineW;
                    lr.endWidth = lineW * 0.88f;
                    lr.positionCount = _marchPointBuffer.Count;
                    for (int k = 0; k < _marchPointBuffer.Count; k++)
                        lr.SetPosition(k, _marchPointBuffer[k]);
                    lr.enabled = true;
                    usedSegments = 1;
                }
            }

            for (int i = usedSegments; i < _playerPathSegments.Count; i++)
            {
                _playerPathSegments[i].enabled = false;
            }

            // Position destination ring (or red pulsing pursuit reticle on pursued enemy army!)
            if (_playerTargetRing != null)
            {
                if (usedSegments > 0)
                {
                    if (isPursuing)
                    {
                        LordState prey = state.GetLord(army.pursuitTargetLordId);
                        if (prey != null && prey.army != null)
                            finalTargetPos = new Vector2(prey.army.worldX, prey.army.worldY);
                    }

                    _playerTargetRing.transform.position = new Vector3(finalTargetPos.x, finalTargetPos.y, MarchPathZ - 0.02f);
                    _playerTargetRing.color = isPursuing ? LandPathHostile : LandPathGold;
                    float rs = Mathf.Lerp(1.1f, 2.7f, zNorm) * (isPursuing ? 1.15f : 1.0f);
                    _playerTargetRing.transform.localScale = new Vector3(rs, rs, 1f);
                    if (!_playerTargetRing.gameObject.activeSelf)
                        _playerTargetRing.gameObject.SetActive(true);
                }
                else if (_playerTargetRing.gameObject.activeSelf)
                {
                    _playerTargetRing.gameObject.SetActive(false);
                }
            }
        }

        private void UpdateHoverPathVisual()
        {
            if (_hoverPathSegments.Count == 0) return;

            if (_hoverWaypointBuffer.Count < 1)
            {
                DisableLinePool(_hoverPathSegments);
                return;
            }

            Vector2 startPt;
            int startIndex = 0;
            LordState player = _lastState != null ? _lastState.GetPlayerLord() : null;
            if (player != null && player.army != null && (player.army.worldX > 0.01f || player.army.worldY > 0.01f))
            {
                startPt = new Vector2(player.army.worldX, player.army.worldY);
                Vector2 firstWp = new Vector2(_hoverWaypointBuffer[0].x, _hoverWaypointBuffer[0].y);
                if ((firstWp - startPt).sqrMagnitude < 0.04f)
                {
                    startIndex = 1;
                }
            }
            else
            {
                if (_hoverWaypointBuffer.Count < 2)
                {
                    DisableLinePool(_hoverPathSegments);
                    return;
                }
                startPt = new Vector2(_hoverWaypointBuffer[0].x, _hoverWaypointBuffer[0].y);
                startIndex = 1;
            }

            if (startIndex >= _hoverWaypointBuffer.Count)
            {
                DisableLinePool(_hoverPathSegments);
                return;
            }

            float zoom = _lastLodZoom > 0f ? _lastLodZoom : (Camera.main != null ? Camera.main.orthographicSize : 28f);
            float zNorm = Mathf.InverseLerp(6f, 56f, zoom);
            float lineW = Mathf.Lerp(0.14f, 0.40f, zNorm);
            Color landColor = _hoverPreviewHostile ? HoverLandHostile : HoverLandGold;

            int used = RenderWaypointRuns(
                _hoverPathSegments,
                startPt,
                _hoverWaypointBuffer,
                startIndex,
                landColor,
                HoverSeaBlue,
                lineW,
                MarchPathZ + 0.04f,
                out _);

            for (int i = used; i < _hoverPathSegments.Count; i++)
            {
                _hoverPathSegments[i].enabled = false;
            }
        }

        /// <summary>
        /// Splits a waypoint polyline into contiguous land vs sea LineRenderer runs with seamless
        /// shared bridge vertices at ports and zero heap allocations.
        /// </summary>
        private int RenderWaypointRuns(
            List<LineRenderer> pool,
            Vector2 startPos,
            IList<ArmyWaypoint> waypoints,
            int startIndex,
            Color landColor,
            Color seaColor,
            float lineWidth,
            float zPos,
            out Vector2 lastPos)
        {
            lastPos = startPos;
            if (waypoints == null || startIndex < 0 || startIndex >= waypoints.Count)
                return 0;

            int segIdx = 0;
            int idx = startIndex;
            Vector2 runAnchor = startPos;

            while (idx < waypoints.Count && segIdx < pool.Count)
            {
                bool runIsSea = waypoints[idx].isSea;
                _marchPointBuffer.Clear();
                _marchPointBuffer.Add(new Vector3(runAnchor.x, runAnchor.y, zPos));

                while (idx < waypoints.Count && waypoints[idx].isSea == runIsSea)
                {
                    ArmyWaypoint wp = waypoints[idx];
                    Vector2 pt = new Vector2(wp.x, wp.y);
                    _marchPointBuffer.Add(new Vector3(pt.x, pt.y, zPos));
                    runAnchor = pt;
                    lastPos = pt;
                    idx++;
                }

                if (_marchPointBuffer.Count >= 2)
                {
                    LineRenderer lr = pool[segIdx++];
                    Color col = runIsSea ? seaColor : landColor;
                    lr.startColor = col;
                    lr.endColor = col;
                    lr.startWidth = lineWidth;
                    lr.endWidth = lineWidth * 0.88f;
                    lr.positionCount = _marchPointBuffer.Count;
                    for (int k = 0; k < _marchPointBuffer.Count; k++)
                        lr.SetPosition(k, _marchPointBuffer[k]);
                    lr.enabled = true;
                }
            }

            return segIdx;
        }

        private static void DisableLinePool(List<LineRenderer> pool)
        {
            for (int i = 0; i < pool.Count; i++)
            {
                if (pool[i] != null && pool[i].enabled)
                    pool[i].enabled = false;
            }
        }

        private void UpdateTradeArcs(CampaignState state, MapMode mode)
        {
            int used = 0;
            bool showRoutes = state != null && _world != null && mode != MapMode.Terrain && state.tradeCharters != null;
            bool brightMode = (mode == MapMode.TradeProsperity);

            if (showRoutes)
            {
                int playerLordId = state.playerLordId;
                Color arcStart = brightMode
                    ? new Color(0.98f, 0.82f, 0.26f, 0.90f)
                    : new Color(0.92f, 0.76f, 0.30f, 0.32f);
                Color arcEnd = brightMode
                    ? new Color(0.32f, 0.88f, 0.54f, 0.90f)
                    : new Color(0.50f, 0.80f, 0.56f, 0.32f);
                float width = brightMode ? 0.30f : 0.16f;

                for (int i = 0; i < state.tradeCharters.Count && used < _tradeArcPool.Count; i++)
                {
                    LordTradeCharter ch = state.tradeCharters[i];
                    if (ch == null || !ch.isActive || ch.lordId != playerLordId) continue;

                    CongiaMarketDef market = _world.GetMarket(ch.targetMarketId);
                    if (market == null) continue;

                    if (!TryGetFiefWorldPos(ch.sourceFiefId, out Vector2 a) ||
                        !TryGetFiefWorldPos(market.centerFiefId, out Vector2 b))
                        continue;

                    LineRenderer lr = _tradeArcPool[used++];
                    lr.startColor = arcStart;
                    lr.endColor = arcEnd;
                    lr.startWidth = width;
                    lr.endWidth = width;

                    Vector2 mid = (a + b) * 0.5f;
                    Vector2 delta = b - a;
                    float dist = delta.magnitude;
                    Vector2 perp = dist > 0.01f ? new Vector2(-delta.y, delta.x) / dist : Vector2.up;
                    Vector2 ctrl = mid + perp * Mathf.Clamp(dist * 0.18f, 1.5f, 9f);

                    for (int s = 0; s < TradeArcSegments; s++)
                    {
                        float t = s / (float)(TradeArcSegments - 1);
                        float inv = 1f - t;
                        Vector2 p = inv * inv * a + 2f * inv * t * ctrl + t * t * b;
                        _arcPointBuffer[s] = new Vector3(p.x, p.y, TradeArcZ);
                    }
                    lr.SetPositions(_arcPointBuffer);
                    lr.enabled = true;
                }
            }

            for (int i = used; i < _tradeArcPool.Count; i++)
            {
                _tradeArcPool[i].enabled = false;
            }
        }

        private void UpdateFocusLabel(CampaignState state, int selectedFiefId, int hoveredFiefId)
        {
            if (_focusLabel == null) return;

            int focusId = hoveredFiefId > 0 ? hoveredFiefId : selectedFiefId;
            if (focusId <= 0 || _world == null)
            {
                _focusLabel.boundId = -1;
                _focusLabel.root.SetActive(false);
                return;
            }

            CongiaFiefDef def = _world.GetFief(focusId);
            if (def == null)
            {
                _focusLabel.boundId = -1;
                _focusLabel.root.SetActive(false);
                return;
            }

            _focusLabel.boundId = focusId;
            SetHaloLabelText(_focusLabel, def.DisplayName);
            float zoomScale = Mathf.Lerp(0.60f, 1.65f, Mathf.InverseLerp(6f, 56f, _lastLodZoom > 0f ? _lastLodZoom : 28f));
            _focusLabel.tr.position = new Vector3(def.worldX, def.worldY + 1.35f * zoomScale, FocusLabelZ);
            _focusLabel.root.SetActive(true);
        }

        private void ApplyZoomLod(float zoom)
        {
            float zoomNorm = Mathf.InverseLerp(6f, 56f, zoom);

            // 1. Settlement markers LOD by tier
            float capScale = Mathf.Lerp(0.75f, 2.30f, zoomNorm);
            float cityScale = Mathf.Lerp(0.55f, 1.25f, zoomNorm);
            float townScale = Mathf.Lerp(0.42f, 0.85f, zoomNorm);
            float villageScale = Mathf.Lerp(0.32f, 0.60f, zoomNorm);

            bool showCities = zoom <= 38f;
            bool showTowns = zoom <= 24f;
            bool showVillages = zoom <= 15f;
            bool highlightMarkets = (_lastMapMode == MapMode.TradeProsperity);

            for (int i = 0; i < _settlementMarkers.Count; i++)
            {
                SettlementMarkerSlot m = _settlementMarkers[i];
                bool alwaysShow = (m.tier == FiefTier.Capital) ||
                                  (m.fiefId == _lastSelectedFiefId) ||
                                  (m.fiefId == _lastHoveredFiefId) ||
                                  (highlightMarkets && m.isMarketCenter && zoom <= 48f);

                bool visible;
                float s;
                switch (m.tier)
                {
                    case FiefTier.Capital:
                        visible = true;
                        s = capScale;
                        break;
                    case FiefTier.City:
                        visible = alwaysShow || showCities;
                        s = cityScale;
                        break;
                    case FiefTier.Town:
                        visible = alwaysShow || showTowns;
                        s = townScale;
                        break;
                    default:
                        visible = alwaysShow || showVillages;
                        s = villageScale;
                        break;
                }

                if (m.go.activeSelf != visible)
                    m.go.SetActive(visible);
                if (visible)
                    m.tr.localScale = new Vector3(s, s, 1f);
            }

            // 2. Kingdom labels scale smoothly with zoom and gently fade out when deeply zoomed in
            float kingdomScale = Mathf.Lerp(0.45f, 1.75f, zoomNorm);
            float kingdomAlpha = Mathf.InverseLerp(10f, 18f, zoom);
            Color kMain = new Color(KingdomInk.r, KingdomInk.g, KingdomInk.b, KingdomInk.a * kingdomAlpha);
            Color kHalo = new Color(ParchmentHalo.r, ParchmentHalo.g, ParchmentHalo.b, ParchmentHalo.a * kingdomAlpha);
            bool showKingdomLabels = kingdomAlpha > 0.03f;

            for (int i = 0; i < _kingdomLabels.Count; i++)
            {
                HaloLabelSlot kl = _kingdomLabels[i];
                if (kl.boundId <= 0) continue;
                kl.tr.localScale = new Vector3(kingdomScale, kingdomScale, 1f);
                kl.mainText.color = kMain;
                kl.haloA.color = kHalo;
                kl.haloB.color = kHalo;
                if (kl.root.activeSelf != showKingdomLabels)
                    kl.root.SetActive(showKingdomLabels);
            }

            // 3. Capital labels scale gently with zoom
            float capLblScale = Mathf.Lerp(0.50f, 1.45f, zoomNorm);
            bool showCapLabels = zoom <= 52f;
            for (int i = 0; i < _capitalLabels.Count; i++)
            {
                HaloLabelSlot cl = _capitalLabels[i];
                if (cl.root.activeSelf != showCapLabels)
                    cl.root.SetActive(showCapLabels);
                if (showCapLabels)
                {
                    cl.tr.localScale = new Vector3(capLblScale, capLblScale, 1f);
                    if (TryGetFiefWorldPos(cl.boundId, out Vector2 pos))
                        cl.tr.position = new Vector3(pos.x, pos.y + 1.25f * capScale, SettlementLabelZ);
                }
            }

            // 4. Focus label scale
            if (_focusLabel != null && _focusLabel.root.activeSelf)
            {
                float focusScale = Mathf.Lerp(0.60f, 1.65f, zoomNorm);
                _focusLabel.tr.localScale = new Vector3(focusScale, focusScale, 1f);
                if (TryGetFiefWorldPos(_focusLabel.boundId, out Vector2 pos))
                    _focusLabel.tr.position = new Vector3(pos.x, pos.y + 1.35f * focusScale, FocusLabelZ);
            }

            // 5. Army banners scale cleanly across close-up (6f) through overview (56f)
            float aiBannerScale = Mathf.Lerp(0.95f, 2.55f, zoomNorm);
            float playerBannerScale = aiBannerScale * 1.24f;
            bool showAiCounts = zoom <= 32f;

            for (int i = 0; i < _armyPool.Count; i++)
            {
                ArmyBannerSlot a = _armyPool[i];
                if (!a.root.activeSelf) continue;
                float s = a.isPlayer ? playerBannerScale : aiBannerScale;
                a.tr.localScale = new Vector3(s, s, 1f);
                a.countRenderer.enabled = a.isPlayer || showAiCounts;
            }

            // 6. Siege badges & march lines scale gently
            float siegeScale = Mathf.Lerp(0.85f, 2.20f, zoomNorm);
            for (int i = 0; i < _siegePool.Count; i++)
            {
                if (_siegePool[i].root.activeSelf)
                    _siegePool[i].tr.localScale = new Vector3(siegeScale, siegeScale, 1f);
            }

            float mw = Mathf.Lerp(0.18f, 0.54f, zoomNorm);
            for (int i = 0; i < _playerPathSegments.Count; i++)
            {
                if (_playerPathSegments[i].enabled)
                {
                    _playerPathSegments[i].startWidth = mw;
                    _playerPathSegments[i].endWidth = mw * 0.88f;
                }
            }

            float hw = Mathf.Lerp(0.14f, 0.40f, zoomNorm);
            for (int i = 0; i < _hoverPathSegments.Count; i++)
            {
                if (_hoverPathSegments[i].enabled)
                {
                    _hoverPathSegments[i].startWidth = hw;
                    _hoverPathSegments[i].endWidth = hw * 0.88f;
                }
            }

            if (_playerTargetRing != null && _playerTargetRing.gameObject.activeSelf)
            {
                float rs = Mathf.Lerp(1.1f, 2.7f, zoomNorm) * (_playerIsPursuing ? 1.15f : 1.0f);
                _playerTargetRing.transform.localScale = new Vector3(rs, rs, 1f);
            }
        }

        private void UpdateDynamicSettlementLabels(Camera cam, float zoom)
        {
            if (zoom > 24f || _world == null)
            {
                for (int i = 0; i < _dynamicSettlementLabels.Count; i++)
                    _dynamicSettlementLabels[i].root.SetActive(false);
                return;
            }

            float halfH = zoom + 2f;
            float halfW = zoom * cam.aspect + 3f;
            Vector3 cp = cam.transform.position;
            float minX = cp.x - halfW;
            float maxX = cp.x + halfW;
            float minY = cp.y - halfH;
            float maxY = cp.y + halfH;

            bool allowTowns = zoom <= 15f;
            bool allowVillages = zoom <= 10.5f;
            float lblScale = Mathf.Lerp(0.48f, 1.05f, Mathf.InverseLerp(6f, 24f, zoom));
            float yOffset = 0.92f * lblScale;

            _placedLabelRects.Clear();
            for (int i = 0; i < _capitalLabels.Count; i++)
            {
                HaloLabelSlot cl = _capitalLabels[i];
                if (!cl.root.activeSelf) continue;
                Vector3 p = cl.tr.position;
                _placedLabelRects.Add(new Rect(p.x - 4.5f, p.y - 1.2f, 9.0f, 2.4f));
            }
            if (_focusLabel != null && _focusLabel.root.activeSelf)
            {
                Vector3 p = _focusLabel.tr.position;
                _placedLabelRects.Add(new Rect(p.x - 4.5f, p.y - 1.2f, 9.0f, 2.4f));
            }

            int used = 0;
            for (int pass = 0; pass < 2 && used < _dynamicSettlementLabels.Count; pass++)
            {
                if (pass == 1 && !allowTowns) break;

                for (int i = 0; i < _settlementMarkers.Count && used < _dynamicSettlementLabels.Count; i++)
                {
                    SettlementMarkerSlot m = _settlementMarkers[i];
                    if (m.tier == FiefTier.Capital) continue;
                    if (m.fiefId == _lastHoveredFiefId || m.fiefId == _lastSelectedFiefId) continue;

                    if (pass == 0 && m.tier != FiefTier.City) continue;
                    if (pass == 1)
                    {
                        if (m.tier == FiefTier.City) continue;
                        if (m.tier == FiefTier.Village && !allowVillages) continue;
                    }

                    if (m.worldPos.x < minX || m.worldPos.x > maxX || m.worldPos.y < minY || m.worldPos.y > maxY)
                        continue;

                    CongiaFiefDef def = _world.GetFief(m.fiefId);
                    if (def == null) continue;
                    string label = def.DisplayName;
                    if (string.IsNullOrEmpty(label)) continue;

                    float approxW = (label.Length * 0.42f + 1.0f) * lblScale;
                    float approxH = 1.05f * lblScale;
                    float lx = m.worldPos.x;
                    float ly = m.worldPos.y + yOffset;
                    Rect box = new Rect(lx - approxW * 0.5f, ly - approxH * 0.5f, approxW, approxH);

                    if (OverlapsAny(box)) continue;
                    _placedLabelRects.Add(box);

                    HaloLabelSlot slot = _dynamicSettlementLabels[used++];
                    slot.boundId = m.fiefId;
                    SetHaloLabelText(slot, label);
                    slot.tr.position = new Vector3(lx, ly, SettlementLabelZ);
                    slot.tr.localScale = new Vector3(lblScale, lblScale, 1f);
                    slot.root.SetActive(true);
                }
            }

            for (int i = used; i < _dynamicSettlementLabels.Count; i++)
            {
                _dynamicSettlementLabels[i].root.SetActive(false);
            }
        }

        private bool OverlapsAny(Rect candidate)
        {
            for (int i = 0; i < _placedLabelRects.Count; i++)
            {
                if (_placedLabelRects[i].Overlaps(candidate))
                    return true;
            }
            return false;
        }

        private void AnimateLiveOverlays(float zoom)
        {
            float t = Time.unscaledTime;
            float zoomNorm = Mathf.InverseLerp(6f, 56f, zoom);

            // If RefreshArmyTransformsFast didn't run this frame (e.g. paused), still fade trails & rock ships gently
            if (_fastTransformUpdatedFrame != Time.frameCount)
            {
                TickTrailParticles(Time.unscaledDeltaTime);
                float aiScale = Mathf.Lerp(0.95f, 2.55f, zoomNorm);
                float playerScale = aiScale * 1.24f;
                for (int i = 0; i < _armyPool.Count; i++)
                {
                    ArmyBannerSlot a = _armyPool[i];
                    if (!a.root.activeSelf || (!a.isAtSea && !a.isMoving)) continue;
                    ApplyArmyTokenPose(a, a.isPlayer ? playerScale : aiScale, t);
                }
            }

            // Pulsing crimson siege rings
            float ringPulse = 1.95f + 0.35f * Mathf.Sin(t * 4.2f);
            float ringAlpha = 0.65f + 0.30f * Mathf.Sin(t * 4.2f);
            for (int i = 0; i < _siegePool.Count; i++)
            {
                SiegeBadgeSlot s = _siegePool[i];
                if (!s.root.activeSelf) continue;
                s.ring.transform.localScale = new Vector3(ringPulse, ringPulse, 1f);
                s.ring.color = new Color(0.92f, 0.20f, 0.16f, ringAlpha);
            }

            // Destination ring rotation / crimson pursuit reticle pulse
            if (_playerTargetRing != null && _playerTargetRing.gameObject.activeSelf)
            {
                if (_playerIsPursuing)
                {
                    _playerTargetRing.transform.rotation = Quaternion.Euler(0f, 0f, -t * 58f);
                    float pulse = 1.0f + 0.18f * Mathf.Sin(t * 6.5f);
                    float baseScale = Mathf.Lerp(1.1f, 2.7f, zoomNorm) * 1.15f * pulse;
                    _playerTargetRing.transform.localScale = new Vector3(baseScale, baseScale, 1f);
                    _playerTargetRing.color = new Color(0.96f, 0.20f, 0.16f, 0.72f + 0.26f * Mathf.Sin(t * 6.5f));
                }
                else
                {
                    _playerTargetRing.transform.rotation = Quaternion.Euler(0f, 0f, t * 28f);
                }
            }
        }

        private static Sprite GetSpriteForTier(FiefTier tier)
        {
            switch (tier)
            {
                case FiefTier.Capital: return _capitalCrownSprite;
                case FiefTier.City: return _cityBastionSprite;
                case FiefTier.Town: return _townKeepSprite;
                default: return _villageDotSprite;
            }
        }

        public static Color ParseHexColor(string hex, Color fallback)
        {
            if (string.IsNullOrWhiteSpace(hex)) return fallback;
            string s = hex.Trim();
            if (!s.StartsWith("#")) s = "#" + s;
            return ColorUtility.TryParseHtmlString(s, out Color parsed) ? parsed : fallback;
        }

        private static Color ShiftColorDeterministically(Color baseCol, int seed)
        {
            Color.RGBToHSV(baseCol, out float h, out float s, out float v);
            float hueShift = (((Mathf.Abs(seed) * 73) % 100) / 100f - 0.5f) * 0.22f;
            float valShift = (((Mathf.Abs(seed) * 29) % 100) / 100f - 0.5f) * 0.18f;
            h = (h + hueShift + 1f) % 1f;
            s = Mathf.Clamp(s + 0.08f, 0.32f, 0.82f);
            v = Mathf.Clamp(v + valShift, 0.42f, 0.88f);
            return Color.HSVToRGB(h, s, v);
        }

        private static Color32 ToColor32WithAlpha(Color c, byte alpha)
        {
            return new Color32(
                (byte)Mathf.Clamp(Mathf.RoundToInt(c.r * 255f), 0, 255),
                (byte)Mathf.Clamp(Mathf.RoundToInt(c.g * 255f), 0, 255),
                (byte)Mathf.Clamp(Mathf.RoundToInt(c.b * 255f), 0, 255),
                alpha);
        }

        private static string FormatSpacedUppercase(string name)
        {
            if (string.IsNullOrEmpty(name)) return string.Empty;
            string upper = name.ToUpperInvariant();
            var sb = new StringBuilder(upper.Length * 2);
            for (int i = 0; i < upper.Length; i++)
            {
                if (i > 0) sb.Append(' ');
                sb.Append(upper[i]);
            }
            return sb.ToString();
        }

        private static float SmoothStep01(float edge0, float edge1, float x)
        {
            float t = (x - edge0) / (edge1 - edge0);
            if (t <= 0f) return 0f;
            if (t >= 1f) return 1f;
            return t * t * (3f - 2f * t);
        }

        private static float LineCov(float dist, float halfWidth)
        {
            if (dist <= halfWidth) return 1f;
            float aa = halfWidth * 0.75f + 0.025f;
            if (dist >= halfWidth + aa) return 0f;
            return 1f - (dist - halfWidth) / aa;
        }

        private static bool PointInTri(float px, float py, float ax, float ay, float bx, float by, float cx, float cy)
        {
            float d1 = (px - bx) * (ay - by) - (ax - bx) * (py - by);
            float d2 = (px - cx) * (by - cy) - (bx - cx) * (py - cy);
            float d3 = (px - ax) * (cy - ay) - (cx - ax) * (py - ay);
            bool hasNeg = (d1 < 0f) || (d2 < 0f) || (d3 < 0f);
            bool hasPos = (d1 > 0f) || (d2 > 0f) || (d3 > 0f);
            return !(hasNeg && hasPos);
        }

        private static float DistToSegment(float px, float py, float ax, float ay, float bx, float by)
        {
            float abx = bx - ax;
            float aby = by - ay;
            float lenSq = abx * abx + aby * aby;
            float t = lenSq > 1e-6f ? Mathf.Clamp01(((px - ax) * abx + (py - ay) * aby) / lenSq) : 0f;
            float dx = px - (ax + abx * t);
            float dy = py - (ay + aby * t);
            return Mathf.Sqrt(dx * dx + dy * dy);
        }

        private static void EnsureProceduralSprites()
        {
            if (_capitalCrownSprite == null) _capitalCrownSprite = CreateCapitalCrownSprite();
            if (_cityBastionSprite == null) _cityBastionSprite = CreateCityBastionSprite();
            if (_townKeepSprite == null) _townKeepSprite = CreateTownKeepSprite();
            if (_villageDotSprite == null) _villageDotSprite = CreateVillageDotSprite();
            if (_armyBannerSprite == null) _armyBannerSprite = CreateArmyBannerSprite(isRim: false);
            if (_armyRimSprite == null) _armyRimSprite = CreateArmyBannerSprite(isRim: true);
            if (_armyShipSprite == null) _armyShipSprite = CreateArmyShipSailSprite();
            if (_armyShipHullSprite == null) _armyShipHullSprite = CreateArmyShipHullSprite();
            if (_siegeSwordsSprite == null) _siegeSwordsSprite = CreateSiegeSwordsSprite();
            if (_marketRingSprite == null) _marketRingSprite = CreateMarketRingSprite();
            if (_dustPuffSprite == null) _dustPuffSprite = CreateDustPuffSprite();
            if (_wakeRippleSprite == null) _wakeRippleSprite = CreateWakeRippleSprite();
            if (_ribbonCartoucheSprite == null) _ribbonCartoucheSprite = CreateRibbonCartoucheSprite();
            if (_compassRoseSprite == null) _compassRoseSprite = CreateCompassRoseSprite();
            if (_scaleBarSprite == null) _scaleBarSprite = CreateScaleBarSprite();
            if (_dashedLineTex == null) _dashedLineTex = CreateDashedLineTexture();
        }

        private static Sprite CreateCapitalCrownSprite()
        {
            const int s = 64;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            var px = new Color[s * s];
            Color ink = new Color(0.14f, 0.09f, 0.05f, 1f);
            Color disc = new Color(0.24f, 0.16f, 0.10f, 0.92f);

            for (int y = 0; y < s; y++)
            {
                float ny = ((y + 0.5f) / s) * 2f - 1f;
                for (int x = 0; x < s; x++)
                {
                    float nx = ((x + 0.5f) / s) * 2f - 1f;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    if (r > 0.94f) { px[y * s + x] = Color.clear; continue; }

                    bool outerRing = r >= 0.78f;
                    bool innerRing = r >= 0.70f && r < 0.78f;

                    bool crownBase = ny >= -0.42f && ny <= -0.18f && Mathf.Abs(nx) <= 0.48f;
                    bool leftPeak = nx <= -0.12f && nx >= -0.50f && ny >= -0.20f && ny <= 0.42f - Mathf.Abs(nx + 0.34f) * 2.3f;
                    bool midPeak = Mathf.Abs(nx) <= 0.22f && ny >= -0.20f && ny <= 0.54f - Mathf.Abs(nx) * 2.5f;
                    bool rightPeak = nx >= 0.12f && nx <= 0.50f && ny >= -0.20f && ny <= 0.42f - Mathf.Abs(nx - 0.34f) * 2.3f;

                    if (outerRing) px[y * s + x] = ink;
                    else if (innerRing || crownBase || leftPeak || midPeak || rightPeak) px[y * s + x] = Color.white;
                    else px[y * s + x] = disc;
                }
            }
            tex.SetPixels(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), s);
        }

        private static Sprite CreateCityBastionSprite()
        {
            const int s = 48;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            var px = new Color[s * s];
            Color ink = new Color(0.16f, 0.11f, 0.07f, 1f);

            for (int y = 0; y < s; y++)
            {
                float ny = Mathf.Abs(((y + 0.5f) / s) * 2f - 1f);
                for (int x = 0; x < s; x++)
                {
                    float nx = Mathf.Abs(((x + 0.5f) / s) * 2f - 1f);
                    float oct = Mathf.Max(Mathf.Max(nx, ny), (nx + ny) * 0.74f);
                    if (oct > 0.86f) px[y * s + x] = Color.clear;
                    else if (oct > 0.64f) px[y * s + x] = ink;
                    else if (oct < 0.24f) px[y * s + x] = ink;
                    else px[y * s + x] = Color.white;
                }
            }
            tex.SetPixels(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), s);
        }

        private static Sprite CreateTownKeepSprite()
        {
            const int s = 32;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            var px = new Color[s * s];
            Color ink = new Color(0.16f, 0.11f, 0.07f, 1f);

            for (int y = 0; y < s; y++)
            {
                float ny = Mathf.Abs(((y + 0.5f) / s) * 2f - 1f);
                for (int x = 0; x < s; x++)
                {
                    float nx = Mathf.Abs(((x + 0.5f) / s) * 2f - 1f);
                    float d = nx + ny;
                    if (d > 0.88f) px[y * s + x] = Color.clear;
                    else if (d > 0.60f) px[y * s + x] = ink;
                    else px[y * s + x] = Color.white;
                }
            }
            tex.SetPixels(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), s);
        }

        private static Sprite CreateVillageDotSprite()
        {
            const int s = 24;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            var px = new Color[s * s];
            Color ink = new Color(0.18f, 0.12f, 0.08f, 0.92f);

            for (int y = 0; y < s; y++)
            {
                float ny = ((y + 0.5f) / s) * 2f - 1f;
                for (int x = 0; x < s; x++)
                {
                    float nx = ((x + 0.5f) / s) * 2f - 1f;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    if (r > 0.82f) px[y * s + x] = Color.clear;
                    else if (r > 0.52f) px[y * s + x] = ink;
                    else px[y * s + x] = Color.white;
                }
            }
            tex.SetPixels(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), s);
        }

        private static Sprite CreateArmyBannerSprite(bool isRim)
        {
            const int w = 64;
            const int h = 76;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            var px = new Color[w * h];
            Color ink = new Color(0.12f, 0.08f, 0.05f, 1f);
            Color trim = new Color(0.96f, 0.91f, 0.78f, 1f);

            for (int y = 0; y < h; y++)
            {
                float ny = ((y + 0.5f) / h) * 2f - 1f;
                for (int x = 0; x < w; x++)
                {
                    float nx = Mathf.Abs(((x + 0.5f) / w) * 2f - 1f);
                    float maxW = ny >= 0.05f
                        ? 0.80f
                        : 0.80f * Mathf.Pow(Mathf.Clamp01((ny + 0.90f) / 0.95f), 0.72f);

                    bool inside = ny <= 0.86f && ny >= -0.90f && nx <= maxW;
                    if (!inside)
                    {
                        px[y * w + x] = Color.clear;
                        continue;
                    }

                    if (isRim)
                    {
                        px[y * w + x] = Color.white;
                        continue;
                    }

                    bool outerBorder = ny > 0.74f || (maxW - nx) < 0.11f || ny < -0.78f;
                    bool innerTrim = !outerBorder && (ny > 0.66f || (maxW - nx) < 0.17f);
                    if (outerBorder) px[y * w + x] = ink;
                    else if (innerTrim) px[y * w + x] = trim;
                    else px[y * w + x] = Color.white;
                }
            }
            tex.SetPixels(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 64f);
        }

        /// <summary>
        /// Medieval cog/caravel billowing heraldic sail & masthead pennant (white for kingdom/house color tinting).
        /// Paired with CreateArmyShipHullSprite() for a rich oak hull + vibrantly colored billowing sail.
        /// </summary>
        private static Sprite CreateArmyShipSailSprite()
        {
            const int w = 64;
            const int h = 76;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            var px = new Color[w * h];
            Color ink = new Color(0.14f, 0.09f, 0.06f, 1f);

            for (int y = 0; y < h; y++)
            {
                float ny = ((y + 0.5f) / h) * 2f - 1f; // -1 bottom, +1 top
                for (int x = 0; x < w; x++)
                {
                    float nx = ((x + 0.5f) / w) * 2f - 1f; // -1 left, +1 right

                    // Billowing main square sail curving rightward (+X bow)
                    float sailCurve = 0.22f * Mathf.Cos(((ny - 0.18f) / 0.44f) * Mathf.PI * 0.5f);
                    float sailLeft = -0.46f + sailCurve * 0.45f;
                    float sailRight = 0.44f + sailCurve;
                    bool inSail = ny >= -0.22f && ny <= 0.60f && nx >= sailLeft && nx <= sailRight;

                    // Small fluttering masthead pennant at top
                    bool inPennant = ny >= 0.66f && ny <= 0.84f && nx >= 0.0f && nx <= 0.46f &&
                                     Mathf.Abs(ny - 0.75f) <= (0.48f - nx) * 0.22f;

                    if (inSail)
                    {
                        bool edge = ny < -0.15f || ny > 0.53f || (nx - sailLeft) < 0.08f || (sailRight - nx) < 0.08f;
                        if (edge)
                        {
                            px[y * w + x] = ink;
                        }
                        else
                        {
                            // Soft wind-billow highlight shading on the sail
                            float shade = 0.82f + 0.18f * Mathf.Clamp01((nx - sailLeft) / Mathf.Max(0.1f, sailRight - sailLeft));
                            px[y * w + x] = new Color(shade, shade, shade, 1f);
                        }
                    }
                    else if (inPennant)
                    {
                        px[y * w + x] = Color.white;
                    }
                    else
                    {
                        px[y * w + x] = Color.clear;
                    }
                }
            }
            tex.SetPixels(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 64f);
        }

        /// <summary>
        /// Rich warm oak wooden hull, mast, yardarm, and white foam waterline for the medieval caravel token.
        /// Drawn untinted over the heraldic colored sail.
        /// </summary>
        private static Sprite CreateArmyShipHullSprite()
        {
            const int w = 64;
            const int h = 76;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            var px = new Color[w * h];
            Color ink = new Color(0.13f, 0.08f, 0.05f, 1f);
            Color oakLight = new Color(0.58f, 0.39f, 0.21f, 1f);
            Color oakDark = new Color(0.38f, 0.24f, 0.12f, 1f);
            Color foam = new Color(0.92f, 0.96f, 0.98f, 0.90f);

            for (int y = 0; y < h; y++)
            {
                float ny = ((y + 0.5f) / h) * 2f - 1f;
                for (int x = 0; x < w; x++)
                {
                    float nx = ((x + 0.5f) / w) * 2f - 1f;

                    // Raised medieval sterncastle (left) & forecastle (right) curving down to midships
                    float deckY = -0.32f + 0.16f * nx * nx + (nx < -0.35f ? 0.10f : 0f);
                    float keelY = -0.74f + 0.22f * nx * nx;
                    float halfBeam = 0.84f - Mathf.Max(0f, -0.45f - ny) * 0.72f;
                    bool inHull = ny <= deckY && ny >= keelY && Mathf.Abs(nx) <= halfBeam;

                    // Central wooden mast & upper yardarm
                    bool inMast = Mathf.Abs(nx) <= 0.048f && ny >= -0.36f && ny <= 0.84f;
                    bool inYard = Mathf.Abs(ny - 0.59f) <= 0.036f && Mathf.Abs(nx) <= 0.52f;
                    // Subtle white water foam line right along the keel
                    bool inFoam = ny >= keelY - 0.07f && ny < keelY + 0.02f && Mathf.Abs(nx) <= halfBeam * 0.92f;

                    if (inHull)
                    {
                        bool border = (deckY - ny) < 0.065f || (ny - keelY) < 0.065f || (halfBeam - Mathf.Abs(nx)) < 0.08f;
                        if (border) px[y * w + x] = ink;
                        else
                        {
                            float plank = Mathf.Clamp01((ny - keelY) / Mathf.Max(0.1f, deckY - keelY));
                            px[y * w + x] = Color.Lerp(oakDark, oakLight, plank);
                        }
                    }
                    else if (inFoam)
                    {
                        px[y * w + x] = foam;
                    }
                    else if (inYard || (inMast && (ny < -0.22f || ny > 0.58f)))
                    {
                        px[y * w + x] = ink;
                    }
                    else
                    {
                        px[y * w + x] = Color.clear;
                    }
                }
            }
            tex.SetPixels(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 64f);
        }

        private static Sprite CreateSiegeSwordsSprite()
        {
            const int s = 64;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            var px = new Color[s * s];
            Color ink = new Color(0.14f, 0.07f, 0.05f, 1f);
            Color crimson = new Color(0.76f, 0.16f, 0.14f, 0.96f);
            Color steel = new Color(0.98f, 0.94f, 0.84f, 1f);

            for (int y = 0; y < s; y++)
            {
                float ny = ((y + 0.5f) / s) * 2f - 1f;
                for (int x = 0; x < s; x++)
                {
                    float nx = ((x + 0.5f) / s) * 2f - 1f;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    if (r > 0.92f) { px[y * s + x] = Color.clear; continue; }

                    bool border = r > 0.76f;
                    bool blade1 = Mathf.Abs(nx - ny) < 0.11f && Mathf.Abs(nx + ny) < 1.15f;
                    bool blade2 = Mathf.Abs(nx + ny) < 0.11f && Mathf.Abs(nx - ny) < 1.15f;
                    bool guard1 = Mathf.Abs((nx + ny) + 0.52f) < 0.09f && Mathf.Abs(nx - ny) < 0.36f;
                    bool guard2 = Mathf.Abs((nx - ny) - 0.52f) < 0.09f && Mathf.Abs(nx + ny) < 0.36f;

                    if (border) px[y * s + x] = ink;
                    else if (blade1 || blade2 || guard1 || guard2) px[y * s + x] = steel;
                    else px[y * s + x] = crimson;
                }
            }
            tex.SetPixels(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), s);
        }

        private static Sprite CreateMarketRingSprite()
        {
            const int s = 48;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            var px = new Color[s * s];

            for (int y = 0; y < s; y++)
            {
                float ny = ((y + 0.5f) / s) * 2f - 1f;
                for (int x = 0; x < s; x++)
                {
                    float nx = ((x + 0.5f) / s) * 2f - 1f;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    bool ring = (r >= 0.74f && r <= 0.92f);
                    px[y * s + x] = ring ? Color.white : Color.clear;
                }
            }
            tex.SetPixels(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), s);
        }

        private static Sprite CreateDustPuffSprite()
        {
            const int s = 32;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            var px = new Color[s * s];

            for (int y = 0; y < s; y++)
            {
                float ny = ((y + 0.5f) / s) * 2f - 1f;
                for (int x = 0; x < s; x++)
                {
                    float nx = ((x + 0.5f) / s) * 2f - 1f;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    float a = Mathf.Clamp01(1f - r);
                    a = a * a;
                    px[y * s + x] = new Color(1f, 1f, 1f, a);
                }
            }
            tex.SetPixels(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), s);
        }

        private static Sprite CreateWakeRippleSprite()
        {
            const int s = 48;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            var px = new Color[s * s];

            // Crisp chevron/arc wake pointing along +X heading (trailing backward toward -X)
            for (int y = 0; y < s; y++)
            {
                float ny = ((y + 0.5f) / s) * 2f - 1f;
                for (int x = 0; x < s; x++)
                {
                    float nx = ((x + 0.5f) / s) * 2f - 1f;
                    float r = Mathf.Sqrt((nx + 0.25f) * (nx + 0.25f) + ny * ny);
                    float arc1 = Mathf.Exp(-Mathf.Pow((r - 0.55f) / 0.11f, 2f));
                    float arc2 = Mathf.Exp(-Mathf.Pow((r - 0.82f) / 0.09f, 2f)) * 0.65f;
                    float rearMask = SmoothStep01(0.35f, -0.15f, nx);
                    float a = Mathf.Clamp01((arc1 + arc2) * rearMask);
                    px[y * s + x] = new Color(1f, 1f, 1f, a);
                }
            }
            tex.SetPixels(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), s);
        }

        private static Sprite CreateRibbonCartoucheSprite()
        {
            const int w = 512;
            const int h = 72;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            var px = new Color[w * h];

            // 1:1 isotropic world coordinates: 46.0 x 6.47 world units (ppu = 512 / 46)
            const float worldW = 46f;
            const float worldH = worldW * h / w;
            const float bannerW = 35f;
            const float bannerH = 4.1f;

            for (int y = 0; y < h; y++)
            {
                float dy = ((y + 0.5f) / h - 0.5f) * worldH;
                for (int x = 0; x < w; x++)
                {
                    float dx = ((x + 0.5f) / w - 0.5f) * worldW;
                    float halfW = bannerW * 0.5f;
                    float halfH = bannerH * 0.5f;
                    float normX = dx / (halfW + 4.5f);
                    float bend = 0.62f * (1f - normX * normX);

                    bool hit = false;
                    float r = 0f, g = 0f, b = 0f;
                    float ax = Math.Abs(dx);

                    // Swallowtail ribbon tails behind main banner
                    if (ax > halfW - 1.4f && ax < halfW + 4.4f)
                    {
                        float ty = Math.Abs(dy - bend + 0.95f);
                        float notch = ax > halfW + 2.6f ? (ax - (halfW + 2.6f)) * 0.95f : -1f;
                        if (ty < bannerH * 0.42f && ty >= notch)
                        {
                            hit = true;
                            r = RibbonShade.r;
                            g = RibbonShade.g;
                            b = RibbonShade.b;

                            bool inner = ax > halfW - 1.28f && ax < halfW + 4.26f &&
                                         ty < bannerH * 0.42f - 0.12f &&
                                         (ax <= halfW + 2.6f || ty >= notch + 0.14f);
                            if (!inner)
                            {
                                r = r + (FrameInk.r - r) * 0.92f;
                                g = g + (FrameInk.g - g) * 0.92f;
                                b = b + (FrameInk.b - b) * 0.92f;
                            }
                        }
                    }

                    // Main arched banner panel
                    float sd = Math.Max(ax - halfW, Math.Abs(dy - bend) - halfH);
                    if (sd < 0f)
                    {
                        hit = true;
                        float shade = 0.50f * SmoothStep01(bannerH * 0.24f, halfH, Math.Abs(dy - bend));
                        r = RibbonFill.r + (RibbonShade.r - RibbonFill.r) * shade;
                        g = RibbonFill.g + (RibbonShade.g - RibbonFill.g) * shade;
                        b = RibbonFill.b + (RibbonShade.b - RibbonFill.b) * shade;
                    }

                    float outA = LineCov(Math.Abs(sd + 0.08f), 0.085f);
                    float sd2 = Math.Max(ax - halfW + 0.46f, Math.Abs(dy - bend) - halfH + 0.40f);
                    float inA = 0.65f * LineCov(Math.Abs(sd2), 0.038f);
                    float lineA = Math.Max(outA, inA);
                    if (lineA > 0f)
                    {
                        if (!hit)
                        {
                            r = FrameInk.r;
                            g = FrameInk.g;
                            b = FrameInk.b;
                        }
                        else
                        {
                            r = r + (FrameInk.r - r) * lineA;
                            g = g + (FrameInk.g - g) * lineA;
                            b = b + (FrameInk.b - b) * lineA;
                        }
                        hit = true;
                    }

                    px[y * w + x] = hit ? new Color(r, g, b, 1f) : Color.clear;
                }
            }

            tex.SetPixels(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), w / worldW);
        }

        private static Sprite CreateCompassRoseSprite()
        {
            const int s = 256;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            var px = new Color[s * s];

            const float R = 0.86f;
            var tips = new Vector2[8];
            var lefts = new Vector2[8];
            var rights = new Vector2[8];
            for (int k = 0; k < 8; k++)
            {
                bool cardinal = (k & 1) == 0;
                float ang = Mathf.PI * 0.5f - k * (Mathf.PI * 0.25f);
                float len = R * (cardinal ? 0.98f : 0.62f);
                float ri = R * (cardinal ? 0.17f : 0.12f);
                tips[k] = new Vector2(len * Mathf.Cos(ang), len * Mathf.Sin(ang));
                lefts[k] = new Vector2(ri * Mathf.Cos(ang + Mathf.PI * 0.25f), ri * Mathf.Sin(ang + Mathf.PI * 0.25f));
                rights[k] = new Vector2(ri * Mathf.Cos(ang - Mathf.PI * 0.25f), ri * Mathf.Sin(ang - Mathf.PI * 0.25f));
            }

            Color lightHalf = new Color(0.93f, 0.87f, 0.72f, 1f);

            for (int y = 0; y < s; y++)
            {
                float dy = ((y + 0.5f) / s) * 2f - 1f;
                for (int x = 0; x < s; x++)
                {
                    float dx = ((x + 0.5f) / s) * 2f - 1f;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    if (d > R * 1.14f) { px[y * s + x] = Color.clear; continue; }

                    Color outCol = Color.clear;

                    // Soft translucent parchment medallion inside outer ring for contrast over ocean waves
                    if (d < R * 1.05f)
                    {
                        outCol = new Color(PaperBase.r, PaperBase.g, PaperBase.b, 0.16f);
                    }

                    // Concentric inked compass rings & 32 degree ticks
                    float ringA = 0f;
                    ringA = Math.Max(ringA, 0.86f * LineCov(Math.Abs(d - R * 1.05f), 0.015f));
                    ringA = Math.Max(ringA, 0.74f * LineCov(Math.Abs(d - R * 0.95f), 0.009f));
                    ringA = Math.Max(ringA, 0.62f * LineCov(Math.Abs(d - R * 0.62f), 0.008f));
                    if (d > R * 0.95f && d < R * 1.05f)
                    {
                        double th = Math.Atan2(dy, dx);
                        if (Math.Abs(Math.Sin(th * 16.0)) < 0.12)
                            ringA = Math.Max(ringA, 0.72f);
                    }
                    if (ringA > 0f) outCol = AlphaBlend(outCol, FrameInk, ringA);

                    // Minor intercardinal rays first, then bold cardinal rays (Crimson North pointer!)
                    for (int pass = 0; pass < 2; pass++)
                    {
                        int start = pass == 0 ? 1 : 0;
                        for (int k = start; k < 8; k += 2)
                        {
                            Color darkCol = (k == 0) ? CompassRed : (pass == 0 ? new Color(0.38f, 0.25f, 0.16f, 1f) : FrameInk);
                            Color brightCol = (k == 0) ? Color.Lerp(CompassRed, lightHalf, 0.42f) : lightHalf;

                            if (PointInTri(dx, dy, 0f, 0f, tips[k].x, tips[k].y, rights[k].x, rights[k].y))
                                outCol = AlphaBlend(outCol, brightCol, 0.96f);
                            if (PointInTri(dx, dy, 0f, 0f, lefts[k].x, lefts[k].y, tips[k].x, tips[k].y))
                                outCol = AlphaBlend(outCol, darkCol, 0.95f);
                        }
                    }

                    // Crisp ink edges along all 8 star points + center pivot stud
                    float edgeA = 0f;
                    for (int k = 0; k < 8; k++)
                    {
                        float d1 = DistToSegment(dx, dy, lefts[k].x, lefts[k].y, tips[k].x, tips[k].y);
                        float d2 = DistToSegment(dx, dy, rights[k].x, rights[k].y, tips[k].x, tips[k].y);
                        edgeA = Math.Max(edgeA, LineCov(Math.Min(d1, d2), 0.008f));
                    }
                    if (d < R * 0.09f) edgeA = Math.Max(edgeA, 0.92f);
                    if (edgeA > 0f) outCol = AlphaBlend(outCol, FrameInk, edgeA * 0.92f);

                    px[y * s + x] = outCol;
                }
            }

            tex.SetPixels(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), s);
        }

        private static Color AlphaBlend(Color dst, Color src, float srcA)
        {
            float outA = srcA + dst.a * (1f - srcA);
            if (outA <= 1e-5f) return Color.clear;
            float r = (src.r * srcA + dst.r * dst.a * (1f - srcA)) / outA;
            float g = (src.g * srcA + dst.g * dst.a * (1f - srcA)) / outA;
            float b = (src.b * srcA + dst.b * dst.a * (1f - srcA)) / outA;
            return new Color(r, g, b, outA);
        }

        private static Sprite CreateScaleBarSprite()
        {
            const int w = 320;
            const int h = 16;
            const float worldW = 30f; // Exact 30.0 x 1.50 world units at localScale = 1
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            var px = new Color[w * h];

            for (int y = 0; y < h; y++)
            {
                bool borderY = y < 2 || y >= h - 2;
                for (int x = 0; x < w; x++)
                {
                    bool borderX = x < 3 || x >= w - 3;
                    if (borderX || borderY)
                    {
                        px[y * w + x] = FrameInk;
                        continue;
                    }

                    int seg = (int)((x - 3) / ((w - 6) / 6f));
                    px[y * w + x] = (seg & 1) == 0 ? FrameInk : RibbonFill;
                }
            }

            tex.SetPixels(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), w / worldW);
        }

        private static Texture2D CreateDashedLineTexture()
        {
            const int w = 16;
            const int h = 4;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Repeat
            };
            var px = new Color[w * h];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    bool dash = x < 10;
                    px[y * w + x] = dash ? Color.white : Color.clear;
                }
            }
            tex.SetPixels(px);
            tex.Apply();
            return tex;
        }

        public void Cleanup()
        {
            if (_rootGo != null)
            {
                if (Application.isPlaying) Destroy(_rootGo);
                else DestroyImmediate(_rootGo);
                _rootGo = null;
            }

            DestroyUnityAsset(ref _quadMesh);
            DestroyUnityAsset(ref _surroundMesh);
            DestroyUnityAsset(ref _mapMaterial);
            DestroyUnityAsset(ref _surroundMaterial);
            DestroyUnityAsset(ref _lineMaterial);
            DestroyUnityAsset(ref _dashedLineMaterial);
            DestroyUnityAsset(ref _provinceLutTex);
            DestroyUnityAsset(ref _surroundTex);

            _settlementMarkers.Clear();
            _kingdomLabels.Clear();
            _capitalLabels.Clear();
            _dynamicSettlementLabels.Clear();
            _armyPool.Clear();
            _siegePool.Clear();
            _tradeArcPool.Clear();
            _trailPool.Clear();
            _playerPathSegments.Clear();
            _hoverPathSegments.Clear();
            _lastTrailPosByLord.Clear();
            _renderedBannerPosByLord.Clear();
            _focusLabel = null;
            _isInitialized = false;
        }

        private static void DestroyUnityAsset<T>(ref T asset) where T : UnityEngine.Object
        {
            if (asset == null) return;
            if (Application.isPlaying) Destroy(asset);
            else DestroyImmediate(asset);
            asset = null;
        }

        private void OnDestroy()
        {
            Cleanup();
        }
    }
}
