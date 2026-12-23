using System;
using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;
using YanyunSJTU.Runtime;

namespace YanyunSJTU.Editor.Forge
{
    [Serializable]
    public class PcgBuildingSpec
    {
        public string id;
        public string name;
        public float x;
        public float z;
        public float width = 10f;
        public float depth = 10f;
        public float height = 5.5f;
        public bool enterable = true;
        public string style = "pavilion"; // pavilion / hall / courtyard
    }

    [Serializable]
    public class PcgNpcSpec
    {
        public string id;
        public string name;
        public float x;
        public float z;
        public string dialogue;
    }

    [Serializable]
    public class PcgPoiSpec
    {
        public string id;
        public string name;
        public string poiType = "Collectible"; // Collectible / Interactable / Seal / Oddity
        public float x;
        public float z;
        public string note;
    }

    [Serializable]
    public class PcgQuestNodeSpec
    {
        public string id;
        public string title;
        public string targetPoiId;
        public string[] prerequisites;
    }

    [Serializable]
    public class ChapterRecipe
    {
        public string chapterId = "ch_custom";
        public string title = "Unnamed Chapter";
        public string zone = "ZoneB_SiyuanLake";
        public PcgBuildingSpec[] buildings;
        public PcgNpcSpec[] npcs;
        public PcgPoiSpec[] pois;
        public PcgQuestNodeSpec[] questNodes;
    }

    /// <summary>
    /// Data-driven PCG Chapter & Map Expansion Executor.
    /// Converts ChapterRecipe JSON into real walkable Unity architecture (strictly primitive BoxColliders,
    /// zero MeshColliders), grounded NPCs, POIAnchors, and runs spatial/overlap/bounds/DAG validation.
    /// </summary>
    public static class ForgePcgExecutor
    {
        private const float CampusMinX = -140f;
        private const float CampusMaxX = 140f;
        private const float CampusMinZ = -110f;
        private const float CampusMaxZ = 140f;

        // Core Siyuan Lake water exclusion rectangle (avoid spawning buildings submerged in lake)
        private static readonly Rect LakeExclusionRect = new Rect(-42f, -16f, 44f, 34f);

        [ForgeTool("pcg.apply_recipe", "Generate or update a playable chapter in the active scene from ChapterRecipe JSON.", "pcg")]
        public static string ApplyRecipeJson(string recipeJson)
        {
            if (string.IsNullOrWhiteSpace(recipeJson))
            {
                return "{\"ok\":false,\"error\":\"Empty recipeJson\"}";
            }

            ChapterRecipe recipe;
            try
            {
                recipe = JsonUtility.FromJson<ChapterRecipe>(recipeJson);
            }
            catch (Exception ex)
            {
                return "{\"ok\":false,\"error\":\"JSON parse error: " + ForgeToolRegistry.Escape(ex.Message) + "\"}";
            }

            if (recipe == null || string.IsNullOrWhiteSpace(recipe.chapterId))
            {
                return "{\"ok\":false,\"error\":\"Missing chapterId in ChapterRecipe\"}";
            }

            List<string> violations = ValidateRecipeConstraints(recipe);
            if (violations.Count > 0)
            {
                return BuildPcgResultJson(false, recipe.chapterId, 0, violations);
            }

            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("YanyunForge PCG Apply " + recipe.chapterId);

            string rootName = "ForgePCG_" + recipe.chapterId;
            GameObject existing = GameObject.Find(rootName);
            if (existing != null) Undo.DestroyObjectImmediate(existing);

            GameObject root = new GameObject(rootName);
            Undo.RegisterCreatedObjectUndo(root, "Create PCG Chapter Root");

            int createdObjects = 1;
            int groundLayer = LayerMask.NameToLayer("Ground");
            int roofLayer = LayerMask.NameToLayer("Roof");
            if (groundLayer < 0) groundLayer = 0;
            if (roofLayer < 0) roofLayer = 0;

            Material wallMat = CreateUrpMaterial(new Color(0.84f, 0.78f, 0.68f), 0.15f);
            Material roofMat = CreateUrpMaterial(new Color(0.24f, 0.27f, 0.31f), 0.22f);
            Material floorMat = CreateUrpMaterial(new Color(0.55f, 0.53f, 0.49f), 0.2f);
            Material npcMat = CreateUrpMaterial(new Color(0.18f, 0.34f, 0.52f), 0.25f);
            Material poiMat = CreateUrpMaterial(new Color(0.92f, 0.72f, 0.22f), 0.55f);

            if (recipe.buildings != null)
            {
                foreach (PcgBuildingSpec b in recipe.buildings)
                {
                    createdObjects += BuildWalkableStructure(root.transform, b, groundLayer, roofLayer, wallMat, roofMat, floorMat);
                }
            }

            if (recipe.npcs != null)
            {
                foreach (PcgNpcSpec npc in recipe.npcs)
                {
                    createdObjects += SpawnGroundedNpc(root.transform, npc, npcMat);
                }
            }

            if (recipe.pois != null)
            {
                MapZone parsedZone = ParseZone(recipe.zone);
                foreach (PcgPoiSpec poi in recipe.pois)
                {
                    createdObjects += SpawnPoiAnchor(root.transform, poi, parsedZone, poiMat);
                }
            }

            Undo.CollapseUndoOperations(undoGroup);

            // Post-build scene validation check
            List<ForgeRuleIssue> postIssues = ForgeRuleEngine.RunAll(out _);
            foreach (ForgeRuleIssue issue in postIssues)
            {
                if (issue.ObjectPath.StartsWith(rootName))
                {
                    violations.Add($"[POST_VALIDATE:{issue.RuleId}] {issue.ObjectPath}: {issue.Message}");
                }
            }

            bool ok = violations.Count == 0;
            return BuildPcgResultJson(ok, recipe.chapterId, createdObjects, violations);
        }

