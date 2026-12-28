using System.Collections.Generic;
using UnityEngine;

namespace WarGame
{
    public partial class Squad
    {
        public void TickSimulation(float dt, BattleManager mgr)
        {
            if (!IsAlive || HasEscapedBorder) return;

            BattlefieldMap map = mgr.Map;
            _fireTimer = Mathf.Max(0f, _fireTimer - dt);
            _meleeTickTimer = Mathf.Max(0f, _meleeTickTimer - dt);
            _urgentReportCooldown = Mathf.Max(0f, _urgentReportCooldown - dt);
            _chargeImpactCooldown = Mathf.Max(0f, _chargeImpactCooldown - dt);

            // Check friendly Commander aura (scaled by Inspiring Banner skill for Player)
            Squad ownCommander = mgr.GetCommander(Faction);
            float effectiveAuraRadius = ownCommander != null ? ownCommander.Archetype.commanderAuraRadius : 0f;
            if (Faction == Faction.Player && ownCommander != null && mgr.Skills != null)
            {
                effectiveAuraRadius = mgr.Skills.GetAuraRadius(effectiveAuraRadius);
            }

            InsideCommanderAura = ownCommander != null &&
                                  ownCommander.IsAlive &&
                                  !ownCommander.HasEscapedBorder &&
                                  ownCommander.State != SquadState.Routing &&
                                  ownCommander.SquadId != SquadId &&
                                  Vector2.Distance(Position, ownCommander.Position) <= effectiveAuraRadius;

            if (State == SquadState.Routing)
            {
                IsInMelee = false;
                TickRouting(dt, mgr);
                return;
            }

            // Detect nearby melee enemies
            Squad meleeEnemy = FindClosestMeleeEnemy(mgr);
            bool isRetreating = ActiveStance == OrderStance.Retreat;
            IsInMelee = !isRetreating && meleeEnemy != null;

            if (isRetreating)
            {
                // Disengage cleanly: never lock into melee, keep marching to friendly map edge.
                _wasInMelee = false;
                if (meleeEnemy != null && _meleeTickTimer <= 0f)
                {
                    // Light parting-blow penalty while breaking contact.
                    _meleeTickTimer = 0.65f;
                    float atk = meleeEnemy.ComputeEffectiveStrength(false, this, map) * 0.16f;
                    float hpLoss = EquipmentDatabase.CalculateMitigatedHpDamage(
                        atk, meleeEnemy.Stats.armorPiercing, ImpactArc.Rear, false, Stats);
                    ApplyDamage(hpLoss, atk * 0.55f, meleeEnemy.Position, allowRout: true);
                    if (!IsAlive)
                    {
                        mgr.OnSquadDestroyed(this);
                        return;
                    }
                    if (State == SquadState.Routing)
                    {
                        mgr.OnSquadRouted(this);
                        return;
                    }
                }
                TickMovementAndRanged(dt, mgr);
                if (TickRetreatExitCheck(mgr)) return;
            }
            else if (IsInMelee)
            {
                State = SquadState.Engaged;
                TickMeleeCombat(dt, meleeEnemy, mgr);

                // Keep engaged friendly squads from collapsing into one blob
                Vector2 sep = ComputeFriendlySeparation(mgr);
                if (sep.sqrMagnitude > 0.0001f)
                {
                    Vector2 candidate = Position + sep * 1.6f * dt;
                    Position = map != null ? map.ClampToMapAndPassable(candidate, Position) : candidate;
                }

                if (!_wasInMelee && !InOwnCommanderLoS)
                {
                    TrySendUrgentReport(mgr, $"{SquadName} engaged in melee!");
                }
                _wasInMelee = true;
            }
            else
            {
                _wasInMelee = false;
                TickMovementAndRanged(dt, mgr);
            }

            // Organisation recovery when not in melee (or steadied in melee with Inspiring Banner Lv 2+)
            if (!IsInMelee)
            {
                float orgRegen = 2.2f;
                if (ActiveStance == OrderStance.Retreat) orgRegen *= 1.5f;
                if (InsideCommanderAura && ownCommander != null)
                {
                    float auraBonus = ownCommander.Archetype.commanderAuraOrgPerSec;
                    if (Faction == Faction.Player && mgr.Skills != null)
                        auraBonus = mgr.Skills.GetAuraOrgRegen(auraBonus, inMelee: false);
                    orgRegen += auraBonus;
                }
                if (RegimentMods.orgRecoveryBonusPct > 0.0001f)
                    orgRegen *= (1f + RegimentMods.orgRecoveryBonusPct);
                if (map != null)
                {
                    BattleBiome currentBiome = map.Sample(Position).biome;
                    float fatigueMult = BattleBiomeRules.GetFatigueDrainMultiplier(currentBiome);
                    if (fatigueMult > 0.01f) orgRegen /= fatigueMult;
                }
                CurrentOrg = Mathf.Min(Archetype.maxOrg, CurrentOrg + orgRegen * dt);
            }
            else if (InsideCommanderAura && Faction == Faction.Player && mgr.Skills != null)
            {
                float meleeSteadiness = mgr.Skills.GetAuraOrgRegen(0f, inMelee: true);
                if (meleeSteadiness > 0f)
                {
                    CurrentOrg = Mathf.Min(Archetype.maxOrg, CurrentOrg + meleeSteadiness * dt);
                }
            }

            // Periodic & enemy-spotted reports when outside Commander LoS
            TickReporting(dt, mgr, ownCommander);
        }

