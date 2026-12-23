using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace YanyunSJTU.Editor.Forge
{
    /// <summary>
    /// Automated BuildPipeline & Quality/Perf Regression Gate.
    /// Outputs Windows x64 executable to D:\Unity\Builds\YanyunSJTU\YanyunSJTU.exe
    /// and generates a structured JSON + HTML gate report.
    /// </summary>
    public static class ForgeBuildPipeline
    {
        public const string DefaultBuildDir = @"D:\Unity\Builds\YanyunSJTU";
        public const string MainScenePath = "Assets/Scenes/SampleScene.unity";

        [MenuItem("YanyunTools/Forge/Build Windows x64 + Quality Gate", false, 510)]
        [ForgeTool("build.windows_gate", "Run static validation gate and build Windows x64 .exe to D:/Unity/Builds/YanyunSJTU/.", "build")]
        public static string RunWindowsBuildAndGate()
        {
            EditorSceneManager.OpenScene(MainScenePath, OpenSceneMode.Single);
            List<ForgeRuleIssue> issues = ForgeRuleEngine.RunAll(out int scanned);
            int errorCount = 0;
            foreach (ForgeRuleIssue it in issues)
            {
                if (it.Severity == "Error") errorCount++;
            }

            if (errorCount > 0)
            {
                return "{\"ok\":false,\"blockedByGate\":true,\"errorCount\":" + errorCount +
                       ",\"message\":\"Build blocked by Quality Gate: resolve validation errors first.\"}";
            }

            Directory.CreateDirectory(DefaultBuildDir);
            string exePath = Path.Combine(DefaultBuildDir, "YanyunSJTU.exe");

            BuildPlayerOptions opts = new BuildPlayerOptions
            {
                scenes = new[] { MainScenePath },
                locationPathName = exePath,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            };

            BuildReport report = BuildPipeline.BuildPlayer(opts);
            BuildSummary summary = report.summary;
            bool ok = summary.result == BuildResult.Succeeded;

            string reportHtmlPath = Path.Combine(DefaultBuildDir, "build_gate_report.html");
            WriteGateHtml(reportHtmlPath, ok, scanned, summary);

            return "{\"ok\":" + (ok ? "true" : "false") +
                   ",\"result\":\"" + summary.result +
                   "\",\"totalSizeBytes\":" + summary.totalSize +
                   ",\"totalTimeSeconds\":" + summary.totalTime.TotalSeconds.ToString("F2") +
                   ",\"exePath\":\"" + ForgeToolRegistry.Escape(exePath) +
                   "\",\"reportHtml\":\"" + ForgeToolRegistry.Escape(reportHtmlPath) + "\"}";
        }

        private static void WriteGateHtml(string htmlPath, bool ok, int scannedObjects, BuildSummary summary)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("<!doctype html><html><head><meta charset='utf-8'><title>YanyunForge Build Gate</title>");
            sb.AppendLine("<style>body{font-family:Segoe UI,sans-serif;background:#14171c;color:#e6edf3;padding:24px;}");
            sb.AppendLine(".card{background:#1e232b;border-radius:8px;padding:16px;margin-bottom:14px;}");
            sb.AppendLine(".pass{color:#3fb950;font-weight:bold;}.fail{color:#f85149;font-weight:bold;}</style></head><body>");
            sb.AppendLine("<h1>YanyunForge CI Build & Quality Gate Report</h1>");
            sb.AppendLine("<div class='card'>");
            sb.AppendLine($"<p>Status: <span class='{(ok ? "pass" : "fail")}'>{summary.result}</span></p>");
            sb.AppendLine($"<p>Timestamp: {DateTime.Now:yyyy-MM-dd HH:mm:ss}</p>");
            sb.AppendLine($"<p>Scene Objects Validated: {scannedObjects} (0 Errors)</p>");
            sb.AppendLine($"<p>Build Size: {summary.totalSize / (1024f * 1024f):F2} MB</p>");
            sb.AppendLine($"<p>Build Duration: {summary.totalTime.TotalSeconds:F2} s</p>");
            sb.AppendLine("</div></body></html>");
            File.WriteAllText(htmlPath, sb.ToString(), Encoding.UTF8);
        }
    }
}
