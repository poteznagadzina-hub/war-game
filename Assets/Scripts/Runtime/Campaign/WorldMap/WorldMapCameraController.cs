using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace WarGame.Campaign
{
    /// <summary>
    /// Grand-strategy orthographic camera & input controller for the Congia world map.
    /// Owns Camera.main exclusively during BattlePhase.CampaignSetup and BattlePhase.CampaignMap,
    /// providing smooth WASD/Arrow panning, Middle-mouse and Right-drag panning, scroll-to-cursor zoom
    /// down to 4K detail (MinZoom = 6f), pixel-exact fief & army picking, throttled hover-path tracking,
    /// and campaign map hotkeys.
    /// </summary>
    public class WorldMapCameraController : MonoBehaviour
    {
        private const float CameraZ = -20f;
        private const float DragThresholdPixels = 8f;
        private const float ClickMaxDragPixels = 12f;
        private const float SmoothDampRate = 13f;
        private const float MouseWorldMoveEmitThreshold = 0.35f;
        private static readonly Color OceanFrameColor = new Color(0.10f, 0.14f, 0.18f, 1f);

        public float MinZoom = 3.2f;
        public float MaxZoom = 58f;
        public float PanSpeedFactor = 1.35f;

        // Optional world-space army picker callback supplied by CampaignManager
        public Func<Vector2, int> ArmyPickerCallback { get; set; }

        // Picking & campaign hotkey events
        public event Action<int> OnFiefHovered;
        public event Action<int> OnFiefClicked;
        public event Action<int> OnFiefRightClicked;
        public event Action<Vector2, int, int> OnWorldRightClicked;
        public event Action<Vector2> OnMouseWorldMoved;
        public event Action OnPauseToggleRequested;
        public event Action<int> OnSpeedRequested;
        public event Action<CampaignMapView> OnViewRequested;
        public event Action OnFocusPlayerArmyRequested;

        private CongiaWorldBlueprint _world;
        private WorldMapRenderer _renderer;
        private Camera _cam;

        private float _worldWidth = 200f;
        private float _worldHeight = 100.8f;

        private Vector2 _targetPos;
        private float _targetZoom = 54f;
        private bool _hasSavedCampaignCamera;
        private bool _wasCampaignPhaseActive;

        private bool _isMiddleDragging;
        private bool _rightPressStartedOnMap;
        private bool _isRightDragging;
        private Vector3 _rightPressScreenPos;
        private Vector3 _lastDragScreenPos;

        private bool _leftPressStartedOnMap;
        private Vector3 _leftPressScreenPos;

        private int _lastHoveredFiefId;
        private Vector2 _lastEmittedMouseWorldPos = new Vector2(-9999f, -9999f);
        private bool _isInitialized;

        public int HoveredFiefId => _lastHoveredFiefId;
        public Vector2 MouseWorldPos { get; private set; }
        public float CurrentZoom => _cam != null ? _cam.orthographicSize : _targetZoom;
        public bool IsDraggingPan => _isMiddleDragging || _isRightDragging;

        public void Initialize(CongiaWorldBlueprint world, WorldMapRenderer renderer)
        {
            _world = world ?? (renderer != null ? renderer.World : null);
            _renderer = renderer;

            if (_world != null)
            {
                _worldWidth = _world.worldWidth > 1f ? _world.worldWidth : 200f;
                _worldHeight = _world.worldHeight > 1f ? _world.worldHeight : 100.8f;
            }
            else if (_renderer != null)
            {
                _worldWidth = _renderer.WorldWidth;
                _worldHeight = _renderer.WorldHeight;
            }

            _cam = Camera.main;
            _targetPos = new Vector2(_worldWidth * 0.5f, _worldHeight * 0.5f);
            _targetZoom = Mathf.Clamp(54f, MinZoom, MaxZoom);
            _hasSavedCampaignCamera = false;
            _wasCampaignPhaseActive = false;
            _lastHoveredFiefId = 0;
            _lastEmittedMouseWorldPos = new Vector2(-9999f, -9999f);
            _isInitialized = true;
        }

        private void Update()
        {
            if (!_isInitialized) return;

            BattleManager mgr = BattleManager.Instance;
            bool isSetup = mgr != null && mgr.Phase == BattlePhase.CampaignSetup;
            bool isCampaignMap = mgr != null && mgr.Phase == BattlePhase.CampaignMap;
            bool isActive = isSetup || isCampaignMap;

            if (!isActive)
            {
                if (_wasCampaignPhaseActive)
                {
                    OnExitCampaignPhase();
                }
                return;
            }

            if (_cam == null) _cam = Camera.main;
            if (_cam == null) return;

            if (!_wasCampaignPhaseActive)
            {
                OnEnterCampaignPhase();
            }

            float dt = Time.unscaledDeltaTime;
            bool blockingModalOpen = OptionsMenuUI.IsOpen ||
                (CampaignManager.Instance != null && CampaignManager.Instance.HudUI != null && CampaignManager.Instance.HudUI.IsPauseMenuOpen);
            if (blockingModalOpen)
            {
                _isMiddleDragging = false;
                _rightPressStartedOnMap = false;
                _isRightDragging = false;
                _leftPressStartedOnMap = false;
                ApplySmoothCameraTransform(dt);
                return;
            }

            bool overUI = IsPointerOverUI();
            bool typingInInput = IsTypingInInputField();

            // 1. Keyboard WASD / Arrow / Edge panning (disabled while typing into text fields)
            if (!typingInInput)
            {
                HandleKeyboardPan(dt, overUI);
            }

            // 2. Middle-mouse & Right-drag panning + Left/Right world & fief click tracking
            HandleMousePanAndClicks(overUI, isCampaignMap);

            // 3. Scroll-to-cursor zoom
            if (!overUI)
            {
                HandleScrollZoom();
            }

            // 4. Smoothly damp camera position & orthographic size toward targets
            ApplySmoothCameraTransform(dt);

            // 5. Continuous hover picking & throttled world-cursor movement updates
            UpdateHoverPicking(overUI);

            // 6. CampaignMap-only simulation & map-mode hotkeys
            if (isCampaignMap && !typingInInput)
            {
                HandleCampaignHotkeys();
            }
        }

        private void OnEnterCampaignPhase()
        {
            _wasCampaignPhaseActive = true;
            _cam.orthographic = true;
            _cam.nearClipPlane = 0.1f;
            _cam.farClipPlane = 100f;
            _cam.clearFlags = CameraClearFlags.SolidColor;
            _cam.backgroundColor = OceanFrameColor;
            _cam.transform.rotation = Quaternion.identity;

            if (!_hasSavedCampaignCamera)
            {
                ResetOverview();
                _hasSavedCampaignCamera = true;
            }
            else
            {
                _targetZoom = Mathf.Clamp(_targetZoom, MinZoom, MaxZoom);
                _targetPos = ClampPosition(_targetPos, _targetZoom);
                _cam.orthographicSize = _targetZoom;
                _cam.transform.position = new Vector3(_targetPos.x, _targetPos.y, CameraZ);
            }
        }

        private void OnExitCampaignPhase()
        {
            _wasCampaignPhaseActive = false;
            _isMiddleDragging = false;
            _rightPressStartedOnMap = false;
            _isRightDragging = false;
            _leftPressStartedOnMap = false;
            _lastEmittedMouseWorldPos = new Vector2(-9999f, -9999f);

            if (_lastHoveredFiefId != 0)
            {
                _lastHoveredFiefId = 0;
                OnFiefHovered?.Invoke(0);
            }
        }

        private void HandleKeyboardPan(float dt, bool overUI)
        {
            GameSettingsData settings = GameSettingsStore.Current;
            Vector2 move = Vector2.zero;
            if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) move.y += 1f;
            if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) move.y -= 1f;
            if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) move.x -= 1f;
            if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) move.x += 1f;

            if (settings.edgeScrolling && Application.isFocused && !overUI && !IsDraggingPan)
            {
                const float margin = 16f;
                Vector3 mp = Input.mousePosition;
                if (mp.x >= 0f && mp.x <= Screen.width && mp.y >= 0f && mp.y <= Screen.height)
                {
                    if (mp.x <= margin) move.x -= 1f;
                    else if (mp.x >= Screen.width - margin) move.x += 1f;
                    if (mp.y <= margin) move.y -= 1f;
                    else if (mp.y >= Screen.height - margin) move.y += 1f;
                }
            }

            if (move.sqrMagnitude > 0.01f)
            {
                float speedBoost = (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)) ? 1.75f : 1f;
                float speed = _cam.orthographicSize * PanSpeedFactor * settings.cameraPanSpeed * speedBoost;
                _targetPos = ClampPosition(_targetPos + move.normalized * (speed * dt), _targetZoom);
            }
        }

        private void HandleMousePanAndClicks(bool overUI, bool allowRightClickAction)
        {
            // Middle-mouse drag (always pans)
            if (Input.GetMouseButtonDown(2) && !overUI)
            {
                _isMiddleDragging = true;
                _lastDragScreenPos = Input.mousePosition;
            }
            else if (Input.GetMouseButtonUp(2))
            {
                _isMiddleDragging = false;
            }

            if (_isMiddleDragging && Input.GetMouseButton(2))
            {
                ApplyScreenDragDelta(_lastDragScreenPos, Input.mousePosition);
                _lastDragScreenPos = Input.mousePosition;
            }

            // Right-mouse button: short click -> OnWorldRightClicked & OnFiefRightClicked; drag > threshold -> pan fallback
            if (Input.GetMouseButtonDown(1) && !overUI)
            {
                _rightPressStartedOnMap = true;
                _isRightDragging = false;
                _rightPressScreenPos = Input.mousePosition;
                _lastDragScreenPos = Input.mousePosition;
            }

            if (_rightPressStartedOnMap && Input.GetMouseButton(1))
            {
                if (!_isRightDragging)
                {
                    float dragDist = Vector2.Distance(_rightPressScreenPos, Input.mousePosition);
                    if (dragDist >= DragThresholdPixels)
                    {
                        _isRightDragging = true;
                        _lastDragScreenPos = Input.mousePosition;
                    }
                }
                else
                {
                    ApplyScreenDragDelta(_lastDragScreenPos, Input.mousePosition);
                    _lastDragScreenPos = Input.mousePosition;
                }
            }

            if (Input.GetMouseButtonUp(1))
            {
                if (_rightPressStartedOnMap && !_isRightDragging && !overUI && allowRightClickAction)
                {
                    Vector3 wp3 = _cam.ScreenToWorldPoint(Input.mousePosition);
                    Vector2 worldPos = new Vector2(wp3.x, wp3.y);
                    int clickedFief = _renderer != null ? _renderer.GetFiefAtWorldPos(worldPos) : 0;
                    int clickedArmyLordId = ArmyPickerCallback != null ? ArmyPickerCallback(worldPos) : -1;

                    OnWorldRightClicked?.Invoke(worldPos, clickedFief, clickedArmyLordId);
                    OnFiefRightClicked?.Invoke(clickedFief);
                }
                _rightPressStartedOnMap = false;
                _isRightDragging = false;
            }

            // Left-mouse click -> OnFiefClicked
            if (Input.GetMouseButtonDown(0) && !overUI)
            {
                _leftPressStartedOnMap = true;
                _leftPressScreenPos = Input.mousePosition;
            }

            if (Input.GetMouseButtonUp(0))
            {
                if (_leftPressStartedOnMap && !overUI)
                {
                    float moveDist = Vector2.Distance(_leftPressScreenPos, Input.mousePosition);
                    if (moveDist <= ClickMaxDragPixels)
                    {
                        int clickedFief = PickFiefAtScreenPos(Input.mousePosition);
                        OnFiefClicked?.Invoke(clickedFief);
                    }
                }
                _leftPressStartedOnMap = false;
            }
        }

        private void ApplyScreenDragDelta(Vector3 prevScreen, Vector3 curScreen)
        {
            Vector3 prevWorld = _cam.ScreenToWorldPoint(prevScreen);
            Vector3 curWorld = _cam.ScreenToWorldPoint(curScreen);
            Vector2 delta = new Vector2(prevWorld.x - curWorld.x, prevWorld.y - curWorld.y);

            Vector2 nextPos = ClampPosition(new Vector2(_cam.transform.position.x, _cam.transform.position.y) + delta, _cam.orthographicSize);
            _cam.transform.position = new Vector3(nextPos.x, nextPos.y, CameraZ);
            _targetPos = ClampPosition(_targetPos + delta, _targetZoom);
        }

        private void HandleScrollZoom()
        {
            float scroll = Input.mouseScrollDelta.y;
            if (Mathf.Abs(scroll) <= 0.01f) return;

            GameSettingsData settings = GameSettingsStore.Current;
            float adjustedScroll = scroll * (settings.invertZoom ? -1f : 1f) * settings.cameraZoomSensitivity;

            float screenW = Mathf.Max(1f, Screen.width);
            float screenH = Mathf.Max(1f, Screen.height);
            Vector2 norm = new Vector2(
                (Input.mousePosition.x / screenW - 0.5f) * 2f,
                (Input.mousePosition.y / screenH - 0.5f) * 2f);

            float aspect = _cam.aspect;
            float oldZoom = _targetZoom;
            float newZoom = Mathf.Clamp(oldZoom * Mathf.Pow(0.84f, adjustedScroll), MinZoom, MaxZoom);
            if (Mathf.Abs(newZoom - oldZoom) < 0.0001f) return;

            // Anchor the world position directly beneath the cursor across the zoom step
            Vector2 worldUnderCursor = _targetPos + new Vector2(norm.x * oldZoom * aspect, norm.y * oldZoom);
            _targetZoom = newZoom;
            _targetPos = ClampPosition(
                worldUnderCursor - new Vector2(norm.x * newZoom * aspect, norm.y * newZoom),
                newZoom);
        }

        private void ApplySmoothCameraTransform(float dt)
        {
            float t = 1f - Mathf.Exp(-SmoothDampRate * Mathf.Min(dt, 0.1f));

            float nextZoom = Mathf.Lerp(_cam.orthographicSize, _targetZoom, t);
            if (Mathf.Abs(nextZoom - _targetZoom) < 0.005f) nextZoom = _targetZoom;
            _cam.orthographicSize = nextZoom;

            Vector2 curPos = new Vector2(_cam.transform.position.x, _cam.transform.position.y);
            Vector2 clampedTarget = ClampPosition(_targetPos, nextZoom);
            _targetPos = ClampPosition(_targetPos, _targetZoom);

            Vector2 nextPos = Vector2.Lerp(curPos, clampedTarget, t);
            if ((nextPos - clampedTarget).sqrMagnitude < 0.0004f) nextPos = clampedTarget;
            nextPos = ClampPosition(nextPos, nextZoom);

            _cam.transform.position = new Vector3(nextPos.x, nextPos.y, CameraZ);
        }

        private void UpdateHoverPicking(bool overUI)
        {
            if (overUI)
            {
                if (_lastHoveredFiefId != 0)
                {
                    _lastHoveredFiefId = 0;
                    OnFiefHovered?.Invoke(0);
                }
                return;
            }

            Vector3 wp = _cam.ScreenToWorldPoint(Input.mousePosition);
            MouseWorldPos = new Vector2(wp.x, wp.y);

            if ((MouseWorldPos - _lastEmittedMouseWorldPos).sqrMagnitude >= MouseWorldMoveEmitThreshold * MouseWorldMoveEmitThreshold)
            {
                _lastEmittedMouseWorldPos = MouseWorldPos;
                OnMouseWorldMoved?.Invoke(MouseWorldPos);
            }

            int fiefId = _renderer != null ? _renderer.GetFiefAtWorldPos(MouseWorldPos) : 0;
            if (fiefId != _lastHoveredFiefId)
            {
                _lastHoveredFiefId = fiefId;
                OnFiefHovered?.Invoke(fiefId);
            }
        }

        private int PickFiefAtScreenPos(Vector3 screenPos)
        {
            if (_cam == null || _renderer == null) return 0;
            Vector3 wp = _cam.ScreenToWorldPoint(screenPos);
            return _renderer.GetFiefAtWorldPos(new Vector2(wp.x, wp.y));
        }

        private void HandleCampaignHotkeys()
        {
            if (Input.GetKeyDown(KeyCode.Space))
            {
                OnPauseToggleRequested?.Invoke();
            }

            if (Input.GetKeyDown(KeyCode.Alpha1) || Input.GetKeyDown(KeyCode.Keypad1))
                OnSpeedRequested?.Invoke(1);
            else if (Input.GetKeyDown(KeyCode.Alpha2) || Input.GetKeyDown(KeyCode.Keypad2))
                OnSpeedRequested?.Invoke(2);
            else if (Input.GetKeyDown(KeyCode.Alpha3) || Input.GetKeyDown(KeyCode.Keypad3))
                OnSpeedRequested?.Invoke(3);
            else if (Input.GetKeyDown(KeyCode.Alpha4) || Input.GetKeyDown(KeyCode.Keypad4))
                OnSpeedRequested?.Invoke(4);

            if (Input.GetKeyDown(KeyCode.F1))
                OnViewRequested?.Invoke(CampaignMapView.Campaign);
            else if (Input.GetKeyDown(KeyCode.F2))
                OnViewRequested?.Invoke(CampaignMapView.Politics);
            else if (Input.GetKeyDown(KeyCode.F3))
                OnViewRequested?.Invoke(CampaignMapView.Economy);

            if (Input.GetKeyDown(KeyCode.Home))
            {
                OnFocusPlayerArmyRequested?.Invoke();
            }
        }

        public void FocusOnWorldPos(Vector2 pos, float? zoom = null)
        {
            if (zoom.HasValue)
            {
                _targetZoom = Mathf.Clamp(zoom.Value, MinZoom, MaxZoom);
            }
            _targetPos = ClampPosition(pos, _targetZoom);
            _hasSavedCampaignCamera = true;
        }

        public void FocusOnFief(int fiefId, float? zoom = null)
        {
            if (fiefId <= 0) return;

            Vector2 pos;
            if (_renderer != null && _renderer.TryGetFiefWorldPos(fiefId, out pos))
            {
                float nextZoom = zoom.HasValue ? zoom.Value : Mathf.Min(_targetZoom, 14f);
                FocusOnWorldPos(pos, nextZoom);
                return;
            }

            if (_world != null)
            {
                CongiaFiefDef def = _world.GetFief(fiefId);
                if (def != null)
                {
                    float nextZoom = zoom.HasValue ? zoom.Value : Mathf.Min(_targetZoom, 14f);
                    FocusOnWorldPos(new Vector2(def.worldX, def.worldY), nextZoom);
                }
            }
        }

        public void FocusOnKingdom(int kingdomId)
        {
            if (kingdomId <= 0) return;

            Vector2 pos;
            if (_renderer != null)
            {
                pos = _renderer.GetKingdomCentroid(kingdomId);
                FocusOnWorldPos(pos, 28f);
                return;
            }

            if (_world != null)
            {
                CongiaKingdomDef kDef = _world.GetKingdom(kingdomId);
                if (kDef != null && kDef.capitalFiefId > 0)
                {
                    FocusOnFief(kDef.capitalFiefId, 28f);
                }
            }
        }

        public void ResetOverview()
        {
            if (_cam == null) _cam = Camera.main;

            float totalW = _worldWidth + WorldMapRenderer.FrameMargin * 2f;
            float totalH = _worldHeight + WorldMapRenderer.FrameMargin * 2f;
            float fitH = totalH * 0.51f;
            float aspect = _cam != null ? Mathf.Max(1.0f, _cam.aspect) : (16f / 9f);
            float fitW = (totalW * 0.51f) / aspect;
            float overviewZoom = Mathf.Clamp(Mathf.Max(fitH, fitW), MinZoom, MaxZoom);

            _targetZoom = overviewZoom;
            _targetPos = new Vector2(_worldWidth * 0.5f, _worldHeight * 0.5f);
            _hasSavedCampaignCamera = true;

            if (_cam != null && _wasCampaignPhaseActive)
            {
                _cam.orthographicSize = _targetZoom;
                _cam.transform.position = new Vector3(_targetPos.x, _targetPos.y, CameraZ);
            }
        }

        private Vector2 ClampPosition(Vector2 pos, float orthoSize)
        {
            float aspect = _cam != null ? Mathf.Max(0.8f, _cam.aspect) : (16f / 9f);
            float halfH = orthoSize;
            float halfW = orthoSize * aspect;

            // Cover full ornate cartographic surround frame [-8..worldWidth+8] x [-8..worldHeight+8] with slight breathing room
            float frameMinX = -WorldMapRenderer.FrameMargin - 6f;
            float frameMaxX = _worldWidth + WorldMapRenderer.FrameMargin + 6f;
            float frameMinY = -WorldMapRenderer.FrameMargin - 5f;
            float frameMaxY = _worldHeight + WorldMapRenderer.FrameMargin + 5f;

            float minX = frameMinX + halfW;
            float maxX = frameMaxX - halfW;
            if (minX > maxX)
            {
                pos.x = _worldWidth * 0.5f;
            }
            else
            {
                pos.x = Mathf.Clamp(pos.x, minX, maxX);
            }

            float minY = frameMinY + halfH;
            float maxY = frameMaxY - halfH;
            if (minY > maxY)
            {
                pos.y = _worldHeight * 0.5f;
            }
            else
            {
                pos.y = Mathf.Clamp(pos.y, minY, maxY);
            }

            return pos;
        }

        private static bool IsPointerOverUI()
        {
            return EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
        }

        private static bool IsTypingInInputField()
        {
            return CampaignInputGuard.IsTypingInInputField();
        }
    }
}
