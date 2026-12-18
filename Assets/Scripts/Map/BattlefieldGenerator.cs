using System;
using System.Collections.Generic;
using UnityEngine;

namespace WarGame
{
    /// <summary>
    /// Generates seeded random medieval battlefields across 5 distinct tactical archetypes:
    /// RiverCrossing, HighlandRidge, WoodedValley, OpenSteppe, and TwinDefiles.
    /// </summary>
    public static class BattlefieldGenerator
    {
        public static readonly Vector2[] DefaultSpawnPositions =
        {
            // Player army (West)
            new Vector2(14f, 32f),
            new Vector2(22f, 42f),
            new Vector2(23f, 32f),
            new Vector2(22f, 22f),
            new Vector2(16f, 39f),
            new Vector2(16f, 25f),
            new Vector2(19f, 51f),
            new Vector2(19f, 13f),
            // Enemy army (East)
            new Vector2(85f, 34f),
            new Vector2(77f, 43f),
            new Vector2(76f, 33f),
            new Vector2(77f, 21f),
            new Vector2(83f, 40f),
            new Vector2(83f, 24f),
            new Vector2(80f, 52f),
            new Vector2(80f, 13f)
        };

        private const int MaxRetries = 14;

        public static MapLayout Generate(int seed, MapArchetype? forcedArchetype = null)
        {
            if (!forcedArchetype.HasValue)
                return Generate(seed, new MapGenerationConfig { autoRandomize = true });

            MapLayout lastLayout = null;
            string lastReason = null;

            for (int attempt = 0; attempt < MaxRetries; attempt++)
            {
                int workSeed = unchecked(seed + attempt * 7919);
                MapLayout candidate = BuildCandidate(seed, workSeed, forcedArchetype, null);
                if (ValidateLayout(candidate, out string reason))
                {
                    return candidate;
                }
                lastLayout = candidate;
                lastReason = reason;
            }

            Debug.LogWarning($"[BattlefieldGenerator] Seed {seed} fell back after {MaxRetries} attempts ({lastReason}).");
            return lastLayout;
        }

        public static MapLayout Generate(int seed, MapGenerationConfig config)
        {
            MapGenerationConfig resolved = (config ?? new MapGenerationConfig()).ResolveForSeed(seed);
            MapLayout lastLayout = null;
            string lastReason = null;

            for (int attempt = 0; attempt < MaxRetries; attempt++)
            {
                int workSeed = unchecked(seed + attempt * 7919);
                MapLayout candidate = BuildCandidate(seed, workSeed, null, resolved);
                if (ValidateLayout(candidate, out string reason))
                {
                    return candidate;
                }
                lastLayout = candidate;
                lastReason = reason;
            }

            Debug.LogWarning($"[BattlefieldGenerator] Seed {seed} fell back after {MaxRetries} attempts ({lastReason}).");
            return lastLayout;
        }

        private static MapLayout BuildCandidate(int requestedSeed, int workSeed, MapArchetype? forcedArchetype, MapGenerationConfig cfg)
        {
            var rng = new System.Random(workSeed);
            var names = new MapNameGenerator(rng);

            bool isTrueRandom = !forcedArchetype.HasValue;
            MapArchetype archetype = forcedArchetype ?? (MapArchetype)rng.Next(5);

            var layout = new MapLayout
            {
                Seed = requestedSeed,
                Archetype = archetype,
                IsTrueRandom = isTrueRandom,
                TargetForestDensity = cfg != null ? cfg.forestDensity : -1f,
                Noise = new SeededNoise(workSeed),
                Title = names.NextBattleTitle(),
                RiverName = names.NextRiverName()
            };

            if (isTrueRandom)
            {
                BuildConfiguredMap(layout, rng, names, cfg ?? new MapGenerationConfig().ResolveForSeed(requestedSeed));
            }
            else
            {
                BuildPresetMap(layout, rng, names, archetype);
            }

            return layout;
        }

