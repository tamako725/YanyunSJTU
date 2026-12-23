"""Unit and integration tests for YanyunForge Agent Hub core systems."""

from pathlib import Path

from yanyun_forge.agents.pcg_agent import PcgEvolutionAgent
from yanyun_forge.agents.qa_agent import QaEvolutionAgent
from yanyun_forge.config import ForgeConfig
from yanyun_forge.llm_client import OpenLuxClient
from yanyun_forge.memory.evolution_memory import EvolutionMemory
from yanyun_forge.memory.policy_engine import QaPolicyEngine
from yanyun_forge.memory.skill_library import SkillLibrary
from yanyun_forge.schemas import (
    ChapterRecipe,
    PcgBuildingSpec,
    PcgNpcSpec,
    PcgPoiSpec,
    PcgQuestNodeSpec,
    validate_chapter_recipe_local,
)


def test_recipe_validator_detects_lake_overlap_and_cycle():
    bad = ChapterRecipe(
        chapterId="bad_ch",
        title="Bad Chapter",
        buildings=[PcgBuildingSpec(id="b1", name="WetPavilion", x=-20.0, z=0.0, width=10.0, depth=10.0)],
        npcs=[PcgNpcSpec(id="n1", name="Npc", x=-20.0, z=0.0)],
        pois=[PcgPoiSpec(id="p1", name="Clue", x=-70.0, z=20.0)],
        questNodes=[
            PcgQuestNodeSpec(id="q1", title="A", targetPoiId="p1", prerequisites=["q2"]),
            PcgQuestNodeSpec(id="q2", title="B", targetPoiId="p_missing", prerequisites=["q1"]),
        ],
    )
    violations = validate_chapter_recipe_local(bad)
    codes = " ".join(violations)
    assert "PCG_LAKE_OVERLAP" in codes
    assert "PCG_NPC_IN_WATER" in codes
    assert "QUEST_MISSING_POI" in codes
    assert "QUEST_DAG_CYCLE" in codes


def test_memory_evolution_distills_and_retrieves(tmp_path: Path):
    mem = EvolutionMemory(tmp_path / "mem.json")
    rules = mem.distill_from_violations(
        "pcg",
        "lake test",
        ["[PCG_LAKE_OVERLAP] Building 'b1' overlaps lake", "[QUEST_DAG_CYCLE] Cycle detected"],
    )
    assert len(rules) == 2
    mem2 = EvolutionMemory(tmp_path / "mem.json")
    retrieved = mem2.retrieve_rules("pcg", top_k=5)
    assert len(retrieved) == 2
    assert any(r.error_code == "PCG_LAKE_OVERLAP" for r in retrieved)


def test_pcg_offline_self_evolution_improves_pass_at_1(tmp_path: Path):
    cfg = ForgeConfig.load()
    llm = OpenLuxClient(cfg, offline=True)
    mem = EvolutionMemory(tmp_path / "mem.json")
    skills = SkillLibrary(tmp_path / "skills.json")
    agent = PcgEvolutionAgent(llm, mem, skills)

    # Round 1: cold start fails attempt 1 (lake overlap), learns rule, succeeds on retry
    r1 = agent.generate_chapter("在思源湖西侧建亭台", "ch_r1", use_memory=True, max_retries=3)
    assert r1.pass_at_1 is False
    assert r1.final_passed is True
    assert "pcg:PCG_LAKE_OVERLAP" in r1.learned_rule_ids

    # Round 2: with evolved memory, passes on attempt 1!
    r2 = agent.generate_chapter("在思源湖西侧建书阁", "ch_r2", use_memory=True, max_retries=3)
    assert r2.pass_at_1 is True
    assert r2.final_passed is True
    assert r2.attempts == 1


def test_qa_self_evolving_outperforms_fixed_patrol(tmp_path: Path):
    mem = EvolutionMemory(tmp_path / "mem.json")
    pol = QaPolicyEngine(tmp_path / "pol.json")
    skills = SkillLibrary(tmp_path / "skills.json")
    qa = QaEvolutionAgent(mem, pol, skills)

    fixed = qa.run_episode(policy_name="fixed_patrol", steps_budget=24, seed=42)
    evolved = qa.run_episode(policy_name="self_evolving", steps_budget=24, seed=42)

    assert evolved.detection_rate > fixed.detection_rate
    assert evolved.detection_rate >= 0.8
    assert len(skills.list_by_domain("qa_regression")) >= 4
