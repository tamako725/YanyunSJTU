"""FastAPI Local Hub Server & Interactive Web Workbench (:17891) for YanyunForge."""

from __future__ import annotations

from dataclasses import asdict
from pathlib import Path
import subprocess
from typing import Any, Optional

from fastapi import FastAPI, HTTPException, Query
from fastapi.responses import FileResponse, HTMLResponse, Response
from pydantic import BaseModel

from yanyun_forge.agents.orchestrator import YanyunForgeOrchestrator
from yanyun_forge.agents.inengine_planner import plan_inengine_actions
from yanyun_forge.agents.react_agent import ReActAgentEngine
from yanyun_forge.agents.player_sim_tester import PlayerSimTestAgent


app = FastAPI(title="YanyunForge Agent Hub", version="2.0.0")
hub = YanyunForgeOrchestrator()
react_engine = ReActAgentEngine(hub.llm)
player_sim_tester = PlayerSimTestAgent(hub.llm)

WEB_DIR = Path(__file__).resolve().parent / "web"
CHARTS_DIR = hub.cfg.runs_dir / "charts"
OFFLINE_VIEWS_DIR = Path(hub.cfg.unity_project) / "TempPreview" / "views"
OFFLINE_UNITY_SNAPSHOT = Path(hub.cfg.unity_project) / "TempPreview" / "blockout_topdown.png"


class PcgRequest(BaseModel):
    prompt: str
    chapter_id: str = "ch_web_01"
    apply_to_unity: bool = False
    save_scene: bool = False
    use_memory: bool = True


class QaRequest(BaseModel):
    policy: str = "self_evolving"
    steps_budget: int = 24
    seed: int = 42


class UnityToolRequest(BaseModel):
    tool: str
    payload: Optional[Any] = None
    save_scene: bool = False


class InjectFaultRequest(BaseModel):
    fault_id: str = "ALL"


class InEnginePlanRequest(BaseModel):
    mode: str = "prop"
    instruction: str
    anchors: list[dict[str, Any]] = []
    player_pos: list[float] = [0.0, 0.0, 0.0]


class ReActStepRequest(BaseModel):
    session_id: str = ""
    domain: str = "map_edit"
    message: str
    anchors: list[dict[str, Any]] = []
    player_pos: list[float] = [0.0, 0.0, 0.0]
    force_execute: bool = False
    live_game_state: dict[str, Any] = {}


class ReActResetRequest(BaseModel):
    session_id: str = ""


class PlaytestPlanRequest(BaseModel):
    session_id: str = ""
    user_requirement: str = ""
    change_summary: str = ""
    builder_changes_count: int = 0
    targets: list[dict[str, Any]] = []
    player_pos: list[float] = [0.0, 2.0, 0.0]
    live_game_state: dict[str, Any] = {}


class PlaytestEvaluateRequest(BaseModel):
    test_run_id: str = ""
    session_id: str = ""
    user_requirement: str = ""
    change_summary: str = ""
    builder_changes_count: int = 0
    step_results: list[dict[str, Any]] = []
    runtime_exceptions: list[str] = []


@app.get("/health")
def api_health():
    return {
        "ok": True,
        "status": "healthy",
        "tools_count": len(react_engine.list_tools()),
        "running_jobs": react_engine.active_running_jobs_count(),
    }


@app.get("/api/status")
def api_status():
    st = hub.status_snapshot()
    st["offline_snapshot_available"] = OFFLINE_UNITY_SNAPSHOT.exists()
    return st


@app.get("/api/unity/viewport")
def api_unity_viewport(
    view: str = Query("lake"),
    w: int = Query(1280, ge=320, le=1920),
    h: int = Query(720, ge=180, le=1200),
):
    """Serve live real-time Unity Editor viewport JPEG when Bridge (:17890) is online,
    or fall back to the matching real 3D Unity GPU snapshot when Editor is closed."""
    live_bytes = hub.unity.fetch_live_viewport_jpg(view=view, width=w, height=h)
    if live_bytes:
        return Response(
            content=live_bytes,
            media_type="image/jpeg",
            headers={
                "Cache-Control": "no-store, no-cache, must-revalidate",
                "X-Unity-Live": "1",
                "X-Unity-View": view,
            },
        )

    safe_view = view.lower() if view.lower() in {"lake", "mainlib", "plaza", "isometric", "topdown"} else "lake"
    view_file = OFFLINE_VIEWS_DIR / f"{safe_view}.jpg"
    if view_file.exists():
        return FileResponse(
            view_file,
            media_type="image/jpeg",
            headers={
                "Cache-Control": "no-store",
                "X-Unity-Live": "0",
                "X-Unity-View": safe_view,
            },
        )

    if OFFLINE_UNITY_SNAPSHOT.exists():
        return FileResponse(
            OFFLINE_UNITY_SNAPSHOT,
            media_type="image/png",
            headers={
                "Cache-Control": "no-store",
                "X-Unity-Live": "0",
                "X-Unity-View": "offline_topdown",
            },
        )

    raise HTTPException(status_code=503, detail="Unity Bridge offline and no cached snapshot found")


