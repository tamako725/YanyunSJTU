using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using YanyunSJTU.Runtime;

namespace YanyunSJTU.Editor
{
    /// <summary>
    /// Stage 4 工具：一键生成 QuestConfig.json、创建 Yanyun_GameSystems（QuestSystem + AtmosphereController）、
    /// 为主角挂载 InteractionController 并生成 4 位带气泡台词的 NPC。
    /// 菜单路径：YanyunTools/Stage4/1. Setup Quest, Atmosphere & NPCs
    /// </summary>
    public static class Stage4QuestSetup
    {
        private const string MainScenePath = "Assets/Scenes/SampleScene.unity";
        private const string ResourcesFolder = "Assets/_Game/Resources";
        private const string QuestJsonPath = "Assets/_Game/Resources/QuestConfig.json";
        private const string SystemsRootName = "Yanyun_GameSystems";
        private const string NpcRootName = "SJTU_NPCs_Root";

        public static void BatchSetupAndSaveScene()
        {
            var scene = EditorSceneManager.OpenScene(MainScenePath, OpenSceneMode.Single);
            // 顺手修复 Stage 3 扫描到的 Pavilion_IslandBase_Visual 误设 Layer=Ground 问题
            GameObject pavVis = GameObject.Find("Pavilion_IslandBase_Visual");
            if (pavVis != null) pavVis.layer = 0;

            SetupStage4();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[Stage4QuestSetup] Batch mode setup & save complete.");
        }

        [MenuItem("YanyunTools/Stage4/1. Setup Quest, Atmosphere & NPCs", false, 300)]
        public static void SetupStage4()
        {
            WriteQuestConfigJson();

            // 1. 创建或重建系统节点
            GameObject existingSys = GameObject.Find(SystemsRootName);
            if (existingSys != null) Undo.DestroyObjectImmediate(existingSys);

            GameObject sysRoot = new GameObject(SystemsRootName);
            Undo.RegisterCreatedObjectUndo(sysRoot, "Create Yanyun_GameSystems");
            sysRoot.AddComponent<QuestSystem>();
            sysRoot.AddComponent<AtmosphereController>();
            sysRoot.AddComponent<NarrativeDirector>();

            // 2. 为主角挂载 InteractionController
            PlayerHFSM player = Object.FindFirstObjectByType<PlayerHFSM>();
            if (player != null && player.GetComponent<InteractionController>() == null)
            {
                Undo.AddComponent<InteractionController>(player.gameObject);
            }

            // 3. 生成 7 位有血有肉的互动 NPC（广场引路 + 四大可入内建筑大厅驻守，彻底告别孤单跑图！）
            GameObject existingNpcs = GameObject.Find(NpcRootName);
            if (existingNpcs != null) Undo.DestroyObjectImmediate(existingNpcs);
            GameObject npcRoot = new GameObject(NpcRootName);
            Undo.RegisterCreatedObjectUndo(npcRoot, "Spawn SJTU NPCs");

            // 出生点正前方：同门师姐「沈清音」迎接主角，交代核心剧情动机！（Y=2.06 齐平路面，双脚绝不陷入地面）
            SpawnNpc(npcRoot.transform, "NPC_01_ShenQingyin", "师姐·沈清音", SjtuBlockoutGenerator.ToWorld(-114.2f, 2.06f, 43.2f),
                "师弟你终于来了！快按 [E] 听我说清源师兄与两卷残卷的真相！", new Color(0.24f, 0.56f, 0.66f));
            SpawnNpc(npcRoot.transform, "NPC_01_Sweeper", "扫地老伯", SjtuBlockoutGenerator.ToWorld(-110f, 2.06f, 46f),
                "少侠且留步！大雾锁住南洋，不妨按 [E] 听老伯细说原委。", new Color(0.45f, 0.38f, 0.32f));
            SpawnNpc(npcRoot.transform, "NPC_02_Student", "焦虑学子", SjtuBlockoutGenerator.ToWorld(-124f, 2.06f, 48f),
                "早八傀儡巡逻太严了！按 [E] 聊聊怎么拿早八玉简或踩青风柱飞过去！", new Color(0.28f, 0.46f, 0.68f));
            SpawnNpc(npcRoot.transform, "NPC_03_CourseA", "选课学子甲", SjtuBlockoutGenerator.ToWorld(-103f, 2.06f, 47f),
                "这选课碑裂成两半，东中院里还藏着高数秘籍呢！", new Color(0.32f, 0.54f, 0.44f));

            // 驻守在【包玉刚图书馆】室内大厅内
            SpawnNpc(npcRoot.transform, "NPC_04_CourseB", "古籍管理员·温如玉", SjtuBlockoutGenerator.ToWorld(-114f, 2.12f, 90.5f),
                "欢迎步入包图古籍大厅！按 [E] 了解《建校星图》秘藏。", new Color(0.58f, 0.36f, 0.56f));
            // 驻守在【东中院】室内阶梯教室内
            SpawnNpc(npcRoot.transform, "NPC_05_DongZhongProf", "高数助教·陈子墨", SjtuBlockoutGenerator.ToWorld(0f, 2.12f, 75f),
                "欢迎来到东中院大教室！按 [E] 听我讲微积散人的破招秘诀！", new Color(0.36f, 0.44f, 0.64f));
            // 驻守在【图书馆主馆一层大厅】室内
            SpawnNpc(npcRoot.transform, "NPC_06_MainLibGuard", "守阁侠客·秦朗", SjtuBlockoutGenerator.ToWorld(1.5f, 2.12f, 118.5f),
                "主馆大厅在此！按 [E] 打听二楼残卷二与直登天台的御风捷径！", new Color(0.68f, 0.32f, 0.28f));
            // 驻守在【菁菁堂大礼堂】室内
            SpawnNpc(npcRoot.transform, "NPC_07_JingJingActor", "话剧社长·苏晚晴", SjtuBlockoutGenerator.ToWorld(-76f, 2.12f, 93f),
                "欢迎步入菁菁堂大礼堂！按 [E] 听听清源师兄当年的舞台往事。", new Color(0.72f, 0.42f, 0.52f));

            Debug.Log("[Stage4QuestSetup] Stage 4 任务配置、EventBus 探索系统、宋韵雾效与 8 位内外景互动 NPC 装配完成！");
        }

