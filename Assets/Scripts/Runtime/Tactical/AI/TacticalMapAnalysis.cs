using System;
using System.Collections.Generic;
using UnityEngine;

namespace WarGame
{
    public enum AIDoctrine
    {
        SeizeHighGround,
        FlankEnvelopment,
        AggressiveAssault,
        AmbushAndCounter
    }

    /// <summary>
    /// Analyzes a procedural MapLayout using only public terrain geometry (hills, crossings,
    /// roads, forest density per wing) so the Enemy AI can formulate an adaptive battle plan.
    /// </summary>
    public class TacticalMapAnalysis
    {
        public AIDoctrine Doctrine { get; private set; }
        public readonly List<Vector2> KeyPoints = new List<Vector2>();
        public Vector2 PrimaryObjective { get; private set; }
        public Vector2 SecondaryObjective { get; private set; }
        public Vector2 BestArcherHighGround { get; private set; }
        public Vector2 BestCommanderOverlook { get; private set; }

        public float NorthOpenness { get; private set; }
        public float CenterOpenness { get; private set; }
        public float SouthOpenness { get; private set; }
        public float PreferredFlankY { get; private set; }

        public readonly List<Vector2> AmbushSpots = new List<Vector2>();

        public static TacticalMapAnalysis Analyze(BattlefieldMap map)
        {
            if (map == null || map.Layout == null) return null;
            return Analyze(map.Layout, map.CurrentSeed);
        }

