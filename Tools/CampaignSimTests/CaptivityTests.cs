using System;
using System.Collections.Generic;
using UnityEngine;
using WarGame;
using WarGame.Campaign;
using Random = System.Random;

namespace CampaignSimTests
{
    internal static class CaptivityTests
    {
        public static void Register(Action<string, Action> run, Func<CongiaWorldBlueprint> getWorld)
        {
            run("Captivity_StrictKriegsspiel_EncirclementVsBorderEscape", () => TestStrictEncirclementVsBorderEscape(getWorld()));
            run("Captivity_AutoResolve_CavalryAndMarginCapture", () => TestAutoResolveCavalryCapture(getWorld()));
            run("Captivity_SiegeFall_ResidentNobleSpouseAndChildCapture", () => TestSiegeFallCapture(getWorld()));
            run("Captivity_PlayerRegency_MovementLock_EscapeAndExecutionSuccession", () => TestPlayerRegencyAndSuccession(getWorld()));
            run("Captivity_CustodyModes_DungeonDrainVsHonorableAndCapacity", () => TestCustodyModesAndCapacity(getWorld()));
            run("Captivity_BrokeAiCounterOffers_SwapIouTariffAndMinorFief", () => TestBrokeAiCounterOffers(getWorld()));
            run("Captivity_WarscoreCap_And_PeaceHostageTruceBreak", () => TestWarscoreAndPeaceHostageTruceBreak(getWorld()));
            run("Captivity_RescuePlot_And_SaveLoadRoundTrip", () => TestRescuePlotAndSaveLoad(getWorld()));
        }

        private static CampaignState CreateFreshState(CongiaWorldBlueprint world, int seed = 5151)
        {
            int kId = 4; // Hazelshore (at war with K5 Ippolitana on Day 1)
            int fId = CampaignWorldInitializer.SuggestStartingFief(world, kId);
            return CampaignWorldInitializer.CreateNewCampaign(world, kId, fId, "Cedric", "House Warden", "#A84030", seed);
        }

        private static LordState FindEnemyLord(CampaignState state, int myKingdomId, bool preferRuler = false)
        {
            LordState fallback = null;
            for (int i = 0; i < state.lords.Count; i++)
            {
                LordState l = state.lords[i];
                if (l == null || l.isPlayer || l.kingdomId == myKingdomId) continue;
                if (!DiplomacyTradeSystem.AreAtWar(state, myKingdomId, l.kingdomId)) continue;
                if (state.dynasty.GetHouseHead(l.id) == null) continue;
                if (preferRuler && l.isRuler) return l;
                if (fallback == null) fallback = l;
            }
            return fallback;
        }

