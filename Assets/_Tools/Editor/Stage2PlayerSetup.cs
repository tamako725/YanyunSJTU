using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using YanyunSJTU.Runtime;

namespace YanyunSJTU.Editor
{
    /// <summary>
    /// Stage 2 工具：一键创建 MovementConfig SO，在思源门正北中轴线生成多部件可动宋韵侠客 Player_Yanyun
    /// （头颅+广檐竹斗笠+交领青衫+玉带+飘逸披风+双臂+双腿+长剑+程序化骨骼动画），
    /// 自动绑定 Main Camera 第三人称跟拍、TelemetryProvider 遥测探针与燕云风格 YanyunHudController。
    /// 菜单路径：YanyunTools/Stage2/1. Create MovementConfig & Spawn Player
    /// </summary>
    public static class Stage2PlayerSetup
    {
        private const string ConfigFolder = "Assets/_Game/Configs";
        private const string ConfigPath = "Assets/_Game/Configs/DefaultMovementConfig.asset";
        private const string PlayerName = "Player_Yanyun";
        private const string MainScenePath = "Assets/Scenes/SampleScene.unity";

        // 出生点：思源门正北中轴线，正对饮水思源界碑与思源湖（严格同步 MapScale）
        private static Vector3 SpawnPosition => SjtuBlockoutGenerator.ToWorld(-116f, 2.05f, 41f);

        public static void BatchSetupAndSaveScene()
        {
            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(MainScenePath, true)
            };
            var scene = EditorSceneManager.OpenScene(MainScenePath, OpenSceneMode.Single);
            SetupStage2Player();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[Stage2PlayerSetup] Batch mode setup & save complete.");
        }

