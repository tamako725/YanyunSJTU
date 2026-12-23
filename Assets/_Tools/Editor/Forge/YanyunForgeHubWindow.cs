using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using YanyunSJTU.Runtime;

namespace YanyunSJTU.Editor.Forge
{
    /// <summary>
    /// Modern Unity 6 UI Toolkit (UIElements) Control Center for YanyunForge Agent Hub.
    /// Tabs:
    ///   1. Agent Hub & JSON-RPC Bridge (Tool Registry + Live Server toggle)
    ///   2. Asset & Scene Auto-Fixer (IForgeValidationRule + Undo-safe one-click repair)
    ///   3. SkillConfig Frame Timeline (Visual Windup / Active / Recovery / HitStop editor)
    ///   4. Fault Benchmark & Build Gate (5-fault injector + Windows x64 BuildPipeline)
    /// </summary>
    public class YanyunForgeHubWindow : EditorWindow
    {
        private VisualElement contentHost;
        private Label statusLabel;
        private int activeTab;

        [MenuItem("YanyunTools/Forge/YanyunForge Agent Hub (UI Toolkit)", false, 500)]
        public static void OpenWindow()
        {
            YanyunForgeHubWindow win = GetWindow<YanyunForgeHubWindow>("YanyunForge Hub");
            win.minSize = new Vector2(780f, 520f);
        }

        private void CreateGUI()
        {
            VisualElement root = rootVisualElement;
            root.style.paddingLeft = 12;
            root.style.paddingRight = 12;
            root.style.paddingTop = 10;
            root.style.paddingBottom = 10;
            root.style.backgroundColor = new Color(0.14f, 0.15f, 0.17f);

            Label header = new Label("YanyunForge Agent Hub — Self-Evolving Client Tooling Center");
            header.style.fontSize = 17;
            header.style.unityFontStyleAndWeight = FontStyle.Bold;
            header.style.color = new Color(0.92f, 0.84f, 0.62f);
            header.style.marginBottom = 8;
            root.Add(header);

            VisualElement tabBar = new VisualElement();
            tabBar.style.flexDirection = FlexDirection.Row;
            tabBar.style.marginBottom = 10;
            tabBar.Add(MakeTabButton("1. Bridge & Tools", 0));
            tabBar.Add(MakeTabButton("2. Auto-Fixer", 1));
            tabBar.Add(MakeTabButton("3. Skill Timeline", 2));
            tabBar.Add(MakeTabButton("4. QA Fault & Build", 3));
            root.Add(tabBar);

            contentHost = new ScrollView();
            contentHost.style.flexGrow = 1;
            contentHost.style.backgroundColor = new Color(0.18f, 0.19f, 0.22f);
            contentHost.style.paddingLeft = 10;
            contentHost.style.paddingRight = 10;
            contentHost.style.paddingTop = 10;
            contentHost.style.paddingBottom = 10;
            root.Add(contentHost);

            statusLabel = new Label("Ready.");
            statusLabel.style.marginTop = 8;
            statusLabel.style.color = new Color(0.65f, 0.85f, 0.72f);
            root.Add(statusLabel);

            RenderTab(0);
        }

        private Button MakeTabButton(string title, int index)
        {
            Button btn = new Button(() => RenderTab(index)) { text = title };
            btn.style.marginRight = 6;
            btn.style.height = 28;
            return btn;
        }

        private void RenderTab(int tabIndex)
        {
            activeTab = tabIndex;
            contentHost.Clear();
            switch (tabIndex)
            {
                case 0: BuildBridgeTab(); break;
                case 1: BuildAutoFixerTab(); break;
                case 2: BuildSkillTimelineTab(); break;
                case 3: BuildFaultAndBuildTab(); break;
            }
        }

