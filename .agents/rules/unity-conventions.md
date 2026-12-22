---
trigger: model_decision
description: Apply when creating, moving, splitting, or renaming Unity scripts, folders, or .asmdef files under Assets/Scripts/.
---

# Unity Conventions & File Hygiene

- **Always move `.meta` pairs:** When moving or renaming any file or folder under `Assets/`, move its `.meta` file alongside it to preserve GUIDs.
- **Keep namespaces unchanged:** Use `WarGame`, `WarGame.Campaign`, and `WarGame.Editor` regardless of subfolder depth.
- **Do not break `Resources.Load` paths:** Keep `Assets/Resources/WorldMap/`, `Assets/Resources/Shaders/`, and `Assets/Resources/UI/` paths intact.
- **Split large files with `partial class`:** Target 250–650 lines per file (max 900). Name partials `<ClassName>.<Responsibility>.cs` in the same folder.
- **Keep `docs/REPO_MAP.md` current:** After structural edits, run `python3 Tools/generate_repo_map.py --check`.
- **Single-line `using` discipline:** Never add `UnityEditor` references outside `#if UNITY_EDITOR` in `Runtime/` or `Sim/`.
