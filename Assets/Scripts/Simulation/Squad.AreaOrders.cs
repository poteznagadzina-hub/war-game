using System.Collections.Generic;
using UnityEngine;

namespace WarGame
{
    public partial class Squad
    {
        public AreaOrderPhase ActiveAreaPhase { get; private set; } = AreaOrderPhase.None;
        public Vector2 AreaReturnPosition { get; private set; }
        public Vector2 AreaGuardAnchor { get; private set; }

        public bool HasAreaOrder =>
            HasActiveOrder &&
            (ActiveOrder.orderType == SquadOrderType.SearchAndDestroy || ActiveOrder.orderType == SquadOrderType.AreaProtection) &&
            ActiveAreaPhase != AreaOrderPhase.None;

        private readonly List<Vector2> _areaPatrolPoints = new List<Vector2>(8);
        private int _areaPatrolIndex;
        private float _areaClearSettleTimer;
        private int _areaEngagedEnemyId = -1;

        public string GetAreaOrderStatusLabel()
        {
            if (!HasAreaOrder) return "";
            if (ActiveOrder.orderType == SquadOrderType.SearchAndDestroy)
            {
                switch (ActiveAreaPhase)
                {
                    case AreaOrderPhase.TransitToArea: return "S&D: Moving";
                    case AreaOrderPhase.ActiveInArea: return _areaEngagedEnemyId >= 0 ? "S&D: Fighting" : "S&D: Searching";
                    case AreaOrderPhase.Returning: return "S&D: Returning";
                }
            }
            else if (ActiveOrder.orderType == SquadOrderType.AreaProtection)
            {
                switch (ActiveAreaPhase)
                {
                    case AreaOrderPhase.TransitToArea: return "Protect: Moving";
                    case AreaOrderPhase.ActiveInArea: return _areaEngagedEnemyId >= 0 ? "Protect: Intercepting" : "Protect: Guarding";
                }
            }
            return "";
        }

        private void ClearAreaOrderState()
        {
            ActiveAreaPhase = AreaOrderPhase.None;
            _areaPatrolPoints.Clear();
            _areaPatrolIndex = 0;
            _areaClearSettleTimer = 0f;
            _areaEngagedEnemyId = -1;
        }

        private bool InitializeAreaOrder(SquadOrder order, BattlefieldMap map)
        {
            if (order.orderType != SquadOrderType.SearchAndDestroy && order.orderType != SquadOrderType.AreaProtection)
            {
                ClearAreaOrderState();
                return false;
            }

            ClearAreaOrderState();

            Vector2 center = order.areaCenter;
            float radius = order.areaRadius;
            if (order.areaVertices != null && order.areaVertices.Length >= 3)
            {
                if (radius <= 0.1f)
                {
                    center = ComputePolygonCentroid(order.areaVertices);
                    radius = ComputePolygonRadius(order.areaVertices, center);
                }
                order.areaCenter = center;
                order.areaRadius = radius;
                ActiveOrder = order;
            }

            Vector2 desiredAnchor = order.destination.sqrMagnitude > 0.01f ? order.destination : center;
            AreaReturnPosition = Position;
            AreaGuardAnchor = map != null ? map.ClampToMapAndPassable(desiredAnchor, center) : desiredAnchor;
            ActiveStance = order.orderType == SquadOrderType.SearchAndDestroy ? OrderStance.Advance : OrderStance.Hold;
            TargetEnemyId = -1;

            if (order.orderType == SquadOrderType.SearchAndDestroy)
            {
                BuildAreaPatrolPoints(order.areaVertices, center, radius, AreaGuardAnchor, map, _areaPatrolPoints);
            }

            if (IsPointInArea(Position, order.areaVertices, center, radius, 1.0f))
            {
                ActiveAreaPhase = AreaOrderPhase.ActiveInArea;
            }
            else
            {
                ActiveAreaPhase = AreaOrderPhase.TransitToArea;
                if (map != null)
                    Waypoints.AddRange(map.ComputeWaypoints(Position, AreaGuardAnchor));
                else
                    Waypoints.Add(AreaGuardAnchor);
            }

            return true;
        }

