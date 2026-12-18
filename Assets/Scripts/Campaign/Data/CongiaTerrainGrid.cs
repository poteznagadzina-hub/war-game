using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
#if UNITY_5_3_OR_NEWER
using UnityEngine;
#endif

namespace WarGame.Campaign
{
    public struct WorldPoint2D
    {
        public float x;
        public float y;

        public WorldPoint2D(float x, float y)
        {
            this.x = x;
            this.y = y;
        }
    }

    public sealed class PortSeaLane
    {
        public int portFiefA;
        public int portFiefB;
        public WorldPoint2D[] points;
        public float length;
    }

    public struct TerrainTileSample
    {
        public bool isValid;
        public int gx;
        public int gy;
        public bool isLand;
        public bool isRoad;
        public bool isRiver;
        public bool isLake;
        public bool isCoastalPort;
        public bool isSeaLane;
        public bool isForest;
        public bool isSettlement;
        public byte elevation;
        public int biomeId;
        public int riverDir; // 0=E, 1=NE, 2=N, 3=NW, 4=W, 5=SW, 6=S, 7=SE (Unity Y-up)
        public bool isMajorOrForkRiver;
        public int provinceId;
    }

    /// <summary>
    /// High-resolution 640x322 terrain grid and baked port-to-port sea-lane graph loaded from
    /// Assets/Resources/WorldMap/congia_terrain_grid.bytes.
    /// Provides O(1) terrain/biome/river/elevation sampling, precomputed landmass connectivity,
    /// fast 8-directional 2D Grid A* with cost-preserving string-pulling + Chaikin smoothing,
    /// and multi-hop Ports-Only sea pathfinding. Pure C#, ECall-free for headless tests.
    /// </summary>
    public sealed class CongiaTerrainGrid
    {
        public const string DefaultResourcePath = "WorldMap/congia_terrain_grid";

        public const byte FlagIsLand = 1 << 0;
        public const byte FlagIsRoad = 1 << 1;
        public const byte FlagIsRiver = 1 << 2;
        public const byte FlagIsLake = 1 << 3;
        public const byte FlagIsCoastalPort = 1 << 4;
        public const byte FlagIsSeaLane = 1 << 5;
        public const byte FlagIsForest = 1 << 6;
        public const byte FlagIsSettlement = 1 << 7;

        private const int HeaderSizeBytes = 28;
        private const int BytesPerTile = 5;
        private const int MaxGridAStarExpansions = 45000;
        private const float OctileHeuristicWeight = 0.55f;
        private const float DiagDist = 1.41421356f;

        private static readonly int[] DirDx = { 1, -1, 0, 0, 1, 1, -1, -1 };
        private static readonly int[] DirDy = { 0, 0, 1, -1, 1, -1, 1, -1 };
        private static readonly float[] DirStepLen = { 1f, 1f, 1f, 1f, DiagDist, DiagDist, DiagDist, DiagDist };

        public int Version { get; private set; }
        public int GridWidth { get; private set; }
        public int GridHeight { get; private set; }
        public float WorldWidth { get; private set; }
        public float WorldHeight { get; private set; }
        public float TileWorldWidth => GridWidth > 0 ? WorldWidth / GridWidth : 1f;
        public float TileWorldHeight => GridHeight > 0 ? WorldHeight / GridHeight : 1f;
        public int LandmassCount { get; private set; }
        public IReadOnlyList<PortSeaLane> PortSeaLanes => _portSeaLanes;

        private byte[] _flags;
        private byte[] _elevation;
        private byte[] _biomeAndRiver;
        private ushort[] _provinceId;
        private int[] _landmassId;

        private readonly List<PortSeaLane> _portSeaLanes = new List<PortSeaLane>();
        private readonly Dictionary<int, List<PortEdge>> _portAdjacency = new Dictionary<int, List<PortEdge>>();
        private readonly Dictionary<int, PortNodeInfo> _portNodes = new Dictionary<int, PortNodeInfo>();
        private readonly Dictionary<int, List<int>> _portsByLandmass = new Dictionary<int, List<int>>();

        // Reusable thread-safe A* scratch buffers (O(1) reset via search stamp)
        private readonly object _astarLock = new object();
        private int[] _visitStamp;
        private int[] _closedStamp;
        private float[] _gScore;
        private int[] _parentIdx;
        private int _currentStamp;
        private int[] _heapNodes;
        private float[] _heapF;
        private int _heapSize;

        private struct PortEdge
        {
            public int targetPortFiefId;
            public PortSeaLane lane;
            public bool reversed;
            public float length;
        }

        private struct PortNodeInfo
        {
            public int fiefId;
            public float x;
            public float y;
            public int gx;
            public int gy;
            public int landmassId;
        }

        private CongiaTerrainGrid() { }

        // ----------------------------------------------------------------
        // Binary Loaders
        // ----------------------------------------------------------------

        public static CongiaTerrainGrid LoadFromBytes(byte[] data)
        {
            if (data == null || data.Length < HeaderSizeBytes)
                return null;

            // Validate ASCII magic "CGRD"
            if (data[0] != (byte)'C' || data[1] != (byte)'G' || data[2] != (byte)'R' || data[3] != (byte)'D')
                return null;

            using (var ms = new MemoryStream(data, false))
            using (var br = new BinaryReader(ms))
            {
                br.ReadBytes(4); // magic already verified
                int version = br.ReadInt32();
                int gridW = br.ReadInt32();
                int gridH = br.ReadInt32();
                float worldW = br.ReadSingle();
                float worldH = br.ReadSingle();
                int portLinkCount = br.ReadInt32();

                if (version < 1 || gridW <= 0 || gridH <= 0 || worldW <= 0f || worldH <= 0f || portLinkCount < 0)
                    return null;

                long tileCountLong = (long)gridW * gridH;
                if (tileCountLong > 4_000_000L)
                    return null;

                int tileCount = (int)tileCountLong;
                long minBytesNeeded = HeaderSizeBytes + tileCountLong * BytesPerTile;
                if (data.Length < minBytesNeeded)
                    return null;

                var grid = new CongiaTerrainGrid
                {
                    Version = version,
                    GridWidth = gridW,
                    GridHeight = gridH,
                    WorldWidth = worldW,
                    WorldHeight = worldH,
                    _flags = new byte[tileCount],
                    _elevation = new byte[tileCount],
                    _biomeAndRiver = new byte[tileCount],
                    _provinceId = new ushort[tileCount],
                    _landmassId = new int[tileCount],
                    _visitStamp = new int[tileCount],
                    _closedStamp = new int[tileCount],
                    _gScore = new float[tileCount],
                    _parentIdx = new int[tileCount],
                    _heapNodes = new int[Math.Min(tileCount, 65536)],
                    _heapF = new float[Math.Min(tileCount, 65536)]
                };

                for (int i = 0; i < tileCount; i++)
                {
                    grid._flags[i] = br.ReadByte();
                    grid._elevation[i] = br.ReadByte();
                    grid._biomeAndRiver[i] = br.ReadByte();
                    grid._provinceId[i] = br.ReadUInt16();
                }

                for (int p = 0; p < portLinkCount; p++)
                {
                    if (ms.Position + 12 > ms.Length) break;
                    int portA = br.ReadInt32();
                    int portB = br.ReadInt32();
                    int ptCount = br.ReadInt32();
                    if (ptCount < 2 || ms.Position + (long)ptCount * 8 > ms.Length)
                        break;

                    var pts = new WorldPoint2D[ptCount];
                    float len = 0f;
                    for (int k = 0; k < ptCount; k++)
                    {
                        float px = br.ReadSingle();
                        float py = br.ReadSingle();
                        pts[k] = new WorldPoint2D(px, py);
                        if (k > 0)
                        {
                            float dx = px - pts[k - 1].x;
                            float dy = py - pts[k - 1].y;
                            len += (float)Math.Sqrt(dx * dx + dy * dy);
                        }
                    }

                    var lane = new PortSeaLane
                    {
                        portFiefA = portA,
                        portFiefB = portB,
                        points = pts,
                        length = Math.Max(0.1f, len)
                    };
                    grid._portSeaLanes.Add(lane);
                }

                grid.BuildLandmassComponents();
                grid.BuildPortGraph();
                return grid;
            }
        }

