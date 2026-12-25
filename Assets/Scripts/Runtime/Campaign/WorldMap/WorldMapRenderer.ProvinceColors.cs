using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

namespace WarGame.Campaign
{
    public partial class WorldMapRenderer
    {
        private void RebuildColorCaches(CampaignState state)
        {
            _kingdomColorCache.Clear();
            _lordColorCache.Clear();

            if (state != null && state.kingdoms != null)
            {
                for (int i = 0; i < state.kingdoms.Count; i++)
                {
                    KingdomState k = state.kingdoms[i];
                    if (k == null) continue;
                    Color fallback = FallbackKingdomPalette[Mathf.Abs(k.id) % FallbackKingdomPalette.Length];
                    _kingdomColorCache[k.id] = ParseHexColor(k.colorHex, fallback);
                }
            }
            else if (_world != null && _world.kingdoms != null)
            {
                for (int i = 0; i < _world.kingdoms.Count; i++)
                {
                    CongiaKingdomDef k = _world.kingdoms[i];
                    if (k == null) continue;
                    Color fallback = FallbackKingdomPalette[Mathf.Abs(k.id) % FallbackKingdomPalette.Length];
                    _kingdomColorCache[k.id] = ParseHexColor(k.colorHex, fallback);
                }
            }

            if (state != null && state.lords != null)
            {
                for (int i = 0; i < state.lords.Count; i++)
                {
                    LordState lord = state.lords[i];
                    if (lord == null) continue;
                    Color kCol = GetCachedKingdomColor(lord.kingdomId);
                    Color fallback = ShiftColorDeterministically(kCol, lord.id);
                    _lordColorCache[lord.id] = ParseHexColor(lord.bannerColorHex, fallback);
                }
            }
        }

        private Color GetCachedKingdomColor(int kingdomId)
        {
            if (_kingdomColorCache.TryGetValue(kingdomId, out Color c))
                return c;
            return FallbackKingdomPalette[Mathf.Abs(kingdomId) % FallbackKingdomPalette.Length];
        }

        private Color GetCachedLordColor(int lordId, int fallbackKingdomId)
        {
            if (_lordColorCache.TryGetValue(lordId, out Color c))
                return c;
            return ShiftColorDeterministically(GetCachedKingdomColor(fallbackKingdomId), lordId);
        }

