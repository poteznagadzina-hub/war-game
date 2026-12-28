using System;
using System.Collections.Generic;
using UnityEngine;

namespace WarGame
{
    public static partial class BattlefieldGenerator
    {
        private static void BuildWildRiver(MapLayout layout, System.Random rng, MapNameGenerator names,
            float baseHalfWidth, float twistChaos, bool forked, out int junctionIdx, LocalTerrainSnapshot local = default)
        {
            layout.HasRiver = true;
            layout.River = new RiverParams
            {
                widthPhase = RandRange(rng, 0f, 6.283185f),
                baseHalfWidth = baseHalfWidth
            };

            WildRiverShape shape;
            bool? forcedDiagSwToNe = null;

            if (local.hasLocalTerrain)
            {
                float ang = ((local.riverAngleDeg % 180f) + 180f) % 180f;
                if (ang >= 60f && ang <= 120f)
                {
                    shape = (twistChaos >= 0.58f && rng.NextDouble() < 0.45)
                        ? WildRiverShape.DeepSCurve
                        : WildRiverShape.ShiftedNS;
                }
                else if (ang <= 30f || ang >= 150f)
                {
                    shape = WildRiverShape.HorizontalEW;
                }
                else
                {
                    forcedDiagSwToNe = ang < 90f; // 30..60 = SW->NE, 120..150 = NW->SE
                    shape = rng.NextDouble() < 0.72 ? WildRiverShape.CornerDiagonal : WildRiverShape.CornerBend;
                }
            }
            else if (twistChaos < 0.28f)
            {
                shape = rng.NextDouble() < 0.7 ? WildRiverShape.ShiftedNS : WildRiverShape.CornerDiagonal;
            }
            else if (twistChaos < 0.62f)
            {
                double r = rng.NextDouble();
                if (r < 0.30) shape = WildRiverShape.ShiftedNS;
                else if (r < 0.62) shape = WildRiverShape.CornerDiagonal;
                else if (r < 0.84) shape = WildRiverShape.DeepSCurve;
                else shape = WildRiverShape.HorizontalEW;
            }
            else
            {
                double r = rng.NextDouble();
                if (r < 0.16) shape = WildRiverShape.ShiftedNS;
                else if (r < 0.38) shape = WildRiverShape.HorizontalEW;
                else if (r < 0.62) shape = WildRiverShape.CornerDiagonal;
                else if (r < 0.84) shape = WildRiverShape.CornerBend;
                else shape = WildRiverShape.DeepSCurve;
            }

            List<Vector2> ctrl = new List<Vector2>(6);
            float swingScale = Mathf.Lerp(0.35f, 1.25f, twistChaos);

            switch (shape)
            {
                case WildRiverShape.HorizontalEW:
                {
                    bool lowWest = rng.Next(2) == 0;
                    bool lowEast = rng.Next(2) == 0;
                    float yW, yE, yM;
                    if (local.hasLocalTerrain && layout.HasSea && layout.Sea.kind == SeaKind.NorthCoast)
                    {
                        float maxSafeY = Mathf.Min(36f, layout.Sea.shoreBaseY - 12f);
                        yW = RandRange(rng, 10f, Mathf.Max(15f, maxSafeY - 6f));
                        yE = RandRange(rng, 10f, Mathf.Max(15f, maxSafeY - 6f));
                        yM = RandRange(rng, 16f, Mathf.Max(22f, maxSafeY));
                    }
                    else if (local.hasLocalTerrain && layout.HasSea && layout.Sea.kind == SeaKind.SouthCoast)
                    {
                        float minSafeY = Mathf.Max(28f, layout.Sea.shoreBaseY + 12f);
                        yW = RandRange(rng, Mathf.Min(48f, minSafeY + 6f), 54f);
                        yE = RandRange(rng, Mathf.Min(48f, minSafeY + 6f), 54f);
                        yM = RandRange(rng, Mathf.Min(42f, minSafeY), 48f);
                    }
                    else
                    {
                        yW = lowWest ? RandRange(rng, 10f, 19f) : RandRange(rng, 45f, 54f);
                        yE = lowEast ? RandRange(rng, 10f, 19f) : RandRange(rng, 45f, 54f);
                        yM = RandRange(rng, 18f, 46f);
                    }
                    layout.RiverBaseX = 50f;
                    ctrl.Add(new Vector2(-8f, yW));
                    ctrl.Add(PushAwayFromDeployAndCompass(new Vector2(28f, Mathf.Lerp(yW, yM, 0.55f) + RandRange(rng, -5f, 5f) * swingScale)));
                    ctrl.Add(PushAwayFromDeployAndCompass(new Vector2(50f + RandRange(rng, -6f, 6f), yM)));
                    ctrl.Add(PushAwayFromDeployAndCompass(new Vector2(72f, Mathf.Lerp(yM, yE, 0.45f) + RandRange(rng, -5f, 5f) * swingScale)));
                    ctrl.Add(new Vector2(108f, yE));
                    break;
                }
                case WildRiverShape.CornerDiagonal:
                {
                    bool swToNe = forcedDiagSwToNe ?? (rng.Next(2) == 0);
                    bool enterSideEdge = rng.Next(2) == 0;
                    Vector2 pStart = enterSideEdge
                        ? new Vector2(-8f, swToNe ? RandRange(rng, 9f, 19f) : RandRange(rng, 45f, 55f))
                        : new Vector2(swToNe ? RandRange(rng, 22f, 40f) : RandRange(rng, 22f, 42f), swToNe ? -8f : 72f);
                    Vector2 pEnd = enterSideEdge
                        ? new Vector2(108f, swToNe ? RandRange(rng, 44f, 55f) : RandRange(rng, 9f, 19f))
                        : new Vector2(swToNe ? RandRange(rng, 60f, 80f) : RandRange(rng, 58f, 80f), swToNe ? 72f : -8f);
                    layout.RiverBaseX = (pStart.x + pEnd.x) * 0.5f;
                    ctrl.Add(pStart);
                    for (int i = 1; i <= 3; i++)
                    {
                        float t = i * 0.25f;
                        Vector2 p = Vector2.Lerp(pStart, pEnd, t) + new Vector2(RandRange(rng, -7f, 7f) * swingScale, RandRange(rng, -6f, 6f) * swingScale);
                        ctrl.Add(PushAwayFromDeployAndCompass(p));
                    }
                    ctrl.Add(pEnd);
                    break;
                }
                case WildRiverShape.CornerBend:
                {
                    int variant = rng.Next(3);
                    if (variant == 0) // South -> East or West
                    {
                        bool goEast = rng.Next(2) == 0;
                        float sx = goEast ? RandRange(rng, 32f, 56f) : RandRange(rng, 44f, 68f);
                        float ey = rng.Next(2) == 0 ? RandRange(rng, 44f, 55f) : RandRange(rng, 10f, 19f);
                        Vector2 pStart = new Vector2(sx, -8f);
                        Vector2 pEnd = new Vector2(goEast ? 108f : -8f, ey);
                        Vector2 apex = new Vector2(RandRange(rng, 38f, 62f), RandRange(rng, 24f, 42f));
                        layout.RiverBaseX = apex.x;
                        ctrl.Add(pStart);
                        ctrl.Add(PushAwayFromDeployAndCompass(Vector2.Lerp(pStart, apex, 0.52f) + new Vector2(RandRange(rng, -4f, 4f), 0f)));
                        ctrl.Add(PushAwayFromDeployAndCompass(apex));
                        ctrl.Add(PushAwayFromDeployAndCompass(Vector2.Lerp(apex, pEnd, 0.52f) + new Vector2(0f, RandRange(rng, -4f, 4f))));
                        ctrl.Add(pEnd);
                    }
                    else if (variant == 1) // North -> East or West
                    {
                        bool goEast = rng.Next(2) == 0;
                        float sx = RandRange(rng, 34f, 66f);
                        float ey = rng.Next(2) == 0 ? RandRange(rng, 10f, 19f) : RandRange(rng, 45f, 54f);
                        Vector2 pStart = new Vector2(sx, 72f);
                        Vector2 pEnd = new Vector2(goEast ? 108f : -8f, ey);
                        Vector2 apex = new Vector2(RandRange(rng, 38f, 62f), RandRange(rng, 22f, 40f));
                        layout.RiverBaseX = apex.x;
                        ctrl.Add(pStart);
                        ctrl.Add(PushAwayFromDeployAndCompass(Vector2.Lerp(pStart, apex, 0.52f)));
                        ctrl.Add(PushAwayFromDeployAndCompass(apex));
                        ctrl.Add(PushAwayFromDeployAndCompass(Vector2.Lerp(apex, pEnd, 0.52f)));
                        ctrl.Add(pEnd);
                    }
                    else // U-bend (enters & exits South or North!)
                    {
                        bool topU = rng.Next(2) == 0;
                        float edgeY = topU ? 72f : -8f;
                        float apexY = topU ? RandRange(rng, 20f, 32f) : RandRange(rng, 32f, 44f);
                        float xA = RandRange(rng, 27f, 41f);
                        float xB = RandRange(rng, 59f, 73f);
                        layout.RiverBaseX = 50f;
                        ctrl.Add(new Vector2(xA, edgeY));
                        ctrl.Add(PushAwayFromDeployAndCompass(new Vector2(xA + 4f, Mathf.Lerp(edgeY, apexY, 0.6f))));
                        ctrl.Add(PushAwayFromDeployAndCompass(new Vector2(RandRange(rng, 45f, 55f), apexY)));
                        ctrl.Add(PushAwayFromDeployAndCompass(new Vector2(xB - 4f, Mathf.Lerp(edgeY, apexY, 0.6f))));
                        ctrl.Add(new Vector2(xB, edgeY));
                    }
                    break;
                }
                case WildRiverShape.DeepSCurve:
                {
                    float bx = RandRange(rng, 35f, 65f);
                    float s1 = (rng.Next(2) == 0 ? 1f : -1f) * RandRange(rng, 9f, 16f) * Mathf.Max(0.6f, twistChaos);
                    layout.RiverBaseX = bx;
                    ctrl.Add(new Vector2(Mathf.Clamp(bx - s1 * 0.4f, 24f, 76f), -8f));
                    ctrl.Add(PushAwayFromDeployAndCompass(new Vector2(bx + s1, 14f)));
                    ctrl.Add(PushAwayFromDeployAndCompass(new Vector2(bx, 32f)));
                    ctrl.Add(PushAwayFromDeployAndCompass(new Vector2(bx - s1, 50f)));
                    ctrl.Add(new Vector2(Mathf.Clamp(bx + s1 * 0.4f, 24f, 76f), 72f));
                    break;
                }
                default: // ShiftedNS
                {
                    float bx = RandRange(rng, 27f, 73f);
                    layout.RiverBaseX = bx;
                    float swing = 8.5f * swingScale;
                    ctrl.Add(new Vector2(Mathf.Clamp(bx + RandRange(rng, -5f, 5f), 24f, 76f), -8f));
                    ctrl.Add(PushAwayFromDeployAndCompass(new Vector2(bx + RandRange(rng, -swing, swing), 12f)));
                    ctrl.Add(PushAwayFromDeployAndCompass(new Vector2(bx + RandRange(rng, -swing, swing), 32f)));
                    ctrl.Add(PushAwayFromDeployAndCompass(new Vector2(bx + RandRange(rng, -swing, swing), 52f)));
                    ctrl.Add(new Vector2(Mathf.Clamp(bx + RandRange(rng, -5f, 5f), 24f, 76f), 72f));
                    break;
                }
            }

            Vector2[] sampled = SampleCatmullRom(ctrl, 22);
            layout.RiverPath.Clear();
            layout.RiverWidths.Clear();
            layout.TributaryPaths.Clear();
            layout.TributaryWidths.Clear();

            float biomeWidthScale = layout.Biome == BattleBiome.Desert ? 0.55f : 1.0f;
            for (int i = 0; i < sampled.Length; i++)
            {
                float t = (float)i / (sampled.Length - 1);
                float hw = (baseHalfWidth
                    + 0.28f * Mathf.Sin(t * 14.0f + layout.River.widthPhase)
                    + 0.16f * Mathf.Cos(t * 27.0f + layout.River.widthPhase * 0.7f)) * biomeWidthScale;
                layout.RiverPath.Add(sampled[i]);
                layout.RiverWidths.Add(Mathf.Max(0.65f, hw));
            }

            junctionIdx = -1;
            Vector2 junctionPt = Vector2.zero;
            if (forked)
            {
                junctionIdx = BuildForkTributary(layout, rng, twistChaos);
                if (junctionIdx >= 0) junctionPt = layout.RiverPath[junctionIdx];
            }

            layout.BuildRiverAccelerator();

            int targetMainCrossings = forked ? 2 : (rng.NextDouble() < 0.30 ? 3 : (rng.NextDouble() < 0.15 ? 4 : 2));
            PlaceCrossingsAlongMainAndForks(layout, rng, names, targetMainCrossings, junctionIdx, junctionPt);
        }

