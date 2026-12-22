using System.Collections.Generic;
using UnityEngine;

namespace WarGame
{
    /// <summary>
    /// Computes enemy-avoiding A* routes on BattlefieldMap.NavGrid for mounted couriers
    /// (both outgoing Order riders and returning Report riders).
    /// Enemy squads act as soft high-cost danger zones so riders detour safely around
    /// threats whenever possible, while still delivering through contested ground if no
    /// safe corridor exists.
    /// </summary>
    public static class CourierSafePathing
    {
        private const float HardPadding = 2.8f;
        private const float SoftPadding = 8.5f;
        private const float InterceptMargin = 1.4f;
        private const float MaxCellDanger = 280f;

        private struct ThreatCircle
        {
            public Vector2 pos;
            public float interceptRadius;
            public float hardRadius;
            public float softRadius;
        }

        private static readonly List<ThreatCircle> _threats = new List<ThreatCircle>(16);
        private static float[] _dangerGrid;
        private static float[] _gScore;
        private static float[] _fScore;
        private static int[] _parent;
        private static byte[] _state;
        private static readonly List<int> _heap = new List<int>(512);
        private static readonly int[] _dx8 = { 1, -1, 0, 0, 1, 1, -1, -1 };
        private static readonly int[] _dy8 = { 0, 0, 1, -1, 1, -1, 1, -1 };
        private static readonly float[] _stepLen = { 1f, 1f, 1f, 1f, 1.4142135f, 1.4142135f, 1.4142135f, 1.4142135f };

        public static List<Vector2> ComputeSafeWaypoints(
            BattlefieldMap map,
            Faction courierFaction,
            Vector2 from,
            Vector2 to,
            IReadOnlyList<Squad> allSquads)
        {
            if (map == null)
                return new List<Vector2> { to };

            to = map.ClampToMapAndPassable(to, from);
            BattlefieldMap.NavGrid nav = map.Nav;
            TerrainInfo[,] fineGrid = map.FineGrid;
            if (nav == null || fineGrid == null)
                return map.ComputeWaypoints(from, to);

            CollectThreats(courierFaction, allSquads, _threats);
            if (_threats.Count == 0)
                return map.ComputeWaypoints(from, to);

            // Fast path: straight line is passable and stays well clear of active enemies
            if (!BattlefieldMap.NavGrid.SegmentCrossesImpassable(fineGrid, from, to) &&
                !SegmentEntersRadius(_threats, from, to, extraPadding: 2.4f))
            {
                return new List<Vector2> { to };
            }

            const int navW = BattlefieldMap.NavGrid.NavW;
            const int navH = BattlefieldMap.NavGrid.NavH;
            const float navCell = BattlefieldMap.NavGrid.NavCell;
            const int total = navW * navH;

            EnsureBuffers(total);
            for (int i = 0; i < total; i++)
            {
                _dangerGrid[i] = 0f;
                _gScore[i] = float.MaxValue;
                _parent[i] = -1;
                _state[i] = 0;
            }

            StampThreatField(_threats, navW, navH, navCell);

            int startIdx = FindNearestPassableCell(nav, fineGrid, from, navW, navH, navCell);
            int goalIdx = FindNearestPassableCell(nav, fineGrid, to, navW, navH, navCell);
            if (startIdx < 0 || goalIdx < 0 || startIdx == goalIdx)
                return map.ComputeWaypoints(from, to);

            int gxGoal = goalIdx % navW;
            int gyGoal = goalIdx / navW;

            _heap.Clear();
            _gScore[startIdx] = 0f;
            _fScore[startIdx] = Heuristic(startIdx % navW, startIdx / navW, gxGoal, gyGoal);
            _state[startIdx] = 1;
            HeapPush(_heap, _fScore, startIdx);

            bool found = false;
            while (_heap.Count > 0)
            {
                int cur = HeapPop(_heap, _fScore);
                if (cur == goalIdx)
                {
                    found = true;
                    break;
                }
                if (_state[cur] == 2) continue;
                _state[cur] = 2;

                int cx = cur % navW;
                int cy = cur / navW;
                bool curFull = nav.FullPassable[cur];

                for (int d = 0; d < 8; d++)
                {
                    int nx = cx + _dx8[d];
                    int ny = cy + _dy8[d];
                    if (nx < 0 || nx >= navW || ny < 0 || ny >= navH) continue;
                    int nIdx = ny * navW + nx;
                    if (_state[nIdx] == 2 || !nav.Passable[nIdx]) continue;

                    if (d >= 4)
                    {
                        if (!nav.Passable[cy * navW + nx] || !nav.Passable[ny * navW + cx])
                            continue;
                    }

                    if ((!curFull || !nav.FullPassable[nIdx]) &&
                        BattlefieldMap.NavGrid.SegmentCrossesImpassable(fineGrid, nav.CenterPos[cur], nav.CenterPos[nIdx]))
                    {
                        continue;
                    }

                    float cellCost = nav.CostMult[nIdx] + _dangerGrid[nIdx];
                    float candG = _gScore[cur] + _stepLen[d] * cellCost;
                    if (candG < _gScore[nIdx])
                    {
                        _gScore[nIdx] = candG;
                        _parent[nIdx] = cur;
                        _fScore[nIdx] = candG + Heuristic(nx, ny, gxGoal, gyGoal);
                        _state[nIdx] = 1;
                        HeapPush(_heap, _fScore, nIdx);
                    }
                }
            }

            if (!found)
                return map.ComputeWaypoints(from, to);

            var raw = new List<Vector2>(96);
            int trace = goalIdx;
            while (trace >= 0)
            {
                raw.Add(trace == goalIdx ? to : nav.CenterPos[trace]);
                if (trace == startIdx) break;
                trace = _parent[trace];
            }
            raw.Reverse();

            return StringPullSafeWaypoints(fineGrid, _threats, from, to, raw);
        }

