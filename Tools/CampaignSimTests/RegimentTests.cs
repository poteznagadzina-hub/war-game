using System;
using System.Collections.Generic;
using System.Linq;
using WarGame;
using WarGame.Campaign;

namespace CampaignSimTests
{
    internal static class RegimentTests
    {
        public static void Register(Action<string, Action> run, Func<CongiaWorldBlueprint> getWorld)
        {
            run("Regiment_CreationAndNaming_UsesNationSpecialtyAndFief", () => TestCreationAndNaming(getWorld()));
            run("Regiment_XpAndFiveRankProgression_AppliesScalingModifiers", () => TestXpAndFiveRankProgression(getWorld()));
            run("Regiment_ReinforcementDilution_ProportionalAndPreviewMatches", () => TestReinforcementDilution(getWorld()));
            run("Regiment_CadreSurvivalVsPermanentDestruction_TenPercentRule", () => TestCadreSurvivalVsDestruction(getWorld()));
            run("Regiment_TacticalSplitAggregation_SumsKillsAndDamageAcrossHalves", () => TestTacticalSplitAggregation(getWorld()));
            run("Regiment_CampaignMerge_WeightedXpHonorsAndThreeTraitCap", () => TestCampaignMerge(getWorld()));
            run("Regiment_BattleHonorsAndTraits_TriggersAndCombatEffects", () => TestBattleHonorsAndTraits(getWorld()));
            run("Regiment_AiVeterancyAndEnemyGuardWipeoutRenown", () => TestAiVeterancyAndGuardWipeout(getWorld()));
            run("Regiment_FlatUpkeep_VeterancyAddsNoExtraCost", () => TestFlatUpkeep(getWorld()));
            run("Regiment_SaveLoadRoundTrip_PreservesRecordsHonorsBindingsAndFallen", () => TestSaveLoadRoundTrip(getWorld()));
        }

        private static CampaignState CreateState(CongiaWorldBlueprint world, int kingdomId = 4)
        {
            CongiaKingdomDef kDef = world.GetKingdom(kingdomId);
            int startFiefId = kDef != null ? kDef.capitalFiefId : world.fiefs[0].id;
            CampaignState state = CampaignWorldInitializer.CreateNewCampaign(
                world, kingdomId, startFiefId, "Aldric", "RegimentTest", "#C8A048", 2026);
            LordState player = state.GetPlayerLord();
            player.gold = 10000f;
            if (player.army == null) player.army = new CampaignArmyState();
            if (player.army.squads == null) player.army.squads = new List<CampaignSquadEntry>();
            return state;
        }

        private static FiefState PrepareOwnedFief(CampaignState state, LordState lord)
        {
            List<FiefState> owned = state.GetFiefsOwnedByLord(lord.id);
            FiefState fief = owned.Count > 0 ? owned[0] : state.GetFiefsOwnedByKingdom(lord.kingdomId)[0];
            fief.ownerLordId = lord.id;
            fief.ownerKingdomId = lord.kingdomId;
            fief.occupierKingdomId = -1;
            fief.occupierLordId = -1;
            if (fief.siege != null) fief.siege.active = false;
            SetBuilding(fief, BuildingType.Barracks, 2);
            SetBuilding(fief, BuildingType.ArcheryGrounds, 2);
            SetBuilding(fief, BuildingType.Stables, 2);
            lord.army.currentFiefId = fief.fiefId;
            lord.army.isMoving = false;
            lord.army.isInSiege = false;
            return fief;
        }

