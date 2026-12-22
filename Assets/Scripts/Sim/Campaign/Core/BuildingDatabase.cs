using System;
using System.Collections.Generic;
using System.Text;

namespace WarGame.Campaign
{
    public sealed class BuildingLevelStats
    {
        public int level;
        public int cost;
        public int buildDays;
        public float taxBonusFlat;
        public float taxBonusPct;
        public float tradeBonusPct;
        public float prosperityPerMonth;
        public float loyaltyBonus;
        public int maxGarrisonBonus;
        public float defenseBonus;
        public float travelSpeedBonus;
        public float cavalrySpeedBonusPct;
        public float courierSpeedBonusPct;
        public float weaponDamageBonusPct;
        public float armorBonusPct;
        public float rangedDamageBonusPct;
        public float rangedRangeBonusPct;
        public float seaSpeedBonusPct;
        public int supplyStockBonus;
        public bool unlocksHeavyArmor;
        public bool unlocksArchers;
        public bool unlocksCavalry;
    }

    public sealed class BuildingDefinition
    {
        public BuildingType buildingType;
        public string displayName;
        public BuildingCategory category;
        public bool requiresWater;
        public string description;
        public BuildingLevelStats[] levels; // Index 0 = Lv1, ... Length-1 = MaxLevel

        public bool unlocksHeavyArmor;
        public bool unlocksArchers;
        public bool unlocksCavalry;

        public int MaxLevel => (levels != null && levels.Length > 0) ? levels.Length : BuildingDatabase.MaxBuildingLevel;

        public BuildingLevelStats GetLevel(int level)
        {
            if (levels == null || levels.Length == 0) return null;
            int idx = level - 1;
            if (idx < 0) idx = 0;
            if (idx >= levels.Length) idx = levels.Length - 1;
            return levels[idx];
        }
    }

    public sealed class InvestmentDefinition
    {
        public InvestmentType investmentType;
        public string displayName;
        public int cost;
        public int cooldownDays;
        public float prosperityDelta;
        public float developmentDelta;
        public float loyaltyDelta;
        public int garrisonDelta;
        public string description;
    }

    public struct FiefBuildingBonuses
    {
        public float taxBonusFlat;
        public float taxBonusPct;
        public float tradeBonusPct;
        public float prosperityPerMonth;
        public float loyaltyBonus;
        public int maxGarrisonBonus;
        public float defenseBonus;
        public float travelSpeedBonus;
        public float cavalrySpeedBonusPct;
        public float courierSpeedBonusPct;
        public float weaponDamageBonusPct;
        public float armorBonusPct;
        public float rangedDamageBonusPct;
        public float rangedRangeBonusPct;
        public float seaSpeedBonusPct;
        public int supplyStockBonus;
        public bool unlocksHeavyArmor;
        public bool unlocksArchers;
        public bool unlocksCavalry;
    }

    /// <summary>
    /// Static catalog of all 16 campaign buildings (10 legacy Lv 1-3, Stables &amp; 5 specialist buildings Lv 1-10),
    /// 4 fief investments, fief tier caps, tax policy formulas, noble rank squad caps, and strategic resource synergies.
    /// Pure C# (no Unity ECalls) so headless simulations and tests can call every method directly.
    /// </summary>
    public static class BuildingDatabase
    {
        public const int MaxBuildingLevel = 3;
        public const int ExtendedMaxBuildingLevel = 10;

