using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using WarGame;
using WarGame.Campaign;

namespace CampaignSimTests
{
    internal static class LogisticsTests
    {
        public static void Register(Action<string, Action> run, Func<CongiaWorldBlueprint> getWorld)
        {
            run("Logistics_ConsumptionScalesWithSoldierCount_AndStarvation", () => TestConsumptionAndStarvation(getWorld()));
            run("Logistics_ZeroConsumptionWhileStationedInCity", () => TestZeroConsumptionWhenStationed(getWorld()));
            run("Logistics_BuyingSupplies_OwnAlliedTradePactBlockedAndWar", () => TestBuyingSupplyRules(getWorld()));
            run("Logistics_PlunderingEnemyTerritory_CooldownLootLoyalty", () => TestPlunderingEnemyTerritory(getWorld()));
            run("Logistics_SaveLoadRoundTrip", () => TestSaveLoadRoundTrip(getWorld()));
            run("Logistics_PlayerUncappedRecruitment_AiStillRankCapped", () => TestPlayerUncappedRecruitmentAndLogistics(getWorld()));
        }

        private static CampaignState CreateFreshCampaign(CongiaWorldBlueprint world, int seed = 4242)
        {
            int kId = world.kingdoms[0].id;
            int startFiefId = CampaignWorldInitializer.SuggestStartingFief(world, kId);
            return CampaignWorldInitializer.CreateNewCampaign(world, kId, startFiefId, "Test Marshal", "House Test", "#C89D3C", seed);
        }

        private static void MoveArmyToFief(CampaignState state, CongiaWorldBlueprint world, LordState lord, int fiefId)
        {
            CongiaFiefDef fDef = world.GetFief(fiefId);
            lord.army.ClearMovementOrder();
            lord.army.currentFiefId = fiefId;
            lord.army.isMoving = false;
            lord.army.isAtSea = false;
            lord.army.isInSiege = false;
            if (fDef != null)
            {
                lord.army.worldX = fDef.worldX;
                lord.army.worldY = fDef.worldY;
            }
        }

        private static void TestConsumptionAndStarvation(CongiaWorldBlueprint world)
        {
            CampaignState state = CreateFreshCampaign(world);
            LordState player = state.GetPlayerLord();
            TestAssert.NotNull(player, "player");
            TestAssert.NotNull(player.army, "player.army");

            // Starting supplies should be seeded and positive
            TestAssert.True(player.army.maxSupplies >= LogisticsSystem.MinMaxSupplies, "starting maxSupplies seeded");
            TestAssert.Approx(player.army.maxSupplies, player.army.supplies, 0.01f, "starting supplies full");

            // Put army on the march so it consumes supplies daily
            player.army.isMoving = true;
            int smallSoldiers = LogisticsSystem.GetSoldierCount(player.army);
            float smallConsumption = LogisticsSystem.ComputeDailyConsumption(state, world, player);
            TestAssert.True(smallSoldiers > 0 && smallConsumption > 0f, "small army consumes supplies while marching");

            // Add 3 infantry squads -> strictly higher soldier count and consumption
            for (int i = 0; i < 3; i++)
            {
                player.army.squads.Add(new CampaignSquadEntry
                {
                    loadout = EquipmentDatabase.CreateDefaultLoadout(UnitType.Infantry, $"Extra Foot {i}"),
                    hpRatio = 1f
                });
            }
            LogisticsSystem.EnsureInitialized(player.army);
            int largeSoldiers = LogisticsSystem.GetSoldierCount(player.army);
            float largeConsumption = LogisticsSystem.ComputeDailyConsumption(state, world, player);

            TestAssert.True(largeSoldiers > smallSoldiers, "larger army has more soldiers");
            TestAssert.True(largeConsumption > smallConsumption, "larger army consumes more supplies per day");
            TestAssert.Approx(largeSoldiers * LogisticsSystem.DailySupplyPerSoldier, largeConsumption, 0.001f, "linear consumption formula");

            // Verify one day tick deducts exact consumption
            float beforeSup = player.army.supplies;
            LogisticsSystem.DailyTick(state, world);
            TestAssert.Approx(beforeSup - largeConsumption, player.army.supplies, 0.01f, "supplies reduced by daily consumption");

            // Verify zero-supply starvation applies morale and HP attrition penalty cleanly
            player.army.supplies = 0.1f;
            int beforeMorale = player.army.morale;
            float beforeSqHp = player.army.squads[0].hpRatio;
            float beforeCmdHp = player.army.commanderHpRatio;
            LogisticsSystem.DailyTick(state, world);

            TestAssert.Approx(0f, player.army.supplies, 0.001f, "supplies clamped at zero");
            TestAssert.Equal(Math.Max(LogisticsSystem.MinMoraleFromStarvation, beforeMorale - LogisticsSystem.ZeroSupplyMoralePenaltyPerDay),
                player.army.morale, "starvation morale penalty");
            TestAssert.True(player.army.squads[0].hpRatio < beforeSqHp, "starvation squad HP attrition");
            TestAssert.True(player.army.commanderHpRatio < beforeCmdHp, "starvation commander HP attrition");
        }

