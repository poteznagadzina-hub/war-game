using System;
using System.Collections.Generic;
using UnityEngine;

namespace WarGame
{
    public enum CrossingType
    {
        Bridge,
        Ford
    }

    public enum DecorKind { Tree, PineTree, Rock, Cactus, Palm, Pine, Snowdrift, Reeds }

    public struct Crossing
    {
        public CrossingType type;
        public Vector2 center;
        public Vector2 halfExtents;
        public float angleRad;
        public float cosA;
        public float sinA;
        public string name;

        public Vector2 ToLocal(Vector2 p)
        {
            float dx = p.x - center.x;
            float dy = p.y - center.y;
            return new Vector2(dx * cosA + dy * sinA, -dx * sinA + dy * cosA);
        }
    }

    public struct Lake
    {
        public Vector2 center;
        public float rx;
        public float ry;
        public float rotation;
        public float cosRot;
        public float sinRot;
        public string name;
    }

    public enum SeaKind
    {
        None,
        NorthCoast,
        SouthCoast,
        CornerBay,
        GreatMere
    }

    public struct SeaBody
    {
        public SeaKind kind;
        public float shoreBaseY;
        public float a1, f1, p1;
        public float a2, f2, p2;
        public Vector2 center;
        public float rx;
        public float ry;
        public float rotation;
        public float cosRot;
        public float sinRot;
        public Vector2 labelPos;
        public string name;
    }

    public struct Hill
    {
        public Vector2 center;
        public float rx;
        public float ry;
        public float rotation;
        public float cosRot;
        public float sinRot;
        public float height;
        public string name;
    }

    public struct Forest
    {
        public Vector2 center;
        public float radius;
        /// <summary>Each entry encodes (cx, cy, r) for an overlapping organic canopy blob.</summary>
        public Vector3[] blobs;
        public bool pine;
        public string name;
    }

    public struct FieldPlot
    {
        public Vector2 center;
        public Vector2 size;
        public float angle;
        public float cosA;
        public float sinA;
        public int tint;
        public float furrowFreq;
        public bool furrowAlong;
    }

    public struct Decor
    {
        public Vector2 pos;
        public float radius;
        public DecorKind kind;
        public float phase;
        public bool dark;
    }

    public struct RiverParams
    {
        public float a1;
        public float f1;
        public float p1;
        public float a2;
        public float f2;
        public float p2;
        public float widthPhase;
        public float baseHalfWidth;
    }

    public struct RoadSegment
    {
        public float ax, ay;
        public float bx, by;
        public float abx, aby;
        public float invLenSq;
    }

    public struct RiverSegment
    {
        public float ax, ay;
        public float bx, by;
        public float abx, aby;
        public float invLenSq;
        public float hwA;
        public float hwB;
    }

    /// <summary>
    /// Complete immutable layout for one seeded battlefield, exposing deterministic terrain field
    /// functions shared as the single source of truth by the gameplay grid and the map painter.
    /// </summary>
    public sealed class MapLayout
    {
        public const float RoadHalfWidth = 1.3f;

        // World bounds painted on the parchment sheet (playfield is [0..MapWidth] x [0..MapHeight]).
        public const float SheetMinX = -6f;
        public const float SheetMaxX = BattlefieldConstants.MapWidth + 6f;  // 166f
        public const float SheetMinY = -6f;
        public const float SheetMaxY = BattlefieldConstants.MapHeight + 8f; // 110f

        public float WorldWidth = 100f;
        public float WorldHeight = 64f;

        public int Seed;
        public MapArchetype Archetype = MapArchetype.RiverCrossing;
        public bool IsTrueRandom = true;
        public bool HasRiver = true;
        public float RiverBaseX = 50f;
        public string Title;
        public string TerrainSubtitle;
        public string RiverName;
        public RiverParams River;
        public float TargetForestDensity = -1f;
        public int BiomeId = -1; // -1 keeps classic Custom Battle palette 100% untouched
        public BattleBiome Biome = BattleBiome.Temperate;
        public float PineRatio = 0.45f;
        public float ForestBiasX;
        public float ForestBiasY;