        private Squad FindClosestMeleeEnemy(BattleManager mgr)
        {
            Squad best = null;
            float bestDist = float.MaxValue;
            for (int i = 0; i < mgr.Squads.Count; i++)
            {
                Squad other = mgr.Squads[i];
                if (other.Faction == Faction || !other.IsAlive || other.HasEscapedBorder) continue;

                float engageDist = HitRadius + other.HitRadius + 0.65f;
                float d = Vector2.Distance(Position, other.Position);
                if (d <= engageDist && d < bestDist)
                {
                    bestDist = d;
                    best = other;
                }
            }
            return best;
        }

        private void TickMeleeCombat(float dt, Squad primaryTarget, BattleManager mgr)
        {
            // Turn slowly toward primary melee enemy
            Vector2 dirToEnemy = (primaryTarget.Position - Position).normalized;
            float desiredAngle = Mathf.Atan2(dirToEnemy.y, dirToEnemy.x) * Mathf.Rad2Deg;
            HeadingDeg = Mathf.MoveTowardsAngle(HeadingDeg, desiredAngle, Archetype.turnSpeedDeg * 0.65f * dt);

            // Cavalry charge impact burst on contact
            if (ChargeMomentum >= 0.55f && _chargeImpactCooldown <= 0f)
            {
                float chargePower = ComputeEffectiveStrength(false, primaryTarget, mgr.Map) * Archetype.chargeBonus;
                ImpactArc arc = primaryTarget.ClassifyImpactArc(Position);
                float flankMit = Mathf.Clamp01(primaryTarget.RegimentMods.flankDefensePct);
                float hpMult = arc == ImpactArc.Rear ? Mathf.Lerp(1.85f, 1.0f, flankMit) : (arc == ImpactArc.Flank ? Mathf.Lerp(1.45f, 1.0f, flankMit) : 1.0f);
                float orgMult = arc == ImpactArc.Rear ? Mathf.Lerp(2.8f, 1.0f, flankMit) : (arc == ImpactArc.Flank ? Mathf.Lerp(2.0f, 1.0f, flankMit) : 1.1f);

                // Braced polearms blunt frontal cavalry charges
                if (arc == ImpactArc.Front && primaryTarget.Stats.antiCavalryBonus > 1.1f)
                {
                    hpMult *= 0.55f;
                    orgMult *= 0.55f;
                }

                float rawChargeHp = chargePower * 0.78f * hpMult;
                float finalChargeHp = EquipmentDatabase.CalculateMitigatedHpDamage(
                    rawChargeHp, Stats.armorPiercing, arc, false, primaryTarget.Stats);
                bool wasAliveCharge = primaryTarget.IsAlive;
                primaryTarget.ApplyDamage(finalChargeHp, chargePower * 0.90f * orgMult, Position);
                RecordDealtDamage(finalChargeHp, wasAliveCharge && !primaryTarget.IsAlive);
                ChargeMomentum = 0f;
                _chargeImpactCooldown = 3.0f;

                if (arc == ImpactArc.Flank || arc == ImpactArc.Rear)
                    primaryTarget.EmitCombatTag(CombatTagKind.Flanked, 3.2f);
                if (mgr.Map != null && mgr.Map.GetElevation(Position) > mgr.Map.GetElevation(primaryTarget.Position) + 0.18f)
                    EmitCombatTag(CombatTagKind.HighGround, 4.5f);

                if (InOwnCommanderLoS || primaryTarget.InOwnCommanderLoS || mgr.RevealAll)
                {
                    mgr.Audio?.PlayCavalryCharge();
                }
            }
            else
            {
                ChargeMomentum = Mathf.Max(0f, ChargeMomentum - dt * 1.5f);
            }

            if (_meleeTickTimer <= 0f)
            {
                _meleeTickTimer = 0.40f;

                // Count how many enemies are pressing this squad (outnumbered morale drain)
                int enemiesInMelee = 0;
                for (int i = 0; i < mgr.Squads.Count; i++)
                {
                    Squad other = mgr.Squads[i];
                    if (other.Faction == Faction || !other.IsAlive) continue;
                    if (Vector2.Distance(Position, other.Position) <= HitRadius + other.HitRadius + 0.8f)
                    {
                        enemiesInMelee++;
                    }
                }

                float atkStr = ComputeEffectiveStrength(false, primaryTarget, mgr.Map);
                ImpactArc arc = primaryTarget.ClassifyImpactArc(Position);
                float flankMit = Mathf.Clamp01(primaryTarget.RegimentMods.flankDefensePct);
                float hpMult = arc == ImpactArc.Rear ? Mathf.Lerp(1.85f, 1.0f, flankMit) : (arc == ImpactArc.Flank ? Mathf.Lerp(1.45f, 1.0f, flankMit) : 1.0f);
                float orgMult = arc == ImpactArc.Rear ? Mathf.Lerp(2.8f, 1.0f, flankMit) : (arc == ImpactArc.Flank ? Mathf.Lerp(2.0f, 1.0f, flankMit) : 1.0f);

                float rawHpDmg = atkStr * 0.30f * hpMult;
                float hpDmg = EquipmentDatabase.CalculateMitigatedHpDamage(
                    rawHpDmg, Stats.armorPiercing, arc, false, primaryTarget.Stats);
                float orgDmg = atkStr * 0.34f * orgMult + (enemiesInMelee > 1 ? 1.4f : 0f);

                bool wasAlive = primaryTarget.IsAlive;
                bool wasRouting = primaryTarget.State == SquadState.Routing;
                primaryTarget.ApplyDamage(hpDmg, orgDmg, Position);
                RecordDealtDamage(hpDmg, wasAlive && !primaryTarget.IsAlive);

                if (arc == ImpactArc.Flank || arc == ImpactArc.Rear)
                    primaryTarget.EmitCombatTag(CombatTagKind.Flanked, 3.2f);
                if (mgr.Map != null && mgr.Map.GetElevation(Position) > mgr.Map.GetElevation(primaryTarget.Position) + 0.18f)
                    EmitCombatTag(CombatTagKind.HighGround, 4.5f);

                if (InOwnCommanderLoS || primaryTarget.InOwnCommanderLoS || mgr.RevealAll)
                {
                    mgr.Audio?.PlaySwordClash();
                }

                if (!wasRouting && primaryTarget.State == SquadState.Routing)
                {
                    mgr.OnSquadRouted(primaryTarget);
                }
                else if (!primaryTarget.IsAlive)
                {
                    mgr.OnSquadDestroyed(primaryTarget);
                }
            }
        }

