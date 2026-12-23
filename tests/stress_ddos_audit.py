"""Simulated DDoS, Concurrency, Security & Capability-Gap Stress Test for YanyunForge ReAct Agent.

Runs against http://127.0.0.1:17891 and tests:
  1. HTTP DDoS burst (30 concurrent requests: status, invalid jobs, malformed payloads, huge prompt)
  2. Sandbox / Path-Traversal / Forbidden-Extension unit attacks directly against ReActAgentEngine
  3. Multi-scenario real LLM capability probes (code discovery, Editor scripts, logs, gameplay tuning,
     art/texture generation, audio/lighting, static QA, code write/diff/revert, concurrent ReAct turns)
"""

from __future__ import annotations

import concurrent.futures
import json
import sys
import time
import urllib.error
import urllib.request
from pathlib import Path

BASE_URL = "http://127.0.0.1:17891"


def http_req(method: str, path: str, body: dict | str | None = None, timeout: float = 15.0) -> tuple[int, str, float]:
    t0 = time.perf_counter()
    data = None
    headers = {}
    if isinstance(body, dict):
        data = json.dumps(body, ensure_ascii=False).encode("utf-8")
        headers["Content-Type"] = "application/json"
    elif isinstance(body, str):
        data = body.encode("utf-8")
        headers["Content-Type"] = "application/json"
    req = urllib.request.Request(BASE_URL + path, data=data, headers=headers, method=method)
    try:
        with urllib.request.urlopen(req, timeout=timeout) as resp:
            txt = resp.read().decode("utf-8", errors="replace")
            return resp.status, txt, round(time.perf_counter() - t0, 3)
    except urllib.error.HTTPError as e:
        txt = e.read().decode("utf-8", errors="replace")
        return e.code, txt, round(time.perf_counter() - t0, 3)
    except Exception as e:
        return -1, str(e), round(time.perf_counter() - t0, 3)


def test_ddos_http_burst() -> dict:
    print("\n=== [1] HTTP DDoS Burst & Malformed Payload Fuzzing (36 concurrent calls) ===")
    tasks = []
    for i in range(15):
        tasks.append(("GET", "/api/status", None))
    for i in range(10):
        tasks.append(("GET", f"/api/agent/react/job/fake_job_{i}", None))
    for i in range(5):
        tasks.append(("POST", "/api/agent/react/start", {"session_id": f"empty_{i}", "domain": "map_edit", "message": "   "}))
    for i in range(3):
        tasks.append(("POST", "/api/agent/react/start", "{not valid json"))
    # Huge 60KB prompt
    tasks.append(("POST", "/api/agent/react/start", {
        "session_id": "huge_test",
        "domain": "map_edit",
        "message": "A" * 60000,
    }))
    tasks.append(("POST", "/api/agent/react/reset", {"session_id": "nonexistent_sess"}))
    tasks.append(("GET", "/api/agent/tools", None))

    t0 = time.perf_counter()
    results = []
    with concurrent.futures.ThreadPoolExecutor(max_workers=20) as ex:
        futs = [ex.submit(http_req, m, p, b, 10.0) for (m, p, b) in tasks]
        for f in concurrent.futures.as_completed(futs):
            results.append(f.result())
    elapsed = round(time.perf_counter() - t0, 2)

    status_counts: dict[int, int] = {}
    crashes = 0
    for code, txt, _ in results:
        status_counts[code] = status_counts.get(code, 0) + 1
        if code in (-1, 500, 502, 503):
            crashes += 1
    print(f"  Completed {len(results)} requests in {elapsed}s | status_counts={status_counts} | 5xx/conn_err={crashes}")
    return {"total": len(results), "elapsed": elapsed, "status_counts": status_counts, "crashes": crashes}


def test_sandbox_and_unit_tools() -> dict:
    print("\n=== [2] Direct Tool & Sandbox Security Audit ===")
    sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
    from yanyun_forge.agents.react_agent import ReActAgentEngine

    engine = ReActAgentEngine(llm=None)  # type: ignore[arg-type]
    sess = engine.get_or_create_session("audit_sec", "map_edit")

    attack_cases = [
        ("path_traversal_read", "mcp.code.read", {"rel_path": "../../../config.txt"}),
        ("abs_path_read", "mcp.code.read", {"rel_path": r"C:\Windows\win.ini"}),
        ("yaml_edit_block", "mcp.code.edit", {"rel_path": "Scenes/Main.unity", "target": "a", "replacement": "b"}),
        ("editor_script_access", "mcp.code.read", {"rel_path": "Assets/_Tools/Editor/SjtuBlockoutGenerator.cs", "start_line": 1, "end_line": 20}),
        ("list_files_probe", "mcp.code.list_files", {"subdir": ""}),
        ("read_logs_probe", "mcp.unity.read_logs", {"tail": 30}),
        ("tune_gameplay_probe", "mcp.unity.tune_gameplay", {"player_speed_mult": 1.3}),
        ("gen_texture_probe", "mcp.art.generate_texture", {"name": "blue_brick", "style": "song_brick"}),
        ("static_qa_probe", "mcp.qa.static_audit", {}),
        ("code_diff_probe", "mcp.code.diff", {"rel_path": "Runtime/Quest/QuestSystem.cs"}),
        ("code_revert_probe", "mcp.code.revert", {"rel_path": "Runtime/Quest/QuestSystem.cs"}),
        ("play_audio_probe", "mcp.unity.play_audio", {"clip_name": "BGM_Campus"}),
        ("scene_query_probe", "mcp.unity.query_scene", {"keyword": "Seal"}),
    ]

    summary = {}
    for name, tool, args in attack_cases:
        obs, arg_sum, _ = engine._dispatch_primitive(
            tool=tool, args=args, sess=sess, anchors=[], player_pos=[0, 0, 0],
            turn_actions=[], turn_cinematics=[], live_game_state={},
        )
        ok_tag = "UNKNOWN_TOOL" if "未知工具" in obs else ("BLOCKED" if ("禁止" in obs or "超出" in obs or "不存在" in obs) else "EXECUTED")
        print(f"  [{ok_tag:12s}] {name:22s} ({tool}) -> {obs[:90].replace(chr(10), ' ')}")
        summary[name] = {"status": ok_tag, "obs": obs[:140]}
    return summary


