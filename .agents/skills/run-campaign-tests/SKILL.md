---
name: run-campaign-tests
description: Run the headless WarGame.Sim campaign simulation test suite cross-platform (dotnet) or via Windows PowerShell scripts.
---

# Run Campaign Simulation Tests

## Cross-Platform (Linux / macOS / Windows)
```bash
dotnet run --project Tools/CampaignSimTests/CampaignSimTests.csproj -- .
```
- Automatically compiles all `.cs` files under `Assets/Scripts/Sim/` alongside `Tools/CampaignSimTests/UnityEngineShim.cs`.
- Build outputs live under `Tools/CampaignSimTests/bin/` and `obj/` (gitignored).

## Windows PowerShell (Roslyn + Unity Compile Check)
```powershell
pwsh Tools/CampaignSimTests/run_tests.ps1
pwsh Tools/CampaignSimTests/check_unity_compile.ps1
```
- `check_unity_compile.ps1` validates `WarGame.Sim`, `WarGame.Runtime`, and `WarGame.Editor` in dependency order.

## Troubleshooting
- If a compile error mentions missing `UnityEngine` types inside `Assets/Scripts/Sim/`, check `.agents/rules/campaign-sim-boundary.md` — either remove the UI/runtime dependency or move Unity view code into `Assets/Scripts/Runtime/`.
