using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace WarGame
{
    /// <summary>
    /// High-resolution procedural antique war-map renderer.
    /// Paints parchment, patchwork farm fields, NW-shaded & hachured hills with constant-width contours,
    /// wobbly inked woods with canopy tree glyphs, water-lined rivers, cobbled bridges, rocky fords,
    /// a compass rose, cartographic frame, title cartouche ribbon, scale bar, and burnt-edge vignette.
    /// </summary>
    public static class BattlefieldPainter
    {
        public const int PixelsPerUnit = 16;
        public const int TexW = 1792; // (106 - (-6)) * 16 = 112 * 16
        public const int TexH = 1248; // (72 - (-6)) * 16 = 78 * 16

        private const float X0 = MapLayout.SheetMinX;
        private const float X1 = MapLayout.SheetMaxX;
        private const float Y0 = MapLayout.SheetMinY;
        private const float Y1 = MapLayout.SheetMaxY;
        private const float MW = BattlefieldMap.MapWidth;
        private const float MH = BattlefieldMap.MapHeight;

        // Core antique cartography palette
        private static readonly Color Ink = new Color(0.20f, 0.14f, 0.09f, 1f);
        private static readonly Color Paper = new Color(0.89f, 0.82f, 0.65f, 1f);
        private static readonly Color RibbonFill = new Color(0.94f, 0.89f, 0.75f, 1f);
        private static readonly Color RibbonShade = new Color(0.80f, 0.72f, 0.55f, 1f);
        private static readonly Color CompassRed = new Color(0.55f, 0.22f, 0.16f, 1f);
        private static readonly Color HillOchre = new Color(0.68f, 0.56f, 0.38f, 1f);
        private static readonly Color ForestWash = new Color(0.56f, 0.62f, 0.42f, 1f);
        private static readonly Color RiverShallow = new Color(0.60f, 0.68f, 0.64f, 1f);
        private static readonly Color RiverDeep = new Color(0.36f, 0.50f, 0.55f, 1f);
        private static readonly Color RiverFoam = new Color(0.82f, 0.86f, 0.80f, 1f);
        private static readonly Color RoadFill = new Color(0.90f, 0.84f, 0.68f, 1f);
        private static readonly Color RoadRut = new Color(0.62f, 0.52f, 0.36f, 1f);
        private static readonly Color HedgeCol = new Color(0.36f, 0.38f, 0.22f, 1f);
        private static readonly Color TreeShadow = new Color(0.30f, 0.25f, 0.16f, 1f);
        private static readonly Color PineBase = new Color(0.36f, 0.45f, 0.27f, 1f);
        private static readonly Color DeciduousBase = new Color(0.50f, 0.58f, 0.33f, 1f);
        private static readonly Color RockBase = new Color(0.64f, 0.61f, 0.55f, 1f);
        private static readonly Color RockShade = new Color(0.45f, 0.42f, 0.37f, 1f);
        private static readonly Color BridgeStone = new Color(0.74f, 0.70f, 0.62f, 1f);
        private static readonly Color BridgeParapet = new Color(0.55f, 0.51f, 0.45f, 1f);
        private static readonly Color BridgeShadow = new Color(0.25f, 0.30f, 0.30f, 1f);
        private static readonly Color FordSand = new Color(0.78f, 0.74f, 0.58f, 1f);

        private static readonly Color[] FieldTints =
        {
            new Color(0.80f, 0.74f, 0.50f, 1f),
            new Color(0.72f, 0.74f, 0.52f, 1f),
            new Color(0.77f, 0.68f, 0.50f, 1f),
            new Color(0.82f, 0.78f, 0.58f, 1f)
        };

        private static readonly Color[] DesertFieldTints =
        {
            new Color(0.84f, 0.75f, 0.52f, 1f),
            new Color(0.79f, 0.71f, 0.49f, 1f),
            new Color(0.82f, 0.70f, 0.46f, 1f),
            new Color(0.86f, 0.79f, 0.57f, 1f)
        };

        private static readonly Color[] SavannaFieldTints =
        {
            new Color(0.84f, 0.77f, 0.49f, 1f),
            new Color(0.76f, 0.76f, 0.49f, 1f),
            new Color(0.81f, 0.71f, 0.46f, 1f),
            new Color(0.86f, 0.80f, 0.55f, 1f)
        };

        private static readonly Color[] LushForestFieldTints =
        {
            new Color(0.74f, 0.77f, 0.49f, 1f),
            new Color(0.66f, 0.75f, 0.48f, 1f),
            new Color(0.75f, 0.71f, 0.49f, 1f),
            new Color(0.79f, 0.80f, 0.55f, 1f)
        };

        private static readonly Color[] TaigaFieldTints =
        {
            new Color(0.74f, 0.74f, 0.55f, 1f),
            new Color(0.67f, 0.72f, 0.54f, 1f),
            new Color(0.72f, 0.68f, 0.53f, 1f),
            new Color(0.77f, 0.77f, 0.60f, 1f)
        };

        private static readonly Color[] FrostFieldTints =
        {
            new Color(0.78f, 0.79f, 0.69f, 1f),
            new Color(0.73f, 0.76f, 0.67f, 1f),
            new Color(0.76f, 0.74f, 0.66f, 1f),
            new Color(0.81f, 0.82f, 0.74f, 1f)
        };

        private static readonly Color[] WetlandFieldTints =
        {
            new Color(0.70f, 0.72f, 0.49f, 1f),
            new Color(0.64f, 0.69f, 0.49f, 1f),
            new Color(0.69f, 0.65f, 0.47f, 1f),
            new Color(0.74f, 0.74f, 0.54f, 1f)
        };

        private struct BiomePalette
        {
            public Color Paper;
            public Color HillOchre;
            public Color ForestWash;
            public Color PineBase;
            public Color DeciduousBase;
            public Color RiverShallow;
            public Color RiverDeep;
            public Color[] FieldTints;
        }

        private static BiomePalette ResolveBiomePalette(int biomeId)
        {
            if (biomeId < 0)
            {
                return new BiomePalette
                {
                    Paper = Paper,
                    HillOchre = HillOchre,
                    ForestWash = ForestWash,
                    PineBase = PineBase,
                    DeciduousBase = DeciduousBase,
                    RiverShallow = RiverShallow,
                    RiverDeep = RiverDeep,
                    FieldTints = FieldTints
                };
            }

            switch (biomeId)
            {
                case 0: // Marine / Coastal
                    return new BiomePalette
                    {
                        Paper = new Color(0.88f, 0.82f, 0.67f, 1f),
                        HillOchre = new Color(0.67f, 0.56f, 0.39f, 1f),
                        ForestWash = new Color(0.54f, 0.62f, 0.43f, 1f),
                        PineBase = new Color(0.35f, 0.46f, 0.29f, 1f),
                        DeciduousBase = new Color(0.49f, 0.58f, 0.34f, 1f),
                        RiverShallow = new Color(0.56f, 0.68f, 0.67f, 1f),
                        RiverDeep = new Color(0.32f, 0.49f, 0.57f, 1f),
                        FieldTints = FieldTints
                    };

                case 1: // Hot Desert
                    return new BiomePalette
                    {
                        Paper = new Color(0.93f, 0.84f, 0.63f, 1f),
                        HillOchre = new Color(0.76f, 0.58f, 0.36f, 1f),
                        ForestWash = new Color(0.64f, 0.62f, 0.43f, 1f),
                        PineBase = new Color(0.46f, 0.49f, 0.30f, 1f),
                        DeciduousBase = new Color(0.58f, 0.58f, 0.35f, 1f),
                        RiverShallow = new Color(0.63f, 0.70f, 0.61f, 1f),
                        RiverDeep = new Color(0.40f, 0.53f, 0.54f, 1f),
                        FieldTints = DesertFieldTints
                    };

                case 2: // Cold Desert
                    return new BiomePalette
                    {
                        Paper = new Color(0.89f, 0.83f, 0.68f, 1f),
                        HillOchre = new Color(0.69f, 0.58f, 0.43f, 1f),
                        ForestWash = new Color(0.59f, 0.60f, 0.44f, 1f),
                        PineBase = new Color(0.42f, 0.47f, 0.32f, 1f),
                        DeciduousBase = new Color(0.54f, 0.56f, 0.37f, 1f),
                        RiverShallow = new Color(0.59f, 0.67f, 0.64f, 1f),
                        RiverDeep = new Color(0.37f, 0.50f, 0.55f, 1f),
                        FieldTints = DesertFieldTints
                    };

                case 3: // Savanna
                    return new BiomePalette
                    {
                        Paper = new Color(0.92f, 0.84f, 0.62f, 1f),
                        HillOchre = new Color(0.73f, 0.58f, 0.36f, 1f),
                        ForestWash = new Color(0.60f, 0.63f, 0.38f, 1f),
                        PineBase = new Color(0.42f, 0.49f, 0.28f, 1f),
                        DeciduousBase = new Color(0.56f, 0.60f, 0.32f, 1f),
                        RiverShallow = new Color(0.60f, 0.68f, 0.62f, 1f),
                        RiverDeep = new Color(0.37f, 0.51f, 0.54f, 1f),
                        FieldTints = SavannaFieldTints
                    };

                case 4: // Grassland
                    return new BiomePalette
                    {
                        Paper = new Color(0.90f, 0.84f, 0.65f, 1f),
                        HillOchre = new Color(0.69f, 0.57f, 0.38f, 1f),
                        ForestWash = new Color(0.55f, 0.63f, 0.41f, 1f),
                        PineBase = new Color(0.37f, 0.47f, 0.27f, 1f),
                        DeciduousBase = new Color(0.52f, 0.60f, 0.33f, 1f),
                        RiverShallow = new Color(0.59f, 0.69f, 0.65f, 1f),
                        RiverDeep = new Color(0.35f, 0.50f, 0.56f, 1f),
                        FieldTints = SavannaFieldTints
                    };

                case 5: // Tropical Seasonal Forest
                case 7: // Tropical Rainforest
                    return new BiomePalette
                    {
                        Paper = new Color(0.85f, 0.83f, 0.64f, 1f),
                        HillOchre = new Color(0.62f, 0.55f, 0.36f, 1f),
                        ForestWash = new Color(0.45f, 0.59f, 0.36f, 1f),
                        PineBase = new Color(0.28f, 0.45f, 0.25f, 1f),
                        DeciduousBase = new Color(0.38f, 0.56f, 0.29f, 1f),
                        RiverShallow = new Color(0.52f, 0.67f, 0.62f, 1f),
                        RiverDeep = new Color(0.28f, 0.47f, 0.51f, 1f),
                        FieldTints = LushForestFieldTints
                    };

                case 6: // Temperate Deciduous Forest
                    return new BiomePalette
                    {
                        Paper = new Color(0.86f, 0.83f, 0.65f, 1f),
                        HillOchre = new Color(0.64f, 0.55f, 0.38f, 1f),
                        ForestWash = new Color(0.48f, 0.61f, 0.38f, 1f),
                        PineBase = new Color(0.30f, 0.44f, 0.26f, 1f),
                        DeciduousBase = new Color(0.43f, 0.58f, 0.31f, 1f),
                        RiverShallow = new Color(0.55f, 0.68f, 0.65f, 1f),
                        RiverDeep = new Color(0.32f, 0.49f, 0.56f, 1f),
                        FieldTints = LushForestFieldTints
                    };

                case 8: // Temperate Rainforest
                    return new BiomePalette
                    {
                        Paper = new Color(0.84f, 0.82f, 0.64f, 1f),
                        HillOchre = new Color(0.60f, 0.54f, 0.38f, 1f),
                        ForestWash = new Color(0.44f, 0.58f, 0.37f, 1f),
                        PineBase = new Color(0.27f, 0.42f, 0.25f, 1f),
                        DeciduousBase = new Color(0.39f, 0.55f, 0.30f, 1f),
                        RiverShallow = new Color(0.53f, 0.66f, 0.64f, 1f),
                        RiverDeep = new Color(0.29f, 0.46f, 0.54f, 1f),
                        FieldTints = LushForestFieldTints
                    };

                case 9: // Taiga
                    return new BiomePalette
                    {
                        Paper = new Color(0.85f, 0.83f, 0.70f, 1f),
                        HillOchre = new Color(0.61f, 0.56f, 0.45f, 1f),
                        ForestWash = new Color(0.47f, 0.56f, 0.42f, 1f),
                        PineBase = new Color(0.27f, 0.40f, 0.28f, 1f),
                        DeciduousBase = new Color(0.42f, 0.51f, 0.34f, 1f),
                        RiverShallow = new Color(0.54f, 0.64f, 0.68f, 1f),
                        RiverDeep = new Color(0.30f, 0.43f, 0.54f, 1f),
                        FieldTints = TaigaFieldTints
                    };

                case 10: // Tundra
                    return new BiomePalette
                    {
                        Paper = new Color(0.88f, 0.87f, 0.79f, 1f),
                        HillOchre = new Color(0.63f, 0.61f, 0.55f, 1f),
                        ForestWash = new Color(0.58f, 0.62f, 0.53f, 1f),
                        PineBase = new Color(0.38f, 0.47f, 0.39f, 1f),
                        DeciduousBase = new Color(0.50f, 0.55f, 0.45f, 1f),
                        RiverShallow = new Color(0.58f, 0.69f, 0.75f, 1f),
                        RiverDeep = new Color(0.33f, 0.47f, 0.59f, 1f),
                        FieldTints = FrostFieldTints
                    };

                case 11: // Glacier
                    return new BiomePalette
                    {
                        Paper = new Color(0.91f, 0.91f, 0.86f, 1f),
                        HillOchre = new Color(0.66f, 0.69f, 0.71f, 1f),
                        ForestWash = new Color(0.64f, 0.69f, 0.64f, 1f),
                        PineBase = new Color(0.44f, 0.53f, 0.48f, 1f),
                        DeciduousBase = new Color(0.54f, 0.60f, 0.53f, 1f),
                        RiverShallow = new Color(0.61f, 0.74f, 0.81f, 1f),
                        RiverDeep = new Color(0.34f, 0.50f, 0.64f, 1f),
                        FieldTints = FrostFieldTints
                    };

                case 12: // Wetland
                    return new BiomePalette
                    {
                        Paper = new Color(0.83f, 0.80f, 0.62f, 1f),
                        HillOchre = new Color(0.59f, 0.53f, 0.37f, 1f),
                        ForestWash = new Color(0.48f, 0.56f, 0.38f, 1f),
                        PineBase = new Color(0.31f, 0.43f, 0.29f, 1f),
                        DeciduousBase = new Color(0.43f, 0.52f, 0.33f, 1f),
                        RiverShallow = new Color(0.48f, 0.60f, 0.54f, 1f),
                        RiverDeep = new Color(0.27f, 0.42f, 0.44f, 1f),
                        FieldTints = WetlandFieldTints
                    };

                default:
                    return new BiomePalette
                    {
                        Paper = Paper,
                        HillOchre = HillOchre,
                        ForestWash = ForestWash,
                        PineBase = PineBase,
                        DeciduousBase = DeciduousBase,
                        RiverShallow = RiverShallow,
                        RiverDeep = RiverDeep,
                        FieldTints = FieldTints
                    };
            }
        }

        // Cached working buffers reused across regenerations to avoid repeated LOH allocations
        private static float[] _rBuf;
        private static float[] _gBuf;
        private static float[] _bBuf;
        private static float[] _baseR;
        private static float[] _baseG;
        private static float[] _baseB;
        private static float[] _fibBuf;
        private static float[] _elevBuf;
        private static float[] _forestBuf;
        private static float[] _rdistBuf;
        private static float[] _rhwBuf;
        private static float[] _roadBuf;
        private static byte[] _terrBuf;
        private static sbyte[] _fidBuf;
        private static bool[] _fieldMask;
        private static Color32[] _outPixels;

        private struct TreeStamp
        {
            public float x, y, r, phase;
            public bool pine, dark;
        }

        private static void EnsureBuffers()
        {
            const int n = TexW * TexH;
            if (_rBuf != null && _rBuf.Length == n) return;

            _rBuf = new float[n];
            _gBuf = new float[n];
            _bBuf = new float[n];
            _baseR = new float[n];
            _baseG = new float[n];
            _baseB = new float[n];
            _fibBuf = new float[n];
            _elevBuf = new float[n];
            _forestBuf = new float[n];
            _rdistBuf = new float[n];
            _rhwBuf = new float[n];
            _roadBuf = new float[n];
            _terrBuf = new byte[n];
            _fidBuf = new sbyte[n];
            _fieldMask = new bool[n];
            _outPixels = new Color32[n];
        }

        public static Texture2D CreateTargetTexture()
        {
            var tex = new Texture2D(TexW, TexH, TextureFormat.RGBA32, mipChain: true);
            tex.filterMode = FilterMode.Trilinear;
            tex.anisoLevel = 4;
            tex.wrapMode = TextureWrapMode.Clamp;
            return tex;
        }

        public static void Paint(MapLayout layout, Texture2D target)
        {
            EnsureBuffers();
            Array.Clear(_fieldMask, 0, _fieldMask.Length);

            BiomePalette pal = ResolveBiomePalette(layout.BiomeId);
            SeededNoise nz = layout.Noise;
            const float invPpu = 1f / PixelsPerUnit;

            // Playfield pixel bounds (with 2px halo for gradient stencils)
            int playX0 = Mathf.Max(0, Mathf.FloorToInt((-0.5f - X0) * PixelsPerUnit));
            int playX1 = Mathf.Min(TexW - 1, Mathf.CeilToInt((MW + 0.5f - X0) * PixelsPerUnit));
            int playY0 = Mathf.Max(0, Mathf.FloorToInt((-0.5f - Y0) * PixelsPerUnit));
            int playY1 = Mathf.Min(TexH - 1, Mathf.CeilToInt((MH + 0.5f - Y0) * PixelsPerUnit));

            // ----------------------------------------------------------------
            // Pass 1: Parchment base + terrain scalar fields (parallel rows)
            // ----------------------------------------------------------------
            Parallel.For(0, TexH, py =>
            {
                float wy = (py + 0.5f) * invPpu + Y0;
                int row = py * TexW;
                bool yInPlay = py >= playY0 && py <= playY1;

                for (int px = 0; px < TexW; px++)
                {
                    int idx = row + px;
                    float wx = (px + 0.5f) * invPpu + X0;

                    float mott = nz.Fbm(wx * 0.06f + 5f, wy * 0.06f + 9f, 4);
                    float fib = nz.Fbm(wx * 1.7f, wy * 1.7f + 40f, 3);
                    float stain = MapLayout.SmoothStep(0.62f, 0.80f, nz.Fbm(wx * 0.035f + 70f, wy * 0.035f + 2f, 3));
                    float paperScale = (0.93f + 0.10f * mott) * (0.97f + 0.05f * fib) * (1f - 0.10f * stain);

                    float pr = pal.Paper.r * paperScale;
                    float pg = pal.Paper.g * paperScale;
                    float pb = pal.Paper.b * paperScale;
                    _rBuf[idx] = pr;
                    _gBuf[idx] = pg;
                    _bBuf[idx] = pb;
                    _baseR[idx] = pr;
                    _baseG[idx] = pg;
                    _baseB[idx] = pb;
                    _fibBuf[idx] = fib;

                    if (!yInPlay || px < playX0 || px > playX1)
                    {
                        _elevBuf[idx] = 0f;
                        _forestBuf[idx] = 9f;
                        _rdistBuf[idx] = 99f;
                        _rhwBuf[idx] = 0f;
                        _roadBuf[idx] = 99f;
                        _terrBuf[idx] = (byte)TerrainType.Plains;
                        _fidBuf[idx] = -1;
                        continue;
                    }

                    Vector2 wp = new Vector2(wx, wy);
                    float waterOut = layout.WaterSignedDistance(wp, out float whw, out _);
                    float road = layout.RoadDistance(wp);
                    float elev = layout.Elevation(wp);
                    float fo = layout.ForestField(wp, out int fIdx);

                    _rdistBuf[idx] = waterOut;
                    _rhwBuf[idx] = whw;
                    _roadBuf[idx] = road;
                    _elevBuf[idx] = elev;
                    _forestBuf[idx] = fo;
                    _fidBuf[idx] = (sbyte)fIdx;

                    // Single-source-of-truth terrain classification matching MapLayout.Evaluate
                    byte t;
                    if (layout.HasRiver && layout.TryGetCrossingAt(wp, out int crIdx))
                    {
                        t = layout.Crossings[crIdx].type == CrossingType.Bridge
                            ? (byte)TerrainType.Bridge
                            : (byte)TerrainType.Ford;
                    }
                    else if (waterOut <= 0f)
                    {
                        t = (byte)TerrainType.River;
                    }
                    else if (road <= MapLayout.RoadHalfWidth)
                    {
                        t = (byte)TerrainType.Road;
                    }
                    else if (fo < 1f)
                    {
                        t = (byte)TerrainType.Forest;
                    }
                    else if (elev >= 0.35f)
                    {
                        t = (byte)TerrainType.Hill;
                    }
                    else
                    {
                        t = (byte)TerrainType.Plains;
                    }

                    _terrBuf[idx] = t;
                }
            });

            // ----------------------------------------------------------------
            // Pass 2: Patchwork farm fields on Plains
            // ----------------------------------------------------------------
            PaintFields(layout, pal);

            // ----------------------------------------------------------------
            // Pass 3: Hills, contours, forest wash/ink, river, roads, grid (parallel)
            // ----------------------------------------------------------------
            int innerY0 = Mathf.Max(1, playY0);
            int innerY1 = Mathf.Min(TexH - 2, playY1);
            int innerX0 = Mathf.Max(1, playX0);
            int innerX1 = Mathf.Min(TexW - 2, playX1);

            Parallel.For(innerY0, innerY1 + 1, py =>
            {
                float wy = (py + 0.5f) * invPpu + Y0;
                int row = py * TexW;

                for (int px = innerX0; px <= innerX1; px++)
                {
                    int idx = row + px;
                    float wx = (px + 0.5f) * invPpu + X0;
                    byte t = _terrBuf[idx];
                    float e = _elevBuf[idx];
                    float fib = _fibBuf[idx];

                    float r = _rBuf[idx];
                    float g = _gBuf[idx];
                    float b = _bBuf[idx];

                    // Elevation gradient for hillshade & constant-width contours
                    float egx = (_elevBuf[idx + 1] - _elevBuf[idx - 1]) * (0.5f * PixelsPerUnit);
                    float egy = (_elevBuf[idx + TexW] - _elevBuf[idx - TexW]) * (0.5f * PixelsPerUnit);
                    float slope = (float)Math.Sqrt(egx * egx + egy * egy);

                    bool isWaterOrCross = t == (byte)TerrainType.River ||
                                          t == (byte)TerrainType.Bridge ||
                                          t == (byte)TerrainType.Ford;

                    // 3a. Hill shading & topographic contours
                    if (e > 0.01f)
                    {
                        float shade = Clamp((egx * 0.7f - egy * 0.7f) * 1.4f, -1f, 1f);
                        float hillT = MapLayout.SmoothStep(0.05f, 0.90f, e);
                        float ochreA = 0.18f * hillT;
                        r = r * (1f - ochreA) + pal.HillOchre.r * ochreA;
                        g = g * (1f - ochreA) + pal.HillOchre.g * ochreA;
                        b = b * (1f - ochreA) + pal.HillOchre.b * ochreA;

                        float shadeFactor = 1f + 0.30f * (-shade) * MapLayout.SmoothStep(0.02f, 0.20f, e);
                        float slopeDark = 1f - 0.10f * Clamp01(slope * 3f);
                        float mult = shadeFactor * slopeDark;
                        r *= mult;
                        g *= mult;
                        b *= mult;

                        if (!isWaterOrCross)
                        {
                            float invSlope = 1f / (slope + 1e-4f);
                            float ca = 0f;
                            ca = Math.Max(ca, 0.35f * LineCov(Math.Abs(e - 0.15f) * invSlope, 0.030f));
                            ca = Math.Max(ca, 0.75f * LineCov(Math.Abs(e - 0.35f) * invSlope, 0.060f)); // gameplay Hill boundary
                            ca = Math.Max(ca, 0.55f * LineCov(Math.Abs(e - 0.55f) * invSlope, 0.035f));
                            ca = Math.Max(ca, 0.55f * LineCov(Math.Abs(e - 0.75f) * invSlope, 0.035f));
                            ca = Math.Max(ca, 0.45f * LineCov(Math.Abs(e - 0.90f) * invSlope, 0.030f));
                            if (ca > 0f)
                            {
                                r = r + (Ink.r - r) * ca;
                                g = g + (Ink.g - g) * ca;
                                b = b + (Ink.b - b) * ca;
                            }
                        }
                    }

                    // 3b. Forest wash + wobbly ink outline
                    float fo = _forestBuf[idx];
                    if (t == (byte)TerrainType.Forest)
                    {
                        const float fa = 0.55f;
                        r = r + (pal.ForestWash.r - r) * fa;
                        g = g + (pal.ForestWash.g - g) * fa;
                        b = b + (pal.ForestWash.b - b) * fa;
                    }
                    if (fo > 0.65f && fo < 1.35f &&
                        (t == (byte)TerrainType.Forest || t == (byte)TerrainType.Plains || t == (byte)TerrainType.Hill))
                    {
                        float fgx = (_forestBuf[idx + 1] - _forestBuf[idx - 1]) * (0.5f * PixelsPerUnit);
                        float fgy = (_forestBuf[idx + TexW] - _forestBuf[idx - TexW]) * (0.5f * PixelsPerUnit);
                        float fs = (float)Math.Sqrt(fgx * fgx + fgy * fgy) + 1e-4f;
                        float edgeA = 0.80f * LineCov(Math.Abs(fo - 1f) / fs, 0.050f);
                        if (edgeA > 0f)
                        {
                            r = r + (Ink.r - r) * edgeA;
                            g = g + (Ink.g - g) * edgeA;
                            b = b + (Ink.b - b) * edgeA;
                        }
                    }

                    // 3c. River, Lakes & Seas: water-lining on land, flow streaks, bold bank ink
                    if (layout.HasRiver || layout.Lakes.Count > 0 || layout.HasSea)
                    {
                        float outside = _rdistBuf[idx];
                        float hw = _rhwBuf[idx];
                        bool landForWaterline = t != (byte)TerrainType.Road &&
                                                t != (byte)TerrainType.Bridge &&
                                                t != (byte)TerrainType.Ford;

                        if (outside > 0f && outside < 2.1f && landForWaterline)
                        {
                            float wa = 0f;
                            wa = Math.Max(wa, 0.55f * LineCov(Math.Abs(outside - 0.38f), 0.025f));
                            wa = Math.Max(wa, 0.40f * LineCov(Math.Abs(outside - 0.78f), 0.025f));
                            wa = Math.Max(wa, 0.28f * LineCov(Math.Abs(outside - 1.25f), 0.025f));
                            wa = Math.Max(wa, 0.16f * LineCov(Math.Abs(outside - 1.80f), 0.025f));
                            if (wa > 0f)
                            {
                                r = r + (Ink.r - r) * wa;
                                g = g + (Ink.g - g) * wa;
                                b = b + (Ink.b - b) * wa;
                            }
                        }

                        if (t == (byte)TerrainType.River)
                        {
                            float depth = Clamp01(-outside / Math.Max(0.45f, hw));
                            float dMix = hw > 4.5f ? depth * 0.42f : depth * 0.22f;
                            float fibM = 0.97f + 0.05f * fib;
                            r = (pal.RiverShallow.r * (1f - dMix) + pal.RiverDeep.r * dMix) * fibM;
                            g = (pal.RiverShallow.g * (1f - dMix) + pal.RiverDeep.g * dMix) * fibM;
                            b = (pal.RiverShallow.b * (1f - dMix) + pal.RiverDeep.b * dMix) * fibM;

                            if (depth > 0.22f)
                            {
                                float flow = nz.Noise(wx * 0.42f + 3f, wy * 0.42f + 7f);
                                if (Math.Abs(Math.Sin(outside * 4.2f + flow * 2.4f)) > 0.96 &&
                                    nz.Noise(wx * 0.65f + 5f, wy * 0.65f + 11f) > 0.05f)
                                {
                                    const float sa = 0.52f;
                                    r = r + (RiverFoam.r - r) * sa;
                                    g = g + (RiverFoam.g - g) * sa;
                                    b = b + (RiverFoam.b - b) * sa;
                                }
                            }
                        }

                        if (Math.Abs(outside + 0.04f) < 0.25f && (t == (byte)TerrainType.River || landForWaterline))
                        {
                            float ba = 0.95f * LineCov(Math.Abs(outside + 0.04f), 0.070f);
                            if (ba > 0f)
                            {
                                r = r + (Ink.r - r) * ba;
                                g = g + (Ink.g - g) * ba;
                                b = b + (Ink.b - b) * ba;
                            }
                        }
                    }

                    // 3d. Roads: light fill, broken wheel ruts, crisp ink casing
                    float rdst = _roadBuf[idx];
                    if (t == (byte)TerrainType.Road)
                    {
                        float fibM = 0.95f + 0.06f * fib;
                        r = RoadFill.r * fibM;
                        g = RoadFill.g * fibM;
                        b = RoadFill.b * fibM;

                        if (Math.Abs(rdst - 0.45f) < 0.05f && nz.Noise(wx * 1.3f, wy * 1.3f) > -0.2f)
                        {
                            const float ra = 0.35f;
                            r = r + (RoadRut.r - r) * ra;
                            g = g + (RoadRut.g - g) * ra;
                            b = b + (RoadRut.b - b) * ra;
                        }
                    }
                    if (rdst > 1.05f && rdst < 1.50f &&
                        (t == (byte)TerrainType.Road || t == (byte)TerrainType.Plains ||
                         t == (byte)TerrainType.Hill || t == (byte)TerrainType.Forest))
                    {
                        float ca = 0.85f * LineCov(Math.Abs(rdst - 1.26f), 0.060f);
                        if (ca > 0f)
                        {
                            r = r + (Ink.r - r) * ca;
                            g = g + (Ink.g - g) * ca;
                            b = b + (Ink.b - b) * ca;
                        }
                    }

                    // 3e. Subtle 10-unit tactical grid inside playfield
                    if (wx >= 0f && wx <= MW && wy >= 0f && wy <= MH)
                    {
                        float mx = Math.Abs(((wx + 5f) % 10f) - 5f);
                        float my = Math.Abs(((wy + 5f) % 10f) - 5f);
                        if (mx > 4.97f || my > 4.97f)
                        {
                            const float ga = 0.10f;
                            r = r + (Ink.r - r) * ga;
                            g = g + (Ink.g - g) * ga;
                            b = b + (Ink.b - b) * ga;
                        }
                    }

                    _rBuf[idx] = r;
                    _gBuf[idx] = g;
                    _bBuf[idx] = b;
                }
            });

            // ----------------------------------------------------------------
            // Pass 4: Ordered symbol stamping (hachures, crossings, trees, rocks, compass)
            // ----------------------------------------------------------------
            var stampRng = new System.Random(unchecked(layout.Seed * 7 + 1));

            PaintHachures(stampRng);
            PaintCrossings(layout, stampRng, pal);
            PaintTreesAndRocks(layout, stampRng, pal);
            PaintCompassRose(94.0f, 4.8f, 3.4f);

            // ----------------------------------------------------------------
            // Pass 5: Aged margin, cartographic frame, title ribbon, scale bar, burnt vignette -> Color32
            // ----------------------------------------------------------------
            Parallel.For(0, TexH, py =>
            {
                float wy = (py + 0.5f) * invPpu + Y0;
                int row = py * TexW;

                for (int px = 0; px < TexW; px++)
                {
                    int idx = row + px;
                    float wx = (px + 0.5f) * invPpu + X0;

                    float r = _rBuf[idx];
                    float g = _gBuf[idx];
                    float b = _bBuf[idx];

                    float dxOut = Math.Max(-wx, wx - MW);
                    float dyOut = Math.Max(-wy, wy - MH);
                    float dout = Math.Max(dxOut, dyOut);

                    if (dout > 0f)
                    {
                        // Clean aged parchment margin (clips any road/tree/river bleed cleanly)
                        r = _baseR[idx] * 0.90f;
                        g = _baseG[idx] * 0.86f;
                        b = _baseB[idx] * 0.80f;
                    }

                    // Neatline & alternating latitude/longitude border band
                    if (dout > -0.35f && dout < 1.85f)
                    {
                        float borderA = LineCov(Math.Abs(dout - 0.08f), 0.16f);
                        if (dout > 0.55f && dout < 1.15f)
                        {
                            float along = dxOut > dyOut ? wy : wx;
                            int cell = (int)Math.Floor(along / 5.0);
                            if ((cell & 1) == 0)
                                borderA = Math.Max(borderA, 0.85f);
                        }
                        borderA = Math.Max(borderA, LineCov(Math.Abs(dout - 0.55f), 0.035f));
                        borderA = Math.Max(borderA, LineCov(Math.Abs(dout - 1.15f), 0.035f));
                        borderA = Math.Max(borderA, LineCov(Math.Abs(dout - 1.60f), 0.035f));

                        if (borderA > 0f)
                        {
                            r = r + (Ink.r - r) * borderA;
                            g = g + (Ink.g - g) * borderA;
                            b = b + (Ink.b - b) * borderA;
                        }
                    }

                    // Burnt, noise-ragged outer sheet edge + soft radial vignette
                    float ex = Math.Min(wx - X0, X1 - wx);
                    float ey = Math.Min(wy - Y0, Y1 - wy);
                    float edge = Math.Min(ex, ey) + (nz.Fbm(wx * 0.25f, wy * 0.25f + 77f, 3) - 0.5f) * 2.2f;
                    float burn = 1f - MapLayout.SmoothStep(0.0f, 3.5f, edge);

                    float cxn = (wx - 50f) / 62f;
                    float cyn = (wy - 32f) / 44f;
                    float vig = MapLayout.SmoothStep(0.55f, 1.25f, (float)Math.Sqrt(cxn * cxn + cyn * cyn));

                    float dark = (1f - 0.55f * burn) * (1f - 0.22f * vig);
                    r *= dark;
                    g *= dark;
                    b *= dark;

                    // Title cartouche ribbon in top margin (drawn cleanly over burnt edge with subtle vignette only)
                    if (wy > 64.2f && wx > 27f && wx < 73f)
                    {
                        if (ApplyRibbonPixel(wx, wy, 50f, 68.15f, 34f, 3.5f, ref r, ref g, ref b))
                        {
                            float ribbonVig = 1f - 0.10f * vig;
                            r *= ribbonVig;
                            g *= ribbonVig;
                            b *= ribbonVig;
                        }
                    }

                    // Scale bar in bottom margin (x 6..26, y -3.3)
                    if (wy > -3.9f && wy < -2.7f && wx > 5.7f && wx < 26.3f)
                    {
                        ApplyScaleBarPixel(wx, wy, 6f, -3.3f, ref r, ref g, ref b);
                    }

                    _outPixels[idx] = new Color32(
                        (byte)(Clamp01(r) * 255f + 0.5f),
                        (byte)(Clamp01(g) * 255f + 0.5f),
                        (byte)(Clamp01(b) * 255f + 0.5f),
                        255);
                }
            });

            target.SetPixels32(_outPixels);
            target.Apply(updateMipmaps: true, makeNoLongerReadable: false);
        }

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
                if (d.kind == DecorKind.Tree || d.kind == DecorKind.PineTree)
                {
                    trees.Add(new TreeStamp
                    {
                        x = d.pos.x,
                        y = d.pos.y,
                        r = d.radius,
                        phase = d.phase,
                        pine = d.kind == DecorKind.PineTree,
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
