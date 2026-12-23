using System;
using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;
using YanyunSJTU.Runtime;

namespace YanyunSJTU.Editor.Forge
{
    /// <summary>
    /// Controlled Fault Injection Benchmark for the Self-Evolving QA Agent.
    /// Injects 5 real classic client bugs encountered during development so QA Agent policies
    /// can be quantitatively benchmarked on detection rate, minimal replay, and automated repair.
    /// </summary>
    public static class ForgeFaultInjector
    {
        public static readonly string[] AllFaultIds =
        {
            "FAULT_ROOFTOP_AIRWALL",
            "FAULT_EARLY_PICKUP_DEADLOCK",
            "FAULT_FLOATING_NPC",
            "FAULT_NAVMESH_GAP",
            "FAULT_ILLEGAL_MESH_COLLIDER"
        };

        [ForgeTool("qa.inject_fault", "Inject a single named fault into the scene for QA Agent benchmarking.", "qa")]
        public static string InjectFault(string faultId)
        {
            faultId = (faultId ?? string.Empty).Trim().ToUpperInvariant();
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Forge Inject " + faultId);

            GameObject created = null;
            switch (faultId)
            {
                case "FAULT_ROOFTOP_AIRWALL":
                    created = SpawnAirwallFault();
                    break;
                case "FAULT_EARLY_PICKUP_DEADLOCK":
                    created = SpawnEarlyPickupFault();
                    break;
                case "FAULT_FLOATING_NPC":
                    created = SpawnFloatingNpcFault();
                    break;
                case "FAULT_NAVMESH_GAP":
                    created = SpawnNavMeshGapFault();
                    break;
                case "FAULT_ILLEGAL_MESH_COLLIDER":
                    created = SpawnIllegalMeshColliderFault();
                    break;
                default:
                    return "{\"ok\":false,\"error\":\"Unknown faultId: " + ForgeToolRegistry.Escape(faultId) + "\"}";
            }

            Undo.CollapseUndoOperations(group);
            return "{\"ok\":true,\"faultId\":\"" + faultId + "\",\"object\":\"" + ForgeToolRegistry.Escape(created.name) +
                   "\",\"position\":[" + created.transform.position.x.ToString("F2") + "," +
                   created.transform.position.y.ToString("F2") + "," +
                   created.transform.position.z.ToString("F2") + "]}";
        }

        [ForgeTool("qa.inject_all_faults", "Inject all 5 benchmark faults into the active scene.", "qa")]
        public static string InjectAllFaults()
        {
            ClearAllFaults();
            StringBuilder sb = new StringBuilder();
            sb.Append("{\"ok\":true,\"injected\":[");
            for (int i = 0; i < AllFaultIds.Length; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(InjectFault(AllFaultIds[i]));
            }
            sb.Append("]}");
            return sb.ToString();
        }

        [ForgeTool("qa.clear_all_faults", "Remove all injected benchmark fault objects.", "qa")]
        public static string ClearAllFaults()
        {
            int removed = 0;
            GameObject[] all = Resources.FindObjectsOfTypeAll<GameObject>();
            List<GameObject> toDestroy = new List<GameObject>();
            foreach (GameObject go in all)
            {
                if (!go.scene.IsValid() || !go.scene.isLoaded) continue;
                if (go.name.StartsWith("ForgeFault_")) toDestroy.Add(go);
            }
            foreach (GameObject go in toDestroy)
            {
                Undo.DestroyObjectImmediate(go);
                removed++;
            }
            return "{\"ok\":true,\"removed\":" + removed + "}";
        }

        private static GameObject SpawnAirwallFault()
        {
            GameObject go = new GameObject("ForgeFault_RooftopAirwall");
            Undo.RegisterCreatedObjectUndo(go, "Inject Airwall");
            go.transform.position = new Vector3(18f, 12.5f, 34f);
            BoxCollider bc = go.AddComponent<BoxCollider>();
            bc.size = new Vector3(12f, 6f, 1.5f);
            bc.isTrigger = false;
            return go;
        }

        private static GameObject SpawnEarlyPickupFault()
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Undo.RegisterCreatedObjectUndo(go, "Inject Early Pickup");
            go.name = "ForgeFault_EarlyPickupItem";
            go.transform.position = new Vector3(-14f, 1.2f, -38f);
            go.transform.localScale = Vector3.one * 0.7f;
            Collider c = go.GetComponent<Collider>();
            if (c != null) c.isTrigger = true;
            POIAnchor anchor = go.AddComponent<POIAnchor>();
            anchor.Configure("FAULT_EARLY_SCROLL", "Unprotected Scroll", POIType.Collectible, MapZone.ZoneA_NanyangPlaza, 2f, Color.red, "Fault injection", true);
            return go;
        }

        private static GameObject SpawnFloatingNpcFault()
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            Undo.RegisterCreatedObjectUndo(go, "Inject Floating NPC");
            go.name = "ForgeFault_FloatingScholar";
            go.transform.position = new Vector3(-28f, 4.8f, 12f);
            NpcBubbleActor npc = go.AddComponent<NpcBubbleActor>();
            npc.Configure("fault_npc", "悬空书生", "救命，我浮在半空中了！", 8f);
            return go;
        }

        private static GameObject SpawnNavMeshGapFault()
        {
            GameObject go = new GameObject("ForgeFault_NavGap");
            Undo.RegisterCreatedObjectUndo(go, "Inject NavGap");
            go.transform.position = new Vector3(4f, 0.2f, -18f);
            BoxCollider bc = go.AddComponent<BoxCollider>();
            bc.size = new Vector3(6f, 2f, 6f);
            bc.isTrigger = true;
            return go;
        }

        private static GameObject SpawnIllegalMeshColliderFault()
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Undo.RegisterCreatedObjectUndo(go, "Inject MeshCollider");
            go.name = "ForgeFault_IllegalMeshProp";
            go.transform.position = new Vector3(26f, 0.8f, -12f);
            BoxCollider bc = go.GetComponent<BoxCollider>();
            if (bc != null) UnityEngine.Object.DestroyImmediate(bc);
            go.AddComponent<MeshCollider>();
            return go;
        }
    }
}
