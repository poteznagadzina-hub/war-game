using System;
using System.Collections.Generic;
using UnityEngine;

namespace WarGame
{
    public static partial class BattlefieldGenerator
    {
        private static string ComposeTerrainSubtitle(MapLayout layout, MapGenerationConfig cfg = null)
        {
            bool hasLocal = cfg != null && cfg.localTerrain.hasLocalTerrain;
            string wood;
            if (hasLocal && cfg.localTerrain.pineRatio >= 0.72f && (layout.Forests.Count >= 3 || layout.NoiseForestDensity >= 0.45f))
            {
                wood = "Pine";
            }
            else
            {
                wood = (cfg != null && cfg.forestDensity >= 0.42f) || layout.Forests.Count >= 11
                    ? "Darkwood"
                    : (layout.Forests.Count >= 7 || layout.NoiseForestDensity >= 0.55f
                        ? "Timbered"
                        : (layout.Forests.Count <= 2 && layout.NoiseForestDensity <= 0.15f ? "Open" : "Rolling"));
            }
            string relief = layout.NoiseElevScale >= 0.55f ? "Highlands" : (layout.Hills.Count >= 4 ? "Downs" : "Plains");

            bool isForked = layout.TributaryPaths != null && layout.TributaryPaths.Count > 0;
            string core;
            if (layout.HasSea)
            {
                string seaTag = layout.Sea.kind == SeaKind.GreatMere ? "Great Sea"
                    : (layout.Sea.kind == SeaKind.CornerBay ? "Bay" : "Coast");
                if (isForked) core = $"{wood} Forked {seaTag}";
                else if (layout.HasRiver) core = $"{wood} Estuary {seaTag}";
                else core = $"{wood} {seaTag} & {relief}";
            }
            else if (isForked)
                core = $"{wood} Forked River";
            else if (layout.HasRiver && layout.Lakes.Count > 0)
                core = $"{wood} River & Mere";
            else if (layout.HasRiver)
                core = $"{wood} River Valley";
            else if (layout.Lakes.Count >= 2)
                core = $"{wood} Lakes & {relief}";
            else if (layout.Lakes.Count == 1)
                core = $"{wood} Loch & {relief}";
            else if (layout.Roads.Count == 0)
                core = $"Trackless {wood} {relief}";
            else
                core = $"{wood} {relief}";

            if (hasLocal)
            {
                string biomeLabel = !string.IsNullOrWhiteSpace(cfg.localTerrain.biomeName)
                    ? cfg.localTerrain.biomeName.Trim()
                    : GetBiomeDisplayName(cfg.localTerrain.dominantBiomeId);
                if (!string.IsNullOrEmpty(biomeLabel))
                    return $"{core} \u2014 {biomeLabel}";
            }

            return core;
        }

        private static string GetBiomeDisplayName(int biomeId)
        {
            switch (biomeId)
            {
                case 0: return "Coastal Waters";
                case 1: return "Hot Desert";
                case 2: return "Cold Desert";
                case 3: return "Savanna";
                case 4: return "Grassland";
                case 5: return "Tropical Seasonal Forest";
                case 6: return "Temperate Forest";
                case 7: return "Tropical Rainforest";
                case 8: return "Temperate Rainforest";
                case 9: return "Taiga";
                case 10: return "Tundra";
                case 11: return "Glacier";
                case 12: return "Wetland";
                default: return string.Empty;
            }
        }

        private static void AddHill(MapLayout layout, System.Random rng, MapNameGenerator names, float cx, float cy, bool big)
        {
            AddHillCustom(layout, rng, names, cx, cy,
                big ? RandRange(rng, 8.2f, 11.6f) : RandRange(rng, 5.0f, 7.5f),
                big ? RandRange(rng, 6.5f, 9.2f) : RandRange(rng, 4.0f, 6.0f),
                big ? RandRange(rng, 0.90f, 1.0f) : RandRange(rng, 0.55f, 0.75f));
        }

