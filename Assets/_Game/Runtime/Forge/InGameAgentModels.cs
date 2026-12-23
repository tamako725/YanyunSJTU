using System;
using System.Collections.Generic;
using UnityEngine;

namespace YanyunSJTU.Runtime
{
    /// <summary>
    /// 精简重构后的两大核心创作域 + 独立 QA 自动测试工具：
    ///   - MapEdit  : 地图编辑（物件精摆 / NPC设计 / 扩展建筑与地形 / 天象氛围）
    ///   - QuestGen : 任务与叙事生成（主线扩写 / 燕云级多幕残章 / 剧本撰写 / 水墨CG动画合成）
    ///   - AutoTest : 引擎内自动化测试与 Bug 自愈闭环
    /// </summary>
    public enum AgentDomainTab
    {
        MapEdit = 0,
        QuestGen = 1,
        AutoTest = 2
    }

    [Serializable]
    public class SpatialPin
    {
        public string Id;           // P1, P2 (3D) or M1, M2 (2D)
        public string Source;       // "3d" or "2d"
        public string Label;        // e.g. "Table_Test表面" or "思源湖附近"
        public string HitObject;    // hit GameObject name
        public Vector3 Position;
        public Vector3 Normal;
        public GameObject MarkerVisual;
    }

    [Serializable]
    public class AgentDialogueChoiceDto
    {
        public string option;
        public string reply;
    }

    [Serializable]
    public class ModelPartSpecDto
    {
        public string name;
        public string shape; // box | cylinder | sphere | capsule
        public float[] local_pos;
        public float[] local_scale;
        public float[] local_rot;
        public string color_hex;
        public string texture_path;
        public float metallic = 0.08f;
        public float smoothness = 0.42f;
    }

    [Serializable]
    public class AgentActionSpec
    {
        public string type;
        public string name;
        public string prefab_kind;
        public string anchor_id;
        public float[] offset;
        public bool use_absolute_pos;
        public float[] scale;
        public string color_hex;
        public int count = 1;
        public string npc_title;
        public string greeting;
        public List<AgentDialogueChoiceDto> dialogue_choices;
        public string patrol_anchor_id;
        public string quest_title;
        public string quest_objective;
        public string atmosphere_preset;
        public float radius = 2.5f;
        // Runtime existing-object mutation fields (for mcp.unity.modify_scene_object)
        public string target_name;
        public bool has_active_state;
        public bool active_state = true;
        public bool has_collider_state;
        public bool collider_enabled = true;
        public bool snap_to_ground;
        public string texture_path;
        public string new_text;
        // Runtime gameplay tuning & audio fields (for mcp.unity.tune_gameplay / play_audio)
        public float player_speed_mult;
        public float player_jump_mult;
        public float player_damage_mult;
        public bool heal_player;
        public float boss_hp_mult;
        public float camera_fov;
        public string audio_clip;
        public bool is_bgm = true;
        public float fade_seconds = 1.2f;
        // Companion NPC & Procedural Multi-Part 3D Model fields
        public bool follow_player;
        public string replace_target_name;
        public List<ModelPartSpecDto> model_parts;
    }

    [Serializable]
    public class AgentPlanResponse
    {
        public bool ok;
        public bool used_llm;
        public string model;
        public float latency_sec;
        public string summary;
        public List<AgentActionSpec> actions;
        public List<string> test_assertions;
    }

    [Serializable]
    public class ReActStepDto
    {
        public int step_index;
        public string thought;
        public string tool_name;
        public string tool_args_summary;
        public string observation;
    }

    [Serializable]
    public class EpicStepDto
    {
        public string step_id;
        public string title;
        public string objective;
        public string landmark;
        public string step_type;
        public string npc_name;
        public string npc_title;
        public string dialogue_line;
        public List<AgentDialogueChoiceDto> dialogue_choices;
        public string clue_scroll_title;
        public string clue_scroll_body;
        public float[] world_pos;
    }

    [Serializable]
    public class EpicActDto
    {
        public int act_index;
        public string act_title;
        public string synopsis;
        public List<EpicStepDto> steps;
    }

