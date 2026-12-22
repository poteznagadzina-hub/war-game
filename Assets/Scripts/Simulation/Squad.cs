using System.Collections.Generic;
using UnityEngine;

namespace WarGame
{
    /// <summary>
    /// Represents a medieval tactical squad (Infantry, Archers, Cavalry, or Commander)
    /// in continuous 2D space with HP, Strength, Organisation, facing arcs, and autonomous stance behavior.
    /// </summary>
    public class Squad
    {
        public int SquadId { get; }
        public string SquadName { get; }
        public Faction Faction { get; }
        public UnitArchetype Archetype { get; }
        public SquadLoadout Loadout { get; }
        public ComputedSquadStats Stats { get; private set; }
        public Campaign.SquadOriginBonuses OriginBonuses { get; private set; }

        public float CurrentHP { get; private set; }
        public float CurrentOrg { get; private set; }
        public Vector2 Position { get; set; }
        public float HeadingDeg { get; set; }
        public SquadState State { get; private set; }
        public OrderStance ActiveStance { get; private set; }

        public bool IsAlive => State != SquadState.Destroyed && CurrentHP > 0.01f;
        public bool IsInMelee { get; private set; }
        public bool InOwnCommanderLoS { get; set; }
        public bool InsideCommanderAura { get; private set; }

        public float ChargeMomentum { get; private set; }
        public float HitRadius => Mathf.Max(Archetype.width, Archetype.depth) * 0.42f;

        public int SplitGeneration { get; private set; }
        public string SplitLineage { get; private set; } = "";
        public float SizeScale { get; private set; } = 1f;
        public int PendingMergePartnerId { get; set; } = -1;

        public SquadOrder ActiveOrder { get; private set; }
        public bool HasActiveOrder { get; private set; }
        public readonly List<Vector2> Waypoints = new List<Vector2>();
        public int TargetEnemyId { get; private set; } = -1;

        public float LastDamageFlashTime { get; private set; } = -10f;
        public string PendingCourierNote { get; set; }

        private float _fireTimer;
        private float _meleeTickTimer;
        private float _reportTimer;
        private float _urgentReportCooldown;
        private float _chargeImpactCooldown;
        private bool _wasInMelee;
        private int _lastSpottedEnemyCount;
        private float _waypointStallTimer;
        private float _bestDistToWaypoint = float.MaxValue;

        public Squad(int id, string name, Faction faction, UnitArchetype archetype, Vector2 startPos, float headingDeg)
        {
            SquadId = id;
            SquadName = name;
            Faction = faction;
            Archetype = archetype;
            Loadout = EquipmentDatabase.CreateDefaultLoadout(archetype.unitType, name);
            Stats = EquipmentDatabase.ComputeStats(Loadout);
            Position = startPos;
            HeadingDeg = headingDeg;
            CurrentHP = archetype.maxHP;
            CurrentOrg = archetype.maxOrg;
            State = SquadState.Idle;
            ActiveStance = OrderStance.Hold;
            _reportTimer = 6f + (id % 5) * 2.5f; // Stagger periodic reports
        }

        public Squad(int id, Faction faction, SquadLoadout loadout, Vector2 startPos, float headingDeg)
        {
            SquadId = id;
            Loadout = loadout != null ? loadout.Clone() : EquipmentDatabase.CreateDefaultLoadout(UnitType.Infantry, "Men-at-Arms");
            EquipmentDatabase.SanitizeLoadout(Loadout);
            SquadName = string.IsNullOrEmpty(Loadout.squadName)
                ? EquipmentDatabase.GetUnitClassLabel(Loadout.unitType)
                : Loadout.squadName;
            Faction = faction;
            Stats = EquipmentDatabase.ComputeStats(Loadout);
            Archetype = CreateRuntimeArchetype(Loadout, Stats);
            Position = startPos;
            HeadingDeg = headingDeg;
            CurrentHP = Stats.maxHP;
            CurrentOrg = Stats.maxOrg;
            State = SquadState.Idle;
            ActiveStance = OrderStance.Hold;
            _reportTimer = 6f + (id % 5) * 2.5f;
        }