        [ForgeTool("pcg.clear_chapter", "Remove a generated ForgePCG chapter root by chapterId.", "pcg")]
        public static string ClearChapter(string chapterId)
        {
            string rootName = chapterId.StartsWith("ForgePCG_") ? chapterId : "ForgePCG_" + chapterId.Trim();
            GameObject existing = GameObject.Find(rootName);
            if (existing == null)
            {
                return "{\"ok\":true,\"removed\":false,\"message\":\"Not found\"}";
            }
            Undo.DestroyObjectImmediate(existing);
            return "{\"ok\":true,\"removed\":true,\"rootName\":\"" + ForgeToolRegistry.Escape(rootName) + "\"}";
        }

        public static List<string> ValidateRecipeConstraints(ChapterRecipe recipe)
        {
            List<string> violations = new List<string>();
            List<Rect> placedRects = new List<Rect>();

            // 1. Building bounds, lake overlap, and inter-building overlap
            if (recipe.buildings != null)
            {
                foreach (PcgBuildingSpec b in recipe.buildings)
                {
                    if (b.width < 4f || b.width > 36f || b.depth < 4f || b.depth > 36f || b.height < 3f || b.height > 20f)
                    {
                        violations.Add($"[PCG_DIM_INVALID] Building '{b.id}' dimensions ({b.width}x{b.depth}x{b.height}) out of allowed range [4..36, 4..36, 3..20].");
                    }

                    Rect r = new Rect(b.x - b.width * 0.5f, b.z - b.depth * 0.5f, b.width, b.depth);
                    if (r.xMin < CampusMinX || r.xMax > CampusMaxX || r.yMin < CampusMinZ || r.yMax > CampusMaxZ)
                    {
                        violations.Add($"[PCG_BOUNDS_OOB] Building '{b.id}' at ({b.x:F1},{b.z:F1}) exceeds campus playable bounds.");
                    }

                    if (r.Overlaps(LakeExclusionRect))
                    {
                        violations.Add($"[PCG_LAKE_OVERLAP] Building '{b.id}' at ({b.x:F1},{b.z:F1}) overlaps Siyuan Lake water zone.");
                    }

                    foreach (Rect prev in placedRects)
                    {
                        Rect padded = new Rect(prev.xMin - 2.0f, prev.yMin - 2.0f, prev.width + 4.0f, prev.height + 4.0f);
                        if (r.Overlaps(padded))
                        {
                            violations.Add($"[PCG_BUILDING_OVERLAP] Building '{b.id}' overlaps another generated structure (requires >=2m clearance).");
                            break;
                        }
                    }
                    placedRects.Add(r);
                }
            }

            // 2. NPC bounds & lake overlap
            if (recipe.npcs != null)
            {
                foreach (PcgNpcSpec npc in recipe.npcs)
                {
                    if (npc.x < CampusMinX || npc.x > CampusMaxX || npc.z < CampusMinZ || npc.z > CampusMaxZ)
                    {
                        violations.Add($"[PCG_NPC_OOB] NPC '{npc.id}' at ({npc.x:F1},{npc.z:F1}) out of bounds.");
                    }
                    if (LakeExclusionRect.Contains(new Vector2(npc.x, npc.z)))
                    {
                        violations.Add($"[PCG_NPC_IN_WATER] NPC '{npc.id}' placed inside Siyuan Lake water.");
                    }
                }
            }

            // 3. POI bounds & ID registry
            HashSet<string> poiIds = new HashSet<string>();
            if (recipe.pois != null)
            {
                foreach (PcgPoiSpec poi in recipe.pois)
                {
                    poiIds.Add(poi.id);
                    if (poi.x < CampusMinX || poi.x > CampusMaxX || poi.z < CampusMinZ || poi.z > CampusMaxZ)
                    {
                        violations.Add($"[PCG_POI_OOB] POI '{poi.id}' at ({poi.x:F1},{poi.z:F1}) out of bounds.");
                    }
                    if (LakeExclusionRect.Contains(new Vector2(poi.x, poi.z)))
                    {
                        violations.Add($"[PCG_POI_IN_WATER] POI '{poi.id}' placed inside Siyuan Lake water.");
                    }
                }
            }

            // 4. Quest DAG integrity (missing POI reference, unknown prereq, cycle check)
            if (recipe.questNodes != null && recipe.questNodes.Length > 0)
            {
                Dictionary<string, PcgQuestNodeSpec> nodeMap = new Dictionary<string, PcgQuestNodeSpec>();
                foreach (PcgQuestNodeSpec q in recipe.questNodes)
                {
                    if (string.IsNullOrEmpty(q.id))
                    {
                        violations.Add("[QUEST_EMPTY_ID] Quest node has empty id.");
                        continue;
                    }
                    nodeMap[q.id] = q;
                    if (!string.IsNullOrEmpty(q.targetPoiId) && !poiIds.Contains(q.targetPoiId))
                    {
                        violations.Add($"[QUEST_MISSING_POI] Quest '{q.id}' references unknown targetPoiId '{q.targetPoiId}'.");
                    }
                }

                Dictionary<string, int> color = new Dictionary<string, int>(); // 0=unvisited, 1=visiting, 2=done
                foreach (string id in nodeMap.Keys)
                {
                    if (HasCycleDfs(id, nodeMap, color, violations))
                    {
                        violations.Add($"[QUEST_DAG_CYCLE] Cycle detected involving quest node '{id}'.");
                        break;
                    }
                }
            }

            return violations;
        }

