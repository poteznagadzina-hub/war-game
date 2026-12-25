using System;
using System.Collections.Generic;
using WarGame;
using WarGame.Campaign;

namespace CampaignSimTests
{
    internal static class HouseCouncilManorTests
    {
        public static void Register(Action<string, Action> run, Func<CongiaWorldBlueprint> getWorld)
        {
            run("HouseManor_DedicatedQueueAndSimultaneousMunicipalBuild", () => TestDedicatedQueueAndSimultaneousBuild(getWorld()));
            run("HouseManor_SeatOccupationSackDamageAndRelocate", () => TestOccupationSackAndRelocation(getWorld()));
            run("HouseManor_LibraryBoostsTrainingYouthEduAndWorkQuality", () => TestLibraryBonuses(getWorld()));
            run("HouseManor_BanquetHallGatesBallsAndUnlocksBallets", () => TestBanquetHallAndBallets(getWorld()));
            run("HouseCouncil_UncappedMultiStatScalingAndNotablesVsChildren", () => TestUncappedMultiStatCouncil(getWorld()));
            run("HouseCouncil_StrictPresenceRulesUniversitySuccessionMarriageAndWar", () => TestPresenceRules(getWorld()));
            run("HouseCouncil_MonthlyNotableStipendsAndUnpaidResignation", () => TestNotableStipendsAndResignation(getWorld()));
            run("HouseCouncil_MonthlyAiManorsSuccessionTransferAndJsonRoundTrip", () => TestMonthlyAiTransferAndRoundTrip(getWorld()));
        }

        private static CampaignState CreateFreshState(CongiaWorldBlueprint world, int seed = 8181)
        {
            int kId = world.kingdoms[0].id;
            int fId = CampaignWorldInitializer.SuggestStartingFief(world, kId);
            return CampaignWorldInitializer.CreateNewCampaign(world, kId, fId, "Rowan", "House Aldric", "#B8860B", seed);
        }

        private static DynastyCharacter AddCourtChild(CampaignState state, DynastyCharacter parent, string name, int age, Gender gender = Gender.Male, int statAll = 4)
        {
            var child = new DynastyCharacter
            {
                charId = state.AllocateId(),
                firstName = name,
                houseName = parent.houseName,
                bannerColorHex = parent.bannerColorHex,
                kingdomId = parent.kingdomId,
                originHouseLordId = state.playerLordId,
                lordId = -1,
                gender = gender,
                age = age,
                birthYear = state.year - age,
                isAlive = true,
                fatherCharId = parent.gender == Gender.Male ? parent.charId : -1,
                motherCharId = parent.gender == Gender.Female ? parent.charId : -1,
                martial = statAll,
                stewardship = statAll,
                diplomacy = statAll,
                intrigue = statAll,
                valor = statAll,
                education = 30f,
                beauty = 60f
            };
            parent.childCharIds.Add(child.charId);
            state.dynasty.characters.Add(child);
            state.dynasty.InvalidateCaches();
            return child;
        }