        private static readonly BuildingDefinition[] Buildings =
        {
            new BuildingDefinition
            {
                buildingType = BuildingType.Granary,
                displayName = "Granary",
                category = BuildingCategory.Economy,
                requiresWater = false,
                description = "Stores harvest surplus to grow prosperity, steady popular loyalty, and sustain defenders in a siege.",
                levels = new[]
                {
                    new BuildingLevelStats { level = 1, cost = 180, buildDays = 12, taxBonusFlat = 8f, prosperityPerMonth = 0.6f, loyaltyBonus = 3f, maxGarrisonBonus = 30 },
                    new BuildingLevelStats { level = 2, cost = 360, buildDays = 20, taxBonusFlat = 16f, prosperityPerMonth = 1.2f, loyaltyBonus = 6f, maxGarrisonBonus = 60 },
                    new BuildingLevelStats { level = 3, cost = 650, buildDays = 30, taxBonusFlat = 26f, prosperityPerMonth = 2.0f, loyaltyBonus = 10f, maxGarrisonBonus = 100 }
                }
            },
            new BuildingDefinition
            {
                buildingType = BuildingType.MarketHall,
                displayName = "Market Hall",
                category = BuildingCategory.Economy,
                requiresWater = false,
                description = "Chartered trading hall that boosts tax assessment, merchant charter profits, and urban prosperity.",
                levels = new[]
                {
                    new BuildingLevelStats { level = 1, cost = 240, buildDays = 15, taxBonusPct = 0.08f, tradeBonusPct = 0.15f, prosperityPerMonth = 0.4f },
                    new BuildingLevelStats { level = 2, cost = 480, buildDays = 24, taxBonusPct = 0.16f, tradeBonusPct = 0.30f, prosperityPerMonth = 0.9f },
                    new BuildingLevelStats { level = 3, cost = 820, buildDays = 36, taxBonusPct = 0.25f, tradeBonusPct = 0.50f, prosperityPerMonth = 1.5f }
                }
            },
            new BuildingDefinition
            {
                buildingType = BuildingType.ResourceWorkshop,
                displayName = "Resource Workshop",
                category = BuildingCategory.Economy,
                requiresWater = false,
                description = "Guild artisans refine local raw commodities into high-value export wares and reliable excise revenue.",
                levels = new[]
                {
                    new BuildingLevelStats { level = 1, cost = 220, buildDays = 14, taxBonusFlat = 14f, tradeBonusPct = 0.10f, prosperityPerMonth = 0.3f },
                    new BuildingLevelStats { level = 2, cost = 440, buildDays = 22, taxBonusFlat = 28f, tradeBonusPct = 0.22f, prosperityPerMonth = 0.6f },
                    new BuildingLevelStats { level = 3, cost = 760, buildDays = 34, taxBonusFlat = 48f, tradeBonusPct = 0.35f, prosperityPerMonth = 1.0f }
                }
            },
            new BuildingDefinition
            {
                buildingType = BuildingType.HarborWharf,
                displayName = "Harbor Wharf",
                category = BuildingCategory.Economy,
                requiresWater = true,
                description = "River or coastal quayside enabling maritime trade charters, customs dues, and faster embarkation.",
                levels = new[]
                {
                    new BuildingLevelStats { level = 1, cost = 280, buildDays = 18, taxBonusFlat = 12f, tradeBonusPct = 0.20f, prosperityPerMonth = 0.4f, travelSpeedBonus = 0.10f },
                    new BuildingLevelStats { level = 2, cost = 540, buildDays = 28, taxBonusFlat = 24f, tradeBonusPct = 0.40f, prosperityPerMonth = 0.8f, travelSpeedBonus = 0.20f },
                    new BuildingLevelStats { level = 3, cost = 900, buildDays = 40, taxBonusFlat = 40f, tradeBonusPct = 0.65f, prosperityPerMonth = 1.4f, travelSpeedBonus = 0.30f }
                }
            },
            new BuildingDefinition
            {
                buildingType = BuildingType.Barracks,
                displayName = "Barracks",
                category = BuildingCategory.Military,
                requiresWater = false,
                unlocksHeavyArmor = true,
                description = "Permanent infantry quarters and armory. Expands garrison capacity and unlocks Plate Armor at Lv 2+.",
                levels = new[]
                {
                    new BuildingLevelStats { level = 1, cost = 200, buildDays = 14, maxGarrisonBonus = 80, defenseBonus = 0.05f, unlocksHeavyArmor = false },
                    new BuildingLevelStats { level = 2, cost = 420, buildDays = 22, maxGarrisonBonus = 160, defenseBonus = 0.10f, unlocksHeavyArmor = true },
                    new BuildingLevelStats { level = 3, cost = 740, buildDays = 32, maxGarrisonBonus = 260, defenseBonus = 0.15f, unlocksHeavyArmor = true }
                }
            },
            new BuildingDefinition
            {
                buildingType = BuildingType.ArcheryGrounds,
                displayName = "Archery Grounds",
                category = BuildingCategory.Military,
                requiresWater = false,
                unlocksArchers = true,
                description = "Butts, fletchers, and arbalest workshops. Unlocks Archer & Crossbow recruitment and strengthens rampart fire.",
                levels = new[]
                {
                    new BuildingLevelStats { level = 1, cost = 190, buildDays = 14, maxGarrisonBonus = 50, defenseBonus = 0.08f, unlocksArchers = true },
                    new BuildingLevelStats { level = 2, cost = 380, buildDays = 22, maxGarrisonBonus = 110, defenseBonus = 0.16f, unlocksArchers = true },
                    new BuildingLevelStats { level = 3, cost = 680, buildDays = 32, maxGarrisonBonus = 180, defenseBonus = 0.24f, unlocksArchers = true }
                }
            },
            new BuildingDefinition
            {
                buildingType = BuildingType.Stables,
                displayName = "Stables",
                category = BuildingCategory.Military,
                requiresWater = false,
                unlocksCavalry = true,
                description = "Breeding paddocks and remount depots (Lv 1-10). Unlocks Cavalry and accelerates horsemen and couriers recruited here.",
                levels = BuildStablesLevels()
            },
            new BuildingDefinition
            {
                buildingType = BuildingType.Fortifications,
                displayName = "Fortifications",
                category = BuildingCategory.Military,
                requiresWater = false,
                description = "Curtain walls, gatehouses, and stone keeps that drastically slow enemy sieges and enlarge garrison walls.",
                levels = new[]
                {
                    new BuildingLevelStats { level = 1, cost = 300, buildDays = 20, loyaltyBonus = 2f, maxGarrisonBonus = 100, defenseBonus = 0.20f },
                    new BuildingLevelStats { level = 2, cost = 620, buildDays = 32, loyaltyBonus = 4f, maxGarrisonBonus = 220, defenseBonus = 0.40f },
                    new BuildingLevelStats { level = 3, cost = 1050, buildDays = 45, loyaltyBonus = 6f, maxGarrisonBonus = 380, defenseBonus = 0.65f }
                }
            },
            new BuildingDefinition
            {
                buildingType = BuildingType.Courthouse,
                displayName = "Courthouse",
                category = BuildingCategory.Civic,
                requiresWater = false,
                description = "Magistrates and charters curb corruption, raising tax collection efficiency and civic loyalty.",
                levels = new[]
                {
                    new BuildingLevelStats { level = 1, cost = 210, buildDays = 15, taxBonusPct = 0.10f, prosperityPerMonth = 0.2f, loyaltyBonus = 6f },
                    new BuildingLevelStats { level = 2, cost = 430, buildDays = 24, taxBonusPct = 0.20f, prosperityPerMonth = 0.5f, loyaltyBonus = 12f },
                    new BuildingLevelStats { level = 3, cost = 740, buildDays = 34, taxBonusPct = 0.30f, prosperityPerMonth = 0.8f, loyaltyBonus = 18f }
                }
            },
            new BuildingDefinition
            {
                buildingType = BuildingType.Temple,
                displayName = "Temple",
                category = BuildingCategory.Civic,
                requiresWater = false,
                description = "Sanctuary and almshouse that anchors popular devotion, quells unrest, and draws pilgrims.",
                levels = new[]
                {
                    new BuildingLevelStats { level = 1, cost = 200, buildDays = 14, prosperityPerMonth = 0.3f, loyaltyBonus = 10f },
                    new BuildingLevelStats { level = 2, cost = 400, buildDays = 24, prosperityPerMonth = 0.7f, loyaltyBonus = 18f },
                    new BuildingLevelStats { level = 3, cost = 700, buildDays = 36, prosperityPerMonth = 1.2f, loyaltyBonus = 28f }
                }
            },
            new BuildingDefinition
            {
                buildingType = BuildingType.PavedRoads,
                displayName = "Paved Roads",
                category = BuildingCategory.Civic,
                requiresWater = false,
                description = "Cobbled causeways and stone milestones speed marching warhosts and boost overland trade volume.",
                levels = new[]
                {
                    new BuildingLevelStats { level = 1, cost = 220, buildDays = 15, tradeBonusPct = 0.10f, prosperityPerMonth = 0.3f, travelSpeedBonus = 0.15f },
                    new BuildingLevelStats { level = 2, cost = 450, buildDays = 25, tradeBonusPct = 0.20f, prosperityPerMonth = 0.6f, travelSpeedBonus = 0.30f },
                    new BuildingLevelStats { level = 3, cost = 780, buildDays = 35, tradeBonusPct = 0.32f, prosperityPerMonth = 1.0f, travelSpeedBonus = 0.45f }
                }
            },
            new BuildingDefinition
            {
                buildingType = BuildingType.Forge,
                displayName = "Forge",
                category = BuildingCategory.Military,
                requiresWater = false,
                description = "Weaponsmiths and armorers (Lv 1-10). Infantry recruited in this fief receive scaling weapon damage and armor bonuses.",
                levels = BuildForgeLevels()
            },
            new BuildingDefinition
            {
                buildingType = BuildingType.Fletcher,
                displayName = "Fletcher",
                category = BuildingCategory.Military,
                requiresWater = false,
                description = "Master bowyers and fletchers (Lv 1-10). Ranged squads recruited in this fief receive scaling damage and range bonuses.",
                levels = BuildFletcherLevels()
            },
            new BuildingDefinition
            {
                buildingType = BuildingType.TradePost,
                displayName = "Trade Post",
                category = BuildingCategory.Economy,
                requiresWater = false,
                description = "Guild depot and counting house (Lv 1-10). Greatly expands local tax assessment, trade volume, and monthly prosperity.",
                levels = BuildTradePostLevels()
            },
            new BuildingDefinition
            {
                buildingType = BuildingType.Shipyard,
                displayName = "Shipyard",
                category = BuildingCategory.Economy,
                requiresWater = true,
                description = "Drydocks and naval yards (Lv 1-10, water access required). Boosts trade income and increases owner's fleet speed at sea.",
                levels = BuildShipyardLevels()
            },
            new BuildingDefinition
            {
                buildingType = BuildingType.Farms,
                displayName = "Farms",
                category = BuildingCategory.Economy,
                requiresWater = false,
                description = "Irrigated estates and granary fields (Lv 1-10). Expands purchasable supply stock for armies, prosperity, and modest tithes.",
                levels = BuildFarmsLevels()
            }
        };

