using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace WarGame.Campaign
{
    public partial class DynastyCourtUI
    {
        private static readonly string[] CourtFilters = { "All", "My Realm", "House Heads", "Unmarried", "Rivals/Lovers" };

        private void BuildCourtBondsTab(CampaignState state, RectTransform root)
        {
            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;

            // Filter Bar
            RectTransform bar = CreateBox(root, "FilterBar", 34f, new Color(0.10f, 0.08f, 0.08f, 0.88f));
            bar.anchorMin = new Vector2(0f, 1f);
            bar.anchorMax = new Vector2(1f, 1f);
            bar.offsetMin = new Vector2(0f, -36f);
            bar.offsetMax = Vector2.zero;

            HorizontalLayoutGroup hlg = bar.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 6f;
            hlg.padding = new RectOffset(6, 6, 4, 4);
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;

            for (int i = 0; i < CourtFilters.Length; i++)
            {
                string f = CourtFilters[i];
                BloodlinesUIHelper.CreateButton(bar, $"Filter_{f}", f, 12, _bodyFont, b1, _white, _courtFilter == f,
                    Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, () =>
                    {
                        _courtFilter = f;
                        RefreshNow();
                    });
            }

            BloodlinesUIHelper.CreateScrollView(root, "CourtScroll", 6f,
                new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0f, 0f), new Vector2(0f, -42f),
                out RectTransform content);

            LordState player = state.GetPlayerLord();
            DynastyCharacter pHead = player != null ? state.dynasty.GetHouseHead(player.id) : null;
            int shown = 0;

            for (int i = 0; i < state.dynasty.characters.Count && shown < 65; i++)
            {
                DynastyCharacter c = state.dynasty.characters[i];
                if (c == null || !c.isAlive) continue;
                if (pHead != null && c.charId == pHead.charId) continue;

                CharacterBond bond = pHead != null ? state.dynasty.FindBond(pHead.charId, c.charId) : null;
                if (!MatchesCourtFilter(c, player, bond)) continue;

                shown++;
                RectTransform row = CreateBox(content, $"Row_{c.charId}", 70f,
                    c.charId == _selectedCharId ? new Color(0.24f, 0.08f, 0.08f, 0.94f) : new Color(0.11f, 0.10f, 0.10f, 0.90f));

                int cid = c.charId;
                Button rowBtn = row.gameObject.AddComponent<Button>();
                rowBtn.onClick.AddListener(() =>
                {
                    _selectedCharId = cid;
                    RefreshNow();
                });

                // Crest swatch
                GameObject sw = new GameObject("Swatch");
                sw.transform.SetParent(row, false);
                RectTransform sRt = sw.AddComponent<RectTransform>();
                sRt.anchorMin = new Vector2(0f, 0f);
                sRt.anchorMax = new Vector2(0f, 1f);
                sRt.offsetMin = Vector2.zero;
                sRt.offsetMax = new Vector2(6f, 0f);
                Image sImg = sw.AddComponent<Image>();
                sImg.sprite = _white;
                sImg.color = ParseColor(c.bannerColorHex, BloodlinesUIHelper.MainRed);
                sImg.raycastTarget = false;

                KingdomState k = state.GetKingdom(c.kingdomId);
                string role = c.lordId > 0 ? "[Head]" : (c.isHeir ? "[Heir]" : "");
                string tags = (bond?.bondTypes != null && bond.bondTypes.Count > 0) ? string.Join(", ", bond.bondTypes) : "";
                string info = $"<b>{c.FullName}</b> {role}  <size=11>({c.gender}, {c.age}y, {k?.name ?? "?"})</size>\n" +
                              $"<size=11><color=#7EC4F2>{BondAndTraitEngine.GetTraitSummary(c)}</color>  <color=#E8C257>{tags}</color></size>";
                Text lbl = BloodlinesUIHelper.CreateText(row, "Info", info, 12, TextAnchor.UpperLeft,
                    BloodlinesUIHelper.MainWhite, new Vector2(0f, 0.35f), new Vector2(0.64f, 1f),
                    new Vector2(12f, 0f), new Vector2(-4f, -4f), _bodyFont, FontStyle.Normal);
                lbl.raycastTarget = false;

                // Mini 5-axis summary
                string axes = $"Aff {bond?.affection ?? 0:+0;-0;0}  |  Tru {bond?.trust ?? 0:+0;-0;0}  |  " +
                              $"Res {bond?.respect ?? 0:+0;-0;0}  |  Fear {bond?.fear ?? 0}  |  Riv {bond?.rivalry ?? 0}";
                Text axLbl = BloodlinesUIHelper.CreateText(row, "Axes", axes, 11, TextAnchor.MiddleLeft,
                    BloodlinesUIHelper.MutedGrey, new Vector2(0f, 0f), new Vector2(0.64f, 0.36f),
                    new Vector2(12f, 2f), new Vector2(-4f, 0f), _bodyFont, FontStyle.Normal);
                axLbl.raycastTarget = false;

                // Quick action buttons
                BloodlinesUIHelper.CreateButton(row, "Flirt", "Flirt", 11, _bodyFont, b1, _white, false,
                    new Vector2(0.65f, 0.52f), new Vector2(0.81f, 0.90f), new Vector2(2f, 0f), new Vector2(-2f, 0f),
                    () => RunQuickCourtAction(cid, "Flirt"));

                BloodlinesUIHelper.CreateButton(row, "Befriend", "Befriend", 11, _bodyFont, b1, _white, false,
                    new Vector2(0.82f, 0.52f), new Vector2(0.99f, 0.90f), new Vector2(2f, 0f), new Vector2(-2f, 0f),
                    () => RunQuickCourtAction(cid, "Befriend"));

                BloodlinesUIHelper.CreateButton(row, "Insult", "Insult", 11, _bodyFont, b1, _white, false,
                    new Vector2(0.65f, 0.10f), new Vector2(0.81f, 0.48f), new Vector2(2f, 0f), new Vector2(-2f, 0f),
                    () => RunQuickCourtAction(cid, "Insult"));

                BloodlinesUIHelper.CreateButton(row, "Marry", "Marry", 11, _bodyFont, b1, _white, false,
                    new Vector2(0.82f, 0.10f), new Vector2(0.99f, 0.48f), new Vector2(2f, 0f), new Vector2(-2f, 0f),
                    () =>
                    {
                        if (pHead != null) _proposalCharAId = pHead.charId;
                        _proposalCharBId = cid;
                        _activeTab = DynastyTab.MarriagesAndBall;
                        RefreshNow();
                    });
            }
        }

        private bool MatchesCourtFilter(DynastyCharacter c, LordState player, CharacterBond bond)
        {
            switch (_courtFilter)
            {
                case "My Realm": return player != null && c.kingdomId == player.kingdomId;
                case "House Heads": return c.lordId > 0;
                case "Unmarried": return c.spouseCharId <= 0 && c.age >= 16;
                case "Rivals/Lovers":
                    return bond != null && (bond.HasBond(BondType.Lover) || bond.HasBond(BondType.Rival) ||
                                            bond.HasBond(BondType.Nemesis) || bond.HasBond(BondType.Betrayer));
                default: return true;
            }
        }
    }
}
