using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using WarGame;
using WarGame.Campaign;

namespace CampaignSimTests
{
    internal static class NationSpecialtyTests
    {
        public static void Register(Action<string, Action> run, Func<CongiaWorldBlueprint> getWorld)
        {
            run("Specialty_All6Kingdoms_ValidPurePositive", () => TestAll6Kingdoms(getWorld()));
            run("Specialty_PermanentOriginStamping_SurvivesDealCancel", () => TestPermanentOriginStamping(getWorld()));
            run("Specialty_AdditiveStacking_WithForgeFletcherStablesLv10", () => TestAdditiveStacking(getWorld()));
            run("Specialty_GatingAndRoyaltyTiers", () => TestGatingAndRoyaltyTiers(getWorld()));
            run("Specialty_RoyaltyCreditedToHostTreasury_RecruitAndReinforce", () => TestRoyaltyTreasuryPayouts(getWorld()));
            run("Specialty_DeclareWarAndEmbargo_AutoCancelPact", () => TestAutoCancelOnWarAndEmbargo(getWorld()));
            run("Specialty_StartingWarhostsAndGarrisons_ReceiveSpecialties", () => TestStartingWarhostsAndGarrisons(getWorld()));
            run("Specialty_CouncilMotion_RecruitmentPactPassesAndActivates", () => TestCouncilMotionRecruitmentPact(getWorld()));
            run("Specialty_AiBiweeklyDiplomacy_SignsRecruitmentDeals", () => TestAiBiweeklyRecruitmentDeals(getWorld()));
            run("Specialty_SaveLoadRoundTrip_AndLegacyDefaults", () => TestSaveLoadAndLegacyDefaults(getWorld()));
        }

        private static void EnsurePeacefulBaseline(CampaignState state, int kA, int kB)
        {
            if (state.wars != null)
            {
                for (int i = 0; i < state.wars.Count; i++)
                {
                    if (state.wars[i] != null && state.wars[i].AreOpponents(kA, kB))
                        state.wars[i].isActive = false;
                }
            }
            KingdomState ka = state.GetKingdom(kA);
            KingdomState kb = state.GetKingdom(kB);
            ka?.SetTariff(kB, 0.10f, false);
            kb?.SetTariff(kA, 0.10f, false);
            KingdomTradeDeal deal = state.GetTradeDeal(kA, kB);
            if (deal != null)
            {
                deal.isEmbargo = false;
                deal.isRecruitmentPact = false;
                deal.recruitmentRoyaltyRate = 0f;
            }
            DiplomacyTradeSystem.SetRelation(state, kA, kB, DiplomaticStance.Neutral);
        }

        private static FiefState FindAndPrepareFiefInKingdom(CampaignState state, int kingdomId)
        {
            FiefState f = state.GetFiefsOwnedByKingdom(kingdomId)[0];
            f.occupierKingdomId = -1;
            f.occupierLordId = -1;
            if (f.siege != null) f.siege.active = false;
            SetBuilding(f, BuildingType.Barracks, 2);
            SetBuilding(f, BuildingType.ArcheryGrounds, 2);
            SetBuilding(f, BuildingType.Stables, 2);
            return f;
        }

        private static void SetBuilding(FiefState fief, BuildingType type, int level)
        {
            if (fief.buildings == null) fief.buildings = new List<BuildingSlotState>();
            for (int i = 0; i < fief.buildings.Count; i++)
            {
                if (fief.buildings[i] != null && fief.buildings[i].buildingType == type)
                {
                    fief.buildings[i].level = level;
                    return;
                }
            }
            fief.buildings.Add(new BuildingSlotState { buildingType = type, level = level });
        }

