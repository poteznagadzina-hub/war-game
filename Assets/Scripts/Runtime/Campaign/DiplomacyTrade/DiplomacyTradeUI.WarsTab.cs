using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace WarGame.Campaign
{
    public partial class DiplomacyTradeUI
    {
        // =====================================================================
        // TAB 1 — ACTIVE WARS & PEACE TREATY NEGOTIATOR
        // =====================================================================

        private void RefreshTab1WarsAndPeace(CampaignState state, CongiaWorldBlueprint world, LordState player, KingdomState myKingdom)
        {
            ClearChildren(_warsListContent);

            var activeWars = new List<WarState>();
            if (state.wars != null)
            {
                for (int i = 0; i < state.wars.Count; i++)
                {
                    if (state.wars[i] != null && state.wars[i].isActive)
                        activeWars.Add(state.wars[i]);
                }
            }

            // Sort player's kingdom wars first
            activeWars.Sort((a, b) =>
            {
                bool aMine = a.InvolvesKingdom(myKingdom.id);
                bool bMine = b.InvolvesKingdom(myKingdom.id);
                if (aMine != bMine) return bMine.CompareTo(aMine);
                return a.warId.CompareTo(b.warId);
            });

            // Validate selected war
            WarState selectedWar = null;
            for (int i = 0; i < activeWars.Count; i++)
            {
                if (activeWars[i].warId == _selectedWarId)
                {
                    selectedWar = activeWars[i];
                    break;
                }
            }
            if (selectedWar == null && activeWars.Count > 0)
            {
                selectedWar = activeWars[0];
                SelectWar(selectedWar.warId);
            }

            if (activeWars.Count == 0)
            {
                RectTransform emptyRow = CreateCardRow(_warsListContent, "NoWars", 80f, redOutline: false);
                BloodlinesUIHelper.CreateText(emptyRow, "Txt",
                    "Congia is currently at peace.\nNo active wars exist between any realms.", 14,
                    TextAnchor.MiddleCenter, BloodlinesUIHelper.MutedGrey,
                    Vector2.zero, Vector2.one, new Vector2(12f, 6f), new Vector2(-12f, -6f), _bodyFont, FontStyle.Italic);
            }
            else
            {
                BloodlinesButtonSprites b2 = _theme != null ? _theme.button2 : default;
                for (int i = 0; i < activeWars.Count; i++)
                {
                    WarState war = activeWars[i];
                    DiplomacyTradeSystem.RecalculateWarscore(state, world, war);
                    bool involvesMe = war.InvolvesKingdom(myKingdom.id);
                    bool isSel = selectedWar != null && war.warId == selectedWar.warId;

                    CountOccupiedFiefsForWar(state, war, out int atkOcc, out int defOcc);
                    string atkStr = JoinKingdomNames(state, war.attackerKingdomIds);
                    string defStr = JoinKingdomNames(state, war.defenderKingdomIds);

                    RectTransform card = CreateCardRow(_warsListContent, $"WarRow_{war.warId}", 122f, redOutline: isSel || involvesMe);

                    int wid = war.warId;
                    StyledButton selBtn = BloodlinesUIHelper.CreateButton(card, "SelBtn", "", 13, _bodyFont, b2, _white, isSel,
                        Vector2.zero, Vector2.one, new Vector2(4f, 4f), new Vector2(-4f, -4f),
                        () =>
                        {
                            SelectWar(wid);
                            RefreshNow();
                        });
                    selBtn.label.text = string.Empty;

                    string tag = involvesMe ? " <color=#EE4444>[YOUR WAR]</color>" : " <color=#A0A0A0>[Foreign]</color>";
                    BloodlinesUIHelper.CreateText(card, "WTitle", $"<b>{war.name}</b>{tag}  <size=12>(Since {war.startYear} AE)</size>",
                        15, TextAnchor.MiddleLeft, BloodlinesUIHelper.GoldAccent,
                        new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(14f, -30f), new Vector2(-14f, -6f),
                        _bodyFont, FontStyle.Normal).raycastTarget = false;

                    BloodlinesUIHelper.CreateText(card, "WSides",
                        $"<color=#E88866>Atk:</color> {atkStr}  vs  <color=#88B8EE>Def:</color> {defStr}",
                        12, TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                        new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(14f, -54f), new Vector2(-14f, -32f),
                        _bodyFont, FontStyle.Normal).raycastTarget = false;

                    // Visual Warscore Bar (-100..+100)
                    BuildWarscoreBar(card, war.warscore, -80f, -60f);

                    string wsTxt = war.warscore >= 0f
                        ? $"<color=#E88866>Attacker +{war.warscore:0.#}%</color>"
                        : $"<color=#88B8EE>Defender +{-war.warscore:0.#}%</color>";

                    BloodlinesUIHelper.CreateText(card, "WStats",
                        $"Warscore: {wsTxt}   |   Battles: {war.attackerBattlesWon}-{war.defenderBattlesWon}   |   Occupied: {atkOcc} / {defOcc}",
                        12, TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                        new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(14f, 8f), new Vector2(-14f, 34f),
                        _bodyFont, FontStyle.Normal).raycastTarget = false;
                }
            }

            // Refresh Right Side: Peace Treaty Negotiator
            RefreshPeaceNegotiator(state, world, player, myKingdom, selectedWar);
        }

        private void BuildWarscoreBar(Transform parent, float warscore, float bottomOffset, float topOffset)
        {
            GameObject bg = new GameObject("WarscoreBar");
            bg.transform.SetParent(parent, false);
            RectTransform bgRt = bg.AddComponent<RectTransform>();
            bgRt.anchorMin = new Vector2(0.03f, 1f);
            bgRt.anchorMax = new Vector2(0.97f, 1f);
            bgRt.offsetMin = new Vector2(0f, bottomOffset);
            bgRt.offsetMax = new Vector2(0f, topOffset);
            Image bgImg = bg.AddComponent<Image>();
            bgImg.sprite = _white;
            bgImg.color = new Color(0.10f, 0.10f, 0.12f, 0.95f);
            bgImg.raycastTarget = false;

            float norm = Mathf.Clamp(warscore / 100f, -1f, 1f);
            GameObject fill = new GameObject("Fill");
            fill.transform.SetParent(bgRt, false);
            RectTransform fRt = fill.AddComponent<RectTransform>();
            if (norm >= 0f)
            {
                fRt.anchorMin = new Vector2(0.5f, 0f);
                fRt.anchorMax = new Vector2(0.5f + norm * 0.5f, 1f);
            }
            else
            {
                fRt.anchorMin = new Vector2(0.5f + norm * 0.5f, 0f);
                fRt.anchorMax = new Vector2(0.5f, 1f);
            }
            fRt.offsetMin = Vector2.zero;
            fRt.offsetMax = Vector2.zero;
            Image fImg = fill.AddComponent<Image>();
            fImg.sprite = _white;
            fImg.color = norm >= 0f ? new Color(0.76f, 0.16f, 0.10f, 1f) : new Color(0.22f, 0.48f, 0.78f, 1f);
            fImg.raycastTarget = false;

            // Center 0% Divider
            GameObject mid = new GameObject("CenterLine");
            mid.transform.SetParent(bgRt, false);
            RectTransform mRt = mid.AddComponent<RectTransform>();
            mRt.anchorMin = new Vector2(0.5f, 0f);
            mRt.anchorMax = new Vector2(0.5f, 1f);
            mRt.offsetMin = new Vector2(-1f, -2f);
            mRt.offsetMax = new Vector2(1f, 2f);
            Image mImg = mid.AddComponent<Image>();
            mImg.sprite = _white;
            mImg.color = BloodlinesUIHelper.GoldAccent;
            mImg.raycastTarget = false;
        }

        private void RefreshPeaceNegotiator(CampaignState state, CongiaWorldBlueprint world, LordState player, KingdomState myKingdom, WarState war)
        {
            ClearChildren(_peaceBuilderContent);

            if (war == null || !war.InvolvesKingdom(myKingdom.id))
            {
                _peaceHeaderText.text = war == null
                    ? "Select an active war involving your realm to negotiate terms."
                    : $"{war.name} — Foreign Conflict (Your realm is not a belligerent).";
                _peaceEvalText.text = "No negotiable war selected.";
                _peaceSubmitBtn.button.interactable = false;
                _peaceSubmitBtn.label.text = player.isRuler ? "Sign Peace Treaty" : "Propose Peace in Council";
                return;
            }

            int enemyLeaderId = GetPrimaryEnemyKingdomId(war, myKingdom.id);
            KingdomState enemyLeader = state.GetKingdom(enemyLeaderId);
            string enemyName = enemyLeader != null ? enemyLeader.name : "Enemy Coalition";
            float myWarscore = war.IsAttacker(myKingdom.id) ? war.warscore : -war.warscore;
            float enemyExh = enemyLeader != null ? enemyLeader.warExhaustion : 0f;

            _peaceHeaderText.text = $"{war.name}  |  vs {enemyName}  |  Your Warscore: {myWarscore:+0.#;-0.#;0}%  |  Enemy Exhaustion: {enemyExh:0.#}%";

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesButtonSprites b2 = _theme != null ? _theme.button2 : default;

            // Section 1: Occupied Enemy Fiefs eligible to annex
            AddSectionHeader(_peaceBuilderContent, "1. Annex Occupied Enemy Fiefs");
            var eligibleFiefs = GetEligibleOccupiedFiefs(state, war, myKingdom.id);

            // Prune any no-longer-valid selections
            _peaceSelectedFiefs.RemoveWhere(fid => !eligibleFiefs.Exists(f => f.fiefId == fid));

            if (eligibleFiefs.Count == 0)
            {
                RectTransform noneRow = CreateCardRow(_peaceBuilderContent, "NoOccFiefs", 40f, false);
                BloodlinesUIHelper.CreateText(noneRow, "Txt",
                    "No enemy fiefs are currently occupied by your coalition. Siege & occupy fiefs on the map to demand them in peace!",
                    13, TextAnchor.MiddleLeft, BloodlinesUIHelper.MutedGrey,
                    Vector2.zero, Vector2.one, new Vector2(12f, 2f), new Vector2(-12f, -2f), _bodyFont, FontStyle.Italic);
            }
            else
            {
                for (int i = 0; i < eligibleFiefs.Count; i++)
                {
                    FiefState f = eligibleFiefs[i];
                    int fid = f.fiefId;
                    CongiaFiefDef fDef = world.GetFief(fid);
                    string fName = fDef != null ? fDef.DisplayName : $"Fief #{fid}";
                    LordState occLord = state.GetLord(f.occupierLordId);
                    string occName = occLord != null ? occLord.name : "Coalition";
                    KingdomState origK = state.GetKingdom(f.ownerKingdomId);
                    string origName = origK != null ? origK.name : "";

                    var singleDraft = new PeaceTreatyDraft { cededFiefIds = new List<int> { fid } };
                    float fCost = DiplomacyTradeSystem.ComputePeaceTreatyCost(state, world, singleDraft);

                    bool checkedOn = _peaceSelectedFiefs.Contains(fid);
                    string mark = checkedOn ? "<color=#66DD77>[X]</color>" : "<color=#888888>[ ]</color>";
                    string lbl = $"{mark} <b>{fName}</b> ({f.tier}, {origName})  —  <color=#E8C257>Cost: {fCost:0.#} WS</color>  |  Occupier: {occName}";

                    StyledButton fBtn = BloodlinesUIHelper.CreateButton(_peaceBuilderContent, $"Annex_{fid}", lbl, 13, _bodyFont, b2, _white, checkedOn,
                        Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                        () =>
                        {
                            if (!_peaceSelectedFiefs.Add(fid))
                                _peaceSelectedFiefs.Remove(fid);
                            RefreshNow();
                        });
                    fBtn.label.alignment = TextAnchor.MiddleLeft;
                    SetRowHeight(fBtn.button.gameObject, 42f);
                }
            }

            // Section 2: War Reparations (0% / 10% / 20% for 24 months)
            AddSectionHeader(_peaceBuilderContent, "2. War Reparations (24 Months)");
            RectTransform repRow = CreateCardRow(_peaceBuilderContent, "RepRow", 46f, false);
            float[] repVals = { 0f, 0.10f, 0.20f };
            string[] repLabels = { "None (0 WS)", "10% Income (10 WS)", "20% Income (20 WS)" };
            for (int i = 0; i < repVals.Length; i++)
            {
                float rv = repVals[i];
                float x0 = 0.015f + i * 0.326f;
                BloodlinesUIHelper.CreateButton(repRow, $"Rep_{i}", repLabels[i], 13, _bodyFont, b1, _white,
                    Mathf.Abs(_peaceReparationsPct - rv) < 0.005f,
                    new Vector2(x0, 0.12f), new Vector2(x0 + 0.314f, 0.88f), Vector2.zero, Vector2.zero,
                    () =>
                    {
                        _peaceReparationsPct = rv;
                        RefreshNow();
                    });
            }

            // Section 3: Trade Concessions / Lift Embargo
            AddSectionHeader(_peaceBuilderContent, "3. Commercial Concessions");
            string tcMark = _peaceForceTariff ? "<color=#66DD77>[X]</color>" : "<color=#888888>[ ]</color>";
            StyledButton tcBtn = BloodlinesUIHelper.CreateButton(_peaceBuilderContent, "TariffConcBtn",
                $"{tcMark} Force Trade Concessions & Lift Embargo (0% tariff for truce duration) — <color=#E8C257>10 WS</color>",
                13, _bodyFont, b2, _white, _peaceForceTariff,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                () =>
                {
                    _peaceForceTariff = !_peaceForceTariff;
                    RefreshNow();
                });
            tcBtn.label.alignment = TextAnchor.MiddleLeft;
            SetRowHeight(tcBtn.button.gameObject, 42f);

            // Section 4: Liberate Enemy Vassal Kingdoms
            var enemyVassals = GetEligibleEnemyVassals(state, war, myKingdom.id, enemyLeaderId);
            _peaceLiberatedVassals.RemoveWhere(vid => !enemyVassals.Exists(v => v.id == vid));
            if (enemyVassals.Count > 0)
            {
                AddSectionHeader(_peaceBuilderContent, "4. Liberate Enemy Vassal Kingdoms");
                for (int i = 0; i < enemyVassals.Count; i++)
                {
                    KingdomState vk = enemyVassals[i];
                    int vid = vk.id;
                    KingdomState suz = state.GetKingdom(vk.suzerainKingdomId);
                    bool selected = _peaceLiberatedVassals.Contains(vid);
                    string mark = selected ? "<color=#66DD77>[X]</color>" : "<color=#888888>[ ]</color>";
                    string lbl = $"{mark} Liberate <b>{vk.name}</b> from {(suz != null ? suz.name : "Suzerain")} — <color=#E8C257>25 WS</color>";

                    StyledButton vBtn = BloodlinesUIHelper.CreateButton(_peaceBuilderContent, $"LibV_{vid}", lbl, 13, _bodyFont, b2, _white, selected,
                        Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                        () =>
                        {
                            if (!_peaceLiberatedVassals.Add(vid))
                                _peaceLiberatedVassals.Remove(vid);
                            RefreshNow();
                        });
                    vBtn.label.alignment = TextAnchor.MiddleLeft;
                    SetRowHeight(vBtn.button.gameObject, 42f);
                }
            }

            // Section 5: Truce Duration (12 / 24 / 36 months)
            AddSectionHeader(_peaceBuilderContent, "5. Truce Duration");
            RectTransform truceRow = CreateCardRow(_peaceBuilderContent, "TruceRow", 46f, false);
            int[] truceOpts = { 12, 24, 36 };
            for (int i = 0; i < truceOpts.Length; i++)
            {
                int months = truceOpts[i];
                float x0 = 0.015f + i * 0.326f;
                BloodlinesUIHelper.CreateButton(truceRow, $"Truce_{months}", $"{months} Months", 13, _bodyFont, b1, _white,
                    _peaceTruceMonths == months,
                    new Vector2(x0, 0.12f), new Vector2(x0 + 0.314f, 0.88f), Vector2.zero, Vector2.zero,
                    () =>
                    {
                        _peaceTruceMonths = months;
                        RefreshNow();
                    });
            }

            // Section 6: Hostages & Prisoner Exchange
            AddSectionHeader(_peaceBuilderContent, "6. Hostages & Prisoner Exchange");
            string exMark = _peaceExchangePrisoners ? "<color=#66DD77>[X]</color>" : "<color=#888888>[ ]</color>";
            StyledButton exBtn = BloodlinesUIHelper.CreateButton(_peaceBuilderContent, "ExPrisBtn",
                $"{exMark} Exchange All War Prisoners (Mutual Release) — <color=#E8C257>0 WS</color>",
                13, _bodyFont, b2, _white, _peaceExchangePrisoners,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                () =>
                {
                    _peaceExchangePrisoners = !_peaceExchangePrisoners;
                    DiplomacyTradeSystem.SetPendingPeaceCaptivityClause(state, war.warId, myKingdom.id, enemyLeaderId, _peaceDemandedHostageCharId, _peaceExchangePrisoners);
                    RefreshNow();
                });
            exBtn.label.alignment = TextAnchor.MiddleLeft;
            SetRowHeight(exBtn.button.gameObject, 40f);

            int candidateChildId = FindEnemyHostageChildCandidate(state, enemyLeaderId);
            if (_peaceDemandedHostageCharId > 0 && _peaceDemandedHostageCharId != candidateChildId)
                _peaceDemandedHostageCharId = -1;
            if (candidateChildId > 0)
            {
                DynastyCharacter hChild = state.dynasty.GetCharacter(candidateChildId);
                bool hOn = _peaceDemandedHostageCharId == candidateChildId;
                string hMark = hOn ? "<color=#66DD77>[X]</color>" : "<color=#888888>[ ]</color>";
                StyledButton hBtn = BloodlinesUIHelper.CreateButton(_peaceBuilderContent, "DemandHostageBtn",
                    $"{hMark} Demand Hostage Ward: <b>{hChild?.FullName ?? "Heir"}</b> (Truce Guarantee) — <color=#E8C257>12 WS</color>",
                    13, _bodyFont, b2, _white, hOn,
                    Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                    () =>
                    {
                        _peaceDemandedHostageCharId = hOn ? -1 : candidateChildId;
                        DiplomacyTradeSystem.SetPendingPeaceCaptivityClause(state, war.warId, myKingdom.id, enemyLeaderId, _peaceDemandedHostageCharId, _peaceExchangePrisoners);
                        RefreshNow();
                    });
                hBtn.label.alignment = TextAnchor.MiddleLeft;
                SetRowHeight(hBtn.button.gameObject, 40f);
            }

            // Live Peace Acceptance Evaluation
            DiplomacyTradeSystem.SetPendingPeaceCaptivityClause(state, war.warId, myKingdom.id, enemyLeaderId, _peaceDemandedHostageCharId, _peaceExchangePrisoners);
            PeaceTreatyDraft draft = BuildCurrentPeaceDraft(war, myKingdom.id, enemyLeaderId);
            bool accepted = DiplomacyTradeSystem.EvaluatePeaceAcceptance(state, world, draft, out float treatyCost, out float acceptanceScore);

            string verdict = accepted
                ? "<color=#66DD77>LIKELY TO ACCEPT</color>"
                : "<color=#EE4444>UNLIKELY TO ACCEPT</color>";

            _peaceEvalText.text =
                $"Total Treaty Cost: <color=#E8C257>{treatyCost:0.#} WS</color>   |   Your Warscore: {myWarscore:+0.#;-0.#;0}%   |   Balance: {acceptanceScore:+0.#;-0.#;0.#}\n" +
                $"Enemy Response Verdict: {verdict}";

            if (player.isRuler)
            {
                _peaceSubmitBtn.label.text = accepted ? "Sign Peace Treaty" : "Enemy Refuses Terms";
                _peaceSubmitBtn.button.interactable = true; // Allow click so refusal explanation displays cleanly in status
            }
            else
            {
                float costInf = PoliticsSystem.GetMotionProposalCost(MotionType.ProposePeace);
                _peaceSubmitBtn.label.text = $"Propose Peace in Council ({costInf:0} Inf)";
                _peaceSubmitBtn.button.interactable = player.influence >= costInf;
            }
        }

        private void OnSubmitPeaceTreatyClicked()
        {
            if (_manager == null || _manager.State == null || _manager.World == null || _manager.Sim == null)
                return;

            CampaignState state = _manager.State;
            CongiaWorldBlueprint world = _manager.World;
            LordState player = state.GetPlayerLord();
            if (player == null) return;
            KingdomState myKingdom = state.GetKingdom(player.kingdomId);
            if (myKingdom == null) return;

            WarState war = FindActiveWarById(state, _selectedWarId);
            if (war == null || !war.InvolvesKingdom(myKingdom.id))
            {
                SetStatus("Selected war is no longer active.");
                RefreshNow();
                return;
            }

            int enemyLeaderId = GetPrimaryEnemyKingdomId(war, myKingdom.id);
            PeaceTreatyDraft draft = BuildCurrentPeaceDraft(war, myKingdom.id, enemyLeaderId);
            bool accepted = DiplomacyTradeSystem.EvaluatePeaceAcceptance(state, world, draft, out float cost, out float score);

            if (player.isRuler)
            {
                if (!accepted)
                {
                    SetStatus($"Enemy refuses these terms (Treaty Cost {cost:0.#} WS exceeds leverage by {-score:0.#}). Trim demands or win more warscore!");
                    RefreshNow();
                    return;
                }

                if (_manager.Sim.ExecutePeaceTreaty(draft, out List<int> annexed, out string reason))
                {
                    ResetPeaceDraftSelections();
                    _selectedWarId = -1;
                    string extra = (annexed != null && annexed.Count > 0)
                        ? $" Check Politics Council for distribution of {annexed.Count} annexed fief(s)!"
                        : "";
                    _manager.NotifyStateChanged(reason + extra);
                    SetStatus(reason + extra);
                    RefreshNow();
                }
                else
                {
                    SetStatus(reason);
                    RefreshNow();
                }
            }
            else
            {
                KingdomState enemyK = state.GetKingdom(enemyLeaderId);
                string summary = $"Propose Peace in {war.name} with {(enemyK != null ? enemyK.name : "enemy")} ({draft.cededFiefIds.Count} fief(s), {Math.Round(draft.reparationsPct * 100f)}% rep)";
                var motion = new PoliticalMotion
                {
                    kingdomId = myKingdom.id,
                    proposerLordId = player.id,
                    motionType = MotionType.ProposePeace,
                    targetKingdomId = enemyLeaderId,
                    peaceDraft = draft,
                    summary = summary
                };
                if (PoliticsSystem.ProposeMotion(state, world, motion, out string reason))
                {
                    _manager.NotifyStateChanged(reason);
                    SetStatus(reason + " Vote on it in Politics & Council!");
                }
                else
                {
                    SetStatus(reason);
                }
                RefreshNow();
            }
        }

        private PeaceTreatyDraft BuildCurrentPeaceDraft(WarState war, int proposerKingdomId, int targetKingdomId)
        {
            return new PeaceTreatyDraft
            {
                warId = war.warId,
                proposerKingdomId = proposerKingdomId,
                targetKingdomId = targetKingdomId,
                cededFiefIds = new List<int>(_peaceSelectedFiefs),
                reparationsPct = _peaceReparationsPct,
                reparationsMonths = _peaceReparationsPct > 0.001f ? DiplomacyTradeSystem.DefaultReparationsMonths : 0,
                forceTariffConcession = _peaceForceTariff,
                liberatedVassalKingdomIds = new List<int>(_peaceLiberatedVassals),
                truceMonths = _peaceTruceMonths
            };
        }

        private void SelectWar(int warId)
        {
            if (_selectedWarId != warId)
            {
                _selectedWarId = warId;
                ResetPeaceDraftSelections();
            }
        }

        private void ResetPeaceDraftSelections()
        {
            _peaceSelectedFiefs.Clear();
            _peaceReparationsPct = 0f;
            _peaceForceTariff = false;
            _peaceLiberatedVassals.Clear();
            _peaceTruceMonths = 24;
            _peaceDemandedHostageCharId = -1;
            _peaceExchangePrisoners = false;
        }

        private static int FindEnemyHostageChildCandidate(CampaignState state, int enemyKingdomId)
        {
            if (state?.dynasty?.characters == null || enemyKingdomId <= 0) return -1;
            KingdomState ek = state.GetKingdom(enemyKingdomId);
            if (ek == null) return -1;
            DynastyCharacter ruler = state.dynasty.GetHouseHead(ek.rulerLordId);
            if (ruler?.childCharIds != null)
            {
                for (int i = 0; i < ruler.childCharIds.Count; i++)
                {
                    DynastyCharacter ch = state.dynasty.GetCharacter(ruler.childCharIds[i]);
                    if (ch != null && ch.isAlive && ch.lordId <= 0 && !CaptivitySystem.IsCharacterImprisoned(state, ch.charId))
                        return ch.charId;
                }
            }
            for (int i = 0; i < state.dynasty.characters.Count; i++)
            {
                DynastyCharacter ch = state.dynasty.characters[i];
                if (ch != null && ch.isAlive && ch.kingdomId == enemyKingdomId && ch.lordId <= 0 &&
                    ch.isHeir && !CaptivitySystem.IsCharacterImprisoned(state, ch.charId))
                    return ch.charId;
            }
            return -1;
        }

        private void TryAutoSelectWarWithKingdom(int otherKingdomId)
        {
            if (_manager == null || _manager.State == null) return;
            LordState player = _manager.State.GetPlayerLord();
            if (player == null) return;
            WarState w = DiplomacyTradeSystem.FindActiveWarBetween(_manager.State, player.kingdomId, otherKingdomId);
            if (w != null) SelectWar(w.warId);
        }

    }
}
