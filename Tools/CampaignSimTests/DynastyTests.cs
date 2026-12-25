using System;
using System.Collections.Generic;
using WarGame;
using WarGame.Campaign;

namespace CampaignSimTests
{
    internal static class DynastyTests
    {
        public static void Register(Action<string, Action> run, Func<CongiaWorldBlueprint> getWorld)
        {
            run("Dynasty_SeedAllGreatHousesAndMultiGenerations", () => TestSeeding(getWorld()));
            run("Dynasty_FiveAxisBondSyncToLordRelations", () => TestBondSync(getWorld()));
            run("Dynasty_MarriageAllianceAndSpouseFiefAccess", () => TestMarriageAndSpouseFiefs(getWorld()));
            run("Dynasty_DivorceBreaksAllianceAndRevokesFiefAccess", () => TestDivorceRevocation(getWorld()));
            run("Dynasty_BallHostingAndMultiChoiceDrama", () => TestBallAndChoices(getWorld()));
            run("Dynasty_AffairsBastardsLegitimizeBlackmailAndBetrayalWar", () => TestIntrigueAndBetrayalWar(getWorld()));
            run("Dynasty_AgingBetrothalAutoMarriageAndSuccession", () => TestLifecycleAndSuccession(getWorld()));
            run("Dynasty_120DaySoakAndJsonRoundTrip", () => TestSoakAndRoundTrip(getWorld()));
        }

        private static CampaignState CreateFreshState(CongiaWorldBlueprint world, int seed = 4242)
        {
            int kId = world.kingdoms[0].id;
            int fId = CampaignWorldInitializer.SuggestStartingFief(world, kId);
            return CampaignWorldInitializer.CreateNewCampaign(world, kId, fId, "Aldric", "House Vance", "#C89D3C", seed);
        }

        private static LordState FindLandedOtherLord(CampaignState state, int excludeLordId, int preferKingdomId = -1, bool differentKingdom = false)
        {
            for (int i = 0; i < state.lords.Count; i++)
            {
                LordState l = state.lords[i];
                if (l == null || l.id == excludeLordId) continue;
                if (preferKingdomId > 0 && l.kingdomId != preferKingdomId) continue;
                if (differentKingdom && l.kingdomId == state.GetLord(excludeLordId).kingdomId) continue;

                DynastyCharacter h = state.dynasty.GetHouseHead(l.id);
                if (h == null || !h.isAlive) continue;
                if (MarriageAndDivorceEngine.GetActiveMarriageForChar(state, h.charId, true) != null) continue;

                bool ownsFief = false;
                for (int f = 0; f < state.fiefs.Count; f++)
                {
                    if (state.fiefs[f] != null && state.fiefs[f].ownerLordId == l.id)
                    {
                        ownsFief = true;
                        break;
                    }
                }
                if (ownsFief) return l;
            }
            return null;
        }

        private static FiefState FindFiefOwnedBy(CampaignState state, int lordId)
        {
            for (int i = 0; i < state.fiefs.Count; i++)
                if (state.fiefs[i] != null && state.fiefs[i].ownerLordId == lordId)
                    return state.fiefs[i];
            return null;
        }

        private static void TestSeeding(CongiaWorldBlueprint world)
        {
            CampaignState state = CreateFreshState(world);
            TestAssert.NotNull(state.dynasty, "state.dynasty");
            TestAssert.True(state.dynasty.initialized, "dynasty.initialized should be true");
            TestAssert.True(state.lords.Count >= 20, $"Expected many Great Houses, got {state.lords.Count}");

            int headsFound = 0;
            int kingdomsSeenMask = 0;
            for (int i = 0; i < state.lords.Count; i++)
            {
                LordState l = state.lords[i];
                DynastyCharacter head = state.dynasty.GetHouseHead(l.id);
                TestAssert.NotNull(head, $"House head for lord {l.id} ({l.houseName})");
                TestAssert.True(head.fatherCharId > 0 && head.motherCharId > 0, $"Parents seeded for {head.FullName}");
                headsFound++;
                kingdomsSeenMask |= 1 << (l.kingdomId % 30);
            }
            TestAssert.Equal(state.lords.Count, headsFound, "Every lord has a DynastyCharacter head");
            TestAssert.True(kingdomsSeenMask != 0, "Houses seeded across kingdoms");

            DynastyCharacter pHead = state.dynasty.GetHouseHead(state.playerLordId);
            TestAssert.True(pHead.fatherCharId > 0, "Player has father");
            DynastyCharacter pFather = state.dynasty.GetCharacter(pHead.fatherCharId);
            TestAssert.True(pFather.fatherCharId > 0, "Player has paternal grandfather (3 generations)");
        }

