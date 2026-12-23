"""Independent Player-Simulation QA Agent (PlayerSimTestAgent).

Strict Separation of Duties (Dual-Agent Architecture behind ONE unified Studio):
  - Authoring Agent (`ReActAgentEngine`): Owns scene/code/quest/CG authoring & mutation tools.
  - Player-Sim Test Agent (`PlayerSimTestAgent`):
      * ZERO access to any scene-modification, spawning, or code-editing tools.
      * ONLY designs pure player-behavior test sequences (walk_to, jump_probe, interact_e,
        inspect_prop, barrier_probe) and evaluates REAL runtime telemetry returned by Unity's
        `InGamePlayerSimRunner`.
      * When real bugs are discovered during simulated playtesting, outputs a structured
        `autofix_prompt` that the unified Studio feeds back to the Authoring Agent for
        closed-loop self-healing and re-verification.
"""

from __future__ import annotations

import json
import time
import uuid
from typing import Any, Dict, List, Optional

from yanyun_forge.llm_client import OpenLuxClient

PLAYER_SIM_PLANNER_PROMPT = """你是《燕云交大》独立【玩家模拟测试 Agent（QA Player-Sim Agent）】。
注意：你与【修改 Agent】完全隔离，你没有任何修改场景、生成物体或改代码的权限。
你会直接收到【用户的原始需求】以及【修改 Agent 声称的改动摘要】。
你的唯一职责是：严格对照【用户的原始需求】，站在真实玩家视角设计一组由 Unity 玩家模拟器执行的实景行为测试步骤（跑图、跳跃、按 [E] 交互、碰撞贴地检查、红墙/空气墙阻挡探测），验收用户需求是否真的在游戏中落地可玩！

严格输出 JSON（不要输出其他文字）：
{
  "test_suite_name": "本轮玩家跑图测试名称",
  "rationale": "简述你作为独立测试员对照用户原始需求重点验收什么（若修改 Agent 根本没改，也要明确指出）",
  "steps": [
    {
      "step_id": "T1",
      "action": "walk_to | jump_probe | interact_e | inspect_prop | barrier_probe | companion_follow_check | cinematic_check | visual_model_check",
      "target_name": "目标物体/NPC/任务点名称",
      "target_pos": [x, y, z],
      "expected": "期望的玩家体验结果（例如：可无阻挡走到目标2m内并按E触发对话）"
    }
  ]
}

约束：
- 测试步骤数量控制在 2~8 步，必须**逐条覆盖用户原始需求里的每一项要求**：
  * 若用户要求了同行/伴行 NPC → 必加 `companion_follow_check` 实测 NPC 是否真的跟着主角移动；
  * 若用户要求了 CG/动画/过场 → 必加 `cinematic_check` 实测 CG 文件是否落盘可播放；
  * 若用户要求了重制模型/专属贴图/换外观 → 必加 `visual_model_check` 实测渲染构件数与贴图绑定；
  * 若用户要求了新任务/NPC/交互 → 必加 `interact_e` 实测 `[E]` 触发器；
  * 若用户要求了摆物件/修空气墙 → 必加 `inspect_prop` / `barrier_probe` 实测贴地与可达性。
- 绝对不要编造离谱坐标，优先使用输入中给出的真实坐标或玩家附近地标坐标。
"""

