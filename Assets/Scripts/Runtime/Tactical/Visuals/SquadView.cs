using UnityEngine;

namespace WarGame
{
    /// <summary>
    /// Renders a live tactical squad rectangle with heraldic icon, facing chevron,
    /// upright HP/Organisation bars, Commander aura ring, and order path preview.
    /// </summary>
    public partial class SquadView : MonoBehaviour
    {
        private Transform _counterPivot;
        private SpriteRenderer _bodyRenderer;
        private SpriteRenderer _selectionRenderer;
        private SpriteRenderer _iconRenderer;
        private SpriteRenderer _chevronRenderer;
        private SpriteRenderer _auraRenderer;

        private Transform _barsPivot;
        private Transform _hpFill;
        private Transform _orgFill;
        private TextMesh _stateLabel;

        private LineRenderer _orderLine;
        private LineRenderer _areaOrderLine;
        private Transform _orderTargetGhost;
        private SpriteRenderer _orderTargetBody;

        private Color _factionColor;

        public void Initialize(Squad squad)
        {
            _factionColor = GetFactionColor(squad.Faction, squad.Archetype.unitType);

            _counterPivot = new GameObject("CounterPivot").transform;
            _counterPivot.SetParent(transform, false);

            GameObject bodyGo = new GameObject("Body");
            bodyGo.transform.SetParent(_counterPivot, false);
            bodyGo.transform.localScale = new Vector3(squad.Archetype.depth, squad.Archetype.width * 0.5f, 1f);
            _bodyRenderer = bodyGo.AddComponent<SpriteRenderer>();
            _bodyRenderer.sprite = ProceduralArt.GetUnitCounterSprite();
            _bodyRenderer.color = _factionColor;
            _bodyRenderer.sortingOrder = 20;

            GameObject selGo = new GameObject("Selection");
            selGo.transform.SetParent(_counterPivot, false);
            selGo.transform.localScale = new Vector3(squad.Archetype.depth + 0.35f, (squad.Archetype.width + 0.35f) * 0.5f, 1f);
            _selectionRenderer = selGo.AddComponent<SpriteRenderer>();
            _selectionRenderer.sprite = ProceduralArt.GetSelectionFrameSprite();
            _selectionRenderer.color = new Color(1f, 0.85f, 0.25f, 1f);
            _selectionRenderer.sortingOrder = 21;

            GameObject iconGo = new GameObject("Icon");
            iconGo.transform.SetParent(_counterPivot, false);
            float iconSize = Mathf.Min(squad.Archetype.depth, squad.Archetype.width) * 0.82f;
            iconGo.transform.localScale = new Vector3(iconSize, iconSize, 1f);
            _iconRenderer = iconGo.AddComponent<SpriteRenderer>();
            _iconRenderer.sprite = ProceduralArt.GetUnitIconSprite(squad.Archetype.unitType);
            _iconRenderer.color = new Color(0.98f, 0.94f, 0.84f, 0.96f);
            _iconRenderer.sortingOrder = 22;

            GameObject chevGo = new GameObject("Chevron");
            chevGo.transform.SetParent(_counterPivot, false);
            chevGo.transform.localPosition = new Vector3(squad.Archetype.depth * 0.5f + 0.22f, 0f, 0f);
            chevGo.transform.localScale = new Vector3(0.68f, 0.68f, 1f);
            _chevronRenderer = chevGo.AddComponent<SpriteRenderer>();
            _chevronRenderer.sprite = ProceduralArt.GetFacingChevronSprite();
            _chevronRenderer.color = squad.Faction == Faction.Player
                ? new Color(0.95f, 0.88f, 0.58f, 1f)
                : new Color(0.96f, 0.72f, 0.64f, 1f);
            _chevronRenderer.sortingOrder = 22;

            if (squad.Archetype.unitType == UnitType.Commander && squad.Faction == Faction.Player)
            {
                GameObject auraGo = new GameObject("CommanderAura");
                auraGo.transform.SetParent(transform, false);
                float dia = squad.Archetype.commanderAuraRadius * 2f;
                auraGo.transform.localScale = new Vector3(dia, dia, 1f);
                _auraRenderer = auraGo.AddComponent<SpriteRenderer>();
                _auraRenderer.sprite = ProceduralArt.GetCircleRingSprite();
                _auraRenderer.color = new Color(0.92f, 0.76f, 0.28f, 0.35f);
                _auraRenderer.sortingOrder = 19;
            }

            CreateBarsAndLabel(squad);
            CreateOrderPreview(squad);
            CreateReadabilityOverlays(squad);
        }

