using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

namespace WarGame
{
    /// <summary>
    /// Handles tactical unit selection, deployment dragging, box selection,
    /// stance hotkeys, pause toggle, and right-click-drag facing orders.
    /// </summary>
    public class BattleInputController : MonoBehaviour
    {
        public OrderStance ActiveStance { get; set; } = OrderStance.Hold;
        public SquadOrderType ActiveAreaOrderMode { get; set; } = SquadOrderType.MoveOrAttack;
        public Vector2 MouseWorldPos { get; private set; }

        private bool _isLeftDragging;
        private Vector2 _leftStartScreen;
        private Vector2 _leftStartWorld;
        private Squad _deployDraggedSquad;
        private Vector2 _deployDragOriginalPos;
        private bool _deployDragInvalid;

        private bool _isRightDragging;
        private Vector2 _rightStartWorld;
        private int _rightTargetEnemyId = -1;
        private bool _isDrawingCustomPath;
        private bool _isDrawingArea;
        private readonly List<Vector2> _drawnPath = new List<Vector2>(64);
        private readonly List<Vector2> _drawnArea = new List<Vector2>(64);

        private LineRenderer _boxSelectLine;
        private LineRenderer _facingDragLine;
        private LineRenderer _areaDrawLine;
        private SpriteRenderer _facingDragGhost;

        public void Initialize()
        {
            _boxSelectLine = CreateOverlayLine("BoxSelectLine", new Color(0.95f, 0.85f, 0.35f, 0.90f), 0.14f, 40);
            _boxSelectLine.loop = true;

            _facingDragLine = CreateOverlayLine("FacingDragLine", new Color(1f, 0.88f, 0.35f, 0.92f), 0.18f, 40);

            _areaDrawLine = CreateOverlayLine("AreaDrawLine", new Color(0.95f, 0.45f, 0.25f, 0.92f), 0.20f, 41);
            _areaDrawLine.loop = true;

            GameObject ghost = new GameObject("FacingDragGhost");
            ghost.transform.SetParent(transform, false);
            ghost.transform.localScale = new Vector3(1.8f, 2.0f, 1f);
            _facingDragGhost = ghost.AddComponent<SpriteRenderer>();
            _facingDragGhost.sprite = ProceduralArt.GetUnitCounterSprite();
            _facingDragGhost.color = new Color(1f, 0.88f, 0.35f, 0.42f);
            _facingDragGhost.sortingOrder = 39;
            ghost.SetActive(false);
        }

        private LineRenderer CreateOverlayLine(string name, Color color, float width, int sortOrder)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(transform, false);
            LineRenderer lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.material = new Material(Shader.Find("Sprites/Default"));
            lr.startColor = color;
            lr.endColor = color;
            lr.startWidth = width;
            lr.endWidth = width;
            lr.sortingOrder = sortOrder;
            lr.enabled = false;
            return lr;
        }

        private void Update()
        {
            BattleManager mgr = BattleManager.Instance;
            Camera cam = Camera.main;
            if (mgr == null || cam == null) return;

            if (mgr.Phase == BattlePhase.MainMenu ||
                mgr.Phase == BattlePhase.PresetSelect ||
                mgr.Phase == BattlePhase.ArmyCreator ||
                mgr.Phase == BattlePhase.SkillTree ||
                mgr.Phase == BattlePhase.CampaignSetup ||
                mgr.Phase == BattlePhase.CampaignMap)
            {
                _boxSelectLine.enabled = false;
                _facingDragLine.enabled = false;
                if (_areaDrawLine != null) _areaDrawLine.enabled = false;
                _facingDragGhost.gameObject.SetActive(false);
                _isLeftDragging = false;
                _isRightDragging = false;
                _isDrawingCustomPath = false;
                _isDrawingArea = false;
                _deployDraggedSquad = null;
                _drawnPath.Clear();
                _drawnArea.Clear();
                return;
            }

            Vector3 mWorld = cam.ScreenToWorldPoint(Input.mousePosition);
            MouseWorldPos = new Vector2(mWorld.x, mWorld.y);

            HandleHotkeys(mgr);

            bool pointerOverUI = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();

            HandleLeftMouse(mgr, pointerOverUI);
            HandleRightMouse(mgr, pointerOverUI);
        }

