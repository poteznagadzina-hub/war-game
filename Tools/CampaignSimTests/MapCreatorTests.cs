using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
using WarGame;

namespace CampaignSimTests
{
    internal static class MapCreatorTests
    {
        public static void Register(Action<string, Action> run)
        {
            run("MapCreator_StampAndEraseFeatures", TestStampAndEraseFeatures);
            run("MapCreator_UndoRedoAndHistoryCap", TestUndoRedoAndHistoryCap);
            run("MapCreator_CustomMapStore_RoundTripAndSchema", TestCustomMapStoreRoundTripAndSchema);
            run("MapCreator_Validation_SpawnsAndConnectivity", TestValidationSpawnsAndConnectivity);
        }

        private static void TestStampAndEraseFeatures()
        {
            var model = new MapEditorModel(42);
            TestAssert.Equal(0, model.Layout.Hills.Count, "blank hills");
            TestAssert.Equal(0, model.Layout.Forests.Count, "blank forests");
            TestAssert.Equal(0, model.Layout.Lakes.Count, "blank lakes");
            TestAssert.Equal(0, model.Layout.Roads.Count, "blank roads");
            TestAssert.Equal(0, model.Layout.Crossings.Count, "blank crossings");
            TestAssert.Equal(0, model.Layout.Decor.Count, "blank decor");

            model.SetHasRiver(true);
            TestAssert.True(model.Layout.HasRiver, "river enabled");
            TestAssert.True(model.Layout.RiverPath.Count >= 2, "river path populated");

            Vector2 hillPos = new Vector2(30f, 30f);
            Vector2 farHillPos = new Vector2(130f, 80f);
            Vector2 forestPos = new Vector2(32f, 32f);
            Vector2 lakePos = new Vector2(35f, 30f);
            Vector2 decorPos = new Vector2(30f, 34f);

            model.StampHill(hillPos, 8f, 0.9f);
            model.StampHill(farHillPos, 8f, 0.9f);
            model.StampForest(forestPos, 7f, pineOverride: true);
            model.StampLake(lakePos, 6f);
            model.PlaceDecor(decorPos, DecorKind.Rock, 0.3f);
            model.AddRoad(new[] { new Vector2(20f, 30f), new Vector2(45f, 30f) });
            model.AddRoad(new[] { new Vector2(110f, 60f), new Vector2(140f, 60f) });

            Vector2 riverPt = model.Layout.RiverPath[model.Layout.RiverPath.Count / 2];
            model.PlaceCrossing(riverPt, CrossingType.Bridge);

            TestAssert.Equal(2, model.Layout.Hills.Count, "2 hills stamped");
            TestAssert.Equal(1, model.Layout.Forests.Count, "1 forest stamped");
            TestAssert.True(model.Layout.Forests[0].pine, "pine forest flag");
            TestAssert.Equal(1, model.Layout.Lakes.Count, "1 lake stamped");
            TestAssert.Equal(1, model.Layout.Decor.Count, "1 decor placed");
            TestAssert.Equal(2, model.Layout.Roads.Count, "2 roads added");
            TestAssert.Equal(1, model.Layout.Crossings.Count, "1 crossing placed");

            // Evaluate confirms TerrainInfo matches stamped features
            TestAssert.Equal(TerrainType.River, model.Layout.Evaluate(lakePos).type, "lake evaluates as River/water");
            TestAssert.Equal(TerrainType.Bridge, model.Layout.Evaluate(riverPt).type, "crossing evaluates as Bridge");
            TestAssert.Equal(TerrainType.Hill, model.Layout.Evaluate(farHillPos).type, "far hill evaluates as Hill");

            // Erase around (32, 31) with radius 10 should clear near cluster and preserve distant hill & road
            bool erased = model.Erase(new Vector2(32f, 31f), 10f);
            TestAssert.True(erased, "erase reported removal");
            TestAssert.Equal(1, model.Layout.Hills.Count, "far hill preserved");
            TestAssert.True(Vector2.Distance(model.Layout.Hills[0].center, farHillPos) < 0.01f, "preserved hill is far hill");
            TestAssert.Equal(0, model.Layout.Forests.Count, "forest erased");
            TestAssert.Equal(0, model.Layout.Lakes.Count, "lake erased");
            TestAssert.Equal(0, model.Layout.Decor.Count, "decor erased");
            TestAssert.Equal(1, model.Layout.Roads.Count, "far road preserved");
            TestAssert.Equal(1, model.Layout.Crossings.Count, "far crossing preserved");

            // Verify erased lake point is no longer impassable
            TestAssert.True(!model.Layout.Evaluate(lakePos).impassable, "erased lake is passable again");
        }

