"""Data schemas and deterministic spatial/DAG verifiers for YanyunForge."""

from __future__ import annotations

from typing import List, Optional
from pydantic import BaseModel, Field


# Campus spatial bounds & Siyuan Lake exclusion (matches ForgePcgExecutor.cs)
CAMPUS_MIN_X, CAMPUS_MAX_X = -140.0, 140.0
CAMPUS_MIN_Z, CAMPUS_MAX_Z = -110.0, 140.0
LAKE_X_MIN, LAKE_X_MAX = -42.0, 2.0
LAKE_Z_MIN, LAKE_Z_MAX = -16.0, 18.0


class PcgBuildingSpec(BaseModel):
    id: str
    name: str
    x: float
    z: float
    width: float = 10.0
    depth: float = 10.0
    height: float = 5.5
    enterable: bool = True
    style: str = "pavilion"


class PcgNpcSpec(BaseModel):
    id: str
    name: str
    x: float
    z: float
    dialogue: str = "幸会少侠。"


class PcgPoiSpec(BaseModel):
    id: str
    name: str
    poiType: str = "Collectible"
    x: float
    z: float
    note: str = ""


class PcgQuestNodeSpec(BaseModel):
    id: str
    title: str
    targetPoiId: str = ""
    prerequisites: List[str] = Field(default_factory=list)


class ChapterRecipe(BaseModel):
    chapterId: str
    title: str
    zone: str = "ZoneB_SiyuanLake"
    buildings: List[PcgBuildingSpec] = Field(default_factory=list)
    npcs: List[PcgNpcSpec] = Field(default_factory=list)
    pois: List[PcgPoiSpec] = Field(default_factory=list)
    questNodes: List[PcgQuestNodeSpec] = Field(default_factory=list)


class EvolutionRule(BaseModel):
    rule_id: str
    domain: str  # "pcg" | "qa" | "asset"
    error_code: str
    context: str
    failure_pattern: str
    constraint: str
    hits: int = 1
    created_at: str = ""


class SkillTemplate(BaseModel):
    skill_id: str
    domain: str  # "pcg_chapter" | "qa_regression"
    name: str
    description: str
    tags: List[str] = Field(default_factory=list)
    payload: dict = Field(default_factory=dict)
    verified_score: float = 1.0
    usage_count: int = 0


def _rects_overlap(a: tuple[float, float, float, float], b: tuple[float, float, float, float], pad: float = 0.0) -> bool:
    ax0, az0, ax1, az1 = a
    bx0, bz0, bx1, bz1 = b
    return not (ax1 + pad <= bx0 or bx1 + pad <= ax0 or az1 + pad <= bz0 or bz1 + pad <= az0)


def validate_chapter_recipe_local(recipe: ChapterRecipe) -> List[str]:
    """Deterministic Python mirror of ForgePcgExecutor.ValidateRecipeConstraints."""
    violations: List[str] = []
    lake_rect = (LAKE_X_MIN, LAKE_Z_MIN, LAKE_X_MAX, LAKE_Z_MAX)
    placed: List[tuple[str, tuple[float, float, float, float]]] = []

    if not recipe.buildings:
        violations.append("[PCG_NO_BUILDINGS] Chapter must include at least 1 building.")
    if not recipe.pois:
        violations.append("[PCG_NO_POIS] Chapter must include at least 1 POI.")
    if not recipe.questNodes:
        violations.append("[PCG_NO_QUESTS] Chapter must include at least 1 questNode.")

    for b in recipe.buildings:
        if not (4.0 <= b.width <= 36.0 and 4.0 <= b.depth <= 36.0 and 3.0 <= b.height <= 20.0):
            violations.append(
                f"[PCG_DIM_INVALID] Building '{b.id}' dims ({b.width}x{b.depth}x{b.height}) out of [4..36, 4..36, 3..20]."
            )
        rect = (b.x - b.width / 2, b.z - b.depth / 2, b.x + b.width / 2, b.z + b.depth / 2)
        if rect[0] < CAMPUS_MIN_X or rect[2] > CAMPUS_MAX_X or rect[1] < CAMPUS_MIN_Z or rect[3] > CAMPUS_MAX_Z:
            violations.append(f"[PCG_BOUNDS_OOB] Building '{b.id}' at ({b.x:.1f},{b.z:.1f}) exceeds campus bounds.")
        if _rects_overlap(rect, lake_rect):
            violations.append(f"[PCG_LAKE_OVERLAP] Building '{b.id}' at ({b.x:.1f},{b.z:.1f}) overlaps Siyuan Lake water.")
        for prev_id, prev_rect in placed:
            if _rects_overlap(rect, prev_rect, pad=2.0):
                violations.append(
                    f"[PCG_BUILDING_OVERLAP] Building '{b.id}' overlaps '{prev_id}' (needs >=2m clearance)."
                )
                break
        placed.append((b.id, rect))

    for npc in recipe.npcs:
        if not (CAMPUS_MIN_X <= npc.x <= CAMPUS_MAX_X and CAMPUS_MIN_Z <= npc.z <= CAMPUS_MAX_Z):
            violations.append(f"[PCG_NPC_OOB] NPC '{npc.id}' out of bounds.")
        if LAKE_X_MIN <= npc.x <= LAKE_X_MAX and LAKE_Z_MIN <= npc.z <= LAKE_Z_MAX:
            violations.append(f"[PCG_NPC_IN_WATER] NPC '{npc.id}' placed inside Siyuan Lake.")

    poi_ids = set()
    for poi in recipe.pois:
        poi_ids.add(poi.id)
        if not (CAMPUS_MIN_X <= poi.x <= CAMPUS_MAX_X and CAMPUS_MIN_Z <= poi.z <= CAMPUS_MAX_Z):
            violations.append(f"[PCG_POI_OOB] POI '{poi.id}' out of bounds.")
        if LAKE_X_MIN <= poi.x <= LAKE_X_MAX and LAKE_Z_MIN <= poi.z <= LAKE_Z_MAX:
            violations.append(f"[PCG_POI_IN_WATER] POI '{poi.id}' placed inside Siyuan Lake.")

    node_map = {q.id: q for q in recipe.questNodes if q.id}
    for q in recipe.questNodes:
        if q.targetPoiId and q.targetPoiId not in poi_ids:
            violations.append(f"[QUEST_MISSING_POI] Quest '{q.id}' references unknown targetPoiId '{q.targetPoiId}'.")

    color: dict[str, int] = {}

    def has_cycle(nid: str) -> bool:
        st = color.get(nid, 0)
        if st == 1:
            return True
        if st == 2:
            return False
        color[nid] = 1
        for pre in node_map[nid].prerequisites:
            if pre not in node_map:
                violations.append(f"[QUEST_UNKNOWN_PREREQ] Quest '{nid}' depends on unknown '{pre}'.")
                continue
            if has_cycle(pre):
                return True
        color[nid] = 2
        return False

    for nid in node_map:
        if has_cycle(nid):
            violations.append(f"[QUEST_DAG_CYCLE] Cycle detected involving quest '{nid}'.")
            break

    return violations
