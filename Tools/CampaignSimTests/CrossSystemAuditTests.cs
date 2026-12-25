using System;
using System.Collections.Generic;
using WarGame;
using WarGame.Campaign;
using Random = System.Random;

namespace CampaignSimTests
{
    internal static class CrossSystemAuditTests
    {
        public static void Register(Action<string, Action> run, Func<CongiaWorldBlueprint> getWorld)
        {
            run("Audit_UnavailabilityAndRoleCleanup", () => TestUnavailabilityAndRoleCleanup(getWorld()));
            run("Audit_OttermarchElectionPreservesHouseAssets", () => TestOttermarchElectionPreservesHouseAssets(getWorld()));
            run("Audit_BattleContextKindAndRogueXpCaps", () => TestBattleContextKindAndRogueXpCaps(getWorld()));
            run("Audit_AdditiveCombatAndIntrigueCaps", () => TestAdditiveCombatAndIntrigueCaps(getWorld()));
            run("Audit_ArbitrageInflationAndContraband", () => TestArbitrageInflationAndContraband(getWorld()));
            run("Audit_SpyCaptivityMidwiferyAndLedger", () => TestSpyCaptivityMidwiferyAndLedger(getWorld()));
            run("Audit_TwoPhaseSaveLoadAndPruning", () => TestTwoPhaseSaveLoadAndPruning(getWorld()));
        }

        private static CampaignState CreateFreshState(CongiaWorldBlueprint world, int kingdomId = 4, int seed = 9091)
        {
            int fId = CampaignWorldInitializer.SuggestStartingFief(world, kingdomId);
            CampaignState st = CampaignWorldInitializer.CreateNewCampaign(world, kingdomId, fId, "Aurelia", "House Audit", "#8A2B2B", seed);
            DynastySystem.EnsureInitialized(st);
            HouseCouncilAndManorEngine.EnsureManorsInitialized(st);
            UniversityPatronageEngine.EnsureInitialized(st);
            EconomySystem.EnsureInitialized(st, world);
            CampaignIntelEngine.EnsureInitialized(st, world);
            return st;
        }

        private static LordState FindOtherLord(CampaignState state, int excludeLordId, int otherKingdomId = -1)
        {
            for (int i = 0; i < state.lords.Count; i++)
            {
                LordState l = state.lords[i];
                if (l == null || l.id == excludeLordId) continue;
                if (otherKingdomId > 0 && l.kingdomId != otherKingdomId) continue;
                if (state.dynasty.GetHouseHead(l.id) != null) return l;
            }
            return null;
        }