        private void CreateBarsAndLabel(Squad squad)
        {
            _barsPivot = new GameObject("Bars").transform;
            _barsPivot.SetParent(transform, false);
            float barY = Mathf.Max(squad.Archetype.width, squad.Archetype.depth) * 0.45f + 0.8f;
            _barsPivot.localPosition = new Vector3(0f, barY, 0f);

            const float barW = 3.2f;
            CreateBar(_barsPivot, "HPBar", new Vector3(0f, 0.32f, 0f), barW, 0.28f,
                new Color(0.24f, 0.78f, 0.30f, 1f), out _hpFill);
            CreateBar(_barsPivot, "OrgBar", new Vector3(0f, 0f, 0f), barW, 0.24f,
                new Color(0.28f, 0.75f, 0.92f, 1f), out _orgFill);

            GameObject lblGo = new GameObject("StateLabel");
            lblGo.transform.SetParent(_barsPivot, false);
            lblGo.transform.localPosition = new Vector3(0f, 0.72f, 0f);
            lblGo.transform.localScale = new Vector3(0.14f, 0.14f, 1f);
            _stateLabel = lblGo.AddComponent<TextMesh>();
            _stateLabel.font = ProceduralArt.GetGameFont();
            _stateLabel.fontSize = 36;
            _stateLabel.anchor = TextAnchor.MiddleCenter;
            _stateLabel.alignment = TextAlignment.Center;
            _stateLabel.fontStyle = FontStyle.Bold;

            MeshRenderer mr = lblGo.GetComponent<MeshRenderer>();
            mr.sharedMaterial = _stateLabel.font.material;
            mr.sortingOrder = 24;

            CreateVeterancyPips(squad);
        }

        private GameObject _vetGroup;
        private readonly SpriteRenderer[] _vetChevrons = new SpriteRenderer[3];
        private SpriteRenderer _guardBanner;
        private SpriteRenderer _guardBorder;

        private void CreateVeterancyPips(Squad squad)
        {
            _vetGroup = new GameObject("VeterancyPips");
            _vetGroup.transform.SetParent(_barsPivot, false);
            _vetGroup.transform.localPosition = new Vector3(-2.15f, 0.16f, 0f);

            for (int i = 0; i < 3; i++)
            {
                GameObject cGo = new GameObject($"VetChevron_{i}");
                cGo.transform.SetParent(_vetGroup.transform, false);
                cGo.transform.localPosition = new Vector3(0f, -0.18f + i * 0.22f, 0f);
                cGo.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                cGo.transform.localScale = new Vector3(0.42f, 0.42f, 1f);
                SpriteRenderer sr = cGo.AddComponent<SpriteRenderer>();
                sr.sprite = ProceduralArt.GetFacingChevronSprite();
                sr.sortingOrder = 24;
                _vetChevrons[i] = sr;
            }

            GameObject borderGo = new GameObject("GuardBannerBorder");
            borderGo.transform.SetParent(_vetGroup.transform, false);
            borderGo.transform.localPosition = new Vector3(0f, 0.08f, 0f);
            borderGo.transform.localScale = new Vector3(0.56f, 0.72f, 1f);
            _guardBorder = borderGo.AddComponent<SpriteRenderer>();
            _guardBorder.sprite = ProceduralArt.GetWhitePixel();
            _guardBorder.color = new Color(0.95f, 0.78f, 0.25f, 1f);
            _guardBorder.sortingOrder = 23;

            GameObject gGo = new GameObject("GuardBanner");
            gGo.transform.SetParent(_vetGroup.transform, false);
            gGo.transform.localPosition = new Vector3(0f, 0.08f, 0f);
            gGo.transform.localScale = new Vector3(0.40f, 0.56f, 1f);
            _guardBanner = gGo.AddComponent<SpriteRenderer>();
            _guardBanner.sprite = ProceduralArt.GetWhitePixel();
            _guardBanner.color = new Color(0.84f, 0.20f, 0.16f, 1f);
            _guardBanner.sortingOrder = 24;

            RefreshVeterancyPips(squad);
        }

