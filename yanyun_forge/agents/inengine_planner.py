"""Multi-domain In-Engine Agent Planner for YanyunForge (Unity Runtime Studio).

Supports 5 domains directly invoked from inside the Unity 3D game:
  1. prop  - Fine-grained 3D placement at raycast pins (e.g. "在这个桌子上放个橘子")
  2. map   - Macro campus map/structure/atmosphere edits (2D map pins or 3D pins)
  3. npc   - Interactive NPC authoring (appearance, branching dialogue, patrol)
  4. quest - Macro 残章 quest chapter generation (clues, scrolls, triggers, NPCs)
  5. test  - Auto-test & bug-fix directives
"""

from __future__ import annotations

import re
from typing import Any, Dict, List, Optional

from yanyun_forge.llm_client import OpenLuxClient

SYSTEM_PROMPT = """你是《燕云交大》(YanyunSJTU) Unity 引擎内实时 AI 造物中台规划师。
用户在 3D 游戏实景中打了锚点 [P1], [P2]... 或在 2D 闵行校区地图上打了坐标点 [M1], [M2]...，并输入自然语言指令。
你必须严格输出一个 JSON 对象（不要输出任何额外解释或 markdown 以外的文字），格式如下：
{
  "summary": "一句话总结你将执行的操作",
  "actions": [
    {
      "type": "spawn_prop | spawn_npc | spawn_structure | spawn_quest | set_atmosphere | delete_near",
      "name": "英文或中文短名",
      "prefab_kind": "orange | apple | lantern | tea_set | table | scroll | book | bench | crate | tree | sign | pavilion | bridge | campfire | waystone | custom_sphere | custom_box | custom_cylinder",
      "anchor_id": "P1 或 M1（优先使用用户提到的锚点ID；若无则留空使用第一个锚点）",
      "offset": [0.0, 0.0, 0.0],
      "scale": [1.0, 1.0, 1.0],
      "color_hex": "#FF8C1A",
      "count": 1,
      "npc_title": "角色头衔（仅 spawn_npc）",
      "greeting": "气泡台词（仅 spawn_npc）",
      "dialogue_choices": [
        {"option": "选项文本", "reply": "NPC回复台词"}
      ],
      "patrol_anchor_id": "可选巡逻目标锚点ID，如 P2",
      "quest_title": "残章标题（仅 spawn_quest）",
      "quest_objective": "任务目标描述（仅 spawn_quest）",
      "atmosphere_preset": "day | dusk | night_fog | snow（仅 set_atmosphere）",
      "radius": 2.5
    }
  ],
  "test_assertions": [
    "surface_snap",
    "no_mesh_collider",
    "in_campus_bounds"
  ]
}
规则：
1. 仔细识别用户提到的物品（如橘子->orange，灯笼->lantern，茶具->tea_set，桌子->table，卷轴->scroll，石凳->bench，树->tree，凉亭->pavilion，拱桥->bridge，篝火->campfire）。
2. 如果是“放个橘子”，prefab_kind 必须为 "orange"，scale 为 [1, 1, 1]（Unity 侧会自动按真实水果尺寸 0.14m 构建并贴合桌面），offset 为 [0, 0, 0]。
3. 如果用户要求多个物品或组合（如“放一盏灯笼和一套茶具”），拆分为多个 action 并用微小 offset 如 [-0.35, 0, 0] 和 [0.35, 0, 0] 防止重叠。
4. 如果是 NPC 设计，必须填充 npc_title、greeting 和至少 2 条 dialogue_choices。
5. 如果是残章任务，生成 spawn_quest 并可附带 spawn_npc / spawn_prop(scroll)。
6. 严禁输出非 JSON 内容。
"""


def _extract_anchor_id(text: str, anchors: List[Dict[str, Any]], fallback_idx: int = 0) -> str:
    m = re.findall(r"\[([PM]\d+)", text)
    if m:
        return m[0]
    if anchors and fallback_idx < len(anchors):
        return str(anchors[fallback_idx].get("id", "P1"))
    return ""


