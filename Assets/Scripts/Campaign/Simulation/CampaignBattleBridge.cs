using System;
using System.Collections.Generic;
using System.Text;

namespace WarGame.Campaign
{
    /// <summary>
    /// Flat JsonUtility-compatible per-squad origin-town bonuses carried from recruitment into combat.
    /// </summary>
    [Serializable]
    public struct SquadOriginBonuses
    {
        public float weaponDamageBonusPct;
        public float armorBonusPct;
        public float rangedDamageBonusPct;
        public float rangedRangeBonusPct;
        public float cavalrySpeedBonusPct;
        public float courierSpeedBonusPct;

        public bool HasAny =>
            weaponDamageBonusPct > 0.0001f ||
            armorBonusPct > 0.0001f ||
            rangedDamageBonusPct > 0.0001f ||
            rangedRangeBonusPct > 0.0001f ||
            cavalrySpeedBonusPct > 0.0001f ||
            courierSpeedBonusPct > 0.0001f;
    }

    /// <summary>
    /// Serializable snapshot of everything needed to launch either a live tactical battle
    /// or a deterministic headless auto-resolve from a Campaign PendingEncounter.
    /// 100% Unity JsonUtility-compatible and ECall-free.
    /// </summary>
    [Serializable]
    public class CampaignBattleContext
    {
        public int encounterId;
        public EncounterKind kind;
        public int fiefId = -1;
        public string battleTitle;
        public int attackerLordId = -1;
        public int defenderLordId = -1; // -1 if garrison only
        public bool playerIsAttacker;
        public MapGenerationConfig terrainConfig;
        public int mapSeed;
        public float defenderFortificationBonus; // 0..0.35f from Fortifications building & wallIntegrity
        public float battleWorldX;
        public float battleWorldY;
        public bool hasBattleWorldPos;

        public ArmyPreset playerPreset;
        public List<float> playerSquadHpRatios = new List<float>();
        public List<SquadOriginBonuses> playerSquadOriginBonuses = new List<SquadOriginBonuses>();
        public float playerCommanderHpRatio = 1f;
        public float playerCourierSpeedBonusPct;

        public ArmyPreset enemyPreset;
        public List<float> enemySquadHpRatios = new List<float>();
        public List<SquadOriginBonuses> enemySquadOriginBonuses = new List<SquadOriginBonuses>();
        public float enemyCommanderHpRatio = 1f;
        public float enemyCourierSpeedBonusPct;
        public int enemyGarrisonStrength;

        // Tracks how many squads in enemyPreset belong to a stationed defender lord (before appended garrison squads)
        public int enemyDefenderLordSquadCount;
    }

    /// <summary>
    /// Serializable outcome returned by either live tactical combat (BattleManager)
    /// or deterministic auto-resolve (CampaignBattleBridge.AutoResolve).
    /// </summary>
    [Serializable]
    public class CampaignBattleResult
    {
        public int encounterId;
        public bool playerWon;
        public bool retreated;
        public float battleDurationSec;
        public int skillPointsAwarded;
        public List<float> survivingPlayerSquadHpRatios = new List<float>();
        public float survivingPlayerCommanderHpRatio;
        public List<float> survivingEnemySquadHpRatios = new List<float>();
        public float survivingEnemyCommanderHpRatio;
        public int lootGold;
        public float renownGained;
        public float influenceGained;
        public float meritGained;
        public float warscoreDelta; // Positive if player won, negative if player lost (0 for ClanDuel)
        public string summaryText;
    }

    /// <summary>
    /// Pure-C#, ECall-free bridge between the strategic Congia campaign layer
    /// and the real-time tactical battle layer (plus deterministic auto-resolve).
    /// </summary>
    public static class CampaignBattleBridge
    {
        private const float DestroyedThreshold = 0.02f;
        private const float MaxFortificationBonus = 0.35f;

        /// <summary>
        /// Maps a Congia fief's biome, elevation, rivers, coastline, and road network
        /// into a concrete tactical MapGenerationConfig (autoRandomize = false).
        /// Covers all 13 Azgaar/Congia biomes deterministically.
        /// </summary>
        public static MapGenerationConfig BuildTerrainConfig(CongiaFiefDef fief)
        {
            if (fief == null)
            {
                return new MapGenerationConfig
                {
                    autoRandomize = false,
                    forestDensity = 0.18f,
                    riverMode = RiverMode.None,
                    seaMode = SeaMode.None,
                    twistChaos = 0.50f,
                    hillIntensity = 0.25f,
                    lakeSetting = 0,
                    roadDensity = 0.40f
                };
            }

            float forestDensity = MapBiomeToForestDensity(fief.biomeId, fief.biomeName);

            // Azgaar land elevations span ~20 (sea level) to ~75+ (high peaks)
            float elevNorm = Clamp01((fief.avgElevation - 20f) / 55f);
            float hillIntensity = Clamp(0.05f + elevNorm * 0.90f, 0.05f, 0.95f);

            RiverMode riverMode = RiverMode.None;
            if (fief.hasRiver)
            {
                bool forked = (fief.id % 3 == 0) || IsWetlandBiome(fief.biomeId, fief.biomeName) || fief.burgCount >= 4;
                riverMode = forked ? RiverMode.Forked : RiverMode.Single;
            }

            SeaMode seaMode = SeaMode.None;
            if (fief.isCoastal)
            {
                bool bay = (fief.id % 2 == 0) || (fief.seaNeighbors != null && fief.seaNeighbors.Length >= 3);
                seaMode = bay ? SeaMode.Bay : SeaMode.Coast;
            }

            int roadCount = fief.roadNeighbors != null ? fief.roadNeighbors.Length : 0;
            float roadDensity = Clamp(0.10f + roadCount * 0.15f, 0.10f, 0.95f);

            int lakeSetting = 0;
            if (IsWetlandBiome(fief.biomeId, fief.biomeName))
                lakeSetting = 2;
            else if (forestDensity >= 0.36f && (fief.hasRiver || fief.id % 2 == 0))
                lakeSetting = 1;
            else if (forestDensity <= 0.06f)
                lakeSetting = 0;
            else
                lakeSetting = (fief.id % 4 == 0) ? 1 : 0;

            float twistChaos = Clamp(0.32f + hillIntensity * 0.45f + (fief.hasRiver ? 0.10f : 0f), 0.25f, 0.88f);

            return new MapGenerationConfig
            {
                autoRandomize = false,
                forestDensity = (float)Math.Round(forestDensity, 3),
                riverMode = riverMode,
                seaMode = seaMode,
                twistChaos = (float)Math.Round(twistChaos, 3),
                hillIntensity = (float)Math.Round(hillIntensity, 3),
                lakeSetting = lakeSetting,
                roadDensity = (float)Math.Round(roadDensity, 3)
            };
        }

