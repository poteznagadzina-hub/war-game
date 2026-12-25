using System;
using System.Collections.Generic;
using WarGame;
using WarGame.Campaign;

namespace CampaignSimTests
{
    internal static class CourtshipAndTournamentTests
    {
        public static void Register(Action<string, Action> run, Func<CongiaWorldBlueprint> getWorld)
        {
            run("Tournament_PassOfArms_StanceTriangleAndEffort", () => TestStanceTriangleAndEffort(getWorld()));
            run("Tournament_FourGovernmentFlavors", () => TestFourGovernmentFlavors(getWorld()));
            run("Tournament_PlayerAndChildEligibility_FlatFeeAndPrize", () => TestPlayerAndChildEligibility(getWorld()));
            run("Tournament_VictoryDedication_BoostsCourtship", () => TestVictoryDedication(getWorld()));
            run("Courtship_LuxuryGifting_CargoAndWarehouse", () => TestLuxuryGifting(getWorld()));
            run("Courtship_RivalSuitor_FirstBloodDuel_NonLethal", () => TestRivalSuitorFirstBloodDuel(getWorld()));
            run("Courtship_Elopement_ZeroDowryAndFeud", () => TestElopement(getWorld()));
            run("CourtshipAndTournament_SaveLoadRoundTrip", () => TestSaveLoadRoundTrip(getWorld()));
        }

        private static CampaignState NewTestCampaign(CongiaWorldBlueprint world, int kingdomId = 3, int seed = 4242)
        {
            CongiaKingdomDef k = world.GetKingdom(kingdomId);
            var sim = new CampaignSimulation(world);
            sim.StartNewCampaign(kingdomId, k.capitalFiefId, "Aldric", "Vanguard", "#8E3B2E", seed);
            DynastySystem.EnsureInitialized(sim.State, sim.Rng);
            EconomySystem.EnsureInitialized(sim.State, world, sim.Rng);
            return sim.State;
        }

        private static DynastyCharacter FindUnmarriedProspect(CampaignState state, DynastyCharacter suitor)
        {
            for (int i = 0; i < state.dynasty.characters.Count; i++)
            {
                DynastyCharacter c = state.dynasty.characters[i];
                if (c == null || !c.isAlive || c.charId == suitor.charId || c.age < 18) continue;
                if (c.gender == suitor.gender) continue;
                if (MarriageAndDivorceEngine.AreCloseKin(suitor, c)) continue;
                if (MarriageAndDivorceEngine.GetActiveMarriageForChar(state, c.charId, true) != null) continue;
                return c;
            }
            // Synthesize a clean unmarried Count-rank prospect in another house
            int otherHouse = -1;
            for (int i = 0; i < state.lords.Count; i++)
                if (state.lords[i] != null && state.lords[i].id != state.playerLordId) { otherHouse = state.lords[i].id; break; }
            var synth = new DynastyCharacter
            {
                charId = state.AllocateId(),
                firstName = "Isolde",
                houseName = "Sterling",
                kingdomId = suitor.kingdomId,
                originHouseLordId = otherHouse,
                gender = suitor.gender == Gender.Male ? Gender.Female : Gender.Male,
                age = 22,
                isAlive = true,
                beauty = 68f,
                nobleRank = NobleRank.Count
            };
            synth.AddTrait(CharacterTrait.Charismatic);
            state.dynasty.characters.Add(synth);
            state.dynasty.InvalidateCaches();
            return synth;
        }