        private void TickMovementAndRanged(float dt, BattleManager mgr)
        {
            BattlefieldMap map = mgr.Map;

            // Area orders (Search & Destroy / Area Protection) or Advance stance auto-aggro (never while Retreating)
            Squad aggroEnemy = null;
            if (ActiveStance == OrderStance.Retreat)
            {
                if (Waypoints.Count == 0)
                {
                    Vector2 edge = TacticalDisciplineRules.ComputeFriendlyRetreatEdge(
                        Faction, Position, BattlefieldMap.MapWidth, BattlefieldMap.MapHeight);
                    if (Vector2.Distance(Position, edge) > 1.2f)
                    {
                        if (map != null) Waypoints.AddRange(map.ComputeWaypoints(Position, edge));
                        else Waypoints.Add(edge);
                    }
                }
            }
            else if (ActiveAreaPhase != AreaOrderPhase.None)
            {
                aggroEnemy = UpdateAreaOrderAndPickTarget(dt, mgr);
            }
            else if (ActiveStance == OrderStance.Advance)
            {
                if (TargetEnemyId >= 0)
                {
                    Squad specific = mgr.FindSquad(TargetEnemyId);
                    if (specific != null && specific.IsAlive && !specific.HasEscapedBorder && specific.State != SquadState.Routing &&
                        (Vector2.Distance(Position, specific.Position) <= GetEffectiveVisionRange(map) * 1.1f || TargetEnemyId >= 0))
                    {
                        aggroEnemy = specific;
                    }
                }

                if (aggroEnemy == null)
                {
                    aggroEnemy = FindNearestVisibleEnemy(mgr, GetEffectiveVisionRange(map));
                }
            }

            // Determine movement goal
            Vector2 moveTarget = Position;
            bool wantsMove = false;

            if (aggroEnemy != null)
            {
                ResetWaypointProgress();
                float range = GetEffectiveAttackRange(map);
                float distToTarget = Vector2.Distance(Position, aggroEnemy.Position);
                if (Stats.attackRange > 0.1f && distToTarget <= range * 0.85f)
                {
                    // Ranged squads stop within comfortable firing range and face target
                    wantsMove = false;
                }
                else
                {
                    wantsMove = true;
                    // Recompute river crossing waypoints dynamically when chasing enemy across river
                    if (Waypoints.Count == 0 || Vector2.Distance(Waypoints[Waypoints.Count - 1], aggroEnemy.Position) > 4f)
                    {
                        Waypoints.Clear();
                        Waypoints.AddRange(map.ComputeWaypoints(Position, aggroEnemy.Position));
                    }
                    moveTarget = Waypoints.Count > 0 ? Waypoints[0] : aggroEnemy.Position;
                }
            }
            else if (Waypoints.Count > 0)
            {
                wantsMove = true;
                moveTarget = Waypoints[0];
            }

            if (wantsMove)
            {
                Vector2 toGoal = moveTarget - Position;
                float dist = toGoal.magnitude;
                float arriveRadius = (Waypoints.Count > 1 || aggroEnemy != null) ? 0.90f : 0.65f;
                if (dist <= arriveRadius)
                {
                    if (Waypoints.Count > 0) Waypoints.RemoveAt(0);
                    ResetWaypointProgress();
                    if (Waypoints.Count == 0 && aggroEnemy == null)
                    {
                        wantsMove = false;
                    }
                }
                else
                {
                    State = SquadState.Moving;
                    Vector2 nextProbe = Position + Forward * 0.5f;
                    float terrainMult = map != null ? map.GetMovementMultiplier(Position, nextProbe, this) : 1.0f;
                    float speedMult = ActiveStance == OrderStance.Retreat ? 1.10f : 1.0f;

                    ComputeSteeringStep(
                        Position, HeadingDeg, moveTarget,
                        Archetype.moveSpeed * TacticalMoveSpeedScale * speedMult, Archetype.turnSpeedDeg, terrainMult, dt,
                        out float newHeading, out Vector2 moveDelta, out float angleDiff);
                    HeadingDeg = newHeading;

                    // Soft separation from overlapping friendly squads
                    Vector2 sep = ComputeFriendlySeparation(mgr);
                    Vector2 candidate = Position + moveDelta + sep * 2.8f * dt;
                    Position = map != null ? map.ClampToMapAndPassable(candidate, Position) : candidate;

                    float newDist = Vector2.Distance(Position, moveTarget);
                    if (newDist <= arriveRadius)
                    {
                        if (Waypoints.Count > 0) Waypoints.RemoveAt(0);
                        ResetWaypointProgress();
                        if (Waypoints.Count == 0 && aggroEnemy == null)
                        {
                            wantsMove = false;
                        }
                    }
                    else if (aggroEnemy == null)
                    {
                        if (newDist < _bestDistToWaypoint - 0.08f)
                        {
                            _bestDistToWaypoint = newDist;
                            _waypointStallTimer = 0f;
                        }
                        else
                        {
                            float stallRate = moveDelta.sqrMagnitude > 1e-6f ? 1.0f : 0.35f;
                            _waypointStallTimer += dt * stallRate;
                        }

                        bool isFinalWaypoint = Waypoints.Count <= 1;
                        if (isFinalWaypoint && ((newDist <= 3.5f && _waypointStallTimer >= 0.70f) || _waypointStallTimer >= 2.2f))
                        {
                            Waypoints.Clear();
                            wantsMove = false;
                            ResetWaypointProgress();
                        }
                        else if (!isFinalWaypoint && _waypointStallTimer >= 2.2f && Waypoints.Count > 0)
                        {
                            Waypoints.RemoveAt(0);
                            ResetWaypointProgress();
                        }
                    }

                    if (angleDiff < 35f && moveDelta.sqrMagnitude > 1e-6f && terrainMult >= 0.7f &&
                        ActiveStance != OrderStance.Retreat &&
                        (Archetype.unitType == UnitType.Cavalry || Archetype.unitType == UnitType.Infantry))
                    {
                        ChargeMomentum = Mathf.Clamp01(ChargeMomentum + dt * 0.42f);
                    }
                    else
                    {
                        ChargeMomentum = Mathf.Max(0f, ChargeMomentum - dt * 0.6f);
                    }
                }
            }

            if (!wantsMove)
            {
                State = SquadState.Idle;
                ChargeMomentum = Mathf.Max(0f, ChargeMomentum - dt * 1.2f);

                // Keep idle friendly squads separated so they never collapse into a blob
                Vector2 idleSep = ComputeFriendlySeparation(mgr);
                if (idleSep.sqrMagnitude > 0.0001f)
                {
                    Vector2 candidate = Position + idleSep * 1.8f * dt;
                    Position = map != null ? map.ClampToMapAndPassable(candidate, Position) : candidate;
                }

                // Face target enemy if chasing/holding on Archers, else settle to custom facing
                if (aggroEnemy != null)
                {
                    Vector2 dir = (aggroEnemy.Position - Position).normalized;
                    float desiredDeg = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
                    HeadingDeg = Mathf.MoveTowardsAngle(HeadingDeg, desiredDeg, Archetype.turnSpeedDeg * dt);
                }
                else if (HasActiveOrder && ActiveOrder.hasCustomFacing)
                {
                    HeadingDeg = Mathf.MoveTowardsAngle(HeadingDeg, ActiveOrder.targetFacingDeg, Archetype.turnSpeedDeg * dt);
                }
            }

            // Ranged auto-fire for Archers (suppressed while withdrawing)
            if (Archetype.attackRange > 0.1f && ActiveStance != OrderStance.Retreat)
            {
                TickArcherFire(dt, mgr);
            }
        }

