using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using YanyunSJTU.Runtime;

namespace YanyunSJTU.Editor
{
    /// <summary>
    /// Stage 5 工具：为主角挂载 CombatActor，并生成多部件辨识度敌对单位（附带头顶血条与红光弹反预警 UI）：
    ///   - Elite_01_BlackSwan（移至思源湖东北岸 (-105, 2, 74)，距出生点 >33m，绝不再进图就挨打！）
    ///   - Mob_01_Puppet / Mob_02_Puppet（红甲执戟早八巡逻傀儡）
    ///   - Boss_01_MicroCalc（紫金道袍+悬浮三剑 · 数理剑尊微积散人）
    /// 菜单路径：YanyunTools/Stage5/1. Spawn Enemies & Boss
    /// </summary>
    public static class Stage5CombatSetup
    {
        private const string MainScenePath = "Assets/Scenes/SampleScene.unity";
        private const string EnemiesRootName = "SJTU_Enemies_Root";

        public static void BatchSetupAndSaveScene()
        {
            var scene = EditorSceneManager.OpenScene(MainScenePath, OpenSceneMode.Single);
            SetupStage5Combat();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[Stage5CombatSetup] Batch mode setup & save complete.");
        }

        [MenuItem("YanyunTools/Stage5/1. Spawn Enemies & Boss", false, 400)]
        public static void SetupStage5Combat()
        {
            int enemyLayer = ProjectLayerSetup.GetLayerOrDefault("Enemy");

            SkillConfig skillCfg = AssetDatabase.LoadAssetAtPath<SkillConfig>("Assets/_Game/Configs/DefaultSkillConfig.asset");
            if (skillCfg == null)
            {
                skillCfg = ScriptableObject.CreateInstance<SkillConfig>();
                AssetDatabase.CreateAsset(skillCfg, "Assets/_Game/Configs/DefaultSkillConfig.asset");
                AssetDatabase.SaveAssets();
            }

            PlayerHFSM player = Object.FindFirstObjectByType<PlayerHFSM>();
            if (player != null)
            {
                CombatActor pCombat = player.GetComponent<CombatActor>();
                if (pCombat == null) pCombat = Undo.AddComponent<CombatActor>(player.gameObject);
                pCombat.Configure("Player_Yanyun", playerFlag: true, hp: 200f, config: skillCfg);
            }

            GameObject existing = GameObject.Find(EnemiesRootName);
            if (existing != null) Undo.DestroyObjectImmediate(existing);

            GameObject root = new GameObject(EnemiesRootName);
            Undo.RegisterCreatedObjectUndo(root, "Spawn Stage 5 Enemies");

            // 1. Elite_01 墨羽霸王·黑天鹅（思源湖东北岸，远离出生点）
            GameObject swan = CreateEnemyContainer(root.transform, "Elite_01_BlackSwan", SjtuBlockoutGenerator.ToWorld(-103f, 2f, 76f), new Vector3(1.1f, 1.1f, 1.4f), enemyLayer);
            BuildBlackSwanVisual(swan.transform);
            swan.AddComponent<CombatActor>().Configure("Elite_01_BlackSwan", false, 120f);
            swan.AddComponent<BlackSwanAI>();
            swan.AddComponent<EnemyHealthBarUI>().Configure("墨羽霸王 · 黑天鹅", 1.75f);

            // 2. Mob_01 / Mob_02 早八巡逻傀儡（主图一层南侧 & 二层西侧连廊）
            Vector3 libCenter = SjtuBlockoutGenerator.ToWorld(4f, 2f, 122f);
            GameObject mob1 = CreateEnemyContainer(root.transform, "Mob_01_Puppet", new Vector3(libCenter.x - 4f, 6f, libCenter.z - 12f), new Vector3(0.8f, 1.8f, 0.8f), enemyLayer);
            BuildPuppetVisual(mob1.transform);
            mob1.AddComponent<CombatActor>().Configure("Mob_01_Puppet", false, 80f);
            PuppetAI ai1 = mob1.AddComponent<PuppetAI>();
            ai1.ConfigurePatrol(new Vector3(libCenter.x - 14f, 6f, libCenter.z - 12f), new Vector3(libCenter.x + 14f, 6f, libCenter.z - 12f));
            mob1.AddComponent<EnemyHealthBarUI>().Configure("早八巡逻傀儡·甲", 2.35f);

            Vector3 westCorr = SjtuBlockoutGenerator.ToWorld(-10f, 12f, 122f);
            GameObject mob2 = CreateEnemyContainer(root.transform, "Mob_02_Puppet", westCorr, new Vector3(0.8f, 1.8f, 0.8f), enemyLayer);
            BuildPuppetVisual(mob2.transform);
            mob2.AddComponent<CombatActor>().Configure("Mob_02_Puppet", false, 80f);
            PuppetAI ai2 = mob2.AddComponent<PuppetAI>();
            ai2.ConfigurePatrol(westCorr + new Vector3(0f, 0f, -7f), westCorr + new Vector3(0f, 0f, 7f));
            mob2.AddComponent<EnemyHealthBarUI>().Configure("早八巡逻傀儡·乙", 2.35f);

            // 3. Boss_01 数理剑尊·微积散人（图书馆主馆顶楼天台 Y=18m）
            GameObject boss = CreateEnemyContainer(root.transform, "Boss_01_MicroCalc", new Vector3(libCenter.x, 18f, libCenter.z), new Vector3(1.1f, 2.2f, 1.1f), enemyLayer);
            BuildBossVisual(boss.transform);
            boss.AddComponent<CombatActor>().Configure("Boss_01_MicroCalc", false, 200f);
            boss.AddComponent<BossMicroCalcAI>();
            boss.AddComponent<EnemyHealthBarUI>().Configure("数理剑尊 · 微积散人", 2.95f);

            Debug.Log("[Stage5CombatSetup] 已生成多部件黑天鹅（移至思源湖东北岸远离出生点）、双早八傀儡武士与紫金飞剑 Boss，全部附带头顶血条与弹反预警。");
        }

