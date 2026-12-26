using System.Collections.Generic;
using UnityEngine;

namespace WarGame.Campaign
{
    public partial class WorldMapRenderer
    {
        private const int ShroudTexW = 512;
        private const int ShroudTexH = 256;
        private const float ShroudZ = 1.08f;
        private const float GhostArmyZ = 0.34f;
        private const float RevealedOrderZ = 1.16f;
        private const int OrderRevealPoolSize = 12;

        private ushort[] _shroudFiefIds;
        private Color32[] _shroudPixels;
        private Texture2D _shroudTex;
        private Mesh _shroudMesh;
        private Material _shroudMaterial;
        private GameObject _shroudQuadGo;
        private Transform _ghostContainer;
        private Transform _orderRevealContainer;
        private int _lastShroudSignature = int.MinValue;

        private sealed class GhostMarkerSlot
        {
            public GameObject root;
            public Transform tr;
            public SpriteRenderer shield;
            public SpriteRenderer icon;
            public TextMesh ageText;
            public MeshRenderer ageRenderer;
            public int cachedAge = int.MinValue;
            public int boundLordId = -1;
        }

        private readonly List<GhostMarkerSlot> _ghostPool = new List<GhostMarkerSlot>(24);
        private readonly List<LineRenderer> _revealedOrderLines = new List<LineRenderer>(OrderRevealPoolSize);