        /// <summary>
        /// Samples a 9x9 tile window (radius 4) around exact Congia world coordinates (battleX, battleY)
        /// from the baked CongiaTerrainGrid, producing a concrete directional MapGenerationConfig
        /// with LocalTerrainSnapshot populated (autoRandomize = false).
        /// Falls back cleanly to fief-level BuildTerrainConfig when grid is null.
        /// </summary>
        public static MapGenerationConfig BuildLocalTerrainConfig(
            CongiaTerrainGrid grid,
            CongiaWorldBlueprint world,
            float battleX,
            float battleY,
            int fiefId,
            bool isSiege)
        {
            CongiaFiefDef fiefDef = world != null ? world.GetFief(fiefId) : null;
            if (grid == null)
            {
                return BuildTerrainConfig(fiefDef);
            }

            grid.WorldToGrid(battleX, battleY, out int cx, out int cy);

            const int radius = 4; // 9x9 tile window
            int[] biomeCounts = new int[13];
            int[] riverDirBuckets = new int[4]; // 0=E-W, 1=NE-SW, 2=N-S, 3=NW-SE

            int totalTiles = 0;
            int landTiles = 0;
            int forestTiles = 0;
            int seaTiles = 0;
            int lakeTiles = 0;
            int riverTiles = 0;
            int roadTiles = 0;
            int settlementTiles = 0;
            bool anyMajorOrForkRiver = false;

            float forestOffX = 0f, forestOffY = 0f;
            float seaOffX = 0f, seaOffY = 0f;

            float elevSum = 0f;
            float elevMax = 0f;
            float sumLandX = 0f, sumLandY = 0f;
            float sumLandX2 = 0f, sumLandY2 = 0f;
            float sumElevX = 0f, sumElevY = 0f;

            double rivCos2 = 0.0, rivSin2 = 0.0;
            double rivSumX = 0.0, rivSumY = 0.0, rivSumXX = 0.0, rivSumYY = 0.0, rivSumXY = 0.0;
            double roadSumX = 0.0, roadSumY = 0.0, roadSumXX = 0.0, roadSumYY = 0.0, roadSumXY = 0.0;

            for (int dy = -radius; dy <= radius; dy++)
            {
                int ty = cy + dy;
                for (int dx = -radius; dx <= radius; dx++)
                {
                    int tx = cx + dx;
                    TerrainTileSample s = grid.SampleTile(tx, ty);
                    if (!s.isValid) continue;

                    totalTiles++;

                    if (s.isLand)
                    {
                        landTiles++;
                        int b = ClampInt(s.biomeId, 0, 12);
                        biomeCounts[b]++;

                        float e = s.elevation;
                        elevSum += e;
                        if (e > elevMax) elevMax = e;
                        sumLandX += dx;
                        sumLandY += dy;
                        sumLandX2 += dx * dx;
                        sumLandY2 += dy * dy;
                        sumElevX += e * dx;
                        sumElevY += e * dy;

                        if (s.isForest)
                        {
                            forestTiles++;
                            forestOffX += dx;
                            forestOffY += dy;
                        }
                    }
                    else if (s.isLake)
                    {
                        lakeTiles++;
                    }
                    else
                    {
                        seaTiles++;
                        seaOffX += dx;
                        seaOffY += dy;
                    }

                    if (s.isRiver)
                    {
                        riverTiles++;
                        if (s.isMajorOrForkRiver) anyMajorOrForkRiver = true;
                        int dir8 = s.riverDir & 7;
                        riverDirBuckets[dir8 & 3]++;
                        double theta = dir8 * (Math.PI / 4.0);
                        rivCos2 += Math.Cos(2.0 * theta);
                        rivSin2 += Math.Sin(2.0 * theta);
                        rivSumX += dx;
                        rivSumY += dy;
                        rivSumXX += dx * dx;
                        rivSumYY += dy * dy;
                        rivSumXY += dx * dy;
                    }

                    if (s.isRoad)
                    {
                        roadTiles++;
                        roadSumX += dx;
                        roadSumY += dy;
                        roadSumXX += dx * dx;
                        roadSumYY += dy * dy;
                        roadSumXY += dx * dy;
                    }

                    if (s.isSettlement)
                    {
                        settlementTiles++;
                    }
                }
            }

            // 1. Dominant biome on land tiles (prefer non-marine biomes 1..12; fallback fiefDef)
            int dominantBiomeId = fiefDef != null ? ClampInt(fiefDef.biomeId, 0, 12) : 4;
            int bestBiomeCount = 0;
            for (int b = 1; b <= 12; b++)
            {
                if (biomeCounts[b] > bestBiomeCount)
                {
                    bestBiomeCount = biomeCounts[b];
                    dominantBiomeId = b;
                }
            }
            if (bestBiomeCount == 0 && biomeCounts[0] > 0)
            {
                dominantBiomeId = 0;
            }
            string biomeName = GetCleanBiomeName(dominantBiomeId, null);

            // 2. Local forest coverage, spatial bias, and pine ratio
            float biomeBaseForest = MapBiomeToForestDensity(dominantBiomeId, biomeName);
            float localForestDensity;
            if (forestTiles > 0 && landTiles > 0)
            {
                float rawCov = (float)forestTiles / landTiles;
                localForestDensity = Clamp(rawCov * 0.56f + biomeBaseForest * 0.14f, 0.06f, 0.65f);
            }
            else if (dominantBiomeId == 1 || dominantBiomeId == 2 || dominantBiomeId == 10 || dominantBiomeId == 11)
            {
                localForestDensity = Clamp(biomeBaseForest, 0.02f, 0.05f);
            }
            else
            {
                localForestDensity = Clamp(biomeBaseForest * 0.55f, 0.02f, 0.14f);
            }

            float forestBiasX = forestTiles > 0 ? Clamp((forestOffX / forestTiles) / 3.0f, -1f, 1f) : 0f;
            float forestBiasY = forestTiles > 0 ? Clamp((forestOffY / forestTiles) / 3.0f, -1f, 1f) : 0f;
            float pineRatio = GetBiomePineRatio(dominantBiomeId);

            // 3. Elevation stats & weighted uphill gradient (slopeDirX, slopeDirY)
            float localHillIntensity;
            float slopeDirX = 0f;
            float slopeDirY = 0f;
            if (landTiles > 0)
            {
                float meanElev = elevSum / landTiles;
                float effectiveElev = meanElev * 0.65f + elevMax * 0.35f;
                float elevNorm = Clamp01((effectiveElev - 20f) / 55f);
                localHillIntensity = Clamp(0.05f + elevNorm * 0.90f, 0.05f, 0.95f);

                if (landTiles >= 4)
                {
                    float meanX = sumLandX / landTiles;
                    float meanY = sumLandY / landTiles;
                    float varX = Math.Max(1f, sumLandX2 - landTiles * meanX * meanX);
                    float varY = Math.Max(1f, sumLandY2 - landTiles * meanY * meanY);
                    float gxSlope = (sumElevX - meanElev * sumLandX) / varX;
                    float gySlope = (sumElevY - meanElev * sumLandY) / varY;
                    float gMag = (float)Math.Sqrt(gxSlope * gxSlope + gySlope * gySlope);
                    if (gMag >= 0.12f)
                    {
                        float denom = Math.Max(2.2f, gMag);
                        slopeDirX = Clamp(gxSlope / denom, -1f, 1f);
                        slopeDirY = Clamp(gySlope / denom, -1f, 1f);
                    }
                }
            }
            else
            {
                float fallbackElev = fiefDef != null ? fiefDef.avgElevation : 26f;
                localHillIntensity = Clamp(0.05f + Clamp01((fallbackElev - 20f) / 55f) * 0.90f, 0.05f, 0.95f);
            }

            // 4. Local sea / coastline detection & compass vector toward water
            float waterCoverage = totalTiles > 0 ? (float)seaTiles / totalTiles : 0f;
            bool hasLocalSea = seaTiles >= 4 || waterCoverage >= 0.06f;
            float seaDirX = 0f;
            float seaDirY = 0f;
            if (seaTiles > 0)
            {
                float sx = seaOffX / seaTiles;
                float sy = seaOffY / seaTiles;
                float sLen = (float)Math.Sqrt(sx * sx + sy * sy);
                if (sLen > 0.15f)
                {
                    seaDirX = Clamp(sx / sLen, -1f, 1f);
                    seaDirY = Clamp(sy / sLen, -1f, 1f);
                }
            }

            SeaMode seaMode = SeaMode.None;
            if (hasLocalSea)
            {
                if (waterCoverage >= 0.55f && Math.Abs(seaDirX) < 0.35f && Math.Abs(seaDirY) < 0.35f)
                    seaMode = SeaMode.GreatSea;
                else if (Math.Abs(seaDirY) > 0.35f && Math.Abs(seaDirX) < 0.65f)
                    seaMode = SeaMode.Coast;
                else
                    seaMode = SeaMode.Bay;
            }

            // 5. Local lakes
            int localLakeCount = lakeTiles >= 14 ? 3 : (lakeTiles >= 7 ? 2 : (lakeTiles >= 2 ? 1 : 0));

            // 6. Local rivers & flow/principal-axis orientation
            bool hasLocalRiver = riverTiles >= 2;
            int activeRiverBuckets = 0;
            for (int b = 0; b < 4; b++)
            {
                if (riverDirBuckets[b] >= 2) activeRiverBuckets++;
            }
            bool hasDivergentRiver = activeRiverBuckets >= 2 &&
                ((riverDirBuckets[0] >= 2 && riverDirBuckets[2] >= 2) ||
                 (riverDirBuckets[1] >= 2 && riverDirBuckets[3] >= 2) ||
                 activeRiverBuckets >= 3);
            bool hasRiverFork = hasLocalRiver && ((anyMajorOrForkRiver && riverTiles >= 4) || hasDivergentRiver);

            float riverAngleDeg = 90f;
            if (hasLocalRiver)
            {
                if (rivCos2 * rivCos2 + rivSin2 * rivSin2 > 0.04)
                {
                    double deg = 0.5 * Math.Atan2(rivSin2, rivCos2) * (180.0 / Math.PI);
                    if (deg < 0.0) deg += 180.0;
                    riverAngleDeg = (float)deg;
                }
                else
                {
                    riverAngleDeg = ComputePrincipalAxisDeg(riverTiles, rivSumX, rivSumY, rivSumXX, rivSumYY, rivSumXY, 90f);
                }
            }

            RiverMode riverMode = !hasLocalRiver
                ? RiverMode.None
                : (hasRiverFork ? RiverMode.Forked : RiverMode.Single);

            // 7. Local roads & principal orientation
            float localRoadDensity;
            if (roadTiles > 0)
            {
                float roadCov = (float)roadTiles / Math.Max(1, landTiles);
                localRoadDensity = Clamp(0.18f + roadCov * 2.2f, 0.10f, 0.95f);
            }
            else
            {
                int rNeighbors = (fiefDef != null && fiefDef.roadNeighbors != null) ? fiefDef.roadNeighbors.Length : 0;
                localRoadDensity = rNeighbors > 0 ? 0.14f : 0.10f;
            }
            float roadAngleDeg = roadTiles >= 2
                ? ComputePrincipalAxisDeg(roadTiles, roadSumX, roadSumY, roadSumXX, roadSumYY, roadSumXY, 0f)
                : 0f;

            // 8. Settlement proximity & siege context
            bool isNearSettlement = settlementTiles > 0 || isSiege;
            float twistChaos = Clamp(0.30f + localHillIntensity * 0.45f + (hasLocalRiver ? 0.10f : 0f), 0.25f, 0.88f);

            var snapshot = new LocalTerrainSnapshot
            {
                hasLocalTerrain = true,
                dominantBiomeId = dominantBiomeId,
                biomeName = biomeName,
                localForestDensity = (float)Math.Round(localForestDensity, 3),
                pineRatio = (float)Math.Round(pineRatio, 3),
                forestBiasX = (float)Math.Round(forestBiasX, 3),
                forestBiasY = (float)Math.Round(forestBiasY, 3),
                localHillIntensity = (float)Math.Round(localHillIntensity, 3),
                slopeDirX = (float)Math.Round(slopeDirX, 3),
                slopeDirY = (float)Math.Round(slopeDirY, 3),
                hasLocalRiver = hasLocalRiver,
                hasRiverFork = hasRiverFork,
                riverAngleDeg = (float)Math.Round(riverAngleDeg, 1),
                hasLocalSea = hasLocalSea,
                seaDirX = (float)Math.Round(seaDirX, 3),
                seaDirY = (float)Math.Round(seaDirY, 3),
                waterCoverage = (float)Math.Round(waterCoverage, 3),
                localLakeCount = localLakeCount,
                localRoadDensity = (float)Math.Round(localRoadDensity, 3),
                roadAngleDeg = (float)Math.Round(roadAngleDeg, 1),
                isNearSettlement = isNearSettlement,
                isSiegeAssault = isSiege
            };

            return new MapGenerationConfig
            {
                autoRandomize = false,
                forestDensity = snapshot.localForestDensity,
                riverMode = riverMode,
                seaMode = seaMode,
                twistChaos = (float)Math.Round(twistChaos, 3),
                hillIntensity = snapshot.localHillIntensity,
                lakeSetting = localLakeCount,
                roadDensity = snapshot.localRoadDensity,
                localTerrain = snapshot
            };
        }