        private static void BuildConfiguredMap(MapLayout layout, System.Random rng, MapNameGenerator names, MapGenerationConfig cfg)
        {
            LocalTerrainSnapshot local = cfg.localTerrain;
            bool hasLocal = local.hasLocalTerrain;
            if (hasLocal)
            {
                layout.BiomeId = local.dominantBiomeId;
                layout.PineRatio = Mathf.Clamp01(local.pineRatio);
            }

            // 1. Sea / Coast / Great Inland Sea (built first so rivers, lakes, and roads adapt to shoreline)
            BuildSea(layout, rng, names, cfg.seaMode, local);

            // 2. 360° Wild River + optional Forked Y-Tributary
            float baseHalfWidth = RandRange(rng, 1.40f, 2.75f);
            bool wantsRiver = hasLocal ? (cfg.riverMode != RiverMode.None || local.hasLocalRiver) : (cfg.riverMode != RiverMode.None);
            bool wantsFork = hasLocal ? (cfg.riverMode == RiverMode.Forked || local.hasRiverFork) : (cfg.riverMode == RiverMode.Forked);
            if (wantsRiver)
            {
                int junctionIdx = -1;
                BuildWildRiver(layout, rng, names, baseHalfWidth, cfg.twistChaos, wantsFork, out junctionIdx, local);
            }
            else
            {
                layout.HasRiver = false;
            }

            // 3. Lakes (0..3)
            int lakes = hasLocal ? Mathf.Clamp(cfg.lakeSetting >= 0 ? cfg.lakeSetting : local.localLakeCount, 0, 3) : cfg.lakeSetting;
            BuildLakes(layout, rng, names, lakes);

            // 4. Roads & arbitrary-angle tracks/hubs (0%..100%) + strict Lake/Sea non-cutting cleanup
            BuildWildRoads(layout, rng, cfg.roadDensity, cfg.twistChaos, local);
            CleanAndDetourRoadsAroundWater(layout);
            layout.BuildRoadAccelerator();

            // 5. Elevation & Hills (0%..100%)
            BuildConfiguredHills(layout, rng, names, cfg.hillIntensity, local);

            // 6. Forests (0%..65%)
            BuildConfiguredForests(layout, rng, names, cfg.forestDensity, local);

            // 7. Patchwork farm fields & natural decor
            if (hasLocal)
            {
                int bId = local.dominantBiomeId;
                bool barrenOrMarsh = bId == 1 || bId == 2 || bId == 10 || bId == 11 || bId == 12;
                if (!barrenOrMarsh && (cfg.roadDensity > 0.05f || local.isNearSettlement))
                {
                    int maxFields = cfg.forestDensity > 0.42f ? 6 : (layout.Forests.Count <= 4 ? 18 : 12);
                    int minFields = Mathf.Min(4, maxFields);
                    if (local.isNearSettlement)
                    {
                        maxFields = Mathf.Min(24, maxFields + 6);
                        minFields = Mathf.Min(maxFields, minFields + 3);
                    }
                    GenerateFields(layout, rng, minFields, maxFields);
                }
            }
            else
            {
                int maxFields = cfg.forestDensity > 0.42f ? 6 : (layout.Forests.Count <= 4 ? 18 : 12);
                if (cfg.roadDensity > 0.05f)
                    GenerateFields(layout, rng, Mathf.Min(4, maxFields), maxFields);
            }
            GenerateDecor(layout, rng);

            // 8. Dynamic terrain-accurate subtitle + fallback archetype tag
            layout.TerrainSubtitle = ComposeTerrainSubtitle(layout, cfg);
            if (layout.HasRiver)
                layout.Archetype = layout.Crossings.Count <= 2 ? MapArchetype.TwinDefiles : MapArchetype.RiverCrossing;
            else if (cfg.forestDensity >= 0.25f)
                layout.Archetype = MapArchetype.WoodedValley;
            else if (cfg.hillIntensity >= 0.55f)
                layout.Archetype = MapArchetype.HighlandRidge;
            else
                layout.Archetype = MapArchetype.OpenSteppe;
        }

        private enum WildRiverShape
        {
            ShiftedNS,
            HorizontalEW,
            CornerDiagonal,
            CornerBend,
            DeepSCurve
        }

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

