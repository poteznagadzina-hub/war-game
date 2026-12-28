using System;
using System.Collections.Generic;
using UnityEngine;

namespace WarGame
{
    public static partial class BattlefieldGenerator
    {
        private static void BuildSplineRiver(MapLayout layout, System.Random rng, MapNameGenerator names,
            RiverShapeKind shape, float baseHalfWidth, bool twinDefiles, int targetCrossings)
        {
            layout.HasRiver = true;
            layout.River = new RiverParams
            {
                widthPhase = RandRange(rng, 0f, 6.283185f),
                baseHalfWidth = baseHalfWidth
            };

            List<Vector2> ctrl = new List<Vector2>(6);
            if (twinDefiles)
            {
                float bx = RandRange(rng, 47.5f, 52.5f);
                layout.RiverBaseX = bx;
                ctrl.Add(new Vector2(bx + RandRange(rng, -3f, 3f), -8f));
                ctrl.Add(new Vector2(bx + RandRange(rng, -3.5f, 3.5f), 14f));
                ctrl.Add(new Vector2(bx + RandRange(rng, -4.5f, 4.5f), 32f));
                ctrl.Add(new Vector2(bx + RandRange(rng, -3.5f, 3.5f), 50f));
                ctrl.Add(new Vector2(bx + RandRange(rng, -3f, 3f), 72f));
            }
            else if (shape == RiverShapeKind.ShiftedVertical)
            {
                float bx = layout.IsTrueRandom ? RandRange(rng, 31f, 69f) : RandRange(rng, 46f, 54f);
                layout.RiverBaseX = bx;
                float swing = layout.IsTrueRandom ? 8.5f : 4.2f;
                ctrl.Add(new Vector2(Mathf.Clamp(bx + RandRange(rng, -5f, 5f), 26f, 74f), -8f));
                ctrl.Add(new Vector2(Mathf.Clamp(bx + RandRange(rng, -swing, swing), 27f, 73f), 12f));
                ctrl.Add(new Vector2(Mathf.Clamp(bx + RandRange(rng, -swing, swing), 28f, 72f), 32f));
                ctrl.Add(new Vector2(Mathf.Clamp(bx + RandRange(rng, -swing, swing), 27f, 73f), 52f));
                ctrl.Add(new Vector2(Mathf.Clamp(bx + RandRange(rng, -5f, 5f), 26f, 74f), 72f));
            }
            else if (shape == RiverShapeKind.Diagonal)
            {
                bool swToNe = rng.Next(2) == 0;
                float xSouth = swToNe ? RandRange(rng, 25f, 40f) : RandRange(rng, 60f, 75f);
                float xNorth = swToNe ? RandRange(rng, 60f, 75f) : RandRange(rng, 25f, 40f);
                layout.RiverBaseX = (xSouth + xNorth) * 0.5f;
                ctrl.Add(new Vector2(xSouth, -8f));
                for (int i = 1; i <= 3; i++)
                {
                    float t = i * 0.25f;
                    float y = Mathf.Lerp(-8f, 72f, t);
                    float x = Mathf.Lerp(xSouth, xNorth, t) + RandRange(rng, -6.5f, 6.5f);
                    Vector2 p = PushAwayFromDeployAndCompass(new Vector2(x, y));
                    ctrl.Add(p);
                }
                ctrl.Add(new Vector2(xNorth, 72f));
            }
            else // CurvedArc
            {
                bool bendEast = rng.Next(2) == 0;
                float startX = bendEast ? RandRange(rng, 30f, 43f) : RandRange(rng, 57f, 70f);
                float midX = bendEast ? RandRange(rng, 57f, 68f) : RandRange(rng, 32f, 43f);
                float endX = bendEast ? RandRange(rng, 31f, 46f) : RandRange(rng, 54f, 69f);
                layout.RiverBaseX = (startX + midX + endX) / 3f;

                ctrl.Add(new Vector2(startX, -8f));
                ctrl.Add(PushAwayFromDeployAndCompass(new Vector2(Mathf.Lerp(startX, midX, 0.55f) + RandRange(rng, -3f, 3f), 12f)));
                ctrl.Add(PushAwayFromDeployAndCompass(new Vector2(midX, 32f + RandRange(rng, -5f, 5f))));
                ctrl.Add(PushAwayFromDeployAndCompass(new Vector2(Mathf.Lerp(midX, endX, 0.45f) + RandRange(rng, -3f, 3f), 52f)));
                ctrl.Add(new Vector2(endX, 72f));
            }

            Vector2[] sampled = SampleCatmullRom(ctrl, 22);
            layout.RiverPath.Clear();
            layout.RiverWidths.Clear();
            for (int i = 0; i < sampled.Length; i++)
            {
                float t = (float)i / (sampled.Length - 1);
                float hw = baseHalfWidth
                    + 0.30f * Mathf.Sin(t * 14.0f + layout.River.widthPhase)
                    + 0.18f * Mathf.Cos(t * 27.0f + layout.River.widthPhase * 0.7f);
                layout.RiverPath.Add(sampled[i]);
                layout.RiverWidths.Add(Mathf.Max(1.1f, hw));
            }
            layout.BuildRiverAccelerator();

            PlaceSplineCrossings(layout, rng, names, twinDefiles, targetCrossings);
        }

