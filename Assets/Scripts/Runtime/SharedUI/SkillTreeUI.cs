using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace WarGame
{
    /// <summary>
    /// Bloodlines-styled War College Skill Tree screen showing all four branches
    /// (Leadership, Tactics, Scouting, and Diplomacy), rank status, scrollable inspector
    /// breakdown, dynamic SP cost Upgrade, and free Respec.
    /// </summary>
    public class SkillTreeUI : MonoBehaviour
    {
        private BloodlinesUITheme _theme;
        private Font _displayFont;
        private Font _bodyFont;
        private Sprite _white;

        private GameObject _root;
        private Text _pointsBanner;
        private Text _inspTitle;
        private Text _inspBody;
        private ScrollRect _inspScroll;
        private RectTransform _inspScrollContent;
        private StyledButton _upgradeBtn;
        private StyledButton _resetBtn;
        private Image _leadershipConnImg;
        private Image _tacticsConnImg;

        private const float DoubleClickWindowSec = 0.32f;

        private readonly Dictionary<SkillId, StyledButton> _nodeButtons = new Dictionary<SkillId, StyledButton>();
        private SkillId _selectedSkill = SkillId.InspiringBanner;
        private SkillId _lastSelectedSkill = (SkillId)(-1);
        private SkillId _lastClickedSkill = (SkillId)(-1);
        private float _lastClickTime = -10f;
        private BattlePhase _lastPhase = (BattlePhase)(-1);

        public void Initialize(Transform canvasRoot, BloodlinesUITheme theme)
        {
            _theme = theme;
            Font fallback = ProceduralArt.GetGameFont();
            _displayFont = theme != null && theme.displayFont != null ? theme.displayFont : fallback;
            _bodyFont = theme != null && theme.bodyFont != null ? theme.bodyFont : fallback;
            _white = ProceduralArt.GetWhitePixel();

            BuildUI(canvasRoot);
        }

        private void Update()
        {
            BattleManager mgr = BattleManager.Instance;
            if (mgr == null) return;

            bool active = mgr.Phase == BattlePhase.SkillTree;
            if (_root.activeSelf != active)
            {
                _root.SetActive(active);
                if (active) _root.transform.SetAsLastSibling();
            }

            if (active && _lastPhase != BattlePhase.SkillTree)
            {
                RefreshUI(mgr);
            }
            _lastPhase = mgr.Phase;
        }

        private void BuildUI(Transform canvasRoot)
        {
            _root = new GameObject("SkillTreeRoot");
            _root.transform.SetParent(canvasRoot, false);
            RectTransform full = _root.AddComponent<RectTransform>();
            full.anchorMin = Vector2.zero;
            full.anchorMax = Vector2.one;
            full.offsetMin = Vector2.zero;
            full.offsetMax = Vector2.zero;

            Image dim = _root.AddComponent<Image>();
            dim.sprite = _white;
            dim.color = new Color(0.03f, 0.03f, 0.03f, 0.78f);

            RectTransform card = BloodlinesUIHelper.CreatePanel(_root.transform, "SkillTreeCard", _theme, _white,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(-590f, -350f), new Vector2(590f, 350f), useMainMenuFrame: true, redOutline: true);

            BloodlinesUIHelper.CreateText(card, "Header", "War College — Commander Skill Tree", 34, TextAnchor.MiddleCenter,
                BloodlinesUIHelper.RedHover,
                new Vector2(0f, 0.91f), new Vector2(1f, 0.985f), Vector2.zero, Vector2.zero, _displayFont, FontStyle.Normal);

            BloodlinesUIHelper.CreateCloseButton(card, _theme, _white, () => BattleManager.Instance?.CloseSkillTree());

            _pointsBanner = BloodlinesUIHelper.CreateText(card, "PointsBanner", "", 16, TextAnchor.MiddleCenter,
                BloodlinesUIHelper.GoldAccent,
                new Vector2(0.05f, 0.86f), new Vector2(0.95f, 0.91f), Vector2.zero, Vector2.zero, _bodyFont, FontStyle.Bold);

            // Leadership Branch Row
            BloodlinesUIHelper.CreateNoticeHeader(card, "LeadHdr", "Leadership Branch", _theme, _white, _displayFont,
                new Vector2(0.04f, 0.805f), new Vector2(0.96f, 0.850f), Vector2.zero, Vector2.zero, 18);

            _leadershipConnImg = CreateConnectorBar(card, "LeadConn",
                new Vector2(0.415f, 0.752f), new Vector2(0.585f, 0.766f));

            CreateSkillNode(card, SkillId.InspiringBanner,
                new Vector2(0.06f, 0.715f), new Vector2(0.42f, 0.800f));
            CreateSkillNode(card, SkillId.IronDiscipline,
                new Vector2(0.58f, 0.715f), new Vector2(0.94f, 0.800f));

            // Tactics Branch Row
            BloodlinesUIHelper.CreateNoticeHeader(card, "TacHdr", "Tactics Branch", _theme, _white, _displayFont,
                new Vector2(0.04f, 0.660f), new Vector2(0.96f, 0.705f), Vector2.zero, Vector2.zero, 18);

            _tacticsConnImg = CreateConnectorBar(card, "TacConn",
                new Vector2(0.415f, 0.607f), new Vector2(0.585f, 0.621f));

            CreateSkillNode(card, SkillId.CustomPathDrawing,
                new Vector2(0.06f, 0.570f), new Vector2(0.42f, 0.655f));
            CreateSkillNode(card, SkillId.UnitSplitting,
                new Vector2(0.58f, 0.570f), new Vector2(0.94f, 0.655f));

            // Scouting Branch Row
            BloodlinesUIHelper.CreateNoticeHeader(card, "ScoutHdr", "Scouting Branch", _theme, _white, _displayFont,
                new Vector2(0.04f, 0.515f), new Vector2(0.96f, 0.560f), Vector2.zero, Vector2.zero, 18);

            CreateSkillNode(card, SkillId.EagleEye,
                new Vector2(0.06f, 0.425f), new Vector2(0.94f, 0.510f));

            // Diplomacy Branch Row
            BloodlinesUIHelper.CreateNoticeHeader(card, "DiploHdr", "Diplomacy Branch", _theme, _white, _displayFont,
                new Vector2(0.04f, 0.370f), new Vector2(0.96f, 0.415f), Vector2.zero, Vector2.zero, 18);

            CreateSkillNode(card, SkillId.Charisma,
                new Vector2(0.06f, 0.280f), new Vector2(0.94f, 0.365f));

            // Bottom Inspector Panel (scrollable so 10-rank skills never clip)
            RectTransform insp = BloodlinesUIHelper.CreatePanel(card, "InspectorPanel", _theme, _white,
                new Vector2(0.04f, 0.105f), new Vector2(0.96f, 0.268f), Vector2.zero, Vector2.zero, false);

            _inspTitle = BloodlinesUIHelper.CreateText(insp, "InspTitle", "", 18, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.GoldAccent,
                new Vector2(0.02f, 0.74f), new Vector2(0.98f, 0.96f), Vector2.zero, Vector2.zero, _bodyFont, FontStyle.Bold);

            _inspScroll = BloodlinesUIHelper.CreateScrollView(insp, "InspScroll", 2f,
                new Vector2(0.02f, 0.05f), new Vector2(0.98f, 0.73f), Vector2.zero, Vector2.zero, out _inspScrollContent);
            VerticalLayoutGroup scrollVlg = _inspScrollContent.GetComponent<VerticalLayoutGroup>();
            if (scrollVlg != null) scrollVlg.childControlHeight = true;

            _inspBody = BloodlinesUIHelper.CreateText(_inspScrollContent, "InspBody", "", 14, TextAnchor.UpperLeft,
                BloodlinesUIHelper.MainWhite,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, _bodyFont, FontStyle.Normal);
            _inspBody.horizontalOverflow = HorizontalWrapMode.Wrap;
            _inspBody.verticalOverflow = VerticalWrapMode.Overflow;

            // Action Footer
            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;

            BloodlinesUIHelper.CreateButton(card, "BackBtn", "Back", 18, _bodyFont, b1, _white, false,
                new Vector2(0.04f, 0.022f), new Vector2(0.24f, 0.088f), Vector2.zero, Vector2.zero,
                () => BattleManager.Instance?.CloseSkillTree());

            _resetBtn = BloodlinesUIHelper.CreateButton(card, "ResetSkillsBtn", "Reset Skills (Respec)", 17, _bodyFont, b1, _white, false,
                new Vector2(0.27f, 0.022f), new Vector2(0.58f, 0.088f), Vector2.zero, Vector2.zero,
                () =>
                {
                    BattleManager mgr = BattleManager.Instance;
                    if (mgr?.Skills == null) return;
                    mgr.Skills.ResetAllSkills();
                    RefreshUI(mgr);
                });

            _upgradeBtn = BloodlinesUIHelper.CreateButton(card, "UpgradeBtn", "Unlock (1 SP)", 20, _displayFont, b3, _white, true,
                new Vector2(0.61f, 0.022f), new Vector2(0.96f, 0.088f), Vector2.zero, Vector2.zero,
                () =>
                {
                    BattleManager mgr = BattleManager.Instance;
                    if (mgr?.Skills == null) return;
                    if (mgr.Skills.TryUpgrade(_selectedSkill))
                    {
                        mgr.Audio?.PlayHorn();
                    }
                    RefreshUI(mgr);
                });

            _root.SetActive(false);
        }

        private Image CreateConnectorBar(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            Image img = go.AddComponent<Image>();
            img.sprite = _white;
            img.color = new Color(0.32f, 0.30f, 0.28f, 0.9f);
            img.raycastTarget = false;
            return img;
        }

        private void CreateSkillNode(Transform parent, SkillId id, Vector2 anchorMin, Vector2 anchorMax)
        {
            BloodlinesButtonSprites b2 = _theme != null ? _theme.button2 : default;
            SkillDefinition def = SkillTreeStore.GetDefinition(id);
            StyledButton btn = BloodlinesUIHelper.CreateButton(parent, $"Node_{id}", def.title, 15, _bodyFont,
                b2, _white, false, anchorMin, anchorMax, Vector2.zero, Vector2.zero,
                () =>
                {
                    BattleManager mgr = BattleManager.Instance;
                    float now = Time.unscaledTime;
                    bool isDoubleClick = id == _lastClickedSkill && (now - _lastClickTime) <= DoubleClickWindowSec;
                    _selectedSkill = id;

                    if (isDoubleClick)
                    {
                        _lastClickTime = -10f;
                        _lastClickedSkill = (SkillId)(-1);
                        if (mgr?.Skills != null && mgr.Skills.CanUpgrade(id, out _) && mgr.Skills.TryUpgrade(id))
                        {
                            mgr.Audio?.PlayHorn();
                        }
                    }
                    else
                    {
                        _lastClickedSkill = id;
                        _lastClickTime = now;
                    }

                    RefreshUI(mgr);
                });
            _nodeButtons[id] = btn;
        }

        private void RefreshUI(BattleManager mgr)
        {
            if (mgr == null || mgr.Skills == null) return;
            SkillTreeStore skills = mgr.Skills;
            SkillTreeProfile prof = skills.Profile;

            _pointsBanner.text =
                $"Available Skill Points: <color=#FFFFFF>{skills.AvailablePoints}</color>   |   " +
                $"Spent: {skills.SpentPoints} / {SkillTreeStore.MaxTotalPoints}   |   " +
                $"Battles: {prof.battlesPlayed}  ({prof.victories} Victories)   |   " +
                $"<color=#B8B2A6>Double-click ready node to invest</color>";

            _leadershipConnImg.color = skills.GetLevel(SkillId.InspiringBanner) >= 1
                ? BloodlinesUIHelper.GoldAccent
                : new Color(0.30f, 0.28f, 0.26f, 0.85f);
            _tacticsConnImg.color = skills.GetLevel(SkillId.CustomPathDrawing) >= 1
                ? BloodlinesUIHelper.GoldAccent
                : new Color(0.30f, 0.28f, 0.26f, 0.85f);

            foreach (var kvp in _nodeButtons)
            {
                SkillId id = kvp.Key;
                StyledButton btn = kvp.Value;
                SkillDefinition def = SkillTreeStore.GetDefinition(id);
                int lv = skills.GetLevel(id);
                bool canUp = skills.CanUpgrade(id, out _);
                int nextCost = skills.GetNextUpgradeCost(id);

                string statusColor = lv >= def.maxLevel ? "#E8C257" : (lv > 0 ? "#8CD97A" : (canUp ? "#D2D2D2" : "#7A7A7A"));
                string stateText = lv >= def.maxLevel ? "MAXED" : (lv > 0 ? $"ACTIVE · Next {nextCost} SP" : (canUp ? $"READY · {nextCost} SP" : "LOCKED"));
                btn.label.text =
                    $"<b>{def.title}</b>   <color={statusColor}>[{lv} / {def.maxLevel} — {stateText}]</color>\n" +
                    $"<size=11><color=#B8B2A6>{def.tagline}</color></size>";

                BloodlinesUIHelper.SetButtonActiveStyle(btn, _white, id == _selectedSkill);
            }

            SkillDefinition selDef = SkillTreeStore.GetDefinition(_selectedSkill);
            int curLv = skills.GetLevel(_selectedSkill);
            int selNextCost = skills.GetNextUpgradeCost(_selectedSkill);
            _inspTitle.text = curLv < selDef.maxLevel
                ? $"{selDef.title}  —  Rank {curLv} / {selDef.maxLevel}   (Next: {selNextCost} SP)"
                : $"{selDef.title}  —  Rank {curLv} / {selDef.maxLevel}   (MAXED)";

            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < selDef.levelDescriptions.Length; i++)
            {
                string prefix = i < curLv ? "<color=#8CD97A>[UNLOCKED]</color> "
                    : (i == curLv ? "<color=#E8C257>[NEXT]</color> " : "<color=#7E7E7E>[LOCKED]</color> ");
                sb.AppendLine(prefix + selDef.levelDescriptions[i]);
            }
            _inspBody.text = sb.ToString().TrimEnd();

            if (_inspScrollContent != null)
                LayoutRebuilder.ForceRebuildLayoutImmediate(_inspScrollContent);
            if (_inspScroll != null && _lastSelectedSkill != _selectedSkill)
            {
                _inspScroll.verticalNormalizedPosition = 1f;
                _lastSelectedSkill = _selectedSkill;
            }

            bool canUpgrade = skills.CanUpgrade(_selectedSkill, out string blockReason);
            _upgradeBtn.button.interactable = canUpgrade;
            _upgradeBtn.label.text = curLv >= selDef.maxLevel
                ? "Max Rank Reached"
                : (canUpgrade
                    ? (curLv == 0 ? $"Unlock ({selNextCost} SP)" : $"Upgrade to Lv {curLv + 1} ({selNextCost} SP)")
                    : blockReason);

            _resetBtn.button.interactable = skills.SpentPoints > 0;
        }
    }
}
