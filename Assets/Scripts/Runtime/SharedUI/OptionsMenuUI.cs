using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using WarGame.Campaign;

namespace WarGame
{
    /// <summary>
    /// Reusable Bloodlines-styled 4-tab Options Menu modal (Display, Audio, Camera, Gameplay)
    /// accessible from the Main Menu, Campaign Pause Menu (Esc), and Tactical Battle Pause Menu (Esc).
    /// Uses a scrollable body inside a compact frame so nothing clips at 1280x720 even at XL font + 130% UI scale.
    /// </summary>
    public partial class OptionsMenuUI : MonoBehaviour
    {
        public static OptionsMenuUI Instance { get; private set; }
        public static bool IsOpen => Instance != null && Instance._modalRoot != null && Instance._modalRoot.activeSelf;

        private BloodlinesUITheme _theme;
        private Font _displayFont;
        private Font _bodyFont;
        private Sprite _white;

        private GameObject _modalRoot;
        private readonly StyledButton[] _tabButtons = new StyledButton[4];
        private readonly GameObject[] _tabBodies = new GameObject[4];
        private ScrollRect _bodyScrollRect;
        private int _activeTab;
        private bool _syncingUI;

        // Captured pause state across open/close
        private bool _capturedBattlePause;
        private bool _priorBattlePaused;
        private bool _capturedCampaignPause;
        private int _priorCampaignSpeed;

        // Cached Display resolution options
        private readonly List<Vector2Int> _resolutions = new List<Vector2Int>();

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
            GameSettingsStore.OnSettingsChanged -= HandleExternalSettingsChanged;
        }

        public void Initialize(Transform canvasRoot, BloodlinesUITheme theme)
        {
            _theme = theme;
            Font fallback = ProceduralArt.GetGameFont();
            _displayFont = theme != null && theme.displayFont != null ? theme.displayFont : fallback;
            _bodyFont = theme != null && theme.bodyFont != null ? theme.bodyFont : fallback;
            _white = ProceduralArt.GetWhitePixel();

            BuildResolutionList();
            BuildModal(canvasRoot);
            _modalRoot.SetActive(false);

            GameSettingsStore.OnSettingsChanged += HandleExternalSettingsChanged;
        }

        public void Open(int tabIndex = -1)
        {
            if (_modalRoot == null) return;

            bool wasOpen = _modalRoot.activeSelf;
            if (!wasOpen)
            {
                CaptureAndPauseUnderlyingState();
            }

            _modalRoot.SetActive(true);
            _modalRoot.transform.SetAsLastSibling();

            if (tabIndex >= 0 && tabIndex < 4)
                _activeTab = tabIndex;

            SelectTab(_activeTab);
            SyncControlsFromSettings(GameSettingsStore.Current);
        }

        public void Close()
        {
            if (_modalRoot == null || !_modalRoot.activeSelf) return;
            _modalRoot.SetActive(false);
            RestoreUnderlyingPauseState();
        }

        public void Toggle()
        {
            if (IsOpen) Close();
            else Open();
        }

        private void Update()
        {
            if (!IsOpen) return;

            // Keep live audio track label up to date while Audio tab is visible
            if (_activeTab == 1 && _trackNameText != null && BattleManager.Instance?.Audio != null)
            {
                _trackNameText.text = $"Track: {BattleManager.Instance.Audio.CurrentTrackName}";
            }
        }

        private void CaptureAndPauseUnderlyingState()
        {
            _capturedBattlePause = false;
            _capturedCampaignPause = false;

            BattleManager bm = BattleManager.Instance;
            if (bm != null && bm.Phase == BattlePhase.Battle)
            {
                _capturedBattlePause = true;
                _priorBattlePaused = bm.IsPaused;
                bm.IsPaused = true;
            }

            CampaignManager cm = CampaignManager.Instance;
            if (bm != null && bm.Phase == BattlePhase.CampaignMap && cm != null && cm.Sim != null)
            {
                _capturedCampaignPause = true;
                _priorCampaignSpeed = cm.Sim.SpeedLevel;
                cm.Sim.SetPaused(true);
            }
        }

