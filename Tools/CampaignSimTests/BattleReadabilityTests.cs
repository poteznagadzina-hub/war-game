using System;
using System.Collections.Generic;
using System.Reflection;
using WarGame;
using WarGame.Campaign;

namespace CampaignSimTests
{
    internal static class BattleReadabilityTests
    {
        public static void Register(Action<string, Action> run, Func<CongiaWorldBlueprint> getWorld)
        {
            run("BattleReadability_ForecastEstimator_OddsBandsAndCaps", () => TestForecastEstimatorBandsAndCaps(getWorld()));
            run("BattleReadability_RetryEligibility_YearAndGuidedQuests", TestRetryEligibility);
            run("BattleReadability_RetryTwice_SingleCommitAndForcePreservation", () => TestRetryTwiceSingleCommit(getWorld()));
        }

        private static void TestForecastEstimatorBandsAndCaps(CongiaWorldBlueprint world)
        {
            // 1. Equal forces -> Even band with sane loss range
            CampaignBattleContext evenCtx = MakeSimpleContext(playerSquads: 4, enemySquads: 4, mapSeed: 12345);
            BattleForecast evenFc = BattleForecastEstimator.Estimate(evenCtx);
            TestAssert.Equal(BattleOddsBand.Even, evenFc.oddsBand, "Equal forces should forecast Even");
            TestAssert.Approx(0.50f, evenFc.playerShare, 0.05f, "Equal forces playerShare ~ 0.50");
            TestAssert.True(evenFc.estLossMinPct >= 5 && evenFc.estLossMaxPct <= 95 && evenFc.estLossMinPct < evenFc.estLossMaxPct,
                $"Sane Even loss range: {evenFc.estLossMinPct}-{evenFc.estLossMaxPct}");

            // 2. Overwhelming advantage -> Decisive band
            CampaignBattleContext decCtx = MakeSimpleContext(playerSquads: 8, enemySquads: 1, mapSeed: 12346);
            BattleForecast decFc = BattleForecastEstimator.Estimate(decCtx);
            TestAssert.Equal(BattleOddsBand.Decisive, decFc.oddsBand, "8 vs 1 should forecast Decisive");
            TestAssert.True(decFc.estLossMaxPct < evenFc.estLossMaxPct,
                $"Decisive battle should expect fewer losses ({decFc.estLossMaxPct}%) than Even ({evenFc.estLossMaxPct}%)");

            // 3. Moderate advantage -> Favorable band
            CampaignBattleContext favCtx = MakeSimpleContext(playerSquads: 5, enemySquads: 3, mapSeed: 12347);
            BattleForecast favFc = BattleForecastEstimator.Estimate(favCtx);
            TestAssert.Equal(BattleOddsBand.Favorable, favFc.oddsBand, "5 vs 3 should forecast Favorable");

            // 4. Moderate disadvantage -> Risky band
            CampaignBattleContext riskyCtx = MakeSimpleContext(playerSquads: 3, enemySquads: 5, mapSeed: 12348);
            BattleForecast riskyFc = BattleForecastEstimator.Estimate(riskyCtx);
            TestAssert.Equal(BattleOddsBand.Risky, riskyFc.oddsBand, "3 vs 5 should forecast Risky");

            // 5. Severe disadvantage -> Desperate band
            CampaignBattleContext despCtx = MakeSimpleContext(playerSquads: 1, enemySquads: 8, mapSeed: 12349);
            BattleForecast despFc = BattleForecastEstimator.Estimate(despCtx);
            TestAssert.Equal(BattleOddsBand.Desperate, despFc.oddsBand, "1 vs 8 should forecast Desperate");
            TestAssert.True(despFc.estLossMinPct >= 60, $"Desperate battle should expect heavy losses ({despFc.estLossMinPct}%)");

            // 6. Siege fortification bonus boosts defender power
            CampaignBattleContext openSiege = MakeSimpleContext(playerSquads: 4, enemySquads: 4, mapSeed: 12350);
            openSiege.kind = EncounterKind.SiegeAssault;
            openSiege.contextKind = BattleContextKind.SiegeAssault;
            openSiege.playerIsAttacker = true;
            openSiege.defenderFortificationBonus = 0f;
            BattleForecast openSiegeFc = BattleForecastEstimator.Estimate(openSiege);

            CampaignBattleContext fortSiege = BattleRetrySession.CloneContext(openSiege);
            fortSiege.defenderFortificationBonus = 0.30f;
            BattleForecast fortSiegeFc = BattleForecastEstimator.Estimate(fortSiege);
            TestAssert.True(fortSiegeFc.enemyPower > openSiegeFc.enemyPower * 1.25f,
                "Siege fortifications should increase defending enemy power");
            TestAssert.True(fortSiegeFc.playerShare < openSiegeFc.playerShare,
                "Siege fortifications should reduce attacker playerShare");

            // 7. Non-lethal Rival Duel reports Non-Lethal loss text
            CampaignBattleContext duelCtx = MakeSimpleContext(playerSquads: 1, enemySquads: 1, mapSeed: 12351);
            duelCtx.contextKind = BattleContextKind.RivalDuel;
            duelCtx.isNonLethalFirstBloodDuel = true;
            BattleForecast duelFc = BattleForecastEstimator.Estimate(duelCtx);
            TestAssert.True(duelFc.isNonLethalDuel, "RivalDuel marked non-lethal");
            TestAssert.Equal("Est. Losses: Non-Lethal", duelFc.LossRangeText, "RivalDuel loss text");

            // 8. Additive combat modifier caps respected (+45% max, >=15% incoming damage floor)
            var hugeOrigin = new SquadOriginBonuses { weaponDamageBonusPct = 0.60f, armorBonusPct = 0.60f };
            var hugeReg = new RegimentModifiers { attackBonusPct = 0.50f, defenseBonusPct = 0.50f, siegeAttackBonusPct = 0.30f, highlandBonusPct = 0.30f, flankDefensePct = 0.90f };
            CampaignBattleBridge.ComputeCappedCombatModifiers(
                hugeOrigin, hugeReg, martialMult: 1.50f, valorBonusPct: 0.40f, skillBonusPct: 0.40f,
                isSiege: true, isRiver: true, isHighland: true,
                out float cappedAtk, out float cappedArm, out float minDmgMult);
            TestAssert.Approx(CampaignBattleBridge.MaxEffectiveCombatBonusPct, cappedAtk, 0.001f, "Attack bonus capped at +45%");
            TestAssert.Approx(CampaignBattleBridge.MaxEffectiveCombatBonusPct, cappedArm, 0.001f, "Armor bonus capped at +45%");
            TestAssert.True(minDmgMult >= CampaignBattleBridge.MinIncomingDamageMult - 0.001f, "Incoming damage respects 15% floor");

            // 9. BanditSkirmish context estimates cleanly
            CampaignBattleContext banditCtx = MakeSimpleContext(playerSquads: 3, enemySquads: 2, mapSeed: 12352);
            banditCtx.contextKind = BattleContextKind.BanditSkirmish;
            BattleForecast banditFc = BattleForecastEstimator.Estimate(banditCtx);
            TestAssert.Equal(BattleContextKind.BanditSkirmish, banditFc.contextKind, "BanditSkirmish preserved");
            TestAssert.True(banditFc.playerShare > 0.50f, "3 vs 2 bandits favors player");
        }

