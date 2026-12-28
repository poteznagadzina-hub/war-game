using System;
using System.Collections.Generic;
using UnityEngine;

namespace WarGame
{
    public enum MapEditorTool
    {
        SelectBiome, StampHill, StampForest, StampLake, DrawRoad,
        PlaceCrossing, PlaceDecor, MovePlayerSpawn, MoveEnemySpawn, Erase
    }

    public struct BiomeEntry
    {
        public int Id;
        public string Name;
        public float DefaultPineRatio;
        public BiomeEntry(int id, string name, float pineRatio) { Id = id; Name = name; DefaultPineRatio = pineRatio; }
    }

    /// <summary>
    /// Pure C# tactical battlefield authoring model wrapping a live MapLayout.
    /// Supports stamping terrain features, drawing roads, placing crossings/decor,
    /// moveable spawn zones, biome/river toggles, radius erasing, snapshot Undo/Redo (cap 25),
    /// and pure passability/connectivity validation.
    /// </summary>
    public class MapEditorModel
    {
        public const int MaxHistory = 25;
        public const float MinBrushRadius = 2f;
        public const float MaxBrushRadius = 18f;

        public static readonly Vector2 DefaultSpawnSize = new Vector2(22f, 28f);
        public static readonly Vector2 DefaultPlayerSpawnCenter = new Vector2(24f, BattlefieldConstants.MapHeight * 0.5f);
        public static readonly Vector2 DefaultEnemySpawnCenter = new Vector2(BattlefieldConstants.MapWidth - 24f, BattlefieldConstants.MapHeight * 0.5f);

        public static readonly BiomeEntry[] BiomeCatalog =
        {
            new BiomeEntry(-1, "Classic Parchment", 0.45f), new BiomeEntry(0, "Coastal Waters", 0.40f),
            new BiomeEntry(1, "Hot Desert", 0.15f),         new BiomeEntry(2, "Cold Desert", 0.25f),
            new BiomeEntry(3, "Savanna", 0.10f),            new BiomeEntry(4, "Grassland", 0.30f),
            new BiomeEntry(5, "Tropical Seasonal Forest", 0.15f), new BiomeEntry(6, "Temperate Forest", 0.35f),
            new BiomeEntry(7, "Tropical Rainforest", 0.10f), new BiomeEntry(8, "Temperate Rainforest", 0.55f),
            new BiomeEntry(9, "Taiga", 0.90f),              new BiomeEntry(10, "Tundra", 0.70f),
            new BiomeEntry(11, "Glacier", 0.85f),           new BiomeEntry(12, "Wetland", 0.30f)
        };

        private sealed class EditorSnapshot
        {
            public MapLayoutDto LayoutDto;
            public Rect PlayerSpawn, EnemySpawn;
            public string MapName;
        }

        private readonly List<EditorSnapshot> _undoStack = new List<EditorSnapshot>();
        private readonly List<EditorSnapshot> _redoStack = new List<EditorSnapshot>();
        private readonly List<Vector2> _activeRoadStroke = new List<Vector2>();
        private bool _inStroke;
        private int _stampCounter;

        public MapLayout Layout { get; private set; }
        public string MapId { get; set; }
        public string MapName { get; set; } = "Custom Battlefield";
        public float BrushRadius { get; private set; } = 7f;
        public Rect PlayerSpawnZone { get; private set; }
        public Rect EnemySpawnZone { get; private set; }
        public CrossingType ActiveCrossingType { get; set; } = CrossingType.Bridge;
        public DecorKind ActiveDecorKind { get; set; } = DecorKind.Tree;
        public bool ForestIsPine { get; set; }

        public bool CanUndo => _undoStack.Count > 0;
        public bool CanRedo => _redoStack.Count > 0;
        public int UndoCount => _undoStack.Count;
        public int RedoCount => _redoStack.Count;
        public IReadOnlyList<Vector2> ActiveRoadStroke => _activeRoadStroke;

