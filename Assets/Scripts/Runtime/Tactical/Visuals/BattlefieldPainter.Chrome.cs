using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace WarGame
{
    public static partial class BattlefieldPainter
    {
        private static void PaintCompassRose(float cx, float cy, float R)
        {
            const float invPpu = 1f / PixelsPerUnit;
            int x0 = Mathf.Max(0, Mathf.FloorToInt((cx - R * 1.15f - X0) * PixelsPerUnit));
            int x1 = Mathf.Min(TexW - 1, Mathf.CeilToInt((cx + R * 1.15f - X0) * PixelsPerUnit));
            int y0 = Mathf.Max(0, Mathf.FloorToInt((cy - R * 1.15f - Y0) * PixelsPerUnit));
            int y1 = Mathf.Min(TexH - 1, Mathf.CeilToInt((cy + R * 1.15f - Y0) * PixelsPerUnit));

            // Precompute 8 star point vertices in local space
            var tips = new Vector2[8];
            var lefts = new Vector2[8];
            var rights = new Vector2[8];
            for (int k = 0; k < 8; k++)
            {
                bool cardinal = (k & 1) == 0;
                float ang = Mathf.PI * 0.5f - k * (Mathf.PI * 0.25f);
                float len = R * (cardinal ? 0.98f : 0.60f);
                float ri = R * (cardinal ? 0.16f : 0.12f);
                tips[k] = new Vector2(len * Mathf.Cos(ang), len * Mathf.Sin(ang));
                lefts[k] = new Vector2(ri * Mathf.Cos(ang + Mathf.PI * 0.25f), ri * Mathf.Sin(ang + Mathf.PI * 0.25f));
                rights[k] = new Vector2(ri * Mathf.Cos(ang - Mathf.PI * 0.25f), ri * Mathf.Sin(ang - Mathf.PI * 0.25f));
            }

            Color lightHalf = new Color(0.92f, 0.86f, 0.70f, 1f);

            for (int py = y0; py <= y1; py++)
            {
                float dy = (py + 0.5f) * invPpu + Y0 - cy;
                int row = py * TexW;
                for (int px = x0; px <= x1; px++)
                {
                    float dx = (px + 0.5f) * invPpu + X0 - cx;
                    float d = (float)Math.Sqrt(dx * dx + dy * dy);
                    if (d > R * 1.12f) continue;

                    int idx = row + px;

                    // Concentric rings
                    float ringA = 0f;
                    ringA = Math.Max(ringA, 0.80f * LineCov(Math.Abs(d - R * 1.05f), 0.050f));
                    ringA = Math.Max(ringA, 0.70f * LineCov(Math.Abs(d - R * 0.95f), 0.030f));
                    ringA = Math.Max(ringA, 0.60f * LineCov(Math.Abs(d - R * 0.62f), 0.025f));

                    // 32 degree ticks between outer rings
                    if (d > R * 0.95f && d < R * 1.05f)
                    {
                        double th = Math.Atan2(dy, dx);
                        if (Math.Abs(Math.Sin(th * 16.0)) < 0.12)
                            ringA = Math.Max(ringA, 0.70f);
                    }
                    if (ringA > 0f) BlendPixel(idx, Ink, ringA);

                    // Intercardinal (minor) rays first, then cardinal rays on top
                    for (int pass = 0; pass < 2; pass++)
                    {
                        int start = pass == 0 ? 1 : 0;
                        Color darkCol = pass == 0 ? CompassRed : Ink;
                        for (int k = start; k < 8; k += 2)
                        {
                            if (PointInTri(dx, dy, 0f, 0f, tips[k].x, tips[k].y, rights[k].x, rights[k].y))
                                BlendPixel(idx, lightHalf, 0.95f);
                            if (PointInTri(dx, dy, 0f, 0f, lefts[k].x, lefts[k].y, tips[k].x, tips[k].y))
                                BlendPixel(idx, darkCol, 0.90f);
                        }
                    }
                }
            }

            // Crisp ink edges along all 8 star points
            for (int k = 0; k < 8; k++)
            {
                DrawLine(cx + lefts[k].x, cy + lefts[k].y, cx + tips[k].x, cy + tips[k].y, 0.030f, Ink, 0.90f);
                DrawLine(cx + rights[k].x, cy + rights[k].y, cx + tips[k].x, cy + tips[k].y, 0.030f, Ink, 0.90f);
            }
        }

        private static bool ApplyRibbonPixel(float wx, float wy, float cx, float cy, float w, float h,
            ref float r, ref float g, ref float b)
        {
            bool hit = false;
            float dx = wx - cx;
            float dy = wy - cy;
            float halfW = w * 0.5f;
            float halfH = h * 0.5f;
            float normX = dx / (halfW + 4f);
            float bend = 0.55f * (1f - normX * normX);

            // Swallowtail ribbon tails behind main banner
            float ax = Math.Abs(dx);
            if (ax > halfW - 1.2f && ax < halfW + 3.5f)
            {
                float ty = Math.Abs(dy - bend + 0.9f);
                float notch = ax > halfW + 2.2f ? (ax - (halfW + 2.2f)) * 0.9f : -1f;
                if (ty < h * 0.42f && ty >= notch)
                {
                    hit = true;
                    r = RibbonShade.r;
                    g = RibbonShade.g;
                    b = RibbonShade.b;

                    bool inner = ax > halfW - 1.12f && ax < halfW + 3.42f &&
                                 ty < h * 0.42f - 0.08f &&
                                 (ax <= halfW + 2.2f || ty >= notch + 0.10f);
                    if (!inner)
                    {
                        r = r + (Ink.r - r) * 0.90f;
                        g = g + (Ink.g - g) * 0.90f;
                        b = b + (Ink.b - b) * 0.90f;
                    }
                }
            }

            // Main arched banner panel
            float sd = Math.Max(ax - halfW, Math.Abs(dy - bend) - halfH);
            if (sd < 0f)
            {
                hit = true;
                float shade = 0.5f * MapLayout.SmoothStep(h * 0.25f, halfH, Math.Abs(dy - bend));
                r = RibbonFill.r + (RibbonShade.r - RibbonFill.r) * shade;
                g = RibbonFill.g + (RibbonShade.g - RibbonFill.g) * shade;
                b = RibbonFill.b + (RibbonShade.b - RibbonFill.b) * shade;
            }

            float outA = LineCov(Math.Abs(sd + 0.07f), 0.07f);
            float sd2 = Math.Max(ax - halfW + 0.40f, Math.Abs(dy - bend) - halfH + 0.35f);
            float inA = 0.60f * LineCov(Math.Abs(sd2), 0.025f);
            float lineA = Math.Max(outA, inA);
            if (lineA > 0f)
            {
                hit = true;
                r = r + (Ink.r - r) * lineA;
                g = g + (Ink.g - g) * lineA;
                b = b + (Ink.b - b) * lineA;
            }

            return hit;
        }

        private static void ApplyScaleBarPixel(float wx, float wy, float x0, float y0,
            ref float r, ref float g, ref float b)
        {
            const float barW = 20f;
            const float halfH = 0.25f;
            float lx = wx - x0;
            float ly = wy - y0;

            if (lx >= 0f && lx <= barW && Math.Abs(ly) <= halfH)
            {
                int seg = (int)(lx / 2.5f);
                Color c = (seg & 1) == 0 ? Ink : RibbonFill;
                r = r + (c.r - r) * 0.90f;
                g = g + (c.g - g) * 0.90f;
                b = b + (c.b - b) * 0.90f;
            }

            float sd = Math.Max(Math.Max(-lx, lx - barW), Math.Abs(ly) - (halfH + 0.02f));
            float borderA = LineCov(Math.Abs(sd), 0.032f);
            if (borderA > 0f)
            {
                r = r + (Ink.r - r) * borderA;
                g = g + (Ink.g - g) * borderA;
                b = b + (Ink.b - b) * borderA;
            }
        }

        private static void DrawLine(float x0, float y0, float x1, float y1, float halfWidth, Color col, float alpha)
        {
            const float invPpu = 1f / PixelsPerUnit;
            float pad = halfWidth + 0.16f;
            int px0 = Mathf.Max(0, Mathf.FloorToInt((Math.Min(x0, x1) - pad - X0) * PixelsPerUnit));
            int px1 = Mathf.Min(TexW - 1, Mathf.CeilToInt((Math.Max(x0, x1) + pad - X0) * PixelsPerUnit));
            int py0 = Mathf.Max(0, Mathf.FloorToInt((Math.Min(y0, y1) - pad - Y0) * PixelsPerUnit));
            int py1 = Mathf.Min(TexH - 1, Mathf.CeilToInt((Math.Max(y0, y1) + pad - Y0) * PixelsPerUnit));

            float abx = x1 - x0;
            float aby = y1 - y0;
            float invLenSq = 1f / Math.Max(1e-6f, abx * abx + aby * aby);

            for (int py = py0; py <= py1; py++)
            {
                float wy = (py + 0.5f) * invPpu + Y0;
                int row = py * TexW;
                for (int px = px0; px <= px1; px++)
                {
                    float wx = (px + 0.5f) * invPpu + X0;
                    float t = ((wx - x0) * abx + (wy - y0) * aby) * invLenSq;
                    if (t < 0f) t = 0f;
                    else if (t > 1f) t = 1f;

                    float dx = wx - (x0 + t * abx);
                    float dy = wy - (y0 + t * aby);
                    float d = (float)Math.Sqrt(dx * dx + dy * dy);
                    float cov = LineCov(d, halfWidth);
                    if (cov > 0f)
                    {
                        BlendPixel(row + px, col, alpha * cov);
                    }
                }
            }
        }

        private static void BlendPixel(int idx, Color col, float a)
        {
            if (a <= 0f) return;
            if (a >= 1f)
            {
                _rBuf[idx] = col.r;
                _gBuf[idx] = col.g;
                _bBuf[idx] = col.b;
                return;
            }
            float inv = 1f - a;
            _rBuf[idx] = _rBuf[idx] * inv + col.r * a;
            _gBuf[idx] = _gBuf[idx] * inv + col.g * a;
            _bBuf[idx] = _bBuf[idx] * inv + col.b * a;
        }

        private static bool PointInTri(float px, float py, float ax, float ay, float bx, float by, float cx, float cy)
        {
            float d1 = (px - bx) * (ay - by) - (ax - bx) * (py - by);
            float d2 = (px - cx) * (by - cy) - (bx - cx) * (py - cy);
            float d3 = (px - ax) * (cy - ay) - (cx - ax) * (py - ay);
            bool hasNeg = d1 < 0f || d2 < 0f || d3 < 0f;
            bool hasPos = d1 > 0f || d2 > 0f || d3 > 0f;
            return !(hasNeg && hasPos);
        }

        private static float LineCov(float dist, float halfWidth)
        {
            float v = (halfWidth - dist) * PixelsPerUnit + 0.5f;
            return v <= 0f ? 0f : (v >= 1f ? 1f : v);
        }

        private static float Clamp01(float v) => v <= 0f ? 0f : (v >= 1f ? 1f : v);

        private static float Clamp(float v, float lo, float hi) => v <= lo ? lo : (v >= hi ? hi : v);
    }
}
