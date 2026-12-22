using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

namespace WarGame.Campaign
{
    public partial class WorldMapRenderer
    {
        private void LoadMapTexturesAndCreateMaterial()
        {
            _parchmentTex = Resources.Load<Texture2D>("WorldMap/congia_parchment");
            _provinceIdTex = Resources.Load<Texture2D>("WorldMap/congia_province_id");

            if (_provinceIdTex != null)
            {
                _idTexW = _provinceIdTex.width;
                _idTexH = _provinceIdTex.height;
                try
                {
                    _idPixels = _provinceIdTex.GetPixels32();
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[WorldMapRenderer] congia_province_id is not readable; province picking disabled: {ex.Message}");
                    _idPixels = null;
                }
            }
            else
            {
                Debug.LogWarning("[WorldMapRenderer] Missing Resources/WorldMap/congia_province_id texture.");
            }

            // 512x3 Point-filtered LINEAR LUT: Row 0 & Row 1 carry sRGB tint bytes, Row 2 carries exact integer IDs/flags
            _provinceLutTex = new Texture2D(LutWidth, LutHeight, TextureFormat.RGBA32, mipChain: false, linear: true);
            _provinceLutTex.filterMode = FilterMode.Point;
            _provinceLutTex.wrapMode = TextureWrapMode.Clamp;
            _lutPixels = new Color32[LutWidth * LutHeight];

            Shader mapShader = Shader.Find("WarGame/CongiaWorldMap");
            if (mapShader == null)
            {
                mapShader = Resources.Load<Shader>("Shaders/CongiaWorldMap");
            }
            if (mapShader == null)
            {
                Debug.LogWarning("[WorldMapRenderer] WarGame/CongiaWorldMap shader not found; falling back to Unlit/Texture.");
                mapShader = Shader.Find("Unlit/Texture");
            }

            _mapMaterial = new Material(mapShader);
            if (_parchmentTex != null) _mapMaterial.SetTexture("_MainTex", _parchmentTex);
            if (_provinceIdTex != null) _mapMaterial.SetTexture("_ProvinceIdTex", _provinceIdTex);
            _mapMaterial.SetTexture("_ProvinceLUT", _provinceLutTex);
            _mapMaterial.SetFloat("_CameraZoomNorm", 0.70f);
            _mapMaterial.SetFloat("_UseZoomAdaptive", 1.0f);

            Shader spriteShader = Shader.Find("Sprites/Default");
            _lineMaterial = new Material(spriteShader);
            _dashedLineMaterial = new Material(spriteShader);
            if (_dashedLineTex != null)
            {
                _dashedLineMaterial.mainTexture = _dashedLineTex;
            }
        }

