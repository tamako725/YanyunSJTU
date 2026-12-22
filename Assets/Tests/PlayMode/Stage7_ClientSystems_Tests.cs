using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using YanyunSJTU.Runtime;

namespace YanyunSJTU.Tests
{
    /// <summary>
    /// Stage 7（v6.0 米哈游客户端开发 JD 核心能力专项 PlayMode 自动化测试）：
    ///   - T01: 通用 ObjectPool&lt;T&gt; 预热、复用命中率与容量上限验证
    ///   - T02: CombatActor 静态零扫描注册表 + SkillConfig 三段连招 + HitStop 反馈验证
    ///   - T03: SaveSystem 本地 JSON 存档/读档完整闭环验证
    ///   - T04: AssetManager 异步加载 + 缓存命中 + 引用计数归零释放验证
    ///   - T05: AudioManager 程序化古风 WAV 加载 + ComponentPool&lt;AudioSource&gt; 音效池复用验证
    ///   - T06: UIManager 三层动静分离 UGUI Canvas + 栈式弹窗 Push/Pop + 场景真实 Profiler 快照导出
    /// </summary>
    public class Stage7_ClientSystems_Tests
    {
        [Serializable]
        private class PerfSnapshot
        {
            public string generatedAtUtc;
            public float avgFps;
            public long lastGcAllocBytes;
            public long drawCalls;
            public long batches;
            public long setPassCalls;
            public long triangles;
            public float allocatedMemMB;
            public float reservedMemMB;
            public int registeredCombatActors;
            public int audioPoolReuseHits;
            public int vfxPoolReuseHits;
        }

        private class DummyItem { public int Value; }

        [Test]
        public void T01_ObjectPool_ZeroAllocReuseAndStats()
        {
            var pool = new ObjectPool<DummyItem>(
                createFunc: () => new DummyItem(),
                onGet: d => d.Value = 1,
                onRelease: d => d.Value = 0,
                initialCapacity: 4,
                maxCapacity: 8);

            pool.Prewarm(4);
            Assert.AreEqual(4, pool.CountInactive);
            Assert.AreEqual(4, pool.TotalCreated);

            DummyItem a = pool.Get();
            DummyItem b = pool.Get();
            Assert.AreEqual(1, a.Value);
            Assert.AreEqual(2, pool.CountActive);
            Assert.AreEqual(2, pool.TotalReuseHits);

            pool.Release(a);
            pool.Release(b);
            Assert.AreEqual(0, a.Value);
            Assert.AreEqual(4, pool.CountInactive);
            Assert.Greater(pool.ReuseHitRate, 0.3f);
        }

        [UnityTest]
        public IEnumerator T02_CombatActor_ZeroScanRegistry_SkillCombo_And_HitStop()
        {
            yield return SceneManager.LoadSceneAsync("SampleScene", LoadSceneMode.Single);
            yield return null;

            PlayerHFSM player = UnityEngine.Object.FindFirstObjectByType<PlayerHFSM>();
            Assert.IsNotNull(player);
            CombatActor pCombat = player.GetComponent<CombatActor>();
            Assert.IsNotNull(pCombat);
            Assert.GreaterOrEqual(CombatActor.RegisteredActors.Count, 4, "静态战斗注册表应自动注册玩家与所有敌对单位");

            GameObject dummyGo = new GameObject("Test_Target_Dummy");
            dummyGo.transform.position = player.transform.position + player.transform.forward * 2.0f;
            CombatActor dummy = dummyGo.AddComponent<CombatActor>();
            dummy.Configure("Test_Dummy", false, 150f);

            int hits1 = pCombat.PerformPlayerMeleeSweep();
            int hits2 = pCombat.PerformPlayerMeleeSweep();
            Assert.AreEqual(1, hits1, "第一段轻击应通过零扫描注册表命中前方目标");
            Assert.AreEqual(1, hits2, "第二段轻击应命中并推进连招");
            Assert.Less(dummy.CurrentHp, 100f, "两段 SkillConfig 连招累计伤害应超过 50");
            Assert.GreaterOrEqual(pCombat.HitStopTriggerCount, 2, "命中后应触发 HitStop 打击顿帧");

            UnityEngine.Object.Destroy(dummyGo);
        }

