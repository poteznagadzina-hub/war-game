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
    public sealed partial class CongiaTerrainGrid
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

    }
}