        private static void TestAll6Kingdoms(CongiaWorldBlueprint world)
        {
            var all = NationSpecialtyDatabase.GetAllSpecialties();
            TestAssert.Equal(6, all.Count, "6 nation specialties");

            for (int kid = 1; kid <= 6; kid++)
            {
                NationSpecialtyDef s = NationSpecialtyDatabase.GetSpecialty(kid);
                TestAssert.NotNull(s, $"Specialty for kingdom {kid}");
                TestAssert.True(!string.IsNullOrWhiteSpace(s.title), $"K{kid} title");
                TestAssert.True(
                    s.infWeaponDamagePct >= 0f && s.infArmorPct >= 0f && s.infMaxHpPct >= 0f && s.infMaxOrgPct >= 0f &&
                    s.archRangedDamagePct >= 0f && s.archFireRatePct >= 0f && s.archRangedRangePct >= 0f &&
                    s.cavChargeBonusPct >= 0f && s.cavArmorPct >= 0f && s.cavMaxHpPct >= 0f &&
                    s.cavSpeedPct >= 0f && s.cavCourierSpeedPct >= 0f,
                    $"K{kid} all specialty fields must be non-negative");
            }

            // Spot check exact locked numbers for all 6 kingdoms
            var b1 = NationSpecialtyDatabase.GetSpecialtyForUnit(1, UnitType.Infantry);
            TestAssert.Approx(0.12f, b1.maxHpBonusPct, 0.001f, "Balboland inf maxHP");
            TestAssert.Approx(0.15f, b1.orgBonusPct, 0.001f, "Balboland inf maxOrg");
            TestAssert.Approx(0.10f, b1.armorBonusPct, 0.001f, "Balboland inf armor");

            var b2 = NationSpecialtyDatabase.GetSpecialtyForUnit(2, UnitType.Archers);
            TestAssert.Approx(0.16f, b2.rangedDamageBonusPct, 0.001f, "Ottermarch arch rangedDamage");
            TestAssert.Approx(0.14f, b2.fireRateBonusPct, 0.001f, "Ottermarch arch fireRate");
            TestAssert.Approx(0.08f, b2.rangedRangeBonusPct, 0.001f, "Ottermarch arch rangedRange");

            var b3Inf = NationSpecialtyDatabase.GetSpecialtyForUnit(3, UnitType.Infantry);
            var b3Arc = NationSpecialtyDatabase.GetSpecialtyForUnit(3, UnitType.Archers);
            TestAssert.Approx(0.14f, b3Inf.weaponDamageBonusPct, 0.001f, "Pikeland inf weaponDamage");
            TestAssert.Approx(0.10f, b3Inf.maxHpBonusPct, 0.001f, "Pikeland inf maxHP");
            TestAssert.Approx(0.12f, b3Arc.rangedRangeBonusPct, 0.001f, "Pikeland arch rangedRange");

            var b4 = NationSpecialtyDatabase.GetSpecialtyForUnit(4, UnitType.Cavalry);
            TestAssert.Approx(0.20f, b4.chargeBonusPct, 0.001f, "Hazelshore cav chargeBonus");
            TestAssert.Approx(0.12f, b4.armorBonusPct, 0.001f, "Hazelshore cav armor");
            TestAssert.Approx(0.08f, b4.maxHpBonusPct, 0.001f, "Hazelshore cav maxHP");

            var b5 = NationSpecialtyDatabase.GetSpecialtyForUnit(5, UnitType.Cavalry);
            TestAssert.Approx(0.22f, b5.cavalrySpeedBonusPct, 0.001f, "Ippolitana cav speed");
            TestAssert.Approx(0.22f, b5.courierSpeedBonusPct, 0.001f, "Ippolitana courier speed");
            TestAssert.Approx(0.12f, b5.chargeBonusPct, 0.001f, "Ippolitana cav chargeBonus");

            var b6 = NationSpecialtyDatabase.GetSpecialtyForUnit(6, UnitType.Infantry);
            TestAssert.Approx(0.16f, b6.weaponDamageBonusPct, 0.001f, "Ledsia inf weaponDamage");
            TestAssert.Approx(0.14f, b6.armorBonusPct, 0.001f, "Ledsia inf armor");
            TestAssert.Approx(0.10f, b6.orgBonusPct, 0.001f, "Ledsia inf maxOrg");
        }

