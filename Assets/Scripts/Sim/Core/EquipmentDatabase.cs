using System;
using System.Collections.Generic;
using UnityEngine;

namespace WarGame
{
    [Serializable]
    public class SquadLoadout
    {
        public string squadName;
        public UnitType unitType;
        public WeaponType weapon;
        public ArmorType armor;
        public SecondaryType secondary;

        public SquadLoadout Clone()
        {
            return new SquadLoadout
            {
                squadName = squadName,
                unitType = unitType,
                weapon = weapon,
                armor = armor,
                secondary = secondary
            };
        }
    }

    [Serializable]
    public class ArmyPreset
    {
        public string id;
        public string presetName;
        public bool isBuiltIn;
        public SquadLoadout commander;
        public List<SquadLoadout> squads = new List<SquadLoadout>();

        public ArmyPreset Clone(bool asCustom)
        {
            var copy = new ArmyPreset
            {
                id = asCustom ? Guid.NewGuid().ToString("N") : id,
                presetName = asCustom ? presetName + " (Copy)" : presetName,
                isBuiltIn = !asCustom && isBuiltIn,
                commander = commander != null ? commander.Clone() : EquipmentDatabase.CreateDefaultLoadout(UnitType.Commander, "Lord's Guard"),
                squads = new List<SquadLoadout>()
            };

            if (squads != null)
            {
                for (int i = 0; i < squads.Count; i++)
                {
                    if (squads[i] != null) copy.squads.Add(squads[i].Clone());
                }
            }
            return copy;
        }
    }

    public struct ComputedSquadStats
    {
        public int goldCost;
        public float maxHP;
        public float baseStrength;
        public float meleeStrength;
        public float maxOrg;
        public float moveSpeed;
        public float turnSpeedDeg;
        public float visionRange;
        public float attackRange;
        public float fireCooldown;
        public float chargeBonus;
        public float width;
        public float depth;
        public float commanderAuraRadius;
        public float commanderAuraOrgPerSec;

        public float armor;
        public float armorPiercing;
        public float shieldBlockMelee;
        public float shieldBlockRanged;
        public float antiCavalryBonus;
        public bool isMounted;
        public float forestSpeedMult;
        public float forestCombatMult;
        public string gearSummary;
    }

    /// <summary>
    /// Defines all 3-slot equipment options (Weapon, Armor, Shield/Mount), compatibility rules,
    /// Gold costs, stat computation, and Armor/AP/Shield combat damage mitigation.
    /// </summary>
    public static class EquipmentDatabase
    {
        public const int DefaultGoldBudget = 1200;
        public const int MaxCombatSquads = 10;

        public static SquadLoadout CreateDefaultLoadout(UnitType type, string name)
        {
            switch (type)
            {
                case UnitType.Commander:
                    return new SquadLoadout
                    {
                        squadName = string.IsNullOrEmpty(name) ? "Lord's Guard" : name,
                        unitType = UnitType.Commander,
                        weapon = WeaponType.ArmingSword,
                        armor = ArmorType.Medium,
                        secondary = SecondaryType.Warhorse
                    };
                case UnitType.Archers:
                    return new SquadLoadout
                    {
                        squadName = string.IsNullOrEmpty(name) ? "Longbowmen" : name,
                        unitType = UnitType.Archers,
                        weapon = WeaponType.Longbow,
                        armor = ArmorType.Light,
                        secondary = SecondaryType.None
                    };
                case UnitType.Cavalry:
                    return new SquadLoadout
                    {
                        squadName = string.IsNullOrEmpty(name) ? "Lancers" : name,
                        unitType = UnitType.Cavalry,
                        weapon = WeaponType.Lance,
                        armor = ArmorType.Medium,
                        secondary = SecondaryType.Warhorse
                    };
                default:
                    return new SquadLoadout
                    {
                        squadName = string.IsNullOrEmpty(name) ? "Men-at-Arms" : name,
                        unitType = UnitType.Infantry,
                        weapon = WeaponType.ArmingSword,
                        armor = ArmorType.Medium,
                        secondary = SecondaryType.HeaterShield
                    };
            }
        }

