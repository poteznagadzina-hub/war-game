using System;
using UnityEngine;
using UnityEngine.UI;
using WarGame.Campaign;

namespace WarGame
{
    /// <summary>
    /// Compact, non-blocking Bloodlines overlay card shared by the Campaign Map Tutorial (4 steps)
    /// and the Tactical Battle Tutorial (3 steps). Provides a subtle UI highlight pulse ring,
    /// crisp Skip Tutorial button on every step, post-skip sandbox prompt, and Tutorial Complete card.
    /// </summary>
    public class TutorialOverlayCardUI : MonoBehaviour
    {
        public static TutorialOverlayCardUI Instance { get; private set; }

        private const float CardWidth = 420f;
        private const float CampaignTopOffset = 72f;
        private const float BattleTopOffset = 128f;
        private const float ScreenEdgeMargin = 12f;

        private BloodlinesUITheme _theme;
        private Font _displayFont;
        private Font _bodyFont;
        private Sprite _white;

        private RectTransform _canvasRt;
        private GameObject _root;
        private RectTransform _cardRt;
        private Image _cardOutline;

        private Text _badgeText;
        private Text _titleText;
        private Text _instructionText;
        private Text _hintText;

        private GameObject _actionRow;
        private StyledButton _skipBtn;
        private StyledButton _primaryBtn;
        private StyledButton _secondaryBtn;

        private RectTransform _pulseRingRt;
        private Image _pulseRingImg;
        private RectTransform _pulseTarget;

        private Action _onSkip;
        private Action _onPrimary;
        private Action _onSecondary;

        private bool _isBattleLayout;
        private bool _isTransientTip;
        private float _transientTimer;

        public bool IsVisible => _root != null && _root.activeSelf;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        public void Initialize(Transform canvasRoot, BloodlinesUITheme theme)
        {
            _theme = theme;
            _canvasRt = canvasRoot as RectTransform;
            Font fallback = ProceduralArt.GetGameFont();
            _displayFont = theme != null && theme.displayFont != null ? theme.displayFont : fallback;
            _bodyFont = theme != null && theme.bodyFont != null ? theme.bodyFont : fallback;
            _white = ProceduralArt.GetWhitePixel();

            BuildPulseRing(canvasRoot);
            BuildCard(canvasRoot);
            Hide();
        }

        private void BuildPulseRing(Transform canvasRoot)
        {
            GameObject ringGo = new GameObject("TutorialPulseRing");
            ringGo.transform.SetParent(canvasRoot, false);
            _pulseRingRt = ringGo.AddComponent<RectTransform>();
            _pulseRingRt.anchorMin = new Vector2(0.5f, 0.5f);
            _pulseRingRt.anchorMax = new Vector2(0.5f, 0.5f);
            _pulseRingRt.pivot = new Vector2(0.5f, 0.5f);

            _pulseRingImg = ringGo.AddComponent<Image>();
            _pulseRingImg.sprite = _white;
            _pulseRingImg.color = new Color(0.95f, 0.82f, 0.34f, 0f);
            _pulseRingImg.raycastTarget = false;

            Outline outer = ringGo.AddComponent<Outline>();
            outer.effectColor = new Color(0.98f, 0.82f, 0.30f, 0.95f);
            outer.effectDistance = new Vector2(3f, -3f);

            ringGo.SetActive(false);
        }