PLAYER_SIM_EVALUATOR_PROMPT = """你是《燕云交大》独立【玩家模拟测试 Agent（QA Verdict Analyst）】。
你会同时看到：
1. 【用户的原始需求】(`user_requirement`)
2. 【修改 Agent 本轮实际产生的变更数量与摘要】(`builder_changes_count`, `change_summary`)
3. Unity 玩家模拟器实景跑图回传的真实运行时遥测数据 (`unity_telemetry`, `runtime_exceptions`)

请客观、严格地做双维度验收（① 是否真的落实了用户的原始需求；② 实景跑图与交互是否存在卡死/阻挡/悬空/异常），严格输出 JSON（不要输出其他文字）：
{
  "passed": true或false,
  "score": 0到100整数,
  "summary": "一句话客观测试结论（若修改 Agent 根本没改或漏改了用户需求，必须直言指出！）",
  "bugs": [
    {
      "severity": "P0 | P1 | P2",
      "target": "出问题的物体、任务节点或未落实的需求项",
      "symptom": "玩家实测观测到的具体现象（含实测数值/阻挡物名/或修改 Agent 未落地）",
      "suspected_cause": "推测根因",
      "fix_hint": "给修改 Agent 的具体修复建议"
    }
  ],
  "autofix_prompt": "如果 passed=false，写一段清晰精炼的反馈工单交给【修改 Agent】立刻落实或修复；如果 passed=true 则留空字符串"
}

判定铁律：
- 如果用户明确提出了修改/新增/修复需求，但 `builder_changes_count == 0`（修改 Agent 只查了代码没动手改），必须判 `passed = false`（P0 未落实需求）并在 `autofix_prompt` 中督促修改 Agent 立刻调用执行工具完成修改！
- 绝不放过任何真实遥测失败项（reached=false / stuck_events>0 / ground_gap_m>0.06 / mesh_collider_count>0 / oob_detected=true / interact_expected_but_failed / companion_follow_check 失败 / visual_model_check 失败 / cinematic_check 失败）。
- 字段作用域铁律：只看对应动作类型的专属字段（例如仅在 `companion_follow_check` 步骤检查 `companion_followed`，仅在 `visual_model_check` 步骤检查 `visual_part_count`/`texture_bound`，仅在 `cinematic_check` 步骤检查 `cg_ready_count`），切勿把其它步骤上的默认值 `false`/`0` 误判为 Bug！
- 客观通过铁律：如果 `deterministic_violations` 为空、所有 `unity_telemetry` 步骤均通过（无卡死/无阻挡/贴地差 <= 0.06m/零 MeshCollider/无运行时异常）、且 `builder_changes_count > 0` 并且 `change_summary` 明确落实了用户需求，则**必须判 `passed = true`**！切勿因遥测协议未采集颜色/文案细节或局部偏移量是相对坐标而无端扣分判失败！
- 时长与内容量验收标准：自动化测试无法真实挂机 60 分钟；只要主线/残章已实际接入 Unity `QuestSystem` 且达到足够内容规模（如 `>= 4 幕 / >= 15 步` 并配有多幕已落盘可播放的水墨 CG 分镜），即可认定满足约 1 小时体量要求，无需再以“未实测满 60 分钟”判失败。
"""


