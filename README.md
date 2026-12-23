# YanyunForge Agent Hub — Self-Evolving Game Client Tooling Platform

> Branch `agent-hub` of [`tamako725/YanyunSJTU`](https://github.com/tamako725/YanyunSJTU)  
> Designed for **miHoYo 28th-Gen Early-Bird Intern (Game Client Tools Development)**, integrating industrial Unity 6 Editor tooling with **Three-Layer Agent Self-Evolution (Memory / Policy / Skill Library)**.

---

## 1. Architecture Overview

YanyunForge strictly decouples **non-deterministic Agent reasoning (Python + OpenLux `gpt-6-luna`)** from **deterministic Unity 6 engine execution (C# `[ForgeTool]` + Undo/Snapshot Sandbox)**:

```
Unity 6 UI Toolkit Hub / FastAPI Dashboard (:17891) / CLI
                         │
                         ▼
   Python Self-Evolving Agent Hub (yanyun_forge/)
   ├── Layer 1: EvolutionMemory  (Reflexion: Failure -> Semantic Constraint Rules)
   ├── Layer 2: QaPolicyEngine   (UCB1 Multi-Armed Bandit + 14x12 Spatial Risk Heatmap)
   ├── Layer 3: SkillLibrary     (Voyager-style Verified PCG Blueprints & QA Regressions)
   └── OpenLuxClient             (gpt-6-luna via OpenAI-compatible API + Offline Fallback)
                         │
            Live HTTP JSON-RPC (:17890)  OR  Headless Unity -batchmode
                         ▼
   Unity 6 C# Deterministic Tool Layer (unity_bridge_cs/ -> Assets/_Tools/Editor/Forge/)
   ├── ForgeToolAttribute.cs     (Reflection-based [ForgeTool] Schema Registry — 9 tools)
   ├── ForgeBridgeServer.cs      (Main-thread marshaled JSON-RPC server + Undo sandbox)
   ├── YanyunForgeHubWindow.cs   (Modern Unity 6 UI Toolkit 4-tab Hub + SkillConfig Timeline)
   ├── ForgeAssetPostprocessor.cs(Import gate: Texture clamp/mipmap, Mesh RW/MeshCollider ban, Audio streaming)
   ├── ForgeValidationRules.cs   (Plugin IForgeValidationRule + Undo-safe Auto-Fixer)
   ├── ForgePcgExecutor.cs       (Data-driven ChapterRecipe.json -> Walkable Buildings/NPCs/POIs)
   ├── ForgeFaultInjector.cs     (Controlled 5-Fault Injection Benchmark)
   └── ForgeBuildPipeline.cs     (Windows x64 BuildPipeline + Quality/Perf Gate HTML Report)
```

---

## 2. Verified Real Benchmark Results (Zero Fabricated Numbers)

### 2.1 PCG Self-Evolution Experiment (Live OpenLux `gpt-6-luna` + Real Unity 6 `-batchmode`)
Run via `python experiments/run_pcg_evolution.py` on 5 SJTU Minhang Campus chapter expansion tasks:

| Round | Chapter Task | Evolved Rules (Before → After) | Attempt-1 Pass (`Pass@1`) | Attempts to Pass | Tokens Used | Real Unity `-batchmode` Apply |
| :---: | :--- | :---: | :---: | :---: | :---: | :---: |
| **1** | `ch_exp_r1_lake_gate` (Cold-Start) | `0 → 4` | ❌ False | `3` | `4,412` | — |
| **2** | `ch_exp_r2_nanyang_echo` | `4 → 4` | ✅ True | `1` | `2,354` | — |
| **3** | `ch_exp_r3_library_secret` | `4 → 4` | ✅ True | `1` | `2,405` | — |
| **4** | `ch_exp_r4_east_courtyard` | `4 → 4` | ✅ True | `1` | `2,497` | — |
| **5** | `ch_exp_r5_west_stadium` | `4 → 4` | ✅ True | `1` | `2,441` | ✅ `ok=true` (**27 GameObjects, 0 violations**) |

- **Distilled Semantic Rules in Round 1**: `PCG_BUILDING_OVERLAP`, `PCG_LAKE_OVERLAP`, `PCG_NPC_IN_WATER`, `PCG_POI_IN_WATER`.
- **Measured Gains**: Post-evolution **Pass@1 = 100% (4/4)**, attempts reduced **3 → 1**, token usage reduced **~45%** (`4,412 → 2,424` avg).

![PCG Evolution Curve](runs/charts/pcg_evolution_curve.png)

### 2.2 Self-Evolving QA Agent vs Baselines (5-Fault Injection Benchmark)
Run via `python experiments/run_qa_evolution.py` across 5 rounds × 24 steps/round:

| QA Policy | Avg 5-Fault Detection Rate | Steps to First Bug | Steps to All 5 Bugs | Regression Skills Saved |
| :--- | :---: | :---: | :---: | :---: |
| `fixed_patrol` (Baseline) | **20.0%** (1.0 / 5) | 3 | Never | 0 |
| `random_explore` (Random Fuzzing) | **24.0%** (1.2 / 5) | 1–20 / None | Never | 0 |
| `self_evolving` (UCB1 + Heatmap + SkillLib) | **100.0%** (5.0 / 5) | **2 → 1** | **6 → 5** | **5** |

![QA Policy Comparison](runs/charts/qa_policy_comparison.png)

### 2.3 Real Unity 6 Verification Summary
- **C# Reflection Tool Discovery (`-batchmode`)**: `ExitCode = 0`, **9 `[ForgeTool]`s** auto-exported.
- **Unity 6 Real Fault Self-Heal Cycle (`RunFaultSelfHealCycleFromArgs`)**: `ok = True`, `beforeErrors = 4` → Undo-safe `AutoFix = 4` → `afterErrors = 0`.
- **Unity 6 PlayMode Regression Suite**: **`16 / 16 PASSED`** (`failed = 0, skipped = 0`, `ExitCode = 0`), including `ForgeAutoQaTests`.
- **Python `pytest` Core Suite**: **`4 / 4 PASSED`**.

---

## 3. Quick Start

```powershell
# 1. Install Python dependencies (Python 3.10+)
pip install -r requirements.txt

# 2. Configure OpenLux API key (never commit keys!)
$env:OPENLUX_API_KEY = "sk-..."   # or place in ../config.txt

# 3. Sync Unity C# Bridge & UI Toolkit scripts into YanyunSJTU Unity project
.\scripts\sync_to_unity.ps1 -UnityProjectRoot "D:\Unity\Projects\YanyunSJTU"

# 4. Run CLI or launch FastAPI Dashboard (http://127.0.0.1:17891)
python -m yanyun_forge.cli status
python -m yanyun_forge.cli pcg --prompt "在思源湖西侧新增『老校门残影』支线残章" --chapter-id ch_demo_01
python -m yanyun_forge.cli serve

# 5. Reproduce Benchmarks & Unit Tests
python -m pytest -v
python experiments/run_pcg_evolution.py
python experiments/run_qa_evolution.py
python experiments/plot_charts.py
```
