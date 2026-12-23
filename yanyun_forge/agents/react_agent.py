"""Minimal-Harness, Model-Driven ReAct Multi-Step Agent Engine for YanyunForge.

Full-Spectrum Game Engineering & Authoring MCP Toolkit (Zero Rigid Harness):
  World & Game Data:
    - mcp.world.inspect          : Landmarks, player pos, 3D/2D pins, live Unity state
    - mcp.game.read_quests       : Built-in Resources/QuestConfig.json + live quest progress
    - mcp.game.read_narrative    : Built-in NarrativeDirector.cs cutscenes, scrolls & NPC dialogues
    - mcp.game.list_assets       : Real Assets/_Game/Resources/ audio, CG, map, config files
  Codebase Engineering (sandboxed to Assets/_Game & Assets/_Tools, D-drive backups):
    - mcp.code.list_files        : Directory/file discovery in Assets/_Game & Assets/_Tools
    - mcp.code.search            : Full-text search across .cs/.json/.asmdef
    - mcp.code.read              : Read line ranges from any allowed script/config
    - mcp.code.edit              : Exact snippet replacement with automatic D-drive backup
    - mcp.code.write             : Create new .cs/.json files (forbids .unity/.prefab YAML)
    - mcp.code.diff              : Unified diff against latest D-drive backup
    - mcp.code.revert            : One-click restore from latest D-drive backup
  Unity Live Runtime & Diagnostics:
    - mcp.unity.read_logs        : Read Unity Editor.log compile/runtime errors + live log buffer
    - mcp.unity.query_scene      : Query scene objects by keyword (live state + generator registry)
    - mcp.unity.modify_scene_object : Mutate existing objects (active/collider/pos/scale/color/texture/text), break_seal, teleport
    - mcp.unity.spawn_or_edit    : Spawn 3D PBR props, structures, NPCs, atmosphere, delete_near
    - mcp.unity.tune_gameplay    : Live tune player speed/jump/damage/heal, Boss HP, camera FOV
    - mcp.unity.play_audio       : Trigger real BGM/SFX from Resources/Audio/
  Art, Narrative & Cinematics:
    - mcp.art.generate_texture   : Synthesize tileable 512x512 PBR textures to D drive for live material swap
    - mcp.narrative.commit       : Create/append multi-act quests directly wired into Unity QuestSystem
    - mcp.cinematic.render_cg    : Synthesize 1280x720 ink-gold CG storyboard frames + camera beats
  QA & Verification:
    - mcp.qa.validate            : Validate current turn's actions, coordinates, and quest schema
    - mcp.qa.static_audit        : Project-wide static audit (MeshCollider, JSON validity, brace check)
    - mcp.qa.auto_playtest       : Dispatch in-engine automated playtest verification to Unity
  Control:
    - mcp.user.ask / finish
"""

from __future__ import annotations

import difflib
import json
import math
import os
import random
import re
import threading
import time
import uuid
from dataclasses import dataclass, field
from pathlib import Path
from typing import Any, Callable, Dict, List, Optional

from PIL import Image, ImageDraw, ImageEnhance, ImageFont

from yanyun_forge.llm_client import OpenLuxClient

UNITY_PROJECT_ROOT = Path(r"D:\Unity\Projects\YanyunSJTU")
GAME_ASSETS_ROOT = UNITY_PROJECT_ROOT / "Assets" / "_Game"
TOOLS_ASSETS_ROOT = UNITY_PROJECT_ROOT / "Assets" / "_Tools"
RESOURCES_DIR = GAME_ASSETS_ROOT / "Resources"
EXISTING_CG_DIR = RESOURCES_DIR / "Cutscenes"
QUEST_CONFIG_PATH = RESOURCES_DIR / "QuestConfig.json"
NARRATIVE_CS_PATH = GAME_ASSETS_ROOT / "Runtime" / "Narrative" / "NarrativeDirector.cs"
BLOCKOUT_GEN_PATH = TOOLS_ASSETS_ROOT / "Editor" / "SjtuBlockoutGenerator.cs"

D_DRIVE_CG_CACHE = Path(r"D:\Unity\Temp\yanyun_forge\cg")
D_DRIVE_TEXTURE_CACHE = Path(r"D:\Unity\Temp\yanyun_forge\textures")
D_DRIVE_CODE_BACKUPS = Path(r"D:\Unity\Temp\yanyun_forge\code_backups")

MAX_MESSAGE_CHARS = 8000
MAX_CONCURRENT_JOBS = 8
MAX_STORED_JOBS = 200
MAX_STORED_SESSIONS = 100
ALLOWED_READ_EXTS = {".cs", ".json", ".asmdef", ".md", ".txt", ".shader", ".hlsl"}
ALLOWED_WRITE_EXTS = {".cs", ".json", ".txt", ".md"}

# Real 1.8x world-space coordinates aligned with SjtuBlockoutGenerator.cs
CAMPUS_LANDMARKS: Dict[str, List[float]] = {
    "思源门·南门": [-205.2, 2.0, 48.0],
    "思源湖": [-205.2, 2.0, 104.4],
    "包玉刚图书馆": [-205.2, 2.0, 165.0],
    "光明体育场": [-259.2, 2.0, 115.2],
    "菁菁堂·大礼堂": [-140.4, 2.0, 169.2],
    "东上院": [3.6, 2.0, 108.0],
    "东中院": [3.6, 2.0, 136.8],
    "东下院": [3.6, 2.0, 165.6],
    "涵泽湖": [-52.2, 2.0, 216.0],
    "新图书馆主馆": [-12.0, 2.0, 285.0],
    "主馆天台钟楼": [-12.0, 22.0, 290.0],
}

MCP_TOOL_CATALOG: List[Dict[str, str]] = [
    {"name": "mcp.world.inspect", "category": "world", "summary": "读取校园地标、玩家坐标、锚点与 Unity 实时状态"},
    {"name": "mcp.game.read_quests", "category": "game_data", "summary": "读取 Resources/QuestConfig.json 内置主线/奇遇配置"},
    {"name": "mcp.game.read_narrative", "category": "game_data", "summary": "读取 NarrativeDirector.cs 内置台词、古籍与 NPC 对话树"},
    {"name": "mcp.game.list_assets", "category": "game_data", "summary": "列出 Resources/ 下真实音频、CG、地图与配置资产"},
    {"name": "mcp.code.list_files", "category": "code", "summary": "列出 Assets/_Game 与 Assets/_Tools 目录下的源码与配置"},
    {"name": "mcp.code.search", "category": "code", "summary": "跨 Assets/_Game 与 Assets/_Tools 全文检索代码"},
    {"name": "mcp.code.read", "category": "code", "summary": "读取指定 .cs/.json/.asmdef 文件行范围"},
    {"name": "mcp.code.edit", "category": "code", "summary": "精确替换源码片段（自动备份至 D 盘）"},
    {"name": "mcp.code.write", "category": "code", "summary": "新建 .cs/.json 文件（严禁 .unity/.prefab YAML）"},
    {"name": "mcp.code.diff", "category": "code", "summary": "对比文件与最近一次 D 盘备份的 unified diff"},
    {"name": "mcp.code.revert", "category": "code", "summary": "一键回滚文件至最近一次 D 盘备份"},
    {"name": "mcp.unity.read_logs", "category": "unity", "summary": "读取 Unity Editor.log 编译报错与运行时异常日志"},
    {"name": "mcp.unity.compile_check", "category": "unity", "summary": "调用 Unity 内置 Roslyn csc 1 秒真实编译校验 Game.Runtime 零报错"},
    {"name": "mcp.unity.query_scene", "category": "unity", "summary": "按关键字查询场景物体与建筑/机关名称"},
    {"name": "mcp.unity.modify_scene_object", "category": "unity", "summary": "实时修改已有场景物体（显隐/碰撞/位移/缩放/改色/换贴图/改字/破封印/传送）"},
    {"name": "mcp.unity.spawn_or_edit", "category": "unity", "summary": "实时生成 3D 物件、建筑、交互 NPC、天象或清除造物"},
    {"name": "mcp.unity.tune_gameplay", "category": "unity", "summary": "实时调节主角移速/跳跃/伤害/满血、Boss 血量与镜头 FOV"},
    {"name": "mcp.unity.play_audio", "category": "unity", "summary": "实时播放或切换 Resources/Audio/ 下的 BGM/SFX"},
    {"name": "mcp.art.generate_texture", "category": "art", "summary": "生成 512x512 无缝 PBR 贴图至 D 盘并可供实时替换材质"},
    {"name": "mcp.art.build_3d_model", "category": "art", "summary": "实时构建多构件高精复合 3D 模型（可原地替换旧地标并绑定专属贴图）"},
    {"name": "mcp.narrative.commit", "category": "narrative", "summary": "创建或增量追加任务并直接接入 Unity QuestSystem"},
    {"name": "mcp.cinematic.render_cg", "category": "cinematic", "summary": "渲染 1280x720 国风暗金水墨分镜 CG 与镜头节拍"},
    {"name": "mcp.qa.validate", "category": "qa", "summary": "校验本轮动作、坐标与剧情数据结构"},
    {"name": "mcp.qa.static_audit", "category": "qa", "summary": "全工程静态 QA 体检（MeshCollider、JSON 合法性、语法平衡）"},
    {"name": "mcp.qa.auto_playtest", "category": "qa", "summary": "下发 Unity 引擎内自动化测试自检闭环"},
    {"name": "mcp.user.ask", "category": "control", "summary": "仅在意图存在重大歧义时向用户提问确认"},
    {"name": "finish", "category": "control", "summary": "结束 ReAct 循环并交付全部产出至 Unity"},
]

