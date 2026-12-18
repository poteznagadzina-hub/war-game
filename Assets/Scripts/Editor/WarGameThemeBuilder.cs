#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

namespace WarGame.Editor
{
    /// <summary>
    /// Automatically creates and keeps Assets/Resources/UI/BloodlinesUITheme.asset populated
    /// with the Alebardium Bloodlines UI sprites, fonts, UI SFX, and medieval ambient music loops.
    /// </summary>
    [InitializeOnLoad]
    public static class WarGameThemeBuilder
    {
        static WarGameThemeBuilder()
        {
            EditorApplication.delayCall += EnsureThemeAsset;
        }

        public static void EnsureThemeAsset()
        {
            BloodlinesUITheme existing = AssetDatabase.LoadAssetAtPath<BloodlinesUITheme>(BloodlinesUITheme.AssetPath);
            bool missingUiSfx = existing != null && (existing.buttonClickSfx == null || existing.buttonHoverSfx == null ||
                                                     existing.buttonConfirmSfx == null || existing.buttonBackSfx == null ||
                                                     existing.buttonClickSfx.name == "Click Button SFX");
            if (existing == null || existing.frameBackground == null || existing.battleMusic == null || existing.battleMusic.Length == 0 || missingUiSfx)
            {
                RebuildThemeAsset(silent: true);
            }
        }

        [MenuItem("WarGame/Rebuild Bloodlines UI & Music Theme")]
        public static void RebuildThemeMenu()
        {
            RebuildThemeAsset(silent: false);
        }

        public static void RebuildThemeAsset(bool silent)
        {
            if (!AssetDatabase.IsValidFolder("Assets/Resources"))
                AssetDatabase.CreateFolder("Assets", "Resources");
            if (!AssetDatabase.IsValidFolder("Assets/Resources/UI"))
                AssetDatabase.CreateFolder("Assets/Resources", "UI");

            BloodlinesUITheme theme = AssetDatabase.LoadAssetAtPath<BloodlinesUITheme>(BloodlinesUITheme.AssetPath);
            if (theme == null)
            {
                theme = ScriptableObject.CreateInstance<BloodlinesUITheme>();
                BloodlinesUITheme.PopulateInEditor(theme);
                AssetDatabase.CreateAsset(theme, BloodlinesUITheme.AssetPath);
            }
            else
            {
                BloodlinesUITheme.PopulateInEditor(theme);
                EditorUtility.SetDirty(theme);
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            if (!silent)
            {
                int battleCount = theme.battleMusic != null ? theme.battleMusic.Length : 0;
                Debug.Log($"[WarGame] Rebuilt BloodlinesUITheme at {BloodlinesUITheme.AssetPath} ({battleCount} battle tracks wired).");
            }
        }
    }
}
#endif