            for (int i = 0; i < sampled.Length; i++)
            {
                float t = (float)i / (sampled.Length - 1);
                float hw = baseHalfWidth
                    + 0.28f * Mathf.Sin(t * 14.0f + layout.River.widthPhase)
                    + 0.16f * Mathf.Cos(t * 27.0f + layout.River.widthPhase * 0.7f);
                layout.RiverPath.Add(sampled[i]);
                layout.RiverWidths.Add(Mathf.Max(1.05f, hw));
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

            // Ensure at least one prominent height near western half and one near eastern half for strategic overlooks, plus free asymmetric ridges
            AddHillCustom(layout, rng, names, RandRange(rng, 22f, 44f), westY,
                RandRange(rng, 7.2f, 12.2f), RandRange(rng, 5.8f, 10.2f), westH);
            AddHillCustom(layout, rng, names, RandRange(rng, 56f, 78f), eastY,
                RandRange(rng, 7.2f, 12.2f), RandRange(rng, 5.8f, 10.2f), eastH);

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

        private static string ComposeTerrainSubtitle(MapLayout layout, MapGenerationConfig cfg = null)
        {
            bool hasLocal = cfg != null && cfg.localTerrain.hasLocalTerrain;
            string wood;
            if (hasLocal && cfg.localTerrain.pineRatio >= 0.72f && (layout.Forests.Count >= 3 || layout.NoiseForestDensity >= 0.45f))
            {
                wood = "Pine";
            }
            else
            {
                wood = (cfg != null && cfg.forestDensity >= 0.42f) || layout.Forests.Count >= 11
                    ? "Darkwood"
                    : (layout.Forests.Count >= 7 || layout.NoiseForestDensity >= 0.55f
                        ? "Timbered"
                        : (layout.Forests.Count <= 2 && layout.NoiseForestDensity <= 0.15f ? "Open" : "Rolling"));
            }
            string relief = layout.NoiseElevScale >= 0.55f ? "Highlands" : (layout.Hills.Count >= 4 ? "Downs" : "Plains");

            bool isForked = layout.TributaryPaths != null && layout.TributaryPaths.Count > 0;
            string core;
            if (layout.HasSea)
            {
                string seaTag = layout.Sea.kind == SeaKind.GreatMere ? "Great Sea"
                    : (layout.Sea.kind == SeaKind.CornerBay ? "Bay" : "Coast");
                if (isForked) core = $"{wood} Forked {seaTag}";
                else if (layout.HasRiver) core = $"{wood} Estuary {seaTag}";
                else core = $"{wood} {seaTag} & {relief}";
            }
            else if (isForked)
                core = $"{wood} Forked River";
            else if (layout.HasRiver && layout.Lakes.Count > 0)
                core = $"{wood} River & Mere";
            else if (layout.HasRiver)
                core = $"{wood} River Valley";
            else if (layout.Lakes.Count >= 2)
                core = $"{wood} Lakes & {relief}";
            else if (layout.Lakes.Count == 1)
                core = $"{wood} Loch & {relief}";
            else if (layout.Roads.Count == 0)
                core = $"Trackless {wood} {relief}";
            else
                core = $"{wood} {relief}";

            if (hasLocal)
            {
                string biomeLabel = !string.IsNullOrWhiteSpace(cfg.localTerrain.biomeName)
                    ? cfg.localTerrain.biomeName.Trim()
                    : GetBiomeDisplayName(cfg.localTerrain.dominantBiomeId);
                if (!string.IsNullOrEmpty(biomeLabel))
                    return $"{core} \u2014 {biomeLabel}";
            }

            return core;
        }

        private static string GetBiomeDisplayName(int biomeId)
        {
            switch (biomeId)
            {
                case 0: return "Coastal Waters";
                case 1: return "Hot Desert";
                case 2: return "Cold Desert";
                case 3: return "Savanna";
                case 4: return "Grassland";
                case 5: return "Tropical Seasonal Forest";
                case 6: return "Temperate Forest";
                case 7: return "Tropical Rainforest";
                case 8: return "Temperate Rainforest";
                case 9: return "Taiga";
                case 10: return "Tundra";
                case 11: return "Glacier";
                case 12: return "Wetland";
                default: return string.Empty;
            }
        }

        private static void AddHill(MapLayout layout, System.Random rng, MapNameGenerator names, float cx, float cy, bool big)
        {
            AddHillCustom(layout, rng, names, cx, cy,
                big ? RandRange(rng, 8.2f, 11.6f) : RandRange(rng, 5.0f, 7.5f),
                big ? RandRange(rng, 6.5f, 9.2f) : RandRange(rng, 4.0f, 6.0f),
                big ? RandRange(rng, 0.90f, 1.0f) : RandRange(rng, 0.55f, 0.75f));
        }

        private static void AddHillCustom(MapLayout layout, System.Random rng, MapNameGenerator names,
            float cx, float cy, float rx, float ry, float height)
        {
            float rot = RandRange(rng, 0f, Mathf.PI);
            layout.Hills.Add(new Hill
            {
                center = new Vector2(cx, cy),
                rx = rx,
                ry = ry,
                rotation = rot,
                cosRot = Mathf.Cos(rot),
                sinRot = Mathf.Sin(rot),
                height = height,
                name = names.NextHillName()
            });
        }

        private static void GenerateFields(MapLayout layout, System.Random rng, int minFields, int maxFields)
        {
            if (layout.Segments.Count == 0) return;

            int targetFields = rng.Next(minFields, maxFields + 1);
            float[] freqs = { 5.0f, 6.5f, 8.0f };

            for (int tries = 0; tries < 400 && layout.Fields.Count < targetFields; tries++)
            {
                RoadSegment seg = layout.Segments[rng.Next(layout.Segments.Count)];
                float t = (float)rng.NextDouble();
                Vector2 p = new Vector2(seg.ax + t * seg.abx, seg.ay + t * seg.aby);
                Vector2 dir = new Vector2(seg.abx, seg.aby).normalized;
                Vector2 nrm = new Vector2(-dir.y, dir.x);

                float w = RandRange(rng, 3.0f, 6.4f);
                float h = RandRange(rng, 2.2f, 4.4f);
                float side = rng.Next(2) == 0 ? -1f : 1f;
                Vector2 c = p + nrm * (side * (1.75f + h * 0.5f + RandRange(rng, 0.15f, 1.1f)));

                if (c.x < 3.5f || c.x > 96.5f || c.y < 3.5f || c.y > 60.5f) continue;
                if (layout.WaterSignedDistance(c) < w * 0.5f + 2.4f) continue;

                bool bad = false;
                for (int i = 0; i < layout.Crossings.Count; i++)
                {
                    if (Vector2.Distance(c, layout.Crossings[i].center) < 8.0f)
                    {
                        bad = true;
                        break;
                    }
                }
                if (bad) continue;

                if (c.x > 87f && c.y < 11f) continue;

                float ang = Mathf.Atan2(dir.y, dir.x) + RandRange(rng, -0.14f, 0.14f);
                float ca = Mathf.Cos(ang);
                float sa = Mathf.Sin(ang);

                for (int i = 0; i < layout.Fields.Count; i++)
                {
                    FieldPlot o = layout.Fields[i];
                    float minSep = (Mathf.Max(w, h) + Mathf.Max(o.size.x, o.size.y)) * 0.65f;
                    if (Vector2.Distance(c, o.center) < minSep)
                    {
                        bad = true;
                        break;
                    }
                }
                if (bad) continue;

                int nonPlains = 0;
                for (int gx = -1; gx <= 1; gx++)
                {
                    for (int gy = -1; gy <= 1; gy++)
                    {
                        float lx = gx * w * 0.45f;
                        float ly = gy * h * 0.45f;
                        Vector2 wp = new Vector2(c.x + lx * ca - ly * sa, c.y + lx * sa + ly * ca);
                        if (layout.Evaluate(wp).type != TerrainType.Plains)
                            nonPlains++;
                    }
                }
                if (nonPlains > 0) continue;

                layout.Fields.Add(new FieldPlot
                {
                    center = c,
                    size = new Vector2(w, h),
                    angle = ang,
                    cosA = ca,
                    sinA = sa,
                    tint = rng.Next(4),
                    furrowFreq = freqs[rng.Next(freqs.Length)],
                    furrowAlong = rng.Next(2) == 0
                });
            }
        }

        private static bool PointInAnyField(MapLayout layout, Vector2 p, float pad)
        {
            for (int i = 0; i < layout.Fields.Count; i++)
            {
                FieldPlot f = layout.Fields[i];
                float dx = p.x - f.center.x;
                float dy = p.y - f.center.y;
                float qx = dx * f.cosA + dy * f.sinA;
                float qy = -dx * f.sinA + dy * f.cosA;
                if (Math.Abs(qx) <= f.size.x * 0.5f + pad && Math.Abs(qy) <= f.size.y * 0.5f + pad)
                    return true;
            }
            return false;
        }

        private static void GenerateDecor(MapLayout layout, System.Random rng)
        {
            int targetGroups = rng.Next(12, 19);
            if (layout.BiomeId == 1 || layout.BiomeId == 2 || layout.BiomeId == 10 || layout.BiomeId == 11)
            {
                targetGroups = layout.BiomeId == 11 ? 0 : rng.Next(1, 4);
            }
            double decorPineChance = layout.BiomeId >= 0 ? Mathf.Clamp01(layout.PineRatio) : 0.25;
            int groups = 0;
            for (int tries = 0; tries < 420 && groups < targetGroups; tries++)
            {
                Vector2 g = new Vector2(RandRange(rng, 2.5f, 97.5f), RandRange(rng, 2.5f, 61.5f));
                if (g.x > 88f && g.y < 10.5f) continue;

                TerrainType tt = layout.Evaluate(g).type;
                if (tt != TerrainType.Plains && tt != TerrainType.Hill) continue;
                if (layout.RoadDistance(g) < 2.3f) continue;
                if (layout.WaterSignedDistance(g) < 1.8f) continue;
                if (PointInAnyField(layout, g, 0.4f)) continue;

                groups++;
                bool pine = rng.NextDouble() < decorPineChance;
                int count = rng.Next(1, 5);
                for (int k = 0; k < count; k++)
                {
                    Vector2 tp = new Vector2(
                        Mathf.Clamp(g.x + RandRange(rng, -1.25f, 1.25f), 1.5f, 98.5f),
                        Mathf.Clamp(g.y + RandRange(rng, -0.95f, 0.95f), 1.5f, 62.5f));
                    if (tp.x > 88.5f && tp.y < 10f) continue;

                    TerrainType t2 = layout.Evaluate(tp).type;
                    if (t2 != TerrainType.Plains && t2 != TerrainType.Hill) continue;
                    if (layout.RoadDistance(tp) < 1.9f) continue;
                    if (layout.WaterSignedDistance(tp) < 1.3f) continue;
                    if (PointInAnyField(layout, tp, 0.2f)) continue;

                    layout.Decor.Add(new Decor
                    {
                        pos = tp,
                        radius = RandRange(rng, 0.32f, 0.50f),
                        kind = pine ? DecorKind.PineTree : DecorKind.Tree,
                        phase = RandRange(rng, 0f, 6.283185f),
                        dark = rng.NextDouble() < 0.25
                    });
                }
            }

            int targetRockGroups = rng.Next(18, 30);
            int rockGroups = 0;
            for (int tries = 0; tries < 360 && rockGroups < targetRockGroups; tries++)
            {
                Vector2 g = new Vector2(RandRange(rng, 2f, 98f), RandRange(rng, 2f, 62f));
                if (g.x > 88f && g.y < 10.5f) continue;

                TerrainInfo ti = layout.Evaluate(g);
                if (ti.type != TerrainType.Plains && ti.type != TerrainType.Hill) continue;
                if (ti.elevation <= 0.18f && rng.NextDouble() > 0.30) continue;
                if (layout.RoadDistance(g) < 1.8f) continue;
                if (layout.WaterSignedDistance(g) < 1.0f) continue;
                if (PointInAnyField(layout, g, 0.25f)) continue;

                rockGroups++;
                int count = rng.Next(1, 4);
                for (int k = 0; k < count; k++)
                {
                    Vector2 rp = new Vector2(
                        Mathf.Clamp(g.x + RandRange(rng, -0.55f, 0.55f), 1.5f, 98.5f),
                        Mathf.Clamp(g.y + RandRange(rng, -0.45f, 0.45f), 1.5f, 62.5f));
                    TerrainType t2 = layout.Evaluate(rp).type;
                    if (t2 != TerrainType.Plains && t2 != TerrainType.Hill) continue;
                    if (PointInAnyField(layout, rp, 0.1f)) continue;

                    layout.Decor.Add(new Decor
                    {
                        pos = rp,
                        radius = RandRange(rng, 0.15f, 0.30f),
                        kind = DecorKind.Rock,
                        phase = RandRange(rng, 0f, 6.283185f),
                        dark = false
                    });
                }
            }
        }

        /// <summary>
        /// Validates all gameplay invariants on the generated layout via grid evaluation and flood fill.
        /// </summary>
        public static bool ValidateLayout(MapLayout layout, out string reason)
        {
            if (layout.HasRiver)
            {
                bool hasTrib = layout.TributaryPaths != null && layout.TributaryPaths.Count > 0;
                int minCross = (hasTrib && !layout.HasSea) ? 3 : 2;
                int maxCross = hasTrib ? 6 : 4;
                if (layout.Crossings.Count < minCross || layout.Crossings.Count > maxCross)
                {
                    reason = $"Crossing count {layout.Crossings.Count} not in [{minCross},{maxCross}]";
                    return false;
                }
                for (int i = 0; i < layout.Crossings.Count; i++)
                {
                    Crossing cr = layout.Crossings[i];
                    if (cr.type != CrossingType.Bridge)
                    {
                        reason = $"Unexpected non-bridge crossing ({cr.type})";
                        return false;
                    }
                    if (cr.center.y < 6.0f || cr.center.y > 58.0f || cr.center.x < 15f || cr.center.x > 85f)
                    {
                        reason = $"Crossing {cr.center} outside safe margins";
                        return false;
                    }
                    for (int j = i + 1; j < layout.Crossings.Count; j++)
                    {
                        if (Vector2.Distance(cr.center, layout.Crossings[j].center) < 10.5f)
                        {
                            reason = "Crossings too close (< 10.5)";
                            return false;
                        }
                    }
                }
            }

            int gw = BattlefieldMap.GridW;
            int gh = BattlefieldMap.GridH;
            float cs = BattlefieldMap.CellSize;
            var grid = new TerrainInfo[gw, gh];
            int forestCells = 0;
            int passableCells = 0;

            for (int gx = 0; gx < gw; gx++)
            {
                float wx = (gx + 0.5f) * cs;
                for (int gy = 0; gy < gh; gy++)
                {
                    float wy = (gy + 0.5f) * cs;
                    TerrainInfo ti = layout.Evaluate(new Vector2(wx, wy));
                    grid[gx, gy] = ti;
                    if (!ti.impassable) passableCells++;
                    if (ti.type == TerrainType.Forest) forestCells++;
                }
            }

            float minPassable = layout.HasSea ? 0.50f : 0.66f;
            float passableRatio = (float)passableCells / (gw * gh);
            if (passableRatio < minPassable)
            {
                reason = $"Passable land {passableRatio * 100f:0.0}% < {minPassable * 100f:0}%";
                return false;
            }

            float forestRatio = (float)forestCells / (gw * gh);
            if (!layout.IsTrueRandom)
            {
                float minF, maxF;
                switch (layout.Archetype)
                {
                    case MapArchetype.OpenSteppe: minF = 0.01f; maxF = 0.11f; break;
                    case MapArchetype.HighlandRidge: minF = 0.02f; maxF = 0.14f; break;
                    case MapArchetype.WoodedValley: minF = 0.13f; maxF = 0.34f; break;
                    case MapArchetype.TwinDefiles: minF = 0.06f; maxF = 0.21f; break;
                    default: minF = 0.045f; maxF = 0.15f; break;
                }
                if (forestRatio < minF || forestRatio > maxF)
                {
                    reason = $"Forest cover {forestRatio * 100f:0.0}% outside [{minF * 100f:0}%,{maxF * 100f:0}%]";
                    return false;
                }
            }
            else if (layout.TargetForestDensity >= 0f)
            {
                float t = layout.TargetForestDensity;
                float effectiveForestRatio = (layout.BiomeId >= 0 && layout.HasSea && passableCells > 0)
                    ? (float)forestCells / passableCells
                    : forestRatio;
                float minF = t <= 0.02f ? 0f : Mathf.Max(0f, t - 0.20f);
                float maxF = t <= 0.02f ? 0.05f : Mathf.Min(0.75f, t + 0.24f);
                if (effectiveForestRatio < minF || effectiveForestRatio > maxF)
                {
                    reason = $"Forest cover {effectiveForestRatio * 100f:0.0}% outside configured [{minF * 100f:0}%,{maxF * 100f:0}%]";
                    return false;
                }
            }
            else if (forestRatio < 0.01f || forestRatio > 0.36f)
            {
                reason = $"Forest cover {forestRatio * 100f:0.0}% outside [1%,36%]";
                return false;
            }

            // Check deploy zones have plenty of passable land (>= 44% on coastal seas, else >= 50%)
            float minDeploy = layout.HasSea ? 0.44f : 0.50f;
            if (DeployPassableRatio(grid, BattlefieldMap.PlayerDeployRect, cs, gw, gh) < minDeploy ||
                DeployPassableRatio(grid, BattlefieldMap.EnemyDeployRect, cs, gw, gh) < minDeploy)
            {
                reason = "Deploy zone obstructed";
                return false;
            }

            // Flood fill from west deploy center; verify east deploy & all crossings are reachable
            int startX = Mathf.Clamp(Mathf.FloorToInt(BattlefieldMap.PlayerDeployRect.center.x / cs), 0, gw - 1);
            int startY = Mathf.Clamp(Mathf.FloorToInt(BattlefieldMap.PlayerDeployRect.center.y / cs), 0, gh - 1);
            if (grid[startX, startY].impassable)
            {
                reason = "West deploy center impassable";
                return false;
            }

            var visited = new bool[gw, gh];
            var queue = new Queue<int>(gw * gh / 2);
            visited[startX, startY] = true;
            queue.Enqueue(startY * gw + startX);

            int[] dx4 = { 1, -1, 0, 0 };
            int[] dy4 = { 0, 0, 1, -1 };

            while (queue.Count > 0)
            {
                int cur = queue.Dequeue();
                int cx = cur % gw;
                int cy = cur / gw;
                for (int d = 0; d < 4; d++)
                {
                    int nx = cx + dx4[d];
                    int ny = cy + dy4[d];
                    if (nx < 0 || nx >= gw || ny < 0 || ny >= gh) continue;
                    if (visited[nx, ny] || grid[nx, ny].impassable) continue;
                    visited[nx, ny] = true;
                    queue.Enqueue(ny * gw + nx);
                }
            }

            int eastX = Mathf.Clamp(Mathf.FloorToInt(BattlefieldMap.EnemyDeployRect.center.x / cs), 0, gw - 1);
            int eastY = Mathf.Clamp(Mathf.FloorToInt(BattlefieldMap.EnemyDeployRect.center.y / cs), 0, gh - 1);
            if (!visited[eastX, eastY])
            {
                reason = "East deploy zone unreachable from West deploy zone";
                return false;
            }

            for (int i = 0; i < layout.Crossings.Count; i++)
            {
                Crossing cr = layout.Crossings[i];
                Vector2 perp = new Vector2(cr.cosA, cr.sinA);
                Vector2 bankA = cr.center - perp * (cr.halfExtents.x + 0.75f);
                Vector2 bankB = cr.center + perp * (cr.halfExtents.x + 0.75f);

                int crx = Mathf.Clamp(Mathf.FloorToInt(cr.center.x / cs), 0, gw - 1);
                int cry = Mathf.Clamp(Mathf.FloorToInt(cr.center.y / cs), 0, gh - 1);
                int ax = Mathf.Clamp(Mathf.FloorToInt(bankA.x / cs), 0, gw - 1);
                int ay = Mathf.Clamp(Mathf.FloorToInt(bankA.y / cs), 0, gh - 1);
                int bx = Mathf.Clamp(Mathf.FloorToInt(bankB.x / cs), 0, gw - 1);
                int by = Mathf.Clamp(Mathf.FloorToInt(bankB.y / cs), 0, gh - 1);

                if (!visited[crx, cry] || !visited[ax, ay] || !visited[bx, by])
                {
                    reason = $"Crossing {cr.name} disconnected";
                    return false;
                }
            }

            bool allowForestSpawn = forestRatio > 0.36f;
            for (int i = 0; i < DefaultSpawnPositions.Length; i++)
            {
                bool ok = allowForestSpawn
                    ? HasPassableGroundNear(grid, DefaultSpawnPositions[i], 6.5f)
                    : HasOpenGroundNear(grid, DefaultSpawnPositions[i], 6.5f);
                if (!ok)
                {
                    reason = $"Default spawn #{i} at {DefaultSpawnPositions[i]} lacks open ground within 6.5u";
                    return false;
                }
            }

            reason = null;
            return true;
        }

        private static bool HasPassableGroundNear(TerrainInfo[,] grid, Vector2 pos, float maxRadius)
        {
            int sx = Mathf.Clamp(Mathf.FloorToInt(pos.x / BattlefieldMap.CellSize), 0, BattlefieldMap.GridW - 1);
            int sy = Mathf.Clamp(Mathf.FloorToInt(pos.y / BattlefieldMap.CellSize), 0, BattlefieldMap.GridH - 1);
            if (!grid[sx, sy].impassable) return true;

            for (float r = 0.5f; r <= maxRadius; r += 0.5f)
            {
                const int steps = 12;
                for (int k = 0; k < steps; k++)
                {
                    float ang = k * (Mathf.PI * 2f / steps);
                    Vector2 probe = new Vector2(pos.x + Mathf.Cos(ang) * r, pos.y + Mathf.Sin(ang) * r);
                    if (probe.x < 1.5f || probe.x > BattlefieldMap.MapWidth - 1.5f ||
                        probe.y < 1.5f || probe.y > BattlefieldMap.MapHeight - 1.5f)
                        continue;
                    int gx = Mathf.Clamp(Mathf.FloorToInt(probe.x / BattlefieldMap.CellSize), 0, BattlefieldMap.GridW - 1);
                    int gy = Mathf.Clamp(Mathf.FloorToInt(probe.y / BattlefieldMap.CellSize), 0, BattlefieldMap.GridH - 1);
                    if (!grid[gx, gy].impassable) return true;
                }
            }
            return false;
        }

        private static float DeployPassableRatio(TerrainInfo[,] grid, Rect rect, float cs, int gw, int gh)
        {
            int x0 = Mathf.Clamp(Mathf.FloorToInt(rect.xMin / cs), 0, gw - 1);
            int x1 = Mathf.Clamp(Mathf.FloorToInt(rect.xMax / cs), 0, gw - 1);
            int y0 = Mathf.Clamp(Mathf.FloorToInt(rect.yMin / cs), 0, gh - 1);
            int y1 = Mathf.Clamp(Mathf.FloorToInt(rect.yMax / cs), 0, gh - 1);
            int total = 0, pass = 0;
            for (int x = x0; x <= x1; x++)
            {
                for (int y = y0; y <= y1; y++)
                {
                    total++;
                    if (!grid[x, y].impassable) pass++;
                }
            }
            return total > 0 ? (float)pass / total : 0f;
        }

        private static bool HasOpenGroundNear(TerrainInfo[,] grid, Vector2 pos, float maxRadius)
        {
            if (IsOpenCell(grid, pos)) return true;

            for (float r = 0.5f; r <= maxRadius; r += 0.5f)
            {
                const int steps = 12;
                for (int k = 0; k < steps; k++)
                {
                    float ang = k * (Mathf.PI * 2f / steps);
                    Vector2 probe = new Vector2(pos.x + Mathf.Cos(ang) * r, pos.y + Mathf.Sin(ang) * r);
                    if (probe.x < 1.5f || probe.x > BattlefieldMap.MapWidth - 1.5f ||
                        probe.y < 1.5f || probe.y > BattlefieldMap.MapHeight - 1.5f)
                        continue;
                    if (IsOpenCell(grid, probe)) return true;
                }
            }
            return false;
        }

        private static bool IsOpenCell(TerrainInfo[,] grid, Vector2 p)
        {
            int gx = Mathf.Clamp(Mathf.FloorToInt(p.x / BattlefieldMap.CellSize), 0, BattlefieldMap.GridW - 1);
            int gy = Mathf.Clamp(Mathf.FloorToInt(p.y / BattlefieldMap.CellSize), 0, BattlefieldMap.GridH - 1);
            TerrainInfo ti = grid[gx, gy];
            return !ti.impassable && ti.type != TerrainType.Forest;
        }

        private static Vector2[] SampleCatmullRom(List<Vector2> pts, int samplesPerSpan)
        {
            int n = pts.Count;
            var extended = new Vector2[n + 2];
            extended[0] = pts[0];
            for (int i = 0; i < n; i++) extended[i + 1] = pts[i];
            extended[n + 1] = pts[n - 1];

            int spans = n - 1;
            var result = new Vector2[spans * samplesPerSpan + 1];
            int write = 0;

            for (int i = 1; i <= spans; i++)
            {
                Vector2 p0 = extended[i - 1];
                Vector2 p1 = extended[i];
                Vector2 p2 = extended[i + 1];
                Vector2 p3 = extended[i + 2];

                for (int k = 0; k < samplesPerSpan; k++)
                {
                    float t = (float)k / samplesPerSpan;
                    float t2 = t * t;
                    float t3 = t2 * t;
                    result[write++] = 0.5f * (
                        (2f * p1) +
                        (-p0 + p2) * t +
                        (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 +
                        (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
                }
            }

            result[write] = pts[n - 1];
            return result;
        }

        private static Vector2 ClosestPointByX(Vector2[] poly, float targetX)
        {
            Vector2 best = poly[0];
            float bestDiff = Mathf.Abs(best.x - targetX);
            for (int i = 1; i < poly.Length; i++)
            {
                float d = Mathf.Abs(poly[i].x - targetX);
                if (d < bestDiff)
                {
                    bestDiff = d;
                    best = poly[i];
                }
            }
            return best;
        }

        private static float BiasUnitSample(float u, float bias, float strength)
        {
            // Smooth zero-clipped directional warp in [0..1] concentrating samples toward the biased side
            float b = Mathf.Clamp(bias, -1f, 1f) * strength;
            float arch = 4f * u * (1f - u);
            return Mathf.Clamp01(u + b * arch);
        }

        private static float RandRange(System.Random rng, float min, float max)
        {
            return min + (float)rng.NextDouble() * (max - min);
        }

        private static void Shuffle<T>(System.Random rng, List<T> list)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                T tmp = list[i];
                list[i] = list[j];
                list[j] = tmp;
            }
        }
    }
}