        private static void TestZeroConsumptionWhenStationed(CongiaWorldBlueprint world)
        {
            CampaignState state = CreateFreshCampaign(world);
            LordState player = state.GetPlayerLord();
            int ownFiefId = player.army.currentFiefId;
            MoveArmyToFief(state, world, player, ownFiefId);

            // Halted inside own city/fief -> zero daily consumption
            TestAssert.True(LogisticsSystem.IsStationedInCity(state, world, player, out int stationedId), "stationed in own fief");
            TestAssert.Equal(ownFiefId, stationedId, "stationed fief id");
            TestAssert.Approx(0f, LogisticsSystem.ComputeDailyConsumption(state, world, player), 0.0001f, "0 consumption when stationed");

            player.army.supplies = 50f;
            LogisticsSystem.DailyTick(state, world);
            LogisticsSystem.DailyTick(state, world);
            TestAssert.Approx(50f, player.army.supplies, 0.001f, "supplies unchanged after days stationed in city");

            // Halted while actively besieging -> NOT stationed, consumes supplies
            player.army.isInSiege = true;
            TestAssert.True(!LogisticsSystem.IsStationedInCity(state, world, player, out _), "not stationed when besieging");
            TestAssert.True(LogisticsSystem.ComputeDailyConsumption(state, world, player) > 0f, "consumes supplies while besieging");

            // Embarked at sea -> NOT stationed, consumes supplies
            player.army.isInSiege = false;
            player.army.isAtSea = true;
            TestAssert.True(!LogisticsSystem.IsStationedInCity(state, world, player, out _), "not stationed at sea");
            TestAssert.True(LogisticsSystem.ComputeDailyConsumption(state, world, player) > 0f, "consumes supplies at sea");
        }

