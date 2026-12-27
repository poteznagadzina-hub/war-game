using System.Collections.Generic;
using UnityEngine;

namespace WarGame
{
    /// <summary>
    /// Manages all active mounted couriers, pathing across crossings, delivery, return reports,
    /// enemy interception, and Fog-of-War visibility of riders.
    /// </summary>
    public class CourierSystem : MonoBehaviour
    {
        public const float BaseCourierSpeed = 16.0f;

        private readonly List<Courier> _activeCouriers = new List<Courier>();
        private readonly Dictionary<int, float> _lastOrderDispatchTimeBySquad = new Dictionary<int, float>();
        private float _lastCooldownNoticeTime = -99f;
        private int _nextCourierId = 1;
        private int _nextOrderId = 1;

        private float _playerSpeedBonusPct;
        private float _enemySpeedBonusPct;

        public int PlayerCouriersSent { get; private set; }
        public int PlayerCouriersDelivered { get; private set; }
        public int PlayerCouriersIntercepted { get; private set; }
        public int EnemyCouriersIntercepted { get; private set; }
        public float LastCooldownBlockedFeedbackTime { get; private set; } = -99f;

        public IReadOnlyList<Courier> ActiveCouriers => _activeCouriers;

        public void SetSpeedBonuses(float playerBonusPct, float enemyBonusPct)
        {
            _playerSpeedBonusPct = Mathf.Max(0f, playerBonusPct);
            _enemySpeedBonusPct = Mathf.Max(0f, enemyBonusPct);
        }

        public float GetCourierSpeed(Faction faction)
        {
            float bonus = faction == Faction.Player ? _playerSpeedBonusPct : _enemySpeedBonusPct;
            return BaseCourierSpeed * (1f + Mathf.Max(0f, bonus));
        }

        public void ResetAll()
        {
            for (int i = 0; i < _activeCouriers.Count; i++)
            {
                if (_activeCouriers[i].VisualRoot != null)
                {
                    Destroy(_activeCouriers[i].VisualRoot);
                }
            }
            _activeCouriers.Clear();
            _lastOrderDispatchTimeBySquad.Clear();
            _lastCooldownNoticeTime = -99f;
            LastCooldownBlockedFeedbackTime = -99f;
            _nextCourierId = 1;
            _nextOrderId = 1;
            _playerSpeedBonusPct = 0f;
            _enemySpeedBonusPct = 0f;
            PlayerCouriersSent = 0;
            PlayerCouriersDelivered = 0;
            PlayerCouriersIntercepted = 0;
            EnemyCouriersIntercepted = 0;
        }

        public int AllocateOrderId() => _nextOrderId++;

