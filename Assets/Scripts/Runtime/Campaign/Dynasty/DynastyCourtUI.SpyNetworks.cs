using UnityEngine;
using UnityEngine.UI;

namespace WarGame.Campaign
{
    public partial class DynastyCourtUI
    {
        private void BuildSpyNetworksSection(CampaignState state, RectTransform content)
        {
            LordState player = state.GetPlayerLord();
            if (player == null) return;

            if (!IsProgressiveTabUnlocked(ProgressiveTabId.SpyNetworks))
            {
                AddSectionHeader(content, "Spy Networks & Counter-Intelligence (Locked)");
                RectTransform lockedBox = CreateBox(content, "SpyLockedBox", 38f, new Color(0.09f, 0.09f, 0.10f, 0.65f));
                Text lockedTxt = BloodlinesUIHelper.CreateText(lockedBox, "LockedLbl",
                    CampaignAlertEvaluator.TooltipSpyNetworks, 11, TextAnchor.MiddleLeft,
                    new Color(0.62f, 0.62f, 0.62f, 0.85f),
                    Vector2.zero, Vector2.one, new Vector2(10f, 0f), new Vector2(-10f, 0f),
                    _bodyFont, FontStyle.Italic);
                lockedTxt.raycastTarget = false;
                UIHoverTooltipTrigger.Attach(lockedBox.gameObject, CampaignAlertEvaluator.TooltipSpyNetworks);
                return;
            }
            CampaignAlertEvaluator.MarkTabSeenUnlocked(state, ProgressiveTabId.SpyNetworks);

            CampaignIntelEngine.EnsureInitialized(state, _manager?.World);
            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;

            int activeNets = SpyNetworkEngine.CountActiveNetworks(state, player.kingdomId);
            int maxNets = SpyNetworkEngine.GetMaxNetworksForLord(state, player.id);
            float intriguePts = HouseCouncilAndManorEngine.ComputeCouncilBonuses(state, player.id).intriguePts;
            int pendingReports = CampaignIntelEngine.GetPendingReportCount(state, player.kingdomId);
            CounterIntelPosture curPosture = SpyNetworkEngine.GetCounterIntelPosture(state, player.kingdomId);

            AddSectionHeader(content, "Spy Networks & Counter-Intelligence");

            // Header bar: capacity, Council Cunning, pending couriers, Counter-Intel posture toggle
            RectTransform ctrlBox = CreateBox(content, "SpySummaryBox", 62f, new Color(0.11f, 0.09f, 0.14f, 0.94f));
            BloodlinesUIHelper.CreateText(ctrlBox, "Summary",
                $"<b>Networks:</b> {activeNets}/{maxNets}   |   <b>Council Cunning:</b> {intriguePts:0.0}   |   " +
                $"<b>Incoming Couriers:</b> {pendingReports}\n" +
                $"<size=10><color=#A8A29A>Tier Unlocks: 25+ Border Fiefs/Markets  •  55+ Inland/Capital/All Markets  •  80+ Enemy Armies</color></size>",
                11, TextAnchor.UpperLeft, BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 0.44f), new Vector2(0.66f, 1f), new Vector2(10f, 0f), new Vector2(-4f, -6f), _bodyFont, FontStyle.Normal);

            BloodlinesUIHelper.CreateText(ctrlBox, "PostureLbl", "<b>Counter-Intel Posture</b>",
                10, TextAnchor.UpperRight, ColGold,
                new Vector2(0.67f, 0.58f), new Vector2(0.99f, 0.96f), Vector2.zero, new Vector2(-8f, -4f), _bodyFont, FontStyle.Normal);

            CounterIntelPosture[] postures = { CounterIntelPosture.Passive, CounterIntelPosture.Vigilant, CounterIntelPosture.Purge };
            string[] postLabels = { "Passive (0u)", "Vigilant (10u)", "Purge (22u)" };
            for (int i = 0; i < postures.Length; i++)
            {
                CounterIntelPosture captured = postures[i];
                float x0 = 0.67f + i * 0.106f;
                BloodlinesUIHelper.CreateButton(ctrlBox, $"CI_{captured}", postLabels[i], 9, _bodyFont, b1, _white, curPosture == captured,
                    new Vector2(x0, 0.10f), new Vector2(x0 + 0.102f, 0.52f), Vector2.zero, Vector2.zero,
                    () =>
                    {
                        SpyNetworkEngine.SetCounterIntelPosture(state, player.kingdomId, captured);
                        SetFeedback($"Counter-Intel posture set to {captured}.");
                    });
            }

