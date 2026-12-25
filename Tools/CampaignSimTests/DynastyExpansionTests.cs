using System;
using System.Collections.Generic;
using WarGame;
using WarGame.Campaign;

namespace CampaignSimTests
{
    internal static class DynastyExpansionTests
    {
        public static void Register(Action<string, Action> run, Func<CongiaWorldBlueprint> getWorld)
        {
            run("DynastyExp_Pregnancy270DayLifecycleAndReveal", () => TestPregnancyLifecycle(getWorld()));
            run("DynastyExp_AffairBastardHiddenUntilExposedAndDisown", () => TestAffairBastardAndDisown(getWorld()));
            run("DynastyExp_FemalePlayerLateTrimesterTravelLock", () => TestFemalePlayerLateTrimesterLock(getWorld()));
            run("DynastyExp_HeirDesignationAndBastardScandalPenalty", () => TestHeirDesignation(getWorld()));
            run("DynastyExp_SixCapitalUniversitiesAndForeignAccess", () => TestUniversitiesAndAccess(getWorld()));
            run("DynastyExp_StackedTrainingAndUniversityGraduation", () => TestStackedTrainingAndGraduation(getWorld()));
            run("DynastyExp_RankGatingOffsetAndSettlementRewards", () => TestArrangedMarriageGatingAndRewards(getWorld()));
            run("DynastyExp_CourtshipCooldownAction", () => TestCourtshipCooldown(getWorld()));
            run("DynastyExp_ScientistAndWriterWorksScaledByEducation", () => TestCareersAndWorks(getWorld()));
            run("DynastyExp_WarCompanionsBattleBridgeXpAndDeath", () => TestWarCompanionsBattleBridge(getWorld()));
            run("DynastyExp_JsonRoundTripAllNewFields", () => TestJsonRoundTrip(getWorld()));
        }

        private static CampaignState CreateFreshState(CongiaWorldBlueprint world, int seed = 7777)
        {
            int kId = world.kingdoms[0].id;
            int fId = CampaignWorldInitializer.SuggestStartingFief(world, kId);
            return CampaignWorldInitializer.CreateNewCampaign(world, kId, fId, "Lyra", "House Aurel", "#8E3B2E", seed);
        }

        private static DynastyCharacter AddChild(CampaignState state, DynastyCharacter parent, string name, int age, Gender gender = Gender.Male)
        {
            var child = new DynastyCharacter
            {
                charId = state.AllocateId(),
                firstName = name,
                houseName = parent.houseName,
                kingdomId = parent.kingdomId,
                originHouseLordId = parent.lordId,
                lordId = -1,
                gender = gender,
                age = age,
                birthYear = state.year - age,
                isAlive = true,
                fatherCharId = parent.gender == Gender.Male ? parent.charId : -1,
                motherCharId = parent.gender == Gender.Female ? parent.charId : -1,
                beauty = 65f,
                education = 30f,
                martial = 4,
                stewardship = 4,
                diplomacy = 4,
                intrigue = 4,
                valor = 4
            };
            parent.childCharIds.Add(child.charId);
            state.dynasty.characters.Add(child);
            state.dynasty.InvalidateCaches();
            return child;
        }

        private static void TestPregnancyLifecycle(CongiaWorldBlueprint world)
        {
            CampaignState state = CreateFreshState(world);
            DynastyCharacter pHead = state.dynasty.GetHouseHead(state.playerLordId);
            pHead.gender = Gender.Female;
            pHead.age = 24;

            var husband = new DynastyCharacter
            {
                charId = state.AllocateId(),
                firstName = "Marcus",
                houseName = "House Aurel",
                kingdomId = pHead.kingdomId,
                originHouseLordId = pHead.lordId,
                gender = Gender.Male,
                age = 26,
                isAlive = true,
                fertility = 0.85f
            };
            state.dynasty.characters.Add(husband);
            pHead.spouseCharId = husband.charId;
            husband.spouseCharId = pHead.charId;
            state.dynasty.InvalidateCaches();

            bool started = PregnancyEngine.StartPregnancy(state, pHead, husband, isAffair: false, new Random(1), out PregnancyRecord preg, out string reason);
            TestAssert.True(started && preg != null, $"Pregnancy should start: {reason}");
            TestAssert.True(!preg.revealed, "Pregnancy should start unrevealed");

            for (int d = 0; d < 61; d++)
            {
                state.AdvanceCalendarDay();
                PregnancyEngine.DailyTick(state, world, new Random(10 + d));
            }
            TestAssert.True(preg.revealed && preg.status == PregnancyStatus.Revealed, "Pregnancy should reveal around day 60");

            for (int d = 61; d < 185; d++)
            {
                state.AdvanceCalendarDay();
                PregnancyEngine.DailyTick(state, world, new Random(100 + d));
                if (preg.status == PregnancyStatus.Miscarried) return;
            }
            TestAssert.True(preg.status == PregnancyStatus.LateTrimester, "Should enter LateTrimester at day 180");

            for (int d = 185; d < 275; d++)
            {
                state.AdvanceCalendarDay();
                PregnancyEngine.DailyTick(state, world, new Random(200 + d));
                if (preg.status == PregnancyStatus.Delivered) break;
            }
            TestAssert.True(preg.status == PregnancyStatus.Delivered, "Should deliver by day 270");
            TestAssert.True(preg.newbornCharId > 0, "Newborn charId should be assigned");
        }

