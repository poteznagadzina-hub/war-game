using System.Collections.Generic;

namespace WarGame.Campaign
{
    public struct RecipeInput
    {
        public int goodId;
        public float qty;

        public RecipeInput(int goodId, float qty)
        {
            this.goodId = goodId;
            this.qty = qty;
        }
    }

    public sealed class CraftingRecipe
    {
        public int outputGoodId;
        public float outputQty;
        public RecipeInput[] inputs;
        public float laborWeight;
        public FiefTier requiredTier;
        public BuildingType bonusBuilding;
        public bool hasBonusBuilding;
        public float urbanAffinity;
        public bool requiresWater;
    }

    /// <summary>
    /// Complete medieval recipe catalog covering all 29 manufactured goods (IDs 43..71)
    /// plus biome extraction affinities for Congia's 42 raw goods (IDs 1..42).
    /// </summary>
    public static class ProductionRecipeCatalog
    {
        private static readonly CraftingRecipe[] Recipes =
        {
            // Textiles, Leather & Personal Gear
            Make(43, 1.4f, 0.8f, FiefTier.Village, BuildingType.ResourceWorkshop, false, 0.7f,
                new RecipeInput(10, 0.6f), new RecipeInput(16, 0.2f)),                                // Leather <- Cattle, Salt
            Make(44, 1.6f, 0.8f, FiefTier.Village, BuildingType.ResourceWorkshop, false, 0.8f,
                new RecipeInput(30, 0.7f), new RecipeInput(21, 0.3f)),                                // Cloth <- Wool, Hemp
            Make(45, 1.0f, 1.1f, FiefTier.Town, BuildingType.MarketHall, false, 1.2f,
                new RecipeInput(44, 0.65f), new RecipeInput(24, 0.2f)),                               // Garments <- Cloth, Dyes
            Make(54, 1.1f, 0.9f, FiefTier.Village, BuildingType.Barracks, false, 0.9f,
                new RecipeInput(43, 0.55f), new RecipeInput(21, 0.2f)),                               // Boots <- Leather, Hemp
            Make(55, 0.9f, 1.0f, FiefTier.Town, BuildingType.Stables, false, 0.9f,
                new RecipeInput(43, 0.5f), new RecipeInput(4, 0.25f)),                                // Tack <- Leather, Iron

            // Masonry, Glass, Cordage & Cooperage
            Make(46, 1.3f, 0.9f, FiefTier.Village, BuildingType.ResourceWorkshop, false, 0.9f,
                new RecipeInput(41, 0.7f), new RecipeInput(1, 0.3f)),                                 // Ceramics <- Clay, Wood
            Make(47, 0.9f, 1.2f, FiefTier.Town, BuildingType.ResourceWorkshop, false, 1.2f,
                new RecipeInput(42, 0.6f), new RecipeInput(1, 0.35f)),                                // Glass <- White sand, Wood
            Make(48, 1.5f, 0.6f, FiefTier.Village, BuildingType.HarborWharf, false, 0.7f,
                new RecipeInput(21, 0.75f)),                                                          // Ropes <- Hemp
            Make(56, 1.2f, 0.8f, FiefTier.Village, BuildingType.ResourceWorkshop, false, 0.8f,
                new RecipeInput(1, 0.65f), new RecipeInput(4, 0.2f)),                                 // Barrels <- Wood, Iron

            // Paper, Ink & Books
            Make(49, 1.2f, 1.0f, FiefTier.Town, BuildingType.Temple, false, 1.2f,
                new RecipeInput(44, 0.35f), new RecipeInput(1, 0.45f)),                               // Paper <- Cloth, Wood
            Make(50, 0.8f, 1.0f, FiefTier.Town, BuildingType.Temple, false, 1.3f,
                new RecipeInput(35, 0.35f), new RecipeInput(24, 0.25f)),                              // Ink <- Oil, Dyes
            Make(51, 0.5f, 1.4f, FiefTier.City, BuildingType.Temple, false, 1.5f,
                new RecipeInput(49, 0.5f), new RecipeInput(50, 0.2f), new RecipeInput(43, 0.15f)),    // Books <- Paper, Ink, Leather

            // Maritime
            Make(52, 0.8f, 1.0f, FiefTier.Town, BuildingType.HarborWharf, true, 1.0f,
                new RecipeInput(44, 0.55f), new RecipeInput(48, 0.3f)),                               // Sails <- Cloth, Ropes
            Make(53, 0.22f, 1.8f, FiefTier.City, BuildingType.HarborWharf, true, 1.3f,
                new RecipeInput(1, 1.2f), new RecipeInput(32, 0.3f), new RecipeInput(52, 0.25f), new RecipeInput(48, 0.35f)), // Boats

            // Metallurgy & Warfare
            Make(57, 0.85f, 1.2f, FiefTier.Town, BuildingType.ResourceWorkshop, false, 1.1f,
                new RecipeInput(5, 0.45f), new RecipeInput(6, 0.3f), new RecipeInput(34, 0.2f)),      // Bronze <- Copper, Tin, Coal
            Make(58, 1.0f, 1.0f, FiefTier.Village, BuildingType.ResourceWorkshop, false, 1.0f,
                new RecipeInput(4, 0.45f), new RecipeInput(1, 0.3f), new RecipeInput(34, 0.2f)),      // Tools <- Iron, Wood, Coal
            Make(59, 0.7f, 1.3f, FiefTier.Town, BuildingType.Barracks, false, 1.1f,
                new RecipeInput(4, 0.5f), new RecipeInput(1, 0.25f), new RecipeInput(34, 0.2f), new RecipeInput(43, 0.2f)), // Arms
            Make(60, 0.65f, 1.3f, FiefTier.Town, BuildingType.ArcheryGrounds, false, 1.1f,
                new RecipeInput(33, 0.55f), new RecipeInput(34, 0.35f)),                              // Gunpowder <- Saltpeter, Coal
            Make(61, 0.25f, 1.8f, FiefTier.City, BuildingType.Fortifications, false, 1.3f,
                new RecipeInput(57, 0.4f), new RecipeInput(4, 0.4f), new RecipeInput(1, 0.35f), new RecipeInput(60, 0.25f)), // Artillery

            // Currency & Luxuries
            Make(62, 0.45f, 1.5f, FiefTier.City, BuildingType.Courthouse, false, 1.5f,
                new RecipeInput(7, 0.35f), new RecipeInput(8, 0.12f), new RecipeInput(5, 0.25f)),     // Coins <- Silver, Gold, Copper
            Make(63, 0.35f, 1.5f, FiefTier.City, BuildingType.MarketHall, false, 1.5f,
                new RecipeInput(8, 0.22f), new RecipeInput(7, 0.2f), new RecipeInput(23, 0.25f)),     // Jewelry <- Gold, Silver, Gemstones
            Make(69, 0.9f, 0.8f, FiefTier.Village, BuildingType.Temple, false, 0.9f,
                new RecipeInput(15, 0.4f), new RecipeInput(21, 0.2f)),                                // Candles <- Honey, Hemp
            Make(70, 0.9f, 0.9f, FiefTier.Town, BuildingType.ResourceWorkshop, false, 1.0f,
                new RecipeInput(35, 0.45f), new RecipeInput(16, 0.25f)),                              // Soap <- Oil, Salt
            Make(71, 0.35f, 1.5f, FiefTier.City, BuildingType.MarketHall, false, 1.5f,
                new RecipeInput(25, 0.25f), new RecipeInput(27, 0.2f), new RecipeInput(47, 0.2f)),    // Perfume <- Incense, Spices, Glass

            // Preserved Food & Drink
            Make(64, 1.4f, 0.8f, FiefTier.Village, BuildingType.Granary, false, 0.7f,
                new RecipeInput(9, 0.55f), new RecipeInput(16, 0.25f)),                               // Preserved food <- Grain, Salt
            Make(65, 1.0f, 0.8f, FiefTier.Village, BuildingType.Granary, false, 0.8f,
                new RecipeInput(13, 0.5f)),                                                           // Vinegar <- Wine
            Make(66, 1.1f, 0.8f, FiefTier.Village, BuildingType.Granary, false, 0.7f,
                new RecipeInput(10, 0.55f), new RecipeInput(16, 0.15f)),                              // Cheese <- Cattle, Salt
            Make(67, 1.5f, 0.7f, FiefTier.Village, BuildingType.Granary, false, 0.9f,
                new RecipeInput(9, 0.65f), new RecipeInput(1, 0.2f)),                                 // Beer <- Grain, Wood
            Make(68, 0.85f, 1.1f, FiefTier.Town, BuildingType.MarketHall, false, 1.1f,
                new RecipeInput(9, 0.45f), new RecipeInput(38, 0.3f), new RecipeInput(1, 0.25f)),     // Liquor <- Grain, Sugar, Wood
        };

