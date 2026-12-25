using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

namespace WarGame.Campaign
{
    public partial class WorldMapRenderer
    {
        private void UpdateKingdomLabels(CampaignState state)
        {
            int used = 0;
            for (int i = 0; i < _activeKingdomIds.Count && used < _kingdomLabels.Count; i++)
            {
                int kid = _activeKingdomIds[i];
                if (!_kingdomCentroids.TryGetValue(kid, out Vector2 pos))
                    continue;

                string kingdomName = null;
                if (state != null)
                {
                    KingdomState k = state.GetKingdom(kid);
                    if (k != null) kingdomName = k.name;
                }
                if (string.IsNullOrEmpty(kingdomName) && _world != null)
                {
                    CongiaKingdomDef def = _world.GetKingdom(kid);
                    if (def != null) kingdomName = def.name;
                }
                if (string.IsNullOrEmpty(kingdomName))
                    continue;

                HaloLabelSlot slot = _kingdomLabels[used++];
                slot.boundId = kid;
                slot.tr.position = new Vector3(pos.x, pos.y, KingdomLabelZ);
                SetHaloLabelText(slot, FormatSpacedUppercase(kingdomName));
                slot.root.SetActive(true);
            }

            for (int i = used; i < _kingdomLabels.Count; i++)
            {
                _kingdomLabels[i].boundId = -1;
                _kingdomLabels[i].root.SetActive(false);
            }
        }

        private void UpdateSettlementTints(CampaignState state, MapMode mode)
        {
            int playerLordId = state != null ? state.playerLordId : -1;
            bool showMarketRings = (_lastActiveView == CampaignMapView.Economy || mode == MapMode.TradeProsperity);

            for (int i = 0; i < _settlementMarkers.Count; i++)
            {
                SettlementMarkerSlot m = _settlementMarkers[i];
                bool isPlayer = false;
                if (state != null && playerLordId > 0)
                {
                    FiefState fs = state.GetFief(m.fiefId);
                    isPlayer = fs != null && fs.ownerLordId == playerLordId;
                }

                if (m.tier == FiefTier.Capital)
                    m.icon.color = CapitalTint;
                else if (showMarketRings && m.isMarketCenter)
                    m.icon.color = MarketSettlementTint;
                else if (isPlayer)
                    m.icon.color = PlayerSettlementTint;
                else
                    m.icon.color = DefaultSettlementTint;

                if (m.marketRing != null)
                {
                    m.marketRing.gameObject.SetActive(showMarketRings);
                }
            }
        }

        private void UpdateSiegeBadges(CampaignState state)
        {
            int used = 0;
            bool hideSieges = (_lastActiveView == CampaignMapView.Economy);
            if (!hideSieges && state != null && state.fiefs != null && _world != null)
            {
                int playerKId = GetPlayerKingdomId(state);
                for (int i = 0; i < state.fiefs.Count && used < _siegePool.Count; i++)
                {
                    FiefState f = state.fiefs[i];
                    if (f == null || f.siege == null || !f.siege.active) continue;
                    if (playerKId > 0 && CampaignIntelEngine.GetFiefVisibility(state, playerKId, f.fiefId) == IntelVisibility.HardShroud)
                        continue;

                    CongiaFiefDef def = _world.GetFief(f.fiefId);
                    if (def == null) continue;

                    SiegeBadgeSlot slot = _siegePool[used++];
                    slot.boundFiefId = f.fiefId;
                    slot.tr.position = new Vector3(def.worldX, def.worldY, SiegeZ);
                    slot.root.SetActive(true);
                }
            }

            if (used > 0)
            {
                float zRef = _lastLodZoom > 0f ? _lastLodZoom : (Camera.main != null ? Camera.main.orthographicSize : 28f);
                float siegeScale = ComputeZoomCurve(zRef, 0.58f, 1.54f);
                if (_lastActiveView == CampaignMapView.Politics) siegeScale *= 0.72f;
                for (int i = 0; i < used; i++)
                {
                    _siegePool[i].tr.localScale = new Vector3(siegeScale, siegeScale, 1f);
                }
            }

            for (int i = used; i < _siegePool.Count; i++)
            {
                _siegePool[i].boundFiefId = -1;
                _siegePool[i].root.SetActive(false);
            }
        }