        private static void TestRetryEligibility()
        {
            TestAssert.True(BattleRetrySession.IsBattleRetryEligible(campaignYear: 1, guidedQuestsEnabled: false),
                "Year 1 must allow Retry even with Guided Quests OFF");
            TestAssert.True(BattleRetrySession.IsBattleRetryEligible(campaignYear: 1, guidedQuestsEnabled: true),
                "Year 1 must allow Retry with Guided Quests ON");
            TestAssert.True(BattleRetrySession.IsBattleRetryEligible(campaignYear: 5, guidedQuestsEnabled: true),
                "Year 5 must allow Retry when Guided Quests ON");
            TestAssert.True(!BattleRetrySession.IsBattleRetryEligible(campaignYear: 2, guidedQuestsEnabled: false),
                "Year 2 with Guided Quests OFF must disable Retry");
            TestAssert.True(!BattleRetrySession.IsBattleRetryEligible(campaignYear: 5, guidedQuestsEnabled: false),
                "Year 5 with Guided Quests OFF must disable Retry");
        }

        private static void TestRetryTwiceSingleCommit(CongiaWorldBlueprint world)
        {
            int startFief = CampaignWorldInitializer.SuggestStartingFief(world, 1);
            CampaignState state = CampaignWorldInitializer.CreateNewCampaign(world, 1, startFief, "Tester", "House Retry", "#336699", 777);
            state.year = 1;
            LordState player = state.GetPlayerLord();

            LordState enemy = null;
            for (int i = 0; i < state.lords.Count; i++)
            {
                if (state.lords[i] != null && !state.lords[i].isPlayer && state.lords[i].kingdomId != player.kingdomId &&
                    state.lords[i].army != null && state.lords[i].army.squads.Count > 0)
                {
                    enemy = state.lords[i];
                    break;
                }
            }
            TestAssert.NotNull(enemy, "enemy lord found");

            // Ensure player has 3 clean healthy squads with tracked regiments
            player.army.squads.Clear();
            for (int i = 0; i < 3; i++)
            {
                var entry = new CampaignSquadEntry
                {
                    loadout = EquipmentDatabase.CreateDefaultLoadout(UnitType.Infantry, $"Guard {i + 1}"),
                    hpRatio = 1.0f,
                    originFiefId = startFief,
                    originKingdomId = player.kingdomId
                };
                player.army.squads.Add(entry);
                RegimentEngine.AssignNewRegiment(state, world, player, entry, startFief, player.kingdomId);
            }

            var enc = new PendingEncounter
            {
                encounterId = 5001,
                kind = EncounterKind.FieldBattle,
                fiefId = startFief,
                attackerLordId = player.id,
                defenderLordId = enemy.id,
                isPlayerAttacker = true
            };
            state.activeEncounter = enc;
            state.hasActiveEncounter = true;

            CampaignBattleContext origCtx = CampaignBattleBridge.BuildBattleContext(state, world, enc, null);
            int origSeed = origCtx.mapSeed;
            int origPlayerSquadCount = origCtx.playerPreset.squads.Count;
            float origGold = player.gold;
            float origRenown = player.renown;
            int origChronicle = state.chronicle.Count;
            int origBattleLogs = CountBattleLogs(state);
            int origRegimentBattles = RegimentEngine.GetRegiment(player.army.squads[0]).battlesFought;
            string statsBefore = SnapshotStats(CampaignStatsTracker.GetOrCreate(state));

            var session = BattleRetrySession.Create(origCtx, state.year, guidedQuestsEnabled: false);
            TestAssert.True(session.IsRetryEligible, "Year 1 session must be retry-eligible");
            TestAssert.Equal(origSeed, session.CachedMapSeed, "CachedMapSeed preserved");

            // Attempt 1 (lost, plus mutate launched ctx in place to verify deep clone isolation)
            CampaignBattleContext attempt1 = session.CreateFreshLaunchContext();
            attempt1.playerPreset.squads.Clear();
            attempt1.playerSquadHpRatios[0] = 0.05f;
            attempt1.mapSeed = 999999;

            var lossResult1 = CampaignBattleBridge.BuildLiveBattleResult(
                session.CreateFreshLaunchContext(),
                playerWon: false, retreated: false, battleDurationSec: 45f, skillPointsAwarded: 1,
                survivingPlayerSquadHpRatios: new List<float> { 0.05f, 0.2f, 0.3f },
                survivingPlayerCommanderHpRatio: 0.4f,
                survivingEnemySquadHpRatios: new List<float> { 0.9f },
                survivingEnemyCommanderHpRatio: 0.95f);
            TestAssert.True(session.SetPendingResult(lossResult1), "Stage attempt 1");

            // Verify zero pre-commit mutations
            TestAssert.Equal(origGold, player.gold, "Gold untouched pre-commit");
            TestAssert.Equal(origRenown, player.renown, "Renown untouched pre-commit");
            TestAssert.Equal(origChronicle, state.chronicle.Count, "Chronicle untouched pre-commit");
            TestAssert.Equal(statsBefore, SnapshotStats(CampaignStatsTracker.GetOrCreate(state)), "Grand Ledger untouched pre-commit");

            // Retry #1
            CampaignBattleContext retry1 = session.DiscardAndPrepareRetry();
            TestAssert.NotNull(retry1, "Retry #1 returned context");
            TestAssert.Equal(1, session.RetryCount, "RetryCount == 1");
            TestAssert.Equal(origSeed, retry1.mapSeed, "Retry #1 kept exact mapSeed");
            TestAssert.Equal(origPlayerSquadCount, retry1.playerPreset.squads.Count, "Retry #1 preserved starting squad count");
            TestAssert.Approx(1.0f, retry1.playerSquadHpRatios[0], 0.001f, "Retry #1 preserved starting HP ratio");

            // Attempt 2 (also staged and discarded)
            retry1.playerSquadHpRatios[0] = 0.12f;
            TestAssert.True(session.SetPendingResult(lossResult1), "Stage attempt 2");
            CampaignBattleContext retry2 = session.DiscardAndPrepareRetry();
            TestAssert.NotNull(retry2, "Retry #2 returned context");
            TestAssert.Equal(2, session.RetryCount, "RetryCount == 2");
            TestAssert.Equal(origSeed, retry2.mapSeed, "Retry #2 kept exact mapSeed");
            TestAssert.Equal(origPlayerSquadCount, retry2.playerPreset.squads.Count, "Retry #2 preserved starting squad count");
            TestAssert.Approx(1.0f, retry2.playerSquadHpRatios[0], 0.001f, "Retry #2 preserved starting HP ratio");

            // Attempt 3 (victory, commit ONCE on Continue to Campaign)
            var pPerfs = new List<SquadBattlePerformance>();
            for (int i = 0; i < retry2.playerSquadRegiments.Count; i++)
            {
                if (retry2.playerSquadRegiments[i] != null && retry2.playerSquadRegiments[i].IsValid)
                {
                    pPerfs.Add(new SquadBattlePerformance { regimentId = retry2.playerSquadRegiments[i].regimentId, kills = 1, damageDealt = 80f });
                }
            }
            var winResult = CampaignBattleBridge.BuildLiveBattleResult(
                retry2,
                playerWon: true, retreated: false, battleDurationSec: 90f, skillPointsAwarded: 2,
                survivingPlayerSquadHpRatios: new List<float> { 0.85f, 0.78f, 0.90f },
                survivingPlayerCommanderHpRatio: 0.92f,
                survivingEnemySquadHpRatios: new List<float> { 0f },
                survivingEnemyCommanderHpRatio: 0.25f,
                playerSquadPerformances: pPerfs);

            TestAssert.True(session.SetPendingResult(winResult), "Stage final victory result");
            TestAssert.Equal(origRegimentBattles, RegimentEngine.GetRegiment(player.army.squads[0]).battlesFought,
                "Regiment battlesFought untouched before commit");

            TestAssert.True(session.TryCommit(state, world, out CampaignBattleResult committed), "First TryCommit succeeds");
            TestAssert.NotNull(committed, "Committed result non-null");

            float goldAfterCommit = player.gold;
            float renownAfterCommit = player.renown;
            int chronicleAfterCommit = state.chronicle.Count;
            int battleLogsAfterCommit = CountBattleLogs(state);
            int battlesAfterCommit = RegimentEngine.GetRegiment(player.army.squads[0]).battlesFought;
            string statsAfterCommit = SnapshotStats(CampaignStatsTracker.GetOrCreate(state));

            TestAssert.True(goldAfterCommit > origGold, "Gold awarded on commit");
            TestAssert.True(renownAfterCommit > origRenown, "Renown awarded on commit");
            TestAssert.Equal(origBattleLogs + 1, battleLogsAfterCommit, "Exactly one Battle chronicle entry added");
            TestAssert.Equal(origRegimentBattles + 1, battlesAfterCommit, "Regiment battlesFought incremented EXACTLY ONCE");
            TestAssert.True(statsAfterCommit != statsBefore, "Grand Ledger stats updated on commit");

            // Attempt second commit -> MUST be safe no-op!
            TestAssert.True(!session.TryCommit(state, world, out _), "Second TryCommit rejected");
            TestAssert.True(!session.SetPendingResult(lossResult1), "Cannot overwrite committed result");
            TestAssert.True(session.DiscardAndPrepareRetry() == null, "Cannot retry after commit");

            TestAssert.Equal(goldAfterCommit, player.gold, "Zero double gold");
            TestAssert.Equal(renownAfterCommit, player.renown, "Zero double renown");
            TestAssert.Equal(chronicleAfterCommit, state.chronicle.Count, "Zero double chronicle entry");
            TestAssert.Equal(battleLogsAfterCommit, CountBattleLogs(state), "Zero double Battle log entry");
            TestAssert.Equal(battlesAfterCommit, RegimentEngine.GetRegiment(player.army.squads[0]).battlesFought,
                "Zero double regiment XP/battle count");
            TestAssert.Equal(statsAfterCommit, SnapshotStats(CampaignStatsTracker.GetOrCreate(state)),
                "Zero double Grand Ledger stats");
        }