        private Squad UpdateAreaOrderAndPickTarget(float dt, BattleManager mgr)
        {
            BattlefieldMap map = mgr.Map;
            SquadOrder order = ActiveOrder;
            if (order.orderType == SquadOrderType.SearchAndDestroy)
            {
                return TickSearchAndDestroy(dt, mgr, map, order);
            }
            if (order.orderType == SquadOrderType.AreaProtection)
            {
                return TickAreaProtection(mgr, map, order);
            }
            ClearAreaOrderState();
            return null;
        }

        private Squad TickSearchAndDestroy(float dt, BattleManager mgr, BattlefieldMap map, SquadOrder order)
        {
            if (ActiveAreaPhase == AreaOrderPhase.TransitToArea)
            {
                bool entered = IsPointInArea(Position, order.areaVertices, order.areaCenter, order.areaRadius, 1.0f);
                Squad earlyEnemy = FindEnemyInArea(mgr, map, order, margin: 1.0f, requireLoSOrClose: true);
                if (entered || earlyEnemy != null || Waypoints.Count == 0)
                {
                    ActiveAreaPhase = AreaOrderPhase.ActiveInArea;
                    Waypoints.Clear();
                    ResetWaypointProgress();
                }
                else
                {
                    return null;
                }
            }

            if (ActiveAreaPhase == AreaOrderPhase.ActiveInArea)
            {
                Squad target = ValidateEngagedAreaEnemy(mgr, order, leashMargin: 6.5f);
                if (target == null)
                {
                    target = FindEnemyInArea(mgr, map, order, margin: 1.5f, requireLoSOrClose: true);
                }

                if (target != null)
                {
                    _areaEngagedEnemyId = target.SquadId;
                    _areaClearSettleTimer = 0f;
                    return target;
                }

                if (_areaEngagedEnemyId >= 0)
                {
                    _areaEngagedEnemyId = -1;
                    Waypoints.Clear();
                    ResetWaypointProgress();
                }
                if (Waypoints.Count == 0)
                {
                    while (_areaPatrolIndex < _areaPatrolPoints.Count)
                    {
                        Vector2 wp = _areaPatrolPoints[_areaPatrolIndex++];
                        if (Vector2.Distance(Position, wp) > 1.6f)
                        {
                            if (map != null)
                                Waypoints.AddRange(map.ComputeWaypoints(Position, wp));
                            else
                                Waypoints.Add(wp);
                            ResetWaypointProgress();
                            return null;
                        }
                    }

                    _areaClearSettleTimer += dt;
                    if (_areaClearSettleTimer >= 1.5f)
                    {
                        ActiveAreaPhase = AreaOrderPhase.Returning;
                        ActiveStance = OrderStance.Hold;
                        TargetEnemyId = -1;
                        Waypoints.Clear();
                        if (map != null)
                            Waypoints.AddRange(map.ComputeWaypoints(Position, AreaReturnPosition));
                        else
                            Waypoints.Add(AreaReturnPosition);
                        ResetWaypointProgress();

                        if (Faction == Faction.Player && !InOwnCommanderLoS)
                        {
                            TrySendUrgentReport(mgr, $"{SquadName} cleared the area; returning.");
                        }
                    }
                }
                return null;
            }

            if (ActiveAreaPhase == AreaOrderPhase.Returning)
            {
                if (Waypoints.Count == 0 || Vector2.Distance(Position, AreaReturnPosition) <= 1.8f)
                {
                    ClearAreaOrderState();
                    HasActiveOrder = false;
                    ActiveStance = OrderStance.Hold;
                    Waypoints.Clear();
                    ResetWaypointProgress();

                    if (Faction == Faction.Player)
                    {
                        if (InOwnCommanderLoS || Archetype.unitType == UnitType.Commander)
                            mgr.LogDispatch($"{SquadName} completed Search & Destroy and returned.", new Color(0.75f, 0.92f, 0.72f));
                        else
                            TrySendUrgentReport(mgr, $"{SquadName} returned from Search & Destroy.");
                    }
                }
                return null;
            }

            return null;
        }