        public static WeaponType[] GetWeaponsFor(UnitType type)
        {
            switch (type)
            {
                case UnitType.Infantry:
                    return new[] { WeaponType.ArmingSword, WeaponType.Polearm, WeaponType.Greataxe };
                case UnitType.Archers:
                    return new[] { WeaponType.Longbow, WeaponType.Crossbow, WeaponType.Shortbow };
                case UnitType.Cavalry:
                    return new[] { WeaponType.Lance, WeaponType.CavalrySaber, WeaponType.HorseBow };
                case UnitType.Commander:
                    return new[] { WeaponType.ArmingSword, WeaponType.Lance, WeaponType.Greataxe };
                default:
                    return new[] { WeaponType.ArmingSword };
            }
        }

        public static ArmorType[] GetArmorsFor(UnitType type)
        {
            return new[] { ArmorType.Light, ArmorType.Medium, ArmorType.Heavy };
        }

        public static SecondaryType[] GetSecondariesFor(UnitType type)
        {
            switch (type)
            {
                case UnitType.Infantry:
                    return new[] { SecondaryType.None, SecondaryType.HeaterShield, SecondaryType.TowerShield };
                case UnitType.Archers:
                    return new[] { SecondaryType.None, SecondaryType.Buckler, SecondaryType.Pavise };
                case UnitType.Cavalry:
                    return new[] { SecondaryType.LightSteed, SecondaryType.Warhorse, SecondaryType.BardedDestrier };
                case UnitType.Commander:
                    return new[] { SecondaryType.FootGuard, SecondaryType.LightSteed, SecondaryType.Warhorse, SecondaryType.BardedDestrier };
                default:
                    return new[] { SecondaryType.None };
            }
        }

        public static bool IsSecondaryCompatible(UnitType type, WeaponType weapon, SecondaryType secondary)
        {
            switch (type)
            {
                case UnitType.Infantry:
                    if (weapon == WeaponType.Greataxe) return secondary == SecondaryType.None;
                    if (weapon == WeaponType.Polearm) return secondary == SecondaryType.None || secondary == SecondaryType.HeaterShield;
                    return secondary == SecondaryType.None || secondary == SecondaryType.HeaterShield || secondary == SecondaryType.TowerShield;

                case UnitType.Archers:
                    if (weapon == WeaponType.Longbow) return secondary == SecondaryType.None;
                    if (weapon == WeaponType.Shortbow) return secondary == SecondaryType.None || secondary == SecondaryType.Buckler;
                    return secondary == SecondaryType.None || secondary == SecondaryType.Buckler || secondary == SecondaryType.Pavise;

                case UnitType.Cavalry:
                    if (weapon == WeaponType.HorseBow) return secondary == SecondaryType.LightSteed || secondary == SecondaryType.Warhorse;
                    return secondary == SecondaryType.LightSteed || secondary == SecondaryType.Warhorse || secondary == SecondaryType.BardedDestrier;

                case UnitType.Commander:
                    if (weapon == WeaponType.Lance)
                        return secondary == SecondaryType.LightSteed || secondary == SecondaryType.Warhorse || secondary == SecondaryType.BardedDestrier;
                    return secondary == SecondaryType.FootGuard || secondary == SecondaryType.LightSteed ||
                           secondary == SecondaryType.Warhorse || secondary == SecondaryType.BardedDestrier;

                default:
                    return secondary == SecondaryType.None;
            }
        }

