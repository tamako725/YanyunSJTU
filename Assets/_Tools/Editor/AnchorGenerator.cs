using UnityEditor;
using UnityEngine;
using YanyunSJTU.Runtime;

namespace YanyunSJTU.Editor
{
    /// <summary>
    /// Stage 1 工具：批量生成与「真实闵行校区地图(sjtu_map_grid.png)逐格校准白模」严格对齐的 9 个核心交互锚点与 8 枚「蹊跷」（南洋竹简）。
    /// 菜单路径：YanyunTools/Stage1/3. Generate POI & Oddities
    /// </summary>
    public static class AnchorGenerator
    {
        private const string RootName = "SJTU_POI_Anchors_Root";

        private readonly struct AnchorSpec
        {
            public readonly string Id;
            public readonly string DisplayName;
            public readonly Vector3 Position;
            public readonly POIType Type;
            public readonly MapZone Zone;
            public readonly float Radius;
            public readonly string Note;

            public AnchorSpec(string id, string displayName, Vector3 position, POIType type, MapZone zone, float radius, string note)
            {
                Id = id;
                DisplayName = displayName;
                Position = position;
                Type = type;
                Zone = zone;
                Radius = radius;
                Note = note;
            }
        }

        private static readonly AnchorSpec[] CorePOIs =
        {
            new AnchorSpec("Boundary_Nanyang", "界碑·饮水思源", SjtuBlockoutGenerator.ToWorld(-116f, 2f, 48f), POIType.BoundaryStele, MapZone.ZoneA_NanyangPlaza, 3.0f, "思源门正北中轴线存档点"),
            new AnchorSpec("Stele_Course", "碎裂选课碑", SjtuBlockoutGenerator.ToWorld(-104f, 2f, 50f), POIType.Interactable, MapZone.ZoneA_NanyangPlaza, 3.0f, "万事知《选课碑残铭》调查点"),
            new AnchorSpec("FoodBox_Cake", "食盒·桂花糕", SjtuBlockoutGenerator.ToWorld(-126f, 2f, 50f), POIType.Collectible, MapZone.ZoneA_NanyangPlaza, 2.5f, "拾取半块桂花糕投喂黑天鹅"),
            new AnchorSpec("Scroll_01_Lake", "残卷一·湖畔手札", SjtuBlockoutGenerator.ToWorld(-112f, 3f, 72f), POIType.Collectible, MapZone.ZoneB_SiyuanLake, 2.5f, "思源湖心岛核心道具"),
            new AnchorSpec("Jade_Morning8", "早八玉简", SjtuBlockoutGenerator.ToWorld(-112f, 3f, 72f) + new Vector3(2.2f, 0f, -1.8f), POIType.Collectible, MapZone.ZoneB_SiyuanLake, 2.5f, "刻有傀儡停机口令"),
            new AnchorSpec("Stele_PuppetCtrl", "傀儡控制石碑", SjtuBlockoutGenerator.ToWorld(4f, 6f, 122f) + new Vector3(-14f, 0f, -12f), POIType.Interactable, MapZone.ZoneC_MainLibrary, 2.6f, "图书馆主馆一层西侧输入口令使傀儡休眠 30s"),
            new AnchorSpec("Scroll_02_Eaves", "残卷二·天元反证", SjtuBlockoutGenerator.ToWorld(19f, 12f, 122f), POIType.Collectible, MapZone.ZoneC_MainLibrary, 2.5f, "图书馆主馆二层东侧飞檐核心道具"),
            new AnchorSpec("Seal_Rooftop", "主馆天台封印门", SjtuBlockoutGenerator.ToWorld(4f, 18f, 122f) + new Vector3(0f, 0f, -11.4f), POIType.Seal, MapZone.ZoneD_StargazingRooftop, 3.2f, "集齐两残卷解除图书馆主馆顶楼封印"),
            new AnchorSpec("Bell_Siyuan", "思源古钟", SjtuBlockoutGenerator.ToWorld(4f, 18f, 122f) + new Vector3(0f, 0f, 8.5f), POIType.Bell, MapZone.ZoneD_StargazingRooftop, 3.2f, "图书馆主馆顶楼敲钟 3s 雾散晴空")
        };

