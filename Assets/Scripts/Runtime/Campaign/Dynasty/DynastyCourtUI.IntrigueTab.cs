using System;
using UnityEngine;
using UnityEngine.UI;

namespace WarGame.Campaign
{
    public partial class DynastyCourtUI
    {
        private void BuildIntrigueTab(CampaignState state, RectTransform root)
        {
            BloodlinesUIHelper.CreateScrollView(root, "IntrigueScroll", 7f,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, out RectTransform content);

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;

            // 0. Spy Networks & Counter-Intelligence
            BuildSpyNetworksSection(state, content);

            // 1. Plot Composer
            AddSectionHeader(content, "Scheme Composer");
            DynastyCharacter target = state.dynasty.GetCharacter(_composePlotTargetId > 0 ? _composePlotTargetId : _selectedCharId);
            if (target != null && target.charId == state.dynasty.GetHouseHead(state.playerLordId)?.charId)
                target = null;

            RectTransform comp = CreateBox(content, "PlotComposer", 72f, new Color(0.14f, 0.08f, 0.10f, 0.92f));
            BloodlinesUIHelper.CreateText(comp, "Lbl",
                $"<b>Plot:</b> {_composePlotKind}   |   <b>Target:</b> {(target != null ? target.FullName : "Select a noble")}",
                12, TextAnchor.UpperLeft, BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 0.50f), new Vector2(1f, 1f), new Vector2(10f, 0f), new Vector2(-10f, -6f), _bodyFont, FontStyle.Normal);

            PlotKind[] kinds = { PlotKind.Blackmail, PlotKind.Slander, PlotKind.Assassination, PlotKind.Defection, PlotKind.Sabotage, PlotKind.BreakAlliance, PlotKind.RescuePrisoner };
            float btnW = 0.75f / kinds.Length;
            for (int i = 0; i < kinds.Length; i++)
            {
                PlotKind pk = kinds[i];
                float x0 = i * btnW;
                string shortLbl = pk == PlotKind.RescuePrisoner ? "Rescue" : pk.ToString();
                BloodlinesUIHelper.CreateButton(comp, $"PK_{pk}", shortLbl, 9, _bodyFont, b1, _white, _composePlotKind == pk,
                    new Vector2(x0, 0.08f), new Vector2(x0 + btnW - 0.004f, 0.46f), new Vector2(4f, 0f), new Vector2(-2f, 0f),
                    () => { _composePlotKind = pk; RefreshNow(); });
            }

            BloodlinesUIHelper.CreateButton(comp, "StartPlotBtn", "Launch Plot", 12, _bodyFont, b3, _white, true,
                new Vector2(0.77f, 0.08f), new Vector2(0.99f, 0.46f), Vector2.zero, Vector2.zero,
                () =>
                {
                    if (target == null) { SetFeedback("Select a living noble target first."); return; }
                    int secK = -1;
                    if (state.kingdoms != null)
                    {
                        for (int k = 0; k < state.kingdoms.Count; k++)
                            if (state.kingdoms[k] != null && state.kingdoms[k].id != target.kingdomId) { secK = state.kingdoms[k].id; break; }
                    }
                    IntrigueAndSecretsEngine.StartPlot(state, state.playerLordId, _composePlotKind, target.charId, secK, out _, out string msg);
                    SetFeedback(msg);
                });

            // 2. Active Plots
            AddSectionHeader(content, "Active Plots");
            int activePlotCount = 0;
            for (int i = 0; i < state.dynasty.plots.Count; i++)
            {
                IntriguePlot p = state.dynasty.plots[i];
                if (p == null || !p.isActive) continue;
                activePlotCount++;
                int pid = p.plotId;

                RectTransform row = CreateBox(content, $"Plot_{pid}", 66f, new Color(0.11f, 0.09f, 0.11f, 0.92f));
                BloodlinesUIHelper.CreateText(row, "Info", $"<b>{p.summary}</b>", 12, TextAnchor.UpperLeft,
                    ColGold, new Vector2(0f, 0.56f), new Vector2(0.62f, 1f), new Vector2(10f, 0f), new Vector2(-4f, -4f),
                    _bodyFont, FontStyle.Normal);

                Image progBar = BloodlinesUIHelper.CreateProgressBar(row, "Prog", _theme, _white,
                    new Vector2(0.02f, 0.30f), new Vector2(0.30f, 0.52f), Vector2.zero, Vector2.zero, false, ColGreen);
                progBar.fillAmount = Mathf.Clamp01(p.progress / 100f);

                Image secBar = BloodlinesUIHelper.CreateProgressBar(row, "Sec", _theme, _white,
                    new Vector2(0.32f, 0.30f), new Vector2(0.60f, 0.52f), Vector2.zero, Vector2.zero, false, ColPurple);
                secBar.fillAmount = Mathf.Clamp01(p.secrecy / 100f);

                BloodlinesUIHelper.CreateText(row, "Meters", $"Progress {p.progress:0}%   |   Secrecy {p.secrecy:0}%",
                    10, TextAnchor.MiddleLeft, BloodlinesUIHelper.MutedGrey,
                    new Vector2(0.02f, 0.02f), new Vector2(0.60f, 0.28f), Vector2.zero, Vector2.zero, _bodyFont, FontStyle.Normal);

                IntriguePlot capturedPlot = p;
                StyledButton strikeBtn = BloodlinesUIHelper.CreateButton(row, "Strike", "Strike", 11, _bodyFont, b3, _white, true,
                    new Vector2(0.62f, 0.22f), new Vector2(0.74f, 0.78f), Vector2.zero, Vector2.zero,
                    () => { IntrigueAndSecretsEngine.ExecutePlot(state, _manager.World, state.playerLordId, pid, _manager.Sim?.Rng, out string msg); SetFeedback(msg); });
                TooltipTrigger.AttachDynamic(strikeBtn.button.gameObject, () => MathBreakdownBuilder.BuildIntrigueOdds(state, capturedPlot));

                BloodlinesUIHelper.CreateButton(row, "Expose", "Expose", 11, _bodyFont, b1, _white, false,
                    new Vector2(0.75f, 0.22f), new Vector2(0.87f, 0.78f), Vector2.zero, Vector2.zero,
                    () => { IntrigueAndSecretsEngine.ExposePlot(state, _manager.World, state.playerLordId, pid, out string msg); SetFeedback(msg); });

                BloodlinesUIHelper.CreateButton(row, "Abort", "Abort", 11, _bodyFont, b1, _white, false,
                    new Vector2(0.88f, 0.22f), new Vector2(0.99f, 0.78f), Vector2.zero, Vector2.zero,
                    () => { IntrigueAndSecretsEngine.AbortPlot(state, pid, out string msg); SetFeedback(msg); });
            }
            if (activePlotCount == 0)
                AddSimpleLine(content, "No active plots in motion.", 24f);

