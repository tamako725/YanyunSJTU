# 《燕云交大》客户端工具中台设计方案（对标米哈游 28 届早鸟实习生·客户端工具开发）

> **定位**：基于现有《燕云交大》Unity 6 URP 开源 Demo（`D:\Unity\Projects\YanyunSJTU`），构建一套面向游戏工业化研发管线的 **自进化客户端工具中台（YanyunForge Agent Hub）**。  
> **核心策略**：将 **Unity 工业级工具链开发（C# Editor / UI Toolkit / Asset Pipeline / CI）** 与你的科研方向 **Agent 自进化（Self-Evolving Agent）** 深度融合，避免"套壳聊天机器人"，做出**可量化、可回滚、可进化的真实工程系统**。

---

## 一、米哈游 28 届早鸟实习生·客户端工具开发 JD 拆解与匹配矩阵

基于米哈游校招/早鸟实习「游戏客户端工具开发」岗位核心职责与任职要求，逐项对齐本项目的现状与工具中台规划：

| JD 核心维度 | 典型岗位要求 | 当前项目已有基础（实测） | 本中台方案补齐与放大点 |
| :--- | :--- | :--- | :--- |
| **1. 编辑器扩展与可视化工具** | 熟悉 Unity Editor 扩展（IMGUI / **UI Toolkit**）、关卡/剧情/战斗可视化配置工具 | 已有 `SceneValidatorWindow`（IMGUI）、一键重建菜单 | 升级为 **UI Toolkit (UXML/USS)** 现代化中台面板 + **GraphView** 任务/残章节点图 + 技能帧轴可视化编辑器 |
| **2. 研发管线（Pipeline）与资产规范** | 资产导入、配表导表、合规检查、构建打包提效，解决策划/美术/程序痛点 | 已有 2,342 物体的 `SceneValidator` 校验与 `SkillConfig` SO | 新增 `AssetPostprocessor` 导入拦截器 + **插件化规则引擎 + 一键 Auto-Fix** + `BuildPipeline` 一键打包与性能门禁 |
| **3. 自动化测试与 QA 诊断** | 自动化测试、Bug 复现、稳定性与性能回归保障 | 已有 `AutoBotController`、`InputRecorderReplayer`、`StuckAndOobDetectors`、`HtmlQaReportGenerator` 及 14 个 PlayMode 用例 | 升级为 **自进化 QA Agent**：探索发现异常（卡死/穿模/空气墙/任务死锁）→ 最小复现录制 → 自动归因 → 沉淀回归用例 |
| **4. AI / Agent 赋能工具链** | 探索大模型/AI 引入客户端工具链，辅助配置生成、自动化测试与智能纠错 | 暂无（仅静态代码生成） | **核心差异化王牌**：构建 **Self-Evolving Agent Hub**（规划-执行-验证-经验沉淀-策略进化闭环），直接串联你的科研背景 |
| **5. 工程基础与跨语言能力** | 扎实 C# / C++ / Python、数据结构算法、跨进程通信、稳定性与性能调优 | 已有 C# 零 GC 对象池、EventBus、ProfilerRecorder | 采用 **Unity C#（工具执行层）+ Python（Agent 编排与自进化大脑）** 经本地 **JSON-RPC / MCP** 桥接，兼顾 C# 与 Python 双栈亮点 |

---

## 二、整体架构：YanyunForge 客户端自进化工具中台

不把工具做成零散的菜单项，而是抽象为统一的 **四层中台架构**，所有业务工具以「标准 Tool Schema」注册到中台，既支持策划/程序在 Unity 里手动点按钮，也支持 Agent 自主编排调用并闭环进化：

