using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

namespace WarGame.Campaign
{
    public partial class WorldMapRenderer
    {
        public const float MinLodZoom = 3.2f;
        public const float MaxLodZoom = 56f;
        public const float LodFarMinZoom = 32f;     // Far (Continental): zoom > 32f
        public const float LodCloseMaxZoom = 14f;   // Close (Local Frontier): zoom <= 14f
        private const float ZoomCurveExponent = 0.72f;

        /// <summary>
        /// Concave non-linear scale curve across [MinLodZoom .. MaxLodZoom]: keeps icons small and clean
        /// when zoomed in tight so parchment terrain dominates, while preserving clickable legibility at max zoom.
        /// </summary>
        private static float ComputeZoomCurve(float zoom, float minScale, float maxScale, float exponent = ZoomCurveExponent)
        {
            float t = Mathf.Clamp01(Mathf.InverseLerp(MinLodZoom, MaxLodZoom, zoom));
            return Mathf.Lerp(minScale, maxScale, Mathf.Pow(t, exponent));
        }

        private static float ComputeSmoothFadeIn(float zoom, float hiddenAboveZoom, float fullBelowZoom)
        {
            return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(hiddenAboveZoom, fullBelowZoom, zoom));
        }

        private void ApplyZoomLod(float zoom)
        {
            // 1. Settlement markers LOD by tier (~28-34% smaller baseline scales)
            float capScale = ComputeZoomCurve(zoom, 0.50f, 1.65f);
            float cityScale = ComputeZoomCurve(zoom, 0.38f, 0.90f);
            float townScale = ComputeZoomCurve(zoom, 0.28f, 0.62f);
            float villageScale = ComputeZoomCurve(zoom, 0.21f, 0.42f);

            float cityFade = ComputeSmoothFadeIn(zoom, 32f, 28f);
            float townFade = ComputeSmoothFadeIn(zoom, 16f, 13f);
            float villageFade = ComputeSmoothFadeIn(zoom, 14f, 11f);

            bool highlightMarkets = (_lastActiveView == CampaignMapView.Economy || _lastMapMode == MapMode.TradeProsperity);

            for (int i = 0; i < _settlementMarkers.Count; i++)
            {
                SettlementMarkerSlot m = _settlementMarkers[i];
                bool alwaysShow = (m.tier == FiefTier.Capital) ||
                                  (m.fiefId == _lastSelectedFiefId) ||
                                  (m.fiefId == _lastHoveredFiefId) ||
                                  (highlightMarkets && m.isMarketCenter && zoom <= 42f);

                bool visible;
                float s;
                float alpha = 1f;
                switch (m.tier)
                {
                    case FiefTier.Capital:
                        visible = true;
                        s = capScale;
                        break;
                    case FiefTier.City:
                        visible = alwaysShow || cityFade > 0.02f;
                        s = cityScale;
                        alpha = alwaysShow ? 1f : cityFade;
                        break;
                    case FiefTier.Town:
                        visible = alwaysShow || townFade > 0.02f;
                        s = townScale;
                        alpha = alwaysShow ? 1f : townFade;
                        break;
                    default:
                        visible = alwaysShow || villageFade > 0.02f;
                        s = villageScale;
                        alpha = alwaysShow ? 1f : villageFade;
                        break;
                }

                if (m.go.activeSelf != visible)
                    m.go.SetActive(visible);
                if (visible)
                {
                    m.tr.localScale = new Vector3(s, s, 1f);
                    if (m.icon != null)
                    {
                        Color ic = m.icon.color;
                        ic.a = (m.tier == FiefTier.Capital ? 1f : 0.94f) * alpha;
                        m.icon.color = ic;
                    }
                    if (m.marketRing != null && m.marketRing.gameObject.activeSelf)
                    {
                        Color rc = m.marketRing.color;
                        rc.a = alpha * 0.92f;
                        m.marketRing.color = rc;
                    }
                }
            }

            // 2. Kingdom labels dominate Far (Continental) view and fade smoothly out when deeply zoomed in
            float kingdomScale = ComputeZoomCurve(zoom, 0.42f, 1.65f, 0.85f);
            float kingdomAlpha = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(10f, 24f, zoom));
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