        // Continuous procedural terrain fields (zeroed by default for deterministic named presets)
        public float NoiseElevScale;
        public float NoiseElevFreq = 0.032f;
        public float NoiseElevThreshold = 0.56f;
        public Vector2 NoiseElevOffset;
        public float ElevTiltX;
        public float ElevTiltY;

        public float NoiseForestDensity;
        public float NoiseForestFreq = 0.052f;
        public float NoiseForestThreshold = 0.62f;
        public Vector2 NoiseForestOffset;

        public List<Crossing> Crossings = new List<Crossing>();
        public List<Vector2[]> Roads = new List<Vector2[]>();
        public List<RoadSegment> Segments = new List<RoadSegment>();
        public List<Vector2> RiverPath = new List<Vector2>();
        public List<float> RiverWidths = new List<float>();
        public List<List<Vector2>> TributaryPaths = new List<List<Vector2>>();
        public List<List<float>> TributaryWidths = new List<List<float>>();
        public List<RiverSegment> RiverSegments = new List<RiverSegment>();
        public List<Lake> Lakes = new List<Lake>();
        public SeaBody Sea;
        public bool HasSea => Sea.kind != SeaKind.None;
        public List<Hill> Hills = new List<Hill>();
        public List<Forest> Forests = new List<Forest>();
        public List<FieldPlot> Fields = new List<FieldPlot>();
        public List<Decor> Decor = new List<Decor>();

        public Vector2 WestOverlook;
        public Vector2 EastOverlook;
        public SeededNoise Noise;

        // Spatial acceleration grids for fast O(1) road and river distance queries
        private const float BucketSize = 4f;
        private const int BucketW = 44; // ceil((166 - (-6)) / 4) + 1
        private const int BucketH = 30; // ceil((110 - (-6)) / 4) + 1
        private int[][] _roadBuckets;
        private int[][] _riverBuckets;

        public void BuildRoadAccelerator()
        {
            Segments.Clear();
            for (int r = 0; r < Roads.Count; r++)
            {
                Vector2[] poly = Roads[r];
                for (int i = 0; i < poly.Length - 1; i++)
                {
                    Vector2 a = poly[i];
                    Vector2 b = poly[i + 1];
                    float abx = b.x - a.x;
                    float aby = b.y - a.y;
                    float lenSq = abx * abx + aby * aby;
                    if (lenSq < 1e-6f) continue;

                    Segments.Add(new RoadSegment
                    {
                        ax = a.x,
                        ay = a.y,
                        bx = b.x,
                        by = b.y,
                        abx = abx,
                        aby = aby,
                        invLenSq = 1f / lenSq
                    });
                }
            }

            var lists = new List<int>[BucketW * BucketH];
            const float pad = 3.0f;

            for (int s = 0; s < Segments.Count; s++)
            {
                RoadSegment seg = Segments[s];
                float minX = (seg.ax < seg.bx ? seg.ax : seg.bx) - pad;
                float maxX = (seg.ax > seg.bx ? seg.ax : seg.bx) + pad;
                float minY = (seg.ay < seg.by ? seg.ay : seg.by) - pad;
                float maxY = (seg.ay > seg.by ? seg.ay : seg.by) + pad;

                int bx0 = Mathf.Clamp(Mathf.FloorToInt((minX - SheetMinX) / BucketSize), 0, BucketW - 1);
                int bx1 = Mathf.Clamp(Mathf.FloorToInt((maxX - SheetMinX) / BucketSize), 0, BucketW - 1);
                int by0 = Mathf.Clamp(Mathf.FloorToInt((minY - SheetMinY) / BucketSize), 0, BucketH - 1);
                int by1 = Mathf.Clamp(Mathf.FloorToInt((maxY - SheetMinY) / BucketSize), 0, BucketH - 1);

                for (int by = by0; by <= by1; by++)
                {
                    int row = by * BucketW;
                    for (int bx = bx0; bx <= bx1; bx++)
                    {
                        int idx = row + bx;
                        if (lists[idx] == null) lists[idx] = new List<int>(4);
                        lists[idx].Add(s);
                    }
                }
            }

            _roadBuckets = new int[BucketW * BucketH][];
            for (int i = 0; i < lists.Length; i++)
            {
                if (lists[i] != null)
                    _roadBuckets[i] = lists[i].ToArray();
            }
        }