        private void RefreshVeterancyPips(Squad squad)
        {
            if (_vetGroup == null) return;
            Campaign.VeterancyRank rank = squad.RegimentRank;
            bool showAny = rank != Campaign.VeterancyRank.Recruit;
            _vetGroup.SetActive(showAny);
            if (!showAny) return;

            bool isGuard = rank == Campaign.VeterancyRank.Guard;
            if (_guardBanner != null) _guardBanner.enabled = isGuard;
            if (_guardBorder != null) _guardBorder.enabled = isGuard;

            int chevCount = isGuard ? 0 : (int)rank;
            Color chevCol = rank == Campaign.VeterancyRank.Veteran
                ? new Color(0.96f, 0.80f, 0.26f, 1f)
                : (rank == Campaign.VeterancyRank.Seasoned
                    ? new Color(0.84f, 0.88f, 0.94f, 1f)
                    : new Color(0.82f, 0.58f, 0.34f, 1f));

            for (int i = 0; i < _vetChevrons.Length; i++)
            {
                if (_vetChevrons[i] == null) continue;
                bool active = i < chevCount;
                _vetChevrons[i].enabled = active;
                if (active) _vetChevrons[i].color = chevCol;
            }
        }

        private static void CreateBar(Transform parent, string name, Vector3 localPos, float w, float h, Color fillColor, out Transform fillTr)
        {
            GameObject bg = new GameObject(name + "_Bg");
            bg.transform.SetParent(parent, false);
            bg.transform.localPosition = localPos;
            bg.transform.localScale = new Vector3(w + 0.14f, h + 0.12f, 1f);
            SpriteRenderer bgSr = bg.AddComponent<SpriteRenderer>();
            bgSr.sprite = ProceduralArt.GetWhitePixel();
            bgSr.color = new Color(0.08f, 0.06f, 0.05f, 0.88f);
            bgSr.sortingOrder = 22;

            GameObject fill = new GameObject(name + "_Fill");
            fill.transform.SetParent(parent, false);
            fill.transform.localPosition = localPos;
            fill.transform.localScale = new Vector3(w, h, 1f);
            SpriteRenderer fSr = fill.AddComponent<SpriteRenderer>();
            fSr.sprite = ProceduralArt.GetWhitePixel();
            fSr.color = fillColor;
            fSr.sortingOrder = 23;
            fillTr = fill.transform;
        }

        private void CreateOrderPreview(Squad squad)
        {
            GameObject lineGo = new GameObject("OrderLine");
            lineGo.transform.SetParent(transform, false);
            _orderLine = lineGo.AddComponent<LineRenderer>();
            _orderLine.useWorldSpace = true;
            _orderLine.material = new Material(Shader.Find("Sprites/Default"));
            _orderLine.startWidth = 0.16f;
            _orderLine.endWidth = 0.16f;
            _orderLine.sortingOrder = 19;
            _orderLine.enabled = false;

            GameObject areaGo = new GameObject("AreaOrderLine");
            areaGo.transform.SetParent(transform, false);
            _areaOrderLine = areaGo.AddComponent<LineRenderer>();
            _areaOrderLine.useWorldSpace = true;
            _areaOrderLine.loop = true;
            _areaOrderLine.material = new Material(Shader.Find("Sprites/Default"));
            _areaOrderLine.startWidth = 0.18f;
            _areaOrderLine.endWidth = 0.18f;
            _areaOrderLine.sortingOrder = 18;
            _areaOrderLine.enabled = false;

            GameObject ghost = new GameObject("OrderTargetGhost");
            ghost.transform.localScale = new Vector3(squad.Archetype.depth, squad.Archetype.width * 0.5f, 1f);
            _orderTargetBody = ghost.AddComponent<SpriteRenderer>();
            _orderTargetBody.sprite = ProceduralArt.GetUnitCounterSprite();
            _orderTargetBody.color = new Color(1f, 0.86f, 0.35f, 0.32f);
            _orderTargetBody.sortingOrder = 19;
            ghost.SetActive(false);
            _orderTargetGhost = ghost.transform;
            _orderTargetGhost.SetParent(transform, false);
        }