        public static CongiaTerrainGrid LoadFromFile(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
                return null;
            byte[] bytes = File.ReadAllBytes(path);
            return LoadFromBytes(bytes);
        }

        public static CongiaTerrainGrid LoadFromResources(string resourcePath = DefaultResourcePath)
        {
            string res = string.IsNullOrEmpty(resourcePath) ? DefaultResourcePath : resourcePath;
#if HEADLESS_CAMPAIGN_TESTS
            // Bypass TextAsset UTF-8 string decoding in headless shim and read raw .bytes directly
            string norm = res.Replace('/', Path.DirectorySeparatorChar);
            string candidate = Path.Combine(Resources.ResourcesRoot, norm + ".bytes");
            if (File.Exists(candidate))
                return LoadFromFile(candidate);
            string direct = Path.Combine(Resources.ResourcesRoot, norm);
            if (File.Exists(direct))
                return LoadFromFile(direct);
            return null;
#elif UNITY_5_3_OR_NEWER
            try
            {
                return LoadFromUnityResources(res);
            }
            catch
            {
                return null;
            }
#else
            return null;
#endif
        }

#if UNITY_5_3_OR_NEWER && !HEADLESS_CAMPAIGN_TESTS
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static CongiaTerrainGrid LoadFromUnityResources(string resourcePath)
        {
            TextAsset asset = Resources.Load<TextAsset>(resourcePath);
            if (asset == null) return null;
            byte[] raw = asset.bytes;
            if (raw == null || raw.Length == 0) return null;
            return LoadFromBytes(raw);
        }
#endif

        // ----------------------------------------------------------------
        // Spatial Queries & Movement Costs
        // ----------------------------------------------------------------

        public void WorldToGrid(float wx, float wy, out int gx, out int gy)
        {
            float nx = WorldWidth > 0f ? (wx / WorldWidth) : 0f;
            float ny = WorldHeight > 0f ? (wy / WorldHeight) : 0f;
            gx = (int)Math.Floor(nx * GridWidth);
            gy = (int)Math.Floor(ny * GridHeight);
            if (gx < 0) gx = 0;
            else if (gx >= GridWidth) gx = GridWidth - 1;
            if (gy < 0) gy = 0;
            else if (gy >= GridHeight) gy = GridHeight - 1;
        }

        public void GridToWorldCenter(int gx, int gy, out float wx, out float wy)
        {
            wx = (gx + 0.5f) * (WorldWidth / GridWidth);
            wy = (gy + 0.5f) * (WorldHeight / GridHeight);
        }

        public bool IsInBounds(int gx, int gy)
        {
            return gx >= 0 && gx < GridWidth && gy >= 0 && gy < GridHeight;
        }

        public bool IsWalkableLand(int gx, int gy)
        {
            if (!IsInBounds(gx, gy)) return false;
            return (_flags[gy * GridWidth + gx] & FlagIsLand) != 0;
        }

        public bool IsWalkableLandAtWorldPos(float wx, float wy)
        {
            WorldToGrid(wx, wy, out int gx, out int gy);
            return IsWalkableLand(gx, gy);
        }

        public int GetLandmassIdAtTile(int gx, int gy)
        {
            if (!IsInBounds(gx, gy)) return 0;
            return _landmassId[gy * GridWidth + gx];
        }

        public int GetLandmassIdAtWorldPos(float wx, float wy)
        {
            WorldToGrid(wx, wy, out int gx, out int gy);
            return _landmassId[gy * GridWidth + gx];
        }

        public bool AreOnSameLandmass(float x1, float y1, float x2, float y2)
        {
            if (!SnapToNearestWalkableLand(x1, y1, out float sx1, out float sy1)) return false;
            if (!SnapToNearestWalkableLand(x2, y2, out float sx2, out float sy2)) return false;
            int lm1 = GetLandmassIdAtWorldPos(sx1, sy1);
            int lm2 = GetLandmassIdAtWorldPos(sx2, sy2);
            return lm1 > 0 && lm1 == lm2;
        }

        public int GetProvinceIdAtWorldPos(float wx, float wy)
        {
            WorldToGrid(wx, wy, out int gx, out int gy);
            return _provinceId[gy * GridWidth + gx];
        }

        public bool TryGetPortPosition(int portFiefId, out float x, out float y)
        {
            if (_portNodes.TryGetValue(portFiefId, out PortNodeInfo info))
            {
                x = info.x;
                y = info.y;
                return true;
            }
            x = 0f;
            y = 0f;
            return false;
        }

        public TerrainTileSample SampleTile(int gx, int gy)
        {
            if (!IsInBounds(gx, gy))
                return default;

            int idx = gy * GridWidth + gx;
            byte fl = _flags[idx];
            byte br = _biomeAndRiver[idx];

            return new TerrainTileSample
            {
                isValid = true,
                gx = gx,
                gy = gy,
                isLand = (fl & FlagIsLand) != 0,
                isRoad = (fl & FlagIsRoad) != 0,
                isRiver = (fl & FlagIsRiver) != 0,
                isLake = (fl & FlagIsLake) != 0,
                isCoastalPort = (fl & FlagIsCoastalPort) != 0,
                isSeaLane = (fl & FlagIsSeaLane) != 0,
                isForest = (fl & FlagIsForest) != 0,
                isSettlement = (fl & FlagIsSettlement) != 0,
                elevation = _elevation[idx],
                biomeId = br & 0x0F,
                riverDir = (br >> 4) & 0x07,
                isMajorOrForkRiver = ((br >> 4) & 0x08) != 0,
                provinceId = _provinceId[idx]
            };
        }