        public bool DispatchOrder(Faction faction, Squad commander, Squad targetSquad, SquadOrder order, BattleManager mgr)
        {
            if (commander == null || !commander.IsAlive || commander.State == SquadState.Routing)
                return false;
            if (targetSquad == null || !targetSquad.IsAlive || targetSquad.HasEscapedBorder)
                return false;

            FactionIntel intel = mgr.GetIntel(faction);
            bool hasExistingPending = intel != null && intel.PendingOrders.ContainsKey(targetSquad.SquadId);
            if (!hasExistingPending)
            {
                for (int i = 0; i < _activeCouriers.Count; i++)
                {
                    Courier existing = _activeCouriers[i];
                    if (!existing.IsFinished && existing.Faction == faction &&
                        existing.Type == CourierType.Order && existing.TargetSquadId == targetSquad.SquadId)
                    {
                        hasExistingPending = true;
                        break;
                    }
                }
            }

            float lastTime = _lastOrderDispatchTimeBySquad.TryGetValue(targetSquad.SquadId, out float t) ? t : -99f;
            bool allow = TacticalDisciplineRules.EvaluateCourierDispatch(
                mgr.BattleTime,
                lastTime,
                hasExistingPending,
                faction == Faction.Player ? TacticalDisciplineRules.OrderDispatchCooldownSec : 0f,
                out float remainingCooldown,
                out bool shouldSupersedeExisting);

            if (!allow)
            {
                if (faction == Faction.Player)
                {
                    LastCooldownBlockedFeedbackTime = Time.unscaledTime;
                    commander.TriggerOrderCooldownPulse();
                    if (mgr.BattleTime - _lastCooldownNoticeTime >= 1.5f)
                    {
                        _lastCooldownNoticeTime = mgr.BattleTime;
                        mgr.LogDispatch($"Courier preparing for {targetSquad.SquadName} ({remainingCooldown:0.0}s).", new Color(0.76f, 0.72f, 0.62f));
                    }
                }
                return false;
            }

            // Cap at max 1 pending outgoing order courier per squad by superseding any older in-flight rider.
            if (shouldSupersedeExisting)
            {
                CancelPendingOrderCouriersForSquad(faction, targetSquad.SquadId);
                intel?.ClearAllPendingForSquad(targetSquad.SquadId);
            }

            if (order.orderId <= 0) order.orderId = AllocateOrderId();

            Courier c = new Courier(
                _nextCourierId++,
                faction,
                CourierType.Order,
                targetSquad.SquadId,
                commander.SquadId,
                order,
                commander.Position,
                mgr.BattleTime);

            c.Waypoints.AddRange(CourierSafePathing.ComputeSafeWaypoints(mgr.Map, faction, commander.Position, targetSquad.Position, mgr.Squads));
            c.NextRepathTime = mgr.BattleTime + 0.55f;
            float eta = mgr.BattleTime + EstimatePathLength(commander.Position, c.Waypoints) / GetCourierSpeed(faction);
            c.EstimatedArrivalTime = eta;

            intel?.RegisterPendingOrder(targetSquad.SquadId, order, mgr.BattleTime, eta);
            _lastOrderDispatchTimeBySquad[targetSquad.SquadId] = mgr.BattleTime;

            if (faction == Faction.Player)
            {
                PlayerCouriersSent++;
                string label = FormatOrderLabel(order);
                mgr.LogDispatch($"Courier dispatched to {targetSquad.SquadName} ({label}).", new Color(0.95f, 0.85f, 0.55f));
                mgr.Audio?.PlayCourierDispatch();
            }

            CreateCourierVisual(c);
            _activeCouriers.Add(c);
            return true;
        }

        private void CancelPendingOrderCouriersForSquad(Faction faction, int targetSquadId)
        {
            for (int i = _activeCouriers.Count - 1; i >= 0; i--)
            {
                Courier existing = _activeCouriers[i];
                if (!existing.IsFinished && existing.Faction == faction &&
                    existing.Type == CourierType.Order && existing.TargetSquadId == targetSquadId)
                {
                    existing.IsFinished = true;
                    RemoveAt(i);
                }
            }
        }

        public void DispatchReport(Faction faction, Squad sender, List<SquadReport> bundle, string headline, float battleTime)
        {
            BattleManager mgr = BattleManager.Instance;
            if (mgr == null || sender == null) return;

            Squad commander = mgr.GetCommander(faction);
            if (commander == null || !commander.IsAlive || commander.State == SquadState.Routing)
                return;

            // Avoid duplicate report riders already en route from the same sender
            for (int i = 0; i < _activeCouriers.Count; i++)
            {
                Courier existing = _activeCouriers[i];
                if (!existing.IsFinished && existing.Faction == faction &&
                    existing.Type == CourierType.Report && existing.SenderSquadId == sender.SquadId)
                {
                    existing.ReportPayload = bundle;
                    existing.Headline = headline;
                    return;
                }
            }

            Courier c = new Courier(
                _nextCourierId++,
                faction,
                CourierType.Report,
                commander.SquadId,
                sender.SquadId,
                default,
                sender.Position,
                battleTime);
            c.ReportPayload = bundle;
            c.Headline = headline;
            c.Waypoints.AddRange(CourierSafePathing.ComputeSafeWaypoints(mgr.Map, faction, sender.Position, commander.Position, mgr.Squads));
            c.NextRepathTime = battleTime + 0.55f;
            CreateCourierVisual(c);
            _activeCouriers.Add(c);
        }

