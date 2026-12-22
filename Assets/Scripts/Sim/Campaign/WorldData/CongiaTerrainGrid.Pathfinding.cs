using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
#if UNITY_5_3_OR_NEWER
using UnityEngine;
#endif

namespace WarGame.Campaign
{
    public sealed partial class CongiaTerrainGrid
    {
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

    }
}
