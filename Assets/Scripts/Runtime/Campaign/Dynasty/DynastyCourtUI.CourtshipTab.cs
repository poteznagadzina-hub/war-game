using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace WarGame.Campaign
{
    public partial class DynastyCourtUI
    {
        private int _courtTourneySubMode; // 0 = Courtships, 1 = Tournaments
        private int _selectedTournamentId = -1;
        private int _selectedTourneyCompetitorId = -1;
        private int _courtshipSuitorCharId = -1;

        private void BuildCourtshipAndTournamentsTab(CampaignState state, RectTransform root)
        {
            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesUIHelper.CreateButton(root, "SubCourt", "Courtships", 12, _bodyFont, b1, _white, _courtTourneySubMode == 0,
                new Vector2(0f, 1f), new Vector2(0.495f, 1f), new Vector2(0f, -32f), new Vector2(0f, 0f),
                () => { _courtTourneySubMode = 0; RefreshNow(); });
            BloodlinesUIHelper.CreateButton(root, "SubTourney", "Regional Tournaments", 12, _bodyFont, b1, _white, _courtTourneySubMode == 1,
                new Vector2(0.505f, 1f), new Vector2(1f, 1f), new Vector2(0f, -32f), new Vector2(0f, 0f),
                () => { _courtTourneySubMode = 1; RefreshNow(); });

            GameObject subGo = new GameObject("SubTabBody");
            subGo.transform.SetParent(root, false);
            RectTransform subRt = subGo.AddComponent<RectTransform>();
            subRt.anchorMin = Vector2.zero;
            subRt.anchorMax = Vector2.one;
            subRt.offsetMin = Vector2.zero;
            subRt.offsetMax = new Vector2(0f, -38f);

            if (_courtTourneySubMode == 0) BuildCourtshipSubTab(state, subRt);
            else BuildTournamentsSubTab(state, subRt);
        }

        private void BuildCourtshipSubTab(CampaignState state, RectTransform root)
        {
            BloodlinesUIHelper.CreateScrollView(root, "CourtshipScroll", 8f,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, out RectTransform content);

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;
            DynastyCharacter pHead = state.dynasty.GetHouseHead(state.playerLordId);
            if (_courtshipSuitorCharId <= 0 && pHead != null) _courtshipSuitorCharId = pHead.charId;

            AddSectionHeader(content, "Active Courtships");
            List<ActiveCourtshipRecord> active = CourtshipEngine.GetActiveCourtshipsForHouse(state, state.playerLordId);
            if (active.Count == 0)
            {
                AddSimpleLine(content, "No active courtships. Begin courting an eligible noble below to track Personal Affection vs. House Approval.", 30f);
            }
            else
            {
                for (int i = 0; i < active.Count; i++)
                {
                    BuildCourtshipCard(state, content, active[i], b1, b3);
                }
            }

            AddSectionHeader(content, "Begin New Courtship");
            DynastyCharacter selSuitor = state.dynasty.GetCharacter(_courtshipSuitorCharId) ?? pHead;
            DynastyCharacter selTarget = state.dynasty.GetCharacter(_selectedCharId);
            if (selSuitor != null && selTarget != null && selTarget.charId != selSuitor.charId &&
                selTarget.age >= 14 && MarriageAndDivorceEngine.GetActiveMarriageForChar(state, selTarget.charId, true) == null)
            {
                RectTransform startCard = CreateBox(content, "StartCourtshipCard", 54f, new Color(0.12f, 0.10f, 0.11f, 0.92f));
                BloodlinesUIHelper.CreateText(startCard, "Lbl",
                    $"<b>Suitor:</b> {selSuitor.FullName}  →  <b>Prospect:</b> {selTarget.FullName} ({selTarget.nobleRank})\n" +
                    $"<size=10>Tracks Personal Affection and House Approval separately. Desirable nobles draw Rival Suitors.</size>",
                    11, TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                    new Vector2(0f, 0f), new Vector2(0.70f, 1f), new Vector2(10f, 0f), Vector2.zero, _bodyFont, FontStyle.Normal);
                BloodlinesUIHelper.CreateButton(startCard, "StartCourtBtn", "Begin Courtship", 11, _bodyFont, b3, _white, true,
                    new Vector2(0.72f, 0.16f), new Vector2(0.98f, 0.84f), Vector2.zero, Vector2.zero,
                    () =>
                    {
                        CourtshipEngine.StartCourtship(state, selSuitor.charId, selTarget.charId, _manager.Sim?.Rng, out _, out string msg);
                        SetFeedback(msg);
                    });
            }
            else
            {
                AddSimpleLine(content, "Select an unmarried noble (14+) in the Court & Bonds tab or Noble Inspector to start courting them.", 28f);
            }
        }

        private void BuildCourtshipCard(
            CampaignState state,
            RectTransform parent,
            ActiveCourtshipRecord c,
            BloodlinesButtonSprites b1,
            BloodlinesButtonSprites b3)
        {
            DynastyCharacter suitor = state.dynasty.GetCharacter(c.suitorCharId);
            DynastyCharacter prospect = state.dynasty.GetCharacter(c.prospectCharId);
            c.EnsureLists();

            RectTransform card = CreateBox(parent, $"Courtship_{c.courtshipId}", 174f, new Color(0.13f, 0.09f, 0.10f, 0.95f));
            BloodlinesUIHelper.CreateText(card, "Hdr",
                $"<b>{suitor?.firstName ?? "Suitor"}</b>  ♥  <b>{prospect?.FullName ?? "Prospect"}</b>  <size=10>({prospect?.nobleRank})</size>",
                13, TextAnchor.MiddleLeft, ColGold,
                new Vector2(0f, 1f), new Vector2(0.68f, 1f), new Vector2(10f, -26f), new Vector2(0f, -4f), _bodyFont, FontStyle.Bold);

            // Elope button (unlocked only when Affection == 100 and House Approval < 35)
            bool canElope = c.CanElope;
            string elopeLabel = canElope ? "ELOPE (0u Dowry!)" : $"Elope (Aff 100 / House <{CourtshipEngine.ElopeMaxHouseApproval:0})";
            StyledButton elopeBtn = BloodlinesUIHelper.CreateButton(card, "ElopeBtn", elopeLabel, 10, _bodyFont, b3, _white, canElope,
                new Vector2(0.68f, 1f), new Vector2(0.99f, 1f), new Vector2(0f, -28f), new Vector2(-6f, -4f),
                () =>
                {
                    CourtshipEngine.Elope(state, _manager.World, c.courtshipId, out _, out string msg);
                    SetFeedback(msg);
                });
            elopeBtn.button.interactable = canElope;

            // Dual Meters: Personal Affection vs House Approval
            int courtIdForTip = c.courtshipId;
            Text affLbl = AddInlineMeter(card, "Personal Affection", c.personalAffection, ColPink, -52f, -32f);
            affLbl.raycastTarget = true;
            TooltipTrigger.AttachDynamic(affLbl.gameObject, () => MathBreakdownBuilder.BuildCourtshipApproval(state, _manager?.World, courtIdForTip, forHouseApproval: false));

            Text houseLbl = AddInlineMeter(card, "House Approval", c.houseApproval, ColBlue, -76f, -56f);
            houseLbl.raycastTarget = true;
            TooltipTrigger.AttachDynamic(houseLbl.gameObject, () => MathBreakdownBuilder.BuildCourtshipApproval(state, _manager?.World, courtIdForTip, forHouseApproval: true));

            // Luxury Gift picker (cargo + warehouse)
            List<LuxuryGiftOption> gifts = CourtshipEngine.GetAvailableLuxuryGifts(state, _manager.World, state.playerLordId, c.courtshipId);
            if (gifts.Count == 0)
            {
                BloodlinesUIHelper.CreateText(card, "NoGifts",
                    "<size=10><color=#A8A29A>No Luxury goods in Army Cargo or owned Warehouses. Buy Silk/Jewelry/Perfume/Spices to gift.</color></size>",
                    10, TextAnchor.MiddleLeft, BloodlinesUIHelper.MutedGrey,
                    new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, -104f), new Vector2(-10f, -80f), _bodyFont, FontStyle.Italic);
            }
            else
            {
                int shown = Mathf.Min(3, gifts.Count);
                float slotW = 0.96f / shown;
                for (int g = 0; g < shown; g++)
                {
                    LuxuryGiftOption opt = gifts[g];
                    int gid = opt.goodId;
                    bool fromCargo = opt.fromArmyCargo;
                    int fiefId = opt.sourceFiefId;
                    string srcShort = fromCargo ? "Cargo" : "Whse";
                    BloodlinesUIHelper.CreateButton(card, $"Gift_{gid}_{g}",
                        $"Gift {opt.goodName} ({srcShort}) +{opt.estimatedAffectionGain:0}A/+{opt.estimatedHouseApprovalGain:0}H",
                        9, _bodyFont, b1, _white, false,
                        new Vector2(0.02f + g * slotW, 1f), new Vector2(0.01f + (g + 1) * slotW, 1f),
                        new Vector2(0f, -106f), new Vector2(0f, -80f),
                        () =>
                        {
                            CourtshipEngine.GiftLuxuryGood(state, _manager.World, c.courtshipId, gid, 1f, fromCargo, fiefId, out _, out _, out string msg);
                            SetFeedback(msg);
                        });
                }
            }

            // Rival Suitors + First-Blood Challenge button
            if (c.rivals.Count == 0)
            {
                BloodlinesUIHelper.CreateText(card, "NoRivals",
                    "<size=10><color=#8CD97A>No rival suitors currently contesting this match.</color></size>",
                    10, TextAnchor.MiddleLeft, ColGreen,
                    new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, -166f), new Vector2(-10f, -112f), _bodyFont, FontStyle.Normal);
            }
            else
            {
                for (int r = 0; r < c.rivals.Count && r < 2; r++)
                {
                    RivalSuitorState rv = c.rivals[r];
                    float yTop = -112f - r * 28f;
                    float yBot = yTop - 25f;
                    string statusTag = rv.withdrawn ? $"<color=#888888>[Withdrawn: {rv.withdrawnReason}]</color>" : $"House Score {rv.rivalHouseApproval:0}";
                    BloodlinesUIHelper.CreateText(card, $"RivalTxt_{r}",
                        $"<size=10><b>Rival:</b> {rv.rivalName} — {statusTag}</size>",
                        10, TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                        new Vector2(0.02f, 1f), new Vector2(0.68f, 1f), new Vector2(0f, yBot), new Vector2(0f, yTop), _bodyFont, FontStyle.Normal);

                    if (!rv.withdrawn)
                    {
                        int rCharId = rv.rivalCharId;
                        int courtId = c.courtshipId;
                        bool suitorUnavail = DynastySystem.IsCharacterUnavailable(state, c.suitorCharId, includeWounded: true);
                        StyledButton duelBtn = BloodlinesUIHelper.CreateButton(card, $"DuelRival_{r}",
                            suitorUnavail ? "Unavailable" : "First-Blood Duel", 9, _bodyFont, b3, _white, false,
                            new Vector2(0.69f, 1f), new Vector2(0.98f, 1f), new Vector2(0f, yBot), new Vector2(0f, yTop),
                            () => _manager?.ChallengeRivalSuitor(courtId, rCharId));
                        if (duelBtn.button != null) duelBtn.button.interactable = !suitorUnavail;
                    }
                }
            }
        }

        private Text AddInlineMeter(Transform parent, string label, float val, Color tint, float yBot, float yTop)
        {
            Text lbl = BloodlinesUIHelper.CreateText(parent, $"Lbl_{label}", $"{label}: {val:0}/100", 10, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.MainWhite, new Vector2(0.02f, 1f), new Vector2(0.32f, 1f),
                new Vector2(0f, yBot), new Vector2(0f, yTop), _bodyFont, FontStyle.Bold);
            Image fill = BloodlinesUIHelper.CreateProgressBar(parent, $"Bar_{label}", _theme, _white,
                new Vector2(0.33f, 1f), new Vector2(0.98f, 1f), new Vector2(0f, yBot + 4f), new Vector2(0f, yTop - 4f), false, tint);
            fill.fillAmount = Mathf.Clamp01(val / 100f);
            return lbl;
        }
    }
}