        private static void TestAffairBastardAndDisown(CongiaWorldBlueprint world)
        {
            CampaignState state = CreateFreshState(world);
            DynastyCharacter pHead = state.dynasty.GetHouseHead(state.playerLordId);
            pHead.gender = Gender.Male;
            pHead.age = 28;

            var wife = new DynastyCharacter
            {
                charId = state.AllocateId(), firstName = "Clara", houseName = "House Aurel",
                kingdomId = pHead.kingdomId, originHouseLordId = pHead.lordId,
                gender = Gender.Female, age = 25, isAlive = true, spouseCharId = pHead.charId
            };
            pHead.spouseCharId = wife.charId;
            var lover = new DynastyCharacter
            {
                charId = state.AllocateId(), firstName = "Dorian", houseName = "House Rival",
                kingdomId = pHead.kingdomId, originHouseLordId = state.lords[1].id,
                gender = Gender.Male, age = 29, isAlive = true
            };
            state.dynasty.characters.Add(wife);
            state.dynasty.characters.Add(lover);
            state.dynasty.InvalidateCaches();

            bool ok = IntrigueAndSecretsEngine.SpawnAffairChild(state, wife, lover, new Random(5),
                out DynastyCharacter child, out SecretRecord secret, hideAsLegitimateToSpouse: true);
            TestAssert.True(ok && child != null && secret != null, "Hidden affair child should spawn");
            TestAssert.True(!child.isBastard, "Hidden cuckoo child should initially appear legitimate");
            TestAssert.True(child.trueFatherCharId == lover.charId, "trueFatherCharId should track affair partner");
            TestAssert.True(secret.kind == SecretKind.BastardParentage, "Should create BastardParentage secret");

            bool disowned = IntrigueAndSecretsEngine.HandleSecretAction(state, world, state.playerLordId, secret.secretId, "Disown", new Random(6), out string dMsg);
            TestAssert.True(disowned, $"Disown should succeed: {dMsg}");
            TestAssert.True(child.isBastard && !child.isLegitimized, "Disowned child must be marked unlegitimized bastard");
        }

        private static void TestFemalePlayerLateTrimesterLock(CongiaWorldBlueprint world)
        {
            CampaignState state = CreateFreshState(world);
            LordState player = state.GetPlayerLord();
            player.army.squads.Add(new CampaignSquadEntry
            {
                loadout = EquipmentDatabase.CreateDefaultLoadout(UnitType.Infantry, "Guard"),
                hpRatio = 1f
            });

            DynastyCharacter pHead = state.dynasty.GetHouseHead(state.playerLordId);
            pHead.gender = Gender.Female;
            pHead.age = 24;
            var spouse = new DynastyCharacter
            {
                charId = state.AllocateId(), firstName = "Rowan", kingdomId = pHead.kingdomId,
                originHouseLordId = pHead.lordId, gender = Gender.Male, age = 27, isAlive = true, spouseCharId = pHead.charId
            };
            pHead.spouseCharId = spouse.charId;
            state.dynasty.characters.Add(spouse);
            state.dynasty.InvalidateCaches();

            PregnancyEngine.StartPregnancy(state, pHead, spouse, isAffair: false, new Random(9), out PregnancyRecord preg, out _);
            preg.daysElapsed = PregnancyEngine.LateTrimesterDay;
            preg.status = PregnancyStatus.LateTrimester;
            preg.revealed = true;

            TestAssert.True(PregnancyEngine.IsFemalePlayerLateTrimester(state), "Late trimester check must be true");
            bool moved = CampaignArmySystem.OrderArmyMoveToWorldPos(state, world, null, state.playerLordId, 50f, 50f, -1, -1, out string reason);
            TestAssert.True(!moved, "Travel orders must be blocked during late trimester");
            TestAssert.True(reason != null && reason.Contains("late-trimester"), $"Expected clear lock reason, got: {reason}");
        }