        /// <summary>
        /// Builds a scaled tactical ArmyPreset (2..8 combat squads + Castellan commander)
        /// reflecting fief garrison strength, military buildings, and kingdom culture.
        /// </summary>
        public static ArmyPreset GenerateGarrisonPreset(CongiaWorldBlueprint world, FiefState fief, KingdomState kingdom)
        {
            CongiaFiefDef fiefDef = (world != null && fief != null) ? world.GetFief(fief.fiefId) : null;
            CongiaKingdomDef kingdomDef = (world != null && kingdom != null) ? world.GetKingdom(kingdom.id) : null;

            string fiefName = fiefDef != null ? fiefDef.DisplayName : (fief != null ? $"Fief {fief.fiefId}" : "Stronghold");
            string culture = kingdomDef != null ? (kingdomDef.cultureName ?? string.Empty) : string.Empty;
            string cLower = culture.ToLowerInvariant();
            PoliticalSystemType polSys = kingdom != null ? kingdom.politicalSystem : PoliticalSystemType.FeudalMonarchy;

            bool isNomadic = polSys == PoliticalSystemType.NomadicClanMeritocracy || cLower.Contains("hetall") || cLower.Contains("nomad");
            bool isMerchant = polSys == PoliticalSystemType.MerchantRepublic;
            bool isImperial = polSys == PoliticalSystemType.ImperialBureaucracy;
            bool isNaval = cLower.Contains("angshire") || cLower.Contains("naval");

            int garrisonStrength = fief != null ? Math.Max(0, fief.garrisonStrength) : 140;
            int fortLv = fief != null ? fief.GetBuildingLevel(BuildingType.Fortifications) : 0;
            int barracksLv = fief != null ? fief.GetBuildingLevel(BuildingType.Barracks) : 0;
            int archeryLv = fief != null ? fief.GetBuildingLevel(BuildingType.ArcheryGrounds) : 0;
            int stablesLv = fief != null ? fief.GetBuildingLevel(BuildingType.Stables) : 0;

            int squadCount = ClampInt(2 + (int)Math.Floor(garrisonStrength / 95.0), 2, 8);
            if (fief != null && fief.tier == FiefTier.Capital && garrisonStrength >= 450)
                squadCount = Math.Max(squadCount, 7);

            ArmorType cmdArmor = (fortLv >= 2 || barracksLv >= 2) ? ArmorType.Heavy : ArmorType.Medium;
            SecondaryType cmdSecondary = (isNomadic && stablesLv >= 1) ? SecondaryType.Warhorse : SecondaryType.FootGuard;
            WeaponType cmdWeapon = isNomadic ? WeaponType.ArmingSword : WeaponType.ArmingSword;
            if (isNomadic && cmdSecondary == SecondaryType.Warhorse) cmdWeapon = WeaponType.Lance;

            SquadLoadout commander = MakeLoadout(
                $"Castellan of {fiefName}",
                UnitType.Commander,
                cmdWeapon,
                cmdArmor,
                cmdSecondary);

            // Quality tiers derived from Barracks & Fortifications
            ArmorType infArmor = (barracksLv >= 2 || fortLv >= 2)
                ? ArmorType.Heavy
                : ((barracksLv >= 1 || fortLv >= 1) ? ArmorType.Medium : ArmorType.Light);

            ArmorType archerArmor = (archeryLv >= 2 || fortLv >= 2) ? ArmorType.Medium : ArmorType.Light;
            ArmorType cavArmor = stablesLv >= 2 ? ArmorType.Heavy : (stablesLv >= 1 ? ArmorType.Medium : ArmorType.Light);

            // Compose a balanced garrison roster pool tailored to buildings & culture
            var pool = new List<SquadLoadout>(10);

            // 1. Core gatehouse infantry
            if (fortLv >= 1 || barracksLv >= 1)
            {
                SecondaryType shield = (fortLv >= 2 || isImperial || isMerchant) ? SecondaryType.TowerShield : SecondaryType.HeaterShield;
                string infName = isImperial ? "Citadel Legionaries"
                    : isMerchant ? "Civic Wall Guard"
                    : isNaval ? "Harbor Wardens"
                    : isNomadic ? "Ordu Camp Guard"
                    : "Keep Men-at-Arms";
                pool.Add(MakeLoadout(infName, UnitType.Infantry, WeaponType.ArmingSword, infArmor, shield));
            }
            else
            {
                pool.Add(MakeLoadout("Town Watch", UnitType.Infantry, WeaponType.ArmingSword, ArmorType.Light, SecondaryType.HeaterShield));
            }

            // 2. Rampart archers / crossbowmen
            if (archeryLv >= 1 || fortLv >= 1)
            {
                bool useCrossbow = archeryLv >= 2 || isMerchant || isImperial || fortLv >= 2;
                if (useCrossbow)
                {
                    SecondaryType sec = (fortLv >= 1 || archeryLv >= 1) ? SecondaryType.Pavise : SecondaryType.Buckler;
                    pool.Add(MakeLoadout("Rampart Arbalests", UnitType.Archers, WeaponType.Crossbow, archerArmor, sec));
                }
                else
                {
                    pool.Add(MakeLoadout("Wall Longbowmen", UnitType.Archers, WeaponType.Longbow, archerArmor, SecondaryType.None));
                }
            }
            else
            {
                pool.Add(MakeLoadout("Militia Bowmen", UnitType.Archers, WeaponType.Shortbow, ArmorType.Light, SecondaryType.Buckler));
            }

            // 3. Gatehouse polearm / anti-cavalry defenders
            string poleName = isNaval ? "Boarding Halberds"
                : isMerchant ? "Guild Halberdiers"
                : isImperial ? "Praetorian Pikes"
                : "Gatehouse Halberds";
            pool.Add(MakeLoadout(poleName, UnitType.Infantry, WeaponType.Polearm, infArmor,
                barracksLv >= 1 ? SecondaryType.HeaterShield : SecondaryType.None));

            // 4. Sally-out cavalry if Stables built or Nomadic culture
            if (stablesLv >= 1 || isNomadic)
            {
                if (isNomadic)
                {
                    pool.Add(MakeLoadout("Garrison Horsebows", UnitType.Cavalry, WeaponType.HorseBow,
                        stablesLv >= 2 ? ArmorType.Medium : ArmorType.Light,
                        stablesLv >= 2 ? SecondaryType.Warhorse : SecondaryType.LightSteed));
                }
                else
                {
                    WeaponType cavWep = stablesLv >= 2 ? WeaponType.Lance : WeaponType.CavalrySaber;
                    SecondaryType mount = stablesLv >= 3 ? SecondaryType.BardedDestrier
                        : (stablesLv >= 2 ? SecondaryType.Warhorse : SecondaryType.LightSteed);
                    pool.Add(MakeLoadout("Sally Outriders", UnitType.Cavalry, cavWep, cavArmor, mount));
                }
            }

            // 5. Additional wall archers / crossbows
            if (archeryLv >= 1)
            {
                if (isNaval || (!isMerchant && !isImperial && archeryLv == 1))
                    pool.Add(MakeLoadout("Tower Longbows", UnitType.Archers, WeaponType.Longbow, archerArmor, SecondaryType.None));
                else
                    pool.Add(MakeLoadout("Battlement Crossbows", UnitType.Archers, WeaponType.Crossbow, archerArmor, SecondaryType.Pavise));
            }
            else
            {
                pool.Add(MakeLoadout("Levy Skirmishers", UnitType.Archers, WeaponType.Shortbow, ArmorType.Light, SecondaryType.None));
            }

            // 6. Heavy shock infantry / reserve shieldwall
            if (isNaval && barracksLv >= 1)
                pool.Add(MakeLoadout("Dockside Axemen", UnitType.Infantry, WeaponType.Greataxe, infArmor, SecondaryType.None));
            else
                pool.Add(MakeLoadout("Inner Keep Guard", UnitType.Infantry, WeaponType.ArmingSword, infArmor,
                    fortLv >= 1 ? SecondaryType.TowerShield : SecondaryType.HeaterShield));

            // 7. Second cavalry / elite reserve
            if (stablesLv >= 2 || isNomadic)
            {
                pool.Add(MakeLoadout(isNomadic ? "Clan Guard Lancers" : "Garrison Lancers",
                    UnitType.Cavalry, WeaponType.Lance,
                    stablesLv >= 2 ? ArmorType.Heavy : ArmorType.Medium,
                    stablesLv >= 3 ? SecondaryType.BardedDestrier : SecondaryType.Warhorse));
            }
            else
            {
                pool.Add(MakeLoadout("Reserve Pikemen", UnitType.Infantry, WeaponType.Polearm, infArmor, SecondaryType.None));
            }

            // 8. Final bastion sharpshooters
            pool.Add(MakeLoadout("Citadel Marksmen", UnitType.Archers,
                (archeryLv >= 1 || fortLv >= 2) ? WeaponType.Crossbow : WeaponType.Longbow,
                archerArmor,
                (archeryLv >= 1 || fortLv >= 2) ? SecondaryType.Pavise : SecondaryType.None));

            var squads = new List<SquadLoadout>(squadCount);
            for (int i = 0; i < squadCount; i++)
            {
                SquadLoadout clone = pool[i % pool.Count].Clone();
                EquipmentDatabase.SanitizeLoadout(clone);
                squads.Add(clone);
            }

            return new ArmyPreset
            {
                id = $"garrison_{(fief != null ? fief.fiefId : 0)}",
                presetName = $"{fiefName} Garrison",
                isBuiltIn = false,
                commander = commander,
                squads = squads
            };
        }

        /// <summary>
        /// Packages player and enemy presets, HP ratios, Congia terrain config (local 9x9 tile
        /// sampling when CongiaTerrainGrid is supplied), and fortification bonuses for a
        /// FieldBattle, SiegeAssault (garrison + stationed defender if any), or ClanDuel.
        /// </summary>
        public static CampaignBattleContext BuildBattleContext(
            CampaignState state,
            CongiaWorldBlueprint world,
            PendingEncounter encounter,
            CongiaTerrainGrid terrain = null)
        {
            if (encounter == null)
                throw new ArgumentNullException(nameof(encounter));

            CongiaFiefDef fiefDef = world != null ? world.GetFief(encounter.fiefId) : null;
            FiefState fiefState = state != null ? state.GetFief(encounter.fiefId) : null;

            LordState attacker = state != null ? state.GetLord(encounter.attackerLordId) : null;
            LordState defender = (state != null && encounter.defenderLordId >= 0)
                ? state.GetLord(encounter.defenderLordId)
                : null;
            LordState playerLord = state != null ? state.GetPlayerLord() : null;

            bool playerIsAttacker = encounter.isPlayerAttacker;
            if (attacker != null && attacker.isPlayer) playerIsAttacker = true;
            else if (defender != null && defender.isPlayer) playerIsAttacker = false;

            // Resolve exact battle world coordinates (bx, by)
            float bx = 0f;
            float by = 0f;
            bool hasExactCoords = false;
            if (encounter.hasBattleWorldPos)
            {
                bx = encounter.battleWorldX;
                by = encounter.battleWorldY;
                hasExactCoords = true;
            }
            else if (encounter.kind != EncounterKind.SiegeAssault)
            {
                bool hasAttPos = attacker != null && attacker.army != null &&
                                 (Math.Abs(attacker.army.worldX) > 0.001f || Math.Abs(attacker.army.worldY) > 0.001f);
                bool hasDefPos = defender != null && defender.army != null &&
                                 (Math.Abs(defender.army.worldX) > 0.001f || Math.Abs(defender.army.worldY) > 0.001f);
                if (hasAttPos && hasDefPos)
                {
                    bx = (attacker.army.worldX + defender.army.worldX) * 0.5f;
                    by = (attacker.army.worldY + defender.army.worldY) * 0.5f;
                    hasExactCoords = true;
                }
                else if (hasAttPos)
                {
                    bx = attacker.army.worldX;
                    by = attacker.army.worldY;
                    hasExactCoords = true;
                }
                else if (hasDefPos)
                {
                    bx = defender.army.worldX;
                    by = defender.army.worldY;
                    hasExactCoords = true;
                }
            }

            if (!hasExactCoords && fiefDef != null)
            {
                bx = fiefDef.worldX;
                by = fiefDef.worldY;
            }

            bool isSiege = encounter.kind == EncounterKind.SiegeAssault;
            MapGenerationConfig terrainCfg = terrain != null
                ? BuildLocalTerrainConfig(terrain, world, bx, by, encounter.fiefId, isSiege)
                : BuildTerrainConfig(fiefDef);

            // Derive coordinate-sensitive deterministic mapSeed so battles at different corners
            // of the same province generate distinct local battlefields
            int baseSeed = state != null ? state.seed : 1337;
            int coordHash = unchecked(
                (int)Math.Round(bx * 100f) ^
                ((int)Math.Round(by * 100f) * 397) ^
                (encounter.fiefId * 7919) ^
                encounter.encounterId ^
                (baseSeed * 73856093));
            int mapSeed = (coordHash & 0x7FFFFFFF) % 8999999 + 100000;

            string seatName = fiefDef != null ? fiefDef.DisplayName : $"Fief {encounter.fiefId}";
            string fullPlace = fiefDef != null && !string.IsNullOrEmpty(fiefDef.fullName) ? fiefDef.fullName : seatName;

            string title;
            switch (encounter.kind)
            {
                case EncounterKind.SiegeAssault:
                    title = $"Assault on {seatName}";
                    break;
                case EncounterKind.ClanDuel:
                    title = $"Clan Duel for {seatName}";
                    break;
                default:
                    if (terrain != null || encounter.hasBattleWorldPos)
                    {
                        float distToSeat = 999f;
                        if (fiefDef != null)
                        {
                            float ddx = bx - fiefDef.worldX;
                            float ddy = by - fiefDef.worldY;
                            distToSeat = (float)Math.Sqrt(ddx * ddx + ddy * ddy);
                        }

                        if (distToSeat <= 3.5f || terrainCfg.localTerrain.isNearSettlement)
                        {
                            title = $"Battle near {seatName}";
                        }
                        else
                        {
                            int combinedSquads = (attacker?.army != null ? attacker.army.GetActiveSquadCount() : 0) +
                                                 (defender?.army != null ? defender.army.GetActiveSquadCount() : 0);
                            title = combinedSquads >= 9 ? $"Battle of {fullPlace}" : $"Skirmish in {fullPlace}";
                        }
                    }
                    else
                    {
                        title = $"Battle of {fullPlace}";
                    }
                    break;
            }

            float fortBonus = 0f;
            if (isSiege && fiefState != null)
            {
                fortBonus = ComputeDefenderFortificationBonus(fiefDef, fiefState);
            }

            var ctx = new CampaignBattleContext
            {
                encounterId = encounter.encounterId,
                kind = encounter.kind,
                fiefId = encounter.fiefId,
                battleTitle = title,
                attackerLordId = encounter.attackerLordId,
                defenderLordId = encounter.defenderLordId,
                playerIsAttacker = playerIsAttacker,
                terrainConfig = terrainCfg,
                mapSeed = mapSeed,
                defenderFortificationBonus = fortBonus,
                battleWorldX = bx,
                battleWorldY = by,
                hasBattleWorldPos = hasExactCoords || fiefDef != null,
                enemyGarrisonStrength = 0,
                enemyDefenderLordSquadCount = 0
            };

            // Build player army preset + ratios + origin bonuses
            LordState resolvedPlayer = playerIsAttacker ? (attacker ?? playerLord) : (defender ?? playerLord);
            BuildPresetFromLord(
                state,
                resolvedPlayer,
                "Player Warhost",
                out ctx.playerPreset,
                out ctx.playerSquadHpRatios,
                out ctx.playerSquadOriginBonuses,
                out ctx.playerCommanderHpRatio,
                out ctx.playerCourierSpeedBonusPct);

            // Build enemy army preset + ratios + origin bonuses according to encounter kind
            if (encounter.kind == EncounterKind.SiegeAssault)
            {
                int defKingdomId = fiefState != null
                    ? fiefState.EffectiveControllerKingdomId
                    : (defender != null ? defender.kingdomId : 0);
                KingdomState defKingdom = state != null ? state.GetKingdom(defKingdomId) : null;

                if (playerIsAttacker)
                {
                    ctx.enemyGarrisonStrength = fiefState != null ? Math.Max(0, fiefState.garrisonStrength) : 120;
                    ArmyPreset garrisonPreset = GenerateGarrisonPreset(world, fiefState, defKingdom);
                    float garrisonHpRatio = ComputeGarrisonStartingHpRatio(fiefState);

                    if (defender != null && defender.army != null && defender.army.GetActiveSquadCount() > 0)
                    {
                        BuildPresetFromLord(
                            state,
                            defender,
                            $"{defender.houseName} Garrison Force",
                            out ArmyPreset defPreset,
                            out List<float> defRatios,
                            out List<SquadOriginBonuses> defOrigins,
                            out float defCmdHp,
                            out float defCourierBonus);

                        ctx.enemyDefenderLordSquadCount = defPreset.squads.Count;
                        ctx.enemyCommanderHpRatio = defCmdHp;
                        ctx.enemyCourierSpeedBonusPct = defCourierBonus;

                        // Append garrison squads into remaining slots up to MaxCombatSquads (10)
                        int room = Math.Max(0, EquipmentDatabase.MaxCombatSquads - defPreset.squads.Count);
                        int addCount = Math.Min(room, garrisonPreset.squads.Count);
                        for (int i = 0; i < addCount; i++)
                        {
                            defPreset.squads.Add(garrisonPreset.squads[i].Clone());
                            defRatios.Add(garrisonHpRatio);
                            defOrigins.Add(default);
                        }

                        ctx.enemyPreset = defPreset;
                        ctx.enemySquadHpRatios = defRatios;
                        ctx.enemySquadOriginBonuses = defOrigins;
                    }
                    else
                    {
                        ctx.defenderLordId = -1;
                        ctx.enemyDefenderLordSquadCount = 0;
                        ctx.enemyPreset = garrisonPreset;
                        ctx.enemySquadHpRatios = new List<float>(garrisonPreset.squads.Count);
                        ctx.enemySquadOriginBonuses = new List<SquadOriginBonuses>(garrisonPreset.squads.Count);
                        for (int i = 0; i < garrisonPreset.squads.Count; i++)
                        {
                            ctx.enemySquadHpRatios.Add(garrisonHpRatio);
                            ctx.enemySquadOriginBonuses.Add(default);
                        }
                        ctx.enemyCommanderHpRatio = Math.Max(0.50f, garrisonHpRatio);
                        ctx.enemyCourierSpeedBonusPct = fiefState != null
                            ? BuildingDatabase.ComputeFiefBuildingBonuses(fiefState).courierSpeedBonusPct
                            : 0f;
                    }
                }
                else
                {
                    // Player is defending their fief against besieging enemy lord
                    LordState enemyAttacker = attacker;
                    BuildPresetFromLord(
                        state,
                        enemyAttacker,
                        enemyAttacker != null ? $"{enemyAttacker.houseName} Besiegers" : "Besieging Host",
                        out ctx.enemyPreset,
                        out ctx.enemySquadHpRatios,
                        out ctx.enemySquadOriginBonuses,
                        out ctx.enemyCommanderHpRatio,
                        out ctx.enemyCourierSpeedBonusPct);
                    ctx.enemyDefenderLordSquadCount = ctx.enemyPreset.squads.Count;
                    ctx.enemyGarrisonStrength = 0;
                }
            }
            else
            {
                // FieldBattle or ClanDuel
                LordState enemyLord = playerIsAttacker ? defender : attacker;
                if (enemyLord != null)
                {
                    BuildPresetFromLord(
                        state,
                        enemyLord,
                        $"{enemyLord.houseName} Warhost",
                        out ctx.enemyPreset,
                        out ctx.enemySquadHpRatios,
                        out ctx.enemySquadOriginBonuses,
                        out ctx.enemyCommanderHpRatio,
                        out ctx.enemyCourierSpeedBonusPct);
                    ctx.enemyDefenderLordSquadCount = ctx.enemyPreset.squads.Count;
                }
                else
                {
                    KingdomState fallbackKingdom = (state != null && fiefState != null)
                        ? state.GetKingdom(fiefState.EffectiveControllerKingdomId)
                        : null;
                    ArmyPreset fallback = GenerateGarrisonPreset(world, fiefState, fallbackKingdom);
                    ctx.enemyPreset = fallback;
                    ctx.enemySquadHpRatios = new List<float>(fallback.squads.Count);
                    ctx.enemySquadOriginBonuses = new List<SquadOriginBonuses>(fallback.squads.Count);
                    for (int i = 0; i < fallback.squads.Count; i++)
                    {
                        ctx.enemySquadHpRatios.Add(0.85f);
                        ctx.enemySquadOriginBonuses.Add(default);
                    }
                    ctx.enemyCommanderHpRatio = 1f;
                }
            }

            return ctx;
        }

