using UnityEngine;

namespace WarGame.Campaign
{
    public partial class CampaignManager
    {
        public GrandStoryEventModalUI GrandStoryModal { get; private set; }

        private int _pendingAutoOpenStoryEventId = -1;

        private void InitializeGrandStoryUI(Transform canvasRoot, BloodlinesUITheme theme)
        {
            GrandStoryModal = gameObject.AddComponent<GrandStoryEventModalUI>();
            GrandStoryModal.Initialize(canvasRoot, theme, this);
        }

        private void HandleGrandStoryEventQueued(GrandStoryEvent ev)
        {
            if (ev == null) return;

            if (ev.IsMajor)
            {
                if (GameSettingsStore.Current.pauseOnMajorPopups)
                    Sim?.SetPaused(true);

                _pendingAutoOpenStoryEventId = ev.eventId;
                TryOpenQueuedGrandStoryModal();
            }

            HudUI?.RefreshNow();
            if (QuestJournal != null && QuestJournal.IsOpen)
                QuestJournal.RefreshNow();
        }

        private void TryOpenQueuedGrandStoryModal()
        {
            if (_pendingAutoOpenStoryEventId <= 0 || Sim == null || GrandStoryModal == null) return;
            if (GrandStoryModal.IsOpen) return;
            if (OptionsMenuUI.IsOpen ||
                (GlossaryUI != null && GlossaryUI.IsOpen) ||
                (EncounterModal != null && EncounterModal.IsOpen) ||
                (TournamentMiniGame != null && TournamentMiniGame.IsOpen) ||
                (LegacySummary != null && LegacySummary.IsOpen) ||
                (HudUI != null && (HudUI.IsPauseMenuOpen || HudUI.IsSaveModalOpen)))
            {
                return;
            }

            GrandStoryEvent ev = Sim.GetNextPendingGrandStoryEvent();
            if (ev == null)
            {
                _pendingAutoOpenStoryEventId = -1;
                return;
            }

            _pendingAutoOpenStoryEventId = -1;
            CloseAllModals();
            GrandStoryModal.Open(ev);
        }

        public void OpenPendingGrandStory()
        {
            if (Sim == null || GrandStoryModal == null) return;
            GrandStoryEvent ev = Sim.GetNextPendingGrandStoryEvent();
            if (ev == null) return;

            if (ev.IsMajor && GameSettingsStore.Current.pauseOnMajorPopups)
                Sim.SetPaused(true);

            CloseAllModals();
            GrandStoryModal.Open(ev);
        }

        public void ResolveGrandStoryChoice(int eventId, int choiceIndex)
        {
            if (Sim == null) return;
            if (!Sim.ResolveGrandStoryChoice(eventId, choiceIndex, out string summary))
            {
                if (!string.IsNullOrEmpty(summary))
                    HudUI?.ShowToast(summary, ToastRed);
                return;
            }

            GrandStoryModal?.Close();
            SaveAutosave();

            if (!string.IsNullOrEmpty(summary))
                HudUI?.ShowToast(summary, ToastGold);

            // If another urgent decision (e.g., Succession Handoff) waits behind this one, surface it cleanly
            GrandStoryEvent next = Sim.GetNextPendingGrandStoryEvent();
            if (next != null && next.IsMajor)
                GrandStoryModal?.Open(next);

            RefreshCampaignMapVisuals();
            HudUI?.RefreshNow();
            if (QuestJournal != null && QuestJournal.IsOpen)
                QuestJournal.RefreshNow();
        }
    }
}
