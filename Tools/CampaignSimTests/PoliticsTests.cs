using System;
using System.Collections.Generic;
using System.Linq;
using WarGame;
using WarGame.Campaign;

namespace CampaignSimTests
{
    internal static class PoliticsTests
    {
        public static void Register(Action<string, Action> run, Func<CongiaWorldBlueprint> getWorld)
        {
            run("Politics_FeudalMonarchy_CouncilVoteAndRulerVeto", () => TestFeudalMonarchy(getWorld()));
            run("Politics_ImperialBureaucracy_PetitionAndCharter", () => TestImperialBureaucracy(getWorld()));
            run("Politics_MerchantRepublic_SealedAuctionRefundsAndDogeElection", () => TestMerchantRepublic(getWorld()));
            run("Politics_NomadicClanMeritocracy_RightOfConquestAndClanChallenges", () => TestNomadicClanMeritocracy(getWorld()));
            run("Politics_LawReform_TaxLaw_Lobby_Factions_Independence_ClaimThrone", () => TestReformsFactionsAndSovereignty(getWorld()));
        }

        private static int FindForeignFief(CongiaWorldBlueprint world, int kingdomId)
        {
            foreach (var f in world.fiefs)
                if (f.initialKingdomId != kingdomId) return f.id;
            return world.fiefs[0].id;
        }

        private static void TestFeudalMonarchy(CongiaWorldBlueprint world)
        {
            // Kingdom 4 (Hazelshore) is FeudalMonarchy by default
            int startFief = CampaignWorldInitializer.SuggestStartingFief(world, 4);
            var state = CampaignWorldInitializer.CreateNewCampaign(world, 4, startFief, "Aldric", "House Hawk", "#A03020", 201);
            var kingdom = state.GetKingdom(4);
            TestAssert.Equal(PoliticalSystemType.FeudalMonarchy, kingdom.politicalSystem, "K4 FeudalMonarchy");

            var player = state.GetPlayerLord();
            player.influence = 150f;
            player.renown = 120f;

            // Give player high war contribution on a foreign fief to guarantee nomination
            int targetFiefId = FindForeignFief(world, 4);
            var fief = state.GetFief(targetFiefId);
            fief.AddWarContribution(player.id, 90f);

            var motion = PoliticsSystem.QueueAnnexedFiefDistribution(state, world, targetFiefId, 4, player.id);
            TestAssert.NotNull(motion, "Feudal FiefGrant motion created");
            TestAssert.Equal(MotionType.FiefGrant, motion.motionType, "MotionType.FiefGrant");
            TestAssert.True(motion.nomineeLordIds.Count >= 1 && motion.nomineeLordIds.Count <= 3, "1..3 nominees");
            TestAssert.True(motion.nomineeLordIds.Contains(player.id), "Player nominated by war contribution");

            // Player votes for self with Influence
            int playerIdx = motion.nomineeLordIds.IndexOf(player.id);
            bool voted = PoliticsSystem.CastVote(state, motion.motionId, player.id, playerIdx, 30f, out string voteMsg);
            TestAssert.True(voted, "Feudal CastVote failed: " + voteMsg);

            // Tick motion to completion
            var rng = new Random(42);
            for (int d = 0; d < PoliticsSystem.FiefGrantMotionDays + 1; d++)
            {
                state.AdvanceCalendarDay();
                PoliticsSystem.DailyTick(state, world, rng, null);
            }
            TestAssert.True(motion.resolved, "Feudal motion resolved after 10 days");
            TestAssert.True(motion.nomineeLordIds.Contains(fief.ownerLordId), "Winner is one of the nominees");

            // Now test RulerVetoOverride on a second annexed fief
            int targetFief2 = -1;
            foreach (var f in world.fiefs)
            {
                if (f.initialKingdomId != 4 && f.id != targetFiefId) { targetFief2 = f.id; break; }
            }
            var fief2 = state.GetFief(targetFief2);
            var motion2 = PoliticsSystem.QueueAnnexedFiefDistribution(state, world, targetFief2, 4, player.id);
            TestAssert.NotNull(motion2, "Second Feudal motion");
            TestAssert.True(motion2.nomineeLordIds.Count >= 2, "At least 2 nominees for veto test");
            int chosenIdx = motion2.nomineeLordIds.Count - 1;
            int chosenLordId = motion2.nomineeLordIds[chosenIdx];
            var ruler = state.GetLord(kingdom.rulerLordId);
            ruler.influence = 100f;
            bool vetoed = PoliticsSystem.RulerVetoOverride(state, motion2.motionId, ruler.id, chosenIdx, out string vetoMsg);
            TestAssert.True(vetoed, "RulerVetoOverride failed: " + vetoMsg);
            TestAssert.True(motion2.resolved, "Vetoed motion resolved immediately");
            TestAssert.Equal(chosenLordId, fief2.ownerLordId, "Vetoed fief awarded to ruler's pick");
        }

