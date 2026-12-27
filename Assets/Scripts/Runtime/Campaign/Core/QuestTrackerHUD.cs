using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace WarGame.Campaign
{
    /// <summary>
    /// Compact, collapsible Bloodlines Quest Tracker HUD displaying up to 3 pinned active quests.
    /// Anchored top-left (x: 8..294, y: -70 downward) so it clears the Chronicle Panel (y: 8..224),
    /// Urgent Alert Pill, Fief Inspector/Build panels, and Issues dropdown cleanly at 1280x720.
    /// </summary>
    public class QuestTrackerHUD : MonoBehaviour
    {
        private const float PanelWidth = 286f;
        private const float HeaderHeight = 36f;
        private const float MaxBodyHeight = 326f;
        private const float TopOffset = 70f;
        private const float BottomReservedHeight = 236f;

        private BloodlinesUITheme _theme;
        private CampaignManager _manager;
        private Font _bodyFont;
        private Sprite _white;

        private GameObject _root;
        private RectTransform _canvasRt;
        private RectTransform _panelRt;
        private RectTransform _bodyRt;
        private RectTransform _listContent;
        private Text _headerText;
        private StyledButton _collapseBtn;
        private Text _emptyText;

        private bool _collapsed;
        private bool _lastCampaignMap;

        public void Initialize(Transform canvasRoot, BloodlinesUITheme theme, CampaignManager manager)
        {
            _theme = theme;
            _manager = manager;
            _canvasRt = canvasRoot as RectTransform;
            Font fallback = ProceduralArt.GetGameFont();
            _bodyFont = theme != null && theme.bodyFont != null ? theme.bodyFont : fallback;
            _white = ProceduralArt.GetWhitePixel();

            BuildUI(canvasRoot);
            if (_root != null)
            {
                // Layer directly above base CampaignHUDRoot so Fief Inspector, Issues dropdown,
                // modals, and Pause Menu always render cleanly on top of the pinned quest tracker.
                Transform hudRoot = canvasRoot != null ? canvasRoot.Find("CampaignHUDRoot") : null;
                if (hudRoot != null)
                    _root.transform.SetSiblingIndex(hudRoot.GetSiblingIndex() + 1);
                _root.SetActive(false);
            }
        }

        public void RefreshNow()
        {
            if (_root == null || _manager == null || _manager.State == null) return;

            CampaignState state = _manager.State;
            bool enabled = QuestEngine.IsGuidedQuestsEnabled(state);
            BattleManager bm = BattleManager.Instance;
            bool isMap = bm != null && bm.Phase == BattlePhase.CampaignMap;

            if (!enabled || !isMap)
            {
                if (_root.activeSelf) _root.SetActive(false);
                return;
            }

            if (!_root.activeSelf) _root.SetActive(true);

            QuestWorldState ws = QuestStateRegistry.GetOrCreate(state);
            _collapsed = ws.trackerCollapsed;

            List<QuestProgressRecord> pinned = QuestEngine.GetPinnedActiveQuests(state);
            int activeTotal = QuestEngine.GetQuestsByStatus(state, QuestStatus.Active).Count;

            if (_headerText != null)
                _headerText.text = $"<b>Quests</b> <color=#E8C257>({pinned.Count}/3)</color>" + (activeTotal > pinned.Count ? $" <size=11><color=#B0B0B0>+{activeTotal - pinned.Count}</color></size>" : string.Empty);

            if (_collapseBtn.label != null)
                _collapseBtn.label.text = _collapsed ? "+" : "−";

            if (_bodyRt != null)
                _bodyRt.gameObject.SetActive(!_collapsed);

            float canvasH = (_canvasRt != null && _canvasRt.rect.height > 100f) ? _canvasRt.rect.height : 720f;
            float maxTotalH = Mathf.Max(HeaderHeight + 48f, canvasH - TopOffset - BottomReservedHeight);
            float maxAllowedBodyH = Mathf.Min(MaxBodyHeight, Mathf.Max(48f, maxTotalH - HeaderHeight));
            float targetH = _collapsed ? HeaderHeight : (HeaderHeight + (pinned.Count == 0 ? 48f : Mathf.Min(maxAllowedBodyH, pinned.Count * 116f + 10f)));
            if (_panelRt != null)
            {
                _panelRt.offsetMin = new Vector2(8f, -TopOffset - targetH);
                _panelRt.offsetMax = new Vector2(8f + PanelWidth, -TopOffset);
            }

            if (_collapsed) return;

            ClearChildren(_listContent);
            if (_emptyText != null)
                _emptyText.gameObject.SetActive(pinned.Count == 0);

            for (int i = 0; i < pinned.Count; i++)
            {
                QuestDefinition def = QuestCatalog.Get(pinned[i].questId);
                if (def != null)
                    BuildQuestCard(def, pinned[i]);
            }
        }

        private void Update()
        {
            BattleManager bm = BattleManager.Instance;
            bool isMap = bm != null && bm.Phase == BattlePhase.CampaignMap && _manager != null && _manager.State != null;
            if (isMap != _lastCampaignMap)
            {
                _lastCampaignMap = isMap;
                RefreshNow();
            }
            else if (isMap && !QuestEngine.IsGuidedQuestsEnabled(_manager.State) && _root != null && _root.activeSelf)
            {
                _root.SetActive(false);
            }
        }

        private void BuildUI(Transform canvasRoot)
        {
            _panelRt = BloodlinesUIHelper.CreatePanel(canvasRoot, "QuestTrackerHUD", _theme, _white,
                new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(8f, -TopOffset - HeaderHeight), new Vector2(8f + PanelWidth, -TopOffset),
                useMainMenuFrame: false, redOutline: false);
            _root = _panelRt.gameObject;

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;

            // Header bar (Title + [J] Journal + Collapse toggle)
            _headerText = BloodlinesUIHelper.CreateText(_panelRt, "HeaderLbl", "<b>Quests</b> (0/3)", 13, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, -HeaderHeight + 2f), new Vector2(-108f, -2f),
                _bodyFont, FontStyle.Normal);
            _headerText.raycastTarget = false;

            StyledButton journalBtn = BloodlinesUIHelper.CreateButton(_panelRt, "OpenJournalBtn", "Log", 11, _bodyFont, b1, _white, false,
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-98f, -30f), new Vector2(-46f, -6f),
                () => _manager?.ToggleQuestJournal());
            TooltipTrigger.Attach(journalBtn.button.gameObject, "Quest Journal", "Open the full quest journal and pin objectives.", "J");

            _collapseBtn = BloodlinesUIHelper.CreateButton(_panelRt, "CollapseBtn", "−", 14, _bodyFont, b1, _white, false,
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-40f, -30f), new Vector2(-6f, -6f),
                OnToggleCollapse);
            TooltipTrigger.Attach(_collapseBtn.button.gameObject, "Toggle Quest Tracker", "Expand or collapse pinned quests.");

            // Body container
            GameObject bodyGo = new GameObject("Body");
            bodyGo.transform.SetParent(_panelRt, false);
            _bodyRt = bodyGo.AddComponent<RectTransform>();
            _bodyRt.anchorMin = new Vector2(0f, 0f);
            _bodyRt.anchorMax = new Vector2(1f, 1f);
            _bodyRt.offsetMin = new Vector2(6f, 6f);
            _bodyRt.offsetMax = new Vector2(-6f, -HeaderHeight);

            BloodlinesUIHelper.CreateScrollView(_bodyRt, "TrackerScroll", 6f,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, out _listContent);

            _emptyText = BloodlinesUIHelper.CreateText(_bodyRt, "EmptyTxt",
                "No pinned quests — press J to pin.", 11, TextAnchor.MiddleCenter,
                BloodlinesUIHelper.MutedGrey, Vector2.zero, Vector2.one, new Vector2(8f, 4f), new Vector2(-8f, -4f),
                _bodyFont, FontStyle.Italic);
            _emptyText.raycastTarget = false;
        }

        private void BuildQuestCard(QuestDefinition def, QuestProgressRecord rec)
        {
            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;
            int stepCount = def.steps != null ? def.steps.Count : 0;
            float cardH = 26f + stepCount * 24f + 22f;

            GameObject card = new GameObject($"PinnedQuest_{def.id}");
            card.transform.SetParent(_listContent, false);
            LayoutElement le = card.AddComponent<LayoutElement>();
            le.preferredHeight = cardH;
            le.minHeight = cardH;

            Image bg = card.AddComponent<Image>();
            bg.sprite = _white;
            bg.color = new Color(0.11f, 0.10f, 0.10f, 0.86f);

            // Title + Unpin + Dismiss
            QuestId qid = def.id;
            Text title = BloodlinesUIHelper.CreateText(card.transform, "Title", $"<b>{def.title}</b>", 12, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(8f, -24f), new Vector2(-60f, -2f),
                _bodyFont, FontStyle.Bold, protectOverflow: true);
            title.raycastTarget = false;

            BloodlinesUIHelper.CreateButton(card.transform, "UnpinBtn", "P", 10, _bodyFont, b1, _white, false,
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-54f, -21f), new Vector2(-30f, -3f),
                () =>
                {
                    if (_manager?.State == null) return;
                    QuestEngine.TogglePin(_manager.State, qid, out _);
                    _manager.RefreshQuestUI();
                });

            BloodlinesUIHelper.CreateButton(card.transform, "DismissBtn", "×", 12, _bodyFont, b3, _white, false,
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-26f, -21f), new Vector2(-4f, -3f),
                () =>
                {
                    if (_manager?.State == null) return;
                    QuestEngine.DismissQuest(_manager.State, qid);
                    _manager.RefreshQuestUI();
                });

            // Objective checklist bullets + Show Me button per incomplete step
            rec.EnsureLists();
            for (int i = 0; i < stepCount; i++)
            {
                QuestStepDef sDef = def.steps[i];
                QuestStepProgress sProg = i < rec.steps.Count ? rec.steps[i] : null;
                bool done = sProg != null && sProg.completed;
                int cur = sProg != null ? sProg.current : 0;
                float topY = -24f - i * 24f;

                string mark = done ? "<color=#78D872>[✓]</color>" : "[ ]";
                string col = done ? "#8E9E8C" : "#E6E2DC";
                string optTag = sDef.isOptional ? " <size=9><color=#B0B0B0>(opt)</color></size>" : string.Empty;
                string txt = $"{mark} <color={col}>{sDef.label} ({cur}/{sDef.targetCount})</color>{optTag}";

                Text sTxt = BloodlinesUIHelper.CreateText(card.transform, $"Step_{i}", txt, 10, TextAnchor.MiddleLeft,
                    BloodlinesUIHelper.MainWhite,
                    new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(8f, topY - 22f), new Vector2(done ? -8f : -62f, topY),
                    _bodyFont, FontStyle.Normal, protectOverflow: true);
                sTxt.raycastTarget = false;
                sTxt.horizontalOverflow = HorizontalWrapMode.Wrap;

                if (!done)
                {
                    QuestActionTargetKind action = sDef.actionTarget;
                    BloodlinesUIHelper.CreateButton(card.transform, $"Show_{i}", "Show Me", 9, _bodyFont, b1, _white, false,
                        new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-58f, topY - 20f), new Vector2(-4f, topY - 2f),
                        () => QuestRouter.ExecuteShowMe(_manager, action));
                }
            }

            // Reward badges footer
            string badges = def.FormatRewardsSummary();
            Text rTxt = BloodlinesUIHelper.CreateText(card.transform, "Rewards", $"<color=#E8C257>{badges}</color>", 10,
                TextAnchor.MiddleLeft, BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(8f, 3f), new Vector2(-8f, 20f),
                _bodyFont, FontStyle.Bold, protectOverflow: true);
            rTxt.raycastTarget = false;
        }

        private void OnToggleCollapse()
        {
            if (_manager?.State == null) return;
            _collapsed = !_collapsed;
            QuestEngine.SetCollapsed(_manager.State, _collapsed);
            RefreshNow();
        }

        private static void ClearChildren(Transform parent)
        {
            if (parent == null) return;
            for (int i = parent.childCount - 1; i >= 0; i--)
                Destroy(parent.GetChild(i).gameObject);
        }
    }
}
