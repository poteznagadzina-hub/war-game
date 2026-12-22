from __future__ import annotations

import argparse
import os
import sys
from typing import Optional, Sequence
from .constants import DEFAULT_INPUT_JSON, DEFAULT_OUTPUT_DIR
from .pipeline import bake_congia_map, verify_outputs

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


