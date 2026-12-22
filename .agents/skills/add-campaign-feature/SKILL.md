---
name: add-campaign-feature
description: Add a new grand-strategy campaign feature following WarGame's Sim/Runtime feature-slice layout, partial-class conventions, and repo-map workflow.
---

# Add a Campaign Feature

1. **Create matching feature folders** on both sides:
   - `Assets/Scripts/Sim/Campaign/<Feature>/` — pure/headless simulation & state (`WarGame.Sim.asmdef`)
   - `Assets/Scripts/Runtime/Campaign/<Feature>/` — Unity UI/visuals (`WarGame.Runtime.asmdef`)
2. **Keep namespace `WarGame.Campaign`.**
3. **Register state & tick hooks:**
   - State fields in `Sim/Campaign/Core/CampaignState.cs` (flat, `JsonUtility`-compatible).
   - Daily/monthly ticks in `Sim/Campaign/Core/CampaignSimulation.cs`.
   - UI wiring in `Runtime/Campaign/Core/CampaignManager.cs` / `CampaignHUD.cs`.
4. **Stay under 700 lines per file:** split large classes as `<Class>.<Responsibility>.cs` partials.
5. **Add headless tests** in `Tools/CampaignSimTests/` and run:
   ```bash
   dotnet run --project Tools/CampaignSimTests/CampaignSimTests.csproj -- .
   ```
6. **Refresh navigation index:**
   ```bash
   python3 Tools/generate_repo_map.py --check
   ```
