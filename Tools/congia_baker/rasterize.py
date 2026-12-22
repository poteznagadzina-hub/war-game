from __future__ import annotations

import time
from typing import List, Optional, Tuple
import numpy as np
from PIL import Image, ImageDraw
from .constants import SHALLOW_WATER_PX
from .geometry import chamfer_distance_from_mask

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

