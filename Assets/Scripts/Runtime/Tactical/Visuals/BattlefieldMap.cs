using System.Collections.Generic;
using UnityEngine;

namespace WarGame
{
    /// <summary>
    /// Seeded procedural medieval battlefield with terrain grid, Line-of-Sight raymarching,
    /// multi-crossing pathfinding, antique cartographic map texture, and world-space labels.
    /// </summary>
    public class BattlefieldMap : MonoBehaviour
    {
        public const float MapWidth = BattlefieldConstants.MapWidth;
        public const float MapHeight = BattlefieldConstants.MapHeight;
        public const int GridW = BattlefieldConstants.GridW;
        public const int GridH = BattlefieldConstants.GridH;
        public const float CellSize = BattlefieldConstants.CellSize;

        public static readonly Rect PlayerDeployRect = BattlefieldConstants.PlayerDeployRect;
        public static readonly Rect EnemyDeployRect = BattlefieldConstants.EnemyDeployRect;

        private TerrainInfo[,] _grid;
        private NavGrid _navGrid;
        private SpriteRenderer _mapRenderer;
        private Texture2D _mapTexture;
        private MapLabelsView _labelsView;
        private Font _labelFont;
        private MapLayout _pendingCustomLayout;

        public MapLayout Layout { get; private set; }
        public NavGrid Nav => _navGrid;
        public TerrainInfo[,] FineGrid => _grid;
        public int CurrentSeed => Layout != null ? Layout.Seed : 0;
        public bool IsBuilt => _grid != null && Layout != null;

        public bool HasCrossings => Layout != null && Layout.Crossings.Count > 0;

        public Crossing SouthernmostCrossing => HasCrossings
            ? Layout.Crossings[0]
            : new Crossing { type = CrossingType.Bridge, center = new Vector2(MapWidth * 0.5f, MapHeight * 0.25f), halfExtents = new Vector2(3.75f, 2.25f), name = "South Approach" };

        public Crossing NorthernmostCrossing => HasCrossings
            ? Layout.Crossings[Layout.Crossings.Count - 1]
            : new Crossing { type = CrossingType.Bridge, center = new Vector2(MapWidth * 0.5f, MapHeight * 0.75f), halfExtents = new Vector2(3.75f, 2.25f), name = "North Approach" };

        public void SetPendingCustomLayout(MapLayout layout)
        {
            _pendingCustomLayout = layout;
        }

        public void RebuildFromLayout(MapLayout layout, bool updateVisual = true)
        {
            if (layout == null) return;
            if (layout.Noise == null) layout.Noise = new SeededNoise(layout.Seed);
            layout.BuildRoadAccelerator();
            layout.BuildRiverAccelerator();
            Layout = layout;
            BuildGrid();

            if (updateVisual)
            {
                EnsureVisualObjects();
                BattlefieldPainter.Paint(Layout, _mapTexture);
                if (_labelsView != null)
                {
                    _labelsView.Rebuild(Layout);
                }
            }
        }

        public void Initialize(int seed, Font labelFont = null, bool createVisual = true)
        {
            _labelFont = labelFont;
            Regenerate(seed, (MapGenerationConfig)null, createVisual);
        }

        public void Regenerate(int seed, bool updateVisual = true)
        {
            Regenerate(seed, (MapGenerationConfig)null, updateVisual);
        }

        public void Regenerate(int seed, MapArchetype? forcedArchetype, bool updateVisual = true)
        {
            if (_pendingCustomLayout != null)
            {
                MapLayout custom = _pendingCustomLayout;
                _pendingCustomLayout = null;
                RebuildFromLayout(custom, updateVisual);
                return;
            }

            Layout = BattlefieldGenerator.Generate(seed, forcedArchetype);
            BuildGrid();

            if (updateVisual)
            {
                EnsureVisualObjects();
                BattlefieldPainter.Paint(Layout, _mapTexture);
                if (_labelsView != null)
                {
                    _labelsView.Rebuild(Layout);
                }
            }
        }

        public void Regenerate(int seed, MapGenerationConfig config, bool updateVisual = true)
        {
            Regenerate(seed, config, titleOverride: null, updateVisual: updateVisual);
        }

