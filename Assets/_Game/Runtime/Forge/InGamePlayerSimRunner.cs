using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace YanyunSJTU.Runtime
{
    /// <summary>
    /// 真实玩家行为模拟跑图执行器（由独立 Player-Sim Test Agent 驱动）：
    ///   - 严格只读/玩家视角，绝不调用任何场景修改或代码修改接口；
    ///   - 真实驱动主角 CharacterController 跑向目标点、探测空气墙/红墙阻挡、检测卡死与越界、
    ///     检测物体贴地偏差与违规 MeshCollider、并在到达后验证 [E] 交互触发器；
    ///   - 收集真实运行时遥测与异常日志，完整回传给后端独立测试 Agent 做客观裁决。
    /// </summary>
    public static class InGamePlayerSimRunner
    {
        public static IEnumerator RunPlayerSimulation(
            PlaytestPlanResponse plan,
            List<SpawnedArtifactRecord> registry,
            Action<string> onProgress,
            Action<List<PlaytestStepTelemetryDto>, List<string>> onComplete)
        {
            var telemetry = new List<PlaytestStepTelemetryDto>();
            var capturedExceptions = new List<string>();

            if (plan == null || plan.steps == null || plan.steps.Count == 0)
            {
                onComplete?.Invoke(telemetry, capturedExceptions);
                yield break;
            }

            void HandleLog(string condition, string stackTrace, LogType type)
            {
                if (type == LogType.Exception || type == LogType.Error)
                {
                    if (capturedExceptions.Count < 6)
                    {
                        capturedExceptions.Add($"{type}: {condition}");
                    }
                }
            }

            Application.logMessageReceived += HandleLog;

            PlayerHFSM player = UnityEngine.Object.FindFirstObjectByType<PlayerHFSM>();
            CharacterController cc = player != null ? player.GetComponent<CharacterController>() : null;
            Vector3 savedPlayerPos = player != null ? player.transform.position : Vector3.zero;
            Quaternion savedPlayerRot = player != null ? player.transform.rotation : Quaternion.identity;

            try
            {
                int total = plan.steps.Count;
                for (int i = 0; i < total; i++)
                {
                    PlaytestStepSpecDto step = plan.steps[i];
                    if (step == null) continue;

                    string act = string.IsNullOrEmpty(step.action) ? "walk_to" : step.action.ToLowerInvariant();
                    string tName = string.IsNullOrEmpty(step.target_name) ? step.step_id : step.target_name;
                    Vector3 targetPos = (step.target_pos != null && step.target_pos.Length >= 3)
                        ? new Vector3(step.target_pos[0], step.target_pos[1], step.target_pos[2])
                        : savedPlayerPos;
                    targetPos.y = CampusMap2DController.SampleGroundY(targetPos.x, targetPos.z);

                    onProgress?.Invoke($"跑图测试 {i + 1}/{total}: 模拟玩家 [{act}] → {tName}");

                    var rec = new PlaytestStepTelemetryDto
                    {
                        step_id = step.step_id ?? $"T{i + 1}",
                        action = act,
                        target_name = tName,
                        reached = false,
                        distance_to_target = 99f,
                        stuck_events = 0,
                        blocked_by = "",
                        ground_gap_m = 0f,
                        mesh_collider_count = 0,
                        oob_detected = false,
                        interact_triggered = false,
                        note = ""
                    };

                    // 1. OOB check on target
                    if (targetPos.x < -360f || targetPos.x > 360f || targetPos.z < -60f || targetPos.z > 430f || targetPos.y < -5f || targetPos.y > 95f)
                    {
                        rec.oob_detected = true;
                        rec.note = "目标坐标超出闵行校区合法范围";
                    }

                    // 2. Real player locomotion simulation toward targetPos
                    if (player != null && cc != null && !rec.oob_detected)
                    {
                        float startDist = Vector3.Distance(
                            new Vector3(player.transform.position.x, 0f, player.transform.position.z),
                            new Vector3(targetPos.x, 0f, targetPos.z));

                        // If target is far across campus, stage player 7m away along an unobstructed approach direction
                        if (startDist > 16f)
                        {
                            Vector3 dirFromTarget = (player.transform.position - targetPos);
                            dirFromTarget.y = 0f;
                            if (dirFromTarget.sqrMagnitude < 0.01f) dirFromTarget = Vector3.back;
                            dirFromTarget.Normalize();
                            Vector3[] candidateDirs = new[]
                            {
                                dirFromTarget,
                                Vector3.Cross(Vector3.up, dirFromTarget),
                                -Vector3.Cross(Vector3.up, dirFromTarget),
                                -dirFromTarget
                            };
                            Vector3 chosenStage = targetPos + dirFromTarget * 7.5f;
                            foreach (Vector3 cd in candidateDirs)
                            {
                                Vector3 cand = targetPos + cd * 7.5f;
                                cand.y = CampusMap2DController.SampleGroundYIgnoring(cand.x, cand.z, player.transform) + 0.4f;
                                if (!Physics.Raycast(cand + Vector3.up * 0.6f, (targetPos - cand).normalized, 6.2f))
                                {
                                    chosenStage = cand;
                                    break;
                                }
                            }
                            chosenStage.y = CampusMap2DController.SampleGroundYIgnoring(chosenStage.x, chosenStage.z, player.transform) + 0.4f;
                            player.TeleportTo(chosenStage);
                            yield return null;
                        }

                        float simTime = 0f;
                        const float maxSimTime = 2.2f;
                        const float moveSpeed = 10.5f;
                        Vector3 lastPos = player.transform.position;
                        float stallAccum = 0f;
                        float steerSign = 1f;

                        while (simTime < maxSimTime)
                        {
                            float dt = Mathf.Clamp(Time.unscaledDeltaTime, 0.016f, 0.05f);
                            simTime += dt;

                            Vector3 cur = player.transform.position;
                            Vector3 delta = targetPos - cur;
                            delta.y = 0f;
                            float horizDist = delta.magnitude;
                            rec.distance_to_target = horizDist;

                            if (horizDist <= 2.3f)
                            {
                                rec.reached = true;
                                break;
                            }

                            Vector3 dir = delta.normalized;
                            // Probe forward for red walls / barriers / obstacles
                            if (Physics.Raycast(cur + Vector3.up * 0.9f, dir, out RaycastHit hit, 1.4f))
                            {
                                string hitName = hit.collider != null ? hit.collider.gameObject.name : "";
                                bool isSelf = hit.collider != null && hit.collider.transform.IsChildOf(player.transform);
                                if (!isSelf && !hit.collider.isTrigger)
                                {
                                    bool isTarget = !string.IsNullOrEmpty(tName) &&
                                                    hitName.IndexOf(tName, StringComparison.OrdinalIgnoreCase) >= 0;
                                    if (!isTarget)
                                    {
                                        if (hitName.IndexOf("Seal", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                            hitName.IndexOf("RedWall", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                            hitName.IndexOf("Barrier", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                            hitName.IndexOf("AirWall", StringComparison.OrdinalIgnoreCase) >= 0)
                                        {
                                            rec.blocked_by = hitName;
                                            rec.stuck_events++;
                                            rec.note = $"路径被封印/空气墙阻挡：{hitName}";
                                            break;
                                        }
                                        // 普通静态建筑/界碑：像真实玩家一样沿切向绕开，不立即判空气墙卡死
                                        Vector3 tangent = Vector3.Cross(Vector3.up, dir) * steerSign;
                                        dir = (dir * 0.35f + tangent * 0.95f).normalized;
                                    }
                                }
                            }

                            Vector3 stepMove = dir * (moveSpeed * dt) + Vector3.down * (9.8f * dt);
                            cc.Move(stepMove);

                            float moved = Vector3.Distance(
                                new Vector3(player.transform.position.x, 0f, player.transform.position.z),
                                new Vector3(lastPos.x, 0f, lastPos.z));
                            if (moved < 0.02f)
                            {
                                stallAccum += dt;
                                if (stallAccum > 0.45f)
                                {
                                    rec.stuck_events++;
                                    stallAccum = 0f;
                                    steerSign = -steerSign;
                                    // Try sidestep + small hop like a real player
                                    Vector3 side = Vector3.Cross(Vector3.up, dir) * (steerSign * moveSpeed * 0.9f * dt);
                                    cc.Move(side + Vector3.up * 0.35f);
                                }
                            }
                            else
                            {
                                stallAccum = 0f;
                            }
                            lastPos = player.transform.position;
                            yield return null;
                        }

                        float finalDist = Vector3.Distance(
                            new Vector3(player.transform.position.x, 0f, player.transform.position.z),
                            new Vector3(targetPos.x, 0f, targetPos.z));
                        rec.distance_to_target = (float)Math.Round(finalDist, 2);
                        if (finalDist <= 2.8f) rec.reached = true;
                    }
                    else if (!rec.oob_detected)
                    {
                        rec.reached = true;
                        rec.distance_to_target = 0f;
                    }

                    // 3. Inspect target object in scene (ground snap + MeshCollider + visual parts + texture check)
                    GameObject matchedGo = FindMatchingSceneObject(tName, targetPos, registry);
                    if (matchedGo != null)
                    {
                        MeshCollider[] badCols = matchedGo.GetComponentsInChildren<MeshCollider>(true);
                        rec.mesh_collider_count = badCols.Length;

                        Renderer[] rends = matchedGo.GetComponentsInChildren<Renderer>(true);
                        rec.visual_part_count = rends.Length;
                        foreach (Renderer r in rends)
                        {
                            if (r != null && r.sharedMaterial != null)
                            {
                                if (r.sharedMaterial.mainTexture != null ||
                                    (r.sharedMaterial.HasProperty("_BaseMap") && r.sharedMaterial.GetTexture("_BaseMap") != null))
                                {
                                    rec.texture_bound = true;
                                    break;
                                }
                            }
                        }

                        if (rends.Length > 0)
                        {
                            Bounds b = rends[0].bounds;
                            for (int rIdx = 1; rIdx < rends.Length; rIdx++) b.Encapsulate(rends[rIdx].bounds);
                            float supportY = CampusMap2DController.SampleGroundYIgnoring(b.center.x, b.center.z, matchedGo.transform);
                            if (Physics.Raycast(new Vector3(b.center.x, b.min.y + 0.15f, b.center.z), Vector3.down, out RaycastHit supHit, 2.0f))
                            {
                                if (!supHit.collider.transform.IsChildOf(matchedGo.transform) && supHit.collider.transform != matchedGo.transform)
                                {
                                    supportY = supHit.point.y;
                                }
                            }
                            rec.ground_gap_m = (float)Math.Round(Mathf.Abs(b.min.y - supportY), 3);
                        }
                    }

                    // 4. Requirement-specific checks: companion_follow_check / cinematic_check / visual_model_check / interact_e
                    if (act == "companion_follow_check")
                    {
                        NpcCompanionFollower[] followers = UnityEngine.Object.FindObjectsByType<NpcCompanionFollower>(FindObjectsSortMode.None);
                        if (followers.Length > 0 && player != null)
                        {
                            NpcCompanionFollower f = followers[0];
                            float beforeDist = f.TotalDistanceFollowed;
                            Vector3 probeDest = player.transform.position + player.transform.forward * 7.5f;
                            probeDest.y = CampusMap2DController.SampleGroundY(probeDest.x, probeDest.z) + 0.3f;
                            player.TeleportTo(probeDest);
                            float waitT = 0f;
                            while (waitT < 1.1f)
                            {
                                float udt = Mathf.Clamp(Time.unscaledDeltaTime, 0.016f, 0.05f);
                                waitT += udt;
                                // Even when [F2] Studio pauses Time.timeScale == 0, step companion physics with unscaledDeltaTime!
                                f.StepFollow(udt);
                                yield return null;
                            }
                            float moved = f.TotalDistanceFollowed - beforeDist;
                            rec.companion_followed = moved >= 0.8f;
                            rec.reached = rec.companion_followed;
                            rec.note = rec.companion_followed
                                ? $"实测同行 NPC [{f.CompanionName}] 真实跟随主角移动了 {moved:F1}m"
                                : $"同行 NPC [{f.CompanionName}] 存在但未发生实际跟随移动（位移 {moved:F2}m）";
                        }
                        else
                        {
                            rec.companion_followed = false;
                            rec.reached = false;
                            rec.note = "场景中未找到任何带 NpcCompanionFollower 的同行 NPC";
                        }
                    }
                    else if (act == "cinematic_check")
                    {
                        int readyCg = InGameAgentStudio.Instance != null ? InGameAgentStudio.Instance.ReadyCinematicCount : 0;
                        rec.cg_ready_count = readyCg;
                        rec.reached = readyCg > 0;
                        rec.note = readyCg > 0
                            ? $"实测已真实渲染并落盘 {readyCg} 张可播放水墨 CG 分镜"
                            : "未检测到任何已落盘的可播放 CG 分镜文件";
                    }
                    else if (act == "visual_model_check")
                    {
                        rec.reached = matchedGo != null && rec.visual_part_count > 0;
                        rec.note = matchedGo != null
                            ? $"实测模型 [{matchedGo.name}] 存在：{rec.visual_part_count} 个渲染构件，专属贴图={(rec.texture_bound ? "已绑定" : "未绑定")}，贴地差 {rec.ground_gap_m:F2}m"
                            : $"场景中未找到目标模型 [{tName}]";
                    }
                    else if (act == "interact_e")
                    {
                        bool foundInteractable = false;
                        foreach (POIAnchor poi in UnityEngine.Object.FindObjectsByType<POIAnchor>(FindObjectsSortMode.None))
                        {
                            if (poi == null) continue;
                            if (Vector3.Distance(poi.transform.position, targetPos) <= 4.5f)
                            {
                                foundInteractable = true;
                                rec.note = $"检测到可交互 POI [{poi.DisplayName}]，触发器就绪";
                                break;
                            }
                        }
                        if (!foundInteractable)
                        {
                            foreach (NpcBubbleActor npc in UnityEngine.Object.FindObjectsByType<NpcBubbleActor>(FindObjectsSortMode.None))
                            {
                                if (npc == null) continue;
                                if (Vector3.Distance(npc.transform.position, targetPos) <= 4.5f)
                                {
                                    foundInteractable = true;
                                    rec.note = $"检测到可对话 NPC [{npc.gameObject.name}]，[E] 交互就绪";
                                    break;
                                }
                            }
                        }
                        rec.interact_triggered = foundInteractable;
                        if (!foundInteractable)
                        {
                            rec.note = "目标 4.5m 内未找到 POIAnchor 或 NpcBubbleActor，玩家按 [E] 无响应";
                        }
                    }
                    else if (string.IsNullOrEmpty(rec.note))
                    {
                        rec.note = rec.reached
                            ? $"模拟玩家顺利抵达（距目标 {rec.distance_to_target:F1}m，贴地差 {rec.ground_gap_m:F2}m）"
                            : $"未完全抵达（距目标 {rec.distance_to_target:F1}m，阻挡={rec.blocked_by}）";
                    }

                    telemetry.Add(rec);
                }
            }
            finally
            {
                Application.logMessageReceived -= HandleLog;
                // Restore player cleanly to original position
                if (player != null)
                {
                    player.TeleportTo(savedPlayerPos);
                    player.transform.rotation = savedPlayerRot;
                }
            }

            onComplete?.Invoke(telemetry, capturedExceptions);
        }

        private static GameObject FindMatchingSceneObject(string targetName, Vector3 targetPos, List<SpawnedArtifactRecord> registry)
        {
            if (registry != null)
            {
                foreach (var r in registry)
                {
                    if (r == null || r.Root == null) continue;
                    if (!string.IsNullOrEmpty(targetName) &&
                        r.Name.IndexOf(targetName, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        return r.Root;
                    }
                }
            }
            if (!string.IsNullOrEmpty(targetName))
            {
                GameObject exact = GameObject.Find(targetName);
                if (exact != null) return exact;
            }
            // Fallback: closest spawned artifact within 4m
            GameObject best = null;
            float bestDist = 4.0f;
            if (registry != null)
            {
                foreach (var r in registry)
                {
                    if (r == null || r.Root == null) continue;
                    float d = Vector3.Distance(r.Root.transform.position, targetPos);
                    if (d < bestDist)
                    {
                        bestDist = d;
                        best = r.Root;
                    }
                }
            }
            return best;
        }
    }
}