        private static void AddHillCustom(MapLayout layout, System.Random rng, MapNameGenerator names,
            float cx, float cy, float rx, float ry, float height)
        {
            float rot = RandRange(rng, 0f, Mathf.PI);
            layout.Hills.Add(new Hill
            {
                center = new Vector2(cx, cy),
                rx = rx,
                ry = ry,
                rotation = rot,
                cosRot = Mathf.Cos(rot),
                sinRot = Mathf.Sin(rot),
                height = height,
                name = names.NextHillName()
            });
        }

        private static void GenerateFields(MapLayout layout, System.Random rng, int minFields, int maxFields)
        {
            if (layout.Segments.Count == 0) return;

            int targetFields = rng.Next(minFields, maxFields + 1);
            float[] freqs = { 5.0f, 6.5f, 8.0f };

            for (int tries = 0; tries < 400 && layout.Fields.Count < targetFields; tries++)
            {
                RoadSegment seg = layout.Segments[rng.Next(layout.Segments.Count)];
                float t = (float)rng.NextDouble();
                Vector2 p = new Vector2(seg.ax + t * seg.abx, seg.ay + t * seg.aby);
                Vector2 dir = new Vector2(seg.abx, seg.aby).normalized;
                Vector2 nrm = new Vector2(-dir.y, dir.x);

                float w = RandRange(rng, 3.0f, 6.4f);
                float h = RandRange(rng, 2.2f, 4.4f);
                float side = rng.Next(2) == 0 ? -1f : 1f;
                Vector2 c = p + nrm * (side * (1.75f + h * 0.5f + RandRange(rng, 0.15f, 1.1f)));

                if (c.x < 3.5f || c.x > 96.5f || c.y < 3.5f || c.y > 60.5f) continue;
                if (layout.WaterSignedDistance(c) < w * 0.5f + 2.4f) continue;

                bool bad = false;
                for (int i = 0; i < layout.Crossings.Count; i++)
                {
                    if (Vector2.Distance(c, layout.Crossings[i].center) < 8.0f)
                    {
                        bad = true;
                        break;
                    }
                }
                if (bad) continue;

                if (c.x > 87f && c.y < 11f) continue;

                float ang = Mathf.Atan2(dir.y, dir.x) + RandRange(rng, -0.14f, 0.14f);
                float ca = Mathf.Cos(ang);
                float sa = Mathf.Sin(ang);

                for (int i = 0; i < layout.Fields.Count; i++)
                {
                    FieldPlot o = layout.Fields[i];
                    float minSep = (Mathf.Max(w, h) + Mathf.Max(o.size.x, o.size.y)) * 0.65f;
                    if (Vector2.Distance(c, o.center) < minSep)
                    {
                        bad = true;
                        break;
                    }
                }
                if (bad) continue;

                int nonPlains = 0;
                for (int gx = -1; gx <= 1; gx++)
                {
                    for (int gy = -1; gy <= 1; gy++)
                    {
                        float lx = gx * w * 0.45f;
                        float ly = gy * h * 0.45f;
                        Vector2 wp = new Vector2(c.x + lx * ca - ly * sa, c.y + lx * sa + ly * ca);
                        if (layout.Evaluate(wp).type != TerrainType.Plains)
                            nonPlains++;
                    }
                }
                if (nonPlains > 0) continue;

                layout.Fields.Add(new FieldPlot
                {
                    center = c,
                    size = new Vector2(w, h),
                    angle = ang,
                    cosA = ca,
                    sinA = sa,
                    tint = rng.Next(4),
                    furrowFreq = freqs[rng.Next(freqs.Length)],
                    furrowAlong = rng.Next(2) == 0
                });
            }
        }

        private static bool PointInAnyField(MapLayout layout, Vector2 p, float pad)
        {
            for (int i = 0; i < layout.Fields.Count; i++)
            {
                FieldPlot f = layout.Fields[i];
                float dx = p.x - f.center.x;
                float dy = p.y - f.center.y;
                float qx = dx * f.cosA + dy * f.sinA;
                float qy = -dx * f.sinA + dy * f.cosA;
                if (Math.Abs(qx) <= f.size.x * 0.5f + pad && Math.Abs(qy) <= f.size.y * 0.5f + pad)
                    return true;
            }
            return false;
        }

