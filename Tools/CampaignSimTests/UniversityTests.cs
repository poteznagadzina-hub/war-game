using System;
using System.Collections.Generic;
using WarGame;
using WarGame.Campaign;

namespace CampaignSimTests
{
    internal static class UniversityTests
    {
        public static void Register(Action<string, Action> run, Func<CongiaWorldBlueprint> getWorld)
        {
            run("University_BuyStakes_MinorityDividendAnd51PercentTakeover", () => TestBuyStakesAndTakeover(getWorld()));
            run("University_FoundUniversity_MarketAndUnciaCosts", () => TestFoundUniversity(getWorld()));
            run("University_ManorLibrarySynergy_ScalesQualityAndSpeed", () => TestManorLibrarySynergy(getWorld()));
            run("University_AppointDynastyFaculty_DeanAndChairRenown", () => TestDynastyFaculty(getWorld()));
            run("University_StandardGrantVsTier4_5Breakthroughs", () => TestGrantsAndBreakthroughs(getWorld()));
            run("University_GreatWorksArchive_RaisesPrestigeAndQualityCeiling", () => TestGreatWorksCeilingAndTier(getWorld()));
            run("University_ForeignHeirs_TuitionBondsAndSecrets", () => TestForeignHeirs(getWorld()));
            run("University_AcademicDrama_FailurePoachingAndFactionPushback", () => TestAcademicDrama(getWorld()));
            run("University_EliteGraduates_SpawnRecruitAndTutor", () => TestEliteGraduates(getWorld()));
            run("University_SaveLoadRoundTrip_AndSuccessionTransfer", () => TestSaveLoadAndSuccession(getWorld()));
        }

        private static CampaignState CreateState(CongiaWorldBlueprint world, int seed = 9191)
        {
            int kId = world.kingdoms[0].id;
            int fId = CampaignWorldInitializer.SuggestStartingFief(world, kId);
            CampaignState state = CampaignWorldInitializer.CreateNewCampaign(world, kId, fId, "Aldous", "House Veylan", "#8E3B2E", seed);
            DynastySystem.EnsureInitialized(state, new Random(seed));
            EconomySystem.EnsureInitialized(state, world, new Random(seed));
            UniversityPatronageEngine.EnsureInitialized(state, new Random(seed));
            return state;
        }

        private static void SeedMarketGoods(CampaignState state, CongiaWorldBlueprint world, int fiefId, float stockAmount)
        {
            CongiaFiefDef fDef = world.GetFief(fiefId);
            MarketState market = fDef != null ? state.economy.GetMarket(fDef.marketId) : null;
            TestAssert.NotNull(market, "market for fief");
            for (int i = 0; i < market.goods.Count; i++)
            {
                MarketGoodState gs = market.goods[i];
                CongiaGoodDef gDef = world.GetGood(gs.goodId);
                if (gDef == null) continue;
                StrategicGoodCategory cat = gDef.GetCategory();
                if (cat == StrategicGoodCategory.Construction || cat == StrategicGoodCategory.Luxury)
                    gs.stock = stockAmount;
            }
        }

        private static DynastyCharacter AddAdultScholar(CampaignState state, int lordId, string name, ChildCareer career, int age = 22)
        {
            DynastyCharacter head = state.dynasty.GetHouseHead(lordId);
            var ch = new DynastyCharacter
            {
                charId = state.AllocateId(),
                firstName = name,
                houseName = head.houseName,
                bannerColorHex = head.bannerColorHex,
                kingdomId = head.kingdomId,
                originHouseLordId = lordId,
                lordId = -1,
                gender = Gender.Male,
                age = age,
                birthYear = state.year - age,
                isAlive = true,
                career = career,
                education = 72f,
                degree = EducationDegree.Magister,
                stewardship = 7,
                diplomacy = 6,
                martial = 5,
                intrigue = 5,
                valor = 4
            };
            state.dynasty.characters.Add(ch);
            head.childCharIds.Add(ch.charId);
            state.dynasty.InvalidateCaches();
            return ch;
        }

