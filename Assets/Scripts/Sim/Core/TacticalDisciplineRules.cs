using System;
using System.Collections.Generic;
using UnityEngine;

namespace WarGame
{
    /// <summary>
    /// Headless-safe pure rules for tactical unit footprint separation,
    /// formation target spreading, courier anti-spam discipline, and
    /// clean battlefield withdrawal/retreat evaluation.
    /// Shared by WarGame.Runtime and CampaignSimTests.
    /// </summary>
    public static class TacticalDisciplineRules
    {
        public const float FootprintClearance = 0.65f;
        public const float FormationGapPadding = 1.40f;
        public const float OrderDispatchCooldownSec = 2.0f;
        public const int MaxPendingOrderCouriersPerSquad = 1;
        public const float RetreatEdgeInset = 2.0f;
        public const float RetreatExitBorderMargin = 2.8f;

        public struct FootprintEntry
        {
            public int squadId;
            public Vector2 position;
            public float radius;

            public FootprintEntry(int squadId, Vector2 position, float radius)
            {
                this.squadId = squadId;
                this.position = position;
                this.radius = radius;
            }
        }

        public static float MinSeparation(float radiusA, float radiusB, float extraClearance = 0f)
        {
            return Mathf.Max(0.5f, radiusA + radiusB + FootprintClearance + extraClearance);
        }

        public static bool IsFootprintClear(
            Vector2 candidate,
            float radius,
            IReadOnlyList<FootprintEntry> others,
            int ignoreSquadId = -1,
            float extraClearance = 0f)
        {
            if (others == null || others.Count == 0) return true;
            for (int i = 0; i < others.Count; i++)
            {
                FootprintEntry other = others[i];
                if (other.squadId == ignoreSquadId) continue;
                float minSep = MinSeparation(radius, other.radius, extraClearance);
                if ((candidate - other.position).sqrMagnitude < minSep * minSep)
                {
                    return false;
                }
            }
            return true;
        }

        public static bool FindNearestValidSlot(
            Vector2 desired,
            float radius,
            Rect bounds,
            IReadOnlyList<FootprintEntry> others,
            int ignoreSquadId,
            Func<Vector2, bool> isPassable,
            out Vector2 validSlot,
            float maxSearchRadius = 12f,
            float ringStep = 0.75f,
            int anglesPerRing = 16)
        {
            float pad = Mathf.Min(1.5f, Mathf.Min(bounds.width, bounds.height) * 0.25f);
            Vector2 clampedDesired = new Vector2(
                Mathf.Clamp(desired.x, bounds.xMin + pad, bounds.xMax - pad),
                Mathf.Clamp(desired.y, bounds.yMin + pad, bounds.yMax - pad));

            bool passOk = isPassable == null || isPassable(clampedDesired);
            if (passOk && IsFootprintClear(clampedDesired, radius, others, ignoreSquadId))
            {
                validSlot = clampedDesired;
                return true;
            }

            float step = Mathf.Max(0.25f, ringStep);
            int rings = Mathf.Max(1, Mathf.CeilToInt(maxSearchRadius / step));
            int samples = Mathf.Max(8, anglesPerRing);
            for (int ring = 1; ring <= rings; ring++)
            {
                float r = ring * step;
                for (int a = 0; a < samples; a++)
                {
                    float ang = (a / (float)samples) * Mathf.PI * 2f;
                    Vector2 cand = new Vector2(
                        Mathf.Clamp(clampedDesired.x + Mathf.Cos(ang) * r, bounds.xMin + pad, bounds.xMax - pad),
                        Mathf.Clamp(clampedDesired.y + Mathf.Sin(ang) * r, bounds.yMin + pad, bounds.yMax - pad));
                    if (isPassable != null && !isPassable(cand)) continue;
                    if (IsFootprintClear(cand, radius, others, ignoreSquadId))
                    {
                        validSlot = cand;
                        return true;
                    }
                }
            }

            validSlot = clampedDesired;
            return false;
        }