        /// <summary>
        /// Deterministic, transparent tactical auto-resolve using EquipmentDatabase.ComputeStats
        /// combat power, terrain factors, defenderFortificationBonus, and SkillTree bonuses.
        /// Pure and side-effect-free (does not mutate CampaignState or SkillTreeStore).
        /// </summary>
        public static CampaignBattleResult AutoResolve(
            CampaignBattleContext ctx,
            SkillTreeStore skills,
            Random rng)
        {
            if (ctx == null)
                throw new ArgumentNullException(nameof(ctx));

            if (rng == null)
                rng = new Random(ctx.mapSeed != 0 ? ctx.mapSeed : 1337);

            float playerRawPower = ComputePresetCombatPower(
                ctx.playerPreset, ctx.playerSquadHpRatios, ctx.playerSquadOriginBonuses, ctx.playerCommanderHpRatio, ctx.terrainConfig);
            float enemyRawPower = ComputePresetCombatPower(
                ctx.enemyPreset, ctx.enemySquadHpRatios, ctx.enemySquadOriginBonuses, ctx.enemyCommanderHpRatio, ctx.terrainConfig);

            float skillBonusPct = ComputeSkillPowerBonusPct(skills);
            float fortBonus = Clamp(ctx.defenderFortificationBonus, 0f, MaxFortificationBonus);

            float playerEffPower = playerRawPower * (1f + skillBonusPct);
            float enemyEffPower = enemyRawPower;

            if (ctx.playerIsAttacker)
                enemyEffPower *= (1f + fortBonus);
            else
                playerEffPower *= (1f + fortBonus);

            // Deterministic tactical variance (+/- 10%)
            float tacticalRoll = 0.90f + (float)rng.NextDouble() * 0.20f;
            float ratio = (playerEffPower * tacticalRoll) / Math.Max(1f, enemyEffPower);
            bool playerWon = ratio >= 1.0f;
            float dominance = playerWon ? ratio : (1f / Math.Max(0.08f, ratio));

            // Winner suffers lighter losses when dominant; loser suffers heavy casualties
            float winnerLossRate = Clamp(0.50f / (float)Math.Pow(dominance, 0.85), 0.06f, 0.56f);
            float loserLossRate = Clamp(0.56f + (dominance - 1f) * 0.22f, 0.56f, 0.95f);

            float playerLossRate = playerWon ? winnerLossRate : loserLossRate;
            float enemyLossRate = playerWon ? loserLossRate : winnerLossRate;

            List<float> survivingPlayer = SimulateSquadSurvivals(
                ctx.playerPreset, ctx.playerSquadHpRatios, playerLossRate, guaranteeOneSurvivor: playerWon, rng);
            List<float> survivingEnemy = SimulateSquadSurvivals(
                ctx.enemyPreset, ctx.enemySquadHpRatios, enemyLossRate, guaranteeOneSurvivor: false, rng);

            float playerCmdSurv = Clamp(
                ctx.playerCommanderHpRatio * (1f - playerLossRate * 0.52f * (0.85f + (float)rng.NextDouble() * 0.30f)),
                playerWon ? 0.35f : 0.15f,
                1f);
            float enemyCmdSurv = Clamp(
                ctx.enemyCommanderHpRatio * (1f - enemyLossRate * 0.52f * (0.85f + (float)rng.NextDouble() * 0.30f)),
                !playerWon ? 0.35f : 0.10f,
                1f);

            int pTotal = ctx.playerPreset != null && ctx.playerPreset.squads != null ? ctx.playerPreset.squads.Count : 0;
            int eTotal = ctx.enemyPreset != null && ctx.enemyPreset.squads != null ? ctx.enemyPreset.squads.Count : 0;
            float durationSec = Clamp(85f + (pTotal + eTotal) * 15f / Math.Max(0.75f, (float)Math.Sqrt(dominance)), 55f, 420f);
            int spAwarded = playerWon ? SkillTreeStore.PointsPerVictory : SkillTreeStore.PointsPerDefeat;

            ComputeRewards(
                ctx, playerWon, retreated: false, survivingPlayer, survivingEnemy,
                out int lootGold, out float renown, out float influence, out float merit, out float warscoreDelta);

            int pSurvCount = CountSurviving(survivingPlayer);
            int eSurvCount = CountSurviving(survivingEnemy);

            var sb = new StringBuilder();
            sb.Append(playerWon ? "Victory" : "Defeat");
            sb.Append(" at ");
            sb.Append(string.IsNullOrEmpty(ctx.battleTitle) ? "the field" : ctx.battleTitle);
            sb.Append("! Power: ");
            sb.Append((int)Math.Round(playerEffPower));
            sb.Append(" vs ");
            sb.Append((int)Math.Round(enemyEffPower));
            if (fortBonus > 0.005f || skillBonusPct > 0.005f)
            {
                sb.Append(" (");
                bool anyTag = false;
                if (skillBonusPct > 0.005f)
                {
                    sb.Append($"+{(int)Math.Round(skillBonusPct * 100f)}% Skills");
                    anyTag = true;
                }
                if (fortBonus > 0.005f)
                {
                    if (anyTag) sb.Append(", ");
                    sb.Append($"+{(int)Math.Round(fortBonus * 100f)}% Fortifications");
                }
                sb.Append(")");
            }
            sb.Append($". Squads intact: {pSurvCount}/{pTotal} vs {eSurvCount}/{eTotal}.");
            if (playerWon)
            {
                sb.Append($" Spoils: +{lootGold} uncia, +{renown:0.#} Renown, +{influence:0.#} Influence.");
            }
            else
            {
                sb.Append($" Recovered +{renown:0.#} Renown from hard-fought experience.");
            }

            return new CampaignBattleResult
            {
                encounterId = ctx.encounterId,
                playerWon = playerWon,
                retreated = false,
                battleDurationSec = (float)Math.Round(durationSec, 1),
                skillPointsAwarded = spAwarded,
                survivingPlayerSquadHpRatios = survivingPlayer,
                survivingPlayerCommanderHpRatio = (float)Math.Round(playerCmdSurv, 3),
                survivingEnemySquadHpRatios = survivingEnemy,
                survivingEnemyCommanderHpRatio = (float)Math.Round(enemyCmdSurv, 3),
                lootGold = lootGold,
                renownGained = renown,
                influenceGained = influence,
                meritGained = merit,
                warscoreDelta = warscoreDelta,
                summaryText = sb.ToString()
            };
        }

        /// <summary>
        /// Helper used by BattleManager.CompleteCampaignBattleAndReturn() to package live
        /// tactical survivors with the exact same reward & summary math as AutoResolve.
        /// </summary>
        public static CampaignBattleResult BuildLiveBattleResult(
            CampaignBattleContext ctx,
            bool playerWon,
            bool retreated,
            float battleDurationSec,
            int skillPointsAwarded,
            List<float> survivingPlayerSquadHpRatios,
            float survivingPlayerCommanderHpRatio,
            List<float> survivingEnemySquadHpRatios,
            float survivingEnemyCommanderHpRatio)
        {
            if (ctx == null)
                throw new ArgumentNullException(nameof(ctx));

            List<float> pRatios = survivingPlayerSquadHpRatios ?? new List<float>();
            List<float> eRatios = survivingEnemySquadHpRatios ?? new List<float>();

            ComputeRewards(
                ctx, playerWon, retreated, pRatios, eRatios,
                out int lootGold, out float renown, out float influence, out float merit, out float warscoreDelta);

            int pSurv = CountSurviving(pRatios);
            int eSurv = CountSurviving(eRatios);
            string outcomeLabel = playerWon ? "Victory" : (retreated ? "Tactical Retreat" : "Defeat");
            string title = string.IsNullOrEmpty(ctx.battleTitle) ? "the field" : ctx.battleTitle;

            string summary = playerWon
                ? $"{outcomeLabel} at {title}! Squads intact: {pSurv}/{pRatios.Count} vs {eSurv}/{eRatios.Count}. Spoils: +{lootGold} uncia, +{renown:0.#} Renown, +{influence:0.#} Influence."
                : $"{outcomeLabel} at {title}. Squads intact: {pSurv}/{pRatios.Count} vs {eSurv}/{eRatios.Count}.";

            return new CampaignBattleResult
            {
                encounterId = ctx.encounterId,
                playerWon = playerWon,
                retreated = retreated,
                battleDurationSec = Math.Max(0f, battleDurationSec),
                skillPointsAwarded = skillPointsAwarded,
                survivingPlayerSquadHpRatios = pRatios,
                survivingPlayerCommanderHpRatio = Clamp01(survivingPlayerCommanderHpRatio),
                survivingEnemySquadHpRatios = eRatios,
                survivingEnemyCommanderHpRatio = Clamp01(survivingEnemyCommanderHpRatio),
                lootGold = lootGold,
                renownGained = renown,
                influenceGained = influence,
                meritGained = merit,
                warscoreDelta = warscoreDelta,
                summaryText = summary
            };
        }

