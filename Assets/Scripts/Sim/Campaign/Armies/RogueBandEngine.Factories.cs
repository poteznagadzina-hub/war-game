using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    public static partial class RogueBandEngine
    {
        private static readonly string[] BanditNames =
        {
            "Redbrook Outlaws", "Hollow Road Cutthroats", "Briar-Cloak Raiders",
            "Ashwood Highwaymen", "Tollbridge Wolves", "Blackthorn Marauders",
            "Hedge-Knight Turncoats", "Crow-Pass Brigands"
        };

        private static readonly string[] DeserterNames =
        {
            "Broken Banner Company", "Ash-March Deserters", "Straggler Pikemen",
            "Ragged Free Company", "Turncoat Vanguard", "Lost Column Veterans",
            "Desperate Levy Band", "Iron-Ditch Mutineers"
        };

        private static readonly string[] SmugglerNames =
        {
            "Lantern-Runner Ring", "Night-Cart Syndicate", "Silk-Road Contraband",
            "Toll-Dodger Caravan", "Quiet-Ford Smugglers", "Velvet-Pack Runners"
        };

        private static readonly string[] HideoutNames =
        {
            "Briarwood Camp", "Shattered Mill Lair", "Wolf-Hollow Palisade",
            "Ravine Watchout", "Old Quarry Den", "Moss-Crag Hideout"
        };

        /// <summary>
        /// Computes normalized war intensity (0..1) from active war duration, battle count, and multi-front pressure.
        /// Drives dynamic War Deserter scaling from small early bands (2-4 squads) to veteran companies (6-10 squads).
        /// </summary>
        public static float ComputeWarIntensity(CampaignState state, WarState war)
        {
            if (state == null || war == null || !war.isActive) return 0.15f;

            int activeWars = 0;
            if (state.wars != null)
            {
                for (int i = 0; i < state.wars.Count; i++)
                {
                    if (state.wars[i] != null && state.wars[i].isActive) activeWars++;
                }
            }

            int yearsElapsed = Math.Max(0, state.year - war.startYear);
            int warDays = yearsElapsed > 0
                ? yearsElapsed * 360 + (state.month - 1) * 30 + (state.day - 1)
                : Math.Max(0, (state.month - 1) * 30 + (state.day - 1));
            int battles = Math.Max(0, war.attackerBattlesWon + war.defenderBattlesWon);

            float intensity =
                Clamp01(warDays / 240f) * 0.45f +
                Clamp01(battles / 12f) * 0.35f +
                (activeWars >= 2 ? 0.20f : 0f);

            return Clamp01(intensity);
        }

        public static void ResolveDeserterTierAndSquadCount(float warIntensity, Random rng, out int tier, out int squadCount)
        {
            if (warIntensity >= 0.70f)
            {
                tier = 2; // Major late-game war: 6-10 veteran squads
                squadCount = 6 + (rng != null ? rng.Next(5) : 2);
            }
            else if (warIntensity >= 0.35f)
            {
                tier = 1; // Escalating mid-game war: 4-6 mixed squads
                squadCount = 4 + (rng != null ? rng.Next(3) : 1);
            }
            else
            {
                tier = 0; // Early-game skirmish war: 2-4 light squads
                squadCount = 2 + (rng != null ? rng.Next(3) : 1);
            }
        }

        private static List<CampaignSquadEntry> BuildBanditSquads(int count, Random rng)
        {
            var pool = new[]
            {
                MakeLoadout("Road Cutthroats", UnitType.Infantry, WeaponType.ArmingSword, ArmorType.Light, SecondaryType.Buckler),
                MakeLoadout("Hedgerow Bowmen", UnitType.Archers, WeaponType.Shortbow, ArmorType.Light, SecondaryType.None),
                MakeLoadout("Clubmen Skirmishers", UnitType.Infantry, WeaponType.Greataxe, ArmorType.Light, SecondaryType.HeaterShield),
                MakeLoadout("Forest Poachers", UnitType.Archers, WeaponType.Shortbow, ArmorType.Light, SecondaryType.Buckler),
                MakeLoadout("Outlaw Spears", UnitType.Infantry, WeaponType.Polearm, ArmorType.Light, SecondaryType.None)
            };
            return InstantiateSquadList(pool, count, 0.72f, 0.96f, rng);
        }

        private static List<CampaignSquadEntry> BuildDeserterSquads(int count, int tier, Random rng)
        {
            SquadLoadout[] pool;
            float minHp;
            float maxHp;
            if (tier >= 2)
            {
                pool = new[]
                {
                    MakeLoadout("Veteran Men-at-Arms", UnitType.Infantry, WeaponType.ArmingSword, ArmorType.Heavy, SecondaryType.HeaterShield),
                    MakeLoadout("Mutineer Halberdiers", UnitType.Infantry, WeaponType.Polearm, ArmorType.Heavy, SecondaryType.None),
                    MakeLoadout("Rogue Crossbowmen", UnitType.Archers, WeaponType.Crossbow, ArmorType.Medium, SecondaryType.Pavise),
                    MakeLoadout("Turncoat Lancers", UnitType.Cavalry, WeaponType.Lance, ArmorType.Medium, SecondaryType.Warhorse),
                    MakeLoadout("Hardened Longbows", UnitType.Archers, WeaponType.Longbow, ArmorType.Medium, SecondaryType.None),
                    MakeLoadout("Shieldwall Deserters", UnitType.Infantry, WeaponType.Greataxe, ArmorType.Heavy, SecondaryType.TowerShield)
                };
                minHp = 0.78f;
                maxHp = 1.0f;
            }
            else if (tier == 1)
            {
                pool = new[]
                {
                    MakeLoadout("Deserter Footmen", UnitType.Infantry, WeaponType.ArmingSword, ArmorType.Medium, SecondaryType.HeaterShield),
                    MakeLoadout("Broken Pikemen", UnitType.Infantry, WeaponType.Polearm, ArmorType.Medium, SecondaryType.None),
                    MakeLoadout("Straggler Archers", UnitType.Archers, WeaponType.Longbow, ArmorType.Light, SecondaryType.None),
                    MakeLoadout("Outrider Deserters", UnitType.Cavalry, WeaponType.CavalrySaber, ArmorType.Light, SecondaryType.LightSteed)
                };
                minHp = 0.68f;
                maxHp = 0.94f;
            }
            else
            {
                pool = new[]
                {
                    MakeLoadout("Straggler Levies", UnitType.Infantry, WeaponType.ArmingSword, ArmorType.Light, SecondaryType.HeaterShield),
                    MakeLoadout("Battered Bowmen", UnitType.Archers, WeaponType.Shortbow, ArmorType.Light, SecondaryType.None),
                    MakeLoadout("Fleeing Spearmen", UnitType.Infantry, WeaponType.Polearm, ArmorType.Light, SecondaryType.None)
                };
                minHp = 0.58f;
                maxHp = 0.85f;
            }
            return InstantiateSquadList(pool, count, minHp, maxHp, rng);
        }

        private static List<CampaignSquadEntry> BuildSmugglerSquads(int count, Random rng)
        {
            var pool = new[]
            {
                MakeLoadout("Contraband Guards", UnitType.Infantry, WeaponType.ArmingSword, ArmorType.Light, SecondaryType.Buckler),
                MakeLoadout("Crossbow Lookouts", UnitType.Archers, WeaponType.Crossbow, ArmorType.Light, SecondaryType.None),
                MakeLoadout("Cart Escorts", UnitType.Infantry, WeaponType.ArmingSword, ArmorType.Light, SecondaryType.HeaterShield),
                MakeLoadout("Outrider Runners", UnitType.Cavalry, WeaponType.CavalrySaber, ArmorType.Light, SecondaryType.LightSteed)
            };
            return InstantiateSquadList(pool, count, 0.72f, 0.94f, rng);
        }

        private static List<CampaignSquadEntry> BuildHideoutGarrisonSquads(int tier, Random rng)
        {
            int count = Math.Min(6, 3 + tier);
            var pool = new[]
            {
                MakeLoadout("Palisade Guard", UnitType.Infantry, WeaponType.ArmingSword, tier >= 2 ? ArmorType.Medium : ArmorType.Light, SecondaryType.HeaterShield),
                MakeLoadout("Watchtower Archers", UnitType.Archers, tier >= 2 ? WeaponType.Longbow : WeaponType.Shortbow, ArmorType.Light, SecondaryType.None),
                MakeLoadout("Camp Enforcers", UnitType.Infantry, WeaponType.Greataxe, tier >= 2 ? ArmorType.Medium : ArmorType.Light, SecondaryType.None),
                MakeLoadout("Outlaw Crossbows", UnitType.Archers, WeaponType.Crossbow, ArmorType.Light, SecondaryType.Pavise),
                MakeLoadout("Gatehouse Spears", UnitType.Infantry, WeaponType.Polearm, ArmorType.Medium, SecondaryType.None)
            };
            return InstantiateSquadList(pool, count, 0.80f, 1.0f, rng);
        }

        private static List<CampaignSquadEntry> InstantiateSquadList(
            SquadLoadout[] pool,
            int count,
            float minHp,
            float maxHp,
            Random rng)
        {
            var list = new List<CampaignSquadEntry>(count);
            for (int i = 0; i < count; i++)
            {
                SquadLoadout tmpl = pool[rng != null ? rng.Next(pool.Length) : (i % pool.Length)];
                SquadLoadout clone = tmpl.Clone();
                EquipmentDatabase.SanitizeLoadout(clone);
                float t = rng != null ? (float)rng.NextDouble() : 0.5f;
                list.Add(new CampaignSquadEntry
                {
                    loadout = clone,
                    hpRatio = (float)Math.Round(minHp + (maxHp - minHp) * t, 3)
                });
            }
            return list;
        }

        private static SquadLoadout BuildRogueCommander(RogueBandKind kind, int tier)
        {
            string title = kind == RogueBandKind.WarDeserters
                ? (tier >= 2 ? "Deserter Captain" : "Turncoat Sergeant")
                : (kind == RogueBandKind.Smugglers ? "Smuggler Factor" : "Bandit Chieftain");
            ArmorType armor = (kind == RogueBandKind.WarDeserters && tier >= 2) ? ArmorType.Heavy
                : ((kind == RogueBandKind.WarDeserters && tier >= 1) ? ArmorType.Medium : ArmorType.Light);
            WeaponType weapon = kind == RogueBandKind.Smugglers ? WeaponType.CavalrySaber : WeaponType.ArmingSword;
            SecondaryType sec = (kind == RogueBandKind.WarDeserters && tier >= 2) ? SecondaryType.Warhorse : SecondaryType.FootGuard;
            return MakeLoadout(title, UnitType.Commander, weapon, armor, sec);
        }

        private static SquadLoadout MakeLoadout(string name, UnitType ut, WeaponType wep, ArmorType arm, SecondaryType sec)
        {
            var sl = new SquadLoadout
            {
                squadName = name,
                unitType = ut,
                weapon = wep,
                armor = arm,
                secondary = sec
            };
            EquipmentDatabase.SanitizeLoadout(sl);
            return sl;
        }

        private static string PickName(string[] names, int id)
        {
            if (names == null || names.Length == 0) return "Rogue Band";
            return names[Math.Abs(id - 1) % names.Length];
        }
    }
}
