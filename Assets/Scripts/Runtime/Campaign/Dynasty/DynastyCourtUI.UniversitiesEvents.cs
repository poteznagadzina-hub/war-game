using UnityEngine;
using UnityEngine.UI;

namespace WarGame.Campaign
{
    public partial class DynastyCourtUI
    {
        private void BuildPendingUniversityEventsSection(
            CampaignState state,
            LordState player,
            UniversityState uni,
            RectTransform content)
        {
            if (uni?.pendingEvents == null || uni.pendingEvents.Count == 0) return;

            bool anyUnresolved = false;
            for (int i = 0; i < uni.pendingEvents.Count; i++)
            {
                if (uni.pendingEvents[i] != null && !uni.pendingEvents[i].resolved)
                {
                    anyUnresolved = true;
                    break;
                }
            }
            if (!anyUnresolved) return;

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;
            AddSectionHeader(content, "Academic Dispatches & Events");

            for (int i = uni.pendingEvents.Count - 1; i >= 0; i--)
            {
                UniversityPendingEvent ev = uni.pendingEvents[i];
                if (ev == null || ev.resolved) continue;
                int evId = ev.eventId;

                Color bg = ev.kind == UniversityEventKind.ScholarPoaching ? new Color(0.22f, 0.11f, 0.10f, 0.95f)
                    : (ev.kind == UniversityEventKind.Breakthrough || ev.kind == UniversityEventKind.GreatWorkArchived
                        ? new Color(0.14f, 0.11f, 0.20f, 0.95f)
                        : new Color(0.18f, 0.13f, 0.10f, 0.95f));

                RectTransform card = CreateBox(content, $"UniEv_{evId}", 60f, bg);
                BloodlinesUIHelper.CreateText(card, "Txt",
                    $"<b>{ev.headline}</b>\n<size=10>{ev.details}</size>",
                    10, TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                    new Vector2(0f, 0f), new Vector2(0.66f, 1f), new Vector2(10f, 3f), new Vector2(-4f, -3f), _bodyFont, FontStyle.Normal);

                if (ev.kind == UniversityEventKind.ScholarPoaching)
                {
                    BloodlinesUIHelper.CreateButton(card, "Retain", $"Pay {ev.retentionCost:0}u", 9, _bodyFont, b3, _white, player.gold >= ev.retentionCost,
                        new Vector2(0.68f, 0.18f), new Vector2(0.83f, 0.82f), Vector2.zero, Vector2.zero,
                        () => { UniversityPatronageEngine.ResolvePendingEvent(state, player.id, uni.universityId, evId, true, out string msg); SetFeedback(msg); });
                    BloodlinesUIHelper.CreateButton(card, "Lose", "Let Go", 9, _bodyFont, b1, _white, true,
                        new Vector2(0.84f, 0.18f), new Vector2(0.98f, 0.82f), Vector2.zero, Vector2.zero,
                        () => { UniversityPatronageEngine.ResolvePendingEvent(state, player.id, uni.universityId, evId, false, out string msg); SetFeedback(msg); });
                }
                else
                {
                    BloodlinesUIHelper.CreateButton(card, "Ack", "Dismiss", 9, _bodyFont, b1, _white, true,
                        new Vector2(0.76f, 0.20f), new Vector2(0.98f, 0.80f), Vector2.zero, Vector2.zero,
                        () => { UniversityPatronageEngine.ResolvePendingEvent(state, player.id, uni.universityId, evId, true, out string msg); SetFeedback(msg); });
                }
            }
        }
    }
}