        /// <summary>
        /// Applies a CampaignBattleResult back onto CampaignState:
        /// updates squad casualties (anti-soft-lock guaranteed), awards gold/renown/influence/merit,
        /// updates active WarState, resolves SiegeAssault occupation/breakage, retreats losers,
        /// resolves ClanDuel challenges, clears active encounter, and writes a chronicle entry.
        /// </summary>
        public static void ApplyBattleOutcome(
            CampaignState state,
            CongiaWorldBlueprint world,
            CampaignBattleContext ctx,
            CampaignBattleResult result)
        {
            if (state == null || ctx == null || result == null) return;

            LordState attacker = state.GetLord(ctx.attackerLordId);
            LordState defender = ctx.defenderLordId >= 0 ? state.GetLord(ctx.defenderLordId) : null;
            LordState playerLord = state.GetPlayerLord();
            if (playerLord == null)
                playerLord = ctx.playerIsAttacker ? attacker : defender;

            LordState enemyLord = ctx.playerIsAttacker ? defender : attacker;
            FiefState fief = state.GetFief(ctx.fiefId);
            CongiaFiefDef fiefDef = world != null ? world.GetFief(ctx.fiefId) : null;
            string fiefName = fiefDef != null ? fiefDef.DisplayName : (fief != null ? $"Fief {fief.fiefId}" : "the field");

            bool attackerWon = ctx.playerIsAttacker ? result.playerWon : !result.playerWon;
            LordState winnerLord = attackerWon ? attacker : defender;
            LordState loserLord = attackerWon ? defender : attacker;

            // 1. Apply squad HP ratios & casualties to player and enemy armies
            if (playerLord != null && playerLord.army != null)
            {
                ApplyArmyCasualties(
                    playerLord.army,
                    result.survivingPlayerSquadHpRatios,
                    result.survivingPlayerCommanderHpRatio,
                    maxMappedSquads: int.MaxValue,
                    isPlayer: true,
                    retreated: result.retreated,
                    won: result.playerWon);
            }

            if (enemyLord != null && enemyLord.army != null)
            {
                int enemyLordLimit = (ctx.kind == EncounterKind.SiegeAssault && ctx.playerIsAttacker && ctx.enemyDefenderLordSquadCount > 0)
                    ? ctx.enemyDefenderLordSquadCount
                    : int.MaxValue;

                ApplyArmyCasualties(
                    enemyLord.army,
                    result.survivingEnemySquadHpRatios,
                    result.survivingEnemyCommanderHpRatio,
                    maxMappedSquads: enemyLordLimit,
                    isPlayer: false,
                    retreated: !result.playerWon && result.retreated,
                    won: !result.playerWon);
            }

            // 2. Award gold, renown, influence, and imperial merit
            if (result.playerWon)
            {
                if (playerLord != null)
                {
                    playerLord.gold += Math.Max(0, result.lootGold);
                    playerLord.renown += Math.Max(0f, result.renownGained);
                    playerLord.influence += Math.Max(0f, result.influenceGained);
                    playerLord.imperialMerit += Math.Max(0f, result.meritGained);
                }
                if (enemyLord != null)
                {
                    enemyLord.renown += 1.5f;
                    enemyLord.influence += 0.5f;
                    enemyLord.imperialMerit += 1.0f;
                }
            }
            else
            {
                if (playerLord != null)
                {
                    playerLord.renown += Math.Max(1.0f, result.renownGained);
                    playerLord.influence += Math.Max(0.5f, result.influenceGained);
                    playerLord.imperialMerit += Math.Max(0.5f, result.meritGained);
                }
                if (enemyLord != null)
                {
                    enemyLord.gold += Math.Max(80, result.lootGold > 0 ? result.lootGold : 140);
                    enemyLord.renown += 9f;
                    enemyLord.influence += 5f;
                    enemyLord.imperialMerit += 7f;
                }
            }

            // 3. Update active WarState (battlesWon + warscore + contribution)
            int attackerKingdomId = attacker != null ? attacker.kingdomId : -1;
            int defenderKingdomId = defender != null
                ? defender.kingdomId
                : (fief != null ? fief.EffectiveControllerKingdomId : -1);

            WarState activeWar = null;
            if (ctx.kind != EncounterKind.ClanDuel && attackerKingdomId > 0 && defenderKingdomId > 0 && attackerKingdomId != defenderKingdomId)
            {
                activeWar = FindActiveWar(state, attackerKingdomId, defenderKingdomId);
                if (activeWar != null)
                {
                    int winnerKingdomId = attackerWon ? attackerKingdomId : defenderKingdomId;
                    float wsMag = Math.Abs(result.warscoreDelta);
                    if (wsMag < 0.5f) wsMag = ctx.kind == EncounterKind.SiegeAssault ? 9f : 6f;

                    if (activeWar.IsAttacker(winnerKingdomId))
                    {
                        activeWar.attackerBattlesWon++;
                        activeWar.warscore = Clamp(activeWar.warscore + wsMag, -100f, 100f);
                    }
                    else if (activeWar.IsDefender(winnerKingdomId))
                    {
                        activeWar.defenderBattlesWon++;
                        activeWar.warscore = Clamp(activeWar.warscore - wsMag, -100f, 100f);
                    }

                    if (winnerLord != null)
                    {
                        activeWar.AddContribution(winnerLord.id, ctx.kind == EncounterKind.SiegeAssault ? 35f : 20f);
                    }
                }
            }

            // 4. Post-battle winner disengage grace & encounter-kind specific resolution
            float refBattleX = ctx.hasBattleWorldPos
                ? ctx.battleWorldX
                : (winnerLord != null && winnerLord.army != null && (Math.Abs(winnerLord.army.worldX) > 0.001f || Math.Abs(winnerLord.army.worldY) > 0.001f)
                    ? winnerLord.army.worldX
                    : (fiefDef != null ? fiefDef.worldX : 0f));
            float refBattleY = ctx.hasBattleWorldPos
                ? ctx.battleWorldY
                : (winnerLord != null && winnerLord.army != null && (Math.Abs(winnerLord.army.worldX) > 0.001f || Math.Abs(winnerLord.army.worldY) > 0.001f)
                    ? winnerLord.army.worldY
                    : (fiefDef != null ? fiefDef.worldY : 0f));

            if (winnerLord != null && winnerLord.army != null)
            {
                if (winnerLord.army.pursuitTargetLordId >= 0)
                {
                    winnerLord.army.ClearMovementOrder();
                }
                else
                {
                    winnerLord.army.pursuitTargetLordId = -1;
                }
                winnerLord.army.battleImmunityDays = Math.Max(winnerLord.army.battleImmunityDays, 3.0f);
            }

            string extraLog = string.Empty;

            if (ctx.kind == EncounterKind.SiegeAssault && fief != null)
            {
                if (attackerWon)
                {
                    ClearSiegeState(fief);
                    if (attacker != null)
                    {
                        if (attacker.army != null) attacker.army.isInSiege = false;

                        if (fief.ownerKingdomId == attacker.kingdomId)
                        {
                            // Liberated friendly fief from enemy occupation
                            fief.occupierKingdomId = -1;
                            fief.occupierLordId = -1;
                            extraLog = $"{fiefName} was liberated for the realm!";
                        }
                        else
                        {
                            fief.occupierKingdomId = attacker.kingdomId;
                            fief.occupierLordId = attacker.id;
                            extraLog = $"{fiefName} fell and is now occupied by {attacker.houseName}!";
                        }

                        fief.AddWarContribution(attacker.id, 45f);
                        activeWar?.AddContribution(attacker.id, 25f);
                    }

                    // Deplete fief garrison sharply on fall
                    fief.garrisonStrength = Math.Max(0, Math.Min(15, fief.garrisonStrength / 8));
                    fief.loyalty = Clamp(fief.loyalty - 8f, 10f, 100f);

                    if (defender != null)
                    {
                        string defNote = HandleDefeatedLordPostBattle(state, world, defender, attacker, ctx.fiefId, refBattleX, refBattleY);
                        if (!string.IsNullOrEmpty(defNote))
                            extraLog = string.IsNullOrEmpty(extraLog) ? defNote : $"{extraLog} {defNote}";
                    }
                }
                else
                {
                    // Defender held the walls — break siege and retreat/shatter attacker
                    ClearSiegeState(fief);

                    // Deplete garrison proportionally to defender losses (keeping at least 20%)
                    float survAvg = ComputeGarrisonSurvivalAverage(ctx, result);
                    int survivingGar = (int)Math.Round(fief.garrisonStrength * Clamp(survAvg, 0.20f, 1.0f));
                    fief.garrisonStrength = Math.Max(Math.Min(fief.garrisonStrength, 25), survivingGar);

                    extraLog = $"The siege of {fiefName} was broken!";
                    if (attacker != null)
                    {
                        if (attacker.army != null) attacker.army.isInSiege = false;
                        string attNote = HandleDefeatedLordPostBattle(state, world, attacker, defender, ctx.fiefId, refBattleX, refBattleY);
                        if (!string.IsNullOrEmpty(attNote))
                            extraLog = $"{extraLog} {attNote}";
                    }
                }
            }
            else if (ctx.kind == EncounterKind.FieldBattle)
            {
                if (loserLord != null)
                {
                    if (fief != null && fief.siege != null && fief.siege.active && fief.siege.besiegingArmyLordId == loserLord.id)
                    {
                        ClearSiegeState(fief);
                    }
                    extraLog = HandleDefeatedLordPostBattle(state, world, loserLord, winnerLord, ctx.fiefId, refBattleX, refBattleY);
                }
            }
            else if (ctx.kind == EncounterKind.ClanDuel)
            {
                ClanChallengeEvent challenge = FindMatchingClanChallenge(state, ctx);
                int disputedId = (challenge != null && challenge.disputedFiefId > 0) ? challenge.disputedFiefId : ctx.fiefId;
                FiefState disputedFief = state.GetFief(disputedId) ?? fief;
                CongiaFiefDef disputedDef = world != null ? world.GetFief(disputedId) : fiefDef;
                string disputedName = disputedDef != null ? disputedDef.DisplayName : fiefName;

                if (attackerWon && attacker != null)
                {
                    if (disputedFief != null)
                    {
                        disputedFief.ownerLordId = attacker.id;
                        disputedFief.ownerKingdomId = attacker.kingdomId;
                        disputedFief.occupierKingdomId = -1;
                        disputedFief.occupierLordId = -1;
                    }

                    RefreshLordRank(state, attacker);
                    if (defender != null)
                    {
                        RefreshLordRank(state, defender);
                        HandleDefeatedLordPostBattle(state, world, defender, attacker, disputedId, refBattleX, refBattleY);
                    }

                    extraLog = $"{attacker.name} claimed {disputedName} by right of Clan Duel!";
                    if (challenge != null)
                    {
                        challenge.resolved = true;
                        challenge.summary = extraLog;
                    }
                }
                else
                {
                    if (defender != null)
                    {
                        defender.renown += 12f;
                    }
                    if (attacker != null)
                    {
                        HandleDefeatedLordPostBattle(state, world, attacker, defender, disputedId, refBattleX, refBattleY);
                    }

                    string defName = defender != null ? defender.name : "The defender";
                    extraLog = $"{defName} retained {disputedName} and earned +12 Renown in the Clan Duel!";
                    if (challenge != null)
                    {
                        challenge.resolved = true;
                        challenge.summary = extraLog;
                    }
                }
            }

            // 5. Clear active encounter and record chronicle entry
            state.hasActiveEncounter = false;
            if (state.activeEncounter != null)
            {
                state.activeEncounter.resolved = true;
            }

            string battleName = string.IsNullOrEmpty(ctx.battleTitle) ? $"Battle of {fiefName}" : ctx.battleTitle;
            string pOutcome = result.playerWon ? "Victory" : (result.retreated ? "Retreat" : "Defeat");
            string spoilsNote = result.playerWon
                ? $" (+{result.lootGold} uncia, +{result.renownGained:0.#} Renown)"
                : string.Empty;
            string logText = string.IsNullOrEmpty(extraLog)
                ? $"{pOutcome} at {battleName}{spoilsNote}."
                : $"{pOutcome} at {battleName}{spoilsNote}. {extraLog}";

            state.AddLog("Battle", logText, ctx.fiefId);
        }