        private static void TestPermanentOriginStamping(CongiaWorldBlueprint world)
        {
            int startFief = CampaignWorldInitializer.SuggestStartingFief(world, 1);
            CampaignState state = CampaignWorldInitializer.CreateNewCampaign(world, 1, startFief, "Tester", "House Perm", "#C8A048", 42);
            LordState player = state.GetPlayerLord();
            player.gold = 5000f;

            EnsurePeacefulBaseline(state, 1, 2);
            DiplomacyTradeSystem.SetRelation(state, 1, 2, DiplomaticStance.Friendly);
            TestAssert.True(DiplomacyTradeSystem.SignRecruitmentDeal(state, 1, 2, out string signMsg), signMsg);

            FiefState otterFief = FindAndPrepareFiefInKingdom(state, 2);
            SquadLoadout xbow = EquipmentDatabase.CreateDefaultLoadout(UnitType.Archers, "Otter Arbalests");
            xbow.weapon = WeaponType.Crossbow;

            TestAssert.True(FiefGovernanceSystem.RecruitSquad(state, world, player.id, otterFief.fiefId, xbow, out string rMsg), rMsg);
            CampaignSquadEntry recruited = player.army.squads[player.army.squads.Count - 1];
            TestAssert.Equal(2, recruited.originKingdomId, "Stamped with Ottermarch #2");
            TestAssert.True(recruited.rangedDamageBonusPct >= 0.16f, "rangedDamage stamped");
            TestAssert.Approx(0.14f, recruited.fireRateBonusPct, 0.001f, "fireRate stamped");

            // Cancel the recruitment deal; existing squad must keep bonuses, new recruitment must be blocked
            TestAssert.True(DiplomacyTradeSystem.CancelRecruitmentDeal(state, 1, 2, out _), "Cancel deal");
            TestAssert.Equal(2, recruited.originKingdomId, "originKingdomId remains after cancel");
            TestAssert.True(recruited.rangedDamageBonusPct >= 0.16f, "rangedDamage remains after cancel");
            TestAssert.Approx(0.14f, recruited.fireRateBonusPct, 0.001f, "fireRate remains after cancel");
            TestAssert.True(!FiefGovernanceSystem.RecruitSquad(state, world, player.id, otterFief.fiefId, xbow, out _),
                "New recruitment blocked after deal cancelled");
        }