        public static TacticalMapAnalysis Analyze(MapLayout layout, int seed)
        {
            var a = new TacticalMapAnalysis();
            if (layout == null) return a;

            var rng = new System.Random(unchecked(seed * 31 + 17));

            float mw = BattlefieldMap.MapWidth;
            float mh = BattlefieldMap.MapHeight;

            // 1. Sample wing openness across x in [28%..76%] for North, Center, South lanes
            a.NorthOpenness = SampleLaneOpenness(layout, mh * 0.6875f, mh * 0.9375f);
            a.CenterOpenness = SampleLaneOpenness(layout, mh * 0.34375f, mh * 0.65625f);
            a.SouthOpenness = SampleLaneOpenness(layout, mh * 0.0625f, mh * 0.3125f);
            a.PreferredFlankY = a.NorthOpenness >= a.SouthOpenness ? mh * 0.78f : mh * 0.22f;

            // 2. Identify Key Points via both Hills + continuous elevation scan, Crossings, and Roads
            Vector2 bestCentralHill = new Vector2(mw * 0.50f, mh * 0.50f);
            float bestCentralHillScore = -999f;
            Vector2 bestEastHill = layout.EastOverlook;
            float bestEastHillScore = -999f;

            for (int i = 0; i < layout.Hills.Count; i++)
            {
                Hill h = layout.Hills[i];
                float distToMid = Mathf.Abs(h.center.x - mw * 0.50f);
                float centralScore = h.height * 20f - distToMid * 0.65f;
                if (h.center.x >= mw * 0.34f && h.center.x <= mw * 0.68f && centralScore > bestCentralHillScore)
                {
                    bestCentralHillScore = centralScore;
                    bestCentralHill = ClampOpen(layout, h.center);
                }

                if (h.center.x >= mw * 0.52f && h.center.x <= mw * 0.84f)
                {
                    float eScore = h.height * 15f - Mathf.Abs(h.center.x - mw * 0.66f) * 0.4f;
                    if (eScore > bestEastHillScore)
                    {
                        bestEastHillScore = eScore;
                        bestEastHill = ClampOpen(layout, h.center);
                    }
                }

                if (h.center.x >= mw * 0.36f && h.center.x <= mw * 0.74f)
                {
                    a.KeyPoints.Add(ClampOpen(layout, h.center));
                }
            }

            // Also scan continuous elevation field for highest unobstructed ridge peaks
            float peakElevCentral = 0f;
            float peakElevEast = 0f;
            float scanStepX = mw * 0.06f;
            float scanStepY = mh * 0.09375f;
            for (float x = mw * 0.36f; x <= mw * 0.82f; x += scanStepX)
            {
                for (float y = mh * 0.125f; y <= mh * 0.875f; y += scanStepY)
                {
                    Vector2 sp = new Vector2(x, y);
                    TerrainInfo ti = layout.Evaluate(sp);
                    if (ti.impassable) continue;
                    if (x <= mw * 0.66f && ti.elevation > peakElevCentral)
                    {
                        peakElevCentral = ti.elevation;
                        float cScore = ti.elevation * 20f - Mathf.Abs(x - mw * 0.50f) * 0.6f;
                        if (cScore > bestCentralHillScore)
                        {
                            bestCentralHillScore = cScore;
                            bestCentralHill = ClampOpen(layout, sp);
                        }
                    }
                    if (x >= mw * 0.54f && ti.elevation > peakElevEast)
                    {
                        peakElevEast = ti.elevation;
                        float eScore = ti.elevation * 16f - Mathf.Abs(x - mw * 0.68f) * 0.35f;
                        if (eScore > bestEastHillScore)
                        {
                            bestEastHillScore = eScore;
                            bestEastHill = ClampOpen(layout, sp);
                        }
                    }
                }
            }

            if (layout.HasRiver && layout.Crossings.Count > 0)
            {
                for (int i = 0; i < layout.Crossings.Count; i++)
                {
                    Crossing cr = layout.Crossings[i];
                    Vector2 eastPerp = new Vector2(cr.cosA, cr.sinA);
                    Vector2 eastApproach = ClampOpen(layout, cr.center + eastPerp * (cr.halfExtents.x + 2.2f));
                    a.KeyPoints.Add(eastApproach);
                }
            }

            // Central road waypoints on riverless maps
            if (!layout.HasRiver)
            {
                for (int i = 0; i < layout.Roads.Count; i++)
                {
                    Vector2[] road = layout.Roads[i];
                    if (road == null || road.Length == 0) continue;
                    Vector2 mid = road[road.Length / 2];
                    if (mid.x >= mw * 0.34f && mid.x <= mw * 0.66f)
                        a.KeyPoints.Add(ClampOpen(layout, mid));
                }
            }

            if (a.KeyPoints.Count == 0)
                a.KeyPoints.Add(ClampOpen(layout, new Vector2(mw * 0.52f, mh * 0.50f)));

            // 3. Assign Primary / Secondary Objectives & Archer/Commander Overlooks
            if ((bestCentralHillScore >= 10f && (!layout.HasRiver || layout.Archetype == MapArchetype.HighlandRidge)))
            {
                a.PrimaryObjective = bestCentralHill;
                a.SecondaryObjective = ClampOpen(layout, new Vector2(mw * 0.52f, a.PreferredFlankY));
                a.BestArcherHighGround = bestEastHillScore > -900f ? bestEastHill : bestCentralHill + new Vector2(8f, 0f);
            }
            else if (layout.HasRiver && layout.Crossings.Count > 0)
            {
                Crossing prim = layout.Crossings[0];
                float bestBridgeScore = -999f;
                for (int i = 0; i < layout.Crossings.Count; i++)
                {
                    Crossing cr = layout.Crossings[i];
                    float score = (cr.type == CrossingType.Bridge ? 10f : 0f) - Vector2.Distance(cr.center, new Vector2(mw * 0.50f, mh * 0.50f)) * 0.2f;
                    if (score > bestBridgeScore)
                    {
                        bestBridgeScore = score;
                        prim = cr;
                    }
                }
                Vector2 pPerp = new Vector2(prim.cosA, prim.sinA);
                a.PrimaryObjective = ClampOpen(layout, prim.center + pPerp * (prim.halfExtents.x + 2.2f));

                Crossing sec = layout.Crossings[0];
                float maxDist = -1f;
                for (int i = 0; i < layout.Crossings.Count; i++)
                {
                    float d = Vector2.Distance(layout.Crossings[i].center, prim.center);
                    if (d > maxDist) { maxDist = d; sec = layout.Crossings[i]; }
                }
                Vector2 sPerp = new Vector2(sec.cosA, sec.sinA);
                a.SecondaryObjective = ClampOpen(layout, sec.center + sPerp * (sec.halfExtents.x + 2.2f));
                a.BestArcherHighGround = bestEastHillScore > -900f
                    ? bestEastHill
                    : ClampOpen(layout, prim.center + pPerp * 12f + new Vector2(2f, 0f));
            }
            else
            {
                a.PrimaryObjective = bestCentralHillScore >= 4f ? bestCentralHill : ClampOpen(layout, new Vector2(mw * 0.52f, mh * 0.50f));
                a.SecondaryObjective = ClampOpen(layout, new Vector2(mw * 0.52f, a.PreferredFlankY));
                a.BestArcherHighGround = bestEastHillScore > -900f
                    ? bestEastHill
                    : ClampOpen(layout, new Vector2(mw * 0.65f, mh * 0.50f));
            }

            a.BestCommanderOverlook = ClampOpen(layout, bestEastHillScore > -900f ? bestEastHill : layout.EastOverlook);

            // 4. Identify forest-edge ambush spots from explicit groves and continuous woodland belts
            for (int i = 0; i < layout.Forests.Count; i++)
            {
                Forest f = layout.Forests[i];
                if (f.center.x >= mw * 0.36f && f.center.x <= mw * 0.78f)
                {
                    Vector2 edge = f.center + new Vector2(f.radius * 0.65f, 0f);
                    if (layout.Evaluate(edge).impassable)
                        edge = ClampOpen(layout, f.center);
                    a.AmbushSpots.Add(edge);
                }
            }
            if (a.AmbushSpots.Count < 3)
            {
                for (float x = mw * 0.42f; x <= mw * 0.74f && a.AmbushSpots.Count < 4; x += mw * 0.08f)
                {
                    for (float y = mh * 0.15625f; y <= mh * 0.84375f && a.AmbushSpots.Count < 4; y += mh * 0.171875f)
                    {
                        Vector2 sp = new Vector2(x, y);
                        if (layout.Evaluate(sp).type == TerrainType.Forest)
                            a.AmbushSpots.Add(sp);
                    }
                }
            }

            // 5. Select AI Doctrine suited to actual analyzed geography (or preset archetype)
            double roll = rng.NextDouble();
            if (layout.IsTrueRandom)
            {
                float avgOpen = (a.NorthOpenness + a.CenterOpenness + a.SouthOpenness) / 3f;
                if (peakElevCentral >= 0.72f || bestCentralHillScore >= 12f)
                    a.Doctrine = roll < 0.55 ? AIDoctrine.SeizeHighGround : AIDoctrine.FlankEnvelopment;
                else if (avgOpen < 0.68f || a.AmbushSpots.Count >= 4)
                    a.Doctrine = roll < 0.55 ? AIDoctrine.AmbushAndCounter : AIDoctrine.FlankEnvelopment;
                else if (layout.HasRiver)
                    a.Doctrine = roll < 0.40 ? AIDoctrine.FlankEnvelopment : (roll < 0.72 ? AIDoctrine.SeizeHighGround : AIDoctrine.AggressiveAssault);
                else
                    a.Doctrine = roll < 0.52 ? AIDoctrine.FlankEnvelopment : AIDoctrine.AggressiveAssault;
            }
            else
            {
                switch (layout.Archetype)
                {
                    case MapArchetype.HighlandRidge:
                        a.Doctrine = roll < 0.65 ? AIDoctrine.SeizeHighGround : AIDoctrine.FlankEnvelopment;
                        break;
                    case MapArchetype.OpenSteppe:
                        a.Doctrine = roll < 0.55 ? AIDoctrine.FlankEnvelopment : AIDoctrine.AggressiveAssault;
                        break;
                    case MapArchetype.WoodedValley:
                        a.Doctrine = roll < 0.60 ? AIDoctrine.AmbushAndCounter : AIDoctrine.FlankEnvelopment;
                        break;
                    case MapArchetype.TwinDefiles:
                        a.Doctrine = roll < 0.55 ? AIDoctrine.FlankEnvelopment : AIDoctrine.AmbushAndCounter;
                        break;
                    default: // RiverCrossing
                        if (roll < 0.35) a.Doctrine = AIDoctrine.AggressiveAssault;
                        else if (roll < 0.70) a.Doctrine = AIDoctrine.FlankEnvelopment;
                        else a.Doctrine = AIDoctrine.SeizeHighGround;
                        break;
                }
            }

            return a;
        }