        private static void TestStrictEncirclementVsBorderEscape(CongiaWorldBlueprint world)
        {
            var state = CreateFreshState(world);
            LordState player = state.GetPlayerLord();
            LordState enemy = FindEnemyLord(state, player.kingdomId);
            TestAssert.NotNull(enemy, "Enemy lord exists");
            DynastyCharacter enemyHead = state.dynasty.GetHouseHead(enemy.id);

            // CountEncircledSides: 1 side -> safe, 2+ sides -> encircled
            var oneSide = new List<Vector2> { new Vector2(15f, 15f) };
            TestAssert.Equal(1, CampaignBattleBridge.CountEncircledSides(10f, 10f, oneSide), "1 quadrant hostile");
            var twoSides = new List<Vector2> { new Vector2(15f, 15f), new Vector2(5f, 15f) };
            TestAssert.Equal(2, CampaignBattleBridge.CountEncircledSides(10f, 10f, twoSides), "2 quadrants hostile");

            // Case 1: Border escape ALWAYS guarantees safety even if HP low / routing
            var escapedTel = new TacticalNobleCaptureTelemetry
            {
                charId = enemyHead.charId,
                isPlayerSide = false,
                isCommander = true,
                hpRatio = 0.0f,
                orgRatio = 0.0f,
                shatteredOrRouting = true,
                escapedMapBorder = true,
                encircledSides = 3
            };
            TestAssert.True(!CampaignBattleBridge.EvaluateLiveNobleCaptured(escapedTel, out _), "Border escape guarantees safety");

            // Case 2: Routing with 1 side hostile inside field -> NOT captured
            var unencircled = new TacticalNobleCaptureTelemetry
            {
                charId = enemyHead.charId,
                isPlayerSide = false,
                isCommander = true,
                hpRatio = 0.4f,
                orgRatio = 0.25f,
                shatteredOrRouting = true,
                escapedMapBorder = false,
                encircledSides = 1
            };
            TestAssert.True(!CampaignBattleBridge.EvaluateLiveNobleCaptured(unencircled, out _), "1-side rout escapes");

            // Case 3: Routing while encircled on 2+ sides -> CAPTURED & command stripped
            var ctx = new CampaignBattleContext
            {
                encounterId = state.AllocateId(),
                kind = EncounterKind.FieldBattle,
                fiefId = player.army.currentFiefId,
                battleTitle = "Test Encirclement",
                attackerLordId = player.id,
                defenderLordId = enemy.id,
                playerIsAttacker = true,
                playerCommanderCharId = state.dynasty.GetHouseHead(player.id).charId,
                enemyCommanderCharId = enemyHead.charId
            };
            var res = new CampaignBattleResult
            {
                encounterId = ctx.encounterId,
                playerWon = true,
                isLiveBattle = true,
                nobleTelemetry = new List<TacticalNobleCaptureTelemetry>
                {
                    new TacticalNobleCaptureTelemetry
                    {
                        charId = enemyHead.charId,
                        isPlayerSide = false,
                        isCommander = true,
                        hpRatio = 0.35f,
                        orgRatio = 0.15f,
                        shatteredOrRouting = true,
                        escapedMapBorder = false,
                        encircledSides = 2
                    }
                }
            };
            CampaignBattleBridge.ApplyBattleOutcome(state, world, ctx, res);
            TestAssert.True(CaptivitySystem.IsCharacterImprisoned(state, enemyHead.charId), "Encircled routing noble captured");
            TestAssert.Equal($"Captain of {enemy.houseName}", enemy.army.commander.squadName, "Fallback captain assigned");
            TestAssert.Equal(1, res.capturedNobles.Count, "CapturedNobles readout populated");

            // Case 4: 0 HP inside field captures too (verify via War-Companion child)
            DynastyCharacter child = LifecycleAndSuccessionEngine.SpawnLegitimateChild(state, state.dynasty.GetHouseHead(player.id), state.dynasty.GetHouseHead(player.id), new Random(3));
            child.age = 16;
            child.isWarCompanion = true;
            var zeroHp = new TacticalNobleCaptureTelemetry
            {
                charId = child.charId,
                isPlayerSide = true,
                hpRatio = 0f,
                orgRatio = 0f,
                shatteredOrRouting = true,
                escapedMapBorder = false,
                encircledSides = 0
            };
            TestAssert.True(CampaignBattleBridge.EvaluateLiveNobleCaptured(zeroHp, out _), "0 HP inside field captures");
        }