@app.post("/api/unity/launch-editor")
def api_unity_launch_editor():
    """Launch Unity 6 Editor on YanyunSJTU so [InitializeOnLoad] ForgeBridgeServer (:17890) auto-starts."""
    if hub.unity.is_live_editor_available():
        return {"ok": True, "already_running": True, "message": "Unity Editor Bridge (:17890) 已在线"}
    exe = Path(hub.cfg.unity_exe)
    if not exe.exists():
        raise HTTPException(status_code=500, detail=f"Unity.exe not found: {exe}")
    subprocess.Popen(
        [str(exe), "-projectPath", hub.cfg.unity_project],
        stdout=subprocess.DEVNULL,
        stderr=subprocess.DEVNULL,
        creationflags=getattr(subprocess, "DETACHED_PROCESS", 0) | getattr(subprocess, "CREATE_NEW_PROCESS_GROUP", 0),
    )
    return {
        "ok": True,
        "already_running": False,
        "message": "已启动 Unity 6 编辑器，加载完成后 Bridge (:17890) 将自动上线并切换为实时 3D 渲染流。",
    }


@app.get("/api/memory")
def api_memory():
    rules = sorted(hub.memory.rules.values(), key=lambda r: (-r.hits, r.rule_id))
    return {"rules": [r.model_dump() for r in rules]}


@app.post("/api/memory/reset")
def api_memory_reset():
    hub.memory.clear()
    return {"ok": True, "memory_rules_count": len(hub.memory.rules)}


@app.get("/api/policy")
def api_policy():
    return {
        "total_steps": hub.policy.total_steps,
        "grid_cols": hub.policy.grid_cols,
        "grid_rows": hub.policy.grid_rows,
        "spatial_coverage": round(hub.policy.spatial_coverage_ratio(), 4),
        "arms": {
            k: {
                "pulls": v.pulls,
                "total_reward": round(v.total_reward, 3),
                "mean_reward": round(v.mean_reward, 3),
            }
            for k, v in hub.policy.arms.items()
        },
        "visit_grid": hub.policy.visit_grid,
        "anomaly_grid": hub.policy.anomaly_grid,
    }


@app.post("/api/policy/reset")
def api_policy_reset():
    hub.policy.reset()
    return {"ok": True, "total_steps": hub.policy.total_steps}


@app.get("/api/skills")
def api_skills():
    skills = sorted(hub.skills.skills.values(), key=lambda s: (-s.usage_count, s.name))
    return {"skills": [s.model_dump() for s in skills]}


@app.post("/api/pcg/generate")
def api_pcg_generate(req: PcgRequest):
    report = hub.pcg_agent.generate_chapter(
        user_request=req.prompt,
        chapter_id=req.chapter_id,
        use_memory=req.use_memory,
        max_retries=3,
        apply_to_unity=req.apply_to_unity,
        save_scene=req.save_scene,
    )
    return asdict(report)


@app.post("/api/qa/run")
def api_qa_run(req: QaRequest):
    if req.policy not in {"fixed_patrol", "random_explore", "self_evolving"}:
        raise HTTPException(status_code=400, detail=f"Unsupported policy: {req.policy}")
    report = hub.qa_agent.run_episode(
        policy_name=req.policy,
        steps_budget=max(5, min(100, req.steps_budget)),
        seed=req.seed,
    )
    return asdict(report)


@app.post("/api/testfix/inject")
def api_testfix_inject(req: InjectFaultRequest):
    fid = req.fault_id.strip().upper()
    if fid == "ALL":
        return hub.unity.call_tool("qa.inject_all_faults")
    if fid == "CLEAR":
        return hub.unity.call_tool("qa.clear_all_faults")
    return hub.unity.call_tool("qa.inject_fault", payload=fid)


@app.post("/api/testfix/scan")
def api_testfix_scan():
    return hub.unity.call_tool("scene.validate")