    [Serializable]
    public class EpicQuestDto
    {
        public string quest_scope; // "main_quest" or "side_chapter"
        public string title;
        public string tagline;
        public string estimated_playtime;
        public List<EpicActDto> acts;
    }

    [Serializable]
    public class CinematicBeatDto
    {
        public string cg_file_path;
        public string cg_resource_name;
        public string scene_title;
        public string speaker;
        public string subtitle;
        public float duration = 5.0f;
        public float zoom_start = 1.0f;
        public float zoom_end = 1.12f;
    }

    [Serializable]
    public class ReActStepResponse
    {
        public bool ok;
        public string session_id;
        public string status; // "done" or "need_user_input"
        public bool used_llm;
        public string model;
        public float latency_sec;
        public string assistant_reply;
        public string question;
        public List<string> quick_options;
        public List<ReActStepDto> steps;
        public List<AgentActionSpec> actions;
        public EpicQuestDto epic_quest;
        public List<CinematicBeatDto> cinematic_beats;
    }

    [Serializable]
    public class ReActStartResponse
    {
        public bool ok;
        public string job_id;
        public string session_id;
        public string state;
    }

    [Serializable]
    public class ReActJobPollResponse
    {
        public bool ok;
        public string job_id;
        public string session_id;
        public string state; // "running", "done", "error"
        public string current_stage;
        public List<ReActStepDto> steps;
        public ReActStepResponse result;
        public string error;
    }

    public class AgentChatMessage
    {
        public string Role; // "user", "thought", "tool", "assistant"
        public string Title;
        public string Body;
    }

    public class SpawnedArtifactRecord
    {
        public string Name;
        public string Kind;
        public string AnchorId;
        public GameObject Root;
        public Vector3 ExpectedSupportPoint;
        public bool ExpectSurfaceSnap;
    }

    public class AutoTestCheckResult
    {
        public string CheckName;
        public string TargetName;
        public bool Passed;
        public bool AutoFixed;
        public string Detail;
    }

    public class AutoTestReport
    {
        public int TotalChecks;
        public int PassedChecks;
        public int AutoFixedCount;
        public List<AutoTestCheckResult> Results = new List<AutoTestCheckResult>();
        public string Summary =>
            $"自检项 {TotalChecks} | 通过 {PassedChecks}/{TotalChecks} | 自动修复 {AutoFixedCount} 项";
    }

    // ==================== Independent Player-Sim Test Agent DTOs ====================

    [Serializable]
    public class PlaytestStepSpecDto
    {
        public string step_id;
        public string action; // walk_to | jump_probe | interact_e | inspect_prop | barrier_probe
        public string target_name;
        public float[] target_pos;
        public string expected;
    }

    [Serializable]
    public class PlaytestPlanResponse
    {
        public bool ok;
        public string test_run_id;
        public string session_id;
        public string agent_role;
        public string test_suite_name;
        public string rationale;
        public List<PlaytestStepSpecDto> steps;
        public float latency_sec;
    }

    [Serializable]
    public class PlaytestStepTelemetryDto
    {
        public string step_id;
        public string action;
        public string target_name;
        public bool reached;
        public float distance_to_target;
        public int stuck_events;
        public string blocked_by;
        public float ground_gap_m;
        public int mesh_collider_count;
        public bool oob_detected;
        public bool interact_triggered;
        public bool companion_followed;
        public int visual_part_count;
        public bool texture_bound;
        public int cg_ready_count;
        public string note;
    }

    [Serializable]
    public class PlaytestBugDto
    {
        public string severity;
        public string target;
        public string symptom;
        public string suspected_cause;
        public string fix_hint;
    }

    [Serializable]
    public class PlaytestVerdictResponse
    {
        public bool ok;
        public string test_run_id;
        public string session_id;
        public string agent_role;
        public bool passed;
        public int score;
        public int total_steps;
        public int passed_steps;
        public string summary;
        public List<PlaytestBugDto> bugs;
        public string autofix_prompt;
        public float latency_sec;
    }
}