        /// <summary>
        /// Constructs a split detachment from a parent squad with scaled HP, Strength, and dimensions.
        /// </summary>
        public Squad(int id, string name, Squad parent, DetachmentStatResult dStats, Vector2 startPos, float headingDeg,
            int splitGen, string splitLineage, float sizeScale)
        {
            SquadId = id;
            SquadName = name;
            Faction = parent.Faction;
            Loadout = parent.Loadout != null ? parent.Loadout.Clone() : EquipmentDatabase.CreateDefaultLoadout(parent.Archetype.unitType, name);
            Loadout.squadName = name;

            ComputedSquadStats s = parent.Stats;
            s.maxHP = dStats.maxHP;
            s.baseStrength = dStats.baseStrength;
            s.meleeStrength = dStats.meleeStrength;
            s.width = dStats.width;
            s.depth = dStats.depth;
            s.turnSpeedDeg = dStats.turnSpeedDeg;
            Stats = s;

            Archetype = CreateRuntimeArchetype(Loadout, Stats);
            Position = startPos;
            HeadingDeg = headingDeg;
            CurrentHP = Mathf.Min(Stats.maxHP, dStats.currentHP);
            CurrentOrg = Mathf.Min(Stats.maxOrg, dStats.currentOrg);
            SplitGeneration = splitGen;
            SplitLineage = splitLineage ?? "";
            SizeScale = sizeScale;
            State = SquadState.Idle;
            ActiveStance = parent.ActiveStance;
            _reportTimer = 4f + (id % 5) * 2.0f;
        }

        /// <summary>
        /// Constructs a reunited squad from two sister detachments (Unit Splitting Lv 2 Merge).
        /// </summary>
        public Squad(int id, string name, Squad a, Squad b, Vector2 startPos, float headingDeg, int mergedGen, string mergedLineage, float mergedScale)
        {
            SquadId = id;
            SquadName = name;
            Faction = a.Faction;
            Loadout = a.Loadout != null ? a.Loadout.Clone() : EquipmentDatabase.CreateDefaultLoadout(a.Archetype.unitType, name);
            Loadout.squadName = name;

            ComputedSquadStats baseStats = EquipmentDatabase.ComputeStats(Loadout);
            ComputedSquadStats s = baseStats;
            if (mergedGen > 0)
            {
                DetachmentStatResult sub = SkillTreeStore.ComputeDetachmentStats(
                    baseStats.maxHP, baseStats.maxHP, baseStats.maxOrg,
                    baseStats.baseStrength, baseStats.meleeStrength,
                    baseStats.width, baseStats.depth, baseStats.turnSpeedDeg, 0f);
                s.maxHP = sub.maxHP;
                s.baseStrength = sub.baseStrength;
                s.meleeStrength = sub.meleeStrength;
                s.width = sub.width;
                s.depth = sub.depth;
                s.turnSpeedDeg = sub.turnSpeedDeg;
            }
            Stats = s;

            Archetype = CreateRuntimeArchetype(Loadout, Stats);
            Position = startPos;
            HeadingDeg = headingDeg;
            CurrentHP = Mathf.Clamp(a.CurrentHP + b.CurrentHP, 1f, Stats.maxHP);
            CurrentOrg = Mathf.Clamp((a.CurrentOrg + b.CurrentOrg) * 0.5f, 15f, Stats.maxOrg);
            SplitGeneration = mergedGen;
            SplitLineage = mergedLineage ?? "";
            SizeScale = mergedScale;
            State = SquadState.Idle;
            ActiveStance = a.ActiveStance;
            _reportTimer = 5f + (id % 5) * 2.0f;
        }