        private void UpdateArmyBannersInternal(CampaignState state, MapMode mode, float zoom, bool emitTrails)
        {
            _fiefArmyStackCounts.Clear();
            _fiefArmyStackCursor.Clear();
            _renderedBannerPosByLord.Clear();

            if (state == null || state.lords == null)
            {
                for (int i = 0; i < _armyPool.Count; i++)
                    _armyPool[i].root.SetActive(false);
                return;
            }

            int viewerKingdomId = GetPlayerKingdomId(state);
            LordState playerRef = state.GetPlayerLord();
            int playerPursuitId = playerRef?.army != null ? playerRef.army.pursuitTargetLordId : -1;
            float aiZoomFade = ComputeSmoothFadeIn(zoom, LodFarMinZoom, 28f);

            // First pass: count visible stationary land armies sharing a fief for clean radial fan-out
            for (int i = 0; i < state.lords.Count; i++)
            {
                LordState lord = state.lords[i];
                if (lord == null || lord.army == null) continue;
                if (!lord.isPlayer && lord.army.GetActiveSquadCount() <= 0 && lord.army.commanderHpRatio <= 0.01f) continue;
                if (!lord.isPlayer && viewerKingdomId > 0 && !CampaignIntelEngine.IsEnemyArmyVisible(state, viewerKingdomId, lord.id)) continue;
                if (!lord.isPlayer && lord.id != playerPursuitId && aiZoomFade <= 0.02f) continue;

                if (!lord.army.isMoving && !lord.army.isAtSea && lord.army.currentFiefId > 0)
                {
                    if (_fiefArmyStackCounts.TryGetValue(lord.army.currentFiefId, out int c))
                        _fiefArmyStackCounts[lord.army.currentFiefId] = c + 1;
                    else
                        _fiefArmyStackCounts[lord.army.currentFiefId] = 1;
                }
            }

            float aiScale = ComputeZoomCurve(zoom, 0.62f, 1.78f);
            float playerScale = aiScale * 1.24f;
            float trailZoomScale = ComputeZoomCurve(zoom, 0.45f, 1.05f);
            bool showAiCount = zoom <= 24f;
            float unscaledTime = Time.unscaledTime;

            int used = 0;
            for (int i = 0; i < state.lords.Count; i++)
            {
                LordState lord = state.lords[i];
                if (lord == null || lord.army == null) continue;

                int squadCount = lord.army.GetActiveSquadCount();
                if (!lord.isPlayer && squadCount <= 0 && lord.army.commanderHpRatio <= 0.01f)
                    continue;
                if (!lord.isPlayer && viewerKingdomId > 0 && !CampaignIntelEngine.IsEnemyArmyVisible(state, viewerKingdomId, lord.id))
                    continue;
                // Far zoom (Continental): keep active player warhost + pursued target visible, hide ambient AI clutter
                if (!lord.isPlayer && lord.id != playerPursuitId && aiZoomFade <= 0.02f)
                    continue;

                ArmyBannerSlot slot = EnsureArmyPoolSlot(used++);
                slot.boundLordId = lord.id;
                slot.isPlayer = lord.isPlayer;
                slot.isRuler = lord.isRuler;
                slot.isMoving = lord.army.isMoving;
                slot.isAtSea = lord.army.isAtSea;
                slot.walkCyclePhase = lord.army.walkCyclePhase;
                slot.headingDeg = lord.army.headingDeg;

                Vector2 rawPos = new Vector2(lord.army.worldX, lord.army.worldY);
                if (rawPos.sqrMagnitude < 0.01f && lord.army.currentFiefId > 0)
                {
                    TryGetFiefWorldPos(lord.army.currentFiefId, out rawPos);
                }

                Vector2 renderPos = rawPos;
                if (!lord.army.isMoving && !lord.army.isAtSea && lord.army.currentFiefId > 0 &&
                    _fiefArmyStackCounts.TryGetValue(lord.army.currentFiefId, out int totalAtFief) &&
                    totalAtFief > 1)
                {
                    _fiefArmyStackCursor.TryGetValue(lord.army.currentFiefId, out int idx);
                    _fiefArmyStackCursor[lord.army.currentFiefId] = idx + 1;
                    float angle = (idx / (float)totalAtFief) * Mathf.PI * 2f + 0.5f;
                    renderPos += new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * 0.82f;
                }
                else
                {
                    renderPos += new Vector2(0f, lord.army.isAtSea ? 0.12f : 0.34f);
                }

                slot.basePos = renderPos;
                _renderedBannerPosByLord[lord.id] = renderPos;

                Color bannerColor = (mode == MapMode.FiefOwnership || lord.isPlayer)
                    ? GetCachedLordColor(lord.id, lord.kingdomId)
                    : GetCachedKingdomColor(lord.kingdomId);
                float aiAlpha = 1f;
                float viewScaleMult = 1f;
                if (!lord.isPlayer)
                {
                    float lodMult = (lord.id == playerPursuitId) ? 1f : aiZoomFade;
                    if (_lastActiveView == CampaignMapView.Politics) { aiAlpha = 0.42f * lodMult; viewScaleMult = 0.85f; }
                    else if (_lastActiveView == CampaignMapView.Economy) { aiAlpha = 0.25f * lodMult; viewScaleMult = 0.75f; }
                    else { aiAlpha = lodMult; }
                }
                bannerColor.a = aiAlpha;
                slot.shield.color = bannerColor;

                bool showRim = (lord.isPlayer || lord.isRuler) && (_lastActiveView == CampaignMapView.Campaign || lord.isPlayer);
                slot.rim.enabled = showRim;
                if (showRim)
                {
                    slot.rim.color = lord.isPlayer ? GoldHighlight : new Color(0.92f, 0.85f, 0.65f, 0.85f * aiAlpha);
                }

                int baseOrder = lord.isPlayer ? 24 : 18;
                slot.rim.sortingOrder = baseOrder;
                slot.shield.sortingOrder = baseOrder + 1;
                slot.icon.sortingOrder = baseOrder + 2;
                slot.countRenderer.sortingOrder = baseOrder + 3;

                float s = (lord.isPlayer ? playerScale : aiScale) * viewScaleMult;
                slot.tr.localScale = new Vector3(s, s, 1f);
                slot.countRenderer.enabled = lord.isPlayer || (showAiCount && _lastActiveView == CampaignMapView.Campaign && aiAlpha > 0.15f);

                // Switch seamlessly between heraldic land banner & sailing ship caravel
                ApplyArmyTokenPose(slot, s, unscaledTime);

                // Compact combat strength badge (allocates string ONLY when integer changes)
                int estTroops = Mathf.RoundToInt(squadCount * 100 * Mathf.Max(0.2f, lord.army.GetAverageHpRatio())) +
                                (lord.army.commanderHpRatio > 0.01f ? Mathf.RoundToInt(40 * lord.army.commanderHpRatio) : 0);
                if (slot.cachedCount != estTroops)
                {
                    slot.cachedCount = estTroops;
                    slot.countText.text = estTroops.ToString();
                }

                if (!slot.root.activeSelf)
                    slot.root.SetActive(true);

                // Emit pooled dust puffs (land) or expanding water wake ripples (sea) behind moving armies
                if (emitTrails && lord.army.isMoving)
                {
                    float step = lord.army.isAtSea ? 0.92f : 0.82f;
                    if (_lastTrailPosByLord.TryGetValue(lord.id, out Vector2 prevTrail))
                    {
                        float dSq = (rawPos - prevTrail).sqrMagnitude;
                        if (dSq >= step * step)
                        {
                            EmitTrailParticle(rawPos, lord.army.headingDeg, lord.army.isAtSea, trailZoomScale);
                            _lastTrailPosByLord[lord.id] = rawPos;
                        }
                    }
                    else
                    {
                        _lastTrailPosByLord[lord.id] = rawPos;
                    }
                }
                else if (!lord.army.isMoving)
                {
                    _lastTrailPosByLord[lord.id] = rawPos;
                }
            }

            for (int i = used; i < _armyPool.Count; i++)
            {
                _armyPool[i].boundLordId = -1;
                if (_armyPool[i].root.activeSelf)
                    _armyPool[i].root.SetActive(false);
            }
        }