        [UnityTest]
        public IEnumerator T03_SaveSystem_RoundTripJsonPersistence()
        {
            yield return SceneManager.LoadSceneAsync("SampleScene", LoadSceneMode.Single);
            yield return null;

            SaveSystem save = SaveSystem.Instance;
            QuestSystem quests = QuestSystem.Instance;
            Assert.IsNotNull(save, "场景中必须挂载 SaveSystem");
            Assert.IsNotNull(quests, "场景中必须挂载 QuestSystem");

            string tempPath = Path.Combine(Path.GetTempPath(), $"yanyun_test_save_{Guid.NewGuid():N}.json");
            save.SetSavePathOverride(tempPath);

            try
            {
                EventBus.Publish(new POIInteractedEvent { PoiId = "Boundary_Nanyang", DisplayName = "界碑", Type = POIType.BoundaryStele });
                EventBus.Publish(new POIInteractedEvent { PoiId = "Oddity_01", DisplayName = "蹊跷一", Type = POIType.Oddity });
                yield return null;

                Assert.IsTrue(save.SaveGame(), "SaveGame 应成功写入 JSON");
                Assert.IsTrue(File.Exists(tempPath), "存档文件应真实存在");

                // 重新加载场景清空内存状态，再验证 LoadGame 还原
                yield return SceneManager.LoadSceneAsync("SampleScene", LoadSceneMode.Single);
                yield return null;

                SaveSystem save2 = SaveSystem.Instance;
                QuestSystem quests2 = QuestSystem.Instance;
                save2.SetSavePathOverride(tempPath);
                Assert.IsFalse(quests2.IsQuestCompleted("Q_Main_01"), "重载场景后任务应为初始未完成态");

                Assert.IsTrue(save2.LoadGame(), "LoadGame 应成功读取存档");
                Assert.IsTrue(quests2.IsQuestCompleted("Q_Main_01"), "读档后 Q_Main_01 应恢复为已完成");
                Assert.AreEqual(1, quests2.OddityCount, "读档后蹊跷数量应恢复为 1");
            }
            finally
            {
                if (File.Exists(tempPath)) File.Delete(tempPath);
            }
        }

        [UnityTest]
        public IEnumerator T04_AssetManager_AsyncLoadAndRefCount()
        {
            yield return SceneManager.LoadSceneAsync("SampleScene", LoadSceneMode.Single);
            yield return null;

            AssetManager am = AssetManager.EnsureInstance();
            TextAsset loaded = null;
            bool done = false;
            am.LoadAsync<TextAsset>("QuestConfig", asset =>
            {
                loaded = asset;
                done = true;
            });

            float t = 0f;
            while (!done && t < 3f)
            {
                t += Time.unscaledDeltaTime;
                yield return null;
            }

            Assert.IsTrue(done, "异步资源加载应在 3 秒内完成");
            Assert.IsNotNull(loaded, "QuestConfig 应通过 AssetManager 异步加载成功");
            int refsBefore = am.GetRefCount("QuestConfig");
            Assert.GreaterOrEqual(refsBefore, 1);

            am.Release("QuestConfig");
            Assert.AreEqual(refsBefore - 1, am.GetRefCount("QuestConfig"), "Release 应准确递减引用计数");
        }