        private static void BuildSea(MapLayout layout, System.Random rng, MapNameGenerator names,
            SeaMode mode, LocalTerrainSnapshot local = default)
        {
            if (local.hasLocalTerrain)
            {
                if (!local.hasLocalSea && (mode == SeaMode.None || mode == SeaMode.Random))
                {
                    layout.Sea = new SeaBody { kind = SeaKind.None };
                    return;
                }

                if (local.hasLocalSea)
                {
                    float sx = Mathf.Clamp(local.seaDirX, -1f, 1f);
                    float sy = Mathf.Clamp(local.seaDirY, -1f, 1f);
                    float cov = Mathf.Clamp01(local.waterCoverage);

                    if (mode == SeaMode.GreatSea || (cov >= 0.55f && Mathf.Abs(sx) < 0.35f && Mathf.Abs(sy) < 0.35f))
                    {
                        float rx = RandRange(rng, 11.5f, 16.0f);
                        float ry = RandRange(rng, 9.0f, 12.5f);
                        Vector2 center = new Vector2(
                            Mathf.Clamp(50f + sx * 10f + RandRange(rng, -4f, 4f), 40f, 60f),
                            Mathf.Clamp(32f + sy * 10f + RandRange(rng, -6f, 6f), 18f, 46f));
                        float rot = RandRange(rng, 0f, Mathf.PI);
                        layout.Sea = new SeaBody
                        {
                            kind = SeaKind.GreatMere,
                            center = center,
                            rx = rx,
                            ry = ry,
                            rotation = rot,
                            cosRot = Mathf.Cos(rot),
                            sinRot = Mathf.Sin(rot),
                            labelPos = center,
                            name = names.NextSeaName()
                        };
                        return;
                    }

                    if (sy > 0.35f && Mathf.Abs(sx) < 0.65f)
                    {
                        float shoreY = RandRange(rng, 46.5f, 52.0f);
                        layout.Sea = new SeaBody
                        {
                            kind = SeaKind.NorthCoast,
                            shoreBaseY = shoreY,
                            a1 = RandRange(rng, 2.0f, 3.8f),
                            f1 = RandRange(rng, 0.06f, 0.11f),
                            p1 = RandRange(rng, 0f, 6.283185f),
                            a2 = RandRange(rng, 0.8f, 1.8f),
                            f2 = RandRange(rng, 0.15f, 0.24f),
                            p2 = RandRange(rng, 0f, 6.283185f),
                            labelPos = new Vector2(RandRange(rng, 32f, 68f), Mathf.Min(59.5f, shoreY + 7.5f)),
                            name = names.NextSeaName()
                        };
                        return;
                    }

                    if (sy < -0.35f && Mathf.Abs(sx) < 0.65f)
                    {
                        float shoreY = RandRange(rng, 12.0f, 17.5f);
                        layout.Sea = new SeaBody
                        {
                            kind = SeaKind.SouthCoast,
                            shoreBaseY = shoreY,
                            a1 = RandRange(rng, 2.0f, 3.8f),
                            f1 = RandRange(rng, 0.06f, 0.11f),
                            p1 = RandRange(rng, 0f, 6.283185f),
                            a2 = RandRange(rng, 0.8f, 1.8f),
                            f2 = RandRange(rng, 0.15f, 0.24f),
                            p2 = RandRange(rng, 0f, 6.283185f),
                            labelPos = new Vector2(RandRange(rng, 32f, 68f), Mathf.Max(5.0f, shoreY - 6.5f)),
                            name = names.NextSeaName()
                        };
                        return;
                    }

                    // Diagonal or East/West coast -> CornerBay oriented toward matching corner (deploy-safe)
                    bool isNorth = sy > 0.05f ? true : (sy < -0.05f ? false : rng.Next(2) == 0);
                    bool isEast = sx >= 0f;
                    Vector2 c;
                    if (!isEast && isNorth) c = new Vector2(RandRange(rng, 10f, 26f), RandRange(rng, 61.5f, 66f));      // NW
                    else if (isEast && isNorth) c = new Vector2(RandRange(rng, 74f, 90f), RandRange(rng, 61.5f, 66f));  // NE
                    else if (!isEast && !isNorth) c = new Vector2(RandRange(rng, 10f, 26f), RandRange(rng, -2f, 2.5f)); // SW
                    else c = new Vector2(RandRange(rng, 58f, 75f), RandRange(rng, -2f, 2.5f));                          // SE clear of compass

                    float scale = Mathf.Lerp(0.85f, 1.05f, cov);
                    float bayRx = RandRange(rng, 24f, 31f) * scale;
                    float bayRy = RandRange(rng, 16f, 21f) * scale;
                    float bayRot = RandRange(rng, -0.32f, 0.32f);
                    Vector2 lbl = new Vector2(
                        Mathf.Clamp(c.x + (c.x < 50f ? 6f : -6f), 14f, 82f),
                        Mathf.Clamp(c.y > 32f ? 56f : 7f, 6f, 58f));
                    layout.Sea = new SeaBody
                    {
                        kind = SeaKind.CornerBay,
                        center = c,
                        rx = bayRx,
                        ry = bayRy,
                        rotation = bayRot,
                        cosRot = Mathf.Cos(bayRot),
                        sinRot = Mathf.Sin(bayRot),
                        labelPos = lbl,
                        name = names.NextSeaName()
                    };
                    return;
                }
            }

            if (mode == SeaMode.None || mode == SeaMode.Random)
            {
                layout.Sea = new SeaBody { kind = SeaKind.None };
                return;
            }

            if (mode == SeaMode.Coast)
            {
                bool north = rng.Next(2) == 0;
                float shoreY = north ? RandRange(rng, 45.5f, 52.0f) : RandRange(rng, 12.0f, 18.5f);
                layout.Sea = new SeaBody
                {
                    kind = north ? SeaKind.NorthCoast : SeaKind.SouthCoast,
                    shoreBaseY = shoreY,
                    a1 = RandRange(rng, 2.2f, 4.2f),
                    f1 = RandRange(rng, 0.06f, 0.11f),
                    p1 = RandRange(rng, 0f, 6.283185f),
                    a2 = RandRange(rng, 0.9f, 2.0f),
                    f2 = RandRange(rng, 0.15f, 0.24f),
                    p2 = RandRange(rng, 0f, 6.283185f),
                    labelPos = new Vector2(RandRange(rng, 32f, 68f), north ? Mathf.Min(59.5f, shoreY + 7.5f) : Mathf.Max(5.0f, shoreY - 6.5f)),
                    name = names.NextSeaName()
                };
                return;
            }

            if (mode == SeaMode.Bay)
            {
                int corner = rng.Next(4);
                Vector2 c;
                switch (corner)
                {
                    case 0: c = new Vector2(RandRange(rng, 10f, 28f), RandRange(rng, 61f, 66f)); break; // NW
                    case 1: c = new Vector2(RandRange(rng, 72f, 90f), RandRange(rng, 61f, 66f)); break; // NE
                    case 2: c = new Vector2(RandRange(rng, 10f, 28f), RandRange(rng, -2f, 3f)); break;  // SW
                    default: c = new Vector2(RandRange(rng, 58f, 76f), RandRange(rng, -2f, 3f)); break; // SE clear of compass
                }
                float rx = RandRange(rng, 25f, 35f);
                float ry = RandRange(rng, 17f, 23f);
                float rot = RandRange(rng, -0.35f, 0.35f);
                Vector2 lbl = new Vector2(
                    Mathf.Clamp(c.x + (c.x < 50f ? 6f : -6f), 14f, 82f),
                    Mathf.Clamp(c.y > 32f ? 56f : 7f, 6f, 58f));
                layout.Sea = new SeaBody
                {
                    kind = SeaKind.CornerBay,
                    center = c,
                    rx = rx,
                    ry = ry,
                    rotation = rot,
                    cosRot = Mathf.Cos(rot),
                    sinRot = Mathf.Sin(rot),
                    labelPos = lbl,
                    name = names.NextSeaName()
                };
                return;
            }

            // SeaMode.GreatSea
            {
                float rx = RandRange(rng, 11.5f, 16.5f);
                float ry = RandRange(rng, 9.0f, 13.0f);
                Vector2 center = new Vector2(RandRange(rng, 42f, 58f), RandRange(rng, 18f, 46f));
                float rot = RandRange(rng, 0f, Mathf.PI);
                layout.Sea = new SeaBody
                {
                    kind = SeaKind.GreatMere,
                    center = center,
                    rx = rx,
                    ry = ry,
                    rotation = rot,
                    cosRot = Mathf.Cos(rot),
                    sinRot = Mathf.Sin(rot),
                    labelPos = center,
                    name = names.NextSeaName()
                };
            }
        }