        private static void TestUnavailabilityAndRoleCleanup(CongiaWorldBlueprint world)
        {
            var state = CreateFreshState(world);
            LordState player = state.GetPlayerLord();
            player.gold = 5000f;
            DynastyCharacter head = state.dynasty.GetHouseHead(player.id);
            TestAssert.NotNull(head, "Player head exists");

            // Give head a female spouse/companion to test Late-Trimester pregnancy confinement
            var captiveMother = new DynastyCharacter
            {
                charId = state.AllocateId(),
                firstName = "Lyra",
                houseName = player.houseName,
                gender = Gender.Female,
                age = 26,
                isAlive = true,
                originHouseLordId = player.id,
                kingdomId = player.kingdomId,
                career = ChildCareer.Scientist,
                isWarCompanion = true
            };
            state.dynasty.characters.Add(captiveMother);
            state.dynasty.InvalidateCaches();

            var preg = new PregnancyRecord
            {
                pregnancyId = state.AllocateId(),
                motherCharId = captiveMother.charId,
                trueFatherCharId = head.charId,
                status = PregnancyStatus.LateTrimester,
                daysElapsed = 200,
                gestationDays = 270
            };
            if (state.dynasty.pregnancies == null) state.dynasty.pregnancies = new List<PregnancyRecord>();
            state.dynasty.pregnancies.Add(preg);

            // Late-trimester blocks availability & tournament entry
            TestAssert.True(DynastySystem.IsCharacterUnavailable(state, captiveMother.charId, out string pReason),
                "Late-trimester character must be unavailable");
            TestAssert.True(pReason.Contains("late-trimester"), "Reason mentions late-trimester");

            TournamentState t = TournamentEngine.SpawnTournament(state, world, state.GetKingdom(player.kingdomId), TournamentFlavor.FeudalJoust, new Random(1));
            TestAssert.True(!TournamentEngine.EnterTournament(state, t.tournamentId, captiveMother.charId, new Random(1), out _),
                "Late-trimester must block tournament entry");

            // Pregnant captive dungeon drain paused
            LordState captor = FindOtherLord(state, player.id);
            TestAssert.NotNull(captor, "Captor lord exists");
            captor.gold = 0f; // broke captor -> stays in Dungeon
            TestAssert.True(CaptivitySystem.CaptureNoble(state, captiveMother.charId, captor.id, "Field",
                PrisonerCustodyMode.Dungeon, false, -1, -1, out CaptivityRecord capRec, out _), "Capture succeeds");
            float healthBefore = capRec.health;
            CaptivitySystem.DailyTick(state, world, new Random(2));
            TestAssert.Approx(healthBefore, capRec.health, 0.01f, "Pregnant captive dungeon drain must pause");

            // ClearCharacterActiveRoles strips companion, council, faculty & tournament brackets
            var actor = new DynastyCharacter
            {
                charId = state.AllocateId(),
                firstName = "Marcus",
                houseName = player.houseName,
                gender = Gender.Male,
                age = 24,
                isAlive = true,
                originHouseLordId = player.id,
                kingdomId = player.kingdomId,
                career = ChildCareer.Scientist,
                isWarCompanion = true
            };
            state.dynasty.characters.Add(actor);
            state.dynasty.InvalidateCaches();

            // Put actor in university faculty (if player owns or controls a uni)
            UniversityState uni = state.dynasty.universities[0];
            uni.stakes.Clear();
            uni.stakes.Add(new UniversityStakeEntry { lordId = player.id, percent = 100 });
            bool facOk = UniversityPatronageEngine.AppointDynastyFaculty(state, player.id, uni.universityId, actor.charId, FacultyRole.Dean, out _);
            TestAssert.True(facOk, "Actor appointed Dean");

            // Put actor on council
            HouseManorState manor = HouseCouncilAndManorEngine.GetOrCreateManor(state, player.id);
            manor.councilMemberCharIds.Add(actor.charId);
            actor.isCouncilMember = true;
            actor.councilHouseLordId = player.id;

            // Put actor in active tournament
            TournamentState t2 = TournamentEngine.SpawnTournament(state, world, state.GetKingdom(player.kingdomId), TournamentFlavor.FeudalJoust, new Random(3));
            TestAssert.True(TournamentEngine.EnterTournament(state, t2.tournamentId, actor.charId, new Random(3), out _),
                "Actor enters tournament");

            DynastySystem.ClearCharacterActiveRoles(state, actor.charId);
            TestAssert.True(!actor.isWarCompanion, "War companion cleared");
            TestAssert.True(!actor.isCouncilMember, "Council membership cleared");
            TestAssert.True(!UniversityPatronageEngine.IsCharacterOnFaculty(state, actor.charId, out _, out _),
                "University Dean chair cleared");
            TestAssert.True(t2.enteredCharId != actor.charId && !t2.playerEntered, "Tournament bracket cleared");

            // Imprisoned player blocked from Ball & Duel
            TestAssert.True(CaptivitySystem.CaptureNoble(state, head.charId, captor.id, "Field",
                PrisonerCustodyMode.Dungeon, false, -1, -1, out _, out _), "Player captured");
            TestAssert.True(DynastySystem.IsCharacterUnavailable(state, head.charId, includeWounded: false),
                "Imprisoned player unavailable even without wounded check");
            TestAssert.True(!BallAndEventEngine.HostBall(state, player.id, new List<int>(), null, new Random(4), out _, out _),
                "Imprisoned player blocked from hosting Court Ball");

            // Manor Dungeon wing increases prisoner capacity cleanly (fallback 5 + fortLv when dungeonLevel == 0)
            int baseCap = CaptivitySystem.GetPrisonerCapacity(state, player.id);
            manor.dungeonLevel = 2;
            int upgradedCap = CaptivitySystem.GetPrisonerCapacity(state, player.id);
            TestAssert.Equal(baseCap + 4, upgradedCap, "Manor dungeonLevel=2 adds +4 prisoner capacity");
        }

