using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace WarGame.Campaign
{
    public partial class CharacterCreationUI
    {
        private static readonly List<string> MonthLabels = new List<string>
        {
            "Jan", "Feb", "Mar", "Apr", "May", "Jun",
            "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"
        };

        private void BuildUI(Transform canvasRoot)
        {
            _root = new GameObject("CharacterCreationRoot");
            _root.transform.SetParent(canvasRoot, false);
            RectTransform full = _root.AddComponent<RectTransform>();
            full.anchorMin = Vector2.zero;
            full.anchorMax = Vector2.one;
            full.offsetMin = Vector2.zero;
            full.offsetMax = Vector2.zero;

            Image dim = _root.AddComponent<Image>();
            dim.sprite = _white;
            dim.color = new Color(0.03f, 0.025f, 0.025f, 0.92f);

            RectTransform card = BloodlinesUIHelper.CreatePanel(_root.transform, "CharCreateCard", _theme, _white,
                new Vector2(0.03f, 0.03f), new Vector2(0.97f, 0.97f),
                Vector2.zero, Vector2.zero, useMainMenuFrame: true, redOutline: true);

            // Header
            BloodlinesUIHelper.CreateText(card, "Title", "Create Your Character", 34, TextAnchor.MiddleCenter,
                BloodlinesUIHelper.RedHover,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(20f, -58f), new Vector2(-20f, -8f),
                _displayFont, FontStyle.Normal);

            _subtitleText = BloodlinesUIHelper.CreateText(card, "Subtitle", "", 15, TextAnchor.MiddleCenter,
                BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(20f, -84f), new Vector2(-20f, -56f),
                _bodyFont, FontStyle.Normal);

            // 3 Columns
            BuildIdentityColumn(card);
            BuildLifepathColumn(card);
            BuildAttributesColumn(card);

            // Footer
            _validationText = BloodlinesUIHelper.CreateText(card, "Validation", "", 14, TextAnchor.MiddleCenter,
                BloodlinesUIHelper.GoldAccent,
                new Vector2(0.22f, 0f), new Vector2(0.78f, 0f), new Vector2(0f, 66f), new Vector2(0f, 90f),
                _bodyFont, FontStyle.Bold);

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;

            BloodlinesUIHelper.CreateButton(card, "BackBtn", "← Back", 17, _bodyFont, b1, _white, false,
                new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(22f, 16f), new Vector2(200f, 60f),
                OnBackClicked);

            BloodlinesUIHelper.CreateButton(card, "RandomizeBtn", "Randomize All", 17, _bodyFont, b1, _white, false,
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(-115f, 16f), new Vector2(115f, 60f),
                OnRandomizeAllClicked);

            BloodlinesUIHelper.CreateButton(card, "BeginCampaignBtn", "Begin Campaign", 24, _displayFont, b3, _white, true,
                new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-290f, 16f), new Vector2(-22f, 60f),
                OnBeginCampaignClicked);
        }

        private void BuildIdentityColumn(Transform parent)
        {
            RectTransform col = BloodlinesUIHelper.CreatePanel(parent, "IdentityColumn", _theme, _white,
                new Vector2(0f, 0f), new Vector2(0.32f, 1f),
                new Vector2(18f, 94f), new Vector2(-6f, -92f), useMainMenuFrame: false);

            BloodlinesUIHelper.CreateNoticeHeader(col, "Hdr", "Identity & Appearance", _theme, _white, _displayFont,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(6f, -40f), new Vector2(-6f, -6f), 20);

            float y = -50f;
            float rowStep = 44f;

            _genderDd = AddLabeledDropdown(col, "Gender", BuildEnumLabels<CharacterGender>(CharacterCatalog.GetGenderLabel), ref y, rowStep, idx =>
            {
                if (_suppressCallbacks) return;
                _draft.gender = (CharacterGender)idx;
                RefreshDerivedUI();
            });

            // Age + Birthday row
            var ageOpts = new List<string>();
            for (int a = CharacterCatalog.MinStartingAge; a <= CharacterCatalog.MaxStartingAge; a++)
                ageOpts.Add($"Age {a}");
            var dayOpts = new List<string>();
            for (int d = 1; d <= Calendar.DaysPerMonth; d++)
                dayOpts.Add(d.ToString());

            BloodlinesUIHelper.CreateText(col, "AgeLbl", "Age & Birthday", 13, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(12f, y - 16f), new Vector2(-12f, y),
                _bodyFont, FontStyle.Bold);
            y -= 18f;

            _ageDd = BloodlinesUIHelper.CreateDropdown(col, "AgeDd", _theme, _white, _bodyFont, ageOpts, 13,
                new Vector2(0f, 1f), new Vector2(0.38f, 1f), new Vector2(12f, y - 30f), new Vector2(-4f, y), idx =>
                {
                    if (_suppressCallbacks) return;
                    _draft.startingAge = CharacterCatalog.MinStartingAge + idx;
                    ClampOverspentPointsForAge();
                    RefreshDerivedUI();
                });

            _birthMonthDd = BloodlinesUIHelper.CreateDropdown(col, "BirthMonthDd", _theme, _white, _bodyFont, MonthLabels, 13,
                new Vector2(0.39f, 1f), new Vector2(0.71f, 1f), new Vector2(2f, y - 30f), new Vector2(-2f, y), idx =>
                {
                    if (_suppressCallbacks) return;
                    _draft.birthMonth = idx + 1;
                });

            _birthDayDd = BloodlinesUIHelper.CreateDropdown(col, "BirthDayDd", _theme, _white, _bodyFont, dayOpts, 13,
                new Vector2(0.72f, 1f), new Vector2(1f, 1f), new Vector2(2f, y - 30f), new Vector2(-12f, y), idx =>
                {
                    if (_suppressCallbacks) return;
                    _draft.birthDay = idx + 1;
                });
            y -= 34f;

            _ageBonusText = BloodlinesUIHelper.CreateText(col, "AgeBonusInfo", "", 12, TextAnchor.UpperLeft,
                BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(12f, y - 36f), new Vector2(-12f, y),
                _bodyFont, FontStyle.Normal);
            y -= 40f;

            _hairColorDd = AddLabeledDropdown(col, "Hair Color", BuildEnumLabels<HairColor>(CharacterCatalog.GetHairColorName), ref y, rowStep, idx =>
            {
                if (_suppressCallbacks) return;
                _draft.hairColor = (HairColor)idx;
                RefreshDerivedUI();
            });

            _eyeColorDd = AddLabeledDropdown(col, "Eye Color", BuildEnumLabels<EyeColor>(CharacterCatalog.GetEyeColorLabel), ref y, rowStep, idx =>
            {
                if (_suppressCallbacks) return;
                _draft.eyeColor = (EyeColor)idx;
                RefreshDerivedUI();
            });

            _heightDd = AddLabeledDropdown(col, "Height (cm)", CharacterCatalog.GetHeightLabels(), ref y, rowStep, idx =>
            {
                if (_suppressCallbacks) return;
                _draft.heightCm = CharacterCatalog.MinHeightCm + idx * CharacterCatalog.HeightStepCm;
                RefreshDerivedUI();
            });

            _buildDd = AddLabeledDropdown(col, "Build", BuildEnumLabels<BodyBuild>(CharacterCatalog.GetBuildLabel), ref y, rowStep, idx =>
            {
                if (_suppressCallbacks) return;
                _draft.build = (BodyBuild)idx;
                RefreshDerivedUI();
            });

            _hairStyleDd = AddLabeledDropdown(col, "Hair Style", BuildEnumLabels<HairStyle>(CharacterCatalog.GetHairStyleLabel), ref y, rowStep, idx =>
            {
                if (_suppressCallbacks) return;
                _draft.hairStyle = (HairStyle)idx;
                RefreshDerivedUI();
            });

            _featureDd = AddLabeledDropdown(col, "Distinguishing Feature", BuildEnumLabels<DistinguishingFeature>(CharacterCatalog.GetFeatureLabel), ref y, rowStep, idx =>
            {
                if (_suppressCallbacks) return;
                _draft.distinguishingFeature = (DistinguishingFeature)idx;
                RefreshDerivedUI();
            });

            // Appearance Text Summary box at bottom of Col 1
            RectTransform previewBox = BloodlinesUIHelper.CreatePanel(col, "AppearancePreview", _theme, _white,
                new Vector2(0f, 0f), new Vector2(1f, 0f),
                new Vector2(10f, 10f), new Vector2(-10f, 92f), useMainMenuFrame: false, redOutline: true);

            _appearancePreviewText = BloodlinesUIHelper.CreateText(previewBox, "Text", "", 13, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.MainWhite,
                Vector2.zero, Vector2.one, new Vector2(10f, 4f), new Vector2(-10f, -4f),
                _bodyFont, FontStyle.Normal);
        }

        private void BuildLifepathColumn(Transform parent)
        {
            RectTransform col = BloodlinesUIHelper.CreatePanel(parent, "LifepathColumn", _theme, _white,
                new Vector2(0.32f, 0f), new Vector2(0.66f, 1f),
                new Vector2(6f, 94f), new Vector2(-6f, -92f), useMainMenuFrame: false);

            BloodlinesUIHelper.CreateNoticeHeader(col, "Hdr", "Lifepath & Biography", _theme, _white, _displayFont,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(6f, -40f), new Vector2(-6f, -6f), 20);

            float y = -52f;
            float rowStep = 50f;

            _originDd = AddLabeledDropdown(col, "Social Origin", BuildEnumLabels<SocialOrigin>(CharacterCatalog.GetSocialOriginLabel), ref y, rowStep, idx =>
            {
                if (_suppressCallbacks) return;
                _draft.socialOrigin = (SocialOrigin)idx;
                RefreshDerivedUI();
            });

            _upbringingDd = AddLabeledDropdown(col, "Upbringing", BuildEnumLabels<Upbringing>(CharacterCatalog.GetUpbringingLabel), ref y, rowStep, idx =>
            {
                if (_suppressCallbacks) return;
                _draft.upbringing = (Upbringing)idx;
                RefreshDerivedUI();
            });

            _momentDd = AddLabeledDropdown(col, "Defining Moment", BuildEnumLabels<DefiningMoment>(CharacterCatalog.GetDefiningMomentLabel), ref y, rowStep, idx =>
            {
                if (_suppressCallbacks) return;
                _draft.definingMoment = (DefiningMoment)idx;
                RefreshDerivedUI();
            });

            _ambitionDd = AddLabeledDropdown(col, "Ambition", BuildEnumLabels<Ambition>(CharacterCatalog.GetAmbitionLabel), ref y, rowStep, idx =>
            {
                if (_suppressCallbacks) return;
                _draft.ambition = (Ambition)idx;
                RefreshDerivedUI();
            });

            // Generated Backstory Summary Box
            RectTransform loreBox = BloodlinesUIHelper.CreatePanel(col, "LoreBox", _theme, _white,
                new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(10f, y - 148f), new Vector2(-10f, y - 4f), useMainMenuFrame: false, redOutline: true);

            _backstoryText = BloodlinesUIHelper.CreateText(loreBox, "Backstory", "", 13, TextAnchor.UpperLeft,
                BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 0.25f), new Vector2(1f, 1f), new Vector2(10f, 4f), new Vector2(-10f, -8f),
                _bodyFont, FontStyle.Italic);

            _lifepathBonusText = BloodlinesUIHelper.CreateText(loreBox, "Bonuses", "", 12, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 0f), new Vector2(1f, 0.26f), new Vector2(10f, 2f), new Vector2(-10f, -2f),
                _bodyFont, FontStyle.Bold);

            // Custom Bio InputField
            BloodlinesUIHelper.CreateText(col, "BioLbl", "Personal Bio (Optional)", 13, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(12f, 134f), new Vector2(-12f, 156f),
                _bodyFont, FontStyle.Bold);

            _bioInput = BloodlinesUIHelper.CreateInputField(col, "BioInput", _theme, _white, _bodyFont,
                "Write your lord's background, vows, or temperament...", 13,
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(12f, 12f), new Vector2(-12f, 130f));
            _bioInput.lineType = InputField.LineType.MultiLineNewline;
            _bioInput.characterLimit = CharacterCatalog.MaxBioLength;
            if (_bioInput.textComponent != null) _bioInput.textComponent.alignment = TextAnchor.UpperLeft;
            if (_bioInput.placeholder is Text ph) ph.alignment = TextAnchor.UpperLeft;
        }

        private void BuildAttributesColumn(Transform parent)
        {
            RectTransform col = BloodlinesUIHelper.CreatePanel(parent, "AttributesColumn", _theme, _white,
                new Vector2(0.66f, 0f), new Vector2(1f, 1f),
                new Vector2(6f, 94f), new Vector2(-18f, -92f), useMainMenuFrame: false);

            BloodlinesUIHelper.CreateNoticeHeader(col, "Hdr", "Beginning Attributes", _theme, _white, _displayFont,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(6f, -40f), new Vector2(-6f, -6f), 20);

            _pointsRemainingText = BloodlinesUIHelper.CreateText(col, "PointsRem", "", 15, TextAnchor.MiddleCenter,
                BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, -80f), new Vector2(-10f, -44f),
                _bodyFont, FontStyle.Bold);

            BloodlinesUIHelper.CreateText(col, "ColHeaders", "Attribute                      Alloc   LP   Total", 12, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.MutedGrey,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(14f, -104f), new Vector2(-14f, -82f),
                _bodyFont, FontStyle.Bold);

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            float topY = -108f;
            float rowH = 74f;

            for (int i = 0; i < 5; i++)
            {
                int idx = i;
                RectTransform row = BloodlinesUIHelper.CreatePanel(col, $"AttrRow_{i}", _theme, _white,
                    new Vector2(0f, 1f), new Vector2(1f, 1f),
                    new Vector2(10f, topY - (i + 1) * rowH + 6f), new Vector2(-10f, topY - i * rowH),
                    useMainMenuFrame: false);

                BloodlinesUIHelper.CreateText(row, "Name", CharacterCatalog.AttributeNames[i], 16, TextAnchor.UpperLeft,
                    BloodlinesUIHelper.GoldAccent,
                    new Vector2(0f, 0.50f), new Vector2(0.55f, 1f), new Vector2(12f, 0f), new Vector2(0f, -6f),
                    _bodyFont, FontStyle.Bold);

                BloodlinesUIHelper.CreateText(row, "Desc", CharacterCatalog.AttributeShortDescriptions[i], 11, TextAnchor.LowerLeft,
                    BloodlinesUIHelper.MutedGrey,
                    new Vector2(0f, 0f), new Vector2(0.62f, 0.55f), new Vector2(12f, 6f), new Vector2(0f, 0f),
                    _bodyFont, FontStyle.Normal);

                StyledButton minusBtn = BloodlinesUIHelper.CreateButton(row, "MinusBtn", "−", 18, _bodyFont, b1, _white, false,
                    new Vector2(0.52f, 0.5f), new Vector2(0.52f, 0.5f), new Vector2(-18f, -18f), new Vector2(18f, 18f),
                    () => OnAttributeDelta(idx, -1));
                _attrMinusBtns[i] = minusBtn.button;

                _attrValTexts[i] = BloodlinesUIHelper.CreateText(row, "AllocVal", "3", 17, TextAnchor.MiddleCenter,
                    BloodlinesUIHelper.MainWhite,
                    new Vector2(0.62f, 0.5f), new Vector2(0.62f, 0.5f), new Vector2(-18f, -18f), new Vector2(18f, 18f),
                    _bodyFont, FontStyle.Bold);

                StyledButton plusBtn = BloodlinesUIHelper.CreateButton(row, "PlusBtn", "+", 18, _bodyFont, b1, _white, false,
                    new Vector2(0.72f, 0.5f), new Vector2(0.72f, 0.5f), new Vector2(-18f, -18f), new Vector2(18f, 18f),
                    () => OnAttributeDelta(idx, +1));
                _attrPlusBtns[i] = plusBtn.button;

                _attrBonusTexts[i] = BloodlinesUIHelper.CreateText(row, "LpBonus", "+0", 14, TextAnchor.MiddleCenter,
                    BloodlinesUIHelper.MainWhite,
                    new Vector2(0.83f, 0.5f), new Vector2(0.83f, 0.5f), new Vector2(-20f, -18f), new Vector2(20f, 18f),
                    _bodyFont, FontStyle.Bold);

                _attrFinalTexts[i] = BloodlinesUIHelper.CreateText(row, "FinalVal", "3", 19, TextAnchor.MiddleCenter,
                    BloodlinesUIHelper.GoldAccent,
                    new Vector2(0.93f, 0.5f), new Vector2(0.93f, 0.5f), new Vector2(-20f, -18f), new Vector2(20f, 18f),
                    _bodyFont, FontStyle.Bold);
            }

            // Note box
            BloodlinesUIHelper.CreateText(col, "TipNote",
                "<i>Older characters gain +1 attribute point per 10 years over 20, plus starting Renown and Gold. " +
                "All lords age on their exact birthday each year.</i>",
                12, TextAnchor.LowerLeft, BloodlinesUIHelper.MutedGrey,
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(14f, 12f), new Vector2(-14f, 66f),
                _bodyFont, FontStyle.Normal);
        }

        private Dropdown AddLabeledDropdown(Transform parent, string label, List<string> options, ref float y, float step, UnityEngine.Events.UnityAction<int> onChanged)
        {
            BloodlinesUIHelper.CreateText(parent, label + "Lbl", label, 13, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(12f, y - 16f), new Vector2(-12f, y),
                _bodyFont, FontStyle.Bold);

            Dropdown dd = BloodlinesUIHelper.CreateDropdown(parent, label + "Dd", _theme, _white, _bodyFont, options, 13,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(12f, y - 46f), new Vector2(-12f, y - 17f),
                onChanged);
            y -= (step + 6f);
            return dd;
        }

        private static List<string> BuildEnumLabels<T>(Func<T, string> labelFn) where T : Enum
        {
            Array vals = Enum.GetValues(typeof(T));
            var list = new List<string>(vals.Length);
            for (int i = 0; i < vals.Length; i++)
                list.Add(labelFn((T)vals.GetValue(i)));
            return list;
        }
    }
}
