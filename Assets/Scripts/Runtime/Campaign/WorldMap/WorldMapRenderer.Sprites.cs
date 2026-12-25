using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

namespace WarGame.Campaign
{
    public partial class WorldMapRenderer
    {
        private static Sprite GetSpriteForTier(FiefTier tier)
        {
            switch (tier)
            {
                case FiefTier.Capital: return _capitalCrownSprite;
                case FiefTier.City: return _cityBastionSprite;
                case FiefTier.Town: return _townKeepSprite;
                default: return _villageDotSprite;
            }
        }

        public static Color ParseHexColor(string hex, Color fallback)
        {
            if (string.IsNullOrWhiteSpace(hex)) return fallback;
            string s = hex.Trim();
            if (!s.StartsWith("#")) s = "#" + s;
            return ColorUtility.TryParseHtmlString(s, out Color parsed) ? parsed : fallback;
        }

        private static Color ShiftColorDeterministically(Color baseCol, int seed)
        {
            Color.RGBToHSV(baseCol, out float h, out float s, out float v);
            float hueShift = (((Mathf.Abs(seed) * 73) % 100) / 100f - 0.5f) * 0.22f;
            float valShift = (((Mathf.Abs(seed) * 29) % 100) / 100f - 0.5f) * 0.18f;
            h = (h + hueShift + 1f) % 1f;
            s = Mathf.Clamp(s + 0.08f, 0.32f, 0.82f);
            v = Mathf.Clamp(v + valShift, 0.42f, 0.88f);
            return Color.HSVToRGB(h, s, v);
        }

        private static Color32 ToColor32WithAlpha(Color c, byte alpha)
        {
            return new Color32(
                (byte)Mathf.Clamp(Mathf.RoundToInt(c.r * 255f), 0, 255),
                (byte)Mathf.Clamp(Mathf.RoundToInt(c.g * 255f), 0, 255),
                (byte)Mathf.Clamp(Mathf.RoundToInt(c.b * 255f), 0, 255),
                alpha);
        }

        private static string FormatSpacedUppercase(string name)
        {
            if (string.IsNullOrEmpty(name)) return string.Empty;
            string upper = name.ToUpperInvariant();
            var sb = new StringBuilder(upper.Length * 2);
            for (int i = 0; i < upper.Length; i++)
            {
                if (i > 0) sb.Append(' ');
                sb.Append(upper[i]);
            }
            return sb.ToString();
        }

        private static float SmoothStep01(float edge0, float edge1, float x)
        {
            float t = (x - edge0) / (edge1 - edge0);
            if (t <= 0f) return 0f;
            if (t >= 1f) return 1f;
            return t * t * (3f - 2f * t);
        }

        private static float LineCov(float dist, float halfWidth)
        {
            if (dist <= halfWidth) return 1f;
            float aa = halfWidth * 0.75f + 0.025f;
            if (dist >= halfWidth + aa) return 0f;
            return 1f - (dist - halfWidth) / aa;
        }

        private static bool PointInTri(float px, float py, float ax, float ay, float bx, float by, float cx, float cy)
        {
            float d1 = (px - bx) * (ay - by) - (ax - bx) * (py - by);
            float d2 = (px - cx) * (by - cy) - (bx - cx) * (py - cy);
            float d3 = (px - ax) * (cy - ay) - (cx - ax) * (py - ay);
            bool hasNeg = (d1 < 0f) || (d2 < 0f) || (d3 < 0f);
            bool hasPos = (d1 > 0f) || (d2 > 0f) || (d3 > 0f);
            return !(hasNeg && hasPos);
        }

        private static float DistToSegment(float px, float py, float ax, float ay, float bx, float by)
        {
            float abx = bx - ax;
            float aby = by - ay;
            float lenSq = abx * abx + aby * aby;
            float t = lenSq > 1e-6f ? Mathf.Clamp01(((px - ax) * abx + (py - ay) * aby) / lenSq) : 0f;
            float dx = px - (ax + abx * t);
            float dy = py - (ay + aby * t);
            return Mathf.Sqrt(dx * dx + dy * dy);
        }