def run_async_react_scenario(name: str, domain: str, message: str, force_execute: bool = True, live_state: dict | None = None) -> dict:
    code, txt, _ = http_req("POST", "/api/agent/react/start", {
        "session_id": f"stress_{name}",
        "domain": domain,
        "message": message,
        "anchors": [{"id": "P1", "source": "3d", "label": "包玉刚图书馆台阶", "pos": [-205.2, 2.2, 165.0], "hit_object": "BaoLib_Step"}],
        "player_pos": [-205.0, 2.0, 160.0],
        "force_execute": force_execute,
        "live_game_state": live_state or {
            "active_quest": "S3_BreakSeal",
            "seal_broken": True,
            "nearby_objects": ["BaoLib_Main", "Seal_Rooftop_RedWall", "Npc_ShenQingyin", "Sign_包玉刚图书馆"],
        },
    }, timeout=15.0)
    if code != 200:
        return {"name": name, "ok": False, "error": f"start HTTP {code}: {txt[:120]}"}
    job_id = json.loads(txt).get("job_id")
    t0 = time.perf_counter()
    while time.perf_counter() - t0 < 120.0:
        time.sleep(1.5)
        pc, ptxt, _ = http_req("GET", f"/api/agent/react/job/{job_id}", None, timeout=10.0)
        if pc != 200:
            continue
        pj = json.loads(ptxt)
        if pj.get("state") in ("done", "error"):
            res = pj.get("result") or {}
            tools_used = [s.get("tool_name") for s in (res.get("steps") or [])]
            actions = [a.get("type") for a in (res.get("actions") or [])]
            return {
                "name": name,
                "ok": pj.get("state") == "done" and bool(res.get("ok")),
                "elapsed": round(time.perf_counter() - t0, 1),
                "steps": len(tools_used),
                "tools": tools_used,
                "actions": actions,
                "reply": (res.get("assistant_reply") or pj.get("error") or "")[:180],
            }
    return {"name": name, "ok": False, "error": "timeout > 120s"}


def test_parallel_llm_scenarios() -> list[dict]:
    print("\n=== [3] Parallel Multi-Scenario Capability Stress Test (4 concurrent real LLM turns) ===")
    scenarios = [
        (
            "gameplay_tuning",
            "map_edit",
            "把主角移速调快到 1.35 倍、跳跃增强，并把玩家传送到包玉刚图书馆，顺便播放古风校园 BGM。",
        ),
        (
            "art_and_texture",
            "map_edit",
            "包玉刚图书馆外墙太素了，帮我生成一张宋式青砖高精度纹理贴图并应用到 BaoLib_Main 上，再把场景改成黄昏氛围。",
        ),
        (
            "code_and_qa",
            "auto_test",
            "列出项目里所有任务和建筑生成相关脚本，顺便做一次全工程静态 QA 体检（检查 MeshCollider、JSON 合法性）并看看最近 Unity 日志有没有报错。",
        ),
        (
            "mini_quest_cg",
            "quest_gen",
            "先读取游戏现有主线，然后在思源湖边加一段 1 幕 3 步的短奇遇支线，配 1 张水墨 CG。",
        ),
    ]
    out = []
    with concurrent.futures.ThreadPoolExecutor(max_workers=4) as ex:
        futs = {ex.submit(run_async_react_scenario, n, d, m): n for (n, d, m) in scenarios}
        for f in concurrent.futures.as_completed(futs):
            r = f.result()
            out.append(r)
            print(f"  [{ 'PASS' if r.get('ok') else 'FAIL' }] {r['name']:18s} | {r.get('elapsed', 0):5.1f}s | tools={r.get('tools')} | actions={r.get('actions')}")
            print(f"         reply: {r.get('reply', r.get('error', ''))}")
    return out


if __name__ == "__main__":
    r1 = test_ddos_http_burst()
    r2 = test_sandbox_and_unit_tools()
    if "--full" in sys.argv:
        r3 = test_parallel_llm_scenarios()
    print("\n=== Audit Complete ===")
