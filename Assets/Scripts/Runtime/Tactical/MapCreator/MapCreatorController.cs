using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

namespace WarGame
{
    /// <summary>
    /// Interactive Runtime controller for the Tactical Battlefield Map Creator.
    /// Reuses CameraController2D bounds/zoom, blocks painting over UI, dispatches
    /// screen-to-world clicks/drags into MapEditorModel, renders lightweight brush
    /// and spawn-zone overlays, and refreshes BattlefieldMap cleanly (debounced / on-change).
    /// </summary>
    public class MapCreatorController : MonoBehaviour
    {
        private const float DragRefreshInterval = 0.18f;
        private const int BrushRingSegments = 48;

        private BattlefieldMap _map;
        private CameraController2D _camCtrl;
        private Camera _cam;

        private LineRenderer _brushRing;
        private LineRenderer _playerSpawnBox;
        private LineRenderer _enemySpawnBox;
        private LineRenderer _roadPreviewLine;
        private Material _lineMat;

        private bool _isOpen;
        private bool _isDraggingPan;
        private bool _isPainting;
        private bool _isRightErasing;
        private bool _dirtyVisual;
        private float _dirtyTimer;
        private Vector3 _lastPanMousePos;
        private Vector2 _lastStampPos;
        private int _nextBaseSeed = 2048;

        public MapEditorModel Model { get; private set; }
        public CustomMapStore Store { get; private set; }
        public MapEditorTool ActiveTool { get; private set; } = MapEditorTool.StampHill;
        public bool IsOpen => _isOpen;
        public string LastStatusMessage { get; private set; } = "";

        public event Action OnStateChanged;
        public event Action<string> OnStatusMessage;

        public void Initialize(BattlefieldMap map, CameraController2D camCtrl)
        {
            _map = map;
            _camCtrl = camCtrl;
            _cam = Camera.main;
            Store = new CustomMapStore();
            Model = new MapEditorModel(1001);

            CreateOverlays();
            SetOverlaysVisible(false);
        }

        public void Open()
        {
            if (_map == null || Model == null) return;
            _cam = Camera.main;
            _isOpen = true;
            _isPainting = false;
            _isRightErasing = false;
            _isDraggingPan = false;
            _dirtyVisual = false;
            _dirtyTimer = 0f;

            _map.SetVisualActive(true);
            _camCtrl?.ResetToTacticalView();
            SetOverlaysVisible(true);
            UpdateSpawnZoneVisuals();
            RefreshMapVisualImmediate();
            NotifyStateChanged();
        }

        public void Close()
        {
            if (_isPainting)
            {
                if (ActiveTool == MapEditorTool.DrawRoad && !_isRightErasing)
                    Model?.EndRoadStroke();
                Model?.EndStroke();
            }

            _isOpen = false;
            _isPainting = false;
            _isRightErasing = false;
            _isDraggingPan = false;
            _dirtyVisual = false;
            SetOverlaysVisible(false);
            if (_roadPreviewLine != null) _roadPreviewLine.enabled = false;
        }

        public void SetTool(MapEditorTool tool)
        {
            if (_isPainting && ActiveTool == MapEditorTool.DrawRoad)
            {
                Model.EndRoadStroke();
                Model.EndStroke();
                _isPainting = false;
            }
            ActiveTool = tool;
            if (_roadPreviewLine != null) _roadPreviewLine.enabled = false;
            NotifyStateChanged();
        }

        public void SetBrushRadius(float radius)
        {
            Model.SetBrushRadius(radius);
            NotifyStateChanged();
        }

        public void SetMapName(string name)
        {
            string clean = string.IsNullOrWhiteSpace(name) ? "Custom Battlefield" : name.Trim();
            Model.MapName = clean;
            if (Model.Layout != null) Model.Layout.Title = clean;
            MarkDirty(immediate: false);
            NotifyStateChanged();
        }

        public void SetBiome(int biomeId)
        {
            Model.SelectBiome(biomeId);
            MarkDirty(immediate: true);
            NotifyStateChanged();
        }

        public void CycleBiome()
        {
            int curIdx = 0;
            for (int i = 0; i < MapEditorModel.BiomeCatalog.Length; i++)
            {
                if (MapEditorModel.BiomeCatalog[i].Id == Model.Layout.BiomeId)
                {
                    curIdx = i;
                    break;
                }
            }
            int next = (curIdx + 1) % MapEditorModel.BiomeCatalog.Length;
            SetBiome(MapEditorModel.BiomeCatalog[next].Id);
        }