        private void TickArcherFire(float dt, BattleManager mgr)
        {
            float range = GetEffectiveAttackRange(mgr.Map);
            Squad bestTarget = null;
            float bestDist = float.MaxValue;

            for (int i = 0; i < mgr.Squads.Count; i++)
            {
                Squad enemy = mgr.Squads[i];
                if (enemy.Faction == Faction || !enemy.IsAlive || enemy.HasEscapedBorder) continue;

                float d = Vector2.Distance(Position, enemy.Position);
                if (d > range || d < 1.5f) continue;

                Vector2 dir = (enemy.Position - Position).normalized;
                float angle = Vector2.Angle(Forward, dir);
                if (!Stats.isMounted && angle > 85f) continue; // Foot archers fire forward; Horse bows skirmish 360°

                if (!mgr.Map.HasLineOfSight(Position, enemy.Position, range)) continue;

                if (d < bestDist)
                {
                    bestDist = d;
                    bestTarget = enemy;
                }
            }

            if (bestTarget == null) return;

            // Gentle turn toward target if idle (unless holding a custom facing angle already covering the target)
            if (State == SquadState.Idle)
            {
                Vector2 dir = (bestTarget.Position - Position).normalized;
                if (!HasActiveOrder || !ActiveOrder.hasCustomFacing || Vector2.Angle(Forward, dir) > 55f)
                {
                    float targetDeg = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
                    HeadingDeg = Mathf.MoveTowardsAngle(HeadingDeg, targetDeg, Archetype.turnSpeedDeg * 0.7f * dt);
                }
            }

            if (_fireTimer <= 0f)
            {
                _fireTimer = Archetype.fireCooldown;
                float str = ComputeEffectiveStrength(true, bestTarget, mgr.Map);

                // Forest cover reduces incoming arrow damage by 35%
                TerrainInfo targetTerrain = mgr.Map.Sample(bestTarget.Position);
                float forestCover = targetTerrain.type == TerrainType.Forest ? 0.65f : 1.0f;

                ImpactArc arc = bestTarget.ClassifyImpactArc(Position);
                float flankMit = Mathf.Clamp01(bestTarget.RegimentMods.flankDefensePct);
                float arcHp = arc == ImpactArc.Rear ? Mathf.Lerp(1.5f, 1.0f, flankMit) : (arc == ImpactArc.Flank ? Mathf.Lerp(1.25f, 1.0f, flankMit) : 1.0f);
                float arcOrg = arc == ImpactArc.Rear ? Mathf.Lerp(2.0f, 1.0f, flankMit) : (arc == ImpactArc.Flank ? Mathf.Lerp(1.5f, 1.0f, flankMit) : 1.0f);

                float rawHpDmg = str * 0.68f * forestCover * arcHp;
                float hpDmg = EquipmentDatabase.CalculateMitigatedHpDamage(
                    rawHpDmg, Stats.armorPiercing, arc, true, bestTarget.Stats);
                float orgDmg = str * 0.65f * forestCover * arcOrg;

                bool wasAliveRanged = bestTarget.IsAlive;
                bool wasRouting = bestTarget.State == SquadState.Routing;
                bestTarget.ApplyDamage(hpDmg, orgDmg, Position);
                RecordDealtDamage(hpDmg, wasAliveRanged && !bestTarget.IsAlive);

                if (arc == ImpactArc.Flank || arc == ImpactArc.Rear)
                    bestTarget.EmitCombatTag(CombatTagKind.Flanked, 3.2f);
                if (mgr.Map != null && mgr.Map.GetElevation(Position) > mgr.Map.GetElevation(bestTarget.Position) + 0.18f)
                    EmitCombatTag(CombatTagKind.HighGround, 4.5f);

                mgr.SpawnArrowVolley(Position, bestTarget.Position, InOwnCommanderLoS || bestTarget.InOwnCommanderLoS);
                if (InOwnCommanderLoS || bestTarget.InOwnCommanderLoS || mgr.RevealAll)
                {
                    mgr.Audio?.PlayArrowVolley();
                }

                if (!wasRouting && bestTarget.State == SquadState.Routing)
                {
                    mgr.OnSquadRouted(bestTarget);
                }
                else if (!bestTarget.IsAlive)
                {
                    mgr.OnSquadDestroyed(bestTarget);
                }
            }
        }