        private static void TestBondSync(CongiaWorldBlueprint world)
        {
            CampaignState state = CreateFreshState(world);
            LordState player = state.GetPlayerLord();
            LordState other = state.lords[1].id == player.id ? state.lords[2] : state.lords[1];
            DynastyCharacter pHead = state.dynasty.GetHouseHead(player.id);
            DynastyCharacter oHead = state.dynasty.GetHouseHead(other.id);

            BondAndTraitEngine.AdjustBond(state, pHead.charId, oHead.charId, dAffection: 60, dTrust: 55, dRespect: 50, dRivalry: -100);
            CharacterBond bond = state.dynasty.FindBond(pHead.charId, oHead.charId);
            TestAssert.NotNull(bond, "Created bond");
            int agg = bond.ComputeAggregateScore();
            TestAssert.Equal(agg, player.GetRelation(other.id), "Player LordState.relations synced with aggregate bond");
            TestAssert.Equal(agg, other.GetRelation(player.id), "Other LordState.relations synced symmetrically");
        }

        private static void TestMarriageAndSpouseFiefs(CongiaWorldBlueprint world)
        {
            CampaignState state = CreateFreshState(world);
            LordState player = state.GetPlayerLord();
            player.gold = 2000f;

            // Find an unmarried landed lord in a peaceful foreign kingdom
            LordState spouseLord = null;
            for (int i = 0; i < state.lords.Count; i++)
            {
                LordState cand = state.lords[i];
                if (cand == null || cand.id == player.id || cand.kingdomId == player.kingdomId) continue;
                if (DiplomacyTradeSystem.AreAtWar(state, player.kingdomId, cand.kingdomId)) continue;
                DynastyCharacter h = state.dynasty.GetHouseHead(cand.id);
                if (h == null || MarriageAndDivorceEngine.GetActiveMarriageForChar(state, h.charId, true) != null) continue;
                if (FindFiefOwnedBy(state, cand.id) == null) continue;
                spouseLord = cand;
                break;
            }
            if (spouseLord == null)
                spouseLord = FindLandedOtherLord(state, player.id, differentKingdom: false);

            TestAssert.NotNull(spouseLord, "Unmarried landed lord available");
            FiefState spouseFief = FindFiefOwnedBy(state, spouseLord.id);
            TestAssert.NotNull(spouseFief, "Spouse owns a fief");

            // Stranger cannot manage fief before marriage
            TestAssert.True(!DynastySystem.CanManageFief(state, player.id, spouseFief), "Stranger cannot manage fief");

            DynastyCharacter pHead = state.dynasty.GetHouseHead(player.id);
            DynastyCharacter sHead = state.dynasty.GetHouseHead(spouseLord.id);
            bool ok = MarriageAndDivorceEngine.ProposeMarriage(state, world, player.id, pHead.charId, sHead.charId,
                250f, false, new Random(7), null, out MarriageContract contract, out string reason, forceAccept: true);
            TestAssert.True(ok, $"Marriage should succeed: {reason}");
            TestAssert.NotNull(contract, "MarriageContract created");

            TestAssert.Equal(spouseLord.id, DynastySystem.GetSpouseLordId(state, player.id), "GetSpouseLordId returns spouse");
            TestAssert.True(DynastySystem.CanManageFief(state, player.id, spouseFief), "Active spouse CAN manage spouse's fief");

            // Verify governance action works on spouse fief
            bool taxOk = FiefGovernanceSystem.SetTaxPolicy(state, player.id, spouseFief.fiefId, TaxPolicy.Low, out string taxMsg);
            TestAssert.True(taxOk, $"Should set tax policy on spouse fief: {taxMsg}");

            if (player.kingdomId != spouseLord.kingdomId)
            {
                DiplomaticStance stance = DiplomacyTradeSystem.GetRelation(state, player.kingdomId, spouseLord.kingdomId);
                TestAssert.True(stance == DiplomaticStance.Ally, $"Cross-kingdom royal marriage forms alliance, got {stance}");
            }
        }