        private static readonly AnchorSpec[] InteriorSecrets =
        {
            new AnchorSpec("Scroll_BaoLib_Secret", "包图秘藏·建校星图", SjtuBlockoutGenerator.ToWorld(-114f, 3.2f, 93f) + new Vector3(0f, 0f, 3.5f), POIType.Collectible, MapZone.ZoneB_SiyuanLake, 2.8f, "包玉刚图书馆古籍大厅中央石台"),
            new AnchorSpec("Scroll_DongZhong_Note", "东中院·高数秘籍", SjtuBlockoutGenerator.ToWorld(2f, 2.8f, 76f) + new Vector3(0f, 0f, 5.7f), POIType.Collectible, MapZone.ZoneC_MainLibrary, 2.8f, "东中院一楼可入内阶梯教室讲台"),
            new AnchorSpec("Scroll_JingJingTang_Playbill", "菁菁堂·百年戏单", SjtuBlockoutGenerator.ToWorld(-78f, 3.4f, 94f) + new Vector3(0f, 0f, 5.1f), POIType.Collectible, MapZone.ZoneA_NanyangPlaza, 2.8f, "菁菁堂大礼堂红毯舞台正中")
        };

        private static readonly AnchorSpec[] Oddities =
        {
            new AnchorSpec("Oddity_01", "蹊跷·南洋竹简 01", SjtuBlockoutGenerator.ToWorld(-130f, 2f, 44f), POIType.Oddity, MapZone.ZoneA_NanyangPlaza, 1.8f, "思源门西侧古松下"),
            new AnchorSpec("Oddity_02", "蹊跷·南洋竹简 02", SjtuBlockoutGenerator.ToWorld(-118f, 1.2f, 56f), POIType.Oddity, MapZone.ZoneB_SiyuanLake, 1.8f, "思源湖南岸亲水窄台（防卡死测试点）"),
            new AnchorSpec("Oddity_03", "蹊跷·南洋竹简 03", SjtuBlockoutGenerator.ToWorld(-112f, 7.65f, 72f), POIType.Oddity, MapZone.ZoneB_SiyuanLake, 1.8f, "思源湖心岛亭顶"),
            new AnchorSpec("Oddity_04", "蹊跷·南洋竹简 04", SjtuBlockoutGenerator.ToWorld(-14f, 6.5f, 118f), POIType.Oddity, MapZone.ZoneC_MainLibrary, 1.8f, "主图一层西侧连廊外沿"),
            new AnchorSpec("Oddity_05", "蹊跷·南洋竹简 05", SjtuBlockoutGenerator.ToWorld(22f, 6.5f, 118f), POIType.Oddity, MapZone.ZoneC_MainLibrary, 1.8f, "主图一层东侧飞檐角"),
            new AnchorSpec("Oddity_06", "蹊跷·南洋竹简 06", SjtuBlockoutGenerator.ToWorld(-10f, 12.5f, 124f), POIType.Oddity, MapZone.ZoneC_MainLibrary, 1.8f, "主图二层西侧高台死角"),
            new AnchorSpec("Oddity_07", "蹊跷·南洋竹简 07", SjtuBlockoutGenerator.ToWorld(15.5f, 15.5f, 128f), POIType.Oddity, MapZone.ZoneC_MainLibrary, 1.8f, "主图二层至三层过渡飞檐"),
            new AnchorSpec("Oddity_08", "蹊跷·南洋竹简 08", SjtuBlockoutGenerator.ToWorld(4f, 22.6f, 122f) + new Vector3(0f, 0f, 8.5f), POIType.Oddity, MapZone.ZoneD_StargazingRooftop, 1.8f, "主图屋顶古钟顶梁")
        };

