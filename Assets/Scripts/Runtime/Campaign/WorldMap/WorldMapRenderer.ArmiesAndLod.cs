using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

namespace WarGame.Campaign
{
    public partial class WorldMapRenderer
    {
        private void ApplyZoomLod(float zoom)
        {
            float zoomNorm = Mathf.InverseLerp(6f, 56f, zoom);

            // 1. Settlement markers LOD by tier
            float capScale = Mathf.Lerp(0.75f, 2.30f, zoomNorm);
            float cityScale = Mathf.Lerp(0.55f, 1.25f, zoomNorm);
            float townScale = Mathf.Lerp(0.42f, 0.85f, zoomNorm);
            float villageScale = Mathf.Lerp(0.32f, 0.60f, zoomNorm);

            bool showCities = zoom <= 38f;
            bool showTowns = zoom <= 24f;
            bool showVillages = zoom <= 15f;
            bool highlightMarkets = (_lastMapMode == MapMode.TradeProsperity);

            for (int i = 0; i < _settlementMarkers.Count; i++)
            {
                SettlementMarkerSlot m = _settlementMarkers[i];
                bool alwaysShow = (m.tier == FiefTier.Capital) ||
                                  (m.fiefId == _lastSelectedFiefId) ||
                                  (m.fiefId == _lastHoveredFiefId) ||
                                  (highlightMarkets && m.isMarketCenter && zoom <= 48f);

                bool visible;
                float s;
                switch (m.tier)
                {
                    case FiefTier.Capital:
                        visible = true;
                        s = capScale;
                        break;
                    case FiefTier.City:
                        visible = alwaysShow || showCities;
                        s = cityScale;
                        break;
                    case FiefTier.Town:
                        visible = alwaysShow || showTowns;
                        s = townScale;
                        break;
                    default:
                        visible = alwaysShow || showVillages;
                        s = villageScale;
                        break;
                }

                if (m.go.activeSelf != visible)
                    m.go.SetActive(visible);
                if (visible)
                    m.tr.localScale = new Vector3(s, s, 1f);
            }

            // 2. Kingdom labels scale smoothly with zoom and gently fade out when deeply zoomed in
            float kingdomScale = Mathf.Lerp(0.45f, 1.75f, zoomNorm);
            float kingdomAlpha = Mathf.InverseLerp(10f, 18f, zoom);
            Color kMain = new Color(KingdomInk.r, KingdomInk.g, KingdomInk.b, KingdomInk.a * kingdomAlpha);
            Color kHalo = new Color(ParchmentHalo.r, ParchmentHalo.g, ParchmentHalo.b, ParchmentHalo.a * kingdomAlpha);
            bool showKingdomLabels = kingdomAlpha > 0.03f;

            for (int i = 0; i < _kingdomLabels.Count; i++)
            {
                HaloLabelSlot kl = _kingdomLabels[i];
                if (kl.boundId <= 0) continue;
                kl.tr.localScale = new Vector3(kingdomScale, kingdomScale, 1f);
                kl.mainText.color = kMain;
                kl.haloA.color = kHalo;
                kl.haloB.color = kHalo;
                if (kl.root.activeSelf != showKingdomLabels)
                    kl.root.SetActive(showKingdomLabels);
            }

            // 3. Capital labels scale gently with zoom
            float capLblScale = Mathf.Lerp(0.50f, 1.45f, zoomNorm);
            bool showCapLabels = zoom <= 52f;
            for (int i = 0; i < _capitalLabels.Count; i++)
            {
                HaloLabelSlot cl = _capitalLabels[i];
                if (cl.root.activeSelf != showCapLabels)
                    cl.root.SetActive(showCapLabels);
                if (showCapLabels)
                {
                    cl.tr.localScale = new Vector3(capLblScale, capLblScale, 1f);
                    if (TryGetFiefWorldPos(cl.boundId, out Vector2 pos))
                        cl.tr.position = new Vector3(pos.x, pos.y + 1.25f * capScale, SettlementLabelZ);
                }
            }

            // 4. Focus label scale
            if (_focusLabel != null && _focusLabel.root.activeSelf)
            {
                float focusScale = Mathf.Lerp(0.60f, 1.65f, zoomNorm);
                _focusLabel.tr.localScale = new Vector3(focusScale, focusScale, 1f);
                if (TryGetFiefWorldPos(_focusLabel.boundId, out Vector2 pos))
                    _focusLabel.tr.position = new Vector3(pos.x, pos.y + 1.35f * focusScale, FocusLabelZ);
            }

            // 5. Army banners scale cleanly across close-up (6f) through overview (56f)
            float aiBannerScale = Mathf.Lerp(0.95f, 2.55f, zoomNorm);
            float playerBannerScale = aiBannerScale * 1.24f;
            bool showAiCounts = zoom <= 32f;

            for (int i = 0; i < _armyPool.Count; i++)
            {
                ArmyBannerSlot a = _armyPool[i];
                if (!a.root.activeSelf) continue;
                float s = a.isPlayer ? playerBannerScale : aiBannerScale;
                a.tr.localScale = new Vector3(s, s, 1f);
                a.countRenderer.enabled = a.isPlayer || showAiCounts;
            }

            // 6. Siege badges & march lines scale gently
            float siegeScale = Mathf.Lerp(0.85f, 2.20f, zoomNorm);
            for (int i = 0; i < _siegePool.Count; i++)
            {
                if (_siegePool[i].root.activeSelf)
                    _siegePool[i].tr.localScale = new Vector3(siegeScale, siegeScale, 1f);
            }

            float mw = Mathf.Lerp(0.18f, 0.54f, zoomNorm);
            for (int i = 0; i < _playerPathSegments.Count; i++)
            {
                if (_playerPathSegments[i].enabled)
                {
                    _playerPathSegments[i].startWidth = mw;
                    _playerPathSegments[i].endWidth = mw * 0.88f;
                }
            }

            float hw = Mathf.Lerp(0.14f, 0.40f, zoomNorm);
            for (int i = 0; i < _hoverPathSegments.Count; i++)
            {
                if (_hoverPathSegments[i].enabled)
                {
                    _hoverPathSegments[i].startWidth = hw;
                    _hoverPathSegments[i].endWidth = hw * 0.88f;
                }
            }

            if (_playerTargetRing != null && _playerTargetRing.gameObject.activeSelf)
            {
                float rs = Mathf.Lerp(1.1f, 2.7f, zoomNorm) * (_playerIsPursuing ? 1.15f : 1.0f);
                _playerTargetRing.transform.localScale = new Vector3(rs, rs, 1f);
            }
        }

