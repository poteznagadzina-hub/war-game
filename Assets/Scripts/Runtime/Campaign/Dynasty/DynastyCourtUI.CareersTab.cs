using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace WarGame.Campaign
{
    public partial class DynastyCourtUI
    {
        private void BuildCareersTab(CampaignState state, RectTransform root)
        {
            BloodlinesUIHelper.CreateScrollView(root, "CareersScroll", 8f,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, out RectTransform content);

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;
            DynastyCharacter pHead = state.dynasty.GetHouseHead(state.playerLordId);

            AddSectionHeader(content, "Adult Careers (Ages 16+: Warrior, Scientist, Writer)");
            var members = new List<DynastyCharacter>();
            if (pHead != null && state.dynasty.characters != null)
            {
                for (int i = 0; i < state.dynasty.characters.Count; i++)
                {
                    DynastyCharacter ch = state.dynasty.characters[i];
                    if (ch == null || !ch.isAlive || ch.charId == pHead.charId) continue;
                    bool isMember = (pHead.childCharIds != null && pHead.childCharIds.Contains(ch.charId))
                                    || ch.originHouseLordId == state.playerLordId;
                    if (isMember) members.Add(ch);
                }
            }

            if (members.Count == 0)
            {
                AddSimpleLine(content, "No living adult family members in your house yet.", 26f);
            }
            else
            {
                ChildCareer[] careers = { ChildCareer.None, ChildCareer.Warrior, ChildCareer.Scientist, ChildCareer.Writer };
                for (int i = 0; i < members.Count; i++)
                {
                    DynastyCharacter ch = members[i];
                    int cid = ch.charId;
                    RectTransform row = CreateBox(content, $"Career_{cid}", 64f, new Color(0.12f, 0.10f, 0.12f, 0.92f));
                    BloodlinesUIHelper.CreateText(row, "Info",
                        $"<b>{ch.firstName}</b> ({ch.age}y)  •  Career: <color=#E8C257>{ch.career}</color>  •  XP: {ch.careerXp:0}  •  Edu: {ch.education:0} ({UniversityCatalog.GetDegreeLabel(ch.degree)})  •  Ren: {ch.renown:0.#}",
                        11, TextAnchor.UpperLeft, BloodlinesUIHelper.MainWhite,
                        new Vector2(0f, 0.50f), new Vector2(1f, 1f), new Vector2(10f, 0f), new Vector2(-10f, -6f), _bodyFont, FontStyle.Normal);

                    for (int c = 0; c < careers.Length; c++)
                    {
                        ChildCareer cr = careers[c];
                        float x0 = c * 0.25f;
                        BloodlinesUIHelper.CreateButton(row, $"Car_{cr}", cr.ToString(), 10, _bodyFont, ch.career == cr ? b3 : b1, _white, ch.career == cr,
                            new Vector2(x0 + 0.01f, 0.10f), new Vector2(x0 + 0.24f, 0.45f), Vector2.zero, Vector2.zero,
                            () =>
                            {
                                CareerAndWorksEngine.SetCareer(state, cid, cr, out string msg);
                                SetFeedback(msg);
                            });
                    }
                }
            }

            AddSectionHeader(content, "Published Works & Scientific Discoveries");
            if (state.dynasty.publishedWorks == null || state.dynasty.publishedWorks.Count == 0)
            {
                AddSimpleLine(content, "No works published yet. Assign an adult Scientist or Writer to generate renown & royalties every 180 days.", 28f);
                return;
            }

            for (int i = state.dynasty.publishedWorks.Count - 1; i >= 0; i--)
            {
                PublishedWorkRecord w = state.dynasty.publishedWorks[i];
                if (w == null) continue;
                DynastyCharacter author = state.dynasty.GetCharacter(w.authorCharId);
                RectTransform wRow = CreateBox(content, $"Work_{w.workId}", 50f, new Color(0.11f, 0.10f, 0.09f, 0.92f));
                string qCol = w.qualityLabel == "Masterpiece" ? "#E8C257" : (w.qualityLabel == "Notable" ? "#8CD97A" : "#CCCCCC");
                BloodlinesUIHelper.CreateText(wRow, "Txt",
                    $"<b>\"{w.title}\"</b>  <color={qCol}>[{w.qualityLabel} {w.career}]</color>  —  {author?.firstName ?? "Unknown"} ({w.dateString})\n" +
                    $"<size=10>+{w.renownAwarded:0.#} Renown  •  +{w.goldAwarded:0} uncia  {(string.IsNullOrEmpty(w.kingdomBuff) ? "" : $"•  <color=#80E0FF>{w.kingdomBuff}</color>")}</size>",
                    11, TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                    Vector2.zero, Vector2.one, new Vector2(10f, 2f), new Vector2(-10f, -2f), _bodyFont, FontStyle.Normal);
            }
        }
    }
}
