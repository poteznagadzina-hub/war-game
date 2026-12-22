---
name: bake-congia-map
description: Regenerate or modify the Congia world map assets (4K parchment atlas, province ID mask, terrain grid, world JSON) using Tools/bake_congia_map.py and Tools/congia_baker/.
---

# Bake Congia World Map Assets

## Entry Point
```bash
python3 Tools/bake_congia_map.py <path/to/Congia.json> Assets/Resources/WorldMap --preview-dir <optional_dir>
```
Requires `numpy` and `Pillow`.

## Module Map (`Tools/congia_baker/`)
Read only the module matching your task:
- `constants.py` — dimensions, flags, antique palette RGB values
- `domain.py` — strategic categories & political system mapping
- `geometry.py` — blur, chamfer distance, noise/FBM, Chaikin, hex, seat clamping
- `rasterize.py` — Azgaar cell rasterization & `congia_province_id.png`
- `parchment_sprites.py` — trees, farms, mountains, rhumb lines, bridges, silhouettes
- `parchment.py` — full `congia_parchment.png` composition
- `terrain_grid.py` — water-only sea lanes & `congia_terrain_grid.bytes`
- `pipeline.py` — `bake_congia_map`, `build_political_preview`, `verify_outputs`
- `cli.py` — argument parsing

## Verification
```bash
python3 -m py_compile Tools/bake_congia_map.py Tools/congia_baker/*.py
python3 Tools/CampaignSimTests/verify_congia_map.py
```