        public void SetHasRiver(bool enabled)
        {
            Model.SetHasRiver(enabled);
            MarkDirty(immediate: true);
            NotifyStateChanged();
        }

        public void SetCrossingType(CrossingType type)
        {
            Model.ActiveCrossingType = type;
            NotifyStateChanged();
        }

        public void SetDecorKind(DecorKind kind)
        {
            Model.ActiveDecorKind = kind;
            NotifyStateChanged();
        }

        public void SetForestIsPine(bool isPine)
        {
            Model.ForestIsPine = isPine;
            NotifyStateChanged();
        }

        public void Undo()
        {
            if (Model.Undo())
            {
                UpdateSpawnZoneVisuals();
                MarkDirty(immediate: true);
                NotifyStateChanged();
                EmitStatus("Undid last change");
            }
        }

        public void Redo()
        {
            if (Model.Redo())
            {
                UpdateSpawnZoneVisuals();
                MarkDirty(immediate: true);
                NotifyStateChanged();
                EmitStatus("Redid change");
            }
        }

        public void ClearMap()
        {
            string name = string.IsNullOrWhiteSpace(Model.MapName) ? "Custom Battlefield" : Model.MapName;
            Model.ResetToBlank(1001, name, recordUndo: true);
            UpdateSpawnZoneVisuals();
            MarkDirty(immediate: true);
            NotifyStateChanged();
            EmitStatus("Cleared to blank map");
        }

        public void GenerateBase()
        {
            _nextBaseSeed = ((_nextBaseSeed * 1103515245 + 12345) & 0x7FFFFFFF) % 8999999 + 100000;
            Model.GenerateBase(_nextBaseSeed);
            UpdateSpawnZoneVisuals();
            MarkDirty(immediate: true);
            NotifyStateChanged();
            EmitStatus($"Generated base map (Seed {_nextBaseSeed})");
        }

        public CustomMapMetadata SaveCurrentMap()
        {
            CustomMapMetadata saved = Store.SaveFromModel(Model);
            if (saved != null)
            {
                EmitStatus($"Saved '{saved.name}'");
                NotifyStateChanged();
            }
            else
            {
                EmitStatus("Failed to save map");
            }
            return saved;
        }

        public bool LoadSavedMap(string id)
        {
            MapLayout loaded = Store.LoadMap(id, out Rect pSpawn, out Rect eSpawn, out CustomMapMetadata meta);
            if (loaded == null)
            {
                EmitStatus("Failed to load map");
                return false;
            }
            Model.LoadFrom(loaded, pSpawn, eSpawn, meta);
            UpdateSpawnZoneVisuals();
            MarkDirty(immediate: true);
            NotifyStateChanged();
            EmitStatus($"Loaded '{Model.MapName}'");
            return true;
        }

        public bool DeleteSavedMap(string id)
        {
            bool ok = Store.DeleteMap(id);
            EmitStatus(ok ? "Deleted saved map" : "Map file not found");
            return ok;
        }

        public void RefreshMapVisualImmediate()
        {
            if (_map == null || Model?.Layout == null) return;
            _dirtyVisual = false;
            _dirtyTimer = 0f;
            _map.RebuildFromLayout(Model.Layout, updateVisual: true);
        }

        private void Update()
        {
            if (!_isOpen || _map == null || Model == null) return;
            if (_cam == null) _cam = Camera.main;
            if (_cam == null) return;

            bool blockedByInput = OptionsMenuUI.IsOpen || Campaign.CampaignInputGuard.IsTypingInInputField();
            bool pointerOverUI = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();

            if (!blockedByInput)
            {
                HandleCameraControls();
                HandleHotkeys();
            }
            else
            {
                _isDraggingPan = false;
            }

            if (!OptionsMenuUI.IsOpen)
            {
                HandlePointerInteraction(pointerOverUI);
            }

            if (_dirtyVisual)
            {
                _dirtyTimer += Time.unscaledDeltaTime;
                if (!_isPainting || _dirtyTimer >= DragRefreshInterval)
                {
                    RefreshMapVisualImmediate();
                }
            }
        }