        private static void GenerateDecor(MapLayout layout, System.Random rng)
        {
            int targetGroups = rng.Next(12, 19);
            if (layout.BiomeId == 1 || layout.BiomeId == 2 || layout.BiomeId == 10 || layout.BiomeId == 11)
            {
                targetGroups = layout.BiomeId == 11 ? 0 : rng.Next(1, 4);
            }
            double decorPineChance = layout.BiomeId >= 0 ? Mathf.Clamp01(layout.PineRatio) : 0.25;
            int groups = 0;
            for (int tries = 0; tries < 420 && groups < targetGroups; tries++)
            {
                Vector2 g = new Vector2(RandRange(rng, 2.5f, 97.5f), RandRange(rng, 2.5f, 61.5f));
                if (g.x > 88f && g.y < 10.5f) continue;

                TerrainType tt = layout.Evaluate(g).type;
                if (tt != TerrainType.Plains && tt != TerrainType.Hill) continue;
                if (layout.RoadDistance(g) < 2.3f) continue;
                if (layout.WaterSignedDistance(g) < 1.8f) continue;
                if (PointInAnyField(layout, g, 0.4f)) continue;

                groups++;
                bool pine = rng.NextDouble() < decorPineChance;
                int count = rng.Next(1, 5);
                for (int k = 0; k < count; k++)
                {
                    Vector2 tp = new Vector2(
                        Mathf.Clamp(g.x + RandRange(rng, -1.25f, 1.25f), 1.5f, 98.5f),
                        Mathf.Clamp(g.y + RandRange(rng, -0.95f, 0.95f), 1.5f, 62.5f));
                    if (tp.x > 88.5f && tp.y < 10f) continue;

                    TerrainType t2 = layout.Evaluate(tp).type;
                    if (t2 != TerrainType.Plains && t2 != TerrainType.Hill) continue;
                    if (layout.RoadDistance(tp) < 1.9f) continue;
                    if (layout.WaterSignedDistance(tp) < 1.3f) continue;
                    if (PointInAnyField(layout, tp, 0.2f)) continue;

                    DecorKind kind = pine ? DecorKind.PineTree : DecorKind.Tree;
                    if (layout.Biome == BattleBiome.Desert)
                        kind = rng.NextDouble() < 0.30 ? DecorKind.Palm : DecorKind.Cactus;
                    else if (layout.Biome == BattleBiome.Snow)
                        kind = rng.NextDouble() < 0.35 ? DecorKind.Snowdrift : DecorKind.Pine;
                    else if (layout.Biome == BattleBiome.Marsh)
                        kind = rng.NextDouble() < 0.55 ? DecorKind.Reeds : DecorKind.Tree;

                    layout.Decor.Add(new Decor
                    {
                        pos = tp,
                        radius = RandRange(rng, 0.32f, 0.50f),
                        kind = kind,
                        phase = RandRange(rng, 0f, 6.283185f),
                        dark = rng.NextDouble() < 0.25
                    });
                }
            }

            int targetRockGroups = rng.Next(18, 30);
            int rockGroups = 0;
            for (int tries = 0; tries < 360 && rockGroups < targetRockGroups; tries++)
            {
                Vector2 g = new Vector2(RandRange(rng, 2f, 98f), RandRange(rng, 2f, 62f));
                if (g.x > 88f && g.y < 10.5f) continue;

                TerrainInfo ti = layout.Evaluate(g);
                if (ti.type != TerrainType.Plains && ti.type != TerrainType.Hill) continue;
                if (ti.elevation <= 0.18f && rng.NextDouble() > 0.30) continue;
                if (layout.RoadDistance(g) < 1.8f) continue;
                if (layout.WaterSignedDistance(g) < 1.0f) continue;
                if (PointInAnyField(layout, g, 0.25f)) continue;

                rockGroups++;
                int count = rng.Next(1, 4);
                for (int k = 0; k < count; k++)
                {
                    Vector2 rp = new Vector2(
                        Mathf.Clamp(g.x + RandRange(rng, -0.55f, 0.55f), 1.5f, 98.5f),
                        Mathf.Clamp(g.y + RandRange(rng, -0.45f, 0.45f), 1.5f, 62.5f));
                    TerrainType t2 = layout.Evaluate(rp).type;
                    if (t2 != TerrainType.Plains && t2 != TerrainType.Hill) continue;
                    if (PointInAnyField(layout, rp, 0.1f)) continue;

                    layout.Decor.Add(new Decor
                    {
                        pos = rp,
                        radius = RandRange(rng, 0.15f, 0.30f),
                        kind = DecorKind.Rock,
                        phase = RandRange(rng, 0f, 6.283185f),
                        dark = false
                    });
                }
            }
        }

