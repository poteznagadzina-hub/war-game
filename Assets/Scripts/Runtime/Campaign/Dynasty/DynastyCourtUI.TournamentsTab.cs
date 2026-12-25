using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace WarGame.Campaign
{
    public partial class DynastyCourtUI
    {
        private void BuildTournamentsSubTab(CampaignState state, RectTransform root)
        {
            BloodlinesUIHelper.CreateScrollView(root, "TournamentScroll", 8f,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, out RectTransform content);

            TournamentEngine.EnsureSeasonalCalendar(state, _manager.World, _manager.Sim?.Rng);
            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;

            // Competitor selector: Player OR any eligible 14+ child
            List<DynastyCharacter> elig = TournamentEngine.GetEligibleCompetitors(state, state.playerLordId);
            if (elig.Count > 0 && !elig.Exists(c => c.charId == _selectedTourneyCompetitorId))
                _selectedTourneyCompetitorId = elig[0].charId;
            DynastyCharacter chosenComp = state.dynasty.GetCharacter(_selectedTourneyCompetitorId);

            RectTransform compBar = CreateBox(content, "CompetitorBar", 44f, new Color(0.11f, 0.11f, 0.13f, 0.94f));
            BloodlinesUIHelper.CreateText(compBar, "Lbl",
                $"<b>Selected Competitor:</b> {(chosenComp != null ? $"{chosenComp.FullName} (Age {chosenComp.age}, M:{chosenComp.martial} V:{chosenComp.valor} D:{chosenComp.diplomacy})" : "None eligible (healthy 14+ required)")}",
                11, TextAnchor.MiddleLeft, ColGold,
                new Vector2(0.02f, 0f), new Vector2(0.74f, 1f), Vector2.zero, Vector2.zero, _bodyFont, FontStyle.Bold);
            if (elig.Count > 1)
            {
                BloodlinesUIHelper.CreateButton(compBar, "CycleComp", "Switch (14+) ↻", 10, _bodyFont, b1, _white, false,
                    new Vector2(0.76f, 0.16f), new Vector2(0.98f, 0.84f), Vector2.zero, Vector2.zero,
                    () =>
                    {
                        int idx = elig.FindIndex(c => c.charId == _selectedTourneyCompetitorId);
                        _selectedTourneyCompetitorId = elig[(idx + 1) % elig.Count].charId;
                        RefreshNow();
                    });
            }

            AddSectionHeader(content, "Seasonal Regional Tournaments (Flat Fee • Fixed Prize Pool • No Betting)");
            List<TournamentState> tourneys = state.dynasty.tournaments;
            if (tourneys == null || tourneys.Count == 0)
            {
                AddSimpleLine(content, "No regional tournaments scheduled yet.", 28f);
                return;
            }

            for (int i = tourneys.Count - 1; i >= 0; i--)
            {
                TournamentState t = tourneys[i];
                if (t == null || t.status == TournamentStatus.Expired) continue;
                BuildTournamentCard(state, content, t, chosenComp, b1, b3);
            }
        }

        private void BuildTournamentCard(
            CampaignState state,
            RectTransform parent,
            TournamentState t,
            DynastyCharacter chosenComp,
            BloodlinesButtonSprites b1,
            BloodlinesButtonSprites b3)
        {
            int daysLeft = Mathf.Max(0, t.closesDay - state.totalDays);
            string flavorName = TournamentEngine.GetFlavorLabel(t.flavor);
            string flavorDesc = TournamentEngine.GetFlavorSummary(t.flavor);
            bool expanded = _selectedTournamentId == t.tournamentId || t.status == TournamentStatus.InProgress;
            float height = expanded ? 186f : 82f;

            RectTransform card = CreateBox(parent, $"Tourney_{t.tournamentId}", height, new Color(0.12f, 0.10f, 0.08f, 0.94f));
            string sponsorNote = t.flavor == TournamentFlavor.MerchantCivicGames ? " + Sponsor Bonus" : "";
            BloodlinesUIHelper.CreateText(card, "Info",
                $"<b>{t.title}</b>  <color=#E8C257>[{t.status}]</color>  •  {t.hostCityName}\n" +
                $"<size=10>{flavorName}: {flavorDesc}\nFee: {t.entryFeeGold:0}u  |  Fixed Prize: {t.prizePoolGold:0}u{sponsorNote}  |  Closes in {daysLeft}d</size>",
                11, TextAnchor.UpperLeft, BloodlinesUIHelper.MainWhite,
                new Vector2(0.02f, 1f), new Vector2(0.68f, 1f), new Vector2(0f, -68f), new Vector2(0f, -6f), _bodyFont, FontStyle.Normal);

            if (t.status == TournamentStatus.Open)
            {
                int tid = t.tournamentId;
                bool compUnavailable = chosenComp == null || DynastySystem.IsCharacterUnavailable(state, chosenComp.charId, includeWounded: true);
                StyledButton enterBtn = BloodlinesUIHelper.CreateButton(card, "EnterBtn",
                    compUnavailable ? "Unavailable" : "Enter Tournament", 11, _bodyFont, b3, _white, !compUnavailable,
                    new Vector2(0.70f, 1f), new Vector2(0.98f, 1f), new Vector2(0f, -52f), new Vector2(0f, -14f),
                    () =>
                    {
                        if (chosenComp == null) { SetFeedback("No eligible healthy competitor (14+)."); return; }
                        bool ok = TournamentEngine.EnterTournament(state, tid, chosenComp.charId, _manager.Sim?.Rng, out string msg);
                        if (ok) _selectedTournamentId = tid;
                        SetFeedback(msg);
                    });
                if (enterBtn?.button != null) enterBtn.button.interactable = !compUnavailable;
            }
            else if (t.status == TournamentStatus.InProgress)
            {
                int tid = t.tournamentId;
                BloodlinesUIHelper.CreateButton(card, "PlayBoutBtn", "Play Pass-of-Arms", 11, _bodyFont, b3, _white, true,
                    new Vector2(0.70f, 1f), new Vector2(0.98f, 1f), new Vector2(0f, -40f), new Vector2(0f, -8f),
                    () => _manager?.OpenTournamentMiniGame(tid));

                BloodlinesUIHelper.CreateButton(card, "AutoBoutBtn", "Auto-Resolve Bout", 10, _bodyFont, b1, _white, false,
                    new Vector2(0.70f, 1f), new Vector2(0.98f, 1f), new Vector2(0f, -72f), new Vector2(0f, -44f),
                    () =>
                    {
                        TournamentEngine.AutoResolveNextPlayerBout(state, tid, _manager.Sim?.Rng, out PassOfArmsSession sess, out bool done);
                        string msg = sess != null ? $"Auto-resolved: {sess.lastPassSummary}" : "No bout available.";
                        if (done) msg += t.championCharId == t.enteredCharId ? $" Champion! Prize +{t.prizePoolGold:0}u!" : $" Eliminated (Winner: {t.championName}).";
                        SetFeedback(msg);
                    });
            }
            else if (t.status == TournamentStatus.Completed && t.championCharId == t.enteredCharId && !t.victoryDedicated)
            {
                List<ActiveCourtshipRecord> courts = CourtshipEngine.GetActiveCourtshipsForHouse(state, state.playerLordId);
                if (courts.Count > 0)
                {
                    int tid = t.tournamentId;
                    int cid = courts[0].courtshipId;
                    DynastyCharacter p = state.dynasty.GetCharacter(courts[0].prospectCharId);
                    BloodlinesUIHelper.CreateButton(card, "DedicateBtn", $"Dedicate to {p?.firstName ?? "Prospect"}", 10, _bodyFont, b3, _white, true,
                        new Vector2(0.68f, 1f), new Vector2(0.98f, 1f), new Vector2(0f, -52f), new Vector2(0f, -14f),
                        () =>
                        {
                            TournamentEngine.DedicateVictory(state, tid, cid, out _, out _, out string msg);
                            SetFeedback(msg);
                        });
                }
            }

            if (expanded)
            {
                BuildCompactBracketView(t, card);
            }
        }

        private void BuildCompactBracketView(TournamentState t, RectTransform card)
        {
            t.EnsureLists();
            string[] rNames = { "QF", "SF", "FINAL" };
            for (int r = 0; r < 3; r++)
            {
                float x0 = 0.02f + r * 0.325f;
                float x1 = x0 + 0.31f;
                var sb = new System.Text.StringBuilder();
                sb.Append($"<b>{rNames[r]}</b>\n");
                for (int i = 0; i < t.bouts.Count; i++)
                {
                    TournamentBout b = t.bouts[i];
                    if (b == null || b.roundIndex != r) continue;
                    string a = b.compAId != -1 ? (t.GetCompetitor(b.compAId)?.displayName ?? "?") : "TBD";
                    string c = b.compBId != -1 ? (t.GetCompetitor(b.compBId)?.displayName ?? "?") : "TBD";
                    string w = b.completed ? $" <color=#78D872>→ {(t.GetCompetitor(b.winnerCharId)?.displayName ?? "")}</color>" : "";
                    sb.Append($"<size=9>{ShortName(a)} v {ShortName(c)}{w}</size>\n");
                }
                BloodlinesUIHelper.CreateText(card, $"BracketR_{r}", sb.ToString(), 10, TextAnchor.UpperLeft,
                    BloodlinesUIHelper.MainWhite,
                    new Vector2(x0, 0f), new Vector2(x1, 1f), new Vector2(0f, 6f), new Vector2(0f, -76f), _bodyFont, FontStyle.Normal);
            }
        }

        private static string ShortName(string s)
        {
            if (string.IsNullOrEmpty(s)) return "?";
            int sp = s.IndexOf(' ');
            return sp > 0 && sp <= 10 ? s.Substring(0, sp) : (s.Length > 10 ? s.Substring(0, 10) : s);
        }
    }
}