        private static void TestAdditiveStacking(CongiaWorldBlueprint world)
        {
            int startFief = CampaignWorldInitializer.SuggestStartingFief(world, 6);
            CampaignState state = CampaignWorldInitializer.CreateNewCampaign(world, 6, startFief, "Tester", "House Stack", "#C8A048", 55);
            LordState player = state.GetPlayerLord();
            player.gold = 10000f;

            // Ledsia (#6) Infantry + Forge Lv10
            FiefState ledFief = state.GetFief(startFief);
            SetBuilding(ledFief, BuildingType.Barracks, 2);
            SetBuilding(ledFief, BuildingType.Forge, 10);
            FiefBuildingBonuses b = BuildingDatabase.ComputeFiefBuildingBonuses(ledFief);
            SquadLoadout inf = EquipmentDatabase.CreateDefaultLoadout(UnitType.Infantry, "Vanguard Foot");
            TestAssert.True(FiefGovernanceSystem.RecruitSquad(state, world, player.id, ledFief.fiefId, inf, out string mInf), mInf);
            CampaignSquadEntry eInf = player.army.squads[player.army.squads.Count - 1];
            TestAssert.Approx(b.weaponDamageBonusPct + 0.16f, eInf.weaponDamageBonusPct, 0.001f, "Forge Lv10 + Ledsia Dmg additive");
            TestAssert.Approx(b.armorBonusPct + 0.14f, eInf.armorBonusPct, 0.001f, "Forge Lv10 + Ledsia Armor additive");
            TestAssert.Approx(0.10f, eInf.orgBonusPct, 0.001f, "Ledsia Org");

            // Ottermarch (#2) Archers + Fletcher Lv10
            EnsurePeacefulBaseline(state, 6, 2);
            DiplomacyTradeSystem.SetRelation(state, 6, 2, DiplomaticStance.Ally);
            FiefState otterFief = FindAndPrepareFiefInKingdom(state, 2);
            SetBuilding(otterFief, BuildingType.Fletcher, 10);
            FiefBuildingBonuses fb = BuildingDatabase.ComputeFiefBuildingBonuses(otterFief);
            SquadLoadout arc = EquipmentDatabase.CreateDefaultLoadout(UnitType.Archers, "Guild Crossbows");
            TestAssert.True(FiefGovernanceSystem.RecruitSquad(state, world, player.id, otterFief.fiefId, arc, out string mArc), mArc);
            CampaignSquadEntry eArc = player.army.squads[player.army.squads.Count - 1];
            TestAssert.Approx(fb.rangedDamageBonusPct + 0.16f, eArc.rangedDamageBonusPct, 0.001f, "Fletcher Lv10 + Ottermarch RDmg additive");
            TestAssert.Approx(fb.rangedRangeBonusPct + 0.08f, eArc.rangedRangeBonusPct, 0.001f, "Fletcher Lv10 + Ottermarch Range additive");
            TestAssert.Approx(0.14f, eArc.fireRateBonusPct, 0.001f, "Ottermarch RoF");

            // Ippolitana (#5) Cavalry + Stables Lv10
            EnsurePeacefulBaseline(state, 6, 5);
            DiplomacyTradeSystem.SetRelation(state, 6, 5, DiplomaticStance.Ally);
            FiefState ippFief = FindAndPrepareFiefInKingdom(state, 5);
            SetBuilding(ippFief, BuildingType.Stables, 10);
            FiefBuildingBonuses sb = BuildingDatabase.ComputeFiefBuildingBonuses(ippFief);
            SquadLoadout cav = EquipmentDatabase.CreateDefaultLoadout(UnitType.Cavalry, "Steppe Riders");
            TestAssert.True(FiefGovernanceSystem.RecruitSquad(state, world, player.id, ippFief.fiefId, cav, out string mCav), mCav);
            CampaignSquadEntry eCav = player.army.squads[player.army.squads.Count - 1];
            TestAssert.Approx(sb.cavalrySpeedBonusPct + 0.22f, eCav.cavalrySpeedBonusPct, 0.001f, "Stables Lv10 + Ippolitana CavSpd additive");
            TestAssert.Approx(sb.courierSpeedBonusPct + 0.22f, eCav.courierSpeedBonusPct, 0.001f, "Stables Lv10 + Ippolitana Courier additive");
            TestAssert.Approx(0.12f, eCav.chargeBonusPct, 0.001f, "Ippolitana Charge");
        }

