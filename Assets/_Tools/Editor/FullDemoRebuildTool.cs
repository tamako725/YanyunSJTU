using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using YanyunSJTU.Runtime;

namespace YanyunSJTU.Editor
{
    /// <summary>
    /// 一键全量重建工具（v6.0 米哈游客户端全对齐版）：
    ///   按顺序执行 Stage 1（实体建筑+地图）-> Stage 1 锚点 -> Stage 2 侠客与 UGUI HUD ->
    ///   Stage 4 任务/NPC/雾效 -> Stage 5 零GC技能战斗与敌人 -> ClientCore（对象池/资源管理/存档/音频/UGUI框架），
    ///   并自动保存 SampleScene。
    /// 菜单路径：YanyunTools/One-Click Rebuild Full Demo Scene
    /// </summary>
    public static class FullDemoRebuildTool
    {
        private const string MainScenePath = "Assets/Scenes/SampleScene.unity";
        private const string CoreSystemsName = "System_ClientCore";

        [MenuItem("YanyunTools/One-Click Rebuild Full Demo Scene", false, 1)]
        public static void RebuildFullDemoScene()
        {
            var scene = EditorSceneManager.OpenScene(MainScenePath, OpenSceneMode.Single);

            ProjectLayerSetup.EnsureRequiredLayers(logSummary: false);
            SetupClientCoreSystems();
            SjtuBlockoutGenerator.GenerateBlockout();
            AnchorGenerator.GenerateAnchors();
            Stage2PlayerSetup.SetupStage2Player();
            Stage4QuestSetup.SetupStage4();
            Stage5CombatSetup.SetupStage5Combat();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);

            Debug.Log("[FullDemoRebuildTool] v6.0 全套《燕云交大》场景已一键重建并保存（UGUI分层动静分离框架 + 零GC战斗注册表/SkillConfig顿帧震屏 + 音频池/古风BGM + 异步资源管理 + JSON存档系统）。");
        }

        private static void SetupClientCoreSystems()
        {
            GameObject existing = GameObject.Find(CoreSystemsName);
            if (existing != null) Object.DestroyImmediate(existing);

            GameObject core = new GameObject(CoreSystemsName);
            core.AddComponent<AssetManager>();
            core.AddComponent<AudioManager>();
            core.AddComponent<SaveSystem>();
            core.AddComponent<CombatVfxPool>();
            core.AddComponent<UIManager>();
        }
    }
}
