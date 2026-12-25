using System.Collections.Generic;
using UnityEngine;

namespace WarGame.Campaign
{
    public partial class WorldMapRenderer
    {
        private class RogueMarkerSlot
        {
            public GameObject root;
            public Transform tr;
            public SpriteRenderer ring;
            public SpriteRenderer icon;
            public TextMesh countText;
            public MeshRenderer countRenderer;
            public int boundBandId = -1;
            public int boundHideoutId = -1;
            public int cachedCount = -1;
            public RogueBandKind kind;
        }

        private const float RogueZ = 0.28f;
        private const float HideoutZ = 0.46f;

        private static Sprite _banditSprite;
        private static Sprite _deserterSprite;
        private static Sprite _smugglerSprite;
        private static Sprite _hideoutSprite;
        private static Sprite _rogueRingSprite;

        private Transform _rogueContainer;
        private readonly List<RogueMarkerSlot> _roguePool = new List<RogueMarkerSlot>(28);

        public void UpdateRogueOverlays(CampaignState state, float zoom)
        {
            if (!_isInitialized) return;
            if (_rogueContainer == null)
                _rogueContainer = CreateChildContainer("FrontierRogues");

            float zoomFade = ComputeSmoothFadeIn(zoom, LodCloseMaxZoom, 11f);
            if (state == null ||
                !CampaignFeatureFlagsRegistry.Get(state).enableFrontierRogues ||
                !RogueStateRegistry.TryGet(state, out RogueWorldState rogues) ||
                !rogues.initialized ||
                zoomFade <= 0.02f)
            {
                HideAllRogueSlots(0);
                return;
            }

            EnsureRogueSprites();

            float visionMult = GetPlayerVisionMultiplier();
            float baseScale = ComputeZoomCurve(zoom, 0.58f, 1.56f);
            bool showCounts = zoom <= LodCloseMaxZoom && _lastActiveView == CampaignMapView.Campaign;
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 3.8f);

            int used = 0;

            // 1. Discovered active wilderness Hideouts (strictly hidden until discovered!)
            if (rogues.hideouts != null)
            {
                for (int i = 0; i < rogues.hideouts.Count; i++)
                {
                    RogueHideoutState h = rogues.hideouts[i];
                    if (h == null || h.isCleared || !h.isDiscovered) continue;

                    RogueMarkerSlot slot = EnsureRogueSlot(used++);
                    slot.boundBandId = -1;
                    slot.boundHideoutId = h.hideoutId;
                    slot.kind = RogueBandKind.RoadBandits;

                    float alpha = (_lastActiveView == CampaignMapView.Campaign ? 1.0f
                        : (_lastActiveView == CampaignMapView.Economy ? 0.50f : 0.42f)) * zoomFade;
                    float viewScale = _lastActiveView == CampaignMapView.Politics ? 0.80f : 1.0f;

                    slot.tr.position = new Vector3(h.worldX, h.worldY, HideoutZ);
                    float s = baseScale * (1.05f + h.tier * 0.10f) * viewScale;
                    slot.tr.localScale = new Vector3(s, s, 1f);

                    slot.icon.sprite = _hideoutSprite;
                    slot.icon.color = new Color(0.95f, 0.55f, 0.24f, alpha);
                    slot.icon.sortingOrder = 16;

                    slot.ring.sprite = _rogueRingSprite;
                    slot.ring.enabled = true;
                    slot.ring.color = new Color(0.92f, 0.30f, 0.16f, alpha * (0.45f + 0.40f * pulse));
                    slot.ring.transform.localScale = Vector3.one * (1.15f + 0.20f * pulse);
                    slot.ring.sortingOrder = 15;

                    slot.countRenderer.enabled = showCounts;
                    if (showCounts)
                    {
                        int garCount = h.garrisonSquads != null ? h.garrisonSquads.Count : 0;
                        if (slot.cachedCount != garCount)
                        {
                            slot.cachedCount = garCount;
                            slot.countText.text = $"!{garCount}";
                        }
                    }

                    if (!slot.root.activeSelf) slot.root.SetActive(true);
                }
            }

