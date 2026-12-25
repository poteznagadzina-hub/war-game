using System.Collections.Generic;
using UnityEngine;

namespace WarGame.Campaign
{
    public partial class WorldMapRenderer
    {
        private readonly List<SpriteRenderer> _caravanPool = new List<SpriteRenderer>(40);
        private Transform _caravanContainer;

        public void UpdateCaravanOverlays(CampaignState state, float zoom)
        {
            if (_caravanContainer == null)
            {
                _caravanContainer = CreateChildContainer("Caravans");
            }

            EconomyState econ = state?.economy;
            float fade = ComputeSmoothFadeIn(zoom, LodCloseMaxZoom, 11f);
            if (_lastActiveView != CampaignMapView.Economy || econ == null || econ.caravans == null || fade <= 0.02f)
            {
                for (int i = 0; i < _caravanPool.Count; i++)
                    if (_caravanPool[i] != null) _caravanPool[i].gameObject.SetActive(false);
                return;
            }

            float scale = Mathf.Clamp(ComputeZoomCurve(zoom, 0.20f, 0.92f), 0.20f, 0.92f);
            int used = 0;
            for (int i = 0; i < econ.caravans.Count; i++)
            {
                TradeCaravan c = econ.caravans[i];
                if (c == null || c.state != CaravanState.InTransit) continue;
                SpriteRenderer sr = EnsureCaravanSlot(used);
                sr.gameObject.SetActive(true);
                sr.transform.localPosition = new Vector3(c.worldX, c.worldY, -1.6f);
                sr.transform.localScale = new Vector3(scale, scale, 1f);
                Color col = c.ownerLordId == state.playerLordId
                    ? new Color(0.98f, 0.84f, 0.30f, 0.95f)
                    : (c.isSea ? new Color(0.45f, 0.82f, 0.96f, 0.90f) : new Color(0.90f, 0.72f, 0.45f, 0.90f));
                col.a *= fade;
                sr.color = col;
                used++;
            }

            for (int i = used; i < _caravanPool.Count; i++)
                if (_caravanPool[i] != null) _caravanPool[i].gameObject.SetActive(false);
        }

        private SpriteRenderer EnsureCaravanSlot(int idx)
        {
            while (_caravanPool.Count <= idx)
            {
                GameObject go = new GameObject($"Caravan_{_caravanPool.Count}");
                go.transform.SetParent(_caravanContainer, false);
                SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = ProceduralArt.GetWhitePixel();
                sr.sortingOrder = 14;
                sr.transform.localScale = new Vector3(0.55f, 0.55f, 1f);
                go.SetActive(false);
                _caravanPool.Add(sr);
            }
            return _caravanPool[idx];
        }
    }
}