        private static void EnsureProceduralSprites()
        {
            if (_capitalCrownSprite == null) _capitalCrownSprite = CreateCapitalCrownSprite();
            if (_cityBastionSprite == null) _cityBastionSprite = CreateCityBastionSprite();
            if (_townKeepSprite == null) _townKeepSprite = CreateTownKeepSprite();
            if (_villageDotSprite == null) _villageDotSprite = CreateVillageDotSprite();
            if (_armyBannerSprite == null) _armyBannerSprite = CreateArmyBannerSprite(isRim: false);
            if (_armyRimSprite == null) _armyRimSprite = CreateArmyBannerSprite(isRim: true);
            if (_armyShipSprite == null) _armyShipSprite = CreateArmyShipSailSprite();
            if (_armyShipHullSprite == null) _armyShipHullSprite = CreateArmyShipHullSprite();
            if (_siegeSwordsSprite == null) _siegeSwordsSprite = CreateSiegeSwordsSprite();
            if (_marketRingSprite == null) _marketRingSprite = CreateMarketRingSprite();
            if (_dustPuffSprite == null) _dustPuffSprite = CreateDustPuffSprite();
            if (_wakeRippleSprite == null) _wakeRippleSprite = CreateWakeRippleSprite();
            if (_ribbonCartoucheSprite == null) _ribbonCartoucheSprite = CreateRibbonCartoucheSprite();
            if (_compassRoseSprite == null) _compassRoseSprite = CreateCompassRoseSprite();
            if (_scaleBarSprite == null) _scaleBarSprite = CreateScaleBarSprite();
            if (_dashedLineTex == null) _dashedLineTex = CreateDashedLineTexture();
        }

        private static Sprite CreateCapitalCrownSprite()
        {
            const int s = 64;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            var px = new Color[s * s];
            Color ink = new Color(0.14f, 0.09f, 0.05f, 1f);
            Color disc = new Color(0.24f, 0.16f, 0.10f, 0.92f);

            for (int y = 0; y < s; y++)
            {
                float ny = ((y + 0.5f) / s) * 2f - 1f;
                for (int x = 0; x < s; x++)
                {
                    float nx = ((x + 0.5f) / s) * 2f - 1f;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    if (r > 0.94f) { px[y * s + x] = Color.clear; continue; }

                    bool outerRing = r >= 0.78f;
                    bool innerRing = r >= 0.70f && r < 0.78f;

                    bool crownBase = ny >= -0.42f && ny <= -0.18f && Mathf.Abs(nx) <= 0.48f;
                    bool leftPeak = nx <= -0.12f && nx >= -0.50f && ny >= -0.20f && ny <= 0.42f - Mathf.Abs(nx + 0.34f) * 2.3f;
                    bool midPeak = Mathf.Abs(nx) <= 0.22f && ny >= -0.20f && ny <= 0.54f - Mathf.Abs(nx) * 2.5f;
                    bool rightPeak = nx >= 0.12f && nx <= 0.50f && ny >= -0.20f && ny <= 0.42f - Mathf.Abs(nx - 0.34f) * 2.3f;

                    if (outerRing) px[y * s + x] = ink;
                    else if (innerRing || crownBase || leftPeak || midPeak || rightPeak) px[y * s + x] = Color.white;
                    else px[y * s + x] = disc;
                }
            }
            tex.SetPixels(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), s);
        }

