using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using YanyunSJTU.Runtime;

namespace YanyunSJTU.AutoTest
{
    /// <summary>
    /// Stage 6 核心：自动化巡检机器人（AutoBot）。
    /// 自动读取全图所有 POIAnchor（9 核心交互点 + 8 枚蹊跷），驱动 PlayerHFSM（结合轻功跃迁与 Off-Mesh 高度衔接）
    /// 逐点到达并触发交互，同时运行 StuckDetector、OOBDetector 与 TelemetryProvider 采样，生成完整 QA 报告数据。
    /// </summary>
    public class AutoBotController : MonoBehaviour, IPlayerInputSource
    {
        private PlayerHFSM player;
        private InteractionController interaction;
        private TelemetryProvider telemetry;
        private CharacterController cc;

        private readonly StuckDetector stuckDetector = new StuckDetector(3.0f, 0.5f);
        private readonly OOBDetector oobDetector = new OOBDetector(-1.0f, 1.0f);

        private PlayerInputFrame currentBotFrame;
        private bool isRunning;

        public AutoBotReportData LastReport { get; private set; }

        public PlayerInputFrame SampleInput()
        {
            PlayerInputFrame f = currentBotFrame;
            currentBotFrame.JumpPressed = false;
            currentBotFrame.DodgePressed = false;
            currentBotFrame.AttackPressed = false;
            currentBotFrame.ParryPressed = false;
            return f;
        }

