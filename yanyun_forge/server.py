"""FastAPI Local Hub Server & Interactive Dashboard (:17891) for YanyunForge."""

from __future__ import annotations

from dataclasses import asdict
from fastapi import FastAPI
from fastapi.responses import HTMLResponse
from pydantic import BaseModel

from yanyun_forge.agents.orchestrator import YanyunForgeOrchestrator


app = FastAPI(title="YanyunForge Agent Hub", version="1.0.0")
hub = YanyunForgeOrchestrator()


class PcgRequest(BaseModel):
    prompt: str
    chapter_id: str = "ch_web_01"
    apply_to_unity: bool = False


@app.get("/api/status")
def api_status():
    return hub.status_snapshot()


@app.get("/api/memory")
def api_memory():
    return {"rules": [r.model_dump() for r in hub.memory.rules.values()]}


@app.get("/api/skills")
def api_skills():
    return {"skills": [s.model_dump() for s in hub.skills.skills.values()]}


@app.post("/api/pcg/generate")
def api_pcg_generate(req: PcgRequest):
    report = hub.generate_chapter(req.prompt, chapter_id=req.chapter_id, apply_to_unity=req.apply_to_unity)
    return asdict(report)


@app.post("/api/qa/run")
def api_qa_run(steps_budget: int = 24):
    report = hub.run_qa_self_evolving(steps_budget=steps_budget)
    return asdict(report)


@app.get("/", response_class=HTMLResponse)
def dashboard():
    st = hub.status_snapshot()
    rules_html = "".join(
        f"<li><b>[{r.error_code}]</b> (hits={r.hits}) {r.constraint}</li>"
        for r in hub.memory.rules.values()
    ) or "<li>No evolved rules yet.</li>"
    skills_html = "".join(
        f"<li><b>[{s.domain}] {s.name}</b> — score={s.verified_score}, uses={s.usage_count}</li>"
        for s in hub.skills.skills.values()
    ) or "<li>No skills registered yet.</li>"

    return f"""<!doctype html>
<html><head><meta charset='utf-8'><title>YanyunForge Agent Hub</title>
<style>
body{{font-family:Segoe UI,sans-serif;background:#0f141a;color:#e6edf3;padding:24px;max-width:960px;margin:auto;}}
.card{{background:#18202a;border:1px solid #2b3644;border-radius:10px;padding:16px;margin-bottom:16px;}}
h1{{color:#e8cf8e;}} .badge{{display:inline-block;padding:3px 8px;border-radius:6px;background:#263445;margin-right:8px;}}
</style></head><body>
<h1>YanyunForge Self-Evolving Client Tooling Hub</h1>
<div class='card'>
  <span class='badge'>Model: {st['model']}</span>
  <span class='badge'>LLM Live: {st['llm_live']}</span>
  <span class='badge'>Unity Bridge: {st['unity_bridge_live']}</span>
  <span class='badge'>Memory Rules: {st['memory_rules_count']}</span>
  <span class='badge'>Skills: {st['skill_templates_count']}</span>
  <span class='badge'>QA Coverage: {st['qa_spatial_coverage']*100:.1f}%</span>
</div>
<div class='card'><h3>Layer 1: Evolved Constraint Memory</h3><ul>{rules_html}</ul></div>
<div class='card'><h3>Layer 3: Verified Skill & Regression Library</h3><ul>{skills_html}</ul></div>
</body></html>"""
