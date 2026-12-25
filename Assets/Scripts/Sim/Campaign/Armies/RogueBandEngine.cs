using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    /// <summary>
    /// Pure-C# (ECall-free) simulation engine for Frontier Bandits, War Deserters, Smugglers,
    /// and hidden wilderness Hideout Camps. Enforces strict global population caps, automatic
    /// self-despawn timers, Fog-of-War visibility queries, player interception, and deserter hiring.
    /// AI warhosts intentionally ignore rogue bands.
    /// </summary>
    public static partial class RogueBandEngine
    {
        public const int MaxActiveBanditBands = 8;
        public const int MaxActiveDeserterBands = 6;
        public const int MaxActiveSmugglerBands = 5;
        public const int MaxTotalActiveRogueBands = 16;
        public const int MaxActiveHideouts = 6;

        public const int BanditDespawnDays = 125;
        public const int DeserterDespawnDays = 100;
        public const int SmugglerDespawnDays = 75;
        public const int HideoutDespawnDays = 200;

        public const float BaseBandSightRadius = 16.0f;
        public const float OwnedFiefSightRadius = 12.0f;
        public const float HideoutDiscoveryRadius = 8.5f;
        public const float RogueInterceptRadius = 2.1f;

        public static void EnsureInitialized(CampaignState state, CongiaWorldBlueprint world, Random rng = null)
        {
            if (state == null || world == null) return;
            RogueWorldState rogues = RogueStateRegistry.GetOrCreate(state);
            rogues.EnsureLists();
            if (rogues.initialized) return;

            rogues.initialized = true;
            Random useRng = rng ?? new Random(state.seed ^ 0x4B71A3);

            // Seed modest early-game frontier pressure (well beneath global caps)
            for (int i = 0; i < 2; i++)
                TrySpawnHideout(state, world, null, useRng);
            for (int i = 0; i < 3; i++)
                TrySpawnRoadBandits(state, world, useRng, -1);
            TrySpawnSmugglers(state, world, useRng, requireHighTariff: false);
        }

        public static void DailyTick(
            CampaignState state,
            CongiaWorldBlueprint world,
            CongiaTerrainGrid terrain,
            Random rng,
            Action<string, int> onUrgentNotification = null,
            Action<PendingEncounter> onEncounterTriggered = null)
        {
            if (state == null || world == null) return;
            Random useRng = rng ?? new Random(state.seed + state.totalDays * 41 + 19);
            EnsureInitialized(state, world, useRng);

            RogueWorldState rogues = RogueStateRegistry.GetOrCreate(state);
            if (rogues.lastDailyTickDay == state.totalDays) return;
            rogues.lastDailyTickDay = state.totalDays;

            // 1. Check season change to clear recruited deserter morale/discipline cohorts
            CheckDeserterCohortSeasonClear(state, rogues);

            // 2. Age idle timers, despawn stale bands/hideouts & prune cleared records
            TickDespawnAndCleanup(state, rogues);

            // 3. Discovery check for hidden wilderness hideouts
            DiscoverNearbyHideouts(state, world, rogues, 1.0f, onUrgentNotification);

            // 4. Prosperity drain near active Road Bandits & Hideouts
            RogueEconomyBridge.ApplyDailyProsperityDrain(state, world, rogues);

            // 5. Active hideouts periodically spawn Road Bandit bands (respecting global caps)
            TickHideoutSpawning(state, world, rogues, useRng);

            // 6. Ambient spawning (capped strictly by MaxTotalActiveRogueBands and per-type caps)
            if (state.totalDays % 6 == 0)
                TryAmbientSpawning(state, world, terrain, rogues, useRng);

            // 7. Starving armies can shed War Deserters
            if (state.totalDays % 5 == 0)
                TrySpawnDesertersFromStarvingArmies(state, world, rogues, useRng);

            // 8. Check direct encounter if player is standing atop an active rogue band or discovered hideout
            if (!state.hasActiveEncounter && !rogues.HasActiveRogueEncounter)
                CheckPlayerRogueInterception(state, world, rogues, onEncounterTriggered);
        }

        public static void TickContinuous(
            CampaignState state,
            CongiaWorldBlueprint world,
            float deltaDays,
            Random rng,
            float visionRangeMult = 1.0f,
            Action<string, int> onUrgentNotification = null,
            Action<PendingEncounter> onEncounterTriggered = null)
        {
            if (state == null || world == null || deltaDays <= 0f) return;
            if (!RogueStateRegistry.TryGet(state, out RogueWorldState rogues) || !rogues.initialized) return;

            Random useRng = rng ?? new Random(state.seed + state.totalDays * 13 + 5);

            // Advance roaming bands gently along local patrol segments
            for (int i = 0; i < rogues.bands.Count; i++)
            {
                RogueBandState b = rogues.bands[i];
                if (b == null || b.status != RogueBandStatus.Active) continue;
                if (b.disengageImmunityDays > 0f)
                    b.disengageImmunityDays = Math.Max(0f, b.disengageImmunityDays - deltaDays);

                if (b.isMoving)
                {
                    float dx = b.targetWorldX - b.worldX;
                    float dy = b.targetWorldY - b.worldY;
                    float dist = (float)Math.Sqrt(dx * dx + dy * dy);
                    float step = b.speedPerDay * deltaDays;
                    if (dist <= step || dist < 0.05f)
                    {
                        b.worldX = b.targetWorldX;
                        b.worldY = b.targetWorldY;
                        b.isMoving = false;
                        b.roamTimerDays = 2.0f + (float)useRng.NextDouble() * 4.0f;
                    }
                    else
                    {
                        b.worldX += (dx / dist) * step;
                        b.worldY += (dy / dist) * step;
                        b.headingDeg = (float)(Math.Atan2(dy, dx) * (180.0 / Math.PI));
                    }
                }
                else
                {
                    b.roamTimerDays -= deltaDays;
                    if (b.roamTimerDays <= 0f)
                        AssignNextPatrolTarget(world, b, useRng);
                }
            }

            for (int i = 0; i < rogues.hideouts.Count; i++)
            {
                RogueHideoutState h = rogues.hideouts[i];
                if (h != null && h.disengageImmunityDays > 0f)
                    h.disengageImmunityDays = Math.Max(0f, h.disengageImmunityDays - deltaDays);
            }

            DiscoverNearbyHideouts(state, world, rogues, visionRangeMult, onUrgentNotification);

            if (!state.hasActiveEncounter && !rogues.HasActiveRogueEncounter)
                CheckPlayerRogueInterception(state, world, rogues, onEncounterTriggered);
        }

        // =========================================================================
        // SPAWNERS (BANDITS, WAR-SCALED DESERTERS, SMUGGLERS, HIDEOUTS)
        // =========================================================================

        public static RogueBandState TrySpawnRoadBandits(
            CampaignState state,
            CongiaWorldBlueprint world,
            Random rng,
            int sourceHideoutId = -1,
            int overrideFiefId = -1)
        {
            if (state == null || world == null || world.fiefs == null || world.fiefs.Count == 0) return null;
            RogueWorldState rogues = RogueStateRegistry.GetOrCreate(state);
            if (rogues.CountActiveBands() >= MaxTotalActiveRogueBands ||
                rogues.CountActiveBands(RogueBandKind.RoadBandits) >= MaxActiveBanditBands)
                return null;

            Random useRng = rng ?? new Random(state.seed + rogues.nextBandId * 29);
            float sx, sy;
            int fiefId = overrideFiefId;

            RogueHideoutState hide = sourceHideoutId > 0 ? rogues.GetHideout(sourceHideoutId) : null;
            if (hide != null && !hide.isCleared)
            {
                sx = hide.worldX + ((float)useRng.NextDouble() - 0.5f) * 3.0f;
                sy = hide.worldY + ((float)useRng.NextDouble() - 0.5f) * 3.0f;
                fiefId = hide.fiefId;
                hide.lastSpawnDay = state.totalDays;
                hide.activeBandCount++;
            }
            else
            {
                CongiaFiefDef fd = PickFrontierOrForestFief(state, world, useRng, fiefId);
                if (fd == null) return null;
                fiefId = fd.id;
                sx = fd.worldX + ((float)useRng.NextDouble() - 0.5f) * 3.6f;
                sy = fd.worldY + ((float)useRng.NextDouble() - 0.5f) * 3.6f;
            }

            ClampToWorldBounds(world, ref sx, ref sy);
            int squadCount = 2 + useRng.Next(4); // Always 2..5 early-game cap
            int id = rogues.nextBandId++;

            var band = new RogueBandState
            {
                bandId = id,
                kind = RogueBandKind.RoadBandits,
                name = PickName(BanditNames, id),
                status = RogueBandStatus.Active,
                worldX = sx,
                worldY = sy,
                homeWorldX = sx,
                homeWorldY = sy,
                currentFiefId = fiefId,
                speedPerDay = 0.12f,
                sourceHideoutId = sourceHideoutId,
                squadCount = squadCount,
                tierLevel = squadCount >= 4 ? 1 : 0,
                commander = BuildRogueCommander(RogueBandKind.RoadBandits, 0),
                squads = BuildBanditSquads(squadCount, useRng),
                commanderHpRatio = 1f,
                xpRewardMult = 1.0f,
                unciaLoot = 35f + squadCount * 11f,
                supplyLoot = 8f + squadCount * 3f,
                spawnedDay = state.totalDays,
                lastActivityDay = state.totalDays,
                despawnAfterDays = BanditDespawnDays
            };

            AssignNextPatrolTarget(world, band, useRng);
            rogues.bands.Add(band);
            return band;
        }

        public static RogueBandState TrySpawnWarDeserters(
            CampaignState state,
            CongiaWorldBlueprint world,
            WarState war,
            Random rng,
            int overrideFiefId = -1,
            float? forceIntensity = null)
        {
            if (state == null || world == null || world.fiefs == null || world.fiefs.Count == 0) return null;
            RogueWorldState rogues = RogueStateRegistry.GetOrCreate(state);
            if (rogues.CountActiveBands() >= MaxTotalActiveRogueBands ||
                rogues.CountActiveBands(RogueBandKind.WarDeserters) >= MaxActiveDeserterBands)
                return null;

            Random useRng = rng ?? new Random(state.seed + rogues.nextBandId * 37);
            float intensity = forceIntensity.HasValue ? Clamp01(forceIntensity.Value) : ComputeWarIntensity(state, war);
            ResolveDeserterTierAndSquadCount(intensity, useRng, out int tier, out int squadCount);

            int fiefId = overrideFiefId > 0 ? overrideFiefId : PickWarFrontFiefId(state, war, useRng);
            CongiaFiefDef fd = fiefId > 0 ? world.GetFief(fiefId) : world.fiefs[useRng.Next(world.fiefs.Count)];
            if (fd == null) return null;

            float sx = fd.worldX + ((float)useRng.NextDouble() - 0.5f) * 3.0f;
            float sy = fd.worldY + ((float)useRng.NextDouble() - 0.5f) * 3.0f;
            ClampToWorldBounds(world, ref sx, ref sy);

            int id = rogues.nextBandId++;
            int srcKingdom = -1;
            if (war != null && war.attackerKingdomIds != null && war.attackerKingdomIds.Count > 0)
                srcKingdom = war.attackerKingdomIds[useRng.Next(war.attackerKingdomIds.Count)];

            var band = new RogueBandState
            {
                bandId = id,
                kind = RogueBandKind.WarDeserters,
                name = PickName(DeserterNames, id),
                status = RogueBandStatus.Active,
                worldX = sx,
                worldY = sy,
                homeWorldX = sx,
                homeWorldY = sy,
                currentFiefId = fd.id,
                speedPerDay = tier >= 2 ? 0.14f : 0.13f,
                sourceWarId = war != null ? war.warId : -1,
                sourceKingdomId = srcKingdom,
                squadCount = squadCount,
                tierLevel = tier,
                commander = BuildRogueCommander(RogueBandKind.WarDeserters, tier),
                squads = BuildDeserterSquads(squadCount, tier, useRng),
                commanderHpRatio = 1f,
                xpRewardMult = 1.35f + tier * 0.30f,
                moralePenaltyOnRecruit = 8 + tier * 3,
                unciaLoot = 55f + squadCount * (tier >= 2 ? 18f : 12f),
                supplyLoot = 16f + squadCount * (tier >= 2 ? 5f : 3.5f),
                spawnedDay = state.totalDays,
                lastActivityDay = state.totalDays,
                despawnAfterDays = DeserterDespawnDays
            };

            AssignNextPatrolTarget(world, band, useRng);
            rogues.bands.Add(band);
            return band;
        }

        public static RogueBandState TrySpawnSmugglers(
            CampaignState state,
            CongiaWorldBlueprint world,
            Random rng,
            bool requireHighTariff = true)
        {
            if (state == null || world == null) return null;
            RogueWorldState rogues = RogueStateRegistry.GetOrCreate(state);
            if (rogues.CountActiveBands() >= MaxTotalActiveRogueBands ||
                rogues.CountActiveBands(RogueBandKind.Smugglers) >= MaxActiveSmugglerBands)
                return null;

            Random useRng = rng ?? new Random(state.seed + rogues.nextBandId * 53);
            List<SmugglerBorderZone> zones = RogueEconomyBridge.FindSmugglerBorderZones(state, world, requireHighTariff);
            if (zones.Count == 0 && requireHighTariff)
                return null;
            if (zones.Count == 0)
                zones = RogueEconomyBridge.FindSmugglerBorderZones(state, world, false);
            if (zones.Count == 0) return null;

            SmugglerBorderZone zone = zones[useRng.Next(zones.Count)];
            float sx = zone.worldX + ((float)useRng.NextDouble() - 0.5f) * 2.0f;
            float sy = zone.worldY + ((float)useRng.NextDouble() - 0.5f) * 2.0f;
            ClampToWorldBounds(world, ref sx, ref sy);

            int squadCount = 2 + useRng.Next(3); // 2..4 squads
            int id = rogues.nextBandId++;
            List<RogueCargoItem> cargo = RogueEconomyBridge.GenerateSmugglerLuxuryCargo(state, world, zone.fiefId, useRng);

            var band = new RogueBandState
            {
                bandId = id,
                kind = RogueBandKind.Smugglers,
                name = PickName(SmugglerNames, id),
                status = RogueBandStatus.Active,
                worldX = sx,
                worldY = sy,
                homeWorldX = sx,
                homeWorldY = sy,
                currentFiefId = zone.fiefId,
                speedPerDay = 0.14f,
                sourceKingdomId = zone.kingdomAId,
                squadCount = squadCount,
                tierLevel = zone.isEmbargoed ? 1 : 0,
                commander = BuildRogueCommander(RogueBandKind.Smugglers, 0),
                squads = BuildSmugglerSquads(squadCount, useRng),
                commanderHpRatio = 1f,
                xpRewardMult = 1.1f,
                unciaLoot = 40f + squadCount * 14f,
                supplyLoot = 6f + squadCount * 2f,
                cargo = cargo,
                spawnedDay = state.totalDays,
                lastActivityDay = state.totalDays,
                despawnAfterDays = SmugglerDespawnDays
            };

            AssignNextPatrolTarget(world, band, useRng);
            rogues.bands.Add(band);
            return band;
        }

        public static RogueHideoutState TrySpawnHideout(
            CampaignState state,
            CongiaWorldBlueprint world,
            CongiaTerrainGrid terrain,
            Random rng,
            int overrideFiefId = -1)
        {
            if (state == null || world == null || world.fiefs == null || world.fiefs.Count == 0) return null;
            RogueWorldState rogues = RogueStateRegistry.GetOrCreate(state);
            if (rogues.CountActiveHideouts() >= MaxActiveHideouts) return null;

            Random useRng = rng ?? new Random(state.seed + rogues.nextHideoutId * 71);
            CongiaFiefDef fd = PickFrontierOrForestFief(state, world, useRng, overrideFiefId);
            if (fd == null) return null;

            float hx = fd.worldX + ((float)useRng.NextDouble() - 0.5f) * 5.0f;
            float hy = fd.worldY + ((float)useRng.NextDouble() - 0.5f) * 5.0f;
            if (terrain != null && terrain.SnapToNearestWalkableLand(hx, hy, out float landX, out float landY, 12))
            {
                hx = landX;
                hy = landY;
            }
            ClampToWorldBounds(world, ref hx, ref hy);

            FiefState fs = state.GetFief(fd.id);
            int id = rogues.nextHideoutId++;
            int tier = 1 + (useRng.NextDouble() < 0.35 ? 1 : 0);

            var hide = new RogueHideoutState
            {
                hideoutId = id,
                name = PickName(HideoutNames, id),
                worldX = hx,
                worldY = hy,
                fiefId = fd.id,
                ownerKingdomId = fs != null ? fs.EffectiveControllerKingdomId : -1,
                biomeName = fd.biomeName ?? "Wilderness",
                tier = tier,
                isDiscovered = false,
                discoveredDay = -1,
                isCleared = false,
                lastSpawnDay = state.totalDays,
                spawnCooldownDays = 22 + useRng.Next(11),
                spawnedDay = state.totalDays,
                lastActivityDay = state.totalDays,
                despawnAfterDays = HideoutDespawnDays,
                commander = BuildRogueCommander(RogueBandKind.RoadBandits, tier),
                garrisonSquads = BuildHideoutGarrisonSquads(tier, useRng),
                commanderHpRatio = 1f,
                unciaLoot = 120f + tier * 55f,
                supplyLoot = 28f + tier * 12f,
                cargo = RogueEconomyBridge.GenerateSmugglerLuxuryCargo(state, world, fd.id, useRng)
            };

            rogues.hideouts.Add(hide);
            return hide;
        }

        public static void TrySpawnPostBattleDeserters(
            CampaignState state,
            CongiaWorldBlueprint world,
            int battleFiefId,
            WarState war,
            int squadsLost,
            Random rng)
        {
            if (state == null || world == null || squadsLost < 2) return;
            Random useRng = rng ?? new Random(state.seed + state.totalDays * 17 + squadsLost);
            float chance = Math.Min(0.75f, 0.20f + squadsLost * 0.12f);
            if (useRng.NextDouble() < chance)
                TrySpawnWarDeserters(state, world, war, useRng, battleFiefId);
        }

    }
}