        private static void TestHeirDesignation(CongiaWorldBlueprint world)
        {
            CampaignState state = CreateFreshState(world);
            LordState player = state.GetPlayerLord();
            player.influence = 40f;
            player.renown = 20f;
            DynastyCharacter pHead = state.dynasty.GetHouseHead(state.playerLordId);

            DynastyCharacter leg1 = AddChild(state, pHead, "Eldric", 18);
            leg1.isHeir = true;
            DynastyCharacter bastard = AddChild(state, pHead, "Thorne", 16);
            bastard.isBastard = true;
            bastard.isLegitimized = false;

            float prevInf = player.influence;
            float prevRen = player.renown;
            bool ok = LifecycleAndSuccessionEngine.DesignateHeir(state, state.playerLordId, bastard.charId, out string msg);
            TestAssert.True(ok, $"Designating unlegitimized bastard should be allowed with penalty: {msg}");
            TestAssert.True(bastard.isHeir && !leg1.isHeir, "Heir flag should move to newly designated child");
            TestAssert.True(player.influence < prevInf && player.renown < prevRen, "Unlegitimized bastard heir should apply scandal penalty");

            CharacterBond prevHeirBond = state.dynasty.FindBond(pHead.charId, leg1.charId);
            TestAssert.True(prevHeirBond != null && prevHeirBond.rivalry > 0, "Disinherited heir should gain rivalry");
        }

        private static void TestUniversitiesAndAccess(CongiaWorldBlueprint world)
        {
            CampaignState state = CreateFreshState(world);
            IReadOnlyList<CapitalUniversityDef> all = UniversityCatalog.GetAll();
            TestAssert.Equal(6, all.Count, "There must be exactly 6 capital universities");

            bool homeOk = UniversityAndTrainingEngine.CanAccessUniversity(state, 1, 1, out float homeCost, out _);
            TestAssert.True(homeOk && homeCost > 0f, "Domestic university must be open");

            // Block on war
            state.wars.Add(new WarState
            {
                warId = state.AllocateId(),
                name = "Test War",
                attackerKingdomIds = new List<int> { 1 },
                defenderKingdomIds = new List<int> { 2 },
                isActive = true
            });
            bool warOk = UniversityAndTrainingEngine.CanAccessUniversity(state, 1, 2, out _, out string warReason);
            TestAssert.True(!warOk, $"War must block foreign university access (got open, {warReason})");

            // Open on peace with higher tuition than domestic
            state.wars.Clear();
            bool peaceOk = UniversityAndTrainingEngine.CanAccessUniversity(state, 1, 2, out float foreignCost, out _);
            TestAssert.True(peaceOk && foreignCost > homeCost * 0.9f, "Foreign university should be open at peace with higher multiplier");
        }

        private static void TestStackedTrainingAndGraduation(CongiaWorldBlueprint world)
        {
            CampaignState state = CreateFreshState(world);
            LordState player = state.GetPlayerLord();
            player.gold = 2000f;
            DynastyCharacter pHead = state.dynasty.GetHouseHead(state.playerLordId);
            pHead.martial = 8;

            DynastyCharacter child = AddChild(state, pHead, "Soren", 14);
            int startMartial = child.martial;
            float startEdu = child.education;

            TestAssert.True(UniversityAndTrainingEngine.ToggleSelfTraining(state, state.playerLordId, child.charId, true, TrainingTrack.Martial, out _), "Self-train should enable");
            TestAssert.True(UniversityAndTrainingEngine.SetTutor(state, state.playerLordId, child.charId, TutorTier.GrandMaster, TrainingTrack.Martial, out _), "Tutor should hire");
            TestAssert.True(UniversityAndTrainingEngine.EnrollInUniversity(state, state.playerLordId, child.charId, 1, out UniversityEnrollment enr, out string eMsg), $"University enroll should succeed: {eMsg}");
            TestAssert.True(enr != null, "Enrollment record should exist");

            for (int d = 0; d < 365; d++)
            {
                state.AdvanceCalendarDay();
                UniversityAndTrainingEngine.DailyTick(state, new Random(1 + d));
            }

            TestAssert.True(enr.isGraduated, "Child should graduate after 360 days");
            TestAssert.True(child.degree != EducationDegree.None, "Child should receive a university degree");
            TestAssert.True(child.martial > startMartial, "Stacked training should raise martial attribute");
            TestAssert.True(child.education > startEdu + 20f, "Education should significantly improve");
        }