            // 2. Visible roaming rogue bands (strictly respecting Fog of War, Hard Shroud & F1/F2/F3 Map Views)
            if (rogues.bands != null)
            {
                int playerKId = GetPlayerKingdomId(state);
                bool fogEnabled = CampaignFeatureFlagsRegistry.Get(state).enableFogOfWar;
                for (int i = 0; i < rogues.bands.Count; i++)
                {
                    RogueBandState b = rogues.bands[i];
                    if (b == null || b.status != RogueBandStatus.Active) continue;
                    if (fogEnabled && playerKId > 0 && b.currentFiefId > 0 &&
                        CampaignIntelEngine.GetFiefVisibility(state, playerKId, b.currentFiefId) == IntelVisibility.HardShroud)
                        continue;
                    if (!RogueBandEngine.IsBandVisibleToPlayer(state, _world, b, visionMult)) continue;

                    RogueMarkerSlot slot = EnsureRogueSlot(used++);
                    slot.boundBandId = b.bandId;
                    slot.boundHideoutId = -1;
                    slot.kind = b.kind;

                    float alpha;
                    float viewScale = 1.0f;
                    bool highlightRing = false;
                    Color iconColor;
                    Color ringColor;

                    if (b.kind == RogueBandKind.Smugglers)
                    {
                        alpha = (_lastActiveView == CampaignMapView.Politics ? 0.45f : 1.0f) * zoomFade;
                        viewScale = _lastActiveView == CampaignMapView.Economy ? 1.18f : (_lastActiveView == CampaignMapView.Politics ? 0.82f : 1.0f);
                        highlightRing = _lastActiveView == CampaignMapView.Economy;
                        iconColor = new Color(0.24f, 0.82f, 0.72f, alpha);
                        ringColor = new Color(0.96f, 0.82f, 0.30f, alpha * (0.65f + 0.30f * pulse));
                    }
                    else if (b.kind == RogueBandKind.WarDeserters)
                    {
                        alpha = (_lastActiveView == CampaignMapView.Campaign ? 1.0f
                            : (_lastActiveView == CampaignMapView.Politics ? 0.45f : 0.30f)) * zoomFade;
                        viewScale = (_lastActiveView == CampaignMapView.Politics ? 0.80f : 1.0f) * (b.tierLevel >= 2 ? 1.24f : (b.tierLevel == 1 ? 1.08f : 0.96f));
                        highlightRing = b.tierLevel >= 2 && _lastActiveView == CampaignMapView.Campaign;
                        iconColor = b.tierLevel >= 2
                            ? new Color(0.88f, 0.56f, 0.22f, alpha)
                            : new Color(0.76f, 0.62f, 0.42f, alpha);
                        ringColor = new Color(0.94f, 0.44f, 0.16f, alpha * (0.55f + 0.30f * pulse));
                    }
                    else
                    {
                        // Road Bandits
                        alpha = (_lastActiveView == CampaignMapView.Campaign ? 1.0f
                            : (_lastActiveView == CampaignMapView.Economy ? 0.50f : 0.45f)) * zoomFade;
                        viewScale = _lastActiveView == CampaignMapView.Politics ? 0.82f : 0.95f;
                        iconColor = new Color(0.76f, 0.18f, 0.18f, alpha);
                        ringColor = new Color(0.88f, 0.22f, 0.18f, alpha * 0.50f);
                        highlightRing = _lastActiveView == CampaignMapView.Economy;
                    }

                    slot.tr.position = new Vector3(b.worldX, b.worldY, RogueZ);
                    float s = baseScale * viewScale;
                    slot.tr.localScale = new Vector3(s, s, 1f);

                    slot.icon.sprite = b.kind == RogueBandKind.Smugglers ? _smugglerSprite
                        : (b.kind == RogueBandKind.WarDeserters ? _deserterSprite : _banditSprite);
                    slot.icon.color = iconColor;
                    slot.icon.sortingOrder = 17;

                    slot.ring.sprite = _rogueRingSprite;
                    slot.ring.enabled = highlightRing;
                    if (highlightRing)
                    {
                        slot.ring.color = ringColor;
                        slot.ring.transform.localScale = Vector3.one * (1.12f + 0.14f * pulse);
                    }
                    slot.ring.sortingOrder = 16;

                    slot.countRenderer.enabled = showCounts || (b.kind == RogueBandKind.Smugglers && _lastActiveView == CampaignMapView.Economy && zoom <= LodCloseMaxZoom);
                    if (slot.countRenderer.enabled)
                    {
                        int sqCount = b.GetActiveSquadCount();
                        if (slot.cachedCount != sqCount)
                        {
                            slot.cachedCount = sqCount;
                            slot.countText.text = sqCount.ToString();
                        }
                    }

                    if (!slot.root.activeSelf) slot.root.SetActive(true);
                }
            }