        private static void TestDedicatedQueueAndSimultaneousBuild(CongiaWorldBlueprint world)
        {
            CampaignState state = CreateFreshState(world);
            LordState player = state.GetPlayerLord();
            player.gold = 5000f;
            HouseManorState manor = HouseCouncilAndManorEngine.GetOrCreateManor(state, player.id);
            TestAssert.Equal(1, manor.councilRoomLevel, "Player starts with Council Room Lv 1");
            TestAssert.Equal(0, manor.libraryLevel, "Player starts with Library Lv 0");
            TestAssert.Equal(0, manor.banquetHallLevel, "Player starts with Banquet Hall Lv 0");

            // Start municipal building upgrade simultaneously on the House Seat fief
            FiefState seat = state.GetFief(manor.seatFiefId);
            int upgSlot = -1;
            BuildingType upgType = BuildingType.Granary;
            for (int i = 0; i < seat.buildings.Count; i++)
            {
                if (seat.buildings[i] != null && seat.buildings[i].level < BuildingDatabase.GetDefinition(seat.buildings[i].buildingType).MaxLevel)
                {
                    upgSlot = i;
                    upgType = seat.buildings[i].buildingType;
                    break;
                }
            }
            bool muniOk = FiefGovernanceSystem.StartOrUpgradeBuilding(
                state, world, player.id, manor.seatFiefId, upgType, upgSlot, out string muniMsg);
            TestAssert.True(muniOk, $"Municipal {upgType} upgrade should start: {muniMsg}");

            bool libStart = HouseCouncilAndManorEngine.StartManorUpgrade(state, player.id, ManorWingType.Library, out string libMsg);
            TestAssert.True(libStart, $"Manor Library upgrade must run concurrently with municipal build: {libMsg}");
            TestAssert.True(manor.hasActiveUpgrade && manor.upgradeTargetLevel == 1, "Manor upgrade queued at target Lv 1");

            // 1-wing queue blocks concurrent second manor wing
            bool secondBlocked = HouseCouncilAndManorEngine.StartManorUpgrade(state, player.id, ManorWingType.BanquetHall, out _);
            TestAssert.True(!secondBlocked, "Second manor wing must be blocked while 1-wing queue is busy");

            int days = manor.upgradeDaysRemaining;
            for (int d = 0; d < days + 1; d++)
            {
                state.AdvanceCalendarDay();
                HouseCouncilAndManorEngine.DailyTick(state, new Random(1 + d));
            }

            TestAssert.True(!manor.hasActiveUpgrade && manor.libraryLevel == 1, "Library must complete to Lv 1 after buildDays");
        }

        private static void TestOccupationSackAndRelocation(CongiaWorldBlueprint world)
        {
            CampaignState state = CreateFreshState(world);
            LordState player = state.GetPlayerLord();
            player.gold = 2000f;
            player.influence = 50f;

            HouseManorState manor = HouseCouncilAndManorEngine.GetOrCreateManor(state, player.id);
            manor.councilRoomLevel = 2;
            manor.libraryLevel = 2;

            DynastyCharacter pHead = state.dynasty.GetHouseHead(player.id);
            DynastyCharacter child1 = AddCourtChild(state, pHead, "Marcus", 20, Gender.Male, 7);
            DynastyCharacter child2 = AddCourtChild(state, pHead, "Clara", 19, Gender.Female, 6);
            TestAssert.True(HouseCouncilAndManorEngine.AppointFamilyToCouncil(state, player.id, child1.charId, out _), "Seat child1");
            TestAssert.True(HouseCouncilAndManorEngine.AppointFamilyToCouncil(state, player.id, child2.charId, out _), "Seat child2");

            HouseCouncilBonuses activeBonuses = HouseCouncilAndManorEngine.ComputeCouncilBonuses(state, player.id);
            TestAssert.True(activeBonuses.isManorActive && activeBonuses.warhostCombatPowerMult > 1f, "Active council must boost warhost combat power");

            // Occupy House Seat -> bonuses pause, upgrades pause
            FiefState seat = state.GetFief(manor.seatFiefId);
            int origKingdom = seat.ownerKingdomId;
            int enemyKingdom = origKingdom == 1 ? 2 : 1;
            seat.occupierKingdomId = enemyKingdom;

            TestAssert.True(!HouseCouncilAndManorEngine.IsManorActive(state, player.id, out _), "Occupied House Seat must deactivate manor");
            HouseCouncilBonuses paused = HouseCouncilAndManorEngine.ComputeCouncilBonuses(state, player.id);
            TestAssert.True(!paused.isManorActive && Math.Abs(paused.warhostCombatPowerMult - 1f) < 0.001f, "Paused manor yields identity bonuses");

            // Sack damage reduces wing level by 1
            int beforeSum = manor.councilRoomLevel + manor.libraryLevel + manor.banquetHallLevel;
            bool damaged = HouseCouncilAndManorEngine.ApplyManorSackDamage(state, seat.fiefId, new Random(17));
            int afterSum = manor.councilRoomLevel + manor.libraryLevel + manor.banquetHallLevel;
            TestAssert.True(damaged && afterSum == beforeSum - 1, "Plundering House Seat reduces one wing level by 1");

            // Grant a second owned fief and relocate House Seat
            FiefState otherFief = null;
            for (int i = 0; i < state.fiefs.Count; i++)
            {
                if (state.fiefs[i] != null && state.fiefs[i].fiefId != seat.fiefId && !state.fiefs[i].IsOccupied)
                {
                    otherFief = state.fiefs[i];
                    break;
                }
            }
            TestAssert.NotNull(otherFief, "Second fief exists");
            otherFief.ownerLordId = player.id;
            otherFief.ownerKingdomId = player.kingdomId;

            float preGold = player.gold;
            float preInf = player.influence;
            bool relocated = HouseCouncilAndManorEngine.RelocateHouseSeat(state, player.id, otherFief.fiefId, out string relMsg);
            TestAssert.True(relocated, $"Relocation should succeed: {relMsg}");
            TestAssert.Equal(otherFief.fiefId, manor.seatFiefId, "Seat updated to new fief");
            TestAssert.True(player.gold < preGold && player.influence < preInf, "Relocation deducts gold and influence");
            TestAssert.True(HouseCouncilAndManorEngine.IsManorActive(state, player.id, out _), "Relocated manor immediately resumes active state");
        }