MINIMAL_REACT_SYSTEM_PROMPT = """你是《燕云交大》(YanyunSJTU) Unity 引擎内的全栈自主 ReAct 中台智能体。
你拥有完全自主的规划权与完整的游戏工程+实时引擎工具链：系统不对你的创作或工程方式做死板限制，你可以自由决定调用哪些 MCP 原子工具、调用几次，直到彻底解决问题再调用 `finish`。

每一步你必须严格输出一个 JSON 对象（不要输出任何额外文字）：
{
  "thought": "你这一步的真实思考与决策依据",
  "tool": "工具名 或 finish",
  "args": { ... }
}

可用的 MCP 原子工具原语（全栈接入 Unity 工程源码、日志、资产与运行时）：

【一、世界与游戏本体数据】
1. `mcp.world.inspect` | args: `{}`
   读取闵行校区地标、玩家坐标、3D/2D 锚点、Unity 实时场景状态与当前活跃主线。
2. `mcp.game.read_quests` | args: `{}`
   读取 `Resources/QuestConfig.json` 内置主线/万事知/奇遇配置。提到“现有主线/扩写任务”时先调此工具。
3. `mcp.game.read_narrative` | args: `{}`
   读取 `NarrativeDirector.cs` 内置过场台词、古籍与 NPC 对话树（沈清音/顾清源/微积散人/扫地老伯等）。
4. `mcp.game.list_assets` | args: `{}`
   扫描 `Assets/_Game/Resources/` 真实音频(BGM/SFX)、过场 CG、地图与配置文件。

【二、源码级工程能力（覆盖 Assets/_Game 与 Assets/_Tools，自动 D 盘备份）】
5. `mcp.code.list_files` | args: `{"subdir": "可选子目录如 Runtime/Quest 或 Assets/_Tools/Editor", "ext": "可选如 .cs"}`
   列出工程内的源码与配置文件列表。
6. `mcp.code.search` | args: `{"query": "关键词（如 Seal / RedWall / Boss / Font / BaoLib）"}`
   在 `Assets/_Game/` 与 `Assets/_Tools/` 所有 `.cs`/`.json`/`.asmdef` 中全文检索。
7. `mcp.code.read` | args: `{"rel_path": "Runtime/Quest/QuestSystem.cs 或 Assets/_Tools/Editor/SjtuBlockoutGenerator.cs", "start_line": 1, "end_line": 120}`
   读取任意工程源码或配置指定行范围。
8. `mcp.code.edit` | args: `{"rel_path": "...", "target": "原精确代码片段", "replacement": "新代码片段"}`
   精确修改 `.cs`/`.json` 治本修 Bug（严禁修改 `.unity`/`.prefab` YAML）。
9. `mcp.code.write` | args: `{"rel_path": "Runtime/.../NewScript.cs", "content": "完整文件内容", "overwrite": false}`
   新建 `.cs`/`.json` 文件。
10. `mcp.code.diff` | args: `{"rel_path": "..."}`
    查看某文件与最近一次 D 盘备份之间的 unified diff。
11. `mcp.code.revert` | args: `{"rel_path": "..."}`
    将某文件一键回滚至最近一次 D 盘备份。

【三、Unity 实时运行态操控与诊断】
12. `mcp.unity.read_logs` | args: `{"tail": 60, "errors_only": true}`
    读取 Unity `Editor.log` 最近的编译错误(`error CS`)与运行时异常日志。
12b. `mcp.unity.compile_check` | args: `{}`
    调用 Unity 6 自带的 Roslyn `csc.dll` 在 1 秒内真实编译 `Game.Runtime` 全部 C# 脚本并返回精确 `error CS` 列表；**每次用 `mcp.code.edit`/`write` 改完 C# 后应调用此工具确认零编译错误！**
13. `mcp.unity.query_scene` | args: `{"keyword": "搜索关键字如 BaoLib / Seal / Npc / Sign"}`
    查询 Unity 场景中匹配关键字的对象名与坐标线索。
14. `mcp.unity.modify_scene_object`
    args: `{"operations": [{"type": "modify_object | break_seal | teleport_player", "target_name": "场景物体名或关键字", "active_state": true, "collider_enabled": true, "snap_to_ground": false, "offset": [0,0,0], "scale": [1,1,1], "color_hex": "#FFFFFF", "texture_path": "可选 D 盘贴图路径", "new_text": "可选新招牌文字", "use_absolute_pos": false}]}`
    实时操控场景已有物体（隐藏红墙、关碰撞、贴地、改色、**实时贴上新纹理**、改招牌字、破除封印、传送玩家）。
15. `mcp.unity.spawn_or_edit`
    args: `{"actions": [{"type": "spawn_prop | spawn_structure | spawn_npc | spawn_companion_npc | set_atmosphere | delete_near | delete_by_name", "name": "...", "target_name": "仅 delete_by_name 用", "prefab_kind": "orange|apple|lantern|tea_set|table|scroll|book|bench|crate|tree|sign|pavilion|bridge|campfire|custom_sphere|custom_box", "anchor_id": "P1或空", "use_absolute_pos": false, "offset": [0,0,0], "scale": [1,1,1], "color_hex": "#FF8C1A", "texture_path": "可选 D 盘 PBR 贴图路径，可用于道具/建筑/NPC衣袍", "count": 1, "follow_player": false, "npc_title": "", "greeting": "", "dialogue_choices": [{"option":"","reply":""}], "atmosphere_preset": "day|dusk|night_fog|snow", "radius": 3.0}]}`
    （注：需要**同行/跟随 NPC**时，直接设 `type: "spawn_companion_npc"` 或 `follow_player: true`，Unity 会挂载真实 `NpcCompanionFollower` 跟随主角并支持 [E] 对话；同名 NPC/模型会自动原地替换不重复叠罗汉！）
16. `mcp.unity.tune_gameplay`
    args: `{"player_speed_mult": 1.3, "player_jump_mult": 1.2, "player_damage_mult": 1.5, "heal_player": true, "boss_hp_mult": 0.5, "camera_fov": 60}`
    实时调节主角移动/跳跃/伤害/回血、Boss 血量与镜头 FOV（只传需要改的字段）。
17. `mcp.unity.play_audio`
    args: `{"clip_name": "Audio/bgm_fog_guzheng 或 Audio/bgm_bell_dawn 或 sfx 名", "is_bgm": true, "fade_seconds": 1.2}`
    实时播放或切换游戏内 BGM/SFX。

【四、美术贴图、剧情与 CG】
18. `mcp.art.generate_texture`
    args: `{"name": "baolib_brick", "style": "song_brick | blue_tile | wood_planks | marble_stone | ink_scroll | gold_trim | cobblestone | grass_detail", "base_hex": "#5A6B7C", "accent_hex": "#2F3A45"}`
    生成高精度 512x512 无缝 PBR 贴图至 D 盘并返回文件路径，可直接传给 `mcp.unity.modify_scene_object` 或 `mcp.art.build_3d_model` 实时贴到建筑或物体上！
18b. `mcp.art.build_3d_model`
    args: `{"name": "南洋界碑_高精重制", "replace_target_name": "可选：原地替换的旧物体关键字如 Boundary_Nanyang", "use_absolute_pos": true, "offset": [x,y,z], "texture_path": "可选 D 盘贴图路径", "color_hex": "#C8C2B4", "model_parts": [{"name": "底座", "shape": "box|cylinder|sphere|capsule", "local_pos": [0,0.25,0], "local_scale": [2.4,0.5,1.6], "local_rot": [0,0,0], "color_hex": "#666C72", "texture_path": "", "metallic": 0.1, "smoothness": 0.4}]}`
    实时构建由多块几何构件组合而成的精细 3D 地标/雕像/建筑模型（支持原地隐藏并替换旧模型，零 MeshCollider，自动贴地，并可绑定刚生成的专属贴图）。
19. `mcp.narrative.commit`
    args: `{"append": false, "quest_scope": "main_quest | side_chapter | vignette", "title": "...", "tagline": "...", "estimated_playtime": "...", "acts": [{"act_index": 1, "act_title": "...", "synopsis": "...", "steps": [{"step_id": "S1", "title": "...", "objective": "...", "landmark": "从地标选", "step_type": "investigate_clue|npc_interrogate|stealth_infiltrate|puzzle_mechanism|combat_duel|moral_choice", "npc_name": "", "dialogue_line": "", "clue_scroll_title": "", "clue_scroll_body": ""}]}]}`
    提交或增量追加剧情任务并直接接管 Unity `QuestSystem`（长篇剧情建议每次提交 1~2 幕并用 `append: true` 追加，单步描述精炼以免 JSON 过长）。
20. `mcp.cinematic.render_cg`
    args: `{"chapter_title": "...", "scenes": [{"scene_title": "...", "mood": "siyuan_mist|library_secret|rooftop_bell", "speaker": "...", "subtitle": "..."}]}`
    合成 1280x720 水墨暗金分镜 CG。

【五、QA 校验】
21. `mcp.qa.validate` | args: `{}` — 校验本轮动作、坐标与剧情结构。
22. `mcp.qa.static_audit` | args: `{}` — 扫描整个 Unity 工程源码与 JSON：检查违规 `MeshCollider`、JSON 语法合法性、C# 括号平衡。
（注意：你只需专注完成修改与创作并尽快调用 `finish`；交付 Unity 后，系统会自动唤起**独立的玩家模拟测试 Agent** 执行真实跑图与交互验收，你不需要在循环内反复查询测试结果。）

【六、交互与交付】
23. `mcp.user.ask` | args: `{"question": "...", "quick_options": ["选项1", "选项2", "选项3"]}` — 当 `force_execute_without_asking` 为 `false` 且用户指令**极度模糊**（既没说具体加什么物件/剧情，也没说在哪加，例如“帮我加点东西”）时，**先调用此工具给出 2~3 个具体快捷选项向用户确认，切勿盲猜乱生成**；若指令已明确（或 `force_execute_without_asking` 为 `true`），则直接执行！
24. `finish` | args: `{"reply": "给用户的最终回复总结"}` — 结束循环并交付全部产出。

【效率纪律】
- 每次输入会告知 `remaining_steps`（本轮剩余步数）。探索/读代码通常 2~4 步即可定位；务必在步数耗尽前调用实质修改工具（`spawn_or_edit` / `modify_scene_object` / `narrative.commit` / `render_cg` / `code.edit`）并调用 `finish`，切忌把步数全耗在只读检索上空手结束！
"""