        public static void SanitizeLoadout(SquadLoadout loadout)
        {
            if (loadout == null) return;

            WeaponType[] validWeapons = GetWeaponsFor(loadout.unitType);
            bool weaponOk = false;
            for (int i = 0; i < validWeapons.Length; i++)
            {
                if (validWeapons[i] == loadout.weapon) { weaponOk = true; break; }
            }
            if (!weaponOk) loadout.weapon = validWeapons[0];

            if (!IsSecondaryCompatible(loadout.unitType, loadout.weapon, loadout.secondary))
            {
                SecondaryType[] candidates = GetSecondariesFor(loadout.unitType);
                loadout.secondary = candidates[0];
                for (int i = 0; i < candidates.Length; i++)
                {
                    if (IsSecondaryCompatible(loadout.unitType, loadout.weapon, candidates[i]))
                    {
                        loadout.secondary = candidates[i];
                        break;
                    }
                }
            }
        }

        public static ComputedSquadStats ComputeStats(SquadLoadout raw)
        {
            SquadLoadout loadout = raw != null ? raw.Clone() : CreateDefaultLoadout(UnitType.Infantry, "Men-at-Arms");
            SanitizeLoadout(loadout);

            ComputedSquadStats s = new ComputedSquadStats();

            // Base class stats
            switch (loadout.unitType)
            {
                case UnitType.Commander:
                    s.goldCost = 0; // Base Commander is free; upgrades cost Gold
                    s.maxHP = 70f;
                    s.baseStrength = 14f;
                    s.meleeStrength = 14f;
                    s.maxOrg = 110f;
                    s.moveSpeed = 3.6f;
                    s.turnSpeedDeg = 105f;
                    s.visionRange = 22f;
                    s.attackRange = 0f;
                    s.fireCooldown = 0f;
                    s.chargeBonus = 1.20f;
                    s.width = 3.2f;
                    s.depth = 1.9f;
                    s.commanderAuraRadius = 12f;
                    s.commanderAuraOrgPerSec = 5.5f;
                    s.forestSpeedMult = 0.72f;
                    s.forestCombatMult = 1.0f;
                    break;

                case UnitType.Archers:
                    s.goldCost = 105;
                    s.maxHP = 80f;
                    s.baseStrength = 13f;
                    s.meleeStrength = 6f;
                    s.maxOrg = 75f;
                    s.moveSpeed = 3.4f;
                    s.turnSpeedDeg = 95f;
                    s.visionRange = 20f;
                    s.attackRange = 18f;
                    s.fireCooldown = 2.1f;
                    s.chargeBonus = 1.0f;
                    s.width = 3.8f;
                    s.depth = 1.5f;
                    s.forestSpeedMult = 0.70f;
                    s.forestCombatMult = 1.0f;
                    break;

                case UnitType.Cavalry:
                    s.goldCost = 140;
                    s.maxHP = 85f;
                    s.baseStrength = 18f;
                    s.meleeStrength = 18f;
                    s.maxOrg = 85f;
                    s.moveSpeed = 5.8f;
                    s.turnSpeedDeg = 90f;
                    s.visionRange = 22f;
                    s.attackRange = 0f;
                    s.fireCooldown = 0f;
                    s.chargeBonus = 1.55f;
                    s.width = 3.8f;
                    s.depth = 2.1f;
                    s.forestSpeedMult = 0.48f;
                    s.forestCombatMult = 0.60f;
                    break;

                default: // Infantry
                    s.goldCost = 100;
                    s.maxHP = 120f;
                    s.baseStrength = 16f;
                    s.meleeStrength = 16f;
                    s.maxOrg = 100f;
                    s.moveSpeed = 3.2f;
                    s.turnSpeedDeg = 78f;
                    s.visionRange = 16f;
                    s.attackRange = 0f;
                    s.fireCooldown = 0f;
                    s.chargeBonus = 1.15f;
                    s.width = 4.2f;
                    s.depth = 1.8f;
                    s.forestSpeedMult = 0.70f;
                    s.forestCombatMult = 1.0f;
                    break;
            }

            s.antiCavalryBonus = 1.0f;

            // Weapon modifiers
            switch (loadout.weapon)
            {
                case WeaponType.ArmingSword:
                    s.armorPiercing = 0.15f;
                    break;

                case WeaponType.Polearm:
                    s.goldCost += 20;
                    s.baseStrength += 1f;
                    s.meleeStrength += 1f;
                    s.armorPiercing = 0.45f;
                    s.antiCavalryBonus = 1.45f;
                    s.moveSpeed -= 0.15f;
                    break;

                case WeaponType.Greataxe:
                    s.goldCost += 30;
                    s.baseStrength += 6f;
                    s.meleeStrength += 6f;
                    s.armorPiercing = 0.65f;
                    s.maxOrg -= 5f;
                    s.moveSpeed -= 0.15f;
                    break;

                case WeaponType.Longbow:
                    s.goldCost += 20;
                    s.baseStrength = 14f;
                    s.attackRange = 20f;
                    s.fireCooldown = 2.1f;
                    s.armorPiercing = 0.28f;
                    break;

                case WeaponType.Crossbow:
                    s.goldCost += 35;
                    s.baseStrength = 20f;
                    s.meleeStrength = 7f;
                    s.attackRange = 17f;
                    s.fireCooldown = 3.5f; // Shoots slower, hits harder
                    s.armorPiercing = 0.70f; // Punches through Plate
                    s.moveSpeed -= 0.25f;
                    break;

                case WeaponType.Shortbow:
                    s.baseStrength = 10.5f;
                    s.meleeStrength = 7f;
                    s.attackRange = 14f;
                    s.fireCooldown = 1.4f; // Rapid fire
                    s.armorPiercing = 0.10f;
                    s.moveSpeed += 0.35f;
                    break;

                case WeaponType.Lance:
                    s.goldCost += 25;
                    s.meleeStrength += 2f;
                    s.baseStrength += 2f;
                    s.chargeBonus += 0.35f;
                    s.armorPiercing = 0.55f;
                    break;

                case WeaponType.CavalrySaber:
                    s.goldCost += 10;
                    s.meleeStrength += 3f;
                    s.baseStrength += 3f;
                    s.chargeBonus -= 0.15f;
                    s.armorPiercing = 0.22f;
                    s.turnSpeedDeg += 12f;
                    break;

                case WeaponType.HorseBow:
                    s.goldCost += 30;
                    s.baseStrength = 11f;
                    s.meleeStrength = 11f;
                    s.attackRange = 14.5f;
                    s.fireCooldown = 1.85f;
                    s.armorPiercing = 0.20f;
                    s.chargeBonus = 1.15f;
                    s.moveSpeed += 0.35f;
                    break;
            }

            // Armor modifiers
            switch (loadout.armor)
            {
                case ArmorType.Light:
                    s.armor = 10f;
                    break;
                case ArmorType.Medium:
                    s.goldCost += 25;
                    s.armor = 34f;
                    s.maxHP += 10f;
                    s.moveSpeed -= 0.25f;
                    break;
                case ArmorType.Heavy:
                    s.goldCost += 60;
                    s.armor = 62f;
                    s.maxHP += 22f;
                    s.maxOrg += 8f;
                    s.moveSpeed -= 0.65f;
                    break;
            }

            // Secondary (Shield / Mount) modifiers
            switch (loadout.secondary)
            {
                case SecondaryType.None:
                    break;

                case SecondaryType.Buckler:
                    s.goldCost += 10;
                    s.shieldBlockMelee = 0.16f;
                    s.shieldBlockRanged = 0.18f;
                    s.meleeStrength += 1.5f;
                    break;

                case SecondaryType.HeaterShield:
                    s.goldCost += 20;
                    s.shieldBlockMelee = 0.24f;
                    s.shieldBlockRanged = 0.36f;
                    s.maxOrg += 8f;
                    s.moveSpeed -= 0.12f;
                    break;

                case SecondaryType.TowerShield:
                    s.goldCost += 35;
                    s.shieldBlockMelee = 0.35f;
                    s.shieldBlockRanged = 0.56f;
                    s.maxOrg += 16f;
                    s.moveSpeed -= 0.42f;
                    break;

                case SecondaryType.Pavise:
                    s.goldCost += 30;
                    s.shieldBlockMelee = 0.15f;
                    s.shieldBlockRanged = 0.60f;
                    s.maxOrg += 8f;
                    s.moveSpeed -= 0.55f;
                    break;

                case SecondaryType.FootGuard:
                    s.isMounted = false;
                    s.shieldBlockMelee = 0.25f;
                    s.shieldBlockRanged = 0.40f;
                    s.maxOrg += 12f;
                    s.armor += 8f;
                    s.forestSpeedMult = 0.72f;
                    s.forestCombatMult = 1.0f;
                    break;

                case SecondaryType.LightSteed:
                    s.isMounted = true;
                    s.moveSpeed = Mathf.Max(s.moveSpeed, 5.9f) + 0.65f;
                    s.visionRange += 3f;
                    s.turnSpeedDeg += 12f;
                    s.forestSpeedMult = 0.60f;
                    s.forestCombatMult = 0.72f;
                    break;

                case SecondaryType.Warhorse:
                    s.goldCost += 25;
                    s.isMounted = true;
                    s.moveSpeed = Mathf.Max(s.moveSpeed, 5.5f);
                    s.maxHP += 12f;
                    s.armor += 10f;
                    s.chargeBonus += 0.20f;
                    s.visionRange += 2f;
                    s.forestSpeedMult = 0.46f;
                    s.forestCombatMult = 0.60f;
                    break;

                case SecondaryType.BardedDestrier:
                    s.goldCost += 65;
                    s.isMounted = true;
                    s.moveSpeed = Mathf.Max(4.7f, s.moveSpeed - 0.75f);
                    if (loadout.unitType == UnitType.Commander) s.moveSpeed = 4.9f;
                    s.maxHP += 28f;
                    s.maxOrg += 10f;
                    s.armor += 26f;
                    s.chargeBonus += 0.35f;
                    s.forestSpeedMult = 0.36f;
                    s.forestCombatMult = 0.50f;
                    break;
            }

            s.moveSpeed = Mathf.Max(1.8f, s.moveSpeed);
            s.maxHP = Mathf.Max(40f, s.maxHP);
            s.maxOrg = Mathf.Max(40f, s.maxOrg);

            string secPart = loadout.secondary == SecondaryType.None ? "" : $" + {GetSecondaryName(loadout.secondary)}";
            s.gearSummary = $"{GetWeaponName(loadout.weapon)}, {GetArmorName(loadout.armor)}{secPart}";
            return s;
        }