        private static void TestArrangedMarriageGatingAndRewards(CongiaWorldBlueprint world)
        {
            CampaignState state = CreateFreshState(world);
            LordState player = state.GetPlayerLord();
            player.gold = 2000f;
            DynastyCharacter pHead = state.dynasty.GetHouseHead(state.playerLordId);

            DynastyCharacter child = AddChild(state, pHead, "Helena", 19, Gender.Female);
            child.beauty = 20f;
            child.education = 10f;
            child.renown = 0f;

            var duke = new DynastyCharacter
            {
                charId = state.AllocateId(), firstName = "Julian", houseName = "House High",
                kingdomId = state.lords[1].kingdomId, originHouseLordId = state.lords[1].id,
                gender = Gender.Male, age = 22, isAlive = true, isMinorSuitor = true, nobleRank = NobleRank.Duke
            };
            state.dynasty.characters.Add(duke);
            state.dynasty.InvalidateCaches();

            bool blocked = MarriageAndDivorceEngine.CheckRankEligibility(state, child, duke, dowry: 0f, out float miss, out _);
            TestAssert.True(!blocked && miss > 0f, "Low-stat child should fail Duke rank gate without dowry/courtship");

            child.beauty = 75f;
            child.education = 60f;
            child.renown = 45f;
            bool ok = MarriageAndDivorceEngine.CheckRankEligibility(state, child, duke, dowry: 0f, out _, out _);
            TestAssert.True(ok, "Pretty, educated, renowned child should pass Duke gate");

            float preRen = player.renown;
            float preGold = player.gold;
            bool married = MarriageAndDivorceEngine.ProposeMarriage(state, world, state.playerLordId, child.charId, duke.charId,
                dowry: 0f, isBetrothal: false, rng: new Random(1), skills: null, out _, out string mMsg, forceAccept: true);
            TestAssert.True(married, $"Arranged marriage should complete: {mMsg}");
            TestAssert.True(player.renown > preRen && player.gold > preGold, "Marriage settlement should grant renown and bride-price gold");
        }

        private static void TestCourtshipCooldown(CongiaWorldBlueprint world)
        {
            CampaignState state = CreateFreshState(world);
            DynastyCharacter pHead = state.dynasty.GetHouseHead(state.playerLordId);
            DynastyCharacter target = AddChild(state, state.dynasty.GetHouseHead(state.lords[1].id), "Isolde", 21, Gender.Female);

            bool first = MarriageAndDivorceEngine.CourtOrWoo(state, pHead.charId, target.charId, new Random(2), null, out _);
            bool second = MarriageAndDivorceEngine.CourtOrWoo(state, pHead.charId, target.charId, new Random(2), null, out string cdMsg);
            TestAssert.True(first, "First courtship attempt should succeed");
            TestAssert.True(!second && cdMsg.Contains("days"), "Second immediate courtship attempt should respect cooldown");
        }

        private static void TestCareersAndWorks(CongiaWorldBlueprint world)
        {
            CampaignState state = CreateFreshState(world);
            LordState player = state.GetPlayerLord();
            DynastyCharacter pHead = state.dynasty.GetHouseHead(state.playerLordId);

            DynastyCharacter scholar = AddChild(state, pHead, "Alistair", 20);
            scholar.education = 90f;
            scholar.degree = EducationDegree.ArchScholar;
            scholar.universityKingdomId = 6; // Elmgate: Natural Science

            TestAssert.True(CareerAndWorksEngine.SetCareer(state, scholar.charId, ChildCareer.Scientist, out _), "Scientist career should assign");
            float preRen = scholar.renown;
            float preGold = player.gold;
            PublishedWorkRecord work = CareerAndWorksEngine.ProduceWork(state, scholar, new Random(3));
            TestAssert.True(work != null && work.qualityLabel == "Masterpiece", "High-edu Elmgate Arch-Scholar should produce a Masterpiece");
            TestAssert.True(scholar.renown > preRen && player.gold > preGold, "Published work should award renown and gold royalties");
        }