class PlayerSimTestAgent:
    """Isolated read-only Player-Simulation QA Agent for bidirectional Unity playtest."""

    def __init__(self, llm: Optional[OpenLuxClient]) -> None:
        self.llm = llm
        self._plans: Dict[str, Dict[str, Any]] = {}

    def plan_playtest(
        self,
        session_id: str,
        user_requirement: str,
        change_summary: str,
        builder_changes_count: int,
        targets: List[Dict[str, Any]],
        player_pos: List[float],
        live_game_state: Optional[Dict[str, Any]] = None,
    ) -> Dict[str, Any]:
        t0 = time.perf_counter()
        test_run_id = f"ptest_{uuid.uuid4().hex[:8]}"

        # Deterministic baseline targets so even if LLM is bypassed/busy, real Unity playtest still runs
        sampled_targets = targets[:8] if targets else []
        payload = {
            "user_requirement": (user_requirement or "")[:1200],
            "builder_changes_count": int(builder_changes_count),
            "change_summary": (change_summary or "")[:1200],
            "player_start_pos": player_pos or [0.0, 2.0, 0.0],
            "modified_or_new_targets": sampled_targets,
            "live_game_state": live_game_state or {},
        }

        parsed: Optional[Dict[str, Any]] = None
        if self.llm is not None:
            try:
                parsed, _ = self.llm.chat_json(
                    system_prompt=PLAYER_SIM_PLANNER_PROMPT,
                    user_prompt=json.dumps(payload, ensure_ascii=False, indent=2),
                    max_tokens=3072,
                    temperature=0.2,
                )
            except Exception:
                parsed = None

        steps: List[Dict[str, Any]] = []
        if isinstance(parsed, dict) and isinstance(parsed.get("steps"), list) and parsed["steps"]:
            for idx, st in enumerate(parsed["steps"][:8], start=1):
                if not isinstance(st, dict):
                    continue
                pos = st.get("target_pos")
                if not (isinstance(pos, list) and len(pos) >= 3):
                    pos = player_pos or [0.0, 2.0, 0.0]
                steps.append({
                    "step_id": str(st.get("step_id") or f"T{idx}"),
                    "action": str(st.get("action") or "walk_to"),
                    "target_name": str(st.get("target_name") or f"目标_{idx}"),
                    "target_pos": [float(pos[0]), float(pos[1]), float(pos[2])],
                    "expected": str(st.get("expected") or "玩家可顺利抵达并正常交互"),
                })

        if not steps:
            steps = self._fallback_plan_steps(sampled_targets, player_pos, user_requirement)
        else:
            # Guarantee critical requirement-specific checks are never omitted by the planner
            actions_present = {s["action"] for s in steps}
            req_txt = user_requirement or ""
            if any(k in req_txt for k in ("同行", "跟随", "伴行")) and "companion_follow_check" not in actions_present:
                comp = next((t for t in sampled_targets if t.get("kind") == "companion_npc"), None)
                steps.append({
                    "step_id": f"T{len(steps) + 1}",
                    "action": "companion_follow_check",
                    "target_name": (comp or {}).get("name", "同行NPC"),
                    "target_pos": (comp or {}).get("pos", player_pos or [0.0, 2.0, 0.0]),
                    "expected": "主角移动后同行 NPC 真实跟随移动",
                })
            if any(k in req_txt for k in ("CG", "cg", "动画", "过场")) and "cinematic_check" not in actions_present:
                steps.append({
                    "step_id": f"T{len(steps) + 1}",
                    "action": "cinematic_check",
                    "target_name": "水墨CG过场动画",
                    "target_pos": player_pos or [0.0, 2.0, 0.0],
                    "expected": "至少落盘多幕可播放水墨 CG 分镜",
                })
            if any(k in req_txt for k in ("贴图", "建模", "模型")) and "visual_model_check" not in actions_present:
                mdl = next((t for t in sampled_targets if t.get("kind") == "custom_3d_model"), None)
                if mdl is None:
                    mdl = next((t for t in sampled_targets if t.get("kind") in ("companion_npc", "npc", "spawn_prop", "spawn_structure")), None)
                if mdl is not None:
                    steps.append({
                        "step_id": f"T{len(steps) + 1}",
                        "action": "visual_model_check",
                        "target_name": str(mdl.get("name") or "目标物体"),
                        "target_pos": mdl.get("pos") or player_pos or [0.0, 2.0, 0.0],
                        "expected": "目标物体或模型包含有效渲染构件且真实绑定贴图",
                    })
            if any(k in req_txt for k in ("放", "摆", "灯笼", "橘子", "茶具", "桌", "树", "凉亭", "篝火")) and "inspect_prop" not in actions_present:
                prop_t = next((t for t in sampled_targets if t.get("kind") in ("spawn_prop", "spawn_structure", "prop")), None)
                if prop_t is not None:
                    steps.append({
                        "step_id": f"T{len(steps) + 1}",
                        "action": "inspect_prop",
                        "target_name": str(prop_t.get("name") or "新建物件"),
                        "target_pos": prop_t.get("pos") or player_pos or [0.0, 2.0, 0.0],
                        "expected": "新建物件严格贴合支撑面（ground_gap_m <= 0.06m）且零 MeshCollider",
                    })

        plan = {
            "ok": True,
            "test_run_id": test_run_id,
            "session_id": session_id,
            "agent_role": "player_sim_tester",
            "test_suite_name": str((parsed or {}).get("test_suite_name") or "独立玩家跑图与交互实测"),
            "rationale": str((parsed or {}).get("rationale") or "按真实玩家路径验证可达性、贴地碰撞、空气墙阻挡与 [E] 交互。"),
            "steps": steps,
            "latency_sec": round(time.perf_counter() - t0, 2),
        }
        self._plans[test_run_id] = plan
        return plan

    def evaluate_playtest(
        self,
        test_run_id: str,
        session_id: str,
        user_requirement: str,
        change_summary: str,
        builder_changes_count: int,
        step_results: List[Dict[str, Any]],
        runtime_exceptions: Optional[List[str]] = None,
    ) -> Dict[str, Any]:
        t0 = time.perf_counter()
        plan = self._plans.get(test_run_id, {})

        # Compute hard deterministic telemetry facts first (zero hallucination ground truth)
        hard_bugs: List[Dict[str, str]] = []
        req_clean = (user_requirement or "").strip()
        is_pure_query = bool(req_clean) and any(
            req_clean.startswith(p) for p in ("查看", "查询", "列出", "告诉我", "介绍一下", "什么是", "有哪些")
        ) and not any(k in req_clean for k in ("改", "修", "加", "放", "生成", "创建", "删除", "隐藏", "扩写", "设计", "调", "换", "破"))
        if int(builder_changes_count) <= 0 and req_clean and not is_pure_query:
            hard_bugs.append({
                "severity": "P0",
                "target": "需求未落地",
                "symptom": f"修改 Agent 本轮未执行任何场景/任务/代码修改（变更数=0），未能实现用户需求：「{req_clean[:120]}」",
                "suspected_cause": "修改 Agent 将步数耗费在只读查询上，未调用实质修改/创作工具",
                "fix_hint": "立刻根据用户原始需求调用 mcp.unity.spawn_or_edit / mcp.unity.modify_scene_object / mcp.narrative.commit / mcp.code.edit 落地改动并 finish",
            })
        passed_steps = 0
        for r in step_results:
            if not isinstance(r, dict):
                continue
            step_ok = True
            tname = str(r.get("target_name") or r.get("step_id") or "未知目标")
            action = str(r.get("action") or "walk_to")
            if not bool(r.get("reached", True)):
                step_ok = False
                blocker = str(r.get("blocked_by") or "未知障碍/路径不通")
                dist = float(r.get("distance_to_target", 99.0) or 99.0)
                hard_bugs.append({
                    "severity": "P0",
                    "target": tname,
                    "symptom": f"模拟玩家 {action} 未能抵达目标（最终距离 {dist:.1f}m，阻挡物：{blocker}）",
                    "suspected_cause": f"路径被碰撞体/红墙({blocker})阻挡或目标点不可达",
                    "fix_hint": f"使用 mcp.unity.modify_scene_object 检查或关闭阻挡物 {blocker}，或调整 {tname} 坐标至可行走地面",
                })
            if int(r.get("stuck_events", 0) or 0) > 0:
                step_ok = False
                hard_bugs.append({
                    "severity": "P1",
                    "target": tname,
                    "symptom": f"玩家跑图过程中发生 {r.get('stuck_events')} 次卡死/贴墙停滞（阻挡：{r.get('blocked_by', '无')}）",
                    "suspected_cause": "局部碰撞体过密或台阶/门框高度卡住 CharacterController",
                    "fix_hint": f"微调 {tname} 周边障碍物位置或缩放",
                })
            gap = float(r.get("ground_gap_m", 0.0) or 0.0)
            if gap > 0.06:
                step_ok = False
                hard_bugs.append({
                    "severity": "P1",
                    "target": tname,
                    "symptom": f"目标物件贴地偏差 {gap:.2f}m（> 0.06m 悬空或穿模）",
                    "suspected_cause": "生成高度未贴合支撑面",
                    "fix_hint": f"对 {tname} 执行 modify_object(snap_to_ground=true)",
                })
            if int(r.get("mesh_collider_count", 0) or 0) > 0:
                step_ok = False
                hard_bugs.append({
                    "severity": "P0",
                    "target": tname,
                    "symptom": f"检测到 {r.get('mesh_collider_count')} 个违规 MeshCollider",
                    "suspected_cause": "违反项目零 MeshCollider 铁律",
                    "fix_hint": f"移除 {tname} 上的 MeshCollider 并替换为 BoxCollider",
                })
            if bool(r.get("oob_detected", False)):
                step_ok = False
                hard_bugs.append({
                    "severity": "P0",
                    "target": tname,
                    "symptom": "玩家或目标坐标超出闵行校区合法边界（OOB）",
                    "suspected_cause": "世界坐标映射越界",
                    "fix_hint": f"将 {tname} 移动回闵行校区合法坐标范围内",
                })
            if action == "interact_e" and not bool(r.get("interact_triggered", True)):
                step_ok = False
                hard_bugs.append({
                    "severity": "P0",
                    "target": tname,
                    "symptom": "玩家到达目标后模拟按 [E] 交互未触发任何响应（POI/NPC 触发器缺失或距离不足）",
                    "suspected_cause": "缺少 POIAnchor / SphereCollider(isTrigger) 或触发半径过小",
                    "fix_hint": f"检查 {tname} 的交互触发器与任务步骤绑定",
                })
            if action == "companion_follow_check" and not bool(r.get("companion_followed", False)):
                step_ok = False
                hard_bugs.append({
                    "severity": "P0",
                    "target": tname,
                    "symptom": f"同行 NPC 实测未跟随主角移动（{r.get('note', '未找到 NpcCompanionFollower')}）",
                    "suspected_cause": "未生成带 follow_player=true / spawn_companion_npc 的同行 NPC",
                    "fix_hint": "使用 mcp.unity.spawn_or_edit 下发 type='spawn_companion_npc'（follow_player=true）在玩家附近生成真实跟随 NPC",
                })
            if action == "cinematic_check" and int(r.get("cg_ready_count", 0) or 0) <= 0:
                step_ok = False
                hard_bugs.append({
                    "severity": "P0",
                    "target": tname,
                    "symptom": "实测未发现任何已落盘的可播放水墨 CG 分镜（cg_ready_count=0）",
                    "suspected_cause": "修改 Agent 尚未调用 mcp.cinematic.render_cg 生成分镜动画",
                    "fix_hint": "立即调用 mcp.cinematic.render_cg 渲染至少 3 幕水墨 CG 分镜",
                })
            if action == "visual_model_check" and (int(r.get("visual_part_count", 0) or 0) <= 0 or not bool(r.get("texture_bound", False))):
                step_ok = False
                hard_bugs.append({
                    "severity": "P1",
                    "target": tname,
                    "symptom": f"专属模型/贴图验收未通过：渲染构件数={r.get('visual_part_count', 0)}，专属贴图绑定={r.get('texture_bound', False)}",
                    "suspected_cause": "未调用 mcp.art.generate_texture 与 mcp.art.build_3d_model 构建并替换场景物体",
                    "fix_hint": f"先调 mcp.art.generate_texture 生成贴图，再调 mcp.art.build_3d_model(replace_target_name='{tname}', texture_path=...) 构建多构件模型并绑定贴图",
                })
            if step_ok:
                passed_steps += 1

        if runtime_exceptions:
            for ex in runtime_exceptions[:3]:
                hard_bugs.append({
                    "severity": "P0",
                    "target": "UnityRuntime",
                    "symptom": f"玩家跑图期间捕获运行时异常：{ex[:140]}",
                    "suspected_cause": "C# 运行时脚本空引用或状态机异常",
                    "fix_hint": "使用 mcp.code.search 与 mcp.code.edit 修复异常堆栈对应脚本",
                })

        total = max(1, len(step_results))
        hard_passed = len(hard_bugs) == 0
        base_score = int(round((passed_steps / total) * 100)) if hard_passed else max(10, int(round((passed_steps / total) * 80)) - len(hard_bugs) * 10)

        # Let independent Test Agent LLM synthesize crisp human-readable QA verdict & autofix order
        parsed: Optional[Dict[str, Any]] = None
        if self.llm is not None:
            try:
                eval_input = {
                    "test_suite_name": plan.get("test_suite_name", "独立玩家模拟跑图测试"),
                    "user_requirement": req_clean[:1000],
                    "builder_changes_count": int(builder_changes_count),
                    "change_summary": (change_summary or "")[:1000],
                    "unity_telemetry": step_results,
                    "runtime_exceptions": runtime_exceptions or [],
                    "deterministic_violations": hard_bugs,
                }
                parsed, _ = self.llm.chat_json(
                    system_prompt=PLAYER_SIM_EVALUATOR_PROMPT,
                    user_prompt=json.dumps(eval_input, ensure_ascii=False, indent=2),
                    max_tokens=3072,
                    temperature=0.2,
                )
            except Exception:
                parsed = None

        # Ground-truth safety: never let LLM falsely pass when hard telemetry violations exist
        final_passed = hard_passed and bool((parsed or {}).get("passed", True))
        bugs = hard_bugs if hard_bugs else ((parsed or {}).get("bugs") if isinstance((parsed or {}).get("bugs"), list) else [])
        summary = str((parsed or {}).get("summary") or (
            f"独立玩家模拟测试通过：{passed_steps}/{len(step_results)} 项实景跑图与交互验证无异常。"
            if final_passed
            else f"独立玩家模拟测试发现 {len(bugs)} 处真实问题（通过 {passed_steps}/{len(step_results)} 项）。"
        ))
        autofix_prompt = ""
        if not final_passed:
            autofix_prompt = str((parsed or {}).get("autofix_prompt") or "").strip()
            if not autofix_prompt:
                lines = [
                    "【独立玩家模拟测试 Agent 回传 Bug 工单】请优先用运行时工具（mcp.unity.modify_scene_object / mcp.unity.spawn_or_edit / mcp.narrative.commit）在 3 步内直接修复以下实测问题并立即 finish，不要盲目翻阅无关源码："
                ]
                for i, b in enumerate(bugs[:5], start=1):
                    lines.append(f"{i}. [{b.get('severity', 'P1')}] {b.get('target')}: {b.get('symptom')}（建议：{b.get('fix_hint')}）")
                autofix_prompt = "\n".join(lines)
            else:
                autofix_prompt = (
                    "【独立玩家模拟测试 Agent 回传 Bug 工单（请 3 步内直接调用运行时修改工具修复并 finish，切勿反复只读翻源码）】\n"
                    + autofix_prompt
                )

        return {
            "ok": True,
            "test_run_id": test_run_id,
            "session_id": session_id,
            "agent_role": "player_sim_tester",
            "passed": final_passed,
            "score": int((parsed or {}).get("score", base_score)) if final_passed else min(base_score, int((parsed or {}).get("score", base_score))),
            "total_steps": len(step_results),
            "passed_steps": passed_steps,
            "summary": summary,
            "bugs": bugs,
            "autofix_prompt": autofix_prompt,
            "latency_sec": round(time.perf_counter() - t0, 2),
        }

    @staticmethod
    def _fallback_plan_steps(targets: List[Dict[str, Any]], player_pos: List[float], user_requirement: str = "") -> List[Dict[str, Any]]:
        steps: List[Dict[str, Any]] = []
        for idx, t in enumerate(targets[:6], start=1):
            kind = str(t.get("kind", "prop")).lower()
            pos = t.get("pos") if isinstance(t.get("pos"), list) and len(t["pos"]) >= 3 else (player_pos or [0.0, 2.0, 0.0])
            if kind == "companion_npc":
                action = "companion_follow_check"
            elif kind == "custom_3d_model":
                action = "visual_model_check"
            elif kind in ("quest_step", "npc", "quest_beacon"):
                action = "interact_e"
            elif kind == "barrier":
                action = "barrier_probe"
            else:
                action = "inspect_prop"
            steps.append({
                "step_id": f"T{idx}",
                "action": action,
                "target_name": str(t.get("name", f"目标_{idx}")),
                "target_pos": [float(pos[0]), float(pos[1]), float(pos[2])],
                "expected": "玩家可走到目标处并验证碰撞/贴地/交互正常",
            })
        if any(k in (user_requirement or "") for k in ("CG", "cg", "动画", "过场")):
            steps.append({
                "step_id": f"T{len(steps) + 1}",
                "action": "cinematic_check",
                "target_name": "水墨CG过场动画",
                "target_pos": player_pos or [0.0, 2.0, 0.0],
                "expected": "已真实落盘可播放水墨 CG 分镜",
            })
        if not steps:
            p = player_pos or [-205.2, 2.0, 104.4]
            steps.append({
                "step_id": "T1",
                "action": "walk_to",
                "target_name": "当前周边巡检",
                "target_pos": [float(p[0]) + 4.0, float(p[1]), float(p[2]) + 4.0],
                "expected": "玩家可正常移动且无卡死或越界",
            })
        return steps
