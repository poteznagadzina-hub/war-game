using System.Collections.Generic;
using UnityEngine;

namespace WarGame.Campaign
{
    public partial class WorldMapRenderer
    {
        private const int MaxTournamentMarkers = 8;
        private const float TournamentMarkerZ = -0.32f;

        private class TournamentMarkerSlot
        {
            public GameObject root;
            public Transform tr;
            public SpriteRenderer banner;
            public SpriteRenderer chalice;
            public int boundFiefId = -1;
        }

        private readonly List<TournamentMarkerSlot> _tournamentPool = new List<TournamentMarkerSlot>(MaxTournamentMarkers);
        private Transform _tournamentContainer;
        private Sprite _tournamentBannerSprite;
        private Sprite _tournamentChaliceSprite;

        private void BuildTournamentPool()
        {
            if (_rootGo == null) return;
            EnsureTournamentSprites();

            GameObject container = new GameObject("TournamentMarkers");
            container.transform.SetParent(_rootGo.transform, false);
            _tournamentContainer = container.transform;
            _tournamentPool.Clear();

            for (int i = 0; i < MaxTournamentMarkers; i++)
            {
                GameObject root = new GameObject($"TournamentMarker_{i}");
                root.transform.SetParent(_tournamentContainer, false);

                GameObject bGo = new GameObject("Banner");
                bGo.transform.SetParent(root.transform, false);
                SpriteRenderer bSr = bGo.AddComponent<SpriteRenderer>();
                bSr.sprite = _tournamentBannerSprite;
                bSr.sortingOrder = 22;

                GameObject cGo = new GameObject("Chalice");
                cGo.transform.SetParent(root.transform, false);
                cGo.transform.localPosition = new Vector3(0f, 0.06f, -0.01f);
                cGo.transform.localScale = new Vector3(0.62f, 0.62f, 1f);
                SpriteRenderer cSr = cGo.AddComponent<SpriteRenderer>();
                cSr.sprite = _tournamentChaliceSprite;
                cSr.color = new Color(0.98f, 0.85f, 0.34f, 1f);
                cSr.sortingOrder = 23;

                root.SetActive(false);
                _tournamentPool.Add(new TournamentMarkerSlot
                {
                    root = root,
                    tr = root.transform,
                    banner = bSr,
                    chalice = cSr
                });
            }
        }

        private void UpdateTournamentMarkers(CampaignState state, float zoom)
        {
            int used = 0;
            // Public Tournament announcements (criers) are intentionally exempt from Hard Shroud
            // and remain drawn above HardShroudOverlay (sortingOrder 22/23, TournamentMarkerZ = -0.32f).
            float fade = ComputeSmoothFadeIn(zoom, LodFarMinZoom, 28f);
            bool show = state != null &&
                        CampaignFeatureFlagsRegistry.Get(state).enableTournaments &&
                        state.dynasty?.tournaments != null &&
                        _world != null &&
                        fade > 0.02f;
            if (show)
            {
                float scale = ComputeZoomCurve(zoom, 0.58f, 1.44f);
                float bob = Mathf.Sin(Time.unscaledTime * 2.2f) * 0.07f * scale;
                float viewAlpha = _lastActiveView == CampaignMapView.Economy ? 0.65f : 1.0f;

                for (int i = 0; i < state.dynasty.tournaments.Count && used < _tournamentPool.Count; i++)
                {
                    TournamentState t = state.dynasty.tournaments[i];
                    if (t == null || (t.status != TournamentStatus.Open && t.status != TournamentStatus.InProgress)) continue;
                    CongiaFiefDef def = _world.GetFief(t.hostFiefId);
                    if (def == null) continue;

                    TournamentMarkerSlot slot = _tournamentPool[used++];
                    slot.boundFiefId = t.hostFiefId;
                    slot.tr.position = new Vector3(def.worldX + 0.50f * scale, def.worldY + 0.85f * scale + bob, TournamentMarkerZ);
                    slot.tr.localScale = new Vector3(scale, scale, 1f);
                    Color bCol = GetTournamentFlavorColor(t.flavor);
                    bCol.a *= fade * viewAlpha;
                    slot.banner.color = bCol;
                    slot.chalice.color = new Color(0.98f, 0.85f, 0.34f, fade * viewAlpha);
                    slot.root.SetActive(true);
                }
            }

            for (int i = used; i < _tournamentPool.Count; i++)
            {
                _tournamentPool[i].boundFiefId = -1;
                _tournamentPool[i].root.SetActive(false);
            }
        }

        private static Color GetTournamentFlavorColor(TournamentFlavor flavor)
        {
            switch (flavor)
            {
                case TournamentFlavor.FeudalJoust: return new Color(0.76f, 0.20f, 0.18f, 0.96f);
                case TournamentFlavor.NomadicSteppeGames: return new Color(0.84f, 0.56f, 0.18f, 0.96f);
                case TournamentFlavor.ImperialGrandTrials: return new Color(0.46f, 0.28f, 0.72f, 0.96f);
                case TournamentFlavor.MerchantCivicGames: return new Color(0.18f, 0.62f, 0.44f, 0.96f);
                default: return new Color(0.76f, 0.62f, 0.22f, 0.96f);
            }
        }

        private void EnsureTournamentSprites()
        {
            if (_tournamentBannerSprite == null)
            {
                const int w = 24, h = 32;
                Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
                Color[] px = new Color[w * h];
                for (int y = 0; y < h; y++)
                {
                    for (int x = 0; x < w; x++)
                    {
                        float nx = Mathf.Abs((x + 0.5f) / w - 0.5f) * 2f;
                        bool inBanner = y >= 8 && nx <= 0.78f;
                        bool inTail = y < 8 && y >= (int)((1f - nx) * 8f) && nx <= 0.78f;
                        bool inside = inBanner || inTail;
                        bool border = inside && (nx >= 0.62f || y >= h - 3);
                        px[y * w + x] = inside ? (border ? new Color(0.95f, 0.84f, 0.42f, 1f) : Color.white) : Color.clear;
                    }
                }
                tex.SetPixels(px);
                tex.Apply();
                _tournamentBannerSprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 28f);
            }

            if (_tournamentChaliceSprite == null)
            {
                const int s = 24;
                Texture2D tex = new Texture2D(s, s, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
                Color[] px = new Color[s * s];
                for (int y = 0; y < s; y++)
                {
                    for (int x = 0; x < s; x++)
                    {
                        float nx = Mathf.Abs((x + 0.5f) / s - 0.5f) * 2f;
                        bool cup = y >= 11 && y <= 20 && nx <= Mathf.Lerp(0.18f, 0.66f, (y - 11f) / 9f);
                        bool stem = y >= 5 && y < 11 && nx <= 0.14f;
                        bool foot = y >= 2 && y < 5 && nx <= 0.48f;
                        px[y * s + x] = (cup || stem || foot) ? Color.white : Color.clear;
                    }
                }
                tex.SetPixels(px);
                tex.Apply();
                _tournamentChaliceSprite = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), 28f);
            }
        }
    }
}