        private static void TestBuyStakesAndTakeover(CongiaWorldBlueprint world)
        {
            CampaignState state = CreateState(world);
            LordState player = state.GetPlayerLord();
            player.gold = 50000f;
            UniversityState uni = state.dynasty.GetUniversityByCapitalKingdom(player.kingdomId);
            TestAssert.NotNull(uni, "player kingdom capital university");
            TestAssert.Equal(6, state.dynasty.universities.Count, "all 6 capital universities seeded");

            // Buy minority 20%
            TestAssert.True(UniversityPatronageEngine.BuyUniversityStake(state, player.id, uni.universityId, 20, out string msg), msg);
            TestAssert.True(!UniversityPatronageEngine.HasControllingStake(uni, player.id), "20% is minority");
            float disc20 = UniversityPatronageEngine.GetTuitionDiscountPct(state, player.id, uni.capitalKingdomId);
            TestAssert.True(disc20 > 0.10f, "minority stake grants tuition discount");

            // Minority stake can vote on proposals but cannot fund
            TestAssert.True(uni.proposals.Count > 0, "proposals exist");
            int pid = uni.proposals[0].proposalId;
            TestAssert.True(UniversityPatronageEngine.VoteOnProposal(state, player.id, uni.universityId, pid, true, out _), "minority can vote");
            TestAssert.True(!UniversityPatronageEngine.FundResearchGrant(state, player.id, uni.universityId, pid, out _, out _), "minority cannot fund");

            // Monthly tick pays dividend to minority stakeholder
            float goldBeforeDiv = player.gold;
            state.day = 1;
            state.totalDays = 31;
            UniversityPatronageEngine.DailyTick(state, world, new Random(11));
            TestAssert.True(player.gold > goldBeforeDiv, "minority stake receives tuition dividend");

            // Buy remaining 31% to reach 51% controlling takeover
            TestAssert.True(UniversityPatronageEngine.BuyUniversityStake(state, player.id, uni.universityId, 31, out msg), msg);
            TestAssert.Equal(51, UniversityPatronageEngine.GetStakePercent(uni, player.id), "stake at 51%");
            TestAssert.True(UniversityPatronageEngine.HasControllingStake(uni, player.id), "51% is controlling stake");
            TestAssert.True(UniversityPatronageEngine.FundResearchGrant(state, player.id, uni.universityId, pid, out ActiveResearchGrant g, out msg), msg);
            TestAssert.NotNull(g, "controlling owner funded grant");
        }

        private static void TestFoundUniversity(CongiaWorldBlueprint world)
        {
            CampaignState state = CreateState(world);
            LordState player = state.GetPlayerLord();
            List<FiefState> owned = state.GetFiefsOwnedByLord(player.id);
            TestAssert.True(owned.Count > 0, "player owns fief");
            FiefState targetFief = owned[0];

            // Reject insufficient gold
            player.gold = 100f;
            SeedMarketGoods(state, world, targetFief.fiefId, 50f);
            TestAssert.True(!UniversityPatronageEngine.FoundUniversity(state, world, player.id, targetFief.fiefId, "Test Hall", out _, out _), "rejects low gold");

            // Reject insufficient market goods
            player.gold = 25000f;
            SeedMarketGoods(state, world, targetFief.fiefId, 0f);
            TestAssert.True(!UniversityPatronageEngine.FoundUniversity(state, world, player.id, targetFief.fiefId, "Test Hall", out _, out _), "rejects empty Construction/Luxury market");

            // Succeed with both uncia and market goods
            SeedMarketGoods(state, world, targetFief.fiefId, 30f);
            float goldBefore = player.gold;
            TestAssert.True(UniversityPatronageEngine.FoundUniversity(state, world, player.id, targetFief.fiefId, "House Veylan Academy", out UniversityState founded, out string msg), msg);
            TestAssert.NotNull(founded, "founded university created");
            TestAssert.Equal(1, founded.prestigeTier, "starts at Prestige Tier 1");
            TestAssert.Equal(UniversityKind.PlayerFounded, founded.kind, "kind is PlayerFounded");
            TestAssert.True(player.gold <= goldBefore - UniversityPatronageCatalog.FoundGoldCost + 0.1f, "gold drained");

            // Daily upkeep ticks against owner
            float afterFoundGold = player.gold;
            UniversityPatronageEngine.DailyTick(state, world, new Random(21));
            TestAssert.True(player.gold < afterFoundGold, "daily upkeep charged to founder");
        }