        public TerrainTileSample SampleAtWorldPos(float wx, float wy)
        {
            if (wx < 0f || wx > WorldWidth || wy < 0f || wy > WorldHeight)
            {
                // Clamp gracefully while still returning valid nearest edge tile if within small epsilon
                if (wx < -0.5f || wx > WorldWidth + 0.5f || wy < -0.5f || wy > WorldHeight + 0.5f)
                    return default;
            }

            WorldToGrid(wx, wy, out int gx, out int gy);
            return SampleTile(gx, gy);
        }

        public bool SnapToNearestWalkableLand(float wx, float wy, out float outX, out float outY, int maxRadiusTiles = 16)
        {
            float clampedX = ClampFloat(wx, 0.01f, WorldWidth - 0.01f);
            float clampedY = ClampFloat(wy, 0.01f, WorldHeight - 0.01f);
            WorldToGrid(clampedX, clampedY, out int startGx, out int startGy);

            if (IsWalkableLand(startGx, startGy))
            {
                outX = clampedX;
                outY = clampedY;
                return true;
            }

            int bestGx = -1;
            int bestGy = -1;
            int bestDistSq = int.MaxValue;

            for (int r = 1; r <= maxRadiusTiles; r++)
            {
                int minX = Math.Max(0, startGx - r);
                int maxX = Math.Min(GridWidth - 1, startGx + r);
                int minY = Math.Max(0, startGy - r);
                int maxY = Math.Min(GridHeight - 1, startGy + r);

                // Top & bottom edges of square ring
                for (int x = minX; x <= maxX; x++)
                {
                    if (IsWalkableLand(x, minY))
                    {
                        int d2 = (x - startGx) * (x - startGx) + (minY - startGy) * (minY - startGy);
                        if (d2 < bestDistSq) { bestDistSq = d2; bestGx = x; bestGy = minY; }
                    }
                    if (IsWalkableLand(x, maxY))
                    {
                        int d2 = (x - startGx) * (x - startGx) + (maxY - startGy) * (maxY - startGy);
                        if (d2 < bestDistSq) { bestDistSq = d2; bestGx = x; bestGy = maxY; }
                    }
                }

                // Left & right edges of square ring
                for (int y = minY + 1; y <= maxY - 1; y++)
                {
                    if (IsWalkableLand(minX, y))
                    {
                        int d2 = (minX - startGx) * (minX - startGx) + (y - startGy) * (y - startGy);
                        if (d2 < bestDistSq) { bestDistSq = d2; bestGx = minX; bestGy = y; }
                    }
                    if (IsWalkableLand(maxX, y))
                    {
                        int d2 = (maxX - startGx) * (maxX - startGx) + (y - startGy) * (y - startGy);
                        if (d2 < bestDistSq) { bestDistSq = d2; bestGx = maxX; bestGy = y; }
                    }
                }

                if (bestGx >= 0)
                {
                    GridToWorldCenter(bestGx, bestGy, out outX, out outY);
                    return true;
                }
            }

            outX = clampedX;
            outY = clampedY;
            return false;
        }

        public float GetTileMoveCost(int gx, int gy, bool hasPavedRoads = false)
        {
            if (!IsInBounds(gx, gy))
                return float.PositiveInfinity;

            int idx = gy * GridWidth + gx;
            byte fl = _flags[idx];
            if ((fl & FlagIsLand) == 0)
                return float.PositiveInfinity;

            // Roads (and bridges where roads cross rivers) provide fast highway travel
            if ((fl & FlagIsRoad) != 0)
            {
                return hasPavedRoads ? 0.50f : 0.58f;
            }

            int biomeId = _biomeAndRiver[idx] & 0x0F;
            float cost;
            switch (biomeId)
            {
                case 3: // Savanna
                case 4: // Grassland
                    cost = 1.00f;
                    break;
                case 1: // Hot Desert
                case 2: // Cold Desert
                    cost = 1.15f;
                    break;
                case 5: // Tropical Seasonal Forest
                case 6: // Temperate Deciduous Forest
                case 7: // Tropical Rainforest
                case 8: // Temperate Rainforest
                    cost = 1.22f;
                    break;
                case 9: // Taiga
                    cost = 1.28f;
                    break;
                case 12: // Wetland
                    cost = 1.45f;
                    break;
                case 10: // Tundra
                    cost = 1.55f;
                    break;
                case 11: // Glacier
                    cost = 1.85f;
                    break;
                default:
                    cost = (fl & FlagIsForest) != 0 ? 1.22f : 1.00f;
                    break;
            }

            if ((fl & FlagIsForest) != 0 && cost < 1.22f)
                cost = 1.22f;

            byte elev = _elevation[idx];
            if (elev > 45)
            {
                float hillFactor = ClampFloat((elev - 45f) / 55f, 0f, 1f);
                cost = Math.Max(cost, 1.05f) + hillFactor * 0.65f;
                if (cost > 1.75f && biomeId != 11)
                    cost = 1.75f;
            }

            if ((fl & FlagIsRiver) != 0 && cost < 1.35f)
                cost = 1.35f;

            if (hasPavedRoads)
                cost = Math.Max(0.55f, cost * 0.88f);

            return cost;
        }

        public float GetLiveSpeedMultiplierAt(float wx, float wy, bool hasPavedRoads = false)
        {
            WorldToGrid(wx, wy, out int gx, out int gy);
            float cost = GetTileMoveCost(gx, gy, hasPavedRoads);
            if (float.IsInfinity(cost))
                return 0.90f; // Open-water sea voyage cruising speed

            // Road(0.58) -> ~1.55x, Plains(1.0) -> 1.00x, Forest(1.22) -> ~0.84x, Mountains(1.75) -> ~0.61x
            float mult = 1.0f / (0.15f + 0.85f * cost);
            return ClampFloat(mult, 0.52f, 1.75f);
        }

        public bool IsLineWalkableLand(float x1, float y1, float x2, float y2)
        {
            float dx = x2 - x1;
            float dy = y2 - y1;
            float dist = (float)Math.Sqrt(dx * dx + dy * dy);
            float stepSize = Math.Min(TileWorldWidth, TileWorldHeight) * 0.45f;
            int steps = Math.Max(2, (int)Math.Ceiling(dist / Math.Max(0.05f, stepSize)));

            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps;
                WorldToGrid(x1 + dx * t, y1 + dy * t, out int gx, out int gy);
                if (!IsWalkableLand(gx, gy))
                    return false;
            }
            return true;
        }

        // ----------------------------------------------------------------
        // Smooth Free-Roaming Land + Ports-Only Sea Pathfinding
        // ----------------------------------------------------------------

