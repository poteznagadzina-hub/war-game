using System.Collections.Generic;
using UnityEngine;

namespace WarGame
{
    /// <summary>
    /// Symmetrical, map-adaptive Enemy Commander AI: observes ONLY EnemyIntel
    /// (Commander LoS + returning Enemy couriers) and issues orders ONLY through
    /// physical interceptable couriers from the Enemy Commander.
    /// Executes multi-phase strategy: recon & objective seize, anti-camping push,
    /// hammer-and-anvil cavalry flanks, polearm anti-cavalry screening, and gear targeting.
    /// </summary>
    public class EnemyCommanderAI : MonoBehaviour
    {
        public TacticalMapAnalysis Analysis { get; private set; }

        private float _thinkTimer;
        private readonly Dictionary<int, float> _lastOrderTimes = new Dictionary<int, float>();
        private readonly List<SquadReport> _tempEnemies = new List<SquadReport>();
        private readonly List<SquadReport> _tempFriendlies = new List<SquadReport>();

        public void ResetAI(BattlefieldMap map = null)
        {
            _thinkTimer = 0.8f;
            _lastOrderTimes.Clear();
            Analysis = map != null ? TacticalMapAnalysis.Analyze(map) : null;
        }

        public void Tick(float dt, BattleManager mgr)
        {
            if (Analysis == null && mgr.Map != null)
            {
                Analysis = TacticalMapAnalysis.Analyze(mgr.Map);
            }

            _thinkTimer -= dt;
            if (_thinkTimer > 0f) return;
            _thinkTimer = 1.4f;

            Squad enemyCmd = mgr.GetCommander(Faction.Enemy);
            if (enemyCmd == null || !enemyCmd.IsAlive || enemyCmd.State == SquadState.Routing)
                return;

            FactionIntel intel = mgr.EnemyIntel;
            _tempEnemies.Clear();
            foreach (var kvp in intel.EnemyReports)
            {
                if (kvp.Value.isAlive) _tempEnemies.Add(kvp.Value);
            }

            _tempFriendlies.Clear();
            foreach (var kvp in intel.FriendlyReports)
            {
                if (kvp.Value.isAlive) _tempFriendlies.Add(kvp.Value);
            }

            // 1. Dynamically position Enemy Commander behind friendly line / on high ground
            ManageEnemyCommander(enemyCmd, mgr);

            // 2. Spot any Player courier within Enemy Commander's LoS
            Vector2? spottedCourierPos = FindSpottedPlayerCourier(enemyCmd, mgr);

            // 3. Compute battlefront situation purely from EnemyIntel
            Vector2 enemyCentroid = ComputeEnemyCentroid();
            bool hasEnemyContact = _tempEnemies.Count > 0;
            bool antiCampPush = !hasEnemyContact && mgr.BattleTime >= 22f;

            // 4. Issue courier orders per combat squad
            int infIdx = 0;
            int rngIdx = 0;
            int cavIdx = 0;

            for (int i = 0; i < _tempFriendlies.Count; i++)
            {
                SquadReport fr = _tempFriendlies[i];
                if (fr.unitType == UnitType.Commander) continue;
                if (fr.state == SquadState.Routing) continue;

                int roleIdx = fr.unitType == UnitType.Infantry ? infIdx++
                            : fr.unitType == UnitType.Archers ? rngIdx++
                            : cavIdx++;

                if (_lastOrderTimes.TryGetValue(fr.squadId, out float lastSent) && mgr.BattleTime - lastSent < 6.5f)
                    continue;

                if (intel.PendingOrders.ContainsKey(fr.squadId))
                    continue;

                Squad realSquad = mgr.FindSquad(fr.squadId);
                if (realSquad == null || !realSquad.IsAlive) continue;

                SquadOrder? desired = DecideOrderForSquad(
                    fr, roleIdx, enemyCmd, spottedCourierPos, enemyCentroid, hasEnemyContact, antiCampPush, mgr);

                if (desired.HasValue)
                {
                    if (mgr.Couriers.DispatchOrder(Faction.Enemy, enemyCmd, realSquad, desired.Value, mgr))
                    {
                        _lastOrderTimes[fr.squadId] = mgr.BattleTime;
                    }
                }
            }
        }