        private static void TestImperialBureaucracy(CongiaWorldBlueprint world)
        {
            // Kingdom 1 (Balboland) is ImperialBureaucracy
            int startFief = CampaignWorldInitializer.SuggestStartingFief(world, 1);
            var state = CampaignWorldInitializer.CreateNewCampaign(world, 1, startFief, "Julian", "House Vane", "#884466", 202);
            var kingdom = state.GetKingdom(1);
            TestAssert.Equal(PoliticalSystemType.ImperialBureaucracy, kingdom.politicalSystem, "K1 ImperialBureaucracy");

            var player = state.GetPlayerLord();
            player.imperialMerit = 80f;
            player.influence = 100f;
            player.gold = 2000f;
            float treasuryBefore = kingdom.treasury;

            int targetFiefId = FindForeignFief(world, 1);
            var motion = PoliticsSystem.QueueAnnexedFiefDistribution(state, world, targetFiefId, 1, kingdom.rulerLordId);
            TestAssert.NotNull(motion, "Imperial Appointment Review motion created");
            TestAssert.True(motion.nomineeLordIds.Contains(player.id), "Player included in Imperial appointment nominees");

            bool petOk = PoliticsSystem.PetitionCrown(state, motion.motionId, player.id, 40f, out string petMsg);
            TestAssert.True(petOk, "PetitionCrown failed: " + petMsg);
            TestAssert.Approx(60f, player.influence, 0.01f, "Influence deducted after PetitionCrown");

            bool charterOk = PoliticsSystem.BuyImperialCharter(state, motion.motionId, player.id, 600f, out string chMsg);
            TestAssert.True(charterOk, "BuyImperialCharter failed: " + chMsg);
            TestAssert.Approx(1400f, player.gold, 0.01f, "Gold deducted after BuyImperialCharter");
            TestAssert.Approx(treasuryBefore + 600f, kingdom.treasury, 0.01f, "Charter gold credited to imperial treasury");

            // Boost ruler relation so player wins decisively
            state.GetLord(kingdom.rulerLordId).SetRelation(player.id, 90);
            player.SetRelation(kingdom.rulerLordId, 90);

            var rng = new Random(99);
            for (int d = 0; d < PoliticsSystem.FiefGrantMotionDays + 1; d++)
            {
                state.AdvanceCalendarDay();
                PoliticsSystem.DailyTick(state, world, rng, null);
            }

            TestAssert.True(motion.resolved, "Imperial motion resolved");
            TestAssert.Equal(player.id, state.GetFief(targetFiefId).ownerLordId, "Player won Imperial Appointment");
        }

