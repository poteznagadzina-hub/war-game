using UnityEngine;

namespace WarGame.Campaign
{
    public partial class EconomyLedgerUI
    {
        private void BuildCaravansTab(CampaignState state, CongiaWorldBlueprint world, EconomyState econ, LordState player)
        {
            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;

            int active = 0;
            for (int i = 0; i < econ.caravans.Count; i++)
                if (econ.caravans[i] != null && econ.caravans[i].state == CaravanState.InTransit) active++;

            RectTransform info = AddRowBox(34f, new Color(0.11f, 0.11f, 0.11f, 0.90f));
            BloodlinesUIHelper.CreateText(info, "Info",
                $"Active trade caravans & merchant ships across Congia: {active}  (Raid hostile caravans for gold & cargo, or escort your own!)",
                13, TextAnchor.MiddleLeft, BloodlinesUIHelper.GoldAccent,
                Vector2.zero, Vector2.one, new Vector2(14f, 0f), new Vector2(-14f, 0f), _bodyFont, FontStyle.Bold);

            if (active == 0)
            {
                RectTransform empty = AddRowBox(42f, new Color(0.10f, 0.10f, 0.10f, 0.7f));
                BloodlinesUIHelper.CreateText(empty, "Empty", "No merchant caravans currently in transit. Advance a day to spawn shipments.",
                    13, TextAnchor.MiddleCenter, BloodlinesUIHelper.MutedGrey, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, _bodyFont, FontStyle.Italic);
                return;
            }

            int shown = 0;
            for (int i = 0; i < econ.caravans.Count; i++)
            {
                TradeCaravan c = econ.caravans[i];
                if (c == null || c.state != CaravanState.InTransit) continue;
                CongiaGoodDef gd = world.GetGood(c.goodId);
                CongiaFiefDef orig = world.GetFief(c.originFiefId);
                CongiaFiefDef dest = world.GetFief(c.destFiefId);
                KingdomState ok = state.GetKingdom(c.ownerKingdomId);
                bool isMine = player != null && c.ownerLordId == player.id;
                bool isEnemy = player != null && ok != null && state.GetKingdom(player.kingdomId)?.GetStance(ok.id) == DiplomaticStance.War;

                Color bg = isMine ? new Color(0.10f, 0.16f, 0.10f, 0.90f) :
                           (isEnemy ? new Color(0.18f, 0.09f, 0.09f, 0.90f) :
                           ((shown % 2 == 0) ? new Color(0.10f, 0.10f, 0.10f, 0.85f) : new Color(0.13f, 0.12f, 0.11f, 0.85f)));
                RectTransform row = AddRowBox(44f, bg);

                string tag = c.isSea ? "SHIP" : "CARAVAN";
                string ownerTag = isMine ? "YOURS" : (ok != null ? ok.name : "Neutral");
                string escTag = c.escortPower >= 2.2f ? " [ESCORTED]" : "";
                string txt = $"[{tag}] {ownerTag}{escTag}  —  {c.quantity:0.#}x {(gd != null ? gd.name : $"#{c.goodId}")} (Val ~{c.purchaseValue:0} uncia)\n" +
                             $"{(orig != null ? orig.DisplayName : "?")} -> {(dest != null ? dest.DisplayName : "?")}   Progress: {c.progress * 100f:0}%   Risk: {c.riskLevel * 100f:0}%";
                BloodlinesUIHelper.CreateText(row, "CarTxt", txt, 12, TextAnchor.MiddleLeft,
                    isMine ? GoodGreen : (isEnemy ? WarnAmber : BloodlinesUIHelper.MainWhite),
                    Vector2.zero, Vector2.one, new Vector2(12f, 2f), new Vector2(-212f, -2f), _bodyFont, FontStyle.Normal);

                int cid = c.caravanId;
                if (isMine)
                {
                    BloodlinesUIHelper.CreateButton(row, $"Esc{cid}", c.escortPower >= 2.2f ? "Dismiss Guard" : "Escort (25)",
                        11, _bodyFont, b1, _white, c.escortPower >= 2.2f,
                        new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-202f, 6f), new Vector2(-84f, -6f),
                        () =>
                        {
                            string r;
                            if (CaravanSystem.ToggleEscortCaravan(state, player.id, cid, out r))
                                SetFeedback("Updated caravan escort.", GoodGreen);
                            else SetFeedback(r ?? "Failed.", BadRed);
                            RefreshNow();
                        });
                }
                else if (player != null)
                {
                    BloodlinesUIHelper.CreateButton(row, $"Raid{cid}", isEnemy ? "Raid (War)" : "Raid (-Rel)",
                        11, _bodyFont, b3, _white, isEnemy,
                        new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-202f, 6f), new Vector2(-84f, -6f),
                        () =>
                        {
                            float gold, qty; string r;
                            if (CaravanSystem.RaidCaravan(state, world, player.id, cid, out gold, out qty, out r))
                            {
                                SetFeedback($"Seized {gold:0} uncia and {qty:0.#} cargo!", GoodGreen);
                                _manager?.NotifyStateChanged();
                            }
                            else SetFeedback(r ?? "Raid failed.", BadRed);
                            RefreshNow();
                        });
                }

                float wx = c.worldX, wy = c.worldY;
                BloodlinesUIHelper.CreateButton(row, $"Loc{cid}", "Focus", 11, _bodyFont, b1, _white, false,
                    new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-78f, 6f), new Vector2(-8f, -6f),
                    () => { _manager?.MapCamera?.FocusOnWorldPos(new Vector2(wx, wy), 14f); Close(); });

                shown++;
            }
        }
    }
}