        public MapEditorModel(int initialSeed = 1001) => ResetToBlank(initialSeed, "Custom Battlefield", recordUndo: false);
        public void SetBrushRadius(float radius) => BrushRadius = Mathf.Clamp(radius, MinBrushRadius, MaxBrushRadius);
        public void BeginStroke() { if (_inStroke) return; PushUndoSnapshot(); _inStroke = true; }
        public void EndStroke() => _inStroke = false;

        public void ResetToBlank(int seed = 1001, string name = "Custom Battlefield", bool recordUndo = true)
        {
            if (recordUndo) RecordUndoIfNeeded();
            MapName = string.IsNullOrWhiteSpace(name) ? "Custom Battlefield" : name.Trim();
            if (!recordUndo)
            {
                MapId = Guid.NewGuid().ToString("N");
                _undoStack.Clear();
                _redoStack.Clear();
            }

            Layout = new MapLayout
            {
                WorldWidth = BattlefieldConstants.MapWidth, WorldHeight = BattlefieldConstants.MapHeight,
                Seed = seed, Archetype = MapArchetype.OpenSteppe, IsTrueRandom = false,
                HasRiver = false, RiverBaseX = BattlefieldConstants.MapWidth * 0.5f,
                Title = MapName, TerrainSubtitle = "Custom Open Field", RiverName = "Custom River",
                BiomeId = -1, PineRatio = 0.45f, TargetForestDensity = -1f, Noise = new SeededNoise(seed)
            };
            Layout.BuildRoadAccelerator();
            Layout.BuildRiverAccelerator();
            PlayerSpawnZone = CreateSpawnRect(DefaultPlayerSpawnCenter, DefaultSpawnSize);
            EnemySpawnZone = CreateSpawnRect(DefaultEnemySpawnCenter, DefaultSpawnSize);
            SyncOverlooks();
            _activeRoadStroke.Clear();
        }

        public void GenerateBase(int seed, MapGenerationConfig config = null)
        {
            RecordUndoIfNeeded();
            MapLayout generated = BattlefieldGenerator.Generate(seed, config);
            if (generated == null) return;
            if (generated.WorldWidth <= 0f) generated.WorldWidth = BattlefieldConstants.MapWidth;
            if (generated.WorldHeight <= 0f) generated.WorldHeight = BattlefieldConstants.MapHeight;
            if (generated.Noise == null) generated.Noise = new SeededNoise(generated.Seed);
            if (!string.IsNullOrWhiteSpace(MapName)) generated.Title = MapName;
            generated.BuildRoadAccelerator();
            generated.BuildRiverAccelerator();
            Layout = generated;
            PlayerSpawnZone = CreateSpawnRect(DefaultPlayerSpawnCenter, DefaultSpawnSize);
            EnemySpawnZone = CreateSpawnRect(DefaultEnemySpawnCenter, DefaultSpawnSize);
            SyncOverlooks();
            _activeRoadStroke.Clear();
        }

        public void LoadFrom(MapLayout layout, Rect playerSpawn, Rect enemySpawn, CustomMapMetadata meta)
        {
            if (layout == null) return;
            Layout = CustomMapStore.CloneLayout(layout);
            MapId = meta != null && !string.IsNullOrWhiteSpace(meta.id) ? meta.id : Guid.NewGuid().ToString("N");
            MapName = meta != null && !string.IsNullOrWhiteSpace(meta.name) ? meta.name : (layout.Title ?? "Custom Battlefield");
            Layout.Title = MapName;

            Vector2 size = new Vector2(
                playerSpawn.width > 0.1f ? playerSpawn.width : DefaultSpawnSize.x,
                playerSpawn.height > 0.1f ? playerSpawn.height : DefaultSpawnSize.y);
            PlayerSpawnZone = CreateSpawnRect(ClampSpawnCenter(playerSpawn.center, size), size);
            EnemySpawnZone = CreateSpawnRect(ClampSpawnCenter(enemySpawn.center, size), size);
            SyncOverlooks();
            _undoStack.Clear(); _redoStack.Clear(); _activeRoadStroke.Clear(); _inStroke = false;
        }

