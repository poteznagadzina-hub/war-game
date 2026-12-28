using System;
using System.Collections.Generic;
using UnityEngine;

namespace WarGame
{
    /// <summary>
    /// Generates seeded random medieval battlefields across 5 distinct tactical archetypes:
    /// RiverCrossing, HighlandRidge, WoodedValley, OpenSteppe, and TwinDefiles.
    /// </summary>
    public static partial class BattlefieldGenerator
    {
        public static readonly Vector2[] DefaultSpawnPositions =
        {
            // Player army (West) — scaled proportionally to MapWidth x MapHeight
            new Vector2(14f * BattlefieldConstants.MapWidth / 100f, 32f * BattlefieldConstants.MapHeight / 64f),
            new Vector2(22f * BattlefieldConstants.MapWidth / 100f, 42f * BattlefieldConstants.MapHeight / 64f),
            new Vector2(23f * BattlefieldConstants.MapWidth / 100f, 32f * BattlefieldConstants.MapHeight / 64f),
            new Vector2(22f * BattlefieldConstants.MapWidth / 100f, 22f * BattlefieldConstants.MapHeight / 64f),
            new Vector2(16f * BattlefieldConstants.MapWidth / 100f, 39f * BattlefieldConstants.MapHeight / 64f),
            new Vector2(16f * BattlefieldConstants.MapWidth / 100f, 25f * BattlefieldConstants.MapHeight / 64f),
            new Vector2(19f * BattlefieldConstants.MapWidth / 100f, 51f * BattlefieldConstants.MapHeight / 64f),
            new Vector2(19f * BattlefieldConstants.MapWidth / 100f, 13f * BattlefieldConstants.MapHeight / 64f),
            // Enemy army (East)
            new Vector2(85f * BattlefieldConstants.MapWidth / 100f, 34f * BattlefieldConstants.MapHeight / 64f),
            new Vector2(77f * BattlefieldConstants.MapWidth / 100f, 43f * BattlefieldConstants.MapHeight / 64f),
            new Vector2(76f * BattlefieldConstants.MapWidth / 100f, 33f * BattlefieldConstants.MapHeight / 64f),
            new Vector2(77f * BattlefieldConstants.MapWidth / 100f, 21f * BattlefieldConstants.MapHeight / 64f),
            new Vector2(83f * BattlefieldConstants.MapWidth / 100f, 40f * BattlefieldConstants.MapHeight / 64f),
            new Vector2(83f * BattlefieldConstants.MapWidth / 100f, 24f * BattlefieldConstants.MapHeight / 64f),
            new Vector2(80f * BattlefieldConstants.MapWidth / 100f, 52f * BattlefieldConstants.MapHeight / 64f),
            new Vector2(80f * BattlefieldConstants.MapWidth / 100f, 13f * BattlefieldConstants.MapHeight / 64f)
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

            ScaleLayoutToWorld(layout);
            return layout;
        }

