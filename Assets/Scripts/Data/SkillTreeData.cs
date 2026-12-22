using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace WarGame
{
    public enum SkillBranch
    {
        Leadership,
        Tactics,
        Scouting,
        Diplomacy
    }

    public sealed class SkillDefinition
    {
        public SkillId id;
        public string title;
        public SkillBranch branch;
        public int maxLevel;
        public SkillId? prerequisite;
        public int prerequisiteLevel;
        public int[] levelCosts;
        public string tagline;
        public string[] levelDescriptions;
    }

    [Serializable]
    public class SkillTreeProfile
    {
        public int totalEarnedPoints = 3;
        public int battlesPlayed;
        public int victories;
        public int inspiringBannerLv;
        public int ironDisciplineLv;
        public int customPathLv;
        public int unitSplittingLv;
        public int eagleEyeLv;
        public int charismaLv;
    }

    public struct DetachmentStatResult
    {
        public float maxHP;
        public float currentHP;
        public float currentOrg;
        public float baseStrength;
        public float meleeStrength;
        public float width;
        public float depth;
        public float turnSpeedDeg;
    }

    /// <summary>
    /// Persistent War College commander skill progression store, JSON serializer (ECall-free for
    /// headless unit tests), prerequisite gatekeeper, and combat/order gameplay query helper.
    /// </summary>
    public class SkillTreeStore
    {
        public const int StartingPoints = 3;
        public const int PointsPerVictory = 2;
        public const int PointsPerDefeat = 1;
        public const int MaxTotalPoints = 57;

        // Indexed by level (0..10)
        private static readonly float[] VisionMultipliers =
            { 1.00f, 1.06f, 1.12f, 1.18f, 1.25f, 1.32f, 1.40f, 1.48f, 1.56f, 1.65f, 1.75f };
        private static readonly float[] CharismaAcceptanceBonuses =
            { 0f, 2f, 4f, 6f, 9f, 12f, 15f, 18f, 22f, 26f, 30f };
        private static readonly float[] TradeAgreementBonuses =
            { 0f, 0.03f, 0.06f, 0.09f, 0.13f, 0.17f, 0.21f, 0.25f, 0.30f, 0.35f, 0.40f };
        private static readonly float[] WarPersuasionBonuses =
            { 0f, 0.03f, 0.06f, 0.09f, 0.12f, 0.15f, 0.19f, 0.23f, 0.27f, 0.31f, 0.35f };
        private static readonly float[] RelationGainMultipliers =
            { 1.00f, 1.05f, 1.10f, 1.15f, 1.20f, 1.25f, 1.30f, 1.35f, 1.40f, 1.45f, 1.50f };

        private static readonly int[] TenLevelCosts = { 1, 1, 1, 2, 2, 2, 3, 3, 4, 5 };

        private static readonly SkillDefinition[] Catalog =
        {
            new SkillDefinition
            {
                id = SkillId.InspiringBanner,
                title = "Inspiring Banner",
                branch = SkillBranch.Leadership,
                maxLevel = 3,
                prerequisite = null,
                prerequisiteLevel = 0,
                levelCosts = new[] { 1, 1, 1 },
                tagline = "Expand your Commander's command aura and embolden nearby troops.",
                levelDescriptions = new[]
                {
                    "Lv 1 (1 SP): Aura radius 15.5u (from 12u), +5.0 Org/s recovery, +8% Strength in aura.",
                    "Lv 2 (1 SP): Aura radius 19.0u, +7.5 Org/s (+1.4/s in melee), +16% Strength in aura.",
                    "Lv 3 (1 SP): Aura radius 23.0u, +10.5 Org/s (+2.6/s in melee), +25% Strength in aura."
                }
            },
            new SkillDefinition
            {
                id = SkillId.IronDiscipline,
                title = "Iron Discipline",
                branch = SkillBranch.Leadership,
                maxLevel = 3,
                prerequisite = SkillId.InspiringBanner,
                prerequisiteLevel = 1,
                levelCosts = new[] { 1, 1, 1 },
                tagline = "Harden ranks against flanking shocks, cavalry charges, and commander peril.",
                levelDescriptions = new[]
                {
                    "Lv 1 (1 SP): -12% Org damage from all attacks; Commander loss shock reduced to 16.",
                    "Lv 2 (1 SP): -22% Org damage from all attacks; Commander loss shock reduced to 13.",
                    "Lv 3 (1 SP): -32% Org damage from all attacks; Commander loss shock reduced to 10."
                }
            },
            new SkillDefinition
            {
                id = SkillId.CustomPathDrawing,
                title = "Custom Path Drawing",
                branch = SkillBranch.Tactics,
                maxLevel = 1,
                prerequisite = null,
                prerequisiteLevel = 0,
                levelCosts = new[] { 1 },
                tagline = "Replace straight march orders with freehand multi-waypoint path sketching.",
                levelDescriptions = new[]
                {
                    "Lv 1 (1 SP): RMB-Drag sketches curved/flanking routes during battle; facing follows stroke end."
                }
            },
            new SkillDefinition
            {
                id = SkillId.UnitSplitting,
                title = "Unit Splitting",
                branch = SkillBranch.Tactics,
                maxLevel = 2,
                prerequisite = SkillId.CustomPathDrawing,
                prerequisiteLevel = 1,
                levelCosts = new[] { 1, 1 },
                tagline = "Divide healthy squads into nimble detachments to contest extra crossings and flanks.",
                levelDescriptions = new[]
                {
                    "Lv 1 (1 SP): Press [X] to split squads (>=40% HP) into two half-HP detachments (-10 Org; Courier in battle).",
                    "Lv 2 (1 SP): 0 Org split penalty, enables a 2nd split (quarters), and unlocks [M] Merge for sister units."
                }
            },
            new SkillDefinition
            {
                id = SkillId.EagleEye,
                title = "Eagle Eye",
                branch = SkillBranch.Scouting,
                maxLevel = 10,
                prerequisite = null,
                prerequisiteLevel = 0,
                levelCosts = TenLevelCosts,
                tagline = "Extend Commander and squad line-of-sight to pierce Fog of War and spot ambushes early.",
                levelDescriptions = new[]
                {
                    "Lv 1 (1 SP): +6% vision range for Commander and friendly squads (stacks with Hills).",
                    "Lv 2 (1 SP): +12% vision range for Commander and friendly squads.",
                    "Lv 3 (1 SP): +18% vision range for Commander and friendly squads.",
                    "Lv 4 (2 SP): +25% vision range for Commander and friendly squads.",
                    "Lv 5 (2 SP): +32% vision range for Commander and friendly squads.",
                    "Lv 6 (2 SP): +40% vision range for Commander and friendly squads.",
                    "Lv 7 (3 SP): +48% vision range for Commander and friendly squads.",
                    "Lv 8 (3 SP): +56% vision range for Commander and friendly squads.",
                    "Lv 9 (4 SP): +65% vision range for Commander and friendly squads.",
                    "Lv 10 (5 SP): +75% vision range for Commander and friendly squads."
                }
            },
            new SkillDefinition
            {
                id = SkillId.Charisma,
                title = "Charisma",
                branch = SkillBranch.Diplomacy,
                maxLevel = 10,
                prerequisite = null,
                prerequisiteLevel = 0,
                levelCosts = TenLevelCosts,
                tagline = "Persuade foreign realms to sign trade agreements, back war declarations, and deepen ties.",
                levelDescriptions = new[]
                {
                    "Lv 1 (1 SP): +2 diplomacy score, +3% trade agreement odds, +3% war persuasion, +5% relation gain.",
                    "Lv 2 (1 SP): +4 diplomacy score, +6% trade agreement odds, +6% war persuasion, +10% relation gain.",
                    "Lv 3 (1 SP): +6 diplomacy score, +9% trade agreement odds, +9% war persuasion, +15% relation gain.",
                    "Lv 4 (2 SP): +9 diplomacy score, +13% trade agreement odds, +12% war persuasion, +20% relation gain.",
                    "Lv 5 (2 SP): +12 diplomacy score, +17% trade agreement odds, +15% war persuasion, +25% relation gain.",
                    "Lv 6 (2 SP): +15 diplomacy score, +21% trade agreement odds, +19% war persuasion, +30% relation gain.",
                    "Lv 7 (3 SP): +18 diplomacy score, +25% trade agreement odds, +23% war persuasion, +35% relation gain.",
                    "Lv 8 (3 SP): +22 diplomacy score, +30% trade agreement odds, +27% war persuasion, +40% relation gain.",
                    "Lv 9 (4 SP): +26 diplomacy score, +35% trade agreement odds, +31% war persuasion, +45% relation gain.",
                    "Lv 10 (5 SP): +30 diplomacy score, +40% trade agreement odds, +35% war persuasion, +50% relation gain."
                }
            }
        };

        private readonly string _savePath;
        public SkillTreeProfile Profile { get; private set; }

        public SkillTreeStore(string customSavePath = null)
        {
            _savePath = string.IsNullOrEmpty(customSavePath)
                ? GetDefaultSavePath()
                : customSavePath;
            Load();
        }

        private static string GetDefaultSavePath()
        {
            return Path.Combine(Application.persistentDataPath, "skill_progress.json");
        }

        public static IReadOnlyList<SkillDefinition> GetCatalog() => Catalog;

        public static SkillDefinition GetDefinition(SkillId id)
        {
            for (int i = 0; i < Catalog.Length; i++)
            {
                if (Catalog[i].id == id) return Catalog[i];
            }
            return Catalog[0];
        }

        public int GetLevel(SkillId id)
        {
            switch (id)
            {
                case SkillId.InspiringBanner: return Profile.inspiringBannerLv;
                case SkillId.IronDiscipline: return Profile.ironDisciplineLv;
                case SkillId.CustomPathDrawing: return Profile.customPathLv;
                case SkillId.UnitSplitting: return Profile.unitSplittingLv;
                case SkillId.EagleEye: return Profile.eagleEyeLv;
                case SkillId.Charisma: return Profile.charismaLv;
                default: return 0;
            }
        }

        private void SetLevel(SkillId id, int lv)
        {
            switch (id)
            {
                case SkillId.InspiringBanner: Profile.inspiringBannerLv = lv; break;
                case SkillId.IronDiscipline: Profile.ironDisciplineLv = lv; break;
                case SkillId.CustomPathDrawing: Profile.customPathLv = lv; break;
                case SkillId.UnitSplitting: Profile.unitSplittingLv = lv; break;
                case SkillId.EagleEye: Profile.eagleEyeLv = lv; break;
                case SkillId.Charisma: Profile.charismaLv = lv; break;
            }
        }

        public static int GetLevelCost(SkillId id, int targetLevel)
        {
            SkillDefinition def = GetDefinition(id);
            if (targetLevel < 1 || targetLevel > def.maxLevel) return 0;
            if (def.levelCosts != null && targetLevel - 1 < def.levelCosts.Length)
                return Mathf.Max(1, def.levelCosts[targetLevel - 1]);
            return 1;
        }

        public static int GetCumulativeCost(SkillId id, int level)
        {
            int total = 0;
            int clamped = Mathf.Clamp(level, 0, GetDefinition(id).maxLevel);
            for (int lv = 1; lv <= clamped; lv++)
                total += GetLevelCost(id, lv);
            return total;
        }

        public int GetNextUpgradeCost(SkillId id)
        {
            SkillDefinition def = GetDefinition(id);
            int cur = GetLevel(id);
            return cur >= def.maxLevel ? 0 : GetLevelCost(id, cur + 1);
        }

        public int SpentPoints =>
            GetCumulativeCost(SkillId.InspiringBanner, Profile.inspiringBannerLv) +
            GetCumulativeCost(SkillId.IronDiscipline, Profile.ironDisciplineLv) +
            GetCumulativeCost(SkillId.CustomPathDrawing, Profile.customPathLv) +
            GetCumulativeCost(SkillId.UnitSplitting, Profile.unitSplittingLv) +
            GetCumulativeCost(SkillId.EagleEye, Profile.eagleEyeLv) +
            GetCumulativeCost(SkillId.Charisma, Profile.charismaLv);

        public int AvailablePoints => Mathf.Max(0, Profile.totalEarnedPoints - SpentPoints);

        public bool CanUpgrade(SkillId id, out string reason)
        {
            SkillDefinition def = GetDefinition(id);
            int cur = GetLevel(id);
            if (cur >= def.maxLevel)
            {
                reason = "Already at maximum rank.";
                return false;
            }

            if (def.prerequisite.HasValue)
            {
                int preLv = GetLevel(def.prerequisite.Value);
                if (preLv < def.prerequisiteLevel)
                {
                    SkillDefinition preDef = GetDefinition(def.prerequisite.Value);
                    reason = $"Requires {preDef.title} Lv {def.prerequisiteLevel}.";
                    return false;
                }
            }

            int cost = GetLevelCost(id, cur + 1);
            if (AvailablePoints < cost)
            {
                reason = $"Not enough Skill Points ({cost} SP required).";
                return false;
            }

            reason = null;
            return true;
        }

        public bool TryUpgrade(SkillId id)
        {
            if (!CanUpgrade(id, out _)) return false;
            SetLevel(id, GetLevel(id) + 1);
            Save();
            return true;
        }

        public void ResetAllSkills()
        {
            Profile.inspiringBannerLv = 0;
            Profile.ironDisciplineLv = 0;
            Profile.customPathLv = 0;
            Profile.unitSplittingLv = 0;
            Profile.eagleEyeLv = 0;
            Profile.charismaLv = 0;
            Save();
        }

        public int AwardBattleOutcome(bool victory)
        {
            int reward = victory ? PointsPerVictory : PointsPerDefeat;
            Profile.battlesPlayed++;
            if (victory) Profile.victories++;
            Profile.totalEarnedPoints += reward;
            Save();
            return reward;
        }

        // ----------------------------------------------------------------
        // Pure gameplay skill queries
        // ----------------------------------------------------------------

        public float GetAuraRadius(float baseRadius)
        {
            switch (Profile.inspiringBannerLv)
            {
                case 1: return Mathf.Max(baseRadius, 15.5f);
                case 2: return Mathf.Max(baseRadius, 19.0f);
                case 3: return Mathf.Max(baseRadius, 23.0f);
                default: return baseRadius;
            }
        }

        public float GetAuraOrgRegen(float baseOrgRegen, bool inMelee)
        {
            if (inMelee)
            {
                switch (Profile.inspiringBannerLv)
                {
                    case 2: return 1.4f;
                    case 3: return 2.6f;
                    default: return 0f;
                }
            }

            switch (Profile.inspiringBannerLv)
            {
                case 1: return Mathf.Max(baseOrgRegen, 5.0f);
                case 2: return Mathf.Max(baseOrgRegen, 7.5f);
                case 3: return Mathf.Max(baseOrgRegen, 10.5f);
                default: return baseOrgRegen;
            }
        }

        public float GetAuraStrengthMultiplier()
        {
            switch (Profile.inspiringBannerLv)
            {
                case 1: return 1.08f;
                case 2: return 1.16f;
                case 3: return 1.25f;
                default: return 1.0f;
            }
        }

        public float GetOrgDamageMultiplier()
        {
            switch (Profile.ironDisciplineLv)
            {
                case 1: return 0.88f;
                case 2: return 0.78f;
                case 3: return 0.68f;
                default: return 1.0f;
            }
        }

        public float GetCommanderLostShock()
        {
            switch (Profile.ironDisciplineLv)
            {
                case 1: return 16f;
                case 2: return 13f;
                case 3: return 10f;
                default: return 20f;
            }
        }

        public bool HasCustomPathDrawing => Profile.customPathLv >= 1;

        public int GetMaxSplitGeneration()
        {
            if (Profile.unitSplittingLv >= 2) return 2;
            if (Profile.unitSplittingLv >= 1) return 1;
            return 0;
        }

        public float GetSplitOrgPenalty() => Profile.unitSplittingLv >= 2 ? 0f : 10f;

        public bool CanMergeSquads => Profile.unitSplittingLv >= 2;

        public float GetVisionRangeMultiplier()
        {
            int lv = Mathf.Clamp(Profile.eagleEyeLv, 0, VisionMultipliers.Length - 1);
            return VisionMultipliers[lv];
        }

        public float GetEffectiveVisionBonusPct() => GetVisionRangeMultiplier() - 1f;

        public float GetCharismaAcceptanceBonus()
        {
            int lv = Mathf.Clamp(Profile.charismaLv, 0, CharismaAcceptanceBonuses.Length - 1);
            return CharismaAcceptanceBonuses[lv];
        }

        public float GetTradeAgreementBonusPct()
        {
            int lv = Mathf.Clamp(Profile.charismaLv, 0, TradeAgreementBonuses.Length - 1);
            return TradeAgreementBonuses[lv];
        }

        public float GetWarPersuasionBonusPct()
        {
            int lv = Mathf.Clamp(Profile.charismaLv, 0, WarPersuasionBonuses.Length - 1);
            return WarPersuasionBonuses[lv];
        }

        public float GetDiplomaticRelationMultiplier()
        {
            int lv = Mathf.Clamp(Profile.charismaLv, 0, RelationGainMultipliers.Length - 1);
            return RelationGainMultipliers[lv];
        }

        public static DetachmentStatResult ComputeDetachmentStats(
            float parentMaxHp, float parentCurHp, float parentCurOrg,
            float parentBaseStr, float parentMeleeStr,
            float parentWidth, float parentDepth, float parentTurnSpeed, float orgPenalty)
        {
            return new DetachmentStatResult
            {
                maxHP = Mathf.Max(10f, parentMaxHp * 0.5f),
                currentHP = Mathf.Max(5f, parentCurHp * 0.5f),
                currentOrg = Mathf.Max(15f, parentCurOrg - orgPenalty),
                baseStrength = parentBaseStr * 0.55f,
                meleeStrength = parentMeleeStr * 0.55f,
                width = Mathf.Max(1.6f, parentWidth * 0.68f),
                depth = Mathf.Max(1.2f, parentDepth * 0.85f),
                turnSpeedDeg = parentTurnSpeed * 1.15f
            };
        }

        // ----------------------------------------------------------------
        // Pure-C# JSON persistence (avoids UnityEngine.JsonUtility ECalls)
        // ----------------------------------------------------------------

        public void Load()
        {
            Profile = new SkillTreeProfile { totalEarnedPoints = StartingPoints };
            try
            {
                if (!File.Exists(_savePath))
                {
                    Save();
                    return;
                }

                string json = File.ReadAllText(_savePath);
                DeserializeInto(json, Profile);
                SanitizeProfile();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[SkillTreeStore] Failed to load profile ({ex.Message}), using defaults.");
                Profile = new SkillTreeProfile { totalEarnedPoints = StartingPoints };
            }
        }

        public void Save()
        {
            try
            {
                string dir = Path.GetDirectoryName(_savePath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    Directory.CreateDirectory(dir);
                File.WriteAllText(_savePath, SerializeProfile(Profile));
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[SkillTreeStore] Failed to save profile ({ex.Message}).");
            }
        }

        private void SanitizeProfile()
        {
            Profile.totalEarnedPoints = Mathf.Max(StartingPoints, Profile.totalEarnedPoints);
            Profile.inspiringBannerLv = Mathf.Clamp(Profile.inspiringBannerLv, 0, 3);
            Profile.ironDisciplineLv = Profile.inspiringBannerLv >= 1
                ? Mathf.Clamp(Profile.ironDisciplineLv, 0, 3) : 0;
            Profile.customPathLv = Mathf.Clamp(Profile.customPathLv, 0, 1);
            Profile.unitSplittingLv = Profile.customPathLv >= 1
                ? Mathf.Clamp(Profile.unitSplittingLv, 0, 2) : 0;
            Profile.eagleEyeLv = Mathf.Clamp(Profile.eagleEyeLv, 0, 10);
            Profile.charismaLv = Mathf.Clamp(Profile.charismaLv, 0, 10);

            if (SpentPoints > Profile.totalEarnedPoints)
            {
                Profile.inspiringBannerLv = 0;
                Profile.ironDisciplineLv = 0;
                Profile.customPathLv = 0;
                Profile.unitSplittingLv = 0;
                Profile.eagleEyeLv = 0;
                Profile.charismaLv = 0;
            }
        }

        public static string SerializeProfile(SkillTreeProfile p)
        {
            return "{\n" +
                   $"  \"totalEarnedPoints\": {p.totalEarnedPoints},\n" +
                   $"  \"battlesPlayed\": {p.battlesPlayed},\n" +
                   $"  \"victories\": {p.victories},\n" +
                   $"  \"inspiringBannerLv\": {p.inspiringBannerLv},\n" +
                   $"  \"ironDisciplineLv\": {p.ironDisciplineLv},\n" +
                   $"  \"customPathLv\": {p.customPathLv},\n" +
                   $"  \"unitSplittingLv\": {p.unitSplittingLv},\n" +
                   $"  \"eagleEyeLv\": {p.eagleEyeLv},\n" +
                   $"  \"charismaLv\": {p.charismaLv}\n" +
                   "}";
        }

        private static void DeserializeInto(string json, SkillTreeProfile p)
        {
            if (string.IsNullOrEmpty(json)) return;
            p.totalEarnedPoints = ParseIntField(json, "totalEarnedPoints", StartingPoints);
            p.battlesPlayed = ParseIntField(json, "battlesPlayed", 0);
            p.victories = ParseIntField(json, "victories", 0);
            p.inspiringBannerLv = ParseIntField(json, "inspiringBannerLv", 0);
            p.ironDisciplineLv = ParseIntField(json, "ironDisciplineLv", 0);
            p.customPathLv = ParseIntField(json, "customPathLv", 0);
            p.unitSplittingLv = ParseIntField(json, "unitSplittingLv", 0);
            p.eagleEyeLv = ParseIntField(json, "eagleEyeLv", 0);
            p.charismaLv = ParseIntField(json, "charismaLv", 0);
        }

        private static int ParseIntField(string json, string key, int fallback)
        {
            string token = "\"" + key + "\"";
            int keyIdx = json.IndexOf(token, StringComparison.Ordinal);
            if (keyIdx < 0) return fallback;
            int colonIdx = json.IndexOf(':', keyIdx + token.Length);
            if (colonIdx < 0) return fallback;

            int i = colonIdx + 1;
            while (i < json.Length && char.IsWhiteSpace(json[i])) i++;
            int start = i;
            if (i < json.Length && json[i] == '-') i++;
            while (i < json.Length && char.IsDigit(json[i])) i++;
            if (i == start) return fallback;
            return int.TryParse(json.Substring(start, i - start), out int val) ? val : fallback;
        }
    }
}