        private static readonly InvestmentDefinition[] Investments =
        {
            new InvestmentDefinition
            {
                investmentType = InvestmentType.ProsperityGrant,
                displayName = "Prosperity Grant",
                cost = 250,
                cooldownDays = 30,
                prosperityDelta = 10f,
                developmentDelta = 0f,
                loyaltyDelta = 4f,
                garrisonDelta = 0,
                description = "Subsidize merchants and farmers (+10 Prosperity, +4 Loyalty). 30-day cooldown."
            },
            new InvestmentDefinition
            {
                investmentType = InvestmentType.LandDevelopment,
                displayName = "Land Development",
                cost = 350,
                cooldownDays = 45,
                prosperityDelta = 3f,
                developmentDelta = 8f,
                loyaltyDelta = 0f,
                garrisonDelta = 0,
                description = "Clear acreage, drain marshes, and expand burgage plots (+8 Development, +3 Prosperity). 45-day cooldown."
            },
            new InvestmentDefinition
            {
                investmentType = InvestmentType.CivicFestival,
                displayName = "Civic Festival",
                cost = 160,
                cooldownDays = 30,
                prosperityDelta = 2f,
                developmentDelta = 0f,
                loyaltyDelta = 15f,
                garrisonDelta = 0,
                description = "Host a grand feast and tourney to rally hearts (+15 Loyalty, +2 Prosperity). 30-day cooldown."
            },
            new InvestmentDefinition
            {
                investmentType = InvestmentType.GarrisonDrill,
                displayName = "Garrison Drill",
                cost = 200,
                cooldownDays = 25,
                prosperityDelta = 0f,
                developmentDelta = 0f,
                loyaltyDelta = 2f,
                garrisonDelta = 75,
                description = "Call up local watchmen and drill the walls (+75 Garrison, +2 Loyalty). 25-day cooldown."
            }
        };