        private static void TestOttermarchElectionPreservesHouseAssets(CongiaWorldBlueprint world)
        {
            // Find Ottermarch kingdom id (or fall back to kingdom 1)
            int ottermarchId = 1;
            for (int i = 0; i < world.kingdoms.Count; i++)
            {
                if (world.kingdoms[i].name != null && world.kingdoms[i].name.Contains("Ottermarch"))
                { ottermarchId = world.kingdoms[i].id; break; }
            }

            var state = CreateFreshState(world, ottermarchId, seed: 2222);
            KingdomState k = state.GetKingdom(ottermarchId);
            LordState player = state.GetPlayerLord();
            LordState rival = FindOtherLord(state, player.id, ottermarchId) ?? FindOtherLord(state, player.id);
            TestAssert.NotNull(k, "Kingdom exists");
            TestAssert.NotNull(rival, "Rival exists");

            // Player owns Manor upgrade, Founded University, Council seat, and Hostage Ward
            HouseManorState manor = HouseCouncilAndManorEngine.GetOrCreateManor(state, player.id);
            manor.libraryLevel = 3;
            manor.dungeonLevel = 2;
            var councilNpc = new DynastyCharacter
            {
                charId = state.AllocateId(),
                firstName = "Vesper",
                gender = Gender.Male,
                age = 35,
                isAlive = true,
                originHouseLordId = player.id,
                kingdomId = player.kingdomId,
                isCouncilMember = true,
                councilHouseLordId = player.id
            };
            state.dynasty.characters.Add(councilNpc);
            manor.councilMemberCharIds.Add(councilNpc.charId);

            FiefState pFief = state.GetFiefsOwnedByLord(player.id)[0];
            player.gold = 20000f;
            var foundedUni = new UniversityState
            {
                universityId = state.AllocateId(),
                name = "House Audit Academy",
                kind = UniversityKind.PlayerFounded,
                fiefId = pFief.fiefId,
                founderLordId = player.id,
                prestigeTier = 2
            };
            foundedUni.stakes.Add(new UniversityStakeEntry { lordId = player.id, percent = 100 });
            state.dynasty.universities.Add(foundedUni);

            var hostage = new DynastyCharacter
            {
                charId = state.AllocateId(),
                firstName = "Tiber",
                gender = Gender.Male,
                age = 19,
                isAlive = true,
                originHouseLordId = rival.id,
                kingdomId = rival.kingdomId
            };
            state.dynasty.characters.Add(hostage);
            state.dynasty.InvalidateCaches();
            TestAssert.True(CaptivitySystem.CaptureNoble(state, hostage.charId, player.id, "Treaty",
                PrisonerCustodyMode.HonorableCustody, true, rival.kingdomId, state.totalDays + 180, out CaptivityRecord hRec, out _),
                "Hostage captured into Honorable Custody");

            // Simulate losing Ottermarch Doge election: kingdom.rulerLordId switches to rival
            k.rulerLordId = rival.id;
            player.isRuler = false;
            rival.isRuler = true;

            // Verify all HouseId-owned assets remain bound to player.id
            HouseManorState afterManor = state.dynasty.GetManor(player.id);
            TestAssert.Equal(3, afterManor.libraryLevel, "Manor library preserved after election loss");
            TestAssert.Equal(2, afterManor.dungeonLevel, "Manor dungeon preserved after election loss");
            TestAssert.True(afterManor.councilMemberCharIds.Contains(councilNpc.charId), "Council member preserved");
            TestAssert.Equal(player.id, UniversityPatronageEngine.GetPrimaryOwnerLordId(foundedUni),
                "Founded university ownership stays bound to HouseId");
            TestAssert.Equal(player.id, hRec.captorHouseLordId, "Hostage ward stays bound to HouseId");
        }

