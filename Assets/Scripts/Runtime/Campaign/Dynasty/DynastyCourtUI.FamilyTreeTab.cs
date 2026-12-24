using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace WarGame.Campaign
{
    public partial class DynastyCourtUI
    {
        private void BuildFamilyTreeTab(CampaignState state, RectTransform root)
        {
            // House Selector Bar
            RectTransform bar = CreateBox(root, "HouseBar", 36f, new Color(0.10f, 0.08f, 0.08f, 0.90f));
            bar.anchorMin = new Vector2(0f, 1f);
            bar.anchorMax = new Vector2(1f, 1f);
            bar.offsetMin = new Vector2(0f, -38f);
            bar.offsetMax = Vector2.zero;

            LordState focusedLord = state.GetLord(_focusedHouseLordId) ?? state.GetPlayerLord();
            if (focusedLord != null) _focusedHouseLordId = focusedLord.id;
            string houseTitle = focusedLord != null ? $"{focusedLord.houseName} ({focusedLord.name})" : "Great House";

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesUIHelper.CreateButton(bar, "PrevHouse", "<", 14, _bodyFont, b1, _white, false,
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(8f, -15f), new Vector2(40f, 15f),
                () => CycleFocusedHouse(state, -1));

            BloodlinesUIHelper.CreateText(bar, "HouseLbl", $"<b>{houseTitle}</b>", 16, TextAnchor.MiddleCenter,
                ColGold, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(48f, 0f), new Vector2(-150f, 0f),
                _bodyFont, FontStyle.Bold);

            BloodlinesUIHelper.CreateButton(bar, "NextHouse", ">", 14, _bodyFont, b1, _white, false,
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-146f, -15f), new Vector2(-114f, 15f),
                () => CycleFocusedHouse(state, 1));

            BloodlinesUIHelper.CreateButton(bar, "MyHouseBtn", "My House", 12, _bodyFont, b1, _white,
                _focusedHouseLordId == state.playerLordId,
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-108f, -15f), new Vector2(-8f, 15f),
                () =>
                {
                    _focusedHouseLordId = state.playerLordId;
                    RefreshNow();
                });

            BloodlinesUIHelper.CreateScrollView(root, "TreeScroll", 8f,
                new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0f, 0f), new Vector2(0f, -44f),
                out RectTransform content);

            DynastyCharacter head = focusedLord != null ? state.dynasty.GetHouseHead(focusedLord.id) : null;
            if (head == null)
            {
                Text empty = BloodlinesUIHelper.CreateText(content, "Empty", "No living head found for this house.",
                    14, TextAnchor.MiddleCenter, BloodlinesUIHelper.MutedGrey,
                    Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, _bodyFont, FontStyle.Italic);
                empty.gameObject.AddComponent<LayoutElement>().preferredHeight = 40f;
                return;
            }

            // Collect generations
            var grandparents = new List<DynastyCharacter>();
            var parents = new List<DynastyCharacter>();
            DynastyCharacter father = state.dynasty.GetCharacter(head.fatherCharId);
            DynastyCharacter mother = state.dynasty.GetCharacter(head.motherCharId);
            if (father != null)
            {
                parents.Add(father);
                DynastyCharacter gf = state.dynasty.GetCharacter(father.fatherCharId);
                DynastyCharacter gm = state.dynasty.GetCharacter(father.motherCharId);
                if (gf != null) grandparents.Add(gf);
                if (gm != null) grandparents.Add(gm);
            }
            if (mother != null) parents.Add(mother);

            if (grandparents.Count > 0)
            {
                AddGenerationRow(state, content, "Grandparents", grandparents);
                AddConnectorBar(content);
            }
            if (parents.Count > 0)
            {
                AddGenerationRow(state, content, "Parents", parents);
                AddConnectorBar(content);
            }

            // Head + Spouse + Siblings
            var midRow = new List<DynastyCharacter> { head };
            if (head.spouseCharId > 0)
            {
                DynastyCharacter sp = state.dynasty.GetCharacter(head.spouseCharId);
                if (sp != null) midRow.Add(sp);
            }
            if (head.siblingCharIds != null)
            {
                for (int i = 0; i < head.siblingCharIds.Count; i++)
                {
                    DynastyCharacter sib = state.dynasty.GetCharacter(head.siblingCharIds[i]);
                    if (sib != null && !midRow.Contains(sib)) midRow.Add(sib);
                }
            }
            AddGenerationRow(state, content, "Current Generation (Head, Spouse & Siblings)", midRow);

            // Children & Bastards
            var children = new List<DynastyCharacter>();
            if (head.childCharIds != null)
            {
                for (int i = 0; i < head.childCharIds.Count; i++)
                {
                    DynastyCharacter ch = state.dynasty.GetCharacter(head.childCharIds[i]);
                    if (ch != null && !children.Contains(ch)) children.Add(ch);
                }
            }
            for (int i = 0; i < state.dynasty.characters.Count; i++)
            {
                DynastyCharacter ch = state.dynasty.characters[i];
                if (ch != null && (ch.trueFatherCharId == head.charId) && !children.Contains(ch))
                    children.Add(ch);
            }

            if (children.Count > 0)
            {
                AddConnectorBar(content);
                AddGenerationRow(state, content, "Children & Heirs", children);
            }
        }

        private void AddGenerationRow(CampaignState state, Transform parent, string genLabel, List<DynastyCharacter> chars)
        {
            Text hdr = BloodlinesUIHelper.CreateText(parent, $"GenHdr_{genLabel}", $"<b>{genLabel}</b>",
                12, TextAnchor.MiddleLeft, ColGold, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                _bodyFont, FontStyle.Bold);
            hdr.gameObject.AddComponent<LayoutElement>().preferredHeight = 20f;

            RectTransform row = CreateBox(parent, $"GenRow_{genLabel}", 96f, new Color(0.06f, 0.055f, 0.055f, 0.45f));
            HorizontalLayoutGroup hlg = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 8f;
            hlg.padding = new RectOffset(6, 6, 4, 4);
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = true;

            DynastyCharacter playerHead = state.dynasty.GetHouseHead(state.playerLordId);
            for (int i = 0; i < chars.Count; i++)
            {
                DynastyCharacter c = chars[i];
                if (c == null) continue;
                bool selected = c.charId == _selectedCharId;
                Color bgCol = selected ? new Color(0.28f, 0.08f, 0.08f, 0.96f)
                    : (c.isAlive ? new Color(0.13f, 0.11f, 0.11f, 0.92f) : new Color(0.08f, 0.08f, 0.08f, 0.80f));

                RectTransform card = CreateBox(row, $"Node_{c.charId}", 0f, bgCol);
                LayoutElement le = card.gameObject.AddComponent<LayoutElement>();
                le.preferredWidth = 178f;
                le.minWidth = 152f;

                Button btn = card.gameObject.AddComponent<Button>();
                int cid = c.charId;
                btn.onClick.AddListener(() =>
                {
                    _selectedCharId = cid;
                    RefreshNow();
                });

                // House crest color strip
                GameObject strip = new GameObject("CrestStrip");
                strip.transform.SetParent(card, false);
                RectTransform sRt = strip.AddComponent<RectTransform>();
                sRt.anchorMin = new Vector2(0f, 0f);
                sRt.anchorMax = new Vector2(0f, 1f);
                sRt.offsetMin = Vector2.zero;
                sRt.offsetMax = new Vector2(6f, 0f);
                Image sImg = strip.AddComponent<Image>();
                sImg.sprite = _white;
                sImg.color = ParseColor(c.bannerColorHex, BloodlinesUIHelper.MainRed);
                sImg.raycastTarget = false;

                var badges = new List<string>();
                if (!c.isAlive) badges.Add("<color=#999999>[Dead]</color>");
                else if (c.lordId > 0) badges.Add("<color=#E8C257>[Head]</color>");
                if (c.isHeir) badges.Add("<color=#78D872>[Heir]</color>");
                if (c.isBastard) badges.Add("<color=#F078A8>[Bastard]</color>");
                if (c.isLegitimized) badges.Add("<color=#7EC4F2>[Legit.]</color>");

                if (playerHead != null)
                {
                    CharacterBond b = state.dynasty.FindBond(playerHead.charId, c.charId);
                    if (b != null)
                    {
                        if (b.HasBond(BondType.Spouse)) badges.Add("<color=#E8C257>[Spouse]</color>");
                        if (b.HasBond(BondType.Lover)) badges.Add("<color=#F078A8>[Lover]</color>");
                    }
                }

                string txt = $"<b>{c.firstName}</b> ({c.age})\n<size=10>{c.houseName}</size>\n<size=10>{string.Join(" ", badges)}</size>";
                Text lbl = BloodlinesUIHelper.CreateText(card, "Txt", txt, 12, TextAnchor.UpperLeft,
                    c.isAlive ? BloodlinesUIHelper.MainWhite : BloodlinesUIHelper.MutedGrey,
                    Vector2.zero, Vector2.one, new Vector2(12f, 6f), new Vector2(-6f, -6f),
                    _bodyFont, FontStyle.Normal);
                lbl.raycastTarget = false;
            }
        }

        private void AddConnectorBar(Transform parent)
        {
            RectTransform bar = CreateBox(parent, "ConnectorBar", 12f, new Color(0.58f, 0.44f, 0.22f, 0.35f));
            Text arrow = BloodlinesUIHelper.CreateText(bar, "Arrow", "▼", 10, TextAnchor.MiddleCenter,
                ColGold, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, _bodyFont, FontStyle.Normal);
            arrow.raycastTarget = false;
        }

        private void CycleFocusedHouse(CampaignState state, int dir)
        {
            if (state?.lords == null || state.lords.Count == 0) return;
            int idx = 0;
            for (int i = 0; i < state.lords.Count; i++)
            {
                if (state.lords[i] != null && state.lords[i].id == _focusedHouseLordId)
                {
                    idx = i;
                    break;
                }
            }
            idx = (idx + dir + state.lords.Count) % state.lords.Count;
            _focusedHouseLordId = state.lords[idx].id;
            RefreshNow();
        }
    }
}