        public bool TryFindSmoothPath(
            CampaignState state,
            CongiaWorldBlueprint world,
            float startX,
            float startY,
            float goalX,
            float goalY,
            int movingKingdomId,
            List<ArmyWaypoint> outPath)
        {
            if (outPath == null) return false;
            outPath.Clear();

            if (!SnapToNearestWalkableLand(startX, startY, out float sx, out float sy, 24))
                return FallbackFiefGraphPath(world, startX, startY, goalX, goalY, outPath);
            if (!SnapToNearestWalkableLand(goalX, goalY, out float gxPos, out float gyPos, 24))
                return FallbackFiefGraphPath(world, sx, sy, goalX, goalY, outPath);

            WorldToGrid(sx, sy, out int startGx, out int startGy);
            WorldToGrid(gxPos, gyPos, out int goalGx, out int goalGy);

            float directDx = gxPos - sx;
            float directDy = gyPos - sy;
            float directDist = (float)Math.Sqrt(directDx * directDx + directDy * directDy);

            int startLandmass = _landmassId[startGy * GridWidth + startGx];
            int goalLandmass = _landmassId[goalGy * GridWidth + goalGx];

            // Trivial short walk
            if (directDist < 0.25f && startLandmass == goalLandmass)
            {
                outPath.Add(new ArmyWaypoint { x = gxPos, y = gyPos, isSea = false, portFiefId = -1 });
                return true;
            }

            bool[] pavedProvinces = BuildPavedRoadsMask(state);

            // Case 1: Same landmass -> run 8-dir 2D Grid A* + string-pull + Chaikin smooth
            List<ArmyWaypoint> overlandPath = null;
            float overlandCost = float.PositiveInfinity;

            if (startLandmass > 0 && startLandmass == goalLandmass)
            {
                overlandPath = new List<ArmyWaypoint>(32);
                if (TryFindSmoothLandPath(sx, sy, gxPos, gyPos, startGx, startGy, goalGx, goalGy, pavedProvinces, overlandPath, out overlandCost))
                {
                    // Always evaluate middle-sea / bay port crossings whenever goal isn't right next door
                    bool considerSeaShortcut = directDist > 8f && _portSeaLanes.Count > 0;
                    if (!considerSeaShortcut)
                    {
                        outPath.AddRange(overlandPath);
                        return true;
                    }
                }
                else
                {
                    overlandPath = null;
                    overlandCost = float.PositiveInfinity;
                }
            }

            // Case 2: Cross-landmass (REQUIRED Ports-Only sea route) OR middle-sea / bay shortcut comparison
            var seaCombinedPath = new List<ArmyWaypoint>(48);
            bool seaFound = TryFindPortSeaCombinedPath(
                sx, sy, startGx, startGy, startLandmass,
                gxPos, gyPos, goalGx, goalGy, goalLandmass,
                pavedProvinces,
                seaCombinedPath,
                out float seaCombinedCost);

            bool seaPreferred = seaFound && (overlandPath == null || seaCombinedCost < overlandCost * 0.92f);
            if (seaPreferred)
            {
                outPath.AddRange(seaCombinedPath);
                return true;
            }

            if (overlandPath != null && overlandPath.Count > 0)
            {
                outPath.AddRange(overlandPath);
                return true;
            }

            // Case 3: Never-stuck fallback via CongiaWorldBlueprint fief neighbor graph
            return FallbackFiefGraphPath(world, sx, sy, gxPos, gyPos, outPath);
        }

        // ----------------------------------------------------------------
        // Internal 2D Grid A* + Cost-Preserving String-Pull + Chaikin Smooth
        // ----------------------------------------------------------------

        private bool TryFindSmoothLandPath(
            float startX, float startY,
            float goalX, float goalY,
            int startGx, int startGy,
            int goalGx, int goalGy,
            bool[] pavedProvinces,
            List<ArmyWaypoint> outWaypoints,
            out float totalWorldCost)
        {
            outWaypoints.Clear();
            totalWorldCost = float.PositiveInfinity;

            List<int> tilePath = RunGridAStar(startGx, startGy, goalGx, goalGy, pavedProvinces, out float tileUnitsCost);
            if (tilePath == null || tilePath.Count == 0)
                return false;

            float avgTileWorld = 0.5f * (TileWorldWidth + TileWorldHeight);
            totalWorldCost = tileUnitsCost * avgTileWorld;

            // Convert tile sequence to world coordinates (pin exact start & goal)
            int n = tilePath.Count;
            var rawPts = new List<WorldPoint2D>(n);
            var cumCost = new List<float>(n);

            for (int i = 0; i < n; i++)
            {
                int idx = tilePath[i];
                int tx = idx % GridWidth;
                int ty = idx / GridWidth;

                float wx, wy;
                if (i == 0) { wx = startX; wy = startY; }
                else if (i == n - 1) { wx = goalX; wy = goalY; }
                else GridToWorldCenter(tx, ty, out wx, out wy);

                rawPts.Add(new WorldPoint2D(wx, wy));

                if (i == 0)
                {
                    cumCost.Add(0f);
                }
                else
                {
                    float segDx = wx - rawPts[i - 1].x;
                    float segDy = wy - rawPts[i - 1].y;
                    float segLen = (float)Math.Sqrt(segDx * segDx + segDy * segDy);
                    bool paved = IsProvincePaved(pavedProvinces, _provinceId[idx]);
                    float c = GetTileMoveCost(tx, ty, paved);
                    cumCost.Add(cumCost[i - 1] + segLen * (float.IsInfinity(c) ? 1.5f : c));
                }
            }

            // 1. Cost-preserving string-pull (removes grid stair-stepping WITHOUT pulling off roads onto mountains!)
            List<WorldPoint2D> pulled = StringPullCostPreserving(rawPts, cumCost, pavedProvinces);

            // 2. Single gentle Chaikin corner-smoothing pass (preserving walkable land)
            List<WorldPoint2D> smoothed = ChaikinSmoothOnLand(pulled);

            // Emit waypoints (excluding start point if redundant; always ending at exact goal)
            for (int i = 1; i < smoothed.Count; i++)
            {
                WorldPoint2D pt = smoothed[i];
                if (outWaypoints.Count > 0)
                {
                    ArmyWaypoint prev = outWaypoints[outWaypoints.Count - 1];
                    float dx = pt.x - prev.x;
                    float dy = pt.y - prev.y;
                    if (dx * dx + dy * dy < 0.015f && i < smoothed.Count - 1)
                        continue;
                }
                outWaypoints.Add(new ArmyWaypoint { x = pt.x, y = pt.y, isSea = false, portFiefId = -1 });
            }

            if (outWaypoints.Count == 0)
            {
                outWaypoints.Add(new ArmyWaypoint { x = goalX, y = goalY, isSea = false, portFiefId = -1 });
            }

            return true;
        }

