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
        // REFRESH: TAB 2 — LORDS, FACTIONS & SOVEREIGNTY
        // =====================================================================

        private void RefreshTab2LordsFactionsSovereignty(CampaignState state, CongiaWorldBlueprint world, LordState player, KingdomState kingdom)
        {
            // 1. Peer Lord Roster
            ClearChildren(_lordsContent);
            List<LordState> peers = state.GetLordsInKingdom(kingdom.id);
            peers.Sort((a, b) =>
            {
                if (a.isRuler != b.isRuler) return b.isRuler.CompareTo(a.isRuler);
                if (a.isPlayer != b.isPlayer) return b.isPlayer.CompareTo(a.isPlayer);
                int fc = state.GetFiefsOwnedByLord(b.id).Count.CompareTo(state.GetFiefsOwnedByLord(a.id).Count);
                if (fc != 0) return fc;
                return a.id.CompareTo(b.id);
            });

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;

            for (int i = 0; i < peers.Count; i++)
            {
                LordState peer = peers[i];
                if (peer == null) continue;

                int fiefs = state.GetFiefsOwnedByLord(peer.id).Count;
                int power = peer.army != null ? Mathf.RoundToInt(peer.army.GetCombatPower()) : 0;
                int rel = peer.GetRelation(player.id);
                string relHex = rel >= 20 ? "#66DD77" : (rel <= -20 ? "#EE5555" : "#CCCCCC");
                string facName = GetFactionName(kingdom, peer.factionId);

                RectTransform row = CreateCardRow(_lordsContent, $"LordRow_{peer.id}", 70f, redOutline: peer.isPlayer || peer.isRuler);

                // Banner swatch
                GameObject sw = new GameObject("Banner");
                sw.transform.SetParent(row, false);
                RectTransform swRt = sw.AddComponent<RectTransform>();
                swRt.anchorMin = new Vector2(0f, 0.5f);
                swRt.anchorMax = new Vector2(0f, 0.5f);
                swRt.offsetMin = new Vector2(10f, -20f);
                swRt.offsetMax = new Vector2(22f, 20f);
                Image swImg = sw.AddComponent<Image>();
                swImg.sprite = _white;
                swImg.color = ParseHexColor(peer.bannerColorHex, BloodlinesUIHelper.GoldAccent);

                string badge = peer.isRuler ? " <color=#E8C257>[SOVEREIGN]</color>" : (peer.isPlayer ? " <color=#66DD77>[YOU]</color>" : string.Empty);
                string info =
                    $"<b>{peer.FullTitle(kingdom.politicalSystem)}</b>{badge}\n" +
                    $"<color=#C0C0C0>Fiefs: {fiefs}  |  Power: {power}  |  {peer.personality}  |  Faction: {facName}</color>" +
                    (peer.isPlayer ? "" : $"  |  Rel: <color={relHex}>{rel:+0;-0;0}</color>");

                float rightAnchor = peer.isPlayer ? 0.84f : 0.62f;
                BloodlinesUIHelper.CreateText(row, "Info", info, 13, TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                    new Vector2(0f, 0f), new Vector2(rightAnchor, 1f), new Vector2(30f, 4f), new Vector2(-6f, -4f),
                    _bodyFont, FontStyle.Normal);

                int profileLordId = peer.id;
                float profMin = peer.isPlayer ? 0.85f : 0.63f;
                float profMax = peer.isPlayer ? 0.985f : 0.755f;
                BloodlinesUIHelper.CreateButton(row, $"Profile_{profileLordId}", "Profile", 12, _bodyFont, b1, _white, false,
                    new Vector2(profMin, 0.16f), new Vector2(profMax, 0.84f), Vector2.zero, Vector2.zero,
                    () => _manager?.OpenCharacterSheet(profileLordId));

                if (!peer.isPlayer)
                {
                    int targetId = peer.id;
                    StyledButton lobbyBtn = BloodlinesUIHelper.CreateButton(row, $"Lobby_{targetId}", "Lobby\n<size=11>(150u + 10 Inf)</size>", 12, _bodyFont, b1, _white, false,
                        new Vector2(0.765f, 0.12f), new Vector2(0.985f, 0.88f), Vector2.zero, Vector2.zero,
                        () =>
                        {
                            if (PoliticsSystem.LobbyLord(state, player.id, targetId, 150f, 10f, out string reason))
                                _manager.NotifyStateChanged(reason);
                            SetStatus(reason);
                            RefreshNow();
                        });
                    lobbyBtn.button.interactable = player.gold >= 150f && player.influence >= 10f;
                }
            }

            // 2. Factions Panel
            string myFac = GetFactionName(kingdom, player.factionId);
            _myFactionText.text = player.factionId > 0
                ? $"Current Faction: <color=#66DD77>{myFac}</color>"
                : "Current Faction: <color=#A8A8A8>Unaligned</color>";
            _leaveFactionBtn.button.interactable = player.factionId > 0;

            ClearChildren(_factionsListContent);
            FactionType[] allFacTypes =
            {
                FactionType.WarParty,
                FactionType.MerchantGuild,
                FactionType.ReformistLeague,
                FactionType.IndependenceLeague,
                FactionType.ClaimantFaction
            };
            string[] facHints =
            {
                "Favors aggressive wars & territorial expansion.",
                "Backs Trade Pacts, low tariffs & Senate bids.",
                "Supports Political System reforms in Council.",
                "Allied lords secede with you upon Independence!",
                "Rallies peers to back your Claim to the Throne."
            };

            BloodlinesButtonSprites b2 = _theme != null ? _theme.button2 : default;
            for (int i = 0; i < allFacTypes.Length; i++)
            {
                FactionType ft = allFacTypes[i];
                PoliticalFaction existing = FindFactionByType(kingdom, ft);
                bool isMember = existing != null && player.factionId == existing.factionId;
                int members = existing != null && existing.memberLordIds != null ? existing.memberLordIds.Count : 0;
                bool blockedForRuler = player.isRuler && (ft == FactionType.IndependenceLeague || ft == FactionType.ClaimantFaction);

                string verb = isMember ? "[MEMBER]" : (existing != null ? $"Join ({members})" : "Found");
                string lbl = $"<b>{CampaignEnumHelpers.GetFactionTypeLabel(ft)}</b> — <color=#E8C257>{verb}</color>\n<size=11><color=#BDBDBD>{facHints[i]}</color></size>";

                StyledButton fb = BloodlinesUIHelper.CreateButton(_factionsListContent, $"FacBtn_{i}", lbl, 13, _bodyFont, b2, _white, isMember,
                    Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                    () =>
                    {
                        if (PoliticsSystem.CreateOrJoinFaction(state, player.id, ft, null, out string reason))
                            _manager.NotifyStateChanged(reason);
                        SetStatus(reason);
                        RefreshNow();
                    });
                fb.button.interactable = !isMember && !blockedForRuler;
                SetRowHeight(fb.button.gameObject, 50f);
            }

            // 3. Sovereignty Panel
            if (player.isRuler)
            {
                _sovereigntyHeaderText.text = $"You reign as {CampaignEnumHelpers.GetRankTitle(player.rank, kingdom.politicalSystem)} of {kingdom.name}.";
                _throneSupportText.text = "Crown Authority: Sovereign (Full diplomatic & veto prerogatives)";
                _throneSupportFill.fillAmount = 1f;
                _claimThroneBtn.label.text = "Reigning Ruler";
                _claimThroneBtn.button.interactable = false;
                _declareIndBtn.button.interactable = false;
                _independenceNameInput.interactable = false;
                _sovereigntyNoteText.text = "As Sovereign, you execute wars, peace treaties, tariffs, and trade pacts directly from the Diplomacy screen.";
            }
            else
            {
                float ratio = PoliticsSystem.GetThroneSupportRatio(state, player.id, out int supporters, out int totalPeers);
                int pct = Mathf.RoundToInt(ratio * 100f);
                bool peaceful = ratio > 0.60f;
                int ownedCount = state.GetFiefsOwnedByLord(player.id).Count;

                _sovereigntyHeaderText.text = $"Vassal of {kingdom.name} ({ownedCount} owned fief{(ownedCount == 1 ? "" : "s")})";
                _throneSupportText.text = $"Throne Support: <color={(peaceful ? "#66DD77" : "#E8C257")}>{pct}%</color> ({supporters}/{totalPeers} peers) — {(peaceful ? "Peaceful takeover ready!" : ">60% peaceful, else Duel!")}";
                _throneSupportFill.fillAmount = Mathf.Clamp01(ratio);

                _claimThroneBtn.label.text = kingdom.politicalSystem == PoliticalSystemType.MerchantRepublic
                    ? "Run for Doge"
                    : "Claim Throne";
                _claimThroneBtn.button.interactable = true;

                _independenceNameInput.interactable = ownedCount > 0;
                _declareIndBtn.button.interactable = ownedCount > 0;

                PoliticalFaction myInd = FindFactionById(kingdom, player.factionId);
                int rebelAllies = (myInd != null && myInd.factionType == FactionType.IndependenceLeague)
                    ? Mathf.Max(0, myInd.memberLordIds.Count - 1)
                    : 0;
                _sovereigntyNoteText.text = rebelAllies > 0
                    ? $"Declaring Independence will pull {rebelAllies} Independence League ally lord(s) into your new kingdom and trigger an Independence War with {kingdom.name}!"
                    : $"Lobby peers or join the Independence League before seceding. Declaring Independence immediately starts war with {kingdom.name}.";
            }
        }

        private void OnLeaveFactionClicked()
        {
            if (_manager == null || _manager.State == null) return;
            LordState player = _manager.State.GetPlayerLord();
            if (player == null) return;

            if (PoliticsSystem.LeaveFaction(_manager.State, player.id))
            {
                _manager.NotifyStateChanged("Left political faction.");
                SetStatus("You have left your political faction.");
                RefreshNow();
            }
        }

        private void OnClaimThroneClicked()
        {
            if (_manager == null || _manager.State == null || _manager.World == null) return;
            CampaignState state = _manager.State;
            LordState player = state.GetPlayerLord();
            if (player == null) return;

            if (PoliticsSystem.ClaimThrone(state, _manager.World, player.id, out string reason))
            {
                _manager.NotifyStateChanged(reason);
                if (state.hasActiveEncounter && state.activeEncounter != null && !state.activeEncounter.resolved)
                {
                    Close();
                    EnsureEncounterModalShown();
                    return;
                }
                SetStatus(reason);
                RefreshNow();
            }
            else
            {
                SetStatus(reason);
                RefreshNow();
            }
        }

        private void OnDeclareIndependenceClicked()
        {
            if (_manager == null || _manager.Sim == null) return;
            string customName = _independenceNameInput != null ? _independenceNameInput.text : string.Empty;

            if (_manager.Sim.DeclareIndependence(customName, out int newKingdomId, out string reason))
            {
                _manager.NotifyStateChanged(reason);
                SetStatus(reason);
                if (_independenceNameInput != null)
                    _independenceNameInput.SetTextWithoutNotify(string.Empty);
                RefreshNow();
            }
            else
            {
                SetStatus(reason);
                RefreshNow();
            }
        }

        private void EnsureEncounterModalShown()
        {
            if (_manager == null || _manager.Sim == null || _manager.State == null) return;
            if (!_manager.State.hasActiveEncounter) return;
            _manager.Sim.SetPaused(true);
            if (_manager.EncounterModal != null && !_manager.EncounterModal.IsOpen)
            {
                CampaignBattleContext ctx = _manager.Sim.BuildActiveEncounterContext();
                if (ctx != null)
                    _manager.EncounterModal.ShowEncounter(ctx);
            }
        }

        // =====================================================================
        // HELPERS
        // =====================================================================

        private static string GetDetailedPoliticalSystemRules(PoliticalSystemType system)
        {
            switch (system)
            {
                case PoliticalSystemType.FeudalMonarchy:
                    return "Land Distribution: Feudal Council Vote (10 days). Peers vote weighted by Influence, Rank & war contribution.\n" +
                           "Sovereign Power: Ruler may invoke Royal Veto to award a fief directly (-18 relation with overruled voters).";
                case PoliticalSystemType.ImperialBureaucracy:
                    return "Land Distribution: Imperial Decree & Petitions (10 days). Ranked by Imperial Merit + Crown Relation + Petitions + Imperial Charters.\n" +
                           "Progression: Build Courthouses & hold fiefs to accumulate monthly Imperial Merit and outrank rivals.";
                case PoliticalSystemType.MerchantRepublic:
                    return "Land Distribution: Senatorial Sealed Auction (10 days). Bid uncia + Influence + Trade Charter & Faction bonuses.\n" +
                           "Treasury Rule: Winning gold enters the State Treasury; 100% of losing bids are refunded! Doge elected every 4 years (+20% trade income).";
                case PoliticalSystemType.NomadicClanMeritocracy:
                    return "Land Distribution: Right of Conquest! Conquerors seize annexed fiefs immediately with no council delay.\n" +
                           "Clan Domain Limit: Hold up to (2 + Renown / 35) fiefs; exceeding this limit provokes rival Clan Challenges (Duel, Blood-Tribute, or Cede).";
                default:
                    return CampaignEnumHelpers.GetPoliticalSystemSummary(system);
            }
        }

        private static string GetFactionName(KingdomState kingdom, int factionId)
        {
            PoliticalFaction f = FindFactionById(kingdom, factionId);
            return f != null ? f.name : "Unaligned";
        }

        private static PoliticalFaction FindFactionById(KingdomState kingdom, int factionId)
        {
            if (kingdom == null || kingdom.factions == null || factionId <= 0) return null;
            for (int i = 0; i < kingdom.factions.Count; i++)
            {
                if (kingdom.factions[i] != null && kingdom.factions[i].factionId == factionId)
                    return kingdom.factions[i];
            }
            return null;
        }

        private static PoliticalFaction FindFactionByType(KingdomState kingdom, FactionType type)
        {
            if (kingdom == null || kingdom.factions == null) return null;
            for (int i = 0; i < kingdom.factions.Count; i++)
            {
                if (kingdom.factions[i] != null && kingdom.factions[i].factionType == type)
                    return kingdom.factions[i];
            }
            return null;
        }

        private RectTransform CreateCardRow(Transform parent, string name, float height, bool redOutline)
        {
            RectTransform rt = BloodlinesUIHelper.CreatePanel(parent, name, _theme, _white,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, useMainMenuFrame: false, redOutline: redOutline);
            SetRowHeight(rt.gameObject, height);
            return rt;
        }

        private RectTransform CreateInnerStrip(Transform parent, string name, float bottomOffset, float topOffset, Color bgCol)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.015f, 1f);
            rt.anchorMax = new Vector2(0.985f, 1f);
            rt.offsetMin = new Vector2(0f, bottomOffset);
            rt.offsetMax = new Vector2(0f, topOffset);
            Image img = go.AddComponent<Image>();
            img.sprite = _white;
            img.color = bgCol;
            return rt;
        }

        private static void SetRowHeight(GameObject go, float height)
        {
            LayoutElement le = go.GetComponent<LayoutElement>();
            if (le == null) le = go.AddComponent<LayoutElement>();
            le.minHeight = height;
            le.preferredHeight = height;
            RectTransform rt = go.GetComponent<RectTransform>();
            if (rt != null)
                rt.sizeDelta = new Vector2(rt.sizeDelta.x, height);
        }

        private static GameObject CreateStretchContainer(Transform parent, string name)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            return go;
        }

        private void SetStatus(string msg)
        {
            if (_statusText != null)
                _statusText.text = msg ?? string.Empty;
            _statusTimer = string.IsNullOrEmpty(msg) ? 0f : 6f;
        }

        private static Color ParseHexColor(string hex, Color fallback)
        {
            if (!string.IsNullOrEmpty(hex) && ColorUtility.TryParseHtmlString(hex, out Color parsed))
                return parsed;
            return fallback;
        }

        private static bool IsTypingInInputField()
        {
            if (EventSystem.current == null || EventSystem.current.currentSelectedGameObject == null)
                return false;
            return EventSystem.current.currentSelectedGameObject.GetComponent<InputField>() != null;
        }

        private static void ClearChildren(Transform parent)
        {
            if (parent == null) return;
            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                Transform child = parent.GetChild(i);
                child.gameObject.SetActive(false);
                child.SetParent(null, false);
                Destroy(child.gameObject);
            }
        }
    }
}