        private static bool HasCycleDfs(
            string id,
            Dictionary<string, PcgQuestNodeSpec> map,
            Dictionary<string, int> color,
            List<string> violations)
        {
            if (color.TryGetValue(id, out int state))
            {
                if (state == 1) return true;
                if (state == 2) return false;
            }
            color[id] = 1;
            PcgQuestNodeSpec node = map[id];
            if (node.prerequisites != null)
            {
                foreach (string pre in node.prerequisites)
                {
                    if (string.IsNullOrEmpty(pre)) continue;
                    if (!map.ContainsKey(pre))
                    {
                        violations.Add($"[QUEST_UNKNOWN_PREREQ] Quest '{id}' depends on unknown prerequisite '{pre}'.");
                        continue;
                    }
                    if (HasCycleDfs(pre, map, color, violations)) return true;
                }
            }
            color[id] = 2;
            return false;
        }

        private static int BuildWalkableStructure(
            Transform parent,
            PcgBuildingSpec spec,
            int groundLayer,
            int roofLayer,
            Material wallMat,
            Material roofMat,
            Material floorMat)
        {
            float baseY = SampleGroundY(spec.x, spec.z);
            GameObject bRoot = new GameObject($"Bldg_{spec.id}_{spec.name}");
            bRoot.transform.SetParent(parent, false);
            bRoot.transform.position = new Vector3(spec.x, baseY, spec.z);
            int count = 1;

            float w = Mathf.Clamp(spec.width, 4f, 36f);
            float d = Mathf.Clamp(spec.depth, 4f, 36f);
            float h = Mathf.Clamp(spec.height, 3f, 20f);
            float wallT = 0.45f;

            // Floor slab
            CreatePrimitiveBox(bRoot.transform, "Floor", new Vector3(0f, 0.15f, 0f), new Vector3(w, 0.3f, d), groundLayer, floorMat);
            count++;

            if (spec.enterable)
            {
                // Back, Left, Right walls + Front split walls leaving a 2.6m doorway
                CreatePrimitiveBox(bRoot.transform, "Wall_Back", new Vector3(0f, h * 0.5f, d * 0.5f - wallT * 0.5f), new Vector3(w, h, wallT), groundLayer, wallMat);
                CreatePrimitiveBox(bRoot.transform, "Wall_Left", new Vector3(-w * 0.5f + wallT * 0.5f, h * 0.5f, 0f), new Vector3(wallT, h, d), groundLayer, wallMat);
                CreatePrimitiveBox(bRoot.transform, "Wall_Right", new Vector3(w * 0.5f - wallT * 0.5f, h * 0.5f, 0f), new Vector3(wallT, h, d), groundLayer, wallMat);
                float doorW = Mathf.Min(2.8f, w * 0.35f);
                float sideW = (w - doorW) * 0.5f;
                CreatePrimitiveBox(bRoot.transform, "Wall_FrontL", new Vector3(-(doorW * 0.5f + sideW * 0.5f), h * 0.5f, -d * 0.5f + wallT * 0.5f), new Vector3(sideW, h, wallT), groundLayer, wallMat);
                CreatePrimitiveBox(bRoot.transform, "Wall_FrontR", new Vector3(doorW * 0.5f + sideW * 0.5f, h * 0.5f, -d * 0.5f + wallT * 0.5f), new Vector3(sideW, h, wallT), groundLayer, wallMat);
                count += 5;
            }
            else
            {
                CreatePrimitiveBox(bRoot.transform, "Body", new Vector3(0f, h * 0.5f, 0f), new Vector3(w, h, d), groundLayer, wallMat);
                count++;
            }

            // Overhanging Song-style roof slab
            CreatePrimitiveBox(bRoot.transform, "Roof", new Vector3(0f, h + 0.25f, 0f), new Vector3(w + 1.2f, 0.5f, d + 1.2f), roofLayer, roofMat);
            count++;

            return count;
        }

