using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace WarGame.Campaign
{
    /// <summary>
    /// Standalone Bloodlines uGUI modal for the Best-of-3 Pass-of-Arms tournament mini-game.
    /// Features Poise, Momentum (0-3), Crowd Favor, Opponent Telegraph, Stance &amp; Effort selectors,
    /// animated single-click timing bar over a stat-scaled green sweet spot (faster in Nomadic Steppe Games),
    /// Imperial Tactics/Oratory pass variant, and optional Auto-Resolve Bout.
    /// </summary>
    public class TournamentMiniGameUI : MonoBehaviour
    {
        public bool IsOpen => _modalRoot != null && _modalRoot.activeSelf;

        private CampaignManager _manager;
        private BloodlinesUITheme _theme;
        private Sprite _white;
        private Font _displayFont;
        private Font _bodyFont;

        private GameObject _modalRoot;
        private Text _titleText;
        private Text _subtitleText;
        private Text _telegraphText;
        private Text _playerStatsText;
        private Text _aiStatsText;
        private Image _playerPoiseFill;
        private Image _aiPoiseFill;
        private Image _crowdFavorFill;
        private Text _summaryText;

        private RectTransform _timingTrack;
        private RectTransform _sweetSpotRt;
        private RectTransform _needleRt;
        private StyledButton _strikeBtn;
        private StyledButton _autoResolveBtn;
        private StyledButton _dedicateBtn;
        private readonly StyledButton[] _stanceBtns = new StyledButton[3];
        private readonly StyledButton[] _effortBtns = new StyledButton[3];

        private int _tournamentId = -1;
        private PassOfArmsSession _session;
        private PassStance _selectedStance = PassStance.Charge;
        private PassEffort _selectedEffort = PassEffort.Measured;
        private float _needlePhase;
        private float _needlePos = 0.5f;
        private bool _needleActive;

        public void Initialize(Transform canvasRoot, BloodlinesUITheme theme, CampaignManager manager)
        {
            _manager = manager;
            _theme = theme;
            _white = ProceduralArt.GetWhitePixel();
            _displayFont = theme != null && theme.displayFont != null ? theme.displayFont : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _bodyFont = theme != null && theme.bodyFont != null ? theme.bodyFont : _displayFont;
            BuildUI(canvasRoot);
            Close();
        }

        public void OpenForTournament(int tournamentId)
        {
            if (_manager?.State == null) return;
            _tournamentId = tournamentId;
            _session = TournamentEngine.StartOrGetActiveBoutSession(_manager.State, tournamentId, _manager.Sim?.Rng);
            if (_session == null)
            {
                _manager.NotifyStateChanged("No active Pass-of-Arms bout available.");
                return;
            }
            _selectedStance = PassStance.Charge;
            _selectedEffort = PassEffort.Measured;
            _needlePhase = 0f;
            _needleActive = !_session.isComplete;
            _modalRoot.SetActive(true);
            _modalRoot.transform.SetAsLastSibling();
            RefreshUI();
        }

        public void Close()
        {
            _needleActive = false;
            if (_modalRoot != null) _modalRoot.SetActive(false);
        }

        private void Update()
        {
            if (!IsOpen || _session == null || _session.isComplete || !_needleActive) return;
            _needlePhase += Time.unscaledDeltaTime * _session.needleSpeed * 1.35f;
            _needlePos = Mathf.PingPong(_needlePhase, 1f);
            if (_needleRt != null)
            {
                _needleRt.anchorMin = new Vector2(_needlePos, 0f);
                _needleRt.anchorMax = new Vector2(_needlePos, 1f);
                _needleRt.offsetMin = new Vector2(-3f, -4f);
                _needleRt.offsetMax = new Vector2(3f, 4f);
            }
            if (!CampaignInputGuard.IsTypingInInputField() && Input.GetKeyDown(KeyCode.Space))
                SubmitCurrentPass();
        }

        private void SubmitCurrentPass()
        {
            if (_session == null || _session.isComplete || _manager?.State == null) return;
            PassResolutionResult res = TournamentEngine.SubmitActiveBoutPass(
                _manager.State, _tournamentId, _selectedStance, _selectedEffort, _needlePos,
                _manager.Sim?.Rng, out bool boutDone, out bool tourneyDone);
            if (res != null)
            {
                _summaryText.text = res.narrative;
                _needleActive = !boutDone;
                if (boutDone)
                {
                    TournamentState t = TournamentEngine.GetTournamentById(_manager.State, _tournamentId);
                    string extra = tourneyDone
                        ? (t != null && t.championCharId == t.enteredCharId
                            ? $"\n<color=#E8C257>CHAMPION! Prize +{t.prizePoolGold:0}u" + (t.merchantSponsorBonusGold > 0f ? $" + {t.merchantSponsorBonusGold:0}u Sponsor Bonus!" : "!") + "</color>"
                            : $"\n<color=#F05A4A>Eliminated from {t?.title}.</color>")
                        : "\n<color=#78D872>Bout won! Close to enter the next round.</color>";
                    _summaryText.text += extra;
                }
                _manager.NotifyStateChanged();
            }
            RefreshUI();
        }

        private void OnAutoResolveBout()
        {
            if (_manager?.State == null) return;
            TournamentEngine.AutoResolveNextPlayerBout(_manager.State, _tournamentId, _manager.Sim?.Rng, out PassOfArmsSession completed, out bool tourneyDone);
            if (completed != null) _session = completed;
            _needleActive = false;
            TournamentState t = TournamentEngine.GetTournamentById(_manager.State, _tournamentId);
            _summaryText.text = completed != null ? completed.lastPassSummary : "Bout auto-resolved.";
            if (tourneyDone && t != null)
                _summaryText.text += t.championCharId == t.enteredCharId ? $"\n<color=#E8C257>CHAMPION! +{t.prizePoolGold:0}u!</color>" : "\n<color=#F05A4A>Eliminated.</color>";
            _manager.NotifyStateChanged();
            RefreshUI();
        }

        private void RefreshUI()
        {
            TournamentState t = _manager?.State != null ? TournamentEngine.GetTournamentById(_manager.State, _tournamentId) : null;
            if (_session == null) return;

            string passTag = _session.currentPassKind == PassKind.TacticsOratory ? "Tactics / Oratory Pass" : "Combat Pass";
            _titleText.text = t != null ? t.title : "Pass-of-Arms";
            _subtitleText.text = $"{TournamentEngine.GetFlavorLabel(_session.flavor)}  •  Pass {_session.passNumber}/3 ({passTag})  •  Score {_session.playerPassWins}–{_session.aiPassWins}";
            _telegraphText.text = _session.isComplete
                ? (_session.winnerCharId == _session.playerCharId ? "VICTORY IN THE LISTS!" : "DEFEAT IN THE LISTS")
                : _session.telegraphText;

            _playerStatsText.text = $"<b>{_session.playerName}</b>  Poise {_session.playerPoise:0}/{_session.playerMaxPoise:0}  •  Momentum {_session.playerMomentum}/3";
            _aiStatsText.text = $"<b>{_session.aiName}</b>  Poise {_session.aiPoise:0}/{_session.aiMaxPoise:0}  •  Momentum {_session.aiMomentum}/3";
            _playerPoiseFill.fillAmount = Mathf.Clamp01(_session.playerPoise / Mathf.Max(1f, _session.playerMaxPoise));
            _aiPoiseFill.fillAmount = Mathf.Clamp01(_session.aiPoise / Mathf.Max(1f, _session.aiMaxPoise));
            _crowdFavorFill.fillAmount = Mathf.Clamp01(_session.playerCrowdFavor / 100f);

            // Sweet spot sizing
            float minX = Mathf.Clamp01(_session.sweetSpotCenter - _session.sweetSpotHalfWidth);
            float maxX = Mathf.Clamp01(_session.sweetSpotCenter + _session.sweetSpotHalfWidth);
            _sweetSpotRt.anchorMin = new Vector2(minX, 0.08f);
            _sweetSpotRt.anchorMax = new Vector2(maxX, 0.92f);
            _sweetSpotRt.offsetMin = Vector2.zero;
            _sweetSpotRt.offsetMax = Vector2.zero;

            for (int i = 0; i < 3; i++)
            {
                PassStance st = (PassStance)i;
                if (_stanceBtns[i].label != null) _stanceBtns[i].label.text = TournamentBoutEngine.GetStanceLabel(st, _session.currentPassKind);
                BloodlinesUIHelper.SetButtonActiveStyle(_stanceBtns[i], _white, _selectedStance == st);
                BloodlinesUIHelper.SetButtonActiveStyle(_effortBtns[i], _white, _selectedEffort == (PassEffort)i);
            }
            _effortBtns[1].button.interactable = !_session.isComplete && _session.playerMomentum >= 2;
            _strikeBtn.button.interactable = !_session.isComplete;
            _autoResolveBtn.button.interactable = !_session.isComplete;

            bool showDedicate = t != null && t.status == TournamentStatus.Completed && t.championCharId == t.enteredCharId && !t.victoryDedicated &&
                                CourtshipEngine.GetActiveCourtshipsForHouse(_manager.State, _manager.State.playerLordId).Count > 0;
            _dedicateBtn.button.gameObject.SetActive(showDedicate);
        }

        private void BuildUI(Transform canvasRoot)
        {
            _modalRoot = new GameObject("TournamentMiniGameModalRoot");
            _modalRoot.transform.SetParent(canvasRoot, false);
            RectTransform full = _modalRoot.AddComponent<RectTransform>();
            full.anchorMin = Vector2.zero; full.anchorMax = Vector2.one;
            full.offsetMin = Vector2.zero; full.offsetMax = Vector2.zero;
            Image dim = _modalRoot.AddComponent<Image>(); dim.sprite = _white; dim.color = new Color(0.02f, 0.02f, 0.02f, 0.80f);

            RectTransform card = BloodlinesUIHelper.CreatePanel(_modalRoot.transform, "TourneyCard", _theme, _white,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(-430f, -290f), new Vector2(430f, 290f), useMainMenuFrame: true, redOutline: true);

            _titleText = BloodlinesUIHelper.CreateText(card, "Title", "Pass-of-Arms", 32, TextAnchor.MiddleCenter,
                BloodlinesUIHelper.RedHover, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(20f, -54f), new Vector2(-20f, -8f), _displayFont, FontStyle.Normal);
            _subtitleText = BloodlinesUIHelper.CreateText(card, "Sub", "", 13, TextAnchor.MiddleCenter,
                BloodlinesUIHelper.GoldAccent, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(20f, -80f), new Vector2(-20f, -54f), _bodyFont, FontStyle.Bold);
            BloodlinesUIHelper.CreateCloseButton(card, _theme, _white, Close);

            // Poise bars
            _playerStatsText = BloodlinesUIHelper.CreateText(card, "PStats", "", 11, TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                new Vector2(0.04f, 1f), new Vector2(0.48f, 1f), new Vector2(0f, -112f), new Vector2(0f, -90f), _bodyFont, FontStyle.Normal);
            _playerPoiseFill = BloodlinesUIHelper.CreateProgressBar(card, "PPoise", _theme, _white,
                new Vector2(0.04f, 1f), new Vector2(0.48f, 1f), new Vector2(0f, -130f), new Vector2(0f, -114f), false, new Color(0.28f, 0.66f, 0.88f, 1f));

            _aiStatsText = BloodlinesUIHelper.CreateText(card, "AStats", "", 11, TextAnchor.MiddleRight, BloodlinesUIHelper.MainWhite,
                new Vector2(0.52f, 1f), new Vector2(0.96f, 1f), new Vector2(0f, -112f), new Vector2(0f, -90f), _bodyFont, FontStyle.Normal);
            _aiPoiseFill = BloodlinesUIHelper.CreateProgressBar(card, "APoise", _theme, _white,
                new Vector2(0.52f, 1f), new Vector2(0.96f, 1f), new Vector2(0f, -130f), new Vector2(0f, -114f), false, new Color(0.84f, 0.28f, 0.22f, 1f));

            BloodlinesUIHelper.CreateText(card, "CrowdLbl", "Crowd Favor", 10, TextAnchor.MiddleCenter, BloodlinesUIHelper.GoldAccent,
                new Vector2(0.25f, 1f), new Vector2(0.75f, 1f), new Vector2(0f, -152f), new Vector2(0f, -134f), _bodyFont, FontStyle.Bold);
            _crowdFavorFill = BloodlinesUIHelper.CreateProgressBar(card, "CrowdBar", _theme, _white,
                new Vector2(0.20f, 1f), new Vector2(0.80f, 1f), new Vector2(0f, -166f), new Vector2(0f, -152f), false, new Color(0.92f, 0.76f, 0.30f, 1f));

            // Telegraph box
            RectTransform telBox = BloodlinesUIHelper.CreatePanel(card, "TelegraphBox", _theme, _white,
                new Vector2(0.04f, 1f), new Vector2(0.96f, 1f), new Vector2(0f, -214f), new Vector2(0f, -176f), false);
            _telegraphText = BloodlinesUIHelper.CreateText(telBox, "TelText", "", 13, TextAnchor.MiddleCenter, BloodlinesUIHelper.GoldAccent,
                Vector2.zero, Vector2.one, new Vector2(10f, 0f), new Vector2(-10f, 0f), _bodyFont, FontStyle.Bold);

            // Stance & Effort selectors
            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;
            string[] effLabels = { "Measured (+1 Mom)", "Commit (2 Mom)", "Flourish (+Favor)" };
            for (int i = 0; i < 3; i++)
            {
                int idx = i;
                float x0 = 0.04f + i * 0.313f;
                float x1 = x0 + 0.295f;
                _stanceBtns[i] = BloodlinesUIHelper.CreateButton(card, $"Stance_{i}", ((PassStance)i).ToString(), 12, _bodyFont, b1, _white, i == 0,
                    new Vector2(x0, 1f), new Vector2(x1, 1f), new Vector2(0f, -258f), new Vector2(0f, -224f),
                    () => { _selectedStance = (PassStance)idx; RefreshUI(); });
                _effortBtns[i] = BloodlinesUIHelper.CreateButton(card, $"Effort_{i}", effLabels[i], 11, _bodyFont, b1, _white, i == 0,
                    new Vector2(x0, 1f), new Vector2(x1, 1f), new Vector2(0f, -298f), new Vector2(0f, -264f),
                    () => { _selectedEffort = (PassEffort)idx; RefreshUI(); });
            }

            // Timing Bar
            GameObject track = new GameObject("TimingTrack");
            track.transform.SetParent(card, false);
            _timingTrack = track.AddComponent<RectTransform>();
            _timingTrack.anchorMin = new Vector2(0.06f, 1f); _timingTrack.anchorMax = new Vector2(0.94f, 1f);
            _timingTrack.offsetMin = new Vector2(0f, -356f); _timingTrack.offsetMax = new Vector2(0f, -314f);
            Image tImg = track.AddComponent<Image>(); tImg.sprite = _white; tImg.color = new Color(0.18f, 0.14f, 0.14f, 0.96f);

            GameObject sweet = new GameObject("SweetSpot");
            sweet.transform.SetParent(_timingTrack, false);
            _sweetSpotRt = sweet.AddComponent<RectTransform>();
            Image swImg = sweet.AddComponent<Image>(); swImg.sprite = _white; swImg.color = new Color(0.28f, 0.78f, 0.36f, 0.85f);

            GameObject needle = new GameObject("Needle");
            needle.transform.SetParent(_timingTrack, false);
            _needleRt = needle.AddComponent<RectTransform>();
            Image nImg = needle.AddComponent<Image>(); nImg.sprite = _white; nImg.color = new Color(0.98f, 0.90f, 0.44f, 1f);

            _summaryText = BloodlinesUIHelper.CreateText(card, "Summary", "Choose Stance & Effort, then click STRIKE (or press Space)!", 12, TextAnchor.MiddleCenter,
                BloodlinesUIHelper.MainWhite, new Vector2(0.04f, 0f), new Vector2(0.96f, 0f), new Vector2(0f, 84f), new Vector2(0f, 180f), _bodyFont, FontStyle.Normal);

            _strikeBtn = BloodlinesUIHelper.CreateButton(card, "StrikeBtn", "STRIKE (Space)", 18, _displayFont, b3, _white, true,
                new Vector2(0.04f, 0f), new Vector2(0.46f, 0f), new Vector2(0f, 20f), new Vector2(0f, 70f), SubmitCurrentPass);
            _autoResolveBtn = BloodlinesUIHelper.CreateButton(card, "AutoBtn", "Auto-Resolve Bout", 14, _bodyFont, b1, _white, false,
                new Vector2(0.48f, 0f), new Vector2(0.75f, 0f), new Vector2(0f, 20f), new Vector2(0f, 70f), OnAutoResolveBout);
            _dedicateBtn = BloodlinesUIHelper.CreateButton(card, "DedicateBtn", "Dedicate Victory", 12, _bodyFont, b3, _white, true,
                new Vector2(0.77f, 0f), new Vector2(0.96f, 0f), new Vector2(0f, 20f), new Vector2(0f, 70f), () =>
                {
                    List<ActiveCourtshipRecord> courts = CourtshipEngine.GetActiveCourtshipsForHouse(_manager.State, _manager.State.playerLordId);
                    if (courts.Count > 0)
                    {
                        TournamentEngine.DedicateVictory(_manager.State, _tournamentId, courts[0].courtshipId, out _, out _, out string msg);
                        _summaryText.text = msg;
                        _manager.NotifyStateChanged(msg);
                        RefreshUI();
                    }
                });
            _dedicateBtn.button.gameObject.SetActive(false);
        }
    }
}