        private static void ApplyArmyTokenPose(ArmyBannerSlot slot, float scaleFactor, float unscaledTime)
        {
            float z = slot.isPlayer ? PlayerArmyZ : AiArmyZ;

            if (slot.isAtSea)
            {
                if (slot.shield.sprite != _armyShipSprite)
                {
                    slot.shield.sprite = _armyShipSprite;
                    slot.icon.sprite = _armyShipHullSprite;
                    slot.icon.transform.localPosition = Vector3.zero;
                    slot.icon.transform.localScale = Vector3.one;
                    slot.icon.color = Color.white;
                }

                bool facingLeft = Mathf.Cos(slot.headingDeg * Mathf.Deg2Rad) < -0.12f;
                slot.shield.flipX = facingLeft;
                slot.icon.flipX = facingLeft;
                slot.rim.flipX = facingLeft;

                float waveRock = Mathf.Sin(unscaledTime * 2.8f + slot.phase) * 7.5f;
                float waveBob = Mathf.Sin(unscaledTime * 3.4f + slot.phase) * 0.08f * scaleFactor;
                Quaternion rockRot = Quaternion.Euler(0f, 0f, waveRock);

                slot.shield.transform.localRotation = rockRot;
                slot.icon.transform.localRotation = rockRot;
                slot.rim.transform.localRotation = rockRot;
                slot.tr.position = new Vector3(slot.basePos.x, slot.basePos.y + waveBob, z);
            }
            else
            {
                Sprite desiredEmblem = ProceduralArt.GetUnitIconSprite((slot.isPlayer || slot.isRuler) ? UnitType.Commander : UnitType.Infantry);
                if (slot.shield.sprite != _armyBannerSprite || slot.icon.sprite != desiredEmblem)
                {
                    slot.shield.sprite = _armyBannerSprite;
                    slot.icon.sprite = desiredEmblem;
                    slot.icon.transform.localPosition = new Vector3(0f, 0.06f, -0.01f);
                    slot.icon.transform.localScale = new Vector3(0.56f, 0.56f, 1f);
                    slot.icon.color = new Color(0.98f, 0.94f, 0.84f, 0.96f);
                }

                slot.shield.flipX = false;
                slot.icon.flipX = false;
                slot.rim.flipX = false;

                if (slot.isMoving)
                {
                    float phase = slot.walkCyclePhase > 0.001f ? slot.walkCyclePhase : (unscaledTime * 5.5f + slot.phase);
                    float strideBob = Mathf.Abs(Mathf.Sin(phase)) * 0.11f * scaleFactor;
                    float cosH = Mathf.Cos(slot.headingDeg * Mathf.Deg2Rad);
                    float leanDeg = -cosH * 6.5f + Mathf.Sin(phase) * 3.2f;
                    Quaternion strideRot = Quaternion.Euler(0f, 0f, leanDeg);

                    slot.shield.transform.localRotation = strideRot;
                    slot.icon.transform.localRotation = strideRot;
                    slot.rim.transform.localRotation = strideRot;
                    slot.tr.position = new Vector3(slot.basePos.x, slot.basePos.y + strideBob, z);
                }
                else
                {
                    slot.shield.transform.localRotation = Quaternion.identity;
                    slot.icon.transform.localRotation = Quaternion.identity;
                    slot.rim.transform.localRotation = Quaternion.identity;
                    slot.tr.position = new Vector3(slot.basePos.x, slot.basePos.y, z);
                }
            }
        }