        private static Vector2 PushAwayFromDeployAndCompass(Vector2 p)
        {
            Vector2 west = new Vector2(16f, 32f);
            Vector2 east = new Vector2(84f, 32f);
            if (Vector2.Distance(p, west) < 12.5f)
                p = west + (p - west).normalized * 12.5f;
            if (Vector2.Distance(p, east) < 12.5f)
                p = east + (p - east).normalized * 12.5f;
            if (p.x > 82f && p.y < 14f)
                p.x = 80f;
            return p;
        }

        private static void PlaceSplineCrossings(MapLayout layout, System.Random rng, MapNameGenerator names,
            bool twinDefiles, int targetCrossings)
        {
            var candidates = new List<int>();
            int n = layout.RiverPath.Count;
            for (int i = 4; i < n - 4; i++)
            {
                Vector2 p = layout.RiverPath[i];
                if (p.x < 24f || p.x > 76f || p.y < 8.5f || p.y > 55.5f)
                    continue;
                if (Vector2.Distance(p, new Vector2(16f, 32f)) < 11.5f) continue;
                if (Vector2.Distance(p, new Vector2(84f, 32f)) < 11.5f) continue;
                if (p.x > 84f && p.y < 14f) continue;
                if (layout.HasSea && layout.SeaSignedDistance(p) < 4.5f) continue;
                candidates.Add(i);
            }

            if (candidates.Count < 2)
                return;

            var chosen = new List<int>(targetCrossings);
            if (twinDefiles)
            {
                int lowIdx = candidates[Mathf.Clamp(Mathf.RoundToInt(candidates.Count * 0.14f), 0, candidates.Count - 1)];
                int highIdx = candidates[Mathf.Clamp(Mathf.RoundToInt(candidates.Count * 0.86f), 0, candidates.Count - 1)];
                chosen.Add(lowIdx);
                if (highIdx != lowIdx) chosen.Add(highIdx);
            }
            else
            {
                for (int tries = 0; tries < 240 && chosen.Count < targetCrossings; tries++)
                {
                    int idx = candidates[rng.Next(candidates.Count)];
                    Vector2 p = layout.RiverPath[idx];
                    bool tooClose = false;
                    for (int j = 0; j < chosen.Count; j++)
                    {
                        if (Vector2.Distance(p, layout.RiverPath[chosen[j]]) < 13.8f)
                        {
                            tooClose = true;
                            break;
                        }
                    }
                    if (!tooClose) chosen.Add(idx);
                }
            }

            chosen.Sort();

            for (int i = 0; i < chosen.Count; i++)
            {
                int idx = chosen[i];
                Vector2 center = layout.RiverPath[idx];
                Vector2 tan = (layout.RiverPath[Mathf.Min(n - 1, idx + 2)] - layout.RiverPath[Mathf.Max(0, idx - 2)]).normalized;
                Vector2 perp = new Vector2(-tan.y, tan.x);
                if (perp.x < 0f) perp = -perp;

                float angle = Mathf.Atan2(perp.y, perp.x);
                float hw = layout.RiverWidths[idx];
                layout.Crossings.Add(new Crossing
                {
                    type = CrossingType.Bridge,
                    center = center,
                    halfExtents = new Vector2(hw + 1.55f, 2.25f),
                    angleRad = angle,
                    cosA = Mathf.Cos(angle),
                    sinA = Mathf.Sin(angle),
                    name = names.NextBridgeName()
                });
            }
        }

