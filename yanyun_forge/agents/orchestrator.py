"""YanyunForge Agent Hub Orchestrator — unified entry for PCG, QA, Asset & Build tools."""

from __future__ import annotations

from typing import Any, Dict

from yanyun_forge.agents.pcg_agent import PcgEvolutionAgent, PcgGenerationReport
from yanyun_forge.agents.qa_agent import QaEvolutionAgent, QaEpisodeReport
from yanyun_forge.config import ForgeConfig
from yanyun_forge.llm_client import OpenLuxClient
from yanyun_forge.memory.evolution_memory import EvolutionMemory
from yanyun_forge.memory.policy_engine import QaPolicyEngine
from yanyun_forge.memory.skill_library import SkillLibrary
from yanyun_forge.unity_bridge import UnityBridgeClient


class YanyunForgeOrchestrator:
    def __init__(self, cfg: ForgeConfig | None = None, offline: bool = False):
        self.cfg = cfg or ForgeConfig.load()
        self.llm = OpenLuxClient(self.cfg, offline=offline)
        self.unity = UnityBridgeClient(self.cfg)
        self.memory = EvolutionMemory(self.cfg.data_dir / "evolution_memory.json")
        self.policy = QaPolicyEngine(self.cfg.data_dir / "qa_policy.json")
        self.skills = SkillLibrary(self.cfg.data_dir / "skill_library.json")
        self.pcg_agent = PcgEvolutionAgent(self.llm, self.memory, self.skills, self.unity)
        self.qa_agent = QaEvolutionAgent(self.memory, self.policy, self.skills, self.unity)

    def status_snapshot(self) -> Dict[str, Any]:
        return {
            "model": self.cfg.model,
            "llm_live": self.llm.is_live,
            "unity_bridge_live": self.unity.is_live_editor_available(),
            "memory_rules_count": len(self.memory.rules),
            "skill_templates_count": len(self.skills.skills),
            "qa_policy_total_steps": self.policy.total_steps,
            "qa_spatial_coverage": round(self.policy.spatial_coverage_ratio(), 4),
            "tokens_used_session": self.llm.total_tokens_used(),
        }

    def generate_chapter(
        self,
        prompt: str,
        chapter_id: str = "ch_forge_01",
        apply_to_unity: bool = False,
        save_scene: bool = False,
    ) -> PcgGenerationReport:
        return self.pcg_agent.generate_chapter(
            user_request=prompt,
            chapter_id=chapter_id,
            use_memory=True,
            max_retries=3,
            apply_to_unity=apply_to_unity,
            save_scene=save_scene,
        )

    def run_qa_self_evolving(self, steps_budget: int = 24, seed: int = 42) -> QaEpisodeReport:
        return self.qa_agent.run_episode(policy_name="self_evolving", steps_budget=steps_budget, seed=seed)