        public void BuildRiverAccelerator()
        {
            RiverSegments.Clear();
            _riverBuckets = null;
            if (!HasRiver || RiverPath == null || RiverPath.Count < 2)
                return;

            AppendRiverSegments(RiverPath, RiverWidths);
            for (int t = 0; t < TributaryPaths.Count; t++)
            {
                List<Vector2> tp = TributaryPaths[t];
                List<float> tw = t < TributaryWidths.Count ? TributaryWidths[t] : null;
                AppendRiverSegments(tp, tw);
            }

            if (RiverSegments.Count == 0)
                return;

            var lists = new List<int>[BucketW * BucketH];
            const float pad = 9.0f;

            for (int s = 0; s < RiverSegments.Count; s++)
            {
                RiverSegment seg = RiverSegments[s];
                float minX = (seg.ax < seg.bx ? seg.ax : seg.bx) - pad;
                float maxX = (seg.ax > seg.bx ? seg.ax : seg.bx) + pad;
                float minY = (seg.ay < seg.by ? seg.ay : seg.by) - pad;
                float maxY = (seg.ay > seg.by ? seg.ay : seg.by) + pad;

                int bx0 = Mathf.Clamp(Mathf.FloorToInt((minX - SheetMinX) / BucketSize), 0, BucketW - 1);
                int bx1 = Mathf.Clamp(Mathf.FloorToInt((maxX - SheetMinX) / BucketSize), 0, BucketW - 1);
                int by0 = Mathf.Clamp(Mathf.FloorToInt((minY - SheetMinY) / BucketSize), 0, BucketH - 1);
                int by1 = Mathf.Clamp(Mathf.FloorToInt((maxY - SheetMinY) / BucketSize), 0, BucketH - 1);

                for (int by = by0; by <= by1; by++)
                {
                    int row = by * BucketW;
                    for (int bx = bx0; bx <= bx1; bx++)
                    {
                        int idx = row + bx;
                        if (lists[idx] == null) lists[idx] = new List<int>(4);
                        lists[idx].Add(s);
                    }
                }
            }

            _riverBuckets = new int[BucketW * BucketH][];
            for (int i = 0; i < lists.Length; i++)
            {
                if (lists[i] != null)
                    _riverBuckets[i] = lists[i].ToArray();
            }
        }

        private void AppendRiverSegments(List<Vector2> path, List<float> widths)
        {
            if (path == null || path.Count < 2) return;
            for (int i = 0; i < path.Count - 1; i++)
            {
                Vector2 a = path[i];
                Vector2 b = path[i + 1];
                float abx = b.x - a.x;
                float aby = b.y - a.y;
                float lenSq = abx * abx + aby * aby;
                if (lenSq < 1e-6f) continue;

                float hwA = (widths != null && i < widths.Count) ? widths[i] : River.baseHalfWidth;
                float hwB = (widths != null && i + 1 < widths.Count) ? widths[i + 1] : River.baseHalfWidth;

                RiverSegments.Add(new RiverSegment
                {
                    ax = a.x,
                    ay = a.y,
                    bx = b.x,
                    by = b.y,
                    abx = abx,
                    aby = aby,
                    invLenSq = 1f / lenSq,
                    hwA = hwA,
                    hwB = hwB
                });
            }
        }

        public float RiverCenterX(float y)
        {
            return RiverBaseX
                + River.a1 * (float)Math.Sin(River.f1 * y + River.p1)
                + River.a2 * (float)Math.Sin(River.f2 * y + River.p2);
        }

        public float RiverSlopeDxDy(float y)
        {
            return River.a1 * River.f1 * (float)Math.Cos(River.f1 * y + River.p1)
                + River.a2 * River.f2 * (float)Math.Cos(River.f2 * y + River.p2);
        }

