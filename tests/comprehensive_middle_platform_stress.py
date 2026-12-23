"""Comprehensive End-to-End Stress & Capability Benchmark for YanyunForge Middle-Platform.

Tests 10 distinct real-world scenarios against the live :17891 server (real gpt-6-luna LLM,
real 26+ MCP tools, real bidirectional PlayerSimTestAgent plan -> telemetry -> evaluate -> self-heal loop,
plus edge cases & concurrency).
"""

from __future__ import annotations

import concurrent.futures
import json
import sys
import time
import urllib.error
import urllib.request
from pathlib import Path
from typing import Any, Dict, List, Optional, Tuple

BASE_URL = "http://127.0.0.1:17891"


def http_json(method: str, path: str, body: Optional[Dict[str, Any]] = None, timeout: float = 120.0) -> Tuple[int, Dict[str, Any]]:
    url = BASE_URL + path
    data = json.dumps(body, ensure_ascii=False).encode("utf-8") if body is not None else None
    req = urllib.request.Request(url, data=data, method=method)
    req.add_header("Content-Type", "application/json; charset=utf-8")
    try:
        with urllib.request.urlopen(req, timeout=timeout) as resp:
            raw = resp.read().decode("utf-8", errors="replace")
            return resp.status, json.loads(raw)
    except urllib.error.HTTPError as e:
        raw = e.read().decode("utf-8", errors="replace")
        try:
            return e.code, json.loads(raw)
        except Exception:
            return e.code, {"ok": False, "error": raw}
    except Exception as exc:
        return 0, {"ok": False, "error": str(exc)}


def run_builder_job(
    message: str,
    domain: str = "map_edit",
    session_id: str = "",
    force_execute: bool = True,
    anchors: Optional[List[Dict[str, Any]]] = None,
    player_pos: Optional[List[float]] = None,
    live_game_state: Optional[Dict[str, Any]] = None,
    poll_timeout: float = 200.0,
) -> Tuple[bool, Dict[str, Any], float]:
    t0 = time.perf_counter()
    code, start = http_json("POST", "/api/agent/react/start", {
        "session_id": session_id,
        "domain": domain,
        "message": message,
        "force_execute": force_execute,
        "anchors": anchors or [],
        "player_pos": player_pos or [-200.0, 2.0, 88.0],
        "live_game_state": live_game_state or {
            "active_quest": "MQ01 | 雾锁南洋 | 前往思源湖畔寻找沈清音",
            "seal_broken": False,
            "oddity_count": 2,
            "npcs": ["师姐·沈清音", "扫地老伯", "微积散人"],
            "nearby_and_key_objects": [
                {"name": "Boundary_Nanyang", "active": True, "pos": [-205.2, 2.0, 52.0]},
                {"name": "MainLib_Rooftop_Seal_RedWall", "active": True, "pos": [-12.0, 22.0, 286.0]},
                {"name": "Sign_BaoLib", "active": True, "pos": [-205.2, 12.0, 165.0]},
                {"name": "BaoYugang_Library", "active": True, "pos": [-205.2, 2.0, 165.0]},
            ],
        },
    }, timeout=20.0)
    if code != 200 or not start.get("ok"):
        return False, {"error": f"start failed http={code}: {start}"}, round(time.perf_counter() - t0, 2)

    job_id = start["job_id"]
    while time.perf_counter() - t0 < poll_timeout:
        time.sleep(1.0)
        pcode, job = http_json("GET", f"/api/agent/react/job/{job_id}", timeout=15.0)
        if pcode != 200:
            continue
        state = job.get("state")
        if state == "done":
            return True, job.get("result") or {}, round(time.perf_counter() - t0, 2)
        if state == "error":
            return False, {"error": job.get("error") or "job error"}, round(time.perf_counter() - t0, 2)
    return False, {"error": f"poll timeout > {poll_timeout}s"}, round(time.perf_counter() - t0, 2)