        private void UpdatePlayerMarchPath(CampaignState state, float zoom)
        {
            if (_playerPathSegments.Count == 0) return;

            LordState player = state != null ? state.GetPlayerLord() : null;
            if (player == null || player.army == null || !player.army.isMoving)
            {
                DisableLinePool(_playerPathSegments);
                _playerIsPursuing = false;
                if (_playerTargetRing != null) _playerTargetRing.gameObject.SetActive(false);
                return;
            }

            CampaignArmyState army = player.army;
            bool isPursuing = army.pursuitTargetLordId > 0;
            bool isHostileTarget = isPursuing;
            if (!isHostileTarget && army.targetFiefId > 0)
            {
                FiefState tf = state.GetFief(army.targetFiefId);
                if (tf != null && state.AreKingdomsAtWar(player.kingdomId, tf.ownerKingdomId))
                    isHostileTarget = true;
            }
            _playerIsPursuing = isPursuing;

            float lineW = ComputeZoomCurve(zoom, 0.11f, 0.36f, 0.78f);
            Color landColor = isHostileTarget ? LandPathHostile : LandPathGold;

            Vector2 finalTargetPos = new Vector2(army.worldX, army.worldY);
            int usedSegments = 0;

            if (army.HasActiveWaypoints)
            {
                usedSegments = RenderWaypointRuns(
                    _playerPathSegments,
                    new Vector2(army.worldX, army.worldY),
                    army.waypoints,
                    army.waypointIndex,
                    landColor,
                    SeaPathBlue,
                    lineW,
                    MarchPathZ,
                    out finalTargetPos);
            }
            else if (army.pathFiefIds != null && army.pathFiefIds.Count > 0)
            {
                // Legacy fief-to-fief fallback
                _marchPointBuffer.Clear();
                _marchPointBuffer.Add(new Vector3(army.worldX, army.worldY, MarchPathZ));
                for (int i = 0; i < army.pathFiefIds.Count; i++)
                {
                    if (TryGetFiefWorldPos(army.pathFiefIds[i], out Vector2 pt))
                    {
                        _marchPointBuffer.Add(new Vector3(pt.x, pt.y, MarchPathZ));
                        finalTargetPos = pt;
                    }
                }

                if (_marchPointBuffer.Count >= 2)
                {
                    LineRenderer lr = _playerPathSegments[0];
                    lr.startColor = landColor;
                    lr.endColor = landColor;
                    lr.startWidth = lineW;
                    lr.endWidth = lineW * 0.88f;
                    lr.positionCount = _marchPointBuffer.Count;
                    for (int k = 0; k < _marchPointBuffer.Count; k++)
                        lr.SetPosition(k, _marchPointBuffer[k]);
                    lr.enabled = true;
                    usedSegments = 1;
                }
            }

            for (int i = usedSegments; i < _playerPathSegments.Count; i++)
            {
                _playerPathSegments[i].enabled = false;
            }

            // Position destination ring (or red pulsing pursuit reticle on pursued enemy army!)
            if (_playerTargetRing != null)
            {
                if (usedSegments > 0)
                {
                    if (isPursuing)
                    {
                        LordState prey = state.GetLord(army.pursuitTargetLordId);
                        if (prey != null && prey.army != null)
                            finalTargetPos = new Vector2(prey.army.worldX, prey.army.worldY);
                    }

                    _playerTargetRing.transform.position = new Vector3(finalTargetPos.x, finalTargetPos.y, MarchPathZ - 0.02f);
                    _playerTargetRing.color = isPursuing ? LandPathHostile : LandPathGold;
                    float rs = ComputeZoomCurve(zoom, 0.75f, 1.85f) * (isPursuing ? 1.15f : 1.0f);
                    _playerTargetRing.transform.localScale = new Vector3(rs, rs, 1f);
                    if (!_playerTargetRing.gameObject.activeSelf)
                        _playerTargetRing.gameObject.SetActive(true);
                }
                else if (_playerTargetRing.gameObject.activeSelf)
                {
                    _playerTargetRing.gameObject.SetActive(false);
                }
            }
        }