        public static bool AreMergeSisters(Squad a, Squad b)
        {
            if (a == null || b == null || a.SquadId == b.SquadId) return false;
            if (a.Faction != b.Faction || a.SplitGeneration <= 0 || a.SplitGeneration != b.SplitGeneration) return false;
            if (string.IsNullOrEmpty(a.SplitLineage) || string.IsNullOrEmpty(b.SplitLineage)) return false;
            if (a.SplitLineage.Length != b.SplitLineage.Length || a.SplitLineage.Length < 2) return false;

            int prefixLen = a.SplitLineage.Length - 1;
            return string.CompareOrdinal(a.SplitLineage, 0, b.SplitLineage, 0, prefixLen) == 0;
        }

        private static UnitArchetype CreateRuntimeArchetype(SquadLoadout loadout, ComputedSquadStats s)
        {
            UnitArchetype a = ScriptableObject.CreateInstance<UnitArchetype>();
            a.unitType = loadout.unitType;
            a.displayName = EquipmentDatabase.GetUnitClassLabel(loadout.unitType);
            a.maxHP = s.maxHP;
            a.baseStrength = s.baseStrength;
            a.meleeStrength = s.meleeStrength;
            a.maxOrg = s.maxOrg;
            a.moveSpeed = s.moveSpeed;
            a.turnSpeedDeg = s.turnSpeedDeg;
            a.visionRange = s.visionRange;
            a.attackRange = s.attackRange;
            a.fireCooldown = s.fireCooldown;
            a.chargeBonus = s.chargeBonus;
            a.width = s.width;
            a.depth = s.depth;
            a.commanderAuraRadius = s.commanderAuraRadius;
            a.commanderAuraOrgPerSec = s.commanderAuraOrgPerSec;
            return a;
        }

        public void ApplyOriginBonuses(Campaign.SquadOriginBonuses bonuses)
        {
            OriginBonuses = bonuses;
            if (!bonuses.HasAnyBonus) return;

            ComputedSquadStats s = Stats;
            if (bonuses.weaponDamageBonusPct > 0f)
            {
                float meleeMult = 1f + bonuses.weaponDamageBonusPct;
                s.meleeStrength *= meleeMult;
                if (Archetype != null && (Archetype.unitType == UnitType.Infantry || s.attackRange <= 0.1f))
                    s.baseStrength *= meleeMult;
            }
            if (bonuses.armorBonusPct > 0f)
            {
                s.armor *= (1f + bonuses.armorBonusPct);
            }
            if (bonuses.rangedDamageBonusPct > 0f && s.attackRange > 0.1f)
            {
                s.baseStrength *= (1f + bonuses.rangedDamageBonusPct);
            }
            if (bonuses.rangedRangeBonusPct > 0f && s.attackRange > 0.1f)
            {
                s.attackRange *= (1f + bonuses.rangedRangeBonusPct);
            }
            if (bonuses.cavalrySpeedBonusPct > 0f && ((Archetype != null && Archetype.unitType == UnitType.Cavalry) || s.isMounted))
            {
                s.moveSpeed *= (1f + bonuses.cavalrySpeedBonusPct);
            }

            Stats = s;
            if (Archetype != null)
            {
                Archetype.baseStrength = s.baseStrength;
                Archetype.meleeStrength = s.meleeStrength;
                Archetype.attackRange = s.attackRange;
                Archetype.moveSpeed = s.moveSpeed;
            }
        }

        public Vector2 Forward
        {
            get
            {
                float rad = HeadingDeg * Mathf.Deg2Rad;
                return new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
            }
        }

        public static ImpactArc ClassifyImpactArc(Vector2 defenderPos, float defenderHeadingDeg, Vector2 attackerPos)
        {
            Vector2 toAttacker = attackerPos - defenderPos;
            if (toAttacker.sqrMagnitude < 0.0001f) return ImpactArc.Front;

            float rad = defenderHeadingDeg * Mathf.Deg2Rad;
            Vector2 fwd = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
            float angle = Vector2.Angle(fwd, toAttacker.normalized);

            if (angle <= 55f) return ImpactArc.Front;
            if (angle <= 130f) return ImpactArc.Flank;
            return ImpactArc.Rear;
        }