        [MenuItem("YanyunTools/Stage1/3. Generate POI & Oddities", false, 30)]
        public static void GenerateAnchors()
        {
            ProjectLayerSetup.EnsureRequiredLayers(logSummary: false);
            int interactableLayer = ProjectLayerSetup.GetLayerOrDefault("Interactable");

            GameObject existing = GameObject.Find(RootName);
            if (existing != null) Undo.DestroyObjectImmediate(existing);

            GameObject root = new GameObject(RootName);
            Undo.RegisterCreatedObjectUndo(root, "Generate POI & Oddities");

            GameObject coreGroup = new GameObject("Core_POIs");
            coreGroup.transform.SetParent(root.transform, false);
            foreach (AnchorSpec spec in CorePOIs) CreateAnchorObject(coreGroup.transform, spec, interactableLayer);

            GameObject oddityGroup = new GameObject("Oddities_BambooSlips");
            oddityGroup.transform.SetParent(root.transform, false);
            foreach (AnchorSpec spec in Oddities) CreateAnchorObject(oddityGroup.transform, spec, interactableLayer, autoBotTarget: true);

            GameObject interiorGroup = new GameObject("Interior_SecretScrolls");
            interiorGroup.transform.SetParent(root.transform, false);
            foreach (AnchorSpec spec in InteriorSecrets) CreateAnchorObject(interiorGroup.transform, spec, interactableLayer, autoBotTarget: false);

            Selection.activeGameObject = root;
            Debug.Log($"[AnchorGenerator] 已生成 {CorePOIs.Length} 个核心锚点、{Oddities.Length} 枚蹊跷与 {InteriorSecrets.Length} 卷室内秘藏。");
        }

        private static void CreateAnchorObject(Transform parent, AnchorSpec spec, int layer, bool autoBotTarget = true)
        {
            GameObject go = new GameObject(spec.Id);
            go.transform.SetParent(parent, false);
            go.transform.position = spec.Position;
            go.layer = layer;

            SphereCollider trigger = go.AddComponent<SphereCollider>();
            trigger.isTrigger = true;
            trigger.radius = spec.Radius;

            POIAnchor anchor = go.AddComponent<POIAnchor>();
            anchor.Configure(spec.Id, spec.DisplayName, spec.Type, spec.Zone, spec.Radius, GetGizmoColor(spec.Type), spec.Note, autoBotTarget: autoBotTarget);

            // 为可拾取残卷与蹊跷添加发光悬浮视觉提示物（拾取后自动隐藏）
            if (spec.Type == POIType.Collectible || spec.Type == POIType.Oddity)
            {
                GameObject beacon = GameObject.CreatePrimitive(spec.Type == POIType.Oddity ? PrimitiveType.Cylinder : PrimitiveType.Cube);
                beacon.name = $"{spec.Id}_VisualBeacon";
                beacon.transform.SetParent(go.transform, false);
                beacon.transform.localPosition = new Vector3(0f, 0.75f, 0f);
                beacon.transform.localScale = spec.Type == POIType.Oddity ? new Vector3(0.22f, 0.35f, 0.22f) : new Vector3(0.45f, 0.14f, 0.32f);
                beacon.transform.localRotation = Quaternion.Euler(18f, 35f, 12f);
                beacon.layer = 0;
                Collider bc = beacon.GetComponent<Collider>();
                if (bc != null) Object.DestroyImmediate(bc);
                Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
                Material m = new Material(urpLit != null ? urpLit : Shader.Find("Standard"));
                Color c = GetGizmoColor(spec.Type);
                m.SetColor("_BaseColor", c);
                m.SetColor("_EmissionColor", c * 1.4f);
                m.EnableKeyword("_EMISSION");
                beacon.GetComponent<Renderer>().sharedMaterial = m;
            }
        }

        private static Color GetGizmoColor(POIType type)
        {
            switch (type)
            {
                case POIType.BoundaryStele: return new Color(0.20f, 0.85f, 1.00f, 1f);
                case POIType.Collectible: return new Color(1.00f, 0.82f, 0.22f, 1f);
                case POIType.Seal: return new Color(0.95f, 0.25f, 0.25f, 1f);
                case POIType.Bell: return new Color(0.95f, 0.55f, 0.15f, 1f);
                case POIType.Oddity: return new Color(0.35f, 1.00f, 0.45f, 1f);
                default: return new Color(0.85f, 0.85f, 0.95f, 1f);
            }
        }
    }
}
