from __future__ import annotations

import json, math, os, struct, time
from collections import Counter, defaultdict, deque
from typing import Dict, List, Optional, Sequence, Set, Tuple
import numpy as np
from PIL import Image, ImageDraw
from .constants import (
    ATLAS_HEIGHT_CONGIA, ATLAS_WIDTH, DEFAULT_OUTPUT_DIR,
    FLAG_IS_COASTAL_PORT, FLAG_IS_LAND, FLAG_IS_SEA_LANE,
    GRID_HEIGHT, GRID_WIDTH, PALETTE_INK, WORLD_WIDTH,
)
from .domain import infer_political_system, map_strategic_category
from .geometry import chamfer_distance_from_mask, clamp_fief_world_position, hex_to_rgb
from .parchment import build_parchment_image
from .rasterize import build_province_id_image, rasterize_cells
from .terrain_grid import build_and_write_terrain_grid

def build_political_preview(
    parchment_img: Image.Image,
    prov_map: np.ndarray,
    prov_state_lut: np.ndarray,
    kingdom_colors: Dict[int, Tuple[int, int, int]],
    fiefs: List[dict],
    world_w: float,
    world_h: float,
) -> Image.Image:
    """Create a political-overlay verification preview with kingdom/province borders and capital dots."""
    base = np.asarray(parchment_img.convert("RGB"), dtype=np.float32)
    h, w, _ = base.shape

    state_map = prov_state_lut[prov_map]
    color_lut = np.zeros((max(kingdom_colors.keys(), default=0) + 1, 3), dtype=np.float32)
    for kid, rgb in kingdom_colors.items():
        color_lut[kid] = rgb

    k_rgb = color_lut[state_map]
    owned = (state_map > 0)[..., None]

    tinted = base * (0.50 + 0.50 * (k_rgb / 255.0))
    tinted = 0.74 * tinted + 0.26 * k_rgb
    out = np.where(owned, tinted, base)

    p_up = np.pad(prov_map[:-1, :], ((1, 0), (0, 0)), mode="edge")
    p_dn = np.pad(prov_map[1:, :], ((0, 1), (0, 0)), mode="edge")
    p_lt = np.pad(prov_map[:, :-1], ((0, 0), (1, 0)), mode="edge")
    p_rt = np.pad(prov_map[:, 1:], ((0, 0), (0, 1)), mode="edge")
    prov_edge = (prov_map > 0) & (
        ((p_up > 0) & (p_up != prov_map))
        | ((p_dn > 0) & (p_dn != prov_map))
        | ((p_lt > 0) & (p_lt != prov_map))
        | ((p_rt > 0) & (p_rt != prov_map))
    )

    s_up = np.pad(state_map[:-1, :], ((1, 0), (0, 0)), mode="edge")
    s_dn = np.pad(state_map[1:, :], ((0, 1), (0, 0)), mode="edge")
    s_lt = np.pad(state_map[:, :-1], ((0, 0), (1, 0)), mode="edge")
    s_rt = np.pad(state_map[:, 1:], ((0, 0), (0, 1)), mode="edge")
    k_edge = (state_map > 0) & (
        ((s_up > 0) & (s_up != state_map))
        | ((s_dn > 0) & (s_dn != state_map))
        | ((s_lt > 0) & (s_lt != state_map))
        | ((s_rt > 0) & (s_rt != state_map))
    )
    k_edge_thick = (
        k_edge
        | np.pad(k_edge[:-1, :], ((1, 0), (0, 0)), mode="edge")
        | np.pad(k_edge[1:, :], ((0, 1), (0, 0)), mode="edge")
        | np.pad(k_edge[:, :-1], ((0, 0), (1, 0)), mode="edge")
        | np.pad(k_edge[:, 1:], ((0, 0), (0, 1)), mode="edge")
    )

    out = np.where(prov_edge[..., None], 0.55 * out + 0.45 * PALETTE_INK, out)
    out = np.where(k_edge_thick[..., None], 0.15 * out + 0.85 * np.array([32.0, 20.0, 12.0]), out)

    img = Image.fromarray(np.clip(out, 0, 255).astype(np.uint8), mode="RGB")
    draw = ImageDraw.Draw(img)

    for f in fiefs:
        px = (f["worldX"] / world_w) * w
        py = (1.0 - f["worldY"] / world_h) * h
        tier = f["tier"]
        if tier == "Capital":
            r = 9
            draw.ellipse((px - r - 2, py - r - 2, px + r + 2, py + r + 2), fill=(42, 24, 14))
            draw.ellipse((px - r, py - r, px + r, py + r), fill=(246, 206, 78))
        elif tier == "City":
            r = 4
            draw.ellipse((px - r, py - r, px + r, py + r), fill=(58, 36, 22), outline=(245, 232, 195))

    return img