        private void UpdateProvinceLUT(CampaignState state, MapMode mode, int selectedFiefId, int hoveredFiefId, int previewKingdomId)
        {
            if (_provinceLutTex == null || _lutPixels == null) return;

            Array.Clear(_lutPixels, 0, _lutPixels.Length);

            int playerLordId = state != null ? state.playerLordId : -1;
            int playerKingdomId = -1;
            if (state != null)
            {
                LordState player = state.GetPlayerLord();
                if (player != null) playerKingdomId = player.kingdomId;
            }

            // Diplomacy mode reference kingdom: previewKingdomId > selected fief's kingdom > player's kingdom
            int diplomacyRefKingdomId = previewKingdomId > 0 ? previewKingdomId : playerKingdomId;
            if (previewKingdomId <= 0 && selectedFiefId > 0)
            {
                if (state != null)
                {
                    FiefState selFief = state.GetFief(selectedFiefId);
                    if (selFief != null && selFief.ownerKingdomId > 0)
                        diplomacyRefKingdomId = selFief.ownerKingdomId;
                }
                else if (_world != null)
                {
                    CongiaFiefDef selDef = _world.GetFief(selectedFiefId);
                    if (selDef != null && selDef.initialKingdomId > 0)
                        diplomacyRefKingdomId = selDef.initialKingdomId;
                }
            }

            if (state != null && state.fiefs != null)
            {
                for (int i = 0; i < state.fiefs.Count; i++)
                {
                    FiefState fief = state.fiefs[i];
                    if (fief == null || fief.fiefId <= 0 || fief.fiefId >= LutWidth)
                        continue;

                    int fid = fief.fiefId;
                    Color fillColor;
                    byte fillAlpha;

                    ComputeLiveFiefFill(state, fief, mode, playerLordId, diplomacyRefKingdomId, previewKingdomId, out fillColor, out fillAlpha);

                    _lutPixels[fid] = ToColor32WithAlpha(fillColor, fillAlpha);

                    if (fief.occupierKingdomId > 0 && fief.occupierKingdomId != fief.ownerKingdomId)
                    {
                        Color occCol = mode == MapMode.FiefOwnership && fief.occupierLordId > 0
                            ? GetCachedLordColor(fief.occupierLordId, fief.occupierKingdomId)
                            : GetCachedKingdomColor(fief.occupierKingdomId);
                        _lutPixels[LutWidth + fid] = ToColor32WithAlpha(occCol, 255);
                    }

                    byte flags = 0;
                    bool isPlayerOwned = (playerLordId > 0 && fief.ownerLordId == playerLordId) ||
                                         (previewKingdomId > 0 && fief.ownerKingdomId == previewKingdomId);
                    if (isPlayerOwned) flags |= 1;
                    if (fid == hoveredFiefId) flags |= 2;
                    if (fid == selectedFiefId) flags |= 4;

                    _lutPixels[LutWidth * 2 + fid] = new Color32(
                        (byte)Mathf.Clamp(fief.ownerKingdomId, 0, 255),
                        (byte)(fief.ownerLordId > 0 ? (fief.ownerLordId & 0xFF) : 0),
                        flags,
                        255);
                }
            }
            else if (_world != null && _world.fiefs != null)
            {
                for (int i = 0; i < _world.fiefs.Count; i++)
                {
                    CongiaFiefDef def = _world.fiefs[i];
                    if (def == null || def.id <= 0 || def.id >= LutWidth)
                        continue;

                    int fid = def.id;
                    Color fillColor;
                    byte fillAlpha;

                    ComputeBlueprintFiefFill(def, mode, diplomacyRefKingdomId, previewKingdomId, out fillColor, out fillAlpha);

                    _lutPixels[fid] = ToColor32WithAlpha(fillColor, fillAlpha);

                    byte flags = 0;
                    if (previewKingdomId > 0 && def.initialKingdomId == previewKingdomId) flags |= 1;
                    if (fid == hoveredFiefId) flags |= 2;
                    if (fid == selectedFiefId) flags |= 4;

                    _lutPixels[LutWidth * 2 + fid] = new Color32(
                        (byte)Mathf.Clamp(def.initialKingdomId, 0, 255),
                        0,
                        flags,
                        255);
                }
            }

            _provinceLutTex.SetPixels32(_lutPixels);
            _provinceLutTex.Apply(updateMipmaps: false, makeNoLongerReadable: false);
        }

