using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace WarGame.Campaign
{
    public partial class CampaignSetupUI
    {
        // =========================================================================
        // DATA REFRESH & INTERACTION
        // =========================================================================

        private void SetActiveTab(bool showLoadTab)
        {
            _showingLoadTab = showLoadTab;
            if (_newCampaignRoot != null) _newCampaignRoot.SetActive(!showLoadTab);
            if (_loadTabRoot != null) _loadTabRoot.SetActive(showLoadTab);

            BloodlinesUIHelper.SetButtonActiveStyle(_tabNewBtn, _white, !showLoadTab);
            BloodlinesUIHelper.SetButtonActiveStyle(_tabLoadBtn, _white, showLoadTab);

            if (showLoadTab)
            {
                RefreshSaveList();
            }
            else
            {
                RefreshKingdomSelectionStyles();
                RefreshRightPanel();
                SyncMapPreview(focusCamera: false);
            }
        }

        private void EnsureDefaultSelection()
        {
            CongiaWorldBlueprint world = _manager != null ? _manager.World : null;
            if (world == null || world.kingdoms == null || world.kingdoms.Count == 0) return;

            if (PreviewKingdomId <= 0 || world.GetKingdom(PreviewKingdomId) == null)
            {
                PreviewKingdomId = world.kingdoms[0].id;
            }

            if (SelectedStartingFiefId <= 0 || !IsFiefInKingdom(world, SelectedStartingFiefId, PreviewKingdomId))
            {
                SelectedStartingFiefId = CampaignWorldInitializer.SuggestStartingFief(world, PreviewKingdomId);
            }
        }

        private void RebuildKingdomList()
        {
            ClearChildren(_kingdomListContent);
            _kingdomButtons.Clear();

            CongiaWorldBlueprint world = _manager != null ? _manager.World : null;
            if (world == null || world.kingdoms == null) return;

            BloodlinesButtonSprites b2 = _theme != null ? _theme.button2 : default;

            for (int i = 0; i < world.kingdoms.Count; i++)
            {
                CongiaKingdomDef k = world.kingdoms[i];
                if (k == null) continue;

                int kid = k.id;
                PoliticalSystemType pol = k.GetPoliticalSystem();
                string polLabel = CampaignEnumHelpers.GetPoliticalSystemLabel(pol);
                string polShort = GetShortPoliticalRule(pol);
                int provCount = world.GetFiefsForKingdom(kid).Count;
                string diploSummary = BuildInitialDiplomacySummary(world, k);

                bool isSelected = kid == PreviewKingdomId;
                StyledButton btn = BloodlinesUIHelper.CreateButton(_kingdomListContent, $"KingdomCard_{kid}", "", 14,
                    _bodyFont, b2, _white, isSelected, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                    () => SelectKingdom(kid));

                LayoutElement le = btn.button.gameObject.AddComponent<LayoutElement>();
                le.preferredHeight = 128f;

                RectTransform rt = btn.button.GetComponent<RectTransform>();

                // Kingdom color swatch strip on left
                GameObject sw = new GameObject("Swatch");
                sw.transform.SetParent(rt, false);
                RectTransform swRt = sw.AddComponent<RectTransform>();
                swRt.anchorMin = new Vector2(0f, 0f);
                swRt.anchorMax = new Vector2(0f, 1f);
                swRt.offsetMin = new Vector2(8f, 10f);
                swRt.offsetMax = new Vector2(20f, -10f);
                Image swImg = sw.AddComponent<Image>();
                swImg.sprite = _white;
                swImg.color = ParseHexColor(k.colorHex, BloodlinesUIHelper.GoldAccent);
                swImg.raycastTarget = false;

                string titleStr = $"<b>{(!string.IsNullOrEmpty(k.fullName) ? k.fullName : k.name)}</b>";
                Text titleTxt = BloodlinesUIHelper.CreateText(rt, "Name", titleStr, 16, TextAnchor.UpperLeft,
                    BloodlinesUIHelper.MainWhite,
                    new Vector2(0f, 0.72f), new Vector2(1f, 1f), new Vector2(28f, 0f), new Vector2(-10f, -8f),
                    _bodyFont, FontStyle.Bold);
                titleTxt.raycastTarget = false;

                string badgeColor = GetPoliticalBadgeHex(pol);
                string bodyStr =
                    $"<color={badgeColor}><b>[{polLabel}]</b></color>  <color=#B8B2A6>{provCount} Fiefs  |  {k.cultureName}</color>\n" +
                    $"<size=12><color=#C8C2B8>{polShort}</color></size>\n" +
                    $"<size=12>{diploSummary}</size>";

                Text bodyTxt = BloodlinesUIHelper.CreateText(rt, "Details", bodyStr, 13, TextAnchor.UpperLeft,
                    BloodlinesUIHelper.MainWhite,
                    new Vector2(0f, 0f), new Vector2(1f, 0.74f), new Vector2(28f, 6f), new Vector2(-10f, -2f),
                    _bodyFont, FontStyle.Normal);
                bodyTxt.raycastTarget = false;

                _kingdomButtons.Add((kid, btn));
            }
        }

        private void SelectKingdom(int kingdomId)
        {
            CongiaWorldBlueprint world = _manager != null ? _manager.World : null;
            if (world == null) return;

            PreviewKingdomId = kingdomId;
            SelectedStartingFiefId = CampaignWorldInitializer.SuggestStartingFief(world, kingdomId);
            SetFiefNotice("Suggested frontier domain selected. Click any non-capital province on the map to customize.",
                BloodlinesUIHelper.MutedGrey);

            RefreshKingdomSelectionStyles();
            RefreshRightPanel();
            SyncMapPreview(focusCamera: true);
        }

        private void RefreshKingdomSelectionStyles()
        {
            for (int i = 0; i < _kingdomButtons.Count; i++)
            {
                var item = _kingdomButtons[i];
                BloodlinesUIHelper.SetButtonActiveStyle(item.btn, _white, item.kingdomId == PreviewKingdomId);
            }
        }

        private void RefreshBannerSwatchHighlights()
        {
            for (int i = 0; i < _bannerSwatchOutlines.Count; i++)
            {
                var item = _bannerSwatchOutlines[i];
                bool selected = string.Equals(item.hex, _selectedBannerHex, StringComparison.OrdinalIgnoreCase);
                item.outlineImg.color = selected ? BloodlinesUIHelper.GoldAccent : new Color(0.20f, 0.20f, 0.20f, 0.85f);
            }
        }

        private void RefreshRightPanel()
        {
            CongiaWorldBlueprint world = _manager != null ? _manager.World : null;
            if (world == null) return;

            CongiaKingdomDef kDef = world.GetKingdom(PreviewKingdomId);
            if (kDef != null)
            {
                PoliticalSystemType pol = kDef.GetPoliticalSystem();
                _selKingdomSwatch.color = ParseHexColor(kDef.colorHex, BloodlinesUIHelper.MainRed);
                _selKingdomTitle.text = !string.IsNullOrEmpty(kDef.fullName) ? kDef.fullName : kDef.name;
                _selKingdomRules.text =
                    $"<color={GetPoliticalBadgeHex(pol)}><b>{CampaignEnumHelpers.GetPoliticalSystemLabel(pol)}</b></color>\n" +
                    CampaignEnumHelpers.GetPoliticalSystemSummary(pol);
            }

            CongiaFiefDef fDef = world.GetFief(SelectedStartingFiefId);
            if (fDef != null)
            {
                FiefTier tier = fDef.GetFiefTier();
                float dev = fDef.development <= 1.05f ? fDef.development * 100f : fDef.development;
                float prosp = fDef.prosperity <= 1.05f ? fDef.prosperity * 100f : fDef.prosperity;

                _fiefHeaderText.text = $"{(!string.IsNullOrEmpty(fDef.fullName) ? fDef.fullName : fDef.name)}  [{tier}]";

                var flags = new List<string>();
                if (fDef.isCoastal) flags.Add("Coastal");
                if (fDef.hasRiver) flags.Add("River");
                if (fDef.hasWalls) flags.Add("Walled");
                if (fDef.hasCitadel) flags.Add("Citadel");
                if (fDef.hasTemple) flags.Add("Temple");
                string geoTags = flags.Count > 0 ? string.Join(" • ", flags) : "Inland";

                _fiefMetaText.text =
                    $"<b>Seat Burg:</b> {fDef.DisplayName}   |   <b>Biome:</b> {fDef.biomeName}\n" +
                    $"<b>Population:</b> {fDef.population:N0}   |   <b>Features:</b> {geoTags}\n" +
                    $"<b>Dev:</b> {dev:0}   |   <b>Prosperity:</b> {prosp:0}   |   <b>Roads:</b> {(fDef.roadNeighbors != null ? fDef.roadNeighbors.Length : 0)}";

                var gsb = new StringBuilder();
                gsb.Append("<b>Local Goods:</b> ");
                if (fDef.localGoodIds != null && fDef.localGoodIds.Length > 0)
                {
                    for (int i = 0; i < fDef.localGoodIds.Length; i++)
                    {
                        CongiaGoodDef good = world.GetGood(fDef.localGoodIds[i]);
                        if (good == null) continue;
                        if (i > 0) gsb.Append(", ");
                        StrategicGoodCategory cat = good.GetCategory();
                        gsb.Append(cat != StrategicGoodCategory.None ? $"{good.name} <color=#E8C257>[{cat}]</color>" : good.name);
                    }
                    gsb.Append("\n<size=12><color=#B8B2A6>");
                    gsb.Append(BuildingDatabase.GetStrategicSynergySummary(world, fDef.localGoodIds));
                    gsb.Append("</color></size>");
                }
                else
                {
                    gsb.Append("Local Subsistence");
                }
                _fiefGoodsText.text = gsb.ToString();
            }
            else
            {
                _fiefHeaderText.text = "No Starting Fief Selected";
                _fiefMetaText.text = "Select a kingdom or click a province on the map.";
                _fiefGoodsText.text = string.Empty;
            }

            if (_beginCampaignBtn.button != null)
            {
                _beginCampaignBtn.button.interactable = kDef != null && fDef != null;
            }
        }

        private void RefreshSaveList()
        {
            ClearChildren(_saveListContent);
            CampaignSaveStore store = _manager != null ? _manager.SaveStore : null;
            List<CampaignSaveSlotMeta> slots = store != null ? store.ListSlotMetadata() : new List<CampaignSaveSlotMeta>();

            if (_saveEmptyText != null)
            {
                _saveEmptyText.gameObject.SetActive(slots.Count == 0);
            }

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;

            for (int i = 0; i < slots.Count; i++)
            {
                CampaignSaveSlotMeta meta = slots[i];
                if (meta == null) continue;

                string slotName = meta.slotName;
                bool isAuto = string.Equals(slotName, CampaignSaveStore.AutosaveSlotName, StringComparison.OrdinalIgnoreCase);

                GameObject row = new GameObject($"SaveRow_{i}");
                row.transform.SetParent(_saveListContent, false);
                LayoutElement le = row.AddComponent<LayoutElement>();
                le.preferredHeight = 76f;

                Image bg = row.AddComponent<Image>();
                bg.sprite = _white;
                bg.color = isAuto
                    ? new Color(0.19f, 0.14f, 0.08f, 0.90f)
                    : new Color(0.12f, 0.11f, 0.11f, 0.90f);

                string tag = isAuto ? "<color=#E8C257>[AUTOSAVE]</color> " : string.Empty;
                string timeStr = meta.lastWriteUtc > DateTime.MinValue
                    ? meta.lastWriteUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm")
                    : string.Empty;
                string lordStr = !string.IsNullOrEmpty(meta.playerName) ? meta.playerName : "Lord";
                string realmStr = !string.IsNullOrEmpty(meta.kingdomName) ? meta.kingdomName : "Congia";

                string info =
                    $"{tag}<b>{meta.saveName}</b>   <color=#9E9E9E>({slotName})</color>\n" +
                    $"<color=#D8D2C8>{lordStr} of {realmStr}</color>  |  <color=#E8C257>{meta.dateString}</color>  |  <color=#8E8E8E>{timeStr}</color>";

                BloodlinesUIHelper.CreateText(row.transform, "Info", info, 15, TextAnchor.MiddleLeft,
                    BloodlinesUIHelper.MainWhite,
                    new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(14f, 4f), new Vector2(-240f, -4f),
                    _bodyFont, FontStyle.Normal);

                BloodlinesUIHelper.CreateButton(row.transform, "LoadBtn", "Load", 16, _bodyFont, b3, _white, true,
                    new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-224f, -22f), new Vector2(-118f, 22f),
                    () => _manager?.LoadCampaignSlot(slotName));

                BloodlinesUIHelper.CreateButton(row.transform, "DelBtn", "Delete", 14, _bodyFont, b1, _white, false,
                    new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-110f, -22f), new Vector2(-12f, 22f),
                    () =>
                    {
                        _manager?.SaveStore?.DeleteSlot(slotName);
                        RefreshSaveList();
                    });
            }
        }

        private void OnSuggestStarterClicked()
        {
            CongiaWorldBlueprint world = _manager != null ? _manager.World : null;
            if (world == null || PreviewKingdomId <= 0) return;

            SelectedStartingFiefId = CampaignWorldInitializer.SuggestStartingFief(world, PreviewKingdomId);
            SetFiefNotice("Selected the recommended frontier starting domain for this realm.", BloodlinesUIHelper.GoldAccent);
            RefreshRightPanel();
            SyncMapPreview(focusCamera: false);
            if (SelectedStartingFiefId > 0)
            {
                _manager?.FocusOnFief(SelectedStartingFiefId);
            }
        }

        private void OnBeginCampaignClicked()
        {
            if (_manager == null || PreviewKingdomId <= 0) return;

            string lordName = _lordNameInput != null ? _lordNameInput.text.Trim() : string.Empty;
            string houseName = _houseNameInput != null ? _houseNameInput.text.Trim() : string.Empty;
            if (string.IsNullOrEmpty(lordName)) lordName = "Aldric";
            if (string.IsNullOrEmpty(houseName)) houseName = "House Vance";

            if (_manager != null && _guidedQuestsToggle != null)
                _manager.GuidedQuestsEnabledForNewCampaign = _guidedQuestsToggle.isOn;

            Close();
            _manager.OpenCharacterCreation(PreviewKingdomId, SelectedStartingFiefId, lordName, houseName, _selectedBannerHex);
        }

        private void SyncMapPreview(bool focusCamera)
        {
            if (_manager == null) return;
            _manager.MapRenderer?.RefreshVisuals(null, MapMode.Political, SelectedStartingFiefId, _manager.HoveredFiefId, PreviewKingdomId);
            if (focusCamera && PreviewKingdomId > 0)
            {
                _manager.FocusOnKingdom(PreviewKingdomId);
            }
        }

        private void UpdateMapHoverHint(int hoveredFiefId)
        {
            CongiaWorldBlueprint world = _manager != null ? _manager.World : null;
            if (world == null || hoveredFiefId <= 0)
            {
                _mapHoverHintText.text = "Pan: WASD / Right-Drag   |   Zoom: Scroll   |   Click a Congia province to select Realm & Starting Fief";
                return;
            }

            CongiaFiefDef fDef = world.GetFief(hoveredFiefId);
            if (fDef == null)
            {
                _mapHoverHintText.text = "Pan: WASD / Right-Drag   |   Zoom: Scroll   |   Click a Congia province to select";
                return;
            }

            CongiaKingdomDef kDef = world.GetKingdom(fDef.initialKingdomId);
            string kName = kDef != null ? kDef.name : "Independent";
            bool isCap = kDef != null && (fDef.id == kDef.capitalFiefId || fDef.GetFiefTier() == FiefTier.Capital);
            string capTag = isCap ? " <color=#E8C257>[Capital — selects realm]</color>" : " <color=#8CD97A>[Click to start here]</color>";

            _mapHoverHintText.text = $"<b>{fDef.DisplayName}</b> ({fDef.GetFiefTier()})  —  {kName}  |  {fDef.biomeName}{capTag}";
        }

        private void SetFiefNotice(string text, Color color)
        {
            if (_fiefNoticeText == null) return;
            _fiefNoticeText.text = text;
            _fiefNoticeText.color = color;
        }

        // =========================================================================
        // HELPERS
        // =========================================================================

        private static bool IsFiefInKingdom(CongiaWorldBlueprint world, int fiefId, int kingdomId)
        {
            if (world == null || fiefId <= 0) return false;
            CongiaFiefDef f = world.GetFief(fiefId);
            return f != null && f.initialKingdomId == kingdomId;
        }

        private static string BuildInitialDiplomacySummary(CongiaWorldBlueprint world, CongiaKingdomDef k)
        {
            var parts = new List<string>();

            // Check active wars
            if (world.activeWars != null)
            {
                for (int i = 0; i < world.activeWars.Count; i++)
                {
                    CongiaActiveWarDef w = world.activeWars[i];
                    if (w == null) continue;
                    bool inAtk = ArrayContains(w.attackerKingdomIds, k.id);
                    bool inDef = ArrayContains(w.defenderKingdomIds, k.id);
                    if (inAtk || inDef)
                    {
                        parts.Add($"<color=#E8554A>At War ({w.name})</color>");
                    }
                }
            }

            // Check suzerains / vassals / allies
            int vassals = 0;
            string suzerainName = null;
            if (k.diplomacyRelations != null)
            {
                for (int i = 0; i < k.diplomacyRelations.Count; i++)
                {
                    KingdomDiplomacyEntry rel = k.diplomacyRelations[i];
                    if (rel == null) continue;
                    DiplomaticStance st = rel.GetStance();
                    if (st == DiplomaticStance.Suzerain)
                    {
                        vassals++;
                    }
                    else if (st == DiplomaticStance.Vassal)
                    {
                        CongiaKingdomDef suz = world.GetKingdom(rel.targetKingdomId);
                        if (suz != null) suzerainName = suz.name;
                    }
                }
            }

            if (vassals > 0) parts.Add($"<color=#E8C257>{vassals} Vassal{(vassals > 1 ? "s" : "")}</color>");
            if (!string.IsNullOrEmpty(suzerainName)) parts.Add($"<color=#9AC4E8>Vassal of {suzerainName}</color>");

            return parts.Count > 0 ? string.Join("  |  ", parts) : "<color=#8CD97A>At Peace</color>";
        }

        private static string GetShortPoliticalRule(PoliticalSystemType sys)
        {
            switch (sys)
            {
                case PoliticalSystemType.FeudalMonarchy:
                    return "Council votes by Influence; Sovereign holds Royal Veto.";
                case PoliticalSystemType.ImperialBureaucracy:
                    return "Crown appoints fiefs by Merit; Petition or buy Charters.";
                case PoliticalSystemType.MerchantRepublic:
                    return "Sealed gold auctions (losers refunded); elected Doge; +20% trade.";
                case PoliticalSystemType.NomadicClanMeritocracy:
                    return "Right of Conquest; rivals issue Clan Duels over Domain Limit.";
                default:
                    return string.Empty;
            }
        }

        private static string GetPoliticalBadgeHex(PoliticalSystemType sys)
        {
            switch (sys)
            {
                case PoliticalSystemType.FeudalMonarchy: return "#E8C257";
                case PoliticalSystemType.ImperialBureaucracy: return "#C985E8";
                case PoliticalSystemType.MerchantRepublic: return "#68D49B";
                case PoliticalSystemType.NomadicClanMeritocracy: return "#E88B54";
                default: return "#D2D2D2";
            }
        }

        private static bool ArrayContains(int[] arr, int val)
        {
            if (arr == null) return false;
            for (int i = 0; i < arr.Length; i++)
                if (arr[i] == val) return true;
            return false;
        }

        private static Color ParseHexColor(string hex, Color fallback)
        {
            if (!string.IsNullOrEmpty(hex) && ColorUtility.TryParseHtmlString(hex, out Color parsed))
                return parsed;
            return fallback;
        }

        private static void ClearChildren(Transform parent)
        {
            if (parent == null) return;
            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                Destroy(parent.GetChild(i).gameObject);
            }
        }
    }
}
