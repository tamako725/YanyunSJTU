"""Layer 2 Self-Evolution: UCB1 Bandit + Spatial Risk Heatmap for QA Exploration Policy."""

from __future__ import annotations

import json
import math
from dataclasses import dataclass, field
from pathlib import Path
from typing import Dict, List, Tuple

from yanyun_forge.schemas import CAMPUS_MAX_X, CAMPUS_MAX_Z, CAMPUS_MIN_X, CAMPUS_MIN_Z


QA_ACTIONS = [
    "patrol_poi",
    "rooftop_boundary_probe",
    "out_of_order_pickup_probe",
    "npc_grounding_probe",
    "navmesh_gap_probe",
    "collider_integrity_probe",
]


@dataclass
class BanditArm:
    pulls: int = 0
    total_reward: float = 0.0

    @property
    def mean_reward(self) -> float:
        return self.total_reward / self.pulls if self.pulls > 0 else 0.0


class QaPolicyEngine:
    """Coverage-Guided + UCB1 Multi-Armed Bandit policy for Self-Evolving QA Agent.

    Evolves both:
      1. Spatial Risk Heatmap (14x12 campus grid tracking visits & discovered anomalies)
      2. Action-Zone UCB1 weights prioritizing high-yield bug-hunting strategies
    """

    def __init__(self, storage_path: Path, grid_cols: int = 14, grid_rows: int = 12, exploration_c: float = 1.4):
        self.storage_path = storage_path
        self.grid_cols = grid_cols
        self.grid_rows = grid_rows
        self.exploration_c = exploration_c
        self.total_steps = 0
        self.arms: Dict[str, BanditArm] = {a: BanditArm() for a in QA_ACTIONS}
        self.visit_grid: List[List[int]] = [[0] * grid_cols for _ in range(grid_rows)]
        self.anomaly_grid: List[List[int]] = [[0] * grid_cols for _ in range(grid_rows)]
        self.zone_risk: Dict[str, float] = {}
        self.load()

    def load(self) -> None:
        if not self.storage_path.exists():
            return
        data = json.loads(self.storage_path.read_text(encoding="utf-8"))
        self.total_steps = data.get("total_steps", 0)
        for name, raw in data.get("arms", {}).items():
            self.arms[name] = BanditArm(pulls=raw.get("pulls", 0), total_reward=raw.get("total_reward", 0.0))
        if "visit_grid" in data:
            self.visit_grid = data["visit_grid"]
        if "anomaly_grid" in data:
            self.anomaly_grid = data["anomaly_grid"]
        self.zone_risk = data.get("zone_risk", {})

    def save(self) -> None:
        self.storage_path.parent.mkdir(parents=True, exist_ok=True)
        payload = {
            "total_steps": self.total_steps,
            "arms": {k: {"pulls": v.pulls, "total_reward": round(v.total_reward, 4)} for k, v in self.arms.items()},
            "visit_grid": self.visit_grid,
            "anomaly_grid": self.anomaly_grid,
            "zone_risk": self.zone_risk,
        }
        self.storage_path.write_text(json.dumps(payload, ensure_ascii=False, indent=2), encoding="utf-8")

    def reset(self) -> None:
        self.total_steps = 0
        self.arms = {a: BanditArm() for a in QA_ACTIONS}
        self.visit_grid = [[0] * self.grid_cols for _ in range(self.grid_rows)]
        self.anomaly_grid = [[0] * self.grid_cols for _ in range(self.grid_rows)]
        self.zone_risk = {}
        self.save()

    def world_to_cell(self, x: float, z: float) -> Tuple[int, int]:
        nx = (x - CAMPUS_MIN_X) / max(1.0, CAMPUS_MAX_X - CAMPUS_MIN_X)
        nz = (z - CAMPUS_MIN_Z) / max(1.0, CAMPUS_MAX_Z - CAMPUS_MIN_Z)
        col = min(self.grid_cols - 1, max(0, int(nx * self.grid_cols)))
        row = min(self.grid_rows - 1, max(0, int(nz * self.grid_rows)))
        return row, col

    def select_action_ucb1(self) -> str:
        """Selects the next QA probe action using UCB1."""
        for name, arm in self.arms.items():
            if arm.pulls == 0:
                return name
        log_n = math.log(max(2, self.total_steps + 1))
        best_action = QA_ACTIONS[0]
        best_score = -1e9
        for name, arm in self.arms.items():
            score = arm.mean_reward + self.exploration_c * math.sqrt(log_n / arm.pulls)
            if score > best_score:
                best_score = score
                best_action = name
        return best_action

    def update(self, action: str, x: float, z: float, new_bug_found: bool, new_cell_covered: bool) -> float:
        """Updates UCB1 arm statistics and spatial heatmap after a probe step."""
        self.total_steps += 1
        row, col = self.world_to_cell(x, z)
        self.visit_grid[row][col] += 1
        if new_bug_found:
            self.anomaly_grid[row][col] += 1

        reward = (1.0 if new_bug_found else 0.0) + (0.25 if new_cell_covered else 0.0)
        arm = self.arms.setdefault(action, BanditArm())
        arm.pulls += 1
        arm.total_reward += reward

        cell_key = f"{row},{col}"
        self.zone_risk[cell_key] = round(self.zone_risk.get(cell_key, 0.0) + reward, 3)
        return reward

    def spatial_coverage_ratio(self) -> float:
        visited = sum(1 for r in self.visit_grid for v in r if v > 0)
        return visited / float(self.grid_cols * self.grid_rows)