        // ----------------------------------------------------------------
        // Internal pure-C# helpers
        // ----------------------------------------------------------------

        private static string GetCleanBiomeName(int biomeId, string fallbackName)
        {
            switch (biomeId)
            {
                case 0: return "Marine";
                case 1: return "Hot Desert";
                case 2: return "Cold Desert";
                case 3: return "Savanna";
                case 4: return "Grassland";
                case 5: return "Tropical Seasonal Forest";
                case 6: return "Temperate Deciduous Forest";
                case 7: return "Tropical Rainforest";
                case 8: return "Temperate Rainforest";
                case 9: return "Taiga";
                case 10: return "Tundra";
                case 11: return "Glacier";
                case 12: return "Wetland";
                default: return !string.IsNullOrWhiteSpace(fallbackName) ? fallbackName.Trim() : "Grassland";
            }
        }

        private static float GetBiomePineRatio(int biomeId)
        {
            switch (biomeId)
            {
                case 9: return 0.90f;  // Taiga
                case 10: return 0.80f; // Tundra
                case 11: return 0.80f; // Glacier
                case 6: return 0.38f;  // Temperate Deciduous Forest
                case 8: return 0.38f;  // Temperate Rainforest
                case 5: return 0.05f;  // Tropical Seasonal Forest
                case 7: return 0.05f;  // Tropical Rainforest
                case 1: return 0.10f;  // Hot Desert
                case 2: return 0.10f;  // Cold Desert
                case 3: return 0.10f;  // Savanna
                case 12: return 0.25f; // Wetland
                case 4: return 0.20f;  // Grassland
                case 0: return 0.20f;  // Marine
                default: return 0.35f;
            }
        }

        private static float ComputePrincipalAxisDeg(
            int count,
            double sumX,
            double sumY,
            double sumXX,
            double sumYY,
            double sumXY,
            float defaultDeg)
        {
            if (count < 2) return defaultDeg;
            double muX = sumX / count;
            double muY = sumY / count;
            double cxx = sumXX / count - muX * muX;
            double cyy = sumYY / count - muY * muY;
            double cxy = sumXY / count - muX * muY;
            double diff = cxx - cyy;
            if (diff * diff + 4.0 * cxy * cxy < 1e-4) return defaultDeg;

            double deg = 0.5 * Math.Atan2(2.0 * cxy, diff) * (180.0 / Math.PI);
            if (deg < 0.0) deg += 180.0;
            return (float)deg;
        }

        private static float MapBiomeToForestDensity(int biomeId, string biomeName)
        {
            string b = (biomeName ?? string.Empty).Trim().ToLowerInvariant();

            if (!string.IsNullOrEmpty(b))
            {
                if (b.Contains("tropical rainforest")) return 0.60f;
                if (b.Contains("temperate rainforest")) return 0.56f;
                if (b.Contains("rainforest")) return 0.58f;
                if (b.Contains("deciduous")) return 0.48f;
                if (b.Contains("seasonal forest")) return 0.46f;
                if (b.Contains("temperate") && b.Contains("forest")) return 0.48f;
                if (b.Contains("forest")) return 0.47f;
                if (b.Contains("taiga")) return 0.38f;
                if (b.Contains("wetland") || b.Contains("marsh") || b.Contains("swamp")) return 0.25f;
                if (b.Contains("grassland") || b.Contains("steppe")) return 0.14f;
                if (b.Contains("savanna")) return 0.10f;
                if (b.Contains("tundra")) return 0.05f;
                if (b.Contains("cold desert")) return 0.04f;
                if (b.Contains("hot desert") || b.Contains("desert")) return 0.02f;
                if (b.Contains("glacier") || b.Contains("ice")) return 0.02f;
                if (b.Contains("marine")) return 0.06f;
            }

            switch (biomeId)
            {
                case 0: return 0.06f;  // Marine
                case 1: return 0.02f;  // Hot desert
                case 2: return 0.04f;  // Cold desert
                case 3: return 0.10f;  // Savanna
                case 4: return 0.14f;  // Grassland
                case 5: return 0.46f;  // Tropical seasonal forest
                case 6: return 0.48f;  // Temperate deciduous forest
                case 7: return 0.60f;  // Tropical rainforest
                case 8: return 0.56f;  // Temperate rainforest
                case 9: return 0.38f;  // Taiga
                case 10: return 0.05f; // Tundra
                case 11: return 0.02f; // Glacier
                case 12: return 0.25f; // Wetland
                default: return 0.18f;
            }
        }

        private static bool IsWetlandBiome(int biomeId, string biomeName)
        {
            if (biomeId == 12) return true;
            string b = (biomeName ?? string.Empty).ToLowerInvariant();
            return b.Contains("wetland") || b.Contains("marsh") || b.Contains("swamp");
        }

        private static float ComputeDefenderFortificationBonus(CongiaFiefDef fiefDef, FiefState fiefState)
        {
            int fortLv = fiefState.GetBuildingLevel(BuildingType.Fortifications);
            float rawBonus = 0f;

            switch (fortLv)
            {
                case 1: rawBonus = 0.12f; break;
                case 2: rawBonus = 0.22f; break;
                case 3: rawBonus = 0.32f; break;
                default: rawBonus = 0f; break;
            }

            if (fiefDef != null)
            {
                if (fiefDef.hasWalls && fortLv == 0) rawBonus += 0.06f;
                if (fiefDef.hasCitadel) rawBonus += 0.05f;
            }

            if (rawBonus <= 0f && (fiefState.tier == FiefTier.City || fiefState.tier == FiefTier.Capital))
            {
                rawBonus = 0.05f;
            }

            float wallIntegrity = (fiefState.siege != null && fiefState.siege.active)
                ? Clamp(fiefState.siege.wallIntegrity, 0f, 100f)
                : 100f;
            float wallFactor = 0.25f + 0.75f * (wallIntegrity / 100f);

            return Clamp((float)Math.Round(rawBonus * wallFactor, 3), 0f, MaxFortificationBonus);
        }

        private static float ComputeGarrisonStartingHpRatio(FiefState fiefState)
        {
            if (fiefState == null) return 0.85f;
            int maxGar = fiefState.maxGarrison > 0
                ? fiefState.maxGarrison
                : BuildingDatabase.ComputeFiefMaxGarrison(fiefState);
            if (maxGar <= 0) return 0.85f;
            float fill = (float)fiefState.garrisonStrength / maxGar;
            return Clamp(0.35f + fill * 0.65f, 0.35f, 1.0f);
        }

        private static void BuildPresetFromLord(
            CampaignState state,
            LordState lord,
            string fallbackName,
            out ArmyPreset preset,
            out List<float> hpRatios,
            out List<SquadOriginBonuses> originBonuses,
            out float commanderHpRatio,
            out float courierSpeedBonusPct)
        {
            hpRatios = new List<float>();
            originBonuses = new List<SquadOriginBonuses>();
            courierSpeedBonusPct = 0f;

            if (lord == null || lord.army == null)
            {
                preset = new ArmyPreset
                {
                    id = "fallback_warhost",
                    presetName = fallbackName,
                    isBuiltIn = false,
                    commander = EquipmentDatabase.CreateDefaultLoadout(UnitType.Commander, "Warband Captain"),
                    squads = new List<SquadLoadout>
                    {
                        EquipmentDatabase.CreateDefaultLoadout(UnitType.Infantry, "Levy Footmen"),
                        EquipmentDatabase.CreateDefaultLoadout(UnitType.Archers, "Levy Bowmen")
                    }
                };
                hpRatios.Add(0.85f);
                hpRatios.Add(0.85f);
                originBonuses.Add(default);
                originBonuses.Add(default);
                commanderHpRatio = 1f;
                return;
            }

            // Courier speed bonus: best of lord's owned unoccupied fief Stables and recruited cavalry origin bonuses
            if (state != null && state.fiefs != null)
            {
                for (int i = 0; i < state.fiefs.Count; i++)
                {
                    FiefState f = state.fiefs[i];
                    if (f == null || f.ownerLordId != lord.id || f.IsOccupied) continue;
                    float fBonus = BuildingDatabase.ComputeFiefBuildingBonuses(f).courierSpeedBonusPct;
                    if (fBonus > courierSpeedBonusPct)
                        courierSpeedBonusPct = fBonus;
                }
            }

            CampaignArmyState army = lord.army;
            string hostName = !string.IsNullOrEmpty(lord.houseName) ? $"{lord.houseName} Warhost" : fallbackName;

            preset = new ArmyPreset
            {
                id = $"lord_{lord.id}",
                presetName = hostName,
                isBuiltIn = false,
                commander = army.commander != null
                    ? army.commander.Clone()
                    : EquipmentDatabase.CreateDefaultLoadout(UnitType.Commander, $"{lord.name}'s Guard"),
                squads = new List<SquadLoadout>()
            };
            EquipmentDatabase.SanitizeLoadout(preset.commander);
            commanderHpRatio = Clamp(army.commanderHpRatio > 0.01f ? army.commanderHpRatio : 0.25f, 0.15f, 1f);

            if (army.squads != null)
            {
                for (int i = 0; i < army.squads.Count && preset.squads.Count < EquipmentDatabase.MaxCombatSquads; i++)
                {
                    CampaignSquadEntry entry = army.squads[i];
                    if (entry == null || entry.loadout == null || entry.hpRatio <= 0.01f) continue;

                    SquadLoadout clone = entry.loadout.Clone();
                    EquipmentDatabase.SanitizeLoadout(clone);
                    preset.squads.Add(clone);
                    hpRatios.Add(Clamp(entry.hpRatio, 0.05f, 1f));
                    originBonuses.Add(new SquadOriginBonuses
                    {
                        weaponDamageBonusPct = entry.weaponDamageBonusPct,
                        armorBonusPct = entry.armorBonusPct,
                        rangedDamageBonusPct = entry.rangedDamageBonusPct,
                        rangedRangeBonusPct = entry.rangedRangeBonusPct,
                        cavalrySpeedBonusPct = entry.cavalrySpeedBonusPct,
                        courierSpeedBonusPct = entry.courierSpeedBonusPct
                    });
                    if (entry.courierSpeedBonusPct > courierSpeedBonusPct)
                        courierSpeedBonusPct = entry.courierSpeedBonusPct;
                }
            }

            // Guarantee at least 1 combat squad so live tactical battles never auto-terminate on frame 0
            if (preset.squads.Count == 0)
            {
                SquadLoadout levy = MakeLoadout("Battered Retinue", UnitType.Infantry, WeaponType.ArmingSword, ArmorType.Light, SecondaryType.HeaterShield);
                preset.squads.Add(levy);
                hpRatios.Add(0.35f);
                originBonuses.Add(default);
            }
        }