        private void TickRouting(float dt, BattleManager mgr)
        {
            BattlefieldMap map = mgr.Map;
            Vector2 friendlyHome = Faction == Faction.Player ? new Vector2(2f, Position.y) : new Vector2(BattlefieldMap.MapWidth - 2f, Position.y);

            // Compute safe flee target toward home edge using crossings if across river
            if (Waypoints.Count == 0 && Vector2.Distance(Position, friendlyHome) > 1.2f)
            {
                Waypoints.AddRange(map.ComputeWaypoints(Position, friendlyHome));
            }

            Vector2 goal = Waypoints.Count > 0 ? Waypoints[0] : friendlyHome;
            Vector2 toGoal = goal - Position;
            if (toGoal.magnitude <= 0.85f)
            {
                if (Waypoints.Count > 0) Waypoints.RemoveAt(0);
            }
            else if (toGoal.sqrMagnitude > 0.01f)
            {
                float terrainMult = map != null ? map.GetMovementMultiplier(Position, Position + Forward * 0.5f, this) : 1f;
                ComputeSteeringStep(
                    Position, HeadingDeg, goal,
                    Archetype.moveSpeed * TacticalMoveSpeedScale * 1.25f, Archetype.turnSpeedDeg * 1.4f, terrainMult, dt,
                    out float newHeading, out Vector2 moveDelta, out _);
                HeadingDeg = newHeading;

                Vector2 next = Position + moveDelta;
                Position = map != null ? map.ClampToMapAndPassable(next, Position) : next;
            }

            // Strict Kriegsspiel: reaching any map border while not encircled on 2+ sides guarantees escape
            if (!HasEscapedBorder && NobleCharId > 0)
            {
                bool atBorder = Position.x <= 2.6f || Position.x >= BattlefieldMap.MapWidth - 2.6f ||
                                Position.y <= 2.6f || Position.y >= BattlefieldMap.MapHeight - 2.6f;
                if (atBorder)
                {
                    var hostilePos = new List<Vector2>();
                    for (int i = 0; i < mgr.Squads.Count; i++)
                    {
                        Squad o = mgr.Squads[i];
                        if (o != null && o.Faction != Faction && o.IsAlive)
                            hostilePos.Add(o.Position);
                    }
                    int sides = Campaign.CampaignBattleBridge.CountEncircledSides(Position.x, Position.y, hostilePos);
                    if (sides < 2)
                    {
                        HasEscapedBorder = true;
                        Waypoints.Clear();
                        return;
                    }
                }
            }

            // Check distance to nearest enemy
            float nearestEnemyDist = 999f;
            for (int i = 0; i < mgr.Squads.Count; i++)
            {
                Squad other = mgr.Squads[i];
                if (other.Faction == Faction || !other.IsAlive || other.HasEscapedBorder) continue;
                nearestEnemyDist = Mathf.Min(nearestEnemyDist, Vector2.Distance(Position, other.Position));
            }

            if (nearestEnemyDist >= 12f)
            {
                float rallyRate = InsideCommanderAura ? 8.5f : 4.2f;
                CurrentOrg = Mathf.Min(Archetype.maxOrg, CurrentOrg + rallyRate * dt);
                if (CurrentOrg >= Archetype.maxOrg * 0.35f)
                {
                    State = SquadState.Idle;
                    Waypoints.Clear();
                    HasActiveOrder = false;
                    ActiveStance = OrderStance.Hold;
                    mgr.OnSquadRallied(this);
                    if (!InOwnCommanderLoS)
                    {
                        TrySendUrgentReport(mgr, $"{SquadName} has rallied!");
                    }
                }
            }
        }