        private static void BuildLakes(MapLayout layout, System.Random rng, MapNameGenerator names, int targetLakes)
        {
            if (targetLakes <= 0) return;
            Vector2 westCmd = new Vector2(16f, 32f);
            Vector2 eastCmd = new Vector2(84f, 32f);

            for (int tries = 0; tries < 200 && layout.Lakes.Count < targetLakes; tries++)
            {
                float rx = RandRange(rng, 4.4f, 8.8f);
                float ry = RandRange(rng, 3.2f, 6.5f);
                float maxR = Mathf.Max(rx, ry);
                Vector2 c = new Vector2(RandRange(rng, 24f, 76f), RandRange(rng, 10f, 54f));

                if (Vector2.Distance(c, westCmd) < maxR + 9.5f) continue;
                if (Vector2.Distance(c, eastCmd) < maxR + 9.5f) continue;
                if (Vector2.Distance(c, new Vector2(94f, 4.8f)) < maxR + 7f) continue;
                if (layout.HasRiver && layout.RiverDistance(c) < maxR + 6.5f) continue;
                if (layout.HasSea && layout.SeaSignedDistance(c) < maxR + 5.5f) continue;

                bool conflict = false;
                for (int i = 0; i < layout.Crossings.Count; i++)
                {
                    if (Vector2.Distance(c, layout.Crossings[i].center) < maxR + 7.5f)
                    {
                        conflict = true;
                        break;
                    }
                }
                for (int i = 0; !conflict && i < layout.Lakes.Count; i++)
                {
                    Lake o = layout.Lakes[i];
                    if (Vector2.Distance(c, o.center) < maxR + Mathf.Max(o.rx, o.ry) + 6f)
                        conflict = true;
                }
                if (conflict) continue;

                float rot = RandRange(rng, 0f, Mathf.PI);
                layout.Lakes.Add(new Lake
                {
                    center = c,
                    rx = rx,
                    ry = ry,
                    rotation = rot,
                    cosRot = Mathf.Cos(rot),
                    sinRot = Mathf.Sin(rot),
                    name = names.NextLakeName()
                });
            }
        }

