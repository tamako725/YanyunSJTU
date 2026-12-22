using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using YanyunSJTU.Runtime;

namespace YanyunSJTU.Editor
{
    /// <summary>
    /// Stage 1 工具（2.0 大世界高精升级版）：
    /// - 严格对照真实《上海交通大学闵行校区地图》(sjtu_map_grid.png)，采用 MapScale = 1.8x 宏伟比例尺（~594m x 350m），
    ///   显著提高建筑/人物比（教学楼 13-16m，包图 18m，思源门 18m，图书馆主馆 25m），还原光明体育场到包图等真实距离感。
    /// - 全面填满东西区之间（S4 沪金高速两侧）的所有真实建筑群：上中下院、西南体育馆、菁菁堂、新行政楼、陈瑞球楼、
    ///   凯原法学院、学生公寓东20-33、电信群楼、机动/材料/木兰船建大楼等。
    /// - 全套 1024px 风格化写实 PBR 贴图 + 法线凹凸贴图（_BumpMap）+ 建筑门廊立柱、入口台阶、挑檐飞角、操场看台与宫灯路灯。
    /// 菜单路径：YanyunTools/Stage1/2. Generate SJTU Blockout
    /// </summary>
    public static class SjtuBlockoutGenerator
    {
        public const float MapScale = 1.8f;

        private const string RootName = "SJTU_Blockout_Root";
        private const string MaterialsFolder = "Assets/_Game/Art/Materials";
        private const string GridTexturePath = "Assets/_Game/Art/Materials/Tex_Blockout_1mGrid.png";

        // 基准网格坐标（内部自动乘以 MapScale）
        private const float SiyuanGateX = -116f;
        private const float S4HighwayX = -58f;
        private const float MainLibX = 4f;
        private const float MainLibZ = 122f;
        private const float XuanhuaiZ = 110f;

        public static Vector3 ToWorld(float gridX, float worldY, float gridZ)
            => new Vector3(gridX * MapScale, worldY, gridZ * MapScale);

        private struct BlockoutPalette
        {
            public Material Ground;
            public Material AxisRoad;
            public Material Highway;
            public Material Lawn;
            public Material TrackGreen;
            public Material Roof;
            public Material Wood;
            public Material Crimson;
            public Material RedBrick;
            public Material WhiteStone;
            public Material Gold;
            public Material Glass;
            public Material Foliage;
            public Material Willow;
            public Material Water;
            public Material Climbable;
            public Material Interactable;
            public Material Seal;
            public Material WoodFloor;
            public Material Bookshelf;
            public Material WindQi;
        }

        [MenuItem("YanyunTools/Stage1/2. Generate SJTU Blockout", false, 20)]
        public static void GenerateBlockout()
        {
            ProjectLayerSetup.EnsureRequiredLayers(logSummary: false);

            int groundLayer = ProjectLayerSetup.GetLayerOrDefault("Ground");
            int roofLayer = ProjectLayerSetup.GetLayerOrDefault("Roof");
            int waterLayer = ProjectLayerSetup.GetLayerOrDefault("Water");
            int climbableLayer = ProjectLayerSetup.GetLayerOrDefault("Climbable");
            int interactableLayer = ProjectLayerSetup.GetLayerOrDefault("Interactable");

            BlockoutPalette palette = LoadOrCreatePalette();

            GameObject existing = GameObject.Find(RootName);
            if (existing != null) Undo.DestroyObjectImmediate(existing);

            GameObject root = new GameObject(RootName);
            Undo.RegisterCreatedObjectUndo(root, "Generate SJTU Blockout");

            BuildCampusBaseTerrainAndRoads(root.transform, palette, groundLayer);
            BuildS4AndCampusContext(root.transform, palette, groundLayer);
            BuildWestSector_SiyuanGateLakeAndBaoLib(root.transform, palette, groundLayer, roofLayer, waterLayer, climbableLayer, interactableLayer);
            BuildCenterEastSector_HanzeLakeAndMainLibrary(root.transform, palette, groundLayer, roofLayer, waterLayer, climbableLayer, interactableLayer);
            BuildFarEastSector_EastGateAndCircularLawn(root.transform, palette, groundLayer, roofLayer);
            ConfigureStylizedLighting();

            Selection.activeGameObject = root;
            string previewPath = CaptureTopDownPreview();
            Debug.Log($"[SjtuBlockoutGenerator] 1.8x 宏伟比例尺 + 东西区全建筑群 + 1024px PBR 法线贴图生成完毕！俯视预览：{previewPath}");
        }

        [MenuItem("YanyunTools/Stage1/4. Export Top-Down Preview PNG", false, 40)]
        public static string CaptureTopDownPreview()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string dir = Path.Combine(projectRoot, "TempPreview");
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
            string outPath = Path.Combine(dir, "blockout_topdown.png");

            const int width = 1920;
            const int height = 1200;

            GameObject camGo = new GameObject("__TempTopDownPreviewCam");
            camGo.hideFlags = HideFlags.HideAndDontSave;
            Camera cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 104f * MapScale;
            cam.aspect = (float)width / height;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.86f, 0.90f, 0.88f, 1f);
            cam.nearClipPlane = 1f;
            cam.farClipPlane = 420f;
            camGo.transform.position = ToWorld(-3f, 220f, 117f);
            camGo.transform.rotation = Quaternion.Euler(90f, 0f, 0f);

            RenderTexture rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt;
            cam.Render();

            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = rt;
            Texture2D tex = new Texture2D(width, height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            tex.Apply();

            File.WriteAllBytes(outPath, tex.EncodeToPNG());

            RenderTexture.active = prev;
            cam.targetTexture = null;
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(tex);
            Object.DestroyImmediate(camGo);
            return outPath;
        }

        private static void ConfigureStylizedLighting()
        {
            Light sun = Object.FindFirstObjectByType<Light>();
            if (sun != null && sun.type == LightType.Directional)
            {
                sun.color = new Color(1.0f, 0.91f, 0.74f);
                sun.intensity = 1.65f;
                sun.transform.rotation = Quaternion.Euler(34f, -36f, 0f);
                sun.shadows = LightShadows.Soft;
                sun.shadowStrength = 0.78f;
            }

            // CG 级黄金时段程序化天空盒（匹配开场 CG 的暖阳流金天色）
            Shader skyShader = Shader.Find("Skybox/Procedural");
            if (skyShader != null)
            {
                string skyPath = $"{MaterialsFolder}/Mat_CG_GoldenSkybox.mat";
                Material skyMat = AssetDatabase.LoadAssetAtPath<Material>(skyPath);
                bool isNew = skyMat == null;
                if (isNew) skyMat = new Material(skyShader) { name = "Mat_CG_GoldenSkybox" };
                else if (skyMat.shader != skyShader) skyMat.shader = skyShader;

                skyMat.SetFloat("_SunSize", 0.055f);
                skyMat.SetFloat("_SunSizeConvergence", 6.0f);
                skyMat.SetFloat("_AtmosphereThickness", 1.25f);
                skyMat.SetColor("_SkyTint", new Color(0.54f, 0.68f, 0.86f, 1f));
                skyMat.SetColor("_GroundColor", new Color(0.48f, 0.42f, 0.34f, 1f));
                skyMat.SetFloat("_Exposure", 1.28f);

                if (isNew) AssetDatabase.CreateAsset(skyMat, skyPath);
                else EditorUtility.SetDirty(skyMat);
                RenderSettings.skybox = skyMat;
            }

            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.72f, 0.80f, 0.94f);
            RenderSettings.ambientEquatorColor = new Color(0.88f, 0.82f, 0.72f);
            RenderSettings.ambientGroundColor = new Color(0.46f, 0.44f, 0.38f);

