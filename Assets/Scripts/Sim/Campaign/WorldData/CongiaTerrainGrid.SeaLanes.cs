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
