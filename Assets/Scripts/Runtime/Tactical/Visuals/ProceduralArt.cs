using System.Collections.Generic;
using UnityEngine;

namespace WarGame
{
    /// <summary>
    /// Generates and caches crisp procedural sprites for unit counters, heraldic icons,
    /// chevrons, couriers, arrows, and UI elements without external texture assets.
    /// </summary>
    public static class ProceduralArt
    {
        private static Sprite _whitePixel;
        private static Sprite _unitCounter;
        private static Sprite _selectionFrame;
        private static Sprite _facingChevron;
        private static Sprite _courierDiamond;
        private static Sprite _courierDot;
        private static Sprite _pulseRing;
        private static Sprite _arrowStreak;
        private static Sprite _circleRing;
        private static Sprite _solidDisc;
        private static Material _solidLineMat;
        private static Material _dashedLineMat;
        private static readonly Dictionary<UnitType, Sprite> _unitIcons = new Dictionary<UnitType, Sprite>();
        private static Font _cachedFont;

        public static Font GetGameFont()
        {
            if (_cachedFont != null) return _cachedFont;

            try
            {
                _cachedFont = Font.CreateDynamicFontFromOSFont("Georgia", 16);
            }
            catch
            {
                _cachedFont = null;
            }

            if (_cachedFont == null)
            {
                _cachedFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            }
            return _cachedFont;
        }

        public static Sprite GetWhitePixel()
        {
            if (_whitePixel != null) return _whitePixel;
            Texture2D tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            Color[] cols = { Color.white, Color.white, Color.white, Color.white };
            tex.SetPixels(cols);
            tex.Apply();
            _whitePixel = Sprite.Create(tex, new Rect(0, 0, 2, 2), new Vector2(0.5f, 0.5f), 2f);
            return _whitePixel;
        }

        /// <summary>
        /// Returns a 1x2 world-unit beveled parchment/ink counter sprite (base width=1 along +X depth, height=2 along Y frontage).
        /// </summary>
        public static Sprite GetUnitCounterSprite()
        {
            if (_unitCounter != null) return _unitCounter;
            const int w = 64;
            const int h = 128;
            Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Bilinear;

            Color[] px = new Color[w * h];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    bool outerBorder = x < 4 || x >= w - 4 || y < 5 || y >= h - 5;
                    bool innerHighlight = !outerBorder && (x < 6 || x >= w - 6 || y < 7 || y >= h - 7);
                    bool frontStripe = !outerBorder && x >= w - 10;

                    Color c;
                    if (outerBorder)
                        c = new Color(0.14f, 0.11f, 0.08f, 1f);
                    else if (frontStripe)
                        c = new Color(0.95f, 0.90f, 0.78f, 1f);
                    else if (innerHighlight)
                        c = new Color(0.92f, 0.88f, 0.78f, 1f);
                    else
                        c = Color.white;

                    px[y * w + x] = c;
                }
            }