        private void UpdateHoverPathVisual()
        {
            if (_hoverPathSegments.Count == 0) return;

            if (_hoverWaypointBuffer.Count < 1)
            {
                DisableLinePool(_hoverPathSegments);
                return;
            }

            Vector2 startPt;
            int startIndex = 0;
            LordState player = _lastState != null ? _lastState.GetPlayerLord() : null;
            if (player != null && player.army != null && (player.army.worldX > 0.01f || player.army.worldY > 0.01f))
            {
                startPt = new Vector2(player.army.worldX, player.army.worldY);
                Vector2 firstWp = new Vector2(_hoverWaypointBuffer[0].x, _hoverWaypointBuffer[0].y);
                if ((firstWp - startPt).sqrMagnitude < 0.04f)
                {
                    startIndex = 1;
                }
            }
            else
            {
                if (_hoverWaypointBuffer.Count < 2)
                {
                    DisableLinePool(_hoverPathSegments);
                    return;
                }
                startPt = new Vector2(_hoverWaypointBuffer[0].x, _hoverWaypointBuffer[0].y);
                startIndex = 1;
            }

            if (startIndex >= _hoverWaypointBuffer.Count)
            {
                DisableLinePool(_hoverPathSegments);
                return;
            }

            float zoom = _lastLodZoom > 0f ? _lastLodZoom : (Camera.main != null ? Camera.main.orthographicSize : 28f);
            float lineW = ComputeZoomCurve(zoom, 0.09f, 0.28f, 0.78f);
            Color landColor = _hoverPreviewHostile ? HoverLandHostile : HoverLandGold;

            int used = RenderWaypointRuns(
                _hoverPathSegments,
                startPt,
                _hoverWaypointBuffer,
                startIndex,
                landColor,
                HoverSeaBlue,
                lineW,
                MarchPathZ + 0.04f,
                out _);

            for (int i = used; i < _hoverPathSegments.Count; i++)
            {
                _hoverPathSegments[i].enabled = false;
            }
        }

