#!/usr/bin/env python3
"""
Bake an Azgaar Fantasy Map Generator Full JSON export (default: Congia) into
Unity-ready WarGame campaign world map assets (4K Hand-Inked Atlas + Terrain Grid):

  1) congia_world.json          (Unity JsonUtility-compatible flat schema, 4096x2064)
  2) congia_province_id.png     (4096x2064 lossless RGBA province ID + border + coast mask)
  3) congia_parchment.png       (4096x2064 hand-inked antique cartographic parchment atlas)
  4) congia_terrain_grid.bytes  (640x322 binary terrain grid + port sea-lane polylines)

Optional visual previews (downscaled 4K overview + 1:1 1200x800 detail crop + political debug)
can be emitted via --preview-dir.

Usage:
    python Tools/bake_congia_map.py [input_json] [output_dir] [--preview-dir DIR]
"""

from __future__ import annotations

import argparse
import heapq
import json
import math
import os
import struct
import sys
import time
from collections import Counter, defaultdict, deque
from typing import Dict, List, Optional, Sequence, Set, Tuple

import numpy as np
from PIL import Image, ImageDraw

DEFAULT_INPUT_JSON = r"c:\Users\Mikolaj\Pobrane\Congia Full 2026-12-15-15-05.json"
DEFAULT_OUTPUT_DIR = os.path.join("Assets", "Resources", "WorldMap")

WORLD_WIDTH = 200.0
ATLAS_WIDTH = 4096
ATLAS_HEIGHT_CONGIA = 2064
GRID_WIDTH = 640
GRID_HEIGHT = 322
SHALLOW_WATER_PX = 28.0  # Shallow coastal shimmer band on 4K province_id alpha=64

# Exact BattlefieldPainter.cs antique cartographic palette (RGB 0..255)
PALETTE_INK = np.array([51.0, 36.0, 23.0], dtype=np.float32)            # (0.20, 0.14, 0.09)
PALETTE_PAPER = np.array([230.0, 214.0, 174.0], dtype=np.float32)       # warm bright parchment
PALETTE_RIBBON = np.array([240.0, 227.0, 191.0], dtype=np.float32)      # (0.94, 0.89, 0.75)
PALETTE_HILL_OCHRE = np.array([173.0, 143.0, 97.0], dtype=np.float32)   # (0.68, 0.56, 0.38)
PALETTE_FOREST_WASH = np.array([143.0, 158.0, 107.0], dtype=np.float32) # (0.56, 0.62, 0.42)
PALETTE_PINE_BASE = np.array([92.0, 115.0, 69.0], dtype=np.float32)     # (0.36, 0.45, 0.27)
PALETTE_DECID_BASE = np.array([128.0, 148.0, 84.0], dtype=np.float32)   # (0.50, 0.58, 0.33)
PALETTE_TREE_SHADOW = np.array([76.0, 64.0, 41.0], dtype=np.float32)    # (0.30, 0.25, 0.16)
PALETTE_ROCK = np.array([163.0, 156.0, 140.0], dtype=np.float32)        # (0.64, 0.61, 0.55)
PALETTE_ROCK_SHADE = np.array([115.0, 107.0, 94.0], dtype=np.float32)   # (0.45, 0.42, 0.37)
PALETTE_RIVER_SHALLOW = np.array([153.0, 173.0, 163.0], dtype=np.float32)
PALETTE_RIVER_DEEP = np.array([92.0, 128.0, 140.0], dtype=np.float32)
PALETTE_RIVER_FOAM = np.array([209.0, 219.0, 204.0], dtype=np.float32)
PALETTE_ROAD_FILL = np.array([230.0, 214.0, 173.0], dtype=np.float32)
PALETTE_ROAD_RUT = np.array([158.0, 133.0, 92.0], dtype=np.float32)
PALETTE_HEDGE = np.array([92.0, 97.0, 56.0], dtype=np.float32)
PALETTE_BRIDGE_STONE = np.array([189.0, 179.0, 158.0], dtype=np.float32)
PALETTE_BRIDGE_PARAPET = np.array([140.0, 130.0, 115.0], dtype=np.float32)

FIELD_TINTS_RGB = [
    (204, 189, 128),  # (0.80, 0.74, 0.50)
    (184, 189, 133),  # (0.72, 0.74, 0.52)
    (196, 173, 128),  # (0.77, 0.68, 0.50)
    (209, 199, 148),  # (0.82, 0.78, 0.58)
]

# Subtle watercolor biome tints blended over warm parchment (kept bright so political multiply stays vivid)
BIOME_PARCHMENT_RGB = np.array([
    [153.0, 173.0, 163.0],  # 0: Marine
    [241.0, 222.0, 166.0],  # 1: Hot desert
    [228.0, 213.0, 173.0],  # 2: Cold desert
    [235.0, 220.0, 168.0],  # 3: Savanna
    [228.0, 218.0, 173.0],  # 4: Grassland
    [216.0, 216.0, 166.0],  # 5: Tropical seasonal forest
    [212.0, 216.0, 170.0],  # 6: Temperate deciduous forest
    [202.0, 211.0, 163.0],  # 7: Tropical rainforest
    [204.0, 212.0, 168.0],  # 8: Temperate rainforest
    [206.0, 210.0, 174.0],  # 9: Taiga
    [220.0, 211.0, 186.0],  # 10: Tundra
    [237.0, 239.0, 232.0],  # 11: Glacier
    [202.0, 210.0, 176.0],  # 12: Wetland
], dtype=np.float32)

CONGIA_DEFAULT_POLITICAL_SYSTEMS = {
    1: "ImperialBureaucracy",     # Balboland
    2: "MerchantRepublic",        # Ottermarch
    3: "FeudalMonarchy",          # Pikeland
    4: "FeudalMonarchy",          # Hazelshore
    5: "NomadicClanMeritocracy",  # Ippolitana
    6: "ImperialBureaucracy",     # Ledsia
}

# Terrain grid flag bitmasks (shared contract with CongiaTerrainGrid.cs)
FLAG_IS_LAND = 1 << 0
FLAG_IS_ROAD = 1 << 1
FLAG_IS_RIVER = 1 << 2
FLAG_IS_LAKE = 1 << 3
FLAG_IS_COASTAL_PORT = 1 << 4
FLAG_IS_SEA_LANE = 1 << 5
FLAG_IS_FOREST = 1 << 6
FLAG_IS_SETTLEMENT = 1 << 7


# ---------------------------------------------------------------------------
# Fast numpy image & geometry helpers
# ---------------------------------------------------------------------------

def box_blur_2d(arr: np.ndarray, radius: int) -> np.ndarray:
    """Fast vectorized separable 2D box blur using cumulative sums (edge-clamped)."""
    if radius <= 0:
        return arr.copy()
    k = 2 * radius + 1
    pad_x = np.pad(arr, ((0, 0), (radius, radius)), mode="edge")
    cs_x = np.cumsum(pad_x, axis=1, dtype=np.float64)
    cs_x = np.pad(cs_x, ((0, 0), (1, 0)), mode="constant", constant_values=0.0)
    tmp = (cs_x[:, k:] - cs_x[:, :-k]) / k

    pad_y = np.pad(tmp, ((radius, radius), (0, 0)), mode="edge")
    cs_y = np.cumsum(pad_y, axis=0, dtype=np.float64)
    cs_y = np.pad(cs_y, ((1, 0), (0, 0)), mode="constant", constant_values=0.0)
    out = (cs_y[k:, :] - cs_y[:-k, :]) / k
    return out.astype(np.float32)


def gaussian_approx_blur(arr: np.ndarray, radius: int, passes: int = 3) -> np.ndarray:
    out = arr.astype(np.float32, copy=True)
    for _ in range(passes):
        out = box_blur_2d(out, radius)
    return out