        private static void TestBuyingSupplyRules(CongiaWorldBlueprint world)
        {
            CampaignState state = CreateFreshCampaign(world);
            LordState player = state.GetPlayerLord();
            int ownFiefId = player.army.currentFiefId;
            player.gold = 1000f;
            player.army.supplies = 20f;
            float missing = player.army.maxSupplies - player.army.supplies;

            // 1. Own fief -> allowed
            MoveArmyToFief(state, world, player, ownFiefId);
            TestAssert.True(LogisticsSystem.BuySupplies(state, world, player.id, ownFiefId, 20f, out float boughtOwn, out float costOwn, out string reasonOwn),
                "buy at own fief: " + reasonOwn);
            TestAssert.Approx(20f, boughtOwn, 0.05f, "bought 20 at own fief");
            TestAssert.True(costOwn > 0f, "positive cost at own fief");
            TestAssert.Approx(40f, player.army.supplies, 0.05f, "supplies increased");

            // Find a foreign kingdom and one of its fiefs
            int foreignKingdomId = -1;
            int foreignFiefId = -1;
            for (int i = 0; i < state.fiefs.Count; i++)
            {
                FiefState fs = state.fiefs[i];
                if (fs != null && !fs.IsOccupied && fs.ownerKingdomId > 0 && fs.ownerKingdomId != player.kingdomId)
                {
                    foreignKingdomId = fs.ownerKingdomId;
                    foreignFiefId = fs.fiefId;
                    break;
                }
            }
            TestAssert.True(foreignKingdomId > 0 && foreignFiefId > 0, "found foreign fief");

            // End any pre-existing war between player & foreign kingdom for clean setup
            if (DiplomacyTradeSystem.AreAtWar(state, player.kingdomId, foreignKingdomId))
            {
                WarState w = DiplomacyTradeSystem.FindActiveWarBetween(state, player.kingdomId, foreignKingdomId);
                if (w != null) w.isActive = false;
                DiplomacyTradeSystem.SetRelation(state, player.kingdomId, foreignKingdomId, DiplomaticStance.Neutral);
                state.GetKingdom(player.kingdomId).SetTariff(foreignKingdomId, 0.10f, false);
                state.GetKingdom(foreignKingdomId).SetTariff(player.kingdomId, 0.10f, false);
                KingdomTradeDeal existing = state.GetTradeDeal(player.kingdomId, foreignKingdomId);
                if (existing != null) { existing.isEmbargo = false; existing.isTradePact = false; }
            }

            MoveArmyToFief(state, world, player, foreignFiefId);

            // 2. Foreign fief WITHOUT trade agreement -> blocked with clear reason
            DiplomacyTradeSystem.SetRelation(state, player.kingdomId, foreignKingdomId, DiplomaticStance.Neutral);
            KingdomTradeDeal deal = state.GetTradeDeal(player.kingdomId, foreignKingdomId);
            if (deal != null) { deal.isTradePact = false; deal.isEmbargo = false; }
            state.GetKingdom(player.kingdomId).SetTariff(foreignKingdomId, 0.10f, false);
            state.GetKingdom(foreignKingdomId).SetTariff(player.kingdomId, 0.10f, false);

            bool okNoPact = LogisticsSystem.BuySupplies(state, world, player.id, foreignFiefId, 10f, out _, out _, out string noPactReason);
            TestAssert.True(!okNoPact, "blocked without trade agreement");
            TestAssert.True(!string.IsNullOrEmpty(noPactReason) && noPactReason.ToLowerInvariant().Contains("trade agreement"),
                "clear trade agreement block reason: " + noPactReason);

            // 3. Foreign fief WITH active trade agreement -> allowed
            TestAssert.True(DiplomacyTradeSystem.SignKingdomTradePact(state, player.kingdomId, foreignKingdomId, out string pactMsg),
                "sign trade pact: " + pactMsg);
            float foreignTreasuryBefore = state.GetKingdom(foreignKingdomId).treasury;
            bool okWithPact = LogisticsSystem.BuySupplies(state, world, player.id, foreignFiefId, 15f, out float boughtPact, out float costPact, out string pactBuyReason);
            TestAssert.True(okWithPact, "allowed with active trade agreement: " + pactBuyReason);
            TestAssert.Approx(15f, boughtPact, 0.05f, "bought 15 with trade pact");
            TestAssert.True(state.GetKingdom(foreignKingdomId).treasury > foreignTreasuryBefore, "foreign treasury credited share of sale");
            TestAssert.True(costPact > 0f && missing > 0f, "positive trade pact purchase cost");

            // 4. Foreign fief AT WAR -> blocked even if tradeDeal flag were forced true
            DiplomacyTradeSystem.DeclareWar(state, world, player.kingdomId, foreignKingdomId, "Supply Test War", out _, out _);
            KingdomTradeDeal warDeal = state.GetTradeDeal(player.kingdomId, foreignKingdomId);
            if (warDeal != null) { warDeal.isTradePact = true; warDeal.isEmbargo = false; } // ensure war check itself blocks it

            bool okAtWar = LogisticsSystem.BuySupplies(state, world, player.id, foreignFiefId, 10f, out _, out _, out string warReason);
            TestAssert.True(!okAtWar, "blocked while at war");
            TestAssert.True(!string.IsNullOrEmpty(warReason) && warReason.ToLowerInvariant().Contains("war"),
                "clear war block reason: " + warReason);
        }