def _deterministic_plan(mode: str, instruction: str, anchors: List[Dict[str, Any]]) -> Dict[str, Any]:
    """Fast deterministic Chinese/English semantic planner when LLM is offline or times out."""
    text = instruction.strip()
    lower = text.lower()
    primary_anchor = _extract_anchor_id(text, anchors, 0)
    secondary_anchor = ""
    found_ids = re.findall(r"\[([PM]\d+)", text)
    if len(found_ids) >= 2:
        secondary_anchor = found_ids[1]
    elif len(anchors) >= 2:
        secondary_anchor = str(anchors[1].get("id", ""))

    actions: List[Dict[str, Any]] = []
    assertions = ["surface_snap", "no_mesh_collider", "in_campus_bounds"]

    # Delete intent
    if any(k in text for k in ["删除", "删掉", "清除", "移除"]) or "delete" in lower or "remove" in lower:
        actions.append({
            "type": "delete_near",
            "name": "清除附近生成物",
            "anchor_id": primary_anchor,
            "radius": 3.0,
        })
        return {
            "summary": f"清除锚点 {primary_anchor or '当前位置'} 附近的造物对象",
            "actions": actions,
            "test_assertions": ["in_campus_bounds"],
        }

    # Atmosphere intent
    if any(k in text for k in ["夜", "夜晚", "夜雾", "黄昏", "暮色", "傍晚", "下雪", "雪景", "白天", "晴天"]):
        preset = "day"
        if any(k in text for k in ["夜", "夜雾"]):
            preset = "night_fog"
        elif any(k in text for k in ["黄昏", "暮色", "傍晚"]):
            preset = "dusk"
        elif any(k in text for k in ["雪"]):
            preset = "snow"
        actions.append({
            "type": "set_atmosphere",
            "name": f"切换天象({preset})",
            "atmosphere_preset": preset,
        })
        if mode == "map" and not any(k in text for k in ["亭", "桥", "树", "灯", "牌", "桌"]):
            return {
                "summary": f"切换闵行校区天象氛围为 {preset}",
                "actions": actions,
                "test_assertions": ["in_campus_bounds"],
            }

    # NPC intent
    if mode == "npc" or any(k in text for k in ["npc", "角色", "师兄", "师姐", "老人", "书生", "侠客", "守卫", "掌柜", "摊主"]):
        npc_name = "南洋游侠·自定义"
        for kw, nm in [
            ("卖橘", "卖橘老伯"), ("橘子摊", "卖橘老伯"), ("师兄", "清风师兄"),
            ("师姐", "晚晴师姐"), ("书生", "南洋书生"), ("守卫", "思源门卫"),
            ("掌柜", "思源茶肆掌柜"), ("老人", "湖畔老者"),
        ]:
            if kw in text:
                npc_name = nm
                break
        actions.append({
            "type": "spawn_npc",
            "name": npc_name,
            "anchor_id": primary_anchor,
            "npc_title": "闵行奇人",
            "greeting": f"少侠留步！{text[:28]}",
            "color_hex": "#2B5B84",
            "patrol_anchor_id": secondary_anchor,
            "dialogue_choices": [
                {"option": "请教此地有何奇闻？", "reply": "此地乃交大闵行胜景，近日思源湖畔异象频生，少侠不妨细查。"},
                {"option": "多谢指点，告辞。", "reply": "江湖路远，少侠保重！"},
            ],
        })
        assertions.append("npc_interactable")
        return {
            "summary": f"在 {primary_anchor or '目标点'} 生成可交互 NPC「{npc_name}」",
            "actions": actions,
            "test_assertions": assertions,
        }

    # Quest / Chapter intent
    if mode == "quest" or any(k in text for k in ["残章", "任务", "剧情", "支线", "寻宝", "线索"]):
        title = "《思源新章》"
        m_title = re.search(r"《([^》]+)》", text)
        if m_title:
            title = f"《{m_title.group(1)}》"
        actions.append({
            "type": "spawn_quest",
            "name": title,
            "anchor_id": primary_anchor,
            "patrol_anchor_id": secondary_anchor,
            "quest_title": title,
            "quest_objective": text[:60] if text else "前往锚点查探南洋残卷线索",
        })
        actions.append({
            "type": "spawn_prop",
            "name": "残章密卷",
            "prefab_kind": "scroll",
            "anchor_id": primary_anchor,
            "offset": [0.0, 0.0, 0.0],
            "scale": [1.0, 1.0, 1.0],
            "color_hex": "#E6D2A2",
            "count": 1,
        })
        if secondary_anchor:
            actions.append({
                "type": "spawn_npc",
                "name": "残章引路人",
                "anchor_id": secondary_anchor,
                "npc_title": "南洋秘闻使",
                "greeting": f"少侠可是为{title}而来？",
                "color_hex": "#7A3B2E",
                "dialogue_choices": [
                    {"option": "正是，请告知线索。", "reply": "线索已藏于先前的锚点密卷之中，速去查验！"},
                    {"option": "我这就动身。", "reply": "祝少侠旗开得胜！"},
                ],
            })
        return {
            "summary": f"生成残章任务 {title} 及对应密卷与引路人",
            "actions": actions,
            "test_assertions": assertions,
        }

    # Prop & Map Structure matching (supports multi-item in one prompt!)
    catalog = [
        (["橘子", "桔子", "橙子", "orange"], "spawn_prop", "orange", "鲜橘", "#FF8C1A"),
        (["苹果", "apple"], "spawn_prop", "apple", "红苹果", "#D63031"),
        (["灯笼", "宫灯", "lantern"], "spawn_prop", "lantern", "宋韵宫灯", "#E84118"),
        (["茶具", "茶壶", "茶杯", "tea"], "spawn_prop", "tea_set", "青瓷茶具", "#63A69F"),
        (["木桌", "桌子", "石桌", "table"], "spawn_prop", "table", "实木方桌", "#8C5A3C"),
        (["卷轴", "残卷", "密信", "scroll"], "spawn_prop", "scroll", "古籍卷轴", "#E8D5A7"),
        (["书", "古籍", "典籍", "book"], "spawn_prop", "book", "线装古籍", "#3B5998"),
        (["石凳", "凳子", "长椅", "bench"], "spawn_prop", "bench", "青石长凳", "#95A5A6"),
        (["木箱", "箱子", "宝箱", "crate"], "spawn_prop", "crate", "雕花木箱", "#9C6B3B"),
        (["树", "桂花", "松树", "银杏", "tree"], "spawn_structure", "tree", "校园古树", "#2E7D32"),
        (["凉亭", "亭子", "pavilion"], "spawn_structure", "pavilion", "宋韵凉亭", "#A93226"),
        (["桥", "拱桥", "bridge"], "spawn_structure", "bridge", "青石拱桥", "#B2BABB"),
        (["牌子", "路牌", "告示", "sign"], "spawn_prop", "sign", "木质路牌", "#7E5109"),
        (["篝火", "火盆", "火堆", "campfire"], "spawn_prop", "campfire", "暖意篝火", "#FF6B00"),
    ]

    # Parse count like "3个橘子" or "三个灯笼"
    count = 1
    m_num = re.search(r"(\d+)\s*[个盏套把棵座张本]", text)
    if m_num:
        count = max(1, min(12, int(m_num.group(1))))
    else:
        cn_nums = {"两": 2, "二": 2, "三": 3, "四": 4, "五": 5, "六": 6}
        for k, v in cn_nums.items():
            if f"{k}个" in text or f"{k}盏" in text or f"{k}棵" in text:
                count = v
                break

    matched = []
    for keywords, act_type, kind, display, color in catalog:
        if any(kw in text or kw in lower for kw in keywords):
            # Avoid matching "桌子" when user says "在这个桌子上放个橘子"
            if kind == "table" and any(o in text for o in ["橘子", "桔子", "橙子", "苹果", "灯笼", "茶具", "卷轴", "书"]):
                if "桌子上" in text or "桌上" in text:
                    continue
            matched.append((act_type, kind, display, color))

    if not matched:
        matched.append(("spawn_prop", "orange", "造物物件", "#FF8C1A"))

    for idx, (act_type, kind, display, color) in enumerate(matched):
        off_x = (idx - (len(matched) - 1) * 0.5) * 0.42 if len(matched) > 1 else 0.0
        actions.append({
            "type": act_type,
            "name": display,
            "prefab_kind": kind,
            "anchor_id": primary_anchor,
            "offset": [round(off_x, 3), 0.0, 0.0],
            "scale": [1.0, 1.0, 1.0],
            "color_hex": color,
            "count": count if idx == 0 else 1,
        })

    names = "、".join(a["name"] for a in actions)
    return {
        "summary": f"在 {primary_anchor or '指定位置'} 生成 {names}（自动贴合表面并执行 QA 校验）",
        "actions": actions,
        "test_assertions": assertions,
    }


