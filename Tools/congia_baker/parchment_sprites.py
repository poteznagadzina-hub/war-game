from __future__ import annotations

import math
from typing import Dict, List, Optional, Sequence, Tuple
import numpy as np
from PIL import Image, ImageDraw
from .constants import (
    FIELD_TINTS_RGB, PALETTE_BRIDGE_PARAPET, PALETTE_BRIDGE_STONE,
    PALETTE_DECID_BASE, PALETTE_HEDGE, PALETTE_HILL_OCHRE, PALETTE_INK,
    PALETTE_PAPER, PALETTE_PINE_BASE, PALETTE_RIBBON, PALETTE_ROCK, PALETTE_ROCK_SHADE,
    PALETTE_TREE_SHADOW,
)
from .geometry import smoothstep

def build_tree_sprite_bank(rng: np.random.Generator) -> Tuple[List[Tuple[np.ndarray, np.ndarray]], List[Tuple[np.ndarray, np.ndarray]]]:
    """
    Pre-render crisp hand-inked canopy sprites matching BattlefieldPainter.cs StampTree():
      - Deciduous: 5-lobe rounded canopy puffs with SE drop shadow, NW sunlight, crisp sepia ink outline
      - Pine: 9-lobe starry dark spruce crowns with SE drop shadow, NW highlight, crisp sepia ink outline
    Returns (deciduous_sprites, pine_sprites) where each entry is (rgb_float32, alpha_float32).
    """
    def make_sprite(radius: float, phase: float, pine: bool, dark: bool) -> Tuple[np.ndarray, np.ndarray]:
        pad = int(math.ceil(radius * 1.75)) + 2
        sz = pad * 2 + 1
        yy, xx = np.mgrid[-pad : pad + 1, -pad : pad + 1].astype(np.float32)

        lobes = 9 if pine else 5
        amp = 0.21 if pine else 0.08
        base_col = (PALETTE_PINE_BASE if pine else PALETTE_DECID_BASE).copy()
        if dark:
            base_col *= 0.84

        # Output RGBA accumulator (straight RGB + alpha)
        rgb = np.zeros((sz, sz, 3), dtype=np.float32)
        alpha = np.zeros((sz, sz), dtype=np.float32)

        # 1. Soft SE drop shadow (PIL y increases downward -> SE is +x, +y)
        sh_off = radius * 0.34
        sx = xx - sh_off
        sy = yy - sh_off
        sd = np.hypot(sx, sy)
        sth = np.arctan2(sy, sx)
        srr = radius * (1.0 + amp * np.sin(lobes * sth + phase))
        sh_a = 0.40 * np.clip(srr - sd + 0.35, 0.0, 1.0)
        mask_sh = sh_a > 0.01
        rgb[mask_sh] = PALETTE_TREE_SHADOW
        alpha[mask_sh] = sh_a[mask_sh]

        # 2. Canopy body + NW lighting + crisp sepia ink outline
        d = np.hypot(xx, yy)
        th = np.arctan2(yy, xx)
        rr = radius * (1.0 + amp * np.sin(lobes * th + phase))

        # Body coverage
        body_a = np.clip(rr - d + 0.45, 0.0, 1.0)
        # NW directional light (top-left = -x, -y in PIL)
        lit = np.clip(0.54 + (-xx * 0.72 - yy * 0.72) / max(radius * 2.1, 1.0), 0.16, 1.0)
        body_mult = 0.76 + 0.40 * lit
        body_rgb = np.clip(base_col[None, None, :] * body_mult[..., None], 0.0, 255.0)
        # Subtle warm sunlit highlight on NW crown top
        nw_hi = np.clip((-xx * 0.7 - yy * 0.7) / max(radius, 1.0) - 0.15, 0.0, 1.0) * (1.0 - np.clip(d / max(radius, 1.0), 0.0, 1.0))
        body_rgb = body_rgb * (1.0 - nw_hi[..., None] * 0.25) + PALETTE_RIBBON * (nw_hi[..., None] * 0.25)

        # Pine central dark spire accent
        if pine:
            spire = np.clip(1.0 - d / max(radius * 0.38, 1.0), 0.0, 1.0) * 0.32
            body_rgb = body_rgb * (1.0 - spire[..., None]) + PALETTE_INK * (spire[..., None])

        # Alpha-over body onto shadow
        out_a = body_a + alpha * (1.0 - body_a)
        safe_a = np.maximum(out_a, 1e-5)
        rgb = (body_rgb * body_a[..., None] + rgb * (alpha * (1.0 - body_a))[..., None]) / safe_a[..., None]
        alpha = out_a

        # Crisp dark sepia ink outline around lobe rim (~1.15px wide)
        outline_dist = np.abs(d - rr)
        outline_a = 0.90 * np.clip(1.0 - outline_dist / 1.05, 0.0, 1.0)
        out_a2 = outline_a + alpha * (1.0 - outline_a)
        safe_a2 = np.maximum(out_a2, 1e-5)
        rgb = (PALETTE_INK[None, None, :] * outline_a[..., None] + rgb * (alpha * (1.0 - outline_a))[..., None]) / safe_a2[..., None]
        alpha = out_a2

        return rgb.astype(np.float32), alpha.astype(np.float32)

    decid_bank = []
    pine_bank = []
    for i in range(18):
        r_d = float(rng.uniform(4.8, 7.6))
        r_p = float(rng.uniform(4.8, 7.8))
        ph = float(rng.uniform(0.0, math.tau))
        dark = (i % 3 == 0)
        decid_bank.append(make_sprite(r_d, ph, pine=False, dark=dark))
        pine_bank.append(make_sprite(r_p, ph, pine=True, dark=dark))
    return decid_bank, pine_bank