        /// <summary>
        /// Computes non-overlapping lateral formation target slots perpendicular to facingDeg,
        /// avoiding both previously assigned slots in this batch and any stationary friendly footprints.
        /// </summary>
        public static Vector2[] SpreadFormationTargets(
            Vector2 baseDestination,
            float facingDeg,
            IReadOnlyList<float> squadRadii,
            IReadOnlyList<FootprintEntry> stationaryFriendlies,
            Rect mapBounds,
            Func<Vector2, bool> isPassable)
        {
            if (squadRadii == null || squadRadii.Count == 0)
                return Array.Empty<Vector2>();

            int count = squadRadii.Count;
            var outSlots = new Vector2[count];
            var occupied = new List<FootprintEntry>(count + (stationaryFriendlies != null ? stationaryFriendlies.Count : 0));
            if (stationaryFriendlies != null)
            {
                for (int i = 0; i < stationaryFriendlies.Count; i++)
                {
                    occupied.Add(stationaryFriendlies[i]);
                }
            }

            float rad = facingDeg * Mathf.Deg2Rad;
            Vector2 right = new Vector2(Mathf.Sin(rad), -Mathf.Cos(rad));

            // Compute centered lateral offsets using actual radii so wide squads never overlap.
            var offsets = new float[count];
            if (count > 1)
            {
                float totalSpan = 0f;
                for (int i = 1; i < count; i++)
                {
                    float gap = Mathf.Max(5.2f, squadRadii[i - 1] + squadRadii[i] + FormationGapPadding);
                    totalSpan += gap;
                    offsets[i] = totalSpan;
                }
                float half = totalSpan * 0.5f;
                for (int i = 0; i < count; i++) offsets[i] -= half;
            }

            for (int i = 0; i < count; i++)
            {
                float r = squadRadii[i];
                Vector2 rawSlot = baseDestination + right * offsets[i];
                FindNearestValidSlot(
                    rawSlot,
                    r,
                    mapBounds,
                    occupied,
                    ignoreSquadId: -1,
                    isPassable: isPassable,
                    out Vector2 finalSlot,
                    maxSearchRadius: 16f,
                    ringStep: 0.75f,
                    anglesPerRing: 16);
                outSlots[i] = finalSlot;
                occupied.Add(new FootprintEntry(-1000 - i, finalSlot, r));
            }

            return outSlots;
        }

        /// <summary>
        /// Evaluates whether an outgoing order courier may be dispatched for a squad.
        /// Enforces per-squad cooldown and always supersedes any older pending rider once allowed.
        /// </summary>
        public static bool EvaluateCourierDispatch(
            float battleTime,
            float lastDispatchTime,
            bool hasExistingPendingOrder,
            float cooldownSec,
            out float remainingCooldown,
            out bool shouldSupersedeExisting)
        {
            shouldSupersedeExisting = false;
            if (lastDispatchTime >= -0.0001f)
            {
                float elapsed = battleTime - lastDispatchTime;
                if (elapsed < cooldownSec - 0.0001f)
                {
                    remainingCooldown = Mathf.Max(0.05f, cooldownSec - elapsed);
                    return false;
                }
            }

            remainingCooldown = 0f;
            shouldSupersedeExisting = hasExistingPendingOrder;
            return true;
        }

        public static Vector2 ComputeFriendlyRetreatEdge(
            Faction faction,
            Vector2 currentPos,
            float mapWidth,
            float mapHeight,
            float edgeInset = RetreatEdgeInset)
        {
            float clampedInset = Mathf.Clamp(edgeInset, 1.0f, mapWidth * 0.25f);
            float targetX = faction == Faction.Player ? clampedInset : (mapWidth - clampedInset);
            float targetY = Mathf.Clamp(currentPos.y, 4.0f, mapHeight - 4.0f);
            return new Vector2(targetX, targetY);
        }

        public static bool IsAtFriendlyExitBorder(
            Faction faction,
            Vector2 pos,
            float mapWidth,
            float margin = RetreatExitBorderMargin)
        {
            if (faction == Faction.Player)
                return pos.x <= margin;
            return pos.x >= mapWidth - margin;
        }

        public static bool EvaluateWithdrawalOutcome(
            int totalPlayerCombat,
            int escapedPlayerCombat,
            int aliveActivePlayerCombat)
        {
            return totalPlayerCombat > 0 && aliveActivePlayerCombat == 0 && escapedPlayerCombat > 0;
        }
    }
}