        private static void TestMerchantRepublic(CongiaWorldBlueprint world)
        {
            // Kingdom 2 (Pikeland) is MerchantRepublic
            int startFief = CampaignWorldInitializer.SuggestStartingFief(world, 2);
            var state = CampaignWorldInitializer.CreateNewCampaign(world, 2, startFief, "Torin", "House Gold", "#226688", 203);
            var kingdom = state.GetKingdom(2);
            TestAssert.Equal(PoliticalSystemType.MerchantRepublic, kingdom.politicalSystem, "K2 MerchantRepublic");

            var lords = state.GetLordsInKingdom(2);
            TestAssert.True(lords.Count >= 3, "At least 3 lords in Merchant Republic");
            var player = state.GetPlayerLord();
            var rival1 = lords.First(l => l.id != player.id && !l.isRuler);
            var rival2 = lords.First(l => l.id != player.id && l.id != rival1.id);

            player.gold = 3000f;
            player.influence = 80f;
            rival1.gold = 1500f;
            rival2.gold = 1500f;

            // Keep all other AI lords broke so only controlled bidders participate
            foreach (var l in lords)
            {
                if (l.id != player.id && l.id != rival1.id && l.id != rival2.id)
                {
                    l.gold = 0f;
                    l.influence = 0f;
                }
            }

            int targetFiefId = FindForeignFief(world, 2);
            var motion = PoliticsSystem.QueueAnnexedFiefDistribution(state, world, targetFiefId, 2, player.id);
            TestAssert.NotNull(motion, "Republic Sealed Auction motion created");

            float treasuryBefore = kingdom.treasury;

            // Rival1 bids 300, Rival2 bids 450, Player bids 1500 + 40 Inf -> Player wins, Rival1 & Rival2 MUST get 100% refund!
            TestAssert.True(PoliticsSystem.SubmitRepublicBid(state, motion.motionId, rival1.id, 300f, 0f, out string r1m), "Rival1 bid: " + r1m);
            TestAssert.True(PoliticsSystem.SubmitRepublicBid(state, motion.motionId, rival2.id, 450f, 0f, out string r2m), "Rival2 bid: " + r2m);
            TestAssert.True(PoliticsSystem.SubmitRepublicBid(state, motion.motionId, player.id, 1500f, 40f, out string pm), "Player bid: " + pm);

            // Check escrow deducted immediately
            TestAssert.Approx(1200f, rival1.gold, 0.01f, "Rival1 escrow deducted");
            TestAssert.Approx(1050f, rival2.gold, 0.01f, "Rival2 escrow deducted");
            TestAssert.Approx(1500f, player.gold, 0.01f, "Player escrow deducted");

            var rng = new Random(123);
            for (int d = 0; d < PoliticsSystem.FiefGrantMotionDays + 1; d++)
            {
                state.AdvanceCalendarDay();
                PoliticsSystem.DailyTick(state, world, rng, null);
            }

            TestAssert.True(motion.resolved, "Auction resolved");
            TestAssert.Equal(player.id, state.GetFief(targetFiefId).ownerLordId, "Highest bidder won fief");
            // Check 100% refund to losers!
            TestAssert.Approx(1500f, rival1.gold, 0.01f, "Losing bidder Rival1 got 100% gold refund");
            TestAssert.Approx(1500f, rival2.gold, 0.01f, "Losing bidder Rival2 got 100% gold refund");
            // Winning gold went to kingdom treasury (at least +1500f)
            TestAssert.True(kingdom.treasury >= treasuryBefore + 1499.9f,
                $"Republic treasury should receive winning 1500u bid (before={treasuryBefore}, after={kingdom.treasury})");

            // Test 4-year Republic Doge election
            int oldElectionDay = kingdom.nextElectionDay;
            state.totalDays = Math.Max(state.totalDays, kingdom.nextElectionDay);
            PoliticsSystem.DailyTick(state, world, rng, null);
            TestAssert.True(kingdom.nextElectionDay > oldElectionDay,
                $"Republic Doge election should reschedule nextElectionDay (old={oldElectionDay}, new={kingdom.nextElectionDay})");
            var electedRuler = state.GetLord(kingdom.rulerLordId);
            TestAssert.NotNull(electedRuler, "Elected Doge exists");
            TestAssert.True(electedRuler.isRuler, "Elected Doge has isRuler=true");
        }