        public void SelectBiome(int biomeId)
        {
            RecordUndoIfNeeded();
            BiomeEntry entry = GetBiomeEntry(biomeId);
            Layout.BiomeId = entry.Id;
            Layout.PineRatio = entry.DefaultPineRatio;
            Layout.TerrainSubtitle = entry.Id >= 0 ? $"Custom Field \u2014 {entry.Name}" : "Custom Open Field";
        }

        public void SetHasRiver(bool enabled)
        {
            if (Layout.HasRiver == enabled) return;
            RecordUndoIfNeeded();
            Layout.HasRiver = enabled;
            if (enabled)
            {
                if (Layout.RiverPath == null) Layout.RiverPath = new List<Vector2>();
                if (Layout.RiverWidths == null) Layout.RiverWidths = new List<float>();
                if (Layout.RiverPath.Count < 2)
                {
                    Layout.RiverPath.Clear(); Layout.RiverWidths.Clear();
                    Layout.RiverBaseX = BattlefieldConstants.MapWidth * 0.5f;
                    Layout.RiverName = string.IsNullOrEmpty(Layout.RiverName) ? "Custom River" : Layout.RiverName;
                    Layout.River = new RiverParams { a1 = 6.5f, f1 = 0.055f, p1 = 0.4f, a2 = 3.0f, f2 = 0.11f, p2 = 1.2f, widthPhase = 0.5f, baseHalfWidth = 2.8f };
                    const int steps = 40;
                    for (int i = 0; i <= steps; i++)
                    {
                        float y = Mathf.Lerp(MapLayout.SheetMinY, MapLayout.SheetMaxY, (float)i / steps);
                        Layout.RiverPath.Add(new Vector2(Layout.RiverCenterX(y), y));
                        Layout.RiverWidths.Add(Layout.RiverHalfWidth(y));
                    }
                }
            }
            else
            {
                Layout.RiverPath.Clear(); Layout.RiverWidths.Clear();
                Layout.TributaryPaths.Clear(); Layout.TributaryWidths.Clear();
                Layout.RiverSegments.Clear();
            }
            Layout.BuildRiverAccelerator();
        }

        public void StampHill(Vector2 pos, float? radiusOverride = null, float height = 0.85f)
        {
            RecordUndoIfNeeded();
            float r = Mathf.Clamp(radiusOverride ?? BrushRadius, MinBrushRadius, MaxBrushRadius);
            float rot = (_stampCounter++ * 0.73f) % Mathf.PI;
            Layout.Hills.Add(new Hill
            {
                center = ClampToPlayfield(pos, 1.5f), rx = r, ry = r * 0.8f,
                rotation = rot, cosRot = Mathf.Cos(rot), sinRot = Mathf.Sin(rot),
                height = Mathf.Clamp(height, 0.4f, 1.0f), name = $"Hill {Layout.Hills.Count + 1}"
            });
        }

        public void StampForest(Vector2 pos, float? radiusOverride = null, bool? pineOverride = null)
        {
            RecordUndoIfNeeded();
            float r = Mathf.Clamp(radiusOverride ?? BrushRadius, MinBrushRadius, MaxBrushRadius);
            Vector2 c = ClampToPlayfield(pos, 1.5f);
            bool pine = pineOverride ?? ForestIsPine;
            float seedAng = _stampCounter++ * 1.17f;
            var blobs = new Vector3[4];
            blobs[0] = new Vector3(c.x, c.y, r * 0.68f);
            for (int i = 1; i < blobs.Length; i++)
            {
                float ang = seedAng + (i - 1) * (Mathf.PI * 2f / 3f);
                blobs[i] = new Vector3(c.x + Mathf.Cos(ang) * r * 0.34f, c.y + Mathf.Sin(ang) * r * 0.34f, r * 0.48f);
            }
            Layout.Forests.Add(new Forest
            {
                center = c, radius = r, blobs = blobs, pine = pine,
                name = pine ? $"Pinewood {Layout.Forests.Count + 1}" : $"Wood {Layout.Forests.Count + 1}"
            });
        }

