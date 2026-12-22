using System;
using System.Collections.Generic;
using UnityEngine;

namespace WarGame
{
    public static partial class BattlefieldGenerator
    {
        private static void BuildWildRoads(MapLayout layout, System.Random rng, float roadDensity, float twistChaos, LocalTerrainSnapshot local = default)
        {
            if (roadDensity <= 0.04f) return;

            int desiredExtraRoads = Mathf.Clamp(Mathf.RoundToInt(roadDensity * 4.5f), 1, 5);
            float curveMag = Mathf.Lerp(2.0f, 8.5f, twistChaos);

            // 1. If rivers exist, route perpendicular crossing roads out along their true edge directions
            if (layout.HasRiver && layout.Crossings.Count > 0)
            {
                for (int i = 0; i < layout.Crossings.Count; i++)
                {
                    Crossing cr = layout.Crossings[i];
                    Vector2 c = cr.center;
                    Vector2 perp = new Vector2(cr.cosA, cr.sinA);
                    float appDist = cr.halfExtents.x + 2.6f;

                    Vector2 backApp = c - perp * appDist;
                    Vector2 fwdApp = c + perp * appDist;

                    Vector2 backEdge = RayToSheetEdge(backApp, -perp);
                    Vector2 fwdEdge = RayToSheetEdge(fwdApp, perp);

                    Vector2 sideNrm = new Vector2(-perp.y, perp.x);
                    Vector2 midBack = NudgeClearOfLakes(layout, Vector2.Lerp(backApp, backEdge, 0.5f) + sideNrm * RandRange(rng, -curveMag * 0.6f, curveMag * 0.6f));
                    Vector2 midFwd = NudgeClearOfLakes(layout, Vector2.Lerp(fwdApp, fwdEdge, 0.5f) + sideNrm * RandRange(rng, -curveMag * 0.6f, curveMag * 0.6f));

                    var ctrl = new List<Vector2> { backEdge, midBack, backApp, c, fwdApp, midFwd, fwdEdge };
                    layout.Roads.Add(SampleCatmullRom(ctrl, 14));
                }
            }

            // 2. Add arbitrary-angle free highways & crossroads hubs
            int added = 0;
            int freeQuota = layout.HasRiver ? Mathf.Max(0, desiredExtraRoads - 2) : Mathf.Max(1, desiredExtraRoads);
            if (!layout.HasRiver && freeQuota >= 2 && roadDensity >= 0.45f && rng.NextDouble() < 0.72)
            {
                // Central or offset Crossroads Hub with 3-4 radiating diagonal/N-S/E-W tracks
                Vector2 hub = NudgeClearOfLakes(layout, new Vector2(RandRange(rng, 32f, 68f), RandRange(rng, 18f, 46f)));
                int spokes = roadDensity >= 0.75f ? 4 : 3;
                float baseAng = local.hasLocalTerrain
                    ? (local.roadAngleDeg * Mathf.Deg2Rad)
                    : RandRange(rng, 0f, Mathf.PI * 0.5f);
                for (int s = 0; s < spokes; s++)
                {
                    float ang = baseAng + s * (Mathf.PI * 2f / spokes) + RandRange(rng, -0.35f, 0.35f);
                    Vector2 dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                    Vector2 edge = RayToSheetEdge(hub, dir);
                    Vector2 perp = new Vector2(-dir.y, dir.x);
                    Vector2 mid = NudgeClearOfLakes(layout, Vector2.Lerp(hub, edge, 0.5f) + perp * RandRange(rng, -curveMag, curveMag));
                    layout.Roads.Add(SampleCatmullRom(new List<Vector2> { hub, mid, edge }, 12));
                }
                added += 2;
            }

            for (int r = added; r < freeQuota; r++)
            {
                if (layout.HasRiver)
                {
                    // Branch a wild diagonal/N-S spur off one existing road without blindly diving across rivers
                    if (layout.Roads.Count == 0) break;
                    Vector2[] baseRoad = layout.Roads[rng.Next(layout.Roads.Count)];
                    Vector2 anchor = baseRoad[rng.Next(Mathf.Min(baseRoad.Length - 1, baseRoad.Length / 4), (baseRoad.Length * 3) / 4)];
                    if (layout.WaterSignedDistance(anchor) < 3.5f) continue;

                    float ang = RandRange(rng, 0f, Mathf.PI * 2f);
                    Vector2 sDir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                    Vector2 edge = RayToSheetEdge(anchor, sDir);
                    Vector2 mid = Vector2.Lerp(anchor, edge, 0.5f);
                    if (layout.WaterSignedDistance(mid) < 2.2f || layout.WaterSignedDistance(Vector2.Lerp(anchor, edge, 0.25f)) < 2.2f)
                        continue;

                    Vector2 sNrm = new Vector2(-sDir.y, sDir.x);
                    mid = NudgeClearOfLakes(layout, mid + sNrm * RandRange(rng, -curveMag * 0.5f, curveMag * 0.5f));
                    layout.Roads.Add(SampleCatmullRom(new List<Vector2> { anchor, mid, edge }, 12));
                    continue;
                }

                // Riverless: unrestricted diagonal, North-South, or tilted highway across the map
                int style;
                if (local.hasLocalTerrain && r == added)
                {
                    float rAng = ((local.roadAngleDeg % 180f) + 180f) % 180f;
                    if (rAng <= 25f || rAng >= 155f) style = 0;
                    else if (rAng >= 65f && rAng <= 115f) style = 1;
                    else if (rAng < 65f) style = 2;
                    else style = 3;
                }
                else
                {
                    style = twistChaos >= 0.45f ? rng.Next(4) : rng.Next(2);
                }
                Vector2 pStart, pEnd;
                if (style == 0) // Horizontal / angled E-W
                {
                    pStart = new Vector2(-2f, RandRange(rng, 7f, 57f));
                    pEnd = new Vector2(102f, RandRange(rng, 7f, 57f));
                }
                else if (style == 1) // North-South trade road!
                {
                    pStart = new Vector2(RandRange(rng, 20f, 80f), -2f);
                    pEnd = new Vector2(RandRange(rng, 20f, 80f), 66f);
                }
                else if (style == 2) // SW -> NE Diagonal
                {
                    pStart = rng.Next(2) == 0 ? new Vector2(-2f, RandRange(rng, 6f, 24f)) : new Vector2(RandRange(rng, 8f, 34f), -2f);
                    pEnd = rng.Next(2) == 0 ? new Vector2(102f, RandRange(rng, 40f, 58f)) : new Vector2(RandRange(rng, 66f, 92f), 66f);
                }
                else // NW -> SE Diagonal
                {
                    pStart = rng.Next(2) == 0 ? new Vector2(-2f, RandRange(rng, 40f, 58f)) : new Vector2(RandRange(rng, 8f, 34f), 66f);
                    pEnd = rng.Next(2) == 0 ? new Vector2(102f, RandRange(rng, 6f, 24f)) : new Vector2(RandRange(rng, 66f, 92f), -2f);
                }

                Vector2 dir = (pEnd - pStart).normalized;
                Vector2 nrm = new Vector2(-dir.y, dir.x);
                Vector2 c1 = NudgeClearOfLakes(layout, Vector2.Lerp(pStart, pEnd, 0.33f) + nrm * RandRange(rng, -curveMag, curveMag));
                Vector2 c2 = NudgeClearOfLakes(layout, Vector2.Lerp(pStart, pEnd, 0.67f) + nrm * RandRange(rng, -curveMag, curveMag));
                layout.Roads.Add(SampleCatmullRom(new List<Vector2> { pStart, c1, c2, pEnd }, 14));
            }
        }