        private void BuildBridgeTab()
        {
            VisualElement row = new VisualElement { style = { flexDirection = FlexDirection.Row, marginBottom = 10 } };
            row.Add(new Button(() =>
            {
                ForgeBridgeServer.StartServer();
                statusLabel.text = "Bridge listening on http://127.0.0.1:17890/";
                RenderTab(0);
            }) { text = ForgeBridgeServer.IsRunning ? "Bridge Running (17890)" : "Start Bridge Server" });

            row.Add(new Button(() =>
            {
                ForgeBridgeServer.StopServer();
                statusLabel.text = "Bridge stopped.";
                RenderTab(0);
            }) { text = "Stop Bridge" });
            contentHost.Add(row);

            Label regTitle = new Label("Registered [ForgeTool] Capabilities (Reflection Discovery):");
            regTitle.style.unityFontStyleAndWeight = FontStyle.Bold;
            regTitle.style.marginBottom = 6;
            contentHost.Add(regTitle);

            foreach (var kv in ForgeToolRegistry.GetTools(true))
            {
                VisualElement card = new VisualElement();
                card.style.marginBottom = 4;
                card.style.paddingLeft = 8;
                card.style.paddingTop = 4;
                card.style.paddingBottom = 4;
                card.style.backgroundColor = new Color(0.22f, 0.24f, 0.28f);
                card.Add(new Label($"[{kv.Value.Category}] {kv.Value.Name}  —  {kv.Value.Description}"));
                contentHost.Add(card);
            }
        }

        private void BuildAutoFixerTab()
        {
            VisualElement actions = new VisualElement { style = { flexDirection = FlexDirection.Row, marginBottom = 10 } };
            VisualElement listBox = new VisualElement();

            void RefreshIssues()
            {
                listBox.Clear();
                List<ForgeRuleIssue> issues = ForgeRuleEngine.RunAll(out int scanned);
                statusLabel.text = $"Scanned {scanned} objects -> {issues.Count} issues.";
                if (issues.Count == 0)
                {
                    listBox.Add(new Label("All plugin validation rules passed (0 Errors, 0 Warnings)."));
                    return;
                }
                foreach (ForgeRuleIssue issue in issues)
                {
                    VisualElement row = new VisualElement { style = { flexDirection = FlexDirection.Row, marginBottom = 4 } };
                    Label lbl = new Label($"[{issue.Severity}][{issue.RuleId}] {issue.ObjectPath}: {issue.Message}");
                    lbl.style.flexGrow = 1;
                    row.Add(lbl);
                    if (issue.Target != null)
                    {
                        GameObject t = issue.Target;
                        row.Add(new Button(() =>
                        {
                            Selection.activeGameObject = t;
                            SceneView.FrameLastActiveSceneView();
                        }) { text = "Focus" });
                    }
                    listBox.Add(row);
                }
            }

            actions.Add(new Button(RefreshIssues) { text = "Run Plugin Scan" });
            actions.Add(new Button(() =>
            {
                int fixedCount = ForgeRuleEngine.AutoFixAll(out int remaining);
                statusLabel.text = $"Undo-safe AutoFix repaired {fixedCount} issues ({remaining} remaining).";
                RefreshIssues();
            }) { text = "Undo-Safe Auto-Fix All" });

            contentHost.Add(actions);
            contentHost.Add(listBox);
            RefreshIssues();
        }