        private List<int> RunGridAStar(
            int startGx, int startGy,
            int goalGx, int goalGy,
            bool[] pavedProvinces,
            out float finalGScore)
        {
            finalGScore = float.PositiveInfinity;
            int startIdx = startGy * GridWidth + startGx;
            int goalIdx = goalGy * GridWidth + goalGx;

            if (startIdx == goalIdx)
            {
                finalGScore = 0f;
                return new List<int> { startIdx };
            }

            lock (_astarLock)
            {
                _currentStamp++;
                if (_currentStamp <= 0)
                {
                    Array.Clear(_visitStamp, 0, _visitStamp.Length);
                    Array.Clear(_closedStamp, 0, _closedStamp.Length);
                    _currentStamp = 1;
                }

                int stamp = _currentStamp;
                _heapSize = 0;

                _visitStamp[startIdx] = stamp;
                _gScore[startIdx] = 0f;
                _parentIdx[startIdx] = -1;
                HeapPush(startIdx, OctileHeuristic(startGx, startGy, goalGx, goalGy));

                int expansions = 0;
                bool found = false;

                while (_heapSize > 0 && expansions < MaxGridAStarExpansions)
                {
                    int curIdx = HeapPop();
                    if (_closedStamp[curIdx] == stamp) continue;
                    _closedStamp[curIdx] = stamp;

                    if (curIdx == goalIdx)
                    {
                        found = true;
                        finalGScore = _gScore[curIdx];
                        break;
                    }

                    expansions++;
                    int cx = curIdx % GridWidth;
                    int cy = curIdx / GridWidth;
                    float curG = _gScore[curIdx];

                    for (int d = 0; d < 8; d++)
                    {
                        int nx = cx + DirDx[d];
                        int ny = cy + DirDy[d];
                        if (nx < 0 || nx >= GridWidth || ny < 0 || ny >= GridHeight)
                            continue;

                        int nIdx = ny * GridWidth + nx;
                        if (_closedStamp[nIdx] == stamp)
                            continue;

                        if ((_flags[nIdx] & FlagIsLand) == 0)
                            continue;

                        // Prevent diagonal corner cutting across narrow straits/lakes
                        if (d >= 4)
                        {
                            if ((_flags[cy * GridWidth + nx] & FlagIsLand) == 0 ||
                                (_flags[ny * GridWidth + cx] & FlagIsLand) == 0)
                                continue;
                        }

                        bool paved = IsProvincePaved(pavedProvinces, _provinceId[nIdx]);
                        float tileCost = GetTileMoveCost(nx, ny, paved);
                        float tentG = curG + DirStepLen[d] * tileCost;

                        if (_visitStamp[nIdx] != stamp || tentG < _gScore[nIdx])
                        {
                            _visitStamp[nIdx] = stamp;
                            _gScore[nIdx] = tentG;
                            _parentIdx[nIdx] = curIdx;
                            float f = tentG + OctileHeuristic(nx, ny, goalGx, goalGy);
                            HeapPush(nIdx, f);
                        }
                    }
                }

                if (!found)
                    return null;

                var path = new List<int>(128);
                int trace = goalIdx;
                while (trace >= 0)
                {
                    path.Add(trace);
                    if (trace == startIdx) break;
                    trace = _parentIdx[trace];
                }
                path.Reverse();
                return path;
            }
        }

        private List<WorldPoint2D> StringPullCostPreserving(
            List<WorldPoint2D> pts,
            List<float> cumCost,
            bool[] pavedProvinces)
        {
            int n = pts.Count;
            if (n <= 2) return pts;

            var result = new List<WorldPoint2D>(Math.Min(n, 64)) { pts[0] };
            int anchor = 0;

            while (anchor < n - 1)
            {
                // Binary search farthest reachable index with cost-preserving walkable line-of-sight
                int low = anchor + 1;
                int high = Math.Min(n - 1, anchor + 96);
                int best = anchor + 1;

                // First check if high itself works; if so, expand window if remaining path is straight
                while (high < n - 1 && IsSegmentWalkableAndCostPreserving(pts[anchor], pts[high], cumCost[high] - cumCost[anchor], pavedProvinces))
                {
                    best = high;
                    low = high + 1;
                    high = Math.Min(n - 1, high + 96);
                }

                while (low <= high)
                {
                    int mid = (low + high) >> 1;
                    float pathSegCost = cumCost[mid] - cumCost[anchor];
                    if (IsSegmentWalkableAndCostPreserving(pts[anchor], pts[mid], pathSegCost, pavedProvinces))
                    {
                        best = mid;
                        low = mid + 1;
                    }
                    else
                    {
                        high = mid - 1;
                    }
                }

                result.Add(pts[best]);
                anchor = best;
            }

            return result;
        }

        private bool IsSegmentWalkableAndCostPreserving(
            WorldPoint2D a,
            WorldPoint2D b,
            float referencePathCost,
            bool[] pavedProvinces)
        {
            float dx = b.x - a.x;
            float dy = b.y - a.y;
            float dist = (float)Math.Sqrt(dx * dx + dy * dy);
            if (dist < 0.05f) return true;

            float stepSize = Math.Min(TileWorldWidth, TileWorldHeight) * 0.45f;
            int steps = Math.Max(2, (int)Math.Ceiling(dist / Math.Max(0.05f, stepSize)));
            float segStepLen = dist / steps;
            float straightCost = 0f;
            float maxAllowedCost = referencePathCost * 1.05f + 0.15f;

            for (int i = 1; i <= steps; i++)
            {
                float t = i / (float)steps;
                WorldToGrid(a.x + dx * t, a.y + dy * t, out int gx, out int gy);
                if (!IsWalkableLand(gx, gy))
                    return false;

                int idx = gy * GridWidth + gx;
                bool paved = IsProvincePaved(pavedProvinces, _provinceId[idx]);
                straightCost += segStepLen * GetTileMoveCost(gx, gy, paved);
                if (straightCost > maxAllowedCost)
                    return false;
            }

            return true;
        }

        private List<WorldPoint2D> ChaikinSmoothOnLand(List<WorldPoint2D> pts)
        {
            int n = pts.Count;
            if (n <= 2) return pts;

            var smoothed = new List<WorldPoint2D>(n * 2) { pts[0] };

            for (int i = 0; i < n - 1; i++)
            {
                WorldPoint2D p0 = pts[i];
                WorldPoint2D p1 = pts[i + 1];

                // Keep very short segments intact to avoid unnecessary clustering
                float dx = p1.x - p0.x;
                float dy = p1.y - p0.y;
                if (dx * dx + dy * dy < 0.64f)
                {
                    if (i > 0) smoothed.Add(p0);
                    continue;
                }

                var q = new WorldPoint2D(0.75f * p0.x + 0.25f * p1.x, 0.75f * p0.y + 0.25f * p1.y);
                var r = new WorldPoint2D(0.25f * p0.x + 0.75f * p1.x, 0.25f * p0.y + 0.75f * p1.y);

                WorldPoint2D prev = smoothed[smoothed.Count - 1];
                bool qOk = IsWalkableLandAtWorldPos(q.x, q.y) && IsLineWalkableLand(prev.x, prev.y, q.x, q.y);
                bool rOk = qOk && IsWalkableLandAtWorldPos(r.x, r.y) && IsLineWalkableLand(q.x, q.y, r.x, r.y);

                if (qOk && rOk)
                {
                    if (i > 0) smoothed.Add(q);
                    if (i < n - 2) smoothed.Add(r);
                }
                else
                {
                    if (i > 0) smoothed.Add(p0);
                }
            }

            smoothed.Add(pts[n - 1]);
            return smoothed;
        }