        private void RestoreUnderlyingPauseState()
        {
            if (_capturedBattlePause)
            {
                BattleManager bm = BattleManager.Instance;
                if (bm != null && bm.Phase == BattlePhase.Battle)
                    bm.IsPaused = _priorBattlePaused;
                _capturedBattlePause = false;
            }

            if (_capturedCampaignPause)
            {
                CampaignManager cm = CampaignManager.Instance;
                if (cm != null && cm.Sim != null)
                    cm.Sim.SetSpeed(_priorCampaignSpeed);
                _capturedCampaignPause = false;
            }
        }

        private void HandleExternalSettingsChanged(GameSettingsData data)
        {
            if (!_syncingUI && IsOpen)
                SyncControlsFromSettings(data);
        }

        private void BuildResolutionList()
        {
            _resolutions.Clear();
            var seen = new HashSet<long>();

            Resolution[] sys = Screen.resolutions;
            if (sys != null)
            {
                for (int i = 0; i < sys.Length; i++)
                {
                    int w = sys[i].width;
                    int h = sys[i].height;
                    if (w < 1024 || h < 600) continue;
                    long key = ((long)w << 32) | (uint)h;
                    if (seen.Add(key))
                        _resolutions.Add(new Vector2Int(w, h));
                }
            }

            int curW = Mathf.Max(1024, Screen.width);
            int curH = Mathf.Max(600, Screen.height);
            long curKey = ((long)curW << 32) | (uint)curH;
            if (seen.Add(curKey))
                _resolutions.Add(new Vector2Int(curW, curH));

            if (_resolutions.Count == 0)
                _resolutions.Add(new Vector2Int(1280, 720));

            _resolutions.Sort((a, b) =>
            {
                int cmp = b.x.CompareTo(a.x);
                return cmp != 0 ? cmp : b.y.CompareTo(a.y);
            });
        }