        [MenuItem("YanyunTools/Stage2/1. Create MovementConfig & Spawn Player", false, 100)]
        public static void SetupStage2Player()
        {
            ProjectLayerSetup.EnsureRequiredLayers(logSummary: false);
            MovementConfig config = LoadOrCreateMovementConfig();

            GameObject existing = GameObject.Find(PlayerName);
            if (existing != null) Undo.DestroyObjectImmediate(existing);

            GameObject player = new GameObject(PlayerName);
            Undo.RegisterCreatedObjectUndo(player, "Spawn Player_Yanyun");
            player.transform.position = SpawnPosition;
            player.transform.rotation = Quaternion.identity;
            player.tag = "Player";

            CharacterController cc = player.AddComponent<CharacterController>();
            cc.height = 1.8f;
            cc.radius = 0.4f;
            cc.center = new Vector3(0f, 0.9f, 0f);
            cc.slopeLimit = 45f;
            cc.stepOffset = 0.45f;
            cc.skinWidth = 0.04f;

            // 构建 v5.0 CG 级高精二次元完整骨骼宋韵侠客（VRoid CC0 67骨 SkinnedMesh + 2K 五官发丝贴图 + 飘逸披风 + 宋韵古剑，彻底告别火柴小人！）
            Material matCape = CreatePbrTexMat("Assets/_Game/Art/Textures/Tex_Swordsman_Fabric.png", "Assets/_Game/Art/Textures/Tex_Swordsman_Fabric_Normal.png", new Vector2(1f, 1f), 0.32f, new Color(0.14f, 0.24f, 0.36f));
            matCape.SetColor("_BaseColor", new Color(0.24f, 0.38f, 0.54f));
            Material matGold = CreateUrpMat(new Color(0.94f, 0.78f, 0.32f), 0.78f);
            Material matBlade = CreateUrpMat(new Color(0.90f, 0.96f, 1.0f), 0.92f);

            GameObject visualRoot = new GameObject("Visual_Swordsman");
            visualRoot.transform.SetParent(player.transform, false);

            var rig = AnimeCharacterRigHelper.SpawnAnimeAvatar(
                AnimeCharacterRigHelper.MaleAvatarPath,
                visualRoot.transform,
                "AnimeHero_Rig",
                new Color(0.18f, 0.36f, 0.48f),
                uniformScale: 1.06f,
                relaxArmsForNpc: false);

            Renderer bodyRenderer = rig.MainRenderer;
            Transform torsoPivot = rig.Spine;
            Transform lLegPivot = rig.LeftLeg;
            Transform rLegPivot = rig.RightLeg;
            Transform lArmPivot = rig.LeftArm;
            Transform rArmPivot = rig.RightArm;

            // 披风挂在 visualRoot 正后方（-Z 为背后，确保披风永远披在背后绝不跑到胸前！）
            GameObject capePivot = new GameObject("Cape_Pivot");
            capePivot.transform.SetParent(visualRoot.transform, false);
            capePivot.transform.localPosition = new Vector3(0f, 1.38f, -0.15f);
            capePivot.transform.localRotation = Quaternion.identity;
            CreateCustomOrFallback(
                "Assets/_Game/Art/Models/Mesh_FlowingCape.obj", PrimitiveType.Cube, "Cape_FlowingCloth",
                capePivot.transform, Vector3.zero, new Vector3(0.82f, 0.96f, 0.85f), matCape);

            // 右手紧握宋韵古剑 Mesh_WuxiaSword.obj
            Transform swordParent = rig.RightHand != null ? rig.RightHand : visualRoot.transform;
            GameObject swordAnchor = new GameObject("Sword_Anchor");
            swordAnchor.transform.SetParent(swordParent, false);
            swordAnchor.transform.localPosition = rig.RightHand != null ? new Vector3(0.06f, -0.02f, 0.04f) : new Vector3(0.30f, 0.95f, 0.15f);
            swordAnchor.transform.localRotation = rig.RightHand != null ? Quaternion.Euler(0f, 90f, -85f) : Quaternion.identity;
            CreateCustomOrFallback(
                "Assets/_Game/Art/Models/Mesh_WuxiaSword.obj", PrimitiveType.Cube, "Sword_Jian",
                swordAnchor.transform, Vector3.zero, Vector3.one, matBlade);

            // 兜底：若 GLB 未加载成功则退回旧模型
            if (bodyRenderer == null)
            {
                bodyRenderer = CreatePart(PrimitiveType.Capsule, "Fallback_Body", visualRoot.transform, new Vector3(0f, 0.95f, 0f), new Vector3(0.45f, 0.95f, 0.45f), matCape);
            }

            // 精致宋韵武侠配饰：双肩鎏金披风扣、腰间玉带、鎏金带扣、翠玉佩与紫檀镶金剑鞘（大幅提升人物近景细节精度！）
            Material matJade = CreateUrpMat(new Color(0.24f, 0.86f, 0.62f), 0.85f);
            Material matCrimson = CreateUrpMat(new Color(0.76f, 0.16f, 0.14f), 0.45f);
            CreatePart(PrimitiveType.Sphere, "Hero_CapeClaspL", visualRoot.transform, new Vector3(-0.15f, 1.38f, 0.08f), new Vector3(0.055f, 0.055f, 0.032f), matGold);
            CreatePart(PrimitiveType.Sphere, "Hero_CapeClaspR", visualRoot.transform, new Vector3(0.15f, 1.38f, 0.08f), new Vector3(0.055f, 0.055f, 0.032f), matGold);
            CreatePart(PrimitiveType.Cube, "Hero_ClaspChain", visualRoot.transform, new Vector3(0f, 1.36f, 0.095f), new Vector3(0.28f, 0.016f, 0.016f), matGold);
            CreatePart(PrimitiveType.Cylinder, "Hero_JadeBelt", visualRoot.transform, new Vector3(0f, 0.98f, 0f), new Vector3(0.38f, 0.045f, 0.28f), matCape);
            CreatePart(PrimitiveType.Cube, "Hero_BeltBuckle", visualRoot.transform, new Vector3(0f, 0.98f, 0.145f), new Vector3(0.085f, 0.068f, 0.025f), matGold);
            CreatePart(PrimitiveType.Cylinder, "Hero_JadePendant", visualRoot.transform, new Vector3(-0.18f, 0.86f, 0.06f), new Vector3(0.075f, 0.015f, 0.075f), matJade, Quaternion.Euler(90f, 0f, 0f));
            CreatePart(PrimitiveType.Cylinder, "Hero_PendantTassel", visualRoot.transform, new Vector3(-0.18f, 0.74f, 0.06f), new Vector3(0.024f, 0.085f, 0.024f), matCrimson);
            // 左腰悬配精致紫檀镶金剑鞘 + 金鞘口 + 金鞘尾
            CreatePart(PrimitiveType.Cube, "Hero_Scabbard", visualRoot.transform, new Vector3(-0.24f, 0.86f, -0.06f), new Vector3(0.045f, 0.055f, 0.88f), matCape, Quaternion.Euler(24f, 8f, 0f));
            CreatePart(PrimitiveType.Cube, "Hero_ScabbardMouth", visualRoot.transform, new Vector3(-0.20f, 1.02f, 0.30f), new Vector3(0.056f, 0.066f, 0.09f), matGold, Quaternion.Euler(24f, 8f, 0f));
            CreatePart(PrimitiveType.Cube, "Hero_ScabbardTip", visualRoot.transform, new Vector3(-0.28f, 0.68f, -0.44f), new Vector3(0.052f, 0.062f, 0.14f), matGold, Quaternion.Euler(24f, 8f, 0f));

            // 立体 3D 弹反金环 & 3层月牙剑气刀光（彻底告别薄蓝片！）
            GameObject parryGo = new GameObject("FX_ParryRing");
            parryGo.transform.SetParent(visualRoot.transform, false);
            parryGo.transform.localPosition = new Vector3(0f, 1.02f, 0f);
            parryGo.AddComponent<SwordSlashVfxController>().Configure(SwordSlashVfxController.VfxKind.ParryBurst);
            parryGo.SetActive(false);

            GameObject atkGo = new GameObject("FX_LightAttackArc");
            atkGo.transform.SetParent(visualRoot.transform, false);
            atkGo.transform.localPosition = new Vector3(0f, 1.08f, 0.35f);
            atkGo.AddComponent<SwordSlashVfxController>().Configure(SwordSlashVfxController.VfxKind.SwordSlash);
            atkGo.SetActive(false);

            // 挂载组件
            player.AddComponent<KeyboardMouseInputSource>();
            PlayerHFSM hfsm = player.AddComponent<PlayerHFSM>();
            TelemetryProvider telemetry = player.AddComponent<TelemetryProvider>();
            PlayerAnimatorProcedural anim = player.AddComponent<PlayerAnimatorProcedural>();
            player.AddComponent<YanyunHudController>();

            anim.Configure(hfsm, torsoPivot, lLegPivot, rLegPivot, lArmPivot, rArmPivot, capePivot.transform, humanoidRig: rig.Root != null);

            Camera mainCam = Camera.main;
            if (mainCam == null)
            {
                GameObject camGo = new GameObject("Main Camera");
                camGo.tag = "MainCamera";
                mainCam = camGo.AddComponent<Camera>();
                camGo.AddComponent<AudioListener>();
            }
            ThirdPersonCameraController camCtrl = mainCam.GetComponent<ThirdPersonCameraController>();
            if (camCtrl == null) camCtrl = Undo.AddComponent<ThirdPersonCameraController>(mainCam.gameObject);
            camCtrl.Configure(player.transform, config.GroundMask);
            mainCam.transform.position = SpawnPosition + new Vector3(0f, 3.2f, -6.2f);
            mainCam.transform.LookAt(SpawnPosition + Vector3.up * 1.5f);

            hfsm.Configure(config, mainCam.transform, bodyRenderer, parryGo, atkGo);
            telemetry.Configure(hfsm);

            EditorUtility.SetDirty(player);
            Selection.activeGameObject = player;
            Debug.Log("[Stage2PlayerSetup] 已生成多部件可动宋韵侠客 Player_Yanyun + 燕云风格 HUD（罗盘/血条/任务追踪/开场指引）。");
        }