        private static void TestManorLibrarySynergy(CongiaWorldBlueprint world)
        {
            CampaignState state = CreateState(world);
            LordState player = state.GetPlayerLord();
            player.gold = 30000f;
            FiefState fief = state.GetFiefsOwnedByLord(player.id)[0];
            SeedMarketGoods(state, world, fief.fiefId, 40f);
            TestAssert.True(UniversityPatronageEngine.FoundUniversity(state, world, player.id, fief.fiefId, "Synergy Academy", out UniversityState founded, out _), "found academy");

            HouseManorState manor = HouseCouncilAndManorEngine.GetOrCreateManor(state, player.id);
            manor.seatFiefId = fief.fiefId;
            manor.libraryLevel = 0;
            float q0 = UniversityPatronageEngine.ComputeQualityScore(state, founded);
            float spd0 = UniversityPatronageEngine.GetResearchSpeedMultiplier(state, founded, ResearchFaculty.MilitaryEngineering);

            manor.libraryLevel = 5;
            float q5 = UniversityPatronageEngine.ComputeQualityScore(state, founded);
            float spd5 = UniversityPatronageEngine.GetResearchSpeedMultiplier(state, founded, ResearchFaculty.MilitaryEngineering);
            TestAssert.True(q5 > q0 + 10f, $"Library Lv 5 boosts quality ({q0} -> {q5})");
            TestAssert.True(spd5 > spd0 + 0.15f, $"Library Lv 5 boosts research speed ({spd0} -> {spd5})");
        }

        private static void TestDynastyFaculty(CongiaWorldBlueprint world)
        {
            CampaignState state = CreateState(world);
            LordState player = state.GetPlayerLord();
            player.gold = 30000f;
            UniversityState uni = state.dynasty.GetUniversityByCapitalKingdom(player.kingdomId);
            TestAssert.True(UniversityPatronageEngine.BuyUniversityStake(state, player.id, uni.universityId, 51, out _), "acquire control");

            DynastyCharacter warrior = AddAdultScholar(state, player.id, "Bram", ChildCareer.Warrior, 24);
            TestAssert.True(!UniversityPatronageEngine.AppointDynastyFaculty(state, player.id, uni.universityId, warrior.charId, FacultyRole.Dean, out _), "warrior cannot be Dean");

            DynastyCharacter scientist = AddAdultScholar(state, player.id, "Corvin", ChildCareer.Scientist, 24);
            float renBefore = scientist.renown;
            float qBefore = UniversityPatronageEngine.ComputeQualityScore(state, uni);
            TestAssert.True(UniversityPatronageEngine.AppointDynastyFaculty(state, player.id, uni.universityId, scientist.charId, FacultyRole.Dean, out string msg), msg);
            TestAssert.True(scientist.renown > renBefore, "Dean appointment grants Renown");
            TestAssert.True(UniversityPatronageEngine.IsCharacterOnFaculty(state, scientist.charId, out _, out _), "tracked as faculty");
            TestAssert.True(UniversityPatronageEngine.ComputeQualityScore(state, uni) >= qBefore, "Dean preserves/raises quality");

            // Death auto-vacates chair
            LifecycleAndSuccessionEngine.KillCharacter(state, scientist, "passed away", new Random(5));
            TestAssert.True(!UniversityPatronageEngine.IsCharacterOnFaculty(state, scientist.charId, out _, out _), "death vacates faculty seat");
        }