        public static int ComputePresetGoldCost(ArmyPreset preset)
        {
            if (preset == null) return 0;
            int total = 0;
            if (preset.commander != null)
                total += ComputeStats(preset.commander).goldCost;
            if (preset.squads != null)
            {
                for (int i = 0; i < preset.squads.Count; i++)
                {
                    if (preset.squads[i] != null)
                        total += ComputeStats(preset.squads[i]).goldCost;
                }
            }
            return total;
        }

        /// <summary>
        /// Applies defender Armor (reduced by attacker Armor-Piercing) and Frontal Shield Block.
        /// Flanking and Rear attacks completely bypass shields.
        /// </summary>
        public static float CalculateMitigatedHpDamage(float rawHpDmg, float attackerAP, ImpactArc arc,
            bool isRanged, ComputedSquadStats defender)
        {
            float effectiveArmor = Mathf.Max(0f, defender.armor * (1f - Mathf.Clamp01(attackerAP)));
            float armorMitigation = Mathf.Clamp(effectiveArmor / (effectiveArmor + 75f), 0f, 0.70f);
            float afterArmor = rawHpDmg * (1f - armorMitigation);

            float shieldBlock = 0f;
            if (arc == ImpactArc.Front)
            {
                shieldBlock = isRanged ? defender.shieldBlockRanged : defender.shieldBlockMelee;
            }

            return Mathf.Max(0.25f, afterArmor * (1f - Mathf.Clamp01(shieldBlock)));
        }