        private static void TestPlunderingEnemyTerritory(CongiaWorldBlueprint world)
        {
            CampaignState state = CreateFreshCampaign(world);
            LordState player = state.GetPlayerLord();

            // Pick a hostile kingdom fief (find one already at war, or declare war)
            int enemyKingdomId = -1;
            int enemyFiefId = -1;
            for (int i = 0; i < state.kingdoms.Count; i++)
            {
                KingdomState k = state.kingdoms[i];
                if (k != null && k.id != player.kingdomId && DiplomacyTradeSystem.AreAtWar(state, player.kingdomId, k.id))
                {
                    enemyKingdomId = k.id;
                    break;
                }
            }
            if (enemyKingdomId <= 0)
            {
                for (int i = 0; i < state.kingdoms.Count; i++)
                {
                    if (state.kingdoms[i].id != player.kingdomId)
                    {
                        enemyKingdomId = state.kingdoms[i].id;
                        DiplomacyTradeSystem.DeclareWar(state, world, player.kingdomId, enemyKingdomId, "Plunder Test War", out _, out _);
                        break;
                    }
                }
            }
            List<FiefState> enemyFiefs = state.GetFiefsOwnedByKingdom(enemyKingdomId);
            TestAssert.True(enemyFiefs.Count > 0, "enemy kingdom has fiefs");
            FiefState targetFief = enemyFiefs[0];
            enemyFiefId = targetFief.fiefId;

            // Cannot plunder own fief
            int ownFiefId = player.army.currentFiefId;
            MoveArmyToFief(state, world, player, ownFiefId);
            bool okOwn = LogisticsSystem.PlunderFief(state, world, player.id, ownFiefId, out _, out _, out string ownReason);
            TestAssert.True(!okOwn, "cannot plunder own fief: " + ownReason);

            // Move to enemy fief with depleted supplies and plunder
            MoveArmyToFief(state, world, player, enemyFiefId);
            player.army.supplies = 10f;
            float goldBefore = player.gold;
            float loyaltyBefore = targetFief.loyalty;
            float prosperityBefore = targetFief.prosperity;

            bool okPlunder = LogisticsSystem.PlunderFief(state, world, player.id, enemyFiefId, out float gainedSup, out float gainedGold, out string plunderReason);
            TestAssert.True(okPlunder, "plunder enemy fief: " + plunderReason);
            TestAssert.True(gainedSup > 0f, "plunder gained supplies");
            TestAssert.True(gainedGold > 0f && player.gold > goldBefore, "plunder gained gold");
            TestAssert.True(targetFief.loyalty < loyaltyBefore, "plunder reduced loyalty");
            TestAssert.True(targetFief.prosperity < prosperityBefore, "plunder reduced prosperity");
            TestAssert.Equal(state.totalDays, targetFief.lastPlunderedDay, "lastPlunderedDay recorded");

            // Immediate repeat plunder must be blocked by cooldown
            bool okRepeat = LogisticsSystem.PlunderFief(state, world, player.id, enemyFiefId, out _, out _, out string cdReason);
            TestAssert.True(!okRepeat, "repeat plunder blocked by cooldown");
            TestAssert.True(!string.IsNullOrEmpty(cdReason) && cdReason.ToLowerInvariant().Contains("cooldown"),
                "clear cooldown reason: " + cdReason);

            // Advance past cooldown and verify plunder works again
            state.totalDays += LogisticsSystem.PlunderCooldownDays;
            player.army.supplies = 5f;
            bool okAfterCd = LogisticsSystem.PlunderFief(state, world, player.id, enemyFiefId, out float gainedSup2, out _, out string afterCdReason);
            TestAssert.True(okAfterCd && gainedSup2 > 0f, "plunder allowed again after cooldown: " + afterCdReason);
        }