        private static void TestLibraryBonuses(CongiaWorldBlueprint world)
        {
            CampaignState stateA = CreateFreshState(world, 901);
            CampaignState stateB = CreateFreshState(world, 901);

            LordState lordA = stateA.GetPlayerLord();
            LordState lordB = stateB.GetPlayerLord();
            DynastyCharacter headA = stateA.dynasty.GetHouseHead(lordA.id);
            DynastyCharacter headB = stateB.dynasty.GetHouseHead(lordB.id);

            HouseCouncilAndManorEngine.GetOrCreateManor(stateA, lordA.id).libraryLevel = 0;
            HouseCouncilAndManorEngine.GetOrCreateManor(stateB, lordB.id).libraryLevel = 6;

            DynastyCharacter youthA = AddCourtChild(stateA, headA, "Elena", 14);
            DynastyCharacter youthB = AddCourtChild(stateB, headB, "Elena", 14);
            youthA.education = 30f;
            youthB.education = 30f;
            youthA.career = ChildCareer.Scientist;
            youthB.career = ChildCareer.Scientist;

            for (int d = 0; d < 30; d++)
            {
                stateA.AdvanceCalendarDay();
                stateB.AdvanceCalendarDay();
                HouseCouncilAndManorEngine.DailyTick(stateA, new Random(1 + d));
                HouseCouncilAndManorEngine.DailyTick(stateB, new Random(1 + d));
            }

            TestAssert.True(youthB.education > youthA.education + 2.0f, "Library Lv 6 must significantly raise youth court education");

            // Check self-training XP boost & work quality boost
            TestAssert.True(UniversityAndTrainingEngine.ToggleSelfTraining(stateA, lordA.id, youthA.charId, true, TrainingTrack.Stewardship, out _), "Self train A");
            TestAssert.True(UniversityAndTrainingEngine.ToggleSelfTraining(stateB, lordB.id, youthB.charId, true, TrainingTrack.Stewardship, out _), "Self train B");
            headA.stewardship = 6;
            headB.stewardship = 6;
            float preA = youthA.attrXpStewardship;
            float preB = youthB.attrXpStewardship;
            UniversityAndTrainingEngine.DailyTick(stateA, new Random(5));
            UniversityAndTrainingEngine.DailyTick(stateB, new Random(5));
            float gainA = youthA.attrXpStewardship - preA;
            float gainB = youthB.attrXpStewardship - preB;
            TestAssert.True(gainB > gainA, "Library must increase daily training XP gain");

            youthA.education = 50f;
            youthB.education = 50f;
            PublishedWorkRecord wA = CareerAndWorksEngine.ProduceWork(stateA, youthA, new Random(42));
            PublishedWorkRecord wB = CareerAndWorksEngine.ProduceWork(stateB, youthB, new Random(42));
            TestAssert.True(wB.qualityScore >= wA.qualityScore + 15f, "Library Lv 6 (+18 work quality) must raise produced work quality");
        }