        private static void TestUndoRedoAndHistoryCap()
        {
            var model = new MapEditorModel(100);
            TestAssert.True(!model.CanUndo, "initially cannot undo");
            TestAssert.True(!model.CanRedo, "initially cannot redo");

            model.SelectBiome(9); // Taiga
            model.StampHill(new Vector2(40f, 50f), 7f);
            model.StampLake(new Vector2(100f, 40f), 6f);
            Vector2 origPlayerSpawn = model.PlayerSpawnZone.center;
            model.MoveSpawnZone(true, new Vector2(35f, 60f));

            TestAssert.Equal(9, model.Layout.BiomeId, "biome Taiga");
            TestAssert.Equal(1, model.Layout.Hills.Count, "1 hill");
            TestAssert.Equal(1, model.Layout.Lakes.Count, "1 lake");
            TestAssert.Approx(35f, model.PlayerSpawnZone.center.x, 0.05f, "moved spawn x");

            // Undo spawn move
            TestAssert.True(model.Undo(), "undo spawn move");
            TestAssert.Approx(origPlayerSpawn.x, model.PlayerSpawnZone.center.x, 0.05f, "spawn x restored");
            TestAssert.Equal(1, model.Layout.Lakes.Count, "lake still present");

            // Undo lake
            TestAssert.True(model.Undo(), "undo lake");
            TestAssert.Equal(0, model.Layout.Lakes.Count, "lake undone");

            // Redo lake & spawn
            TestAssert.True(model.Redo(), "redo lake");
            TestAssert.Equal(1, model.Layout.Lakes.Count, "lake redone");
            TestAssert.True(model.CanRedo, "can redo spawn");

            // New edit clears redo stack
            model.PlaceDecor(new Vector2(50f, 50f), DecorKind.Tree);
            TestAssert.True(!model.CanRedo, "redo stack cleared after new edit");

            // Stroke batching records only 1 undo step
            int beforeStroke = model.UndoCount;
            model.BeginStroke();
            model.StampHill(new Vector2(60f, 20f), 5f);
            model.StampHill(new Vector2(70f, 20f), 5f);
            model.StampHill(new Vector2(80f, 20f), 5f);
            model.EndStroke();
            TestAssert.Equal(beforeStroke + 1, model.UndoCount, "batched stroke adds 1 snapshot");

            // Cap at 25 snapshots
            for (int i = 0; i < 35; i++)
                model.PlaceDecor(new Vector2(10f + i * 2f, 15f), DecorKind.Rock);
            TestAssert.Equal(MapEditorModel.MaxHistory, model.UndoCount, "undo cap enforced at 25");

            int undone = 0;
            while (model.Undo()) undone++;
            TestAssert.Equal(MapEditorModel.MaxHistory, undone, "can undo exactly MaxHistory times");
        }