            HideAllRogueSlots(used);
        }

        /// <summary>
        /// Picks the closest visible rogue band or discovered hideout within maxRadius (scaled with zoom).
        /// Returns true when found, populating bandId or hideoutId.
        /// </summary>
        public bool TryPickRogueAtWorldPos(
            CampaignState state,
            Vector2 worldPos,
            out int bandId,
            out int hideoutId,
            out RogueBandKind kind,
            float maxRadius = 2.4f)
        {
            bandId = -1;
            hideoutId = -1;
            kind = RogueBandKind.RoadBandits;

            if (!_isInitialized || state == null ||
                !CampaignFeatureFlagsRegistry.Get(state).enableFrontierRogues ||
                !RogueStateRegistry.TryGet(state, out RogueWorldState rogues))
                return false;

            float zoom = _lastLodZoom > 0f ? _lastLodZoom : (Camera.main != null ? Camera.main.orthographicSize : 28f);
            float zoomScale = ComputeZoomCurve(zoom, 0.56f, 1.32f);
            float effR = Mathf.Max(0.75f, maxRadius * zoomScale);
            float bestDistSq = effR * effR;
            float visionMult = GetPlayerVisionMultiplier();

            if (rogues.bands != null)
            {
                for (int i = 0; i < rogues.bands.Count; i++)
                {
                    RogueBandState b = rogues.bands[i];
                    if (b == null || b.status != RogueBandStatus.Active) continue;
                    if (!RogueBandEngine.IsBandVisibleToPlayer(state, _world, b, visionMult)) continue;
                    float dx = b.worldX - worldPos.x;
                    float dy = b.worldY - worldPos.y;
                    float dSq = dx * dx + dy * dy;
                    if (dSq < bestDistSq)
                    {
                        bestDistSq = dSq;
                        bandId = b.bandId;
                        hideoutId = -1;
                        kind = b.kind;
                    }
                }
            }

            if (rogues.hideouts != null)
            {
                for (int i = 0; i < rogues.hideouts.Count; i++)
                {
                    RogueHideoutState h = rogues.hideouts[i];
                    if (h == null || h.isCleared || !h.isDiscovered) continue;
                    float dx = h.worldX - worldPos.x;
                    float dy = h.worldY - worldPos.y;
                    float dSq = dx * dx + dy * dy;
                    if (dSq < bestDistSq)
                    {
                        bestDistSq = dSq;
                        bandId = -1;
                        hideoutId = h.hideoutId;
                        kind = RogueBandKind.RoadBandits;
                    }
                }
            }

            return bandId > 0 || hideoutId > 0;
        }

        private void HideAllRogueSlots(int startIdx)
        {
            for (int i = startIdx; i < _roguePool.Count; i++)
            {
                if (_roguePool[i] != null && _roguePool[i].root.activeSelf)
                {
                    _roguePool[i].boundBandId = -1;
                    _roguePool[i].boundHideoutId = -1;
                    _roguePool[i].root.SetActive(false);
                }
            }
        }