        public static IReadOnlyList<BuildingDefinition> GetAllBuildings() => Buildings;

        public static IReadOnlyList<InvestmentDefinition> GetAllInvestments() => Investments;

        public static BuildingDefinition GetDefinition(BuildingType type)
        {
            for (int i = 0; i < Buildings.Length; i++)
            {
                if (Buildings[i].buildingType == type)
                    return Buildings[i];
            }
            return Buildings[0];
        }

        public static BuildingLevelStats GetLevelStats(BuildingType type, int level)
        {
            BuildingDefinition def = GetDefinition(type);
            return def != null ? def.GetLevel(level) : null;
        }

        public static InvestmentDefinition GetInvestment(InvestmentType type)
        {
            for (int i = 0; i < Investments.Length; i++)
            {
                if (Investments[i].investmentType == type)
                    return Investments[i];
            }
            return Investments[0];
        }

        public static int GetMaxBuildingSlots(FiefTier tier)
        {
            switch (tier)
            {
                case FiefTier.Village: return 3;
                case FiefTier.Town: return 5;
                case FiefTier.City: return 7;
                case FiefTier.Capital: return 9;
                default: return 3;
            }
        }

        public static int GetBaseMaxGarrison(FiefTier tier)
        {
            switch (tier)
            {
                case FiefTier.Village: return 120;
                case FiefTier.Town: return 240;
                case FiefTier.City: return 420;
                case FiefTier.Capital: return 650;
                default: return 120;
            }
        }

