from __future__ import annotations

import math, time
from collections import defaultdict
from typing import Dict, List, Optional, Sequence, Set, Tuple
import numpy as np
from PIL import Image, ImageDraw
from .constants import (
    BIOME_PARCHMENT_RGB, PALETTE_FOREST_WASH, PALETTE_HILL_OCHRE,
    PALETTE_INK, PALETTE_PAPER, PALETTE_RIBBON, PALETTE_RIVER_DEEP, PALETTE_RIVER_FOAM,
    PALETTE_RIVER_SHALLOW, PALETTE_ROAD_FILL, PALETTE_ROAD_RUT, PALETTE_ROCK,
)
from .geometry import (
    box_blur_2d, chaikin_smooth, chamfer_distance_from_mask,
    draw_dashed_polyline, gaussian_approx_blur, generate_fbm, smoothstep,
)
from .parchment_sprites import (
    build_tree_sprite_bank, draw_craggy_mountain_peaks,
    draw_miniature_settlement_silhouettes, draw_nautical_rhumb_lines,
    paint_patchwork_farms, stamp_miniature_bridge, stamp_sprites_onto_canvas,
)

def build_parchment_image(
    cell_map: np.ndarray,
    cells: List[dict],
    burgs: List[dict],
    cell_prov: np.ndarray,
    cell_h: np.ndarray,
    cell_biome: np.ndarray,
    cell_is_lake: np.ndarray,
    cell_is_frozen_lake: np.ndarray,
    water_dist: np.ndarray,
    rivers: List[dict],
    routes: List[dict],
    az_w: float,
    az_h: float,
    seed: int = 210219303,
) -> Image.Image:
    """Render 4K hand-inked antique cartographic parchment atlas matching BattlefieldPainter.cs."""
    t0 = time.perf_counter()
    h, w = cell_map.shape
    sx = w / az_w
    sy = h / az_h
    rng = np.random.default_rng(seed)

    prov_map = cell_prov[cell_map]
    raw_h = cell_h[cell_map]
    biome_map = np.clip(cell_biome[cell_map], 0, len(BIOME_PARCHMENT_RGB) - 1)
    is_land = raw_h >= 20.0
    is_lake = (~is_land) & cell_is_lake[cell_map]
    is_frozen_lake = is_lake & cell_is_frozen_lake[cell_map]
    is_ocean = (~is_land) & (~is_lake)

    # 1. Nautical Ocean Bathymetry + 4 Concentric Hand-Inked Coastal Wave Ripples
    water_dist_smooth = gaussian_approx_blur(water_dist, radius=14, passes=2)
    ripple_dist = gaussian_approx_blur(water_dist, radius=2, passes=2)
    depth_from_h = np.clip((19.0 - raw_h) / 19.0, 0.0, 1.0)
    depth_smooth = gaussian_approx_blur(depth_from_h, radius=10, passes=2)
    dist_factor = np.clip(1.0 - np.exp(-water_dist_smooth / 44.0), 0.0, 1.0)
    bath = np.clip(0.74 * dist_factor + 0.26 * depth_smooth, 0.0, 1.0)

    ocean_shallow = np.array([169.0, 185.0, 174.0], dtype=np.float32)
    ocean_mid = np.array([132.0, 154.0, 153.0], dtype=np.float32)
    ocean_deep = np.array([92.0, 120.0, 129.0], dtype=np.float32)

    ocean_rgb = np.empty((h, w, 3), dtype=np.float32)
    t_mid = np.clip(bath * 2.0, 0.0, 1.0)[..., None]
    t_deep = np.clip((bath - 0.5) * 2.0, 0.0, 1.0)[..., None]
    ocean_rgb[:] = ocean_shallow * (1.0 - t_mid) + ocean_mid * t_mid
    ocean_rgb[:] = ocean_rgb * (1.0 - t_deep) + ocean_deep * t_deep

    # 4 crisp hand-inked concentric coastal contour wave ripples radiating out into sea
    ripple_a = np.zeros((h, w), dtype=np.float32)
    for ring_d, ring_alpha in ((4.5, 0.56), (10.5, 0.42), (17.5, 0.28), (25.5, 0.16)):
        cov = np.clip(1.0 - np.abs(ripple_dist - ring_d) / 0.95, 0.0, 1.0)
        ripple_a = np.maximum(ripple_a, cov * ring_alpha)
    ripple_a *= (water_dist > 1.5) & is_ocean
    ocean_rgb = ocean_rgb * (1.0 - ripple_a[..., None]) + PALETTE_INK * ripple_a[..., None]

    # Subtle coastal seafoam glow right next to shore
    foam_band = np.exp(-((water_dist - 2.2) ** 2) / 4.5) * (water_dist > 0.6) * 0.22
    ocean_rgb = ocean_rgb * (1.0 - foam_band[..., None]) + PALETTE_RIVER_FOAM * foam_band[..., None]

    # Soft dark shoreline drop shadow cast SE onto adjacent water
    land_shift_se = np.pad(is_land[:-2, :-2], ((2, 0), (2, 0)), mode="constant", constant_values=False)
    shore_shadow = (~is_land) & land_shift_se
    ocean_rgb = np.where(shore_shadow[..., None], ocean_rgb * 0.78 + PALETTE_INK * 0.22, ocean_rgb)

    # Lakes: translucent watercolor teal with delicate inner shoreline ripple
    lake_rgb = 0.62 * PALETTE_RIVER_SHALLOW + 0.38 * PALETTE_RIVER_DEEP
    frozen_lake_rgb = np.array([208.0, 220.0, 218.0], dtype=np.float32)
    lake_ripple = np.clip(1.0 - np.abs(ripple_dist - 3.5) / 0.85, 0.0, 1.0) * 0.34 * is_lake

    # 2. Rich Warm Antique Parchment Land Base + Subtle Watercolor Biome Wash
    land_f = is_land.astype(np.float32)
    land_mask_blur = np.maximum(gaussian_approx_blur(land_f, radius=6, passes=2), 1e-4)

    raw_biome_rgb = BIOME_PARCHMENT_RGB[biome_map]
    # Keep land bright & warm parchment so political overlay multiplies cleanly
    target_land_rgb = 0.50 * PALETTE_PAPER + 0.50 * raw_biome_rgb
    land_rgb = np.empty((h, w, 3), dtype=np.float32)
    for ch in range(3):
        blurred = gaussian_approx_blur(target_land_rgb[..., ch] * land_f, radius=6, passes=2)
        land_rgb[..., ch] = blurred / land_mask_blur

    # Multi-octave FBM parchment mottling, subtle tea stains, & crisp paper grain (BattlefieldPainter.cs)
    mott = generate_fbm(h, w, [(18, 36, 0.45), (48, 96, 0.32), (128, 256, 0.23)], rng)
    stain = smoothstep(0.62, 0.80, generate_fbm(h, w, [(14, 28, 0.65), (36, 72, 0.35)], rng))
    fib = generate_fbm(h, w, [(260, 520, 0.55), (600, 1200, 0.45)], rng)
    fine_grain = rng.normal(0.0, 1.0, size=(h, w)).astype(np.float32)
    paper_scale = (0.935 + 0.105 * mott) * (0.97 + 0.055 * fib) * (1.0 - 0.095 * stain)
    land_rgb = np.clip(land_rgb * paper_scale[..., None] + fine_grain[..., None] * 2.6, 0.0, 255.0)

    # Neutral wasteland cool-parchment tint
    neutral_land = is_land & (prov_map == 0)
    if np.any(neutral_land):
        gray = land_rgb.mean(axis=2, keepdims=True)
        land_rgb = np.where(neutral_land[..., None], 0.72 * land_rgb + 0.28 * (0.96 * gray), land_rgb)

    # 3. Smooth Elevation Field, NW Hillshading, & Constant-Width Topographic Contours
    land_elev_raw = np.where(is_land, np.maximum(raw_h - 20.0, 0.0), 0.0).astype(np.float32)
    elev_mask = np.maximum(gaussian_approx_blur(land_f, radius=5, passes=3), 1e-4)
    elev_smooth = gaussian_approx_blur(land_elev_raw * land_f, radius=5, passes=3) / elev_mask

    gy, gx = np.gradient(elev_smooth)
    slope_mag = np.hypot(gx, gy)

    # NW sunlight (-0.707, -0.707) & SE warm ochre/sepia shade
    slope_nw = -gx * 0.7071 - gy * 0.7071
    relief_weight = np.clip((elev_smooth - 3.0) / 22.0, 0.0, 1.0)
    shade = np.tanh(slope_nw * 0.55) * (0.30 + 0.70 * relief_weight)

    lit = np.maximum(shade, 0.0)[..., None]
    dark = np.maximum(-shade, 0.0)[..., None]
    land_rgb = land_rgb * (1.0 - lit * 0.24) + PALETTE_RIBBON * (lit * 0.24)
    hill_shadow_col = 0.52 * PALETTE_HILL_OCHRE + 0.48 * PALETTE_INK
    land_rgb = land_rgb * (1.0 - dark * 0.40) + hill_shadow_col * (dark * 0.40)

    # Ochre highland wash & alpine stone tint
    highland_t = smoothstep(14.0, 44.0, elev_smooth)[..., None]
    land_rgb = land_rgb * (1.0 - highland_t * 0.20) + PALETTE_HILL_OCHRE * (highland_t * 0.20)
    peak_t = smoothstep(38.0, 62.0, elev_smooth)[..., None]
    land_rgb = land_rgb * (1.0 - peak_t * 0.26) + PALETTE_ROCK * (peak_t * 0.26)

    # Constant-width sepia topographic contour lines (BattlefieldPainter.cs lines 275-287)
    inv_slope = 1.0 / (slope_mag + 0.09)
    contour_a = np.zeros((h, w), dtype=np.float32)
    contour_levels = (
        (10.0, 0.34, 0.80),  # h=30 foothills
        (18.0, 0.62, 1.05),  # h=38 primary hill boundary
        (26.0, 0.50, 0.88),  # h=46 highlands
        (34.0, 0.58, 0.95),  # h=54 mountain base
        (43.0, 0.52, 0.88),  # h=63 upper ridges
        (53.0, 0.48, 0.82),  # h=73 high peaks
        (63.0, 0.42, 0.75),  # h=83 summits
    )
    for lvl, c_alpha, half_px in contour_levels:
        dist_px = np.abs(elev_smooth - lvl) * inv_slope
        cov = np.clip(1.0 - dist_px / half_px, 0.0, 1.0)
        contour_a = np.maximum(contour_a, cov * c_alpha)
    contour_a *= is_land & (slope_mag > 0.035)
    land_rgb = land_rgb * (1.0 - contour_a[..., None]) + PALETTE_INK * contour_a[..., None]

    # Soft inner warm sepia shoreline tint on land
    land_dist = chamfer_distance_from_mask(~is_land, max_dist=36.0)
    coast_warm = np.exp(-land_dist / 5.5) * is_land * 0.13
    land_rgb = land_rgb * (1.0 - coast_warm[..., None]) + PALETTE_HILL_OCHRE * coast_warm[..., None]

    # 4. Organic Woodland Ground Wash & Wobbly Ink Perimeter (for Forest Biomes 5..9)
    forest_biome = is_land & np.isin(biome_map, [5, 6, 7, 8, 9]) & (elev_smooth < 46.0)
    forest_biome_smooth = gaussian_approx_blur(forest_biome.astype(np.float32), radius=5, passes=2)
    wood_fbm = generate_fbm(h, w, [(48, 96, 0.45), (140, 280, 0.35), (320, 640, 0.20)], rng)
    # Denser rainforest/deciduous/taiga clumps with natural glades & open meadows
    wood_density_boost = np.where(np.isin(biome_map, [6, 7, 8]), 0.08, np.where(biome_map == 9, 0.04, -0.02)).astype(np.float32)
    wood_field = (forest_biome_smooth * (wood_fbm + 0.14 + wood_density_boost)) - 0.44
    woodland_mask = is_land & (wood_field > 0.0) & (land_dist > 2.5)

    # Soft olive/spruce ForestWash inside wooded patches
    fw_a = np.where(woodland_mask, 0.38, 0.0).astype(np.float32)
    land_rgb = land_rgb * (1.0 - fw_a[..., None]) + PALETTE_FOREST_WASH * fw_a[..., None]

    # Crisp wobbly ink perimeter along forest boundary (BattlefieldPainter.cs lines 300-313)
    wgy, wgx = np.gradient(wood_field)
    w_slope = np.hypot(wgx, wgy) + 1e-4
    w_edge_px = np.abs(wood_field) / w_slope
    w_edge_a = 0.62 * np.clip(1.0 - w_edge_px / 1.05, 0.0, 1.0) * is_land * (land_dist > 2.5) * (forest_biome_smooth > 0.25)
    land_rgb = land_rgb * (1.0 - w_edge_a[..., None]) + PALETTE_INK * w_edge_a[..., None]

    # Combine land, ocean, lakes + crisp dark inked shoreline
    ocean_grain = (0.96 + 0.06 * mott) * (0.985 + 0.03 * fib)
    ocean_rgb = np.clip(ocean_rgb * ocean_grain[..., None] + fine_grain[..., None] * 1.6, 0.0, 255.0)
    canvas = np.where(is_land[..., None], land_rgb, ocean_rgb)
    canvas = np.where(is_lake[..., None], lake_rgb * ocean_grain[..., None], canvas)
    canvas = np.where(is_frozen_lake[..., None], frozen_lake_rgb * ocean_grain[..., None], canvas)
    canvas = canvas * (1.0 - lake_ripple[..., None]) + PALETTE_INK * lake_ripple[..., None]

    # Crisp dark ink shoreline (1.5-2px)
    l_up = np.pad(is_land[:-1, :], ((1, 0), (0, 0)), mode="edge")
    l_dn = np.pad(is_land[1:, :], ((0, 1), (0, 0)), mode="edge")
    l_lt = np.pad(is_land[:, :-1], ((0, 0), (1, 0)), mode="edge")
    l_rt = np.pad(is_land[:, 1:], ((0, 0), (0, 1)), mode="edge")
    coast_land_px = is_land & ((~l_up) | (~l_dn) | (~l_lt) | (~l_rt))
    coast_water_px = (~is_land) & (l_up | l_dn | l_lt | l_rt)
    canvas = np.where(coast_land_px[..., None], 0.14 * canvas + 0.86 * PALETTE_INK, canvas)
    canvas = np.where(coast_water_px[..., None], 0.54 * canvas + 0.46 * PALETTE_INK, canvas)

    # 5. Faint Nautical Compass Rhumb Lines in Deep Water
    draw_nautical_rhumb_lines(canvas, is_ocean, water_dist)

    # Build quick raster mask of roads/trails & rivers so farms & trees stay respectfully off corridors
    road_corridor_img = Image.new("L", (w, h), 0)
    rc_draw = ImageDraw.Draw(road_corridor_img)
    for rt in routes:
        grp = rt.get("group")
        if grp not in ("roads", "trails"):
            continue
        rpts = rt.get("points", [])
        if len(rpts) >= 2:
            pts = [(pt[0] * sx, pt[1] * sy) for pt in rpts]
            rc_draw.line(pts, fill=255, width=14 if grp == "roads" else 8)
    road_corridor_mask = np.asarray(road_corridor_img, dtype=np.uint8) > 0

    river_corridor_img = Image.new("L", (w, h), 0)
    rv_draw = ImageDraw.Draw(river_corridor_img)
    n_cells = len(cells)
    smoothed_rivers: List[Tuple[List[Tuple[float, float]], float, float, bool]] = []
    for riv in rivers:
        rcells = [ci for ci in riv.get("cells", []) if 0 <= ci < n_cells]
        if len(rcells) < 2:
            continue
        raw_pts = [(cells[ci]["p"][0] * sx, cells[ci]["p"][1] * sy) for ci in rcells]
        pts = chaikin_smooth(raw_pts, iterations=1)
        discharge = float(riv.get("discharge", 50.0))
        riv_w = float(riv.get("width", 0.05))
        is_frozen = riv.get("group") == "frozen"
        max_w = min(7.6, max(1.5, 1.15 + 0.82 * math.log1p(discharge / 40.0) + 2.8 * riv_w))
        smoothed_rivers.append((pts, max_w, discharge, is_frozen))
        rv_draw.line(pts, fill=255, width=max(5, int(round(max_w + 5))))
    river_corridor_mask = np.asarray(river_corridor_img, dtype=np.uint8) > 0

    # 6. Patchwork Quilted Farm Fields in Fertile Lowlands
    farm_mask = paint_patchwork_farms(
        canvas=canvas,
        is_land=is_land,
        biome_map=biome_map,
        elev_smooth=elev_smooth,
        woodland_mask=woodland_mask,
        road_dist_mask=road_corridor_mask | river_corridor_mask,
        burgs=burgs,
        sx=sx,
        sy=sy,
        rng=rng,
    )

    # 7. Radial Slope Hachures & Craggy Mountain Peak Ridges
    topo_layer = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    tdraw = ImageDraw.Draw(topo_layer)

    hach_step = 8
    for hy in range(6, h - 6, hach_step):
        for hx in range(6, w - 6, hach_step):
            x = hx + float(rng.uniform(0.0, hach_step))
            y = hy + float(rng.uniform(0.0, hach_step))
            ix, iy = int(x), int(y)
            if ix < 2 or ix >= w - 2 or iy < 2 or iy >= h - 2:
                continue
            if not is_land[iy, ix] or woodland_mask[iy, ix] or farm_mask[iy, ix] or road_corridor_mask[iy, ix]:
                continue
            ev = float(elev_smooth[iy, ix])
            if ev < 7.0 or ev > 62.0:
                continue
            sl = float(slope_mag[iy, ix])
            if sl < 0.13:
                continue
            # Downhill unit vector = -grad / slope
            dx = -float(gx[iy, ix]) / sl
            dy = -float(gy[iy, ix]) / sl
            hlen = min(10.0, 3.6 + sl * 9.5)
            h_alpha = int(min(138, max(58, int(sl * 210))))
            tdraw.line([(x, y), (x + dx * hlen, y + dy * hlen)], fill=(51, 36, 23, h_alpha), width=1)

    draw_craggy_mountain_peaks(tdraw, is_land, elev_smooth, slope_mag, rng)
    topo_arr = np.asarray(topo_layer, dtype=np.float32)
    ta = topo_arr[..., 3:4] / 255.0
    canvas[:] = canvas * (1.0 - ta) + topo_arr[..., :3] * ta

    # 8. Ink-Outlined Rivers with Sparkling White Current Streaks
    river_layer = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    rdraw = ImageDraw.Draw(river_layer)
    river_exact_mask_img = Image.new("L", (w, h), 0)
    rem_draw = ImageDraw.Draw(river_exact_mask_img)

    for pts, max_w, discharge, is_frozen in smoothed_rivers:
        src_w = max(1.1, min(max_w * 0.42, 1.8))
        n_seg = len(pts) - 1
        if is_frozen:
            bank_col = (64, 54, 44, 195)
            fill_col = (196, 214, 216, 235)
            foam_col = (238, 244, 245, 195)
        else:
            bank_col = (51, 36, 23, 218)
            fill_col = (128, 158, 158, 242)
            foam_col = (218, 228, 215, 185)

        # Crisp dark sepia bank casing
        for i in range(n_seg):
            frac = (i + 0.5) / max(1, n_seg)
            sw = src_w + (max_w - src_w) * (frac ** 0.85)
            bw = max(2, int(round(sw + 2.2)))
            rdraw.line([pts[i], pts[i + 1]], fill=bank_col, width=bw)
            if sw >= 1.8:
                rem_draw.line([pts[i], pts[i + 1]], fill=255, width=max(2, int(round(sw + 1.5))))
        # Slate-teal river water fill
        for i in range(n_seg):
            frac = (i + 0.5) / max(1, n_seg)
            sw = src_w + (max_w - src_w) * (frac ** 0.85)
            cw = max(1, int(round(sw)))
            rdraw.line([pts[i], pts[i + 1]], fill=fill_col, width=cw)
        # Sparkling white current/foam streaks along medium & wide rivers
        if max_w >= 2.5:
            foam_pts = pts[len(pts) // 5 :]
            if len(foam_pts) >= 2:
                draw_dashed_polyline(rdraw, foam_pts, color=foam_col, width=1, dash_len=5.0, gap_len=7.5)

    riv_arr = np.asarray(river_layer, dtype=np.float32)
    ra = riv_arr[..., 3:4] / 255.0
    canvas[:] = canvas * (1.0 - ra) + riv_arr[..., :3] * ra
    river_exact_mask = np.asarray(river_exact_mask_img, dtype=np.uint8) > 0

    # 9. Hand-Inked Deciduous & Pine Forest Canopies (BattlefieldPainter.cs StampTree style!)
    decid_bank, pine_bank = build_tree_sprite_bank(rng)
    tree_stamps: List[Tuple[int, int, int, bool]] = []
    n_decid = len(decid_bank)
    n_pine = len(pine_bank)

    # Jittered hex lattice across woodland patches (~10.5px spacing at 4K -> lush clustered canopy!)
    sp_x = 10.5
    sp_y = 9.0
    row_idx = 0
    for yy_f in np.arange(8.0, h - 8.0, sp_y):
        x_off = (sp_x * 0.5) if (row_idx & 1) else 0.0
        row_idx += 1
        for xx_f in np.arange(8.0 + x_off, w - 8.0, sp_x):
            tx = int(round(xx_f + float(rng.uniform(-3.2, 3.2))))
            ty = int(round(yy_f + float(rng.uniform(-2.8, 2.8))))
            if tx < 6 or tx >= w - 6 or ty < 6 or ty >= h - 6:
                continue
            if not woodland_mask[ty, tx]:
                continue
            if road_corridor_mask[ty, tx] or river_corridor_mask[ty, tx] or farm_mask[ty, tx]:
                continue
            b_id = int(biome_map[ty, tx])
            ev = float(elev_smooth[ty, tx])
            # Taiga(9) & high cold slopes -> starry pines; Tropical/Temperate -> lush deciduous (with occasional northern pine)
            if b_id == 9 or ev >= 28.0:
                is_pine = True
            elif b_id == 8 and ty < h * 0.42:
                is_pine = float(rng.random()) < 0.45
            else:
                is_pine = float(rng.random()) < 0.08
            variant = int(rng.integers(0, n_pine if is_pine else n_decid))
            tree_stamps.append((tx, ty, variant, is_pine))

    # Add scattered miniature copses / lone decorative trees in open plains & hills (just like field_1207.png!)
    for _ in range(1800):
        tx = int(rng.integers(16, w - 16))
        ty = int(rng.integers(16, h - 16))
        if not is_land[ty, tx] or woodland_mask[ty, tx] or road_corridor_mask[ty, tx] or river_corridor_mask[ty, tx] or farm_mask[ty, tx]:
            continue
        b_id = int(biome_map[ty, tx])
        if b_id in (1, 2, 11) or elev_smooth[ty, tx] > 38.0:
            continue
        is_pine = (b_id in (9, 10) or elev_smooth[ty, tx] > 24.0)
        # Small 1-3 tree copse
        for _k in range(int(rng.integers(1, 4))):
            ox = tx + int(rng.integers(-6, 7))
            oy = ty + int(rng.integers(-6, 7))
            if 6 <= ox < w - 6 and 6 <= oy < h - 6 and is_land[oy, ox] and not road_corridor_mask[oy, ox] and not river_corridor_mask[oy, ox]:
                variant = int(rng.integers(0, n_pine if is_pine else n_decid))
                tree_stamps.append((ox, oy, variant, is_pine))

    stamp_sprites_onto_canvas(canvas, tree_stamps, decid_bank, pine_bank)

    # 10. Double-Inked Cartographic Roads, Trails, Sea Routes, Bridges & Miniature Settlements
    base_img = Image.fromarray(np.clip(canvas, 0, 255).astype(np.uint8), mode="RGB").convert("RGBA")
    route_layer = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    rtdraw = ImageDraw.Draw(route_layer)

    # Dashed sea routes in muted antique ink over ocean
    sea_ink = (44, 34, 24, 138)
    for rt in routes:
        if rt.get("group") != "searoutes":
            continue
        rpts = rt.get("points", [])
        if len(rpts) >= 2:
            pts = [(pt[0] * sx, pt[1] * sy) for pt in rpts]
            draw_dashed_polyline(rtdraw, pts, color=sea_ink, width=2, dash_len=9.0, gap_len=7.5)

    # Collect bridge candidates where roads/trails cross drawn rivers
    bridge_candidates: List[Tuple[float, float, float, float, bool]] = []

    def scan_river_crossings(pts: Sequence[Tuple[float, float]], is_major: bool) -> None:
        for i in range(len(pts) - 1):
            x0, y0 = pts[i]
            x1, y1 = pts[i + 1]
            seg_len = math.hypot(x1 - x0, y1 - y0)
            if seg_len < 1.0:
                continue
            steps = max(2, int(math.ceil(seg_len / 2.5)))
            tx, ty = (x1 - x0) / seg_len, (y1 - y0) / seg_len
            for s_i in range(1, steps):
                t = s_i / steps
                px = x0 + (x1 - x0) * t
                py = y0 + (y1 - y0) * t
                ix, iy = int(round(px)), int(round(py))
                if 4 <= ix < w - 4 and 4 <= iy < h - 4 and river_exact_mask[iy, ix]:
                    bridge_candidates.append((px, py, tx, ty, is_major))
                    break

    # Trails (dainty warm-cream core + fine muted sepia outline/dots)
    trail_ink = (88, 64, 40, 148)
    trail_fill = (228, 212, 172, 160)
    for rt in routes:
        if rt.get("group") != "trails":
            continue
        rpts = rt.get("points", [])
        if len(rpts) < 2:
            continue
        pts = [(pt[0] * sx, pt[1] * sy) for pt in rpts]
        rtdraw.line(pts, fill=trail_ink, width=3)
        rtdraw.line(pts, fill=trail_fill, width=1)
        scan_river_crossings(pts, is_major=False)

    # Major Roads (BattlefieldPainter.cs double-inked ribbon + cream fill + broken center rut)
    road_ink = (51, 36, 23, 225)
    road_fill = (232, 216, 175, 240)
    road_rut = (145, 118, 78, 155)
    for rt in routes:
        if rt.get("group") != "roads":
            continue
        rpts = rt.get("points", [])
        if len(rpts) < 2:
            continue
        pts = chaikin_smooth([(pt[0] * sx, pt[1] * sy) for pt in rpts], iterations=1)
        rtdraw.line(pts, fill=road_ink, width=6)
        rtdraw.line(pts, fill=road_fill, width=4)
        draw_dashed_polyline(rtdraw, pts, color=road_rut, width=1, dash_len=5.0, gap_len=5.0)
        scan_river_crossings(pts, is_major=True)

    # Stamp miniature hand-inked stone parapet bridges at deduplicated road-river crossings
    bridge_candidates.sort(key=lambda b: (0 if b[4] else 1))  # Major road bridges first
    placed_bridges: List[Tuple[float, float]] = []
    for bx, by, tx, ty, is_major in bridge_candidates:
        if any((bx - px) ** 2 + (by - py) ** 2 < 260.0 for px, py in placed_bridges):
            continue
        placed_bridges.append((bx, by))
        stamp_miniature_bridge(
            rtdraw, bx, by, tx, ty,
            length=12.5 if is_major else 9.5,
            half_width=3.6 if is_major else 2.7,
        )

    # Subtle miniature hand-inked castle/town silhouettes near capitals & major cities
    draw_miniature_settlement_silhouettes(rtdraw, burgs, sx, sy)

    base_img = Image.alpha_composite(base_img, route_layer)
    final_img = base_img.convert("RGB").convert("RGBA")
    print(
        f"  Painted 4K hand-inked parchment atlas ({w}x{h}) in {time.perf_counter() - t0:.2f}s "
        f"(trees={len(tree_stamps)}, bridges={len(placed_bridges)})"
    )
    return final_img


# ---------------------------------------------------------------------------
# 640x322 Terrain Grid & Port Sea-Lane Polyline Builder (congia_terrain_grid.bytes)
# ---------------------------------------------------------------------------

