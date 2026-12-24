using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using WarGame.Campaign;

namespace CampaignSimTests
{
    internal static class CharacterCreationTests
    {
        public static void Register(Action<string, Action> run, Func<CongiaWorldBlueprint> getWorld)
        {
            run("Character_Validation_AgeHeightAndPointBuyCaps", TestValidation);
            run("Character_AgeAndLifepathBonuses_HardCap12", () => TestAgeAndLifepathBonuses(getWorld()));
            run("Character_BirthdayAging_And_17To18MarriageUnlock", () => TestBirthdayAgingAndMarriage(getWorld()));
            run("Character_HairGrayingAndSilvering_PreservesStoredColor", TestHairGrayingAndSilvering);
            run("Character_AiNaturalDeath_SpawnsHouseSuccessor", () => TestAiNaturalDeath(getWorld()));
            run("Character_PlayerNaturalDeath_And_ContinueAsSuccessor", () => TestPlayerNaturalDeath(getWorld()));
            run("Character_AttributeModifiers_AllFiveStats", () => TestAttributeModifiers(getWorld()));
            run("Character_SaveLoadRoundTrip_And_LegacyProfileHydration", () => TestSaveLoadAndLegacyHydration(getWorld()));
        }

        private static CharacterCreationRequest MakeValidRequest(int age = 24)
        {
            return new CharacterCreationRequest
            {
                gender = CharacterGender.NonBinary,
                hairColor = HairColor.Auburn,
                eyeColor = EyeColor.Green,
                heightCm = 175,
                build = BodyBuild.Athletic,
                hairStyle = HairStyle.Braided,
                distinguishingFeature = DistinguishingFeature.DuelingScar,
                startingAge = age,
                birthMonth = 3,
                birthDay = 1,
                socialOrigin = SocialOrigin.BorderWarden,
                upbringing = Upbringing.MilitaryWard,
                definingMoment = DefiningMoment.SavedTheVanguard,
                ambition = Ambition.MarshalSupremacy,
                bio = "Sworn to defend the northern marches.",
                allocatedAttributes = new CharacterAttributes { martial = 6, stewardship = 5, diplomacy = 6, intrigue = 5, valor = 7 }
            };
        }

        private static void TestValidation()
        {
            CharacterCreationRequest ok = MakeValidRequest(24);
            TestAssert.True(CharacterCatalog.ValidateCreationRequest(ok, out string err), $"Valid request failed: {err}");

            // Age bounds
            var young = MakeValidRequest(13);
            TestAssert.True(!CharacterCatalog.ValidateCreationRequest(young, out _), "Age 13 must fail");
            var old = MakeValidRequest(61);
            TestAssert.True(!CharacterCatalog.ValidateCreationRequest(old, out _), "Age 61 must fail");

            // Height bounds & 5 cm steps
            var hLow = MakeValidRequest(24); hLow.heightCm = 140;
            TestAssert.True(!CharacterCatalog.ValidateCreationRequest(hLow, out _), "Height 140 must fail");
            var hHigh = MakeValidRequest(24); hHigh.heightCm = 215;
            TestAssert.True(!CharacterCatalog.ValidateCreationRequest(hHigh, out _), "Height 215 must fail");
            var hStep = MakeValidRequest(24); hStep.heightCm = 172;
            TestAssert.True(!CharacterCatalog.ValidateCreationRequest(hStep, out _), "Height 172 (non-5cm step) must fail");
            var hMin = MakeValidRequest(24); hMin.heightCm = 145;
            TestAssert.True(CharacterCatalog.ValidateCreationRequest(hMin, out _), "Height 145 must pass");
            var hMax = MakeValidRequest(24); hMax.heightCm = 210;
            TestAssert.True(CharacterCatalog.ValidateCreationRequest(hMax, out _), "Height 210 must pass");

            // Pre-lifepath cap 10
            var cap = MakeValidRequest(24);
            cap.allocatedAttributes = new CharacterAttributes { martial = 11, stewardship = 3, diplomacy = 3, intrigue = 3, valor = 3 };
            TestAssert.True(!CharacterCatalog.ValidateCreationRequest(cap, out _), "Attribute 11 pre-LP must fail");

            // Overspend check (age 24 => 14 pts allowed; try spending 15)
            var over = MakeValidRequest(24);
            over.allocatedAttributes = new CharacterAttributes { martial = 6, stewardship = 6, diplomacy = 6, intrigue = 6, valor = 6 };
            TestAssert.True(!CharacterCatalog.ValidateCreationRequest(over, out _), "Spending 15/14 must fail");

            // Age 50 => +3 bonus pts => 17 allowed
            var older = MakeValidRequest(50);
            older.allocatedAttributes = new CharacterAttributes { martial = 7, stewardship = 6, diplomacy = 6, intrigue = 6, valor = 7 };
            TestAssert.True(CharacterCatalog.ValidateCreationRequest(older, out err), $"Age 50 spending 17/17 should pass: {err}");
        }

