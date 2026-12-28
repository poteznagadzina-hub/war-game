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
    public static partial class BattlefieldPainter
    {
        public const int PixelsPerUnit = 12;
        public const int TexW = (int)((MapLayout.SheetMaxX - MapLayout.SheetMinX) * PixelsPerUnit); // 172 * 12 = 2064
        public const int TexH = (int)((MapLayout.SheetMaxY - MapLayout.SheetMinY) * PixelsPerUnit); // 116 * 12 = 1392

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

        private static BiomePalette ResolveBiomePalette(BattleBiome biome, int biomeId)
        {
            switch (biome)
            {
                case BattleBiome.Desert: return ResolveBiomePalette(1);
                case BattleBiome.Snow: return ResolveBiomePalette(11);
                case BattleBiome.Marsh: return ResolveBiomePalette(12);
                default: return ResolveBiomePalette(biomeId);
            }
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

            BiomePalette pal = ResolveBiomePalette(layout.Biome, layout.BiomeId);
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
            PaintCompassRose(MW - 6.0f, 4.8f, 3.4f);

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

                    float cxn = (wx - MW * 0.5f) / (MW * 0.62f);
                    float cyn = (wy - MH * 0.5f) / (MH * 0.6875f);
                    float vig = MapLayout.SmoothStep(0.55f, 1.25f, (float)Math.Sqrt(cxn * cxn + cyn * cyn));

                    float dark = (1f - 0.55f * burn) * (1f - 0.22f * vig);
                    r *= dark;
                    g *= dark;
                    b *= dark;

                    // Title cartouche ribbon in top margin (drawn cleanly over burnt edge with subtle vignette only)
                    float ribbonCx = MW * 0.5f;
                    float ribbonCy = MH + 4.15f;
                    if (wy > MH + 0.2f && wx > ribbonCx - 23f && wx < ribbonCx + 23f)
                    {
                        if (ApplyRibbonPixel(wx, wy, ribbonCx, ribbonCy, 34f, 3.5f, ref r, ref g, ref b))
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

    }
}