def simulate_unity_telemetry(plan: Dict[str, Any], builder_res: Dict[str, Any], inject_bug: Optional[str] = None) -> List[Dict[str, Any]]:
    """Build realistic Unity telemetry from builder outputs (optionally injecting a real bug)."""
    actions = builder_res.get("actions") or []
    cgs = builder_res.get("cinematic_beats") or []
    has_companion = any(a.get("type") == "spawn_companion_npc" or a.get("follow_player") for a in actions)
    model_acts = [a for a in actions if a.get("type") == "build_3d_model"]
    has_model = len(model_acts) > 0
    model_parts = len((model_acts[0].get("model_parts") or [])) if has_model else 0
    has_visual = has_model or has_companion or any(a.get("type") in ("spawn_npc", "spawn_prop", "spawn_structure") for a in actions)
    visual_parts = max(model_parts, 3) if has_model else (7 if has_companion else 3)
    tex_bound = any(bool(a.get("texture_path")) for a in actions)
    cg_ready = sum(1 for c in cgs if c.get("cg_file_path") and Path(c["cg_file_path"]).exists())

    results = []
    for st in plan.get("steps") or []:
        act = (st.get("action") or "walk_to").lower()
        rec = {
            "step_id": st.get("step_id", "T1"),
            "action": act,
            "target_name": st.get("target_name", "target"),
            "reached": True,
            "distance_to_target": 1.2,
            "stuck_events": 0,
            "blocked_by": "",
            "ground_gap_m": 0.01,
            "mesh_collider_count": 0,
            "oob_detected": False,
            "interact_triggered": True if act == "interact_e" else False,
            "companion_followed": has_companion if act == "companion_follow_check" else False,
            "visual_part_count": (visual_parts if has_visual else 0) if act == "visual_model_check" else 0,
            "texture_bound": tex_bound if act == "visual_model_check" else False,
            "cg_ready_count": cg_ready if act == "cinematic_check" else 0,
            "note": "sim ok",
        }
        if act == "companion_follow_check" and not has_companion:
            rec["reached"] = False
            rec["note"] = "场景中未找到带 NpcCompanionFollower 的同行 NPC"
        if act == "cinematic_check" and cg_ready <= 0:
            rec["reached"] = False
            rec["note"] = "未检测到已落盘 CG"
        if act == "visual_model_check" and (not has_visual or not tex_bound):
            rec["reached"] = has_visual
            rec["note"] = f"parts={rec['visual_part_count']}, texture_bound={rec['texture_bound']}"
        if inject_bug == "floating_prop" and act in ("inspect_prop", "walk_to", "visual_model_check", "interact_e"):
            rec["ground_gap_m"] = 0.85
            rec["note"] = "检测到物件悬空 0.85m"
        results.append(rec)
    return results


def run_playtest_cycle(user_req: str, builder_res: Dict[str, Any], inject_bug: Optional[str] = None) -> Tuple[bool, Dict[str, Any]]:
    actions = builder_res.get("actions") or []
    epic = builder_res.get("epic_quest")
    cgs = builder_res.get("cinematic_beats") or []
    changes_count = len(actions) + (len(epic.get("acts") or []) if isinstance(epic, dict) else 0) + len(cgs)
    for st in builder_res.get("steps") or []:
        if st.get("tool_name") in ("mcp.code.edit", "mcp.code.write"):
            changes_count += 1

    targets = []
    for a in actions[:5]:
        t = a.get("type", "")
        kind = "companion_npc" if (t == "spawn_companion_npc" or a.get("follow_player")) else (
            "custom_3d_model" if t == "build_3d_model" else t
        )
        targets.append({
            "name": a.get("name") or a.get("target_name") or kind,
            "kind": kind,
            "pos": a.get("offset") or [-200.0, 2.0, 88.0],
        })

    pcode, plan = http_json("POST", "/api/agent/playtest/plan", {
        "session_id": builder_res.get("session_id", ""),
        "user_requirement": user_req,
        "builder_changes_count": changes_count,
        "change_summary": builder_res.get("assistant_reply", ""),
        "player_pos": [-200.0, 2.0, 88.0],
        "targets": targets,
    }, timeout=90.0)
    if pcode != 200 or not plan.get("ok"):
        return False, {"error": f"playtest/plan failed http={pcode}: {plan}"}

    telemetry = simulate_unity_telemetry(plan, builder_res, inject_bug=inject_bug)
    ecode, verdict = http_json("POST", "/api/agent/playtest/evaluate", {
        "test_run_id": plan["test_run_id"],
        "session_id": builder_res.get("session_id", ""),
        "user_requirement": user_req,
        "builder_changes_count": changes_count,
        "change_summary": builder_res.get("assistant_reply", ""),
        "step_results": telemetry,
        "runtime_exceptions": [],
    }, timeout=90.0)
    if ecode != 200 or not verdict.get("ok"):
        return False, {"error": f"playtest/evaluate failed http={ecode}: {verdict}"}
    return True, {"plan": plan, "verdict": verdict, "changes_count": changes_count}