        private static void TestAutoResolveCavalryCapture(CongiaWorldBlueprint world)
        {
            float infOnly = CampaignBattleBridge.ComputeAutoResolveCaptureChance(defeatMargin: 0.4f, winnerCavalryRatio: 0.0f, armyShattered: false);
            float cavHeavy = CampaignBattleBridge.ComputeAutoResolveCaptureChance(defeatMargin: 0.4f, winnerCavalryRatio: 1.0f, armyShattered: false);
            float shattered = CampaignBattleBridge.ComputeAutoResolveCaptureChance(defeatMargin: 0.8f, winnerCavalryRatio: 1.0f, armyShattered: true);
            TestAssert.True(cavHeavy > infOnly, $"Cavalry ratio increases capture chance ({infOnly} < {cavHeavy})");
            TestAssert.True(shattered > cavHeavy, $"Defeat margin & shatter increase capture chance ({cavHeavy} < {shattered})");

            var state = CreateFreshState(world);
            LordState player = state.GetPlayerLord();
            LordState enemy = FindEnemyLord(state, player.kingdomId);
            var cavPreset = new ArmyPreset
            {
                commander = EquipmentDatabase.CreateDefaultLoadout(UnitType.Commander, "Cmd"),
                squads = new List<SquadLoadout>
                {
                    EquipmentDatabase.CreateDefaultLoadout(UnitType.Cavalry, "Lancers 1"),
                    EquipmentDatabase.CreateDefaultLoadout(UnitType.Cavalry, "Lancers 2")
                }
            };
            TestAssert.Approx(1.0f, CampaignBattleBridge.ComputePresetCavalryRatio(cavPreset), 0.01f, "All-cavalry ratio = 1.0");
            // Ensure deterministic capture succeeds across seeded runs
            bool anyCaptured = false;
            for (int s = 1; s <= 10; s++)
            {
                var st = CreateFreshState(world, 6000 + s);
                var p = st.GetPlayerLord();
                var e = FindEnemyLord(st, p.kingdomId);
                var ctx = new CampaignBattleContext
                {
                    encounterId = st.AllocateId(),
                    kind = EncounterKind.FieldBattle,
                    fiefId = p.army.currentFiefId,
                    attackerLordId = p.id,
                    defenderLordId = e.id,
                    playerIsAttacker = true,
                    playerPreset = cavPreset,
                    playerCommanderCharId = st.dynasty.GetHouseHead(p.id).charId,
                    enemyCommanderCharId = st.dynasty.GetHouseHead(e.id).charId
                };
                var res = new CampaignBattleResult { encounterId = ctx.encounterId, playerWon = true, isLiveBattle = false, warscoreDelta = 14f };
                CampaignBattleBridge.ApplyBattleOutcome(st, world, ctx, res);
                if (CaptivitySystem.IsLordImprisoned(st, e.id)) { anyCaptured = true; break; }
            }
            TestAssert.True(anyCaptured, "Auto-resolve cavalry victory captured enemy commander");
        }

        private static void TestSiegeFallCapture(CongiaWorldBlueprint world)
        {
            var state = CreateFreshState(world);
            LordState player = state.GetPlayerLord();
            LordState enemy = FindEnemyLord(state, player.kingdomId);
            int enemySeatId = CaptivitySystem.GetHouseHoldingFiefId(state, enemy.id);
            FiefState enemySeat = state.GetFief(enemySeatId);
            TestAssert.NotNull(enemySeat, "Enemy seat fief exists");

            DynastyCharacter eHead = state.dynasty.GetHouseHead(enemy.id);
            enemy.army.isMoving = false;
            enemy.army.isAtSea = false;
            enemy.army.currentFiefId = enemySeat.fiefId;

            // Add a resident spouse and child at enemy's seat
            var spouse = new DynastyCharacter
            {
                charId = state.AllocateId(),
                firstName = "Lyra",
                houseName = enemy.houseName,
                kingdomId = enemy.kingdomId,
                originHouseLordId = enemy.id,
                gender = Gender.Female,
                age = 28,
                isAlive = true,
                spouseCharId = eHead.charId
            };
            var child = new DynastyCharacter
            {
                charId = state.AllocateId(),
                firstName = "Milo",
                houseName = enemy.houseName,
                kingdomId = enemy.kingdomId,
                originHouseLordId = enemy.id,
                gender = Gender.Male,
                age = 9,
                isAlive = true,
                fatherCharId = eHead.charId
            };
            eHead.spouseCharId = spouse.charId;
            eHead.childCharIds.Add(child.charId);
            state.dynasty.characters.Add(spouse);
            state.dynasty.characters.Add(child);
            state.dynasty.InvalidateCaches();

            var caps = CampaignBattleBridge.RollSiegeFallCaptures(state, enemySeat, player, "Enemy Keep", new Random(7), captureChanceOverride: 1.0f);
            TestAssert.True(caps.Count >= 3, $"Expected lord, spouse & child captured on siege fall, got {caps.Count}");
            TestAssert.True(CaptivitySystem.IsCharacterImprisoned(state, eHead.charId), "Defending lord captured");
            TestAssert.True(CaptivitySystem.IsCharacterImprisoned(state, spouse.charId), "Resident spouse captured");
            TestAssert.True(CaptivitySystem.IsCharacterImprisoned(state, child.charId), "Resident child captured");
        }