        public float RiverHalfWidth(float y)
        {
            if (!HasRiver) return 0f;
            return River.baseHalfWidth + 0.28f * (float)Math.Sin(y * 0.17f + River.widthPhase);
        }

        /// <summary>
        /// Exact minimum distance to the spline river centerline (if built), plus interpolated half-width.
        /// Falls back to analytic vertical curve when RiverPath is empty.
        /// </summary>
        public float RiverDistanceAndWidth(Vector2 p, out float halfWidth)
        {
            if (!HasRiver)
            {
                halfWidth = 0f;
                return 999f;
            }

            if (_riverBuckets != null && RiverSegments.Count > 0)
            {
                int bx = (int)Math.Floor((p.x - SheetMinX) / BucketSize);
                int by = (int)Math.Floor((p.y - SheetMinY) / BucketSize);
                if (bx < 0 || bx >= BucketW || by < 0 || by >= BucketH)
                {
                    halfWidth = River.baseHalfWidth;
                    return 99f;
                }

                int[] bucket = _riverBuckets[by * BucketW + bx];
                if (bucket == null)
                {
                    halfWidth = River.baseHalfWidth;
                    return 99f;
                }

                float bestSq = 9801f;
                float bestHw = River.baseHalfWidth;
                for (int i = 0; i < bucket.Length; i++)
                {
                    RiverSegment seg = RiverSegments[bucket[i]];
                    float t = ((p.x - seg.ax) * seg.abx + (p.y - seg.ay) * seg.aby) * seg.invLenSq;
                    if (t < 0f) t = 0f;
                    else if (t > 1f) t = 1f;

                    float dx = p.x - (seg.ax + t * seg.abx);
                    float dy = p.y - (seg.ay + t * seg.aby);
                    float dSq = dx * dx + dy * dy;
                    if (dSq < bestSq)
                    {
                        bestSq = dSq;
                        bestHw = seg.hwA + t * (seg.hwB - seg.hwA);
                    }
                }

                halfWidth = bestHw;
                return (float)Math.Sqrt(bestSq);
            }

            halfWidth = RiverHalfWidth(p.y);
            float cx = RiverCenterX(p.y);
            float dxy = RiverSlopeDxDy(p.y);
            return Math.Abs(p.x - cx) / (float)Math.Sqrt(1f + dxy * dxy);
        }

        public float RiverDistance(Vector2 p)
        {
            return RiverDistanceAndWidth(p, out _);
        }

        public float RiverHalfWidthAt(Vector2 p)
        {
            RiverDistanceAndWidth(p, out float hw);
            return hw;
        }

        /// <summary>
        /// Signed world-unit distance to the nearest lake shoreline (<= 0 inside water, > 0 on land).
        /// </summary>
        public float LakeDistance(Vector2 p, out int lakeIdx)
        {
            float best = 999f;
            lakeIdx = -1;
            if (Lakes == null || Lakes.Count == 0)
                return best;

            for (int i = 0; i < Lakes.Count; i++)
            {
                Lake l = Lakes[i];
                float dx = p.x - l.center.x;
                float dy = p.y - l.center.y;
                float maxR = l.rx > l.ry ? l.rx : l.ry;
                if (Math.Abs(dx) > maxR + 5f || Math.Abs(dy) > maxR + 5f)
                    continue;

                float lx = dx * l.cosRot + dy * l.sinRot;
                float ly = -dx * l.sinRot + dy * l.cosRot;
                float qx = lx / l.rx;
                float qy = ly / l.ry;
                float norm = (float)Math.Sqrt(qx * qx + qy * qy);

                float worldDist;
                if (norm < 1e-4f)
                {
                    worldDist = -(l.rx < l.ry ? l.rx : l.ry);
                }
                else
                {
                    float gx = qx / l.rx;
                    float gy = qy / l.ry;
                    float gradLen = (float)Math.Sqrt(gx * gx + gy * gy);
                    worldDist = (norm - 1f) * norm / (gradLen > 1e-4f ? gradLen : 1e-4f);
                }

                if (worldDist < 4.5f && Noise != null)
                {
                    float wobble = (Noise.Noise(p.x * 0.16f + 17f + i * 29f, p.y * 0.16f + 43f) - 0.5f) * 1.35f;
                    worldDist += wobble;
                }

                if (worldDist < best)
                {
                    best = worldDist;
                    lakeIdx = i;
                }
            }

            return best;
        }

