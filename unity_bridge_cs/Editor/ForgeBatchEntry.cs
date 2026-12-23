using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace YanyunSJTU.Editor.Forge
{
    /// <summary>
    /// Headless -batchmode entrypoints invoked by the Python YanyunForge Agent Hub.
    /// Command-line args:
    ///   -forgeTool <toolName>
    ///   -forgeInput <jsonFilePath>   (optional)
    ///   -forgeOutput <jsonFilePath>
    ///   -forgeSaveScene              (optional: persist scene changes)
    /// </summary>
    public static class ForgeBatchEntry
    {
        private const string MainScenePath = "Assets/Scenes/SampleScene.unity";

        public static void ExecuteToolFromArgs()
        {
            string toolName = GetArg("-forgeTool");
            string inputPath = GetArg("-forgeInput");
            string outputPath = GetArg("-forgeOutput");
            bool saveScene = HasFlag("-forgeSaveScene");

            string resultJson;
            try
            {
                var scene = EditorSceneManager.OpenScene(MainScenePath, OpenSceneMode.Single);

                if (string.Equals(toolName, "tools.list", StringComparison.OrdinalIgnoreCase))
                {
                    resultJson = ForgeToolRegistry.ExportSchemaJson();
                }
                else
                {
                    string payload = string.Empty;
                    if (!string.IsNullOrEmpty(inputPath) && File.Exists(inputPath))
                    {
                        payload = File.ReadAllText(inputPath, Encoding.UTF8);
                    }
                    resultJson = ForgeToolRegistry.Invoke(toolName, payload);
                }

                if (saveScene)
                {
                    EditorSceneManager.MarkSceneDirty(scene);
                    EditorSceneManager.SaveScene(scene);
                }
            }
            catch (Exception ex)
            {
                resultJson = "{\"ok\":false,\"error\":\"" + ForgeToolRegistry.Escape(ex.Message) + "\"}";
            }

            if (!string.IsNullOrEmpty(outputPath))
            {
                string dir = Path.GetDirectoryName(outputPath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(outputPath, resultJson, Encoding.UTF8);
            }

            Debug.Log("[ForgeBatchEntry] Tool=" + toolName + " Output=" + resultJson);
        }

        /// <summary>
        /// End-to-end Fault Injection -> Validate -> AutoFix -> Re-Validate batch cycle
        /// for real Unity verification of the QA Self-Healing pipeline.
        /// </summary>
        public static void RunFaultSelfHealCycleFromArgs()
        {
            string outputPath = GetArg("-forgeOutput");
            EditorSceneManager.OpenScene(MainScenePath, OpenSceneMode.Single);

            string injectedJson = ForgeFaultInjector.InjectAllFaults();
            string beforeValidate = ForgeRuleEngine.ToolValidateScene();
            string autoFixJson = ForgeRuleEngine.ToolAutoFixScene();
            string afterValidate = ForgeRuleEngine.ToolValidateScene();

            string combined = "{\"ok\":true,\"injected\":" + injectedJson +
                              ",\"beforeValidate\":" + beforeValidate +
                              ",\"autoFix\":" + autoFixJson +
                              ",\"afterValidate\":" + afterValidate + "}";

            if (!string.IsNullOrEmpty(outputPath))
            {
                string dir = Path.GetDirectoryName(outputPath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(outputPath, combined, Encoding.UTF8);
            }

            Debug.Log("[ForgeBatchEntry] FaultSelfHealCycle completed.");
        }

        /// <summary>
        /// Renders all 5 real 3D camera views (lake, mainlib, plaza, isometric, topdown)
        /// into TempPreview/views/ using Unity's GPU pipeline (run without -nographics).
        /// </summary>
        public static void CaptureAllViewsFromArgs()
        {
            EditorSceneManager.OpenScene(MainScenePath, OpenSceneMode.Single);
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string viewsDir = Path.Combine(projectRoot, "TempPreview", "views");
            Directory.CreateDirectory(viewsDir);

            string[] views = { "lake", "mainlib", "plaza", "isometric", "topdown" };
            foreach (string v in views)
            {
                byte[] jpg = ForgeBridgeServer.RenderViewportJpeg(v, 1280, 720);
                File.WriteAllBytes(Path.Combine(viewsDir, v + ".jpg"), jpg);
                Debug.Log("[ForgeBatchEntry] Captured 3D view: " + v + " (" + jpg.Length + " bytes)");
            }
        }

        private static string GetArg(string name)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
                {
                    return args[i + 1];
                }
            }
            return string.Empty;
        }

        private static bool HasFlag(string name)
        {
            string[] args = Environment.GetCommandLineArgs();
            foreach (string a in args)
            {
                if (string.Equals(a, name, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }
    }
}