        private void ManageEnemyCommander(Squad cmd, BattleManager mgr)
        {
            Vector2 fallbackOverlook = Analysis != null
                ? Analysis.BestCommanderOverlook
                : mgr.Map.ClampToMapAndPassable(mgr.Map.Layout.EastOverlook, cmd.Position);

            SquadReport closestThreat = FindClosestEnemyReport(cmd.Position);
            if (closestThreat != null && Vector2.Distance(cmd.Position, closestThreat.position) < 14f)
            {
                Vector2 away = (cmd.Position - closestThreat.position).normalized;
                if (away.sqrMagnitude < 0.01f) away = Vector2.right;
                Vector2 retreatPos = mgr.Map.ClampToMapAndPassable(cmd.Position + away * 12f, fallbackOverlook);
                cmd.ApplyOrder(new SquadOrder
                {
                    orderId = mgr.Couriers.AllocateOrderId(),
                    destination = retreatPos,
                    targetFacingDeg = 180f,
                    hasCustomFacing = true,
                    stance = OrderStance.Hold,
                    targetEnemyId = -1
                }, mgr.Map);
                return;
            }

            // Shadow 14u behind average friendly Infantry position to maintain aura & shorten couriers
            Vector2 desired = fallbackOverlook;
            Vector2 infSum = Vector2.zero;
            int infCount = 0;
            for (int i = 0; i < _tempFriendlies.Count; i++)
            {
                if (_tempFriendlies[i].unitType == UnitType.Infantry)
                {
                    infSum += _tempFriendlies[i].position;
                    infCount++;
                }
            }

            if (infCount > 0)
            {
                Vector2 infCenter = infSum / infCount;
                Vector2 shadow = new Vector2(
                    Mathf.Clamp(infCenter.x + 14.5f, 52f, 90f),
                    Mathf.Clamp(infCenter.y, 10f, 54f));
                // Bias toward EastOverlook if nearby for extra hill LoS
                if (Vector2.Distance(shadow, fallbackOverlook) < 16f)
                    desired = Vector2.Lerp(shadow, fallbackOverlook, 0.55f);
                else
                    desired = shadow;
                desired = mgr.Map.ClampToMapAndPassable(desired, cmd.Position);
            }

            if (Vector2.Distance(cmd.Position, desired) > 5f)
            {
                cmd.ApplyOrder(new SquadOrder
                {
                    orderId = mgr.Couriers.AllocateOrderId(),
                    destination = desired,
                    targetFacingDeg = 180f,
                    hasCustomFacing = true,
                    stance = OrderStance.Hold,
                    targetEnemyId = -1
                }, mgr.Map);
            }
        }

        private SquadOrder? DecideOrderForSquad(SquadReport fr, int roleIdx, Squad enemyCmd,
            Vector2? spottedCourierPos, Vector2 enemyCentroid, bool hasContact, bool antiCampPush, BattleManager mgr)
        {
            // 1. Rally cycling: pull exhausted squads back to Commander aura, resume once >= 55% Org
            if (fr.org < fr.maxOrg * 0.28f && fr.stance != OrderStance.Retreat)
            {
                Vector2 rallyPos = Vector2.Lerp(fr.position, enemyCmd.Position, 0.65f);
                return MakeOrder(mgr, mgr.Map.ClampToMapAndPassable(rallyPos, enemyCmd.Position),
                    180f, true, OrderStance.Retreat, -1);
            }
            if (fr.stance == OrderStance.Retreat && fr.org < fr.maxOrg * 0.55f)
            {
                return null;
            }

            SquadReport nearestEnemy = FindClosestEnemyReport(fr.position);

            if (fr.unitType == UnitType.Cavalry)
            {
                return DecideCavalryOrder(fr, roleIdx, spottedCourierPos, nearestEnemy, hasContact, antiCampPush, mgr);
            }
            if (fr.unitType == UnitType.Archers)
            {
                return DecideArcherOrder(fr, roleIdx, enemyCmd, nearestEnemy, enemyCentroid, hasContact, antiCampPush, mgr);
            }
            return DecideInfantryOrder(fr, roleIdx, nearestEnemy, enemyCentroid, hasContact, antiCampPush, mgr);
        }