        private static void ScaleLayoutToWorld(MapLayout layout)
        {
            if (layout == null) return;
            float sx = BattlefieldConstants.MapWidth / 100f;
            float sy = BattlefieldConstants.MapHeight / 64f;
            if (Mathf.Approximately(sx, 1f) && Mathf.Approximately(sy, 1f)) return;
            float sr = (sx + sy) * 0.5f;

            layout.WorldWidth = BattlefieldConstants.MapWidth;
            layout.WorldHeight = BattlefieldConstants.MapHeight;
            layout.RiverBaseX *= sx;
            layout.WestOverlook = new Vector2(layout.WestOverlook.x * sx, layout.WestOverlook.y * sy);
            layout.EastOverlook = new Vector2(layout.EastOverlook.x * sx, layout.EastOverlook.y * sy);

            // Adjust continuous procedural noise frequencies and offsets so features scale with map size
            if (layout.NoiseElevFreq > 0f) layout.NoiseElevFreq /= sr;
            if (layout.NoiseForestFreq > 0f) layout.NoiseForestFreq /= sr;
            layout.NoiseElevOffset = new Vector2(layout.NoiseElevOffset.x * sx, layout.NoiseElevOffset.y * sy);
            layout.NoiseForestOffset = new Vector2(layout.NoiseForestOffset.x * sx, layout.NoiseForestOffset.y * sy);

            // Classic preset river params
            layout.River.a1 *= sx;
            layout.River.f1 /= sy;
            layout.River.a2 *= sx;
            layout.River.f2 /= sy;
            layout.River.baseHalfWidth *= Mathf.Lerp(1f, sr, 0.5f);

            // Wild river path & widths
            for (int i = 0; i < layout.RiverPath.Count; i++)
                layout.RiverPath[i] = new Vector2(layout.RiverPath[i].x * sx, layout.RiverPath[i].y * sy);
            float wScale = Mathf.Lerp(1f, sr, 0.5f);
            for (int i = 0; i < layout.RiverWidths.Count; i++)
                layout.RiverWidths[i] *= wScale;

            for (int t = 0; t < layout.TributaryPaths.Count; t++)
            {
                var tp = layout.TributaryPaths[t];
                for (int i = 0; i < tp.Count; i++)
                    tp[i] = new Vector2(tp[i].x * sx, tp[i].y * sy);
            }
            for (int t = 0; t < layout.TributaryWidths.Count; t++)
            {
                var tw = layout.TributaryWidths[t];
                for (int i = 0; i < tw.Count; i++)
                    tw[i] *= wScale;
            }

            // Crossings (keep crossing width usable by squads, scale span along river)
            for (int i = 0; i < layout.Crossings.Count; i++)
            {
                Crossing c = layout.Crossings[i];
                c.center = new Vector2(c.center.x * sx, c.center.y * sy);
                c.halfExtents = new Vector2(c.halfExtents.x * wScale, c.halfExtents.y * 1.15f);
                layout.Crossings[i] = c;
            }

            // Roads
            for (int r = 0; r < layout.Roads.Count; r++)
            {
                Vector2[] road = layout.Roads[r];
                if (road == null) continue;
                for (int i = 0; i < road.Length; i++)
                    road[i] = new Vector2(road[i].x * sx, road[i].y * sy);
            }

            // Lakes
            for (int i = 0; i < layout.Lakes.Count; i++)
            {
                Lake l = layout.Lakes[i];
                l.center = new Vector2(l.center.x * sx, l.center.y * sy);
                l.rx *= sx;
                l.ry *= sy;
                layout.Lakes[i] = l;
            }

            // Sea body
            if (layout.Sea.kind != SeaKind.None)
            {
                SeaBody sb = layout.Sea;
                sb.shoreBaseY *= sy;
                sb.a1 *= sy;
                sb.f1 /= sx;
                sb.a2 *= sy;
                sb.f2 /= sx;
                sb.center = new Vector2(sb.center.x * sx, sb.center.y * sy);
                sb.rx *= sx;
                sb.ry *= sy;
                sb.labelPos = new Vector2(sb.labelPos.x * sx, sb.labelPos.y * sy);
                layout.Sea = sb;
            }

            // Hills
            for (int i = 0; i < layout.Hills.Count; i++)
            {
                Hill h = layout.Hills[i];
                h.center = new Vector2(h.center.x * sx, h.center.y * sy);
                h.rx *= sx;
                h.ry *= sy;
                layout.Hills[i] = h;
            }

            // Forests
            for (int i = 0; i < layout.Forests.Count; i++)
            {
                Forest f = layout.Forests[i];
                f.center = new Vector2(f.center.x * sx, f.center.y * sy);
                f.radius *= sr;
                if (f.blobs != null)
                {
                    for (int b = 0; b < f.blobs.Length; b++)
                    {
                        Vector3 bl = f.blobs[b];
                        f.blobs[b] = new Vector3(bl.x * sx, bl.y * sy, bl.z * sr);
                    }
                }
                layout.Forests[i] = f;
            }

            // Patchwork fields
            for (int i = 0; i < layout.Fields.Count; i++)
            {
                FieldPlot fp = layout.Fields[i];
                fp.center = new Vector2(fp.center.x * sx, fp.center.y * sy);
                fp.size = new Vector2(fp.size.x * sx, fp.size.y * sy);
                layout.Fields[i] = fp;
            }

            // Decor (scale positions so trees/rocks stay aligned with features)
            for (int i = 0; i < layout.Decor.Count; i++)
            {
                Decor d = layout.Decor[i];
                d.pos = new Vector2(d.pos.x * sx, d.pos.y * sy);
                d.radius *= Mathf.Lerp(1f, sr, 0.35f);
                layout.Decor[i] = d;
            }

            // Rebuild spatial acceleration buckets in scaled world coordinates
            layout.BuildRoadAccelerator();
            if (layout.HasRiver && layout.RiverPath.Count >= 2)
                layout.BuildRiverAccelerator();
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

    }
}