        /// <summary>
        /// Signed world-unit distance to any Sea, Gulf/Bay, or Great Mere (&lt;= 0 inside sea, &gt; 0 on land).
        /// </summary>
        public float SeaSignedDistance(Vector2 p)
        {
            if (Sea.kind == SeaKind.None)
                return 999f;

            if (Sea.kind == SeaKind.NorthCoast || Sea.kind == SeaKind.SouthCoast)
            {
                float shoreY = Sea.shoreBaseY
                    + Sea.a1 * (float)Math.Sin(Sea.f1 * p.x + Sea.p1)
                    + Sea.a2 * (float)Math.Sin(Sea.f2 * p.x + Sea.p2);
                if (Math.Abs(p.y - shoreY) < 6f && Noise != null)
                {
                    shoreY += (Noise.Noise(p.x * 0.14f + 61f, p.y * 0.14f + 19f) - 0.5f) * 2.2f;
                }
                return Sea.kind == SeaKind.NorthCoast ? (shoreY - p.y) : (p.y - shoreY);
            }

            // CornerBay or GreatMere: normalized rotated ellipse distance + organic coastal noise
            float dx = p.x - Sea.center.x;
            float dy = p.y - Sea.center.y;
            float maxR = Sea.rx > Sea.ry ? Sea.rx : Sea.ry;
            if (Math.Abs(dx) > maxR + 6f || Math.Abs(dy) > maxR + 6f)
                return Math.Max(Math.Abs(dx) - maxR, Math.Abs(dy) - maxR);

            float lx = dx * Sea.cosRot + dy * Sea.sinRot;
            float ly = -dx * Sea.sinRot + dy * Sea.cosRot;
            float qx = lx / Sea.rx;
            float qy = ly / Sea.ry;
            float norm = (float)Math.Sqrt(qx * qx + qy * qy);

            float worldDist;
            if (norm < 1e-4f)
            {
                worldDist = -(Sea.rx < Sea.ry ? Sea.rx : Sea.ry);
            }
            else
            {
                float gx = qx / Sea.rx;
                float gy = qy / Sea.ry;
                float gradLen = (float)Math.Sqrt(gx * gx + gy * gy);
                worldDist = (norm - 1f) * norm / (gradLen > 1e-4f ? gradLen : 1e-4f);
            }

            if (Math.Abs(worldDist) < 5.5f && Noise != null)
            {
                float wobble = (Noise.Noise(p.x * 0.13f + 77f, p.y * 0.13f + 33f) - 0.5f) * 2.1f;
                worldDist += wobble;
            }
            return worldDist;
        }

        /// <summary>
        /// Combined signed distance to any water body (river, lake, or sea): <= 0 is water, > 0 is distance from shore.
        /// </summary>
        public float WaterSignedDistance(Vector2 p, out float waterHalfWidth, out int lakeIdx)
        {
            float best = 999f;
            float bestHw = 0f;
            lakeIdx = -1;

            if (HasRiver)
            {
                float rdist = RiverDistanceAndWidth(p, out float rhw);
                float rOut = rdist - rhw;
                if (rOut < best)
                {
                    best = rOut;
                    bestHw = rhw;
                }
            }

            float lakeOutside = LakeDistance(p, out int lIdx);
            if (lakeOutside < best)
            {
                best = lakeOutside;
                lakeIdx = lIdx;
                Lake l = Lakes[lIdx];
                bestHw = Math.Min(l.rx, l.ry) * 0.5f;
            }

            float seaOutside = SeaSignedDistance(p);
            if (seaOutside < best)
            {
                best = seaOutside;
                lakeIdx = -1;
                bestHw = 6.5f;
            }

            waterHalfWidth = bestHw;
            return best;
        }