def stamp_sprites_onto_canvas(
    canvas: np.ndarray,
    stamps: List[Tuple[int, int, int, bool]],
    decid_bank: List[Tuple[np.ndarray, np.ndarray]],
    pine_bank: List[Tuple[np.ndarray, np.ndarray]],
) -> None:
    """Alpha-blend sorted tree sprites onto RGB float32 canvas in painter's order (north-to-south)."""
    h, w, _ = canvas.shape
    # Painter's algorithm: smaller PIL y (further north) first so southern crowns overlap naturally
    stamps.sort(key=lambda item: item[1])
    for cx, cy, variant, is_pine in stamps:
        s_rgb, s_a = pine_bank[variant] if is_pine else decid_bank[variant]
        sh, sw = s_a.shape
        hy, hx = sh // 2, sw // 2
        y0, x0 = cy - hy, cx - hx
        y1, x1 = y0 + sh, x0 + sw
        if x1 <= 0 or y1 <= 0 or x0 >= w or y0 >= h:
            continue
        sy0 = max(0, -y0)
        sx0 = max(0, -x0)
        sy1 = sh - max(0, y1 - h)
        sx1 = sw - max(0, x1 - w)
        cy0 = max(0, y0)
        cx0 = max(0, x0)
        cy1 = min(h, y1)
        cx1 = min(w, x1)

        a = s_a[sy0:sy1, sx0:sx1, None]
        dst = canvas[cy0:cy1, cx0:cx1]
        dst[:] = dst * (1.0 - a) + s_rgb[sy0:sy1, sx0:sx1] * a