        private static void TestGatingAndRoyaltyTiers(CongiaWorldBlueprint world)
        {
            int startFief = CampaignWorldInitializer.SuggestStartingFief(world, 1);
            CampaignState state = CampaignWorldInitializer.CreateNewCampaign(world, 1, startFief, "Tester", "House Gate", "#C8A048", 101);
            LordState player = state.GetPlayerLord();
            FiefState ownFief = state.GetFief(startFief);
            FiefState foreignFief = FindAndPrepareFiefInKingdom(state, 4);

            // Own = 0%
            TestAssert.True(FiefGovernanceSystem.CanRecruitOrReinforceAtFief(state, player.id, ownFief.fiefId, out float rOwn, out _), "Own allowed");
            TestAssert.Approx(0f, rOwn, 0.0001f, "Own 0%");

            // Suzerain / Vassal = 0%
            EnsurePeacefulBaseline(state, 1, 4);
            DiplomacyTradeSystem.SetRelation(state, 1, 4, DiplomaticStance.Suzerain);
            TestAssert.True(FiefGovernanceSystem.CanRecruitOrReinforceAtFief(state, player.id, foreignFief.fiefId, out float rSuz, out _), "Vassal host allowed");
            TestAssert.Approx(0f, rSuz, 0.0001f, "Vassal host 0%");
            DiplomacyTradeSystem.SetRelation(state, 1, 4, DiplomaticStance.Vassal);
            TestAssert.True(FiefGovernanceSystem.CanRecruitOrReinforceAtFief(state, player.id, foreignFief.fiefId, out float rVas, out _), "Suzerain host allowed");
            TestAssert.Approx(0f, rVas, 0.0001f, "Suzerain host 0%");

            // Ally = 5% without deal
            DiplomacyTradeSystem.SetRelation(state, 1, 4, DiplomaticStance.Ally);
            TestAssert.True(FiefGovernanceSystem.CanRecruitOrReinforceAtFief(state, player.id, foreignFief.fiefId, out float rAlly, out _), "Ally allowed without deal");
            TestAssert.Approx(0.05f, rAlly, 0.0001f, "Ally 5%");

            // Neutral & Friendly blocked without deal, 15% with deal
            DiplomacyTradeSystem.SetRelation(state, 1, 4, DiplomaticStance.Neutral);
            TestAssert.True(!FiefGovernanceSystem.CanRecruitOrReinforceAtFief(state, player.id, foreignFief.fiefId, out _, out _), "Neutral blocked without deal");
            DiplomacyTradeSystem.SetRelation(state, 1, 4, DiplomaticStance.Friendly);
            TestAssert.True(!FiefGovernanceSystem.CanRecruitOrReinforceAtFief(state, player.id, foreignFief.fiefId, out _, out _), "Friendly blocked without deal");

            TestAssert.True(DiplomacyTradeSystem.SignRecruitmentDeal(state, 1, 4, out _), "Sign deal Friendly");
            TestAssert.True(FiefGovernanceSystem.CanRecruitOrReinforceAtFief(state, player.id, foreignFief.fiefId, out float rFrDeal, out _), "Friendly allowed with deal");
            TestAssert.Approx(0.15f, rFrDeal, 0.0001f, "Friendly deal 15%");

            DiplomacyTradeSystem.SetRelation(state, 1, 4, DiplomaticStance.Neutral);
            TestAssert.True(FiefGovernanceSystem.CanRecruitOrReinforceAtFief(state, player.id, foreignFief.fiefId, out float rNeuDeal, out _), "Neutral allowed with deal");
            TestAssert.Approx(0.15f, rNeuDeal, 0.0001f, "Neutral deal 15%");

            // Rival, Suspicion, Embargo (unilateral), War all blocked
            DiplomacyTradeSystem.SetRelation(state, 1, 4, DiplomaticStance.Rival);
            TestAssert.True(!FiefGovernanceSystem.CanRecruitOrReinforceAtFief(state, player.id, foreignFief.fiefId, out _, out _), "Rival blocked");
            DiplomacyTradeSystem.SetRelation(state, 1, 4, DiplomaticStance.Suspicion);
            TestAssert.True(!FiefGovernanceSystem.CanRecruitOrReinforceAtFief(state, player.id, foreignFief.fiefId, out _, out _), "Suspicion blocked");

            DiplomacyTradeSystem.SetRelation(state, 1, 4, DiplomaticStance.Ally);
            state.GetKingdom(4).SetTariff(1, 1.0f, true); // Unilateral embargo by host
            TestAssert.True(!FiefGovernanceSystem.CanRecruitOrReinforceAtFief(state, player.id, foreignFief.fiefId, out _, out _), "Unilateral embargo blocked");
            state.GetKingdom(4).SetTariff(1, 0.1f, false);

            DiplomacyTradeSystem.SetRelation(state, 1, 4, DiplomaticStance.War);
            TestAssert.True(!FiefGovernanceSystem.CanRecruitOrReinforceAtFief(state, player.id, foreignFief.fiefId, out _, out _), "War blocked");
        }

