from __future__ import annotations

import os
import numpy as np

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