        private void UpdateDynamicSettlementLabels(Camera cam, float zoom)
        {
            if (zoom > 24f || _world == null)
            {
                for (int i = 0; i < _dynamicSettlementLabels.Count; i++)
                    _dynamicSettlementLabels[i].root.SetActive(false);
                return;
            }

            float halfH = zoom + 2f;
            float halfW = zoom * cam.aspect + 3f;
            Vector3 cp = cam.transform.position;
            float minX = cp.x - halfW;
            float maxX = cp.x + halfW;
            float minY = cp.y - halfH;
            float maxY = cp.y + halfH;

            bool allowTowns = zoom <= 15f;
            bool allowVillages = zoom <= 10.5f;
            float lblScale = Mathf.Lerp(0.48f, 1.05f, Mathf.InverseLerp(6f, 24f, zoom));
            float yOffset = 0.92f * lblScale;

            _placedLabelRects.Clear();
            for (int i = 0; i < _capitalLabels.Count; i++)
            {
                HaloLabelSlot cl = _capitalLabels[i];
                if (!cl.root.activeSelf) continue;
                Vector3 p = cl.tr.position;
                _placedLabelRects.Add(new Rect(p.x - 4.5f, p.y - 1.2f, 9.0f, 2.4f));
            }
            if (_focusLabel != null && _focusLabel.root.activeSelf)
            {
                Vector3 p = _focusLabel.tr.position;
                _placedLabelRects.Add(new Rect(p.x - 4.5f, p.y - 1.2f, 9.0f, 2.4f));
            }

            int used = 0;
            for (int pass = 0; pass < 2 && used < _dynamicSettlementLabels.Count; pass++)
            {
                if (pass == 1 && !allowTowns) break;

                for (int i = 0; i < _settlementMarkers.Count && used < _dynamicSettlementLabels.Count; i++)
                {
                    SettlementMarkerSlot m = _settlementMarkers[i];
                    if (m.tier == FiefTier.Capital) continue;
                    if (m.fiefId == _lastHoveredFiefId || m.fiefId == _lastSelectedFiefId) continue;

                    if (pass == 0 && m.tier != FiefTier.City) continue;
                    if (pass == 1)
                    {
                        if (m.tier == FiefTier.City) continue;
                        if (m.tier == FiefTier.Village && !allowVillages) continue;
                    }

                    if (m.worldPos.x < minX || m.worldPos.x > maxX || m.worldPos.y < minY || m.worldPos.y > maxY)
                        continue;

                    CongiaFiefDef def = _world.GetFief(m.fiefId);
                    if (def == null) continue;
                    string label = def.DisplayName;
                    if (string.IsNullOrEmpty(label)) continue;

                    float approxW = (label.Length * 0.42f + 1.0f) * lblScale;
                    float approxH = 1.05f * lblScale;
                    float lx = m.worldPos.x;
                    float ly = m.worldPos.y + yOffset;
                    Rect box = new Rect(lx - approxW * 0.5f, ly - approxH * 0.5f, approxW, approxH);

                    if (OverlapsAny(box)) continue;
                    _placedLabelRects.Add(box);

                    HaloLabelSlot slot = _dynamicSettlementLabels[used++];
                    slot.boundId = m.fiefId;
                    SetHaloLabelText(slot, label);
                    slot.tr.position = new Vector3(lx, ly, SettlementLabelZ);
                    slot.tr.localScale = new Vector3(lblScale, lblScale, 1f);
                    slot.root.SetActive(true);
                }
            }

            for (int i = used; i < _dynamicSettlementLabels.Count; i++)
            {
                _dynamicSettlementLabels[i].root.SetActive(false);
            }
        }