        private void ComputeLiveFiefFill(
            CampaignState state,
            FiefState fief,
            MapMode mode,
            int playerLordId,
            int diplomacyRefKingdomId,
            int previewKingdomId,
            out Color fillColor,
            out byte fillAlpha)
        {
            switch (mode)
            {
                case MapMode.Political:
                {
                    Color kCol = GetCachedKingdomColor(fief.ownerKingdomId);
                    float shade = 0.94f + (((fief.fiefId * 37) % 13) / 12f) * 0.12f;
                    fillColor = new Color(
                        Mathf.Clamp01(kCol.r * shade),
                        Mathf.Clamp01(kCol.g * shade),
                        Mathf.Clamp01(kCol.b * shade),
                        1f);
                    fillAlpha = (previewKingdomId > 0 && fief.ownerKingdomId != previewKingdomId) ? (byte)175 : (byte)232;
                    return;
                }

                case MapMode.FiefOwnership:
                {
                    Color lCol = GetCachedLordColor(fief.ownerLordId, fief.ownerKingdomId);
                    if (playerLordId > 0 && fief.ownerLordId == playerLordId)
                    {
                        fillColor = Color.Lerp(lCol, GoldHighlight, 0.26f);
                        fillAlpha = 248;
                    }
                    else
                    {
                        fillColor = lCol;
                        fillAlpha = 228;
                    }
                    return;
                }

                case MapMode.Diplomacy:
                {
                    ComputeDiplomacyColor(state, diplomacyRefKingdomId, fief.ownerKingdomId, out fillColor, out fillAlpha);
                    return;
                }

                case MapMode.TradeProsperity:
                {
                    float score = Mathf.Clamp01((fief.prosperity * 0.0065f) + (fief.development * 0.0035f));
                    if (_marketCenterFiefIds.Contains(fief.fiefId) || fief.HasBuilding(BuildingType.MarketHall))
                        score = Mathf.Clamp01(score + 0.12f);

                    Color low = new Color(0.84f, 0.75f, 0.56f, 1f);
                    Color mid = new Color(0.90f, 0.70f, 0.22f, 1f);
                    Color high = new Color(0.18f, 0.66f, 0.38f, 1f);
                    fillColor = score < 0.5f
                        ? Color.Lerp(low, mid, score * 2f)
                        : Color.Lerp(mid, high, (score - 0.5f) * 2f);
                    fillAlpha = 228;
                    return;
                }

                case MapMode.PriceHeatmap:
                {
                    if (_lastEconomyGoodId > 0)
                    {
                        MarketGoodState gs = FindMarketGood(state, fief.fiefId, _lastEconomyGoodId);
                        if (gs == null)
                        {
                            fillColor = new Color(0.45f, 0.45f, 0.48f, 1f);
                            fillAlpha = 140;
                            return;
                        }
                        float gt = Mathf.InverseLerp(-0.35f, 0.85f, gs.PriceVsBasePct);
                        fillColor = gt < 0.5f
                            ? Color.Lerp(new Color(0.20f, 0.72f, 0.42f, 1f), new Color(0.92f, 0.80f, 0.28f, 1f), gt * 2f)
                            : Color.Lerp(new Color(0.92f, 0.80f, 0.28f, 1f), new Color(0.86f, 0.22f, 0.18f, 1f), (gt - 0.5f) * 2f);
                        fillAlpha = 236;
                        return;
                    }

                    float pIdx = 1f;
                    if (state?.economy != null && _world != null)
                    {
                        CongiaFiefDef fd = _world.GetFief(fief.fiefId);
                        MarketState ms = fd != null ? state.economy.GetMarket(fd.marketId) : null;
                        if (ms != null) pIdx = (ms.foodPriceIndex + ms.supplyPriceIndex) * 0.5f;
                    }
                    float t = Mathf.InverseLerp(0.65f, 1.85f, pIdx);
                    fillColor = t < 0.5f
                        ? Color.Lerp(new Color(0.22f, 0.72f, 0.42f, 1f), new Color(0.92f, 0.80f, 0.28f, 1f), t * 2f)
                        : Color.Lerp(new Color(0.92f, 0.80f, 0.28f, 1f), new Color(0.86f, 0.22f, 0.18f, 1f), (t - 0.5f) * 2f);
                    fillAlpha = 230;
                    return;
                }

                case MapMode.SupplyDeficit:
                {
                    if (_lastEconomyGoodId > 0)
                    {
                        MarketGoodState gs = FindMarketGood(state, fief.fiefId, _lastEconomyGoodId);
                        if (gs == null)
                        {
                            fillColor = new Color(0.45f, 0.45f, 0.48f, 1f);
                            fillAlpha = 140;
                            return;
                        }
                        float ratio = Mathf.Clamp01(gs.StockRatio);
                        fillColor = ratio < 0.5f
                            ? Color.Lerp(new Color(0.82f, 0.18f, 0.18f, 1f), new Color(0.92f, 0.72f, 0.24f, 1f), ratio * 2f)
                            : Color.Lerp(new Color(0.92f, 0.72f, 0.24f, 1f), new Color(0.18f, 0.68f, 0.42f, 1f), (ratio - 0.5f) * 2f);
                        fillAlpha = 236;
                        return;
                    }

                    float sec = 0.8f;
                    if (state?.economy != null)
                    {
                        FiefEconomyState fe = state.economy.GetFiefEconomy(fief.fiefId);
                        if (fe != null) sec = fe.foodSecurity * 0.65f + fe.ruralFulfillment * 0.35f;
                    }
                    fillColor = sec < 0.5f
                        ? Color.Lerp(new Color(0.82f, 0.18f, 0.18f, 1f), new Color(0.92f, 0.72f, 0.24f, 1f), sec * 2f)
                        : Color.Lerp(new Color(0.92f, 0.72f, 0.24f, 1f), new Color(0.18f, 0.68f, 0.42f, 1f), (sec - 0.5f) * 2f);
                    fillAlpha = 232;
                    return;
                }

                case MapMode.TradeFlow:
                {
                    float flow = 0f;
                    if (state?.economy != null && _world != null)
                    {
                        CongiaFiefDef fd = _world.GetFief(fief.fiefId);
                        MarketState ms = fd != null ? state.economy.GetMarket(fd.marketId) : null;
                        if (ms != null) flow = Mathf.Clamp01(ms.totalTurnoverMonthly / 1400f);
                    }
                    fillColor = Color.Lerp(new Color(0.26f, 0.30f, 0.38f, 1f), new Color(0.22f, 0.82f, 0.92f, 1f), flow);
                    fillAlpha = 230;
                    return;
                }

                case MapMode.WarFronts:
                {
                    if (fief.siege != null && fief.siege.active)
                    {
                        fillColor = new Color(0.94f, 0.54f, 0.16f, 1f);
                        fillAlpha = 248;
                        return;
                    }
                    if (fief.IsOccupied)
                    {
                        fillColor = new Color(0.88f, 0.27f, 0.19f, 1f);
                        fillAlpha = 244;
                        return;
                    }
                    int fk = fief.ownerKingdomId;
                    bool playerAtWar = diplomacyRefKingdomId > 0 && fk > 0 && fk != diplomacyRefKingdomId &&
                        DiplomacyTradeSystem.AreAtWar(state, diplomacyRefKingdomId, fk);
                    if (playerAtWar)
                    {
                        fillColor = new Color(0.66f, 0.20f, 0.18f, 1f);
                        fillAlpha = 232;
                        return;
                    }
                    bool anyWar = false;
                    if (state.wars != null)
                    {
                        for (int w = 0; w < state.wars.Count; w++)
                        {
                            WarState ws = state.wars[w];
                            if (ws != null && ws.isActive && (ws.IsAttacker(fk) || ws.IsDefender(fk)))
                            {
                                anyWar = true;
                                break;
                            }
                        }
                    }
                    if (anyWar && fk == diplomacyRefKingdomId)
                    {
                        fillColor = new Color(0.23f, 0.45f, 0.66f, 1f);
                        fillAlpha = 228;
                    }
                    else if (anyWar)
                    {
                        fillColor = new Color(0.72f, 0.46f, 0.26f, 1f);
                        fillAlpha = 210;
                    }
                    else
                    {
                        fillColor = new Color(0.66f, 0.62f, 0.55f, 1f);
                        fillAlpha = 148;
                    }
                    return;
                }

                case MapMode.LoyaltyAndFactions:
                {
                    float loy = Mathf.Clamp01(fief.loyalty / 100f);
                    Color baseLoy = loy < 0.5f
                        ? Color.Lerp(new Color(0.82f, 0.20f, 0.18f, 1f), new Color(0.90f, 0.72f, 0.22f, 1f), loy * 2f)
                        : Color.Lerp(new Color(0.90f, 0.72f, 0.22f, 1f), new Color(0.22f, 0.68f, 0.40f, 1f), (loy - 0.5f) * 2f);

                    LordState owner = state.GetLord(fief.ownerLordId);
                    if (owner != null && owner.factionId > 0)
                    {
                        KingdomState k = state.GetKingdom(fief.ownerKingdomId);
                        if (k?.factions != null)
                        {
                            for (int fi = 0; fi < k.factions.Count; fi++)
                            {
                                PoliticalFaction pf = k.factions[fi];
                                if (pf != null && pf.factionId == owner.factionId &&
                                    (pf.factionType == FactionType.IndependenceLeague || pf.factionType == FactionType.ClaimantFaction))
                                {
                                    baseLoy = Color.Lerp(baseLoy, new Color(0.63f, 0.25f, 0.69f, 1f), 0.62f);
                                    break;
                                }
                            }
                        }
                    }
                    fillColor = baseLoy;
                    fillAlpha = 232;
                    return;
                }

                case MapMode.Terrain:
                default:
                {
                    fillColor = new Color(0.92f, 0.88f, 0.78f, 1f);
                    fillAlpha = 20; // ~0.08 so 4K antique watercolor parchment shines cleanly
                    return;
                }
            }
        }

