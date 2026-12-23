"""Self-Evolving PCG Chapter & Map Expansion Agent."""

from __future__ import annotations

import json
from dataclasses import dataclass, field
from typing import Any, Dict, List, Optional

from yanyun_forge.llm_client import OpenLuxClient
from yanyun_forge.memory.evolution_memory import EvolutionMemory
from yanyun_forge.memory.skill_library import SkillLibrary
from yanyun_forge.schemas import (
    ChapterRecipe,
    PcgBuildingSpec,
    PcgNpcSpec,
    PcgPoiSpec,
    PcgQuestNodeSpec,
    SkillTemplate,
    validate_chapter_recipe_local,
)
from yanyun_forge.unity_bridge import UnityBridgeClient


PCG_SYSTEM_PROMPT = """You are the YanyunForge PCG Level & Quest Architect for a Unity 6 Wuxia open-world game set on SJTU Minhang Campus.
Output ONLY a single valid JSON object matching this exact schema (no markdown explanation):
{
  "chapterId": "snake_case_id",
  "title": "Chinese chapter title",
  "zone": "ZoneA_NanyangPlaza | ZoneB_SiyuanLake | ZoneC_MainLibrary | ZoneD_StargazingRooftop",
  "buildings": [
    {"id": "b1", "name": "BuildingName", "x": -72.0, "z": 10.0, "width": 12.0, "depth": 10.0, "height": 6.0, "enterable": true, "style": "pavilion"}
  ],
  "npcs": [
    {"id": "n1", "name": "NpcName", "x": -65.0, "z": 4.0, "dialogue": "Short Wuxia line"}
  ],
  "pois": [
    {"id": "p1", "name": "PoiName", "poiType": "Collectible | Interactable | Seal | Oddity", "x": -70.0, "z": 10.0, "note": "Clue"}
  ],
  "questNodes": [
    {"id": "q1", "title": "Step 1", "targetPoiId": "p1", "prerequisites": []}
  ]
}
"""


@dataclass
class PcgGenerationReport:
    prompt: str
    chapter_id: str
    pass_at_1: bool
    final_passed: bool
    attempts: int
    first_attempt_violations: List[str] = field(default_factory=list)
    final_violations: List[str] = field(default_factory=list)
    learned_rule_ids: List[str] = field(default_factory=list)
    tokens_used: int = 0
    unity_applied: bool = False
    unity_created_objects: int = 0
    recipe: Optional[Dict[str, Any]] = None