        private static void TestRoyaltyTreasuryPayouts(CongiaWorldBlueprint world)
        {
            int startFief = CampaignWorldInitializer.SuggestStartingFief(world, 1);
            CampaignState state = CampaignWorldInitializer.CreateNewCampaign(world, 1, startFief, "Tester", "House Roy", "#C8A048", 202);
            LordState player = state.GetPlayerLord();
            player.gold = 5000f;
            KingdomState hostK = state.GetKingdom(4);
            EnsurePeacefulBaseline(state, 1, 4);
            DiplomacyTradeSystem.SetRelation(state, 1, 4, DiplomaticStance.Friendly);
            TestAssert.True(DiplomacyTradeSystem.SignRecruitmentDeal(state, 1, 4, out _), "Sign deal");
            FiefState hostFief = FindAndPrepareFiefInKingdom(state, 4);

            // Recruit payout
            float goldBefore = player.gold;
            float treasuryBefore = hostK.treasury;
            SquadLoadout cav = EquipmentDatabase.CreateDefaultLoadout(UnitType.Cavalry, "Hazel Knights");
            int totalRecruit = FiefGovernanceSystem.GetRecruitmentCost(state, world, player.id, hostFief.fiefId, cav, out int recRoyalty, out bool unlocked, out string lk);
            TestAssert.True(unlocked, "Cavalry unlocked: " + lk);
            TestAssert.True(recRoyalty > 0, "Positive recruit royalty");
            TestAssert.True(FiefGovernanceSystem.RecruitSquad(state, world, player.id, hostFief.fiefId, cav, out string rMsg), rMsg);
            TestAssert.Approx(goldBefore - totalRecruit, player.gold, 0.01f, "Player paid total recruit cost");
            TestAssert.Approx(treasuryBefore + recRoyalty, hostK.treasury, 0.01f, "Host treasury received recruit royalty");

            // Reinforce payout
            player.army.squads[0].hpRatio = 0.40f;
            goldBefore = player.gold;
            treasuryBefore = hostK.treasury;
            int totalReinf = FiefGovernanceSystem.GetReinforcementCost(state, player.id, hostFief.fiefId, out int reinfRoyalty, out _);
            TestAssert.True(reinfRoyalty > 0, "Positive reinforce royalty");
            TestAssert.True(FiefGovernanceSystem.ReinforceWarhost(state, player.id, hostFief.fiefId, out string rfMsg), rfMsg);
            TestAssert.Approx(goldBefore - totalReinf, player.gold, 0.01f, "Player paid total reinforce cost");
            TestAssert.Approx(treasuryBefore + reinfRoyalty, hostK.treasury, 0.01f, "Host treasury received reinforce royalty");
        }

        private static void TestAutoCancelOnWarAndEmbargo(CongiaWorldBlueprint world)
        {
            int startFief = CampaignWorldInitializer.SuggestStartingFief(world, 1);
            CampaignState state = CampaignWorldInitializer.CreateNewCampaign(world, 1, startFief, "Tester", "House Cancel", "#C8A048", 303);
            EnsurePeacefulBaseline(state, 1, 2);
            DiplomacyTradeSystem.SetRelation(state, 1, 2, DiplomaticStance.Friendly);
            TestAssert.True(DiplomacyTradeSystem.SignRecruitmentDeal(state, 1, 2, out _), "Sign 1-2");
            TestAssert.True(DiplomacyTradeSystem.HasActiveRecruitmentDeal(state, 1, 2), "Active 1-2");

            // Embargo auto-cancels
            TestAssert.True(DiplomacyTradeSystem.SetKingdomTariff(state, 1, 2, 1.0f, true, out _), "Impose embargo");
            TestAssert.True(!state.GetTradeDeal(1, 2).isRecruitmentPact, "Embargo cleared isRecruitmentPact");
            TestAssert.True(!DiplomacyTradeSystem.HasActiveRecruitmentDeal(state, 1, 2), "Deal inactive after embargo");

            // War auto-cancels
            EnsurePeacefulBaseline(state, 1, 3);
            DiplomacyTradeSystem.SetRelation(state, 1, 3, DiplomaticStance.Friendly);
            TestAssert.True(DiplomacyTradeSystem.SignRecruitmentDeal(state, 1, 3, out _), "Sign 1-3");
            TestAssert.True(DiplomacyTradeSystem.DeclareWar(state, world, 1, 3, "Test War", out _, out _), "Declare war");
            TestAssert.True(!state.GetTradeDeal(1, 3).isRecruitmentPact, "DeclareWar cleared isRecruitmentPact");
        }