        private static void TestPlayerRegencyAndSuccession(CongiaWorldBlueprint world)
        {
            var state = CreateFreshState(world);
            LordState player = state.GetPlayerLord();
            LordState enemy = FindEnemyLord(state, player.kingdomId);
            DynastyCharacter pHead = state.dynasty.GetHouseHead(player.id);

            // Seed an heir so execution triggers clean succession
            var heir = new DynastyCharacter
            {
                charId = state.AllocateId(),
                firstName = "RowanHeir",
                houseName = pHead.houseName,
                kingdomId = pHead.kingdomId,
                originHouseLordId = player.id,
                gender = Gender.Male,
                age = 20,
                isAlive = true,
                isHeir = true,
                fatherCharId = pHead.charId
            };
            pHead.childCharIds.Add(heir.charId);
            state.dynasty.characters.Add(heir);
            state.dynasty.InvalidateCaches();

            TestAssert.True(CaptivitySystem.CaptureNoble(state, pHead.charId, enemy.id, "Ambush",
                PrisonerCustodyMode.Dungeon, false, -1, -1, out CaptivityRecord cap, out _), "Player captured");
            TestAssert.True(CaptivitySystem.IsPlayerImprisoned(state), "IsPlayerImprisoned true");

            // Movement and siege assault locked under Regency
            int destFief = world.fiefs.Find(f => f.id != player.army.currentFiefId).id;
            TestAssert.True(!CampaignArmySystem.OrderArmyMove(state, world, player.id, destFief, out string lockMsg), "Movement locked");
            TestAssert.True(lockMsg.Contains("Regency"), "Block reason mentions Regency");

            // Ransom loan frees player when gold is insufficient
            player.gold = 50f;
            TestAssert.True(CaptivitySystem.PayRansom(state, pHead.charId, allowLoan: true, out _), "Ransom loan succeeds");
            TestAssert.True(!CaptivitySystem.IsPlayerImprisoned(state), "Player freed by loan");
            TestAssert.True(state.dynasty.captivityDebtIous.Count >= 1, "Debt IOU loan recorded");

            // Re-capture and test Escape scaling (high intrigue vs low)
            TestAssert.True(CaptivitySystem.CaptureNoble(state, pHead.charId, enemy.id, "Second Ambush",
                PrisonerCustodyMode.HonorableCustody, false, -1, -1, out CaptivityRecord cap2, out _), "Player re-captured");
            pHead.intrigue = 15;
            bool escaped = false;
            for (int i = 0; i < 6 && !escaped; i++)
            {
                state.totalDays += CaptivitySystem.EscapeCooldownDays + 1;
                CaptivitySystem.AttemptEscape(state, pHead.charId, new Random(100 + i), out escaped, out _);
            }
            TestAssert.True(escaped, "High-intrigue escape succeeded");

            // Re-capture and Execute -> triggers normal heir succession & clears Regency
            TestAssert.True(CaptivitySystem.CaptureNoble(state, pHead.charId, enemy.id, "Final Battle",
                PrisonerCustodyMode.Dungeon, false, -1, -1, out _, out _), "Player captured third time");
            TestAssert.True(CaptivitySystem.ExecutePrisoner(state, enemy.id, pHead.charId, new Random(12), out _), "Player executed");
            TestAssert.True(!CaptivitySystem.IsPlayerImprisoned(state), "Regency cleared after heir succession");
            TestAssert.Equal(heir.charId, state.dynasty.GetHouseHead(player.id).charId, "Heir succeeded executed player");
            TestAssert.True(state.dynasty.bloodFeuds.Count >= 1, "Blood Feud recorded");
        }