        public ImpactArc ClassifyImpactArc(Vector2 attackerPos)
        {
            return ClassifyImpactArc(Position, HeadingDeg, attackerPos);
        }

        public void ApplyOrder(SquadOrder order, BattlefieldMap map)
        {
            if (!IsAlive || State == SquadState.Routing) return;

            ActiveOrder = order;
            HasActiveOrder = true;
            ActiveStance = order.stance;
            TargetEnemyId = order.targetEnemyId;
            if (order.orderType != SquadOrderType.Merge)
            {
                PendingMergePartnerId = -1;
            }

            Waypoints.Clear();
            ResetWaypointProgress();
            if (order.customWaypoints != null && order.customWaypoints.Length > 0)
            {
                if (map != null && map.Nav != null && map.FineGrid != null)
                {
                    Waypoints.AddRange(StitchCustomWaypoints(Position, order.customWaypoints, map.Nav, map.FineGrid));
                }
                else
                {
                    Waypoints.AddRange(order.customWaypoints);
                }
            }
            else if (map != null)
            {
                Waypoints.AddRange(map.ComputeWaypoints(Position, order.destination));
            }
            else
            {
                Waypoints.Add(order.destination);
            }
        }

        /// <summary>
        /// Stitches user-sketched path vertices together using A* around water/obstacles so a custom path
        /// reliably navigates across bridges, fords, and around lakes without cutting into impassable ground.
        /// </summary>
        public static List<Vector2> StitchCustomWaypoints(
            Vector2 startPos,
            Vector2[] customWaypoints,
            BattlefieldMap.NavGrid nav,
            TerrainInfo[,] fineGrid)
        {
            var combined = new List<Vector2>(32);
            if (customWaypoints == null || customWaypoints.Length == 0)
                return combined;

            Vector2 prev = startPos;
            for (int i = 0; i < customWaypoints.Length; i++)
            {
                Vector2 target = customWaypoints[i];
                if (Vector2.Distance(prev, target) < 0.4f && i < customWaypoints.Length - 1)
                    continue;

                if (nav != null && fineGrid != null)
                {
                    List<Vector2> seg = BattlefieldMap.NavGrid.ComputeWaypoints(nav, fineGrid, prev, target);
                    for (int s = 0; s < seg.Count; s++)
                    {
                        if (combined.Count == 0 || Vector2.Distance(combined[combined.Count - 1], seg[s]) >= 0.45f)
                            combined.Add(seg[s]);
                    }
                    prev = seg.Count > 0 ? seg[seg.Count - 1] : target;
                }
                else
                {
                    combined.Add(target);
                    prev = target;
                }
            }

            if (combined.Count == 0)
                combined.Add(customWaypoints[customWaypoints.Length - 1]);

            return combined;
        }

        public void ApplyCommanderLostShock()
        {
            if (!IsAlive) return;
            float shock = 20f;
            if (Faction == Faction.Player && BattleManager.Instance != null && BattleManager.Instance.Skills != null)
            {
                shock = BattleManager.Instance.Skills.GetCommanderLostShock();
            }
            CurrentOrg = Mathf.Max(0f, CurrentOrg - shock);
            if (CurrentOrg <= 0f && State != SquadState.Routing)
            {
                TriggerRout();
            }
        }

        public void ApplyDamage(float hpDmg, float orgDmg, Vector2 sourcePos, bool allowRout = true)
        {
            if (!IsAlive) return;

            if (Faction == Faction.Player && BattleManager.Instance != null && BattleManager.Instance.Skills != null)
            {
                orgDmg *= BattleManager.Instance.Skills.GetOrgDamageMultiplier();
            }

            CurrentHP = Mathf.Max(0f, CurrentHP - hpDmg);
            CurrentOrg = Mathf.Max(0f, CurrentOrg - orgDmg);
            LastDamageFlashTime = Time.time;

            if (CurrentHP <= 0.01f)
            {
                CurrentHP = 0f;
                CurrentOrg = 0f;
                State = SquadState.Destroyed;
                Waypoints.Clear();
                return;
            }

            if (allowRout && CurrentOrg <= 0.01f && State != SquadState.Routing)
            {
                CurrentOrg = 0f;
                TriggerRout();
            }
        }