        /// <summary>
        /// Validates all gameplay invariants on the generated layout via grid evaluation and flood fill.
        /// </summary>
        public static bool ValidateLayout(MapLayout layout, out string reason)
        {
            if (layout.HasRiver)
            {
                bool hasTrib = layout.TributaryPaths != null && layout.TributaryPaths.Count > 0;
                int minCross = (hasTrib && !layout.HasSea) ? 3 : 2;
                int maxCross = hasTrib ? 6 : 4;
                if (layout.Crossings.Count < minCross || layout.Crossings.Count > maxCross)
                {
                    reason = $"Crossing count {layout.Crossings.Count} not in [{minCross},{maxCross}]";
                    return false;
                }
                for (int i = 0; i < layout.Crossings.Count; i++)
                {
                    Crossing cr = layout.Crossings[i];
                    if (cr.type != CrossingType.Bridge)
                    {
                        reason = $"Unexpected non-bridge crossing ({cr.type})";
                        return false;
                    }
                    float safeYMin = 6.0f;
                    float safeYMax = BattlefieldConstants.MapHeight - 6.0f;
                    float safeXMin = BattlefieldConstants.MapWidth * 0.15f;
                    float safeXMax = BattlefieldConstants.MapWidth * 0.85f;
                    if (cr.center.y < safeYMin || cr.center.y > safeYMax || cr.center.x < safeXMin || cr.center.x > safeXMax)
                    {
                        reason = $"Crossing {cr.center} outside safe margins";
                        return false;
                    }
                    for (int j = i + 1; j < layout.Crossings.Count; j++)
                    {
                        if (Vector2.Distance(cr.center, layout.Crossings[j].center) < 10.5f)
                        {
                            reason = "Crossings too close (< 10.5)";
                            return false;
                        }
                    }
                }
            }

            int gw = BattlefieldConstants.GridW;
            int gh = BattlefieldConstants.GridH;
            float cs = BattlefieldConstants.CellSize;
            var grid = new TerrainInfo[gw, gh];
            int forestCells = 0;
            int passableCells = 0;

            for (int gx = 0; gx < gw; gx++)
            {
                float wx = (gx + 0.5f) * cs;
                for (int gy = 0; gy < gh; gy++)
                {
                    float wy = (gy + 0.5f) * cs;
                    TerrainInfo ti = layout.Evaluate(new Vector2(wx, wy));
                    grid[gx, gy] = ti;
                    if (!ti.impassable) passableCells++;
                    if (ti.type == TerrainType.Forest) forestCells++;
                }
            }

            float minPassable = layout.HasSea ? 0.50f : 0.66f;
            float passableRatio = (float)passableCells / (gw * gh);
            if (passableRatio < minPassable)
            {
                reason = $"Passable land {passableRatio * 100f:0.0}% < {minPassable * 100f:0}%";
                return false;
            }

            float forestRatio = (float)forestCells / (gw * gh);
            if (!layout.IsTrueRandom)
            {
                float minF, maxF;
                switch (layout.Archetype)
                {
                    case MapArchetype.OpenSteppe: minF = 0.01f; maxF = 0.11f; break;
                    case MapArchetype.HighlandRidge: minF = 0.02f; maxF = 0.14f; break;
                    case MapArchetype.WoodedValley: minF = 0.13f; maxF = 0.34f; break;
                    case MapArchetype.TwinDefiles: minF = 0.06f; maxF = 0.21f; break;
                    default: minF = 0.045f; maxF = 0.15f; break;
                }
                if (forestRatio < minF || forestRatio > maxF)
                {
                    reason = $"Forest cover {forestRatio * 100f:0.0}% outside [{minF * 100f:0}%,{maxF * 100f:0}%]";
                    return false;
                }
            }
            else if (layout.TargetForestDensity >= 0f)
            {
                float t = layout.TargetForestDensity;
                float effectiveForestRatio = (layout.BiomeId >= 0 && layout.HasSea && passableCells > 0)
                    ? (float)forestCells / passableCells
                    : forestRatio;
                float minF = t <= 0.02f ? 0f : Mathf.Max(0f, t - 0.20f);
                float maxF = t <= 0.02f ? 0.05f : Mathf.Min(0.75f, t + 0.24f);
                if (effectiveForestRatio < minF || effectiveForestRatio > maxF)
                {
                    reason = $"Forest cover {effectiveForestRatio * 100f:0.0}% outside configured [{minF * 100f:0}%,{maxF * 100f:0}%]";
                    return false;
                }
            }
            else if (forestRatio < 0.01f || forestRatio > 0.36f)
            {
                reason = $"Forest cover {forestRatio * 100f:0.0}% outside [1%,36%]";
                return false;
            }

            // Check deploy zones have plenty of passable land (>= 44% on coastal seas, else >= 50%)
            float minDeploy = layout.HasSea ? 0.44f : 0.50f;
            if (DeployPassableRatio(grid, BattlefieldConstants.PlayerDeployRect, cs, gw, gh) < minDeploy ||
                DeployPassableRatio(grid, BattlefieldConstants.EnemyDeployRect, cs, gw, gh) < minDeploy)
            {
                reason = "Deploy zone obstructed";
                return false;
            }

            // Flood fill from west deploy center; verify east deploy & all crossings are reachable
            int startX = Mathf.Clamp(Mathf.FloorToInt(BattlefieldConstants.PlayerDeployRect.center.x / cs), 0, gw - 1);
            int startY = Mathf.Clamp(Mathf.FloorToInt(BattlefieldConstants.PlayerDeployRect.center.y / cs), 0, gh - 1);
            if (grid[startX, startY].impassable)
            {
                reason = "West deploy center impassable";
                return false;
            }

            var visited = new bool[gw, gh];
            var queue = new Queue<int>(gw * gh / 2);
            visited[startX, startY] = true;
            queue.Enqueue(startY * gw + startX);

            int[] dx4 = { 1, -1, 0, 0 };
            int[] dy4 = { 0, 0, 1, -1 };

            while (queue.Count > 0)
            {
                int cur = queue.Dequeue();
                int cx = cur % gw;
                int cy = cur / gw;
                for (int d = 0; d < 4; d++)
                {
                    int nx = cx + dx4[d];
                    int ny = cy + dy4[d];
                    if (nx < 0 || nx >= gw || ny < 0 || ny >= gh) continue;
                    if (visited[nx, ny] || grid[nx, ny].impassable) continue;
                    visited[nx, ny] = true;
                    queue.Enqueue(ny * gw + nx);
                }
            }

            int eastX = Mathf.Clamp(Mathf.FloorToInt(BattlefieldConstants.EnemyDeployRect.center.x / cs), 0, gw - 1);
            int eastY = Mathf.Clamp(Mathf.FloorToInt(BattlefieldConstants.EnemyDeployRect.center.y / cs), 0, gh - 1);
            if (!visited[eastX, eastY])
            {
                reason = "East deploy zone unreachable from West deploy zone";
                return false;
            }

            for (int i = 0; i < layout.Crossings.Count; i++)
            {
                Crossing cr = layout.Crossings[i];
                Vector2 perp = new Vector2(cr.cosA, cr.sinA);
                Vector2 bankA = cr.center - perp * (cr.halfExtents.x + 0.75f);
                Vector2 bankB = cr.center + perp * (cr.halfExtents.x + 0.75f);

                int crx = Mathf.Clamp(Mathf.FloorToInt(cr.center.x / cs), 0, gw - 1);
                int cry = Mathf.Clamp(Mathf.FloorToInt(cr.center.y / cs), 0, gh - 1);
                int ax = Mathf.Clamp(Mathf.FloorToInt(bankA.x / cs), 0, gw - 1);
                int ay = Mathf.Clamp(Mathf.FloorToInt(bankA.y / cs), 0, gh - 1);
                int bx = Mathf.Clamp(Mathf.FloorToInt(bankB.x / cs), 0, gw - 1);
                int by = Mathf.Clamp(Mathf.FloorToInt(bankB.y / cs), 0, gh - 1);

                if (!visited[crx, cry] || !visited[ax, ay] || !visited[bx, by])
                {
                    reason = $"Crossing {cr.name} disconnected";
                    return false;
                }
            }

            bool allowForestSpawn = forestRatio > 0.36f;
            for (int i = 0; i < DefaultSpawnPositions.Length; i++)
            {
                bool ok = allowForestSpawn
                    ? HasPassableGroundNear(grid, DefaultSpawnPositions[i], 6.5f)
                    : HasOpenGroundNear(grid, DefaultSpawnPositions[i], 6.5f);
                if (!ok)
                {
                    reason = $"Default spawn #{i} at {DefaultSpawnPositions[i]} lacks open ground within 6.5u";
                    return false;
                }
            }

            reason = null;
            return true;
        }

