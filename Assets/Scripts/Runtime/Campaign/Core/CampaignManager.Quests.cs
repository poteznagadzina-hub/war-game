using UnityEngine;

namespace WarGame.Campaign
{
    public partial class CampaignManager
    {
        public QuestTrackerHUD QuestTracker { get; private set; }
        public QuestJournalUI QuestJournal { get; private set; }
        public bool GuidedQuestsEnabledForNewCampaign { get; set; } = true;

        private void InitializeQuestUI(Transform canvasRoot, BloodlinesUITheme theme)
        {
            QuestTracker = gameObject.AddComponent<QuestTrackerHUD>();
            QuestTracker.Initialize(canvasRoot, theme, this);

            QuestJournal = gameObject.AddComponent<QuestJournalUI>();
            QuestJournal.Initialize(canvasRoot, theme, this);
        }

        public void ToggleQuestJournal()
        {
            if (State == null || QuestJournal == null) return;
            if (QuestJournal.IsOpen)
            {
                QuestJournal.Close();
                return;
            }
            CloseAllModals();
            QuestJournal.Open(QuestStatus.Active);
        }

        public void RefreshQuestUI()
        {
            QuestTracker?.RefreshNow();
            if (QuestJournal != null && QuestJournal.IsOpen)
                QuestJournal.RefreshNow();
        }

        private void HandleQuestHotkeyInput()
        {
            if (CampaignInputGuard.IsTypingInInputField()) return;
            if (EncounterModal != null && EncounterModal.IsOpen) return;
            if (TournamentMiniGame != null && TournamentMiniGame.IsOpen) return;

            if (Input.GetKeyDown(KeyCode.J))
            {
                ToggleQuestJournal();
            }
            else if (Input.GetKeyDown(KeyCode.L))
            {
                if (EconomyUI != null && EconomyUI.IsOpen)
                    EconomyUI.Close();
                else
                    OpenEconomyModal(0);
            }
        }

        private void RecordQuestMapView(CampaignMapView view)
        {
            if (State == null) return;
            QuestEngine.RecordMapViewSwitched(State, view);
            Sim?.PollQuestsNow();
            RefreshQuestUI();
        }

        private void RecordQuestModalOpened(string modalKey, int tabIndex = 0)
        {
            if (State == null) return;
            switch (modalKey)
            {
                case "warhost":
                    QuestEngine.RecordWarhostSupplyInspected(State);
                    break;
                case "economy":
                    QuestEngine.RecordMarketInspected(State);
                    break;
                case "treasury":
                    QuestEngine.RecordFiscalOrLoansInspected(State);
                    break;
                case "politics":
                    if (tabIndex == 2) QuestEngine.RecordFactionsInspected(State);
                    break;
                case "universities":
                    QuestEngine.RecordUniversityInspected(State);
                    break;
            }
            Sim?.PollQuestsNow();
            RefreshQuestUI();
        }
    }
}