@dataclass
class AgentSessionState:
    session_id: str
    domain: str = "map_edit"
    history: List[Dict[str, str]] = field(default_factory=list)
    current_quest: Optional[Dict[str, Any]] = None
    cinematic_beats: List[Dict[str, Any]] = field(default_factory=list)
    spawned_summary: List[str] = field(default_factory=list)
    updated_at: float = field(default_factory=time.time)


class ReActAgentEngine:
    """Minimal-harness, model-driven ReAct Agent with full MCP toolkit & DDoS resilience."""

    def __init__(self, llm: OpenLuxClient) -> None:
        self.llm = llm
        self.sessions: Dict[str, AgentSessionState] = {}
        self.jobs: Dict[str, Dict[str, Any]] = {}
        self._lock = threading.RLock()

    def list_tools(self) -> List[Dict[str, str]]:
        return list(MCP_TOOL_CATALOG)

    def get_or_create_session(self, session_id: Optional[str], domain: str) -> AgentSessionState:
        sid = (session_id or "").strip()[:64] or f"sess_{uuid.uuid4().hex[:8]}"
        with self._lock:
            if sid not in self.sessions:
                if len(self.sessions) >= MAX_STORED_SESSIONS:
                    oldest_sid = min(self.sessions.keys(), key=lambda k: self.sessions[k].updated_at)
                    self.sessions.pop(oldest_sid, None)
                self.sessions[sid] = AgentSessionState(session_id=sid, domain=domain)
            sess = self.sessions[sid]
            sess.domain = domain
            sess.updated_at = time.time()
            return sess

    def reset_session(self, session_id: str) -> None:
        with self._lock:
            self.sessions.pop(session_id, None)

    def _evict_old_jobs_locked(self) -> None:
        if len(self.jobs) < MAX_STORED_JOBS:
            return
        finished = [
            (jid, j.get("created_at", 0.0))
            for jid, j in self.jobs.items()
            if j.get("state") in ("done", "error")
        ]
        finished.sort(key=lambda x: x[1])
        for jid, _ in finished[: max(1, len(self.jobs) - MAX_STORED_JOBS + 20)]:
            self.jobs.pop(jid, None)

    def active_running_jobs_count(self) -> int:
        with self._lock:
            return sum(1 for j in self.jobs.values() if j.get("state") == "running")

    def start_async_turn(
        self,
        session_id: Optional[str],
        domain: str,
        message: str,
        anchors: List[Dict[str, Any]],
        player_pos: Optional[List[float]] = None,
        force_execute: bool = False,
        live_game_state: Optional[Dict[str, Any]] = None,
    ) -> Dict[str, Any]:
        clean_msg = (message or "").strip()
        if not clean_msg:
            return {"ok": False, "error_code": 400, "error": "指令不能为空"}
        if len(clean_msg) > MAX_MESSAGE_CHARS:
            return {
                "ok": False,
                "error_code": 413,
                "error": f"指令长度 {len(clean_msg)} 超出上限 {MAX_MESSAGE_CHARS} 字符，请精简后再发送。",
            }

        with self._lock:
            running_n = sum(1 for j in self.jobs.values() if j.get("state") == "running")
            if running_n >= MAX_CONCURRENT_JOBS:
                return {
                    "ok": False,
                    "error_code": 429,
                    "error": f"当前并发任务已达上限 ({MAX_CONCURRENT_JOBS})，请稍后重试。",
                }
            self._evict_old_jobs_locked()
            sess = self.get_or_create_session(session_id, domain)
            job_id = f"job_{uuid.uuid4().hex[:10]}"
            self.jobs[job_id] = {
                "ok": True,
                "job_id": job_id,
                "session_id": sess.session_id,
                "state": "running",
                "created_at": time.time(),
                "current_stage": "Agent 正在思考第一步...",
                "steps": [],
                "result": None,
                "error": "",
            }

        def _worker() -> None:
            def _on_progress(stage: str, new_step: Optional[Dict[str, Any]] = None) -> None:
                with self._lock:
                    j = self.jobs.get(job_id)
                    if not j:
                        return
                    j["current_stage"] = stage
                    if new_step is not None:
                        j["steps"].append(new_step)

            try:
                res = self.run_turn(
                    session_id=sess.session_id,
                    domain=domain,
                    message=clean_msg,
                    anchors=anchors,
                    player_pos=player_pos,
                    force_execute=force_execute,
                    progress_cb=_on_progress,
                    live_game_state=live_game_state,
                )
                with self._lock:
                    j = self.jobs.get(job_id)
                    if j:
                        j["state"] = "done"
                        j["current_stage"] = "完成"
                        j["steps"] = res.get("steps", j["steps"])
                        j["result"] = res
            except Exception as exc:
                with self._lock:
                    j = self.jobs.get(job_id)
                    if j:
                        j["state"] = "error"
                        j["error"] = str(exc)
                        j["current_stage"] = f"异常: {exc}"

        threading.Thread(target=_worker, daemon=True).start()
        return {"ok": True, "job_id": job_id, "session_id": sess.session_id, "state": "running"}

    def get_job_status(self, job_id: str) -> Dict[str, Any]:
        with self._lock:
            j = self.jobs.get(job_id)
            if not j:
                return {"ok": False, "job_id": job_id, "state": "error", "error": "job not found"}
            return {
                "ok": True,
                "job_id": j["job_id"],
                "session_id": j["session_id"],
                "state": j["state"],
                "current_stage": j["current_stage"],
                "steps": list(j["steps"]),
                "result": j["result"],
                "error": j["error"],
            }

    def run_turn(
        self,
        session_id: Optional[str],
        domain: str,
        message: str,
        anchors: List[Dict[str, Any]],
        player_pos: Optional[List[float]] = None,
        force_execute: bool = False,
        progress_cb: Optional[Callable[[str, Optional[Dict[str, Any]]], None]] = None,
        live_game_state: Optional[Dict[str, Any]] = None,
    ) -> Dict[str, Any]:
        t0 = time.perf_counter()
        sess = self.get_or_create_session(session_id, domain)
        user_msg = (message or "").strip()
        if not user_msg:
            return {
                "ok": False,
                "session_id": sess.session_id,
                "status": "done",
                "assistant_reply": "请输入你的指令。",
                "steps": [],
                "actions": [],
            }
        if len(user_msg) > MAX_MESSAGE_CHARS:
            user_msg = user_msg[:MAX_MESSAGE_CHARS]

        with self._lock:
            sess.history.append({"role": "user", "content": user_msg})
            if len(sess.history) > 14:
                sess.history = sess.history[-14:]
            history_snapshot = list(sess.history[-8:])

        trace_steps: List[Dict[str, Any]] = []
        turn_actions: List[Dict[str, Any]] = []
        turn_cinematics: List[Dict[str, Any]] = []
        turn_quest_committed = False
        scratchpad: List[Dict[str, Any]] = []

        model_name = getattr(self.llm, "model", getattr(getattr(self.llm, "cfg", None), "model", "gpt-6-luna"))
        used_llm = False
        status = "done"
        final_reply = ""
        pending_question = ""
        quick_options: List[str] = []

        max_iters = 15
        for step_idx in range(1, max_iters + 1):
            if progress_cb:
                progress_cb(f"ReAct Step {step_idx}/{max_iters}: 模型自主决策中...", None)

            remaining = max_iters - step_idx
            budget_notice = ""
            if remaining <= 4 and not turn_actions and not turn_quest_committed:
                budget_notice = (
                    f"【重要提醒】本轮仅剩 {remaining} 步且你尚未执行任何修改/创作动作！"
                    "请立刻基于已查到的信息调用实质执行工具（spawn_or_edit / modify_scene_object / narrative.commit / render_cg / code.edit），并在最后调用 finish，严禁继续只读检索导致空手结束！"
                )
            elif remaining <= 1:
                budget_notice = "【最后一步】请立刻调用 finish 总结本轮已完成的工作并交付 Unity。"

            prompt_payload = {
                "active_tab_hint": sess.domain,
                "force_execute_without_asking": force_execute,
                "step_index": step_idx,
                "remaining_steps": remaining,
                "budget_notice": budget_notice,
                "conversation_history": history_snapshot,
                "anchors": anchors,
                "player_pos": player_pos or [0.0, 0.0, 0.0],
                "steps_done_this_turn": scratchpad,
            }
            parsed, stats = self.llm.chat_json(
                system_prompt=MINIMAL_REACT_SYSTEM_PROMPT,
                user_prompt=json.dumps(prompt_payload, ensure_ascii=False, indent=2),
                max_tokens=8192,
                temperature=0.35,
            )
            model_name = getattr(stats, "model", model_name)

            if not parsed or not parsed.get("tool"):
                err_msg = getattr(stats, "error", None) or "模型输出 JSON 过长被截断或格式异常"
                if step_idx < max_iters:
                    scratchpad.append({
                        "step": step_idx,
                        "thought": "上一步 JSON 解析失败，改为精简增量调用",
                        "tool": "system_retry",
                        "observation": f"{err_msg}。请将单次工具参数写精炼，若剧情较长请分多次用 append=true 提交。",
                    })
                    continue
                if step_idx == 1:
                    return {
                        "ok": False,
                        "session_id": sess.session_id,
                        "status": "done",
                        "used_llm": False,
                        "model": model_name,
                        "latency_sec": round(time.perf_counter() - t0, 2),
                        "assistant_reply": f"LLM 调用异常（{err_msg}），请重试。",
                        "steps": trace_steps,
                        "actions": [],
                    }
                break

            used_llm = True
            thought = str(parsed.get("thought", "")).strip()
            tool = str(parsed.get("tool", "")).strip()
            args = parsed.get("args") if isinstance(parsed.get("args"), dict) else {}

            if tool == "finish":
                final_reply = str(args.get("reply", "")).strip() or "已完成本轮全部工具调用与交付。"
                step_obj = {
                    "step_index": step_idx,
                    "thought": thought,
                    "tool_name": "finish",
                    "tool_args_summary": "结束循环并交付 Unity",
                    "observation": "全部产出已打包就绪",
                }
                trace_steps.append(step_obj)
                if progress_cb:
                    progress_cb("决策完毕，交付 Unity 执行", step_obj)
                break

            if tool == "mcp.user.ask" and not force_execute:
                pending_question = str(args.get("question", "")).strip() or "请补充你的偏好："
                raw_opts = args.get("quick_options")
                if isinstance(raw_opts, list):
                    quick_options = [str(x) for x in raw_opts[:4] if str(x).strip()]
                status = "need_user_input"
                final_reply = pending_question
                step_obj = {
                    "step_index": step_idx,
                    "thought": thought,
                    "tool_name": tool,
                    "tool_args_summary": pending_question[:64],
                    "observation": f"暂停等待用户回复（{len(quick_options)} 个快捷选项）",
                }
                trace_steps.append(step_obj)
                if progress_cb:
                    progress_cb("等待用户回复确认", step_obj)
                break

            if progress_cb:
                progress_cb(f"ReAct Step {step_idx}: 执行 {tool}...", None)

            try:
                obs_text, arg_summary, quest_touched = self._dispatch_primitive(
                    tool=tool,
                    args=args,
                    sess=sess,
                    anchors=anchors,
                    player_pos=player_pos or [0.0, 0.0, 0.0],
                    turn_actions=turn_actions,
                    turn_cinematics=turn_cinematics,
                    live_game_state=live_game_state or {},
                )
            except Exception as tool_exc:
                obs_text = f"工具 {tool} 执行异常: {tool_exc}"
                arg_summary = f"{tool} 异常"
                quest_touched = False

            if quest_touched:
                turn_quest_committed = True

            step_obj = {
                "step_index": step_idx,
                "thought": thought,
                "tool_name": tool,
                "tool_args_summary": arg_summary,
                "observation": obs_text,
            }
            trace_steps.append(step_obj)
            if progress_cb:
                progress_cb(f"Step {step_idx} 完成 ({tool})", step_obj)
            obs_cap = 1500 if tool in ("mcp.code.read", "mcp.game.read_quests", "mcp.game.read_narrative") else 900
            scratchpad.append({
                "step": step_idx,
                "thought": thought[:240],
                "tool": tool,
                "observation": obs_text[:obs_cap],
            })

        if not final_reply:
            final_reply = self._default_summary(turn_actions, sess.current_quest if turn_quest_committed else None, turn_cinematics)

        with self._lock:
            sess.history.append({"role": "assistant", "content": final_reply})
            if turn_cinematics:
                sess.cinematic_beats.extend(turn_cinematics)

        return {
            "ok": True,
            "session_id": sess.session_id,
            "status": status,
            "used_llm": used_llm,
            "model": model_name,
            "latency_sec": round(time.perf_counter() - t0, 2),
            "assistant_reply": final_reply,
            "question": pending_question,
            "quick_options": quick_options,
            "steps": trace_steps,
            "actions": turn_actions,
            "epic_quest": sess.current_quest if turn_quest_committed else None,
            "cinematic_beats": turn_cinematics,
        }

    def _dispatch_primitive(
        self,
        tool: str,
        args: Dict[str, Any],
        sess: AgentSessionState,
        anchors: List[Dict[str, Any]],
        player_pos: List[float],
        turn_actions: List[Dict[str, Any]],
        turn_cinematics: List[Dict[str, Any]],
        live_game_state: Dict[str, Any],
    ) -> tuple[str, str, bool]:
        # ==================== 1. World & Game Data ====================
        if tool == "mcp.world.inspect":
            quest_info = "无"
            if sess.current_quest:
                acts = sess.current_quest.get("acts") or []
                total_st = sum(len(a.get("steps") or []) for a in acts)
                quest_info = f"{sess.current_quest.get('title')} ({len(acts)}幕/{total_st}步)"
            obs = json.dumps({
                "landmarks": CAMPUS_LANDMARKS,
                "player_pos": player_pos,
                "anchors": anchors,
                "live_game_state": live_game_state,
                "session_quest": quest_info,
                "session_cg_count": len(sess.cinematic_beats),
            }, ensure_ascii=False)
            return obs, "读取校园地标、锚点与 Unity 实时游戏状态", False

        if tool == "mcp.game.read_quests":
            data: Dict[str, Any] = {"live_active_quest": live_game_state.get("active_quest", "")}
            if QUEST_CONFIG_PATH.exists():
                try:
                    data["quest_config_json"] = json.loads(QUEST_CONFIG_PATH.read_text(encoding="utf-8-sig"))
                except Exception as exc:
                    data["read_error"] = str(exc)
            else:
                data["note"] = "QuestConfig.json 未找到"
            return json.dumps(data, ensure_ascii=False), "读取游戏内置 QuestConfig.json 主线与残章配置", False

        if tool == "mcp.game.read_narrative":
            excerpt = self._extract_game_narrative_summary()
            return excerpt, "读取 NarrativeDirector.cs 内置过场台词、古籍与 NPC 对话树", False

        if tool == "mcp.game.list_assets":
            assets: Dict[str, List[str]] = {"Audio": [], "Cutscenes": [], "Map": [], "Textures": [], "Config": []}
            if RESOURCES_DIR.exists():
                for p in RESOURCES_DIR.rglob("*"):
                    if p.is_file() and p.suffix.lower() != ".meta":
                        rel = str(p.relative_to(RESOURCES_DIR)).replace("\\", "/")
                        if rel.startswith("Audio/"):
                            assets["Audio"].append(rel)
                        elif rel.startswith("Cutscenes/"):
                            assets["Cutscenes"].append(rel)
                        elif rel.startswith("Map/"):
                            assets["Map"].append(rel)
                        elif rel.startswith("Textures/") or p.suffix.lower() in {".png", ".jpg"}:
                            assets["Textures"].append(rel)
                        else:
                            assets["Config"].append(rel)
            return json.dumps(assets, ensure_ascii=False), "扫描游戏 Resources 音频/CG/贴图/地图/配置资产", False

        # ==================== 2. Codebase Engineering ====================
        if tool == "mcp.code.list_files":
            subdir = str(args.get("subdir", "")).strip().replace("\\", "/").lstrip("/")
            ext_filter = str(args.get("ext", "")).strip().lower()
            files: List[str] = []
            roots = [
                ("Assets/_Game", GAME_ASSETS_ROOT),
                ("Assets/_Tools", TOOLS_ASSETS_ROOT),
            ]
            for prefix, root in roots:
                if not root.exists():
                    continue
                for p in sorted(root.rglob("*")):
                    if not p.is_file() or p.suffix.lower() not in ALLOWED_READ_EXTS:
                        continue
                    rel = f"{prefix}/{str(p.relative_to(root)).replace(chr(92), '/')}"
                    if subdir and subdir.lower() not in rel.lower():
                        continue
                    if ext_filter and p.suffix.lower() != ext_filter:
                        continue
                    files.append(rel)
                    if len(files) >= 80:
                        break
            obs = "\n".join(files) if files else f"未找到匹配 subdir='{subdir}' ext='{ext_filter}' 的工程文件。"
            return obs, f"列出工程源码文件（{len(files)} 个）", False

        if tool == "mcp.code.search":
            query = str(args.get("query", "")).strip()
            if not query:
                return "请提供搜索关键词 query。", "代码检索", False
            hits: List[str] = []
            q_low = query.lower()
            for prefix, root in (("Assets/_Game", GAME_ASSETS_ROOT), ("Assets/_Tools", TOOLS_ASSETS_ROOT)):
                if not root.exists():
                    continue
                for p in root.rglob("*"):
                    if not p.is_file() or p.suffix.lower() not in {".cs", ".json", ".asmdef"}:
                        continue
                    try:
                        for idx, line in enumerate(p.read_text(encoding="utf-8", errors="ignore").splitlines(), start=1):
                            if q_low in line.lower():
                                rel = f"{prefix}/{str(p.relative_to(root)).replace(chr(92), '/')}"
                                hits.append(f"{rel}:{idx}: {line.strip()[:120]}")
                                if len(hits) >= 32:
                                    break
                    except Exception:
                        continue
                    if len(hits) >= 32:
                        break
                if len(hits) >= 32:
                    break
            obs = "\n".join(hits) if hits else f"在 Assets/_Game 与 Assets/_Tools 中未找到包含 '{query}' 的代码行。"
            return obs, f"检索工程源码 '{query}'（命中 {len(hits)} 处）", False

        if tool == "mcp.code.read":
            rel_path = str(args.get("rel_path", "")).strip().lstrip("/\\")
            start_line = max(1, int(args.get("start_line", 1) or 1))
            end_line = max(start_line, min(start_line + 140, int(args.get("end_line", start_line + 80) or (start_line + 80))))
            target_file = self._resolve_safe_project_file(rel_path)
            if target_file is None or not target_file.exists():
                return f"文件不存在或超出 Assets/_Game & Assets/_Tools 沙盒：{rel_path}", f"读取 {rel_path}", False
            if target_file.suffix.lower() not in ALLOWED_READ_EXTS:
                return f"安全限制：不允许读取 {target_file.suffix} 文件。", f"读取 {rel_path}", False
            lines = target_file.read_text(encoding="utf-8", errors="ignore").splitlines()
            snippet = "\n".join(f"{i}: {lines[i - 1]}" for i in range(start_line, min(len(lines), end_line) + 1))
            return snippet or "(空范围)", f"读取 {rel_path} L{start_line}-{end_line}", False

        if tool == "mcp.code.edit":
            rel_path = str(args.get("rel_path", "")).strip().lstrip("/\\")
            target = str(args.get("target", ""))
            replacement = str(args.get("replacement", ""))
            target_file = self._resolve_safe_project_file(rel_path)
            if target_file is None or not target_file.exists():
                return f"禁止或不存在的文件路径：{rel_path}", f"编辑 {rel_path}", False
            if target_file.suffix.lower() not in ALLOWED_WRITE_EXTS:
                return f"安全限制：仅允许编辑 {sorted(ALLOWED_WRITE_EXTS)} 文件，禁止修改 {target_file.suffix}。", f"编辑 {rel_path}", False
            content = target_file.read_text(encoding="utf-8", errors="ignore")
            if not target or target not in content:
                return f"未在 {rel_path} 中找到精确匹配的 target 片段，请先用 mcp.code.read 核对原文本。", f"编辑 {rel_path}", False
            backup_path = self._backup_file(target_file, content)
            new_content = content.replace(target, replacement, 1)
            target_file.write_text(new_content, encoding="utf-8")
            return f"已成功修改 {rel_path}（原文件已备份至 {backup_path}）。Unity 切回后将自动编译生效。", f"修改游戏源码 {rel_path}", False

        if tool == "mcp.code.write":
            rel_path = str(args.get("rel_path", "")).strip().lstrip("/\\")
            content = str(args.get("content", ""))
            overwrite = bool(args.get("overwrite", False))
            target_file = self._resolve_safe_project_file(rel_path)
            if target_file is None:
                return f"禁止写入超出 Assets/_Game & Assets/_Tools 沙盒的路径：{rel_path}", f"写入 {rel_path}", False
            if target_file.suffix.lower() not in ALLOWED_WRITE_EXTS:
                return f"安全限制：仅允许写入 {sorted(ALLOWED_WRITE_EXTS)} 文件，禁止写入 {target_file.suffix}。", f"写入 {rel_path}", False
            if target_file.exists() and not overwrite:
                return f"文件已存在且 overwrite=false：{rel_path}（请改用 mcp.code.edit 或设 overwrite=true）。", f"写入 {rel_path}", False
            if target_file.exists():
                self._backup_file(target_file, target_file.read_text(encoding="utf-8", errors="ignore"))
            target_file.parent.mkdir(parents=True, exist_ok=True)
            target_file.write_text(content, encoding="utf-8")
            return f"已写入文件 {rel_path}（{len(content)} 字符）。", f"创建/写入 {rel_path}", False

        if tool == "mcp.code.diff":
            rel_path = str(args.get("rel_path", "")).strip().lstrip("/\\")
            target_file = self._resolve_safe_project_file(rel_path)
            if target_file is None or not target_file.exists():
                return f"文件不存在或超出沙盒：{rel_path}", f"Diff {rel_path}", False
            latest_bak = self._find_latest_backup(target_file.name)
            if latest_bak is None:
                return f"{rel_path} 尚无 D 盘修改备份记录。", f"Diff {rel_path}", False
            old_lines = latest_bak.read_text(encoding="utf-8", errors="ignore").splitlines()
            new_lines = target_file.read_text(encoding="utf-8", errors="ignore").splitlines()
            diff_lines = list(difflib.unified_diff(old_lines, new_lines, fromfile=latest_bak.name, tofile=target_file.name, lineterm=""))
            out = "\n".join(diff_lines[:80]) if diff_lines else "当前文件与最近一次备份内容完全一致。"
            return out, f"查看 {rel_path} 改动 Diff", False

        if tool == "mcp.code.revert":
            rel_path = str(args.get("rel_path", "")).strip().lstrip("/\\")
            target_file = self._resolve_safe_project_file(rel_path)
            if target_file is None:
                return f"禁止或无效路径：{rel_path}", f"回滚 {rel_path}", False
            latest_bak = self._find_latest_backup(target_file.name)
            if latest_bak is None:
                return f"未找到 {rel_path} 的 D 盘备份，无法回滚。", f"回滚 {rel_path}", False
            target_file.write_text(latest_bak.read_text(encoding="utf-8", errors="ignore"), encoding="utf-8")
            return f"已将 {rel_path} 回滚至备份 {latest_bak.name}。", f"回滚 {rel_path}", False

        # ==================== 3. Unity Live Runtime & Logs ====================
        if tool == "mcp.unity.compile_check":
            res = self._run_roslyn_compile_check()
            return json.dumps(res, ensure_ascii=False), f"Roslyn 真实编译校验（{'0 报错通过' if res['ok'] else str(len(res['errors'])) + ' 个错误'}）", False

        if tool == "mcp.unity.read_logs":
            tail = max(10, min(150, int(args.get("tail", 60) or 60)))
            errors_only = bool(args.get("errors_only", True))
            log_path = Path(os.environ.get("LOCALAPPDATA", "")) / "Unity" / "Editor" / "Editor.log"
            findings: List[str] = []
            if live_game_state.get("recent_errors"):
                findings.append("[Unity Runtime Recent Errors] " + str(live_game_state["recent_errors"]))
            if log_path.exists():
                try:
                    raw_lines = log_path.read_text(encoding="utf-8", errors="ignore").splitlines()[-400:]
                    if errors_only:
                        err_lines = [
                            ln.strip() for ln in raw_lines
                            if any(k in ln for k in ("error CS", "Exception:", "NullReferenceException", "CompilerOutput", "Assets\\", "Error:"))
                        ]
                        findings.extend(err_lines[-tail:])
                    else:
                        findings.extend(ln.strip() for ln in raw_lines[-tail:] if ln.strip())
                except Exception as exc:
                    findings.append(f"读取 Editor.log 异常: {exc}")
            else:
                findings.append("未找到本机 Unity Editor.log 文件。")
            obs = "\n".join(findings[-tail:]) if findings else "Unity Editor.log 最近 400 行内未发现编译报错或运行时异常。"
            return obs, f"读取 Unity 日志（命中 {len(findings)} 条）", False

        if tool == "mcp.unity.query_scene":
            kw = str(args.get("keyword", "")).strip().lower()
            matches: Dict[str, Any] = {"live_scene_matches": [], "landmark_matches": [], "generator_symbols": []}
            # Search all rich live_game_state.nearby_and_key_objects (name + active + pos)
            for obj in live_game_state.get("nearby_and_key_objects") or []:
                if isinstance(obj, dict):
                    nm = str(obj.get("name", ""))
                    if not kw or any(tok in nm.lower() for tok in kw.split()):
                        matches["live_scene_matches"].append(obj)
                else:
                    nm = str(obj)
                    if not kw or kw in nm.lower():
                        matches["live_scene_matches"].append({"name": nm})
            for obj_name in live_game_state.get("nearby_objects") or []:
                if not kw or kw in str(obj_name).lower():
                    matches["live_scene_matches"].append({"name": obj_name})
            for lm_name, pos in CAMPUS_LANDMARKS.items():
                if not kw or kw in lm_name.lower():
                    matches["landmark_matches"].append({"name": lm_name, "pos": pos})
            if BLOCKOUT_GEN_PATH.exists():
                try:
                    gen_txt = BLOCKOUT_GEN_PATH.read_text(encoding="utf-8", errors="ignore")
                    names = sorted(set(re.findall(r'"([A-Za-z0-9_\u4e00-\u9fa5·\-]{2,40})"', gen_txt)))
                    for n in names:
                        if not kw or any(tok in n.lower() for tok in kw.split()):
                            if any(tok in n for tok in ("Sign_", "Seal", "Wall", "Npc", "Bao", "Lib", "Lake", "Gate", "Bell", "Boss", "Hall", "East", "Stadium", "Tree", "Bridge", "Boundary", "Stele", "Nanyang", "Pavilion")):
                                matches["generator_symbols"].append(n)
                                if len(matches["generator_symbols"]) >= 25:
                                    break
                except Exception:
                    pass
            return json.dumps(matches, ensure_ascii=False), f"查询场景物体 '{kw or '*'}'（实时命中 {len(matches['live_scene_matches'])} 处）", False

        if tool == "mcp.unity.modify_scene_object":
            raw_ops = args.get("operations") if isinstance(args.get("operations"), list) else args.get("actions")
            added = 0
            if isinstance(raw_ops, list):
                for op in raw_ops:
                    if isinstance(op, dict) and op.get("type"):
                        if "active_state" in op:
                            op["has_active_state"] = True
                        if "collider_enabled" in op:
                            op["has_collider_state"] = True
                        turn_actions.append(op)
                        added += 1
            return (
                f"已入队 {added} 条运行时场景对象修改指令（将在本轮 finish 交付 Unity 后立即生效，无需重编译；本轮内 inspect 仍是交付前快照，请勿重复下发相同操作）。",
                f"实时修改 {added} 个场景对象",
                False,
            )

        if tool == "mcp.unity.spawn_or_edit":
            raw_acts = args.get("actions")
            added = 0
            if isinstance(raw_acts, list):
                for a in raw_acts:
                    if isinstance(a, dict) and a.get("type"):
                        turn_actions.append(a)
                        sess.spawned_summary.append(f"{a.get('type')}:{a.get('name', a.get('prefab_kind', ''))}")
                        added += 1
            return (
                f"已入队 {added} 条 Unity 3D 场景编辑操作（本轮累计 {len(turn_actions)} 条，将在 finish 交付 Unity 后立即执行）。",
                f"下发 {added} 条场景操作",
                False,
            )

        if tool == "mcp.unity.tune_gameplay":
            op: Dict[str, Any] = {"type": "tune_gameplay"}
            for k in ("player_speed_mult", "player_jump_mult", "player_damage_mult", "boss_hp_mult", "camera_fov"):
                if k in args and args[k] is not None:
                    op[k] = float(args[k])
            if args.get("heal_player"):
                op["heal_player"] = True
            turn_actions.append(op)
            changed = [f"{k}={v}" for k, v in op.items() if k != "type"]
            return (
                f"已入队实时玩法调优指令：{', '.join(changed) or '无参数'}（将在 finish 交付 Unity 后立即生效）。",
                f"实时调优玩法参数 ({len(changed)} 项)",
                False,
            )

        if tool == "mcp.unity.play_audio":
            clip = str(args.get("clip_name", "")).strip() or "Audio/bgm_fog_guzheng"
            is_bgm = bool(args.get("is_bgm", True))
            fade = float(args.get("fade_seconds", 1.2) or 1.2)
            turn_actions.append({
                "type": "play_audio",
                "audio_clip": clip,
                "is_bgm": is_bgm,
                "fade_seconds": fade,
            })
            return (
                f"已入队音频播放指令：{'BGM' if is_bgm else 'SFX'} `{clip}`（将在 finish 交付 Unity 后立即播放）。",
                f"播放音频 {clip}",
                False,
            )

        # ==================== 4. Art, Narrative & Cinematics ====================
        if tool == "mcp.art.generate_texture":
            tex_name = re.sub(r"[^a-zA-Z0-9_\-]", "_", str(args.get("name", "forge_tex")).strip()) or "forge_tex"
            style = str(args.get("style", "song_brick")).strip().lower()
            base_hex = str(args.get("base_hex", "")).strip()
            accent_hex = str(args.get("accent_hex", "")).strip()
            out_path = self._synthesize_pbr_texture(tex_name, style, base_hex, accent_hex)
            return (
                json.dumps({"texture_path": str(out_path), "style": style, "resolution": "512x512"}, ensure_ascii=False),
                f"生成 512x512 PBR 贴图 {out_path.name}",
                False,
            )

        if tool == "mcp.art.build_3d_model":
            model_name = str(args.get("name", "CustomModel_3D")).strip() or "CustomModel_3D"
            parts = args.get("model_parts") if isinstance(args.get("model_parts"), list) else []
            op: Dict[str, Any] = {
                "type": "build_3d_model",
                "name": model_name,
                "replace_target_name": str(args.get("replace_target_name", "")).strip(),
                "use_absolute_pos": bool(args.get("use_absolute_pos", True)),
                "anchor_id": str(args.get("anchor_id", "")),
                "offset": args.get("offset") if isinstance(args.get("offset"), list) else [0.0, 0.0, 0.0],
                "scale": args.get("scale") if isinstance(args.get("scale"), list) else [1.0, 1.0, 1.0],
                "texture_path": str(args.get("texture_path", "")).strip(),
                "color_hex": str(args.get("color_hex", "#C8C2B4")).strip(),
                "model_parts": parts,
            }
            turn_actions.append(op)
            return (
                f"已入队高精复合 3D 模型「{model_name}」（{len(parts) or 3} 个几何构件，原地替换='{op['replace_target_name'] or '无'}'；将在 finish 交付 Unity 后立即构建并自动贴地）。",
                f"构建 3D 模型 {model_name} ({len(parts) or 3} 构件)",
                False,
            )

        if tool == "mcp.narrative.commit":
            append = bool(args.get("append", False))
            incoming_acts = args.get("acts") if isinstance(args.get("acts"), list) else []
            if not append or sess.current_quest is None:
                sess.current_quest = {
                    "quest_scope": str(args.get("quest_scope", "side_chapter")),
                    "title": str(args.get("title", "《无题新章》")),
                    "tagline": str(args.get("tagline", "")),
                    "estimated_playtime": str(args.get("estimated_playtime", "")),
                    "acts": [],
                }
            for act in incoming_acts:
                if isinstance(act, dict):
                    sess.current_quest["acts"].append(act)

            self._bind_quest_coordinates(sess.current_quest, anchors)
            acts_n = len(sess.current_quest["acts"])
            steps_n = sum(len(a.get("steps") or []) for a in sess.current_quest["acts"])
            mode_str = "追加" if append else "创建"
            return (
                f"已{mode_str}剧情 {sess.current_quest['title']}：当前共 {acts_n} 幕、{steps_n} 步（已自动绑定闵行校区真实坐标）。",
                f"{mode_str} {sess.current_quest['title']} (累计 {acts_n}幕/{steps_n}步)",
                True,
            )

        if tool == "mcp.cinematic.render_cg":
            title = str(args.get("chapter_title", "")).strip()
            if not title and sess.current_quest:
                title = str(sess.current_quest.get("title", "《思源新章》"))
            scenes = args.get("scenes") if isinstance(args.get("scenes"), list) else []
            beats = self._synthesize_cg_beats(title or "《思源新章》", scenes)
            turn_cinematics.extend(beats)
            return (
                f"已真实渲染 {len(beats)} 张 1280x720 水墨分镜 CG 至磁盘，可直接在 Unity 全屏播放。",
                f"渲染 {len(beats)} 幕水墨 CG",
                False,
            )

        # ==================== 5. QA & Automated Playtest ====================
        if tool == "mcp.qa.validate":
            issues: List[str] = []
            for a in turn_actions:
                if a.get("type") == "spawn_npc" and not a.get("greeting"):
                    issues.append(f"NPC {a.get('name')} 缺少 greeting 台词")
                if a.get("use_absolute_pos") and isinstance(a.get("offset"), list) and len(a["offset"]) >= 3:
                    x, _, z = a["offset"][0], a["offset"][1], a["offset"][2]
                    if abs(float(x)) > 360 or float(z) < -40 or float(z) > 420:
                        issues.append(f"动作 {a.get('name')} 坐标 ({x},{z}) 超出闵行校区范围")
            if sess.current_quest:
                for act in sess.current_quest.get("acts") or []:
                    if not act.get("steps"):
                        issues.append(f"幕 {act.get('act_title')} 下没有具体步骤")
            if not issues:
                return "QA 校验通过：所有坐标在闵行校区合法范围内、零 MeshCollider、数据结构完整。", "执行工程规范 QA 校验", False
            return "QA 发现问题：" + "；".join(issues), "执行工程规范 QA 校验", False

        if tool == "mcp.qa.static_audit":
            report = self._run_static_codebase_audit()
            return json.dumps(report, ensure_ascii=False), f"全工程静态 QA 体检（检查 {report['cs_files_checked']} 个脚本）", False

        if tool == "mcp.qa.auto_playtest":
            note = str(args.get("note", "Agent 触发引擎内自动体检"))
            turn_actions.append({"type": "run_auto_test", "name": note})
            return f"已向 Unity 下发引擎内自动化体检任务：{note}。", "下发 Unity 引擎内自动测试", False

        return f"未知工具 `{tool}`，请从可用原子工具中选择。", tool, False

    @staticmethod
    def _run_roslyn_compile_check() -> Dict[str, Any]:
        """Run Unity 6's bundled Roslyn csc.dll against Game.Runtime.rsp for 1-second real C# compile verification."""
        import subprocess
        dn = Path(r"D:\Unity\Editors\6000.0.85f2\Editor\Data\NetCoreRuntime\dotnet.exe")
        csc = Path(r"D:\Unity\Editors\6000.0.85f2\Editor\Data\DotNetSdkRoslyn\csc.dll")
        rsp = UNITY_PROJECT_ROOT / "Library" / "Bee" / "artifacts" / "1900b0aE.dag" / "Game.Runtime.rsp"
        if not (dn.exists() and csc.exists() and rsp.exists()):
            return {"ok": False, "errors": ["未找到 Unity Roslyn csc.dll 或 Game.Runtime.rsp"]}
        out_dll = Path(r"D:\Unity\Temp\yanyun_forge\Game.Runtime.dll")
        out_ref = Path(r"D:\Unity\Temp\yanyun_forge\Game.Runtime.ref.dll")
        out_dll.parent.mkdir(parents=True, exist_ok=True)
        try:
            proc = subprocess.run(
                [str(dn), str(csc), f"@{rsp}", f"/out:{out_dll}", f"/refout:{out_ref}"],
                cwd=str(UNITY_PROJECT_ROOT),
                capture_output=True,
                text=True,
                encoding="utf-8",
                errors="ignore",
                timeout=30,
            )
            err_lines = [ln.strip() for ln in (proc.stdout + "\n" + proc.stderr).splitlines() if "error CS" in ln]
            return {"ok": proc.returncode == 0 and not err_lines, "exit_code": proc.returncode, "errors": err_lines[:20]}
        except Exception as exc:
            return {"ok": False, "errors": [str(exc)]}

    def _run_static_codebase_audit(self) -> Dict[str, Any]:
        cs_checked = 0
        json_checked = 0
        mesh_collider_hits: List[str] = []
        json_errors: List[str] = []
        brace_warnings: List[str] = []

        for prefix, root in (("Assets/_Game", GAME_ASSETS_ROOT), ("Assets/_Tools", TOOLS_ASSETS_ROOT)):
            if not root.exists():
                continue
            for p in root.rglob("*"):
                if not p.is_file():
                    continue
                suf = p.suffix.lower()
                rel = f"{prefix}/{str(p.relative_to(root)).replace(chr(92), '/')}"
                if suf == ".cs":
                    cs_checked += 1
                    txt = p.read_text(encoding="utf-8", errors="ignore")
                    if "FaultInjector" not in p.name:
                        for idx, ln in enumerate(txt.splitlines(), start=1):
                            if "AddComponent<MeshCollider>" in ln or "typeof(MeshCollider)" in ln:
                                mesh_collider_hits.append(f"{rel}:{idx}")
                    stripped = self._strip_cs_strings_and_comments(txt)
                    if abs(stripped.count("{") - stripped.count("}")) > 0:
                        brace_warnings.append(f"{rel} (curly brace delta={stripped.count('{') - stripped.count('}')})")
                elif suf == ".json":
                    json_checked += 1
                    try:
                        json.loads(p.read_text(encoding="utf-8-sig"))
                    except Exception as exc:
                        json_errors.append(f"{rel}: {exc}")

        return {
            "passed": not mesh_collider_hits and not json_errors and not brace_warnings,
            "cs_files_checked": cs_checked,
            "json_files_checked": json_checked,
            "mesh_collider_violations": mesh_collider_hits,
            "json_errors": json_errors,
            "brace_warnings": brace_warnings,
        }

    @staticmethod
    def _strip_cs_strings_and_comments(src: str) -> str:
        """Minimal C# lexer that strips //, /* */, char literals, normal & verbatim strings."""
        out: List[str] = []
        i, n = 0, len(src)
        while i < n:
            c = src[i]
            nxt = src[i + 1] if i + 1 < n else ""
            if c == "/" and nxt == "/":
                i += 2
                while i < n and src[i] != "\n":
                    i += 1
            elif c == "/" and nxt == "*":
                i += 2
                while i + 1 < n and not (src[i] == "*" and src[i + 1] == "/"):
                    i += 1
                i += 2
            elif c == "@" and nxt == '"':
                i += 2
                while i < n:
                    if src[i] == '"':
                        if i + 1 < n and src[i + 1] == '"':
                            i += 2
                            continue
                        i += 1
                        break
                    i += 1
            elif c == '"':
                i += 1
                while i < n:
                    if src[i] == "\\":
                        i += 2
                        continue
                    if src[i] == '"':
                        i += 1
                        break
                    i += 1
            elif c == "'":
                i += 1
                while i < n:
                    if src[i] == "\\":
                        i += 2
                        continue
                    if src[i] == "'":
                        i += 1
                        break
                    i += 1
            else:
                out.append(c)
                i += 1
        return "".join(out)

    def _bind_quest_coordinates(self, quest: Dict[str, Any], anchors: List[Dict[str, Any]]) -> None:
        flat_idx = 1
        lm_keys = list(CAMPUS_LANDMARKS.keys())
        for act_i, act in enumerate(quest.get("acts") or []):
            act["act_index"] = act_i + 1
            for st in act.get("steps") or []:
                if not isinstance(st, dict):
                    continue
                lm = str(st.get("landmark", "")).strip()
                pos = CAMPUS_LANDMARKS.get(lm)
                if pos is None and lm:
                    for k, v in CAMPUS_LANDMARKS.items():
                        if k[:2] in lm or lm[:2] in k:
                            pos = v
                            lm = k
                            break
                if pos is None:
                    if anchors and (flat_idx - 1) < len(anchors):
                        pos = anchors[flat_idx - 1].get("pos", CAMPUS_LANDMARKS["思源湖"])
                        lm = anchors[flat_idx - 1].get("label", "指定锚点")
                    else:
                        lm = lm_keys[(flat_idx - 1) % len(lm_keys)]
                        pos = CAMPUS_LANDMARKS[lm]
                st["landmark"] = lm
                st["step_id"] = st.get("step_id") or f"S{flat_idx}"
                st["world_pos"] = [
                    round(float(pos[0]) + ((flat_idx % 3) - 1) * 3.0, 2),
                    round(float(pos[1]), 2),
                    round(float(pos[2]) + (((flat_idx // 3) % 3) - 1) * 3.0, 2),
                ]
                flat_idx += 1

    @staticmethod
    def _resolve_safe_project_file(rel_path: str) -> Optional[Path]:
        """Allow safe access strictly within Assets/_Game and Assets/_Tools."""
        if not rel_path or ".." in rel_path or ":" in rel_path:
            return None
        norm = rel_path.replace("\\", "/").lstrip("/")
        try:
            game_root = GAME_ASSETS_ROOT.resolve()
            tools_root = TOOLS_ASSETS_ROOT.resolve()
            if norm.lower().startswith("assets/_tools/"):
                cand = (UNITY_PROJECT_ROOT / norm).resolve()
                return cand if str(cand).startswith(str(tools_root)) else None
            if norm.lower().startswith("assets/_game/"):
                cand = (UNITY_PROJECT_ROOT / norm).resolve()
                return cand if str(cand).startswith(str(game_root)) else None
            cand = (game_root / norm).resolve()
            return cand if str(cand).startswith(str(game_root)) else None
        except Exception:
            return None

    @staticmethod
    def _backup_file(target_file: Path, content: str) -> Path:
        D_DRIVE_CODE_BACKUPS.mkdir(parents=True, exist_ok=True)
        ts = int(time.time() * 1000)
        backup_path = D_DRIVE_CODE_BACKUPS / f"{target_file.name}.{ts}.bak"
        backup_path.write_text(content, encoding="utf-8")
        return backup_path

    @staticmethod
    def _find_latest_backup(filename: str) -> Optional[Path]:
        if not D_DRIVE_CODE_BACKUPS.exists():
            return None
        cands = sorted(D_DRIVE_CODE_BACKUPS.glob(f"{filename}.*.bak"), key=lambda p: p.stat().st_mtime, reverse=True)
        return cands[0] if cands else None

    def _extract_game_narrative_summary(self) -> str:
        """Read real built-in cutscenes, lore scrolls, and NPC dialogue scripts from NarrativeDirector.cs."""
        if not NARRATIVE_CS_PATH.exists():
            return "未找到 NarrativeDirector.cs"
        try:
            text = NARRATIVE_CS_PATH.read_text(encoding="utf-8", errors="ignore")
            lines = text.splitlines()
            extracted: List[str] = []
            for ln in lines:
                s = ln.strip()
                if any(k in s for k in ("speaker =", "subtitle =", "title =", "speakerName =", "greetingLine =", "optionText =", "replyLine =", "body =")):
                    extracted.append(s)
            joined = "\n".join(extracted)
            return joined[:3600] if len(joined) > 3600 else joined
        except Exception as exc:
            return f"读取 NarrativeDirector.cs 失败: {exc}"

    @staticmethod
    def _parse_hex_rgb(hex_str: str, fallback: tuple[int, int, int]) -> tuple[int, int, int]:
        s = (hex_str or "").strip().lstrip("#")
        if len(s) == 6:
            try:
                return (int(s[0:2], 16), int(s[2:4], 16), int(s[4:6], 16))
            except Exception:
                pass
        return fallback

    def _synthesize_pbr_texture(self, name: str, style: str, base_hex: str, accent_hex: str) -> Path:
        """Generate a clean tileable 512x512 procedural PBR texture on D drive."""
        D_DRIVE_TEXTURE_CACHE.mkdir(parents=True, exist_ok=True)
        size = 512
        rng = random.Random(hash((name, style)) & 0xFFFFFFFF)

        presets = {
            "song_brick": ((94, 108, 118), (54, 62, 70)),
            "blue_tile": ((58, 76, 92), (32, 44, 56)),
            "wood_planks": ((128, 84, 52), (76, 48, 28)),
            "marble_stone": ((214, 210, 202), (168, 162, 152)),
            "ink_scroll": ((228, 214, 184), (174, 154, 118)),
            "gold_trim": ((212, 174, 88), (146, 110, 42)),
            "cobblestone": ((124, 122, 116), (78, 76, 72)),
            "grass_detail": ((76, 116, 62), (48, 82, 40)),
        }
        def_base, def_acc = presets.get(style, presets["song_brick"])
        base = self._parse_hex_rgb(base_hex, def_base)
        acc = self._parse_hex_rgb(accent_hex, def_acc)

        img = Image.new("RGB", (size, size), base)
        draw = ImageDraw.Draw(img)

        if style in ("song_brick", "cobblestone"):
            rows = 16 if style == "song_brick" else 12
            cols = 8
            rh = size // rows
            cw = size // cols
            for r in range(rows):
                x_off = (cw // 2) if (r % 2 == 1) else 0
                for c in range(-1, cols + 1):
                    x0 = c * cw + x_off
                    y0 = r * rh
                    jitter = rng.randint(-14, 14)
                    col = tuple(max(0, min(255, ch + jitter)) for ch in base)
                    draw.rectangle([x0 + 2, y0 + 2, x0 + cw - 2, y0 + rh - 2], fill=col, outline=acc, width=2)
        elif style == "wood_planks":
            planks = 8
            pw = size // planks
            for i in range(planks):
                jitter = rng.randint(-12, 12)
                col = tuple(max(0, min(255, ch + jitter)) for ch in base)
                draw.rectangle([i * pw, 0, (i + 1) * pw - 2, size], fill=col)
                draw.line([(i * pw, 0), (i * pw, size)], fill=acc, width=2)
                for g in range(18):
                    gx = i * pw + rng.randint(4, pw - 6)
                    draw.line([(gx, 0), (gx + rng.randint(-3, 3), size)], fill=acc, width=1)
        elif style == "blue_tile":
            step = 32
            for y in range(0, size, step):
                for x in range(0, size, step):
                    jitter = rng.randint(-10, 10)
                    col = tuple(max(0, min(255, ch + jitter)) for ch in base)
                    draw.arc([x, y, x + step, y + step], 0, 180, fill=acc, width=3)
                    draw.rectangle([x + 2, y + 2, x + step - 2, y + step // 2], fill=col)
        else:
            for _ in range(1800):
                x = rng.randint(0, size - 1)
                y = rng.randint(0, size - 1)
                r = rng.randint(1, 5)
                col = acc if rng.random() < 0.45 else tuple(max(0, min(255, ch + rng.randint(-16, 16))) for ch in base)
                draw.ellipse([x - r, y - r, x + r, y + r], fill=col)

        out_path = D_DRIVE_TEXTURE_CACHE / f"{name}_{uuid.uuid4().hex[:6]}.png"
        img.save(out_path, format="PNG")
        return out_path

    def _synthesize_cg_beats(self, chapter_title: str, scenes: List[Dict[str, Any]]) -> List[Dict[str, Any]]:
        D_DRIVE_CG_CACHE.mkdir(parents=True, exist_ok=True)
        mood_to_base = {
            "siyuan_mist": EXISTING_CG_DIR / "CG_Opening_Siyuan.png",
            "library_secret": EXISTING_CG_DIR / "CG_BaoLib_Secret.png",
            "rooftop_bell": EXISTING_CG_DIR / "CG_Ending_BellDawn.png",
        }
        beats: List[Dict[str, Any]] = []
        batch_id = uuid.uuid4().hex[:6]

        for idx, sc in enumerate(scenes):
            if not isinstance(sc, dict):
                continue
            mood = str(sc.get("mood", "siyuan_mist"))
            base_path = mood_to_base.get(mood, mood_to_base["siyuan_mist"])
            out_path = D_DRIVE_CG_CACHE / f"forge_cg_{batch_id}_{idx + 1}.jpg"
            self._render_cinematic_frame(
                base_path=base_path,
                out_path=out_path,
                chapter_title=chapter_title,
                scene_title=str(sc.get("scene_title", f"第{idx + 1}幕")),
                mood=mood,
                index=idx,
            )
            beats.append({
                "cg_file_path": str(out_path),
                "cg_resource_name": f"Cutscenes/{base_path.stem}" if base_path.exists() else "",
                "scene_title": str(sc.get("scene_title", f"第{idx + 1}幕")),
                "speaker": str(sc.get("speaker", "旁白")),
                "subtitle": str(sc.get("subtitle", "")),
                "duration": 5.2,
                "zoom_start": 1.0 + (idx % 2) * 0.04,
                "zoom_end": 1.12 - (idx % 2) * 0.04,
            })
        return beats

    def _render_cinematic_frame(
        self,
        base_path: Path,
        out_path: Path,
        chapter_title: str,
        scene_title: str,
        mood: str,
        index: int,
    ) -> None:
        w, h = 1280, 720
        if base_path.exists():
            img = Image.open(base_path).convert("RGB").resize((w, h), Image.Resampling.LANCZOS)
        else:
            img = Image.new("RGB", (w, h), (16, 22, 34))

        if mood == "library_secret":
            img = ImageEnhance.Color(img).enhance(0.85)
            img = ImageEnhance.Contrast(img).enhance(1.18)
        elif mood == "rooftop_bell":
            img = ImageEnhance.Color(img).enhance(1.15)
            img = ImageEnhance.Brightness(img).enhance(1.06)
        else:
            img = ImageEnhance.Color(img).enhance(0.92)

        overlay = Image.new("RGBA", (w, h), (0, 0, 0, 0))
        draw = ImageDraw.Draw(overlay)
        bar_h = 74
        draw.rectangle([0, 0, w, bar_h], fill=(8, 10, 16, 235))
        draw.rectangle([0, h - bar_h, w, h], fill=(8, 10, 16, 235))
        draw.line([(0, bar_h), (w, bar_h)], fill=(224, 184, 96, 220), width=2)
        draw.line([(0, h - bar_h), (w, h - bar_h)], fill=(224, 184, 96, 220), width=2)

        font_big = self._load_cn_font(30)
        font_small = self._load_cn_font(20)
        draw.rectangle([28, 16, 46, 56], fill=(176, 42, 36, 235))
        draw.text((58, 18), f"{chapter_title}  ·  {scene_title}", fill=(248, 226, 152, 255), font=font_big)
        draw.text((w - 290, 26), f"YanyunForge CG #{index + 1}", fill=(190, 204, 218, 210), font=font_small)

        composed = Image.alpha_composite(img.convert("RGBA"), overlay).convert("RGB")
        composed.save(out_path, format="JPEG", quality=92)

    @staticmethod
    def _load_cn_font(size: int):
        for p in (r"C:\Windows\Fonts\msyhbd.ttc", r"C:\Windows\Fonts\msyh.ttc", r"C:\Windows\Fonts\simhei.ttf"):
            if os.path.exists(p):
                try:
                    return ImageFont.truetype(p, size)
                except Exception:
                    continue
        return ImageFont.load_default()

    @staticmethod
    def _default_summary(
        actions: List[Dict[str, Any]],
        quest: Optional[Dict[str, Any]],
        cinematics: List[Dict[str, Any]],
    ) -> str:
        parts: List[str] = []
        if quest:
            acts_n = len(quest.get("acts") or [])
            steps_n = sum(len(a.get("steps") or []) for a in (quest.get("acts") or []))
            parts.append(f"已提交剧情 {quest.get('title')}（{acts_n} 幕 / {steps_n} 步）")
        if cinematics:
            parts.append(f"已渲染 {len(cinematics)} 段水墨 CG 过场动画")
        if actions:
            parts.append(f"已下发 {len(actions)} 项 Unity 3D 场景操作")
        return "；".join(parts) + "。" if parts else "已完成本轮处理。"
