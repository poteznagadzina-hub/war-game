using System;
using UnityEngine;
using WarGame;
using WarGame.Campaign;

namespace CampaignSimTests
{
    internal static class BattleBiomeTests
    {
        public static void Register(Action<string, Action> run, Func<CongiaWorldBlueprint> getWorld)
        {
            run("BattleBiomes_Rules_ResolutionAndModifiers", TestRulesResolutionAndModifiers);
            run("BattleBiomes_AllFourBiomes_GenerateValidPassableMaps", TestAllFourBiomesGenerateValidMaps);
            run("BattleBiomes_Snow_ConvertsWaterToPassableFrozenWater", TestSnowConvertsWaterToFrozenWater);
            run("BattleBiomes_DefaultTemperate_BackwardCompatible", TestDefaultTemperateBackwardCompatible);
        }

        private static void TestRulesResolutionAndModifiers()
        {
            // Winter always forces Snow regardless of world biome
            TestAssert.Equal(BattleBiome.Snow, BattleBiomeRules.ResolveBiome(4, Season.Winter), "Grassland in Winter -> Snow");
            TestAssert.Equal(BattleBiome.Snow, BattleBiomeRules.ResolveBiome(1, Season.Winter), "Desert in Winter -> Snow");
            TestAssert.Equal(BattleBiome.Snow, BattleBiomeRules.ResolveBiome(12, Season.Winter), "Wetland in Winter -> Snow");

            // Non-winter world biome mapping
            TestAssert.Equal(BattleBiome.Desert, BattleBiomeRules.ResolveBiome(1, Season.Summer), "Hot Desert -> Desert");
            TestAssert.Equal(BattleBiome.Desert, BattleBiomeRules.ResolveBiome(2, Season.Autumn), "Cold Desert -> Desert");
            TestAssert.Equal(BattleBiome.Snow, BattleBiomeRules.ResolveBiome(10, Season.Spring), "Tundra -> Snow");
            TestAssert.Equal(BattleBiome.Snow, BattleBiomeRules.ResolveBiome(11, Season.Summer), "Glacier -> Snow");
            TestAssert.Equal(BattleBiome.Marsh, BattleBiomeRules.ResolveBiome(12, Season.Spring), "Wetland -> Marsh");
            TestAssert.Equal(BattleBiome.Temperate, BattleBiomeRules.ResolveBiome(4, Season.Spring), "Grassland -> Temperate");

            // Modifiers
            TestAssert.Approx(1.0f, BattleBiomeRules.GetMovementMultiplier(BattleBiome.Temperate), 0.001f, "Temperate move mult");
            TestAssert.True(BattleBiomeRules.GetFatigueDrainMultiplier(BattleBiome.Desert) > 1.0f, "Desert fatigue > 1");
            TestAssert.True(BattleBiomeRules.GetMovementMultiplier(BattleBiome.Snow) < 1.0f, "Snow move < 1");
            TestAssert.True(BattleBiomeRules.GetCavalryOffRoadPenalty(BattleBiome.Marsh) < 1.0f, "Marsh cav penalty < 1");
            TestAssert.True(BattleBiomeRules.GetVisibilityMultiplier(BattleBiome.Snow) < 1.0f, "Snow visibility < 1");
            TestAssert.True(BattleBiomeRules.GetTerrainSpeedMultiplier(TerrainType.FrozenWater, false) > 0.5f, "FrozenWater passable speed");
            TestAssert.True(BattleBiomeRules.GetTerrainSpeedMultiplier(TerrainType.Bog, true) < 0.5f, "Bog slows cavalry");
        }

        private static void TestAllFourBiomesGenerateValidMaps()
        {
            BattleBiome[] biomes = { BattleBiome.Temperate, BattleBiome.Desert, BattleBiome.Snow, BattleBiome.Marsh };
            foreach (BattleBiome b in biomes)
            {
                var cfg = new MapGenerationConfig
                {
                    autoRandomize = false,
                    Biome = b,
                    riverMode = RiverMode.Single,
                    seaMode = SeaMode.None,
                    lakeSetting = 0,
                    forestDensity = 0.15f,
                    hillIntensity = 0.45f,
                    roadDensity = 0.55f
                };
                MapLayout layout = BattlefieldGenerator.Generate(1207, cfg);
                TestAssert.NotNull(layout, $"Layout for {b}");
                bool valid = BattlefieldGenerator.ValidateLayout(layout, out string reason);
                TestAssert.True(valid, $"Layout for {b} should validate: {reason}");
            }
        }

        private static void TestSnowConvertsWaterToFrozenWater()
        {
            var cfg = new MapGenerationConfig
            {
                autoRandomize = false,
                Biome = BattleBiome.Snow,
                riverMode = RiverMode.Single,
                seaMode = SeaMode.None,
                lakeSetting = 0,
                forestDensity = 0.12f
            };
            MapLayout layout = BattlefieldGenerator.Generate(2025, cfg);
            layout.Biome = BattleBiome.Snow;
            TestAssert.True(layout.HasRiver && layout.RiverPath.Count > 0, "Snow layout has a river");

            int frozenCount = 0;
            int riverCount = 0;
            for (int x = 0; x < BattlefieldConstants.GridW; x += 2)
            {
                float wx = (x + 0.5f) * BattlefieldConstants.CellSize;
                for (int y = 0; y < BattlefieldConstants.GridH; y += 2)
                {
                    float wy = (y + 0.5f) * BattlefieldConstants.CellSize;
                    TerrainInfo ti = layout.Evaluate(new Vector2(wx, wy));
                    if (ti.type == TerrainType.FrozenWater)
                    {
                        TestAssert.True(!ti.impassable, "FrozenWater must be passable");
                        frozenCount++;
                    }
                    else if (ti.type == TerrainType.River)
                    {
                        riverCount++;
                    }
                }
            }
            TestAssert.True(frozenCount > 0, "Snow map should contain FrozenWater cells");
            TestAssert.Equal(0, riverCount, "Snow map should not contain liquid River cells");
        }

        private static void TestDefaultTemperateBackwardCompatible()
        {
            var defaultCfg = new MapGenerationConfig();
            TestAssert.Equal(BattleBiome.Temperate, defaultCfg.Biome, "Default config Biome is Temperate");
            MapLayout layout = BattlefieldGenerator.Generate(1207);
            TestAssert.NotNull(layout, "Default generated layout");
            TestAssert.Equal(BattleBiome.Temperate, layout.Biome, "Default layout Biome is Temperate");
            bool valid = BattlefieldGenerator.ValidateLayout(layout, out string reason);
            TestAssert.True(valid, $"Default layout validates: {reason}");
        }
    }
}