        private static void TestGrantsAndBreakthroughs(CongiaWorldBlueprint world)
        {
            CampaignState state = CreateState(world);
            LordState player = state.GetPlayerLord();
            player.gold = 50000f;
            UniversityState uni = state.dynasty.GetUniversityByCapitalKingdom(player.kingdomId);
            TestAssert.True(UniversityPatronageEngine.BuyUniversityStake(state, player.id, uni.universityId, 51, out _), "acquire control");

            // Complete a standard Economy grant + Military breakthrough + Field Engineering breakthrough + Medicine + Statecraft
            var gEco = new ActiveResearchGrant { grantId = state.AllocateId(), effectKey = "eco_craft_standardization", title = "Patterns", faculty = ResearchFaculty.EconomyIndustry, tier = 2, sponsorLordId = player.id, durationDays = 100 };
            var gBank = new ActiveResearchGrant { grantId = state.AllocateId(), effectKey = "eco_merchant_credit", title = "Credit", faculty = ResearchFaculty.EconomyIndustry, tier = 3, sponsorLordId = player.id, durationDays = 100 };
            var gMed = new ActiveResearchGrant { grantId = state.AllocateId(), effectKey = "bt_med_longevity", title = "Longevity", faculty = ResearchFaculty.Medicine, tier = 4, isBreakthrough = true, sponsorLordId = player.id, durationDays = 100 };
            var gLaw = new ActiveResearchGrant { grantId = state.AllocateId(), effectKey = "bt_law_grand_codex", title = "Grand Codex", faculty = ResearchFaculty.StatecraftLaw, tier = 5, isBreakthrough = true, sponsorLordId = player.id, durationDays = 100 };
            var gMil = new ActiveResearchGrant { grantId = state.AllocateId(), effectKey = "bt_mil_ballistic_ordnance", title = "Ordnance", faculty = ResearchFaculty.MilitaryEngineering, tier = 4, isBreakthrough = true, sponsorLordId = player.id, durationDays = 100 };
            var gSiege = new ActiveResearchGrant { grantId = state.AllocateId(), effectKey = "bt_mil_field_engineering", title = "Field Eng.", faculty = ResearchFaculty.MilitaryEngineering, tier = 5, isBreakthrough = true, sponsorLordId = player.id, durationDays = 100 };

            uni.activeGrants.AddRange(new[] { gEco, gBank, gMed, gLaw, gMil, gSiege });
            foreach (var g in new[] { gEco, gBank, gMed, gLaw, gMil, gSiege })
                UniversityPatronageEngine.ResolveCompletedGrant(state, world, uni, g, new Random(7), forceSuccess: true);

            UniversityBonusSummary sum = UniversityPatronageEngine.GetHouseBonuses(state, player.id);
            TestAssert.True(sum.productionYieldMult > 1.07f, "Economy yield multiplier active");
            TestAssert.True(sum.bankingAprReduction >= 0.02f, "Banking APR reduction active");
            TestAssert.True(sum.hasLongevityMedicineBreakthrough && sum.elderMortalityMult < 0.70f, "Medicine breakthrough active");
            TestAssert.True(sum.hasGrandCodexBreakthrough && sum.councilVoteWeightMult > 1.25f, "Statecraft breakthrough active");
            TestAssert.True(sum.hasBallisticOrdnanceBreakthrough && sum.weaponDamageBonusPct >= 0.10f, "Military breakthrough active");
            TestAssert.True(sum.hasFieldEngineeringBreakthrough, "Field engineering breakthrough active");

            // Confirm BattleBridge carries Military & Engineering bonuses into CampaignBattleContext
            FiefState enemyFief = state.fiefs.Find(f => f.ownerKingdomId != player.kingdomId);
            TestAssert.NotNull(enemyFief, "enemy fief exists");
            var enc = new PendingEncounter { encounterId = state.AllocateId(), kind = EncounterKind.SiegeAssault, fiefId = enemyFief.fiefId, attackerLordId = player.id, isPlayerAttacker = true };
            CampaignBattleContext ctx = CampaignBattleBridge.BuildBattleContext(state, world, enc);
            TestAssert.True(ctx.playerSquadOriginBonuses.Count > 0 && ctx.playerSquadOriginBonuses[0].weaponDamageBonusPct >= 0.09f, "BattleBridge received weapon damage bonus");
            TestAssert.True(ctx.playerMartialPowerMult > 1.0f, "BattleBridge received martial power bonus");
        }