        public static float GetTaxRate(TaxPolicy policy)
        {
            switch (policy)
            {
                case TaxPolicy.Low: return 0.65f;
                case TaxPolicy.Normal: return 1.00f;
                case TaxPolicy.High: return 1.35f;
                case TaxPolicy.Extortionate: return 1.70f;
                default: return 1.00f;
            }
        }

        public static float GetTaxLoyaltyDelta(TaxPolicy policy)
        {
            switch (policy)
            {
                case TaxPolicy.Low: return 3.0f;
                case TaxPolicy.Normal: return 0.0f;
                case TaxPolicy.High: return -3.5f;
                case TaxPolicy.Extortionate: return -8.0f;
                default: return 0.0f;
            }
        }

        public static int GetRankSquadCap(NobleRank rank)
        {
            switch (rank)
            {
                case NobleRank.Baron: return 4;
                case NobleRank.Count: return 6;
                case NobleRank.Duke: return 8;
                case NobleRank.GrandDuke: return 9;
                case NobleRank.Sovereign: return 10;
                default: return 4;
            }
        }

        public static NobleRank GetRankForFiefCount(int fiefCount, bool isRuler)
        {
            if (isRuler) return NobleRank.Sovereign;
            if (fiefCount >= 10) return NobleRank.GrandDuke;
            if (fiefCount >= 6) return NobleRank.Duke;
            if (fiefCount >= 3) return NobleRank.Count;
            return NobleRank.Baron;
        }