```mermaid
flowchart TD
    subgraph L1["1. 交互与可视化层 (Unity UI Toolkit + CLI/CI)"]
        UI_Hub["YanyunForge Hub 面板 (UIElements)"]
        UI_Graph["残章任务 GraphView 编辑器"]
        CLI_CI["Headless Batchmode / CI 门禁入口"]
    end

    subgraph L2["2. Agent 编排与自进化大脑 (Python / C# Dual-Mode)"]
        Orchestrator["中台调度器 (Planner & Router)"]
        Critic["验证与归因器 (Verifier & Critic)"]
        Memory[("自进化记忆库 (AgentMemory)<br/>1. 踩坑规则库 Rules<br/>2. 成功工具链 SOP<br/>3. QA 探索热点图 Heatmap")]
    end

    subgraph L3["3. 工具协议与安全沙盒层 (Local HTTP / JSON-RPC / MCP)"]
        Bridge["Unity Editor Bridge Server"]
        Sandbox["事务沙盒 (Undo Stack / Scene Snapshot / Rollback)"]
        Registry["Tool Schema Registry (反射自动导出工具能力清单)"]
    end

    subgraph L4["4. 确定性 Unity 引擎工具原子层 (Assets/_Tools)"]
        T_PCG["PCG 场景与残章生成器 (数据驱动 JSON -> 场景)"]
        T_QA["自进化 QA Bot (探索/回放/卡死穿模/性能采集)"]
        T_Asset["资产管线校验与 Auto-Fixer (AssetPostprocessor)"]
        T_Build["一键构建与性能基线回归 (BuildPipeline + Profiler)"]
    end

    L1 --> L2
    L1 --> L3
    Orchestrator <--> Memory
    Orchestrator --> Bridge
    Bridge --> Sandbox
    Sandbox --> L4
    L4 -- "Validator日志 / PlayMode结果 / Bot遥测 / Perf数据" --> Critic
    Critic -- "失败归因 + 提炼新规则 / 更新策略权重" --> Memory
    Critic -- "重试指令 / 参数修正" --> Orchestrator
```

### 架构设计的关键工程亮点（面试高频考点）
1. **确定性与非确定性严格解耦**：LLM/Agent 只输出**结构化指令/JSON 配方（Recipe）**，不直接手改 `.unity` YAML；所有场景修改必须经过 C# 确定性工具原子 + Unity `Undo` / 快照沙盒，校验不通过自动回滚，彻底杜绝 AI 破坏工程。
2. **反射驱动的 Tool Registry（类 MCP 协议）**：在 C# 端用自定义特性 `[ForgeTool("pcg.spawn_poi", ...)]` 标注工具方法，中台自动扫描生成 JSON Schema 暴露给 Agent，新增工具无需修改 Agent 框架代码（开闭原则）。
3. **双模运行（在线 LLM 模式 + 离线确定性引擎模式）**：支持接入 OpenAI/DeepSeek/Gemini 兼容 API，也内置离线规则/进化算法模式，保证**无网/无 API Key 时所有工具与自进化实验依然可完整演示和跑 CI**。

---

## 三、五大核心工具方向（含你的 2 个方向 + 3 个 JD 高价值补充）

### 方向 1（核心 · 你提出）：数据驱动 PCG 场景扩建与残章生成 Agent
> **解决痛点**：当前地图偏小、残章剧情偏短，且场景/任务逻辑目前硬编码在 `SjtuBlockoutGenerator.cs` 和 `Stage4QuestSetup.cs` 中，策划无法低成本扩充内容。

