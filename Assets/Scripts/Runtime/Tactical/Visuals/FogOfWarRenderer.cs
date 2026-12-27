using UnityEngine;

namespace WarGame
{
    /// <summary>
    /// Renders the Commander-only Fog of War shroud over the battlefield map.
    /// Everything outside the Player Commander's live Line of Sight is veiled in a soft,
    /// warm parchment-sepia haze that preserves underlying map readability.
    /// </summary>
    public class FogOfWarRenderer : MonoBehaviour
    {
        private const int FogW = 160;
        private const int FogH = 102;
        private const float MaxShroudAlpha = 0.45f;

        private Texture2D _fogTex;
        private Color32[] _pixels;
        private float[] _rawShroud;
        private float[] _blurShroud;
        private float[] _hazeVariation;
        private SpriteRenderer _fogSprite;
        private float _updateTimer;

        public void Initialize()
        {
            _fogTex = new Texture2D(FogW, FogH, TextureFormat.RGBA32, false);
            _fogTex.filterMode = FilterMode.Bilinear;
            _fogTex.wrapMode = TextureWrapMode.Clamp;

            int count = FogW * FogH;
            _pixels = new Color32[count];
            _rawShroud = new float[count];
            _blurShroud = new float[count];
            _hazeVariation = new float[count];

            // Precompute subtle parchment-veil texture variation across the shroud
            var hazeNoise = new SeededNoise(31337);
            for (int y = 0; y < FogH; y++)
            {
                float wy = (y + 0.5f) / FogH * BattlefieldMap.MapHeight;
                int row = y * FogW;
                for (int x = 0; x < FogW; x++)
                {
                    float wx = (x + 0.5f) / FogW * BattlefieldMap.MapWidth;
                    float n = hazeNoise.Fbm(wx * 0.08f + 3f, wy * 0.08f + 11f, 3);
                    _hazeVariation[row + x] = (n - 0.5f) * 0.07f; // +-3.5% gentle alpha variation
                }
            }

            GameObject go = new GameObject("FogOverlay");
            go.transform.SetParent(transform, false);
            go.transform.position = new Vector3(BattlefieldMap.MapWidth * 0.5f, BattlefieldMap.MapHeight * 0.5f, -0.05f);

            _fogSprite = go.AddComponent<SpriteRenderer>();
            _fogSprite.sprite = Sprite.Create(
                _fogTex,
                new Rect(0, 0, FogW, FogH),
                new Vector2(0.5f, 0.5f),
                FogW / BattlefieldMap.MapWidth);
            _fogSprite.sortingOrder = 15;

            RefreshNow();
        }

        private void Update()
        {
            BattleManager mgr = BattleManager.Instance;
            if (mgr != null && (mgr.Phase == BattlePhase.CampaignSetup || mgr.Phase == BattlePhase.CampaignMap))
            {
                if (_fogSprite != null && _fogSprite.enabled)
                    _fogSprite.enabled = false;
                return;
            }

            _updateTimer -= Time.unscaledDeltaTime;
            if (_updateTimer <= 0f)
            {
                _updateTimer = 0.10f;
                RefreshNow();
            }
        }

        public void RefreshNow()
        {
            BattleManager mgr = BattleManager.Instance;
            if (mgr == null || mgr.Map == null || _fogTex == null) return;

            if (mgr.RevealAll || mgr.Phase == BattlePhase.CampaignSetup || mgr.Phase == BattlePhase.CampaignMap)
            {
                _fogSprite.enabled = false;
                return;
            }

            _fogSprite.enabled = true;
            Squad cmd = mgr.GetCommander(Faction.Player);
            bool cmdAlive = cmd != null && cmd.IsAlive;
            float vision = cmdAlive ? cmd.GetEffectiveVisionRange(mgr.Map) : 0f;

            // 1. Exact visibility evaluation (unchanged gameplay rules)
            for (int y = 0; y < FogH; y++)
            {
                float wy = (y + 0.5f) / FogH * BattlefieldMap.MapHeight;
                int row = y * FogW;
                for (int x = 0; x < FogW; x++)
                {
                    float wx = (x + 0.5f) / FogW * BattlefieldMap.MapWidth;
                    Vector2 wp = new Vector2(wx, wy);

                    bool visible = false;
                    if (mgr.Phase == BattlePhase.Deployment)
                    {
                        visible = BattlefieldMap.PlayerDeployRect.Contains(wp) ||
                                  (cmdAlive && mgr.Map.HasLineOfSight(cmd.Position, wp, vision));
                    }
                    else if (cmdAlive)
                    {
                        visible = mgr.Map.HasLineOfSight(cmd.Position, wp, vision);
                    }

                    _rawShroud[row + x] = visible ? 0f : 1f;
                }
            }

            // 2. One 3x3 box-blur pass for soft, painterly fog transitions
            for (int y = 0; y < FogH; y++)
            {
                int yPrev = y > 0 ? y - 1 : 0;
                int yNext = y < FogH - 1 ? y + 1 : FogH - 1;
                int r0 = yPrev * FogW;
                int r1 = y * FogW;
                int r2 = yNext * FogW;

                for (int x = 0; x < FogW; x++)
                {
                    int xPrev = x > 0 ? x - 1 : 0;
                    int xNext = x < FogW - 1 ? x + 1 : FogW - 1;

                    float sum =
                        _rawShroud[r0 + xPrev] + _rawShroud[r0 + x] + _rawShroud[r0 + xNext] +
                        _rawShroud[r1 + xPrev] + _rawShroud[r1 + x] + _rawShroud[r1 + xNext] +
                        _rawShroud[r2 + xPrev] + _rawShroud[r2 + x] + _rawShroud[r2 + xNext];

                    _blurShroud[r1 + x] = sum * (1f / 9f);
                }
            }

            // 3. Tint as warm antique sepia wash (~45% max alpha with gentle noise variation)
            const byte sr = 26; // ~0.10
            const byte sg = 18; // ~0.07
            const byte sb = 10; // ~0.04

            for (int i = 0; i < _pixels.Length; i++)
            {
                float s = _blurShroud[i];
                float alpha = s <= 0.001f ? 0f : Mathf.Clamp01(s * (MaxShroudAlpha + _hazeVariation[i]));
                _pixels[i] = new Color32(sr, sg, sb, (byte)(alpha * 255f + 0.5f));
            }

            _fogTex.SetPixels32(_pixels);
            _fogTex.Apply(false);
        }
    }
}
