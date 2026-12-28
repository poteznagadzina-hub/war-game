#if UNITY_EDITOR
using System;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace WarGame.Editor
{
    /// <summary>
    /// Editor utility for exporting PNG previews of generated battlefields and validating
    /// layout invariants, determinism, grid/visual alignment, and paint performance.
    /// </summary>
    public static class BattlefieldPreviewExporter
    {
        private static readonly int[] PreviewSeeds =
        {
            1207, 4242, 90210, 1001, 2048, 3333, 5519, 7777, 8842, 13337
        };

        [MenuItem("WarGame/Export Battlefield Previews (10 seeds)")]
        public static void ExportPreviews()
        {
            string projectRoot = Directory.GetParent(Application.dataPath).FullName;
            string outDir = Path.Combine(projectRoot, "BattlefieldPreviews");
            Directory.CreateDirectory(outDir);

            Texture2D tex = BattlefieldPainter.CreateTargetTexture();
            var sw = new Stopwatch();

            try
            {
                double totalMs = 0.0;
                double maxMs = 0.0;

                for (int i = 0; i < PreviewSeeds.Length; i++)
                {
                    int seed = PreviewSeeds[i];
                    sw.Restart();
                    MapLayout layout = BattlefieldGenerator.Generate(seed);
                    long genMs = sw.ElapsedMilliseconds;

                    BattlefieldPainter.Paint(layout, tex);
                    sw.Stop();
                    long totalSeedMs = sw.ElapsedMilliseconds;
                    totalMs += totalSeedMs;
                    if (totalSeedMs > maxMs) maxMs = totalSeedMs;

                    bool valid = BattlefieldGenerator.ValidateLayout(layout, out string reason);
                    byte[] png = tex.EncodeToPNG();
                    string path = Path.Combine(outDir, $"field_{seed}.png");
                    File.WriteAllBytes(path, png);

                    Debug.Log($"[BattlefieldPreview] Seed {seed} ({layout.Title}): valid={valid}{(valid ? "" : " [" + reason + "]")}, " +
                              $"gen={genMs}ms, paint={totalSeedMs - genMs}ms, total={totalSeedMs}ms -> {path}");
                }

                Debug.Log($"[BattlefieldPreview] Exported {PreviewSeeds.Length} previews to {outDir}. " +
                          $"Avg={totalMs / PreviewSeeds.Length:0.0}ms, Max={maxMs:0.0}ms.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(tex);
            }
        }

        [MenuItem("WarGame/Validate 200 Battlefield Seeds")]
        public static void ValidateSeeds()
        {
            const int seedCount = 200;
            int passed = 0;
            int failed = 0;
            var sw = new Stopwatch();
            long genTotalMs = 0;
            long genMaxMs = 0;

            for (int i = 0; i < seedCount; i++)
            {
                int seed = 1000 + i * 47;
                sw.Restart();
                MapLayout layout = BattlefieldGenerator.Generate(seed);
                sw.Stop();
                genTotalMs += sw.ElapsedMilliseconds;
                if (sw.ElapsedMilliseconds > genMaxMs) genMaxMs = sw.ElapsedMilliseconds;

                if (BattlefieldGenerator.ValidateLayout(layout, out string reason))
                {
                    passed++;
                }
                else
                {
                    failed++;
                    Debug.LogError($"[SeedValidation] Seed {seed} FAILED: {reason}");
                }
            }

            // Determinism + alignment + paint timing across 5 seeds
            Texture2D texA = BattlefieldPainter.CreateTargetTexture();
            Texture2D texB = BattlefieldPainter.CreateTargetTexture();
            try
            {
                MapLayout layoutA = BattlefieldGenerator.Generate(1207);
                sw.Restart();
                BattlefieldPainter.Paint(layoutA, texA);
                sw.Stop();
                long paintMs = sw.ElapsedMilliseconds;

                MapLayout layoutB = BattlefieldGenerator.Generate(1207);
                BattlefieldPainter.Paint(layoutB, texB);

                string hashA = HashPixels(texA.GetPixels32());
                string hashB = HashPixels(texB.GetPixels32());
                bool deterministic = hashA == hashB;

                // Grid vs painter terrain agreement check on forest cells
                int totalCells = BattlefieldMap.GridW * BattlefieldMap.GridH;
                int matchedCells = 0;
                for (int gx = 0; gx < BattlefieldMap.GridW; gx++)
                {
                    float wx = (gx + 0.5f) * BattlefieldMap.CellSize;
                    for (int gy = 0; gy < BattlefieldMap.GridH; gy++)
                    {
                        float wy = (gy + 0.5f) * BattlefieldMap.CellSize;
                        TerrainInfo gridCell = layoutA.Evaluate(new Vector2(wx, wy));
                        bool painterIsForest = !(layoutA.HasRiver && layoutA.TryGetCrossingAt(new Vector2(wx, wy), out _)) &&
                                               layoutA.WaterSignedDistance(new Vector2(wx, wy)) > 0f &&
                                               layoutA.RoadDistance(new Vector2(wx, wy)) > MapLayout.RoadHalfWidth &&
                                               layoutA.ForestField(new Vector2(wx, wy), out _) < 1f;
                        if (gridCell.blocksLoS == painterIsForest)
                            matchedCells++;
                    }
                }
                float agreePct = 100f * matchedCells / totalCells;

                Debug.Log($"[SeedValidation] 200-seed summary: {passed}/{seedCount} passed ({failed} failed). " +
                          $"Gen avg={genTotalMs / (float)seedCount:F1}ms (max {genMaxMs}ms), " +
                          $"Paint({BattlefieldPainter.TexW}x{BattlefieldPainter.TexH})={paintMs}ms, Determinism={deterministic} ({hashA.Substring(0, 12)}), " +
                          $"Forest/LoS agreement={agreePct:F2}%.");

                if (failed > 0 || !deterministic || agreePct < 98f)
                {
                    Debug.LogError("[SeedValidation] One or more verification assertions failed!");
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(texA);
                UnityEngine.Object.DestroyImmediate(texB);
            }
        }

        private static string HashPixels(Color32[] px)
        {
            byte[] raw = new byte[px.Length * 4];
            for (int i = 0; i < px.Length; i++)
            {
                int o = i * 4;
                raw[o] = px[i].r;
                raw[o + 1] = px[i].g;
                raw[o + 2] = px[i].b;
                raw[o + 3] = px[i].a;
            }
            using (var sha = SHA256.Create())
            {
                return BitConverter.ToString(sha.ComputeHash(raw)).Replace("-", "");
            }
        }
    }
}
#endif