        public static int GetMaxBuildingLevel(BuildingType type)
        {
            BuildingDefinition def = GetDefinition(type);
            return def != null ? def.MaxLevel : MaxBuildingLevel;
        }

        public static FiefBuildingBonuses ComputeFiefBuildingBonuses(FiefState fief)
        {
            FiefBuildingBonuses total = new FiefBuildingBonuses();
            if (fief == null || fief.buildings == null) return total;

            for (int i = 0; i < fief.buildings.Count; i++)
            {
                BuildingSlotState slot = fief.buildings[i];
                if (slot == null || slot.level <= 0) continue;

                BuildingLevelStats stats = GetLevelStats(slot.buildingType, slot.level);
                if (stats == null) continue;

                total.taxBonusFlat += stats.taxBonusFlat;
                total.taxBonusPct += stats.taxBonusPct;
                total.tradeBonusPct += stats.tradeBonusPct;
                total.prosperityPerMonth += stats.prosperityPerMonth;
                total.loyaltyBonus += stats.loyaltyBonus;
                total.maxGarrisonBonus += stats.maxGarrisonBonus;
                total.defenseBonus += stats.defenseBonus;
                total.travelSpeedBonus += stats.travelSpeedBonus;
                total.cavalrySpeedBonusPct += stats.cavalrySpeedBonusPct;
                total.courierSpeedBonusPct += stats.courierSpeedBonusPct;
                total.weaponDamageBonusPct += stats.weaponDamageBonusPct;
                total.armorBonusPct += stats.armorBonusPct;
                total.rangedDamageBonusPct += stats.rangedDamageBonusPct;
                total.rangedRangeBonusPct += stats.rangedRangeBonusPct;
                total.seaSpeedBonusPct += stats.seaSpeedBonusPct;
                total.supplyStockBonus += stats.supplyStockBonus;
                if (stats.unlocksHeavyArmor) total.unlocksHeavyArmor = true;
                if (stats.unlocksArchers) total.unlocksArchers = true;
                if (stats.unlocksCavalry) total.unlocksCavalry = true;
            }

            return total;
        }

        public static int ComputeFiefMaxGarrison(FiefState fief)
        {
            if (fief == null) return 100;
            FiefBuildingBonuses b = ComputeFiefBuildingBonuses(fief);
            int devBonus = (int)Math.Round(Math.Max(0f, fief.development) * 1.2f);
            return GetBaseMaxGarrison(fief.tier) + b.maxGarrisonBonus + devBonus;
        }

        public static bool CanStartConstruction(
            BuildingType type,
            CongiaFiefDef fiefDef,
            FiefState fiefState,
            float availableGold,
            out int targetSlotIndex,
            out int targetLevel,
            out int cost,
            out int buildDays,
            out string reason)
        {
            targetSlotIndex = -1;
            targetLevel = 1;
            cost = 0;
            buildDays = 0;
            reason = null;

            if (fiefState == null || fiefDef == null)
            {
                reason = "Invalid fief.";
                return false;
            }

            if (fiefState.hasActiveConstruction)
            {
                reason = "A building project is already underway in this fief.";
                return false;
            }

            if (fiefState.siege != null && fiefState.siege.active)
            {
                reason = "Cannot build while under siege.";
                return false;
            }

            BuildingDefinition def = GetDefinition(type);
            if (def.requiresWater && !fiefDef.HasWaterAccess)
            {
                reason = $"{def.displayName} requires a coastal or riverine fief.";
                return false;
            }

            // Check if already built (upgrade path)
            for (int i = 0; i < fiefState.buildings.Count; i++)
            {
                BuildingSlotState slot = fiefState.buildings[i];
                if (slot != null && slot.buildingType == type)
                {
                    int maxLv = def.MaxLevel;
                    if (slot.level >= maxLv)
                    {
                        reason = $"{def.displayName} is already at maximum level ({maxLv}).";
                        return false;
                    }
                    targetSlotIndex = i;
                    targetLevel = slot.level + 1;
                    break;
                }
            }

            if (targetSlotIndex < 0)
            {
                int cap = GetMaxBuildingSlots(fiefState.tier);
                if (fiefState.buildings.Count >= cap)
                {
                    reason = $"All {cap} building slots are filled for this {fiefState.tier}.";
                    return false;
                }
            }

            BuildingLevelStats nextStats = def.GetLevel(targetLevel);
            cost = nextStats.cost;
            buildDays = nextStats.buildDays;

            if (availableGold < cost)
            {
                reason = $"Requires {cost} uncia (have {(int)availableGold}).";
                return false;
            }

            return true;
        }