def paint_patchwork_farms(
    canvas: np.ndarray,
    is_land: np.ndarray,
    biome_map: np.ndarray,
    elev_smooth: np.ndarray,
    woodland_mask: np.ndarray,
    road_dist_mask: np.ndarray,
    burgs: List[dict],
    sx: float,
    sy: float,
    rng: np.random.Generator,
) -> np.ndarray:
    """Stamp miniature quilted tilled farm plots in fertile lowland plains near towns & cities."""
    h, w, _ = canvas.shape
    farm_mask = np.zeros((h, w), dtype=bool)
    farm_layer = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    fdraw = ImageDraw.Draw(farm_layer)

    # Agricultural biomes: Savanna(3), Grassland(4), Tropical seasonal(5), Temperate deciduous(6)
    fertile = is_land & np.isin(biome_map, [3, 4, 5, 6]) & (elev_smooth < 17.0) & (~woodland_mask)

    placed_centers: List[Tuple[float, float]] = []
    # Sort burgs by population descending so major towns/cities get cozy farm quilts first
    major_burgs = sorted(burgs, key=lambda b: float(b.get("population", 0.0)), reverse=True)

    for b in major_burgs[:900]:
        bx = float(b["x"]) * sx
        by = float(b["y"]) * sy
        pop = float(b.get("population", 1.0))
        n_plots = 5 if pop >= 10.0 else (3 if pop >= 3.0 else 2)
        for _ in range(n_plots):
            ang = float(rng.uniform(0.0, math.tau))
            dist = float(rng.uniform(14.0, 58.0))
            cx = bx + math.cos(ang) * dist
            cy = by + math.sin(ang) * dist
            ix, iy = int(round(cx)), int(round(cy))
            if ix < 24 or ix >= w - 24 or iy < 24 or iy >= h - 24:
                continue
            if not fertile[iy, ix] or road_dist_mask[iy, ix]:
                continue
            # Avoid overlapping previous farm plots too tightly
            if any((cx - px) ** 2 + (cy - py) ** 2 < 240.0 for px, py in placed_centers[-28:]):
                continue

            fw = float(rng.uniform(13.0, 23.0))
            fh = float(rng.uniform(8.5, 15.0))
            theta = float(rng.uniform(-0.42, 0.42))
            ca, sa = math.cos(theta), math.sin(theta)
            hw, hh = fw * 0.5, fh * 0.5

            # Check all 4 corners lie on fertile land
            corners = []
            ok = True
            for lx, ly in ((-hw, -hh), (hw, -hh), (hw, hh), (-hw, hh)):
                rx = cx + lx * ca - ly * sa
                ry = cy + lx * sa + ly * ca
                rix, riy = int(round(rx)), int(round(ry))
                if rix < 2 or rix >= w - 2 or riy < 2 or riy >= h - 2 or not fertile[riy, rix] or road_dist_mask[riy, rix]:
                    ok = False
                    break
                corners.append((rx, ry))
            if not ok:
                continue

            placed_centers.append((cx, cy))
            tint = FIELD_TINTS_RGB[int(rng.integers(0, len(FIELD_TINTS_RGB)))]
            furrow_col = (int(tint[0] * 0.78), int(tint[1] * 0.78), int(tint[2] * 0.78), 145)
            hedge_col = (int(PALETTE_HEDGE[0]), int(PALETTE_HEDGE[1]), int(PALETTE_HEDGE[2]), 185)

            fdraw.polygon(corners, fill=(tint[0], tint[1], tint[2], 140))
            # Fine tilled furrow stripes
            n_furrows = max(3, int(round(fh / 3.0)))
            for k in range(1, n_furrows):
                ly = -hh + (fh * k) / n_furrows
                p0 = (cx + (-hw + 1.0) * ca - ly * sa, cy + (-hw + 1.0) * sa + ly * ca)
                p1 = (cx + (hw - 1.0) * ca - ly * sa, cy + (hw - 1.0) * sa + ly * ca)
                fdraw.line([p0, p1], fill=furrow_col, width=1)
            # Crisp hedgerow perimeter
            fdraw.line(corners + [corners[0]], fill=hedge_col, width=1)

            # Mark bounding box in farm_mask so hachures/trees don't stomp inside farm plots
            pad_b = int(max(hw, hh)) + 2
            farm_mask[max(0, iy - pad_b) : min(h, iy + pad_b + 1), max(0, ix - pad_b) : min(w, ix + pad_b + 1)] = True

    arr = np.asarray(farm_layer, dtype=np.float32)
    a = arr[..., 3:4] / 255.0
    canvas[:] = canvas * (1.0 - a) + arr[..., :3] * a
    return farm_mask


def draw_craggy_mountain_peaks(
    draw: ImageDraw.ImageDraw,
    is_land: np.ndarray,
    elev_smooth: np.ndarray,
    slope_mag: np.ndarray,
    rng: np.random.Generator,
) -> None:
    """Stamp miniature hand-inked craggy alpine peaks & ridge chevrons on high mountains (h >= 58)."""
    h, w = elev_smooth.shape
    step = 20
    peaks: List[Tuple[float, float, float]] = []
    for gy in range(18, h - 18, step):
        for gx in range(18, w - 18, step):
            cx = gx + float(rng.uniform(-7.0, 7.0))
            cy = gy + float(rng.uniform(-7.0, 7.0))
            ix, iy = int(round(cx)), int(round(cy))
            if not is_land[iy, ix]:
                continue
            ev = float(elev_smooth[iy, ix])
            if ev < 37.0:  # h >= 57
                continue
            # Higher peaks slightly larger and more dramatic
            scale = 1.0 + np.clip((ev - 37.0) / 28.0, 0.0, 1.0) * 0.95
            peaks.append((cx, cy, float(scale)))

    # Sort north-to-south for natural overlap
    peaks.sort(key=lambda p: p[1])

    ink = (54, 38, 24, 215)
    ink_soft = (72, 52, 34, 155)
    lit_rock = (232, 222, 194, 155)
    shade_rock = (148, 122, 86, 165)

    for cx, cy, sc in peaks:
        pw = 9.0 * sc
        ph = 7.5 * sc
        apex = (cx + float(rng.uniform(-1.2, 1.2)), cy - ph)
        left_base = (cx - pw, cy + ph * 0.25)
        right_base = (cx + pw, cy + ph * 0.28)
        ridge_mid = (cx + float(rng.uniform(-1.0, 1.8)), cy + ph * 0.22)

        # Lit NW face & shaded SE face
        draw.polygon([apex, left_base, ridge_mid], fill=lit_rock)
        draw.polygon([apex, ridge_mid, right_base], fill=shade_rock)
        # Fine SE slope hachure strokes inside shaded face
        for f in (0.35, 0.65):
            sx0 = apex[0] + (ridge_mid[0] - apex[0]) * f
            sy0 = apex[1] + (ridge_mid[1] - apex[1]) * f
            sx1 = sx0 + (right_base[0] - ridge_mid[0]) * (0.45 + 0.35 * f)
            sy1 = sy0 + (right_base[1] - ridge_mid[1]) * 0.45 + 1.5
            draw.line([(sx0, sy0), (sx1, sy1)], fill=ink_soft, width=1)
        # Crisp craggy ridge ink strokes
        draw.line([left_base, apex, right_base], fill=ink, width=1)
        draw.line([apex, ridge_mid], fill=ink_soft, width=1)