def plan_inengine_actions(
    llm: OpenLuxClient,
    mode: str,
    instruction: str,
    anchors: List[Dict[str, Any]],
    player_pos: Optional[List[float]] = None,
) -> Dict[str, Any]:
    """Plans structured Unity runtime actions using gpt-6-luna with deterministic fallback."""
    user_payload = {
        "mode": mode,
        "instruction": instruction,
        "anchors": anchors,
        "player_pos": player_pos or [0.0, 0.0, 0.0],
    }
    parsed, stats = llm.chat_json(
        system_prompt=SYSTEM_PROMPT,
        user_prompt=f"请根据以下 Unity 场景上下文规划动作 JSON：\n{user_payload}",
        max_tokens=1600,
        temperature=0.2,
    )

    used_llm = False
    if parsed and isinstance(parsed.get("actions"), list) and len(parsed["actions"]) > 0:
        plan = parsed
        used_llm = True
    else:
        plan = _deterministic_plan(mode, instruction, anchors)

    return {
        "ok": True,
        "used_llm": used_llm,
        "model": stats.model,
        "latency_sec": stats.latency_sec,
        "summary": plan.get("summary", "已生成执行计划"),
        "actions": plan.get("actions", []),
        "test_assertions": plan.get("test_assertions", ["surface_snap", "no_mesh_collider", "in_campus_bounds"]),
    }