        private void BuildSkillTimelineTab()
        {
            SkillConfig cfg = Resources.Load<SkillConfig>("DefaultSkillConfig");
            if (cfg == null)
            {
                string[] guids = AssetDatabase.FindAssets("t:SkillConfig");
                if (guids.Length > 0)
                {
                    cfg = AssetDatabase.LoadAssetAtPath<SkillConfig>(AssetDatabase.GUIDToAssetPath(guids[0]));
                }
            }

            if (cfg == null || cfg.playerLightCombo == null)
            {
                contentHost.Add(new Label("No SkillConfig.asset found in project."));
                return;
            }

            Label title = new Label($"SkillConfig Frame Timeline — {cfg.name} (Windup / ActiveHit / Recovery / HitStop)");
            title.style.unityFontStyleAndWeight = FontStyle.Bold;
            title.style.marginBottom = 8;
            contentHost.Add(title);

            for (int i = 0; i < cfg.playerLightCombo.Length; i++)
            {
                int idx = i;
                SkillFrameData f = cfg.playerLightCombo[idx];
                float total = Mathf.Max(0.01f, f.windupSeconds + f.activeHitSeconds + f.recoverySeconds);

                VisualElement card = new VisualElement();
                card.style.marginBottom = 10;
                card.style.paddingLeft = 8;
                card.style.paddingRight = 8;
                card.style.paddingTop = 6;
                card.style.paddingBottom = 6;
                card.style.backgroundColor = new Color(0.22f, 0.24f, 0.28f);

                card.Add(new Label($"{f.skillId} ({f.displayName})  |  Total: {total * 1000f:F0}ms  |  DMG: {f.damage}  |  HitStop: {f.hitStopSeconds * 1000f:F0}ms"));

                // Visual timeline bar
                VisualElement bar = new VisualElement { style = { flexDirection = FlexDirection.Row, height = 18, marginTop = 4, marginBottom = 6 } };
                bar.Add(MakeBarSeg(f.windupSeconds / total, new Color(0.86f, 0.68f, 0.24f), "Windup"));
                bar.Add(MakeBarSeg(f.activeHitSeconds / total, new Color(0.84f, 0.26f, 0.26f), "Active"));
                bar.Add(MakeBarSeg(f.recoverySeconds / total, new Color(0.28f, 0.56f, 0.78f), "Recovery"));
                card.Add(bar);

                Slider hitStopSlider = new Slider("HitStop (s)", 0.0f, 0.18f) { value = f.hitStopSeconds };
                hitStopSlider.RegisterValueChangedCallback(evt =>
                {
                    Undo.RecordObject(cfg, "Edit Skill HitStop");
                    cfg.playerLightCombo[idx].hitStopSeconds = evt.newValue;
                    EditorUtility.SetDirty(cfg);
                    statusLabel.text = $"Updated {f.skillId} HitStop -> {evt.newValue * 1000f:F0}ms";
                });
                card.Add(hitStopSlider);

                contentHost.Add(card);
            }
        }

        private static VisualElement MakeBarSeg(float ratio, Color color, string tooltip)
        {
            VisualElement seg = new VisualElement { tooltip = tooltip };
            seg.style.flexGrow = Mathf.Max(0.05f, ratio);
            seg.style.backgroundColor = color;
            seg.style.marginRight = 2;
            return seg;
        }

        private void BuildFaultAndBuildTab()
        {
            Label fTitle = new Label("Controlled Fault Injection Benchmark (5 Real Game Bugs):");
            fTitle.style.unityFontStyleAndWeight = FontStyle.Bold;
            fTitle.style.marginBottom = 6;
            contentHost.Add(fTitle);

            VisualElement faultRow = new VisualElement { style = { flexDirection = FlexDirection.Row, marginBottom = 12 } };
            faultRow.Add(new Button(() =>
            {
                string res = ForgeFaultInjector.InjectAllFaults();
                statusLabel.text = "Injected all 5 faults. Switch to Auto-Fixer tab or run QA Agent!";
                Debug.Log("[ForgeFault] " + res);
            }) { text = "Inject All 5 Faults" });

            faultRow.Add(new Button(() =>
            {
                string res = ForgeFaultInjector.ClearAllFaults();
                statusLabel.text = "Cleared all injected faults.";
                Debug.Log("[ForgeFault] " + res);
            }) { text = "Clear All Faults" });
            contentHost.Add(faultRow);

            Label bTitle = new Label("CI BuildPipeline & Perf Regression Gate:");
            bTitle.style.unityFontStyleAndWeight = FontStyle.Bold;
            bTitle.style.marginBottom = 6;
            contentHost.Add(bTitle);

            contentHost.Add(new Button(() =>
            {
                string res = ForgeBuildPipeline.RunWindowsBuildAndGate();
                statusLabel.text = "Build Gate finished. Check Console & D:/Unity/Builds/YanyunSJTU/";
                Debug.Log("[ForgeBuildGate] " + res);
            }) { text = "Run Validation + Windows x64 Build + Perf Gate" });
        }
    }
}
