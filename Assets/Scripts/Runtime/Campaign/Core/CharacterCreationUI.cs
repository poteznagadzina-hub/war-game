using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace WarGame.Campaign
{
    /// <summary>
    /// Step 2 of Campaign Startup: full Bloodlines-themed Character Creation screen
    /// (Identity &amp; Appearance, Lifepath Lore &amp; Bio, Point-Buy Attributes).
    /// Pure text and dropdown menus — zero portrait images required.
    /// </summary>
    public partial class CharacterCreationUI : MonoBehaviour
    {
        private BloodlinesUITheme _theme;
        private CampaignManager _manager;
        private Font _displayFont;
        private Font _bodyFont;
        private Sprite _white;

        private GameObject _root;

        // Pending context passed from Step 1 (CampaignSetupUI)
        private int _kingdomId = -1;
        private int _startingFiefId = -1;
        private string _lordName = "Aldric";
        private string _houseName = "House Vance";
        private string _bannerHex = "#C89D3C";
        private CharacterCreationRequest _draft = new CharacterCreationRequest();

        // Header summary
        private Text _subtitleText;
        private Text _validationText;

        // Column 1: Identity & Appearance
        private Dropdown _genderDd;
        private Dropdown _ageDd;
        private Dropdown _birthMonthDd;
        private Dropdown _birthDayDd;
        private Text _ageBonusText;
        private Dropdown _hairColorDd;
        private Dropdown _eyeColorDd;
        private Dropdown _heightDd;
        private Dropdown _buildDd;
        private Dropdown _hairStyleDd;
        private Dropdown _featureDd;
        private Text _appearancePreviewText;

        // Column 2: Lifepath Lore & Bio
        private Dropdown _originDd;
        private Dropdown _upbringingDd;
        private Dropdown _momentDd;
        private Dropdown _ambitionDd;
        private Text _backstoryText;
        private Text _lifepathBonusText;
        private InputField _bioInput;

        // Column 3: Point-Buy Attributes
        private Text _pointsRemainingText;
        private readonly Text[] _attrValTexts = new Text[5];
        private readonly Text[] _attrBonusTexts = new Text[5];
        private readonly Text[] _attrFinalTexts = new Text[5];
        private readonly Button[] _attrMinusBtns = new Button[5];
        private readonly Button[] _attrPlusBtns = new Button[5];

        private bool _suppressCallbacks;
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

        public void Open(int kingdomId, int startingFiefId, string lordName, string houseName, string bannerHex)
        {
            if (_root == null) return;

            _kingdomId = kingdomId;
            _startingFiefId = startingFiefId;
            _lordName = string.IsNullOrWhiteSpace(lordName) ? "Aldric" : lordName.Trim();
            _houseName = string.IsNullOrWhiteSpace(houseName) ? "House Vance" : houseName.Trim();
            _bannerHex = string.IsNullOrWhiteSpace(bannerHex) ? "#C89D3C" : bannerHex.Trim();

            if (_draft == null || _draft.allocatedAttributes == null)
            {
                _draft = BuildStarterDraft();
            }

            _isOpen = true;
            _root.SetActive(true);
            _root.transform.SetAsLastSibling();

            if (_subtitleText != null)
            {
                CongiaWorldBlueprint world = _manager != null ? _manager.World : null;
                CongiaKingdomDef kDef = world != null ? world.GetKingdom(_kingdomId) : null;
                CongiaFiefDef fDef = world != null ? world.GetFief(_startingFiefId) : null;
                _subtitleText.text =
                    $"<b>{_lordName}</b> of <color=#E8C257>{_houseName}</color>  •  {(kDef != null ? kDef.name : "Congia")}  •  Seat: {(fDef != null ? fDef.DisplayName : "Unknown")}";
            }

            SyncControlsFromDraft();
            RefreshDerivedUI();
        }

        public void Close()
        {
            _isOpen = false;
            if (_root != null) _root.SetActive(false);
        }

        private CharacterCreationRequest BuildStarterDraft()
        {
            return new CharacterCreationRequest
            {
                gender = CharacterGender.Male,
                hairColor = HairColor.DarkBrown,
                eyeColor = EyeColor.Hazel,
                heightCm = 175,
                build = BodyBuild.Athletic,
                hairStyle = HairStyle.SweptBack,
                distinguishingFeature = DistinguishingFeature.None,
                startingAge = 24,
                birthMonth = 3,
                birthDay = 1,
                socialOrigin = SocialOrigin.LesserGentry,
                upbringing = Upbringing.MilitaryWard,
                definingMoment = DefiningMoment.HeldTheBridge,
                ambition = Ambition.ForgingALegacy,
                bio = string.Empty,
                allocatedAttributes = new CharacterAttributes { martial = 5, stewardship = 6, diplomacy = 6, intrigue = 5, valor = 7 }
            };
        }

        private void OnBackClicked()
        {
            Close();
            _manager?.SetupUI?.Open(showLoadTab: false);
        }

        private void OnRandomizeAllClicked()
        {
            int seed = (Guid.NewGuid().GetHashCode() & 0x7FFFFFFF);
            var cal = new Calendar { year = 576, month = 3, day = 1 };
            _draft = CharacterSystem.BuildRandomRequest(cal, new System.Random(seed));
            SyncControlsFromDraft();
            RefreshDerivedUI();
        }

        private void OnBeginCampaignClicked()
        {
            if (_bioInput != null)
                _draft.bio = _bioInput.text ?? string.Empty;

            if (!CharacterCatalog.ValidateCreationRequest(_draft, out string error))
            {
                if (_validationText != null) _validationText.text = $"<color=#F05A4A>{error}</color>";
                return;
            }

            if (_validationText != null) _validationText.text = string.Empty;
            Close();
            _manager?.LaunchNewCampaign(_kingdomId, _startingFiefId, _lordName, _houseName, _bannerHex, _draft.Clone());
        }

        private void OnAttributeDelta(int index, int delta)
        {
            if (_draft == null || _draft.allocatedAttributes == null) return;
            int cur = _draft.allocatedAttributes.Get(index);
            int next = cur + delta;
            if (next < CharacterCatalog.BaseAttributeValue || next > CharacterCatalog.MaxPreLifepathAttribute)
                return;

            if (delta > 0 && GetRemainingPoints() <= 0)
                return;

            _draft.allocatedAttributes.Set(index, next);
            RefreshDerivedUI();
        }

        private int GetSpentPoints()
        {
            if (_draft == null || _draft.allocatedAttributes == null) return 0;
            int spent = 0;
            for (int i = 0; i < 5; i++)
                spent += Math.Max(0, _draft.allocatedAttributes.Get(i) - CharacterCatalog.BaseAttributeValue);
            return spent;
        }

        private int GetRemainingPoints()
        {
            return CharacterCatalog.GetMaxSpendablePoints(_draft.startingAge) - GetSpentPoints();
        }

        private void ClampOverspentPointsForAge()
        {
            int allowed = CharacterCatalog.GetMaxSpendablePoints(_draft.startingAge);
            int safety = 0;
            while (GetSpentPoints() > allowed && safety++ < 100)
            {
                int highestIdx = 0;
                int highestVal = _draft.allocatedAttributes.Get(0);
                for (int i = 1; i < 5; i++)
                {
                    int v = _draft.allocatedAttributes.Get(i);
                    if (v > highestVal) { highestVal = v; highestIdx = i; }
                }
                if (highestVal <= CharacterCatalog.BaseAttributeValue) break;
                _draft.allocatedAttributes.Set(highestIdx, highestVal - 1);
            }
        }

        private void SyncControlsFromDraft()
        {
            _suppressCallbacks = true;
            if (_genderDd != null) _genderDd.value = (int)_draft.gender;
            if (_ageDd != null) _ageDd.value = Mathf.Clamp(_draft.startingAge - CharacterCatalog.MinStartingAge, 0, CharacterCatalog.MaxStartingAge - CharacterCatalog.MinStartingAge);
            if (_birthMonthDd != null) _birthMonthDd.value = Mathf.Clamp(_draft.birthMonth - 1, 0, 11);
            if (_birthDayDd != null) _birthDayDd.value = Mathf.Clamp(_draft.birthDay - 1, 0, 29);
            if (_hairColorDd != null) _hairColorDd.value = (int)_draft.hairColor;
            if (_eyeColorDd != null) _eyeColorDd.value = (int)_draft.eyeColor;
            if (_heightDd != null) _heightDd.value = Mathf.Clamp((_draft.heightCm - CharacterCatalog.MinHeightCm) / CharacterCatalog.HeightStepCm, 0, 13);
            if (_buildDd != null) _buildDd.value = (int)_draft.build;
            if (_hairStyleDd != null) _hairStyleDd.value = (int)_draft.hairStyle;
            if (_featureDd != null) _featureDd.value = (int)_draft.distinguishingFeature;
            if (_originDd != null) _originDd.value = (int)_draft.socialOrigin;
            if (_upbringingDd != null) _upbringingDd.value = (int)_draft.upbringing;
            if (_momentDd != null) _momentDd.value = (int)_draft.definingMoment;
            if (_ambitionDd != null) _ambitionDd.value = (int)_draft.ambition;
            if (_bioInput != null) _bioInput.SetTextWithoutNotify(_draft.bio ?? string.Empty);
            _suppressCallbacks = false;
        }

        private void RefreshDerivedUI()
        {
            int age = _draft.startingAge;
            int ageAttrBonus = CharacterCatalog.GetAgeAttributeBonus(age);
            float ageRenown = CharacterCatalog.GetAgeRenownBonus(age);
            float ageGold = CharacterCatalog.GetAgeGoldBonus(age);
            LifeStage stage = CharacterCatalog.GetLifeStage(age);
            string hairDisp = CharacterCatalog.GetDisplayedHairText(_draft.hairColor, age);

            if (_ageBonusText != null)
            {
                string marriageNote = age < CharacterCatalog.AdultAge ? "  <color=#F07854>• Marriage locked until 18</color>" : string.Empty;
                _ageBonusText.text =
                    $"<color=#E8C257>{CharacterCatalog.GetLifeStageLabel(stage)}</color>{marriageNote}\n" +
                    $"Age bonus: <color=#8CD97A>+{ageAttrBonus} Attr pts, +{ageRenown:0} Renown, +{ageGold:0} u</color>";
            }

            if (_appearancePreviewText != null)
            {
                _appearancePreviewText.text =
                    $"<b>{CharacterCatalog.GetGenderLabel(_draft.gender)}</b> • {_draft.heightCm} cm • {CharacterCatalog.GetBuildLabel(_draft.build)}\n" +
                    $"Hair: {hairDisp}, {CharacterCatalog.GetHairStyleLabel(_draft.hairStyle)} • Eyes: {CharacterCatalog.GetEyeColorLabel(_draft.eyeColor)}\n" +
                    $"Feature: {CharacterCatalog.GetFeatureLabel(_draft.distinguishingFeature)}";
            }

            LifepathBonus lp = CharacterCatalog.GetTotalLifepathBonus(
                _draft.socialOrigin, _draft.upbringing, _draft.definingMoment, _draft.ambition);

            if (_backstoryText != null)
            {
                _backstoryText.text = CharacterCatalog.BuildBackstorySummary(
                    _lordName, _draft.gender, _draft.socialOrigin, _draft.upbringing, _draft.definingMoment, _draft.ambition);
            }
            if (_lifepathBonusText != null)
            {
                _lifepathBonusText.text = $"<b>Lifepath Bonuses:</b> <color=#8CD97A>{lp.ToCompactSummary()}</color>";
            }

            int remaining = GetRemainingPoints();
            int allowed = CharacterCatalog.GetMaxSpendablePoints(age);
            if (_pointsRemainingText != null)
            {
                string col = remaining == 0 ? "#8CD97A" : "#E8C257";
                _pointsRemainingText.text = $"Points Remaining: <color={col}><b>{remaining}</b></color> / {allowed}  <size=12><color=#B8B2A6>(Base 3, pre-LP cap 10, hard cap 12)</color></size>";
            }

            int[] lpArr = { lp.martial, lp.stewardship, lp.diplomacy, lp.intrigue, lp.valor };
            for (int i = 0; i < 5; i++)
            {
                int baseAlloc = _draft.allocatedAttributes.Get(i);
                int finalVal = Math.Min(CharacterCatalog.HardAttributeCap, baseAlloc + lpArr[i]);
                if (_attrValTexts[i] != null) _attrValTexts[i].text = baseAlloc.ToString();
                if (_attrBonusTexts[i] != null) _attrBonusTexts[i].text = lpArr[i] != 0 ? $"<color=#8CD97A>{lpArr[i]:+0;-0}</color>" : "<color=#707070>+0</color>";
                if (_attrFinalTexts[i] != null) _attrFinalTexts[i].text = $"<b>{finalVal}</b>";
                if (_attrMinusBtns[i] != null) _attrMinusBtns[i].interactable = baseAlloc > CharacterCatalog.BaseAttributeValue;
                if (_attrPlusBtns[i] != null) _attrPlusBtns[i].interactable = remaining > 0 && baseAlloc < CharacterCatalog.MaxPreLifepathAttribute;
            }
        }
    }
}
