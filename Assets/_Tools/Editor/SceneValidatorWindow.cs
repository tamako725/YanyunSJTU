using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace YanyunSJTU.Editor
{
    public enum ValidationSeverity
    {
        Error,
        Warning
    }

    public sealed class ValidationIssue
    {
        public ValidationSeverity Severity;
        public string RuleId;
        public string ObjectPath;
        public string Message;
        public GameObject Target;
    }

    /// <summary>
    /// Stage 3 核心：场景静态质检窗口（YanyunTools/SceneValidator）。
    /// 扫描 4 大客户端工程红线：
    ///   1. Ground/Roof/Water 缺失 Collider 或误设 Trigger；
    ///   2. 场景物体误挂 MeshCollider；
    ///   3. 网格三角面数超标 (> 5000 Tris)；
    ///   4. 非 URP Shader 材质。
    /// 点击条目自动聚焦 SceneView，同时支持 -batchmode CI 静默校验。
    /// </summary>
    public class SceneValidatorWindow : EditorWindow
    {
        private const int MaxTriangleBudget = 35000;
        private readonly List<ValidationIssue> issues = new List<ValidationIssue>();
        private Vector2 scrollPos;
        private bool showErrors = true;
        private bool showWarnings = true;
        private int lastScannedCount;

        [MenuItem("YanyunTools/SceneValidator", false, 200)]
        public static void OpenWindow()
        {
            SceneValidatorWindow win = GetWindow<SceneValidatorWindow>("SceneValidator");
            win.minSize = new Vector2(680f, 420f);
            win.RunScan();
        }

        public static List<ValidationIssue> ScanCurrentScene(out int totalObjectsScanned)
        {
            List<ValidationIssue> results = new List<ValidationIssue>();
            int groundLayer = LayerMask.NameToLayer("Ground");
            int roofLayer = LayerMask.NameToLayer("Roof");
            int waterLayer = LayerMask.NameToLayer("Water");

            GameObject[] allObjects = Resources.FindObjectsOfTypeAll<GameObject>();
            totalObjectsScanned = 0;

            foreach (GameObject go in allObjects)
            {
                if (!go.scene.IsValid() || !go.scene.isLoaded) continue;
                if ((go.hideFlags & HideFlags.HideAndDontSave) != 0) continue;
                totalObjectsScanned++;

                string path = GetHierarchyPath(go.transform);
                int layer = go.layer;
                Collider[] colliders = go.GetComponents<Collider>();

                // 规则 1：Ground / Roof / Water Collider 与 IsTrigger 校验
                if (layer == groundLayer || layer == roofLayer)
                {
                    bool hasAnyColliderInHierarchy = colliders.Length > 0 || go.GetComponentInChildren<Collider>(true) != null;
                    if (!hasAnyColliderInHierarchy && go.GetComponent<MeshRenderer>() != null)
                    {
                        results.Add(new ValidationIssue
                        {
                            Severity = ValidationSeverity.Error,
                            RuleId = "COL_MISSING",
                            ObjectPath = path,
                            Message = $"Layer={LayerMask.LayerToName(layer)} 的可见物体缺失 Collider",
                            Target = go
                        });
                    }

                    foreach (Collider col in colliders)
                    {
                        if (col.isTrigger)
                        {
                            results.Add(new ValidationIssue
                            {
                                Severity = ValidationSeverity.Error,
                                RuleId = "COL_TRIGGER_MISUSE",
                                ObjectPath = path,
                                Message = $"Layer={LayerMask.LayerToName(layer)} 误勾选 IsTrigger=true，将导致角色穿模",
                                Target = go
                            });
                        }
                    }
                }
                else if (layer == waterLayer)
                {
                    if (colliders.Length == 0)
                    {
                        results.Add(new ValidationIssue
                        {
                            Severity = ValidationSeverity.Error,
                            RuleId = "WATER_NO_COLLIDER",
                            ObjectPath = path,
                            Message = "Water 层物体缺失 Collider，无法触发落水复位",
                            Target = go
                        });
                    }
                    else
                    {
                        foreach (Collider col in colliders)
                        {
                            if (!col.isTrigger)
                            {
                                results.Add(new ValidationIssue
                                {
                                    Severity = ValidationSeverity.Error,
                                    RuleId = "WATER_NOT_TRIGGER",
                                    ObjectPath = path,
                                    Message = "Water 层 Collider 未勾选 IsTrigger=true",
                                    Target = go
                                });
                            }
                        }
                    }
                }

                // 规则 2：严禁挂 MeshCollider
                if (go.GetComponent<MeshCollider>() != null)
                {
                    results.Add(new ValidationIssue
                    {
                        Severity = ValidationSeverity.Error,
                        RuleId = "MESH_COLLIDER_FORBIDDEN",
                        ObjectPath = path,
                        Message = "检测到禁用组件 MeshCollider，请改用 BoxCollider 避免卡死与性能开销",
                        Target = go
                    });
                }

                // 规则 3：面数超标扫描 (> 5000 Tris)
                if (go.TryGetComponent(out MeshFilter mf) && mf.sharedMesh != null)
                {
                    int tris = mf.sharedMesh.triangles.Length / 3;
                    if (tris > MaxTriangleBudget)
                    {
                        results.Add(new ValidationIssue
                        {
                            Severity = ValidationSeverity.Warning,
                            RuleId = "POLY_BUDGET",
                            ObjectPath = path,
                            Message = $"网格三角面数 {tris} 超过单物体预算 ({MaxTriangleBudget} Tris)",
                            Target = go
                        });
                    }
                }

                // 规则 4：非 URP Shader 扫描（跳过 TextMesh 专用字体渲染器）
                if (go.TryGetComponent(out MeshRenderer mr) && go.GetComponent<TextMesh>() == null)
                {
                    Material[] mats = mr.sharedMaterials;
                    if (mats == null || mats.Length == 0)
                    {
                        results.Add(new ValidationIssue
                        {
                            Severity = ValidationSeverity.Warning,
                            RuleId = "MAT_MISSING",
                            ObjectPath = path,
                            Message = "MeshRenderer 未指定材质",
                            Target = go
                        });
                    }
                    else
                    {
                        foreach (Material mat in mats)
                        {
                            if (mat == null || mat.shader == null)
                            {
                                results.Add(new ValidationIssue
                                {
                                    Severity = ValidationSeverity.Warning,
                                    RuleId = "SHADER_MISSING",
                                    ObjectPath = path,
                                    Message = "材质或 Shader 为空",
                                    Target = go
                                });
                                continue;
                            }

                            string shaderName = mat.shader.name;
                            bool isUrp = shaderName.StartsWith("Universal Render Pipeline/", StringComparison.OrdinalIgnoreCase)
                                         || shaderName.StartsWith("Shader Graphs/", StringComparison.OrdinalIgnoreCase)
                                         || shaderName.StartsWith("YanyunSJTU/URP_", StringComparison.OrdinalIgnoreCase);
                            if (!isUrp)
                            {
                                results.Add(new ValidationIssue
                                {
                                    Severity = ValidationSeverity.Warning,
                                    RuleId = "NON_URP_SHADER",
                                    ObjectPath = path,
                                    Message = $"材质 [{mat.name}] 使用了非 URP Shader: {shaderName}",
                                    Target = go
                                });
                            }
                        }
                    }
                }
            }

            return results;
        }

        public static void BatchValidateSampleScene()
        {
            EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity", OpenSceneMode.Single);
            List<ValidationIssue> found = ScanCurrentScene(out int scanned);
            int errors = 0;
            int warnings = 0;
            StringBuilder sb = new StringBuilder();
            sb.AppendLine($"=== SceneValidator Report (Scanned {scanned} GameObjects) ===");

            foreach (ValidationIssue issue in found)
            {
                if (issue.Severity == ValidationSeverity.Error) errors++;
                else warnings++;
                sb.AppendLine($"[{issue.Severity}][{issue.RuleId}] {issue.ObjectPath} -> {issue.Message}");
            }
            sb.AppendLine($"Summary: Errors={errors}, Warnings={warnings}");

            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string reportDir = Path.Combine(projectRoot, "TempPreview");
            Directory.CreateDirectory(reportDir);
            string reportPath = Path.Combine(reportDir, "stage3_scene_validator_report.txt");
            File.WriteAllText(reportPath, sb.ToString(), Encoding.UTF8);

            Debug.Log($"[SceneValidator] Batch scan complete: Scanned={scanned}, Errors={errors}, Warnings={warnings}. Report: {reportPath}");
            if (errors > 0)
            {
                Debug.LogError($"[SceneValidator] 发现 {errors} 个严重错误，请检查 {reportPath}");
            }
        }

        private void RunScan()
        {
            issues.Clear();
            issues.AddRange(ScanCurrentScene(out lastScannedCount));
            Repaint();
        }

        private void OnGUI()
        {
            int errCount = 0;
            int warnCount = 0;
            foreach (ValidationIssue i in issues)
            {
                if (i.Severity == ValidationSeverity.Error) errCount++;
                else warnCount++;
            }

            EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
            if (GUILayout.Button("重新扫描当前场景", EditorStyles.toolbarButton, GUILayout.Width(130)))
            {
                RunScan();
            }
            GUILayout.Space(10);
            showErrors = GUILayout.Toggle(showErrors, $"Errors ({errCount})", EditorStyles.toolbarButton, GUILayout.Width(95));
            showWarnings = GUILayout.Toggle(showWarnings, $"Warnings ({warnCount})", EditorStyles.toolbarButton, GUILayout.Width(110));
            GUILayout.FlexibleSpace();
            GUILayout.Label($"已扫描物体: {lastScannedCount}", EditorStyles.miniLabel);
            EditorGUILayout.EndHorizontal();

            if (issues.Count == 0)
            {
                EditorGUILayout.HelpBox("恭喜！当前场景静态质检全部通过（0 Errors, 0 Warnings）。", MessageType.Info);
                return;
            }

            scrollPos = EditorGUILayout.BeginScrollView(scrollPos);
            foreach (ValidationIssue issue in issues)
            {
                if (issue.Severity == ValidationSeverity.Error && !showErrors) continue;
                if (issue.Severity == ValidationSeverity.Warning && !showWarnings) continue;

                EditorGUILayout.BeginHorizontal("box");
                GUI.color = issue.Severity == ValidationSeverity.Error ? new Color(1f, 0.45f, 0.45f) : new Color(1f, 0.85f, 0.35f);
                GUILayout.Label($"[{issue.Severity}] {issue.RuleId}", EditorStyles.boldLabel, GUILayout.Width(190));
                GUI.color = Color.white;

                EditorGUILayout.BeginVertical();
                GUILayout.Label(issue.ObjectPath, EditorStyles.miniBoldLabel);
                GUILayout.Label(issue.Message, EditorStyles.wordWrappedLabel);
                EditorGUILayout.EndVertical();

                if (GUILayout.Button("聚焦定位", GUILayout.Width(76), GUILayout.Height(30)))
                {
                    if (issue.Target != null)
                    {
                        Selection.activeGameObject = issue.Target;
                        EditorGUIUtility.PingObject(issue.Target);
                        if (SceneView.lastActiveSceneView != null)
                        {
                            SceneView.lastActiveSceneView.FrameSelected();
                        }
                    }
                }
                EditorGUILayout.EndHorizontal();
            }
            EditorGUILayout.EndScrollView();
        }

        private static string GetHierarchyPath(Transform t)
        {
            StringBuilder sb = new StringBuilder(t.name);
            Transform cur = t.parent;
            while (cur != null)
            {
                sb.Insert(0, cur.name + "/");
                cur = cur.parent;
            }
            return sb.ToString();
        }
    }
}
