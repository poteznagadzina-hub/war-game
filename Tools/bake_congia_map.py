#!/usr/bin/env python3
"""Thin CLI wrapper for the modular Tools/congia_baker/ package.

Usage:
    python3 Tools/bake_congia_map.py [input_json] [output_dir] [--preview-dir DIR]
"""
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from congia_baker.cli import main  # noqa: E402

if __name__ == "__main__":
    raise SystemExit(main())
