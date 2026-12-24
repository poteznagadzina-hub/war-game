using UnityEngine;
using UnityEngine.UI;

namespace WarGame.Campaign
{
    public partial class DynastyCourtUI
    {
        private static readonly string[] DramaFilters = { "All", "Marriage", "Ball", "Affair", "Intrigue", "Succession", "Divorce", "Feud" };

        private void BuildDramaLogTab(CampaignState state, RectTransform root)
        {
            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;

            RectTransform bar = CreateBox(root, "DramaFilterBar", 34f, new Color(0.10f, 0.08f, 0.08f, 0.88f));
            bar.anchorMin = new Vector2(0f, 1f);
            bar.anchorMax = new Vector2(1f, 1f);
            bar.offsetMin = new Vector2(0f, -36f);
            bar.offsetMax = Vector2.zero;

            HorizontalLayoutGroup hlg = bar.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 4f;
            hlg.padding = new RectOffset(6, 6, 4, 4);
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;

            for (int i = 0; i < DramaFilters.Length; i++)
            {
                string f = DramaFilters[i];
                BloodlinesUIHelper.CreateButton(bar, $"DFilter_{f}", f, 11, _bodyFont, b1, _white, _dramaFilter == f,
                    Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, () =>
                    {
                        _dramaFilter = f;
                        RefreshNow();
                    });
            }

            BloodlinesUIHelper.CreateScrollView(root, "DramaScroll", 5f,
                new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0f, 0f), new Vector2(0f, -42f),
                out RectTransform content);

            int shown = 0;
            for (int i = state.dynasty.dramaLog.Count - 1; i >= 0; i--)
            {
                DramaEventEntry e = state.dynasty.dramaLog[i];
                if (e == null) continue;
                if (_dramaFilter != "All" && e.category != _dramaFilter) continue;
                shown++;

                Color accent = e.severity >= 3 ? ColRed : (e.severity == 2 ? ColGold : ColBlue);
                RectTransform row = CreateBox(content, $"Drama_{e.eventId}", 50f, new Color(0.10f, 0.09f, 0.09f, 0.90f));

                GameObject strip = new GameObject("SeverityStrip");
                strip.transform.SetParent(row, false);
                RectTransform sRt = strip.AddComponent<RectTransform>();
                sRt.anchorMin = new Vector2(0f, 0f);
                sRt.anchorMax = new Vector2(0f, 1f);
                sRt.offsetMin = Vector2.zero;
                sRt.offsetMax = new Vector2(5f, 0f);
                Image sImg = strip.AddComponent<Image>();
                sImg.sprite = _white;
                sImg.color = accent;
                sImg.raycastTarget = false;

                string txt = $"<b>[{e.category}]</b> <color=#E8C257>{e.dateString}</color> — <b>{e.headline}</b>\n<size=11>{e.details}</size>";
                BloodlinesUIHelper.CreateText(row, "Txt", txt, 12, TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                    Vector2.zero, Vector2.one, new Vector2(12f, 2f), new Vector2(-10f, -2f), _bodyFont, FontStyle.Normal);

                if (e.primaryCharId > 0)
                {
                    int pid = e.primaryCharId;
                    Button btn = row.gameObject.AddComponent<Button>();
                    btn.onClick.AddListener(() => { _selectedCharId = pid; RefreshNow(); });
                }
            }

            if (shown == 0)
                AddSimpleLine(content, "No drama entries match this filter.", 28f);
        }
    }
}
