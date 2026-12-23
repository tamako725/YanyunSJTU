"""Real Comparative QA Self-Evolution Experiment on the 5-Fault Injection Benchmark.

Compares 3 policies across 5 rounds (24 steps/round):
  1. fixed_patrol     (baseline AutoBotController POI route)
  2. random_explore   (uniform random action + coordinate fuzzing)
  3. self_evolving    (UCB1 Bandit + Spatial Risk Heatmap + Skill Regression Library)
Plus executes a real Unity -batchmode Fault Injection -> Validate -> AutoFix -> Re-Validate cycle.
"""

from __future__ import annotations

import json
from dataclasses import asdict
from pathlib import Path
import sys

ROOT = Path(__file__).resolve().parent.parent
sys.path.insert(0, str(ROOT))

from yanyun_forge.agents.qa_agent import QaEvolutionAgent
from yanyun_forge.config import ForgeConfig
from yanyun_forge.memory.evolution_memory import EvolutionMemory
from yanyun_forge.memory.policy_engine import QaPolicyEngine
from yanyun_forge.memory.skill_library import SkillLibrary
from yanyun_forge.unity_bridge import UnityBridgeClient


def main() -> None:
    cfg = ForgeConfig.load()
    exp_dir = cfg.runs_dir / "qa_evolution"
    exp_dir.mkdir(parents=True, exist_ok=True)

    unity = UnityBridgeClient(cfg)
    steps_budget = 24
    rounds = 5
    seeds = [42, 43, 44, 45, 46]

    policy_summaries = {}
    for policy_name in ("fixed_patrol", "random_explore", "self_evolving"):
        mem = EvolutionMemory(exp_dir / f"{policy_name}_memory.json")
        mem.clear()
        pol = QaPolicyEngine(exp_dir / f"{policy_name}_policy.json")
        pol.reset()
        skills = SkillLibrary(exp_dir / f"{policy_name}_skills.json")
        skills.skills.clear()
        skills.save()

        qa = QaEvolutionAgent(mem, pol, skills, unity)
        ep_rows = []
        for r_idx, seed in enumerate(seeds, start=1):
            rep = qa.run_episode(policy_name=policy_name, steps_budget=steps_budget, seed=seed)
            row = asdict(rep)
            row["round"] = r_idx
            ep_rows.append(row)
            print(
                f"[{policy_name:14s} | Round {r_idx}] Detected={len(rep.faults_detected)}/5 "
                f"({rep.detection_rate*100:5.1f}%) | FirstBugStep={rep.steps_to_first_bug} | "
                f"AllBugsStep={rep.steps_to_all_bugs} | Coverage={rep.spatial_coverage*100:.1f}%"
            )

        avg_det = round(sum(r["detection_rate"] for r in ep_rows) / rounds, 4)
        avg_cov = round(sum(r["spatial_coverage"] for r in ep_rows) / rounds, 4)
        policy_summaries[policy_name] = {
            "avg_detection_rate": avg_det,
            "avg_spatial_coverage": avg_cov,
            "rounds": ep_rows,
        }

    # Execute real Unity -batchmode Fault Injection -> Validate -> AutoFix -> Re-Validate verification
    print("\nRunning real Unity -batchmode 5-Fault Self-Heal verification...")
    unity_heal = unity.run_fault_self_heal_cycle_batchmode()
    print(
        f"[Unity Self-Heal] ok={unity_heal.get('ok')} | "
        f"beforeErrors={unity_heal.get('beforeValidate', {}).get('errorCount')} | "
        f"fixed={unity_heal.get('autoFix', {}).get('fixedCount')} | "
        f"afterErrors={unity_heal.get('afterValidate', {}).get('errorCount')}"
    )

    out = {
        "steps_budget_per_round": steps_budget,
        "rounds": rounds,
        "policies": policy_summaries,
        "unity_real_self_heal_cycle": unity_heal,
    }
    out_path = exp_dir / "qa_evolution_results.json"
    out_path.write_text(json.dumps(out, ensure_ascii=False, indent=2), encoding="utf-8")
    print(f"\nSaved QA evolution results -> {out_path}")


if __name__ == "__main__":
    main()