        public void Tick(float dt, BattleManager mgr)
        {
            Squad playerCmd = mgr.GetCommander(Faction.Player);

            for (int i = _activeCouriers.Count - 1; i >= 0; i--)
            {
                Courier c = _activeCouriers[i];
                if (c.IsFinished)
                {
                    RemoveAt(i);
                    continue;
                }

                // Update dynamic destination so couriers chase moving squads or Commander
                Squad destSquad = c.Type == CourierType.Order
                    ? mgr.FindSquad(c.TargetSquadId)
                    : mgr.GetCommander(c.Faction);

                if (destSquad == null || (!destSquad.IsAlive && c.Type == CourierType.Report))
                {
                    c.IsFinished = true;
                    RemoveAt(i);
                    continue;
                }

                bool destMoved = c.Waypoints.Count == 0 || Vector2.Distance(c.Waypoints[c.Waypoints.Count - 1], destSquad.Position) > 3.0f;
                bool threatAhead = mgr.BattleTime >= c.NextRepathTime &&
                                   CourierSafePathing.IsPathEndangered(c.Position, c.Waypoints, c.Faction, mgr.Squads);
                if (destMoved || threatAhead)
                {
                    c.Waypoints.Clear();
                    c.Waypoints.AddRange(CourierSafePathing.ComputeSafeWaypoints(mgr.Map, c.Faction, c.Position, destSquad.Position, mgr.Squads));
                    c.NextRepathTime = mgr.BattleTime + 0.55f;
                }

                // Move courier
                if (c.Waypoints.Count > 0)
                {
                    Vector2 goal = c.Waypoints[0];
                    Vector2 delta = goal - c.Position;
                    float dist = delta.magnitude;
                    if (dist <= 0.65f)
                    {
                        c.Waypoints.RemoveAt(0);
                    }
                    else
                    {
                        Vector2 dir = delta / dist;
                        c.HeadingDeg = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
                        float mult = mgr.Map.GetMovementMultiplier(c.Position, c.Position + dir * 0.5f, UnitType.Cavalry, true);
                        float step = GetCourierSpeed(c.Faction) * mult * dt;
                        c.Position = Vector2.MoveTowards(c.Position, goal, step);
                    }
                }

                // Interception check against enemy squads
                Squad interceptor = FindInterceptor(c, mgr);
                if (interceptor != null)
                {
                    HandleInterception(c, interceptor, mgr);
                    c.IsFinished = true;
                    RemoveAt(i);
                    continue;
                }

                // Delivery check
                if (Vector2.Distance(c.Position, destSquad.Position) <= destSquad.HitRadius + 1.0f)
                {
                    HandleDelivery(c, destSquad, mgr);
                    if (c.IsFinished)
                    {
                        RemoveAt(i);
                        continue;
                    }
                }

                UpdateCourierVisual(c, playerCmd, mgr);
            }

            // Check timed-out player pending orders (courier lost outside LoS)
            CheckPendingOrderTimeouts(mgr);
        }

        private Squad FindInterceptor(Courier c, BattleManager mgr)
        {
            for (int i = 0; i < mgr.Squads.Count; i++)
            {
                Squad s = mgr.Squads[i];
                if (s.Faction == c.Faction || !s.IsAlive || s.State == SquadState.Routing || s.HasEscapedBorder) continue;
                if (Vector2.Distance(c.Position, s.Position) <= s.HitRadius + 1.4f)
                {
                    return s;
                }
            }
            return null;
        }