        private static void TestAgeAndLifepathBonuses(CongiaWorldBlueprint world)
        {
            // Age 50 => +3 attr pts, +24 renown, +150 gold
            TestAssert.Equal(3, CharacterCatalog.GetAgeAttributeBonus(50), "Age 50 attr bonus");
            TestAssert.Approx(24f, CharacterCatalog.GetAgeRenownBonus(50), 0.01f, "Age 50 renown bonus");
            TestAssert.Approx(150f, CharacterCatalog.GetAgeGoldBonus(50), 0.01f, "Age 50 gold bonus");

            // Force Martial to 10 pre-LP + +4 from lifepath => must hard-cap at 12
            var req = MakeValidRequest(50);
            req.socialOrigin = SocialOrigin.BorderWarden;       // +1 Mar, +5 Ren
            req.upbringing = Upbringing.MilitaryWard;           // +1 Mar
            req.definingMoment = DefiningMoment.SavedTheVanguard; // +1 Mar, +6 Ren
            req.ambition = Ambition.MarshalSupremacy;           // +1 Mar
            req.allocatedAttributes = new CharacterAttributes { martial = 10, stewardship = 5, diplomacy = 5, intrigue = 5, valor = 7 };

            int startFief = CampaignWorldInitializer.SuggestStartingFief(world, 3);
            CampaignState st = CampaignWorldInitializer.CreateNewCampaign(world, 3, startFief, "Vesper", "House Ash", "#356B45", 42, req);
            LordState player = st.GetPlayerLord();

            TestAssert.Equal(12, player.profile.attributes.martial, "Martial hard-capped at 12");
            TestAssert.Equal(CharacterGender.NonBinary, player.profile.gender, "NonBinary gender stored");
            TestAssert.Equal("Non-binary", CharacterCatalog.GetGenderLabel(player.profile.gender), "Non-binary display label");
            TestAssert.Approx(CampaignWorldInitializer.PlayerStartingGold + 150f, player.gold, 0.1f, "Gold includes age bonus");
            TestAssert.Approx(CampaignWorldInitializer.PlayerStartingRenown + 24f + 11f, player.renown, 0.1f, "Renown includes age + LP bonus");
            TestAssert.Equal("Sworn to defend the northern marches.", player.profile.bio, "Custom bio preserved");

            // Ensure ALL lords (player + AI) have valid profiles
            foreach (LordState l in st.lords)
            {
                TestAssert.NotNull(l.profile, $"Lord {l.id} has profile");
                TestAssert.True(l.profile.attributes != null, $"Lord {l.id} has attributes");
            }
        }

        private static void TestBirthdayAgingAndMarriage(CongiaWorldBlueprint world)
        {
            var req = MakeValidRequest(17);
            req.birthMonth = 3;
            req.birthDay = 10; // Starts 1 Mar, 576 AE -> birthday is 9 days later
            req.allocatedAttributes = new CharacterAttributes { martial = 5, stewardship = 6, diplomacy = 6, intrigue = 5, valor = 7 };

            int startFief = CampaignWorldInitializer.SuggestStartingFief(world, 4);
            var sim = new CampaignSimulation(world);
            sim.StartNewCampaign(4, startFief, "Aria", "House Dawn", "#2B5B84", 99, req);

            LordState player = sim.State.GetPlayerLord();
            LordState adultPeer = null;
            foreach (LordState l in sim.State.lords)
            {
                if (!l.isPlayer && CharacterSystem.IsAdult(l, sim.State)) { adultPeer = l; break; }
            }
            TestAssert.NotNull(adultPeer, "Adult peer exists");

            TestAssert.Equal(17, player.GetAge(sim.State.GetCalendar()), "Starts at age 17");
            TestAssert.True(!CharacterSystem.IsAdult(player, sim.State), "17yo is not adult");
            TestAssert.True(!CharacterSystem.CanMarry(player, adultPeer, sim.State, out _), "17yo cannot marry");

            // Advance 8 days (9 Mar) -> still 17
            for (int d = 0; d < 8; d++) sim.AdvanceOneDay(false);
            TestAssert.Equal(17, player.GetAge(sim.State.GetCalendar()), "Still 17 day before birthday");
            TestAssert.True(!CharacterSystem.IsAdult(player, sim.State), "Still not adult day before birthday");

            // Advance 1 day (10 Mar) -> turns 18!
            sim.AdvanceOneDay(false);
            TestAssert.Equal(18, player.GetAge(sim.State.GetCalendar()), "Turns 18 on birthday");
            TestAssert.True(CharacterSystem.IsAdult(player, sim.State), "18yo is adult");
            TestAssert.True(CharacterSystem.CanMarry(player, adultPeer, sim.State, out string err), $"18yo can marry: {err}");
        }