        private SquadOrder? DecideCavalryOrder(SquadReport fr, int roleIdx, Vector2? spottedCourierPos,
            SquadReport nearestEnemy, bool hasContact, bool antiCampPush, BattleManager mgr)
        {
            // Priority 1: Hunt any Player courier spotted by Enemy Commander
            if (spottedCourierPos.HasValue && Vector2.Distance(fr.position, spottedCourierPos.Value) < 36f)
            {
                return MakeOrder(mgr, mgr.Map.ClampToMapAndPassable(spottedCourierPos.Value, fr.position),
                    180f, false, OrderStance.Advance, -1);
            }

            float mw = BattlefieldMap.MapWidth;
            float mh = BattlefieldMap.MapHeight;
            float flankY = Analysis != null ? Analysis.PreferredFlankY : mh * 0.78f;

            // Priority 2: Scout forward during opening or push past anti-camping timer
            if (!hasContact)
            {
                Vector2 scoutTarget;
                if (antiCampPush)
                {
                    scoutTarget = roleIdx == 0
                        ? new Vector2(mw * 0.26f, flankY)
                        : new Vector2(mw * 0.30f, mh - flankY);
                }
                else
                {
                    // First cavalry scouts forward toward open flank / objective; second stages on opposite wing
                    scoutTarget = roleIdx == 0
                        ? new Vector2(mw * 0.46f, flankY)
                        : new Vector2(mw * 0.56f, mh - flankY);
                }
                scoutTarget = mgr.Map.FindOpenGround(scoutTarget, 5f);
                if (Vector2.Distance(fr.position, scoutTarget) > 5f && (fr.state == SquadState.Idle || antiCampPush))
                {
                    return MakeOrder(mgr, scoutTarget, 180f, false, OrderStance.Advance, -1);
                }
                return null;
            }

            // Priority 3: Strike exposed Player Archers or Commander (preferring non-forest flank route)
            SquadReport priority = FindBestCavalryTarget(fr.position);
            if (priority != null)
            {
                // Avoid diving head-first into dense forest if target is hiding deep inside woods
                TerrainType targetTerr = mgr.Map.GetTerrain(priority.position);
                if (targetTerr == TerrainType.Forest && fr.weapon != WeaponType.HorseBow)
                {
                    Vector2 edge = mgr.Map.FindOpenGround(priority.position, 6f);
                    if (Vector2.Distance(fr.position, edge) > 4.5f)
                        return MakeOrder(mgr, edge, 180f, false, OrderStance.Advance, -1);
                }

                // Hammer-and-anvil: if target is engaged Infantry, swing to its flank/rear first!
                if (priority.unitType == UnitType.Infantry && priority.state == SquadState.Engaged &&
                    Vector2.Distance(fr.position, priority.position) > 8.5f && mgr.Map.Layout != null)
                {
                    Vector2 flankPt = TacticalMapAnalysis.ComputeFlankApproach(
                        fr.position, priority.position, priority.headingDeg, flankY, mgr.Map.Layout);
                    if (Vector2.Distance(fr.position, flankPt) > 4f)
                    {
                        return MakeOrder(mgr, flankPt, 180f, false, OrderStance.Advance, priority.squadId);
                    }
                }

                if (Vector2.Distance(fr.position, priority.position) > 3.5f)
                {
                    return MakeOrder(mgr, priority.position, 180f, false, OrderStance.Advance, priority.squadId);
                }
            }

            if (nearestEnemy != null && Vector2.Distance(fr.position, nearestEnemy.position) > 4f)
            {
                return MakeOrder(mgr, nearestEnemy.position, 180f, false, OrderStance.Advance, nearestEnemy.squadId);
            }

            return null;
        }