* **工具能力**：
  1. **数据驱动解耦**：把地块（Zone）、建筑（Building）、POI、NPC 对话树、残章任务链抽离为标准 JSON/ScriptableObject 配方（`ChapterRecipe.json`），让生成器成为真正的「解释执行器」。
  2. **需求 → 可玩内容生成**：输入自然语言需求（例如：*"在思源湖西侧新增『老校门残影』支线残章：包含 1 个可入内探索的亭台、2 名交大书生 NPC 对话、3 处线索采集与 1 场精英切磋，最终解锁新功法"*）→ Agent 生成 `ChapterRecipe.json` → 调用 Unity 工具原子落地建筑、挂接碰撞体/交互点、重烘焙 NavMesh、绑定任务与触发器。
  3. **自进化闭环（Constraint Evolution）**：
     * 生成后自动运行 `SceneValidator`（检查重叠、悬空、MeshCollider、边界越界）+ `NavMesh.CalculatePath`（检查主角出生点到所有新任务点是否可达）+ 图论环路检查（任务依赖是否有死锁）。
     * 一旦失败（如建筑重叠或任务点不可达），Critic 将错误定位为结构化反馈，Agent 修正配方并**将空间/拓扑约束沉淀为长期规则**，后续生成一次通过率持续上升。

---

### 方向 2（核心 · 你提出）：自进化自动化 QA 与 Bug 诊断 Agent
> **解决痛点**：开发过程中频繁出现穿模、空气墙挡路、任务道具提前拾取死锁、卡死等 Bug，纯手工跑图效率低；现有 `AutoBotController` 仅按预设路径跑，无法发现未知 Bug。

* **工具能力**：
  1. **探索策略驱动的自主测试 Bot**：在现有 `AutoBotController` + `StuckAndOobDetectors` + `InputRecorderReplayer` 基础上，增加「目标驱动 + 好奇心探索（Coverage-Guided Exploration）」：
     * 自动遍历所有 POI、建筑出入口、任务状态分支（包括**故意乱序操作**：如未接任务先拿道具、跳水、连续冲刺撞墙角、战斗中按存档/读档）。
  2. **Bug 自动捕获与最小复现**：一旦触发异常（卡死 >2s、跌落 Y<-2、NavMesh 不可达、Console 出现 Error/Exception、任务状态机停滞、帧时间毛刺 >50ms），自动导出：
     * 异常现场快照（坐标、状态机 State、任务进度、堆栈日志）
     * 可直接一键重放的 `InputReplay.json`（复现脚本）
  3. **自进化闭环（Policy & Regression Evolution）**：
     * **测试策略进化**：将地图网格化为风险热力图（Heatmap），曾出现卡死/空气墙的区域和边界操作序列权重自动提高，下一轮优先定向压测高风险边界（类似软件工程中的 Coverage-Guided Fuzzing + RL/bandit 策略）。
     * **自动化修 Bug 闭环**：对于配置/场景类 Bug（如空气墙 Collider 未关闭、NPC 悬空、NavMesh 断层），QA Agent 可直接生成 Repair Action 调用工具层修复，并自动重放 `InputReplay.json` 验证 Bug 已消失；同时将该复现序列沉淀为新的 PlayMode 回归测试，防止后续迭代复发。

---

### 方向 3（补充 · JD 强刚需）：资产管线合规拦截与自动修复工具（Asset Pipeline & Auto-Fixer）
> **为什么必做**：米哈游客户端工具 JD 几乎必问「美术/策划提交了不规范资产怎么提前拦截？工具怎么帮他们自动修而不是只报红？」

* **工具能力**：
  1. **导入期自动门禁（`AssetPostprocessor`）**：美术拖入贴图/模型/音频时自动检查（如非 2 的幂/超大贴图压缩设置、音频流式加载策略、模型禁止自动勾选 Read/Write 与 MeshCollider、Shader 必须兼容 SRP Batcher）。
  2. **场景级静态审计 + 一键 Auto-Fix**：将现有 `SceneValidatorWindow` 升级为规则插件架构（`IValidationRule`），每条规则同时提供 `Check()` 与 `AutoFix()`（支持 Unity Undo）。
  3. **结合 Agent 自进化**：当出现复杂性能告警（如某区域 DrawCall 或三角形数超标、材质未合批）时，Diagnostic Agent 读取 `ProfilerRecorder` 与场景对象清单，定位罪魁祸首并提出合并/替换/LOD 优化建议，验证帧率/批次收益后将优化模式沉淀进规则库。

---

