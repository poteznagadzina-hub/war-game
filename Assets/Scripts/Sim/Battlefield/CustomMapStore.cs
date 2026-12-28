using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace WarGame
{
    [Serializable]
    public class CustomMapMetadata
    {
        public string id;
        public string name;
        public int biomeId = -1;
        public string savedUtc;
        public bool hasRiver;
        public Vector2 playerSpawnCenter;
        public Vector2 enemySpawnCenter;
        public Vector2 spawnSize = new Vector2(22f, 28f);
    }

    [Serializable]
    public class CrossingDto
    {
        public CrossingType type;
        public Vector2 center, halfExtents;
        public float angleRad, cosA, sinA;
        public string name;
    }

    [Serializable]
    public class LakeDto
    {
        public Vector2 center;
        public float rx, ry, rotation, cosRot, sinRot;
        public string name;
    }

    [Serializable]
    public class SeaBodyDto
    {
        public SeaKind kind;
        public float shoreBaseY, a1, f1, p1, a2, f2, p2;
        public Vector2 center, labelPos;
        public float rx, ry, rotation, cosRot, sinRot;
        public string name;
    }

    [Serializable]
    public class HillDto
    {
        public Vector2 center;
        public float rx, ry, rotation, cosRot, sinRot, height;
        public string name;
    }

    [Serializable]
    public class ForestDto
    {
        public Vector2 center;
        public float radius;
        public List<Vector3> blobs = new List<Vector3>();
        public bool pine;
        public string name;
    }

    [Serializable]
    public class FieldPlotDto
    {
        public Vector2 center, size;
        public float angle, cosA, sinA, furrowFreq;
        public int tint;
        public bool furrowAlong;
    }

    [Serializable]
    public class DecorDto
    {
        public Vector2 pos;
        public float radius, phase;
        public DecorKind kind;
        public bool dark;
    }

    [Serializable]
    public class RiverParamsDto
    {
        public float a1, f1, p1, a2, f2, p2, widthPhase, baseHalfWidth;
    }

    [Serializable] public class RoadPolyDto { public List<Vector2> points = new List<Vector2>(); }
    [Serializable] public class RiverPathDto { public List<Vector2> points = new List<Vector2>(); }
    [Serializable] public class FloatListDto { public List<float> values = new List<float>(); }

    [Serializable]
    public class MapLayoutDto
    {
        public float worldWidth = BattlefieldConstants.MapWidth;
        public float worldHeight = BattlefieldConstants.MapHeight;
        public int seed;
        public MapArchetype archetype = MapArchetype.RiverCrossing;
        public bool isTrueRandom = true;
        public bool hasRiver;
        public float riverBaseX = BattlefieldConstants.MapWidth * 0.5f;
        public string title, terrainSubtitle, riverName;
        public RiverParamsDto river = new RiverParamsDto();
        public float targetForestDensity = -1f;
        public int biomeId = -1;
        public float pineRatio = 0.45f;
        public float forestBiasX, forestBiasY;

        public float noiseElevScale, noiseElevFreq = 0.032f, noiseElevThreshold = 0.56f;
        public Vector2 noiseElevOffset;
        public float elevTiltX, elevTiltY;

        public float noiseForestDensity, noiseForestFreq = 0.052f, noiseForestThreshold = 0.62f;
        public Vector2 noiseForestOffset;

        public List<CrossingDto> crossings = new List<CrossingDto>();
        public List<RoadPolyDto> roads = new List<RoadPolyDto>();
        public List<Vector2> riverPath = new List<Vector2>();
        public List<float> riverWidths = new List<float>();
        public List<RiverPathDto> tributaryPaths = new List<RiverPathDto>();
        public List<FloatListDto> tributaryWidths = new List<FloatListDto>();
        public List<LakeDto> lakes = new List<LakeDto>();
        public SeaBodyDto sea = new SeaBodyDto();
        public List<HillDto> hills = new List<HillDto>();
        public List<ForestDto> forests = new List<ForestDto>();
        public List<FieldPlotDto> fields = new List<FieldPlotDto>();
        public List<DecorDto> decor = new List<DecorDto>();

        public Vector2 westOverlook, eastOverlook;
    }

    [Serializable]
    public class CustomMapRecord
    {
        public CustomMapMetadata metadata = new CustomMapMetadata();
        public MapLayoutDto layout = new MapLayoutDto();
    }

    /// <summary>
    /// Manages persistent JSON saving, loading, listing, and deletion of player-created
    /// tactical battle maps. Stores one flat JsonUtility-compatible JSON file per map.
    /// Pure C# (UnityEngineShim-compatible) with injectable directory for headless tests.
    /// </summary>
    public class CustomMapStore
    {
        private readonly string _directory;
        public string DirectoryPath => _directory;

        public CustomMapStore(string customDirectory = null)
        {
            _directory = string.IsNullOrEmpty(customDirectory)
                ? Path.Combine(Application.persistentDataPath, "CustomMaps")
                : customDirectory;
        }

        public CustomMapMetadata SaveMap(CustomMapRecord record)
        {
            if (record == null) return null;
            if (record.metadata == null) record.metadata = new CustomMapMetadata();
            if (record.layout == null) record.layout = new MapLayoutDto();

            record.metadata.id = SanitizeId(string.IsNullOrWhiteSpace(record.metadata.id)
                ? Guid.NewGuid().ToString("N")
                : record.metadata.id);
            if (string.IsNullOrWhiteSpace(record.metadata.name))
                record.metadata.name = "Custom Battlefield";
            if (record.metadata.spawnSize.x <= 0.1f || record.metadata.spawnSize.y <= 0.1f)
                record.metadata.spawnSize = MapEditorModel.DefaultSpawnSize;

            record.metadata.biomeId = record.layout.biomeId;
            record.metadata.hasRiver = record.layout.hasRiver;
            record.metadata.savedUtc = DateTime.UtcNow.ToString("o");
            record.layout.title = record.metadata.name;

            try
            {
                if (!Directory.Exists(_directory)) Directory.CreateDirectory(_directory);
                File.WriteAllText(GetMapFilePath(record.metadata.id), JsonUtility.ToJson(record, true));
                return CloneMetadata(record.metadata);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[WarGame] Failed to save custom map '{record.metadata.name}': {ex.Message}");
                return null;
            }
        }

        public CustomMapMetadata SaveFromModel(MapEditorModel model)
        {
            if (model == null || model.Layout == null) return null;
            if (string.IsNullOrWhiteSpace(model.MapId)) model.MapId = Guid.NewGuid().ToString("N");

            var record = new CustomMapRecord
            {
                metadata = new CustomMapMetadata
                {
                    id = model.MapId,
                    name = string.IsNullOrWhiteSpace(model.MapName) ? "Custom Battlefield" : model.MapName.Trim(),
                    biomeId = model.Layout.BiomeId,
                    hasRiver = model.Layout.HasRiver,
                    playerSpawnCenter = model.PlayerSpawnZone.center,
                    enemySpawnCenter = model.EnemySpawnZone.center,
                    spawnSize = new Vector2(model.PlayerSpawnZone.width, model.PlayerSpawnZone.height)
                },
                layout = ToDto(model.Layout)
            };

            CustomMapMetadata saved = SaveMap(record);
            if (saved != null) { model.MapId = saved.id; model.MapName = saved.name; }
            return saved;
        }

        public MapLayout LoadMap(string id, out Rect playerSpawn, out Rect enemySpawn, out CustomMapMetadata meta)
        {
            playerSpawn = MapEditorModel.CreateSpawnRect(MapEditorModel.DefaultPlayerSpawnCenter, MapEditorModel.DefaultSpawnSize);
            enemySpawn = MapEditorModel.CreateSpawnRect(MapEditorModel.DefaultEnemySpawnCenter, MapEditorModel.DefaultSpawnSize);
            meta = null;
            if (string.IsNullOrWhiteSpace(id)) return null;

            try
            {
                string path = GetMapFilePath(SanitizeId(id));
                if (!File.Exists(path)) return null;
                string json = File.ReadAllText(path);
                if (string.IsNullOrEmpty(json)) return null;

                CustomMapRecord record = JsonUtility.FromJson<CustomMapRecord>(json);
                if (record == null || record.layout == null) return null;

                meta = record.metadata ?? new CustomMapMetadata { id = SanitizeId(id), name = record.layout.title };
                if (meta.spawnSize.x <= 0.1f || meta.spawnSize.y <= 0.1f) meta.spawnSize = MapEditorModel.DefaultSpawnSize;

                playerSpawn = MapEditorModel.CreateSpawnRect(meta.playerSpawnCenter, meta.spawnSize);
                enemySpawn = MapEditorModel.CreateSpawnRect(meta.enemySpawnCenter, meta.spawnSize);

                MapLayout hydrated = FromDto(record.layout);
                if (string.IsNullOrEmpty(hydrated.Title)) hydrated.Title = meta.name;
                return hydrated;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[WarGame] Failed to load custom map '{id}': {ex.Message}");
                return null;
            }
        }

        public List<CustomMapMetadata> ListMaps()
        {
            var results = new List<CustomMapMetadata>();
            try
            {
                if (!Directory.Exists(_directory)) return results;
                string[] files = Directory.GetFiles(_directory, "*.json");
                for (int i = 0; i < files.Length; i++)
                {
                    try
                    {
                        string json = File.ReadAllText(files[i]);
                        if (string.IsNullOrEmpty(json)) continue;
                        CustomMapRecord record = JsonUtility.FromJson<CustomMapRecord>(json);
                        if (record == null || record.metadata == null) continue;
                        if (string.IsNullOrWhiteSpace(record.metadata.id))
                            record.metadata.id = Path.GetFileNameWithoutExtension(files[i]);
                        if (string.IsNullOrWhiteSpace(record.metadata.name))
                            record.metadata.name = record.metadata.id;
                        results.Add(CloneMetadata(record.metadata));
                    }
                    catch (Exception ex)
                    {
                        Debug.LogWarning($"[WarGame] Skipping corrupt custom map '{files[i]}': {ex.Message}");
                    }
                }
                results.Sort((a, b) => string.Compare(b.savedUtc ?? string.Empty, a.savedUtc ?? string.Empty, StringComparison.Ordinal));
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[WarGame] Failed to list custom maps: {ex.Message}");
            }
            return results;
        }

        public bool DeleteMap(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return false;
            try
            {
                string path = GetMapFilePath(SanitizeId(id));
                if (!File.Exists(path)) return false;
                File.Delete(path);
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[WarGame] Failed to delete custom map '{id}': {ex.Message}");
                return false;
            }
        }

        public static MapLayout CloneLayout(MapLayout src) => src == null ? null : FromDto(ToDto(src));

        public static MapLayoutDto ToDto(MapLayout layout)
        {
            var dto = new MapLayoutDto();
            if (layout == null) return dto;

            dto.worldWidth = layout.WorldWidth > 0f ? layout.WorldWidth : BattlefieldConstants.MapWidth;
            dto.worldHeight = layout.WorldHeight > 0f ? layout.WorldHeight : BattlefieldConstants.MapHeight;
            dto.seed = layout.Seed; dto.archetype = layout.Archetype; dto.isTrueRandom = layout.IsTrueRandom;
            dto.hasRiver = layout.HasRiver; dto.riverBaseX = layout.RiverBaseX;
            dto.title = layout.Title; dto.terrainSubtitle = layout.TerrainSubtitle; dto.riverName = layout.RiverName;
            dto.river = new RiverParamsDto
            {
                a1 = layout.River.a1, f1 = layout.River.f1, p1 = layout.River.p1,
                a2 = layout.River.a2, f2 = layout.River.f2, p2 = layout.River.p2,
                widthPhase = layout.River.widthPhase, baseHalfWidth = layout.River.baseHalfWidth
            };
            dto.targetForestDensity = layout.TargetForestDensity; dto.biomeId = layout.BiomeId;
            dto.pineRatio = layout.PineRatio; dto.forestBiasX = layout.ForestBiasX; dto.forestBiasY = layout.ForestBiasY;
            dto.noiseElevScale = layout.NoiseElevScale; dto.noiseElevFreq = layout.NoiseElevFreq;
            dto.noiseElevThreshold = layout.NoiseElevThreshold; dto.noiseElevOffset = layout.NoiseElevOffset;
            dto.elevTiltX = layout.ElevTiltX; dto.elevTiltY = layout.ElevTiltY;
            dto.noiseForestDensity = layout.NoiseForestDensity; dto.noiseForestFreq = layout.NoiseForestFreq;
            dto.noiseForestThreshold = layout.NoiseForestThreshold; dto.noiseForestOffset = layout.NoiseForestOffset;
            dto.westOverlook = layout.WestOverlook; dto.eastOverlook = layout.EastOverlook;

            if (layout.Crossings != null)
                foreach (var c in layout.Crossings)
                    dto.crossings.Add(new CrossingDto { type = c.type, center = c.center, halfExtents = c.halfExtents, angleRad = c.angleRad, cosA = c.cosA, sinA = c.sinA, name = c.name });

            if (layout.Roads != null)
                foreach (var poly in layout.Roads)
                {
                    if (poly == null || poly.Length < 2) continue;
                    var rDto = new RoadPolyDto(); rDto.points.AddRange(poly); dto.roads.Add(rDto);
                }

            if (layout.RiverPath != null) dto.riverPath.AddRange(layout.RiverPath);
            if (layout.RiverWidths != null) dto.riverWidths.AddRange(layout.RiverWidths);
            if (layout.TributaryPaths != null)
                foreach (var tp in layout.TributaryPaths)
                    if (tp != null) { var tpDto = new RiverPathDto(); tpDto.points.AddRange(tp); dto.tributaryPaths.Add(tpDto); }
            if (layout.TributaryWidths != null)
                foreach (var tw in layout.TributaryWidths)
                    if (tw != null) { var twDto = new FloatListDto(); twDto.values.AddRange(tw); dto.tributaryWidths.Add(twDto); }

            if (layout.Lakes != null)
                foreach (var l in layout.Lakes)
                    dto.lakes.Add(new LakeDto { center = l.center, rx = l.rx, ry = l.ry, rotation = l.rotation, cosRot = l.cosRot, sinRot = l.sinRot, name = l.name });

            SeaBody s = layout.Sea;
            dto.sea = new SeaBodyDto
            {
                kind = s.kind, shoreBaseY = s.shoreBaseY, a1 = s.a1, f1 = s.f1, p1 = s.p1, a2 = s.a2, f2 = s.f2, p2 = s.p2,
                center = s.center, rx = s.rx, ry = s.ry, rotation = s.rotation, cosRot = s.cosRot, sinRot = s.sinRot, labelPos = s.labelPos, name = s.name
            };

            if (layout.Hills != null)
                foreach (var h in layout.Hills)
                    dto.hills.Add(new HillDto { center = h.center, rx = h.rx, ry = h.ry, rotation = h.rotation, cosRot = h.cosRot, sinRot = h.sinRot, height = h.height, name = h.name });

            if (layout.Forests != null)
                foreach (var f in layout.Forests)
                {
                    var fDto = new ForestDto { center = f.center, radius = f.radius, pine = f.pine, name = f.name };
                    if (f.blobs != null) fDto.blobs.AddRange(f.blobs);
                    dto.forests.Add(fDto);
                }

            if (layout.Fields != null)
                foreach (var fp in layout.Fields)
                    dto.fields.Add(new FieldPlotDto { center = fp.center, size = fp.size, angle = fp.angle, cosA = fp.cosA, sinA = fp.sinA, tint = fp.tint, furrowFreq = fp.furrowFreq, furrowAlong = fp.furrowAlong });

            if (layout.Decor != null)
                foreach (var d in layout.Decor)
                    dto.decor.Add(new DecorDto { pos = d.pos, radius = d.radius, kind = d.kind, phase = d.phase, dark = d.dark });

            return dto;
        }

        public static MapLayout FromDto(MapLayoutDto dto)
        {
            var layout = new MapLayout();
            if (dto == null)
            {
                layout.WorldWidth = BattlefieldConstants.MapWidth;
                layout.WorldHeight = BattlefieldConstants.MapHeight;
                layout.Noise = new SeededNoise(1001);
                return layout;
            }

            layout.WorldWidth = dto.worldWidth > 0f ? dto.worldWidth : BattlefieldConstants.MapWidth;
            layout.WorldHeight = dto.worldHeight > 0f ? dto.worldHeight : BattlefieldConstants.MapHeight;
            layout.Seed = dto.seed; layout.Archetype = dto.archetype; layout.IsTrueRandom = dto.isTrueRandom;
            layout.HasRiver = dto.hasRiver; layout.RiverBaseX = dto.riverBaseX;
            layout.Title = dto.title; layout.TerrainSubtitle = dto.terrainSubtitle; layout.RiverName = dto.riverName;
            if (dto.river != null)
                layout.River = new RiverParams
                {
                    a1 = dto.river.a1, f1 = dto.river.f1, p1 = dto.river.p1,
                    a2 = dto.river.a2, f2 = dto.river.f2, p2 = dto.river.p2,
                    widthPhase = dto.river.widthPhase, baseHalfWidth = dto.river.baseHalfWidth
                };
            layout.TargetForestDensity = dto.targetForestDensity; layout.BiomeId = dto.biomeId;
            layout.PineRatio = dto.pineRatio; layout.ForestBiasX = dto.forestBiasX; layout.ForestBiasY = dto.forestBiasY;
            layout.NoiseElevScale = dto.noiseElevScale; layout.NoiseElevFreq = dto.noiseElevFreq;
            layout.NoiseElevThreshold = dto.noiseElevThreshold; layout.NoiseElevOffset = dto.noiseElevOffset;
            layout.ElevTiltX = dto.elevTiltX; layout.ElevTiltY = dto.elevTiltY;
            layout.NoiseForestDensity = dto.noiseForestDensity; layout.NoiseForestFreq = dto.noiseForestFreq;
            layout.NoiseForestThreshold = dto.noiseForestThreshold; layout.NoiseForestOffset = dto.noiseForestOffset;
            layout.WestOverlook = dto.westOverlook; layout.EastOverlook = dto.eastOverlook;

            if (dto.crossings != null)
                foreach (var c in dto.crossings)
                    if (c != null) layout.Crossings.Add(new Crossing { type = c.type, center = c.center, halfExtents = c.halfExtents, angleRad = c.angleRad, cosA = c.cosA, sinA = c.sinA, name = c.name });
            if (dto.roads != null)
                foreach (var r in dto.roads)
                    if (r?.points != null && r.points.Count >= 2) layout.Roads.Add(r.points.ToArray());
            if (dto.riverPath != null) layout.RiverPath.AddRange(dto.riverPath);
            if (dto.riverWidths != null) layout.RiverWidths.AddRange(dto.riverWidths);
            if (dto.tributaryPaths != null)
                foreach (var tp in dto.tributaryPaths)
                    if (tp?.points != null) layout.TributaryPaths.Add(new List<Vector2>(tp.points));
            if (dto.tributaryWidths != null)
                foreach (var tw in dto.tributaryWidths)
                    if (tw?.values != null) layout.TributaryWidths.Add(new List<float>(tw.values));
            if (dto.lakes != null)
                foreach (var l in dto.lakes)
                    if (l != null) layout.Lakes.Add(new Lake { center = l.center, rx = l.rx, ry = l.ry, rotation = l.rotation, cosRot = l.cosRot, sinRot = l.sinRot, name = l.name });
            if (dto.sea != null)
                layout.Sea = new SeaBody
                {
                    kind = dto.sea.kind, shoreBaseY = dto.sea.shoreBaseY, a1 = dto.sea.a1, f1 = dto.sea.f1, p1 = dto.sea.p1, a2 = dto.sea.a2, f2 = dto.sea.f2, p2 = dto.sea.p2,
                    center = dto.sea.center, rx = dto.sea.rx, ry = dto.sea.ry, rotation = dto.sea.rotation, cosRot = dto.sea.cosRot, sinRot = dto.sea.sinRot, labelPos = dto.sea.labelPos, name = dto.sea.name
                };
            if (dto.hills != null)
                foreach (var h in dto.hills)
                    if (h != null) layout.Hills.Add(new Hill { center = h.center, rx = h.rx, ry = h.ry, rotation = h.rotation, cosRot = h.cosRot, sinRot = h.sinRot, height = h.height, name = h.name });
            if (dto.forests != null)
                foreach (var f in dto.forests)
                    if (f != null) layout.Forests.Add(new Forest { center = f.center, radius = f.radius, blobs = f.blobs != null ? f.blobs.ToArray() : new Vector3[0], pine = f.pine, name = f.name });
            if (dto.fields != null)
                foreach (var fp in dto.fields)
                    if (fp != null) layout.Fields.Add(new FieldPlot { center = fp.center, size = fp.size, angle = fp.angle, cosA = fp.cosA, sinA = fp.sinA, tint = fp.tint, furrowFreq = fp.furrowFreq, furrowAlong = fp.furrowAlong });
            if (dto.decor != null)
                foreach (var d in dto.decor)
                    if (d != null) layout.Decor.Add(new Decor { pos = d.pos, radius = d.radius, kind = d.kind, phase = d.phase, dark = d.dark });

            layout.Noise = new SeededNoise(layout.Seed);
            layout.BuildRoadAccelerator();
            layout.BuildRiverAccelerator();
            return layout;
        }

        private string GetMapFilePath(string safeId) => Path.Combine(_directory, safeId + ".json");

        private static string SanitizeId(string id)
        {
            char[] invalid = Path.GetInvalidFileNameChars();
            char[] chars = id.Trim().ToCharArray();
            for (int i = 0; i < chars.Length; i++)
                if (Array.IndexOf(invalid, chars[i]) >= 0 || chars[i] == '.' || chars[i] == '/' || chars[i] == '\\')
                    chars[i] = '_';
            string clean = new string(chars);
            return string.IsNullOrEmpty(clean) ? Guid.NewGuid().ToString("N") : clean;
        }

        private static CustomMapMetadata CloneMetadata(CustomMapMetadata src) => new CustomMapMetadata
        {
            id = src.id, name = src.name, biomeId = src.biomeId, savedUtc = src.savedUtc,
            hasRiver = src.hasRiver, playerSpawnCenter = src.playerSpawnCenter,
            enemySpawnCenter = src.enemySpawnCenter, spawnSize = src.spawnSize
        };
    }
}