@app.post("/api/testfix/autofix")
def api_testfix_autofix():
    fix_res = hub.unity.call_tool("scene.autofix")
    recheck_res = hub.unity.call_tool("scene.validate")
    return {"ok": True, "autofix": fix_res, "recheck": recheck_res}


@app.post("/api/unity/call")
def api_unity_call(req: UnityToolRequest):
    return hub.unity.call_tool(req.tool, payload=req.payload, save_scene=req.save_scene)


@app.post("/api/agent/plan")
def api_agent_plan(req: InEnginePlanRequest):
    """Legacy single-step planner kept for backwards compatibility."""
    return plan_inengine_actions(
        llm=hub.llm,
        mode=req.mode,
        instruction=req.instruction,
        anchors=req.anchors,
        player_pos=req.player_pos,
    )


@app.post("/api/agent/react/step")
def api_agent_react_step(req: ReActStepRequest):
    """True ReAct Multi-Step Agent (sync convenience endpoint)."""
    return react_engine.run_turn(
        session_id=req.session_id,
        domain=req.domain,
        message=req.message,
        anchors=req.anchors,
        player_pos=req.player_pos,
        force_execute=req.force_execute,
        live_game_state=req.live_game_state,
    )


@app.get("/api/agent/tools")
def api_agent_tools():
    """Return the full catalog of atomic MCP tools exposed to the ReAct Agent."""
    return {
        "ok": True,
        "count": len(react_engine.list_tools()),
        "running_jobs": react_engine.active_running_jobs_count(),
        "tools": react_engine.list_tools(),
    }


@app.post("/api/agent/react/start")
def api_agent_react_start(req: ReActStepRequest):
    """Non-blocking async ReAct turn starter — never times out, streams steps via /job/{id}."""
    res = react_engine.start_async_turn(
        session_id=req.session_id,
        domain=req.domain,
        message=req.message,
        anchors=req.anchors,
        player_pos=req.player_pos,
        force_execute=req.force_execute,
        live_game_state=req.live_game_state,
    )
    if not res.get("ok"):
        raise HTTPException(status_code=int(res.get("error_code", 400)), detail=res.get("error", "request rejected"))
    return res


@app.get("/api/agent/react/job/{job_id}")
def api_agent_react_job(job_id: str):
    """Poll live Thought -> MCP Tool -> Observation progress for an active ReAct job."""
    return react_engine.get_job_status(job_id)


@app.post("/api/agent/react/reset")
def api_agent_react_reset(req: ReActResetRequest):
    if req.session_id:
        react_engine.reset_session(req.session_id)
    return {"ok": True}


@app.post("/api/agent/playtest/plan")
def api_agent_playtest_plan(req: PlaytestPlanRequest):
    """Independent Player-Sim Test Agent: designs pure player-behavior test plan (zero write tools)."""
    return player_sim_tester.plan_playtest(
        session_id=req.session_id,
        user_requirement=req.user_requirement,
        change_summary=req.change_summary,
        builder_changes_count=req.builder_changes_count,
        targets=req.targets,
        player_pos=req.player_pos,
        live_game_state=req.live_game_state,
    )


@app.post("/api/agent/playtest/evaluate")
def api_agent_playtest_evaluate(req: PlaytestEvaluateRequest):
    """Independent Player-Sim Test Agent: evaluates real Unity playtest telemetry and returns pass/fail + autofix work order."""
    return player_sim_tester.evaluate_playtest(
        test_run_id=req.test_run_id,
        session_id=req.session_id,
        user_requirement=req.user_requirement,
        change_summary=req.change_summary,
        builder_changes_count=req.builder_changes_count,
        step_results=req.step_results,
        runtime_exceptions=req.runtime_exceptions,
    )


@app.post("/api/unity/fault-heal")
def api_unity_fault_heal():
    return hub.qa_agent.verify_real_unity_self_heal()


@app.get("/api/charts/{filename}")
def api_chart(filename: str):
    allowed = {"pcg_evolution_curve.png", "qa_policy_comparison.png"}
    if filename not in allowed:
        raise HTTPException(status_code=404, detail="Chart not found")
    path = CHARTS_DIR / filename
    if not path.exists():
        raise HTTPException(status_code=404, detail="Chart file missing")
    return FileResponse(path, media_type="image/png")


@app.get("/", response_class=HTMLResponse)
def dashboard():
    index_path = WEB_DIR / "index.html"
    if not index_path.exists():
        return HTMLResponse("<h1>YanyunForge Web UI missing</h1>", status_code=500)
    return HTMLResponse(index_path.read_text(encoding="utf-8"))