        private MarketGoodState FindMarketGood(CampaignState state, int fiefId, int goodId)
        {
            if (state?.economy == null || _world == null || goodId <= 0) return null;
            CongiaFiefDef fd = _world.GetFief(fiefId);
            MarketState ms = fd != null ? state.economy.GetMarket(fd.marketId) : null;
            return ms?.GetGood(goodId);
        }

        private void ComputeBlueprintFiefFill(
            CongiaFiefDef def,
            MapMode mode,
            int diplomacyRefKingdomId,
            int previewKingdomId,
            out Color fillColor,
            out byte fillAlpha)
        {
            switch (mode)
            {
                case MapMode.Diplomacy:
                {
                    if (diplomacyRefKingdomId <= 0 || def.initialKingdomId == diplomacyRefKingdomId)
                    {
                        fillColor = new Color(0.18f, 0.62f, 0.36f, 1f);
                        fillAlpha = 236;
                        return;
                    }
                    CongiaKingdomDef refK = _world != null ? _world.GetKingdom(diplomacyRefKingdomId) : null;
                    DiplomaticStance stance = refK != null ? refK.GetInitialStanceToward(def.initialKingdomId) : DiplomaticStance.Neutral;
                    GetStanceColor(stance, false, out fillColor, out fillAlpha);
                    return;
                }

                case MapMode.TradeProsperity:
                {
                    float score = Mathf.Clamp01(def.prosperity * 0.65f + def.development * 0.35f);
                    Color low = new Color(0.84f, 0.75f, 0.56f, 1f);
                    Color mid = new Color(0.90f, 0.70f, 0.22f, 1f);
                    Color high = new Color(0.18f, 0.66f, 0.38f, 1f);
                    fillColor = score < 0.5f
                        ? Color.Lerp(low, mid, score * 2f)
                        : Color.Lerp(mid, high, (score - 0.5f) * 2f);
                    fillAlpha = 224;
                    return;
                }

                case MapMode.Terrain:
                {
                    fillColor = new Color(0.92f, 0.88f, 0.78f, 1f);
                    fillAlpha = 20;
                    return;
                }

                case MapMode.Political:
                case MapMode.FiefOwnership:
                default:
                {
                    Color kCol = GetCachedKingdomColor(def.initialKingdomId);
                    float shade = 0.94f + (((def.id * 37) % 13) / 12f) * 0.12f;
                    fillColor = new Color(
                        Mathf.Clamp01(kCol.r * shade),
                        Mathf.Clamp01(kCol.g * shade),
                        Mathf.Clamp01(kCol.b * shade),
                        1f);
                    if (previewKingdomId > 0 && def.initialKingdomId == previewKingdomId)
                    {
                        fillColor = Color.Lerp(fillColor, GoldHighlight, 0.15f);
                        fillAlpha = 244;
                    }
                    else
                    {
                        fillAlpha = previewKingdomId > 0 ? (byte)165 : (byte)230;
                    }
                    return;
                }
            }
        }

