---
trigger: glob
globs: Assets/Scripts/Runtime/**/*UI*.cs,Assets/Scripts/Runtime/**/*Panel*.cs,Assets/Scripts/Runtime/**/*Modal*.cs,Assets/Scripts/Runtime/**/*HUD*.cs
description: Conventions for Bloodlines-themed uGUI screens built in code.
---

# Bloodlines UI Conventions

- Use `BloodlinesUITheme` and `BloodlinesUIHelper` (`Assets/Scripts/Runtime/SharedUI/`) for panels, buttons, fonts, and styling instead of duplicating boilerplate.
- Keep tab-heavy UIs split into `partial` files (`<Screen>.<TabName>Tab.cs`, e.g., `DiplomacyTradeUI.TradeTab.cs`).
- All UI screens live on the shared `BattleCanvas` and are wired via `BattleBootstrap.cs` or `CampaignManager.cs`.
- Never place simulation rules or economy math inside UI classes — call into `WarGame.Sim` systems (`FiefGovernanceSystem`, `PoliticsSystem`, `DiplomacyTradeSystem`, `CampaignArmySystem`, `CampaignBattleBridge`).