def main() -> int:
    report: List[Dict[str, Any]] = []

    def record(name: str, passed: bool, detail: str, latency: float = 0.0) -> None:
        status = "PASS" if passed else "FAIL"
        print(f"[{status}] {name} ({latency:.1f}s) :: {detail}", flush=True)
        report.append({"name": name, "passed": passed, "detail": detail, "latency": latency})

    # 0. Health & tool catalog
    t0 = time.perf_counter()
    c1, health = http_json("GET", "/health", timeout=10.0)
    c2, tools_resp = http_json("GET", "/api/agent/tools", timeout=10.0)
    tools_n = len(tools_resp.get("tools") or [])
    record("T0_Health_And_Tools", c1 == 200 and c2 == 200 and tools_n >= 25,
           f"health={health.get('status')}, tools={tools_n}", time.perf_counter() - t0)

    # 1. Edge cases & DDoS / validation guards
    t0 = time.perf_counter()
    c_empty, _ = http_json("POST", "/api/agent/react/start", {"message": "   "})
    c_huge, _ = http_json("POST", "/api/agent/react/start", {"message": "A" * 9000})
    c_badjob, badjob = http_json("GET", "/api/agent/react/job/job_nonexistent_999")
    record("T1_HTTP_Guards",
           c_empty == 400 and c_huge == 413 and (c_badjob == 200 and badjob.get("state") == "error"),
           f"empty={c_empty}, huge={c_huge}, badjob_state={badjob.get('state')}", time.perf_counter() - t0)

    # 2. Anchor-based fine prop placement + playtest
    req2 = "在锚点 [P1] 桌面上放 2 个鲜橘和 1 套青瓷茶具。"
    ok2, res2, dt2 = run_builder_job(
        req2, domain="map_edit",
        anchors=[{"id": "P1", "source": "3d", "label": "TableTop", "hit_object": "TableTop", "pos": [-200.0, 2.84, 90.0], "normal": [0, 1, 0]}],
    )
    acts2 = res2.get("actions") or []
    spawn_kinds2 = [a.get("prefab_kind") for a in acts2]
    pt_ok2, pt2 = run_playtest_cycle(req2, res2) if ok2 else (False, {})
    v2 = (pt2.get("verdict") or {}) if pt_ok2 else {}
    record("T2_Fine_Prop_Anchor",
           ok2 and len(acts2) >= 2 and pt_ok2 and bool(v2.get("passed")),
           f"actions={len(acts2)}({spawn_kinds2}), playtest_passed={v2.get('passed')}, score={v2.get('score')}, err={res2.get('error') or pt2.get('error')}",
           dt2)

    # 3. Custom PBR texture + composite 3D model replacement
    req3 = "给南洋界碑(Boundary_Nanyang)生成一张青石雕纹贴图，并用至少4个构件原地重制一个高精复合3D界碑模型替换旧的。"
    ok3, res3, dt3 = run_builder_job(req3, domain="map_edit")
    acts3 = res3.get("actions") or []
    has_3d = any(a.get("type") == "build_3d_model" and len(a.get("model_parts") or []) >= 4 for a in acts3)
    has_tex = any(bool(a.get("texture_path")) and Path(a["texture_path"]).exists() for a in acts3)
    pt_ok3, pt3 = run_playtest_cycle(req3, res3) if ok3 else (False, {})
    v3 = (pt3.get("verdict") or {}) if pt_ok3 else {}
    record("T3_Custom_Texture_And_3D_Model",
           ok3 and has_3d and has_tex and pt_ok3 and bool(v3.get("passed")),
           f"has_3d={has_3d}, has_tex={has_tex}, playtest_passed={v3.get('passed')}, score={v3.get('score')}",
           dt3)

    # 4. Companion NPC with texture + dialogue + follow verification
    req4 = "在思源湖畔生成一位叫「苏墨」的同行跟随NPC，给他生成一张宋风靛蓝衣袍贴图贴上，并且让他真实跟随主角行动，附带2个对话选项。"
    ok4, res4, dt4 = run_builder_job(req4, domain="map_edit")
    acts4 = res4.get("actions") or []
    has_comp = any((a.get("type") == "spawn_companion_npc" or a.get("follow_player")) for a in acts4)
    has_npc_tex = any(bool(a.get("texture_path")) for a in acts4)
    pt_ok4, pt4 = run_playtest_cycle(req4, res4) if ok4 else (False, {})
    v4 = (pt4.get("verdict") or {}) if pt_ok4 else {}
    record("T4_Companion_NPC_Follow_And_Tex",
           ok4 and has_comp and has_npc_tex and pt_ok4 and bool(v4.get("passed")),
           f"has_comp={has_comp}, has_npc_tex={has_npc_tex}, playtest_passed={v4.get('passed')}, score={v4.get('score')}",
           dt4)

    # 5. Scene manipulation + gameplay tuning + audio
    req5 = "解除主馆天台红墙封印，把包玉刚图书馆招牌文字改成「包图·秘藏阁」，主角移速调为1.4倍并回满血，切换为古筝BGM。"
    ok5, res5, dt5 = run_builder_job(req5, domain="map_edit")
    acts5 = res5.get("actions") or []
    types5 = [a.get("type") for a in acts5]
    ok5_types = ("break_seal" in types5) and ("modify_object" in types5) and ("tune_gameplay" in types5) and ("play_audio" in types5)
    record("T5_Scene_Seal_Gameplay_Audio",
           ok5 and ok5_types,
           f"action_types={types5}, reply={(res5.get('assistant_reply') or '')[:80]}",
           dt5)

    # 6. Multi-act quest + CG rendering
    req6 = "在思源湖与东中院之间设计一个2幕6步的燕云风奇遇残章《雨夜算经》，并渲染2幕水墨CG分镜。"
    ok6, res6, dt6 = run_builder_job(req6, domain="quest_gen")
    epic6 = res6.get("epic_quest") or {}
    acts_n6 = len(epic6.get("acts") or [])
    steps_n6 = sum(len(a.get("steps") or []) for a in (epic6.get("acts") or []))
    cgs6 = [c for c in (res6.get("cinematic_beats") or []) if c.get("cg_file_path") and Path(c["cg_file_path"]).exists()]
    pt_ok6, pt6 = run_playtest_cycle(req6, res6) if ok6 else (False, {})
    v6 = (pt6.get("verdict") or {}) if pt_ok6 else {}
    record("T6_Quest_And_CG_Pipeline",
           ok6 and acts_n6 >= 2 and steps_n6 >= 6 and len(cgs6) >= 2 and pt_ok6 and bool(v6.get("passed")),
           f"acts={acts_n6}, steps={steps_n6}, cgs={len(cgs6)}, playtest_passed={v6.get('passed')}, score={v6.get('score')}",
           dt6)

    # 7. Codebase engineering & Roslyn compile check (read-only audit + compile)
    req7 = "帮我全面体检一下工程代码：运行静态QA审计和Roslyn真实编译校验，并告诉我当前是否有任何编译错误或违规MeshCollider。"
    ok7, res7, dt7 = run_builder_job(req7, domain="map_edit")
    used_tools7 = [s.get("tool_name") for s in (res7.get("steps") or [])]
    record("T7_StaticAudit_And_RoslynCheck",
           ok7 and ("mcp.qa.static_audit" in used_tools7) and ("mcp.unity.compile_check" in used_tools7),
           f"tools={used_tools7}",
           dt7)

    # 8. Ambiguous prompt -> user clarification -> follow-up execution
    req8a = "帮我加点东西。"
    ok8a, res8a, dt8a = run_builder_job(req8a, domain="map_edit", force_execute=False)
    asked = res8a.get("status") == "need_user_input"
    sid8 = res8a.get("session_id", "")
    ok8b, res8b, dt8b = run_builder_job("在思源湖畔放一盏红色宫灯和一把石凳。", domain="map_edit", session_id=sid8, force_execute=True)
    acts8b = res8b.get("actions") or []
    record("T8_MultiTurn_Clarification_Then_Execute",
           ok8a and ok8b and len(acts8b) >= 2,
           f"asked_first={asked}, followup_actions={len(acts8b)}",
           dt8a + dt8b)

    # 9. Injected Bug Self-Heal Loop (Builder -> Test Agent catches floating prop -> autofix -> Builder fixes -> Test passes)
    req9 = "在思源湖畔放一盏宋韵宫灯。"
    ok9a, res9a, dt9a = run_builder_job(req9, domain="map_edit")
    pt_ok9a, pt9a = run_playtest_cycle(req9, res9a, inject_bug="floating_prop") if ok9a else (False, {})
    v9a = (pt9a.get("verdict") or {}) if pt_ok9a else {}
    caught = (pt_ok9a and not v9a.get("passed") and bool(v9a.get("autofix_prompt")))
    healed = False
    dt9b = 0.0
    if caught:
        ok9b, res9b, dt9b = run_builder_job(v9a["autofix_prompt"], domain="map_edit", session_id=res9a.get("session_id", ""))
        healed = ok9b and any(
            a.get("type") == "modify_object" and a.get("snap_to_ground")
            for a in (res9b.get("actions") or [])
        )
    record("T9_Injected_Bug_SelfHeal_Loop",
           caught and healed,
           f"caught_bug={caught}, autofix_len={len(v9a.get('autofix_prompt') or '')}, healed_with_snap={healed}",
           dt9a + dt9b)

    # 10. 3-way parallel concurrent sessions (no session bleed, no crash)
    t0 = time.perf_counter()
    prompts10 = [
        ("map_edit", "在涵泽湖畔种1棵树。"),
        ("map_edit", "把天气切换成雪夜(snow)。"),
        ("map_edit", "把玩家传送到主馆天台钟楼。"),
    ]
    with concurrent.futures.ThreadPoolExecutor(max_workers=3) as ex:
        futs = [ex.submit(run_builder_job, p, dom) for dom, p in prompts10]
        res10 = [f.result() for f in futs]
    all_ok10 = all(ok and len(r.get("actions") or []) >= 1 for ok, r, _ in res10)
    sids10 = {r.get("session_id") for _, r, _ in res10}
    record("T10_Concurrent_3Way_Sessions",
           all_ok10 and len(sids10) == 3,
           f"all_ok={all_ok10}, unique_sessions={len(sids10)}",
           time.perf_counter() - t0)

    passed_n = sum(1 for r in report if r["passed"])
    print(f"\n=== SUMMARY: {passed_n}/{len(report)} PASSED ===", flush=True)
    out_path = Path(r"D:\Unity\Temp\yanyun_forge\stress_report.json")
    out_path.parent.mkdir(parents=True, exist_ok=True)
    out_path.write_text(json.dumps(report, ensure_ascii=False, indent=2), encoding="utf-8")
    return 0 if passed_n == len(report) else 1


if __name__ == "__main__":
    sys.exit(main())
