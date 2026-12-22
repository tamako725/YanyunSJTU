using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using YanyunSJTU.Runtime;

namespace YanyunSJTU.Tests.PlayMode
{
    /// <summary>
    /// Stage 4 自动化探索闭环测试：验证 EventBus、QuestConfig.json、道具拾取、集齐两残卷自动破封、蹊跷计数、敲钟雾散光照过渡。
    /// </summary>
    public class Stage4_QuestLoop_Tests
    {
        [UnityTest]
        public IEnumerator T01_FullExplorationQuestAndBellAtmosphereLoop()
        {
            SceneManager.LoadScene("SampleScene");
            yield return null;
            yield return null;

            QuestSystem quests = Object.FindFirstObjectByType<QuestSystem>();
            AtmosphereController atmo = Object.FindFirstObjectByType<AtmosphereController>();
            InteractionController interact = Object.FindFirstObjectByType<InteractionController>();

            Assert.IsNotNull(quests, "未找到 QuestSystem");
            Assert.IsNotNull(atmo, "未找到 AtmosphereController");
            Assert.IsNotNull(interact, "未找到 InteractionController");

            // 1. 初始态为「雾锁南洋」
            Assert.AreEqual(0f, atmo.TransitionProgress, 0.01f);
            Assert.Greater(RenderSettings.fogDensity, 0.010f);

            // 2. 依次交互界碑、选课碑、桂花糕、残卷一、早八玉简、傀儡碑、残卷二
            Assert.IsTrue(interact.ForceInteractById("Boundary_Nanyang"));
            Assert.IsTrue(quests.IsQuestCompleted("Q_Main_01"));

            Assert.IsTrue(interact.ForceInteractById("Stele_Course"));
            Assert.IsTrue(quests.IsQuestCompleted("Q_Lore_CourseStele"));

            Assert.IsTrue(interact.ForceInteractById("FoodBox_Cake"));
            Assert.IsTrue(quests.IsQuestCompleted("Q_Encounter_BlackSwan"));

            Assert.IsTrue(interact.ForceInteractById("Scroll_01_Lake"));
            Assert.IsFalse(quests.IsSealBroken, "仅集齐残卷一时封印不应破碎");

            Assert.IsTrue(interact.ForceInteractById("Jade_Morning8"));
            Assert.IsTrue(interact.ForceInteractById("Stele_PuppetCtrl"));
            Assert.IsTrue(quests.IsQuestCompleted("Q_Lore_Morning8Puppet"));

            Assert.IsTrue(interact.ForceInteractById("Scroll_02_Eaves"));
            Assert.IsTrue(quests.IsSealBroken, "集齐两卷残卷后主馆天台封印必须自动破碎！");

            // 3. 蹊跷收集计数验证
            Assert.IsTrue(interact.ForceInteractById("Oddity_01"));
            Assert.IsTrue(interact.ForceInteractById("Oddity_02"));
            Assert.AreEqual(2, quests.OddityCount);

            // 4. 敲响思源古钟 → 验证雾散光照开始平滑过渡
            Assert.IsTrue(interact.ForceInteractById("Bell_Siyuan"));
            Assert.IsTrue(quests.IsBellRung);
            yield return new WaitForSeconds(0.6f);
            Assert.Greater(atmo.TransitionProgress, 0.1f, "敲钟后 AtmosphereController 应平滑过渡雾散晴空！");
            Assert.Less(RenderSettings.fogDensity, 0.013f, "敲钟后雾浓度应明显下降！");
        }
    }
}