        private Squad TickAreaProtection(BattleManager mgr, BattlefieldMap map, SquadOrder order)
        {
            if (ActiveAreaPhase == AreaOrderPhase.TransitToArea)
            {
                bool entered = IsPointInArea(Position, order.areaVertices, order.areaCenter, order.areaRadius, 0.5f);
                Squad invader = FindEnemyInArea(mgr, map, order, margin: 1.5f, requireLoSOrClose: false);
                if (entered || invader != null || Waypoints.Count == 0)
                {
                    ActiveAreaPhase = AreaOrderPhase.ActiveInArea;
                    Waypoints.Clear();
                    ResetWaypointProgress();
                }
                else
                {
                    return null;
                }
            }

            if (ActiveAreaPhase == AreaOrderPhase.ActiveInArea)
            {
                Squad target = ValidateEngagedAreaEnemy(mgr, order, leashMargin: 3.0f);
                if (target == null)
                {
                    target = FindEnemyInArea(mgr, map, order, margin: 1.5f, requireLoSOrClose: false);
                }

                if (target != null)
                {
                    _areaEngagedEnemyId = target.SquadId;
                    return target;
                }

                if (_areaEngagedEnemyId >= 0)
                {
                    _areaEngagedEnemyId = -1;
                    Waypoints.Clear();
                    ResetWaypointProgress();
                }
                if (Waypoints.Count == 0 && Vector2.Distance(Position, AreaGuardAnchor) > 2.2f)
                {
                    if (map != null)
                        Waypoints.AddRange(map.ComputeWaypoints(Position, AreaGuardAnchor));
                    else
                        Waypoints.Add(AreaGuardAnchor);
                    ResetWaypointProgress();
                }
                return null;
            }

            return null;
        }

        private Squad ValidateEngagedAreaEnemy(BattleManager mgr, SquadOrder order, float leashMargin)
        {
            if (_areaEngagedEnemyId < 0) return null;
            Squad enemy = mgr.FindSquad(_areaEngagedEnemyId);
            if (enemy == null || !enemy.IsAlive || enemy.State == SquadState.Routing || enemy.Faction == Faction)
                return null;
            if (!IsPointInArea(enemy.Position, order.areaVertices, order.areaCenter, order.areaRadius, leashMargin))
                return null;
            return enemy;
        }

        private Squad FindEnemyInArea(BattleManager mgr, BattlefieldMap map, SquadOrder order, float margin, bool requireLoSOrClose)
        {
            float vision = GetEffectiveVisionRange(map);
            Squad best = null;
            float bestDist = float.MaxValue;

            for (int i = 0; i < mgr.Squads.Count; i++)
            {
                Squad enemy = mgr.Squads[i];
                if (enemy.Faction == Faction || !enemy.IsAlive || enemy.State == SquadState.Routing)
                    continue;
                if (!IsPointInArea(enemy.Position, order.areaVertices, order.areaCenter, order.areaRadius, margin))
                    continue;

                float d = Vector2.Distance(Position, enemy.Position);
                if (requireLoSOrClose && d > 10.5f)
                {
                    if (d > vision || (map != null && !map.HasLineOfSight(Position, enemy.Position, vision)))
                        continue;
                }

                if (d < bestDist)
                {
                    bestDist = d;
                    best = enemy;
                }
            }
            return best;
        }