        [UnityTest]
        public IEnumerator T05_AudioManager_PooledSfxAndBgm()
        {
            yield return SceneManager.LoadSceneAsync("SampleScene", LoadSceneMode.Single);
            yield return null;

            AudioManager audio = AudioManager.Instance;
            Assert.IsNotNull(audio, "场景中必须挂载 AudioManager");

            AudioSource s1 = audio.PlaySfx("Audio/sfx_parry_clang", Vector3.zero, 0.8f, 0.02f, false);
            AudioSource s2 = audio.PlaySfx("Audio/sfx_sword_swing", Vector3.zero, 0.8f, 0.02f, false);
            Assert.IsNotNull(s1, "应成功加载并从音效池播放 sfx_parry_clang.wav");
            Assert.IsNotNull(s2, "应成功加载并从音效池播放 sfx_sword_swing.wav");
            Assert.GreaterOrEqual(audio.PoolReuseHits, 2, "预热音效池应产生 >=2 次零分配复用命中");
        }

        [UnityTest]
        public IEnumerator T06_UIManager_LayeredCanvasAndPopupStack_And_ExportPerfSnapshot()
        {
            yield return SceneManager.LoadSceneAsync("SampleScene", LoadSceneMode.Single);
            for (int i = 0; i < 12; i++) yield return null;

            UIManager ui = UIManager.Instance;
            Assert.IsNotNull(ui, "场景中必须挂载 UIManager");
            Assert.IsNotNull(ui.StaticCanvas, "必须存在静态层 Canvas_HUD_Static");
            Assert.IsNotNull(ui.DynamicCanvas, "必须存在动态层 Canvas_HUD_Dynamic");
            Assert.IsNotNull(ui.PopupCanvas, "必须存在弹窗栈层 Canvas_Popup_Stack");
            Assert.Less(ui.StaticCanvas.sortingOrder, ui.DynamicCanvas.sortingOrder);
            Assert.Less(ui.DynamicCanvas.sortingOrder, ui.PopupCanvas.sortingOrder);

            // 验证栈式弹窗 Push / Pop
            GameObject p1 = new GameObject("TestPanel_A");
            GameObject p2 = new GameObject("TestPanel_B");
            ui.PushPanel("Panel_A", p1);
            ui.PushPanel("Panel_B", p2);
            Assert.AreEqual(2, ui.PopupStackDepth);
            Assert.AreEqual("Panel_B", ui.TopPopupId);
            Assert.IsFalse(p1.activeSelf, "入栈新面板时下层面板应自动隐藏");
            Assert.IsTrue(p2.activeSelf);

            Assert.IsTrue(ui.PopPanel());
            Assert.AreEqual(1, ui.PopupStackDepth);
            Assert.AreEqual("Panel_A", ui.TopPopupId);
            Assert.IsTrue(p1.activeSelf, "退栈后下层面板应自动恢复显示");
            Assert.IsTrue(ui.PopPanel());
            Assert.AreEqual(0, ui.PopupStackDepth);

            // 采集真实 TelemetryProvider 性能指标并导出 JSON
            TelemetryProvider telemetry = UnityEngine.Object.FindFirstObjectByType<TelemetryProvider>();
            Assert.IsNotNull(telemetry);
            telemetry.CaptureSample();
            TelemetrySample s = telemetry.LatestSample;

            var snap = new PerfSnapshot
            {
                generatedAtUtc = DateTime.UtcNow.ToString("o"),
                avgFps = s.FPS,
                lastGcAllocBytes = s.GCAllocBytes,
                drawCalls = s.DrawCalls,
                batches = s.Batches,
                setPassCalls = s.SetPassCalls,
                triangles = s.Triangles,
                allocatedMemMB = s.TotalAllocatedMemMB,
                reservedMemMB = s.TotalReservedMemMB,
                registeredCombatActors = CombatActor.RegisteredActors.Count,
                audioPoolReuseHits = AudioManager.Instance != null ? AudioManager.Instance.PoolReuseHits : 0,
                vfxPoolReuseHits = CombatVfxPool.Instance != null ? CombatVfxPool.Instance.PoolReuseHits : 0
            };

            string outDir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "TempPreview");
            Directory.CreateDirectory(outDir);
            File.WriteAllText(Path.Combine(outDir, "v6_perf_metrics.json"), JsonUtility.ToJson(snap, true));
        }
    }
}