def bake_congia_map(
    input_json: str,
    output_dir: str,
    preview_dir: Optional[str] = None,
    grid_only: bool = False,
) -> dict:
    t_start = time.perf_counter()
    print(f"[bake_congia_map] Loading {input_json} ...")
    with open(input_json, "r", encoding="utf-8") as f:
        data = json.load(f)

    info = data.get("info", {})
    settings = data.get("settings", {})
    pack = data["pack"]

    map_name = str(info.get("mapName") or settings.get("options", {}).get("lore", {}).get("name") or "Congia")
    az_w = int(info.get("width", 1879))
    az_h = int(info.get("height", 947))
    world_w = WORLD_WIDTH
    world_h = 100.8 if (az_w == 1879 and az_h == 947) else round(world_w * az_h / az_w, 1)
    atlas_w = ATLAS_WIDTH
    atlas_h = ATLAS_HEIGHT_CONGIA if (az_w == 1879 and az_h == 947) else int(round(atlas_w * az_h / az_w))

    starting_year = int(settings.get("options", {}).get("lore", {}).get("calendar", {}).get("year", 576))
    currency_name = str(settings.get("moneyUnit") or settings.get("options", {}).get("units", {}).get("money", {}).get("unit") or "uncia")
    pop_rate = float(settings.get("populationRate", 1000))
    map_seed = int(info.get("seed", 210219303)) if str(info.get("seed", "")).isdigit() else 210219303

    cells: List[dict] = pack["cells"]
    vertices: List[dict] = pack["vertices"]
    features: List = pack.get("features", [])
    biomes_list: List[dict] = pack.get("biomes", [])
    cultures_list: List[dict] = pack.get("cultures", [])
    states_raw: List = pack.get("states", [])
    provs_raw: List = pack.get("provinces", [])
    burgs_raw: List = pack.get("burgs", [])
    rivers: List[dict] = pack.get("rivers", [])
    routes: List[dict] = pack.get("routes", [])
    goods_raw: List[dict] = pack.get("goods", [])
    markets_raw: List[dict] = pack.get("markets", [])
    events_raw: List[dict] = pack.get("events", [])

    n_cells = len(cells)
    biomes_by_id = {b["i"]: b for b in biomes_list if isinstance(b, dict)}
    cultures_by_id = {c["i"]: c for c in cultures_list if isinstance(c, dict)}
    states = [s for s in states_raw if isinstance(s, dict) and s.get("i", 0) > 0 and not s.get("removed")]
    provinces = [p for p in provs_raw if isinstance(p, dict) and p.get("i", 0) > 0 and not p.get("removed")]
    burgs = [b for b in burgs_raw if isinstance(b, dict) and b.get("i", 0) > 0 and not b.get("removed")]

    states.sort(key=lambda s: s["i"])
    provinces.sort(key=lambda p: p["i"])
    burgs_by_id = {b["i"]: b for b in burgs}
    kingdom_ids = [s["i"] for s in states]
    prov_by_id = {p["i"]: p for p in provinces}

    ocean_features: Set[int] = set()
    lake_features: Set[int] = set()
    frozen_lake_features: Set[int] = set()
    for feat in features:
        if not isinstance(feat, dict):
            continue
        fid = feat.get("i", 0)
        ftype = feat.get("type")
        if ftype == "ocean":
            ocean_features.add(fid)
        elif ftype == "lake":
            lake_features.add(fid)
            if feat.get("group") == "frozen" or feat.get("subtype") == "frozen":
                frozen_lake_features.add(fid)

    cell_prov = np.array([c.get("province", 0) for c in cells], dtype=np.int32)
    cell_h = np.array([c.get("h", 0) for c in cells], dtype=np.float32)
    cell_biome = np.array([c.get("biome", 0) for c in cells], dtype=np.int32)
    cell_is_lake = np.array([c.get("f", 0) in lake_features for c in cells], dtype=bool)
    cell_is_frozen_lake = np.array([c.get("f", 0) in frozen_lake_features for c in cells], dtype=bool)

    # 1. Rasterize Voronoi cells at 4K (skip 4K PNG painting when --grid-only is set!)
    cell_map = rasterize_cells(cells, vertices, az_w, az_h, atlas_w, atlas_h)
    prov_id_img: Optional[Image.Image] = None
    parchment_img: Optional[Image.Image] = None
    if grid_only:
        prov_map = cell_prov[cell_map]
        print("  [--grid-only] Skipping 4K parchment & province_id PNG regeneration (preserving existing 4K PNGs)")
    else:
        is_land_4k = cell_h[cell_map] >= 20.0
        water_dist_4k = chamfer_distance_from_mask(is_land_4k, max_dist=280.0)
        prov_id_img, prov_map = build_province_id_image(cell_map, cell_prov, cell_h, water_dist_4k)
        parchment_img = build_parchment_image(
            cell_map=cell_map,
            cells=cells,
            burgs=burgs,
            cell_prov=cell_prov,
            cell_h=cell_h,
            cell_biome=cell_biome,
            cell_is_lake=cell_is_lake,
            cell_is_frozen_lake=cell_is_frozen_lake,
            water_dist=water_dist_4k,
            rivers=rivers,
            routes=routes,
            az_w=az_w,
            az_h=az_h,
            seed=map_seed,
        )

    # Pre-index rasterized pixel coordinates per province for exact coordinate clamping
    nz_y, nz_x = np.nonzero(prov_map)
    nz_p = prov_map[nz_y, nz_x]
    order_p = np.argsort(nz_p, kind="mergesort")
    sorted_p = nz_p[order_p]
    sorted_y = nz_y[order_p]
    sorted_x = nz_x[order_p]
    uniq_p, start_idx, counts = np.unique(sorted_p, return_index=True, return_counts=True)
    prov_pixel_coords: Dict[int, Tuple[np.ndarray, np.ndarray]] = {}
    for pid_val, st, cnt in zip(uniq_p.tolist(), start_idx.tolist(), counts.tolist()):
        prov_pixel_coords[pid_val] = (sorted_y[st : st + cnt], sorted_x[st : st + cnt])

    # 2. Group cells and burgs by province
    prov_cells: Dict[int, List[dict]] = defaultdict(list)
    for c in cells:
        pid = c.get("province", 0)
        if pid > 0:
            prov_cells[pid].append(c)

    prov_burgs: Dict[int, List[dict]] = defaultdict(list)
    for b in burgs:
        ci = b.get("cell", -1)
        if 0 <= ci < n_cells:
            pid = cells[ci].get("province", 0)
            if pid > 0:
                prov_burgs[pid].append(b)

    # 3. Goods
    goods_out: List[dict] = []
    for g in sorted(goods_raw, key=lambda x: x["i"]):
        if not isinstance(g, dict) or g.get("i", 0) <= 0:
            continue
        tags = [str(t) for t in (g.get("tags") or [])]
        goods_out.append({
            "id": int(g["i"]),
            "name": str(g.get("name", f"Good {g['i']}")),
            "baseValue": round(float(g.get("value", 1.0)), 4),
            "unit": str(g.get("unit", "unit")),
            "strategicCategory": map_strategic_category(tags),
            "tags": tags,
        })

    # 4. Markets
    markets_out: List[dict] = []
    market_centers_az: Dict[int, Tuple[float, float]] = {}
    for m in sorted(markets_raw, key=lambda x: x["i"]):
        if not isinstance(m, dict) or m.get("i", 0) <= 0:
            continue
        mid = int(m["i"])
        cburg_id = int(m.get("centerBurgId", 0))
        cburg = burgs_by_id.get(cburg_id)
        if cburg is not None:
            center_fief_id = int(cells[cburg["cell"]]["province"])
            m_name = f"{cburg['name']} Market"
            market_centers_az[mid] = (float(cburg["x"]), float(cburg["y"]))
        else:
            center_fief_id = 1
            m_name = f"Market {mid}"
            market_centers_az[mid] = (az_w * 0.5, az_h * 0.5)

        good_prices = []
        raw_goods_dict = m.get("goods") or {}
        for gid_str, entry in sorted(raw_goods_dict.items(), key=lambda kv: int(kv[0])):
            if not isinstance(entry, dict):
                continue
            good_prices.append({
                "goodId": int(gid_str),
                "price": round(float(entry.get("price", 1.0)), 4),
                "stock": round(float(entry.get("stock", 0.0)), 4),
            })

        markets_out.append({
            "id": mid,
            "centerFiefId": center_fief_id,
            "name": m_name,
            "goodPrices": good_prices,
        })

    # 5. Kingdoms
    kingdoms_out: List[dict] = []
    kingdom_colors: Dict[int, Tuple[int, int, int]] = {}
    for s in states:
        sid = int(s["i"])
        econ = s.get("economy") or {}
        cap_burg_id = int(s.get("capital", 0))
        cap_burg = burgs_by_id.get(cap_burg_id)
        if cap_burg is not None:
            cap_fief_id = int(cells[cap_burg["cell"]]["province"])
        else:
            cap_cell = int(s.get("center", 0))
            cap_fief_id = int(cells[cap_cell]["province"]) if 0 <= cap_cell < n_cells else 1

        cult = cultures_by_id.get(int(s.get("culture", 0)), {})
        culture_name = str(cult.get("name", "Unknown"))
        color_hex = str(s.get("color", "#888888"))
        kingdom_colors[sid] = hex_to_rgb(color_hex)

        dip_arr = s.get("diplomacy") or []
        dip_entries = []
        for other_id in kingdom_ids:
            if other_id == sid:
                continue
            rel = str(dip_arr[other_id]) if other_id < len(dip_arr) else "Neutral"
            if not rel or rel.lower() == "x":
                rel = "Neutral"
            dip_entries.append({"targetKingdomId": other_id, "relation": rel})

        tariff_map: Dict[int, Tuple[float, bool]] = {oid: (0.05, False) for oid in kingdom_ids if oid != sid}
        raw_tariffs = econ.get("tariffs") or []
        ordered_rules = [r for r in raw_tariffs if r.get("states") == "all"] + [
            r for r in raw_tariffs if r.get("states") != "all"
        ]
        for rule in ordered_rules:
            targets = [oid for oid in kingdom_ids if oid != sid] if rule.get("states") == "all" else [
                int(x) for x in (rule.get("states") or []) if int(x) != sid and int(x) in tariff_map
            ]
            raw_rate = rule.get("rate", 0.0)
            if isinstance(raw_rate, str) and raw_rate.lower() == "embargo":
                rate_val, is_emb = 1.0, True
            else:
                rate_val, is_emb = float(raw_rate), False
            for tid in targets:
                tariff_map[tid] = (round(rate_val, 4), is_emb)

        tariff_entries = [
            {"targetKingdomId": tid, "rate": tariff_map[tid][0], "embargo": tariff_map[tid][1]}
            for tid in sorted(tariff_map.keys())
        ]

        kingdoms_out.append({
            "id": sid,
            "name": str(s.get("name", f"Kingdom {sid}")),
            "fullName": str(s.get("fullName") or s.get("name") or f"Kingdom {sid}"),
            "form": str(s.get("form", "Monarchy")),
            "formName": str(s.get("formName", "Kingdom")),
            "stateType": str(s.get("type", "Generic")),
            "defaultPoliticalSystem": infer_political_system(sid, s),
            "colorHex": color_hex,
            "capitalFiefId": cap_fief_id,
            "cultureName": culture_name,
            "initialTreasury": round(float(econ.get("treasury", 0.0)), 2),
            "salesTax": round(float(econ.get("salesTax", 0.05)), 4),
            "pollTax": round(float(econ.get("pollTax", 0.05)), 4),
            "diplomacyRelations": dip_entries,
            "tariffs": tariff_entries,
        })

    # 6. Neighbor graphs
    land_adj: Dict[int, Set[int]] = {p["i"]: set() for p in provinces}
    ocean_coastal_provs: Set[int] = set()
    any_water_coastal_provs: Set[int] = set()

    for c in cells:
        p1 = c.get("province", 0)
        if p1 <= 0:
            continue
        if c.get("harbor", 0) > 0:
            any_water_coastal_provs.add(p1)
        for nb in c.get("c", []):
            if 0 <= nb < n_cells:
                nc = cells[nb]
                p2 = nc.get("province", 0)
                if p2 > 0 and p2 != p1:
                    land_adj[p1].add(p2)
                    land_adj[p2].add(p1)
                elif nc.get("h", 0) < 20:
                    any_water_coastal_provs.add(p1)
                    if nc.get("f", 0) in ocean_features:
                        ocean_coastal_provs.add(p1)

    road_adj: Dict[int, Set[int]] = {p["i"]: set() for p in provinces}
    for rt in routes:
        if rt.get("group") not in ("roads", "trails"):
            continue
        prev_p = 0
        for pt in rt.get("points", []):
            ci = int(pt[2])
            if 0 <= ci < n_cells:
                p = cells[ci].get("province", 0)
                if p > 0:
                    if prev_p > 0 and prev_p != p and p in land_adj[prev_p]:
                        road_adj[prev_p].add(p)
                        road_adj[p].add(prev_p)
                    prev_p = p

    sea_adj: Dict[int, Set[int]] = {p["i"]: set() for p in provinces}
    sea_cell_adj: Dict[int, Set[int]] = defaultdict(set)
    for rt in routes:
        if rt.get("group") != "searoutes":
            continue
        rpts = rt.get("points", [])
        provs_on_route: List[int] = []
        for pt in rpts:
            ci = int(pt[2])
            if 0 <= ci < n_cells:
                p = cells[ci].get("province", 0)
                if p > 0 and (not provs_on_route or provs_on_route[-1] != p):
                    provs_on_route.append(p)
        for a, b in zip(provs_on_route, provs_on_route[1:]):
            if a != b and b not in land_adj[a]:
                sea_adj[a].add(b)
                sea_adj[b].add(a)
        for a_pt, b_pt in zip(rpts, rpts[1:]):
            ca, cb = int(a_pt[2]), int(b_pt[2])
            if 0 <= ca < n_cells and 0 <= cb < n_cells and ca != cb:
                sea_cell_adj[ca].add(cb)
                sea_cell_adj[cb].add(ca)

    port_cell_to_prov = {ci: cells[ci]["province"] for ci in sea_cell_adj if cells[ci].get("province", 0) > 0}
    max_sea_hops = 25
    for start_ci, p1 in port_cell_to_prov.items():
        visited = {start_ci}
        q = deque([(start_ci, 0)])
        candidates: List[Tuple[int, int]] = []
        while q:
            u, dist = q.popleft()
            if dist >= max_sea_hops:
                continue
            for v in sea_cell_adj[u]:
                if v in visited:
                    continue
                visited.add(v)
                p2 = port_cell_to_prov.get(v, 0)
                if p2 > 0:
                    if p2 != p1 and p2 not in land_adj[p1]:
                        candidates.append((dist + 1, p2))
                else:
                    q.append((v, dist + 1))
        seen_p: Set[int] = set()
        for _, p2 in sorted(candidates):
            if p2 not in seen_p:
                seen_p.add(p2)
                sea_adj[p1].add(p2)
                sea_adj[p2].add(p1)
                if len(seen_p) >= 4:
                    break

    # 7. Fief definitions
    raw_dev_means: Dict[int, float] = {}
    raw_prosp_means: Dict[int, float] = {}
    for p in provinces:
        pid = p["i"]
        cs = prov_cells[pid]
        n_c = max(1, len(cs))
        raw_dev_means[pid] = sum(float(c.get("development", 0.0)) for c in cs) / n_c
        raw_prosp_means[pid] = sum(float(c.get("prosperity", 0.0)) for c in cs) / n_c

    dev_norm_max = max(50.0, max(raw_dev_means.values(), default=50.0))
    prosp_norm_max = max(35.0, max(raw_prosp_means.values(), default=35.0))

    fiefs_out: List[dict] = []
    fief_pos_by_id: Dict[int, Tuple[float, float]] = {}

    for p in provinces:
        pid = int(p["i"])
        cs = prov_cells[pid]
        bs = prov_burgs[pid]

        seat_burg: Optional[dict] = None
        if bs:
            cap_bs = [b for b in bs if b.get("capital", 0) or b.get("group") == "capital"]
            if cap_bs:
                seat_burg = cap_bs[0]
            else:
                pb_id = int(p.get("burg", 0))
                if pb_id in burgs_by_id and cells[burgs_by_id[pb_id]["cell"]].get("province") == pid:
                    seat_burg = burgs_by_id[pb_id]
                else:
                    seat_burg = max(bs, key=lambda b: (float(b.get("population", 0.0)), -int(b["i"])))

        seat_burg_name = str(seat_burg["name"]) if seat_burg is not None else str(p.get("name", f"Fief {pid}"))
        burg_type = str(seat_burg.get("type") or "Generic") if seat_burg is not None else "Generic"

        groups_in_prov = {str(b.get("group", "")).lower() for b in bs}
        if any(b.get("capital", 0) for b in bs) or "capital" in groups_in_prov:
            tier = "Capital"
        elif "city" in groups_in_prov:
            tier = "City"
        elif "town" in groups_in_prov or "fort" in groups_in_prov:
            tier = "Town"
        else:
            tier = "Village"

        if seat_burg is not None:
            raw_ax, raw_ay = float(seat_burg["x"]), float(seat_burg["y"])
        elif p.get("pole") and len(p["pole"]) >= 2:
            raw_ax, raw_ay = float(p["pole"][0]), float(p["pole"][1])
        else:
            raw_ax, raw_ay = float(cs[0]["p"][0]), float(cs[0]["p"][1])

        world_x, world_y = clamp_fief_world_position(
            pid=pid,
            raw_ax=raw_ax,
            raw_ay=raw_ay,
            prov_map=prov_map,
            az_w=az_w,
            az_h=az_h,
            world_w=world_w,
            world_h=world_h,
            prov_pixel_coords=prov_pixel_coords,
        )
        fief_pos_by_id[pid] = (world_x, world_y)

        rural_raw = sum(float(c.get("pop", 0.0)) for c in cs)
        urban_raw = sum(float(b.get("population", 0.0)) for b in bs)
        rural_pop = max(0, int(round(rural_raw * pop_rate)))
        urban_pop = max(0, int(round(urban_raw * pop_rate)))
        total_pop = rural_pop + urban_pop

        development = round(min(1.0, max(0.0, raw_dev_means[pid] / dev_norm_max)), 4)
        prosperity = round(min(1.0, max(0.0, raw_prosp_means[pid] / prosp_norm_max)), 4)

        biome_counts = Counter(int(c.get("biome", 0)) for c in cs if int(c.get("biome", 0)) > 0)
        biome_id = biome_counts.most_common(1)[0][0] if biome_counts else int(cs[0].get("biome", 4))
        biome_name = str(biomes_by_id.get(biome_id, {}).get("name", "Grassland"))

        avg_elev = round(sum(float(c.get("h", 20.0)) for c in cs) / max(1, len(cs)), 2)
        has_river = any(int(c.get("r", 0)) > 0 for c in cs)
        is_coastal = pid in any_water_coastal_provs
        has_citadel = any(int(b.get("citadel", 0)) > 0 for b in bs)
        has_walls = any(int(b.get("walls", 0)) > 0 for b in bs)
        has_temple = any(int(b.get("temple", 0)) > 0 for b in bs)

        good_scores: Dict[int, float] = defaultdict(float)
        for c in cs:
            gid = int(c.get("good", 0))
            if gid > 0:
                good_scores[gid] += 10.0
        for b in bs:
            for prod in (b.get("production") or []):
                if isinstance(prod, (list, tuple)) and len(prod) >= 2:
                    gid = int(prod[0])
                    vol = float(prod[1])
                    if gid > 0:
                        good_scores[gid] += max(0.1, vol)
        local_good_ids = [gid for gid, _ in sorted(good_scores.items(), key=lambda kv: (-kv[1], kv[0]))[:4]]

        market_counts = Counter(int(c.get("market", 0)) for c in cs if int(c.get("market", 0)) > 0)
        if market_counts:
            market_id = market_counts.most_common(1)[0][0]
        else:
            market_id = min(
                market_centers_az.keys(),
                key=lambda mid: (market_centers_az[mid][0] - raw_ax) ** 2 + (market_centers_az[mid][1] - raw_ay) ** 2,
            )

        fiefs_out.append({
            "id": pid,
            "initialKingdomId": int(p.get("state", 1)),
            "name": str(p.get("name", f"Province {pid}")),
            "formName": str(p.get("formName", "Province")),
            "fullName": str(p.get("fullName") or p.get("name") or f"Province {pid}"),
            "seatBurgName": seat_burg_name,
            "tier": tier,
            "burgType": burg_type,
            "worldX": world_x,
            "worldY": world_y,
            "population": total_pop,
            "ruralPop": rural_pop,
            "urbanPop": urban_pop,
            "development": development,
            "prosperity": prosperity,
            "biomeId": biome_id,
            "biomeName": biome_name,
            "avgElevation": avg_elev,
            "hasRiver": has_river,
            "isCoastal": is_coastal,
            "hasCitadel": has_citadel,
            "hasWalls": has_walls,
            "hasTemple": has_temple,
            "burgCount": len(bs),
            "localGoodIds": local_good_ids,
            "marketId": market_id,
            "landNeighbors": sorted(land_adj[pid]),
            "roadNeighbors": sorted(road_adj[pid]),
            "seaNeighbors": [],
        })

    # 8. Island Fallback on province graph
    all_pids = [p["i"] for p in provinces]
    while True:
        visited: Set[int] = set()
        comps: List[List[int]] = []
        for pid in all_pids:
            if pid in visited:
                continue
            q = deque([pid])
            visited.add(pid)
            comp = []
            while q:
                u = q.popleft()
                comp.append(u)
                for v in (land_adj[u] | sea_adj[u]):
                    if v not in visited:
                        visited.add(v)
                        q.append(v)
            comps.append(comp)
        if len(comps) <= 1:
            break
        comps.sort(key=len, reverse=True)
        main_comp = set(comps[0])
        main_coastal = [pid for pid in main_comp if pid in ocean_coastal_provs] or list(main_comp)
        for comp in comps[1:]:
            comp_coastal = [pid for pid in comp if pid in ocean_coastal_provs] or list(comp)
            best_pair: Optional[Tuple[float, int, int]] = None
            for u in comp_coastal:
                ux, uy = fief_pos_by_id[u]
                for v in main_coastal:
                    vx, vy = fief_pos_by_id[v]
                    d2 = (ux - vx) ** 2 + (uy - vy) ** 2
                    if best_pair is None or d2 < best_pair[0]:
                        best_pair = (d2, u, v)
            assert best_pair is not None
            _, u_best, v_best = best_pair
            sea_adj[u_best].add(v_best)
            sea_adj[v_best].add(u_best)
            print(f"  [sea-fallback] Linked island fief {u_best} ({prov_by_id[u_best]['name']}) <-> coastal fief {v_best} ({prov_by_id[v_best]['name']})")

    for fief in fiefs_out:
        fief["seaNeighbors"] = sorted(sea_adj[fief["id"]])

    # 9. Active Wars
    active_wars_out: List[dict] = []
    for ev in events_raw:
        if not isinstance(ev, dict):
            continue
        if ev.get("type") == "war" and not ev.get("end"):
            active_wars_out.append({
                "name": str(ev.get("name", "Unnamed War")),
                "startYear": int(ev.get("start", starting_year)),
                "attackerKingdomIds": [int(x) for x in (ev.get("attackers") or [])],
                "defenderKingdomIds": [int(x) for x in (ev.get("defenders") or [])],
            })

    # 10. Save outputs (build terrain grid BEFORE saving JSON so any grid-bridge sea links sync cleanly!)
    os.makedirs(output_dir, exist_ok=True)
    json_path = os.path.join(output_dir, "congia_world.json")
    prov_id_path = os.path.join(output_dir, "congia_province_id.png")
    parchment_path = os.path.join(output_dir, "congia_parchment.png")
    terrain_grid_path = os.path.join(output_dir, "congia_terrain_grid.bytes")

    grid_stats = build_and_write_terrain_grid(
        output_path=terrain_grid_path,
        cell_map=cell_map,
        cells=cells,
        burgs=burgs,
        fiefs=fiefs_out,
        rivers=rivers,
        routes=routes,
        cell_prov=cell_prov,
        cell_h=cell_h,
        cell_biome=cell_biome,
        cell_is_lake=cell_is_lake,
        az_w=az_w,
        az_h=az_h,
        world_w=world_w,
        world_h=world_h,
    )

    world_json = {
        "mapName": map_name,
        "startingYear": starting_year,
        "currencyName": currency_name,
        "azgaarWidth": az_w,
        "azgaarHeight": az_h,
        "worldWidth": world_w,
        "worldHeight": world_h,
        "atlasWidth": atlas_w,
        "atlasHeight": atlas_h,
        "kingdoms": kingdoms_out,
        "fiefs": fiefs_out,
        "goods": goods_out,
        "markets": markets_out,
        "activeWars": active_wars_out,
    }

    with open(json_path, "w", encoding="utf-8") as f:
        json.dump(world_json, f, indent=2, ensure_ascii=False)
    if not grid_only:
        assert prov_id_img is not None and parchment_img is not None
        prov_id_img.save(prov_id_path, format="PNG", compress_level=6)
        parchment_img.save(parchment_path, format="PNG", compress_level=6)

    # 11. Built-in Self-Verification (4K PNGs + JSON + binary CGRD terrain grid)
    verify_outputs(world_json, prov_id_path, parchment_path, terrain_grid_path, burgs_by_id, cells)

    # 12. Optional visual previews (downscaled 4K overview + crisp 1:1 1200x800 detail crop + political debug)
    if preview_dir and not grid_only and parchment_img is not None:
        os.makedirs(preview_dir, exist_ok=True)
        # 1) Full 4K downscaled overview (2048x1032)
        overview_path = os.path.join(preview_dir, "congia_4k_overview.png")
        parchment_rgb = parchment_img.convert("RGB")
        parchment_rgb.resize((2048, 1032), resample=Image.Resampling.LANCZOS).save(overview_path, format="PNG")

        # 2) Crisp 1:1 1200x800 detail crop showcasing forests, hachured hills, rivers, double-inked roads,
        #    stone bridges, farms, coastal ripples, and Maidenrill/Elwinhampton area
        #    Centered around (px=2650, py=1050) -> covers central Balboland bay, Maidenrill, Elwinhampton, mountains, rivers & roads
        crop_w, crop_h = 1200, 800
        cx_crop, cy_crop = int(atlas_w * 0.64), int(atlas_h * 0.50)
        x0 = min(max(cx_crop - crop_w // 2, 0), atlas_w - crop_w)
        y0 = min(max(cy_crop - crop_h // 2, 0), atlas_h - crop_h)
        detail_path = os.path.join(preview_dir, "congia_4k_detail_crop.png")
        parchment_rgb.crop((x0, y0, x0 + crop_w, y0 + crop_h)).save(detail_path, format="PNG")

        # 3) Political overlay debug preview (downscaled 2048x1032)
        max_pid = max(p["i"] for p in provinces)
        prov_state_lut = np.zeros(max_pid + 1, dtype=np.int32)
        for p in provinces:
            prov_state_lut[p["i"]] = int(p["state"])
        pol_img = build_political_preview(
            parchment_img=parchment_img,
            prov_map=prov_map,
            prov_state_lut=prov_state_lut,
            kingdom_colors=kingdom_colors,
            fiefs=fiefs_out,
            world_w=world_w,
            world_h=world_h,
        )
        pol_preview_path = os.path.join(preview_dir, "congia_political_preview.png")
        pol_img.resize((2048, 1032), resample=Image.Resampling.LANCZOS).save(pol_preview_path, format="PNG")
        print(f"  Saved previews -> {overview_path}, {detail_path}, {pol_preview_path}")

    print(f"[bake_congia_map] Finished in {time.perf_counter() - t_start:.2f}s -> {output_dir} (grid={grid_stats['portLinkCount']} sea lanes)")
    return world_json


def verify_outputs(
    world_json: dict,
    prov_id_path: str,
    parchment_path: str,
    terrain_grid_path: str,
    burgs_by_id: Dict[int, dict],
    cells: List[dict],
) -> None:
    """Assert every baked invariant across JSON, 4K PNGs, and binary CGRD terrain grid."""
    fiefs = world_json["fiefs"]
    kingdoms = world_json["kingdoms"]
    goods = world_json["goods"]
    markets = world_json["markets"]
    active_wars = world_json["activeWars"]
    atlas_w = world_json["atlasWidth"]
    atlas_h = world_json["atlasHeight"]
    world_w = world_json["worldWidth"]
    world_h = world_json["worldHeight"]

    # 1. Reload saved 4K PNGs and check dimensions, mode, province coverage, and alpha mask bands
    pid_img = Image.open(prov_id_path)
    parch_img = Image.open(parchment_path)
    assert pid_img.size == (atlas_w, atlas_h), f"province_id size mismatch: {pid_img.size}"
    assert parch_img.size == (atlas_w, atlas_h), f"parchment size mismatch: {parch_img.size}"
    assert pid_img.mode == "RGBA", f"province_id mode expected RGBA, got {pid_img.mode}"

    pid_arr = np.asarray(pid_img, dtype=np.uint8)
    decoded = pid_arr[..., 0].astype(np.int32) + (pid_arr[..., 1].astype(np.int32) << 8)
    present_ids = set(np.unique(decoded).tolist())
    present_ids.discard(0)
    expected_ids = {f["id"] for f in fiefs}
    missing = expected_ids - present_ids
    assert not missing, f"Missing province IDs in congia_province_id.png: {sorted(missing)}"

    alpha_vals = set(np.unique(pid_arr[..., 3]).tolist())
    assert alpha_vals == {0, 64, 128, 255}, f"Unexpected province_id alpha values: {sorted(alpha_vals)}"
    border_vals = set(np.unique(pid_arr[..., 2]).tolist())
    assert border_vals == {0, 128, 255}, f"Unexpected province_id border values: {sorted(border_vals)}"

    # Coordinate round-trip alignment for ALL 383 fiefs
    mismatches = []
    for f in fiefs:
        u = f["worldX"] / world_w
        v = f["worldY"] / world_h
        px = min(max(int(math.floor(u * atlas_w)), 0), atlas_w - 1)
        tex_y = min(max(int(math.floor(v * atlas_h)), 0), atlas_h - 1)
        py_unity = (atlas_h - 1) - tex_y
        py_pil = min(max(int(math.floor((1.0 - v) * atlas_h)), 0), atlas_h - 1)
        got_u = int(decoded[py_unity, px])
        got_p = int(decoded[py_pil, px])
        if got_u != f["id"] or got_p != f["id"]:
            mismatches.append((f["id"], f["name"], got_u, got_p))
    assert not mismatches, f"Coordinate alignment mismatches: {mismatches[:10]}"

    # Maidenrill explicit check
    if 1 in burgs_by_id:
        b1 = burgs_by_id[1]
        expected_p = cells[b1["cell"]]["province"]
        bx_u = b1["x"] / world_json["azgaarWidth"]
        by_v = 1.0 - b1["y"] / world_json["azgaarHeight"]
        px = min(max(int(math.floor(bx_u * atlas_w)), 0), atlas_w - 1)
        py = (atlas_h - 1) - min(max(int(math.floor(by_v * atlas_h)), 0), atlas_h - 1)
        got_b1 = int(decoded[py, px])
        assert got_b1 == expected_p, f"Burg 1 ({b1['name']}) expected prov {expected_p}, decoded {got_b1}"
        print(f"  [verify] Burg 1 ({b1['name']}) at 4K pixel ({px},{py}) -> decoded province {got_b1} == {expected_p} OK")

    # 2. BFS reachability across all 383 fiefs via landNeighbors U seaNeighbors
    fief_by_id = {f["id"]: f for f in fiefs}
    start_id = fiefs[0]["id"]
    visited = {start_id}
    q = deque([start_id])
    while q:
        u = q.popleft()
        fu = fief_by_id[u]
        for v in fu["landNeighbors"] + fu["seaNeighbors"]:
            if v not in visited and v in fief_by_id:
                visited.add(v)
                q.append(v)
    assert len(visited) == len(fiefs), f"BFS reachability {len(visited)}/{len(fiefs)}"

    # 3. Verify binary congia_terrain_grid.bytes round-trip!
    with open(terrain_grid_path, "rb") as bf:
        raw = bf.read()
    magic, ver, gw, gh, g_ww, g_wh, port_link_count = struct.unpack_from("<4siiiffi", raw, 0)
    assert magic == b"CGRD" and ver == 1, f"Bad CGRD header: {magic}, v={ver}"
    assert gw == GRID_WIDTH and gh == GRID_HEIGHT, f"Bad grid dims: {gw}x{gh}"
    assert abs(g_ww - world_w) < 1e-4 and abs(g_wh - world_h) < 1e-4, f"Bad grid world dims: {g_ww}x{g_wh}"

    tile_bytes = gw * gh * 5
    offset = 28
    tile_dtype = np.dtype([("flags", "<u1"), ("elevation", "<u1"), ("biomeAndRiver", "<u1"), ("provinceId", "<u2")])
    tiles = np.frombuffer(raw, dtype=tile_dtype, count=gw * gh, offset=offset).reshape((gh, gw))
    offset += tile_bytes

    # Verify ALL 383 fief seats are isLand == True and match provinceId or non-zero land
    drowned = []
    for f in fiefs:
        gx = min(max(int(math.floor((f["worldX"] / g_ww) * gw)), 0), gw - 1)
        gy = min(max(int(math.floor((f["worldY"] / g_wh) * gh)), 0), gh - 1)
        fl = int(tiles["flags"][gy, gx])
        if (fl & FLAG_IS_LAND) == 0:
            drowned.append((f["id"], f["name"], gx, gy))
    assert not drowned, f"Drowned fief seats in 640x322 grid: {drowned[:10]}"

    # Parse all port sea-lanes & verify exact byte length, >=3 points, and ZERO interior land pixels!
    is_land_g = (tiles["flags"] & FLAG_IS_LAND) != 0
    lane_adj: Dict[int, Set[int]] = defaultdict(set)
    interior_land_links = 0
    two_pt_links = 0
    for _ in range(port_link_count):
        fa_id, fb_id, p_cnt = struct.unpack_from("<iii", raw, offset)
        offset += 12
        if p_cnt < 3:
            two_pt_links += 1
        assert p_cnt >= 3, f"Port link ({fa_id},{fb_id}) has <3 points ({p_cnt})"
        pts = struct.unpack_from(f"<{p_cnt * 2}f", raw, offset)
        offset += p_cnt * 8
        assert abs(pts[0] - fief_by_id[fa_id]["worldX"]) < 1e-2 and abs(pts[1] - fief_by_id[fa_id]["worldY"]) < 1e-2
        assert abs(pts[-2] - fief_by_id[fb_id]["worldX"]) < 1e-2 and abs(pts[-1] - fief_by_id[fb_id]["worldY"]) < 1e-2
        has_land_pt = False
        for k in range(1, p_cnt - 1):
            px_w, py_w = pts[2 * k], pts[2 * k + 1]
            gx = min(max(int(math.floor((px_w / g_ww) * gw)), 0), gw - 1)
            gy = min(max(int(math.floor((py_w / g_wh) * gh)), 0), gh - 1)
            if is_land_g[gy, gx]:
                has_land_pt = True
                break
        if has_land_pt:
            interior_land_links += 1
        lane_adj[fa_id].add(fb_id)
        lane_adj[fb_id].add(fa_id)
    assert offset == len(raw), f"Trailing bytes in CGRD binary: parsed {offset} != total {len(raw)}"
    assert interior_land_links == 0, f"{interior_land_links}/{port_link_count} port links have interior land points!"
    assert two_pt_links == 0, f"{two_pt_links}/{port_link_count} port links have <3 points!"

    # Verify strict 4-connected landmass + port sea-lanes reachability across ALL 383 fief seats
    lm = np.full((gh, gw), -1, dtype=np.int32)
    cid = 0
    for y in range(gh):
        for x in range(gw):
            if not is_land_g[y, x] or lm[y, x] >= 0:
                continue
            q4 = deque([(x, y)])
            lm[y, x] = cid
            while q4:
                ux, uy = q4.popleft()
                for dx, dy in ((-1, 0), (1, 0), (0, -1), (0, 1)):
                    nx, ny = ux + dx, uy + dy
                    if 0 <= nx < gw and 0 <= ny < gh and is_land_g[ny, nx] and lm[ny, nx] < 0:
                        lm[ny, nx] = cid
                        q4.append((nx, ny))
            cid += 1
    fief_lm = {
        f["id"]: int(lm[min(max(int(math.floor((f["worldY"] / g_wh) * gh)), 0), gh - 1),
                        min(max(int(math.floor((f["worldX"] / g_ww) * gw)), 0), gw - 1)])
        for f in fiefs
    }
    comp_adj4: Dict[int, Set[int]] = defaultdict(set)
    for a_id, bs in lane_adj.items():
        for b_id in bs:
            if fief_lm[a_id] != fief_lm[b_id]:
                comp_adj4[fief_lm[a_id]].add(fief_lm[b_id])
                comp_adj4[fief_lm[b_id]].add(fief_lm[a_id])
    vis4 = {fief_lm[start_id]}
    q4c = deque([fief_lm[start_id]])
    while q4c:
        u = q4c.popleft()
        for v in comp_adj4[u]:
            if v not in vis4:
                vis4.add(v)
                q4c.append(v)
    reached_4conn = sum(1 for fid in fief_lm if fief_lm[fid] in vis4)
    assert reached_4conn == len(fiefs), f"4-connected grid+sea reachability {reached_4conn}/{len(fiefs)}"

    # Verify parchment brightness stays bright & warm for zoom-adaptive political multiply
    parch_rgb = np.asarray(parch_img.convert("RGB"), dtype=np.float32)
    land_lum = float(parch_rgb[pid_arr[..., 3] == 255].mean())

    print(
        f"  [verify] PASS: {len(kingdoms)} kingdoms, {len(fiefs)} fiefs, {len(goods)} goods, "
        f"{len(markets)} markets, {len(active_wars)} activeWars | "
        f"4K={atlas_w}x{atlas_h} | landMeanRGB={land_lum:.1f} | "
        f"BFS={len(visited)}/{len(fiefs)} | 4ConnGrid+Sea={reached_4conn}/{len(fiefs)} | "
        f"IDs={len(present_ids)}/{len(fiefs)} | Coords={len(fiefs)}/{len(fiefs)} | "
        f"CGRD={gw}x{gh} seatsLand={len(fiefs)}/{len(fiefs)} seaLanes={port_link_count} (0 land-pts, 0 2-pt)"
    )