        private static void TestGreatWorksCeilingAndTier(CongiaWorldBlueprint world)
        {
            CampaignState state = CreateState(world);
            LordState player = state.GetPlayerLord();
            player.gold = 30000f;
            FiefState fief = state.GetFiefsOwnedByLord(player.id)[0];
            SeedMarketGoods(state, world, fief.fiefId, 40f);
            TestAssert.True(UniversityPatronageEngine.FoundUniversity(state, world, player.id, fief.fiefId, "Archive Hall", out UniversityState uni, out _), "found");

            float ceil0 = UniversityPatronageEngine.ComputeQualityCeiling(state, uni);
            float ren0 = player.renown;
            for (int i = 0; i < 4; i++)
            {
                UniversityPatronageEngine.ArchiveGreatWork(state, uni, $"Grand Work #{i + 1}", "Master Corvin", -1,
                    (ResearchFaculty)(i % 4), 4, 80f, player.id, "Test Treatise");
            }
            float ceil1 = UniversityPatronageEngine.ComputeQualityCeiling(state, uni);
            TestAssert.True(ceil1 > ceil0 + 15f, $"Great Works raise quality ceiling ({ceil0} -> {ceil1})");
            TestAssert.True(uni.prestigeTier >= 2, $"Great Works promote Prestige Tier (now T{uni.prestigeTier})");
            TestAssert.True(player.renown > ren0 + 150f, "Great Works award permanent House Renown");
            TestAssert.Equal(4, uni.greatWorks.Count, "all 4 works archived");
        }

        private static void TestForeignHeirs(CongiaWorldBlueprint world)
        {
            CampaignState state = CreateState(world);
            LordState player = state.GetPlayerLord();
            player.gold = 30000f;
            UniversityState uni = state.dynasty.GetUniversityByCapitalKingdom(player.kingdomId);
            TestAssert.True(UniversityPatronageEngine.BuyUniversityStake(state, player.id, uni.universityId, 51, out _), "control uni");

            DynastyCharacter playerChild = AddAdultScholar(state, player.id, "Lyra", ChildCareer.Writer, 19);
            playerChild.gender = Gender.Female;
            LordState rivalLord = state.lords.Find(l => l.id != player.id && l.kingdomId != player.kingdomId);
            TestAssert.NotNull(rivalLord, "rival lord exists");
            DynastyCharacter foreignHeir = AddAdultScholar(state, rivalLord.id, "Marcus", ChildCareer.None, 20);

            float pool0 = uni.tuitionPool;
            ForeignHeirEnrollment fe = UniversityPatronageEngine.AttractForeignHeir(state, uni, foreignHeir, new Random(33));
            TestAssert.NotNull(fe, "foreign heir enrolled");
            TestAssert.True(uni.tuitionPool > pool0, "foreign heir paid tuition");

            // Check bond + secret discovery
            float marryBefore = MarriageAndDivorceEngine.ComputeMarriageAcceptance(state, player.id, playerChild.charId, foreignHeir.charId, 100f, null, out _);
            BondAndTraitEngine.AdjustBond(state, playerChild.charId, foreignHeir.charId, dAffection: 15, dTrust: 12, dRespect: 10, syncLordRelation: false);
            state.dynasty.FindBond(playerChild.charId, foreignHeir.charId).AddBond(BondType.Friend);
            float marryAfter = MarriageAndDivorceEngine.ComputeMarriageAcceptance(state, player.id, playerChild.charId, foreignHeir.charId, 100f, null, out _);
            TestAssert.True(marryAfter > marryBefore + 5f, $"Friend bond improves marriage acceptance ({marryBefore} -> {marryAfter})");

            TestAssert.True(UniversityPatronageEngine.TryUncoverRivalSecretViaHeir(state, uni, player.id, fe, foreignHeir), "uncovered rival secret");
            TestAssert.True(state.dynasty.secrets.Exists(s => s.isDiscovered && s.ownerHouseLordId == rivalLord.id), "discovered secret persisted");
        }

