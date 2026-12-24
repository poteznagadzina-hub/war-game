using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace WarGame.Campaign
{
    public partial class CampaignHUD
    {
        // =========================================================================
        // REFRESH LOGIC
        // =========================================================================

        private void RefreshTopBar(CampaignState state, CongiaWorldBlueprint world, LordState player, KingdomState kingdom)
        {
            if (kingdom != null)
            {
                _kingdomBadgeImg.color = ParseHexColor(kingdom.colorHex, BloodlinesUIHelper.MainRed);
                string sysShort = GetShortSystemTag(kingdom.politicalSystem);
                string kLabel = !string.IsNullOrEmpty(kingdom.fullName) ? kingdom.fullName : kingdom.name;
                _kingdomHeaderText.text = $"{kLabel}  <size=12><color=#C8C2B8>[{sysShort}]</color></size>";
            }
            else
            {
                _kingdomHeaderText.text = "Independent Domain";
            }

            if (player != null)
            {
                PoliticalSystemType pol = kingdom != null ? kingdom.politicalSystem : PoliticalSystemType.FeudalMonarchy;
                int fiefCount = state.GetFiefsOwnedByLord(player.id).Count;
                int age = player.GetAge(state.GetCalendar());
                _lordTitleText.text = $"{player.FullTitle(pol)}  <color=#E8C257>[Age {age}]</color>  <color=#9E9E9E>({fiefCount} Fief{(fiefCount == 1 ? "" : "s")})</color>";

                float monthlyNet = ComputePlayerMonthlyNet(state, world, player);
                string netColor = monthlyNet >= 0f ? "#78D872" : "#E85C4E";
                string netSign = monthlyNet >= 0f ? "+" : "";
                string meritPart = (kingdom != null && kingdom.politicalSystem == PoliticalSystemType.ImperialBureaucracy)
                    ? $"   |   <color=#D6A4F2>Merit {player.imperialMerit:0.#}</color>"
                    : string.Empty;

                _resourcesText.text =
                    $"<color=#E8C257>{player.gold:N0} u</color> <size=12><color={netColor}>({netSign}{monthlyNet:0}/mo)</color></size>" +
                    $"   |   <color=#80E0FF>Inf {player.influence:0.#}</color>" +
                    $"   |   <color=#F0C878>Ren {player.renown:0.#}</color>{meritPart}";
            }

            _dateText.text = $"{state.GetDateString()}\n<size=12><color=#C8C2B8>{state.GetSeasonName()}</color></size>";

            if (_manager.Sim != null)
            {
                _lastSeenSpeedLevel = _manager.Sim.SpeedLevel;
            }
            RefreshSpeedButtons();
        }

        private void RefreshSpeedButtons()
        {
            int speed = _manager != null && _manager.Sim != null ? _manager.Sim.SpeedLevel : 0;
            bool paused = speed == 0;

            BloodlinesUIHelper.SetButtonActiveStyle(_pauseBtn, _white, paused);
            if (_pauseBtn.label != null) _pauseBtn.label.text = paused ? "Play" : "||";
            BloodlinesUIHelper.SetButtonActiveStyle(_speed1Btn, _white, speed == 1);
            BloodlinesUIHelper.SetButtonActiveStyle(_speed2Btn, _white, speed == 2);
            BloodlinesUIHelper.SetButtonActiveStyle(_speed4Btn, _white, speed == 3);
        }

        private void RefreshUrgentAlert(CampaignState state, CongiaWorldBlueprint world, LordState player, KingdomState kingdom)
        {
            if (player == null) return;

            int openMotions = 0;
            int urgentFiefGrants = 0;
            int openChallenges = 0;
            ClanChallengeEvent firstChallenge = null;
            PoliticalMotion firstFiefGrant = null;

            if (state.motions != null)
            {
                for (int i = 0; i < state.motions.Count; i++)
                {
                    PoliticalMotion m = state.motions[i];
                    if (m == null || m.resolved || m.kingdomId != player.kingdomId) continue;
                    openMotions++;
                    if (m.motionType == MotionType.FiefGrant && !m.HasLordVoted(player.id))
                    {
                        urgentFiefGrants++;
                        if (firstFiefGrant == null) firstFiefGrant = m;
                    }
                }
            }

            if (state.clanChallenges != null)
            {
                for (int i = 0; i < state.clanChallenges.Count; i++)
                {
                    ClanChallengeEvent ch = state.clanChallenges[i];
                    if (ch == null || ch.resolved) continue;
                    if (ch.targetLordId == player.id || ch.challengerLordId == player.id)
                    {
                        openChallenges++;
                        if (firstChallenge == null) firstChallenge = ch;
                    }
                }
            }

            int totalBadge = openMotions + openChallenges;
            if (_politicsBadgeObj != null)
            {
                _politicsBadgeObj.SetActive(totalBadge > 0);
                if (totalBadge > 0 && _politicsBadgeText != null)
                    _politicsBadgeText.text = totalBadge > 9 ? "9+" : totalBadge.ToString();
            }

            bool showUrgent = openChallenges > 0 || urgentFiefGrants > 0;
            if (_urgentBannerObj != null)
            {
                _urgentBannerObj.SetActive(showUrgent);
                if (showUrgent && _urgentBannerText != null)
                {
                    if (firstChallenge != null)
                    {
                        LordState chal = state.GetLord(firstChallenge.challengerLordId);
                        CongiaFiefDef fd = world != null ? world.GetFief(firstChallenge.disputedFiefId) : null;
                        string cName = chal != null ? chal.name : "A rival clan";
                        string fName = fd != null ? fd.DisplayName : "your fief";
                        _urgentBannerText.text = $"CLAN CHALLENGE: {cName} contests {fName} — Click to Respond!";
                    }
                    else if (firstFiefGrant != null)
                    {
                        string kindLabel = kingdom != null && kingdom.politicalSystem == PoliticalSystemType.MerchantRepublic
                            ? "SEALED AUCTION"
                            : (kingdom != null && kingdom.politicalSystem == PoliticalSystemType.ImperialBureaucracy
                                ? "IMPERIAL APPOINTMENT"
                                : "COUNCIL FIEF GRANT");
                        _urgentBannerText.text = $"{kindLabel}: {firstFiefGrant.summary} ({firstFiefGrant.daysRemaining}d) — Click to Participate!";
                    }
                }
            }

            UpdateToastVerticalPosition();
        }

        private void UpdateToastVerticalPosition()
        {
            if (_toastRt == null) return;
            bool urgentVisible = _urgentBannerObj != null && _urgentBannerObj.activeSelf;
            float topY = urgentVisible ? -122f : -72f;
            _toastRt.offsetMin = new Vector2(-330f, topY - 42f);
            _toastRt.offsetMax = new Vector2(330f, topY);
        }

        private void RefreshChronicle(CampaignState state, CongiaWorldBlueprint world, LordState player)
        {
            if (_armyStatusText != null && player != null && player.army != null)
            {
                int squads = player.army.GetActiveSquadCount();
                string supTag = LogisticsControlsUI.FormatCompactSupplyTag(state, world, player);
                if (player.army.isInSiege)
                {
                    CongiaFiefDef fd = world != null ? world.GetFief(player.army.currentFiefId) : null;
                    _armyStatusText.text = $"<color=#F07854>Besieging {(fd != null ? fd.DisplayName : "Fief")} ({squads} sq)</color> • {supTag}";
                }
                else if (player.army.isMoving)
                {
                    CongiaFiefDef dest = world != null ? world.GetFief(player.army.targetFiefId) : null;
                    _armyStatusText.text = $"<color=#E8C257>Marching -> {(dest != null ? dest.DisplayName : "...")} ({squads} sq)</color> • {supTag}";
                }
                else
                {
                    CongiaFiefDef cur = world != null ? world.GetFief(player.army.currentFiefId) : null;
                    _armyStatusText.text = $"At {(cur != null ? cur.DisplayName : "Camp")} ({squads} sq) • {supTag}";
                }
            }

            List<CampaignLogEntry> entries = state.chronicle;
            int total = entries != null ? entries.Count : 0;

            for (int i = 0; i < _chronicleRows.Count; i++)
            {
                ChronicleRowUI row = _chronicleRows[i];
                int entryIdx = total - 1 - i; // Newest on top
                if (entryIdx < 0 || entries[entryIdx] == null)
                {
                    row.go.SetActive(false);
                    row.focusFiefId = -1;
                    continue;
                }

                CampaignLogEntry entry = entries[entryIdx];
                row.go.SetActive(true);
                row.focusFiefId = entry.focusFiefId;
                row.btn.interactable = entry.focusFiefId > 0;

                string catHex = GetCategoryColorHex(entry.category);
                string pin = entry.focusFiefId > 0 ? " <color=#E8C257>[Go]</color>" : string.Empty;
                row.text.text = $"<color=#969088>{entry.dateString}</color> <color={catHex}><b>[{entry.category}]</b></color> {entry.text}{pin}";
            }
        }

        private void RefreshMapModeBar()
        {
            MapMode active = _manager != null ? _manager.ActiveMapMode : MapMode.Political;
            foreach (var kvp in _mapModeButtons)
            {
                BloodlinesUIHelper.SetButtonActiveStyle(kvp.Value, _white, kvp.Key == active);
            }
        }

        private void RefreshHoveredTooltip(CampaignState state, CongiaWorldBlueprint world, LordState player)
        {
            if (_tooltipObj == null) return;

            int hoveredId = _manager != null ? _manager.HoveredFiefId : -1;
            if (hoveredId <= 0 || world == null)
            {
                _tooltipObj.SetActive(false);
                return;
            }

            CongiaFiefDef fDef = world.GetFief(hoveredId);
            FiefState fState = state.GetFief(hoveredId);
            if (fDef == null || fState == null)
            {
                _tooltipObj.SetActive(false);
                return;
            }

            _tooltipObj.SetActive(true);
            bool fiefOpen = _manager.FiefPanel != null && _manager.FiefPanel.IsOpen;
            _lastFiefPanelOpen = fiefOpen;
            UpdateTooltipAnchor(fiefOpen);

            KingdomState ownerK = state.GetKingdom(fState.ownerKingdomId);
            LordState ownerL = state.GetLord(fState.ownerLordId);
            _tooltipSwatchImg.color = ownerK != null
                ? ParseHexColor(ownerK.colorHex, BloodlinesUIHelper.MainRed)
                : BloodlinesUIHelper.MutedGrey;

            string fiefTitle = !string.IsNullOrEmpty(fDef.fullName) ? fDef.fullName : fDef.name;
            _tooltipHeaderText.text = $"{fiefTitle}  <size=12><color=#C8C2B8>[{fState.tier}]</color></size>";

            var sb = new StringBuilder(256);
            sb.Append($"<b>Seat:</b> {fDef.DisplayName}  |  <b>Biome:</b> {fDef.biomeName}\n");

            string kName = ownerK != null ? ownerK.name : "Independent";
            string lName = ownerL != null ? (ownerL.isPlayer ? $"<color=#E8C257>{ownerL.name} (You)</color>" : $"{ownerL.name} ({ownerL.houseName})") : "Unclaimed";
            sb.Append($"<b>Realm:</b> {kName}  |  <b>Lord:</b> {lName}\n");

            if (fState.IsOccupied)
            {
                KingdomState occK = state.GetKingdom(fState.occupierKingdomId);
                sb.Append($"<color=#F05A4A><b>OCCUPIED by {(occK != null ? occK.name : "Hostile Force")}</b></color>\n");
            }
            else if (fState.siege != null && fState.siege.active)
            {
                sb.Append($"<color=#F08844><b>UNDER SIEGE</b> — {fState.siege.siegeProgress:0}% (Walls {fState.siege.wallIntegrity:0}%)</color>\n");
            }

            // Local goods
            if (fDef.localGoodIds != null && fDef.localGoodIds.Length > 0)
            {
                sb.Append("<b>Goods:</b> ");
                for (int i = 0; i < fDef.localGoodIds.Length; i++)
                {
                    CongiaGoodDef g = world.GetGood(fDef.localGoodIds[i]);
                    if (g == null) continue;
                    if (i > 0) sb.Append(", ");
                    sb.Append(g.name);
                }
                sb.Append('\n');
            }

            sb.Append($"<b>Garrison:</b> {fState.garrisonStrength}/{fState.maxGarrison}  |  <b>Prosperity:</b> {fState.prosperity:0}  |  <b>Loyalty:</b> {fState.loyalty:0}");
            _tooltipBodyText.text = sb.ToString();
        }

        private void UpdateTooltipAnchor(bool fiefPanelOpen)
        {
            if (_tooltipRt == null) return;
            if (fiefPanelOpen)
            {
                // Shift cleanly to the left of the 442px FiefInspectorPanel so they never overlap
                _tooltipRt.offsetMin = new Vector2(-890f, 64f);
                _tooltipRt.offsetMax = new Vector2(-460f, 244f);
            }
            else
            {
                _tooltipRt.offsetMin = new Vector2(-438f, 64f);
                _tooltipRt.offsetMax = new Vector2(-8f, 244f);
            }
        }

        // =========================================================================
        // QUICK SAVE / LOAD MODAL ACTIONS
        // =========================================================================

        private void ToggleQuickSaveModal()
        {
            if (_saveModalRoot == null) return;
            bool next = !_saveModalRoot.activeSelf;
            _saveModalRoot.SetActive(next);
            if (next)
            {
                _saveModalRoot.transform.SetAsLastSibling();
                if (_saveSlotInput != null && _manager?.State != null)
                {
                    string defName = !string.IsNullOrEmpty(_manager.State.saveName) ? _manager.State.saveName : "quicksave";
                    _saveSlotInput.text = CampaignSaveStore.SanitizeSlotName(defName);
                }
                RefreshQuickSaveModalList();
            }
        }

        private void OnSaveNamedSlotClicked()
        {
            if (_manager == null) return;
            string slot = _saveSlotInput != null ? _saveSlotInput.text.Trim() : string.Empty;
            if (string.IsNullOrEmpty(slot)) slot = "quicksave";
            if (_manager.State != null) _manager.State.saveName = slot;
            _manager.SaveCampaignSlot(slot);
            RefreshQuickSaveModalList();
        }

        private void RefreshQuickSaveModalList()
        {
            ClearChildren(_saveModalListContent);
            CampaignSaveStore store = _manager != null ? _manager.SaveStore : null;
            List<CampaignSaveSlotMeta> slots = store != null ? store.ListSlotMetadata() : new List<CampaignSaveSlotMeta>();

            if (_saveModalEmptyText != null)
                _saveModalEmptyText.gameObject.SetActive(slots.Count == 0);

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;

            for (int i = 0; i < slots.Count; i++)
            {
                CampaignSaveSlotMeta meta = slots[i];
                if (meta == null) continue;
                string slotName = meta.slotName;
                bool isAuto = string.Equals(slotName, CampaignSaveStore.AutosaveSlotName, StringComparison.OrdinalIgnoreCase);

                GameObject row = new GameObject($"QuickSaveRow_{i}");
                row.transform.SetParent(_saveModalListContent, false);
                LayoutElement le = row.AddComponent<LayoutElement>();
                le.preferredHeight = 62f;

                Image bg = row.AddComponent<Image>();
                bg.sprite = _white;
                bg.color = isAuto ? new Color(0.20f, 0.14f, 0.08f, 0.90f) : new Color(0.12f, 0.11f, 0.11f, 0.90f);

                string tag = isAuto ? "<color=#E8C257>[AUTO]</color> " : string.Empty;
                string timeStr = meta.lastWriteUtc > DateTime.MinValue ? meta.lastWriteUtc.ToLocalTime().ToString("MM-dd HH:mm") : "";
                string text = $"{tag}<b>{meta.saveName}</b>  <color=#E8C257>{meta.dateString}</color>\n" +
                              $"<size=12><color=#B0B0B0>{meta.playerName} ({meta.kingdomName})  |  {timeStr}</color></size>";

                BloodlinesUIHelper.CreateText(row.transform, "Info", text, 14, TextAnchor.MiddleLeft,
                    BloodlinesUIHelper.MainWhite,
                    new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(12f, 2f), new Vector2(-206f, -2f),
                    _bodyFont, FontStyle.Normal);

                BloodlinesUIHelper.CreateButton(row.transform, "LoadBtn", "Load", 14, _bodyFont, b3, _white, true,
                    new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-196f, -19f), new Vector2(-106f, 19f),
                    () =>
                    {
                        _saveModalRoot.SetActive(false);
                        _manager?.LoadCampaignSlot(slotName);
                    });

                BloodlinesUIHelper.CreateButton(row.transform, "DelBtn", "Delete", 13, _bodyFont, b1, _white, false,
                    new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-98f, -19f), new Vector2(-10f, 19f),
                    () =>
                    {
                        _manager?.SaveStore?.DeleteSlot(slotName);
                        RefreshQuickSaveModalList();
                    });
            }
        }

        private void OnChronicleRowClicked(int rowIdx)
        {
            if (rowIdx < 0 || rowIdx >= _chronicleRows.Count) return;
            int fid = _chronicleRows[rowIdx].focusFiefId;
            if (fid > 0)
            {
                _manager?.FocusOnFief(fid);
            }
        }

        // =========================================================================
        // HELPERS
        // =========================================================================

        private static float ComputePlayerMonthlyNet(CampaignState state, CongiaWorldBlueprint world, LordState player)
        {
            if (state == null || world == null || player == null) return 0f;
            float net = 0f;
            List<FiefState> owned = state.GetFiefsOwnedByLord(player.id);
            for (int i = 0; i < owned.Count; i++)
            {
                FiefEconomyBreakdown econ = FiefGovernanceSystem.ComputeFiefMonthlyEconomy(state, world, owned[i]);
                net += econ.netLordIncome;
            }
            net -= FiefGovernanceSystem.ComputeArmyMonthlyUpkeep(state, world, player);
            return net;
        }

        private static string GetShortSystemTag(PoliticalSystemType sys)
        {
            switch (sys)
            {
                case PoliticalSystemType.FeudalMonarchy: return "Feudal Monarchy";
                case PoliticalSystemType.ImperialBureaucracy: return "Imperial Bureaucracy";
                case PoliticalSystemType.MerchantRepublic: return "Merchant Republic";
                case PoliticalSystemType.NomadicClanMeritocracy: return "Nomadic Clans";
                default: return sys.ToString();
            }
        }

        private static string GetCategoryColorHex(string category)
        {
            if (string.IsNullOrEmpty(category)) return "#D2D2D2";
            switch (category)
            {
                case "War": return "#F05A4A";
                case "Battle": return "#F07058";
                case "Diplomacy": return "#7EC4F2";
                case "Politics": return "#D496F2";
                case "Trade": return "#6EDB96";
                case "Economy": return "#E8C257";
                case "Building": return "#C8B884";
                case "Military": return "#E89854";
                case "Unrest": return "#FF4D4D";
                default: return "#D2D2D2";
            }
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