        private static void TestNomadicClanMeritocracy(CongiaWorldBlueprint world)
        {
            // Kingdom 5 (Ippolitana) is NomadicClanMeritocracy
            int startFief = CampaignWorldInitializer.SuggestStartingFief(world, 5);
            var state = CampaignWorldInitializer.CreateNewCampaign(world, 5, startFief, "Temujin", "Clan Wolf", "#CCAA22", 204);
            var kingdom = state.GetKingdom(5);
            TestAssert.Equal(PoliticalSystemType.NomadicClanMeritocracy, kingdom.politicalSystem, "K5 NomadicClanMeritocracy");

            var player = state.GetPlayerLord();
            player.renown = 10f; // Clan Domain Limit = 2 + (10 / 35) = 2
            TestAssert.Equal(2, PoliticsSystem.GetClanDomainLimit(player), "ClanDomainLimit at renown 10");

            // Right of Conquest: immediately awards fief with NO motion!
            var foreignFiefs = world.fiefs.Where(f => f.initialKingdomId != 5).Take(4).Select(f => f.id).ToList();

            var m1 = PoliticsSystem.QueueAnnexedFiefDistribution(state, world, foreignFiefs[0], 5, player.id);
            TestAssert.True(m1 == null, "Nomadic Right of Conquest returns null motion (instant award)");
            TestAssert.Equal(player.id, state.GetFief(foreignFiefs[0]).ownerLordId, "Player immediately received fief 1");

            // 3rd fief exceeds domain limit (2) -> spawns ClanChallengeEvent!
            PoliticsSystem.QueueAnnexedFiefDistribution(state, world, foreignFiefs[1], 5, player.id);
            TestAssert.Equal(player.id, state.GetFief(foreignFiefs[1]).ownerLordId, "Player received 3rd fief");
            TestAssert.True(state.clanChallenges.Any(c => !c.resolved && c.targetLordId == player.id),
                "Exceeding Clan Domain Limit must spawn ClanChallengeEvent");

            // Choice 1: Pay Blood-Tribute
            var ch1 = state.clanChallenges.First(c => !c.resolved && c.targetLordId == player.id);
            player.gold = ch1.bloodTributeCost + 500f;
            float goldBefore = player.gold;
            TestAssert.True(PoliticsSystem.ResolveClanChallenge(state, world, ch1.challengeId, 1, out PendingEncounter duel1, out string mTribute),
                "ResolveClanChallenge(1=BloodTribute): " + mTribute);
            TestAssert.True(ch1.resolved && duel1 == null, "BloodTribute resolved without duel");
            TestAssert.Approx(goldBefore - ch1.bloodTributeCost, player.gold, 0.01f, "BloodTribute deducted");
            TestAssert.Equal(player.id, state.GetFief(ch1.disputedFiefId).ownerLordId, "Player kept fief after paying BloodTribute");

            // 4th fief -> another challenge -> Choice 2: Cede Fief
            PoliticsSystem.QueueAnnexedFiefDistribution(state, world, foreignFiefs[2], 5, player.id);
            var ch2 = state.clanChallenges.FirstOrDefault(c => !c.resolved && c.targetLordId == player.id);
            TestAssert.NotNull(ch2, "Second ClanChallenge spawned");
            TestAssert.True(PoliticsSystem.ResolveClanChallenge(state, world, ch2.challengeId, 2, out PendingEncounter duel2, out string mCede),
                "ResolveClanChallenge(2=Cede): " + mCede);
            TestAssert.True(ch2.resolved && duel2 == null, "Cede resolved cleanly");
            TestAssert.Equal(ch2.challengerLordId, state.GetFief(ch2.disputedFiefId).ownerLordId, "Disputed fief ceded to challenger");

            // 5th fief -> another challenge -> Choice 0: Defend in ClanDuel PendingEncounter
            PoliticsSystem.QueueAnnexedFiefDistribution(state, world, foreignFiefs[3], 5, player.id);
            var ch3 = state.clanChallenges.FirstOrDefault(c => !c.resolved && c.targetLordId == player.id);
            TestAssert.NotNull(ch3, "Third ClanChallenge spawned");
            TestAssert.True(PoliticsSystem.ResolveClanChallenge(state, world, ch3.challengeId, 0, out PendingEncounter duel3, out string mDuel),
                "ResolveClanChallenge(0=ClanDuel): " + mDuel);
            TestAssert.NotNull(duel3, "ClanDuel PendingEncounter created");
            TestAssert.Equal(EncounterKind.ClanDuel, duel3.kind, "EncounterKind.ClanDuel");
            TestAssert.True(state.hasActiveEncounter, "state.hasActiveEncounter set for ClanDuel");
        }