        public float WaterSignedDistance(Vector2 p)
        {
            return WaterSignedDistance(p, out _, out _);
        }

        /// <summary>
        /// Exact minimum distance to any road segment within the acceleration pad (else ~99).
        /// </summary>
        public float RoadDistance(Vector2 p)
        {
            if (_roadBuckets == null) return 99f;

            int bx = (int)Math.Floor((p.x - SheetMinX) / BucketSize);
            int by = (int)Math.Floor((p.y - SheetMinY) / BucketSize);
            if (bx < 0 || bx >= BucketW || by < 0 || by >= BucketH)
                return 99f;

            int[] bucket = _roadBuckets[by * BucketW + bx];
            if (bucket == null) return 99f;

            float bestSq = 9801f; // 99^2
            for (int i = 0; i < bucket.Length; i++)
            {
                RoadSegment seg = Segments[bucket[i]];
                float t = ((p.x - seg.ax) * seg.abx + (p.y - seg.ay) * seg.aby) * seg.invLenSq;
                if (t < 0f) t = 0f;
                else if (t > 1f) t = 1f;

                float dx = p.x - (seg.ax + t * seg.abx);
                float dy = p.y - (seg.ay + t * seg.aby);
                float dSq = dx * dx + dy * dy;
                if (dSq < bestSq) bestSq = dSq;
            }

            return (float)Math.Sqrt(bestSq);
        }

        public float Elevation(Vector2 p)
        {
            float wx = p.x + 2.2f * Noise.Noise(p.x * 0.11f + 31f, p.y * 0.11f + 7f);
            float wy = p.y + 2.2f * Noise.Noise(p.x * 0.11f + 3f, p.y * 0.11f + 51f);

            float maxE = 0f;
            for (int i = 0; i < Hills.Count; i++)
            {
                Hill h = Hills[i];
                float dx = wx - h.center.x;
                float dy = wy - h.center.y;
                float qx = (dx * h.cosRot + dy * h.sinRot) / h.rx;
                float qy = (-dx * h.sinRot + dy * h.cosRot) / h.ry;
                float rSq = qx * qx + qy * qy;
                if (rSq >= 1f) continue;

                float t = 1f - (float)Math.Sqrt(rSq);
                float e = t * t * (3f - 2f * t) * h.height;
                if (e > maxE) maxE = e;
            }

            if (NoiseElevScale > 0.001f && Noise != null)
            {
                float f = Noise.Fbm((p.x + NoiseElevOffset.x) * NoiseElevFreq,
                                    (p.y + NoiseElevOffset.y) * NoiseElevFreq, 3);
                float tilt = (p.x - WorldWidth * 0.5f) * (100f / WorldWidth) * 0.0045f * ElevTiltX
                           + (p.y - WorldHeight * 0.5f) * (64f / WorldHeight) * 0.0065f * ElevTiltY;
                float rolled = SmoothStep(NoiseElevThreshold - 0.16f, 0.92f, f + tilt) * NoiseElevScale;
                if (rolled > maxE) maxE = rolled;
            }

            if (maxE <= 0f) return 0f;

            // Flatten elevation smoothly into water shores
            float waterOut = WaterSignedDistance(p);
            if (waterOut < 4.5f)
            {
                float flatten = SmoothStep(0.3f, 4.2f, waterOut);
                maxE *= flatten;
            }

            return maxE;
        }

