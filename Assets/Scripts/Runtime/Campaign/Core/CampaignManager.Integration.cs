using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace WarGame.Campaign
{
    public partial class CampaignManager
    {
        // ----------------------------------------------------------------
        // Battle Encounter & Tactical Bridge Integration
        // ----------------------------------------------------------------

        private BattleRetrySession _activeBattleRetrySession;

        public bool CanRetryActiveCampaignBattle =>
            _activeBattleRetrySession != null && _activeBattleRetrySession.IsRetryEligible && !_activeBattleRetrySession.IsCommitted;

        public void LaunchTacticalBattleForActiveEncounter()
        {
            if (Sim == null || BattleManager.Instance == null) return;

            CampaignBattleContext ctx = Sim.BuildActiveEncounterContext();
            if (ctx == null)
            {
                EncounterModal?.Hide();
                return;
            }

            int campaignYear = State != null ? State.year : 1;
            bool guidedQuests = State != null ? Sim.GuidedQuestsEnabled : GameSettingsStore.Current.guidedQuestsEnabled;
            _activeBattleRetrySession = BattleRetrySession.Create(ctx, campaignYear, guidedQuests || IsTutorialRun);
            CampaignBattleContext launchCtx = _activeBattleRetrySession.CreateFreshLaunchContext();

            Sim.SetPaused(true);
            CloseAllModals();
            EncounterModal?.Hide();
            MapRenderer?.ClearHoveredPathPreview();
            MapRenderer?.SetVisible(false);
            NotifyTutorialBattleLaunched();

            _activeTacticalBattleCtx = launchCtx;
            BattleManager.Instance.StartCampaignBattle(
                launchCtx,
                OnTacticalBattleFinished,
                _activeBattleRetrySession.IsRetryEligible,
                RetryPendingBattleFromSummary);
        }

        private void OnTacticalBattleFinished(CampaignBattleResult result)
        {
            CampaignBattleContext ctx = _activeBattleRetrySession != null
                ? _activeBattleRetrySession.CreateFreshLaunchContext()
                : _activeTacticalBattleCtx;

            MapRenderer?.SetVisible(true);

            if (State != null && ctx != null && result != null)
            {
                if (_activeBattleRetrySession != null && EncounterModal != null)
                {
                    _activeBattleRetrySession.SetPendingResult(result);
                    EncounterModal.ShowPostBattleResult(
                        ctx,
                        result,
                        showRetryButton: _activeBattleRetrySession.IsRetryEligible,
                        isPreCommitPending: true);
                    RefreshCampaignMapVisuals();
                    HudUI?.RefreshNow();
                    return;
                }

                if (_activeBattleRetrySession != null)
                {
                    _activeBattleRetrySession.SetPendingResult(result);
                    CommitPendingBattleResult();
                    return;
                }

                Sim?.ApplyLiveBattleResult(ctx, result);
                SaveAutosave();
            }

            _activeTacticalBattleCtx = null;
            RefreshCampaignMapVisuals();
            HudUI?.RefreshNow();
            if (FiefPanel != null && FiefPanel.IsOpen) FiefPanel.RefreshNow();
        }

        public void RetryPendingBattleFromSummary()
        {
            if (_activeBattleRetrySession == null || !_activeBattleRetrySession.IsRetryEligible || BattleManager.Instance == null)
                return;

            CampaignBattleContext freshCtx = _activeBattleRetrySession.DiscardAndPrepareRetry();
            if (freshCtx == null) return;

            Sim?.SetPaused(true);
            CloseAllModals();
            EncounterModal?.Hide();
            MapRenderer?.ClearHoveredPathPreview();
            MapRenderer?.SetVisible(false);

            _activeTacticalBattleCtx = freshCtx;
            BattleManager.Instance.StartCampaignBattle(
                freshCtx,
                OnTacticalBattleFinished,
                _activeBattleRetrySession.IsRetryEligible,
                RetryPendingBattleFromSummary);
        }

        public void CommitPendingBattleResult()
        {
            BattleRetrySession session = _activeBattleRetrySession;
            if (session == null)
            {
                EncounterModal?.Hide();
                return;
            }

            if (State != null && session.TryCommit(State, World, out CampaignBattleResult committed))
            {
                if (committed != null && committed.skillPointsAwarded > 0 && BattleManager.Instance != null)
                {
                    BattleManager.Instance.AwardDeferredCampaignSkillPoints(committed.playerWon);
                }

                SaveAutosave();
                if (committed != null)
                {
                    Color color = committed.playerWon ? ToastGreen : ToastRed;
                    string summary = !string.IsNullOrEmpty(committed.summaryText)
                        ? committed.summaryText
                        : (committed.playerWon ? "Victory on the field!" : "Warhost defeated.");
                    HudUI?.ShowToast(summary, color);
                }
            }

            _activeBattleRetrySession = null;
            _activeTacticalBattleCtx = null;
            EncounterModal?.Hide();

            RefreshCampaignMapVisuals();
            HudUI?.RefreshNow();
            if (FiefPanel != null && FiefPanel.IsOpen) FiefPanel.RefreshNow();
            NotifyTutorialBattleCommitted();
        }

        public void AutoResolveActiveEncounter()
        {
            if (Sim == null) return;

            CampaignBattleContext ctx = Sim.BuildActiveEncounterContext();
            if (ctx == null)
            {
                EncounterModal?.Hide();
                return;
            }

            SkillTreeStore skills = BattleManager.Instance != null ? BattleManager.Instance.Skills : null;
            CampaignBattleResult result = Sim.AutoResolveActiveEncounter(skills);
            LastAutoResolveResult = result;

            if (result != null)
            {
                EncounterModal?.ShowAutoResolveResult(ctx, result);
                SaveAutosave();
                HudUI?.ShowToast(result.playerWon ? "Auto-Resolve: Victory!" : "Auto-Resolve: Defeat.",
                    result.playerWon ? ToastGreen : ToastRed);
            }
            else
            {
                EncounterModal?.Hide();
            }

            RefreshCampaignMapVisuals();
            HudUI?.RefreshNow();
            if (FiefPanel != null && FiefPanel.IsOpen) FiefPanel.RefreshNow();
        }

        public void WithdrawActiveEncounter()
        {
            if (Sim == null) return;

            Sim.WithdrawFromActiveEncounter();
            EncounterModal?.Hide();
            NotifyStateChanged("Warhost withdrew to friendly territory.");
        }

        public void ChooseSmugglerOption(SmugglerChoice choice)
        {
            if (Sim == null) return;
            if (!Sim.ResolveSmugglerChoice(choice, out RoguePostBattleSummary summary, out string msg))
                return;

            if (choice == SmugglerChoice.AttackAndLoot)
            {
                CampaignBattleContext ctx = Sim.BuildActiveEncounterContext();
                if (ctx != null) EncounterModal?.ShowEncounter(ctx);
                HudUI?.ShowToast(msg, ToastRed);
            }
            else
            {
                EncounterModal?.ShowAutoResolveResult(null, new CampaignBattleResult
                {
                    encounterId = summary != null ? summary.encounterId : -1,
                    playerWon = !(summary != null && summary.smugglerScandalTriggered),
                    lootGold = summary != null ? summary.territoryRewardUncia : 0,
                    renownGained = summary != null ? summary.territoryRenownGain : 0f,
                    summaryText = msg
                });
                SaveAutosave();
                Color toastCol = (summary != null && summary.smugglerScandalTriggered) ? ToastRed : ToastGreen;
                HudUI?.ShowToast(msg, toastCol);
            }

            RefreshCampaignMapVisuals();
            HudUI?.RefreshNow();
        }

        public bool HireDefeatedDeserters(out string reason)
        {
            reason = null;
            if (Sim == null) { reason = "Simulation unavailable."; return false; }
            bool ok = Sim.HireDefeatedDeserters(out reason);
            if (ok)
            {
                SaveAutosave();
                HudUI?.ShowToast(reason, ToastGreen);
                RefreshCampaignMapVisuals();
                HudUI?.RefreshNow();
            }
            else if (!string.IsNullOrEmpty(reason))
            {
                HudUI?.ShowToast(reason, ToastRed);
            }
            return ok;
        }

        // ----------------------------------------------------------------
        // Modals, Skill Tree & UI Sync
        // ----------------------------------------------------------------

        public void OpenPoliticsModal(int tabIndex = 0)
        {
            if (State == null) return;
            DiplomacyUI?.Close();
            WarhostUI?.Close();
            EconomyUI?.Close();
            TreasuryUI?.Close();
            DynastyUI?.Close();
            QuestJournal?.Close();
            PoliticsUI?.Open(tabIndex);
            RecordQuestModalOpened("politics", tabIndex);
        }

        public void OpenDiplomacyModal(int tabIndex = 0, int focusKingdomId = -1)
        {
            if (State == null) return;
            PoliticsUI?.Close();
            WarhostUI?.Close();
            EconomyUI?.Close();
            TreasuryUI?.Close();
            DynastyUI?.Close();
            QuestJournal?.Close();
            DiplomacyUI?.Open(tabIndex, focusKingdomId);
        }

        public void OpenWarhostModal()
        {
            if (State == null) return;
            PoliticsUI?.Close();
            DiplomacyUI?.Close();
            EconomyUI?.Close();
            TreasuryUI?.Close();
            DynastyUI?.Close();
            QuestJournal?.Close();
            WarhostUI?.Open();
            RecordQuestModalOpened("warhost");
        }

        public void OpenEconomyModal(int tabIndex = 0, int focusFiefId = -1)
        {
            if (State == null) return;
            PoliticsUI?.Close();
            DiplomacyUI?.Close();
            WarhostUI?.Close();
            TreasuryUI?.Close();
            DynastyUI?.Close();
            QuestJournal?.Close();
            EconomyUI?.Open(tabIndex, focusFiefId);
            RecordQuestModalOpened("economy", tabIndex);
        }

        public void OpenTreasuryModal(int tabIndex = 0)
        {
            if (State == null) return;
            PoliticsUI?.Close();
            DiplomacyUI?.Close();
            WarhostUI?.Close();
            EconomyUI?.Close();
            DynastyUI?.Close();
            QuestJournal?.Close();
            TreasuryUI?.Open(tabIndex);
            RecordQuestModalOpened("treasury", tabIndex);
        }

        public void OpenDynastyModal(int tabIndex = 0)
        {
            if (State == null) return;
            PoliticsUI?.Close();
            DiplomacyUI?.Close();
            WarhostUI?.Close();
            EconomyUI?.Close();
            TreasuryUI?.Close();
            QuestJournal?.Close();
            DynastyUI?.Open(tabIndex);
        }

        public void OpenUniversitiesPanel(int focusUniId = -1)
        {
            if (State == null) return;
            PoliticsUI?.Close();
            DiplomacyUI?.Close();
            WarhostUI?.Close();
            EconomyUI?.Close();
            TreasuryUI?.Close();
            QuestJournal?.Close();
            DynastyUI?.OpenUniversitiesPanel(focusUniId);
            RecordQuestModalOpened("universities");
        }

        public void OpenSkillTreeFromCampaign()
        {
            Sim?.SetPaused(true);
            CloseAllModals();
            BattleManager.Instance?.OpenSkillTree(BattlePhase.CampaignMap);
        }

        public void OpenTournamentMiniGame(int tournamentId)
        {
            if (State == null) return;
            TournamentMiniGame?.OpenForTournament(tournamentId);
        }

        public void ChallengeRivalSuitor(int courtshipId, int rivalCharId)
        {
            if (Sim == null) return;
            if (!Sim.InitiateRivalSuitorDuel(courtshipId, rivalCharId, out string msg))
            {
                NotifyStateChanged(msg);
                return;
            }
            DynastyUI?.Close();
            NotifyStateChanged(msg);
        }

        public void ToggleGlossaryModal()
        {
            if (GlossaryUI == null) return;
            GlossaryUI.Toggle();
            if (GlossaryUI.IsOpen)
            {
                MarchPreviewPill?.Hide();
                TooltipUI?.HideImmediate();
            }
        }

        public void CloseAllModals()
        {
            if (PoliticsUI != null && PoliticsUI.IsOpen) PoliticsUI.Close();
            if (DiplomacyUI != null && DiplomacyUI.IsOpen) DiplomacyUI.Close();
            if (WarhostUI != null && WarhostUI.IsOpen) WarhostUI.Close();
            if (EconomyUI != null && EconomyUI.IsOpen) EconomyUI.Close();
            if (TreasuryUI != null && TreasuryUI.IsOpen) TreasuryUI.Close();
            if (DynastyUI != null && DynastyUI.IsOpen) DynastyUI.Close();
            if (TournamentMiniGame != null && TournamentMiniGame.IsOpen) TournamentMiniGame.Close();
            if (CharacterSheet != null && CharacterSheet.IsOpen) CharacterSheet.Close();
            if (QuestJournal != null && QuestJournal.IsOpen) QuestJournal.Close();
            if (GlossaryUI != null && GlossaryUI.IsOpen) GlossaryUI.Close();
            if (GrandStoryModal != null && GrandStoryModal.IsOpen) GrandStoryModal.Close();
            if (FiefPanel != null && FiefPanel.IsOpen) FiefPanel.Hide();
            if (AlertsUI != null && AlertsUI.IsOpen) AlertsUI.Close();
            MarchPreviewPill?.Hide();
            SelectedFiefId = -1;
            _mapRefreshNeeded = true;
        }

        public void OpenCharacterCreation(
            int kingdomId,
            int startingFiefId,
            string lordName,
            string houseName,
            string bannerHex)
        {
            CharacterCreation?.Open(kingdomId, startingFiefId, lordName, houseName, bannerHex);
        }

        public void OpenCharacterSheet(int lordId)
        {
            if (State == null || lordId <= 0) return;
            CharacterSheet?.OpenForLord(lordId);
        }

        public void ContinueAsSuccessorNoble()
        {
            if (State == null || Sim == null) return;
            LordState successor = CharacterSystem.ReplaceDeadPlayerWithSuccessor(State, World, Sim.Rng);
            if (successor != null)
            {
                Sim.SetPaused(true);
                Sim.PollGrandStoryNow();
                NotifyStateChanged($"{successor.name} of {successor.houseName} takes up the banner!");
                SaveAutosave();
            }
        }

        public void NotifyStateChanged(string toastMsg = null)
        {
            _mapRefreshNeeded = true;

            BattleManager bm = BattleManager.Instance;
            if (bm != null && bm.Phase == BattlePhase.CampaignSetup)
                RefreshSetupMapVisuals();
            else if (bm != null && bm.Phase == BattlePhase.CampaignMap)
                RefreshCampaignMapVisuals();

            HudUI?.RefreshNow();
            if (FiefPanel != null && FiefPanel.IsOpen) FiefPanel.RefreshNow();
            if (PoliticsUI != null && PoliticsUI.IsOpen) PoliticsUI.RefreshNow();
            if (DiplomacyUI != null && DiplomacyUI.IsOpen) DiplomacyUI.RefreshNow();
            if (WarhostUI != null && WarhostUI.IsOpen) WarhostUI.RefreshNow();
            if (EconomyUI != null && EconomyUI.IsOpen) EconomyUI.RefreshNow();
            if (TreasuryUI != null && TreasuryUI.IsOpen) TreasuryUI.RefreshNow();
            if (DynastyUI != null && DynastyUI.IsOpen) DynastyUI.RefreshNow();
            if (CharacterSheet != null && CharacterSheet.IsOpen) CharacterSheet.RefreshNow();
            RefreshQuestUI();

            if (!string.IsNullOrEmpty(toastMsg))
                HudUI?.ShowToast(toastMsg, ToastGold);
        }

        // ----------------------------------------------------------------
        // Event Handlers from CampaignSimulation & WorldMapCameraController
        // ----------------------------------------------------------------

        private void HandleSimStateChanged()
        {
            _mapRefreshNeeded = true;
            HudUI?.RefreshNow();
            if (FiefPanel != null && FiefPanel.IsOpen) FiefPanel.RefreshNow();
            if (PoliticsUI != null && PoliticsUI.IsOpen) PoliticsUI.RefreshNow();
            if (DiplomacyUI != null && DiplomacyUI.IsOpen) DiplomacyUI.RefreshNow();
            if (EconomyUI != null && EconomyUI.IsOpen) EconomyUI.RefreshNow();
            if (TreasuryUI != null && TreasuryUI.IsOpen) TreasuryUI.RefreshNow();
            if (WarhostUI != null && WarhostUI.IsOpen) WarhostUI.RefreshNow();
            if (DynastyUI != null && DynastyUI.IsOpen) DynastyUI.RefreshNow();
            if (CharacterSheet != null && CharacterSheet.IsOpen) CharacterSheet.RefreshNow();
            RefreshQuestUI();
        }

        private void HandlePlayerDiedNatural(LordState deadPlayer)
        {
            CloseAllModals();
            if (EncounterModal != null && EncounterModal.IsOpen) EncounterModal.Hide();
            LegacySummary?.OpenForDeadPlayer(deadPlayer);
        }

        private void HandleArmiesMoved()
        {
            _armyVisualRefreshNeeded = true;
        }

        private void HandleEncounterTriggered(PendingEncounter encounter)
        {
            if (Sim == null || encounter == null) return;
            CampaignBattleContext ctx = Sim.BuildActiveEncounterContext();
            if (ctx == null) return;

            CloseAllModals();
            EncounterModal?.ShowEncounter(ctx);
            RefreshCampaignMapVisuals();
            HudUI?.RefreshNow();
        }

        private readonly Queue<(string message, Color accent)> _queuedPopups = new Queue<(string message, Color accent)>();

        private bool IsBlockingOverlayActive =>
            (TournamentMiniGame != null && TournamentMiniGame.IsOpen) ||
            (EncounterModal != null && EncounterModal.IsOpen) ||
            (GrandStoryModal != null && GrandStoryModal.IsOpen);

        private void FlushQueuedPopupsIfReady()
        {
            TryOpenQueuedGrandStoryModal();
            if (IsBlockingOverlayActive || _queuedPopups.Count == 0 || HudUI == null) return;
            var next = _queuedPopups.Dequeue();
            HudUI.ShowToast(next.message, next.accent);
        }

        private void HandleUrgentNotification(string message, int focusFiefId)
        {
            if (string.IsNullOrEmpty(message)) return;
            Color accent = ToastGold;
            if (message.StartsWith("Poaching alert:", StringComparison.OrdinalIgnoreCase) ||
                message.Contains("EXPOSED") || message.Contains("Scandal"))
                accent = ToastRed;
            else if (message.Contains("Reward from"))
                accent = ToastGreen;
            else if (message.StartsWith("Breakthrough:", StringComparison.OrdinalIgnoreCase) ||
                     message.StartsWith("Great Work:", StringComparison.OrdinalIgnoreCase))
                accent = new Color(0.76f, 0.56f, 0.96f, 1f);

            if (GameSettingsStore.Current.pauseOnMajorPopups && IsMajorPopupMessage(message))
            {
                Sim?.SetPaused(true);
            }

            if (IsBlockingOverlayActive)
            {
                if (_queuedPopups.Count < 16)
                    _queuedPopups.Enqueue((message, accent));
                return;
            }
            HudUI?.ShowToast(message, accent);
        }

        private static bool IsMajorPopupMessage(string message)
        {
            if (string.IsNullOrEmpty(message)) return false;
            return message.StartsWith("Council Motion:", StringComparison.OrdinalIgnoreCase) ||
                   message.StartsWith("Clan Challenge:", StringComparison.OrdinalIgnoreCase) ||
                   message.StartsWith("Independence Declared!", StringComparison.OrdinalIgnoreCase) ||
                   message.StartsWith("Breakthrough:", StringComparison.OrdinalIgnoreCase) ||
                   message.StartsWith("Great Work:", StringComparison.OrdinalIgnoreCase) ||
                   message.StartsWith("Enemy forces occupied", StringComparison.OrdinalIgnoreCase) ||
                   message.StartsWith("Urgent Dispatch:", StringComparison.OrdinalIgnoreCase) ||
                   message.StartsWith("Grand Storyline:", StringComparison.OrdinalIgnoreCase) ||
                   message.StartsWith("Passing the Torch:", StringComparison.OrdinalIgnoreCase);
        }

        private void HandleFiefHovered(int fiefId)
        {
            HoveredFiefId = fiefId > 0 ? fiefId : -1;
            _mapRefreshNeeded = true;

            BattleManager bm = BattleManager.Instance;
            if (bm != null && bm.Phase == BattlePhase.CampaignMap && State != null)
            {
                if (TerrainGrid == null)
                    UpdateHoverPathPreview(fiefId);
                else if (fiefId <= 0)
                    MapRenderer?.ClearHoveredPathPreview();

                UpdateMarchPreviewPill(fiefId);
                HudUI?.RefreshNow();
            }
            else
            {
                MarchPreviewPill?.Hide();
            }
        }

        private void UpdateMarchPreviewPill(int fiefId)
        {
            if (MarchPreviewPill == null || State == null || World == null) return;

            bool blocked = fiefId <= 0 ||
                           IsBlockingOverlayActive ||
                           (GlossaryUI != null && GlossaryUI.IsOpen) ||
                           (PoliticsUI != null && PoliticsUI.IsOpen) ||
                           (DiplomacyUI != null && DiplomacyUI.IsOpen) ||
                           (WarhostUI != null && WarhostUI.IsOpen) ||
                           (EconomyUI != null && EconomyUI.IsOpen) ||
                           (TreasuryUI != null && TreasuryUI.IsOpen) ||
                           (DynastyUI != null && DynastyUI.IsOpen) ||
                           (QuestJournal != null && QuestJournal.IsOpen) ||
                           CaptivitySystem.IsPlayerImprisoned(State);

            if (blocked)
            {
                MarchPreviewPill.Hide();
                return;
            }

            LordState player = State.GetPlayerLord();
            if (player == null || player.army == null)
            {
                MarchPreviewPill.Hide();
                return;
            }

            MarchPreviewData preview = MarchPreviewCalculator.CalculateToFief(State, World, TerrainGrid, player, fiefId);
            MarchPreviewPill.ShowPreview(preview);
        }

        private void HandleFiefClicked(int fiefId)
        {
            BattleManager bm = BattleManager.Instance;
            if (bm == null) return;

            if (bm.Phase == BattlePhase.CampaignSetup)
            {
                if (fiefId > 0)
                {
                    SetupUI?.OnMapFiefClicked(fiefId);
                    RefreshSetupMapVisuals();
                }
                return;
            }

            if (bm.Phase == BattlePhase.CampaignMap)
            {
                if (TryHandleTutorialDoubleClick(fiefId))
                    return;
                SelectFief(fiefId, focusCamera: false);
            }
        }

        private void HandleWorldRightClicked(Vector2 worldPos, int fiefId, int clickedArmyLordId)
        {
            BattleManager bm = BattleManager.Instance;
            if (bm == null || bm.Phase != BattlePhase.CampaignMap) return;
            if (State == null) return;

            if (clickedArmyLordId <= 0 && MapRenderer != null &&
                MapRenderer.TryPickRogueAtWorldPos(State, worldPos, out int bandId, out int hideoutId, out _))
            {
                if (Sim != null && Sim.OrderPlayerInterceptRogue(bandId, hideoutId, out string msg))
                {
                    HudUI?.ShowToast(msg, ToastGold);
                    RefreshCampaignMapVisuals();
                    NotifyTutorialRogueIntercepted(bandId);
                }
                return;
            }

            OrderPlayerArmyToWorldPos(worldPos, fiefId, clickedArmyLordId);
        }

        private void HandleMouseWorldMoved(Vector2 worldPos)
        {
            if (TerrainGrid == null || MapRenderer == null || State == null || World == null)
                return;

            BattleManager bm = BattleManager.Instance;
            if (bm == null || bm.Phase != BattlePhase.CampaignMap)
                return;

            if ((PoliticsUI != null && PoliticsUI.IsOpen) ||
                (DiplomacyUI != null && DiplomacyUI.IsOpen) ||
                (WarhostUI != null && WarhostUI.IsOpen) ||
                (DynastyUI != null && DynastyUI.IsOpen) ||
                (EncounterModal != null && EncounterModal.IsOpen) ||
                CaptivitySystem.IsPlayerImprisoned(State))
            {
                MapRenderer.ClearHoveredPathPreview();
                return;
            }

            float now = Time.unscaledTime;
            if (now - _lastHoverPathTime < HoverPathThrottleSeconds &&
                (worldPos - _lastHoverPathPos).sqrMagnitude < 0.16f)
                return;

            _lastHoverPathTime = now;
            _lastHoverPathPos = worldPos;

            LordState player = State.GetPlayerLord();
            if (player == null || player.army == null)
            {
                MapRenderer.ClearHoveredPathPreview();
                return;
            }

            // Check if hovering an enemy army for pursuit preview
            int hoveredArmyId = MapRenderer.TryPickArmyAtWorldPos(State, worldPos);
            float targetX = worldPos.x;
            float targetY = worldPos.y;
            bool hostile = false;

            if (hoveredArmyId > 0)
            {
                LordState hoveredLord = State.GetLord(hoveredArmyId);
                if (hoveredLord != null && hoveredLord.army != null &&
                    DiplomacyTradeSystem.AreAtWar(State, player.kingdomId, hoveredLord.kingdomId))
                {
                    targetX = hoveredLord.army.worldX;
                    targetY = hoveredLord.army.worldY;
                    hostile = true;
                }
            }
            else
            {
                if (!TerrainGrid.SnapToNearestWalkableLand(worldPos.x, worldPos.y, out targetX, out targetY, 6))
                {
                    MapRenderer.ClearHoveredPathPreview();
                    return;
                }

                int provId = TerrainGrid.GetProvinceIdAtWorldPos(targetX, targetY);
                if (provId > 0)
                {
                    FiefState dest = State.GetFief(provId);
                    if (dest != null && DiplomacyTradeSystem.AreAtWar(State, player.kingdomId, dest.EffectiveControllerKingdomId))
                    {
                        hostile = true;
                        CongiaFiefDef fDef = World.GetFief(provId);
                        if (fDef != null)
                        {
                            float dx = targetX - fDef.worldX;
                            float dy = targetY - fDef.worldY;
                            if (dx * dx + dy * dy <= 9.0f)
                            {
                                targetX = fDef.worldX;
                                targetY = fDef.worldY;
                            }
                        }
                    }
                }
            }

            float startX = player.army.worldX;
            float startY = player.army.worldY;
            if ((targetX - startX) * (targetX - startX) + (targetY - startY) * (targetY - startY) < 0.25f)
            {
                MapRenderer.ClearHoveredPathPreview();
                return;
            }

            _hoverWaypointBuffer.Clear();
            if (TerrainGrid.TryFindSmoothPath(State, World, startX, startY, targetX, targetY, player.kingdomId, _hoverWaypointBuffer) &&
                _hoverWaypointBuffer.Count > 0)
            {
                MapRenderer.SetHoveredWorldPathPreview(_hoverWaypointBuffer, hostile);
            }
            else
            {
                MapRenderer.ClearHoveredPathPreview();
            }
        }

        private void HandlePauseToggleRequested()
        {
            if (EncounterModal != null && EncounterModal.IsOpen) return;
            Sim?.TogglePause();
        }

        private void HandleSpeedRequested(int requestedKey)
        {
            if (EncounterModal != null && EncounterModal.IsOpen) return;
            // Keys 1/2/3/4 -> SpeedLevel 1 (1x), 2 (2x), 3 (4x)
            int speedLevel = Mathf.Clamp(requestedKey, 1, 3);
            Sim?.SetSpeed(speedLevel);
        }

        private void UpdateHoverPathPreview(int hoveredFiefId)
        {
            if (MapRenderer == null || State == null || World == null) return;

            if (hoveredFiefId <= 0 || (PoliticsUI != null && PoliticsUI.IsOpen) ||
                (DiplomacyUI != null && DiplomacyUI.IsOpen) ||
                (WarhostUI != null && WarhostUI.IsOpen) ||
                (EncounterModal != null && EncounterModal.IsOpen))
            {
                MapRenderer.ClearHoveredPathPreview();
                return;
            }

            LordState player = State.GetPlayerLord();
            if (player == null || player.army == null || player.army.currentFiefId <= 0 ||
                player.army.currentFiefId == hoveredFiefId)
            {
                MapRenderer.ClearHoveredPathPreview();
                return;
            }

            List<int> path = CampaignArmySystem.FindPath(State, World, player.army.currentFiefId, hoveredFiefId, player.kingdomId);
            if (path == null || path.Count == 0)
            {
                MapRenderer.ClearHoveredPathPreview();
                return;
            }

            // Prepend current fief for visual continuity
            var fullPath = new List<int>(path.Count + 1) { player.army.currentFiefId };
            fullPath.AddRange(path);

            FiefState dest = State.GetFief(hoveredFiefId);
            bool hostile = dest != null && DiplomacyTradeSystem.AreAtWar(State, player.kingdomId, dest.EffectiveControllerKingdomId);
            MapRenderer.SetHoveredPathPreview(fullPath, hostile);
        }

        private void RefreshSetupMapVisuals()
        {
            if (MapRenderer == null) return;
            int previewKingdom = SetupUI != null ? SetupUI.PreviewKingdomId : -1;
            int startFief = SetupUI != null ? SetupUI.SelectedStartingFiefId : -1;
            MapRenderer.RefreshVisuals(null, MapMode.Political, startFief, HoveredFiefId, previewKingdom);
        }

        public void RefreshCampaignMapVisuals()
        {
            if (MapRenderer == null) return;
            MapRenderer.RefreshVisuals(State, ActiveMapMode, SelectedFiefId, HoveredFiefId, -1, ActiveView, SelectedEconomyGoodId);
        }
    }
}