        /// <summary>
        /// Splits a waypoint polyline into contiguous land vs sea LineRenderer runs with seamless
        /// shared bridge vertices at ports and zero heap allocations.
        /// </summary>
        private int RenderWaypointRuns(
            List<LineRenderer> pool,
            Vector2 startPos,
            IList<ArmyWaypoint> waypoints,
            int startIndex,
            Color landColor,
            Color seaColor,
            float lineWidth,
            float zPos,
            out Vector2 lastPos)
        {
            lastPos = startPos;
            if (waypoints == null || startIndex < 0 || startIndex >= waypoints.Count)
                return 0;

            int segIdx = 0;
            int idx = startIndex;
            Vector2 runAnchor = startPos;

            while (idx < waypoints.Count && segIdx < pool.Count)
            {
                bool runIsSea = waypoints[idx].isSea;
                _marchPointBuffer.Clear();
                _marchPointBuffer.Add(new Vector3(runAnchor.x, runAnchor.y, zPos));

                while (idx < waypoints.Count && waypoints[idx].isSea == runIsSea)
                {
                    ArmyWaypoint wp = waypoints[idx];
                    Vector2 pt = new Vector2(wp.x, wp.y);
                    _marchPointBuffer.Add(new Vector3(pt.x, pt.y, zPos));
                    runAnchor = pt;
                    lastPos = pt;
                    idx++;
                }

                if (_marchPointBuffer.Count >= 2)
                {
                    LineRenderer lr = pool[segIdx++];
                    Color col = runIsSea ? seaColor : landColor;
                    lr.startColor = col;
                    lr.endColor = col;
                    lr.startWidth = lineWidth;
                    lr.endWidth = lineWidth * 0.88f;
                    lr.positionCount = _marchPointBuffer.Count;
                    for (int k = 0; k < _marchPointBuffer.Count; k++)
                        lr.SetPosition(k, _marchPointBuffer[k]);
                    lr.enabled = true;
                }
            }

            return segIdx;
        }