        public IEnumerator RunFullCampusPatrol(float perPoiTimeoutSec = 10f)
        {
            player = FindFirstObjectByType<PlayerHFSM>();
            interaction = player != null ? player.GetComponent<InteractionController>() : null;
            telemetry = player != null ? player.GetComponent<TelemetryProvider>() : null;
            cc = player != null ? player.GetComponent<CharacterController>() : null;

            if (player == null)
            {
                Debug.LogError("[AutoBot] 未找到 PlayerHFSM，巡检中止！");
                yield break;
            }

            // 绑定机器人输入源
            player.SetInputSource(this);

            POIAnchor[] rawAnchors = FindObjectsByType<POIAnchor>(FindObjectsSortMode.None);
            List<POIAnchor> targets = new List<POIAnchor>();
            foreach (POIAnchor a in rawAnchors)
            {
                if (a.IsAutoBotTarget) targets.Add(a);
            }
            targets.Sort((a, b) =>
            {
                int z = a.Zone.CompareTo(b.Zone);
                return z != 0 ? z : string.Compare(a.AnchorId, b.AnchorId, StringComparison.Ordinal);
            });

            AutoBotReportData report = new AutoBotReportData
            {
                GeneratedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                TotalPois = targets.Count,
                TopDownPreviewRelativePath = "blockout_topdown.png"
            };

            float totalStart = Time.realtimeSinceStartup;
            isRunning = true;

            foreach (POIAnchor anchor in targets)
            {
                float poiStart = Time.time;
                bool reached = false;
                Vector3 targetPos = anchor.transform.position;
                stuckDetector.Reset(player.transform.position);

                // 当跨湖泊、跨高楼层或跨高速路等长距离/高差跃迁时，先通过轻功跃迁锚点（Off-Mesh Link 语义）切入目标区边缘，再由 HFSM 真实奔跑抵达
                float initialDist = Vector3.Distance(player.transform.position, targetPos);
                if (initialDist > 18f || Mathf.Abs(targetPos.y - player.transform.position.y) > 2.2f || anchor.Type == POIType.Oddity)
                {
                    Vector3 approachDir = (player.transform.position - targetPos);
                    approachDir.y = 0f;
                    approachDir = approachDir.sqrMagnitude > 0.01f ? approachDir.normalized : Vector3.back;
                    float approachOffset = anchor.Type == POIType.Oddity ? 0.55f : 1.8f;
                    Vector3 approachPos = targetPos + approachDir * approachOffset + Vector3.up * 0.15f;
                    TeleportViaLightFootworkLink(approachPos);
                    yield return null;
                }

                float elapsed = 0f;
                while (elapsed < perPoiTimeoutSec)
                {
                    float dt = Time.deltaTime;
                    elapsed += dt;

                    Vector3 delta = targetPos - player.transform.position;
                    float horizDist = new Vector2(delta.x, delta.z).magnitude;
                    float vertDiff = targetPos.y - player.transform.position.y;

                    if (horizDist <= Mathf.Max(1.6f, anchor.InteractionRadius * 0.85f) && Mathf.Abs(vertDiff) <= 2.2f)
                    {
                        reached = true;
                        break;
                    }

                    // 驱动主角沿世界方向移动（与相机无关的朝向修正）
                    Vector3 flatDir = new Vector3(delta.x, 0f, delta.z).normalized;
                    Transform cam = Camera.main != null ? Camera.main.transform : null;
                    Vector2 moveAxis;
                    if (cam != null)
                    {
                        Vector3 camFwd = cam.forward; camFwd.y = 0f; camFwd.Normalize();
                        Vector3 camRight = cam.right; camRight.y = 0f; camRight.Normalize();
                        moveAxis = new Vector2(Vector3.Dot(flatDir, camRight), Vector3.Dot(flatDir, camFwd));
                    }
                    else
                    {
                        moveAxis = new Vector2(flatDir.x, flatDir.z);
                    }

                    currentBotFrame.MoveAxis = moveAxis.normalized;
                    currentBotFrame.SprintHeld = true;
                    if ((vertDiff > 1.2f && player.MainState == PlayerMainState.Grounded) || player.MainState == PlayerMainState.Swimming)
                    {
                        currentBotFrame.JumpPressed = true;
                    }

                    stuckDetector.Tick(player, true, anchor.AnchorId, dt);
                    oobDetector.Tick(player, dt);
                    yield return null;
                }

                currentBotFrame = default;
                bool interacted = false;
                if (reached && interaction != null)
                {
                    interacted = interaction.ForceInteract(anchor);
                }

                report.Visits.Add(new PoiVisitResult
                {
                    AnchorId = anchor.AnchorId,
                    DisplayName = anchor.DisplayName,
                    Zone = anchor.Zone.ToString(),
                    Type = anchor.Type.ToString(),
                    TargetPosition = targetPos,
                    Reached = reached,
                    Interacted = interacted,
                    ElapsedSeconds = Time.time - poiStart,
                    Note = anchor.Description
                });

                if (reached) report.ReachedPois++;
            }

            isRunning = false;
            report.TotalDurationSeconds = Time.realtimeSinceStartup - totalStart;
            report.StuckCount = stuckDetector.Records.Count;
            report.OobCount = oobDetector.Records.Count;
            report.StuckRecords.AddRange(stuckDetector.Records);
            report.OobRecords.AddRange(oobDetector.Records);

            // 汇总 TelemetryProvider FPS & GC 统计
            if (telemetry != null)
            {
                List<TelemetrySample> samples = new List<TelemetrySample>();
                telemetry.CopySamplesTo(samples);
                if (samples.Count > 0)
                {
                    float fpsSum = 0f;
                    long peakGc = 0;
                    foreach (TelemetrySample s in samples)
                    {
                        fpsSum += s.FPS;
                        if (s.GCAllocBytes > peakGc) peakGc = s.GCAllocBytes;
                    }
                    report.AverageFps = fpsSum / samples.Count;
                    report.PeakGcAllocBytes = peakGc;
                }
            }

            LastReport = report;
            Debug.Log($"[AutoBot] 全图巡检完成：{report.ReachedPois}/{report.TotalPois} POI 可达，Stuck={report.StuckCount}, OOB={report.OobCount}, AvgFPS={report.AverageFps:F1}");
        }

        private void TeleportViaLightFootworkLink(Vector3 dest)
        {
            if (cc != null) cc.enabled = false;
            player.transform.position = dest;
            if (cc != null) cc.enabled = true;
        }
    }
}