        private void BuildCard(Transform canvasRoot)
        {
            _root = new GameObject("TutorialOverlayRoot");
            _root.transform.SetParent(canvasRoot, false);
            RectTransform fullRt = _root.AddComponent<RectTransform>();
            fullRt.anchorMin = Vector2.zero;
            fullRt.anchorMax = Vector2.one;
            fullRt.offsetMin = Vector2.zero;
            fullRt.offsetMax = Vector2.zero;

            // Root container is non-blocking so map/battle clicks pass straight through outside the card.
            Image rootPass = _root.AddComponent<Image>();
            rootPass.color = new Color(0f, 0f, 0f, 0f);
            rootPass.raycastTarget = false;

            _cardRt = BloodlinesUIHelper.CreatePanel(
                _root.transform,
                "TutorialCard",
                _theme,
                _white,
                new Vector2(0.5f, 1f),
                new Vector2(0.5f, 1f),
                new Vector2(-CardWidth * 0.5f, -CampaignTopOffset - 140f),
                new Vector2(CardWidth * 0.5f, -CampaignTopOffset),
                useMainMenuFrame: false,
                redOutline: true);

            _cardRt.pivot = new Vector2(0.5f, 1f);
            _cardRt.sizeDelta = new Vector2(CardWidth, 140f);
            _cardOutline = _cardRt.GetComponent<Image>();

            VerticalLayoutGroup vlg = _cardRt.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(14, 14, 10, 10);
            vlg.spacing = 6f;
            vlg.childAlignment = TextAnchor.UpperLeft;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            ContentSizeFitter csf = _cardRt.gameObject.AddComponent<ContentSizeFitter>();
            csf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            // Header Row: Step Badge + Skip button
            GameObject hdrGo = new GameObject("HeaderRow");
            hdrGo.transform.SetParent(_cardRt, false);
            RectTransform hdrRt = hdrGo.AddComponent<RectTransform>();
            HorizontalLayoutGroup hdrHlg = hdrGo.AddComponent<HorizontalLayoutGroup>();
            hdrHlg.spacing = 8f;
            hdrHlg.childAlignment = TextAnchor.MiddleLeft;
            hdrHlg.childControlWidth = true;
            hdrHlg.childControlHeight = true;
            hdrHlg.childForceExpandWidth = false;
            hdrHlg.childForceExpandHeight = true;
            LayoutElement hdrLe = hdrGo.AddComponent<LayoutElement>();
            hdrLe.minHeight = 26f;
            hdrLe.preferredHeight = 28f;

            _badgeText = CreateScaledText(hdrRt, "StepBadge", "STEP 1/4", 12, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.GoldAccent, _bodyFont, FontStyle.Bold);
            LayoutElement badgeLe = _badgeText.gameObject.AddComponent<LayoutElement>();
            badgeLe.flexibleWidth = 1f;
            badgeLe.minWidth = 80f;

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;

            _skipBtn = BloodlinesUIHelper.CreateButton(
                hdrRt,
                "SkipTutorialBtn",
                "Skip Tutorial",
                12,
                _bodyFont,
                b1,
                _white,
                false,
                Vector2.zero,
                Vector2.one,
                Vector2.zero,
                Vector2.zero,
                HandleSkipClicked);
            if (_skipBtn.button != null)
            {
                LayoutElement skipLe = _skipBtn.button.gameObject.AddComponent<LayoutElement>();
                skipLe.minWidth = 104f;
                skipLe.preferredWidth = 116f;
                skipLe.preferredHeight = 24f;
            }
            if (_skipBtn.label != null)
                FontSizeScaler.Attach(_skipBtn.label, 12, protectOverflow: true);

            _titleText = CreateScaledText(_cardRt, "Title", "Inspect Your Fief", 18, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.RedHover, _displayFont, FontStyle.Normal);
            LayoutElement titleLe = _titleText.gameObject.AddComponent<LayoutElement>();
            titleLe.minHeight = 22f;

            _instructionText = CreateScaledText(_cardRt, "Instruction", "", 13, TextAnchor.UpperLeft,
                BloodlinesUIHelper.MainWhite, _bodyFont, FontStyle.Normal);
            _instructionText.supportRichText = true;
            _instructionText.horizontalOverflow = HorizontalWrapMode.Wrap;
            _instructionText.verticalOverflow = VerticalWrapMode.Overflow;

            _hintText = CreateScaledText(_cardRt, "Hint", "", 11, TextAnchor.UpperLeft,
                BloodlinesUIHelper.MutedGrey, _bodyFont, FontStyle.Italic);
            _hintText.supportRichText = true;
            _hintText.horizontalOverflow = HorizontalWrapMode.Wrap;
            _hintText.verticalOverflow = VerticalWrapMode.Overflow;

            // Action button row (used for post-skip & Tutorial Complete cards)
            _actionRow = new GameObject("ActionRow");
            _actionRow.transform.SetParent(_cardRt, false);
            RectTransform actRt = _actionRow.AddComponent<RectTransform>();
            HorizontalLayoutGroup actHlg = _actionRow.AddComponent<HorizontalLayoutGroup>();
            actHlg.spacing = 8f;
            actHlg.childAlignment = TextAnchor.MiddleCenter;
            actHlg.childControlWidth = true;
            actHlg.childControlHeight = true;
            actHlg.childForceExpandWidth = true;
            actHlg.childForceExpandHeight = true;
            LayoutElement actLe = _actionRow.AddComponent<LayoutElement>();
            actLe.minHeight = 32f;
            actLe.preferredHeight = 34f;

            _primaryBtn = BloodlinesUIHelper.CreateButton(
                actRt,
                "PrimaryBtn",
                "Start Real Campaign",
                13,
                _bodyFont,
                b3,
                _white,
                true,
                Vector2.zero,
                Vector2.one,
                Vector2.zero,
                Vector2.zero,
                HandlePrimaryClicked);
            if (_primaryBtn.label != null)
                FontSizeScaler.Attach(_primaryBtn.label, 13, protectOverflow: true);

            _secondaryBtn = BloodlinesUIHelper.CreateButton(
                actRt,
                "SecondaryBtn",
                "Main Menu",
                13,
                _bodyFont,
                b1,
                _white,
                false,
                Vector2.zero,
                Vector2.one,
                Vector2.zero,
                Vector2.zero,
                HandleSecondaryClicked);
            if (_secondaryBtn.label != null)
                FontSizeScaler.Attach(_secondaryBtn.label, 13, protectOverflow: true);

            _actionRow.SetActive(false);
        }