        private RogueMarkerSlot EnsureRogueSlot(int idx)
        {
            while (_roguePool.Count <= idx)
            {
                var go = new GameObject($"RogueMarker_{_roguePool.Count}");
                go.transform.SetParent(_rogueContainer, false);

                var ringGo = new GameObject("Ring");
                ringGo.transform.SetParent(go.transform, false);
                var ring = ringGo.AddComponent<SpriteRenderer>();

                var iconGo = new GameObject("Icon");
                iconGo.transform.SetParent(go.transform, false);
                var icon = iconGo.AddComponent<SpriteRenderer>();

                var countGo = new GameObject("Count");
                countGo.transform.SetParent(go.transform, false);
                countGo.transform.localPosition = new Vector3(0f, -0.52f, -0.05f);
                var tm = countGo.AddComponent<TextMesh>();
                tm.font = _labelFont != null ? _labelFont : ProceduralArt.GetGameFont();
                tm.fontSize = 28;
                tm.characterSize = 0.08f;
                tm.anchor = TextAnchor.UpperCenter;
                tm.alignment = TextAlignment.Center;
                tm.color = new Color(0.98f, 0.94f, 0.84f, 1f);
                var mr = countGo.GetComponent<MeshRenderer>();
                mr.sortingOrder = 18;

                go.SetActive(false);
                _roguePool.Add(new RogueMarkerSlot
                {
                    root = go,
                    tr = go.transform,
                    ring = ring,
                    icon = icon,
                    countText = tm,
                    countRenderer = mr
                });
            }
            return _roguePool[idx];
        }

        private static float GetPlayerVisionMultiplier()
        {
            if (BattleManager.Instance != null && BattleManager.Instance.Skills != null)
                return BattleManager.Instance.Skills.GetVisionRangeMultiplier();
            return 1.0f;
        }

        private static void EnsureRogueSprites()
        {
            if (_banditSprite != null) return;
            _banditSprite = CreateShapeSprite(32, (x, y) =>
            {
                // Ragged crimson pennant + crossed notch silhouette
                float nx = (x - 16f) / 13f;
                float ny = (y - 16f) / 13f;
                bool banner = Mathf.Abs(nx) < 0.72f && ny > -0.82f && ny < 0.82f && !(ny < -0.35f && Mathf.Abs(nx) < 0.30f);
                if (!banner) return 0f;
                bool border = Mathf.Abs(nx) > 0.56f || ny > 0.66f;
                return border ? 1f : 0.88f;
            });

            _deserterSprite = CreateShapeSprite(32, (x, y) =>
            {
                // Military heater shield silhouette
                float nx = Mathf.Abs(x - 16f) / 12f;
                float ny = (y - 16f) / 13f;
                float halfW = ny > 0.1f ? 0.85f : Mathf.Lerp(0f, 0.85f, Mathf.InverseLerp(-0.92f, 0.1f, ny));
                bool inside = ny >= -0.92f && ny <= 0.82f && nx <= halfW;
                if (!inside) return 0f;
                // Broken diagonal slash gap for deserter visual distinction
                float slash = Mathf.Abs((x - 16f) * 0.75f + (y - 16f) * 0.65f);
                if (slash < 1.15f && y > 9 && y < 23) return 0.32f;
                return 1f;
            });

            _smugglerSprite = CreateShapeSprite(32, (x, y) =>
            {
                // Diamond lantern/crate icon
                float d = Mathf.Abs(x - 16f) / 12f + Mathf.Abs(y - 16f) / 12f;
                if (d > 1.0f) return 0f;
                if (d < 0.36f) return 0.45f; // lantern core contrast
                return 1f;
            });

            _hideoutSprite = CreateShapeSprite(32, (x, y) =>
            {
                // Camp tent / palisade peak
                float nx = Mathf.Abs(x - 16f) / 13f;
                float ny = (y - 6f) / 20f;
                if (ny < 0f || ny > 1f) return 0f;
                float tentW = 1f - ny * 0.95f;
                if (nx > tentW) return 0f;
                if (ny < 0.40f && nx < 0.28f) return 0.28f; // dark doorway
                return 1f;
            });

            _rogueRingSprite = CreateShapeSprite(48, (x, y) =>
            {
                float d = Vector2.Distance(new Vector2(x, y), new Vector2(24f, 24f)) / 22f;
                if (d < 0.72f || d > 1.0f) return 0f;
                return 1f - Mathf.Abs(d - 0.86f) / 0.14f;
            });
        }

        private static Sprite CreateShapeSprite(int size, System.Func<float, float, float> alphaFn)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float a = Mathf.Clamp01(alphaFn(x + 0.5f, y + 0.5f));
                    byte ab = (byte)Mathf.RoundToInt(a * 255f);
                    px[y * size + x] = new Color32(255, 255, 255, ab);
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        }
    }
}
