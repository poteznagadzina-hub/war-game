using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    /// <summary>
    /// Deterministic pure-C# world initializer that constructs a full playable CampaignState
    /// from CongiaWorldBlueprint: all 6 kingdoms, 383 fiefs, spatial BFS-clustered regional
    /// AI noble houses, player domain + 4-squad culture-flavored Warhost, suzerainty, tariffs,
    /// factions, and Congia's Day-1 active war.
    /// </summary>
    public static partial class CampaignWorldInitializer
    {
        public const float PlayerStartingGold = 1200f;
        public const float PlayerStartingInfluence = 25f;
        public const float PlayerStartingRenown = 15f;
        public const float PlayerStartingMerit = 10f;

        // Culture-flavored ruler & noble name pools (Enlandic, Westen, Angshire, Hetallian)
        private static readonly string[] EnlandicFirstNames =
        {
            "Aldous", "Cedric", "Eleanor", "Godfrey", "Helena", "Julian", "Beatrice", "Reginald",
            "Alistair", "Clara", "Edmund", "Margery", "Oswald", "Phillipa", "Roland", "Matilda",
            "Gideon", "Rosalind", "Benedict", "Constance", "Laurence", "Evelyn", "Percival", "Agnes",
            "Humphrey", "Isolde", "Bartholomew", "Sybil", "Geoffrey", "Mabel"
        };

        private static readonly string[] EnlandicHouses =
        {
            "House Balb", "House Aldred", "House Veylan", "House Corvus", "House Ashford",
            "House Montclair", "House Halcyon", "House Bramwell", "House Sterling", "House Margrave",
            "House Redwyne", "House Fenwick", "House Caldecott", "House Langston", "House Hargrave",
            "House Thorne", "House Wycliffe", "House Pemberton", "House Roscoe", "House Vane",
            "House Dunstan", "House Castellan", "House Highgate", "House Mereworth", "House Bellmont",
            "House Fairholme", "House Aldridge", "House Stanwick", "House Carrow", "House Verney"
        };

        private static readonly string[] WestenFirstNames =
        {
            "Gareth", "Rowena", "Bram", "Elspeth", "Tristan", "Morwen", "Caleb", "Freya",
            "Roderick", "Aveline", "Willem", "Tamsin", "Hadrian", "Linnea", "Cormac", "Brianna",
            "Duncan", "Maren", "Soren", "Sabine", "Alaric", "Gwendolyn", "Dorian", "Yvette",
            "Bertram", "Celine", "Hector", "Aurelia", "Leander", "Nadia"
        };

        private static readonly string[] WestenHouses =
        {
            "House Hazeldon", "House Westmarch", "House Greymane", "House Briarwood", "House Rowan",
            "House Hartwell", "House Fairbairn", "House Oakhaven", "House Crestfall", "House Ravenscroft",
            "House Blackthorn", "House Goldsworthy", "House Whitmore", "House Ironwood", "House Valen",
            "House Kestrel", "House Alderton", "House Swann", "House Wyndam", "House Mercer",
            "House Foxglove", "House Redbrook", "House Silvermere", "House Harrow", "House Lindon"
        };

        private static readonly string[] AngshireFirstNames =
        {
            "Torin", "Astrid", "Eirik", "Signe", "Bryn", "Ingrid", "Halvor", "Maire",
            "Ronan", "Catriona", "Kaelen", "Freydis", "Stig", "Riona", "Leif", "Sorcha",
            "Oskar", "Niamh", "Ragnvald", "Aisling"
        };

        private static readonly string[] AngshireHouses =
        {
            "House Pikeson", "House Ledsen", "House Saltcrest", "House Stormhaven", "House Gullwing",
            "House Driftwood", "House Seaworth", "House Tidemark", "House Coralyn", "House Skerry",
            "House Breakwater", "House Farwind", "House Keelson", "House Reefwatch", "House Harbormere",
            "House Northspray", "House Beacon", "House Cragshore"
        };

        private static readonly string[] HetallianFirstNames =
        {
            "Temujin", "Altani", "Batu", "Sorkhag", "Subutai", "Mandukhai", "Arslan", "Toregene",
            "Qadan", "Oghul", "Berke", "Chabi", "Jochi", "Borte", "Kadan", "Sorghaghtani",
            "Togrul", "Yesui", "Khasar", "Alakhai", "Kublai", "Khutulun", "Ogedei", "Hulagu",
            "Noyan", "Dorgon", "Bayar", "Tsetsen"
        };

        private static readonly string[] HetallianHouses =
        {
            "Clan Ippol", "Clan Ordu", "Clan Altan", "Clan Timur", "Clan Borjigin",
            "Clan Sarkhan", "Clan Darhan", "Clan Qara", "Clan Bayan", "Clan Chagatai",
            "Clan Tulga", "Clan Kerei", "Clan Nogai", "Clan Jalair", "Clan Oirat",
            "Clan Khongirad", "Clan Naiman", "Clan Merkit", "Clan Tatar", "Clan Ongud",
            "Clan Barlas", "Clan Kipchak", "Clan Karluk", "Clan Uyghur"
        };

        private static readonly string[] HeraldicPalette =
        {
            "#8E3B2E", "#2F5E7B", "#3C6E47", "#9C7A2B", "#6B3F69", "#B45A2D",
            "#2D6A6A", "#7A4B3A", "#4C5C8A", "#5C7A3B", "#A64B5A", "#7D6B3E",
            "#3B4D5E", "#8B5E34", "#4A6B5D", "#9B4D3A", "#5A4C7A", "#6D7A3B"
        };

        /// <summary>
        /// Selects a strong non-capital border/town starter fief for the chosen kingdom.
        /// </summary>
        public static int SuggestStartingFief(CongiaWorldBlueprint world, int kingdomId)
        {
            if (world == null || world.fiefs == null || world.fiefs.Count == 0)
                return -1;

            world.BuildLookupCache();
            CongiaKingdomDef kingdom = world.GetKingdom(kingdomId);
            int capitalId = kingdom != null ? kingdom.capitalFiefId : -1;

            List<CongiaFiefDef> candidates = world.GetFiefsForKingdom(kingdomId);
            if (candidates.Count == 0)
                return world.fiefs[0].id;

            int bestId = candidates[0].id;
            float bestScore = float.MinValue;

            for (int i = 0; i < candidates.Count; i++)
            {
                CongiaFiefDef f = candidates[i];
                FiefTier tier = f.GetFiefTier();
                bool isCapital = f.id == capitalId || tier == FiefTier.Capital;

                float score = 0f;
                if (isCapital)
                {
                    score -= 1000f; // Never suggest capital if another fief exists
                }

                // Prefer Towns first, then Villages, then Cities
                switch (tier)
                {
                    case FiefTier.Town: score += 45f; break;
                    case FiefTier.Village: score += 28f; break;
                    case FiefTier.City: score += 18f; break;
                    default: score += 0f; break;
                }

                // Border bonus (exciting strategic frontier!)
                bool isLandBorder = false;
                bool isSeaBorder = false;
                if (f.landNeighbors != null)
                {
                    for (int n = 0; n < f.landNeighbors.Length; n++)
                    {
                        CongiaFiefDef nb = world.GetFief(f.landNeighbors[n]);
                        if (nb != null && nb.initialKingdomId != kingdomId)
                        {
                            isLandBorder = true;
                            break;
                        }
                    }
                }
                if (f.seaNeighbors != null)
                {
                    for (int n = 0; n < f.seaNeighbors.Length; n++)
                    {
                        CongiaFiefDef nb = world.GetFief(f.seaNeighbors[n]);
                        if (nb != null && nb.initialKingdomId != kingdomId)
                        {
                            isSeaBorder = true;
                            break;
                        }
                    }
                }

                if (isLandBorder) score += 26f;
                else if (isSeaBorder) score += 14f;

                // Road & water access + local economic flavor
                if (f.roadNeighbors != null && f.roadNeighbors.Length > 0)
                    score += Math.Min(15f, f.roadNeighbors.Length * 4.5f);
                if (f.hasRiver) score += 6f;
                if (f.isCoastal) score += 6f;
                if (f.localGoodIds != null && f.localGoodIds.Length > 0)
                    score += Math.Min(12f, f.localGoodIds.Length * 4f);
                if (f.hasWalls) score += 4f;

                float normProsp = f.prosperity <= 1.05f ? f.prosperity * 100f : f.prosperity;
                score += Math.Max(0f, Math.Min(100f, normProsp)) * 0.12f;

                // Deterministic tie-breaker by lower ID
                if (score > bestScore || (Math.Abs(score - bestScore) < 0.001f && f.id < bestId))
                {
                    bestScore = score;
                    bestId = f.id;
                }
            }

            return bestId;
        }

        public static CampaignState CreateNewCampaign(
            CongiaWorldBlueprint world,
            int chosenKingdomId,
            int chosenStartingFiefId,
            string lordName,
            string houseName,
            string bannerHex,
            int seed = 1337,
            CharacterCreationRequest playerCharacter = null)
        {
            if (world == null)
                throw new ArgumentNullException(nameof(world));

            world.BuildLookupCache();
            var rng = new Random(seed);

            // Validate chosen kingdom & starting fief
            CongiaKingdomDef chosenKingdom = world.GetKingdom(chosenKingdomId);
            if (chosenKingdom == null && world.kingdoms.Count > 0)
            {
                chosenKingdom = world.kingdoms[0];
                chosenKingdomId = chosenKingdom.id;
            }

            CongiaFiefDef chosenFiefDef = world.GetFief(chosenStartingFiefId);
            if (chosenFiefDef == null || chosenFiefDef.initialKingdomId != chosenKingdomId)
            {
                chosenStartingFiefId = SuggestStartingFief(world, chosenKingdomId);
                chosenFiefDef = world.GetFief(chosenStartingFiefId);
            }

            string cleanLordName = string.IsNullOrWhiteSpace(lordName) ? "Aldric" : lordName.Trim();
            string cleanHouseName = string.IsNullOrWhiteSpace(houseName) ? "House Vance" : houseName.Trim();
            string cleanBannerHex = string.IsNullOrWhiteSpace(bannerHex) ? "#C89D3C" : bannerHex.Trim();

            var state = new CampaignState
            {
                saveName = $"{cleanHouseName} ({chosenKingdom?.name ?? "Congia"})",
                seed = seed,
                year = world.startingYear > 0 ? world.startingYear : 576,
                month = 3, // Early Spring
                day = 1,
                totalDays = 0,
                nextEntityId = 1000
            };

            // 1. Initialize all Kingdoms
            var fiefCountByKingdom = new Dictionary<int, int>();
            for (int i = 0; i < world.fiefs.Count; i++)
            {
                CongiaFiefDef fd = world.fiefs[i];
                if (fd == null) continue;
                fiefCountByKingdom.TryGetValue(fd.initialKingdomId, out int cur);
                fiefCountByKingdom[fd.initialKingdomId] = cur + 1;
            }

            for (int i = 0; i < world.kingdoms.Count; i++)
            {
                CongiaKingdomDef kDef = world.kingdoms[i];
                if (kDef == null) continue;

                fiefCountByKingdom.TryGetValue(kDef.id, out int kFiefCount);
                PoliticalSystemType polSys = kDef.GetPoliticalSystem();

                var ks = new KingdomState
                {
                    id = kDef.id,
                    name = string.IsNullOrEmpty(kDef.name) ? $"Kingdom {kDef.id}" : kDef.name,
                    fullName = string.IsNullOrEmpty(kDef.fullName) ? kDef.name : kDef.fullName,
                    colorHex = string.IsNullOrEmpty(kDef.colorHex) ? "#888888" : kDef.colorHex,
                    politicalSystem = polSys,
                    rulerLordId = -1,
                    capitalFiefId = kDef.capitalFiefId,
                    suzerainKingdomId = -1,
                    treasury = kDef.initialTreasury > 0f ? kDef.initialTreasury : (1600f + kFiefCount * 45f),
                    vassalTaxRate = 0.15f,
                    warExhaustion = 0f,
                    nextElectionDay = polSys == PoliticalSystemType.MerchantRepublic ? 360 : 0
                };

                // Seed diplomacy relations
                if (kDef.diplomacyRelations != null)
                {
                    for (int r = 0; r < kDef.diplomacyRelations.Count; r++)
                    {
                        KingdomDiplomacyEntry rel = kDef.diplomacyRelations[r];
                        if (rel == null || rel.targetKingdomId <= 0 || rel.targetKingdomId == kDef.id) continue;
                        DiplomaticStance stance = rel.GetStance();
                        ks.SetRelation(rel.targetKingdomId, stance, GetInitialOpinionForStance(stance));
                        if (stance == DiplomaticStance.Vassal)
                        {
                            ks.suzerainKingdomId = rel.targetKingdomId;
                        }
                    }
                }

                // Seed tariffs from blueprint
                if (kDef.tariffs != null)
                {
                    for (int t = 0; t < kDef.tariffs.Count; t++)
                    {
                        KingdomTariffEntry tf = kDef.tariffs[t];
                        if (tf == null || tf.targetKingdomId <= 0 || tf.targetKingdomId == kDef.id) continue;
                        ks.SetTariff(tf.targetKingdomId, tf.rate, tf.embargo);
                    }
                }

                state.kingdoms.Add(ks);
            }

            state.RebuildLookupCaches();

            // Enforce symmetric suzerainty & ensure every kingdom pair has relation, tariff, and trade deal
            EnsureKingdomDiplomacyAndTrade(state);

            // 2. Initialize all 383 FiefStates
            for (int i = 0; i < world.fiefs.Count; i++)
            {
                CongiaFiefDef fDef = world.fiefs[i];
                if (fDef == null) continue;

                FiefState fs = CreateInitialFiefState(fDef, rng);
                state.fiefs.Add(fs);
            }
            state.RebuildLookupCaches();

            // 3. Allocate sequential Lord IDs starting at 1 (kept < 255 so GPU LUT Row2.g cleanly encodes every lord!)
            int nextLordId = 1;

            // Create Player Lord first? Let's keep ID 1 for the Player (super clear for debugging & LUT!)
            LordState player = CreatePlayerLord(
                nextLordId++,
                cleanLordName,
                cleanHouseName,
                cleanBannerHex,
                chosenKingdomId,
                chosenKingdom,
                chosenFiefDef);
            if (playerCharacter != null)
            {
                CharacterSystem.ApplyCreationRequest(player, playerCharacter, state.GetCalendar(), out _, state: null, applyResourceBonuses: true);
            }
            else
            {
                player.profile = CharacterSystem.CreateRandomProfile(state.GetCalendar(), rng, false, 22, 34);
            }
            state.playerLordId = player.id;
            state.lords.Add(player);

            if (chosenFiefDef != null)
            {
                FiefState playerFief = state.GetFief(chosenFiefDef.id);
                if (playerFief != null)
                {
                    playerFief.ownerLordId = player.id;
                    playerFief.ownerKingdomId = chosenKingdomId;
                    // Guarantee starter fief has a Barracks or Granary so player feels established
                    if (!playerFief.HasBuilding(BuildingType.Granary) &&
                        playerFief.buildings.Count < BuildingDatabase.GetMaxBuildingSlots(playerFief.tier))
                    {
                        playerFief.buildings.Add(new BuildingSlotState { buildingType = BuildingType.Granary, level = 1 });
                    }
                    playerFief.maxGarrison = BuildingDatabase.ComputeFiefMaxGarrison(playerFief);
                    playerFief.garrisonStrength = Math.Max(playerFief.garrisonStrength, (int)(playerFief.maxGarrison * 0.85f));
                }
            }

            // 4. Partition each kingdom into cohesive regional AI noble houses + 1 Ruler via spatial BFS clustering
            for (int kIdx = 0; kIdx < state.kingdoms.Count; kIdx++)
            {
                KingdomState kingdom = state.kingdoms[kIdx];
                CongiaKingdomDef kDef = world.GetKingdom(kingdom.id);
                PartitionKingdomIntoHouses(world, state, kingdom, kDef, chosenKingdomId, chosenStartingFiefId, rng, ref nextLordId);
            }

            // Ensure nextEntityId stays strictly above all lord IDs (and >= 1000 for non-lord entities)
            if (state.nextEntityId <= nextLordId)
                state.nextEntityId = nextLordId + 100;

            state.RebuildLookupCaches();

            // 5. Initialize intra-kingdom lord relations and starting political factions
            SeedLordRelationsAndFactions(state, rng);

            if (playerCharacter != null)
            {
                LifepathBonus lp = CharacterCatalog.GetTotalLifepathBonus(
                    playerCharacter.socialOrigin, playerCharacter.upbringing,
                    playerCharacter.definingMoment, playerCharacter.ambition);
                if (lp.opinionDelta != 0)
                {
                    for (int i = 0; i < state.lords.Count; i++)
                    {
                        LordState other = state.lords[i];
                        if (other == null || other.id == player.id || other.kingdomId != player.kingdomId) continue;
                        other.AdjustRelation(player.id, lp.opinionDelta);
                        player.AdjustRelation(other.id, lp.opinionDelta);
                    }
                }
            }

            // 6. Activate Congia's Day-1 active wars (e.g. Hazelshore-Ippolitanian War) with embargoes
            ActivateInitialWars(world, state);

            // 6b. Initialize full living economy (69 markets x 71 goods, routes, fief economies, fiscals)
            EconomyInitializer.Initialize(world, state, rng);

            // 6c. Initialize multi-generational Dynasty, Family Trees, traits & court bonds for all Great Houses
            DynastyInitializer.Initialize(state, rng);

            // 7. Chronicle opening entries
            string startFiefName = chosenFiefDef != null ? chosenFiefDef.DisplayName : "your domain";
            string kingdomLabel = chosenKingdom != null ? chosenKingdom.fullName : "Congia";
            state.AddLog(
                "Realm",
                $"{cleanLordName} of {cleanHouseName} assumes lordship over {startFiefName} in the {kingdomLabel}.",
                chosenStartingFiefId);

            for (int i = 0; i < state.wars.Count; i++)
            {
                WarState w = state.wars[i];
                if (w != null && w.isActive)
                {
                    state.AddLog("War", $"The {w.name} rages across Congia (begun {w.startYear} AE); wartime embargoes are in force.");
                }
            }

            return state;
        }

        private static FiefState CreateInitialFiefState(CongiaFiefDef fDef, Random rng)
        {
            FiefTier tier = fDef.GetFiefTier();
            float dev = fDef.development <= 1.05f ? fDef.development * 100f : fDef.development;
            float prosp = fDef.prosperity <= 1.05f ? fDef.prosperity * 100f : fDef.prosperity;

            // Clamp into lively gameplay ranges
            dev = ClampFloat(dev, tier == FiefTier.Capital ? 55f : (tier == FiefTier.City ? 40f : 12f), 96f);
            prosp = ClampFloat(prosp, tier == FiefTier.Capital ? 58f : (tier == FiefTier.City ? 42f : 18f), 95f);

            float loyalty = 72f + rng.Next(-5, 9) + (tier == FiefTier.Capital ? 8f : 0f);
            loyalty = ClampFloat(loyalty, 45f, 95f);

            var fs = new FiefState
            {
                fiefId = fDef.id,
                ownerKingdomId = fDef.initialKingdomId,
                ownerLordId = -1,
                occupierKingdomId = -1,
                occupierLordId = -1,
                tier = tier,
                population = Math.Max(300, fDef.population),
                development = (float)Math.Round(dev, 1),
                prosperity = (float)Math.Round(prosp, 1),
                loyalty = (float)Math.Round(loyalty, 1),
                taxPolicy = TaxPolicy.Normal,
                stewardAutoManage = false,
                lastInvestmentDay = -999
            };

            int maxSlots = BuildingDatabase.GetMaxBuildingSlots(tier);

            // Seed buildings faithfully from Congia province flags
            if (fDef.hasWalls)
                TryAddSeedBuilding(fs, maxSlots, BuildingType.Fortifications, (fDef.hasCitadel || tier == FiefTier.Capital) ? 2 : 1);

            if (fDef.hasCitadel)
                TryAddSeedBuilding(fs, maxSlots, BuildingType.Barracks, (tier == FiefTier.Capital || tier == FiefTier.City) ? 2 : 1);

            if (fDef.hasTemple)
                TryAddSeedBuilding(fs, maxSlots, BuildingType.Temple, tier == FiefTier.Capital ? 2 : 1);

            if (fDef.HasWaterAccess && (tier == FiefTier.Capital || tier == FiefTier.City || (fDef.isCoastal && fDef.urbanPop > 0)))
                TryAddSeedBuilding(fs, maxSlots, BuildingType.HarborWharf, tier == FiefTier.Capital ? 2 : 1);

            if (tier == FiefTier.Capital)
            {
                TryAddSeedBuilding(fs, maxSlots, BuildingType.MarketHall, 2);
                TryAddSeedBuilding(fs, maxSlots, BuildingType.Courthouse, 2);
                TryAddSeedBuilding(fs, maxSlots, BuildingType.Granary, 2);
                TryAddSeedBuilding(fs, maxSlots, BuildingType.Stables, 1);
                TryAddSeedBuilding(fs, maxSlots, BuildingType.ArcheryGrounds, 1);
            }
            else if (tier == FiefTier.City)
            {
                TryAddSeedBuilding(fs, maxSlots, BuildingType.MarketHall, 1);
                TryAddSeedBuilding(fs, maxSlots, BuildingType.Granary, 1);
                TryAddSeedBuilding(fs, maxSlots, BuildingType.Courthouse, 1);
                if (!fs.HasBuilding(BuildingType.Barracks))
                    TryAddSeedBuilding(fs, maxSlots, BuildingType.ArcheryGrounds, 1);
            }
            else if (tier == FiefTier.Town)
            {
                TryAddSeedBuilding(fs, maxSlots, (fDef.id % 2 == 0) ? BuildingType.Granary : BuildingType.MarketHall, 1);
                if (fDef.localGoodIds != null && fDef.localGoodIds.Length > 0)
                    TryAddSeedBuilding(fs, maxSlots, BuildingType.ResourceWorkshop, 1);
                if (fDef.roadNeighbors != null && fDef.roadNeighbors.Length >= 3)
                    TryAddSeedBuilding(fs, maxSlots, BuildingType.PavedRoads, 1);
            }
            else // Village
            {
                if (fDef.localGoodIds != null && fDef.localGoodIds.Length > 0 && fDef.id % 3 == 0)
                    TryAddSeedBuilding(fs, maxSlots, BuildingType.ResourceWorkshop, 1);
                else if (fDef.id % 2 == 0)
                    TryAddSeedBuilding(fs, maxSlots, BuildingType.Granary, 1);
            }

            fs.maxGarrison = BuildingDatabase.ComputeFiefMaxGarrison(fs);
            float fillRatio = tier == FiefTier.Capital ? 0.95f : (tier == FiefTier.City ? 0.90f : 0.82f);
            fs.garrisonStrength = Math.Max(40, (int)Math.Round(fs.maxGarrison * fillRatio));

            return fs;
        }

        private static void TryAddSeedBuilding(FiefState fief, int maxSlots, BuildingType type, int level)
        {
            if (fief.buildings.Count >= maxSlots) return;
            if (fief.HasBuilding(type)) return;
            fief.buildings.Add(new BuildingSlotState
            {
                buildingType = type,
                level = Math.Max(1, Math.Min(BuildingDatabase.MaxBuildingLevel, level))
            });
        }

    }
}