        private void BuildModal(Transform canvasRoot)
        {
            _modalRoot = new GameObject("OptionsMenuModalRoot");
            _modalRoot.transform.SetParent(canvasRoot, false);
            RectTransform fullRt = _modalRoot.AddComponent<RectTransform>();
            fullRt.anchorMin = Vector2.zero;
            fullRt.anchorMax = Vector2.one;
            fullRt.offsetMin = Vector2.zero;
            fullRt.offsetMax = Vector2.zero;

            Image dim = _modalRoot.AddComponent<Image>();
            dim.sprite = _white;
            dim.color = new Color(0.03f, 0.025f, 0.025f, 0.78f);

            // Sized 920x650 logical units so it fits comfortably inside 1280x720 even at 130% UI Scale
            RectTransform card = BloodlinesUIHelper.CreatePanel(_modalRoot.transform, "OptionsCard", _theme, _white,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(-460f, -325f), new Vector2(460f, 325f), useMainMenuFrame: true, redOutline: true);

            Text titleTxt = BloodlinesUIHelper.CreateText(card, "Header", "Options", 34, TextAnchor.MiddleCenter,
                BloodlinesUIHelper.RedHover,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(60f, -60f), new Vector2(-60f, -8f),
                _displayFont, FontStyle.Normal);
            FontSizeScaler.Attach(titleTxt, 34, protectOverflow: true);

            BloodlinesUIHelper.CreateCloseButton(card, _theme, _white, Close);

            // 4-Tab Bar
            GameObject tabBar = new GameObject("TabBar");
            tabBar.transform.SetParent(card, false);
            RectTransform tabRt = tabBar.AddComponent<RectTransform>();
            tabRt.anchorMin = new Vector2(0f, 1f);
            tabRt.anchorMax = new Vector2(1f, 1f);
            tabRt.offsetMin = new Vector2(24f, -110f);
            tabRt.offsetMax = new Vector2(-24f, -66f);

            HorizontalLayoutGroup hlg = tabBar.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 8f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;
            string[] tabLabels = { "Display", "Audio", "Camera & Controls", "Gameplay" };
            for (int i = 0; i < 4; i++)
            {
                int idx = i;
                _tabButtons[i] = BloodlinesUIHelper.CreateButton(tabRt, $"TabBtn_{i}", tabLabels[i], 16, _bodyFont, b1, _white, i == 0,
                    Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, () => SelectTab(idx));
            }

            // Scrollable Body Container (prevents clipping at 1280x720 + XL font + 130% UI scale)
            RectTransform bodyFrame = BloodlinesUIHelper.CreatePanel(card, "BodyFrame", _theme, _white,
                new Vector2(0f, 0f), new Vector2(1f, 1f),
                new Vector2(24f, 70f), new Vector2(-24f, -120f), useMainMenuFrame: false, redOutline: false);

            _bodyScrollRect = BloodlinesUIHelper.CreateScrollView(bodyFrame, "OptionsBodyScroll", 10f,
                Vector2.zero, Vector2.one, new Vector2(14f, 12f), new Vector2(-14f, -12f),
                out RectTransform contentRt);

            VerticalLayoutGroup contentVlg = contentRt.GetComponent<VerticalLayoutGroup>();
            if (contentVlg != null)
            {
                contentVlg.padding = new RectOffset(4, 12, 4, 8);
                contentVlg.childControlHeight = true;
                contentVlg.childForceExpandHeight = false;
            }

            _tabBodies[0] = BuildDisplayTab(contentRt);
            _tabBodies[1] = BuildAudioTab(contentRt);
            _tabBodies[2] = BuildCameraTab(contentRt);
            _tabBodies[3] = BuildGameplayTab(contentRt);

            // Footer: Reset to Defaults + Close
            BloodlinesUIHelper.CreateButton(card, "ResetDefaultsBtn", "Reset to Defaults", 16, _bodyFont, b1, _white, false,
                new Vector2(0f, 0f), new Vector2(0.42f, 0f), new Vector2(24f, 16f), new Vector2(-8f, 60f),
                () =>
                {
                    GameSettingsStore.ResetToDefaults();
                    SyncControlsFromSettings(GameSettingsStore.Current);
                });

            BloodlinesUIHelper.CreateButton(card, "CloseBtnFooter", "Close", 19, _displayFont, b3, _white, true,
                new Vector2(0.58f, 0f), new Vector2(1f, 0f), new Vector2(8f, 16f), new Vector2(-24f, 60f),
                Close);
        }

        private void SelectTab(int index)
        {
            _activeTab = Mathf.Clamp(index, 0, 3);
            for (int i = 0; i < 4; i++)
            {
                if (_tabBodies[i] != null)
                    _tabBodies[i].SetActive(i == _activeTab);
                if (_tabButtons[i].button != null)
                    BloodlinesUIHelper.SetButtonActiveStyle(_tabButtons[i], _white, i == _activeTab);
            }

            if (_bodyScrollRect != null)
                _bodyScrollRect.verticalNormalizedPosition = 1f;
        }

