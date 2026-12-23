"""Real Multi-Round PCG Self-Evolution Experiment using OpenLux gpt-6-luna + Unity Batchmode.

Compares Round 1 (Cold-Start, 0 evolved rules) -> Round 5 (Evolved Constraint Memory + Skill Library)
on 5 challenging SJTU Minhang Campus chapter expansion tasks.
All metrics are measured from real LLM + validator executions (zero fabricated numbers).
"""

from __future__ import annotations

import json
from dataclasses import asdict
from pathlib import Path
import sys

ROOT = Path(__file__).resolve().parent.parent
sys.path.insert(0, str(ROOT))

from yanyun_forge.agents.pcg_agent import PcgEvolutionAgent
from yanyun_forge.config import ForgeConfig
from yanyun_forge.llm_client import OpenLuxClient
from yanyun_forge.memory.evolution_memory import EvolutionMemory
from yanyun_forge.memory.skill_library import SkillLibrary
from yanyun_forge.unity_bridge import UnityBridgeClient


# Intentionally challenging prompts near Siyuan Lake & campus boundaries without giving raw coordinates
BENCHMARK_PROMPTS = [
    (
        "ch_exp_r1_lake_gate",
        "在思源湖畔附近新增『老校门残影』支线残章：包含2座可入内亭台（思源西亭、饮水书阁）、2名交大书生NPC对话、2处线索采集POI与2步递进任务链。",
    ),
    (
        "ch_exp_r2_nanyang_echo",
        "在思源湖正南至南洋广场一带新增『南洋钟声』残章：包含2座可入内建筑（钟楼小院、碑林斋）、2名NPC、3处探索POI与3步有前置依赖的任务链。",
    ),
    (
        "ch_exp_r3_library_secret",
        "在主馆与包图北侧新增『藏书密卷』支线：包含2座可入内楼阁（古籍分阁、静思堂）、2名守阁NPC、3处残卷线索POI与严格无环的3步任务链。",
    ),
    (
        "ch_exp_r4_east_courtyard",
        "在东上中下院东侧林荫道旁新增『墨竹书院』残章：包含2座可入内院落（墨竹轩、听雨楼）、2名教习NPC、3处交互POI与3步任务链。",
    ),
    (
        "ch_exp_r5_west_stadium",
        "在光明体育场西侧空地新增『演武校场』奇遇残章：包含2座可入内武馆建筑（演武厅、兵器库）、2名武师NPC、3处试炼POI与3步任务链。",
    ),
]


def main() -> None:
    cfg = ForgeConfig.load()
    exp_dir = cfg.runs_dir / "pcg_evolution"
    exp_dir.mkdir(parents=True, exist_ok=True)

    llm = OpenLuxClient(cfg, offline=False)
    unity = UnityBridgeClient(cfg)

    # Fresh memory & skill store for clean Round 1 -> Round 5 measurement
    mem = EvolutionMemory(exp_dir / "exp_memory.json")
    mem.clear()
    skills = SkillLibrary(exp_dir / "exp_skills.json")
    skills.skills.clear()
    skills.save()

    agent = PcgEvolutionAgent(llm, mem, skills, unity)

    results = []
    for idx, (chapter_id, prompt) in enumerate(BENCHMARK_PROMPTS, start=1):
        rules_before = len(mem.rules)
        skills_before = len(skills.skills)
        # Apply final Round 5 recipe to real Unity -batchmode to prove end-to-end scene execution
        apply_unity = idx == len(BENCHMARK_PROMPTS)
        rep = agent.generate_chapter(
            user_request=prompt,
            chapter_id=chapter_id,
            use_memory=True,
            max_retries=3,
            apply_to_unity=apply_unity,
            save_scene=False,
        )
        row = {
            "round": idx,
            "chapter_id": chapter_id,
            "rules_before": rules_before,
            "rules_after": len(mem.rules),
            "skills_before": skills_before,
            "skills_after": len(skills.skills),
            "pass_at_1": rep.pass_at_1,
            "final_passed": rep.final_passed,
            "attempts": rep.attempts,
            "first_attempt_violation_count": len(rep.first_attempt_violations),
            "first_attempt_violations": rep.first_attempt_violations,
            "learned_rule_ids": rep.learned_rule_ids,
            "tokens_used": rep.tokens_used,
            "unity_applied": rep.unity_applied,
            "unity_created_objects": rep.unity_created_objects,
        }
        results.append(row)
        print(
            f"[Round {idx}] {chapter_id} | rules={rules_before}->{len(mem.rules)} | "
            f"Pass@1={rep.pass_at_1} | Final={rep.final_passed} | Attempts={rep.attempts} | "
            f"Tokens={rep.tokens_used} | UnityApplied={rep.unity_applied}({rep.unity_created_objects} objs)"
        )

    summary = {
        "model": cfg.model,
        "llm_live": llm.is_live,
        "total_rounds": len(results),
        "pass_at_1_count": sum(1 for r in results if r["pass_at_1"]),
        "final_passed_count": sum(1 for r in results if r["final_passed"]),
        "avg_attempts": round(sum(r["attempts"] for r in results) / len(results), 2),
        "total_tokens": sum(r["tokens_used"] for r in results),
        "final_evolved_rules": [r.model_dump() for r in mem.rules.values()],
        "rounds": results,
    }
    out_path = exp_dir / "pcg_evolution_results.json"
    out_path.write_text(json.dumps(summary, ensure_ascii=False, indent=2), encoding="utf-8")
    print(f"\nSaved PCG evolution results -> {out_path}")


if __name__ == "__main__":
    main()