        private static void TestHairGrayingAndSilvering()
        {
            TestAssert.Equal("Auburn", CharacterCatalog.GetDisplayedHairText(HairColor.Auburn, 35), "Prime hair unchanged");
            TestAssert.Equal("Auburn (graying)", CharacterCatalog.GetDisplayedHairText(HairColor.Auburn, 50), "Mature 50 hair graying");
            TestAssert.Equal("Auburn (graying)", CharacterCatalog.GetDisplayedHairText(HairColor.Auburn, 64), "Mature 64 hair graying");
            TestAssert.Equal("Auburn (silvered)", CharacterCatalog.GetDisplayedHairText(HairColor.Auburn, 65), "Elder 65 hair silvered");
            TestAssert.Equal("Auburn (silvered)", CharacterCatalog.GetDisplayedHairText(HairColor.Auburn, 88), "Frail 88 hair silvered");
        }

        private static void TestAiNaturalDeath(CongiaWorldBlueprint world)
        {
            int startFief = CampaignWorldInitializer.SuggestStartingFief(world, 3);
            var sim = new CampaignSimulation(world);
            sim.StartNewCampaign(3, startFief, "Tester", "House One", "#B8251E", 123);

            LordState target = null;
            foreach (LordState l in sim.State.lords)
            {
                if (!l.isPlayer && l.isRuler) { target = l; break; }
            }
            TestAssert.NotNull(target, "Found AI ruler lord");

            int oldId = target.id;
            string house = target.houseName;
            int kingdomId = target.kingdomId;
            var ownedBefore = sim.State.GetFiefsOwnedByLord(oldId);
            TestAssert.True(ownedBefore.Count > 0, "AI ruler owns fiefs");

            // Set birthday tomorrow at age 95 (forced pass)
            Calendar nextDay = sim.State.GetCalendar();
            nextDay.AdvanceDay();
            CharacterSystem.ComputeBirthDateForAge(nextDay, 95, nextDay.month, nextDay.day, out int by, out int bm, out int bd);
            target.profile.birthYear = by;
            target.profile.birthMonth = bm;
            target.profile.birthDay = bd;
            target.profile.lastAgedYear = nextDay.year - 1;

            LordState firedDead = null, firedSucc = null;
            sim.OnLordDiedNatural += (d, s) => { firedDead = d; firedSucc = s; };

            sim.AdvanceOneDay(false);

            TestAssert.NotNull(firedDead, "OnLordDiedNatural fired");
            TestAssert.NotNull(firedSucc, "Successor generated");
            TestAssert.Equal(oldId, firedDead.id, "Dead lord matches target");
            TestAssert.Equal(house, firedSucc.houseName, "Successor keeps house");
            TestAssert.Equal(kingdomId, firedSucc.kingdomId, "Successor keeps kingdom");
            TestAssert.True(firedSucc.isRuler, "Successor keeps ruler flag");
            TestAssert.Equal(firedSucc.id, sim.State.GetKingdom(kingdomId).rulerLordId, "Kingdom ruler updated");
            TestAssert.Equal(ownedBefore.Count, sim.State.GetFiefsOwnedByLord(firedSucc.id).Count, "Successor inherits all fiefs");
            TestAssert.True(CharacterSystem.IsAdult(firedSucc, sim.State), "Successor is adult");
        }

        private static void TestPlayerNaturalDeath(CongiaWorldBlueprint world)
        {
            int startFief = CampaignWorldInitializer.SuggestStartingFief(world, 3);
            var sim = new CampaignSimulation(world);
            sim.StartNewCampaign(3, startFief, "Old Lord", "House Elder", "#C89D3C", 321);

            LordState player = sim.State.GetPlayerLord();
            string house = player.houseName;
            var ownedBefore = sim.State.GetFiefsOwnedByLord(player.id);

            Calendar nextDay = sim.State.GetCalendar();
            nextDay.AdvanceDay();
            CharacterSystem.ComputeBirthDateForAge(nextDay, 95, nextDay.month, nextDay.day, out int by, out int bm, out int bd);
            player.profile.birthYear = by;
            player.profile.birthMonth = bm;
            player.profile.birthDay = bd;
            player.profile.lastAgedYear = nextDay.year - 1;

            LordState deadPlayerEvent = null;
            sim.OnPlayerDiedNatural += d => deadPlayerEvent = d;

            sim.AdvanceOneDay(false);

            TestAssert.NotNull(deadPlayerEvent, "OnPlayerDiedNatural fired");
            TestAssert.True(!player.profile.isAlive, "Player marked deceased");
            TestAssert.True(sim.IsPaused, "Simulation paused on player death");

            LordState successor = CharacterSystem.ReplaceDeadPlayerWithSuccessor(sim.State, world, sim.Rng);
            TestAssert.NotNull(successor, "Player successor created");
            TestAssert.True(successor.isPlayer, "Successor is player");
            TestAssert.Equal(house, successor.houseName, "Player successor keeps house");
            TestAssert.Equal(successor.id, sim.State.playerLordId, "playerLordId updated");
            TestAssert.Equal(ownedBefore.Count, sim.State.GetFiefsOwnedByLord(successor.id).Count, "Player successor inherits fiefs");
        }

