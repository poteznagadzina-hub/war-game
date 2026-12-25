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
        // SECTION CARDS
        // =========================================================================

        private void BuildOwnershipAndSiegeCard(
            CampaignState state,
            CongiaWorldBlueprint world,
            FiefState fief,
            CongiaFiefDef fDef,
            LordState player,
            KingdomState ownerKingdom,
            LordState ownerLord,
            bool underSiege)
        {
            bool playerBesieging = IsPlayerEligibleToAssault(state, fief, player);
            int hostKid = fief.EffectiveControllerKingdomId;
            NationSpecialtyDef spec = NationSpecialtyDatabase.GetSpecialty(hostKid);
            float cardHeight = 136f + (spec != null ? 36f : 0f);
            if (fief.IsOccupied) cardHeight += 28f;
            if (underSiege) cardHeight += playerBesieging ? 104f : 62f;

            RectTransform card = CreateSectionCard("OwnershipCard", cardHeight);

            string realmName = ownerKingdom != null ? (!string.IsNullOrEmpty(ownerKingdom.fullName) ? ownerKingdom.fullName : ownerKingdom.name) : "Independent";
            string stanceTag = string.Empty;
            if (player != null && ownerKingdom != null)
            {
                if (ownerKingdom.id == player.kingdomId)
                {
                    stanceTag = " <color=#E8C257>[Your Realm]</color>";
                }
                else
                {
                    DiplomaticStance st = DiplomacyTradeSystem.GetRelation(state, player.kingdomId, ownerKingdom.id);
                    string stColor = st == DiplomaticStance.War ? "#F05A4A"
                        : (st == DiplomaticStance.Ally || st == DiplomaticStance.Friendly || st == DiplomaticStance.Suzerain || st == DiplomaticStance.Vassal ? "#78D872" : "#B8B2A6");
                    stanceTag = $" <color={stColor}>[{st}]</color>";
                }
            }

            PoliticalSystemType pol = ownerKingdom != null ? ownerKingdom.politicalSystem : PoliticalSystemType.FeudalMonarchy;
            string lordLine;
            if (ownerLord == null)
            {
                lordLine = "<b>Lord:</b> Unclaimed";
            }
            else if (ownerLord.isPlayer)
            {
                lordLine = $"<b>Lord:</b> <color=#E8C257>{ownerLord.FullTitle(pol)} (You)</color>";
            }
            else
            {
                int rel = player != null ? ownerLord.GetRelation(player.id) : 0;
                string relCol = rel >= 20 ? "#78D872" : (rel <= -20 ? "#F05A4A" : "#C8C2B8");
                string relSign = rel > 0 ? "+" : "";
                lordLine = $"<b>Lord:</b> {ownerLord.FullTitle(pol)}  <color={relCol}>({relSign}{rel})</color>";
            }

            float yCursor = -8f;
            BloodlinesUIHelper.CreateText(card, "RealmLine", $"<b>Realm:</b> {realmName}{stanceTag}", 14,
                TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, yCursor - 22f), new Vector2(-10f, yCursor),
                _bodyFont, FontStyle.Normal);
            yCursor -= 22f;

            BloodlinesUIHelper.CreateText(card, "LordLine", lordLine, 13,
                TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, yCursor - 22f), new Vector2(-10f, yCursor),
                _bodyFont, FontStyle.Normal);
            yCursor -= 24f;

            if (spec != null)
            {
                string accessBadge = string.Empty;
                if (player != null)
                {
                    bool canRec = FiefGovernanceSystem.CanRecruitOrReinforceAtFief(state, player.id, fief.fiefId, out float royRate, out _);
                    if (canRec)
                    {
                        accessBadge = royRate > 0.0001f
                            ? $" <color=#E8C257>[Recruit +{Mathf.RoundToInt(royRate * 100f)}% roy.]</color>"
                            : " <color=#78D872>[Recruit OK]</color>";
                    }
                    else
                    {
                        accessBadge = " <color=#F05A4A>[Recruit Locked]</color>";
                    }
                }
                string specSummary = NationSpecialtyDatabase.FormatSpecialtySummary(hostKid);
                BloodlinesUIHelper.CreateText(card, "SpecialtyLine",
                    $"<color=#8CD97A><b>{spec.title}</b></color>{accessBadge}\n<size=11><color=#D8D2C6>{specSummary}</color></size>",
                    12, TextAnchor.UpperLeft, BloodlinesUIHelper.MainWhite,
                    new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, yCursor - 34f), new Vector2(-10f, yCursor),
                    _bodyFont, FontStyle.Normal);
                yCursor -= 36f;
            }

            if (fief.IsOccupied)
            {
                KingdomState occK = state.GetKingdom(fief.occupierKingdomId);
                LordState occL = state.GetLord(fief.occupierLordId);
                string occStr = occL != null
                    ? $"OCCUPIED by {(occK != null ? occK.name : "Hostile")} ({occL.houseName})"
                    : $"OCCUPIED by {(occK != null ? occK.name : "Hostile Force")}";

                GameObject occBgGo = new GameObject("OccupierBadge");
                occBgGo.transform.SetParent(card, false);
                RectTransform oRt = occBgGo.AddComponent<RectTransform>();
                oRt.anchorMin = new Vector2(0f, 1f);
                oRt.anchorMax = new Vector2(1f, 1f);
                oRt.offsetMin = new Vector2(10f, yCursor - 24f);
                oRt.offsetMax = new Vector2(-10f, yCursor);
                Image oImg = occBgGo.AddComponent<Image>();
                oImg.sprite = _white;
                oImg.color = new Color(0.45f, 0.08f, 0.06f, 0.90f);

                BloodlinesUIHelper.CreateText(oRt, "Txt", occStr, 13, TextAnchor.MiddleCenter,
                    BloodlinesUIHelper.GoldAccent, Vector2.zero, Vector2.one, new Vector2(6f, 0f), new Vector2(-6f, 0f),
                    _bodyFont, FontStyle.Bold);
                yCursor -= 28f;
            }

            // Garrison Bar
            FiefBuildingBonuses b = BuildingDatabase.ComputeFiefBuildingBonuses(fief);
            int maxGar = Math.Max(1, fief.maxGarrison > 0 ? fief.maxGarrison : BuildingDatabase.ComputeFiefMaxGarrison(fief));
            string defTag = b.defenseBonus > 0.005f ? $"  |  Fort Bonus: <color=#8CD97A>+{Mathf.RoundToInt(b.defenseBonus * 100f)}%</color>" : "";

            _liveGarrisonText = BloodlinesUIHelper.CreateText(card, "GarLbl",
                $"<b>Garrison:</b> {fief.garrisonStrength} / {maxGar}{defTag}", 13, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, yCursor - 20f), new Vector2(-10f, yCursor),
                _bodyFont, FontStyle.Normal);
            yCursor -= 22f;

            _liveGarrisonFill = BloodlinesUIHelper.CreateProgressBar(card, "GarrisonBar", _theme, _white,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, yCursor - 14f), new Vector2(-10f, yCursor),
                isSegmented: false, fillTint: new Color(0.75f, 0.24f, 0.18f, 1f));
            _liveGarrisonFill.fillAmount = Mathf.Clamp01((float)fief.garrisonStrength / maxGar);
            yCursor -= 20f;

            // Road / Sea connectivity line
            int landNb = fDef.landNeighbors != null ? fDef.landNeighbors.Length : 0;
            int roadNb = fDef.roadNeighbors != null ? fDef.roadNeighbors.Length : 0;
            int seaNb = fDef.seaNeighbors != null ? fDef.seaNeighbors.Length : 0;
            BloodlinesUIHelper.CreateText(card, "ConnLine",
                $"<color=#A8A29A>Neighbors: {landNb} Land  |  {roadNb} Road  |  {seaNb} Sea Lanes</color>", 12,
                TextAnchor.MiddleLeft, BloodlinesUIHelper.MutedGrey,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, yCursor - 18f), new Vector2(-10f, yCursor),
                _bodyFont, FontStyle.Normal);
            yCursor -= 22f;

            // Active Siege Block
            if (underSiege)
            {
                LordState besieger = state.GetLord(fief.siege.besiegingArmyLordId);
                KingdomState besiegerK = state.GetKingdom(fief.siege.besiegingKingdomId);
                string bName = besieger != null ? $"{besieger.name} ({besiegerK?.name ?? "Hostile"})" : (besiegerK?.name ?? "Besiegers");

                _liveSiegeText = BloodlinesUIHelper.CreateText(card, "SiegeTitle",
                    $"<color=#F07848><b>UNDER SIEGE</b></color> by {bName}  —  Day {fief.siege.daysBesieged}  (Walls {fief.siege.wallIntegrity:0}%)",
                    12, TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                    new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, yCursor - 22f), new Vector2(-10f, yCursor),
                    _bodyFont, FontStyle.Bold);
                yCursor -= 24f;

                _liveSiegeFill = BloodlinesUIHelper.CreateProgressBar(card, "SiegeBar", _theme, _white,
                    new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, yCursor - 14f), new Vector2(-10f, yCursor),
                    isSegmented: true, fillTint: new Color(0.95f, 0.45f, 0.18f, 1f));
                _liveSiegeFill.fillAmount = Mathf.Clamp01(fief.siege.siegeProgress / 100f);
                yCursor -= 20f;

                if (playerBesieging)
                {
                    BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;
                    int targetId = fief.fiefId;
                    BloodlinesUIHelper.CreateButton(card, "AssaultNowBtn", "Assault Now!", 18, _displayFont, b3, _white, true,
                        new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, yCursor - 38f), new Vector2(-10f, yCursor - 2f),
                        () => _manager?.TriggerPlayerSiegeAssault(targetId));
                }
            }
        }

        private void BuildEconomyAndGoodsCard(
            CampaignState state,
            CongiaWorldBlueprint world,
            FiefState fief,
            CongiaFiefDef fDef,
            FiefEconomyBreakdown econ)
        {
            FiefBuildingBonuses fb = BuildingDatabase.ComputeFiefBuildingBonuses(fief);
            bool hasExtraBonuses = fb.supplyStockBonus > 0 || fb.seaSpeedBonusPct > 0.005f;
            RectTransform card = CreateSectionCard("EconomyCard", hasExtraBonuses ? 216f : 198f);

            BloodlinesUIHelper.CreateText(card, "Hdr", "Economy & Local Goods", 16, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, -26f), new Vector2(-10f, -4f),
                _bodyFont, FontStyle.Bold);

            string prospSign = econ.prosperityDelta >= 0f ? "+" : "";
            string loySign = econ.loyaltyDelta >= 0f ? "+" : "";
            string loyColor = fief.loyalty < 30f ? "#F05A4A" : (fief.loyalty >= 70f ? "#78D872" : "#E8C257");

            string statsBlock =
                $"<b>Pop:</b> {fief.population:N0}   |   <b>Dev:</b> {fief.development:0.0}\n" +
                $"<b>Prosperity:</b> {fief.prosperity:0.0} <size=12>({prospSign}{econ.prosperityDelta:0.0}/mo)</size>   |   " +
                $"<b>Loyalty:</b> <color={loyColor}>{fief.loyalty:0.0}</color> <size=12>({loySign}{econ.loyaltyDelta:0.0}/mo)</size>";

            _liveEconomyStatsText = BloodlinesUIHelper.CreateText(card, "Stats", statsBlock, 13, TextAnchor.UpperLeft,
                BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, -68f), new Vector2(-10f, -28f),
                _bodyFont, FontStyle.Normal);

            // Local Congia Goods
            var gsb = new StringBuilder();
            gsb.Append("<b>Local Goods:</b> ");
            if (fDef.localGoodIds != null && fDef.localGoodIds.Length > 0)
            {
                for (int i = 0; i < fDef.localGoodIds.Length; i++)
                {
                    CongiaGoodDef g = world.GetGood(fDef.localGoodIds[i]);
                    if (g == null) continue;
                    if (i > 0) gsb.Append(", ");
                    StrategicGoodCategory cat = g.GetCategory();
                    gsb.Append(cat != StrategicGoodCategory.None ? $"{g.name} <color=#E8C257>[{cat}]</color>" : g.name);
                }
            }
            else
            {
                gsb.Append("Subsistence Farming");
            }

            BloodlinesUIHelper.CreateText(card, "Goods", gsb.ToString(), 12, TextAnchor.UpperLeft,
                new Color(0.86f, 0.90f, 0.78f, 1f),
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, -108f), new Vector2(-10f, -70f),
                _bodyFont, FontStyle.Normal);

            // Monthly Net Economy Breakdown
            string netCol = econ.netLordIncome >= 0f ? "#78D872" : "#F05A4A";
            string netSign = econ.netLordIncome >= 0f ? "+" : "";
            string discNote = string.Empty;
            if (econ.constructionDiscountPct > 0.01f || econ.recruitDiscountPct > 0.01f)
            {
                var dParts = new List<string>();
                if (econ.constructionDiscountPct > 0.01f) dParts.Add($"Build -{Mathf.RoundToInt(econ.constructionDiscountPct * 100f)}%");
                if (econ.recruitDiscountPct > 0.01f) dParts.Add($"Recruit -{Mathf.RoundToInt(econ.recruitDiscountPct * 100f)}%");
                discNote = $"\n<size=11><color=#7EC4F2>Synergies Active: {string.Join("  |  ", dParts)}</color></size>";
            }
            string infraNote = string.Empty;
            if (hasExtraBonuses)
            {
                var iParts = new List<string>();
                if (fb.supplyStockBonus > 0) iParts.Add($"Supply Stock +{fb.supplyStockBonus}");
                if (fb.seaSpeedBonusPct > 0.005f) iParts.Add($"Sea Speed +{Mathf.RoundToInt(fb.seaSpeedBonusPct * 100f)}%");
                infraNote = $"\n<size=11><color=#8CD97A>{string.Join("  |  ", iParts)}</color></size>";
            }

            string econBreakdown = fief.IsOccupied
                ? "<color=#F05A4A>Fief is occupied — generates no monthly income.</color>"
                : $"Tax <color=#8CD97A>+{econ.taxIncome:0.0}</color>  |  Trade <color=#8CD97A>+{econ.tradeIncome:0.0}</color>  |  Charters <color=#8CD97A>+{econ.charterIncome:0.0}</color>\n" +
                  $"Crown Tithe <color=#E88868>-{econ.crownTithe:0.0}</color>  |  Garrison <color=#E88868>-{econ.garrisonUpkeep:0.0}</color>\n" +
                  $"<b>Monthly Net: <color={netCol}>{netSign}{econ.netLordIncome:0.0} uncia/mo</color></b>{discNote}{infraNote}";

            BloodlinesUIHelper.CreateText(card, "Breakdown", econBreakdown, 12, TextAnchor.UpperLeft,
                BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(10f, 6f), new Vector2(-10f, -110f),
                _bodyFont, FontStyle.Normal);

            // Live Congia Economy summary & Open Market shortcut
            FiefEconomyState fe = state?.economy != null ? state.economy.GetFiefEconomy(fief.fiefId) : null;
            if (fe != null && _manager != null)
            {
                string ecoLine = $"Food {Mathf.RoundToInt(fe.foodSecurity * 100f)}%  |  R/U/E {Mathf.RoundToInt(fe.ruralFulfillment * 100f)}/{Mathf.RoundToInt(fe.urbanFulfillment * 100f)}/{Mathf.RoundToInt(fe.eliteFulfillment * 100f)}%  |  Devast. {Mathf.RoundToInt(fe.devastation * 100f)}%  |  Recipes {fe.activeRecipeCount}";
                BloodlinesUIHelper.CreateText(card, "LiveEcoSummary", ecoLine, 10, TextAnchor.LowerLeft,
                    BloodlinesUIHelper.GoldAccent,
                    new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(10f, 2f), new Vector2(-106f, 22f),
                    _bodyFont, FontStyle.Normal);

                int targetFiefId = fief.fiefId;
                BloodlinesButtonSprites btnSp = _theme != null ? _theme.button1 : default;
                BloodlinesUIHelper.CreateButton(card, "OpenMarketBtn", "Market", 11, _bodyFont, btnSp, _white, false,
                    new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-98f, 3f), new Vector2(-8f, 25f),
                    () => _manager.OpenEconomyModal(2, targetFiefId));
            }
        }

        private void BuildTaxAndStewardCard(CampaignState state, FiefState fief, LordState player)
        {
            RectTransform card = CreateSectionCard("TaxStewardCard", 112f);

            BloodlinesUIHelper.CreateText(card, "Hdr", "Taxation & Steward", 15, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, -24f), new Vector2(-10f, -4f),
                _bodyFont, FontStyle.Bold);

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;

            // Tax Policy 4-button row
            GameObject taxRow = new GameObject("TaxRow");
            taxRow.transform.SetParent(card, false);
            RectTransform trRt = taxRow.AddComponent<RectTransform>();
            trRt.anchorMin = new Vector2(0f, 1f);
            trRt.anchorMax = new Vector2(1f, 1f);
            trRt.offsetMin = new Vector2(10f, -62f);
            trRt.offsetMax = new Vector2(-10f, -28f);

            HorizontalLayoutGroup hlg = taxRow.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 4f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;

            TaxPolicy[] policies = { TaxPolicy.Low, TaxPolicy.Normal, TaxPolicy.High, TaxPolicy.Extortionate };
            string[] labels = { "Low", "Normal", "High", "Extort" };
            int fiefId = fief.fiefId;

            for (int i = 0; i < policies.Length; i++)
            {
                TaxPolicy pol = policies[i];
                bool active = fief.taxPolicy == pol;
                BloodlinesUIHelper.CreateButton(trRt, $"Tax_{pol}", labels[i], 13, _bodyFont, b1, _white, active,
                    Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                    () =>
                    {
                        if (FiefGovernanceSystem.SetTaxPolicy(state, player.id, fiefId, pol, out string reason))
                        {
                            _hasBodySignature = false;
                            _manager?.NotifyStateChanged(reason);
                        }
                        else
                        {
                            _manager?.HudUI?.ShowToast(reason, ToastRed);
                        }
                    });
            }

            // Steward Auto-Manage Toggle
            bool stewardOn = fief.stewardAutoManage;
            string stLabel = stewardOn
                ? "Steward Auto-Manage: ON (Builds & Invests > 350u)"
                : "Steward Auto-Manage: OFF (Click to Enable)";
            BloodlinesUIHelper.CreateButton(card, "StewardToggleBtn", stLabel, 13, _bodyFont, b1, _white, stewardOn,
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(10f, 8f), new Vector2(-10f, 42f),
                () =>
                {
                    bool next = !fief.stewardAutoManage;
                    if (FiefGovernanceSystem.ToggleSteward(state, player.id, fiefId, next))
                    {
                        _hasBodySignature = false;
                        _manager?.NotifyStateChanged(next ? "Steward assigned to auto-manage fief." : "Steward auto-management disabled.");
                    }
                });
        }

        private void BuildActiveConstructionCard(FiefState fief)
        {
            RectTransform card = CreateSectionCard("ActiveConstructionCard", 64f);
            ConstructionOrder ord = fief.activeConstruction;
            BuildingDefinition def = BuildingDatabase.GetDefinition(ord.buildingType);
            int total = Math.Max(1, ord.totalDays);
            float pct = Mathf.Clamp01((float)(total - ord.daysRemaining) / total);

            BloodlinesUIHelper.CreateText(card, "Lbl",
                $"<color=#E8C257><b>Constructing:</b></color> {def.displayName} Lv {ord.targetLevel}   ({ord.daysRemaining} / {total} days left)",
                13, TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, -28f), new Vector2(-10f, -6f),
                _bodyFont, FontStyle.Bold);

            Image fill = BloodlinesUIHelper.CreateProgressBar(card, "BuildProgress", _theme, _white,
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(10f, 12f), new Vector2(-10f, 26f),
                isSegmented: true, fillTint: BloodlinesUIHelper.GoldAccent);
            fill.fillAmount = pct;
        }

        private void BuildBuildingSlotsCard(
            CampaignState state,
            CongiaWorldBlueprint world,
            FiefState fief,
            CongiaFiefDef fDef,
            LordState player,
            FiefEconomyBreakdown econ,
            bool underSiege)
        {
            int maxSlots = BuildingDatabase.GetMaxBuildingSlots(fief.tier);
            int rows = (maxSlots + 1) / 2;
            float cellH = 68f;
            float spacing = 6f;
            float totalH = 38f + rows * cellH + Math.Max(0, rows - 1) * spacing + 10f;

            RectTransform card = CreateSectionCard("BuildingSlotsCard", totalH);

            int builtCount = fief.buildings != null ? fief.buildings.Count : 0;
            BloodlinesUIHelper.CreateText(card, "Hdr",
                $"Buildings ({builtCount} / {maxSlots} — {fief.tier})", 15, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, -30f), new Vector2(-130f, -4f),
                _bodyFont, FontStyle.Bold);

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            StyledButton catalogBtn = BloodlinesUIHelper.CreateButton(card, "OpenBuildMenuBtn",
                _showBuildPicker ? "Close Menu" : "Build Menu", 12, _bodyFont, b1, _white, _showBuildPicker,
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-124f, -30f), new Vector2(-8f, -5f),
                ToggleBuildMenu);
            catalogBtn.button.interactable = !fief.hasActiveConstruction && !underSiege;

            GameObject gridGo = new GameObject("SlotsGrid");
            gridGo.transform.SetParent(card, false);
            RectTransform gRt = gridGo.AddComponent<RectTransform>();
            gRt.anchorMin = new Vector2(0f, 0f);
            gRt.anchorMax = new Vector2(1f, 1f);
            gRt.offsetMin = new Vector2(8f, 8f);
            gRt.offsetMax = new Vector2(-8f, -34f);

            GridLayoutGroup glg = gridGo.AddComponent<GridLayoutGroup>();
            glg.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            glg.constraintCount = 2;
            glg.cellSize = new Vector2(188f, cellH);
            glg.spacing = new Vector2(6f, spacing);
            glg.childAlignment = TextAnchor.UpperLeft;

            float discountMult = 1f - econ.constructionDiscountPct;
            int fiefId = fief.fiefId;

            for (int i = 0; i < maxSlots; i++)
            {
                bool hasBuilding = fief.buildings != null && i < fief.buildings.Count && fief.buildings[i] != null;
                if (hasBuilding)
                {
                    int slotIdx = i;
                    BuildingSlotState slot = fief.buildings[i];
                    BuildingDefinition def = BuildingDatabase.GetDefinition(slot.buildingType);

                    GameObject cell = new GameObject($"Slot_{i}_{slot.buildingType}");
                    cell.transform.SetParent(gRt, false);
                    Image cBg = cell.AddComponent<Image>();
                    cBg.sprite = _white;
                    cBg.color = new Color(0.15f, 0.13f, 0.12f, 0.92f);

                    BloodlinesUIHelper.CreateText(cell.transform, "Name",
                        $"<b>{def.displayName}</b> <color=#E8C257>Lv {slot.level}/{def.MaxLevel}</color>", 12, TextAnchor.UpperLeft,
                        BloodlinesUIHelper.MainWhite,
                        new Vector2(0f, 0.56f), new Vector2(1f, 1f), new Vector2(6f, 0f), new Vector2(-28f, -4f),
                        _bodyFont, FontStyle.Bold);

                    // Demolish [X] button
                    bool upgradingThis = fief.hasActiveConstruction && fief.activeConstruction != null &&
                                         fief.activeConstruction.targetSlotIndex == slotIdx;
                    StyledButton delBtn = BloodlinesUIHelper.CreateButton(cell.transform, "Del", "X", 11, _bodyFont, b1, _white, false,
                        new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-24f, -24f), new Vector2(-3f, -3f),
                        () =>
                        {
                            if (FiefGovernanceSystem.DemolishBuilding(state, player.id, fiefId, slotIdx, out string reason))
                            {
                                _hasBodySignature = false;
                                _hasBuildMenuSignature = false;
                                _manager?.NotifyStateChanged(reason);
                            }
                            else
                            {
                                _manager?.HudUI?.ShowToast(reason, ToastRed);
                            }
                        });
                    delBtn.button.interactable = !underSiege && !upgradingThis;

                    // Upgrade button or MAX badge
                    if (slot.level < def.MaxLevel)
                    {
                        BuildingLevelStats nextLv = def.GetLevel(slot.level + 1);
                        int upCost = Math.Max(10, (int)Math.Round(nextLv.cost * discountMult));
                        bool canAfford = player.gold >= upCost && !fief.hasActiveConstruction && !underSiege;
                        StyledButton upBtn = BloodlinesUIHelper.CreateButton(cell.transform, "Upgrade",
                            $"Upgrade Lv {slot.level + 1} ({upCost}u)", 11, _bodyFont, b1, _white, canAfford,
                            new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(5f, 5f), new Vector2(-5f, 32f),
                            () =>
                            {
                                if (FiefGovernanceSystem.StartOrUpgradeBuilding(state, world, player.id, fiefId, slot.buildingType, slotIdx, out string reason))
                                {
                                    _showBuildPicker = false;
                                    if (_buildMenuRoot != null) _buildMenuRoot.SetActive(false);
                                    _hasBodySignature = false;
                                    _hasBuildMenuSignature = false;
                                    _manager?.NotifyStateChanged(reason);
                                }
                                else
                                {
                                    _manager?.HudUI?.ShowToast(reason, ToastRed);
                                }
                            });
                        upBtn.button.interactable = !fief.hasActiveConstruction && !underSiege;
                    }
                    else
                    {
                        BloodlinesUIHelper.CreateText(cell.transform, "MaxLbl", $"<color=#8CD97A>MAX LEVEL (Lv {def.MaxLevel})</color>",
                            11, TextAnchor.MiddleCenter, BloodlinesUIHelper.MainWhite,
                            new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(5f, 6f), new Vector2(-5f, 30f),
                            _bodyFont, FontStyle.Bold);
                    }
                }
                else
                {
                    StyledButton emptyBtn = BloodlinesUIHelper.CreateButton(gRt, $"EmptySlot_{i}", "+ Build Structure", 13,
                        _bodyFont, b1, _white, _showBuildPicker, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                        ToggleBuildMenu);
                    emptyBtn.button.interactable = !fief.hasActiveConstruction && !underSiege;
                }
            }
        }

        private void BuildInvestmentsCard(
            CampaignState state,
            CongiaWorldBlueprint world,
            FiefState fief,
            LordState player,
            bool underSiege)
        {
            RectTransform card = CreateSectionCard("InvestmentsCard", 174f);

            BloodlinesUIHelper.CreateText(card, "Hdr", "Direct Investments", 15, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, -24f), new Vector2(-10f, -4f),
                _bodyFont, FontStyle.Bold);

            GameObject gridGo = new GameObject("InvestGrid");
            gridGo.transform.SetParent(card, false);
            RectTransform gRt = gridGo.AddComponent<RectTransform>();
            gRt.anchorMin = new Vector2(0f, 0f);
            gRt.anchorMax = new Vector2(1f, 1f);
            gRt.offsetMin = new Vector2(8f, 8f);
            gRt.offsetMax = new Vector2(-8f, -28f);

            GridLayoutGroup glg = gridGo.AddComponent<GridLayoutGroup>();
            glg.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            glg.constraintCount = 2;
            glg.cellSize = new Vector2(188f, 64f);
            glg.spacing = new Vector2(6f, 6f);

            IReadOnlyList<InvestmentDefinition> invs = BuildingDatabase.GetAllInvestments();
            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            int fiefId = fief.fiefId;

            for (int i = 0; i < invs.Count; i++)
            {
                InvestmentDefinition inv = invs[i];
                int daysSince = state.totalDays - fief.lastInvestmentDay;
                int cdRem = Math.Max(0, inv.cooldownDays - daysSince);
                bool ready = !underSiege && cdRem <= 0 && player.gold >= inv.cost;

                string effect = FormatInvestmentEffect(inv);
                string statusStr = cdRem > 0
                    ? $"<color=#E88868>CD: {cdRem}d</color>"
                    : $"<color={(player.gold >= inv.cost ? "#E8C257" : "#F05A4A")}>{inv.cost}u</color>";

                string btnText = $"<b>{inv.displayName}</b>  {statusStr}\n<size=11><color=#C8C2B8>{effect}</color></size>";
                InvestmentType capturedType = inv.investmentType;

                StyledButton btn = BloodlinesUIHelper.CreateButton(gRt, $"Inv_{inv.investmentType}", btnText, 12,
                    _bodyFont, b1, _white, false, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                    () =>
                    {
                        if (FiefGovernanceSystem.PerformInvestment(state, world, player.id, fiefId, capturedType, out string reason))
                        {
                            _hasBodySignature = false;
                            _hasBuildMenuSignature = false;
                            _manager?.NotifyStateChanged(reason);
                        }
                        else
                        {
                            _manager?.HudUI?.ShowToast(reason, ToastRed);
                        }
                    });
                btn.button.interactable = ready;
                _liveInvestmentButtons.Add((inv, btn.label, btn.button));
            }
        }

        private void BuildPlayerShortcutsCard(FiefState fief, LordState player)
        {
            bool armyHere = player != null && player.army != null && player.army.currentFiefId == fief.fiefId && !player.army.isMoving;
            RectTransform card = CreateSectionCard("ShortcutsCard", armyHere ? 56f : 102f);

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;
            int fiefId = fief.fiefId;

            BloodlinesUIHelper.CreateButton(card, "WarhostShortcutBtn", "Manage Warhost / Recruit", 13, _bodyFont, b3, _white, true,
                new Vector2(0f, 1f), new Vector2(0.52f, 1f), new Vector2(8f, -46f), new Vector2(-4f, -8f),
                () => _manager?.OpenWarhostModal());

            BloodlinesUIHelper.CreateButton(card, "TradeCharterBtn", "New Trade Charter", 13, _bodyFont, b1, _white, false,
                new Vector2(0.52f, 1f), new Vector2(1f, 1f), new Vector2(4f, -46f), new Vector2(-8f, -8f),
                () => _manager?.OpenDiplomacyModal(2));

            if (!armyHere)
            {
                BloodlinesUIHelper.CreateButton(card, "MarchHomeBtn", "March Warhost Here", 13, _bodyFont, b1, _white, false,
                    new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(8f, 8f), new Vector2(-8f, 44f),
                    () => _manager?.OrderPlayerArmyToFief(fiefId));
            }
        }

        private void BuildWarhostRegimentsPreviewCard(CampaignState state, CongiaWorldBlueprint world, FiefState fief, LordState player)
        {
            if (state == null || fief == null || player?.army?.squads == null || player.army.squads.Count == 0)
                return;

            bool armyHere = player.army.currentFiefId == fief.fiefId && !player.army.isMoving;
            bool canReinforce = FiefGovernanceSystem.CanRecruitOrReinforceAtFief(state, player.id, fief.fiefId, out float royRate, out _);
            if (!armyHere && !canReinforce) return;

            var previews = new List<RegimentReinforcePreview>();
            for (int i = 0; i < player.army.squads.Count; i++)
            {
                CampaignSquadEntry sq = player.army.squads[i];
                if (sq == null || sq.loadout == null || sq.hpRatio <= 0.01f) continue;
                RegimentEngine.EnsureRegiment(state, world, player, sq);
                if (sq.hpRatio < 0.995f)
                    previews.Add(RegimentEngine.GetReinforcePreview(sq, 1.0f));
            }

            if (previews.Count == 0) return;

            int reinfCost = FiefGovernanceSystem.GetReinforcementCost(state, player.id, fief.fiefId, out int royFee, out float missingRatio);
            float cardH = 34f + previews.Count * 24f + 42f;
            RectTransform card = CreateSectionCard("RegimentReinforceCard", cardH);

            BloodlinesUIHelper.CreateText(card, "Hdr", "Reinforcement XP Dilution Preview", 14, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, -24f), new Vector2(-10f, -4f),
                _bodyFont, FontStyle.Bold);

            var sb = new StringBuilder();
            for (int i = 0; i < previews.Count; i++)
            {
                RegimentReinforcePreview p = previews[i];
                if (i > 0) sb.Append('\n');
                string curHex = RegimentEngine.GetRankColorHex(p.currentRank);
                string projHex = RegimentEngine.GetRankColorHex(p.projectedRank);
                string demoteTag = p.willDemote ? " <color=#F05A4A>[DEMOTE]</color>" : string.Empty;
                sb.Append($"<b>{p.regimentName}</b> <size=11>({Mathf.RoundToInt(p.currentHpRatio * 100f)}%→100%)  ");
                sb.Append($"<color={curHex}>{p.currentRank}</color> {p.currentXp:0}→<color={projHex}>{p.projectedRank}</color> {p.projectedXp:0} XP{demoteTag}</size>");
            }

            BloodlinesUIHelper.CreateText(card, "PreviewList", sb.ToString(), 11, TextAnchor.UpperLeft,
                BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(10f, 44f), new Vector2(-10f, -28f),
                _bodyFont, FontStyle.Normal);

            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;
            int fiefId = fief.fiefId;
            string royLabel = royFee > 0 ? $" (+{royFee}u roy.)" : string.Empty;
            StyledButton btn = BloodlinesUIHelper.CreateButton(card, "ConfirmReinforceBtn",
                $"Reinforce Warhost ({reinfCost}u{royLabel})", 12, _bodyFont, b3, _white, true,
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(10f, 8f), new Vector2(-10f, 38f),
                () =>
                {
                    if (FiefGovernanceSystem.ReinforceWarhost(state, player.id, fiefId, out string reason))
                    {
                        _hasBodySignature = false;
                        _manager?.NotifyStateChanged(reason);
                    }
                    else
                    {
                        _manager?.HudUI?.ShowToast(reason, ToastRed);
                    }
                });
            btn.button.interactable = canReinforce && missingRatio > 0.005f && player.gold >= reinfCost;
        }

        private void BuildForeignActionsCard(
            CampaignState state,
            FiefState fief,
            LordState player,
            KingdomState ownerKingdom)
        {
            if (player == null) return;

            bool sameKingdom = fief.ownerKingdomId == player.kingdomId;
            bool atWar = DiplomacyTradeSystem.AreAtWar(state, player.kingdomId, fief.EffectiveControllerKingdomId);
            bool atWarWithOwner = DiplomacyTradeSystem.AreAtWar(state, player.kingdomId, fief.ownerKingdomId);
            bool canTrade = !atWarWithOwner && !sameKingdom && fief.ownerKingdomId > 0;
            bool canAssaultWithoutActiveSiege = !(fief.siege != null && fief.siege.active) &&
                                                IsPlayerEligibleToAssault(state, fief, player);

            var actions = new List<(string label, bool red, Action callback)>();
            int fiefId = fief.fiefId;
            int targetKid = fief.ownerKingdomId;

            actions.Add((atWar ? "March Army to Attack" : "March Army Here", atWar, () => _manager?.OrderPlayerArmyToFief(fiefId)));

            if (canAssaultWithoutActiveSiege)
            {
                actions.Add(("Launch Siege Assault!", true, () => _manager?.TriggerPlayerSiegeAssault(fiefId)));
            }

            if (!sameKingdom && targetKid > 0)
            {
                actions.Add(("Diplomacy", false, () => _manager?.OpenDiplomacyModal(0, targetKid)));
            }

            if (canTrade)
            {
                actions.Add(("Open Trade Charter", false, () => _manager?.OpenDiplomacyModal(2, targetKid)));
            }

            if (sameKingdom && fief.ownerLordId != player.id)
            {
                actions.Add(("Inspect Lord in Council", false, () => _manager?.OpenPoliticsModal(2)));
            }

            float btnH = 38f;
            float spacing = 6f;
            float totalH = 34f + actions.Count * (btnH + spacing) + 6f;
            RectTransform card = CreateSectionCard("ForeignActionsCard", totalH);

            BloodlinesUIHelper.CreateText(card, "Hdr", "Strategic Actions", 15, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, -24f), new Vector2(-10f, -4f),
                _bodyFont, FontStyle.Bold);

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;
            float y = -30f;

            for (int i = 0; i < actions.Count; i++)
            {
                var act = actions[i];
                BloodlinesButtonSprites set = act.red ? b3 : b1;
                BloodlinesUIHelper.CreateButton(card, $"Act_{i}", act.label, 14, _bodyFont, set, _white, act.red,
                    new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, y - btnH), new Vector2(-10f, y),
                    () => act.callback?.Invoke());
                y -= (btnH + spacing);
            }
        }

        private void BuildForeignStructuresIntelCard(FiefState fief)
        {
            int count = fief.buildings != null ? fief.buildings.Count : 0;
            int maxSlots = BuildingDatabase.GetMaxBuildingSlots(fief.tier);
            float height = count > 0 ? (42f + Mathf.CeilToInt(count / 2f) * 24f + 8f) : 64f;

            RectTransform card = CreateSectionCard("ForeignBuildingsCard", height);
            BloodlinesUIHelper.CreateText(card, "Hdr", $"Known Structures ({count} / {maxSlots})", 14,
                TextAnchor.MiddleLeft, BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, -24f), new Vector2(-10f, -4f),
                _bodyFont, FontStyle.Bold);

            if (count == 0)
            {
                BloodlinesUIHelper.CreateText(card, "None", "No major fortifications or guild halls observed.", 12,
                    TextAnchor.MiddleLeft, BloodlinesUIHelper.MutedGrey,
                    new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(10f, 6f), new Vector2(-10f, -26f),
                    _bodyFont, FontStyle.Italic);
                return;
            }

            var sb = new StringBuilder();
            for (int i = 0; i < count; i++)
            {
                BuildingSlotState slot = fief.buildings[i];
                if (slot == null) continue;
                BuildingDefinition def = BuildingDatabase.GetDefinition(slot.buildingType);
                if (i > 0) sb.Append(i % 2 == 0 ? "\n" : "   •   ");
                sb.Append($"{def.displayName} <color=#E8C257>Lv {slot.level}</color>");
            }

            BloodlinesUIHelper.CreateText(card, "List", sb.ToString(), 12, TextAnchor.UpperLeft,
                BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(10f, 6f), new Vector2(-10f, -28f),
                _bodyFont, FontStyle.Normal);
        }

        private void BuildCapitalUniversityCard(CampaignState state, FiefState fief, LordState player)
        {
            if (state == null || fief == null) return;
            if (!UniversityCatalog.IsUniversityCapital(state, fief.fiefId, out CapitalUniversityDef uni)) return;

            bool accessible = UniversityAndTrainingEngine.CanAccessUniversity(
                state, player != null ? player.kingdomId : 0, uni.kingdomId, out float tuition, out string accMsg);

            int enrolledCount = 0;
            if (state.dynasty?.enrollments != null)
            {
                for (int i = 0; i < state.dynasty.enrollments.Count; i++)
                {
                    UniversityEnrollment e = state.dynasty.enrollments[i];
                    if (e != null && e.isActive && !e.isGraduated && e.universityKingdomId == uni.kingdomId)
                        enrolledCount++;
                }
            }

            RectTransform card = CreateSectionCard("CapitalUniversityCard", 88f);
            BloodlinesUIHelper.CreateText(card, "Hdr", uni.universityName, 14,
                TextAnchor.MiddleLeft, BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, -24f), new Vector2(-10f, -4f),
                _bodyFont, FontStyle.Bold);

            string col = accessible ? "#8CD97A" : "#F05A4A";
            string info = $"<b>Specialty:</b> {uni.specialtyTitle}\n" +
                          $"<size=11><color={col}>{accMsg}</color>" +
                          (accessible ? $"  •  Tuition: {tuition:0}u" : "") +
                          $"  •  Enrolled: {enrolledCount}</size>";
            BloodlinesUIHelper.CreateText(card, "Body", info, 11, TextAnchor.UpperLeft,
                BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 0f), new Vector2(0.70f, 1f), new Vector2(10f, 8f), new Vector2(-4f, -26f),
                _bodyFont, FontStyle.Normal);

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesUIHelper.CreateButton(card, "OpenUniBtn", "Education Tab", 11, _bodyFont, b1, _white, accessible,
                new Vector2(0.72f, 0.16f), new Vector2(0.97f, 0.66f), Vector2.zero, Vector2.zero,
                () => _manager?.OpenDynastyModal((int)DynastyTab.Education));
        }

    }
}