        private static void TestAcademicDrama(CongiaWorldBlueprint world)
        {
            CampaignState state = CreateState(world);
            LordState player = state.GetPlayerLord();
            player.gold = 30000f;
            UniversityState uni = state.dynasty.GetUniversityByCapitalKingdom(player.kingdomId);
            TestAssert.True(UniversityPatronageEngine.BuyUniversityStake(state, player.id, uni.universityId, 51, out _), "control uni");

            // 1. Grant Failure
            var risky = new ActiveResearchGrant { grantId = state.AllocateId(), effectKey = "med_anatomical_dissection", title = "Dissection", faculty = ResearchFaculty.Medicine, tier = 3, riskLevel = ResearchRiskLevel.Radical, fundingSpent = 1700f, sponsorLordId = player.id, durationDays = 100 };
            uni.activeGrants.Add(risky);
            float xpBefore = uni.prestigeXp;
            UniversityPatronageEngine.ResolveCompletedGrant(state, world, uni, risky, new Random(1), forceSuccess: false, forcePushback: true);
            TestAssert.True(uni.scandalPenalty > 0f && uni.prestigeXp < xpBefore, "grant failure imposes scandal & prestige dip");
            TestAssert.True(uni.pendingEvents.Exists(e => e.kind == UniversityEventKind.GrantFailure), "failure event logged");
            TestAssert.True(uni.pendingEvents.Exists(e => e.kind == UniversityEventKind.FactionPushback), "faction pushback event logged");

            // 2. Scholar Poaching retention vs departure
            UniversityPendingEvent poach = UniversityPatronageEngine.TriggerScholarPoaching(state, uni, new Random(9));
            TestAssert.NotNull(poach, "poaching event created");
            float gBefore = player.gold;
            TestAssert.True(UniversityPatronageEngine.ResolvePendingEvent(state, player.id, uni.universityId, poach.eventId, true, out _), "retain scholar");
            TestAssert.True(player.gold < gBefore, "retention cost deducted");
            TestAssert.True(poach.resolved, "poaching event resolved");

            UniversityPendingEvent poach2 = UniversityPatronageEngine.TriggerScholarPoaching(state, uni, new Random(12));
            TestAssert.True(UniversityPatronageEngine.ResolvePendingEvent(state, player.id, uni.universityId, poach2.eventId, false, out _), "let scholar go");
            TestAssert.True(poach2.resolved, "second poaching event resolved");
        }