        private static Renderer CreateCustomOrFallback(string objAssetPath, PrimitiveType fallback, string name, Transform parent, Vector3 localPos, Vector3 localScale, Material mat)
        {
            Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(objAssetPath);
            if (mesh == null) return CreatePart(fallback, name, parent, localPos, localScale, mat);
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            go.layer = 0;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            return mr;
        }

        private static Renderer CreatePart(PrimitiveType type, string name, Transform parent, Vector3 localPos, Vector3 localScale, Material mat, Quaternion? localRot = null)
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
            Renderer r = go.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            return r;
        }

        private static Material CreatePbrTexMat(string albedoPath, string normalPath, Vector2 tiling, float smoothness, Color fallbackColor)
        {
            Shader animeSh = Shader.Find("YanyunSJTU/URP_AnimeWuxiaLit");
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            Material mat = new Material(animeSh != null ? animeSh : (urpLit != null ? urpLit : Shader.Find("Standard")));

            ForceHighResImport(albedoPath, isNormal: false);
            ForceHighResImport(normalPath, isNormal: true);

            Texture2D albedo = string.IsNullOrEmpty(albedoPath) ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(albedoPath);
            Texture2D normal = string.IsNullOrEmpty(normalPath) ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath);
            if (albedo != null)
            {
                mat.SetColor("_BaseColor", Color.white);
                mat.SetTexture("_BaseMap", albedo);
                mat.SetTextureScale("_BaseMap", tiling);
            }
            else
            {
                mat.SetColor("_BaseColor", fallbackColor);
            }
            if (normal != null)
            {
                mat.SetTexture("_BumpMap", normal);
                mat.SetFloat("_BumpScale", 0.9f);
                mat.EnableKeyword("_NORMALMAP");
            }
            mat.SetFloat("_Smoothness", smoothness);
            return mat;
        }

        private static void ForceHighResImport(string path, bool isNormal)
        {
            if (string.IsNullOrEmpty(path)) return;
            TextureImporter imp = AssetImporter.GetAtPath(path) as TextureImporter;
            if (imp == null) return;
            bool dirty = false;
            if (imp.maxTextureSize < 2048) { imp.maxTextureSize = 2048; dirty = true; }
            if (imp.anisoLevel < 16) { imp.anisoLevel = 16; dirty = true; }
            if (imp.textureCompression != TextureImporterCompression.CompressedHQ) { imp.textureCompression = TextureImporterCompression.CompressedHQ; dirty = true; }
            if (isNormal && imp.textureType != TextureImporterType.NormalMap) { imp.textureType = TextureImporterType.NormalMap; dirty = true; }
            if (dirty) imp.SaveAndReimport();
        }

        private static Material CreateUrpMat(Color color, float smoothness = 0.25f)
        {
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            Material mat = new Material(urpLit != null ? urpLit : Shader.Find("Standard"));
            mat.SetColor("_BaseColor", color);
            mat.color = color;
            mat.SetFloat("_Smoothness", smoothness);
            return mat;
        }

        private static MovementConfig LoadOrCreateMovementConfig()
        {
            if (!AssetDatabase.IsValidFolder(ConfigFolder)) AssetDatabase.CreateFolder("Assets/_Game", "Configs");
            MovementConfig config = AssetDatabase.LoadAssetAtPath<MovementConfig>(ConfigPath);
            if (config == null)
            {
                config = ScriptableObject.CreateInstance<MovementConfig>();
                AssetDatabase.CreateAsset(config, ConfigPath);
            }
            int ground = ProjectLayerSetup.GetLayerOrDefault("Ground");
            int roof = ProjectLayerSetup.GetLayerOrDefault("Roof");
            int climbable = ProjectLayerSetup.GetLayerOrDefault("Climbable");
            int water = ProjectLayerSetup.GetLayerOrDefault("Water");

            config.GroundMask = (1 << ground) | (1 << roof) | (1 << climbable) | (1 << 0);
            config.ClimbableMask = (1 << climbable) | (1 << roof) | (1 << ground);
            config.WaterMask = 1 << water;
            EditorUtility.SetDirty(config);
            AssetDatabase.SaveAssets();
            return config;
        }
    }
}
