using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    /// <summary>
    /// Headless simulation engine for the Contextual Mechanics Quest System.
    /// Evaluates trigger-gated unlocks, retroactive step/quest completion, idempotent reward payouts,
    /// max-3 HUD pin management, and per-quest dismissals.
    /// </summary>
    public static partial class QuestEngine
    {
        public static void InitializeForNewCampaign(CampaignState state, bool guidedQuestsEnabled = true)
        {
            if (state == null) return;
            var ws = new QuestWorldState
            {
                guidedQuestsEnabled = guidedQuestsEnabled,
                trackerCollapsed = false,
                lastEvaluatedDay = -1
            };
            LordState player = state.GetPlayerLord();
            if (player?.army != null)
                ws.counters.startFiefId = player.army.currentFiefId;

            QuestStateRegistry.Attach(state, ws);
            if (guidedQuestsEnabled)
                PollAndEvaluate(state, null, null);
        }

        public static void EnsureInitialized(CampaignState state, CongiaWorldBlueprint world = null)
        {
            if (state == null) return;
            QuestWorldState ws = QuestStateRegistry.GetOrCreate(state);
            if (ws.counters.startFiefId <= 0)
            {
                LordState player = state.GetPlayerLord();
                if (player?.army != null && player.army.currentFiefId > 0)
                    ws.counters.startFiefId = player.army.currentFiefId;
            }
        }

        public static bool IsGuidedQuestsEnabled(CampaignState state)
        {
            if (state == null) return false;
            return QuestStateRegistry.GetOrCreate(state).guidedQuestsEnabled;
        }

        public static void SetCollapsed(CampaignState state, bool collapsed)
        {
            if (state == null) return;
            QuestStateRegistry.GetOrCreate(state).trackerCollapsed = collapsed;
        }

        public static List<QuestProgressRecord> GetPinnedActiveQuests(CampaignState state)
        {
            var result = new List<QuestProgressRecord>(QuestWorldState.MaxPinnedQuests);
            if (state == null) return result;
            QuestWorldState ws = QuestStateRegistry.GetOrCreate(state);
            if (!ws.guidedQuestsEnabled) return result;

            SanitizePinnedOrder(ws);
            for (int i = 0; i < ws.pinnedOrder.Count && result.Count < QuestWorldState.MaxPinnedQuests; i++)
            {
                QuestProgressRecord rec = ws.GetRecord(ws.pinnedOrder[i]);
                if (rec != null && rec.status == QuestStatus.Active)
                    result.Add(rec);
            }
            return result;
        }

        public static List<QuestProgressRecord> GetQuestsByStatus(CampaignState state, QuestStatus status)
        {
            var result = new List<QuestProgressRecord>();
            if (state == null) return result;
            QuestWorldState ws = QuestStateRegistry.GetOrCreate(state);
            IReadOnlyList<QuestDefinition> all = QuestCatalog.All;
            for (int i = 0; i < all.Count; i++)
            {
                QuestProgressRecord rec = ws.GetRecord(all[i].id);
                if (rec != null && rec.status == status)
                    result.Add(rec);
            }
            return result;
        }

        public static int GetPinnedCount(CampaignState state)
        {
            if (state == null) return 0;
            QuestWorldState ws = QuestStateRegistry.GetOrCreate(state);
            SanitizePinnedOrder(ws);
            return ws.pinnedOrder.Count;
        }

        public static bool TogglePin(CampaignState state, QuestId id, out string reason)
        {
            reason = null;
            if (state == null) { reason = "No active campaign."; return false; }
            QuestWorldState ws = QuestStateRegistry.GetOrCreate(state);
            SanitizePinnedOrder(ws);

            QuestProgressRecord rec = ws.GetRecord(id);
            if (rec == null || rec.status != QuestStatus.Active)
            {
                reason = "Only active quests can be pinned.";
                return false;
            }

            if (rec.isPinned)
            {
                rec.isPinned = false;
                ws.pinnedOrder.Remove(id);
                return true;
            }

            if (ws.pinnedOrder.Count >= QuestWorldState.MaxPinnedQuests)
            {
                reason = $"Max {QuestWorldState.MaxPinnedQuests} pinned quests. Unpin one first.";
                return false;
            }

            rec.isPinned = true;
            if (!ws.pinnedOrder.Contains(id))
                ws.pinnedOrder.Add(id);
            return true;
        }

        public static bool DismissQuest(CampaignState state, QuestId id)
        {
            if (state == null) return false;
            QuestWorldState ws = QuestStateRegistry.GetOrCreate(state);
            QuestProgressRecord rec = ws.GetRecord(id);
            if (rec == null || rec.status != QuestStatus.Active) return false;

            // Per spec: Dismiss grants ZERO reward payout and removes from HUD.
            rec.status = QuestStatus.Dismissed;
            rec.dismissedDay = state.totalDays;
            rec.isPinned = false;
            ws.pinnedOrder.Remove(id);
            return true;
        }

        /// <summary>
        /// Evaluates unlock triggers for all locked quests, performs immediate retroactive step
        /// checks on unlock (auto-completing if already satisfied), updates active quests, and
        /// pays out rewards idempotently.
        /// </summary>
        public static bool PollAndEvaluate(
            CampaignState state,
            CongiaWorldBlueprint world,
            Action<string, int> onNotification = null)
        {
            if (state == null) return false;
            QuestWorldState ws = QuestStateRegistry.GetOrCreate(state);
            if (!ws.guidedQuestsEnabled) return false;

            LordState player = state.GetPlayerLord();
            if (player == null) return false;

            // Track organic movement away from starting fief
            if (player.army != null && player.army.currentFiefId > 0)
            {
                if (ws.counters.startFiefId <= 0)
                    ws.counters.startFiefId = player.army.currentFiefId;
                else if (player.army.currentFiefId != ws.counters.startFiefId || player.army.isMoving)
                    ws.counters.marchedToAnotherFief = true;
            }

            SanitizePinnedOrder(ws);
            bool anyChanged = false;
            IReadOnlyList<QuestDefinition> all = QuestCatalog.All;

            for (int i = 0; i < all.Count; i++)
            {
                QuestDefinition def = all[i];
                if (def == null) continue;
                QuestProgressRecord rec = ws.GetOrCreateRecord(def.id);

                if (rec.status == QuestStatus.Dismissed || rec.status == QuestStatus.Completed)
                    continue;

                if (rec.status == QuestStatus.Locked)
                {
                    if (!EvaluateTrigger(def.id, state, world, player, ws.counters))
                        continue;

                    rec.status = QuestStatus.Active;
                    rec.unlockedDay = state.totalDays;
                    EnsureStepRecords(rec, def);
                    anyChanged = true;

                    // Retroactive evaluation immediately upon unlock
                    bool allDone = EvaluateSteps(def, rec, state, world, player, ws.counters);
                    if (allDone)
                    {
                        CompleteQuestInternal(state, world, player, ws, def, rec, onNotification);
                    }
                    else
                    {
                        // Auto-pin ONLY while fewer than 3 quests are pinned
                        if (ws.pinnedOrder.Count < QuestWorldState.MaxPinnedQuests && !ws.pinnedOrder.Contains(def.id))
                        {
                            rec.isPinned = true;
                            ws.pinnedOrder.Add(def.id);
                        }
                        onNotification?.Invoke($"Quest Unlocked: {def.title}", -1);
                    }
                }
                else if (rec.status == QuestStatus.Active)
                {
                    EnsureStepRecords(rec, def);
                    bool stepChanged;
                    bool allDone = EvaluateSteps(def, rec, state, world, player, ws.counters, out stepChanged);
                    if (stepChanged) anyChanged = true;
                    if (allDone)
                    {
                        CompleteQuestInternal(state, world, player, ws, def, rec, onNotification);
                        anyChanged = true;
                    }
                }
            }

            ws.lastEvaluatedDay = state.totalDays;
            return anyChanged;
        }

        private static void CompleteQuestInternal(
            CampaignState state,
            CongiaWorldBlueprint world,
            LordState player,
            QuestWorldState ws,
            QuestDefinition def,
            QuestProgressRecord rec,
            Action<string, int> onNotification)
        {
            rec.status = QuestStatus.Completed;
            rec.completedDay = state.totalDays;
            rec.isPinned = false;
            ws.pinnedOrder.Remove(def.id);

            if (!rec.rewardClaimed)
            {
                rec.rewardClaimed = true;
                GrantRewards(state, world, player, def);
            }

            string rSummary = def.FormatRewardsSummary();
            string msg = string.IsNullOrEmpty(rSummary)
                ? $"Quest Complete: {def.title}"
                : $"Quest Complete: {def.title} ({rSummary})";
            onNotification?.Invoke(msg, -1);
            state.AddLog("Quest", msg, -1);
        }

        private static void GrantRewards(CampaignState state, CongiaWorldBlueprint world, LordState player, QuestDefinition def)
        {
            if (player == null || def?.rewards == null) return;
            for (int i = 0; i < def.rewards.Count; i++)
            {
                QuestRewardDef rw = def.rewards[i];
                if (rw == null || rw.amount <= 0f) continue;

                switch (rw.kind)
                {
                    case QuestRewardKind.Uncia:
                        player.gold += rw.amount;
                        break;
                    case QuestRewardKind.Supplies:
                        if (player.army != null)
                        {
                            float cap = Math.Max(player.army.maxSupplies, 100f);
                            player.army.supplies = Math.Min(cap + rw.amount, player.army.supplies + rw.amount);
                        }
                        break;
                    case QuestRewardKind.Renown:
                        player.renown += rw.amount;
                        break;
                    case QuestRewardKind.LuxuryGood:
                        GrantLuxuryGoodReward(state, world, player, Math.Max(1, (int)Math.Round(rw.amount)));
                        break;
                }
            }
        }

        private static void GrantLuxuryGoodReward(CampaignState state, CongiaWorldBlueprint world, LordState player, int count)
        {
            int luxuryGoodId = -1;
            if (world?.goods != null)
            {
                for (int i = 0; i < world.goods.Count; i++)
                {
                    CongiaGoodDef g = world.goods[i];
                    if (g != null && g.GetCategory() == StrategicGoodCategory.Luxury)
                    {
                        luxuryGoodId = g.id;
                        break;
                    }
                }
            }

            if (luxuryGoodId <= 0 || state.economy == null)
            {
                player.gold += 85f * count;
                return;
            }

            if (state.economy.playerArmyCargo == null)
                state.economy.playerArmyCargo = new List<WarehouseSlot>();

            for (int i = 0; i < state.economy.playerArmyCargo.Count; i++)
            {
                WarehouseSlot slot = state.economy.playerArmyCargo[i];
                if (slot != null && slot.goodId == luxuryGoodId && !slot.isContraband)
                {
                    slot.quantity += count;
                    return;
                }
            }

            state.economy.playerArmyCargo.Add(new WarehouseSlot
            {
                goodId = luxuryGoodId,
                quantity = count,
                avgPurchasePrice = 0f,
                isContraband = false
            });
        }

        private static void EnsureStepRecords(QuestProgressRecord rec, QuestDefinition def)
        {
            rec.EnsureLists();
            int needed = def.steps != null ? def.steps.Count : 0;
            while (rec.steps.Count < needed)
            {
                int idx = rec.steps.Count;
                rec.steps.Add(new QuestStepProgress
                {
                    stepIndex = idx,
                    current = 0,
                    target = def.steps[idx].targetCount,
                    completed = false
                });
            }
            if (rec.steps.Count > needed)
                rec.steps.RemoveRange(needed, rec.steps.Count - needed);

            for (int i = 0; i < needed; i++)
            {
                rec.steps[i].stepIndex = i;
                rec.steps[i].target = def.steps[i].targetCount;
            }
        }

        private static void SanitizePinnedOrder(QuestWorldState ws)
        {
            if (ws.pinnedOrder == null) ws.pinnedOrder = new List<QuestId>();
            var seen = new HashSet<QuestId>();
            for (int i = ws.pinnedOrder.Count - 1; i >= 0; i--)
            {
                QuestId id = ws.pinnedOrder[i];
                QuestProgressRecord rec = ws.GetRecord(id);
                if (!seen.Add(id) || rec == null || rec.status != QuestStatus.Active || seen.Count > QuestWorldState.MaxPinnedQuests)
                {
                    if (rec != null && (rec.status != QuestStatus.Active || seen.Count > QuestWorldState.MaxPinnedQuests))
                        rec.isPinned = false;
                    ws.pinnedOrder.RemoveAt(i);
                }
                else
                {
                    rec.isPinned = true;
                }
            }

            for (int i = 0; i < ws.quests.Count; i++)
            {
                QuestProgressRecord rec = ws.quests[i];
                if (rec == null) continue;
                bool inList = ws.pinnedOrder.Contains(rec.questId);
                if (rec.isPinned && !inList) rec.isPinned = false;
            }
        }

        // ----------------------------------------------------------------
        // Lightweight Event Recording Helpers
        // ----------------------------------------------------------------

        public static void RecordMapViewSwitched(CampaignState state, CampaignMapView view)
        {
            if (state == null) return;
            QuestEventCounters c = QuestStateRegistry.GetOrCreate(state).counters;
            if (view == CampaignMapView.Campaign) c.visitedViewCampaign = true;
            else if (view == CampaignMapView.Politics) c.visitedViewPolitics = true;
            else if (view == CampaignMapView.Economy) c.visitedViewEconomy = true;
        }

        public static void RecordWarhostSupplyInspected(CampaignState state)
        {
            if (state != null) QuestStateRegistry.GetOrCreate(state).counters.inspectedWarhostSupply = true;
        }

        public static void RecordMarketInspected(CampaignState state)
        {
            if (state != null) QuestStateRegistry.GetOrCreate(state).counters.inspectedMarketEconomy = true;
        }

        public static void RecordFiscalOrLoansInspected(CampaignState state)
        {
            if (state != null) QuestStateRegistry.GetOrCreate(state).counters.inspectedFiscalOrLoans = true;
        }

        public static void RecordFactionsInspected(CampaignState state)
        {
            if (state != null) QuestStateRegistry.GetOrCreate(state).counters.inspectedFactions = true;
        }

        public static void RecordUniversityInspected(CampaignState state)
        {
            if (state != null) QuestStateRegistry.GetOrCreate(state).counters.inspectedUniversity = true;
        }

        public static void RecordSmugglerResolved(CampaignState state)
        {
            if (state != null) QuestStateRegistry.GetOrCreate(state).counters.smugglerEncountersResolved++;
        }

        public static void RecordMarchToAnotherFief(CampaignState state)
        {
            if (state != null) QuestStateRegistry.GetOrCreate(state).counters.marchedToAnotherFief = true;
        }

        public static void RecordBuildingStarted(CampaignState state)
        {
            if (state != null) QuestStateRegistry.GetOrCreate(state).counters.buildingsStarted++;
        }

        public static void RecordStewardToggled(CampaignState state)
        {
            if (state != null) QuestStateRegistry.GetOrCreate(state).counters.stewardToggles++;
        }

        public static void RecordProfitableSale(CampaignState state)
        {
            if (state != null) QuestStateRegistry.GetOrCreate(state).counters.profitableSales++;
        }

        public static void RecordCaravanDispatched(CampaignState state)
        {
            if (state != null) QuestStateRegistry.GetOrCreate(state).counters.caravansDispatched++;
        }

        public static void RecordCouncilMotionLobbied(CampaignState state)
        {
            if (state != null) QuestStateRegistry.GetOrCreate(state).counters.councilMotionsLobbied++;
        }

        public static void RecordTradePactOrTariffSigned(CampaignState state)
        {
            if (state != null) QuestStateRegistry.GetOrCreate(state).counters.tradePactsOrTariffsSigned++;
        }

        public static void RecordSiegeInitiated(CampaignState state)
        {
            if (state != null) QuestStateRegistry.GetOrCreate(state).counters.siegesInitiated++;
        }

        public static void RecordDesertersHired(CampaignState state)
        {
            if (state != null) QuestStateRegistry.GetOrCreate(state).counters.desertersHired++;
        }

        public static void RecordFieldBattleWon(CampaignState state)
        {
            if (state != null) QuestStateRegistry.GetOrCreate(state).counters.fieldBattlesWon++;
        }

        public static void RecordRansomOrCaptiveNegotiated(CampaignState state)
        {
            if (state != null) QuestStateRegistry.GetOrCreate(state).counters.ransomOrCaptiveNegotiated++;
        }

        public static void RecordSpyOpExecuted(CampaignState state)
        {
            if (state != null) QuestStateRegistry.GetOrCreate(state).counters.spyOpsExecuted++;
        }

        public static void RecordTournamentEntered(CampaignState state)
        {
            if (state != null) QuestStateRegistry.GetOrCreate(state).counters.tournamentsEntered++;
        }

        public static void RecordCourtshipGiftOrDedication(CampaignState state)
        {
            if (state != null) QuestStateRegistry.GetOrCreate(state).counters.courtshipGiftsOrDedications++;
        }

        public static void RecordRivalDuelResolved(CampaignState state)
        {
            if (state != null) QuestStateRegistry.GetOrCreate(state).counters.rivalDuelsResolved++;
        }

        public static void RecordBallHostedOrAttended(CampaignState state)
        {
            if (state != null) QuestStateRegistry.GetOrCreate(state).counters.ballsHostedOrAttended++;
        }

        public static void RecordSecretUncovered(CampaignState state)
        {
            if (state != null) QuestStateRegistry.GetOrCreate(state).counters.secretsUncovered++;
        }

        public static void RecordPlotInitiated(CampaignState state)
        {
            if (state != null) QuestStateRegistry.GetOrCreate(state).counters.plotsInitiated++;
        }

        public static void RecordResearchGrantFunded(CampaignState state)
        {
            if (state != null) QuestStateRegistry.GetOrCreate(state).counters.researchGrantsFunded++;
        }

        public static void RecordPeaceTreatySigned(CampaignState state)
        {
            if (state != null) QuestStateRegistry.GetOrCreate(state).counters.peaceTreatiesSigned++;
        }

        public static void RecordIndependenceDeclared(CampaignState state)
        {
            if (state != null) QuestStateRegistry.GetOrCreate(state).counters.independenceDeclared++;
        }

        public static void RecordVeteranXpEarned(CampaignState state)
        {
            if (state != null) QuestStateRegistry.GetOrCreate(state).counters.veteranXpEarned++;
        }

        public static void RecordHideoutCleared(CampaignState state)
        {
            if (state != null) QuestStateRegistry.GetOrCreate(state).counters.hideoutsCleared++;
        }
    }
}