            // 3. Capital labels visible across Far, Mid, and Close views
            float capLblScale = ComputeZoomCurve(zoom, 0.42f, 1.32f, 0.80f);
            bool showCapLabels = zoom <= 56f;
            for (int i = 0; i < _capitalLabels.Count; i++)
            {
                HaloLabelSlot cl = _capitalLabels[i];
                if (cl.root.activeSelf != showCapLabels)
                    cl.root.SetActive(showCapLabels);
                if (showCapLabels)
                {
                    cl.tr.localScale = new Vector3(capLblScale, capLblScale, 1f);
                    if (TryGetFiefWorldPos(cl.boundId, out Vector2 pos))
                        cl.tr.position = new Vector3(pos.x, pos.y + 1.15f * capScale, SettlementLabelZ);
                }
            }

            // 4. Focus label scale
            if (_focusLabel != null && _focusLabel.root.activeSelf)
            {
                float focusScale = ComputeZoomCurve(zoom, 0.48f, 1.42f, 0.78f);
                _focusLabel.tr.localScale = new Vector3(focusScale, focusScale, 1f);
                if (TryGetFiefWorldPos(_focusLabel.boundId, out Vector2 pos))
                    _focusLabel.tr.position = new Vector3(pos.x, pos.y + 1.15f * focusScale, FocusLabelZ);
            }

            // 5. Army banners scale cleanly with ~30-35% smaller baseline & 3-tier visibility
            float aiBannerScale = ComputeZoomCurve(zoom, 0.62f, 1.78f);
            float playerBannerScale = aiBannerScale * 1.24f;
            float aiZoomFade = ComputeSmoothFadeIn(zoom, 32f, 28f);
            bool showAiCounts = zoom <= 24f && _lastActiveView == CampaignMapView.Campaign;

            for (int i = 0; i < _armyPool.Count; i++)
            {
                ArmyBannerSlot a = _armyPool[i];
                if (!a.root.activeSelf) continue;
                float viewScaleMult = 1f;
                if (!a.isPlayer)
                {
                    if (_lastActiveView == CampaignMapView.Politics) viewScaleMult = 0.85f;
                    else if (_lastActiveView == CampaignMapView.Economy) viewScaleMult = 0.75f;
                }
                float s = (a.isPlayer ? playerBannerScale : aiBannerScale) * viewScaleMult;
                a.tr.localScale = new Vector3(s, s, 1f);
                a.countRenderer.enabled = a.isPlayer || (showAiCounts && aiZoomFade > 0.15f);
            }

            // 6. Siege badges & march lines scale gently (~30-38% leaner)
            float siegeScale = ComputeZoomCurve(zoom, 0.58f, 1.54f);
            if (_lastActiveView == CampaignMapView.Politics) siegeScale *= 0.72f;
            for (int i = 0; i < _siegePool.Count; i++)
            {
                if (_siegePool[i].root.activeSelf)
                    _siegePool[i].tr.localScale = new Vector3(siegeScale, siegeScale, 1f);
            }

            float mw = ComputeZoomCurve(zoom, 0.11f, 0.36f, 0.78f);
            for (int i = 0; i < _playerPathSegments.Count; i++)
            {
                if (_playerPathSegments[i].enabled)
                {
                    _playerPathSegments[i].startWidth = mw;
                    _playerPathSegments[i].endWidth = mw * 0.88f;
                }
            }

