# `Assets/Scripts/Sim/` — `WarGame.Sim.asmdef`

Headless-safe simulation, data schemas, and procedural generators. Compiles both inside Unity and outside Unity via `Tools/CampaignSimTests/UnityEngineShim.cs` (no `MonoBehaviour`, `UnityEngine.UI`, or `TMPro`).

| Folder | Contents |
| --- | --- |
| `Core/` | `GameEnums`, `BattleDataTypes`, `EquipmentDatabase`, `SkillTreeData` |
| `Battlefield/` | `BattlefieldConstants`, `MapGenerationConfig`, `MapLayout`, `SeededNoise`, `MapNameGenerator`, `BattlefieldGenerator.*` |
| `Campaign/Core/` | `CampaignEnums`, `CampaignState`, `BuildingDatabase`, `CampaignSimulation`, `CampaignWorldInitializer.*`, `CampaignSaveStore.*` |
| `Campaign/WorldData/` | `CongiaWorldData`, `CongiaTerrainGrid.*` |
| `Campaign/Governance/` | `FiefGovernanceSystem.*` |
| `Campaign/Politics/` | `PoliticsSystem.*` |
| `Campaign/DiplomacyTrade/` | `DiplomacyTradeSystem.*` |
| `Campaign/Armies/` | `CampaignArmySystem.*` |
| `Campaign/BattleBridge/` | `CampaignBattleBridge.*` |
| `Campaign/Economy/` | `EconomyEnums`, `EconomyData`, `ProductionRecipeCatalog`, `EconomyInitializer`, `MarketPricingEngine`, `ProductionEngine`, `PopulationDemandEngine`, `WorldShockEngine`, `TradeFlowEngine`, `CaravanSystem`, `FiscalMonetaryEngine`, `BankingAndDebtEngine`, `PlayerTradingSystem`, `EconomySystem` |
| `Campaign/Logistics/` | `LogisticsSystem` |
| `Campaign/Dynasty/` | `DynastyEnums`, `DynastyData`, `DynastyInitializer`, `BondAndTraitEngine`, `MarriageAndDivorceEngine`, `BallAndEventEngine`, `IntrigueAndSecretsEngine`, `LifecycleAndSuccessionEngine`, `DynastySystem` |

Matching Unity views/UIs live under `Assets/Scripts/Runtime/`. See `docs/REPO_MAP.md` for line counts and partial files.
