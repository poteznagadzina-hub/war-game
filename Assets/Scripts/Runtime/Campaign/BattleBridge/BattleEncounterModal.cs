using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace WarGame.Campaign
{
    /// <summary>
    /// Centered Bloodlines modal displayed when a FieldBattle, SiegeAssault, or ClanDuel triggers.
    /// Shows Congia terrain preview, side-by-side force breakdown with HP % bars, estimated odds,
    /// Fight Tactical Battle / Auto-Resolve / Withdraw controls, and a Post-Auto-Resolve Summary view.
    /// </summary>
    public partial class BattleEncounterModal : MonoBehaviour
    {
        private BloodlinesUITheme _theme;
        private CampaignManager _manager;
        private Font _displayFont;
        private Font _bodyFont;
        private Sprite _white;

        private GameObject _modalRoot;

        // Pre-battle Briefing Card
        private GameObject _briefingCardObj;
        private Text _briefingTitleText;
        private Text _briefingTagText;
        private Text _terrainPreviewText;
        private Image _oddsPlayerFill;
        private Text _oddsLabelText;
        private Text _playerColHeader;
        private Text _enemyColHeader;
        private RectTransform _playerListContent;
        private RectTransform _enemyListContent;
        private StyledButton _fightLiveBtn;
        private StyledButton _withdrawBtn;

        // Post-Auto-Resolve Summary Card
        private GameObject _resultCardObj;
        private Text _resultOutcomeText;
        private Text _resultSubtitleText;
        private Text _resultSummaryText;
        private Text _resultRewardsText;
        private Text _resultCasualtiesText;

        private bool _isOpen;
        private CampaignBattleContext _activeCtx;

        public bool IsOpen => _isOpen && _modalRoot != null && _modalRoot.activeSelf;

        public void Initialize(Transform canvasRoot, BloodlinesUITheme theme, CampaignManager manager)
        {
            _theme = theme;
            _manager = manager;

            Font fallback = ProceduralArt.GetGameFont();
            _displayFont = theme != null && theme.displayFont != null ? theme.displayFont : fallback;
            _bodyFont = theme != null && theme.bodyFont != null ? theme.bodyFont : fallback;
            _white = ProceduralArt.GetWhitePixel();

            BuildUI(canvasRoot);
            Hide();
        }

        public void ShowEncounter(CampaignBattleContext ctx)
        {
            if (_modalRoot == null || ctx == null)
            {
                Hide();
                return;
            }

            _activeCtx = ctx;
            _isOpen = true;
            _modalRoot.SetActive(true);
            _modalRoot.transform.SetAsLastSibling();

            _briefingCardObj.SetActive(true);
            _resultCardObj.SetActive(false);

            PopulateEncounterBriefing(ctx);
        }

        public void ShowAutoResolveResult(CampaignBattleContext ctx, CampaignBattleResult result)
        {
            if (_modalRoot == null || result == null)
            {
                Hide();
                return;
            }

            _activeCtx = ctx ?? _activeCtx;
            _isOpen = true;
            _modalRoot.SetActive(true);
            _modalRoot.transform.SetAsLastSibling();

            _briefingCardObj.SetActive(false);
            _resultCardObj.SetActive(true);

            PopulateAutoResolveSummary(_activeCtx, result);
        }

        public void Hide()
        {
            _isOpen = false;
            _activeCtx = null;
            if (_modalRoot != null)
            {
                _modalRoot.SetActive(false);
            }
        }

        private void Update()
        {
            if (!_isOpen || _modalRoot == null) return;
            BattleManager bm = BattleManager.Instance;
            if (bm != null && bm.Phase != BattlePhase.CampaignMap)
            {
                Hide();
            }
        }

        // =========================================================================
        // UI CONSTRUCTION
        // =========================================================================

        private void BuildUI(Transform canvasRoot)
        {
            _modalRoot = new GameObject("BattleEncounterModalRoot");
            _modalRoot.transform.SetParent(canvasRoot, false);
            RectTransform full = _modalRoot.AddComponent<RectTransform>();
            full.anchorMin = Vector2.zero;
            full.anchorMax = Vector2.one;
            full.offsetMin = Vector2.zero;
            full.offsetMax = Vector2.zero;

            Image dim = _modalRoot.AddComponent<Image>();
            dim.sprite = _white;
            dim.color = new Color(0.02f, 0.02f, 0.02f, 0.78f);

            BuildBriefingCard(_modalRoot.transform);
            BuildResultCard(_modalRoot.transform);
        }

        private void BuildBriefingCard(Transform parent)
        {
            RectTransform card = BloodlinesUIHelper.CreatePanel(parent, "EncounterBriefingCard", _theme, _white,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(-540f, -380f), new Vector2(540f, 380f), useMainMenuFrame: true, redOutline: true);
            _briefingCardObj = card.gameObject;

            // Header Title & Encounter Tag
            _briefingTitleText = BloodlinesUIHelper.CreateText(card, "Title", "Battle of Congia", 38,
                TextAnchor.MiddleCenter, BloodlinesUIHelper.RedHover,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(24f, -66f), new Vector2(-24f, -10f),
                _displayFont, FontStyle.Normal);

            _briefingTagText = BloodlinesUIHelper.CreateText(card, "EncounterTag", "", 15,
                TextAnchor.MiddleCenter, BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(24f, -94f), new Vector2(-24f, -66f),
                _bodyFont, FontStyle.Bold);

            // Congia Terrain Preview Bar
            RectTransform terrBox = BloodlinesUIHelper.CreatePanel(card, "TerrainPreviewBox", _theme, _white,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(24f, -158f), new Vector2(-24f, -100f),
                useMainMenuFrame: false);

            _terrainPreviewText = BloodlinesUIHelper.CreateText(terrBox, "TerrainText", "", 14,
                TextAnchor.MiddleCenter, BloodlinesUIHelper.MainWhite,
                Vector2.zero, Vector2.one, new Vector2(14f, 4f), new Vector2(-14f, -4f),
                _bodyFont, FontStyle.Normal);

            // Estimated Odds Bar
            GameObject oddsBox = new GameObject("OddsBox");
            oddsBox.transform.SetParent(card, false);
            RectTransform oRt = oddsBox.AddComponent<RectTransform>();
            oRt.anchorMin = new Vector2(0f, 1f);
            oRt.anchorMax = new Vector2(1f, 1f);
            oRt.offsetMin = new Vector2(24f, -210f);
            oRt.offsetMax = new Vector2(-24f, -166f);

            _oddsLabelText = BloodlinesUIHelper.CreateText(oRt, "OddsLabel", "Estimated Balance of Power", 13,
                TextAnchor.MiddleCenter, BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 0.52f), new Vector2(1f, 1f), Vector2.zero, Vector2.zero,
                _bodyFont, FontStyle.Bold);

            GameObject barBg = new GameObject("OddsBarBg");
            barBg.transform.SetParent(oRt, false);
            RectTransform bBgRt = barBg.AddComponent<RectTransform>();
            bBgRt.anchorMin = new Vector2(0f, 0.06f);
            bBgRt.anchorMax = new Vector2(1f, 0.48f);
            bBgRt.offsetMin = Vector2.zero;
            bBgRt.offsetMax = Vector2.zero;
            Image enemyBg = barBg.AddComponent<Image>();
            enemyBg.sprite = _white;
            enemyBg.color = new Color(0.68f, 0.14f, 0.12f, 0.95f);

            GameObject fillGo = new GameObject("OddsPlayerFill");
            fillGo.transform.SetParent(bBgRt, false);
            RectTransform fRt = fillGo.AddComponent<RectTransform>();
            fRt.anchorMin = Vector2.zero;
            fRt.anchorMax = Vector2.one;
            fRt.offsetMin = Vector2.zero;
            fRt.offsetMax = Vector2.zero;
            _oddsPlayerFill = fillGo.AddComponent<Image>();
            _oddsPlayerFill.sprite = _white;
            _oddsPlayerFill.type = Image.Type.Filled;
            _oddsPlayerFill.fillMethod = Image.FillMethod.Horizontal;
            _oddsPlayerFill.fillOrigin = (int)Image.OriginHorizontal.Left;
            _oddsPlayerFill.fillAmount = 0.5f;
            _oddsPlayerFill.color = new Color(0.24f, 0.56f, 0.82f, 0.98f);

            // Center tick mark on odds bar
            GameObject midTick = new GameObject("MidTick");
            midTick.transform.SetParent(bBgRt, false);
            RectTransform mRt = midTick.AddComponent<RectTransform>();
            mRt.anchorMin = new Vector2(0.5f, 0f);
            mRt.anchorMax = new Vector2(0.5f, 1f);
            mRt.offsetMin = new Vector2(-1.5f, -2f);
            mRt.offsetMax = new Vector2(1.5f, 2f);
            Image mImg = midTick.AddComponent<Image>();
            mImg.sprite = _white;
            mImg.color = BloodlinesUIHelper.GoldAccent;

            // Left Column — Player Warhost
            RectTransform leftCol = BloodlinesUIHelper.CreatePanel(card, "PlayerForceCol", _theme, _white,
                new Vector2(0f, 0f), new Vector2(0.49f, 1f), new Vector2(24f, 94f), new Vector2(-6f, -218f),
                useMainMenuFrame: false);

            RectTransform pHdr = BloodlinesUIHelper.CreateNoticeHeader(leftCol, "PlayerHdr", "Your Warhost",
                _theme, _white, _displayFont,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(8f, -42f), new Vector2(-8f, -6f), 20);
            _playerColHeader = pHdr.GetComponentInChildren<Text>();

            BloodlinesUIHelper.CreateScrollView(leftCol, "PlayerForceScroll", 6f,
                new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(10f, 10f), new Vector2(-10f, -48f),
                out _playerListContent);

            // Right Column — Enemy Force / Garrison
            RectTransform rightCol = BloodlinesUIHelper.CreatePanel(card, "EnemyForceCol", _theme, _white,
                new Vector2(0.51f, 0f), new Vector2(1f, 1f), new Vector2(6f, 94f), new Vector2(-24f, -218f),
                useMainMenuFrame: false);

            RectTransform eHdr = BloodlinesUIHelper.CreateNoticeHeader(rightCol, "EnemyHdr", "Opposing Host",
                _theme, _white, _displayFont,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(8f, -42f), new Vector2(-8f, -6f), 20);
            _enemyColHeader = eHdr.GetComponentInChildren<Text>();

            BloodlinesUIHelper.CreateScrollView(rightCol, "EnemyForceScroll", 6f,
                new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(10f, 10f), new Vector2(-10f, -48f),
                out _enemyListContent);

            // Footer Action Buttons (3 clear buttons, swapped out for Smuggler 3-way Parley)
            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;

            _standardFooterObj = new GameObject("StandardBattleFooter");
            _standardFooterObj.transform.SetParent(card, false);
            RectTransform sfRt = _standardFooterObj.AddComponent<RectTransform>();
            sfRt.anchorMin = Vector2.zero;
            sfRt.anchorMax = Vector2.one;
            sfRt.offsetMin = Vector2.zero;
            sfRt.offsetMax = Vector2.zero;

            _fightLiveBtn = BloodlinesUIHelper.CreateButton(sfRt, "FightTacticalBtn", "Fight Tactical Battle", 24,
                _displayFont, b3, _white, true,
                new Vector2(0.025f, 0f), new Vector2(0.455f, 0f), new Vector2(0f, 22f), new Vector2(0f, 78f),
                () => _manager?.LaunchTacticalBattleForActiveEncounter());

            BloodlinesUIHelper.CreateButton(sfRt, "AutoResolveBtn", "Auto-Resolve", 18,
                _bodyFont, b1, _white, false,
                new Vector2(0.475f, 0f), new Vector2(0.735f, 0f), new Vector2(0f, 22f), new Vector2(0f, 78f),
                () => _manager?.AutoResolveActiveEncounter());

            _withdrawBtn = BloodlinesUIHelper.CreateButton(sfRt, "WithdrawBtn", "Withdraw", 17,
                _bodyFont, b1, _white, false,
                new Vector2(0.755f, 0f), new Vector2(0.975f, 0f), new Vector2(0f, 22f), new Vector2(0f, 78f),
                () => _manager?.WithdrawActiveEncounter());

            BuildRogueBriefingExtras(card);
        }

        private void BuildResultCard(Transform parent)
        {
            RectTransform card = BloodlinesUIHelper.CreatePanel(parent, "AutoResolveResultCard", _theme, _white,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(-390f, -290f), new Vector2(390f, 290f), useMainMenuFrame: true, redOutline: true);
            _resultCardObj = card.gameObject;

            _resultOutcomeText = BloodlinesUIHelper.CreateText(card, "OutcomeTitle", "Victory", 44,
                TextAnchor.MiddleCenter, BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(24f, -74f), new Vector2(-24f, -12f),
                _displayFont, FontStyle.Normal);

            _resultSubtitleText = BloodlinesUIHelper.CreateText(card, "OutcomeSub", "", 16,
                TextAnchor.MiddleCenter, BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(24f, -104f), new Vector2(-24f, -74f),
                _bodyFont, FontStyle.Bold);

            // Summary Narrative Box
            RectTransform sumBox = BloodlinesUIHelper.CreatePanel(card, "SummaryBox", _theme, _white,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(26f, -206f), new Vector2(-26f, -114f),
                useMainMenuFrame: false);
            _resultSummaryText = BloodlinesUIHelper.CreateText(sumBox, "SummaryBody", "", 14,
                TextAnchor.MiddleCenter, BloodlinesUIHelper.MainWhite,
                Vector2.zero, Vector2.one, new Vector2(14f, 8f), new Vector2(-14f, -8f),
                _bodyFont, FontStyle.Normal);

            // Spoils & Rewards Box
            RectTransform rewBox = BloodlinesUIHelper.CreatePanel(card, "RewardsBox", _theme, _white,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(26f, -310f), new Vector2(-26f, -216f),
                useMainMenuFrame: false);
            BloodlinesUIHelper.CreateText(rewBox, "RewHdr", "Spoils & Strategic Impact", 14, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(14f, -26f), new Vector2(-14f, -4f),
                _bodyFont, FontStyle.Bold);
            _resultRewardsText = BloodlinesUIHelper.CreateText(rewBox, "RewBody", "", 14, TextAnchor.UpperLeft,
                BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(14f, 8f), new Vector2(-14f, -28f),
                _bodyFont, FontStyle.Normal);

            // Casualties Breakdown Box
            RectTransform casBox = BloodlinesUIHelper.CreatePanel(card, "CasualtiesBox", _theme, _white,
                new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(26f, 90f), new Vector2(-26f, -320f),
                useMainMenuFrame: false);
            BloodlinesUIHelper.CreateText(casBox, "CasHdr", "Battle Casualties & Survivors", 14, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(14f, -26f), new Vector2(-14f, -4f),
                _bodyFont, FontStyle.Bold);
            _resultCasualtiesText = BloodlinesUIHelper.CreateText(casBox, "CasBody", "", 13, TextAnchor.UpperLeft,
                BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(14f, 8f), new Vector2(-14f, -28f),
                _bodyFont, FontStyle.Normal);

            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;
            _resultContinueBtn = BloodlinesUIHelper.CreateButton(card, "ContinueBtn", "Continue", 24, _displayFont, b3, _white, true,
                new Vector2(0.28f, 0f), new Vector2(0.72f, 0f), new Vector2(0f, 22f), new Vector2(0f, 74f),
                Hide);

            BuildRogueResultExtras(card);
            _resultCardObj.SetActive(false);
        }

        // =========================================================================
        // POPULATE BRIEFING & AUTO-RESOLVE SUMMARY
        // =========================================================================

        private void PopulateEncounterBriefing(CampaignBattleContext ctx)
        {
            CongiaWorldBlueprint world = _manager != null ? _manager.World : null;
            CongiaFiefDef fDef = world != null ? world.GetFief(ctx.fiefId) : null;

            _briefingTitleText.text = !string.IsNullOrEmpty(ctx.battleTitle) ? ctx.battleTitle : "Campaign Battle";

            string kindTag = GetEncounterKindLabel(ctx.kind);
            string roleTag = ctx.playerIsAttacker ? "You are Attacking" : "You are Defending";
            string locTag = fDef != null ? $"{fDef.DisplayName} ({fDef.biomeName})" : $"Province #{ctx.fiefId}";
            _briefingTagText.text = $"[{kindTag}]   •   {roleTag}   •   {locTag}";

            // Congia Terrain Preview
            MapGenerationConfig cfg = ctx.terrainConfig ?? new MapGenerationConfig();
            string riverStr = cfg.riverMode == RiverMode.Forked ? "Forked (Y)" : cfg.riverMode.ToString();
            string seaStr = cfg.seaMode == SeaMode.GreatSea ? "Great Sea" : cfg.seaMode.ToString();
            string fortPart = (ctx.kind == EncounterKind.SiegeAssault && ctx.defenderFortificationBonus > 0.005f)
                ? $"\n<color=#F08848><b>Defender Fortification Bonus: +{Mathf.RoundToInt(ctx.defenderFortificationBonus * 100f)}%</b></color>"
                : string.Empty;

            _terrainPreviewText.text =
                $"<b>Congia Battlefield Terrain:</b>  " +
                $"Forest <color=#8CD97A>{Mathf.RoundToInt(cfg.forestDensity * 100f)}%</color>   |   " +
                $"Hills <color=#D8C088>{Mathf.RoundToInt(cfg.hillIntensity * 100f)}%</color>   |   " +
                $"River <color=#7EC4F2>{riverStr}</color>   |   " +
                $"Sea <color=#7EC4F2>{seaStr}</color>   |   " +
                $"Roads <color=#E8C257>{Mathf.RoundToInt(cfg.roadDensity * 100f)}%</color>{fortPart}";

            // Estimated Odds Calculation (mirrors CampaignBattleBridge power math)
            SkillTreeStore skills = BattleManager.Instance != null ? BattleManager.Instance.Skills : null;
            float pPower = EstimatePower(ctx.playerPreset, ctx.playerSquadHpRatios, ctx.playerCommanderHpRatio, cfg);
            float ePower = EstimatePower(ctx.enemyPreset, ctx.enemySquadHpRatios, ctx.enemyCommanderHpRatio, cfg);

            float skillBonus = EstimateSkillBonus(skills);
            pPower *= (1f + skillBonus);

            float fortBonus = Mathf.Clamp(ctx.defenderFortificationBonus, 0f, 0.35f);
            if (ctx.playerIsAttacker) ePower *= (1f + fortBonus);
            else pPower *= (1f + fortBonus);

            float pShare = Mathf.Clamp01(pPower / Mathf.Max(1f, pPower + ePower));
            _oddsPlayerFill.fillAmount = pShare;
            string verdict = pShare >= 0.62f ? "<color=#78D872>Favorable</color>"
                : (pShare >= 0.44f ? "<color=#E8C257>Contested</color>" : "<color=#F05A4A>Dangerous</color>");
            _oddsLabelText.text =
                $"Estimated Odds: <b>{Mathf.RoundToInt(pShare * 100f)}%</b> ({verdict})   —   " +
                $"Your Power {Mathf.RoundToInt(pPower):N0} vs Enemy {Mathf.RoundToInt(ePower):N0}";

            // Side-by-side Force Breakdown
            int pCount = ctx.playerPreset != null && ctx.playerPreset.squads != null ? ctx.playerPreset.squads.Count : 0;
            int eCount = ctx.enemyPreset != null && ctx.enemyPreset.squads != null ? ctx.enemyPreset.squads.Count : 0;

            if (_playerColHeader != null)
            {
                string pName = ctx.playerPreset != null && !string.IsNullOrEmpty(ctx.playerPreset.presetName)
                    ? ctx.playerPreset.presetName : "Player Warhost";
                _playerColHeader.text = $"{pName} ({pCount} Squads)";
            }

            if (_enemyColHeader != null)
            {
                string eName = ctx.enemyPreset != null && !string.IsNullOrEmpty(ctx.enemyPreset.presetName)
                    ? ctx.enemyPreset.presetName : "Enemy Force";
                string garTag = ctx.enemyGarrisonStrength > 0 ? $" • {ctx.enemyGarrisonStrength} Gar" : "";
                _enemyColHeader.text = $"{eName} ({eCount} Squads{garTag})";
            }

            PopulateForceColumn(_playerListContent, ctx.playerPreset, ctx.playerSquadHpRatios, ctx.playerSquadRegiments, ctx.playerCommanderHpRatio,
                isPlayer: true, garrisonStartIdx: int.MaxValue);

            int garStart = (ctx.kind == EncounterKind.SiegeAssault && ctx.playerIsAttacker)
                ? ctx.enemyDefenderLordSquadCount
                : int.MaxValue;
            PopulateForceColumn(_enemyListContent, ctx.enemyPreset, ctx.enemySquadHpRatios, ctx.enemySquadRegiments, ctx.enemyCommanderHpRatio,
                isPlayer: false, garrisonStartIdx: garStart);

            if (_fightLiveBtn.button != null)
            {
                bool imprisoned = _manager?.State != null && CaptivitySystem.IsPlayerImprisoned(_manager.State);
                bool pregnantLocked = _manager?.State != null && PregnancyEngine.IsFemalePlayerLateTrimester(_manager.State);
                bool locked = imprisoned || pregnantLocked;
                _fightLiveBtn.button.interactable = !locked;
                if (_fightLiveBtn.label != null)
                    _fightLiveBtn.label.text = imprisoned
                        ? "Imprisoned — Regency Captain Commands"
                        : (pregnantLocked ? "Late Trimester — Use Auto-Resolve" : "Fight Tactical Battle");
            }

            if (ctx.isNonLethalFirstBloodDuel)
            {
                _briefingTagText.text = $"[FIRST-BLOOD DUEL • NON-LETHAL]   •   {locTag}";
                _terrainPreviewText.text = "<b>Duel of Honor (Strictly Non-Lethal):</b> First to draw blood wins. Loser is wounded (25d), gains a <b>Rival</b> bond, and a defeated Rival Suitor withdraws from courtship. No warhost casualties or fief transfer.";
                if (_playerColHeader != null) _playerColHeader.text = "Your Champion";
                if (_enemyColHeader != null) _enemyColHeader.text = "Rival Suitor";
                if (_withdrawBtn.label != null) _withdrawBtn.label.text = "Yield Duel";
            }
            else if (_withdrawBtn.label != null)
            {
                _withdrawBtn.label.text = ctx.kind == EncounterKind.ClanDuel ? "Withdraw (Yield)" : "Withdraw";
            }

            PopulateRogueBriefingExtras(ctx);
        }

        private void PopulateForceColumn(
            RectTransform content,
            ArmyPreset preset,
            List<float> hpRatios,
            List<SquadRegimentSnapshot> regiments,
            float commanderHpRatio,
            bool isPlayer,
            int garrisonStartIdx)
        {
            ClearChildren(content);
            if (preset == null) return;

            if (preset.commander != null)
            {
                AddForceRow(content, preset.commander, commanderHpRatio, null, isCommander: true, isGarrison: false, isPlayer: isPlayer);
            }

            if (preset.squads != null)
            {
                for (int i = 0; i < preset.squads.Count; i++)
                {
                    SquadLoadout sl = preset.squads[i];
                    if (sl == null) continue;
                    float hp = (hpRatios != null && i < hpRatios.Count) ? Mathf.Clamp01(hpRatios[i]) : 1f;
                    SquadRegimentSnapshot reg = (regiments != null && i < regiments.Count) ? regiments[i] : null;
                    bool isGar = i >= garrisonStartIdx;
                    AddForceRow(content, sl, hp, reg, isCommander: false, isGarrison: isGar, isPlayer: isPlayer);
                }
            }
        }

        private void AddForceRow(
            Transform parent,
            SquadLoadout loadout,
            float hpRatio,
            SquadRegimentSnapshot reg,
            bool isCommander,
            bool isGarrison,
            bool isPlayer)
        {
            ComputedSquadStats s = EquipmentDatabase.ComputeStats(loadout);
            GameObject row = new GameObject($"SquadRow_{loadout.squadName}");
            row.transform.SetParent(parent, false);
            LayoutElement le = row.AddComponent<LayoutElement>();
            le.preferredHeight = 52f;

            Image bg = row.AddComponent<Image>();
            bg.sprite = _white;
            if (isCommander)
                bg.color = isPlayer ? new Color(0.14f, 0.20f, 0.28f, 0.90f) : new Color(0.28f, 0.12f, 0.10f, 0.90f);
            else
                bg.color = new Color(0.13f, 0.12f, 0.12f, 0.88f);

            int hpPct = Mathf.RoundToInt(Mathf.Clamp01(hpRatio) * 100f);
            string hpColor = hpPct >= 70 ? "#78D872" : (hpPct >= 35 ? "#E8C257" : "#F05A4A");
            string rankBadge = (reg != null && reg.IsValid && reg.rank != VeterancyRank.Recruit)
                ? $"<color={RegimentEngine.GetRankColorHex(reg.rank)}>[{reg.rank.ToString().ToUpperInvariant()}]</color> "
                : string.Empty;
            string badge = isCommander ? "<color=#E8C257>[CMD]</color> "
                : (isGarrison ? "<color=#D49854>[GAR]</color> " : rankBadge);
            string cls = EquipmentDatabase.GetUnitClassLabel(loadout.unitType);
            string unitTitle = (reg != null && reg.IsValid && !string.IsNullOrEmpty(reg.regimentName)) ? reg.regimentName : loadout.squadName;

            string topLine = $"{badge}<b>{unitTitle}</b> <size=11><color=#A8A29A>({cls})</color></size>  —  <color={hpColor}><b>{hpPct}% HP</b></color>";
            string subLine = $"<size=11><color=#B8B2A6>{s.gearSummary}  |  Str {s.baseStrength:0}  Arm {s.armor:0}  AP {s.armorPiercing * 100f:0}%</color></size>";

            BloodlinesUIHelper.CreateText(row.transform, "Info", topLine + "\n" + subLine, 13, TextAnchor.UpperLeft,
                BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 0.22f), new Vector2(1f, 1f), new Vector2(10f, 0f), new Vector2(-10f, -3f),
                _bodyFont, FontStyle.Normal);

            Color fillTint = isPlayer ? new Color(0.28f, 0.64f, 0.86f, 1f) : new Color(0.82f, 0.26f, 0.20f, 1f);
            Image hpFill = BloodlinesUIHelper.CreateProgressBar(row.transform, "HP", _theme, _white,
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(10f, 4f), new Vector2(-10f, 11f),
                isSegmented: false, fillTint: fillTint);
            hpFill.fillAmount = Mathf.Clamp01(hpRatio);
        }

        private void PopulateAutoResolveSummary(CampaignBattleContext ctx, CampaignBattleResult result)
        {
            bool won = result.playerWon;
            _resultOutcomeText.text = won ? "VICTORY!" : (result.retreated ? "RETREAT" : "DEFEAT");
            _resultOutcomeText.color = won ? BloodlinesUIHelper.GoldAccent : BloodlinesUIHelper.RedHover;

            string title = ctx != null && !string.IsNullOrEmpty(ctx.battleTitle) ? ctx.battleTitle : "Campaign Engagement";
            string kindStr = ctx != null ? GetEncounterKindLabel(ctx.kind) : "Battle";
            _resultSubtitleText.text = $"{title}   •   [{kindStr}]";

            _resultSummaryText.text = !string.IsNullOrEmpty(result.summaryText)
                ? result.summaryText
                : (won ? "Your warhost carried the day!" : "Your forces were driven from the field.");

            if (ctx != null && ctx.isNonLethalFirstBloodDuel)
            {
                _resultSubtitleText.text = $"{title}   •   [FIRST-BLOOD DUEL • NON-LETHAL]";
                _resultRewardsText.text = won
                    ? "<b>Outcome:</b> <color=#78D872>Victory by First Blood!</color>  |  <b>Rival Suitor:</b> Forced to withdraw &amp; wounded (25d)"
                    : "<b>Outcome:</b> <color=#F05A4A>Yielded at First Blood</color>  |  <b>Status:</b> Wounded (25d, strictly non-lethal)";
                _resultCasualtiesText.text = "<b>Duel Consequences:</b> No warhost casualties, no fief transfers, no captures. A lasting <b>Rival</b> bond has been forged between the duelists.";
                return;
            }

            // Rewards & Warscore
            string wsStr = (ctx != null && ctx.kind == EncounterKind.ClanDuel)
                ? "Clan Honor Settled"
                : $"{(result.warscoreDelta >= 0f ? "+" : "")}{result.warscoreDelta:0.#} Warscore";
            string spStr = result.skillPointsAwarded > 0
                ? $"   |   <color=#78D872>+{result.skillPointsAwarded} Commander SP</color>"
                : string.Empty;
            string guardBonusStr = (result.regimentSummary != null && result.regimentSummary.enemyGuardRenownBonus > 0.01f)
                ? $"\n<color=#F0C878><b>Enemy Veteran/Guard Destroyed:</b> +{result.regimentSummary.enemyGuardRenownBonus:0.#} Renown</color>" +
                  $" <size=11><color=#D8D2C6>({string.Join(", ", result.regimentSummary.destroyedEnemyEliteNames)})</color></size>"
                : string.Empty;

            _resultRewardsText.text =
                $"<b>Spoils:</b> <color=#E8C257>+{result.lootGold:N0} uncia</color>   |   " +
                $"<b>Warscore:</b> <color={(result.warscoreDelta >= 0f ? "#78D872" : "#F05A4A")}>{wsStr}</color>\n" +
                $"<b>Renown:</b> <color=#F0C878>+{result.renownGained:0.#}</color>   |   " +
                $"<b>Influence:</b> <color=#80E0FF>+{result.influenceGained:0.#}</color>   |   " +
                $"<b>Merit:</b> <color=#D6A4F2>+{result.meritGained:0.#}</color>{spStr}{guardBonusStr}";

            // Casualties Breakdown
            int pTotal = result.survivingPlayerSquadHpRatios != null ? result.survivingPlayerSquadHpRatios.Count : 0;
            int pSurv = CountSurviving(result.survivingPlayerSquadHpRatios);
            int pLost = Math.Max(0, pTotal - pSurv);

            int eTotal = result.survivingEnemySquadHpRatios != null ? result.survivingEnemySquadHpRatios.Count : 0;
            int eSurv = CountSurviving(result.survivingEnemySquadHpRatios);
            int eLost = Math.Max(0, eTotal - eSurv);

            var csb = new StringBuilder();
            csb.Append($"<b>Your Warhost:</b> {pSurv}/{pTotal} squads intact");
            if (pLost > 0) csb.Append($" <color=#F05A4A>({pLost} destroyed)</color>");
            csb.Append($"  |  Commander: {Mathf.RoundToInt(Mathf.Clamp01(result.survivingPlayerCommanderHpRatio) * 100f)}% HP\n");

            if (ctx != null && ctx.playerPreset != null && ctx.playerPreset.squads != null && result.survivingPlayerSquadHpRatios != null)
            {
                int n = Math.Min(ctx.playerPreset.squads.Count, result.survivingPlayerSquadHpRatios.Count);
                for (int i = 0; i < n; i++)
                {
                    if (i > 0) csb.Append("   •   ");
                    float r = result.survivingPlayerSquadHpRatios[i];
                    string sqName = ctx.playerPreset.squads[i] != null ? ctx.playerPreset.squads[i].squadName : $"Squad {i + 1}";
                    csb.Append(r < RegimentEngine.CadreSurvivalThreshold
                        ? $"<color=#F05A4A>{sqName} [LOST]</color>"
                        : $"{sqName} <color=#8CD97A>{Mathf.RoundToInt(r * 100f)}%</color>");
                }
                csb.Append('\n');
            }

            if (result.regimentSummary != null)
            {
                if (result.regimentSummary.promotions != null && result.regimentSummary.promotions.Count > 0)
                {
                    csb.Append("\n<color=#E8C257><b>Promoted:</b></color> ");
                    for (int i = 0; i < result.regimentSummary.promotions.Count; i++)
                    {
                        var pr = result.regimentSummary.promotions[i];
                        if (i > 0) csb.Append("  •  ");
                        csb.Append($"{pr.regimentName} ({pr.oldRank} → <color={RegimentEngine.GetRankColorHex(pr.newRank)}><b>{pr.newRank}</b></color>)");
                    }
                }
                if (result.regimentSummary.honors != null && result.regimentSummary.honors.Count > 0)
                {
                    csb.Append("\n<color=#7EC4F2><b>Battle Honors:</b></color> ");
                    for (int i = 0; i < result.regimentSummary.honors.Count; i++)
                    {
                        var hr = result.regimentSummary.honors[i];
                        if (i > 0) csb.Append("  •  ");
                        string trTag = hr.traitUnlocked != RegimentTrait.None ? $" [+{RegimentEngine.GetTraitDisplayName(hr.traitUnlocked)}]" : string.Empty;
                        csb.Append($"{hr.regimentName}: {hr.honorLabel}{trTag}");
                    }
                }
                if (result.regimentSummary.fallen != null && result.regimentSummary.fallen.Count > 0)
                {
                    csb.Append("\n<color=#F05A4A><b>Fallen Regiments (Memorialized):</b></color> ");
                    for (int i = 0; i < result.regimentSummary.fallen.Count; i++)
                    {
                        var fl = result.regimentSummary.fallen[i];
                        if (i > 0) csb.Append("  •  ");
                        csb.Append($"{fl.name} ({fl.peakRank})");
                    }
                }
            }

            csb.Append($"\n\n<b>Opposing Force:</b> {eSurv}/{eTotal} squads intact");
            if (eLost > 0) csb.Append($" <color=#8CD97A>({eLost} destroyed)</color>");
            csb.Append($"  |  Commander: {Mathf.RoundToInt(Mathf.Clamp01(result.survivingEnemyCommanderHpRatio) * 100f)}% HP");

            if (result.companionOutcomes != null && result.companionOutcomes.Count > 0 && _manager?.State?.dynasty != null)
            {
                csb.Append("\n<b>War Companions:</b> ");
                for (int i = 0; i < result.companionOutcomes.Count; i++)
                {
                    CampaignCompanionOutcome co = result.companionOutcomes[i];
                    DynastyCharacter ch = _manager.State.dynasty.GetCharacter(co.charId);
                    if (i > 0) csb.Append("  •  ");
                    string name = ch != null ? ch.firstName : $"Child #{co.charId}";
                    csb.Append(co.diedInBattle
                        ? $"<color=#F05A4A>{name} [FALLEN]</color>"
                        : $"{name} <color=#8CD97A>{Mathf.RoundToInt(co.survivingHpRatio * 100f)}%</color>");
                }
            }

            if (result.capturedNobles != null && result.capturedNobles.Count > 0)
            {
                csb.Append("\n<b>Captured Nobles:</b> ");
                for (int i = 0; i < result.capturedNobles.Count; i++)
                {
                    CapturedNobleOutcome cn = result.capturedNobles[i];
                    if (cn == null) continue;
                    if (i > 0) csb.Append("  •  ");
                    string col = cn.isPlayerSide ? "#F05A4A" : "#E8C257";
                    csb.Append($"<color={col}>{cn.name}</color> ({cn.reason})");
                }
            }

            _resultCasualtiesText.text = csb.ToString();
            PopulateRogueResultExtras(ctx, result);
        }

        // =========================================================================
        // HELPERS
        // =========================================================================

        private static float EstimatePower(ArmyPreset preset, List<float> hpRatios, float cmdHp, MapGenerationConfig terrain)
        {
            if (preset == null) return 50f;
            float total = 0f;
            float forest = terrain != null ? terrain.forestDensity : 0.2f;
            float hills = terrain != null ? terrain.hillIntensity : 0.3f;

            if (preset.commander != null)
            {
                ComputedSquadStats cs = EquipmentDatabase.ComputeStats(preset.commander);
                total += (70f + cs.maxHP * 0.45f + cs.baseStrength * 2.8f + cs.armor * 0.65f + cs.goldCost * 0.35f) * Mathf.Clamp(cmdHp, 0.1f, 1f);
            }

            if (preset.squads != null)
            {
                for (int i = 0; i < preset.squads.Count; i++)
                {
                    SquadLoadout sl = preset.squads[i];
                    if (sl == null) continue;
                    float ratio = (hpRatios != null && i < hpRatios.Count) ? Mathf.Clamp01(hpRatios[i]) : 1f;
                    if (ratio <= 0.01f) continue;

                    ComputedSquadStats st = EquipmentDatabase.ComputeStats(sl);
                    float sq = st.maxHP * 0.55f + st.baseStrength * 3.4f + st.meleeStrength * 1.15f +
                               st.armor * 0.75f + (st.shieldBlockMelee + st.shieldBlockRanged) * 32f +
                               st.armorPiercing * 26f + st.goldCost * 0.45f;

                    if (st.isMounted)
                    {
                        if (forest >= 0.36f) sq *= 0.84f;
                        else if (forest <= 0.16f && hills <= 0.35f) sq *= 1.14f;
                    }
                    else if (sl.unitType == UnitType.Archers && hills >= 0.48f) sq *= 1.12f;
                    else if (sl.unitType == UnitType.Infantry && forest >= 0.36f) sq *= 1.05f;

                    total += sq * (0.25f + 0.75f * ratio);
                }
            }
            return Mathf.Max(40f, total);
        }

        private static float EstimateSkillBonus(SkillTreeStore skills)
        {
            if (skills == null) return 0f;
            float aura = (skills.GetAuraStrengthMultiplier() - 1f) * 0.65f;
            float disc = (1f - skills.GetOrgDamageMultiplier()) * 0.35f;
            float tac = (skills.HasCustomPathDrawing ? 0.03f : 0f) + skills.GetMaxSplitGeneration() * 0.03f;
            float vis = (skills.GetVisionRangeMultiplier() - 1f) * 0.08f;
            return Mathf.Clamp(aura + disc + tac + vis, 0f, 0.40f);
        }

        private static int CountSurviving(List<float> ratios)
        {
            if (ratios == null) return 0;
            int count = 0;
            for (int i = 0; i < ratios.Count; i++)
                if (ratios[i] > 0.02f) count++;
            return count;
        }

        private static string GetEncounterKindLabel(EncounterKind kind)
        {
            switch (kind)
            {
                case EncounterKind.SiegeAssault: return "SIEGE ASSAULT";
                case EncounterKind.ClanDuel: return "CLAN DUEL";
                default: return "FIELD BATTLE";
            }
        }

        private static void ClearChildren(Transform parent)
        {
            if (parent == null) return;
            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                Destroy(parent.GetChild(i).gameObject);
            }
        }
    }
}