        private static void TestStanceTriangleAndEffort(CongiaWorldBlueprint world)
        {
            TestAssert.Equal(1, TournamentBoutEngine.CompareStance(PassStance.Charge, PassStance.Feint), "Charge > Feint");
            TestAssert.Equal(1, TournamentBoutEngine.CompareStance(PassStance.Feint, PassStance.Brace), "Feint > Brace");
            TestAssert.Equal(1, TournamentBoutEngine.CompareStance(PassStance.Brace, PassStance.Charge), "Brace > Charge");
            TestAssert.Equal(-1, TournamentBoutEngine.CompareStance(PassStance.Feint, PassStance.Charge), "Feint < Charge");
            TestAssert.Equal(0, TournamentBoutEngine.CompareStance(PassStance.Brace, PassStance.Brace), "Tie");

            var lowComp = new TournamentCompetitor { charId = 1, martial = 2, valor = 2, gearBonus = 0f, displayName = "Novice" };
            var highComp = new TournamentCompetitor { charId = 2, martial = 10, valor = 10, gearBonus = 0.04f, displayName = "Knight" };
            float lowW = TournamentBoutEngine.ComputeSweetSpotHalfWidth(lowComp, TournamentFlavor.FeudalJoust, PassKind.Combat);
            float highW = TournamentBoutEngine.ComputeSweetSpotHalfWidth(highComp, TournamentFlavor.FeudalJoust, PassKind.Combat);
            TestAssert.True(highW > lowW, $"Higher Martial/Valor/gear should widen sweet spot ({highW} > {lowW})");

            var t = new TournamentState { tournamentId = 1, flavor = TournamentFlavor.FeudalJoust };
            var bout = new TournamentBout { boutId = 1, compAId = 1, compBId = 2 };
            PassOfArmsSession sess = TournamentBoutEngine.CreateSession(t, bout, highComp, lowComp, new Random(7));
            sess.aiIntentStance = PassStance.Feint;
            sess.aiIntentEffort = PassEffort.Measured;
            sess.telegraphReady = true;

            // Measured builds +1 Momentum (1 -> 2)
            PassResolutionResult p1 = TournamentBoutEngine.ResolvePass(sess, highComp, lowComp, PassStance.Charge, PassEffort.Measured, 0.50f, new Random(8));
            TestAssert.Equal("Counter", p1.stanceOutcome, "Charge counters Feint");
            TestAssert.Equal("Perfect", p1.timingGrade, "0.50 hits exact center");
            TestAssert.Equal(2, p1.playerMomentumAfter, "Measured grants +1 Momentum");

            // Commit spends 2 Momentum (2 -> 0) for boosted damage
            sess.aiIntentStance = PassStance.Feint;
            sess.aiIntentEffort = PassEffort.Measured;
            sess.telegraphReady = true;
            PassResolutionResult p2 = TournamentBoutEngine.ResolvePass(sess, highComp, lowComp, PassStance.Charge, PassEffort.Commit, 0.50f, new Random(9));
            TestAssert.Equal(0, p2.playerMomentumAfter, "Commit consumes 2 Momentum");
            TestAssert.True(p2.playerDamageDealt > p1.playerDamageDealt, "Commit deals more damage than Measured");

            // Flourish boosts Crowd Favor
            PassOfArmsSession sessF = TournamentBoutEngine.CreateSession(t, bout, highComp, lowComp, new Random(11));
            float favorBefore = sessF.playerCrowdFavor;
            PassResolutionResult pf = TournamentBoutEngine.ResolvePass(sessF, highComp, lowComp, PassStance.Charge, PassEffort.Flourish, 0.50f, new Random(12));
            TestAssert.True(pf.playerCrowdFavorAfter >= favorBefore + 25f, "Flourish with clean timing boosts Crowd Favor sharply");

            // Fumble deals reduced dmg compared to Perfect
            PassOfArmsSession sessPerf = TournamentBoutEngine.CreateSession(t, bout, highComp, lowComp, new Random(20));
            PassOfArmsSession sessFum = TournamentBoutEngine.CreateSession(t, bout, highComp, lowComp, new Random(20));
            sessPerf.aiIntentStance = PassStance.Feint; sessPerf.telegraphReady = true;
            sessFum.aiIntentStance = PassStance.Feint; sessFum.telegraphReady = true;
            PassResolutionResult rPerf = TournamentBoutEngine.ResolvePass(sessPerf, highComp, lowComp, PassStance.Charge, PassEffort.Measured, 0.50f, new Random(21));
            PassResolutionResult rFum = TournamentBoutEngine.ResolvePass(sessFum, highComp, lowComp, PassStance.Charge, PassEffort.Measured, 0.02f, new Random(21));
            TestAssert.Equal("Fumble", rFum.timingGrade, "0.02 is Fumble");
            TestAssert.True(rPerf.playerDamageDealt > rFum.playerDamageDealt * 2f, "Perfect far outdamages Fumble");
        }

