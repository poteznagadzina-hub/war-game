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
    public static class CampaignWorldInitializer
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
            int seed = 1337)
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

            // 6. Activate Congia's Day-1 active wars (e.g. Hazelshore-Ippolitanian War) with embargoes
            ActivateInitialWars(world, state);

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

        private static void EnsureKingdomDiplomacyAndTrade(CampaignState state)
        {
            // First propagate Suzerain <-> Vassal symmetrically
            for (int i = 0; i < state.kingdoms.Count; i++)
            {
                KingdomState ka = state.kingdoms[i];
                for (int j = 0; j < state.kingdoms.Count; j++)
                {
                    if (i == j) continue;
                    KingdomState kb = state.kingdoms[j];

                    DiplomaticStance aToB = ka.GetStance(kb.id);
                    DiplomaticStance bToA = kb.GetStance(ka.id);

                    if (aToB == DiplomaticStance.Suzerain)
                    {
                        kb.suzerainKingdomId = ka.id;
                        if (bToA != DiplomaticStance.Vassal)
                            kb.SetRelation(ka.id, DiplomaticStance.Vassal, GetInitialOpinionForStance(DiplomaticStance.Vassal));
                    }
                    else if (aToB == DiplomaticStance.Vassal)
                    {
                        ka.suzerainKingdomId = kb.id;
                        if (bToA != DiplomaticStance.Suzerain)
                            kb.SetRelation(ka.id, DiplomaticStance.Suzerain, GetInitialOpinionForStance(DiplomaticStance.Suzerain));
                    }
                    else if (aToB == DiplomaticStance.War && bToA != DiplomaticStance.War)
                    {
                        kb.SetRelation(ka.id, DiplomaticStance.War, -85);
                    }
                }
            }

            // Ensure every pair has relation, tariff, and KingdomTradeDeal
            for (int i = 0; i < state.kingdoms.Count; i++)
            {
                KingdomState ka = state.kingdoms[i];
                for (int j = 0; j < state.kingdoms.Count; j++)
                {
                    if (i == j) continue;
                    KingdomState kb = state.kingdoms[j];

                    if (ka.GetRelation(kb.id) == null)
                        ka.SetRelation(kb.id, DiplomaticStance.Neutral, 0);

                    DiplomaticStance stance = ka.GetStance(kb.id);
                    if (ka.GetTariff(kb.id) == null)
                    {
                        bool embargo = stance == DiplomaticStance.War;
                        float rate = embargo ? 1.0f : GetDefaultTariffRate(stance);
                        ka.SetTariff(kb.id, rate, embargo);
                    }

                    if (ka.id < kb.id)
                    {
                        KingdomTariffEntry ta = ka.GetTariff(kb.id);
                        KingdomTariffEntry tb = kb.GetTariff(ka.id);
                        bool isEmbargo = stance == DiplomaticStance.War ||
                                         (ta != null && ta.embargo) ||
                                         (tb != null && tb.embargo);
                        bool isPact = !isEmbargo && (stance == DiplomaticStance.Ally ||
                                                     stance == DiplomaticStance.Friendly ||
                                                     stance == DiplomaticStance.Suzerain ||
                                                     stance == DiplomaticStance.Vassal);
                        float avgRate = ((ta != null ? ta.rate : 0.10f) + (tb != null ? tb.rate : 0.10f)) * 0.5f;

                        state.tradeDeals.Add(new KingdomTradeDeal
                        {
                            kingdomA = ka.id,
                            kingdomB = kb.id,
                            isTradePact = isPact,
                            isEmbargo = isEmbargo,
                            tariffRate = isEmbargo ? 1.0f : avgRate,
                            expiresOnDay = -1
                        });
                    }
                }
            }
        }

        private static float GetDefaultTariffRate(DiplomaticStance stance)
        {
            switch (stance)
            {
                case DiplomaticStance.War: return 1.0f;
                case DiplomaticStance.Rival: return 0.22f;
                case DiplomaticStance.Suspicion: return 0.15f;
                case DiplomaticStance.Neutral: return 0.10f;
                case DiplomaticStance.Friendly: return 0.05f;
                case DiplomaticStance.Ally:
                case DiplomaticStance.Suzerain:
                case DiplomaticStance.Vassal: return 0.03f;
                default: return 0.10f;
            }
        }

        private static int GetInitialOpinionForStance(DiplomaticStance stance)
        {
            switch (stance)
            {
                case DiplomaticStance.Ally: return 75;
                case DiplomaticStance.Friendly: return 45;
                case DiplomaticStance.Suzerain:
                case DiplomaticStance.Vassal: return 35;
                case DiplomaticStance.Neutral: return 0;
                case DiplomaticStance.Suspicion: return -25;
                case DiplomaticStance.Rival: return -55;
                case DiplomaticStance.War: return -85;
                default: return 0;
            }
        }

        private static void PartitionKingdomIntoHouses(
            CongiaWorldBlueprint world,
            CampaignState state,
            KingdomState kingdom,
            CongiaKingdomDef kDef,
            int chosenKingdomId,
            int chosenStartingFiefId,
            Random rng,
            ref int nextLordId)
        {
            List<CongiaFiefDef> kingdomFiefs = world.GetFiefsForKingdom(kingdom.id);
            if (kingdomFiefs.Count == 0) return;

            var unassigned = new HashSet<int>();
            var fiefDefsById = new Dictionary<int, CongiaFiefDef>(kingdomFiefs.Count);
            for (int i = 0; i < kingdomFiefs.Count; i++)
            {
                CongiaFiefDef fd = kingdomFiefs[i];
                fiefDefsById[fd.id] = fd;
                if (kingdom.id == chosenKingdomId && fd.id == chosenStartingFiefId)
                    continue; // Already assigned to player
                unassigned.Add(fd.id);
            }

            if (unassigned.Count == 0)
            {
                // Edge case: 1-fief kingdom where player owns the sole fief
                LordState player = state.GetPlayerLord();
                if (player != null)
                {
                    player.isRuler = true;
                    player.rank = NobleRank.Sovereign;
                    kingdom.rulerLordId = player.id;
                }
                return;
            }

            // Target house count: 3..8 major Great Houses per kingdom (~30-34 across Congia)
            int minHouses = Math.Min(3, unassigned.Count);
            int maxHouses = Math.Min(8, unassigned.Count);
            int targetHouses = (int)Math.Round(unassigned.Count / 14.0);
            if (targetHouses < minHouses) targetHouses = minHouses;
            if (targetHouses > maxHouses) targetHouses = maxHouses;

            // Step A: Pick seeds (seed 0 = Ruler at capital or closest fief to capital; rest via farthest-point sampling,
            // preferring well-connected interior fiefs so houses don't stall on 1-fief dead ends)
            var seeds = new List<int>(targetHouses);
            int rulerSeed = PickRulerSeed(world, kingdom.capitalFiefId, unassigned);
            seeds.Add(rulerSeed);
            unassigned.Remove(rulerSeed);

            while (seeds.Count < targetHouses && unassigned.Count > 0)
            {
                int farthestId = -1;
                float bestScore = -1f;

                foreach (int candId in unassigned)
                {
                    CongiaFiefDef cf = fiefDefsById[candId];
                    float minDistSq = float.MaxValue;
                    for (int s = 0; s < seeds.Count; s++)
                    {
                        CongiaFiefDef sf = fiefDefsById[seeds[s]];
                        float dx = cf.worldX - sf.worldX;
                        float dy = cf.worldY - sf.worldY;
                        float d2 = dx * dx + dy * dy;
                        if (d2 < minDistSq) minDistSq = d2;
                    }

                    int sameKingdomDeg = CountSameKingdomNeighbors(cf, fiefDefsById);
                    float connectivityMult = sameKingdomDeg >= 2 ? 1.0f : (sameKingdomDeg == 1 ? 0.55f : 0.25f);
                    float score = (float)Math.Sqrt(minDistSq) * connectivityMult;

                    if (score > bestScore || (Math.Abs(score - bestScore) < 0.0001f && candId < farthestId))
                    {
                        bestScore = score;
                        farthestId = candId;
                    }
                }

                if (farthestId < 0) break;
                seeds.Add(farthestId);
                unassigned.Remove(farthestId);
            }

            // Step B: Balanced smallest-cluster-first BFS flood-fill over kingdom-internal neighbors
            int houseCount = seeds.Count;
            var clusters = new List<List<int>>(houseCount);
            var landQueues = new List<Queue<int>>(houseCount);
            var seaQueues = new List<Queue<int>>(houseCount);

            for (int h = 0; h < houseCount; h++)
            {
                int seedId = seeds[h];
                clusters.Add(new List<int> { seedId });
                var lq = new Queue<int>();
                var sq = new Queue<int>();
                lq.Enqueue(seedId);
                sq.Enqueue(seedId);
                landQueues.Add(lq);
                seaQueues.Add(sq);
            }

            // Always grow the smallest cluster that still has an unclaimed land neighbor (then sea neighbor)
            var order = new int[houseCount];
            for (int h = 0; h < houseCount; h++) order[h] = h;

            while (unassigned.Count > 0)
            {
                Array.Sort(order, (a, b) =>
                {
                    int cmp = clusters[a].Count.CompareTo(clusters[b].Count);
                    return cmp != 0 ? cmp : a.CompareTo(b);
                });

                bool claimedAny = false;
                for (int idx = 0; idx < houseCount && unassigned.Count > 0; idx++)
                {
                    int h = order[idx];
                    if (TryClaimNeighborFromQueue(landQueues[h], fiefDefsById, unassigned, clusters[h], seaQueues[h], useSea: false))
                    {
                        claimedAny = true;
                        break; // Re-sort so smallest cluster always expands next
                    }
                }

                if (claimedAny) continue;

                // Try sea neighbors across smallest clusters
                for (int idx = 0; idx < houseCount && unassigned.Count > 0; idx++)
                {
                    int h = order[idx];
                    if (TryClaimNeighborFromQueue(seaQueues[h], fiefDefsById, unassigned, clusters[h], landQueues[h], useSea: true))
                    {
                        claimedAny = true;
                        break;
                    }
                }

                if (!claimedAny) break;
            }

            // Final fallback: assign any disconnected kingdom enclave fief to the geographically nearest cluster
            if (unassigned.Count > 0)
            {
                var leftovers = new List<int>(unassigned);
                leftovers.Sort();
                for (int i = 0; i < leftovers.Count; i++)
                {
                    int fid = leftovers[i];
                    CongiaFiefDef ff = fiefDefsById[fid];
                    int bestCluster = 0;
                    float bestScore = float.MaxValue;

                    for (int h = 0; h < houseCount; h++)
                    {
                        float minDistSq = float.MaxValue;
                        for (int c = 0; c < clusters[h].Count; c++)
                        {
                            CongiaFiefDef cf = fiefDefsById[clusters[h][c]];
                            float dx = ff.worldX - cf.worldX;
                            float dy = ff.worldY - cf.worldY;
                            float d2 = dx * dx + dy * dy;
                            if (d2 < minDistSq) minDistSq = d2;
                        }

                        float sizePenalty = clusters[h].Count * 3.5f;
                        float totalScore = (float)Math.Sqrt(minDistSq) + sizePenalty;
                        if (totalScore < bestScore)
                        {
                            bestScore = totalScore;
                            bestCluster = h;
                        }
                    }

                    clusters[bestCluster].Add(fid);
                    unassigned.Remove(fid);
                }
            }

            // Step C: Instantiate Ruler (cluster 0) + AI Noble Houses (clusters 1..houseCount-1)
            string culture = kDef != null ? kDef.cultureName : string.Empty;
            var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int h = 0; h < houseCount; h++)
            {
                bool isRuler = (h == 0);
                List<int> ownedIds = clusters[h];
                int lordId = nextLordId++;

                PickCultureNameAndHouse(culture, kingdom.id, h, isRuler, rng, usedNames, out string lName, out string hName);

                int seatFiefId = PickBestSeatFief(ownedIds, fiefDefsById, isRuler ? kingdom.capitalFiefId : -1);
                CongiaFiefDef seatDef = fiefDefsById[seatFiefId];
                NobleRank rank = BuildingDatabase.GetRankForFiefCount(ownedIds.Count, isRuler);

                var lord = new LordState
                {
                    id = lordId,
                    name = lName,
                    houseName = hName,
                    bannerColorHex = isRuler ? kingdom.colorHex : HeraldicPalette[(lordId + kingdom.id * 3) % HeraldicPalette.Length],
                    kingdomId = kingdom.id,
                    isPlayer = false,
                    isRuler = isRuler,
                    rank = rank,
                    personality = PickPersonality(kingdom.politicalSystem, isRuler, rng),
                    gold = isRuler ? (1900f + rng.Next(0, 600)) : (650f + ownedIds.Count * 135f + rng.Next(0, 220)),
                    influence = isRuler ? (65f + rng.Next(0, 25)) : (18f + ownedIds.Count * 5f + rng.Next(0, 12)),
                    renown = isRuler ? (55f + rng.Next(0, 25)) : (12f + ownedIds.Count * 4f + rng.Next(0, 14)),
                    imperialMerit = isRuler ? 60f : (8f + ownedIds.Count * 3f + rng.Next(0, 10)),
                    factionId = -1
                };

                int squadCount = isRuler
                    ? Math.Min(BuildingDatabase.GetRankSquadCap(rank), 9)
                    : Math.Min(BuildingDatabase.GetRankSquadCap(rank), Math.Max(6, Math.Min(9, 5 + ownedIds.Count / 4)));

                lord.army = BuildCultureWarhost(
                    kingdom.politicalSystem,
                    culture,
                    seatDef,
                    squadCount,
                    isRuler ? $"{kingdom.name} Royal Guard" : $"{hName} Retinue");

                state.lords.Add(lord);

                if (isRuler)
                    kingdom.rulerLordId = lord.id;

                for (int c = 0; c < ownedIds.Count; c++)
                {
                    FiefState fs = state.GetFief(ownedIds[c]);
                    if (fs != null)
                    {
                        fs.ownerLordId = lord.id;
                        fs.ownerKingdomId = kingdom.id;
                    }
                }
            }
        }

        private static bool TryClaimNeighborFromQueue(
            Queue<int> queue,
            Dictionary<int, CongiaFiefDef> kingdomFiefs,
            HashSet<int> unassigned,
            List<int> cluster,
            Queue<int> secondaryQueue,
            bool useSea)
        {
            while (queue.Count > 0)
            {
                int curId = queue.Peek();
                if (!kingdomFiefs.TryGetValue(curId, out CongiaFiefDef curDef))
                {
                    queue.Dequeue();
                    continue;
                }

                // Prefer roadNeighbors, then landNeighbors (or seaNeighbors when useSea)
                int claimed = -1;
                if (!useSea)
                {
                    claimed = FindFirstUnassigned(curDef.roadNeighbors, unassigned);
                    if (claimed < 0) claimed = FindFirstUnassigned(curDef.landNeighbors, unassigned);
                }
                else
                {
                    claimed = FindFirstUnassigned(curDef.seaNeighbors, unassigned);
                }

                if (claimed >= 0)
                {
                    unassigned.Remove(claimed);
                    cluster.Add(claimed);
                    queue.Enqueue(claimed);
                    secondaryQueue.Enqueue(claimed);
                    return true;
                }

                // No more unclaimed neighbors from curId
                queue.Dequeue();
            }

            return false;
        }

        private static int CountSameKingdomNeighbors(CongiaFiefDef f, Dictionary<int, CongiaFiefDef> kingdomFiefs)
        {
            if (f == null) return 0;
            int count = 0;
            if (f.landNeighbors != null)
            {
                for (int i = 0; i < f.landNeighbors.Length; i++)
                {
                    if (kingdomFiefs.ContainsKey(f.landNeighbors[i])) count++;
                }
            }
            if (f.seaNeighbors != null)
            {
                for (int i = 0; i < f.seaNeighbors.Length; i++)
                {
                    if (kingdomFiefs.ContainsKey(f.seaNeighbors[i])) count++;
                }
            }
            return count;
        }

        private static int FindFirstUnassigned(int[] neighbors, HashSet<int> unassigned)
        {
            if (neighbors == null) return -1;
            for (int i = 0; i < neighbors.Length; i++)
            {
                if (unassigned.Contains(neighbors[i]))
                    return neighbors[i];
            }
            return -1;
        }

        private static int PickRulerSeed(CongiaWorldBlueprint world, int capitalFiefId, HashSet<int> unassigned)
        {
            if (unassigned.Contains(capitalFiefId))
                return capitalFiefId;

            CongiaFiefDef cap = world.GetFief(capitalFiefId);
            int bestId = -1;
            float bestDistSq = float.MaxValue;
            foreach (int id in unassigned)
            {
                CongiaFiefDef fd = world.GetFief(id);
                if (cap == null || fd == null)
                {
                    if (bestId < 0 || id < bestId) bestId = id;
                    continue;
                }
                float dx = fd.worldX - cap.worldX;
                float dy = fd.worldY - cap.worldY;
                float d2 = dx * dx + dy * dy;
                if (d2 < bestDistSq)
                {
                    bestDistSq = d2;
                    bestId = id;
                }
            }
            return bestId;
        }

        private static int PickBestSeatFief(List<int> ownedIds, Dictionary<int, CongiaFiefDef> defs, int preferredCapitalId)
        {
            if (preferredCapitalId > 0 && ownedIds.Contains(preferredCapitalId))
                return preferredCapitalId;

            int bestId = ownedIds[0];
            int bestScore = -1;
            for (int i = 0; i < ownedIds.Count; i++)
            {
                CongiaFiefDef fd = defs[ownedIds[i]];
                int tierScore = (int)fd.GetFiefTier() * 100000 + fd.population;
                if (tierScore > bestScore)
                {
                    bestScore = tierScore;
                    bestId = fd.id;
                }
            }
            return bestId;
        }

        private static LordState CreatePlayerLord(
            int id,
            string lordName,
            string houseName,
            string bannerHex,
            int kingdomId,
            CongiaKingdomDef kingdomDef,
            CongiaFiefDef startFief)
        {
            PoliticalSystemType polSys = kingdomDef != null ? kingdomDef.GetPoliticalSystem() : PoliticalSystemType.FeudalMonarchy;
            string culture = kingdomDef != null ? kingdomDef.cultureName : string.Empty;

            return new LordState
            {
                id = id,
                name = lordName,
                houseName = houseName,
                bannerColorHex = bannerHex,
                kingdomId = kingdomId,
                isPlayer = true,
                isRuler = false,
                rank = NobleRank.Baron,
                personality = LordPersonality.Ambitious,
                gold = PlayerStartingGold,
                influence = PlayerStartingInfluence,
                renown = PlayerStartingRenown,
                imperialMerit = PlayerStartingMerit,
                factionId = -1,
                army = BuildCultureWarhost(polSys, culture, startFief, 4, $"{houseName} Guard")
            };
        }

        private static CampaignArmyState BuildCultureWarhost(
            PoliticalSystemType polSys,
            string cultureName,
            CongiaFiefDef seatFief,
            int squadCount,
            string commanderName)
        {
            string cLower = (cultureName ?? string.Empty).ToLowerInvariant();
            bool isNomadic = polSys == PoliticalSystemType.NomadicClanMeritocracy || cLower.Contains("hetall") || cLower.Contains("nomad");
            bool isNaval = cLower.Contains("angshire") || cLower.Contains("kent");
            bool isMerchant = polSys == PoliticalSystemType.MerchantRepublic;
            bool isImperial = polSys == PoliticalSystemType.ImperialBureaucracy;

            SquadLoadout commander;
            if (isNomadic)
            {
                commander = MakeLoadout(commanderName, UnitType.Commander, WeaponType.Lance, ArmorType.Medium, SecondaryType.LightSteed);
            }
            else if (isMerchant)
            {
                commander = MakeLoadout(commanderName, UnitType.Commander, WeaponType.ArmingSword, ArmorType.Medium, SecondaryType.FootGuard);
            }
            else if (isImperial)
            {
                commander = MakeLoadout(commanderName, UnitType.Commander, WeaponType.ArmingSword, ArmorType.Heavy, SecondaryType.Warhorse);
            }
            else
            {
                commander = MakeLoadout(commanderName, UnitType.Commander, WeaponType.ArmingSword, ArmorType.Medium, SecondaryType.Warhorse);
            }

            var template = new List<SquadLoadout>();
            if (isNomadic)
            {
                template.Add(MakeLoadout("Steppe Horsebows", UnitType.Cavalry, WeaponType.HorseBow, ArmorType.Light, SecondaryType.LightSteed));
                template.Add(MakeLoadout("Clan Lancers", UnitType.Cavalry, WeaponType.Lance, ArmorType.Medium, SecondaryType.Warhorse));
                template.Add(MakeLoadout("Outrider Sabers", UnitType.Cavalry, WeaponType.CavalrySaber, ArmorType.Light, SecondaryType.LightSteed));
                template.Add(MakeLoadout("Steppe Spearmen", UnitType.Infantry, WeaponType.Polearm, ArmorType.Light, SecondaryType.None));
                template.Add(MakeLoadout("Khan's Horsebows", UnitType.Cavalry, WeaponType.HorseBow, ArmorType.Medium, SecondaryType.Warhorse));
                template.Add(MakeLoadout("Heavy Keshik", UnitType.Cavalry, WeaponType.Lance, ArmorType.Heavy, SecondaryType.BardedDestrier));
                template.Add(MakeLoadout("Skirmish Archers", UnitType.Archers, WeaponType.Shortbow, ArmorType.Light, SecondaryType.Buckler));
            }
            else if (isMerchant)
            {
                template.Add(MakeLoadout("Civic Men-at-Arms", UnitType.Infantry, WeaponType.ArmingSword, ArmorType.Medium, SecondaryType.HeaterShield));
                template.Add(MakeLoadout("Guild Halberdiers", UnitType.Infantry, WeaponType.Polearm, ArmorType.Medium, SecondaryType.None));
                template.Add(MakeLoadout("Pavise Arbalests", UnitType.Archers, WeaponType.Crossbow, ArmorType.Light, SecondaryType.Pavise));
                template.Add(MakeLoadout("Mercenary Outriders", UnitType.Cavalry, WeaponType.CavalrySaber, ArmorType.Light, SecondaryType.LightSteed));
                template.Add(MakeLoadout("Charter Shieldwall", UnitType.Infantry, WeaponType.ArmingSword, ArmorType.Heavy, SecondaryType.TowerShield));
                template.Add(MakeLoadout("Republic Crossbows", UnitType.Archers, WeaponType.Crossbow, ArmorType.Medium, SecondaryType.Pavise));
                template.Add(MakeLoadout("Patrician Lancers", UnitType.Cavalry, WeaponType.Lance, ArmorType.Medium, SecondaryType.Warhorse));
            }
            else if (isNaval)
            {
                template.Add(MakeLoadout("Shore Guard", UnitType.Infantry, WeaponType.ArmingSword, ArmorType.Medium, SecondaryType.HeaterShield));
                template.Add(MakeLoadout("Boarding Axes", UnitType.Infantry, WeaponType.Greataxe, ArmorType.Medium, SecondaryType.None));
                template.Add(MakeLoadout("Coastal Longbows", UnitType.Archers, WeaponType.Longbow, ArmorType.Light, SecondaryType.None));
                template.Add(MakeLoadout("Coastal Sabers", UnitType.Cavalry, WeaponType.CavalrySaber, ArmorType.Light, SecondaryType.LightSteed));
                template.Add(MakeLoadout("Harbor Halberds", UnitType.Infantry, WeaponType.Polearm, ArmorType.Medium, SecondaryType.None));
                template.Add(MakeLoadout("Marine Skirmishers", UnitType.Archers, WeaponType.Shortbow, ArmorType.Light, SecondaryType.Buckler));
                template.Add(MakeLoadout("Ward Lancers", UnitType.Cavalry, WeaponType.Lance, ArmorType.Medium, SecondaryType.Warhorse));
            }
            else if (isImperial)
            {
                template.Add(MakeLoadout("Imperial Shieldwall", UnitType.Infantry, WeaponType.ArmingSword, ArmorType.Medium, SecondaryType.HeaterShield));
                template.Add(MakeLoadout("Imperial Halberds", UnitType.Infantry, WeaponType.Polearm, ArmorType.Medium, SecondaryType.None));
                template.Add(MakeLoadout("Legion Crossbows", UnitType.Archers, WeaponType.Crossbow, ArmorType.Light, SecondaryType.Pavise));
                template.Add(MakeLoadout("Cataphract Lancers", UnitType.Cavalry, WeaponType.Lance, ArmorType.Medium, SecondaryType.Warhorse));
                template.Add(MakeLoadout("Praetorian Guard", UnitType.Infantry, WeaponType.ArmingSword, ArmorType.Heavy, SecondaryType.TowerShield));
                template.Add(MakeLoadout("Imperial Longbows", UnitType.Archers, WeaponType.Longbow, ArmorType.Light, SecondaryType.None));
                template.Add(MakeLoadout("Barded Knights", UnitType.Cavalry, WeaponType.Lance, ArmorType.Heavy, SecondaryType.BardedDestrier));
            }
            else // Feudal Monarchy (Hazelshore / Westen)
            {
                template.Add(MakeLoadout("House Men-at-Arms", UnitType.Infantry, WeaponType.ArmingSword, ArmorType.Medium, SecondaryType.HeaterShield));
                template.Add(MakeLoadout("Levy Halberdiers", UnitType.Infantry, WeaponType.Polearm, ArmorType.Medium, SecondaryType.None));
                template.Add(MakeLoadout("Yeoman Longbows", UnitType.Archers, WeaponType.Longbow, ArmorType.Light, SecondaryType.None));
                template.Add(MakeLoadout("Knightly Lancers", UnitType.Cavalry, WeaponType.Lance, ArmorType.Medium, SecondaryType.Warhorse));
                template.Add(MakeLoadout("Iron Footmen", UnitType.Infantry, WeaponType.ArmingSword, ArmorType.Heavy, SecondaryType.TowerShield));
                template.Add(MakeLoadout("Royal Arbalests", UnitType.Archers, WeaponType.Crossbow, ArmorType.Light, SecondaryType.Pavise));
                template.Add(MakeLoadout("Outrider Sabers", UnitType.Cavalry, WeaponType.CavalrySaber, ArmorType.Light, SecondaryType.LightSteed));
            }

            int count = Math.Max(1, Math.Min(squadCount, EquipmentDatabase.MaxCombatSquads));
            var squads = new List<CampaignSquadEntry>(count);
            for (int i = 0; i < count; i++)
            {
                SquadLoadout src = template[i % template.Count].Clone();
                EquipmentDatabase.SanitizeLoadout(src);
                squads.Add(new CampaignSquadEntry { loadout = src, hpRatio = 1f });
            }

            var army = new CampaignArmyState
            {
                currentFiefId = seatFief != null ? seatFief.id : -1,
                worldX = seatFief != null ? seatFief.worldX : 0f,
                worldY = seatFief != null ? seatFief.worldY : 0f,
                targetFiefId = -1,
                isMoving = false,
                isInSiege = false,
                morale = 88,
                commander = commander,
                commanderHpRatio = 1f,
                squads = squads
            };
            LogisticsSystem.SeedStartingSupplies(army);
            return army;
        }

        private static SquadLoadout MakeLoadout(string name, UnitType unitType, WeaponType weapon, ArmorType armor, SecondaryType secondary)
        {
            var l = new SquadLoadout
            {
                squadName = name,
                unitType = unitType,
                weapon = weapon,
                armor = armor,
                secondary = secondary
            };
            EquipmentDatabase.SanitizeLoadout(l);
            return l;
        }

        private static void PickCultureNameAndHouse(
            string cultureName,
            int kingdomId,
            int houseIndex,
            bool isRuler,
            Random rng,
            HashSet<string> usedNames,
            out string firstName,
            out string houseName)
        {
            string cLower = (cultureName ?? string.Empty).ToLowerInvariant();
            string[] firstPool;
            string[] housePool;

            if (cLower.Contains("hetall") || cLower.Contains("nomad"))
            {
                firstPool = HetallianFirstNames;
                housePool = HetallianHouses;
            }
            else if (cLower.Contains("angshire") || cLower.Contains("naval"))
            {
                firstPool = AngshireFirstNames;
                housePool = AngshireHouses;
            }
            else if (cLower.Contains("west"))
            {
                firstPool = WestenFirstNames;
                housePool = WestenHouses;
            }
            else
            {
                firstPool = EnlandicFirstNames;
                housePool = EnlandicHouses;
            }

            int nameOffset = (kingdomId * 7 + houseIndex) % firstPool.Length;
            int houseOffset = isRuler ? ((kingdomId - 1) % 2) : (1 + (kingdomId * 5 + houseIndex) % (housePool.Length - 1));

            firstName = firstPool[nameOffset];
            houseName = housePool[houseOffset];

            // Guarantee uniqueness within kingdom
            int attempts = 0;
            while (usedNames.Contains(houseName) && attempts < housePool.Length)
            {
                houseOffset = (houseOffset + 1) % housePool.Length;
                houseName = housePool[houseOffset];
                attempts++;
            }
            if (usedNames.Contains(houseName))
                houseName = houseName + " Minor";
            usedNames.Add(houseName);

            attempts = 0;
            while (usedNames.Contains(firstName) && attempts < firstPool.Length)
            {
                firstName = firstPool[(nameOffset + attempts + 1) % firstPool.Length];
                attempts++;
            }
            usedNames.Add(firstName);
        }

        private static LordPersonality PickPersonality(PoliticalSystemType system, bool isRuler, Random rng)
        {
            int roll = rng.Next(100);
            switch (system)
            {
                case PoliticalSystemType.MerchantRepublic:
                    if (roll < 42) return LordPersonality.Mercantile;
                    if (roll < 64) return LordPersonality.Cautious;
                    if (roll < 82) return LordPersonality.Ambitious;
                    return roll < 92 ? LordPersonality.Honorable : LordPersonality.Warlike;

                case PoliticalSystemType.NomadicClanMeritocracy:
                    if (roll < 45) return LordPersonality.Warlike;
                    if (roll < 75) return LordPersonality.Ambitious;
                    if (roll < 90) return LordPersonality.Honorable;
                    return LordPersonality.Cautious;

                case PoliticalSystemType.ImperialBureaucracy:
                    if (roll < 35) return LordPersonality.Cautious;
                    if (roll < 62) return LordPersonality.Honorable;
                    if (roll < 82) return LordPersonality.Ambitious;
                    return roll < 92 ? LordPersonality.Mercantile : LordPersonality.Warlike;

                default: // FeudalMonarchy
                    if (isRuler && roll < 40) return LordPersonality.Honorable;
                    if (roll < 28) return LordPersonality.Honorable;
                    if (roll < 54) return LordPersonality.Ambitious;
                    if (roll < 74) return LordPersonality.Warlike;
                    return roll < 88 ? LordPersonality.Cautious : LordPersonality.Mercantile;
            }
        }

        private static void SeedLordRelationsAndFactions(CampaignState state, Random rng)
        {
            for (int kIdx = 0; kIdx < state.kingdoms.Count; kIdx++)
            {
                KingdomState kingdom = state.kingdoms[kIdx];
                List<LordState> kLords = state.GetLordsInKingdom(kingdom.id);
                if (kLords.Count == 0) continue;

                // Seed bilateral relations within the kingdom
                for (int i = 0; i < kLords.Count; i++)
                {
                    LordState a = kLords[i];
                    for (int j = i + 1; j < kLords.Count; j++)
                    {
                        LordState b = kLords[j];
                        int baseScore;
                        if (a.isRuler || b.isRuler)
                            baseScore = rng.Next(10, 36);
                        else if (a.isPlayer || b.isPlayer)
                            baseScore = rng.Next(-4, 18);
                        else
                            baseScore = rng.Next(-18, 28);

                        a.SetRelation(b.id, baseScore);
                        b.SetRelation(a.id, baseScore);
                    }
                }

                // Seed 1-2 thematic political factions per kingdom among AI vassals
                var aiVassals = new List<LordState>();
                for (int i = 0; i < kLords.Count; i++)
                {
                    if (!kLords[i].isRuler && !kLords[i].isPlayer)
                        aiVassals.Add(kLords[i]);
                }

                if (aiVassals.Count < 2) continue;

                FactionType primaryType;
                string primaryName;
                if (kingdom.suzerainKingdomId > 0)
                {
                    primaryType = FactionType.IndependenceLeague;
                    primaryName = $"{kingdom.name} Sovereignty League";
                }
                else if (kingdom.politicalSystem == PoliticalSystemType.MerchantRepublic)
                {
                    primaryType = FactionType.MerchantGuild;
                    primaryName = $"{kingdom.name} Grand Exchange Guild";
                }
                else if (kingdom.politicalSystem == PoliticalSystemType.NomadicClanMeritocracy)
                {
                    primaryType = FactionType.WarParty;
                    primaryName = "Steppe Hawk Host";
                }
                else if (kingdom.politicalSystem == PoliticalSystemType.ImperialBureaucracy)
                {
                    primaryType = FactionType.ReformistLeague;
                    primaryName = "Imperial Reform Circle";
                }
                else
                {
                    primaryType = FactionType.WarParty;
                    primaryName = $"{kingdom.name} Martial Barons";
                }

                int f1Id = state.AllocateId();
                var f1 = new PoliticalFaction
                {
                    factionId = f1Id,
                    kingdomId = kingdom.id,
                    factionType = primaryType,
                    name = primaryName,
                    leaderLordId = aiVassals[0].id
                };

                int f1Members = Math.Min(4, Math.Max(2, aiVassals.Count / 3));
                for (int i = 0; i < f1Members && i < aiVassals.Count; i++)
                {
                    f1.memberLordIds.Add(aiVassals[i].id);
                    aiVassals[i].factionId = f1Id;
                }
                kingdom.factions.Add(f1);

                // Add a second opposing faction in larger realms
                if (aiVassals.Count >= 6)
                {
                    FactionType secondaryType = primaryType == FactionType.MerchantGuild
                        ? FactionType.ReformistLeague
                        : FactionType.MerchantGuild;
                    string secondaryName = secondaryType == FactionType.MerchantGuild
                        ? $"{kingdom.name} Free Burghers"
                        : $"{kingdom.name} Constitutional Compact";

                    int f2Id = state.AllocateId();
                    var f2 = new PoliticalFaction
                    {
                        factionId = f2Id,
                        kingdomId = kingdom.id,
                        factionType = secondaryType,
                        name = secondaryName,
                        leaderLordId = aiVassals[f1Members].id
                    };

                    int f2Limit = Math.Min(aiVassals.Count, f1Members + Math.Min(3, (aiVassals.Count - f1Members) / 2 + 1));
                    for (int i = f1Members; i < f2Limit; i++)
                    {
                        f2.memberLordIds.Add(aiVassals[i].id);
                        aiVassals[i].factionId = f2Id;
                    }
                    kingdom.factions.Add(f2);
                }
            }
        }

        private static void ActivateInitialWars(CongiaWorldBlueprint world, CampaignState state)
        {
            if (world.activeWars == null || world.activeWars.Count == 0)
                return;

            for (int i = 0; i < world.activeWars.Count; i++)
            {
                CongiaActiveWarDef wDef = world.activeWars[i];
                if (wDef == null) continue;
                if (wDef.attackerKingdomIds == null || wDef.attackerKingdomIds.Length == 0) continue;
                if (wDef.defenderKingdomIds == null || wDef.defenderKingdomIds.Length == 0) continue;

                var war = new WarState
                {
                    warId = state.AllocateId(),
                    name = string.IsNullOrEmpty(wDef.name) ? "Congian Border War" : wDef.name,
                    startYear = wDef.startYear > 0 ? wDef.startYear : state.year,
                    warscore = 0f,
                    isActive = true
                };

                for (int a = 0; a < wDef.attackerKingdomIds.Length; a++)
                {
                    int aid = wDef.attackerKingdomIds[a];
                    if (state.GetKingdom(aid) != null && !war.attackerKingdomIds.Contains(aid))
                        war.attackerKingdomIds.Add(aid);
                }

                for (int d = 0; d < wDef.defenderKingdomIds.Length; d++)
                {
                    int did = wDef.defenderKingdomIds[d];
                    if (state.GetKingdom(did) != null && !war.defenderKingdomIds.Contains(did))
                        war.defenderKingdomIds.Add(did);
                }

                if (war.attackerKingdomIds.Count == 0 || war.defenderKingdomIds.Count == 0)
                    continue;

                state.wars.Add(war);

                // Enforce War stance & mutual embargoes on all opposing belligerents
                for (int a = 0; a < war.attackerKingdomIds.Count; a++)
                {
                    KingdomState ka = state.GetKingdom(war.attackerKingdomIds[a]);
                    for (int d = 0; d < war.defenderKingdomIds.Count; d++)
                    {
                        KingdomState kd = state.GetKingdom(war.defenderKingdomIds[d]);
                        if (ka == null || kd == null) continue;

                        ka.SetRelation(kd.id, DiplomaticStance.War, -85);
                        kd.SetRelation(ka.id, DiplomaticStance.War, -85);
                        ka.SetTariff(kd.id, 1.0f, true);
                        kd.SetTariff(ka.id, 1.0f, true);

                        KingdomTradeDeal deal = state.GetTradeDeal(ka.id, kd.id);
                        if (deal != null)
                        {
                            deal.isEmbargo = true;
                            deal.isTradePact = false;
                            deal.tariffRate = 1.0f;
                        }
                        else
                        {
                            state.tradeDeals.Add(new KingdomTradeDeal
                            {
                                kingdomA = Math.Min(ka.id, kd.id),
                                kingdomB = Math.Max(ka.id, kd.id),
                                isTradePact = false,
                                isEmbargo = true,
                                tariffRate = 1.0f,
                                expiresOnDay = -1
                            });
                        }
                    }
                }
            }
        }

        private static float ClampFloat(float v, float min, float max)
        {
            if (v < min) return min;
            if (v > max) return max;
            return v;
        }
    }
}
