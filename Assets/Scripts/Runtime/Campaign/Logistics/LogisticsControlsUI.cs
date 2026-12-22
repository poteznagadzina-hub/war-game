using System;
using UnityEngine;
using UnityEngine.UI;

namespace WarGame.Campaign
{
    /// <summary>
    /// Reusable Bloodlines UI builder for army supply status, purchasing supplies at friendly/trade-pact
    /// cities, and plundering hostile territories at war.
    /// </summary>
    public static class LogisticsControlsUI
    {
        private static readonly Color SupplyGreen = new Color(0.45f, 0.86f, 0.50f, 1f);
        private static readonly Color SupplyGold = new Color(0.95f, 0.82f, 0.36f, 1f);
        private static readonly Color SupplyRed = new Color(0.92f, 0.32f, 0.26f, 1f);

        public static string FormatCompactSupplyTag(CampaignState state, CongiaWorldBlueprint world, LordState player)
        {
            if (state == null || player == null || player.army == null)
                return string.Empty;

            CampaignArmyState army = player.army;
            LogisticsSystem.EnsureInitialized(army);

            float ratio = army.maxSupplies > 0.01f ? Mathf.Clamp01(army.supplies / army.maxSupplies) : 0f;
            string col = ratio <= 0.01f ? "#F05A4A" : (ratio < 0.30f ? "#E8C257" : "#78D872");
            bool stationed = LogisticsSystem.IsStationedInCity(state, world, player, out _);
            float daily = stationed ? 0f : LogisticsSystem.ComputeDailyConsumption(state, world, player);
            string rateStr = stationed ? "0/d" : $"-{daily:0.#}/d";

            return $"<color={col}>Sup {army.supplies:0.#}/{army.maxSupplies:0} ({rateStr})</color>";
        }

        public static void BuildFiefLogisticsCard(
            RectTransform cardParent,
            CampaignState state,
            CongiaWorldBlueprint world,
            FiefState fief,
            LordState player,
            BloodlinesUITheme theme,
            Sprite white,
            Font bodyFont,
            CampaignManager manager)
        {
            if (cardParent == null || state == null || fief == null || player == null || player.army == null)
                return;

            CampaignArmyState army = player.army;
            LogisticsSystem.EnsureInitialized(army);

            int soldiers = LogisticsSystem.GetSoldierCount(army);
            bool stationed = LogisticsSystem.IsStationedInCity(state, world, player, out _);
            float daily = LogisticsSystem.ComputeDailyConsumption(state, world, player);
            float ratio = army.maxSupplies > 0.01f ? Mathf.Clamp01(army.supplies / army.maxSupplies) : 0f;
            bool isHostile = CampaignArmySystem.IsHostileFiefForKingdom(state, player.kingdomId, fief);

            bool canBuy = LogisticsSystem.CanBuySuppliesAtFief(
                state, world, player.id, fief.fiefId, out float unitPrice, out string buyReason);
            int plunderCd = 0;
            bool canPlunder = false;
            if (isHostile)
            {
                canPlunder = LogisticsSystem.CanPlunderFief(
                    state, world, player.id, fief.fiefId, out plunderCd, out _);
            }

            float cardHeight = isHostile ? 168f : 134f;
            GameObject go = new GameObject("LogisticsCard");
            go.transform.SetParent(cardParent, false);
            RectTransform card = go.AddComponent<RectTransform>();

            LayoutElement le = go.AddComponent<LayoutElement>();
            le.preferredHeight = cardHeight;

            Image bg = go.AddComponent<Image>();
            bg.sprite = white;
            bg.color = ratio <= 0.01f
                ? new Color(0.18f, 0.08f, 0.07f, 0.94f)
                : new Color(0.10f, 0.095f, 0.095f, 0.90f);

            BloodlinesUIHelper.CreateText(card, "Hdr", "Warhost Logistics & Supplies", 14, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, -24f), new Vector2(-10f, -4f),
                bodyFont, FontStyle.Bold);

            string daysLabel = stationed
                ? "<color=#78D872>Stationed (0/day)</color>"
                : (daily > 0.001f
                    ? $"<color={(ratio < 0.30f ? "#F05A4A" : "#E8C257")}>-{daily:0.#}/day (~{army.supplies / daily:0.#}d)</color>"
                    : "<color=#C8C2B8>0/day</color>");

            string statsLine = $"Supplies: <b>{army.supplies:0.#} / {army.maxSupplies:0}</b>  ({soldiers} soldiers)  •  {daysLabel}";
            BloodlinesUIHelper.CreateText(card, "Stats", statsLine, 12, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, -44f), new Vector2(-10f, -24f),
                bodyFont, FontStyle.Normal);

            Color barColor = ratio <= 0.01f ? SupplyRed : (ratio < 0.30f ? SupplyGold : SupplyGreen);
            Image barFill = BloodlinesUIHelper.CreateProgressBar(card, "SupplyBar", theme, white,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, -58f), new Vector2(-10f, -48f),
                isSegmented: false, fillTint: barColor);
            if (barFill != null) barFill.fillAmount = ratio;

            BloodlinesButtonSprites b1 = theme != null ? theme.button1 : default;
            BloodlinesButtonSprites b3 = theme != null ? theme.button3 : default;
            int fiefId = fief.fiefId;

            string buyLabel = canBuy
                ? $"Buy Supplies ({unitPrice:0.##}g/u)"
                : "Buy Supplies (Unavailable)";
            StyledButton buyBtn = BloodlinesUIHelper.CreateButton(card, "BuySuppliesBtn", buyLabel, 12, bodyFont,
                b1, white, false,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, -96f), new Vector2(-10f, -64f),
                () => manager?.BuySuppliesAtFief(fiefId, 0f));
            buyBtn.button.interactable = canBuy;

            string hint = canBuy
                ? $"Refill army reserves at {unitPrice:0.##} gold per unit."
                : buyReason;
            Color hintColor = canBuy ? BloodlinesUIHelper.MutedGrey : SupplyRed;
            BloodlinesUIHelper.CreateText(card, "BuyHint", hint ?? string.Empty, 11, TextAnchor.MiddleLeft,
                hintColor,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, -118f), new Vector2(-10f, -98f),
                bodyFont, FontStyle.Italic);

            if (isHostile)
            {
                string plunderLabel = canPlunder
                    ? "Plunder Enemy Territory"
                    : (plunderCd > 0 ? $"Plunder (CD: {plunderCd}d)" : "Plunder (Unavailable)");
                StyledButton plunderBtn = BloodlinesUIHelper.CreateButton(card, "PlunderBtn", plunderLabel, 12, bodyFont,
                    b3, white, canPlunder,
                    new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, -154f), new Vector2(-10f, -122f),
                    () => manager?.PlunderFief(fiefId));
                plunderBtn.button.interactable = canPlunder;
            }
        }
    }
}
