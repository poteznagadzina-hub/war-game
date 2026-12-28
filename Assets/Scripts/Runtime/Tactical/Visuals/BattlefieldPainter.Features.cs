using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace WarGame
{
    public static partial class BattlefieldPainter
    {
        private static void PaintFields(MapLayout layout, BiomePalette pal)
        {
            const float invPpu = 1f / PixelsPerUnit;
            Color[] tints = pal.FieldTints != null && pal.FieldTints.Length > 0 ? pal.FieldTints : FieldTints;

            for (int f = 0; f < layout.Fields.Count; f++)
            {
                FieldPlot plot = layout.Fields[f];
                float halfW = plot.size.x * 0.5f;
                float halfH = plot.size.y * 0.5f;
                float bound = (float)Math.Sqrt(halfW * halfW + halfH * halfH) + 0.35f;

                int x0 = Mathf.Max(0, Mathf.FloorToInt((plot.center.x - bound - X0) * PixelsPerUnit));
                int x1 = Mathf.Min(TexW - 1, Mathf.CeilToInt((plot.center.x + bound - X0) * PixelsPerUnit));
                int y0 = Mathf.Max(0, Mathf.FloorToInt((plot.center.y - bound - Y0) * PixelsPerUnit));
                int y1 = Mathf.Min(TexH - 1, Mathf.CeilToInt((plot.center.y + bound - Y0) * PixelsPerUnit));

                Color tint = tints[plot.tint % tints.Length];
                Color furrowCol = tint * 0.80f;

                for (int py = y0; py <= y1; py++)
                {
                    float wy = (py + 0.5f) * invPpu + Y0;
                    float dy = wy - plot.center.y;
                    int row = py * TexW;

                    for (int px = x0; px <= x1; px++)
                    {
                        int idx = row + px;
                        if (_terrBuf[idx] != (byte)TerrainType.Plains) continue;

                        float wx = (px + 0.5f) * invPpu + X0;
                        float dx = wx - plot.center.x;
                        float qx = dx * plot.cosA + dy * plot.sinA;
                        float qy = -dx * plot.sinA + dy * plot.cosA;

                        float sd = Math.Max(Math.Abs(qx) - halfW, Math.Abs(qy) - halfH);
                        if (sd > 0.25f) continue;

                        if (sd < 0f)
                        {
                            _fieldMask[idx] = true;
                            BlendPixel(idx, tint, 0.55f);

                            float coord = plot.furrowAlong ? qx : qy;
                            double stripe = 0.5 + 0.5 * Math.Sin(coord * plot.furrowFreq * Math.PI);
                            if (stripe > 0.75)
                            {
                                BlendPixel(idx, furrowCol, 0.30f);
                            }
                        }

                        float hedgeA = 0.75f * Clamp01(1f - Math.Abs(sd + 0.05f) * PixelsPerUnit / 1.2f);
                        if (hedgeA > 0f)
                        {
                            BlendPixel(idx, HedgeCol, hedgeA);
                        }
                    }
                }
            }
        }

        private static void PaintHachures(System.Random rng)
        {
            const float sp = 0.36f;

            for (float gy = 0.5f; gy < MH - 0.5f; gy += sp)
            {
                for (float gx = 0.5f; gx < MW - 0.5f; gx += sp)
                {
                    float x = gx + (float)rng.NextDouble() * sp;
                    float y = gy + (float)rng.NextDouble() * sp;
                    int px = (int)((x - X0) * PixelsPerUnit);
                    int py = (int)((y - Y0) * PixelsPerUnit);
                    if (px <= 1 || px >= TexW - 2 || py <= 1 || py >= TexH - 2) continue;

                    int idx = py * TexW + px;
                    float ee = _elevBuf[idx];
                    if (ee < 0.10f || ee > 0.88f) continue;
                    byte t = _terrBuf[idx];
                    if ((t != (byte)TerrainType.Plains && t != (byte)TerrainType.Hill) || _fieldMask[idx]) continue;

                    float egx = (_elevBuf[idx + 1] - _elevBuf[idx - 1]) * (0.5f * PixelsPerUnit);
                    float egy = (_elevBuf[idx + TexW] - _elevBuf[idx - TexW]) * (0.5f * PixelsPerUnit);
                    float s = (float)Math.Sqrt(egx * egx + egy * egy);
                    if (s < 0.09f) continue;

                    float dx = -egx / s;
                    float dy = -egy / s;
                    float len = Math.Min(0.42f, 0.14f + s * 1.6f);
                    float alpha = Math.Min(0.42f, s * 2.2f);
                    DrawLine(x, y, x + dx * len, y + dy * len, 0.020f, Ink, alpha);
                }
            }
        }

        private static void PaintCrossings(MapLayout layout, System.Random rng, BiomePalette pal)
        {
            const float invPpu = 1f / PixelsPerUnit;
            SeededNoise nz = layout.Noise;

            for (int c = 0; c < layout.Crossings.Count; c++)
            {
                Crossing cr = layout.Crossings[c];
                float cx = cr.center.x;
                float cy = cr.center.y;
                float cosA = cr.cosA;
                float sinA = cr.sinA;
                float hx = cr.halfExtents.x;
                float hy = cr.halfExtents.y;
                float maxExt = Mathf.Sqrt(hx * hx + hy * hy) + 1.15f;

                int x0 = Mathf.Max(0, Mathf.FloorToInt((cx - maxExt - X0) * PixelsPerUnit));
                int x1 = Mathf.Min(TexW - 1, Mathf.CeilToInt((cx + maxExt - X0) * PixelsPerUnit));
                int y0 = Mathf.Max(0, Mathf.FloorToInt((cy - maxExt - Y0) * PixelsPerUnit));
                int y1 = Mathf.Min(TexH - 1, Mathf.CeilToInt((cy + maxExt - Y0) * PixelsPerUnit));

                if (cr.type == CrossingType.Bridge)
                {
                    for (int py = y0; py <= y1; py++)
                    {
                        float wy = (py + 0.5f) * invPpu + Y0;
                        float dy = wy - cy;
                        int row = py * TexW;
                        for (int px = x0; px <= x1; px++)
                        {
                            float wx = (px + 0.5f) * invPpu + X0;
                            float dx = wx - cx;
                            float lx = dx * cosA + dy * sinA;
                            float ly = -dx * sinA + dy * cosA;
                            int idx = row + px;

                            // Cast shadow on water south/downstream side of bridge
                            if (Math.Abs(lx) < hx - 0.6f && ly < -hy + 0.2f && ly > -hy - 0.7f &&
                                _terrBuf[idx] == (byte)TerrainType.River)
                            {
                                BlendPixel(idx, BridgeShadow, 0.35f);
                            }

                            bool onDeck = Math.Abs(lx) <= hx && Math.Abs(ly) <= hy;
                            if (onDeck)
                            {
                                float n = 0.93f + 0.10f * nz.Noise(lx * 3f + cx, ly * 3f + cy);
                                _rBuf[idx] = BridgeStone.r * n;
                                _gBuf[idx] = BridgeStone.g * n;
                                _bBuf[idx] = BridgeStone.b * n;

                                if (Math.Abs(ly) > hy - 0.6f)
                                {
                                    _rBuf[idx] = BridgeParapet.r * n;
                                    _gBuf[idx] = BridgeParapet.g * n;
                                    _bBuf[idx] = BridgeParapet.b * n;
                                }
                                else
                                {
                                    // Staggered ashlar masonry cobble mortar lines
                                    int course = (int)Math.Floor(ly * 2.4f);
                                    float offset = (course & 1) != 0 ? 1.5708f : 0f;
                                    bool mortar = Math.Abs(Math.Sin(lx * 3.1f + offset)) < 0.12 ||
                                                  Math.Abs(Math.Sin(ly * 2.4f * Math.PI)) < 0.15;
                                    if (mortar) BlendPixel(idx, Ink, 0.35f);
                                }
                            }

                            // Outer deck ink border
                            float sd = Math.Max(Math.Abs(lx) - hx, Math.Abs(ly) - hy);
                            float outA = Clamp01(1f - Math.Abs(sd + 0.06f) * PixelsPerUnit / 1.6f);
                            if (outA > 0f) BlendPixel(idx, Ink, outA);

                            // Inner parapet ink line
                            if (Math.Abs(lx) < hx - 0.05f)
                            {
                                float sd2 = Math.Max(Math.Abs(lx) - hx, Math.Abs(ly) - (hy - 0.6f));
                                float inA = 0.80f * Clamp01(1f - Math.Abs(sd2) * PixelsPerUnit / 1.3f);
                                if (inA > 0f) BlendPixel(idx, Ink, inA);
                            }
                        }
                    }

                    // Flared stone abutments at the four bridge corners rotated into world space
                    for (int sx = -1; sx <= 1; sx += 2)
                    {
                        for (int sy = -1; sy <= 1; sy += 2)
                        {
                            float ax = sx * hx;
                            float ay = sy * hy;
                            float bx = sx * (hx + 0.75f);
                            float by = sy * (hy + 0.70f);
                            DrawLine(cx + ax * cosA - ay * sinA, cy + ax * sinA + ay * cosA,
                                     cx + bx * cosA - by * sinA, cy + bx * sinA + by * cosA,
                                     0.06f, Ink, 0.95f);
                        }
                    }
                }
                else // Ford
                {
                    for (int py = y0; py <= y1; py++)
                    {
                        float wy = (py + 0.5f) * invPpu + Y0;
                        float dy = wy - cy;
                        int row = py * TexW;

                        for (int px = x0; px <= x1; px++)
                        {
                            float wx = (px + 0.5f) * invPpu + X0;
                            float dx = wx - cx;
                            float lx = dx * cosA + dy * sinA;
                            float ly = -dx * sinA + dy * cosA;
                            if (Math.Abs(lx) > hx || Math.Abs(ly) > hy) continue;
                            int idx = row + px;

                            if (_rdistBuf[idx] <= 0.30f)
                            {
                                // Blend river water tint softly under sandy ford wash
                                BlendPixel(idx, pal.RiverShallow, 0.25f);
                                BlendPixel(idx, FordSand, 0.62f);
                            }
                            else
                            {
                                BlendPixel(idx, RoadFill, 0.50f);
                            }
                        }
                    }

                    // Stepping stones across the ford channel
                    for (int k = 0; k < 26; k++)
                    {
                        float lx = (float)(rng.NextDouble() * (hx * 1.4f) - hx * 0.7f);
                        float ly = (float)(rng.NextDouble() * (hy * 1.5f) - hy * 0.75f);
                        float wx = cx + lx * cosA - ly * sinA;
                        float wy = cy + lx * sinA + ly * cosA;
                        if (layout.WaterSignedDistance(new Vector2(wx, wy)) < 0f)
                        {
                            float rr = 0.18f + (float)rng.NextDouble() * 0.14f;
                            StampRock(wx, wy, rr, (float)(rng.NextDouble() * 6.283185));
                        }
                    }

                    // Dashed ink boundary markers along the ford edges
                    for (int s = -1; s <= 1; s += 2)
                    {
                        float ly = s * (hy - 0.25f);
                        for (float dx = -hx + 0.35f; dx < hx - 0.35f; dx += 0.70f)
                        {
                            float dx2 = Math.Min(hx - 0.25f, dx + 0.35f);
                            DrawLine(cx + dx * cosA - ly * sinA, cy + dx * sinA + ly * cosA,
                                     cx + dx2 * cosA - ly * sinA, cy + dx2 * sinA + ly * cosA,
                                     0.05f, Ink, 0.80f);
                        }
                    }
                }
            }
        }

        private static void PaintTreesAndRocks(MapLayout layout, System.Random rng, BiomePalette pal)
        {
            var trees = new List<TreeStamp>(2048);

            // Forest canopy trees on jittered hex lattice
            const float sp = 0.95f;
            const float rowStep = sp * 0.86f;
            int rowIdx = 0;
            for (float yy = 0.2f; yy < MH - 0.2f; yy += rowStep, rowIdx++)
            {
                float xOff = (rowIdx & 1) != 0 ? 0.5f * sp : 0f;
                for (float xx = 0.2f; xx < MW - 0.2f; xx += sp)
                {
                    float x = xx + xOff + (float)(rng.NextDouble() * 0.60 - 0.30);
                    float y = yy + (float)(rng.NextDouble() * 0.50 - 0.25);
                    int px = (int)((x - X0) * PixelsPerUnit);
                    int py = (int)((y - Y0) * PixelsPerUnit);
                    if (px < 0 || px >= TexW || py < 0 || py >= TexH) continue;

                    int idx = py * TexW + px;
                    if (_terrBuf[idx] == (byte)TerrainType.Forest && _forestBuf[idx] < 0.93f)
                    {
                        int fId = _fidBuf[idx];
                        bool pine = fId >= 0 && fId < layout.Forests.Count
                            ? layout.Forests[fId].pine
                            : (layout.BiomeId >= 0 && rng.NextDouble() < layout.PineRatio);
                        trees.Add(new TreeStamp
                        {
                            x = x,
                            y = y,
                            r = 0.48f + (float)rng.NextDouble() * 0.18f,
                            phase = (float)(rng.NextDouble() * 6.283185),
                            pine = pine,
                            dark = rng.NextDouble() < 0.30
                        });
                    }
                }
            }

            // Decorative lone trees / copses from layout.Decor
            for (int i = 0; i < layout.Decor.Count; i++)
            {
                Decor d = layout.Decor[i];
                if (d.kind == DecorKind.Tree || d.kind == DecorKind.PineTree ||
                    d.kind == DecorKind.Pine || d.kind == DecorKind.Palm ||
                    d.kind == DecorKind.Cactus || d.kind == DecorKind.Reeds)
                {
                    trees.Add(new TreeStamp
                    {
                        x = d.pos.x,
                        y = d.pos.y,
                        r = d.kind == DecorKind.Cactus || d.kind == DecorKind.Reeds ? d.radius * 0.72f : d.radius,
                        phase = d.phase,
                        pine = d.kind == DecorKind.PineTree || d.kind == DecorKind.Pine || d.kind == DecorKind.Cactus,
                        dark = d.dark
                    });
                }
            }

            // Painter's algorithm: northern (higher Y) trees first so southern crowns overlap naturally
            trees.Sort((a, b) => b.y.CompareTo(a.y));

            for (int i = 0; i < trees.Count; i++)
            {
                TreeStamp t = trees[i];
                StampTree(t.x, t.y, t.r, t.phase, t.pine, t.dark, pal);
            }

            // Decorative rock clusters
            for (int i = 0; i < layout.Decor.Count; i++)
            {
                Decor d = layout.Decor[i];
                if (d.kind == DecorKind.Rock)
                {
                    StampRock(d.pos.x, d.pos.y, d.radius, d.phase);
                }
            }
        }

        private static void StampTree(float cx, float cy, float r, float phase, bool pine, bool dark, BiomePalette pal)
        {
            const float invPpu = 1f / PixelsPerUnit;
            int x0 = Mathf.Max(0, Mathf.FloorToInt((cx - r * 1.5f - X0) * PixelsPerUnit));
            int x1 = Mathf.Min(TexW - 1, Mathf.CeilToInt((cx + r * 1.5f - X0) * PixelsPerUnit));
            int y0 = Mathf.Max(0, Mathf.FloorToInt((cy - r * 1.6f - Y0) * PixelsPerUnit));
            int y1 = Mathf.Min(TexH - 1, Mathf.CeilToInt((cy + r * 1.3f - Y0) * PixelsPerUnit));

            int lobes = pine ? 9 : 5;
            float amp = pine ? 0.20f : 0.06f;
            Color baseCol = pine ? pal.PineBase : pal.DeciduousBase;
            if (dark) baseCol *= 0.85f;
            float invLitSpan = 1f / (r * 2.2f);
            float shOff = r * 0.35f;

            for (int py = y0; py <= y1; py++)
            {
                float dy = (py + 0.5f) * invPpu + Y0 - cy;
                float sy = dy + shOff;
                int row = py * TexW;

                for (int px = x0; px <= x1; px++)
                {
                    float dx = (px + 0.5f) * invPpu + X0 - cx;
                    int idx = row + px;

                    // Soft SE drop shadow
                    float sx = dx - shOff;
                    float sd = (float)Math.Sqrt(sx * sx + sy * sy);
                    if (sd < r * (1f + amp + 0.08f))
                    {
                        float sth = (float)Math.Atan2(sy, sx);
                        float srr = r * (1f + amp * (float)Math.Sin(lobes * sth + phase));
                        float shA = 0.38f * Clamp01((srr - sd) * PixelsPerUnit);
                        if (shA > 0f) BlendPixel(idx, TreeShadow, shA);
                    }

                    // Canopy body + NW lighting + ink outline
                    float d = (float)Math.Sqrt(dx * dx + dy * dy);
                    if (d > r * (1f + amp + 0.14f)) continue;

                    float th = (float)Math.Atan2(dy, dx);
                    float rr = r * (1f + amp * (float)Math.Sin(lobes * th + phase));
                    float inside = Clamp01((rr - d) * PixelsPerUnit + 0.5f);

                    if (inside > 0f)
                    {
                        float lit = Clamp01(0.5f + (-dx + dy) * invLitSpan);
                        float shade = 0.78f + 0.42f * lit;
                        float cr = baseCol.r * shade;
                        float cg = baseCol.g * shade;
                        float cb = baseCol.b * shade;

                        _rBuf[idx] = _rBuf[idx] * (1f - inside) + cr * inside;
                        _gBuf[idx] = _gBuf[idx] * (1f - inside) + cg * inside;
                        _bBuf[idx] = _bBuf[idx] * (1f - inside) + cb * inside;
                    }

                    if (d < rr + 0.05f)
                    {
                        float ringA = 0.85f * Clamp01(1f - Math.Abs(d - rr + 0.035f) * PixelsPerUnit / 1.4f);
                        if (ringA > 0f) BlendPixel(idx, Ink, ringA);
                    }

                    // Subtle inner crown ink stroke on deciduous trees
                    if (!pine && dx > -r * 0.2f && dy < r * 0.1f)
                    {
                        float id = (float)Math.Sqrt((dx + r * 0.25f) * (dx + r * 0.25f) + (dy - r * 0.1f) * (dy - r * 0.1f));
                        float inA = 0.35f * Clamp01(1f - Math.Abs(id - r * 0.45f) * PixelsPerUnit / 1.2f);
                        if (inA > 0f) BlendPixel(idx, Ink, inA);
                    }
                }
            }
        }

        private static void StampRock(float cx, float cy, float r, float phase)
        {
            const float invPpu = 1f / PixelsPerUnit;
            int x0 = Mathf.Max(0, Mathf.FloorToInt((cx - r * 1.45f - X0) * PixelsPerUnit));
            int x1 = Mathf.Min(TexW - 1, Mathf.CeilToInt((cx + r * 1.45f - X0) * PixelsPerUnit));
            int y0 = Mathf.Max(0, Mathf.FloorToInt((cy - r * 1.45f - Y0) * PixelsPerUnit));
            int y1 = Mathf.Min(TexH - 1, Mathf.CeilToInt((cy + r * 1.45f - Y0) * PixelsPerUnit));

            for (int py = y0; py <= y1; py++)
            {
                float dy = (py + 0.5f) * invPpu + Y0 - cy;
                int row = py * TexW;
                for (int px = x0; px <= x1; px++)
                {
                    float dx = (px + 0.5f) * invPpu + X0 - cx;
                    float d = (float)Math.Sqrt(dx * dx + (dy * 1.3f) * (dy * 1.3f));
                    if (d > r * 1.35f) continue;

                    float th = (float)Math.Atan2(dy, dx);
                    float rr = r * (1f + 0.18f * (float)Math.Sin(3f * th + phase) + 0.08f * (float)Math.Sin(7f * th));
                    int idx = row + px;

                    float fillA = Clamp01((rr - d) * PixelsPerUnit);
                    if (fillA > 0f)
                    {
                        BlendPixel(idx, RockBase, fillA);
                        if (dx - dy > r * 0.25f)
                            BlendPixel(idx, RockShade, 0.60f * fillA);
                    }

                    float ringA = 0.90f * Clamp01(1f - Math.Abs(d - rr) * PixelsPerUnit / 1.3f);
                    if (ringA > 0f) BlendPixel(idx, Ink, ringA);
                }
            }
        }

    }
}
