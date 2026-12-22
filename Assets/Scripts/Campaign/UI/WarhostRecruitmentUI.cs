using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace WarGame.Campaign
{
    /// <summary>
    /// Bloodlines-styled Warhost & Recruitment modal (~1280x780) bridging the Campaign Warhost
    /// with EquipmentDatabase, FiefGovernanceSystem recruitment/reinforcement/garrison transfer,
    /// and the Commander Skill Tree.
    /// </summary>
    public class WarhostRecruitmentUI : MonoBehaviour
    {
        private BloodlinesUITheme _theme;
        private CampaignManager _manager;
        private Font _displayFont;
        private Font _bodyFont;
        private Sprite _white;

        private GameObject _rootObj;
        private Text _statusText;
        private float _statusTimer;

        // Top Bar
        private Text _topLocationText;
        private Text _topMetricsText;
        private StyledButton _skillTreeBtn;

        // Left Column: Current Warhost Roster & Logistics
        private RectTransform _rosterContent;
        private StyledButton _reinforceBtn;
        private Text _garrisonInfoText;
        private StyledButton _addGarrisonBtn;
        private StyledButton _subGarrisonBtn;

        // Right Column: Recruit New Squad Builder
        private GameObject _recruitActiveGroup;
        private GameObject _recruitBlockedGroup;
        private Text _recruitBlockedText;

        private Text _fiefInfraText;
        private InputField _squadNameInput;
        private bool _customNameEntered;

        private readonly StyledButton[] _unitTypeBtns = new StyledButton[3];
        private static readonly UnitType[] RecruitableClasses =
        {
            UnitType.Infantry,
            UnitType.Archers,
            UnitType.Cavalry
        };

        private readonly StyledButton[] _weaponBtns = new StyledButton[4];
        private readonly StyledButton[] _armorBtns = new StyledButton[3];
        private readonly StyledButton[] _secondaryBtns = new StyledButton[4];

        private Image _hpPreviewBar;
        private Image _armorPreviewBar;
        private Image _orgPreviewBar;
        private Image _speedPreviewBar;
        private Text _statsBodyText;
        private Text _costAndLockText;
        private StyledButton _recruitBtn;

        private SquadLoadout _draftLoadout;

        public bool IsOpen => _rootObj != null && _rootObj.activeSelf;

        public void Initialize(Transform canvasRoot, BloodlinesUITheme theme, CampaignManager manager)
        {
            _theme = theme;
            _manager = manager;
            Font fallback = ProceduralArt.GetGameFont();
            _displayFont = theme != null && theme.displayFont != null ? theme.displayFont : fallback;
            _bodyFont = theme != null && theme.bodyFont != null ? theme.bodyFont : fallback;
            _white = ProceduralArt.GetWhitePixel();

            _draftLoadout = EquipmentDatabase.CreateDefaultLoadout(UnitType.Infantry, "Men-at-Arms");
            BuildUI(canvasRoot);
        }

        public void Open()
        {
            if (_rootObj == null) return;
            _rootObj.SetActive(true);
            _rootObj.transform.SetAsLastSibling();
            SetStatus(string.Empty);
            RefreshNow();
        }

        public void Close()
        {
            if (_rootObj != null)
                _rootObj.SetActive(false);
        }

        public void RefreshNow()
        {
            if (!IsOpen || _manager == null || _manager.State == null || _manager.World == null)
                return;

            CampaignState state = _manager.State;
            CongiaWorldBlueprint world = _manager.World;
            LordState player = state.GetPlayerLord();
            if (player == null) return;
            if (player.army == null) player.army = new CampaignArmyState();
            if (player.army.squads == null) player.army.squads = new List<CampaignSquadEntry>();

            KingdomState myKingdom = state.GetKingdom(player.kingdomId);
            FiefState curFief = state.GetFief(player.army.currentFiefId);
            CongiaFiefDef curFiefDef = world.GetFief(player.army.currentFiefId);

            RefreshTopBar(state, world, player, myKingdom, curFief, curFiefDef);
            RefreshLeftRosterAndLogistics(state, world, player, curFief, curFiefDef);
            RefreshRightRecruitBuilder(state, world, player, curFief, curFiefDef);
        }

        private void Update()
        {
            if (!IsOpen) return;

            if (_statusTimer > 0f)
            {
                _statusTimer -= Time.unscaledDeltaTime;
                if (_statusTimer <= 0f && _statusText != null)
                    _statusText.text = string.Empty;
            }

            if (Input.GetKeyDown(KeyCode.Escape) && !IsTypingInInputField())
            {
                Close();
            }
        }

        // =====================================================================
        // UI CONSTRUCTION
        // =====================================================================

        private void BuildUI(Transform canvasRoot)
        {
            _rootObj = new GameObject("WarhostRecruitmentModal");
            _rootObj.transform.SetParent(canvasRoot, false);
            RectTransform full = _rootObj.AddComponent<RectTransform>();
            full.anchorMin = Vector2.zero;
            full.anchorMax = Vector2.one;
            full.offsetMin = Vector2.zero;
            full.offsetMax = Vector2.zero;

            Image dim = _rootObj.AddComponent<Image>();
            dim.sprite = _white;
            dim.color = new Color(0.03f, 0.02f, 0.02f, 0.80f);

            RectTransform card = BloodlinesUIHelper.CreatePanel(_rootObj.transform, "WarhostCard", _theme, _white,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(-640f, -390f), new Vector2(640f, 390f), useMainMenuFrame: true, redOutline: true);

            BuildTopBar(card);
            BuildLeftColumn(card);
            BuildRightColumn(card);

            // Footer Status Bar
            RectTransform footer = BloodlinesUIHelper.CreatePanel(card, "FooterStrip", _theme, _white,
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(18f, 10f), new Vector2(-18f, 40f), false);
            _statusText = BloodlinesUIHelper.CreateText(footer, "StatusText", "", 14, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.GoldAccent,
                Vector2.zero, Vector2.one, new Vector2(12f, 0f), new Vector2(-12f, 0f), _bodyFont, FontStyle.Bold);

            _rootObj.SetActive(false);
        }

        private void BuildTopBar(Transform card)
        {
            RectTransform top = BloodlinesUIHelper.CreatePanel(card, "TopBar", _theme, _white,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(18f, -104f), new Vector2(-18f, -12f), false, redOutline: true);

            BloodlinesUIHelper.CreateText(top, "Title", "Warhost & Recruitment", 32, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.RedHover,
                new Vector2(0f, 0.45f), new Vector2(0.32f, 1f), new Vector2(16f, 0f), new Vector2(0f, -4f),
                _displayFont, FontStyle.Normal);

            _topLocationText = BloodlinesUIHelper.CreateText(top, "LocTxt", "", 14, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 0f), new Vector2(0.68f, 0.48f), new Vector2(16f, 4f), Vector2.zero,
                _bodyFont, FontStyle.Normal);

            _topMetricsText = BloodlinesUIHelper.CreateText(top, "MetricsTxt", "", 15, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.GoldAccent,
                new Vector2(0.31f, 0.45f), new Vector2(0.75f, 1f), new Vector2(6f, 0f), new Vector2(-6f, -4f),
                _bodyFont, FontStyle.Bold);

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            _skillTreeBtn = BloodlinesUIHelper.CreateButton(top, "SkillTreeBtn", "Commander Skill Tree", 14, _bodyFont, b1, _white, false,
                new Vector2(0.755f, 0.18f), new Vector2(0.942f, 0.82f), Vector2.zero, Vector2.zero,
                () =>
                {
                    Close();
                    _manager?.OpenSkillTreeFromCampaign();
                });

            BloodlinesUIHelper.CreateCloseButton(card, _theme, _white, Close);
        }

        private void BuildLeftColumn(Transform card)
        {
            RectTransform col = BloodlinesUIHelper.CreatePanel(card, "LeftRosterCol", _theme, _white,
                new Vector2(0f, 0f), new Vector2(0.455f, 1f), new Vector2(18f, 48f), new Vector2(-6f, -112f), false);

            BloodlinesUIHelper.CreateNoticeHeader(col, "RosterHdr", "Current Warhost Roster", _theme, _white, _displayFont,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, -44f), new Vector2(-10f, -8f), 21);

            BloodlinesUIHelper.CreateScrollView(col, "RosterScroll", 7f,
                Vector2.zero, Vector2.one, new Vector2(10f, 134f), new Vector2(-10f, -50f), out _rosterContent);

            // Bottom Logistics Panel (Reinforce + Garrison Transfer)
            RectTransform logBox = BloodlinesUIHelper.CreatePanel(col, "LogisticsBox", _theme, _white,
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(10f, 10f), new Vector2(-10f, 126f), false);

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;

            _reinforceBtn = BloodlinesUIHelper.CreateButton(logBox, "ReinforceBtn", "Reinforce All Wounded", 15, _bodyFont, b3, _white, true,
                new Vector2(0.025f, 1f), new Vector2(0.975f, 1f), new Vector2(0f, -46f), new Vector2(0f, -8f),
                OnReinforceClicked);

            _garrisonInfoText = BloodlinesUIHelper.CreateText(logBox, "GarrInfo", "", 13, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(12f, -72f), new Vector2(-12f, -48f),
                _bodyFont, FontStyle.Bold);

            _addGarrisonBtn = BloodlinesUIHelper.CreateButton(logBox, "AddGarrBtn", "+20 to Garrison (40u)", 13, _bodyFont, b1, _white, false,
                new Vector2(0.025f, 0f), new Vector2(0.49f, 0f), new Vector2(0f, 8f), new Vector2(0f, 40f),
                () => OnTransferGarrisonClicked(20));

            _subGarrisonBtn = BloodlinesUIHelper.CreateButton(logBox, "SubGarrBtn", "-20 from Garrison", 13, _bodyFont, b1, _white, false,
                new Vector2(0.51f, 0f), new Vector2(0.975f, 0f), new Vector2(0f, 8f), new Vector2(0f, 40f),
                () => OnTransferGarrisonClicked(-20));
        }

        private void BuildRightColumn(Transform card)
        {
            RectTransform col = BloodlinesUIHelper.CreatePanel(card, "RightRecruitCol", _theme, _white,
                new Vector2(0.455f, 0f), new Vector2(1f, 1f), new Vector2(6f, 48f), new Vector2(-18f, -112f), false);

            BloodlinesUIHelper.CreateNoticeHeader(col, "RecruitHdr", "Recruit New Squad", _theme, _white, _displayFont,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, -44f), new Vector2(-10f, -8f), 21);

            // Blocked Overlay Group (when not stationed in a friendly unoccupied fief)
            _recruitBlockedGroup = CreateStretchContainer(col, "RecruitBlocked");
            RectTransform blockRt = _recruitBlockedGroup.GetComponent<RectTransform>();
            blockRt.offsetMin = new Vector2(16f, 16f);
            blockRt.offsetMax = new Vector2(-16f, -54f);

            RectTransform noticePanel = BloodlinesUIHelper.CreatePanel(_recruitBlockedGroup.transform, "BlockNotice", _theme, _white,
                new Vector2(0.08f, 0.30f), new Vector2(0.92f, 0.78f), Vector2.zero, Vector2.zero, false, redOutline: true);

            _recruitBlockedText = BloodlinesUIHelper.CreateText(noticePanel, "BlockTxt", "", 16, TextAnchor.MiddleCenter,
                BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 0.28f), new Vector2(1f, 1f), new Vector2(20f, 8f), new Vector2(-20f, -14f),
                _bodyFont, FontStyle.Normal);

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;

            BloodlinesUIHelper.CreateButton(noticePanel, "BackToMapBtn", "Return to World Map", 16, _bodyFont, b1, _white, true,
                new Vector2(0.24f, 0.08f), new Vector2(0.76f, 0.25f), Vector2.zero, Vector2.zero, Close);

            // Active Recruit Composer Group
            _recruitActiveGroup = CreateStretchContainer(col, "RecruitActive");
            RectTransform actRt = _recruitActiveGroup.GetComponent<RectTransform>();
            actRt.offsetMin = new Vector2(12f, 10f);
            actRt.offsetMax = new Vector2(-12f, -48f);

            _fiefInfraText = BloodlinesUIHelper.CreateText(actRt, "InfraTxt", "", 13, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(4f, -34f), new Vector2(-4f, -2f),
                _bodyFont, FontStyle.Normal);

            // Squad Name + Class Selector Row
            BloodlinesUIHelper.CreateText(actRt, "NameLbl", "Squad Name:", 13, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.MutedGrey,
                new Vector2(0f, 1f), new Vector2(0.16f, 1f), new Vector2(4f, -74f), new Vector2(0f, -38f),
                _bodyFont, FontStyle.Bold);

            _squadNameInput = BloodlinesUIHelper.CreateInputField(actRt, "SquadNameInput", _theme, _white, _bodyFont,
                "Squad Name...", 14,
                new Vector2(0.165f, 1f), new Vector2(0.50f, 1f), new Vector2(0f, -74f), new Vector2(-6f, -38f));
            _squadNameInput.onEndEdit.AddListener(val =>
            {
                if (_draftLoadout != null && !string.IsNullOrWhiteSpace(val))
                {
                    _draftLoadout.squadName = val.Trim();
                    _customNameEntered = true;
                }
            });

            string[] classLabels = { "Footmen", "Ranged", "Horsemen" };
            for (int i = 0; i < RecruitableClasses.Length; i++)
            {
                UnitType cls = RecruitableClasses[i];
                float x0 = 0.51f + i * 0.164f;
                _unitTypeBtns[i] = BloodlinesUIHelper.CreateButton(actRt, $"Cls_{i}", classLabels[i], 13, _bodyFont, b1, _white, i == 0,
                    new Vector2(x0, 1f), new Vector2(x0 + 0.156f, 1f), new Vector2(0f, -74f), new Vector2(0f, -38f),
                    () => OnUnitTypeSelected(cls));
            }

            // 1. Primary Weapon
            BloodlinesUIHelper.CreateText(actRt, "WepHdr", "1. Primary Weapon", 14, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.RedHover,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(4f, -100f), new Vector2(-4f, -78f),
                _bodyFont, FontStyle.Bold);
            for (int i = 0; i < 4; i++)
            {
                int idx = i;
                float x0 = i * 0.335f;
                _weaponBtns[i] = BloodlinesUIHelper.CreateButton(actRt, $"Wep_{i}", "", 12, _bodyFont, b1, _white, false,
                    new Vector2(x0, 1f), new Vector2(x0 + 0.324f, 1f), new Vector2(0f, -152f), new Vector2(0f, -102f),
                    () => OnWeaponSelected(idx));
            }

            // 2. Armor
            BloodlinesUIHelper.CreateText(actRt, "ArmHdr", "2. Armor", 14, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.RedHover,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(4f, -178f), new Vector2(-4f, -156f),
                _bodyFont, FontStyle.Bold);
            for (int i = 0; i < 3; i++)
            {
                int idx = i;
                float x0 = i * 0.335f;
                _armorBtns[i] = BloodlinesUIHelper.CreateButton(actRt, $"Arm_{i}", "", 12, _bodyFont, b1, _white, false,
                    new Vector2(x0, 1f), new Vector2(x0 + 0.324f, 1f), new Vector2(0f, -230f), new Vector2(0f, -180f),
                    () => OnArmorSelected(idx));
            }

            // 3. Shield / Mount
            BloodlinesUIHelper.CreateText(actRt, "SecHdr", "3. Shield / Mount", 14, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.RedHover,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(4f, -256f), new Vector2(-4f, -234f),
                _bodyFont, FontStyle.Bold);
            for (int i = 0; i < 4; i++)
            {
                int idx = i;
                float x0 = i * 0.335f;
                _secondaryBtns[i] = BloodlinesUIHelper.CreateButton(actRt, $"Sec_{i}", "", 12, _bodyFont, b1, _white, false,
                    new Vector2(x0, 1f), new Vector2(x0 + 0.324f, 1f), new Vector2(0f, -308f), new Vector2(0f, -258f),
                    () => OnSecondarySelected(idx));
            }

            // Live Stats Preview Box
            RectTransform statsBox = BloodlinesUIHelper.CreatePanel(actRt, "StatsPreviewBox", _theme, _white,
                new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0f, 114f), new Vector2(0f, -316f), false);

            // 4 compact progress bars on left 40% of stats box
            BuildCompactStatBar(statsBox, "HP (Manpower)", 0, Color.white, false, out _hpPreviewBar);
            BuildCompactStatBar(statsBox, "Armor Rating", 1, BloodlinesUIHelper.GoldAccent, true, out _armorPreviewBar);
            BuildCompactStatBar(statsBox, "Organisation", 2, BloodlinesUIHelper.OrgCyanTint, true, out _orgPreviewBar);
            BuildCompactStatBar(statsBox, "Move Speed", 3, new Color(0.55f, 0.90f, 0.55f, 1f), true, out _speedPreviewBar);

            _statsBodyText = BloodlinesUIHelper.CreateText(statsBox, "StatsBody", "", 13, TextAnchor.UpperLeft,
                BloodlinesUIHelper.MainWhite,
                new Vector2(0.41f, 0f), new Vector2(1f, 1f), new Vector2(8f, 8f), new Vector2(-10f, -8f),
                _bodyFont, FontStyle.Normal);

            // Cost, Lock Reason & Recruit CTA Footer
            RectTransform costBox = BloodlinesUIHelper.CreatePanel(actRt, "CostBox", _theme, _white,
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 56f), new Vector2(0f, 108f), false);

            _costAndLockText = BloodlinesUIHelper.CreateText(costBox, "CostLockTxt", "", 13, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.MainWhite,
                Vector2.zero, Vector2.one, new Vector2(12f, 2f), new Vector2(-12f, -2f), _bodyFont, FontStyle.Bold);

            _recruitBtn = BloodlinesUIHelper.CreateButton(actRt, "RecruitBtn", "Recruit Squad", 21, _displayFont, b3, _white, true,
                new Vector2(0.16f, 0f), new Vector2(0.84f, 0f), new Vector2(0f, 4f), new Vector2(0f, 50f),
                OnRecruitSquadClicked);
        }

        private void BuildCompactStatBar(Transform parent, string label, int rowIndex, Color tint, bool segmented, out Image fillImg)
        {
            float topY = -6f - rowIndex * 30f;
            BloodlinesUIHelper.CreateText(parent, $"Lbl_{rowIndex}", label, 12, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 1f), new Vector2(0.39f, 1f), new Vector2(12f, topY - 14f), new Vector2(0f, topY),
                _bodyFont, FontStyle.Bold);
            fillImg = BloodlinesUIHelper.CreateProgressBar(parent, $"Bar_{rowIndex}", _theme, _white,
                new Vector2(0f, 1f), new Vector2(0.39f, 1f), new Vector2(12f, topY - 26f), new Vector2(0f, topY - 14f),
                segmented, tint);
        }

        // =====================================================================
        // REFRESH LOGIC
        // =====================================================================

        private void RefreshTopBar(CampaignState state, CongiaWorldBlueprint world, LordState player, KingdomState myKingdom,
            FiefState curFief, CongiaFiefDef curFiefDef)
        {
            string fName = curFiefDef != null ? curFiefDef.DisplayName : "Unknown";
            KingdomState locK = curFief != null ? state.GetKingdom(curFief.ownerKingdomId) : null;
            string locKName = locK != null ? locK.name : "Wilderness";

            string statusTag;
            if (player.army.isInSiege) statusTag = "<color=#EE6644>Besieging</color>";
            else if (player.army.isMoving) statusTag = "<color=#E8C257>Marching</color>";
            else statusTag = "<color=#66DD77>Stationed</color>";

            _topLocationText.text = $"<b>Location:</b> {fName} ({locKName})  —  {statusTag}  |  <b>Morale:</b> {player.army.morale}%";

            int squadCount = player.army.squads.Count;
            int rankCap = BuildingDatabase.GetRankSquadCap(player.rank);
            float combatPower = player.army.GetCombatPower();
            float upkeep = FiefGovernanceSystem.ComputeArmyMonthlyUpkeep(state, world, player);
            string rankTitle = CampaignEnumHelpers.GetRankTitle(player.rank, myKingdom != null ? myKingdom.politicalSystem : PoliticalSystemType.FeudalMonarchy);

            _topMetricsText.text =
                $"Squads: {squadCount}/{rankCap} ({rankTitle})   |   Power: {combatPower:0}   |   Upkeep: {upkeep:0.#}u/mo   |   Treasury: {player.gold:0}u";

            int availSp = (BattleManager.Instance != null && BattleManager.Instance.Skills != null)
                ? BattleManager.Instance.Skills.AvailablePoints
                : -1;
            _skillTreeBtn.label.text = availSp >= 0
                ? $"Commander Skill Tree ({availSp} SP)"
                : "Commander Skill Tree";
        }

        private void RefreshLeftRosterAndLogistics(CampaignState state, CongiaWorldBlueprint world, LordState player,
            FiefState curFief, CongiaFiefDef curFiefDef)
        {
            ClearChildren(_rosterContent);
            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;

            // 1. Commander Card
            SquadLoadout cmd = player.army.commander ?? EquipmentDatabase.CreateDefaultLoadout(UnitType.Commander, "Lord's Guard");
            ComputedSquadStats cmdStats = EquipmentDatabase.ComputeStats(cmd);
            float cmdHp = Mathf.Clamp01(player.army.commanderHpRatio);
            RectTransform cmdRow = CreateCardRow(_rosterContent, "CmdCard", 64f, redOutline: true);

            BloodlinesUIHelper.CreateText(cmdRow, "CmdInfo",
                $"<b>[COMMANDER] {cmd.squadName}</b>\n<size=11><color=#C8C8C8>{cmdStats.gearSummary}</color></size>",
                13, TextAnchor.MiddleLeft, BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 0.36f), new Vector2(1f, 1f), new Vector2(10f, 0f), new Vector2(-10f, -4f),
                _bodyFont, FontStyle.Normal);

            BuildHpBar(cmdRow, cmdHp, 8f, 24f);

            // 2. Combat Squad Cards
            bool canDismiss = player.army.squads.Count > 1;
            for (int i = 0; i < player.army.squads.Count; i++)
            {
                int sqIdx = i;
                CampaignSquadEntry entry = player.army.squads[i];
                if (entry == null || entry.loadout == null) continue;

                ComputedSquadStats st = EquipmentDatabase.ComputeStats(entry.loadout);
                string cls = EquipmentDatabase.GetUnitClassLabel(entry.loadout.unitType);
                float sqUpkeep = Mathf.Max(8f, st.goldCost * 0.08f);
                float hp = Mathf.Clamp01(entry.hpRatio);

                string originTag = FormatOriginBonusTag(entry);
                string infoLine = string.IsNullOrEmpty(originTag)
                    ? $"<b>{entry.loadout.squadName}</b> <color=#B0B0B0>({cls}, ~{sqUpkeep:0}u/mo)</color>\n" +
                      $"<size=11><color=#C0C0C0>{st.gearSummary}</color></size>"
                    : $"<b>{entry.loadout.squadName}</b> <color=#B0B0B0>({cls}, ~{sqUpkeep:0}u/mo)</color> <size=11><color=#8CD97A>{originTag}</color></size>\n" +
                      $"<size=11><color=#C0C0C0>{st.gearSummary}</color></size>";

                RectTransform row = CreateCardRow(_rosterContent, $"Squad_{i}", 66f, redOutline: false);
                BloodlinesUIHelper.CreateText(row, "Info",
                    infoLine,
                    13, TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                    new Vector2(0f, 0.36f), new Vector2(0.77f, 1f), new Vector2(10f, 0f), new Vector2(-4f, -4f),
                    _bodyFont, FontStyle.Normal);

                BuildHpBar(row, hp, 8f, 24f, rightAnchor: 0.76f);

                StyledButton disBtn = BloodlinesUIHelper.CreateButton(row, $"Dismiss_{i}", "Dismiss", 12, _bodyFont, b1, _white, false,
                    new Vector2(0.78f, 0.16f), new Vector2(0.98f, 0.84f), Vector2.zero, Vector2.zero,
                    () => OnDismissSquadClicked(sqIdx));
                disBtn.button.interactable = canDismiss;
            }

            // 3. Reinforce All Wounded Button
            bool friendlyStationed = IsStationedInFriendlyFief(player, curFief);
            float missingRatio = Mathf.Max(0f, 1f - player.army.commanderHpRatio);
            for (int i = 0; i < player.army.squads.Count; i++)
            {
                CampaignSquadEntry sq = player.army.squads[i];
                if (sq != null && sq.hpRatio > 0.01f && sq.hpRatio < 1f)
                    missingRatio += (1f - sq.hpRatio);
            }

            if (missingRatio <= 0.005f)
            {
                _reinforceBtn.label.text = "Warhost at Full Strength";
                _reinforceBtn.button.interactable = false;
            }
            else
            {
                int reinforceCost = Mathf.Max(15, Mathf.CeilToInt(missingRatio * 55f));
                _reinforceBtn.label.text = friendlyStationed
                    ? $"Reinforce All Wounded ({reinforceCost}u)"
                    : $"Reinforce Requires Friendly Fief ({reinforceCost}u)";
                _reinforceBtn.button.interactable = friendlyStationed && player.gold >= reinforceCost;
            }

            // 4. Garrison Transfer Controls (only at player-owned unoccupied fief)
            bool ownStationed = friendlyStationed && curFief != null && curFief.ownerLordId == player.id;
            if (ownStationed)
            {
                int maxGarr = BuildingDatabase.ComputeFiefMaxGarrison(curFief);
                string fName = curFiefDef != null ? curFiefDef.DisplayName : "Fief";
                _garrisonInfoText.text = $"<b>{fName} Garrison:</b> {curFief.garrisonStrength} / {maxGarr} defenders";
                _addGarrisonBtn.button.interactable = curFief.garrisonStrength < maxGarr && player.gold >= 2f;
                _subGarrisonBtn.button.interactable = curFief.garrisonStrength > 20;
            }
            else
            {
                _garrisonInfoText.text = "<color=#9E9E9E>Station your Warhost in a fief you personally own to transfer Garrison troops.</color>";
                _addGarrisonBtn.button.interactable = false;
                _subGarrisonBtn.button.interactable = false;
            }
        }

        private void BuildHpBar(Transform parent, float ratio, float bottomY, float topY, float rightAnchor = 0.97f)
        {
            Color col = ratio >= 0.70f
                ? new Color(0.28f, 0.72f, 0.34f, 1f)
                : (ratio >= 0.35f ? BloodlinesUIHelper.GoldAccent : BloodlinesUIHelper.RedHover);

            Image fill = BloodlinesUIHelper.CreateProgressBar(parent, "HpBar", _theme, _white,
                new Vector2(0.02f, 0f), new Vector2(rightAnchor - 0.12f, 0f),
                new Vector2(0f, bottomY), new Vector2(0f, topY), false, col);
            fill.fillAmount = Mathf.Clamp01(ratio);

            BloodlinesUIHelper.CreateText(parent, "HpPct", $"{Mathf.RoundToInt(ratio * 100f)}%", 12, TextAnchor.MiddleRight,
                col,
                new Vector2(rightAnchor - 0.12f, 0f), new Vector2(rightAnchor, 0f),
                new Vector2(0f, bottomY - 2f), new Vector2(0f, topY + 2f), _bodyFont, FontStyle.Bold);
        }

        private void RefreshRightRecruitBuilder(CampaignState state, CongiaWorldBlueprint world, LordState player,
            FiefState curFief, CongiaFiefDef curFiefDef)
        {
            bool canRecruitHere = IsStationedInFriendlyFief(player, curFief);
            _recruitActiveGroup.SetActive(canRecruitHere);
            _recruitBlockedGroup.SetActive(!canRecruitHere);

            if (!canRecruitHere)
            {
                string fName = curFiefDef != null ? curFiefDef.DisplayName : "the field";
                string why;
                if (player.army.isInSiege)
                    why = $"Your Warhost is currently besieging <b>{fName}</b>.\nBreak siege or capture the fief, then station in a friendly settlement to recruit new squads.";
                else if (player.army.isMoving)
                    why = $"Your Warhost is currently marching across Congia (near <b>{fName}</b>).\nWait until your army arrives at a friendly or owned fief to recruit new squads.";
                else
                    why = $"Your Warhost is stationed in foreign or occupied territory (<b>{fName}</b>).\nMarch your Warhost to an owned or friendly kingdom fief to recruit and reinforce squads.";

                _recruitBlockedText.text = why;
                return;
            }

            // Ensure valid draft loadout
            if (_draftLoadout == null || _draftLoadout.unitType == UnitType.Commander)
                _draftLoadout = EquipmentDatabase.CreateDefaultLoadout(UnitType.Infantry, "Men-at-Arms");
            EquipmentDatabase.SanitizeLoadout(_draftLoadout);

            // Fief Military Infrastructure & Strategic Discounts
            string fname = curFiefDef != null ? curFiefDef.DisplayName : $"Fief #{curFief.fiefId}";
            int barLv = curFief.GetBuildingLevel(BuildingType.Barracks);
            int arcLv = curFief.GetBuildingLevel(BuildingType.ArcheryGrounds);
            int stbLv = curFief.GetBuildingLevel(BuildingType.Stables);
            int frgLv = curFief.GetBuildingLevel(BuildingType.Forge);
            int fltLv = curFief.GetBuildingLevel(BuildingType.Fletcher);
            FiefBuildingBonuses townBonuses = BuildingDatabase.ComputeFiefBuildingBonuses(curFief);

            HashSet<StrategicGoodCategory> cats = FiefGovernanceSystem.GetLordStrategicCategories(state, world, player.id);
            var bonuses = new List<string>();
            if (cats.Contains(StrategicGoodCategory.Metal)) bonuses.Add("<color=#66DD77>Metal (-15% Heavy)</color>");
            if (cats.Contains(StrategicGoodCategory.Mounts)) bonuses.Add("<color=#66DD77>Mounts (-20% Cav)</color>");
            if (cats.Contains(StrategicGoodCategory.Supply)) bonuses.Add("<color=#66DD77>Supply (-15% Upkeep)</color>");
            string bonusStr = bonuses.Count > 0 ? string.Join(" | ", bonuses) : "None";

            var townParts = new List<string>();
            if (townBonuses.weaponDamageBonusPct > 0f || townBonuses.armorBonusPct > 0f)
                townParts.Add($"Forge +{Mathf.RoundToInt(townBonuses.weaponDamageBonusPct * 100f)}% Dmg/+{Mathf.RoundToInt(townBonuses.armorBonusPct * 100f)}% Arm");
            if (townBonuses.rangedDamageBonusPct > 0f || townBonuses.rangedRangeBonusPct > 0f)
                townParts.Add($"Fletcher +{Mathf.RoundToInt(townBonuses.rangedDamageBonusPct * 100f)}% Dmg/+{Mathf.RoundToInt(townBonuses.rangedRangeBonusPct * 100f)}% Rng");
            if (townBonuses.cavalrySpeedBonusPct > 0f || townBonuses.courierSpeedBonusPct > 0f)
                townParts.Add($"Stables +{Mathf.RoundToInt(townBonuses.cavalrySpeedBonusPct * 100f)}% Cav/+{Mathf.RoundToInt(townBonuses.courierSpeedBonusPct * 100f)}% Courier");
            string townStr = townParts.Count > 0 ? $"\n<size=11><color=#8CD97A>Recruit Bonuses: {string.Join("  |  ", townParts)}</color></size>" : string.Empty;

            _fiefInfraText.text =
                $"<b>{fname}:</b> Bar Lv {barLv} | Arc Lv {arcLv} | Stb Lv {stbLv} | Frg Lv {frgLv} | Flt Lv {fltLv}   |   <b>Synergies:</b> {bonusStr}{townStr}";

            if (!_squadNameInput.isFocused)
                _squadNameInput.SetTextWithoutNotify(_draftLoadout.squadName);

            for (int i = 0; i < RecruitableClasses.Length; i++)
                BloodlinesUIHelper.SetButtonActiveStyle(_unitTypeBtns[i], _white, _draftLoadout.unitType == RecruitableClasses[i]);

            // Weapons
            WeaponType[] weapons = EquipmentDatabase.GetWeaponsFor(_draftLoadout.unitType);
            for (int i = 0; i < _weaponBtns.Length; i++)
            {
                bool active = i < weapons.Length;
                _weaponBtns[i].button.gameObject.SetActive(active);
                if (!active) continue;
                WeaponType w = weapons[i];
                int c = EquipmentDatabase.GetWeaponCost(w);
                string cStr = c > 0 ? $"\n<color=#E8C257>+{c}u</color>" : "\n<color=#A0A0A0>Base</color>";
                _weaponBtns[i].label.text = EquipmentDatabase.GetWeaponName(w) + cStr;
                BloodlinesUIHelper.SetButtonActiveStyle(_weaponBtns[i], _white, _draftLoadout.weapon == w);
            }

            // Armors
            ArmorType[] armors = EquipmentDatabase.GetArmorsFor(_draftLoadout.unitType);
            for (int i = 0; i < _armorBtns.Length; i++)
            {
                ArmorType a = armors[i];
                int c = EquipmentDatabase.GetArmorCost(a);
                string cStr = c > 0 ? $"\n<color=#E8C257>+{c}u</color>" : "\n<color=#A0A0A0>Base</color>";
                _armorBtns[i].label.text = EquipmentDatabase.GetArmorName(a) + cStr;
                BloodlinesUIHelper.SetButtonActiveStyle(_armorBtns[i], _white, _draftLoadout.armor == a);
            }

            // Secondaries
            SecondaryType[] secs = EquipmentDatabase.GetSecondariesFor(_draftLoadout.unitType);
            for (int i = 0; i < _secondaryBtns.Length; i++)
            {
                bool active = i < secs.Length;
                _secondaryBtns[i].button.gameObject.SetActive(active);
                if (!active) continue;
                SecondaryType sc = secs[i];
                bool compat = EquipmentDatabase.IsSecondaryCompatible(_draftLoadout.unitType, _draftLoadout.weapon, sc);
                _secondaryBtns[i].button.interactable = compat;
                int c = EquipmentDatabase.GetSecondaryCost(sc);
                string cStr = !compat
                    ? "\n<color=#777777>Incompatible</color>"
                    : (c > 0 ? $"\n<color=#E8C257>+{c}u</color>" : "\n<color=#A0A0A0>Base</color>");
                _secondaryBtns[i].label.text = EquipmentDatabase.GetSecondaryName(sc) + cStr;
                BloodlinesUIHelper.SetButtonActiveStyle(_secondaryBtns[i], _white, compat && _draftLoadout.secondary == sc);
            }

            // Live Stats Preview (including active town Forge/Fletcher/Stables bonuses for selected class)
            ComputedSquadStats stats = EquipmentDatabase.ComputeStats(_draftLoadout);
            bool hasPreviewBonus = false;
            if (_draftLoadout.unitType == UnitType.Infantry && (townBonuses.weaponDamageBonusPct > 0f || townBonuses.armorBonusPct > 0f))
            {
                stats.meleeStrength *= 1f + townBonuses.weaponDamageBonusPct;
                stats.armor *= 1f + townBonuses.armorBonusPct;
                hasPreviewBonus = true;
            }
            else if (_draftLoadout.unitType == UnitType.Archers && (townBonuses.rangedDamageBonusPct > 0f || townBonuses.rangedRangeBonusPct > 0f))
            {
                stats.baseStrength *= 1f + townBonuses.rangedDamageBonusPct;
                stats.attackRange *= 1f + townBonuses.rangedRangeBonusPct;
                hasPreviewBonus = true;
            }
            else if (_draftLoadout.unitType == UnitType.Cavalry && townBonuses.cavalrySpeedBonusPct > 0f)
            {
                stats.moveSpeed *= 1f + townBonuses.cavalrySpeedBonusPct;
                hasPreviewBonus = true;
            }

            _hpPreviewBar.fillAmount = Mathf.Clamp01(stats.maxHP / 160f);
            _armorPreviewBar.fillAmount = Mathf.Clamp01(stats.armor / 90f);
            _orgPreviewBar.fillAmount = Mathf.Clamp01(stats.maxOrg / 135f);
            _speedPreviewBar.fillAmount = Mathf.Clamp01(stats.moveSpeed / 7.2f);

            string rangeLine = stats.attackRange > 0.1f
                ? $"Ranged: {stats.baseStrength:0.#} ({stats.attackRange:0}u, {stats.fireCooldown:0.1}s)"
                : "Ranged: None (Melee)";
            string bonusTag = hasPreviewBonus ? "   <color=#8CD97A>[Town Bonus Applied]</color>" : string.Empty;

            _statsBodyText.text =
                $"<b>HP:</b> {stats.maxHP:0}   |   <b>Melee:</b> {stats.meleeStrength:0.#}   |   <b>Charge:</b> {stats.chargeBonus:0.2}x{bonusTag}\n" +
                $"<b>{rangeLine}</b>\n" +
                $"<b>Armor:</b> {stats.armor:0}   |   <b>AP:</b> {stats.armorPiercing * 100f:0}%   |   <b>Shield:</b> M {stats.shieldBlockMelee * 100f:0}% / R {stats.shieldBlockRanged * 100f:0}%\n" +
                $"<b>Org:</b> {stats.maxOrg:0}   |   <b>Speed:</b> {stats.moveSpeed:0.1} u/s" +
                (stats.antiCavalryBonus > 1.05f ? "   |   <color=#66DD77>Anti-Cav +45%</color>" : "") +
                $"\n<size=12><color=#C0C0C0>{EquipmentDatabase.GetWeaponNote(_draftLoadout.weapon)}</color></size>";

            // Recruitment Cost, Unlocks & CTA
            int recruitCost = FiefGovernanceSystem.GetRecruitmentCost(
                state, world, player.id, curFief.fiefId, _draftLoadout, out bool unlocked, out string lockReason);

            int baseCost = Mathf.Max(60, stats.goldCost);
            int squadCap = BuildingDatabase.GetRankSquadCap(player.rank);
            bool atCap = player.army.squads.Count >= squadCap;
            bool hasGold = player.gold >= recruitCost;

            string discountNote = recruitCost < baseCost
                ? $" <color=#66DD77>(Discounted from {baseCost}u via Strategic Goods!)</color>"
                : string.Empty;

            if (!unlocked)
            {
                _costAndLockText.text =
                    $"<b>Cost:</b> <color=#E8C257>{recruitCost} uncia</color>{discountNote}\n" +
                    $"<color=#EE4444>LOCKED: {lockReason}</color>";
            }
            else if (atCap)
            {
                _costAndLockText.text =
                    $"<b>Cost:</b> <color=#E8C257>{recruitCost} uncia</color>{discountNote}\n" +
                    $"<color=#EE4444>WARHOST FULL ({player.army.squads.Count}/{squadCap} squads). Dismiss a squad or earn a higher Noble Rank!</color>";
            }
            else if (!hasGold)
            {
                _costAndLockText.text =
                    $"<b>Cost:</b> <color=#EE4444>{recruitCost} uncia</color> (Have {player.gold:0}u){discountNote}\n" +
                    "<color=#C0C0C0>Insufficient treasury to recruit this squad.</color>";
            }
            else
            {
                float estUpkeep = Mathf.Max(8f, stats.goldCost * 0.08f) * (cats.Contains(StrategicGoodCategory.Supply) ? 0.85f : 1f);
                _costAndLockText.text =
                    $"<b>Recruitment Cost:</b> <color=#E8C257>{recruitCost} uncia</color>{discountNote}\n" +
                    $"<color=#66DD77>Ready to recruit in {fname}</color>  |  Est. Upkeep: ~{estUpkeep:0.#} u/mo";
            }

            _recruitBtn.label.text = unlocked ? $"Recruit Squad ({recruitCost}u)" : "Locked — Build Infrastructure";
            _recruitBtn.button.interactable = unlocked && !atCap && hasGold;
        }

        // =====================================================================
        // ACTIONS
        // =====================================================================

        private void OnUnitTypeSelected(UnitType cls)
        {
            string defaultName = GetDefaultNameForClass(cls);
            string keepName = _customNameEntered && _draftLoadout != null ? _draftLoadout.squadName : defaultName;
            _draftLoadout = EquipmentDatabase.CreateDefaultLoadout(cls, keepName);
            EquipmentDatabase.SanitizeLoadout(_draftLoadout);
            RefreshNow();
        }

        private void OnWeaponSelected(int idx)
        {
            if (_draftLoadout == null) return;
            WeaponType[] weapons = EquipmentDatabase.GetWeaponsFor(_draftLoadout.unitType);
            if (idx < 0 || idx >= weapons.Length) return;
            _draftLoadout.weapon = weapons[idx];
            EquipmentDatabase.SanitizeLoadout(_draftLoadout);
            RefreshNow();
        }

        private void OnArmorSelected(int idx)
        {
            if (_draftLoadout == null) return;
            ArmorType[] armors = EquipmentDatabase.GetArmorsFor(_draftLoadout.unitType);
            if (idx < 0 || idx >= armors.Length) return;
            _draftLoadout.armor = armors[idx];
            RefreshNow();
        }

        private void OnSecondarySelected(int idx)
        {
            if (_draftLoadout == null) return;
            SecondaryType[] secs = EquipmentDatabase.GetSecondariesFor(_draftLoadout.unitType);
            if (idx < 0 || idx >= secs.Length) return;
            if (!EquipmentDatabase.IsSecondaryCompatible(_draftLoadout.unitType, _draftLoadout.weapon, secs[idx])) return;
            _draftLoadout.secondary = secs[idx];
            RefreshNow();
        }

        private void OnRecruitSquadClicked()
        {
            if (_manager == null || _manager.State == null || _manager.World == null || _draftLoadout == null)
                return;
            LordState player = _manager.State.GetPlayerLord();
            if (player == null || player.army == null) return;

            if (_squadNameInput != null && !string.IsNullOrWhiteSpace(_squadNameInput.text))
                _draftLoadout.squadName = _squadNameInput.text.Trim();

            if (FiefGovernanceSystem.RecruitSquad(
                _manager.State, _manager.World, player.id, player.army.currentFiefId, _draftLoadout, out string reason))
            {
                _customNameEntered = false;
                _manager.NotifyStateChanged(reason);
                SetStatus(reason);
                RefreshNow();
            }
            else
            {
                SetStatus(reason);
                RefreshNow();
            }
        }

        private void OnDismissSquadClicked(int squadIndex)
        {
            if (_manager == null || _manager.State == null) return;
            LordState player = _manager.State.GetPlayerLord();
            if (player == null || player.army == null || player.army.squads == null) return;
            if (player.army.squads.Count <= 1)
            {
                SetStatus("Cannot dismiss your final combat squad.");
                return;
            }
            if (squadIndex < 0 || squadIndex >= player.army.squads.Count) return;

            string name = player.army.squads[squadIndex]?.loadout?.squadName ?? "Squad";
            player.army.squads.RemoveAt(squadIndex);
            string msg = $"Dismissed {name} from your Warhost.";
            _manager.NotifyStateChanged(msg);
            SetStatus(msg);
            RefreshNow();
        }

        private void OnReinforceClicked()
        {
            if (_manager == null || _manager.State == null) return;
            LordState player = _manager.State.GetPlayerLord();
            if (player == null || player.army == null) return;

            if (FiefGovernanceSystem.ReinforceWarhost(_manager.State, player.id, player.army.currentFiefId, out string reason))
                _manager.NotifyStateChanged(reason);

            SetStatus(reason);
            RefreshNow();
        }

        private void OnTransferGarrisonClicked(int amount)
        {
            if (_manager == null || _manager.State == null) return;
            LordState player = _manager.State.GetPlayerLord();
            if (player == null || player.army == null) return;

            if (FiefGovernanceSystem.TransferGarrison(_manager.State, player.id, player.army.currentFiefId, amount, out string reason))
                _manager.NotifyStateChanged(reason);

            SetStatus(reason);
            RefreshNow();
        }

        // =====================================================================
        // HELPERS
        // =====================================================================

        private static bool IsStationedInFriendlyFief(LordState player, FiefState curFief)
        {
            if (player == null || player.army == null || curFief == null) return false;
            if (player.army.isMoving || player.army.isInSiege) return false;
            if (curFief.IsOccupied || (curFief.siege != null && curFief.siege.active)) return false;
            return curFief.ownerLordId == player.id || curFief.ownerKingdomId == player.kingdomId;
        }

        private static string GetDefaultNameForClass(UnitType cls)
        {
            switch (cls)
            {
                case UnitType.Archers: return "Longbowmen";
                case UnitType.Cavalry: return "House Lancers";
                default: return "Men-at-Arms";
            }
        }

        private static string FormatOriginBonusTag(CampaignSquadEntry entry)
        {
            if (entry == null) return string.Empty;
            var parts = new List<string>(2);
            if (entry.weaponDamageBonusPct > 0.001f || entry.armorBonusPct > 0.001f)
                parts.Add($"+{Mathf.RoundToInt(entry.weaponDamageBonusPct * 100f)}% Dmg/+{Mathf.RoundToInt(entry.armorBonusPct * 100f)}% Arm");
            if (entry.rangedDamageBonusPct > 0.001f || entry.rangedRangeBonusPct > 0.001f)
                parts.Add($"+{Mathf.RoundToInt(entry.rangedDamageBonusPct * 100f)}% RDmg/+{Mathf.RoundToInt(entry.rangedRangeBonusPct * 100f)}% Rng");
            if (entry.cavalrySpeedBonusPct > 0.001f)
                parts.Add($"+{Mathf.RoundToInt(entry.cavalrySpeedBonusPct * 100f)}% Spd");
            return parts.Count > 0 ? $"[{string.Join(", ", parts)}]" : string.Empty;
        }

        private RectTransform CreateCardRow(Transform parent, string name, float height, bool redOutline)
        {
            RectTransform rt = BloodlinesUIHelper.CreatePanel(parent, name, _theme, _white,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, useMainMenuFrame: false, redOutline: redOutline);
            LayoutElement le = rt.gameObject.AddComponent<LayoutElement>();
            le.minHeight = height;
            le.preferredHeight = height;
            rt.sizeDelta = new Vector2(rt.sizeDelta.x, height);
            return rt;
        }

        private static GameObject CreateStretchContainer(Transform parent, string name)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            return go;
        }

        private void SetStatus(string msg)
        {
            if (_statusText != null)
                _statusText.text = msg ?? string.Empty;
            _statusTimer = string.IsNullOrEmpty(msg) ? 0f : 6f;
        }

        private static bool IsTypingInInputField()
        {
            if (EventSystem.current == null || EventSystem.current.currentSelectedGameObject == null)
                return false;
            return EventSystem.current.currentSelectedGameObject.GetComponent<InputField>() != null;
        }

        private static void ClearChildren(Transform parent)
        {
            if (parent == null) return;
            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                Transform child = parent.GetChild(i);
                child.gameObject.SetActive(false);
                child.SetParent(null, false);
                Destroy(child.gameObject);
            }
        }
    }
}