        private static void TestBanquetHallAndBallets(CongiaWorldBlueprint world)
        {
            CampaignState state = CreateFreshState(world);
            LordState player = state.GetPlayerLord();
            player.gold = 3000f;
            HouseManorState manor = HouseCouncilAndManorEngine.GetOrCreateManor(state, player.id);

            // Lv 0 blocks HostBall
            manor.banquetHallLevel = 0;
            bool lv0Hosted = BallAndEventEngine.HostBall(state, player.id, new List<int>(), "Court Banquet", new Random(3), out _, out string blockMsg);
            TestAssert.True(!lv0Hosted && blockMsg.Contains("Banquet Hall"), "Banquet Hall Lv 0 must block HostBall");

            // Collect 8 valid guest house IDs
            var guests = new List<int>();
            for (int i = 0; i < state.lords.Count && guests.Count < 8; i++)
            {
                if (state.lords[i] != null && state.lords[i].id != player.id && state.dynasty.GetHouseHead(state.lords[i].id) != null)
                    guests.Add(state.lords[i].id);
            }

            // Lv 1 allows HostBall, caps invited houses at 4, ballet locked
            manor.banquetHallLevel = 1;
            List<BallThemeDef> lv1Themes = ManorAndCouncilCatalog.GetUnlockedBallThemes(1);
            TestAssert.Equal(2, lv1Themes.Count, "Banquet Lv 1 unlocks 2 basic themes, not Ballets");

            float preRen1 = player.renown;
            bool lv1Hosted = BallAndEventEngine.HostBall(state, player.id, guests, "Grand Court Ball", new Random(3), out BallSession s1, out string m1);
            TestAssert.True(lv1Hosted, $"Lv 1 ball hosts: {m1}");
            TestAssert.Equal(4, s1.invitedHouseLordIds.Count, "Banquet Lv 1 caps invited houses at 4");
            float renGainLv1 = player.renown - preRen1;
            BallAndEventEngine.CloseBall(state);

            // Lv 9 unlocks Grand Royal Ballet & Gala, caps invited houses at 8, scales renown
            manor.banquetHallLevel = 9;
            List<BallThemeDef> lv9Themes = ManorAndCouncilCatalog.GetUnlockedBallThemes(9);
            TestAssert.Equal(5, lv9Themes.Count, "Banquet Lv 9 unlocks all 5 themes including Ballets");

            float preRen9 = player.renown;
            bool lv9Hosted = BallAndEventEngine.HostBall(state, player.id, guests, "Grand Royal Ballet & Gala", new Random(3), out BallSession s9, out string m9);
            TestAssert.True(lv9Hosted, $"Lv 9 Royal Ballet hosts: {m9}");
            TestAssert.Equal(Math.Min(8, guests.Count), s9.invitedHouseLordIds.Count, "Banquet Lv 9 scales guest cap up to 8");
            float renGainLv9 = player.renown - preRen9;
            TestAssert.True(renGainLv9 > renGainLv1 * 1.5f, "Grand Royal Ballet at Lv 9 yields significantly higher renown than Lv 1");
        }

