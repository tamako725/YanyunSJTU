"""Layer 3 Self-Evolution: Voyager-style Skill & Regression Library."""

from __future__ import annotations

import json
from pathlib import Path
from typing import Dict, List

from yanyun_forge.schemas import SkillTemplate


class SkillLibrary:
    """Stores verified PCG chapter blueprints and QA bug-reproduction regression suites."""

    def __init__(self, storage_path: Path):
        self.storage_path = storage_path
        self.skills: Dict[str, SkillTemplate] = {}
        self.load()

    def load(self) -> None:
        if self.storage_path.exists():
            raw = json.loads(self.storage_path.read_text(encoding="utf-8"))
            self.skills = {s["skill_id"]: SkillTemplate(**s) for s in raw.get("skills", [])}

    def save(self) -> None:
        self.storage_path.parent.mkdir(parents=True, exist_ok=True)
        payload = {"skills": [s.model_dump() for s in self.skills.values()]}
        self.storage_path.write_text(json.dumps(payload, ensure_ascii=False, indent=2), encoding="utf-8")

    def register(self, skill: SkillTemplate) -> None:
        if skill.skill_id in self.skills:
            existing = self.skills[skill.skill_id]
            skill.usage_count = existing.usage_count + 1
        self.skills[skill.skill_id] = skill
        self.save()

    def list_by_domain(self, domain: str) -> List[SkillTemplate]:
        items = [s for s in self.skills.values() if s.domain == domain]
        items.sort(key=lambda s: (-s.verified_score, -s.usage_count, s.skill_id))
        return items

    def retrieve_few_shot(self, domain: str, top_k: int = 2) -> List[SkillTemplate]:
        return self.list_by_domain(domain)[:top_k]
