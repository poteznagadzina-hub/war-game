# WarGame — AI Agent Guide

Unity **2022.3.47f1** 2D strategy project combining a tactical Kriegsspiel battle simulator (`WarGame`) and the **Congia** grand-strategy campaign (`WarGame.Campaign`). Code-bootstrapped from `Assets/Scripts/Runtime/Bootstrap/BattleBootstrap.cs` (`SampleScene.unity` has zero script refs).

## Context-Saving Rules (Read First)
1. **Start with `docs/REPO_MAP.md`** instead of running broad file searches across the repo.
2. **Read only the target feature folder** and the specific `partial` file you need (e.g., `CampaignArmySystem.AI.cs`, not all 8 parts).
3. **Never read raw world/media assets**: `Assets/Resources/WorldMap/*`, `Assets/Alebardium/`, `Assets/Rowlan/`, `Assets/UI Soundpack/`, `Assets/10 Fantasy Medieval Ambient Tracks/`, `BattlefieldPreviews/`. Query `congia_world.json` via short `python3 -c` or `jq` snippets.
4. Keep new/edited `.cs` and `.py` files focused (**< 700 lines target, < 900 lines max**). Split with `partial class` suffixes.
5. After adding, moving, or splitting files, run `python3 Tools/generate_repo_map.py --check`.

## Assembly Boundaries
- **`Assets/Scripts/Sim/` (`WarGame.Sim.asmdef`)** — Headless-safe simulation & data (`Core`, `Battlefield`, `Campaign/*`). Uses core `UnityEngine` value types only — **no** `MonoBehaviour`, `UnityEngine.UI`, `TMPro`, or `Runtime` refs. Compiles outside Unity via `UnityEngineShim.cs`.
- **`Assets/Scripts/Runtime/` (`WarGame.Runtime.asmdef`)** — Unity `MonoBehaviour`s, UI, visuals, input, bootstrap (`SharedUI`, `Tactical/*`, `Campaign/*`). References `WarGame.Sim` + `UnityEngine.UI`.
- **`Assets/Scripts/Editor/` (`WarGame.Editor.asmdef`)** — Editor-only utilities.

Namespaces stay flat (`WarGame`, `WarGame.Campaign`, `WarGame.Editor`) across folders.

## Feature Map (Sim ↔ Runtime)
| Feature | Headless Sim (`Assets/Scripts/Sim/`) | Unity View/UI (`Assets/Scripts/Runtime/`) |
| --- | --- | --- |
| Core / Shared | `Core/`, `Campaign/Core/` | `SharedUI/`, `Bootstrap/`, `Campaign/Core/` |
| Battlefield | `Battlefield/` | `Tactical/Visuals/`, `Tactical/Battle/`, `Tactical/Command/`, `Tactical/AI/`, `Tactical/ArmySetup/`, `Tactical/UI/` |
| World Map | `Campaign/WorldData/` | `Campaign/WorldMap/` |
| Governance | `Campaign/Governance/` | `Campaign/Governance/` |
| Politics | `Campaign/Politics/` | `Campaign/Politics/` |
| Diplomacy & Trade | `Campaign/DiplomacyTrade/` | `Campaign/DiplomacyTrade/` |
| Armies | `Campaign/Armies/` | `Campaign/Armies/` |
| Battle Bridge | `Campaign/BattleBridge/` | `Campaign/BattleBridge/` |

## Common Commands
- **Run headless tests (cross-platform):** `dotnet run --project Tools/CampaignSimTests/CampaignSimTests.csproj -- .`
- **Refresh repo map & size check:** `python3 Tools/generate_repo_map.py --check`
- **Bake Congia world map:** `python3 Tools/bake_congia_map.py [input_json] [output_dir]` (modular code in `Tools/congia_baker/`)
- **Windows compile check:** `pwsh Tools/CampaignSimTests/check_unity_compile.ps1`

## Scoped Rules & Skills (`.agents/`)
- `.agents/rules/campaign-sim-boundary.md` — rules for `Assets/Scripts/Sim/**`
- `.agents/rules/unity-conventions.md` — `.meta` pairing, namespaces, `partial` splits
- `.agents/rules/ui-bloodlines.md` — Bloodlines UI theme & helper conventions
- `.agents/skills/` — on-demand runbooks: `run-campaign-tests`, `bake-congia-map`, `add-campaign-feature`