        private void HandleInterception(Courier c, Squad interceptor, BattleManager mgr)
        {
            c.WasIntercepted = true;
            Squad playerCmd = mgr.GetCommander(Faction.Player);
            bool inPlayerLoS = mgr.RevealAll ||
                               (playerCmd != null && playerCmd.IsAlive &&
                                mgr.Map.HasLineOfSight(playerCmd.Position, c.Position, playerCmd.GetEffectiveVisionRange(mgr.Map)));

            if (c.Faction == Faction.Player)
            {
                PlayerCouriersIntercepted++;
                if (inPlayerLoS)
                {
                    mgr.PlayerIntel.ClearPendingOrder(c.TargetSquadId, c.OrderPayload.orderId);
                    mgr.LogDispatch($"ALERT: Your courier was intercepted by {interceptor.SquadName}!", new Color(0.95f, 0.38f, 0.32f));
                    mgr.Audio?.PlayCourierIntercept();
                }
            }
            else
            {
                EnemyCouriersIntercepted++;
                if (inPlayerLoS)
                {
                    mgr.LogDispatch($"{interceptor.SquadName} intercepted an enemy courier!", new Color(0.55f, 0.92f, 0.55f));
                    mgr.Audio?.PlayCourierIntercept();
                }
                else
                {
                    interceptor.PendingCourierNote = $"{interceptor.SquadName} intercepted an enemy courier!";
                }
            }
        }

        private void HandleDelivery(Courier c, Squad destSquad, BattleManager mgr)
        {
            if (c.Type == CourierType.Order)
            {
                if (c.Faction == Faction.Player) PlayerCouriersDelivered++;

                Squad reportSource = destSquad;
                string confirmHeadline = $"{destSquad.SquadName} confirmed {FormatOrderLabel(c.OrderPayload)} order.";

                if (destSquad.IsAlive && destSquad.State != SquadState.Routing)
                {
                    if (c.OrderPayload.orderType == SquadOrderType.Split)
                    {
                        Squad childA = mgr.ExecuteSplitSquad(destSquad);
                        if (childA != null)
                        {
                            reportSource = childA;
                            confirmHeadline = $"{destSquad.SquadName} split into detachments.";
                        }
                        else
                        {
                            confirmHeadline = $"{destSquad.SquadName} could not split.";
                        }
                    }
                    else if (c.OrderPayload.orderType == SquadOrderType.Merge)
                    {
                        Squad mergedOrSelf = mgr.BeginOrCompleteMerge(destSquad, c.OrderPayload.mergePartnerId);
                        if (mergedOrSelf != null)
                        {
                            reportSource = mergedOrSelf;
                            confirmHeadline = mergedOrSelf.SquadId != destSquad.SquadId
                                ? $"{mergedOrSelf.SquadName} reunited!"
                                : $"{destSquad.SquadName} marching to merge.";
                        }
                    }
                    else
                    {
                        destSquad.ApplyOrder(c.OrderPayload, mgr.Map);
                    }
                }

                // Clear pending dashed preview immediately as the squad receives and executes the order,
                // and trigger a brief subtle arrival pulse (no text ETA timers).
                mgr.GetIntel(c.Faction)?.ClearPendingOrder(destSquad.SquadId, c.OrderPayload.orderId);
                if (c.Faction == Faction.Player && destSquad.IsAlive)
                {
                    destSquad.TriggerOrderArrivalPulse();
                }

                // Flip courier into a returning Report courier carrying fresh intel
                Squad commander = mgr.GetCommander(c.Faction);
                if (commander != null && commander.IsAlive && commander.State != SquadState.Routing && reportSource != null)
                {
                    c.Type = CourierType.Report;
                    c.SenderSquadId = reportSource.SquadId;
                    c.ReportPayload = reportSource.GatherReportBundle(mgr);
                    c.Headline = reportSource.IsAlive
                        ? confirmHeadline
                        : $"Report: {reportSource.SquadName} has been destroyed!";
                    c.Waypoints.Clear();
                    c.Waypoints.AddRange(CourierSafePathing.ComputeSafeWaypoints(mgr.Map, c.Faction, c.Position, commander.Position, mgr.Squads));
                    c.NextRepathTime = mgr.BattleTime + 0.55f;
                    UpdateCourierSpriteStyle(c);
                }
                else
                {
                    c.IsFinished = true;
                }
            }
            else
            {
                FactionIntel intel = mgr.GetIntel(c.Faction);
                intel.MergeReportBundle(c.ReportPayload, mgr.BattleTime);
                intel.ClearAllPendingForSquad(c.SenderSquadId);

                if (c.Faction == Faction.Player && !string.IsNullOrEmpty(c.Headline))
                {
                    mgr.LogDispatch(c.Headline, new Color(0.84f, 0.90f, 0.78f));
                }
                c.IsFinished = true;
            }
        }

