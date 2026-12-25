using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    public static partial class RogueBandEngine
    {
        // =========================================================================
        // FOG OF WAR, DISCOVERY & DESERTER RECRUITMENT
        // =========================================================================

        public static bool IsBandVisibleToPlayer(
            CampaignState state,
            CongiaWorldBlueprint world,
            RogueBandState band,
            float visionRangeMult = 1.0f)
        {
            if (state == null || band == null || band.status != RogueBandStatus.Active) return false;
            float sight = BaseBandSightRadius * Math.Max(0.75f, visionRangeMult);
            float sightSq = sight * sight;

            LordState player = state.GetPlayerLord();
            if (player?.army != null)
            {
                float dx = band.worldX - player.army.worldX;
                float dy = band.worldY - player.army.worldY;
                if (dx * dx + dy * dy <= sightSq) return true;
            }

            if (player != null && world != null && state.fiefs != null)
            {
                float fSight = OwnedFiefSightRadius * Math.Max(0.75f, visionRangeMult);
                float fSightSq = fSight * fSight;
                for (int i = 0; i < state.fiefs.Count; i++)
                {
                    FiefState fs = state.fiefs[i];
                    if (fs == null || fs.ownerLordId != player.id) continue;
                    CongiaFiefDef fd = world.GetFief(fs.fiefId);
                    if (fd == null) continue;
                    float dx = band.worldX - fd.worldX;
                    float dy = band.worldY - fd.worldY;
                    if (dx * dx + dy * dy <= fSightSq) return true;
                }
            }

            return band.isSpotted;
        }

        public static int DiscoverNearbyHideouts(
            CampaignState state,
            CongiaWorldBlueprint world,
            RogueWorldState rogues,
            float visionRangeMult,
            Action<string, int> onUrgentNotification = null)
        {
            if (state == null || rogues == null || rogues.hideouts == null) return 0;
            LordState player = state.GetPlayerLord();
            if (player?.army == null) return 0;

            float radius = HideoutDiscoveryRadius * Math.Max(0.75f, visionRangeMult);
            float radiusSq = radius * radius;
            int found = 0;

            for (int i = 0; i < rogues.hideouts.Count; i++)
            {
                RogueHideoutState h = rogues.hideouts[i];
                if (h == null || h.isCleared || h.isDiscovered) continue;

                bool discovered = DistSq(player.army.worldX, player.army.worldY, h.worldX, h.worldY) <= radiusSq;
                if (!discovered && world != null && state.fiefs != null)
                {
                    float fRadiusSq = (radius * 0.85f) * (radius * 0.85f);
                    for (int f = 0; f < state.fiefs.Count; f++)
                    {
                        FiefState fs = state.fiefs[f];
                        if (fs == null || fs.ownerLordId != player.id) continue;
                        CongiaFiefDef fd = world.GetFief(fs.fiefId);
                        if (fd != null && DistSq(fd.worldX, fd.worldY, h.worldX, h.worldY) <= fRadiusSq)
                        {
                            discovered = true;
                            break;
                        }
                    }
                }

                if (discovered)
                {
                    h.isDiscovered = true;
                    h.discoveredDay = state.totalDays;
                    h.lastActivityDay = state.totalDays;
                    h.daysIdle = 0;
                    found++;
                    string msg = $"Hideout discovered: {h.name} ({h.biomeName})!";
                    state.AddLog("Bandit", msg, h.fiefId);
                    onUrgentNotification?.Invoke(msg, h.fiefId);
                }
            }

            return found;
        }

        public static bool TryHireDefeatedDeserters(CampaignState state, out string reason)
        {
            reason = null;
            if (state == null || !RogueStateRegistry.TryGet(state, out RogueWorldState rogues))
            {
                reason = "No deserter survivors available.";
                return false;
            }

            DeserterRecruitOffer offer = rogues.lastSummary?.deserterOffer;
            if (offer == null || offer.claimed || offer.offeredSquads == null || offer.offeredSquads.Count == 0)
            {
                reason = "No deserter survivors available to hire.";
                return false;
            }

            LordState player = state.GetPlayerLord();
            if (player?.army == null)
            {
                reason = "Player warhost not found.";
                return false;
            }

            if (player.gold < offer.hireCostUncia)
            {
                reason = $"Need {offer.hireCostUncia} uncia to press-gang/hire survivors.";
                return false;
            }

            if (player.army.squads == null) player.army.squads = new List<CampaignSquadEntry>();
            int room = Math.Max(0, EquipmentDatabase.MaxCombatSquads - player.army.squads.Count);
            if (room <= 0)
            {
                reason = "Your warhost is already at maximum squad capacity.";
                return false;
            }

            int added = 0;
            for (int i = 0; i < offer.offeredSquads.Count && added < room; i++)
            {
                CampaignSquadEntry sq = offer.offeredSquads[i];
                if (sq == null || sq.loadout == null) continue;
                SquadLoadout clone = sq.loadout.Clone();
                EquipmentDatabase.SanitizeLoadout(clone);
                player.army.squads.Add(new CampaignSquadEntry
                {
                    loadout = clone,
                    hpRatio = Math.Max(0.35f, Math.Min(1f, sq.hpRatio)),
                    orgBonusPct = -0.20f // Temporary max-org penalty until cohort is seasoned/cleared
                });
                added++;
            }

            if (added == 0)
            {
                reason = "No able deserter squads left to hire.";
                return false;
            }

            player.gold -= offer.hireCostUncia;
            player.army.morale = Math.Max(20, player.army.morale - offer.moralePenalty);
            player.army.maxSupplies = Math.Max(player.army.maxSupplies, LogisticsSystem.ComputeMaxSupplies(player.army));
            offer.claimed = true;

            Season curSeason = state.economy != null ? state.economy.currentSeason : Season.Spring;
            rogues.recruitedDeserters.Add(new RecruitedDeserterCohort
            {
                cohortId = rogues.nextCohortId++,
                squadCount = added,
                moralePenaltyApplied = offer.moralePenalty,
                startedDay = state.totalDays,
                startedSeason = curSeason,
                xpEarned = 0f,
                xpRequired = offer.xpToClearPenalty,
                isCleared = false
            });

            reason = $"Recruited {added} deserter squad(s) for {offer.hireCostUncia} uncia (-{offer.moralePenalty} temporary morale, -20% max org until seasoned).";
            state.AddLog("Military", reason, player.army.currentFiefId);
            return true;
        }

        public static void AwardCombatXpToDeserters(CampaignState state, float xpAmount)
        {
            if (state == null || xpAmount <= 0f || !RogueStateRegistry.TryGet(state, out RogueWorldState rogues)) return;
            LordState player = state.GetPlayerLord();
            for (int i = 0; i < rogues.recruitedDeserters.Count; i++)
            {
                RecruitedDeserterCohort c = rogues.recruitedDeserters[i];
                if (c == null || c.isCleared) continue;
                c.xpEarned += xpAmount;
                if (c.xpEarned >= c.xpRequired)
                {
                    c.isCleared = true;
                    ClearDeserterOrgPenalty(player);
                    if (player?.army != null)
                        player.army.morale = Math.Min(100, player.army.morale + Math.Max(4, c.moralePenaltyApplied / 2));
                    state.AddLog("Military", "Recruited deserters proved themselves in combat — discipline & max-org penalties cleared.");
                }
            }
        }

        private static void ClearDeserterOrgPenalty(LordState player)
        {
            if (player?.army?.squads == null) return;
            for (int i = 0; i < player.army.squads.Count; i++)
            {
                CampaignSquadEntry sq = player.army.squads[i];
                if (sq != null && sq.orgBonusPct < 0f)
                    sq.orgBonusPct = 0f;
            }
        }

        // =========================================================================
        // INTERNAL TICK HELPERS
        // =========================================================================

        private static void CheckDeserterCohortSeasonClear(CampaignState state, RogueWorldState rogues)
        {
            if (state?.economy == null || rogues.recruitedDeserters == null) return;
            Season curSeason = state.economy.currentSeason;
            LordState player = state.GetPlayerLord();
            for (int i = 0; i < rogues.recruitedDeserters.Count; i++)
            {
                RecruitedDeserterCohort c = rogues.recruitedDeserters[i];
                if (c == null || c.isCleared) continue;
                if (curSeason != c.startedSeason && state.totalDays > c.startedDay)
                {
                    c.isCleared = true;
                    ClearDeserterOrgPenalty(player);
                    if (player?.army != null)
                        player.army.morale = Math.Min(100, player.army.morale + Math.Max(4, c.moralePenaltyApplied / 2));
                    state.AddLog("Military", "Recruited deserters settled into the ranks with the new season — discipline restored.");
                }
            }
        }

        private static void TickDespawnAndCleanup(CampaignState state, RogueWorldState rogues)
        {
            for (int i = rogues.bands.Count - 1; i >= 0; i--)
            {
                RogueBandState b = rogues.bands[i];
                if (b == null || b.status == RogueBandStatus.Defeated || b.status == RogueBandStatus.Dispersed ||
                    b.status == RogueBandStatus.Arrested || b.status == RogueBandStatus.Bribed)
                {
                    rogues.bands.RemoveAt(i);
                    continue;
                }
                if (b.status == RogueBandStatus.Engaged) continue;

                b.daysIdle = Math.Max(0, state.totalDays - b.lastActivityDay);
                if (b.daysIdle >= b.despawnAfterDays)
                {
                    b.status = RogueBandStatus.Dispersed;
                    if (b.sourceHideoutId > 0)
                    {
                        RogueHideoutState h = rogues.GetHideout(b.sourceHideoutId);
                        if (h != null && h.activeBandCount > 0) h.activeBandCount--;
                    }
                    rogues.bands.RemoveAt(i);
                }
            }

            for (int i = rogues.hideouts.Count - 1; i >= 0; i--)
            {
                RogueHideoutState h = rogues.hideouts[i];
                if (h == null || h.isCleared)
                {
                    rogues.hideouts.RemoveAt(i);
                    continue;
                }
                bool isActiveEnc = rogues.activeEncounter != null && rogues.activeEncounter.isHideoutAssault &&
                                   rogues.activeEncounter.hideoutId == h.hideoutId;
                if (isActiveEnc) continue;

                h.daysIdle = Math.Max(0, state.totalDays - h.lastActivityDay);
                if (h.daysIdle >= h.despawnAfterDays)
                {
                    rogues.hideouts.RemoveAt(i);
                }
            }
        }

        private static void TickHideoutSpawning(CampaignState state, CongiaWorldBlueprint world, RogueWorldState rogues, Random rng)
        {
            for (int i = 0; i < rogues.hideouts.Count; i++)
            {
                RogueHideoutState h = rogues.hideouts[i];
                if (h == null || h.isCleared) continue;
                if (state.totalDays - h.lastSpawnDay < h.spawnCooldownDays) continue;
                if (rogues.CountActiveBands() >= MaxTotalActiveRogueBands ||
                    rogues.CountActiveBands(RogueBandKind.RoadBandits) >= MaxActiveBanditBands)
                    break;
                TrySpawnRoadBandits(state, world, rng, h.hideoutId, h.fiefId);
            }
        }

        private static void TryAmbientSpawning(
            CampaignState state,
            CongiaWorldBlueprint world,
            CongiaTerrainGrid terrain,
            RogueWorldState rogues,
            Random rng)
        {
            if (rogues.CountActiveHideouts() < MaxActiveHideouts && rng.NextDouble() < 0.25)
                TrySpawnHideout(state, world, terrain, rng);

            if (rogues.CountActiveBands(RogueBandKind.RoadBandits) < MaxActiveBanditBands && rng.NextDouble() < 0.45)
                TrySpawnRoadBandits(state, world, rng);

            if (rogues.CountActiveBands(RogueBandKind.Smugglers) < MaxActiveSmugglerBands && rng.NextDouble() < 0.50)
                TrySpawnSmugglers(state, world, rng, requireHighTariff: true);

            if (state.wars != null && rogues.CountActiveBands(RogueBandKind.WarDeserters) < MaxActiveDeserterBands)
            {
                for (int i = 0; i < state.wars.Count; i++)
                {
                    WarState w = state.wars[i];
                    if (w != null && w.isActive && rng.NextDouble() < 0.35)
                    {
                        TrySpawnWarDeserters(state, world, w, rng);
                        break;
                    }
                }
            }
        }

        private static void TrySpawnDesertersFromStarvingArmies(
            CampaignState state,
            CongiaWorldBlueprint world,
            RogueWorldState rogues,
            Random rng)
        {
            if (state.lords == null || rogues.CountActiveBands(RogueBandKind.WarDeserters) >= MaxActiveDeserterBands)
                return;

            for (int i = 0; i < state.lords.Count; i++)
            {
                LordState l = state.lords[i];
                if (l == null || l.isPlayer || l.army == null) continue;
                if (l.army.supplies <= 0.1f && l.army.GetActiveSquadCount() >= 3 && rng.NextDouble() < 0.25)
                {
                    WarState activeWar = FindAnyActiveWarForKingdom(state, l.kingdomId);
                    TrySpawnWarDeserters(state, world, activeWar, rng, l.army.currentFiefId);
                    break;
                }
            }
        }

        private static void CheckPlayerRogueInterception(
            CampaignState state,
            CongiaWorldBlueprint world,
            RogueWorldState rogues,
            Action<PendingEncounter> onEncounterTriggered)
        {
            LordState player = state.GetPlayerLord();
            if (player?.army == null || player.army.isAtSea) return;
            float rSq = RogueInterceptRadius * RogueInterceptRadius;

            for (int i = 0; i < rogues.bands.Count; i++)
            {
                RogueBandState b = rogues.bands[i];
                if (b == null || b.status != RogueBandStatus.Active || b.disengageImmunityDays > 0f) continue;
                if (DistSq(player.army.worldX, player.army.worldY, b.worldX, b.worldY) <= rSq)
                {
                    StartBandEncounter(state, world, rogues, b, onEncounterTriggered);
                    return;
                }
            }

            for (int i = 0; i < rogues.hideouts.Count; i++)
            {
                RogueHideoutState h = rogues.hideouts[i];
                if (h == null || h.isCleared || !h.isDiscovered || h.disengageImmunityDays > 0f) continue;
                if (DistSq(player.army.worldX, player.army.worldY, h.worldX, h.worldY) <= rSq)
                {
                    StartHideoutEncounter(state, world, rogues, h, onEncounterTriggered);
                    return;
                }
            }
        }

        public static void StartBandEncounter(
            CampaignState state,
            CongiaWorldBlueprint world,
            RogueWorldState rogues,
            RogueBandState band,
            Action<PendingEncounter> onEncounterTriggered)
        {
            LordState player = state.GetPlayerLord();
            if (player == null || band == null) return;

            int encId = state.AllocateId();
            band.status = RogueBandStatus.Engaged;
            band.lastActivityDay = state.totalDays;
            band.daysIdle = 0;

            float cargoVal = RogueEconomyBridge.EstimateCargoValue(band.cargo);
            var rEnc = new RoguePendingEncounter
            {
                encounterId = encId,
                bandId = band.bandId,
                hideoutId = -1,
                isHideoutAssault = false,
                kind = band.kind,
                fiefId = band.currentFiefId > 0 ? band.currentFiefId : (player.army != null ? player.army.currentFiefId : 1),
                battleWorldX = band.worldX,
                battleWorldY = band.worldY,
                awaitingSmugglerChoice = band.kind == RogueBandKind.Smugglers,
                smugglerArrestRewardUncia = (int)Math.Round(70f + cargoVal * 0.40f),
                smugglerArrestRelationGain = 12,
                smugglerArrestRenownGain = 5.5f,
                smugglerBribeUncia = (int)Math.Round(Math.Max(45f, cargoVal * 0.52f + band.unciaLoot * 0.5f)),
                smugglerBribeDiscoveryChance = ComputeBribeDiscoveryChance(state, band.currentFiefId)
            };
            rogues.activeEncounter = rEnc;

            var enc = new PendingEncounter
            {
                encounterId = encId,
                kind = EncounterKind.FieldBattle,
                fiefId = rEnc.fiefId,
                attackerLordId = player.id,
                defenderLordId = -1,
                isPlayerAttacker = true,
                resolved = false,
                battleWorldX = band.worldX,
                battleWorldY = band.worldY,
                hasBattleWorldPos = true
            };
            state.hasActiveEncounter = true;
            state.activeEncounter = enc;
            onEncounterTriggered?.Invoke(enc);
        }

        public static void StartHideoutEncounter(
            CampaignState state,
            CongiaWorldBlueprint world,
            RogueWorldState rogues,
            RogueHideoutState hideout,
            Action<PendingEncounter> onEncounterTriggered)
        {
            LordState player = state.GetPlayerLord();
            if (player == null || hideout == null) return;

            int encId = state.AllocateId();
            hideout.lastActivityDay = state.totalDays;
            hideout.daysIdle = 0;

            var rEnc = new RoguePendingEncounter
            {
                encounterId = encId,
                bandId = -1,
                hideoutId = hideout.hideoutId,
                isHideoutAssault = true,
                kind = RogueBandKind.RoadBandits,
                fiefId = hideout.fiefId > 0 ? hideout.fiefId : 1,
                battleWorldX = hideout.worldX,
                battleWorldY = hideout.worldY
            };
            rogues.activeEncounter = rEnc;

            var enc = new PendingEncounter
            {
                encounterId = encId,
                kind = EncounterKind.FieldBattle,
                fiefId = rEnc.fiefId,
                attackerLordId = player.id,
                defenderLordId = -1,
                isPlayerAttacker = true,
                resolved = false,
                battleWorldX = hideout.worldX,
                battleWorldY = hideout.worldY,
                hasBattleWorldPos = true
            };
            state.hasActiveEncounter = true;
            state.activeEncounter = enc;
            onEncounterTriggered?.Invoke(enc);
        }

        private static float ComputeBribeDiscoveryChance(CampaignState state, int fiefId)
        {
            float chance = 0.34f;
            FiefState fs = fiefId > 0 ? state.GetFief(fiefId) : null;
            if (fs != null)
            {
                if (fs.tier == FiefTier.Capital || fs.tier == FiefTier.City) chance += 0.12f;
                if (fs.loyalty < 45f) chance -= 0.10f;
                LordState lord = state.GetLord(fs.ownerLordId);
                if (lord != null && lord.personality == LordPersonality.Honorable) chance += 0.10f;
            }
            return Clamp01(Math.Max(0.12f, Math.Min(0.75f, chance)));
        }

        private static void AssignNextPatrolTarget(CongiaWorldBlueprint world, RogueBandState b, Random rng)
        {
            float tx = b.homeWorldX + ((float)rng.NextDouble() - 0.5f) * 9.0f;
            float ty = b.homeWorldY + ((float)rng.NextDouble() - 0.5f) * 9.0f;
            ClampToWorldBounds(world, ref tx, ref ty);
            b.targetWorldX = tx;
            b.targetWorldY = ty;
            b.isMoving = true;
        }

        private static CongiaFiefDef PickFrontierOrForestFief(CampaignState state, CongiaWorldBlueprint world, Random rng, int overrideFiefId)
        {
            if (overrideFiefId > 0)
            {
                CongiaFiefDef exact = world.GetFief(overrideFiefId);
                if (exact != null) return exact;
            }
            LordState player = state != null ? state.GetPlayerLord() : null;
            bool checkPlayerDist = player?.army != null;
            float px = checkPlayerDist ? player.army.worldX : 0f;
            float py = checkPlayerDist ? player.army.worldY : 0f;

            var preferred = new List<CongiaFiefDef>();
            var fallback = new List<CongiaFiefDef>();
            for (int i = 0; i < world.fiefs.Count; i++)
            {
                CongiaFiefDef f = world.fiefs[i];
                if (f == null) continue;
                bool farEnough = !checkPlayerDist || DistSq(f.worldX, f.worldY, px, py) >= 64f;
                if (farEnough) fallback.Add(f);
                string bn = (f.biomeName ?? string.Empty).ToLowerInvariant();
                if (farEnough && (bn.Contains("forest") || bn.Contains("taiga") || f.avgElevation > 40f))
                    preferred.Add(f);
            }
            List<CongiaFiefDef> src = preferred.Count > 0 ? preferred : (fallback.Count > 0 ? fallback : world.fiefs);
            return src[rng.Next(src.Count)];
        }

        private static int PickWarFrontFiefId(CampaignState state, WarState war, Random rng)
        {
            if (war != null && state.fiefs != null)
            {
                var candidates = new List<int>();
                for (int i = 0; i < state.fiefs.Count; i++)
                {
                    FiefState f = state.fiefs[i];
                    if (f == null) continue;
                    int k = f.EffectiveControllerKingdomId;
                    if (war.IsAttacker(k) || war.IsDefender(k))
                        candidates.Add(f.fiefId);
                }
                if (candidates.Count > 0)
                    return candidates[rng.Next(candidates.Count)];
            }
            return state.fiefs != null && state.fiefs.Count > 0 ? state.fiefs[rng.Next(state.fiefs.Count)].fiefId : -1;
        }

        private static WarState FindAnyActiveWarForKingdom(CampaignState state, int kingdomId)
        {
            if (state?.wars == null) return null;
            for (int i = 0; i < state.wars.Count; i++)
            {
                WarState w = state.wars[i];
                if (w != null && w.isActive && w.InvolvesKingdom(kingdomId)) return w;
            }
            return null;
        }

        private static void ClampToWorldBounds(CongiaWorldBlueprint world, ref float x, ref float y)
        {
            float maxW = world != null && world.worldWidth > 10f ? world.worldWidth - 2f : 198f;
            float maxH = world != null && world.worldHeight > 10f ? world.worldHeight - 2f : 98.8f;
            if (x < 2f) x = 2f;
            else if (x > maxW) x = maxW;
            if (y < 2f) y = 2f;
            else if (y > maxH) y = maxH;
        }

        private static float DistSq(float ax, float ay, float bx, float by)
        {
            float dx = ax - bx;
            float dy = ay - by;
            return dx * dx + dy * dy;
        }

        private static float Clamp01(float v) => v < 0f ? 0f : (v > 1f ? 1f : v);
    }
}