        private static void TestBattleContextKindAndRogueXpCaps(CongiaWorldBlueprint world)
        {
            var state = CreateFreshState(world);
            LordState player = state.GetPlayerLord();
            LordState enemy = FindOtherLord(state, player.id);

            // RivalDuel & BanditSkirmish block captures and warscore
            var duelCtx = new CampaignBattleContext
            {
                encounterId = 101,
                kind = EncounterKind.ClanDuel,
                contextKind = BattleContextKind.RivalDuel,
                isNonLethalFirstBloodDuel = true,
                playerCommanderCharId = state.dynasty.GetHouseHead(player.id).charId,
                enemyCommanderCharId = state.dynasty.GetHouseHead(enemy.id).charId
            };
            TestAssert.True(!duelCtx.IsFormalWarBattle, "RivalDuel is not a formal war battle");

            var banditCtx = new CampaignBattleContext
            {
                encounterId = 102,
                kind = EncounterKind.FieldBattle,
                contextKind = BattleContextKind.BanditSkirmish,
                playerCommanderCharId = state.dynasty.GetHouseHead(player.id).charId,
                enemyCommanderCharId = state.dynasty.GetHouseHead(enemy.id).charId
            };
            TestAssert.True(!banditCtx.IsFormalWarBattle, "BanditSkirmish is not a formal war battle");
            var fakeRes = new CampaignBattleResult { playerWon = true, warscoreDelta = 10f };
            var caps = CampaignBattleBridge.ApplyBattleCaptures(state, world, banditCtx, fakeRes, player, enemy, "Bandit Fight", new Random(1));
            TestAssert.Equal(0, caps.Count, "BanditSkirmish must block noble captures");

            // Bandit XP capped at Regular & zero Battle Honors
            CampaignSquadEntry sq = player.army.squads[0];
            RegimentRecord reg = RegimentEngine.EnsureRegiment(state, world, player, sq);
            reg.xp = 200f;
            reg.rank = VeterancyRank.Regular;
            var entries = new List<CampaignSquadEntry> { sq };
            var startHp = new List<float> { 1f };
            var endHp = new List<float> { 0.7f };
            var perfs = new List<SquadBattlePerformance> { new SquadBattlePerformance { regimentId = reg.regimentId, kills = 5, damageDealt = 400f } };
            RegimentEngine.ProcessBattleSideOutcomes(state, world, player, entries, startHp, endHp, perfs,
                sideWon: true, isLiveBattle: true, EncounterKind.FieldBattle, "Road Bandits", "Road",
                null, true, false, new RegimentBattleSummary(), BattleContextKind.BanditSkirmish, enemySquadCount: 3);

            TestAssert.Equal(VeterancyRank.Regular, reg.rank, "Bandit skirmish must cap rank at Regular");
            TestAssert.True(reg.xp <= RegimentEngine.RegularRankXpCap, "Bandit XP capped below Seasoned");
            TestAssert.Equal(0, reg.honors.Count, "Bandit skirmish must grant zero Battle Honors");

            // Large Deserter company (6+ squads) CAN advance beyond Regular and earn Battle Honors
            RegimentEngine.ProcessBattleSideOutcomes(state, world, player, entries, startHp, endHp, perfs,
                sideWon: true, isLiveBattle: true, EncounterKind.FieldBattle, "Grand Deserters", "Plains",
                null, true, false, new RegimentBattleSummary(), BattleContextKind.DeserterSkirmish, enemySquadCount: 7);
            TestAssert.True(reg.rank >= VeterancyRank.Seasoned, "7-squad Deserter battle advances past Regular");
            TestAssert.True(reg.honors.Count >= 1, "7-squad Deserter battle can grant Battle Honor");

            // Press-ganged Deserters start with reduced max org (-0.20f)
            RogueWorldState rogues = RogueStateRegistry.GetOrCreate(state);
            player.gold = 2000f;
            var offer = new DeserterRecruitOffer
            {
                bandId = 1,
                hireCostUncia = 50,
                moralePenalty = 8,
                xpToClearPenalty = 100f,
                offeredSquads = new List<CampaignSquadEntry>
                {
                    new CampaignSquadEntry
                    {
                        loadout = EquipmentDatabase.CreateDefaultLoadout(UnitType.Infantry, "Deserters"),
                        hpRatio = 0.8f
                    }
                }
            };
            int beforeSq = player.army.squads.Count;
            rogues.lastSummary = new RoguePostBattleSummary { deserterOffer = offer };
            TestAssert.True(RogueBandEngine.TryHireDefeatedDeserters(state, out _), "Deserters hired");
            TestAssert.Equal(beforeSq + 1, player.army.squads.Count, "Deserter squad added");
            TestAssert.True(player.army.squads[beforeSq].orgBonusPct < -0.10f, "Press-ganged deserters start with reduced max org");
            RogueBandEngine.AwardCombatXpToDeserters(state, 120f);
            TestAssert.Approx(0f, player.army.squads[beforeSq].orgBonusPct, 0.001f, "Org penalty clears once seasoned");
        }