        private static GameObject CreateEnemyContainer(Transform parent, string name, Vector3 bottomPos, Vector3 colSize, int layer)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = bottomPos;
            go.layer = layer;
            BoxCollider box = go.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, colSize.y * 0.5f, 0f);
            box.size = colSize;
            return go;
        }

        private static void BuildBlackSwanVisual(Transform parent)
        {
            Material matBlack = CreateUrpMat(new Color(0.10f, 0.10f, 0.13f));
            Material matBeak = CreateUrpMat(new Color(0.90f, 0.22f, 0.16f));
            Mesh swanMesh = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/_Game/Art/Models/Mesh_BlackSwan.obj");
            if (swanMesh != null)
            {
                GameObject go = new GameObject("Swan_SmoothMesh");
                go.transform.SetParent(parent, false);
                go.transform.localScale = Vector3.one * 1.15f;
                go.layer = 0;
                go.AddComponent<MeshFilter>().sharedMesh = swanMesh;
                go.AddComponent<MeshRenderer>().sharedMaterial = matBlack;
                CreatePart(PrimitiveType.Cube, "Swan_WingL", parent, new Vector3(-0.42f, 0.56f, -0.04f), new Vector3(0.08f, 0.34f, 0.78f), matBlack, Quaternion.Euler(0f, 0f, 24f));
                CreatePart(PrimitiveType.Cube, "Swan_WingR", parent, new Vector3(0.42f, 0.56f, -0.04f), new Vector3(0.08f, 0.34f, 0.78f), matBlack, Quaternion.Euler(0f, 0f, -24f));
                CreatePart(PrimitiveType.Cube, "Swan_BeakTip", parent, new Vector3(0f, 1.33f, 0.88f), new Vector3(0.08f, 0.06f, 0.16f), matBeak);
                return;
            }
            CreatePart(PrimitiveType.Sphere, "Swan_Body", parent, new Vector3(0f, 0.45f, 0f), new Vector3(0.75f, 0.55f, 1.1f), matBlack);
        }

        private static void BuildPuppetVisual(Transform parent)
        {
            var rig = AnimeCharacterRigHelper.SpawnAnimeAvatar(
                AnimeCharacterRigHelper.MaleAvatarPath, parent, "Puppet_AnimeRig",
                new Color(0.68f, 0.18f, 0.16f), uniformScale: 1.06f, relaxArmsForNpc: true);
            Material matWood = CreateUrpMat(new Color(0.48f, 0.32f, 0.20f));
            Material matSteel = CreateUrpMat(new Color(0.86f, 0.90f, 0.95f));
            CreatePart(PrimitiveType.Cylinder, "Puppet_SpearShaft", parent, new Vector3(0.38f, 1.15f, 0.20f), new Vector3(0.04f, 1.05f, 0.04f), matWood);
            CreatePart(PrimitiveType.Cube, "Puppet_SpearHead", parent, new Vector3(0.38f, 2.25f, 0.20f), new Vector3(0.07f, 0.32f, 0.12f), matSteel);
            if (rig.Root == null)
            {
                CreatePart(PrimitiveType.Capsule, "Puppet_Fallback", parent, new Vector3(0f, 0.95f, 0f), new Vector3(0.5f, 0.95f, 0.5f), CreateUrpMat(new Color(0.56f, 0.20f, 0.18f)));
            }
        }

        private static void BuildBossVisual(Transform parent)
        {
            var rig = AnimeCharacterRigHelper.SpawnAnimeAvatar(
                AnimeCharacterRigHelper.MaleAvatarPath, parent, "Boss_AnimeRig",
                new Color(0.34f, 0.14f, 0.52f), uniformScale: 1.24f, relaxArmsForNpc: true);
            Material matGold = CreateUrpMat(new Color(0.96f, 0.80f, 0.28f));
            Material matSword = CreateUrpMat(new Color(0.68f, 0.94f, 1.0f));
            Mesh swordMesh = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/_Game/Art/Models/Mesh_WuxiaSword.obj");
            // 背后三柄悬浮灵剑（剑尊气象！）
            Vector3[] offsets = { new Vector3(-0.85f, 1.95f, -0.38f), new Vector3(0f, 2.30f, -0.45f), new Vector3(0.85f, 1.95f, -0.38f) };
            float[] zRots = { 22f, 0f, -22f };
            for (int i = 0; i < 3; i++)
            {
                if (swordMesh != null)
                {
                    GameObject sw = new GameObject($"Boss_FlyingSword_{i}");
                    sw.transform.SetParent(parent, false);
                    sw.transform.localPosition = offsets[i];
                    sw.transform.localRotation = Quaternion.Euler(0f, 0f, zRots[i]);
                    sw.transform.localScale = Vector3.one * 1.35f;
                    sw.AddComponent<MeshFilter>().sharedMesh = swordMesh;
                    sw.AddComponent<MeshRenderer>().sharedMaterial = matSword;
                }
                else
                {
                    CreatePart(PrimitiveType.Cube, $"Boss_FlyingSword_{i}", parent, offsets[i], new Vector3(0.07f, 1.25f, 0.08f), matSword, Quaternion.Euler(0f, 0f, zRots[i]));
                }
            }
            if (rig.Root == null)
            {
                CreatePart(PrimitiveType.Capsule, "Boss_Fallback", parent, new Vector3(0f, 1.1f, 0f), new Vector3(0.6f, 1.1f, 0.6f), matGold);
            }
        }

        private static void CreatePart(PrimitiveType type, string name, Transform parent, Vector3 localPos, Vector3 localScale, Material mat, Quaternion? localRot = null)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            if (localRot.HasValue) go.transform.localRotation = localRot.Value;
            go.layer = 0;
            Collider col = go.GetComponent<Collider>();
            if (col != null) Object.DestroyImmediate(col);
            go.GetComponent<Renderer>().sharedMaterial = mat;
        }

        private static Material CreateUrpMat(Color color)
        {
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            Material mat = new Material(urpLit != null ? urpLit : Shader.Find("Standard"));
            mat.SetColor("_BaseColor", color);
            mat.color = color;
            return mat;
        }
    }
}