        private static Dictionary<int, CraftingRecipe> _byOutputId;

        public static IReadOnlyList<CraftingRecipe> AllRecipes => Recipes;

        public static CraftingRecipe GetRecipeForGood(int goodId)
        {
            if (_byOutputId == null)
            {
                _byOutputId = new Dictionary<int, CraftingRecipe>(Recipes.Length);
                for (int i = 0; i < Recipes.Length; i++)
                    _byOutputId[Recipes[i].outputGoodId] = Recipes[i];
            }
            CraftingRecipe r;
            return _byOutputId.TryGetValue(goodId, out r) ? r : null;
        }

        public static bool IsManufactured(int goodId)
        {
            return goodId >= 43 && goodId <= 71;
        }

        public static float GetBiomeExtractionMultiplier(int goodId, int biomeId, bool hasRiver, bool isCoastal, float elevation)
        {
            // Congia biomes: 0=Marine, 1=Hot desert, 2=Cold desert, 3=Savanna, 4=Grassland,
            // 5=Tropical seasonal, 6=Temperate deciduous, 7=Tropical rainforest, 8=Temperate rainforest,
            // 9=Taiga, 10=Tundra, 11=Glacier, 12=Wetland
            float mult = 1.0f;

            switch (goodId)
            {
                case 1: // Wood
                case 32: // Tar
                case 36: // Mahogany
                    if (biomeId == 6 || biomeId == 8 || biomeId == 9 || biomeId == 7) mult = 1.45f;
                    else if (biomeId == 4 || biomeId == 2 || biomeId == 10 || biomeId == 11) mult = 0.35f;
                    break;
                case 9: // Grain
                case 10: // Cattle
                case 14: // Olives
                case 21: // Hemp
                case 30: // Wool
                case 18: // Horses
                case 38: // Sugar
                    if (biomeId == 4) mult = 1.50f;
                    else if (biomeId == 6) mult = 1.20f;
                    else if (biomeId == 11 || biomeId == 10) mult = 0.15f;
                    else if (biomeId == 2) mult = 0.55f;
                    if (hasRiver) mult *= 1.15f;
                    break;
                case 11: // Fish
                case 22: // Pearls
                case 37: // Blubber
                case 28: // Amber
                case 16: // Salt
                    if (isCoastal) mult = 1.60f;
                    else if (hasRiver) mult = 1.10f;
                    else mult = 0.25f;
                    break;
                case 2: // Stone
                case 3: // Marble
                case 4: // Iron
                case 5: // Copper
                case 6: // Tin
                case 7: // Silver
                case 8: // Gold
                case 23: // Gemstones
                case 33: // Saltpeter
                case 34: // Coal
                    if (elevation >= 40f) mult = 1.55f;
                    else if (elevation >= 25f) mult = 1.25f;
                    else mult = 0.70f;
                    break;
                case 29: // Furs
                case 12: // Game
                    if (biomeId == 9 || biomeId == 10 || biomeId == 8) mult = 1.45f;
                    else if (biomeId == 6) mult = 1.15f;
                    break;
                case 41: // Clay
                    if (hasRiver || biomeId == 12) mult = 1.45f;
                    break;
                case 42: // White sand
                    if (isCoastal || biomeId == 2) mult = 1.50f;
                    break;
                case 20: // Camels
                case 17: // Dates
                    if (biomeId == 2) mult = 1.40f;
                    else mult = 0.55f;
                    break;
            }
            return mult;
        }

        private static CraftingRecipe Make(
            int outputGoodId,
            float outputQty,
            float laborWeight,
            FiefTier requiredTier,
            BuildingType bonusBuilding,
            bool requiresWater,
            float urbanAffinity,
            params RecipeInput[] inputs)
        {
            return new CraftingRecipe
            {
                outputGoodId = outputGoodId,
                outputQty = outputQty,
                inputs = inputs,
                laborWeight = laborWeight,
                requiredTier = requiredTier,
                bonusBuilding = bonusBuilding,
                hasBonusBuilding = true,
                requiresWater = requiresWater,
                urbanAffinity = urbanAffinity
            };
        }
    }
}