        private static void TestReformsFactionsAndSovereignty(CongiaWorldBlueprint world)
        {
            int startFief = CampaignWorldInitializer.SuggestStartingFief(world, 3); // Ledsia (FeudalMonarchy)
            var state = CampaignWorldInitializer.CreateNewCampaign(world, 3, startFief, "Ronan", "House Reform", "#338855", 205);
            var kingdom = state.GetKingdom(3);
            var player = state.GetPlayerLord();
            player.gold = 5000f;
            player.influence = 400f;

            // 1. Lobbying a peer lord
            var peer = state.GetLordsInKingdom(3).First(l => l.id != player.id);
            int relBefore = peer.GetRelation(player.id);
            TestAssert.True(PoliticsSystem.LobbyLord(state, player.id, peer.id, 150f, 10f, out string lobMsg), "LobbyLord: " + lobMsg);
            TestAssert.True(peer.GetRelation(player.id) > relBefore, "Peer relation improved after lobbying");

            // 2. Factions: join ReformistLeague, then switch/leave
            TestAssert.True(PoliticsSystem.CreateOrJoinFaction(state, player.id, FactionType.ReformistLeague, "Civic Charter League", out string facMsg),
                "CreateOrJoinFaction: " + facMsg);
            TestAssert.True(player.factionId > 0, "Player joined faction");

            // 3. PoliticalLawReform switching FeudalMonarchy -> MerchantRepublic
            var reformDraft = new PoliticalMotion
            {
                kingdomId = 3,
                motionType = MotionType.PoliticalLawReform,
                proposerLordId = player.id,
                targetSystem = PoliticalSystemType.MerchantRepublic
            };
            TestAssert.True(PoliticsSystem.ProposeMotion(state, world, reformDraft, out string refMsg), "Propose PoliticalLawReform: " + refMsg);
            var reformMotion = state.motions.Last();
            // Cast massive YES support so reform passes deterministically
            foreach (var l in state.GetLordsInKingdom(3))
            {
                l.influence = Math.Max(l.influence, 40f);
                PoliticsSystem.CastVote(state, reformMotion.motionId, l.id, 1, 20f, out _);
            }
            var rng = new Random(55);
            for (int d = 0; d < PoliticsSystem.DefaultCouncilMotionDays + 2; d++)
            {
                state.AdvanceCalendarDay();
                PoliticsSystem.DailyTick(state, world, rng, null);
            }
            TestAssert.True(reformMotion.resolved, "PoliticalLawReform resolved");
            TestAssert.Equal(PoliticalSystemType.MerchantRepublic, kingdom.politicalSystem,
                "Kingdom 3 switched from FeudalMonarchy -> MerchantRepublic!");

            // Verify newly annexed fief in Kingdom 3 now uses MerchantRepublic Sealed Auction!
            int testFief = FindForeignFief(world, 3);
            var postReformGrant = PoliticsSystem.QueueAnnexedFiefDistribution(state, world, testFief, 3, player.id);
            TestAssert.NotNull(postReformGrant, "Post-reform grant motion created");
            TestAssert.True(postReformGrant.summary.IndexOf("Auction", StringComparison.OrdinalIgnoreCase) >= 0,
                "Post-reform fief grant uses Sealed Auction: " + postReformGrant.summary);

            // 4. TaxLawChange
            var taxDraft = new PoliticalMotion
            {
                kingdomId = 3,
                motionType = MotionType.TaxLawChange,
                proposerLordId = player.id,
                newTaxRate = 0.25f
            };
            TestAssert.True(PoliticsSystem.ProposeMotion(state, world, taxDraft, out string taxMsg), "Propose TaxLawChange: " + taxMsg);
            var taxMotion = state.motions.Last();
            foreach (var l in state.GetLordsInKingdom(3))
            {
                l.influence = Math.Max(l.influence, 40f);
                PoliticsSystem.CastVote(state, taxMotion.motionId, l.id, 1, 20f, out _);
            }
            for (int d = 0; d < PoliticsSystem.DefaultCouncilMotionDays + 2; d++)
            {
                state.AdvanceCalendarDay();
                PoliticsSystem.DailyTick(state, world, rng, null);
            }
            TestAssert.Approx(0.25f, kingdom.vassalTaxRate, 0.005f, "Vassal tax rate updated by TaxLawChange");

            // 5. ClaimThrone with >60% peer support (peaceful usurpation)
            foreach (var l in state.GetLordsInKingdom(3))
            {
                if (l.id != player.id && !l.isRuler)
                {
                    l.SetRelation(player.id, 80);
                    l.SetRelation(kingdom.rulerLordId, -60);
                }
            }
            player.renown = 120f;
            player.influence = 200f;
            TestAssert.True(PoliticsSystem.ClaimThrone(state, world, player.id, out string claimMsg), "ClaimThrone: " + claimMsg);
            TestAssert.Equal(player.id, kingdom.rulerLordId, "Player became ruler via ClaimThrone");
            TestAssert.True(player.isRuler, "player.isRuler == true");

            // 6. DeclareIndependence (test on a fresh vassal campaign)
            int startFief4 = CampaignWorldInitializer.SuggestStartingFief(world, 4);
            var stateInd = CampaignWorldInitializer.CreateNewCampaign(world, 4, startFief4, "Rebel", "House Free", "#22AA44", 206);
            var rebelPlayer = stateInd.GetPlayerLord();
            rebelPlayer.influence = 100f;
            TestAssert.True(PoliticsSystem.DeclareIndependence(stateInd, world, rebelPlayer.id, "Free March", out int newKid, out string indMsg),
                "DeclareIndependence: " + indMsg);
            TestAssert.True(newKid > 6 && newKid < 255, $"New kingdom ID {newKid} in compact GPU LUT range 7..254");
            var newK = stateInd.GetKingdom(newKid);
            TestAssert.NotNull(newK, "New rebel kingdom created");
            TestAssert.Equal(rebelPlayer.id, newK.rulerLordId, "Player is ruler of rebel kingdom");
            TestAssert.Equal(newKid, stateInd.GetFief(startFief4).ownerKingdomId, "Player fief transferred to rebel kingdom");
        }
    }
}