        private void ResetWaypointProgress()
        {
            _waypointStallTimer = 0f;
            _bestDistToWaypoint = float.MaxValue;
        }

        /// <summary>
        /// Computes a zero-orbit steering step toward <paramref name="goal"/>: pivots in place on sharp angles
        /// and aligns directly onto nearby waypoints so squads never circle around a point.
        /// </summary>
        public static void ComputeSteeringStep(
            Vector2 pos, float headingDeg, Vector2 goal,
            float moveSpeed, float turnSpeedDeg, float terrainMult, float dt,
            out float newHeadingDeg, out Vector2 moveDelta, out float angleDiff)
        {
            Vector2 toGoal = goal - pos;
            float dist = toGoal.magnitude;
            if (dist <= 0.0001f || dt <= 0f)
            {
                newHeadingDeg = headingDeg;
                moveDelta = Vector2.zero;
                angleDiff = 0f;
                return;
            }

            Vector2 dir = toGoal / dist;
            float desiredDeg = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
            angleDiff = Mathf.Abs(Mathf.DeltaAngle(headingDeg, desiredDeg));

            float pivotBoost = angleDiff > 65f ? 1.35f : 1.0f;
            newHeadingDeg = Mathf.MoveTowardsAngle(headingDeg, desiredDeg, turnSpeedDeg * pivotBoost * dt);
            float postAngleDiff = Mathf.Abs(Mathf.DeltaAngle(newHeadingDeg, desiredDeg));

            const float closeDist = 2.4f;
            float turnSlow;
            if ((dist < closeDist && postAngleDiff > 22f) || angleDiff >= 70f)
            {
                turnSlow = 0f;
            }
            else
            {
                turnSlow = Mathf.Lerp(1.0f, 0.0f, angleDiff / 70f);
            }

            float stepLen = Mathf.Min(moveSpeed * terrainMult * turnSlow * dt, dist);
            if (stepLen <= 0f)
            {
                moveDelta = Vector2.zero;
                return;
            }

            if (dist < closeDist)
            {
                moveDelta = dir * stepLen;
            }
            else
            {
                float rad = newHeadingDeg * Mathf.Deg2Rad;
                Vector2 newFwd = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
                moveDelta = newFwd * stepLen;
            }
        }

        private void TriggerRout()
        {
            State = SquadState.Routing;
            IsInMelee = false;
            ChargeMomentum = 0f;
            Waypoints.Clear();
            ResetWaypointProgress();
            TargetEnemyId = -1;
            PendingMergePartnerId = -1;
        }

        public float ComputeEffectiveStrength(bool isRanged, Squad target, BattlefieldMap map)
        {
            float baseStr = isRanged ? Archetype.baseStrength : Archetype.meleeStrength;
            float hpFactor = Mathf.Lerp(0.30f, 1.0f, CurrentHP / Mathf.Max(1f, Archetype.maxHP));
            float orgFactor = Mathf.Lerp(0.55f, 1.0f, CurrentOrg / Mathf.Max(1f, Archetype.maxOrg));
            float str = baseStr * hpFactor * orgFactor;

            if (map != null)
            {
                TerrainInfo myTerrain = map.Sample(Position);
                if (myTerrain.type == TerrainType.Forest && Stats.forestCombatMult < 0.99f)
                {
                    str *= Stats.forestCombatMult;
                }
                if (!isRanged && myTerrain.type == TerrainType.Ford)
                {
                    str *= 0.75f; // -25% attacker strength while wading
                }
                if (target != null)
                {
                    float targetElev = map.GetElevation(target.Position);
                    if (myTerrain.elevation > targetElev + 0.18f)
                    {
                        str *= 1.20f; // +20% downhill combat bonus
                    }
                }
            }

            if (target != null)
            {
                if (!isRanged && Stats.isMounted && target.Archetype.unitType == UnitType.Archers)
                {
                    str *= 1.35f;
                }
                if (!isRanged && target.Stats.isMounted && Stats.antiCavalryBonus > 1.05f)
                {
                    str *= Stats.antiCavalryBonus;
                }
                else if (!isRanged && Archetype.unitType == UnitType.Infantry && target.Stats.isMounted && ChargeMomentum < 0.4f)
                {
                    str *= 1.10f;
                }
            }

            if (Faction == Faction.Player && InsideCommanderAura &&
                BattleManager.Instance != null && BattleManager.Instance.Skills != null)
            {
                str *= BattleManager.Instance.Skills.GetAuraStrengthMultiplier();
            }

            return str;
        }