        private void CreateWorldQuad()
        {
            GameObject quadGo = new GameObject("CongiaWorldQuad");
            quadGo.transform.SetParent(_rootGo.transform, false);
            quadGo.transform.position = new Vector3(0f, 0f, QuadZ);

            _quadMesh = new Mesh
            {
                name = "CongiaWorldQuadMesh",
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
            _quadMesh.RecalculateBounds();

            MeshFilter mf = quadGo.AddComponent<MeshFilter>();
            mf.sharedMesh = _quadMesh;

            MeshRenderer mr = quadGo.AddComponent<MeshRenderer>();
            mr.sharedMaterial = _mapMaterial;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.sortingOrder = 0;
        }

        private void CreateOverlayContainers()
        {
            _frameContainer = CreateChildContainer("CartographicFrame");
            _routeContainer = CreateChildContainer("Routes");
            _settlementContainer = CreateChildContainer("Settlements");
            _labelContainer = CreateChildContainer("Labels");
            _trailContainer = CreateChildContainer("Trails");
            _siegeContainer = CreateChildContainer("Sieges");
            _armyContainer = CreateChildContainer("Armies");
        }

        private Transform CreateChildContainer(string objName)
        {
            GameObject go = new GameObject(objName);
            go.transform.SetParent(_rootGo.transform, false);
            return go.transform;
        }

        /// <summary>
        /// Builds the ornate antique cartographic surround framing [-8..worldWidth+8] x [-8..worldHeight+8]:
        /// aged parchment backing with burnt ragged outer edge, double-rule checkered latitude/longitude border,
        /// arched swallowtail "CONGIA" title cartouche, 8-point compass rose, and km scale bar.
        /// Sits outside/behind [0..worldWidth] x [0..worldHeight] so zero Congia land is ever clipped.
        /// </summary>
        private void BuildOrnateSurroundFrame()
        {
            float x0 = -FrameMargin;
            float x1 = _worldWidth + FrameMargin;
            float y0 = -FrameMargin;
            float y1 = _worldHeight + FrameMargin;
            float sheetW = x1 - x0;
            float sheetH = y1 - y0;

            // 1. Procedural parchment margin + double-rule checkered border + burnt outer edge at Z = 2.2f
            const int texW = 1080;
            const int texH = 584;
            _surroundTex = new Texture2D(texW, texH, TextureFormat.RGBA32, mipChain: true);
            _surroundTex.filterMode = FilterMode.Bilinear;
            _surroundTex.wrapMode = TextureWrapMode.Clamp;

            Color32[] pixels = new Color32[texW * texH];
            var nz = new SeededNoise(57601);
            float mw = _worldWidth;
            float mh = _worldHeight;
            float cx = mw * 0.5f;
            float cy = mh * 0.5f;
            float rx = sheetW * 0.52f;
            float ry = sheetH * 0.52f;

            Parallel.For(0, texH, py =>
            {
                float wy = y0 + (py + 0.5f) / texH * sheetH;
                int row = py * texW;
                for (int px = 0; px < texW; px++)
                {
                    float wx = x0 + (px + 0.5f) / texW * sheetW;
                    float dxOut = Math.Max(-wx, wx - mw);
                    float dyOut = Math.Max(-wy, wy - mh);
                    float dout = Math.Max(dxOut, dyOut);

                    // Pixels well inside the playable quad are hidden behind CongiaWorldQuad at Z = 2.0f
                    if (dout < -0.5f)
                    {
                        pixels[row + px] = new Color32(204, 184, 142, 255);
                        continue;
                    }

                    // Aged antique parchment mottling & paper fiber
                    float mott = nz.Fbm(wx * 0.055f + 7f, wy * 0.055f + 13f, 3);
                    float fib = nz.Fbm(wx * 0.55f + 31f, wy * 0.14f + 41f, 2);
                    float stain = Math.Max(0f, nz.Fbm(wx * 0.025f + 91f, wy * 0.025f + 19f, 3) - 0.58f) * 2.2f;
                    float paperScale = (0.87f + 0.11f * mott) * (0.97f + 0.05f * fib) * (1f - 0.12f * stain);

                    float r = PaperBase.r * 0.92f * paperScale;
                    float g = PaperBase.g * 0.88f * paperScale;
                    float b = PaperBase.b * 0.82f * paperScale;

                    // Double-rule checkered cartographic border right outside [0..worldWidth] x [0..worldHeight]
                    if (dout >= -0.05f && dout < 2.25f)
                    {
                        float borderA = LineCov(Math.Abs(dout - 0.12f), 0.14f);
                        if (dout > 0.65f && dout < 1.45f)
                        {
                            float along = dxOut > dyOut ? wy : wx;
                            int cell = (int)Math.Floor(along / 10.0);
                            if ((cell & 1) == 0)
                            {
                                borderA = Math.Max(borderA, 0.86f);
                            }
                            else
                            {
                                r = r + (RibbonFill.r - r) * 0.65f;
                                g = g + (RibbonFill.g - g) * 0.65f;
                                b = b + (RibbonFill.b - b) * 0.65f;
                            }
                        }

                        borderA = Math.Max(borderA, LineCov(Math.Abs(dout - 0.65f), 0.06f));
                        borderA = Math.Max(borderA, LineCov(Math.Abs(dout - 1.45f), 0.06f));
                        borderA = Math.Max(borderA, LineCov(Math.Abs(dout - 1.95f), 0.06f));

                        if (borderA > 0f)
                        {
                            r = r + (FrameInk.r - r) * borderA;
                            g = g + (FrameInk.g - g) * borderA;
                            b = b + (FrameInk.b - b) * borderA;
                        }
                    }

                    // Noise-ragged burnt antique parchment edge + soft radial vignette
                    float ex = Math.Min(wx - x0, x1 - wx);
                    float ey = Math.Min(wy - y0, y1 - wy);
                    float edge = Math.Min(ex, ey) + (nz.Fbm(wx * 0.22f, wy * 0.22f + 77f, 3) - 0.5f) * 2.4f;
                    float burn = 1f - SmoothStep01(0.0f, 3.8f, edge);

                    float cxn = (wx - cx) / rx;
                    float cyn = (wy - cy) / ry;
                    float vig = SmoothStep01(0.65f, 1.32f, (float)Math.Sqrt(cxn * cxn + cyn * cyn));

                    float dark = (1f - 0.58f * burn) * (1f - 0.24f * vig);
                    r *= dark;
                    g *= dark;
                    b *= dark;

                    pixels[row + px] = new Color32(
                        (byte)(Mathf.Clamp01(r) * 255f + 0.5f),
                        (byte)(Mathf.Clamp01(g) * 255f + 0.5f),
                        (byte)(Mathf.Clamp01(b) * 255f + 0.5f),
                        255);
                }
            });

            _surroundTex.SetPixels32(pixels);
            _surroundTex.Apply(updateMipmaps: true, makeNoLongerReadable: true);

            Shader unlitShader = Shader.Find("Unlit/Texture");
            _surroundMaterial = new Material(unlitShader);
            _surroundMaterial.mainTexture = _surroundTex;

            GameObject sheetGo = new GameObject("ParchmentSurroundSheet");
            sheetGo.transform.SetParent(_frameContainer, false);
            sheetGo.transform.position = new Vector3(0f, 0f, SurroundZ);

            _surroundMesh = new Mesh
            {
                name = "CongiaSurroundMesh",
                vertices = new[]
                {
                    new Vector3(x0, y0, 0f),
                    new Vector3(x1, y0, 0f),
                    new Vector3(x1, y1, 0f),
                    new Vector3(x0, y1, 0f)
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
            _surroundMesh.RecalculateBounds();

            sheetGo.AddComponent<MeshFilter>().sharedMesh = _surroundMesh;
            MeshRenderer sheetMr = sheetGo.AddComponent<MeshRenderer>();
            sheetMr.sharedMaterial = _surroundMaterial;
            sheetMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            sheetMr.receiveShadows = false;
            sheetMr.sortingOrder = -2;

            // 2. Scrolled Swallowtail Title Cartouche along the top margin ("C O N G I A")
            GameObject ribbonGo = new GameObject("TitleCartoucheRibbon");
            ribbonGo.transform.SetParent(_frameContainer, false);
            ribbonGo.transform.position = new Vector3(_worldWidth * 0.5f, _worldHeight + 4.55f, FrameOrnamentZ);
            ribbonGo.transform.localScale = Vector3.one;
            SpriteRenderer ribbonSr = ribbonGo.AddComponent<SpriteRenderer>();
            ribbonSr.sprite = _ribbonCartoucheSprite;
            ribbonSr.sortingOrder = 2;

            GameObject titleGo = new GameObject("TitleCartoucheText");
            titleGo.transform.SetParent(_frameContainer, false);
            titleGo.transform.position = new Vector3(_worldWidth * 0.5f, _worldHeight + 4.95f, FrameTextZ);
            TextMesh titleTm = ConfigureTextMeshWithFont(titleGo, _displayFont, 72, 2.75f / 7.2f, new Color(0.17f, 0.11f, 0.06f, 0.95f), FontStyle.Bold, 3, out _);
            titleTm.text = "C O N G I A";

            // 3. Ornate 8-Point Compass Rose in the wide-open SE ocean corner
            Vector2 compassPos = new Vector2(_worldWidth - 11.5f, 10.5f);
            GameObject compassGo = new GameObject("CompassRose");
            compassGo.transform.SetParent(_frameContainer, false);
            compassGo.transform.position = new Vector3(compassPos.x, compassPos.y, FrameOrnamentZ);
            compassGo.transform.localScale = new Vector3(12.2f, 12.2f, 1f);
            SpriteRenderer compassSr = compassGo.AddComponent<SpriteRenderer>();
            compassSr.sprite = _compassRoseSprite;
            compassSr.sortingOrder = 2;

            CreateFrameCardinalText("Compass_N", "N", compassPos + new Vector2(0f, 6.85f), 1.65f, CompassRed);
            CreateFrameCardinalText("Compass_S", "S", compassPos + new Vector2(0f, -6.75f), 1.15f, FrameInk);
            CreateFrameCardinalText("Compass_E", "E", compassPos + new Vector2(6.85f, 0f), 1.15f, FrameInk);
            CreateFrameCardinalText("Compass_W", "W", compassPos + new Vector2(-6.85f, 0f), 1.15f, FrameInk);

            // 4. Cartographic Scale Bar in the lower-left parchment margin
            GameObject scaleGo = new GameObject("CartographicScaleBar");
            scaleGo.transform.SetParent(_frameContainer, false);
            scaleGo.transform.position = new Vector3(24f, -4.75f, FrameOrnamentZ);
            scaleGo.transform.localScale = Vector3.one;
            SpriteRenderer scaleSr = scaleGo.AddComponent<SpriteRenderer>();
            scaleSr.sprite = _scaleBarSprite;
            scaleSr.sortingOrder = 2;

            GameObject scaleLblGo = new GameObject("ScaleBarCaption");
            scaleLblGo.transform.SetParent(_frameContainer, false);
            scaleLblGo.transform.position = new Vector3(24f, -3.20f, FrameTextZ);
            TextMesh scaleTm = ConfigureTextMeshWithFont(scaleLblGo, _labelFont, 48, 1.35f / 4.8f, new Color(0.20f, 0.14f, 0.08f, 0.90f), FontStyle.Bold, 3, out _);
            scaleTm.text = "0          150          300 km";
        }

        private void CreateFrameCardinalText(string objName, string letter, Vector2 pos, float worldHeight, Color col)
        {
            GameObject go = new GameObject(objName);
            go.transform.SetParent(_frameContainer, false);
            go.transform.position = new Vector3(pos.x, pos.y, FrameTextZ);
            TextMesh tm = ConfigureTextMeshWithFont(go, _labelFont, 48, worldHeight / 4.8f, col, FontStyle.Bold, 3, out _);
            tm.text = letter;
        }

        private void BuildSettlementMarkers()
        {
            _settlementMarkers.Clear();
            if (_world == null || _world.fiefs == null) return;

            for (int i = 0; i < _world.fiefs.Count; i++)
            {
                CongiaFiefDef def = _world.fiefs[i];
                if (def == null || def.id <= 0) continue;

                FiefTier tier = def.GetFiefTier();
                bool isMarket = _marketCenterFiefIds.Contains(def.id);

                GameObject go = new GameObject($"Fief_{def.id}");
                go.transform.SetParent(_settlementContainer, false);
                go.transform.position = new Vector3(def.worldX, def.worldY, SettlementZ);

                SpriteRenderer icon = go.AddComponent<SpriteRenderer>();
                icon.sprite = GetSpriteForTier(tier);
                icon.color = tier == FiefTier.Capital ? CapitalTint : DefaultSettlementTint;
                icon.sortingOrder = tier == FiefTier.Capital ? 8 : (tier == FiefTier.City ? 6 : 5);

                SpriteRenderer ring = null;
                if (isMarket)
                {
                    GameObject ringGo = new GameObject("MarketRing");
                    ringGo.transform.SetParent(go.transform, false);
                    ringGo.transform.localPosition = new Vector3(0f, 0f, 0.02f);
                    ringGo.transform.localScale = new Vector3(1.65f, 1.65f, 1f);
                    ring = ringGo.AddComponent<SpriteRenderer>();
                    ring.sprite = _marketRingSprite;
                    ring.color = new Color(0.95f, 0.80f, 0.30f, 0.85f);
                    ring.sortingOrder = 4;
                    ringGo.SetActive(false);
                }

                _settlementMarkers.Add(new SettlementMarkerSlot
                {
                    fiefId = def.id,
                    worldPos = new Vector2(def.worldX, def.worldY),
                    tier = tier,
                    isMarketCenter = isMarket,
                    go = go,
                    tr = go.transform,
                    icon = icon,
                    marketRing = ring
                });
            }
        }

        private void BuildLabelPools()
        {
            _kingdomLabels.Clear();
            for (int i = 0; i < MaxKingdomLabelSlots; i++)
            {
                HaloLabelSlot slot = CreateHaloLabel($"KingdomLabel_{i}", 64, 2.2f, KingdomInk, ParchmentHalo, 10, KingdomLabelZ, FontStyle.Bold);
                slot.root.SetActive(false);
                _kingdomLabels.Add(slot);
            }

            _capitalLabels.Clear();
            if (_world != null && _world.fiefs != null)
            {
                for (int i = 0; i < _world.fiefs.Count; i++)
                {
                    CongiaFiefDef f = _world.fiefs[i];
                    if (f == null || f.GetFiefTier() != FiefTier.Capital) continue;

                    HaloLabelSlot slot = CreateHaloLabel($"CapitalLabel_{f.id}", 48, 1.05f, InkDark, ParchmentHalo, 12, SettlementLabelZ, FontStyle.Bold);
                    slot.boundId = f.id;
                    SetHaloLabelText(slot, f.DisplayName);
                    slot.tr.position = new Vector3(f.worldX, f.worldY + 1.45f, SettlementLabelZ);
                    _capitalLabels.Add(slot);
                }
            }

            _dynamicSettlementLabels.Clear();
            for (int i = 0; i < DynamicSettlementLabelPoolSize; i++)
            {
                HaloLabelSlot slot = CreateHaloLabel($"CityLabel_{i}", 42, 0.72f, InkDark, ParchmentHalo, 12, SettlementLabelZ, FontStyle.Normal);
                slot.root.SetActive(false);
                _dynamicSettlementLabels.Add(slot);
            }

            _focusLabel = CreateHaloLabel("FocusFiefLabel", 52, 0.96f, FocusInk, FocusHalo, 30, FocusLabelZ, FontStyle.Bold);
            _focusLabel.root.SetActive(false);
        }

        private HaloLabelSlot CreateHaloLabel(
            string objName,
            int fontSize,
            float baseWorldHeight,
            Color textColor,
            Color haloColor,
            int sortingOrder,
            float zPos,
            FontStyle style)
        {
            float charSize = baseWorldHeight / (fontSize * 0.1f);

            GameObject root = new GameObject(objName);
            root.transform.SetParent(_labelContainer, false);
            root.transform.position = new Vector3(0f, 0f, zPos);

            TextMesh mainTm = ConfigureTextMesh(root, fontSize, charSize, textColor, style, sortingOrder + 1, out MeshRenderer mainMr);

            GameObject h1Go = new GameObject("HaloA");
            h1Go.transform.SetParent(root.transform, false);
            h1Go.transform.localPosition = new Vector3(0.055f * baseWorldHeight, -0.055f * baseWorldHeight, 0.02f);
            TextMesh h1 = ConfigureTextMesh(h1Go, fontSize, charSize, haloColor, style, sortingOrder, out _);

            GameObject h2Go = new GameObject("HaloB");
            h2Go.transform.SetParent(root.transform, false);
            h2Go.transform.localPosition = new Vector3(-0.045f * baseWorldHeight, 0.045f * baseWorldHeight, 0.02f);
            TextMesh h2 = ConfigureTextMesh(h2Go, fontSize, charSize, haloColor, style, sortingOrder, out _);

            return new HaloLabelSlot
            {
                root = root,
                tr = root.transform,
                mainText = mainTm,
                mainRenderer = mainMr,
                haloA = h1,
                haloB = h2,
                cachedText = string.Empty,
                baseWorldHeight = baseWorldHeight,
                boundId = -1
            };
        }

        private TextMesh ConfigureTextMesh(
            GameObject go,
            int fontSize,
            float charSize,
            Color color,
            FontStyle style,
            int sortingOrder,
            out MeshRenderer mr)
        {
            return ConfigureTextMeshWithFont(go, _labelFont, fontSize, charSize, color, style, sortingOrder, out mr);
        }

        private static TextMesh ConfigureTextMeshWithFont(
            GameObject go,
            Font font,
            int fontSize,
            float charSize,
            Color color,
            FontStyle style,
            int sortingOrder,
            out MeshRenderer mr)
        {
            TextMesh tm = go.AddComponent<TextMesh>();
            tm.font = font;
            tm.fontSize = fontSize;
            tm.characterSize = charSize;
            tm.fontStyle = style;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.color = color;

            mr = go.GetComponent<MeshRenderer>();
            if (font != null && font.material != null)
            {
                mr.sharedMaterial = font.material;
            }
            mr.sortingOrder = sortingOrder;
            return tm;
        }

        private static void SetHaloLabelText(HaloLabelSlot slot, string text)
        {
            if (slot == null) return;
            string safe = text ?? string.Empty;
            if (slot.cachedText == safe) return;
            slot.cachedText = safe;
            slot.mainText.text = safe;
            slot.haloA.text = safe;
            slot.haloB.text = safe;
        }

        private void BuildSiegePool()
        {
            _siegePool.Clear();
            for (int i = 0; i < SiegeBadgePoolSize; i++)
            {
                GameObject root = new GameObject($"SiegeBadge_{i}");
                root.transform.SetParent(_siegeContainer, false);

                GameObject ringGo = new GameObject("Ring");
                ringGo.transform.SetParent(root.transform, false);
                ringGo.transform.localScale = new Vector3(2.2f, 2.2f, 1f);
                SpriteRenderer ringSr = ringGo.AddComponent<SpriteRenderer>();
                ringSr.sprite = ProceduralArt.GetCircleRingSprite();
                ringSr.color = new Color(0.92f, 0.20f, 0.16f, 0.88f);
                ringSr.sortingOrder = 15;

                GameObject swordsGo = new GameObject("Swords");
                swordsGo.transform.SetParent(root.transform, false);
                swordsGo.transform.localPosition = new Vector3(0.55f, 0.55f, -0.02f);
                swordsGo.transform.localScale = new Vector3(1.15f, 1.15f, 1f);
                SpriteRenderer swordsSr = swordsGo.AddComponent<SpriteRenderer>();
                swordsSr.sprite = _siegeSwordsSprite;
                swordsSr.color = Color.white;
                swordsSr.sortingOrder = 16;

                root.SetActive(false);
                _siegePool.Add(new SiegeBadgeSlot
                {
                    root = root,
                    tr = root.transform,
                    ring = ringSr,
                    swords = swordsSr,
                    boundFiefId = -1
                });
            }
        }

        private void BuildTradeArcPool()
        {
            _tradeArcPool.Clear();
            for (int i = 0; i < TradeArcPoolSize; i++)
            {
                GameObject go = new GameObject($"TradeArc_{i}");
                go.transform.SetParent(_routeContainer, false);
                LineRenderer lr = go.AddComponent<LineRenderer>();
                lr.useWorldSpace = true;
                lr.sharedMaterial = _lineMaterial;
                lr.positionCount = TradeArcSegments;
                lr.numCapVertices = 2;
                lr.sortingOrder = 3;
                lr.enabled = false;
                _tradeArcPool.Add(lr);
            }
        }

        private void BuildMarchPathRenderers()
        {
            _playerPathSegments.Clear();
            for (int i = 0; i < PathSegmentPoolSize; i++)
            {
                GameObject pathGo = new GameObject($"PlayerMarchSeg_{i}");
                pathGo.transform.SetParent(_routeContainer, false);
                LineRenderer lr = pathGo.AddComponent<LineRenderer>();
                lr.useWorldSpace = true;
                lr.sharedMaterial = _dashedLineMaterial;
                lr.textureMode = LineTextureMode.Tile;
                lr.numCornerVertices = 2;
                lr.startColor = LandPathGold;
                lr.endColor = LandPathGold;
                lr.startWidth = 0.28f;
                lr.endWidth = 0.24f;
                lr.sortingOrder = 6;
                lr.enabled = false;
                _playerPathSegments.Add(lr);
            }

            GameObject ringGo = new GameObject("PlayerTargetRing");
            ringGo.transform.SetParent(_routeContainer, false);
            _playerTargetRing = ringGo.AddComponent<SpriteRenderer>();
            _playerTargetRing.sprite = ProceduralArt.GetCircleRingSprite();
            _playerTargetRing.color = LandPathGold;
            _playerTargetRing.sortingOrder = 7;
            ringGo.SetActive(false);

            _hoverPathSegments.Clear();
            for (int i = 0; i < PathSegmentPoolSize; i++)
            {
                GameObject hoverGo = new GameObject($"HoverMarchSeg_{i}");
                hoverGo.transform.SetParent(_routeContainer, false);
                LineRenderer lr = hoverGo.AddComponent<LineRenderer>();
                lr.useWorldSpace = true;
                lr.sharedMaterial = _dashedLineMaterial;
                lr.textureMode = LineTextureMode.Tile;
                lr.numCornerVertices = 2;
                lr.startWidth = 0.22f;
                lr.endWidth = 0.18f;
                lr.sortingOrder = 6;
                lr.enabled = false;
                _hoverPathSegments.Add(lr);
            }
        }

        private void BuildTrailParticlePool()
        {
            _trailPool.Clear();
            _trailCursor = 0;
            for (int i = 0; i < TrailParticlePoolSize; i++)
            {
                GameObject go = new GameObject($"TrailPuff_{i}");
                go.transform.SetParent(_trailContainer, false);
                SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = _dustPuffSprite;
                sr.color = DustPuffTint;
                sr.sortingOrder = 14;
                go.SetActive(false);

                _trailPool.Add(new TrailParticleSlot
                {
                    go = go,
                    tr = go.transform,
                    sr = sr,
                    active = false
                });
            }
        }

        private void EmitTrailParticle(Vector2 pos, float headingDeg, bool isSea, float zoomScale)
        {
            if (_trailPool.Count == 0) return;

            TrailParticleSlot p = _trailPool[_trailCursor];
            _trailCursor = (_trailCursor + 1) % _trailPool.Count;

            float rad = headingDeg * Mathf.Deg2Rad;
            Vector2 back = new Vector2(-Mathf.Cos(rad), -Mathf.Sin(rad));
            Vector2 spawnPos = pos + back * (isSea ? 0.35f : 0.28f) * zoomScale;

            p.active = true;
            p.isWake = isSea;
            p.age = 0f;
            p.lifetime = isSea ? 1.60f : 1.10f;
            p.startScale = (isSea ? 0.55f : 0.34f) * zoomScale;
            p.endScale = (isSea ? 1.65f : 0.88f) * zoomScale;
            p.baseColor = isSea ? WakeRippleTint : DustPuffTint;

            p.sr.sprite = isSea ? _wakeRippleSprite : _dustPuffSprite;
            p.sr.color = p.baseColor;
            p.tr.position = new Vector3(spawnPos.x, spawnPos.y, TrailParticleZ);
            p.tr.rotation = isSea ? Quaternion.Euler(0f, 0f, headingDeg) : Quaternion.Euler(0f, 0f, (pos.x * 53f + pos.y * 37f) % 360f);
            p.tr.localScale = new Vector3(p.startScale, p.startScale, 1f);
            if (!p.go.activeSelf) p.go.SetActive(true);
        }

        private void TickTrailParticles(float dt)
        {
            if (dt <= 0f) return;
            float clampedDt = Mathf.Min(dt, 0.1f);

            for (int i = 0; i < _trailPool.Count; i++)
            {
                TrailParticleSlot p = _trailPool[i];
                if (!p.active) continue;

                p.age += clampedDt;
                if (p.age >= p.lifetime)
                {
                    p.active = false;
                    p.go.SetActive(false);
                    continue;
                }

                float u = p.age / p.lifetime;
                float s = Mathf.Lerp(p.startScale, p.endScale, u);
                float alpha = p.baseColor.a * (1f - u) * (1f - u * 0.35f);

                p.tr.localScale = new Vector3(s, s, 1f);
                p.sr.color = new Color(p.baseColor.r, p.baseColor.g, p.baseColor.b, alpha);
            }
        }

        private ArmyBannerSlot EnsureArmyPoolSlot(int index)
        {
            while (_armyPool.Count <= index)
            {
                int slotIdx = _armyPool.Count;
                GameObject root = new GameObject($"ArmyBanner_{slotIdx}");
                root.transform.SetParent(_armyContainer, false);

                GameObject rimGo = new GameObject("Rim");
                rimGo.transform.SetParent(root.transform, false);
                rimGo.transform.localPosition = new Vector3(0f, 0f, 0.02f);
                rimGo.transform.localScale = new Vector3(1.30f, 1.30f, 1f);
                SpriteRenderer rimSr = rimGo.AddComponent<SpriteRenderer>();
                rimSr.sprite = _armyRimSprite;
                rimSr.color = GoldHighlight;
                rimSr.sortingOrder = 18;

                GameObject shieldGo = new GameObject("Shield");
                shieldGo.transform.SetParent(root.transform, false);
                SpriteRenderer shieldSr = shieldGo.AddComponent<SpriteRenderer>();
                shieldSr.sprite = _armyBannerSprite;
                shieldSr.sortingOrder = 19;

                GameObject iconGo = new GameObject("Emblem");
                iconGo.transform.SetParent(root.transform, false);
                iconGo.transform.localPosition = new Vector3(0f, 0.06f, -0.01f);
                iconGo.transform.localScale = new Vector3(0.56f, 0.56f, 1f);
                SpriteRenderer iconSr = iconGo.AddComponent<SpriteRenderer>();
                iconSr.sprite = ProceduralArt.GetUnitIconSprite(UnitType.Infantry);
                iconSr.color = new Color(0.98f, 0.94f, 0.84f, 0.96f);
                iconSr.sortingOrder = 20;

                GameObject cntGo = new GameObject("Strength");
                cntGo.transform.SetParent(root.transform, false);
                cntGo.transform.localPosition = new Vector3(0f, -0.82f, -0.02f);
                TextMesh tm = ConfigureTextMesh(cntGo, 36, 0.14f, FocusInk, FontStyle.Bold, 21, out MeshRenderer cntMr);

                root.SetActive(false);
                _armyPool.Add(new ArmyBannerSlot
                {
                    root = root,
                    tr = root.transform,
                    rim = rimSr,
                    shield = shieldSr,
                    icon = iconSr,
                    countText = tm,
                    countRenderer = cntMr,
                    boundLordId = -1,
                    cachedCount = -1,
                    phase = (slotIdx * 0.73f) % 6.283f
                });
            }
            return _armyPool[index];
        }

    }
}