        private static Vector2 NudgeClearOfLakes(MapLayout layout, Vector2 p)
        {
            for (int i = 0; i < layout.Lakes.Count; i++)
            {
                Lake l = layout.Lakes[i];
                float clearR = Mathf.Max(l.rx, l.ry) + 3.0f;
                Vector2 d = p - l.center;
                if (d.magnitude < clearR)
                {
                    if (d.sqrMagnitude < 0.01f) d = Vector2.up;
                    p = l.center + d.normalized * clearR;
                    p.x = Mathf.Clamp(p.x, 4f, 96f);
                    p.y = Mathf.Clamp(p.y, 4f, 60f);
                }
            }
            return p;
        }

        private static void BuildCrossingRoads(MapLayout layout, System.Random rng)
        {
            for (int i = 0; i < layout.Crossings.Count; i++)
            {
                Crossing cr = layout.Crossings[i];
                Vector2 c = cr.center;
                Vector2 perp = new Vector2(cr.cosA, cr.sinA);
                float approachDist = cr.halfExtents.x + 2.8f;

                Vector2 westApp = c - perp * approachDist;
                Vector2 eastApp = c + perp * approachDist;
                westApp.y = Mathf.Clamp(westApp.y, 3f, 61f);
                eastApp.y = Mathf.Clamp(eastApp.y, 3f, 61f);

                float yw = Mathf.Clamp(westApp.y + RandRange(rng, -9f, 9f), 5.5f, 58.5f);
                float ye = Mathf.Clamp(eastApp.y + RandRange(rng, -9f, 9f), 5.5f, 58.5f);

                Vector2 midW = NudgeClearOfLakes(layout, new Vector2(Mathf.Max(6f, westApp.x * 0.45f),
                    Mathf.Clamp((yw + westApp.y) * 0.5f + RandRange(rng, -4f, 4f), 4f, 60f)));
                Vector2 midE = NudgeClearOfLakes(layout, new Vector2(Mathf.Min(94f, eastApp.x + (100f - eastApp.x) * 0.55f),
                    Mathf.Clamp((ye + eastApp.y) * 0.5f + RandRange(rng, -4f, 4f), 4f, 60f)));

                var ctrl = new List<Vector2>
                {
                    new Vector2(-2f, yw),
                    midW,
                    westApp,
                    c,
                    eastApp,
                    midE,
                    new Vector2(102f, ye)
                };

                layout.Roads.Add(SampleCatmullRom(ctrl, 14));
            }

            AddFlankConnectors(layout, rng, layout.Roads.Count, 0.78);
        }

        private static void BuildOpenRoads(MapLayout layout, System.Random rng, int roadCount, bool addCrossroad)
        {
            float[] bands = roadCount >= 3
                ? new[] { RandRange(rng, 11f, 18f), RandRange(rng, 28f, 36f), RandRange(rng, 46f, 53f) }
                : (roadCount == 2 ? new[] { RandRange(rng, 14f, 23f), RandRange(rng, 41f, 50f) }
                                  : new[] { RandRange(rng, 24f, 40f) });

            for (int i = 0; i < roadCount; i++)
            {
                float yBase = bands[i];
                float yw = Mathf.Clamp(yBase + RandRange(rng, -6.5f, 6.5f), 6f, 58f);
                float ym = Mathf.Clamp(yBase + RandRange(rng, -7.5f, 7.5f), 8f, 56f);
                float ye = Mathf.Clamp(yBase + RandRange(rng, -6.5f, 6.5f), 6f, 58f);

                var ctrl = new List<Vector2>
                {
                    new Vector2(-2f, yw),
                    NudgeClearOfLakes(layout, new Vector2(26f, Mathf.Clamp((yw + ym) * 0.5f + RandRange(rng, -4f, 4f), 5f, 59f))),
                    NudgeClearOfLakes(layout, new Vector2(50f + RandRange(rng, -6f, 6f), ym)),
                    NudgeClearOfLakes(layout, new Vector2(74f, Mathf.Clamp((ye + ym) * 0.5f + RandRange(rng, -4f, 4f), 5f, 59f))),
                    new Vector2(102f, ye)
                };
                layout.Roads.Add(SampleCatmullRom(ctrl, 14));
            }

            AddFlankConnectors(layout, rng, roadCount, 0.85);

            if (roadCount >= 2 && addCrossroad)
            {
                float cx = RandRange(rng, 38f, 62f);
                Vector2 pa = ClosestPointByX(layout.Roads[0], cx);
                Vector2 pb = ClosestPointByX(layout.Roads[1], cx + RandRange(rng, -6f, 6f));
                Vector2 mid = NudgeClearOfLakes(layout, (pa + pb) * 0.5f + new Vector2(RandRange(rng, -4f, 4f), 0f));
                layout.Roads.Add(SampleCatmullRom(new List<Vector2> { pa, mid, pb }, 12));
            }
        }

