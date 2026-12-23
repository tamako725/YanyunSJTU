using System;
using System.Collections.Generic;
using UnityEngine;

namespace YanyunSJTU.Runtime
{
    /// <summary>
    /// 引擎内实时造物执行器：将 AgentPlanResponse 的每个 Action 转化为高辨识度 3D PBR 物件、
    /// 建筑结构、可交互 NPC（含分支对话与巡逻）、残章任务或天象氛围，并严格执行表面贴合（零悬空/零MeshCollider）。
    /// </summary>
    public static class InGameAgentExecutor
    {
        private static Transform containerRoot;
        private static Shader cachedLitShader;

        private static Transform EnsureContainer()
        {
            if (containerRoot != null) return containerRoot;
            GameObject existing = GameObject.Find("YanyunForge_RuntimeGenerated");
            if (existing == null) existing = new GameObject("YanyunForge_RuntimeGenerated");
            containerRoot = existing.transform;
            return containerRoot;
        }

        private static Shader GetLitShader()
        {
            if (cachedLitShader == null)
            {
                cachedLitShader = Shader.Find("Universal Render Pipeline/Lit");
                if (cachedLitShader == null) cachedLitShader = Shader.Find("Standard");
            }
            return cachedLitShader;
        }

        private static Material CreatePbrMat(Color color, float smoothness = 0.45f, float metallic = 0.05f, Color? emission = null)
        {
            Material m = new Material(GetLitShader());
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
            else m.color = color;
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
            if (emission.HasValue)
            {
                m.EnableKeyword("_EMISSION");
                if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", emission.Value);
            }
            return m;
        }

        private static Color ParseColor(string hex, Color fallback)
        {
            if (!string.IsNullOrEmpty(hex) && ColorUtility.TryParseHtmlString(hex, out Color c))
                return c;
            return fallback;
        }

        /// <summary>在玩家脚前 2.4m 放置一张实木方桌，方便立刻测试“在这个桌子上放个橘子”。</summary>
        public static GameObject SpawnTestTableInFrontOfPlayer(List<SpawnedArtifactRecord> registry)
        {
            PlayerHFSM player = UnityEngine.Object.FindFirstObjectByType<PlayerHFSM>();
            Vector3 pos = Vector3.zero;
            if (player != null)
            {
                pos = player.transform.position + player.transform.forward * 2.6f;
                pos.y = CampusMap2DController.SampleGroundY(pos.x, pos.z);
            }
            GameObject table = BuildProp("table", "测试实木方桌", new Color(0.54f, 0.34f, 0.20f, 1f));
            table.transform.SetParent(EnsureContainer(), true);
            SnapBottomToPoint(table, pos);
            registry.Add(new SpawnedArtifactRecord
            {
                Name = table.name,
                Kind = "table",
                AnchorId = "PlayerFront",
                Root = table,
                ExpectedSupportPoint = pos,
                ExpectSurfaceSnap = true
            });
            return table;
        }