        public static string GetStrategicSynergySummary(StrategicGoodCategory category)
        {
            switch (category)
            {
                case StrategicGoodCategory.Food:
                    return "Food: +1.5 Prosperity/mo & +25% Garrison replenishment";
                case StrategicGoodCategory.Construction:
                    return "Construction: -20% Building cost & build duration";
                case StrategicGoodCategory.Metal:
                    return "Metal: -15% Heavy Armor & Polearm/Greataxe squad cost";
                case StrategicGoodCategory.Mounts:
                    return "Mounts: -20% Cavalry & Steed cost, +10% army march speed";
                case StrategicGoodCategory.Luxury:
                    return "Luxury: +25% Trade Charter profit & +1 Influence/mo";
                case StrategicGoodCategory.Naval:
                    return "Naval: +20% Harbor trade income & sea crossing speed";
                case StrategicGoodCategory.Supply:
                    return "Supply: -15% Army upkeep & siege attrition";
                default:
                    return "No active strategic resource synergy";
            }
        }

        public static string GetStrategicSynergySummary(IEnumerable<StrategicGoodCategory> categories)
        {
            if (categories == null) return "None";
            var unique = new List<StrategicGoodCategory>();
            foreach (StrategicGoodCategory cat in categories)
            {
                if (cat != StrategicGoodCategory.None && !unique.Contains(cat))
                    unique.Add(cat);
            }

            if (unique.Count == 0) return "None";

            var sb = new StringBuilder();
            for (int i = 0; i < unique.Count; i++)
            {
                if (i > 0) sb.Append(" | ");
                sb.Append(GetStrategicSynergySummary(unique[i]));
            }
            return sb.ToString();
        }

        public static string GetStrategicSynergySummary(CongiaWorldBlueprint world, IEnumerable<int> goodIds)
        {
            if (world == null || goodIds == null) return "None";
            var cats = new List<StrategicGoodCategory>();
            foreach (int gid in goodIds)
            {
                CongiaGoodDef g = world.GetGood(gid);
                if (g != null)
                {
                    StrategicGoodCategory cat = g.GetCategory();
                    if (cat != StrategicGoodCategory.None && !cats.Contains(cat))
                        cats.Add(cat);
                }
            }
            return GetStrategicSynergySummary(cats);
        }

        public static string GetStrategicSynergySummary(CongiaWorldBlueprint world, FiefState fief)
        {
            if (world == null || fief == null) return "None";
            CongiaFiefDef def = world.GetFief(fief.fiefId);
            if (def == null || def.localGoodIds == null || def.localGoodIds.Length == 0)
                return "None";
            return GetStrategicSynergySummary(world, def.localGoodIds);
        }

        // ----------------------------------------------------------------
        // 10-level curve generators (keeps catalog compact & consistent)
        // ----------------------------------------------------------------