        public bool IsPlacementInvalid { get; set; }

        public void Refresh(Squad squad, bool isVisible, bool isSelected, BattleManager mgr)
        {
            bool showUnit = isVisible && squad.IsAlive && !squad.HasEscapedBorder;
            gameObject.SetActive(showUnit);
            if (!showUnit)
            {
                if (_orderLine != null) _orderLine.enabled = false;
                if (_areaOrderLine != null) _areaOrderLine.enabled = false;
                if (_orderTargetGhost != null) _orderTargetGhost.gameObject.SetActive(false);
                HideReadabilityOverlays();
                return;
            }

            transform.position = new Vector3(squad.Position.x, squad.Position.y, -0.1f);
            _counterPivot.rotation = Quaternion.Euler(0f, 0f, squad.HeadingDeg);
            _iconRenderer.transform.rotation = Quaternion.identity;

            // Damage flash, routing tint, invalid placement tint, or subtle courier cooldown HQ pulse
            float flash = Mathf.Clamp01(1f - (Time.time - squad.LastDamageFlashTime) * 4f);
            float cdPulse = Mathf.Clamp01(1f - (Time.unscaledTime - squad.OrderCooldownPulseTime) * 2.2f);
            Color baseCol = IsPlacementInvalid
                ? new Color(0.92f, 0.22f, 0.20f, 0.88f)
                : (squad.State == SquadState.Routing
                    ? Color.Lerp(_factionColor, new Color(0.75f, 0.72f, 0.60f, 1f), 0.55f)
                    : _factionColor);
            Color tinted = Color.Lerp(baseCol, new Color(1f, 0.92f, 0.75f, 1f), flash * 0.5f);
            if (!IsPlacementInvalid && cdPulse > 0.01f)
            {
                tinted = Color.Lerp(tinted, new Color(0.98f, 0.76f, 0.34f, 1f), cdPulse * 0.45f);
            }
            _bodyRenderer.color = tinted;

            _selectionRenderer.enabled = isSelected;
            RefreshVeterancyPips(squad);

            if (_auraRenderer != null)
            {
                _auraRenderer.enabled = squad.State != SquadState.Routing;
                float radius = (mgr != null && mgr.Skills != null && squad.Faction == Faction.Player)
                    ? mgr.Skills.GetAuraRadius(squad.Archetype.commanderAuraRadius)
                    : squad.Archetype.commanderAuraRadius;
                float dia = radius * 2f;
                _auraRenderer.transform.localScale = new Vector3(dia, dia, 1f);
            }

            // Update HP & Org bars (left-aligned fill)
            const float barW = 3.2f;
            float hpPct = Mathf.Clamp01(squad.CurrentHP / Mathf.Max(1f, squad.Archetype.maxHP));
            float orgPct = Mathf.Clamp01(squad.CurrentOrg / Mathf.Max(1f, squad.Archetype.maxOrg));

            _hpFill.localScale = new Vector3(barW * hpPct, 0.28f, 1f);
            _hpFill.localPosition = new Vector3(-barW * 0.5f * (1f - hpPct), 0.32f, 0f);

            _orgFill.localScale = new Vector3(barW * orgPct, 0.24f, 1f);
            _orgFill.localPosition = new Vector3(-barW * 0.5f * (1f - orgPct), 0f, 0f);

            // State tag
            if (squad.State == SquadState.Routing)
            {
                _stateLabel.text = "ROUTING!";
                _stateLabel.color = new Color(1f, 0.38f, 0.28f, 1f);
            }
            else if (squad.ActiveStance == OrderStance.Retreat)
            {
                _stateLabel.text = "RETREAT";
                _stateLabel.color = new Color(0.96f, 0.80f, 0.36f, 1f);
            }
            else if (squad.ChargeMomentum >= 0.55f)
            {
                _stateLabel.text = "CHARGE!";
                _stateLabel.color = new Color(1f, 0.85f, 0.28f, 1f);
            }
            else if (squad.IsInMelee)
            {
                _stateLabel.text = "MELEE";
                _stateLabel.color = new Color(0.98f, 0.65f, 0.32f, 1f);
            }
            else
            {
                _stateLabel.text = "";
            }

            RefreshOrderPreview(squad, isSelected, mgr);
            RefreshReadabilityOverlays(squad, isSelected, isVisible, mgr);
        }