        public void StampLake(Vector2 pos, float? radiusOverride = null)
        {
            RecordUndoIfNeeded();
            float r = Mathf.Clamp(radiusOverride ?? BrushRadius, MinBrushRadius, MaxBrushRadius);
            float rot = (_stampCounter++ * 0.59f) % Mathf.PI;
            Layout.Lakes.Add(new Lake
            {
                center = ClampToPlayfield(pos, 1.5f), rx = r, ry = r * 0.78f,
                rotation = rot, cosRot = Mathf.Cos(rot), sinRot = Mathf.Sin(rot), name = $"Lake {Layout.Lakes.Count + 1}"
            });
        }

        public void BeginRoadStroke(Vector2 start)
        {
            _activeRoadStroke.Clear();
            _activeRoadStroke.Add(ClampToPlayfield(start, 0.5f));
        }

        public void AppendRoadPoint(Vector2 pt)
        {
            Vector2 c = ClampToPlayfield(pt, 0.5f);
            if (_activeRoadStroke.Count == 0 || Vector2.Distance(_activeRoadStroke[_activeRoadStroke.Count - 1], c) >= 1.5f)
                _activeRoadStroke.Add(c);
        }

        public bool EndRoadStroke()
        {
            if (_activeRoadStroke.Count < 2) { _activeRoadStroke.Clear(); return false; }
            AddRoad(_activeRoadStroke.ToArray());
            _activeRoadStroke.Clear();
            return true;
        }

        public void AddRoad(Vector2[] polyline)
        {
            if (polyline == null || polyline.Length < 2) return;
            RecordUndoIfNeeded();
            var copy = new Vector2[polyline.Length];
            for (int i = 0; i < polyline.Length; i++) copy[i] = ClampToPlayfield(polyline[i], 0.5f);
            Layout.Roads.Add(copy);
            Layout.BuildRoadAccelerator();
        }

        public void PlaceCrossing(Vector2 pos, CrossingType? typeOverride = null, float? angleRadOverride = null)
        {
            RecordUndoIfNeeded();
            Vector2 c = ClampToPlayfield(pos, 2f);
            CrossingType type = typeOverride ?? ActiveCrossingType;
            float angleRad = angleRadOverride ?? EstimateCrossingAngle(c);
            Layout.Crossings.Add(new Crossing
            {
                type = type, center = c, halfExtents = new Vector2(4.2f, 2.4f),
                angleRad = angleRad, cosA = Mathf.Cos(angleRad), sinA = Mathf.Sin(angleRad),
                name = type == CrossingType.Bridge ? $"Bridge {Layout.Crossings.Count + 1}" : $"Ford {Layout.Crossings.Count + 1}"
            });
        }

        public void PlaceDecor(Vector2 pos, DecorKind? kindOverride = null, float? radiusOverride = null)
        {
            RecordUndoIfNeeded();
            DecorKind kind = kindOverride ?? ActiveDecorKind;
            float r = radiusOverride.HasValue ? Mathf.Clamp(radiusOverride.Value, 0.15f, 1.2f) : (kind == DecorKind.Rock ? 0.28f : 0.45f);
            Layout.Decor.Add(new Decor
            {
                pos = ClampToPlayfield(pos, 1f), radius = r, kind = kind,
                phase = (_stampCounter++ * 1.618f) % 6.283185f, dark = (_stampCounter % 3) == 0
            });
        }

        public void MoveSpawnZone(bool isPlayer, Vector2 center)
        {
            RecordUndoIfNeeded();
            Vector2 clamped = ClampSpawnCenter(center, DefaultSpawnSize);
            if (isPlayer) PlayerSpawnZone = CreateSpawnRect(clamped, DefaultSpawnSize);
            else EnemySpawnZone = CreateSpawnRect(clamped, DefaultSpawnSize);
            SyncOverlooks();
        }