        private static int BuildForkTributary(MapLayout layout, System.Random rng, float twistChaos)
        {
            int n = layout.RiverPath.Count;
            var candIdx = new List<int>();
            for (int i = n / 4; i <= (n * 3) / 4; i++)
            {
                Vector2 p = layout.RiverPath[i];
                if (p.x >= 28f && p.x <= 72f && p.y >= 15f && p.y <= 49f &&
                    Vector2.Distance(p, new Vector2(16f, 32f)) >= 14f &&
                    Vector2.Distance(p, new Vector2(84f, 32f)) >= 14f &&
                    !(p.x > 80f && p.y < 14f))
                {
                    candIdx.Add(i);
                }
            }
            if (candIdx.Count == 0) return -1;

            int jIdx = candIdx[rng.Next(candIdx.Count)];
            Vector2 jPt = layout.RiverPath[jIdx];
            Vector2 mainTan = (layout.RiverPath[Mathf.Min(n - 1, jIdx + 3)] - layout.RiverPath[Mathf.Max(0, jIdx - 3)]).normalized;

            // Candidate exit points across all 4 sheet borders; pick one strongly diverging from main channel
            Vector2[] borderTargets =
            {
                new Vector2(RandRange(rng, 25f, 75f), 72f),
                new Vector2(RandRange(rng, 25f, 75f), -8f),
                new Vector2(-8f, rng.Next(2) == 0 ? RandRange(rng, 10f, 18f) : RandRange(rng, 46f, 54f)),
                new Vector2(108f, rng.Next(2) == 0 ? RandRange(rng, 10f, 18f) : RandRange(rng, 46f, 54f))
            };
            Shuffle(rng, new List<Vector2>(borderTargets));

            Vector2 bestExit = borderTargets[0];
            float bestPerpScore = -1f;
            for (int b = 0; b < borderTargets.Length; b++)
            {
                Vector2 dir = (borderTargets[b] - jPt).normalized;
                float align = Mathf.Abs(Vector2.Dot(dir, mainTan));
                float perpScore = 1f - align; // 1.0 when 90° perpendicular
                if (perpScore > bestPerpScore)
                {
                    bestPerpScore = perpScore;
                    bestExit = borderTargets[b];
                }
            }

            Vector2 triDir = (bestExit - jPt).normalized;
            Vector2 triNrm = new Vector2(-triDir.y, triDir.x);
            float wobble = RandRange(rng, -6f, 6f) * Mathf.Max(0.35f, twistChaos);

            var tCtrl = new List<Vector2>
            {
                jPt,
                PushAwayFromDeployAndCompass(Vector2.Lerp(jPt, bestExit, 0.35f) + triNrm * wobble),
                PushAwayFromDeployAndCompass(Vector2.Lerp(jPt, bestExit, 0.70f) - triNrm * (wobble * 0.6f)),
                bestExit
            };
            Vector2[] tSampled = SampleCatmullRom(tCtrl, 16);
            float baseHw = layout.RiverWidths[jIdx];

            var tPath = new List<Vector2>(tSampled.Length);
            var tWidths = new List<float>(tSampled.Length);
            for (int i = 0; i < tSampled.Length; i++)
            {
                float frac = (float)i / (tSampled.Length - 1);
                tPath.Add(tSampled[i]);
                tWidths.Add(Mathf.Max(1.0f, baseHw * Mathf.Lerp(0.86f, 0.68f, frac)));
            }

            layout.TributaryPaths.Add(tPath);
            layout.TributaryWidths.Add(tWidths);
            return jIdx;
        }