        private static void TestCustodyModesAndCapacity(CongiaWorldBlueprint world)
        {
            var state = CreateFreshState(world);
            LordState player = state.GetPlayerLord();
            int seatId = CaptivitySystem.GetHouseHoldingFiefId(state, player.id);
            FiefState seat = state.GetFief(seatId);
            int baseCap = CaptivitySystem.GetPrisonerCapacity(state, player.id, seatId);
            int fortLv = seat.GetBuildingLevel(BuildingType.Fortifications);
            TestAssert.Equal(5 + fortLv, baseCap, "Capacity = 5 + Fortifications level");

            // Upgrade Fortifications -> capacity increases accordingly
            BuildingSlotState slot = seat.buildings.Find(b => b.buildingType == BuildingType.Fortifications);
            if (slot != null) slot.level = fortLv + 2;
            else seat.buildings.Add(new BuildingSlotState { buildingType = BuildingType.Fortifications, level = fortLv + 2 });
            TestAssert.Equal(5 + fortLv + 2, CaptivitySystem.GetPrisonerCapacity(state, player.id, seatId), "Capacity tracks Fortifications");

            LordState enemy = FindEnemyLord(state, player.kingdomId);
            DynastyCharacter eHead = state.dynasty.GetHouseHead(enemy.id);
            CaptivitySystem.CaptureNoble(state, eHead.charId, player.id, "Field", PrisonerCustodyMode.Dungeon, false, -1, -1, out CaptivityRecord rec, out _);

            float hp0 = rec.health;
            float gold0 = player.gold;
            CaptivitySystem.DailyTick(state, world, new Random(5));
            TestAssert.True(rec.health < hp0, "Dungeon drains prisoner health daily");
            TestAssert.Approx(gold0, player.gold, 0.01f, "Dungeon upkeep is free");

            CaptivitySystem.SetCustodyMode(state, player.id, eHead.charId, PrisonerCustodyMode.HonorableCustody, out _);
            float hp1 = rec.health;
            CaptivitySystem.DailyTick(state, world, new Random(6));
            TestAssert.True(rec.health > hp1, "Honorable Custody heals prisoner");
            TestAssert.Approx(gold0 - CaptivitySystem.HonorableCustodyDailyUpkeep, player.gold, 0.01f, "Honorable Custody charges daily upkeep");
        }

        private static void TestBrokeAiCounterOffers(CongiaWorldBlueprint world)
        {
            var state = CreateFreshState(world);
            LordState player = state.GetPlayerLord();
            LordState enemy = FindEnemyLord(state, player.kingdomId);
            DynastyCharacter pHead = state.dynasty.GetHouseHead(player.id);
            DynastyCharacter eHead = state.dynasty.GetHouseHead(enemy.id);

            // Give enemy a second fief (Village) and broke treasury
            enemy.gold = 10f;
            FiefState extraFief = state.fiefs.Find(f => f.ownerLordId != player.id && f.tier == FiefTier.Village);
            extraFief.ownerLordId = enemy.id;
            extraFief.ownerKingdomId = enemy.kingdomId;

            // Create a player kin held by enemy for swap offer
            var playerKin = new DynastyCharacter
            {
                charId = state.AllocateId(),
                firstName = "SwapKin",
                houseName = player.houseName,
                kingdomId = player.kingdomId,
                originHouseLordId = player.id,
                gender = Gender.Male,
                age = 22,
                isAlive = true
            };
            state.dynasty.characters.Add(playerKin);
            state.dynasty.InvalidateCaches();

            CaptivitySystem.CaptureNoble(state, eHead.charId, player.id, "Field", PrisonerCustodyMode.HonorableCustody, false, -1, -1, out _, out _);
            CaptivitySystem.CaptureNoble(state, playerKin.charId, enemy.id, "Skirmish", PrisonerCustodyMode.HonorableCustody, false, -1, -1, out _, out _);

            RansomOfferEvaluation eval = CaptivitySystem.BuildRansomOptions(state, eHead.charId);
            TestAssert.True(!eval.canPayFullGold, "Broke AI cannot pay full uncia ransom");
            TestAssert.True(eval.counterOffers.Exists(o => o.kind == RansomCounterOfferKind.PrisonerSwap), "Offers PrisonerSwap");
            TestAssert.True(eval.counterOffers.Exists(o => o.kind == RansomCounterOfferKind.DebtIOU), "Offers DebtIOU");
            TestAssert.True(eval.counterOffers.Exists(o => o.kind == RansomCounterOfferKind.TariffWaiver), "Offers TariffWaiver");

            // Test Swap
            var swapOpt = eval.counterOffers.Find(o => o.kind == RansomCounterOfferKind.PrisonerSwap);
            TestAssert.True(CaptivitySystem.AcceptRansomCounterOffer(state, eHead.charId, swapOpt, out _), "Swap succeeds");
            TestAssert.True(!CaptivitySystem.IsCharacterImprisoned(state, eHead.charId), "Enemy freed by swap");
            TestAssert.True(!CaptivitySystem.IsCharacterImprisoned(state, playerKin.charId), "Kin freed by swap");

            // Re-capture enemy ruler/heir and test Minor Fief Cession
            eHead.isHeir = true;
            CaptivitySystem.CaptureNoble(state, eHead.charId, player.id, "Field 2", PrisonerCustodyMode.HonorableCustody, false, -1, -1, out _, out _);
            var eval2 = CaptivitySystem.BuildRansomOptions(state, eHead.charId);
            var fiefOpt = eval2.counterOffers.Find(o => o.kind == RansomCounterOfferKind.MinorFiefCession);
            TestAssert.NotNull(fiefOpt, "Offers MinorFiefCession for high-value captive");
            TestAssert.True(CaptivitySystem.AcceptRansomCounterOffer(state, eHead.charId, fiefOpt, out _), "Fief cession succeeds");
            TestAssert.Equal(player.id, state.GetFief(fiefOpt.cededFiefId).ownerLordId, "Minor fief transferred to captor");
        }