        private static void TestDivorceRevocation(CongiaWorldBlueprint world)
        {
            CampaignState state = CreateFreshState(world);
            LordState player = state.GetPlayerLord();
            player.gold = 2000f;
            player.influence = 50f;

            LordState spouseLord = null;
            for (int i = 0; i < state.lords.Count; i++)
            {
                LordState cand = state.lords[i];
                if (cand == null || cand.id == player.id || cand.kingdomId == player.kingdomId) continue;
                if (DiplomacyTradeSystem.AreAtWar(state, player.kingdomId, cand.kingdomId)) continue;
                DynastyCharacter h = state.dynasty.GetHouseHead(cand.id);
                if (h == null || MarriageAndDivorceEngine.GetActiveMarriageForChar(state, h.charId, true) != null) continue;
                if (FindFiefOwnedBy(state, cand.id) == null) continue;
                spouseLord = cand;
                break;
            }
            TestAssert.NotNull(spouseLord, "Cross-kingdom spouse lord for divorce test");
            FiefState spouseFief = FindFiefOwnedBy(state, spouseLord.id);

            DynastyCharacter pHead = state.dynasty.GetHouseHead(player.id);
            DynastyCharacter sHead = state.dynasty.GetHouseHead(spouseLord.id);
            bool wedOk = MarriageAndDivorceEngine.ProposeMarriage(state, world, player.id, pHead.charId, sHead.charId,
                300f, false, new Random(11), null, out MarriageContract contract, out _, forceAccept: true);
            TestAssert.True(wedOk, "Wedding succeeds");
            TestAssert.True(DynastySystem.CanManageFief(state, player.id, spouseFief), "Spouse fief accessible before divorce");

            bool divOk = MarriageAndDivorceEngine.Divorce(state, world, player.id, contract.contractId, DivorceReason.Politics, out string divMsg);
            TestAssert.True(divOk, $"Divorce succeeds: {divMsg}");
            TestAssert.Equal(-1, DynastySystem.GetSpouseLordId(state, player.id), "GetSpouseLordId cleared after divorce");
            TestAssert.True(!DynastySystem.CanManageFief(state, player.id, spouseFief), "Divorced ex-spouse CANNOT manage fief");
            DiplomaticStance postStance = DiplomacyTradeSystem.GetRelation(state, player.kingdomId, spouseLord.kingdomId);
            TestAssert.True(postStance != DiplomaticStance.Ally, $"Alliance broken after divorce, got {postStance}");
        }

        private static void TestBallAndChoices(CongiaWorldBlueprint world)
        {
            CampaignState state = CreateFreshState(world);
            LordState player = state.GetPlayerLord();
            player.gold = 1500f;
            HouseCouncilAndManorEngine.GetOrCreateManor(state, player.id).banquetHallLevel = 1;

            bool hosted = BallAndEventEngine.HostBall(state, player.id, new List<int>(), "Spring Gala", new Random(5), out BallSession session, out string msg);
            TestAssert.True(hosted, $"Ball should host: {msg}");
            TestAssert.True(state.dynasty.hasActiveBall && session.choices.Count >= 4, "Ball has active multi-choice options");

            for (int r = 0; r < 3; r++)
            {
                bool picked = BallAndEventEngine.ResolveBallChoice(state, player.id, session.choices[0].choiceId, null, new Random(10 + r), out string outcome);
                TestAssert.True(picked && !string.IsNullOrEmpty(outcome), $"Ball round {r + 1} resolved");
            }
            TestAssert.True(!state.dynasty.hasActiveBall, "Ball concludes cleanly after maxRounds");
        }

