using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace WarGame.Campaign
{
    public partial class DynastyCourtUI
    {
        private void BuildMarriagesAndBallTab(CampaignState state, RectTransform root)
        {
            BloodlinesUIHelper.CreateScrollView(root, "MarriageScroll", 8f,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, out RectTransform content);

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;
            LordState player = state.GetPlayerLord();
            DynastyCharacter pHead = player != null ? state.dynasty.GetHouseHead(player.id) : null;

            // 1. Active Marriage & Spouse Fief Co-Governance
            AddSectionHeader(content, "Active Marriage & Spouse Fiefs");
            MarriageContract active = player != null ? MarriageAndDivorceEngine.GetActiveMarriageForLord(state, player.id, true) : null;
            if (active != null)
            {
                DynastyCharacter a = state.dynasty.GetCharacter(active.charAId);
                DynastyCharacter b = state.dynasty.GetCharacter(active.charBId);
                RectTransform card = CreateBox(content, "ActiveMarriageCard", 104f, new Color(0.14f, 0.10f, 0.08f, 0.94f));
                string kind = active.isBetrothal ? "Betrothal (weds at 18)" : "Active Marriage";
                BloodlinesUIHelper.CreateText(card, "Info",
                    $"<b>{kind}:</b> {a?.FullName}  &  {b?.FullName}\n" +
                    $"<size=11>Dowry: {active.dowryGold:0}u  |  Alliance: {(active.formedAlliance ? "<color=#78D872>Active</color>" : "None")}</size>",
                    13, TextAnchor.UpperLeft, BloodlinesUIHelper.MainWhite,
                    new Vector2(0f, 0.48f), new Vector2(1f, 1f), new Vector2(10f, 0f), new Vector2(-10f, -6f),
                    _bodyFont, FontStyle.Normal);

                if (active.isBetrothal)
                {
                    BloodlinesUIHelper.CreateButton(card, "BreakBtn", "Break Betrothal", 12, _bodyFont, b3, _white, true,
                        new Vector2(0f, 0.08f), new Vector2(0.45f, 0.42f), new Vector2(10f, 0f), new Vector2(-4f, 0f),
                        () =>
                        {
                            MarriageAndDivorceEngine.BreakBetrothal(state, state.playerLordId, active.contractId, out string msg);
                            SetFeedback(msg);
                        });
                }
                else
                {
                    int spLordId = DynastySystem.GetSpouseLordId(state, state.playerLordId);
                    if (spLordId > 0)
                    {
                        BloodlinesUIHelper.CreateButton(card, "SpouseFiefBtn", "Manage Spouse Fiefs", 12, _bodyFont, b1, _white, true,
                            new Vector2(0.64f, 0.54f), new Vector2(0.98f, 0.90f), Vector2.zero, Vector2.zero,
                            () => JumpToSpouseFief(state, spLordId));
                    }

                    // Divorce reason buttons
                    DivorceReason[] reasons = { DivorceReason.Infidelity, DivorceReason.Barrenness, DivorceReason.Incompatibility, DivorceReason.Politics };
                    for (int r = 0; r < reasons.Length; r++)
                    {
                        DivorceReason dr = reasons[r];
                        float x0 = r * 0.25f;
                        BloodlinesUIHelper.CreateButton(card, $"Div_{dr}", $"Divorce: {dr}", 10, _bodyFont, b3, _white, false,
                            new Vector2(x0, 0.08f), new Vector2(x0 + 0.25f, 0.42f), new Vector2(6f, 0f), new Vector2(-4f, 0f),
                            () =>
                            {
                                MarriageAndDivorceEngine.Divorce(state, _manager.World, state.playerLordId, active.contractId, dr, out string msg);
                                SetFeedback(msg);
                            });
                    }
                }
            }
            else
            {
                AddSimpleLine(content, "You are currently unmarried. Propose a match below to forge alliances or unlock spouse fief co-governance!", 28f);
            }

            // 2. Marriage / Betrothal Composer
            AddSectionHeader(content, "Propose Marriage or Betrothal");
            DynastyCharacter cA = state.dynasty.GetCharacter(_proposalCharAId) ?? pHead;
            DynastyCharacter cB = state.dynasty.GetCharacter(_proposalCharBId);
            if (cA != null) _proposalCharAId = cA.charId;

            RectTransform comp = CreateBox(content, "ProposalCard", 124f, new Color(0.11f, 0.10f, 0.10f, 0.92f));
            string candBName = cB != null ? $"{cB.FullName} ({cB.age}y{(cB.lordId > 0 ? ", Landed" : "")})" : "None selected (pick from Court tab)";
            string breakdown = string.Empty;
            float acceptPct = (cA != null && cB != null)
                ? MarriageAndDivorceEngine.ComputeMarriageAcceptance(state, state.playerLordId, cA.charId, cB.charId,
                    _proposalDowry, BattleManager.Instance?.Skills, out breakdown)
                : 0f;

            string previewText = $"<b>Suitor:</b> {cA?.FullName ?? "-"}   →   <b>Match:</b> {candBName}\n" +
                                 $"<b>Dowry:</b> <color=#E8C257>{_proposalDowry:0}u</color>   |   " +
                                 $"<b>Acceptance:</b> <color={(acceptPct >= 55f ? "#78D872" : "#F0885A")}>{acceptPct:0}%</color>   " +
                                 $"<size=10>({breakdown})</size>";
            BloodlinesUIHelper.CreateText(comp, "Preview", previewText, 12, TextAnchor.UpperLeft,
                BloodlinesUIHelper.MainWhite, new Vector2(0f, 0.48f), new Vector2(1f, 1f),
                new Vector2(10f, 0f), new Vector2(-10f, -8f), _bodyFont, FontStyle.Normal);

            BloodlinesUIHelper.CreateButton(comp, "DowryMinus", "-50u Dowry", 11, _bodyFont, b1, _white, false,
                new Vector2(0.01f, 0.10f), new Vector2(0.20f, 0.42f), Vector2.zero, Vector2.zero,
                () => { _proposalDowry = Mathf.Max(0f, _proposalDowry - 50f); RefreshNow(); });

            BloodlinesUIHelper.CreateButton(comp, "DowryPlus", "+50u Dowry", 11, _bodyFont, b1, _white, false,
                new Vector2(0.21f, 0.10f), new Vector2(0.40f, 0.42f), Vector2.zero, Vector2.zero,
                () => { _proposalDowry += 50f; RefreshNow(); });

            BloodlinesUIHelper.CreateButton(comp, "BetrothToggle", _proposalIsBetrothal ? "Mode: Betrothal" : "Mode: Wedding", 11, _bodyFont, b1, _white, _proposalIsBetrothal,
                new Vector2(0.41f, 0.10f), new Vector2(0.65f, 0.42f), Vector2.zero, Vector2.zero,
                () => { _proposalIsBetrothal = !_proposalIsBetrothal; RefreshNow(); });

            BloodlinesUIHelper.CreateButton(comp, "SendProposal", "Send Proposal", 12, _bodyFont, b3, _white, true,
                new Vector2(0.67f, 0.10f), new Vector2(0.99f, 0.42f), Vector2.zero, Vector2.zero,
                () =>
                {
                    if (cA == null || cB == null) { SetFeedback("Select a match from Court & Bonds first."); return; }
                    MarriageAndDivorceEngine.ProposeMarriage(state, _manager.World, state.playerLordId,
                        cA.charId, cB.charId, _proposalDowry, _proposalIsBetrothal, _manager.Sim?.Rng,
                        BattleManager.Instance?.Skills, out _, out string msg);
                    SetFeedback(msg);
                });

            // 3. Interactive Host Ball Section
            AddSectionHeader(content, "Grand Court Ball");
            BallSession ball = state.dynasty.hasActiveBall ? state.dynasty.activeBall : null;
            if (ball != null && ball.isActive)
            {
                RectTransform bHead = CreateBox(content, "BallHeader", 56f, new Color(0.18f, 0.08f, 0.12f, 0.94f));
                BloodlinesUIHelper.CreateText(bHead, "Txt",
                    $"<b>{ball.theme}</b>  —  Round {ball.round}/{ball.maxRounds}  ({ball.invitedHouseLordIds.Count} Houses)\n" +
                    $"<size=11><color=#E8C257>{ball.lastOutcome}</color></size>",
                    12, TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                    Vector2.zero, Vector2.one, new Vector2(10f, 4f), new Vector2(-10f, -4f), _bodyFont, FontStyle.Normal);

                for (int i = 0; i < ball.choices.Count; i++)
                {
                    BallChoice ch = ball.choices[i];
                    if (ch == null) continue;
                    int choiceId = ch.choiceId;
                    RectTransform cRow = CreateBox(content, $"Choice_{choiceId}", 46f, new Color(0.12f, 0.10f, 0.10f, 0.92f));
                    BloodlinesUIHelper.CreateText(cRow, "Lbl", $"<b>{ch.label}</b>\n<size=10>{ch.description}</size>",
                        12, TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                        new Vector2(0f, 0f), new Vector2(0.76f, 1f), new Vector2(10f, 0f), Vector2.zero, _bodyFont, FontStyle.Normal);
                    BloodlinesUIHelper.CreateButton(cRow, "Pick", "Choose", 12, _bodyFont, b1, _white, false,
                        new Vector2(0.78f, 0.16f), new Vector2(0.98f, 0.84f), Vector2.zero, Vector2.zero,
                        () =>
                        {
                            BallAndEventEngine.ResolveBallChoice(state, state.playerLordId, choiceId,
                                BattleManager.Instance?.Skills, _manager.Sim?.Rng, out string outcome);
                            SetFeedback(outcome);
                        });
                }
            }
            else
            {
                RectTransform hostCard = CreateBox(content, "HostBallCard", 54f, new Color(0.12f, 0.10f, 0.10f, 0.92f));
                BloodlinesUIHelper.CreateText(hostCard, "Txt",
                    "Invite 6 Great Houses to a lavish evening of flirtation, toasts, slander, duels, and secrets. (Cost: ~300u)",
                    12, TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                    new Vector2(0f, 0f), new Vector2(0.72f, 1f), new Vector2(10f, 0f), Vector2.zero, _bodyFont, FontStyle.Normal);
                BloodlinesUIHelper.CreateButton(hostCard, "HostBallBtn", "Host Ball", 13, _bodyFont, b3, _white, true,
                    new Vector2(0.74f, 0.16f), new Vector2(0.98f, 0.84f), Vector2.zero, Vector2.zero,
                    () =>
                    {
                        BallAndEventEngine.HostBall(state, state.playerLordId, new List<int>(), "Grand Court Ball",
                            _manager.Sim?.Rng, out _, out string msg);
                        SetFeedback(msg);
                    });
            }
        }

        private void JumpToSpouseFief(CampaignState state, int spouseLordId)
        {
            if (state?.fiefs == null) return;
            for (int i = 0; i < state.fiefs.Count; i++)
            {
                FiefState f = state.fiefs[i];
                if (f != null && f.ownerLordId == spouseLordId)
                {
                    Close();
                    _manager.SelectFief(f.fiefId, focusCamera: true);
                    return;
                }
            }
            SetFeedback("Your spouse holds no fiefs right now.");
        }

        private void AddSectionHeader(Transform parent, string title)
        {
            Text t = BloodlinesUIHelper.CreateText(parent, $"Sec_{title}", $"<b>{title}</b>", 14, TextAnchor.MiddleLeft,
                ColGold, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, _bodyFont, FontStyle.Bold);
            t.gameObject.AddComponent<LayoutElement>().preferredHeight = 24f;
        }

        private void AddSimpleLine(Transform parent, string msg, float height)
        {
            Text t = BloodlinesUIHelper.CreateText(parent, "SimpleLine", msg, 12, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.MutedGrey, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, _bodyFont, FontStyle.Italic);
            t.gameObject.AddComponent<LayoutElement>().preferredHeight = height;
        }
    }
}