        private static bool HasPassableGroundNear(TerrainInfo[,] grid, Vector2 pos, float maxRadius)
        {
            int sx = Mathf.Clamp(Mathf.FloorToInt(pos.x / BattlefieldConstants.CellSize), 0, BattlefieldConstants.GridW - 1);
            int sy = Mathf.Clamp(Mathf.FloorToInt(pos.y / BattlefieldConstants.CellSize), 0, BattlefieldConstants.GridH - 1);
            if (!grid[sx, sy].impassable) return true;

            for (float r = 0.5f; r <= maxRadius; r += 0.5f)
            {
                const int steps = 12;
                for (int k = 0; k < steps; k++)
                {
                    float ang = k * (Mathf.PI * 2f / steps);
                    Vector2 probe = new Vector2(pos.x + Mathf.Cos(ang) * r, pos.y + Mathf.Sin(ang) * r);
                    if (probe.x < 1.5f || probe.x > BattlefieldConstants.MapWidth - 1.5f ||
                        probe.y < 1.5f || probe.y > BattlefieldConstants.MapHeight - 1.5f)
                        continue;
                    int gx = Mathf.Clamp(Mathf.FloorToInt(probe.x / BattlefieldConstants.CellSize), 0, BattlefieldConstants.GridW - 1);
                    int gy = Mathf.Clamp(Mathf.FloorToInt(probe.y / BattlefieldConstants.CellSize), 0, BattlefieldConstants.GridH - 1);
                    if (!grid[gx, gy].impassable) return true;
                }
            }
            return false;
        }