        public static string GetUnitClassLabel(UnitType type)
        {
            switch (type)
            {
                case UnitType.Infantry: return "Footmen";
                case UnitType.Archers: return "Ranged";
                case UnitType.Cavalry: return "Horsemen";
                case UnitType.Commander: return "Commander";
                default: return type.ToString();
            }
        }

        public static string GetWeaponName(WeaponType w)
        {
            switch (w)
            {
                case WeaponType.ArmingSword: return "Arming Sword";
                case WeaponType.Polearm: return "Halberd / Polearm";
                case WeaponType.Greataxe: return "Greataxe";
                case WeaponType.Longbow: return "Longbow";
                case WeaponType.Crossbow: return "Crossbow";
                case WeaponType.Shortbow: return "Shortbow";
                case WeaponType.Lance: return "War Lance";
                case WeaponType.CavalrySaber: return "Cavalry Saber";
                case WeaponType.HorseBow: return "Horse Bow";
                default: return w.ToString();
            }
        }

        public static string GetArmorName(ArmorType a)
        {
            switch (a)
            {
                case ArmorType.Light: return "Light Gambeson";
                case ArmorType.Medium: return "Chainmail";
                case ArmorType.Heavy: return "Plate Armor";
                default: return a.ToString();
            }
        }

        public static string GetSecondaryName(SecondaryType s)
        {
            switch (s)
            {
                case SecondaryType.None: return "No Shield";
                case SecondaryType.Buckler: return "Buckler";
                case SecondaryType.HeaterShield: return "Heater Shield";
                case SecondaryType.TowerShield: return "Tower Shield";
                case SecondaryType.Pavise: return "Pavise Shield";
                case SecondaryType.FootGuard: return "Foot Guard";
                case SecondaryType.LightSteed: return "Light Steed";
                case SecondaryType.Warhorse: return "Warhorse";
                case SecondaryType.BardedDestrier: return "Barded Destrier";
                default: return s.ToString();
            }
        }

