using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    public static partial class FiefGovernanceSystem
    {
        // ----------------------------------------------------------------
        // Internal Helpers & Steward AI
        // ----------------------------------------------------------------

        private static void CompleteConstruction(CampaignState state, CongiaWorldBlueprint world, FiefState f)
        {
            ConstructionOrder order = f.activeConstruction;
            f.hasActiveConstruction = false;

            int orderMaxLv = BuildingDatabase.GetMaxBuildingLevel(order.buildingType);
            if (order.targetSlotIndex >= 0 && order.targetSlotIndex < f.buildings.Count && f.buildings[order.targetSlotIndex] != null)
            {
                f.buildings[order.targetSlotIndex].level = Math.Min(orderMaxLv, order.targetLevel);
            }
            else
            {
                // Upgrade existing if same type already present, else add new slot
                bool upgraded = false;
                for (int i = 0; i < f.buildings.Count; i++)
                {
                    if (f.buildings[i] != null && f.buildings[i].buildingType == order.buildingType)
                    {
                        f.buildings[i].level = Math.Min(orderMaxLv, order.targetLevel);
                        upgraded = true;
                        break;
                    }
                }
                if (!upgraded && f.buildings.Count < BuildingDatabase.GetMaxBuildingSlots(f.tier))
                {
                    f.buildings.Add(new BuildingSlotState
                    {
                        buildingType = order.buildingType,
                        level = Math.Max(1, Math.Min(orderMaxLv, order.targetLevel))
                    });
                }
            }

            f.maxGarrison = BuildingDatabase.ComputeFiefMaxGarrison(f);

            if (f.ownerLordId == state.playerLordId)
            {
                BuildingDefinition def = BuildingDatabase.GetDefinition(order.buildingType);
                CongiaFiefDef fDef = world.GetFief(f.fiefId);
                string fname = fDef != null ? fDef.DisplayName : $"Fief #{f.fiefId}";
                state.AddLog("Building", $"Completed {def.displayName} Lv {order.targetLevel} in {fname}.", f.fiefId);
            }
        }

        private static void RunStewardAI(CampaignState state, CongiaWorldBlueprint world, Random rng)
        {
            if (state.lords == null) return;

            for (int i = 0; i < state.lords.Count; i++)
            {
                LordState lord = state.lords[i];
                if (lord == null) continue;

                if (lord.isPlayer)
                {
                    if (lord.gold <= PlayerStewardGoldReserve) continue;
                    List<FiefState> owned = state.GetFiefsOwnedByLord(lord.id);
                    for (int f = 0; f < owned.Count && lord.gold > PlayerStewardGoldReserve; f++)
                    {
                        FiefState fief = owned[f];
                        if (!fief.stewardAutoManage || fief.IsOccupied || (fief.siege != null && fief.siege.active))
                            continue;
                        TryStewardActionForFief(state, world, lord, fief, PlayerStewardGoldReserve, rng);
                    }
                }
                else
                {
                    if (lord.gold < AiStewardGoldThreshold) continue;
                    List<FiefState> owned = state.GetFiefsOwnedByLord(lord.id);
                    if (owned.Count == 0) continue;

                    // Pick 1 eligible AI fief per 10-day cycle so AI scales steadily without burning all gold in 1 tick
                    int startIdx = rng.Next(owned.Count);
                    for (int offset = 0; offset < owned.Count; offset++)
                    {
                        FiefState fief = owned[(startIdx + offset) % owned.Count];
                        if (fief.IsOccupied || (fief.siege != null && fief.siege.active))
                            continue;
                        if (TryStewardActionForFief(state, world, lord, fief, 220f, rng))
                            break;
                    }
                }
            }
        }

        private static bool TryStewardActionForFief(
            CampaignState state,
            CongiaWorldBlueprint world,
            LordState lord,
            FiefState fief,
            float reserveGold,
            Random rng)
        {
            CongiaFiefDef fDef = world.GetFief(fief.fiefId);
            if (fDef == null) return false;

            // Emergency festival if loyalty is dangerously low
            if (fief.loyalty < 45f && lord.gold - 160f >= reserveGold)
            {
                if (PerformInvestment(state, world, lord.id, fief.fiefId, InvestmentType.CivicFestival, out _))
                    return true;
            }

            if (!fief.hasActiveConstruction)
            {
                BuildingType[] priority = GetStewardBuildingPriority(lord.personality, fDef.HasWaterAccess);
                for (int p = 0; p < priority.Length; p++)
                {
                    BuildingType bType = priority[p];
                    int curLv = fief.GetBuildingLevel(bType);
                    if (curLv >= BuildingDatabase.GetMaxBuildingLevel(bType)) continue;

                    // Skip new building if all slots full
                    if (curLv == 0 && fief.buildings.Count >= BuildingDatabase.GetMaxBuildingSlots(fief.tier))
                        continue;

                    BuildingLevelStats nextStats = BuildingDatabase.GetLevelStats(bType, curLv + 1);
                    if (lord.gold - nextStats.cost < reserveGold) continue;

                    if (StartOrUpgradeBuilding(state, world, lord.id, fief.fiefId, bType, -1, out _))
                        return true;
                }
            }

            // Surplus gold investment
            if (lord.gold > reserveGold + 350f)
            {
                InvestmentType invType = fief.prosperity < 75f
                    ? InvestmentType.ProsperityGrant
                    : (rng.Next(2) == 0 ? InvestmentType.LandDevelopment : InvestmentType.GarrisonDrill);

                if (PerformInvestment(state, world, lord.id, fief.fiefId, invType, out _))
                    return true;
            }

            return false;
        }

        private static BuildingType[] GetStewardBuildingPriority(LordPersonality personality, bool hasWater)
        {
            switch (personality)
            {
                case LordPersonality.Mercantile:
                    return hasWater
                        ? new[] { BuildingType.MarketHall, BuildingType.TradePost, BuildingType.Shipyard, BuildingType.HarborWharf, BuildingType.ResourceWorkshop, BuildingType.PavedRoads, BuildingType.Farms, BuildingType.Granary, BuildingType.Courthouse }
                        : new[] { BuildingType.MarketHall, BuildingType.TradePost, BuildingType.ResourceWorkshop, BuildingType.PavedRoads, BuildingType.Farms, BuildingType.Granary, BuildingType.Courthouse, BuildingType.Barracks };
                case LordPersonality.Warlike:
                    return new[] { BuildingType.Barracks, BuildingType.Forge, BuildingType.Fletcher, BuildingType.Fortifications, BuildingType.Stables, BuildingType.ArcheryGrounds, BuildingType.Granary, BuildingType.MarketHall };
                case LordPersonality.Cautious:
                    return new[] { BuildingType.Fortifications, BuildingType.Granary, BuildingType.Farms, BuildingType.Courthouse, BuildingType.Barracks, BuildingType.Forge, BuildingType.Temple, BuildingType.MarketHall };
                default:
                    return hasWater
                        ? new[] { BuildingType.Granary, BuildingType.Farms, BuildingType.MarketHall, BuildingType.TradePost, BuildingType.Shipyard, BuildingType.HarborWharf, BuildingType.Barracks, BuildingType.Courthouse, BuildingType.Fortifications }
                        : new[] { BuildingType.Granary, BuildingType.Farms, BuildingType.MarketHall, BuildingType.TradePost, BuildingType.ResourceWorkshop, BuildingType.Barracks, BuildingType.Courthouse, BuildingType.Fortifications };
            }
        }

        private static void ReformShatteredAiWarhost(
            CampaignState state,
            CongiaWorldBlueprint world,
            LordState lord,
            FiefState homeFief,
            int minimumSquads)
        {
            if (lord == null || lord.army == null) return;
            if (lord.army.squads == null) lord.army.squads = new List<CampaignSquadEntry>();

            // Prune dead stubs first
            for (int i = lord.army.squads.Count - 1; i >= 0; i--)
            {
                if (lord.army.squads[i] == null || lord.army.squads[i].loadout == null || lord.army.squads[i].hpRatio <= 0.01f)
                    lord.army.squads.RemoveAt(i);
            }

            lord.army.commanderHpRatio = 1f;
            lord.army.morale = Math.Max(lord.army.morale, 80);

            int cap = BuildingDatabase.GetRankSquadCap(lord.rank);
            int target = Math.Min(cap, Math.Max(1, minimumSquads));

            KingdomState kingdom = state.GetKingdom(lord.kingdomId);
            bool isNomadic = kingdom != null && kingdom.politicalSystem == PoliticalSystemType.NomadicClanMeritocracy;

            int idx = 0;
            while (lord.army.squads.Count < target)
            {
                SquadLoadout sq;
                if (isNomadic)
                {
                    sq = (idx % 3 == 0)
                        ? EquipmentDatabase.CreateDefaultLoadout(UnitType.Cavalry, "Clan Lancers")
                        : (idx % 3 == 1
                            ? new SquadLoadout { squadName = "Steppe Horsebows", unitType = UnitType.Cavalry, weapon = WeaponType.HorseBow, armor = ArmorType.Light, secondary = SecondaryType.LightSteed }
                            : EquipmentDatabase.CreateDefaultLoadout(UnitType.Infantry, "Steppe Spearmen"));
                }
                else
                {
                    int mod = idx % 4;
                    if (mod == 0 || mod == 1)
                        sq = EquipmentDatabase.CreateDefaultLoadout(UnitType.Infantry, $"{lord.houseName} Footmen");
                    else if (mod == 2)
                        sq = EquipmentDatabase.CreateDefaultLoadout(UnitType.Archers, $"{lord.houseName} Bowmen");
                    else
                        sq = EquipmentDatabase.CreateDefaultLoadout(UnitType.Cavalry, $"{lord.houseName} Horsemen");
                }

                EquipmentDatabase.SanitizeLoadout(sq);
                var newEntry = new CampaignSquadEntry
                {
                    loadout = sq,
                    hpRatio = 1f,
                    originFiefId = homeFief != null ? homeFief.fiefId : -1,
                    originKingdomId = lord.kingdomId
                };
                lord.army.squads.Add(newEntry);
                RegimentEngine.AssignNewRegiment(state, world, lord, newEntry, newEntry.originFiefId, lord.kingdomId);

                // Spend a modest levy contribution if affordable (never blocks reforming a defeated house)
                if (lord.gold > 250f)
                    lord.gold = Math.Max(150f, lord.gold - 85f);

                idx++;
            }
        }

        private static bool TryAiRecruitSquad(
            CampaignState state,
            CongiaWorldBlueprint world,
            LordState lord,
            List<FiefState> owned,
            Random rng)
        {
            int cap = BuildingDatabase.GetRankSquadCap(lord.rank);
            if (lord.army.squads.Count >= cap) return false;

            // Find an owned fief (prefer one with military buildings)
            FiefState bestFief = null;
            for (int i = 0; i < owned.Count; i++)
            {
                FiefState f = owned[i];
                if (f.IsOccupied || (f.siege != null && f.siege.active)) continue;
                if (bestFief == null || f.HasBuilding(BuildingType.Barracks) || f.HasBuilding(BuildingType.Stables))
                    bestFief = f;
            }
            if (bestFief == null) return false;

            SquadLoadout candidate;
            int roll = rng.Next(3);
            if (roll == 0 && bestFief.HasBuilding(BuildingType.Stables))
                candidate = EquipmentDatabase.CreateDefaultLoadout(UnitType.Cavalry, "House Lancers");
            else if (roll == 1 && bestFief.HasBuilding(BuildingType.ArcheryGrounds))
                candidate = EquipmentDatabase.CreateDefaultLoadout(UnitType.Archers, "Levy Bowmen");
            else
                candidate = EquipmentDatabase.CreateDefaultLoadout(UnitType.Infantry, "House Footmen");

            return RecruitSquad(state, world, lord.id, bestFief.fiefId, candidate, out _);
        }

        private static float ComputeKingdomTradeOpenness(CampaignState state, KingdomState kingdom)
        {
            if (state == null || kingdom == null || state.kingdoms == null || state.kingdoms.Count <= 1)
                return 1.0f;

            float sum = 0f;
            int partners = 0;
            for (int i = 0; i < state.kingdoms.Count; i++)
            {
                KingdomState other = state.kingdoms[i];
                if (other == null || other.id == kingdom.id) continue;

                partners++;
                float tariff = GetEffectiveTariffRate(state, kingdom.id, other.id, out bool embargoed);
                if (embargoed)
                {
                    sum += 0.65f; // Embargo depresses external trade flow
                }
                else
                {
                    KingdomTradeDeal deal = state.GetTradeDeal(kingdom.id, other.id);
                    float pactBonus = (deal != null && deal.isTradePact) ? 0.12f : 0f;
                    sum += Math.Max(0.75f, 1.05f - tariff * 0.45f + pactBonus);
                }
            }

            return partners > 0 ? ClampFloat(sum / partners, 0.70f, 1.25f) : 1.0f;
        }

        internal static float GetEffectiveTariffRate(
            CampaignState state,
            int fromKingdomId,
            int toKingdomId,
            out bool isEmbargoed)
        {
            isEmbargoed = false;
            if (fromKingdomId == toKingdomId || fromKingdomId <= 0 || toKingdomId <= 0)
                return 0f;

            if (state.AreKingdomsAtWar(fromKingdomId, toKingdomId))
            {
                isEmbargoed = true;
                return 1.0f;
            }

            KingdomTradeDeal deal = state.GetTradeDeal(fromKingdomId, toKingdomId);
            if (deal != null && deal.isEmbargo)
            {
                isEmbargoed = true;
                return 1.0f;
            }

            KingdomState kFrom = state.GetKingdom(fromKingdomId);
            KingdomState kTo = state.GetKingdom(toKingdomId);
            KingdomTariffEntry tFrom = kFrom != null ? kFrom.GetTariff(toKingdomId) : null;
            KingdomTariffEntry tTo = kTo != null ? kTo.GetTariff(fromKingdomId) : null;

            if ((tFrom != null && tFrom.embargo) || (tTo != null && tTo.embargo))
            {
                isEmbargoed = true;
                return 1.0f;
            }

            if (deal != null && deal.isTradePact)
                return Math.Min(deal.tariffRate, 0.03f);

            float rate = 0.10f;
            if (tTo != null) rate = tTo.rate;
            else if (tFrom != null) rate = tFrom.rate;
            else if (deal != null) rate = deal.tariffRate;

            return ClampFloat(rate, 0f, 0.90f);
        }

        private static bool IsFriendlyFiefForLord(CampaignState state, LordState lord, FiefState fief)
        {
            if (fief.ownerKingdomId == lord.kingdomId) return true;
            KingdomState k = state.GetKingdom(lord.kingdomId);
            if (k == null) return false;
            DiplomaticStance stance = k.GetStance(fief.ownerKingdomId);
            return stance == DiplomaticStance.Ally ||
                   stance == DiplomaticStance.Friendly ||
                   stance == DiplomaticStance.Suzerain ||
                   stance == DiplomaticStance.Vassal;
        }

        private static float Clamp01(float v) => v < 0f ? 0f : (v > 1f ? 1f : v);
        private static float ClampFloat(float v, float min, float max) => v < min ? min : (v > max ? max : v);
    }
}