        private bool TickRetreatExitCheck(BattleManager mgr)
        {
            if (HasEscapedBorder) return true;
            if (!TacticalDisciplineRules.IsAtFriendlyExitBorder(Faction, Position, BattlefieldMap.MapWidth))
                return false;

            if (NobleCharId > 0)
            {
                var hostilePos = new List<Vector2>();
                for (int i = 0; i < mgr.Squads.Count; i++)
                {
                    Squad o = mgr.Squads[i];
                    if (o != null && o.Faction != Faction && o.IsAlive && !o.HasEscapedBorder)
                        hostilePos.Add(o.Position);
                }
                int sides = Campaign.CampaignBattleBridge.CountEncircledSides(Position.x, Position.y, hostilePos);
                if (sides >= 2) return false;
            }

            HasEscapedBorder = true;
            IsInMelee = false;
            ChargeMomentum = 0f;
            Waypoints.Clear();
            ResetWaypointProgress();
            TargetEnemyId = -1;
            PendingMergePartnerId = -1;
            ClearAreaOrderState();
            mgr.SelectedSquads.Remove(this);
            mgr.PlayerIntel?.ClearAllPendingForSquad(SquadId);
            if (Faction == Faction.Player)
            {
                mgr.LogDispatch($"{SquadName} withdrew safely from the field.", new Color(0.86f, 0.88f, 0.56f));
            }
            return true;
        }