        private static float ComputePresetCombatPower(
            ArmyPreset preset,
            List<float> hpRatios,
            List<SquadOriginBonuses> originBonuses,
            float commanderHpRatio,
            MapGenerationConfig terrain)
        {
            if (preset == null) return 50f;

            float total = 0f;
            float forestDensity = terrain != null ? terrain.forestDensity : 0.20f;
            float hillIntensity = terrain != null ? terrain.hillIntensity : 0.30f;

            if (preset.commander != null)
            {
                ComputedSquadStats cs = EquipmentDatabase.ComputeStats(preset.commander);
                float cmdScore = 70f + cs.maxHP * 0.45f + cs.baseStrength * 2.8f + cs.armor * 0.65f + cs.goldCost * 0.35f;
                total += cmdScore * Clamp(commanderHpRatio, 0.10f, 1f);
            }

            if (preset.squads != null)
            {
                for (int i = 0; i < preset.squads.Count; i++)
                {
                    SquadLoadout sl = preset.squads[i];
                    if (sl == null) continue;

                    float ratio = (hpRatios != null && i < hpRatios.Count) ? Clamp(hpRatios[i], 0f, 1f) : 1f;
                    if (ratio <= 0.01f) continue;

                    ComputedSquadStats st = EquipmentDatabase.ComputeStats(sl);
                    if (originBonuses != null && i < originBonuses.Count)
                    {
                        SquadOriginBonuses ob = originBonuses[i];
                        if (ob.weaponDamageBonusPct > 0f) st.meleeStrength *= 1f + ob.weaponDamageBonusPct;
                        if (ob.armorBonusPct > 0f) st.armor *= 1f + ob.armorBonusPct;
                        if (ob.rangedDamageBonusPct > 0f && st.attackRange > 0.1f) st.baseStrength *= 1f + ob.rangedDamageBonusPct;
                        if (ob.rangedRangeBonusPct > 0f && st.attackRange > 0.1f) st.attackRange *= 1f + ob.rangedRangeBonusPct;
                        if (ob.cavalrySpeedBonusPct > 0f && st.isMounted) st.moveSpeed *= 1f + ob.cavalrySpeedBonusPct;
                    }

                    float sqScore =
                        st.maxHP * 0.55f +
                        st.baseStrength * 3.4f +
                        st.meleeStrength * 1.15f +
                        st.armor * 0.75f +
                        (st.shieldBlockMelee + st.shieldBlockRanged) * 32f +
                        st.armorPiercing * 26f +
                        st.goldCost * 0.45f;

                    // Terrain synergy modifiers matching live tactical rules
                    if (st.isMounted)
                    {
                        if (forestDensity >= 0.36f) sqScore *= 0.84f;
                        else if (forestDensity <= 0.16f && hillIntensity <= 0.35f) sqScore *= 1.14f;
                    }
                    else if (sl.unitType == UnitType.Archers && hillIntensity >= 0.48f)
                    {
                        sqScore *= 1.12f;
                    }
                    else if (sl.unitType == UnitType.Infantry && forestDensity >= 0.36f)
                    {
                        sqScore *= 1.05f;
                    }

                    // Scale by effective HP factor (matches Squad.ComputeEffectiveStrength curve)
                    float effectiveFactor = 0.25f + 0.75f * ratio;
                    total += sqScore * effectiveFactor;
                }
            }

            return Math.Max(40f, total);
        }

        private static float ComputeSkillPowerBonusPct(SkillTreeStore skills)
        {
            if (skills == null) return 0f;

            float auraBonus = (skills.GetAuraStrengthMultiplier() - 1f) * 0.65f;
            float disciplineBonus = (1f - skills.GetOrgDamageMultiplier()) * 0.35f;
            float tacticBonus = (skills.HasCustomPathDrawing ? 0.03f : 0f) + skills.GetMaxSplitGeneration() * 0.03f;

            return Clamp(auraBonus + disciplineBonus + tacticBonus, 0f, 0.35f);
        }

        private static List<float> SimulateSquadSurvivals(
            ArmyPreset preset,
            List<float> inputRatios,
            float baseLossRate,
            bool guaranteeOneSurvivor,
            Random rng)
        {
            int count = preset != null && preset.squads != null
                ? preset.squads.Count
                : (inputRatios != null ? inputRatios.Count : 0);

            var result = new List<float>(count);
            int healthiestIdx = -1;
            float bestStartHp = -1f;

            for (int i = 0; i < count; i++)
            {
                float startHp = (inputRatios != null && i < inputRatios.Count) ? Clamp01(inputRatios[i]) : 1f;
                if (startHp > bestStartHp)
                {
                    bestStartHp = startHp;
                    healthiestIdx = i;
                }

                if (startHp <= DestroyedThreshold)
                {
                    result.Add(0f);
                    continue;
                }

                float roleMult = 1.0f;
                if (preset != null && preset.squads != null && i < preset.squads.Count && preset.squads[i] != null)
                {
                    UnitType ut = preset.squads[i].unitType;
                    if (ut == UnitType.Infantry) roleMult = 1.12f;
                    else if (ut == UnitType.Archers) roleMult = 0.78f;
                    else if (ut == UnitType.Cavalry) roleMult = 1.00f;
                }

                float jitter = 0.80f + (float)rng.NextDouble() * 0.40f;
                float loss = baseLossRate * roleMult * jitter;
                float remaining = startHp * (1f - loss);
                if (remaining <= DestroyedThreshold) remaining = 0f;
                result.Add((float)Math.Round(Clamp01(remaining), 3));
            }

            if (guaranteeOneSurvivor && count > 0 && CountSurviving(result) == 0 && healthiestIdx >= 0)
            {
                result[healthiestIdx] = 0.18f;
            }

            return result;
        }

        private static void ComputeRewards(
            CampaignBattleContext ctx,
            bool playerWon,
            bool retreated,
            List<float> survivingPlayer,
            List<float> survivingEnemy,
            out int lootGold,
            out float renown,
            out float influence,
            out float merit,
            out float warscoreDelta)
        {
            int enemyCount = ctx.enemyPreset != null && ctx.enemyPreset.squads != null
                ? Math.Max(1, ctx.enemyPreset.squads.Count)
                : Math.Max(1, survivingEnemy.Count);
            int playerCount = ctx.playerPreset != null && ctx.playerPreset.squads != null
                ? Math.Max(1, ctx.playerPreset.squads.Count)
                : Math.Max(1, survivingPlayer.Count);

            int enemyDestroyed = 0;
            for (int i = 0; i < survivingEnemy.Count; i++)
            {
                if (survivingEnemy[i] <= DestroyedThreshold) enemyDestroyed++;
            }

            if (playerWon)
            {
                float siegeGoldBonus = ctx.kind == EncounterKind.SiegeAssault
                    ? (120f + ctx.enemyGarrisonStrength * 0.35f)
                    : 0f;
                lootGold = (int)Math.Round(85f + enemyCount * 32f + enemyDestroyed * 18f + siegeGoldBonus);
                renown = (float)Math.Round(Clamp(6f + enemyCount * 2.0f + (ctx.kind == EncounterKind.ClanDuel ? 8f : 0f), 6f, 30f), 1);
                influence = (float)Math.Round(Clamp(4f + enemyCount * 1.3f + (ctx.kind == EncounterKind.SiegeAssault ? 4f : 0f), 4f, 20f), 1);
                merit = (float)Math.Round(Clamp(5f + enemyCount * 1.6f + (ctx.kind == EncounterKind.SiegeAssault ? 5f : 0f), 5f, 24f), 1);
                warscoreDelta = ctx.kind == EncounterKind.ClanDuel
                    ? 0f
                    : (float)Math.Round(Clamp(4f + enemyCount * 0.9f + (ctx.kind == EncounterKind.SiegeAssault ? 4f : 0f), 4f, 14f), 1);
            }
            else
            {
                lootGold = 0;
                renown = retreated ? 1.5f : 2.5f;
                influence = 1.0f;
                merit = 1.5f;
                warscoreDelta = ctx.kind == EncounterKind.ClanDuel
                    ? 0f
                    : -(float)Math.Round(Clamp(4f + playerCount * 0.85f, 4f, 12f), 1);
            }
        }

        private static void ApplyArmyCasualties(
            CampaignArmyState army,
            List<float> survivingRatios,
            float survivingCommanderHpRatio,
            int maxMappedSquads,
            bool isPlayer,
            bool retreated,
            bool won)
        {
            if (army == null) return;
            if (army.squads == null) army.squads = new List<CampaignSquadEntry>();

            int ratioIdx = 0;
            int ratioCount = survivingRatios != null ? Math.Min(survivingRatios.Count, maxMappedSquads) : 0;

            for (int i = 0; i < army.squads.Count && ratioIdx < ratioCount; i++)
            {
                CampaignSquadEntry entry = army.squads[i];
                if (entry == null || entry.loadout == null || entry.hpRatio <= 0.01f) continue;

                entry.hpRatio = Clamp01(survivingRatios[ratioIdx++]);
            }

            // Remove destroyed squads (strict pruning for defeated AI to avoid 1-unit zombie loops)
            float pruneThreshold = (!isPlayer && !won) ? 0.05f : DestroyedThreshold;
            for (int i = army.squads.Count - 1; i >= 0; i--)
            {
                CampaignSquadEntry entry = army.squads[i];
                if (entry == null || entry.loadout == null || entry.hpRatio <= pruneThreshold)
                {
                    army.squads.RemoveAt(i);
                }
            }

            // Defeated AI shatter rule: never leave a 1-unit critically wounded zombie standing on the map
            if (!isPlayer && !won)
            {
                if (army.squads.Count == 1 && army.squads[0].hpRatio <= 0.15f)
                {
                    army.squads.Clear();
                }
                else if (army.squads.Count <= 1)
                {
                    float remainingSquadPower = ComputeSquadOnlyCombatPower(army);
                    if (army.squads.Count == 0 || remainingSquadPower < 120f)
                    {
                        army.squads.Clear();
                    }
                }
            }

            // Update commander HP (recover to >= 0.25f on retreat or commander survival guard)
            float cmdHp = Clamp01(survivingCommanderHpRatio);
            if (retreated || isPlayer || cmdHp <= DestroyedThreshold)
            {
                cmdHp = Math.Max(0.25f, cmdHp);
            }
            army.commanderHpRatio = cmdHp;

            if (army.commander == null)
            {
                army.commander = EquipmentDatabase.CreateDefaultLoadout(UnitType.Commander, "Lord's Guard");
            }

            // Anti-soft-lock guarantee: ONLY for the player so defeated AI never conjures a 1-unit zombie
            if (isPlayer && army.squads.Count == 0 && army.commanderHpRatio > DestroyedThreshold)
            {
                army.squads.Add(new CampaignSquadEntry
                {
                    loadout = MakeLoadout("Battered Levy", UnitType.Infantry, WeaponType.ArmingSword, ArmorType.Light, SecondaryType.HeaterShield),
                    hpRatio = 0.25f
                });
            }

            // Update morale
            int moraleDelta = won ? 12 : (retreated ? -10 : -18);
            army.morale = ClampInt(army.morale + moraleDelta, 25, 100);
        }

        private static float ComputeSquadOnlyCombatPower(CampaignArmyState army)
        {
            if (army == null || army.squads == null || army.squads.Count == 0) return 0f;
            float power = 0f;
            for (int i = 0; i < army.squads.Count; i++)
            {
                CampaignSquadEntry entry = army.squads[i];
                if (entry == null || entry.loadout == null || entry.hpRatio <= 0.01f) continue;
                ComputedSquadStats st = EquipmentDatabase.ComputeStats(entry.loadout);
                float sqScore = (st.goldCost * 0.85f) + (st.maxHP * 0.55f) + (st.baseStrength * 3.0f) + (st.armor * 0.6f);
                power += sqScore * Clamp(entry.hpRatio, 0.05f, 1f);
            }
            return power;
        }

        private static string HandleDefeatedLordPostBattle(
            CampaignState state,
            CongiaWorldBlueprint world,
            LordState loser,
            LordState winner,
            int battleFiefId,
            float battleX,
            float battleY)
        {
            if (state == null || loser == null || loser.army == null) return string.Empty;

            CampaignArmyState army = loser.army;
            army.ClearMovementOrder();
            army.isInSiege = false;
            army.isAtSea = false;

            float refX = battleX;
            float refY = battleY;
            if (winner != null && winner.army != null && (Math.Abs(winner.army.worldX) > 0.001f || Math.Abs(winner.army.worldY) > 0.001f))
            {
                refX = winner.army.worldX;
                refY = winner.army.worldY;
            }

            bool isShatteredAi = !loser.isPlayer && army.GetActiveSquadCount() <= 0;
            if (isShatteredAi)
            {
                int destId = RelocateShatteredLordToHomeFief(state, world, loser, battleFiefId, refX, refY, minSafeDist: 12.0f);
                army.battleImmunityDays = Math.Max(army.battleImmunityDays, 12.0f);
                army.rebuildDaysRemaining = Math.Max(army.rebuildDaysRemaining, 14.0f);
                army.ClearMovementOrder();

                CongiaFiefDef destDef = (world != null && destId > 0) ? world.GetFief(destId) : null;
                string destName = destDef != null ? destDef.DisplayName : "their seat";
                return $"{loser.name}'s warhost was shattered and fell back to {destName} to reform!";
            }

            RetreatArmyToNearestFriendlyFief(state, world, loser, battleFiefId, refX, refY, minSeparationDist: 8.0f, fallbackPushDist: 6.0f);
            army.battleImmunityDays = Math.Max(army.battleImmunityDays, 5.0f);
            army.ClearMovementOrder();
            return $"{loser.name} retreated from the field.";
        }

