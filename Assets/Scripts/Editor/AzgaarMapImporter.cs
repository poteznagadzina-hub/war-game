#if UNITY_EDITOR
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace WarGame.Editor
{
    /// <summary>
    /// Editor menu importer that runs Tools/bake_congia_map.py on a selected Azgaar FMG Full JSON
    /// export, refreshes Unity's AssetDatabase, and applies lossless TextureImporter settings.
    /// </summary>
    public static class AzgaarMapImporter
    {
        public const string WorldMapFolder = "Assets/Resources/WorldMap";
        public const string ProvinceIdAssetPath = "Assets/Resources/WorldMap/congia_province_id.png";
        public const string ParchmentAssetPath = "Assets/Resources/WorldMap/congia_parchment.png";
        public const string WorldJsonAssetPath = "Assets/Resources/WorldMap/congia_world.json";
        private const string BakerRelativeScript = "Tools/bake_congia_map.py";

        [MenuItem("WarGame/Import Azgaar Map JSON...")]
        public static void ImportAzgaarMapJson()
        {
            string projectRoot = Directory.GetParent(Application.dataPath)?.FullName ?? string.Empty;
            string scriptPath = Path.Combine(projectRoot, BakerRelativeScript);
            if (!File.Exists(scriptPath))
            {
                string msg = $"[AzgaarMapImporter] Baker script not found at: {scriptPath}";
                Debug.LogError(msg);
                EditorUtility.DisplayDialog("Azgaar Map Import Failed", msg, "OK");
                return;
            }

            string defaultDir = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string jsonPath = EditorUtility.OpenFilePanel("Select Azgaar FMG Full JSON", defaultDir, "json");
            if (string.IsNullOrEmpty(jsonPath))
            {
                return;
            }

            string outputDir = Path.Combine(projectRoot, WorldMapFolder);
            Directory.CreateDirectory(outputDir);

            bool success = RunBakerProcess(projectRoot, scriptPath, jsonPath, outputDir, out string stdOut, out string stdErr);
            if (!success)
            {
                string errorSummary = string.IsNullOrWhiteSpace(stdErr) ? stdOut : stdErr;
                Debug.LogError($"[AzgaarMapImporter] Failed to bake Azgaar map.\n{errorSummary}");
                EditorUtility.DisplayDialog(
                    "Azgaar Map Import Failed",
                    "Could not bake the Azgaar JSON. Ensure Python 3 with Pillow (PIL) and NumPy is installed and on PATH.\n\n" + errorSummary,
                    "OK");
                return;
            }

            if (!string.IsNullOrWhiteSpace(stdOut))
            {
                Debug.Log($"[AzgaarMapImporter] Baker output:\n{stdOut.Trim()}");
            }

            AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);
            ConfigureWorldMapTextures();
            AssetDatabase.Refresh();

            Debug.Log($"[AzgaarMapImporter] Successfully imported Azgaar map from '{jsonPath}' into '{WorldMapFolder}'.");
        }

        /// <summary>
        /// Explicitly enforces TextureImporter settings on baked Congia textures and reimports them.
        /// </summary>
        public static void ConfigureWorldMapTextures()
        {
            var idImporter = AssetImporter.GetAtPath(ProvinceIdAssetPath) as TextureImporter;
            if (idImporter != null)
            {
                CongiaTexturePostprocessor.ApplyProvinceIdSettings(idImporter);
                idImporter.SaveAndReimport();
            }
            else
            {
                Debug.LogWarning($"[AzgaarMapImporter] TextureImporter not found for {ProvinceIdAssetPath}");
            }

            var parchmentImporter = AssetImporter.GetAtPath(ParchmentAssetPath) as TextureImporter;
            if (parchmentImporter != null)
            {
                CongiaTexturePostprocessor.ApplyParchmentSettings(parchmentImporter);
                parchmentImporter.SaveAndReimport();
            }
            else
            {
                Debug.LogWarning($"[AzgaarMapImporter] TextureImporter not found for {ParchmentAssetPath}");
            }
        }

        private static bool RunBakerProcess(
            string workingDir,
            string scriptPath,
            string jsonPath,
            string outputDir,
            out string stdOut,
            out string stdErr)
        {
            string[] pythonCandidates = { "python", "python3", "py" };
            string args = $"\"{scriptPath}\" \"{jsonPath}\" \"{outputDir}\"";
            string lastError = string.Empty;

            foreach (string exe in pythonCandidates)
            {
                var psi = new ProcessStartInfo
                {
                    FileName = exe,
                    Arguments = args,
                    WorkingDirectory = workingDir,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true,
                };

                try
                {
                    using (Process proc = Process.Start(psi))
                    {
                        if (proc == null)
                        {
                            lastError = $"Unable to start process '{exe}'.";
                            continue;
                        }

                        stdOut = proc.StandardOutput.ReadToEnd();
                        stdErr = proc.StandardError.ReadToEnd();
                        proc.WaitForExit();

                        if (proc.ExitCode == 0)
                        {
                            return true;
                        }

                        // Python launched and ran the script, but the script exited with an error.
                        lastError = $"Process '{exe}' exited with code {proc.ExitCode}.\n{stdErr}";
                        return false;
                    }
                }
                catch (Win32Exception ex)
                {
                    lastError = $"Executable '{exe}' not found: {ex.Message}";
                }
                catch (Exception ex)
                {
                    lastError = $"Error invoking '{exe}': {ex.Message}";
                }
            }

            stdOut = string.Empty;
            stdErr = $"Python 3 interpreter not found on PATH (tried: python, python3, py). Last error: {lastError}";
            return false;
        }
    }

    /// <summary>
    /// Enforces exact import settings for Congia world map textures on every Unity import/reimport.
    /// Prevents sRGB gamma conversion, compression artifacts, mip bleeding, or NPOT rescaling
    /// from corrupting 16-bit province ID lookups in congia_province_id.png.
    /// </summary>
    public class CongiaTexturePostprocessor : AssetPostprocessor
    {
        private void OnPreprocessTexture()
        {
            if (string.IsNullOrEmpty(assetPath))
            {
                return;
            }

            string normalized = assetPath.Replace('\\', '/');
            var importer = assetImporter as TextureImporter;
            if (importer == null)
            {
                return;
            }

            if (normalized.Equals(AzgaarMapImporter.ProvinceIdAssetPath, StringComparison.OrdinalIgnoreCase)
                || normalized.EndsWith("/" + AzgaarMapImporter.ProvinceIdAssetPath, StringComparison.OrdinalIgnoreCase))
            {
                ApplyProvinceIdSettings(importer);
            }
            else if (normalized.Equals(AzgaarMapImporter.ParchmentAssetPath, StringComparison.OrdinalIgnoreCase)
                || normalized.EndsWith("/" + AzgaarMapImporter.ParchmentAssetPath, StringComparison.OrdinalIgnoreCase))
            {
                ApplyParchmentSettings(importer);
            }
        }

        public static void ApplyProvinceIdSettings(TextureImporter importer)
        {
            importer.textureType = TextureImporterType.Default;
            importer.sRGBTexture = false;
            importer.filterMode = FilterMode.Point;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.mipmapEnabled = false;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.isReadable = true;
            importer.maxTextureSize = 4096;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency = false;
            importer.wrapMode = TextureWrapMode.Clamp;
        }

        public static void ApplyParchmentSettings(TextureImporter importer)
        {
            importer.textureType = TextureImporterType.Default;
            importer.sRGBTexture = true;
            importer.maxTextureSize = 4096;
            importer.filterMode = FilterMode.Trilinear;
            importer.anisoLevel = 8;
            importer.mipmapEnabled = true;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.wrapMode = TextureWrapMode.Clamp;
        }
    }
}
#endif