        private static void TestFourGovernmentFlavors(CongiaWorldBlueprint world)
        {
            TestAssert.Equal(TournamentFlavor.FeudalJoust, TournamentEngine.GetFlavorForPoliticalSystem(PoliticalSystemType.FeudalMonarchy), "Feudal");
            TestAssert.Equal(TournamentFlavor.NomadicSteppeGames, TournamentEngine.GetFlavorForPoliticalSystem(PoliticalSystemType.NomadicClanMeritocracy), "Nomadic");
            TestAssert.Equal(TournamentFlavor.ImperialGrandTrials, TournamentEngine.GetFlavorForPoliticalSystem(PoliticalSystemType.ImperialBureaucracy), "Imperial");
            TestAssert.Equal(TournamentFlavor.MerchantCivicGames, TournamentEngine.GetFlavorForPoliticalSystem(PoliticalSystemType.MerchantRepublic), "Merchant");

            // Nomadic faster timing needle
            var p = new TournamentCompetitor { charId = 1, martial = 5, valor = 8, diplomacy = 10, stewardship = 10 };
            var ai = new TournamentCompetitor { charId = 2, martial = 4, valor = 4, diplomacy = 3, stewardship = 3 };
            PassOfArmsSession nomad = TournamentBoutEngine.CreateSession(
                new TournamentState { tournamentId = 1, flavor = TournamentFlavor.NomadicSteppeGames },
                new TournamentBout { boutId = 1 }, p, ai, new Random(3));
            TestAssert.Approx(TournamentBoutEngine.NomadicNeedleSpeed, nomad.needleSpeed, 0.01f, "Nomadic bar speed 1.45x");

            // Imperial Pass 3 switches to Tactics/Oratory using Diplomacy/Stewardship
            TestAssert.Equal(PassKind.Combat, TournamentBoutEngine.ResolvePassKind(TournamentFlavor.ImperialGrandTrials, 1), "Imperial Pass 1 Combat");
            TestAssert.Equal(PassKind.Combat, TournamentBoutEngine.ResolvePassKind(TournamentFlavor.ImperialGrandTrials, 2), "Imperial Pass 2 Combat");
            TestAssert.Equal(PassKind.TacticsOratory, TournamentBoutEngine.ResolvePassKind(TournamentFlavor.ImperialGrandTrials, 3), "Imperial Pass 3 Oratory");
            TestAssert.Equal("Press Argument", TournamentBoutEngine.GetStanceLabel(PassStance.Charge, PassKind.TacticsOratory), "Imperial stance label");

            // Merchant Civic Games pays Sponsor bonus uncia on championship win
            CampaignState st = NewTestCampaign(world, kingdomId: 2, seed: 515); // Ottermarch (MerchantRepublic)
            LordState player = st.GetPlayerLord();
            DynastyCharacter pHead = st.dynasty.GetHouseHead(player.id);
            pHead.martial = 14; pHead.valor = 14; player.gold = 500f;
            TournamentState mt = TournamentEngine.SpawnTournament(st, world, st.GetKingdom(2), TournamentFlavor.MerchantCivicGames, new Random(1));
            TestAssert.True(TournamentEngine.EnterTournament(st, mt.tournamentId, pHead.charId, new Random(2), out _), "Enter Merchant tourney");
            float goldAfterFee = player.gold;
            TestAssert.Approx(435f, goldAfterFee, 0.5f, "Flat entry fee 65u deducted");
            bool done = false;
            int guard = 0;
            while (!done && guard++ < 5)
            {
                TournamentEngine.AutoResolveNextPlayerBout(st, mt.tournamentId, new Random(10 + guard), out _, out done);
            }
            TestAssert.True(mt.status == TournamentStatus.Completed, "Merchant tournament completed");
            if (mt.championCharId == pHead.charId)
            {
                TestAssert.True(mt.merchantSponsorBonusGold > 0f, "Merchant sponsor bonus paid");
                TestAssert.True(player.gold >= goldAfterFee + mt.prizePoolGold + mt.merchantSponsorBonusGold - 0.5f, "Prize + sponsor gold awarded");
            }
        }

