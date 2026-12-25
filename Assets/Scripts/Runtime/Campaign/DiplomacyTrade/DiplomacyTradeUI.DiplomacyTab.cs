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
        // HEADER & TABS
        // =====================================================================

        private void UpdateHeaderAndTabs(CampaignState state, LordState player, KingdomState myKingdom)
        {
            List<WarState> myWars = DiplomacyTradeSystem.GetActiveWarsForKingdom(state, myKingdom.id);
            string roleTag = player.isRuler ? "Sovereign" : "Vassal";
            _headerSubtitle.text = $"{myKingdom.name} ({roleTag})  |  Gold: {player.gold:0}u  |  Inf: {player.influence:0.#}  |  Active Wars: {myWars.Count}";

            _tabButtons[0].label.text = "Kingdoms & Diplomacy";
            _tabButtons[1].label.text = myWars.Count > 0
                ? $"Active Wars & Peace ({myWars.Count})"
                : "Active Wars & Peace";
            _tabButtons[2].label.text = "Two-Tier Trade & Markets";

            for (int i = 0; i < _tabButtons.Length; i++)
                BloodlinesUIHelper.SetButtonActiveStyle(_tabButtons[i], _white, i == _activeTab);
        }

        // =====================================================================
        // TAB 0 — KINGDOMS & DIPLOMACY
        // =====================================================================

        private void RefreshTab0Kingdoms(CampaignState state, CongiaWorldBlueprint world, LordState player, KingdomState myKingdom)
        {
            ClearChildren(_kingdomListContent);
            if (state.kingdoms == null || state.kingdoms.Count == 0) return;

            // Ensure valid selected kingdom (prefer a foreign kingdom first)
            if (_selectedKingdomId <= 0 || state.GetKingdom(_selectedKingdomId) == null)
            {
                _selectedKingdomId = myKingdom.id;
                for (int i = 0; i < state.kingdoms.Count; i++)
                {
                    if (state.kingdoms[i] != null && state.kingdoms[i].id != myKingdom.id)
                    {
                        _selectedKingdomId = state.kingdoms[i].id;
                        break;
                    }
                }
            }

            // Sort: active kingdoms with fiefs first, own kingdom at top, then by fief count desc
            var sorted = new List<KingdomState>(state.kingdoms);
            sorted.Sort((a, b) =>
            {
                if (a == null || b == null) return 0;
                bool aOwn = a.id == myKingdom.id;
                bool bOwn = b.id == myKingdom.id;
                if (aOwn != bOwn) return bOwn.CompareTo(aOwn);
                int af = state.GetFiefsOwnedByKingdom(a.id).Count;
                int bf = state.GetFiefsOwnedByKingdom(b.id).Count;
                if (af != bf) return bf.CompareTo(af);
                return a.id.CompareTo(b.id);
            });

            BloodlinesButtonSprites b2 = _theme != null ? _theme.button2 : default;

            for (int i = 0; i < sorted.Count; i++)
            {
                KingdomState k = sorted[i];
                if (k == null) continue;
                int kid = k.id;
                int fiefCount = state.GetFiefsOwnedByKingdom(kid).Count;
                bool isSelf = kid == myKingdom.id;
                bool isSelected = kid == _selectedKingdomId;

                string relBadge;
                string tradeBadge;
                if (isSelf)
                {
                    relBadge = "<color=#66DD77>YOUR REALM</color>";
                    tradeBadge = $"Tax {Math.Round(k.vassalTaxRate * 100f)}%";
                }
                else
                {
                    DiplomaticStance stance = DiplomacyTradeSystem.GetRelation(state, myKingdom.id, kid);
                    KingdomRelationEntry relEntry = myKingdom.GetRelation(kid);
                    int op = relEntry != null ? relEntry.opinion : 0;
                    bool atWar = DiplomacyTradeSystem.AreAtWar(state, myKingdom.id, kid);
                    bool truce = DiplomacyTradeSystem.HasActiveTruce(state, myKingdom.id, kid);
                    relBadge = atWar
                        ? "<color=#EE4444>AT WAR</color>"
                        : $"{ColorStance(stance)} ({op:+0;-0;0})" + (truce ? " <color=#E8C257>[Truce]</color>" : "");

                    float effTariff = DiplomacyTradeSystem.GetEffectiveTariff(state, myKingdom.id, kid, out bool embargoed);
                    KingdomTradeDeal deal = state.GetTradeDeal(myKingdom.id, kid);
                    if (embargoed)
                        tradeBadge = "<color=#EE6644>EMBARGO</color>";
                    else if (deal != null && deal.isTradePact)
                        tradeBadge = "<color=#66DD77>Trade Pact (0%)</color>";
                    else
                        tradeBadge = $"Tariff {Math.Round(effTariff * 100f)}%";
                }

                string suzInfo = string.Empty;
                if (k.suzerainKingdomId > 0)
                {
                    KingdomState suz = state.GetKingdom(k.suzerainKingdomId);
                    suzInfo = suz != null ? $"  |  Vassal of {suz.name}" : "";
                }

                RectTransform row = CreateCardRow(_kingdomListContent, $"KRow_{kid}", 72f, redOutline: isSelected);

                GameObject crest = new GameObject("Crest");
                crest.transform.SetParent(row, false);
                RectTransform crRt = crest.AddComponent<RectTransform>();
                crRt.anchorMin = new Vector2(0f, 0.5f);
                crRt.anchorMax = new Vector2(0f, 0.5f);
                crRt.offsetMin = new Vector2(10f, -22f);
                crRt.offsetMax = new Vector2(24f, 22f);
                Image crImg = crest.AddComponent<Image>();
                crImg.sprite = _white;
                crImg.color = ParseHexColor(k.colorHex, BloodlinesUIHelper.MainRed);

                string label =
                    $"<b>{k.name}</b>  <color=#B8B8B8>({CampaignEnumHelpers.GetPoliticalSystemLabel(k.politicalSystem)})</color>  —  {relBadge}\n" +
                    $"<size=12><color=#C0C0C0>Fiefs: {fiefCount}  |  Treasury: {k.treasury:0}u  |  {tradeBadge}{suzInfo}</color></size>";

                StyledButton btn = BloodlinesUIHelper.CreateButton(row, $"SelK_{kid}", label, 13, _bodyFont, b2, _white, isSelected,
                    Vector2.zero, Vector2.one, new Vector2(30f, 4f), new Vector2(-6f, -4f),
                    () =>
                    {
                        _selectedKingdomId = kid;
                        RefreshNow();
                    });
                btn.label.alignment = TextAnchor.MiddleLeft;
            }

            // Refresh Dossier
            KingdomState sel = state.GetKingdom(_selectedKingdomId);
            if (sel == null) return;

            bool selfSelected = sel.id == myKingdom.id;
            _dossierCrestImg.color = ParseHexColor(sel.colorHex, BloodlinesUIHelper.MainRed);
            _dossierTitleText.text = string.IsNullOrEmpty(sel.fullName) ? sel.name : sel.fullName;

            LordState selRuler = state.GetLord(sel.rulerLordId);
            string rulerName = selRuler != null ? selRuler.FullTitle(sel.politicalSystem) : "Vacant";
            CongiaFiefDef capDef = world.GetFief(sel.capitalFiefId);
            string capName = capDef != null ? capDef.DisplayName : "None";
            int selFiefs = state.GetFiefsOwnedByKingdom(sel.id).Count;

            string suzStr = "Independent Sovereign";
            if (sel.suzerainKingdomId > 0)
            {
                KingdomState suz = state.GetKingdom(sel.suzerainKingdomId);
                suzStr = suz != null ? $"Vassal of {suz.name}" : $"Vassal (#{sel.suzerainKingdomId})";
            }
            var vassals = GetVassalNames(state, sel.id);
            string vassalStr = vassals.Count > 0 ? string.Join(", ", vassals) : "None";

            string relDetail;
            string recruitLine;
            if (selfSelected)
            {
                relDetail = "This is your own realm.";
                recruitLine = "<b>Troop Recruitment:</b> <color=#66DD77>Open (Own Realm, 0% royalty)</color>";
            }
            else
            {
                DiplomaticStance stance = DiplomacyTradeSystem.GetRelation(state, myKingdom.id, sel.id);
                KingdomRelationEntry re = myKingdom.GetRelation(sel.id);
                int op = re != null ? re.opinion : 0;
                bool truce = DiplomacyTradeSystem.HasActiveTruce(state, myKingdom.id, sel.id);
                float tariff = DiplomacyTradeSystem.GetEffectiveTariff(state, myKingdom.id, sel.id, out bool emb);
                KingdomTradeDeal deal = state.GetTradeDeal(myKingdom.id, sel.id);
                string tradeLine = emb ? "<color=#EE5555>EMBARGOED (Trade Blocked)</color>"
                    : (deal != null && deal.isTradePact ? "<color=#66DD77>Active Trade Pact (0% Tariff)</color>"
                    : $"Effective Tariff: {Math.Round(tariff * 100f)}%");
                relDetail = $"<b>Relation with {myKingdom.name}:</b> {ColorStance(stance)} (Opinion {op:+0;-0;0})" +
                            (truce ? " — <color=#E8C257>ACTIVE TRUCE</color>" : "") +
                            $"\n<b>Trade Status:</b> {tradeLine}";

                bool canRec = DiplomacyTradeSystem.CanRecruitAtForeignKingdom(state, myKingdom.id, sel.id, out float royRate, out string recBlock);
                bool hasDeal = DiplomacyTradeSystem.HasActiveRecruitmentDeal(state, myKingdom.id, sel.id);
                if (canRec)
                {
                    string dealTag = hasDeal ? " — Recruitment Deal Active" : string.Empty;
                    recruitLine = $"<b>Troop Recruitment:</b> <color=#66DD77>Open ({Math.Round(royRate * 100f)}% royalty{dealTag})</color>";
                }
                else
                {
                    recruitLine = $"<b>Troop Recruitment:</b> <color=#EE5555>Blocked</color> ({recBlock})";
                }
            }

            List<WarState> selWars = DiplomacyTradeSystem.GetActiveWarsForKingdom(state, sel.id);
            string warLine = selWars.Count > 0
                ? string.Join(", ", selWars.ConvertAll(w => w.name))
                : "At Peace";

            NationSpecialtyDef selSpec = NationSpecialtyDatabase.GetSpecialty(sel.id);
            string specBanner = selSpec != null
                ? $"<color=#8CD97A><b>Troop Specialty — {selSpec.title}</b></color>\n<size=12>{NationSpecialtyDatabase.FormatSpecialtySummary(sel.id)}</size>\n"
                : string.Empty;

            _dossierBodyText.text =
                specBanner +
                $"<b>Government:</b> {CampaignEnumHelpers.GetPoliticalSystemLabel(sel.politicalSystem)}\n" +
                $"<b>Ruler:</b> {rulerName}\n" +
                $"<b>Capital:</b> {capName}   |   <b>Fiefs:</b> {selFiefs}   |   <b>Treasury:</b> {sel.treasury:0}u\n" +
                $"<b>War Exhaustion:</b> {sel.warExhaustion:0.#}%\n" +
                $"<b>Suzerain:</b> {suzStr}\n" +
                $"<b>Vassals:</b> {vassalStr}\n" +
                $"<b>Current Wars:</b> {warLine}\n\n" +
                relDetail + "\n" + recruitLine;

            _dossierAuthorityNote.text = player.isRuler
                ? "Authority: Sovereign — Diplomatic edicts execute immediately."
                : "Authority: Vassal — Diplomatic actions submit a Kingdom Council Motion (requires Influence).";

            // Configure Action Buttons
            if (selfSelected)
            {
                _warActionBtn.label.text = "Own Realm";
                _warActionBtn.button.interactable = false;
                _tradePactBtn.label.text = "Trade Pact";
                _tradePactBtn.button.interactable = false;
                _tariffCycleBtn.label.text = "Cycle Tariff";
                _tariffCycleBtn.button.interactable = false;
                _embargoToggleBtn.label.text = "Toggle Embargo";
                _embargoToggleBtn.button.interactable = false;
                _recruitDealBtn.label.text = "Own Troops (0%)";
                _recruitDealBtn.button.interactable = false;
            }
            else
            {
                bool atWar = DiplomacyTradeSystem.AreAtWar(state, myKingdom.id, sel.id);
                bool truce = DiplomacyTradeSystem.HasActiveTruce(state, myKingdom.id, sel.id);
                KingdomTradeDeal deal = state.GetTradeDeal(myKingdom.id, sel.id);
                KingdomTariffEntry myTar = myKingdom.GetTariff(sel.id);
                bool myEmbargo = myTar != null && myTar.embargo;
                bool anyEmbargo = DiplomacyTradeSystem.HasActiveEmbargo(state, myKingdom.id, sel.id);
                float curTariff = myTar != null ? myTar.rate : DiplomacyTradeSystem.GetEffectiveTariff(state, myKingdom.id, sel.id, out _);
                float nextTariff = GetNextTariffStep(curTariff);

                if (atWar)
                {
                    _warActionBtn.label.text = "Negotiate Peace ->";
                    _warActionBtn.button.interactable = true;
                }
                else
                {
                    _warActionBtn.label.text = player.isRuler
                        ? (truce ? "Break Truce & War!" : "Declare War")
                        : (truce ? "Truce Active" : $"Propose War ({PoliticsSystem.GetMotionProposalCost(MotionType.DeclareWar):0} Inf)");
                    _warActionBtn.button.interactable = player.isRuler || !truce;
                }

                bool alreadyPact = deal != null && deal.isTradePact && !deal.isEmbargo;
                _tradePactBtn.label.text = alreadyPact
                    ? "Trade Pact Active"
                    : (player.isRuler
                        ? "Sign Trade Pact (0%)"
                        : $"Propose Trade Pact ({PoliticsSystem.GetMotionProposalCost(MotionType.TradePact):0} Inf)");
                _tradePactBtn.button.interactable = !atWar && !alreadyPact;

                _tariffCycleBtn.label.text = player.isRuler
                    ? $"Cycle Tariff: {Math.Round(curTariff * 100f)}% -> {Math.Round(nextTariff * 100f)}%"
                    : $"Propose Tariff -> {Math.Round(nextTariff * 100f)}%";
                _tariffCycleBtn.button.interactable = !atWar;

                _embargoToggleBtn.label.text = player.isRuler
                    ? (myEmbargo ? "Lift Embargo" : "Impose Embargo")
                    : (myEmbargo ? "Propose Lift Embargo" : $"Propose Embargo ({PoliticsSystem.GetMotionProposalCost(MotionType.Embargo):0} Inf)");
                _embargoToggleBtn.button.interactable = !atWar;

                DiplomaticStance recStance = DiplomacyTradeSystem.GetRelation(state, myKingdom.id, sel.id);
                bool hostile = atWar || anyEmbargo || recStance == DiplomaticStance.Rival || recStance == DiplomaticStance.Suspicion;
                bool hasRecDeal = DiplomacyTradeSystem.HasActiveRecruitmentDeal(state, myKingdom.id, sel.id);
                if (hasRecDeal)
                {
                    _recruitDealBtn.label.text = player.isRuler
                        ? "Cancel Recruitment Deal"
                        : "Recruitment Deal Active";
                    _recruitDealBtn.button.interactable = player.isRuler;
                }
                else if (recStance == DiplomaticStance.Suzerain || recStance == DiplomaticStance.Vassal)
                {
                    _recruitDealBtn.label.text = "Access via Suzerainty (0%)";
                    _recruitDealBtn.button.interactable = false;
                }
                else if (recStance == DiplomaticStance.Ally && !hostile)
                {
                    _recruitDealBtn.label.text = "Allied Access (5% roy.)";
                    _recruitDealBtn.button.interactable = false;
                }
                else
                {
                    _recruitDealBtn.label.text = hostile
                        ? "Recruitment Blocked"
                        : (player.isRuler
                            ? "Sign Recruitment Deal (15%)"
                            : $"Propose Recruit Deal ({PoliticsSystem.GetMotionProposalCost(MotionType.RecruitmentPact):0} Inf)");
                    _recruitDealBtn.button.interactable = !hostile;
                }
            }
        }

        private void OnWarActionClicked()
        {
            if (!TryGetDiplomacyPair(out CampaignState state, out LordState player, out KingdomState myK, out KingdomState targetK))
                return;

            if (DiplomacyTradeSystem.AreAtWar(state, myK.id, targetK.id))
            {
                TryAutoSelectWarWithKingdom(targetK.id);
                _activeTab = 1;
                RefreshNow();
                return;
            }

            if (player.isRuler)
            {
                bool truce = DiplomacyTradeSystem.HasActiveTruce(state, myK.id, targetK.id);
                WarState war;
                string reason;
                bool ok = truce
                    ? DiplomacyTradeSystem.BreakTruceAndDeclareWar(state, _manager.World, myK.id, targetK.id, null, _manager.Sim?.Rng, out war, out _, out reason)
                    : DiplomacyTradeSystem.DeclareWar(state, _manager.World, myK.id, targetK.id, null, out war, out reason);
                if (ok)
                {
                    if (war != null) SelectWar(war.warId);
                    _manager.NotifyStateChanged(reason);
                }
                SetStatus(reason);
                RefreshNow();
            }
            else
            {
                var motion = new PoliticalMotion
                {
                    kingdomId = myK.id,
                    proposerLordId = player.id,
                    motionType = MotionType.DeclareWar,
                    targetKingdomId = targetK.id
                };
                if (PoliticsSystem.ProposeMotion(state, _manager.World, motion, out string reason))
                    _manager.NotifyStateChanged(reason);
                SetStatus(reason);
                RefreshNow();
            }
        }

        private void OnTradePactClicked()
        {
            if (!TryGetDiplomacyPair(out CampaignState state, out LordState player, out KingdomState myK, out KingdomState targetK))
                return;

            if (player.isRuler)
            {
                if (DiplomacyTradeSystem.SignKingdomTradePact(state, myK.id, targetK.id, out string reason))
                    _manager.NotifyStateChanged(reason);
                SetStatus(reason);
                RefreshNow();
            }
            else
            {
                var motion = new PoliticalMotion
                {
                    kingdomId = myK.id,
                    proposerLordId = player.id,
                    motionType = MotionType.TradePact,
                    targetKingdomId = targetK.id
                };
                if (PoliticsSystem.ProposeMotion(state, _manager.World, motion, out string reason))
                    _manager.NotifyStateChanged(reason);
                SetStatus(reason);
                RefreshNow();
            }
        }

        private void OnRecruitmentDealClicked()
        {
            if (!TryGetDiplomacyPair(out CampaignState state, out LordState player, out KingdomState myK, out KingdomState targetK))
                return;

            bool hasRecDeal = DiplomacyTradeSystem.HasActiveRecruitmentDeal(state, myK.id, targetK.id);
            if (player.isRuler)
            {
                bool ok = hasRecDeal
                    ? DiplomacyTradeSystem.CancelRecruitmentDeal(state, myK.id, targetK.id, out string reason)
                    : DiplomacyTradeSystem.SignRecruitmentDeal(state, myK.id, targetK.id, out reason);
                if (ok) _manager.NotifyStateChanged(reason);
                SetStatus(reason);
                RefreshNow();
            }
            else if (!hasRecDeal)
            {
                var motion = new PoliticalMotion
                {
                    kingdomId = myK.id,
                    proposerLordId = player.id,
                    motionType = MotionType.RecruitmentPact,
                    targetKingdomId = targetK.id
                };
                if (PoliticsSystem.ProposeMotion(state, _manager.World, motion, out string reason))
                    _manager.NotifyStateChanged(reason);
                SetStatus(reason);
                RefreshNow();
            }
        }

        private void OnCycleTariffClicked()
        {
            if (!TryGetDiplomacyPair(out CampaignState state, out LordState player, out KingdomState myK, out KingdomState targetK))
                return;

            KingdomTariffEntry cur = myK.GetTariff(targetK.id);
            float curRate = cur != null ? cur.rate : DiplomacyTradeSystem.GetEffectiveTariff(state, myK.id, targetK.id, out _);
            float nextRate = GetNextTariffStep(curRate);

            if (player.isRuler)
            {
                if (DiplomacyTradeSystem.SetKingdomTariff(state, myK.id, targetK.id, nextRate, embargo: false, out string reason))
                    _manager.NotifyStateChanged(reason);
                SetStatus(reason);
                RefreshNow();
            }
            else
            {
                var motion = new PoliticalMotion
                {
                    kingdomId = myK.id,
                    proposerLordId = player.id,
                    motionType = MotionType.TariffChange,
                    targetKingdomId = targetK.id,
                    newTaxRate = nextRate
                };
                if (PoliticsSystem.ProposeMotion(state, _manager.World, motion, out string reason))
                    _manager.NotifyStateChanged(reason);
                SetStatus(reason);
                RefreshNow();
            }
        }

        private void OnToggleEmbargoClicked()
        {
            if (!TryGetDiplomacyPair(out CampaignState state, out LordState player, out KingdomState myK, out KingdomState targetK))
                return;

            KingdomTariffEntry cur = myK.GetTariff(targetK.id);
            bool currentlyEmbargoed = cur != null && cur.embargo;

            if (player.isRuler)
            {
                bool nextEmb = !currentlyEmbargoed;
                float nextRate = nextEmb ? 1.0f : 0.10f;
                if (DiplomacyTradeSystem.SetKingdomTariff(state, myK.id, targetK.id, nextRate, nextEmb, out string reason))
                    _manager.NotifyStateChanged(reason);
                SetStatus(reason);
                RefreshNow();
            }
            else
            {
                PoliticalMotion motion = currentlyEmbargoed
                    ? new PoliticalMotion
                    {
                        kingdomId = myK.id,
                        proposerLordId = player.id,
                        motionType = MotionType.TariffChange,
                        targetKingdomId = targetK.id,
                        newTaxRate = 0.10f,
                        summary = $"Lift Trade Embargo on {targetK.name}"
                    }
                    : new PoliticalMotion
                    {
                        kingdomId = myK.id,
                        proposerLordId = player.id,
                        motionType = MotionType.Embargo,
                        targetKingdomId = targetK.id
                    };

                if (PoliticsSystem.ProposeMotion(state, _manager.World, motion, out string reason))
                    _manager.NotifyStateChanged(reason);
                SetStatus(reason);
                RefreshNow();
            }
        }

        private bool TryGetDiplomacyPair(out CampaignState state, out LordState player, out KingdomState myK, out KingdomState targetK)
        {
            state = _manager != null ? _manager.State : null;
            player = state != null ? state.GetPlayerLord() : null;
            myK = (state != null && player != null) ? state.GetKingdom(player.kingdomId) : null;
            targetK = state != null ? state.GetKingdom(_selectedKingdomId) : null;
            return state != null && player != null && myK != null && targetK != null && myK.id != targetK.id;
        }

        private static float GetNextTariffStep(float currentRate)
        {
            for (int i = 0; i < TariffCycleSteps.Length; i++)
            {
                if (TariffCycleSteps[i] > currentRate + 0.01f)
                    return TariffCycleSteps[i];
            }
            return TariffCycleSteps[0];
        }

    }
}