        private Text CreateScaledText(Transform parent, string name, string content, int baseSize,
            TextAnchor align, Color color, Font font, FontStyle style)
        {
            Text t = BloodlinesUIHelper.CreateText(parent, name, content, baseSize, align, color,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, font, style, protectOverflow: true);
            t.raycastTarget = false;
            FontSizeScaler.Attach(t, baseSize, protectOverflow: true);
            return t;
        }

        public void ShowStep(TutorialStepView view, bool isBattleLayout, Action onSkip)
        {
            if (view == null || _root == null)
            {
                Hide();
                return;
            }

            _isTransientTip = false;
            _transientTimer = 0f;
            _isBattleLayout = isBattleLayout;
            _onSkip = onSkip;
            _onPrimary = null;
            _onSecondary = null;

            string phaseTag = view.phase == TutorialPhase.Battle ? "BATTLE" : "CAMPAIGN";
            _badgeText.text = $"{phaseTag} TUTORIAL  •  STEP {view.stepNumber}/{view.totalSteps}";
            _titleText.text = view.title;
            _instructionText.text = view.instruction;

            bool hasHint = !string.IsNullOrEmpty(view.hint);
            _hintText.gameObject.SetActive(hasHint);
            if (hasHint) _hintText.text = view.hint;

            if (_skipBtn.button != null)
                _skipBtn.button.gameObject.SetActive(view.showSkipButton);

            _actionRow.SetActive(false);
            ShowAndPositionCard();
        }

        public void ShowTransientTip(string title, string body, bool isBattleLayout, float durationSec = 4.5f)
        {
            if (_root == null) return;

            _isTransientTip = true;
            _transientTimer = Mathf.Max(1.0f, durationSec);
            _isBattleLayout = isBattleLayout;
            _onSkip = null;
            _onPrimary = null;
            _onSecondary = null;

            _badgeText.text = "BATTLE TIP";
            _titleText.text = title;
            _instructionText.text = body;
            _hintText.gameObject.SetActive(false);

            if (_skipBtn.button != null)
                _skipBtn.button.gameObject.SetActive(false);

            _actionRow.SetActive(false);
            SetHighlightTarget(null);
            ShowAndPositionCard();
        }

        public void ShowSkippedChoice(Action onKeepExploring, Action onMainMenu)
        {
            if (_root == null) return;

            _isTransientTip = false;
            _transientTimer = 0f;
            _isBattleLayout = false;
            _onSkip = null;
            _onPrimary = onKeepExploring;
            _onSecondary = onMainMenu;

            _badgeText.text = "TUTORIAL SKIPPED";
            _titleText.text = "Walkthrough Dismissed";
            _instructionText.text = "Completion has been saved. You can keep exploring this sandbox or return to the Main Menu.";
            _hintText.gameObject.SetActive(false);

            if (_skipBtn.button != null)
                _skipBtn.button.gameObject.SetActive(false);

            SetButtonText(_primaryBtn, "Keep Exploring");
            SetButtonText(_secondaryBtn, "Main Menu");
            _actionRow.SetActive(true);
            SetHighlightTarget(null);
            ShowAndPositionCard();
        }

        public void ShowCompleteCard(Action onStartRealCampaign, Action onMainMenu)
        {
            if (_root == null) return;

            _isTransientTip = false;
            _transientTimer = 0f;
            _isBattleLayout = false;
            _onSkip = null;
            _onPrimary = onStartRealCampaign;
            _onSecondary = onMainMenu;

            _badgeText.text = "COMPLETE";
            _titleText.text = "Tutorial Complete";
            _instructionText.text = "You're ready to lead your house across Congia. Start a full campaign or return to the Main Menu.";
            _hintText.gameObject.SetActive(false);

            if (_skipBtn.button != null)
                _skipBtn.button.gameObject.SetActive(false);

            SetButtonText(_primaryBtn, "Start Real Campaign");
            SetButtonText(_secondaryBtn, "Main Menu");
            _actionRow.SetActive(true);
            SetHighlightTarget(null);
            ShowAndPositionCard();
        }