        /// <summary>
        /// Organic forest signed-ratio field: values &lt; 1.0 are inside a wood.
        /// Combines explicit named forest groves with optional continuous noise woodland belts.
        /// </summary>
        public float ForestField(Vector2 p, out int forestIdx)
        {
            float best = 9f;
            forestIdx = -1;

            for (int i = 0; i < Forests.Count; i++)
            {
                Forest f = Forests[i];
                Vector3[] blobs = f.blobs;
                float fBest = 9f;
                for (int b = 0; b < blobs.Length; b++)
                {
                    float dx = p.x - blobs[b].x;
                    float dy = p.y - blobs[b].y;
                    float norm = (float)Math.Sqrt(dx * dx + dy * dy) / blobs[b].z;
                    if (norm < fBest) fBest = norm;
                }

                if (fBest < best)
                {
                    best = fBest;
                    forestIdx = i;
                }
            }

            float explicitVal = best;
            if (best <= 2.2f)
            {
                float warp = (Noise.Fbm(p.x * 0.35f + 91f, p.y * 0.35f + 13f, 3) - 0.5f) * 0.8f;
                explicitVal = best + warp;
            }

            if (NoiseForestDensity > 0.01f && p.x >= -1f && p.x <= WorldWidth + 1f && p.y >= -1f && p.y <= WorldHeight + 1f)
            {
                // Keep compass corner (bottom-right) and deployment centers open
                float sx = WorldWidth / 100f;
                float cxMid = WorldWidth * 0.5f;
                float cyMid = WorldHeight * 0.5f;
                bool inCompass = p.x > WorldWidth - 15f && p.y < 13f;
                float clearRadSq = (6f * sx) * (6f * sx);
                float lx = WorldWidth * 0.16f;
                float rx = WorldWidth * 0.84f;
                float dLeft = (p.x - lx) * (p.x - lx) + (p.y - cyMid) * (p.y - cyMid);
                float dRight = (p.x - rx) * (p.x - rx) + (p.y - cyMid) * (p.y - cyMid);
                if (!inCompass && dLeft > clearRadSq && dRight > clearRadSq)
                {
                    float fn = Noise.Fbm((p.x + NoiseForestOffset.x) * NoiseForestFreq,
                                         (p.y + NoiseForestOffset.y) * NoiseForestFreq, 3);
                    if (ForestBiasX != 0f || ForestBiasY != 0f)
                    {
                        fn += (p.x - cxMid) * (100f / WorldWidth) * 0.0020f * ForestBiasX
                            + (p.y - cyMid) * (64f / WorldHeight) * 0.0032f * ForestBiasY;
                    }
                    float nVal = 1f - (fn - NoiseForestThreshold) / Math.Max(0.08f, 0.22f);
                    if (nVal < 1.35f)
                    {
                        float wOut = WaterSignedDistance(p);
                        if (wOut < 1.5f) nVal += (1.5f - wOut) * 0.9f;
                        float rDist = RoadDistance(p);
                        if (rDist < RoadHalfWidth + 0.85f) nVal += (RoadHalfWidth + 0.85f - rDist) * 0.9f;
                    }
                    if (nVal < explicitVal)
                    {
                        explicitVal = nVal;
                        // Keep nearest named forestIdx only if reasonably close to its blobs; otherwise unnamed wildwood (-1)
                        if (best > 1.75f) forestIdx = -1;
                    }
                }
            }

            return explicitVal;
        }

        public bool TryGetCrossingAt(Vector2 p, out int crossingIdx)
        {
            for (int i = 0; i < Crossings.Count; i++)
            {
                Crossing cr = Crossings[i];
                Vector2 local = cr.ToLocal(p);
                if (Math.Abs(local.x) <= cr.halfExtents.x &&
                    Math.Abs(local.y) <= cr.halfExtents.y)
                {
                    crossingIdx = i;
                    return true;
                }
            }
            crossingIdx = -1;
            return false;
        }

