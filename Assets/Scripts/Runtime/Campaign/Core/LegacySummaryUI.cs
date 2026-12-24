using System;
using UnityEngine;
using UnityEngine.UI;

namespace WarGame.Campaign
{
    /// <summary>
    /// Legacy Summary / Natural Death modal triggered when the player's lord dies of old age.
    /// Allows continuing as a newly generated successor noble (hook for future Dynasty Heir system)
    /// or returning to the main menu.
    /// </summary>
    public class LegacySummaryUI : MonoBehaviour
    {
        private BloodlinesUITheme _theme;
        private CampaignManager _manager;
        private Font _displayFont;
        private Font _bodyFont;
        private Sprite _white;

        private GameObject _root;
        private Text _headingText;
        private Text _summaryText;
        private bool _isOpen;

        public bool IsOpen => _isOpen && _root != null && _root.activeSelf;

        public void Initialize(Transform canvasRoot, BloodlinesUITheme theme, CampaignManager manager)
        {
            _theme = theme;
            _manager = manager;

            Font fallback = ProceduralArt.GetGameFont();
            _displayFont = theme != null && theme.displayFont != null ? theme.displayFont : fallback;
            _bodyFont = theme != null && theme.bodyFont != null ? theme.bodyFont : fallback;
            _white = ProceduralArt.GetWhitePixel();

            BuildUI(canvasRoot);
            Close();
        }

        public void OpenForDeadPlayer(LordState deadPlayer)
        {
            if (_root == null || deadPlayer == null || _manager?.State == null) return;
            CampaignState state = _manager.State;
            Calendar cal = state.GetCalendar();
            CharacterProfile p = deadPlayer.profile;
            KingdomState kingdom = state.GetKingdom(deadPlayer.kingdomId);
            PoliticalSystemType polSys = kingdom != null ? kingdom.politicalSystem : PoliticalSystemType.FeudalMonarchy;

            int finalAge = p != null ? p.GetAge(cal) : 80;
            int yearsReigned = p != null ? Math.Max(0, cal.year - p.startedYear) : 0;
            int fiefsHeld = state.GetFiefsOwnedByLord(deadPlayer.id).Count;
            string cause = p != null && !string.IsNullOrEmpty(p.causeOfDeath) ? p.causeOfDeath : "Natural causes";

            _headingText.text = $"The Passing of {deadPlayer.FullTitle(polSys)}";

            string backstory = p != null
                ? CharacterCatalog.BuildBackstorySummary(deadPlayer.name, p.gender, p.socialOrigin, p.upbringing, p.definingMoment, p.ambition)
                : string.Empty;

            _summaryText.text =
                $"<color=#E8C257><b>{deadPlayer.name} of {deadPlayer.houseName}</b></color> passed peacefully at age <b>{finalAge}</b> " +
                $"({cause}) on <b>{state.GetDateString()}</b>.\n\n" +
                $"<b>House Legacy:</b>\n" +
                $"• Realm: {(kingdom != null ? kingdom.fullName : "Independent")}\n" +
                $"• Years Ruled: {yearsReigned}\n" +
                $"• Fiefs Held: {fiefsHeld}\n" +
                $"• Treasury Left: {deadPlayer.gold:N0} uncia\n" +
                $"• Renown Achieved: {deadPlayer.renown:0.#}\n\n" +
                $"<i>{backstory}</i>\n\n" +
                $"<color=#B8B2A6>A successor noble of {deadPlayer.houseName} awaits your command to carry the banner forward.</color>";

            _isOpen = true;
            _root.SetActive(true);
            _root.transform.SetAsLastSibling();
        }

        public void Close()
        {
            _isOpen = false;
            if (_root != null) _root.SetActive(false);
        }

        private void BuildUI(Transform canvasRoot)
        {
            _root = new GameObject("LegacySummaryRoot");
            _root.transform.SetParent(canvasRoot, false);
            RectTransform full = _root.AddComponent<RectTransform>();
            full.anchorMin = Vector2.zero;
            full.anchorMax = Vector2.one;
            full.offsetMin = Vector2.zero;
            full.offsetMax = Vector2.zero;

            Image dim = _root.AddComponent<Image>();
            dim.sprite = _white;
            dim.color = new Color(0.02f, 0.015f, 0.015f, 0.88f);

            RectTransform card = BloodlinesUIHelper.CreatePanel(_root.transform, "LegacyCard", _theme, _white,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(-380f, -260f), new Vector2(380f, 260f), useMainMenuFrame: true, redOutline: true);

            BloodlinesUIHelper.CreateNoticeHeader(card, "Banner", "Legacy Summary", _theme, _white, _displayFont,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(18f, -52f), new Vector2(-18f, -12f), 26);

            _headingText = BloodlinesUIHelper.CreateText(card, "Heading", "", 20, TextAnchor.MiddleCenter,
                BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(22f, -96f), new Vector2(-22f, -56f),
                _bodyFont, FontStyle.Bold);

            _summaryText = BloodlinesUIHelper.CreateText(card, "Summary", "", 15, TextAnchor.UpperLeft,
                BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(28f, 84f), new Vector2(-28f, -104f),
                _bodyFont, FontStyle.Normal);

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;

            BloodlinesUIHelper.CreateButton(card, "ContinueSuccessorBtn", "Continue as Successor Noble", 17, _bodyFont, b3, _white, true,
                new Vector2(0f, 0f), new Vector2(0.58f, 0f), new Vector2(24f, 20f), new Vector2(-8f, 66f),
                () =>
                {
                    Close();
                    _manager?.ContinueAsSuccessorNoble();
                });

            BloodlinesUIHelper.CreateButton(card, "ReturnMenuBtn", "Return to Main Menu", 16, _bodyFont, b1, _white, false,
                new Vector2(0.60f, 0f), new Vector2(1f, 0f), new Vector2(8f, 20f), new Vector2(-24f, 66f),
                () =>
                {
                    Close();
                    _manager?.ReturnToMainMenu();
                });
        }
    }
}
