using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace WarGame
{
    /// <summary>
    /// Bloodlines-styled Tactical Battlefield Map Creator toolbar mirroring ArmyCreatorUI.
    /// Provides a top action bar, compact left tool strip, brush slider, live validation badge,
    /// Load/Delete modal, and Playtest Battle trigger.
    /// </summary>
    public class MapCreatorUI : MonoBehaviour
    {
        private static readonly Color ValidGreen = new Color(0.30f, 0.85f, 0.39f, 1f);
        private static readonly Color InvalidRed = new Color(0.91f, 0.30f, 0.24f, 1f);

        private BloodlinesUITheme _theme;
        private MapCreatorController _controller;
        private Font _displayFont;
        private Font _bodyFont;
        private Sprite _white;

        private GameObject _rootObj;
        private GameObject _loadModalObj;
        private RectTransform _loadListContent;
        private bool _wasOpen;

        // Top Bar widgets
        private InputField _mapNameInput;
        private StyledButton _biomeBtn;
        private StyledButton _riverBtn;
        private StyledButton _undoBtn;
        private StyledButton _redoBtn;
        private StyledButton _playtestBtn;
        private Text _statusText;
        private float _statusTimer;

        // Left Tool Strip widgets
        private readonly Dictionary<MapEditorTool, StyledButton> _toolButtons = new Dictionary<MapEditorTool, StyledButton>();
        private StyledButton _forestKindBtn;
        private StyledButton _crossingKindBtn;
        private StyledButton _decorKindBtn;
        private Slider _brushSlider;
        private Text _brushValText;
        private Image _validationBg;
        private Text _validationText;
        private bool _syncingUI;

        public void Initialize(Transform canvasRoot, BloodlinesUITheme theme, MapCreatorController controller)
        {
            _theme = theme;
            _controller = controller;
            Font fallback = ProceduralArt.GetGameFont();
            _displayFont = theme != null && theme.displayFont != null ? theme.displayFont : fallback;
            _bodyFont = theme != null && theme.bodyFont != null ? theme.bodyFont : fallback;
            _white = ProceduralArt.GetWhitePixel();

            BuildUI(canvasRoot);
            BuildLoadModal(_rootObj.transform);

            if (_controller != null)
            {
                _controller.OnStateChanged += RefreshUI;
                _controller.OnStatusMessage += ShowStatus;
            }
            _rootObj.SetActive(false);
        }

        private void OnDestroy()
        {
            if (_controller != null)
            {
                _controller.OnStateChanged -= RefreshUI;
                _controller.OnStatusMessage -= ShowStatus;
            }
        }

        private void Update()
        {
            if (_controller == null || _rootObj == null) return;

            bool open = _controller.IsOpen;
            if (open != _wasOpen)
            {
                _rootObj.SetActive(open);
                if (!open && _loadModalObj != null) _loadModalObj.SetActive(false);
                if (open) RefreshUI();
                _wasOpen = open;
            }

            if (open && _statusTimer > 0f)
            {
                _statusTimer -= Time.unscaledDeltaTime;
                if (_statusTimer <= 0f && _statusText != null)
                    _statusText.text = "";
            }
        }

        private void BuildUI(Transform canvasRoot)
        {
            _rootObj = new GameObject("MapCreatorRoot");
            _rootObj.transform.SetParent(canvasRoot, false);
            RectTransform fullRt = _rootObj.AddComponent<RectTransform>();
            fullRt.anchorMin = Vector2.zero;
            fullRt.anchorMax = Vector2.one;
            fullRt.offsetMin = Vector2.zero;
            fullRt.offsetMax = Vector2.zero;

            BuildTopBar(_rootObj.transform);
            BuildLeftToolStrip(_rootObj.transform);
        }

        private void BuildTopBar(Transform root)
        {
            RectTransform bar = BloodlinesUIHelper.CreatePanel(root, "CreatorTopBar", _theme, _white,
                new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(10f, -66f), new Vector2(-10f, -8f), useMainMenuFrame: false, redOutline: true);

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;

            BloodlinesUIHelper.CreateText(bar, "Title", "Map Creator", 26, TextAnchor.MiddleLeft, BloodlinesUIHelper.RedHover,
                new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(14f, 0f), new Vector2(165f, 0f), _displayFont, FontStyle.Normal);

            _mapNameInput = BloodlinesUIHelper.CreateInputField(bar, "MapNameInput", _theme, _white, _bodyFont,
                "Map Name...", 14,
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(168f, -18f), new Vector2(368f, 18f));
            _mapNameInput.onEndEdit.AddListener(val =>
            {
                if (_syncingUI) return;
                _controller?.SetMapName(val);
            });

            _biomeBtn = BloodlinesUIHelper.CreateButton(bar, "BiomeBtn", "Biome: Classic", 12, _bodyFont, b1, _white, false,
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(376f, -18f), new Vector2(548f, 18f),
                () => _controller?.CycleBiome());

            _riverBtn = BloodlinesUIHelper.CreateButton(bar, "RiverBtn", "River: OFF", 12, _bodyFont, b1, _white, false,
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(554f, -18f), new Vector2(648f, 18f),
                () =>
                {
                    if (_controller?.Model?.Layout == null) return;
                    _controller.SetHasRiver(!_controller.Model.Layout.HasRiver);
                });

            _statusText = BloodlinesUIHelper.CreateText(bar, "StatusText", "", 13, TextAnchor.MiddleLeft, BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(656f, 0f), new Vector2(-664f, 0f), _bodyFont, FontStyle.Italic);

            _undoBtn = BloodlinesUIHelper.CreateButton(bar, "UndoBtn", "Undo", 13, _bodyFont, b1, _white, false,
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-656f, -18f), new Vector2(-590f, 18f),
                () => _controller?.Undo());

            _redoBtn = BloodlinesUIHelper.CreateButton(bar, "RedoBtn", "Redo", 13, _bodyFont, b1, _white, false,
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-584f, -18f), new Vector2(-518f, 18f),
                () => _controller?.Redo());

            BloodlinesUIHelper.CreateButton(bar, "ClearBtn", "Clear", 13, _bodyFont, b1, _white, false,
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-512f, -18f), new Vector2(-446f, 18f),
                () => _controller?.ClearMap());

            BloodlinesUIHelper.CreateButton(bar, "GenBaseBtn", "Gen Base", 13, _bodyFont, b1, _white, false,
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-440f, -18f), new Vector2(-358f, 18f),
                () => _controller?.GenerateBase());

            BloodlinesUIHelper.CreateButton(bar, "SaveBtn", "Save", 13, _bodyFont, b1, _white, false,
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-352f, -18f), new Vector2(-290f, 18f),
                () => _controller?.SaveCurrentMap());

            BloodlinesUIHelper.CreateButton(bar, "LoadBtn", "Load", 13, _bodyFont, b1, _white, false,
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-284f, -18f), new Vector2(-222f, 18f),
                OpenLoadModal);

            _playtestBtn = BloodlinesUIHelper.CreateButton(bar, "PlaytestBtn", "Playtest Battle", 16, _displayFont, b3, _white, true,
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-214f, -20f), new Vector2(-82f, 20f),
                OnPlaytestClicked);

            BloodlinesUIHelper.CreateButton(bar, "MenuBtn", "Menu", 13, _bodyFont, b1, _white, false,
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-76f, -18f), new Vector2(-12f, 18f),
                () => BattleBootstrap.CloseMapCreator());
        }

        private void BuildLeftToolStrip(Transform root)
        {
            RectTransform strip = BloodlinesUIHelper.CreatePanel(root, "ToolStrip", _theme, _white,
                new Vector2(0f, 0f), new Vector2(0f, 1f),
                new Vector2(10f, 10f), new Vector2(226f, -74f), useMainMenuFrame: false, redOutline: true);

            BloodlinesUIHelper.CreateNoticeHeader(strip, "ToolsHdr", "Terrain Tools", _theme, _white, _displayFont,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(8f, -40f), new Vector2(-8f, -8f), 19);

            GameObject stackGo = new GameObject("ToolsStack");
            stackGo.transform.SetParent(strip, false);
            RectTransform sRt = stackGo.AddComponent<RectTransform>();
            sRt.anchorMin = new Vector2(0f, 0f);
            sRt.anchorMax = new Vector2(1f, 1f);
            sRt.offsetMin = new Vector2(10f, 166f);
            sRt.offsetMax = new Vector2(-10f, -46f);

            VerticalLayoutGroup vlg = stackGo.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 5f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesButtonSprites b2 = _theme != null ? _theme.button2 : default;

            AddToolButton(sRt, b2, "Hill", MapEditorTool.StampHill, 32f);
            AddToolButton(sRt, b2, "Forest", MapEditorTool.StampForest, 32f);
            _forestKindBtn = AddCompactSubButton(sRt, b1, "Trees: Deciduous", () =>
            {
                if (_controller?.Model == null) return;
                _controller.SetForestIsPine(!_controller.Model.ForestIsPine);
            });

            AddToolButton(sRt, b2, "Lake / Water", MapEditorTool.StampLake, 32f);
            AddToolButton(sRt, b2, "Road (Drag)", MapEditorTool.DrawRoad, 32f);
            AddToolButton(sRt, b2, "Crossing", MapEditorTool.PlaceCrossing, 32f);
            _crossingKindBtn = AddCompactSubButton(sRt, b1, "Type: Bridge", () =>
            {
                if (_controller?.Model == null) return;
                CrossingType next = _controller.Model.ActiveCrossingType == CrossingType.Bridge ? CrossingType.Ford : CrossingType.Bridge;
                _controller.SetCrossingType(next);
            });

            AddToolButton(sRt, b2, "Decor", MapEditorTool.PlaceDecor, 32f);
            _decorKindBtn = AddCompactSubButton(sRt, b1, "Prop: Tree", () =>
            {
                if (_controller?.Model == null) return;
                int next = ((int)_controller.Model.ActiveDecorKind + 1) % 3;
                _controller.SetDecorKind((DecorKind)next);
            });

            AddToolButton(sRt, b2, "Player Spawn", MapEditorTool.MovePlayerSpawn, 32f);
            AddToolButton(sRt, b2, "Enemy Spawn", MapEditorTool.MoveEnemySpawn, 32f);
            AddToolButton(sRt, b2, "Erase (E / RMB)", MapEditorTool.Erase, 32f);

            // Brush size slider
            _brushValText = BloodlinesUIHelper.CreateText(strip, "BrushLbl", "Brush Size: 7", 13, TextAnchor.MiddleLeft, BloodlinesUIHelper.GoldAccent,
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(12f, 134f), new Vector2(-12f, 158f), _bodyFont, FontStyle.Bold);

            _brushSlider = BloodlinesUIHelper.CreateSlider(strip, "BrushSlider", _theme, _white,
                new Vector2(0f, 0f), new Vector2(1f, 0f), val =>
                {
                    if (_syncingUI) return;
                    _controller?.SetBrushRadius(val);
                });
            RectTransform slRt = _brushSlider.GetComponent<RectTransform>();
            slRt.offsetMin = new Vector2(12f, 108f);
            slRt.offsetMax = new Vector2(-12f, 132f);
            _brushSlider.minValue = MapEditorModel.MinBrushRadius;
            _brushSlider.maxValue = MapEditorModel.MaxBrushRadius;

            // Validation Status Badge
            GameObject valGo = new GameObject("ValidationBadge");
            valGo.transform.SetParent(strip, false);
            RectTransform vRt = valGo.AddComponent<RectTransform>();
            vRt.anchorMin = new Vector2(0f, 0f);
            vRt.anchorMax = new Vector2(1f, 0f);
            vRt.offsetMin = new Vector2(10f, 44f);
            vRt.offsetMax = new Vector2(-10f, 98f);
            _validationBg = valGo.AddComponent<Image>();
            _validationBg.sprite = _white;
            _validationBg.color = new Color(0.10f, 0.28f, 0.12f, 0.92f);

            _validationText = BloodlinesUIHelper.CreateText(vRt, "ValText", "Playable", 12, TextAnchor.MiddleCenter, ValidGreen,
                Vector2.zero, Vector2.one, new Vector2(6f, 4f), new Vector2(-6f, -4f), _bodyFont, FontStyle.Bold);

            BloodlinesUIHelper.CreateText(strip, "Hotkeys", "Ctrl+Z/Y Undo/Redo  |  [/] Brush\nRMB Erase  |  MMB / WASD Pan",
                11, TextAnchor.MiddleCenter, BloodlinesUIHelper.MutedGrey,
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(6f, 6f), new Vector2(-6f, 40f), _bodyFont, FontStyle.Normal);
        }

        private void AddToolButton(Transform parent, BloodlinesButtonSprites sprites, string label, MapEditorTool tool, float height)
        {
            StyledButton btn = BloodlinesUIHelper.CreateButton(parent, $"Tool_{tool}", label, 13, _bodyFont, sprites, _white, false,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, () => _controller?.SetTool(tool));
            LayoutElement le = btn.button.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = height;
            le.minHeight = height;
            _toolButtons[tool] = btn;
        }

        private StyledButton AddCompactSubButton(Transform parent, BloodlinesButtonSprites sprites, string label, UnityEngine.Events.UnityAction onClick)
        {
            StyledButton btn = BloodlinesUIHelper.CreateButton(parent, $"Sub_{label}", label, 11, _bodyFont, sprites, _white, false,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, onClick);
            LayoutElement le = btn.button.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = 24f;
            le.minHeight = 24f;
            if (btn.label != null) btn.label.color = BloodlinesUIHelper.GoldAccent;
            return btn;
        }

        private void BuildLoadModal(Transform root)
        {
            _loadModalObj = new GameObject("LoadMapModal");
            _loadModalObj.transform.SetParent(root, false);
            RectTransform fullRt = _loadModalObj.AddComponent<RectTransform>();
            fullRt.anchorMin = Vector2.zero;
            fullRt.anchorMax = Vector2.one;
            fullRt.offsetMin = Vector2.zero;
            fullRt.offsetMax = Vector2.zero;

            Image dim = _loadModalObj.AddComponent<Image>();
            dim.sprite = _white;
            dim.color = new Color(0.03f, 0.02f, 0.02f, 0.72f);

            RectTransform card = BloodlinesUIHelper.CreatePanel(_loadModalObj.transform, "LoadCard", _theme, _white,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(-280f, -240f), new Vector2(280f, 240f), useMainMenuFrame: true, redOutline: true);

            BloodlinesUIHelper.CreateNoticeHeader(card, "Hdr", "Saved Custom Maps", _theme, _white, _displayFont,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(14f, -52f), new Vector2(-46f, -12f), 22);

            BloodlinesUIHelper.CreateCloseButton(card, _theme, _white, () => _loadModalObj.SetActive(false));

            BloodlinesUIHelper.CreateScrollView(card, "MapsScroll", 8f,
                new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(16f, 18f), new Vector2(-16f, -62f),
                out _loadListContent);

            _loadModalObj.SetActive(false);
        }

        private void OpenLoadModal()
        {
            if (_loadModalObj == null || _controller == null) return;
            _loadModalObj.SetActive(true);
            RebuildLoadList();
        }

        private void RebuildLoadList()
        {
            for (int i = _loadListContent.childCount - 1; i >= 0; i--)
                Destroy(_loadListContent.GetChild(i).gameObject);

            List<CustomMapMetadata> maps = _controller.Store.ListMaps();
            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesButtonSprites b2 = _theme != null ? _theme.button2 : default;

            if (maps.Count == 0)
            {
                GameObject empty = new GameObject("EmptyRow");
                empty.transform.SetParent(_loadListContent, false);
                LayoutElement le = empty.AddComponent<LayoutElement>();
                le.preferredHeight = 48f;
                BloodlinesUIHelper.CreateText(empty.transform, "Txt", "No saved custom maps yet.", 14, TextAnchor.MiddleCenter,
                    BloodlinesUIHelper.MutedGrey, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, _bodyFont, FontStyle.Italic);
                return;
            }

            for (int i = 0; i < maps.Count; i++)
            {
                CustomMapMetadata meta = maps[i];
                GameObject row = new GameObject($"MapRow_{i}");
                row.transform.SetParent(_loadListContent, false);
                LayoutElement le = row.AddComponent<LayoutElement>();
                le.preferredHeight = 48f;

                Image bg = row.AddComponent<Image>();
                bg.sprite = _white;
                bg.color = new Color(0.14f, 0.12f, 0.12f, 0.90f);

                string biomeName = MapEditorModel.GetBiomeEntry(meta.biomeId).Name;
                string riverTag = meta.hasRiver ? "River" : "No River";
                BloodlinesUIHelper.CreateText(row.transform, "Lbl", $"<b>{meta.name}</b>\n<size=11>{biomeName} | {riverTag}</size>",
                    13, TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                    new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(10f, 2f), new Vector2(-150f, -2f), _bodyFont, FontStyle.Normal);

                string mapId = meta.id;
                BloodlinesUIHelper.CreateButton(row.transform, "LoadBtn", "Load", 12, _bodyFont, b2, _white, false,
                    new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-142f, -16f), new Vector2(-76f, 16f),
                    () =>
                    {
                        if (_controller.LoadSavedMap(mapId))
                            _loadModalObj.SetActive(false);
                    });

                BloodlinesUIHelper.CreateButton(row.transform, "DelBtn", "Del", 12, _bodyFont, b1, _white, false,
                    new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-70f, -16f), new Vector2(-8f, 16f),
                    () =>
                    {
                        _controller.DeleteSavedMap(mapId);
                        RebuildLoadList();
                    });
            }
        }

        private void OnPlaytestClicked()
        {
            if (_controller?.Model == null) return;
            if (!_controller.Model.Validate(out string reason))
            {
                ShowStatus($"Cannot playtest: {reason}");
                return;
            }
            MapLayout clone = CustomMapStore.CloneLayout(_controller.Model.Layout);
            BattleBootstrap.LaunchSkirmishWithCustomMap(clone);
        }

        private void RefreshUI()
        {
            if (_controller?.Model == null) return;
            _syncingUI = true;

            MapEditorModel model = _controller.Model;
            _mapNameInput.SetTextWithoutNotify(model.MapName ?? "Custom Battlefield");

            string biomeName = MapEditorModel.GetBiomeEntry(model.Layout.BiomeId).Name;
            if (_biomeBtn.label != null) _biomeBtn.label.text = $"Biome: {biomeName}";

            if (_riverBtn.label != null) _riverBtn.label.text = model.Layout.HasRiver ? "River: ON" : "River: OFF";
            BloodlinesUIHelper.SetButtonActiveStyle(_riverBtn, _white, model.Layout.HasRiver);

            if (_undoBtn.button != null) _undoBtn.button.interactable = model.CanUndo;
            if (_redoBtn.button != null) _redoBtn.button.interactable = model.CanRedo;

            foreach (var kv in _toolButtons)
                BloodlinesUIHelper.SetButtonActiveStyle(kv.Value, _white, kv.Key == _controller.ActiveTool);

            if (_forestKindBtn.label != null)
                _forestKindBtn.label.text = model.ForestIsPine ? "Trees: Pine" : "Trees: Deciduous";
            if (_crossingKindBtn.label != null)
                _crossingKindBtn.label.text = $"Type: {model.ActiveCrossingType}";
            if (_decorKindBtn.label != null)
                _decorKindBtn.label.text = $"Prop: {model.ActiveDecorKind}";

            _brushSlider.SetValueWithoutNotify(model.BrushRadius);
            _brushValText.text = $"Brush Size: {model.BrushRadius:0.0}";

            bool valid = model.Validate(out string reason);
            if (_validationBg != null && _validationText != null)
            {
                _validationBg.color = valid
                    ? new Color(0.10f, 0.28f, 0.12f, 0.92f)
                    : new Color(0.32f, 0.08f, 0.08f, 0.94f);
                _validationText.color = valid ? ValidGreen : InvalidRed;
                _validationText.text = valid ? "PLAYABLE\nSpawns Connected" : $"INVALID\n{reason}";
            }
            if (_playtestBtn.button != null) _playtestBtn.button.interactable = valid;

            _syncingUI = false;
        }

        private void ShowStatus(string message)
        {
            if (_statusText == null) return;
            _statusText.text = message ?? "";
            _statusTimer = 3.2f;
        }
    }
}