        public static List<SpawnedArtifactRecord> ExecutePlan(
            AgentPlanResponse plan,
            List<SpatialPin> pins,
            List<SpawnedArtifactRecord> globalRegistry,
            List<string> customQuests,
            out string logSummary)
        {
            var batch = new List<SpawnedArtifactRecord>();
            if (plan == null || plan.actions == null || plan.actions.Count == 0)
            {
                logSummary = "未收到可执行的动作列表。";
                return batch;
            }

            var logs = new List<string>();
            foreach (AgentActionSpec act in plan.actions)
            {
                if (act == null || string.IsNullOrEmpty(act.type)) continue;
                string actType = act.type.ToLowerInvariant();
                Vector3 basePos = act.use_absolute_pos
                    ? Vector3.zero
                    : ResolveAnchorPosition(act.anchor_id, pins, out _);
                Vector3 offset = (act.offset != null && act.offset.Length >= 3)
                    ? new Vector3(act.offset[0], act.offset[1], act.offset[2])
                    : Vector3.zero;
                if (act.use_absolute_pos)
                {
                    offset.y = CampusMap2DController.SampleGroundYIgnoring(offset.x, offset.z, null);
                }
                Vector3 scaleVec = (act.scale != null && act.scale.Length >= 3)
                    ? new Vector3(
                        Mathf.Clamp(act.scale[0], 0.2f, 6f),
                        Mathf.Clamp(act.scale[1], 0.2f, 6f),
                        Mathf.Clamp(act.scale[2], 0.2f, 6f))
                    : Vector3.one;

                if (actType == "spawn_prop" || actType == "spawn_structure")
                {
                    int count = Mathf.Clamp(act.count <= 0 ? 1 : act.count, 1, 12);
                    string kind = string.IsNullOrEmpty(act.prefab_kind) ? "orange" : act.prefab_kind.ToLowerInvariant();
                    Color c = ParseColor(act.color_hex, new Color(1.0f, 0.55f, 0.10f, 1f));

                    for (int i = 0; i < count; i++)
                    {
                        Vector3 spread = Vector3.zero;
                        if (count > 1)
                        {
                            float angle = (i / (float)count) * Mathf.PI * 2f;
                            float r = kind == "tree" ? 2.4f : (kind == "orange" || kind == "apple" ? 0.18f : 0.65f);
                            spread = new Vector3(Mathf.Cos(angle) * r, 0f, Mathf.Sin(angle) * r);
                        }

                        Vector3 targetPt = basePos + offset + spread;
                        string displayName = string.IsNullOrEmpty(act.name) ? kind : act.name;
                        if (count > 1) displayName = $"{displayName}_{i + 1}";

                        GameObject go = BuildProp(kind, displayName, c);
                        if (!string.IsNullOrEmpty(act.texture_path))
                        {
                            Texture2D propTex = LoadDiskTextureSafe(act.texture_path);
                            if (propTex != null)
                            {
                                foreach (Renderer pr in go.GetComponentsInChildren<Renderer>(true))
                                {
                                    if (pr == null) continue;
                                    Material m = CreatePbrMat(Color.white, 0.40f, 0.05f);
                                    if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", propTex);
                                    m.mainTexture = propTex;
                                    pr.material = m;
                                }
                            }
                        }
                        go.transform.SetParent(EnsureContainer(), true);
                        go.transform.localScale = Vector3.Scale(go.transform.localScale, scaleVec);
                        SnapBottomToPoint(go, targetPt);

                        var rec = new SpawnedArtifactRecord
                        {
                            Name = displayName,
                            Kind = kind,
                            AnchorId = act.anchor_id ?? "",
                            Root = go,
                            ExpectedSupportPoint = targetPt,
                            ExpectSurfaceSnap = true
                        };
                        batch.Add(rec);
                        globalRegistry.Add(rec);
                    }
                    logs.Add($"生成 {count} 个 {act.name ?? kind} @ ({basePos.x:F1}, {basePos.y:F2}, {basePos.z:F1})");
                }
                else if (actType == "spawn_npc" || actType == "spawn_companion_npc")
                {
                    // 去重：若已存在同名 NPC，先原地移除旧实例，防止自愈轮次叠罗汉导致 +1.8m 悬空！
                    string targetNpcObjName = "NPC_" + (string.IsNullOrEmpty(act.name) ? "自定义侠客" : act.name);
                    RemoveExistingByName(globalRegistry, targetNpcObjName);
                    RemoveExistingByName(globalRegistry, act.name);

                    Vector3 targetPt = basePos + offset;
                    targetPt.y = CampusMap2DController.SampleGroundYIgnoring(targetPt.x, targetPt.z, null);
                    Color robeColor = ParseColor(act.color_hex, new Color(0.18f, 0.36f, 0.54f, 1f));
                    Vector3? patrolPos = null;
                    if (!string.IsNullOrEmpty(act.patrol_anchor_id))
                    {
                        patrolPos = ResolveAnchorPosition(act.patrol_anchor_id, pins, out _);
                    }

                    GameObject npc = BuildNpc(act, robeColor, targetPt, patrolPos);
                    if (!string.IsNullOrEmpty(act.texture_path))
                    {
                        Texture2D npcTex = LoadDiskTextureSafe(act.texture_path);
                        if (npcTex != null)
                        {
                            foreach (Renderer nr in npc.GetComponentsInChildren<Renderer>(true))
                            {
                                if (nr == null || nr.gameObject.name.Contains("Head") || nr.gameObject.name.Contains("Hair")) continue;
                                Material m = CreatePbrMat(Color.white, 0.38f, 0.05f);
                                if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", npcTex);
                                m.mainTexture = npcTex;
                                nr.material = m;
                            }
                        }
                    }
                    npc.transform.SetParent(EnsureContainer(), true);
                    SnapBottomToPoint(npc, targetPt);

                    bool isCompanion = act.follow_player || actType == "spawn_companion_npc";
                    if (isCompanion)
                    {
                        NpcCompanionFollower follower = npc.AddComponent<NpcCompanionFollower>();
                        follower.CompanionName = string.IsNullOrEmpty(act.name) ? "同行伙伴" : act.name;
                    }

                    var rec = new SpawnedArtifactRecord
                    {
                        Name = npc.name,
                        Kind = isCompanion ? "companion_npc" : "npc",
                        AnchorId = act.anchor_id ?? "",
                        Root = npc,
                        ExpectedSupportPoint = targetPt,
                        ExpectSurfaceSnap = true
                    };
                    batch.Add(rec);
                    globalRegistry.Add(rec);
                    logs.Add(isCompanion
                        ? $"生成可同行跟随 NPC「{act.name}」@ ({targetPt.x:F1}, {targetPt.y:F1}, {targetPt.z:F1})"
                        : $"生成可交互 NPC「{act.name}」@ ({targetPt.x:F1}, {targetPt.y:F1}, {targetPt.z:F1})");
                }
                else if (actType == "build_3d_model")
                {
                    string modelName = string.IsNullOrEmpty(act.name) ? "CustomModel_3D" : act.name;
                    RemoveExistingByName(globalRegistry, modelName);

                    Vector3 targetPt = basePos + offset;
                    // If replacing an existing scene object (e.g., Boundary_Nanyang), locate it, hide old mesh, and place new model in-place!
                    if (!string.IsNullOrEmpty(act.replace_target_name))
                    {
                        foreach (Transform t in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                        {
                            if (t == null) continue;
                            if (t.gameObject.name.IndexOf(act.replace_target_name, StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                targetPt = t.position;
                                targetPt.y = CampusMap2DController.SampleGroundYIgnoring(targetPt.x, targetPt.z, t);
                                t.gameObject.SetActive(false);
                                break;
                            }
                        }
                    }
                    else
                    {
                        targetPt.y = CampusMap2DController.SampleGroundYIgnoring(targetPt.x, targetPt.z, null);
                    }

                    GameObject modelRoot = BuildCompositeModel(modelName, act.model_parts, act.texture_path, act.color_hex);
                    modelRoot.transform.SetParent(EnsureContainer(), true);
                    modelRoot.transform.localScale = Vector3.Scale(modelRoot.transform.localScale, scaleVec);
                    SnapBottomToPoint(modelRoot, targetPt);

                    var rec = new SpawnedArtifactRecord
                    {
                        Name = modelName,
                        Kind = "custom_3d_model",
                        AnchorId = act.anchor_id ?? "",
                        Root = modelRoot,
                        ExpectedSupportPoint = targetPt,
                        ExpectSurfaceSnap = true
                    };
                    batch.Add(rec);
                    globalRegistry.Add(rec);
                    int pCount = act.model_parts != null ? act.model_parts.Count : 1;
                    logs.Add($"构建高精复合 3D 模型「{modelName}」（{pCount} 个几何构件）@ ({targetPt.x:F1}, {targetPt.y:F1}, {targetPt.z:F1})");
                }
                else if (actType == "spawn_quest")
                {
                    string qTitle = string.IsNullOrEmpty(act.quest_title) ? "《思源新章》" : act.quest_title;
                    string qObj = string.IsNullOrEmpty(act.quest_objective) ? "前往锚点查探线索" : act.quest_objective;
                    customQuests.Add($"{qTitle}：{qObj}");

                    GameObject beacon = BuildQuestBeacon(qTitle, basePos + offset);
                    beacon.transform.SetParent(EnsureContainer(), true);
                    SnapBottomToPoint(beacon, basePos + offset);

                    var rec = new SpawnedArtifactRecord
                    {
                        Name = qTitle + "_信标",
                        Kind = "quest_beacon",
                        AnchorId = act.anchor_id ?? "",
                        Root = beacon,
                        ExpectedSupportPoint = basePos + offset,
                        ExpectSurfaceSnap = true
                    };
                    batch.Add(rec);
                    globalRegistry.Add(rec);

                    if (NarrativeDirector.Instance != null)
                    {
                        NarrativeDirector.Instance.ShowSubtitle("残章开启", $"{qTitle} — {qObj}", 5.0f);
                    }
                    if (UIManager.Instance != null)
                    {
                        UIManager.Instance.ShowToast($"新残章已激活：{qTitle}", 4.5f);
                    }
                    logs.Add($"激活残章 {qTitle}");
                }
                else if (actType == "set_atmosphere")
                {
                    ApplyAtmosphere(act.atmosphere_preset);
                    logs.Add($"切换场景天象：{act.atmosphere_preset}");
                }
                else if (actType == "break_seal")
                {
                    int disabled = 0;
                    foreach (Transform t in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    {
                        if (t == null) continue;
                        string n = t.gameObject.name.ToLowerInvariant();
                        if (n.Contains("seal") || n.Contains("redwall") || n.Contains("barrier") || n.Contains("airwall") || n.Contains("封印"))
                        {
                            t.gameObject.SetActive(false);
                            foreach (Collider col in t.GetComponentsInChildren<Collider>(true)) col.enabled = false;
                            disabled++;
                        }
                    }
                    EventBus.Publish(new SealBrokenEvent());
                    logs.Add($"已强制解除天台封印并关闭 {disabled} 个红墙/屏障对象");
                }
                else if (actType == "modify_object")
                {
                    string kw = (act.target_name ?? act.name ?? "").Trim();
                    int modified = 0;
                    Texture2D diskTex = null;
                    if (!string.IsNullOrEmpty(act.texture_path) && System.IO.File.Exists(act.texture_path))
                    {
                        try
                        {
                            byte[] rawBytes = System.IO.File.ReadAllBytes(act.texture_path);
                            diskTex = new Texture2D(2, 2, TextureFormat.RGBA32, true);
                            if (diskTex.LoadImage(rawBytes))
                            {
                                diskTex.wrapMode = TextureWrapMode.Repeat;
                                diskTex.filterMode = FilterMode.Bilinear;
                            }
                            else
                            {
                                UnityEngine.Object.Destroy(diskTex);
                                diskTex = null;
                            }
                        }
                        catch { diskTex = null; }
                    }
                    if (!string.IsNullOrEmpty(kw))
                    {
                        foreach (Transform t in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                        {
                            if (t == null) continue;
                            if (t.gameObject.name.IndexOf(kw, StringComparison.OrdinalIgnoreCase) < 0) continue;
                            if (act.has_active_state || !act.active_state) t.gameObject.SetActive(act.active_state);
                            if (act.has_collider_state || !act.collider_enabled)
                            {
                                foreach (Collider col in t.GetComponentsInChildren<Collider>(true)) col.enabled = act.collider_enabled;
                            }
                            if (act.snap_to_ground)
                            {
                                Vector3 p = t.position;
                                p.y = CampusMap2DController.SampleGroundYIgnoring(p.x, p.z, t);
                                SnapBottomToPoint(t.gameObject, p);
                            }
                            else if (act.offset != null && act.offset.Length >= 3 && (Mathf.Abs(act.offset[0]) > 0.001f || Mathf.Abs(act.offset[1]) > 0.001f || Mathf.Abs(act.offset[2]) > 0.001f))
                            {
                                t.position += new Vector3(act.offset[0], act.offset[1], act.offset[2]);
                            }
                            if (act.scale != null && act.scale.Length >= 3)
                            {
                                t.localScale = Vector3.Scale(t.localScale, scaleVec);
                            }
                            if (diskTex != null)
                            {
                                foreach (Renderer r in t.GetComponentsInChildren<Renderer>(true))
                                {
                                    Material mat = CreatePbrMat(Color.white, 0.35f, 0.05f);
                                    if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", diskTex);
                                    mat.mainTexture = diskTex;
                                    r.material = mat;
                                }
                            }
                            else if (!string.IsNullOrEmpty(act.color_hex) && ColorUtility.TryParseHtmlString(act.color_hex, out Color newCol))
                            {
                                foreach (Renderer r in t.GetComponentsInChildren<Renderer>(true))
                                {
                                    r.material = CreatePbrMat(newCol, 0.45f, 0.05f);
                                }
                            }
                            if (!string.IsNullOrEmpty(act.new_text))
                            {
                                foreach (TextMesh tm in t.GetComponentsInChildren<TextMesh>(true))
                                {
                                    tm.text = act.new_text;
                                }
                            }
                            modified++;
                            if (modified >= 16) break;
                        }
                    }
                    logs.Add($"已实时修改匹配「{kw}」的 {modified} 个场景对象" + (diskTex != null ? "（含新贴图）" : ""));
                }
                else if (actType == "tune_gameplay")
                {
                    var tuned = new List<string>();
                    PlayerHFSM p = UnityEngine.Object.FindFirstObjectByType<PlayerHFSM>();
                    if (p != null && p.Config != null)
                    {
                        if (act.player_speed_mult > 0.1f)
                        {
                            float m = Mathf.Clamp(act.player_speed_mult, 0.3f, 3.0f);
                            p.Config.WalkSpeed = Mathf.Clamp(5.5f * m, 2.0f, 18f);
                            p.Config.RunSpeed = Mathf.Clamp(9.2f * m, 3.5f, 28f);
                            tuned.Add($"移速x{m:F2}");
                        }
                        if (act.player_jump_mult > 0.1f)
                        {
                            float m = Mathf.Clamp(act.player_jump_mult, 0.4f, 3.0f);
                            p.Config.FirstJumpHeight = Mathf.Clamp(2.2f * m, 1.0f, 8.0f);
                            p.Config.DoubleJumpHeight = Mathf.Clamp(3.8f * m, 1.5f, 12.0f);
                            tuned.Add($"跳跃x{m:F2}");
                        }
                    }
                    foreach (CombatActor ca in CombatActor.RegisteredActors)
                    {
                        if (ca == null) continue;
                        if (ca.IsPlayer)
                        {
                            if (act.player_damage_mult > 0.1f)
                            {
                                ca.ScaleAttackDamage(act.player_damage_mult);
                                tuned.Add($"伤害x{act.player_damage_mult:F2}");
                            }
                            if (act.heal_player)
                            {
                                ca.SetCurrentHp(ca.MaxHp);
                                tuned.Add("主角回满血");
                            }
                        }
                        else if (act.boss_hp_mult > 0.05f && ca.ActorId.IndexOf("Boss", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            ca.SetCurrentHp(ca.MaxHp * Mathf.Clamp(act.boss_hp_mult, 0.1f, 3.0f));
                            tuned.Add($"Boss血量x{act.boss_hp_mult:F2}");
                        }
                    }
                    if (act.camera_fov >= 35f && act.camera_fov <= 100f && Camera.main != null)
                    {
                        Camera.main.fieldOfView = act.camera_fov;
                        tuned.Add($"FOV={act.camera_fov:F0}");
                    }
                    string msg = tuned.Count > 0 ? string.Join("、", tuned) : "玩法参数已应用";
                    if (UIManager.Instance != null) UIManager.Instance.ShowToast($"实时玩法调优：{msg}", 4.0f);
                    logs.Add($"玩法调优：{msg}");
                }
                else if (actType == "play_audio")
                {
                    AudioManager am = AudioManager.EnsureInstance();
                    string clip = string.IsNullOrEmpty(act.audio_clip) ? "Audio/bgm_fog_guzheng" : act.audio_clip;
                    if (act.is_bgm)
                    {
                        am.PlayBgm(clip, act.fade_seconds > 0.05f ? act.fade_seconds : 1.2f);
                        logs.Add($"切换 BGM：{clip}");
                    }
                    else
                    {
                        PlayerHFSM p = UnityEngine.Object.FindFirstObjectByType<PlayerHFSM>();
                        am.PlaySfx(clip, p != null ? p.transform.position : Vector3.zero, 1f);
                        logs.Add($"播放音效：{clip}");
                    }
                }
                else if (actType == "run_auto_test")
                {
                    AutoTestReport rep = InGameAutoTester.RunFullVerification(globalRegistry, true);
                    if (UIManager.Instance != null) UIManager.Instance.ShowToast($"Agent 自动体检：{rep.Summary}", 5.0f);
                    logs.Add($"引擎自动体检完成：{rep.Summary}");
                }
                else if (actType == "teleport_player")
                {
                    PlayerHFSM p = UnityEngine.Object.FindFirstObjectByType<PlayerHFSM>();
                    if (p != null)
                    {
                        Vector3 dest = act.use_absolute_pos ? offset : (basePos + offset);
                        dest.y = CampusMap2DController.SampleGroundY(dest.x, dest.z) + 1.0f;
                        p.TeleportTo(dest);
                        logs.Add($"已将玩家传送至 ({dest.x:F1}, {dest.y:F1}, {dest.z:F1})");
                    }
                }
                else if (actType == "delete_by_name")
                {
                    string kw = (act.target_name ?? act.name ?? "").Trim();
                    int removed = RemoveExistingByName(globalRegistry, kw);
                    logs.Add($"按名称清除匹配「{kw}」的 {removed} 个造物对象");
                }
                else if (actType == "delete_near")
                {
                    float r = Mathf.Clamp(act.radius <= 0f ? 3f : act.radius, 0.5f, 25f);
                    int removed = 0;
                    for (int i = globalRegistry.Count - 1; i >= 0; i--)
                    {
                        var rec = globalRegistry[i];
                        if (rec.Root == null)
                        {
                            globalRegistry.RemoveAt(i);
                            continue;
                        }
                        if (Vector3.Distance(rec.Root.transform.position, basePos) <= r)
                        {
                            UnityEngine.Object.Destroy(rec.Root);
                            globalRegistry.RemoveAt(i);
                            removed++;
                        }
                    }
                    logs.Add($"清除了锚点附近 {removed} 个造物对象");
                }
            }

            logSummary = logs.Count > 0 ? string.Join("；", logs) : "执行完成";
            return batch;
        }

        public static string ActivateEpicQuestAndCinematics(
            EpicQuestDto epic,
            List<CinematicBeatDto> cinematics,
            List<SpawnedArtifactRecord> globalRegistry,
            List<string> customQuests,
            bool playCinematicImmediately)
        {
            var summaryParts = new List<string>();
            if (epic != null && !string.IsNullOrEmpty(epic.title) && epic.acts != null && epic.acts.Count > 0)
            {
                // 清理上一次生成的旧任务信标，避免二次激活时叠放重复触发器
                Transform rootContainer = EnsureContainer();
                for (int ci = rootContainer.childCount - 1; ci >= 0; ci--)
                {
                    Transform ch = rootContainer.GetChild(ci);
                    if (ch != null && ch.name.StartsWith("ForgeQuest_", StringComparison.OrdinalIgnoreCase))
                    {
                        UnityEngine.Object.Destroy(ch.gameObject);
                    }
                }

                string scopeTag = epic.quest_scope == "main_quest" ? "[主线接入]" : "[残章接入]";
                int totalSteps = 0;
                int loreRegistered = 0;
                var runtimeSteps = new List<QuestSystem.DynamicQuestStepRuntime>();

                foreach (EpicActDto act in epic.acts)
                {
                    if (act == null || act.steps == null) continue;
                    totalSteps += act.steps.Count;
                    foreach (EpicStepDto st in act.steps)
                    {
                        if (st == null) continue;
                        Vector3 stepPos = Vector3.zero;
                        if (st.world_pos != null && st.world_pos.Length >= 3)
                        {
                            stepPos = FindClearWalkablePoint(new Vector3(st.world_pos[0], 2.0f, st.world_pos[2]));
                            st.world_pos[0] = stepPos.x;
                            st.world_pos[1] = stepPos.y;
                            st.world_pos[2] = stepPos.z;
                        }

                        string loreId = "";
                        if (NarrativeDirector.Instance != null && !string.IsNullOrEmpty(st.clue_scroll_title) && !string.IsNullOrEmpty(st.clue_scroll_body))
                        {
                            loreId = "forge_" + st.step_id + "_" + UnityEngine.Random.Range(100, 999);
                            NarrativeDirector.Instance.RegisterLoreEntry(new LoreScrollEntry
                            {
                                id = loreId,
                                title = st.clue_scroll_title,
                                sealText = "南洋秘录",
                                subtitle = $"{epic.title} · {act.act_title}",
                                body = st.clue_scroll_body
                            });
                            loreRegistered++;
                        }

                        // 为每一步在场景中生成真实可交互的 POIAnchor 触发点（按 [E] 自动推进下一步！）
                        string poiId = $"ForgeStep_{runtimeSteps.Count + 1}_{st.step_id}";
                        GameObject triggerBeacon = BuildQuestBeacon($"{st.title} ({st.landmark})", stepPos);
                        triggerBeacon.transform.SetParent(EnsureContainer(), true);
                        SnapBottomToPoint(triggerBeacon, stepPos);

                        SphereCollider sc = triggerBeacon.AddComponent<SphereCollider>();
                        sc.isTrigger = true;
                        sc.radius = 2.8f;
                        sc.center = new Vector3(0f, 1.0f, 0f);

                        POIAnchor anchor = triggerBeacon.AddComponent<POIAnchor>();
                        anchor.Configure(
                            poiId,
                            string.IsNullOrEmpty(st.title) ? st.step_id : st.title,
                            POIType.Interactable,
                            MapZone.ZoneB_SiyuanLake,
                            2.8f,
                            new Color(0.98f, 0.82f, 0.32f, 1f),
                            st.objective);

                        runtimeSteps.Add(new QuestSystem.DynamicQuestStepRuntime
                        {
                            PoiId = poiId,
                            ActTitle = act.act_title ?? "",
                            StepTitle = string.IsNullOrEmpty(st.title) ? st.step_id : st.title,
                            Objective = st.objective ?? "",
                            Landmark = st.landmark ?? "闵行校区",
                            WorldPos = stepPos,
                            DialogueSpeaker = st.npc_name ?? "",
                            DialogueLine = st.dialogue_line ?? "",
                            LoreId = loreId,
                            TriggerGo = triggerBeacon
                        });
                    }
                }

                customQuests.Add($"{scopeTag} {epic.title}（{epic.acts.Count}幕 / {totalSteps}步 · {epic.estimated_playtime}）");

                // 真正接管游戏本体 QuestSystem（HUD 主线目标、罗盘方向箭头、3D 屏幕菱形指引标与 [E] 触发器全部实时联动！）
                QuestSystem qs = QuestSystem.Instance != null ? QuestSystem.Instance : UnityEngine.Object.FindFirstObjectByType<QuestSystem>();
                if (qs != null && runtimeSteps.Count > 0)
                {
                    qs.ActivateDynamicQuestChain(epic.title, runtimeSteps);
                }

                summaryParts.Add($"已真实接入游戏 QuestSystem：{scopeTag} {epic.title}（{epic.acts.Count}幕/{totalSteps}步，收录 {loreRegistered} 卷古籍，HUD与3D方向标已同步指路）");
            }

            if (cinematics != null && cinematics.Count > 0)
            {
                summaryParts.Add($"已合成 {cinematics.Count} 幕水墨 CG 过场动画");
                if (playCinematicImmediately)
                {
                    PlayCinematicBeats(cinematics);
                }
            }

            return summaryParts.Count > 0 ? string.Join("；", summaryParts) : "";
        }

        public static void PlayCinematicBeats(List<CinematicBeatDto> cinematics)
        {
            if (NarrativeDirector.Instance == null || cinematics == null || cinematics.Count == 0) return;
            var beats = new CutsceneBeat[cinematics.Count];
            for (int i = 0; i < cinematics.Count; i++)
            {
                var c = cinematics[i];
                beats[i] = new CutsceneBeat
                {
                    cgFilePath = c.cg_file_path,
                    cgResourceName = c.cg_resource_name,
                    speaker = string.IsNullOrEmpty(c.speaker) ? c.scene_title : $"{c.scene_title} · {c.speaker}",
                    subtitle = c.subtitle,
                    duration = c.duration > 1f ? c.duration : 5.0f,
                    zoomStart = c.zoom_start > 0.5f ? c.zoom_start : 1.0f,
                    zoomEnd = c.zoom_end > 0.5f ? c.zoom_end : 1.12f,
                    panStart = Vector2.zero,
                    panEnd = new Vector2((i % 2 == 0 ? -16f : 16f), -10f)
                };
            }
            if (GameMenuController.Instance != null)
            {
                GameMenuController.Instance.SetMode(GameOverlayMode.None);
            }
            NarrativeDirector.Instance.PlayCutscene(beats);
        }

        private static Vector3 ResolveAnchorPosition(string anchorId, List<SpatialPin> pins, out Vector3 normal)
        {
            normal = Vector3.up;
            if (pins != null && pins.Count > 0)
            {
                if (!string.IsNullOrEmpty(anchorId))
                {
                    foreach (SpatialPin p in pins)
                    {
                        if (string.Equals(p.Id, anchorId, StringComparison.OrdinalIgnoreCase))
                        {
                            normal = p.Normal.sqrMagnitude > 0.01f ? p.Normal : Vector3.up;
                            return p.Position;
                        }
                    }
                }
                SpatialPin latest = pins[pins.Count - 1];
                normal = latest.Normal.sqrMagnitude > 0.01f ? latest.Normal : Vector3.up;
                return latest.Position;
            }

            PlayerHFSM player = UnityEngine.Object.FindFirstObjectByType<PlayerHFSM>();
            if (player != null)
            {
                Vector3 p = player.transform.position + player.transform.forward * 2.2f;
                p.y = CampusMap2DController.SampleGroundY(p.x, p.z);
                return p;
            }
            return Vector3.zero;
        }

        private static int RemoveExistingByName(List<SpawnedArtifactRecord> globalRegistry, string keyword)
        {
            if (globalRegistry == null || string.IsNullOrWhiteSpace(keyword)) return 0;
            int removed = 0;
            for (int i = globalRegistry.Count - 1; i >= 0; i--)
            {
                var rec = globalRegistry[i];
                if (rec == null || rec.Root == null)
                {
                    globalRegistry.RemoveAt(i);
                    continue;
                }
                if (string.Equals(rec.Name, keyword, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(rec.Root.name, keyword, StringComparison.OrdinalIgnoreCase) ||
                    rec.Name.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    UnityEngine.Object.Destroy(rec.Root);
                    globalRegistry.RemoveAt(i);
                    removed++;
                }
            }
            return removed;
        }

        private static Vector3 FindClearWalkablePoint(Vector3 rawPos)
        {
            float groundY = CampusMap2DController.SampleGroundYIgnoring(rawPos.x, rawPos.z, null);
            Vector3 candidate = new Vector3(rawPos.x, groundY, rawPos.z);
            if (!IsBlockedBySolidObstacle(candidate)) return candidate;

            float[] radii = { 2.6f, 4.2f, 6.0f };
            for (int rIdx = 0; rIdx < radii.Length; rIdx++)
            {
                float r = radii[rIdx];
                for (int a = 0; a < 8; a++)
                {
                    float rad = a * 45f * Mathf.Deg2Rad;
                    float cx = rawPos.x + Mathf.Cos(rad) * r;
                    float cz = rawPos.z + Mathf.Sin(rad) * r;
                    float cy = CampusMap2DController.SampleGroundYIgnoring(cx, cz, null);
                    Vector3 pt = new Vector3(cx, cy, cz);
                    if (!IsBlockedBySolidObstacle(pt)) return pt;
                }
            }
            return candidate;
        }

        private static bool IsBlockedBySolidObstacle(Vector3 pt)
        {
            Collider[] hits = Physics.OverlapSphere(pt + Vector3.up * 1.0f, 0.75f);
            foreach (Collider c in hits)
            {
                if (c == null || c.isTrigger) continue;
                string n = c.gameObject.name.ToLowerInvariant();
                if (n.Contains("ground") || n.Contains("terrain") || n.Contains("road") || n.Contains("plaza") || n.Contains("lawn") || n.Contains("player"))
                    continue;
                return true;
            }
            return false;
        }

        public static void SnapBottomToPoint(GameObject root, Vector3 supportPoint)
        {
            root.transform.position = supportPoint;
            Physics.SyncTransforms();

            Renderer[] renderers = root.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return;

            Bounds combined = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
            {
                combined.Encapsulate(renderers[i].bounds);
            }

            float deltaY = supportPoint.y - combined.min.y;
            root.transform.position += new Vector3(0f, deltaY, 0f);
            Physics.SyncTransforms();
        }

        private static GameObject AddPart(
            Transform parent,
            PrimitiveType type,
            string name,
            Vector3 localPos,
            Vector3 localScale,
            Material mat,
            bool removeCollider = true)
        {
            GameObject p = GameObject.CreatePrimitive(type);
            p.name = name;
            p.transform.SetParent(parent, false);
            p.transform.localPosition = localPos;
            p.transform.localScale = localScale;
            Renderer r = p.GetComponent<Renderer>();
            if (r != null) r.sharedMaterial = mat;
            if (removeCollider)
            {
                Collider col = p.GetComponent<Collider>();
                if (col != null) UnityEngine.Object.Destroy(col);
            }
            return p;
        }

        private static void AddFittingBoxCollider(GameObject root)
        {
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return;
            Bounds b = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
            BoxCollider box = root.AddComponent<BoxCollider>();
            box.center = root.transform.InverseTransformPoint(b.center);
            box.size = new Vector3(
                Mathf.Max(0.08f, b.size.x),
                Mathf.Max(0.08f, b.size.y),
                Mathf.Max(0.08f, b.size.z));
        }

        private static Texture2D LoadDiskTextureSafe(string path)
        {
            if (string.IsNullOrEmpty(path) || !System.IO.File.Exists(path)) return null;
            try
            {
                byte[] rawBytes = System.IO.File.ReadAllBytes(path);
                Texture2D tex = new Texture2D(2, 2, TextureFormat.RGBA32, true);
                if (tex.LoadImage(rawBytes))
                {
                    tex.wrapMode = TextureWrapMode.Repeat;
                    tex.filterMode = FilterMode.Bilinear;
                    return tex;
                }
                UnityEngine.Object.Destroy(tex);
            }
            catch { }
            return null;
        }

        private static GameObject BuildCompositeModel(string modelName, List<ModelPartSpecDto> parts, string defaultTexPath, string defaultColorHex)
        {
            GameObject root = new GameObject(modelName);
            Texture2D sharedTex = LoadDiskTextureSafe(defaultTexPath);
            Color fallbackColor = ParseColor(defaultColorHex, new Color(0.76f, 0.74f, 0.70f, 1f));

            if (parts == null || parts.Count == 0)
            {
                parts = new List<ModelPartSpecDto>
                {
                    new ModelPartSpecDto { name = "Pedestal_Base", shape = "box", local_pos = new[] { 0f, 0.25f, 0f }, local_scale = new[] { 2.2f, 0.5f, 1.4f }, color_hex = "#6C7278" },
                    new ModelPartSpecDto { name = "Stele_Body", shape = "box", local_pos = new[] { 0f, 1.7f, 0f }, local_scale = new[] { 1.3f, 2.4f, 0.45f }, color_hex = "#B8B2A6" },
                    new ModelPartSpecDto { name = "Stele_Crown", shape = "box", local_pos = new[] { 0f, 3.05f, 0f }, local_scale = new[] { 1.65f, 0.35f, 0.65f }, color_hex = "#D4AF37" }
                };
            }

            for (int i = 0; i < parts.Count; i++)
            {
                ModelPartSpecDto pt = parts[i];
                if (pt == null) continue;
                string sh = string.IsNullOrEmpty(pt.shape) ? "box" : pt.shape.ToLowerInvariant();
                PrimitiveType prim = PrimitiveType.Cube;
                if (sh == "cylinder" || sh == "pillar") prim = PrimitiveType.Cylinder;
                else if (sh == "sphere" || sh == "orb") prim = PrimitiveType.Sphere;
                else if (sh == "capsule") prim = PrimitiveType.Capsule;

                GameObject child = GameObject.CreatePrimitive(prim);
                child.name = string.IsNullOrEmpty(pt.name) ? $"{modelName}_Part_{i + 1}" : pt.name;
                child.transform.SetParent(root.transform, false);

                if (pt.local_pos != null && pt.local_pos.Length >= 3)
                    child.transform.localPosition = new Vector3(pt.local_pos[0], pt.local_pos[1], pt.local_pos[2]);
                if (pt.local_scale != null && pt.local_scale.Length >= 3)
                    child.transform.localScale = new Vector3(
                        Mathf.Clamp(pt.local_scale[0], 0.05f, 30f),
                        Mathf.Clamp(pt.local_scale[1], 0.05f, 30f),
                        Mathf.Clamp(pt.local_scale[2], 0.05f, 30f));
                if (pt.local_rot != null && pt.local_rot.Length >= 3)
                    child.transform.localEulerAngles = new Vector3(pt.local_rot[0], pt.local_rot[1], pt.local_rot[2]);

                // Zero MeshCollider rule: primitive colliders are Box/Sphere/Capsule — keep them clean
                Color col = ParseColor(pt.color_hex, fallbackColor);
                Texture2D partTex = !string.IsNullOrEmpty(pt.texture_path) ? LoadDiskTextureSafe(pt.texture_path) : sharedTex;
                Material mat = CreatePbrMat(partTex != null ? Color.white : col, Mathf.Clamp01(pt.smoothness), Mathf.Clamp01(pt.metallic));
                if (partTex != null)
                {
                    if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", partTex);
                    mat.mainTexture = partTex;
                }
                Renderer r = child.GetComponent<Renderer>();
                if (r != null) r.material = mat;
            }
            return root;
        }

        private static GameObject BuildProp(string kind, string displayName, Color primaryColor)
        {
            GameObject root = new GameObject("Forge_" + displayName);

            if (kind == "orange" || kind == "apple")
            {
                bool isApple = kind == "apple";
                Color fruitColor = isApple ? new Color(0.84f, 0.14f, 0.14f, 1f) : new Color(0.98f, 0.48f, 0.06f, 1f);
                Material fruitMat = CreatePbrMat(fruitColor, smoothness: 0.62f, metallic: 0.02f);
                Material leafMat = CreatePbrMat(new Color(0.18f, 0.56f, 0.20f, 1f), smoothness: 0.4f);
                Material stemMat = CreatePbrMat(new Color(0.32f, 0.22f, 0.10f, 1f), smoothness: 0.2f);

                // Realistic fruit size (~0.15m diameter so clearly visible on a table)
                AddPart(root.transform, PrimitiveType.Sphere, "FruitBody", new Vector3(0, 0.072f, 0), new Vector3(0.16f, 0.142f, 0.16f), fruitMat);
                AddPart(root.transform, PrimitiveType.Cylinder, "Stem", new Vector3(0, 0.148f, 0), new Vector3(0.014f, 0.018f, 0.014f), stemMat);
                GameObject leaf = AddPart(root.transform, PrimitiveType.Sphere, "Leaf", new Vector3(0.036f, 0.152f, 0.01f), new Vector3(0.065f, 0.012f, 0.032f), leafMat);
                leaf.transform.localRotation = Quaternion.Euler(0, 22f, -18f);
                AddFittingBoxCollider(root);
            }
            else if (kind == "lantern")
            {
                Material redSilk = CreatePbrMat(new Color(0.88f, 0.16f, 0.12f, 1f), 0.35f, 0.05f, new Color(1.0f, 0.42f, 0.14f) * 1.4f);
                Material gold = CreatePbrMat(new Color(0.88f, 0.72f, 0.28f, 1f), 0.7f, 0.6f);
                AddPart(root.transform, PrimitiveType.Cylinder, "Base", new Vector3(0, 0.03f, 0), new Vector3(0.24f, 0.03f, 0.24f), gold);
                AddPart(root.transform, PrimitiveType.Sphere, "GlowBody", new Vector3(0, 0.24f, 0), new Vector3(0.34f, 0.36f, 0.34f), redSilk);
                AddPart(root.transform, PrimitiveType.Cylinder, "Cap", new Vector3(0, 0.43f, 0), new Vector3(0.22f, 0.03f, 0.22f), gold);
                GameObject lightGo = new GameObject("LanternLight");
                lightGo.transform.SetParent(root.transform, false);
                lightGo.transform.localPosition = new Vector3(0, 0.25f, 0);
                Light l = lightGo.AddComponent<Light>();
                l.type = LightType.Point;
                l.color = new Color(1.0f, 0.68f, 0.32f);
                l.range = 7.5f;
                l.intensity = 2.6f;
                AddFittingBoxCollider(root);
            }
            else if (kind == "tea_set")
            {
                Material trayMat = CreatePbrMat(new Color(0.32f, 0.20f, 0.12f, 1f), 0.5f);
                Material celadon = CreatePbrMat(new Color(0.48f, 0.72f, 0.68f, 1f), 0.82f, 0.08f);
                AddPart(root.transform, PrimitiveType.Cube, "Tray", new Vector3(0, 0.015f, 0), new Vector3(0.46f, 0.03f, 0.34f), trayMat);
                AddPart(root.transform, PrimitiveType.Sphere, "Teapot", new Vector3(-0.08f, 0.095f, 0f), new Vector3(0.15f, 0.13f, 0.15f), celadon);
                AddPart(root.transform, PrimitiveType.Sphere, "LidKnob", new Vector3(-0.08f, 0.165f, 0f), new Vector3(0.035f, 0.03f, 0.035f), celadon);
                AddPart(root.transform, PrimitiveType.Cylinder, "Cup1", new Vector3(0.10f, 0.055f, 0.06f), new Vector3(0.065f, 0.035f, 0.065f), celadon);
                AddPart(root.transform, PrimitiveType.Cylinder, "Cup2", new Vector3(0.10f, 0.055f, -0.06f), new Vector3(0.065f, 0.035f, 0.065f), celadon);
                AddFittingBoxCollider(root);
            }
            else if (kind == "table")
            {
                Material wood = CreatePbrMat(new Color(0.46f, 0.28f, 0.16f, 1f), 0.42f);
                Material darkWood = CreatePbrMat(new Color(0.32f, 0.19f, 0.11f, 1f), 0.38f);
                // Keep tabletop collider intact so raycast hits the exact table surface!
                AddPart(root.transform, PrimitiveType.Cube, "TableTop", new Vector3(0, 0.80f, 0), new Vector3(1.50f, 0.08f, 1.00f), wood, removeCollider: false);
                AddPart(root.transform, PrimitiveType.Cube, "LegFL", new Vector3(-0.65f, 0.38f, -0.40f), new Vector3(0.09f, 0.76f, 0.09f), darkWood);
                AddPart(root.transform, PrimitiveType.Cube, "LegFR", new Vector3(0.65f, 0.38f, -0.40f), new Vector3(0.09f, 0.76f, 0.09f), darkWood);
                AddPart(root.transform, PrimitiveType.Cube, "LegBL", new Vector3(-0.65f, 0.38f, 0.40f), new Vector3(0.09f, 0.76f, 0.09f), darkWood);
                AddPart(root.transform, PrimitiveType.Cube, "LegBR", new Vector3(0.65f, 0.38f, 0.40f), new Vector3(0.09f, 0.76f, 0.09f), darkWood);
            }
            else if (kind == "scroll" || kind == "book")
            {
                Material paper = CreatePbrMat(new Color(0.92f, 0.86f, 0.70f, 1f), 0.25f, 0f, new Color(0.35f, 0.28f, 0.12f) * 0.4f);
                Material gold = CreatePbrMat(new Color(0.86f, 0.68f, 0.26f, 1f), 0.65f, 0.5f);
                if (kind == "scroll")
                {
                    GameObject body = AddPart(root.transform, PrimitiveType.Cylinder, "ScrollBody", new Vector3(0, 0.045f, 0), new Vector3(0.07f, 0.19f, 0.07f), paper);
                    body.transform.localRotation = Quaternion.Euler(0, 0, 90f);
                    GameObject cap1 = AddPart(root.transform, PrimitiveType.Cylinder, "CapL", new Vector3(-0.20f, 0.045f, 0), new Vector3(0.082f, 0.02f, 0.082f), gold);
                    cap1.transform.localRotation = Quaternion.Euler(0, 0, 90f);
                    GameObject cap2 = AddPart(root.transform, PrimitiveType.Cylinder, "CapR", new Vector3(0.20f, 0.045f, 0), new Vector3(0.082f, 0.02f, 0.082f), gold);
                    cap2.transform.localRotation = Quaternion.Euler(0, 0, 90f);
                }
                else
                {
                    Material cover = CreatePbrMat(new Color(0.16f, 0.28f, 0.48f, 1f), 0.35f);
                    AddPart(root.transform, PrimitiveType.Cube, "BookCover", new Vector3(0, 0.025f, 0), new Vector3(0.26f, 0.045f, 0.34f), cover);
                    AddPart(root.transform, PrimitiveType.Cube, "Pages", new Vector3(0.01f, 0.025f, 0), new Vector3(0.24f, 0.036f, 0.32f), paper);
                }
                AddFittingBoxCollider(root);
            }
            else if (kind == "tree")
            {
                Material bark = CreatePbrMat(new Color(0.34f, 0.24f, 0.15f, 1f), 0.2f);
                Material leaf1 = CreatePbrMat(new Color(0.18f, 0.46f, 0.22f, 1f), 0.3f);
                Material leaf2 = CreatePbrMat(new Color(0.24f, 0.54f, 0.26f, 1f), 0.32f);
                AddPart(root.transform, PrimitiveType.Cylinder, "Trunk", new Vector3(0, 1.8f, 0), new Vector3(0.45f, 1.8f, 0.45f), bark);
                AddPart(root.transform, PrimitiveType.Sphere, "Canopy1", new Vector3(0, 4.0f, 0), new Vector3(3.2f, 2.4f, 3.2f), leaf1);
                AddPart(root.transform, PrimitiveType.Sphere, "Canopy2", new Vector3(0.8f, 4.8f, 0.5f), new Vector3(2.2f, 1.8f, 2.2f), leaf2);
                AddFittingBoxCollider(root);
            }
            else if (kind == "pavilion")
            {
                Material stone = CreatePbrMat(new Color(0.76f, 0.75f, 0.72f, 1f), 0.35f);
                Material crimson = CreatePbrMat(new Color(0.62f, 0.16f, 0.14f, 1f), 0.45f);
                Material roof = CreatePbrMat(new Color(0.20f, 0.24f, 0.28f, 1f), 0.5f);
                AddPart(root.transform, PrimitiveType.Cylinder, "Platform", new Vector3(0, 0.25f, 0), new Vector3(5.6f, 0.25f, 5.6f), stone, removeCollider: false);
                for (int i = 0; i < 4; i++)
                {
                    float a = (i * 90f + 45f) * Mathf.Deg2Rad;
                    AddPart(root.transform, PrimitiveType.Cylinder, "Pillar_" + i,
                        new Vector3(Mathf.Cos(a) * 2.1f, 2.0f, Mathf.Sin(a) * 2.1f),
                        new Vector3(0.26f, 1.75f, 0.26f), crimson);
                }
                AddPart(root.transform, PrimitiveType.Cube, "Eaves1", new Vector3(0, 3.85f, 0), new Vector3(5.8f, 0.35f, 5.8f), roof);
                AddPart(root.transform, PrimitiveType.Cube, "Eaves2", new Vector3(0, 4.45f, 0), new Vector3(3.6f, 0.55f, 3.6f), roof);
                AddPart(root.transform, PrimitiveType.Sphere, "Finial", new Vector3(0, 4.95f, 0), new Vector3(0.5f, 0.5f, 0.5f), CreatePbrMat(new Color(0.88f, 0.72f, 0.28f, 1f), 0.75f, 0.6f));
            }
            else if (kind == "campfire")
            {
                Material log = CreatePbrMat(new Color(0.32f, 0.20f, 0.12f, 1f), 0.2f);
                Material flame = CreatePbrMat(new Color(1.0f, 0.45f, 0.08f, 1f), 0.2f, 0f, new Color(1.0f, 0.42f, 0.06f) * 2.2f);
                GameObject l1 = AddPart(root.transform, PrimitiveType.Cylinder, "Log1", new Vector3(0, 0.10f, 0), new Vector3(0.14f, 0.42f, 0.14f), log);
                l1.transform.localRotation = Quaternion.Euler(0, 35f, 82f);
                GameObject l2 = AddPart(root.transform, PrimitiveType.Cylinder, "Log2", new Vector3(0, 0.10f, 0), new Vector3(0.14f, 0.42f, 0.14f), log);
                l2.transform.localRotation = Quaternion.Euler(0, -45f, 82f);
                AddPart(root.transform, PrimitiveType.Sphere, "FlameCore", new Vector3(0, 0.28f, 0), new Vector3(0.34f, 0.52f, 0.34f), flame);
                GameObject lightGo = new GameObject("FireLight");
                lightGo.transform.SetParent(root.transform, false);
                lightGo.transform.localPosition = new Vector3(0, 0.55f, 0);
                Light l = lightGo.AddComponent<Light>();
                l.type = LightType.Point;
                l.color = new Color(1.0f, 0.55f, 0.18f);
                l.range = 9f;
                l.intensity = 3.2f;
                AddFittingBoxCollider(root);
            }
            else if (kind == "bench")
            {
                Material stone = CreatePbrMat(new Color(0.68f, 0.70f, 0.72f, 1f), 0.35f);
                AddPart(root.transform, PrimitiveType.Cube, "Seat", new Vector3(0, 0.48f, 0), new Vector3(1.6f, 0.12f, 0.48f), stone, removeCollider: false);
                AddPart(root.transform, PrimitiveType.Cube, "LegL", new Vector3(-0.55f, 0.22f, 0), new Vector3(0.16f, 0.44f, 0.40f), stone);
                AddPart(root.transform, PrimitiveType.Cube, "LegR", new Vector3(0.55f, 0.22f, 0), new Vector3(0.16f, 0.44f, 0.40f), stone);
            }
            else
            {
                // Generic PBR crate / custom primitive
                Material m = CreatePbrMat(primaryColor, 0.45f);
                PrimitiveType pt = kind == "custom_sphere" ? PrimitiveType.Sphere : (kind == "custom_cylinder" ? PrimitiveType.Cylinder : PrimitiveType.Cube);
                AddPart(root.transform, pt, "Body", new Vector3(0, 0.32f, 0), new Vector3(0.64f, 0.64f, 0.64f), m);
                AddFittingBoxCollider(root);
            }

            return root;
        }

        private static GameObject BuildNpc(AgentActionSpec act, Color robeColor, Vector3 spawnPos, Vector3? patrolPos)
        {
            string npcName = string.IsNullOrEmpty(act.name) ? "自定义侠客" : act.name;
            string npcId = "ForgeNPC_" + Guid.NewGuid().ToString("N").Substring(0, 6);
            GameObject root = new GameObject("NPC_" + npcName);

            Material robe = CreatePbrMat(robeColor, 0.38f);
            Material skin = CreatePbrMat(new Color(0.95f, 0.80f, 0.68f, 1f), 0.35f);
            Material hair = CreatePbrMat(new Color(0.12f, 0.11f, 0.13f, 1f), 0.45f);
            Material belt = CreatePbrMat(new Color(0.86f, 0.70f, 0.32f, 1f), 0.6f, 0.4f);

            // Stylized humanoid body (feet at y=0, natural arms down)
            AddPart(root.transform, PrimitiveType.Cylinder, "SkirtRobe", new Vector3(0, 0.48f, 0), new Vector3(0.46f, 0.48f, 0.42f), robe);
            AddPart(root.transform, PrimitiveType.Cube, "Torso", new Vector3(0, 1.15f, 0), new Vector3(0.44f, 0.56f, 0.26f), robe);
            AddPart(root.transform, PrimitiveType.Cube, "Belt", new Vector3(0, 0.92f, 0), new Vector3(0.46f, 0.08f, 0.28f), belt);
            AddPart(root.transform, PrimitiveType.Sphere, "Head", new Vector3(0, 1.60f, 0), new Vector3(0.30f, 0.32f, 0.30f), skin);
            AddPart(root.transform, PrimitiveType.Sphere, "Hair", new Vector3(0, 1.66f, -0.02f), new Vector3(0.32f, 0.26f, 0.32f), hair);
            AddPart(root.transform, PrimitiveType.Capsule, "ArmL", new Vector3(-0.30f, 1.12f, 0), new Vector3(0.13f, 0.30f, 0.13f), robe);
            AddPart(root.transform, PrimitiveType.Capsule, "ArmR", new Vector3(0.30f, 1.12f, 0), new Vector3(0.13f, 0.30f, 0.13f), robe);

            CapsuleCollider col = root.AddComponent<CapsuleCollider>();
            col.center = new Vector3(0, 0.9f, 0);
            col.height = 1.8f;
            col.radius = 0.32f;

            NpcBubbleActor bubble = root.AddComponent<NpcBubbleActor>();
            string greeting = string.IsNullOrEmpty(act.greeting) ? "少侠留步，此处风光独好！" : act.greeting;
            bubble.Configure(npcId, npcName, greeting, 9.0f);

            if (NarrativeDirector.Instance != null)
            {
                var script = new NpcDialogueScript
                {
                    npcId = npcId,
                    speakerName = npcName,
                    speakerTitle = string.IsNullOrEmpty(act.npc_title) ? "闵行奇人" : act.npc_title,
                    greetingLine = greeting,
                    choices = new List<DialogueChoice>()
                };
                if (act.dialogue_choices != null && act.dialogue_choices.Count > 0)
                {
                    foreach (var ch in act.dialogue_choices)
                    {
                        script.choices.Add(new DialogueChoice
                        {
                            optionText = string.IsNullOrEmpty(ch.option) ? "请教一番" : ch.option,
                            replySpeaker = npcName,
                            replyLine = string.IsNullOrEmpty(ch.reply) ? "少侠保重！" : ch.reply
                        });
                    }
                }
                else
                {
                    script.choices.Add(new DialogueChoice
                    {
                        optionText = "打听此地近况",
                        replySpeaker = npcName,
                        replyLine = "近日思源湖畔灵气汇聚，少侠不妨多加探访。"
                    });
                    script.choices.Add(new DialogueChoice
                    {
                        optionText = "告辞",
                        replySpeaker = npcName,
                        replyLine = "后会有期！"
                    });
                }
                NarrativeDirector.Instance.RegisterNpcScript(script);
            }

            if (patrolPos.HasValue && Vector3.Distance(spawnPos, patrolPos.Value) > 1.0f)
            {
                AgentPatrolMover mover = root.AddComponent<AgentPatrolMover>();
                mover.Configure(spawnPos, patrolPos.Value, 2.2f);
            }

            return root;
        }

        private static GameObject BuildQuestBeacon(string title, Vector3 pos)
        {
            GameObject root = new GameObject("QuestBeacon_" + title);
            Material goldGlow = CreatePbrMat(new Color(1.0f, 0.84f, 0.32f, 1f), 0.7f, 0.3f, new Color(1.0f, 0.78f, 0.25f) * 1.6f);
            AddPart(root.transform, PrimitiveType.Cylinder, "Pedestal", new Vector3(0, 0.10f, 0), new Vector3(0.60f, 0.10f, 0.60f), goldGlow);
            AddPart(root.transform, PrimitiveType.Cylinder, "Beam", new Vector3(0, 2.2f, 0), new Vector3(0.08f, 2.1f, 0.08f), goldGlow);
            AddFittingBoxCollider(root);
            return root;
        }

        private static void ApplyAtmosphere(string preset)
        {
            string p = (preset ?? "day").ToLowerInvariant();
            Light sun = null;
            foreach (Light l in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                if (l.type == LightType.Directional) { sun = l; break; }
            }

            RenderSettings.fog = true;
            if (p == "night_fog")
            {
                RenderSettings.fogColor = new Color(0.06f, 0.09f, 0.15f, 1f);
                RenderSettings.fogDensity = 0.0085f;
                RenderSettings.ambientLight = new Color(0.18f, 0.22f, 0.32f, 1f);
                if (sun != null) { sun.color = new Color(0.45f, 0.58f, 0.85f); sun.intensity = 0.55f; sun.transform.rotation = Quaternion.Euler(28f, -40f, 0f); }
            }
            else if (p == "dusk")
            {
                RenderSettings.fogColor = new Color(0.78f, 0.48f, 0.34f, 1f);
                RenderSettings.fogDensity = 0.0045f;
                RenderSettings.ambientLight = new Color(0.58f, 0.40f, 0.32f, 1f);
                if (sun != null) { sun.color = new Color(1.0f, 0.58f, 0.30f); sun.intensity = 1.25f; sun.transform.rotation = Quaternion.Euler(14f, 65f, 0f); }
            }
            else if (p == "snow")
            {
                RenderSettings.fogColor = new Color(0.84f, 0.89f, 0.94f, 1f);
                RenderSettings.fogDensity = 0.006f;
                RenderSettings.ambientLight = new Color(0.75f, 0.82f, 0.90f, 1f);
                if (sun != null) { sun.color = new Color(0.92f, 0.96f, 1.0f); sun.intensity = 1.1f; sun.transform.rotation = Quaternion.Euler(42f, 20f, 0f); }
            }
            else
            {
                RenderSettings.fogColor = new Color(0.76f, 0.85f, 0.92f, 1f);
                RenderSettings.fogDensity = 0.0022f;
                RenderSettings.ambientLight = new Color(0.62f, 0.66f, 0.72f, 1f);
                if (sun != null) { sun.color = new Color(1.0f, 0.96f, 0.88f); sun.intensity = 1.45f; sun.transform.rotation = Quaternion.Euler(48f, -35f, 0f); }
            }
        }
    }

    public class AgentPatrolMover : MonoBehaviour
    {
        private Vector3 pointA;
        private Vector3 pointB;
        private float speed = 2.2f;
        private bool goingToB = true;

        public void Configure(Vector3 a, Vector3 b, float moveSpeed)
        {
            pointA = a;
            pointB = b;
            speed = moveSpeed;
        }

        private void Update()
        {
            if (GameMenuController.IsGameplayInputBlocked) return;
            Vector3 target = goingToB ? pointB : pointA;
            Vector3 flatDelta = new Vector3(target.x - transform.position.x, 0f, target.z - transform.position.z);
            if (flatDelta.magnitude < 0.45f)
            {
                goingToB = !goingToB;
                return;
            }
            Vector3 dir = flatDelta.normalized;
            transform.position += dir * (speed * Time.deltaTime);
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir), Time.deltaTime * 5f);
        }
    }
}