        // ----------------------------------------------------------------
        // Ports-Only Multi-Hop Sea Route Stitching
        // ----------------------------------------------------------------

        private bool TryFindPortSeaCombinedPath(
            float startX, float startY, int startGx, int startGy, int startLandmass,
            float goalX, float goalY, int goalGx, int goalGy, int goalLandmass,
            bool[] pavedProvinces,
            List<ArmyWaypoint> outWaypoints,
            out float totalCost)
        {
            outWaypoints.Clear();
            totalCost = float.PositiveInfinity;

            if (_portNodes.Count == 0 || _portSeaLanes.Count == 0)
                return false;

            List<int> startPorts = FindNearestPortsOnLandmass(startLandmass, startX, startY, 6);
            List<int> goalPorts = FindNearestPortsOnLandmass(goalLandmass, goalX, goalY, 6);
            if (startPorts.Count == 0 || goalPorts.Count == 0)
                return false;

            var goalPortSet = new HashSet<int>(goalPorts);

            // Multi-source Dijkstra over Port Graph (baked Sea-Lanes + same-landmass port transfers)
            var dist = new Dictionary<int, float>(_portNodes.Count);
            var prevPort = new Dictionary<int, int>(_portNodes.Count);
            var prevEdgeIsSea = new Dictionary<int, bool>(_portNodes.Count);
            var prevEdgeLane = new Dictionary<int, PortEdge>(_portNodes.Count);
            var visited = new HashSet<int>();

            for (int i = 0; i < startPorts.Count; i++)
            {
                int pid = startPorts[i];
                PortNodeInfo pInfo = _portNodes[pid];
                float dToPort = Distance2D(startX, startY, pInfo.x, pInfo.y);
                dist[pid] = dToPort * 1.05f;
                prevPort[pid] = -1;
            }

            int bestEndPort = -1;
            float bestTotalEst = float.PositiveInfinity;

            while (true)
            {
                int cur = -1;
                float curBest = float.PositiveInfinity;
                foreach (var kv in dist)
                {
                    if (visited.Contains(kv.Key)) continue;
                    if (kv.Value < curBest)
                    {
                        curBest = kv.Value;
                        cur = kv.Key;
                    }
                }

                if (cur < 0 || curBest >= bestTotalEst)
                    break;

                visited.Add(cur);
                PortNodeInfo curInfo = _portNodes[cur];

                if (goalPortSet.Contains(cur))
                {
                    float endLeg = Distance2D(curInfo.x, curInfo.y, goalX, goalY) * 1.05f;
                    float totalEst = curBest + endLeg;
                    if (totalEst < bestTotalEst)
                    {
                        bestTotalEst = totalEst;
                        bestEndPort = cur;
                    }
                }

                // 1. Traverse baked PortSeaLane edges (water hops)
                if (_portAdjacency.TryGetValue(cur, out List<PortEdge> seaEdges))
                {
                    for (int e = 0; e < seaEdges.Count; e++)
                    {
                        PortEdge edge = seaEdges[e];
                        int nxt = edge.targetPortFiefId;
                        if (visited.Contains(nxt)) continue;

                        // Small embarkation overhead (1.5 world units) + 1.05x sea polyline length so middle-sea ferries shine
                        float cand = curBest + 1.5f + edge.length * 1.05f;
                        if (!dist.TryGetValue(nxt, out float oldD) || cand < oldD)
                        {
                            dist[nxt] = cand;
                            prevPort[nxt] = cur;
                            prevEdgeIsSea[nxt] = true;
                            prevEdgeLane[nxt] = edge;
                        }
                    }
                }

                // 2. Same-landmass overland port transfers (enables Island A -> Mainland Port 1 -> Mainland Port 2 -> Island B)
                if (_portsByLandmass.TryGetValue(curInfo.landmassId, out List<int> sameLandPorts))
                {
                    for (int p = 0; p < sameLandPorts.Count; p++)
                    {
                        int nxt = sameLandPorts[p];
                        if (nxt == cur || visited.Contains(nxt)) continue;

                        PortNodeInfo nxtInfo = _portNodes[nxt];
                        float landDist = Distance2D(curInfo.x, curInfo.y, nxtInfo.x, nxtInfo.y);
                        float cand = curBest + landDist * 1.15f;
                        if (!dist.TryGetValue(nxt, out float oldD) || cand < oldD)
                        {
                            dist[nxt] = cand;
                            prevPort[nxt] = cur;
                            prevEdgeIsSea[nxt] = false;
                        }
                    }
                }
            }

            if (bestEndPort < 0)
                return false;

            // Reconstruct port hop chain
            var portChain = new List<int>();
            int cursor = bestEndPort;
            while (cursor >= 0)
            {
                portChain.Add(cursor);
                if (!prevPort.TryGetValue(cursor, out int pId) || pId < 0) break;
                cursor = pId;
            }
            portChain.Reverse();

            // Verify at least one sea leg exists (don't waste a port detour if pure land)
            bool hasSeaHop = false;
            for (int i = 1; i < portChain.Count; i++)
            {
                if (prevEdgeIsSea.TryGetValue(portChain[i], out bool isSea) && isSea)
                {
                    hasSeaHop = true;
                    break;
                }
            }
            if (!hasSeaHop)
                return false;

            // Stitch exact path: [Land A* to Port 0] -> [Sea Polyline / Land transfer hops] -> [Land A* from Port M to Goal]
            float accumCost = 0f;
            PortNodeInfo firstPort = _portNodes[portChain[0]];
            var firstLeg = new List<ArmyWaypoint>(24);
            if (TryFindSmoothLandPath(startX, startY, firstPort.x, firstPort.y, startGx, startGy, firstPort.gx, firstPort.gy, pavedProvinces, firstLeg, out float firstCost))
            {
                outWaypoints.AddRange(firstLeg);
                accumCost += firstCost;
            }
            else
            {
                outWaypoints.Add(new ArmyWaypoint { x = firstPort.x, y = firstPort.y, isSea = false, portFiefId = firstPort.fiefId });
                accumCost += Distance2D(startX, startY, firstPort.x, firstPort.y) * 1.25f;
            }

            for (int i = 1; i < portChain.Count; i++)
            {
                int fromPid = portChain[i - 1];
                int toPid = portChain[i];
                PortNodeInfo fromInfo = _portNodes[fromPid];
                PortNodeInfo toInfo = _portNodes[toPid];

                if (prevEdgeIsSea.TryGetValue(toPid, out bool isSea) && isSea && prevEdgeLane.TryGetValue(toPid, out PortEdge edge))
                {
                    WorldPoint2D[] pts = edge.lane.points;
                    int ptCount = pts.Length;
                    // Append curved water polyline in forward or reverse order (every sea-lane waypoint marked isSea=true)
                    for (int k = 1; k < ptCount; k++)
                    {
                        int srcIdx = edge.reversed ? (ptCount - 1 - k) : k;
                        outWaypoints.Add(new ArmyWaypoint
                        {
                            x = pts[srcIdx].x,
                            y = pts[srcIdx].y,
                            isSea = true,
                            portFiefId = toPid
                        });
                    }
                    accumCost += 1.5f + edge.length * 1.05f;
                }
                else
                {
                    var midLeg = new List<ArmyWaypoint>(24);
                    if (TryFindSmoothLandPath(fromInfo.x, fromInfo.y, toInfo.x, toInfo.y, fromInfo.gx, fromInfo.gy, toInfo.gx, toInfo.gy, pavedProvinces, midLeg, out float midCost))
                    {
                        outWaypoints.AddRange(midLeg);
                        accumCost += midCost;
                    }
                    else
                    {
                        outWaypoints.Add(new ArmyWaypoint { x = toInfo.x, y = toInfo.y, isSea = false, portFiefId = toPid });
                        accumCost += Distance2D(fromInfo.x, fromInfo.y, toInfo.x, toInfo.y) * 1.25f;
                    }
                }
            }

            PortNodeInfo lastPort = _portNodes[portChain[portChain.Count - 1]];
            var finalLeg = new List<ArmyWaypoint>(24);
            if (TryFindSmoothLandPath(lastPort.x, lastPort.y, goalX, goalY, lastPort.gx, lastPort.gy, goalGx, goalGy, pavedProvinces, finalLeg, out float lastCost))
            {
                outWaypoints.AddRange(finalLeg);
                accumCost += lastCost;
            }
            else
            {
                outWaypoints.Add(new ArmyWaypoint { x = goalX, y = goalY, isSea = false, portFiefId = -1 });
                accumCost += Distance2D(lastPort.x, lastPort.y, goalX, goalY) * 1.25f;
            }

            totalCost = accumCost;
            return outWaypoints.Count > 0;
        }