        private static void WriteQuestConfigJson()
        {
            if (!AssetDatabase.IsValidFolder(ResourcesFolder))
            {
                AssetDatabase.CreateFolder("Assets/_Game", "Resources");
            }

            const string json = @"{
  ""quests"": [
    {
      ""id"": ""Q_Main_01"",
      ""category"": ""Main"",
      ""title"": ""序幕：雾锁南洋"",
      ""objective"": ""前往思源门中轴线点亮【界碑·饮水思源】"",
      ""requiredItem"": """",
      ""rewardNote"": ""解锁存档点与主线指引""
    },
    {
      ""id"": ""Q_Main_02A"",
      ""category"": ""Main"",
      ""title"": ""第一幕：湖心旧事"",
      ""objective"": ""跨越思源湖登岛取得《残卷一·湖畔手札》与《早八玉简》"",
      ""requiredItem"": ""Scroll_01_Lake"",
      ""rewardNote"": ""揭开师徒湖畔争执旧事""
    },
    {
      ""id"": ""Q_Main_02B"",
      ""category"": ""Main"",
      ""title"": ""第二幕：飞檐寻真"",
      ""objective"": ""攀登图书馆主馆二层东侧飞檐取得《残卷二·天元反证》"",
      ""requiredItem"": ""Scroll_02_Eaves"",
      ""rewardNote"": ""两卷共鸣，破碎主馆顶楼封印""
    },
    {
      ""id"": ""Q_Main_03"",
      ""category"": ""Main"",
      ""title"": ""第三幕：主馆问道"",
      ""objective"": ""击败主馆天台【数理剑尊·微积散人】化解执念"",
      ""requiredItem"": """",
      ""rewardNote"": ""开启思源古钟""
    },
    {
      ""id"": ""Q_Main_04"",
      ""category"": ""Main"",
      ""title"": ""尾声：钟鸣雾散"",
      ""objective"": ""敲响图书馆主馆顶楼【思源古钟】，见证 3s 雾散晴空"",
      ""requiredItem"": """",
      ""rewardNote"": ""全区域探索闭环达成""
    },
    {
      ""id"": ""Q_Lore_CourseStele"",
      ""category"": ""Lore"",
      ""title"": ""万事知：选课碑残铭"",
      ""objective"": ""调查思源门东侧碎裂选课碑"",
      ""requiredItem"": ""Rubbing_CourseStele"",
      ""rewardNote"": ""解锁交大选课轶事""
    },
    {
      ""id"": ""Q_Lore_Morning8Puppet"",
      ""category"": ""Lore"",
      ""title"": ""万事知：早八傀儡志"",
      ""objective"": ""使用早八玉简口令使主图巡逻傀儡休眠"",
      ""requiredItem"": ""Jade_Morning8"",
      ""rewardNote"": ""解锁早八木偶秘辛""
    },
    {
      ""id"": ""Q_Encounter_BlackSwan"",
      ""category"": ""Encounter"",
      ""title"": ""奇遇：墨羽霸王"",
      ""objective"": ""拾取桂花糕投喂思源湖黑天鹅使其进入和平态"",
      ""requiredItem"": ""Cake_Osmanthus"",
      ""rewardNote"": ""黑天鹅转为和平阵营""
    }
  ]
}";
            File.WriteAllText(QuestJsonPath, json, Encoding.UTF8);
            AssetDatabase.ImportAsset(QuestJsonPath, ImportAssetOptions.ForceUpdate);
        }

        private static void SpawnNpc(Transform parent, string id, string displayName, Vector3 pos, string line, Color color)
        {
            GameObject npc = new GameObject(id);
            npc.transform.SetParent(parent, false);
            npc.transform.position = pos;

            // 根据 NPC 角色身份自动匹配男女高精 VRoid 二次元模型（彻底告别火柴小人！）
            string glbPath = AnimeCharacterRigHelper.MaleAvatarPath;
            if (id.Contains("ShenQingyin")) glbPath = AnimeCharacterRigHelper.FemaleAvatarAPath;
            else if (id.Contains("CourseB") || id.Contains("JingJingActor")) glbPath = AnimeCharacterRigHelper.FemaleAvatarBPath;

            var rig = AnimeCharacterRigHelper.SpawnAnimeAvatar(glbPath, npc.transform, $"{id}_AnimeRig", color, uniformScale: 1.03f, relaxArmsForNpc: true);
            if (rig.Root == null)
            {
                Shader sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                Material mat = new Material(sh);
                mat.SetColor("_BaseColor", color);
                AddNpcObjPart(npc.transform, "Assets/_Game/Art/Models/Mesh_HanfuTorso.obj", "Robe", new Vector3(0f, 0.88f, 0f), mat);
            }

            NpcBubbleActor bubble = npc.AddComponent<NpcBubbleActor>();
            bubble.Configure(id, displayName, line);
        }

        private static void AddNpcObjPart(Transform parent, string meshPath, string name, Vector3 localPos, Material mat)
        {
            Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            if (mesh == null) return;
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
        }
    }
}