        public float GetEffectiveVisionRange(BattlefieldMap map)
        {
            if (map == null) return Archetype.visionRange;
            TerrainInfo t = map.Sample(Position);
            return t.type == TerrainType.Hill ? Archetype.visionRange * 1.35f : Archetype.visionRange;
        }

        public float GetEffectiveAttackRange(BattlefieldMap map)
        {
            if (Archetype.attackRange <= 0f) return 0f;
            if (map == null) return Archetype.attackRange;
            TerrainInfo t = map.Sample(Position);
            return t.type == TerrainType.Hill ? Archetype.attackRange * 1.25f : Archetype.attackRange;
        }

        public SquadReport CreateReport(float battleTime, bool isLiveVisible)
        {
            return new SquadReport
            {
                squadId = SquadId,
                squadName = SquadName,
                faction = Faction,
                unitType = Archetype.unitType,
                position = Position,
                headingDeg = HeadingDeg,
                hp = CurrentHP,
                maxHP = Archetype.maxHP,
                org = CurrentOrg,
                maxOrg = Archetype.maxOrg,
                state = State,
                stance = ActiveStance,
                isAlive = IsAlive,
                timestamp = battleTime,
                isLiveVisible = isLiveVisible,
                weapon = Loadout != null ? Loadout.weapon : WeaponType.ArmingSword,
                armor = Loadout != null ? Loadout.armor : ArmorType.Medium,
                isMounted = Stats.isMounted
            };
        }

