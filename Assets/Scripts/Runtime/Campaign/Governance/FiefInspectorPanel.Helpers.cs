using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace WarGame.Campaign
{
    public partial class FiefInspectorPanel
    {
        // =========================================================================
        // HELPERS
        // =========================================================================

        private RectTransform CreateSectionCard(string name, float preferredHeight, bool highlightRed = false)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(_bodyContent, false);
            RectTransform rt = go.AddComponent<RectTransform>();

            LayoutElement le = go.AddComponent<LayoutElement>();
            le.preferredHeight = preferredHeight;

            Image bg = go.AddComponent<Image>();
            bg.sprite = _white;
            bg.color = highlightRed
                ? new Color(0.16f, 0.08f, 0.07f, 0.94f)
                : new Color(0.10f, 0.095f, 0.095f, 0.90f);

            return rt;
        }

        private static void RebuildLayoutAndRestoreScrollY(
            ScrollRect scrollRect,
            RectTransform content,
            float savedPixelY,
            bool resetToTop)
        {
            if (scrollRect == null || content == null) return;

            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(content);
            Canvas.ForceUpdateCanvases();

            if (resetToTop)
            {
                scrollRect.StopMovement();
                content.anchoredPosition = new Vector2(content.anchoredPosition.x, 0f);
                return;
            }

            float viewportH = scrollRect.viewport != null ? scrollRect.viewport.rect.height : 0f;
            float contentH = content.rect.height;
            float maxScrollY = Mathf.Max(0f, contentH - viewportH);
            float clampedY = Mathf.Clamp(savedPixelY, 0f, maxScrollY);
            content.anchoredPosition = new Vector2(content.anchoredPosition.x, clampedY);
        }

        private static bool IsPlayerEligibleToAssault(CampaignState state, FiefState fief, LordState player)
        {
            if (state == null || fief == null || player == null || player.army == null) return false;
            if (player.army.isMoving || player.army.currentFiefId != fief.fiefId) return false;
            if (player.army.GetActiveSquadCount() <= 0 && player.army.commanderHpRatio <= 0.01f) return false;
            if (fief.siege != null && fief.siege.active && fief.siege.besiegingArmyLordId == player.id) return true;
            return DiplomacyTradeSystem.AreAtWar(state, player.kingdomId, fief.EffectiveControllerKingdomId);
        }

        private static string GetBuildingCategoryHex(BuildingCategory cat)
        {
            switch (cat)
            {
                case BuildingCategory.Economy: return "#E8C257";
                case BuildingCategory.Military: return "#F07854";
                case BuildingCategory.Civic: return "#7EC4F2";
                default: return "#B8B2A6";
            }
        }

        private static string FormatBuildingBonusSummary(BuildingDefinition def, BuildingLevelStats s)
        {
            var parts = new List<string>();
            if (s.taxBonusFlat > 0f) parts.Add($"+{s.taxBonusFlat:0} Tax");
            if (s.taxBonusPct > 0f) parts.Add($"+{Mathf.RoundToInt(s.taxBonusPct * 100f)}% Tax");
            if (s.tradeBonusPct > 0f) parts.Add($"+{Mathf.RoundToInt(s.tradeBonusPct * 100f)}% Trade");
            if (s.prosperityPerMonth > 0f) parts.Add($"+{s.prosperityPerMonth:0.0} Prosp/mo");
            if (s.loyaltyBonus > 0f) parts.Add($"+{s.loyaltyBonus:0} Loy");
            if (s.maxGarrisonBonus > 0) parts.Add($"+{s.maxGarrisonBonus} Gar");
            if (s.defenseBonus > 0f) parts.Add($"+{Mathf.RoundToInt(s.defenseBonus * 100f)}% Fort");
            if (s.travelSpeedBonus > 0f) parts.Add($"+{Mathf.RoundToInt(s.travelSpeedBonus * 100f)}% Speed");
            if (s.unlocksArchers) parts.Add("Unlocks Archers");
            if (s.unlocksCavalry) parts.Add("Unlocks Cavalry");
            if (s.unlocksHeavyArmor) parts.Add("Unlocks Plate");
            else if (def.buildingType == BuildingType.Barracks && s.level == 1) parts.Add("Plate at Lv2");
            return parts.Count > 0 ? string.Join(", ", parts) : def.description;
        }

        private static string FormatInvestmentEffect(InvestmentDefinition inv)
        {
            var parts = new List<string>();
            if (inv.prosperityDelta > 0f) parts.Add($"+{inv.prosperityDelta:0} Prosp");
            if (inv.developmentDelta > 0f) parts.Add($"+{inv.developmentDelta:0} Dev");
            if (inv.loyaltyDelta > 0f) parts.Add($"+{inv.loyaltyDelta:0} Loy");
            if (inv.garrisonDelta > 0) parts.Add($"+{inv.garrisonDelta} Gar");
            return string.Join(", ", parts);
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
                Transform child = parent.GetChild(i);
                child.SetParent(null, false);
                Destroy(child.gameObject);
            }
        }
    }
}