        private static int RelocateShatteredLordToHomeFief(
            CampaignState state,
            CongiaWorldBlueprint world,
            LordState lord,
            int excludeFiefId,
            float dangerX,
            float dangerY,
            float minSafeDist)
        {
            CampaignArmyState army = lord.army;
            int bestFiefId = -1;
            float bestScore = float.MinValue;
            KingdomState ks = state.GetKingdom(lord.kingdomId);
            int capitalId = ks != null ? ks.capitalFiefId : -1;

            // Pass 1: Look for safest home/capital/friendly fief strictly >= minSafeDist (12u) away
            if (state.fiefs != null)
            {
                for (int i = 0; i < state.fiefs.Count; i++)
                {
                    FiefState cand = state.fiefs[i];
                    if (cand == null || cand.fiefId == excludeFiefId) continue;
                    if (cand.EffectiveControllerKingdomId != lord.kingdomId) continue;
                    if (cand.siege != null && cand.siege.active) continue;

                    CongiaFiefDef def = world != null ? world.GetFief(cand.fiefId) : null;
                    float dist = ComputeDist(def, dangerX, dangerY, 50f);
                    if (dist < minSafeDist) continue;

                    float score = 0f;
                    if (cand.ownerLordId == lord.id) score += 200f;
                    if (cand.fiefId == capitalId) score += 160f;
                    score += (int)cand.tier * 25f;
                    score += Math.Min(60f, dist);

                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestFiefId = cand.fiefId;
                    }
                }
            }

            // Pass 2: If no friendly fief is >= 12u away, pick the farthest friendly fief from danger
            if (bestFiefId < 0 && state.fiefs != null)
            {
                float farthest = -1f;
                for (int i = 0; i < state.fiefs.Count; i++)
                {
                    FiefState cand = state.fiefs[i];
                    if (cand == null || cand.EffectiveControllerKingdomId != lord.kingdomId) continue;
                    CongiaFiefDef def = world != null ? world.GetFief(cand.fiefId) : null;
                    float dist = ComputeDist(def, dangerX, dangerY, 0f);
                    if (dist > farthest)
                    {
                        farthest = dist;
                        bestFiefId = cand.fiefId;
                    }
                }
            }

            if (bestFiefId < 0 && capitalId > 0) bestFiefId = capitalId;

            if (bestFiefId > 0)
            {
                army.currentFiefId = bestFiefId;
                CongiaFiefDef destDef = world != null ? world.GetFief(bestFiefId) : null;
                if (destDef != null)
                {
                    army.worldX = destDef.worldX;
                    army.worldY = destDef.worldY;
                }
            }

            EnsureMinimumSeparationFromDanger(world, army, dangerX, dangerY, minSafeDist);
            return bestFiefId;
        }

        private static float ComputeGarrisonSurvivalAverage(CampaignBattleContext ctx, CampaignBattleResult result)
        {
            List<float> defRatios = ctx.playerIsAttacker
                ? result.survivingEnemySquadHpRatios
                : result.survivingPlayerSquadHpRatios;

            if (defRatios == null || defRatios.Count == 0) return 0.50f;

            int startIdx = (ctx.playerIsAttacker && ctx.enemyDefenderLordSquadCount > 0 && ctx.enemyDefenderLordSquadCount < defRatios.Count)
                ? ctx.enemyDefenderLordSquadCount
                : 0;

            float sum = 0f;
            int n = 0;
            for (int i = startIdx; i < defRatios.Count; i++)
            {
                sum += Clamp01(defRatios[i]);
                n++;
            }
            return n > 0 ? sum / n : 0.50f;
        }

        private static void ClearSiegeState(FiefState fief)
        {
            if (fief == null || fief.siege == null) return;
            fief.siege.active = false;
            fief.siege.besiegingArmyLordId = -1;
            fief.siege.besiegingKingdomId = -1;
            fief.siege.daysBesieged = 0;
            fief.siege.siegeProgress = 0f;
        }

        private static WarState FindActiveWar(CampaignState state, int kingdomA, int kingdomB)
        {
            if (state == null || state.wars == null) return null;
            for (int i = 0; i < state.wars.Count; i++)
            {
                WarState w = state.wars[i];
                if (w != null && w.isActive && w.AreOpponents(kingdomA, kingdomB))
                    return w;
            }
            return null;
        }

        private static ClanChallengeEvent FindMatchingClanChallenge(CampaignState state, CampaignBattleContext ctx)
        {
            if (state == null || state.clanChallenges == null) return null;

            // Prefer exact match on challenger + target + fief
            for (int i = 0; i < state.clanChallenges.Count; i++)
            {
                ClanChallengeEvent ch = state.clanChallenges[i];
                if (ch == null || ch.resolved) continue;
                if (ch.disputedFiefId == ctx.fiefId &&
                    ch.challengerLordId == ctx.attackerLordId &&
                    ch.targetLordId == ctx.defenderLordId)
                {
                    return ch;
                }
            }

            // Fallback: any unresolved challenge on this fief or involving both lords
            for (int i = 0; i < state.clanChallenges.Count; i++)
            {
                ClanChallengeEvent ch = state.clanChallenges[i];
                if (ch == null || ch.resolved) continue;
                if (ch.disputedFiefId == ctx.fiefId ||
                    (ch.challengerLordId == ctx.attackerLordId && ch.targetLordId == ctx.defenderLordId))
                {
                    return ch;
                }
            }

            return null;
        }

        private static void RetreatArmyToNearestFriendlyFief(
            CampaignState state,
            CongiaWorldBlueprint world,
            LordState lord,
            int excludeFiefId,
            float dangerX,
            float dangerY,
            float minSeparationDist = 8.0f,
            float fallbackPushDist = 6.0f)
        {
            if (state == null || lord == null || lord.army == null) return;

            CampaignArmyState army = lord.army;
            army.ClearMovementOrder();
            army.isInSiege = false;
            army.isAtSea = false;

            float originX = Math.Abs(dangerX) > 0.001f || Math.Abs(dangerY) > 0.001f ? dangerX : army.worldX;
            float originY = Math.Abs(dangerX) > 0.001f || Math.Abs(dangerY) > 0.001f ? dangerY : army.worldY;
            if (world != null && excludeFiefId > 0 && Math.Abs(originX) < 0.001f && Math.Abs(originY) < 0.001f)
            {
                CongiaFiefDef ex = world.GetFief(excludeFiefId);
                if (ex != null)
                {
                    originX = ex.worldX;
                    originY = ex.worldY;
                }
            }

            // Pass 1: Nearest friendly unbesieged fief strictly >= minSeparationDist (8u) away from danger
            int bestFiefId = -1;
            float bestScore = float.MaxValue;

            if (state.fiefs != null)
            {
                for (int i = 0; i < state.fiefs.Count; i++)
                {
                    FiefState cand = state.fiefs[i];
                    if (cand == null || cand.fiefId == excludeFiefId) continue;
                    if (cand.EffectiveControllerKingdomId != lord.kingdomId) continue;
                    if (cand.siege != null && cand.siege.active) continue;

                    CongiaFiefDef def = world != null ? world.GetFief(cand.fiefId) : null;
                    float dist = ComputeDist(def, originX, originY, 50f);
                    if (dist < minSeparationDist) continue;

                    // Slight preference for own demesne fiefs
                    float score = cand.ownerLordId == lord.id ? dist * 0.85f : dist;
                    if (score < bestScore)
                    {
                        bestScore = score;
                        bestFiefId = cand.fiefId;
                    }
                }
            }

            // Pass 2: If no friendly fief exists >= minSeparationDist away, pick the farthest friendly fief
            if (bestFiefId < 0 && state.fiefs != null)
            {
                float farthest = -1f;
                for (int i = 0; i < state.fiefs.Count; i++)
                {
                    FiefState cand = state.fiefs[i];
                    if (cand == null || cand.fiefId == excludeFiefId) continue;
                    if (cand.EffectiveControllerKingdomId != lord.kingdomId) continue;

                    CongiaFiefDef def = world != null ? world.GetFief(cand.fiefId) : null;
                    float dist = ComputeDist(def, originX, originY, 0f);
                    if (dist > farthest)
                    {
                        farthest = dist;
                        bestFiefId = cand.fiefId;
                    }
                }
            }

            // Fallback: kingdom capital even if under siege or excluded
            if (bestFiefId < 0)
            {
                KingdomState ks = state.GetKingdom(lord.kingdomId);
                if (ks != null && ks.capitalFiefId > 0 && ks.capitalFiefId != excludeFiefId)
                    bestFiefId = ks.capitalFiefId;
            }

            // Final fallback: any fief owned by this lord
            if (bestFiefId < 0)
            {
                List<FiefState> owned = state.GetFiefsOwnedByLord(lord.id);
                for (int i = 0; i < owned.Count; i++)
                {
                    if (owned[i].fiefId != excludeFiefId)
                    {
                        bestFiefId = owned[i].fiefId;
                        break;
                    }
                }
                if (bestFiefId < 0 && owned.Count > 0)
                    bestFiefId = owned[0].fiefId;
            }

            if (bestFiefId > 0)
            {
                army.currentFiefId = bestFiefId;
                CongiaFiefDef destDef = world != null ? world.GetFief(bestFiefId) : null;
                if (destDef != null)
                {
                    army.worldX = destDef.worldX;
                    army.worldY = destDef.worldY;
                }
            }

            EnsureMinimumSeparationFromDanger(world, army, originX, originY, fallbackPushDist);
        }

        private static float ComputeDist(CongiaFiefDef def, float x, float y, float fallback)
        {
            if (def == null) return fallback;
            float dx = def.worldX - x;
            float dy = def.worldY - y;
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }

        private static void EnsureMinimumSeparationFromDanger(
            CongiaWorldBlueprint world,
            CampaignArmyState army,
            float dangerX,
            float dangerY,
            float minDist)
        {
            if (army == null || minDist <= 0f) return;
            if (Math.Abs(dangerX) < 0.001f && Math.Abs(dangerY) < 0.001f) return;

            float dx = army.worldX - dangerX;
            float dy = army.worldY - dangerY;
            float dist = (float)Math.Sqrt(dx * dx + dy * dy);
            if (dist >= minDist) return;

            float dirX, dirY;
            if (dist > 0.01f)
            {
                dirX = dx / dist;
                dirY = dy / dist;
            }
            else
            {
                // Push toward map center so army never gets shoved off the border
                float mapCx = world != null ? world.worldWidth * 0.5f : 100f;
                float mapCy = world != null ? world.worldHeight * 0.5f : 50.4f;
                float toCx = mapCx - dangerX;
                float toCy = mapCy - dangerY;
                float cLen = (float)Math.Sqrt(toCx * toCx + toCy * toCy);
                if (cLen > 0.01f) { dirX = toCx / cLen; dirY = toCy / cLen; }
                else { dirX = 1f; dirY = 0f; }
            }

            float maxW = world != null && world.worldWidth > 10f ? world.worldWidth - 2f : 198f;
            float maxH = world != null && world.worldHeight > 10f ? world.worldHeight - 2f : 98.8f;
            army.worldX = Clamp(dangerX + dirX * minDist, 2f, maxW);
            army.worldY = Clamp(dangerY + dirY * minDist, 2f, maxH);
        }

        private static void RefreshLordRank(CampaignState state, LordState lord)
        {
            if (state == null || lord == null) return;
            int fiefCount = state.GetFiefsOwnedByLord(lord.id).Count;
            lord.rank = BuildingDatabase.GetRankForFiefCount(fiefCount, lord.isRuler);
        }

        private static int CountSurviving(List<float> ratios)
        {
            if (ratios == null) return 0;
            int count = 0;
            for (int i = 0; i < ratios.Count; i++)
            {
                if (ratios[i] > DestroyedThreshold) count++;
            }
            return count;
        }

        private static SquadLoadout MakeLoadout(string name, UnitType unitType, WeaponType weapon, ArmorType armor, SecondaryType secondary)
        {
            var loadout = new SquadLoadout
            {
                squadName = name,
                unitType = unitType,
                weapon = weapon,
                armor = armor,
                secondary = secondary
            };
            EquipmentDatabase.SanitizeLoadout(loadout);
            return loadout;
        }

        private static float Clamp(float v, float min, float max)
        {
            if (v < min) return min;
            if (v > max) return max;
            return v;
        }

        private static float Clamp01(float v) => Clamp(v, 0f, 1f);

        private static int ClampInt(int v, int min, int max)
        {
            if (v < min) return min;
            if (v > max) return max;
            return v;
        }
    }
}