        /// <summary>
        /// Single source of truth for terrain classification used by both the gameplay grid and painter.
        /// Priority: Bridge / Ford -> Water (River / Lake) -> Road -> Forest -> Hill -> Plains.
        /// </summary>
        public TerrainInfo Evaluate(Vector2 p)
        {
            float elev = Elevation(p);
            TerrainType type = TerrainType.Plains;
            bool impassable = false;
            bool blocksLoS = false;

            if (HasRiver && TryGetCrossingAt(p, out int crIdx))
            {
                type = Crossings[crIdx].type == CrossingType.Bridge ? TerrainType.Bridge : TerrainType.Ford;
            }
            else if (WaterSignedDistance(p) <= 0f)
            {
                if (Biome == BattleBiome.Snow) { type = TerrainType.FrozenWater; impassable = false; }
                else { type = TerrainType.River; impassable = true; }
            }
            else if (RoadDistance(p) <= RoadHalfWidth) { type = TerrainType.Road; }
            else if (ForestField(p, out _) < 1f) { type = TerrainType.Forest; blocksLoS = true; }
            else if (elev >= 0.35f) { type = Biome == BattleBiome.Desert ? TerrainType.SandDune : TerrainType.Hill; }
            else if (Biome == BattleBiome.Snow && Noise != null && Noise.Fbm(p.x * 0.08f + 13f, p.y * 0.08f + 29f, 2) > 0.62f) { type = TerrainType.DeepSnow; }
            else if (Biome == BattleBiome.Marsh && Noise != null && Noise.Fbm(p.x * 0.09f + 41f, p.y * 0.09f + 17f, 2) > 0.58f) { type = TerrainType.Bog; }

            return new TerrainInfo { type = type, elevation = elev, impassable = impassable, blocksLoS = blocksLoS, biome = Biome };
        }

        /// <summary>
        /// Returns the generated proper name of the landmark under world position p, or null if unnamed.
        /// </summary>
        public string GetFeatureName(Vector2 p)
        {
            if (HasRiver && TryGetCrossingAt(p, out int crIdx))
                return Crossings[crIdx].name;

            if (HasRiver)
            {
                float rdist = RiverDistanceAndWidth(p, out float rhw);
                if (rdist <= rhw) return RiverName;
            }

            if (LakeDistance(p, out int lakeIdx) <= 0f && lakeIdx >= 0)
                return Lakes[lakeIdx].name;

            if (HasSea && SeaSignedDistance(p) <= 0f)
                return Sea.name;

            if (RoadDistance(p) <= RoadHalfWidth)
                return null;

            if (ForestField(p, out int fIdx) < 1f)
                return fIdx >= 0 ? Forests[fIdx].name : "Wildwood";

            if (Elevation(p) >= 0.35f)
            {
                int bestHill = -1;
                float bestScore = 0f;
                float wx = p.x + 2.2f * Noise.Noise(p.x * 0.11f + 31f, p.y * 0.11f + 7f);
                float wy = p.y + 2.2f * Noise.Noise(p.x * 0.11f + 3f, p.y * 0.11f + 51f);
                for (int i = 0; i < Hills.Count; i++)
                {
                    Hill h = Hills[i];
                    float dx = wx - h.center.x;
                    float dy = wy - h.center.y;
                    float qx = (dx * h.cosRot + dy * h.sinRot) / h.rx;
                    float qy = (-dx * h.sinRot + dy * h.cosRot) / h.ry;
                    float rSq = qx * qx + qy * qy;
                    if (rSq >= 1f) continue;
                    float t = 1f - (float)Math.Sqrt(rSq);
                    float e = t * t * (3f - 2f * t) * h.height;
                    if (e > bestScore)
                    {
                        bestScore = e;
                        bestHill = i;
                    }
                }
                if (bestHill >= 0) return Hills[bestHill].name;
                return "High Ground";
            }

            return null;
        }

        public static string GetArchetypeDisplayName(MapArchetype a)
        {
            switch (a)
            {
                case MapArchetype.RiverCrossing: return "River Crossing";
                case MapArchetype.HighlandRidge: return "Highland Ridge";
                case MapArchetype.WoodedValley: return "Whispering Woods";
                case MapArchetype.OpenSteppe: return "Open Steppe";
                case MapArchetype.TwinDefiles: return "Twin Defiles";
                default: return a.ToString();
            }
        }

        public static float SmoothStep(float e0, float e1, float x)
        {
            float t = (x - e0) / (e1 - e0);
            if (t <= 0f) return 0f;
            if (t >= 1f) return 1f;
            return t * t * (3f - 2f * t);
        }
    }
}
