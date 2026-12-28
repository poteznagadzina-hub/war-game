using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
using WarGame;
using WarGame.Campaign;

namespace CampaignSimTests
{
    internal static class TestAssert
    {
        public static void True(bool condition, string message)
        {
            if (!condition) throw new Exception("Assertion failed: " + message);
        }

        public static void NotNull(object obj, string label)
        {
            if (obj == null) throw new Exception("Assertion failed: expected non-null " + label);
        }

        public static void Equal<T>(T expected, T actual, string label)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
                throw new Exception($"Assertion failed ({label}): expected <{expected}>, actual <{actual}>");
        }

        public static void Approx(float expected, float actual, float tol, string label)
        {
            if (Math.Abs(expected - actual) > tol)
                throw new Exception($"Assertion failed ({label}): expected {expected} +/- {tol}, actual {actual}");
        }
    }

    [Serializable]
    internal class ShimJsonSample
    {
        public int count;
        public string label;
        public List<int> items = new List<int>();
        public UnitType unitType;

        [NonSerialized]
        public Dictionary<int, string> runtimeCache = new Dictionary<int, string>();

        public int ComputedProperty => count * 2;
    }

    internal static class Program
    {
        private static int _passed;
        private static int _failed;
        private static CongiaWorldBlueprint _world;

        public static int Main(string[] args)
        {
            string workspaceRoot = args.Length > 0 ? args[0] : Environment.CurrentDirectory;
            Resources.ResourcesRoot = Path.Combine(workspaceRoot, "Assets", "Resources");
            Application.dataPath = Path.Combine(workspaceRoot, "Assets");
            Application.persistentDataPath = Path.Combine(Path.GetTempPath(), "WarGameCampaignSimTests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Application.persistentDataPath);

            try
            {
                // Baseline harness tests
                Run("Shim_JsonUtility_FieldOnlyAndNonSerialized", TestJsonShim);
                Run("Existing_EquipmentDatabase_StatsAndSanitization", TestEquipmentDatabase);
                Run("Existing_SkillTreeStore_PersistenceAndQueries", TestSkillTreeStore);

                // Wave 1: Schema, World Loading, Initializer, Save/Load
                Run("Wave1_JsonUtilityCompatibilityAudit_NoDictsOrJaggedArrays", TestJsonUtilitySchemaAudit);
                Run("Wave1_CongiaWorldBlueprint_LoadAndVerifyAll383Fiefs", TestLoadCongiaWorld);
                Run("Wave1_CongiaWorldBlueprint_BFSConnectivityAndSchemaValues", TestCongiaWorldGraphAndValues);
                Run("Wave1_BuildingDatabase_CatalogAndHelpers", TestBuildingDatabase);
                Run("Wave1_CampaignWorldInitializer_All6Kingdoms", TestWorldInitializerAllKingdoms);
                Run("Wave1_CampaignSaveStore_FullStateRoundTrip", TestSaveLoadRoundTrip);

                // Wave 2 & 3: Politics, War/Trade/Armies, Governance, Battle Bridge, CampaignSimulation Integration
                PoliticsTests.Register(Run, () => _world);
                WarTradeTests.Register(Run, () => _world);
                GovernanceAndBridgeTests.Register(Run, () => _world);
                SimulationIntegrationTests.Register(Run, () => _world);

                // Wave U1 & U2: 4K Atlas, CGRD Terrain Grid, Smooth Free-Roaming, Ports-Only Sea, Local-Tile Battlefields
                UpgradeWaveTests.Register(Run, () => _world);

                // Full Living Economy System (69 markets x 71 goods, recipes, pop demand, trade, caravans, fiscal, loans)
                EconomyTests.RunAll(Run, () => _world);

                // Logistics: Supplies, stationed exemption, trade-pact buying, plundering, save/load
                LogisticsTests.Register(Run, () => _world);

                // Dynasty, Family Tree, Bonds, Marriages/Divorce, Spouse Fiefs, Balls, Intrigue & Succession
                DynastyTests.Register(Run, () => _world);
                DynastyExpansionTests.Register(Run, () => _world);

                // Nation Troop Specialties & Recruitment Deals
                NationSpecialtyTests.Register(Run, () => _world);

                // In-Depth Character Creation, Birthday Aging, Life Stages & Natural Death
                CharacterCreationTests.Register(Run, () => _world);

                // Campaign Map Views (Campaign / Politics / Economy), new MapModes & per-good filters
                MapViewsTests.Register(Run, () => _world);

                // House Council & Manor Improvements
                HouseCouncilManorTests.Register(Run, () => _world);

                // Veteran Regiments & Battle Honors
                RegimentTests.Register(Run, () => _world);

                // Battlefield Capture, Ransoms & Hostages
                CaptivityTests.Register(Run, () => _world);

                // Endgame University Ownership, Research Grants & Great Works
                UniversityTests.Register(Run, () => _world);

                // Campaign Fog of War & Spy Networks
                IntelAndSpyTests.Register(Run, () => _world);

                // Cross-System Integration, Balance Caps & Bugfix Audit
                CrossSystemAuditTests.Register(Run, () => _world);

                // Frontier Bandits, Deserters, Smugglers & Hideouts
                RogueBandTests.Register(Run, () => _world);

                // Active Courtship & Regional Tournaments (Pass-of-Arms Mini-Game)
                CourtshipAndTournamentTests.Register(Run, () => _world);

                // Campaign Map Scale, Pacing & Visual LOD Parity
                MapScaleAndMovementTests.Register(Run, () => _world);

                // Contextual Mechanics Quest System
                QuestSystemTests.Register(Run, () => _world);

                // Campaign Feature Flags & Autosave Intervals
                FeatureFlagsTests.Register(Run, () => _world);

                // Action Alerts ("Issues"), State-Signature Dismissal & Progressive Tab Unlocks
                ActionAlertsTests.Register(Run, () => _world);

                // First-Battle Readability: Forecast Bands, Modifier Caps, Retry Eligibility & Single-Commit Isolation
                BattleReadabilityTests.Register(Run, () => _world);

                // Math-Breakdown Tooltips, March Preview Calculator & Glossary Catalog
                TooltipsAndGlossaryTests.Register(Run, () => _world);

                // Multi-Generational Grand Storyline System
                GrandStorylinesTests.Register(Run, () => _world);

                // Save Slot Manager (Grouped by Dynasty + 3 Rolling Autosaves) & Spotlight Quick-Search
                SaveSlotsAndQuickSearchTests.Register(Run, () => _world);

                // In-Game Glossary / Codex Catalog (63 deep guides + 16 quick-reference terms)
                GlossaryCatalogTests.Register(Run, () => _world);

                // Autonomous Kingdom AI Director (Postures, Pacing, Economy, Coalitions, 30-Year Observer)
                KingdomAiTests.Register(Run, () => _world);

                // Kriegsspiel Tactical Fixes (Map Scale, Anti-Stacking, Anti-Courier-Spam, Retreat Withdrawal)
                KriegsspielDisciplineTests.Register(Run, () => _world);

                // Dedicated 5-Minute Interactive Tutorial Scenario
                TutorialScenarioTests.Register(Run, () => _world);

                // Battle Biomes (Temperate, Desert, Snow, Marsh)
                BattleBiomeTests.Register(Run, () => _world);

                // Tactical Battlefield Map Creator (Editor Model, Persistence, Undo/Redo, Validation)
                MapCreatorTests.Register(Run);

                Console.WriteLine();
                Console.WriteLine($"=== TEST SUMMARY: {_passed} passed, {_failed} failed ===");
                return _failed == 0 ? 0 : 1;
            }
            finally
            {
                try { Directory.Delete(Application.persistentDataPath, true); } catch { }
            }
        }

        private static void Run(string name, Action test)
        {
            try
            {
                test();
                _passed++;
                Console.WriteLine($"[PASS] {name}");
            }
            catch (Exception ex)
            {
                _failed++;
                Console.Error.WriteLine($"[FAIL] {name}: {ex.Message}");
            }
        }

        private static void TestJsonShim()
        {
            var sample = new ShimJsonSample
            {
                count = 7,
                label = "Congia",
                items = new List<int> { 1, 2, 3 },
                unitType = UnitType.Cavalry
            };
            sample.runtimeCache[1] = "ignore-me";

            string json = JsonUtility.ToJson(sample, true);
            TestAssert.True(!json.Contains("runtimeCache"), "[NonSerialized] field must not be serialized");
            TestAssert.True(!json.Contains("ComputedProperty"), "C# property must not be serialized");

            var decoded = JsonUtility.FromJson<ShimJsonSample>(json);
            TestAssert.Equal(7, decoded.count, "count");
            TestAssert.Equal("Congia", decoded.label, "label");
            TestAssert.Equal(3, decoded.items.Count, "items.Count");
            TestAssert.Equal(UnitType.Cavalry, decoded.unitType, "unitType");
        }

        private static void TestEquipmentDatabase()
        {
            var lancers = EquipmentDatabase.CreateDefaultLoadout(UnitType.Cavalry, "Test Lancers");
            var stats = EquipmentDatabase.ComputeStats(lancers);
            TestAssert.True(stats.isMounted, "Lancers should be mounted");
            TestAssert.True(stats.goldCost > 0, "Lancers should have positive cost");

            var badInf = new SquadLoadout
            {
                squadName = "Bad Axe",
                unitType = UnitType.Infantry,
                weapon = WeaponType.Greataxe,
                armor = ArmorType.Heavy,
                secondary = SecondaryType.TowerShield
            };
            EquipmentDatabase.SanitizeLoadout(badInf);
            TestAssert.Equal(SecondaryType.None, badInf.secondary, "Greataxe cannot carry TowerShield");
        }

        private static void TestSkillTreeStore()
        {
            string tempFile = Path.Combine(Application.persistentDataPath, "skill_test.json");
            var store = new SkillTreeStore(tempFile);
            TestAssert.Equal(SkillTreeStore.StartingPoints, store.AvailablePoints, "StartingPoints");
            TestAssert.True(store.TryUpgrade(SkillId.InspiringBanner), "Upgrade InspiringBanner Lv1");
            TestAssert.True(store.TryUpgrade(SkillId.IronDiscipline), "Upgrade IronDiscipline Lv1");

            var reloaded = new SkillTreeStore(tempFile);
            TestAssert.Equal(1, reloaded.GetLevel(SkillId.InspiringBanner), "Reloaded InspiringBanner");
            TestAssert.Equal(1, reloaded.GetLevel(SkillId.IronDiscipline), "Reloaded IronDiscipline");
            TestAssert.Approx(0.88f, reloaded.GetOrgDamageMultiplier(), 0.001f, "OrgDamageMult Lv1");
            TestAssert.Equal(0, reloaded.GetLevel(SkillId.EagleEye), "Default EagleEye");
            TestAssert.Equal(0, reloaded.GetLevel(SkillId.Charisma), "Default Charisma");

            // Catalog cost consistency: MaxTotalPoints matches sum of all level costs
            int catalogTotal = 0;
            foreach (SkillDefinition def in SkillTreeStore.GetCatalog())
            {
                TestAssert.NotNull(def.levelCosts, $"{def.id}.levelCosts");
                TestAssert.Equal(def.maxLevel, def.levelCosts.Length, $"{def.id}.levelCosts length");
                TestAssert.Equal(def.maxLevel, def.levelDescriptions.Length, $"{def.id}.levelDescriptions length");
                catalogTotal += SkillTreeStore.GetCumulativeCost(def.id, def.maxLevel);
            }
            TestAssert.Equal(SkillTreeStore.MaxTotalPoints, catalogTotal, "MaxTotalPoints equals catalog sum");

            // Tiered cost check for 10-level EagleEye & Charisma
            TestAssert.Equal(10, SkillTreeStore.GetDefinition(SkillId.EagleEye).maxLevel, "EagleEye maxLevel");
            TestAssert.Equal(10, SkillTreeStore.GetDefinition(SkillId.Charisma).maxLevel, "Charisma maxLevel");
            TestAssert.Equal(24, SkillTreeStore.GetCumulativeCost(SkillId.EagleEye, 10), "EagleEye total SP");
            TestAssert.Equal(24, SkillTreeStore.GetCumulativeCost(SkillId.Charisma, 10), "Charisma total SP");

            // Baseline Lv 0 queries
            TestAssert.Approx(1.00f, reloaded.GetVisionRangeMultiplier(), 0.001f, "Vision Lv0");
            TestAssert.Approx(0.00f, reloaded.GetCharismaAcceptanceBonus(), 0.001f, "Charisma accept Lv0");
            TestAssert.Approx(0.00f, reloaded.GetTradeAgreementBonusPct(), 0.001f, "Trade bonus Lv0");
            TestAssert.Approx(0.00f, reloaded.GetWarPersuasionBonusPct(), 0.001f, "War persuasion Lv0");
            TestAssert.Approx(1.00f, reloaded.GetDiplomaticRelationMultiplier(), 0.001f, "Relation mult Lv0");

            // Spend remaining 1 SP on EagleEye Lv1, verify Lv2 blocked
            TestAssert.True(reloaded.TryUpgrade(SkillId.EagleEye), "Upgrade EagleEye Lv1");
            TestAssert.Equal(0, reloaded.AvailablePoints, "0 SP remaining");
            TestAssert.True(!reloaded.CanUpgrade(SkillId.EagleEye, out string blockReason), "EagleEye Lv2 blocked with 0 SP");
            TestAssert.True(blockReason.Contains("1 SP"), "Blocked message mentions 1 SP");

            // Legacy JSON compatibility (missing eagleEyeLv and charismaLv)
            string legacyFile = Path.Combine(Application.persistentDataPath, "skill_legacy.json");
            File.WriteAllText(legacyFile, "{\n  \"totalEarnedPoints\": 5,\n  \"battlesPlayed\": 1,\n  \"victories\": 1,\n  \"inspiringBannerLv\": 1,\n  \"ironDisciplineLv\": 0,\n  \"customPathLv\": 0,\n  \"unitSplittingLv\": 0\n}");
            var legacy = new SkillTreeStore(legacyFile);
            TestAssert.Equal(1, legacy.GetLevel(SkillId.InspiringBanner), "Legacy InspiringBanner");
            TestAssert.Equal(0, legacy.GetLevel(SkillId.EagleEye), "Legacy EagleEye defaults 0");
            TestAssert.Equal(0, legacy.GetLevel(SkillId.Charisma), "Legacy Charisma defaults 0");
            TestAssert.Equal(4, legacy.AvailablePoints, "Legacy AvailablePoints");

            // Full 10-level upgrade progression + persistence + JsonUtility audit
            string fullFile = Path.Combine(Application.persistentDataPath, "skill_full.json");
            var full = new SkillTreeStore(fullFile);
            // Earn enough SP to max both EagleEye and Charisma (48 SP needed; start with 3 => +46 SP via 23 wins = 49 SP)
            for (int i = 0; i < 23; i++) full.AwardBattleOutcome(true);
            TestAssert.Equal(49, full.AvailablePoints, "49 SP available before maxing new skills");

            float prevVision = full.GetVisionRangeMultiplier();
            float prevAccept = full.GetCharismaAcceptanceBonus();
            float prevTrade = full.GetTradeAgreementBonusPct();
            float prevWar = full.GetWarPersuasionBonusPct();
            float prevRel = full.GetDiplomaticRelationMultiplier();
            for (int lv = 1; lv <= 10; lv++)
            {
                TestAssert.True(full.TryUpgrade(SkillId.EagleEye), $"Upgrade EagleEye Lv{lv}");
                TestAssert.True(full.TryUpgrade(SkillId.Charisma), $"Upgrade Charisma Lv{lv}");
                TestAssert.True(full.GetVisionRangeMultiplier() > prevVision, $"Vision increases at Lv{lv}");
                TestAssert.True(full.GetCharismaAcceptanceBonus() > prevAccept, $"Charisma accept increases at Lv{lv}");
                TestAssert.True(full.GetTradeAgreementBonusPct() > prevTrade, $"Trade bonus increases at Lv{lv}");
                TestAssert.True(full.GetWarPersuasionBonusPct() > prevWar, $"War persuasion increases at Lv{lv}");
                TestAssert.True(full.GetDiplomaticRelationMultiplier() > prevRel, $"Relation mult increases at Lv{lv}");
                prevVision = full.GetVisionRangeMultiplier();
                prevAccept = full.GetCharismaAcceptanceBonus();
                prevTrade = full.GetTradeAgreementBonusPct();
                prevWar = full.GetWarPersuasionBonusPct();
                prevRel = full.GetDiplomaticRelationMultiplier();
            }

            TestAssert.Equal(48, full.SpentPoints, "48 SP spent maxing both 10-level skills");
            TestAssert.Equal(1, full.AvailablePoints, "1 SP left after maxing both");
            TestAssert.True(!full.CanUpgrade(SkillId.EagleEye, out _), "Cannot exceed EagleEye Lv10");
            TestAssert.True(!full.CanUpgrade(SkillId.Charisma, out _), "Cannot exceed Charisma Lv10");

            var fullReloaded = new SkillTreeStore(fullFile);
            TestAssert.Equal(10, fullReloaded.GetLevel(SkillId.EagleEye), "Reloaded EagleEye Lv10");
            TestAssert.Equal(10, fullReloaded.GetLevel(SkillId.Charisma), "Reloaded Charisma Lv10");
            TestAssert.Approx(1.75f, fullReloaded.GetVisionRangeMultiplier(), 0.001f, "Vision Lv10");
            TestAssert.Approx(0.75f, fullReloaded.GetEffectiveVisionBonusPct(), 0.001f, "Vision bonus pct Lv10");
            TestAssert.Approx(30f, fullReloaded.GetCharismaAcceptanceBonus(), 0.001f, "Charisma accept Lv10");
            TestAssert.Approx(0.40f, fullReloaded.GetTradeAgreementBonusPct(), 0.001f, "Trade bonus Lv10");
            TestAssert.Approx(0.35f, fullReloaded.GetWarPersuasionBonusPct(), 0.001f, "War persuasion Lv10");
            TestAssert.Approx(1.50f, fullReloaded.GetDiplomaticRelationMultiplier(), 0.001f, "Relation mult Lv10");

            // Check JsonUtility schema compatibility on SkillTreeProfile
            AuditTypeForJsonUtility(typeof(SkillTreeProfile), new HashSet<Type>(), "SkillTreeProfile");

            // Respec clears both new skills and refunds all SP
            fullReloaded.ResetAllSkills();
            TestAssert.Equal(0, fullReloaded.SpentPoints, "SpentPoints after reset");
            TestAssert.Equal(0, fullReloaded.GetLevel(SkillId.EagleEye), "EagleEye reset to 0");
            TestAssert.Equal(0, fullReloaded.GetLevel(SkillId.Charisma), "Charisma reset to 0");
            TestAssert.Equal(49, fullReloaded.AvailablePoints, "Full SP refunded after reset");
        }

        private static void TestJsonUtilitySchemaAudit()
        {
            var visited = new HashSet<Type>();
            AuditTypeForJsonUtility(typeof(CongiaWorldBlueprint), visited, "CongiaWorldBlueprint");
            AuditTypeForJsonUtility(typeof(CampaignState), visited, "CampaignState");
        }

        private static void AuditTypeForJsonUtility(Type t, HashSet<Type> visited, string path)
        {
            if (t == null || t.IsPrimitive || t.IsEnum || t == typeof(string)) return;

            if (t.IsArray)
            {
                Type elem = t.GetElementType();
                TestAssert.True(elem != null && !elem.IsArray, $"Jagged array unsupported by Unity JsonUtility at {path}");
                TestAssert.True(!(elem.IsGenericType && elem.GetGenericTypeDefinition() == typeof(List<>)),
                    $"Array of Lists unsupported by Unity JsonUtility at {path}");
                AuditTypeForJsonUtility(elem, visited, path + "[]");
                return;
            }

            if (t.IsGenericType)
            {
                Type def = t.GetGenericTypeDefinition();
                TestAssert.True(def != typeof(Dictionary<,>), $"Dictionary field unsupported by Unity JsonUtility at {path}");
                if (def == typeof(List<>))
                {
                    Type elem = t.GetGenericArguments()[0];
                    TestAssert.True(!elem.IsArray && !(elem.IsGenericType && elem.GetGenericTypeDefinition() == typeof(List<>)),
                        $"Nested List/Array unsupported by Unity JsonUtility at {path}");
                    AuditTypeForJsonUtility(elem, visited, path + "<>");
                    return;
                }
            }

            if (!visited.Add(t)) return;

            TestAssert.True(Attribute.IsDefined(t, typeof(SerializableAttribute)), $"Serialized field type {t.FullName} at {path} should have [Serializable]");
            foreach (FieldInfo fi in t.GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                if (fi.IsInitOnly || fi.IsLiteral) continue;
                if (Attribute.IsDefined(fi, typeof(NonSerializedAttribute))) continue;
                AuditTypeForJsonUtility(fi.FieldType, visited, path + "." + fi.Name);
            }
        }

        private static void TestLoadCongiaWorld()
        {
            _world = CongiaWorldBlueprint.LoadFromResources();
            TestAssert.NotNull(_world, "CongiaWorldBlueprint.LoadFromResources()");
            TestAssert.Equal("Congia", _world.mapName, "mapName");
            TestAssert.Equal(576, _world.startingYear, "startingYear");
            TestAssert.Equal("uncia", _world.currencyName, "currencyName");
            TestAssert.Equal(4096, _world.atlasWidth, "atlasWidth");
            TestAssert.Equal(2064, _world.atlasHeight, "atlasHeight");
            TestAssert.Approx(200f, _world.worldWidth, 0.01f, "worldWidth");
            TestAssert.Approx(100.8f, _world.worldHeight, 0.05f, "worldHeight");
            TestAssert.Equal(6, _world.kingdoms.Count, "kingdoms.Count");
            TestAssert.Equal(383, _world.fiefs.Count, "fiefs.Count");
            TestAssert.Equal(71, _world.goods.Count, "goods.Count");
            TestAssert.Equal(69, _world.markets.Count, "markets.Count");
            TestAssert.True(_world.activeWars.Count >= 1, "activeWars.Count >= 1");
        }

        private static void TestCongiaWorldGraphAndValues()
        {
            TestAssert.NotNull(_world, "_world");

            var expectedPol = new Dictionary<int, PoliticalSystemType>
            {
                [1] = PoliticalSystemType.ImperialBureaucracy,
                [2] = PoliticalSystemType.MerchantRepublic,
                [3] = PoliticalSystemType.FeudalMonarchy,
                [4] = PoliticalSystemType.FeudalMonarchy,
                [5] = PoliticalSystemType.NomadicClanMeritocracy,
                [6] = PoliticalSystemType.ImperialBureaucracy
            };

            foreach (var kv in expectedPol)
            {
                var k = _world.GetKingdom(kv.Key);
                TestAssert.NotNull(k, $"Kingdom {kv.Key}");
                TestAssert.Equal(kv.Value, k.GetPoliticalSystem(), $"Kingdom {kv.Key} PoliticalSystem");
                TestAssert.True(ColorUtility.TryParseHtmlString(k.colorHex, out _), $"Kingdom {kv.Key} colorHex valid");
                TestAssert.Equal(5, k.tariffs.Count, $"Kingdom {kv.Key} expanded tariffs count");
            }

            // BFS over landNeighbors U seaNeighbors via CongiaWorldBlueprint
            var visited = new HashSet<int>();
            var queue = new Queue<int>();
            visited.Add(1);
            queue.Enqueue(1);
            while (queue.Count > 0)
            {
                int cur = queue.Dequeue();
                foreach (int nb in _world.GetAllNeighbors(cur))
                {
                    if (visited.Add(nb)) queue.Enqueue(nb);
                }
            }
            TestAssert.Equal(383, visited.Count, "BFS reachability in CongiaWorldBlueprint");
        }

        private static void TestBuildingDatabase()
        {
            foreach (BuildingType bt in Enum.GetValues(typeof(BuildingType)))
            {
                var def = BuildingDatabase.GetDefinition(bt);
                TestAssert.NotNull(def, $"BuildingDef {bt}");
                TestAssert.Equal(bt, def.buildingType, $"BuildingDef {bt} exact type");
                int c1 = def.GetLevel(1).cost;
                int c2 = def.GetLevel(2).cost;
                int c3 = def.GetLevel(3).cost;
                TestAssert.True(c1 > 0 && c2 > c1 && c3 > c2,
                    $"Building {bt} costs must increase Lv1({c1})<Lv2({c2})<Lv3({c3})");
            }
            foreach (InvestmentType it in Enum.GetValues(typeof(InvestmentType)))
            {
                var inv = BuildingDatabase.GetInvestment(it);
                TestAssert.NotNull(inv, $"InvestmentDef {it}");
                TestAssert.True(inv.cost > 0 && inv.cooldownDays > 0, $"Investment {it} positive cost & cooldown");
            }
        }

        private static void TestWorldInitializerAllKingdoms()
        {
            TestAssert.NotNull(_world, "_world");
            for (int kid = 1; kid <= 6; kid++)
            {
                int startFief = CampaignWorldInitializer.SuggestStartingFief(_world, kid);
                var fDef = _world.GetFief(startFief);
                TestAssert.NotNull(fDef, $"Suggested starting fief for kingdom {kid}");
                TestAssert.Equal(kid, fDef.initialKingdomId, $"Suggested fief {startFief} kingdom");
                TestAssert.True(startFief != _world.GetKingdom(kid).capitalFiefId, $"Suggested fief {startFief} should not be capital");

                CampaignState st = CampaignWorldInitializer.CreateNewCampaign(
                    _world, kid, startFief, "Tester", "House Verifier", "#D4AF37", seed: 100 + kid);

                TestAssert.Equal(6, st.kingdoms.Count, $"K{kid} kingdoms.Count");
                TestAssert.Equal(383, st.fiefs.Count, $"K{kid} fiefs.Count");
                TestAssert.True(st.wars.Count >= 1 && st.wars[0].isActive, $"K{kid} Day-1 active war");

                var player = st.GetPlayerLord();
                TestAssert.NotNull(player, $"K{kid} player lord");
                TestAssert.Equal(kid, player.kingdomId, $"K{kid} player kingdomId");
                TestAssert.Approx(1200f, player.gold, 0.01f, $"K{kid} player gold");
                TestAssert.Approx(25f, player.influence, 0.01f, $"K{kid} player influence");
                TestAssert.Approx(15f, player.renown, 0.01f, $"K{kid} player renown");
                TestAssert.Equal(4, player.army.squads.Count, $"K{kid} player 4-squad warhost");
                TestAssert.Equal(startFief, player.army.currentFiefId, $"K{kid} player army at starting fief");

                var playerFief = st.GetFief(startFief);
                TestAssert.Equal(player.id, playerFief.ownerLordId, $"K{kid} player owns starting fief");

                // Every fief must have a valid owner lord and kingdom
                int rulerCount = 0;
                foreach (var k in st.kingdoms)
                {
                    var ruler = st.GetLord(k.rulerLordId);
                    TestAssert.NotNull(ruler, $"K{kid} kingdom {k.id} ruler");
                    TestAssert.True(ruler.isRuler, $"K{kid} kingdom {k.id} ruler.isRuler");
                    rulerCount++;
                }
                TestAssert.Equal(6, rulerCount, $"K{kid} 6 rulers");

                foreach (var f in st.fiefs)
                {
                    TestAssert.NotNull(st.GetKingdom(f.ownerKingdomId), $"K{kid} fief {f.fiefId} ownerKingdom");
                    var owner = st.GetLord(f.ownerLordId);
                    TestAssert.NotNull(owner, $"K{kid} fief {f.fiefId} ownerLord");
                    TestAssert.Equal(f.ownerKingdomId, owner.kingdomId, $"K{kid} fief {f.fiefId} owner lord kingdom match");
                }
            }
        }

        private static void TestSaveLoadRoundTrip()
        {
            int startFief = CampaignWorldInitializer.SuggestStartingFief(_world, 4);
            CampaignState orig = CampaignWorldInitializer.CreateNewCampaign(
                _world, 4, startFief, "Sir Roland", "House Margrave", "#A63D2F", seed: 777);

            string saveDir = Path.Combine(Application.persistentDataPath, "SavesTest");
            var store = new CampaignSaveStore(saveDir);
            TestAssert.True(store.SaveSlot("roundtrip_slot", orig), "SaveSlot succeeded");
            TestAssert.True(store.SlotExists("roundtrip_slot"), "SlotExists");

            CampaignState loaded = store.LoadSlot("roundtrip_slot");
            TestAssert.NotNull(loaded, "LoadSlot returned state");
            TestAssert.Equal(orig.year, loaded.year, "year");
            TestAssert.Equal(orig.kingdoms.Count, loaded.kingdoms.Count, "kingdoms.Count");
            TestAssert.Equal(orig.fiefs.Count, loaded.fiefs.Count, "fiefs.Count");
            TestAssert.Equal(orig.lords.Count, loaded.lords.Count, "lords.Count");
            TestAssert.Equal(orig.wars.Count, loaded.wars.Count, "wars.Count");
            TestAssert.Equal(orig.tradeDeals.Count, loaded.tradeDeals.Count, "tradeDeals.Count");
            TestAssert.Equal(orig.playerLordId, loaded.playerLordId, "playerLordId");
            TestAssert.Equal(orig.GetPlayerLord().name, loaded.GetPlayerLord().name, "player.name");
            TestAssert.Equal(orig.GetPlayerLord().army.squads.Count, loaded.GetPlayerLord().army.squads.Count, "player.army.squads.Count");

            TestAssert.True(store.SaveAutosave(orig), "SaveAutosave");
            TestAssert.True(store.HasAutosave(), "HasAutosave");
            TestAssert.NotNull(store.LoadAutosave(), "LoadAutosave");
            TestAssert.True(store.DeleteSlot("roundtrip_slot"), "DeleteSlot");
            TestAssert.True(!store.SlotExists("roundtrip_slot"), "Slot deleted");
        }
    }
}
