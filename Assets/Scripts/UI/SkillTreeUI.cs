using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace WarGame
{
    /// <summary>
    /// Bloodlines-styled War College Skill Tree screen showing the two connected branches
    /// (Leadership and Tactics), rank status, inspector breakdown, Upgrade, and free Respec.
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
        private StyledButton _upgradeBtn;
        private StyledButton _resetBtn;
        private Image _leadershipConnImg;
        private Image _tacticsConnImg;

        private readonly Dictionary<SkillId, StyledButton> _nodeButtons = new Dictionary<SkillId, StyledButton>();
        private SkillId _selectedSkill = SkillId.InspiringBanner;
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
                new Vector2(-600f, -385f), new Vector2(600f, 385f), useMainMenuFrame: true, redOutline: true);

            BloodlinesUIHelper.CreateText(card, "Header", "War College — Commander Skill Tree", 36, TextAnchor.MiddleCenter,
                BloodlinesUIHelper.RedHover,
                new Vector2(0f, 0.89f), new Vector2(1f, 0.985f), Vector2.zero, Vector2.zero, _displayFont, FontStyle.Normal);

            BloodlinesUIHelper.CreateCloseButton(card, _theme, _white, () => BattleManager.Instance?.CloseSkillTree());

            _pointsBanner = BloodlinesUIHelper.CreateText(card, "PointsBanner", "", 17, TextAnchor.MiddleCenter,
                BloodlinesUIHelper.GoldAccent,
                new Vector2(0.05f, 0.82f), new Vector2(0.95f, 0.89f), Vector2.zero, Vector2.zero, _bodyFont, FontStyle.Bold);

            // Leadership Branch Row
            BloodlinesUIHelper.CreateNoticeHeader(card, "LeadHdr", "Leadership Branch", _theme, _white, _displayFont,
                new Vector2(0.04f, 0.74f), new Vector2(0.96f, 0.81f), Vector2.zero, Vector2.zero, 20);

            _leadershipConnImg = CreateConnectorBar(card, "LeadConn",
                new Vector2(0.415f, 0.625f), new Vector2(0.585f, 0.640f));

            CreateSkillNode(card, SkillId.InspiringBanner,
                new Vector2(0.06f, 0.55f), new Vector2(0.42f, 0.715f));
            CreateSkillNode(card, SkillId.IronDiscipline,
                new Vector2(0.58f, 0.55f), new Vector2(0.94f, 0.715f));

            // Tactics Branch Row
            BloodlinesUIHelper.CreateNoticeHeader(card, "TacHdr", "Tactics Branch", _theme, _white, _displayFont,
                new Vector2(0.04f, 0.45f), new Vector2(0.96f, 0.52f), Vector2.zero, Vector2.zero, 20);

            _tacticsConnImg = CreateConnectorBar(card, "TacConn",
                new Vector2(0.415f, 0.335f), new Vector2(0.585f, 0.350f));

            CreateSkillNode(card, SkillId.CustomPathDrawing,
                new Vector2(0.06f, 0.26f), new Vector2(0.42f, 0.425f));
            CreateSkillNode(card, SkillId.UnitSplitting,
                new Vector2(0.58f, 0.26f), new Vector2(0.94f, 0.425f));

            // Bottom Inspector Panel
            RectTransform insp = BloodlinesUIHelper.CreatePanel(card, "InspectorPanel", _theme, _white,
                new Vector2(0.04f, 0.115f), new Vector2(0.96f, 0.245f), Vector2.zero, Vector2.zero, false);

            _inspTitle = BloodlinesUIHelper.CreateText(insp, "InspTitle", "", 19, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.GoldAccent,
                new Vector2(0.02f, 0.62f), new Vector2(0.98f, 0.95f), Vector2.zero, Vector2.zero, _bodyFont, FontStyle.Bold);

            _inspBody = BloodlinesUIHelper.CreateText(insp, "InspBody", "", 14, TextAnchor.UpperLeft,
                BloodlinesUIHelper.MainWhite,
                new Vector2(0.02f, 0.05f), new Vector2(0.98f, 0.62f), Vector2.zero, Vector2.zero, _bodyFont, FontStyle.Normal);

            // Action Footer
            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;

            BloodlinesUIHelper.CreateButton(card, "BackBtn", "Back", 18, _bodyFont, b1, _white, false,
                new Vector2(0.04f, 0.025f), new Vector2(0.24f, 0.10f), Vector2.zero, Vector2.zero,
                () => BattleManager.Instance?.CloseSkillTree());

            _resetBtn = BloodlinesUIHelper.CreateButton(card, "ResetSkillsBtn", "Reset Skills (Respec)", 17, _bodyFont, b1, _white, false,
                new Vector2(0.27f, 0.025f), new Vector2(0.58f, 0.10f), Vector2.zero, Vector2.zero,
                () =>
                {
                    BattleManager mgr = BattleManager.Instance;
                    if (mgr?.Skills == null) return;
                    mgr.Skills.ResetAllSkills();
                    RefreshUI(mgr);
                });

            _upgradeBtn = BloodlinesUIHelper.CreateButton(card, "UpgradeBtn", "Unlock (1 SP)", 22, _displayFont, b3, _white, true,
                new Vector2(0.61f, 0.025f), new Vector2(0.96f, 0.10f), Vector2.zero, Vector2.zero,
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
            StyledButton btn = BloodlinesUIHelper.CreateButton(parent, $"Node_{id}", def.title, 16, _bodyFont,
                b2, _white, false, anchorMin, anchorMax, Vector2.zero, Vector2.zero,
                () =>
                {
                    _selectedSkill = id;
                    RefreshUI(BattleManager.Instance);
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
                $"Battles: {prof.battlesPlayed}  ({prof.victories} Victories)";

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

                string statusColor = lv >= def.maxLevel ? "#E8C257" : (lv > 0 ? "#8CD97A" : (canUp ? "#D2D2D2" : "#7A7A7A"));
                string stateText = lv >= def.maxLevel ? "MAXED" : (lv > 0 ? "ACTIVE" : (canUp ? "READY" : "LOCKED"));
                btn.label.text =
                    $"<b>{def.title}</b>   <color={statusColor}>[{lv} / {def.maxLevel} — {stateText}]</color>\n" +
                    $"<size=12><color=#B8B2A6>{def.tagline}</color></size>";

                BloodlinesUIHelper.SetButtonActiveStyle(btn, _white, id == _selectedSkill);
            }

            SkillDefinition selDef = SkillTreeStore.GetDefinition(_selectedSkill);
            int curLv = skills.GetLevel(_selectedSkill);
            _inspTitle.text = $"{selDef.title}  —  Rank {curLv} / {selDef.maxLevel}";

            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < selDef.levelDescriptions.Length; i++)
            {
                string prefix = i < curLv ? "<color=#8CD97A>[UNLOCKED]</color> "
                    : (i == curLv ? "<color=#E8C257>[NEXT]</color> " : "<color=#7E7E7E>[LOCKED]</color> ");
                sb.AppendLine(prefix + selDef.levelDescriptions[i]);
            }
            _inspBody.text = sb.ToString().TrimEnd();

            bool canUpgrade = skills.CanUpgrade(_selectedSkill, out string blockReason);
            _upgradeBtn.button.interactable = canUpgrade;
            _upgradeBtn.label.text = curLv >= selDef.maxLevel
                ? "Max Rank Reached"
                : (canUpgrade
                    ? (curLv == 0 ? "Unlock (1 SP)" : $"Upgrade to Lv {curLv + 1} (1 SP)")
                    : blockReason);

            _resetBtn.button.interactable = skills.SpentPoints > 0;
        }
    }
}