        private static void TestAdditiveCombatAndIntrigueCaps(CongiaWorldBlueprint world)
        {
            var extremeOrigin = new SquadOriginBonuses
            {
                weaponDamageBonusPct = 0.50f,
                armorBonusPct = 0.60f,
                rangedDamageBonusPct = 0.50f
            };
            var extremeReg = new RegimentModifiers
            {
                attackBonusPct = 0.40f,
                defenseBonusPct = 0.50f,
                siegeAttackBonusPct = 0.30f,
                highlandBonusPct = 0.30f,
                flankDefensePct = 0.80f
            };
            CampaignBattleBridge.ComputeCappedCombatModifiers(
                extremeOrigin, extremeReg, martialMult: 1.40f, valorBonusPct: 0.25f, skillBonusPct: 0.35f,
                isSiege: true, isRiver: true, isHighland: true,
                out float atk, out float arm, out float dmgFloor);

            TestAssert.True(atk <= CampaignBattleBridge.MaxEffectiveCombatBonusPct + 0.0001f, "Attack bonus capped at +45%");
            TestAssert.True(arm <= CampaignBattleBridge.MaxEffectiveCombatBonusPct + 0.0001f, "Armor bonus capped at +45%");
            TestAssert.True(dmgFloor >= CampaignBattleBridge.MinIncomingDamageMult - 0.0001f, "Incoming damage floor >= 15%");

            // Intrigue plot stacking cap <= 90%
            var state = CreateFreshState(world);
            DynastyCharacter head = state.dynasty.GetHouseHead(state.playerLordId);
            head.intrigue = 15;
            var plot = new IntriguePlot
            {
                plotId = 1,
                kind = PlotKind.RescuePrisoner,
                plotterCharId = head.charId,
                plotterHouseLordId = state.playerLordId,
                progress = 100f,
                secrecy = 100f,
                spySuccessBoost = 0.45f,
                isActive = true
            };
            float chance = IntrigueAndSecretsEngine.ComputePlotSuccessChance(state, plot);
            TestAssert.True(chance <= 0.9001f, $"Intrigue plot chance must cap at <= 90% (got {chance:0.00})");
        }

