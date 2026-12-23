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

            // 为可拾取残卷、古籍、玉简、桂花糕与蹊跷生成精致多部件 3D 工艺模型（彻底告别单块黄色方块！）
            if (spec.Type == POIType.Collectible || spec.Type == POIType.Oddity)
            {
                BuildDetailedCollectibleVisual(go.transform, spec);
            }
        }

        private static void BuildDetailedCollectibleVisual(Transform parent, AnchorSpec spec)
        {
            GameObject beacon = new GameObject($"{spec.Id}_VisualBeacon");
            beacon.transform.SetParent(parent, false);
            beacon.transform.localPosition = new Vector3(0f, 0.72f, 0f);
            beacon.transform.localRotation = Quaternion.Euler(14f, 32f, 8f);
            beacon.layer = 0;

            Material matPaper = CreatePropMat(new Color(0.96f, 0.92f, 0.80f), 0.15f, new Color(0.22f, 0.18f, 0.08f));
            Material matIndigo = CreatePropMat(new Color(0.14f, 0.24f, 0.44f), 0.35f, new Color(0.04f, 0.08f, 0.16f));
            Material matCrimson = CreatePropMat(new Color(0.72f, 0.14f, 0.14f), 0.40f, new Color(0.18f, 0.03f, 0.03f));
            Material matWood = CreatePropMat(new Color(0.36f, 0.18f, 0.10f), 0.45f, Color.black);
            Material matGold = CreatePropMat(new Color(0.98f, 0.80f, 0.28f), 0.86f, new Color(0.45f, 0.32f, 0.06f));
            Material matJade = CreatePropMat(new Color(0.24f, 0.88f, 0.64f), 0.82f, new Color(0.12f, 0.55f, 0.38f));
            Material matBamboo = CreatePropMat(new Color(0.76f, 0.82f, 0.42f), 0.38f, new Color(0.14f, 0.28f, 0.08f));

            if (spec.Type == POIType.Oddity)
            {
                // 精致多片南洋竹简（7 枚弧形竹片 + 双道朱红编绳 + 翠绿灵气底环）
                for (int i = -3; i <= 3; i++)
                {
                    float ang = i * 9f;
                    float x = i * 0.055f;
                    float z = -Mathf.Abs(i) * 0.012f;
                    AddPropPart(PrimitiveType.Cube, $"Slip_{i + 3}", beacon.transform,
                        new Vector3(x, 0f, z), new Vector3(0.046f, 0.44f, 0.014f), Quaternion.Euler(0f, ang, 0f), matBamboo);
                }
                AddPropPart(PrimitiveType.Cube, "Cord_Top", beacon.transform, new Vector3(0f, 0.13f, -0.01f), new Vector3(0.40f, 0.018f, 0.024f), Quaternion.identity, matCrimson);
                AddPropPart(PrimitiveType.Cube, "Cord_Bot", beacon.transform, new Vector3(0f, -0.13f, -0.01f), new Vector3(0.40f, 0.018f, 0.024f), Quaternion.identity, matCrimson);
                AddPropPart(PrimitiveType.Cylinder, "JadeHalo", beacon.transform, new Vector3(0f, -0.32f, 0f), new Vector3(0.48f, 0.012f, 0.48f), Quaternion.identity, matJade);
            }
            else if (spec.Id.Contains("Jade"))
            {
                // 精致早八玉简（温润翠玉圭身 + 尖顶 + 鎏金穿孔环 + 红丝绦流苏）
                AddPropPart(PrimitiveType.Cube, "JadeBody", beacon.transform, Vector3.zero, new Vector3(0.18f, 0.46f, 0.036f), Quaternion.identity, matJade);
                AddPropPart(PrimitiveType.Cube, "JadeTip", beacon.transform, new Vector3(0f, 0.25f, 0f), new Vector3(0.125f, 0.125f, 0.034f), Quaternion.Euler(0f, 0f, 45f), matJade);
                AddPropPart(PrimitiveType.Cylinder, "GoldRing", beacon.transform, new Vector3(0f, 0.34f, 0f), new Vector3(0.07f, 0.018f, 0.07f), Quaternion.Euler(90f, 0f, 0f), matGold);
                AddPropPart(PrimitiveType.Cylinder, "Tassel", beacon.transform, new Vector3(0f, -0.30f, 0f), new Vector3(0.045f, 0.12f, 0.045f), Quaternion.identity, matCrimson);
                AddPropPart(PrimitiveType.Cube, "GoldTrimL", beacon.transform, new Vector3(-0.095f, 0f, 0f), new Vector3(0.016f, 0.46f, 0.042f), Quaternion.identity, matGold);
                AddPropPart(PrimitiveType.Cube, "GoldTrimR", beacon.transform, new Vector3(0.095f, 0f, 0f), new Vector3(0.016f, 0.46f, 0.042f), Quaternion.identity, matGold);
            }
            else if (spec.Id.Contains("Cake"))
            {
                // 精致朱漆桂花糕点盘（白瓷碟 + 3块切块桂花糕 + 金黄桂花粒点缀）
                beacon.transform.localPosition = new Vector3(0f, 1.38f, 0f);
                beacon.transform.localRotation = Quaternion.identity;
                Material matPlate = CreatePropMat(new Color(0.95f, 0.96f, 0.98f), 0.78f, Color.black);
                Material matCake = CreatePropMat(new Color(0.95f, 0.84f, 0.56f), 0.25f, new Color(0.15f, 0.10f, 0.02f));
                AddPropPart(PrimitiveType.Cylinder, "PorcelainPlate", beacon.transform, new Vector3(0f, -0.02f, 0f), new Vector3(0.46f, 0.025f, 0.46f), Quaternion.identity, matPlate);
                Vector3[] cakeOffsets = { new Vector3(-0.08f, 0.04f, 0.05f), new Vector3(0.09f, 0.04f, 0.04f), new Vector3(0f, 0.04f, -0.08f) };
                for (int i = 0; i < cakeOffsets.Length; i++)
                {
                    AddPropPart(PrimitiveType.Cube, $"Cake_{i}", beacon.transform, cakeOffsets[i], new Vector3(0.12f, 0.075f, 0.10f), Quaternion.Euler(0f, i * 28f, 0f), matCake);
                    AddPropPart(PrimitiveType.Cube, $"OsmanthusTop_{i}", beacon.transform, cakeOffsets[i] + new Vector3(0f, 0.042f, 0f), new Vector3(0.09f, 0.014f, 0.07f), Quaternion.Euler(0f, i * 28f, 0f), matGold);
                }
            }
            else
            {
                // 精致宋韵线装古籍 & 展卷（靛蓝/绛红封面 + 宣纸书页叠层 + 白色签条 + 鎏金包角 + 紫檀木卷轴杆与金轴头）
                bool isScroll = spec.Id.Contains("01") || spec.Id.Contains("02");
                if (isScroll)
                {
                    // 半展开宋韵宣纸卷轴
                    AddPropPart(PrimitiveType.Cube, "ScrollPaper", beacon.transform, Vector3.zero, new Vector3(0.56f, 0.018f, 0.36f), Quaternion.identity, matPaper);
                    AddPropPart(PrimitiveType.Cube, "ScrollBorderTop", beacon.transform, new Vector3(0f, 0.002f, 0.165f), new Vector3(0.56f, 0.020f, 0.036f), Quaternion.identity, matIndigo);
                    AddPropPart(PrimitiveType.Cube, "ScrollBorderBot", beacon.transform, new Vector3(0f, 0.002f, -0.165f), new Vector3(0.56f, 0.020f, 0.036f), Quaternion.identity, matIndigo);
                    // 左右紫檀木轴 + 鎏金轴头
                    for (int side = -1; side <= 1; side += 2)
                    {
                        float rx = side * 0.285f;
                        AddPropPart(PrimitiveType.Cylinder, $"Roller_{side}", beacon.transform, new Vector3(rx, 0.01f, 0f), new Vector3(0.055f, 0.22f, 0.055f), Quaternion.Euler(90f, 0f, 0f), matWood);
                        AddPropPart(PrimitiveType.Cylinder, $"KnobTop_{side}", beacon.transform, new Vector3(rx, 0.01f, 0.235f), new Vector3(0.068f, 0.028f, 0.068f), Quaternion.Euler(90f, 0f, 0f), matGold);
                        AddPropPart(PrimitiveType.Cylinder, $"KnobBot_{side}", beacon.transform, new Vector3(rx, 0.01f, -0.235f), new Vector3(0.068f, 0.028f, 0.068f), Quaternion.Euler(90f, 0f, 0f), matGold);
                    }
                    // 朱红丝绦束带 + 金光悬浮环
                    AddPropPart(PrimitiveType.Cube, "RedRibbon", beacon.transform, new Vector3(0f, 0.014f, 0f), new Vector3(0.045f, 0.012f, 0.38f), Quaternion.identity, matCrimson);
                    AddPropPart(PrimitiveType.Cylinder, "GoldHalo", beacon.transform, new Vector3(0f, -0.18f, 0f), new Vector3(0.54f, 0.010f, 0.54f), Quaternion.identity, matGold);
                }
                else
                {
                    // 精致线装古籍典册（上下靛蓝/绛红硬封 + 多层宣纸书页 + 书脊订线 + 白色竖签 + 鎏金包角）
                    Material coverMat = spec.Id.Contains("Playbill") ? matCrimson : matIndigo;
                    AddPropPart(PrimitiveType.Cube, "PagesCore", beacon.transform, Vector3.zero, new Vector3(0.36f, 0.075f, 0.48f), Quaternion.identity, matPaper);
                    AddPropPart(PrimitiveType.Cube, "CoverTop", beacon.transform, new Vector3(-0.005f, 0.046f, 0f), new Vector3(0.38f, 0.016f, 0.50f), Quaternion.identity, coverMat);
                    AddPropPart(PrimitiveType.Cube, "CoverBot", beacon.transform, new Vector3(-0.005f, -0.046f, 0f), new Vector3(0.38f, 0.016f, 0.50f), Quaternion.identity, coverMat);
                    AddPropPart(PrimitiveType.Cube, "Spine", beacon.transform, new Vector3(-0.192f, 0f, 0f), new Vector3(0.024f, 0.108f, 0.50f), Quaternion.identity, coverMat);
                    AddPropPart(PrimitiveType.Cube, "TitleSlip", beacon.transform, new Vector3(0.085f, 0.056f, 0.06f), new Vector3(0.085f, 0.006f, 0.28f), Quaternion.identity, matPaper);
                    AddPropPart(PrimitiveType.Cube, "CornerTR", beacon.transform, new Vector3(0.165f, 0.052f, 0.225f), new Vector3(0.055f, 0.022f, 0.055f), Quaternion.identity, matGold);
                    AddPropPart(PrimitiveType.Cube, "CornerBR", beacon.transform, new Vector3(0.165f, 0.052f, -0.225f), new Vector3(0.055f, 0.022f, 0.055f), Quaternion.identity, matGold);
                    for (int s = 0; s < 4; s++)
                    {
                        float sz = -0.16f + s * 0.106f;
                        AddPropPart(PrimitiveType.Cube, $"Stitch_{s}", beacon.transform, new Vector3(-0.155f, 0.056f, sz), new Vector3(0.055f, 0.008f, 0.012f), Quaternion.identity, matPaper);
                    }
                    AddPropPart(PrimitiveType.Cylinder, "GoldHalo", beacon.transform, new Vector3(0f, -0.16f, 0f), new Vector3(0.52f, 0.010f, 0.52f), Quaternion.identity, matGold);
                }
            }
        }

        private static void AddPropPart(PrimitiveType type, string name, Transform parent, Vector3 localPos, Vector3 localScale, Quaternion localRot, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            go.transform.localRotation = localRot;
            go.layer = 0;
            Collider col = go.GetComponent<Collider>();
            if (col != null) Object.DestroyImmediate(col);
            go.GetComponent<Renderer>().sharedMaterial = mat;
        }

        private static Material CreatePropMat(Color baseCol, float smoothness, Color emission)
        {
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            Material m = new Material(urpLit != null ? urpLit : Shader.Find("Standard"));
            m.SetColor("_BaseColor", baseCol);
            m.SetFloat("_Smoothness", smoothness);
            if (emission.maxColorComponent > 0.001f)
            {
                m.SetColor("_EmissionColor", emission);
                m.EnableKeyword("_EMISSION");
            }
            return m;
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
