using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    /// <summary>
    /// Pure-Sim march preview calculator using only known terrain geometry and the player's own warhost.
    /// Strict Fog Guard: never reads enemy army positions, rogue hideouts, or unrevealed hazards.
    /// </summary>
    public static class MarchPreviewCalculator
    {
        private static readonly string[] MonthNames =
        {
            "Jan", "Feb", "Mar", "Apr", "May", "Jun",
            "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"
        };

        public static MarchPreviewData CalculateToFief(
            CampaignState state,
            CongiaWorldBlueprint world,
            CongiaTerrainGrid terrain,
            LordState lord,
            int targetFiefId)
        {
            var data = new MarchPreviewData { targetFiefId = targetFiefId };
            if (state == null || world == null || lord == null || lord.army == null || targetFiefId <= 0)
                return data;

            CongiaFiefDef targetDef = world.GetFief(targetFiefId);
            if (targetDef == null)
                return data;

            if (lord.army.currentFiefId == targetFiefId && !lord.army.isMoving)
                return data;

            data.targetFiefName = targetDef.DisplayName;
            float startX = lord.army.worldX;
            float startY = lord.army.worldY;
            if (Math.Abs(startX) < 0.001f && Math.Abs(startY) < 0.001f && lord.army.currentFiefId > 0)
            {
                CongiaFiefDef curDef = world.GetFief(lord.army.currentFiefId);
                if (curDef != null)
                {
                    startX = curDef.worldX;
                    startY = curDef.worldY;
                }
            }

            float totalDist = 0f;
            float totalDaysExact = 0f;
            float slowestMult = 99f;
            string slowestLabel = "Plains";
            bool usesSea = false;

            if (terrain != null)
            {
                var waypoints = new List<ArmyWaypoint>(48);
                bool found = terrain.TryFindSmoothPath(state, world, startX, startY, targetDef.worldX, targetDef.worldY, lord.kingdomId, waypoints);
                if (found && waypoints.Count > 0)
                {
                    float px = startX;
                    float py = startY;
                    for (int i = 0; i < waypoints.Count; i++)
                    {
                        ArmyWaypoint wp = waypoints[i];
                        float segDist = Dist(px, py, wp.x, wp.y);
                        if (segDist > 0.001f)
                        {
                            float midX = (px + wp.x) * 0.5f;
                            float midY = (py + wp.y) * 0.5f;
                            bool isSea = wp.isSea;
                            if (isSea) usesSea = true;

                            float dailySpeed = CampaignArmySystem.ComputeLiveTileSpeed(state, world, terrain, lord, midX, midY, isSea);
                            totalDist += segDist;
                            totalDaysExact += segDist / Math.Max(0.01f, dailySpeed);

                            EvaluateSegmentTerrain(state, terrain, midX, midY, isSea, ref slowestMult, ref slowestLabel);
                        }
                        px = wp.x;
                        py = wp.y;
                    }
                }
            }

            // Fallback to fief-graph A* if terrain grid is unavailable or returned no smooth path
            if (totalDist <= 0.001f)
            {
                int fromFiefId = lord.army.currentFiefId;
                if (fromFiefId <= 0 || fromFiefId == targetFiefId)
                    return data;

                List<int> path = CampaignArmySystem.FindPath(state, world, fromFiefId, targetFiefId, lord.kingdomId);
                if (path == null || path.Count == 0)
                    return data;

                int prevId = fromFiefId;
                for (int i = 0; i < path.Count; i++)
                {
                    int nextId = path[i];
                    CongiaFiefDef a = world.GetFief(prevId);
                    CongiaFiefDef b = world.GetFief(nextId);
                    if (a != null && b != null)
                    {
                        float segDist = Dist(a.worldX, a.worldY, b.worldX, b.worldY);
                        bool isRoad = a.IsRoadNeighbor(nextId) || b.IsRoadNeighbor(prevId);
                        bool isLand = a.IsLandNeighbor(nextId) || b.IsLandNeighbor(prevId);
                        bool isSeaOnly = !isRoad && !isLand;
                        if (isSeaOnly) usesSea = true;

                        float dailySpeed = CampaignArmySystem.ComputeDailyTravelSpeed(state, world, lord, prevId, nextId);
                        totalDist += segDist;
                        totalDaysExact += segDist / Math.Max(0.01f, dailySpeed);

                        EvaluateFiefEdgeTerrain(b, isRoad, isSeaOnly, ref slowestMult, ref slowestLabel);
                    }
                    prevId = nextId;
                }
            }

            if (totalDist <= 0.001f)
                return data;

            if (slowestMult > 10f)
            {
                slowestMult = CampaignArmySystem.TerrainRoadPlainsSpeedMult;
                slowestLabel = usesSea ? "Sea" : "Plains";
            }

            int travelDays = Math.Max(1, (int)Math.Ceiling(totalDaysExact));
            int soldiers = LogisticsSystem.GetSoldierCount(lord.army);
            float dailyBurn = soldiers * LogisticsSystem.DailySupplyPerSoldier;
            float totalBurn = dailyBurn * travelDays;
            float curSupplies = Math.Max(0f, lord.army.supplies);

            data.isValid = true;
            data.worldDistance = totalDist;
            data.travelDays = travelDays;
            data.arrivalDateString = FormatArrivalDate(state, travelDays);
            data.dailySupplyBurn = dailyBurn;
            data.totalSupplyBurn = totalBurn;
            data.currentSupplies = curSupplies;
            data.slowestTerrainLabel = slowestLabel;
            data.slowestSpeedMult = slowestMult;
            data.usesSeaLane = usesSea;

            if (dailyBurn > 0.0001f && curSupplies < totalBurn - 0.05f)
            {
                data.runsDryMidMarch = true;
                data.dryOutDay = Math.Max(0, (int)Math.Floor(curSupplies / dailyBurn));
                data.warningLine = data.dryOutDay <= 0
                    ? "OUT OF SUPPLY — Starvation starts immediately!"
                    : $"SUPPLY SHORTFALL — Runs dry on day {data.dryOutDay}/{travelDays}!";
            }

            data.summaryLine = $"{travelDays}d · {data.arrivalDateString} · -{Math.Round(totalBurn):0} Sup · {slowestLabel} {slowestMult:0.00}x";
            return data;
        }

        private static void EvaluateSegmentTerrain(
            CampaignState state,
            CongiaTerrainGrid terrain,
            float worldX,
            float worldY,
            bool isSea,
            ref float slowestMult,
            ref string slowestLabel)
        {
            if (isSea)
            {
                float seaMult = 1.0f / CampaignArmySystem.SeaCostMultiplier;
                if (seaMult < slowestMult)
                {
                    slowestMult = seaMult;
                    slowestLabel = "Sea Lane";
                }
                return;
            }

            TerrainTileSample sample = terrain.SampleAtWorldPos(worldX, worldY);
            if (!sample.isValid || !sample.isLand)
                return;

            int provId = terrain.GetProvinceIdAtWorldPos(worldX, worldY);
            FiefState fs = provId > 0 ? state.GetFief(provId) : null;
            bool paved = fs != null && fs.HasBuilding(BuildingType.PavedRoads);
            float mult = CampaignArmySystem.ComputeTerrainSpeedMultiplier(state, sample, paved);

            if (mult < slowestMult)
            {
                slowestMult = mult;
                slowestLabel = ClassifySampleLabel(state, sample);
            }
        }

        private static void EvaluateFiefEdgeTerrain(
            CongiaFiefDef destDef,
            bool isRoad,
            bool isSeaOnly,
            ref float slowestMult,
            ref string slowestLabel)
        {
            if (isSeaOnly)
            {
                float seaMult = 1.0f / CampaignArmySystem.SeaCostMultiplier;
                if (seaMult < slowestMult)
                {
                    slowestMult = seaMult;
                    slowestLabel = "Sea Lane";
                }
                return;
            }

            if (isRoad)
            {
                float roadMult = CampaignArmySystem.TerrainRoadPlainsSpeedMult;
                if (roadMult < slowestMult)
                {
                    slowestMult = roadMult;
                    slowestLabel = "Roads";
                }
                return;
            }

            float cost = CampaignArmySystem.GetBiomeMovementCost(destDef.biomeName, destDef.avgElevation);
            float mult = 1.0f / Math.Max(0.1f, cost);
            if (mult < slowestMult)
            {
                slowestMult = mult;
                slowestLabel = ClassifyBiomeLabel(destDef.biomeName, destDef.avgElevation);
            }
        }

        private static string ClassifySampleLabel(CampaignState state, TerrainTileSample sample)
        {
            if (sample.isRoad) return "Roads";

            bool isWinter = false;
            if (state != null)
            {
                Season season = (state.economy != null && state.economy.initialized)
                    ? state.economy.currentSeason
                    : EconomyEnumHelpers.GetSeasonForMonth(state.month);
                isWinter = season == Season.Winter;
            }

            if (sample.elevation >= CampaignArmySystem.MountainElevationThreshold) return "Mountains";
            if (sample.biomeId == 10 || sample.biomeId == 11) return "Snow/Tundra";
            if (isWinter) return "Winter Snow";
            if (sample.biomeId == 12) return "Marsh";
            if (sample.isRiver) return "River";
            if (sample.isForest || sample.biomeId == 6 || sample.biomeId == 7 || sample.biomeId == 8 || sample.biomeId == 9) return "Forest";
            if (sample.elevation >= CampaignArmySystem.HillElevationThreshold) return "Hills";
            if (sample.biomeId == 1 || sample.biomeId == 2) return "Desert";
            return "Plains";
        }

        private static string ClassifyBiomeLabel(string biomeName, float elevation)
        {
            if (elevation >= CampaignArmySystem.MountainElevationThreshold) return "Mountains";
            if (!string.IsNullOrEmpty(biomeName))
            {
                string lower = biomeName.ToLowerInvariant();
                if (lower.Contains("glacier") || lower.Contains("tundra")) return "Snow/Tundra";
                if (lower.Contains("wetland") || lower.Contains("marsh") || lower.Contains("swamp")) return "Marsh";
                if (lower.Contains("desert")) return "Desert";
                if (lower.Contains("rainforest") || lower.Contains("taiga") || lower.Contains("forest")) return "Forest";
            }
            if (elevation >= CampaignArmySystem.HillElevationThreshold) return "Hills";
            return "Plains";
        }

        private static string FormatArrivalDate(CampaignState state, int addDays)
        {
            int d = Math.Max(1, state.day);
            int m = Math.Max(1, Math.Min(Calendar.MonthsPerYear, state.month));
            d += Math.Max(0, addDays);
            while (d > Calendar.DaysPerMonth)
            {
                d -= Calendar.DaysPerMonth;
                m++;
                if (m > Calendar.MonthsPerYear) m = 1;
            }
            return $"{MonthNames[m - 1]} {d}";
        }

        private static float Dist(float ax, float ay, float bx, float by)
        {
            float dx = bx - ax;
            float dy = by - ay;
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }
    }
}
