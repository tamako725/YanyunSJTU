using System;
using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;
using YanyunSJTU.Runtime;

namespace YanyunSJTU.Editor.Forge
{
    public sealed class ForgeRuleIssue
    {
        public string RuleId;
        public string Severity; // Error / Warning
        public string ObjectPath;
        public string Message;
        public bool AutoFixable;
        public GameObject Target;
    }

    public interface IForgeValidationRule
    {
        string RuleId { get; }
        string DisplayName { get; }
        void Check(List<GameObject> sceneObjects, List<ForgeRuleIssue> outIssues);
        bool AutoFix(ForgeRuleIssue issue);
    }

    public sealed class MeshColliderBanRule : IForgeValidationRule
    {
        public string RuleId => "COL_MESH_FORBIDDEN";
        public string DisplayName => "Forbid MeshCollider (Replace with BoxCollider)";

        public void Check(List<GameObject> sceneObjects, List<ForgeRuleIssue> outIssues)
        {
            foreach (GameObject go in sceneObjects)
            {
                MeshCollider mc = go.GetComponent<MeshCollider>();
                if (mc != null)
                {
                    outIssues.Add(new ForgeRuleIssue
                    {
                        RuleId = RuleId,
                        Severity = "Error",
                        ObjectPath = ForgeRuleEngine.GetPath(go.transform),
                        Message = "Forbidden MeshCollider detected; violates primitive-collider physics redline.",
                        AutoFixable = true,
                        Target = go
                    });
                }
            }
        }

        public bool AutoFix(ForgeRuleIssue issue)
        {
            if (issue.Target == null) return false;
            MeshCollider[] mcs = issue.Target.GetComponents<MeshCollider>();
            if (mcs.Length == 0) return false;
            foreach (MeshCollider mc in mcs) Undo.DestroyObjectImmediate(mc);
            if (issue.Target.GetComponent<Collider>() == null)
            {
                Undo.AddComponent<BoxCollider>(issue.Target);
            }
            return true;
        }
    }

    public sealed class GroundAndRoofColliderRule : IForgeValidationRule
    {
        public string RuleId => "COL_GROUND_INTEGRITY";
        public string DisplayName => "Ground/Roof Collider Integrity";

        public void Check(List<GameObject> sceneObjects, List<ForgeRuleIssue> outIssues)
        {
            int groundLayer = LayerMask.NameToLayer("Ground");
            int roofLayer = LayerMask.NameToLayer("Roof");
            foreach (GameObject go in sceneObjects)
            {
                if (go.layer != groundLayer && go.layer != roofLayer) continue;
                Collider[] cols = go.GetComponents<Collider>();
                bool hasAny = cols.Length > 0 || go.GetComponentInChildren<Collider>(true) != null;
                if (!hasAny && go.GetComponent<MeshRenderer>() != null)
                {
                    outIssues.Add(new ForgeRuleIssue
                    {
                        RuleId = RuleId,
                        Severity = "Error",
                        ObjectPath = ForgeRuleEngine.GetPath(go.transform),
                        Message = "Visible Ground/Roof object missing Collider.",
                        AutoFixable = true,
                        Target = go
                    });
                }
                foreach (Collider c in cols)
                {
                    if (c.isTrigger)
                    {
                        outIssues.Add(new ForgeRuleIssue
                        {
                            RuleId = RuleId,
                            Severity = "Error",
                            ObjectPath = ForgeRuleEngine.GetPath(go.transform),
                            Message = "Ground/Roof collider has isTrigger=true (causes fall-through).",
                            AutoFixable = true,
                            Target = go
                        });
                    }
                }
            }
        }

        public bool AutoFix(ForgeRuleIssue issue)
        {
            if (issue.Target == null) return false;
            Collider[] cols = issue.Target.GetComponents<Collider>();
            if (cols.Length == 0)
            {
                Undo.AddComponent<BoxCollider>(issue.Target);
                return true;
            }
            bool fixedAny = false;
            foreach (Collider c in cols)
            {
                if (c.isTrigger)
                {
                    Undo.RecordObject(c, "Forge AutoFix Ground Trigger");
                    c.isTrigger = false;
                    fixedAny = true;
                }
            }
            return fixedAny;
        }
    }