        private Squad FindNearestVisibleEnemy(BattleManager mgr, float vision)
        {
            Squad best = null;
            float bestDist = float.MaxValue;
            for (int i = 0; i < mgr.Squads.Count; i++)
            {
                Squad enemy = mgr.Squads[i];
                if (enemy.Faction == Faction || !enemy.IsAlive || enemy.HasEscapedBorder || enemy.State == SquadState.Routing) continue;
                float d = Vector2.Distance(Position, enemy.Position);
                if (d <= vision && d < bestDist && mgr.Map.HasLineOfSight(Position, enemy.Position, vision))
                {
                    bestDist = d;
                    best = enemy;
                }
            }
            return best;
        }

        private Vector2 ComputeFriendlySeparation(BattleManager mgr)
        {
            Vector2 push = Vector2.zero;
            for (int i = 0; i < mgr.Squads.Count; i++)
            {
                Squad other = mgr.Squads[i];
                if (other.SquadId == SquadId || !other.IsAlive || other.HasEscapedBorder || other.Faction != Faction) continue;
                Vector2 delta = Position - other.Position;
                float minSep = (HitRadius + other.HitRadius) * 1.08f + 0.35f;
                float dist = delta.magnitude;
                if (dist > 0.001f && dist < minSep)
                {
                    push += delta.normalized * ((minSep - dist) / minSep);
                }
            }
            return push;
        }

