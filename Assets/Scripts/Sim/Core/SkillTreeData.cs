using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace WarGame
{
    public enum SkillBranch
    {
        Leadership,
        Tactics
    }

    public sealed class SkillDefinition
    {
        public SkillId id;
        public string title;
        public SkillBranch branch;
        public int maxLevel;
        public SkillId? prerequisite;
        public int prerequisiteLevel;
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
        public const int MaxTotalPoints = 9;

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
                tagline = "Expand your Commander's command aura and embolden nearby troops.",
                levelDescriptions = new[]
                {
                    "Lv 1: Aura radius 15.5u (from 12u), +5.0 Org/s recovery, +8% Strength in aura.",
                    "Lv 2: Aura radius 19.0u, +7.5 Org/s (+1.4/s in melee), +16% Strength in aura.",
                    "Lv 3: Aura radius 23.0u, +10.5 Org/s (+2.6/s in melee), +25% Strength in aura."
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
                tagline = "Harden ranks against flanking shocks, cavalry charges, and commander peril.",
                levelDescriptions = new[]
                {
                    "Lv 1: -12% Org damage from all attacks; Commander loss shock reduced to 16.",
                    "Lv 2: -22% Org damage from all attacks; Commander loss shock reduced to 13.",
                    "Lv 3: -32% Org damage from all attacks; Commander loss shock reduced to 10."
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
                tagline = "Replace straight march orders with freehand multi-waypoint path sketching.",
                levelDescriptions = new[]
                {
                    "Lv 1: RMB-Drag sketches curved/flanking routes during battle; facing follows stroke end."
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
                tagline = "Divide healthy squads into nimble detachments to contest extra crossings and flanks.",
                levelDescriptions = new[]
                {
                    "Lv 1: Press [X] to split squads (>=40% HP) into two half-HP detachments (-10 Org; Courier in battle).",
                    "Lv 2: 0 Org split penalty, enables a 2nd split (quarters), and unlocks [M] Merge for sister units."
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
            }
        }

        public int SpentPoints =>
            Profile.inspiringBannerLv +
            Profile.ironDisciplineLv +
            Profile.customPathLv +
            Profile.unitSplittingLv;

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

            if (AvailablePoints < 1)
            {
                reason = "Not enough Skill Points (1 SP required).";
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

            if (SpentPoints > Profile.totalEarnedPoints)
            {
                Profile.inspiringBannerLv = 0;
                Profile.ironDisciplineLv = 0;
                Profile.customPathLv = 0;
                Profile.unitSplittingLv = 0;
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
                   $"  \"unitSplittingLv\": {p.unitSplittingLv}\n" +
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