        private static void TestCustomMapStoreRoundTripAndSchema()
        {
            AuditSerializable(typeof(CustomMapRecord), new HashSet<Type>(), "CustomMapRecord");

            string tempDir = Path.Combine(Application.persistentDataPath, "CustomMapStoreTest_" + Guid.NewGuid().ToString("N"));
            var store = new CustomMapStore(tempDir);

            try
            {
                var model = new MapEditorModel(777) { MapName = "Bridge at Oakhaven" };
                model.SelectBiome(6); // Temperate Forest
                model.SetHasRiver(true);
                model.StampHill(new Vector2(40f, 30f), 9f, 0.92f);
                model.StampForest(new Vector2(60f, 70f), 8f, pineOverride: true);
                model.StampLake(new Vector2(115f, 35f), 7f);
                model.AddRoad(new[] { new Vector2(20f, 50f), new Vector2(80f, 50f), new Vector2(140f, 50f) });
                Vector2 midRiver = model.Layout.RiverPath[model.Layout.RiverPath.Count / 2];
                model.PlaceCrossing(midRiver, CrossingType.Ford);
                model.PlaceDecor(new Vector2(45f, 55f), DecorKind.PineTree, 0.48f);
                model.MoveSpawnZone(true, new Vector2(26f, 44f));
                model.MoveSpawnZone(false, new Vector2(132f, 58f));

                CustomMapMetadata saved = store.SaveFromModel(model);
                TestAssert.NotNull(saved, "SaveFromModel returned metadata");
                TestAssert.Equal("Bridge at Oakhaven", saved.name, "saved name");
                TestAssert.Equal(6, saved.biomeId, "saved biomeId");
                TestAssert.True(!string.IsNullOrEmpty(saved.savedUtc), "savedUtc timestamp populated");

                List<CustomMapMetadata> listed = store.ListMaps();
                TestAssert.Equal(1, listed.Count, "ListMaps count == 1");
                TestAssert.Equal(saved.id, listed[0].id, "listed id matches");
                TestAssert.Equal("Bridge at Oakhaven", listed[0].name, "listed name matches");

                MapLayout loaded = store.LoadMap(saved.id, out Rect pSpawn, out Rect eSpawn, out CustomMapMetadata meta);
                TestAssert.NotNull(loaded, "LoadMap returned layout");
                TestAssert.NotNull(meta, "LoadMap returned metadata");
                TestAssert.Equal(6, loaded.BiomeId, "loaded biome");
                TestAssert.True(loaded.HasRiver, "loaded HasRiver");
                TestAssert.Equal(model.Layout.RiverPath.Count, loaded.RiverPath.Count, "river path count");
                TestAssert.Equal(1, loaded.Hills.Count, "hills round-trip");
                TestAssert.Approx(40f, loaded.Hills[0].center.x, 0.01f, "hill center x");
                TestAssert.Equal(1, loaded.Forests.Count, "forests round-trip");
                TestAssert.Equal(model.Layout.Forests[0].blobs.Length, loaded.Forests[0].blobs.Length, "forest blobs count");
                TestAssert.True(loaded.Forests[0].pine, "forest pine preserved");
                TestAssert.Equal(1, loaded.Lakes.Count, "lakes round-trip");
                TestAssert.Equal(1, loaded.Roads.Count, "roads round-trip");
                TestAssert.Equal(3, loaded.Roads[0].Length, "road point count");
                TestAssert.Equal(1, loaded.Crossings.Count, "crossings round-trip");
                TestAssert.Equal(CrossingType.Ford, loaded.Crossings[0].type, "crossing type Ford");
                TestAssert.Equal(1, loaded.Decor.Count, "decor round-trip");
                TestAssert.Equal(DecorKind.PineTree, loaded.Decor[0].kind, "decor kind PineTree");
                TestAssert.Approx(26f, pSpawn.center.x, 0.05f, "player spawn x");
                TestAssert.Approx(44f, pSpawn.center.y, 0.05f, "player spawn y");
                TestAssert.Approx(132f, eSpawn.center.x, 0.05f, "enemy spawn x");
                TestAssert.Approx(58f, eSpawn.center.y, 0.05f, "enemy spawn y");
                TestAssert.Equal(TerrainType.Ford, loaded.Evaluate(midRiver).type, "loaded Ford evaluates cleanly");
                TestAssert.Equal(TerrainType.River, loaded.Evaluate(new Vector2(115f, 35f)).type, "loaded Lake evaluates cleanly");

                TestAssert.True(store.DeleteMap(saved.id), "DeleteMap returned true");
                TestAssert.Equal(0, store.ListMaps().Count, "ListMaps empty after delete");
            }
            finally
            {
                try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true); } catch { }
            }
        }

        private static void TestValidationSpawnsAndConnectivity()
        {
            var model = new MapEditorModel(55);
            TestAssert.True(model.Validate(out string okReason), $"blank map should pass: {okReason}");

            // Overlapping spawns must fail
            model.MoveSpawnZone(true, new Vector2(75f, 50f));
            model.MoveSpawnZone(false, new Vector2(85f, 50f));
            TestAssert.True(!model.Validate(out string overlapReason), "overlapping spawns must fail");
            TestAssert.True(!string.IsNullOrEmpty(overlapReason) && overlapReason.ToLowerInvariant().Contains("overlap"),
                $"expected overlap reason, got '{overlapReason}'");

            // Reset to non-overlapping spawns and submerge player spawn in lakes
            model.ResetToBlank(55);
            model.StampLake(model.PlayerSpawnZone.center, 18f);
            TestAssert.True(!model.Validate(out string blockedReason), "blocked player spawn must fail");
            TestAssert.True(!string.IsNullOrEmpty(blockedReason) && blockedReason.ToLowerInvariant().Contains("blocked"),
                $"expected blocked reason, got '{blockedReason}'");

            // Unbridged full-height river disconnects west & east spawns
            model.ResetToBlank(55);
            model.SetHasRiver(true);
            TestAssert.True(!model.Validate(out string disconnectedReason), "unbridged river must disconnect spawns");
            TestAssert.True(!string.IsNullOrEmpty(disconnectedReason) && disconnectedReason.ToLowerInvariant().Contains("unreachable"),
                $"expected unreachable reason, got '{disconnectedReason}'");

            // Adding a Bridge crossing across the river restores connectivity
            Vector2 midRiver = model.Layout.RiverPath[model.Layout.RiverPath.Count / 2];
            model.PlaceCrossing(midRiver, CrossingType.Bridge);
            TestAssert.True(model.Validate(out string bridgedReason), $"bridged river should pass: {bridgedReason}");
        }

        private static void AuditSerializable(Type t, HashSet<Type> visited, string path)
        {
            if (t == null || t.IsPrimitive || t.IsEnum || t == typeof(string)) return;
            if (t.IsArray)
            {
                Type elem = t.GetElementType();
                TestAssert.True(elem != null && !elem.IsArray, $"Jagged array unsupported at {path}");
                AuditSerializable(elem, visited, path + "[]");
                return;
            }
            if (t.IsGenericType)
            {
                Type def = t.GetGenericTypeDefinition();
                TestAssert.True(def != typeof(Dictionary<,>), $"Dictionary unsupported at {path}");
                if (def == typeof(List<>))
                {
                    Type elem = t.GetGenericArguments()[0];
                    TestAssert.True(!elem.IsArray && !(elem.IsGenericType && elem.GetGenericTypeDefinition() == typeof(List<>)),
                        $"Nested List/Array unsupported at {path}");
                    AuditSerializable(elem, visited, path + "<>");
                    return;
                }
            }
            if (!visited.Add(t)) return;
            TestAssert.True(Attribute.IsDefined(t, typeof(SerializableAttribute)), $"Missing [Serializable] on {t.FullName} at {path}");
            foreach (FieldInfo fi in t.GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                if (fi.IsInitOnly || fi.IsLiteral || Attribute.IsDefined(fi, typeof(NonSerializedAttribute))) continue;
                AuditSerializable(fi.FieldType, visited, path + "." + fi.Name);
            }
        }
    }
}
