using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace WarGame.Campaign
{
    public partial class WarhostRecruitmentUI
    {
        private GameObject _memorialOverlay;
        private RectTransform _memorialContent;
        private Text _memorialSummaryText;

        private void BuildMemorialOverlay(Transform card)
        {
            _memorialOverlay = new GameObject("FallenMemorialOverlay");
            _memorialOverlay.transform.SetParent(card, false);
            RectTransform rt = _memorialOverlay.AddComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            Image dim = _memorialOverlay.AddComponent<Image>();
            dim.sprite = _white;
            dim.color = new Color(0.02f, 0.01f, 0.01f, 0.86f);

            RectTransform box = BloodlinesUIHelper.CreatePanel(_memorialOverlay.transform, "MemorialCard", _theme, _white,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(-430f, -290f), new Vector2(430f, 290f), useMainMenuFrame: true, redOutline: true);

            BloodlinesUIHelper.CreateNoticeHeader(box, "MemorialHdr", "Fallen Regiments Memorial", _theme, _white, _displayFont,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(18f, -56f), new Vector2(-56f, -14f), 26);

            _memorialSummaryText = BloodlinesUIHelper.CreateText(box, "MemorialSub", "", 13, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(20f, -84f), new Vector2(-20f, -60f),
                _bodyFont, FontStyle.Italic);

            BloodlinesUIHelper.CreateScrollView(box, "MemorialScroll", 8f,
                Vector2.zero, Vector2.one, new Vector2(18f, 20f), new Vector2(-18f, -90f), out _memorialContent);

            BloodlinesUIHelper.CreateCloseButton(box, _theme, _white, CloseMemorialModal);
            _memorialOverlay.SetActive(false);
        }

        private void OpenMemorialModal()
        {
            if (_memorialOverlay == null) return;
            _memorialOverlay.SetActive(true);
            _memorialOverlay.transform.SetAsLastSibling();
            PopulateMemorialModal();
        }

        private void CloseMemorialModal()
        {
            if (_memorialOverlay != null)
                _memorialOverlay.SetActive(false);
        }

        private void PopulateMemorialModal()
        {
            if (_memorialContent == null || _manager?.State == null) return;
            ClearChildren(_memorialContent);

            LordState player = _manager.State.GetPlayerLord();
            List<FallenRegimentRecord> fallen = RegimentEngine.GetFallenRegiments(_manager.State, player != null ? player.id : -1);

            if (_memorialSummaryText != null)
            {
                _memorialSummaryText.text = fallen.Count == 0
                    ? "No regiments of your warhost have perished in battle."
                    : $"{fallen.Count} fallen regiment{(fallen.Count == 1 ? "" : "s")} permanently inscribed in honor.";
            }

            if (fallen.Count == 0)
            {
                RectTransform emptyRow = CreateCardRow(_memorialContent, "EmptyMemorial", 72f, redOutline: false);
                BloodlinesUIHelper.CreateText(emptyRow, "Txt",
                    "Regiments reduced below 10% surviving strength are permanently lost and memorialized here.",
                    13, TextAnchor.MiddleCenter, BloodlinesUIHelper.MutedGrey,
                    Vector2.zero, Vector2.one, new Vector2(16f, 8f), new Vector2(-16f, -8f),
                    _bodyFont, FontStyle.Italic);
                return;
            }

            for (int i = 0; i < fallen.Count; i++)
            {
                FallenRegimentRecord f = fallen[i];
                if (f == null) continue;

                bool hasHonors = f.honors != null && f.honors.Count > 0;
                bool hasTraits = f.traits != null && f.traits.Count > 0;
                float rowH = 66f + (hasHonors ? 22f : 0f) + (hasTraits ? 18f : 0f);
                RectTransform row = CreateCardRow(_memorialContent, $"Fallen_{f.regimentId}", rowH, redOutline: true);

                string rankHex = RegimentEngine.GetRankColorHex(f.peakRank);
                string cls = EquipmentDatabase.GetUnitClassLabel(f.unitType);
                string header =
                    $"<color={rankHex}><b>[{f.peakRank.ToString().ToUpperInvariant()}]</b></color> <b>{f.name}</b> " +
                    $"<size=11><color=#B0B0B0>({cls} · Est. {f.originFiefName}, {f.foundingYear})</color></size>";
                string epitaph =
                    $"<color=#F07868>Fell at {f.fellAtBattle}, {f.fellYear}</color>   |   " +
                    $"Battles: {f.battlesFought}   |   Kills: {f.totalKills}";

                string body = header + "\n<size=12>" + epitaph + "</size>";
                if (hasTraits)
                {
                    var tNames = new List<string>(f.traits.Count);
                    for (int t = 0; t < f.traits.Count; t++)
                        tNames.Add(RegimentEngine.GetTraitDisplayName(f.traits[t]));
                    body += $"\n<size=11><color=#7EC4F2>Traits: {string.Join(" · ", tNames)}</color></size>";
                }
                if (hasHonors)
                {
                    var hNames = new List<string>(f.honors.Count);
                    for (int h = 0; h < f.honors.Count; h++)
                        hNames.Add(f.honors[h].DisplayLabel);
                    body += $"\n<size=11><color=#E8C257>Battle Honors: {string.Join(" · ", hNames)}</color></size>";
                }

                BloodlinesUIHelper.CreateText(row, "Info", body, 13, TextAnchor.UpperLeft,
                    BloodlinesUIHelper.MainWhite,
                    Vector2.zero, Vector2.one, new Vector2(12f, 8f), new Vector2(-12f, -8f),
                    _bodyFont, FontStyle.Normal);
            }
        }
    }
}
