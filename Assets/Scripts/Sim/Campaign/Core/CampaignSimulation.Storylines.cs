using System;

namespace WarGame.Campaign
{
    public partial class CampaignSimulation
    {
        public event Action<GrandStoryEvent> OnGrandStoryEventQueued;

        public GrandStoryState GetGrandStoryState()
        {
            return State != null ? GrandStoryEngine.EnsureInitialized(State, World) : null;
        }

        public GrandStoryEvent GetNextPendingGrandStoryEvent()
        {
            if (State == null || !GrandStoryEngine.IsEnabled(State)) return null;
            if (!GrandStoryStateRegistry.TryGet(State, out GrandStoryState story) || story == null || !story.isRevealed)
                return null;
            return story.GetNextPendingEvent();
        }

        public int GetPendingGrandStoryCount()
        {
            return GrandStoryEngine.GetPendingCount(State);
        }

        public bool ResolveGrandStoryChoice(int eventId, int choiceIndex, out string summary)
        {
            summary = null;
            if (State == null)
            {
                summary = "No active campaign.";
                return false;
            }
            bool ok = GrandStoryEngine.ResolveChoice(State, World, eventId, choiceIndex, out summary);
            if (ok)
                OnStateChanged?.Invoke();
            return ok;
        }

        public void PollGrandStoryNow()
        {
            if (State == null) return;
            GrandStoryState story = GrandStoryEngine.EnsureInitialized(State, World);
            if (GrandStoryEngine.CheckSuccessionHandoff(State, World, story, EmitGrandStoryEventQueued, EmitGrandStoryNotification))
                OnStateChanged?.Invoke();
        }

        private void InitGrandStoryForNewCampaign()
        {
            if (State == null) return;
            GrandStoryEngine.InitializeForNewCampaign(State, World);
        }

        private void EnsureGrandStoryOnLoad()
        {
            if (State == null) return;
            GrandStoryEngine.EnsureInitialized(State, World);
        }

        private void TickGrandStoryDaily()
        {
            if (State == null) return;
            GrandStoryEngine.DailyTick(State, World, Rng, EmitGrandStoryEventQueued, EmitGrandStoryNotification);
        }

        private void EmitGrandStoryEventQueued(GrandStoryEvent ev)
        {
            if (ev == null) return;
            OnGrandStoryEventQueued?.Invoke(ev);
        }

        private void EmitGrandStoryNotification(string message, int focusFiefId)
        {
            if (string.IsNullOrEmpty(message)) return;
            OnUrgentNotification?.Invoke(message, focusFiefId);
        }
    }
}