        private static void TestPlayerAndChildEligibility(CongiaWorldBlueprint world)
        {
            CampaignState st = NewTestCampaign(world, kingdomId: 3, seed: 777);
            LordState player = st.GetPlayerLord();
            DynastyCharacter pHead = st.dynasty.GetHouseHead(player.id);
            player.gold = 500f;

            var youngChild = new DynastyCharacter
            {
                charId = st.AllocateId(), firstName = "Pip", houseName = pHead.houseName,
                kingdomId = pHead.kingdomId, originHouseLordId = player.id, fatherCharId = pHead.charId,
                age = 12, isAlive = true, martial = 5, valor = 5
            };
            var teenChild = new DynastyCharacter
            {
                charId = st.AllocateId(), firstName = "Rowan", houseName = pHead.houseName,
                kingdomId = pHead.kingdomId, originHouseLordId = player.id, fatherCharId = pHead.charId,
                age = 15, isAlive = true, martial = 7, valor = 7
            };
            st.dynasty.characters.Add(youngChild);
            st.dynasty.characters.Add(teenChild);
            pHead.childCharIds.Add(youngChild.charId);
            pHead.childCharIds.Add(teenChild.charId);
            st.dynasty.InvalidateCaches();

            List<DynastyCharacter> elig = TournamentEngine.GetEligibleCompetitors(st, player.id);
            TestAssert.True(elig.Exists(c => c.charId == pHead.charId), "Player eligible");
            TestAssert.True(elig.Exists(c => c.charId == teenChild.charId), "15yo child eligible");
            TestAssert.True(!elig.Exists(c => c.charId == youngChild.charId), "12yo child ineligible");

            TournamentState t = TournamentEngine.SpawnTournament(st, world, st.GetKingdom(3), TournamentFlavor.FeudalJoust, new Random(1));
            TestAssert.True(!TournamentEngine.EnterTournament(st, t.tournamentId, youngChild.charId, new Random(2), out _), "Reject <14 child");
            TestAssert.True(TournamentEngine.EnterTournament(st, t.tournamentId, teenChild.charId, new Random(2), out _), "Accept 15yo child");
            TestAssert.Equal(teenChild.charId, t.enteredCharId, "Child recorded as competitor");
            TestAssert.Approx(500f - t.entryFeeGold, player.gold, 0.5f, "Flat entry fee deducted once");
            TestAssert.Equal(8, t.competitors.Count, "8-competitor bracket generated");
        }

        private static void TestVictoryDedication(CongiaWorldBlueprint world)
        {
            CampaignState st = NewTestCampaign(world, kingdomId: 3, seed: 888);
            LordState player = st.GetPlayerLord();
            DynastyCharacter pHead = st.dynasty.GetHouseHead(player.id);
            pHead.spouseCharId = -1;
            DynastyCharacter prospect = FindUnmarriedProspect(st, pHead);
            CourtshipEngine.StartCourtship(st, pHead.charId, prospect.charId, new Random(4), out ActiveCourtshipRecord cFeud, out _);

            float affStart = cFeud.personalAffection;
            float houseStart = cFeud.houseApproval;
            CourtshipEngine.ApplyVictoryDedicationBoost(st, cFeud, TournamentFlavor.FeudalJoust, 60f, out float fAff, out float fHouse);

            float affAfterFeud = cFeud.personalAffection;
            float houseAfterFeud = cFeud.houseApproval;
            TestAssert.True(affAfterFeud > affStart && houseAfterFeud > houseStart, "Dedication surges Affection & House Approval");

            // Compare Feudal 1.5x multiplier vs standard 1.0x
            var cStd = new ActiveCourtshipRecord { status = CourtshipStatus.Active, personalAffection = 20f, houseApproval = 20f, suitorCharId = pHead.charId, prospectCharId = prospect.charId };
            CourtshipEngine.ApplyVictoryDedicationBoost(st, cStd, TournamentFlavor.MerchantCivicGames, 60f, out float sAff, out float sHouse);
            TestAssert.Approx(sAff * 1.5f, fAff, 0.3f, "Feudal Joust gives 1.5x Affection dedication");
            TestAssert.Approx(sHouse * 1.5f, fHouse, 0.3f, "Feudal Joust gives 1.5x House Approval dedication");
        }