        private static Vector2 RayToSheetEdge(Vector2 start, Vector2 dir)
        {
            if (dir.sqrMagnitude < 1e-6f) dir = Vector2.right;
            dir.Normalize();

            float bestT = float.MaxValue;
            if (Mathf.Abs(dir.x) > 1e-4f)
            {
                float tx = ((dir.x > 0f ? 102f : -2f) - start.x) / dir.x;
                if (tx > 0f && tx < bestT) bestT = tx;
            }
            if (Mathf.Abs(dir.y) > 1e-4f)
            {
                float ty = ((dir.y > 0f ? 66f : -2f) - start.y) / dir.y;
                if (ty > 0f && ty < bestT) bestT = ty;
            }
            if (bestT > 300f) bestT = 80f;
            return start + dir * bestT;
        }

        private static void BuildConfiguredHills(MapLayout layout, System.Random rng, MapNameGenerator names,
            float hillIntensity, LocalTerrainSnapshot local = default)
        {
            if (hillIntensity < 0.08f)
            {
                layout.NoiseElevScale = 0f;
                layout.WestOverlook = new Vector2(28f, 32f);
                layout.EastOverlook = new Vector2(72f, 32f);
                return;
            }

            layout.NoiseElevScale = Mathf.Lerp(0.18f, 0.96f, hillIntensity);
            layout.NoiseElevFreq = RandRange(rng, 0.025f, 0.048f);
            layout.NoiseElevThreshold = Mathf.Lerp(0.66f, 0.42f, hillIntensity);
            layout.NoiseElevOffset = new Vector2(RandRange(rng, 0f, 300f), RandRange(rng, 0f, 300f));

            if (local.hasLocalTerrain)
            {
                float sx = Mathf.Clamp(local.slopeDirX, -1f, 1f);
                float sy = Mathf.Clamp(local.slopeDirY, -1f, 1f);
                layout.ElevTiltX = (sx * 0.42f + RandRange(rng, -0.08f, 0.08f)) * hillIntensity;
                layout.ElevTiltY = (sy * 0.42f + RandRange(rng, -0.08f, 0.08f)) * hillIntensity;

                int hillCount = Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(1f, 7f, hillIntensity)), 1, 7);
                BuildFreeHills(layout, rng, names, hillCount, highMax: hillIntensity >= 0.58f, biasX: sx, biasY: sy);
            }
            else
            {
                layout.ElevTiltX = RandRange(rng, -0.35f, 0.35f) * hillIntensity;
                layout.ElevTiltY = RandRange(rng, -0.35f, 0.35f) * hillIntensity;

                int hillCount = Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(1f, 7f, hillIntensity)), 1, 7);
                BuildFreeHills(layout, rng, names, hillCount, highMax: hillIntensity >= 0.58f);
            }
        }

        private static void BuildConfiguredForests(MapLayout layout, System.Random rng, MapNameGenerator names,
            float forestDensity, LocalTerrainSnapshot local = default)
        {
            if (forestDensity <= 0.02f)
            {
                layout.NoiseForestDensity = 0f;
                return;
            }

            float norm = Mathf.Clamp01(forestDensity / 0.65f);
            layout.NoiseForestDensity = Mathf.Lerp(0.28f, 1.0f, norm);
            layout.NoiseForestFreq = RandRange(rng, 0.036f, 0.056f);
            layout.NoiseForestThreshold = Mathf.Lerp(0.76f, 0.38f, Mathf.Pow(norm, 0.85f));
            layout.NoiseForestOffset = new Vector2(RandRange(rng, 0f, 300f), RandRange(rng, 0f, 300f));

            int groveCount = Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(1f, 15f, norm)), 1, 15);
            float groveMinR = Mathf.Lerp(2.6f, 4.4f, norm);
            float groveMaxR = Mathf.Lerp(3.6f, 6.4f, norm);
            float minForestGap = Mathf.Lerp(5.5f, 0.5f, norm);
            float minHillGap = Mathf.Lerp(4.2f, 1.2f, norm);

            if (local.hasLocalTerrain)
            {
                float bx = Mathf.Clamp(local.forestBiasX, -1f, 1f);
                float by = Mathf.Clamp(local.forestBiasY, -1f, 1f);
                layout.ForestBiasX = bx;
                layout.ForestBiasY = by;
                BuildForestGroves(layout, rng, names, groveCount, groveMinR, groveMaxR,
                    minForestGap: minForestGap, minHillGap: minHillGap,
                    pineChance: Mathf.Clamp01(local.pineRatio),
                    biasX: bx, biasY: by);
            }
            else
            {
                BuildForestGroves(layout, rng, names, groveCount, groveMinR, groveMaxR,
                    minForestGap: minForestGap, minHillGap: minHillGap,
                    pineChance: RandRange(rng, 0.20f, 0.70f));
            }
        }

        private static void BuildPresetMap(MapLayout layout, System.Random rng, MapNameGenerator names, MapArchetype archetype)
        {
            switch (archetype)
            {
                case MapArchetype.RiverCrossing:
                    BuildSplineRiver(layout, rng, names, RiverShapeKind.ShiftedVertical,
                        baseHalfWidth: 2.15f, twinDefiles: false, targetCrossings: rng.Next(3) == 0 ? 3 : 2);
                    break;
                case MapArchetype.TwinDefiles:
                    BuildSplineRiver(layout, rng, names, RiverShapeKind.ShiftedVertical,
                        baseHalfWidth: 2.45f, twinDefiles: true, targetCrossings: 2);
                    break;
                case MapArchetype.WoodedValley:
                    if (rng.NextDouble() < 0.35)
                        BuildSplineRiver(layout, rng, names, RiverShapeKind.Diagonal,
                            baseHalfWidth: 1.65f, twinDefiles: false, targetCrossings: 3);
                    else
                        layout.HasRiver = false;
                    break;
                default:
                    layout.HasRiver = false;
                    break;
            }

            if (layout.HasRiver)
                BuildCrossingRoads(layout, rng);
            else
                BuildOpenRoads(layout, rng, archetype == MapArchetype.WoodedValley ? 3 : 2,
                    addCrossroad: archetype == MapArchetype.OpenSteppe || archetype == MapArchetype.HighlandRidge);
            layout.BuildRoadAccelerator();

            BuildPresetHills(layout, rng, names, archetype);
            BuildPresetForests(layout, rng, names, archetype);

            GenerateFields(layout, rng, archetype == MapArchetype.OpenSteppe ? 14 : 10, archetype == MapArchetype.OpenSteppe ? 22 : 16);
            GenerateDecor(layout, rng);
            layout.TerrainSubtitle = MapLayout.GetArchetypeDisplayName(archetype);
        }

        /// <summary>
        /// Ensures NO road polyline passes through any Lake or Sea by subdividing dense spans,
        /// detouring inland segments smoothly around lakes/great-seas, and trimming coastal stubs.
        /// </summary>
        private static void CleanAndDetourRoadsAroundWater(MapLayout layout)
        {
            if (layout.Roads == null || layout.Roads.Count == 0) return;
            bool hasLakes = layout.Lakes != null && layout.Lakes.Count > 0;
            if (!hasLakes && !layout.HasSea) return;

            const float clearMargin = MapLayout.RoadHalfWidth + 2.0f;
            var cleaned = new List<Vector2[]>(layout.Roads.Count);

            for (int r = 0; r < layout.Roads.Count; r++)
            {
                Vector2[] poly = layout.Roads[r];
                if (poly == null || poly.Length < 2) continue;

                // 1. Subdivide long spans so spacing <= 1.1u
                var pts = new List<Vector2>(poly.Length * 2);
                pts.Add(poly[0]);
                for (int i = 1; i < poly.Length; i++)
                {
                    Vector2 a = poly[i - 1];
                    Vector2 b = poly[i];
                    float d = Vector2.Distance(a, b);
                    int sub = Mathf.Max(1, Mathf.CeilToInt(d / 1.1f));
                    for (int s = 1; s <= sub; s++)
                        pts.Add(Vector2.Lerp(a, b, (float)s / sub));
                }

                // 2. Monotonic angular-arc detour around Lakes & GreatMere (twice to catch chained lakes)
                if (hasLakes || layout.Sea.kind == SeaKind.GreatMere)
                {
                    DetourAroundInlandWaterBodies(layout, pts, clearMargin);
                    DetourAroundInlandWaterBodies(layout, pts, clearMargin);
                }

                // 3. Deflect/trim coastal sea intersections (NorthCoast / SouthCoast / CornerBay)
                if (layout.HasSea && layout.Sea.kind != SeaKind.GreatMere)
                {
                    TrimAndDeflectCoastalSea(layout, pts, MapLayout.RoadHalfWidth + 1.55f);
                }

                if (pts.Count < 3) continue;

                // 4. Constrained smoothing
                for (int pass = 0; pass < 2; pass++)
                {
                    for (int i = 1; i < pts.Count - 1; i++)
                    {
                        Vector2 cand = (pts[i - 1] + pts[i] * 2f + pts[i + 1]) * 0.25f;
                        if (layout.LakeDistance(cand, out _) >= clearMargin - 0.35f &&
                            (!layout.HasSea || layout.SeaSignedDistance(cand) >= MapLayout.RoadHalfWidth + 1.35f))
                        {
                            pts[i] = cand;
                        }
                    }
                }

                // 5. Subdivide & push any segment whose midpoint clips too close to any lake/sea (up to 4 passes)
                const float midClear = 1.25f;
                for (int pass = 0; pass < 4; pass++)
                {
                    bool changed = false;
                    var next = new List<Vector2>(pts.Count + 8);
                    for (int i = 0; i < pts.Count; i++)
                    {
                        Vector2 curPt = pts[i];
                        if (layout.LakeDistance(curPt, out _) < midClear || (layout.HasSea && layout.SeaSignedDistance(curPt) < midClear))
                        {
                            PushPointOutOfWater(layout, ref curPt, 0f, Vector2.up, clearMargin);
                            changed = true;
                        }

                        if (next.Count > 0)
                        {
                            Vector2 prevPt = next[next.Count - 1];
                            Vector2 mid = (prevPt + curPt) * 0.5f;
                            if (layout.LakeDistance(mid, out _) < midClear || (layout.HasSea && layout.SeaSignedDistance(mid) < midClear))
                            {
                                PushPointOutOfWater(layout, ref mid, 0f, Vector2.up, clearMargin);
                                next.Add(mid);
                                changed = true;
                            }
                        }
                        next.Add(curPt);
                    }
                    pts = next;
                    if (!changed) break;
                }

                var finalPts = new List<Vector2>(pts.Count);
                for (int i = 0; i < pts.Count; i++)
                {
                    if (layout.LakeDistance(pts[i], out _) > 0.35f && (!layout.HasSea || layout.SeaSignedDistance(pts[i]) > 0.35f))
                        finalPts.Add(pts[i]);
                }

                if (finalPts.Count >= 3)
                    cleaned.Add(finalPts.ToArray());
            }

            layout.Roads.Clear();
            layout.Roads.AddRange(cleaned);
        }

        private static void DetourAroundInlandWaterBodies(MapLayout layout, List<Vector2> pts, float clearMargin)
        {
            int n = pts.Count;
            int i = 0;
            while (i < n)
            {
                bool hitLake = layout.LakeDistance(pts[i], out int lIdx) < clearMargin;
                bool hitMere = layout.Sea.kind == SeaKind.GreatMere && layout.SeaSignedDistance(pts[i]) < clearMargin;
                if (!hitLake && !hitMere) { i++; continue; }

                int start = i;
                while (i < n && (layout.LakeDistance(pts[i], out _) < clearMargin ||
                                 (layout.Sea.kind == SeaKind.GreatMere && layout.SeaSignedDistance(pts[i]) < clearMargin)))
                {
                    i++;
                }
                int end = i - 1;

                Vector2 bodyCenter = hitLake && lIdx >= 0 ? layout.Lakes[lIdx].center : layout.Sea.center;
                float approxR = hitLake && lIdx >= 0
                    ? Mathf.Max(layout.Lakes[lIdx].rx, layout.Lakes[lIdx].ry) + clearMargin
                    : Mathf.Max(layout.Sea.rx, layout.Sea.ry) + clearMargin;

                Vector2 entry = pts[Mathf.Max(0, start - 1)];
                Vector2 exit = pts[Mathf.Min(n - 1, end + 1)];
                float a0 = Mathf.Atan2(entry.y - bodyCenter.y, entry.x - bodyCenter.x);
                float a1 = Mathf.Atan2(exit.y - bodyCenter.y, exit.x - bodyCenter.x);
                float delta = Mathf.DeltaAngle(a0 * Mathf.Rad2Deg, a1 * Mathf.Rad2Deg) * Mathf.Deg2Rad;

                int span = Mathf.Max(1, end - start);
                for (int k = start; k <= end; k++)
                {
                    float frac = span > 0 ? (float)(k - start) / span : 0.5f;
                    float ang = a0 + delta * frac;
                    Vector2 p = new Vector2(
                        Mathf.Clamp(bodyCenter.x + Mathf.Cos(ang) * approxR, -1.5f, 101.5f),
                        Mathf.Clamp(bodyCenter.y + Mathf.Sin(ang) * approxR, -1.5f, 65.5f));
                    PushPointOutOfWater(layout, ref p, 0f, Vector2.up, clearMargin);
                    pts[k] = p;
                }
            }
        }

        private static void TrimAndDeflectCoastalSea(MapLayout layout, List<Vector2> pts, float shoreClear)
        {
            while (pts.Count > 0 && layout.SeaSignedDistance(pts[0]) < shoreClear)
                pts.RemoveAt(0);
            while (pts.Count > 0 && layout.SeaSignedDistance(pts[pts.Count - 1]) < shoreClear)
                pts.RemoveAt(pts.Count - 1);

            for (int i = 0; i < pts.Count; i++)
            {
                if (layout.SeaSignedDistance(pts[i]) < shoreClear)
                {
                    Vector2 p = pts[i];
                    PushPointOutOfWater(layout, ref p, 0f, Vector2.zero, shoreClear);
                    pts[i] = p;
                }
            }
        }

        private static void PushPointOutOfWater(MapLayout layout, ref Vector2 p, float biasWeight, Vector2 biasDir, float clearMargin)
        {
            const float eps = 0.6f;
            for (int step = 0; step < 20; step++)
            {
                float dLake = layout.LakeDistance(p, out int lIdx);
                float dSea = layout.HasSea ? layout.SeaSignedDistance(p) : 999f;
                bool useLake = dLake <= dSea;
                float d = useLake ? dLake : dSea;
                if (d >= clearMargin) break;

                float gx, gy;
                if (useLake)
                {
                    gx = layout.LakeDistance(new Vector2(p.x + eps, p.y), out _) - layout.LakeDistance(new Vector2(p.x - eps, p.y), out _);
                    gy = layout.LakeDistance(new Vector2(p.x, p.y + eps), out _) - layout.LakeDistance(new Vector2(p.x, p.y - eps), out _);
                }
                else
                {
                    gx = layout.SeaSignedDistance(new Vector2(p.x + eps, p.y)) - layout.SeaSignedDistance(new Vector2(p.x - eps, p.y));
                    gy = layout.SeaSignedDistance(new Vector2(p.x, p.y + eps)) - layout.SeaSignedDistance(new Vector2(p.x, p.y - eps));
                }

                Vector2 grad = new Vector2(gx, gy);
                if (grad.sqrMagnitude < 1e-5f)
                {
                    Vector2 c = useLake && lIdx >= 0 ? layout.Lakes[lIdx].center : layout.Sea.center;
                    grad = (p - c);
                    if (grad.sqrMagnitude < 1e-4f) grad = Vector2.up;
                }
                grad.Normalize();

                Vector2 dir = (grad + biasDir * biasWeight).normalized;
                float pushStep = Mathf.Clamp((clearMargin - d) * 0.65f + 0.45f, 0.5f, 2.2f);
                p += dir * pushStep;
                p.x = Mathf.Clamp(p.x, -1.5f, 101.5f);
                p.y = Mathf.Clamp(p.y, -1.5f, 65.5f);
            }
        }

        private enum RiverShapeKind
        {
            ShiftedVertical,
            Diagonal,
            CurvedArc
        }

    }
}