            if (state.kingdoms == null) return;
            for (int i = 0; i < state.kingdoms.Count; i++)
            {
                KingdomState tgt = state.kingdoms[i];
                if (tgt == null || tgt.id == player.kingdomId) continue;

                int tgtId = tgt.id;
                SpyNetworkState net = SpyNetworkEngine.GetNetwork(state, player.kingdomId, tgtId);
                bool active = net != null && net.isActive;
                float strength = net != null ? net.strength : 0f;
                float growth = SpyNetworkEngine.ComputeDailyGrowth(state, player.kingdomId, tgtId);

                RectTransform row = CreateBox(content, $"SpyNet_{tgtId}", active ? 92f : 48f,
                    active ? new Color(0.12f, 0.10f, 0.14f, 0.92f) : new Color(0.09f, 0.09f, 0.10f, 0.86f));

                if (!active)
                {
                    BloodlinesUIHelper.CreateText(row, "Name",
                        $"<b>{tgt.name}</b>   <color=#8E8A84>[No Network]</color>" +
                        (strength > 1f ? $"  (Residual: {strength:0})" : ""),
                        12, TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                        new Vector2(0f, 0f), new Vector2(0.74f, 1f), new Vector2(10f, 0f), Vector2.zero, _bodyFont, FontStyle.Normal);

                    BloodlinesUIHelper.CreateButton(row, "DeployBtn", $"Deploy ({SpyNetworkEngine.DeployGoldCost:0}u)", 11, _bodyFont, b3, _white, false,
                        new Vector2(0.76f, 0.18f), new Vector2(0.985f, 0.82f), Vector2.zero, Vector2.zero,
                        () =>
                        {
                            SpyNetworkEngine.DeployNetwork(state, player.id, tgtId, out _, out string msg);
                            SetFeedback(msg);
                        });
                    continue;
                }

                string t25 = net.HasBorderTier ? "<color=#78D872>[25+]</color>" : "<color=#666>[25]</color>";
                string t55 = net.HasInlandTier ? "<color=#78D872>[55+]</color>" : "<color=#666>[55]</color>";
                string t80 = net.HasMovementTier ? "<color=#78D872>[80+]</color>" : "<color=#666>[80]</color>";
                float riskPct = SpyNetworkEngine.GetCounterIntelDiscoveryChance(state, net) * 100f;

                BloodlinesUIHelper.CreateText(row, "Hdr",
                    $"<b>{tgt.name}</b>  {t25} {t55} {t80}   |   +{growth:0.0}/d   |   <color=#E8A860>Risk {riskPct:0.0}%/d</color>",
                    11, TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                    new Vector2(0f, 0.64f), new Vector2(0.78f, 0.96f), new Vector2(10f, 0f), Vector2.zero, _bodyFont, FontStyle.Normal);

                Image bar = BloodlinesUIHelper.CreateProgressBar(row, "StrBar", _theme, _white,
                    new Vector2(0.02f, 0.44f), new Vector2(0.76f, 0.62f), Vector2.zero, Vector2.zero, false, ColPurple);
                bar.fillAmount = Mathf.Clamp01(strength / 100f);

                BloodlinesUIHelper.CreateText(row, "StrTxt", $"Strength {strength:0}/100  —  {net.lastStatusMessage}",
                    9, TextAnchor.MiddleLeft, BloodlinesUIHelper.MutedGrey,
                    new Vector2(0.78f, 0.44f), new Vector2(0.99f, 0.64f), Vector2.zero, new Vector2(-6f, 0f), _bodyFont, FontStyle.Normal);

                BloodlinesUIHelper.CreateButton(row, "RecallBtn", "Recall", 10, _bodyFont, b1, _white, false,
                    new Vector2(0.84f, 0.68f), new Vector2(0.985f, 0.93f), Vector2.zero, Vector2.zero,
                    () =>
                    {
                        SpyNetworkEngine.RecallNetwork(state, player.kingdomId, tgtId, out string msg);
                        SetFeedback(msg);
                    });

                // 4 Active Spy Operations
                BloodlinesUIHelper.CreateButton(row, "OpOrders", $"Reveal Orders ({SpyNetworkEngine.RevealOrdersCost:0})", 10, _bodyFont, b1, _white,
                    strength >= SpyNetworkEngine.BorderTierStrength,
                    new Vector2(0.02f, 0.08f), new Vector2(0.255f, 0.37f), Vector2.zero, Vector2.zero,
                    () =>
                    {
                        SpyNetworkEngine.ExecuteRevealArmyOrders(state, _manager?.World, player.kingdomId, tgtId, -1, out string msg);
                        SetFeedback(msg);
                    });

                StyledButton bribeGatesBtn = BloodlinesUIHelper.CreateButton(row, "OpGates", $"Bribe Gates ({SpyNetworkEngine.BribeGatesCost:0})", 10, _bodyFont, b1, _white,
                    strength >= SpyNetworkEngine.BribeGatesCost,
                    new Vector2(0.265f, 0.08f), new Vector2(0.50f, 0.37f), Vector2.zero, Vector2.zero,
                    () =>
                    {
                        SpyNetworkEngine.ExecuteBribeSiegeGates(state, player.kingdomId, tgtId, -1, out string msg);
                        SetFeedback(msg);
                    });
                TooltipTrigger.AttachDynamic(bribeGatesBtn.button.gameObject, () => MathBreakdownBuilder.BuildBribeGatesPreview(state, player.kingdomId, tgtId));

                BloodlinesUIHelper.CreateButton(row, "OpPlot", $"Boost Plot ({SpyNetworkEngine.BoostPlotCost:0})", 10, _bodyFont, b1, _white,
                    strength >= SpyNetworkEngine.BorderTierStrength,
                    new Vector2(0.51f, 0.08f), new Vector2(0.745f, 0.37f), Vector2.zero, Vector2.zero,
                    () =>
                    {
                        SpyNetworkEngine.ExecuteBoostIntriguePlot(state, player.kingdomId, tgtId, -1, out string msg);
                        SetFeedback(msg);
                    });

                BloodlinesUIHelper.CreateButton(row, "OpDecoy", $"False Intel ({SpyNetworkEngine.FeedFalseIntelCost:0})", 10, _bodyFont, b3, _white,
                    strength >= SpyNetworkEngine.FeedFalseIntelMinStrength,
                    new Vector2(0.755f, 0.08f), new Vector2(0.985f, 0.37f), Vector2.zero, Vector2.zero,
                    () =>
                    {
                        SpyNetworkEngine.ExecuteFeedFalseIntel(state, _manager?.World, player.kingdomId, tgtId, -1, 2200f, out _, out string msg);
                        SetFeedback(msg);
                    });
            }
        }
    }
}