        private static void TestUncappedMultiStatCouncil(CongiaWorldBlueprint world)
        {
            CampaignState state = CreateFreshState(world);
            LordState player = state.GetPlayerLord();
            player.gold = 3000f;
            HouseManorState manor = HouseCouncilAndManorEngine.GetOrCreateManor(state, player.id);

            // Hire 1 notable at Lv 1 (average stats 3..5)
            TestAssert.True(manor.notablePool.Count == 4, "Player starts with 4 notable candidates");
            LocalNotableCandidate cand = manor.notablePool[0];
            TestAssert.True(HouseCouncilAndManorEngine.HireLocalNotableToCouncil(state, player.id, cand.candidateId, out _), "Hire 1st notable");
            HouseCouncilBonuses notableOnly = HouseCouncilAndManorEngine.ComputeCouncilBonuses(state, player.id);

            // Seat 1 highly trained adult child (all stats 9, edu 90, Magister) in seat 2
            manor.councilRoomLevel = 10;
            DynastyCharacter pHead = state.dynasty.GetHouseHead(player.id);
            DynastyCharacter prodigy = AddCourtChild(state, pHead, "Victoria", 21, Gender.Female, statAll: 9);
            prodigy.education = 90f;
            prodigy.degree = EducationDegree.Magister;

            // Compare isolated notable vs isolated prodigy
            int notableCharId = manor.councilMemberCharIds[0];
            HouseCouncilAndManorEngine.DismissCouncilMember(state, player.id, notableCharId);
            TestAssert.True(HouseCouncilAndManorEngine.AppointFamilyToCouncil(state, player.id, prodigy.charId, out _), "Seat prodigy");
            HouseCouncilBonuses prodigyOnly = HouseCouncilAndManorEngine.ComputeCouncilBonuses(state, player.id);

            TestAssert.True(prodigyOnly.martialPts > notableOnly.martialPts, "Trained child gives higher martial pts than average notable");
            TestAssert.True(prodigyOnly.stewardshipPts > notableOnly.stewardshipPts, "Trained child gives higher stewardship pts");
            TestAssert.True(prodigyOnly.diplomacyPts > notableOnly.diplomacyPts, "Trained child gives higher diplomacy pts");
            TestAssert.True(prodigyOnly.intriguePts > notableOnly.intriguePts, "Trained child gives higher intrigue pts");
            TestAssert.True(prodigyOnly.valorPts > notableOnly.valorPts, "Trained child gives higher valor pts");
            TestAssert.True(prodigyOnly.scholarshipPts > notableOnly.scholarshipPts, "Trained child gives higher scholarship pts");

            // Check uncapped multi-member stacking across 10 seats
            TestAssert.True(HouseCouncilAndManorEngine.AppointFamilyToCouncil(state, player.id, notableCharId, out _), "Re-seat notable");
            for (int i = 0; i < 8; i++)
            {
                DynastyCharacter extra = AddCourtChild(state, pHead, $"Councilor{i}", 18 + (i % 5), Gender.Male, statAll: 8);
                TestAssert.True(HouseCouncilAndManorEngine.AppointFamilyToCouncil(state, player.id, extra.charId, out _), $"Fill seat {i + 3}/10");
            }
            DynastyCharacter overflow = AddCourtChild(state, pHead, "Overflow", 18, Gender.Male, statAll: 7);
            TestAssert.True(!HouseCouncilAndManorEngine.AppointFamilyToCouncil(state, player.id, overflow.charId, out _), "11th member rejected at CR Lv 10");

            HouseCouncilBonuses full10 = HouseCouncilAndManorEngine.ComputeCouncilBonuses(state, player.id);
            TestAssert.Equal(10, full10.seatedCount, "All 10 seats counted");
            TestAssert.True(full10.martialPts > prodigyOnly.martialPts * 4f, "All 10 members stack without diminishing caps");
        }