        private List<int> FindNearestPortsOnLandmass(int landmassId, float x, float y, int maxCount)
        {
            var result = new List<int>(maxCount);
            if (landmassId <= 0 || !_portsByLandmass.TryGetValue(landmassId, out List<int> ports) || ports.Count == 0)
                return result;

            var scored = new List<(int pid, float distSq)>(ports.Count);
            for (int i = 0; i < ports.Count; i++)
            {
                int pid = ports[i];
                PortNodeInfo info = _portNodes[pid];
                float dx = info.x - x;
                float dy = info.y - y;
                scored.Add((pid, dx * dx + dy * dy));
            }
            scored.Sort((a, b) => a.distSq.CompareTo(b.distSq));

            int take = Math.Min(maxCount, scored.Count);
            for (int i = 0; i < take; i++)
                result.Add(scored[i].pid);
            return result;
        }

        // ----------------------------------------------------------------
        // Fallback Fief-Graph Path (Never-Stuck Safety Net)
        // ----------------------------------------------------------------

        private bool FallbackFiefGraphPath(
            CongiaWorldBlueprint world,
            float startX, float startY,
            float goalX, float goalY,
            List<ArmyWaypoint> outPath)
        {
            outPath.Clear();
            if (world == null || world.fiefs == null || world.fiefs.Count == 0)
            {
                outPath.Add(new ArmyWaypoint { x = goalX, y = goalY, isSea = false, portFiefId = -1 });
                return true;
            }

            int startFief = FindNearestFiefId(world, startX, startY);
            int goalFief = FindNearestFiefId(world, goalX, goalY);
            if (startFief <= 0 || goalFief <= 0 || startFief == goalFief)
            {
                outPath.Add(new ArmyWaypoint { x = goalX, y = goalY, isSea = false, portFiefId = -1 });
                return true;
            }

            // BFS over landNeighbors U seaNeighbors
            var q = new Queue<int>();
            var cameFrom = new Dictionary<int, int> { [startFief] = -1 };
            q.Enqueue(startFief);

            bool found = false;
            while (q.Count > 0)
            {
                int cur = q.Dequeue();
                if (cur == goalFief) { found = true; break; }

                List<int> neighbors = world.GetAllNeighbors(cur);
                for (int i = 0; i < neighbors.Count; i++)
                {
                    int nb = neighbors[i];
                    if (!cameFrom.ContainsKey(nb))
                    {
                        cameFrom[nb] = cur;
                        q.Enqueue(nb);
                    }
                }
            }

            if (!found)
            {
                outPath.Add(new ArmyWaypoint { x = goalX, y = goalY, isSea = false, portFiefId = -1 });
                return true;
            }

            var fiefChain = new List<int>();
            int fCur = goalFief;
            while (fCur > 0)
            {
                fiefChain.Add(fCur);
                if (!cameFrom.TryGetValue(fCur, out int prev) || prev < 0) break;
                fCur = prev;
            }
            fiefChain.Reverse();

            for (int i = 1; i < fiefChain.Count; i++)
            {
                int prevF = fiefChain[i - 1];
                int curF = fiefChain[i];
                CongiaFiefDef prevDef = world.GetFief(prevF);
                CongiaFiefDef curDef = world.GetFief(curF);
                if (curDef == null) continue;

                bool seaEdge = prevDef != null && !prevDef.IsLandNeighbor(curF) && !prevDef.IsRoadNeighbor(curF) && prevDef.IsSeaNeighbor(curF);
                outPath.Add(new ArmyWaypoint
                {
                    x = curDef.worldX,
                    y = curDef.worldY,
                    isSea = seaEdge,
                    portFiefId = seaEdge ? curF : -1
                });
            }

            // Final exact goal coordinate
            outPath.Add(new ArmyWaypoint { x = goalX, y = goalY, isSea = false, portFiefId = -1 });
            return true;
        }

        private int FindNearestFiefId(CongiaWorldBlueprint world, float wx, float wy)
        {
            int pid = GetProvinceIdAtWorldPos(wx, wy);
            if (pid > 0 && world.GetFief(pid) != null)
                return pid;

            int bestId = -1;
            float bestDistSq = float.MaxValue;
            for (int i = 0; i < world.fiefs.Count; i++)
            {
                CongiaFiefDef f = world.fiefs[i];
                if (f == null) continue;
                float dx = f.worldX - wx;
                float dy = f.worldY - wy;
                float d2 = dx * dx + dy * dy;
                if (d2 < bestDistSq)
                {
                    bestDistSq = d2;
                    bestId = f.id;
                }
            }
            return bestId;
        }

        // ----------------------------------------------------------------
        // Precomputation: Landmass Connected Components & Port Graph
        // ----------------------------------------------------------------