        private SquadOrder? DecideArcherOrder(SquadReport fr, int roleIdx, Squad enemyCmd,
            SquadReport nearestEnemy, Vector2 enemyCentroid, bool hasContact, bool antiCampPush, BattleManager mgr)
        {
            // Kite backward if enemy melee threat closes within 10.5u
            if (nearestEnemy != null && Vector2.Distance(fr.position, nearestEnemy.position) < 10.5f)
            {
                Vector2 away = (fr.position - nearestEnemy.position).normalized;
                if (away.sqrMagnitude < 0.01f) away = Vector2.right;
                Vector2 kitePos = mgr.Map.ClampToMapAndPassable(
                    Vector2.Lerp(fr.position + away * 12f, enemyCmd.Position, 0.30f), enemyCmd.Position);
                return MakeOrder(mgr, kitePos, 180f, true, OrderStance.Hold, -1);
            }

            // Crossbows target heavy-armored threats when within comfortable engagement range
            if (hasContact && fr.weapon == WeaponType.Crossbow)
            {
                SquadReport heavy = FindHeavyArmorTarget(fr.position, 26f);
                if (heavy != null && Vector2.Distance(fr.position, heavy.position) > 16.5f)
                {
                    Vector2 fireSpot = Vector2.Lerp(heavy.position, fr.position, 15f / Mathf.Max(1f, Vector2.Distance(fr.position, heavy.position)));
                    fireSpot = mgr.Map.ClampToMapAndPassable(fireSpot, fr.position);
                    if (Vector2.Distance(fr.position, fireSpot) > 4.5f)
                        return MakeOrder(mgr, fireSpot, FaceTowards(fireSpot, heavy.position), true, OrderStance.Hold, -1);
                }
            }

            // Position on BestArcherHighGround or support behind PrimaryObjective / enemy centroid
            Vector2 baseHigh = Analysis != null ? Analysis.BestArcherHighGround : new Vector2(BattlefieldMap.MapWidth * 0.64f, BattlefieldMap.MapHeight * 0.56f);
            float ySpread = roleIdx == 0 ? 4.5f : -4.5f;
            Vector2 desired = baseHigh + new Vector2(0f, ySpread);

            float mw = BattlefieldMap.MapWidth;
            float mh = BattlefieldMap.MapHeight;
            if (hasContact && Vector2.Distance(desired, enemyCentroid) > 28f)
            {
                // Advance fire line forward to support engaged frontline
                desired = new Vector2(
                    Mathf.Clamp(enemyCentroid.x + 17f, mw * 0.44f, mw * 0.76f),
                    Mathf.Clamp(enemyCentroid.y + ySpread * 1.3f, mh * 0.15f, mh * 0.85f));
            }
            else if (antiCampPush)
            {
                Vector2 prim = Analysis != null ? Analysis.PrimaryObjective : new Vector2(mw * 0.50f, mh * 0.50f);
                desired = new Vector2(Mathf.Clamp(prim.x + 12f, mw * 0.42f, mw * 0.74f), Mathf.Clamp(prim.y + ySpread, mh * 0.15f, mh * 0.85f));
            }

            desired = mgr.Map.FindOpenGround(desired, 4f);
            float faceDeg = hasContact ? FaceTowards(desired, enemyCentroid) : 180f;

            if (Vector2.Distance(fr.position, desired) > 4.8f)
            {
                return MakeOrder(mgr, desired, faceDeg, true, OrderStance.Hold, -1);
            }

            return null;
        }

        private SquadOrder? DecideInfantryOrder(SquadReport fr, int roleIdx, SquadReport nearestEnemy,
            Vector2 enemyCentroid, bool hasContact, bool antiCampPush, BattleManager mgr)
        {
            // Polearms actively screen against reported mounted Cavalry!
            if (fr.weapon == WeaponType.Polearm && hasContact)
            {
                SquadReport mountedThreat = FindNearestMountedEnemy(fr.position, 36f);
                if (mountedThreat != null)
                {
                    if (Vector2.Distance(fr.position, mountedThreat.position) > 3.5f)
                    {
                        return MakeOrder(mgr, mountedThreat.position, 180f, false, OrderStance.Advance, mountedThreat.squadId);
                    }
                    return null;
                }
            }

            if (hasContact && nearestEnemy != null && Vector2.Distance(fr.position, nearestEnemy.position) < 42f)
            {
                if (fr.state == SquadState.Idle || fr.stance != OrderStance.Advance ||
                    Vector2.Distance(fr.position, nearestEnemy.position) > 8f)
                {
                    return MakeOrder(mgr, nearestEnemy.position, 180f, false, OrderStance.Advance, nearestEnemy.squadId);
                }
                return null;
            }

            float mw = BattlefieldMap.MapWidth;
            float mh = BattlefieldMap.MapHeight;

            // No contact yet: seize PrimaryObjective / SecondaryObjective / AmbushSpots, or push west if antiCampPush
            Vector2 goal;
            if (antiCampPush)
            {
                float yLane = roleIdx == 0 ? mh * 0.6875f : (roleIdx == 1 ? mh * 0.46875f : mh * 0.25f);
                goal = new Vector2(mw * 0.26f, yLane);
            }
            else if (Analysis != null)
            {
                if (Analysis.Doctrine == AIDoctrine.AmbushAndCounter && Analysis.AmbushSpots.Count > 0 && roleIdx == 2)
                {
                    goal = Analysis.AmbushSpots[0];
                }
                else if (roleIdx == 0)
                {
                    goal = Analysis.PrimaryObjective;
                }
                else if (roleIdx == 1)
                {
                    goal = Analysis.KeyPoints.Count > 1 ? Analysis.KeyPoints[1] : Analysis.PrimaryObjective + new Vector2(0f, -6f);
                }
                else
                {
                    goal = Analysis.SecondaryObjective;
                }
            }
            else
            {
                goal = new Vector2(mw * 0.52f, mh * 0.50f);
            }

            goal = mgr.Map.ClampToMapAndPassable(goal, fr.position);
            if (Vector2.Distance(fr.position, goal) > 4.5f && (fr.state == SquadState.Idle || antiCampPush))
            {
                return MakeOrder(mgr, goal, 180f, true, OrderStance.Advance, -1);
            }

            return null;
        }

