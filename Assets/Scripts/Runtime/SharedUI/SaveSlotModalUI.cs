using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using WarGame.Campaign;

namespace WarGame
{
    /// <summary>
    /// Reusable Bloodlines-styled Save/Load Slot Manager grouped by persistent Campaign/Dynasty.
    /// Supports Save Mode (Save New, Overwrite with confirm, Delete with confirm) and Load Mode
    /// (single-click Load, Delete with confirm), collapsible dynasty groups, 3 rolling autosave
    /// badges, corrupt-save resilience, and full FontSizeScaler safety at 1280x720 XL.
    /// </summary>
    public class SaveSlotModalUI : MonoBehaviour
    {
        public static SaveSlotModalUI Instance { get; private set; }
        public static bool IsOpen => Instance != null && Instance._modalRoot != null && Instance._modalRoot.activeSelf;
        public static int LastEscHandledFrame { get; private set; } = -1;
        public static event Action OnSavesChanged;

        private BloodlinesUITheme _theme;
        private Font _displayFont;
        private Font _bodyFont;
        private Sprite _white;

        private GameObject _modalRoot;
        private Text _headerText;
        private GameObject _saveBarRoot;
        private InputField _saveNameInput;
        private ScrollRect _scrollRect;
        private RectTransform _listContent;
        private Text _emptyText;
        private Text _feedbackText;

        // Inline confirmation overlay
        private GameObject _confirmRoot;
        private Text _confirmPromptText;
        private Action _pendingConfirmAction;

        private bool _isSaveMode;
        private bool _needsInputFocus;
        private readonly HashSet<string> _expandedRunIds = new HashSet<string>(StringComparer.Ordinal);
        private bool _initializedExpansionForOpen;

        private static readonly Color CorruptTint = new Color(0.24f, 0.08f, 0.08f, 0.92f);
        private static readonly Color AutoTint = new Color(0.19f, 0.14f, 0.08f, 0.92f);
        private static readonly Color ManualTint = new Color(0.12f, 0.11f, 0.11f, 0.92f);
        private static readonly Color GroupBgColor = new Color(0.18f, 0.07f, 0.06f, 0.95f);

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
            Font fallback = ProceduralArt.GetGameFont();
            _displayFont = theme != null && theme.displayFont != null ? theme.displayFont : fallback;
            _bodyFont = theme != null && theme.bodyFont != null ? theme.bodyFont : fallback;
            _white = ProceduralArt.GetWhitePixel();

            BuildUI(canvasRoot);
            _modalRoot.SetActive(false);
        }

        public void OpenSaveMode()
        {
            CampaignManager cm = ResolveCampaignManager();
            if (cm == null || cm.State == null)
            {
                OpenLoadMode();
                return;
            }

            _isSaveMode = true;
            _initializedExpansionForOpen = false;
            HideConfirm();
            SetFeedback(string.Empty, BloodlinesUIHelper.MainWhite);

            if (_saveNameInput != null)
            {
                string defName = cm.SaveStore != null
                    ? cm.SaveStore.BuildDefaultManualSaveName(cm.State)
                    : "Campaign Save";
                _saveNameInput.text = defName;
            }

            ShowModalInternal();
            _needsInputFocus = true;
        }

        public void OpenLoadMode()
        {
            _isSaveMode = false;
            _initializedExpansionForOpen = false;
            HideConfirm();
            SetFeedback(string.Empty, BloodlinesUIHelper.MainWhite);
            ShowModalInternal();
        }

        public void Close()
        {
            if (_modalRoot == null || !_modalRoot.activeSelf) return;
            HideConfirm();
            ClearSelectedInputIfOwned();
            _modalRoot.SetActive(false);
            _needsInputFocus = false;
        }