        public static bool IsPathEndangered(
            Vector2 currentPos,
            List<Vector2> waypoints,
            Faction courierFaction,
            IReadOnlyList<Squad> allSquads,
            float lookAheadDist = 24f)
        {
            if (waypoints == null || waypoints.Count == 0 || allSquads == null)
                return false;

            CollectThreats(courierFaction, allSquads, _threats);
            if (_threats.Count == 0)
                return false;

            Vector2 prev = currentPos;
            float traveled = 0f;
            for (int i = 0; i < waypoints.Count; i++)
            {
                Vector2 next = waypoints[i];
                float segLen = Vector2.Distance(prev, next);
                Vector2 endPt = next;
                bool stop = false;
                if (traveled + segLen > lookAheadDist && segLen > 0.001f)
                {
                    float remain = lookAheadDist - traveled;
                    endPt = Vector2.Lerp(prev, next, remain / segLen);
                    stop = true;
                }

                // Skip the immediate departure area around a contested squad (still check hard intercept ahead)
                bool skipStartMargin = i == 0 && traveled < 0.01f;
                if (SegmentThreatensCourier(_threats, prev, endPt, skipStartMargin))
                    return true;

                traveled += segLen;
                prev = next;
                if (stop) break;
            }
            return false;
        }

        private static void CollectThreats(Faction courierFaction, IReadOnlyList<Squad> allSquads, List<ThreatCircle> outThreats)
        {
            outThreats.Clear();
            if (allSquads == null) return;

            for (int i = 0; i < allSquads.Count; i++)
            {
                Squad s = allSquads[i];
                if (s == null || s.Faction == courierFaction || !s.IsAlive || s.State == SquadState.Routing)
                    continue;

                float interceptR = s.HitRadius + InterceptMargin;
                outThreats.Add(new ThreatCircle
                {
                    pos = s.Position,
                    interceptRadius = interceptR,
                    hardRadius = interceptR + HardPadding,
                    softRadius = interceptR + SoftPadding
                });
            }
        }

        private static void StampThreatField(List<ThreatCircle> threats, int navW, int navH, float navCell)
        {
            for (int t = 0; t < threats.Count; t++)
            {
                ThreatCircle tc = threats[t];
                int minX = Mathf.Clamp(Mathf.FloorToInt((tc.pos.x - tc.softRadius) / navCell), 0, navW - 1);
                int maxX = Mathf.Clamp(Mathf.CeilToInt((tc.pos.x + tc.softRadius) / navCell), 0, navW - 1);
                int minY = Mathf.Clamp(Mathf.FloorToInt((tc.pos.y - tc.softRadius) / navCell), 0, navH - 1);
                int maxY = Mathf.Clamp(Mathf.CeilToInt((tc.pos.y + tc.softRadius) / navCell), 0, navH - 1);
                float softSq = tc.softRadius * tc.softRadius;

                for (int ny = minY; ny <= maxY; ny++)
                {
                    float wy = (ny + 0.5f) * navCell;
                    float dy = wy - tc.pos.y;
                    int row = ny * navW;
                    for (int nx = minX; nx <= maxX; nx++)
                    {
                        float wx = (nx + 0.5f) * navCell;
                        float dx = wx - tc.pos.x;
                        float dSq = dx * dx + dy * dy;
                        if (dSq > softSq) continue;

                        float d = Mathf.Sqrt(dSq);
                        float cost = EvaluateDangerCost(tc, d);
                        if (cost <= 0f) continue;

                        int idx = row + nx;
                        float sum = _dangerGrid[idx] + cost;
                        _dangerGrid[idx] = sum > MaxCellDanger ? MaxCellDanger : sum;
                    }
                }
            }
        }

        private static float EvaluateDangerCost(ThreatCircle tc, float dist)
        {
            if (dist <= tc.interceptRadius) return 180f;
            if (dist <= tc.hardRadius)
            {
                float t = (dist - tc.interceptRadius) / Mathf.Max(0.01f, tc.hardRadius - tc.interceptRadius);
                return Mathf.Lerp(120f, 22f, t);
            }
            if (dist <= tc.softRadius)
            {
                float t = (dist - tc.hardRadius) / Mathf.Max(0.01f, tc.softRadius - tc.hardRadius);
                return Mathf.Lerp(20f, 0f, t);
            }
            return 0f;
        }