        private static Sprite CreateCityBastionSprite()
        {
            const int s = 48;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            var px = new Color[s * s];
            Color ink = new Color(0.16f, 0.11f, 0.07f, 1f);

            for (int y = 0; y < s; y++)
            {
                float ny = Mathf.Abs(((y + 0.5f) / s) * 2f - 1f);
                for (int x = 0; x < s; x++)
                {
                    float nx = Mathf.Abs(((x + 0.5f) / s) * 2f - 1f);
                    float oct = Mathf.Max(Mathf.Max(nx, ny), (nx + ny) * 0.74f);
                    if (oct > 0.86f) px[y * s + x] = Color.clear;
                    else if (oct > 0.64f) px[y * s + x] = ink;
                    else if (oct < 0.24f) px[y * s + x] = ink;
                    else px[y * s + x] = Color.white;
                }
            }
            tex.SetPixels(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), s);
        }

        private static Sprite CreateTownKeepSprite()
        {
            const int s = 32;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            var px = new Color[s * s];
            Color ink = new Color(0.16f, 0.11f, 0.07f, 1f);

            for (int y = 0; y < s; y++)
            {
                float ny = Mathf.Abs(((y + 0.5f) / s) * 2f - 1f);
                for (int x = 0; x < s; x++)
                {
                    float nx = Mathf.Abs(((x + 0.5f) / s) * 2f - 1f);
                    float d = nx + ny;
                    if (d > 0.88f) px[y * s + x] = Color.clear;
                    else if (d > 0.60f) px[y * s + x] = ink;
                    else px[y * s + x] = Color.white;
                }
            }
            tex.SetPixels(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), s);
        }

        private static Sprite CreateVillageDotSprite()
        {
            const int s = 24;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            var px = new Color[s * s];
            Color ink = new Color(0.18f, 0.12f, 0.08f, 0.92f);

            for (int y = 0; y < s; y++)
            {
                float ny = ((y + 0.5f) / s) * 2f - 1f;
                for (int x = 0; x < s; x++)
                {
                    float nx = ((x + 0.5f) / s) * 2f - 1f;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    if (r > 0.82f) px[y * s + x] = Color.clear;
                    else if (r > 0.52f) px[y * s + x] = ink;
                    else px[y * s + x] = Color.white;
                }
            }
            tex.SetPixels(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), s);
        }

        private static Sprite CreateArmyBannerSprite(bool isRim)
        {
            const int w = 64;
            const int h = 76;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            var px = new Color[w * h];
            Color ink = new Color(0.12f, 0.08f, 0.05f, 1f);
            Color trim = new Color(0.96f, 0.91f, 0.78f, 1f);

            for (int y = 0; y < h; y++)
            {
                float ny = ((y + 0.5f) / h) * 2f - 1f;
                for (int x = 0; x < w; x++)
                {
                    float nx = Mathf.Abs(((x + 0.5f) / w) * 2f - 1f);
                    float maxW = ny >= 0.05f
                        ? 0.80f
                        : 0.80f * Mathf.Pow(Mathf.Clamp01((ny + 0.90f) / 0.95f), 0.72f);

                    bool inside = ny <= 0.86f && ny >= -0.90f && nx <= maxW;
                    if (!inside)
                    {
                        px[y * w + x] = Color.clear;
                        continue;
                    }

                    if (isRim)
                    {
                        px[y * w + x] = Color.white;
                        continue;
                    }

                    bool outerBorder = ny > 0.74f || (maxW - nx) < 0.11f || ny < -0.78f;
                    bool innerTrim = !outerBorder && (ny > 0.66f || (maxW - nx) < 0.17f);
                    if (outerBorder) px[y * w + x] = ink;
                    else if (innerTrim) px[y * w + x] = trim;
                    else px[y * w + x] = Color.white;
                }
            }
            tex.SetPixels(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 64f);
        }

        /// <summary>
        /// Medieval cog/caravel billowing heraldic sail & masthead pennant (white for kingdom/house color tinting).
        /// Paired with CreateArmyShipHullSprite() for a rich oak hull + vibrantly colored billowing sail.
        /// </summary>
        private static Sprite CreateArmyShipSailSprite()
        {
            const int w = 64;
            const int h = 76;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            var px = new Color[w * h];
            Color ink = new Color(0.14f, 0.09f, 0.06f, 1f);

            for (int y = 0; y < h; y++)
            {
                float ny = ((y + 0.5f) / h) * 2f - 1f; // -1 bottom, +1 top
                for (int x = 0; x < w; x++)
                {
                    float nx = ((x + 0.5f) / w) * 2f - 1f; // -1 left, +1 right

                    // Billowing main square sail curving rightward (+X bow)
                    float sailCurve = 0.22f * Mathf.Cos(((ny - 0.18f) / 0.44f) * Mathf.PI * 0.5f);
                    float sailLeft = -0.46f + sailCurve * 0.45f;
                    float sailRight = 0.44f + sailCurve;
                    bool inSail = ny >= -0.22f && ny <= 0.60f && nx >= sailLeft && nx <= sailRight;

                    // Small fluttering masthead pennant at top
                    bool inPennant = ny >= 0.66f && ny <= 0.84f && nx >= 0.0f && nx <= 0.46f &&
                                     Mathf.Abs(ny - 0.75f) <= (0.48f - nx) * 0.22f;

                    if (inSail)
                    {
                        bool edge = ny < -0.15f || ny > 0.53f || (nx - sailLeft) < 0.08f || (sailRight - nx) < 0.08f;
                        if (edge)
                        {
                            px[y * w + x] = ink;
                        }
                        else
                        {
                            // Soft wind-billow highlight shading on the sail
                            float shade = 0.82f + 0.18f * Mathf.Clamp01((nx - sailLeft) / Mathf.Max(0.1f, sailRight - sailLeft));
                            px[y * w + x] = new Color(shade, shade, shade, 1f);
                        }
                    }
                    else if (inPennant)
                    {
                        px[y * w + x] = Color.white;
                    }
                    else
                    {
                        px[y * w + x] = Color.clear;
                    }
                }
            }
            tex.SetPixels(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 64f);
        }

        /// <summary>
        /// Rich warm oak wooden hull, mast, yardarm, and white foam waterline for the medieval caravel token.
        /// Drawn untinted over the heraldic colored sail.
        /// </summary>
        private static Sprite CreateArmyShipHullSprite()
        {
            const int w = 64;
            const int h = 76;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            var px = new Color[w * h];
            Color ink = new Color(0.13f, 0.08f, 0.05f, 1f);
            Color oakLight = new Color(0.58f, 0.39f, 0.21f, 1f);
            Color oakDark = new Color(0.38f, 0.24f, 0.12f, 1f);
            Color foam = new Color(0.92f, 0.96f, 0.98f, 0.90f);

            for (int y = 0; y < h; y++)
            {
                float ny = ((y + 0.5f) / h) * 2f - 1f;
                for (int x = 0; x < w; x++)
                {
                    float nx = ((x + 0.5f) / w) * 2f - 1f;

                    // Raised medieval sterncastle (left) & forecastle (right) curving down to midships
                    float deckY = -0.32f + 0.16f * nx * nx + (nx < -0.35f ? 0.10f : 0f);
                    float keelY = -0.74f + 0.22f * nx * nx;
                    float halfBeam = 0.84f - Mathf.Max(0f, -0.45f - ny) * 0.72f;
                    bool inHull = ny <= deckY && ny >= keelY && Mathf.Abs(nx) <= halfBeam;

                    // Central wooden mast & upper yardarm
                    bool inMast = Mathf.Abs(nx) <= 0.048f && ny >= -0.36f && ny <= 0.84f;
                    bool inYard = Mathf.Abs(ny - 0.59f) <= 0.036f && Mathf.Abs(nx) <= 0.52f;
                    // Subtle white water foam line right along the keel
                    bool inFoam = ny >= keelY - 0.07f && ny < keelY + 0.02f && Mathf.Abs(nx) <= halfBeam * 0.92f;

                    if (inHull)
                    {
                        bool border = (deckY - ny) < 0.065f || (ny - keelY) < 0.065f || (halfBeam - Mathf.Abs(nx)) < 0.08f;
                        if (border) px[y * w + x] = ink;
                        else
                        {
                            float plank = Mathf.Clamp01((ny - keelY) / Mathf.Max(0.1f, deckY - keelY));
                            px[y * w + x] = Color.Lerp(oakDark, oakLight, plank);
                        }
                    }
                    else if (inFoam)
                    {
                        px[y * w + x] = foam;
                    }
                    else if (inYard || (inMast && (ny < -0.22f || ny > 0.58f)))
                    {
                        px[y * w + x] = ink;
                    }
                    else
                    {
                        px[y * w + x] = Color.clear;
                    }
                }
            }
            tex.SetPixels(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 64f);
        }

        private static Sprite CreateSiegeSwordsSprite()
        {
            const int s = 64;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            var px = new Color[s * s];
            Color ink = new Color(0.14f, 0.07f, 0.05f, 1f);
            Color crimson = new Color(0.76f, 0.16f, 0.14f, 0.96f);
            Color steel = new Color(0.98f, 0.94f, 0.84f, 1f);

            for (int y = 0; y < s; y++)
            {
                float ny = ((y + 0.5f) / s) * 2f - 1f;
                for (int x = 0; x < s; x++)
                {
                    float nx = ((x + 0.5f) / s) * 2f - 1f;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    if (r > 0.92f) { px[y * s + x] = Color.clear; continue; }

                    bool border = r > 0.76f;
                    bool blade1 = Mathf.Abs(nx - ny) < 0.11f && Mathf.Abs(nx + ny) < 1.15f;
                    bool blade2 = Mathf.Abs(nx + ny) < 0.11f && Mathf.Abs(nx - ny) < 1.15f;
                    bool guard1 = Mathf.Abs((nx + ny) + 0.52f) < 0.09f && Mathf.Abs(nx - ny) < 0.36f;
                    bool guard2 = Mathf.Abs((nx - ny) - 0.52f) < 0.09f && Mathf.Abs(nx + ny) < 0.36f;

                    if (border) px[y * s + x] = ink;
                    else if (blade1 || blade2 || guard1 || guard2) px[y * s + x] = steel;
                    else px[y * s + x] = crimson;
                }
            }
            tex.SetPixels(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), s);
        }

        private static Sprite CreateMarketRingSprite()
        {
            const int s = 48;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            var px = new Color[s * s];

            for (int y = 0; y < s; y++)
            {
                float ny = ((y + 0.5f) / s) * 2f - 1f;
                for (int x = 0; x < s; x++)
                {
                    float nx = ((x + 0.5f) / s) * 2f - 1f;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    bool ring = (r >= 0.74f && r <= 0.92f);
                    px[y * s + x] = ring ? Color.white : Color.clear;
                }
            }
            tex.SetPixels(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), s);
        }

        private static Sprite CreateDustPuffSprite()
        {
            const int s = 32;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            var px = new Color[s * s];

            for (int y = 0; y < s; y++)
            {
                float ny = ((y + 0.5f) / s) * 2f - 1f;
                for (int x = 0; x < s; x++)
                {
                    float nx = ((x + 0.5f) / s) * 2f - 1f;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    float a = Mathf.Clamp01(1f - r);
                    a = a * a;
                    px[y * s + x] = new Color(1f, 1f, 1f, a);
                }
            }
            tex.SetPixels(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), s);
        }

        private static Sprite CreateWakeRippleSprite()
        {
            const int s = 48;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            var px = new Color[s * s];

            // Crisp chevron/arc wake pointing along +X heading (trailing backward toward -X)
            for (int y = 0; y < s; y++)
            {
                float ny = ((y + 0.5f) / s) * 2f - 1f;
                for (int x = 0; x < s; x++)
                {
                    float nx = ((x + 0.5f) / s) * 2f - 1f;
                    float r = Mathf.Sqrt((nx + 0.25f) * (nx + 0.25f) + ny * ny);
                    float arc1 = Mathf.Exp(-Mathf.Pow((r - 0.55f) / 0.11f, 2f));
                    float arc2 = Mathf.Exp(-Mathf.Pow((r - 0.82f) / 0.09f, 2f)) * 0.65f;
                    float rearMask = SmoothStep01(0.35f, -0.15f, nx);
                    float a = Mathf.Clamp01((arc1 + arc2) * rearMask);
                    px[y * s + x] = new Color(1f, 1f, 1f, a);
                }
            }
            tex.SetPixels(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), s);
        }

        private static Sprite CreateRibbonCartoucheSprite()
        {
            const int w = 512;
            const int h = 72;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            var px = new Color[w * h];

            // 1:1 isotropic world coordinates: 46.0 x 6.47 world units (ppu = 512 / 46)
            const float worldW = 46f;
            const float worldH = worldW * h / w;
            const float bannerW = 35f;
            const float bannerH = 4.1f;

            for (int y = 0; y < h; y++)
            {
                float dy = ((y + 0.5f) / h - 0.5f) * worldH;
                for (int x = 0; x < w; x++)
                {
                    float dx = ((x + 0.5f) / w - 0.5f) * worldW;
                    float halfW = bannerW * 0.5f;
                    float halfH = bannerH * 0.5f;
                    float normX = dx / (halfW + 4.5f);
                    float bend = 0.62f * (1f - normX * normX);

                    bool hit = false;
                    float r = 0f, g = 0f, b = 0f;
                    float ax = Math.Abs(dx);

                    // Swallowtail ribbon tails behind main banner
                    if (ax > halfW - 1.4f && ax < halfW + 4.4f)
                    {
                        float ty = Math.Abs(dy - bend + 0.95f);
                        float notch = ax > halfW + 2.6f ? (ax - (halfW + 2.6f)) * 0.95f : -1f;
                        if (ty < bannerH * 0.42f && ty >= notch)
                        {
                            hit = true;
                            r = RibbonShade.r;
                            g = RibbonShade.g;
                            b = RibbonShade.b;

                            bool inner = ax > halfW - 1.28f && ax < halfW + 4.26f &&
                                         ty < bannerH * 0.42f - 0.12f &&
                                         (ax <= halfW + 2.6f || ty >= notch + 0.14f);
                            if (!inner)
                            {
                                r = r + (FrameInk.r - r) * 0.92f;
                                g = g + (FrameInk.g - g) * 0.92f;
                                b = b + (FrameInk.b - b) * 0.92f;
                            }
                        }
                    }

                    // Main arched banner panel
                    float sd = Math.Max(ax - halfW, Math.Abs(dy - bend) - halfH);
                    if (sd < 0f)
                    {
                        hit = true;
                        float shade = 0.50f * SmoothStep01(bannerH * 0.24f, halfH, Math.Abs(dy - bend));
                        r = RibbonFill.r + (RibbonShade.r - RibbonFill.r) * shade;
                        g = RibbonFill.g + (RibbonShade.g - RibbonFill.g) * shade;
                        b = RibbonFill.b + (RibbonShade.b - RibbonFill.b) * shade;
                    }

                    float outA = LineCov(Math.Abs(sd + 0.08f), 0.085f);
                    float sd2 = Math.Max(ax - halfW + 0.46f, Math.Abs(dy - bend) - halfH + 0.40f);
                    float inA = 0.65f * LineCov(Math.Abs(sd2), 0.038f);
                    float lineA = Math.Max(outA, inA);
                    if (lineA > 0f)
                    {
                        if (!hit)
                        {
                            r = FrameInk.r;
                            g = FrameInk.g;
                            b = FrameInk.b;
                        }
                        else
                        {
                            r = r + (FrameInk.r - r) * lineA;
                            g = g + (FrameInk.g - g) * lineA;
                            b = b + (FrameInk.b - b) * lineA;
                        }
                        hit = true;
                    }

                    px[y * w + x] = hit ? new Color(r, g, b, 1f) : Color.clear;
                }
            }

            tex.SetPixels(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), w / worldW);
        }

        private static Sprite CreateCompassRoseSprite()
        {
            const int s = 256;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            var px = new Color[s * s];

            const float R = 0.86f;
            var tips = new Vector2[8];
            var lefts = new Vector2[8];
            var rights = new Vector2[8];
            for (int k = 0; k < 8; k++)
            {
                bool cardinal = (k & 1) == 0;
                float ang = Mathf.PI * 0.5f - k * (Mathf.PI * 0.25f);
                float len = R * (cardinal ? 0.98f : 0.62f);
                float ri = R * (cardinal ? 0.17f : 0.12f);
                tips[k] = new Vector2(len * Mathf.Cos(ang), len * Mathf.Sin(ang));
                lefts[k] = new Vector2(ri * Mathf.Cos(ang + Mathf.PI * 0.25f), ri * Mathf.Sin(ang + Mathf.PI * 0.25f));
                rights[k] = new Vector2(ri * Mathf.Cos(ang - Mathf.PI * 0.25f), ri * Mathf.Sin(ang - Mathf.PI * 0.25f));
            }

            Color lightHalf = new Color(0.93f, 0.87f, 0.72f, 1f);

            for (int y = 0; y < s; y++)
            {
                float dy = ((y + 0.5f) / s) * 2f - 1f;
                for (int x = 0; x < s; x++)
                {
                    float dx = ((x + 0.5f) / s) * 2f - 1f;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    if (d > R * 1.14f) { px[y * s + x] = Color.clear; continue; }

                    Color outCol = Color.clear;

                    // Soft translucent parchment medallion inside outer ring for contrast over ocean waves
                    if (d < R * 1.05f)
                    {
                        outCol = new Color(PaperBase.r, PaperBase.g, PaperBase.b, 0.16f);
                    }

                    // Concentric inked compass rings & 32 degree ticks
                    float ringA = 0f;
                    ringA = Math.Max(ringA, 0.86f * LineCov(Math.Abs(d - R * 1.05f), 0.015f));
                    ringA = Math.Max(ringA, 0.74f * LineCov(Math.Abs(d - R * 0.95f), 0.009f));
                    ringA = Math.Max(ringA, 0.62f * LineCov(Math.Abs(d - R * 0.62f), 0.008f));
                    if (d > R * 0.95f && d < R * 1.05f)
                    {
                        double th = Math.Atan2(dy, dx);
                        if (Math.Abs(Math.Sin(th * 16.0)) < 0.12)
                            ringA = Math.Max(ringA, 0.72f);
                    }
                    if (ringA > 0f) outCol = AlphaBlend(outCol, FrameInk, ringA);

                    // Minor intercardinal rays first, then bold cardinal rays (Crimson North pointer!)
                    for (int pass = 0; pass < 2; pass++)
                    {
                        int start = pass == 0 ? 1 : 0;
                        for (int k = start; k < 8; k += 2)
                        {
                            Color darkCol = (k == 0) ? CompassRed : (pass == 0 ? new Color(0.38f, 0.25f, 0.16f, 1f) : FrameInk);
                            Color brightCol = (k == 0) ? Color.Lerp(CompassRed, lightHalf, 0.42f) : lightHalf;

                            if (PointInTri(dx, dy, 0f, 0f, tips[k].x, tips[k].y, rights[k].x, rights[k].y))
                                outCol = AlphaBlend(outCol, brightCol, 0.96f);
                            if (PointInTri(dx, dy, 0f, 0f, lefts[k].x, lefts[k].y, tips[k].x, tips[k].y))
                                outCol = AlphaBlend(outCol, darkCol, 0.95f);
                        }
                    }

                    // Crisp ink edges along all 8 star points + center pivot stud
                    float edgeA = 0f;
                    for (int k = 0; k < 8; k++)
                    {
                        float d1 = DistToSegment(dx, dy, lefts[k].x, lefts[k].y, tips[k].x, tips[k].y);
                        float d2 = DistToSegment(dx, dy, rights[k].x, rights[k].y, tips[k].x, tips[k].y);
                        edgeA = Math.Max(edgeA, LineCov(Math.Min(d1, d2), 0.008f));
                    }
                    if (d < R * 0.09f) edgeA = Math.Max(edgeA, 0.92f);
                    if (edgeA > 0f) outCol = AlphaBlend(outCol, FrameInk, edgeA * 0.92f);

                    px[y * s + x] = outCol;
                }
            }

            tex.SetPixels(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), s);
        }

        private static Color AlphaBlend(Color dst, Color src, float srcA)
        {
            float outA = srcA + dst.a * (1f - srcA);
            if (outA <= 1e-5f) return Color.clear;
            float r = (src.r * srcA + dst.r * dst.a * (1f - srcA)) / outA;
            float g = (src.g * srcA + dst.g * dst.a * (1f - srcA)) / outA;
            float b = (src.b * srcA + dst.b * dst.a * (1f - srcA)) / outA;
            return new Color(r, g, b, outA);
        }

        private static Sprite CreateScaleBarSprite()
        {
            const int w = 320;
            const int h = 16;
            const float worldW = 30f; // Exact 30.0 x 1.50 world units at localScale = 1
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            var px = new Color[w * h];

            for (int y = 0; y < h; y++)
            {
                bool borderY = y < 2 || y >= h - 2;
                for (int x = 0; x < w; x++)
                {
                    bool borderX = x < 3 || x >= w - 3;
                    if (borderX || borderY)
                    {
                        px[y * w + x] = FrameInk;
                        continue;
                    }

                    int seg = (int)((x - 3) / ((w - 6) / 6f));
                    px[y * w + x] = (seg & 1) == 0 ? FrameInk : RibbonFill;
                }
            }

            tex.SetPixels(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), w / worldW);
        }

        private static Texture2D CreateDashedLineTexture()
        {
            const int w = 16;
            const int h = 4;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Repeat
            };
            var px = new Color[w * h];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    bool dash = x < 10;
                    px[y * w + x] = dash ? Color.white : Color.clear;
                }
            }
            tex.SetPixels(px);
            tex.Apply();
            return tex;
        }

        public void Cleanup()
        {
            if (_rootGo != null)
            {
                if (Application.isPlaying) Destroy(_rootGo);
                else DestroyImmediate(_rootGo);
                _rootGo = null;
            }

            DestroyUnityAsset(ref _quadMesh);
            DestroyUnityAsset(ref _surroundMesh);
            DestroyUnityAsset(ref _mapMaterial);
            DestroyUnityAsset(ref _surroundMaterial);
            DestroyUnityAsset(ref _lineMaterial);
            DestroyUnityAsset(ref _dashedLineMaterial);
            DestroyUnityAsset(ref _provinceLutTex);
            DestroyUnityAsset(ref _surroundTex);

            _settlementMarkers.Clear();
            _kingdomLabels.Clear();
            _capitalLabels.Clear();
            _dynamicSettlementLabels.Clear();
            _armyPool.Clear();
            _siegePool.Clear();
            _tradeArcPool.Clear();
            _trailPool.Clear();
            _playerPathSegments.Clear();
            _hoverPathSegments.Clear();
            _lastTrailPosByLord.Clear();
            _renderedBannerPosByLord.Clear();
            CleanupIntelFog();
            _focusLabel = null;
            _isInitialized = false;
        }

        private static void DestroyUnityAsset<T>(ref T asset) where T : UnityEngine.Object
        {
            if (asset == null) return;
            if (Application.isPlaying) Destroy(asset);
            else DestroyImmediate(asset);
            asset = null;
        }

        private void OnDestroy()
        {
            Cleanup();
        }
    }
}