        private static string FormatOrderLabel(SquadOrder order)
        {
            switch (order.orderType)
            {
                case SquadOrderType.Split: return "Split order";
                case SquadOrderType.Merge: return "Merge order";
                case SquadOrderType.SearchAndDestroy: return "Search & Destroy";
                case SquadOrderType.AreaProtection: return "Area Protection";
                default:
                    return order.customWaypoints != null && order.customWaypoints.Length > 1
                        ? $"Custom route ({order.stance})"
                        : $"{order.stance}";
            }
        }

        private void CheckPendingOrderTimeouts(BattleManager mgr)
        {
            foreach (var kvp in mgr.PlayerIntel.PendingOrders)
            {
                PendingOrderInfo info = kvp.Value;
                if (!info.timedOut && mgr.BattleTime > info.estimatedArrivalTime + 20f)
                {
                    info.timedOut = true;
                    Squad target = mgr.FindSquad(info.targetSquadId);
                    string name = target != null ? target.SquadName : $"Squad #{info.targetSquadId}";
                    mgr.LogDispatch($"No reply from courier sent to {name} — rider may be lost.", new Color(0.95f, 0.65f, 0.35f));
                }
            }
        }

        private static float EstimatePathLength(Vector2 start, List<Vector2> waypoints)
        {
            float sum = 0f;
            Vector2 prev = start;
            for (int i = 0; i < waypoints.Count; i++)
            {
                sum += Vector2.Distance(prev, waypoints[i]);
                prev = waypoints[i];
            }
            return sum;
        }

        private void CreateCourierVisual(Courier c)
        {
            GameObject go = new GameObject($"Courier_{c.CourierId}");
            go.transform.SetParent(transform, false);
            go.transform.position = new Vector3(c.Position.x, c.Position.y, -0.3f);
            go.transform.localScale = new Vector3(0.95f, 0.95f, 1f);

            SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = ProceduralArt.GetCourierDotSprite();
            sr.sortingOrder = 26;

            c.VisualRoot = go;
            c.IconRenderer = sr;
            UpdateCourierSpriteStyle(c);
        }

        private static void UpdateCourierSpriteStyle(Courier c)
        {
            if (c.IconRenderer == null) return;
            if (c.Faction == Faction.Player)
            {
                c.IconRenderer.color = c.Type == CourierType.Order
                    ? new Color(1.00f, 0.88f, 0.28f, 1f)
                    : new Color(0.45f, 0.94f, 1.00f, 1f);
            }
            else
            {
                c.IconRenderer.color = new Color(0.98f, 0.34f, 0.28f, 1f);
            }
        }

        private static void UpdateCourierVisual(Courier c, Squad playerCmd, BattleManager mgr)
        {
            if (c.VisualRoot == null) return;
            c.VisualRoot.transform.position = new Vector3(c.Position.x, c.Position.y, -0.3f);
            c.VisualRoot.transform.rotation = Quaternion.identity;

            bool inCmdLoS = mgr.RevealAll ||
                            (playerCmd != null && playerCmd.IsAlive &&
                             mgr.Map.HasLineOfSight(playerCmd.Position, c.Position, playerCmd.GetEffectiveVisionRange(mgr.Map)));

            // Always show player outgoing Order courier dot so the player tracks their click moving from HQ to target.
            bool show = inCmdLoS || (c.Faction == Faction.Player && c.Type == CourierType.Order);
            c.VisualRoot.SetActive(show);
        }

        private void RemoveAt(int idx)
        {
            Courier c = _activeCouriers[idx];
            if (c.VisualRoot != null)
            {
                Destroy(c.VisualRoot);
            }
            _activeCouriers.RemoveAt(idx);
        }
    }
}