        public void TickSimulation(float dt, BattleManager mgr)
        {
            if (!IsAlive) return;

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
                                  ownCommander.State != SquadState.Routing &&
                                  ownCommander.SquadId != SquadId &&
                                  Vector2.Distance(Position, ownCommander.Position) <= effectiveAuraRadius;

            // Detect nearby melee enemies
            Squad meleeEnemy = FindClosestMeleeEnemy(mgr);
            IsInMelee = meleeEnemy != null && State != SquadState.Routing;

            if (State == SquadState.Routing)
            {
                TickRouting(dt, mgr);
                return;
            }

            if (IsInMelee)
            {
                State = SquadState.Engaged;
                TickMeleeCombat(dt, meleeEnemy, mgr);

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
                if (other.Faction == Faction || !other.IsAlive) continue;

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
                float hpMult = arc == ImpactArc.Rear ? 1.85f : (arc == ImpactArc.Flank ? 1.45f : 1.0f);
                float orgMult = arc == ImpactArc.Rear ? 2.8f : (arc == ImpactArc.Flank ? 2.0f : 1.1f);

                // Braced polearms blunt frontal cavalry charges
                if (arc == ImpactArc.Front && primaryTarget.Stats.antiCavalryBonus > 1.1f)
                {
                    hpMult *= 0.55f;
                    orgMult *= 0.55f;
                }

                float rawChargeHp = chargePower * 0.78f * hpMult;
                float finalChargeHp = EquipmentDatabase.CalculateMitigatedHpDamage(
                    rawChargeHp, Stats.armorPiercing, arc, false, primaryTarget.Stats);
                primaryTarget.ApplyDamage(finalChargeHp, chargePower * 0.90f * orgMult, Position);
                ChargeMomentum = 0f;
                _chargeImpactCooldown = 3.0f;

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
                float hpMult = arc == ImpactArc.Rear ? 1.85f : (arc == ImpactArc.Flank ? 1.45f : 1.0f);
                float orgMult = arc == ImpactArc.Rear ? 2.8f : (arc == ImpactArc.Flank ? 2.0f : 1.0f);

                float rawHpDmg = atkStr * 0.30f * hpMult;
                float hpDmg = EquipmentDatabase.CalculateMitigatedHpDamage(
                    rawHpDmg, Stats.armorPiercing, arc, false, primaryTarget.Stats);
                float orgDmg = atkStr * 0.34f * orgMult + (enemiesInMelee > 1 ? 1.4f : 0f);

                bool wasRouting = primaryTarget.State == SquadState.Routing;
                primaryTarget.ApplyDamage(hpDmg, orgDmg, Position);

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

            // Advance stance auto-aggro if no waypoint or near visible enemy
            Squad aggroEnemy = null;
            if (ActiveStance == OrderStance.Advance)
            {
                if (TargetEnemyId >= 0)
                {
                    Squad specific = mgr.FindSquad(TargetEnemyId);
                    if (specific != null && specific.IsAlive && specific.State != SquadState.Routing &&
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

                    ComputeSteeringStep(
                        Position, HeadingDeg, moveTarget,
                        Archetype.moveSpeed, Archetype.turnSpeedDeg, terrainMult, dt,
                        out float newHeading, out Vector2 moveDelta, out float angleDiff);
                    HeadingDeg = newHeading;

                    // Soft separation from overlapping friendly squads
                    Vector2 sep = ComputeFriendlySeparation(mgr);
                    Vector2 candidate = Position + moveDelta + sep * 1.4f * dt;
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

            // Ranged auto-fire for Archers
            if (Archetype.attackRange > 0.1f)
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
                if (enemy.Faction == Faction || !enemy.IsAlive) continue;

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
                float arcHp = arc == ImpactArc.Rear ? 1.5f : (arc == ImpactArc.Flank ? 1.25f : 1.0f);
                float arcOrg = arc == ImpactArc.Rear ? 2.0f : (arc == ImpactArc.Flank ? 1.5f : 1.0f);

                float rawHpDmg = str * 0.68f * forestCover * arcHp;
                float hpDmg = EquipmentDatabase.CalculateMitigatedHpDamage(
                    rawHpDmg, Stats.armorPiercing, arc, true, bestTarget.Stats);
                float orgDmg = str * 0.65f * forestCover * arcOrg;

                bool wasRouting = bestTarget.State == SquadState.Routing;
                bestTarget.ApplyDamage(hpDmg, orgDmg, Position);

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
                    Archetype.moveSpeed * 1.25f, Archetype.turnSpeedDeg * 1.4f, terrainMult, dt,
                    out float newHeading, out Vector2 moveDelta, out _);
                HeadingDeg = newHeading;

                Vector2 next = Position + moveDelta;
                Position = map != null ? map.ClampToMapAndPassable(next, Position) : next;
            }

            // Check distance to nearest enemy
            float nearestEnemyDist = 999f;
            for (int i = 0; i < mgr.Squads.Count; i++)
            {
                Squad other = mgr.Squads[i];
                if (other.Faction == Faction || !other.IsAlive) continue;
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

        private Squad FindNearestVisibleEnemy(BattleManager mgr, float vision)
        {
            Squad best = null;
            float bestDist = float.MaxValue;
            for (int i = 0; i < mgr.Squads.Count; i++)
            {
                Squad enemy = mgr.Squads[i];
                if (enemy.Faction == Faction || !enemy.IsAlive || enemy.State == SquadState.Routing) continue;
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
                if (other.SquadId == SquadId || !other.IsAlive || other.Faction != Faction) continue;
                Vector2 delta = Position - other.Position;
                float minSep = (HitRadius + other.HitRadius) * 0.85f;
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