        private void BuildLandmassComponents()
        {
            int tileCount = GridWidth * GridHeight;
            int nextComponent = 0;
            var queue = new int[tileCount];

            for (int i = 0; i < tileCount; i++)
            {
                if ((_flags[i] & FlagIsLand) == 0 || _landmassId[i] != 0)
                    continue;

                nextComponent++;
                int head = 0;
                int tail = 0;
                _landmassId[i] = nextComponent;
                queue[tail++] = i;

                while (head < tail)
                {
                    int cur = queue[head++];
                    int cx = cur % GridWidth;
                    int cy = cur / GridWidth;

                    // 4-connected BFS matches diagonal-corner-safe walkability
                    if (cx > 0)
                    {
                        int n = cur - 1;
                        if ((_flags[n] & FlagIsLand) != 0 && _landmassId[n] == 0) { _landmassId[n] = nextComponent; queue[tail++] = n; }
                    }
                    if (cx + 1 < GridWidth)
                    {
                        int n = cur + 1;
                        if ((_flags[n] & FlagIsLand) != 0 && _landmassId[n] == 0) { _landmassId[n] = nextComponent; queue[tail++] = n; }
                    }
                    if (cy > 0)
                    {
                        int n = cur - GridWidth;
                        if ((_flags[n] & FlagIsLand) != 0 && _landmassId[n] == 0) { _landmassId[n] = nextComponent; queue[tail++] = n; }
                    }
                    if (cy + 1 < GridHeight)
                    {
                        int n = cur + GridWidth;
                        if ((_flags[n] & FlagIsLand) != 0 && _landmassId[n] == 0) { _landmassId[n] = nextComponent; queue[tail++] = n; }
                    }
                }
            }

            LandmassCount = nextComponent;
        }

        private void BuildPortGraph()
        {
            _portAdjacency.Clear();
            _portNodes.Clear();
            _portsByLandmass.Clear();

            for (int i = 0; i < _portSeaLanes.Count; i++)
            {
                PortSeaLane lane = _portSeaLanes[i];
                if (lane == null || lane.points == null || lane.points.Length < 2) continue;

                WorldPoint2D startPt = lane.points[0];
                WorldPoint2D endPt = lane.points[lane.points.Length - 1];

                RegisterPortNode(lane.portFiefA, startPt.x, startPt.y);
                RegisterPortNode(lane.portFiefB, endPt.x, endPt.y);

                AddPortEdge(lane.portFiefA, new PortEdge
                {
                    targetPortFiefId = lane.portFiefB,
                    lane = lane,
                    reversed = false,
                    length = lane.length
                });

                AddPortEdge(lane.portFiefB, new PortEdge
                {
                    targetPortFiefId = lane.portFiefA,
                    lane = lane,
                    reversed = true,
                    length = lane.length
                });
            }
        }

        private void RegisterPortNode(int fiefId, float wx, float wy)
        {
            if (fiefId <= 0 || _portNodes.ContainsKey(fiefId))
                return;

            SnapToNearestWalkableLand(wx, wy, out float sx, out float sy, 20);
            WorldToGrid(sx, sy, out int gx, out int gy);
            int lm = _landmassId[gy * GridWidth + gx];

            _portNodes[fiefId] = new PortNodeInfo
            {
                fiefId = fiefId,
                x = sx,
                y = sy,
                gx = gx,
                gy = gy,
                landmassId = lm
            };

            if (lm > 0)
            {
                if (!_portsByLandmass.TryGetValue(lm, out List<int> list))
                {
                    list = new List<int>();
                    _portsByLandmass[lm] = list;
                }
                list.Add(fiefId);
            }
        }

        private void AddPortEdge(int fromPort, PortEdge edge)
        {
            if (!_portAdjacency.TryGetValue(fromPort, out List<PortEdge> list))
            {
                list = new List<PortEdge>();
                _portAdjacency[fromPort] = list;
            }
            list.Add(edge);
        }

        // ----------------------------------------------------------------
        // Binary Min-Heap & Fast Helpers
        // ----------------------------------------------------------------

        private void HeapPush(int node, float fScore)
        {
            if (_heapSize >= _heapNodes.Length)
            {
                int newCap = _heapNodes.Length * 2;
                Array.Resize(ref _heapNodes, newCap);
                Array.Resize(ref _heapF, newCap);
            }

            int i = _heapSize++;
            _heapNodes[i] = node;
            _heapF[i] = fScore;

            while (i > 0)
            {
                int parent = (i - 1) >> 1;
                if (_heapF[i] >= _heapF[parent]) break;
                int tmpN = _heapNodes[parent];
                float tmpF = _heapF[parent];
                _heapNodes[parent] = _heapNodes[i];
                _heapF[parent] = _heapF[i];
                _heapNodes[i] = tmpN;
                _heapF[i] = tmpF;
                i = parent;
            }
        }

        private int HeapPop()
        {
            int root = _heapNodes[0];
            _heapSize--;
            if (_heapSize > 0)
            {
                _heapNodes[0] = _heapNodes[_heapSize];
                _heapF[0] = _heapF[_heapSize];
                int i = 0;
                while (true)
                {
                    int left = (i << 1) + 1;
                    int right = left + 1;
                    int smallest = i;
                    if (left < _heapSize && _heapF[left] < _heapF[smallest]) smallest = left;
                    if (right < _heapSize && _heapF[right] < _heapF[smallest]) smallest = right;
                    if (smallest == i) break;

                    int tmpN = _heapNodes[i];
                    float tmpF = _heapF[i];
                    _heapNodes[i] = _heapNodes[smallest];
                    _heapF[i] = _heapF[smallest];
                    _heapNodes[smallest] = tmpN;
                    _heapF[smallest] = tmpF;
                    i = smallest;
                }
            }
            return root;
        }

        private static float OctileHeuristic(int x1, int y1, int x2, int y2)
        {
            int dx = Math.Abs(x1 - x2);
            int dy = Math.Abs(y1 - y2);
            int min = dx < dy ? dx : dy;
            int max = dx > dy ? dx : dy;
            return ((max - min) + DiagDist * min) * OctileHeuristicWeight;
        }

        private static bool[] BuildPavedRoadsMask(CampaignState state)
        {
            if (state == null || state.fiefs == null) return null;
            var mask = new bool[512];
            for (int i = 0; i < state.fiefs.Count; i++)
            {
                FiefState f = state.fiefs[i];
                if (f != null && f.fiefId > 0 && f.fiefId < mask.Length && f.HasBuilding(BuildingType.PavedRoads))
                    mask[f.fiefId] = true;
            }
            return mask;
        }

        private static bool IsProvincePaved(bool[] pavedMask, ushort provinceId)
        {
            return pavedMask != null && provinceId > 0 && provinceId < pavedMask.Length && pavedMask[provinceId];
        }

        private static float Distance2D(float x1, float y1, float x2, float y2)
        {
            float dx = x2 - x1;
            float dy = y2 - y1;
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }

        private static float ClampFloat(float v, float min, float max) => v < min ? min : (v > max ? max : v);
    }
}