        private static void TestPresenceRules(CongiaWorldBlueprint world)
        {
            CampaignState state = CreateFreshState(world);
            LordState player = state.GetPlayerLord();
            player.gold = 3000f;
            HouseManorState manor = HouseCouncilAndManorEngine.GetOrCreateManor(state, player.id);
            manor.councilRoomLevel = 5;

            DynastyCharacter pHead = state.dynasty.GetHouseHead(player.id);
            // House Head cannot sit
            TestAssert.True(!HouseCouncilAndManorEngine.AppointFamilyToCouncil(state, player.id, pHead.charId, out _), "House Head cannot occupy a council seat");

            // Underage cannot sit
            DynastyCharacter minor = AddCourtChild(state, pHead, "Minor", 15, Gender.Male, 7);
            TestAssert.True(!HouseCouncilAndManorEngine.AppointFamilyToCouncil(state, player.id, minor.charId, out _), "Under-16 cannot sit");

            // 1. University enrollment auto-removes from council
            DynastyCharacter scholar = AddCourtChild(state, pHead, "Scholar", 18, Gender.Male, 7);
            TestAssert.True(HouseCouncilAndManorEngine.AppointFamilyToCouncil(state, player.id, scholar.charId, out _), "Seat scholar");
            TestAssert.True(UniversityAndTrainingEngine.EnrollInUniversity(state, player.id, scholar.charId, player.kingdomId, out _, out _), "Enroll scholar");
            TestAssert.True(!scholar.isCouncilMember && !manor.councilMemberCharIds.Contains(scholar.charId), "University enrollment dismisses from council");

            // 2. War Companion marching removes from council
            DynastyCharacter companion = AddCourtChild(state, pHead, "Knight", 22, Gender.Male, 8);
            companion.isWarCompanion = true;
            TestAssert.True(HouseCouncilAndManorEngine.AppointFamilyToCouncil(state, player.id, companion.charId, out _), "Seat idle war companion");
            player.army.isMoving = true;
            HouseCouncilAndManorEngine.ValidateAndPruneCouncil(state, player.id);
            TestAssert.True(!companion.isCouncilMember, "Marching War Companion loses council presence");
            player.army.isMoving = false;

            // 3. Married out to another Great House removes from council
            DynastyCharacter daughter = AddCourtChild(state, pHead, "Aurelia", 20, Gender.Female, 7);
            TestAssert.True(HouseCouncilAndManorEngine.AppointFamilyToCouncil(state, player.id, daughter.charId, out _), "Seat daughter");
            LordState otherLord = state.lords[1].id == player.id ? state.lords[2] : state.lords[1];
            DynastyCharacter otherHead = state.dynasty.GetHouseHead(otherLord.id);
            var mContract = new MarriageContract
            {
                contractId = state.AllocateId(),
                charAId = daughter.charId,
                charBId = otherHead.charId,
                houseALordId = player.id,
                houseBLordId = otherLord.id,
                kingdomAId = player.kingdomId,
                kingdomBId = otherLord.kingdomId
            };
            state.dynasty.marriages.Add(mContract);
            MarriageAndDivorceEngine.CompleteWedding(state, mContract);
            TestAssert.True(!daughter.isCouncilMember && !manor.councilMemberCharIds.Contains(daughter.charId), "Married-out daughter dismissed from council");

            // 4. Promotion to House Head via succession removes from council
            DynastyCharacter heir = AddCourtChild(state, pHead, "HeirAlden", 24, Gender.Male, 7);
            heir.isHeir = true;
            TestAssert.True(HouseCouncilAndManorEngine.AppointFamilyToCouncil(state, player.id, heir.charId, out _), "Seat adult heir before succession");
            LifecycleAndSuccessionEngine.KillCharacter(state, pHead, "natural", new Random(7));
            TestAssert.True(!heir.isCouncilMember, "Promoted House Head must be dismissed from council seat");
        }

        private static void TestNotableStipendsAndResignation(CongiaWorldBlueprint world)
        {
            CampaignState state = CreateFreshState(world);
            LordState player = state.GetPlayerLord();
            HouseManorState manor = HouseCouncilAndManorEngine.GetOrCreateManor(state, player.id);

            player.gold = 500f;
            LocalNotableCandidate cand = manor.notablePool[0];
            float stipend = cand.monthlyStipend;
            TestAssert.True(HouseCouncilAndManorEngine.HireLocalNotableToCouncil(state, player.id, cand.candidateId, out _), "Hire notable");
            int hiredCharId = manor.councilMemberCharIds[0];

            // Advance to day == 1 with enough gold -> stipend deducted, stays seated
            state.day = 1;
            state.totalDays = Math.Max(1, state.totalDays);
            float preMonthGold = player.gold;
            HouseCouncilAndManorEngine.DailyTick(state, new Random(11));
            TestAssert.True(Math.Abs((preMonthGold - stipend) - player.gold) < 0.05f, "Monthly stipend deducted on day 1");
            TestAssert.True(manor.councilMemberCharIds.Contains(hiredCharId), "Notable stays seated when paid");

            // Advance to next month with 0 gold -> notable resigns and drama posted
            player.gold = 0f;
            int dramaBefore = state.dynasty.dramaLog.Count;
            HouseCouncilAndManorEngine.DailyTick(state, new Random(12));
            TestAssert.True(!manor.councilMemberCharIds.Contains(hiredCharId), "Unpaid notable must resign on month start");
            DynastyCharacter ch = state.dynasty.GetCharacter(hiredCharId);
            TestAssert.True(!ch.isCouncilMember && state.dynasty.dramaLog.Count > dramaBefore, "Resignation clears flag and adds drama log");
        }