            float hw = ComputeZoomCurve(zoom, 0.09f, 0.28f, 0.78f);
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
                float rs = ComputeZoomCurve(zoom, 0.75f, 1.85f) * (_playerIsPursuing ? 1.15f : 1.0f);
                _playerTargetRing.transform.localScale = new Vector3(rs, rs, 1f);
            }
        }

        private void UpdateDynamicSettlementLabels(Camera cam, float zoom)
        {
            if (zoom > 26f || _world == null)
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

            // Mid zoom (<= 26f): Major Cities fade in (26f -> 22f).
            // Close zoom (<= 14f): All Minor Fief labels (Towns & Villages) fade in cleanly!
            bool allowMinorFiefs = zoom <= LodCloseMaxZoom;
            float cityLblAlpha = ComputeSmoothFadeIn(zoom, 26f, 22f);
            float minorLblAlpha = ComputeSmoothFadeIn(zoom, 14f, 11.5f);
            float lblScale = ComputeZoomCurve(zoom, 0.34f, 0.88f, 0.80f);
            float yOffset = 0.78f * lblScale;

            Color cMain = new Color(InkDark.r, InkDark.g, InkDark.b, InkDark.a * cityLblAlpha);
            Color cHalo = new Color(ParchmentHalo.r, ParchmentHalo.g, ParchmentHalo.b, ParchmentHalo.a * cityLblAlpha);
            Color mMain = new Color(InkDark.r, InkDark.g, InkDark.b, InkDark.a * minorLblAlpha);
            Color mHalo = new Color(ParchmentHalo.r, ParchmentHalo.g, ParchmentHalo.b, ParchmentHalo.a * minorLblAlpha);

            _placedLabelRects.Clear();
            for (int i = 0; i < _capitalLabels.Count; i++)
            {
                HaloLabelSlot cl = _capitalLabels[i];
                if (!cl.root.activeSelf) continue;
                Vector3 p = cl.tr.position;
                _placedLabelRects.Add(new Rect(p.x - 3.6f, p.y - 1.0f, 7.2f, 2.0f));
            }
            if (_focusLabel != null && _focusLabel.root.activeSelf)
            {
                Vector3 p = _focusLabel.tr.position;
                _placedLabelRects.Add(new Rect(p.x - 3.6f, p.y - 1.0f, 7.2f, 2.0f));
            }

            int used = 0;
            for (int pass = 0; pass < 2 && used < _dynamicSettlementLabels.Count; pass++)
            {
                if (pass == 1 && !allowMinorFiefs) break;

                for (int i = 0; i < _settlementMarkers.Count && used < _dynamicSettlementLabels.Count; i++)
                {
                    SettlementMarkerSlot m = _settlementMarkers[i];
                    if (m.tier == FiefTier.Capital) continue;
                    if (m.fiefId == _lastHoveredFiefId || m.fiefId == _lastSelectedFiefId) continue;

                    if (pass == 0 && m.tier != FiefTier.City) continue;
                    if (pass == 1 && m.tier == FiefTier.City) continue;

                    if (m.worldPos.x < minX || m.worldPos.x > maxX || m.worldPos.y < minY || m.worldPos.y > maxY)
                        continue;

                    CongiaFiefDef def = _world.GetFief(m.fiefId);
                    if (def == null) continue;
                    string label = def.DisplayName;
                    if (string.IsNullOrEmpty(label)) continue;

                    float approxW = (label.Length * 0.40f + 0.85f) * lblScale;
                    float approxH = 0.96f * lblScale;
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
                    slot.mainText.color = pass == 0 ? cMain : mMain;
                    slot.haloA.color = pass == 0 ? cHalo : mHalo;
                    slot.haloB.color = pass == 0 ? cHalo : mHalo;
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

            // If RefreshArmyTransformsFast didn't run this frame (e.g. paused), still fade trails & rock ships gently
            if (_fastTransformUpdatedFrame != Time.frameCount)
            {
                TickTrailParticles(Time.unscaledDeltaTime);
                float aiScale = ComputeZoomCurve(zoom, 0.62f, 1.78f);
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
                    float baseScale = ComputeZoomCurve(zoom, 0.75f, 1.85f) * 1.15f * pulse;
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