        private static BuildingLevelStats[] BuildStablesLevels()
        {
            int[] costs = { 260, 520, 880, 1200, 1580, 2020, 2520, 3080, 3700, 4400 };
            int[] days = { 16, 26, 38, 44, 50, 56, 62, 68, 74, 80 };
            int[] garrison = { 40, 90, 150, 210, 270, 330, 390, 450, 510, 570 };
            float[] travel = { 0.05f, 0.10f, 0.15f, 0.18f, 0.21f, 0.24f, 0.27f, 0.30f, 0.33f, 0.36f };

            var levels = new BuildingLevelStats[ExtendedMaxBuildingLevel];
            for (int i = 0; i < ExtendedMaxBuildingLevel; i++)
            {
                int lv = i + 1;
                levels[i] = new BuildingLevelStats
                {
                    level = lv,
                    cost = costs[i],
                    buildDays = days[i],
                    maxGarrisonBonus = garrison[i],
                    travelSpeedBonus = travel[i],
                    cavalrySpeedBonusPct = 0.04f * lv,
                    courierSpeedBonusPct = 0.05f * lv,
                    unlocksCavalry = true
                };
            }
            return levels;
        }

        private static BuildingLevelStats[] BuildForgeLevels()
        {
            var levels = new BuildingLevelStats[ExtendedMaxBuildingLevel];
            for (int i = 0; i < ExtendedMaxBuildingLevel; i++)
            {
                int lv = i + 1;
                levels[i] = new BuildingLevelStats
                {
                    level = lv,
                    cost = 220 + i * 180 + i * i * 35,
                    buildDays = 14 + i * 6,
                    weaponDamageBonusPct = 0.04f * lv,
                    armorBonusPct = 0.04f * lv
                };
            }
            return levels;
        }

        private static BuildingLevelStats[] BuildFletcherLevels()
        {
            var levels = new BuildingLevelStats[ExtendedMaxBuildingLevel];
            for (int i = 0; i < ExtendedMaxBuildingLevel; i++)
            {
                int lv = i + 1;
                levels[i] = new BuildingLevelStats
                {
                    level = lv,
                    cost = 200 + i * 165 + i * i * 30,
                    buildDays = 13 + i * 6,
                    rangedDamageBonusPct = 0.04f * lv,
                    rangedRangeBonusPct = 0.03f * lv
                };
            }
            return levels;
        }

        private static BuildingLevelStats[] BuildTradePostLevels()
        {
            var levels = new BuildingLevelStats[ExtendedMaxBuildingLevel];
            for (int i = 0; i < ExtendedMaxBuildingLevel; i++)
            {
                int lv = i + 1;
                levels[i] = new BuildingLevelStats
                {
                    level = lv,
                    cost = 230 + i * 185 + i * i * 35,
                    buildDays = 14 + i * 6,
                    taxBonusFlat = 10f * lv,
                    taxBonusPct = 0.03f * lv,
                    tradeBonusPct = 0.08f * lv,
                    prosperityPerMonth = 0.25f * lv
                };
            }
            return levels;
        }

        private static BuildingLevelStats[] BuildShipyardLevels()
        {
            var levels = new BuildingLevelStats[ExtendedMaxBuildingLevel];
            for (int i = 0; i < ExtendedMaxBuildingLevel; i++)
            {
                int lv = i + 1;
                levels[i] = new BuildingLevelStats
                {
                    level = lv,
                    cost = 260 + i * 210 + i * i * 40,
                    buildDays = 16 + i * 7,
                    tradeBonusPct = 0.07f * lv,
                    seaSpeedBonusPct = 0.05f * lv,
                    prosperityPerMonth = 0.20f * lv
                };
            }
            return levels;
        }

        private static BuildingLevelStats[] BuildFarmsLevels()
        {
            var levels = new BuildingLevelStats[ExtendedMaxBuildingLevel];
            for (int i = 0; i < ExtendedMaxBuildingLevel; i++)
            {
                int lv = i + 1;
                levels[i] = new BuildingLevelStats
                {
                    level = lv,
                    cost = 160 + i * 140 + i * i * 25,
                    buildDays = 10 + i * 5,
                    supplyStockBonus = 25 * lv,
                    prosperityPerMonth = 0.20f * lv,
                    taxBonusFlat = 4f * lv
                };
            }
            return levels;
        }
    }
}