        private static void TestWarscoreAndPeaceHostageTruceBreak(CongiaWorldBlueprint world)
        {
            var state = CreateFreshState(world);
            WarState war = DiplomacyTradeSystem.FindActiveWarBetween(state, 4, 5);
            TestAssert.NotNull(war, "Day-1 war between Hazelshore (4) and Ippolitana (5)");
            float wsBase = DiplomacyTradeSystem.RecalculateWarscore(state, world, war);

            LordState player = state.GetPlayerLord();
            KingdomState k5 = state.GetKingdom(5);
            LordState k5Ruler = state.GetLord(k5.rulerLordId);
            DynastyCharacter rHead = state.dynasty.GetHouseHead(k5Ruler.id);

            var k5Heir = new DynastyCharacter
            {
                charId = state.AllocateId(),
                firstName = "SteppePrince",
                houseName = k5Ruler.houseName,
                kingdomId = 5,
                originHouseLordId = k5Ruler.id,
                gender = Gender.Male,
                age = 15,
                isAlive = true,
                isHeir = true,
                fatherCharId = rHead.charId
            };
            rHead.childCharIds.Add(k5Heir.charId);
            state.dynasty.characters.Add(k5Heir);
            state.dynasty.InvalidateCaches();

            // Holding enemy Ruler = +25% WS, Heir = +10% WS (total +35% cap)
            CaptivitySystem.CaptureNoble(state, rHead.charId, player.id, "Field", PrisonerCustodyMode.HonorableCustody, false, -1, -1, out _, out _);
            float wsRuler = DiplomacyTradeSystem.RecalculateWarscore(state, world, war);
            TestAssert.Approx(wsBase + 25f, wsRuler, 0.2f, "Holding enemy ruler grants +25% warscore");

            CaptivitySystem.CaptureNoble(state, k5Heir.charId, player.id, "Field", PrisonerCustodyMode.HonorableCustody, false, -1, -1, out _, out _);
            float wsBoth = DiplomacyTradeSystem.RecalculateWarscore(state, world, war);
            TestAssert.Approx(wsBase + 35f, wsBoth, 0.2f, "Holding ruler + heir caps at +35% warscore");

            // Peace Treaty with Demand Hostage clause
            CaptivitySystem.ReleasePrisoner(state, player.id, rHead.charId, false, out _);
            CaptivitySystem.ReleasePrisoner(state, player.id, k5Heir.charId, false, out _);
            DiplomacyTradeSystem.SetPendingPeaceCaptivityClause(state, war.warId, 4, 5, k5Heir.charId, exchangeAllWarPrisoners: true);
            var draft = new PeaceTreatyDraft { warId = war.warId, proposerKingdomId = 4, targetKingdomId = 5, truceMonths = 12 };
            TestAssert.Approx(12f, DiplomacyTradeSystem.ComputePeaceTreatyCost(state, world, draft), 0.1f, "Hostage clause costs 12 WS");

            TestAssert.True(DiplomacyTradeSystem.ExecutePeaceTreaty(state, world, draft, null, out _, out string pMsg), pMsg);
            CaptivityRecord ward = CaptivitySystem.GetActiveCaptivityForChar(state, k5Heir.charId);
            TestAssert.NotNull(ward, "Hostage ward placed in custody on peace");
            TestAssert.True(ward.isHostageWard && ward.custodyMode == PrisonerCustodyMode.HonorableCustody, "Held as Honorable ward");

            // Breaking truce early executes hostage (guaranteed with Vengeful captor) and penalizes Renown
            KingdomState k4 = state.GetKingdom(4);
            LordState k4Ruler = state.GetLord(k4.rulerLordId);
            DynastyCharacter k4Head = state.dynasty.GetHouseHead(k4Ruler.id);
            k4Head.AddTrait(CharacterTrait.Vengeful);
            float renownBefore = state.GetLord(k5.rulerLordId).renown;

            TestAssert.True(DiplomacyTradeSystem.BreakTruceAndDeclareWar(state, world, 5, 4, "Broken Peace", new Random(9), out _, out int execCount, out _), "Truce broken");
            TestAssert.Equal(1, execCount, "Hostage executed on broken truce");
            TestAssert.True(!k5Heir.isAlive, "Hostage ward died");
            TestAssert.True(state.GetLord(k5.rulerLordId).renown < renownBefore, "Oathbreaker lost Renown");
        }

