using UnityEngine;

namespace WarGame
{
    /// <summary>
    /// 2D orthographic tactical camera controller with WASD/Arrow pan,
    /// middle-mouse drag, scroll zoom, and Commander focus shortcut.
    /// </summary>
    public class CameraController2D : MonoBehaviour
    {
        private Camera _cam;
        private Vector3 _lastMousePos;
        private bool _isDraggingPan;
        private BattlePhase _lastPhase = BattlePhase.MainMenu;

        public float MinZoom = 10f;
        public float MaxZoom = 84f;

        public void Initialize()
        {
            _cam = Camera.main;
            if (_cam == null)
            {
                GameObject camGo = new GameObject("Main Camera");
                camGo.tag = "MainCamera";
                _cam = camGo.AddComponent<Camera>();
                camGo.AddComponent<AudioListener>();
            }

            ResetToTacticalView();
        }

        public void ResetToTacticalView()
        {
            if (_cam == null) _cam = Camera.main;
            if (_cam == null) return;
            _cam.orthographic = true;

            float aspect = _cam.aspect > 0.1f ? _cam.aspect : (16f / 9f);
            float fitH = (BattlefieldMap.MapWidth * 0.5f) / (aspect * 0.64f);
            float fitV = ((BattlefieldMap.MapHeight + 10f) * 0.5f) / 0.76f;
            _cam.orthographicSize = Mathf.Clamp(Mathf.Max(fitH, fitV), 52f, MaxZoom);

            _cam.nearClipPlane = 0.1f;
            _cam.farClipPlane = 100f;
            _cam.clearFlags = CameraClearFlags.SolidColor;
            _cam.backgroundColor = new Color(0.11f, 0.09f, 0.07f, 1f);
            _cam.transform.position = new Vector3(BattlefieldMap.MapWidth * 0.5f, BattlefieldMap.MapHeight * 0.5f - 1.5f, -20f);
            _cam.transform.rotation = Quaternion.identity;
            _isDraggingPan = false;
        }

        private void Update()
        {
            if (_cam == null) return;
            BattleManager mgr = BattleManager.Instance;
            if (mgr != null)
            {
                bool wasCampaign = _lastPhase == BattlePhase.CampaignSetup || _lastPhase == BattlePhase.CampaignMap;
                bool isCampaign = mgr.Phase == BattlePhase.CampaignSetup || mgr.Phase == BattlePhase.CampaignMap;
                if (wasCampaign && !isCampaign)
                {
                    ResetToTacticalView();
                }
                _lastPhase = mgr.Phase;

                if (isCampaign ||
                    mgr.Phase == BattlePhase.MainMenu ||
                    mgr.Phase == BattlePhase.PresetSelect ||
                    mgr.Phase == BattlePhase.ArmyCreator ||
                    mgr.Phase == BattlePhase.SkillTree)
                {
                    _isDraggingPan = false;
                    return;
                }
            }

            if (OptionsMenuUI.IsOpen || Campaign.CampaignInputGuard.IsTypingInInputField())
            {
                _isDraggingPan = false;
                return;
            }

            GameSettingsData settings = GameSettingsStore.Current;
            float dt = Time.unscaledDeltaTime;
            float panSpeed = _cam.orthographicSize * 1.15f * settings.cameraPanSpeed;

            Vector2 move = Vector2.zero;
            if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) move.y += 1f;
            if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) move.y -= 1f;
            if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) move.x -= 1f;
            if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) move.x += 1f;

            if (settings.edgeScrolling && Application.isFocused && !_isDraggingPan &&
                (UnityEngine.EventSystems.EventSystem.current == null || !UnityEngine.EventSystems.EventSystem.current.IsPointerOverGameObject()))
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
                Vector3 p = _cam.transform.position + (Vector3)(move.normalized * panSpeed * dt);
                _cam.transform.position = ClampPosition(p);
            }

            if (Input.GetMouseButtonDown(2))
            {
                _isDraggingPan = true;
                _lastMousePos = Input.mousePosition;
            }
            else if (Input.GetMouseButtonUp(2))
            {
                _isDraggingPan = false;
            }

            if (_isDraggingPan && Input.GetMouseButton(2))
            {
                Vector3 prevWorld = _cam.ScreenToWorldPoint(_lastMousePos);
                Vector3 curWorld = _cam.ScreenToWorldPoint(Input.mousePosition);
                Vector3 delta = prevWorld - curWorld;
                delta.z = 0f;
                _cam.transform.position = ClampPosition(_cam.transform.position + delta);
                _lastMousePos = Input.mousePosition;
            }

            float scroll = Input.mouseScrollDelta.y;
            if (Mathf.Abs(scroll) > 0.01f)
            {
                float dir = settings.invertZoom ? -1f : 1f;
                float step = scroll * dir * 2.5f * settings.cameraZoomSensitivity;
                _cam.orthographicSize = Mathf.Clamp(_cam.orthographicSize - step, MinZoom, MaxZoom);
            }

            if (Input.GetKeyDown(KeyCode.Home) || Input.GetKeyDown(KeyCode.Tab))
            {
                FocusOnCommander();
            }
        }

        public void FocusOnCommander()
        {
            BattleManager mgr = BattleManager.Instance;
            if (mgr == null) return;
            Squad cmd = mgr.GetCommander(Faction.Player);
            if (cmd != null)
            {
                FocusOn(cmd.Position);
            }
        }

        public void FocusOn(Vector2 pos)
        {
            if (_cam == null) return;
            _cam.transform.position = ClampPosition(new Vector3(pos.x, pos.y, -20f));
        }

        private static Vector3 ClampPosition(Vector3 p)
        {
            p.x = Mathf.Clamp(p.x, -12f, BattlefieldMap.MapWidth + 12f);
            p.y = Mathf.Clamp(p.y, -12f, BattlefieldMap.MapHeight + 14f);
            p.z = -20f;
            return p;
        }
    }
}