        private void InitIntelFog()
        {
            _ghostContainer = CreateChildContainer("GhostMarkers");
            _orderRevealContainer = CreateChildContainer("RevealedEnemyOrders");

            if (_idPixels == null || _idTexW <= 0 || _idTexH <= 0)
                return;

            _shroudFiefIds = new ushort[ShroudTexW * ShroudTexH];
            _shroudPixels = new Color32[ShroudTexW * ShroudTexH];

            for (int y = 0; y < ShroudTexH; y++)
            {
                int srcY = Mathf.Clamp((int)((y + 0.5f) / ShroudTexH * _idTexH), 0, _idTexH - 1);
                int dstRow = y * ShroudTexW;
                int srcRow = srcY * _idTexW;
                for (int x = 0; x < ShroudTexW; x++)
                {
                    int srcX = Mathf.Clamp((int)((x + 0.5f) / ShroudTexW * _idTexW), 0, _idTexW - 1);
                    Color32 sample = _idPixels[srcRow + srcX];
                    _shroudFiefIds[dstRow + x] = sample.a > 191 ? (ushort)(sample.r + (sample.g << 8)) : (ushort)0;
                }
            }

            _shroudTex = new Texture2D(ShroudTexW, ShroudTexH, TextureFormat.RGBA32, mipChain: false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            Shader spriteShader = Shader.Find("Sprites/Default");
            _shroudMaterial = new Material(spriteShader) { mainTexture = _shroudTex };

            _shroudQuadGo = new GameObject("HardShroudOverlay");
            _shroudQuadGo.transform.SetParent(_rootGo.transform, false);
            _shroudQuadGo.transform.position = new Vector3(0f, 0f, ShroudZ);

            _shroudMesh = new Mesh
            {
                name = "HardShroudQuadMesh",
                vertices = new[]
                {
                    new Vector3(0f, 0f, 0f),
                    new Vector3(_worldWidth, 0f, 0f),
                    new Vector3(_worldWidth, _worldHeight, 0f),
                    new Vector3(0f, _worldHeight, 0f)
                },
                uv = new[]
                {
                    new Vector2(0f, 0f),
                    new Vector2(1f, 0f),
                    new Vector2(1f, 1f),
                    new Vector2(0f, 1f)
                },
                triangles = new[] { 0, 2, 1, 0, 3, 2 }
            };
            _shroudMesh.RecalculateBounds();

            MeshFilter mf = _shroudQuadGo.AddComponent<MeshFilter>();
            mf.sharedMesh = _shroudMesh;
            MeshRenderer mr = _shroudQuadGo.AddComponent<MeshRenderer>();
            mr.sharedMaterial = _shroudMaterial;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.sortingOrder = 6;
            _shroudQuadGo.SetActive(false);

            BuildRevealedOrderPool();
        }

        private void BuildRevealedOrderPool()
        {
            _revealedOrderLines.Clear();
            if (_orderRevealContainer == null) return;
            for (int i = 0; i < OrderRevealPoolSize; i++)
            {
                GameObject go = new GameObject($"RevealedOrder_{i}");
                go.transform.SetParent(_orderRevealContainer, false);
                LineRenderer lr = go.AddComponent<LineRenderer>();
                lr.useWorldSpace = true;
                lr.sharedMaterial = _dashedLineMaterial != null ? _dashedLineMaterial : _lineMaterial;
                lr.textureMode = LineTextureMode.Tile;
                lr.numCapVertices = 2;
                lr.sortingOrder = 14;
                lr.positionCount = 2;
                lr.startColor = new Color(0.95f, 0.36f, 0.24f, 0.88f);
                lr.endColor = new Color(0.98f, 0.72f, 0.28f, 0.88f);
                lr.enabled = false;
                _revealedOrderLines.Add(lr);
            }
        }

        private int GetPlayerKingdomId(CampaignState state)
        {
            LordState player = state != null ? state.GetPlayerLord() : null;
            return player != null ? player.kingdomId : -1;
        }

        private void UpdateIntelFogOverlays(CampaignState state, float zoom)
        {
            CampaignFeatureFlags flags = CampaignFeatureFlagsRegistry.Get(state);
            if (!flags.enableFogOfWar)
            {
                if (_shroudQuadGo != null && _shroudQuadGo.activeSelf)
                    _shroudQuadGo.SetActive(false);
                _lastShroudSignature = int.MinValue;
                for (int i = 0; i < _ghostPool.Count; i++)
                {
                    _ghostPool[i].boundLordId = -1;
                    if (_ghostPool[i].root.activeSelf) _ghostPool[i].root.SetActive(false);
                }
            }
            else
            {
                UpdateShroudOverlay(state);
                UpdateGhostMarkers(state, zoom);
            }

            if (!flags.enableSpyNetworks)
            {
                for (int i = 0; i < _revealedOrderLines.Count; i++)
                    _revealedOrderLines[i].enabled = false;
            }
            else
            {
                UpdateRevealedEnemyOrders(state, zoom);
            }
        }

        private void UpdateShroudOverlay(CampaignState state)
        {
            if (_shroudQuadGo == null || _shroudTex == null || _shroudFiefIds == null)
                return;

            int playerKId = GetPlayerKingdomId(state);
            CampaignIntelState intel = state != null ? CampaignIntelEngine.GetIntelState(state) : null;
            if (state == null || playerKId <= 0 || intel == null || !intel.initialized)
            {
                if (_shroudQuadGo.activeSelf) _shroudQuadGo.SetActive(false);
                _lastShroudSignature = int.MinValue;
                return;
            }

            if (!_shroudQuadGo.activeSelf) _shroudQuadGo.SetActive(true);

            int sig = unchecked(intel.revision * 397 ^ playerKId * 31 ^ ((int)_lastActiveView * 17) ^ state.totalDays);
            if (sig == _lastShroudSignature) return;
            _lastShroudSignature = sig;

            byte hardAlpha = _lastActiveView == CampaignMapView.Campaign ? (byte)186 : (byte)166;
            byte staleAlpha = _lastActiveView == CampaignMapView.Campaign ? (byte)76 : (byte)58;

            // Precompute per-fief alpha lookup for O(1) texture fill
            var visAlpha = new byte[LutWidth];
            for (int fid = 1; fid < LutWidth; fid++)
            {
                IntelVisibility vis = CampaignIntelEngine.GetFiefVisibility(state, playerKId, fid);
                visAlpha[fid] = vis == IntelVisibility.Live ? (byte)0 : (vis == IntelVisibility.Stale ? staleAlpha : hardAlpha);
            }

            for (int i = 0; i < _shroudFiefIds.Length; i++)
            {
                int fid = _shroudFiefIds[i];
                byte a = (fid > 0 && fid < LutWidth) ? visAlpha[fid] : (byte)0;
                _shroudPixels[i] = new Color32(18, 14, 11, a);
            }

            _shroudTex.SetPixels32(_shroudPixels);
            _shroudTex.Apply(updateMipmaps: false, makeNoLongerReadable: false);
        }

        private void UpdateGhostMarkers(CampaignState state, float zoom)
        {
            int used = 0;
            int playerKId = GetPlayerKingdomId(state);
            float ghostZoomFade = ComputeSmoothFadeIn(zoom, LodFarMinZoom, 28f);
            if (state != null && playerKId > 0 && _ghostContainer != null && ghostZoomFade > 0.02f)
            {
                List<ArmyGhostMarker> ghosts = CampaignIntelEngine.GetGhostMarkers(state, playerKId);
                float scale = ComputeZoomCurve(zoom, 0.60f, 1.56f);
                float viewMult = _lastActiveView == CampaignMapView.Campaign ? 1f : (_lastActiveView == CampaignMapView.Politics ? 0.50f : 0.30f);

                for (int i = 0; i < ghosts.Count; i++)
                {
                    ArmyGhostMarker gm = ghosts[i];
                    if (gm == null) continue;
                    int age = Mathf.Max(0, state.totalDays - gm.lastSeenDay);
                    if (age > CampaignIntelEngine.GhostMarkerMaxAgeDays) continue;

                    GhostMarkerSlot slot = EnsureGhostSlot(used++);
                    slot.boundLordId = gm.lordId;
                    float fade = Mathf.Lerp(0.76f, 0.28f, Mathf.Clamp01(age / (float)CampaignIntelEngine.GhostMarkerMaxAgeDays)) * viewMult * ghostZoomFade;
                    Color kCol = GetCachedKingdomColor(gm.kingdomId);
                    kCol = Color.Lerp(kCol, new Color(0.55f, 0.52f, 0.48f, 1f), 0.42f);
                    kCol.a = fade;
                    slot.shield.color = kCol;
                    slot.icon.color = new Color(0.90f, 0.86f, 0.78f, fade);

                    if (slot.cachedAge != age)
                    {
                        slot.cachedAge = age;
                        slot.ageText.text = $"{age}d ago";
                    }
                    slot.ageText.color = new Color(0.95f, 0.88f, 0.70f, Mathf.Clamp01(fade + 0.14f));
                    slot.ageRenderer.enabled = zoom <= LodCloseMaxZoom && _lastActiveView == CampaignMapView.Campaign;

                    slot.tr.position = new Vector3(gm.worldX, gm.worldY + 0.34f, GhostArmyZ);
                    slot.tr.localScale = new Vector3(scale, scale, 1f);
                    if (!slot.root.activeSelf) slot.root.SetActive(true);
                }
            }

            for (int i = used; i < _ghostPool.Count; i++)
            {
                _ghostPool[i].boundLordId = -1;
                if (_ghostPool[i].root.activeSelf) _ghostPool[i].root.SetActive(false);
            }
        }

        private GhostMarkerSlot EnsureGhostSlot(int index)
        {
            while (_ghostPool.Count <= index)
            {
                GameObject root = new GameObject($"GhostMarker_{_ghostPool.Count}");
                root.transform.SetParent(_ghostContainer, false);

                GameObject shieldGo = new GameObject("Shield");
                shieldGo.transform.SetParent(root.transform, false);
                SpriteRenderer shield = shieldGo.AddComponent<SpriteRenderer>();
                shield.sprite = _armyBannerSprite;
                shield.sortingOrder = 15;

                GameObject iconGo = new GameObject("Icon");
                iconGo.transform.SetParent(root.transform, false);
                iconGo.transform.localPosition = new Vector3(0f, 0.06f, -0.01f);
                iconGo.transform.localScale = new Vector3(0.50f, 0.50f, 1f);
                SpriteRenderer icon = iconGo.AddComponent<SpriteRenderer>();
                icon.sprite = ProceduralArt.GetUnitIconSprite(UnitType.Infantry);
                icon.sortingOrder = 16;

                GameObject lblGo = new GameObject("AgeBadge");
                lblGo.transform.SetParent(root.transform, false);
                lblGo.transform.localPosition = new Vector3(0f, -0.56f, -0.02f);
                lblGo.transform.localScale = new Vector3(0.14f, 0.14f, 1f);
                TextMesh tm = lblGo.AddComponent<TextMesh>();
                tm.font = _labelFont;
                tm.fontSize = 42;
                tm.characterSize = 0.65f;
                tm.anchor = TextAnchor.UpperCenter;
                tm.alignment = TextAlignment.Center;
                tm.text = "0d ago";
                MeshRenderer mr = lblGo.GetComponent<MeshRenderer>();
                if (_labelFont != null) mr.sharedMaterial = _labelFont.material;
                mr.sortingOrder = 17;

                _ghostPool.Add(new GhostMarkerSlot
                {
                    root = root,
                    tr = root.transform,
                    shield = shield,
                    icon = icon,
                    ageText = tm,
                    ageRenderer = mr
                });
            }
            return _ghostPool[index];
        }

        private void UpdateRevealedEnemyOrders(CampaignState state, float zoom)
        {
            int used = 0;
            int playerKId = GetPlayerKingdomId(state);
            FactionIntelSnapshot sn = (state != null && playerKId > 0) ? CampaignIntelEngine.GetIntelState(state)?.GetSnapshot(playerKId) : null;
            if (sn?.revealedOrders != null && _revealedOrderLines.Count > 0)
            {
                float width = ComputeZoomCurve(zoom, 0.11f, 0.30f, 0.78f);
                for (int i = 0; i < sn.revealedOrders.Count && used < _revealedOrderLines.Count; i++)
                {
                    ArmyOrderReveal ord = sn.revealedOrders[i];
                    if (ord == null || ord.expiresOnDay < state.totalDays) continue;
                    LordState target = state.GetLord(ord.targetLordId);
                    if (target?.army == null) continue;

                    Vector2 dst = new Vector2(ord.destWorldX, ord.destWorldY);
                    if (dst.sqrMagnitude < 0.01f && ord.destFiefId > 0)
                        TryGetFiefWorldPos(ord.destFiefId, out dst);

                    LineRenderer lr = _revealedOrderLines[used++];
                    lr.startWidth = width;
                    lr.endWidth = width * 0.72f;
                    lr.SetPosition(0, new Vector3(target.army.worldX, target.army.worldY, RevealedOrderZ));
                    lr.SetPosition(1, new Vector3(dst.x, dst.y, RevealedOrderZ));
                    lr.enabled = true;
                }
            }

            for (int i = used; i < _revealedOrderLines.Count; i++)
                _revealedOrderLines[i].enabled = false;
        }

        private void CleanupIntelFog()
        {
            DestroyUnityAsset(ref _shroudMesh);
            DestroyUnityAsset(ref _shroudMaterial);
            DestroyUnityAsset(ref _shroudTex);
            _shroudQuadGo = null;
            _shroudFiefIds = null;
            _shroudPixels = null;
            _ghostPool.Clear();
            _revealedOrderLines.Clear();
            _lastShroudSignature = int.MinValue;
        }
    }
}