        private static float EvaluatePointDanger(List<ThreatCircle> threats, Vector2 pt)
        {
            float sum = 0f;
            for (int i = 0; i < threats.Count; i++)
            {
                float d = Vector2.Distance(pt, threats[i].pos);
                if (d < threats[i].softRadius)
                    sum += EvaluateDangerCost(threats[i], d);
            }
            return sum > MaxCellDanger ? MaxCellDanger : sum;
        }

        private static float EvaluateSegmentMaxDanger(List<ThreatCircle> threats, Vector2 a, Vector2 b)
        {
            float dist = Vector2.Distance(a, b);
            int steps = Mathf.Max(2, Mathf.CeilToInt(dist / 0.85f));
            float worst = 0f;
            for (int i = 0; i <= steps; i++)
            {
                float t = (float)i / steps;
                Vector2 pt = new Vector2(a.x + (b.x - a.x) * t, a.y + (b.y - a.y) * t);
                float d = EvaluatePointDanger(threats, pt);
                if (d > worst) worst = d;
            }
            return worst;
        }

        private static bool SegmentEntersRadius(List<ThreatCircle> threats, Vector2 a, Vector2 b, float extraPadding)
        {
            float dist = Vector2.Distance(a, b);
            int steps = Mathf.Max(2, Mathf.CeilToInt(dist / 0.75f));
            for (int i = 1; i < steps; i++)
            {
                float t = (float)i / steps;
                Vector2 pt = new Vector2(a.x + (b.x - a.x) * t, a.y + (b.y - a.y) * t);
                for (int k = 0; k < threats.Count; k++)
                {
                    float r = threats[k].interceptRadius + extraPadding;
                    if ((pt - threats[k].pos).sqrMagnitude <= r * r)
                        return true;
                }
            }
            return false;
        }

        private static bool SegmentThreatensCourier(List<ThreatCircle> threats, Vector2 a, Vector2 b, bool skipStartClose)
        {
            float dist = Vector2.Distance(a, b);
            int steps = Mathf.Max(2, Mathf.CeilToInt(dist / 0.8f));
            for (int i = 1; i <= steps; i++)
            {
                float t = (float)i / steps;
                if (skipStartClose && dist * t < 2.2f) continue;

                Vector2 pt = new Vector2(a.x + (b.x - a.x) * t, a.y + (b.y - a.y) * t);
                for (int k = 0; k < threats.Count; k++)
                {
                    float checkR = threats[k].interceptRadius + 2.2f;
                    if ((pt - threats[k].pos).sqrMagnitude <= checkR * checkR)
                        return true;
                }
            }
            return false;
        }

        private static List<Vector2> StringPullSafeWaypoints(
            TerrainInfo[,] fineGrid,
            List<ThreatCircle> threats,
            Vector2 from,
            Vector2 to,
            List<Vector2> raw)
        {
            var result = new List<Vector2>(20);
            Vector2 anchor = from;
            int cursor = 0;

            while (cursor < raw.Count)
            {
                int furthest = -1;
                for (int probe = raw.Count - 1; probe >= cursor; probe--)
                {
                    Vector2 cand = raw[probe];
                    if (BattlefieldMap.NavGrid.SegmentCrossesImpassable(fineGrid, anchor, cand))
                        continue;

                    // Allow pulling straight across only if the shortcut stays at least as safe
                    // as the raw A* detour it replaces.
                    float rawWorst = 0f;
                    for (int k = cursor; k <= probe; k++)
                    {
                        float d = EvaluatePointDanger(threats, raw[k]);
                        if (d > rawWorst) rawWorst = d;
                    }
                    float shortcutWorst = EvaluateSegmentMaxDanger(threats, anchor, cand);
                    if (shortcutWorst <= rawWorst + 1.5f)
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

        private static void EnsureBuffers(int total)
        {
            if (_dangerGrid != null && _dangerGrid.Length == total) return;
            _dangerGrid = new float[total];
            _gScore = new float[total];
            _fScore = new float[total];
            _parent = new int[total];
            _state = new byte[total];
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

        private static int FindNearestPassableCell(BattlefieldMap.NavGrid nav, TerrainInfo[,] fineGrid, Vector2 p, int navW, int navH, float navCell)
        {
            int cx = Mathf.Clamp(Mathf.FloorToInt(p.x / navCell), 0, navW - 1);
            int cy = Mathf.Clamp(Mathf.FloorToInt(p.y / navCell), 0, navH - 1);
            int idx = cy * navW + cx;
            if (nav.Passable[idx] && !BattlefieldMap.NavGrid.SegmentCrossesImpassable(fineGrid, p, nav.CenterPos[idx]))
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
                        if (nx < 0 || nx >= navW || ny < 0 || ny >= navH) continue;
                        int nIdx = ny * navW + nx;
                        if (!nav.Passable[nIdx]) continue;
                        if (BattlefieldMap.NavGrid.SegmentCrossesImpassable(fineGrid, p, nav.CenterPos[nIdx])) continue;
                        float dSq = (nav.CenterPos[nIdx] - p).sqrMagnitude;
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
    }
}