        private static void AddFlankConnectors(MapLayout layout, System.Random rng, int mainRoadCount, double chance)
        {
            for (int side = 0; side < 2; side++)
            {
                if (mainRoadCount >= 2 && rng.NextDouble() < chance)
                {
                    int idx = rng.Next(mainRoadCount - 1);
                    Vector2[] ra = layout.Roads[idx];
                    Vector2[] rb = layout.Roads[idx + 1];
                    float xa = side == 0 ? RandRange(rng, 14f, 30f) : RandRange(rng, 70f, 86f);
                    float xb = Mathf.Clamp(xa + RandRange(rng, -5.5f, 5.5f), side == 0 ? 10f : 65f, side == 0 ? 35f : 90f);

                    Vector2 pa = ClosestPointByX(ra, xa);
                    Vector2 pb = ClosestPointByX(rb, xb);
                    Vector2 mid = (pa + pb) * 0.5f + new Vector2(RandRange(rng, -3f, 3f), 0f);
                    layout.Roads.Add(SampleCatmullRom(new List<Vector2> { pa, mid, pb }, 12));
                }
            }
        }

        private static void BuildFreeHills(MapLayout layout, System.Random rng, MapNameGenerator names,
            int hillCount, bool highMax, float biasX = 0f, float biasY = 0f)
        {
            bool hasBias = Mathf.Abs(biasX) > 0.01f || Mathf.Abs(biasY) > 0.01f;
            float westY = hasBias
                ? Mathf.Clamp(RandRange(rng, 16f, 48f) + biasY * 10f, 12f, 52f)
                : RandRange(rng, 14f, 50f);
            float eastY = hasBias
                ? Mathf.Clamp(RandRange(rng, 16f, 48f) + biasY * 10f, 12f, 52f)
                : RandRange(rng, 14f, 50f);

            float westH = highMax ? RandRange(rng, 0.85f, 1.0f) : RandRange(rng, 0.55f, 0.90f);
            float eastH = highMax ? RandRange(rng, 0.85f, 1.0f) : RandRange(rng, 0.55f, 0.90f);
            if (hasBias)
            {
                westH = Mathf.Clamp(westH * (1f - biasX * 0.14f), 0.45f, 1.0f);
                eastH = Mathf.Clamp(eastH * (1f + biasX * 0.14f), 0.45f, 1.0f);
            }

            float duneStretch = layout.Biome == BattleBiome.Desert ? 1.45f : 1.0f;
            float marshScale = layout.Biome == BattleBiome.Marsh ? 0.65f : 1.0f;

            // Ensure at least one prominent height near western half and one near eastern half for strategic overlooks, plus free asymmetric ridges
            AddHillCustom(layout, rng, names, RandRange(rng, 22f, 44f), westY,
                RandRange(rng, 7.2f, 12.2f) * duneStretch, RandRange(rng, 5.8f, 10.2f) / duneStretch, westH * marshScale);
            AddHillCustom(layout, rng, names, RandRange(rng, 56f, 78f), eastY,
                RandRange(rng, 7.2f, 12.2f) * duneStretch, RandRange(rng, 5.8f, 10.2f) / duneStretch, eastH * marshScale);

            layout.WestOverlook = layout.Hills[0].center;
            layout.EastOverlook = layout.Hills[1].center;

            for (int e = 2; e < hillCount; e++)
            {
                for (int tries = 0; tries < 50; tries++)
                {
                    float cx = hasBias
                        ? Mathf.Lerp(8f, 92f, BiasUnitSample((float)rng.NextDouble(), biasX, 0.34f))
                        : RandRange(rng, 8f, 92f);
                    float cy = hasBias
                        ? Mathf.Lerp(8f, 56f, BiasUnitSample((float)rng.NextDouble(), biasY, 0.34f))
                        : RandRange(rng, 8f, 56f);
                    Vector2 c = new Vector2(cx, cy);
                    if (layout.WaterSignedDistance(c) < 4.5f) continue;

                    bool tooClose = false;
                    for (int h = 0; h < layout.Hills.Count; h++)
                    {
                        if (Vector2.Distance(c, layout.Hills[h].center) < 14f)
                        {
                            tooClose = true;
                            break;
                        }
                    }
                    if (!tooClose)
                    {
                        bool big = rng.NextDouble() < 0.45;
                        AddHillCustom(layout, rng, names, cx, cy,
                            big ? RandRange(rng, 8.0f, 12.5f) : RandRange(rng, 5.0f, 7.8f),
                            big ? RandRange(rng, 6.0f, 10.0f) : RandRange(rng, 4.0f, 6.2f),
                            highMax ? RandRange(rng, 0.72f, 1.0f) : RandRange(rng, 0.50f, 0.86f));
                        break;
                    }
                }
            }
        }