### 方向 4（补充 · JD 高加分）：可视化残章/技能编辑器（UI Toolkit + GraphView）
> **为什么必做**：客户端工具开发非常看重 **UI 框架能力（Unity 6 主推 UI Toolkit / UIElements，替代老旧 IMGUI）** 和 **策划工作流产品化思维**。

* **工具能力**：
  1. **残章任务节点图（GraphView）**：可视化编辑「对话节点 → 采集/探索节点 → 封印解除节点 → Boss 战节点」，实时静态检查**孤立节点、死锁环路、未绑定引用**。
  2. **技能帧数据时间轴（针对 `SkillConfig.asset`）**：可视化拖动调整 3 段连招的前摇/判定帧/后摇、HitStop 顿帧时长、震屏曲线，一键在 Scene 中预览攻击判定盒（Hitbox Gizmo）。
  3. **与 Agent 联动**：策划可以在节点图里选中一个空节点，点击「Agent 补全支线」，Agent 根据上下文自动填充合法子图并直接渲染到 GraphView 上，支持人工微调。

---

### 方向 5（补充 · 工业化收口）：一键构建、性能回归门禁与 HTML 诊断看板
> **为什么必做**：把前面的所有工具串成一条真正的 **CI/CD 工业化管线**，面试时拿出一份自动生成的「版本质量与性能对比报告」极具说服力。

