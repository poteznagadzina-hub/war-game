using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    /// <summary>
    /// Deterministic pure-Sim builder for the 5-minute interactive tutorial sandbox on Congia.
    /// Curates 1 friendly home fief, 1 ready warhost, 1 adjacent friendly market fief, and
    /// 1 very winnable stationary RoadBandits band 1-2 hops away while suppressing unrelated
    /// wars, council motions, crises, quests, and grand storylines.
    /// </summary>
    public static class TutorialScenarioFactory
    {
        public const int TutorialSeed = 57601;
        public const string TutorialLordName = "Ser Aldric";
        public const string TutorialHouseName = "House Tutorial";
        public const string TutorialBannerHex = "#B83B32";

        public static CampaignState CreateTutorialScenario(
            CongiaWorldBlueprint world,
            CongiaTerrainGrid terrainGrid,
            out TutorialScenarioMetadata metadata)
        {
            if (world == null) throw new ArgumentNullException(nameof(world));
            world.BuildLookupCache();

            SelectCuratedGeography(world, out int kingdomId, out int homeFiefId, out int marketFiefId, out int banditFiefId);

            CampaignState state = CampaignWorldInitializer.CreateNewCampaign(
                world,
                kingdomId,
                homeFiefId,
                TutorialLordName,
                TutorialHouseName,
                TutorialBannerHex,
                TutorialSeed);

            CampaignRunRegistry.InitializeNew(state, TutorialHouseName);

            // Suppress unrelated wars, motions, and clan challenges so nothing interrupts the walkthrough.
            if (state.wars != null) state.wars.Clear();
            if (state.motions != null) state.motions.Clear();
            if (state.clanChallenges != null) state.clanChallenges.Clear();
            if (state.chronicle != null) state.chronicle.Clear();
            state.hasActiveEncounter = false;
            state.activeEncounter = null;

            // Ensure home and market fiefs belong to player/friendly kingdom with clean starting state.
            LordState player = state.GetPlayerLord();
            CongiaFiefDef homeDef = world.GetFief(homeFiefId);
            CongiaFiefDef marketDef = world.GetFief(marketFiefId);
            CongiaFiefDef banditDef = world.GetFief(banditFiefId);

            if (player != null)
            {
                player.gold = Math.Max(player.gold, 1500f);
                ConfigureTutorialWarhost(player, homeFiefId, homeDef);
            }

            if (marketDef != null)
            {
                FiefState marketState = state.GetFief(marketFiefId);
                if (marketState != null)
                {
                    marketState.ownerKingdomId = kingdomId;
                    marketState.occupierKingdomId = -1;
                    marketState.prosperity = Math.Max(marketState.prosperity, 0.72f);
                }
            }

            // Initialize feature flags tuned for a focused, clutter-free tutorial sandbox.
            var flags = new CampaignFeatureFlags
            {
                enableFogOfWar = false,
                enableSpyNetworks = false,
                enableFrontierRogues = true,
                enableTournaments = false,
                enableUniversities = false,
                enableGrandStorylines = false
            };
            CampaignFeatureFlagsRegistry.Set(state, flags);

            // Disable normal guided quest tracker during the dedicated tutorial walkthrough.
            QuestWorldState qws = QuestStateRegistry.GetOrCreate(state);
            qws.guidedQuestsEnabled = false;
            qws.trackerCollapsed = true;

            // Initialize a clean rogue world containing ONLY the single winnable bandit band.
            RogueWorldState rogues = RogueStateRegistry.GetOrCreate(state);
            rogues.EnsureLists();
            rogues.bands.Clear();
            rogues.hideouts.Clear();
            rogues.initialized = true;
            rogues.nextBandId = 1;
            rogues.nextHideoutId = 1;
            rogues.lastDailyTickDay = state.totalDays;

            float bx = banditDef != null ? banditDef.worldX : (homeDef != null ? homeDef.worldX + 8f : 0f);
            float by = banditDef != null ? banditDef.worldY : (homeDef != null ? homeDef.worldY + 4f : 0f);

            var banditBand = new RogueBandState
            {
                bandId = 1,
                kind = RogueBandKind.RoadBandits,
                name = "Briar-Cloak Raiders",
                status = RogueBandStatus.Active,
                worldX = bx,
                worldY = by,
                homeWorldX = bx,
                homeWorldY = by,
                currentFiefId = banditFiefId,
                targetWorldX = bx,
                targetWorldY = by,
                headingDeg = 0f,
                isMoving = false,
                speedPerDay = 0f,
                sourceKingdomId = -1,
                sourceHideoutId = -1,
                tierLevel = 0,
                commander = MakeLoadout("Raider Boss", UnitType.Commander, WeaponType.ArmingSword, ArmorType.Light, SecondaryType.FootGuard),
                squads = new List<CampaignSquadEntry>
                {
                    MakeSquad("Road Cutthroats", UnitType.Infantry, WeaponType.ArmingSword, ArmorType.Light, SecondaryType.Buckler, 0.72f),
                    MakeSquad("Hedgerow Bowmen", UnitType.Archers, WeaponType.Shortbow, ArmorType.Light, SecondaryType.None, 0.70f)
                },
                squadCount = 2,
                commanderHpRatio = 0.85f,
                xpRewardMult = 1.25f,
                unciaLoot = 180f,
                supplyLoot = 45f,
                spawnedDay = state.totalDays,
                lastActivityDay = state.totalDays,
                despawnAfterDays = 999,
                isSpotted = true
            };
            rogues.bands.Add(banditBand);
            rogues.nextBandId = 2;

            state.AddLog("Tutorial", "Welcome to Congia! Complete the 4 short steps on the card to command your house and fight your first battle.");

            metadata = new TutorialScenarioMetadata
            {
                isTutorialRun = true,
                seed = TutorialSeed,
                kingdomId = kingdomId,
                homeFiefId = homeFiefId,
                marketFiefId = marketFiefId,
                banditFiefId = banditFiefId,
                banditBandId = banditBand.bandId,
                banditWorldX = bx,
                banditWorldY = by,
                homeFiefName = homeDef != null ? homeDef.DisplayName : $"Fief #{homeFiefId}",
                marketFiefName = marketDef != null ? marketDef.DisplayName : $"Fief #{marketFiefId}",
                banditBandName = banditBand.name
            };

            TutorialRunRegistry.Attach(state, metadata);
            return state;
        }

        public static void ConfigureSimulationForTutorial(CampaignSimulation sim)
        {
            if (sim == null) return;
            sim.AutosaveIntervalDays = 0;
            sim.AutoPauseOnEncounter = true;
            sim.SetPaused(true);
        }

        public static bool ShouldSuppressAutosave(CampaignState state)
        {
            return TutorialRunRegistry.IsTutorialRun(state);
        }

        private static void ConfigureTutorialWarhost(LordState player, int homeFiefId, CongiaFiefDef homeDef)
        {
            if (player.army == null)
                player.army = new CampaignArmyState();

            CampaignArmyState army = player.army;
            army.currentFiefId = homeFiefId;
            army.ClearMovementOrder();
            army.isInSiege = false;
            army.morale = 95;
            army.supplies = 200f;
            army.maxSupplies = 220f;
            army.commanderHpRatio = 1.0f;
            if (homeDef != null)
            {
                army.worldX = homeDef.worldX;
                army.worldY = homeDef.worldY;
            }

            army.commander = MakeLoadout("Aldric's Guard", UnitType.Commander, WeaponType.ArmingSword, ArmorType.Heavy, SecondaryType.Warhorse);
            army.squads = new List<CampaignSquadEntry>
            {
                MakeSquad("Household Footmen", UnitType.Infantry, WeaponType.ArmingSword, ArmorType.Medium, SecondaryType.HeaterShield, 1.0f),
                MakeSquad("Vanguard Spearmen", UnitType.Infantry, WeaponType.Polearm, ArmorType.Medium, SecondaryType.None, 1.0f),
                MakeSquad("Yeoman Archers", UnitType.Archers, WeaponType.Longbow, ArmorType.Light, SecondaryType.None, 1.0f),
                MakeSquad("Banner Knights", UnitType.Cavalry, WeaponType.Lance, ArmorType.Heavy, SecondaryType.Warhorse, 1.0f)
            };
        }

        private static void SelectCuratedGeography(
            CongiaWorldBlueprint world,
            out int kingdomId,
            out int homeFiefId,
            out int marketFiefId,
            out int banditFiefId)
        {
            kingdomId = world.kingdoms != null && world.kingdoms.Count > 0 ? world.kingdoms[0].id : 1;
            homeFiefId = -1;
            marketFiefId = -1;
            banditFiefId = -1;

            // Prefer a fief with a friendly market neighbor and a distinct 1-2 hop land neighbor.
            if (world.fiefs != null)
            {
                for (int i = 0; i < world.fiefs.Count; i++)
                {
                    CongiaFiefDef cand = world.fiefs[i];
                    if (cand == null || cand.landNeighbors == null || cand.landNeighbors.Length < 2) continue;

                    int bestMarket = FindFriendlyMarketNeighbor(world, cand);
                    if (bestMarket <= 0) continue;

                    int bestBandit = FindBanditFiefNearby(world, cand, bestMarket);
                    if (bestBandit <= 0) continue;

                    kingdomId = cand.initialKingdomId;
                    homeFiefId = cand.id;
                    marketFiefId = bestMarket;
                    banditFiefId = bestBandit;
                    return;
                }
            }

            // Deterministic fallback if geography lacks an ideal market neighbor.
            homeFiefId = CampaignWorldInitializer.SuggestStartingFief(world, kingdomId);
            if (homeFiefId <= 0 && world.fiefs != null && world.fiefs.Count > 0)
            {
                homeFiefId = world.fiefs[0].id;
                kingdomId = world.fiefs[0].initialKingdomId;
            }

            CongiaFiefDef hDef = world.GetFief(homeFiefId);
            if (hDef != null && hDef.landNeighbors != null)
            {
                for (int i = 0; i < hDef.landNeighbors.Length; i++)
                {
                    int nid = hDef.landNeighbors[i];
                    if (nid <= 0 || nid == homeFiefId) continue;
                    if (marketFiefId <= 0) marketFiefId = nid;
                    else if (banditFiefId <= 0) { banditFiefId = nid; break; }
                }
            }

            if (marketFiefId <= 0) marketFiefId = homeFiefId;
            if (banditFiefId <= 0) banditFiefId = marketFiefId;
        }

        private static int FindFriendlyMarketNeighbor(CongiaWorldBlueprint world, CongiaFiefDef home)
        {
            int fallbackSameKingdom = -1;
            for (int i = 0; i < home.landNeighbors.Length; i++)
            {
                CongiaFiefDef n = world.GetFief(home.landNeighbors[i]);
                if (n == null || n.id == home.id) continue;
                if (n.initialKingdomId == home.initialKingdomId && n.marketId > 0)
                    return n.id;
                if (n.initialKingdomId == home.initialKingdomId && fallbackSameKingdom <= 0)
                    fallbackSameKingdom = n.id;
            }
            return fallbackSameKingdom;
        }

        private static int FindBanditFiefNearby(CongiaWorldBlueprint world, CongiaFiefDef home, int marketFiefId)
        {
            // Prefer a distinct direct neighbor first (1 hop away) so the player can engage immediately.
            for (int i = 0; i < home.landNeighbors.Length; i++)
            {
                int nid = home.landNeighbors[i];
                if (nid <= 0 || nid == home.id || nid == marketFiefId) continue;
                if (world.GetFief(nid) != null)
                    return nid;
            }

            // Otherwise check 2 hops out through the market neighbor.
            CongiaFiefDef mDef = world.GetFief(marketFiefId);
            if (mDef != null && mDef.landNeighbors != null)
            {
                for (int i = 0; i < mDef.landNeighbors.Length; i++)
                {
                    int nid = mDef.landNeighbors[i];
                    if (nid <= 0 || nid == home.id || nid == marketFiefId) continue;
                    if (world.GetFief(nid) != null)
                        return nid;
                }
            }

            return -1;
        }

        private static CampaignSquadEntry MakeSquad(string name, UnitType ut, WeaponType wep, ArmorType arm, SecondaryType sec, float hpRatio)
        {
            return new CampaignSquadEntry
            {
                loadout = MakeLoadout(name, ut, wep, arm, sec),
                hpRatio = hpRatio
            };
        }

        private static SquadLoadout MakeLoadout(string name, UnitType ut, WeaponType wep, ArmorType arm, SecondaryType sec)
        {
            var sl = new SquadLoadout
            {
                squadName = name,
                unitType = ut,
                weapon = wep,
                armor = arm,
                secondary = sec
            };
            EquipmentDatabase.SanitizeLoadout(sl);
            return sl;
        }
    }
}