        public bool Erase(Vector2 pos, float? radiusOverride = null)
        {
            float r = Mathf.Clamp(radiusOverride ?? BrushRadius, MinBrushRadius, MaxBrushRadius);
            bool any = false;
            for (int i = Layout.Hills.Count - 1; i >= 0; i--)
                if (Vector2.Distance(pos, Layout.Hills[i].center) <= r + Mathf.Min(Layout.Hills[i].rx, Layout.Hills[i].ry) * 0.4f)
                { if (!any) { RecordUndoIfNeeded(); any = true; } Layout.Hills.RemoveAt(i); }
            for (int i = Layout.Forests.Count - 1; i >= 0; i--)
                if (Vector2.Distance(pos, Layout.Forests[i].center) <= r + Layout.Forests[i].radius * 0.4f)
                { if (!any) { RecordUndoIfNeeded(); any = true; } Layout.Forests.RemoveAt(i); }
            for (int i = Layout.Lakes.Count - 1; i >= 0; i--)
                if (Vector2.Distance(pos, Layout.Lakes[i].center) <= r + Mathf.Min(Layout.Lakes[i].rx, Layout.Lakes[i].ry) * 0.4f)
                { if (!any) { RecordUndoIfNeeded(); any = true; } Layout.Lakes.RemoveAt(i); }
            for (int i = Layout.Crossings.Count - 1; i >= 0; i--)
                if (Vector2.Distance(pos, Layout.Crossings[i].center) <= r + Mathf.Max(Layout.Crossings[i].halfExtents.x, Layout.Crossings[i].halfExtents.y) * 0.5f)
                { if (!any) { RecordUndoIfNeeded(); any = true; } Layout.Crossings.RemoveAt(i); }
            for (int i = Layout.Decor.Count - 1; i >= 0; i--)
                if (Vector2.Distance(pos, Layout.Decor[i].pos) <= r + Layout.Decor[i].radius)
                { if (!any) { RecordUndoIfNeeded(); any = true; } Layout.Decor.RemoveAt(i); }

            bool roadsChanged = false;
            for (int i = Layout.Roads.Count - 1; i >= 0; i--)
            {
                Vector2[] poly = Layout.Roads[i];
                if (poly == null || poly.Length < 2 || PolylineHitsRadius(poly, pos, r))
                {
                    if (!any) { RecordUndoIfNeeded(); any = true; }
                    Layout.Roads.RemoveAt(i);
                    roadsChanged = true;
                }
            }
            if (roadsChanged) Layout.BuildRoadAccelerator();
            return any;
        }

        public bool Undo()
        {
            if (_undoStack.Count == 0) return false;
            _redoStack.Add(CaptureSnapshot());
            if (_redoStack.Count > MaxHistory) _redoStack.RemoveAt(0);
            EditorSnapshot prev = _undoStack[_undoStack.Count - 1];
            _undoStack.RemoveAt(_undoStack.Count - 1);
            RestoreSnapshot(prev);
            return true;
        }

        public bool Redo()
        {
            if (_redoStack.Count == 0) return false;
            _undoStack.Add(CaptureSnapshot());
            if (_undoStack.Count > MaxHistory) _undoStack.RemoveAt(0);
            EditorSnapshot next = _redoStack[_redoStack.Count - 1];
            _redoStack.RemoveAt(_redoStack.Count - 1);
            RestoreSnapshot(next);
            return true;
        }