        private static int CountBattleLogs(CampaignState state)
        {
            if (state?.chronicle == null) return 0;
            int count = 0;
            for (int i = 0; i < state.chronicle.Count; i++)
            {
                if (state.chronicle[i] != null && string.Equals(state.chronicle[i].category, "Battle", StringComparison.Ordinal))
                    count++;
            }
            return count;
        }

        private static CampaignBattleContext MakeSimpleContext(int playerSquads, int enemySquads, int mapSeed)
        {
            var ctx = new CampaignBattleContext
            {
                encounterId = 9001,
                kind = EncounterKind.FieldBattle,
                contextKind = BattleContextKind.FieldBattle,
                playerIsAttacker = true,
                mapSeed = mapSeed,
                terrainConfig = new MapGenerationConfig { autoRandomize = false, forestDensity = 0.18f, hillIntensity = 0.25f },
                playerPreset = new ArmyPreset
                {
                    id = "p",
                    presetName = "Player",
                    commander = EquipmentDatabase.CreateDefaultLoadout(UnitType.Commander, "P Cmd"),
                    squads = new List<SquadLoadout>()
                },
                enemyPreset = new ArmyPreset
                {
                    id = "e",
                    presetName = "Enemy",
                    commander = EquipmentDatabase.CreateDefaultLoadout(UnitType.Commander, "E Cmd"),
                    squads = new List<SquadLoadout>()
                },
                playerCommanderHpRatio = 1f,
                enemyCommanderHpRatio = 1f
            };

            for (int i = 0; i < playerSquads; i++)
            {
                ctx.playerPreset.squads.Add(EquipmentDatabase.CreateDefaultLoadout(UnitType.Infantry, $"PInf {i + 1}"));
                ctx.playerSquadHpRatios.Add(1f);
                ctx.playerSquadOriginBonuses.Add(default);
                ctx.playerSquadRegiments.Add(new SquadRegimentSnapshot());
            }

            for (int i = 0; i < enemySquads; i++)
            {
                ctx.enemyPreset.squads.Add(EquipmentDatabase.CreateDefaultLoadout(UnitType.Infantry, $"EInf {i + 1}"));
                ctx.enemySquadHpRatios.Add(1f);
                ctx.enemySquadOriginBonuses.Add(default);
                ctx.enemySquadRegiments.Add(new SquadRegimentSnapshot());
            }

            return ctx;
        }

        private static string SnapshotStats(CampaignStatsData stats)
        {
            if (stats == null) return string.Empty;
            var parts = new List<string>();
            FieldInfo[] fields = typeof(CampaignStatsData).GetFields(BindingFlags.Public | BindingFlags.Instance);
            for (int i = 0; i < fields.Length; i++)
            {
                object val = fields[i].GetValue(stats);
                if (val is int || val is long || val is float || val is double || val is bool)
                {
                    parts.Add($"{fields[i].Name}={val}");
                }
            }
            parts.Sort(StringComparer.Ordinal);
            return string.Join("|", parts);
        }
    }
}