        private void ShowModalInternal()
        {
            if (_modalRoot == null) return;
            if (_headerText != null)
                _headerText.text = _isSaveMode ? "Save Campaign" : "Load Campaign";
            if (_saveBarRoot != null)
                _saveBarRoot.SetActive(_isSaveMode);

            // Resize scroll area cleanly depending on whether Save bar is shown
            if (_scrollRect != null)
            {
                RectTransform srRt = _scrollRect.GetComponent<RectTransform>();
                if (srRt != null)
                    srRt.offsetMax = new Vector2(-24f, _isSaveMode ? -146f : -78f);
            }

            _modalRoot.SetActive(true);
            _modalRoot.transform.SetAsLastSibling();
            RefreshList();
        }

        private void Update()
        {
            if (_modalRoot == null || !_modalRoot.activeSelf) return;

            if (_needsInputFocus && _isSaveMode && _saveNameInput != null)
            {
                _needsInputFocus = false;
                if (EventSystem.current != null)
                    EventSystem.current.SetSelectedGameObject(_saveNameInput.gameObject);
                _saveNameInput.ActivateInputField();
                _saveNameInput.Select();
            }

            if (Input.GetKeyDown(KeyCode.Escape))
            {
                LastEscHandledFrame = Time.frameCount;
                if (_confirmRoot != null && _confirmRoot.activeSelf)
                    HideConfirm();
                else
                    Close();
                return;
            }

            if (_isSaveMode && (_confirmRoot == null || !_confirmRoot.activeSelf) &&
                _saveNameInput != null && _saveNameInput.isFocused &&
                (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)))
            {
                OnSaveNewClicked();
            }
        }

        private void BuildUI(Transform canvasRoot)
        {
            _modalRoot = new GameObject("SaveSlotModalRoot");
            _modalRoot.transform.SetParent(canvasRoot, false);
            RectTransform full = _modalRoot.AddComponent<RectTransform>();
            full.anchorMin = Vector2.zero;
            full.anchorMax = Vector2.one;
            full.offsetMin = Vector2.zero;
            full.offsetMax = Vector2.zero;

            // Raycast-blocking backdrop so world map clicks/scroll never leak underneath
            Image dim = _modalRoot.AddComponent<Image>();
            dim.sprite = _white;
            dim.color = new Color(0.03f, 0.025f, 0.025f, 0.78f);
            dim.raycastTarget = true;

            // Card sized 1000x650 — fits inside 1477x831 canvas even at 130% UI scale & XL font
            RectTransform card = BloodlinesUIHelper.CreatePanel(_modalRoot.transform, "SaveSlotCard", _theme, _white,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(-500f, -325f), new Vector2(500f, 325f), useMainMenuFrame: true, redOutline: true);

            _headerText = BloodlinesUIHelper.CreateText(card, "Header", "Load Campaign", 30, TextAnchor.MiddleCenter,
                BloodlinesUIHelper.RedHover,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(64f, -64f), new Vector2(-64f, -12f),
                _displayFont, FontStyle.Normal, protectOverflow: true);

            BloodlinesUIHelper.CreateCloseButton(card, _theme, _white, Close);

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;

            // Save Mode Bar (hidden in Load Mode)
            _saveBarRoot = new GameObject("SaveBar");
            _saveBarRoot.transform.SetParent(card, false);
            RectTransform sbRt = _saveBarRoot.AddComponent<RectTransform>();
            sbRt.anchorMin = new Vector2(0f, 1f);
            sbRt.anchorMax = new Vector2(1f, 1f);
            sbRt.offsetMin = new Vector2(24f, -138f);
            sbRt.offsetMax = new Vector2(-24f, -72f);

            Text saveLbl = BloodlinesUIHelper.CreateText(sbRt, "SaveNameLbl", "Save Name", 14, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(2f, -22f), new Vector2(-2f, 0f),
                _bodyFont, FontStyle.Bold, protectOverflow: true);
            FontSizeScaler.Attach(saveLbl, 14, true);

            _saveNameInput = BloodlinesUIHelper.CreateInputField(sbRt, "SaveNameInput", _theme, _white, _bodyFont,
                "Enter save name (e.g., House Vane - Y4)...", 15,
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 2f), new Vector2(-190f, 44f));
            _saveNameInput.characterLimit = 48;
            if (_saveNameInput.textComponent != null)
                FontSizeScaler.Attach(_saveNameInput.textComponent, 15, true);
            if (_saveNameInput.placeholder is Text phText)
                FontSizeScaler.Attach(phText, 15, true);

            StyledButton saveNewBtn = BloodlinesUIHelper.CreateButton(sbRt, "SaveNewBtn", "Save New", 16, _bodyFont,
                b3, _white, true,
                new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-178f, 2f), new Vector2(0f, 44f),
                OnSaveNewClicked);
            if (saveNewBtn.label != null)
                FontSizeScaler.Attach(saveNewBtn.label, 16, true);

            // Grouped Saves Scroll View
            _scrollRect = BloodlinesUIHelper.CreateScrollView(card, "GroupedSavesScroll", 8f,
                new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(24f, 64f), new Vector2(-24f, -78f),
                out _listContent);

            _emptyText = BloodlinesUIHelper.CreateText(card, "EmptyLbl",
                "No saved campaigns found yet.", 16, TextAnchor.MiddleCenter, BloodlinesUIHelper.MutedGrey,
                new Vector2(0.1f, 0.3f), new Vector2(0.9f, 0.6f), Vector2.zero, Vector2.zero,
                _bodyFont, FontStyle.Italic, protectOverflow: true);

            // Footer strip
            _feedbackText = BloodlinesUIHelper.CreateText(card, "FeedbackLbl", "", 14, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(24f, 14f), new Vector2(-190f, 54f),
                _bodyFont, FontStyle.Normal, protectOverflow: true);

            StyledButton closeBtn = BloodlinesUIHelper.CreateButton(card, "FooterCloseBtn", "Close", 15, _bodyFont,
                b1, _white, false,
                new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-170f, 14f), new Vector2(-24f, 54f),
                Close);
            if (closeBtn.label != null)
                FontSizeScaler.Attach(closeBtn.label, 15, true);

            BuildConfirmOverlay(card, b1, b3);
        }

        private void BuildConfirmOverlay(Transform card, BloodlinesButtonSprites b1, BloodlinesButtonSprites b3)
        {
            _confirmRoot = new GameObject("ConfirmOverlay");
            _confirmRoot.transform.SetParent(card, false);
            RectTransform rt = _confirmRoot.AddComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            Image bg = _confirmRoot.AddComponent<Image>();
            bg.sprite = _white;
            bg.color = new Color(0.02f, 0.015f, 0.015f, 0.72f);
            bg.raycastTarget = true;

            RectTransform box = BloodlinesUIHelper.CreatePanel(_confirmRoot.transform, "ConfirmBox", _theme, _white,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(-250f, -100f), new Vector2(250f, 100f), useMainMenuFrame: true, redOutline: true);

            _confirmPromptText = BloodlinesUIHelper.CreateText(box, "Prompt", "Are you sure?", 17, TextAnchor.MiddleCenter,
                BloodlinesUIHelper.MainWhite,
                new Vector2(0.06f, 0.44f), new Vector2(0.94f, 0.90f), Vector2.zero, Vector2.zero,
                _bodyFont, FontStyle.Bold, protectOverflow: true);

            StyledButton confirmBtn = BloodlinesUIHelper.CreateButton(box, "ConfirmBtn", "Confirm", 16, _bodyFont,
                b3, _white, true,
                new Vector2(0.08f, 0.12f), new Vector2(0.47f, 0.38f), Vector2.zero, Vector2.zero,
                () =>
                {
                    Action act = _pendingConfirmAction;
                    HideConfirm();
                    act?.Invoke();
                });
            if (confirmBtn.label != null) FontSizeScaler.Attach(confirmBtn.label, 16, true);

            StyledButton cancelBtn = BloodlinesUIHelper.CreateButton(box, "CancelBtn", "Cancel", 16, _bodyFont,
                b1, _white, false,
                new Vector2(0.53f, 0.12f), new Vector2(0.92f, 0.38f), Vector2.zero, Vector2.zero,
                HideConfirm);
            if (cancelBtn.label != null) FontSizeScaler.Attach(cancelBtn.label, 16, true);

            _confirmRoot.SetActive(false);
        }

        private void ShowConfirm(string prompt, Action onConfirm)
        {
            _pendingConfirmAction = onConfirm;
            if (_confirmPromptText != null)
                _confirmPromptText.text = prompt;
            if (_confirmRoot != null)
            {
                _confirmRoot.SetActive(true);
                _confirmRoot.transform.SetAsLastSibling();
            }
        }

        private void HideConfirm()
        {
            _pendingConfirmAction = null;
            if (_confirmRoot != null)
                _confirmRoot.SetActive(false);
        }

        private void RefreshList()
        {
            ClearChildren(_listContent);
            CampaignManager cm = ResolveCampaignManager();
            CampaignSaveStore store = cm != null ? cm.SaveStore : new CampaignSaveStore();
            List<CampaignSaveGroup> groups = store.ListGroupedSaves();

            if (_emptyText != null)
                _emptyText.gameObject.SetActive(groups.Count == 0);

            if (!_initializedExpansionForOpen)
            {
                _initializedExpansionForOpen = true;
                _expandedRunIds.Clear();
                if (groups.Count > 0)
                    _expandedRunIds.Add(groups[0].campaignRunId);
            }

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;

            for (int g = 0; g < groups.Count; g++)
            {
                CampaignSaveGroup group = groups[g];
                if (group == null) continue;
                bool expanded = _expandedRunIds.Contains(group.campaignRunId);
                BuildGroupHeader(group, expanded);

                if (!expanded || group.saves == null) continue;
                for (int s = 0; s < group.saves.Count; s++)
                {
                    BuildSaveRow(group.saves[s], b1, b3, store, cm);
                }
            }
        }

        private void BuildGroupHeader(CampaignSaveGroup group, bool expanded)
        {
            GameObject hdrGo = new GameObject($"Group_{group.campaignRunId}");
            hdrGo.transform.SetParent(_listContent, false);
            LayoutElement le = hdrGo.AddComponent<LayoutElement>();
            le.preferredHeight = 46f;
            le.minHeight = 44f;

            Image bg = hdrGo.AddComponent<Image>();
            bg.sprite = _white;
            bg.color = group.isUnrecoveredGroup ? CorruptTint : GroupBgColor;

            Button btn = hdrGo.AddComponent<Button>();
            btn.targetGraphic = bg;
            string runId = group.campaignRunId;
            btn.onClick.AddListener(() =>
            {
                if (_expandedRunIds.Contains(runId)) _expandedRunIds.Remove(runId);
                else _expandedRunIds.Add(runId);
                RefreshList();
            });
            hdrGo.AddComponent<UIButtonSound>();

            string arrow = expanded ? "▼" : "▶";
            string latestTime = group.latestTimestampUtc > DateTime.MinValue
                ? group.latestTimestampUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm")
                : "Unknown";
            string realmPart = !string.IsNullOrEmpty(group.kingdomName) ? $"  •  {group.kingdomName}" : string.Empty;
            int count = group.saves != null ? group.saves.Count : 0;
            string countLabel = count == 1 ? "1 save" : $"{count} saves";

            string titleColor = group.isUnrecoveredGroup ? "#FF6B6B" : "#E8C257";
            string text = $"{arrow}  <color={titleColor}><b>{group.houseName}</b></color>{realmPart}  <color=#B0B0B0>({countLabel}  |  Last: {latestTime})</color>";

            Text lbl = BloodlinesUIHelper.CreateText(hdrGo.transform, "GroupLbl", text, 15, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(14f, 2f), new Vector2(-14f, -2f),
                _bodyFont, FontStyle.Normal, protectOverflow: true);
            FontSizeScaler.Attach(lbl, 15, true);
        }

        private void BuildSaveRow(SaveSlotMetadata meta, BloodlinesButtonSprites b1, BloodlinesButtonSprites b3,
            CampaignSaveStore store, CampaignManager cm)
        {
            if (meta == null) return;
            bool isCorrupt = meta.isCorrupt;
            bool isAuto = meta.isAutosave;

            GameObject row = new GameObject($"SaveRow_{meta.slotId}");
            row.transform.SetParent(_listContent, false);
            LayoutElement le = row.AddComponent<LayoutElement>();
            le.preferredHeight = 68f;
            le.minHeight = 64f;

            Image bg = row.AddComponent<Image>();
            bg.sprite = _white;
            bg.color = isCorrupt ? CorruptTint : (isAuto ? AutoTint : ManualTint);

            string badge;
            if (isCorrupt)
                badge = "<color=#FF5555><b>[CORRUPT / UNREADABLE]</b></color> ";
            else if (isAuto)
                badge = meta.autosaveSlotIndex > 0
                    ? $"<color=#E8C257><b>[AUTO {meta.autosaveSlotIndex}]</b></color> "
                    : "<color=#E8C257><b>[AUTO]</b></color> ";
            else
                badge = string.Empty;

            DateTime ts = meta.GetTimestampUtc();
            string timeStr = ts > DateTime.MinValue ? ts.ToLocalTime().ToString("yyyy-MM-dd HH:mm") : string.Empty;
            string displayName = !string.IsNullOrEmpty(meta.saveName) ? meta.saveName : meta.slotId;

            string line2 = isCorrupt
                ? $"<color=#FFB0B0>{(!string.IsNullOrEmpty(meta.corruptReason) ? meta.corruptReason : "File could not be read.")}</color>"
                : $"<color=#D2CCC0>{meta.rulerName} ({meta.kingdomName})</color>  |  <color=#E8C257>{meta.inGameDate}</color>  |  {meta.uncia:0}u  |  <color=#969696>{timeStr}</color>";

            string info = $"{badge}<b>{displayName}</b>\n<size=12>{line2}</size>";

            Text infoTxt = BloodlinesUIHelper.CreateText(row.transform, "Info", info, 14, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(28f, 4f), new Vector2(-248f, -4f),
                _bodyFont, FontStyle.Normal, protectOverflow: true);
            FontSizeScaler.Attach(infoTxt, 14, true);

            string slotId = meta.slotId;
            if (_isSaveMode)
            {
                if (!isAuto && !isCorrupt)
                {
                    StyledButton ovBtn = BloodlinesUIHelper.CreateButton(row.transform, "OverwriteBtn", "Overwrite", 13, _bodyFont,
                        b3, _white, true,
                        new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-236f, -20f), new Vector2(-124f, 20f),
                        () => ShowConfirm($"Overwrite '{displayName}'?", () => PerformOverwrite(slotId, displayName)));
                    if (ovBtn.label != null) FontSizeScaler.Attach(ovBtn.label, 13, true);
                }
            }
            else
            {
                StyledButton loadBtn = BloodlinesUIHelper.CreateButton(row.transform, "LoadBtn", "Load", 14, _bodyFont,
                    b3, _white, !isCorrupt,
                    new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-236f, -20f), new Vector2(-124f, 20f),
                    () => PerformLoad(slotId));
                if (loadBtn.button != null) loadBtn.button.interactable = !isCorrupt;
                if (loadBtn.label != null) FontSizeScaler.Attach(loadBtn.label, 14, true);
            }

            StyledButton delBtn = BloodlinesUIHelper.CreateButton(row.transform, "DeleteBtn", "Delete", 13, _bodyFont,
                b1, _white, false,
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-114f, -20f), new Vector2(-12f, 20f),
                () => ShowConfirm($"Delete '{displayName}' permanently?", () => PerformDelete(store, slotId, displayName)));
            if (delBtn.label != null) FontSizeScaler.Attach(delBtn.label, 13, true);
        }

        private void OnSaveNewClicked()
        {
            CampaignManager cm = ResolveCampaignManager();
            if (cm == null || cm.State == null || cm.SaveStore == null) return;

            string rawName = _saveNameInput != null ? _saveNameInput.text.Trim() : string.Empty;
            if (string.IsNullOrEmpty(rawName))
                rawName = cm.SaveStore.BuildDefaultManualSaveName(cm.State);

            string candidateSlotId = CampaignSaveStore.SanitizeSlotName(rawName);
            if (candidateSlotId.StartsWith("autosave", StringComparison.OrdinalIgnoreCase))
                candidateSlotId = "save_" + candidateSlotId;

            if (cm.SaveStore.SlotExists(candidateSlotId))
            {
                string uniqueId = $"{candidateSlotId}_{DateTime.UtcNow:HHmmss}";
                candidateSlotId = CampaignSaveStore.SanitizeSlotName(uniqueId);
            }

            bool ok = cm.SaveStore.SaveManualSlot(candidateSlotId, rawName, cm.State);
            if (ok)
            {
                CampaignRunIdentity run = CampaignRunRegistry.GetOrCreate(cm.State);
                _expandedRunIds.Add(run.campaignRunId);
                SetFeedback($"Saved '{rawName}'.", new Color(0.45f, 0.86f, 0.50f, 1f));
                cm.HudUI?.ShowToast($"Saved '{rawName}'.", new Color(0.45f, 0.86f, 0.50f, 1f));
                OnSavesChanged?.Invoke();
                RefreshList();
            }
            else
            {
                SetFeedback("Failed to save campaign.", BloodlinesUIHelper.RedHover);
            }
        }

        private void PerformOverwrite(string slotId, string existingName)
        {
            CampaignManager cm = ResolveCampaignManager();
            if (cm == null || cm.State == null || cm.SaveStore == null) return;

            string newName = _saveNameInput != null && !string.IsNullOrWhiteSpace(_saveNameInput.text)
                ? _saveNameInput.text.Trim()
                : existingName;

            bool ok = cm.SaveStore.SaveManualSlot(slotId, newName, cm.State);
            if (ok)
            {
                SetFeedback($"Overwrote '{newName}'.", new Color(0.45f, 0.86f, 0.50f, 1f));
                cm.HudUI?.ShowToast($"Overwrote '{newName}'.", new Color(0.45f, 0.86f, 0.50f, 1f));
                OnSavesChanged?.Invoke();
                RefreshList();
            }
            else
            {
                SetFeedback("Failed to overwrite save.", BloodlinesUIHelper.RedHover);
            }
        }

        private void PerformLoad(string slotId)
        {
            CampaignManager cm = ResolveCampaignManager();
            if (cm == null) return;

            if (cm.LoadCampaignSlot(slotId))
            {
                Close();
            }
            else
            {
                SetFeedback("Save file is corrupt or unreadable.", BloodlinesUIHelper.RedHover);
                RefreshList();
            }
        }

        private void PerformDelete(CampaignSaveStore store, string slotId, string displayName)
        {
            if (store == null) return;
            bool ok = store.DeleteSlot(slotId);
            if (ok)
            {
                SetFeedback($"Deleted '{displayName}'.", BloodlinesUIHelper.GoldAccent);
                OnSavesChanged?.Invoke();
                RefreshList();
            }
            else
            {
                SetFeedback($"Could not delete '{displayName}'.", BloodlinesUIHelper.RedHover);
            }
        }

        private void SetFeedback(string message, Color color)
        {
            if (_feedbackText == null) return;
            _feedbackText.text = message ?? string.Empty;
            _feedbackText.color = color;
        }

        private void ClearSelectedInputIfOwned()
        {
            if (EventSystem.current == null || _saveNameInput == null) return;
            GameObject sel = EventSystem.current.currentSelectedGameObject;
            if (sel != null && sel.transform.IsChildOf(_modalRoot.transform))
                EventSystem.current.SetSelectedGameObject(null);
        }

        private static CampaignManager ResolveCampaignManager()
        {
            if (CampaignManager.Instance != null) return CampaignManager.Instance;
            return FindAnyObjectByType<CampaignManager>();
        }

        private static void ClearChildren(Transform parent)
        {
            if (parent == null) return;
            for (int i = parent.childCount - 1; i >= 0; i--)
                Destroy(parent.GetChild(i).gameObject);
        }
    }
}