        private static void TestSaveLoadRoundTrip(CongiaWorldBlueprint world)
        {
            CampaignState state = CreateFreshCampaign(world);
            LordState player = state.GetPlayerLord();
            int fiefId = player.army.currentFiefId;
            FiefState fief = state.GetFief(fiefId);

            player.army.maxSupplies = 260f;
            player.army.supplies = 73.5f;
            fief.lastPlunderedDay = 19;

            string tempDir = Path.Combine(Application.persistentDataPath, "LogisticsSaveTest");
            var store = new CampaignSaveStore(tempDir);
            TestAssert.True(store.SaveSlot("logistics_slot", state), "save campaign");
            CampaignState loaded = store.LoadSlot("logistics_slot");
            TestAssert.NotNull(loaded, "loaded campaign");

            LordState loadedPlayer = loaded.GetPlayerLord();
            FiefState loadedFief = loaded.GetFief(fiefId);
            TestAssert.Approx(260f, loadedPlayer.army.maxSupplies, 0.01f, "round-trip maxSupplies");
            TestAssert.Approx(73.5f, loadedPlayer.army.supplies, 0.01f, "round-trip supplies");
            TestAssert.Equal(19, loadedFief.lastPlunderedDay, "round-trip lastPlunderedDay");
        }

        private static void TestPlayerUncappedRecruitmentAndLogistics(CongiaWorldBlueprint world)
        {
            CampaignState state = CreateFreshCampaign(world);
            LordState player = state.GetPlayerLord();
            int fiefId = player.army.currentFiefId;
            MoveArmyToFief(state, world, player, fiefId);

            player.rank = NobleRank.Baron;
            int baronCap = BuildingDatabase.GetRankSquadCap(NobleRank.Baron);
            player.gold = 10000f;
            player.army.squads.Clear();
            player.army.supplies = 100f;
            player.army.maxSupplies = 100f;

            SquadLoadout inf = EquipmentDatabase.CreateDefaultLoadout(UnitType.Infantry, "Levies");
            int targetCount = baronCap + 3; // Past Baron cap (4 -> 7)
            for (int i = 0; i < targetCount; i++)
            {
                bool ok = FiefGovernanceSystem.RecruitSquad(state, world, player.id, fiefId, inf, out string reason);
                TestAssert.True(ok, $"player recruit #{i + 1} past Baron cap failed: {reason}");
            }

            TestAssert.Equal(targetCount, player.army.squads.Count, "player recruited past rank squad cap");
            TestAssert.True(player.army.maxSupplies >= LogisticsSystem.ComputeMaxSupplies(player.army) - 0.01f,
                "maxSupplies expanded immediately upon recruitment");
            TestAssert.Approx(100f, player.army.supplies, 0.01f,
                "recruiting new squads does not conjure free supplies");

            // Marching daily consumption reflects the enlarged headcount
            player.army.isMoving = true;
            int soldiers = LogisticsSystem.GetSoldierCount(player.army);
            TestAssert.Approx(soldiers * LogisticsSystem.DailySupplyPerSoldier,
                LogisticsSystem.ComputeDailyConsumption(state, world, player), 0.001f,
                "enlarged army consumes supplies scaled by headcount");

            // AI lord remains bounded by NobleRank squad cap
            LordState aiLord = null;
            for (int i = 0; i < state.lords.Count; i++)
            {
                if (state.lords[i] != null && !state.lords[i].isPlayer && state.lords[i].army != null)
                {
                    aiLord = state.lords[i];
                    break;
                }
            }
            TestAssert.NotNull(aiLord, "found AI lord");
            FiefState aiFief = state.GetFief(fiefId);
            aiFief.ownerKingdomId = aiLord.kingdomId;
            aiLord.rank = NobleRank.Baron;
            aiLord.gold = 10000f;
            aiLord.army.squads.Clear();
            MoveArmyToFief(state, world, aiLord, fiefId);

            for (int i = 0; i < baronCap; i++)
            {
                bool ok = FiefGovernanceSystem.RecruitSquad(state, world, aiLord.id, fiefId, inf, out string r);
                TestAssert.True(ok, $"AI recruit #{i + 1} up to cap failed: {r}");
            }
            bool overCap = FiefGovernanceSystem.RecruitSquad(state, world, aiLord.id, fiefId, inf, out string aiBlockReason);
            TestAssert.True(!overCap, "AI lord still blocked by rank squad cap");
            TestAssert.True(!string.IsNullOrEmpty(aiBlockReason) && aiBlockReason.Contains("maximum capacity"),
                "AI block reason mentions capacity: " + aiBlockReason);
        }
    }
}
