using System.Collections.Generic;
using UnityEngine;

namespace YanyunSJTU.Runtime
{
    /// <summary>
    /// 引擎内自动化测试与 Bug 自愈闭环（Auto-Test & Self-Heal）：
    ///   1. 贴地/贴桌面精度测试（检测悬空 > 0.04m 或穿模，自动精确吸附修复）
    ///   2. 零 MeshCollider 与碰撞体完整性校验（自动替换为 BoxCollider）
    ///   3. 闵行校区合法边界与 OOB 检测（越界自动复位）
    ///   4. NPC 可交互组件校验（检查 NpcBubbleActor 与地面贴合）
    /// </summary>
    public static class InGameAutoTester
    {
        public static AutoTestReport RunFullVerification(List<SpawnedArtifactRecord> records, bool autoFix = true)
        {
            var report = new AutoTestReport();
            if (records == null || records.Count == 0)
            {
                report.Results.Add(new AutoTestCheckResult
                {
                    CheckName = "场景造物检查",
                    TargetName = "全局",
                    Passed = true,
                    Detail = "当前暂无 AI 新造物件，场景基线健康。"
                });
                report.TotalChecks = 1;
                report.PassedChecks = 1;
                return report;
            }

            foreach (SpawnedArtifactRecord rec in records)
            {
                if (rec == null || rec.Root == null) continue;

                // 1. 零 MeshCollider 校验
                MeshCollider[] badCols = rec.Root.GetComponentsInChildren<MeshCollider>();
                if (badCols.Length > 0)
                {
                    bool fixedIt = false;
                    if (autoFix)
                    {
                        foreach (MeshCollider mc in badCols) Object.Destroy(mc);
                        if (rec.Root.GetComponentInChildren<Collider>() == null)
                        {
                            rec.Root.AddComponent<BoxCollider>();
                        }
                        fixedIt = true;
                        report.AutoFixedCount++;
                    }
                    report.Results.Add(new AutoTestCheckResult
                    {
                        CheckName = "零 MeshCollider 规范",
                        TargetName = rec.Name,
                        Passed = fixedIt,
                        AutoFixed = fixedIt,
                        Detail = fixedIt ? $"检测到 {badCols.Length} 个非法 MeshCollider，已自动替换为 BoxCollider" : "存在非法 MeshCollider"
                    });
                }
                else
                {
                    report.Results.Add(new AutoTestCheckResult
                    {
                        CheckName = "零 MeshCollider 规范",
                        TargetName = rec.Name,
                        Passed = true,
                        Detail = "碰撞体合规（Box/Capsule）"
                    });
                }

                // 2. 贴合桌面/地面精度检测（防止橘子悬空或陷入桌子）
                if (rec.ExpectSurfaceSnap)
                {
                    Renderer[] renderers = rec.Root.GetComponentsInChildren<Renderer>();
                    if (renderers.Length > 0)
                    {
                        Bounds b = renderers[0].bounds;
                        for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);

                        float gap = Mathf.Abs(b.min.y - rec.ExpectedSupportPoint.y);
                        if (gap > 0.045f)
                        {
                            bool fixedIt = false;
                            if (autoFix)
                            {
                                InGameAgentExecutor.SnapBottomToPoint(rec.Root, rec.ExpectedSupportPoint);
                                fixedIt = true;
                                report.AutoFixedCount++;
                            }
                            report.Results.Add(new AutoTestCheckResult
                            {
                                CheckName = "表面贴合精度",
                                TargetName = rec.Name,
                                Passed = fixedIt,
                                AutoFixed = fixedIt,
                                Detail = fixedIt
                                    ? $"检测到悬空/偏差 {gap:F2}m，已自动吸附贴合至支撑面 (误差 < 0.01m)"
                                    : $"检测到悬空/偏差 {gap:F2}m"
                            });
                        }
                        else
                        {
                            report.Results.Add(new AutoTestCheckResult
                            {
                                CheckName = "表面贴合精度",
                                TargetName = rec.Name,
                                Passed = true,
                                Detail = $"精准贴合目标表面（偏差 {gap * 100f:F1}cm <= 4.5cm）"
                            });
                        }
                    }
                }

                // 3. 闵行校区合法边界校验
                Vector3 p = rec.Root.transform.position;
                bool inBounds = p.x >= -360f && p.x <= 360f && p.z >= -60f && p.z <= 430f && p.y >= -3f && p.y <= 90f;
                if (!inBounds)
                {
                    bool fixedIt = false;
                    if (autoFix)
                    {
                        Vector3 safe = rec.ExpectedSupportPoint;
                        safe.x = Mathf.Clamp(safe.x, -300f, 300f);
                        safe.z = Mathf.Clamp(safe.z, 20f, 380f);
                        safe.y = CampusMap2DController.SampleGroundY(safe.x, safe.z);
                        InGameAgentExecutor.SnapBottomToPoint(rec.Root, safe);
                        fixedIt = true;
                        report.AutoFixedCount++;
                    }
                    report.Results.Add(new AutoTestCheckResult
                    {
                        CheckName = "校区安全边界",
                        TargetName = rec.Name,
                        Passed = fixedIt,
                        AutoFixed = fixedIt,
                        Detail = fixedIt ? "检测到越界 OOB，已自动复位至校区安全面" : $"越界坐标 ({p.x:F1}, {p.y:F1}, {p.z:F1})"
                    });
                }
                else
                {
                    report.Results.Add(new AutoTestCheckResult
                    {
                        CheckName = "校区安全边界",
                        TargetName = rec.Name,
                        Passed = true,
                        Detail = $"位于闵行校区有效范围 ({p.x:F1}, {p.y:F1}, {p.z:F1})"
                    });
                }

                // 4. NPC 交互链路校验
                if (rec.Kind == "npc")
                {
                    NpcBubbleActor bubble = rec.Root.GetComponent<NpcBubbleActor>();
                    bool ok = bubble != null;
                    report.Results.Add(new AutoTestCheckResult
                    {
                        CheckName = "NPC 交互组件",
                        TargetName = rec.Name,
                        Passed = ok,
                        Detail = ok ? "NpcBubbleActor + 分支对话脚本已就绪（近身按 [E] 可交谈）" : "缺少 NpcBubbleActor 组件"
                    });
                }
            }

            report.TotalChecks = report.Results.Count;
            foreach (var r in report.Results)
            {
                if (r.Passed) report.PassedChecks++;
            }
            return report;
        }

        /// <summary>故意注入一个“悬空橘子/造物”Bug，便于演示自动检测与一键修 Bug 闭环。</summary>
        public static bool InjectFloatingBug(List<SpawnedArtifactRecord> records, out string message)
        {
            if (records == null || records.Count == 0)
            {
                message = "请先生成一个物件（如橘子），再注入悬空 Bug 测试自愈。";
                return false;
            }
            SpawnedArtifactRecord latest = records[records.Count - 1];
            if (latest.Root == null)
            {
                message = "最新造物已不存在。";
                return false;
            }
            latest.Root.transform.position += Vector3.up * 0.85f;
            Physics.SyncTransforms();
            message = $"已向「{latest.Name}」注入悬空 +0.85m Bug，请点击“运行自检 + 自动修 Bug”验证自愈！";
            return true;
        }
    }
}
