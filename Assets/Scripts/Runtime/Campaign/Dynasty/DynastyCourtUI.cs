using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace WarGame.Campaign
{
    /// <summary>
    /// Bloodlines-styled modal for Dynasty, Family Tree, Relationships, Marriages, Royal Balls,
    /// Intrigue/Secrets, and Court Drama Log. Split across partial tab files.
    /// </summary>
    public partial class DynastyCourtUI : MonoBehaviour
    {
        public bool IsOpen => _modalRoot != null && _modalRoot.activeSelf;

        private CampaignManager _manager;
        private BloodlinesUITheme _theme;
        private Sprite _white;
        private Font _displayFont;
        private Font _bodyFont;

        private GameObject _modalRoot;
        private RectTransform _contentArea;
        private RectTransform _inspectorBody;
        private Text _headerSubText;
        private Text _statusBannerText;
        private readonly StyledButton[] _tabButtons = new StyledButton[10];
        private readonly GameObject[] _tabUnlockDots = new GameObject[10];
        private Dictionary<ProgressiveTabId, TabUnlockStatus> _tabUnlocks;

        private DynastyTab _activeTab = DynastyTab.FamilyTree;
        private int _selectedCharId = -1;
        private int _focusedHouseLordId = -1;
        private string _courtFilter = "All";
        private string _dramaFilter = "All";
        private int _proposalCharAId = -1;
        private int _proposalCharBId = -1;
        private float _proposalDowry = 150f;
        private bool _proposalIsBetrothal;
        private PlotKind _composePlotKind = PlotKind.Slander;
        private int _composePlotTargetId = -1;
        private TrainingTrack _selectedTrainingTrack = TrainingTrack.Martial;
        private int _selectedBallThemeIndex;
        private int _educationSubMode;
        private int _selectedUniversityId = -1;
        private int _universitySubTab;
        private string _lastFeedback = string.Empty;

        private static readonly string[] TabTitles =
        {
            "Family Tree",
            "Court & Bonds",
            "Marriages & Ball",
            "Intrigue & Secrets",
            "Drama Log",
            "Education",
            "Careers",
            "Manor & Council",
            "Prisoners & Hostages",
            "Courtship & Jousts"
        };

        private static readonly Color ColGreen = new Color(0.42f, 0.84f, 0.48f, 1f);
        private static readonly Color ColGold = new Color(0.92f, 0.76f, 0.34f, 1f);
        private static readonly Color ColRed = new Color(0.90f, 0.30f, 0.25f, 1f);
        private static readonly Color ColPink = new Color(0.92f, 0.46f, 0.64f, 1f);
        private static readonly Color ColBlue = new Color(0.46f, 0.72f, 0.94f, 1f);
        private static readonly Color ColPurple = new Color(0.72f, 0.48f, 0.90f, 1f);

        private void OnEnable()
        {
            GameSettingsStore.OnSettingsChanged += HandleSettingsChanged;
        }

        private void OnDisable()
        {
            GameSettingsStore.OnSettingsChanged -= HandleSettingsChanged;
        }

        private void HandleSettingsChanged(GameSettingsData _)
        {
            if (IsOpen) RefreshNow();
        }

        public void Initialize(Transform canvasRoot, BloodlinesUITheme theme, CampaignManager manager)
        {
            _manager = manager;
            _theme = theme;
            _white = ProceduralArt.GetWhitePixel();
            _displayFont = theme != null && theme.displayFont != null ? theme.displayFont : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _bodyFont = theme != null && theme.bodyFont != null ? theme.bodyFont : _displayFont;

            BuildFrame(canvasRoot);
            _modalRoot.SetActive(false);
        }

        public void Open(int tabIndex = 0)
        {
            if (_manager == null || _manager.State == null) return;
            DynastySystem.EnsureInitialized(_manager.State);

            int clamped = Mathf.Clamp(tabIndex, 0, TabTitles.Length - 1);
            DynastyTab target = (DynastyTab)clamped;
            RefreshTabUnlockCache(_manager.State);
            if (!IsTopLevelTabUnlocked(target, out string lockedTip))
            {
                _lastFeedback = lockedTip;
                target = DynastyTab.FamilyTree;
            }
            _activeTab = target;
            MarkTabSeenIfApplicable(_manager.State, target);

            if (_focusedHouseLordId <= 0)
                _focusedHouseLordId = _manager.State.playerLordId;
            if (_selectedCharId <= 0)
            {
                DynastyCharacter head = _manager.State.dynasty.GetHouseHead(_focusedHouseLordId);
                if (head != null) _selectedCharId = head.charId;
            }
            if (_proposalCharAId <= 0)
            {
                DynastyCharacter pHead = _manager.State.dynasty.GetHouseHead(_manager.State.playerLordId);
                if (pHead != null) _proposalCharAId = pHead.charId;
            }

            _modalRoot.SetActive(true);
            RefreshNow();
        }

        public void OpenUniversitiesPanel(int focusUniId = -1)
        {
            if (_manager != null && _manager.State != null)
            {
                RefreshTabUnlockCache(_manager.State);
                if (IsProgressiveTabUnlocked(ProgressiveTabId.Universities))
                {
                    _educationSubMode = 1;
                    CampaignAlertEvaluator.MarkTabSeenUnlocked(_manager.State, ProgressiveTabId.Universities);
                }
                else
                {
                    _educationSubMode = 0;
                    _lastFeedback = CampaignAlertEvaluator.TooltipUniversities;
                }
            }
            else
            {
                _educationSubMode = 1;
            }
            if (focusUniId > 0) _selectedUniversityId = focusUniId;
            Open((int)DynastyTab.Education);
        }

        public void Close()
        {
            if (_modalRoot != null)
                _modalRoot.SetActive(false);
            UIHoverTooltipTrigger.HideSharedTooltip();
        }

        public void RefreshNow()
        {
            if (!IsOpen || _manager == null || _manager.State == null) return;
            CampaignState state = _manager.State;
            DynastySystem.EnsureInitialized(state);
            RefreshTabUnlockCache(state);

            LordState player = state.GetPlayerLord();
            DynastyCharacter pHead = player != null ? state.dynasty.GetHouseHead(player.id) : null;
            int spouseLordId = player != null ? DynastySystem.GetSpouseLordId(state, player.id) : -1;
            LordState spLord = spouseLordId > 0 ? state.GetLord(spouseLordId) : null;
            string spStr = spLord != null ? $"  •  Spouse Realm: {spLord.houseName}" : "";
            string regTag = CaptivitySystem.IsPlayerImprisoned(state) ? "  •  <color=#F05A4A>IMPRISONED (REGENCY)</color>" : "";
            _headerSubText.text =
                $"{(pHead != null ? pHead.FullName : "Dynasty")}  •  {state.dynasty.characters.Count} Nobles  •  " +
                $"{state.dynasty.secrets.Count} Secrets  •  {state.GetDateString()}{spStr}{regTag}";

            _statusBannerText.text = string.IsNullOrEmpty(_lastFeedback)
                ? "Select any noble to inspect traits, bonds, and court actions."
                : _lastFeedback;

            ApplyProgressiveTabVisuals();

            ClearChildren(_contentArea);
            switch (_activeTab)
            {
                case DynastyTab.FamilyTree: BuildFamilyTreeTab(state, _contentArea); break;
                case DynastyTab.CourtBonds: BuildCourtBondsTab(state, _contentArea); break;
                case DynastyTab.MarriagesAndBall: BuildMarriagesAndBallTab(state, _contentArea); break;
                case DynastyTab.Intrigue: BuildIntrigueTab(state, _contentArea); break;
                case DynastyTab.DramaLog: BuildDramaLogTab(state, _contentArea); break;
                case DynastyTab.Education: BuildEducationTab(state, _contentArea); break;
                case DynastyTab.Careers: BuildCareersTab(state, _contentArea); break;
                case DynastyTab.ManorAndCouncil: BuildManorAndCouncilTab(state, _contentArea); break;
                case DynastyTab.PrisonersAndHostages: BuildPrisonersTab(state, _contentArea); break;
                case DynastyTab.CourtshipAndTournaments: BuildCourtshipAndTournamentsTab(state, _contentArea); break;
            }

            RebuildInspectorDrawer(state);
        }

        private void RefreshTabUnlockCache(CampaignState state)
        {
            _tabUnlocks = CampaignAlertEvaluator.EvaluateTabUnlocks(state, GameSettingsStore.Current.unlockAllTabsFromDayOne);
        }

        private bool IsProgressiveTabUnlocked(ProgressiveTabId tabId)
        {
            if (_tabUnlocks == null) return true;
            return _tabUnlocks.TryGetValue(tabId, out TabUnlockStatus st) ? st.isUnlocked : true;
        }

        private bool IsProgressiveTabNewlyUnlocked(ProgressiveTabId tabId)
        {
            if (_tabUnlocks == null) return false;
            return _tabUnlocks.TryGetValue(tabId, out TabUnlockStatus st) && st.isNewlyUnlocked;
        }

        private bool IsTopLevelTabUnlocked(DynastyTab tab, out string lockedTooltip)
        {
            lockedTooltip = string.Empty;
            if (tab == DynastyTab.ManorAndCouncil)
            {
                if (!IsProgressiveTabUnlocked(ProgressiveTabId.ManorAndCouncil))
                {
                    lockedTooltip = CampaignAlertEvaluator.TooltipManorCouncil;
                    return false;
                }
            }
            else if (tab == DynastyTab.PrisonersAndHostages)
            {
                if (!IsProgressiveTabUnlocked(ProgressiveTabId.PrisonersAndHostages))
                {
                    lockedTooltip = CampaignAlertEvaluator.TooltipPrisoners;
                    return false;
                }
            }
            return true;
        }

        private void MarkTabSeenIfApplicable(CampaignState state, DynastyTab tab)
        {
            if (tab == DynastyTab.ManorAndCouncil && IsProgressiveTabUnlocked(ProgressiveTabId.ManorAndCouncil))
                CampaignAlertEvaluator.MarkTabSeenUnlocked(state, ProgressiveTabId.ManorAndCouncil);
            else if (tab == DynastyTab.PrisonersAndHostages && IsProgressiveTabUnlocked(ProgressiveTabId.PrisonersAndHostages))
                CampaignAlertEvaluator.MarkTabSeenUnlocked(state, ProgressiveTabId.PrisonersAndHostages);
        }

        private void ApplyProgressiveTabVisuals()
        {
            for (int i = 0; i < _tabButtons.Length; i++)
            {
                DynastyTab tab = (DynastyTab)i;
                bool unlocked = IsTopLevelTabUnlocked(tab, out string lockedTip);
                BloodlinesUIHelper.SetButtonActiveStyle(_tabButtons[i], _white, unlocked && i == (int)_activeTab);

                if (_tabButtons[i].image != null)
                    _tabButtons[i].image.color = unlocked ? Color.white : new Color(0.55f, 0.55f, 0.55f, 0.48f);
                if (_tabButtons[i].label != null)
                    _tabButtons[i].label.color = unlocked ? BloodlinesUIHelper.MainWhite : new Color(0.55f, 0.55f, 0.55f, 0.72f);

                if (_tabButtons[i].button != null)
                    UIHoverTooltipTrigger.Attach(_tabButtons[i].button.gameObject, unlocked ? string.Empty : lockedTip);

                bool showDot = false;
                if (tab == DynastyTab.ManorAndCouncil)
                    showDot = IsProgressiveTabNewlyUnlocked(ProgressiveTabId.ManorAndCouncil);
                else if (tab == DynastyTab.PrisonersAndHostages)
                    showDot = IsProgressiveTabNewlyUnlocked(ProgressiveTabId.PrisonersAndHostages);
                else if (tab == DynastyTab.Intrigue)
                    showDot = IsProgressiveTabNewlyUnlocked(ProgressiveTabId.SpyNetworks);
                else if (tab == DynastyTab.Education)
                    showDot = IsProgressiveTabNewlyUnlocked(ProgressiveTabId.Universities);

                if (_tabUnlockDots[i] != null)
                    _tabUnlockDots[i].SetActive(showDot);
            }
        }

        private void BuildFrame(Transform canvasRoot)
        {
            _modalRoot = new GameObject("DynastyCourtModalRoot");
            _modalRoot.transform.SetParent(canvasRoot, false);
            RectTransform full = _modalRoot.AddComponent<RectTransform>();
            full.anchorMin = Vector2.zero;
            full.anchorMax = Vector2.one;
            full.offsetMin = Vector2.zero;
            full.offsetMax = Vector2.zero;

            Image dim = _modalRoot.AddComponent<Image>();
            dim.sprite = _white;
            dim.color = new Color(0.02f, 0.02f, 0.02f, 0.72f);

            RectTransform card = BloodlinesUIHelper.CreatePanel(_modalRoot.transform, "DynastyCard", _theme, _white,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(-600f, -350f), new Vector2(600f, 350f), useMainMenuFrame: true, redOutline: true);

            BloodlinesUIHelper.CreateText(card, "Title", "Dynasty & Court", 34, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.RedHover,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(26f, -62f), new Vector2(-200f, -10f),
                _displayFont, FontStyle.Normal);

            _headerSubText = BloodlinesUIHelper.CreateText(card, "Subtitle", "", 13, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(28f, -84f), new Vector2(-80f, -58f),
                _bodyFont, FontStyle.Bold);

            BloodlinesUIHelper.CreateCloseButton(card, _theme, _white, Close);

            // 10 Tab Buttons arranged in 2 balanced rows of 5 so labels never clip at 1280x720
            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            const int tabsPerRow = 5;
            const float startX = 22f;
            const float tabGapX = 6f;
            const float tabW = 226f;
            const float tabH = 30f;
            const float rowGapY = 4f;
            const float firstRowTopY = -88f;
            for (int i = 0; i < TabTitles.Length; i++)
            {
                int idx = i;
                int row = i / tabsPerRow;
                int col = i % tabsPerRow;
                float x0 = startX + col * (tabW + tabGapX);
                float yTop = firstRowTopY - row * (tabH + rowGapY);
                float yBot = yTop - tabH;
                _tabButtons[i] = BloodlinesUIHelper.CreateButton(card, $"Tab_{i}", TabTitles[i], 12, _bodyFont,
                    b1, _white, i == 0,
                    new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(x0, yBot),
                    new Vector2(x0 + tabW, yTop),
                    () =>
                    {
                        DynastyTab targetTab = (DynastyTab)idx;
                        if (_manager != null && _manager.State != null)
                        {
                            RefreshTabUnlockCache(_manager.State);
                            if (!IsTopLevelTabUnlocked(targetTab, out string lockedTip))
                            {
                                _lastFeedback = lockedTip;
                                _statusBannerText.text = lockedTip;
                                return;
                            }
                            MarkTabSeenIfApplicable(_manager.State, targetTab);
                        }
                        _activeTab = targetTab;
                        RefreshNow();
                    });

                // Subtle first-unlock gold indicator dot
                GameObject dotGo = new GameObject("UnlockDot");
                dotGo.transform.SetParent(_tabButtons[i].button.transform, false);
                RectTransform dRt = dotGo.AddComponent<RectTransform>();
                dRt.anchorMin = new Vector2(1f, 1f);
                dRt.anchorMax = new Vector2(1f, 1f);
                dRt.offsetMin = new Vector2(-14f, -14f);
                dRt.offsetMax = new Vector2(-6f, -6f);
                Image dImg = dotGo.AddComponent<Image>();
                dImg.sprite = _white;
                dImg.color = ColGold;
                dImg.raycastTarget = false;
                dotGo.SetActive(false);
                _tabUnlockDots[i] = dotGo;
            }

            // Main Left Content Area
            GameObject mainGo = new GameObject("MainTabArea");
            mainGo.transform.SetParent(card, false);
            _contentArea = mainGo.AddComponent<RectTransform>();
            _contentArea.anchorMin = new Vector2(0f, 0f);
            _contentArea.anchorMax = new Vector2(1f, 1f);
            _contentArea.offsetMin = new Vector2(22f, 46f);
            _contentArea.offsetMax = new Vector2(-334f, -162f);

            // Right Selected Character Inspector Drawer
            RectTransform insp = BloodlinesUIHelper.CreatePanel(card, "CharInspectorDrawer", _theme, _white,
                new Vector2(1f, 0f), new Vector2(1f, 1f),
                new Vector2(-324f, 46f), new Vector2(-22f, -162f), useMainMenuFrame: false, redOutline: true);

            BloodlinesUIHelper.CreateNoticeHeader(insp, "InspHdr", "Noble Inspector", _theme, _white, _displayFont,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(8f, -38f), new Vector2(-8f, -6f), 19);

            BloodlinesUIHelper.CreateScrollView(insp, "InspScroll", 6f,
                new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(10f, 8f), new Vector2(-10f, -44f),
                out _inspectorBody);

            // Footer feedback banner
            GameObject footGo = new GameObject("StatusBanner");
            footGo.transform.SetParent(card, false);
            RectTransform fRt = footGo.AddComponent<RectTransform>();
            fRt.anchorMin = new Vector2(0f, 0f);
            fRt.anchorMax = new Vector2(1f, 0f);
            fRt.offsetMin = new Vector2(22f, 10f);
            fRt.offsetMax = new Vector2(-22f, 38f);
            Image fImg = footGo.AddComponent<Image>();
            fImg.sprite = _white;
            fImg.color = new Color(0.10f, 0.08f, 0.08f, 0.90f);

            _statusBannerText = BloodlinesUIHelper.CreateText(fRt, "Text", "", 13, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.MainWhite, Vector2.zero, Vector2.one, new Vector2(12f, 0f), new Vector2(-12f, 0f),
                _bodyFont, FontStyle.Normal);
        }

        private void RebuildInspectorDrawer(CampaignState state)
        {
            ClearChildren(_inspectorBody);
            DynastyCharacter c = state.dynasty.GetCharacter(_selectedCharId);
            if (c == null)
            {
                AddInspectorLine("No noble selected.", BloodlinesUIHelper.MutedGrey, 13, 24f);
                return;
            }

            Color banner = ParseColor(c.bannerColorHex, BloodlinesUIHelper.MainRed);
            RectTransform strip = CreateBox(_inspectorBody, "BannerStrip", 6f, banner);
            LayoutElement stripLe = strip.gameObject.AddComponent<LayoutElement>();
            stripLe.preferredHeight = 6f;

            string lifeTag = c.isAlive ? $"Age {c.age}" : $"Deceased ({c.deathYear} AE)";
            string status = c.lordId > 0 ? "House Head" : (c.isHeir ? "Heir" : (c.isBastard ? "Bastard" : (c.isLegitimized ? "Legitimized" : "Noble")));
            AddInspectorLine($"<b>{c.FullName}</b>", ColGold, 16, 26f);
            AddInspectorLine($"{c.gender}  •  {lifeTag}  •  <color=#8CD97A>{status}</color>", BloodlinesUIHelper.MainWhite, 12, 20f);

            KingdomState k = state.GetKingdom(c.kingdomId);
            AddInspectorLine($"<b>Realm:</b> {k?.name ?? "Independent"}  •  <b>Rank:</b> {c.nobleRank}", BloodlinesUIHelper.MainWhite, 12, 20f);
            AddInspectorLine($"<b>Beauty:</b> {c.beauty:0}  •  <b>Edu:</b> {c.education:0} ({UniversityCatalog.GetDegreeLabel(c.degree)})", ColGold, 11, 20f);
            AddInspectorLine($"<b>Renown:</b> {c.renown:0.#}  •  <b>Fertility:</b> {Mathf.RoundToInt(c.fertility * 100f)}%", BloodlinesUIHelper.MainWhite, 11, 20f);
            AddInspectorLine($"<b>Stats:</b> M:{c.martial} S:{c.stewardship} D:{c.diplomacy} I:{c.intrigue} V:{c.valor}", ColGreen, 11, 20f);
            if (c.career != ChildCareer.None)
                AddInspectorLine($"<b>Career:</b> {c.career} (XP {c.careerXp:0})", ColPurple, 11, 20f);
            if (c.isWounded)
                AddInspectorLine($"<color=#F05A4A><b>Wounded</b> until day {c.woundedUntilDay}</color>", ColRed, 11, 18f);

            PregnancyRecord activePreg = PregnancyEngine.GetActivePregnancy(state, c.charId);
            if (activePreg != null && (activePreg.revealed || c.lordId == state.playerLordId || c.spouseCharId == state.dynasty.GetHouseHead(state.playerLordId)?.charId))
            {
                int left = Mathf.Max(0, activePreg.gestationDays - activePreg.daysElapsed);
                string stage = activePreg.status == PregnancyStatus.LateTrimester ? "Late Trimester (Confinement)" : (activePreg.revealed ? "Expecting" : "Early Pregnancy");
                AddInspectorLine($"<color=#EB75A3><b>{stage}</b> (~{left}d left)</color>", ColPink, 11, 20f);
            }

            AddInspectorLine($"<b>Traits:</b> {BondAndTraitEngine.GetTraitSummary(c)}", ColBlue, 12, 34f);

            DynastyCharacter playerHead = state.dynasty.GetHouseHead(state.playerLordId);
            if (playerHead != null && playerHead.charId != c.charId)
            {
                CharacterBond bond = state.dynasty.FindBond(playerHead.charId, c.charId);
                string tags = (bond?.bondTypes != null && bond.bondTypes.Count > 0)
                    ? string.Join(", ", bond.bondTypes) : "Acquaintance";
                AddInspectorLine($"<b>Bond:</b> {tags}", ColGold, 12, 22f);
                AddBondAxisBar(_inspectorBody, "Affection", bond?.affection ?? 0, ColPink);
                AddBondAxisBar(_inspectorBody, "Trust", bond?.trust ?? 0, ColGreen);
                AddBondAxisBar(_inspectorBody, "Respect", bond?.respect ?? 0, ColBlue);
                AddBondAxisBar(_inspectorBody, "Fear", bond?.fear ?? 0, ColPurple);
                AddBondAxisBar(_inspectorBody, "Rivalry", bond?.rivalry ?? 0, ColRed);

                if (c.isAlive)
                {
                    BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
                    BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;
                    bool isPlayerChild = (playerHead.childCharIds != null && playerHead.childCharIds.Contains(c.charId))
                                         || c.originHouseLordId == state.playerLordId;
                    if (isPlayerChild && !c.isHeir)
                    {
                        AddInspectorButton("Designate Heir", b3, () =>
                        {
                            LifecycleAndSuccessionEngine.DesignateHeir(state, state.playerLordId, c.charId, out string msg);
                            SetFeedback(msg);
                        });
                    }
                    if (c.isCouncilMember && c.councilHouseLordId == state.playerLordId)
                    {
                        AddInspectorButton("Remove from Council", b3, () =>
                        {
                            HouseCouncilAndManorEngine.DismissCouncilMember(state, state.playerLordId, c.charId);
                            SetFeedback($"Dismissed {c.FullName} from your House Council.");
                        });
                    }
                    else if (HouseCouncilAndManorEngine.CanSitOnCouncil(state, state.playerLordId, c, out _))
                    {
                        AddInspectorButton("Appoint to Council", b3, () =>
                        {
                            bool ok = HouseCouncilAndManorEngine.AppointFamilyToCouncil(state, state.playerLordId, c.charId, out string msg);
                            SetFeedback(ok ? $"Appointed {c.FullName} to your House Council." : msg);
                        });
                    }
                    bool isSpouseOrLover = (playerHead.spouseCharId == c.charId) || (bond != null && bond.HasBond(BondType.Lover));
                    if (isSpouseOrLover)
                    {
                        AddInspectorButton("Spend Time / Try for Child", b3, () =>
                        {
                            PregnancyEngine.TrySpendTimeForChild(state, state.playerLordId, c.charId, _manager.Sim?.Rng, out _, out string msg);
                            SetFeedback(msg);
                        });
                    }
                    AddInspectorButton("Court / Woo (Cooldown)", b1, () =>
                    {
                        SkillTreeStore skills = BattleManager.Instance != null ? BattleManager.Instance.Skills : null;
                        MarriageAndDivorceEngine.CourtOrWoo(state, playerHead.charId, c.charId, _manager.Sim?.Rng, skills, out string msg);
                        SetFeedback(msg);
                    });
                    AddInspectorButton("Flirt", b1, () => RunQuickCourtAction(c.charId, "Flirt"));
                    AddInspectorButton("Befriend", b1, () => RunQuickCourtAction(c.charId, "Befriend"));
                    AddInspectorButton("Insult", b1, () => RunQuickCourtAction(c.charId, "Insult"));
                    AddInspectorButton("Arrange Marriage", b1, () =>
                    {
                        _proposalCharAId = playerHead.charId;
                        _proposalCharBId = c.charId;
                        _activeTab = DynastyTab.MarriagesAndBall;
                        RefreshNow();
                    });
                    if (c.originHouseLordId > 0)
                    {
                        AddInspectorButton("View Family Tree", b1, () =>
                        {
                            _focusedHouseLordId = c.originHouseLordId;
                            _activeTab = DynastyTab.FamilyTree;
                            RefreshNow();
                        });
                    }
                }
            }
        }

        private void RunQuickCourtAction(int targetCharId, string action)
        {
            CampaignState state = _manager?.State;
            if (state == null) return;
            SkillTreeStore skills = BattleManager.Instance != null ? BattleManager.Instance.Skills : null;
            BondAndTraitEngine.PerformQuickAction(state, state.playerLordId, targetCharId, action,
                _manager.Sim?.Rng, skills, out string msg);
            SetFeedback(msg);
        }

        private void SetFeedback(string msg)
        {
            _lastFeedback = msg ?? string.Empty;
            _manager?.NotifyStateChanged(string.IsNullOrEmpty(msg) ? null : msg);
            if (IsOpen) RefreshNow();
        }

        private void AddInspectorLine(string text, Color col, int fontSize, float height)
        {
            Text t = BloodlinesUIHelper.CreateText(_inspectorBody, "Line", text, fontSize, TextAnchor.MiddleLeft,
                col, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, _bodyFont, FontStyle.Normal);
            LayoutElement le = t.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = height;
        }

        private void AddInspectorButton(string label, BloodlinesButtonSprites set, UnityEngine.Events.UnityAction onClick)
        {
            StyledButton sb = BloodlinesUIHelper.CreateButton(_inspectorBody, $"Btn_{label}", label, 13, _bodyFont,
                set, _white, false, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, onClick);
            LayoutElement le = sb.button.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = 30f;
        }

        private void AddBondAxisBar(Transform parent, string label, int value, Color tint)
        {
            RectTransform row = CreateBox(parent, $"Axis_{label}", 22f, new Color(0.08f, 0.07f, 0.07f, 0.85f));
            BloodlinesUIHelper.CreateText(row, "Lbl", $"{label}: {value:+0;-0;0}", 11, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.MainWhite, new Vector2(0f, 0f), new Vector2(0.45f, 1f),
                new Vector2(6f, 0f), Vector2.zero, _bodyFont, FontStyle.Normal);

            float norm = Mathf.Clamp01((value + 100f) / 200f);
            Image fill = BloodlinesUIHelper.CreateProgressBar(row, "Bar", _theme, _white,
                new Vector2(0.46f, 0.22f), new Vector2(0.97f, 0.78f), Vector2.zero, Vector2.zero, false, tint);
            fill.fillAmount = norm;
        }

        private RectTransform CreateBox(Transform parent, string name, float height, Color bgColor)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            Image img = go.AddComponent<Image>();
            img.sprite = _white;
            img.color = bgColor;
            if (height > 0f)
            {
                LayoutElement le = go.AddComponent<LayoutElement>();
                le.minHeight = height;
                le.preferredHeight = height;
            }
            return rt;
        }

        private static void ClearChildren(Transform t)
        {
            if (t == null) return;
            for (int i = t.childCount - 1; i >= 0; i--)
                Destroy(t.GetChild(i).gameObject);
        }

        private static Color ParseColor(string hex, Color fallback)
        {
            if (!string.IsNullOrEmpty(hex) && ColorUtility.TryParseHtmlString(hex, out Color c))
                return c;
            return fallback;
        }
    }
}
