using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace WarGame.Campaign
{
    public partial class DynastyCourtUI
    {
        private void BuildManorAndCouncilTab(CampaignState state, RectTransform root)
        {
            BloodlinesUIHelper.CreateScrollView(root, "ManorCouncilScroll", 8f,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, out RectTransform content);

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;
            LordState player = state.GetPlayerLord();
            if (player == null)
            {
                AddSimpleLine(content, "No player house available.", 28f);
                return;
            }

            HouseManorState manor = HouseCouncilAndManorEngine.GetOrCreateManor(state, player.id);
            bool manorActive = HouseCouncilAndManorEngine.IsManorActive(state, player.id, out string statusReason);
            HouseCouncilBonuses bonuses = HouseCouncilAndManorEngine.ComputeCouncilBonuses(state, player.id);
            FiefState seatFief = state.GetFief(manor.seatFiefId);
            CongiaFiefDef seatDef = _manager.World != null && seatFief != null ? _manager.World.GetFief(seatFief.fiefId) : null;
            string seatName = seatDef != null ? seatDef.DisplayName : (seatFief != null ? $"Fief #{seatFief.fiefId}" : "None");

            // 1. House Seat & Status Header
            AddSectionHeader(content, "House Seat & Manor Status");
            RectTransform seatCard = CreateBox(content, "SeatCard", 64f, new Color(0.14f, 0.10f, 0.08f, 0.94f));
            string activeCol = manorActive ? "#8CD97A" : "#F05A4A";
            string upgStr = manor.hasActiveUpgrade
                ? $"  •  <color=#E8C257>Upgrading {ManorAndCouncilCatalog.GetWingName(manor.upgradingWing)} → Lv {manor.upgradeTargetLevel} ({manor.upgradeDaysRemaining}d/{manor.upgradeTotalDays}d)</color>"
                : "  •  <color=#A8A8A8>Queue Idle (independent of city buildings)</color>";
            BloodlinesUIHelper.CreateText(seatCard, "SeatTxt",
                $"<b>House Seat:</b> {seatName}   |   <color={activeCol}>{statusReason}</color>\n" +
                $"<size=11>Treasury: <color=#E8C257>{player.gold:0}u</color>  •  Influence: {player.influence:0.#}  •  Seats: {bonuses.seatedCount}/{bonuses.seatCapacity}{upgStr}</size>",
                12, TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 0f), new Vector2(0.76f, 1f), new Vector2(10f, 4f), new Vector2(-4f, -4f),
                _bodyFont, FontStyle.Normal);

            if (seatFief != null)
            {
                BloodlinesUIHelper.CreateButton(seatCard, "ViewSeatBtn", "Inspect Seat", 11, _bodyFont, b1, _white, false,
                    new Vector2(0.78f, 0.20f), new Vector2(0.98f, 0.80f), Vector2.zero, Vector2.zero,
                    () =>
                    {
                        Close();
                        _manager.SelectFief(seatFief.fiefId, focusCamera: true);
                    });
            }

            // 2. Manor Wing Upgrades (Lv 1-10)
            AddSectionHeader(content, "Manor Wings (Dedicated Queue • Max Lv 10)");
            ManorWingType[] wings = { ManorWingType.CouncilRoom, ManorWingType.Library, ManorWingType.BanquetHall };
            for (int i = 0; i < wings.Length; i++)
            {
                ManorWingType wing = wings[i];
                int curLv = manor.GetWingLevel(wing);
                HouseCouncilAndManorEngine.PreviewManorUpgrade(
                    state, player.id, wing, out float cost, out int days, out int targetLv, out bool canStart, out string blockReason);

                RectTransform wCard = CreateBox(content, $"Wing_{wing}", 62f, new Color(0.11f, 0.09f, 0.09f, 0.92f));
                string title = $"<b>{ManorAndCouncilCatalog.GetWingName(wing)}</b>  <color=#E8C257>Lv {curLv}/{ManorAndCouncilCatalog.MaxWingLevel}</color>";
                string desc = ManorAndCouncilCatalog.GetWingSummary(wing, curLv);
                if (!canStart && curLv < ManorAndCouncilCatalog.MaxWingLevel && !string.IsNullOrEmpty(blockReason))
                    desc += $"\n<color=#E08060>{blockReason}</color>";
                else if (canStart)
                    desc += $"\n<color=#8CD97A>Next Lv {targetLv}: {cost:0}u • {days} days</color>";

                BloodlinesUIHelper.CreateText(wCard, "Info", $"{title}\n<size=10>{desc}</size>",
                    12, TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                    new Vector2(0f, 0f), new Vector2(0.72f, 1f), new Vector2(10f, 2f), new Vector2(-4f, -2f),
                    _bodyFont, FontStyle.Normal);

                string btnLbl = curLv >= ManorAndCouncilCatalog.MaxWingLevel ? "MAXED" : $"Upgrade Lv {targetLv}\n({cost:0}u)";
                StyledButton ub = BloodlinesUIHelper.CreateButton(wCard, $"Upg_{wing}", btnLbl, 10, _bodyFont, b3, _white, canStart,
                    new Vector2(0.74f, 0.14f), new Vector2(0.98f, 0.86f), Vector2.zero, Vector2.zero,
                    () =>
                    {
                        bool ok = HouseCouncilAndManorEngine.StartManorUpgrade(state, player.id, wing, out string msg);
                        SetFeedback(ok ? $"Started {ManorAndCouncilCatalog.GetWingName(wing)} → Lv {targetLv} ({days}d)." : msg);
                    });
                ub.button.interactable = canStart;
            }

            // 3. Aggregate Council Bonuses Banner
            AddSectionHeader(content, "Active House Council Bonuses (All 6 Stats Combined)");
            RectTransform bCard = CreateBox(content, "BonusesBanner", 66f, new Color(0.10f, 0.12f, 0.10f, 0.92f));
            string bonusTxt = manorActive
                ? $"<b>Martial</b> +{bonuses.martialPts:0} (Power +{(bonuses.warhostCombatPowerMult - 1f) * 100f:0.#}%, Garr +{(bonuses.garrisonRegenMult - 1f) * 100f:0.#}%)   •   " +
                  $"<b>Steward</b> +{bonuses.stewardshipPts:0} (Income +{(bonuses.taxAndTradeIncomeMult - 1f) * 100f:0.#}%, Build +{(bonuses.buildSpeedMult - 1f) * 100f:0.#}%)\n" +
                  $"<b>Diplomacy</b> +{bonuses.diplomacyPts:0} (Bond +{(bonuses.bondAndLobbyGainMult - 1f) * 100f:0.#}%, Marr +{bonuses.marriageAcceptanceBonus:0.#}, Vote +{(bonuses.motionVoteWeightMult - 1f) * 100f:0.#}%)   •   " +
                  $"<b>Intrigue</b> +{bonuses.intriguePts:0} (Plot +{(bonuses.plotProgressSpeedMult - 1f) * 100f:0.#}%, SpyDef {bonuses.spyDefenseLeakMult * 100f:0}%)\n" +
                  $"<b>Valor</b> +{bonuses.valorPts:0} (Renown +{(bonuses.battleRenownMult - 1f) * 100f:0.#}%, Cmd +{bonuses.commanderCombatBonus * 100f:0.#}%)   •   " +
                  $"<b>Scholar</b> +{bonuses.scholarshipPts:0.#} (Train +{bonuses.scholarshipTrainingBonusPct * 100f:0.#}%, Work +{bonuses.scholarshipWorkQualityBonus:0.#}q)"
                : "<color=#F05A4A>Council bonuses are paused until your House Seat is reclaimed or relocated.</color>";
            BloodlinesUIHelper.CreateText(bCard, "BonusTxt", bonusTxt, 10, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.MainWhite, Vector2.zero, Vector2.one, new Vector2(10f, 4f), new Vector2(-10f, -4f),
                _bodyFont, FontStyle.Normal);

            // 4. Seated Council Members
            AddSectionHeader(content, $"Seated Councilors ({bonuses.seatedCount}/{bonuses.seatCapacity})");
            if (manor.councilMemberCharIds == null || manor.councilMemberCharIds.Count == 0)
            {
                AddSimpleLine(content, "No councilors seated yet. Appoint adult family members or hire Local Notables below.", 24f);
            }
            else
            {
                for (int i = 0; i < manor.councilMemberCharIds.Count; i++)
                {
                    DynastyCharacter cm = state.dynasty.GetCharacter(manor.councilMemberCharIds[i]);
                    if (cm == null || !cm.isAlive) continue;
                    int cid = cm.charId;
                    string tag = cm.isLocalNotable ? $"<color=#E8C257>Notable ({cm.monthlyStipend:0}u/mo)</color>" : (cm.isHeir ? "<color=#8CD97A>Heir (0u)</color>" : "<color=#72B8F0>Family (0u)</color>");
                    float schPts = ManorAndCouncilCatalog.ComputeScholarshipPoints(cm);
                    RectTransform row = CreateBox(content, $"Seated_{cid}", 48f, new Color(0.12f, 0.10f, 0.10f, 0.92f));
                    BloodlinesUIHelper.CreateText(row, "Txt",
                        $"<b>{cm.FullName}</b> ({cm.age}y)  •  {tag}\n" +
                        $"<size=10>M:{cm.martial} S:{cm.stewardship} D:{cm.diplomacy} I:{cm.intrigue} V:{cm.valor} Edu:{cm.education:0} ({UniversityCatalog.GetDegreeLabel(cm.degree)}, +{schPts:0.#} sch)</size>",
                        11, TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                        new Vector2(0f, 0f), new Vector2(0.76f, 1f), new Vector2(10f, 0f), Vector2.zero, _bodyFont, FontStyle.Normal);
                    BloodlinesUIHelper.CreateButton(row, "Inspect", "Inspect", 10, _bodyFont, b1, _white, false,
                        new Vector2(0.77f, 0.18f), new Vector2(0.87f, 0.82f), Vector2.zero, Vector2.zero,
                        () => { _selectedCharId = cid; RefreshNow(); });
                    BloodlinesUIHelper.CreateButton(row, "Dismiss", "Dismiss", 10, _bodyFont, b3, _white, false,
                        new Vector2(0.88f, 0.18f), new Vector2(0.98f, 0.82f), Vector2.zero, Vector2.zero,
                        () =>
                        {
                            HouseCouncilAndManorEngine.DismissCouncilMember(state, player.id, cid);
                            SetFeedback($"Dismissed {cm.FullName} from the House Council.");
                        });
                }
            }

            // 5. Eligible Family & Spouses
            AddSectionHeader(content, "Eligible Family & Spouses (0u/mo)");
            List<DynastyCharacter> family = HouseCouncilAndManorEngine.GetEligibleFamilyForCouncil(state, player.id);
            if (family.Count == 0)
            {
                AddSimpleLine(content, "No idle adult (16+) family members at court. (University students, married-out kin & marching companions are away.)", 26f);
            }
            else
            {
                for (int i = 0; i < family.Count; i++)
                {
                    DynastyCharacter fc = family[i];
                    int fid = fc.charId;
                    bool hasSeat = bonuses.seatedCount < bonuses.seatCapacity;
                    string role = fc.isHeir ? "Heir" : (fc.originHouseLordId == player.id ? "Kin" : "Spouse/Consort");
                    RectTransform row = CreateBox(content, $"EligFam_{fid}", 44f, new Color(0.11f, 0.10f, 0.12f, 0.90f));
                    BloodlinesUIHelper.CreateText(row, "Txt",
                        $"<b>{fc.FullName}</b> ({fc.age}y, {role})\n" +
                        $"<size=10>M:{fc.martial} S:{fc.stewardship} D:{fc.diplomacy} I:{fc.intrigue} V:{fc.valor} Edu:{fc.education:0}</size>",
                        11, TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                        new Vector2(0f, 0f), new Vector2(0.76f, 1f), new Vector2(10f, 0f), Vector2.zero, _bodyFont, FontStyle.Normal);
                    StyledButton ab = BloodlinesUIHelper.CreateButton(row, "Appoint", hasSeat ? "Appoint" : "Full", 10, _bodyFont, b3, _white, hasSeat,
                        new Vector2(0.79f, 0.18f), new Vector2(0.98f, 0.82f), Vector2.zero, Vector2.zero,
                        () =>
                        {
                            bool ok = HouseCouncilAndManorEngine.AppointFamilyToCouncil(state, player.id, fid, out string msg);
                            SetFeedback(ok ? $"Appointed {fc.FullName} to your House Council." : msg);
                        });
                    ab.button.interactable = hasSeat;
                }
            }

            // 6. Regional Local Notables Pool
            AddSectionHeader(content, "Local Notables from Region (Stipend 12–24u/mo)");
            RectTransform poolHdr = CreateBox(content, "PoolHdr", 34f, new Color(0.12f, 0.10f, 0.08f, 0.88f));
            BloodlinesUIHelper.CreateText(poolHdr, "Txt",
                "Rotating regional candidates with modest stats. Refreshes yearly for free, or summon new ones now.",
                10, TextAnchor.MiddleLeft, BloodlinesUIHelper.MutedGrey,
                new Vector2(0f, 0f), new Vector2(0.70f, 1f), new Vector2(10f, 0f), Vector2.zero, _bodyFont, FontStyle.Normal);
            BloodlinesUIHelper.CreateButton(poolHdr, "InviteBtn",
                $"Invite Notables ({ManorAndCouncilCatalog.InviteNotablesGoldCost:0}u)", 10, _bodyFont, b1, _white, false,
                new Vector2(0.72f, 0.12f), new Vector2(0.98f, 0.88f), Vector2.zero, Vector2.zero,
                () =>
                {
                    bool ok = HouseCouncilAndManorEngine.RefreshNotablePool(state, player.id, payGold: true, out string msg, _manager.Sim?.Rng);
                    SetFeedback(ok ? "Summoned a fresh pool of regional notables." : msg);
                });

            if (manor.notablePool != null)
            {
                for (int i = 0; i < manor.notablePool.Count; i++)
                {
                    LocalNotableCandidate cand = manor.notablePool[i];
                    if (cand == null) continue;
                    int candId = cand.candidateId;
                    bool canHire = bonuses.seatedCount < bonuses.seatCapacity && player.gold >= cand.monthlyStipend;
                    string traits = cand.hasTraitB ? $"{cand.traitA}, {cand.traitB}" : cand.traitA.ToString();
                    RectTransform row = CreateBox(content, $"Cand_{candId}", 46f, new Color(0.10f, 0.10f, 0.10f, 0.90f));
                    BloodlinesUIHelper.CreateText(row, "Txt",
                        $"<b>{cand.firstName} {cand.epithet}</b> ({cand.age}y, {cand.gender})  •  <color=#E8C257>{cand.monthlyStipend:0}u/mo</color>\n" +
                        $"<size=10>M:{cand.martial} S:{cand.stewardship} D:{cand.diplomacy} I:{cand.intrigue} V:{cand.valor} Edu:{cand.education:0}  •  {traits}</size>",
                        11, TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                        new Vector2(0f, 0f), new Vector2(0.76f, 1f), new Vector2(10f, 0f), Vector2.zero, _bodyFont, FontStyle.Normal);
                    StyledButton hb = BloodlinesUIHelper.CreateButton(row, "Hire", "Hire & Seat", 10, _bodyFont, b3, _white, canHire,
                        new Vector2(0.78f, 0.18f), new Vector2(0.98f, 0.82f), Vector2.zero, Vector2.zero,
                        () =>
                        {
                            bool ok = HouseCouncilAndManorEngine.HireLocalNotableToCouncil(state, player.id, candId, out string msg);
                            SetFeedback(ok ? $"Hired {cand.firstName} {cand.epithet} to the House Council ({cand.monthlyStipend:0}u/mo)." : msg);
                        });
                    hb.button.interactable = canHire;
                }
            }
        }
    }
}