        private static void TestArbitrageInflationAndContraband(CongiaWorldBlueprint world)
        {
            var state = CreateFreshState(world);
            LordState player = state.GetPlayerLord();

            // 1. Arbitrage strictly reads PerceivedMarketPrices (ignores un-scouted live spike)
            MarketState m0 = state.economy.markets[0];
            MarketState m1 = state.economy.markets[1];
            m0.goods[0].price = 1f;
            m0.goods[0].stock = 50f;
            m1.goods[0].price = 999f; // live price spike!

            // Ensure route exists and viewer has NO fresh snapshot of m1
            state.economy.routes.Add(new MarketRouteEdge
            {
                fromMarketId = m0.marketId, toMarketId = m1.marketId,
                kind = TradeRouteKind.Road, distance = 5f, baseCapacity = 100f
            });
            FactionIntelSnapshot sn = CampaignIntelEngine.GetIntelState(state).GetOrCreateSnapshot(player.kingdomId);
            sn.markets.RemoveAll(ms => ms.marketId == m1.marketId);

            List<ArbitrageOpportunity> perceived = MarketPricingEngine.FindTopPerceivedArbitrageOpportunities(state, world, player.kingdomId, 20);
            bool leakedSpike = perceived.Exists(o => o.sellMarketId == m1.marketId && o.sellPrice > 500f);
            TestAssert.True(!leakedSpike, "Perceived arbitrage must NOT leak live un-scouted 999u price spike");

            // 2. MonetaryInflationMultiplier scales fixed uncia costs
            float baseMult = FiscalMonetaryEngine.GetMonetaryInflationMultiplier(state, player.kingdomId);
            KingdomFiscalState kf = state.economy.GetKingdomFiscal(player.kingdomId);
            kf.moneySupplyIndex = 1.6f;
            kf.inflationRate = 0.25f;
            float inflatedMult = FiscalMonetaryEngine.GetMonetaryInflationMultiplier(state, player.kingdomId);
            TestAssert.True(inflatedMult > baseMult, "Inflation multiplier must rise with money supply & inflation");

            TournamentState tInfl = TournamentEngine.SpawnTournament(state, world, state.GetKingdom(player.kingdomId), TournamentFlavor.FeudalJoust, new Random(5));
            float baseRansom = 260f;
            DynastyCharacter noble = state.dynasty.GetHouseHead(player.id);
            float scaledRansom = CaptivitySystem.ComputeRansomPrice(state, noble);
            TestAssert.True(scaledRansom > baseRansom, "Ransom scales by MonetaryInflationMultiplier");
            TestAssert.True(tInfl.prizePoolGold > 0f, "Tournament prize scaled positively");

            // 3. Contraband luxury gift suffers reduced Courtship approval
            CongiaGoodDef lux = null;
            for (int i = 0; i < world.goods.Count; i++)
            {
                if (CampaignEnumHelpers.ParseGoodCategory(world.goods[i].strategicCategory) == StrategicGoodCategory.Luxury)
                { lux = world.goods[i]; break; }
            }
            TestAssert.NotNull(lux, "Luxury good exists");
            CourtshipEngine.ComputeLuxuryGiftGains(lux, null, 1f, out float legitAff, out float legitHouse, isContraband: false);
            CourtshipEngine.ComputeLuxuryGiftGains(lux, null, 1f, out float contraAff, out float contraHouse, isContraband: true);
            TestAssert.True(contraHouse < legitHouse && contraAff < legitAff, "Contraband gift must give reduced approval & affection");
        }

