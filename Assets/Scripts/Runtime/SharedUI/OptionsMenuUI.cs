using UnityEngine;
using UnityEngine.UI;

namespace WarGame
{
    /// <summary>
    /// Compact Bloodlines-styled Options modal featuring the Gameplay tab with the
    /// UnlockAllTabsFromDayOne Veteran Override toggle and UI Font Scale selector.
    /// </summary>
    public sealed class OptionsMenuUI : MonoBehaviour
    {
        public bool IsOpen => _modalRoot != null && _modalRoot.activeSelf;

        private BloodlinesUITheme _theme;
        private Font _displayFont;
        private Font _bodyFont;
        private Sprite _white;

        private GameObject _modalRoot;
        private StyledButton _unlockAllTabsBtn;
        private Text _unlockAllStatusText;
        private readonly StyledButton[] _fontScaleBtns = new StyledButton[3];

        public void Initialize(Transform canvasRoot, BloodlinesUITheme theme)
        {
            _theme = theme;
            Font fallback = ProceduralArt.GetGameFont();
            _displayFont = theme != null && theme.displayFont != null ? theme.displayFont : fallback;
            _bodyFont = theme != null && theme.bodyFont != null ? theme.bodyFont : fallback;
            _white = ProceduralArt.GetWhitePixel();

            BuildModal(canvasRoot);
            _modalRoot.SetActive(false);
        }

        public void Open()
        {
            if (_modalRoot == null) return;
            _modalRoot.SetActive(true);
            _modalRoot.transform.SetAsLastSibling();
            RefreshNow();
        }

        public void Close()
        {
            if (_modalRoot != null)
                _modalRoot.SetActive(false);
        }

        public void Toggle()
        {
            if (IsOpen) Close();
            else Open();
        }

        public void RefreshNow()
        {
            if (_modalRoot == null) return;

            bool unlockAll = GameSettingsData.UnlockAllTabsFromDayOne;
            BloodlinesUIHelper.SetButtonActiveStyle(_unlockAllTabsBtn, _white, unlockAll);
            if (_unlockAllTabsBtn.label != null)
                _unlockAllTabsBtn.label.text = unlockAll ? "ON" : "OFF";
            if (_unlockAllStatusText != null)
                _unlockAllStatusText.text = unlockAll
                    ? "<color=#8CD97A>All late-game tabs unlocked from Day 1 (Veteran Override active).</color>"
                    : "<color=#C8C2B8>Progressive declutter active — late-game tabs dim until unlocked.</color>";

            float scale = GameSettingsData.UiFontScale;
            for (int i = 0; i < _fontScaleBtns.Length; i++)
            {
                bool active = Mathf.Abs(scale - GameSettingsData.FontScalePresets[i]) < 0.04f;
                BloodlinesUIHelper.SetButtonActiveStyle(_fontScaleBtns[i], _white, active);
            }
        }

        private void BuildModal(Transform canvasRoot)
        {
            _modalRoot = new GameObject("OptionsMenuModalRoot");
            _modalRoot.transform.SetParent(canvasRoot, false);
            RectTransform full = _modalRoot.AddComponent<RectTransform>();
            full.anchorMin = Vector2.zero;
            full.anchorMax = Vector2.one;
            full.offsetMin = Vector2.zero;
            full.offsetMax = Vector2.zero;

            Image dim = _modalRoot.AddComponent<Image>();
            dim.sprite = _white;
            dim.color = new Color(0.02f, 0.02f, 0.02f, 0.72f);

            RectTransform card = BloodlinesUIHelper.CreatePanel(_modalRoot.transform, "OptionsCard", _theme, _white,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(-310f, -210f), new Vector2(310f, 210f), useMainMenuFrame: true, redOutline: true);

            Text title = BloodlinesUIHelper.CreateText(card, "Title", "Options", 32, TextAnchor.MiddleCenter,
                BloodlinesUIHelper.RedHover,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(20f, -58f), new Vector2(-20f, -10f),
                _displayFont, FontStyle.Normal);
            FontSizeScaler.Register(title, 32);

            BloodlinesUIHelper.CreateCloseButton(card, _theme, _white, Close);

            BloodlinesUIHelper.CreateNoticeHeader(card, "GameplayTabHdr", "Gameplay", _theme, _white, _displayFont,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(24f, -98f), new Vector2(-24f, -64f), 20);

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;

            // Row 1: Veteran Override Toggle (UnlockAllTabsFromDayOne)
            Text toggleLbl = BloodlinesUIHelper.CreateText(card, "UnlockTabsLbl",
                "<b>Unlock All Tabs From Day One</b>\n<size=11><color=#A8A29A>Veteran Override — skip progressive dimming</color></size>",
                14, TextAnchor.MiddleLeft, BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(28f, -172f), new Vector2(-132f, -116f),
                _bodyFont, FontStyle.Normal);
            FontSizeScaler.Register(toggleLbl, 14);

            _unlockAllTabsBtn = BloodlinesUIHelper.CreateButton(card, "UnlockTabsToggleBtn", "OFF", 14, _bodyFont,
                b3, _white, false,
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-124f, -162f), new Vector2(-28f, -124f),
                () =>
                {
                    GameSettingsData.UnlockAllTabsFromDayOne = !GameSettingsData.UnlockAllTabsFromDayOne;
                    RefreshNow();
                });
            if (_unlockAllTabsBtn.label != null) FontSizeScaler.Register(_unlockAllTabsBtn.label, 14);

            _unlockAllStatusText = BloodlinesUIHelper.CreateText(card, "UnlockTabsStatus", "", 12,
                TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(28f, -200f), new Vector2(-28f, -172f),
                _bodyFont, FontStyle.Italic);
            FontSizeScaler.Register(_unlockAllStatusText, 12);

            // Row 2: UI Font Scale (100% / 115% / 130%)
            Text scaleLbl = BloodlinesUIHelper.CreateText(card, "FontScaleLbl",
                "<b>HUD & Alert Font Scale</b>", 14, TextAnchor.MiddleLeft, BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(28f, -246f), new Vector2(-28f, -218f),
                _bodyFont, FontStyle.Normal);
            FontSizeScaler.Register(scaleLbl, 14);

            for (int i = 0; i < 3; i++)
            {
                int idx = i;
                float x0 = 28f + i * 190f;
                _fontScaleBtns[i] = BloodlinesUIHelper.CreateButton(card, $"FontScaleBtn_{i}",
                    GameSettingsData.FontScaleLabels[i], 13, _bodyFont, b1, _white, i == 0,
                    new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(x0, -290f), new Vector2(x0 + 180f, -252f),
                    () =>
                    {
                        GameSettingsData.UiFontScale = GameSettingsData.FontScalePresets[idx];
                        RefreshNow();
                    });
                if (_fontScaleBtns[i].label != null) FontSizeScaler.Register(_fontScaleBtns[i].label, 13);
            }

            // Footer Close Button
            StyledButton doneBtn = BloodlinesUIHelper.CreateButton(card, "DoneBtn", "Close", 15, _bodyFont,
                b1, _white, false,
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(-90f, 20f), new Vector2(90f, 60f),
                Close);
            if (doneBtn.label != null) FontSizeScaler.Register(doneBtn.label, 15);
        }
    }
}