        private static void TestLuxuryGifting(CongiaWorldBlueprint world)
        {
            CampaignState st = NewTestCampaign(world, kingdomId: 3, seed: 999);
            LordState player = st.GetPlayerLord();
            DynastyCharacter pHead = st.dynasty.GetHouseHead(player.id);
            pHead.spouseCharId = -1;
            DynastyCharacter prospect = FindUnmarriedProspect(st, pHead);
            CourtshipEngine.StartCourtship(st, pHead.charId, prospect.charId, new Random(1), out ActiveCourtshipRecord court, out _);

            // Put Silk (26, Luxury) in army cargo and Jewelry (63, Luxury) in player fief warehouse, plus Grain (9, Food)
            st.economy.playerArmyCargo.Add(new WarehouseSlot { goodId = 26, quantity = 2f, avgPurchasePrice = 9f });
            st.economy.playerArmyCargo.Add(new WarehouseSlot { goodId = 9, quantity = 3f, avgPurchasePrice = 1f });

            FiefState ownFief = st.GetFiefsOwnedByLord(player.id)[0];
            FiefEconomyState fe = st.economy.GetFiefEconomy(ownFief.fiefId);
            fe.warehouse.Add(new WarehouseSlot { goodId = 63, quantity = 2f, avgPurchasePrice = 31f });

            // Non-luxury rejected
            TestAssert.True(!CourtshipEngine.GiftLuxuryGood(st, world, court.courtshipId, 9, 1f, true, -1, out _, out _, out _), "Reject non-luxury Grain gift");

            // Luxury from Army Cargo consumed
            float aff0 = court.personalAffection;
            TestAssert.True(CourtshipEngine.GiftLuxuryGood(st, world, court.courtshipId, 26, 1f, true, -1, out float sAff, out float sHouse, out _), "Gift Silk from cargo");
            TestAssert.Approx(1f, st.economy.GetPlayerCargoSlot(26).quantity, 0.01f, "Silk qty decremented in cargo");
            TestAssert.True(court.personalAffection > aff0 && sHouse > 0f, "Silk boosted both meters");

            // Luxury from Warehouse consumed (higher value Jewelry > Silk)
            TestAssert.True(CourtshipEngine.GiftLuxuryGood(st, world, court.courtshipId, 63, 1f, false, ownFief.fiefId, out float jAff, out float jHouse, out _), "Gift Jewelry from warehouse");
            TestAssert.Approx(1f, fe.GetWarehouseSlot(63).quantity, 0.01f, "Jewelry qty decremented in warehouse");
            TestAssert.True(jAff > sAff && jHouse > sHouse, "Higher-value Jewelry beats Silk");
        }

        private static void TestRivalSuitorFirstBloodDuel(CongiaWorldBlueprint world)
        {
            CampaignState st = NewTestCampaign(world, kingdomId: 3, seed: 1234);
            LordState player = st.GetPlayerLord();
            DynastyCharacter pHead = st.dynasty.GetHouseHead(player.id);
            pHead.spouseCharId = -1;
            DynastyCharacter prospect = FindUnmarriedProspect(st, pHead);
            CourtshipEngine.StartCourtship(st, pHead.charId, prospect.charId, new Random(5), out ActiveCourtshipRecord court, out _);

            TestAssert.True(court.rivals.Count > 0, "Desirable prospect attracts at least 1 Rival Suitor");
            RivalSuitorState rv = court.rivals[0];
            DynastyCharacter rivalChar = st.dynasty.GetCharacter(rv.rivalCharId);
            int squadCountBefore = player.army.GetActiveSquadCount();

            PendingRivalDuelRecord duel = CourtshipEngine.CreateFirstBloodDuel(st, world, court.courtshipId, rv.rivalCharId, out PendingEncounter enc, out _);
            TestAssert.NotNull(duel, "PendingRivalDuelRecord created");
            TestAssert.Equal(EncounterKind.ClanDuel, enc.kind, "Uses ClanDuel encounter kind");

            CampaignBattleContext ctx = CampaignBattleBridge.BuildBattleContext(st, world, enc, null);
            TestAssert.True(ctx.isNonLethalFirstBloodDuel, "Context flagged non-lethal First-Blood Duel");

            var winRes = new CampaignBattleResult
            {
                encounterId = enc.encounterId,
                playerWon = true,
                survivingPlayerSquadHpRatios = new List<float> { 0.1f },
                survivingPlayerCommanderHpRatio = 0.8f
            };
            CampaignBattleBridge.ApplyBattleOutcome(st, world, ctx, winRes);

            TestAssert.True(rivalChar.isAlive, "Non-lethal: rival remains alive");
            TestAssert.True(rivalChar.isWounded, "Defeated rival is wounded");
            TestAssert.True(rv.withdrawn, "Defeated rival withdraws from courtship");
            TestAssert.Equal(squadCountBefore, player.army.GetActiveSquadCount(), "No warhost casualties applied");
            CharacterBond bond = st.dynasty.FindBond(pHead.charId, rivalChar.charId);
            TestAssert.True(bond != null && bond.HasBond(BondType.Rival), "Rival bond created");
        }

