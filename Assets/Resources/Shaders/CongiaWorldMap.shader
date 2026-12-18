Shader "WarGame/CongiaWorldMap"
{
    Properties
    {
        _MainTex ("Parchment Atlas", 2D) = "white" {}
        _ProvinceIdTex ("Province ID Map", 2D) = "black" {}
        _ProvinceLUT ("Province LUT (512x3)", 2D) = "white" {}
        _TintStrength ("Overlay Blend", Range(0, 1)) = 0.55
        _BorderInkColor ("Kingdom Border Color", Color) = (0.14, 0.09, 0.06, 1)
        _SubBorderColor ("Province Border Color", Color) = (0.28, 0.21, 0.14, 0.55)
        _PlayerOutlineColor ("Player Domain Color", Color) = (0.95, 0.78, 0.28, 1)
        _HoverColor ("Hover Color", Color) = (1.0, 0.92, 0.65, 1)
        _SelectColor ("Select Color", Color) = (0.92, 0.22, 0.16, 1)
        _StripeScale ("Occupation Stripe Density", Float) = 180.0
        _CameraZoomNorm ("Camera Zoom Normalized (0=Close, 1=Far)", Range(0, 1)) = 0.70
        _UseZoomAdaptive ("Zoom-Adaptive Political Borders", Float) = 1.0
        _CoastShimmerStrength ("Coastal Shimmer Strength", Range(0, 1)) = 0.35
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "Queue" = "Geometry"
            "IgnoreProjector" = "True"
            "PreviewType" = "Plane"
        }
        LOD 100
        Cull Off
        Lighting Off
        ZWrite On
        Fog { Mode Off }

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0

            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_ST;

            // 4096x2064 Point-filtered non-sRGB ID map:
            //   R/G: 16-bit provinceId (0..383)
            //   B:   borderMask (255 = province border, 128 = coastline, 0 = interior)
            //   A:   landMask (255 = owned land, 128 = neutral wasteland, 64 = shallow coastal water, 0 = deep ocean)
            sampler2D _ProvinceIdTex;
            float4 _ProvinceIdTex_TexelSize;

            // 512x3 Point-filtered linear Texture2D:
            //   Row 0 (v = 0.5/3.0): fillColor.rgb (sRGB bytes), fillBlend.a (0..1)
            //   Row 1 (v = 1.5/3.0): occupierColor.rgb (sRGB bytes), isOccupied.a (>0.5 enables stripes)
            //   Row 2 (v = 2.5/3.0): r = ownerKingdomId/255, g = ownerLordId/255, b = flags bitmask/255
            //                        bit0 (1) = playerOwned, bit1 (2) = hovered, bit2 (4) = selected
            sampler2D _ProvinceLUT;

            float _TintStrength;
            float4 _BorderInkColor;
            float4 _SubBorderColor;
            float4 _PlayerOutlineColor;
            float4 _HoverColor;
            float4 _SelectColor;
            float _StripeScale;
            float _CameraZoomNorm;
            float _UseZoomAdaptive;
            float _CoastShimmerStrength;

            static const float2 RibbonDirs[8] =
            {
                float2( 1.0,  0.0),
                float2(-1.0,  0.0),
                float2( 0.0,  1.0),
                float2( 0.0, -1.0),
                float2( 0.70710678,  0.70710678),
                float2(-0.70710678,  0.70710678),
                float2( 0.70710678, -0.70710678),
                float2(-0.70710678, -0.70710678)
            };

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                return o;
            }

            inline float DecodeProvinceId(float4 idSample)
            {
                return round(idSample.r * 255.0) + round(idSample.g * 255.0) * 256.0;
            }

            inline float GetLutU(float provinceId)
            {
                return (clamp(provinceId, 0.0, 511.0) + 0.5) / 512.0;
            }

            inline void SampleNeighbor(
                float2 uv,
                float centerProvId,
                float centerKingdomId,
                float centerLordId,
                bool centerIsPlayer,
                out float provId,
                out float landMask,
                out float kingdomId,
                out float lordId,
                out bool isPlayer)
            {
                float4 s = tex2Dlod(_ProvinceIdTex, float4(saturate(uv), 0.0, 0.0));
                provId = DecodeProvinceId(s);
                landMask = s.a;

                if (landMask > 0.75 && provId > 0.5)
                {
                    if (abs(provId - centerProvId) < 0.5)
                    {
                        kingdomId = centerKingdomId;
                        lordId = centerLordId;
                        isPlayer = centerIsPlayer;
                    }
                    else
                    {
                        float4 r2 = tex2Dlod(_ProvinceLUT, float4(GetLutU(provId), 2.5 / 3.0, 0.0, 0.0));
                        kingdomId = round(r2.r * 255.0);
                        lordId = round(r2.g * 255.0);
                        float flags = round(r2.b * 255.0);
                        isPlayer = fmod(flags, 2.0) >= 0.5;
                    }
                }
                else
                {
                    kingdomId = 0.0;
                    lordId = 0.0;
                    isPlayer = false;
                }
            }

            inline float SampleRibbonBoundary(
                float2 uv,
                float centerProvId,
                float centerKingdomId,
                float centerLordId,
                bool useLordBorders)
            {
                float4 s = tex2Dlod(_ProvinceIdTex, float4(saturate(uv), 0.0, 0.0));
                // Coastline, shallow water, deep ocean, or neutral wasteland -> outer boundary
                if (s.a <= 0.75) return 1.0;

                float nProv = DecodeProvinceId(s);
                if (nProv <= 0.5) return 1.0;
                if (abs(nProv - centerProvId) < 0.5) return 0.0;

                float4 r2 = tex2Dlod(_ProvinceLUT, float4(GetLutU(nProv), 2.5 / 3.0, 0.0, 0.0));
                float nKing = round(r2.r * 255.0);
                if (abs(nKing - centerKingdomId) > 0.5) return 1.0;

                if (useLordBorders)
                {
                    float nLord = round(r2.g * 255.0);
                    if (abs(nLord - centerLordId) > 0.5) return 0.85;
                }
                return 0.0;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                // Base antique 4K parchment atlas (hardware-decoded to Linear in Linear color space)
                float3 parchmentLin = tex2D(_MainTex, i.uv).rgb;

                // Precompute aspect-corrected coordinates & AA 45-degree occupation stripes outside branches
                float aspect = (_ProvinceIdTex_TexelSize.y > 0.0)
                    ? (_ProvinceIdTex_TexelSize.z * _ProvinceIdTex_TexelSize.y)
                    : 1.9845;
                float stripeCoord = (i.uv.x * aspect + i.uv.y) * _StripeScale;
                float stripeTri = abs(frac(stripeCoord) * 2.0 - 1.0);
                float stripeAA = clamp(fwidth(stripeCoord) * 1.5, 0.012, 0.45);
                float stripeMask = smoothstep(0.50 - stripeAA, 0.50 + stripeAA, stripeTri);

                float zoomNorm = saturate(_CameraZoomNorm);
                float zoomEase = smoothstep(0.0, 1.0, zoomNorm);

                // Decode center pixel from Point-filtered _ProvinceIdTex
                float4 idSample = tex2Dlod(_ProvinceIdTex, float4(i.uv, 0.0, 0.0));
                float provinceId = DecodeProvinceId(idSample);
                float borderMask = idSample.b;
                float landMask = idSample.a;

                // Convert parchment to perceptual sRGB for watercolor wash & coastal shimmer
                #ifndef UNITY_COLORSPACE_GAMMA
                    float3 parchmentSrgb = LinearToGammaSpace(max(parchmentLin, 0.0));
                #else
                    float3 parchmentSrgb = parchmentLin;
                #endif

                // Deep ocean (< 0.15), shallow coastal water (0.15..0.38), neutral wasteland (0.38..0.75)
                bool isProvinceLand = (landMask > 0.75) && (provinceId > 0.5);
                if (!isProvinceLand)
                {
                    bool isShallowCoastalWater = (landMask > 0.15) && (landMask < 0.38);
                    if (isShallowCoastalWater && _CoastShimmerStrength > 0.001)
                    {
                        float2 wp = float2(i.uv.x * aspect, i.uv.y);
                        float w1 = sin(wp.x * 165.0 + wp.y * 125.0 + _Time.y * 1.15);
                        float w2 = sin(wp.x * 110.0 - wp.y * 190.0 - _Time.y * 0.85);
                        float w3 = sin((wp.x * 0.60 + wp.y * 0.80) * 240.0 + _Time.y * 1.45);
                        float wave = (w1 * 0.42 + w2 * 0.38 + w3 * 0.20) * 0.5 + 0.5;
                        float glint = pow(saturate(wave), 2.4);

                        float waterLum = dot(parchmentSrgb, float3(0.299, 0.587, 0.114));
                        float inkMask = smoothstep(0.20, 0.50, waterLum);
                        float zoomFade = lerp(1.0, 0.55, zoomNorm);
                        float shimmer = glint * _CoastShimmerStrength * inkMask * zoomFade;

                        float3 litWaterSrgb = saturate(parchmentSrgb + float3(0.085, 0.115, 0.105) * shimmer);
                        #ifndef UNITY_COLORSPACE_GAMMA
                            return fixed4(GammaToLinearSpace(litWaterSrgb), 1.0);
                        #else
                            return fixed4(litWaterSrgb, 1.0);
                        #endif
                    }

                    return fixed4(parchmentLin, 1.0);
                }

                // Sample 512x3 Point-filtered linear LUT rows
                float lutU = GetLutU(provinceId);
                float4 row0 = tex2Dlod(_ProvinceLUT, float4(lutU, 0.5 / 3.0, 0.0, 0.0));
                float4 row1 = tex2Dlod(_ProvinceLUT, float4(lutU, 1.5 / 3.0, 0.0, 0.0));
                float4 row2 = tex2Dlod(_ProvinceLUT, float4(lutU, 2.5 / 3.0, 0.0, 0.0));

                float kingdomId = round(row2.r * 255.0);
                float lordId = round(row2.g * 255.0);
                float flags = round(row2.b * 255.0);
                bool isPlayer = fmod(flags, 2.0) >= 0.5;
                bool isHover = fmod(floor(flags / 2.0), 2.0) >= 0.5;
                bool isSelected = fmod(floor(flags / 4.0), 2.0) >= 0.5;

                // Row 0 & Row 1 store sRGB bytes in the linear LUT for full 8-bit perceptual precision
                float3 fillSrgb = row0.rgb;
                float fillBlend = row0.a;
                bool isOccupied = (row1.a > 0.5);
                if (isOccupied)
                {
                    fillSrgb = lerp(fillSrgb, row1.rgb, stripeMask);
                }

                float2 texel = _ProvinceIdTex_TexelSize.xy;

                // Zoom-adaptive CK3/Imperator-style inner watercolor border ribbon
                float baseTint;
                if (_UseZoomAdaptive > 0.5)
                {
                    bool useLordBorders = (_UseZoomAdaptive > 1.5);
                    float ribbonScale = lerp(1.0, 1.35, zoomNorm);
                    float rInner = 4.2 * ribbonScale;
                    float rOuter = 9.0 * ribbonScale;

                    float innerHits = 0.0;
                    float outerHits = 0.0;

                    [unroll]
                    for (int r = 0; r < 8; r++)
                    {
                        float2 d = RibbonDirs[r];
                        innerHits += SampleRibbonBoundary(i.uv + d * rInner * texel, provinceId, kingdomId, lordId, useLordBorders);
                        outerHits += SampleRibbonBoundary(i.uv + d * rOuter * texel, provinceId, kingdomId, lordId, useLordBorders);
                    }

                    float innerWeight = smoothstep(0.0, 0.42, innerHits * 0.125);
                    float outerWeight = smoothstep(0.0, 0.48, outerHits * 0.125);
                    float borderRibbon = saturate(innerWeight * 0.68 + outerWeight * 0.52);

                    // Zoomed out (1.0): rich full-territory political wash (~0.48) with slightly deeper frontier (~0.64)
                    // Zoomed in (0.0): gentle whisper interior (~0.11) showcasing 4K inked trees/hills/roads/farms,
                    //                  framed by a vibrant inner watercolor border ribbon (~0.68)
                    float interiorTint = lerp(fillBlend * 0.11, fillBlend * _TintStrength * 0.88, zoomEase);
                    float ribbonTint = fillBlend * lerp(0.68, 0.64, zoomEase);
                    baseTint = lerp(interiorTint, max(interiorTint, ribbonTint), borderRibbon);
                }
                else
                {
                    baseTint = saturate(fillBlend * _TintStrength);
                }

                // Keep 45-degree occupation hatching unmistakable at every zoom level
                if (isOccupied)
                {
                    baseTint = max(baseTint, stripeMask * 0.62);
                }

                // Watercolor wash over 4K parchment in perceptual sRGB space so inked trees, contours,
                // hachures, rivers, roads, and bridges stay sharp across all 5 Map Modes
                float pLum = dot(parchmentSrgb, float3(0.299, 0.587, 0.114));
                float shade = clamp(pLum / 0.80, 0.22, 1.12);
                float3 washSrgb = saturate(fillSrgb * shade);
                float inkProtect = smoothstep(0.22, 0.56, pLum);
                float tintWeight = saturate(baseTint) * lerp(0.38, 1.0, inkProtect);

                float3 tintedSrgb = lerp(parchmentSrgb, washSrgb, tintWeight);

                #ifndef UNITY_COLORSPACE_GAMMA
                    float3 finalRgb = GammaToLinearSpace(saturate(tintedSrgb));
                #else
                    float3 finalRgb = saturate(tintedSrgb);
                #endif

                // Subtle interior luminous highlight for hovered / selected provinces
                if (isHover)
                {
                    finalRgb = lerp(finalRgb, _HoverColor.rgb, 0.14);
                }
                if (isSelected)
                {
                    finalRgb = lerp(finalRgb, _SelectColor.rgb, 0.11);
                }

                // Dynamic borders scaled smoothly with zoom for 4096x2064 crispness (never shimmer/vanish at overview)
                float innerRadius = lerp(1.5, 2.6, zoomNorm);
                float outerRadius = lerp(2.2, 3.8, zoomNorm);

                float2 cardinalOffsets[4] =
                {
                    float2( innerRadius * texel.x, 0.0),
                    float2(-innerRadius * texel.x, 0.0),
                    float2(0.0,  innerRadius * texel.y),
                    float2(0.0, -innerRadius * texel.y)
                };

                bool diffKingdomInner = false;
                bool diffProvInner = false;
                bool diffLordInner = false;
                bool diffPlayerInner = false;
                bool diffSelfInner = false;

                [unroll]
                for (int c = 0; c < 4; c++)
                {
                    float nProv, nLand, nKing, nLord;
                    bool nPlayer;
                    SampleNeighbor(
                        i.uv + cardinalOffsets[c],
                        provinceId, kingdomId, lordId, isPlayer,
                        nProv, nLand, nKing, nLord, nPlayer);

                    // Neutral wasteland (>0.38) and owned land (>0.75) are land; shallow water (0.15..0.38) & deep ocean (<0.15) are water
                    bool nIsAnyLand = (nLand > 0.38);
                    bool nIsProvLand = (nLand > 0.75) && (nProv > 0.5);

                    if (nIsAnyLand && (abs(nKing - kingdomId) > 0.5))
                    {
                        diffKingdomInner = true;
                    }
                    else if (nIsProvLand && (abs(nProv - provinceId) > 0.5))
                    {
                        diffProvInner = true;
                        if (abs(nLord - lordId) > 0.5)
                        {
                            diffLordInner = true;
                        }
                    }

                    if (!nIsProvLand || !nPlayer)
                    {
                        diffPlayerInner = true;
                    }
                    if (!nIsProvLand || (abs(nProv - provinceId) > 0.5))
                    {
                        diffSelfInner = true;
                    }
                }

                // Outer diagonal ring for crisp thick kingdom ink & inner luminous rims
                float2 diagOffsets[4] =
                {
                    float2( outerRadius * texel.x,  outerRadius * texel.y),
                    float2(-outerRadius * texel.x,  outerRadius * texel.y),
                    float2( outerRadius * texel.x, -outerRadius * texel.y),
                    float2(-outerRadius * texel.x, -outerRadius * texel.y)
                };

                bool diffKingdomOuter = false;
                bool diffPlayerOuter = false;
                bool diffSelfOuter = false;

                [unroll]
                for (int d = 0; d < 4; d++)
                {
                    float nProv, nLand, nKing, nLord;
                    bool nPlayer;
                    SampleNeighbor(
                        i.uv + diagOffsets[d],
                        provinceId, kingdomId, lordId, isPlayer,
                        nProv, nLand, nKing, nLord, nPlayer);

                    bool nIsAnyLand = (nLand > 0.38);
                    bool nIsProvLand = (nLand > 0.75) && (nProv > 0.5);

                    if (nIsAnyLand && (abs(nKing - kingdomId) > 0.5))
                    {
                        diffKingdomOuter = true;
                    }
                    if (!nIsProvLand || !nPlayer)
                    {
                        diffPlayerOuter = true;
                    }
                    if (!nIsProvLand || (abs(nProv - provinceId) > 0.5))
                    {
                        diffSelfOuter = true;
                    }
                }

                // 1. Subtle coastline ink edge (baked borderMask ~ 0.5)
                if (borderMask > 0.25 && borderMask < 0.75)
                {
                    finalRgb = lerp(finalRgb, _BorderInkColor.rgb, 0.24 * _BorderInkColor.a);
                }

                // 2. Subtle internal province border (slightly firmer between different noble houses)
                bool isBakedProvBorder = (borderMask > 0.75);
                if (!diffKingdomInner && (isBakedProvBorder || diffProvInner))
                {
                    float subAlpha = _SubBorderColor.a * (isBakedProvBorder ? 0.85 : lerp(0.45, 0.30, zoomNorm));
                    if (diffLordInner)
                    {
                        subAlpha = saturate(subAlpha * 1.32);
                    }
                    finalRgb = lerp(finalRgb, _SubBorderColor.rgb, subAlpha);
                }

                // 3. Thick dark-ink dynamic Kingdom border
                if (diffKingdomInner)
                {
                    finalRgb = lerp(finalRgb, _BorderInkColor.rgb, 0.92 * _BorderInkColor.a);
                }
                else if (diffKingdomOuter)
                {
                    finalRgb = lerp(finalRgb, _BorderInkColor.rgb, 0.54 * _BorderInkColor.a);
                }

                // 4. Luminous Player Domain outline (gold inner rim along the outer perimeter of player fiefs)
                if (isPlayer && (diffPlayerInner || diffPlayerOuter))
                {
                    float playerRim = diffPlayerOuter && !diffPlayerInner ? 0.90 : 0.64;
                    finalRgb = lerp(finalRgb, _PlayerOutlineColor.rgb, playerRim * _PlayerOutlineColor.a);
                }

                // 5. Crisp Hover outline
                if (isHover && (diffSelfInner || diffSelfOuter))
                {
                    float hoverRim = diffSelfInner ? 0.88 : 0.60;
                    finalRgb = lerp(finalRgb, _HoverColor.rgb, hoverRim * _HoverColor.a);
                }

                // 6. Bold Selected outline with subtle pulse
                if (isSelected && (diffSelfInner || diffSelfOuter))
                {
                    float pulse = 0.84 + 0.14 * sin(_Time.y * 3.2);
                    float selRim = (diffSelfInner ? 0.96 : 0.74) * pulse;
                    finalRgb = lerp(finalRgb, _SelectColor.rgb, selRim * _SelectColor.a);
                }

                return fixed4(finalRgb, 1.0);
            }
            ENDCG
        }
    }

    Fallback "Unlit/Texture"
}