        private static void TestStartingWarhostsAndGarrisons(CongiaWorldBlueprint world)
        {
            int startFief = CampaignWorldInitializer.SuggestStartingFief(world, 4);
            CampaignState state = CampaignWorldInitializer.CreateNewCampaign(world, 4, startFief, "Tester", "House Init", "#C8A048", 404);

            for (int kid = 1; kid <= 6; kid++)
            {
                var kLords = state.GetLordsInKingdom(kid);
                TestAssert.True(kLords.Count > 0, $"K{kid} has lords");
                var ruler = state.GetLord(state.GetKingdom(kid).rulerLordId);
                TestAssert.NotNull(ruler, $"K{kid} ruler");
                bool foundStamped = false;
                for (int i = 0; i < ruler.army.squads.Count; i++)
                {
                    var sq = ruler.army.squads[i];
                    TestAssert.Equal(kid, sq.originKingdomId, $"K{kid} ruler squad originKingdomId");
                    var expected = NationSpecialtyDatabase.GetSpecialtyForUnit(kid, sq.loadout.unitType);
                    if (expected.HasAny) foundStamped = true;
                }
                TestAssert.True(foundStamped, $"K{kid} ruler warhost has specialty-stamped squads");
            }

            // Garrison preset inside SiegeAssault battle context receives defending kingdom specialty
            FiefState otterCap = state.GetFief(state.GetKingdom(2).capitalFiefId);
            var enc = new PendingEncounter
            {
                encounterId = 9999,
                kind = EncounterKind.SiegeAssault,
                fiefId = otterCap.fiefId,
                attackerLordId = state.playerLordId,
                defenderLordId = -1,
                isPlayerAttacker = true
            };
            CampaignBattleContext ctx = CampaignBattleBridge.BuildBattleContext(state, world, enc);
            TestAssert.True(ctx.enemySquadOriginBonuses.Count > 0, "Garrison has origin bonuses list");
            bool foundGarrisonSpec = false;
            for (int i = 0; i < ctx.enemySquadOriginBonuses.Count; i++)
            {
                if (ctx.enemySquadOriginBonuses[i].originKingdomId == 2 && ctx.enemySquadOriginBonuses[i].fireRateBonusPct > 0.1f)
                    foundGarrisonSpec = true;
            }
            TestAssert.True(foundGarrisonSpec, "Ottermarch garrison archers stamped with fireRate specialty");
        }

        private static void TestCouncilMotionRecruitmentPact(CongiaWorldBlueprint world)
        {
            int startFief = CampaignWorldInitializer.SuggestStartingFief(world, 1);
            var sim = new CampaignSimulation(world);
            sim.StartNewCampaign(1, startFief, "Tester", "House Motion", "#C8A048", 505);
            CampaignState state = sim.State;
            LordState player = state.GetPlayerLord();
            player.influence = 200f;
            EnsurePeacefulBaseline(state, 1, 2);
            DiplomacyTradeSystem.SetRelation(state, 1, 2, DiplomaticStance.Friendly);

            var motion = new PoliticalMotion
            {
                kingdomId = 1,
                proposerLordId = player.id,
                motionType = MotionType.RecruitmentPact,
                targetKingdomId = 2,
                daysRemaining = 2
            };
            TestAssert.True(PoliticsSystem.ProposeMotion(state, world, motion, out string pMsg), pMsg);
            // Guarantee passing vote weight from player
            TestAssert.True(PoliticsSystem.CastVote(state, motion.motionId, player.id, 1, 120f, out string vMsg), vMsg);

            for (int d = 0; d < 4; d++)
                sim.AdvanceOneDay(advanceArmyMovement: false);

            TestAssert.True(DiplomacyTradeSystem.HasActiveRecruitmentDeal(state, 1, 2),
                "Passed MotionType.RecruitmentPact activated recruitment deal");
        }

        private static void TestAiBiweeklyRecruitmentDeals(CongiaWorldBlueprint world)
        {
            int startFief = CampaignWorldInitializer.SuggestStartingFief(world, 1);
            CampaignState state = CampaignWorldInitializer.CreateNewCampaign(world, 1, startFief, "Tester", "House AI", "#C8A048", 606);

            // Set all AI pairs (2..6) Friendly with no wars or embargoes
            for (int a = 2; a <= 6; a++)
            {
                for (int b = a + 1; b <= 6; b++)
                {
                    EnsurePeacefulBaseline(state, a, b);
                    DiplomacyTradeSystem.SetRelation(state, a, b, DiplomaticStance.Friendly);
                }
            }

            var rng = new System.Random(12345);
            bool signedAny = false;
            for (int cycle = 1; cycle <= 10; cycle++)
            {
                state.totalDays = cycle * 14;
                DiplomacyTradeSystem.DailyTick(state, world, rng, null);
                for (int a = 2; a <= 6; a++)
                {
                    for (int b = a + 1; b <= 6; b++)
                    {
                        if (DiplomacyTradeSystem.HasActiveRecruitmentDeal(state, a, b))
                            signedAny = true;
                    }
                }
                if (signedAny) break;
            }
            TestAssert.True(signedAny, "AI biweekly tick signed at least one Recruitment Deal with Friendly realms");
        }