        private static void ComputeDiplomacyColor(CampaignState state, int refKingdomId, int targetKingdomId, out Color color, out byte alpha)
        {
            if (refKingdomId <= 0 || targetKingdomId <= 0)
            {
                color = new Color(0.60f, 0.57f, 0.52f, 1f);
                alpha = 145;
                return;
            }

            if (refKingdomId == targetKingdomId)
            {
                color = new Color(0.18f, 0.62f, 0.36f, 1f);
                alpha = 240;
                return;
            }

            bool atWar = state.AreKingdomsAtWar(refKingdomId, targetKingdomId);
            KingdomState refK = state.GetKingdom(refKingdomId);
            DiplomaticStance stance = refK != null ? refK.GetStance(targetKingdomId) : DiplomaticStance.Neutral;
            GetStanceColor(stance, atWar, out color, out alpha);
        }

        private static void GetStanceColor(DiplomaticStance stance, bool atWar, out Color color, out byte alpha)
        {
            if (atWar || stance == DiplomaticStance.War)
            {
                color = new Color(0.82f, 0.19f, 0.16f, 1f);
                alpha = 242;
                return;
            }

            switch (stance)
            {
                case DiplomaticStance.Ally:
                case DiplomaticStance.Suzerain:
                case DiplomaticStance.Vassal:
                    color = new Color(0.28f, 0.72f, 0.44f, 1f);
                    alpha = 228;
                    break;
                case DiplomaticStance.Friendly:
                    color = new Color(0.26f, 0.70f, 0.80f, 1f);
                    alpha = 218;
                    break;
                case DiplomaticStance.Suspicion:
                case DiplomaticStance.Rival:
                    color = new Color(0.88f, 0.48f, 0.18f, 1f);
                    alpha = 226;
                    break;
                case DiplomaticStance.Neutral:
                default:
                    color = new Color(0.60f, 0.58f, 0.53f, 1f);
                    alpha = 145;
                    break;
            }
        }

