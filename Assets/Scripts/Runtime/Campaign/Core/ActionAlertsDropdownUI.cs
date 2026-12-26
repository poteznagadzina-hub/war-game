using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace WarGame.Campaign
{
    /// <summary>
    /// Compact top-bar "Issues (N)" badge button and scrollable grouped dropdown
    /// (Urgent -> Action -> Opportunity) with left-click routing, right-click signature
    /// dismissal, outside-click/Escape closing, and a "Restore Dismissed (X)" footer.
    /// Sized cleanly to stay inside 1280x720 even at XL (130%) font scale.
    /// </summary>
    public sealed class ActionAlertsDropdownUI : MonoBehaviour
    {
        public bool IsOpen => _dropdownRoot != null && _dropdownRoot.activeSelf;

        private CampaignManager _manager;
        private BloodlinesUITheme _theme;
        private Font _displayFont;
        private Font _bodyFont;
        private Sprite _white;

        private GameObject _badgeRoot;
        private Button _badgeBtn;
        private Image _badgeBg;
        private Outline _badgeOutline;
        private Text _badgeLabel;

        private GameObject _dropdownRoot;
        private RectTransform _listContent;
        private GameObject _footerBar;
        private StyledButton _restoreBtn;
        private Text _emptyText;

        private List<CampaignAlertItem> _cachedAlerts = new List<CampaignAlertItem>();
        private int _cachedDismissedCount;

        private static readonly Color ColUrgentBg = new Color(0.46f, 0.08f, 0.07f, 0.96f);
        private static readonly Color ColUrgentAccent = new Color(0.95f, 0.28f, 0.22f, 1f);
        private static readonly Color ColActionBg = new Color(0.40f, 0.25f, 0.06f, 0.96f);
        private static readonly Color ColActionAccent = new Color(0.96f, 0.66f, 0.18f, 1f);
        private static readonly Color ColOppBg = new Color(0.32f, 0.27f, 0.07f, 0.96f);
        private static readonly Color ColOppAccent = new Color(0.92f, 0.78f, 0.32f, 1f);
        private static readonly Color ColMutedBg = new Color(0.12f, 0.11f, 0.11f, 0.90f);
        private static readonly Color ColMutedBorder = new Color(0.42f, 0.40f, 0.38f, 0.85f);

        private sealed class AlertRowClickHandler : MonoBehaviour, IPointerClickHandler
        {
            public ActionAlertsDropdownUI owner;
            public CampaignAlertItem item;

            public void OnPointerClick(PointerEventData eventData)
            {
                if (owner == null || item == null || eventData == null) return;
                if (eventData.button == PointerEventData.InputButton.Right)
                    owner.HandleRowRightClick(item);
                else if (eventData.button == PointerEventData.InputButton.Left)
                    owner.HandleRowLeftClick(item);
            }
        }

        public void Initialize(Transform canvasRoot, BloodlinesUITheme theme, CampaignManager manager)
        {
            _manager = manager;
            _theme = theme;
            Font fallback = ProceduralArt.GetGameFont();
            _displayFont = theme != null && theme.displayFont != null ? theme.displayFont : fallback;
            _bodyFont = theme != null && theme.bodyFont != null ? theme.bodyFont : fallback;
            _white = ProceduralArt.GetWhitePixel();

            BuildBadgeButton(canvasRoot);
            BuildDropdownPanel(canvasRoot);

            _badgeRoot.SetActive(false);
            _dropdownRoot.SetActive(false);
        }

        public void SetVisible(bool visible)
        {
            if (_badgeRoot != null && _badgeRoot.activeSelf != visible)
                _badgeRoot.SetActive(visible);
            if (!visible && IsOpen)
                Close();
        }

        public void Toggle()
        {
            if (IsOpen) Close();
            else Open();
        }

        public void Open()
        {
            if (_dropdownRoot == null || IsBlockingMiniGameActive()) return;
            _dropdownRoot.SetActive(true);
            _dropdownRoot.transform.SetAsLastSibling();
            if (_badgeRoot != null) _badgeRoot.transform.SetAsLastSibling();
            RefreshDropdownList();
        }

        public void Close()
        {
            if (_dropdownRoot != null && _dropdownRoot.activeSelf)
                _dropdownRoot.SetActive(false);
            UIHoverTooltipTrigger.HideSharedTooltip();
        }

        public void RefreshNow()
        {
            if (_manager == null || _manager.State == null || _badgeRoot == null) return;

            _cachedAlerts = CampaignAlertEvaluator.EvaluateAlerts(_manager.State, _manager.World);
            _cachedDismissedCount = CampaignAlertEvaluator.CountDismissedActive(_manager.State, _manager.World);
            RefreshBadgeAppearance();

            if (IsOpen)
                RefreshDropdownList();
        }

        private void Update()
        {
            if (!IsOpen) return;

            if (IsBlockingMiniGameActive())
            {
                Close();
                return;
            }

            if (!CampaignInputGuard.IsTypingInInputField() && Input.GetKeyDown(KeyCode.Escape))
                Close();
        }

        private bool IsBlockingMiniGameActive()
        {
            if (_manager == null) return false;
            if (_manager.TournamentMiniGame != null && _manager.TournamentMiniGame.IsOpen) return true;
            if (_manager.EncounterModal != null && _manager.EncounterModal.IsOpen) return true;
            return false;
        }

        private void BuildBadgeButton(Transform canvasRoot)
        {
            // Anchored top-right row 3 directly below TreasuryBtn so it clears QuestTrackerHUD (top-left),
            // UrgentPoliticsAlertPill (top-center), and bottom-right map mode strip at 1280x720 + XL (130%).
            _badgeRoot = new GameObject("IssuesAlertBadgeBtn");
            _badgeRoot.transform.SetParent(canvasRoot, false);
            RectTransform rt = _badgeRoot.AddComponent<RectTransform>();
            rt.anchorMin = new Vector2(1f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.offsetMin = new Vector2(-182f, -148f);
            rt.offsetMax = new Vector2(-10f, -110f);

            _badgeBg = _badgeRoot.AddComponent<Image>();
            _badgeBg.sprite = _white;
            _badgeBg.color = ColMutedBg;

            _badgeOutline = _badgeRoot.AddComponent<Outline>();
            _badgeOutline.effectColor = ColMutedBorder;
            _badgeOutline.effectDistance = new Vector2(1.5f, -1.5f);

            _badgeBtn = _badgeRoot.AddComponent<Button>();
            _badgeBtn.targetGraphic = _badgeBg;
            _badgeBtn.onClick.AddListener(Toggle);
            _badgeRoot.AddComponent<UIButtonSound>();

            _badgeLabel = BloodlinesUIHelper.CreateText(rt, "Label", "Issues (0)", 13,
                TextAnchor.MiddleCenter, BloodlinesUIHelper.MainWhite,
                Vector2.zero, Vector2.one, new Vector2(8f, 2f), new Vector2(-8f, -2f),
                _bodyFont, FontStyle.Bold);
            _badgeLabel.resizeTextForBestFit = true;
            _badgeLabel.resizeTextMinSize = 10;
            _badgeLabel.resizeTextMaxSize = 13;
            _badgeLabel.raycastTarget = false;
            FontSizeScaler.Attach(_badgeLabel, 13);

            UIHoverTooltipTrigger.Attach(_badgeRoot, "Left-click to inspect issues • Right-click a row to dismiss.");
        }

        private void BuildDropdownPanel(Transform canvasRoot)
        {
            _dropdownRoot = new GameObject("ActionAlertsDropdownRoot");
            _dropdownRoot.transform.SetParent(canvasRoot, false);
            RectTransform full = _dropdownRoot.AddComponent<RectTransform>();
            full.anchorMin = Vector2.zero;
            full.anchorMax = Vector2.one;
            full.offsetMin = Vector2.zero;
            full.offsetMax = Vector2.zero;

            // Outside-click transparent catcher (closes cleanly when clicking elsewhere)
            GameObject catcher = new GameObject("OutsideClickCatcher");
            catcher.transform.SetParent(_dropdownRoot.transform, false);
            RectTransform cRt = catcher.AddComponent<RectTransform>();
            cRt.anchorMin = Vector2.zero;
            cRt.anchorMax = Vector2.one;
            cRt.offsetMin = Vector2.zero;
            cRt.offsetMax = Vector2.zero;
            Image cImg = catcher.AddComponent<Image>();
            cImg.sprite = _white;
            cImg.color = new Color(0f, 0f, 0f, 0.01f);
            Button cBtn = catcher.AddComponent<Button>();
            cBtn.targetGraphic = cImg;
            cBtn.transition = Selectable.Transition.None;
            cBtn.onClick.AddListener(Close);

            // Dropdown card anchored right beneath Issues badge, clearing bottom-right map bar at 1280x720
            RectTransform panel = BloodlinesUIHelper.CreatePanel(_dropdownRoot.transform, "AlertsDropdownCard",
                _theme, _white,
                new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-416f, -486f), new Vector2(-10f, -152f),
                useMainMenuFrame: false, redOutline: true);

            Text header = BloodlinesUIHelper.CreateText(panel, "Hdr", "Campaign Issues", 18,
                TextAnchor.MiddleLeft, BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(12f, -34f), new Vector2(-42f, -4f),
                _displayFont, FontStyle.Normal);
            FontSizeScaler.Attach(header, 18);

            Text hint = BloodlinesUIHelper.CreateText(panel, "Hint",
                "LMB: Jump  •  RMB: Dismiss", 10, TextAnchor.MiddleRight, BloodlinesUIHelper.MutedGrey,
                new Vector2(0.45f, 1f), new Vector2(1f, 1f), new Vector2(0f, -34f), new Vector2(-12f, -4f),
                _bodyFont, FontStyle.Italic);
            FontSizeScaler.Attach(hint, 10);

            BloodlinesUIHelper.CreateScrollView(panel, "AlertsScroll", 4f,
                new Vector2(0f, 0f), new Vector2(1f, 1f),
                new Vector2(8f, 40f), new Vector2(-8f, -38f),
                out _listContent);

            _emptyText = BloodlinesUIHelper.CreateText(panel, "EmptyTxt",
                "All clear — no active issues require attention.", 12,
                TextAnchor.MiddleCenter, BloodlinesUIHelper.MutedGrey,
                new Vector2(0.05f, 0.25f), new Vector2(0.95f, 0.75f), Vector2.zero, Vector2.zero,
                _bodyFont, FontStyle.Italic);
            _emptyText.raycastTarget = false;
            FontSizeScaler.Attach(_emptyText, 12);

            // Footer bar hosting "Restore Dismissed (X)" button
            _footerBar = new GameObject("FooterBar");
            _footerBar.transform.SetParent(panel, false);
            RectTransform fRt = _footerBar.AddComponent<RectTransform>();
            fRt.anchorMin = new Vector2(0f, 0f);
            fRt.anchorMax = new Vector2(1f, 0f);
            fRt.offsetMin = new Vector2(8f, 6f);
            fRt.offsetMax = new Vector2(-8f, 36f);

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            _restoreBtn = BloodlinesUIHelper.CreateButton(fRt, "RestoreDismissedBtn", "Restore Dismissed (0)", 11,
                _bodyFont, b1, _white, false,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                HandleRestoreAllClicked);
            if (_restoreBtn.label != null)
                FontSizeScaler.Attach(_restoreBtn.label, 11);
        }

        private void RefreshBadgeAppearance()
        {
            int count = _cachedAlerts.Count;
            if (_badgeLabel != null)
                _badgeLabel.text = count > 0 ? $"Issues ({count})" : "Issues (0)";

            if (count == 0)
            {
                _badgeBg.color = ColMutedBg;
                _badgeOutline.effectColor = ColMutedBorder;
                if (_badgeLabel != null) _badgeLabel.color = BloodlinesUIHelper.MutedGrey;
                return;
            }

            AlertSeverity top = CampaignAlertEvaluator.GetHighestSeverity(_cachedAlerts);
            if (top == AlertSeverity.Urgent)
            {
                _badgeBg.color = ColUrgentBg;
                _badgeOutline.effectColor = ColUrgentAccent;
                if (_badgeLabel != null) _badgeLabel.color = Color.white;
            }
            else if (top == AlertSeverity.Action)
            {
                _badgeBg.color = ColActionBg;
                _badgeOutline.effectColor = ColActionAccent;
                if (_badgeLabel != null) _badgeLabel.color = Color.white;
            }
            else
            {
                _badgeBg.color = ColOppBg;
                _badgeOutline.effectColor = ColOppAccent;
                if (_badgeLabel != null) _badgeLabel.color = BloodlinesUIHelper.GoldAccent;
            }
        }

        private void RefreshDropdownList()
        {
            if (_listContent == null) return;
            for (int i = _listContent.childCount - 1; i >= 0; i--)
                Destroy(_listContent.GetChild(i).gameObject);

            if (_emptyText != null)
                _emptyText.gameObject.SetActive(_cachedAlerts.Count == 0);

            if (_footerBar != null)
            {
                bool showRestore = _cachedDismissedCount > 0;
                _footerBar.SetActive(showRestore);
                if (showRestore && _restoreBtn.label != null)
                    _restoreBtn.label.text = $"Restore Dismissed ({_cachedDismissedCount})";
            }

            bool hasUrgent = false;
            bool hasAction = false;
            bool hasOpp = false;

            for (int i = 0; i < _cachedAlerts.Count; i++)
            {
                CampaignAlertItem item = _cachedAlerts[i];
                if (item.severity == AlertSeverity.Urgent && !hasUrgent)
                {
                    hasUrgent = true;
                    AddGroupHeader("URGENT", ColUrgentAccent);
                }
                else if (item.severity == AlertSeverity.Action && !hasAction)
                {
                    hasAction = true;
                    AddGroupHeader("ACTION", ColActionAccent);
                }
                else if (item.severity == AlertSeverity.Opportunity && !hasOpp)
                {
                    hasOpp = true;
                    AddGroupHeader("OPPORTUNITY", ColOppAccent);
                }
                AddAlertRow(item);
            }
        }

        private void AddGroupHeader(string label, Color color)
        {
            GameObject go = new GameObject($"Grp_{label}");
            go.transform.SetParent(_listContent, false);
            LayoutElement le = go.AddComponent<LayoutElement>();
            le.minHeight = 20f;
            le.preferredHeight = 20f;

            Image bg = go.AddComponent<Image>();
            bg.sprite = _white;
            bg.color = new Color(color.r * 0.25f, color.g * 0.25f, color.b * 0.25f, 0.85f);
            bg.raycastTarget = false;

            Text txt = BloodlinesUIHelper.CreateText(go.transform, "Txt", label, 10,
                TextAnchor.MiddleLeft, color,
                Vector2.zero, Vector2.one, new Vector2(8f, 0f), new Vector2(-8f, 0f),
                _bodyFont, FontStyle.Bold);
            txt.raycastTarget = false;
            FontSizeScaler.Attach(txt, 10);
        }

        private void AddAlertRow(CampaignAlertItem item)
        {
            Color accent = item.severity == AlertSeverity.Urgent
                ? ColUrgentAccent
                : (item.severity == AlertSeverity.Action ? ColActionAccent : ColOppAccent);

            GameObject go = new GameObject($"Alert_{item.kind}_{item.entityId}");
            go.transform.SetParent(_listContent, false);
            LayoutElement le = go.AddComponent<LayoutElement>();
            le.minHeight = 44f;
            le.preferredHeight = 44f;

            Image bg = go.AddComponent<Image>();
            bg.sprite = _white;
            bg.color = new Color(0.11f, 0.10f, 0.10f, 0.92f);

            GameObject bar = new GameObject("Accent");
            bar.transform.SetParent(go.transform, false);
            RectTransform barRt = bar.AddComponent<RectTransform>();
            barRt.anchorMin = new Vector2(0f, 0f);
            barRt.anchorMax = new Vector2(0f, 1f);
            barRt.offsetMin = Vector2.zero;
            barRt.offsetMax = new Vector2(4f, 0f);
            Image barImg = bar.AddComponent<Image>();
            barImg.sprite = _white;
            barImg.color = accent;
            barImg.raycastTarget = false;

            Text title = BloodlinesUIHelper.CreateText(go.transform, "Title", item.title, 12,
                TextAnchor.UpperLeft, accent,
                new Vector2(0f, 0.50f), new Vector2(1f, 1f), new Vector2(12f, 0f), new Vector2(-8f, -4f),
                _bodyFont, FontStyle.Bold);
            title.raycastTarget = false;
            FontSizeScaler.Attach(title, 12);

            Text detail = BloodlinesUIHelper.CreateText(go.transform, "Detail", item.detail, 10,
                TextAnchor.LowerLeft, BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 0f), new Vector2(1f, 0.52f), new Vector2(12f, 4f), new Vector2(-8f, 0f),
                _bodyFont, FontStyle.Normal);
            detail.raycastTarget = false;
            FontSizeScaler.Attach(detail, 10);

            AlertRowClickHandler handler = go.AddComponent<AlertRowClickHandler>();
            handler.owner = this;
            handler.item = item;

            UIHoverTooltipTrigger.Attach(go, "Left-click: Jump to target  •  Right-click: Dismiss");
        }

        private void HandleRowLeftClick(CampaignAlertItem item)
        {
            Close();
            if (_manager != null && _manager.ActionRouter != null)
                _manager.ActionRouter.Dispatch(item.route);
        }

        private void HandleRowRightClick(CampaignAlertItem item)
        {
            if (_manager == null || _manager.State == null) return;
            CampaignAlertEvaluator.DismissAlert(_manager.State, item.stateSignature);
            RefreshNow();
        }

        private void HandleRestoreAllClicked()
        {
            if (_manager == null || _manager.State == null) return;
            CampaignAlertEvaluator.RestoreAllDismissed(_manager.State);
            RefreshNow();
        }
    }
}
