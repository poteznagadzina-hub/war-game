using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace WarGame
{
    public struct StyledButton
    {
        public Button button;
        public Image image;
        public Text label;
        public BloodlinesButtonSprites set;
    }

    /// <summary>
    /// Shared Bloodlines UI palette constants and programmatic uGUI widget factories.
    /// </summary>
    public static class BloodlinesUIHelper
    {
        public static readonly Color MainRed = new Color(0.663f, 0.051f, 0.004f, 1f);     // #A90D01
        public static readonly Color RedHover = new Color(0.855f, 0f, 0f, 1f);            // #DA0000
        public static readonly Color MainBlack = new Color(0.067f, 0.067f, 0.067f, 0.94f); // #111111
        public static readonly Color MainWhite = new Color(0.824f, 0.824f, 0.824f, 1f);   // #D2D2D2
        public static readonly Color MutedGrey = new Color(0.58f, 0.58f, 0.58f, 1f);
        public static readonly Color OrgCyanTint = new Color(0.50f, 0.88f, 1f, 1f);
        public static readonly Color SliderRedTint = new Color(0.86f, 0.14f, 0.10f, 1f);
        public static readonly Color GoldAccent = new Color(0.92f, 0.76f, 0.34f, 1f);

        public static RectTransform CreatePanel(Transform parent, string name, BloodlinesUITheme theme, Sprite white,
            Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax,
            bool useMainMenuFrame, bool redOutline = false)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = offsetMin;
            rt.offsetMax = offsetMax;

            Image bg = go.AddComponent<Image>();
            Sprite bgSpr = theme != null
                ? (useMainMenuFrame ? theme.frameMainMenu : theme.frameBackground)
                : null;
            if (bgSpr != null)
            {
                bg.sprite = bgSpr;
                bg.type = useMainMenuFrame ? Image.Type.Sliced : Image.Type.Simple;
                bg.pixelsPerUnitMultiplier = 1f;
                bg.color = Color.white;
            }
            else
            {
                bg.sprite = white;
                bg.color = MainBlack;
            }

            if (!useMainMenuFrame || redOutline)
            {
                Sprite olSpr = theme != null ? (redOutline ? theme.frameOutlineRed : theme.frameOutline) : null;
                if (olSpr != null)
                {
                    GameObject borderGo = new GameObject("FrameOutline");
                    borderGo.transform.SetParent(rt, false);
                    RectTransform bRt = borderGo.AddComponent<RectTransform>();
                    bRt.anchorMin = Vector2.zero;
                    bRt.anchorMax = Vector2.one;
                    bRt.offsetMin = Vector2.zero;
                    bRt.offsetMax = Vector2.zero;
                    Image border = borderGo.AddComponent<Image>();
                    border.raycastTarget = false;
                    border.sprite = olSpr;
                    border.type = Image.Type.Sliced;
                    border.pixelsPerUnitMultiplier = 1f;
                }
            }

            return rt;
        }

        public static RectTransform CreateNoticeHeader(Transform parent, string name, string title,
            BloodlinesUITheme theme, Sprite white, Font displayFont,
            Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax, int fontSize = 22)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = offsetMin;
            rt.offsetMax = offsetMax;

            Image bg = go.AddComponent<Image>();
            bg.raycastTarget = false;
            if (theme != null && theme.frameNotice != null)
            {
                bg.sprite = theme.frameNotice;
                bg.type = Image.Type.Sliced;
                bg.pixelsPerUnitMultiplier = 1f;
            }
            else
            {
                bg.sprite = white;
                bg.color = new Color(0.18f, 0.04f, 0.04f, 0.85f);
            }

            CreateText(rt, "Text", title, fontSize, TextAnchor.MiddleCenter, MainWhite,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, displayFont, FontStyle.Normal);
            return rt;
        }

        public static StyledButton CreateButton(Transform parent, string name, string label, int fontSize, Font font,
            BloodlinesButtonSprites spriteSet, Sprite white, bool activeRed,
            Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax,
            UnityAction onClick)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = offsetMin;
            rt.offsetMax = offsetMax;

            Image img = go.AddComponent<Image>();
            img.type = Image.Type.Sliced;
            img.pixelsPerUnitMultiplier = 1f;

            Button btn = go.AddComponent<Button>();
            btn.targetGraphic = img;
            if (onClick != null) btn.onClick.AddListener(onClick);
            UIButtonSound sfx = go.AddComponent<UIButtonSound>();
            sfx.soundKind = activeRed ? UIButtonSoundKind.Confirm : UIButtonSoundKind.Standard;

            Text txt = CreateText(rt, "Label", label, fontSize, TextAnchor.MiddleCenter, MainWhite,
                Vector2.zero, Vector2.one, new Vector2(8f, 2f), new Vector2(-8f, -2f), font, FontStyle.Normal, protectOverflow: true);

            StyledButton sb = new StyledButton
            {
                button = btn,
                image = img,
                label = txt,
                set = spriteSet
            };
            SetButtonActiveStyle(sb, white, activeRed);
            return sb;
        }

        public static void SetButtonActiveStyle(StyledButton sb, Sprite white, bool isRedActive)
        {
            if (sb.button == null || sb.image == null) return;

            if (sb.set.greyDefault != null)
            {
                sb.button.transition = Selectable.Transition.SpriteSwap;
                Sprite normal = isRedActive && sb.set.redDefault != null ? sb.set.redDefault : sb.set.greyDefault;
                Sprite hover = isRedActive && sb.set.redHover != null ? sb.set.redHover : sb.set.greyHover;
                sb.image.sprite = normal;
                sb.image.color = Color.white;
                sb.button.spriteState = new SpriteState
                {
                    highlightedSprite = hover != null ? hover : normal,
                    pressedSprite = sb.set.pressed != null ? sb.set.pressed : normal,
                    selectedSprite = normal,
                    disabledSprite = sb.set.disabled != null ? sb.set.disabled : normal
                };
            }
            else
            {
                sb.image.sprite = white;
                sb.image.color = isRedActive ? MainRed : new Color(0.22f, 0.22f, 0.22f, 1f);
            }
        }

        public static Image CreateProgressBar(Transform parent, string name, BloodlinesUITheme theme, Sprite white,
            Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax,
            bool isSegmented, Color fillTint)
        {
            GameObject bg = new GameObject(name + "_Bg");
            bg.transform.SetParent(parent, false);
            RectTransform bgRt = bg.AddComponent<RectTransform>();
            bgRt.anchorMin = anchorMin;
            bgRt.anchorMax = anchorMax;
            bgRt.offsetMin = offsetMin;
            bgRt.offsetMax = offsetMax;

            Image bgImg = bg.AddComponent<Image>();
            bgImg.raycastTarget = false;
            Sprite emptySpr = theme != null ? (isSegmented ? theme.sliderEmpty : theme.barEmpty) : null;
            bgImg.sprite = emptySpr != null ? emptySpr : white;
            bgImg.color = emptySpr != null ? Color.white : new Color(0.08f, 0.08f, 0.08f, 0.95f);

            GameObject fill = new GameObject(name + "_Fill");
            fill.transform.SetParent(bgRt, false);
            RectTransform fRt = fill.AddComponent<RectTransform>();
            fRt.anchorMin = Vector2.zero;
            fRt.anchorMax = Vector2.one;
            fRt.offsetMin = Vector2.zero;
            fRt.offsetMax = Vector2.zero;

            Image fImg = fill.AddComponent<Image>();
            fImg.raycastTarget = false;
            Sprite fullSpr = theme != null ? (isSegmented ? theme.sliderFull : theme.barFull) : null;
            fImg.sprite = fullSpr != null ? fullSpr : white;
            fImg.type = Image.Type.Filled;
            fImg.fillMethod = Image.FillMethod.Horizontal;
            fImg.fillOrigin = (int)Image.OriginHorizontal.Left;
            fImg.fillAmount = 1f;
            fImg.color = fullSpr != null ? fillTint : MainRed;
            return fImg;
        }

        public static Slider CreateSlider(Transform parent, string name, BloodlinesUITheme theme, Sprite white,
            Vector2 anchorMin, Vector2 anchorMax, UnityAction<float> onChanged)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            GameObject bgGo = new GameObject("Background");
            bgGo.transform.SetParent(rt, false);
            RectTransform bgRt = bgGo.AddComponent<RectTransform>();
            bgRt.anchorMin = Vector2.zero;
            bgRt.anchorMax = Vector2.one;
            bgRt.offsetMin = Vector2.zero;
            bgRt.offsetMax = Vector2.zero;
            Image bgImg = bgGo.AddComponent<Image>();
            bgImg.sprite = theme != null && theme.sliderEmpty != null ? theme.sliderEmpty : white;
            bgImg.color = theme != null && theme.sliderEmpty != null ? Color.white : new Color(0.15f, 0.15f, 0.15f, 1f);

            GameObject fillArea = new GameObject("Fill Area");
            fillArea.transform.SetParent(rt, false);
            RectTransform faRt = fillArea.AddComponent<RectTransform>();
            faRt.anchorMin = Vector2.zero;
            faRt.anchorMax = Vector2.one;
            faRt.offsetMin = new Vector2(4f, 3f);
            faRt.offsetMax = new Vector2(-4f, -3f);

            GameObject fill = new GameObject("Fill");
            fill.transform.SetParent(faRt, false);
            RectTransform fRt = fill.AddComponent<RectTransform>();
            fRt.anchorMin = Vector2.zero;
            fRt.anchorMax = Vector2.one;
            fRt.offsetMin = Vector2.zero;
            fRt.offsetMax = Vector2.zero;
            Image fImg = fill.AddComponent<Image>();
            fImg.sprite = theme != null && theme.sliderFull != null ? theme.sliderFull : white;
            fImg.type = Image.Type.Filled;
            fImg.fillMethod = Image.FillMethod.Horizontal;
            fImg.fillOrigin = 0;
            fImg.color = SliderRedTint;

            GameObject handleArea = new GameObject("Handle Slide Area");
            handleArea.transform.SetParent(rt, false);
            RectTransform haRt = handleArea.AddComponent<RectTransform>();
            haRt.anchorMin = Vector2.zero;
            haRt.anchorMax = Vector2.one;
            haRt.offsetMin = new Vector2(8f, 0f);
            haRt.offsetMax = new Vector2(-8f, 0f);

            GameObject handle = new GameObject("Handle");
            handle.transform.SetParent(haRt, false);
            RectTransform hRt = handle.AddComponent<RectTransform>();
            hRt.anchorMin = new Vector2(0f, 0f);
            hRt.anchorMax = new Vector2(0f, 1f);
            hRt.sizeDelta = new Vector2(20f, 4f);
            Image hImg = handle.AddComponent<Image>();
            hImg.sprite = theme != null && theme.sliderHandle != null ? theme.sliderHandle : white;
            hImg.preserveAspect = true;
            hImg.color = Color.white;

            Slider slider = go.AddComponent<Slider>();
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.fillRect = fRt;
            slider.handleRect = hRt;
            slider.targetGraphic = hImg;
            if (onChanged != null) slider.onValueChanged.AddListener(onChanged);
            return slider;
        }

        public static InputField CreateInputField(Transform parent, string name, BloodlinesUITheme theme, Sprite white, Font bodyFont,
            string placeholderText, int fontSize,
            Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = offsetMin;
            rt.offsetMax = offsetMax;

            Image bg = go.AddComponent<Image>();
            bg.sprite = theme != null && theme.inputFieldBg != null ? theme.inputFieldBg : white;
            bg.type = Image.Type.Simple;
            bg.color = theme != null && theme.inputFieldBg != null ? Color.white : new Color(0.12f, 0.12f, 0.12f, 1f);

            Text ph = CreateText(rt, "Placeholder", placeholderText, fontSize, TextAnchor.MiddleLeft, MutedGrey,
                Vector2.zero, Vector2.one, new Vector2(12f, 4f), new Vector2(-12f, -4f), bodyFont, FontStyle.Italic);

            Text txt = CreateText(rt, "Text", "", fontSize, TextAnchor.MiddleLeft, MainWhite,
                Vector2.zero, Vector2.one, new Vector2(12f, 4f), new Vector2(-12f, -4f), bodyFont, FontStyle.Normal);
            txt.supportRichText = false;

            InputField field = go.AddComponent<InputField>();
            field.targetGraphic = bg;
            field.textComponent = txt;
            field.placeholder = ph;
            field.caretColor = RedHover;
            field.selectionColor = new Color(0.66f, 0.05f, 0.01f, 0.45f);
            field.characterLimit = 32;
            return field;
        }

        public static Dropdown CreateDropdown(Transform parent, string name, BloodlinesUITheme theme, Sprite white, Font bodyFont,
            System.Collections.Generic.List<string> options, int fontSize,
            Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax,
            UnityAction<int> onValueChanged = null)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = offsetMin;
            rt.offsetMax = offsetMax;

            Image bg = go.AddComponent<Image>();
            bg.sprite = theme != null && theme.inputFieldBg != null ? theme.inputFieldBg : white;
            bg.type = Image.Type.Simple;
            bg.color = theme != null && theme.inputFieldBg != null ? Color.white : new Color(0.14f, 0.12f, 0.12f, 0.98f);

            Text label = CreateText(rt, "Label", "", fontSize, TextAnchor.MiddleLeft, MainWhite,
                Vector2.zero, Vector2.one, new Vector2(10f, 2f), new Vector2(-26f, -2f), bodyFont, FontStyle.Normal);
            label.raycastTarget = false;

            Text arrow = CreateText(rt, "Arrow", "▾", fontSize, TextAnchor.MiddleCenter, GoldAccent,
                new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-24f, 0f), new Vector2(-4f, 0f), bodyFont, FontStyle.Bold);
            arrow.raycastTarget = false;

            // Template
            GameObject templateGo = new GameObject("Template");
            templateGo.transform.SetParent(rt, false);
            RectTransform tmplRt = templateGo.AddComponent<RectTransform>();
            tmplRt.anchorMin = new Vector2(0f, 0f);
            tmplRt.anchorMax = new Vector2(1f, 0f);
            tmplRt.pivot = new Vector2(0.5f, 1f);
            tmplRt.anchoredPosition = new Vector2(0f, -2f);
            tmplRt.sizeDelta = new Vector2(0f, 210f);

            Image tmplBg = templateGo.AddComponent<Image>();
            tmplBg.sprite = white;
            tmplBg.color = new Color(0.09f, 0.08f, 0.08f, 0.98f);

            ScrollRect sr = templateGo.AddComponent<ScrollRect>();
            sr.horizontal = false;
            sr.vertical = true;
            sr.movementType = ScrollRect.MovementType.Clamped;
            sr.scrollSensitivity = 32f;

            // Viewport
            GameObject vpGo = new GameObject("Viewport");
            vpGo.transform.SetParent(tmplRt, false);
            RectTransform vpRt = vpGo.AddComponent<RectTransform>();
            vpRt.anchorMin = Vector2.zero;
            vpRt.anchorMax = Vector2.one;
            vpRt.offsetMin = new Vector2(2f, 2f);
            vpRt.offsetMax = new Vector2(-2f, -2f);
            vpGo.AddComponent<RectMask2D>();
            Image vpImg = vpGo.AddComponent<Image>();
            vpImg.sprite = white;
            vpImg.color = new Color(0f, 0f, 0f, 0.01f);

            // Content
            GameObject contentGo = new GameObject("Content");
            contentGo.transform.SetParent(vpRt, false);
            RectTransform cRt = contentGo.AddComponent<RectTransform>();
            cRt.anchorMin = new Vector2(0f, 1f);
            cRt.anchorMax = new Vector2(1f, 1f);
            cRt.pivot = new Vector2(0.5f, 1f);
            cRt.anchoredPosition = Vector2.zero;
            cRt.sizeDelta = new Vector2(0f, 30f);

            // Item
            GameObject itemGo = new GameObject("Item");
            itemGo.transform.SetParent(cRt, false);
            RectTransform itemRt = itemGo.AddComponent<RectTransform>();
            itemRt.anchorMin = new Vector2(0f, 0.5f);
            itemRt.anchorMax = new Vector2(1f, 0.5f);
            itemRt.sizeDelta = new Vector2(0f, 28f);

            Toggle toggle = itemGo.AddComponent<Toggle>();
            GameObject itemBgGo = new GameObject("Item Background");
            itemBgGo.transform.SetParent(itemRt, false);
            RectTransform ibRt = itemBgGo.AddComponent<RectTransform>();
            ibRt.anchorMin = Vector2.zero;
            ibRt.anchorMax = Vector2.one;
            ibRt.offsetMin = Vector2.zero;
            ibRt.offsetMax = Vector2.zero;
            Image itemBg = itemBgGo.AddComponent<Image>();
            itemBg.sprite = white;
            itemBg.color = new Color(0.18f, 0.14f, 0.14f, 1f);

            GameObject checkGo = new GameObject("Item Checkmark");
            checkGo.transform.SetParent(itemRt, false);
            RectTransform ckRt = checkGo.AddComponent<RectTransform>();
            ckRt.anchorMin = new Vector2(0f, 0.5f);
            ckRt.anchorMax = new Vector2(0f, 0.5f);
            ckRt.sizeDelta = new Vector2(6f, 22f);
            ckRt.anchoredPosition = new Vector2(5f, 0f);
            Image ckImg = checkGo.AddComponent<Image>();
            ckImg.sprite = white;
            ckImg.color = GoldAccent;

            Text itemLbl = CreateText(itemRt, "Item Label", "", fontSize, TextAnchor.MiddleLeft, MainWhite,
                Vector2.zero, Vector2.one, new Vector2(14f, 1f), new Vector2(-8f, -1f), bodyFont, FontStyle.Normal);

            toggle.targetGraphic = itemBg;
            toggle.graphic = ckImg;
            toggle.colors = new ColorBlock
            {
                normalColor = new Color(0.14f, 0.12f, 0.12f, 1f),
                highlightedColor = new Color(0.45f, 0.10f, 0.08f, 1f),
                pressedColor = MainRed,
                selectedColor = new Color(0.32f, 0.10f, 0.08f, 1f),
                disabledColor = new Color(0.10f, 0.10f, 0.10f, 0.5f),
                colorMultiplier = 1f,
                fadeDuration = 0.06f
            };

            sr.viewport = vpRt;
            sr.content = cRt;
            templateGo.SetActive(false);

            Dropdown dd = go.AddComponent<Dropdown>();
            dd.targetGraphic = bg;
            dd.template = tmplRt;
            dd.captionText = label;
            dd.itemText = itemLbl;
            if (options != null && options.Count > 0)
            {
                dd.AddOptions(options);
                dd.value = 0;
            }
            dd.RefreshShownValue();
            if (onValueChanged != null) dd.onValueChanged.AddListener(onValueChanged);
            return dd;
        }

        public static ScrollRect CreateScrollView(Transform parent, string name, float spacing,
            Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax,
            out RectTransform contentRt)
        {
            Sprite white = ProceduralArt.GetWhitePixel();

            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = offsetMin;
            rt.offsetMax = offsetMax;

            // Transparent raycast blocker across full scroll area so scroll-wheel never leaks to world map
            Image rootImg = go.AddComponent<Image>();
            rootImg.sprite = white;
            rootImg.color = new Color(0f, 0f, 0f, 0.01f);
            rootImg.raycastTarget = true;

            GameObject viewport = new GameObject("Viewport");
            viewport.transform.SetParent(rt, false);
            RectTransform vpRt = viewport.AddComponent<RectTransform>();
            vpRt.anchorMin = Vector2.zero;
            vpRt.anchorMax = Vector2.one;
            vpRt.pivot = new Vector2(0f, 1f);
            vpRt.offsetMin = Vector2.zero;
            vpRt.offsetMax = Vector2.zero;
            viewport.AddComponent<RectMask2D>();
            Image vpImg = viewport.AddComponent<Image>();
            vpImg.sprite = white;
            vpImg.color = new Color(0f, 0f, 0f, 0.01f);
            vpImg.raycastTarget = true;

            GameObject content = new GameObject("Content");
            content.transform.SetParent(vpRt, false);
            contentRt = content.AddComponent<RectTransform>();
            contentRt.anchorMin = new Vector2(0f, 1f);
            contentRt.anchorMax = new Vector2(1f, 1f);
            contentRt.pivot = new Vector2(0.5f, 1f);
            contentRt.offsetMin = Vector2.zero;
            contentRt.offsetMax = Vector2.zero;

            VerticalLayoutGroup vlg = content.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = spacing;
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            ContentSizeFitter csf = content.AddComponent<ContentSizeFitter>();
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            // Slim Bloodlines-styled vertical scrollbar (8px wide right track + crimson/gold handle)
            GameObject sbGo = new GameObject("ScrollbarVertical");
            sbGo.transform.SetParent(rt, false);
            RectTransform sbRt = sbGo.AddComponent<RectTransform>();
            sbRt.anchorMin = new Vector2(1f, 0f);
            sbRt.anchorMax = new Vector2(1f, 1f);
            sbRt.pivot = new Vector2(1f, 1f);
            sbRt.sizeDelta = new Vector2(8f, 0f);
            sbRt.anchoredPosition = Vector2.zero;

            Image sbTrack = sbGo.AddComponent<Image>();
            sbTrack.sprite = white;
            sbTrack.color = new Color(0.05f, 0.045f, 0.045f, 0.80f);

            GameObject slideArea = new GameObject("Sliding Area");
            slideArea.transform.SetParent(sbRt, false);
            RectTransform slideRt = slideArea.AddComponent<RectTransform>();
            slideRt.anchorMin = Vector2.zero;
            slideRt.anchorMax = Vector2.one;
            slideRt.offsetMin = new Vector2(1f, 2f);
            slideRt.offsetMax = new Vector2(-1f, -2f);

            GameObject handleGo = new GameObject("Handle");
            handleGo.transform.SetParent(slideRt, false);
            RectTransform handleRt = handleGo.AddComponent<RectTransform>();
            handleRt.anchorMin = Vector2.zero;
            handleRt.anchorMax = Vector2.one;
            handleRt.offsetMin = Vector2.zero;
            handleRt.offsetMax = Vector2.zero;

            Image handleImg = handleGo.AddComponent<Image>();
            handleImg.sprite = white;
            handleImg.color = Color.white;

            Scrollbar scrollbar = sbGo.AddComponent<Scrollbar>();
            scrollbar.direction = Scrollbar.Direction.BottomToTop;
            scrollbar.handleRect = handleRt;
            scrollbar.targetGraphic = handleImg;
            scrollbar.transition = Selectable.Transition.ColorTint;
            scrollbar.colors = new ColorBlock
            {
                normalColor = new Color(0.74f, 0.14f, 0.10f, 0.90f),
                highlightedColor = GoldAccent,
                pressedColor = RedHover,
                selectedColor = new Color(0.74f, 0.14f, 0.10f, 0.90f),
                disabledColor = new Color(0.28f, 0.26f, 0.26f, 0.45f),
                colorMultiplier = 1f,
                fadeDuration = 0.08f
            };

            ScrollRect sr = go.AddComponent<ScrollRect>();
            sr.viewport = vpRt;
            sr.content = contentRt;
            sr.horizontal = false;
            sr.vertical = true;
            sr.inertia = true;
            sr.decelerationRate = 0.12f;
            sr.scrollSensitivity = 48f;
            sr.movementType = ScrollRect.MovementType.Clamped;
            sr.verticalScrollbar = scrollbar;
            sr.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHideAndExpandViewport;
            sr.verticalScrollbarSpacing = 4f;
            return sr;
        }

        public static void CreateCloseButton(Transform parent, BloodlinesUITheme theme, Sprite white, UnityAction onClick)
        {
            GameObject go = new GameObject("CloseBtn");
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin = new Vector2(1f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.offsetMin = new Vector2(-50f, -50f);
            rt.offsetMax = new Vector2(-14f, -14f);

            Image img = go.AddComponent<Image>();
            img.sprite = theme != null && theme.closeGrey != null ? theme.closeGrey : white;
            img.preserveAspect = true;

            Button btn = go.AddComponent<Button>();
            btn.targetGraphic = img;
            if (theme != null && theme.closeRed != null)
            {
                btn.transition = Selectable.Transition.SpriteSwap;
                btn.spriteState = new SpriteState
                {
                    highlightedSprite = theme.closeRed,
                    pressedSprite = theme.closeRed,
                    selectedSprite = theme.closeGrey
                };
            }
            if (onClick != null) btn.onClick.AddListener(onClick);
            UIButtonSound sfx = go.AddComponent<UIButtonSound>();
            sfx.soundKind = UIButtonSoundKind.Back;
        }

        public static Text CreateText(Transform parent, string name, string content, int size, TextAnchor align, Color color,
            Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax, Font font, FontStyle style,
            bool protectOverflow = false)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = offsetMin;
            rt.offsetMax = offsetMax;

            Text t = go.AddComponent<Text>();
            t.font = font;
            t.text = content;
            t.fontSize = size;
            t.alignment = align;
            t.color = color;
            t.fontStyle = style;
            t.supportRichText = true;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Truncate;
            FontSizeScaler.Attach(t, size, protectOverflow);
            return t;
        }
    }
}