        private void ComputeKingdomCentroids(CampaignState state)
        {
            _centroidSum.Clear();
            _centroidWeight.Clear();
            _kingdomCentroids.Clear();
            _activeKingdomIds.Clear();

            if (_world == null) return;

            if (state != null && state.fiefs != null)
            {
                for (int i = 0; i < state.fiefs.Count; i++)
                {
                    FiefState f = state.fiefs[i];
                    if (f == null || f.ownerKingdomId <= 0) continue;
                    CongiaFiefDef def = _world.GetFief(f.fiefId);
                    if (def == null) continue;

                    float w = f.tier == FiefTier.Capital ? 3.5f : (f.tier == FiefTier.City ? 1.6f : 1.0f);
                    AccumulateCentroid(f.ownerKingdomId, new Vector2(def.worldX, def.worldY), w);
                }
            }
            else if (_world.fiefs != null)
            {
                for (int i = 0; i < _world.fiefs.Count; i++)
                {
                    CongiaFiefDef def = _world.fiefs[i];
                    if (def == null || def.initialKingdomId <= 0) continue;

                    FiefTier tier = def.GetFiefTier();
                    float w = tier == FiefTier.Capital ? 3.5f : (tier == FiefTier.City ? 1.6f : 1.0f);
                    AccumulateCentroid(def.initialKingdomId, new Vector2(def.worldX, def.worldY), w);
                }
            }

            for (int i = 0; i < _activeKingdomIds.Count; i++)
            {
                int kid = _activeKingdomIds[i];
                float totalW = _centroidWeight[kid];
                if (totalW <= 0.001f) continue;

                Vector2 avg = _centroidSum[kid] / totalW;
                Vector2 nearest = avg;
                float bestSq = float.MaxValue;

                if (state != null && state.fiefs != null)
                {
                    for (int j = 0; j < state.fiefs.Count; j++)
                    {
                        FiefState f = state.fiefs[j];
                        if (f == null || f.ownerKingdomId != kid) continue;
                        CongiaFiefDef def = _world.GetFief(f.fiefId);
                        if (def == null) continue;
                        float dSq = (def.worldX - avg.x) * (def.worldX - avg.x) + (def.worldY - avg.y) * (def.worldY - avg.y);
                        if (dSq < bestSq)
                        {
                            bestSq = dSq;
                            nearest = new Vector2(def.worldX, def.worldY);
                        }
                    }
                }
                else if (_world.fiefs != null)
                {
                    for (int j = 0; j < _world.fiefs.Count; j++)
                    {
                        CongiaFiefDef def = _world.fiefs[j];
                        if (def == null || def.initialKingdomId != kid) continue;
                        float dSq = (def.worldX - avg.x) * (def.worldX - avg.x) + (def.worldY - avg.y) * (def.worldY - avg.y);
                        if (dSq < bestSq)
                        {
                            bestSq = dSq;
                            nearest = new Vector2(def.worldX, def.worldY);
                        }
                    }
                }

                Vector2 finalPos = GetFiefAtWorldPos(avg) > 0 ? Vector2.Lerp(avg, nearest, 0.25f) : nearest;
                _kingdomCentroids[kid] = finalPos;
            }
        }

        private void AccumulateCentroid(int kingdomId, Vector2 pos, float weight)
        {
            if (_centroidSum.TryGetValue(kingdomId, out Vector2 sum))
            {
                _centroidSum[kingdomId] = sum + pos * weight;
                _centroidWeight[kingdomId] += weight;
            }
            else
            {
                _centroidSum[kingdomId] = pos * weight;
                _centroidWeight[kingdomId] = weight;
                _activeKingdomIds.Add(kingdomId);
            }
        }

    }
}
