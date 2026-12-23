"""Generate real benchmark charts from verified PCG & QA self-evolution JSON results."""

from __future__ import annotations

import json
from pathlib import Path

import matplotlib
matplotlib.use("Agg")
import matplotlib.pyplot as plt


def main() -> None:
    root = Path(__file__).resolve().parent.parent
    runs = root / "runs"
    charts_dir = runs / "charts"
    charts_dir.mkdir(parents=True, exist_ok=True)

    # 1. PCG Self-Evolution Chart
    pcg_path = runs / "pcg_evolution" / "pcg_evolution_results.json"
    if pcg_path.exists():
        data = json.loads(pcg_path.read_text(encoding="utf-8"))
        rounds = [r["round"] for r in data["rounds"]]
        attempts = [r["attempts"] for r in data["rounds"]]
        violations = [r["first_attempt_violation_count"] for r in data["rounds"]]
        rules_after = [r["rules_after"] for r in data["rounds"]]

        fig, ax1 = plt.subplots(figsize=(7.5, 4.2), dpi=140)
        ax1.plot(rounds, attempts, marker="o", linewidth=2.2, label="Attempts to Pass", color="#2f81f7")
        ax1.plot(rounds, violations, marker="s", linewidth=2.2, label="Attempt-1 Violations", color="#f85149")
        ax1.set_xlabel("Evolution Round")
        ax1.set_ylabel("Count")
        ax1.set_xticks(rounds)
        ax1.set_ylim(bottom=0)
        ax1.grid(alpha=0.25)

        ax2 = ax1.twinx()
        ax2.bar(rounds, rules_after, alpha=0.22, color="#3fb950", width=0.45, label="Evolved Memory Rules")
        ax2.set_ylabel("Accumulated Semantic Rules")
        ax2.set_ylim(bottom=0)

        plt.title(f"PCG Self-Evolution ({data.get('model', 'gpt-6-luna')}) — Round 1 to {len(rounds)}")
        lines1, labels1 = ax1.get_legend_handles_labels()
        lines2, labels2 = ax2.get_legend_handles_labels()
        ax1.legend(lines1 + lines2, labels1 + labels2, loc="upper right")
        fig.tight_layout()
        fig.savefig(charts_dir / "pcg_evolution_curve.png")
        plt.close(fig)

    # 2. QA Policy Comparison Chart
    qa_path = runs / "qa_evolution" / "qa_evolution_results.json"
    if qa_path.exists():
        data = json.loads(qa_path.read_text(encoding="utf-8"))
        policies = data["policies"]
        labels = ["Fixed Patrol\n(Baseline)", "Random Explore\n(Fuzzing)", "Self-Evolving QA\n(UCB1 + Heatmap)"]
        keys = ["fixed_patrol", "random_explore", "self_evolving"]
        det_rates = [policies[k]["avg_detection_rate"] * 100.0 for k in keys]
        colors = ["#8b949e", "#d29922", "#3fb950"]

        fig, ax = plt.subplots(figsize=(7.2, 4.2), dpi=140)
        bars = ax.bar(labels, det_rates, color=colors, width=0.52)
        ax.set_ylabel("5-Fault Detection Rate (%)")
        ax.set_ylim(0, 112)
        ax.grid(axis="y", alpha=0.25)
        for bar, val in zip(bars, det_rates):
            ax.text(bar.get_x() + bar.get_width() / 2, val + 2.5, f"{val:.1f}%", ha="center", fontweight="bold")
        plt.title("QA Agent Self-Evolution Benchmark (5 Rounds x 24 Steps)")
        fig.tight_layout()
        fig.savefig(charts_dir / "qa_policy_comparison.png")
        plt.close(fig)

    print(f"Charts generated in {charts_dir}")


if __name__ == "__main__":
    main()
