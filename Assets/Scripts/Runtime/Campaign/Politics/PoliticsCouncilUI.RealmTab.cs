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
        // REFRESH: HEADER & TABS
        // =====================================================================

        private void UpdateHeaderAndTabs(CampaignState state, LordState player, KingdomState kingdom)
        {
            string sysLabel = CampaignEnumHelpers.GetPoliticalSystemLabel(kingdom.politicalSystem);
            _headerSubtitle.text = $"{kingdom.name} ({sysLabel})  |  Treasury: {player.gold:0}u  |  Inf: {player.influence:0.#}  |  Renown: {player.renown:0.#}";

            int pendingCount = CountPendingMotionsAndChallenges(state, player, kingdom.id);
            _tabButtons[0].label.text = "Realm & Political System";
            _tabButtons[1].label.text = pendingCount > 0
                ? $"Motions, Grants & Challenges ({pendingCount})"
                : "Motions, Grants & Challenges";
            _tabButtons[2].label.text = "Lords, Factions & Sovereignty";

            for (int i = 0; i < _tabButtons.Length; i++)
                BloodlinesUIHelper.SetButtonActiveStyle(_tabButtons[i], _white, i == _activeTab);
        }

        private static int CountPendingMotionsAndChallenges(CampaignState state, LordState player, int kingdomId)
        {
            int count = 0;
            if (state.motions != null)
            {
                for (int i = 0; i < state.motions.Count; i++)
                {
                    PoliticalMotion m = state.motions[i];
                    if (m != null && !m.resolved && m.kingdomId == kingdomId)
                        count++;
                }
            }
            if (state.clanChallenges != null && player != null)
            {
                for (int i = 0; i < state.clanChallenges.Count; i++)
                {
                    ClanChallengeEvent ev = state.clanChallenges[i];
                    if (ev != null && !ev.resolved && (ev.targetLordId == player.id || ev.challengerLordId == player.id))
                        count++;
                }
            }
            return count;
        }

        // =====================================================================
        // REFRESH: TAB 0 — REALM & MOTION COMPOSER
        // =====================================================================

        private void RefreshTab0RealmAndComposer(CampaignState state, CongiaWorldBlueprint world, LordState player, KingdomState kingdom)
        {
            _realmCrestImg.color = ParseHexColor(kingdom.colorHex, BloodlinesUIHelper.MainRed);
            _realmTitleText.text = string.IsNullOrEmpty(kingdom.fullName) ? kingdom.name : kingdom.fullName;

            string sysName = CampaignEnumHelpers.GetPoliticalSystemLabel(kingdom.politicalSystem);
            _realmSystemTitleText.text = $"Active Government: {sysName}";
            _realmSystemRulesText.text = GetDetailedPoliticalSystemRules(kingdom.politicalSystem);

            LordState ruler = state.GetLord(kingdom.rulerLordId);
            string rulerStr = ruler != null
                ? ruler.FullTitle(kingdom.politicalSystem) + (ruler.isPlayer ? " (YOU)" : $" (Rel: {ruler.GetRelation(player.id):+0;-0;0})")
                : "Vacant";

            int fiefCount = state.GetFiefsOwnedByKingdom(kingdom.id).Count;
            int lordCount = state.GetLordsInKingdom(kingdom.id).Count;

            string suzerainStr = "Independent";
            if (kingdom.suzerainKingdomId > 0)
            {
                KingdomState suz = state.GetKingdom(kingdom.suzerainKingdomId);
                suzerainStr = suz != null ? $"Vassal of {suz.name}" : $"Vassal (#{kingdom.suzerainKingdomId})";
            }

            var vassalNames = new List<string>();
            if (state.kingdoms != null)
            {
                for (int i = 0; i < state.kingdoms.Count; i++)
                {
                    KingdomState k = state.kingdoms[i];
                    if (k != null && k.suzerainKingdomId == kingdom.id)
                        vassalNames.Add(k.name);
                }
            }
            string vassalStr = vassalNames.Count > 0 ? string.Join(", ", vassalNames) : "None";

            string electionNote = string.Empty;
            if (kingdom.politicalSystem == PoliticalSystemType.MerchantRepublic)
            {
                int daysToElec = Math.Max(0, kingdom.nextElectionDay - state.totalDays);
                electionNote = $"\n<b>Next Doge Election:</b> in {daysToElec} days";
            }

            _realmStatsText.text =
                $"<b>Sovereign / Head of State:</b> {rulerStr}\n" +
                $"<b>Vassal Tax Rate:</b> {Math.Round(kingdom.vassalTaxRate * 100f)}%   |   <b>Crown Treasury:</b> {kingdom.treasury:0} uncia\n" +
                $"<b>Realm Size:</b> {fiefCount} Fiefs   |   <b>Noble Houses:</b> {lordCount}   |   <b>War Exhaustion:</b> {kingdom.warExhaustion:0.#}%\n" +
                $"<b>Suzerainty:</b> {suzerainStr}\n" +
                $"<b>Vassal Realms:</b> {vassalStr}{electionNote}";

            int ownedFiefs = state.GetFiefsOwnedByLord(player.id).Count;
            int curSquads = player.army != null && player.army.squads != null ? player.army.squads.Count : 0;
            int soldiers = LogisticsSystem.GetSoldierCount(player.army);
            float dailySup = soldiers * LogisticsSystem.DailySupplyPerSoldier;
            string rankTitle = CampaignEnumHelpers.GetRankTitle(player.rank, kingdom.politicalSystem);

            string domainLine = string.Empty;
            if (kingdom.politicalSystem == PoliticalSystemType.NomadicClanMeritocracy)
            {
                int domLimit = PoliticsSystem.GetClanDomainLimit(player);
                string col = ownedFiefs > domLimit ? "#EE4444" : "#E8C257";
                domainLine = $"\n<b>Clan Domain Limit:</b> <color={col}>{ownedFiefs} / {domLimit}</color> (2 + Renown/35; exceeding triggers Clan Challenges!)";
            }
            else if (kingdom.politicalSystem == PoliticalSystemType.ImperialBureaucracy)
            {
                domainLine = $"\n<b>Imperial Merit:</b> <color=#E8C257>{player.imperialMerit:0.#}</color> (grows monthly via fiefs & Courthouses)";
            }

            _playerStandingText.text =
                $"<b>Title & Rank:</b> {rankTitle} {player.name} of {player.houseName}   |   <b>Fiefs Held:</b> {ownedFiefs}\n" +
                $"<b>Warhost:</b> {curSquads} Squads ({soldiers} men, -{dailySup:0.#} sup/d)   |   <b>Personal Gold:</b> <color=#E8C257>{player.gold:0} uncia</color>\n" +
                $"<b>Influence:</b> {player.influence:0.#}   |   <b>Renown:</b> {player.renown:0.#}   |   <b>Imperial Merit:</b> {player.imperialMerit:0.#}{domainLine}";

            // Refresh Composer Buttons & Target Picker
            for (int i = 0; i < _motionTypeBtns.Length; i++)
                BloodlinesUIHelper.SetButtonActiveStyle(_motionTypeBtns[i], _white, ProposableTypes[i] == _composeType);

            RefreshComposerTargets(state, player, kingdom);
        }

        private void RefreshComposerTargets(CampaignState state, LordState player, KingdomState kingdom)
        {
            ClearChildren(_composeTargetContent);
            BloodlinesButtonSprites b2 = _theme != null ? _theme.button2 : default;

            if (_composeType == MotionType.PoliticalLawReform)
            {
                PoliticalSystemType[] allSystems =
                {
                    PoliticalSystemType.FeudalMonarchy,
                    PoliticalSystemType.ImperialBureaucracy,
                    PoliticalSystemType.MerchantRepublic,
                    PoliticalSystemType.NomadicClanMeritocracy
                };
                for (int i = 0; i < allSystems.Length; i++)
                {
                    PoliticalSystemType sys = allSystems[i];
                    bool isCurrent = sys == kingdom.politicalSystem;
                    bool selected = !isCurrent && sys == _composeSystem;
                    string tag = isCurrent ? " <color=#999999>(Current)</color>" : string.Empty;
                    string label = $"<b>{CampaignEnumHelpers.GetPoliticalSystemLabel(sys)}</b>{tag}\n<size=12><color=#C0C0C0>{CampaignEnumHelpers.GetPoliticalSystemSummary(sys)}</color></size>";

                    StyledButton btn = BloodlinesUIHelper.CreateButton(_composeTargetContent, $"SysOpt_{i}", label, 14, _bodyFont, b2, _white, selected,
                        Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                        () =>
                        {
                            _composeSystem = sys;
                            RefreshNow();
                        });
                    btn.button.interactable = !isCurrent;
                    SetRowHeight(btn.button.gameObject, 66f);
                }
            }
            else if (_composeType == MotionType.TaxLawChange)
            {
                float[] rates = { 0f, 0.05f, 0.10f, 0.15f, 0.20f, 0.25f, 0.35f };
                string[] notes =
                {
                    "0% — Tax-Free Nobility (Lords rejoice; Crown receives no tithe)",
                    "5% — Light Vassal Tithe (High noble support)",
                    "10% — Moderate Vassal Tithe",
                    "15% — Standard Feudal Tithe",
                    "20% — Heavy Crown Levy (Vassals resist; Sovereign favors)",
                    "25% — Severe Crown Levy",
                    "35% — Maximum War Tithe (Strong vassal opposition)"
                };
                for (int i = 0; i < rates.Length; i++)
                {
                    float r = rates[i];
                    bool isCurrent = Mathf.Abs(r - kingdom.vassalTaxRate) < 0.005f;
                    bool selected = Mathf.Abs(r - _composeTaxRate) < 0.005f;
                    string curTag = isCurrent ? " <color=#E8C257>(Current)</color>" : string.Empty;
                    StyledButton btn = BloodlinesUIHelper.CreateButton(_composeTargetContent, $"TaxOpt_{i}", notes[i] + curTag, 14, _bodyFont, b2, _white, selected,
                        Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                        () =>
                        {
                            _composeTaxRate = r;
                            RefreshNow();
                        });
                    SetRowHeight(btn.button.gameObject, 42f);
                }
            }
            else
            {
                // Foreign kingdom picker for DeclareWar, TradePact, Embargo
                if (state.kingdoms != null)
                {
                    for (int i = 0; i < state.kingdoms.Count; i++)
                    {
                        KingdomState k = state.kingdoms[i];
                        if (k == null || k.id == kingdom.id) continue;

                        int kid = k.id;
                        DiplomaticStance stance = DiplomacyTradeSystem.GetRelation(state, kingdom.id, kid);
                        bool atWar = DiplomacyTradeSystem.AreAtWar(state, kingdom.id, kid);
                        bool truce = DiplomacyTradeSystem.HasActiveTruce(state, kingdom.id, kid);
                        float tariff = DiplomacyTradeSystem.GetEffectiveTariff(state, kingdom.id, kid, out bool embargoed);
                        int kFiefs = state.GetFiefsOwnedByKingdom(kid).Count;

                        string statusTag = atWar ? "<color=#EE4444>AT WAR</color>"
                            : (truce ? "<color=#E8C257>TRUCE</color>"
                            : (embargoed ? "<color=#E88844>EMBARGO</color>"
                            : $"{stance}, Tariff {Math.Round(tariff * 100f)}%"));

                        bool selected = _composeTargetKingdomId == kid;
                        string specHint = string.Empty;
                        if (_composeType == MotionType.RecruitmentPact)
                        {
                            NationSpecialtyDef sDef = NationSpecialtyDatabase.GetSpecialty(kid);
                            if (sDef != null)
                                specHint = $" — <color=#8CD97A>{sDef.title}</color>";
                        }
                        string lbl = $"<b>{k.name}</b> ({kFiefs} fiefs) — {statusTag}{specHint}";
                        StyledButton btn = BloodlinesUIHelper.CreateButton(_composeTargetContent, $"KTarget_{kid}", lbl, 14, _bodyFont, b2, _white, selected,
                            Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                            () =>
                            {
                                _composeTargetKingdomId = kid;
                                RefreshNow();
                            });
                        SetRowHeight(btn.button.gameObject, 42f);
                    }
                }
            }

            // Update Motion Preview & Cost
            float cost = PoliticsSystem.GetMotionProposalCost(_composeType);
            bool hasInf = player.influence >= cost;
            string motionDesc = BuildComposerPreviewDescription(state, kingdom);
            string infColor = hasInf ? "#E8C257" : "#EE4444";

            _composePreviewText.text =
                $"<b>Draft Motion:</b> {motionDesc}\n" +
                $"<b>Cost:</b> <color={infColor}>{cost:0} Influence</color> (Have {player.influence:0.#})  |  Council deliberates for {PoliticsSystem.DefaultCouncilMotionDays} days.";

            bool targetValid = true;
            if (_composeType == MotionType.PoliticalLawReform && _composeSystem == kingdom.politicalSystem)
                targetValid = false;
            else if ((_composeType == MotionType.DeclareWar || _composeType == MotionType.TradePact ||
                      _composeType == MotionType.RecruitmentPact || _composeType == MotionType.Embargo) &&
                     (_composeTargetKingdomId <= 0 || state.GetKingdom(_composeTargetKingdomId) == null))
                targetValid = false;

            _proposeSubmitBtn.button.interactable = hasInf && targetValid;
            _proposeSubmitBtn.label.text = $"Propose to Council ({cost:0} Inf)";
        }

        private string BuildComposerPreviewDescription(CampaignState state, KingdomState kingdom)
        {
            KingdomState tk = state.GetKingdom(_composeTargetKingdomId);
            string tkName = tk != null ? tk.name : "(Select a Kingdom)";
            switch (_composeType)
            {
                case MotionType.PoliticalLawReform:
                    return $"Reform {kingdom.name} to {CampaignEnumHelpers.GetPoliticalSystemLabel(_composeSystem)}";
                case MotionType.TaxLawChange:
                    return $"Set Vassal Tax Law to {Math.Round(_composeTaxRate * 100f)}% (currently {Math.Round(kingdom.vassalTaxRate * 100f)}%)";
                case MotionType.DeclareWar:
                    return $"Declare War on {tkName}";
                case MotionType.TradePact:
                    return $"Sign 0% Tariff Trade Pact with {tkName}";
                case MotionType.RecruitmentPact:
                    return $"Sign Recruitment Deal with {tkName} (15% royalty per recruit)";
                case MotionType.Embargo:
                    return $"Impose Trade Embargo on {tkName}";
                default:
                    return _composeType.ToString();
            }
        }

        private void EnsureValidComposeTargets()
        {
            if (_manager == null || _manager.State == null) return;
            CampaignState state = _manager.State;
            LordState player = state.GetPlayerLord();
            if (player == null) return;
            KingdomState myK = state.GetKingdom(player.kingdomId);
            if (myK == null) return;

            if (_composeSystem == myK.politicalSystem)
            {
                PoliticalSystemType[] all =
                {
                    PoliticalSystemType.FeudalMonarchy,
                    PoliticalSystemType.ImperialBureaucracy,
                    PoliticalSystemType.MerchantRepublic,
                    PoliticalSystemType.NomadicClanMeritocracy
                };
                for (int i = 0; i < all.Length; i++)
                {
                    if (all[i] != myK.politicalSystem)
                    {
                        _composeSystem = all[i];
                        break;
                    }
                }
            }

            if (_composeTargetKingdomId <= 0 || _composeTargetKingdomId == myK.id || state.GetKingdom(_composeTargetKingdomId) == null)
            {
                _composeTargetKingdomId = -1;
                if (state.kingdoms != null)
                {
                    for (int i = 0; i < state.kingdoms.Count; i++)
                    {
                        if (state.kingdoms[i] != null && state.kingdoms[i].id != myK.id)
                        {
                            _composeTargetKingdomId = state.kingdoms[i].id;
                            break;
                        }
                    }
                }
            }
        }

        private void OnProposeMotionClicked()
        {
            if (_manager == null || _manager.State == null || _manager.World == null) return;
            CampaignState state = _manager.State;
            LordState player = state.GetPlayerLord();
            if (player == null) return;

            var draft = new PoliticalMotion
            {
                kingdomId = player.kingdomId,
                proposerLordId = player.id,
                motionType = _composeType,
                targetSystem = _composeSystem,
                newTaxRate = _composeTaxRate,
                targetKingdomId = _composeTargetKingdomId,
                daysRemaining = PoliticsSystem.DefaultCouncilMotionDays
            };

            if (PoliticsSystem.ProposeMotion(state, _manager.World, draft, out string reason))
            {
                _activeTab = 1; // Jump directly to active motions feed so player sees it live
                SetStatus(reason);
                _manager.NotifyStateChanged(reason);
            }
            else
            {
                SetStatus(reason);
                RefreshNow();
            }
        }

    }
}
