using WarGame.Campaign;

namespace WarGame
{
    /// <summary>
    /// Pure C# tactical rules and modifiers for orthogonal BattleBiome values.
    /// Provides movement, fatigue/organisation drain, cavalry off-road penalty,
    /// visibility modifiers, and resolution from Congia world terrain + Season.
    /// </summary>
    public static class BattleBiomeRules
    {
        public static BattleBiome ResolveBiome(int worldBiomeId, Season season)
        {
            if (season == Season.Winter)
                return BattleBiome.Snow;

            switch (worldBiomeId)
            {
                case 1:  // Hot Desert
                case 2:  // Cold Desert
                    return BattleBiome.Desert;
                case 10: // Tundra
                case 11: // Glacier
                    return BattleBiome.Snow;
                case 12: // Wetland
                    return BattleBiome.Marsh;
                default:
                    return BattleBiome.Temperate;
            }
        }

        public static BattleBiome ResolveBiome(TerrainTileSample tile, Season season)
        {
            if (!tile.isValid)
                return season == Season.Winter ? BattleBiome.Snow : BattleBiome.Temperate;

            return ResolveBiome(tile.biomeId, season);
        }

        public static float GetMovementMultiplier(BattleBiome biome)
        {
            switch (biome)
            {
                case BattleBiome.Desert: return 0.94f;
                case BattleBiome.Snow: return 0.86f;
                case BattleBiome.Marsh: return 0.82f;
                default: return 1.00f;
            }
        }

        public static float GetFatigueDrainMultiplier(BattleBiome biome)
        {
            switch (biome)
            {
                case BattleBiome.Desert: return 1.35f;
                case BattleBiome.Snow: return 1.25f;
                case BattleBiome.Marsh: return 1.20f;
                default: return 1.00f;
            }
        }

        public static float GetCavalryOffRoadPenalty(BattleBiome biome)
        {
            switch (biome)
            {
                case BattleBiome.Desert: return 0.85f;
                case BattleBiome.Snow: return 0.78f;
                case BattleBiome.Marsh: return 0.68f;
                default: return 1.00f;
            }
        }

        public static float GetVisibilityMultiplier(BattleBiome biome)
        {
            switch (biome)
            {
                case BattleBiome.Desert: return 1.08f;
                case BattleBiome.Snow: return 0.82f;
                case BattleBiome.Marsh: return 0.88f;
                default: return 1.00f;
            }
        }

        public static float GetTerrainSpeedMultiplier(TerrainType terrain, bool isMounted)
        {
            switch (terrain)
            {
                case TerrainType.FrozenWater:
                    return isMounted ? 0.68f : 0.82f;
                case TerrainType.DeepSnow:
                    return isMounted ? 0.48f : 0.62f;
                case TerrainType.SandDune:
                    return isMounted ? 0.58f : 0.72f;
                case TerrainType.Bog:
                    return isMounted ? 0.40f : 0.55f;
                default:
                    return 1.00f;
            }
        }

        public static string GetBiomeLabel(BattleBiome biome)
        {
            switch (biome)
            {
                case BattleBiome.Desert: return "Desert";
                case BattleBiome.Snow: return "Snow";
                case BattleBiome.Marsh: return "Marsh";
                default: return "Temperate";
            }
        }
    }
}
