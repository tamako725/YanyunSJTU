"""Layer 1 Self-Evolution: Episodic-to-Semantic Constraint Memory (Reflexion-style)."""

from __future__ import annotations

import json
import re
from datetime import datetime, timezone
from pathlib import Path
from typing import Dict, List

from yanyun_forge.schemas import EvolutionRule


# Deterministic Critic mapping from engine error codes to actionable semantic constraints
ERROR_TO_CONSTRAINT: Dict[str, str] = {
    "PCG_LAKE_OVERLAP": (
        "Siyuan Lake water occupies X in [-42, 2], Z in [-16, 18]. "
        "Place all buildings, NPCs, and POIs strictly outside this rectangle (e.g., X <= -52 or X >= 15 or Z <= -28 or Z >= 30)."
    ),
    "PCG_NPC_IN_WATER": (
        "Never place NPCs inside Siyuan Lake (X in [-42, 2], Z in [-16, 18]); keep NPCs on dry plazas or near building doorways."
    ),
    "PCG_POI_IN_WATER": (
        "Never place POIs inside Siyuan Lake (X in [-42, 2], Z in [-16, 18]); place them on walkways, courtyards, or inside buildings."
    ),
    "PCG_BOUNDS_OOB": (
        "Keep every building footprint (including half width/depth) strictly inside campus bounds X in [-130, 130], Z in [-100, 130]."
    ),
    "PCG_NPC_OOB": "Keep every NPC within X in [-130, 130], Z in [-100, 130].",
    "PCG_POI_OOB": "Keep every POI within X in [-130, 130], Z in [-100, 130].",
    "PCG_BUILDING_OVERLAP": (
        "Ensure at least 4.0m center-to-edge clearance between any two buildings so footprints never overlap (minimum 2m gap)."
    ),
    "PCG_DIM_INVALID": (
        "Keep building width and depth in [6, 28] meters and height in [4, 14] meters."
    ),
    "QUEST_MISSING_POI": (
        "Every questNode.targetPoiId must exactly match an existing poi.id in the same ChapterRecipe.pois list."
    ),
    "QUEST_DAG_CYCLE": (
        "Quest prerequisites must form a strict Directed Acyclic Graph (DAG) with zero cycles; order nodes Q1 -> Q2 -> Q3."
    ),
    "QUEST_UNKNOWN_PREREQ": (
        "Every id in questNode.prerequisites must exist in ChapterRecipe.questNodes."
    ),
    "COL_MESH_FORBIDDEN": (
        "Never attach MeshCollider; always use primitive BoxCollider/CapsuleCollider."
    ),
    "NPC_FLOATING": (
        "Always raycast ground height before placing NPCs so feet rest within <=0.5m of ground."
    ),
}


class EvolutionMemory:
    """Stores distilled semantic constraints learned from real validation/QA failures."""

    def __init__(self, storage_path: Path):
        self.storage_path = storage_path
        self.rules: Dict[str, EvolutionRule] = {}
        self.load()

    def load(self) -> None:
        if self.storage_path.exists():
            raw = json.loads(self.storage_path.read_text(encoding="utf-8"))
            self.rules = {item["rule_id"]: EvolutionRule(**item) for item in raw.get("rules", [])}

    def save(self) -> None:
        self.storage_path.parent.mkdir(parents=True, exist_ok=True)
        payload = {"rules": [r.model_dump() for r in self.rules.values()]}
        self.storage_path.write_text(json.dumps(payload, ensure_ascii=False, indent=2), encoding="utf-8")

    def clear(self) -> None:
        self.rules.clear()
        self.save()

    @staticmethod
    def extract_error_code(violation_msg: str) -> str:
        m = re.search(r"\[([A-Z0-9_]+)\]", violation_msg)
        return m.group(1) if m else "GENERIC_VIOLATION"

    def distill_from_violations(self, domain: str, context: str, violations: List[str]) -> List[EvolutionRule]:
        """Critic step: converts raw engine violations into reusable semantic rules."""
        learned: List[EvolutionRule] = []
        now = datetime.now(timezone.utc).isoformat()
        for v in violations:
            code = self.extract_error_code(v)
            rule_id = f"{domain}:{code}"
            if rule_id in self.rules:
                self.rules[rule_id].hits += 1
                learned.append(self.rules[rule_id])
            else:
                constraint = ERROR_TO_CONSTRAINT.get(
                    code,
                    f"Avoid triggering {code}: {v}",
                )
                rule = EvolutionRule(
                    rule_id=rule_id,
                    domain=domain,
                    error_code=code,
                    context=context[:140],
                    failure_pattern=v[:220],
                    constraint=constraint,
                    hits=1,
                    created_at=now,
                )
                self.rules[rule_id] = rule
                learned.append(rule)
        if learned:
            self.save()
        return learned

    def retrieve_rules(self, domain: str, top_k: int = 10) -> List[EvolutionRule]:
        matching = [r for r in self.rules.values() if r.domain == domain]
        matching.sort(key=lambda r: (-r.hits, r.rule_id))
        return matching[:top_k]

    def format_prompt_constraints(self, domain: str, top_k: int = 10) -> str:
        rules = self.retrieve_rules(domain, top_k=top_k)
        if not rules:
            return "(No prior evolved constraints yet.)"
        lines = [f"- [{r.error_code} | hits={r.hits}] {r.constraint}" for r in rules]
        return "\n".join(lines)