        private static float DeployPassableRatio(TerrainInfo[,] grid, Rect rect, float cs, int gw, int gh)
        {
            int x0 = Mathf.Clamp(Mathf.FloorToInt(rect.xMin / cs), 0, gw - 1);
            int x1 = Mathf.Clamp(Mathf.FloorToInt(rect.xMax / cs), 0, gw - 1);
            int y0 = Mathf.Clamp(Mathf.FloorToInt(rect.yMin / cs), 0, gh - 1);
            int y1 = Mathf.Clamp(Mathf.FloorToInt(rect.yMax / cs), 0, gh - 1);
            int total = 0, pass = 0;
            for (int x = x0; x <= x1; x++)
            {
                for (int y = y0; y <= y1; y++)
                {
                    total++;
                    if (!grid[x, y].impassable) pass++;
                }
            }
            return total > 0 ? (float)pass / total : 0f;
        }

        private static bool HasOpenGroundNear(TerrainInfo[,] grid, Vector2 pos, float maxRadius)
        {
            if (IsOpenCell(grid, pos)) return true;

            for (float r = 0.5f; r <= maxRadius; r += 0.5f)
            {
                const int steps = 12;
                for (int k = 0; k < steps; k++)
                {
                    float ang = k * (Mathf.PI * 2f / steps);
                    Vector2 probe = new Vector2(pos.x + Mathf.Cos(ang) * r, pos.y + Mathf.Sin(ang) * r);
                    if (probe.x < 1.5f || probe.x > BattlefieldConstants.MapWidth - 1.5f ||
                        probe.y < 1.5f || probe.y > BattlefieldConstants.MapHeight - 1.5f)
                        continue;
                    if (IsOpenCell(grid, probe)) return true;
                }
            }
            return false;
        }