        private static void TestEliteGraduates(CongiaWorldBlueprint world)
        {
            CampaignState state = CreateState(world);
            LordState player = state.GetPlayerLord();
            player.gold = 20000f;
            UniversityState uni = state.dynasty.GetUniversityByCapitalKingdom(player.kingdomId);

            UniversityGraduateCandidate g1 = UniversityPatronageEngine.SpawnEliteGraduate(state, uni, new Random(44));
            UniversityGraduateCandidate g2 = UniversityPatronageEngine.SpawnEliteGraduate(state, uni, new Random(45));
            TestAssert.NotNull(g1, "first elite graduate spawned");
            TestAssert.NotNull(g2, "second elite graduate spawned");

            // Recruit g1 to council
            TestAssert.True(UniversityPatronageEngine.RecruitGraduateToCouncil(state, player.id, uni.universityId, g1.candidateId, out DynastyCharacter hired, out string msg), msg);
            TestAssert.NotNull(hired, "graduate materialized as DynastyCharacter");

            // Hire g2 as tutor
            DynastyCharacter child = AddAdultScholar(state, player.id, "Pip", ChildCareer.None, 12);
            TestAssert.True(UniversityPatronageEngine.HireGraduateAsTutor(state, player.id, uni.universityId, g2.candidateId, child.charId, out msg), msg);
            TestAssert.Equal(TutorTier.GrandMaster, child.tutorTier, "child assigned GrandMaster tutor");
        }

        private static void TestSaveLoadAndSuccession(CongiaWorldBlueprint world)
        {
            CampaignState state = CreateState(world);
            LordState player = state.GetPlayerLord();
            player.gold = 40000f;
            UniversityState capUni = state.dynasty.GetUniversityByCapitalKingdom(player.kingdomId);
            TestAssert.True(UniversityPatronageEngine.BuyUniversityStake(state, player.id, capUni.universityId, 51, out _), "takeover capital uni");

            FiefState fief = state.GetFiefsOwnedByLord(player.id)[0];
            SeedMarketGoods(state, world, fief.fiefId, 40f);
            TestAssert.True(UniversityPatronageEngine.FoundUniversity(state, world, player.id, fief.fiefId, "Legacy Academy", out UniversityState founded, out _), "found uni");
            UniversityPatronageEngine.ArchiveGreatWork(state, founded, "Magnum Opus", "Scholar", -1, ResearchFaculty.EconomyIndustry, 4, 82f, player.id, "Legacy");
            var unlockGrant = new ActiveResearchGrant { grantId = state.AllocateId(), effectKey = "mil_steel_tempering", title = "Steel", faculty = ResearchFaculty.MilitaryEngineering, tier = 1, sponsorLordId = player.id, durationDays = 90 };
            founded.activeGrants.Add(unlockGrant);
            UniversityPatronageEngine.ResolveCompletedGrant(state, world, founded, unlockGrant, new Random(1), forceSuccess: true);

            // Round-trip save/load
            string json = CampaignSaveStore.SerializeToJson(state, prettyPrint: false);
            CampaignState loaded = CampaignSaveStore.DeserializeFromJson(json);
            TestAssert.NotNull(loaded, "deserialized campaign state");
            TestAssert.Equal(7, loaded.dynasty.universities.Count, "6 capital + 1 founded persisted");
            UniversityState loadedCap = loaded.dynasty.GetUniversityByCapitalKingdom(player.kingdomId);
            TestAssert.Equal(51, UniversityPatronageEngine.GetStakePercent(loadedCap, player.id), "51% stake persisted");
            UniversityState loadedFounded = UniversityPatronageEngine.GetFoundedUniversity(loaded, player.id);
            TestAssert.NotNull(loadedFounded, "founded university persisted");
            TestAssert.Equal(1, loadedFounded.greatWorks.Count, "Great Works persisted");
            TestAssert.True(UniversityPatronageEngine.GetHouseBonuses(loaded, player.id).weaponDamageBonusPct > 0.04f, "research unlocks persisted");

            // Succession transfer
            int newLordId = 999;
            UniversityPatronageEngine.TransferHouseLordId(loaded, player.id, newLordId);
            TestAssert.Equal(51, UniversityPatronageEngine.GetStakePercent(loadedCap, newLordId), "stake transferred on succession");
            TestAssert.Equal(newLordId, loadedFounded.founderLordId, "founded ownership transferred on succession");
            TestAssert.True(UniversityPatronageEngine.GetHouseBonuses(loaded, newLordId).weaponDamageBonusPct > 0.04f, "research unlocks transferred on succession");
        }
    }
}