        private static void TestSaveLoadAndLegacyDefaults(CongiaWorldBlueprint world)
        {
            int startFief = CampaignWorldInitializer.SuggestStartingFief(world, 4);
            CampaignState orig = CampaignWorldInitializer.CreateNewCampaign(world, 4, startFief, "Tester", "House Save", "#C8A048", 707);
            EnsurePeacefulBaseline(orig, 4, 2);
            DiplomacyTradeSystem.SetRelation(orig, 4, 2, DiplomaticStance.Friendly);
            TestAssert.True(DiplomacyTradeSystem.SignRecruitmentDeal(orig, 4, 2, out _), "Sign deal before save");

            var sq = orig.GetPlayerLord().army.squads[0];
            sq.originKingdomId = 2;
            sq.maxHpBonusPct = 0.12f;
            sq.orgBonusPct = 0.15f;
            sq.chargeBonusPct = 0.20f;
            sq.fireRateBonusPct = 0.14f;

            string saveDir = Path.Combine(Application.persistentDataPath, "SpecialtySaveTest");
            var store = new CampaignSaveStore(saveDir);
            TestAssert.True(store.SaveSlot("spec_rt", orig), "SaveSlot");
            CampaignState loaded = store.LoadSlot("spec_rt");
            TestAssert.NotNull(loaded, "LoadSlot");

            var loadedSq = loaded.GetPlayerLord().army.squads[0];
            TestAssert.Equal(2, loadedSq.originKingdomId, "originKingdomId round-trip");
            TestAssert.Approx(0.12f, loadedSq.maxHpBonusPct, 0.001f, "maxHpBonusPct round-trip");
            TestAssert.Approx(0.15f, loadedSq.orgBonusPct, 0.001f, "orgBonusPct round-trip");
            TestAssert.Approx(0.20f, loadedSq.chargeBonusPct, 0.001f, "chargeBonusPct round-trip");
            TestAssert.Approx(0.14f, loadedSq.fireRateBonusPct, 0.001f, "fireRateBonusPct round-trip");

            KingdomTradeDeal loadedDeal = loaded.GetTradeDeal(4, 2);
            TestAssert.NotNull(loadedDeal, "loadedDeal");
            TestAssert.True(loadedDeal.isRecruitmentPact, "isRecruitmentPact round-trip");
            TestAssert.Approx(0.15f, loadedDeal.recruitmentRoyaltyRate, 0.001f, "recruitmentRoyaltyRate round-trip");

            // Legacy JSON missing all new fields loads with clean defaults
            var legacyDeal = JsonUtility.FromJson<KingdomTradeDeal>("{\"kingdomA\":1,\"kingdomB\":2,\"isTradePact\":true}");
            TestAssert.True(!legacyDeal.isRecruitmentPact, "Legacy deal isRecruitmentPact defaults false");
            TestAssert.Approx(0f, legacyDeal.recruitmentRoyaltyRate, 0.0001f, "Legacy deal royalty defaults 0");

            var legacySq = JsonUtility.FromJson<CampaignSquadEntry>("{\"hpRatio\":0.8}");
            TestAssert.Equal(-1, legacySq.originKingdomId, "Legacy squad originKingdomId defaults -1");
            TestAssert.Approx(0f, legacySq.maxHpBonusPct, 0.0001f, "Legacy maxHpBonusPct defaults 0");
            TestAssert.Approx(0f, legacySq.orgBonusPct, 0.0001f, "Legacy orgBonusPct defaults 0");
            TestAssert.Approx(0f, legacySq.chargeBonusPct, 0.0001f, "Legacy chargeBonusPct defaults 0");
            TestAssert.Approx(0f, legacySq.fireRateBonusPct, 0.0001f, "Legacy fireRateBonusPct defaults 0");
        }
    }
}
