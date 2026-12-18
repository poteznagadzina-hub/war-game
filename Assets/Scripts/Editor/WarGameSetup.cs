#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;

namespace WarGame.Editor
{
    /// <summary>
    /// Editor menu helper to generate editable UnitArchetype ScriptableObject assets
    /// under Assets/Resources/Units/ for tweaking unit balance in the Inspector.
    /// </summary>
    public static class WarGameSetup
    {
        [MenuItem("WarGame/Generate Unit Archetype Assets")]
        public static void GenerateUnitAssets()
        {
            const string folder = "Assets/Resources/Units";
            if (!AssetDatabase.IsValidFolder("Assets/Resources"))
                AssetDatabase.CreateFolder("Assets", "Resources");
            if (!AssetDatabase.IsValidFolder(folder))
                AssetDatabase.CreateFolder("Assets/Resources", "Units");

            foreach (UnitType ut in new[] { UnitType.Infantry, UnitType.Archers, UnitType.Cavalry, UnitType.Commander })
            {
                string path = Path.Combine(folder, $"{ut}.asset").Replace("\\", "/");
                UnitArchetype existing = AssetDatabase.LoadAssetAtPath<UnitArchetype>(path);
                if (existing == null)
                {
                    UnitArchetype created = UnitArchetype.CreateDefault(ut);
                    AssetDatabase.CreateAsset(created, path);
                }
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[WarGame] UnitArchetype assets ready under Assets/Resources/Units/");
        }
    }
}
#endif