        public void Regenerate(int seed, MapGenerationConfig config, string titleOverride, bool updateVisual = true)
        {
            if (_pendingCustomLayout != null)
            {
                MapLayout custom = _pendingCustomLayout;
                _pendingCustomLayout = null;
                if (!string.IsNullOrEmpty(titleOverride)) custom.Title = titleOverride;
                RebuildFromLayout(custom, updateVisual);
                return;
            }

            Layout = BattlefieldGenerator.Generate(seed, config);
            if (!string.IsNullOrEmpty(titleOverride) && Layout != null)
            {
                Layout.Title = titleOverride;
            }
            BuildGrid();

            if (updateVisual)
            {
                EnsureVisualObjects();
                BattlefieldPainter.Paint(Layout, _mapTexture);
                if (_labelsView != null)
                {
                    _labelsView.Rebuild(Layout);
                }
            }
        }

        public void SetVisualActive(bool active)
        {
            if (_mapRenderer != null) _mapRenderer.gameObject.SetActive(active);
            if (_labelsView != null) _labelsView.gameObject.SetActive(active);
        }

        public void BuildGrid()
        {
            if (Layout == null)
            {
                Layout = BattlefieldGenerator.Generate(1207);
            }

            if (_grid == null)
            {
                _grid = new TerrainInfo[GridW, GridH];
            }

            for (int gx = 0; gx < GridW; gx++)
            {
                float wx = (gx + 0.5f) * CellSize;
                for (int gy = 0; gy < GridH; gy++)
                {
                    float wy = (gy + 0.5f) * CellSize;
                    _grid[gx, gy] = Layout.Evaluate(new Vector2(wx, wy));
                }
            }

            _navGrid = NavGrid.BuildFromFineGrid(_grid);
        }

        public TerrainInfo Sample(Vector2 pos)
        {
            if (_grid == null) BuildGrid();

            int gx = Mathf.Clamp(Mathf.FloorToInt(pos.x / CellSize), 0, GridW - 1);
            int gy = Mathf.Clamp(Mathf.FloorToInt(pos.y / CellSize), 0, GridH - 1);
            return _grid[gx, gy];
        }

        public TerrainType GetTerrain(Vector2 pos) => Sample(pos).type;

        public float GetElevation(Vector2 pos) => Sample(pos).elevation;

        public string GetFeatureName(Vector2 pos) => Layout?.GetFeatureName(pos);

        public Crossing GetCrossingNearestY(float y)
        {
            if (!HasCrossings)
            {
                return new Crossing
                {
                    type = CrossingType.Bridge,
                    center = new Vector2(MapWidth * 0.5f, Mathf.Clamp(y, 12f, MapHeight - 12f)),
                    halfExtents = new Vector2(3.75f, 2.25f),
                    name = "Central Pass"
                };
            }

            Crossing best = Layout.Crossings[0];
            float bestDist = Mathf.Abs(best.center.y - y);
            for (int i = 1; i < Layout.Crossings.Count; i++)
            {
                float d = Mathf.Abs(Layout.Crossings[i].center.y - y);
                if (d < bestDist)
                {
                    bestDist = d;
                    best = Layout.Crossings[i];
                }
            }
            return best;
        }

        public bool IsPassable(Vector2 pos)
        {
            if (pos.x < 1f || pos.x > MapWidth - 1f || pos.y < 1f || pos.y > MapHeight - 1f)
                return false;
            return !Sample(pos).impassable;
        }

