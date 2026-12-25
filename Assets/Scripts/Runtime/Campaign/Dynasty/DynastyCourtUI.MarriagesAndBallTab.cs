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
            if (cA != null && cB != null)
            {
                bool elig = MarriageAndDivorceEngine.CheckRankEligibility(state, cA, cB, _proposalDowry, out _, out string gateMsg);
                MarriageAndDivorceEngine.ComputeMarriageSettlement(state, cA, cB, state.playerLordId, out float sGold, out float sRen, out float sInf);
                previewText += $"\n<size=10><color={(elig ? "#8CD97A" : "#F05A4A")}>{gateMsg}</color>  |  " +
                               $"Settlement: +{sRen:0.#} Ren, +{sInf:0.#} Inf" + (sGold > 0f ? $", +{sGold:0}u</size>" : "</size>");
            }
            BloodlinesUIHelper.CreateText(comp, "Preview", previewText, 11, TextAnchor.UpperLeft,
                BloodlinesUIHelper.MainWhite, new Vector2(0f, 0.44f), new Vector2(1f, 1f),
                new Vector2(10f, 0f), new Vector2(-10f, -6f), _bodyFont, FontStyle.Normal);

            BloodlinesUIHelper.CreateButton(comp, "DowryMinus", "-50u", 10, _bodyFont, b1, _white, false,
                new Vector2(0.01f, 0.08f), new Vector2(0.13f, 0.39f), Vector2.zero, Vector2.zero,
                () => { _proposalDowry = Mathf.Max(0f, _proposalDowry - 50f); RefreshNow(); });

            BloodlinesUIHelper.CreateButton(comp, "DowryPlus", "+50u", 10, _bodyFont, b1, _white, false,
                new Vector2(0.14f, 0.08f), new Vector2(0.26f, 0.39f), Vector2.zero, Vector2.zero,
                () => { _proposalDowry += 50f; RefreshNow(); });

            BloodlinesUIHelper.CreateButton(comp, "BetrothToggle", _proposalIsBetrothal ? "Betrothal" : "Wedding", 10, _bodyFont, b1, _white, _proposalIsBetrothal,
                new Vector2(0.27f, 0.08f), new Vector2(0.45f, 0.39f), Vector2.zero, Vector2.zero,
                () => { _proposalIsBetrothal = !_proposalIsBetrothal; RefreshNow(); });

            BloodlinesUIHelper.CreateButton(comp, "CourtBtn", "Court / Woo", 10, _bodyFont, b1, _white, false,
                new Vector2(0.46f, 0.08f), new Vector2(0.66f, 0.39f), Vector2.zero, Vector2.zero,
                () =>
                {
                    if (cA == null || cB == null) { SetFeedback("Select a match first."); return; }
                    MarriageAndDivorceEngine.CourtOrWoo(state, cA.charId, cB.charId, _manager.Sim?.Rng, BattleManager.Instance?.Skills, out string msg);
                    SetFeedback(msg);
                });

            BloodlinesUIHelper.CreateButton(comp, "SendProposal", "Send Proposal", 11, _bodyFont, b3, _white, true,
                new Vector2(0.67f, 0.08f), new Vector2(0.99f, 0.39f), Vector2.zero, Vector2.zero,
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
                int banquetLv = HouseCouncilAndManorEngine.GetActiveBanquetHallLevel(state, state.playerLordId);
                bool manorActive = HouseCouncilAndManorEngine.IsManorActive(state, state.playerLordId, out string manorMsg);
                if (!manorActive || banquetLv < 1)
                {
                    RectTransform gateCard = CreateBox(content, "BallGateCard", 56f, new Color(0.14f, 0.09f, 0.09f, 0.92f));
                    string gateTxt = !manorActive
                        ? $"<color=#F05A4A>House Manor paused:</color> {manorMsg}."
                        : "<b>Banquet Hall Lv 1 Required</b> — Build a Banquet Hall in your House Manor to host Court Balls & unlock Ballets.";
                    BloodlinesUIHelper.CreateText(gateCard, "Txt", gateTxt, 11, TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                        new Vector2(0f, 0f), new Vector2(0.72f, 1f), new Vector2(10f, 0f), Vector2.zero, _bodyFont, FontStyle.Normal);
                    BloodlinesUIHelper.CreateButton(gateCard, "OpenManorBtn", "Open Manor", 12, _bodyFont, b3, _white, true,
                        new Vector2(0.74f, 0.16f), new Vector2(0.98f, 0.84f), Vector2.zero, Vector2.zero,
                        () => { _activeTab = DynastyTab.ManorAndCouncil; RefreshNow(); });
                }
                else
                {
                    List<BallThemeDef> themes = ManorAndCouncilCatalog.GetUnlockedBallThemes(banquetLv);
                    if (_selectedBallThemeIndex < 0 || _selectedBallThemeIndex >= themes.Count) _selectedBallThemeIndex = 0;
                    BallThemeDef chosen = themes[_selectedBallThemeIndex];
                    int maxHouses = ManorAndCouncilCatalog.GetBallMaxInvitedHouses(banquetLv);
                    float impBonusPct = (ManorAndCouncilCatalog.GetBallImpressionMult(banquetLv) + chosen.bonusImpressionPct - 1f) * 100f;
                    float estCost = System.Math.Max(BallAndEventEngine.BaseBallCost, chosen.costGold) + maxHouses * BallAndEventEngine.CostPerHouse;

                    RectTransform hostCard = CreateBox(content, "HostBallCard", 70f, new Color(0.12f, 0.10f, 0.12f, 0.92f));
                    BloodlinesUIHelper.CreateText(hostCard, "Txt",
                        $"<b>{chosen.name}</b>  <color=#8CD97A>(+{impBonusPct:0}% impressions)</color>\n" +
                        $"<size=10>Banquet Hall Lv {banquetLv}  •  Up to {maxHouses} houses  •  Est. Cost: ~{estCost:0}u  •  Theme {_selectedBallThemeIndex + 1}/{themes.Count}</size>",
                        11, TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                        new Vector2(0f, 0f), new Vector2(0.58f, 1f), new Vector2(10f, 0f), Vector2.zero, _bodyFont, FontStyle.Normal);

                    BloodlinesUIHelper.CreateButton(hostCard, "CycleThemeBtn", "Theme ↻", 11, _bodyFont, b1, _white, false,
                        new Vector2(0.60f, 0.18f), new Vector2(0.76f, 0.82f), Vector2.zero, Vector2.zero,
                        () =>
                        {
                            _selectedBallThemeIndex = (_selectedBallThemeIndex + 1) % themes.Count;
                            RefreshNow();
                        });

                    DynastyCharacter hostHead = state.dynasty.GetHouseHead(state.playerLordId);
                    bool hostUnavailable = hostHead == null || DynastySystem.IsCharacterUnavailable(state, hostHead.charId, includeWounded: false);
                    StyledButton hostBtn = BloodlinesUIHelper.CreateButton(hostCard, "HostBallBtn",
                        hostUnavailable ? "Unavailable" : "Host Event", 12, _bodyFont, b3, _white, !hostUnavailable,
                        new Vector2(0.78f, 0.18f), new Vector2(0.98f, 0.82f), Vector2.zero, Vector2.zero,
                        () =>
                        {
                            BallAndEventEngine.HostBall(state, state.playerLordId, new List<int>(), chosen.name,
                                _manager.Sim?.Rng, out _, out string msg);
                            SetFeedback(msg);
                        });
                    if (hostBtn?.button != null) hostBtn.button.interactable = !hostUnavailable;
                }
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
