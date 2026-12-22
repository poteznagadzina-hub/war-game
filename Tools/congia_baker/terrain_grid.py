from __future__ import annotations

import heapq, math, os, struct, time
from collections import Counter, defaultdict, deque
from typing import Dict, List, Optional, Sequence, Set, Tuple
import numpy as np
from PIL import Image, ImageDraw
from .constants import (
    FLAG_IS_COASTAL_PORT, FLAG_IS_FOREST, FLAG_IS_LAKE, FLAG_IS_LAND,
    FLAG_IS_RIVER, FLAG_IS_ROAD, FLAG_IS_SEA_LANE, FLAG_IS_SETTLEMENT,
    GRID_HEIGHT, GRID_WIDTH, WORLD_WIDTH,
)
from .geometry import chaikin_smooth, chamfer_distance_from_mask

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