        public bool Validate(out string reason)
        {
            if (Layout == null) { reason = "No map layout loaded"; return false; }
            float mw = BattlefieldConstants.MapWidth, mh = BattlefieldConstants.MapHeight;
            if (!IsRectInsideBounds(PlayerSpawnZone, mw, mh)) { reason = "Player spawn outside map bounds"; return false; }
            if (!IsRectInsideBounds(EnemySpawnZone, mw, mh)) { reason = "Enemy spawn outside map bounds"; return false; }
            if (RectsOverlap(PlayerSpawnZone, EnemySpawnZone)) { reason = "Spawn zones overlap"; return false; }

            int gw = (int)mw, gh = (int)mh;
            var passable = new bool[gw * gh];
            for (int y = 0; y < gh; y++)
            {
                float wy = y + 0.5f;
                int row = y * gw;
                for (int x = 0; x < gw; x++) passable[row + x] = !Layout.Evaluate(new Vector2(x + 0.5f, wy)).impassable;
            }

            if (!EvaluateSpawnZone(passable, gw, gh, PlayerSpawnZone, out int px, out int py))
            { reason = "Player spawn blocked by impassable terrain"; return false; }
            if (!EvaluateSpawnZone(passable, gw, gh, EnemySpawnZone, out int ex, out int ey))
            { reason = "Enemy spawn blocked by impassable terrain"; return false; }

            var visited = new bool[gw * gh];
            var queue = new Queue<int>(gw * gh / 2);
            int startIdx = py * gw + px, goalIdx = ey * gw + ex;
            visited[startIdx] = true; queue.Enqueue(startIdx);
            int[] dx4 = { 1, -1, 0, 0 }, dy4 = { 0, 0, 1, -1 };

            while (queue.Count > 0)
            {
                int cur = queue.Dequeue();
                if (cur == goalIdx) { reason = null; return true; }
                int cx = cur % gw, cy = cur / gw;
                for (int d = 0; d < 4; d++)
                {
                    int nx = cx + dx4[d], ny = cy + dy4[d];
                    if (nx < 0 || nx >= gw || ny < 0 || ny >= gh) continue;
                    int nIdx = ny * gw + nx;
                    if (visited[nIdx] || !passable[nIdx]) continue;
                    visited[nIdx] = true; queue.Enqueue(nIdx);
                }
            }

            reason = "Enemy spawn unreachable from Player spawn";
            return false;
        }

        public static Rect CreateSpawnRect(Vector2 center, Vector2 size) => new Rect(center.x - size.x * 0.5f, center.y - size.y * 0.5f, size.x, size.y);

        public static BiomeEntry GetBiomeEntry(int biomeId)
        {
            for (int i = 0; i < BiomeCatalog.Length; i++) if (BiomeCatalog[i].Id == biomeId) return BiomeCatalog[i];
            return BiomeCatalog[0];
        }

        private void RecordUndoIfNeeded() { if (!_inStroke) PushUndoSnapshot(); }

        private void PushUndoSnapshot()
        {
            _undoStack.Add(CaptureSnapshot());
            if (_undoStack.Count > MaxHistory) _undoStack.RemoveAt(0);
            _redoStack.Clear();
        }

        private EditorSnapshot CaptureSnapshot() => new EditorSnapshot
        {
            LayoutDto = CustomMapStore.ToDto(Layout), PlayerSpawn = PlayerSpawnZone,
            EnemySpawn = EnemySpawnZone, MapName = MapName
        };

        private void RestoreSnapshot(EditorSnapshot snap)
        {
            Layout = CustomMapStore.FromDto(snap.LayoutDto);
            PlayerSpawnZone = snap.PlayerSpawn; EnemySpawnZone = snap.EnemySpawn; MapName = snap.MapName;
            SyncOverlooks(); _activeRoadStroke.Clear();
        }

        private void SyncOverlooks()
        {
            if (Layout == null) return;
            Layout.WestOverlook = PlayerSpawnZone.center;
            Layout.EastOverlook = EnemySpawnZone.center;
        }