        private static void TestSpyCaptivityMidwiferyAndLedger(CongiaWorldBlueprint world)
        {
            var state = CreateFreshState(world);
            LordState player = state.GetPlayerLord();
            LordState rival = FindOtherLord(state, player.id);
            if (rival.kingdomId == player.kingdomId)
                rival = state.lords.Find(l => l != null && l.kingdomId != player.kingdomId);
            TestAssert.NotNull(rival, "Foreign rival exists");

            DynastyCharacter captive = new DynastyCharacter
            {
                charId = state.AllocateId(),
                firstName = "Cael",
                gender = Gender.Male,
                age = 22,
                isAlive = true,
                originHouseLordId = player.id,
                kingdomId = player.kingdomId
            };
            state.dynasty.characters.Add(captive);
            state.dynasty.InvalidateCaches();
            TestAssert.True(CaptivitySystem.CaptureNoble(state, captive.charId, rival.id, "Field",
                PrisonerCustodyMode.Dungeon, false, -1, -1, out CaptivityRecord capRec, out _), "Family member captured");

            // Spy Network at 55+ reveals captive location & boosts RescuePrisoner plot targeting captor kingdom
            player.gold = 1000f;
            TestAssert.True(SpyNetworkEngine.DeployNetwork(state, player.id, rival.kingdomId, out SpyNetworkState net, out _), "Spy deployed");
            net.strength = 60f;
            SpyNetworkEngine.DailyTick(state, world, new Random(7));
            TestAssert.True(CaptivitySystem.IsCaptiveLocationKnown(state, player.kingdomId, capRec),
                "Spy Network 55+ must reveal exact captive holding fief");

            TestAssert.True(IntrigueAndSecretsEngine.StartPlot(state, player.id, PlotKind.RescuePrisoner, captive.charId, -1, out IntriguePlot rPlot, out _),
                "Rescue plot started");
            TestAssert.True(SpyNetworkEngine.ExecuteBoostIntriguePlot(state, player.kingdomId, rival.kingdomId, -1, out _),
                "Spy Boost Intrigue Plot must match RescuePrisoner against captor kingdom");
            TestAssert.True(rPlot.spySuccessBoost > 0f, "Rescue plot received spy boost");

            // Sanitary Midwifery (-60% pregnancy risk) & Codified Diplomatic Precedence (+8 approval)
            state.dynasty.houseResearchUnlocks.Add(new CompletedResearchRecord
            {
                sponsorLordId = player.id,
                effectKey = "med_midwifery_codex",
                title = "Sanitary Midwifery"
            });
            state.dynasty.houseResearchUnlocks.Add(new CompletedResearchRecord
            {
                sponsorLordId = player.id,
                effectKey = "law_diplomatic_precedence",
                title = "Codified Diplomatic Precedence"
            });
            UniversityBonusSummary uniBonus = UniversityPatronageEngine.GetHouseBonuses(state, player.id);
            TestAssert.Approx(0.40f, uniBonus.pregnancyRiskMult, 0.01f, "Sanitary Midwifery sets pregnancyRiskMult to 0.40 (-60%)");
            TestAssert.Approx(8f, uniBonus.courtshipHouseApprovalBonus, 0.01f, "Codified Diplomatic Precedence adds +8 approval");

            // Grand Ledger telemetry buckets
            CampaignStatsTracker.RecordRansomIncome(state, 200f, "Ransom test");
            CampaignStatsTracker.RecordTournamentPrize(state, 350f, "Tourney win");
            CampaignStatsTracker.RecordBanditBounty(state, 120f, clearedBand: true);
            CampaignStatsTracker.RecordUniversityTuition(state, 180f, "Tuition");
            CampaignStatsTracker.RecordUniversityGrant(state, 500f, "Grant");
            CampaignStatsTracker.RecordVeteranPromotion(state, "Promo");
            CampaignStatsTracker.RecordFallenRegiment(state, "Fallen");
            CampaignStatsData stats = CampaignStatsTracker.GetOrCreate(state);
            TestAssert.Approx(200f, stats.ransomIncome, 0.01f, "Ransom income tracked");
            TestAssert.Approx(350f, stats.tournamentPrizes, 0.01f, "Tournament prize tracked");
            TestAssert.Approx(120f, stats.banditBounties, 0.01f, "Bandit bounty tracked");
            TestAssert.Equal(1, stats.banditsCleared, "Bandits cleared tracked");
            TestAssert.Approx(180f, stats.universityTuition, 0.01f, "Tuition tracked");
            TestAssert.Approx(500f, stats.universityGrants, 0.01f, "Grant tracked");
            TestAssert.Equal(1, stats.veteranPromotions, "Veteran promotion tracked");
            TestAssert.Equal(1, stats.fallenRegiments, "Fallen regiment tracked");
        }