        public Vector2 ClampToMapAndPassable(Vector2 pos, Vector2 fallback)
        {
            Vector2 clamped = new Vector2(
                Mathf.Clamp(pos.x, 1.5f, MapWidth - 1.5f),
                Mathf.Clamp(pos.y, 1.5f, MapHeight - 1.5f));

            if (IsPassable(clamped)) return clamped;

            Vector2 toFallback = (fallback - clamped);
            float baseAng = toFallback.sqrMagnitude > 0.01f
                ? Mathf.Atan2(toFallback.y, toFallback.x)
                : (fallback.x < MapWidth * 0.5f ? Mathf.PI : 0f);

            const int steps = 16;
            for (float r = 0.75f; r <= 12f; r += 0.75f)
            {
                for (int k = 0; k < steps; k++)
                {
                    int signedOffset = (k % 2 == 0) ? (k / 2) : -((k + 1) / 2);
                    float ang = baseAng + signedOffset * (Mathf.PI * 2f / steps);
                    Vector2 probe = new Vector2(
                        Mathf.Clamp(clamped.x + Mathf.Cos(ang) * r, 1.5f, MapWidth - 1.5f),
                        Mathf.Clamp(clamped.y + Mathf.Sin(ang) * r, 1.5f, MapHeight - 1.5f));
                    if (IsPassable(probe)) return probe;
                }
            }
            return IsPassable(fallback) ? fallback : clamped;
        }

        /// <summary>
        /// Nudges a position onto nearby open ground (passable and outside woods), useful for spawns.
        /// </summary>
        public Vector2 FindOpenGround(Vector2 pos, float maxRadius = 6.5f)
        {
            Vector2 clamped = new Vector2(
                Mathf.Clamp(pos.x, 1.5f, MapWidth - 1.5f),
                Mathf.Clamp(pos.y, 1.5f, MapHeight - 1.5f));

            if (IsOpenGround(clamped)) return clamped;

            for (float r = 0.5f; r <= maxRadius; r += 0.5f)
            {
                const int steps = 16;
                for (int k = 0; k < steps; k++)
                {
                    float ang = k * (Mathf.PI * 2f / steps);
                    Vector2 probe = new Vector2(
                        Mathf.Clamp(clamped.x + Mathf.Cos(ang) * r, 1.5f, MapWidth - 1.5f),
                        Mathf.Clamp(clamped.y + Mathf.Sin(ang) * r, 1.5f, MapHeight - 1.5f));
                    if (IsOpenGround(probe)) return probe;
                }
            }

            return ClampToMapAndPassable(clamped, clamped);
        }

        private bool IsOpenGround(Vector2 pos)
        {
            TerrainInfo ti = Sample(pos);
            return !ti.impassable && ti.type != TerrainType.Forest;
        }

        public float GetMovementMultiplier(Vector2 from, Vector2 to, Squad squad)
        {
            if (squad == null) return 1.0f;
            TerrainInfo tFrom = Sample(from);
            TerrainInfo tTo = Sample(to);

            float mult = 1.0f;
            switch (tTo.type)
            {
                case TerrainType.Road:
                    mult = 1.25f;
                    break;
                case TerrainType.Forest:
                    mult = squad.Stats.forestSpeedMult > 0f
                        ? squad.Stats.forestSpeedMult
                        : (squad.Stats.isMounted ? 0.45f : 0.70f);
                    break;
                case TerrainType.Bridge:
                    mult = 1.15f;
                    break;
                case TerrainType.Ford:
                    mult = 0.55f;
                    break;
                case TerrainType.River:
                    mult = 0.2f;
                    break;
                case TerrainType.FrozenWater:
                case TerrainType.DeepSnow:
                case TerrainType.SandDune:
                case TerrainType.Bog:
                    mult = BattleBiomeRules.GetTerrainSpeedMultiplier(tTo.type, squad.Stats.isMounted);
                    break;
                default:
                    mult = 1.0f;
                    break;
            }

            if (tTo.type != TerrainType.Road && tTo.type != TerrainType.Bridge)
            {
                mult *= BattleBiomeRules.GetMovementMultiplier(tTo.biome);
                if (squad.Stats.isMounted)
                    mult *= BattleBiomeRules.GetCavalryOffRoadPenalty(tTo.biome);
            }

            float elevDelta = tTo.elevation - tFrom.elevation;
            if (elevDelta > 0.002f && tTo.type != TerrainType.Road)
            {
                mult = Mathf.Min(mult, 0.72f);
            }

            return mult;
        }

