import json
import os
import struct
import sys
from collections import deque
import numpy as np
from PIL import Image


def main():
    workspace = sys.argv[1] if len(sys.argv) > 1 else os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
    wm_dir = os.path.join(workspace, "Assets", "Resources", "WorldMap")
    json_path = os.path.join(wm_dir, "congia_world.json")
    parchment_path = os.path.join(wm_dir, "congia_parchment.png")
    prov_id_path = os.path.join(wm_dir, "congia_province_id.png")
    terrain_grid_path = os.path.join(wm_dir, "congia_terrain_grid.bytes")

    errors = []
    warnings = []

    def check(cond, msg):
        if not cond:
            errors.append(msg)

    def warn(cond, msg):
        if not cond:
            warnings.append(msg)

    for p in (json_path, parchment_path, prov_id_path, terrain_grid_path):
        check(os.path.isfile(p), f"Missing required file: {p}")
    if errors:
        return report(errors, warnings)

    with open(json_path, "r", encoding="utf-8") as f:
        data = json.load(f)

    # 1. Root fields & JsonUtility compatibility
    req_root = [
        "mapName", "startingYear", "currencyName",
        "azgaarWidth", "azgaarHeight", "worldWidth", "worldHeight",
        "atlasWidth", "atlasHeight",
        "kingdoms", "fiefs", "goods", "markets", "activeWars"
    ]
    for k in req_root:
        check(k in data and data[k] is not None, f"Missing or null root field: {k}")

    check(data.get("startingYear") == 576, f"Expected startingYear=576, got {data.get('startingYear')}")
    check(data.get("currencyName") == "uncia", f"Expected currencyName='uncia', got {data.get('currencyName')}")
    check(data.get("azgaarWidth") == 1879, f"Expected azgaarWidth=1879, got {data.get('azgaarWidth')}")
    check(data.get("azgaarHeight") == 947, f"Expected azgaarHeight=947, got {data.get('azgaarHeight')}")
    check(abs(float(data.get("worldWidth", 0)) - 200.0) < 0.01, f"Expected worldWidth=200.0, got {data.get('worldWidth')}")
    check(abs(float(data.get("worldHeight", 0)) - 100.8) < 0.05, f"Expected worldHeight~100.8, got {data.get('worldHeight')}")
    check(data.get("atlasWidth") == 4096, f"Expected atlasWidth=4096, got {data.get('atlasWidth')}")
    check(data.get("atlasHeight") == 2064, f"Expected atlasHeight=2064, got {data.get('atlasHeight')}")

    def check_no_jagged(obj, path="root"):
        if isinstance(obj, list):
            for idx, item in enumerate(obj):
                if isinstance(item, list):
                    errors.append(f"Jagged array found at {path}[{idx}]")
                    return
                check_no_jagged(item, f"{path}[{idx}]")
        elif isinstance(obj, dict):
            for k, v in obj.items():
                check_no_jagged(v, f"{path}.{k}")

    check_no_jagged(data)

    kingdoms = data.get("kingdoms", [])
    fiefs = data.get("fiefs", [])
    goods = data.get("goods", [])
    markets = data.get("markets", [])
    active_wars = data.get("activeWars", [])

    check(len(kingdoms) == 6, f"Expected 6 kingdoms, got {len(kingdoms)}")
    check(len(fiefs) == 383, f"Expected 383 fiefs, got {len(fiefs)}")
    check(len(goods) == 71, f"Expected 71 goods, got {len(goods)}")
    check(len(markets) == 69, f"Expected 69 markets, got {len(markets)}")
    check(len(active_wars) >= 1, f"Expected >= 1 activeWar, got {len(active_wars)}")

    good_ids = {g["id"] for g in goods}
    fief_by_id = {fi["id"]: fi for fi in fiefs}
    check(set(fief_by_id.keys()) == set(range(1, 384)), "Fief IDs must cover exact 1..383")

    world_w = float(data.get("worldWidth", 200.0))
    world_h = float(data.get("worldHeight", 100.8))

    # BFS graph connectivity
    adj = {fid: set(fi.get("landNeighbors", [])) | set(fi.get("seaNeighbors", [])) for fid, fi in fief_by_id.items()}
    visited = {1}
    q = deque([1])
    while q:
        cur = q.popleft()
        for nb in adj.get(cur, ()):
            if nb not in visited:
                visited.add(nb)
                q.append(nb)
    check(len(visited) == 383, f"BFS reachability {len(visited)}/383")

    # 2. Upgraded 4096x2064 PNG verification
    atlas_w, atlas_h = 4096, 2064
    parchment_img = Image.open(parchment_path)
    prov_img = Image.open(prov_id_path)

    check(parchment_img.size == (atlas_w, atlas_h), f"congia_parchment.png size {parchment_img.size} != ({atlas_w}, {atlas_h})")
    check(prov_img.size == (atlas_w, atlas_h), f"congia_province_id.png size {prov_img.size} != ({atlas_w}, {atlas_h})")
    check(prov_img.mode == "RGBA", f"congia_province_id.png mode {prov_img.mode} != RGBA")

    prov_arr = np.array(prov_img, dtype=np.uint8)
    parch_arr = np.array(parchment_img.convert("RGBA"), dtype=np.uint8)

    pid_map = prov_arr[:, :, 0].astype(np.int32) + (prov_arr[:, :, 1].astype(np.int32) << 8)
    border_map = prov_arr[:, :, 2]
    land_map = prov_arr[:, :, 3]

    unique_pids = set(np.unique(pid_map).tolist())
    missing_pids = set(range(1, 384)) - unique_pids
    invalid_pids = {p for p in unique_pids if p < 0 or p > 383}
    check(len(missing_pids) == 0, f"Missing province IDs in 4K congia_province_id.png: {sorted(missing_pids)[:20]}")
    check(len(invalid_pids) == 0, f"Invalid province IDs > 383 in 4K congia_province_id.png: {sorted(invalid_pids)[:20]}")

    owned_mask = pid_map > 0
    check(int(np.sum(land_map[owned_mask] != 255)) == 0, "All owned land pixels must have alpha == 255")

    unique_alphas = set(np.unique(land_map).tolist())
    check(64 in unique_alphas, f"Expected shallow coastal alpha=64 in congia_province_id.png, got alphas={sorted(unique_alphas)}")
    check(unique_alphas.issubset({0, 64, 128, 255}), f"Unexpected alpha values: {sorted(unique_alphas)}")
    unique_borders = set(np.unique(border_map).tolist())
    warn(unique_borders.issubset({0, 128, 255}), f"Unexpected borderMask values: {sorted(unique_borders)}")

    land_rgb = parch_arr[owned_mask, :3]
    mean_land_luma = float(np.mean(land_rgb)) if land_rgb.size > 0 else 0.0
    warn(140.0 <= mean_land_luma <= 240.0, f"4K parchment mean land RGB brightness {mean_land_luma:.1f} outside ideal 140..240")

    # Coordinate round-trip for ALL 383 fiefs at 4096x2064
    exact_hits = 0
    near_hits = 0
    mismatches = []
    for fid in range(1, 384):
        fi = fief_by_id[fid]
        u = float(fi["worldX"]) / world_w
        v = float(fi["worldY"]) / world_h
        px = min(atlas_w - 1, max(0, int(u * atlas_w)))
        py = min(atlas_h - 1, max(0, int((1.0 - v) * atlas_h)))
        px_r = min(atlas_w - 1, max(0, int(round(u * (atlas_w - 1)))))
        py_r = min(atlas_h - 1, max(0, int(round((1.0 - v) * (atlas_h - 1)))))
        if int(pid_map[py, px]) == fid or int(pid_map[py_r, px_r]) == fid:
            exact_hits += 1
            near_hits += 1
        else:
            patch = pid_map[max(0, py - 2):min(atlas_h, py + 3), max(0, px - 2):min(atlas_w, px + 3)]
            if np.any(patch == fid):
                near_hits += 1
            else:
                mismatches.append((fid, fi["name"], px, py, int(pid_map[py, px])))
    check(exact_hits >= 380, f"4K coordinate round-trip exact hits too low: {exact_hits}/383 (mismatches: {mismatches[:8]})")
    check(len(mismatches) == 0, f"4K coordinate round-trip missed within 2px: {mismatches[:8]}")

    # 3. Binary Terrain Grid verification (congia_terrain_grid.bytes)
    with open(terrain_grid_path, "rb") as f:
        raw = f.read()

    check(len(raw) >= 28, f"congia_terrain_grid.bytes too small: {len(raw)} bytes")
    magic, version, grid_w, grid_h, g_world_w, g_world_h, port_link_count = struct.unpack_from("<4siiiffi", raw, 0)
    check(magic == b"CGRD", f"Terrain grid bad magic: {magic!r}")
    check(version == 1, f"Terrain grid bad version: {version}")
    check(grid_w == 640 and grid_h == 322, f"Terrain grid expected 640x322, got {grid_w}x{grid_h}")
    check(abs(g_world_w - world_w) < 0.05, f"Terrain grid worldW mismatch: {g_world_w} vs {world_w}")
    check(abs(g_world_h - world_h) < 0.05, f"Terrain grid worldH mismatch: {g_world_h} vs {world_h}")
    check(port_link_count > 0, f"Terrain grid portLinkCount must be > 0, got {port_link_count}")

    tile_count = grid_w * grid_h
    tile_bytes = tile_count * 5
    offset = 28
    check(len(raw) >= offset + tile_bytes, f"Terrain grid truncated tile data: {len(raw)} < {offset + tile_bytes}")

    # Parse structured tile array (gy=0 at Unity bottom worldY=0, gy=gridH-1 at top worldY=worldH)
    tile_dt = np.dtype([("flags", "<u1"), ("elev", "<u1"), ("biomeRiver", "<u1"), ("pid", "<u2")])
    tiles = np.frombuffer(raw, dtype=tile_dt, count=tile_count, offset=offset).reshape((grid_h, grid_w))
    offset += tile_bytes

    land_tiles = (tiles["flags"] & 1) != 0
    road_tiles = (tiles["flags"] & 2) != 0
    river_tiles = (tiles["flags"] & 4) != 0
    lake_tiles = (tiles["flags"] & 8) != 0
    port_tiles = (tiles["flags"] & 16) != 0
    sea_lane_tiles = (tiles["flags"] & 32) != 0
    forest_tiles = (tiles["flags"] & 64) != 0
    settlement_tiles = (tiles["flags"] & 128) != 0

    check(int(np.sum(land_tiles)) > 50000, f"Too few land tiles: {int(np.sum(land_tiles))}")
    check(int(np.sum(road_tiles)) > 500, f"Too few road tiles: {int(np.sum(road_tiles))}")
    check(int(np.sum(river_tiles)) > 500, f"Too few river tiles: {int(np.sum(river_tiles))}")
    check(int(np.sum(forest_tiles)) > 5000, f"Too few forest tiles: {int(np.sum(forest_tiles))}")
    check(int(np.sum(port_tiles)) > 20, f"Too few coastal port tiles: {int(np.sum(port_tiles))}")
    check(int(np.sum(settlement_tiles)) > 100, f"Too few settlement tiles: {int(np.sum(settlement_tiles))}")

    # Verify Y-up alignment AND that EVERY ONE of the 383 fief seats lands on isLand == true!
    drowned_fiefs = []
    grid_pid_matches = 0
    for fid in range(1, 384):
        fi = fief_by_id[fid]
        gx = min(grid_w - 1, max(0, int((float(fi["worldX"]) / g_world_w) * grid_w)))
        gy = min(grid_h - 1, max(0, int((float(fi["worldY"]) / g_world_h) * grid_h)))
        t = tiles[gy, gx]
        if (int(t["flags"]) & 1) == 0:
            drowned_fiefs.append((fid, fi["name"], gx, gy))
        if int(t["pid"]) == fid:
            grid_pid_matches += 1
    check(len(drowned_fiefs) == 0, f"Fief seats landing on non-land tile in 640x322 grid: {drowned_fiefs[:10]}")
    check(grid_pid_matches >= 350, f"Terrain grid Y-up provinceId alignment too low: {grid_pid_matches}/383 (check Y flip!)")

    # Verify Port Sea-Lane Table (strictly >=3 points & 0 interior land pixels!)
    seen_port_pairs = set()
    total_sea_pts = 0
    two_point_links = 0
    interior_land_links = 0
    for i in range(port_link_count):
        check(offset + 12 <= len(raw), f"Truncated port link header at index {i}")
        if offset + 12 > len(raw):
            break
        pa, pb, pt_count = struct.unpack_from("<iii", raw, offset)
        offset += 12
        check(pa in fief_by_id and pb in fief_by_id and pa != pb, f"Port link {i} invalid fief pair ({pa}, {pb})")
        if pt_count < 3:
            two_point_links += 1
        byte_len = pt_count * 8
        check(offset + byte_len <= len(raw), f"Truncated port link {i} points")
        if offset + byte_len > len(raw):
            break
        pts = struct.unpack_from(f"<{pt_count * 2}f", raw, offset)
        offset += byte_len
        total_sea_pts += pt_count
        seen_port_pairs.add((min(pa, pb), max(pa, pb)))

        # Verify endpoints match port fief seats and ALL interior points stay strictly on water (!isLand)
        fa, fb = fief_by_id[pa], fief_by_id[pb]
        d_start = ((pts[0] - fa["worldX"]) ** 2 + (pts[1] - fa["worldY"]) ** 2) ** 0.5
        d_end = ((pts[-2] - fb["worldX"]) ** 2 + (pts[-1] - fb["worldY"]) ** 2) ** 0.5
        check(d_start < 3.0, f"Port link {i} ({pa}->{pb}) start ({pts[0]:.2f},{pts[1]:.2f}) far from fief {pa} seat (d={d_start:.2f})")
        check(d_end < 3.0, f"Port link {i} ({pa}->{pb}) end ({pts[-2]:.2f},{pts[-1]:.2f}) far from fief {pb} seat (d={d_end:.2f})")

        has_interior_land = False
        for k in range(1, pt_count - 1):
            wx, wy = pts[2 * k], pts[2 * k + 1]
            check(0.0 <= wx <= g_world_w and 0.0 <= wy <= g_world_h, f"Port link {i} point OOB ({wx},{wy})")
            gx = min(grid_w - 1, max(0, int((wx / g_world_w) * grid_w)))
            gy = min(grid_h - 1, max(0, int((wy / g_world_h) * grid_h)))
            if (int(tiles[gy, gx]["flags"]) & 1) != 0:
                has_interior_land = True
        if has_interior_land:
            interior_land_links += 1

    check(offset == len(raw), f"Trailing unparsed bytes in congia_terrain_grid.bytes: offset={offset}, len={len(raw)}")
    check(two_point_links == 0, f"Port sea-lanes with <3 points (2-point straight lines): {two_point_links}/{port_link_count}")
    check(interior_land_links == 0, f"Port sea-lanes with interior land points: {interior_land_links}/{port_link_count}")

    # Verify every seaNeighbor pair in congia_world.json is covered by Port Sea-Lane Table
    json_sea_pairs = set()
    for fid, fi in fief_by_id.items():
        for nb in fi.get("seaNeighbors", []):
            json_sea_pairs.add((min(fid, nb), max(fid, nb)))
    missing_sea_lanes = json_sea_pairs - seen_port_pairs
    check(len(missing_sea_lanes) == 0, f"Missing seaNeighbor pairs in port sea-lane table: {len(missing_sea_lanes)} (sample: {sorted(missing_sea_lanes)[:8]})")

    print(f"[MapVerify4K] Kingdoms={len(kingdoms)}, Fiefs={len(fiefs)}, Goods={len(goods)}, Markets={len(markets)}, ActiveWars={len(active_wars)}, BFS={len(visited)}/383")
    print(f"[MapVerify4K] 4K PNGs=({atlas_w}x{atlas_h}), UniquePIDs={len(unique_pids - {0})}/383, Alphas={sorted(unique_alphas)}, ParchmentLandLuma={mean_land_luma:.1f}, CoordRoundTrip={exact_hits}/383")
    print(f"[MapVerify4K] TerrainGrid={grid_w}x{grid_h} ({len(raw)} bytes): Land={int(np.sum(land_tiles))}, Road={int(np.sum(road_tiles))}, River={int(np.sum(river_tiles))}, Lake={int(np.sum(lake_tiles))}, Forest={int(np.sum(forest_tiles))}, Port={int(np.sum(port_tiles))}, SeaLane={int(np.sum(sea_lane_tiles))}")
    print(f"[MapVerify4K] FiefSeatsOnLand={383 - len(drowned_fiefs)}/383, GridPidMatches={grid_pid_matches}/383, PortLinks={port_link_count} (covering {len(json_sea_pairs)}/{len(json_sea_pairs)} seaNeighbors, totalPts={total_sea_pts})")

    return report(errors, warnings)


def report(errors, warnings):
    for w in warnings:
        print(f"[WARN] {w}")
    for e in errors:
        print(f"[FAIL] {e}")
    if not errors:
        print("[MapVerify4K] ALL CHECKS PASSED.")
        return 0
    print(f"[MapVerify4K] FAILED with {len(errors)} error(s).")
    return 1


if __name__ == "__main__":
    sys.exit(main())