            // 3. Secrets & Scandals
            AddSectionHeader(content, "Secrets & Leverage");
            if (state.dynasty.secrets.Count == 0)
            {
                AddSimpleLine(content, "No court secrets uncovered yet. Host a Ball or Flirt to stir intrigue.", 24f);
                return;
            }

            for (int i = state.dynasty.secrets.Count - 1; i >= 0; i--)
            {
                SecretRecord s = state.dynasty.secrets[i];
                if (s == null) continue;
                int sid = s.secretId;

                RectTransform row = CreateBox(content, $"Sec_{sid}", 62f, new Color(0.12f, 0.10f, 0.09f, 0.92f));
                string tag = s.isExposed ? "<color=#F05A4A>[Exposed]</color>" : (s.isHushed ? "<color=#999>[Hushed]</color>" : (s.isDiscovered ? "<color=#E8C257>[Known]</color>" : "<color=#B088F0>[Hidden]</color>"));
                BloodlinesUIHelper.CreateText(row, "Txt", $"<b>{s.kind}</b> {tag}\n<size=11>{s.summary}</size>",
                    11, TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                    new Vector2(0f, 0f), new Vector2(0.56f, 1f), new Vector2(10f, 2f), new Vector2(-4f, -2f), _bodyFont, FontStyle.Normal);

                BloodlinesUIHelper.CreateButton(row, "Expose", "Expose", 10, _bodyFont, b3, _white, false,
                    new Vector2(0.57f, 0.22f), new Vector2(0.67f, 0.78f), Vector2.zero, Vector2.zero,
                    () => { IntrigueAndSecretsEngine.HandleSecretAction(state, _manager.World, state.playerLordId, sid, "Expose", _manager.Sim?.Rng, out string msg); SetFeedback(msg); });

                BloodlinesUIHelper.CreateButton(row, "Hush", "Hush 90u", 10, _bodyFont, b1, _white, false,
                    new Vector2(0.68f, 0.22f), new Vector2(0.78f, 0.78f), Vector2.zero, Vector2.zero,
                    () => { IntrigueAndSecretsEngine.HandleSecretAction(state, _manager.World, state.playerLordId, sid, "Hush", _manager.Sim?.Rng, out string msg); SetFeedback(msg); });

                BloodlinesUIHelper.CreateButton(row, "Blackmail", "Blackmail", 10, _bodyFont, b1, _white, false,
                    new Vector2(0.79f, 0.22f), new Vector2(0.89f, 0.78f), Vector2.zero, Vector2.zero,
                    () => { IntrigueAndSecretsEngine.HandleSecretAction(state, _manager.World, state.playerLordId, sid, "Blackmail", _manager.Sim?.Rng, out string msg); SetFeedback(msg); });

                if (s.kind == SecretKind.BastardParentage)
                {
                    BloodlinesUIHelper.CreateButton(row, "Legitimize", "Legit.", 9, _bodyFont, b1, _white, true,
                        new Vector2(0.90f, 0.52f), new Vector2(0.99f, 0.90f), Vector2.zero, Vector2.zero,
                        () => { IntrigueAndSecretsEngine.HandleSecretAction(state, _manager.World, state.playerLordId, sid, "Legitimize", _manager.Sim?.Rng, out string msg); SetFeedback(msg); });
                    BloodlinesUIHelper.CreateButton(row, "Disown", "Disown", 9, _bodyFont, b3, _white, false,
                        new Vector2(0.90f, 0.10f), new Vector2(0.99f, 0.48f), Vector2.zero, Vector2.zero,
                        () => { IntrigueAndSecretsEngine.HandleSecretAction(state, _manager.World, state.playerLordId, sid, "Disown", _manager.Sim?.Rng, out string msg); SetFeedback(msg); });
                }
            }
        }
    }
}