        private void RefreshOrderPreview(Squad squad, bool isSelected, BattleManager mgr)
        {
            if (!isSelected || squad.Faction != Faction.Player || mgr.Phase != BattlePhase.Battle)
            {
                _orderLine.enabled = false;
                if (_areaOrderLine != null) _areaOrderLine.enabled = false;
                _orderTargetGhost.gameObject.SetActive(false);
                return;
            }

            if (mgr.PlayerIntel.PendingOrders.TryGetValue(squad.SquadId, out PendingOrderInfo pending))
            {
                if (pending.order.orderType == SquadOrderType.Split || pending.order.orderType == SquadOrderType.Merge)
                {
                    _orderLine.enabled = false;
                    if (_areaOrderLine != null) _areaOrderLine.enabled = false;
                    _orderTargetGhost.gameObject.SetActive(false);
                    return;
                }

                bool isPendingArea = pending.order.orderType == SquadOrderType.SearchAndDestroy ||
                                     pending.order.orderType == SquadOrderType.AreaProtection;
                Color pendingCol = pending.order.orderType == SquadOrderType.SearchAndDestroy
                    ? new Color(0.96f, 0.45f, 0.25f, 0.88f)
                    : (pending.order.orderType == SquadOrderType.AreaProtection
                        ? new Color(0.32f, 0.85f, 0.92f, 0.88f)
                        : new Color(1f, 0.86f, 0.30f, 0.85f));

                UpdateAreaOutline(isPendingArea ? pending.order.areaVertices : null, pendingCol, dashed: true);

                ApplyOrderLineStyle(_orderLine, dashed: true);
                _orderLine.enabled = true;
                _orderLine.startColor = pendingCol;
                _orderLine.endColor = pendingCol;
                if (pending.order.customWaypoints != null && pending.order.customWaypoints.Length > 0)
                {
                    _orderLine.positionCount = pending.order.customWaypoints.Length + 1;
                    _orderLine.SetPosition(0, new Vector3(squad.Position.x, squad.Position.y, -0.05f));
                    for (int i = 0; i < pending.order.customWaypoints.Length; i++)
                    {
                        Vector2 wp = pending.order.customWaypoints[i];
                        _orderLine.SetPosition(i + 1, new Vector3(wp.x, wp.y, -0.05f));
                    }
                }
                else
                {
                    _orderLine.positionCount = 2;
                    _orderLine.SetPosition(0, new Vector3(squad.Position.x, squad.Position.y, -0.05f));
                    _orderLine.SetPosition(1, new Vector3(pending.order.destination.x, pending.order.destination.y, -0.05f));
                }

                _orderTargetGhost.gameObject.SetActive(true);
                _orderTargetGhost.position = new Vector3(pending.order.destination.x, pending.order.destination.y, -0.05f);
                _orderTargetGhost.rotation = Quaternion.Euler(0f, 0f, pending.order.targetFacingDeg);
                _orderTargetBody.color = new Color(pendingCol.r, pendingCol.g, pendingCol.b, 0.28f);
                return;
            }

            if (squad.HasAreaOrder)
            {
                Color areaCol = squad.ActiveOrder.orderType == SquadOrderType.SearchAndDestroy
                    ? new Color(0.96f, 0.45f, 0.25f, 0.85f)
                    : new Color(0.32f, 0.85f, 0.92f, 0.85f);
                UpdateAreaOutline(squad.ActiveOrder.areaVertices, areaCol, dashed: false);

                if (squad.Waypoints.Count > 0)
                {
                    ApplyOrderLineStyle(_orderLine, dashed: false);
                    _orderLine.enabled = true;
                    _orderLine.positionCount = squad.Waypoints.Count + 1;
                    _orderLine.startColor = areaCol;
                    _orderLine.endColor = areaCol;
                    _orderLine.SetPosition(0, new Vector3(squad.Position.x, squad.Position.y, -0.05f));
                    for (int i = 0; i < squad.Waypoints.Count; i++)
                    {
                        _orderLine.SetPosition(i + 1, new Vector3(squad.Waypoints[i].x, squad.Waypoints[i].y, -0.05f));
                    }

                    Vector2 endPos = squad.Waypoints[squad.Waypoints.Count - 1];
                    _orderTargetGhost.gameObject.SetActive(true);
                    _orderTargetGhost.position = new Vector3(endPos.x, endPos.y, -0.05f);
                    _orderTargetGhost.rotation = Quaternion.Euler(0f, 0f, squad.HeadingDeg);
                    _orderTargetBody.color = new Color(areaCol.r, areaCol.g, areaCol.b, 0.24f);
                }
                else
                {
                    _orderLine.enabled = false;
                    _orderTargetGhost.gameObject.SetActive(false);
                }
                return;
            }

            UpdateAreaOutline(null, Color.clear, dashed: false);

            if (squad.HasActiveOrder && squad.Waypoints.Count > 0)
            {
                ApplyOrderLineStyle(_orderLine, dashed: false);
                _orderLine.enabled = true;
                _orderLine.positionCount = squad.Waypoints.Count + 1;
                Color c = squad.ActiveStance == OrderStance.Advance
                    ? new Color(0.95f, 0.45f, 0.35f, 0.84f)
                    : (squad.ActiveStance == OrderStance.Retreat
                        ? new Color(0.50f, 0.82f, 0.96f, 0.84f)
                        : new Color(0.88f, 0.92f, 0.78f, 0.80f));
                _orderLine.startColor = c;
                _orderLine.endColor = c;
                _orderLine.SetPosition(0, new Vector3(squad.Position.x, squad.Position.y, -0.05f));
                for (int i = 0; i < squad.Waypoints.Count; i++)
                {
                    _orderLine.SetPosition(i + 1, new Vector3(squad.Waypoints[i].x, squad.Waypoints[i].y, -0.05f));
                }

                Vector2 endPos = squad.Waypoints[squad.Waypoints.Count - 1];
                _orderTargetGhost.gameObject.SetActive(true);
                _orderTargetGhost.position = new Vector3(endPos.x, endPos.y, -0.05f);
                _orderTargetGhost.rotation = Quaternion.Euler(0f, 0f, squad.ActiveOrder.hasCustomFacing ? squad.ActiveOrder.targetFacingDeg : squad.HeadingDeg);
                _orderTargetBody.color = new Color(c.r, c.g, c.b, 0.26f);
                return;
            }

            _orderLine.enabled = false;
            _orderTargetGhost.gameObject.SetActive(false);
        }

        private void UpdateAreaOutline(Vector2[] vertices, Color color, bool dashed)
        {
            if (_areaOrderLine == null) return;
            if (vertices == null || vertices.Length < 3)
            {
                _areaOrderLine.enabled = false;
                return;
            }
            ApplyOrderLineStyle(_areaOrderLine, dashed);
            _areaOrderLine.enabled = true;
            _areaOrderLine.startColor = color;
            _areaOrderLine.endColor = color;
            _areaOrderLine.positionCount = vertices.Length;
            for (int i = 0; i < vertices.Length; i++)
            {
                _areaOrderLine.SetPosition(i, new Vector3(vertices[i].x, vertices[i].y, -0.06f));
            }
        }

        public static Color GetFactionColor(Faction faction, UnitType type)
        {
            if (faction == Faction.Player)
            {
                return type == UnitType.Commander
                    ? new Color(0.18f, 0.46f, 0.78f, 1f)
                    : new Color(0.18f, 0.36f, 0.62f, 1f);
            }
            return type == UnitType.Commander
                ? new Color(0.76f, 0.24f, 0.20f, 1f)
                : new Color(0.58f, 0.18f, 0.16f, 1f);
        }
    }
}