        private static void PlaceCrossingsAlongMainAndForks(MapLayout layout, System.Random rng, MapNameGenerator names,
            int targetMainCrossings, int junctionIdx, Vector2 junctionPt)
        {
            int n = layout.RiverPath.Count;
            if (junctionIdx > 0 && layout.TributaryPaths.Count > 0)
            {
                // Guaranteed connectivity across all 3 arms of Y-fork: >=1 bridge before junction, >=1 after junction, >=1 on tributary
                TryAddBridgeOnRange(layout, rng, names, layout.RiverPath, layout.RiverWidths, 4, Mathf.Max(5, junctionIdx - 6), junctionPt, 6.5f);
                TryAddBridgeOnRange(layout, rng, names, layout.RiverPath, layout.RiverWidths, Mathf.Min(n - 5, junctionIdx + 6), n - 5, junctionPt, 6.5f);

                List<Vector2> tp = layout.TributaryPaths[0];
                List<float> tw = layout.TributaryWidths[0];
                TryAddBridgeOnRange(layout, rng, names, tp, tw, 8, tp.Count - 4, junctionPt, 6.5f);

                // Ensure at least 3 bridges on Y-forks when dry ground permits
                for (int extra = 0; extra < 3 && layout.Crossings.Count < 3; extra++)
                {
                    if (!TryAddBridgeOnRange(layout, rng, names, tp, tw, 5, tp.Count - 3, junctionPt, 5.5f))
                        TryAddBridgeOnRange(layout, rng, names, layout.RiverPath, layout.RiverWidths, 4, n - 5, junctionPt, 5.5f);
                }

                // Optional 4th bridge
                if (rng.NextDouble() < 0.35)
                    TryAddBridgeOnRange(layout, rng, names, layout.RiverPath, layout.RiverWidths, 4, n - 5, junctionPt, 6.5f);
            }
            else
            {
                PlaceSplineCrossings(layout, rng, names, twinDefiles: false, targetCrossings: targetMainCrossings);
            }
        }

