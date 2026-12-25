using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace WarGame.Campaign
{
    public partial class BattleEncounterModal
    {
        // Standard combat footer buttons group + Smuggler 3-way Parley footer group
        private GameObject _standardFooterObj;
        private GameObject _smugglerFooterObj;
        private StyledButton _smugglerAttackBtn;
        private StyledButton _smugglerArrestBtn;
        private StyledButton _smugglerBribeBtn;

        // Post-battle Deserter Hire / Press-Gang button on Result Card
        private StyledButton _hireDesertersBtn;
        private StyledButton _resultContinueBtn;

        private void BuildRogueBriefingExtras(Transform card)
        {
            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;

            _smugglerFooterObj = new GameObject("SmugglerParleyFooter");
            _smugglerFooterObj.transform.SetParent(card, false);
            RectTransform rt = _smugglerFooterObj.AddComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 0f);
            rt.anchorMax = new Vector2(1f, 0f);
            rt.offsetMin = new Vector2(20f, 18f);
            rt.offsetMax = new Vector2(-20f, 82f);

            _smugglerAttackBtn = BloodlinesUIHelper.CreateButton(rt, "SmugglerAttackBtn", "Attack & Loot Cargo", 17,
                _bodyFont, b3, _white, true,
                new Vector2(0f, 0f), new Vector2(0.32f, 1f), Vector2.zero, Vector2.zero,
                () => _manager?.ChooseSmugglerOption(SmugglerChoice.AttackAndLoot));

            _smugglerArrestBtn = BloodlinesUIHelper.CreateButton(rt, "SmugglerArrestBtn", "Arrest & Hand Over", 17,
                _bodyFont, b1, _white, false,
                new Vector2(0.34f, 0f), new Vector2(0.66f, 1f), Vector2.zero, Vector2.zero,
                () => _manager?.ChooseSmugglerOption(SmugglerChoice.ArrestAndHandOver));

            _smugglerBribeBtn = BloodlinesUIHelper.CreateButton(rt, "SmugglerBribeBtn", "Take Bribe / Cut", 17,
                _bodyFont, b1, _white, false,
                new Vector2(0.68f, 0f), new Vector2(1f, 1f), Vector2.zero, Vector2.zero,
                () => _manager?.ChooseSmugglerOption(SmugglerChoice.TakeBribe));

            _smugglerFooterObj.SetActive(false);
        }

        private void BuildRogueResultExtras(Transform card)
        {
            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            _hireDesertersBtn = BloodlinesUIHelper.CreateButton(card, "HireDesertersBtn", "Hire Survivors", 16,
                _bodyFont, b1, _white, false,
                new Vector2(0.05f, 0f), new Vector2(0.49f, 0f), new Vector2(0f, 22f), new Vector2(0f, 74f),
                OnHireDesertersClicked);
            _hireDesertersBtn.button.gameObject.SetActive(false);
        }

        private void PopulateRogueBriefingExtras(CampaignBattleContext ctx)
        {
            bool awaitingSmuggler = false;
            RoguePendingEncounter rEnc = null;
            RogueBandState band = null;

            CampaignState st = _manager?.State;
            if (st != null && RogueStateRegistry.TryGet(st, out RogueWorldState rogues) &&
                rogues.activeEncounter != null && rogues.activeEncounter.encounterId == ctx.encounterId)
            {
                rEnc = rogues.activeEncounter;
                awaitingSmuggler = rEnc.kind == RogueBandKind.Smugglers && rEnc.awaitingSmugglerChoice;
                band = rEnc.bandId > 0 ? rogues.GetBand(rEnc.bandId) : null;
            }

            if (_standardFooterObj != null) _standardFooterObj.SetActive(!awaitingSmuggler);
            if (_smugglerFooterObj != null) _smugglerFooterObj.SetActive(awaitingSmuggler);

            if (awaitingSmuggler && rEnc != null)
            {
                int riskPct = Mathf.RoundToInt(Mathf.Clamp01(rEnc.smugglerBribeDiscoveryChance) * 100f);
                if (_smugglerArrestBtn?.label != null)
                    _smugglerArrestBtn.label.text = $"Arrest (+{rEnc.smugglerArrestRewardUncia} u, +{rEnc.smugglerArrestRelationGain} rel)";
                if (_smugglerBribeBtn?.label != null)
                    _smugglerBribeBtn.label.text = $"Take Bribe (+{rEnc.smugglerBribeUncia} u, {riskPct}% risk)";

                string cargoDesc = FormatCargoPreview(band?.cargo);
                if (!string.IsNullOrEmpty(cargoDesc))
                {
                    _terrainPreviewText.text += $"\n<color=#5CE6CE><b>Detected Contraband:</b> {cargoDesc}</color>";
                }
            }
            else if (band != null && band.cargo != null && band.cargo.Count > 0)
            {
                string cargoDesc = FormatCargoPreview(band.cargo);
                if (!string.IsNullOrEmpty(cargoDesc))
                    _terrainPreviewText.text += $"\n<color=#E8C257><b>Stolen Cargo Carried:</b> {cargoDesc}</color>";
            }
        }

        private void PopulateRogueResultExtras(CampaignBattleContext ctx, CampaignBattleResult result)
        {
            CampaignState st = _manager?.State;
            RoguePostBattleSummary rs = null;
            if (st != null && RogueStateRegistry.TryGet(st, out RogueWorldState rogues) &&
                rogues.lastSummary != null &&
                (ctx == null || rogues.lastSummary.encounterId == ctx.encounterId || rogues.lastSummary.smugglerArrested || rogues.lastSummary.smugglerBribed))
            {
                rs = rogues.lastSummary;
            }

            if (rs != null)
            {
                var sb = new StringBuilder(_resultRewardsText.text);

                if (rs.supplyLootGained > 0.1f)
                    sb.Append($"\n<color=#8CD97A><b>Supplies Looted:</b> +{rs.supplyLootGained:0.#}</color>");

                if (rs.recoveredCargo != null && rs.recoveredCargo.Count > 0)
                    sb.Append($"\n<color=#5CE6CE><b>Recovered Cargo:</b> {FormatCargoPreview(rs.recoveredCargo)}</color>");

                if (rs.territoryRewardUncia > 0)
                {
                    string who = !string.IsNullOrEmpty(rs.territoryLordName) ? rs.territoryLordName : "Local Authorities";
                    sb.Append($"\n<color=#E8C257><b>Territory Reward ({who}):</b> +{rs.territoryRewardUncia} u, +{rs.territoryRelationGain} rel, +{rs.territoryRenownGain:0.#} Renown</color>");
                }

                if (rs.smugglerScandalTriggered)
                {
                    sb.Append($"\n<color=#F05A4A><b>BRIBE EXPOSED!</b> {rs.territoryLordName}: -{rs.smugglerPenaltyRelation} rel, -{rs.smugglerPenaltyRenown:0.#} Renown</color>");
                }

                _resultRewardsText.text = sb.ToString();
            }

            bool showHire = rs?.deserterOffer != null && !rs.deserterOffer.claimed &&
                            rs.deserterOffer.offeredSquads != null && rs.deserterOffer.offeredSquads.Count > 0;
            if (_hireDesertersBtn != null && _hireDesertersBtn.button != null)
            {
                _hireDesertersBtn.button.gameObject.SetActive(showHire);
                if (showHire && _hireDesertersBtn.label != null)
                {
                    int n = rs.deserterOffer.offeredSquads.Count;
                    _hireDesertersBtn.label.text = $"Hire {n} Deserter Squad(s) ({rs.deserterOffer.hireCostUncia} u, -{rs.deserterOffer.moralePenalty} Morale)";
                }
            }

            if (_resultContinueBtn != null && _resultContinueBtn.button != null)
            {
                RectTransform cRt = _resultContinueBtn.button.GetComponent<RectTransform>();
                if (cRt != null)
                {
                    cRt.anchorMin = new Vector2(showHire ? 0.53f : 0.28f, 0f);
                    cRt.anchorMax = new Vector2(showHire ? 0.95f : 0.72f, 0f);
                }
            }
        }

        private void OnHireDesertersClicked()
        {
            if (_manager == null) return;
            if (_manager.HireDefeatedDeserters(out string msg))
            {
                if (_hireDesertersBtn != null && _hireDesertersBtn.button != null)
                    _hireDesertersBtn.button.gameObject.SetActive(false);
                if (_resultContinueBtn != null && _resultContinueBtn.button != null)
                {
                    RectTransform cRt = _resultContinueBtn.button.GetComponent<RectTransform>();
                    if (cRt != null)
                    {
                        cRt.anchorMin = new Vector2(0.28f, 0f);
                        cRt.anchorMax = new Vector2(0.72f, 0f);
                    }
                }
                if (!string.IsNullOrEmpty(msg) && _resultCasualtiesText != null)
                    _resultCasualtiesText.text += $"\n<color=#8CD97A>{msg}</color>";
            }
        }

        private string FormatCargoPreview(System.Collections.Generic.List<RogueCargoItem> cargo)
        {
            if (cargo == null || cargo.Count == 0) return string.Empty;
            CongiaWorldBlueprint world = _manager != null ? _manager.World : null;
            var sb = new StringBuilder();
            for (int i = 0; i < cargo.Count; i++)
            {
                RogueCargoItem item = cargo[i];
                if (item == null || item.quantity <= 0.05f) continue;
                if (sb.Length > 0) sb.Append(", ");
                CongiaGoodDef gDef = world != null ? world.GetGood(item.goodId) : null;
                string name = gDef != null ? gDef.name : $"Good #{item.goodId}";
                sb.Append($"{item.quantity:0.#} {name}");
            }
            return sb.ToString();
        }
    }
}
