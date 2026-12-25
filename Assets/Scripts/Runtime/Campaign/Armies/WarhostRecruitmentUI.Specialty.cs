using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace WarGame.Campaign
{
    public partial class WarhostRecruitmentUI
    {
        private int _selectedRecruitFiefId = -1;
        private StyledButton _fiefPrevBtn;
        private StyledButton _fiefNextBtn;
        private Text _fiefSelectorText;
        private List<int> _eligibleRecruitFiefIds = new List<int>();

        private void BuildFiefSelectorStrip(RectTransform col, BloodlinesButtonSprites b1)
        {
            _fiefPrevBtn = BloodlinesUIHelper.CreateButton(col, "FiefPrevBtn", "<", 14, _bodyFont, b1, _white, false,
                new Vector2(0.02f, 1f), new Vector2(0.09f, 1f), new Vector2(0f, -72f), new Vector2(0f, -46f),
                () => CycleSelectedRecruitFief(-1));

            RectTransform midBg = BloodlinesUIHelper.CreatePanel(col, "FiefSelBg", _theme, _white,
                new Vector2(0.10f, 1f), new Vector2(0.90f, 1f), new Vector2(0f, -72f), new Vector2(0f, -46f), false);
            _fiefSelectorText = BloodlinesUIHelper.CreateText(midBg, "FiefSelTxt", "Stationed Fief", 12,
                TextAnchor.MiddleCenter, BloodlinesUIHelper.GoldAccent,
                Vector2.zero, Vector2.one, new Vector2(6f, 0f), new Vector2(-6f, 0f), _bodyFont, FontStyle.Bold);

            _fiefNextBtn = BloodlinesUIHelper.CreateButton(col, "FiefNextBtn", ">", 14, _bodyFont, b1, _white, false,
                new Vector2(0.91f, 1f), new Vector2(0.98f, 1f), new Vector2(0f, -72f), new Vector2(0f, -46f),
                () => CycleSelectedRecruitFief(1));
        }

        private void RefreshEligibleRecruitFiefs(CampaignState state, CongiaWorldBlueprint world, LordState player, FiefState curFief)
        {
            _eligibleRecruitFiefIds.Clear();
            if (state == null || player == null) return;

            var seen = new HashSet<int>();
            // 1. Current stationed fief (always first if valid & accessible)
            if (curFief != null && !player.army.isMoving && !player.army.isInSiege &&
                FiefGovernanceSystem.CanRecruitOrReinforceAtFief(state, player.id, curFief.fiefId, out _, out _))
            {
                if (seen.Add(curFief.fiefId))
                    _eligibleRecruitFiefIds.Add(curFief.fiefId);
            }

            // 2. All personally owned or spouse-managed accessible fiefs
            if (state.fiefs != null)
            {
                for (int i = 0; i < state.fiefs.Count; i++)
                {
                    FiefState f = state.fiefs[i];
                    if (f != null && !f.IsOccupied && !(f.siege != null && f.siege.active) &&
                        DynastySystem.CanManageFief(state, player.id, f) && seen.Add(f.fiefId))
                    {
                        _eligibleRecruitFiefIds.Add(f.fiefId);
                    }
                }
            }

            // 3. Best eligible fief per foreign kingdom (preferring Capital / highest military infra)
            if (state.kingdoms != null)
            {
                for (int k = 0; k < state.kingdoms.Count; k++)
                {
                    KingdomState ks = state.kingdoms[k];
                    if (ks == null || ks.id == player.kingdomId) continue;
                    if (!DiplomacyTradeSystem.CanRecruitAtForeignKingdom(state, player.kingdomId, ks.id, out _, out _))
                        continue;

                    int bestFiefId = -1;
                    int bestScore = int.MinValue;
                    List<FiefState> kFiefs = state.GetFiefsOwnedByKingdom(ks.id);
                    for (int i = 0; i < kFiefs.Count; i++)
                    {
                        FiefState f = kFiefs[i];
                        if (f == null || f.IsOccupied || (f.siege != null && f.siege.active)) continue;
                        int score = f.GetBuildingLevel(BuildingType.Barracks) * 10 +
                                    f.GetBuildingLevel(BuildingType.ArcheryGrounds) * 8 +
                                    f.GetBuildingLevel(BuildingType.Stables) * 8 +
                                    (f.tier == FiefTier.Capital ? 25 : (int)f.tier * 4);
                        if (score > bestScore)
                        {
                            bestScore = score;
                            bestFiefId = f.fiefId;
                        }
                    }

                    if (bestFiefId > 0 && seen.Add(bestFiefId))
                        _eligibleRecruitFiefIds.Add(bestFiefId);
                }
            }

            if (_eligibleRecruitFiefIds.Count == 0)
            {
                _selectedRecruitFiefId = curFief != null ? curFief.fiefId : -1;
            }
            else if (!_eligibleRecruitFiefIds.Contains(_selectedRecruitFiefId))
            {
                _selectedRecruitFiefId = _eligibleRecruitFiefIds[0];
            }

            UpdateFiefSelectorLabel(state, world, player, curFief);
        }

        private void CycleSelectedRecruitFief(int delta)
        {
            if (_eligibleRecruitFiefIds.Count <= 1) return;
            int idx = _eligibleRecruitFiefIds.IndexOf(_selectedRecruitFiefId);
            if (idx < 0) idx = 0;
            idx = (idx + delta + _eligibleRecruitFiefIds.Count) % _eligibleRecruitFiefIds.Count;
            _selectedRecruitFiefId = _eligibleRecruitFiefIds[idx];
            RefreshNow();
        }

        private void UpdateFiefSelectorLabel(CampaignState state, CongiaWorldBlueprint world, LordState player, FiefState curFief)
        {
            if (_fiefSelectorText == null) return;
            bool multi = _eligibleRecruitFiefIds.Count > 1;
            if (_fiefPrevBtn.button != null) _fiefPrevBtn.button.interactable = multi;
            if (_fiefNextBtn.button != null) _fiefNextBtn.button.interactable = multi;

            FiefState sel = state.GetFief(_selectedRecruitFiefId);
            if (sel == null)
            {
                _fiefSelectorText.text = "No Eligible Recruitment Fief";
                return;
            }

            CongiaFiefDef fDef = world.GetFief(sel.fiefId);
            string fName = fDef != null ? fDef.DisplayName : $"Fief #{sel.fiefId}";
            int hostKid = sel.EffectiveControllerKingdomId;
            KingdomState hostK = state.GetKingdom(hostKid);
            string kName = hostK != null ? hostK.name : "Independent";
            bool isHere = curFief != null && curFief.fiefId == sel.fiefId && !player.army.isMoving;
            string locTag = isHere ? "Here · " : string.Empty;

            if (FiefGovernanceSystem.CanRecruitOrReinforceAtFief(state, player.id, sel.fiefId, out float royRate, out _))
            {
                string royStr = royRate > 0.0001f ? $"+{Mathf.RoundToInt(royRate * 100f)}% roy." : "0% roy.";
                _fiefSelectorText.text = $"{locTag}{fName} ({kName}, {royStr})  [{_eligibleRecruitFiefIds.IndexOf(sel.fiefId) + 1}/{Math.Max(1, _eligibleRecruitFiefIds.Count)}]";
            }
            else
            {
                _fiefSelectorText.text = $"{fName} ({kName} — Locked)";
            }
        }

        private FiefState ResolveSelectedRecruitFief(CampaignState state, LordState player, FiefState curFief)
        {
            FiefState sel = state.GetFief(_selectedRecruitFiefId);
            if (sel != null) return sel;
            return curFief;
        }

        private static bool CanRecruitAtFief(CampaignState state, LordState player, FiefState fief)
        {
            if (state == null || player == null || fief == null) return false;
            return FiefGovernanceSystem.CanRecruitOrReinforceAtFief(state, player.id, fief.fiefId, out _, out _);
        }

        private static bool IsStationedInOwnedFief(LordState player, FiefState curFief)
        {
            if (player == null || player.army == null || curFief == null) return false;
            if (player.army.isMoving || player.army.isInSiege) return false;
            if (curFief.IsOccupied || (curFief.siege != null && curFief.siege.active)) return false;
            return curFief.ownerLordId == player.id;
        }

        private static void ApplyCombinedPreviewBonuses(
            ref ComputedSquadStats stats,
            UnitType unitType,
            FiefBuildingBonuses townBonuses,
            int hostKingdomId,
            out bool hasTownBonus,
            out bool hasNationBonus)
        {
            SquadOriginBonuses nation = NationSpecialtyDatabase.GetSpecialtyForUnit(hostKingdomId, unitType);
            hasNationBonus = nation.HasAny;
            hasTownBonus = false;

            float dmgPct = nation.weaponDamageBonusPct;
            float armPct = nation.armorBonusPct;
            float rDmgPct = nation.rangedDamageBonusPct;
            float rRngPct = nation.rangedRangeBonusPct;
            float spdPct = nation.cavalrySpeedBonusPct;

            if (unitType == UnitType.Infantry && (townBonuses.weaponDamageBonusPct > 0f || townBonuses.armorBonusPct > 0f))
            {
                dmgPct += townBonuses.weaponDamageBonusPct;
                armPct += townBonuses.armorBonusPct;
                hasTownBonus = true;
            }
            else if (unitType == UnitType.Archers && (townBonuses.rangedDamageBonusPct > 0f || townBonuses.rangedRangeBonusPct > 0f))
            {
                rDmgPct += townBonuses.rangedDamageBonusPct;
                rRngPct += townBonuses.rangedRangeBonusPct;
                hasTownBonus = true;
            }
            else if (unitType == UnitType.Cavalry && townBonuses.cavalrySpeedBonusPct > 0f)
            {
                spdPct += townBonuses.cavalrySpeedBonusPct;
                hasTownBonus = true;
            }

            if (nation.maxHpBonusPct > 0.0001f) stats.maxHP *= 1f + nation.maxHpBonusPct;
            if (nation.orgBonusPct > 0.0001f) stats.maxOrg *= 1f + nation.orgBonusPct;
            if (dmgPct > 0.0001f) stats.meleeStrength *= 1f + dmgPct;
            if (armPct > 0.0001f) stats.armor *= 1f + armPct;
            if (rDmgPct > 0.0001f && stats.attackRange > 0.1f) stats.baseStrength *= 1f + rDmgPct;
            if (rRngPct > 0.0001f && stats.attackRange > 0.1f) stats.attackRange *= 1f + rRngPct;
            if (nation.fireRateBonusPct > 0.0001f && stats.attackRange > 0.1f && stats.fireCooldown > 0.01f)
                stats.fireCooldown /= 1f + nation.fireRateBonusPct;
            if (nation.chargeBonusPct > 0.0001f) stats.chargeBonus *= 1f + nation.chargeBonusPct;
            if (spdPct > 0.0001f && stats.isMounted) stats.moveSpeed *= 1f + spdPct;
        }

        private static string FormatSpecialtyBanner(int hostKingdomId, UnitType selectedType)
        {
            NationSpecialtyDef spec = NationSpecialtyDatabase.GetSpecialty(hostKingdomId);
            if (spec == null) return string.Empty;
            string clsBonus = NationSpecialtyDatabase.FormatUnitBonusSummary(hostKingdomId, selectedType);
            string clsNote = !string.IsNullOrEmpty(clsBonus)
                ? $"  <color=#E8C257>({selectedType}: {clsBonus})</color>"
                : string.Empty;
            return $"\n<size=11><color=#8CD97A><b>{spec.nationName} · {spec.title}:</b></color> {NationSpecialtyDatabase.FormatSpecialtySummary(hostKingdomId)}{clsNote}</size>";
        }

        private static string FormatOriginBonusTag(CampaignSquadEntry entry)
        {
            if (entry == null) return string.Empty;
            string badge = NationSpecialtyDatabase.FormatOriginBadge(entry.originKingdomId);
            string breakdown = NationSpecialtyDatabase.FormatBonusBreakdown(entry);
            if (!string.IsNullOrEmpty(badge) && !string.IsNullOrEmpty(breakdown))
                return $"[{badge} | {breakdown}]";
            if (!string.IsNullOrEmpty(badge))
                return $"[{badge}]";
            if (!string.IsNullOrEmpty(breakdown))
                return $"[{breakdown}]";
            return string.Empty;
        }

        private void RefreshWarCompanionRows(CampaignState state, LordState player, BloodlinesButtonSprites b1)
        {
            if (state?.dynasty?.characters == null || player == null || _rosterContent == null) return;
            DynastyCharacter pHead = state.dynasty.GetHouseHead(player.id);
            if (pHead == null) return;

            var eligible = new System.Collections.Generic.List<DynastyCharacter>();
            int activeCount = 0;
            for (int i = 0; i < state.dynasty.characters.Count; i++)
            {
                DynastyCharacter c = state.dynasty.characters[i];
                if (c == null || !c.isAlive || c.charId == pHead.charId) continue;
                bool isChild = (pHead.childCharIds != null && pHead.childCharIds.Contains(c.charId))
                               || c.originHouseLordId == player.id;
                if (!isChild || c.age < CampaignBattleBridge.MinWarCompanionAge) continue;
                eligible.Add(c);
                if (c.isWarCompanion) activeCount++;
            }

            if (eligible.Count == 0) return;

            if (PregnancyEngine.IsFemalePlayerLateTrimester(state))
            {
                RectTransform warn = CreateCardRow(_rosterContent, "PregLock", 42f, redOutline: true);
                BloodlinesUIHelper.CreateText(warn, "Txt",
                    $"<color=#F05A4A><b>Late Trimester:</b> {PregnancyEngine.GetFemalePlayerRestrictionReason(state)}</color>",
                    11, TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                    Vector2.zero, Vector2.one, new Vector2(10f, 2f), new Vector2(-10f, -2f), _bodyFont, FontStyle.Normal);
            }

            RectTransform hdr = CreateCardRow(_rosterContent, "CompHdr", 28f, redOutline: false);
            BloodlinesUIHelper.CreateText(hdr, "Txt",
                $"<b>War Companions ({activeCount}/{CampaignBattleBridge.MaxWarCompanions})</b> — Age 14+, named battle units (death risk at 0 HP)",
                10, TextAnchor.MiddleLeft, BloodlinesUIHelper.GoldAccent,
                Vector2.zero, Vector2.one, new Vector2(8f, 0f), new Vector2(-8f, 0f), _bodyFont, FontStyle.Bold);

            for (int i = 0; i < eligible.Count; i++)
            {
                DynastyCharacter c = eligible[i];
                bool on = c.isWarCompanion;
                RectTransform row = CreateCardRow(_rosterContent, $"Comp_{c.charId}", 44f, redOutline: on);
                BloodlinesUIHelper.CreateText(row, "Info",
                    $"<b>{c.firstName}</b> ({c.age}y)  •  M:{c.martial} V:{c.valor}  •  Ren:{c.renown:0.#}",
                    11, TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                    new Vector2(0f, 0f), new Vector2(0.72f, 1f), new Vector2(10f, 0f), Vector2.zero, _bodyFont, FontStyle.Normal);

                DynastyCharacter captured = c;
                StyledButton btn = BloodlinesUIHelper.CreateButton(row, $"CompBtn_{c.charId}",
                    on ? "Remove" : "Bring", 11, _bodyFont, b1, _white, on,
                    new Vector2(0.74f, 0.16f), new Vector2(0.98f, 0.84f), Vector2.zero, Vector2.zero,
                    () =>
                    {
                        if (!captured.isWarCompanion && activeCount >= CampaignBattleBridge.MaxWarCompanions)
                        {
                            SetStatus($"Max {CampaignBattleBridge.MaxWarCompanions} war companions allowed.");
                            return;
                        }
                        captured.isWarCompanion = !captured.isWarCompanion;
                        SetStatus(captured.isWarCompanion
                            ? $"{captured.firstName} joins your warhost as a companion unit."
                            : $"{captured.firstName} stays at court.");
                        RefreshNow();
                    });
                btn.button.interactable = on || activeCount < CampaignBattleBridge.MaxWarCompanions;
            }
        }

        private static string GetDefaultNameForClass(UnitType cls)
        {
            switch (cls)
            {
                case UnitType.Archers: return "Longbowmen";
                case UnitType.Cavalry: return "House Lancers";
                default: return "Men-at-Arms";
            }
        }
    }
}