        private static bool TryAddBridgeOnRange(MapLayout layout, System.Random rng, MapNameGenerator names,
            List<Vector2> path, List<float> widths, int minIdx, int maxIdx, Vector2 avoidPt, float avoidDist)
        {
            var cands = new List<int>();
            for (int i = minIdx; i <= maxIdx && i < path.Count - 2; i++)
            {
                Vector2 p = path[i];
                if (p.x < 18f || p.x > 82f || p.y < 7f || p.y > 57f) continue;
                if (Vector2.Distance(p, new Vector2(16f, 32f)) < 11.0f) continue;
                if (Vector2.Distance(p, new Vector2(84f, 32f)) < 11.0f) continue;
                if (p.x > 83f && p.y < 14f) continue;
                if (avoidDist > 0f && Vector2.Distance(p, avoidPt) < avoidDist) continue;
                if (layout.HasSea && layout.SeaSignedDistance(p) < 4.5f) continue;

                bool tooClose = false;
                for (int c = 0; c < layout.Crossings.Count; c++)
                {
                    if (Vector2.Distance(p, layout.Crossings[c].center) < 12.2f)
                    {
                        tooClose = true;
                        break;
                    }
                }
                if (!tooClose) cands.Add(i);
            }

            if (cands.Count == 0) return false;
            int idx = cands[rng.Next(cands.Count)];
            Vector2 center = path[idx];
            Vector2 tan = (path[Mathf.Min(path.Count - 1, idx + 2)] - path[Mathf.Max(0, idx - 2)]).normalized;
            Vector2 perp = new Vector2(-tan.y, tan.x);
            if (perp.x < 0f) perp = -perp;

            float angle = Mathf.Atan2(perp.y, perp.x);
            float hw = idx < widths.Count ? widths[idx] : layout.River.baseHalfWidth;
            layout.Crossings.Add(new Crossing
            {
                type = CrossingType.Bridge,
                center = center,
                halfExtents = new Vector2(hw + 1.65f, 2.25f),
                angleRad = angle,
                cosA = Mathf.Cos(angle),
                sinA = Mathf.Sin(angle),
                name = names.NextBridgeName()
            });
            return true;
        }

    }
}