        private static bool IsOpenCell(TerrainInfo[,] grid, Vector2 p)
        {
            int gx = Mathf.Clamp(Mathf.FloorToInt(p.x / BattlefieldConstants.CellSize), 0, BattlefieldConstants.GridW - 1);
            int gy = Mathf.Clamp(Mathf.FloorToInt(p.y / BattlefieldConstants.CellSize), 0, BattlefieldConstants.GridH - 1);
            TerrainInfo ti = grid[gx, gy];
            return !ti.impassable && ti.type != TerrainType.Forest;
        }

        private static Vector2[] SampleCatmullRom(List<Vector2> pts, int samplesPerSpan)
        {
            int n = pts.Count;
            var extended = new Vector2[n + 2];
            extended[0] = pts[0];
            for (int i = 0; i < n; i++) extended[i + 1] = pts[i];
            extended[n + 1] = pts[n - 1];

            int spans = n - 1;
            var result = new Vector2[spans * samplesPerSpan + 1];
            int write = 0;

            for (int i = 1; i <= spans; i++)
            {
                Vector2 p0 = extended[i - 1];
                Vector2 p1 = extended[i];
                Vector2 p2 = extended[i + 1];
                Vector2 p3 = extended[i + 2];

                for (int k = 0; k < samplesPerSpan; k++)
                {
                    float t = (float)k / samplesPerSpan;
                    float t2 = t * t;
                    float t3 = t2 * t;
                    result[write++] = 0.5f * (
                        (2f * p1) +
                        (-p0 + p2) * t +
                        (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 +
                        (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
                }
            }

            result[write] = pts[n - 1];
            return result;
        }

        private static Vector2 ClosestPointByX(Vector2[] poly, float targetX)
        {
            Vector2 best = poly[0];
            float bestDiff = Mathf.Abs(best.x - targetX);
            for (int i = 1; i < poly.Length; i++)
            {
                float d = Mathf.Abs(poly[i].x - targetX);
                if (d < bestDiff)
                {
                    bestDiff = d;
                    best = poly[i];
                }
            }
            return best;
        }

        private static float BiasUnitSample(float u, float bias, float strength)
        {
            // Smooth zero-clipped directional warp in [0..1] concentrating samples toward the biased side
            float b = Mathf.Clamp(bias, -1f, 1f) * strength;
            float arch = 4f * u * (1f - u);
            return Mathf.Clamp01(u + b * arch);
        }

        private static float RandRange(System.Random rng, float min, float max)
        {
            return min + (float)rng.NextDouble() * (max - min);
        }

        private static void Shuffle<T>(System.Random rng, List<T> list)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                T tmp = list[i];
                list[i] = list[j];
                list[j] = tmp;
            }
        }
    }
}