        private static void TestElopement(CongiaWorldBlueprint world)
        {
            CampaignState st = NewTestCampaign(world, kingdomId: 3, seed: 5678);
            LordState player = st.GetPlayerLord();
            DynastyCharacter pHead = st.dynasty.GetHouseHead(player.id);
            pHead.spouseCharId = -1;
            DynastyCharacter prospect = FindUnmarriedProspect(st, pHead);
            CourtshipEngine.StartCourtship(st, pHead.charId, prospect.charId, new Random(9), out ActiveCourtshipRecord court, out _);

            // Locked while Affection < 100
            court.personalAffection = 90f;
            court.houseApproval = 10f;
            TestAssert.True(!court.CanElope, "Cannot elope below 100 affection");
            TestAssert.True(!CourtshipEngine.Elope(st, world, court.courtshipId, out _, out _), "Elope rejected below 100 affection");

            // Unlocked when Affection == 100 and House Approval < 35
            court.personalAffection = 100f;
            court.houseApproval = 15f;
            TestAssert.True(court.CanElope, "Can elope when Affection maxed & House rejected");

            float goldBefore = player.gold;
            int relBefore = st.GetLord(court.prospectHouseLordId)?.GetRelation(player.id) ?? 0;
            int feudsBefore = st.dynasty.bloodFeuds.Count;

            TestAssert.True(CourtshipEngine.Elope(st, world, court.courtshipId, out MarriageContract mc, out _), "Elope succeeds");
            TestAssert.NotNull(mc, "Marriage contract sealed");
            TestAssert.Approx(0f, mc.dowryGold, 0.01f, "Zero dowry on elopement");
            TestAssert.Approx(goldBefore, player.gold, 0.01f, "No gold paid or bride-price awarded");
            TestAssert.Equal(CourtshipStatus.Eloped, court.status, "Courtship marked Eloped");
            TestAssert.True(st.dynasty.bloodFeuds.Count > feudsBefore, "Blood feud created");
            if (court.prospectHouseLordId > 0 && court.prospectHouseLordId != player.id)
            {
                int relAfter = st.GetLord(court.prospectHouseLordId).GetRelation(player.id);
                TestAssert.True(relAfter <= relBefore - 30, "Heavy House relation penalty inflicted");
            }
        }

        private static void TestSaveLoadRoundTrip(CongiaWorldBlueprint world)
        {
            CampaignState st = NewTestCampaign(world, kingdomId: 3, seed: 2468);
            LordState player = st.GetPlayerLord();
            DynastyCharacter pHead = st.dynasty.GetHouseHead(player.id);
            pHead.spouseCharId = -1;
            DynastyCharacter prospect = FindUnmarriedProspect(st, pHead);
            CourtshipEngine.StartCourtship(st, pHead.charId, prospect.charId, new Random(2), out ActiveCourtshipRecord court, out _);
            court.personalAffection = 73.5f;
            court.houseApproval = 41.0f;

            TournamentState t = TournamentEngine.SpawnTournament(st, world, st.GetKingdom(3), TournamentFlavor.ImperialGrandTrials, new Random(3));
            player.gold = 500f;
            TournamentEngine.EnterTournament(st, t.tournamentId, pHead.charId, new Random(4), out _);
            TournamentEngine.StartOrGetActiveBoutSession(st, t.tournamentId, new Random(5));

            string json = CampaignSaveStore.SerializeToJson(st, false);
            CampaignState loaded = CampaignSaveStore.DeserializeFromJson(json);
            TestAssert.NotNull(loaded, "Deserialized state");
            ActiveCourtshipRecord lCourt = CourtshipEngine.GetCourtshipById(loaded, court.courtshipId);
            TestAssert.NotNull(lCourt, "Courtship survived round-trip");
            TestAssert.Approx(73.5f, lCourt.personalAffection, 0.1f, "Affection preserved");
            TestAssert.Approx(41.0f, lCourt.houseApproval, 0.1f, "House approval preserved");
            TournamentState lT = TournamentEngine.GetTournamentById(loaded, t.tournamentId);
            TestAssert.NotNull(lT, "Tournament survived round-trip");
            TestAssert.Equal(TournamentFlavor.ImperialGrandTrials, lT.flavor, "Flavor preserved");
            TestAssert.True(lT.hasActiveBoutSession && lT.activeBoutSession != null, "Active Pass-of-Arms session preserved");
        }
    }
}