        private static void DisableLinePool(List<LineRenderer> pool)
        {
            for (int i = 0; i < pool.Count; i++)
            {
                if (pool[i] != null && pool[i].enabled)
                    pool[i].enabled = false;
            }
        }

        private void UpdateTradeArcs(CampaignState state, MapMode mode)
        {
            int used = 0;
            bool showRoutes = state != null && _world != null && mode != MapMode.Terrain && state.tradeCharters != null;
            bool brightMode = (mode == MapMode.TradeProsperity);

            if (showRoutes)
            {
                int playerLordId = state.playerLordId;
                Color arcStart = brightMode
                    ? new Color(0.98f, 0.82f, 0.26f, 0.90f)
                    : new Color(0.92f, 0.76f, 0.30f, 0.32f);
                Color arcEnd = brightMode
                    ? new Color(0.32f, 0.88f, 0.54f, 0.90f)
                    : new Color(0.50f, 0.80f, 0.56f, 0.32f);
                float width = brightMode ? 0.30f : 0.16f;

                for (int i = 0; i < state.tradeCharters.Count && used < _tradeArcPool.Count; i++)
                {
                    LordTradeCharter ch = state.tradeCharters[i];
                    if (ch == null || !ch.isActive || ch.lordId != playerLordId) continue;

                    CongiaMarketDef market = _world.GetMarket(ch.targetMarketId);
                    if (market == null) continue;

                    if (!TryGetFiefWorldPos(ch.sourceFiefId, out Vector2 a) ||
                        !TryGetFiefWorldPos(market.centerFiefId, out Vector2 b))
                        continue;

                    LineRenderer lr = _tradeArcPool[used++];
                    lr.startColor = arcStart;
                    lr.endColor = arcEnd;
                    lr.startWidth = width;
                    lr.endWidth = width;

                    Vector2 mid = (a + b) * 0.5f;
                    Vector2 delta = b - a;
                    float dist = delta.magnitude;
                    Vector2 perp = dist > 0.01f ? new Vector2(-delta.y, delta.x) / dist : Vector2.up;
                    Vector2 ctrl = mid + perp * Mathf.Clamp(dist * 0.18f, 1.5f, 9f);

                    for (int s = 0; s < TradeArcSegments; s++)
                    {
                        float t = s / (float)(TradeArcSegments - 1);
                        float inv = 1f - t;
                        Vector2 p = inv * inv * a + 2f * inv * t * ctrl + t * t * b;
                        _arcPointBuffer[s] = new Vector3(p.x, p.y, TradeArcZ);
                    }
                    lr.SetPositions(_arcPointBuffer);
                    lr.enabled = true;
                }
            }

            for (int i = used; i < _tradeArcPool.Count; i++)
            {
                _tradeArcPool[i].enabled = false;
            }
        }

        private void UpdateFocusLabel(CampaignState state, int selectedFiefId, int hoveredFiefId)
        {
            if (_focusLabel == null) return;

            int focusId = hoveredFiefId > 0 ? hoveredFiefId : selectedFiefId;
            if (focusId <= 0 || _world == null)
            {
                _focusLabel.boundId = -1;
                _focusLabel.root.SetActive(false);
                return;
            }

            CongiaFiefDef def = _world.GetFief(focusId);
            if (def == null)
            {
                _focusLabel.boundId = -1;
                _focusLabel.root.SetActive(false);
                return;
            }

            _focusLabel.boundId = focusId;
            SetHaloLabelText(_focusLabel, def.DisplayName);
            float zoomScale = ComputeZoomCurve(_lastLodZoom > 0f ? _lastLodZoom : 28f, 0.48f, 1.42f, 0.78f);
            _focusLabel.tr.position = new Vector3(def.worldX, def.worldY + 1.15f * zoomScale, FocusLabelZ);
            _focusLabel.root.SetActive(true);
        }

    }
}