        private static void TestAttributeModifiers(CongiaWorldBlueprint world)
        {
            int startFief = CampaignWorldInitializer.SuggestStartingFief(world, 3);
            CampaignState st = CampaignWorldInitializer.CreateNewCampaign(world, 3, startFief, "StatTest", "House Mod", "#6F3C74", 55);
            LordState player = st.GetPlayerLord();
            FiefState fief = st.GetFief(startFief);

            // Baseline attr = 3
            player.profile.attributes = new CharacterAttributes { martial = 3, stewardship = 3, diplomacy = 3, intrigue = 3, valor = 3 };
            FiefEconomyBreakdown econBase = FiefGovernanceSystem.ComputeFiefMonthlyEconomy(st, world, fief);
            float basePowerMult = CharacterSystem.GetMartialPowerMultiplier(player);
            float baseValorMult = CharacterSystem.GetValorRenownMultiplier(player);
            float baseIntrigueMult = CharacterSystem.GetIntrigueResistanceMultiplier(player);

            // Boosted attrs = 10
            player.profile.attributes = new CharacterAttributes { martial = 10, stewardship = 10, diplomacy = 10, intrigue = 10, valor = 10 };
            FiefEconomyBreakdown econHigh = FiefGovernanceSystem.ComputeFiefMonthlyEconomy(st, world, fief);

            TestAssert.True(econHigh.taxIncome > econBase.taxIncome * 1.18f, "Stewardship 10 raises tax income (+21%)");
            TestAssert.True(CharacterSystem.GetMartialPowerMultiplier(player) > basePowerMult * 1.15f, "Martial 10 boosts army power");
            TestAssert.True(CharacterSystem.GetValorRenownMultiplier(player) > baseValorMult * 1.25f, "Valor 10 boosts renown gain");
            TestAssert.True(CharacterSystem.GetDiplomacyOpinionBonus(player) == 14, "Diplomacy 10 gives +14 opinion");
            TestAssert.True(CharacterSystem.GetIntrigueResistanceMultiplier(player) < baseIntrigueMult, "Intrigue 10 lowers hostile motion pressure");
        }

        private static void TestSaveLoadAndLegacyHydration(CongiaWorldBlueprint world)
        {
            var req = MakeValidRequest(32);
            req.hairColor = HairColor.CopperRed;
            req.heightCm = 195;
            req.bio = "A veteran of the river crossings.";

            int startFief = CampaignWorldInitializer.SuggestStartingFief(world, 2);
            CampaignState orig = CampaignWorldInitializer.CreateNewCampaign(world, 2, startFief, "Soren", "House Tide", "#2B5B84", 888, req);

            string dir = Path.Combine(Application.persistentDataPath, "CharSaveTest");
            var store = new CampaignSaveStore(dir);
            TestAssert.True(store.SaveSlot("char_slot", orig), "SaveSlot ok");

            CampaignState loaded = store.LoadSlot("char_slot");
            TestAssert.NotNull(loaded, "LoadSlot ok");
            LordState lp = loaded.GetPlayerLord();
            TestAssert.NotNull(lp.profile, "Loaded player profile not null");
            TestAssert.Equal(HairColor.CopperRed, lp.profile.hairColor, "HairColor round-trip");
            TestAssert.Equal(195, lp.profile.heightCm, "Height round-trip");
            TestAssert.Equal("A veteran of the river crossings.", lp.profile.bio, "Bio round-trip");
            TestAssert.Equal(orig.GetPlayerLord().profile.attributes.martial, lp.profile.attributes.martial, "Martial round-trip");

            // Legacy hydration: strip all profiles and pass through CampaignSimulation.LoadCampaignState
            foreach (LordState l in loaded.lords) l.profile = null;
            var sim = new CampaignSimulation(world);
            TestAssert.True(sim.LoadCampaignState(loaded), "Legacy LoadCampaignState ok");
            foreach (LordState l in sim.State.lords)
            {
                TestAssert.NotNull(l.profile, $"Legacy lord {l.id} hydrated with profile");
                TestAssert.True(l.profile.isAlive, $"Legacy lord {l.id} alive");
            }
        }
    }
}