def draw_nautical_rhumb_lines(
    canvas: np.ndarray,
    is_ocean: np.ndarray,
    water_dist: np.ndarray,
) -> None:
    """Draw delicate antique compass rhumb rays across open deep ocean basins."""
    h, w, _ = canvas.shape
    rhumb_layer = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    rdraw = ImageDraw.Draw(rhumb_layer)

    # Pick 3 well-spaced deep-ocean hub centers automatically (West, Central-North/South, East oceans)
    thirds = [(0, w // 3), (w // 3, (2 * w) // 3), ((2 * w) // 3, w)]
    hubs: List[Tuple[int, int]] = []
    for x0, x1 in thirds:
        sub = water_dist[:, x0:x1]
        best_flat = int(np.argmax(sub))
        by, bx_rel = divmod(best_flat, x1 - x0)
        if float(sub[by, bx_rel]) > 55.0:
            hubs.append((x0 + bx_rel, by))

    ray_col = (52, 42, 30, 38)
    arc_col = (52, 42, 30, 32)
    hub_col = (52, 42, 30, 62)

    for hx, hy in hubs:
        # Subtle compass hub rings
        for rr in (10, 22, 130, 260):
            rdraw.ellipse((hx - rr, hy - rr, hx + rr, hy + rr), outline=arc_col, width=1)
        # 16 classical nautical rhumb rays
        for k in range(16):
            ang = k * (math.tau / 16.0)
            r_len = 900.0 if (k % 2 == 0) else 520.0
            x2 = hx + math.cos(ang) * r_len
            y2 = hy + math.sin(ang) * r_len
            rdraw.line([(hx, hy), (x2, y2)], fill=ray_col, width=1)
        # Tiny 4-point star at hub center
        for k in range(4):
            ang = k * (math.pi * 0.5)
            rdraw.line([(hx, hy), (hx + math.cos(ang) * 14.0, hy + math.sin(ang) * 14.0)], fill=hub_col, width=1)

    # Clip strictly to open ocean (> 34px from land) with soft fade-in
    open_fade = smoothstep(26.0, 56.0, water_dist) * is_ocean.astype(np.float32)
    arr = np.asarray(rhumb_layer, dtype=np.float32)
    a = (arr[..., 3] / 255.0) * open_fade
    canvas[:] = canvas * (1.0 - a[..., None]) + arr[..., :3] * a[..., None]


def stamp_miniature_bridge(
    draw: ImageDraw.ImageDraw,
    cx: float,
    cy: float,
    tx: float,
    ty: float,
    length: float = 11.0,
    half_width: float = 3.2,
) -> None:
    """Stamp a miniature hand-inked stone parapet bridge matching BattlefieldPainter.cs."""
    nx, ny = -ty, tx
    hl = length * 0.5

    def to_world(lx: float, ly: float) -> Tuple[float, float]:
        return (cx + lx * tx + ly * nx, cy + lx * ty + ly * ny)

    deck = [to_world(-hl, -half_width), to_world(hl, -half_width), to_world(hl, half_width), to_world(-hl, half_width)]
    par_top = [to_world(-hl, -half_width), to_world(hl, -half_width), to_world(hl, -half_width + 1.1), to_world(-hl, -half_width + 1.1)]
    par_bot = [to_world(-hl, half_width - 1.1), to_world(hl, half_width - 1.1), to_world(hl, half_width), to_world(-hl, half_width)]

    stone = (int(PALETTE_BRIDGE_STONE[0]), int(PALETTE_BRIDGE_STONE[1]), int(PALETTE_BRIDGE_STONE[2]), 245)
    parapet = (int(PALETTE_BRIDGE_PARAPET[0]), int(PALETTE_BRIDGE_PARAPET[1]), int(PALETTE_BRIDGE_PARAPET[2]), 245)
    ink = (int(PALETTE_INK[0]), int(PALETTE_INK[1]), int(PALETTE_INK[2]), 235)

    draw.polygon(deck, fill=stone)
    draw.polygon(par_top, fill=parapet)
    draw.polygon(par_bot, fill=parapet)
    draw.line(deck + [deck[0]], fill=ink, width=1)
    # Stone parapet lines & flared corner abutments
    draw.line([to_world(-hl, -half_width + 1.1), to_world(hl, -half_width + 1.1)], fill=ink, width=1)
    draw.line([to_world(-hl, half_width - 1.1), to_world(hl, half_width - 1.1)], fill=ink, width=1)
    for sx_s in (-1.0, 1.0):
        for sy_s in (-1.0, 1.0):
            p0 = to_world(sx_s * hl, sy_s * half_width)
            p1 = to_world(sx_s * (hl + 2.4), sy_s * (half_width + 2.0))
            draw.line([p0, p1], fill=ink, width=1)


def draw_miniature_settlement_silhouettes(
    draw: ImageDraw.ImageDraw,
    burgs: List[dict],
    sx: float,
    sy: float,
) -> None:
    """Tuck subtle miniature hand-inked castle/town silhouettes near capitals & major cities."""
    ink = (54, 38, 24, 195)
    wall_fill = (224, 212, 184, 210)
    roof_col = (146, 86, 62, 200)
    banner_col = (156, 52, 42, 210)

    # Capitals + top major cities (sorted by population, skipping cramped neighbors)
    candidates = [
        b for b in burgs
        if b.get("capital", 0) or str(b.get("group", "")).lower() == "capital"
        or (str(b.get("group", "")).lower() == "city" and float(b.get("population", 0.0)) >= 9.0)
    ]
    candidates.sort(key=lambda b: (1 if b.get("capital", 0) else 0, float(b.get("population", 0.0))), reverse=True)

    placed: List[Tuple[float, float]] = []
    for b in candidates[:65]:
        # Offset softly NE of seat point so map UI pin & parchment vignette complement each other
        cx = float(b["x"]) * sx + 9.0
        cy = float(b["y"]) * sy - 7.0
        if any((cx - px) ** 2 + (cy - py) ** 2 < 900.0 for px, py in placed):
            continue
        placed.append((cx, cy))
        is_cap = bool(b.get("capital", 0) or str(b.get("group", "")).lower() == "capital")

        if is_cap:
            # Miniature walled keep with 3 crenelated towers & tiny pennant
            draw.rectangle((cx - 7, cy - 3, cx + 7, cy + 3), fill=wall_fill, outline=ink, width=1)
            # Left & right flanking towers
            draw.rectangle((cx - 8, cy - 7, cx - 4, cy + 3), fill=wall_fill, outline=ink, width=1)
            draw.rectangle((cx + 4, cy - 7, cx + 8, cy + 3), fill=wall_fill, outline=ink, width=1)
            # Central tall keep
            draw.rectangle((cx - 3, cy - 10, cx + 3, cy + 3), fill=wall_fill, outline=ink, width=1)
            draw.polygon([(cx - 3.5, cy - 10), (cx, cy - 14), (cx + 3.5, cy - 10)], fill=roof_col, outline=ink)
            # Tiny pennant flag
            draw.line([(cx, cy - 14), (cx, cy - 18)], fill=ink, width=1)
            draw.polygon([(cx, cy - 18), (cx + 4.5, cy - 16.5), (cx, cy - 15)], fill=banner_col)
        else:
            # Miniature gabled town silhouette (2-3 rooftops + small spire)
            draw.rectangle((cx - 5, cy - 2, cx + 5, cy + 2), fill=wall_fill, outline=ink, width=1)
            draw.polygon([(cx - 5.5, cy - 2), (cx - 2.5, cy - 5.5), (cx + 0.5, cy - 2)], fill=roof_col, outline=ink)
            draw.polygon([(cx - 0.5, cy - 2), (cx + 2.5, cy - 5), (cx + 5.5, cy - 2)], fill=roof_col, outline=ink)
            draw.line([(cx - 2.5, cy - 5.5), (cx - 2.5, cy - 8.5)], fill=ink, width=1)


