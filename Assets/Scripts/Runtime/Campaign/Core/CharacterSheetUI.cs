using System;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace WarGame.Campaign
{
    /// <summary>
    /// Bloodlines-styled Character Sheet modal for inspecting any lord (player or AI):
    /// age, exact birthday, life stage, health warning, marriage status, text appearance
    /// (with graying/silvering hair display), lifepath summary, bio, and 5 attributes with active modifiers.
    /// </summary>
    public class CharacterSheetUI : MonoBehaviour
    {
        private BloodlinesUITheme _theme;
        private CampaignManager _manager;
        private Font _displayFont;
        private Font _bodyFont;
        private Sprite _white;

        private GameObject _root;
        private Image _bannerImg;
        private Text _titleText;
        private Text _subtitleText;
        private Text _vitalsText;
        private Text _appearanceText;
        private Text _loreText;
        private Text _bioText;
        private readonly Text[] _attrLineTexts = new Text[5];

        private int _inspectedLordId = -1;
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

        public void OpenForLord(int lordId)
        {
            if (_root == null || _manager?.State == null) return;
            LordState lord = _manager.State.GetLord(lordId);
            if (lord == null) return;

            _inspectedLordId = lordId;
            _isOpen = true;
            _root.SetActive(true);
            _root.transform.SetAsLastSibling();
            RefreshNow();
        }

        public void RefreshNow()
        {
            if (!IsOpen || _manager?.State == null) return;
            CampaignState state = _manager.State;
            LordState lord = state.GetLord(_inspectedLordId);
            if (lord == null)
            {
                Close();
                return;
            }

            CharacterSystem.EnsureAllLordsHaveProfiles(state);
            CharacterProfile p = lord.profile;
            Calendar cal = state.GetCalendar();
            KingdomState kingdom = state.GetKingdom(lord.kingdomId);
            PoliticalSystemType polSys = kingdom != null ? kingdom.politicalSystem : PoliticalSystemType.FeudalMonarchy;

            if (_bannerImg != null)
            {
                Color c = BloodlinesUIHelper.GoldAccent;
                if (!string.IsNullOrEmpty(lord.bannerColorHex) && ColorUtility.TryParseHtmlString(lord.bannerColorHex, out Color parsed))
                    c = parsed;
                _bannerImg.color = c;
            }

            string youTag = lord.isPlayer ? " <color=#8CD97A>[YOU]</color>" : string.Empty;
            string rulerTag = lord.isRuler ? " <color=#E8C257>[SOVEREIGN]</color>" : string.Empty;
            _titleText.text = $"{lord.FullTitle(polSys)}{youTag}{rulerTag}";
            _subtitleText.text = $"{(kingdom != null ? kingdom.fullName : "Independent")}  •  {lord.personality}  •  Fiefs: {state.GetFiefsOwnedByLord(lord.id).Count}";

            int age = p.GetAge(cal);
            LifeStage stage = CharacterCatalog.GetLifeStage(age);
            string healthWarn = CharacterCatalog.GetHealthWarningText(age);
            string healthCol = age >= CharacterCatalog.FrailAge ? "#F05A4A" : (age >= CharacterCatalog.ElderAge ? "#E89854" : "#8CD97A");
            string status = p.isAlive ? "<color=#8CD97A>Alive</color>" : $"<color=#F05A4A>Deceased ({p.GetDeathDateString()})</color>";
            string marriageStatus;
            if (age < CharacterCatalog.AdultAge)
                marriageStatus = "<color=#F09854>Locked (Youth — 18+ required)</color>";
            else if (p.isMarried)
            {
                LordState sp = p.spouseLordId > 0 ? state.GetLord(p.spouseLordId) : null;
                marriageStatus = sp != null ? $"Married to {sp.name}" : "Married";
            }
            else
                marriageStatus = "Unmarried (Eligible)";

            _vitalsText.text =
                $"<b>Status:</b> {status}   |   <b>Age:</b> {age}  <color=#E8C257>({CharacterCatalog.GetLifeStageLabel(stage)})</color>\n" +
                $"<b>Birthday:</b> {p.GetBirthdayString()}   |   <b>Marriage:</b> {marriageStatus}\n" +
                $"<b>Health:</b> <color={healthCol}>{healthWarn}</color>";

            string hairText = CharacterCatalog.GetDisplayedHairText(p.hairColor, age);
            _appearanceText.text =
                $"<b>Gender:</b> {CharacterCatalog.GetGenderLabel(p.gender)}   |   <b>Height:</b> {p.heightCm} cm   |   <b>Build:</b> {CharacterCatalog.GetBuildLabel(p.build)}\n" +
                $"<b>Hair:</b> {hairText}, {CharacterCatalog.GetHairStyleLabel(p.hairStyle)}   |   <b>Eyes:</b> {CharacterCatalog.GetEyeColorLabel(p.eyeColor)}\n" +
                $"<b>Distinguishing Feature:</b> {CharacterCatalog.GetFeatureLabel(p.distinguishingFeature)}";

            string backstory = CharacterCatalog.BuildBackstorySummary(
                lord.name, p.gender, p.socialOrigin, p.upbringing, p.definingMoment, p.ambition);
            _loreText.text =
                $"<color=#E8C257><b>{CharacterCatalog.GetSocialOriginLabel(p.socialOrigin)}</b>  •  " +
                $"{CharacterCatalog.GetUpbringingLabel(p.upbringing)}  •  " +
                $"{CharacterCatalog.GetDefiningMomentLabel(p.definingMoment)}  •  " +
                $"{CharacterCatalog.GetAmbitionLabel(p.ambition)}</color>\n{backstory}";

            _bioText.text = string.IsNullOrWhiteSpace(p.bio)
                ? "<color=#8E8E8E><i>No personal biography recorded.</i></color>"
                : p.bio;

            // Attributes & active modifiers
            int mar = CharacterSystem.GetMartial(lord);
            int stw = CharacterSystem.GetStewardship(lord);
            int dip = CharacterSystem.GetDiplomacy(lord);
            int itr = CharacterSystem.GetIntrigue(lord);
            int val = CharacterSystem.GetValor(lord);

            _attrLineTexts[0].text = $"<b>Martial:</b> <color=#E8C257>{mar}</color>   <size=12><color=#B8B2A6>({FormatPct(CharacterSystem.GetMartialPowerMultiplier(lord) - 1f)} power, {FormatPct(CharacterSystem.GetMartialMoraleMultiplier(lord) - 1f)} morale)</color></size>";
            _attrLineTexts[1].text = $"<b>Stewardship:</b> <color=#E8C257>{stw}</color>   <size=12><color=#B8B2A6>({FormatPct(CharacterSystem.GetStewardshipTaxMultiplier(lord) - 1f)} tax, {FormatPct(CharacterSystem.GetStewardshipBuildSpeedMultiplier(lord) - 1f)} build speed)</color></size>";
            _attrLineTexts[2].text = $"<b>Diplomacy:</b> <color=#E8C257>{dip}</color>   <size=12><color=#B8B2A6>({CharacterSystem.GetDiplomacyOpinionBonus(lord):+0;-0;0} opinion, {FormatPct(CharacterSystem.GetDiplomacyDealChanceBonus(lord))} deal chance)</color></size>";
            _attrLineTexts[3].text = $"<b>Intrigue:</b> <color=#E8C257>{itr}</color>   <size=12><color=#B8B2A6>({FormatPct(1f - CharacterSystem.GetIntrigueResistanceMultiplier(lord))} motion/faction resistance)</color></size>";
            _attrLineTexts[4].text = $"<b>Valor:</b> <color=#E8C257>{val}</color>   <size=12><color=#B8B2A6>({FormatPct(CharacterSystem.GetValorRenownMultiplier(lord) - 1f)} renown, {FormatPct(CharacterSystem.GetValorCommanderBonusPct(lord))} commander)</color></size>";
        }

        public void Close()
        {
            _isOpen = false;
            if (_root != null) _root.SetActive(false);
        }

        private void BuildUI(Transform canvasRoot)
        {
            _root = new GameObject("CharacterSheetRoot");
            _root.transform.SetParent(canvasRoot, false);
            RectTransform full = _root.AddComponent<RectTransform>();
            full.anchorMin = Vector2.zero;
            full.anchorMax = Vector2.one;
            full.offsetMin = Vector2.zero;
            full.offsetMax = Vector2.zero;

            Image dim = _root.AddComponent<Image>();
            dim.sprite = _white;
            dim.color = new Color(0.03f, 0.025f, 0.025f, 0.78f);

            RectTransform card = BloodlinesUIHelper.CreatePanel(_root.transform, "SheetCard", _theme, _white,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(-430f, -320f), new Vector2(430f, 320f), useMainMenuFrame: true, redOutline: true);

            GameObject swatch = new GameObject("BannerSwatch");
            swatch.transform.SetParent(card, false);
            RectTransform swRt = swatch.AddComponent<RectTransform>();
            swRt.anchorMin = new Vector2(0f, 1f);
            swRt.anchorMax = new Vector2(0f, 1f);
            swRt.offsetMin = new Vector2(22f, -72f);
            swRt.offsetMax = new Vector2(36f, -16f);
            _bannerImg = swatch.AddComponent<Image>();
            _bannerImg.sprite = _white;

            _titleText = BloodlinesUIHelper.CreateText(card, "Title", "Character Profile", 26, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.RedHover,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(46f, -48f), new Vector2(-60f, -12f),
                _displayFont, FontStyle.Normal);

            _subtitleText = BloodlinesUIHelper.CreateText(card, "Subtitle", "", 14, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.MutedGrey,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(46f, -74f), new Vector2(-60f, -48f),
                _bodyFont, FontStyle.Normal);

            BloodlinesUIHelper.CreateCloseButton(card, _theme, _white, Close);

            // Vitals box
            RectTransform vBox = BloodlinesUIHelper.CreatePanel(card, "VitalsBox", _theme, _white,
                new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(20f, -164f), new Vector2(-20f, -84f), useMainMenuFrame: false);
            _vitalsText = BloodlinesUIHelper.CreateText(vBox, "Vitals", "", 14, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.MainWhite,
                Vector2.zero, Vector2.one, new Vector2(14f, 6f), new Vector2(-14f, -6f),
                _bodyFont, FontStyle.Normal);

            // Appearance box
            RectTransform aBox = BloodlinesUIHelper.CreatePanel(card, "AppearanceBox", _theme, _white,
                new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(20f, -248f), new Vector2(-20f, -172f), useMainMenuFrame: false);
            _appearanceText = BloodlinesUIHelper.CreateText(aBox, "Appearance", "", 13, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.MainWhite,
                Vector2.zero, Vector2.one, new Vector2(14f, 6f), new Vector2(-14f, -6f),
                _bodyFont, FontStyle.Normal);

            // Left lower: Lifepath & Bio
            RectTransform loreBox = BloodlinesUIHelper.CreatePanel(card, "LoreBox", _theme, _white,
                new Vector2(0f, 0f), new Vector2(0.52f, 1f),
                new Vector2(20f, 68f), new Vector2(-6f, -256f), useMainMenuFrame: false);

            BloodlinesUIHelper.CreateNoticeHeader(loreBox, "LoreHdr", "Lifepath & Bio", _theme, _white, _displayFont,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(6f, -34f), new Vector2(-6f, -4f), 17);

            _loreText = BloodlinesUIHelper.CreateText(loreBox, "Lore", "", 13, TextAnchor.UpperLeft,
                BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 0.42f), new Vector2(1f, 1f), new Vector2(12f, 4f), new Vector2(-12f, -40f),
                _bodyFont, FontStyle.Normal);

            _bioText = BloodlinesUIHelper.CreateText(loreBox, "Bio", "", 13, TextAnchor.UpperLeft,
                new Color(0.86f, 0.84f, 0.78f, 1f),
                new Vector2(0f, 0f), new Vector2(1f, 0.40f), new Vector2(12f, 8f), new Vector2(-12f, -4f),
                _bodyFont, FontStyle.Italic);

            // Right lower: Attributes
            RectTransform attrBox = BloodlinesUIHelper.CreatePanel(card, "AttrBox", _theme, _white,
                new Vector2(0.52f, 0f), new Vector2(1f, 1f),
                new Vector2(6f, 68f), new Vector2(-20f, -256f), useMainMenuFrame: false);

            BloodlinesUIHelper.CreateNoticeHeader(attrBox, "AttrHdr", "Attributes & Modifiers", _theme, _white, _displayFont,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(6f, -34f), new Vector2(-6f, -4f), 17);

            float y = -42f;
            float rowH = 44f;
            for (int i = 0; i < 5; i++)
            {
                _attrLineTexts[i] = BloodlinesUIHelper.CreateText(attrBox, $"Attr_{i}", "", 14, TextAnchor.MiddleLeft,
                    BloodlinesUIHelper.MainWhite,
                    new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(12f, y - rowH), new Vector2(-12f, y),
                    _bodyFont, FontStyle.Normal);
                y -= rowH;
            }

            // Footer Close button
            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesUIHelper.CreateButton(card, "CloseBtnFooter", "Close", 16, _bodyFont, b1, _white, false,
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(-90f, 16f), new Vector2(90f, 56f),
                Close);
        }

        private static string FormatPct(float ratio)
        {
            int pct = Mathf.RoundToInt(ratio * 100f);
            return pct >= 0 ? $"+{pct}%" : $"{pct}%";
        }
    }
}
