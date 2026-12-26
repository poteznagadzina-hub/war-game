using System;

namespace WarGame.Campaign
{
    public partial class CampaignSimulation
    {
        public bool GuidedQuestsEnabled
        {
            get => State != null && QuestEngine.IsGuidedQuestsEnabled(State);
        }

        public event Action<string, int> OnQuestNotification;

        public void PollQuestsNow()
        {
            if (State == null) return;
            if (QuestEngine.PollAndEvaluate(State, World, EmitQuestNotification))
                OnStateChanged?.Invoke();
        }

        private void InitQuestsForNewCampaign(bool guidedQuestsEnabled)
        {
            QuestEngine.InitializeForNewCampaign(State, guidedQuestsEnabled);
            if (guidedQuestsEnabled)
                QuestEngine.PollAndEvaluate(State, World, EmitQuestNotification);
        }

        private void EnsureQuestsOnLoad()
        {
            QuestEngine.EnsureInitialized(State, World);
            if (QuestEngine.IsGuidedQuestsEnabled(State))
                QuestEngine.PollAndEvaluate(State, World, EmitQuestNotification);
        }

        private void PollQuestsDaily()
        {
            QuestEngine.PollAndEvaluate(State, World, EmitQuestNotification);
        }

        private void EmitQuestNotification(string message, int focusFiefId)
        {
            OnQuestNotification?.Invoke(message, focusFiefId);
            OnUrgentNotification?.Invoke(message, focusFiefId);
        }
    }
}