        private SquadReport FindBestCavalryTarget(Vector2 fromPos)
        {
            SquadReport best = null;
            float bestScore = -9999f;

            for (int i = 0; i < _tempEnemies.Count; i++)
            {
                SquadReport e = _tempEnemies[i];
                float d = Vector2.Distance(fromPos, e.position);
                float score = -d;

                if (e.state == SquadState.Routing)
                    score += 6f;
                else if (e.unitType == UnitType.Archers)
                    score += 24f;
                else if (e.unitType == UnitType.Commander)
                    score += 18f;
                else if (e.unitType == UnitType.Infantry && e.state == SquadState.Engaged)
                    score += 12f; // Hammer & anvil opportunity!

                // Penalize unengaged polearms strongly
                if (e.weapon == WeaponType.Polearm && e.state != SquadState.Engaged)
                    score -= 22f;

                if (score > bestScore)
                {
                    bestScore = score;
                    best = e;
                }
            }
            return best;
        }

        private SquadReport FindNearestMountedEnemy(Vector2 fromPos, float maxDist)
        {
            SquadReport best = null;
            float bestDist = maxDist;
            for (int i = 0; i < _tempEnemies.Count; i++)
            {
                SquadReport e = _tempEnemies[i];
                if (!e.isMounted || e.state == SquadState.Routing) continue;
                float d = Vector2.Distance(fromPos, e.position);
                if (d < bestDist)
                {
                    bestDist = d;
                    best = e;
                }
            }
            return best;
        }

        private SquadReport FindHeavyArmorTarget(Vector2 fromPos, float maxDist)
        {
            SquadReport best = null;
            float bestDist = maxDist;
            for (int i = 0; i < _tempEnemies.Count; i++)
            {
                SquadReport e = _tempEnemies[i];
                if (e.armor != ArmorType.Heavy || e.state == SquadState.Routing) continue;
                float d = Vector2.Distance(fromPos, e.position);
                if (d < bestDist)
                {
                    bestDist = d;
                    best = e;
                }
            }
            return best;
        }

        private Vector2 ComputeEnemyCentroid()
        {
            if (_tempEnemies.Count == 0) return new Vector2(BattlefieldMap.MapWidth * 0.32f, BattlefieldMap.MapHeight * 0.50f);
            Vector2 sum = Vector2.zero;
            for (int i = 0; i < _tempEnemies.Count; i++)
                sum += _tempEnemies[i].position;
            return sum / _tempEnemies.Count;
        }

        private SquadReport FindClosestEnemyReport(Vector2 pos)
        {
            SquadReport best = null;
            float bestDist = float.MaxValue;
            for (int i = 0; i < _tempEnemies.Count; i++)
            {
                float d = Vector2.Distance(pos, _tempEnemies[i].position);
                if (d < bestDist)
                {
                    bestDist = d;
                    best = _tempEnemies[i];
                }
            }
            return best;
        }

        private Vector2? FindSpottedPlayerCourier(Squad enemyCmd, BattleManager mgr)
        {
            float vision = enemyCmd.GetEffectiveVisionRange(mgr.Map);
            var couriers = mgr.Couriers.ActiveCouriers;
            for (int i = 0; i < couriers.Count; i++)
            {
                Courier c = couriers[i];
                if (c.Faction == Faction.Player && !c.IsFinished &&
                    mgr.Map.HasLineOfSight(enemyCmd.Position, c.Position, vision))
                {
                    return c.Position;
                }
            }
            return null;
        }

        private static float FaceTowards(Vector2 from, Vector2 to)
        {
            Vector2 dir = to - from;
            if (dir.sqrMagnitude < 0.001f) return 180f;
            return Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
        }

        private static SquadOrder MakeOrder(BattleManager mgr, Vector2 dest, float facingDeg, bool customFacing, OrderStance stance, int targetId)
        {
            return new SquadOrder
            {
                orderId = mgr.Couriers.AllocateOrderId(),
                destination = dest,
                targetFacingDeg = facingDeg,
                hasCustomFacing = customFacing,
                stance = stance,
                targetEnemyId = targetId
            };
        }
    }
}