        private void HandleHotkeys(BattleManager mgr)
        {
            if (Campaign.CampaignInputGuard.IsTypingInInputField()) return;

            if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (OptionsMenuUI.IsOpen)
                {
                    OptionsMenuUI.Instance.Close();
                    return;
                }

                if (ActiveAreaOrderMode != SquadOrderType.MoveOrAttack || _isDrawingArea)
                {
                    ActiveAreaOrderMode = SquadOrderType.MoveOrAttack;
                    _isDrawingArea = false;
                    _drawnArea.Clear();
                    if (_areaDrawLine != null) _areaDrawLine.enabled = false;
                    return;
                }

                BattleHUD hud = Object.FindAnyObjectByType<BattleHUD>();
                if (hud != null)
                {
                    hud.TogglePauseMenu();
                }
                return;
            }

            BattleHUD activeHud = Object.FindAnyObjectByType<BattleHUD>();
            if (OptionsMenuUI.IsOpen || (activeHud != null && activeHud.IsPauseMenuOpen))
                return;

            if (Input.GetKeyDown(KeyCode.Space) && mgr.Phase == BattlePhase.Battle)
            {
                mgr.ToggleBattlePause();
            }
            if (Input.GetKeyDown(KeyCode.Alpha1)) { ActiveStance = OrderStance.Hold; ActiveAreaOrderMode = SquadOrderType.MoveOrAttack; }
            if (Input.GetKeyDown(KeyCode.Alpha2)) { ActiveStance = OrderStance.Advance; ActiveAreaOrderMode = SquadOrderType.MoveOrAttack; }
            if (Input.GetKeyDown(KeyCode.Alpha3))
            {
                ActiveStance = OrderStance.Retreat;
                ActiveAreaOrderMode = SquadOrderType.MoveOrAttack;
                if (mgr.Phase == BattlePhase.Battle && mgr.SelectedSquads.Count > 0)
                {
                    mgr.IssuePlayerRetreatOrders(mgr.SelectedSquads);
                }
            }
            if (Input.GetKeyDown(KeyCode.Alpha4) && mgr.Phase == BattlePhase.Battle)
            {
                ActiveAreaOrderMode = ActiveAreaOrderMode == SquadOrderType.SearchAndDestroy
                    ? SquadOrderType.MoveOrAttack
                    : SquadOrderType.SearchAndDestroy;
            }
            if (Input.GetKeyDown(KeyCode.Alpha5) && mgr.Phase == BattlePhase.Battle)
            {
                ActiveAreaOrderMode = ActiveAreaOrderMode == SquadOrderType.AreaProtection
                    ? SquadOrderType.MoveOrAttack
                    : SquadOrderType.AreaProtection;
            }
            if (Input.GetKeyDown(KeyCode.X)) mgr.RequestSplitSelectedSquads();
            if (Input.GetKeyDown(KeyCode.M)) mgr.RequestMergeSelectedSquads();
        }

        private List<TacticalDisciplineRules.FootprintEntry> GatherDeployFootprints(BattleManager mgr, int ignoreSquadId)
        {
            var list = new List<TacticalDisciplineRules.FootprintEntry>(mgr.Squads.Count);
            for (int i = 0; i < mgr.Squads.Count; i++)
            {
                Squad s = mgr.Squads[i];
                if (s == null || s.Faction != Faction.Player || !s.IsAlive || s.HasEscapedBorder || s.SquadId == ignoreSquadId)
                    continue;
                list.Add(new TacticalDisciplineRules.FootprintEntry(s.SquadId, s.Position, s.HitRadius));
            }
            return list;
        }

        private void HandleLeftMouse(BattleManager mgr, bool pointerOverUI)
        {
            if (Input.GetMouseButtonDown(0) && !pointerOverUI)
            {
                _isLeftDragging = true;
                _leftStartScreen = Input.mousePosition;
                _leftStartWorld = MouseWorldPos;

                if (mgr.Phase == BattlePhase.Deployment)
                {
                    _deployDraggedSquad = FindPlayerSquadAt(mgr, _leftStartWorld, true);
                    if (_deployDraggedSquad != null)
                    {
                        _deployDragOriginalPos = _deployDraggedSquad.Position;
                        _deployDragInvalid = false;
                        mgr.SelectSingleSquad(_deployDraggedSquad);
                    }
                }
            }

            if (_isLeftDragging && Input.GetMouseButton(0))
            {
                if (mgr.Phase == BattlePhase.Deployment && _deployDraggedSquad != null)
                {
                    Rect r = BattlefieldMap.PlayerDeployRect;
                    Vector2 clamped = new Vector2(
                        Mathf.Clamp(MouseWorldPos.x, r.xMin + 1.5f, r.xMax - 1.5f),
                        Mathf.Clamp(MouseWorldPos.y, r.yMin + 1.5f, r.yMax - 1.5f));
                    bool passable = mgr.Map == null || mgr.Map.IsPassable(clamped);
                    List<TacticalDisciplineRules.FootprintEntry> others = GatherDeployFootprints(mgr, _deployDraggedSquad.SquadId);
                    bool clear = TacticalDisciplineRules.IsFootprintClear(clamped, _deployDraggedSquad.HitRadius, others, _deployDraggedSquad.SquadId);
                    _deployDraggedSquad.Position = clamped;
                    _deployDragInvalid = !passable || !clear;
                    mgr.SetSquadPlacementInvalid(_deployDraggedSquad.SquadId, _deployDragInvalid);
                }
                else if (Vector2.Distance(_leftStartScreen, Input.mousePosition) > 10f)
                {
                    DrawBoxSelection(_leftStartWorld, MouseWorldPos);
                }
            }

            if (_isLeftDragging && Input.GetMouseButtonUp(0))
            {
                _boxSelectLine.enabled = false;
                bool wasBox = Vector2.Distance(_leftStartScreen, Input.mousePosition) > 10f;

                if (mgr.Phase == BattlePhase.Deployment)
                {
                    if (_deployDraggedSquad != null)
                    {
                        if (_deployDragInvalid)
                        {
                            List<TacticalDisciplineRules.FootprintEntry> others = GatherDeployFootprints(mgr, _deployDraggedSquad.SquadId);
                            bool found = TacticalDisciplineRules.FindNearestValidSlot(
                                _deployDraggedSquad.Position,
                                _deployDraggedSquad.HitRadius,
                                BattlefieldMap.PlayerDeployRect,
                                others,
                                _deployDraggedSquad.SquadId,
                                mgr.Map != null ? (System.Func<Vector2, bool>)mgr.Map.IsPassable : null,
                                out Vector2 snappedSlot);
                            _deployDraggedSquad.Position = found ? snappedSlot : _deployDragOriginalPos;
                        }
                        mgr.SetSquadPlacementInvalid(_deployDraggedSquad.SquadId, false);
                        _deployDragInvalid = false;
                    }
                    else
                    {
                        if (wasBox)
                            SelectPlayerSquadsInBox(mgr, _leftStartWorld, MouseWorldPos);
                        else
                            SelectOrDeselectSingle(mgr, MouseWorldPos);
                    }
                    _deployDraggedSquad = null;
                }
                else
                {
                    if (wasBox)
                        SelectPlayerSquadsInBox(mgr, _leftStartWorld, MouseWorldPos);
                    else
                        SelectOrDeselectSingle(mgr, MouseWorldPos);
                }

                _isLeftDragging = false;
            }
        }

        private void HandleRightMouse(BattleManager mgr, bool pointerOverUI)
        {
            if (Input.GetMouseButtonDown(1) && !pointerOverUI)
            {
                if (mgr.SelectedSquads.Count == 0) return;

                _isRightDragging = true;
                _rightStartWorld = MouseWorldPos;
                _rightTargetEnemyId = -1;

                bool areaModeActive = mgr.Phase == BattlePhase.Battle &&
                                      (ActiveAreaOrderMode == SquadOrderType.SearchAndDestroy ||
                                       ActiveAreaOrderMode == SquadOrderType.AreaProtection);
                if (areaModeActive)
                {
                    _isDrawingArea = true;
                    _drawnArea.Clear();
                    _drawnArea.Add(_rightStartWorld);
                    _isDrawingCustomPath = false;
                    _drawnPath.Clear();
                    if (_areaDrawLine != null)
                    {
                        Color col = ActiveAreaOrderMode == SquadOrderType.SearchAndDestroy
                            ? new Color(0.96f, 0.45f, 0.25f, 0.92f)
                            : new Color(0.32f, 0.85f, 0.92f, 0.92f);
                        _areaDrawLine.startColor = col;
                        _areaDrawLine.endColor = col;
                    }
                    return;
                }

                if (mgr.Phase == BattlePhase.Battle)
                {
                    SquadReport enemyRep = FindEnemyReportAt(mgr, _rightStartWorld);
                    if (enemyRep != null)
                    {
                        _rightTargetEnemyId = enemyRep.squadId;
                    }
                }

                _isDrawingCustomPath = mgr.Phase == BattlePhase.Battle &&
                                       mgr.Skills != null &&
                                       mgr.Skills.HasCustomPathDrawing &&
                                       _rightTargetEnemyId < 0;
                _drawnPath.Clear();
                if (_isDrawingCustomPath)
                {
                    _drawnPath.Add(_rightStartWorld);
                }
            }

            if (_isRightDragging && Input.GetMouseButton(1))
            {
                if (_isDrawingArea)
                {
                    Vector2 lastPt = _drawnArea[_drawnArea.Count - 1];
                    if (Vector2.Distance(MouseWorldPos, lastPt) >= 1.2f && _drawnArea.Count < 64)
                    {
                        _drawnArea.Add(MouseWorldPos);
                    }
                    UpdateAreaDrawPreview(_drawnArea, _rightStartWorld, MouseWorldPos);
                    return;
                }

                if (_isDrawingCustomPath)
                {
                    Vector2 lastPt = _drawnPath[_drawnPath.Count - 1];
                    if (Vector2.Distance(MouseWorldPos, lastPt) >= 1.5f && _drawnPath.Count < 64)
                    {
                        _drawnPath.Add(MouseWorldPos);
                    }

                    float strokeSpan = Vector2.Distance(MouseWorldPos, _rightStartWorld);
                    if (_drawnPath.Count >= 2 || strokeSpan > 1.8f)
                    {
                        bool appendTip = Vector2.Distance(MouseWorldPos, _drawnPath[_drawnPath.Count - 1]) >= 0.4f;
                        int vCount = _drawnPath.Count + (appendTip ? 1 : 0);
                        _facingDragLine.enabled = true;
                        _facingDragLine.positionCount = vCount;
                        for (int i = 0; i < _drawnPath.Count; i++)
                        {
                            _facingDragLine.SetPosition(i, new Vector3(_drawnPath[i].x, _drawnPath[i].y, -0.4f));
                        }
                        if (appendTip)
                        {
                            _facingDragLine.SetPosition(vCount - 1, new Vector3(MouseWorldPos.x, MouseWorldPos.y, -0.4f));
                        }

                        Vector2 tip = appendTip ? MouseWorldPos : _drawnPath[_drawnPath.Count - 1];
                        Vector2 prev = appendTip ? _drawnPath[_drawnPath.Count - 1] : _drawnPath[Mathf.Max(0, _drawnPath.Count - 2)];
                        Vector2 endDir = tip - prev;
                        if (endDir.sqrMagnitude > 0.01f)
                        {
                            float endDeg = Mathf.Atan2(endDir.y, endDir.x) * Mathf.Rad2Deg;
                            _facingDragGhost.gameObject.SetActive(true);
                            _facingDragGhost.transform.position = new Vector3(tip.x, tip.y, -0.35f);
                            _facingDragGhost.transform.rotation = Quaternion.Euler(0f, 0f, endDeg);
                        }
                    }
                    else
                    {
                        _facingDragLine.enabled = false;
                        _facingDragGhost.gameObject.SetActive(false);
                    }
                }
                else
                {
                    Vector2 delta = MouseWorldPos - _rightStartWorld;
                    if (delta.magnitude > 1.3f)
                    {
                        float deg = Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg;
                        _facingDragLine.enabled = true;
                        _facingDragLine.positionCount = 2;
                        _facingDragLine.SetPosition(0, new Vector3(_rightStartWorld.x, _rightStartWorld.y, -0.4f));
                        _facingDragLine.SetPosition(1, new Vector3(MouseWorldPos.x, MouseWorldPos.y, -0.4f));

                        _facingDragGhost.gameObject.SetActive(true);
                        _facingDragGhost.transform.position = new Vector3(_rightStartWorld.x, _rightStartWorld.y, -0.35f);
                        _facingDragGhost.transform.rotation = Quaternion.Euler(0f, 0f, deg);
                    }
                    else
                    {
                        _facingDragLine.enabled = false;
                        _facingDragGhost.gameObject.SetActive(false);
                    }
                }
            }

            if (_isRightDragging && Input.GetMouseButtonUp(1))
            {
                _facingDragLine.enabled = false;
                if (_areaDrawLine != null) _areaDrawLine.enabled = false;
                _facingDragGhost.gameObject.SetActive(false);
                _isRightDragging = false;

                if (_isDrawingArea)
                {
                    if (_drawnArea.Count > 0 && Vector2.Distance(MouseWorldPos, _drawnArea[_drawnArea.Count - 1]) >= 0.4f)
                        _drawnArea.Add(MouseWorldPos);

                    List<Vector2> finalPoly = FinalizeDrawnArea(_drawnArea, _rightStartWorld, MouseWorldPos);
                    if (finalPoly.Count >= 3)
                    {
                        mgr.IssuePlayerAreaOrders(mgr.SelectedSquads, ActiveAreaOrderMode, finalPoly);
                        if (!Input.GetKey(KeyCode.LeftShift) && !Input.GetKey(KeyCode.RightShift))
                        {
                            ActiveAreaOrderMode = SquadOrderType.MoveOrAttack;
                        }
                    }

                    _isDrawingArea = false;
                    _drawnArea.Clear();
                    return;
                }

                if (_isDrawingCustomPath)
                {
                    if (_drawnPath.Count > 0 && Vector2.Distance(MouseWorldPos, _drawnPath[_drawnPath.Count - 1]) >= 0.5f)
                        _drawnPath.Add(MouseWorldPos);

                    float totalLen = 0f;
                    for (int i = 1; i < _drawnPath.Count; i++)
                        totalLen += Vector2.Distance(_drawnPath[i - 1], _drawnPath[i]);

                    if (totalLen >= 2.2f && _drawnPath.Count >= 2)
                    {
                        var simplified = SimplifyCustomPath(_drawnPath, mgr.SelectedSquads[0].Position);
                        Vector2 tip = simplified[simplified.Count - 1];
                        Vector2 prev = simplified.Count >= 2 ? simplified[simplified.Count - 2] : mgr.SelectedSquads[0].Position;
                        Vector2 tan = tip - prev;
                        float finalDeg = tan.sqrMagnitude > 0.01f
                            ? Mathf.Atan2(tan.y, tan.x) * Mathf.Rad2Deg
                            : mgr.SelectedSquads[0].HeadingDeg;
                        mgr.IssuePlayerCustomPathOrders(mgr.SelectedSquads, simplified, finalDeg, ActiveStance);
                    }
                    else
                    {
                        mgr.IssuePlayerOrders(mgr.SelectedSquads, _rightStartWorld, 0f, false, ActiveStance, _rightTargetEnemyId);
                    }

                    _isDrawingCustomPath = false;
                    _drawnPath.Clear();
                    return;
                }

                Vector2 delta = MouseWorldPos - _rightStartWorld;
                bool hasCustomFacing = delta.magnitude > 1.3f;
                float facingDeg = hasCustomFacing ? Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg : 0f;

                if (mgr.Phase == BattlePhase.Deployment)
                {
                    Vector2 lookDir = hasCustomFacing ? delta : (_rightStartWorld - mgr.SelectedSquads[0].Position);
                    if (lookDir.sqrMagnitude > 0.2f)
                    {
                        float deg = Mathf.Atan2(lookDir.y, lookDir.x) * Mathf.Rad2Deg;
                        for (int i = 0; i < mgr.SelectedSquads.Count; i++)
                        {
                            mgr.SelectedSquads[i].HeadingDeg = deg;
                        }
                    }
                }
                else if (mgr.Phase == BattlePhase.Battle)
                {
                    OrderStance stanceToUse = ActiveStance;
                    if (_rightTargetEnemyId >= 0 && stanceToUse != OrderStance.Retreat)
                    {
                        stanceToUse = OrderStance.Advance;
                        hasCustomFacing = false;
                    }

                    mgr.IssuePlayerOrders(mgr.SelectedSquads, _rightStartWorld, facingDeg, hasCustomFacing, stanceToUse, _rightTargetEnemyId);
                }
            }
        }

        private void UpdateAreaDrawPreview(List<Vector2> raw, Vector2 start, Vector2 current)
        {
            if (_areaDrawLine == null) return;
            float span = Vector2.Distance(start, current);
            if (raw.Count < 3 && span < 1.2f)
            {
                _areaDrawLine.enabled = false;
                return;
            }

            List<Vector2> preview = FinalizeDrawnArea(raw, start, current);
            if (preview.Count < 3)
            {
                _areaDrawLine.enabled = false;
                return;
            }

            _areaDrawLine.enabled = true;
            _areaDrawLine.positionCount = preview.Count;
            for (int i = 0; i < preview.Count; i++)
            {
                _areaDrawLine.SetPosition(i, new Vector3(preview[i].x, preview[i].y, -0.45f));
            }
        }

        private static List<Vector2> FinalizeDrawnArea(List<Vector2> raw, Vector2 start, Vector2 end)
        {
            var result = new List<Vector2>(32);
            if (raw == null || raw.Count == 0) return result;

            // Compute signed polygon area to tell a freehand loop apart from a straight box-drag
            float signedArea = 0f;
            if (raw.Count >= 3)
            {
                for (int i = 0; i < raw.Count; i++)
                {
                    Vector2 a = raw[i];
                    Vector2 b = raw[(i + 1) % raw.Count];
                    signedArea += a.x * b.y - b.x * a.y;
                }
                signedArea = Mathf.Abs(signedArea) * 0.5f;
            }

            if (raw.Count >= 4 && signedArea >= 14f)
            {
                Vector2 last = raw[0];
                result.Add(last);
                for (int i = 1; i < raw.Count; i++)
                {
                    if (result.Count >= 28) break;
                    if (Vector2.Distance(raw[i], last) >= 1.8f)
                    {
                        result.Add(raw[i]);
                        last = raw[i];
                    }
                }
                if (result.Count >= 3) return result;
                result.Clear();
            }

            // Fallback: build a neat rectangle spanning start-to-end (with minimum radius 3.0u)
            float minX = Mathf.Min(start.x, end.x);
            float maxX = Mathf.Max(start.x, end.x);
            float minY = Mathf.Min(start.y, end.y);
            float maxY = Mathf.Max(start.y, end.y);
            if (maxX - minX < 6.0f)
            {
                float cx = (minX + maxX) * 0.5f;
                minX = cx - 3.0f;
                maxX = cx + 3.0f;
            }
            if (maxY - minY < 6.0f)
            {
                float cy = (minY + maxY) * 0.5f;
                minY = cy - 3.0f;
                maxY = cy + 3.0f;
            }

            result.Add(new Vector2(minX, minY));
            result.Add(new Vector2(maxX, minY));
            result.Add(new Vector2(maxX, maxY));
            result.Add(new Vector2(minX, maxY));
            return result;
        }

        private static List<Vector2> SimplifyCustomPath(List<Vector2> raw, Vector2 squadPos)
        {
            var result = new List<Vector2>(24);
            int startIdx = (raw.Count >= 2 && Vector2.Distance(raw[0], squadPos) < 3.5f) ? 1 : 0;
            Vector2 lastAdded = squadPos;

            for (int i = startIdx; i < raw.Count - 1; i++)
            {
                if (result.Count >= 22) break;
                if (result.Count == 0 || Vector2.Distance(raw[i], lastAdded) >= 2.6f)
                {
                    result.Add(raw[i]);
                    lastAdded = raw[i];
                }
            }

            Vector2 finalPt = raw[raw.Count - 1];
            if (result.Count == 0 || Vector2.Distance(finalPt, result[result.Count - 1]) >= 0.4f)
            {
                result.Add(finalPt);
            }
            return result;
        }

        private void DrawBoxSelection(Vector2 a, Vector2 b)
        {
            _boxSelectLine.enabled = true;
            _boxSelectLine.positionCount = 4;
            _boxSelectLine.SetPosition(0, new Vector3(a.x, a.y, -0.5f));
            _boxSelectLine.SetPosition(1, new Vector3(b.x, a.y, -0.5f));
            _boxSelectLine.SetPosition(2, new Vector3(b.x, b.y, -0.5f));
            _boxSelectLine.SetPosition(3, new Vector3(a.x, b.y, -0.5f));
        }

        private void SelectOrDeselectSingle(BattleManager mgr, Vector2 worldPos)
        {
            Squad hit = FindPlayerSquadAt(mgr, worldPos, false);
            bool additive = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            if (additive)
            {
                if (hit != null) mgr.ToggleSelectSquad(hit);
            }
            else
            {
                mgr.SelectSingleSquad(hit);
            }
        }

        private void SelectPlayerSquadsInBox(BattleManager mgr, Vector2 a, Vector2 b)
        {
            float minX = Mathf.Min(a.x, b.x);
            float maxX = Mathf.Max(a.x, b.x);
            float minY = Mathf.Min(a.y, b.y);
            float maxY = Mathf.Max(a.y, b.y);
            Rect box = new Rect(minX, minY, maxX - minX, maxY - minY);

            bool additive = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            if (!additive) mgr.SelectedSquads.Clear();

            for (int i = 0; i < mgr.Squads.Count; i++)
            {
                Squad s = mgr.Squads[i];
                if (s.Faction != Faction.Player || !s.IsAlive || s.HasEscapedBorder) continue;

                Vector2 checkPos = s.Position;
                if (mgr.Phase == BattlePhase.Battle && !s.InOwnCommanderLoS && !mgr.RevealAll &&
                    mgr.PlayerIntel.FriendlyReports.TryGetValue(s.SquadId, out SquadReport rep))
                {
                    checkPos = rep.position;
                }

                if (box.Contains(checkPos) && !mgr.SelectedSquads.Contains(s))
                {
                    mgr.SelectedSquads.Add(s);
                }
            }
        }

        private static Squad FindPlayerSquadAt(BattleManager mgr, Vector2 pos, bool deploymentOnly)
        {
            Squad best = null;
            float bestDist = float.MaxValue;

            for (int i = 0; i < mgr.Squads.Count; i++)
            {
                Squad s = mgr.Squads[i];
                if (s.Faction != Faction.Player || !s.IsAlive || s.HasEscapedBorder) continue;

                Vector2 checkPos = s.Position;
                if (!deploymentOnly && mgr.Phase == BattlePhase.Battle && !s.InOwnCommanderLoS && !mgr.RevealAll)
                {
                    if (mgr.PlayerIntel.FriendlyReports.TryGetValue(s.SquadId, out SquadReport rep))
                        checkPos = rep.position;
                    else
                        continue;
                }

                float radius = s.HitRadius + 1.15f;
                float d = Vector2.Distance(pos, checkPos);
                if (d <= radius && d < bestDist)
                {
                    bestDist = d;
                    best = s;
                }
            }

            return best;
        }

        private static SquadReport FindEnemyReportAt(BattleManager mgr, Vector2 pos)
        {
            SquadReport best = null;
            float bestDist = float.MaxValue;

            foreach (var kvp in mgr.PlayerIntel.EnemyReports)
            {
                SquadReport rep = kvp.Value;
                if (!rep.isAlive) continue;
                float d = Vector2.Distance(pos, rep.position);
                if (d <= 3.2f && d < bestDist)
                {
                    bestDist = d;
                    best = rep;
                }
            }
            return best;
        }
    }
}
