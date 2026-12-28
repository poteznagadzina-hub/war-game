using System;
using UnityEngine;

namespace WarGame
{
    public enum RiverMode
    {
        Random,
        None,
        Single,
        Forked
    }

    public enum SeaMode
    {
        Random,
        None,
        Coast,
        Bay,
        GreatSea
    }

    /// <summary>
    /// Concrete local terrain snapshot sampled around an exact Congia world-map battle coordinate.
    /// When hasLocalTerrain is false (Custom Battle), BattlefieldGenerator and BattlefieldPainter
    /// keep their exact classic behavior untouched.
    /// </summary>
    [Serializable]
    public struct LocalTerrainSnapshot
    {
        public bool hasLocalTerrain;
        public int dominantBiomeId;     // -1 = default/Custom Battle; 0..12 = Azgaar Congia biome IDs
        public string biomeName;
        public float localForestDensity; // 0..0.65
        public float pineRatio;          // 0..1; 1 = all pine, 0 = all deciduous
        public float forestBiasX;        // -1..+1, where forests concentrate West..East
        public float forestBiasY;        // -1..+1, where forests concentrate South..North
        public float localHillIntensity; // 0..1
        public float slopeDirX;          // -1..+1, directional highland gradient X
        public float slopeDirY;          // -1..+1, directional highland gradient Y
        public bool hasLocalRiver;
        public bool hasRiverFork;
        public float riverAngleDeg;      // 0..180, 0=E-W, 90=N-S, 45/135=Diagonal
        public bool hasLocalSea;
        public float seaDirX;            // -1..+1, compass vector toward water
        public float seaDirY;            // -1..+1, compass vector toward water
        public float waterCoverage;      // 0..1
        public int localLakeCount;       // 0..3
        public float localRoadDensity;   // 0..1
        public float roadAngleDeg;       // 0..180
        public bool isNearSettlement;
        public bool isSiegeAssault;
        public BattleBiome Biome;

        public static LocalTerrainSnapshot CreateDefault()
        {
            return new LocalTerrainSnapshot
            {
                hasLocalTerrain = false,
                dominantBiomeId = -1,
                biomeName = null,
                pineRatio = 0.45f,
                Biome = BattleBiome.Temperate
            };
        }
    }

    /// <summary>
    /// User-configurable map generation parameters controlled via the inline sliders
    /// on the Choose Your Warhost (Preset Picker) screen.
    /// </summary>
    [Serializable]
    public class MapGenerationConfig
    {
        public bool autoRandomize = true;
        public float forestDensity = 0.22f; // 0.00 .. 0.65
        public RiverMode riverMode = RiverMode.Random;
        public SeaMode seaMode = SeaMode.Random;
        public float twistChaos = 0.78f;    // 0.00 .. 1.00
        public float hillIntensity = 0.48f; // 0.00 .. 1.00
        public int lakeSetting = -1;        // -1 = Random, else 0..3
        public float roadDensity = 0.58f;   // 0.00 .. 1.00
        public BattleBiome Biome = BattleBiome.Temperate;
        public LocalTerrainSnapshot localTerrain = LocalTerrainSnapshot.CreateDefault();

        public MapGenerationConfig Clone()
        {
            return (MapGenerationConfig)MemberwiseClone();
        }

        /// <summary>
        /// Immediately scrambles all sliders to wild concrete values and disables Auto-Randomize
        /// so the player can inspect or fine-tune the rolled settings.
        /// </summary>
        public void RandomizeValues(System.Random rng)
        {
            if (rng == null) rng = new System.Random();
            autoRandomize = false;
            localTerrain = LocalTerrainSnapshot.CreateDefault();
            forestDensity = Mathf.Round(((float)rng.NextDouble() * 0.65f) * 100f) / 100f;

            double r = rng.NextDouble();
            riverMode = r < 0.22 ? RiverMode.None : (r < 0.72 ? RiverMode.Single : RiverMode.Forked);
            double s = rng.NextDouble();
            seaMode = s < 0.40 ? SeaMode.None : (s < 0.65 ? SeaMode.Coast : (s < 0.83 ? SeaMode.Bay : SeaMode.GreatSea));
            twistChaos = Mathf.Round(Mathf.Lerp(0.25f, 1.0f, (float)rng.NextDouble()) * 100f) / 100f;
            hillIntensity = Mathf.Round((float)rng.NextDouble() * 100f) / 100f;
            lakeSetting = rng.NextDouble() < 0.35 ? 0 : rng.Next(1, 4);
            roadDensity = Mathf.Round((float)rng.NextDouble() * 100f) / 100f;
        }