        private static void TestRescuePlotAndSaveLoad(CongiaWorldBlueprint world)
        {
            var state = CreateFreshState(world);
            LordState player = state.GetPlayerLord();
            LordState enemy = FindEnemyLord(state, player.kingdomId);
            DynastyCharacter pHead = state.dynasty.GetHouseHead(player.id);
            pHead.intrigue = 12;

            var kin = new DynastyCharacter
            {
                charId = state.AllocateId(),
                firstName = "CaptiveKin",
                houseName = player.houseName,
                kingdomId = player.kingdomId,
                originHouseLordId = player.id,
                gender = Gender.Female,
                age = 24,
                isAlive = true
            };
            state.dynasty.characters.Add(kin);
            state.dynasty.InvalidateCaches();

            CaptivitySystem.CaptureNoble(state, kin.charId, enemy.id, "Border", PrisonerCustodyMode.Dungeon, false, -1, -1, out _, out _);
            TestAssert.True(IntrigueAndSecretsEngine.StartPlot(state, player.id, PlotKind.RescuePrisoner, kin.charId, -1, out IntriguePlot plot, out string msg), msg);
            TestAssert.Equal(enemy.id, plot.targetHouseLordId, "Rescue plot opposes captor house");

            // Save/Load round-trip preserves active captivity & rescue plot
            string json = CampaignSaveStore.SerializeToJson(state, prettyPrint: false);
            CampaignState loaded = CampaignSaveStore.DeserializeFromJson(json);
            TestAssert.NotNull(loaded?.dynasty, "Loaded dynasty present");
            TestAssert.True(CaptivitySystem.IsCharacterImprisoned(loaded, kin.charId), "Captivity preserved across Save/Load");
            TestAssert.Equal(1, loaded.dynasty.plots.FindAll(p => p.kind == PlotKind.RescuePrisoner && p.isActive).Count, "Rescue plot preserved");

            // Execute rescue plot -> frees captive
            TestAssert.True(IntrigueAndSecretsEngine.ExecutePlot(loaded, world, player.id, plot.plotId, new Random(1), out _, forceSuccess: true), "Rescue plot executed");
            TestAssert.True(!CaptivitySystem.IsCharacterImprisoned(loaded, kin.charId), "Captive freed by Rescue plot");
        }
    }
}
