using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    /// <summary>
    /// Generational-paced diplomacy, truce and consolidation cooldowns, anti-blob coalition
    /// detection/response, trade warfare, pragmatic peace treaties, and captive ransom logic.
    /// Coordinates directly with DiplomacyTradeSystem and CaptivitySystem.
    /// </summary>
    public static class KingdomAiDiplomacy
    {
        public const int ConsolidationCooldownMinDays = 1080; // 3 years (360d/yr)
        public const int ConsolidationCooldownMaxDays = 2160; // 6 years
        public const int MinOffensiveWarSpacingDays = 720;    // 2 years
        public const int DiplomacyActionCooldownDays = 90;
        public const float CoalitionFiefShareThreshold = 0.30f;
        public const float CoalitionRapidDeltaThreshold = 0.08f;
        public const int ThreatWindowDays = 3600; // 10 years
        public const float PragmaticPeaceExhaustion = 55f;
        public const float DecisiveWarscoreThreshold = 60f;
        public const int StalledWarYearsThreshold = 5;

        public static void RefreshThreatSnapshot(CampaignState state, KingdomAiWorldState aiState)
        {
            if (state == null || aiState == null || state.kingdoms == null || state.fiefs == null)
                return;

            aiState.EnsureLists();
            int totalFiefs = Math.Max(1, state.fiefs.Count);

            bool rollBaseline = aiState.lastBaselineRollDay < 0 ||
                                (state.totalDays - aiState.lastBaselineRollDay) >= ThreatWindowDays;

            var counts = new Dictionary<int, int>();
            for (int i = 0; i < state.fiefs.Count; i++)
            {
                FiefState fs = state.fiefs[i];
                if (fs == null || fs.ownerKingdomId <= 0) continue;
                counts.TryGetValue(fs.ownerKingdomId, out int cur);
                counts[fs.ownerKingdomId] = cur + 1;
            }

            aiState.threatSnapshot.Clear();
            for (int i = 0; i < state.kingdoms.Count; i++)
            {
                KingdomState k = state.kingdoms[i];
                if (k == null) continue;
                counts.TryGetValue(k.id, out int owned);
                float share = (float)owned / totalFiefs;

                if (rollBaseline)
                    aiState.SetBaselineFiefCount(k.id, owned, state.totalDays);

                int baseline = aiState.GetBaselineFiefCount(k.id, owned);
                int delta = Math.Max(0, owned - baseline);
                float deltaShare = (float)delta / totalFiefs;
                bool exceeded = owned > 0 && (share >= CoalitionFiefShareThreshold || deltaShare >= CoalitionRapidDeltaThreshold);

                aiState.threatSnapshot.Add(new KingdomThreatEntry
                {
                    kingdomId = k.id,
                    fiefShare = share,
                    ownedFiefCount = owned,
                    recentAnnexations = delta,
                    coalitionThresholdExceeded = exceeded
                });
            }

            if (rollBaseline)
                aiState.lastBaselineRollDay = state.totalDays;
        }

        public static int FindTopCoalitionThreatKingdom(CampaignState state, KingdomAiWorldState aiState, int viewerKingdomId)
        {
            if (state == null || aiState?.threatSnapshot == null) return -1;
            KingdomState viewer = state.GetKingdom(viewerKingdomId);
            if (viewer == null) return -1;

            int bestId = -1;
            float bestShare = 0f;
            for (int i = 0; i < aiState.threatSnapshot.Count; i++)
            {
                KingdomThreatEntry e = aiState.threatSnapshot[i];
                if (e == null || !e.coalitionThresholdExceeded) continue;
                if (e.kingdomId == viewerKingdomId) continue;
                if (viewer.suzerainKingdomId == e.kingdomId) continue;
                KingdomState target = state.GetKingdom(e.kingdomId);
                if (target == null || target.suzerainKingdomId == viewerKingdomId) continue;
                if (viewer.GetStance(e.kingdomId) == DiplomaticStance.Ally) continue;

                if (e.fiefShare > bestShare)
                {
                    bestShare = e.fiefShare;
                    bestId = e.kingdomId;
                }
            }
            return bestId;
        }

        public static void SelectRivals(
            CampaignState state,
            CongiaWorldBlueprint world,
            KingdomState kingdom,
            KingdomAiProfile profile,
            KingdomAiWorldState aiState)
        {
            if (state == null || kingdom == null || profile == null) return;

            var neighbors = CollectNeighborKingdomIds(state, world, kingdom.id);
            int primary = -1;
            int primaryScore = int.MinValue;
            int secondary = -1;
            int secondaryScore = int.MinValue;

            for (int i = 0; i < state.kingdoms.Count; i++)
            {
                KingdomState other = state.kingdoms[i];
                if (other == null || other.id == kingdom.id) continue;
                if (other.id == kingdom.suzerainKingdomId || other.suzerainKingdomId == kingdom.id) continue;
                if (GetOwnedFiefCount(state, other.id) <= 0) continue;

                KingdomRelationEntry rel = kingdom.GetRelation(other.id);
                int opinion = rel != null ? rel.opinion : 0;
                DiplomaticStance stance = rel != null ? rel.stance : DiplomaticStance.Neutral;

                if (stance == DiplomaticStance.Ally) continue;

                int hostility = -opinion;
                if (stance == DiplomaticStance.War) hostility += 120;
                else if (stance == DiplomaticStance.Rival) hostility += 65;
                else if (stance == DiplomaticStance.Suspicion) hostility += 30;

                if (neighbors.Contains(other.id)) hostility += 40;
                if (aiState != null)
                {
                    KingdomThreatEntry te = aiState.GetThreatEntry(other.id);
                    if (te != null && te.coalitionThresholdExceeded) hostility += 55;
                }

                // Merchant Republic views other trade-heavy realms as sharper competitors
                if (kingdom.politicalSystem == PoliticalSystemType.MerchantRepublic &&
                    other.politicalSystem == PoliticalSystemType.MerchantRepublic)
                {
                    hostility += 20;
                }

                if (hostility > primaryScore || (hostility == primaryScore && (primary < 0 || other.id < primary)))
                {
                    secondary = primary;
                    secondaryScore = primaryScore;
                    primary = other.id;
                    primaryScore = hostility;
                }
                else if (hostility > secondaryScore || (hostility == secondaryScore && (secondary < 0 || other.id < secondary)))
                {
                    secondary = other.id;
                    secondaryScore = hostility;
                }
            }

            profile.primaryRivalKingdomId = primaryScore >= 15 ? primary : -1;
            profile.secondaryRivalKingdomId = secondaryScore >= 25 ? secondary : -1;
        }

        public static void HandleWarTransitionAndCooldown(
            CampaignState state,
            KingdomState kingdom,
            KingdomAiProfile profile,
            bool isAtWarNow,
            Random rng)
        {
            if (profile.wasAtWarLastTick && !isAtWarNow)
            {
                // Just exited war -> enforce 3-6 year Consolidation Cooldown before next offensive war
                int span = ConsolidationCooldownMaxDays - ConsolidationCooldownMinDays + 1;
                int cooldownDays = ConsolidationCooldownMinDays + rng.Next(0, span);
                profile.lastMajorWarEndedDay = state.totalDays;
                profile.consolidationUntilDay = Math.Max(profile.consolidationUntilDay, state.totalDays + cooldownDays);
                profile.posture = KingdomStrategicPosture.Consolidating;
                profile.postureLockedUntilDay = Math.Max(profile.postureLockedUntilDay, state.totalDays + 540);
            }
            profile.wasAtWarLastTick = isAtWarNow;
        }

        public static bool CanInitiateOffensiveWar(
            CampaignState state,
            CongiaWorldBlueprint world,
            KingdomState kingdom,
            KingdomAiProfile profile,
            bool isAtWar,
            bool forCoalition = false)
        {
            if (state == null || kingdom == null || profile == null) return false;
            if (profile.inInsolvencyRecovery) return false;
            if (kingdom.suzerainKingdomId > 0 && !forCoalition) return false;
            if (isAtWar && !forCoalition) return false;

            if (!forCoalition)
            {
                if (state.totalDays < profile.consolidationUntilDay) return false;
                if (state.totalDays - profile.lastOffensiveWarDeclaredDay < MinOffensiveWarSpacingDays) return false;
            }

            if (kingdom.warExhaustion >= 25f) return false;
            if (kingdom.treasury < profile.peacetimeReserveTarget * (forCoalition ? 0.9f : 1.25f)) return false;

            // Adequate military readiness check
            List<LordState> lords = state.GetLordsInKingdom(kingdom.id);
            int totalSquads = 0;
            int totalCap = 0;
            float hpSum = 0f;
            float supSum = 0f;
            int armyCount = 0;

            for (int i = 0; i < lords.Count; i++)
            {
                LordState l = lords[i];
                if (l == null || l.army == null) continue;
                int active = l.army.GetActiveSquadCount();
                totalSquads += active;
                totalCap += Math.Max(4, profile.standingArmyCapSquads);
                hpSum += l.army.GetAverageHpRatio();
                float supRatio = l.army.maxSupplies > 0.1f ? l.army.supplies / l.army.maxSupplies : 1f;
                supSum += supRatio;
                armyCount++;
            }

            if (armyCount == 0 || totalSquads < 4) return false;
            float readinessRatio = totalCap > 0 ? (float)totalSquads / totalCap : 0f;
            float avgHp = hpSum / armyCount;
            float avgSup = supSum / armyCount;

            return readinessRatio >= 0.40f && avgHp >= 0.60f && avgSup >= 0.35f;
        }

        public static void ExecuteMonthlyDiplomacy(
            CampaignState state,
            CongiaWorldBlueprint world,
            KingdomState kingdom,
            KingdomAiProfile profile,
            KingdomAiWorldState aiState,
            bool isAtWar,
            Random rng,
            Action<int, int, int> onFiefAnnexed)
        {
            if (state == null || world == null || kingdom == null || profile == null)
                return;

            // 1. Always evaluate pragmatic peace when at war
            if (isAtWar)
            {
                EvaluatePragmaticPeace(state, world, kingdom, profile, onFiefAnnexed);
            }

            // 2. Always manage captive ransoms / releases cleanly (never stall forever)
            if (state.totalDays - profile.lastRansomCheckDay >= 60)
            {
                profile.lastRansomCheckDay = state.totalDays;
                ManageCaptivesAndRansoms(state, kingdom, profile);
            }

            // 3. Anti-blob coalition formation & coordination
            int blobId = FindTopCoalitionThreatKingdom(state, aiState, kingdom.id);
            profile.coalitionTargetKingdomId = blobId;
            if (blobId > 0)
            {
                CoordinateCoalitionResponse(state, world, kingdom, profile, aiState, blobId, isAtWar, rng);
                return;
            }

            // 4. Trade diplomacy / tariffs / embargoes (signature behavior for Mercantile / Ottermarch)
            if (state.totalDays - profile.lastDiplomacyActionDay >= DiplomacyActionCooldownDays)
            {
                TryTradeDiplomacy(state, world, kingdom, profile, rng);
            }

            // 5. Offensive war opportunity (strictly gated by generational pacing)
            if (!isAtWar && CanInitiateOffensiveWar(state, world, kingdom, profile, isAtWar: false))
            {
                TryDeclareOpportunisticWar(state, world, kingdom, profile, rng);
            }
        }

        private static void EvaluatePragmaticPeace(
            CampaignState state,
            CongiaWorldBlueprint world,
            KingdomState kingdom,
            KingdomAiProfile profile,
            Action<int, int, int> onFiefAnnexed)
        {
            List<WarState> wars = state.GetActiveWarsForKingdom(kingdom.id);
            for (int i = 0; i < wars.Count; i++)
            {
                WarState w = wars[i];
                if (w == null || !w.isActive) continue;

                bool isAttacker = w.IsAttacker(kingdom.id);
                int enemyId = PickPrimaryOpponent(w, isAttacker);
                if (enemyId <= 0 || state.GetKingdom(enemyId) == null) continue;

                DiplomacyTradeSystem.RecalculateWarscore(state, world, w);
                float myScore = isAttacker ? w.warscore : -w.warscore;
                int yearsElapsed = Math.Max(0, state.year - w.startYear);

                bool exhausted = kingdom.warExhaustion >= PragmaticPeaceExhaustion;
                bool broke = profile.inInsolvencyRecovery || kingdom.treasury < 200f;
                bool stalled = yearsElapsed >= StalledWarYearsThreshold && Math.Abs(myScore) < 18f;
                bool decisive = Math.Abs(myScore) >= DecisiveWarscoreThreshold;

                if (!exhausted && !broke && !stalled && !decisive) continue;

                var draft = BuildPragmaticPeaceDraft(state, w, kingdom.id, enemyId, myScore);
                if (DiplomacyTradeSystem.EvaluatePeaceAcceptance(state, world, draft, out _, out _))
                {
                    if (DiplomacyTradeSystem.ExecutePeaceTreaty(state, world, draft, onFiefAnnexed, out _, out _))
                    {
                        profile.peaceTreatiesProposed++;
                    }
                }
            }
        }

        private static PeaceTreatyDraft BuildPragmaticPeaceDraft(
            CampaignState state,
            WarState war,
            int proposerId,
            int targetId,
            float myWarscore)
        {
            var draft = new PeaceTreatyDraft
            {
                warId = war.warId,
                proposerKingdomId = proposerId,
                targetKingdomId = targetId,
                truceMonths = 36 // Generational peace window (3 years)
            };

            if (myWarscore >= 30f && state.fiefs != null)
            {
                // Claim up to 2 occupied enemy fiefs (measured borders, never annexing an entire realm in 1 war)
                int maxClaim = myWarscore >= 65f ? 2 : 1;
                for (int i = 0; i < state.fiefs.Count && draft.cededFiefIds.Count < maxClaim; i++)
                {
                    FiefState fs = state.fiefs[i];
                    if (fs != null && fs.ownerKingdomId == targetId && fs.occupierKingdomId == proposerId)
                        draft.cededFiefIds.Add(fs.fiefId);
                }

                if (myWarscore >= 45f)
                {
                    draft.reparationsPct = 0.12f;
                    draft.reparationsMonths = 24;
                }
            }
            return draft;
        }

        private static void CoordinateCoalitionResponse(
            CampaignState state,
            CongiaWorldBlueprint world,
            KingdomState kingdom,
            KingdomAiProfile profile,
            KingdomAiWorldState aiState,
            int blobId,
            bool isAtWar,
            Random rng)
        {
            // Threatened neighbors coordinate by improving mutual relations & forming Defensive posture
            profile.posture = KingdomStrategicPosture.Defensive;
            int readyCoalitionPeers = 0;

            for (int i = 0; i < state.kingdoms.Count; i++)
            {
                KingdomState peer = state.kingdoms[i];
                if (peer == null || peer.id == kingdom.id || peer.id == blobId) continue;
                if (GetOwnedFiefCount(state, peer.id) <= 0) continue;
                if (peer.suzerainKingdomId == blobId) continue;

                KingdomAiProfile peerProfile = aiState.GetProfile(peer.id);
                if (peerProfile != null && peerProfile.coalitionTargetKingdomId == blobId)
                {
                    // Align toward cooperative defensive bloc
                    DiplomaticStance cur = kingdom.GetStance(peer.id);
                    if (cur != DiplomaticStance.War && cur != DiplomaticStance.Ally && cur != DiplomaticStance.Suzerain && cur != DiplomaticStance.Vassal)
                    {
                        kingdom.AdjustOpinion(peer.id, 8);
                        if (kingdom.GetRelation(peer.id).opinion >= 30 && cur != DiplomaticStance.Friendly)
                            DiplomacyTradeSystem.SetRelation(state, kingdom.id, peer.id, DiplomaticStance.Friendly);
                        if (kingdom.GetRelation(peer.id).opinion >= 55)
                            DiplomacyTradeSystem.SetRelation(state, kingdom.id, peer.id, DiplomaticStance.Ally);
                    }
                    if (!peerProfile.inInsolvencyRecovery) readyCoalitionPeers++;
                }
            }

            // Embargo the runaway blob if not vassal
            if (kingdom.politicalSystem == PoliticalSystemType.MerchantRepublic || kingdom.GetStance(blobId) != DiplomaticStance.Ally)
            {
                KingdomTariffEntry curTf = kingdom.GetTariff(blobId);
                if (curTf == null || !curTf.embargo)
                {
                    if (DiplomacyTradeSystem.SetKingdomTariff(state, kingdom.id, blobId, 1.0f, true, out _))
                        profile.embargoesIssued++;
                }
            }

            // Launch/join containment war when at least 1 other threatened peer is aligned
            if (!isAtWar && readyCoalitionPeers >= 1 &&
                !state.HasActiveTruce(kingdom.id, blobId) &&
                !DiplomacyTradeSystem.AreAtWar(state, kingdom.id, blobId) &&
                CanInitiateOffensiveWar(state, world, kingdom, profile, isAtWar: false, forCoalition: true))
            {
                KingdomState blob = state.GetKingdom(blobId);
                if (blob != null && rng.NextDouble() < 0.25)
                {
                    string wName = $"Coalition War Against {blob.name}";
                    if (DiplomacyTradeSystem.DeclareWar(state, world, kingdom.id, blobId, wName, out _, out _))
                    {
                        profile.coalitionWarsJoined++;
                        profile.lastOffensiveWarDeclaredDay = state.totalDays;
                        profile.wasAtWarLastTick = true;
                    }
                }
            }
        }

        private static void TryTradeDiplomacy(
            CampaignState state,
            CongiaWorldBlueprint world,
            KingdomState kingdom,
            KingdomAiProfile profile,
            Random rng)
        {
            bool isMercantile = profile.posture == KingdomStrategicPosture.Mercantile ||
                                kingdom.politicalSystem == PoliticalSystemType.MerchantRepublic;

            // Embargo/tariff rivals (strongest for Merchant Republics)
            if (profile.primaryRivalKingdomId > 0)
            {
                int rivalId = profile.primaryRivalKingdomId;
                KingdomTariffEntry tf = kingdom.GetTariff(rivalId);
                DiplomaticStance rivalStance = kingdom.GetStance(rivalId);
                if (isMercantile && rivalStance != DiplomaticStance.Ally && rivalStance != DiplomaticStance.Friendly)
                {
                    if (tf == null || !tf.embargo)
                    {
                        if (DiplomacyTradeSystem.SetKingdomTariff(state, kingdom.id, rivalId, 0.85f, true, out _))
                        {
                            profile.embargoesIssued++;
                            profile.lastDiplomacyActionDay = state.totalDays;
                            return;
                        }
                    }
                }
                else if (tf != null && !tf.embargo && tf.rate < 0.28f &&
                         (rivalStance == DiplomaticStance.Rival || rivalStance == DiplomaticStance.Suspicion))
                {
                    if (DiplomacyTradeSystem.SetKingdomTariff(state, kingdom.id, rivalId, 0.30f, false, out _))
                    {
                        profile.tariffsAdjusted++;
                        profile.lastDiplomacyActionDay = state.totalDays;
                        return;
                    }
                }
            }

            // Lift unnecessary peacetime embargoes against Neutral/Friendly partners
            for (int i = 0; i < state.kingdoms.Count; i++)
            {
                KingdomState other = state.kingdoms[i];
                if (other == null || other.id == kingdom.id) continue;
                if (other.id == profile.primaryRivalKingdomId || other.id == profile.coalitionTargetKingdomId) continue;

                DiplomaticStance stance = kingdom.GetStance(other.id);
                if (stance == DiplomaticStance.War) continue;

                KingdomTariffEntry tf = kingdom.GetTariff(other.id);
                if (tf != null && tf.embargo && (stance == DiplomaticStance.Neutral || stance == DiplomaticStance.Friendly || stance == DiplomaticStance.Ally))
                {
                    DiplomacyTradeSystem.SetKingdomTariff(state, kingdom.id, other.id, 0.08f, false, out _);
                    profile.tariffsAdjusted++;
                }

                // Sign Trade Pacts with peaceful friendly/neutral neighbors
                if (isMercantile || stance == DiplomaticStance.Friendly || stance == DiplomaticStance.Ally)
                {
                    KingdomTradeDeal deal = state.GetTradeDeal(kingdom.id, other.id);
                    if (deal != null && !deal.isTradePact && !deal.isEmbargo &&
                        (stance == DiplomaticStance.Friendly || stance == DiplomaticStance.Ally || (isMercantile && stance == DiplomaticStance.Neutral)))
                    {
                        if (rng.NextDouble() < (isMercantile ? 0.65 : 0.25))
                        {
                            if (DiplomacyTradeSystem.SignKingdomTradePact(state, kingdom.id, other.id, out _))
                            {
                                profile.tradePactsProposed++;
                                profile.lastDiplomacyActionDay = state.totalDays;
                                return;
                            }
                        }
                    }
                }
            }
        }

        private static void TryDeclareOpportunisticWar(
            CampaignState state,
            CongiaWorldBlueprint world,
            KingdomState kingdom,
            KingdomAiProfile profile,
            Random rng)
        {
            // Merchant Republics & Consolidating/Defensive postures strongly resist offensive wars
            if (profile.posture == KingdomStrategicPosture.Defensive ||
                profile.posture == KingdomStrategicPosture.Consolidating)
            {
                return;
            }
            if (profile.posture == KingdomStrategicPosture.Mercantile && rng.NextDouble() > 0.05)
                return;

            float requiredPowerRatio = profile.posture == KingdomStrategicPosture.Opportunistic ? 1.05f : 1.25f;
            float monthlyChance = profile.posture == KingdomStrategicPosture.Expansionist ? 0.14f
                : (profile.posture == KingdomStrategicPosture.Opportunistic ? 0.18f : 0.06f);
            if (kingdom.politicalSystem == PoliticalSystemType.NomadicClanMeritocracy)
                monthlyChance += 0.08f;

            if (rng.NextDouble() > monthlyChance) return;

            var neighbors = CollectNeighborKingdomIds(state, world, kingdom.id);
            float myPower = EstimateKingdomPower(state, kingdom.id);
            if (myPower <= 1f) return;

            int bestTarget = -1;
            float bestScore = -1f;

            foreach (int nid in neighbors)
            {
                KingdomState target = state.GetKingdom(nid);
                if (target == null || GetOwnedFiefCount(state, nid) <= 0) continue;
                if (nid == kingdom.suzerainKingdomId || target.suzerainKingdomId == kingdom.id) continue;
                if (state.HasActiveTruce(kingdom.id, nid)) continue;
                if (DiplomacyTradeSystem.AreAtWar(state, kingdom.id, nid)) continue;

                DiplomaticStance stance = kingdom.GetStance(nid);
                if (stance == DiplomaticStance.Ally || stance == DiplomaticStance.Friendly) continue;

                float targetPower = Math.Max(1f, EstimateKingdomPower(state, nid));
                float ratio = myPower / targetPower;
                bool targetDistracted = state.GetActiveWarsForKingdom(nid).Count > 0;
                float effectiveRatio = targetDistracted ? ratio * 1.25f : ratio;

                if (effectiveRatio < requiredPowerRatio) continue;

                float score = effectiveRatio * 10f;
                if (nid == profile.primaryRivalKingdomId) score += 18f;
                if (targetDistracted) score += 15f;
                if (stance == DiplomaticStance.Rival) score += 12f;

                if (score > bestScore)
                {
                    bestScore = score;
                    bestTarget = nid;
                }
            }

            if (bestTarget > 0)
            {
                KingdomState tk = state.GetKingdom(bestTarget);
                string wName = $"{kingdom.name}-{tk.name} Border War";
                if (DiplomacyTradeSystem.DeclareWar(state, world, kingdom.id, bestTarget, wName, out _, out _))
                {
                    profile.offensiveWarsInitiated++;
                    profile.lastOffensiveWarDeclaredDay = state.totalDays;
                    profile.wasAtWarLastTick = true;
                }
            }
        }

        private static void ManageCaptivesAndRansoms(CampaignState state, KingdomState kingdom, KingdomAiProfile profile)
        {
            if (state.dynasty?.captives == null || state.dynasty.captives.Count == 0)
                return;

            for (int i = 0; i < state.dynasty.captives.Count; i++)
            {
                CaptivityRecord rec = state.dynasty.captives[i];
                if (rec == null || !rec.isActive || rec.isHostageWard) continue;

                // Release/accept ransom for captives held by AI houses in this kingdom
                LordState captor = state.GetLord(rec.captorHouseLordId);
                if (captor != null && !captor.isPlayer && captor.kingdomId == kingdom.id)
                {
                    int daysHeld = state.totalDays - rec.capturedDay;
                    if (daysHeld >= 60)
                    {
                        RansomOfferEvaluation eval = CaptivitySystem.BuildRansomOptions(state, rec.captiveCharId);
                        if (eval != null && eval.canPayFullGold)
                        {
                            if (CaptivitySystem.PayRansom(state, rec.captiveCharId, allowLoan: false, out _))
                                profile.ransomsExecuted++;
                        }
                        else if (daysHeld >= 240)
                        {
                            // Pragmatic release rather than hoarding prisoners indefinitely
                            if (CaptivitySystem.ReleasePrisoner(state, captor.id, rec.captiveCharId, true, out _))
                                profile.ransomsExecuted++;
                        }
                    }
                }
            }
        }

        public static HashSet<int> CollectNeighborKingdomIds(CampaignState state, CongiaWorldBlueprint world, int kingdomId)
        {
            var result = new HashSet<int>();
            if (state?.fiefs == null || world == null) return result;
            for (int i = 0; i < state.fiefs.Count; i++)
            {
                FiefState fs = state.fiefs[i];
                if (fs == null || fs.ownerKingdomId != kingdomId) continue;
                CongiaFiefDef fd = world.GetFief(fs.fiefId);
                if (fd == null) continue;
                AddNeighbors(state, fd.landNeighbors, kingdomId, result);
                AddNeighbors(state, fd.seaNeighbors, kingdomId, result);
            }
            return result;
        }

        private static void AddNeighbors(CampaignState state, int[] ids, int selfKingdomId, HashSet<int> result)
        {
            if (ids == null) return;
            for (int i = 0; i < ids.Length; i++)
            {
                FiefState nb = state.GetFief(ids[i]);
                if (nb != null && nb.ownerKingdomId > 0 && nb.ownerKingdomId != selfKingdomId)
                    result.Add(nb.ownerKingdomId);
            }
        }

        public static int GetOwnedFiefCount(CampaignState state, int kingdomId)
        {
            if (state?.fiefs == null) return 0;
            int count = 0;
            for (int i = 0; i < state.fiefs.Count; i++)
            {
                if (state.fiefs[i] != null && state.fiefs[i].ownerKingdomId == kingdomId)
                    count++;
            }
            return count;
        }

        public static float EstimateKingdomPower(CampaignState state, int kingdomId)
        {
            if (state?.lords == null) return 0f;
            float power = 0f;
            for (int i = 0; i < state.lords.Count; i++)
            {
                LordState l = state.lords[i];
                if (l != null && l.kingdomId == kingdomId && l.army != null)
                    power += l.army.GetCombatPower();
            }
            return power;
        }

        private static int PickPrimaryOpponent(WarState war, bool isAttacker)
        {
            List<int> enemies = isAttacker ? war.defenderKingdomIds : war.attackerKingdomIds;
            if (enemies == null || enemies.Count == 0) return -1;
            return enemies[0];
        }
    }
}