        public static int GetWeaponCost(WeaponType w)
        {
            switch (w)
            {
                case WeaponType.Polearm: return 20;
                case WeaponType.Greataxe: return 30;
                case WeaponType.Longbow: return 20;
                case WeaponType.Crossbow: return 35;
                case WeaponType.CavalrySaber: return 10;
                case WeaponType.Lance: return 25;
                case WeaponType.HorseBow: return 30;
                default: return 0;
            }
        }

        public static int GetArmorCost(ArmorType a)
        {
            switch (a)
            {
                case ArmorType.Medium: return 25;
                case ArmorType.Heavy: return 60;
                default: return 0;
            }
        }

        public static int GetSecondaryCost(SecondaryType s)
        {
            switch (s)
            {
                case SecondaryType.Buckler: return 10;
                case SecondaryType.HeaterShield: return 20;
                case SecondaryType.Warhorse: return 25;
                case SecondaryType.Pavise: return 30;
                case SecondaryType.TowerShield: return 35;
                case SecondaryType.BardedDestrier: return 65;
                default: return 0;
            }
        }

        public static string GetWeaponNote(WeaponType w)
        {
            switch (w)
            {
                case WeaponType.ArmingSword: return "Balanced melee sidearm; compatible with heavy shields.";
                case WeaponType.Polearm: return "45% AP & +45% vs Cavalry; braces against frontal charges.";
                case WeaponType.Greataxe: return "Two-handed brute: massive damage & 65% AP, no shield.";
                case WeaponType.Longbow: return "20u range, steady volleys, 28% AP; requires both hands.";
                case WeaponType.Crossbow: return "Slow 3.5s reload, high power & 70% AP — pierces Plate.";
                case WeaponType.Shortbow: return "Fast 1.4s skirmish fire & agile speed, weak vs Armor.";
                case WeaponType.Lance: return "Devastating shock charge & 55% AP on mounted impact.";
                case WeaponType.CavalrySaber: return "Strong sustained melee & nimble turning after impact.";
                case WeaponType.HorseBow: return "Fires while riding in a 360° skirmish arc!";
                default: return "";
            }
        }
    }
}