        private bool OverlapsAny(Rect candidate)
        {
            for (int i = 0; i < _placedLabelRects.Count; i++)
            {
                if (_placedLabelRects[i].Overlaps(candidate))
                    return true;
            }
            return false;
        }

        private void AnimateLiveOverlays(float zoom)
        {
            float t = Time.unscaledTime;
            float zoomNorm = Mathf.InverseLerp(6f, 56f, zoom);

            // If RefreshArmyTransformsFast didn't run this frame (e.g. paused), still fade trails & rock ships gently
            if (_fastTransformUpdatedFrame != Time.frameCount)
            {
                TickTrailParticles(Time.unscaledDeltaTime);
                float aiScale = Mathf.Lerp(0.95f, 2.55f, zoomNorm);
                float playerScale = aiScale * 1.24f;
                for (int i = 0; i < _armyPool.Count; i++)
                {
                    ArmyBannerSlot a = _armyPool[i];
                    if (!a.root.activeSelf || (!a.isAtSea && !a.isMoving)) continue;
                    ApplyArmyTokenPose(a, a.isPlayer ? playerScale : aiScale, t);
                }
            }

            // Pulsing crimson siege rings
            float ringPulse = 1.95f + 0.35f * Mathf.Sin(t * 4.2f);
            float ringAlpha = 0.65f + 0.30f * Mathf.Sin(t * 4.2f);
            for (int i = 0; i < _siegePool.Count; i++)
            {
                SiegeBadgeSlot s = _siegePool[i];
                if (!s.root.activeSelf) continue;
                s.ring.transform.localScale = new Vector3(ringPulse, ringPulse, 1f);
                s.ring.color = new Color(0.92f, 0.20f, 0.16f, ringAlpha);
            }

            // Destination ring rotation / crimson pursuit reticle pulse
            if (_playerTargetRing != null && _playerTargetRing.gameObject.activeSelf)
            {
                if (_playerIsPursuing)
                {
                    _playerTargetRing.transform.rotation = Quaternion.Euler(0f, 0f, -t * 58f);
                    float pulse = 1.0f + 0.18f * Mathf.Sin(t * 6.5f);
                    float baseScale = Mathf.Lerp(1.1f, 2.7f, zoomNorm) * 1.15f * pulse;
                    _playerTargetRing.transform.localScale = new Vector3(baseScale, baseScale, 1f);
                    _playerTargetRing.color = new Color(0.96f, 0.20f, 0.16f, 0.72f + 0.26f * Mathf.Sin(t * 6.5f));
                }
                else
                {
                    _playerTargetRing.transform.rotation = Quaternion.Euler(0f, 0f, t * 28f);
                }
            }
        }

    }
}
