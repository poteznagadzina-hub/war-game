using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace WarGame.Campaign
{
    /// <summary>
    /// Full-featured Bloodlines-styled Economy Ledger modal:
    /// Tab 0 = Markets (69 markets x 71 goods), Tab 1 = Arbitrage Finder,
    /// Tab 2 = Warehouse &amp; Trading (Buy/Sell/Transfer), Tab 3 = Active Caravans (Raid/Escort).
    /// </summary>
    public partial class EconomyLedgerUI : MonoBehaviour
    {
        public bool IsOpen { get; private set; }

        private CampaignManager _manager;
        private BloodlinesUITheme _theme;
        private Sprite _white;
        private Font _displayFont;
        private Font _bodyFont;

        private GameObject _rootObj;
        private RectTransform _contentRt;
        private ScrollRect _scrollRect;
        private Text _headerStatsText;
        private Text _feedbackText;

        private readonly List<StyledButton> _tabButtons = new List<StyledButton>(4);
        private int _activeTab;
        private int _selectedMarketId = -1;
        private int _selectedFiefId = -1;
        private int _categoryFilter = -1; // -1 = All
        private bool _onlyShortages;
        private bool _onlySurpluses;
        private float _tradeQty = 5f;
        private bool _tradeUseArmyCargo = true;

        private static readonly Color GoodGreen = new Color(0.42f, 0.85f, 0.48f, 1f);
        private static readonly Color WarnAmber = new Color(0.95f, 0.78f, 0.30f, 1f);
        private static readonly Color BadRed = new Color(0.92f, 0.34f, 0.28f, 1f);
        private static readonly string[] TabTitles = { "Markets", "Arbitrage", "Trade & Cargo", "Caravans" };

        public void Initialize(Transform canvasRoot, BloodlinesUITheme theme, CampaignManager manager)
        {
            _manager = manager;
            _theme = theme;
            _white = ProceduralArt.GetWhitePixel();
            _displayFont = theme != null && theme.displayFont != null ? theme.displayFont : ProceduralArt.GetGameFont();
            _bodyFont = theme != null && theme.bodyFont != null ? theme.bodyFont : ProceduralArt.GetGameFont();

            RectTransform panel = BloodlinesUIHelper.CreatePanel(canvasRoot, "EconomyLedgerPanel", _theme, _white,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(-560f, -365f), new Vector2(560f, 365f), useMainMenuFrame: false, redOutline: true);
            _rootObj = panel.gameObject;

            RectTransform hdr = BloodlinesUIHelper.CreateNoticeHeader(panel, "Header", "CONGIA ECONOMY LEDGER",
                _theme, _white, _displayFont, 22, new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(14f, -54f), new Vector2(-56f, -10f));
            hdr.anchorMin = new Vector2(0f, 1f);

            BloodlinesUIHelper.CreateCloseButton(panel, _theme, _white, Close);

            _headerStatsText = BloodlinesUIHelper.CreateText(panel, "HeaderStats", "", 14, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.GoldAccent, new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(20f, -82f), new Vector2(-20f, -56f), _bodyFont, FontStyle.Normal);

            // Tabs row
            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            _tabButtons.Clear();
            float tabW = 260f;
            for (int i = 0; i < TabTitles.Length; i++)
            {
                int idx = i;
                StyledButton sb = BloodlinesUIHelper.CreateButton(panel, $"EconTab{i}", TabTitles[i], 15, _bodyFont,
                    b1, _white, i == 0,
                    new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(18f + i * (tabW + 10f), -122f), new Vector2(18f + i * (tabW + 10f) + tabW, -86f),
                    () => SwitchTab(idx));
                _tabButtons.Add(sb);
            }

            _scrollRect = BloodlinesUIHelper.CreateScrollView(panel, "EconomyScroll", 6f,
                new Vector2(0f, 0f), new Vector2(1f, 1f),
                new Vector2(16f, 44f), new Vector2(-16f, -130f), out _contentRt);

            _feedbackText = BloodlinesUIHelper.CreateText(panel, "Feedback", "", 14, TextAnchor.MiddleLeft,
                BloodlinesUIHelper.MainWhite, new Vector2(0f, 0f), new Vector2(1f, 0f),
                new Vector2(20f, 10f), new Vector2(-20f, 38f), _bodyFont, FontStyle.Italic);

            _rootObj.SetActive(false);
            IsOpen = false;
        }

        public void Open(int tabIndex = 0, int focusFiefId = -1)
        {
            if (_rootObj == null) return;
            _activeTab = Mathf.Clamp(tabIndex, 0, TabTitles.Length - 1);

            CampaignState state = _manager?.State;
            CongiaWorldBlueprint world = _manager?.World;
            if (state != null && world != null)
            {
                EconomySystem.EnsureInitialized(state, world);
                int fId = focusFiefId > 0 ? focusFiefId :
                    (_manager.SelectedFiefId > 0 ? _manager.SelectedFiefId :
                    (state.GetPlayerLord()?.army?.currentFiefId ?? -1));
                if (fId > 0)
                {
                    _selectedFiefId = fId;
                    CongiaFiefDef fd = world.GetFief(fId);
                    if (fd != null && fd.marketId > 0) _selectedMarketId = fd.marketId;
                }
                if (_selectedMarketId <= 0 && state.economy.markets.Count > 0)
                    _selectedMarketId = state.economy.markets[0].marketId;
            }

            IsOpen = true;
            _rootObj.SetActive(true);
            _rootObj.transform.SetAsLastSibling();
            RefreshNow();
        }

        public void Close()
        {
            IsOpen = false;
            if (_rootObj != null) _rootObj.SetActive(false);
        }

        public void SwitchTab(int tabIndex)
        {
            _activeTab = Mathf.Clamp(tabIndex, 0, TabTitles.Length - 1);
            if (_feedbackText != null) _feedbackText.text = "";
            RefreshNow();
        }

        public void RefreshNow()
        {
            if (!IsOpen || _contentRt == null || _manager?.State == null || _manager?.World == null) return;

            CampaignState state = _manager.State;
            CongiaWorldBlueprint world = _manager.World;
            EconomySystem.EnsureInitialized(state, world);
            EconomyState econ = state.economy;
            LordState player = state.GetPlayerLord();

            for (int i = 0; i < _tabButtons.Count; i++)
                BloodlinesUIHelper.SetButtonActiveStyle(_tabButtons[i], _white, i == _activeTab);

            string season = EconomyEnumHelpers.GetSeasonLabel(econ.currentSeason);
            float cargoUsed = econ.GetPlayerCargoUsed();
            KingdomFiscalState kf = player != null ? econ.GetKingdomFiscal(player.kingdomId) : null;
            float infl = kf != null ? kf.inflationRate * 100f : 0f;
            _headerStatsText.text =
                $"Season: {season}   |   World Price Index: {econ.globalPriceIndex:0.00}x   |   " +
                $"Realm Inflation: {infl:+0.0;-0.0;0.0}%   |   Gold: {(player != null ? player.gold : 0f):0} uncia   |   " +
                $"Cargo: {cargoUsed:0.#}/{econ.playerCargoCapacity:0}";

            ClearContent();

            switch (_activeTab)
            {
                case 0: BuildMarketsTab(state, world, econ); break;
                case 1: BuildArbitrageTab(state, world, econ, player); break;
                case 2: BuildTradingTab(state, world, econ, player); break;
                case 3: BuildCaravansTab(state, world, econ, player); break;
            }

            LayoutRebuilder.ForceRebuildLayoutImmediate(_contentRt);
        }

        private void ClearContent()
        {
            for (int i = _contentRt.childCount - 1; i >= 0; i--)
                Destroy(_contentRt.GetChild(i).gameObject);
        }

        private RectTransform AddRowBox(float height, Color bgColor)
        {
            GameObject go = new GameObject("Row");
            go.transform.SetParent(_contentRt, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            Image img = go.AddComponent<Image>();
            img.sprite = _white;
            img.color = bgColor;
            LayoutElement le = go.AddComponent<LayoutElement>();
            le.preferredHeight = height;
            le.minHeight = height;
            return rt;
        }

        private void SetFeedback(string msg, Color color)
        {
            if (_feedbackText == null) return;
            _feedbackText.color = color;
            _feedbackText.text = msg;
        }

        private static string BuildSparkline(float[] hist)
        {
            if (hist == null || hist.Length == 0) return "";
            float min = float.MaxValue, max = float.MinValue;
            for (int i = 0; i < hist.Length; i++)
            {
                if (hist[i] < min) min = hist[i];
                if (hist[i] > max) max = hist[i];
            }
            const string glyphs = "._-=+*#";
            float span = max - min;
            char[] buf = new char[hist.Length];
            for (int i = 0; i < hist.Length; i++)
            {
                int idx = span < 0.01f ? 3 : Mathf.Clamp(Mathf.RoundToInt(((hist[i] - min) / span) * (glyphs.Length - 1)), 0, glyphs.Length - 1);
                buf[i] = glyphs[idx];
            }
            return new string(buf);
        }
    }
}