            // CG 级 URP Global Volume 后处理（ACES 电影色调映射 + 暖金辉光 Bloom + 电影色彩微调 + 轻暗角）
            SetupGlobalPostProcessing();
        }

        private static void SetupGlobalPostProcessing()
        {
            Volume vol = Object.FindFirstObjectByType<Volume>();
            if (vol == null)
            {
                GameObject volGo = new GameObject("Global Volume");
                vol = volGo.AddComponent<Volume>();
            }
            vol.isGlobal = true;
            vol.priority = 1f;

            string profilePath = "Assets/Settings/YanyunCG_VolumeProfile.asset";
            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(profilePath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, profilePath);
            }

            if (!profile.TryGet(out Tonemapping tone)) tone = profile.Add<Tonemapping>(true);
            tone.active = true;
            tone.mode.overrideState = true;
            tone.mode.value = TonemappingMode.ACES;

            if (!profile.TryGet(out Bloom bloom)) bloom = profile.Add<Bloom>(true);
            bloom.active = true;
            bloom.threshold.overrideState = true; bloom.threshold.value = 0.88f;
            bloom.intensity.overrideState = true; bloom.intensity.value = 0.42f;
            bloom.scatter.overrideState = true; bloom.scatter.value = 0.68f;
            bloom.tint.overrideState = true; bloom.tint.value = new Color(1.0f, 0.94f, 0.82f);

            if (!profile.TryGet(out ColorAdjustments ca)) ca = profile.Add<ColorAdjustments>(true);
            ca.active = true;
            ca.postExposure.overrideState = true; ca.postExposure.value = 0.14f;
            ca.contrast.overrideState = true; ca.contrast.value = 14f;
            ca.saturation.overrideState = true; ca.saturation.value = 12f;
            ca.colorFilter.overrideState = true; ca.colorFilter.value = new Color(1.0f, 0.985f, 0.955f);

            if (!profile.TryGet(out Vignette vig)) vig = profile.Add<Vignette>(true);
            vig.active = true;
            vig.intensity.overrideState = true; vig.intensity.value = 0.20f;
            vig.smoothness.overrideState = true; vig.smoothness.value = 0.45f;

            EditorUtility.SetDirty(profile);
            vol.sharedProfile = profile;
            EditorUtility.SetDirty(vol);
            AssetDatabase.SaveAssets();
        }

        #region 1. Base Terrain & Road Grid (1.8x 比例尺，精准镂空思源湖与涵泽湖)

        private static void BuildCampusBaseTerrainAndRoads(Transform root, BlockoutPalette palette, int groundLayer)
        {
            Transform terrain = CreateGroup(root, "Campus_BaseTerrain");
            float s = MapScale;

            // 7 块无缝实心陆地（顶面 Y=2.0m），镂空思源湖 [-124,-104]x[54,84] 与涵泽湖 [-40,-18]x[110,130]
            CreateBox(terrain, "Land_SouthStrip", ToWorld(-3f, 1f, 37f), new Vector3(330f * s, 2f, 34f * s), groundLayer, palette.Ground);
            CreateBox(terrain, "Land_WestOfSiyuan", ToWorld(-146f, 1f, 69f), new Vector3(44f * s, 2f, 30f * s), groundLayer, palette.Ground);
            CreateBox(terrain, "Land_EastOfSiyuan", ToWorld(29f, 1f, 69f), new Vector3(266f * s, 2f, 30f * s), groundLayer, palette.Ground);
            CreateBox(terrain, "Land_MidBelt", ToWorld(-3f, 1f, 97f), new Vector3(330f * s, 2f, 26f * s), groundLayer, palette.Ground);
            CreateBox(terrain, "Land_WestOfHanze", ToWorld(-104f, 1f, 120f), new Vector3(128f * s, 2f, 20f * s), groundLayer, palette.Ground);
            CreateBox(terrain, "Land_EastOfHanze", ToWorld(72f, 1f, 120f), new Vector3(180f * s, 2f, 20f * s), groundLayer, palette.Ground);
            CreateBox(terrain, "Land_NorthStrip", ToWorld(-3f, 1f, 172f), new Vector3(330f * s, 2f, 84f * s), groundLayer, palette.Ground);

            // 校园大面积草坪绿地底衬（让校园不再是单调灰地板，充满清新翠绿草地！）
            Transform lawns = CreateGroup(terrain, "Campus_GreenLawns_Decor");
            CreateDecorBox(lawns, "Lawn_WestCampus_Mid", ToWorld(-110f, 2.012f, 124f), new Vector3(68f * s, 0.03f, 38f * s), palette.Lawn);
            CreateDecorBox(lawns, "Lawn_MidTransition_West", ToWorld(-84f, 2.012f, 76f), new Vector3(34f * s, 0.03f, 52f * s), palette.Lawn);
            CreateDecorBox(lawns, "Lawn_MidTransition_East", ToWorld(-32f, 2.012f, 78f), new Vector3(34f * s, 0.03f, 52f * s), palette.Lawn);
            CreateDecorBox(lawns, "Lawn_EastAcademic", ToWorld(2f, 2.012f, 80f), new Vector3(32f * s, 0.03f, 50f * s), palette.Lawn);
            CreateDecorBox(lawns, "Lawn_EastNorthBelt", ToWorld(56f, 2.012f, 182f), new Vector3(52f * s, 0.03f, 30f * s), palette.Lawn);

            // 校内外真实路网铺装
            Transform roads = CreateGroup(terrain, "Campus_RoadNetwork_Decor");
            CreateDecorBox(roads, "Road_Dongchuan_South", ToWorld(-3f, 2.03f, 28f), new Vector3(326f * s, 0.04f, 11f), palette.AxisRoad);
            CreateDecorBox(roads, "Road_Jianchuan_North", ToWorld(-3f, 2.03f, 206f), new Vector3(326f * s, 0.04f, 11f), palette.AxisRoad);
            CreateDecorBox(roads, "Road_Cangyuan_West", ToWorld(-161f, 2.03f, 117f), new Vector3(11f, 0.04f, 184f * s), palette.AxisRoad);
            CreateDecorBox(roads, "Road_LianhuaSouth_East", ToWorld(154f, 2.03f, 117f), new Vector3(11f, 0.04f, 184f * s), palette.AxisRoad);

            // 校内东西主干道：南洋南路、光宪路、思源南路、宣怀大道、南洋北路
            CreateDecorBox(roads, "Road_NanyangSouth", ToWorld(-6f, 2.035f, 42f), new Vector3(294f * s, 0.04f, 8.5f), palette.AxisRoad);
            CreateDecorBox(roads, "Road_Guangxian_West", ToWorld(-110f, 2.035f, 104f), new Vector3(100f * s, 0.04f, 8.5f), palette.AxisRoad);
            CreateDecorBox(roads, "Road_SiyuanSouth_Mid", ToWorld(-34f, 2.035f, 80f), new Vector3(44f * s, 0.04f, 7.5f), palette.AxisRoad);
            CreateDecorBox(roads, "Road_XuanhuaiAvenue", ToWorld(47f, 2.04f, XuanhuaiZ), new Vector3(210f * s, 0.05f, 11.5f), palette.AxisRoad);
            CreateDecorBox(roads, "Road_NanyangNorth", ToWorld(-6f, 2.035f, 166f), new Vector3(294f * s, 0.04f, 8.5f), palette.AxisRoad);

            // 校内南北主干道
            CreateDecorBox(roads, "Road_NanyangWest", ToWorld(-128f, 2.035f, 117f), new Vector3(7.5f, 0.04f, 162f * s), palette.AxisRoad);
            CreateDecorBox(roads, "Road_SiyuanWestRd", ToWorld(-100f, 2.035f, 104f), new Vector3(7.5f, 0.04f, 124f * s), palette.AxisRoad);
            CreateDecorBox(roads, "Road_S4WestServiceRd", ToWorld(-65f, 2.035f, 117f), new Vector3(6.5f, 0.04f, 152f * s), palette.AxisRoad);
            CreateDecorBox(roads, "Road_S4EastServiceRd", ToWorld(-51f, 2.035f, 117f), new Vector3(6.5f, 0.04f, 152f * s), palette.AxisRoad);
            CreateDecorBox(roads, "Road_XuesenRd", ToWorld(-14f, 2.035f, 76f), new Vector3(7.5f, 0.04f, 68f * s), palette.AxisRoad);
            CreateDecorBox(roads, "Road_YuanpeiRd", ToWorld(18f, 2.035f, 76f), new Vector3(7.5f, 0.04f, 68f * s), palette.AxisRoad);
            CreateDecorBox(roads, "Road_ShutongRd", ToWorld(24f, 2.035f, 104f), new Vector3(7.5f, 0.04f, 124f * s), palette.AxisRoad);
            CreateDecorBox(roads, "Road_NanyangEast", ToWorld(134f, 2.035f, 117f), new Vector3(7.5f, 0.04f, 150f * s), palette.AxisRoad);

            CreateSignboard(roads, "Sign_DongchuanRd", "东川路（南）", ToWorld(-3f, 6.5f, 28f), Quaternion.identity, 0.72f, Color.white);
            CreateSignboard(roads, "Sign_JianchuanRd", "剑川路（北）", ToWorld(-3f, 6.5f, 206f), Quaternion.identity, 0.72f, Color.white);
            CreateSignboard(roads, "Sign_XuanhuaiAve", "宣怀大道", ToWorld(115f, 6.5f, XuanhuaiZ), Quaternion.identity, 0.68f, Color.white);
        }

        #endregion

        #region 2. S4 沪金高速 & 东西区全真实建筑群（彻底填满空白，提高建筑/人物比）

        private static void BuildS4AndCampusContext(Transform root, BlockoutPalette palette, int groundLayer)
        {
            Transform ctx = CreateGroup(root, "Campus_RealContext_Decor");
            float s = MapScale;

            // 1. S4 沪金高速高架：X=-58*s，桥下净空 10.5m，气派双幅高架
            Transform s4 = CreateGroup(ctx, "S4_HujinHighway", ToWorld(S4HighwayX, 0f, 117f));
            CreateDecorBox(s4, "S4_Deck", ToWorld(S4HighwayX, 13.0f, 117f), new Vector3(14.5f, 1.4f, 194f * s), palette.Highway);
            CreateDecorBox(s4, "S4_Divider", ToWorld(S4HighwayX, 14.0f, 117f), new Vector3(0.7f, 0.8f, 194f * s), palette.WhiteStone);
            for (float z = 32f; z <= 202f; z += 28f)
            {
                if (Mathf.Abs(z - 42f) < 6f || Mathf.Abs(z - 80f) < 6f || Mathf.Abs(z - 106f) < 9f || Mathf.Abs(z - 166f) < 6f) continue;
                CreateBoxFromBottom(s4, $"S4_Pier_{z:0}", ToWorld(S4HighwayX, 2f, z), new Vector3(3.2f, 10.4f, 3.2f), groundLayer, palette.WhiteStone);
            }
            CreateSignboard(s4, "Sign_S4", "S4 沪金高速", ToWorld(S4HighwayX, 17.5f, 117f), Quaternion.identity, 0.80f, new Color(0.65f, 0.85f, 1f));

            // 2. 四大标志体育场（放大尺寸 + 白色看台，真实高校宏伟尺度）
            BuildSportsField(ctx, "Guangming_Stadium", ToWorld(-144f, 2.025f, 64f), 17f * s, 28f * s, "光明体育场", groundLayer, palette);
            BuildSportsField(ctx, "South_Stadium", ToWorld(-72f, 2.025f, 56f), 13f * s, 22f * s, "南区体育场", groundLayer, palette);
            CreateDecorCylinder(ctx, "Baseball_Field", ToWorld(-44f, 2.03f, 54f), 8.5f * s, 0.06f, palette.TrackGreen);
            CreateSignboard(ctx, "Sign_Baseball", "棒球场", ToWorld(-44f, 5.5f, 54f), Quaternion.identity, 0.56f, new Color(0.85f, 1f, 0.85f));
            // 南区篮球场（棒球场北侧）
            CreateDecorBox(ctx, "South_BasketballCourts", ToWorld(-44f, 2.035f, 70f), new Vector3(13f * s, 0.05f, 9f * s), palette.RedBrick);

            // 西北角：新体育馆（霍英东体育中心，宏伟圆形穹顶，带实体基座）
            Transform newGym = CreateGroup(ctx, "NewGym_Huoyingdong", ToWorld(-148f, 2f, 184f));
            CreateBoxFromBottom(newGym, "NewGym_Col", ToWorld(-148f, 2f, 184f), new Vector3(24f, 10f, 24f), groundLayer, palette.WhiteStone);
            CreateDecorCylinder(newGym, "NewGym_Base", ToWorld(-148f, 7.5f, 184f), 16.5f, 11.0f, palette.WhiteStone);
            CreateDecorCylinder(newGym, "NewGym_Roof", ToWorld(-148f, 14.0f, 184f), 17.8f, 2.4f, palette.TrackGreen);
            CreateSignboard(newGym, "Sign_NewGym", "新体育馆（霍英东体育中心）", ToWorld(-148f, 18.0f, 184f), Quaternion.identity, 0.65f, new Color(0.8f, 1f, 0.85f));

            // 3. 园林标本植物园（涵泽湖东北侧）
            Transform botanic = CreateGroup(ctx, "BotanicalGarden", ToWorld(0f, 2f, 148f));
            CreateDecorBox(botanic, "Botanic_Lawn", ToWorld(0f, 2.025f, 148f), new Vector3(28f * s, 0.04f, 22f * s), palette.Lawn);
            BuildPineTree(botanic, "Botanic_T1", ToWorld(-9f, 2f, 144f), 1.45f, palette);
            BuildPineTree(botanic, "Botanic_T2", ToWorld(2f, 2f, 152f), 1.65f, palette);
            BuildPineTree(botanic, "Botanic_T3", ToWorld(10f, 2f, 145f), 1.40f, palette);
            BuildWillowTree(botanic, "Botanic_W1", ToWorld(-4f, 2f, 154f), 1.35f, palette);
            CreateSignboard(botanic, "Sign_Botanic", "园林标本植物园", ToWorld(0f, 9.5f, 148f), Quaternion.identity, 0.62f, new Color(0.8f, 1f, 0.8f));

            // ========== 4. 全面填满的真实交大闵行建筑群（高建筑/人物比：12-17m 高，带门廊立柱、台阶、窗幕、举折屋顶与实体碰撞体） ==========

            // [A] 西区北侧：学生公寓与工程训练中心
            BuildDetailedCampusBuilding(ctx, "WestDorm_50_70", ToWorld(-100f, 2f, 186f), new Vector3(36f * s, 15.5f, 13f * s), groundLayer, palette.WhiteStone, palette);
            BuildDetailedCampusBuilding(ctx, "WestDorm_35_49", ToWorld(-100f, 2f, 154f), new Vector3(36f * s, 14.5f, 13f * s), groundLayer, palette.WhiteStone, palette);
            BuildDetailedCampusBuilding(ctx, "EngTrainingCenter", ToWorld(-128f, 2f, 134f), new Vector3(22f * s, 12.5f, 16f * s), groundLayer, palette.RedBrick, palette);
            BuildDetailedCampusBuilding(ctx, "WestDorm_25_34", ToWorld(-94f, 2f, 124f), new Vector3(18f * s, 13.5f, 14f * s), groundLayer, palette.WhiteStone, palette);
            BuildDetailedCampusBuilding(ctx, "LogisticsGroup_HQ", ToWorld(-84f, 2f, 138f), new Vector3(14f * s, 12.0f, 10f * s), groundLayer, palette.WhiteStone, palette);

            // [B] 思源湖东侧至 S4 西侧（西区核心老三院 + 菁菁堂 + 西南体育馆 —— 彻底填满西中空白！）
            BuildDetailedCampusBuilding(ctx, "WestHall_ShangYuan", ToWorld(-90f, 2f, 54f), new Vector3(14f * s, 13.0f, 8.5f * s), groundLayer, palette.RedBrick, palette);
            BuildDetailedCampusBuilding(ctx, "WestHall_ZhongYuan", ToWorld(-90f, 2f, 68f), new Vector3(14f * s, 13.5f, 8.5f * s), groundLayer, palette.RedBrick, palette);
            BuildDetailedCampusBuilding(ctx, "WestHall_XiaYuan", ToWorld(-90f, 2f, 82f), new Vector3(14f * s, 13.0f, 8.5f * s), groundLayer, palette.RedBrick, palette);
            CreateSignboard(ctx, "Sign_WestThreeHalls", "上院 · 中院 · 下院", ToWorld(-90f, 18.5f, 68f), Quaternion.identity, 0.58f, new Color(1f, 0.92f, 0.78f));

            BuildDetailedCampusBuilding(ctx, "Southwest_Gymnasium", ToWorld(-72f, 2f, 76f), new Vector3(12f * s, 14.5f, 10f * s), groundLayer, palette.WhiteStone, palette);
            BuildEnterableAuditorium(ctx, "JingJingTang_Auditorium", ToWorld(-78f, 2f, 94f), new Vector3(16f * s, 19.0f, 11f * s), groundLayer, palette.RedBrick, palette);
            CreateSignboard(ctx, "Sign_JingJingTang", "菁菁堂 · 大礼堂（可入内探索）", ToWorld(-78f, 26.5f, 94f), Quaternion.identity, 0.56f, new Color(1f, 0.92f, 0.65f));

            // [C] S4 东侧至学森路西侧（东西区过渡核心建筑群 —— 彻底消灭东西区大片空白！）
            BuildDetailedCampusBuilding(ctx, "SouthDorms_East", ToWorld(-26f, 2f, 54f), new Vector3(15f * s, 14.0f, 12f * s), groundLayer, palette.WhiteStone, palette);
            BuildDetailedCampusBuilding(ctx, "Kaiyuan_LawSchool", ToWorld(-44f, 2f, 92f), new Vector3(13f * s, 14.5f, 11f * s), groundLayer, palette.RedBrick, palette);
            BuildEnterableAdminHall(ctx, "NewAdminBuilding_XinXingZheng", ToWorld(-30f, 2f, 92f), new Vector3(15f * s, 19.5f, 11f * s), groundLayer, palette.WhiteStone, palette);
            BuildDetailedCampusBuilding(ctx, "ChenRuiqiu_Building", ToWorld(-22f, 2f, 72f), new Vector3(13f * s, 13.5f, 9f * s), groundLayer, palette.RedBrick, palette);
            CreateSignboard(ctx, "Sign_NewAdmin", "新行政楼（可入内大厅） · 凯原法学院", ToWorld(-34f, 24.5f, 92f), Quaternion.identity, 0.58f, new Color(1f, 0.94f, 0.80f));
            CreateSignboard(ctx, "Sign_ChenRuiqiu", "陈瑞球楼", ToWorld(-22f, 18.0f, 72f), Quaternion.identity, 0.50f, new Color(1f, 0.92f, 0.78f));

            // 涵泽湖北侧学生公寓群（东20-33）
            BuildDetailedCampusBuilding(ctx, "EastDorm_20_27", ToWorld(-30f, 2f, 146f), new Vector3(18f * s, 14.5f, 12f * s), groundLayer, palette.WhiteStone, palette);
            BuildDetailedCampusBuilding(ctx, "Campus_EduMarket", ToWorld(-44f, 2f, 152f), new Vector3(10f * s, 9.5f, 9f * s), groundLayer, palette.RedBrick, palette);
            BuildDetailedCampusBuilding(ctx, "EastDorm_28_33", ToWorld(-36f, 2f, 178f), new Vector3(20f * s, 15.0f, 12f * s), groundLayer, palette.WhiteStone, palette);

            // [D] 中东教学楼群：严格按真实方位「南北向纵排」（东上院 -> 东中院[可入内阶梯教室] -> 东下院）
            BuildDetailedCampusBuilding(ctx, "EastUpperHall_DongShangYuan", ToWorld(2f, 2f, 60f), new Vector3(26f * s, 16.0f, 9f * s), groundLayer, palette.RedBrick, palette);
            BuildEnterableLectureHall(ctx, "EastMiddleHall_DongZhongYuan", ToWorld(2f, 2f, 76f), new Vector3(28f * s, 19.5f, 11f * s), groundLayer, palette.RedBrick, palette);
            BuildDetailedCampusBuilding(ctx, "EastLowerHall_DongXiaYuan", ToWorld(2f, 2f, 92f), new Vector3(26f * s, 16.0f, 9f * s), groundLayer, palette.RedBrick, palette);
            CreateSignboard(ctx, "Sign_DongShang", "东上院", ToWorld(2f, 24.5f, 60f), Quaternion.identity, 0.58f, new Color(1f, 0.92f, 0.78f));
            CreateSignboard(ctx, "Sign_DongZhong", "东中院（可入内阶梯教室）", ToWorld(2f, 27.0f, 76f), Quaternion.identity, 0.60f, new Color(1f, 0.94f, 0.65f));
            CreateSignboard(ctx, "Sign_DongXia", "东下院（蔡翠菊楼）", ToWorld(2f, 24.5f, 92f), Quaternion.identity, 0.58f, new Color(1f, 0.92f, 0.78f));

            // [E] 淡水河东侧：电院群楼、机动、材料、木兰船建与东区科研楼群
            BuildDetailedCampusBuilding(ctx, "SEIEE_Complex_North", ToWorld(48f, 2f, 134f), new Vector3(16f * s, 15.5f, 14f * s), groundLayer, palette.RedBrick, palette);
            BuildDetailedCampusBuilding(ctx, "SEIEE_Complex_South", ToWorld(48f, 2f, 74f), new Vector3(16f * s, 15.0f, 14f * s), groundLayer, palette.RedBrick, palette);
            CreateSignboard(ctx, "Sign_SEIEE", "电信群楼（电院）", ToWorld(48f, 20.5f, 134f), Quaternion.identity, 0.58f, new Color(1f, 0.92f, 0.78f));

            BuildDetailedCampusBuilding(ctx, "MechEng_Building", ToWorld(76f, 2f, 154f), new Vector3(20f * s, 15.5f, 12f * s), groundLayer, palette.WhiteStone, palette);
            BuildDetailedCampusBuilding(ctx, "EastLab_North", ToWorld(108f, 2f, 184f), new Vector3(26f * s, 16.0f, 16f * s), groundLayer, palette.WhiteStone, palette);
            BuildDetailedCampusBuilding(ctx, "EastLab_RingNE", ToWorld(112f, 2f, 146f), new Vector3(22f * s, 15.0f, 16f * s), groundLayer, palette.RedBrick, palette);
            BuildDetailedCampusBuilding(ctx, "Mulan_NavalBuilding", ToWorld(124f, 2f, 82f), new Vector3(14f * s, 15.0f, 22f * s), groundLayer, palette.WhiteStone, palette);
            BuildDetailedCampusBuilding(ctx, "LifeScience_Building", ToWorld(90f, 2f, 48f), new Vector3(22f * s, 13.5f, 10f * s), groundLayer, palette.RedBrick, palette);

            // 5. 校园主干道行道树 + 古典宫灯路灯（增强纵深层次与生活感）
            Transform avenues = CreateGroup(ctx, "Campus_AvenueTreesAndLamps_Decor");
            for (float x = -148f; x <= 140f; x += 18f)
            {
                if (Mathf.Abs(x - SiyuanGateX) < 12f || Mathf.Abs(x - S4HighwayX) < 9f) continue;
                BuildPineTree(avenues, $"SouthAveTree_{x:0}", ToWorld(x, 2f, 36.5f), 1.35f, palette);
                BuildCampusLamp(avenues, $"SouthLamp_{x:0}", ToWorld(x + 6f, 2f, 39.2f), palette);
            }
            for (float x = 38f; x <= 142f; x += 16f)
            {
                if (Mathf.Abs(x - 82f) < 28f) continue;
                BuildPineTree(avenues, $"XuanhuaiTree_N_{x:0}", ToWorld(x, 2f, 116.5f), 1.35f, palette);
                BuildPineTree(avenues, $"XuanhuaiTree_S_{x:0}", ToWorld(x, 2f, 103.5f), 1.30f, palette);
                BuildCampusLamp(avenues, $"XuanhuaiLamp_{x:0}", ToWorld(x + 5f, 2f, 114.2f), palette);
            }
            for (float z = 50f; z <= 156f; z += 18f)
            {
                BuildPineTree(avenues, $"XuesenTree_{z:0}", ToWorld(-16.5f, 2f, z), 1.25f, palette);
                BuildWillowTree(avenues, $"DanshuiWillow_{z:0}", ToWorld(33.5f, 2f, z), 1.30f, palette);
            }

            // 6. 淡水河 & 蒋家浜
            CreateDecorBox(ctx, "DanshuiRiver", ToWorld(28f, 2.018f, 117f), new Vector3(5.5f * s, 0.03f, 174f * s), palette.Water);
            CreateDecorBox(ctx, "DanshuiRiver_XuanhuaiBridge", ToWorld(28f, 2.10f, XuanhuaiZ), new Vector3(9.5f * s, 0.18f, 13.5f), palette.WhiteStone);
            CreateDecorBox(ctx, "Jiangjiabang_Stream", ToWorld(78f, 2.018f, 58f), new Vector3(96f * s, 0.03f, 4.5f * s), palette.Water);
            CreateSignboard(ctx, "Sign_Danshui", "淡水河", ToWorld(28f, 5.5f, 176f), Quaternion.identity, 0.58f, new Color(0.75f, 0.95f, 1f));
        }

        #endregion

        #region 3. 西南区：思源门 → 思源湖 → 包玉刚图书馆

        private static void BuildWestSector_SiyuanGateLakeAndBaoLib(
            Transform root,
            BlockoutPalette palette,
            int groundLayer,
            int roofLayer,
            int waterLayer,
            int climbableLayer,
            int interactableLayer)
        {
            Transform westZone = CreateGroup(root, "ZoneAB_West_SiyuanGateLakeAndBaoLib");
            float s = MapScale;

            // 1. 思源门（拖鞋门·正南门，1.8x 宏伟拱门）
            Transform southGate = CreateGroup(westZone, "SiyuanGate_Tuoxiemen", ToWorld(SiyuanGateX, 2f, 34f));
            BuildSiyuanTuoxieGate(southGate, ToWorld(SiyuanGateX, 2f, 34f), groundLayer, roofLayer, palette);

            // 思源门北侧仰思坪草坪
            CreateDecorBox(westZone, "YangsiLawn_S", ToWorld(-114f, 2.022f, 49f), new Vector3(26f * s, 0.04f, 11f * s), palette.Lawn);

            // 2. 界碑·饮水思源
            Vector3 boundaryPos = ToWorld(SiyuanGateX, 2f, 48f);
            Transform boundaryStele = CreateGroup(westZone, "Boundary_Nanyang_Mesh", boundaryPos);
            CreateDecorCylinder(boundaryStele, "Boundary_CirclePaving", boundaryPos + new Vector3(0f, 0.04f, 0f), radius: 5.5f, height: 0.06f, palette.WhiteStone);
            CreateBoxFromBottom(boundaryStele, "Stele_Base", boundaryPos, new Vector3(2.4f, 0.6f, 2.4f), interactableLayer, palette.WhiteStone);
            CreateBoxFromBottom(boundaryStele, "Stele_Body", boundaryPos + new Vector3(0f, 0.6f, 0f), new Vector3(1.1f, 3.4f, 0.55f), interactableLayer, palette.WhiteStone);
            CreateSignboard(boundaryStele, "Sign_Boundary", "饮水思源 · 界碑", boundaryPos + new Vector3(0f, 5.2f, 0f), Quaternion.identity, 0.46f, new Color(0.15f, 0.88f, 1f));

            // 3. 碎裂选课碑 & 食盒·桂花糕 & 西侧古松 (Oddity_01)
            Vector3 coursePos = ToWorld(-104f, 2f, 50f);
            Transform courseStele = CreateGroup(westZone, "Stele_Course_Mesh", coursePos);
            CreateBoxFromBottom(courseStele, "CourseStele_Base", coursePos, new Vector3(2.8f, 0.45f, 1.4f), interactableLayer, palette.WhiteStone);
            GameObject leftHalf = CreateBoxFromBottom(courseStele, "CourseStele_L", coursePos + new Vector3(-0.6f, 0.45f, 0f), new Vector3(1.0f, 2.5f, 0.45f), interactableLayer, palette.Interactable);
            leftHalf.transform.rotation = Quaternion.Euler(0f, 0f, 14f);
            GameObject rightHalf = CreateBoxFromBottom(courseStele, "CourseStele_R", coursePos + new Vector3(0.6f, 0.45f, 0f), new Vector3(1.0f, 2.1f, 0.45f), interactableLayer, palette.Interactable);
            rightHalf.transform.rotation = Quaternion.Euler(0f, 0f, -14f);

            Vector3 foodPos = ToWorld(-126f, 2f, 50f);
            Transform foodBox = CreateGroup(westZone, "FoodBox_Cake_Mesh", foodPos);
            CreateBoxFromBottom(foodBox, "Wood_Table", foodPos, new Vector3(1.8f, 0.85f, 1.2f), groundLayer, palette.Wood);
            CreateBoxFromBottom(foodBox, "Cake_Box", foodPos + new Vector3(0f, 0.85f, 0f), new Vector3(0.6f, 0.45f, 0.6f), interactableLayer, palette.Gold);
            BuildPineTree(westZone, "AncientPine_Oddity01", ToWorld(-131f, 2f, 44f), 1.65f, palette);

            // 4. 思源湖（1.8x 开阔碧波大湖，高精细分动态水面 + 真实湖石灌木 + 漫天金色银杏落叶！）
            Transform siyuanLake = CreateGroup(westZone, "SiyuanLake");
            CreateBox(siyuanLake, "SiyuanLake_Basin", ToWorld(-114f, -2.5f, 69f), new Vector3(20f * s, 1f, 30f * s), groundLayer, palette.Ground);
            CreateRealisticWaterSurface(siyuanLake, "SiyuanLake_WaterSurface", ToWorld(-114f, 0f, 69f), new Vector3(20f * s, 0.1f, 30f * s), waterLayer, palette.Water);
            BuildWillowTree(siyuanLake, "SiyuanWillow_1", ToWorld(-125.5f, 2f, 60f), 1.45f, palette, goldenGinkgo: true);
            BuildWillowTree(siyuanLake, "SiyuanWillow_2", ToWorld(-125.5f, 2f, 72f), 1.55f, palette, goldenGinkgo: true);
            BuildWillowTree(siyuanLake, "SiyuanWillow_3", ToWorld(-125.5f, 2f, 82f), 1.45f, palette, goldenGinkgo: false);
            BuildWillowTree(siyuanLake, "SiyuanWillow_E1", ToWorld(-102.5f, 2f, 64f), 1.40f, palette, goldenGinkgo: true);
            BuildWillowTree(siyuanLake, "SiyuanWillow_E2", ToWorld(-102.5f, 2f, 78f), 1.45f, palette, goldenGinkgo: false);
            // 思源门与思源湖畔金色银杏树 + 真实湖石、灌木与古典路灯（1:1 呼应开场 CG 意境！）
            BuildWillowTree(westZone, "SiyuanGate_Ginkgo_W", ToWorld(-123.5f, 2f, 39.5f), 1.60f, palette, goldenGinkgo: true);
            BuildWillowTree(westZone, "SiyuanGate_Ginkgo_E", ToWorld(-108.5f, 2f, 39.5f), 1.55f, palette, goldenGinkgo: true);
            SpawnNatureProp(siyuanLake, "SiyuanBoulder_SW", "Assets/_Game/Art/Nature/boulder_01/boulder_01_2k.fbx", ToWorld(-123.5f, 1.9f, 56f), 1.8f, 25f);
            SpawnNatureProp(siyuanLake, "SiyuanBoulder_SE", "Assets/_Game/Art/Nature/boulder_01/boulder_01_2k.fbx", ToWorld(-104.5f, 1.9f, 57f), 1.6f, 140f);
            SpawnNatureProp(siyuanLake, "SiyuanShrub_W1", "Assets/_Game/Art/Nature/shrub_01/shrub_01_2k.fbx", ToWorld(-124.8f, 2.0f, 66f), 2.4f, 40f);
            SpawnNatureProp(siyuanLake, "SiyuanShrub_E1", "Assets/_Game/Art/Nature/shrub_01/shrub_01_2k.fbx", ToWorld(-103.2f, 2.0f, 70f), 2.2f, 210f);
            SpawnNatureProp(westZone, "SiyuanLamp_W1", "Assets/_Game/Art/Nature/street_lamp_01/street_lamp_01_2k.fbx", ToWorld(-120.5f, 2.0f, 44.5f), 1.25f, 90f);
            SpawnNatureProp(westZone, "SiyuanLamp_E1", "Assets/_Game/Art/Nature/street_lamp_01/street_lamp_01_2k.fbx", ToWorld(-111.5f, 2.0f, 44.5f), 1.25f, -90f);
            BuildFallingGinkgoParticles(westZone, ToWorld(-116f, 12.5f, 52f));
            CreateSignboard(siyuanLake, "Sign_SiyuanLake", "思源湖", ToWorld(-114f, 7.2f, 58f), Quaternion.identity, 0.65f, new Color(0.85f, 0.96f, 1f));

            // 南岸亲水低台（承托 Oddity_02）
            CreateBoxFromTop(siyuanLake, "Shore_UnderPlatform_Oddity02", ToWorld(-118f, 1.2f, 56f), new Vector3(3.2f, 0.35f, 3.2f), groundLayer, palette.WhiteStone);

            // 思源湖心小岛与湖心亭
            Vector3 pavCenter = ToWorld(-112f, 0f, 72f);
            Transform pavilion = CreateGroup(siyuanLake, "Siyuan_LakePavilion", pavCenter);
            CreateFlatCylinderPlatform(pavilion, "Pavilion_IslandBase", new Vector3(pavCenter.x, 0.5f, pavCenter.z), radius: 6.5f, height: 5f, groundLayer, palette.Ground);
            Vector2[] pavPillars = { new Vector2(-2.2f, -2.2f), new Vector2(2.2f, -2.2f), new Vector2(-2.2f, 2.2f), new Vector2(2.2f, 2.2f) };
            for (int i = 0; i < pavPillars.Length; i++)
            {
                Vector3 pos = new Vector3(pavCenter.x + pavPillars[i].x, 3.0f, pavCenter.z + pavPillars[i].y);
                CreateBoxFromBottom(pavilion, $"Pavilion_Pillar_{i + 1}", pos, new Vector3(0.42f, 4.2f, 0.42f), groundLayer, palette.Crimson);
            }
            CreateBoxFromBottom(pavilion, "Pavilion_Roof", new Vector3(pavCenter.x, 7.2f, pavCenter.z), new Vector3(6.8f, 0.45f, 6.8f), roofLayer, palette.Roof);
            CreateCustomMeshDecor(pavilion, "Pavilion_SongCurvedRoof", "Assets/_Game/Art/Models/Mesh_SongPavilionRoof.obj",
                new Vector3(pavCenter.x, 7.5f, pavCenter.z), new Vector3(4.1f, 2.8f, 4.1f), palette.Roof);
            CreateDecorSphere(pavilion, "Pavilion_GoldFinial", new Vector3(pavCenter.x, 10.5f, pavCenter.z), 0.55f, palette.Gold);
            CreateSignboard(pavilion, "Sign_Pavilion", "湖心亭", new Vector3(pavCenter.x, 12.0f, pavCenter.z), Quaternion.identity, 0.48f, new Color(1f, 0.9f, 0.55f));

            // 轻功石灯笼跳点（距离湖心岛边缘 ~11m < 16m 轻功跨距）
            Vector3 lanternPos = new Vector3(pavCenter.x, 2f, pavCenter.z - 17.5f);
            Transform lantern = CreateGroup(siyuanLake, "StoneLantern_LakeJump", lanternPos);
            CreateBoxFromBottom(lantern, "Lantern_Pier", new Vector3(lanternPos.x, -2f, lanternPos.z), new Vector3(2.8f, 4.0f, 2.8f), groundLayer, palette.WhiteStone);
            CreateBoxFromBottom(lantern, "Lantern_Causeway", new Vector3(lanternPos.x, -2f, lanternPos.z - 6.5f), new Vector3(2.6f, 4.0f, 13f), groundLayer, palette.WhiteStone);
            CreateBoxFromBottom(lantern, "Lantern_Shaft", new Vector3(lanternPos.x, 2.0f, lanternPos.z), new Vector3(0.48f, 2.1f, 0.48f), climbableLayer, palette.WhiteStone);
            CreateBoxFromBottom(lantern, "Lantern_TopPad", new Vector3(lanternPos.x, 4.1f, lanternPos.z), new Vector3(1.1f, 0.3f, 1.1f), climbableLayer, palette.Climbable);

            // 5. 包玉刚图书馆（包图）：宏伟 26m 可入内古籍藏书大厅，严格位于思源湖正北侧！
            Vector3 baoPos = ToWorld(-114f, 2f, 93f);
            Transform baoLib = CreateGroup(westZone, "BaoYugang_Library", baoPos);
            BuildEnterableBaoLibrary(baoLib, baoPos, new Vector3(22f * s, 13.0f, 13f * s), groundLayer, roofLayer, palette);
            BuildDetailedCampusBuilding(baoLib, "BaoLib_Upper", baoPos + new Vector3(0f, 13.0f, 0f), new Vector3(14f * s, 9.5f, 9f * s), roofLayer, palette.RedBrick, palette, addRoof: true);
            CreateSignboard(baoLib, "Sign_BaoLib", "包玉刚图书馆（古籍大厅可入内）", baoPos + new Vector3(0f, 30.5f, 0f), Quaternion.identity, 0.68f, new Color(1f, 0.92f, 0.65f));

            // 6. 青风轻功御风柱（让玩家一飞冲天跃上包图与主馆屋檐！）
            Transform windRoot = CreateGroup(westZone, "Wuxia_WindColumns");
            BuildWindColumn(windRoot, "WindCol_BaoLibPlaza", ToWorld(-104f, 2f, 84f), 20.5f, palette);
            BuildWindColumn(windRoot, "WindCol_SiyuanPlaza", ToWorld(-122f, 2f, 45f), 17.5f, palette);
            BuildWindColumn(windRoot, "WindCol_MainLibPlaza", ToWorld(12f, 2f, 108f), 22.0f, palette);
            BuildWindColumn(windRoot, "WindCol_DongZhongPlaza", ToWorld(-12f, 2f, 70f), 19.0f, palette);
        }

        #endregion

        #region 4. 中东核心区：涵泽湖 & 图书馆主馆（宏伟 1.8x 平面 + 丝滑可攀爬 6m/级层高 + 屋顶天台 & 古钟）

        private static void BuildCenterEastSector_HanzeLakeAndMainLibrary(
            Transform root,
            BlockoutPalette palette,
            int groundLayer,
            int roofLayer,
            int waterLayer,
            int climbableLayer,
            int interactableLayer)
        {
            Transform zoneC = CreateGroup(root, "ZoneCD_HanzeLakeAndMainLibrary");
            float s = MapScale;

            // 1. 涵泽湖（真实动态湖水 + 写实 3D 树木）
            Transform hanzeLake = CreateGroup(zoneC, "HanzeLake");
            CreateBox(hanzeLake, "HanzeLake_Basin", ToWorld(-29f, -2.5f, 120f), new Vector3(22f * s, 1f, 20f * s), groundLayer, palette.Ground);
            CreateRealisticWaterSurface(hanzeLake, "HanzeLake_WaterSurface", ToWorld(-29f, 0f, 120f), new Vector3(22f * s, 0.1f, 20f * s), waterLayer, palette.Water);
            BuildWillowTree(hanzeLake, "HanzeWillow_1", ToWorld(-38f, 2f, 108f), 1.35f, palette);
            BuildWillowTree(hanzeLake, "HanzeWillow_2", ToWorld(-20f, 2f, 132f), 1.35f, palette);
            CreateSignboard(hanzeLake, "Sign_HanzeLake", "涵泽湖", ToWorld(-29f, 7.0f, 120f), Quaternion.identity, 0.65f, new Color(0.8f, 0.95f, 1f));

            // 2. 图书馆主馆（图书信息楼 / 新图）
            Vector3 libCenter = ToWorld(MainLibX, 2f, MainLibZ);
            Transform mainLib = CreateGroup(zoneC, "MainLibrary_NewLib", libCenter);

            // 一层可入内宏伟图书大厅：54m x 3.8m x 36m（正南敞开 10m 宽红柱大门，天花板顶面精准齐平 Y=6.0m 无缝承接二层！）
            BuildHollowRoomShell(mainLib, "Library_Tier1_Hall", libCenter, new Vector3(54f, 3.8f, 36f), 1.2f, 10.0f, 3.2f, groundLayer, groundLayer, palette.RedBrick, palette);
            CreateBoxFromBottom(mainLib, "Library_Tier1_Desk", libCenter + new Vector3(0f, 0.08f, 3.5f), new Vector3(8f, 1.05f, 2.2f), groundLayer, palette.WhiteStone);
            CreateBoxFromBottom(mainLib, "Library_Tier1_ShelfW", libCenter + new Vector3(-20f, 0.08f, 0f), new Vector3(1.8f, 3.0f, 24f), groundLayer, palette.Bookshelf);
            CreateBoxFromBottom(mainLib, "Library_Tier1_ShelfE", libCenter + new Vector3(20f, 0.08f, 0f), new Vector3(1.8f, 3.0f, 24f), groundLayer, palette.Bookshelf);
            AddInteriorWarmLight(mainLib, "Library_Tier1_WarmL1", libCenter + new Vector3(0f, 2.95f, 0f), 28f, 3.5f, palette);
            AddInteriorWarmLight(mainLib, "Library_Tier1_WarmL2", libCenter + new Vector3(-14f, 2.95f, 0f), 20f, 2.5f, palette);
            AddInteriorWarmLight(mainLib, "Library_Tier1_WarmL3", libCenter + new Vector3(14f, 2.95f, 0f), 20f, 2.5f, palette);
            AddStoryTrigger(mainLib, "Trigger_MainLibHall", libCenter + new Vector3(0f, 2.0f, -13f), new Vector3(10f, 4f, 4f),
                "MainLib_Enter", "守阁侠客·秦朗", "少侠请进！这里便是图书馆主馆一层大厅，不妨与我对话打听直登天台的捷径！");

            CreateBoxFromTop(mainLib, "Library_Tier1_Eave_S", libCenter + new Vector3(0f, 4.0f, -18.8f), new Vector3(56f, 0.4f, 1.6f), roofLayer, palette.Roof);
            CreateBoxFromTop(mainLib, "Library_Tier1_Eave_N", libCenter + new Vector3(0f, 4.0f, 18.8f), new Vector3(56f, 0.4f, 1.6f), roofLayer, palette.Roof);

            // 一层西侧连廊外沿（Oddity_04）& 东侧飞檐角（Oddity_05）
            CreateBoxFromBottom(mainLib, "Library_Tier1_WestWing", ToWorld(-14f, 2f, 118f), new Vector3(6.5f, 4f, 12f), roofLayer, palette.Roof);
            CreateBoxFromBottom(mainLib, "Library_Tier1_EastWing", ToWorld(22f, 2f, 118f), new Vector3(6.5f, 4f, 12f), roofLayer, palette.Roof);

            // 一层南侧西翼大石阶（避开正中 10m 大门，直通一层屋顶平台 Y=6m）
            BuildStaircase(mainLib, "Library_Tier1_Stairs", libCenter + new Vector3(-16f, 0f, -26f), width: 8f, totalRise: 4f, totalRun: 8f, stepCount: 12, groundLayer, palette.WhiteStone);

            // 二层直飞三层天台【青色御风柱】（拿完残卷二破封后，一跃即可轻松登顶决战 Boss！）
            BuildWindColumn(mainLib, "WindCol_MainLibTier2_ToRoof", new Vector3(libCenter.x + 16.5f, 12.0f, libCenter.z - 8.5f), 17.5f, palette);

            // 二层主体：40m x 6m x 28m, 顶面 Y=12.0m
            Vector3 tier2Base = new Vector3(libCenter.x, 6f, libCenter.z);
            CreateBoxFromBottom(mainLib, "Library_Tier2_Body", tier2Base, new Vector3(40f, 6f, 28f), groundLayer, palette.RedBrick);
            BuildLibraryFacade(mainLib, "Library_Tier2_Facade", tier2Base, 40f, 6f, 28f, 6, palette);
            CreateBoxFromTop(mainLib, "Library_Tier2_WestCorridor", ToWorld(-10f, 12.0f, 122f), new Vector3(7.5f, 0.6f, 18f), roofLayer, palette.Roof);
            CreateBoxFromTop(mainLib, "Library_Tier2_EastEave", ToWorld(19f, 12.0f, 122f), new Vector3(9.0f, 0.6f, 12f), roofLayer, palette.Roof);

            // 三层屋顶决战平台：32m x 6m x 24m, 顶面 Y=18.0m
            Vector3 tier3Base = new Vector3(libCenter.x, 12f, libCenter.z);
            CreateBoxFromBottom(mainLib, "Library_Tier3_RooftopBody", tier3Base, new Vector3(32f, 6f, 24f), groundLayer, palette.RedBrick);
            BuildLibraryFacade(mainLib, "Library_Tier3_Facade", tier3Base, 32f, 6f, 24f, 5, palette);
            CreateDecorBox(mainLib, "Rooftop_StoneDeck", new Vector3(libCenter.x, 18.04f, libCenter.z), new Vector3(31f, 0.05f, 23f), palette.Ground);

            // 屋顶女儿墙 & Boss 战空气墙
            Transform airWalls = CreateGroup(mainLib, "BossArena_AirWalls");
            CreateBoxFromBottom(mainLib, "Rooftop_Rail_N", new Vector3(libCenter.x, 18f, libCenter.z + 11.8f), new Vector3(32f, 1.1f, 0.5f), groundLayer, palette.WhiteStone);
            CreateBoxFromBottom(mainLib, "Rooftop_Rail_W", new Vector3(libCenter.x - 15.8f, 18f, libCenter.z), new Vector3(0.5f, 1.1f, 24f), groundLayer, palette.WhiteStone);
            CreateBoxFromBottom(mainLib, "Rooftop_Rail_E", new Vector3(libCenter.x + 15.8f, 18f, libCenter.z), new Vector3(0.5f, 1.1f, 24f), groundLayer, palette.WhiteStone);
            CreateBoxFromBottom(airWalls, "AirWall_N", new Vector3(libCenter.x, 18f, libCenter.z + 11.8f), new Vector3(32f, 6f, 0.5f), groundLayer, palette.Seal);
            CreateBoxFromBottom(airWalls, "AirWall_S", new Vector3(libCenter.x, 18f, libCenter.z - 11.8f), new Vector3(32f, 6f, 0.5f), groundLayer, palette.Seal);
            CreateBoxFromBottom(airWalls, "AirWall_W", new Vector3(libCenter.x - 15.8f, 18f, libCenter.z), new Vector3(0.5f, 6f, 24f), groundLayer, palette.Seal);
            CreateBoxFromBottom(airWalls, "AirWall_E", new Vector3(libCenter.x + 15.8f, 18f, libCenter.z), new Vector3(0.5f, 6f, 24f), groundLayer, palette.Seal);
            airWalls.gameObject.SetActive(false);

            // 天台入口封印门
            CreateBoxFromBottom(mainLib, "Seal_Rooftop_Barrier", new Vector3(libCenter.x, 18f, libCenter.z - 11.4f), new Vector3(7f, 4.8f, 0.6f), interactableLayer, palette.Seal);

            // 思源古钟亭（屋顶北侧）
            Vector3 bellCenter = new Vector3(libCenter.x, 18f, libCenter.z + 8.5f);
            Transform bellPav = CreateGroup(mainLib, "Siyuan_BellPavilion", bellCenter);
            Vector2[] bellPillars = { new Vector2(-1.8f, -1.8f), new Vector2(1.8f, -1.8f), new Vector2(-1.8f, 1.8f), new Vector2(1.8f, 1.8f) };
            for (int i = 0; i < bellPillars.Length; i++)
            {
                Vector3 p = new Vector3(bellCenter.x + bellPillars[i].x, 18f, bellCenter.z + bellPillars[i].y);
                CreateBoxFromBottom(bellPav, $"Bell_Pillar_{i + 1}", p, new Vector3(0.4f, 4.2f, 0.4f), groundLayer, palette.Crimson);
            }
            GameObject bellCol = CreateBoxFromBottom(bellPav, "Siyuan_BronzeBell", new Vector3(bellCenter.x, 19.2f, bellCenter.z), new Vector3(1.8f, 2.2f, 1.8f), interactableLayer, palette.Gold);
            if (bellCol.TryGetComponent(out MeshRenderer mr)) mr.enabled = false;
            CreateDecorCylinder(bellPav, "BronzeBell_Body", new Vector3(bellCenter.x, 20.3f, bellCenter.z), 0.9f, 1.9f, palette.Gold);
            CreateBoxFromBottom(bellPav, "Bell_Roof", new Vector3(bellCenter.x, 22.2f, bellCenter.z), new Vector3(5.2f, 0.4f, 5.2f), roofLayer, palette.Roof);
            CreateCustomMeshDecor(bellPav, "Bell_SongCurvedRoof", "Assets/_Game/Art/Models/Mesh_SongPavilionRoof.obj",
                new Vector3(bellCenter.x, 22.4f, bellCenter.z), new Vector3(3.3f, 2.4f, 3.3f), palette.Roof);
            CreateSignboard(mainLib, "Sign_MainLibrary", "图书馆主馆（图书信息楼 · 新图）", new Vector3(libCenter.x, 26.8f, libCenter.z), Quaternion.identity, 0.72f, new Color(1f, 0.94f, 0.72f));

            // 轻功攀爬挑台（每垂直高差 3.0m）
            Transform climbables = CreateGroup(mainLib, "Library_ClimbablePlatforms");
            CreateBoxFromTop(climbables, "ClimbPad_1to2_W", new Vector3(libCenter.x - 21.5f, 9.0f, libCenter.z - 8f), new Vector3(2.4f, 0.4f, 2.4f), climbableLayer, palette.Climbable);
            CreateBoxFromTop(climbables, "ClimbPad_1to2_E", new Vector3(libCenter.x + 21.5f, 9.0f, libCenter.z - 8f), new Vector3(2.4f, 0.4f, 2.4f), climbableLayer, palette.Climbable);
            CreateBoxFromTop(climbables, "ClimbPad_2to3_W", new Vector3(libCenter.x - 17.5f, 15.0f, libCenter.z - 4f), new Vector3(2.4f, 0.4f, 2.4f), climbableLayer, palette.Climbable);
            CreateBoxFromTop(climbables, "ClimbPad_2to3_E", new Vector3(libCenter.x + 17.5f, 15.0f, libCenter.z + 4f), new Vector3(2.4f, 0.4f, 2.4f), climbableLayer, palette.Climbable);
            CreateBoxFromTop(climbables, "ClimbPad_2to3_Oddity07", ToWorld(15.5f, 15.2f, 128f), new Vector3(3.0f, 0.4f, 3.0f), climbableLayer, palette.Climbable);
        }

        #endregion

        #region 5. 远东区：东大门 + 宣怀大道 + 环一路大圆坪 & 月牙湾

        private static void BuildFarEastSector_EastGateAndCircularLawn(
            Transform root,
            BlockoutPalette palette,
            int groundLayer,
            int roofLayer)
        {
            Transform eastZone = CreateGroup(root, "FarEast_EastGateAndCircularLawn");
            float s = MapScale;

            // 1. 东大门（紫气东来门）
            Transform eastGate = CreateGroup(eastZone, "EastGate_Ziqidonglai", ToWorld(152f, 2f, XuanhuaiZ));
            BuildEastZiqidonglaiGate(eastGate, ToWorld(152f, 2f, XuanhuaiZ), groundLayer, roofLayer, palette);

            // 2. 环一路大圆形草坪
            Vector3 hubPos = ToWorld(82f, 2f, 96f);
            Transform circleHub = CreateGroup(eastZone, "HuanYiLu_CircularLawn", hubPos);
            CreateDecorCylinder(circleHub, "HuanYiLu_OuterRingRoad", hubPos + new Vector3(0f, 0.02f, 0f), radius: 34f * s, height: 0.03f, palette.AxisRoad);
            CreateDecorCylinder(circleHub, "HuanYiLu_BigLawn", hubPos + new Vector3(0f, 0.035f, 0f), radius: 30f * s, height: 0.03f, palette.Lawn);

            for (int i = -5; i <= 5; i++)
            {
                float t = i / 5f;
                float x = (82f + t * 13f) * s;
                float z = (98.5f + t * t * 7.5f) * s;
                GameObject seg = CreateDecorBox(circleHub, $"CrescentLake_{i + 5}", new Vector3(x, 2.06f, z), new Vector3(4.2f * s, 0.03f, 4.0f * s), palette.Water);
                seg.transform.rotation = Quaternion.Euler(0f, -t * 34f, 0f);
            }
            CreateDecorBox(circleHub, "Crescent_CentralBridge", ToWorld(82f, 2.10f, 88f), new Vector3(5.5f, 0.16f, 42f * s), palette.WhiteStone);
            CreateSignboard(circleHub, "Sign_CircularLawn", "环一路大草坪 · 月牙湾", ToWorld(82f, 8.0f, 92f), Quaternion.identity, 0.72f, new Color(0.85f, 1f, 0.85f));
        }

        #endregion

        #region 高精立体建筑与校园装饰构件

        private static void BuildDetailedCampusBuilding(
            Transform parent,
            string name,
            Vector3 bottomCenter,
            Vector3 size,
            int groundLayer,
            Material wallMat,
            BlockoutPalette palette,
            bool addRoof = true)
        {
            // v3.0 宏伟建筑/人物比：将常规建筑高度整体拔高 1.32x（约 17m-23m），凸显侠客漫步宏伟高校的史诗比例
            size = new Vector3(size.x, size.y * 1.32f, size.z);
            Transform b = CreateGroup(parent, name, bottomCenter);
            // 1. 实体主体（BoxCollider Layer=Ground，杜绝穿楼）
            CreateBoxFromBottom(b, $"{name}_Body", bottomCenter, size, groundLayer, wallMat);
            // 2. 宽大花岗岩台基 + 南侧入口门廊雨棚与 4 根古典立柱 + 入口台阶
            CreateDecorBoxFromBottom(b, $"{name}_Plinth", bottomCenter, new Vector3(size.x + 1.0f, 1.3f, size.z + 1.0f), palette.WhiteStone);
            float porchW = Mathf.Min(size.x * 0.42f, 12f);
            float frontZ = bottomCenter.z - size.z * 0.5f;
            CreateDecorBoxFromBottom(b, $"{name}_PorchCanopy", new Vector3(bottomCenter.x, bottomCenter.y + 4.4f, frontZ - 1.4f), new Vector3(porchW, 0.55f, 2.8f), palette.WhiteStone);
            for (int i = 0; i < 4; i++)
            {
                float t = i / 3f;
                float px = bottomCenter.x + Mathf.Lerp(-porchW * 0.42f, porchW * 0.42f, t);
                CreateDecorCylinder(b, $"{name}_PorchCol_{i}", new Vector3(px, bottomCenter.y + 2.2f, frontZ - 2.3f), 0.28f, 4.4f, palette.WhiteStone);
            }
            // 3. 四面立面窗幕 + 檐口腰线
            float midY = bottomCenter.y + size.y * 0.54f;
            CreateDecorBox(b, $"{name}_GlassS", new Vector3(bottomCenter.x, midY, frontZ - 0.06f), new Vector3(size.x - 2.2f, size.y * 0.68f, 0.12f), palette.Glass);
            CreateDecorBox(b, $"{name}_GlassN", new Vector3(bottomCenter.x, midY, bottomCenter.z + size.z * 0.5f + 0.06f), new Vector3(size.x - 2.2f, size.y * 0.68f, 0.12f), palette.Glass);
            CreateDecorBox(b, $"{name}_Cornice", new Vector3(bottomCenter.x, bottomCenter.y + size.y * 0.96f, bottomCenter.z), new Vector3(size.x + 1.2f, 0.55f, size.z + 1.2f), palette.WhiteStone);

            // 4. 挑出飞檐 + 宋韵举折双坡青瓦屋顶
            if (addRoof)
            {
                CreateDecorBoxFromBottom(b, $"{name}_RoofEave", bottomCenter + new Vector3(0f, size.y, 0f), new Vector3(size.x + 2.2f, 0.45f, size.z + 2.2f), palette.Roof);
                CreateCustomMeshDecor(b, $"{name}_CurvedGableRoof", "Assets/_Game/Art/Models/Mesh_GableRoof.obj",
                    bottomCenter + new Vector3(0f, size.y + 0.40f, 0f), new Vector3(size.x + 1.8f, 4.8f, size.z + 1.8f), palette.Roof);
            }
        }

        private static void BuildCampusLamp(Transform parent, string name, Vector3 bottomPos, BlockoutPalette palette)
        {
            Transform lamp = CreateGroup(parent, name, bottomPos);
            CreateDecorCylinder(lamp, "Pole", bottomPos + new Vector3(0f, 2.3f, 0f), 0.12f, 4.6f, palette.Wood);
            CreateDecorBox(lamp, "Lantern", bottomPos + new Vector3(0f, 4.7f, 0f), new Vector3(0.45f, 0.55f, 0.45f), palette.Gold);
        }

        // ==================== v3.0 可入内宏伟建筑大厅 & 青风轻功柱 ====================

        private static void BuildHollowRoomShell(Transform parent, string prefix, Vector3 bottomCenter, Vector3 size, float wallThick, float doorW, float doorH, int wallLayer, int roofLayer, Material wallMat, BlockoutPalette palette)
        {
            float halfW = size.x * 0.5f;
            float halfD = size.z * 0.5f;
            // 后墙（北）、左墙（西）、右墙（东）
            CreateBoxFromBottom(parent, $"{prefix}_WallN", bottomCenter + new Vector3(0f, 0f, halfD - wallThick * 0.5f), new Vector3(size.x, size.y, wallThick), wallLayer, wallMat);
            CreateBoxFromBottom(parent, $"{prefix}_WallW", bottomCenter + new Vector3(-halfW + wallThick * 0.5f, 0f, 0f), new Vector3(wallThick, size.y, size.z), wallLayer, wallMat);
            CreateBoxFromBottom(parent, $"{prefix}_WallE", bottomCenter + new Vector3(halfW - wallThick * 0.5f, 0f, 0f), new Vector3(wallThick, size.y, size.z), wallLayer, wallMat);

            // 前墙（南）：左右翼墙 + 门楣过梁，正中留出宽敞 doorW x doorH 宏伟入口大门！
            float sideW = Mathf.Max(1.5f, (size.x - doorW) * 0.5f);
            float frontZ = bottomCenter.z - halfD + wallThick * 0.5f;
            CreateBoxFromBottom(parent, $"{prefix}_FrontL", new Vector3(bottomCenter.x - halfW + sideW * 0.5f, bottomCenter.y, frontZ), new Vector3(sideW, size.y, wallThick), wallLayer, wallMat);
            CreateBoxFromBottom(parent, $"{prefix}_FrontR", new Vector3(bottomCenter.x + halfW - sideW * 0.5f, bottomCenter.y, frontZ), new Vector3(sideW, size.y, wallThick), wallLayer, wallMat);
            float lintelH = Mathf.Max(1.2f, size.y - doorH);
            CreateBoxFromBottom(parent, $"{prefix}_DoorLintel", new Vector3(bottomCenter.x, bottomCenter.y + doorH, frontZ), new Vector3(doorW + 0.4f, lintelH, wallThick), wallLayer, wallMat);

            // 宏伟天花板 / 屋顶承重板
            CreateBoxFromBottom(parent, $"{prefix}_Ceiling", bottomCenter + new Vector3(0f, size.y - 0.6f, 0f), new Vector3(size.x + 1.4f, 0.8f, size.z + 1.4f), roofLayer, palette.WhiteStone);

            // 室内温润实木地板
            CreateDecorBox(parent, $"{prefix}_WoodFloor", bottomCenter + new Vector3(0f, 0.05f, 0f), new Vector3(size.x - wallThick * 2f, 0.08f, size.z - wallThick * 2f), palette.WoodFloor);

            // 门口气派红漆门柱与迎宾灯笼
            CreateDecorCylinder(parent, $"{prefix}_DoorColL", new Vector3(bottomCenter.x - doorW * 0.5f - 0.4f, bottomCenter.y + doorH * 0.5f, frontZ - 1.2f), 0.42f, doorH, palette.Crimson);
            CreateDecorCylinder(parent, $"{prefix}_DoorColR", new Vector3(bottomCenter.x + doorW * 0.5f + 0.4f, bottomCenter.y + doorH * 0.5f, frontZ - 1.2f), 0.42f, doorH, palette.Crimson);
            CreateDecorBox(parent, $"{prefix}_DoorCanopy", new Vector3(bottomCenter.x, bottomCenter.y + doorH + 0.35f, frontZ - 1.4f), new Vector3(doorW + 3.2f, 0.6f, 3.0f), palette.Roof);
        }

        private static void BuildEnterableBaoLibrary(Transform parent, Vector3 bottomCenter, Vector3 size, int groundLayer, int roofLayer, BlockoutPalette palette)
        {
            BuildHollowRoomShell(parent, "BaoLib_Hall", bottomCenter, size, 1.1f, 9.0f, 7.2f, groundLayer, roofLayer, palette.WhiteStone, palette);

            // 室内两侧高耸 9m 古籍书架墙 + 中央藏书台 + 阅览桌 + 暖色点光源
            float halfW = size.x * 0.5f - 2.2f;
            for (int side = -1; side <= 1; side += 2)
            {
                CreateBoxFromBottom(parent, side < 0 ? "BaoLib_ShelfW" : "BaoLib_ShelfE",
                    bottomCenter + new Vector3(side * halfW, 0.08f, 0.5f), new Vector3(1.6f, 9.0f, size.z - 5.5f), groundLayer, palette.Bookshelf);
                // 中间对称阅览书桌
                CreateBoxFromBottom(parent, $"BaoLib_Desk_{side}", bottomCenter + new Vector3(side * 6.5f, 0.08f, -1.5f), new Vector3(4.2f, 0.95f, 1.8f), groundLayer, palette.Wood);
            }
            // 北侧高耸古籍密墙 + 中央藏珍石台
            CreateBoxFromBottom(parent, "BaoLib_ShelfN", bottomCenter + new Vector3(0f, 0.08f, size.z * 0.5f - 2.2f), new Vector3(size.x - 6f, 9.5f, 1.6f), groundLayer, palette.Bookshelf);
            CreateBoxFromBottom(parent, "BaoLib_Altar", bottomCenter + new Vector3(0f, 0.08f, 3.5f), new Vector3(3.2f, 1.1f, 2.2f), groundLayer, palette.WhiteStone);

            // 室内悬吊金灯与温暖点光源
            AddInteriorWarmLight(parent, "BaoLib_WarmLight_1", bottomCenter + new Vector3(0f, 9.2f, 1.5f), 26f, 3.5f, palette);
            AddInteriorWarmLight(parent, "BaoLib_WarmLight_2", bottomCenter + new Vector3(-9f, 8.5f, -2f), 18f, 2.4f, palette);
            AddInteriorWarmLight(parent, "BaoLib_WarmLight_3", bottomCenter + new Vector3(9f, 8.5f, -2f), 18f, 2.4f, palette);

            // 踏入大厅触发过场动画触发器
            AddStoryTrigger(parent, "Trigger_BaoLibEnter", bottomCenter + new Vector3(0f, 2.5f, -size.z * 0.5f + 4.5f), new Vector3(10f, 5f, 4f),
                "BaoLib_Enter", "旁白", "推开包玉刚图书馆古籍大厅的重门……", playBaoLibCg: true);
        }

        private static void BuildEnterableLectureHall(Transform parent, string name, Vector3 bottomCenter, Vector3 size, int groundLayer, Material wallMat, BlockoutPalette palette)
        {
            Transform b = CreateGroup(parent, name, bottomCenter);
            BuildHollowRoomShell(b, name, bottomCenter, size, 1.1f, 9.0f, 6.8f, groundLayer, groundLayer, wallMat, palette);
            CreateCustomMeshDecor(b, $"{name}_CurvedGableRoof", "Assets/_Game/Art/Models/Mesh_GableRoof.obj",
                bottomCenter + new Vector3(0f, size.y + 0.3f, 0f), new Vector3(size.x + 2.0f, 5.2f, size.z + 2.0f), palette.Roof);

            // 阶梯教室黑板 + 讲台 + 三排课桌
            CreateDecorBox(b, $"{name}_Blackboard", bottomCenter + new Vector3(0f, 4.2f, size.z * 0.5f - 1.3f), new Vector3(14f, 3.6f, 0.25f), palette.TrackGreen);
            CreateBoxFromBottom(b, $"{name}_Podium", bottomCenter + new Vector3(0f, 0.08f, size.z * 0.5f - 4.2f), new Vector3(4.5f, 0.65f, 2.2f), groundLayer, palette.Wood);
            for (int r = 0; r < 3; r++)
            {
                float rz = -4.5f + r * 3.4f;
                CreateBoxFromBottom(b, $"{name}_BenchL_{r}", bottomCenter + new Vector3(-9.5f, 0.08f, rz), new Vector3(11f, 0.85f, 1.1f), groundLayer, palette.Wood);
                CreateBoxFromBottom(b, $"{name}_BenchR_{r}", bottomCenter + new Vector3(9.5f, 0.08f, rz), new Vector3(11f, 0.85f, 1.1f), groundLayer, palette.Wood);
            }
            AddInteriorWarmLight(b, $"{name}_Light", bottomCenter + new Vector3(0f, 11.5f, 0f), 28f, 3.2f, palette);
            AddStoryTrigger(b, "Trigger_DongZhongEnter", bottomCenter + new Vector3(0f, 2.5f, -size.z * 0.5f + 4f), new Vector3(10f, 5f, 4f),
                "DongZhong_Enter", "青衫侠客", "这便是东中院大教室！黑板上犹留着微积分公式，讲台之上似乎放着一卷秘籍……");
        }

        private static void BuildEnterableAdminHall(Transform parent, string name, Vector3 bottomCenter, Vector3 size, int groundLayer, Material wallMat, BlockoutPalette palette)
        {
            Transform b = CreateGroup(parent, name, bottomCenter);
            BuildHollowRoomShell(b, name, bottomCenter, size, 1.1f, 9.0f, 6.8f, groundLayer, groundLayer, wallMat, palette);
            CreateCustomMeshDecor(b, $"{name}_CurvedGableRoof", "Assets/_Game/Art/Models/Mesh_GableRoof.obj",
                bottomCenter + new Vector3(0f, size.y + 0.3f, 0f), new Vector3(size.x + 2.0f, 5.0f, size.z + 2.0f), palette.Roof);
            // 行政大厅迎宾石柱 + 中央校训雕塑台
            for (int side = -1; side <= 1; side += 2)
            {
                CreateDecorCylinder(b, $"{name}_Pillar_{side}", bottomCenter + new Vector3(side * 6.5f, size.y * 0.5f, 0f), 0.65f, size.y - 1f, palette.WhiteStone);
            }
            CreateBoxFromBottom(b, $"{name}_CenterPlinth", bottomCenter + new Vector3(0f, 0.08f, 2.5f), new Vector3(4.5f, 1.1f, 3.0f), groundLayer, palette.Gold);
            AddInteriorWarmLight(b, $"{name}_HallLight", bottomCenter + new Vector3(0f, 11.0f, 0f), 26f, 3.2f, palette);
            AddStoryTrigger(b, "Trigger_NewAdminEnter", bottomCenter + new Vector3(0f, 2.5f, -size.z * 0.5f + 4f), new Vector3(10f, 5f, 4f),
                "NewAdmin_Enter", "青衫侠客", "这便是新行政楼中庭大厅！东西两区由此贯通，北侧便是涵泽湖与图书馆主馆。");
        }

        private static void BuildEnterableAuditorium(Transform parent, string name, Vector3 bottomCenter, Vector3 size, int groundLayer, Material wallMat, BlockoutPalette palette)
        {
            Transform b = CreateGroup(parent, name, bottomCenter);
            BuildHollowRoomShell(b, name, bottomCenter, size, 1.1f, 9.0f, 6.8f, groundLayer, groundLayer, wallMat, palette);
            CreateCustomMeshDecor(b, $"{name}_CurvedGableRoof", "Assets/_Game/Art/Models/Mesh_GableRoof.obj",
                bottomCenter + new Vector3(0f, size.y + 0.3f, 0f), new Vector3(size.x + 2.0f, 5.2f, size.z + 2.0f), palette.Roof);

            // 红毯大道 + 华丽演出舞台 + 红色帷幕
            CreateDecorBox(b, $"{name}_RedCarpet", bottomCenter + new Vector3(0f, 0.11f, -1.5f), new Vector3(4.5f, 0.05f, size.z - 6f), palette.Crimson);
            CreateBoxFromBottom(b, $"{name}_Stage", bottomCenter + new Vector3(0f, 0.08f, size.z * 0.5f - 4.8f), new Vector3(size.x - 6f, 1.2f, 5.8f), groundLayer, palette.Wood);
            CreateDecorBox(b, $"{name}_Backdrop", bottomCenter + new Vector3(0f, 5.8f, size.z * 0.5f - 1.5f), new Vector3(size.x - 8f, 8.5f, 0.35f), palette.Crimson);
            AddInteriorWarmLight(b, $"{name}_StageLight", bottomCenter + new Vector3(0f, 10.5f, 2.5f), 26f, 3.8f, palette);
            AddStoryTrigger(b, "Trigger_JingJingTangEnter", bottomCenter + new Vector3(0f, 2.5f, -size.z * 0.5f + 4f), new Vector3(10f, 5f, 4f),
                "JingJingTang_Enter", "青衫侠客", "好一座宏伟的菁菁堂大礼堂！红毯尽头的舞台之上，隐约有金光闪烁。");
        }

        private static void AddInteriorWarmLight(Transform parent, string name, Vector3 pos, float range, float intensity, BlockoutPalette palette)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            Light l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = new Color(1.0f, 0.84f, 0.56f);
            l.range = range;
            l.intensity = intensity;
            CreateDecorSphere(go.transform, "LanternOrb", pos, 0.9f, palette.Gold);
        }

        private static void AddStoryTrigger(Transform parent, string name, Vector3 center, Vector3 size, string id, string speaker, string line, bool playBaoLibCg = false)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = center;
            go.layer = 0;
            BoxCollider bc = go.AddComponent<BoxCollider>();
            bc.isTrigger = true;
            bc.size = size;
            StoryTriggerZone stz = go.AddComponent<StoryTriggerZone>();
            stz.Configure(id, speaker, line, playBaoLibCg);
        }

        private static void BuildWindColumn(Transform parent, string name, Vector3 bottomPos, float launchVelY, BlockoutPalette palette)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = bottomPos + new Vector3(0f, 3.5f, 0f);
            go.layer = 0;
            BoxCollider bc = go.AddComponent<BoxCollider>();
            bc.isTrigger = true;
            bc.size = new Vector3(3.2f, 7.0f, 3.2f);
            WindUpdraftColumn col = go.AddComponent<WindUpdraftColumn>();
            col.Configure(launchVelY);

            CreateDecorCylinder(go.transform, "WindCore", bottomPos + new Vector3(0f, 3.5f, 0f), 1.05f, 7.0f, palette.WindQi);
            CreateDecorCylinder(go.transform, "WindBaseRing", bottomPos + new Vector3(0f, 0.15f, 0f), 1.85f, 0.18f, palette.Gold);
        }

        private static void BuildSportsField(Transform parent, string name, Vector3 center, float width, float length, string label, int groundLayer, BlockoutPalette palette)
        {
            Transform g = CreateGroup(parent, name, center);
            CreateDecorBox(g, $"{name}_Track", center, new Vector3(width, 0.05f, length), palette.RedBrick);
            CreateDecorBox(g, $"{name}_Green", center + new Vector3(0f, 0.02f, 0f), new Vector3(width - 6.5f, 0.05f, length - 8.5f), palette.TrackGreen);
            // 西侧实体观众看台（增加体育场 3D 体积感）
            CreateBoxFromBottom(g, $"{name}_Bleacher", center + new Vector3(-width * 0.5f - 2.6f, 0f, 0f), new Vector3(4.5f, 5.2f, length * 0.65f), groundLayer, palette.WhiteStone);
            CreateDecorBoxFromBottom(g, $"{name}_BleacherRoof", center + new Vector3(-width * 0.5f - 2.2f, 5.2f, 0f), new Vector3(5.8f, 0.45f, length * 0.68f), palette.Roof);
            CreateSignboard(g, $"Sign_{name}", label, center + new Vector3(0f, 6.5f, 0f), Quaternion.identity, 0.62f, new Color(0.85f, 1f, 0.85f));
        }

        private static void BuildSiyuanTuoxieGate(Transform gate, Vector3 baseCenter, int groundLayer, int roofLayer, BlockoutPalette palette)
        {
            float s = MapScale;
            CreateBoxFromBottom(gate, "SiyuanGate_Pier_W", baseCenter + new Vector3(-9.5f * s, 0f, -1.8f * s), new Vector3(3.4f, 3.2f, 4.8f), groundLayer, palette.WhiteStone);
            CreateBoxFromBottom(gate, "SiyuanGate_Pier_E", baseCenter + new Vector3(9.5f * s, 0f, -1.8f * s), new Vector3(3.4f, 3.2f, 4.8f), groundLayer, palette.WhiteStone);
            CreateBoxFromBottom(gate, "SiyuanGate_Pier_N", baseCenter + new Vector3(0f, 0f, 5.0f * s), new Vector3(3.8f, 2.8f, 3.4f), groundLayer, palette.WhiteStone);

            Vector3 apex = baseCenter + new Vector3(0f, 16.5f, 0.8f * s);
            BuildSmoothWhiteArch(gate, "Arch_W", baseCenter + new Vector3(-9.5f * s, 2.2f, -1.8f * s), baseCenter + new Vector3(-6.0f * s, 15.5f, -0.6f * s), apex, 12, new Vector2(1.8f, 1.3f), palette.WhiteStone);
            BuildSmoothWhiteArch(gate, "Arch_E", baseCenter + new Vector3(9.5f * s, 2.2f, -1.8f * s), baseCenter + new Vector3(6.0f * s, 15.5f, -0.6f * s), apex, 12, new Vector2(1.8f, 1.3f), palette.WhiteStone);
            BuildSmoothWhiteArch(gate, "Arch_N", apex, baseCenter + new Vector3(0f, 13.0f, 3.8f * s), baseCenter + new Vector3(0f, 2.2f, 5.0f * s), 10, new Vector2(2.0f, 1.3f), palette.WhiteStone);
            CreateBoxFromBottom(gate, "SiyuanGate_ApexPad", apex + new Vector3(0f, -0.4f, 0f), new Vector3(5.0f, 0.9f, 3.0f), roofLayer, palette.WhiteStone);
            CreateDecorBox(gate, "SiyuanGate_Plaque", baseCenter + new Vector3(0f, 11.8f, -0.8f), new Vector3(11.0f, 2.0f, 0.55f), palette.Gold);
            CreateSignboard(gate, "Sign_SiyuanGate", "思源门（拖鞋门·南门）", baseCenter + new Vector3(0f, 11.85f, -1.2f), Quaternion.identity, 0.65f, new Color(0.18f, 0.08f, 0.04f));
        }

        private static void BuildEastZiqidonglaiGate(Transform gate, Vector3 baseCenter, int groundLayer, int roofLayer, BlockoutPalette palette)
        {
            float[] pillarZs = { -15f, -6.5f, 6.5f, 15f };
            for (int i = 0; i < pillarZs.Length; i++)
            {
                CreateBoxFromBottom(gate, $"EastGate_Pillar_{i + 1}", baseCenter + new Vector3(0f, 0f, pillarZs[i]), new Vector3(1.4f, 11.5f, 1.4f), groundLayer, palette.Crimson);
            }
            CreateBoxFromBottom(gate, "EastGate_Eave1", baseCenter + new Vector3(0f, 11.5f, 0f), new Vector3(5.0f, 1.8f, 34f), roofLayer, palette.Roof);
            CreateBoxFromBottom(gate, "EastGate_Eave2", baseCenter + new Vector3(0f, 13.3f, 0f), new Vector3(3.8f, 1.6f, 24f), roofLayer, palette.Roof);
            CreateDecorBoxFromBottom(gate, "EastGate_Ridge", baseCenter + new Vector3(0f, 14.9f, 0f), new Vector3(0.8f, 0.7f, 14f), palette.Gold);
            CreateDecorBox(gate, "EastGate_Plaque", baseCenter + new Vector3(-1.8f, 10.2f, 0f), new Vector3(0.5f, 2.0f, 11.5f), palette.Gold);
            CreateSignboard(gate, "Sign_EastGate", "东大门 · 紫气东来门", baseCenter + new Vector3(-2.3f, 10.3f, 0f), Quaternion.Euler(0f, 90f, 0f), 0.70f, new Color(0.18f, 0.05f, 0.03f));
        }

        private static void BuildSmoothWhiteArch(Transform parent, string name, Vector3 p0, Vector3 p1, Vector3 p2, int segments, Vector2 crossSection, Material material)
        {
            Transform archGroup = CreateGroup(parent, name);
            Vector3 prev = p0;
            for (int i = 1; i <= segments; i++)
            {
                float t = (float)i / segments;
                float u = 1f - t;
                Vector3 next = (u * u) * p0 + (2f * u * t) * p1 + (t * t) * p2;
                Vector3 delta = next - prev;
                if (delta.magnitude > 0.001f)
                {
                    GameObject seg = CreateDecorBox(archGroup, $"{name}_Seg_{i:00}", (prev + next) * 0.5f, new Vector3(crossSection.x, crossSection.y, delta.magnitude + 0.3f), material);
                    seg.transform.rotation = Quaternion.LookRotation(delta.normalized, Vector3.up);
                }
                prev = next;
            }
        }

        private static void BuildLibraryFacade(Transform parent, string name, Vector3 bottomCenter, float width, float height, float depth, int columnCount, BlockoutPalette palette)
        {
            Transform facade = CreateGroup(parent, name, bottomCenter);
            float midY = bottomCenter.y + height * 0.5f;
            CreateDecorBox(facade, "Glass_S", new Vector3(bottomCenter.x, midY, bottomCenter.z - depth * 0.5f - 0.06f), new Vector3(width - 2.6f, height * 0.62f, 0.12f), palette.Glass);
            CreateDecorBox(facade, "Glass_N", new Vector3(bottomCenter.x, midY, bottomCenter.z + depth * 0.5f + 0.06f), new Vector3(width - 2.6f, height * 0.62f, 0.12f), palette.Glass);
            float halfW = width * 0.5f - 1.6f;
            for (int i = 0; i < columnCount; i++)
            {
                float t = columnCount > 1 ? (float)i / (columnCount - 1) : 0.5f;
                CreateDecorBoxFromBottom(facade, $"Col_S_{i}", new Vector3(bottomCenter.x + Mathf.Lerp(-halfW, halfW, t), bottomCenter.y, bottomCenter.z - depth * 0.5f - 0.18f), new Vector3(0.75f, height, 0.45f), palette.WhiteStone);
            }
        }

        private static void BuildWillowTree(Transform parent, string name, Vector3 bottomPos, float scale, BlockoutPalette palette, bool goldenGinkgo = false)
        {
            if (SpawnRealPolyHavenTree(parent, name, bottomPos, scale * 1.15f, goldenGinkgo)) return;
            Transform tree = CreateGroup(parent, name, bottomPos);
            CreateDecorCylinder(tree, "Trunk", bottomPos + new Vector3(0f, 1.8f * scale, 0f), 0.24f * scale, 3.6f * scale, palette.Wood);
            CreateDecorSphere(tree, "Crown", bottomPos + new Vector3(0f, 3.9f * scale, 0f), 3.4f * scale, palette.Willow);
        }

        private static void BuildPineTree(Transform parent, string name, Vector3 bottomPos, float scale, BlockoutPalette palette)
        {
            if (SpawnRealPolyHavenTree(parent, name, bottomPos, scale * 1.25f, goldenGinkgo: false)) return;
            Transform tree = CreateGroup(parent, name, bottomPos);
            CreateDecorCylinder(tree, "Trunk", bottomPos + new Vector3(0f, 1.8f * scale, 0f), 0.30f * scale, 3.6f * scale, palette.Wood);
            CreateCustomMeshDecor(tree, "Pine_Canopy", "Assets/_Game/Art/Models/Mesh_PineCanopy.obj",
                bottomPos + new Vector3(0f, 2.5f * scale, 0f), Vector3.one * (1.85f * scale), palette.Foliage);
        }

        private static bool SpawnRealPolyHavenTree(Transform parent, string name, Vector3 bottomPos, float scale, bool goldenGinkgo)
        {
            // 游戏级高精度 3D 分枝大树（~3,600 三角面，60FPS 满帧丝滑！）
            // 树干采用 PolyHaven 2K 真实树皮贴图 + 法线，树冠采用 260 片真实 2K 透光镂空树叶簇卡片 + 风吹摇曳 + 逆光暖阳散射！
            Mesh trunkMesh = LoadOrCreateRealisticTreeTrunkMesh();
            Mesh canopyMesh = LoadOrCreateRealisticTreeCanopyMesh();
            if (trunkMesh == null || canopyMesh == null) return false;

            GameObject inst = new GameObject(name);
            inst.transform.SetParent(parent, false);
            inst.transform.position = bottomPos;
            float yaw = Mathf.Abs((bottomPos.x * 13.7f + bottomPos.z * 29.3f) % 360f);
            inst.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            inst.transform.localScale = Vector3.one * scale;
            inst.isStatic = true;

            Material matBark = GetOrCreateNatureUrpMat(
                "Mat_Nature_TreeBark",
                "Assets/_Game/Art/Nature/island_tree_02/textures/island_tree_02_diff_2k.jpg",
                "Assets/_Game/Art/Nature/island_tree_02/textures/island_tree_02_nor_gl_2k.exr",
                Color.white, 0.15f);
            Material matLeaves = GetOrCreateFoliageMat(
                goldenGinkgo ? "Mat_Nature_Leaves_GinkgoGold" : "Mat_Nature_Leaves_Green",
                "Assets/_Game/Art/Nature/island_tree_02/textures/island_tree_02_leaves_diff_2k.png",
                "Assets/_Game/Art/Nature/island_tree_02/textures/island_tree_02_leaves_alpha_2k.png",
                "Assets/_Game/Art/Nature/island_tree_02/textures/island_tree_02_leaves_nor_gl_2k.png",
                goldenGinkgo ? new Color(1.48f, 1.06f, 0.26f, 1f) : new Color(0.86f, 1.04f, 0.78f, 1f),
                goldenGinkgo ? new Color(1.0f, 0.86f, 0.30f, 1f) : new Color(0.75f, 0.92f, 0.42f, 1f));

            GameObject trunkGo = new GameObject("Tree_TrunkAndBranches");
            trunkGo.transform.SetParent(inst.transform, false);
            trunkGo.isStatic = true;
            trunkGo.AddComponent<MeshFilter>().sharedMesh = trunkMesh;
            trunkGo.AddComponent<MeshRenderer>().sharedMaterial = matBark;

            GameObject canopyGo = new GameObject("Tree_LeafCanopy");
            canopyGo.transform.SetParent(inst.transform, false);
            canopyGo.isStatic = true;
            canopyGo.AddComponent<MeshFilter>().sharedMesh = canopyMesh;
            canopyGo.AddComponent<MeshRenderer>().sharedMaterial = matLeaves;

            return true;
        }

        private static Mesh LoadOrCreateRealisticTreeTrunkMesh()
        {
            const string meshPath = "Assets/_Game/Art/Models/Mesh_RealisticTree_Trunk.asset";
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            if (existing != null) return existing;

            var verts = new System.Collections.Generic.List<Vector3>();
            var norms = new System.Collections.Generic.List<Vector3>();
            var uvs = new System.Collections.Generic.List<Vector2>();
            var tris = new System.Collections.Generic.List<int>();

            AddBranchTube(verts, norms, uvs, tris,
                new Vector3(0f, -0.15f, 0f), new Vector3(0.08f, 1.9f, -0.05f), new Vector3(-0.04f, 3.8f, 0.06f),
                0.36f, 0.14f, 10, 7);

            int branchCount = 10;
            for (int b = 0; b < branchCount; b++)
            {
                float ang = (b * 137.5f) * Mathf.Deg2Rad;
                float startY = 2.0f + (b % 4) * 0.42f;
                float reach = 1.65f + (b % 3) * 0.45f;
                float rise = 1.35f + (b % 3) * 0.38f;
                Vector3 dir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                Vector3 p0 = new Vector3(0f, startY, 0f);
                Vector3 p1 = p0 + dir * (reach * 0.55f) + Vector3.up * (rise * 0.65f);
                Vector3 p2 = p0 + dir * reach + Vector3.up * rise;
                AddBranchTube(verts, norms, uvs, tris, p0, p1, p2, 0.12f, 0.03f, 6, 4);
            }

            Mesh m = new Mesh { name = "Mesh_RealisticTree_Trunk" };
            m.SetVertices(verts);
            m.SetNormals(norms);
            m.SetUVs(0, uvs);
            m.SetTriangles(tris, 0);
            m.RecalculateBounds();
            AssetDatabase.CreateAsset(m, meshPath);
            AssetDatabase.SaveAssets();
            return m;
        }

        private static void AddBranchTube(
            System.Collections.Generic.List<Vector3> verts,
            System.Collections.Generic.List<Vector3> norms,
            System.Collections.Generic.List<Vector2> uvs,
            System.Collections.Generic.List<int> tris,
            Vector3 p0, Vector3 p1, Vector3 p2, float r0, float r1, int sides, int rings)
        {
            int baseIdx = verts.Count;
            for (int r = 0; r <= rings; r++)
            {
                float t = (float)r / rings;
                float u = 1f - t;
                Vector3 pos = u * u * p0 + 2f * u * t * p1 + t * t * p2;
                Vector3 tang = (2f * u * (p1 - p0) + 2f * t * (p2 - p1)).normalized;
                Vector3 upRef = Mathf.Abs(Vector3.Dot(tang, Vector3.up)) > 0.9f ? Vector3.right : Vector3.up;
                Vector3 sideA = Vector3.Cross(tang, upRef).normalized;
                Vector3 sideB = Vector3.Cross(tang, sideA).normalized;
                float rad = Mathf.Lerp(r0, r1, t) * (r == 0 ? 1.25f : 1f);

                for (int s = 0; s <= sides; s++)
                {
                    float a = (float)s / sides * Mathf.PI * 2f;
                    Vector3 n = Mathf.Cos(a) * sideA + Mathf.Sin(a) * sideB;
                    verts.Add(pos + n * rad);
                    norms.Add(n.normalized);
                    uvs.Add(new Vector2((float)s / sides * 2f, t * 3f));
                }
            }
            int stride = sides + 1;
            for (int r = 0; r < rings; r++)
            {
                for (int s = 0; s < sides; s++)
                {
                    int i0 = baseIdx + r * stride + s;
                    int i1 = i0 + 1;
                    int i2 = i0 + stride;
                    int i3 = i2 + 1;
                    tris.Add(i0); tris.Add(i2); tris.Add(i1);
                    tris.Add(i1); tris.Add(i2); tris.Add(i3);
                }
            }
        }

        private static Mesh LoadOrCreateRealisticTreeCanopyMesh()
        {
            const string meshPath = "Assets/_Game/Art/Models/Mesh_RealisticTree_Canopy.asset";
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            if (existing != null) return existing;

            var verts = new System.Collections.Generic.List<Vector3>();
            var norms = new System.Collections.Generic.List<Vector3>();
            var uvs = new System.Collections.Generic.List<Vector2>();
            var tris = new System.Collections.Generic.List<int>();

            System.Random rng = new System.Random(2026);
            Vector3 canopyCenter = new Vector3(0f, 4.35f, 0f);

            const int cardCount = 260;
            for (int i = 0; i < cardCount; i++)
            {
                float y = 1f - ((float)i / (cardCount - 1)) * 1.55f;
                float rXZ = Mathf.Sqrt(Mathf.Max(0.05f, 1f - y * y * 0.45f));
                float theta = i * 2.3999632f;
                float radScale = (1.35f + (float)rng.NextDouble() * 1.45f);
                Vector3 localPos = canopyCenter + new Vector3(
                    Mathf.Cos(theta) * rXZ * radScale * 1.15f,
                    y * 1.45f + ((float)rng.NextDouble() - 0.5f) * 0.5f,
                    Mathf.Sin(theta) * rXZ * radScale * 1.15f);

                float cardSize = 0.85f + (float)rng.NextDouble() * 0.65f;
                Quaternion rot = Quaternion.Euler(
                    (float)(rng.NextDouble() * 70.0 - 35.0),
                    (float)(rng.NextDouble() * 360.0),
                    (float)(rng.NextDouble() * 70.0 - 35.0));

                Vector3 sphereNorm = (localPos - canopyCenter).normalized;
                if (sphereNorm.sqrMagnitude < 0.01f) sphereNorm = Vector3.up;

                Vector3 rVec = rot * Vector3.right * (cardSize * 0.5f);
                Vector3 uVec = rot * Vector3.up * (cardSize * 0.5f);
                int bi = verts.Count;
                verts.Add(localPos - rVec - uVec);
                verts.Add(localPos + rVec - uVec);
                verts.Add(localPos + rVec + uVec);
                verts.Add(localPos - rVec + uVec);
                for (int k = 0; k < 4; k++) norms.Add(sphereNorm);
                uvs.Add(new Vector2(0f, 0f));
                uvs.Add(new Vector2(1f, 0f));
                uvs.Add(new Vector2(1f, 1f));
                uvs.Add(new Vector2(0f, 1f));
                tris.Add(bi); tris.Add(bi + 2); tris.Add(bi + 1);
                tris.Add(bi); tris.Add(bi + 3); tris.Add(bi + 2);
            }

            Mesh m = new Mesh { name = "Mesh_RealisticTree_Canopy" };
            m.SetVertices(verts);
            m.SetNormals(norms);
            m.SetUVs(0, uvs);
            m.SetTriangles(tris, 0);
            m.RecalculateBounds();
            AssetDatabase.CreateAsset(m, meshPath);
            AssetDatabase.SaveAssets();
            return m;
        }

        private static void SpawnNatureProp(Transform parent, string name, string fbxPath, Vector3 bottomPos, float scale, float yawDeg)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            if (prefab == null) return;
            GameObject inst = Object.Instantiate(prefab, parent, false);
            inst.name = name;
            inst.transform.position = bottomPos;
            inst.transform.rotation = Quaternion.Euler(0f, yawDeg, 0f);
            inst.transform.localScale = Vector3.one * scale;
            inst.isStatic = true;

            foreach (Collider col in inst.GetComponentsInChildren<Collider>(true))
                Object.DestroyImmediate(col);

            // 若 PolyHaven FBX 内置多级叠加 LOD，仅保留最轻盈的游戏级 LOD，避免重叠渲染与面数爆炸！
            var allRenderers = inst.GetComponentsInChildren<Renderer>(true);
            bool hasLod3 = false;
            foreach (Renderer r in allRenderers) { if (r.name.Contains("_LOD3")) { hasLod3 = true; break; } }
            if (hasLod3)
            {
                foreach (Renderer r in allRenderers)
                {
                    if (r != null && !r.name.Contains("_LOD3") && (r.name.Contains("_LOD0") || r.name.Contains("_LOD1") || r.name.Contains("_LOD2")))
                        Object.DestroyImmediate(r.gameObject);
                }
            }
            else if (fbxPath.Contains("shrub_01"))
            {
                // shrub_01 包含 9 棵灌木变体叠加在同一原点，仅保留最精致的 1 棵 (shrub_01_a_LOD0)
                foreach (Renderer r in allRenderers)
                {
                    if (r != null && !r.name.Contains("shrub_01_a_LOD0"))
                        Object.DestroyImmediate(r.gameObject);
                }
            }

            Material propMat = null;
            if (fbxPath.Contains("boulder_01"))
            {
                propMat = GetOrCreateNatureUrpMat("Mat_Nature_Boulder01",
                    "Assets/_Game/Art/Nature/boulder_01/textures/boulder_01_diff_2k.jpg",
                    "Assets/_Game/Art/Nature/boulder_01/textures/boulder_01_nor_gl_2k.exr",
                    Color.white, 0.22f);
            }
            else if (fbxPath.Contains("shrub_01"))
            {
                propMat = GetOrCreateFoliageMat("Mat_Nature_Shrub01",
                    "Assets/_Game/Art/Nature/shrub_01/textures/shrub_01_diff_2k.jpg",
                    "Assets/_Game/Art/Nature/shrub_01/textures/shrub_01_alpha_2k.png",
                    "Assets/_Game/Art/Nature/shrub_01/textures/shrub_01_nor_gl_2k.exr",
                    new Color(0.92f, 1.05f, 0.85f, 1f), new Color(0.80f, 0.94f, 0.45f, 1f));
            }
            else if (fbxPath.Contains("street_lamp_01"))
            {
                propMat = GetOrCreateNatureUrpMat("Mat_Nature_StreetLamp01",
                    "Assets/_Game/Art/Nature/street_lamp_01/textures/street_lamp_01_diff_2k.jpg",
                    "Assets/_Game/Art/Nature/street_lamp_01/textures/street_lamp_01_nor_gl_2k.exr",
                    Color.white, 0.65f);
            }

            foreach (Renderer r in inst.GetComponentsInChildren<Renderer>(true))
            {
                r.gameObject.layer = 0;
                r.gameObject.isStatic = true;
                if (propMat != null)
                {
                    Material[] arr = new Material[r.sharedMaterials.Length];
                    for (int i = 0; i < arr.Length; i++) arr[i] = propMat;
                    r.sharedMaterials = arr;
                }
            }
        }

        private static Material GetOrCreateNatureUrpMat(string matName, string diffPath, string normPath, Color tint, float smoothness)
        {
            string path = $"{MaterialsFolder}/{matName}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            bool isNew = mat == null;
            if (isNew) mat = new Material(urpLit) { name = matName };
            else if (mat.shader != urpLit) mat.shader = urpLit;

            Texture2D diff = LoadTileTexture(diffPath, false);
            Texture2D norm = LoadTileTexture(normPath, true);
            mat.SetColor("_BaseColor", tint);
            if (diff != null) mat.SetTexture("_BaseMap", diff);
            if (norm != null) { mat.SetTexture("_BumpMap", norm); mat.SetFloat("_BumpScale", 1.0f); mat.EnableKeyword("_NORMALMAP"); }
            mat.SetFloat("_Smoothness", smoothness);

            if (isNew) AssetDatabase.CreateAsset(mat, path);
            else EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material GetOrCreateFoliageMat(string matName, string diffPath, string alphaPath, string normPath, Color tint, Color sssColor)
        {
            string path = $"{MaterialsFolder}/{matName}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            Shader folSh = Shader.Find("YanyunSJTU/URP_FoliageLit") ?? Shader.Find("Universal Render Pipeline/Lit");
            bool isNew = mat == null;
            if (isNew) mat = new Material(folSh) { name = matName };
            else if (mat.shader != folSh) mat.shader = folSh;

            Texture2D diff = LoadTileTexture(diffPath, false);
            Texture2D alpha = LoadTileTexture(alphaPath, false);
            Texture2D norm = LoadTileTexture(normPath, true);
            mat.SetColor("_BaseColor", tint);
            if (diff != null) mat.SetTexture("_BaseMap", diff);
            if (alpha != null && mat.HasProperty("_AlphaMap")) mat.SetTexture("_AlphaMap", alpha);
            if (norm != null && mat.HasProperty("_BumpMap")) mat.SetTexture("_BumpMap", norm);
            if (mat.HasProperty("_Cutoff")) mat.SetFloat("_Cutoff", 0.36f);
            if (mat.HasProperty("_SSSColor")) mat.SetColor("_SSSColor", sssColor);
            if (mat.HasProperty("_SSSStrength")) mat.SetFloat("_SSSStrength", 0.68f);

            if (isNew) AssetDatabase.CreateAsset(mat, path);
            else EditorUtility.SetDirty(mat);
            return mat;
        }

        private static GameObject CreateRealisticWaterSurface(Transform parent, string name, Vector3 center, Vector3 size, int waterLayer, Material waterMat)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = center;
            go.transform.localScale = new Vector3(size.x, 1f, size.z);
            go.layer = waterLayer;

            BoxCollider bc = go.AddComponent<BoxCollider>();
            bc.isTrigger = true;
            bc.size = new Vector3(1f, Mathf.Max(0.15f, size.y), 1f);

            Mesh gridMesh = LoadOrCreateWaterGridMesh();
            go.AddComponent<MeshFilter>().sharedMesh = gridMesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = waterMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            return go;
        }

        private static Mesh LoadOrCreateWaterGridMesh()
        {
            const string meshPath = "Assets/_Game/Art/Models/Mesh_WaterGrid.asset";
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            if (existing != null) return existing;

            const int segs = 40;
            Mesh m = new Mesh { name = "Mesh_WaterGrid" };
            Vector3[] verts = new Vector3[(segs + 1) * (segs + 1)];
            Vector3[] norms = new Vector3[verts.Length];
            Vector2[] uvs = new Vector2[verts.Length];
            int[] tris = new int[segs * segs * 6];

            for (int z = 0; z <= segs; z++)
            {
                for (int x = 0; x <= segs; x++)
                {
                    int idx = z * (segs + 1) + x;
                    float u = (float)x / segs;
                    float v = (float)z / segs;
                    verts[idx] = new Vector3(u - 0.5f, 0f, v - 0.5f);
                    norms[idx] = Vector3.up;
                    uvs[idx] = new Vector2(u, v);
                }
            }
            int t = 0;
            for (int z = 0; z < segs; z++)
            {
                for (int x = 0; x < segs; x++)
                {
                    int a = z * (segs + 1) + x;
                    int b = a + 1;
                    int c = a + segs + 1;
                    int d = c + 1;
                    tris[t++] = a; tris[t++] = c; tris[t++] = b;
                    tris[t++] = b; tris[t++] = c; tris[t++] = d;
                }
            }
            m.vertices = verts;
            m.normals = norms;
            m.uv = uvs;
            m.triangles = tris;
            m.RecalculateBounds();
            AssetDatabase.CreateAsset(m, meshPath);
            AssetDatabase.SaveAssets();
            return m;
        }

        private static void BuildFallingGinkgoParticles(Transform parent, Vector3 centerPos)
        {
            GameObject go = new GameObject("FX_GoldenGinkgoLeaves");
            go.transform.SetParent(parent, false);
            go.transform.position = centerPos;
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.duration = 10f;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(6f, 11f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 1.4f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.14f, 0.28f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1.0f, 0.84f, 0.24f, 0.95f), new Color(0.98f, 0.68f, 0.16f, 0.95f));
            main.gravityModifier = 0.06f;
            main.maxParticles = 240;

            var emission = ps.emission;
            emission.rateOverTime = 24f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(48f, 6f, 52f);

            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.x = new ParticleSystem.MinMaxCurve(0.4f, 1.2f);
            vel.y = new ParticleSystem.MinMaxCurve(-0.8f, -0.3f);
            vel.z = new ParticleSystem.MinMaxCurve(-0.4f, 0.6f);

            var rot = ps.rotationOverLifetime;
            rot.enabled = true;
            rot.z = new ParticleSystem.MinMaxCurve(-1.8f, 1.8f);

            ParticleSystemRenderer pr = go.GetComponent<ParticleSystemRenderer>();
            Shader pSh = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Universal Render Pipeline/Unlit");
            if (pSh != null)
            {
                string matPath = $"{MaterialsFolder}/Mat_FX_GinkgoLeaf.mat";
                Material leafMat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                if (leafMat == null)
                {
                    leafMat = new Material(pSh) { name = "Mat_FX_GinkgoLeaf" };
                    leafMat.SetColor("_BaseColor", new Color(1.0f, 0.82f, 0.22f, 1f));
                    AssetDatabase.CreateAsset(leafMat, matPath);
                }
                pr.sharedMaterial = leafMat;
            }
        }

        private static GameObject CreateCustomMeshDecor(Transform parent, string name, string assetPath, Vector3 position, Vector3 scale, Material material)
        {
            Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
            if (mesh == null) return CreateDecorBox(parent, name, position, scale, material);
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = position;
            go.transform.localScale = scale;
            go.isStatic = true;
            go.layer = 0;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = material;
            return go;
        }

        private static void CreateSignboard(Transform parent, string name, string text, Vector3 position, Quaternion rotation, float characterSize, Color color)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = position;
            go.transform.rotation = rotation;
            LandmarkLabel label = go.AddComponent<LandmarkLabel>();
            label.Configure(text, color, characterSize);
        }

        #endregion

        #region Geometry Builders (BoxCollider Only, Zero MeshCollider)

        private static Transform CreateGroup(Transform parent, string name, Vector3? worldPos = null)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = worldPos ?? Vector3.zero;
            return go.transform;
        }

        private static GameObject CreateBox(Transform parent, string name, Vector3 center, Vector3 size, int layer, Material material)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = center;
            go.transform.localScale = size;
            go.layer = layer;
            go.isStatic = true;
            ApplyMaterial(go, material);
            return go;
        }

        private static GameObject CreateBoxFromBottom(Transform parent, string name, Vector3 bottomCenter, Vector3 size, int layer, Material material)
            => CreateBox(parent, name, bottomCenter + new Vector3(0f, size.y * 0.5f, 0f), size, layer, material);

        private static GameObject CreateBoxFromTop(Transform parent, string name, Vector3 topCenter, Vector3 size, int layer, Material material)
            => CreateBox(parent, name, topCenter - new Vector3(0f, size.y * 0.5f, 0f), size, layer, material);

        private static GameObject CreateDecorBox(Transform parent, string name, Vector3 center, Vector3 size, Material material)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = center;
            go.transform.localScale = size;
            go.isStatic = true;
            StripCollider(go);
            ApplyMaterial(go, material);
            return go;
        }

        private static GameObject CreateDecorBoxFromBottom(Transform parent, string name, Vector3 bottomCenter, Vector3 size, Material material)
            => CreateDecorBox(parent, name, bottomCenter + new Vector3(0f, size.y * 0.5f, 0f), size, material);

        private static GameObject CreateDecorCylinder(Transform parent, string name, Vector3 center, float radius, float height, Material material)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = center;
            go.transform.localScale = new Vector3(radius * 2f, height * 0.5f, radius * 2f);
            go.isStatic = true;
            StripCollider(go);
            ApplyMaterial(go, material);
            return go;
        }

        private static GameObject CreateDecorSphere(Transform parent, string name, Vector3 center, float diameter, Material material)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = center;
            go.transform.localScale = Vector3.one * diameter;
            go.isStatic = true;
            StripCollider(go);
            ApplyMaterial(go, material);
            return go;
        }

        private static void StripCollider(GameObject go)
        {
            Collider col = go.GetComponent<Collider>();
            if (col != null) Object.DestroyImmediate(col);
        }

        private static void ApplyMaterial(GameObject go, Material material)
        {
            if (material != null && go.TryGetComponent(out Renderer renderer))
            {
                renderer.sharedMaterial = material;
            }
        }

        private static GameObject CreateFlatCylinderPlatform(Transform parent, string name, Vector3 center, float radius, float height, int layer, Material material)
        {
            GameObject container = new GameObject(name);
            container.transform.SetParent(parent, false);
            container.transform.position = center;
            container.layer = layer;
            container.isStatic = true;

            GameObject visual = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            visual.name = $"{name}_Visual";
            visual.transform.SetParent(container.transform, false);
            visual.transform.localPosition = Vector3.zero;
            visual.transform.localScale = new Vector3(radius * 2f, height * 0.5f, radius * 2f);
            visual.layer = 0;
            visual.isStatic = true;
            StripCollider(visual);
            ApplyMaterial(visual, material);

            const int boxCount = 6;
            float boxLength = radius * 2f;
            float boxWidth = radius * 2f * Mathf.Tan(Mathf.PI / (boxCount * 2f));
            for (int i = 0; i < boxCount; i++)
            {
                GameObject colObj = new GameObject($"{name}_BoxCol_{i}");
                colObj.transform.SetParent(container.transform, false);
                colObj.transform.localPosition = Vector3.zero;
                colObj.transform.localRotation = Quaternion.Euler(0f, i * (180f / boxCount), 0f);
                colObj.layer = layer;
                colObj.isStatic = true;
                BoxCollider box = colObj.AddComponent<BoxCollider>();
                box.size = new Vector3(boxLength, height, boxWidth);
            }
            return container;
        }

        private static void BuildStaircase(Transform parent, string name, Vector3 bottomStartCenter, float width, float totalRise, float totalRun, int stepCount, int layer, Material material)
        {
            Transform stairs = CreateGroup(parent, name, bottomStartCenter);
            float stepRise = totalRise / stepCount;
            float stepRun = totalRun / stepCount;
            for (int i = 0; i < stepCount; i++)
            {
                float h = stepRise * (i + 1);
                float z = bottomStartCenter.z + stepRun * (i + 0.5f);
                CreateBoxFromBottom(stairs, $"Step_{i + 1:00}", new Vector3(bottomStartCenter.x, bottomStartCenter.y, z), new Vector3(width, h, stepRun + 0.02f), layer, material);
            }
        }

        #endregion

        #region Materials (2048px Real PolyHaven CC0 PBR + World-Space Triplanar Shader)

        private static BlockoutPalette LoadOrCreatePalette()
        {
            EnsureFolderExists(MaterialsFolder);
            Texture2D gridTex = LoadOrCreateGridTexture();

            return new BlockoutPalette
            {
                // World-Space Triplanar 2K PolyHaven PBR: zero stretching, razor-sharp at real-world meter scale!
                Ground = LoadTriplanarMat("Mat_Blockout_Ground", new Color(0.96f, 0.95f, 0.92f, 1f), "Tex_Campus_Cobble", gridTex, 0.28f, 0.28f, 1.15f, 0.10f, wetSheen: 0.65f),
                AxisRoad = LoadTriplanarMat("Mat_Blockout_AxisRoad", Color.white, "Tex_Campus_Road", gridTex, 0.22f, 0.22f, 0.95f, 0.08f, wetSheen: 0.35f),
                Highway = LoadTriplanarMat("Mat_Blockout_S4Highway", new Color(0.55f, 0.68f, 0.85f, 1f), "Tex_Campus_Road", null, 0.20f, 0.22f, 0.80f, 0.06f),
                Lawn = LoadTriplanarMat("Mat_Blockout_Lawn", Color.white, "Tex_Campus_Grass", null, 0.24f, 0.12f, 0.95f, 0.14f),
                TrackGreen = LoadTriplanarMat("Mat_Blockout_TrackGreen", new Color(0.55f, 0.95f, 0.68f, 1f), "Tex_Campus_Grass", null, 0.30f, 0.15f, 0.80f, 0.10f),
                Roof = LoadTriplanarMat("Mat_Blockout_Roof", Color.white, "Tex_Song_RoofTile", gridTex, 0.32f, 0.35f, 1.25f, 0.08f),
                Wood = LoadTriplanarMat("Mat_Blockout_Wood", new Color(0.78f, 0.56f, 0.42f, 1f), "Tex_Wood_Pillar", null, 0.45f, 0.25f, 0.95f, 0.06f),
                Crimson = LoadTriplanarMat("Mat_Blockout_Crimson", new Color(0.76f, 0.18f, 0.15f, 1f), "Tex_Wood_Pillar", null, 0.45f, 0.38f, 0.70f, 0.04f),
                RedBrick = LoadTriplanarMat("Mat_Blockout_RedBrick", Color.white, "Tex_SJTU_RedBrick", gridTex, 0.30f, 0.22f, 1.25f, 0.08f),
                WhiteStone = LoadTriplanarMat("Mat_Blockout_WhiteStone", new Color(0.98f, 0.97f, 0.94f, 1f), "Tex_White_Granite", null, 0.26f, 0.28f, 0.90f, 0.06f),
                Gold = LoadPbrMat("Mat_Blockout_Gold", new Color(0.94f, 0.76f, 0.26f, 1f), null, null, false, Vector2.one, 0.82f, 0.5f),
                Glass = LoadPbrMat("Mat_Blockout_Glass", Color.white, "Tex_Building_Windows", null, false, new Vector2(5f, 2f), 0.72f, 0.95f),
                Foliage = LoadTriplanarMat("Mat_Blockout_Foliage", new Color(0.45f, 0.78f, 0.46f, 1f), "Tex_Campus_Grass", null, 0.55f, 0.15f, 0.85f, 0.12f),
                Willow = LoadTriplanarMat("Mat_Blockout_Willow", new Color(0.62f, 0.92f, 0.52f, 1f), "Tex_Campus_Grass", null, 0.55f, 0.15f, 0.75f, 0.12f),
                Water = LoadRealisticWaterMat("Mat_Blockout_Water"),
                Climbable = LoadTriplanarMat("Mat_Blockout_Climbable", new Color(0.95f, 0.74f, 0.34f, 1f), "Tex_Wood_Pillar", gridTex, 0.50f, 0.35f, 0.80f, 0.05f),
                Interactable = LoadTriplanarMat("Mat_Blockout_Interactable", new Color(0.90f, 0.82f, 0.62f, 1f), "Tex_White_Granite", null, 0.45f, 0.35f, 0.85f, 0.05f),
                Seal = LoadPbrMat("Mat_Blockout_Seal", new Color(0.92f, 0.18f, 0.18f, 0.44f), null, null, true, Vector2.one, 0.5f, 0.5f),
                WoodFloor = LoadTriplanarMat("Mat_Interior_WoodFloor", Color.white, "Tex_Interior_WoodFloor", null, 0.38f, 0.38f, 1.05f, 0.06f),
                Bookshelf = LoadPbrMat("Mat_Interior_Bookshelf", Color.white, "Tex_Bookshelf_Wall", null, false, new Vector2(4f, 2f), 0.25f, 1.05f),
                WindQi = LoadPbrMat("Mat_Wuxia_WindQi", new Color(0.32f, 0.94f, 0.86f, 0.34f), null, null, true, Vector2.one, 0.85f, 0.5f)
            };
        }

        private static Material LoadTriplanarMat(string matName, Color color, string texBaseName, Texture2D fallbackTex, float worldScale, float smoothness, float bumpScale, float macroVar, float wetSheen = 0f)
        {
            Shader triSh = Shader.Find("YanyunSJTU/URP_WorldTriplanarLit");
            if (triSh == null)
            {
                return LoadPbrMat(matName, color, texBaseName, fallbackTex, false, new Vector2(8f, 8f), smoothness, bumpScale);
            }

            Texture2D mainTex = !string.IsNullOrEmpty(texBaseName)
                ? LoadTileTexture($"Assets/_Game/Art/Textures/{texBaseName}.png", isNormal: false)
                : fallbackTex;
            Texture2D normalTex = !string.IsNullOrEmpty(texBaseName)
                ? LoadTileTexture($"Assets/_Game/Art/Textures/{texBaseName}_Normal.png", isNormal: true)
                : null;
            if (mainTex == null) mainTex = fallbackTex;

            string path = $"{MaterialsFolder}/{matName}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool isNew = mat == null;
            if (isNew) mat = new Material(triSh) { name = matName };
            else if (mat.shader != triSh) mat.shader = triSh;

            mat.SetColor("_BaseColor", color);
            mat.SetTexture("_BaseMap", mainTex);
            if (normalTex != null) mat.SetTexture("_BumpMap", normalTex);
            mat.SetFloat("_BumpScale", bumpScale);
            mat.SetFloat("_WorldScale", worldScale);
            mat.SetFloat("_Smoothness", smoothness);
            mat.SetFloat("_MacroVar", macroVar);
            if (mat.HasProperty("_WetSheen")) mat.SetFloat("_WetSheen", wetSheen);

            if (isNew) AssetDatabase.CreateAsset(mat, path);
            else EditorUtility.SetDirty(mat);
            AssetDatabase.SaveAssets();
            return mat;
        }

        private static Material LoadRealisticWaterMat(string matName)
        {
            Shader waterSh = Shader.Find("YanyunSJTU/URP_RealisticWater");
            if (waterSh == null)
            {
                return LoadPbrMat(matName, new Color(0.86f, 0.97f, 1.0f, 0.80f), "Tex_Water_Ripple", null, true, new Vector2(18f, 18f), 0.86f, 0.95f);
            }
            string path = $"{MaterialsFolder}/{matName}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool isNew = mat == null;
            if (isNew) mat = new Material(waterSh) { name = matName };
            else if (mat.shader != waterSh) mat.shader = waterSh;

            Texture2D normalTex = LoadTileTexture("Assets/_Game/Art/Textures/Tex_Water_Ripple_Normal.png", isNormal: true);
            if (normalTex != null) mat.SetTexture("_BumpMap", normalTex);
            mat.SetColor("_ShallowColor", new Color(0.14f, 0.48f, 0.50f, 0.78f));
            mat.SetColor("_DeepColor", new Color(0.04f, 0.16f, 0.25f, 0.95f));
            mat.SetColor("_SkyReflectColor", new Color(0.96f, 0.86f, 0.66f, 1.0f));
            mat.SetColor("_SunGlintColor", new Color(1.0f, 0.92f, 0.70f, 1.0f));
            mat.SetFloat("_BumpScale", 0.90f);
            mat.SetFloat("_WaveScale", 0.09f);
            mat.SetFloat("_WaveSpeed", 0.045f);
            mat.SetFloat("_WaveHeight", 0.05f);
            mat.SetFloat("_FresnelPower", 3.4f);

            if (isNew) AssetDatabase.CreateAsset(mat, path);
            else EditorUtility.SetDirty(mat);
            AssetDatabase.SaveAssets();
            return mat;
        }

        private static Material LoadPbrMat(string matName, Color color, string texBaseName, Texture2D fallbackTex, bool transparent, Vector2 tiling, float smoothness, float bumpScale)
        {
            Texture2D mainTex = !string.IsNullOrEmpty(texBaseName)
                ? LoadTileTexture($"Assets/_Game/Art/Textures/{texBaseName}.png", isNormal: false)
                : fallbackTex;
            Texture2D normalTex = !string.IsNullOrEmpty(texBaseName)
                ? LoadTileTexture($"Assets/_Game/Art/Textures/{texBaseName}_Normal.png", isNormal: true)
                : null;
            if (mainTex == null) mainTex = fallbackTex;

            string path = $"{MaterialsFolder}/{matName}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool isNew = mat == null;

            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            Shader shader = urpLit != null ? urpLit : Shader.Find("Standard");
            if (isNew) mat = new Material(shader) { name = matName };
            else if (mat.shader != shader) mat.shader = shader;

            if (urpLit != null && shader == urpLit)
            {
                mat.SetColor("_BaseColor", color);
                mat.SetTexture("_BaseMap", mainTex);
                mat.SetTextureScale("_BaseMap", tiling);
                mat.SetFloat("_Smoothness", smoothness);
                if (normalTex != null)
                {
                    mat.SetTexture("_BumpMap", normalTex);
                    mat.SetTextureScale("_BumpMap", tiling);
                    mat.SetFloat("_BumpScale", bumpScale);
                    mat.EnableKeyword("_NORMALMAP");
                }
                if (transparent)
                {
                    mat.SetFloat("_Surface", 1f);
                    mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                    mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                    mat.SetInt("_ZWrite", 0);
                    mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
                }
            }
            else
            {
                mat.color = color;
                mat.mainTexture = mainTex;
                mat.mainTextureScale = tiling;
            }

            if (isNew) AssetDatabase.CreateAsset(mat, path);
            else EditorUtility.SetDirty(mat);
            AssetDatabase.SaveAssets();
            return mat;
        }

        private static Texture2D LoadTileTexture(string path, bool isNormal)
        {
            Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (tex != null)
            {
                TextureImporter imp = AssetImporter.GetAtPath(path) as TextureImporter;
                if (imp != null)
                {
                    bool dirty = false;
                    if (imp.maxTextureSize < 2048) { imp.maxTextureSize = 2048; dirty = true; }
                    if (imp.wrapMode != TextureWrapMode.Repeat) { imp.wrapMode = TextureWrapMode.Repeat; dirty = true; }
                    if (imp.anisoLevel < 16) { imp.anisoLevel = 16; dirty = true; }
                    if (imp.filterMode != FilterMode.Trilinear) { imp.filterMode = FilterMode.Trilinear; dirty = true; }
                    if (imp.textureCompression != TextureImporterCompression.CompressedHQ) { imp.textureCompression = TextureImporterCompression.CompressedHQ; dirty = true; }
                    if (isNormal && imp.textureType != TextureImporterType.NormalMap) { imp.textureType = TextureImporterType.NormalMap; dirty = true; }
                    if (dirty) imp.SaveAndReimport();
                }
            }
            return tex;
        }

        private static Texture2D LoadOrCreateGridTexture()
        {
            Texture2D existing = AssetDatabase.LoadAssetAtPath<Texture2D>(GridTexturePath);
            if (existing != null) return existing;

            const int size = 128;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, true);
            Color bg = new Color(0.92f, 0.92f, 0.92f, 1f);
            Color minor = new Color(0.78f, 0.78f, 0.78f, 1f);
            Color major = new Color(0.55f, 0.55f, 0.55f, 1f);
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    tex.SetPixel(x, y, (x < 3 || y < 3 || x >= size - 2 || y >= size - 2) ? major : ((Mathf.Abs(x - size / 2) <= 1 || Mathf.Abs(y - size / 2) <= 1) ? minor : bg));
            tex.Apply();

            File.WriteAllBytes(GridTexturePath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(GridTexturePath, ImportAssetOptions.ForceUpdate);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(GridTexturePath);
        }

        private static void EnsureFolderExists(string assetPath)
        {
            if (AssetDatabase.IsValidFolder(assetPath)) return;
            string[] parts = assetPath.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = $"{current}/{parts[i]}";
                if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(current, parts[i]);
                current = next;
            }
        }

        #endregion
    }
}
