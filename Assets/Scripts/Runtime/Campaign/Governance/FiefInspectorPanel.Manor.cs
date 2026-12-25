using UnityEngine;
using UnityEngine.UI;

namespace WarGame.Campaign
{
    public partial class FiefInspectorPanel
    {
        private void BuildHouseManorCard(CampaignState state, FiefState fief, LordState player)
        {
            if (state?.dynasty == null || fief == null || player == null) return;
            if (fief.ownerLordId != player.id) return;

            HouseManorState manor = HouseCouncilAndManorEngine.GetOrCreateManor(state, player.id);
            if (manor == null) return;

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;
            bool isSeat = manor.seatFiefId == fief.fiefId;

            if (isSeat)
            {
                bool active = HouseCouncilAndManorEngine.IsManorActive(state, player.id, out string status);
                int cap = ManorAndCouncilCatalog.GetCouncilSeatCapacity(manor.councilRoomLevel);
                int seated = manor.councilMemberCharIds != null ? manor.councilMemberCharIds.Count : 0;
                string col = active ? "#8CD97A" : "#F05A4A";
                string upg = manor.hasActiveUpgrade
                    ? $"\n<color=#E8C257>Upgrading {ManorAndCouncilCatalog.GetWingName(manor.upgradingWing)} → Lv {manor.upgradeTargetLevel} ({manor.upgradeDaysRemaining}d left)</color>"
                    : "";

                RectTransform card = CreateSectionCard("HouseManorCard", manor.hasActiveUpgrade ? 98f : 84f);
                BloodlinesUIHelper.CreateText(card, "Hdr", "House Manor (House Seat)", 14,
                    TextAnchor.MiddleLeft, BloodlinesUIHelper.GoldAccent,
                    new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, -24f), new Vector2(-10f, -4f),
                    _bodyFont, FontStyle.Bold);

                string info = $"<color={col}>{status}</color>  •  Council: {seated}/{cap}\n" +
                              $"<size=11>CR Lv {manor.councilRoomLevel}  •  Lib Lv {manor.libraryLevel}  •  Banquet Lv {manor.banquetHallLevel}{upg}</size>";
                BloodlinesUIHelper.CreateText(card, "Body", info, 11, TextAnchor.UpperLeft,
                    BloodlinesUIHelper.MainWhite,
                    new Vector2(0f, 0f), new Vector2(0.68f, 1f), new Vector2(10f, 8f), new Vector2(-4f, -26f),
                    _bodyFont, FontStyle.Normal);

                BloodlinesUIHelper.CreateButton(card, "OpenManorBtn", "Manor &\nCouncil", 11, _bodyFont, b3, _white, active,
                    new Vector2(0.70f, 0.16f), new Vector2(0.97f, 0.72f), Vector2.zero, Vector2.zero,
                    () => _manager?.OpenDynastyModal((int)DynastyTab.ManorAndCouncil));
            }
            else if (!fief.IsOccupied)
            {
                bool underSiege = fief.siege != null && fief.siege.active;
                bool canAfford = !underSiege
                    && player.gold >= ManorAndCouncilCatalog.RelocateGoldCost
                    && player.influence >= ManorAndCouncilCatalog.RelocateInfluenceCost;

                RectTransform card = CreateSectionCard("RelocateManorCard", 64f);
                BloodlinesUIHelper.CreateText(card, "Body",
                    $"<b>Relocate House Seat</b>\n<size=10>Move your House Manor here ({ManorAndCouncilCatalog.RelocateGoldCost:0}u, {ManorAndCouncilCatalog.RelocateInfluenceCost:0} Inf). Preserves all wing levels.</size>",
                    11, TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                    new Vector2(0f, 0f), new Vector2(0.64f, 1f), new Vector2(10f, 4f), new Vector2(-4f, -4f),
                    _bodyFont, FontStyle.Normal);

                StyledButton rb = BloodlinesUIHelper.CreateButton(card, "RelocateSeatBtn", "Relocate Seat", 10, _bodyFont, b1, _white, canAfford,
                    new Vector2(0.66f, 0.20f), new Vector2(0.97f, 0.80f), Vector2.zero, Vector2.zero,
                    () =>
                    {
                        bool ok = HouseCouncilAndManorEngine.RelocateHouseSeat(state, player.id, fief.fiefId, out string msg);
                        _manager?.NotifyStateChanged(ok ? "House Seat relocated!" : msg);
                    });
                rb.button.interactable = canAfford;
            }
        }

        private static int HashManorState(CampaignState state, LordState player, int h)
        {
            if (player != null && state?.dynasty != null)
            {
                HouseManorState manor = state.dynasty.GetManor(player.id);
                if (manor != null)
                {
                    h = h * 31 + manor.seatFiefId;
                    h = h * 31 + manor.councilRoomLevel * 13 + manor.libraryLevel * 7 + manor.banquetHallLevel;
                    h = h * 31 + (manor.hasActiveUpgrade ? 1 : 0);
                    h = h * 31 + manor.upgradeDaysRemaining;
                    h = h * 31 + (manor.councilMemberCharIds != null ? manor.councilMemberCharIds.Count : 0);
                }
                h = h * 31 + (player.gold >= ManorAndCouncilCatalog.RelocateGoldCost ? 1 : 0);
                h = h * 31 + (player.influence >= ManorAndCouncilCatalog.RelocateInfluenceCost ? 1 : 0);
            }
            return h;
        }
    }
}