            tex.SetPixels(px);
            tex.Apply();
            _unitCounter = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 64f);
            return _unitCounter;
        }

        public static Sprite GetSelectionFrameSprite()
        {
            if (_selectionFrame != null) return _selectionFrame;
            const int w = 64;
            const int h = 128;
            Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Bilinear;

            Color[] px = new Color[w * h];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    bool edge = x < 4 || x >= w - 4 || y < 4 || y >= h - 4;
                    px[y * w + x] = edge ? Color.white : new Color(1f, 1f, 1f, 0f);
                }
            }

            tex.SetPixels(px);
            tex.Apply();
            _selectionFrame = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 64f);
            return _selectionFrame;
        }

        /// <summary>
        /// Right-pointing (+X) triangle chevron indicating unit front facing.
        /// </summary>
        public static Sprite GetFacingChevronSprite()
        {
            if (_facingChevron != null) return _facingChevron;
            const int s = 32;
            Texture2D tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Bilinear;

            Color[] px = new Color[s * s];
            for (int y = 0; y < s; y++)
            {
                float ny = Mathf.Abs((y + 0.5f) / s - 0.5f) * 2f; // 0 at center, 1 at top/bottom
                for (int x = 0; x < s; x++)
                {
                    float nx = (x + 0.5f) / s; // 0 left, 1 right tip
                    bool inside = nx >= 0.15f && (1f - nx) / 0.85f >= ny;
                    bool border = inside && ((1f - nx) / 0.85f - ny < 0.18f || nx < 0.28f);
                    if (!inside)
                        px[y * s + x] = Color.clear;
                    else
                        px[y * s + x] = border ? new Color(0.12f, 0.10f, 0.08f, 1f) : Color.white;
                }
            }

            tex.SetPixels(px);
            tex.Apply();
            _facingChevron = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), 32f);
            return _facingChevron;
        }

        public static Sprite GetCourierDiamondSprite()
        {
            if (_courierDiamond != null) return _courierDiamond;
            const int s = 32;
            Texture2D tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Bilinear;

            Color[] px = new Color[s * s];
            for (int y = 0; y < s; y++)
            {
                float dy = Mathf.Abs((y + 0.5f) / s - 0.5f) * 2f;
                for (int x = 0; x < s; x++)
                {
                    float dx = Mathf.Abs((x + 0.5f) / s - 0.5f) * 2f;
                    float manhattan = dx + dy;
                    if (manhattan <= 0.92f)
                        px[y * s + x] = manhattan > 0.68f ? new Color(0.15f, 0.11f, 0.07f, 1f) : Color.white;
                    else
                        px[y * s + x] = Color.clear;
                }
            }

            tex.SetPixels(px);
            tex.Apply();
            _courierDiamond = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), 32f);
            return _courierDiamond;
        }

        /// <summary>
        /// High-contrast rimmed circular dot sprite for minimalist moving couriers (no text timers).
        /// </summary>
        public static Sprite GetCourierDotSprite()
        {
            if (_courierDot != null) return _courierDot;
            const int s = 32;
            Texture2D tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Bilinear;

            Color[] px = new Color[s * s];
            for (int y = 0; y < s; y++)
            {
                float dy = ((y + 0.5f) / s - 0.5f) * 2f;
                for (int x = 0; x < s; x++)
                {
                    float dx = ((x + 0.5f) / s - 0.5f) * 2f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    if (r <= 0.62f)
                        px[y * s + x] = Color.white;
                    else if (r <= 0.88f)
                        px[y * s + x] = new Color(0.08f, 0.06f, 0.05f, 1f);
                    else if (r <= 0.98f)
                        px[y * s + x] = new Color(1f, 1f, 1f, 0.35f);
                    else
                        px[y * s + x] = Color.clear;
                }
            }

            tex.SetPixels(px);
            tex.Apply();
            _courierDot = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), 32f);
            return _courierDot;
        }

        /// <summary>
        /// Clean continuous ring sprite for subtle courier-arrival confirmation pulse.
        /// </summary>
        public static Sprite GetPulseRingSprite()
        {
            if (_pulseRing != null) return _pulseRing;
            const int s = 64;
            Texture2D tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Bilinear;

            Color[] px = new Color[s * s];
            for (int y = 0; y < s; y++)
            {
                float dy = ((y + 0.5f) / s - 0.5f) * 2f;
                for (int x = 0; x < s; x++)
                {
                    float dx = ((x + 0.5f) / s - 0.5f) * 2f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float dist = Mathf.Abs(r - 0.88f);
                    float alpha = Mathf.Clamp01(1f - dist / 0.11f);
                    px[y * s + x] = new Color(1f, 1f, 1f, alpha);
                }
            }

            tex.SetPixels(px);
            tex.Apply();
            _pulseRing = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), 32f);
            return _pulseRing;
        }

        public static Material GetSolidLineMaterial()
        {
            if (_solidLineMat != null) return _solidLineMat;
            Shader sh = Shader.Find("Sprites/Default");
            _solidLineMat = new Material(sh);
            return _solidLineMat;
        }

        /// <summary>
        /// Repeating dashed texture material for pending courier orders and polygon area outlines.
        /// Use with LineRenderer.textureMode = LineTextureMode.Tile.
        /// </summary>
        public static Material GetDashedLineMaterial()
        {
            if (_dashedLineMat != null) return _dashedLineMat;
            const int w = 16;
            const int h = 2;
            Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Point;
            tex.wrapMode = TextureWrapMode.Repeat;

            Color[] px = new Color[w * h];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    px[y * w + x] = x < 9 ? Color.white : Color.clear;
                }
            }
            tex.SetPixels(px);
            tex.Apply();

            Shader sh = Shader.Find("Sprites/Default");
            _dashedLineMat = new Material(sh);
            _dashedLineMat.mainTexture = tex;
            return _dashedLineMat;
        }

        public static Sprite GetArrowStreakSprite()
        {
            if (_arrowStreak != null) return _arrowStreak;
            const int w = 32;
            const int h = 16;
            Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Bilinear;

            Color[] px = new Color[w * h];
            for (int y = 0; y < h; y++)
            {
                float dy = Mathf.Abs((y + 0.5f) / h - 0.5f) * 2f;
                for (int x = 0; x < w; x++)
                {
                    float nx = (x + 0.5f) / w;
                    bool shaft = dy < 0.22f && nx < 0.85f;
                    bool head = nx >= 0.65f && dy <= (1f - nx) / 0.35f;
                    px[y * w + x] = (shaft || head) ? Color.white : Color.clear;
                }
            }

            tex.SetPixels(px);
            tex.Apply();
            _arrowStreak = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 32f);
            return _arrowStreak;
        }

        public static Sprite GetCircleRingSprite()
        {
            if (_circleRing != null) return _circleRing;
            const int s = 128;
            Texture2D tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Bilinear;

            Color[] px = new Color[s * s];
            for (int y = 0; y < s; y++)
            {
                float dy = ((y + 0.5f) / s - 0.5f) * 2f;
                for (int x = 0; x < s; x++)
                {
                    float dx = ((x + 0.5f) / s - 0.5f) * 2f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float angle = Mathf.Atan2(dy, dx);
                    bool dash = Mathf.Sin(angle * 24f) > -0.25f;
                    float alpha = (r >= 0.93f && r <= 0.99f && dash) ? 1f : 0f;
                    px[y * s + x] = new Color(1f, 1f, 1f, alpha);
                }
            }

            tex.SetPixels(px);
            tex.Apply();
            _circleRing = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), 64f);
            return _circleRing;
        }

        public static Sprite GetSolidDiscSprite()
        {
            if (_solidDisc != null) return _solidDisc;
            const int s = 64;
            Texture2D tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Bilinear;

            Color[] px = new Color[s * s];
            for (int y = 0; y < s; y++)
            {
                float dy = ((y + 0.5f) / s - 0.5f) * 2f;
                for (int x = 0; x < s; x++)
                {
                    float dx = ((x + 0.5f) / s - 0.5f) * 2f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01((1f - r) * 8f);
                    px[y * s + x] = new Color(1f, 1f, 1f, a);
                }
            }

            tex.SetPixels(px);
            tex.Apply();
            _solidDisc = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), 64f);
            return _solidDisc;
        }

        /// <summary>
        /// Draws a NATO-inspired medieval heraldic emblem (64x64) for each unit type.
        /// Orientation: upright in icon local space (up = +Y, right = +X).
        /// </summary>
        public static Sprite GetUnitIconSprite(UnitType type)
        {
            if (_unitIcons.TryGetValue(type, out Sprite existing) && existing != null)
                return existing;

            const int s = 64;
            Texture2D tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Bilinear;

            Color[] px = new Color[s * s];
            for (int y = 0; y < s; y++)
            {
                float ny = ((y + 0.5f) / s) * 2f - 1f; // -1..1
                for (int x = 0; x < s; x++)
                {
                    float nx = ((x + 0.5f) / s) * 2f - 1f; // -1..1
                    bool draw = false;

                    switch (type)
                    {
                        case UnitType.Infantry:
                            // Crossed swords / saltire
                            bool d1 = Mathf.Abs(nx - ny) < 0.14f && Mathf.Abs(nx) < 0.72f;
                            bool d2 = Mathf.Abs(nx + ny) < 0.14f && Mathf.Abs(nx) < 0.72f;
                            // Crossguards
                            bool g1 = Mathf.Abs(nx + 0.35f + ny + 0.35f) < 0.10f && Mathf.Abs(nx - ny) < 0.32f;
                            bool g2 = Mathf.Abs((nx - 0.35f) - (ny + 0.35f)) < 0.10f && Mathf.Abs(nx + ny) < 0.32f;
                            draw = d1 || d2 || g1 || g2;
                            break;

                        case UnitType.Archers:
                            // Medieval longbow arc + vertical arrow
                            float bowR = Mathf.Sqrt((nx + 0.35f) * (nx + 0.35f) + ny * ny);
                            bool bow = Mathf.Abs(bowR - 0.72f) < 0.10f && nx > -0.25f && Mathf.Abs(ny) < 0.78f;
                            bool bowString = Mathf.Abs(nx + 0.12f) < 0.05f && Mathf.Abs(ny) < 0.72f;
                            bool arrowShaft = Mathf.Abs(ny) < 0.07f && nx > -0.45f && nx < 0.72f;
                            bool arrowHead = nx >= 0.50f && nx <= 0.80f && Mathf.Abs(ny) <= (0.80f - nx) * 0.9f;
                            draw = bow || bowString || arrowShaft || arrowHead;
                            break;

                        case UnitType.Cavalry:
                            // NATO diagonal cavalry slash + bold chevron spur
                            bool diag = Mathf.Abs(nx * 0.85f - ny * 0.85f) < 0.15f && Mathf.Abs(nx) < 0.82f && Mathf.Abs(ny) < 0.82f;
                            bool lanceTip = nx + ny > 0.95f && Mathf.Abs(nx - ny) < 0.25f && nx < 0.85f && ny < 0.85f;
                            bool spur = Mathf.Abs(nx + 0.32f) < 0.12f && ny > -0.45f && ny < 0.15f;
                            draw = diag || lanceTip || spur;
                            break;

                        case UnitType.Commander:
                            // 3-peak heraldic crown
                            bool baseBar = ny > -0.58f && ny < -0.34f && Mathf.Abs(nx) < 0.68f;
                            bool leftPeak = nx < -0.15f && nx > -0.68f && ny >= -0.35f && ny <= 0.55f - Mathf.Abs(nx + 0.45f) * 2.1f;
                            bool midPeak = Mathf.Abs(nx) < 0.28f && ny >= -0.35f && ny <= 0.68f - Mathf.Abs(nx) * 2.4f;
                            bool rightPeak = nx > 0.15f && nx < 0.68f && ny >= -0.35f && ny <= 0.55f - Mathf.Abs(nx - 0.45f) * 2.1f;
                            draw = baseBar || leftPeak || midPeak || rightPeak;
                            break;
                    }

                    px[y * s + x] = draw ? Color.white : Color.clear;
                }
            }

            tex.SetPixels(px);
            tex.Apply();
            Sprite spr = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), 64f);
            _unitIcons[type] = spr;
            return spr;
        }
    }
}
