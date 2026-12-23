"""FastAPI Local Hub Server & Interactive Web Workbench (:17891) for YanyunForge."""

from __future__ import annotations

from dataclasses import asdict
from pathlib import Path
from typing import Any, Optional

from fastapi import FastAPI, HTTPException, Query
from fastapi.responses import FileResponse, HTMLResponse, Response
from pydantic import BaseModel

from yanyun_forge.agents.orchestrator import YanyunForgeOrchestrator


app = FastAPI(title="YanyunForge Agent Hub", version="1.2.0")
hub = YanyunForgeOrchestrator()

WEB_DIR = Path(__file__).resolve().parent / "web"
CHARTS_DIR = hub.cfg.runs_dir / "charts"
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


@app.get("/api/status")
def api_status():
    st = hub.status_snapshot()
    st["offline_snapshot_available"] = OFFLINE_UNITY_SNAPSHOT.exists()
    return st


@app.get("/api/unity/viewport")
def api_unity_viewport(
    view: str = Query("isometric"),
    w: int = Query(960, ge=320, le=1920),
    h: int = Query(540, ge=180, le=1200),
):
    """Serve live real-time Unity Editor viewport JPEG when Bridge (:17890) is online,
    or fall back to the real Unity 3D scene snapshot when Editor is closed."""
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