    public sealed class FloatingNpcRule : IForgeValidationRule
    {
        public string RuleId => "NPC_FLOATING";
        public string DisplayName => "NPC Grounding Check";

        public void Check(List<GameObject> sceneObjects, List<ForgeRuleIssue> outIssues)
        {
            int groundMask = LayerMask.GetMask("Ground", "Roof", "Default");
            foreach (GameObject go in sceneObjects)
            {
                if (go.GetComponent<NpcBubbleActor>() == null) continue;
                Vector3 origin = go.transform.position + Vector3.up * 1.0f;
                if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit, 25f, groundMask, QueryTriggerInteraction.Ignore))
                {
                    float gap = go.transform.position.y - hit.point.y;
                    if (gap > 0.65f)
                    {
                        outIssues.Add(new ForgeRuleIssue
                        {
                            RuleId = RuleId,
                            Severity = "Error",
                            ObjectPath = ForgeRuleEngine.GetPath(go.transform),
                            Message = $"NPC is floating {gap:F2}m above ground surface.",
                            AutoFixable = true,
                            Target = go
                        });
                    }
                }
            }
        }

        public bool AutoFix(ForgeRuleIssue issue)
        {
            if (issue.Target == null) return false;
            int groundMask = LayerMask.GetMask("Ground", "Roof", "Default");
            Vector3 origin = issue.Target.transform.position + Vector3.up * 1.0f;
            if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit, 25f, groundMask, QueryTriggerInteraction.Ignore))
            {
                Undo.RecordObject(issue.Target.transform, "Forge AutoFix Snap NPC to Ground");
                Vector3 pos = issue.Target.transform.position;
                pos.y = hit.point.y;
                issue.Target.transform.position = pos;
                return true;
            }
            return false;
        }
    }

    public sealed class FaultAnomalyRule : IForgeValidationRule
    {
        public string RuleId => "QA_FAULT_ANOMALY";
        public string DisplayName => "Blocking Airwall / NavGap / Deadlock Guard";

        public void Check(List<GameObject> sceneObjects, List<ForgeRuleIssue> outIssues)
        {
            foreach (GameObject go in sceneObjects)
            {
                if (!go.activeInHierarchy) continue;
                if (go.name.StartsWith("ForgeFault_RooftopAirwall"))
                {
                    outIssues.Add(new ForgeRuleIssue
                    {
                        RuleId = "FAULT_ROOFTOP_AIRWALL",
                        Severity = "Error",
                        ObjectPath = ForgeRuleEngine.GetPath(go.transform),
                        Message = "Unexpected blocking airwall collider obstructing rooftop access.",
                        AutoFixable = true,
                        Target = go
                    });
                }
                else if (go.name.StartsWith("ForgeFault_EarlyPickupItem"))
                {
                    outIssues.Add(new ForgeRuleIssue
                    {
                        RuleId = "FAULT_EARLY_PICKUP_DEADLOCK",
                        Severity = "Error",
                        ObjectPath = ForgeRuleEngine.GetPath(go.transform),
                        Message = "Quest collectible exposed without prerequisite stage gate (causes early-pickup deadlock).",
                        AutoFixable = true,
                        Target = go
                    });
                }
                else if (go.name.StartsWith("ForgeFault_NavGap"))
                {
                    outIssues.Add(new ForgeRuleIssue
                    {
                        RuleId = "FAULT_NAVMESH_GAP",
                        Severity = "Error",
                        ObjectPath = ForgeRuleEngine.GetPath(go.transform),
                        Message = "Unwalkable navigation pit/gap blocking main campus patrol route.",
                        AutoFixable = true,
                        Target = go
                    });
                }
            }
        }

        public bool AutoFix(ForgeRuleIssue issue)
        {
            if (issue.Target == null) return false;
            Undo.DestroyObjectImmediate(issue.Target);
            return true;
        }
    }

    public static class ForgeRuleEngine
    {
        private static readonly List<IForgeValidationRule> Rules = new List<IForgeValidationRule>
        {
            new MeshColliderBanRule(),
            new GroundAndRoofColliderRule(),
            new FloatingNpcRule(),
            new FaultAnomalyRule()
        };

        public static List<ForgeRuleIssue> RunAll(out int scannedCount)
        {
            List<GameObject> sceneObjects = new List<GameObject>();
            GameObject[] all = Resources.FindObjectsOfTypeAll<GameObject>();
            foreach (GameObject go in all)
            {
                if (!go.scene.IsValid() || !go.scene.isLoaded) continue;
                if ((go.hideFlags & HideFlags.HideAndDontSave) != 0) continue;
                sceneObjects.Add(go);
            }
            scannedCount = sceneObjects.Count;

            List<ForgeRuleIssue> issues = new List<ForgeRuleIssue>();
            foreach (IForgeValidationRule rule in Rules)
            {
                rule.Check(sceneObjects, issues);
            }
            return issues;
        }

        public static int AutoFixAll(out int remainingIssues)
        {
            int scanned;
            List<ForgeRuleIssue> issues = RunAll(out scanned);
            int fixedCount = 0;

            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("YanyunForge AutoFix All");

            foreach (ForgeRuleIssue issue in issues)
            {
                if (!issue.AutoFixable) continue;
                foreach (IForgeValidationRule rule in Rules)
                {
                    if (rule.RuleId == issue.RuleId ||
                        (rule is FaultAnomalyRule && issue.RuleId.StartsWith("FAULT_")))
                    {
                        if (rule.AutoFix(issue)) fixedCount++;
                        break;
                    }
                }
            }

            Undo.CollapseUndoOperations(undoGroup);
            remainingIssues = RunAll(out _).Count;
            return fixedCount;
        }

        [ForgeTool("scene.validate", "Run all plugin IForgeValidationRule checks on the active scene.", "validation")]
        public static string ToolValidateScene()
        {
            List<ForgeRuleIssue> issues = RunAll(out int scanned);
            return BuildReportJson(scanned, issues);
        }

        [ForgeTool("scene.autofix", "Undo-safe automatic repair for all auto-fixable validation issues.", "validation")]
        public static string ToolAutoFixScene()
        {
            int fixedCount = AutoFixAll(out int remaining);
            List<ForgeRuleIssue> after = RunAll(out int scanned);
            return "{\"ok\":true,\"fixedCount\":" + fixedCount + ",\"remainingCount\":" + remaining +
                   ",\"scannedObjects\":" + scanned + ",\"report\":" + BuildReportJson(scanned, after) + "}";
        }

        public static string BuildReportJson(int scanned, List<ForgeRuleIssue> issues)
        {
            int errors = 0, warnings = 0;
            StringBuilder sb = new StringBuilder();
            sb.Append("{\"ok\":true,\"scannedObjects\":").Append(scanned)
              .Append(",\"issues\":[");
            for (int i = 0; i < issues.Count; i++)
            {
                ForgeRuleIssue it = issues[i];
                if (it.Severity == "Error") errors++; else warnings++;
                if (i > 0) sb.Append(',');
                sb.Append("{\"ruleId\":\"").Append(ForgeToolRegistry.Escape(it.RuleId))
                  .Append("\",\"severity\":\"").Append(ForgeToolRegistry.Escape(it.Severity))
                  .Append("\",\"objectPath\":\"").Append(ForgeToolRegistry.Escape(it.ObjectPath))
                  .Append("\",\"message\":\"").Append(ForgeToolRegistry.Escape(it.Message))
                  .Append("\",\"autoFixable\":").Append(it.AutoFixable ? "true" : "false").Append('}');
            }
            sb.Append("],\"errorCount\":").Append(errors)
              .Append(",\"warningCount\":").Append(warnings).Append('}');
            return sb.ToString();
        }

        public static string GetPath(Transform t)
        {
            if (t == null) return string.Empty;
            string p = t.name;
            while (t.parent != null)
            {
                t = t.parent;
                p = t.name + "/" + p;
            }
            return p;
        }
    }
}