        private static int SpawnGroundedNpc(Transform parent, PcgNpcSpec spec, Material mat)
        {
            float baseY = SampleGroundY(spec.x, spec.z);
            GameObject npc = new GameObject($"NPC_{spec.id}_{spec.name}");
            npc.transform.SetParent(parent, false);
            npc.transform.position = new Vector3(spec.x, baseY, spec.z);

            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.name = "Body";
            body.transform.SetParent(npc.transform, false);
            body.transform.localPosition = new Vector3(0f, 0.95f, 0f);
            body.transform.localScale = new Vector3(0.55f, 0.95f, 0.55f);
            Renderer r = body.GetComponent<Renderer>();
            if (r != null) r.sharedMaterial = mat;

            NpcBubbleActor bubble = npc.AddComponent<NpcBubbleActor>();
            bubble.Configure(spec.id, spec.name, spec.dialogue ?? "幸会少侠。", 8.5f);
            return 2;
        }

        private static int SpawnPoiAnchor(Transform parent, PcgPoiSpec spec, MapZone zone, Material mat)
        {
            float baseY = SampleGroundY(spec.x, spec.z);
            GameObject go = new GameObject($"POI_{spec.id}_{spec.name}");
            go.transform.SetParent(parent, false);
            go.transform.position = new Vector3(spec.x, baseY + 0.6f, spec.z);

            GameObject marker = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            marker.name = "Beacon";
            marker.transform.SetParent(go.transform, false);
            marker.transform.localScale = new Vector3(0.45f, 0.6f, 0.45f);
            Collider c = marker.GetComponent<Collider>();
            if (c != null) c.isTrigger = true;
            Renderer r = marker.GetComponent<Renderer>();
            if (r != null) r.sharedMaterial = mat;

            POIAnchor anchor = go.AddComponent<POIAnchor>();
            POIType pType = ParsePoiType(spec.poiType);
            anchor.Configure(spec.id, spec.name, pType, zone, 2.4f, Color.yellow, spec.note ?? string.Empty, true);
            return 2;
        }

        private static void CreatePrimitiveBox(Transform parent, string name, Vector3 localPos, Vector3 scale, int layer, Material mat)
        {
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.layer = layer;
            box.transform.SetParent(parent, false);
            box.transform.localPosition = localPos;
            box.transform.localScale = scale;
            Renderer r = box.GetComponent<Renderer>();
            if (r != null) r.sharedMaterial = mat;
        }

        private static float SampleGroundY(float x, float z)
        {
            int mask = LayerMask.GetMask("Ground", "Default");
            if (Physics.Raycast(new Vector3(x, 30f, z), Vector3.down, out RaycastHit hit, 60f, mask, QueryTriggerInteraction.Ignore))
            {
                return hit.point.y;
            }
            return 0f;
        }

        private static Material CreateUrpMaterial(Color color, float smoothness)
        {
            Shader s = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material m = new Material(s);
            m.color = color;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            return m;
        }

        private static MapZone ParseZone(string zone)
        {
            if (Enum.TryParse(zone, true, out MapZone parsed)) return parsed;
            return MapZone.ZoneB_SiyuanLake;
        }

        private static POIType ParsePoiType(string t)
        {
            if (Enum.TryParse(t, true, out POIType parsed)) return parsed;
            return POIType.Collectible;
        }

        private static string BuildPcgResultJson(bool ok, string chapterId, int createdObjects, List<string> violations)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("{\"ok\":").Append(ok ? "true" : "false")
              .Append(",\"chapterId\":\"").Append(ForgeToolRegistry.Escape(chapterId))
              .Append("\",\"createdObjects\":").Append(createdObjects)
              .Append(",\"violations\":[");
            for (int i = 0; i < violations.Count; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append('"').Append(ForgeToolRegistry.Escape(violations[i])).Append('"');
            }
            sb.Append("]}");
            return sb.ToString();
        }
    }
}
