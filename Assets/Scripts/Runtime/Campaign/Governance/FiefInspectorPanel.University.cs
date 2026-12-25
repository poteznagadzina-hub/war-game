using UnityEngine;
using UnityEngine.UI;

namespace WarGame.Campaign
{
    public partial class FiefInspectorPanel
    {
        private void BuildLocalOrFoundUniversityCard(CampaignState state, CongiaWorldBlueprint world, FiefState fief, LordState player)
        {
            if (state?.dynasty == null || fief == null) return;
            UniversityPatronageEngine.EnsureInitialized(state);

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;
            UniversityState uni = state.dynasty.GetUniversityAtFief(fief.fiefId);

            if (uni != null)
            {
                float q = UniversityPatronageEngine.ComputeQualityScore(state, uni);
                float ceil = UniversityPatronageEngine.ComputeQualityCeiling(state, uni);
                int stake = player != null ? UniversityPatronageEngine.GetStakePercent(uni, player.id) : 0;
                bool ctrl = player != null && UniversityPatronageEngine.HasControllingStake(uni, player.id);
                string ownTag = uni.kind == UniversityKind.PlayerFounded ? "<color=#8CD97A>Player-Founded</color>"
                    : (ctrl ? $"<color=#E8C257>Stake {stake}% (Control)</color>" : (stake > 0 ? $"<color=#72B8F0>Stake {stake}%</color>" : "Foreign/Crown Owned"));
                int ev = uni.CountUnresolvedEvents();
                string evStr = ev > 0 ? $"  •  <color=#F05A4A>{ev} Event(s)!</color>" : "";

                RectTransform card = CreateSectionCard("UniversityInspectorCard", 94f);
                BloodlinesUIHelper.CreateText(card, "Hdr", uni.name, 14, TextAnchor.MiddleLeft, BloodlinesUIHelper.GoldAccent,
                    new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, -24f), new Vector2(-10f, -4f), _bodyFont, FontStyle.Bold);

                string info = $"<b>Tier {uni.prestigeTier}/5</b>  •  Quality {q:0.#}/{ceil:0}  •  {ownTag}\n" +
                              $"<size=11>Active Grants: {uni.activeGrants.Count}  •  Great Works: {uni.greatWorks.Count}{evStr}</size>";
                BloodlinesUIHelper.CreateText(card, "Body", info, 11, TextAnchor.UpperLeft, BloodlinesUIHelper.MainWhite,
                    new Vector2(0f, 0f), new Vector2(0.68f, 1f), new Vector2(10f, 8f), new Vector2(-4f, -26f), _bodyFont, FontStyle.Normal);

                int uid = uni.universityId;
                BloodlinesUIHelper.CreateButton(card, "ManageUniBtn", "Manage\nUniversity", 11, _bodyFont, b3, _white, true,
                    new Vector2(0.70f, 0.16f), new Vector2(0.97f, 0.72f), Vector2.zero, Vector2.zero,
                    () => _manager?.OpenUniversitiesPanel(uid));
                return;
            }

            if (player == null || fief.ownerLordId != player.id || fief.IsOccupied) return;
            if (UniversityPatronageEngine.GetFoundedUniversity(state, player.id) != null) return;

            UniversityPatronageEngine.PreviewFoundUniversity(state, world, player.id, fief.fiefId,
                out float gCost, out float cReq, out float lReq, out float cAvail, out float lAvail, out float upkeep, out bool canFound, out string reason);

            RectTransform fCard = CreateSectionCard("FoundUniversityCard", 82f);
            BloodlinesUIHelper.CreateText(fCard, "Hdr", "Found House University (Endgame Seat)", 13, TextAnchor.MiddleLeft, BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, -22f), new Vector2(-10f, -4f), _bodyFont, FontStyle.Bold);
            string body = $"<size=10>Cost: {gCost:0}u • Const. {cAvail:0.#}/{cReq:0} • Lux. {lAvail:0.#}/{lReq:0} • Upkeep {upkeep:0}u/d\n" +
                          $"<color={(canFound ? "#8CD97A" : "#E08060")}>{reason}</color></size>";
            BloodlinesUIHelper.CreateText(fCard, "Body", body, 10, TextAnchor.UpperLeft, BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 0f), new Vector2(0.68f, 1f), new Vector2(10f, 6f), new Vector2(-4f, -24f), _bodyFont, FontStyle.Normal);

            StyledButton fb = BloodlinesUIHelper.CreateButton(fCard, "FoundUniBtn", "Found\nUniversity", 10, _bodyFont, b3, _white, canFound,
                new Vector2(0.70f, 0.16f), new Vector2(0.97f, 0.78f), Vector2.zero, Vector2.zero,
                () =>
                {
                    bool ok = UniversityPatronageEngine.FoundUniversity(state, world, player.id, fief.fiefId, null, out UniversityState created, out string msg);
                    _manager?.NotifyStateChanged(msg);
                    if (ok && created != null) _manager?.OpenUniversitiesPanel(created.universityId);
                });
            fb.button.interactable = canFound;
        }

        private static int HashUniversityState(CampaignState state, FiefState fief, LordState player, int h)
        {
            if (state?.dynasty == null || fief == null) return h;
            UniversityState uni = state.dynasty.GetUniversityAtFief(fief.fiefId);
            if (uni != null)
            {
                h = h * 31 + uni.universityId;
                h = h * 31 + uni.prestigeTier;
                h = h * 31 + (uni.activeGrants != null ? uni.activeGrants.Count : 0);
                h = h * 31 + (uni.greatWorks != null ? uni.greatWorks.Count : 0);
                h = h * 31 + uni.CountUnresolvedEvents();
                if (player != null) h = h * 31 + UniversityPatronageEngine.GetStakePercent(uni, player.id);
            }
            else if (player != null)
            {
                h = h * 31 + (UniversityPatronageEngine.GetFoundedUniversity(state, player.id) != null ? 1 : 0);
            }
            return h;
        }
    }
}