        /// <summary>
        /// Computes a wide lateral/rear flanking approach point around an engaged target
        /// so Cavalry executes hammer-and-anvil strikes instead of frontal charges.
        /// </summary>
        public static Vector2 ComputeFlankApproach(Vector2 attackerPos, Vector2 targetPos, float targetHeadingDeg,
            float preferredFlankY, MapLayout layout)
        {
            float rad = targetHeadingDeg * Mathf.Deg2Rad;
            Vector2 targetFwd = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
            Vector2 targetLeft = new Vector2(-targetFwd.y, targetFwd.x);
            Vector2 targetRight = -targetLeft;

            // Choose the flank side closer to attackerPos or preferredFlankY
            Vector2 leftFlank = targetPos + targetLeft * 9.5f - targetFwd * 5.0f;
            Vector2 rightFlank = targetPos + targetRight * 9.5f - targetFwd * 5.0f;
            Vector2 rearPoint = targetPos - targetFwd * 9.0f;

            // If attacker is already behind target (> 110 deg from target's front), charge straight in
            Vector2 toAttacker = (attackerPos - targetPos).normalized;
            if (Vector2.Angle(targetFwd, toAttacker) > 105f)
            {
                return ClampOpen(layout, targetPos);
            }

            // Pick closer & less obstructed lateral flank point
            float leftScore = Vector2.Distance(attackerPos, leftFlank) + Mathf.Abs(leftFlank.y - preferredFlankY) * 0.25f;
            float rightScore = Vector2.Distance(attackerPos, rightFlank) + Mathf.Abs(rightFlank.y - preferredFlankY) * 0.25f;

            Vector2 chosen = leftScore <= rightScore ? leftFlank : rightFlank;
            if (Vector2.Distance(attackerPos, chosen) < 5.5f)
            {
                chosen = rearPoint;
            }

            return ClampOpen(layout, chosen);
        }

