from __future__ import annotations

import math
from typing import Dict, List, Sequence, Tuple
import numpy as np
from PIL import Image, ImageDraw
from .constants import GRID_HEIGHT, GRID_WIDTH, WORLD_WIDTH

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




def hex_to_rgb(hex_str: str) -> Tuple[int, int, int]:
    h = (hex_str or "#888888").lstrip("#")
    if len(h) != 6:
        return (136, 136, 136)
    return (int(h[0:2], 16), int(h[2:4], 16), int(h[4:6], 16))


# ---------------------------------------------------------------------------
# Voronoi rasterization & 4K Province ID map
# ---------------------------------------------------------------------------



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


