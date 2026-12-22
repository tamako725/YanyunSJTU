using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using YanyunSJTU.AutoTest;
using YanyunSJTU.Runtime;

namespace YanyunSJTU.Tests.PlayMode
{
    /// <summary>
    /// Stage 6 自动化巡检与 CI 报告测试：
    /// 1. 验证输入流 JSON 录制与确定性回放；
    /// 2. 启动 AutoBot 遍历全图全部 17 个 POIAnchor（含 8 枚蹊跷）；
    /// 3. 生成完整 HTML 质检报告至 TempPreview/YanyunSJTU_QA_Report.html。
    /// </summary>
    public class Stage6_AutoBot_Tests
    {
        private sealed class ConstantForwardInput : IPlayerInputSource
        {
            public PlayerInputFrame SampleInput() => new PlayerInputFrame { MoveAxis = new Vector2(0f, 1f), SprintHeld = true };
        }

        [UnityTest]
        public IEnumerator T01_InputRecordAndReplayJson_ProducesConsistentMotion()
        {
            SceneManager.LoadScene("SampleScene");
            for (int i = 0; i < 8; i++) yield return null;

            PlayerHFSM player = Object.FindFirstObjectByType<PlayerHFSM>();
            Assert.IsNotNull(player);

            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string jsonPath = Path.Combine(projectRoot, "TempPreview", "recorded_input_stream.json");

            // 1. 录制 0.35s 前进输入并导出 JSON
            InputRecorderReplayer recorder = new InputRecorderReplayer(new ConstantForwardInput());
            recorder.StartRecording();
            player.SetInputSource(recorder);
            float recTime = 0f;
            while (recTime < 0.35f)
            {
                recTime += Time.deltaTime;
                yield return null;
            }
            recorder.StopRecording();
            recorder.SaveToJson(jsonPath);

            Assert.IsTrue(File.Exists(jsonPath), "输入录制 JSON 文件未生成！");
            Assert.Greater(recorder.RecordedFrameCount, 5);

            // 2. 从 JSON 回放驱动主角移动
            Vector3 beforeReplay = player.transform.position;
            InputRecorderReplayer replayer = new InputRecorderReplayer();
            replayer.LoadAndStartReplay(jsonPath);
            player.SetInputSource(replayer);
            while (!replayer.ReplayFinished) yield return null;

            float replayDist = Vector3.Distance(beforeReplay, player.transform.position);
            Debug.Log($"[Stage6Test] 输入录制/回放验证通过：录制 {recorder.RecordedFrameCount} 帧，回放位移 {replayDist:F2}m");
            Assert.Greater(replayDist, 0.5f, "JSON 回放未正确驱动角色移动！");
        }

        [UnityTest]
        public IEnumerator T02_AutoBotFullCampusPatrol_AndGenerateHtmlQaReport()
        {
            SceneManager.LoadScene("SampleScene");
            for (int i = 0; i < 8; i++) yield return null;

            GameObject botGo = new GameObject("AutoBot_Runner");
            AutoBotController bot = botGo.AddComponent<AutoBotController>();

            yield return bot.RunFullCampusPatrol(perPoiTimeoutSec: 8f);

            AutoBotReportData report = bot.LastReport;
            Assert.IsNotNull(report, "AutoBot 未产出报告数据！");
            Assert.AreEqual(17, report.TotalPois, "全图应包含 9 核心 POI + 8 枚蹊跷共 17 个目标点！");
            Assert.AreEqual(17, report.ReachedPois, $"AutoBot 应全部到达 17 个 POI，实际到达 {report.ReachedPois}");
            Assert.AreEqual(0, report.StuckCount, "全图巡检不应触发卡死！");
            Assert.AreEqual(0, report.OobCount, "全图巡检不应触发越界！");

            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string htmlPath = Path.Combine(projectRoot, "TempPreview", "YanyunSJTU_QA_Report.html");
            HtmlQaReportGenerator.WriteHtmlReport(report, htmlPath);

            Assert.IsTrue(File.Exists(htmlPath), "HTML 质检报告未成功生成！");
            Debug.Log($"[Stage6Test] 全图 17 POI 巡检 100% 通过！HTML 报告已生成：{htmlPath}");
        }
    }
}