        private static float SampleLaneOpenness(MapLayout layout, float minY, float maxY)
        {
            float mw = BattlefieldMap.MapWidth;
            int open = 0;
            int total = 0;
            float step = mw * 0.04f;
            for (float x = mw * 0.30f; x <= mw * 0.74f; x += step)
            {
                for (float y = minY; y <= maxY; y += 4f)
                {
                    TerrainInfo ti = layout.Evaluate(new Vector2(x, y));
                    total++;
                    if (!ti.impassable && ti.type != TerrainType.Forest)
                        open++;
                }
            }
            return total > 0 ? (float)open / total : 0.5f;
        }

        private static Vector2 ClampOpen(MapLayout layout, Vector2 pos)
        {
            Vector2 p = new Vector2(
                Mathf.Clamp(pos.x, 3.5f, BattlefieldMap.MapWidth - 3.5f),
                Mathf.Clamp(pos.y, 3.5f, BattlefieldMap.MapHeight - 3.5f));

            if (layout == null) return p;

            TerrainInfo ti = layout.Evaluate(p);
            if (!ti.impassable && ti.type != TerrainType.Forest) return p;

            // Nudge radially outward to find nearby passable non-forest ground (then any passable ground)
            for (float r = 1.5f; r <= 12f; r += 1.5f)
            {
                for (int k = 0; k < 12; k++)
                {
                    float ang = k * (Mathf.PI * 2f / 12f);
                    Vector2 probe = new Vector2(
                        Mathf.Clamp(p.x + Mathf.Cos(ang) * r, 3.5f, BattlefieldMap.MapWidth - 3.5f),
                        Mathf.Clamp(p.y + Mathf.Sin(ang) * r, 3.5f, BattlefieldMap.MapHeight - 3.5f));
                    TerrainInfo pti = layout.Evaluate(probe);
                    if (!pti.impassable && pti.type != TerrainType.Forest)
                        return probe;
                }
            }

            for (float r = 1.5f; r <= 12f; r += 1.5f)
            {
                for (int k = 0; k < 12; k++)
                {
                    float ang = k * (Mathf.PI * 2f / 12f);
                    Vector2 probe = new Vector2(
                        Mathf.Clamp(p.x + Mathf.Cos(ang) * r, 3.5f, BattlefieldMap.MapWidth - 3.5f),
                        Mathf.Clamp(p.y + Mathf.Sin(ang) * r, 3.5f, BattlefieldMap.MapHeight - 3.5f));
                    if (!layout.Evaluate(probe).impassable)
                        return probe;
                }
            }

            return !ti.impassable ? p : new Vector2(BattlefieldMap.MapWidth * 0.82f, BattlefieldMap.MapHeight * 0.50f);
        }
    }
}