        public float GetMovementMultiplier(Vector2 from, Vector2 to, UnitType unitType, bool isCourier)
        {
            TerrainInfo tFrom = Sample(from);
            TerrainInfo tTo = Sample(to);

            float mult = 1.0f;
            switch (tTo.type)
            {
                case TerrainType.Road:
                    mult = isCourier ? 1.30f : 1.25f;
                    break;
                case TerrainType.Forest:
                    if (isCourier)
                        mult = 0.65f;
                    else
                        mult = unitType == UnitType.Cavalry ? 0.45f : 0.70f;
                    break;
                case TerrainType.Bridge:
                    mult = isCourier ? 1.25f : 1.15f;
                    break;
                case TerrainType.Ford:
                    mult = isCourier ? 0.65f : 0.55f;
                    break;
                case TerrainType.River:
                    mult = 0.2f;
                    break;
                default:
                    mult = 1.0f;
                    break;
            }

            // Uphill movement penalty when climbing onto higher elevation
            float elevDelta = tTo.elevation - tFrom.elevation;
            if (elevDelta > 0.002f && tTo.type != TerrainType.Road)
            {
                mult = Mathf.Min(mult, 0.72f);
            }

            return mult;
        }

        public bool HasLineOfSight(Vector2 from, Vector2 to, float baseVisionRange)
        {
            TerrainInfo origin = Sample(from);
            float effectiveRange = origin.type == TerrainType.Hill ? baseVisionRange * 1.35f : baseVisionRange;

            float dist = Vector2.Distance(from, to);
            if (dist > effectiveRange) return false;
            if (dist <= 4.5f) return true; // Close-proximity detection always works

            Vector2 dir = (to - from) / dist;
            const float step = 0.6f;
            float forestDepth = 0f;
            float endpointBias = Mathf.Max(origin.elevation, Sample(to).elevation);

            for (float d = step; d < dist - 0.3f; d += step)
            {
                Vector2 samplePos = from + dir * d;
                TerrainInfo cell = Sample(samplePos);

                if (cell.blocksLoS)
                {
                    forestDepth += step;
                    // Allow seeing 2.5 units into a forest edge, block deeper sight
                    if (forestDepth > 2.5f)
                        return false;
                }
                else
                {
                    forestDepth = Mathf.Max(0f, forestDepth - step * 0.5f);
                }

                // Hill crest occlusion: if an intervening point is significantly higher than both endpoints
                if (cell.elevation > endpointBias + 0.25f && origin.elevation < 0.5f)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Computes clean navigation waypoints from 'from' to 'to' using terrain-weighted 8-dir A*
        /// with string-pulled Line-of-Sight smoothing over generalized water and crossings.
        /// </summary>
        public List<Vector2> ComputeWaypoints(Vector2 from, Vector2 to)
        {
            if (_grid == null) BuildGrid();
            to = ClampToMapAndPassable(to, from);
            return NavGrid.ComputeWaypoints(_navGrid, _grid, from, to);
        }

        public sealed class NavGrid
        {
            public const int NavW = GridW / 2; // 160
            public const int NavH = GridH / 2; // 102
            public const float NavCell = 1.0f;

            public readonly bool[] Passable = new bool[NavW * NavH];
            public readonly bool[] FullPassable = new bool[NavW * NavH];
            public readonly float[] CostMult = new float[NavW * NavH];
            public readonly Vector2[] CenterPos = new Vector2[NavW * NavH];

            public static NavGrid BuildFromFineGrid(TerrainInfo[,] fineGrid)
            {
                var nav = new NavGrid();
                for (int ny = 0; ny < NavH; ny++)
                {
                    int fy0 = ny * 2;
                    for (int nx = 0; nx < NavW; nx++)
                    {
                        int fx0 = nx * 2;
                        int passCount = 0;
                        int crossCount = 0;
                        int fordCount = 0;
                        int roadCount = 0;
                        int forestCount = 0;
                        float sumX = 0f, sumY = 0f;
                        float cSumX = 0f, cSumY = 0f;

                        for (int dx = 0; dx < 2; dx++)
                        {
                            int fx = fx0 + dx;
                            float wx = (fx + 0.5f) * CellSize;
                            for (int dy = 0; dy < 2; dy++)
                            {
                                int fy = fy0 + dy;
                                TerrainInfo ti = fineGrid[fx, fy];
                                if (!ti.impassable)
                                {
                                    passCount++;
                                    sumX += wx;
                                    sumY += (fy + 0.5f) * CellSize;
                                    if (ti.type == TerrainType.Bridge || ti.type == TerrainType.Ford)
                                    {
                                        crossCount++;
                                        cSumX += wx;
                                        cSumY += (fy + 0.5f) * CellSize;
                                        if (ti.type == TerrainType.Ford) fordCount++;
                                    }
                                    else if (ti.type == TerrainType.Road) roadCount++;
                                    else if (ti.type == TerrainType.Forest) forestCount++;
                                    else if (ti.type == TerrainType.Bog || ti.type == TerrainType.DeepSnow) forestCount += 2;
                                    else if (ti.type == TerrainType.FrozenWater || ti.type == TerrainType.SandDune) forestCount += 1;
                                }
                            }
                        }

                        int idx = ny * NavW + nx;
                        bool isPass = passCount >= 3 || crossCount > 0;
                        nav.Passable[idx] = isPass;
                        nav.FullPassable[idx] = passCount == 4;

                        if (crossCount > 0)
                        {
                            nav.CenterPos[idx] = new Vector2(cSumX / crossCount, cSumY / crossCount);
                            nav.CostMult[idx] = fordCount > 0 ? 1.35f : 0.95f;
                        }
                        else if (isPass && passCount < 4)
                        {
                            nav.CenterPos[idx] = new Vector2(sumX / passCount, sumY / passCount);
                            nav.CostMult[idx] = roadCount >= 2 ? 0.85f : (forestCount >= 4 ? 1.65f : (forestCount >= 2 ? 1.28f : 1.0f));
                        }
                        else
                        {
                            nav.CenterPos[idx] = new Vector2((nx + 0.5f) * NavCell, (ny + 0.5f) * NavCell);
                            nav.CostMult[idx] = roadCount >= 2 ? 0.85f : (forestCount >= 4 ? 1.65f : (forestCount >= 2 ? 1.28f : 1.0f));
                        }
                    }
                }
                return nav;
            }

            public static List<Vector2> ComputeWaypoints(NavGrid nav, TerrainInfo[,] fineGrid, Vector2 from, Vector2 to)
            {
                var result = new List<Vector2>(8);
                if (!SegmentCrossesImpassable(fineGrid, from, to))
                {
                    result.Add(to);
                    return result;
                }

                int startIdx = FindNearestPassableCell(nav, fineGrid, from);
                int goalIdx = FindNearestPassableCell(nav, fineGrid, to);
                if (startIdx < 0 || goalIdx < 0)
                {
                    return ComputeFineGridFallback(fineGrid, from, to);
                }
                if (startIdx == goalIdx)
                {
                    result.Add(to);
                    return result;
                }

                const int total = NavW * NavH;
                var gScore = new float[total];
                var fScore = new float[total];
                var parent = new int[total];
                var state = new byte[total]; // 0 = unvisited, 1 = open, 2 = closed
                for (int i = 0; i < total; i++)
                {
                    gScore[i] = float.MaxValue;
                    parent[i] = -1;
                }

                int gxGoal = goalIdx % NavW;
                int gyGoal = goalIdx / NavW;

                var heap = new List<int>(512);
                gScore[startIdx] = 0f;
                fScore[startIdx] = Heuristic(startIdx % NavW, startIdx / NavW, gxGoal, gyGoal);
                state[startIdx] = 1;
                HeapPush(heap, fScore, startIdx);

                int[] dx8 = { 1, -1, 0, 0, 1, 1, -1, -1 };
                int[] dy8 = { 0, 0, 1, -1, 1, -1, 1, -1 };
                float[] stepLen = { 1f, 1f, 1f, 1f, 1.4142135f, 1.4142135f, 1.4142135f, 1.4142135f };

                bool found = false;
                while (heap.Count > 0)
                {
                    int cur = HeapPop(heap, fScore);
                    if (cur == goalIdx)
                    {
                        found = true;
                        break;
                    }
                    if (state[cur] == 2) continue;
                    state[cur] = 2;

                    int cx = cur % NavW;
                    int cy = cur / NavW;
                    bool curFull = nav.FullPassable[cur];

                    for (int d = 0; d < 8; d++)
                    {
                        int nx = cx + dx8[d];
                        int ny = cy + dy8[d];
                        if (nx < 0 || nx >= NavW || ny < 0 || ny >= NavH) continue;
                        int nIdx = ny * NavW + nx;
                        if (state[nIdx] == 2 || !nav.Passable[nIdx]) continue;

                        if (d >= 4)
                        {
                            if (!nav.Passable[cy * NavW + nx] || !nav.Passable[ny * NavW + cx])
                                continue;
                        }

                        if ((!curFull || !nav.FullPassable[nIdx]) &&
                            SegmentCrossesImpassable(fineGrid, nav.CenterPos[cur], nav.CenterPos[nIdx]))
                        {
                            continue;
                        }

                        float candG = gScore[cur] + stepLen[d] * nav.CostMult[nIdx];
                        if (candG < gScore[nIdx])
                        {
                            gScore[nIdx] = candG;
                            parent[nIdx] = cur;
                            fScore[nIdx] = candG + Heuristic(nx, ny, gxGoal, gyGoal);
                            state[nIdx] = 1;
                            HeapPush(heap, fScore, nIdx);
                        }
                    }
                }

                if (!found)
                {
                    return ComputeFineGridFallback(fineGrid, from, to);
                }

                // Reconstruct cell centers from start->goal
                var raw = new List<Vector2>(96);
                int trace = goalIdx;
                while (trace >= 0)
                {
                    raw.Add(trace == goalIdx ? to : nav.CenterPos[trace]);
                    if (trace == startIdx) break;
                    trace = parent[trace];
                }
                raw.Reverse();

                return StringPullWaypoints(fineGrid, from, to, raw);
            }

            private static List<Vector2> ComputeFineGridFallback(TerrainInfo[,] fineGrid, Vector2 from, Vector2 to)
            {
                int sx = ClampFinePassable(fineGrid, from, out int fSx, out int fSy) ? fSx : 0;
                int sy = fSy;
                int gxGoal = ClampFinePassable(fineGrid, to, out int fGx, out int fGy) ? fGx : GridW - 1;
                int gyGoal = fGy;

                int total = GridW * GridH;
                var parent = new int[total];
                var visited = new bool[total];
                for (int i = 0; i < total; i++) parent[i] = -1;

                int startIdx = sy * GridW + sx;
                int goalIdx = gyGoal * GridW + gxGoal;
                var q = new Queue<int>(1024);
                visited[startIdx] = true;
                q.Enqueue(startIdx);

                int[] dx4 = { 1, -1, 0, 0 };
                int[] dy4 = { 0, 0, 1, -1 };
                bool found = false;

                while (q.Count > 0)
                {
                    int cur = q.Dequeue();
                    if (cur == goalIdx) { found = true; break; }
                    int cx = cur % GridW;
                    int cy = cur / GridW;
                    for (int d = 0; d < 4; d++)
                    {
                        int nx = cx + dx4[d];
                        int ny = cy + dy4[d];
                        if (nx < 0 || nx >= GridW || ny < 0 || ny >= GridH) continue;
                        int nIdx = ny * GridW + nx;
                        if (visited[nIdx] || fineGrid[nx, ny].impassable) continue;
                        visited[nIdx] = true;
                        parent[nIdx] = cur;
                        q.Enqueue(nIdx);
                    }
                }

                if (!found)
                    return new List<Vector2> { to };

                var raw = new List<Vector2>(128);
                int trace = goalIdx;
                while (trace >= 0)
                {
                    int tx = trace % GridW;
                    int ty = trace / GridW;
                    raw.Add(new Vector2((tx + 0.5f) * CellSize, (ty + 0.5f) * CellSize));
                    if (trace == startIdx) break;
                    trace = parent[trace];
                }
                raw.Reverse();
                raw[raw.Count - 1] = to;
                return StringPullWaypoints(fineGrid, from, to, raw);
            }

            private static bool ClampFinePassable(TerrainInfo[,] fineGrid, Vector2 p, out int outX, out int outY)
            {
                outX = Mathf.Clamp(Mathf.FloorToInt(p.x / CellSize), 0, GridW - 1);
                outY = Mathf.Clamp(Mathf.FloorToInt(p.y / CellSize), 0, GridH - 1);
                if (!fineGrid[outX, outY].impassable) return true;
                for (int r = 1; r <= 10; r++)
                {
                    for (int dy = -r; dy <= r; dy++)
                    {
                        for (int dx = -r; dx <= r; dx++)
                        {
                            int nx = outX + dx, ny = outY + dy;
                            if (nx >= 0 && nx < GridW && ny >= 0 && ny < GridH && !fineGrid[nx, ny].impassable)
                            {
                                outX = nx; outY = ny;
                                return true;
                            }
                        }
                    }
                }
                return false;
            }

            private static List<Vector2> StringPullWaypoints(TerrainInfo[,] fineGrid, Vector2 from, Vector2 to, List<Vector2> raw)
            {
                var result = new List<Vector2>(16);
                Vector2 anchor = from;
                int cursor = 0;
                while (cursor < raw.Count)
                {
                    int furthest = -1;
                    for (int probe = raw.Count - 1; probe >= cursor; probe--)
                    {
                        if (!SegmentCrossesImpassable(fineGrid, anchor, raw[probe]))
                        {
                            furthest = probe;
                            break;
                        }
                    }

                    if (furthest < 0) furthest = cursor;
                    Vector2 nextPt = raw[furthest];
                    if (Vector2.Distance(anchor, nextPt) > 0.35f || furthest == raw.Count - 1)
                    {
                        result.Add(nextPt);
                        anchor = nextPt;
                    }
                    cursor = furthest + 1;
                }

                if (result.Count == 0 || Vector2.Distance(result[result.Count - 1], to) > 0.25f)
                {
                    if (result.Count == 0) result.Add(to);
                    else result[result.Count - 1] = to;
                }

                return result;
            }

            private static float Heuristic(int x0, int y0, int x1, int y1)
            {
                float dx = x1 - x0;
                float dy = y1 - y0;
                return Mathf.Sqrt(dx * dx + dy * dy) * 0.85f;
            }

            private static void HeapPush(List<int> heap, float[] fScore, int node)
            {
                heap.Add(node);
                int i = heap.Count - 1;
                while (i > 0)
                {
                    int p = (i - 1) >> 1;
                    if (fScore[heap[p]] <= fScore[heap[i]]) break;
                    int tmp = heap[p];
                    heap[p] = heap[i];
                    heap[i] = tmp;
                    i = p;
                }
            }

            private static int HeapPop(List<int> heap, float[] fScore)
            {
                int top = heap[0];
                int last = heap[heap.Count - 1];
                heap.RemoveAt(heap.Count - 1);
                if (heap.Count == 0) return top;

                heap[0] = last;
                int i = 0;
                int n = heap.Count;
                while (true)
                {
                    int l = (i << 1) + 1;
                    int r = l + 1;
                    int best = i;
                    if (l < n && fScore[heap[l]] < fScore[heap[best]]) best = l;
                    if (r < n && fScore[heap[r]] < fScore[heap[best]]) best = r;
                    if (best == i) break;
                    int tmp = heap[i];
                    heap[i] = heap[best];
                    heap[best] = tmp;
                    i = best;
                }
                return top;
            }

            private static int FindNearestPassableCell(NavGrid nav, TerrainInfo[,] fineGrid, Vector2 p)
            {
                int cx = Mathf.Clamp(Mathf.FloorToInt(p.x / NavCell), 0, NavW - 1);
                int cy = Mathf.Clamp(Mathf.FloorToInt(p.y / NavCell), 0, NavH - 1);
                int idx = cy * NavW + cx;
                if (nav.Passable[idx] && !SegmentCrossesImpassable(fineGrid, p, nav.CenterPos[idx]))
                    return idx;

                int bestIdx = -1;
                float bestSq = float.MaxValue;
                for (int r = 1; r <= 6; r++)
                {
                    for (int dy = -r; dy <= r; dy++)
                    {
                        for (int dx = -r; dx <= r; dx++)
                        {
                            int nx = cx + dx;
                            int ny = cy + dy;
                            if (nx < 0 || nx >= NavW || ny < 0 || ny >= NavH) continue;
                            int nIdx = ny * NavW + nx;
                            if (!nav.Passable[nIdx]) continue;
                            if (SegmentCrossesImpassable(fineGrid, p, nav.CenterPos[nIdx])) continue;
                            float dSq = Vector2.SqrMagnitude(nav.CenterPos[nIdx] - p);
                            if (dSq < bestSq)
                            {
                                bestSq = dSq;
                                bestIdx = nIdx;
                            }
                        }
                    }
                    if (bestIdx >= 0) return bestIdx;
                }
                return nav.Passable[idx] ? idx : -1;
            }

            public static bool SegmentCrossesImpassable(TerrainInfo[,] fineGrid, Vector2 a, Vector2 b)
            {
                float dist = Vector2.Distance(a, b);
                int steps = Mathf.Max(2, Mathf.CeilToInt(dist / 0.35f));
                for (int i = 1; i < steps; i++)
                {
                    float t = (float)i / steps;
                    float px = a.x + (b.x - a.x) * t;
                    float py = a.y + (b.y - a.y) * t;
                    int gx = Mathf.Clamp(Mathf.FloorToInt(px / CellSize), 0, GridW - 1);
                    int gy = Mathf.Clamp(Mathf.FloorToInt(py / CellSize), 0, GridH - 1);
                    if (fineGrid[gx, gy].impassable)
                        return true;
                }
                return false;
            }
        }

        public static string GetTerrainDisplayName(TerrainType t)
        {
            switch (t)
            {
                case TerrainType.Plains: return "Open Plains";
                case TerrainType.Road: return "King's Road";
                case TerrainType.Forest: return "Dense Woods";
                case TerrainType.Hill: return "High Ground";
                case TerrainType.River: return "Swift River";
                case TerrainType.Bridge: return "Stone Bridge";
                case TerrainType.Ford: return "Rocky Ford";
                default: return t.ToString();
            }
        }

        public static string GetTerrainEffectSummary(TerrainType t)
        {
            switch (t)
            {
                case TerrainType.Plains: return "1.0x speed | Standard combat";
                case TerrainType.Road: return "1.25x speed (1.3x couriers)";
                case TerrainType.Forest: return "0.7x Inf/Arch, 0.45x Cav (-40% Str) | -35% Arrow dmg | Blocks LoS";
                case TerrainType.Hill: return "0.72x uphill | +20% downhill Str | +25% Bow range | +35% LoS";
                case TerrainType.River: return "Impassable barrier (use Stone Bridges)";
                case TerrainType.Bridge: return "1.15x speed chokepoint";
                case TerrainType.Ford: return "0.55x speed | -25% attacker Str while wading";
                default: return "";
            }
        }

        private void EnsureVisualObjects()
        {
            if (_mapTexture == null)
            {
                _mapTexture = BattlefieldPainter.CreateTargetTexture();
            }

            if (_mapRenderer == null)
            {
                GameObject mapObj = new GameObject("BattlefieldSurface");
                mapObj.transform.SetParent(transform, false);
                mapObj.transform.position = new Vector3(
                    (MapLayout.SheetMinX + MapLayout.SheetMaxX) * 0.5f,
                    (MapLayout.SheetMinY + MapLayout.SheetMaxY) * 0.5f,
                    1f);

                _mapRenderer = mapObj.AddComponent<SpriteRenderer>();
                _mapRenderer.sprite = Sprite.Create(
                    _mapTexture,
                    new Rect(0, 0, _mapTexture.width, _mapTexture.height),
                    new Vector2(0.5f, 0.5f),
                    BattlefieldPainter.PixelsPerUnit);
                _mapRenderer.sortingOrder = -12;
            }

            if (_labelsView == null)
            {
                GameObject lblObj = new GameObject("MapLabels");
                lblObj.transform.SetParent(transform, false);
                _labelsView = lblObj.AddComponent<MapLabelsView>();
                _labelsView.Initialize(_labelFont);
            }
        }

        private void OnDestroy()
        {
            if (_mapTexture != null)
            {
                Destroy(_mapTexture);
                _mapTexture = null;
            }
        }
    }
}