        private static void BuildPresetHills(MapLayout layout, System.Random rng, MapNameGenerator names, MapArchetype archetype)
        {
            if (archetype == MapArchetype.HighlandRidge)
            {
                float ridgeY = RandRange(rng, 25f, 39f);
                AddHillCustom(layout, rng, names, RandRange(rng, 45f, 55f), ridgeY,
                    RandRange(rng, 9.5f, 12.8f), RandRange(rng, 9.0f, 12.5f), RandRange(rng, 0.94f, 1.0f));

                if (rng.NextDouble() < 0.65)
                {
                    float secondY = ridgeY > 32f ? RandRange(rng, 13f, 21f) : RandRange(rng, 43f, 51f);
                    AddHillCustom(layout, rng, names, RandRange(rng, 44f, 56f), secondY,
                        RandRange(rng, 7.5f, 10.5f), RandRange(rng, 6.5f, 9.0f), RandRange(rng, 0.80f, 0.95f));
                }

                AddHillCustom(layout, rng, names, RandRange(rng, 25f, 33f), RandRange(rng, 18f, 46f),
                    RandRange(rng, 7.2f, 9.5f), RandRange(rng, 6.0f, 8.0f), RandRange(rng, 0.72f, 0.88f));
                AddHillCustom(layout, rng, names, RandRange(rng, 67f, 75f), RandRange(rng, 18f, 46f),
                    RandRange(rng, 7.2f, 9.5f), RandRange(rng, 6.0f, 8.0f), RandRange(rng, 0.72f, 0.88f));

                layout.WestOverlook = layout.Hills[layout.Hills.Count - 2].center;
                layout.EastOverlook = layout.Hills[layout.Hills.Count - 1].center;
                return;
            }

            if (archetype == MapArchetype.OpenSteppe)
            {
                AddHillCustom(layout, rng, names, RandRange(rng, 28f, 38f), RandRange(rng, 18f, 46f),
                    RandRange(rng, 7.5f, 10.0f), RandRange(rng, 6.0f, 8.2f), RandRange(rng, 0.54f, 0.72f));
                AddHillCustom(layout, rng, names, RandRange(rng, 62f, 72f), RandRange(rng, 18f, 46f),
                    RandRange(rng, 7.5f, 10.0f), RandRange(rng, 6.0f, 8.2f), RandRange(rng, 0.54f, 0.72f));
                layout.WestOverlook = layout.Hills[0].center;
                layout.EastOverlook = layout.Hills[1].center;
                return;
            }

            AddHill(layout, rng, names, RandRange(rng, 27f, 37f), RandRange(rng, 19f, 45f), big: true);
            AddHill(layout, rng, names, RandRange(rng, 63f, 73f), RandRange(rng, 19f, 45f), big: true);
            layout.WestOverlook = layout.Hills[0].center;
            layout.EastOverlook = layout.Hills[1].center;

            int extraHills = archetype == MapArchetype.WoodedValley ? rng.Next(0, 2) : rng.Next(1, 3);
            for (int e = 0; e < extraHills; e++)
            {
                for (int tries = 0; tries < 40; tries++)
                {
                    float cx = RandRange(rng, 8f, 92f);
                    float cy = RandRange(rng, 8f, 56f);
                    Vector2 c = new Vector2(cx, cy);
                    if (layout.WaterSignedDistance(c) < 6.5f) continue;

                    bool tooClose = false;
                    for (int h = 0; h < layout.Hills.Count; h++)
                    {
                        if (Vector2.Distance(c, layout.Hills[h].center) < 16f)
                        {
                            tooClose = true;
                            break;
                        }
                    }
                    if (!tooClose)
                    {
                        AddHill(layout, rng, names, cx, cy, big: false);
                        break;
                    }
                }
            }
        }

