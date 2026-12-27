using System.Collections.Generic;
using UnityEngine;

namespace WarGame
{
    /// <summary>
    /// Represents a medieval tactical squad (Infantry, Archers, Cavalry, or Commander)
    /// in continuous 2D space with HP, Strength, Organisation, facing arcs, and autonomous stance behavior.
    /// </summary>
    public partial class Squad
    {
        public const float TacticalMoveSpeedScale = 0.60f;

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
        public int CompanionChildCharId { get; set; } = -1;
        public int NobleCharId { get; set; } = -1;
        public bool HasEscapedBorder { get; set; }

        public int RegimentId { get; private set; }
        public Campaign.VeterancyRank RegimentRank { get; private set; }
        public List<Campaign.RegimentTrait> RegimentTraits { get; private set; }
        public Campaign.RegimentModifiers RegimentMods { get; private set; }
        public int BattleKills { get; private set; }
        public float BattleDamageDealt { get; private set; }

        public void RecordDealtDamage(float dmg, bool killedTarget)
        {
            if (dmg > 0f) BattleDamageDealt += dmg;
            if (killedTarget) BattleKills++;
        }

        public SquadOrder ActiveOrder { get; private set; }
        public bool HasActiveOrder { get; private set; }
        public readonly List<Vector2> Waypoints = new List<Vector2>();
        public int TargetEnemyId { get; private set; } = -1;

        public float LastDamageFlashTime { get; private set; } = -10f;
        public float OrderArrivalPulseTime { get; private set; } = -10f;
        public float OrderCooldownPulseTime { get; private set; } = -10f;
        public string PendingCourierNote { get; set; }

        public enum CombatTagKind
        {
            Flanked = 0,
            HighGround = 1,
            Wavering = 2,
            Routing = 3
        }

        public readonly Queue<CombatTagKind> PendingCombatTags = new Queue<CombatTagKind>();
        private readonly float[] _lastCombatTagTime = { -99f, -99f, -99f, -99f };
        private bool _wasWavering;

        public void TriggerOrderArrivalPulse()
        {
            OrderArrivalPulseTime = Time.unscaledTime;
        }

        public void TriggerOrderCooldownPulse()
        {
            OrderCooldownPulseTime = Time.unscaledTime;
        }

        public void EmitCombatTag(CombatTagKind kind, float cooldownSec = 3.2f)
        {
            int idx = (int)kind;
            float now = Time.unscaledTime;
            if (idx < 0 || idx >= _lastCombatTagTime.Length) return;
            if (now - _lastCombatTagTime[idx] < cooldownSec) return;
            _lastCombatTagTime[idx] = now;
            if (PendingCombatTags.Count < 4)
            {
                PendingCombatTags.Enqueue(kind);
            }
        }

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
        /// Preserves parent RegimentId, VeterancyRank, Traits, and Modifiers on both halves.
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
            RegimentId = parent.RegimentId;
            RegimentRank = parent.RegimentRank;
            RegimentTraits = parent.RegimentTraits != null ? new List<Campaign.RegimentTrait>(parent.RegimentTraits) : null;
            RegimentMods = parent.RegimentMods;
            State = SquadState.Idle;
            ActiveStance = parent.ActiveStance;
            _reportTimer = 4f + (id % 5) * 2.0f;
        }

