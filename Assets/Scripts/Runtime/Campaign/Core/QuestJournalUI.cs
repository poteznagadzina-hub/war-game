using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace WarGame.Campaign
{
    /// <summary>
    /// Minimalist Bloodlines modal Quest Journal (hotkey J, guarded against InputField focus).
    /// Displays Active, Completed, and Dismissed tabs with Pin (max 3), Dismiss, and Show Me controls.
    /// Card size 920x580 fits comfortably inside 1280x720.
    /// </summary>
    public class QuestJournalUI : MonoBehaviour
    {
        private BloodlinesUITheme _theme;
        private CampaignManager _manager;
        private Font _displayFont;
        private Font _bodyFont;
        private Sprite _white;

        private GameObject _root;
        private RectTransform _listContent;
        private Text _emptyText;
        private Text _pinCountText;
        private StyledButton _tabActiveBtn;
        private StyledButton _tabCompletedBtn;
        private StyledButton _tabDismissedBtn;

        private QuestStatus _activeTab = QuestStatus.Active;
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

        public void Open(QuestStatus tab = QuestStatus.Active)
        {
            if (_root == null) return;
            _activeTab = tab;
            _isOpen = true;
            _root.SetActive(true);
            _root.transform.SetAsLastSibling();
            RefreshNow();
        }

        public void Close()
        {
            _isOpen = false;
            if (_root != null) _root.SetActive(false);
        }

        public void Toggle()
        {
            if (IsOpen) Close();
            else Open(_activeTab);
        }

        public void RefreshNow()
        {
            if (!IsOpen || _manager == null || _manager.State == null) return;
            CampaignState state = _manager.State;

            BloodlinesUIHelper.SetButtonActiveStyle(_tabActiveBtn, _white, _activeTab == QuestStatus.Active);
            BloodlinesUIHelper.SetButtonActiveStyle(_tabCompletedBtn, _white, _activeTab == QuestStatus.Completed);
            BloodlinesUIHelper.SetButtonActiveStyle(_tabDismissedBtn, _white, _activeTab == QuestStatus.Dismissed);

            bool enabled = QuestEngine.IsGuidedQuestsEnabled(state);
            int pinnedCount = QuestEngine.GetPinnedCount(state);
            if (_pinCountText != null)
                _pinCountText.text = enabled ? $"Pinned on HUD: <color=#E8C257><b>{pinnedCount}/{QuestWorldState.MaxPinnedQuests}</b></color>" : "<color=#9E9E9E>Guided Quests disabled for this campaign</color>";

            ClearChildren(_listContent);

            // Compact Dynasty Saga summary — strictly hidden until Gen 1 clues reveal the crisis
            BuildDynastySagaCardIfRevealed(state);

            if (!enabled)
            {
                if (_emptyText != null)
                {
                    _emptyText.text = "Guided Quests are turned OFF for this campaign.";
                    _emptyText.gameObject.SetActive(true);
                }
                return;
            }

            List<QuestProgressRecord> list = QuestEngine.GetQuestsByStatus(state, _activeTab);
            if (_emptyText != null)
            {
                _emptyText.text = _activeTab == QuestStatus.Active
                    ? "No active quests unlocked."
                    : (_activeTab == QuestStatus.Completed ? "No completed quests yet." : "No dismissed quests.");
                _emptyText.gameObject.SetActive(list.Count == 0);
            }

            for (int i = 0; i < list.Count; i++)
            {
                QuestDefinition def = QuestCatalog.Get(list[i].questId);
                if (def != null)
                    BuildJournalRow(def, list[i]);
            }
        }

        private void BuildDynastySagaCardIfRevealed(CampaignState state)
        {
            if (state == null || _listContent == null) return;
            if (!GrandStoryStateRegistry.TryGet(state, out GrandStoryState story) ||
                story == null || !story.isRevealed)
                return;

            string summary = GrandStoryEngine.GetCompactSagaSummary(state);
            if (string.IsNullOrEmpty(summary)) return;

            bool hasPending = GrandStoryEngine.GetPendingCount(state) > 0;
            GameObject cardGo = new GameObject("DynastySagaCard");
            cardGo.transform.SetParent(_listContent, false);
            LayoutElement le = cardGo.AddComponent<LayoutElement>();
            le.minHeight = hasPending ? 82f : 72f;
            le.preferredHeight = hasPending ? 88f : 78f;

            Image bg = cardGo.AddComponent<Image>();
            bg.sprite = _white;
            bg.color = new Color(0.18f, 0.11f, 0.09f, 0.94f);

            Text header = BloodlinesUIHelper.CreateText(cardGo.transform, "SagaTag", "DYNASTY SAGA", 11,
                TextAnchor.MiddleLeft, BloodlinesUIHelper.RedHover,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(14f, -20f), new Vector2(-140f, -4f),
                _bodyFont, FontStyle.Bold);
            header.raycastTarget = false;
            FontSizeScaler.Attach(header, 11, protectOverflow: true);

            Text body = BloodlinesUIHelper.CreateText(cardGo.transform, "SagaSummary", summary, 13,
                TextAnchor.UpperLeft, BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(14f, 6f), new Vector2(hasPending ? -150f : -14f, -22f),
                _bodyFont, FontStyle.Normal);
            body.raycastTarget = false;
            FontSizeScaler.Attach(body, 13, protectOverflow: true);

            if (hasPending)
            {
                BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;
                StyledButton revBtn = BloodlinesUIHelper.CreateButton(cardGo.transform, "ReviewSagaBtn", "Review Dispatch", 12,
                    _bodyFont, b3, _white, true,
                    new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-140f, -18f), new Vector2(-12f, 18f),
                    () =>
                    {
                        Close();
                        _manager?.OpenPendingGrandStory();
                    });
                if (revBtn.label != null) FontSizeScaler.Attach(revBtn.label, 12, protectOverflow: true);
            }
        }

        private void BuildUI(Transform canvasRoot)
        {
            _root = new GameObject("QuestJournalRoot");
            _root.transform.SetParent(canvasRoot, false);
            RectTransform full = _root.AddComponent<RectTransform>();
            full.anchorMin = Vector2.zero;
            full.anchorMax = Vector2.one;
            full.offsetMin = Vector2.zero;
            full.offsetMax = Vector2.zero;

            Image dim = _root.AddComponent<Image>();
            dim.sprite = _white;
            dim.color = new Color(0.03f, 0.03f, 0.03f, 0.72f);

            RectTransform card = BloodlinesUIHelper.CreatePanel(_root.transform, "QuestJournalCard", _theme, _white,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(-460f, -290f), new Vector2(460f, 290f), useMainMenuFrame: true, redOutline: true);

            BloodlinesUIHelper.CreateText(card, "Header", "Quest Journal", 30, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.RedHover,
                new Vector2(0f, 1f), new Vector2(0.6f, 1f), new Vector2(24f, -58f), new Vector2(0f, -10f),
                _displayFont, FontStyle.Normal, protectOverflow: true);

            _pinCountText = BloodlinesUIHelper.CreateText(card, "PinCount", "Pinned on HUD: 0/3", 14, TextAnchor.MiddleRight,
                BloodlinesUIHelper.MainWhite,
                new Vector2(0.5f, 1f), new Vector2(1f, 1f), new Vector2(0f, -52f), new Vector2(-64f, -18f),
                _bodyFont, FontStyle.Normal, protectOverflow: true);

            BloodlinesUIHelper.CreateCloseButton(card, _theme, _white, Close);

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            _tabActiveBtn = BloodlinesUIHelper.CreateButton(card, "TabActive", "Active", 14, _bodyFont, b1, _white, true,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24f, -102f), new Vector2(168f, -64f),
                () => { _activeTab = QuestStatus.Active; RefreshNow(); });

            _tabCompletedBtn = BloodlinesUIHelper.CreateButton(card, "TabCompleted", "Completed", 14, _bodyFont, b1, _white, false,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(176f, -102f), new Vector2(320f, -64f),
                () => { _activeTab = QuestStatus.Completed; RefreshNow(); });

            _tabDismissedBtn = BloodlinesUIHelper.CreateButton(card, "TabDismissed", "Dismissed", 14, _bodyFont, b1, _white, false,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(328f, -102f), new Vector2(472f, -64f),
                () => { _activeTab = QuestStatus.Dismissed; RefreshNow(); });

            BloodlinesUIHelper.CreateScrollView(card, "JournalScroll", 8f,
                new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(24f, 20f), new Vector2(-24f, -112f),
                out _listContent);

            _emptyText = BloodlinesUIHelper.CreateText(card, "EmptyLbl", "No active quests unlocked.", 15,
                TextAnchor.MiddleCenter, BloodlinesUIHelper.MutedGrey,
                new Vector2(0.1f, 0.25f), new Vector2(0.9f, 0.55f), Vector2.zero, Vector2.zero,
                _bodyFont, FontStyle.Italic);
            _emptyText.raycastTarget = false;
        }

        private void BuildJournalRow(QuestDefinition def, QuestProgressRecord rec)
        {
            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;
            int stepCount = def.steps != null ? def.steps.Count : 0;
            float rowH = 38f + stepCount * 26f + 24f;

            GameObject row = new GameObject($"JournalRow_{def.id}");
            row.transform.SetParent(_listContent, false);
            LayoutElement le = row.AddComponent<LayoutElement>();
            le.preferredHeight = rowH;
            le.minHeight = rowH;

            Image bg = row.AddComponent<Image>();
            bg.sprite = _white;
            bg.color = rec.status == QuestStatus.Active
                ? new Color(0.12f, 0.11f, 0.11f, 0.90f)
                : new Color(0.09f, 0.09f, 0.09f, 0.78f);

            Text title = BloodlinesUIHelper.CreateText(row.transform, "Title", $"<b>{def.title}</b>", 16, TextAnchor.MiddleLeft,
                rec.status == QuestStatus.Completed ? new Color(0.47f, 0.85f, 0.45f, 1f) : BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(14f, -34f), new Vector2(-240f, -4f),
                _bodyFont, FontStyle.Bold);
            title.raycastTarget = false;

            if (rec.status == QuestStatus.Active)
            {
                QuestId qid = def.id;
                string pinLabel = rec.isPinned ? "Unpin" : "Pin";
                BloodlinesUIHelper.CreateButton(row.transform, "PinBtn", pinLabel, 12, _bodyFont, b1, _white, rec.isPinned,
                    new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-198f, -31f), new Vector2(-110f, -5f),
                    () =>
                    {
                        if (_manager?.State == null) return;
                        if (!QuestEngine.TogglePin(_manager.State, qid, out string reason) && !string.IsNullOrEmpty(reason))
                            _manager.HudUI?.ShowToast(reason, new Color(0.95f, 0.65f, 0.35f, 1f));
                        _manager.RefreshQuestUI();
                    });

                BloodlinesUIHelper.CreateButton(row.transform, "DismissBtn", "× Dismiss", 12, _bodyFont, b3, _white, false,
                    new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-102f, -31f), new Vector2(-10f, -5f),
                    () =>
                    {
                        if (_manager?.State == null) return;
                        QuestEngine.DismissQuest(_manager.State, qid);
                        _manager.RefreshQuestUI();
                    });
            }
            else
            {
                string tag = rec.status == QuestStatus.Completed ? "COMPLETED" : "DISMISSED (0 Reward)";
                Text sTag = BloodlinesUIHelper.CreateText(row.transform, "StatusTag", tag, 11, TextAnchor.MiddleRight,
                    rec.status == QuestStatus.Completed ? new Color(0.47f, 0.85f, 0.45f, 1f) : BloodlinesUIHelper.MutedGrey,
                    new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-190f, -31f), new Vector2(-14f, -5f),
                    _bodyFont, FontStyle.Bold);
                sTag.raycastTarget = false;
            }

            rec.EnsureLists();
            for (int i = 0; i < stepCount; i++)
            {
                QuestStepDef sDef = def.steps[i];
                QuestStepProgress sProg = i < rec.steps.Count ? rec.steps[i] : null;
                bool done = sProg != null && sProg.completed;
                int cur = sProg != null ? sProg.current : 0;
                float topY = -36f - i * 26f;

                string mark = done ? "<color=#78D872>[✓]</color>" : "[ ]";
                string col = done ? "#8E9E8C" : "#E6E2DC";
                string optTag = sDef.isOptional ? " <color=#9E9E9E>(Optional)</color>" : string.Empty;

                Text sTxt = BloodlinesUIHelper.CreateText(row.transform, $"Step_{i}",
                    $"{mark} <color={col}>{sDef.label} ({cur}/{sDef.targetCount})</color>{optTag}", 12,
                    TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                    new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(18f, topY - 22f), new Vector2(-116f, topY),
                    _bodyFont, FontStyle.Normal);
                sTxt.raycastTarget = false;

                if (rec.status == QuestStatus.Active && !done)
                {
                    QuestActionTargetKind action = sDef.actionTarget;
                    BloodlinesUIHelper.CreateButton(row.transform, $"Show_{i}", "Show Me", 11, _bodyFont, b1, _white, false,
                        new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-102f, topY - 22f), new Vector2(-10f, topY - 2f),
                        () =>
                        {
                            Close();
                            QuestRouter.ExecuteShowMe(_manager, action);
                        });
                }
            }

            string rewardText = rec.status == QuestStatus.Dismissed
                ? "<color=#8E8E8E>No reward (dismissed)</color>"
                : $"<color=#E8C257>Reward: {def.FormatRewardsSummary()}</color>";
            Text rTxt = BloodlinesUIHelper.CreateText(row.transform, "Rewards", rewardText, 12, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(18f, 4f), new Vector2(-14f, 22f),
                _bodyFont, FontStyle.Bold);
            rTxt.raycastTarget = false;
        }

        private static void ClearChildren(Transform parent)
        {
            if (parent == null) return;
            for (int i = parent.childCount - 1; i >= 0; i--)
                Destroy(parent.GetChild(i).gameObject);
        }
    }
}