        private static void BuildPresetForests(MapLayout layout, System.Random rng, MapNameGenerator names, MapArchetype archetype)
        {
            int targetForests;
            float minR, maxR, minForestGap, minHillGap;

            switch (archetype)
            {
                case MapArchetype.WoodedValley:
                    targetForests = rng.Next(10, 14);
                    minR = 4.2f; maxR = 6.2f; minForestGap = 2.2f; minHillGap = 2.8f;
                    break;
                case MapArchetype.OpenSteppe:
                    targetForests = rng.Next(2, 4);
                    minR = 2.8f; maxR = 3.9f; minForestGap = 6.0f; minHillGap = 5.0f;
                    break;
                case MapArchetype.HighlandRidge:
                    targetForests = rng.Next(3, 5);
                    minR = 3.4f; maxR = 4.8f; minForestGap = 5.0f; minHillGap = 4.5f;
                    break;
                case MapArchetype.TwinDefiles:
                    targetForests = rng.Next(6, 9);
                    minR = 3.8f; maxR = 5.4f; minForestGap = 3.6f; minHillGap = 4.2f;
                    break;
                default:
                    targetForests = rng.Next(5, 7);
                    minR = 3.8f; maxR = 5.4f; minForestGap = 4.8f; minHillGap = 5.0f;
                    break;
            }

            BuildForestGroves(layout, rng, names, targetForests, minR, maxR, minForestGap, minHillGap,
                archetype == MapArchetype.WoodedValley ? 0.55f : 0.35f);
        }

        private static void BuildForestGroves(MapLayout layout, System.Random rng, MapNameGenerator names,
            int targetForests, float minR, float maxR, float minForestGap, float minHillGap, float pineChance,
            float biasX = 0f, float biasY = 0f)
        {
            Vector2 westCmd = new Vector2(16f, 32f);
            Vector2 eastCmd = new Vector2(84f, 32f);
            bool hasBias = Mathf.Abs(biasX) > 0.01f || Mathf.Abs(biasY) > 0.01f;

            for (int tries = 0; tries < 650 && layout.Forests.Count < targetForests; tries++)
            {
                float cx = hasBias
                    ? Mathf.Lerp(5.5f, 94.5f, BiasUnitSample((float)rng.NextDouble(), biasX, 0.30f))
                    : RandRange(rng, 5.5f, 94.5f);
                float cy = hasBias
                    ? Mathf.Lerp(5.5f, 58.5f, BiasUnitSample((float)rng.NextDouble(), biasY, 0.30f))
                    : RandRange(rng, 5.5f, 58.5f);
                float r = RandRange(rng, minR, maxR);
                Vector2 c = new Vector2(cx, cy);

                if (layout.WaterSignedDistance(c) < r + 2.4f) continue;
                if (Vector2.Distance(c, westCmd) < r + 7.2f || Vector2.Distance(c, eastCmd) < r + 7.2f) continue;
                if (Vector2.Distance(c, new Vector2(94f, 4.8f)) < r + 5.5f) continue;

                bool blocked = false;
                for (int i = 0; i < layout.Crossings.Count; i++)
                {
                    if (Vector2.Distance(c, layout.Crossings[i].center) < r + 6.0f)
                    {
                        blocked = true;
                        break;
                    }
                }
                if (blocked) continue;

                for (int i = 0; i < layout.Hills.Count; i++)
                {
                    if (Vector2.Distance(c, layout.Hills[i].center) < r + minHillGap)
                    {
                        blocked = true;
                        break;
                    }
                }
                if (blocked) continue;

                for (int i = 0; i < layout.Forests.Count; i++)
                {
                    if (Vector2.Distance(c, layout.Forests[i].center) < r + layout.Forests[i].radius + minForestGap)
                    {
                        blocked = true;
                        break;
                    }
                }
                if (blocked) continue;

                int subCount = targetForests >= 9 ? rng.Next(2, 5) : rng.Next(1, 4);
                var blobs = new List<Vector3>(1 + subCount) { new Vector3(cx, cy, r) };
                for (int b = 0; b < subCount; b++)
                {
                    float bx = Mathf.Clamp(cx + RandRange(rng, -r, r) * 0.80f, 2f, 98f);
                    float by = Mathf.Clamp(cy + RandRange(rng, -r, r) * 0.65f, 2f, 62f);
                    float br = r * RandRange(rng, 0.55f, 0.82f);
                    Vector2 bp = new Vector2(bx, by);
                    if (layout.WaterSignedDistance(bp) < br + 2.0f) continue;
                    if (Vector2.Distance(bp, new Vector2(94f, 4.8f)) < br + 4.8f) continue;
                    if (Vector2.Distance(bp, westCmd) < br + 6.2f ||
                        Vector2.Distance(bp, eastCmd) < br + 6.2f) continue;

                    bool nearCrossing = false;
                    for (int cr = 0; cr < layout.Crossings.Count; cr++)
                    {
                        if (Vector2.Distance(bp, layout.Crossings[cr].center) < br + 4.5f)
                        {
                            nearCrossing = true;
                            break;
                        }
                    }
                    if (!nearCrossing)
                        blobs.Add(new Vector3(bx, by, br));
                }

                layout.Forests.Add(new Forest
                {
                    center = c,
                    radius = r,
                    blobs = blobs.ToArray(),
                    pine = rng.NextDouble() < pineChance,
                    name = names.NextForestName()
                });
            }
        }

    }
}