        private float EstimateCrossingAngle(Vector2 pos)
        {
            if (!Layout.HasRiver || Layout.RiverSegments == null || Layout.RiverSegments.Count == 0) return 0f;
            float bestSq = float.MaxValue;
            RiverSegment best = default;
            for (int i = 0; i < Layout.RiverSegments.Count; i++)
            {
                RiverSegment seg = Layout.RiverSegments[i];
                float t = Mathf.Clamp01(((pos.x - seg.ax) * seg.abx + (pos.y - seg.ay) * seg.aby) * seg.invLenSq);
                float dx = pos.x - (seg.ax + t * seg.abx), dy = pos.y - (seg.ay + t * seg.aby);
                float dSq = dx * dx + dy * dy;
                if (dSq < bestSq) { bestSq = dSq; best = seg; }
            }
            return Mathf.Atan2(best.aby, best.abx) + Mathf.PI * 0.5f;
        }

        private static bool PolylineHitsRadius(Vector2[] poly, Vector2 center, float radius)
        {
            float rSq = radius * radius;
            for (int i = 0; i < poly.Length; i++)
                if ((poly[i].x - center.x) * (poly[i].x - center.x) + (poly[i].y - center.y) * (poly[i].y - center.y) <= rSq) return true;
            for (int i = 0; i < poly.Length - 1; i++)
            {
                Vector2 a = poly[i], b = poly[i + 1];
                float abx = b.x - a.x, aby = b.y - a.y, lenSq = abx * abx + aby * aby;
                if (lenSq < 1e-6f) continue;
                float t = Mathf.Clamp01(((center.x - a.x) * abx + (center.y - a.y) * aby) / lenSq);
                float dx = center.x - (a.x + t * abx), dy = center.y - (a.y + t * aby);
                if (dx * dx + dy * dy <= rSq) return true;
            }
            return false;
        }

        private static bool EvaluateSpawnZone(bool[] passable, int gw, int gh, Rect rect, out int anchorX, out int anchorY)
        {
            int x0 = Mathf.Clamp(Mathf.FloorToInt(rect.xMin), 0, gw - 1), x1 = Mathf.Clamp(Mathf.FloorToInt(rect.xMax), 0, gw - 1);
            int y0 = Mathf.Clamp(Mathf.FloorToInt(rect.yMin), 0, gh - 1), y1 = Mathf.Clamp(Mathf.FloorToInt(rect.yMax), 0, gh - 1);
            int total = 0, passCount = 0;
            float cx = rect.center.x, cy = rect.center.y, bestDistSq = float.MaxValue;
            anchorX = -1; anchorY = -1;

            for (int y = y0; y <= y1; y++)
            {
                int row = y * gw;
                for (int x = x0; x <= x1; x++)
                {
                    total++;
                    if (!passable[row + x]) continue;
                    passCount++;
                    float dSq = (x + 0.5f - cx) * (x + 0.5f - cx) + (y + 0.5f - cy) * (y + 0.5f - cy);
                    if (dSq < bestDistSq) { bestDistSq = dSq; anchorX = x; anchorY = y; }
                }
            }
            return total > 0 && anchorX >= 0 && ((float)passCount / total) >= 0.40f;
        }

        private static bool IsRectInsideBounds(Rect r, float mw, float mh) => r.xMin >= 0f && r.yMin >= 0f && r.xMax <= mw && r.yMax <= mh;
        private static bool RectsOverlap(Rect a, Rect b) => a.xMin < b.xMax && a.xMax > b.xMin && a.yMin < b.yMax && a.yMax > b.yMin;
        private static Vector2 ClampToPlayfield(Vector2 p, float margin) => new Vector2(Mathf.Clamp(p.x, margin, BattlefieldConstants.MapWidth - margin), Mathf.Clamp(p.y, margin, BattlefieldConstants.MapHeight - margin));
        private static Vector2 ClampSpawnCenter(Vector2 c, Vector2 s) => new Vector2(Mathf.Clamp(c.x, s.x * 0.5f + 2f, BattlefieldConstants.MapWidth - s.x * 0.5f - 2f), Mathf.Clamp(c.y, s.y * 0.5f + 2f, BattlefieldConstants.MapHeight - s.y * 0.5f - 2f));
    }
}
