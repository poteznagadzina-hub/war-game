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

    }
}
