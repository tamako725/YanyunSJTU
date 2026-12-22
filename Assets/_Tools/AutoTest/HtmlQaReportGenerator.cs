using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using YanyunSJTU.Runtime;

namespace YanyunSJTU.AutoTest
{
    [Serializable]
    public struct PoiVisitResult
    {
        public string AnchorId;
        public string DisplayName;
        public string Zone;
        public string Type;
        public Vector3 TargetPosition;
        public bool Reached;
        public bool Interacted;
        public float ElapsedSeconds;
        public string Note;
    }

    public class AutoBotReportData
    {
        public string GeneratedAt;
        public float TotalDurationSeconds;
        public int TotalPois;
        public int ReachedPois;
        public int StuckCount;
        public int OobCount;
        public float AverageFps;
        public long PeakGcAllocBytes;
        public string TopDownPreviewRelativePath;
        public readonly List<PoiVisitResult> Visits = new List<PoiVisitResult>();
        public readonly List<StuckRecord> StuckRecords = new List<StuckRecord>();
        public readonly List<OobRecord> OobRecords = new List<OobRecord>();
    }

    /// <summary>
    /// Stage 6：自动化 CI HTML 质检报告生成器。
    /// 输出包含通过率、17 个 POI 可达性明细、卡死/越界统计、FPS/GC 遥测与俯视白模图的独立 HTML 报告。
    /// </summary>
    public static class HtmlQaReportGenerator
    {
        public static string WriteHtmlReport(AutoBotReportData data, string outputHtmlPath)
        {
            string dir = Path.GetDirectoryName(outputHtmlPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);

            float passRate = data.TotalPois > 0 ? (100f * data.ReachedPois / data.TotalPois) : 0f;
            bool allPass = data.ReachedPois == data.TotalPois && data.StuckCount == 0 && data.OobCount == 0;

            StringBuilder sb = new StringBuilder(8192);
            sb.AppendLine("<!DOCTYPE html><html lang='zh-CN'><head><meta charset='UTF-8'>");
            sb.AppendLine("<title>《燕云交大》自动化全图巡检 QA 报告</title>");
            sb.AppendLine("<style>");
            sb.AppendLine("body{font-family:'Segoe UI','Microsoft YaHei',sans-serif;background:#0f172a;color:#e2e8f0;margin:0;padding:24px;}");
            sb.AppendLine(".container{max-width:1180px;margin:0 auto;}");
            sb.AppendLine("h1{color:#f8fafc;margin-bottom:6px;} .sub{color:#94a3b8;margin-bottom:20px;}");
            sb.AppendLine(".cards{display:grid;grid-template-columns:repeat(5,1fr);gap:14px;margin-bottom:24px;}");
            sb.AppendLine(".card{background:#1e293b;border:1px solid #334155;border-radius:10px;padding:16px;}");
            sb.AppendLine(".card .k{font-size:12px;color:#94a3b8;text-transform:uppercase;} .card .v{font-size:26px;font-weight:700;margin-top:6px;}");
            sb.AppendLine(".ok{color:#34d399;} .warn{color:#fbbf24;} .err{color:#f87171;}");
            sb.AppendLine("table{width:100%;border-collapse:collapse;background:#1e293b;border-radius:10px;overflow:hidden;margin-bottom:24px;}");
            sb.AppendLine("th,td{padding:10px 12px;border-bottom:1px solid #334155;text-align:left;font-size:13px;}");
            sb.AppendLine("th{background:#0f172a;color:#cbd5e1;} tr:hover{background:#273449;}");
            sb.AppendLine(".badge{padding:3px 8px;border-radius:999px;font-size:11px;font-weight:600;}");
            sb.AppendLine(".b-pass{background:#065f46;color:#a7f3d0;} .b-fail{background:#7f1d1d;color:#fecaca;}");
            sb.AppendLine("img.preview{max-width:100%;border-radius:10px;border:1px solid #334155;margin-top:8px;}");
            sb.AppendLine("</style></head><body><div class='container'>");

            sb.AppendLine($"<h1>《燕云交大》DLC 自动化巡检 QA 报告</h1>");
            sb.AppendLine($"<div class='sub'>生成时间：{data.GeneratedAt} | 总耗时：{data.TotalDurationSeconds:F2}s | 状态：<span class='{(allPass ? "ok" : "warn")}'>{(allPass ? "ALL PASSED" : "ATTENTION REQUIRED")}</span></div>");

            sb.AppendLine("<div class='cards'>");
            sb.AppendLine($"<div class='card'><div class='k'>POI 到达率</div><div class='v ok'>{data.ReachedPois}/{data.TotalPois} ({passRate:F1}%)</div></div>");
            sb.AppendLine($"<div class='card'><div class='k'>卡死次数 (Stuck)</div><div class='v {(data.StuckCount == 0 ? "ok" : "err")}'>{data.StuckCount}</div></div>");
            sb.AppendLine($"<div class='card'><div class='k'>越界次数 (OOB)</div><div class='v {(data.OobCount == 0 ? "ok" : "err")}'>{data.OobCount}</div></div>");
            sb.AppendLine($"<div class='card'><div class='k'>平均帧率 (FPS)</div><div class='v ok'>{data.AverageFps:F1}</div></div>");
            sb.AppendLine($"<div class='card'><div class='k'>峰值单帧 GC</div><div class='v warn'>{data.PeakGcAllocBytes} B</div></div>");
            sb.AppendLine("</div>");

            sb.AppendLine("<h2>全图 POI 与 8 枚「蹊跷」巡检明细</h2>");
            sb.AppendLine("<table><thead><tr><th>#</th><th>Anchor ID</th><th>名称</th><th>区域</th><th>类型</th><th>坐标</th><th>耗时(s)</th><th>状态</th></tr></thead><tbody>");
            for (int i = 0; i < data.Visits.Count; i++)
            {
                PoiVisitResult v = data.Visits[i];
                string badge = v.Reached ? "<span class='badge b-pass'>PASS</span>" : "<span class='badge b-fail'>FAIL</span>";
                sb.AppendLine($"<tr><td>{i + 1}</td><td>{v.AnchorId}</td><td>{v.DisplayName}</td><td>{v.Zone}</td><td>{v.Type}</td><td>({v.TargetPosition.x:F1}, {v.TargetPosition.y:F1}, {v.TargetPosition.z:F1})</td><td>{v.ElapsedSeconds:F2}</td><td>{badge}</td></tr>");
            }
            sb.AppendLine("</tbody></table>");

            if (!string.IsNullOrEmpty(data.TopDownPreviewRelativePath))
            {
                sb.AppendLine("<h2>上海交大闵行校区微缩白模俯视图</h2>");
                sb.AppendLine($"<img class='preview' src='{data.TopDownPreviewRelativePath}' alt='Top-Down Blockout Preview'/>");
            }

            sb.AppendLine("</div></body></html>");
            File.WriteAllText(outputHtmlPath, sb.ToString(), Encoding.UTF8);
            return outputHtmlPath;
        }
    }
}