        private static void BuildAreaPatrolPoints(
            Vector2[] poly,
            Vector2 center,
            float radius,
            Vector2 anchor,
            BattlefieldMap map,
            List<Vector2> outPoints)
        {
            outPoints.Clear();
            var candidates = new List<Vector2>(9);

            float minX = center.x - radius;
            float maxX = center.x + radius;
            float minY = center.y - radius;
            float maxY = center.y + radius;
            if (poly != null && poly.Length >= 3)
            {
                minX = maxX = poly[0].x;
                minY = maxY = poly[0].y;
                for (int i = 1; i < poly.Length; i++)
                {
                    if (poly[i].x < minX) minX = poly[i].x;
                    if (poly[i].x > maxX) maxX = poly[i].x;
                    if (poly[i].y < minY) minY = poly[i].y;
                    if (poly[i].y > maxY) maxY = poly[i].y;
                }
            }

            float w = maxX - minX;
            float h = maxY - minY;
            int gridN = Mathf.Max(w, h) >= 16f ? 3 : 2;
            for (int gx = 0; gx < gridN; gx++)
            {
                float tx = (gx + 0.5f) / gridN;
                float px = Mathf.Lerp(minX, maxX, tx);
                for (int gy = 0; gy < gridN; gy++)
                {
                    float ty = (gy + 0.5f) / gridN;
                    float py = Mathf.Lerp(minY, maxY, ty);
                    Vector2 pt = new Vector2(px, py);
                    if (!IsPointInArea(pt, poly, center, radius, 0.25f)) continue;
                    if (map != null && !map.IsPassable(pt)) continue;
                    candidates.Add(pt);
                }
            }

            outPoints.Add(anchor);
            Vector2 cur = anchor;
            while (candidates.Count > 0 && outPoints.Count < 7)
            {
                int bestIdx = -1;
                float bestDist = float.MaxValue;
                for (int i = 0; i < candidates.Count; i++)
                {
                    float d = Vector2.Distance(cur, candidates[i]);
                    if (d < bestDist)
                    {
                        bestDist = d;
                        bestIdx = i;
                    }
                }
                if (bestIdx < 0) break;
                Vector2 picked = candidates[bestIdx];
                candidates.RemoveAt(bestIdx);
                if (Vector2.Distance(cur, picked) >= 3.0f)
                {
                    outPoints.Add(picked);
                    cur = picked;
                }
            }
        }

        public static bool IsPointInArea(Vector2 pt, Vector2[] poly, Vector2 center, float radius, float margin = 0f)
        {
            if (poly != null && poly.Length >= 3)
            {
                if (IsPointInPolygon(pt, poly)) return true;
                if (margin > 0.001f && DistanceToPolygonEdge(pt, poly) <= margin) return true;
                return false;
            }
            return Vector2.Distance(pt, center) <= radius + margin;
        }

        public static bool IsPointInPolygon(Vector2 pt, Vector2[] poly)
        {
            if (poly == null || poly.Length < 3) return false;
            bool inside = false;
            int n = poly.Length;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                Vector2 a = poly[i];
                Vector2 b = poly[j];
                bool intersect = ((a.y > pt.y) != (b.y > pt.y)) &&
                                 (pt.x < (b.x - a.x) * (pt.y - a.y) / ((b.y - a.y) + 1e-6f) + a.x);
                if (intersect) inside = !inside;
            }
            return inside;
        }

        private static float DistanceToPolygonEdge(Vector2 pt, Vector2[] poly)
        {
            float minDist = float.MaxValue;
            int n = poly.Length;
            for (int i = 0; i < n; i++)
            {
                Vector2 a = poly[i];
                Vector2 b = poly[(i + 1) % n];
                Vector2 ab = b - a;
                float lenSq = ab.sqrMagnitude;
                float t = lenSq > 1e-6f ? Mathf.Clamp01(Vector2.Dot(pt - a, ab) / lenSq) : 0f;
                float d = Vector2.Distance(pt, a + ab * t);
                if (d < minDist) minDist = d;
            }
            return minDist;
        }

        public static Vector2 ComputePolygonCentroid(Vector2[] poly)
        {
            if (poly == null || poly.Length == 0) return Vector2.zero;
            Vector2 sum = Vector2.zero;
            for (int i = 0; i < poly.Length; i++) sum += poly[i];
            return sum / poly.Length;
        }

        public static float ComputePolygonRadius(Vector2[] poly, Vector2 center)
        {
            if (poly == null || poly.Length == 0) return 0f;
            float maxDist = 0f;
            for (int i = 0; i < poly.Length; i++)
            {
                float d = Vector2.Distance(center, poly[i]);
                if (d > maxDist) maxDist = d;
            }
            return maxDist;
        }
    }
}
