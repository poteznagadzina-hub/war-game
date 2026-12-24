using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    /// <summary>
    /// Pure-positive troop specialty bonuses granted by a Congia nation to squads recruited
    /// within its realm. Bonuses stack additively with town building bonuses and are stamped
    /// permanently onto each recruited squad.
    /// </summary>
    [Serializable]
    public class NationSpecialtyDef
    {
        public int kingdomId;
        public string nationName;
        public string title;
        public string shortTag;

        // Infantry bonuses
        public float infWeaponDamagePct;
        public float infArmorPct;
        public float infMaxHpPct;
        public float infMaxOrgPct;

        // Archers bonuses
        public float archRangedDamagePct;
        public float archFireRatePct;
        public float archRangedRangePct;

        // Cavalry bonuses
        public float cavChargeBonusPct;
        public float cavArmorPct;
        public float cavMaxHpPct;
        public float cavSpeedPct;
        public float cavCourierSpeedPct;

        public bool HasAnyForUnit(UnitType unitType)
        {
            switch (unitType)
            {
                case UnitType.Infantry:
                    return infWeaponDamagePct > 0.0001f || infArmorPct > 0.0001f ||
                           infMaxHpPct > 0.0001f || infMaxOrgPct > 0.0001f;
                case UnitType.Archers:
                    return archRangedDamagePct > 0.0001f || archFireRatePct > 0.0001f ||
                           archRangedRangePct > 0.0001f;
                case UnitType.Cavalry:
                    return cavChargeBonusPct > 0.0001f || cavArmorPct > 0.0001f ||
                           cavMaxHpPct > 0.0001f || cavSpeedPct > 0.0001f || cavCourierSpeedPct > 0.0001f;
                default:
                    return false;
            }
        }
    }

    /// <summary>
    /// Pure-C# catalog of Congia nation troop specialties (#1-#6) and permanent squad-stamping helpers.
    /// Safe for both Unity runtime and headless .NET simulation tests.
    /// </summary>
    public static class NationSpecialtyDatabase
    {
        private static readonly NationSpecialtyDef[] Catalog =
        {
            new NationSpecialtyDef
            {
                kingdomId = 1,
                nationName = "Balboland",
                title = "Imperial Legions",
                shortTag = "Legions",
                infMaxHpPct = 0.12f,
                infMaxOrgPct = 0.15f,
                infArmorPct = 0.10f
            },
            new NationSpecialtyDef
            {
                kingdomId = 2,
                nationName = "Ottermarch",
                title = "Crossbow Guilds",
                shortTag = "Arbalests",
                archRangedDamagePct = 0.16f,
                archFireRatePct = 0.14f,
                archRangedRangePct = 0.08f
            },
            new NationSpecialtyDef
            {
                kingdomId = 3,
                nationName = "Pikeland",
                title = "Stalwart Yeomen & Pike",
                shortTag = "Yeomen",
                infWeaponDamagePct = 0.14f,
                infMaxHpPct = 0.10f,
                archRangedRangePct = 0.12f
            },
            new NationSpecialtyDef
            {
                kingdomId = 4,
                nationName = "Hazelshore",
                title = "Chivalric Shock Knights",
                shortTag = "Knights",
                cavChargeBonusPct = 0.20f,
                cavArmorPct = 0.12f,
                cavMaxHpPct = 0.08f
            },
            new NationSpecialtyDef
            {
                kingdomId = 5,
                nationName = "Ippolitana",
                title = "Steppe Riders & Outriders",
                shortTag = "Outriders",
                cavSpeedPct = 0.22f,
                cavCourierSpeedPct = 0.22f,
                cavChargeBonusPct = 0.12f
            },
            new NationSpecialtyDef
            {
                kingdomId = 6,
                nationName = "Ledsia",
                title = "Iron Vanguard",
                shortTag = "Vanguard",
                infWeaponDamagePct = 0.16f,
                infArmorPct = 0.14f,
                infMaxOrgPct = 0.10f
            }
        };

        public static IReadOnlyList<NationSpecialtyDef> GetAllSpecialties() => Catalog;

        public static NationSpecialtyDef GetSpecialty(int kingdomId)
        {
            for (int i = 0; i < Catalog.Length; i++)
            {
                if (Catalog[i].kingdomId == kingdomId)
                    return Catalog[i];
            }
            return null;
        }

        public static SquadOriginBonuses GetSpecialtyForUnit(int kingdomId, UnitType unitType)
        {
            var result = new SquadOriginBonuses { originKingdomId = -1 };
            NationSpecialtyDef def = GetSpecialty(kingdomId);
            if (def == null)
                return result;

            result.originKingdomId = def.kingdomId;
            switch (unitType)
            {
                case UnitType.Infantry:
                    result.weaponDamageBonusPct = def.infWeaponDamagePct;
                    result.armorBonusPct = def.infArmorPct;
                    result.maxHpBonusPct = def.infMaxHpPct;
                    result.orgBonusPct = def.infMaxOrgPct;
                    break;
                case UnitType.Archers:
                    result.rangedDamageBonusPct = def.archRangedDamagePct;
                    result.fireRateBonusPct = def.archFireRatePct;
                    result.rangedRangeBonusPct = def.archRangedRangePct;
                    break;
                case UnitType.Cavalry:
                    result.chargeBonusPct = def.cavChargeBonusPct;
                    result.armorBonusPct = def.cavArmorPct;
                    result.maxHpBonusPct = def.cavMaxHpPct;
                    result.cavalrySpeedBonusPct = def.cavSpeedPct;
                    result.courierSpeedBonusPct = def.cavCourierSpeedPct;
                    break;
            }
            return result;
        }

        /// <summary>
        /// Additively stamps a kingdom's troop specialty onto a CampaignSquadEntry.
        /// Existing town building bonuses on the entry are preserved and stacked additively.
        /// </summary>
        public static void ApplySpecialtyToSquadEntry(CampaignSquadEntry entry, int kingdomId)
        {
            if (entry == null || entry.loadout == null)
                return;

            entry.originKingdomId = kingdomId > 0 ? kingdomId : -1;
            NationSpecialtyDef def = GetSpecialty(kingdomId);
            if (def == null)
                return;

            SquadOriginBonuses spec = GetSpecialtyForUnit(kingdomId, entry.loadout.unitType);
            entry.weaponDamageBonusPct += spec.weaponDamageBonusPct;
            entry.armorBonusPct += spec.armorBonusPct;
            entry.rangedDamageBonusPct += spec.rangedDamageBonusPct;
            entry.rangedRangeBonusPct += spec.rangedRangeBonusPct;
            entry.cavalrySpeedBonusPct += spec.cavalrySpeedBonusPct;
            entry.courierSpeedBonusPct += spec.courierSpeedBonusPct;
            entry.maxHpBonusPct += spec.maxHpBonusPct;
            entry.orgBonusPct += spec.orgBonusPct;
            entry.chargeBonusPct += spec.chargeBonusPct;
            entry.fireRateBonusPct += spec.fireRateBonusPct;
        }

        public static string FormatSpecialtySummary(int kingdomId)
        {
            NationSpecialtyDef def = GetSpecialty(kingdomId);
            if (def == null)
                return "No distinct national military doctrine.";

            var sections = new List<string>(3);
            string inf = FormatInfantryLine(def);
            if (!string.IsNullOrEmpty(inf)) sections.Add("Infantry: " + inf);
            string arch = FormatArchersLine(def);
            if (!string.IsNullOrEmpty(arch)) sections.Add("Archers: " + arch);
            string cav = FormatCavalryLine(def);
            if (!string.IsNullOrEmpty(cav)) sections.Add("Cavalry: " + cav);

            return string.Join("  |  ", sections);
        }

        public static string FormatUnitBonusSummary(int kingdomId, UnitType unitType)
        {
            NationSpecialtyDef def = GetSpecialty(kingdomId);
            if (def == null) return string.Empty;

            switch (unitType)
            {
                case UnitType.Infantry: return FormatInfantryLine(def);
                case UnitType.Archers: return FormatArchersLine(def);
                case UnitType.Cavalry: return FormatCavalryLine(def);
                default: return string.Empty;
            }
        }

        public static string FormatOriginBadge(int kingdomId)
        {
            NationSpecialtyDef def = GetSpecialty(kingdomId);
            if (def == null) return string.Empty;
            return $"{def.nationName} · {def.shortTag}";
        }

        public static string FormatBonusBreakdown(SquadOriginBonuses b)
        {
            var parts = new List<string>(6);
            if (b.maxHpBonusPct > 0.0001f) parts.Add($"+{Pct(b.maxHpBonusPct)}% HP");
            if (b.orgBonusPct > 0.0001f) parts.Add($"+{Pct(b.orgBonusPct)}% Org");
            if (b.weaponDamageBonusPct > 0.0001f) parts.Add($"+{Pct(b.weaponDamageBonusPct)}% Dmg");
            if (b.armorBonusPct > 0.0001f) parts.Add($"+{Pct(b.armorBonusPct)}% Arm");
            if (b.rangedDamageBonusPct > 0.0001f) parts.Add($"+{Pct(b.rangedDamageBonusPct)}% RDmg");
            if (b.fireRateBonusPct > 0.0001f) parts.Add($"+{Pct(b.fireRateBonusPct)}% RoF");
            if (b.rangedRangeBonusPct > 0.0001f) parts.Add($"+{Pct(b.rangedRangeBonusPct)}% Rng");
            if (b.chargeBonusPct > 0.0001f) parts.Add($"+{Pct(b.chargeBonusPct)}% Chg");
            if (b.cavalrySpeedBonusPct > 0.0001f) parts.Add($"+{Pct(b.cavalrySpeedBonusPct)}% Spd");
            if (b.courierSpeedBonusPct > 0.0001f) parts.Add($"+{Pct(b.courierSpeedBonusPct)}% Courier");
            return string.Join(", ", parts);
        }

        public static string FormatBonusBreakdown(CampaignSquadEntry entry)
        {
            if (entry == null) return string.Empty;
            return FormatBonusBreakdown(new SquadOriginBonuses
            {
                originKingdomId = entry.originKingdomId,
                weaponDamageBonusPct = entry.weaponDamageBonusPct,
                armorBonusPct = entry.armorBonusPct,
                rangedDamageBonusPct = entry.rangedDamageBonusPct,
                rangedRangeBonusPct = entry.rangedRangeBonusPct,
                cavalrySpeedBonusPct = entry.cavalrySpeedBonusPct,
                courierSpeedBonusPct = entry.courierSpeedBonusPct,
                maxHpBonusPct = entry.maxHpBonusPct,
                orgBonusPct = entry.orgBonusPct,
                chargeBonusPct = entry.chargeBonusPct,
                fireRateBonusPct = entry.fireRateBonusPct
            });
        }

        private static string FormatInfantryLine(NationSpecialtyDef def)
        {
            var parts = new List<string>(4);
            if (def.infWeaponDamagePct > 0.0001f) parts.Add($"+{Pct(def.infWeaponDamagePct)}% Dmg");
            if (def.infMaxHpPct > 0.0001f) parts.Add($"+{Pct(def.infMaxHpPct)}% HP");
            if (def.infMaxOrgPct > 0.0001f) parts.Add($"+{Pct(def.infMaxOrgPct)}% Org");
            if (def.infArmorPct > 0.0001f) parts.Add($"+{Pct(def.infArmorPct)}% Arm");
            return string.Join(", ", parts);
        }

        private static string FormatArchersLine(NationSpecialtyDef def)
        {
            var parts = new List<string>(3);
            if (def.archRangedDamagePct > 0.0001f) parts.Add($"+{Pct(def.archRangedDamagePct)}% Dmg");
            if (def.archFireRatePct > 0.0001f) parts.Add($"+{Pct(def.archFireRatePct)}% RoF");
            if (def.archRangedRangePct > 0.0001f) parts.Add($"+{Pct(def.archRangedRangePct)}% Rng");
            return string.Join(", ", parts);
        }

        private static string FormatCavalryLine(NationSpecialtyDef def)
        {
            var parts = new List<string>(5);
            if (def.cavChargeBonusPct > 0.0001f) parts.Add($"+{Pct(def.cavChargeBonusPct)}% Chg");
            if (def.cavArmorPct > 0.0001f) parts.Add($"+{Pct(def.cavArmorPct)}% Arm");
            if (def.cavMaxHpPct > 0.0001f) parts.Add($"+{Pct(def.cavMaxHpPct)}% HP");
            if (def.cavSpeedPct > 0.0001f) parts.Add($"+{Pct(def.cavSpeedPct)}% Spd");
            if (def.cavCourierSpeedPct > 0.0001f) parts.Add($"+{Pct(def.cavCourierSpeedPct)}% Courier");
            return string.Join(", ", parts);
        }

        private static int Pct(float value) => (int)Math.Round(value * 100f);
    }
}