        private static void TestTwoPhaseSaveLoadAndPruning(CongiaWorldBlueprint world)
        {
            var state = CreateFreshState(world);
            LordState player = state.GetPlayerLord();

            // Overflow DramaLog past MaxDramaLogEntries (200)
            for (int i = 0; i < 250; i++)
                state.dynasty.dramaLog.Add(new DramaEventEntry { eventId = i + 1, headline = $"Log {i}" });

            // Add dead low-born NPC (should be pruned) and dead Dean + Fallen Regiment (must survive!)
            var deadLowBorn = new DynastyCharacter
            {
                charId = state.AllocateId(),
                firstName = "Nobody",
                isAlive = false,
                isLocalNotable = true,
                lordId = -1,
                isHeir = false
            };
            var deadDean = new DynastyCharacter
            {
                charId = state.AllocateId(),
                firstName = "OldDean",
                isAlive = false,
                isLocalNotable = true,
                lordId = -1
            };
            state.dynasty.characters.Add(deadLowBorn);
            state.dynasty.characters.Add(deadDean);
            state.dynasty.universities[0].faculty.Add(new FacultyAppointment
            {
                role = FacultyRole.Dean,
                charId = deadDean.charId,
                isDynastyMember = true,
                externalName = "OldDean"
            });

            RegimentArchive arc = RegimentEngine.GetOrCreateArchive(state);
            arc.fallenRegiments.Add(new FallenRegimentRecord { regimentId = 999, name = "Iron Guard", fellYear = state.year });

            // Add dangling ghost marker & captive referencing non-existent IDs
            FactionIntelSnapshot sn = CampaignIntelEngine.GetIntelState(state).GetOrCreateSnapshot(player.kingdomId);
            sn.ghostMarkers.Add(new ArmyGhostMarker { lordId = 999999, lastSeenDay = state.totalDays });
            state.dynasty.captives.Add(new CaptivityRecord { recordId = 777, captiveCharId = 888888, isActive = true });

            // Record stats to test side-car round-trip
            CampaignStatsTracker.RecordBanditBounty(state, 275f, clearedBand: true);

            string json = CampaignSaveStore.SerializeToJson(state, prettyPrint: false);
            CampaignState loaded = CampaignSaveStore.DeserializeFromJson(json);
            TestAssert.NotNull(loaded, "Save/Load returned non-null state");

            TestAssert.True(loaded.dynasty.dramaLog.Count <= DynastyState.MaxDramaLogEntries, "DramaLog capped after load");
            TestAssert.True(loaded.dynasty.GetCharacter(deadLowBorn.charId) == null, "Unreferenced dead low-born NPC pruned");
            TestAssert.True(!loaded.dynasty.captives.Find(c => c.recordId == 777).isActive, "Dangling captive deactivated in Phase 2");
            FactionIntelSnapshot loadedSn = CampaignIntelEngine.GetIntelState(loaded).GetSnapshot(player.kingdomId);
            TestAssert.True(!loadedSn.ghostMarkers.Exists(g => g.lordId == 999999), "Dangling ghost marker pruned in Phase 2");
            RegimentArchive loadedArc = RegimentEngine.GetOrCreateArchive(loaded);
            TestAssert.True(loadedArc.fallenRegiments.Exists(f => f.regimentId == 999), "Fallen Regiment preserved across Save/Load");
            TestAssert.Approx(275f, CampaignStatsTracker.GetOrCreate(loaded).banditBounties, 0.01f, "CampaignStatsTracker round-tripped");
        }
    }
}