        /// <summary>
        /// Resolves Auto-Randomize and Random dropdown/slider entries deterministically for a seed.
        /// </summary>
        public MapGenerationConfig ResolveForSeed(int seed)
        {
            var rng = new System.Random(unchecked(seed * 48611 + 101));
            var res = Clone();

            if (autoRandomize)
            {
                res.autoRandomize = true;
                res.forestDensity = Mathf.Clamp((float)rng.NextDouble() * 0.62f, 0f, 0.65f);

                double r = rng.NextDouble();
                res.riverMode = r < 0.25 ? RiverMode.None : (r < 0.74 ? RiverMode.Single : RiverMode.Forked);
                double s = rng.NextDouble();
                res.seaMode = s < 0.45 ? SeaMode.None : (s < 0.70 ? SeaMode.Coast : (s < 0.85 ? SeaMode.Bay : SeaMode.GreatSea));
                res.twistChaos = Mathf.Lerp(0.35f, 1.0f, (float)rng.NextDouble());
                res.hillIntensity = (float)rng.NextDouble();

                double lk = rng.NextDouble();
                res.lakeSetting = lk < 0.40 ? 0 : (lk < 0.75 ? 1 : (lk < 0.92 ? 2 : 3));
                res.roadDensity = Mathf.Lerp(0.15f, 1.0f, (float)rng.NextDouble());
                return res;
            }

            if (res.riverMode == RiverMode.Random)
            {
                double r = rng.NextDouble();
                res.riverMode = r < 0.25 ? RiverMode.None : (r < 0.74 ? RiverMode.Single : RiverMode.Forked);
            }

            if (res.seaMode == SeaMode.Random)
            {
                double s = rng.NextDouble();
                res.seaMode = s < 0.45 ? SeaMode.None : (s < 0.70 ? SeaMode.Coast : (s < 0.85 ? SeaMode.Bay : SeaMode.GreatSea));
            }

            if (res.lakeSetting < 0)
            {
                double lk = rng.NextDouble();
                res.lakeSetting = lk < 0.40 ? 0 : (lk < 0.75 ? 1 : (lk < 0.92 ? 2 : 3));
            }

            res.forestDensity = Mathf.Clamp(res.forestDensity, 0f, 0.65f);
            res.twistChaos = Mathf.Clamp01(res.twistChaos);
            res.hillIntensity = Mathf.Clamp01(res.hillIntensity);
            res.lakeSetting = Mathf.Clamp(res.lakeSetting, 0, 3);
            res.roadDensity = Mathf.Clamp01(res.roadDensity);

            if (res.localTerrain.hasLocalTerrain)
            {
                LocalTerrainSnapshot lt = res.localTerrain;
                lt.localForestDensity = Mathf.Clamp(lt.localForestDensity, 0f, 0.65f);
                lt.pineRatio = Mathf.Clamp01(lt.pineRatio);
                lt.forestBiasX = Mathf.Clamp(lt.forestBiasX, -1f, 1f);
                lt.forestBiasY = Mathf.Clamp(lt.forestBiasY, -1f, 1f);
                lt.localHillIntensity = Mathf.Clamp01(lt.localHillIntensity);
                lt.slopeDirX = Mathf.Clamp(lt.slopeDirX, -1f, 1f);
                lt.slopeDirY = Mathf.Clamp(lt.slopeDirY, -1f, 1f);
                lt.seaDirX = Mathf.Clamp(lt.seaDirX, -1f, 1f);
                lt.seaDirY = Mathf.Clamp(lt.seaDirY, -1f, 1f);
                lt.waterCoverage = Mathf.Clamp01(lt.waterCoverage);
                lt.localLakeCount = Mathf.Clamp(lt.localLakeCount, 0, 3);
                lt.localRoadDensity = Mathf.Clamp01(lt.localRoadDensity);
                res.localTerrain = lt;
            }
            return res;
        }
    }
}