        private void HandleCameraControls()
        {
            GameSettingsData settings = GameSettingsStore.Current;
            float dt = Time.unscaledDeltaTime;
            float minZoom = _camCtrl != null ? _camCtrl.MinZoom : 10f;
            float maxZoom = _camCtrl != null ? _camCtrl.MaxZoom : 84f;

            float panSpeed = _cam.orthographicSize * 1.15f * (settings != null ? settings.cameraPanSpeed : 1f);
            Vector2 move = Vector2.zero;
            if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) move.y += 1f;
            if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) move.y -= 1f;
            if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) move.x -= 1f;
            if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) move.x += 1f;

            if (move.sqrMagnitude > 0.01f)
            {
                Vector3 p = _cam.transform.position + (Vector3)(move.normalized * panSpeed * dt);
                _cam.transform.position = ClampCamPos(p);
            }

            if (Input.GetMouseButtonDown(2))
            {
                _isDraggingPan = true;
                _lastPanMousePos = Input.mousePosition;
            }
            else if (Input.GetMouseButtonUp(2))
            {
                _isDraggingPan = false;
            }

            if (_isDraggingPan && Input.GetMouseButton(2))
            {
                Vector3 prevWorld = _cam.ScreenToWorldPoint(_lastPanMousePos);
                Vector3 curWorld = _cam.ScreenToWorldPoint(Input.mousePosition);
                Vector3 delta = prevWorld - curWorld;
                delta.z = 0f;
                _cam.transform.position = ClampCamPos(_cam.transform.position + delta);
                _lastPanMousePos = Input.mousePosition;
            }

            float scroll = Input.mouseScrollDelta.y;
            bool shiftHeld = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            if (Mathf.Abs(scroll) > 0.01f)
            {
                if (shiftHeld)
                {
                    Model.SetBrushRadius(Model.BrushRadius + scroll * 1.25f);
                    NotifyStateChanged();
                }
                else
                {
                    float dir = (settings != null && settings.invertZoom) ? -1f : 1f;
                    float sens = settings != null ? settings.cameraZoomSensitivity : 1f;
                    float step = scroll * dir * 2.5f * sens;
                    _cam.orthographicSize = Mathf.Clamp(_cam.orthographicSize - step, minZoom, maxZoom);
                }
            }
        }

        private void HandleHotkeys()
        {
            bool ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl) ||
                        Input.GetKey(KeyCode.LeftCommand) || Input.GetKey(KeyCode.RightCommand);
            bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);

            if (ctrl && Input.GetKeyDown(KeyCode.Z))
            {
                if (shift) Redo();
                else Undo();
                return;
            }
            if (ctrl && Input.GetKeyDown(KeyCode.Y))
            {
                Redo();
                return;
            }
            if (Input.GetKeyDown(KeyCode.LeftBracket))
            {
                Model.SetBrushRadius(Model.BrushRadius - 1.5f);
                NotifyStateChanged();
            }
            else if (Input.GetKeyDown(KeyCode.RightBracket))
            {
                Model.SetBrushRadius(Model.BrushRadius + 1.5f);
                NotifyStateChanged();
            }
            else if (!ctrl && Input.GetKeyDown(KeyCode.E))
            {
                SetTool(MapEditorTool.Erase);
            }
        }

        private void HandlePointerInteraction(bool pointerOverUI)
        {
            Vector3 world3 = _cam.ScreenToWorldPoint(Input.mousePosition);
            Vector2 worldPos = new Vector2(world3.x, world3.y);

            bool inSheet = worldPos.x >= MapLayout.SheetMinX && worldPos.x <= MapLayout.SheetMaxX &&
                           worldPos.y >= MapLayout.SheetMinY && worldPos.y <= MapLayout.SheetMaxY;

            UpdateBrushRing(worldPos, !pointerOverUI && inSheet);

            bool leftDown = Input.GetMouseButtonDown(0);
            bool leftHeld = Input.GetMouseButton(0);
            bool leftUp = Input.GetMouseButtonUp(0);
            bool rightDown = Input.GetMouseButtonDown(1);
            bool rightHeld = Input.GetMouseButton(1);
            bool rightUp = Input.GetMouseButtonUp(1);

            if (rightDown && !pointerOverUI && inSheet)
            {
                _isPainting = true;
                _isRightErasing = true;
                Model.BeginStroke();
                if (Model.Erase(worldPos))
                    MarkDirty(immediate: false);
                _lastStampPos = worldPos;
                return;
            }

            if (_isRightErasing)
            {
                if (rightHeld && Vector2.Distance(worldPos, _lastStampPos) >= 1.25f)
                {
                    if (Model.Erase(worldPos))
                        MarkDirty(immediate: false);
                    _lastStampPos = worldPos;
                }
                if (rightUp || !rightHeld)
                {
                    Model.EndStroke();
                    _isPainting = false;
                    _isRightErasing = false;
                    if (_dirtyVisual) RefreshMapVisualImmediate();
                    NotifyStateChanged();
                }
                return;
            }

            if (leftDown && !pointerOverUI && inSheet)
            {
                _isPainting = true;
                _lastStampPos = worldPos;
                if (ActiveTool == MapEditorTool.DrawRoad)
                {
                    Model.BeginRoadStroke(worldPos);
                    UpdateRoadPreview();
                }
                else
                {
                    Model.BeginStroke();
                    ApplySingleToolAction(worldPos);
                }
                return;
            }

            if (_isPainting && leftHeld)
            {
                if (ActiveTool == MapEditorTool.DrawRoad)
                {
                    Model.AppendRoadPoint(worldPos);
                    UpdateRoadPreview();
                }
                else if (ActiveTool == MapEditorTool.MovePlayerSpawn || ActiveTool == MapEditorTool.MoveEnemySpawn)
                {
                    Model.MoveSpawnZone(ActiveTool == MapEditorTool.MovePlayerSpawn, worldPos);
                    UpdateSpawnZoneVisuals();
                }
                else if (ActiveTool == MapEditorTool.Erase || ActiveTool == MapEditorTool.PlaceDecor)
                {
                    float minStep = ActiveTool == MapEditorTool.PlaceDecor ? 1.8f : 1.25f;
                    if (Vector2.Distance(worldPos, _lastStampPos) >= minStep)
                    {
                        ApplySingleToolAction(worldPos);
                        _lastStampPos = worldPos;
                    }
                }
                else if (ActiveTool == MapEditorTool.StampHill || ActiveTool == MapEditorTool.StampForest || ActiveTool == MapEditorTool.StampLake)
                {
                    if (Vector2.Distance(worldPos, _lastStampPos) >= Mathf.Max(2.5f, Model.BrushRadius * 0.65f))
                    {
                        ApplySingleToolAction(worldPos);
                        _lastStampPos = worldPos;
                    }
                }
            }

            if (_isPainting && (leftUp || !leftHeld))
            {
                if (ActiveTool == MapEditorTool.DrawRoad)
                {
                    if (Model.EndRoadStroke())
                        MarkDirty(immediate: false);
                    if (_roadPreviewLine != null) _roadPreviewLine.enabled = false;
                }
                else
                {
                    Model.EndStroke();
                }

                _isPainting = false;
                if (_dirtyVisual) RefreshMapVisualImmediate();
                NotifyStateChanged();
            }
        }

        private void ApplySingleToolAction(Vector2 worldPos)
        {
            switch (ActiveTool)
            {
                case MapEditorTool.StampHill:
                    Model.StampHill(worldPos);
                    MarkDirty(immediate: false);
                    break;
                case MapEditorTool.StampForest:
                    Model.StampForest(worldPos);
                    MarkDirty(immediate: false);
                    break;
                case MapEditorTool.StampLake:
                    Model.StampLake(worldPos);
                    MarkDirty(immediate: false);
                    break;
                case MapEditorTool.PlaceCrossing:
                    Model.PlaceCrossing(worldPos);
                    MarkDirty(immediate: false);
                    break;
                case MapEditorTool.PlaceDecor:
                    Model.PlaceDecor(worldPos);
                    MarkDirty(immediate: false);
                    break;
                case MapEditorTool.MovePlayerSpawn:
                    Model.MoveSpawnZone(true, worldPos);
                    UpdateSpawnZoneVisuals();
                    break;
                case MapEditorTool.MoveEnemySpawn:
                    Model.MoveSpawnZone(false, worldPos);
                    UpdateSpawnZoneVisuals();
                    break;
                case MapEditorTool.Erase:
                    if (Model.Erase(worldPos))
                        MarkDirty(immediate: false);
                    break;
            }
        }

        private void MarkDirty(bool immediate)
        {
            _dirtyVisual = true;
            if (immediate) RefreshMapVisualImmediate();
        }

        private void NotifyStateChanged()
        {
            OnStateChanged?.Invoke();
        }

        private void EmitStatus(string msg)
        {
            LastStatusMessage = msg;
            OnStatusMessage?.Invoke(msg);
        }

        private void CreateOverlays()
        {
            Shader shader = Shader.Find("Sprites/Default");
            _lineMat = shader != null ? new Material(shader) : null;

            _brushRing = CreateLine("MapCreator_BrushRing", BrushRingSegments, true, 0.35f, new Color(0.95f, 0.85f, 0.35f, 0.9f), 25);
            _playerSpawnBox = CreateLine("MapCreator_PlayerSpawn", 4, true, 0.55f, new Color(0.25f, 0.65f, 0.95f, 0.92f), 20);
            _enemySpawnBox = CreateLine("MapCreator_EnemySpawn", 4, true, 0.55f, new Color(0.92f, 0.25f, 0.22f, 0.92f), 20);
            _roadPreviewLine = CreateLine("MapCreator_RoadPreview", 0, false, 0.6f, new Color(0.92f, 0.76f, 0.34f, 0.95f), 22);
        }

        private LineRenderer CreateLine(string objName, int count, bool loop, float width, Color color, int sortingOrder)
        {
            GameObject go = new GameObject(objName);
            go.transform.SetParent(transform, false);
            LineRenderer lr = go.AddComponent<LineRenderer>();
            if (_lineMat != null) lr.sharedMaterial = _lineMat;
            lr.useWorldSpace = true;
            lr.loop = loop;
            lr.positionCount = count;
            lr.startWidth = width;
            lr.endWidth = width;
            lr.startColor = color;
            lr.endColor = color;
            lr.sortingOrder = sortingOrder;
            return lr;
        }

        private void SetOverlaysVisible(bool visible)
        {
            if (_brushRing != null) _brushRing.enabled = visible;
            if (_playerSpawnBox != null) _playerSpawnBox.enabled = visible;
            if (_enemySpawnBox != null) _enemySpawnBox.enabled = visible;
            if (_roadPreviewLine != null && !visible) _roadPreviewLine.enabled = false;
        }

        private void UpdateBrushRing(Vector2 center, bool show)
        {
            if (_brushRing == null) return;
            _brushRing.enabled = show;
            if (!show) return;

            bool isErase = ActiveTool == MapEditorTool.Erase || _isRightErasing;
            float r = ActiveTool == MapEditorTool.PlaceDecor ? 1.2f
                : (ActiveTool == MapEditorTool.PlaceCrossing ? 4.2f : Model.BrushRadius);

            Color col = isErase
                ? new Color(0.95f, 0.28f, 0.22f, 0.95f)
                : new Color(0.95f, 0.85f, 0.35f, 0.92f);
            _brushRing.startColor = col;
            _brushRing.endColor = col;

            for (int i = 0; i < BrushRingSegments; i++)
            {
                float ang = i * (Mathf.PI * 2f / BrushRingSegments);
                _brushRing.SetPosition(i, new Vector3(center.x + Mathf.Cos(ang) * r, center.y + Mathf.Sin(ang) * r, -1f));
            }
        }

        private void UpdateSpawnZoneVisuals()
        {
            if (Model == null) return;
            SetRectLine(_playerSpawnBox, Model.PlayerSpawnZone);
            SetRectLine(_enemySpawnBox, Model.EnemySpawnZone);
        }

        private void UpdateRoadPreview()
        {
            if (_roadPreviewLine == null || Model == null) return;
            IReadOnlyList<Vector2> pts = Model.ActiveRoadStroke;
            if (pts.Count < 2)
            {
                _roadPreviewLine.enabled = false;
                return;
            }
            _roadPreviewLine.enabled = true;
            _roadPreviewLine.positionCount = pts.Count;
            for (int i = 0; i < pts.Count; i++)
                _roadPreviewLine.SetPosition(i, new Vector3(pts[i].x, pts[i].y, -0.5f));
        }

        private static void SetRectLine(LineRenderer lr, Rect rect)
        {
            if (lr == null) return;
            lr.positionCount = 4;
            lr.SetPosition(0, new Vector3(rect.xMin, rect.yMin, -0.5f));
            lr.SetPosition(1, new Vector3(rect.xMax, rect.yMin, -0.5f));
            lr.SetPosition(2, new Vector3(rect.xMax, rect.yMax, -0.5f));
            lr.SetPosition(3, new Vector3(rect.xMin, rect.yMax, -0.5f));
        }

        private static Vector3 ClampCamPos(Vector3 p)
        {
            p.x = Mathf.Clamp(p.x, -12f, BattlefieldMap.MapWidth + 12f);
            p.y = Mathf.Clamp(p.y, -12f, BattlefieldMap.MapHeight + 14f);
            p.z = -20f;
            return p;
        }

        private void OnDestroy()
        {
            if (_lineMat != null) Destroy(_lineMat);
        }
    }
}