        private GameObject CreateTabRoot(Transform parent, string name)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            VerticalLayoutGroup vlg = go.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 10f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            return go;
        }

        private RectTransform CreateRow(Transform parent, string name, float height)
        {
            GameObject row = new GameObject(name);
            row.transform.SetParent(parent, false);
            RectTransform rt = row.AddComponent<RectTransform>();
            Image bg = row.AddComponent<Image>();
            bg.sprite = _white;
            bg.color = new Color(0.11f, 0.10f, 0.10f, 0.72f);

            LayoutElement le = row.AddComponent<LayoutElement>();
            le.preferredHeight = height;
            le.minHeight = height;
            return rt;
        }

        private void AddSectionLabel(Transform parent, string text)
        {
            GameObject go = new GameObject("Section_" + text);
            go.transform.SetParent(parent, false);
            LayoutElement le = go.AddComponent<LayoutElement>();
            le.preferredHeight = 32f;
            le.minHeight = 32f;

            Text t = BloodlinesUIHelper.CreateText(go.transform, "Txt", text, 17, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.GoldAccent, Vector2.zero, Vector2.one, new Vector2(6f, 0f), new Vector2(-6f, 0f),
                _displayFont, FontStyle.Normal);
            FontSizeScaler.Attach(t, 17, protectOverflow: true);
        }

        private Slider AddSliderRow(Transform parent, string name, string label, float min, float max,
            out Text valueText, UnityAction<float> onChanged)
        {
            RectTransform row = CreateRow(parent, name, 64f);
            Text lbl = BloodlinesUIHelper.CreateText(row, "Label", label, 15, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.MainWhite, new Vector2(0f, 0.52f), new Vector2(1f, 1f),
                new Vector2(14f, 0f), new Vector2(-104f, -4f), _bodyFont, FontStyle.Bold);
            FontSizeScaler.Attach(lbl, 15, protectOverflow: true);

            valueText = BloodlinesUIHelper.CreateText(row, "Val", "", 15, TextAnchor.MiddleRight,
                BloodlinesUIHelper.GoldAccent, new Vector2(1f, 0f), new Vector2(1f, 1f),
                new Vector2(-96f, 0f), new Vector2(-14f, 0f), _bodyFont, FontStyle.Bold);
            FontSizeScaler.Attach(valueText, 15, protectOverflow: true);

            Slider sl = BloodlinesUIHelper.CreateSlider(row, "Slider", _theme, _white,
                new Vector2(0f, 0.12f), new Vector2(1f, 0.46f), onChanged);
            RectTransform slRt = sl.GetComponent<RectTransform>();
            if (slRt != null)
            {
                slRt.offsetMin = new Vector2(16f, 0f);
                slRt.offsetMax = new Vector2(-110f, 0f);
            }
            sl.minValue = min;
            sl.maxValue = max;
            return sl;
        }

        private StyledButton AddToggleRow(Transform parent, string name, string label, string hint, UnityAction onClick)
        {
            RectTransform row = CreateRow(parent, name, string.IsNullOrEmpty(hint) ? 50f : 60f);
            float lblMinY = string.IsNullOrEmpty(hint) ? 0f : 0.42f;
            Text lbl = BloodlinesUIHelper.CreateText(row, "Label", label, 15, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.MainWhite, new Vector2(0f, lblMinY), new Vector2(0.76f, 1f),
                new Vector2(14f, 2f), new Vector2(-8f, -2f), _bodyFont, FontStyle.Bold);
            FontSizeScaler.Attach(lbl, 15, protectOverflow: true);

            if (!string.IsNullOrEmpty(hint))
            {
                Text h = BloodlinesUIHelper.CreateText(row, "Hint", hint, 12, TextAnchor.MiddleLeft,
                    BloodlinesUIHelper.MutedGrey, new Vector2(0f, 0f), new Vector2(0.76f, 0.46f),
                    new Vector2(14f, 2f), new Vector2(-8f, 0f), _bodyFont, FontStyle.Italic);
                FontSizeScaler.Attach(h, 12, protectOverflow: true);
            }

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            return BloodlinesUIHelper.CreateButton(row, "ToggleBtn", "ON", 15, _bodyFont, b1, _white, true,
                new Vector2(0.78f, 0.14f), new Vector2(0.98f, 0.86f), Vector2.zero, Vector2.zero, onClick);
        }

        private void SetToggleButtonState(StyledButton sb, bool enabled, string onText = "ON", string offText = "OFF")
        {
            if (sb.button == null) return;
            if (sb.label != null) sb.label.text = enabled ? onText : offText;
            BloodlinesUIHelper.SetButtonActiveStyle(sb, _white, enabled);
        }
    }
}
