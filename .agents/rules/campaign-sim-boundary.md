---
trigger: glob
globs: Assets/Scripts/Sim/**/*.cs
description: Enforce headless-safe simulation constraints inside WarGame.Sim so CampaignSimTests compiles with UnityEngineShim.cs.
---

# WarGame.Sim Boundary Rules

- **No Unity runtime/UI dependencies:** Never add `using UnityEngine.UI;`, `using UnityEngine.EventSystems;`, `using TMPro;`, `using UnityEditor;`, `MonoBehaviour`, or `ScriptableObject` inside `Assets/Scripts/Sim/`.
- **Shim compatibility:** Only use `UnityEngine` types mocked in `Tools/CampaignSimTests/UnityEngineShim.cs` (`Mathf`, `Vector2`, `Vector2Int`, `Vector3`, `Rect`, `Color`, `Color32`, `ColorUtility`, `Debug`, `Application`, `Object`, `TextAsset`, `Resources`, `Random`, `JsonUtility`, `SerializeField`, `Header`, `Tooltip`, `Range`, `HideInInspector`).
- **No `WarGame.Runtime` references:** Shared constants belong in `Sim/` (e.g., `BattlefieldConstants`).
- **Serialization:** Keep campaign state classes flat and `UnityEngine.JsonUtility`-compatible (no `Dictionary` or jagged arrays in serialized fields).
- **Verify:** Run `dotnet run --project Tools/CampaignSimTests/CampaignSimTests.csproj -- .` after any change in `Assets/Scripts/Sim/`.
