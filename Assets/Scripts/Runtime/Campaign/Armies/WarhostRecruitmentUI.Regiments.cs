using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace WarGame.Campaign
{
    public partial class WarhostRecruitmentUI
    {
        private int _editingRegimentId = -1;
        private InputField _renameInput;
        private int _mergePickA = -1;
        private int _mergePickB = -1;
        private StyledButton _mergeConfirmBtn;
        private StyledButton _memorialBtn;

        private void BuildRegimentActionStrip(RectTransform col, BloodlinesButtonSprites b1, BloodlinesButtonSprites b3)
        {
            _mergeConfirmBtn = BloodlinesUIHelper.CreateButton(col, "MergeRegBtn", "Merge (0/2)", 12, _bodyFont, b3, _white, false,
                new Vector2(0.025f, 1f), new Vector2(0.55f, 1f), new Vector2(0f, -72f), new Vector2(0f, -46f),
                OnConfirmMergeClicked);

            _memorialBtn = BloodlinesUIHelper.CreateButton(col, "MemorialBtn", "Fallen Memorial", 12, _bodyFont, b1, _white, false,
                new Vector2(0.57f, 1f), new Vector2(0.975f, 1f), new Vector2(0f, -72f), new Vector2(0f, -46f),
                OpenMemorialModal);
        }

        private void RefreshRegimentActionStrip(CampaignState state, LordState player)
        {
            if (player?.army?.squads != null)
            {
                if (_mergePickA >= player.army.squads.Count) _mergePickA = -1;
                if (_mergePickB >= player.army.squads.Count) _mergePickB = -1;
                if (_mergePickA == _mergePickB && _mergePickA >= 0) _mergePickB = -1;
            }

            if (_mergeConfirmBtn.button != null && _mergeConfirmBtn.label != null)
            {
                int count = (_mergePickA >= 0 ? 1 : 0) + (_mergePickB >= 0 ? 1 : 0);
                bool canMerge = false;
                if (count == 2 && player?.army?.squads != null)
                {
                    canMerge = RegimentEngine.CanMergeRegiments(
                        player.army.squads[_mergePickA], player.army.squads[_mergePickB], out _);
                }
                _mergeConfirmBtn.label.text = count == 2
                    ? (canMerge ? "Confirm Merge (2/2)" : "Invalid Pair (2/2)")
                    : $"Merge Battered ({count}/2)";
                _mergeConfirmBtn.button.interactable = canMerge;
            }

            if (_memorialBtn.label != null)
            {
                int fallenCount = RegimentEngine.GetFallenRegiments(state, player != null ? player.id : -1).Count;
                _memorialBtn.label.text = fallenCount > 0 ? $"Fallen Memorial ({fallenCount})" : "Fallen Memorial";
            }
        }

        private void BuildRegimentRosterCard(
            CampaignState state,
            CongiaWorldBlueprint world,
            LordState player,
            int sqIdx,
            CampaignSquadEntry entry,
            bool canDismiss,
            BloodlinesButtonSprites b1)
        {
            RegimentRecord reg = RegimentEngine.EnsureRegiment(state, world, player, entry);
            ComputedSquadStats st = EquipmentDatabase.ComputeStats(entry.loadout);
            string cls = EquipmentDatabase.GetUnitClassLabel(entry.loadout.unitType);
            float sqUpkeep = Mathf.Max(8f, st.goldCost * 0.08f);
            float hp = Mathf.Clamp01(entry.hpRatio);

            string regName = reg != null ? reg.DisplayName : entry.loadout.squadName;
            VeterancyRank rank = reg != null ? reg.rank : VeterancyRank.Recruit;
            string rankHex = RegimentEngine.GetRankColorHex(rank);
            float xp = reg != null ? reg.xp : 0f;
            float nextXp = RegimentEngine.GetNextRankThreshold(rank);
            float xpProgress = RegimentEngine.GetRankProgress01(xp);

            bool hasHonors = reg != null && reg.honors != null && reg.honors.Count > 0;
            bool hasTraits = reg != null && reg.traits != null && reg.traits.Count > 0;
            bool isEditing = reg != null && _editingRegimentId == reg.regimentId;
            bool isMergeSelected = sqIdx == _mergePickA || sqIdx == _mergePickB;

            float cardH = 98f;
            if (hasHonors) cardH += 18f;
            if (hasTraits) cardH += 18f;
            if (isEditing) cardH += 34f;

            RectTransform row = CreateCardRow(_rosterContent, $"Squad_{sqIdx}", cardH, redOutline: isMergeSelected);

            // Header: Rank Badge + Name + Origin
            string originTag = FormatOriginBonusTag(entry);
            string originMeta = reg != null && !string.IsNullOrEmpty(reg.originFiefName)
                ? $" · Est. {reg.originFiefName}, {reg.foundingYear}"
                : string.Empty;
            string topLine =
                $"<color={rankHex}><b>[{rank.ToString().ToUpperInvariant()}]</b></color> <b>{regName}</b> " +
                $"<size=11><color=#B0B0B0>({cls}, ~{sqUpkeep:0}u/mo)</color></size>";
            string subLine =
                $"<size=11><color=#C0C0C0>{st.gearSummary}{originMeta}</color></size>" +
                (string.IsNullOrEmpty(originTag) ? string.Empty : $"  <size=10><color=#8CD97A>{originTag}</color></size>");

            float topOffset = isEditing ? -42f : -8f;
            Text regInfoTxt = BloodlinesUIHelper.CreateText(row, "Info", topLine + "\n" + subLine, 12, TextAnchor.UpperLeft,
                BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 1f), new Vector2(0.75f, 1f), new Vector2(10f, topOffset - 40f), new Vector2(-4f, topOffset),
                _bodyFont, FontStyle.Normal);
            regInfoTxt.raycastTarget = true;
            CampaignSquadEntry capturedEntry = entry;
            TooltipTrigger.AttachDynamic(regInfoTxt.gameObject, () =>
                MathBreakdownBuilder.BuildRegimentStrength(state, world, player, capturedEntry));

            // Optional inline Rename input row
            if (isEditing && reg != null)
            {
                _renameInput = CreateInlineRenameInput(row, reg.DisplayName);
                int capturedId = reg.regimentId;
                BloodlinesUIHelper.CreateButton(row, "SaveRenameBtn", "Save", 11, _bodyFont, b1, _white, true,
                    new Vector2(0.57f, 1f), new Vector2(0.66f, 1f), new Vector2(0f, -34f), new Vector2(0f, -8f),
                    () => CommitRename(capturedId));
                BloodlinesUIHelper.CreateButton(row, "CancelRenameBtn", "Cancel", 11, _bodyFont, b1, _white, false,
                    new Vector2(0.67f, 1f), new Vector2(0.76f, 1f), new Vector2(0f, -34f), new Vector2(0f, -8f),
                    () => { _editingRegimentId = -1; RefreshNow(); });
            }

            // Traits & Battle Honors summary lines
            float detailY = 46f;
            if (hasHonors)
            {
                int count = reg.honors.Count;
                string latest = reg.honors[count - 1].DisplayLabel;
                string honorStr = count > 1 ? $"Honors ({count}): {latest} (+{count - 1} more)" : $"Honor: {latest}";
                BloodlinesUIHelper.CreateText(row, "HonorsTxt", $"<size=10><color=#E8C257>{honorStr}</color></size>",
                    10, TextAnchor.MiddleLeft, BloodlinesUIHelper.GoldAccent,
                    new Vector2(0f, 0f), new Vector2(0.75f, 0f), new Vector2(10f, detailY), new Vector2(-4f, detailY + 16f),
                    _bodyFont, FontStyle.Normal);
                detailY += 17f;
            }
            if (hasTraits)
            {
                var tNames = new List<string>(reg.traits.Count);
                for (int t = 0; t < reg.traits.Count; t++)
                    tNames.Add(RegimentEngine.GetTraitDisplayName(reg.traits[t]));
                string traitStr = $"Traits ({reg.traits.Count}/{RegimentEngine.MaxTraitsPerRegiment}): {string.Join(" · ", tNames)}";
                BloodlinesUIHelper.CreateText(row, "TraitsTxt", $"<size=10><color=#7EC4F2>{traitStr}</color></size>",
                    10, TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                    new Vector2(0f, 0f), new Vector2(0.75f, 0f), new Vector2(10f, detailY), new Vector2(-4f, detailY + 16f),
                    _bodyFont, FontStyle.Normal);
            }

            // XP Bar
            string xpText = rank == VeterancyRank.Guard ? $"XP {xp:0} (MAX)" : $"XP {xp:0}/{nextXp:0}";
            Image xpFill = BloodlinesUIHelper.CreateProgressBar(row, "XpBar", _theme, _white,
                new Vector2(0.02f, 0f), new Vector2(0.57f, 0f), new Vector2(0f, 28f), new Vector2(0f, 40f),
                isSegmented: false, fillTint: ParseRankColor(rank));
            xpFill.fillAmount = xpProgress;
            BloodlinesUIHelper.CreateText(row, "XpLbl", xpText, 10, TextAnchor.MiddleRight, BloodlinesUIHelper.GoldAccent,
                new Vector2(0.57f, 0f), new Vector2(0.75f, 0f), new Vector2(2f, 26f), new Vector2(0f, 42f),
                _bodyFont, FontStyle.Bold);

            // HP Bar
            BuildHpBar(row, hp, 7f, 21f, rightAnchor: 0.75f);

            // Right Action Stack: Rename, Merge Select, Dismiss
            int regId = reg != null ? reg.regimentId : -1;
            StyledButton renBtn = BloodlinesUIHelper.CreateButton(row, $"Rename_{sqIdx}", "Rename", 11, _bodyFont, b1, _white, isEditing,
                new Vector2(0.77f, 0.67f), new Vector2(0.98f, 0.92f), Vector2.zero, Vector2.zero,
                () => { _editingRegimentId = (regId > 0 && _editingRegimentId != regId) ? regId : -1; RefreshNow(); });
            renBtn.button.interactable = regId > 0;

            bool mergeEligible = hp < 0.99f && hp >= RegimentEngine.CadreSurvivalThreshold;
            StyledButton mergeBtn = BloodlinesUIHelper.CreateButton(row, $"MergeSel_{sqIdx}", isMergeSelected ? "Selected" : "Merge", 11, _bodyFont, b1, _white, isMergeSelected,
                new Vector2(0.77f, 0.37f), new Vector2(0.98f, 0.62f), Vector2.zero, Vector2.zero,
                () => ToggleMergeSelection(sqIdx));
            mergeBtn.button.interactable = mergeEligible || isMergeSelected;

            StyledButton disBtn = BloodlinesUIHelper.CreateButton(row, $"Dismiss_{sqIdx}", "Dismiss", 11, _bodyFont, b1, _white, false,
                new Vector2(0.77f, 0.08f), new Vector2(0.98f, 0.33f), Vector2.zero, Vector2.zero,
                () => OnDismissSquadClicked(sqIdx));
            disBtn.button.interactable = canDismiss;
        }

        private InputField CreateInlineRenameInput(Transform parent, string initialText)
        {
            GameObject go = new GameObject("RenameInput");
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.02f, 1f);
            rt.anchorMax = new Vector2(0.55f, 1f);
            rt.offsetMin = new Vector2(0f, -34f);
            rt.offsetMax = new Vector2(0f, -8f);

            Image bg = go.AddComponent<Image>();
            bg.sprite = _white;
            bg.color = new Color(0.08f, 0.07f, 0.07f, 0.95f);

            Text txt = BloodlinesUIHelper.CreateText(rt, "Text", initialText, 12, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.MainWhite, Vector2.zero, Vector2.one, new Vector2(6f, 0f), new Vector2(-6f, 0f),
                _bodyFont, FontStyle.Normal);

            InputField input = go.AddComponent<InputField>();
            input.textComponent = txt;
            input.text = initialText;
            input.characterLimit = 48;
            return input;
        }

        private void CommitRename(int regimentId)
        {
            if (_manager?.State == null || _renameInput == null) return;
            if (RegimentEngine.RenameRegiment(_manager.State, regimentId, _renameInput.text, out string reason))
            {
                _editingRegimentId = -1;
                _manager.NotifyStateChanged(reason);
                SetStatus(reason);
            }
            else
            {
                SetStatus(reason);
            }
            RefreshNow();
        }

        private void ToggleMergeSelection(int squadIdx)
        {
            if (_mergePickA == squadIdx) _mergePickA = -1;
            else if (_mergePickB == squadIdx) _mergePickB = -1;
            else if (_mergePickA < 0) _mergePickA = squadIdx;
            else if (_mergePickB < 0) _mergePickB = squadIdx;
            else { _mergePickA = _mergePickB; _mergePickB = squadIdx; }
            RefreshNow();
        }

        private void OnConfirmMergeClicked()
        {
            if (_manager?.State == null || _manager.World == null) return;
            LordState player = _manager.State.GetPlayerLord();
            if (player == null || _mergePickA < 0 || _mergePickB < 0) return;

            if (RegimentEngine.MergeRegiments(_manager.State, _manager.World, player, _mergePickA, _mergePickB, out string reason))
            {
                _mergePickA = -1;
                _mergePickB = -1;
                _manager.NotifyStateChanged(reason);
                SetStatus(reason);
            }
            else
            {
                SetStatus(reason);
            }
            RefreshNow();
        }

        private static Color ParseRankColor(VeterancyRank rank)
        {
            switch (rank)
            {
                case VeterancyRank.Regular: return new Color(0.80f, 0.61f, 0.42f, 1f);
                case VeterancyRank.Seasoned: return new Color(0.83f, 0.86f, 0.90f, 1f);
                case VeterancyRank.Veteran: return new Color(0.91f, 0.76f, 0.34f, 1f);
                case VeterancyRank.Guard: return new Color(0.94f, 0.39f, 0.28f, 1f);
                default: return new Color(0.55f, 0.54f, 0.52f, 1f);
            }
        }
    }
}
