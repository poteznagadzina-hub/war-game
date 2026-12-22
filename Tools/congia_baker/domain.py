from __future__ import annotations

from typing import Sequence
from .constants import CONGIA_DEFAULT_POLITICAL_SYSTEMS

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