class PcgEvolutionAgent:
    """Generates playable ChapterRecipes and evolves spatial/DAG constraints across failures."""

    def __init__(
        self,
        llm: OpenLuxClient,
        memory: EvolutionMemory,
        skills: SkillLibrary,
        unity: Optional[UnityBridgeClient] = None,
    ):
        self.llm = llm
        self.memory = memory
        self.skills = skills
        self.unity = unity

    def generate_chapter(
        self,
        user_request: str,
        chapter_id: str,
        use_memory: bool = True,
        max_retries: int = 3,
        apply_to_unity: bool = False,
        save_scene: bool = False,
    ) -> PcgGenerationReport:
        tokens_before = self.llm.total_tokens_used()
        feedback_history: List[str] = []
        first_violations: List[str] = []
        final_violations: List[str] = []
        learned_ids: List[str] = []
        last_recipe: Optional[ChapterRecipe] = None
        pass_at_1 = False
        final_passed = False
        attempts = 0

        for attempt in range(1, max_retries + 1):
            attempts = attempt
            user_prompt = self._build_prompt(
                user_request=user_request,
                chapter_id=chapter_id,
                use_memory=use_memory,
                feedback_history=feedback_history,
            )
            raw_obj, _ = self.llm.chat_json(PCG_SYSTEM_PROMPT, user_prompt, max_tokens=3072)

            if raw_obj is None:
                recipe = self._offline_synthesize(chapter_id, user_request, attempt, use_memory)
            else:
                try:
                    raw_obj.setdefault("chapterId", chapter_id)
                    recipe = ChapterRecipe(**raw_obj)
                except Exception as exc:
                    violations = [f"[SCHEMA_INVALID] Pydantic parse failed: {exc}"]
                    if attempt == 1:
                        first_violations = violations
                    final_violations = violations
                    feedback_history.append("\n".join(violations))
                    continue

            last_recipe = recipe
            violations = validate_chapter_recipe_local(recipe)

            if attempt == 1:
                first_violations = list(violations)
                pass_at_1 = len(violations) == 0

            if not violations:
                final_violations = []
                final_passed = True
                break

            final_violations = list(violations)
            feedback_history.append("Previous attempt failed validation:\n" + "\n".join(violations))
            if use_memory:
                rules = self.memory.distill_from_violations("pcg", user_request, violations)
                for r in rules:
                    if r.rule_id not in learned_ids:
                        learned_ids.append(r.rule_id)

        unity_applied = False
        unity_created = 0
        if final_passed and last_recipe is not None:
            # Register verified blueprint in Layer 3 Skill Library
            self.skills.register(
                SkillTemplate(
                    skill_id=f"pcg:{last_recipe.chapterId}",
                    domain="pcg_chapter",
                    name=last_recipe.title,
                    description=user_request[:160],
                    tags=[last_recipe.zone, f"bldgs:{len(last_recipe.buildings)}"],
                    payload=last_recipe.model_dump(),
                    verified_score=1.0 if pass_at_1 else 0.85,
                )
            )
            if apply_to_unity and self.unity is not None:
                res = self.unity.call_tool(
                    "pcg.apply_recipe",
                    last_recipe.model_dump(),
                    save_scene=save_scene,
                )
                unity_applied = bool(res.get("ok", False))
                unity_created = int(res.get("createdObjects", 0))

        return PcgGenerationReport(
            prompt=user_request,
            chapter_id=chapter_id,
            pass_at_1=pass_at_1,
            final_passed=final_passed,
            attempts=attempts,
            first_attempt_violations=first_violations,
            final_violations=final_violations,
            learned_rule_ids=learned_ids,
            tokens_used=self.llm.total_tokens_used() - tokens_before,
            unity_applied=unity_applied,
            unity_created_objects=unity_created,
            recipe=last_recipe.model_dump() if last_recipe else None,
        )

    def _build_prompt(
        self,
        user_request: str,
        chapter_id: str,
        use_memory: bool,
        feedback_history: List[str],
    ) -> str:
        parts = [
            f"Target chapterId: {chapter_id}",
            f"Design Requirement: {user_request}",
        ]
        if use_memory:
            evolved = self.memory.format_prompt_constraints("pcg", top_k=10)
            parts.append("Evolved Spatial & Quest Constraints (MUST obey):\n" + evolved)
            examples = self.skills.retrieve_few_shot("pcg_chapter", top_k=1)
            if examples:
                parts.append(
                    "Reference Verified Blueprint Style (do not copy coordinates verbatim):\n"
                    + json.dumps(examples[0].payload, ensure_ascii=False)
                )
        if feedback_history:
            parts.append("Critic Repair Feedback:\n" + "\n\n".join(feedback_history[-2:]))
        parts.append("Return ONLY the ChapterRecipe JSON object.")
        return "\n\n".join(parts)

    def _offline_synthesize(
        self,
        chapter_id: str,
        user_request: str,
        attempt: int,
        use_memory: bool,
    ) -> ChapterRecipe:
        """Deterministic offline fallback when no API key is present."""
        learned_codes = {r.error_code for r in self.memory.retrieve_rules("pcg", top_k=20)} if use_memory else set()
        # Safe coordinates outside lake if lake constraint is known or on retry
        bx = -76.0 if ("PCG_LAKE_OVERLAP" in learned_codes or attempt > 1) else -20.0
        bz = 24.0 if ("PCG_LAKE_OVERLAP" in learned_codes or attempt > 1) else 2.0
        return ChapterRecipe(
            chapterId=chapter_id,
            title=f"残章·{chapter_id}",
            zone="ZoneB_SiyuanLake",
            buildings=[
                PcgBuildingSpec(id="b1", name="思源西亭", x=bx, z=bz, width=10.0, depth=10.0, height=5.5, enterable=True),
                PcgBuildingSpec(id="b2", name="饮水书阁", x=bx - 16.0, z=bz + 4.0, width=10.0, depth=8.0, height=6.0, enterable=True),
            ],
            npcs=[
                PcgNpcSpec(id="n1", name="南洋书生", x=bx + 7.0, z=bz - 4.0, dialogue="少侠，西亭残碑藏着旧校门线索。"),
            ],
            pois=[
                PcgPoiSpec(id="p1", name="残碑拓片", poiType="Collectible", x=bx, z=bz, note="西亭内线索"),
                PcgPoiSpec(id="p2", name="校门旧印", poiType="Interactable", x=bx - 16.0, z=bz + 4.0, note="书阁密匣"),
            ],
            questNodes=[
                PcgQuestNodeSpec(id="q1", title="寻访西亭残碑", targetPoiId="p1", prerequisites=[]),
                PcgQuestNodeSpec(id="q2", title="开启书阁密匣", targetPoiId="p2", prerequisites=["q1"]),
            ],
        )
