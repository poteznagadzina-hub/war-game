using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace WarGame.Campaign
{
    public partial class PoliticsCouncilUI
    {
        // =====================================================================
        // REFRESH: TAB 1 — ACTIVE MOTIONS, FIEF GRANTS & CLAN CHALLENGES
        // =====================================================================

        private void RefreshTab1MotionsAndChallenges(CampaignState state, CongiaWorldBlueprint world, LordState player, KingdomState kingdom)
        {
            ClearChildren(_motionsContent);

            int renderedItems = 0;

            // 1. Active Clan Challenges targeting (or involving) the player
            if (state.clanChallenges != null)
            {
                for (int i = 0; i < state.clanChallenges.Count; i++)
                {
                    ClanChallengeEvent ev = state.clanChallenges[i];
                    if (ev == null || ev.resolved) continue;
                    if (ev.targetLordId != player.id && ev.challengerLordId != player.id) continue;

                    BuildClanChallengeCard(state, world, player, kingdom, ev);
                    renderedItems++;
                }
            }

            // 2. Unresolved Political Motions for player's kingdom
            if (state.motions != null)
            {
                for (int i = 0; i < state.motions.Count; i++)
                {
                    PoliticalMotion m = state.motions[i];
                    if (m == null || m.resolved || m.kingdomId != kingdom.id) continue;

                    if (m.motionType == MotionType.FiefGrant)
                        BuildFiefGrantMotionCard(state, world, player, kingdom, m);
                    else
                        BuildYesNoMotionCard(state, player, kingdom, m);

                    renderedItems++;
                }
            }

            if (renderedItems == 0)
            {
                RectTransform emptyCard = CreateCardRow(_motionsContent, "NoActiveMotions", 96f, redOutline: false);
                BloodlinesUIHelper.CreateText(emptyCard, "EmptyTxt",
                    "<b>No active motions or challenges before the Council.</b>\n" +
                    "<color=#A8A8A8>Propose a Reform, Tax Law, War, Trade Pact, or Embargo in Tab 1 — or annex enemy fiefs in a Peace Treaty to trigger Fief Distribution.</color>",
                    15, TextAnchor.MiddleCenter, BloodlinesUIHelper.MainWhite,
                    Vector2.zero, Vector2.one, new Vector2(20f, 10f), new Vector2(-20f, -10f), _bodyFont, FontStyle.Normal);
            }

            // 3. Recent Resolved Motions (up to 4) for historical clarity
            if (state.motions != null)
            {
                var resolved = new List<PoliticalMotion>();
                for (int i = state.motions.Count - 1; i >= 0 && resolved.Count < 4; i--)
                {
                    PoliticalMotion m = state.motions[i];
                    if (m != null && m.resolved && m.kingdomId == kingdom.id)
                        resolved.Add(m);
                }

                if (resolved.Count > 0)
                {
                    RectTransform hdrRow = CreateCardRow(_motionsContent, "ResolvedHdr", 36f, redOutline: false);
                    BloodlinesUIHelper.CreateText(hdrRow, "Txt", "Recent Council Resolutions", 16, TextAnchor.MiddleLeft,
                        BloodlinesUIHelper.GoldAccent,
                        Vector2.zero, Vector2.one, new Vector2(14f, 0f), new Vector2(-14f, 0f), _bodyFont, FontStyle.Bold);

                    for (int i = 0; i < resolved.Count; i++)
                    {
                        PoliticalMotion rm = resolved[i];
                        RectTransform rRow = CreateCardRow(_motionsContent, $"Resolved_{rm.motionId}", 46f, redOutline: false);
                        BloodlinesUIHelper.CreateText(rRow, "Txt",
                            $"<color=#B8B8B8>[Resolved]</color> {rm.resolutionText}", 13, TextAnchor.MiddleLeft,
                            BloodlinesUIHelper.MainWhite,
                            Vector2.zero, Vector2.one, new Vector2(14f, 2f), new Vector2(-14f, -2f), _bodyFont, FontStyle.Normal);
                    }
                }
            }
        }

        private void BuildClanChallengeCard(CampaignState state, CongiaWorldBlueprint world, LordState player, KingdomState kingdom, ClanChallengeEvent ev)
        {
            LordState challenger = state.GetLord(ev.challengerLordId);
            CongiaFiefDef fDef = world.GetFief(ev.disputedFiefId);
            FiefState fState = state.GetFief(ev.disputedFiefId);

            string fiefName = fDef != null ? fDef.DisplayName : $"Fief #{ev.disputedFiefId}";
            string challName = challenger != null ? challenger.FullTitle(kingdom.politicalSystem) : $"Lord #{ev.challengerLordId}";
            string tierStr = fState != null ? fState.tier.ToString() : "Fief";
            int challPower = challenger != null && challenger.army != null ? Mathf.RoundToInt(challenger.army.GetCombatPower()) : 0;

            RectTransform card = CreateCardRow(_motionsContent, $"ClanChallenge_{ev.challengeId}", 154f, redOutline: true);

            BloodlinesUIHelper.CreateText(card, "Title",
                $"CLAN CHALLENGE — Disputed Fief: {fiefName} ({tierStr})", 20, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.RedHover,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(16f, -38f), new Vector2(-16f, -6f),
                _displayFont, FontStyle.Normal);

            BloodlinesUIHelper.CreateText(card, "Body",
                $"<b>Challenger:</b> {challName} (Warhost Power: {challPower})\n" +
                $"<b>Grievance:</b> {ev.summary}\n" +
                $"<b>Blood-Tribute Demand:</b> <color=#E8C257>{ev.bloodTributeCost:0} uncia</color> (Your Gold: {player.gold:0}u)",
                14, TextAnchor.UpperLeft, BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(16f, -102f), new Vector2(-16f, -40f),
                _bodyFont, FontStyle.Normal);

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;
            int cid = ev.challengeId;

            BloodlinesUIHelper.CreateButton(card, "DuelBtn", "Defend in Clan Duel", 15, _bodyFont, b3, _white, true,
                new Vector2(0.015f, 0f), new Vector2(0.34f, 0f), new Vector2(0f, 10f), new Vector2(0f, 48f),
                () => OnResolveClanChallengeClicked(cid, 0));

            StyledButton tribBtn = BloodlinesUIHelper.CreateButton(card, "TributeBtn", $"Pay Blood-Tribute ({ev.bloodTributeCost:0}u)", 14, _bodyFont, b1, _white, false,
                new Vector2(0.355f, 0f), new Vector2(0.68f, 0f), new Vector2(0f, 10f), new Vector2(0f, 48f),
                () => OnResolveClanChallengeClicked(cid, 1));
            tribBtn.button.interactable = player.gold >= ev.bloodTributeCost;

            BloodlinesUIHelper.CreateButton(card, "CedeBtn", "Cede Fief", 14, _bodyFont, b1, _white, false,
                new Vector2(0.695f, 0f), new Vector2(0.985f, 0f), new Vector2(0f, 10f), new Vector2(0f, 48f),
                () => OnResolveClanChallengeClicked(cid, 2));
        }

        private void OnResolveClanChallengeClicked(int challengeId, int choice)
        {
            if (_manager == null || _manager.Sim == null) return;
            if (_manager.Sim.ResolveClanChallenge(challengeId, choice, out string reason))
            {
                _manager.NotifyStateChanged(reason);
                if (choice == 0)
                {
                    Close(); // Let BattleEncounterModal take the foreground for the Clan Duel
                    EnsureEncounterModalShown();
                    return;
                }
                SetStatus(reason);
                RefreshNow();
            }
            else
            {
                SetStatus(reason);
                RefreshNow();
            }
        }

        private void BuildFiefGrantMotionCard(CampaignState state, CongiaWorldBlueprint world, LordState player, KingdomState kingdom, PoliticalMotion motion)
        {
            FiefState fief = state.GetFief(motion.targetFiefId);
            CongiaFiefDef fDef = world.GetFief(motion.targetFiefId);
            string fiefName = fDef != null ? fDef.DisplayName : $"Fief #{motion.targetFiefId}";
            string tierStr = fief != null ? fief.tier.ToString() : "Fief";
            string prospStr = fief != null ? $"Prosperity {fief.prosperity:0}" : "";

            int nomCount = motion.nomineeLordIds != null ? motion.nomineeLordIds.Count : 0;

            if (kingdom.politicalSystem == PoliticalSystemType.ImperialBureaucracy)
            {
                float cardHeight = 148f + Mathf.Max(1, nomCount) * 44f;
                RectTransform card = CreateCardRow(_motionsContent, $"Motion_{motion.motionId}", cardHeight, redOutline: true);

                BloodlinesUIHelper.CreateText(card, "Title",
                    $"[IMPERIAL DECREE] {fiefName} ({tierStr}, {prospStr}) — {motion.daysRemaining}d left",
                    19, TextAnchor.MiddleLeft, BloodlinesUIHelper.GoldAccent,
                    new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(16f, -36f), new Vector2(-16f, -6f),
                    _displayFont, FontStyle.Normal);

                BloodlinesUIHelper.CreateText(card, "Sub",
                    "Imperial Appointment Score = Imperial Merit + Ruler Relation + (Petition Inf x 2.5) + (Charter Gold / 15). Highest score wins upon decree.",
                    13, TextAnchor.MiddleLeft, BloodlinesUIHelper.MutedGrey,
                    new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(16f, -60f), new Vector2(-16f, -36f),
                    _bodyFont, FontStyle.Italic);

                // Find leading score
                float bestScore = float.MinValue;
                int bestNomId = -1;
                for (int n = 0; n < nomCount; n++)
                {
                    LordState nom = state.GetLord(motion.nomineeLordIds[n]);
                    if (nom == null) continue;
                    MotionVoteEntry pet = motion.GetLordVote(nom.id);
                    float sc = PoliticsSystem.ComputeImperialAppointmentScore(state, kingdom, nom,
                        pet != null ? pet.influenceSpent : 0f, pet != null ? pet.goldBid : 0f);
                    if (sc > bestScore) { bestScore = sc; bestNomId = nom.id; }
                }

                LordState ruler = state.GetLord(kingdom.rulerLordId);
                for (int n = 0; n < nomCount; n++)
                {
                    LordState nom = state.GetLord(motion.nomineeLordIds[n]);
                    if (nom == null) continue;
                    MotionVoteEntry pet = motion.GetLordVote(nom.id);
                    float petInf = pet != null ? pet.influenceSpent : 0f;
                    float chartGold = pet != null ? pet.goldBid : 0f;
                    float score = PoliticsSystem.ComputeImperialAppointmentScore(state, kingdom, nom, petInf, chartGold);
                    int rulerRel = ruler != null ? ruler.GetRelation(nom.id) : 0;
                    bool leading = nom.id == bestNomId;

                    float topY = -66f - n * 44f;
                    RectTransform row = CreateInnerStrip(card, $"Nom_{n}", topY - 38f, topY,
                        nom.isPlayer ? new Color(0.24f, 0.11f, 0.08f, 0.90f) : new Color(0.12f, 0.12f, 0.12f, 0.85f));

                    string leadTag = leading ? " <color=#66DD77>[LEADING]</color>" : string.Empty;
                    string youTag = nom.isPlayer ? " <color=#E8C257>(YOU)</color>" : string.Empty;
                    BloodlinesUIHelper.CreateText(row, "Info",
                        $"<b>{nom.FullTitle(kingdom.politicalSystem)}</b>{youTag}{leadTag}   |   Merit: {nom.imperialMerit:0.#}  |  Crown Rel: {rulerRel:+0;-0;0}  |  Petition: {petInf:0} Inf, Charter: {chartGold:0}u",
                        13, TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                        new Vector2(0f, 0f), new Vector2(0.78f, 1f), new Vector2(12f, 0f), Vector2.zero, _bodyFont, FontStyle.Normal);

                    BloodlinesUIHelper.CreateText(row, "Score", $"Score: {score:0.0}", 15, TextAnchor.MiddleRight,
                        leading ? new Color(0.45f, 0.92f, 0.52f, 1f) : BloodlinesUIHelper.GoldAccent,
                        new Vector2(0.78f, 0f), new Vector2(1f, 1f), Vector2.zero, new Vector2(-14f, 0f), _bodyFont, FontStyle.Bold);
                }

                BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
                BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;
                int mid = motion.motionId;

                StyledButton petBtn = BloodlinesUIHelper.CreateButton(card, "PetitionBtn", "Petition Crown (15 Inf)", 15, _bodyFont, b3, _white, true,
                    new Vector2(0.015f, 0f), new Vector2(0.36f, 0f), new Vector2(0f, 12f), new Vector2(0f, 52f),
                    () =>
                    {
                        if (PoliticsSystem.PetitionCrown(state, mid, player.id, 15f, out string reason))
                            _manager.NotifyStateChanged(reason);
                        SetStatus(reason);
                        RefreshNow();
                    });
                petBtn.button.interactable = player.influence >= 15f;

                StyledButton chartBtn = BloodlinesUIHelper.CreateButton(card, "CharterBtn", "Buy Imperial Charter (300u)", 15, _bodyFont, b1, _white, false,
                    new Vector2(0.38f, 0f), new Vector2(0.74f, 0f), new Vector2(0f, 12f), new Vector2(0f, 52f),
                    () =>
                    {
                        if (PoliticsSystem.BuyImperialCharter(state, mid, player.id, 300f, out string reason))
                            _manager.NotifyStateChanged(reason);
                        SetStatus(reason);
                        RefreshNow();
                    });
                chartBtn.button.interactable = player.gold >= 300f;

                MotionVoteEntry myPet = motion.GetLordVote(player.id);
                float myScore = PoliticsSystem.ComputeImperialAppointmentScore(state, kingdom, player,
                    myPet != null ? myPet.influenceSpent : 0f, myPet != null ? myPet.goldBid : 0f);
                BloodlinesUIHelper.CreateText(card, "MyImpScore", $"Your Score: {myScore:0.0}", 14, TextAnchor.MiddleRight,
                    BloodlinesUIHelper.GoldAccent,
                    new Vector2(0.75f, 0f), new Vector2(0.985f, 0f), new Vector2(0f, 12f), new Vector2(0f, 52f),
                    _bodyFont, FontStyle.Bold);
            }
            else if (kingdom.politicalSystem == PoliticalSystemType.MerchantRepublic)
            {
                float cardHeight = 224f;
                RectTransform card = CreateCardRow(_motionsContent, $"Motion_{motion.motionId}", cardHeight, redOutline: true);

                BloodlinesUIHelper.CreateText(card, "Title",
                    $"[SENATE SEALED AUCTION] {fiefName} ({tierStr}, {prospStr}) — {motion.daysRemaining}d left",
                    19, TextAnchor.MiddleLeft, BloodlinesUIHelper.GoldAccent,
                    new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(16f, -36f), new Vector2(-16f, -6f),
                    _displayFont, FontStyle.Normal);

                int sealedBidders = 0;
                if (motion.votes != null)
                {
                    for (int i = 0; i < motion.votes.Count; i++)
                    {
                        if (motion.votes[i] != null && motion.votes[i].optionIndex >= 0 && motion.votes[i].goldBid > 0f)
                            sealedBidders++;
                    }
                }

                MotionVoteEntry myBid = motion.GetLordVote(player.id);
                float myEscrow = myBid != null ? myBid.goldBid : 0f;
                float myInf = myBid != null ? myBid.influenceSpent : 0f;
                float myScore = myBid != null && myBid.optionIndex >= 0
                    ? PoliticsSystem.ComputeRepublicAuctionScore(state, kingdom, player, myEscrow, myInf)
                    : 0f;

                string myBidStr = myBid != null && myBid.optionIndex >= 0
                    ? $"<color=#66DD77>Escrowed {myEscrow:0}u + {myInf:0} Inf (Auction Score: {myScore:0.0})</color>"
                    : "<color=#C0C0C0>No bid submitted yet</color>";

                BloodlinesUIHelper.CreateText(card, "Info",
                    $"<b>Sealed Bids Filed:</b> {sealedBidders} Senator(s)   |   <b>Your Current Bid:</b> {myBidStr}\n" +
                    "<b>Rule:</b> Winning gold funds the Republic Treasury; <color=#66DD77>100% of losing bids are refunded</color> when the auction closes!\n" +
                    "Score = Gold Bid + (Influence x 12) + (Active Trade Charters x 80) + (Faction Allies x 50).",
                    13, TextAnchor.UpperLeft, BloodlinesUIHelper.MainWhite,
                    new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(16f, -104f), new Vector2(-16f, -38f),
                    _bodyFont, FontStyle.Normal);

                // Optional Influence commitment toggle
                int mid = motion.motionId;
                if (!_republicBidInfBonus.TryGetValue(mid, out float chosenInf))
                    chosenInf = 0f;

                BloodlinesUIHelper.CreateText(card, "InfLbl", "Optional Influence Bonus:", 13, TextAnchor.MiddleLeft,
                    BloodlinesUIHelper.GoldAccent,
                    new Vector2(0f, 1f), new Vector2(0.20f, 1f), new Vector2(16f, -144f), new Vector2(0f, -110f),
                    _bodyFont, FontStyle.Bold);

                BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
                BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;

                float[] infOpts = { 0f, 10f, 25f };
                for (int k = 0; k < infOpts.Length; k++)
                {
                    float iv = infOpts[k];
                    float x0 = 0.21f + k * 0.12f;
                    StyledButton ib = BloodlinesUIHelper.CreateButton(card, $"InfOpt_{k}", $"+{iv:0} Inf", 13, _bodyFont, b1, _white,
                        Mathf.Abs(chosenInf - iv) < 0.1f,
                        new Vector2(x0, 1f), new Vector2(x0 + 0.11f, 1f), new Vector2(0f, -144f), new Vector2(0f, -110f),
                        () =>
                        {
                            _republicBidInfBonus[mid] = iv;
                            RefreshNow();
                        });
                    ib.button.interactable = (player.influence + myInf) >= iv;
                }

                // 3 Sealed Bid Tiers: 200u, 450u, 800u
                float[] goldBids = { 200f, 450f, 800f };
                string[] bidLabels = { "Place Sealed Bid: 200u", "Place Sealed Bid: 450u", "Place Sealed Bid: 800u" };
                for (int b = 0; b < goldBids.Length; b++)
                {
                    float bidAmt = goldBids[b];
                    float x0 = 0.015f + b * 0.326f;
                    float x1 = x0 + 0.314f;
                    string lbl = chosenInf > 0f ? $"{bidLabels[b]} (+{chosenInf:0} Inf)" : bidLabels[b];
                    bool isCurrentBid = myBid != null && Mathf.Abs(myEscrow - bidAmt) < 1f;

                    StyledButton bidBtn = BloodlinesUIHelper.CreateButton(card, $"BidBtn_{b}", lbl, 14, _bodyFont, b == 2 ? b3 : b1, _white, isCurrentBid || b == 1,
                        new Vector2(x0, 0f), new Vector2(x1, 0f), new Vector2(0f, 12f), new Vector2(0f, 54f),
                        () =>
                        {
                            float infAmt = _republicBidInfBonus.TryGetValue(mid, out float v) ? v : 0f;
                            if (PoliticsSystem.SubmitRepublicBid(state, mid, player.id, bidAmt, infAmt, out string reason))
                                _manager.NotifyStateChanged(reason);
                            SetStatus(reason);
                            RefreshNow();
                        });
                    bidBtn.button.interactable = (player.gold + myEscrow) >= bidAmt && (player.influence + myInf) >= chosenInf;
                }
            }
            else
            {
                // FeudalMonarchy (or default council nominee vote)
                float cardHeight = 82f + Mathf.Max(1, nomCount) * 58f;
                RectTransform card = CreateCardRow(_motionsContent, $"Motion_{motion.motionId}", cardHeight, redOutline: true);

                BloodlinesUIHelper.CreateText(card, "Title",
                    $"[FEUDAL COUNCIL GRANT] {fiefName} ({tierStr}, {prospStr}) — {motion.daysRemaining}d left",
                    19, TextAnchor.MiddleLeft, BloodlinesUIHelper.GoldAccent,
                    new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(16f, -36f), new Vector2(-16f, -6f),
                    _displayFont, FontStyle.Normal);

                BloodlinesUIHelper.CreateText(card, "Sub",
                    "Vote for a nominee (0 Inf) or spend +15 Influence to rally council backing." +
                    (player.isRuler ? " As Sovereign, you may invoke Royal Veto (-18 relation with overruled lords)." : ""),
                    13, TextAnchor.MiddleLeft, BloodlinesUIHelper.MutedGrey,
                    new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(16f, -60f), new Vector2(-16f, -36f),
                    _bodyFont, FontStyle.Italic);

                // Compute tallies
                float[] tallies = new float[Mathf.Max(1, nomCount)];
                float totalWeight = 0f;
                if (motion.votes != null)
                {
                    for (int v = 0; v < motion.votes.Count; v++)
                    {
                        MotionVoteEntry entry = motion.votes[v];
                        if (entry == null || entry.optionIndex < 0 || entry.optionIndex >= nomCount) continue;
                        tallies[entry.optionIndex] += entry.weight;
                        totalWeight += entry.weight;
                    }
                }

                MotionVoteEntry playerVote = motion.GetLordVote(player.id);
                BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
                BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;
                int mid = motion.motionId;
                bool isSovereign = player.isRuler && kingdom.rulerLordId == player.id;

                for (int n = 0; n < nomCount; n++)
                {
                    int nomIdx = n;
                    LordState nom = state.GetLord(motion.nomineeLordIds[n]);
                    if (nom == null) continue;

                    float topY = -66f - n * 58f;
                    bool playerPickedThis = playerVote != null && playerVote.optionIndex == nomIdx;
                    RectTransform row = CreateInnerStrip(card, $"FeudalNom_{n}", topY - 52f, topY,
                        playerPickedThis ? new Color(0.26f, 0.10f, 0.08f, 0.92f) : new Color(0.12f, 0.12f, 0.12f, 0.85f));

                    float warContrib = fief != null ? fief.GetWarContribution(nom.id) : 0f;
                    float pct = totalWeight > 0.01f ? (tallies[n] / totalWeight) * 100f : 0f;
                    string youTag = nom.isPlayer ? " <color=#E8C257>(YOU)</color>" : string.Empty;
                    string pickedTag = playerPickedThis ? " <color=#66DD77>[YOUR VOTE]</color>" : string.Empty;

                    float infoRight = isSovereign ? 0.50f : 0.62f;
                    BloodlinesUIHelper.CreateText(row, "Info",
                        $"<b>{nom.FullTitle(kingdom.politicalSystem)}</b>{youTag}{pickedTag}\n" +
                        $"<color=#C0C0C0>War Contrib: {warContrib:0}  |  Votes: {tallies[n]:0.0} ({pct:0}%)</color>",
                        13, TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                        new Vector2(0f, 0f), new Vector2(infoRight, 1f), new Vector2(12f, 2f), new Vector2(-4f, -2f),
                        _bodyFont, FontStyle.Normal);

                    float btnW = isSovereign ? 0.155f : 0.18f;
                    float xVote = infoRight + 0.01f;
                    BloodlinesUIHelper.CreateButton(row, $"Vote_{n}", "Vote (0 Inf)", 13, _bodyFont, b1, _white, playerPickedThis && (playerVote == null || playerVote.influenceSpent < 1f),
                        new Vector2(xVote, 0.14f), new Vector2(xVote + btnW, 0.86f), Vector2.zero, Vector2.zero,
                        () =>
                        {
                            if (PoliticsSystem.CastVote(state, mid, player.id, nomIdx, 0f, out string reason))
                                _manager.NotifyStateChanged(reason);
                            SetStatus(reason);
                            RefreshNow();
                        });

                    float xBack = xVote + btnW + 0.008f;
                    float existingOnThis = playerPickedThis && playerVote != null ? playerVote.influenceSpent : 0f;
                    float priorInfTotal = playerVote != null ? playerVote.influenceSpent : 0f;
                    float targetBackInf = existingOnThis + 15f;

                    StyledButton backBtn = BloodlinesUIHelper.CreateButton(row, $"Back_{n}", "Back (+15 Inf)", 13, _bodyFont, b1, _white, playerPickedThis && existingOnThis >= 15f,
                        new Vector2(xBack, 0.14f), new Vector2(xBack + btnW, 0.86f), Vector2.zero, Vector2.zero,
                        () =>
                        {
                            if (PoliticsSystem.CastVote(state, mid, player.id, nomIdx, targetBackInf, out string reason))
                                _manager.NotifyStateChanged(reason);
                            SetStatus(reason);
                            RefreshNow();
                        });
                    backBtn.button.interactable = (player.influence + priorInfTotal) >= targetBackInf;

                    if (isSovereign)
                    {
                        float xVeto = xBack + btnW + 0.008f;
                        BloodlinesUIHelper.CreateButton(row, $"Veto_{n}", "Royal Veto", 13, _bodyFont, b3, _white, true,
                            new Vector2(xVeto, 0.14f), new Vector2(0.99f, 0.86f), Vector2.zero, Vector2.zero,
                            () =>
                            {
                                if (PoliticsSystem.RulerVetoOverride(state, mid, player.id, nomIdx, out string reason))
                                    _manager.NotifyStateChanged(reason);
                                SetStatus(reason);
                                RefreshNow();
                            });
                    }
                }
            }
        }

        private void BuildYesNoMotionCard(CampaignState state, LordState player, KingdomState kingdom, PoliticalMotion motion)
        {
            RectTransform card = CreateCardRow(_motionsContent, $"YesNo_{motion.motionId}", 142f, redOutline: false);

            LordState proposer = state.GetLord(motion.proposerLordId);
            string propName = proposer != null ? proposer.name : "Council";

            BloodlinesUIHelper.CreateText(card, "Title",
                $"[{motion.motionType}] {motion.summary}  —  {motion.daysRemaining}d remaining",
                17, TextAnchor.MiddleLeft, BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(16f, -34f), new Vector2(-16f, -6f),
                _bodyFont, FontStyle.Bold);

            float yesW = 0f;
            float noW = 0f;
            if (motion.votes != null)
            {
                for (int i = 0; i < motion.votes.Count; i++)
                {
                    MotionVoteEntry v = motion.votes[i];
                    if (v == null) continue;
                    if (v.optionIndex == 1) yesW += v.weight;
                    else noW += v.weight;
                }
            }
            float totalW = yesW + noW;
            float yesFrac = totalW > 0.001f ? yesW / totalW : 0.5f;

            MotionVoteEntry myVote = motion.GetLordVote(player.id);
            string myVoteTxt = myVote == null
                ? "Not yet voted"
                : $"{(myVote.optionIndex == 1 ? "<color=#66DD77>YES</color>" : "<color=#EE4444>NO</color>")} (Weight {myVote.weight:0.0}, {myVote.influenceSpent:0} Inf spent)";

            BloodlinesUIHelper.CreateText(card, "Sub",
                $"Proposed by {propName}   |   YES: <color=#66DD77>{yesW:0.0}</color> vs NO: <color=#EE4444>{noW:0.0}</color>   |   Your Ballot: {myVoteTxt}",
                13, TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(16f, -60f), new Vector2(-16f, -36f),
                _bodyFont, FontStyle.Normal);

            // Live Yes vs No Split Bar
            GameObject barBg = new GameObject("SplitBarBg");
            barBg.transform.SetParent(card, false);
            RectTransform barRt = barBg.AddComponent<RectTransform>();
            barRt.anchorMin = new Vector2(0.015f, 1f);
            barRt.anchorMax = new Vector2(0.985f, 1f);
            barRt.offsetMin = new Vector2(0f, -84f);
            barRt.offsetMax = new Vector2(0f, -66f);
            Image noImg = barBg.AddComponent<Image>();
            noImg.sprite = _white;
            noImg.color = new Color(0.58f, 0.11f, 0.09f, 0.95f);

            GameObject yesGo = new GameObject("YesFill");
            yesGo.transform.SetParent(barRt, false);
            RectTransform yesRt = yesGo.AddComponent<RectTransform>();
            yesRt.anchorMin = Vector2.zero;
            yesRt.anchorMax = new Vector2(Mathf.Clamp01(yesFrac), 1f);
            yesRt.offsetMin = Vector2.zero;
            yesRt.offsetMax = Vector2.zero;
            Image yesImg = yesGo.AddComponent<Image>();
            yesImg.sprite = _white;
            yesImg.color = new Color(0.24f, 0.64f, 0.30f, 0.95f);

            // 50% Center Threshold Tick
            GameObject tick = new GameObject("MidTick");
            tick.transform.SetParent(barRt, false);
            RectTransform tickRt = tick.AddComponent<RectTransform>();
            tickRt.anchorMin = new Vector2(0.5f, 0f);
            tickRt.anchorMax = new Vector2(0.5f, 1f);
            tickRt.offsetMin = new Vector2(-1f, -2f);
            tickRt.offsetMax = new Vector2(1f, 2f);
            Image tickImg = tick.AddComponent<Image>();
            tickImg.sprite = _white;
            tickImg.color = BloodlinesUIHelper.GoldAccent;

            // Vote Buttons
            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            int mid = motion.motionId;
            bool votedYes = myVote != null && myVote.optionIndex == 1;
            bool votedNo = myVote != null && myVote.optionIndex == 0;
            float priorInf = myVote != null ? myVote.influenceSpent : 0f;

            BloodlinesUIHelper.CreateButton(card, "VoteYes", "Vote YES", 14, _bodyFont, b1, _white, votedYes,
                new Vector2(0.015f, 0f), new Vector2(0.32f, 0f), new Vector2(0f, 10f), new Vector2(0f, 48f),
                () =>
                {
                    float keepInf = votedYes ? priorInf : 0f;
                    if (PoliticsSystem.CastVote(state, mid, player.id, 1, keepInf, out string reason))
                        _manager.NotifyStateChanged(reason);
                    SetStatus(reason);
                    RefreshNow();
                });

            BloodlinesUIHelper.CreateButton(card, "VoteNo", "Vote NO", 14, _bodyFont, b1, _white, votedNo,
                new Vector2(0.34f, 0f), new Vector2(0.645f, 0f), new Vector2(0f, 10f), new Vector2(0f, 48f),
                () =>
                {
                    float keepInf = votedNo ? priorInf : 0f;
                    if (PoliticsSystem.CastVote(state, mid, player.id, 0, keepInf, out string reason))
                        _manager.NotifyStateChanged(reason);
                    SetStatus(reason);
                    RefreshNow();
                });

            int boostOpt = myVote != null ? myVote.optionIndex : 1;
            string boostSide = boostOpt == 1 ? "YES" : "NO";
            float newInf = priorInf + 15f;
            StyledButton boostBtn = BloodlinesUIHelper.CreateButton(card, "BoostInf", $"Spend +15 Inf ({boostSide})", 14, _bodyFont, b1, _white, priorInf > 0f,
                new Vector2(0.665f, 0f), new Vector2(0.985f, 0f), new Vector2(0f, 10f), new Vector2(0f, 48f),
                () =>
                {
                    if (PoliticsSystem.CastVote(state, mid, player.id, boostOpt, newInf, out string reason))
                        _manager.NotifyStateChanged(reason);
                    SetStatus(reason);
                    RefreshNow();
                });
            boostBtn.button.interactable = (player.influence + priorInf) >= newInf;
        }

    }
}
