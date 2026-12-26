using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace WarGame.Campaign
{
    public partial class DynastyCourtUI
    {
        private void BuildPrisonersTab(CampaignState state, RectTransform root)
        {
            BloodlinesUIHelper.CreateScrollView(root, "PrisonersScroll", 8f,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, out RectTransform content);

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;
            LordState player = state.GetPlayerLord();
            if (player == null)
            {
                AddSimpleLine(content, "No player house available.", 26f);
                return;
            }

            DynastyCharacter pHead = state.dynasty.GetHouseHead(player.id);
            int capacity = CaptivitySystem.GetPrisonerCapacity(state, player.id);
            int heldCount = CaptivitySystem.GetPrisonerCountHeldByHouse(state, player.id);

            // 1. Player Captivity & Regency Status Banner
            CaptivityRecord playerCap = pHead != null ? CaptivitySystem.GetActiveCaptivityForChar(state, pHead.charId) : null;
            if (playerCap != null)
            {
                LordState captor = state.GetLord(playerCap.captorHouseLordId);
                float ransomCost = CaptivitySystem.ComputeRansomPrice(state, pHead);
                AddSectionHeader(content, "IMPRISONED — REGENCY ACTIVE");
                RectTransform pCard = CreateBox(content, "PlayerCaptiveCard", 92f, new Color(0.28f, 0.08f, 0.08f, 0.96f));
                BloodlinesUIHelper.CreateText(pCard, "Info",
                    $"<b>Held by:</b> {(captor != null ? captor.name : "Rival Lord")}  •  <b>Custody:</b> {playerCap.custodyMode}  •  <b>Health:</b> {playerCap.health:0}%\n" +
                    $"<size=11>House Council rules under Regency while you are captive. Ransom price: <color=#E8C257>{ransomCost:0}u</color> (Your gold: {player.gold:0}u)</size>",
                    12, TextAnchor.UpperLeft, BloodlinesUIHelper.MainWhite,
                    new Vector2(0f, 0.45f), new Vector2(1f, 1f), new Vector2(10f, 0f), new Vector2(-10f, -6f), _bodyFont, FontStyle.Normal);

                StyledButton paySelfBtn = BloodlinesUIHelper.CreateButton(pCard, "PayRansomBtn", $"Pay Ransom ({ransomCost:0}u)", 10, _bodyFont, b3, _white, true,
                    new Vector2(0.01f, 0.08f), new Vector2(0.32f, 0.42f), Vector2.zero, Vector2.zero,
                    () => { CaptivitySystem.PayRansom(state, pHead.charId, allowLoan: player.gold < ransomCost, out string msg); SetFeedback(msg); });
                TooltipTrigger.AttachDynamic(paySelfBtn.button.gameObject, () => MathBreakdownBuilder.BuildRansomPreview(state, pHead.charId, playerPays: true));

                BloodlinesUIHelper.CreateButton(pCard, "EscapeBtn", "Attempt Escape (Intrigue)", 10, _bodyFont, b1, _white, false,
                    new Vector2(0.34f, 0.08f), new Vector2(0.66f, 0.42f), Vector2.zero, Vector2.zero,
                    () => { CaptivitySystem.AttemptEscape(state, pHead.charId, _manager.Sim?.Rng, out _, out string msg); SetFeedback(msg); });

                BloodlinesUIHelper.CreateButton(pCard, "DefyBtn", "Defy Captor (Risk Death)", 10, _bodyFont, b3, _white, false,
                    new Vector2(0.68f, 0.08f), new Vector2(0.99f, 0.42f), Vector2.zero, Vector2.zero,
                    () => { CaptivitySystem.DefyCaptor(state, pHead.charId, _manager.Sim?.Rng, out _, out string msg); SetFeedback(msg); });
            }

            // 2. Held Prisoners & Truce Hostage Wards
            AddSectionHeader(content, $"Prisoners & Hostages Held ({heldCount}/{capacity} Capacity — 5 + Fort Lv)");
            List<CaptivityRecord> held = CaptivitySystem.GetPrisonersHeldByHouse(state, player.id);
            if (held.Count == 0)
            {
                AddSimpleLine(content, "Your dungeons and guest quarters are currently empty.", 26f);
            }
            else
            {
                for (int i = 0; i < held.Count; i++)
                {
                    CaptivityRecord rec = held[i];
                    DynastyCharacter ch = state.dynasty.GetCharacter(rec.captiveCharId);
                    if (ch == null) continue;
                    int cid = ch.charId;
                    bool isHon = rec.custodyMode == PrisonerCustodyMode.HonorableCustody;
                    string wardTag = rec.isHostageWard ? " <color=#7EC4F2>[Truce Ward]</color>" : "";
                    RansomOfferEvaluation eval = CaptivitySystem.BuildRansomOptions(state, cid);

                    float rowH = (!eval.canPayFullGold && eval.counterOffers.Count > 0 && !rec.isHostageWard) ? 88f : 62f;
                    RectTransform row = CreateBox(content, $"Held_{cid}", rowH, new Color(0.12f, 0.10f, 0.10f, 0.94f));
                    BloodlinesUIHelper.CreateText(row, "Info",
                        $"<b>{ch.FullName}</b>{wardTag}  •  <color={(rec.health >= 50f ? "#8CD97A" : "#F05A4A")}>HP {rec.health:0}%</color>  •  {rec.custodyMode}\n" +
                        $"<size=10>Captured: {rec.capturedLocationName}  •  Ransom: <color=#E8C257>{eval.fullRansomCost:0}u</color> {(eval.canPayFullGold ? "(Affordable)" : "(Broke AI — Counter-Offers)")}</size>",
                        11, TextAnchor.UpperLeft, BloodlinesUIHelper.MainWhite,
                        new Vector2(0f, rowH > 70f ? 0.56f : 0.44f), new Vector2(1f, 1f), new Vector2(10f, 0f), new Vector2(-10f, -4f), _bodyFont, FontStyle.Normal);

                    float btnY0 = rowH > 70f ? 0.30f : 0.08f;
                    float btnY1 = rowH > 70f ? 0.55f : 0.42f;

                    BloodlinesUIHelper.CreateButton(row, "CustodyBtn", isHon ? "To Dungeon" : "Honorable (4u/d)", 9, _bodyFont, b1, _white, isHon,
                        new Vector2(0.01f, btnY0), new Vector2(0.26f, btnY1), Vector2.zero, Vector2.zero,
                        () => { CaptivitySystem.SetCustodyMode(state, player.id, cid, isHon ? PrisonerCustodyMode.Dungeon : PrisonerCustodyMode.HonorableCustody, out string msg); SetFeedback(msg); });

                    StyledButton ransomBtn = BloodlinesUIHelper.CreateButton(row, "RansomBtn", $"Ransom ({eval.fullRansomCost:0}u)", 9, _bodyFont, b3, _white, eval.canPayFullGold,
                        new Vector2(0.27f, btnY0), new Vector2(0.51f, btnY1), Vector2.zero, Vector2.zero,
                        () => { CaptivitySystem.PayRansom(state, cid, allowLoan: false, out string msg); SetFeedback(msg); });
                    TooltipTrigger.AttachDynamic(ransomBtn.button.gameObject, () => MathBreakdownBuilder.BuildRansomPreview(state, cid, playerPays: false));

                    BloodlinesUIHelper.CreateButton(row, "ReleaseBtn", "Release (+Honor)", 9, _bodyFont, b1, _white, false,
                        new Vector2(0.52f, btnY0), new Vector2(0.75f, btnY1), Vector2.zero, Vector2.zero,
                        () => { CaptivitySystem.ReleasePrisoner(state, player.id, cid, grantHonor: true, out string msg); SetFeedback(msg); });

                    BloodlinesUIHelper.CreateButton(row, "ExecBtn", "Execute", 9, _bodyFont, b3, _white, false,
                        new Vector2(0.76f, btnY0), new Vector2(0.99f, btnY1), Vector2.zero, Vector2.zero,
                        () => { CaptivitySystem.ExecutePrisoner(state, player.id, cid, _manager.Sim?.Rng, out string msg); SetFeedback(msg); });

                    if (rowH > 70f && eval.counterOffers.Count > 0)
                    {
                        int count = Mathf.Min(3, eval.counterOffers.Count);
                        float w = 0.98f / count;
                        for (int c = 0; c < count; c++)
                        {
                            RansomCounterOfferOption opt = eval.counterOffers[c];
                            BloodlinesUIHelper.CreateButton(row, $"CO_{c}", opt.label, 9, _bodyFont, b1, _white, false,
                                new Vector2(0.01f + c * w, 0.04f), new Vector2(0.01f + (c + 1) * w - 0.01f, 0.27f), Vector2.zero, Vector2.zero,
                                () => { CaptivitySystem.AcceptRansomCounterOffer(state, cid, opt, out string msg); SetFeedback(msg); });
                        }
                    }
                }
            }

            // 3. Imprisoned House Kin (Rescue Plots & Ransom)
            AddSectionHeader(content, "Imprisoned House Members");
            List<CaptivityRecord> kin = CaptivitySystem.GetImprisonedHouseMembers(state, player.id);
            if (kin.Count == 0)
            {
                AddSimpleLine(content, "All members of your house are free.", 24f);
            }
            else
            {
                for (int i = 0; i < kin.Count; i++)
                {
                    CaptivityRecord rec = kin[i];
                    DynastyCharacter ch = state.dynasty.GetCharacter(rec.captiveCharId);
                    if (ch == null) continue;
                    int cid = ch.charId;
                    LordState captor = state.GetLord(rec.captorHouseLordId);
                    float cost = CaptivitySystem.ComputeRansomPrice(state, ch);
                    RectTransform row = CreateBox(content, $"Kin_{cid}", 52f, new Color(0.16f, 0.09f, 0.09f, 0.92f));
                    BloodlinesUIHelper.CreateText(row, "Info",
                        $"<b>{ch.FullName}</b> — Held by {captor?.name ?? "Enemy"} ({rec.custodyMode}, HP {rec.health:0}%)",
                        11, TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                        new Vector2(0f, 0f), new Vector2(0.56f, 1f), new Vector2(10f, 0f), Vector2.zero, _bodyFont, FontStyle.Normal);

                    BloodlinesUIHelper.CreateButton(row, "PayKin", $"Pay {cost:0}u", 10, _bodyFont, b3, _white, false,
                        new Vector2(0.58f, 0.16f), new Vector2(0.77f, 0.84f), Vector2.zero, Vector2.zero,
                        () => { CaptivitySystem.PayRansom(state, cid, allowLoan: true, out string msg); SetFeedback(msg); });

                    BloodlinesUIHelper.CreateButton(row, "RescueKin", "Rescue Plot", 10, _bodyFont, b1, _white, true,
                        new Vector2(0.79f, 0.16f), new Vector2(0.99f, 0.84f), Vector2.zero, Vector2.zero,
                        () => { IntrigueAndSecretsEngine.StartPlot(state, player.id, PlotKind.RescuePrisoner, cid, -1, out _, out string msg); SetFeedback(msg); });
                }
            }
        }
    }
}