        private static void SetBuilding(FiefState fief, BuildingType type, int level)
        {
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

        private static CampaignSquadEntry RecruitOne(CampaignState state, CongiaWorldBlueprint world, LordState lord, FiefState fief, UnitType ut, WeaponType wep, ArmorType arm = ArmorType.Medium, SecondaryType sec = SecondaryType.None)
        {
            var loadout = new SquadLoadout { squadName = "Test Squad", unitType = ut, weapon = wep, armor = arm, secondary = sec };
            EquipmentDatabase.SanitizeLoadout(loadout);
            bool ok = FiefGovernanceSystem.RecruitSquad(state, world, lord.id, fief.fiefId, loadout, out string reason);
            TestAssert.True(ok, "RecruitSquad should succeed: " + reason);
            return lord.army.squads[lord.army.squads.Count - 1];
        }

        private static void TestCreationAndNaming(CongiaWorldBlueprint world)
        {
            // Hazelshore (#4) cavalry Lancers
            CampaignState state = CreateState(world, kingdomId: 4);
            LordState player = state.GetPlayerLord();
            FiefState hazelFief = PrepareOwnedFief(state, player);

            CampaignSquadEntry cav1 = RecruitOne(state, world, player, hazelFief, UnitType.Cavalry, WeaponType.Lance, ArmorType.Medium, SecondaryType.Warhorse);
            CampaignSquadEntry cav2 = RecruitOne(state, world, player, hazelFief, UnitType.Cavalry, WeaponType.Lance, ArmorType.Medium, SecondaryType.Warhorse);
            RegimentRecord r1 = RegimentEngine.GetRegiment(cav1);
            RegimentRecord r2 = RegimentEngine.GetRegiment(cav2);

            TestAssert.NotNull(r1, "cav1 regiment record");
            TestAssert.NotNull(r2, "cav2 regiment record");
            TestAssert.True(r1.regimentId > 0 && r2.regimentId > r1.regimentId, "monotonic RegimentIds");
            TestAssert.True(r1.DisplayName.Contains("Hazelshore") && r1.DisplayName.Contains("Lancers"),
                $"Expected Hazelshore Lancers name, got '{r1.DisplayName}'");
            TestAssert.True(r2.DisplayName.StartsWith("2nd") || r2.DisplayName.Contains("Hazelshore"),
                $"Expected ordinal increment, got '{r2.DisplayName}'");
            TestAssert.Equal(hazelFief.fiefId, r1.originFiefId, "originFiefId stamped");
            TestAssert.Equal(state.year, r1.foundingYear, "foundingYear stamped");

            // Rename API
            TestAssert.True(RegimentEngine.RenameRegiment(state, r1.regimentId, "Iron Lance Guards", out _), "RenameRegiment ok");
            TestAssert.Equal("Iron Lance Guards", r1.DisplayName, "custom name active");

            // Ledsia (#6) infantry Iron Vanguard
            string ledsiaName = RegimentEngine.GenerateRegimentName(1, 6, "Ledsia Keep",
                EquipmentDatabase.CreateDefaultLoadout(UnitType.Infantry, "Inf"));
            TestAssert.Equal("1st Ledsia Iron Vanguard", ledsiaName, "Ledsia Iron Vanguard naming");

            // Fallback non-specialty kingdom
            string fallbackName = RegimentEngine.GenerateRegimentName(3, 99, "Ashbridge",
                new SquadLoadout { unitType = UnitType.Infantry, weapon = WeaponType.Polearm });
            TestAssert.Equal("3rd Ashbridge Pikemen", fallbackName, "fallback fief-based naming");

            // AI lord gets regiment too
            LordState aiLord = state.lords.First(l => !l.isPlayer && l.army != null && l.army.squads.Count > 0);
            RegimentRecord aiReg = RegimentEngine.EnsureRegiment(state, world, aiLord, aiLord.army.squads[0]);
            TestAssert.NotNull(aiReg, "AI lord squad gets persistent regiment");
            TestAssert.True(aiReg.regimentId > 0, "AI RegimentId positive");
        }

        private static void TestXpAndFiveRankProgression(CongiaWorldBlueprint world)
        {
            TestAssert.Equal(VeterancyRank.Recruit, RegimentEngine.ComputeRank(0f), "0 XP = Recruit");
            TestAssert.Equal(VeterancyRank.Regular, RegimentEngine.ComputeRank(100f), "100 XP = Regular");
            TestAssert.Equal(VeterancyRank.Seasoned, RegimentEngine.ComputeRank(260f), "260 XP = Seasoned");
            TestAssert.Equal(VeterancyRank.Veteran, RegimentEngine.ComputeRank(500f), "500 XP = Veteran");
            TestAssert.Equal(VeterancyRank.Guard, RegimentEngine.ComputeRank(850f), "850 XP = Guard");

            RegimentModifiers mRec = RegimentEngine.ComputeModifiers(VeterancyRank.Recruit, null);
            RegimentModifiers mReg = RegimentEngine.ComputeModifiers(VeterancyRank.Regular, null);
            RegimentModifiers mSea = RegimentEngine.ComputeModifiers(VeterancyRank.Seasoned, null);
            RegimentModifiers mVet = RegimentEngine.ComputeModifiers(VeterancyRank.Veteran, null);
            RegimentModifiers mGrd = RegimentEngine.ComputeModifiers(VeterancyRank.Guard, null);

            TestAssert.True(mRec.attackBonusPct == 0f, "Recruit 0% atk bonus");
            TestAssert.True(mReg.attackBonusPct > mRec.attackBonusPct &&
                            mSea.attackBonusPct > mReg.attackBonusPct &&
                            mVet.attackBonusPct > mSea.attackBonusPct &&
                            mGrd.attackBonusPct > mVet.attackBonusPct, "Attack scales strictly across all 5 ranks");
            TestAssert.True(mGrd.maxOrgBonusPct > mVet.maxOrgBonusPct &&
                            mGrd.orgRecoveryBonusPct > mVet.orgRecoveryBonusPct &&
                            mGrd.defenseBonusPct > mVet.defenseBonusPct, "Org, recovery, defense scale to Guard");

            // Confirm veteran Guard context yields higher power than Recruit context
            CampaignState s = CreateState(world, 6);
            LordState player = s.GetPlayerLord();
            FiefState fief = PrepareOwnedFief(s, player);
            player.army.squads.Clear();
            CampaignSquadEntry sq = RecruitOne(s, world, player, fief, UnitType.Infantry, WeaponType.ArmingSword, ArmorType.Medium, SecondaryType.HeaterShield);
            LordState enemy = s.lords.First(l => !l.isPlayer && l.kingdomId != player.kingdomId);
            var enc = new PendingEncounter { encounterId = s.AllocateId(), kind = EncounterKind.FieldBattle, fiefId = fief.fiefId, attackerLordId = player.id, defenderLordId = enemy.id, isPlayerAttacker = true };

            CampaignBattleContext ctxRec = CampaignBattleBridge.BuildBattleContext(s, world, enc);
            TestAssert.Equal(VeterancyRank.Recruit, ctxRec.playerSquadRegiments[0].rank, "Recruit snapshot passed");

            RegimentEngine.SetXpDirect(RegimentEngine.GetRegiment(sq), 900f);
            CampaignBattleContext ctxGuard = CampaignBattleBridge.BuildBattleContext(s, world, enc);
            TestAssert.Equal(VeterancyRank.Guard, ctxGuard.playerSquadRegiments[0].rank, "Guard snapshot passed");
            TestAssert.True(ctxGuard.playerSquadRegiments[0].modifiers.attackBonusPct > 0.20f, "Guard modifiers propagated");
        }

        private static void TestReinforcementDilution(CongiaWorldBlueprint world)
        {
            CampaignState state = CreateState(world, 1);
            LordState player = state.GetPlayerLord();
            FiefState fief = PrepareOwnedFief(state, player);
            player.army.squads.Clear();

            CampaignSquadEntry sq = RecruitOne(state, world, player, fief, UnitType.Infantry, WeaponType.ArmingSword);
            RegimentRecord rec = RegimentEngine.GetRegiment(sq);
            RegimentEngine.SetXpDirect(rec, 600f); // Veteran
            sq.hpRatio = 0.50f;

            // Preview check: (0.50 * 600) / 1.00 = 300 XP (Seasoned), demotes from Veteran
            RegimentReinforcePreview preview = RegimentEngine.GetReinforcePreview(sq, 1.0f);
            TestAssert.Approx(300f, preview.projectedXp, 0.5f, "preview diluted XP");
            TestAssert.Equal(VeterancyRank.Veteran, preview.currentRank, "preview current rank");
            TestAssert.Equal(VeterancyRank.Seasoned, preview.projectedRank, "preview projected rank");
            TestAssert.True(preview.willDemote, "preview flags demotion");

            // Actual ReinforceWarhost applies identical dilution while preserving peakRank
            TestAssert.True(FiefGovernanceSystem.ReinforceWarhost(state, player.id, fief.fiefId, out string reason), "ReinforceWarhost ok: " + reason);
            TestAssert.Approx(1.0f, sq.hpRatio, 0.001f, "reinforced to full HP");
            TestAssert.Approx(300f, rec.xp, 0.5f, "actual XP diluted to 300");
            TestAssert.Equal(VeterancyRank.Seasoned, rec.rank, "rank updated to Seasoned");
            TestAssert.Equal(VeterancyRank.Veteran, rec.peakRank, "peakRank retained as Veteran");

            // TransferGarrison withdrawal also dilutes proportionally
            sq.hpRatio = 0.60f;
            RegimentEngine.SetXpDirect(rec, 500f);
            fief.garrisonStrength = 100;
            TestAssert.True(FiefGovernanceSystem.TransferGarrison(state, player.id, fief.fiefId, -40, out _), "TransferGarrison withdraw ok");
            // 40 * 0.005 = +0.20 HP -> 0.80 HP; expected XP = (0.60 * 500) / 0.80 = 375 XP
            TestAssert.Approx(0.80f, sq.hpRatio, 0.005f, "garrison withdraw healed 20%");
            TestAssert.Approx(375f, rec.xp, 1.0f, "garrison withdraw diluted XP proportionally");
        }

        private static void TestCadreSurvivalVsDestruction(CongiaWorldBlueprint world)
        {
            CampaignState state = CreateState(world, 6);
            LordState player = state.GetPlayerLord();
            FiefState fief = PrepareOwnedFief(state, player);
            player.army.squads.Clear();

            CampaignSquadEntry survivor = RecruitOne(state, world, player, fief, UnitType.Infantry, WeaponType.ArmingSword);
            CampaignSquadEntry doomed = RecruitOne(state, world, player, fief, UnitType.Archers, WeaponType.Longbow);
            RegimentRecord survRec = RegimentEngine.GetRegiment(survivor);
            RegimentRecord doomRec = RegimentEngine.GetRegiment(doomed);
            RegimentEngine.SetXpDirect(doomRec, 520f); // Veteran
            doomRec.battlesFought = 4;

            LordState enemy = sFindEnemy(state, player.kingdomId);
            var enc = new PendingEncounter { encounterId = state.AllocateId(), kind = EncounterKind.FieldBattle, fiefId = fief.fiefId, attackerLordId = player.id, defenderLordId = enemy.id, isPlayerAttacker = true };
            CampaignBattleContext ctx = CampaignBattleBridge.BuildBattleContext(state, world, enc);

            var result = CampaignBattleBridge.BuildLiveBattleResult(
                ctx, playerWon: false, retreated: false, battleDurationSec: 120f, skillPointsAwarded: 1,
                survivingPlayerSquadHpRatios: new List<float> { 0.10f, 0.09f },
                survivingPlayerCommanderHpRatio: 0.50f,
                survivingEnemySquadHpRatios: Enumerable.Repeat(0.70f, ctx.enemyPreset.squads.Count).ToList(),
                survivingEnemyCommanderHpRatio: 0.80f);

            CampaignBattleBridge.ApplyBattleOutcome(state, world, ctx, result);

            // 10% cadre survived; 9% permanently destroyed & archived in Fallen Memorial
            TestAssert.Equal(1, player.army.squads.Count, "exactly 1 surviving cadre squad");
            TestAssert.Equal(survRec.regimentId, RegimentEngine.GetRegiment(player.army.squads[0]).regimentId, "10% cadre kept identity");
            TestAssert.Approx(0.10f, player.army.squads[0].hpRatio, 0.001f, "10% hp retained");

            List<FallenRegimentRecord> fallen = RegimentEngine.GetFallenRegiments(state, player.id);
            TestAssert.Equal(1, fallen.Count, "1 regiment in Fallen Memorial");
            TestAssert.Equal(doomRec.regimentId, fallen[0].regimentId, "destroyed regimentId matches");
            TestAssert.Equal(VeterancyRank.Veteran, fallen[0].peakRank, "peak rank recorded on Fallen entry");
            TestAssert.Equal(4, fallen[0].battlesFought, "battlesFought recorded on Fallen entry");
            TestAssert.Equal(state.year, fallen[0].fellYear, "fellYear recorded");
        }

        private static void TestTacticalSplitAggregation(CongiaWorldBlueprint world)
        {
            CampaignState state = CreateState(world, 4);
            LordState player = state.GetPlayerLord();
            FiefState fief = PrepareOwnedFief(state, player);
            player.army.squads.Clear();

            CampaignSquadEntry sq = RecruitOne(state, world, player, fief, UnitType.Cavalry, WeaponType.Lance, ArmorType.Medium, SecondaryType.Warhorse);
            RegimentRecord rec = RegimentEngine.GetRegiment(sq);
            LordState enemy = sFindEnemy(state, player.kingdomId);

            var enc = new PendingEncounter { encounterId = state.AllocateId(), kind = EncounterKind.FieldBattle, fiefId = fief.fiefId, attackerLordId = player.id, defenderLordId = enemy.id, isPlayerAttacker = true };
            CampaignBattleContext ctx = CampaignBattleBridge.BuildBattleContext(state, world, enc);

            // Simulate two tactical split halves reporting under the SAME RegimentId (one killed, one surviving)
            var perfs = new List<SquadBattlePerformance>
            {
                new SquadBattlePerformance { regimentId = rec.regimentId, kills = 1, damageDealt = 80f },
                new SquadBattlePerformance { regimentId = rec.regimentId, kills = 2, damageDealt = 100f }
            };

            var res = CampaignBattleBridge.BuildLiveBattleResult(
                ctx, playerWon: true, retreated: false, battleDurationSec: 90f, skillPointsAwarded: 2,
                survivingPlayerSquadHpRatios: new List<float> { 0.45f },
                survivingPlayerCommanderHpRatio: 0.90f,
                survivingEnemySquadHpRatios: Enumerable.Repeat(0.0f, ctx.enemyPreset.squads.Count).ToList(),
                survivingEnemyCommanderHpRatio: 0.30f,
                companionOutcomes: null,
                playerSquadPerformances: perfs,
                enemySquadPerformances: null);

            CampaignBattleBridge.ApplyBattleOutcome(state, world, ctx, res);

            TestAssert.Equal(3, rec.totalKills, "kills aggregated across both split halves (1+2)");
            TestAssert.Approx(180f, rec.totalDamageDealt, 0.1f, "damage aggregated across both halves (80+100)");
            TestAssert.True(rec.xp >= 150f, $"expected substantial live split XP, got {rec.xp}");
            TestAssert.Equal(1, rec.battlesFought, "parent counts 1 battle fought");
        }

        private static void TestCampaignMerge(CongiaWorldBlueprint world)
        {
            CampaignState state = CreateState(world, 6);
            LordState player = state.GetPlayerLord();
            FiefState fief = PrepareOwnedFief(state, player);
            player.army.squads.Clear();

            CampaignSquadEntry infA = RecruitOne(state, world, player, fief, UnitType.Infantry, WeaponType.ArmingSword);
            CampaignSquadEntry infB = RecruitOne(state, world, player, fief, UnitType.Infantry, WeaponType.Polearm);
            CampaignSquadEntry cav = RecruitOne(state, world, player, fief, UnitType.Cavalry, WeaponType.Lance, ArmorType.Medium, SecondaryType.Warhorse);

            infA.hpRatio = 0.40f;
            infB.hpRatio = 0.40f;
            cav.hpRatio = 0.50f;

            // Different archetypes rejected
            TestAssert.True(!RegimentEngine.CanMergeRegiments(infA, cav, out _), "Cannot merge Infantry with Cavalry");

            RegimentRecord rA = RegimentEngine.GetRegiment(infA);
            RegimentRecord rB = RegimentEngine.GetRegiment(infB);
            RegimentEngine.SetXpDirect(rA, 600f);
            RegimentEngine.SetXpDirect(rB, 200f);
            rA.battlesFought = 3;
            rB.battlesFought = 2;
            rA.traits = new List<RegimentTrait> { RegimentTrait.SiegeBreakers, RegimentTrait.RiverRats };
            rB.traits = new List<RegimentTrait> { RegimentTrait.RiverRats, RegimentTrait.Steadfast, RegimentTrait.ShockTroopers };
            rA.honors.Add(new BattleHonorEntry { battleTitle = "Siege of Ashbridge", fiefName = "Ashbridge", year = 579, kind = EncounterKind.SiegeAssault });
            rB.honors.Add(new BattleHonorEntry { battleTitle = "Siege of Ashbridge", fiefName = "Ashbridge", year = 579, kind = EncounterKind.SiegeAssault });
            rB.honors.Add(new BattleHonorEntry { battleTitle = "Crossing of Fordvale", fiefName = "Fordvale", year = 580, kind = EncounterKind.FieldBattle });

            bool merged = RegimentEngine.MergeRegiments(state, world, player, 0, 1, out string msg);
            TestAssert.True(merged, "MergeRegiments should succeed: " + msg);
            TestAssert.Equal(2, player.army.squads.Count, "squad count reduced from 3 to 2");
            TestAssert.Approx(0.80f, infA.hpRatio, 0.001f, "HP combined to 80%");
            TestAssert.Approx(400f, rA.xp, 0.5f, "weighted-average XP (equal headcount -> 400)");
            TestAssert.Equal(5, rA.battlesFought, "battlesFought summed");
            TestAssert.Equal(2, rA.honors.Count, "honors deduplicated union");
            TestAssert.Equal(RegimentEngine.MaxTraitsPerRegiment, rA.traits.Count, "traits capped at 3");
            TestAssert.True(rB.isMerged, "absorbed record marked isMerged");
            TestAssert.Equal(0, RegimentEngine.GetFallenRegiments(state, player.id).Count, "merged regiment NOT placed in Fallen Memorial");
        }

        private static void TestBattleHonorsAndTraits(CongiaWorldBlueprint world)
        {
            CampaignState state = CreateState(world, 1);
            LordState player = state.GetPlayerLord();
            FiefState fief = PrepareOwnedFief(state, player);
            player.army.squads.Clear();

            CampaignSquadEntry sq = RecruitOne(state, world, player, fief, UnitType.Infantry, WeaponType.ArmingSword);
            RegimentRecord rec = RegimentEngine.GetRegiment(sq);
            var list = new List<CampaignSquadEntry> { sq };
            var hp = new List<float> { 1.0f };

            // 1. Siege -> SiegeBreakers
            RegimentEngine.ProcessBattleSideOutcomes(state, world, player, list, hp, hp, null,
                true, true, EncounterKind.SiegeAssault, "Assault on Ashbridge", "Ashbridge",
                new MapGenerationConfig(), true, false, new RegimentBattleSummary());
            TestAssert.True(rec.HasTrait(RegimentTrait.SiegeBreakers), "Siege unlocks SiegeBreakers");
            TestAssert.True(rec.honors.Any(h => h.battleTitle.Contains("Siege of Ashbridge")), "Siege honor stamped");

            // 2. River -> RiverRats
            RegimentEngine.ProcessBattleSideOutcomes(state, world, player, list, hp, hp, null,
                true, true, EncounterKind.FieldBattle, "Battle of Fordvale", "Fordvale",
                new MapGenerationConfig { riverMode = RiverMode.Single }, true, false, new RegimentBattleSummary());
            TestAssert.True(rec.HasTrait(RegimentTrait.RiverRats), "River battle unlocks RiverRats");

            // 3. Highland -> HighlandStalwarts (reaches 3-trait cap)
            RegimentEngine.ProcessBattleSideOutcomes(state, world, player, list, hp, hp, null,
                true, true, EncounterKind.FieldBattle, "Heights of Cragmoor", "Cragmoor",
                new MapGenerationConfig { riverMode = RiverMode.None, hillIntensity = 0.70f }, true, false, new RegimentBattleSummary());
            TestAssert.True(rec.HasTrait(RegimentTrait.HighlandStalwarts), "Highland battle unlocks HighlandStalwarts");
            TestAssert.Equal(3, rec.traits.Count, "3 traits unlocked");

            // 4. Heavy loss cannot exceed 3-trait cap
            RegimentEngine.ProcessBattleSideOutcomes(state, world, player, list, hp, new List<float> { 0.30f }, null,
                false, true, EncounterKind.FieldBattle, "Stand at Dusk", "Dusk",
                new MapGenerationConfig { riverMode = RiverMode.None }, true, false, new RegimentBattleSummary());
            TestAssert.Equal(3, rec.traits.Count, "Trait count strictly capped at 3");
        }

        private static void TestAiVeterancyAndGuardWipeout(CongiaWorldBlueprint world)
        {
            CampaignState state = CreateState(world, 1);
            LordState player = state.GetPlayerLord();
            LordState enemy = sFindEnemy(state, player.kingdomId);
            FiefState fief = PrepareOwnedFief(state, player);
            enemy.army.squads.Clear();
            CampaignSquadEntry eVet = RecruitOne(state, world, enemy, PrepareOwnedFief(state, enemy), UnitType.Infantry, WeaponType.ArmingSword);
            CampaignSquadEntry eGuard = RecruitOne(state, world, enemy, PrepareOwnedFief(state, enemy), UnitType.Cavalry, WeaponType.Lance, ArmorType.Medium, SecondaryType.Warhorse);
            RegimentEngine.SetXpDirect(RegimentEngine.GetRegiment(eVet), 520f); // Veteran (+5)
            RegimentEngine.SetXpDirect(RegimentEngine.GetRegiment(eGuard), 900f); // Guard (+12)

            // AI-side progression check
            RegimentRecord eVetRec = RegimentEngine.GetRegiment(eVet);
            RegimentEngine.ProcessBattleSideOutcomes(state, world, enemy,
                new List<CampaignSquadEntry> { eVet }, new List<float> { 1f }, new List<float> { 0.85f },
                null, true, false, EncounterKind.FieldBattle, "Border Skirmish", "Frontier",
                new MapGenerationConfig(), false, false, null);
            TestAssert.True(eVetRec.xp > 520f, "AI regiment earned XP");
            TestAssert.Equal(1, eVetRec.battlesFought, "AI regiment battlesFought incremented");

            // Now player wipes out both enemy Veteran & Guard regiments
            player.army.currentFiefId = fief.fiefId;
            float renownBefore = player.renown;
            var enc = new PendingEncounter { encounterId = state.AllocateId(), kind = EncounterKind.FieldBattle, fiefId = fief.fiefId, attackerLordId = player.id, defenderLordId = enemy.id, isPlayerAttacker = true };
            CampaignBattleContext ctx = CampaignBattleBridge.BuildBattleContext(state, world, enc);
            var res = CampaignBattleBridge.BuildLiveBattleResult(
                ctx, playerWon: true, retreated: false, battleDurationSec: 120f, skillPointsAwarded: 2,
                survivingPlayerSquadHpRatios: Enumerable.Repeat(0.85f, ctx.playerPreset.squads.Count).ToList(),
                survivingPlayerCommanderHpRatio: 0.90f,
                survivingEnemySquadHpRatios: new List<float> { 0.0f, 0.0f },
                survivingEnemyCommanderHpRatio: 0.25f);

            float baseRenown = res.renownGained;
            CampaignBattleBridge.ApplyBattleOutcome(state, world, ctx, res);

            TestAssert.True(res.regimentSummary.enemyGuardRenownBonus >= 17f - 0.1f,
                $"Expected >=17 bonus Renown (5 Vet + 12 Guard), got {res.regimentSummary.enemyGuardRenownBonus}");
            TestAssert.Equal(2, res.regimentSummary.destroyedEnemyEliteNames.Count, "Both destroyed elite enemy regiments listed");
            TestAssert.True(player.renown >= renownBefore + baseRenown + 16.9f, "Player received full wipeout Renown bonus");
        }

        private static void TestFlatUpkeep(CongiaWorldBlueprint world)
        {
            CampaignState state = CreateState(world, 6);
            LordState player = state.GetPlayerLord();
            FiefState fief = PrepareOwnedFief(state, player);
            player.army.squads.Clear();

            CampaignSquadEntry sq = RecruitOne(state, world, player, fief, UnitType.Infantry, WeaponType.ArmingSword, ArmorType.Heavy, SecondaryType.TowerShield);
            float recruitUpkeep = FiefGovernanceSystem.ComputeArmyMonthlyUpkeep(state, world, player);

            RegimentRecord rec = RegimentEngine.GetRegiment(sq);
            RegimentEngine.SetXpDirect(rec, 1200f); // Guard max rank
            rec.traits.Add(RegimentTrait.SiegeBreakers);
            rec.traits.Add(RegimentTrait.Steadfast);
            float guardUpkeep = FiefGovernanceSystem.ComputeArmyMonthlyUpkeep(state, world, player);

            TestAssert.Approx(recruitUpkeep, guardUpkeep, 0.0001f, "Flat upkeep: Guard costs exact same as Recruit");
        }

        private static void TestSaveLoadRoundTrip(CongiaWorldBlueprint world)
        {
            CampaignState state = CreateState(world, 4);
            LordState player = state.GetPlayerLord();
            FiefState fief = PrepareOwnedFief(state, player);
            player.army.squads.Clear();

            CampaignSquadEntry aliveSq = RecruitOne(state, world, player, fief, UnitType.Cavalry, WeaponType.Lance, ArmorType.Medium, SecondaryType.Warhorse);
            RegimentRecord aliveRec = RegimentEngine.GetRegiment(aliveSq);
            RegimentEngine.RenameRegiment(state, aliveRec.regimentId, "Sunlit Lancers", out _);
            RegimentEngine.SetXpDirect(aliveRec, 560f); // Veteran
            aliveRec.honors.Add(new BattleHonorEntry { battleTitle = "Siege of Ashbridge", fiefName = "Ashbridge", year = 579, kind = EncounterKind.SiegeAssault, traitUnlocked = RegimentTrait.SiegeBreakers });
            aliveRec.traits.Add(RegimentTrait.SiegeBreakers);

            RegimentArchive arch = RegimentEngine.GetOrCreateArchive(state);
            arch.fallenRegiments.Add(new FallenRegimentRecord
            {
                regimentId = 999,
                name = "1st Lost Vanguard",
                unitType = UnitType.Infantry,
                ownerLordId = player.id,
                ownerKingdomId = player.kingdomId,
                originFiefName = "Oldkeep",
                foundingYear = 576,
                peakRank = VeterancyRank.Guard,
                battlesFought = 9,
                totalKills = 14,
                fellAtBattle = "Battle of Redford",
                fellYear = 581
            });

            string json = CampaignSaveStore.SerializeToJson(state, prettyPrint: true);
            TestAssert.True(json.Contains("regimentArchive"), "JSON includes root regimentArchive property");

            CampaignState loaded = CampaignSaveStore.DeserializeFromJson(json);
            TestAssert.NotNull(loaded, "deserialized CampaignState");
            LordState loadedPlayer = loaded.GetPlayerLord();
            TestAssert.Equal(1, loadedPlayer.army.squads.Count, "loaded player squad count");
            RegimentRecord loadedRec = RegimentEngine.GetRegiment(loadedPlayer.army.squads[0]);
            TestAssert.NotNull(loadedRec, "active squad binding restored on load");
            TestAssert.Equal(aliveRec.regimentId, loadedRec.regimentId, "regimentId round-tripped");
            TestAssert.Equal("Sunlit Lancers", loadedRec.DisplayName, "custom name round-tripped");
            TestAssert.Equal(VeterancyRank.Veteran, loadedRec.rank, "rank round-tripped");
            TestAssert.Approx(560f, loadedRec.xp, 0.1f, "XP round-tripped");
            TestAssert.Equal(1, loadedRec.honors.Count, "honors round-tripped");
            TestAssert.True(loadedRec.HasTrait(RegimentTrait.SiegeBreakers), "traits round-tripped");

            List<FallenRegimentRecord> loadedFallen = RegimentEngine.GetFallenRegiments(loaded, loadedPlayer.id);
            TestAssert.Equal(1, loadedFallen.Count, "Fallen Memorial round-tripped");
            TestAssert.Equal("1st Lost Vanguard", loadedFallen[0].name, "fallen name round-tripped");
            TestAssert.Equal(VeterancyRank.Guard, loadedFallen[0].peakRank, "fallen peakRank round-tripped");
        }

        private static LordState sFindEnemy(CampaignState state, int myKingdomId)
        {
            return state.lords.First(l => !l.isPlayer && l.kingdomId != myKingdomId && l.army != null);
        }
    }
}
