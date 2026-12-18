using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace WarGame
{
    [Serializable]
    internal class ArmyPresetCollection
    {
        public List<ArmyPreset> presets = new List<ArmyPreset>();
    }

    /// <summary>
    /// Manages built-in starter army presets, the fixed benchmark enemy army,
    /// and persistent JSON saving/loading of player-created custom presets.
    /// </summary>
    public class ArmyPresetStore
    {
        private readonly List<ArmyPreset> _builtInPresets = new List<ArmyPreset>();
        private readonly List<ArmyPreset> _customPresets = new List<ArmyPreset>();
        private readonly string _savePath;

        public ArmyPresetStore(string customSavePath = null)
        {
            _savePath = string.IsNullOrEmpty(customSavePath)
                ? GetDefaultSavePath()
                : customSavePath;

            BuildBuiltInPresets();
            LoadCustomPresets();
        }

        private static string GetDefaultSavePath()
        {
            return Path.Combine(Application.persistentDataPath, "ArmyPresets.json");
        }

        public List<ArmyPreset> GetAllPresets()
        {
            var list = new List<ArmyPreset>();
            list.AddRange(_builtInPresets);
            list.AddRange(_customPresets);
            return list;
        }

        public ArmyPreset GetDefaultPreset()
        {
            return _builtInPresets[0].Clone(false);
        }

        public ArmyPreset SaveCustomPreset(ArmyPreset preset)
        {
            if (preset == null) return null;

            ArmyPreset toSave = preset.Clone(preset.isBuiltIn);
            toSave.isBuiltIn = false;
            if (string.IsNullOrEmpty(toSave.id))
                toSave.id = Guid.NewGuid().ToString("N");
            if (string.IsNullOrEmpty(toSave.presetName))
                toSave.presetName = "Custom Army";

            // Sanitize all loadouts
            EquipmentDatabase.SanitizeLoadout(toSave.commander);
            for (int i = 0; i < toSave.squads.Count; i++)
                EquipmentDatabase.SanitizeLoadout(toSave.squads[i]);

            int existingIdx = _customPresets.FindIndex(p => p.id == toSave.id);
            if (existingIdx >= 0)
                _customPresets[existingIdx] = toSave;
            else
                _customPresets.Add(toSave);

            PersistCustomPresets();
            return toSave;
        }

        public bool DeleteCustomPreset(string id)
        {
            int idx = _customPresets.FindIndex(p => p.id == id);
            if (idx < 0) return false;
            _customPresets.RemoveAt(idx);
            PersistCustomPresets();
            return true;
        }

        public ArmyPreset CreateBlankCustomPreset(string name)
        {
            return new ArmyPreset
            {
                id = Guid.NewGuid().ToString("N"),
                presetName = string.IsNullOrEmpty(name) ? "New Warhost" : name,
                isBuiltIn = false,
                commander = EquipmentDatabase.CreateDefaultLoadout(UnitType.Commander, "Lord's Guard"),
                squads = new List<SquadLoadout>
                {
                    EquipmentDatabase.CreateDefaultLoadout(UnitType.Infantry, "1st Footmen"),
                    EquipmentDatabase.CreateDefaultLoadout(UnitType.Archers, "1st Bowmen")
                }
            };
        }

        private void BuildBuiltInPresets()
        {
            _builtInPresets.Clear();

            // 1. Balanced Host (1145g, 7 squads)
            _builtInPresets.Add(new ArmyPreset
            {
                id = "builtin_balanced",
                presetName = "Balanced Host",
                isBuiltIn = true,
                commander = new SquadLoadout
                {
                    squadName = "Lord's Guard",
                    unitType = UnitType.Commander,
                    weapon = WeaponType.ArmingSword,
                    armor = ArmorType.Medium,
                    secondary = SecondaryType.Warhorse
                },
                squads = new List<SquadLoadout>
                {
                    new SquadLoadout { squadName = "1st Men-at-Arms", unitType = UnitType.Infantry, weapon = WeaponType.ArmingSword, armor = ArmorType.Medium, secondary = SecondaryType.HeaterShield },
                    new SquadLoadout { squadName = "2nd Men-at-Arms", unitType = UnitType.Infantry, weapon = WeaponType.ArmingSword, armor = ArmorType.Medium, secondary = SecondaryType.HeaterShield },
                    new SquadLoadout { squadName = "Royal Halberds", unitType = UnitType.Infantry, weapon = WeaponType.Polearm, armor = ArmorType.Medium, secondary = SecondaryType.None },
                    new SquadLoadout { squadName = "Yeoman Longbows", unitType = UnitType.Archers, weapon = WeaponType.Longbow, armor = ArmorType.Light, secondary = SecondaryType.None },
                    new SquadLoadout { squadName = "Pavise Arbalests", unitType = UnitType.Archers, weapon = WeaponType.Crossbow, armor = ArmorType.Light, secondary = SecondaryType.Pavise },
                    new SquadLoadout { squadName = "Order Lancers", unitType = UnitType.Cavalry, weapon = WeaponType.Lance, armor = ArmorType.Medium, secondary = SecondaryType.Warhorse },
                    new SquadLoadout { squadName = "Outrider Sabers", unitType = UnitType.Cavalry, weapon = WeaponType.CavalrySaber, armor = ArmorType.Light, secondary = SecondaryType.LightSteed }
                }
            });

            // 2. Iron & Crossbows (1190g, 6 squads)
            _builtInPresets.Add(new ArmyPreset
            {
                id = "builtin_iron_crossbows",
                presetName = "Iron & Crossbows",
                isBuiltIn = true,
                commander = new SquadLoadout
                {
                    squadName = "Castellan's Guard",
                    unitType = UnitType.Commander,
                    weapon = WeaponType.ArmingSword,
                    armor = ArmorType.Medium,
                    secondary = SecondaryType.FootGuard
                },
                squads = new List<SquadLoadout>
                {
                    new SquadLoadout { squadName = "Iron Shieldwall", unitType = UnitType.Infantry, weapon = WeaponType.ArmingSword, armor = ArmorType.Heavy, secondary = SecondaryType.TowerShield },
                    new SquadLoadout { squadName = "Bastion Guard", unitType = UnitType.Infantry, weapon = WeaponType.ArmingSword, armor = ArmorType.Heavy, secondary = SecondaryType.TowerShield },
                    new SquadLoadout { squadName = "Pike Phalanx", unitType = UnitType.Infantry, weapon = WeaponType.Polearm, armor = ArmorType.Medium, secondary = SecondaryType.None },
                    new SquadLoadout { squadName = "Heavy Crossbows", unitType = UnitType.Archers, weapon = WeaponType.Crossbow, armor = ArmorType.Light, secondary = SecondaryType.Pavise },
                    new SquadLoadout { squadName = "Siege Arbalests", unitType = UnitType.Archers, weapon = WeaponType.Crossbow, armor = ArmorType.Light, secondary = SecondaryType.Pavise },
                    new SquadLoadout { squadName = "Barded Knights", unitType = UnitType.Cavalry, weapon = WeaponType.Lance, armor = ArmorType.Heavy, secondary = SecondaryType.BardedDestrier }
                }
            });

            // 3. Swift Vanguard (1200g, 8 squads)
            _builtInPresets.Add(new ArmyPreset
            {
                id = "builtin_swift_vanguard",
                presetName = "Swift Vanguard",
                isBuiltIn = true,
                commander = new SquadLoadout
                {
                    squadName = "Marshal's Escort",
                    unitType = UnitType.Commander,
                    weapon = WeaponType.Lance,
                    armor = ArmorType.Light,
                    secondary = SecondaryType.LightSteed
                },
                squads = new List<SquadLoadout>
                {
                    new SquadLoadout { squadName = "1st Spearmen", unitType = UnitType.Infantry, weapon = WeaponType.Polearm, armor = ArmorType.Light, secondary = SecondaryType.None },
                    new SquadLoadout { squadName = "2nd Spearmen", unitType = UnitType.Infantry, weapon = WeaponType.Polearm, armor = ArmorType.Light, secondary = SecondaryType.None },
                    new SquadLoadout { squadName = "Forest Skirmishers", unitType = UnitType.Archers, weapon = WeaponType.Shortbow, armor = ArmorType.Light, secondary = SecondaryType.Buckler },
                    new SquadLoadout { squadName = "Hill Skirmishers", unitType = UnitType.Archers, weapon = WeaponType.Shortbow, armor = ArmorType.Light, secondary = SecondaryType.Buckler },
                    new SquadLoadout { squadName = "Steppe Horsebows", unitType = UnitType.Cavalry, weapon = WeaponType.HorseBow, armor = ArmorType.Light, secondary = SecondaryType.LightSteed },
                    new SquadLoadout { squadName = "Border Horsebows", unitType = UnitType.Cavalry, weapon = WeaponType.HorseBow, armor = ArmorType.Light, secondary = SecondaryType.LightSteed },
                    new SquadLoadout { squadName = "Shock Lancers", unitType = UnitType.Cavalry, weapon = WeaponType.Lance, armor = ArmorType.Medium, secondary = SecondaryType.Warhorse },
                    new SquadLoadout { squadName = "Light Hussars", unitType = UnitType.Cavalry, weapon = WeaponType.CavalrySaber, armor = ArmorType.Light, secondary = SecondaryType.LightSteed }
                }
            });
        }

        public static ArmyPreset CreateBenchmarkEnemyPreset()
        {
            // Fixed 1180g balanced opponent
            return new ArmyPreset
            {
                id = "benchmark_enemy",
                presetName = "Iron Baron's Garrison",
                isBuiltIn = true,
                commander = new SquadLoadout
                {
                    squadName = "Iron Baron",
                    unitType = UnitType.Commander,
                    weapon = WeaponType.ArmingSword,
                    armor = ArmorType.Medium,
                    secondary = SecondaryType.Warhorse
                },
                squads = new List<SquadLoadout>
                {
                    new SquadLoadout { squadName = "Red Vanguard", unitType = UnitType.Infantry, weapon = WeaponType.ArmingSword, armor = ArmorType.Medium, secondary = SecondaryType.HeaterShield },
                    new SquadLoadout { squadName = "Red Center", unitType = UnitType.Infantry, weapon = WeaponType.ArmingSword, armor = ArmorType.Medium, secondary = SecondaryType.HeaterShield },
                    new SquadLoadout { squadName = "Iron Halberds", unitType = UnitType.Infantry, weapon = WeaponType.Polearm, armor = ArmorType.Heavy, secondary = SecondaryType.None },
                    new SquadLoadout { squadName = "Red Longbows", unitType = UnitType.Archers, weapon = WeaponType.Longbow, armor = ArmorType.Light, secondary = SecondaryType.None },
                    new SquadLoadout { squadName = "Red Arbalests", unitType = UnitType.Archers, weapon = WeaponType.Crossbow, armor = ArmorType.Light, secondary = SecondaryType.Pavise },
                    new SquadLoadout { squadName = "Black Lancers", unitType = UnitType.Cavalry, weapon = WeaponType.Lance, armor = ArmorType.Medium, secondary = SecondaryType.Warhorse },
                    new SquadLoadout { squadName = "Black Outriders", unitType = UnitType.Cavalry, weapon = WeaponType.CavalrySaber, armor = ArmorType.Light, secondary = SecondaryType.LightSteed }
                }
            };
        }

        private void LoadCustomPresets()
        {
            _customPresets.Clear();
            try
            {
                if (!File.Exists(_savePath)) return;
                string json = File.ReadAllText(_savePath);
                if (string.IsNullOrEmpty(json)) return;

                ArmyPresetCollection col = JsonUtility.FromJson<ArmyPresetCollection>(json);
                if (col?.presets != null)
                {
                    for (int i = 0; i < col.presets.Count; i++)
                    {
                        ArmyPreset p = col.presets[i];
                        if (p == null) continue;
                        p.isBuiltIn = false;
                        EquipmentDatabase.SanitizeLoadout(p.commander);
                        if (p.squads != null)
                        {
                            for (int s = 0; s < p.squads.Count; s++)
                                EquipmentDatabase.SanitizeLoadout(p.squads[s]);
                        }
                        _customPresets.Add(p);
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[WarGame] Failed to load custom army presets: {ex.Message}");
            }
        }

        private void PersistCustomPresets()
        {
            try
            {
                string dir = Path.GetDirectoryName(_savePath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    Directory.CreateDirectory(dir);

                var col = new ArmyPresetCollection { presets = new List<ArmyPreset>(_customPresets) };
                string json = JsonUtility.ToJson(col, true);
                File.WriteAllText(_savePath, json);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[WarGame] Failed to save custom army presets: {ex.Message}");
            }
        }
    }
}