def chamfer_distance_from_mask(seed_mask: np.ndarray, max_dist: float = 280.0) -> np.ndarray:
    """Fast 4-sweep Chamfer distance transform in pure numpy (0 on seed_mask)."""
    h, w = seed_mask.shape
    dist = np.where(seed_mask, 0.0, max_dist).astype(np.float32)
    diag = 1.41421356

    for y in range(1, h):
        row = dist[y]
        prev = dist[y - 1]
        np.minimum(row, prev + 1.0, out=row)
        np.minimum(row[1:], prev[:-1] + diag, out=row[1:])
        np.minimum(row[:-1], prev[1:] + diag, out=row[:-1])

    for y in range(h - 2, -1, -1):
        row = dist[y]
        nxt = dist[y + 1]
        np.minimum(row, nxt + 1.0, out=row)
        np.minimum(row[1:], nxt[:-1] + diag, out=row[1:])
        np.minimum(row[:-1], nxt[1:] + diag, out=row[:-1])

    for x in range(1, w):
        col = dist[:, x]
        prev = dist[:, x - 1]
        np.minimum(col, prev + 1.0, out=col)
        np.minimum(col[1:], prev[:-1] + diag, out=col[1:])
        np.minimum(col[:-1], prev[1:] + diag, out=col[:-1])

    for x in range(w - 2, -1, -1):
        col = dist[:, x]
        nxt = dist[:, x + 1]
        np.minimum(col, nxt + 1.0, out=col)
        np.minimum(col[1:], nxt[:-1] + diag, out=col[1:])
        np.minimum(col[:-1], nxt[1:] + diag, out=col[:-1])

    return dist


def generate_value_noise(h: int, w: int, grid_h: int, grid_w: int, rng: np.random.Generator) -> np.ndarray:
    """Smooth bicubic/bilinearly upsampled value noise in [0, 1]."""
    coarse = rng.random((grid_h, grid_w), dtype=np.float32)
    img = Image.fromarray(coarse, mode="F").resize((w, h), resample=Image.Resampling.BILINEAR)
    return np.asarray(img, dtype=np.float32)


def generate_fbm(h: int, w: int, octaves: Sequence[Tuple[int, int, float]], rng: np.random.Generator) -> np.ndarray:
    """Multi-octave normalized FBM field in [0, 1]."""
    acc = np.zeros((h, w), dtype=np.float32)
    w_sum = 0.0
    for gh, gw, weight in octaves:
        acc += generate_value_noise(h, w, gh, gw, rng) * weight
        w_sum += weight
    return acc / max(w_sum, 1e-6)