        /// <summary>
        /// Constructs a reunited squad from two sister detachments (Unit Splitting Lv 2 Merge).
        /// Preserves parent RegimentId, rank, traits, modifiers, and aggregates kills/damage.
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
            RegimentId = a.RegimentId;
            RegimentRank = a.RegimentRank;
            RegimentTraits = a.RegimentTraits != null ? new List<Campaign.RegimentTrait>(a.RegimentTraits) : null;
            RegimentMods = a.RegimentMods;
            BattleKills = a.BattleKills + b.BattleKills;
            BattleDamageDealt = a.BattleDamageDealt + b.BattleDamageDealt;
            if (a.RegimentMods.HasAny)
            {
                ApplyRegimentStatScaling(a.RegimentMods, false, false);
            }
            State = SquadState.Idle;
            ActiveStance = a.ActiveStance;
            _reportTimer = 5f + (id % 5) * 2.0f;
        }

        public void TransferSplitCombatStats(int kills, float damage)
        {
            BattleKills += kills;
            BattleDamageDealt += damage;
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

        public void ApplyOriginBonuses(Campaign.SquadOriginBonuses bonuses)
        {
            OriginBonuses = bonuses;
            if (!bonuses.HasAny) return;

            ComputedSquadStats s = Stats;
            if (bonuses.maxHpBonusPct > 0.0001f)
            {
                float hpRatio = s.maxHP > 0.01f ? Mathf.Clamp01(CurrentHP / s.maxHP) : 1f;
                s.maxHP *= 1f + bonuses.maxHpBonusPct;
                if (Archetype != null) Archetype.maxHP = s.maxHP;
                CurrentHP = s.maxHP * hpRatio;
            }
            if (bonuses.orgBonusPct > 0.0001f)
            {
                float orgRatio = s.maxOrg > 0.01f ? Mathf.Clamp01(CurrentOrg / s.maxOrg) : 1f;
                s.maxOrg *= 1f + bonuses.orgBonusPct;
                if (Archetype != null) Archetype.maxOrg = s.maxOrg;
                CurrentOrg = s.maxOrg * orgRatio;
            }
            if (bonuses.weaponDamageBonusPct > 0.0001f)
            {
                s.meleeStrength *= 1f + bonuses.weaponDamageBonusPct;
                if (Archetype != null) Archetype.meleeStrength = s.meleeStrength;
            }
            if (bonuses.armorBonusPct > 0.0001f)
            {
                s.armor *= 1f + bonuses.armorBonusPct;
            }
            if (bonuses.rangedDamageBonusPct > 0.0001f && s.attackRange > 0.1f)
            {
                s.baseStrength *= 1f + bonuses.rangedDamageBonusPct;
                if (Archetype != null) Archetype.baseStrength = s.baseStrength;
            }
            if (bonuses.rangedRangeBonusPct > 0.0001f && s.attackRange > 0.1f)
            {
                s.attackRange *= 1f + bonuses.rangedRangeBonusPct;
                if (Archetype != null) Archetype.attackRange = s.attackRange;
            }
            if (bonuses.fireRateBonusPct > 0.0001f && s.attackRange > 0.1f && s.fireCooldown > 0.01f)
            {
                s.fireCooldown /= 1f + bonuses.fireRateBonusPct;
                if (Archetype != null) Archetype.fireCooldown = s.fireCooldown;
            }
            if (bonuses.chargeBonusPct > 0.0001f)
            {
                s.chargeBonus *= 1f + bonuses.chargeBonusPct;
                if (Archetype != null) Archetype.chargeBonus = s.chargeBonus;
            }
            if (bonuses.cavalrySpeedBonusPct > 0.0001f && s.isMounted)
            {
                s.moveSpeed *= 1f + bonuses.cavalrySpeedBonusPct;
                if (Archetype != null) Archetype.moveSpeed = s.moveSpeed;
            }
            Stats = s;
        }

        public void ApplyRegimentData(Campaign.SquadRegimentSnapshot snapshot, bool isSiege, bool isRiver)
        {
            if (snapshot == null || !snapshot.IsValid) return;
            RegimentId = snapshot.regimentId;
            RegimentRank = snapshot.rank;
            RegimentTraits = snapshot.traits != null ? new List<Campaign.RegimentTrait>(snapshot.traits) : null;
            RegimentMods = snapshot.modifiers;
            if (RegimentMods.HasAny)
            {
                ApplyRegimentStatScaling(RegimentMods, isSiege, isRiver);
            }
        }

        private void ApplyRegimentStatScaling(Campaign.RegimentModifiers m, bool isSiege, bool isRiver)
        {
            ComputedSquadStats s = Stats;
            if (m.maxOrgBonusPct > 0.0001f)
            {
                float orgRatio = s.maxOrg > 0.01f ? Mathf.Clamp01(CurrentOrg / s.maxOrg) : 1f;
                s.maxOrg *= 1f + m.maxOrgBonusPct;
                if (Archetype != null) Archetype.maxOrg = s.maxOrg;
                CurrentOrg = s.maxOrg * orgRatio;
            }

            float atkMult = 1f + m.attackBonusPct + (isSiege ? m.siegeAttackBonusPct : 0f);
            if (atkMult > 1.0001f)
            {
                s.meleeStrength *= atkMult;
                s.baseStrength *= atkMult;
                if (Archetype != null)
                {
                    Archetype.meleeStrength = s.meleeStrength;
                    Archetype.baseStrength = s.baseStrength;
                }
            }

            float defMult = 1f + m.defenseBonusPct + (isRiver ? m.riverPenaltyReductionPct * 0.12f : 0f);
            if (defMult > 1.0001f)
            {
                s.armor *= defMult;
            }

            if (m.chargeBonusPct > 0.0001f)
            {
                s.chargeBonus *= 1f + m.chargeBonusPct;
                if (Archetype != null) Archetype.chargeBonus = s.chargeBonus;
            }

            Stats = s;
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
            if (!IsAlive || State == SquadState.Routing || HasEscapedBorder) return;

            if (order.stance == OrderStance.Retreat)
            {
                Vector2 edge = TacticalDisciplineRules.ComputeFriendlyRetreatEdge(
                    Faction, Position, BattlefieldMap.MapWidth, BattlefieldMap.MapHeight);
                order.destination = map != null ? map.ClampToMapAndPassable(edge, edge) : edge;
                order.targetEnemyId = -1;
                order.customWaypoints = null;
                order.orderType = SquadOrderType.MoveOrAttack;
                order.hasCustomFacing = true;
                order.targetFacingDeg = Faction == Faction.Player ? 180f : 0f;
                PendingMergePartnerId = -1;
                ClearAreaOrderState();
            }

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
            if (order.stance != OrderStance.Retreat && InitializeAreaOrder(order, map))
            {
                return;
            }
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
                return;
            }

            float orgPct = CurrentOrg / Mathf.Max(1f, Archetype.maxOrg);
            if (orgPct <= 0.35f && State != SquadState.Routing)
            {
                if (!_wasWavering)
                {
                    _wasWavering = true;
                    EmitCombatTag(CombatTagKind.Wavering, 6.0f);
                }
            }
            else if (orgPct >= 0.45f)
            {
                _wasWavering = false;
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
            ClearAreaOrderState();
            EmitCombatTag(CombatTagKind.Routing, 1.5f);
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
                    float fordPenaltyMult = Mathf.Lerp(0.75f, 1.0f, Mathf.Clamp01(RegimentMods.riverPenaltyReductionPct));
                    str *= fordPenaltyMult; // -25% wading penalty, cut in half by River Rats
                }
                if (myTerrain.type == TerrainType.Hill && RegimentMods.highlandBonusPct > 0.0001f)
                {
                    str *= 1f + RegimentMods.highlandBonusPct;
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
            float vision = Archetype.visionRange;
            if (map != null)
            {
                TerrainInfo t = map.Sample(Position);
                if (t.type == TerrainType.Hill) vision *= 1.35f;
            }
            if (Faction == Faction.Player &&
                BattleManager.Instance != null && BattleManager.Instance.Skills != null)
            {
                vision *= BattleManager.Instance.Skills.GetVisionRangeMultiplier();
            }
            return vision;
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

    }
}