* **工具能力**：
  1. **一键打包管线（`BuildPipeline`）**：自动校验场景 → 跑全套 PlayMode 自动化测试 → 打包 Windows 64 位 `.exe` 到 `D:\Unity\Builds\YanyunSJTU\`。
  2. **性能基线对比（Perf Regression Gate）**：自动对比本次构建与上次基线的 FPS、每帧 GC、DrawCall/Batches、内存占用及 QA 覆盖率，超阈值直接标红阻断，输出交互式 HTML 报告（基于现有 `HtmlQaReportGenerator` 升级）。

---

## 四、核心学术与简历亮点：Agent 自进化（Self-Evolution）落地设计

为了让你简历上的「Agent 自进化科研经历」与这个「游戏客户端工具中台」形成强因果闭环，建议把自进化明确落到 **3 个具体机制 + 可量化实验指标** 上（拒绝空谈概念）：

### 1. 三层自进化机制
| 进化层级 | 对应学术概念 | 在本工具中台中的具体实现 |
| :--- | :--- | :--- |
| **规则记忆进化（Memory Evolution）** | Reflexion / Episodic-to-Semantic Memory | 每次 PCG 校验失败、资产报错或 QA 发现 Bug，Critic 提取最小因果三元组 `(Context, Failure, Constraint)` 写入 `EvolutionMemory.json`，下次生成前检索注入（RAG/Top-K），避免重犯同类错误。 |
| **策略与参数进化（Policy Evolution）** | Bandit / Coverage-Guided Fuzzing | QA Agent 维护场景网格与动作序列的「异常发现收益矩阵（UCB/Reward）」，每轮测试根据新覆盖区域数与新 Bug 检出数动态更新探索策略权重，自动聚焦高风险区域（如建筑门框、湖岸碰撞、任务乱序分支）。 |
| **技能/用例库进化（Skill Library Evolution）** | Voyager-style Skill Library | QA Agent 发现并验证通过的 Bug 复现路径自动封装为持久化回归测试用例；PCG 高评分的建筑布局/任务子图自动沉淀为可复用模板（Skill Templates），供后续复杂残章组合调用。 |

### 2. 可写进简历的量化对比实验（设计目标）
等系统落地后，我们用真实脚本跑多轮迭代（Round 1 → Round 5），记录真实曲线写进报告和简历（**严禁编造数据，全部实测产出**）：
* **PCG 生成自进化指标**：随着记忆库迭代，新残章/场景生成的 `SceneValidator` + `NavMesh` **一次校验通过率（Pass@1）** 变化趋势 & 平均修复轮数下降趋势。
* **QA Agent 自进化指标**：对比「固定路径 Bot」vs「随机探索 Bot」vs「自进化 QA Agent」在相同测试时长内的 **地图空间覆盖率、状态分支覆盖率、人工注入 Bug（如故意留空气墙/悬空/任务死锁）的检出率与复现耗时**。
* **工具链研发提效指标**：新增一个完整残章（场景+NPC+任务+校验+回归测试）从手工编码耗时 vs 中台工具化耗时对比。

---

## 五、分阶段实施路线建议（先核心后外围）

为了避免摊子铺太大导致半成品，建议按 **3 个递进阶段** 落地：

| 阶段 | 核心交付 | 对应模块 | 产出价值 |
| :--- | :--- | :--- | :--- |
| **Phase 1（中台底座 + UI Toolkit）** | 1. 反射式 `ForgeToolRegistry` + 本地 JSON-RPC Bridge<br>2. **UI Toolkit** `YanyunForge Hub` 主控面板<br>3. `AssetPostprocessor` + 规则插件化 `SceneValidator`（含一键 Auto-Fix） | 底座 + 方向 3 | 立马具备工业级 Unity 编辑器工具架构与现代化 UI 展示 |
| **Phase 2（PCG 扩建 + 自进化 QA 核心闭环）** | 1. 场景/残章 JSON 数据驱动改造 + **PCG 生成与自进化记忆闭环**<br>2. **自进化 QA Agent**（探索热力图 + 故意乱序/边界压测 + 最小复现录制 + 自动回归沉淀）<br>3. 真实多轮自进化对比实验数据 | 方向 1 + 方向 2 | **最硬核的简历亮点与科研挂钩点**，同时直接解决地图小、残章短、修 Bug 难 |
| **Phase 3（可视化收口 + CI 打包）** | 1. **GraphView** 残章任务编辑器 / `SkillConfig` 帧轴面板<br>2. 一键 `BuildPipeline` 打包 `.exe` + 性能回归 HTML 看板 | 方向 4 + 方向 5 | 完整工业化工具链闭环，可直接交付 `.exe` 与演示视频 |

---

## 六、待你确认的 4 个设计拍板点

在动手写代码前，先和你对齐这 4 个关键选择：

1. **范围优先级**：你是想 **Phase 1 + Phase 2 先做深做透**（重点打穿「中台底座 + PCG 自进化生成 + QA 自进化测试」），还是 **5 个方向全量按阶段推进**？
2. **中台大脑语言选型**：
   * **方案 A（推荐 · 双栈加分）**：Unity 端纯 C# 负责 UI Toolkit 面板、确定性工具原子、事务沙盒与本地 HTTP/JSON-RPC 服务；外部轻量 **Python Agent 引擎** 负责 LLM 调用、Memory/Policy 自进化与多轮实验评估（同时内置纯 C# 离线回退模式）。
   * **方案 B（纯 C# 一体化）**：全部写在 Unity Editor C# 内（通过 `UnityWebRequest` 调 LLM API），零外部依赖但 Python 侧科研脚本扩展性略弱。
3. **LLM 接口策略**：你本地有没有常用的 LLM API（如 DeepSeek / OpenAI / Gemini / Ollama 本地模型）方便联调？无论有没有，我们都会保证 **离线确定性进化模式 + 标准 OpenAI 兼容接口** 双支持。
4. **QA 自进化演示场景**：为了直观展示 QA Agent 真的能“测出 Bug 并修好”，我们可以做一个 **「可控 Bug 注入演练模式（Fault Injection Benchmark）」**（一键注入 4~5 类经典游戏 Bug：天台空气墙卡死、任务道具提前拾取死锁、NPC 悬空、NavMesh 断层、恶意 MeshCollider），让 QA Agent 自主跑图发现、录制复现并给出/执行修复——你觉得这个演示设计如何？
