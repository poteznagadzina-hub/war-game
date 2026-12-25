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
        public int originKingdomId;
        public float weaponDamageBonusPct;
        public float armorBonusPct;
        public float rangedDamageBonusPct;
        public float rangedRangeBonusPct;
        public float cavalrySpeedBonusPct;
        public float courierSpeedBonusPct;
        public float maxHpBonusPct;
        public float orgBonusPct;
        public float chargeBonusPct;
        public float fireRateBonusPct;

        public bool HasAny =>
            weaponDamageBonusPct > 0.0001f ||
            armorBonusPct > 0.0001f ||
            rangedDamageBonusPct > 0.0001f ||
            rangedRangeBonusPct > 0.0001f ||
            cavalrySpeedBonusPct > 0.0001f ||
            courierSpeedBonusPct > 0.0001f ||
            maxHpBonusPct > 0.0001f ||
            orgBonusPct > 0.0001f ||
            chargeBonusPct > 0.0001f ||
            fireRateBonusPct > 0.0001f;
    }

    public enum BattleContextKind
    {
        FieldBattle = 0,
        SiegeAssault = 1,
        RivalDuel = 2,
        BanditSkirmish = 3,
        SmugglerIntercept = 4,
        DeserterSkirmish = 5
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
        public BattleContextKind contextKind = BattleContextKind.FieldBattle;
        public int fiefId = -1;
        public string battleTitle;
        public int attackerLordId = -1;
        public int defenderLordId = -1; // -1 if garrison only
        public bool playerIsAttacker;

        public bool IsFormalWarBattle =>
            !isNonLethalFirstBloodDuel &&
            kind != EncounterKind.ClanDuel &&
            (contextKind == BattleContextKind.FieldBattle || contextKind == BattleContextKind.SiegeAssault);
        public MapGenerationConfig terrainConfig;
        public int mapSeed;
        public float defenderFortificationBonus; // 0..0.35f from Fortifications building & wallIntegrity
        public float battleWorldX;
        public float battleWorldY;
        public bool hasBattleWorldPos;

        public ArmyPreset playerPreset;
        public List<float> playerSquadHpRatios = new List<float>();
        public List<SquadOriginBonuses> playerSquadOriginBonuses = new List<SquadOriginBonuses>();
        public List<SquadRegimentSnapshot> playerSquadRegiments = new List<SquadRegimentSnapshot>();
        public float playerCommanderHpRatio = 1f;
        public float playerCourierSpeedBonusPct;

        public ArmyPreset enemyPreset;
        public List<float> enemySquadHpRatios = new List<float>();
        public List<SquadOriginBonuses> enemySquadOriginBonuses = new List<SquadOriginBonuses>();
        public List<SquadRegimentSnapshot> enemySquadRegiments = new List<SquadRegimentSnapshot>();
        public float enemyCommanderHpRatio = 1f;
        public float enemyCourierSpeedBonusPct;
        public int enemyGarrisonStrength;

        // Tracks how many squads in enemyPreset belong to a stationed defender lord (before appended garrison squads)
        public int enemyDefenderLordSquadCount;

        // Character attribute multipliers (default 1f for legacy/neutral callers)
        public float playerMartialPowerMult = 1f;
        public float enemyMartialPowerMult = 1f;
        public float playerValorRenownMult = 1f;
        public float playerValorCommanderBonusPct;
        public float enemyValorCommanderBonusPct;

        // War-companion children brought to battle (age 14+, max 3)
        public List<CampaignCompanionUnit> playerCompanions = new List<CampaignCompanionUnit>();
        public int playerCommanderCharId = -1;
        public int enemyCommanderCharId = -1;

        // Non-lethal First-Blood Rival Suitor Duel flags (via ClanDuel bridge)
        public bool isNonLethalFirstBloodDuel;
        public int rivalCourtshipId = -1;
        public int rivalSuitorCharId = -1;
        public int rivalSuitorHouseLordId = -1;
    }

    [Serializable]
    public class CampaignCompanionUnit
    {
        public int charId = -1;
        public string name;
        public int martial = 3;
        public int valor = 3;
        public SquadLoadout loadout;
    }

    [Serializable]
    public class CampaignCompanionOutcome
    {
        public int charId = -1;
        public float survivingHpRatio = 1f;
        public bool diedInBattle;
        public bool captured;
    }

    [Serializable]
    public class TacticalNobleCaptureTelemetry
    {
        public int charId = -1;
        public bool isPlayerSide;
        public bool isCommander;
        public float hpRatio = 1f;
        public float orgRatio = 1f;
        public bool shatteredOrRouting;
        public bool escapedMapBorder;
        public float posX;
        public float posY;
        public int encircledSides;
    }

    [Serializable]
    public class CapturedNobleOutcome
    {
        public int charId = -1;
        public string name = string.Empty;
        public bool isPlayerSide;
        public int captorHouseLordId = -1;
        public string reason = string.Empty;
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
        public bool isLiveBattle;
        public float battleDurationSec;
        public int skillPointsAwarded;
        public List<float> survivingPlayerSquadHpRatios = new List<float>();
        public float survivingPlayerCommanderHpRatio;
        public List<float> survivingEnemySquadHpRatios = new List<float>();
        public float survivingEnemyCommanderHpRatio;
        public List<SquadBattlePerformance> playerSquadPerformances = new List<SquadBattlePerformance>();
        public List<SquadBattlePerformance> enemySquadPerformances = new List<SquadBattlePerformance>();
        public RegimentBattleSummary regimentSummary = new RegimentBattleSummary();
        public List<CampaignCompanionOutcome> companionOutcomes = new List<CampaignCompanionOutcome>();
        public List<TacticalNobleCaptureTelemetry> nobleTelemetry = new List<TacticalNobleCaptureTelemetry>();
        public List<CapturedNobleOutcome> capturedNobles = new List<CapturedNobleOutcome>();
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
    public static partial class CampaignBattleBridge
    {
        private const float DestroyedThreshold = RegimentEngine.CadreSurvivalThreshold;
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
    }
}