        public void SetHighlightTarget(RectTransform target)
        {
            _pulseTarget = target;
            if (_pulseRingRt == null) return;
            _pulseRingRt.gameObject.SetActive(target != null && target.gameObject.activeInHierarchy);
        }

        public void Hide()
        {
            _isTransientTip = false;
            _transientTimer = 0f;
            _onSkip = null;
            _onPrimary = null;
            _onSecondary = null;
            SetHighlightTarget(null);
            if (_root != null)
                _root.SetActive(false);
        }

        private void ShowAndPositionCard()
        {
            _root.SetActive(true);
            _root.transform.SetAsLastSibling();
            ApplyNonOverlappingPosition();
            LayoutRebuilder.ForceRebuildLayoutImmediate(_cardRt);
        }

        private void ApplyNonOverlappingPosition()
        {
            if (_cardRt == null) return;

            float canvasW = (_canvasRt != null && _canvasRt.rect.width > 200f) ? _canvasRt.rect.width : 1280f;
            float clampedWidth = Mathf.Min(CardWidth, Mathf.Max(280f, canvasW - ScreenEdgeMargin * 2f));
            _cardRt.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, clampedWidth);

            float topOffset = _isBattleLayout ? BattleTopOffset : CampaignTopOffset;
            // In CampaignMap, anchor slightly left of center so it clears FiefInspectorPanel (right 360px)
            // and Issues dropdown (top-right) while staying clear of the left margin at 1280x720.
            float desiredCenterNorm = _isBattleLayout ? 0.50f : 0.44f;
            float desiredX = (desiredCenterNorm - 0.5f) * canvasW;
            float maxOffset = Mathf.Max(0f, (canvasW - clampedWidth) * 0.5f - ScreenEdgeMargin);
            float clampedX = Mathf.Clamp(desiredX, -maxOffset, maxOffset);

            _cardRt.anchoredPosition = new Vector2(clampedX, -topOffset);
        }

        private void Update()
        {
            if (_isTransientTip && IsVisible)
            {
                _transientTimer -= Time.unscaledDeltaTime;
                if (_transientTimer <= 0f)
                {
                    Hide();
                    return;
                }
            }

            if (IsVisible)
                ApplyNonOverlappingPosition();

            UpdatePulseRing();
        }

        private void UpdatePulseRing()
        {
            if (_pulseRingRt == null) return;

            if (!IsVisible || _pulseTarget == null || !_pulseTarget.gameObject.activeInHierarchy)
            {
                if (_pulseRingRt.gameObject.activeSelf)
                    _pulseRingRt.gameObject.SetActive(false);
                return;
            }

            if (!_pulseRingRt.gameObject.activeSelf)
                _pulseRingRt.gameObject.SetActive(true);

            _pulseRingRt.SetAsLastSibling();
            _root.transform.SetAsLastSibling();

            Vector3[] corners = new Vector3[4];
            _pulseTarget.GetWorldCorners(corners);

            Vector3 minW = corners[0];
            Vector3 maxW = corners[2];
            Vector3 centerW = (minW + maxW) * 0.5f;

            Vector2 localCenter;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(
                _canvasRt, RectTransformUtility.WorldToScreenPoint(null, centerW), null, out localCenter);

            Vector2 localMin;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(
                _canvasRt, RectTransformUtility.WorldToScreenPoint(null, minW), null, out localMin);

            Vector2 localMax;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(
                _canvasRt, RectTransformUtility.WorldToScreenPoint(null, maxW), null, out localMax);

            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 5.2f);
            float pad = 6f + pulse * 5f;
            float w = Mathf.Abs(localMax.x - localMin.x) + pad * 2f;
            float h = Mathf.Abs(localMax.y - localMin.y) + pad * 2f;

            _pulseRingRt.anchoredPosition = localCenter;
            _pulseRingRt.sizeDelta = new Vector2(w, h);
            _pulseRingImg.color = new Color(0.96f, 0.80f, 0.30f, 0.14f + pulse * 0.16f);
        }

        private static void SetButtonText(StyledButton btn, string text)
        {
            if (btn.label != null)
                btn.label.text = text;
        }

        private void HandleSkipClicked()
        {
            Action cb = _onSkip;
            cb?.Invoke();
        }

        private void HandlePrimaryClicked()
        {
            Action cb = _onPrimary;
            cb?.Invoke();
        }

        private void HandleSecondaryClicked()
        {
            Action cb = _onSecondary;
            cb?.Invoke();
        }
    }
}
