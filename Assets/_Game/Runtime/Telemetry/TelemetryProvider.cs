using System;
using System.Collections.Generic;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.InputSystem;

namespace YanyunSJTU.Runtime
{
    /// <summary>
    /// 零 GC 遥测采样数据结构（同时服务实时 Profiler 观测、性能报告导出与 CI 自动化验证）。
    /// </summary>
    [Serializable]
    public struct TelemetrySample
    {
        public float Timestamp;
        public Vector3 Position;
        public Vector3 Velocity;
        public string CurrentState;
        public string GroundLayer;
        public float FPS;
        public long GCAllocBytes;
        public long DrawCalls;
        public long SetPassCalls;
        public long Batches;
        public long Triangles;
        public float TotalAllocatedMemMB;
        public float TotalReservedMemMB;
    }

    /// <summary>
    /// 客户端全维度实时性能与遥测探针（F3 开关）：
    ///   - 采集 FPS / Frame GC Alloc / Draw Calls / SetPass Calls / Batches / Triangles / 内存占用
    ///   - 零 GC 环形缓冲记录，支持导出量化性能快照供简历与 QA 报告使用
    /// </summary>
    public class TelemetryProvider : MonoBehaviour
    {
        [SerializeField] private PlayerHFSM targetPlayer;
        [SerializeField, Range(1f, 60f)] private float sampleRateHz = 10f;
        [SerializeField] private int ringBufferCapacity = 3000;
        [SerializeField] private bool showDebugHud = false;

        private TelemetrySample[] buffer;
        private int writeIndex;
        private int sampleCount;
        private float sampleAccumulator;
        private float smoothedFps = 60f;

        private ProfilerRecorder gcAllocRecorder;
        private ProfilerRecorder drawCallsRecorder;
        private ProfilerRecorder setPassRecorder;
        private ProfilerRecorder batchesRecorder;
        private ProfilerRecorder trianglesRecorder;
        private ProfilerRecorder totalAllocatedMemRecorder;
        private ProfilerRecorder totalReservedMemRecorder;

        public TelemetrySample LatestSample { get; private set; }
        public int SampleCount => sampleCount;

        public void Configure(PlayerHFSM player)
        {
            targetPlayer = player;
        }

        private void Awake()
        {
            buffer = new TelemetrySample[Mathf.Max(64, ringBufferCapacity)];
            if (targetPlayer == null)
            {
                targetPlayer = GetComponent<PlayerHFSM>();
            }
        }

        private void OnEnable()
        {
            gcAllocRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
            totalAllocatedMemRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "Total Used Memory");
            totalReservedMemRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "Total Reserved Memory");
            drawCallsRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
            setPassRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
            batchesRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Batches Count");
            trianglesRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
        }

        private void OnDisable()
        {
            DisposeRecorder(ref gcAllocRecorder);
            DisposeRecorder(ref totalAllocatedMemRecorder);
            DisposeRecorder(ref totalReservedMemRecorder);
            DisposeRecorder(ref drawCallsRecorder);
            DisposeRecorder(ref setPassRecorder);
            DisposeRecorder(ref batchesRecorder);
            DisposeRecorder(ref trianglesRecorder);
        }

        private static void DisposeRecorder(ref ProfilerRecorder rec)
        {
            if (rec.Valid) rec.Dispose();
        }

        private void Update()
        {
            if (Keyboard.current != null && Keyboard.current.f3Key.wasPressedThisFrame)
            {
                showDebugHud = !showDebugHud;
            }

            float dt = Time.unscaledDeltaTime;
            if (dt > 0.0001f)
            {
                float instantFps = 1f / dt;
                smoothedFps = Mathf.Lerp(smoothedFps, instantFps, 0.1f);
            }

            sampleAccumulator += dt;
            float interval = 1f / Mathf.Max(1f, sampleRateHz);
            if (sampleAccumulator >= interval)
            {
                sampleAccumulator -= interval;
                CaptureSample();
            }
        }

        public void CaptureSample()
        {
            if (targetPlayer == null) return;

            TelemetrySample sample = new TelemetrySample
            {
                Timestamp = Time.time,
                Position = targetPlayer.transform.position,
                Velocity = targetPlayer.Velocity,
                CurrentState = targetPlayer.CurrentStateName,
                GroundLayer = targetPlayer.GroundLayerName,
                FPS = smoothedFps,
                GCAllocBytes = gcAllocRecorder.Valid ? gcAllocRecorder.LastValue : 0L,
                DrawCalls = drawCallsRecorder.Valid ? drawCallsRecorder.LastValue : 0L,
                SetPassCalls = setPassRecorder.Valid ? setPassRecorder.LastValue : 0L,
                Batches = batchesRecorder.Valid ? batchesRecorder.LastValue : 0L,
                Triangles = trianglesRecorder.Valid ? trianglesRecorder.LastValue : 0L,
                TotalAllocatedMemMB = totalAllocatedMemRecorder.Valid ? totalAllocatedMemRecorder.LastValue / (1024f * 1024f) : 0f,
                TotalReservedMemMB = totalReservedMemRecorder.Valid ? totalReservedMemRecorder.LastValue / (1024f * 1024f) : 0f
            };

            LatestSample = sample;
            buffer[writeIndex] = sample;
            writeIndex = (writeIndex + 1) % buffer.Length;
            if (sampleCount < buffer.Length) sampleCount++;
        }

        public void CopySamplesTo(List<TelemetrySample> destination)
        {
            destination.Clear();
            int start = sampleCount < buffer.Length ? 0 : writeIndex;
            for (int i = 0; i < sampleCount; i++)
            {
                destination.Add(buffer[(start + i) % buffer.Length]);
            }
        }

        private void OnGUI()
        {
            if (!showDebugHud || targetPlayer == null) return;

            GUILayout.BeginArea(new Rect(14, 110, 390, 265), GUI.skin.box);
            GUILayout.Label("<b>《燕云交大》客户端实时 Profiler 遥测 (F3 开关)</b>");
            GUILayout.Label($"状态 (HFSM): {LatestSample.CurrentState} | 位置: ({LatestSample.Position.x:F1}, {LatestSample.Position.y:F2}, {LatestSample.Position.z:F1})");
            GUILayout.Label($"速度: {LatestSample.Velocity.magnitude:F1} m/s | 脚下: {LatestSample.GroundLayer} | 体力: {targetPlayer.CurrentStamina:F0}/{targetPlayer.MaxStamina:F0}");
            GUILayout.Label($"FPS: {LatestSample.FPS:F1} | Frame GC: {LatestSample.GCAllocBytes} B | 采样数: {sampleCount}");
            GUILayout.Label($"渲染: DrawCalls={LatestSample.DrawCalls} | Batches={LatestSample.Batches} | SetPass={LatestSample.SetPassCalls}");
            GUILayout.Label($"几何/内存: Tris={LatestSample.Triangles} | Used={LatestSample.TotalAllocatedMemMB:F1}MB / Res={LatestSample.TotalReservedMemMB:F1}MB");
            GUILayout.Label($"对象池: SFX复用={AudioManager.Instance?.PoolReuseHits ?? 0} | VFX复用={CombatVfxPool.Instance?.PoolReuseHits ?? 0} | 注册战斗体={CombatActor.RegisteredActors.Count}");
            GUILayout.Label($"快捷键: F5存档 | F9读档 | F3遥测 | L图鉴 | Tab地图 | ESC光标");
            GUILayout.EndArea();
        }
    }
}
