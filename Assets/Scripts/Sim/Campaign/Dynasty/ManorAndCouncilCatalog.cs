using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    public struct BallThemeDef
    {
        public int minBanquetLevel;
        public string name;
        public float costGold;
        public float bonusImpressionPct; // Added on top of Banquet Hall level bonus
        public float bonusRenown;
    }

    public struct HouseCouncilBonuses
    {
        public int seatedCount;
        public int seatCapacity;
        public bool isManorActive;

        public float martialPts;
        public float stewardshipPts;
        public float diplomacyPts;
        public float intriguePts;
        public float valorPts;
        public float scholarshipPts;

        // Derived multipliers / additive bonuses
        public float plotProgressSpeedMult;
        public float plotInitialSecrecyBonus;
        public float spyDefenseLeakMult;
        public float plotExecuteChanceBonus;

        public float taxAndTradeIncomeMult;
        public float buildSpeedMult;
        public float buildCostMult;

        public float bondAndLobbyGainMult;
        public float marriageAcceptanceBonus;
        public float motionVoteWeightMult;

        public float warhostCombatPowerMult;
        public float garrisonRegenMult;

        public float battleRenownMult;
        public float commanderCombatBonus;
        public float stationedMoraleRecoveryBonus;

        public float scholarshipTrainingBonusPct;
        public float scholarshipWorkQualityBonus;

        public static HouseCouncilBonuses Identity => new HouseCouncilBonuses
        {
            plotProgressSpeedMult = 1f,
            spyDefenseLeakMult = 1f,
            taxAndTradeIncomeMult = 1f,
            buildSpeedMult = 1f,
            buildCostMult = 1f,
            bondAndLobbyGainMult = 1f,
            motionVoteWeightMult = 1f,
            warhostCombatPowerMult = 1f,
            garrisonRegenMult = 1f,
            battleRenownMult = 1f
        };

        public static HouseCouncilBonuses FromPointSums(
            int seatedCount,
            int seatCapacity,
            bool isManorActive,
            float martialPts,
            float stewardshipPts,
            float diplomacyPts,
            float intriguePts,
            float valorPts,
            float scholarshipPts)
        {
            if (!isManorActive)
            {
                HouseCouncilBonuses idle = Identity;
                idle.seatedCount = seatedCount;
                idle.seatCapacity = seatCapacity;
                idle.isManorActive = false;
                return idle;
            }

            return new HouseCouncilBonuses
            {
                seatedCount = seatedCount,
                seatCapacity = seatCapacity,
                isManorActive = true,
                martialPts = martialPts,
                stewardshipPts = stewardshipPts,
                diplomacyPts = diplomacyPts,
                intriguePts = intriguePts,
                valorPts = valorPts,
                scholarshipPts = scholarshipPts,

                // Intrigue
                plotProgressSpeedMult = 1f + intriguePts * 0.035f,
                plotInitialSecrecyBonus = intriguePts * 0.8f,
                spyDefenseLeakMult = 1f / (1f + intriguePts * 0.04f),
                plotExecuteChanceBonus = intriguePts * 0.015f,

                // Stewardship
                taxAndTradeIncomeMult = 1f + stewardshipPts * 0.02f,
                buildSpeedMult = 1f + stewardshipPts * 0.02f,
                buildCostMult = 1f / (1f + stewardshipPts * 0.015f),

                // Diplomacy
                bondAndLobbyGainMult = 1f + diplomacyPts * 0.02f,
                marriageAcceptanceBonus = diplomacyPts * 1.0f,
                motionVoteWeightMult = 1f + diplomacyPts * 0.015f,

                // Martial
                warhostCombatPowerMult = 1f + martialPts * 0.02f,
                garrisonRegenMult = 1f + martialPts * 0.02f,

                // Valor
                battleRenownMult = 1f + valorPts * 0.03f,
                commanderCombatBonus = valorPts * 0.012f,
                stationedMoraleRecoveryBonus = valorPts * 0.5f,

                // Scholarship
                scholarshipTrainingBonusPct = scholarshipPts * 0.03f,
                scholarshipWorkQualityBonus = scholarshipPts * 1.2f
            };
        }

        public bool HasAnyPoints =>
            martialPts > 0.01f || stewardshipPts > 0.01f || diplomacyPts > 0.01f ||
            intriguePts > 0.01f || valorPts > 0.01f || scholarshipPts > 0.01f;
    }

    public static class ManorAndCouncilCatalog
    {
        public const int MaxWingLevel = 10;
        public const float RelocateGoldCost = 250f;
        public const float RelocateInfluenceCost = 10f;
        public const float InviteNotablesGoldCost = 40f;
        public const int NotablePoolSize = 4;
        public const int MinCouncilAge = 16;

        // Upgrade costs & build days for target levels 1..10 (index = targetLevel - 1)
        private static readonly float[] BaseCosts =
        {
            180f, 280f, 400f, 550f, 730f, 950f, 1200f, 1500f, 1850f, 2250f
        };

        private static readonly int[] BaseDays =
        {
            14, 18, 22, 27, 32, 38, 44, 51, 58, 65
        };

        private static readonly BallThemeDef[] BallThemes =
        {
            new BallThemeDef
            {
                minBanquetLevel = 1,
                name = "Court Banquet",
                costGold = 120f,
                bonusImpressionPct = 0f,
                bonusRenown = 0f
            },
            new BallThemeDef
            {
                minBanquetLevel = 1,
                name = "Grand Court Ball",
                costGold = 150f,
                bonusImpressionPct = 0.05f,
                bonusRenown = 1f
            },
            new BallThemeDef
            {
                minBanquetLevel = 3,
                name = "Masquerade Soirée",
                costGold = 185f,
                bonusImpressionPct = 0.12f,
                bonusRenown = 2f
            },
            new BallThemeDef
            {
                minBanquetLevel = 6,
                name = "Court Ballet Performance",
                costGold = 230f,
                bonusImpressionPct = 0.22f,
                bonusRenown = 3.5f
            },
            new BallThemeDef
            {
                minBanquetLevel = 9,
                name = "Grand Royal Ballet & Gala",
                costGold = 290f,
                bonusImpressionPct = 0.35f,
                bonusRenown = 5.5f
            }
        };

        public static string GetWingName(ManorWingType wing)
        {
            switch (wing)
            {
                case ManorWingType.CouncilRoom: return "Council Room";
                case ManorWingType.Library: return "Library";
                case ManorWingType.BanquetHall: return "Banquet Hall";
                default: return wing.ToString();
            }
        }

        public static int GetMinWingLevel(ManorWingType wing)
        {
            return wing == ManorWingType.CouncilRoom ? 1 : 0;
        }

        public static string GetWingSummary(ManorWingType wing, int level)
        {
            switch (wing)
            {
                case ManorWingType.CouncilRoom:
                    return $"{Math.Max(1, level)} Council seat{(level == 1 ? "" : "s")} unlocked.";
                case ManorWingType.Library:
                    if (level <= 0) return "Not built. Unlocks training XP, youth education & work quality bonuses.";
                    return $"+{level * 8}% training XP, +{level * 0.015f:F3}/day youth edu, +{level * 3}% work quality.";
                case ManorWingType.BanquetHall:
                    if (level <= 0) return "Not built. Build Lv 1 to host Court Balls & unlock Ballets.";
                    return $"Max {GetBallMaxInvitedHouses(level)} houses, +{level * 8}% ball impressions, +{level * 1.5f:F1} marriage acc., +{level * 3}% charm.";
                default:
                    return string.Empty;
            }
        }

        public static float GetUpgradeGoldCost(ManorWingType wing, int targetLevel)
        {
            if (targetLevel < 1 || targetLevel > MaxWingLevel) return 0f;
            float baseCost = BaseCosts[targetLevel - 1];
            float wingMult = wing == ManorWingType.CouncilRoom ? 1.05f : (wing == ManorWingType.BanquetHall ? 1.10f : 1.0f);
            return (float)Math.Round(baseCost * wingMult);
        }

        public static int GetUpgradeBuildDays(ManorWingType wing, int targetLevel)
        {
            if (targetLevel < 1 || targetLevel > MaxWingLevel) return 0;
            int baseDays = BaseDays[targetLevel - 1];
            return wing == ManorWingType.BanquetHall ? baseDays + 2 : baseDays;
        }

        public static int GetCouncilSeatCapacity(int councilRoomLevel)
        {
            return Math.Max(1, Math.Min(MaxWingLevel, councilRoomLevel));
        }

        public static float GetLibraryTrainingBonusPct(int libraryLevel)
        {
            return Math.Max(0, Math.Min(MaxWingLevel, libraryLevel)) * 0.08f;
        }

        public static float GetLibraryDailyYouthEducation(int libraryLevel)
        {
            return Math.Max(0, Math.Min(MaxWingLevel, libraryLevel)) * 0.015f;
        }

        public static float GetLibraryWorkQualityBonus(int libraryLevel)
        {
            return Math.Max(0, Math.Min(MaxWingLevel, libraryLevel)) * 3f;
        }

        public static int GetBallMaxInvitedHouses(int banquetHallLevel)
        {
            if (banquetHallLevel <= 0) return 0;
            return 4 + Math.Min(MaxWingLevel, banquetHallLevel) / 2;
        }

        public static float GetBallImpressionMult(int banquetHallLevel)
        {
            return 1f + Math.Max(0, Math.Min(MaxWingLevel, banquetHallLevel)) * 0.08f;
        }

        public static float GetBanquetMarriageAcceptanceBonus(int banquetHallLevel)
        {
            return Math.Max(0, Math.Min(MaxWingLevel, banquetHallLevel)) * 1.5f;
        }

        public static float GetBanquetCourtshipCharmMult(int banquetHallLevel)
        {
            return 1f + Math.Max(0, Math.Min(MaxWingLevel, banquetHallLevel)) * 0.03f;
        }

        public static float ComputeScholarshipPoints(DynastyCharacter c)
        {
            if (c == null) return 0f;
            return Math.Max(0f, (c.education - 30f) / 7f) + (int)c.degree * 0.75f;
        }

        public static float ComputeStatBonusPoints(int statValue)
        {
            return Math.Max(0, statValue - 3);
        }

        public static List<BallThemeDef> GetUnlockedBallThemes(int banquetHallLevel)
        {
            var result = new List<BallThemeDef>(BallThemes.Length);
            if (banquetHallLevel <= 0) return result;
            for (int i = 0; i < BallThemes.Length; i++)
            {
                if (banquetHallLevel >= BallThemes[i].minBanquetLevel)
                    result.Add(BallThemes[i]);
            }
            return result;
        }

        public static BallThemeDef ResolveBallTheme(int banquetHallLevel, string requestedTheme)
        {
            List<BallThemeDef> unlocked = GetUnlockedBallThemes(banquetHallLevel);
            if (unlocked.Count == 0)
            {
                return BallThemes[0];
            }

            if (!string.IsNullOrEmpty(requestedTheme))
            {
                for (int i = 0; i < unlocked.Count; i++)
                {
                    if (string.Equals(unlocked[i].name, requestedTheme, StringComparison.OrdinalIgnoreCase))
                        return unlocked[i];
                }
            }
            return unlocked[unlocked.Count - 1];
        }
    }
}