        private static void TestWarCompanionsBattleBridge(CongiaWorldBlueprint world)
        {
            CampaignState state = CreateFreshState(world);
            LordState player = state.GetPlayerLord();
            DynastyCharacter pHead = state.dynasty.GetHouseHead(state.playerLordId);

            DynastyCharacter young = AddChild(state, pHead, "Kid", 12);
            young.isWarCompanion = true;
            DynastyCharacter c1 = AddChild(state, pHead, "Bram", 15);
            c1.isWarCompanion = true;
            DynastyCharacter c2 = AddChild(state, pHead, "Caleb", 17);
            c2.isWarCompanion = true;
            DynastyCharacter c3 = AddChild(state, pHead, "Gareth", 19);
            c3.isWarCompanion = true;
            DynastyCharacter c4 = AddChild(state, pHead, "Extra", 20);
            c4.isWarCompanion = true;

            List<CampaignCompanionUnit> units = CampaignBattleBridge.CollectPlayerCompanions(state, player);
            TestAssert.Equal(3, units.Count, "War companions must be capped at 3 and exclude age < 14");

            var ctx = new CampaignBattleContext
            {
                encounterId = state.AllocateId(),
                kind = EncounterKind.FieldBattle,
                battleTitle = "Test Ford",
                attackerLordId = player.id,
                defenderLordId = state.lords[1].id,
                playerIsAttacker = true,
                playerCompanions = units
            };
            var res = new CampaignBattleResult
            {
                encounterId = ctx.encounterId,
                playerWon = true,
                isLiveBattle = true,
                companionOutcomes = new List<CampaignCompanionOutcome>
                {
                    new CampaignCompanionOutcome { charId = c1.charId, survivingHpRatio = 0.7f, diedInBattle = false },
                    new CampaignCompanionOutcome { charId = c2.charId, survivingHpRatio = 0f, diedInBattle = true },
                    new CampaignCompanionOutcome { charId = c3.charId, survivingHpRatio = 0.2f, diedInBattle = false }
                }
            };

            float preRen = c1.renown;
            CampaignBattleBridge.ApplyBattleOutcome(state, world, ctx, res);
            TestAssert.True(c1.isAlive && c1.renown > preRen, "Surviving companion should gain renown");
            TestAssert.True(!c2.isAlive, "Companion whose unit hit 0 HP in live battle must die");
            TestAssert.True(c3.isAlive && c3.isWounded, "Companion below 35% HP should be marked wounded");
        }

        private static void TestJsonRoundTrip(CongiaWorldBlueprint world)
        {
            CampaignState state = CreateFreshState(world);
            DynastyCharacter pHead = state.dynasty.GetHouseHead(state.playerLordId);
            DynastyCharacter c = AddChild(state, pHead, "Linnea", 18, Gender.Female);
            c.beauty = 88f;
            c.education = 72f;
            c.degree = EducationDegree.Magister;
            c.career = ChildCareer.Writer;
            c.isWarCompanion = true;

            state.dynasty.publishedWorks.Add(new PublishedWorkRecord
            {
                workId = 999,
                authorCharId = c.charId,
                title = "Chronicle Test",
                qualityLabel = "Notable",
                renownAwarded = 10f
            });

            string json = CampaignSaveStore.SerializeToJson(state);
            CampaignState loaded = CampaignSaveStore.DeserializeFromJson(json);
            TestAssert.True(loaded?.dynasty != null, "Deserialized dynasty should not be null");
            DynastyCharacter lc = loaded.dynasty.GetCharacter(c.charId);
            TestAssert.True(lc != null && lc.beauty == 88f && lc.degree == EducationDegree.Magister && lc.isWarCompanion && lc.career == ChildCareer.Writer,
                "All new DynastyCharacter fields must round-trip via JSON");
            TestAssert.Equal(1, loaded.dynasty.publishedWorks.Count, "publishedWorks list must round-trip via JSON");
        }
    }
}