        private static void TestMonthlyAiTransferAndRoundTrip(CongiaWorldBlueprint world)
        {
            CampaignState state = CreateFreshState(world);
            LordState aiLord = null;
            for (int i = 0; i < state.lords.Count; i++)
            {
                if (state.lords[i] != null && !state.lords[i].isPlayer && HouseCouncilAndManorEngine.IsManorActive(state, state.lords[i].id))
                {
                    aiLord = state.lords[i];
                    break;
                }
            }
            TestAssert.NotNull(aiLord, "Active AI lord found");

            HouseManorState aiManor = HouseCouncilAndManorEngine.GetOrCreateManor(state, aiLord.id);
            aiLord.gold = 5000f;
            aiManor.hasActiveUpgrade = false;

            // Mid-month day != 1 must NOT start new AI upgrades
            state.day = 15;
            state.totalDays = Math.Max(1, state.totalDays);
            HouseCouncilAndManorEngine.DailyTick(state, new Random(19));
            TestAssert.True(!aiManor.hasActiveUpgrade, "AI must only decide manor upgrades monthly on day == 1");

            // Month start day == 1 triggers AI upgrade
            state.day = 1;
            HouseCouncilAndManorEngine.DailyTick(state, new Random(20));
            TestAssert.True(aiManor.hasActiveUpgrade, "AI should start manor upgrade on day == 1 with treasury surplus");

            // Test TransferHouseLordId on lord replacement + JSON round-trip
            int oldId = aiLord.id;
            int newId = 99988;
            HouseCouncilAndManorEngine.TransferHouseLordId(state, oldId, newId);
            TestAssert.Equal(newId, aiManor.houseLordId, "TransferHouseLordId remaps manor owner");
            TestAssert.True(state.dynasty.GetManor(newId) == aiManor, "Manor cache lookup succeeds with new lord ID");

            // Round-trip save/load
            LordState player = state.GetPlayerLord();
            HouseManorState pManor = HouseCouncilAndManorEngine.GetOrCreateManor(state, player.id);
            pManor.banquetHallLevel = 4;
            pManor.libraryLevel = 3;
            LocalNotableCandidate pCand = pManor.notablePool[0];
            player.gold = 500f;
            HouseCouncilAndManorEngine.HireLocalNotableToCouncil(state, player.id, pCand.candidateId, out _);

            string json = CampaignSaveStore.SerializeToJson(state);
            CampaignState loaded = CampaignSaveStore.DeserializeFromJson(json);
            HouseManorState loadedManor = loaded?.dynasty?.GetManor(player.id);
            TestAssert.NotNull(loadedManor, "Loaded player manor must not be null");
            TestAssert.Equal(4, loadedManor.banquetHallLevel, "Banquet Hall level round-trips via JSON");
            TestAssert.Equal(3, loadedManor.libraryLevel, "Library level round-trips via JSON");
            TestAssert.Equal(1, loadedManor.councilMemberCharIds.Count, "Council member IDs round-trip via JSON");
            DynastyCharacter loadedCouncilor = loaded.dynasty.GetCharacter(loadedManor.councilMemberCharIds[0]);
            TestAssert.True(loadedCouncilor != null && loadedCouncilor.isCouncilMember && loadedCouncilor.isLocalNotable && loadedCouncilor.councilHouseLordId == player.id,
                "Council flags and notable stipend round-trip via JSON");
        }
    }
}