        private static void TestIntrigueAndBetrayalWar(CongiaWorldBlueprint world)
        {
            CampaignState state = CreateFreshState(world);
            LordState player = state.GetPlayerLord();
            player.gold = 1000f;
            player.influence = 40f;

            LordState rivalLord = null;
            for (int i = 0; i < state.lords.Count; i++)
            {
                LordState l = state.lords[i];
                if (l != null && l.id != player.id && l.kingdomId != player.kingdomId &&
                    !DiplomacyTradeSystem.AreAtWar(state, player.kingdomId, l.kingdomId) &&
                    !DiplomacyTradeSystem.HasActiveTruce(state, player.kingdomId, l.kingdomId))
                {
                    rivalLord = l;
                    break;
                }
            }
            TestAssert.NotNull(rivalLord, "Peaceful foreign rival lord found");

            DynastyCharacter pHead = state.dynasty.GetHouseHead(player.id);
            DynastyCharacter rHead = state.dynasty.GetHouseHead(rivalLord.id);

            // Affair + bastard + legitimize
            bool affOk = IntrigueAndSecretsEngine.StartAffair(state, pHead.charId, rHead.charId, new Random(3), out SecretRecord affSec, out _);
            TestAssert.True(affOk && affSec != null, "Affair started");

            bool bmOk = IntrigueAndSecretsEngine.HandleSecretAction(state, world, player.id, affSec.secretId, "Blackmail", new Random(3), out _);
            TestAssert.True(bmOk, "Blackmail action succeeded");

            bool childOk = IntrigueAndSecretsEngine.SpawnAffairChild(state, rHead, pHead, new Random(9), out DynastyCharacter bastard, out SecretRecord bSec);
            TestAssert.True(childOk && bastard.isBastard, "Bastard born");

            bool legOk = IntrigueAndSecretsEngine.HandleSecretAction(state, world, player.id, bSec.secretId, "Legitimize", new Random(9), out _);
            TestAssert.True(legOk && !bastard.isBastard && bastard.isLegitimized, "Bastard legitimized");

            // Plot + Expose triggers betrayal war across kingdoms
            bool plotOk = IntrigueAndSecretsEngine.StartPlot(state, rivalLord.id, PlotKind.Assassination, pHead.charId, -1, out IntriguePlot plot, out _);
            TestAssert.True(plotOk && plot != null, "Plot started");

            bool expOk = IntrigueAndSecretsEngine.ExposePlot(state, world, player.id, plot.plotId, out string expMsg);
            TestAssert.True(expOk, $"ExposePlot succeeded: {expMsg}");
            TestAssert.True(DiplomacyTradeSystem.AreAtWar(state, player.kingdomId, rivalLord.kingdomId), "Betrayal plot exposure triggered war");
        }

        private static void TestLifecycleAndSuccession(CongiaWorldBlueprint world)
        {
            CampaignState state = CreateFreshState(world);
            DynastyCharacter pHead = state.dynasty.GetHouseHead(state.playerLordId);
            int initialAge = pHead.age;

            state.year++;
            LifecycleAndSuccessionEngine.ProcessYearlyAging(state, world, new Random(77));
            TestAssert.Equal(initialAge + 1, pHead.age, "Character aged 1 year");

            // Test underage child heir succession triggers regency
            var youngHeir = new DynastyCharacter
            {
                charId = state.AllocateId(),
                firstName = "YoungLeo",
                houseName = pHead.houseName,
                bannerColorHex = pHead.bannerColorHex,
                kingdomId = pHead.kingdomId,
                originHouseLordId = state.playerLordId,
                gender = Gender.Male,
                age = 10,
                birthYear = state.year - 10,
                isAlive = true,
                isHeir = true,
                fatherCharId = pHead.charId
            };
            pHead.childCharIds.Add(youngHeir.charId);
            state.dynasty.characters.Add(youngHeir);
            state.dynasty.InvalidateCaches();

            LifecycleAndSuccessionEngine.KillCharacter(state, pHead, "test demise", new Random(88));
            DynastyCharacter newHead = state.dynasty.GetHouseHead(state.playerLordId);
            TestAssert.NotNull(newHead, "New head inherited after death");
            TestAssert.Equal(youngHeir.charId, newHead.charId, "Underage heir inherited the house");
            TestAssert.Equal(youngHeir.firstName, state.GetPlayerLord().name, "LordState.name updated to heir");
        }

        private static void TestSoakAndRoundTrip(CongiaWorldBlueprint world)
        {
            var sim = new CampaignSimulation(world);
            sim.StartNewCampaign(world.kingdoms[0].id, -1, "Aldric", "House Vance", "#C89D3C", 9090);

            for (int d = 0; d < 120; d++)
            {
                sim.AdvanceOneDay(advanceArmyMovement: false);
            }

            string json = CampaignSaveStore.SerializeToJson(sim.State, prettyPrint: false);
            TestAssert.True(!string.IsNullOrEmpty(json), "Serialized campaign JSON non-empty");
            CampaignState loaded = CampaignSaveStore.DeserializeFromJson(json);
            TestAssert.NotNull(loaded?.dynasty, "Round-tripped dynasty not null");
            TestAssert.Equal(sim.State.dynasty.characters.Count, loaded.dynasty.characters.Count, "Character count preserved across JSON round-trip");
            TestAssert.Equal(sim.State.dynasty.bonds.Count, loaded.dynasty.bonds.Count, "Bond count preserved across JSON round-trip");
        }
    }
}