        private void TickReporting(float dt, BattleManager mgr, Squad ownCommander)
        {
            if (Archetype.unitType == UnitType.Commander) return;
            if (ownCommander == null || !ownCommander.IsAlive || ownCommander.State == SquadState.Routing) return;
            if (InOwnCommanderLoS) return;

            int spottedCount = CountVisibleEnemies(mgr);
            if (spottedCount > _lastSpottedEnemyCount && _urgentReportCooldown <= 0f)
            {
                _lastSpottedEnemyCount = spottedCount;
                TrySendUrgentReport(mgr, $"{SquadName} spotted enemy forces!");
                return;
            }
            _lastSpottedEnemyCount = spottedCount;

            _reportTimer -= dt;
            if (_reportTimer <= 0f)
            {
                _reportTimer = 18f;
                SendStatusReport(mgr, $"{SquadName} status report");
            }
        }

        public void TrySendUrgentReport(BattleManager mgr, string headline)
        {
            if (_urgentReportCooldown > 0f) return;
            _urgentReportCooldown = 8f;
            SendStatusReport(mgr, headline);
        }

        public List<SquadReport> GatherReportBundle(BattleManager mgr)
        {
            var bundle = new List<SquadReport> { CreateReport(mgr.BattleTime, false) };
            float vision = GetEffectiveVisionRange(mgr.Map);

            for (int i = 0; i < mgr.Squads.Count; i++)
            {
                Squad enemy = mgr.Squads[i];
                if (enemy.Faction == Faction) continue;
                if (Vector2.Distance(Position, enemy.Position) <= vision &&
                    mgr.Map.HasLineOfSight(Position, enemy.Position, vision))
                {
                    bundle.Add(enemy.CreateReport(mgr.BattleTime, false));
                }
            }
            return bundle;
        }

        private void SendStatusReport(BattleManager mgr, string headline)
        {
            if (!string.IsNullOrEmpty(PendingCourierNote))
            {
                headline = PendingCourierNote;
                PendingCourierNote = null;
            }
            List<SquadReport> bundle = GatherReportBundle(mgr);
            mgr.Couriers.DispatchReport(Faction, this, bundle, headline, mgr.BattleTime);
        }

        private int CountVisibleEnemies(BattleManager mgr)
        {
            int count = 0;
            float vision = GetEffectiveVisionRange(mgr.Map);
            for (int i = 0; i < mgr.Squads.Count; i++)
            {
                Squad enemy = mgr.Squads[i];
                if (enemy.Faction == Faction || !enemy.IsAlive) continue;
                if (mgr.Map.HasLineOfSight(Position, enemy.Position, vision))
                    count++;
            }
            return count;
        }
    }
}