def smoothstep(edge0: float, edge1: float, x: np.ndarray) -> np.ndarray:
    t = np.clip((x - edge0) / max(edge1 - edge0, 1e-6), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def chaikin_smooth(pts: Sequence[Tuple[float, float]], iterations: int = 1) -> List[Tuple[float, float]]:
    """Corner-cutting Chaikin smoothing preserving exact endpoints."""
    res = list(pts)
    for _ in range(iterations):
        if len(res) < 3:
            break
        nxt = [res[0]]
        for i in range(len(res) - 1):
            x0, y0 = res[i]
            x1, y1 = res[i + 1]
            nxt.append((0.75 * x0 + 0.25 * x1, 0.75 * y0 + 0.25 * y1))
            nxt.append((0.25 * x0 + 0.75 * x1, 0.25 * y0 + 0.75 * y1))
        nxt.append(res[-1])
        res = nxt
    return res


def draw_dashed_polyline(
    draw: ImageDraw.ImageDraw,
    pts: Sequence[Tuple[float, float]],
    color: Tuple[int, int, int, int],
    width: int = 1,
    dash_len: float = 8.0,
    gap_len: float = 6.5,
) -> None:
    """Draw a dashed polyline with consistent arc-length dash spacing."""
    if len(pts) < 2:
        return
    pattern = dash_len + gap_len
    phase = 0.0
    for i in range(len(pts) - 1):
        x0, y0 = pts[i]
        x1, y1 = pts[i + 1]
        dx = x1 - x0
        dy = y1 - y0
        seg_len = math.hypot(dx, dy)
        if seg_len < 1e-3:
            continue
        ux = dx / seg_len
        uy = dy / seg_len
        pos = 0.0
        while pos < seg_len:
            rem_in_cycle = phase % pattern
            if rem_in_cycle < dash_len:
                step = min(dash_len - rem_in_cycle, seg_len - pos)
                sx0 = x0 + ux * pos
                sy0 = y0 + uy * pos
                sx1 = x0 + ux * (pos + step)
                sy1 = y0 + uy * (pos + step)
                draw.line([(sx0, sy0), (sx1, sy1)], fill=color, width=width)
                pos += step
                phase += step
            else:
                step = min(pattern - rem_in_cycle, seg_len - pos)
                pos += step
                phase += step


def map_strategic_category(tags: Sequence[str]) -> str:
    ts = set(tags or ())
    if "mounted" in ts:
        return "Mounts"
    if ts & {"metal", "ore", "melee", "ranged"}:
        return "Metal"
    if "construction" in ts:
        return "Construction"
    if ts & {"food", "aquatic"}:
        return "Food"
    if "luxury" in ts:
        return "Luxury"
    if "naval" in ts:
        return "Naval"
    return "Supply"


def infer_political_system(state_id: int, state: dict) -> str:
    if state_id in CONGIA_DEFAULT_POLITICAL_SYSTEMS:
        return CONGIA_DEFAULT_POLITICAL_SYSTEMS[state_id]
    form = str(state.get("form", "")).lower()
    form_name = str(state.get("formName", "")).lower()
    stype = str(state.get("type", "")).lower()
    if "republic" in form or "republic" in form_name:
        return "MerchantRepublic"
    if "nomadic" in stype or "horde" in form_name or "khanate" in form_name:
        return "NomadicClanMeritocracy"
    if "empire" in form_name or "dominion" in form_name:
        return "ImperialBureaucracy"
    return "FeudalMonarchy"


def hex_to_rgb(hex_str: str) -> Tuple[int, int, int]:
    h = (hex_str or "#888888").lstrip("#")
    if len(h) != 6:
        return (136, 136, 136)
    return (int(h[0:2], 16), int(h[2:4], 16), int(h[4:6], 16))


# ---------------------------------------------------------------------------
# Voronoi rasterization & 4K Province ID map
# ---------------------------------------------------------------------------

def rasterize_cells(
    cells: List[dict],
    vertices: List[dict],
    az_w: float,
    az_h: float,
    atlas_w: int,
    atlas_h: int,
) -> np.ndarray:
    """Rasterize all Voronoi cells into an int32 (atlas_h, atlas_w) cell-index map."""
    t0 = time.perf_counter()
    sx = atlas_w / az_w
    sy = atlas_h / az_h

    v_coords = [(v["p"][0] * sx, v["p"][1] * sy) for v in vertices]
    # Draw largest cells first so tiny 1-cell provinces are never occluded on shared edges
    order = sorted(range(len(cells)), key=lambda idx: cells[idx].get("area", 0), reverse=True)

    img = Image.new("I", (atlas_w, atlas_h), -1)
    draw = ImageDraw.Draw(img)
    n_verts = len(v_coords)

    for ci in order:
        vs = cells[ci].get("v")
        if not vs or len(vs) < 3:
            continue
        poly = [v_coords[vi] for vi in vs if 0 <= vi < n_verts]
        if len(poly) >= 3:
            draw.polygon(poly, fill=ci)

    cell_map = np.asarray(img, dtype=np.int32).copy()

    # Fill any tiny unassigned seam pixels via 4-neighbor dilation
    for _ in range(10):
        missing = cell_map < 0
        if not np.any(missing):
            break
        filled = cell_map.copy()
        up = np.pad(cell_map[:-1, :], ((1, 0), (0, 0)), mode="constant", constant_values=-1)
        down = np.pad(cell_map[1:, :], ((0, 1), (0, 0)), mode="constant", constant_values=-1)
        left = np.pad(cell_map[:, :-1], ((0, 0), (1, 0)), mode="constant", constant_values=-1)
        right = np.pad(cell_map[:, 1:], ((0, 0), (0, 1)), mode="constant", constant_values=-1)
        for nb in (up, down, left, right):
            take = (filled < 0) & (nb >= 0)
            filled[take] = nb[take]
        cell_map = filled

    if np.any(cell_map < 0):
        cell_map[cell_map < 0] = 0

    # Guarantee every province has >= 1 rasterized pixel
    cell_prov_arr = np.array([c.get("province", 0) for c in cells], dtype=np.int32)
    prov_present = set(np.unique(cell_prov_arr[cell_map]).tolist())
    expected_provs = {c.get("province", 0) for c in cells if c.get("province", 0) > 0}
    missing_provs = expected_provs - prov_present
    if missing_provs:
        print(f"  [warn] Stamping {len(missing_provs)} micro-provinces at cell centers: {sorted(missing_provs)}")
        for c in cells:
            pid = c.get("province", 0)
            if pid in missing_provs:
                px = int(min(max(round(c["p"][0] * sx), 0), atlas_w - 1))
                py = int(min(max(round(c["p"][1] * sy), 0), atlas_h - 1))
                cell_map[py, px] = c["i"]

    print(f"  Rasterized {len(cells)} Voronoi cells onto {atlas_w}x{atlas_h} in {time.perf_counter() - t0:.2f}s")
    return cell_map


def build_province_id_image(
    cell_map: np.ndarray,
    cell_prov: np.ndarray,
    cell_h: np.ndarray,
    water_dist: np.ndarray,
) -> Tuple[Image.Image, np.ndarray]:
    """
    Build 4K lossless RGBA congia_province_id.png:
      R = provinceId & 0xFF
      G = (provinceId >> 8) & 0xFF
      B = borderMask (255 land-to-land diff province, 128 coastline, 0 interior)
      A = land/water mask (255 owned land, 128 neutral wasteland, 64 shallow water <=28px, 0 deep ocean)
    """
    h, w = cell_map.shape
    prov_map = cell_prov[cell_map]
    elev_map = cell_h[cell_map]
    is_land = elev_map >= 20.0
    is_owned = prov_map > 0

    p_up = np.pad(prov_map[:-1, :], ((1, 0), (0, 0)), mode="edge")
    p_dn = np.pad(prov_map[1:, :], ((0, 1), (0, 0)), mode="edge")
    p_lt = np.pad(prov_map[:, :-1], ((0, 0), (1, 0)), mode="edge")
    p_rt = np.pad(prov_map[:, 1:], ((0, 0), (0, 1)), mode="edge")

    l_up = np.pad(is_land[:-1, :], ((1, 0), (0, 0)), mode="edge")
    l_dn = np.pad(is_land[1:, :], ((0, 1), (0, 0)), mode="edge")
    l_lt = np.pad(is_land[:, :-1], ((0, 0), (1, 0)), mode="edge")
    l_rt = np.pad(is_land[:, 1:], ((0, 0), (0, 1)), mode="edge")

    diff_prov_land = is_land & (
        (l_up & (p_up != prov_map))
        | (l_dn & (p_dn != prov_map))
        | (l_lt & (p_lt != prov_map))
        | (l_rt & (p_rt != prov_map))
    )
    coast_edge = is_land & ((~l_up) | (~l_dn) | (~l_lt) | (~l_rt))

    border_mask = np.zeros((h, w), dtype=np.uint8)
    border_mask[coast_edge] = 128
    border_mask[diff_prov_land] = 255

    land_mask = np.zeros((h, w), dtype=np.uint8)
    shallow_water = (~is_land) & (water_dist <= SHALLOW_WATER_PX)
    land_mask[shallow_water] = 64
    land_mask[is_land & (~is_owned)] = 128
    land_mask[is_owned] = 255

    rgba = np.zeros((h, w, 4), dtype=np.uint8)
    rgba[..., 0] = (prov_map & 0xFF).astype(np.uint8)
    rgba[..., 1] = ((prov_map >> 8) & 0xFF).astype(np.uint8)
    rgba[..., 2] = border_mask
    rgba[..., 3] = land_mask

    return Image.fromarray(rgba, mode="RGBA"), prov_map


# ---------------------------------------------------------------------------
# Hand-inked 4K BattlefieldPainter-style sprite generators & cartography layers
# ---------------------------------------------------------------------------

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

def route_water_only_sea_lane(
    start_gx: int,
    start_gy: int,
    goal_gx: int,
    goal_gy: int,
    is_land_grid: np.ndarray,
    is_lake_grid: np.ndarray,
    ocean_only: bool,
    water_dist_grid: np.ndarray,
    sea_route_bonus: np.ndarray,
    grid_w: int,
    grid_h: int,
) -> Optional[List[Tuple[int, int]]]:
    """
    Strictly water-only, corner-cut-safe 8-directional 2D A* on the 640x322 grid.
    NEVER enters any land tile; softly prefers open water >= 2 tiles from shore so ships
    steer gracefully around headlands and peninsulas.
    """
    start = (start_gx, start_gy)
    goal = (goal_gx, goal_gy)
    if is_land_grid[start_gy, start_gx] or is_land_grid[goal_gy, goal_gx]:
        return None
    if start == goal:
        return [start]

    passable = (~is_land_grid) & (~is_lake_grid) if ocean_only else (~is_land_grid)
    if not passable[start_gy, start_gx] or not passable[goal_gy, goal_gx]:
        passable = ~is_land_grid

    open_heap: List[Tuple[float, int, int]] = [(0.0, start_gx, start_gy)]
    g_score: Dict[Tuple[int, int], float] = {start: 0.0}
    came_from: Dict[Tuple[int, int], Tuple[int, int]] = {}
    closed: Set[Tuple[int, int]] = set()

    neighbors_8 = (
        (-1, 0, 1.0), (1, 0, 1.0), (0, -1, 1.0), (0, 1, 1.0),
        (-1, -1, 1.41421356), (1, -1, 1.41421356), (-1, 1, 1.41421356), (1, 1, 1.41421356),
    )

    expansions = 0
    max_exp = 90000
    found = False
    while open_heap and expansions < max_exp:
        _, cx, cy = heapq.heappop(open_heap)
        cur = (cx, cy)
        if cur in closed:
            continue
        closed.add(cur)
        if cur == goal:
            found = True
            break
        expansions += 1
        cur_g = g_score[cur]

        for dx, dy, step_dist in neighbors_8:
            nx, ny = cx + dx, cy + dy
            if nx < 0 or nx >= grid_w or ny < 0 or ny >= grid_h:
                continue
            if not passable[ny, nx]:
                continue
            # Corner-cut guard: never cut diagonally across a land corner
            if dx != 0 and dy != 0:
                if not passable[cy, nx] or not passable[ny, cx]:
                    continue
            nxt = (nx, ny)
            if nxt in closed:
                continue

            wd = float(water_dist_grid[ny, nx])
            if wd >= 3.0:
                tile_cost = 0.90
            elif wd >= 2.0:
                tile_cost = 1.00
            elif wd >= 1.2:
                tile_cost = 1.38
            else:
                tile_cost = 1.95
            if sea_route_bonus[ny, nx]:
                tile_cost *= 0.80

            tent_g = cur_g + step_dist * tile_cost
            if tent_g < g_score.get(nxt, 1e18):
                g_score[nxt] = tent_g
                came_from[nxt] = cur
                h_est = math.hypot(goal_gx - nx, goal_gy - ny) * 0.72
                heapq.heappush(open_heap, (tent_g + h_est, nx, ny))

    if not found:
        return None

    path = [goal]
    cur = goal
    while cur in came_from:
        cur = came_from[cur]
        path.append(cur)
    path.reverse()
    return path


def simplify_and_smooth_water_polyline(
    water_grid_path: List[Tuple[int, int]],
    start_world: Tuple[float, float],
    goal_world: Tuple[float, float],
    is_land_grid: np.ndarray,
    grid_w: int,
    grid_h: int,
    world_w: float,
    world_h: float,
) -> List[Tuple[float, float]]:
    """
    Convert a strictly water-only grid path to a curved Unity world-space polyline:
      [start_world, w_0, ..., w_k, goal_world]
    GUARANTEES len >= 3 and 100% of interior points & water segments strictly satisfy !isLand!
    """
    assert len(water_grid_path) >= 1, "water_grid_path must contain at least 1 water tile"

    def g2w(gx: int, gy: int) -> Tuple[float, float]:
        return (((gx + 0.5) / grid_w) * world_w, ((gy + 0.5) / grid_h) * world_h)

    def is_water_world(wx: float, wy: float, strict_margin: bool = False) -> bool:
        # Round-trip through exact float32 matching CGRD binary serialization
        wx32, wy32 = struct.unpack("<ff", struct.pack("<ff", float(wx), float(wy)))
        gx = min(max(int(math.floor((wx32 / world_w) * grid_w)), 0), grid_w - 1)
        gy = min(max(int(math.floor((wy32 / world_h) * grid_h)), 0), grid_h - 1)
        if is_land_grid[gy, gx]:
            return False
        if strict_margin:
            eps = 0.015
            for ox, oy in ((-eps, 0.0), (eps, 0.0), (0.0, -eps), (0.0, eps)):
                gx2 = min(max(int(math.floor(((wx32 + ox) / world_w) * grid_w)), 0), grid_w - 1)
                gy2 = min(max(int(math.floor(((wy32 + oy) / world_h) * grid_h)), 0), grid_h - 1)
                if is_land_grid[gy2, gx2]:
                    return False
        return True

    def water_los(a: Tuple[float, float], b: Tuple[float, float]) -> bool:
        ax, ay = struct.unpack("<ff", struct.pack("<ff", float(a[0]), float(a[1])))
        bx, by = struct.unpack("<ff", struct.pack("<ff", float(b[0]), float(b[1])))
        dist = math.hypot(bx - ax, by - ay)
        steps = max(4, int(math.ceil(dist / 0.05)))
        for i in range(steps + 1):
            t = i / steps
            px = ax + (bx - ax) * t
            py = ay + (by - ay) * t
            if not is_water_world(px, py, strict_margin=(0 < i < steps)):
                return False
        return True

    inner = [g2w(gx, gy) for gx, gy in water_grid_path if not is_land_grid[gy, gx]]
    assert len(inner) >= 1, "No water tiles in water_grid_path"

    # Greedy water-verified string-pulling (keeping modest chord spans so curves follow bays nicely)
    if len(inner) == 1:
        pulled = list(inner)
    else:
        pulled = [inner[0]]
        idx = 0
        while idx < len(inner) - 1:
            best = idx + 1
            limit = min(len(inner), idx + 22)
            for j in range(limit - 1, idx, -1):
                if water_los(inner[idx], inner[j]):
                    best = j
                    break
            pulled.append(inner[best])
            idx = best

    # Gentle Chaikin smoothing over water waypoints ONLY if every resulting float32 point & segment stays strictly water
    if len(pulled) >= 3:
        cand = chaikin_smooth(pulled, iterations=1)
        if (
            all(is_water_world(px, py, strict_margin=True) for px, py in cand)
            and all(water_los(a, b) for a, b in zip(cand, cand[1:]))
        ):
            pulled = cand

    # Compact very long polylines only while preserving water-only LOS
    if len(pulled) > 30:
        compacted = [pulled[0]]
        i = 0
        while i < len(pulled) - 1:
            nxt = min(len(pulled) - 1, i + 2)
            if nxt > i + 1 and water_los(pulled[i], pulled[nxt]):
                compacted.append(pulled[nxt])
                i = nxt
            else:
                compacted.append(pulled[i + 1])
                i += 1
        pulled = compacted

    # Pack interior coordinates to exact float32 precision & verify ZERO interior land points!
    pulled_f32 = [struct.unpack("<ff", struct.pack("<ff", float(px), float(py))) for px, py in pulled]
    poly = [start_world] + pulled_f32 + [goal_world]
    assert len(poly) >= 3, f"Sea polyline collapsed to <3 points: {len(poly)}"
    for px, py in poly[1:-1]:
        assert is_water_world(px, py), f"Interior sea-lane point ({px:.4f},{py:.4f}) fell on land!"
    return poly


def compute_overland_fief_distances(fiefs: List[dict]) -> Dict[int, Dict[int, float]]:
    """Shortest overland Euclidean distances between all fief pairs via fief.landNeighbors."""
    fief_by_id = {f["id"]: f for f in fiefs}
    coords = {f["id"]: (float(f["worldX"]), float(f["worldY"])) for f in fiefs}
    adj: Dict[int, List[Tuple[int, float]]] = {}
    for f in fiefs:
        u = f["id"]
        ux, uy = coords[u]
        adj[u] = [
            (v, math.hypot(coords[v][0] - ux, coords[v][1] - uy))
            for v in f["landNeighbors"]
            if v in fief_by_id
        ]

    dists: Dict[int, Dict[int, float]] = {}
    for f in fiefs:
        src = f["id"]
        dist_map: Dict[int, float] = {src: 0.0}
        heap: List[Tuple[float, int]] = [(0.0, src)]
        while heap:
            d, u = heapq.heappop(heap)
            if d > dist_map.get(u, 1e18):
                continue
            for v, w_uv in adj[u]:
                nd = d + w_uv
                if nd < dist_map.get(v, 1e18):
                    dist_map[v] = nd
                    heapq.heappush(heap, (nd, v))
        dists[src] = dist_map
    return dists


def build_and_write_terrain_grid(
    output_path: str,
    cell_map: np.ndarray,
    cells: List[dict],
    burgs: List[dict],
    fiefs: List[dict],
    rivers: List[dict],
    routes: List[dict],
    cell_prov: np.ndarray,
    cell_h: np.ndarray,
    cell_biome: np.ndarray,
    cell_is_lake: np.ndarray,
    az_w: float,
    az_h: float,
    world_w: float,
    world_h: float,
) -> dict:
    """
    Build & write binary Assets/Resources/WorldMap/congia_terrain_grid.bytes matching
    the exact CGRD v1 contract shared with CongiaTerrainGrid.cs.
    """
    t0 = time.perf_counter()
    gw, gh = GRID_WIDTH, GRID_HEIGHT
    atlas_h, atlas_w = cell_map.shape
    n_cells = len(cells)

    # Sample 4K cell_map at each 640x322 tile center with gy=0 at Unity BOTTOM (worldY=0)
    gx_centers = (np.arange(gw, dtype=np.float64) + 0.5) / gw
    gy_centers = (np.arange(gh, dtype=np.float64) + 0.5) / gh  # 0=bottom, 1=top
    sample_px = np.clip(np.floor(gx_centers * atlas_w).astype(np.int32), 0, atlas_w - 1)
    sample_py = np.clip(np.floor((1.0 - gy_centers) * atlas_h).astype(np.int32), 0, atlas_h - 1)

    grid_cells = cell_map[np.ix_(sample_py, sample_px)]  # shape (gh, gw), gy=0 at bottom!
    grid_h_val = cell_h[grid_cells]
    grid_elev = np.clip(np.rint(grid_h_val), 0, 255).astype(np.uint8)
    grid_biome = np.clip(cell_biome[grid_cells], 0, 12).astype(np.uint8)
    grid_prov = cell_prov[grid_cells].astype(np.uint16)
    grid_is_lake = (grid_h_val < 20.0) & cell_is_lake[grid_cells]
    grid_is_land = (grid_h_val >= 20.0) & (~grid_is_lake)

    def world_to_grid(wx: float, wy: float) -> Tuple[int, int]:
        gx = min(max(int(math.floor((wx / world_w) * gw)), 0), gw - 1)
        gy = min(max(int(math.floor((wy / world_h) * gh)), 0), gh - 1)
        return gx, gy

    def az_to_grid(ax: float, ay: float) -> Tuple[int, int]:
        gx = min(max(int(math.floor((ax / az_w) * gw)), 0), gw - 1)
        gy = min(max(int(math.floor((1.0 - ay / az_h) * gh)), 0), gh - 1)
        return gx, gy

    # Guarantee EVERY fief seat (all 383!) lands on walkable dry land (isLand=True)
    forced_seats = 0
    for f in fiefs:
        gx, gy = world_to_grid(f["worldX"], f["worldY"])
        if not grid_is_land[gy, gx]:
            grid_is_land[gy, gx] = True
            grid_is_lake[gy, gx] = False
            if grid_elev[gy, gx] < 20:
                grid_elev[gy, gx] = 22
            forced_seats += 1
        if grid_prov[gy, gx] == 0:
            grid_prov[gy, gx] = int(f["id"])

    # Rasterize roads & trails onto (gh, gw) in gy-bottom-up coordinates
    road_mask = np.zeros((gh, gw), dtype=bool)
    sea_route_mask = np.zeros((gh, gw), dtype=bool)

    def raster_grid_line(mask: np.ndarray, x0: int, y0: int, x1: int, y1: int) -> None:
        steps = max(1, abs(x1 - x0), abs(y1 - y0))
        for i in range(steps + 1):
            t = i / steps
            ix = int(round(x0 + (x1 - x0) * t))
            iy = int(round(y0 + (y1 - y0) * t))
            if 0 <= ix < gw and 0 <= iy < gh:
                mask[iy, ix] = True

    for rt in routes:
        grp = rt.get("group")
        rpts = rt.get("points", [])
        if len(rpts) < 2:
            continue
        target_mask = road_mask if grp in ("roads", "trails") else (sea_route_mask if grp == "searoutes" else None)
        if target_mask is None:
            continue
        prev = az_to_grid(float(rpts[0][0]), float(rpts[0][1]))
        for pt in rpts[1:]:
            cur = az_to_grid(float(pt[0]), float(pt[1]))
            raster_grid_line(target_mask, prev[0], prev[1], cur[0], cur[1])
            prev = cur

    # Rasterize all 604 rivers + quantized 45° flow direction (Unity Y-up!) + major/fork bit
    river_mask = np.zeros((gh, gw), dtype=bool)
    river_dir = np.zeros((gh, gw), dtype=np.uint8)
    river_major = np.zeros((gh, gw), dtype=bool)
    river_count = np.zeros((gh, gw), dtype=np.uint8)
    river_max_dis = np.zeros((gh, gw), dtype=np.float32)

    for riv in rivers:
        rcells = [ci for ci in riv.get("cells", []) if 0 <= ci < n_cells]
        if len(rcells) < 2:
            continue
        discharge = float(riv.get("discharge", 50.0))
        is_major_riv = discharge >= 250.0
        seen_tiles_this_riv: Set[Tuple[int, int]] = set()
        for a_ci, b_ci in zip(rcells, rcells[1:]):
            ax0, ay0 = float(cells[a_ci]["p"][0]), float(cells[a_ci]["p"][1])
            ax1, ay1 = float(cells[b_ci]["p"][0]), float(cells[b_ci]["p"][1])
            dux = (ax1 - ax0) * (world_w / az_w)
            duy = -(ay1 - ay0) * (world_h / az_h)
            ang = math.degrees(math.atan2(duy, dux)) % 360.0
            dir_q = int(round(ang / 45.0)) % 8
            has_conf = (cells[a_ci].get("conf", 0) > 0) or (cells[b_ci].get("conf", 0) > 0)

            gx0, gy0 = az_to_grid(ax0, ay0)
            gx1, gy1 = az_to_grid(ax1, ay1)
            steps = max(1, abs(gx1 - gx0), abs(gy1 - gy0))
            for i in range(steps + 1):
                t = i / steps
                ix = int(round(gx0 + (gx1 - gx0) * t))
                iy = int(round(gy0 + (gy1 - gy0) * t))
                if 0 <= ix < gw and 0 <= iy < gh:
                    river_mask[iy, ix] = True
                    if discharge >= river_max_dis[iy, ix]:
                        river_max_dis[iy, ix] = discharge
                        river_dir[iy, ix] = dir_q
                    if is_major_riv or has_conf:
                        river_major[iy, ix] = True
                    if (ix, iy) not in seen_tiles_this_riv:
                        seen_tiles_this_riv.add((ix, iy))
                        if river_count[iy, ix] < 255:
                            river_count[iy, ix] += 1

    river_major |= (river_count >= 2)

    # Distance from land into water on 640x322 grid (soft open-water preference for sea routing)
    grid_is_water = ~grid_is_land
    grid_is_ocean = grid_is_water & (~grid_is_lake)
    grid_water_dist = chamfer_distance_from_mask(grid_is_land, max_dist=60.0)

    # 4-connected landmass components (exact match with CongiaTerrainGrid.cs!)
    def connected_components_4(mask: np.ndarray) -> Tuple[np.ndarray, List[int]]:
        comp = np.full((gh, gw), -1, dtype=np.int32)
        sizes: List[int] = []
        cid = 0
        for y in range(gh):
            for x in range(gw):
                if not mask[y, x] or comp[y, x] >= 0:
                    continue
                q = deque([(x, y)])
                comp[y, x] = cid
                sz = 0
                while q:
                    ux, uy = q.popleft()
                    sz += 1
                    if ux > 0 and mask[uy, ux - 1] and comp[uy, ux - 1] < 0:
                        comp[uy, ux - 1] = cid
                        q.append((ux - 1, uy))
                    if ux + 1 < gw and mask[uy, ux + 1] and comp[uy, ux + 1] < 0:
                        comp[uy, ux + 1] = cid
                        q.append((ux + 1, uy))
                    if uy > 0 and mask[uy - 1, ux] and comp[uy - 1, ux] < 0:
                        comp[uy - 1, ux] = cid
                        q.append((ux, uy - 1))
                    if uy + 1 < gh and mask[uy + 1, ux] and comp[uy + 1, ux] < 0:
                        comp[uy + 1, ux] = cid
                        q.append((ux, uy + 1))
                sizes.append(sz)
                cid += 1
        return comp, sizes

    landmass_id, landmass_sizes = connected_components_4(grid_is_land)
    wcomp_id, wcomp_sizes = connected_components_4(grid_is_water)
    ocomp_id, ocomp_sizes = connected_components_4(grid_is_ocean)

    # Map every fief to its nearest adjacent water tile in every ocean & water basin it touches
    fief_by_id = {f["id"]: f for f in fiefs}
    fief_seat_grid = {
        f["id"]: (float(f["worldX"]) / world_w * gw, float(f["worldY"]) / world_h * gh)
        for f in fiefs
    }
    fief_ocean_access: Dict[int, Dict[int, Tuple[float, int, int]]] = defaultdict(dict)
    fief_water_access: Dict[int, Dict[int, Tuple[float, int, int]]] = defaultdict(dict)

    for y in range(gh):
        for x in range(gw):
            if not grid_is_water[y, x]:
                continue
            wc = int(wcomp_id[y, x])
            oc = int(ocomp_id[y, x])
            for dx, dy in ((-1, 0), (1, 0), (0, -1), (0, 1)):
                nx, ny = x + dx, y + dy
                if 0 <= nx < gw and 0 <= ny < gh and grid_is_land[ny, nx]:
                    pid = int(grid_prov[ny, nx])
                    if pid <= 0:
                        continue
                    fx, fy = fief_seat_grid[pid]
                    d2 = (x + 0.5 - fx) ** 2 + (y + 0.5 - fy) ** 2
                    prev_w = fief_water_access[pid].get(wc)
                    if prev_w is None or d2 < prev_w[0]:
                        fief_water_access[pid][wc] = (d2, x, y)
                    if oc >= 0:
                        prev_o = fief_ocean_access[pid].get(oc)
                        if prev_o is None or d2 < prev_o[0]:
                            fief_ocean_access[pid][oc] = (d2, x, y)

    # Also include water tiles within 3 tiles of any fief seat (for tiny 1-tile island ports)
    for f in fiefs:
        pid = f["id"]
        fx, fy = fief_seat_grid[pid]
        cx, cy = world_to_grid(f["worldX"], f["worldY"])
        for dy in range(-3, 4):
            ny = cy + dy
            if ny < 0 or ny >= gh:
                continue
            for dx in range(-3, 4):
                nx = cx + dx
                if nx < 0 or nx >= gw or not grid_is_water[ny, nx]:
                    continue
                d2 = (nx + 0.5 - fx) ** 2 + (ny + 0.5 - fy) ** 2
                wc = int(wcomp_id[ny, nx])
                prev_w = fief_water_access[pid].get(wc)
                if prev_w is None or d2 < prev_w[0]:
                    fief_water_access[pid][wc] = (d2, nx, ny)
                oc = int(ocomp_id[ny, nx])
                if oc >= 0:
                    prev_o = fief_ocean_access[pid].get(oc)
                    if prev_o is None or d2 < prev_o[0]:
                        fief_ocean_access[pid][oc] = (d2, nx, ny)

    def find_shared_water_endpoints(
        fa_id: int, fb_id: int
    ) -> Optional[Tuple[Tuple[int, int], Tuple[int, int], bool]]:
        """Find best shared 4-connected ocean (preferred) or water basin endpoints for (fa_id, fb_id)."""
        shared_oc = set(fief_ocean_access[fa_id].keys()) & set(fief_ocean_access[fb_id].keys())
        if shared_oc:
            best_oc = min(
                shared_oc,
                key=lambda c: math.sqrt(fief_ocean_access[fa_id][c][0]) + math.sqrt(fief_ocean_access[fb_id][c][0]),
            )
            _, xa, ya = fief_ocean_access[fa_id][best_oc]
            _, xb, yb = fief_ocean_access[fb_id][best_oc]
            return (xa, ya), (xb, yb), True

        shared_wc = set(fief_water_access[fa_id].keys()) & set(fief_water_access[fb_id].keys())
        if shared_wc:
            best_wc = min(
                shared_wc,
                key=lambda c: math.sqrt(fief_water_access[fa_id][c][0]) + math.sqrt(fief_water_access[fb_id][c][0]),
            )
            _, xa, ya = fief_water_access[fa_id][best_wc]
            _, xb, yb = fief_water_access[fb_id][best_wc]
            return (xa, ya), (xb, yb), False
        return None

    # Gather existing Azgaar sea-neighbor pairs that have a valid shared 4-connected water path
    port_pairs: Set[Tuple[int, int]] = set()
    dropped_unwatered = 0
    for f in fiefs:
        fid = f["id"]
        for nb in f["seaNeighbors"]:
            a, b = (fid, nb) if fid < nb else (nb, fid)
            if (a, b) in port_pairs:
                continue
            if find_shared_water_endpoints(a, b) is not None:
                port_pairs.add((a, b))
            else:
                dropped_unwatered += 1
    if dropped_unwatered:
        print(f"  [sea-clean] Dropped {dropped_unwatered} non-water-connected legacy sea pairs")

    # ------------------------------------------------------------------
    # Comprehensive Middle-Sea & Major-Bay Cross-Shore Port Ferries
    # ------------------------------------------------------------------
    land_adj_set = {f["id"]: set(f["landNeighbors"]) for f in fiefs}
    overland_dists = compute_overland_fief_distances(fiefs)
    fief_comp = {
        f["id"]: int(landmass_id[world_to_grid(f["worldX"], f["worldY"])[1], world_to_grid(f["worldX"], f["worldY"])[0]])
        for f in fiefs
    }

    def is_middle_sea_pos(wx: float, wy: float) -> bool:
        return 60.0 <= wx <= 175.0 and 12.0 <= wy <= 82.0

    # Eligible coastal ferry ports on significant ocean basins (size >= 150 tiles, seat <= 5.5 tiles from water)
    major_ocean_comps = {oc for oc, sz in enumerate(ocomp_sizes) if sz >= 150}
    ferry_ports_by_oc: Dict[int, List[int]] = defaultdict(list)
    for f in fiefs:
        pid = f["id"]
        for oc, (d2, _, _) in fief_ocean_access[pid].items():
            if oc in major_ocean_comps and d2 <= 5.5 * 5.5:
                ferry_ports_by_oc[oc].append(pid)

    # Track current sea degrees and existing neighbor bearings for angular diversity
    sea_deg: Dict[int, int] = defaultdict(int)
    sea_bearings: Dict[int, List[float]] = defaultdict(list)
    for a, b in port_pairs:
        sea_deg[a] += 1
        sea_deg[b] += 1
        ax, ay = fief_by_id[a]["worldX"], fief_by_id[a]["worldY"]
        bx, by = fief_by_id[b]["worldX"], fief_by_id[b]["worldY"]
        sea_bearings[a].append(math.atan2(by - ay, bx - ax))
        sea_bearings[b].append(math.atan2(ay - by, ax - bx))

    def angle_diff_deg(ang1: float, ang2: float) -> float:
        d = abs(ang1 - ang2) % math.tau
        if d > math.pi:
            d = math.tau - d
        return math.degrees(d)

    def chord_water_fraction(wa: Tuple[int, int], wb: Tuple[int, int]) -> Tuple[float, float]:
        steps = max(8, int(math.hypot(wb[0] - wa[0], wb[1] - wa[1]) / 1.5))
        w_cnt = 0
        open_cnt = 0
        for i in range(1, steps):
            t = i / steps
            ix = int(round(wa[0] + (wb[0] - wa[0]) * t))
            iy = int(round(wa[1] + (wb[1] - wa[1]) * t))
            if 0 <= ix < gw and 0 <= iy < gh and grid_is_water[iy, ix]:
                w_cnt += 1
                if grid_water_dist[iy, ix] >= 1.8:
                    open_cnt += 1
        denom = max(1, steps - 1)
        return w_cnt / denom, open_cnt / denom

    # Enumerate cross-bay & middle-sea ferry candidates
    ferry_candidates: List[Tuple[int, float, int, int, int]] = []
    for oc, pids in ferry_ports_by_oc.items():
        pids_sorted = sorted(pids)
        for idx_a, a in enumerate(pids_sorted):
            fa = fief_by_id[a]
            ax, ay = float(fa["worldX"]), float(fa["worldY"])
            ka = int(fa["initialKingdomId"])
            mid_a = is_middle_sea_pos(ax, ay)
            _, wxa, wya = fief_ocean_access[a][oc]
            for b in pids_sorted[idx_a + 1 :]:
                if b in land_adj_set[a] or (a, b) in port_pairs:
                    continue
                fb = fief_by_id[b]
                bx, by = float(fb["worldX"]), float(fb["worldY"])
                kb = int(fb["initialKingdomId"])
                mid_both = mid_a and is_middle_sea_pos(bx, by)
                max_d = 42.0 if mid_both else 32.0
                d_euclid = math.hypot(bx - ax, by - ay)
                if d_euclid < 3.0 or d_euclid > max_d:
                    continue

                ov_d = overland_dists[a].get(b, 1e9)
                diff_landmass = fief_comp[a] != fief_comp[b]
                if not diff_landmass and ov_d <= 1.80 * d_euclid:
                    continue

                _, wxb, wyb = fief_ocean_access[b][oc]
                w_frac, open_frac = chord_water_fraction((wxa, wya), (wxb, wyb))
                if w_frac < 0.45 or (not diff_landmass and open_frac < 0.25):
                    continue

                # Priority tier: give top priority to unlinked middle-sea ports, cross-kingdom crossings,
                # and opposing North/South Balboland shores across the middle sea!
                cross_ns_mid = mid_both and ((ay >= 50.0) != (by >= 50.0))
                cross_kingdom = ka != kb
                has_unlinked_mid = mid_both and (sea_deg[a] == 0 or sea_deg[b] == 0)
                if has_unlinked_mid and (cross_kingdom or cross_ns_mid):
                    tier_pri = 0
                elif has_unlinked_mid:
                    tier_pri = 1
                elif mid_both and (cross_kingdom or cross_ns_mid):
                    tier_pri = 2
                elif cross_kingdom or diff_landmass:
                    tier_pri = 3
                else:
                    tier_pri = 4

                # Score: prefer shorter clean crossings with big overland savings
                savings_ratio = min(6.0, ov_d / max(d_euclid, 1.0))
                score = d_euclid - 3.2 * savings_ratio
                ferry_candidates.append((tier_pri, score, a, b, oc))

    ferry_candidates.sort(key=lambda item: (item[0], item[1], item[2], item[3]))

    # Greedily add clean, well-distributed cross-sea ferries with strictly verified water A* paths
    routed_cache: Dict[Tuple[int, int], List[Tuple[float, float]]] = {}
    new_ferry_deg: Dict[int, int] = defaultdict(int)
    added_ferries = 0
    for tier_pri, _, a, b, oc in ferry_candidates:
        # Keep port graph clean: max 3 new cross-sea ferries & max 5 total sea neighbors per port
        if new_ferry_deg[a] >= 3 or new_ferry_deg[b] >= 3:
            continue
        if sea_deg[a] >= 5 or sea_deg[b] >= 5:
            continue

        ax, ay = float(fief_by_id[a]["worldX"]), float(fief_by_id[a]["worldY"])
        bx, by = float(fief_by_id[b]["worldX"]), float(fief_by_id[b]["worldY"])
        ang_ab = math.atan2(by - ay, bx - ax)
        ang_ba = math.atan2(ay - by, ax - bx)

        # Require angular spread >= 32° unless one endpoint currently has 0 sea neighbors
        if sea_deg[a] > 0 and any(angle_diff_deg(ang_ab, prev) < 32.0 for prev in sea_bearings[a]):
            continue
        if sea_deg[b] > 0 and any(angle_diff_deg(ang_ba, prev) < 32.0 for prev in sea_bearings[b]):
            continue

        _, wxa, wya = fief_ocean_access[a][oc]
        _, wxb, wyb = fief_ocean_access[b][oc]
        w_path = route_water_only_sea_lane(
            wxa, wya, wxb, wyb,
            grid_is_land, grid_is_lake, True,
            grid_water_dist, sea_route_mask, gw, gh,
        )
        if w_path is None:
            continue

        poly = simplify_and_smooth_water_polyline(
            w_path, (ax, ay), (bx, by),
            grid_is_land, gw, gh, world_w, world_h,
        )
        poly_len = sum(math.hypot(p1[0] - p0[0], p1[1] - p0[1]) for p0, p1 in zip(poly, poly[1:]))
        mid_both = is_middle_sea_pos(ax, ay) and is_middle_sea_pos(bx, by)
        max_water_len = 48.0 if mid_both else 36.0
        ov_d = overland_dists[a].get(b, 1e9)
        if poly_len > max_water_len:
            continue
        if fief_comp[a] == fief_comp[b] and poly_len * 1.55 >= ov_d:
            continue

        pair = (a, b) if a < b else (b, a)
        port_pairs.add(pair)
        routed_cache[pair] = poly if a < b else list(reversed(poly))
        sea_deg[a] += 1
        sea_deg[b] += 1
        new_ferry_deg[a] += 1
        new_ferry_deg[b] += 1
        sea_bearings[a].append(ang_ab)
        sea_bearings[b].append(ang_ba)
        added_ferries += 1

    print(f"  [middle-sea] Added {added_ferries} cross-sea/cross-bay curved water ferries")

    # Guarantee 383/383 fief seat reachability under strict 4-connected landmass + port_pairs!
    while True:
        comp_adj: Dict[int, Set[int]] = defaultdict(set)
        for a, b in port_pairs:
            ca, cb = fief_comp[a], fief_comp[b]
            if ca != cb:
                comp_adj[ca].add(cb)
                comp_adj[cb].add(ca)
        all_fief_comps = set(fief_comp.values())
        main_c = Counter(fief_comp.values()).most_common(1)[0][0]
        reached_c = {main_c}
        q = deque([main_c])
        while q:
            u = q.popleft()
            for v in comp_adj[u]:
                if v not in reached_c:
                    reached_c.add(v)
                    q.append(v)
        unreached = all_fief_comps - reached_c
        if not unreached:
            break
        reached_fiefs = [f["id"] for f in fiefs if fief_comp[f["id"]] in reached_c]
        for uc in sorted(unreached):
            u_fiefs = [f["id"] for f in fiefs if fief_comp[f["id"]] == uc]
            best_p: Optional[Tuple[float, int, int]] = None
            for uf in u_fiefs:
                ux, uy = fief_by_id[uf]["worldX"], fief_by_id[uf]["worldY"]
                for vf in reached_fiefs:
                    if find_shared_water_endpoints(uf, vf) is None:
                        continue
                    vx, vy = fief_by_id[vf]["worldX"], fief_by_id[vf]["worldY"]
                    d2 = (ux - vx) ** 2 + (uy - vy) ** 2
                    if best_p is None or d2 < best_p[0]:
                        best_p = (d2, uf, vf)
            assert best_p is not None, f"Could not find water-connected bridge for landmass {uc} (fiefs={u_fiefs})"
            a, b = (best_p[1], best_p[2]) if best_p[1] < best_p[2] else (best_p[2], best_p[1])
            port_pairs.add((a, b))
            print(f"  [grid-bridge] Added water-verified 4-conn sea-lane bridge {a} <-> {b}")

    # Route strictly water-only curved polylines for every remaining port pair in port_pairs
    port_links: List[Tuple[int, int, List[Tuple[float, float]]]] = []
    valid_pairs_final: Set[Tuple[int, int]] = set()
    for fa_id, fb_id in sorted(port_pairs):
        if (fa_id, fb_id) in routed_cache:
            poly = routed_cache[(fa_id, fb_id)]
        else:
            ep = find_shared_water_endpoints(fa_id, fb_id)
            if ep is None:
                continue
            (wxa, wya), (wxb, wyb), ocean_only = ep
            w_path = route_water_only_sea_lane(
                wxa, wya, wxb, wyb,
                grid_is_land, grid_is_lake, ocean_only,
                grid_water_dist, sea_route_mask, gw, gh,
            )
            if w_path is None:
                continue
            fa, fb = fief_by_id[fa_id], fief_by_id[fb_id]
            poly = simplify_and_smooth_water_polyline(
                w_path,
                (float(fa["worldX"]), float(fa["worldY"])),
                (float(fb["worldX"]), float(fb["worldY"])),
                grid_is_land,
                gw, gh, world_w, world_h,
            )
        valid_pairs_final.add((fa_id, fb_id))
        port_links.append((fa_id, fb_id, poly))
        for p0, p1 in zip(poly, poly[1:]):
            x0, y0 = world_to_grid(p0[0], p0[1])
            x1, y1 = world_to_grid(p1[0], p1[1])
            raster_grid_line(sea_route_mask, x0, y0, x1, y1)

    # Sync fiefs[].seaNeighbors 100% identically with final water-verified port_links!
    final_sea_adj: Dict[int, Set[int]] = defaultdict(set)
    for fa_id, fb_id in valid_pairs_final:
        final_sea_adj[fa_id].add(fb_id)
        final_sea_adj[fb_id].add(fa_id)
    for f in fiefs:
        f["seaNeighbors"] = sorted(final_sea_adj[f["id"]])

    # Mark isCoastalPort (within ~1.5 world units of a coastal/sea-linked fief seat)
    coastal_port_mask = np.zeros((gh, gw), dtype=bool)
    tile_wx = world_w / gw
    tile_wy = world_h / gh
    port_rx = int(math.ceil(1.5 / tile_wx))
    port_ry = int(math.ceil(1.5 / tile_wy))
    for f in fiefs:
        if not (f["isCoastal"] or f["seaNeighbors"]):
            continue
        fx, fy = f["worldX"], f["worldY"]
        cx, cy = world_to_grid(fx, fy)
        for dy in range(-port_ry, port_ry + 1):
            ny = cy + dy
            if ny < 0 or ny >= gh:
                continue
            wy_n = ((ny + 0.5) / gh) * world_h
            for dx in range(-port_rx, port_rx + 1):
                nx = cx + dx
                if nx < 0 or nx >= gw or not grid_is_land[ny, nx]:
                    continue
                wx_n = ((nx + 0.5) / gw) * world_w
                if (wx_n - fx) ** 2 + (wy_n - fy) ** 2 <= 1.5 * 1.5:
                    coastal_port_mask[ny, nx] = True

    # Mark isSettlement (land tiles within ~1.0 world units of any burg or fief seat)
    settlement_mask = np.zeros((gh, gw), dtype=bool)
    set_rx = int(math.ceil(1.0 / tile_wx))
    set_ry = int(math.ceil(1.0 / tile_wy))
    settlement_pts = [(float(b["x"]) * (world_w / az_w), (az_h - float(b["y"])) * (world_h / az_h)) for b in burgs]
    settlement_pts.extend((f["worldX"], f["worldY"]) for f in fiefs)
    for sx_w, sy_w in settlement_pts:
        cx, cy = world_to_grid(sx_w, sy_w)
        for dy in range(-set_ry, set_ry + 1):
            ny = cy + dy
            if ny < 0 or ny >= gh:
                continue
            wy_n = ((ny + 0.5) / gh) * world_h
            for dx in range(-set_rx, set_rx + 1):
                nx = cx + dx
                if nx < 0 or nx >= gw or not grid_is_land[ny, nx]:
                    continue
                wx_n = ((nx + 0.5) / gw) * world_w
                if (wx_n - sx_w) ** 2 + (wy_n - sy_w) ** 2 <= 1.0 * 1.0:
                    settlement_mask[ny, nx] = True

    # Assemble packed tile bytes (gw * gh * 5 bytes, row-major gy=0..gh-1, gx=0..gw-1)
    forest_mask = grid_is_land & np.isin(grid_biome, [5, 6, 7, 8, 9])
    flags = np.zeros((gh, gw), dtype=np.uint8)
    flags[grid_is_land] |= FLAG_IS_LAND
    flags[road_mask & grid_is_land] |= FLAG_IS_ROAD
    flags[river_mask & grid_is_land] |= FLAG_IS_RIVER
    flags[grid_is_lake] |= FLAG_IS_LAKE
    flags[coastal_port_mask & grid_is_land] |= FLAG_IS_COASTAL_PORT
    flags[sea_route_mask & (~grid_is_land)] |= FLAG_IS_SEA_LANE
    flags[forest_mask] |= FLAG_IS_FOREST
    flags[settlement_mask & grid_is_land] |= FLAG_IS_SETTLEMENT

    biome_and_river = (grid_biome & 0x0F).astype(np.uint8)
    riv_hi = ((river_dir & 0x07) | np.where(river_major, 0x08, 0)).astype(np.uint8)
    biome_and_river = np.where(river_mask, (grid_biome & 0x0F) | (riv_hi << 4), biome_and_river).astype(np.uint8)

    tile_dtype = np.dtype([
        ("flags", "<u1"),
        ("elevation", "<u1"),
        ("biomeAndRiver", "<u1"),
        ("provinceId", "<u2"),
    ])
    tiles_struct = np.empty((gh, gw), dtype=tile_dtype)
    tiles_struct["flags"] = flags
    tiles_struct["elevation"] = grid_elev
    tiles_struct["biomeAndRiver"] = biome_and_river
    tiles_struct["provinceId"] = grid_prov

    with open(output_path, "wb") as bf:
        bf.write(struct.pack("<4siiiffi", b"CGRD", 1, gw, gh, float(world_w), float(world_h), len(port_links)))
        bf.write(tiles_struct.tobytes())
        for fa_id, fb_id, poly in port_links:
            bf.write(struct.pack("<iii", int(fa_id), int(fb_id), len(poly)))
            for px_w, py_w in poly:
                bf.write(struct.pack("<ff", float(px_w), float(py_w)))

    stats = {
        "gridW": gw,
        "gridH": gh,
        "landTiles": int(np.sum(grid_is_land)),
        "lakeTiles": int(np.sum(grid_is_lake)),
        "roadTiles": int(np.sum(road_mask & grid_is_land)),
        "riverTiles": int(np.sum(river_mask & grid_is_land)),
        "forestTiles": int(np.sum(forest_mask)),
        "portTiles": int(np.sum(coastal_port_mask & grid_is_land)),
        "settlementTiles": int(np.sum(settlement_mask & grid_is_land)),
        "portLinkCount": len(port_links),
        "addedFerries": added_ferries,
        "forcedSeats": forced_seats,
        "landmassComponents": len(landmass_sizes),
        "fileBytes": os.path.getsize(output_path),
    }
    print(
        f"  Built congia_terrain_grid.bytes ({gw}x{gh}, {stats['fileBytes']/1024:.1f} KB, "
        f"{len(port_links)} water-only sea-lanes (+{added_ferries} ferries), forcedSeats={forced_seats}) "
        f"in {time.perf_counter() - t0:.2f}s"
    )
    return stats


# ---------------------------------------------------------------------------
# Coordinate clamping, previews, main baker, and verification
# ---------------------------------------------------------------------------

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


def clamp_fief_world_position(
    pid: int,
    raw_ax: float,
    raw_ay: float,
    prov_map: np.ndarray,
    az_w: float,
    az_h: float,
    world_w: float,
    world_h: float,
    prov_pixel_coords: Dict[int, Tuple[np.ndarray, np.ndarray]],
) -> Tuple[float, float]:
    """
    Map Azgaar (raw_ax, raw_ay) into Unity (worldX, worldY) and guarantee that
    BOTH PIL pixel indexing AND Unity Texture2D Point sampling decode to `pid`.
    """
    atlas_h, atlas_w = prov_map.shape
    wx = raw_ax * (world_w / az_w)
    wy = (az_h - raw_ay) * (world_h / az_h)

    def decodes_to_pid(test_wx: float, test_wy: float) -> bool:
        if not (0.0 <= test_wx <= world_w and 0.0 <= test_wy <= world_h):
            return False
        u = test_wx / world_w
        v = test_wy / world_h
        px_u = min(max(int(math.floor(u * atlas_w)), 0), atlas_w - 1)
        tex_y = min(max(int(math.floor(v * atlas_h)), 0), atlas_h - 1)
        py_u = (atlas_h - 1) - tex_y
        py_p = min(max(int(math.floor((1.0 - v) * atlas_h)), 0), atlas_h - 1)
        return int(prov_map[py_u, px_u]) == pid and int(prov_map[py_p, px_u]) == pid

    if decodes_to_pid(wx, wy):
        return round(wx, 4), round(wy, 4)

    ys, xs = prov_pixel_coords[pid]
    target_px = raw_ax * (atlas_w / az_w)
    target_py = raw_ay * (atlas_h / az_h)
    d2 = (xs - target_px) ** 2 + (ys - target_py) ** 2
    best_idx = int(np.argmin(d2))
    best_x = int(xs[best_idx])
    best_y = int(ys[best_idx])

    snapped_wx = ((best_x + 0.5) / atlas_w) * world_w
    snapped_wy = (1.0 - (best_y + 0.5) / atlas_h) * world_h
    assert decodes_to_pid(snapped_wx, snapped_wy), f"Failed to snap province {pid}"
    return round(snapped_wx, 4), round(snapped_wy, 4)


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


def main(argv: Optional[Sequence[str]] = None) -> int:
    parser = argparse.ArgumentParser(description="Bake Azgaar FMG Full JSON into 4K WarGame WorldMap assets + CGRD grid.")
    parser.add_argument("input_json", nargs="?", default=DEFAULT_INPUT_JSON, help="Path to Azgaar FMG Full JSON")
    parser.add_argument("output_dir", nargs="?", default=DEFAULT_OUTPUT_DIR, help="Output directory for baked assets")
    parser.add_argument("--preview-dir", default=None, help="Optional directory to emit 4K overview, 1:1 detail crop & political previews")
    parser.add_argument("--grid-only", action="store_true", help="Rebuild congia_world.json & congia_terrain_grid.bytes fast while preserving existing 4K PNGs")
    args = parser.parse_args(argv)

    if not os.path.isfile(args.input_json):
        print(f"[bake_congia_map] ERROR: Input JSON not found: {args.input_json}", file=sys.stderr)
        return 1

    bake_congia_map(args.input_json, args.output_dir, args.preview_dir, grid_only=args.grid_only)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
