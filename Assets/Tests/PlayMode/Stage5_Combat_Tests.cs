using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using YanyunSJTU.Runtime;

namespace YanyunSJTU.Tests.PlayMode
{
    /// <summary>
    /// Stage 5 自动化战斗闭环测试：验证黑天鹅喂食和平态、傀儡口令休眠、Boss 弹反 2s 硬直、P2 矩阵红圈 AOE 与击败 Boss 推进主线。
    /// </summary>
    public class Stage5_Combat_Tests
    {
        private sealed class ParryInputSource : IPlayerInputSource
        {
            public bool TriggerParry;
            public PlayerInputFrame SampleInput()
            {
                PlayerInputFrame f = new PlayerInputFrame { ParryPressed = TriggerParry };
                TriggerParry = false;
                return f;
            }
        }

        [UnityTest]
        public IEnumerator T01_EnemiesAndBossCombatStateMachines_AllPass()
        {
            SceneManager.LoadScene("SampleScene");
            for (int i = 0; i < 10; i++) yield return null;

            PlayerHFSM player = Object.FindFirstObjectByType<PlayerHFSM>();
            CombatActor playerCombat = player.GetComponent<CombatActor>();
            BlackSwanAI swan = Object.FindFirstObjectByType<BlackSwanAI>();
            PuppetAI[] puppets = Object.FindObjectsByType<PuppetAI>(FindObjectsSortMode.None);
            BossMicroCalcAI boss = Object.FindFirstObjectByType<BossMicroCalcAI>();
            CombatActor bossCombat = boss.GetComponent<CombatActor>();
            QuestSystem quests = Object.FindFirstObjectByType<QuestSystem>();

            Assert.IsNotNull(swan, "未找到 BlackSwanAI");
            Assert.GreaterOrEqual(puppets.Length, 2, "应至少有 2 只 PuppetAI");
            Assert.IsNotNull(boss, "未找到 BossMicroCalcAI");

            // 1. 黑天鹅喂食桂花糕切换至 Eat 和平态
            EventBus.Publish(new EnemyCommandEvent { EnemyTag = "BlackSwan", Command = "FeedSwan" });
            Assert.AreEqual(BlackSwanState.Eat, swan.State);

            // 2. 早八玉简口令使傀儡进入 Sleep(30s)
            EventBus.Publish(new EnemyCommandEvent { EnemyTag = "Puppet", Command = "SleepPuppets" });
            foreach (PuppetAI p in puppets)
            {
                Assert.AreEqual(PuppetState.Sleep, p.State);
            }

            // 3. Boss 战：玩家触发 0.25s 弹反，精准反制 Boss 极限突刺 -> Boss 进入 Stagger(2s)
            ParryInputSource parryInput = new ParryInputSource();
            player.SetInputSource(parryInput);
            boss.EnterCombat();
            Assert.AreEqual(BossState.Phase1, boss.State);

            parryInput.TriggerParry = true;
            yield return null;
            yield return null;
            Assert.IsTrue(player.IsParrying);

            float hpBefore = playerCombat.CurrentHp;
            boss.ExecuteLimitThrust();
            Assert.AreEqual(hpBefore, playerCombat.CurrentHp, "弹反成功时玩家不应掉血！");
            Assert.AreEqual(BossState.Stagger, boss.State, "Boss 极限突刺被弹反后应进入 Stagger 硬直！");

            // 4. 将 Boss 血量打至 ≤50% -> 进入 Phase2 并生成 3 个半径 4m 红圈 AOE
            bossCombat.ReceiveAttack(playerCombat, 110f, Vector3.zero, false);
            // 从 Stagger 恢复或直接进入 Phase2：对 Phase1 再次验证半血切 Phase2
            yield return new WaitForSeconds(2.1f);
            Assert.AreEqual(BossState.Phase2, boss.State, "Boss 血量 ≤50% 恢复后应处于 Phase2！");
            boss.SpawnMatrixAoeRing();
            Assert.GreaterOrEqual(boss.ActiveAoeCount, 3, "Boss Phase2 应生成至少 3 个矩阵剑阵 AOE 红圈！");

            // 5. 击败 Boss -> 推进主线至 Q_Main_04
            bossCombat.ReceiveAttack(playerCombat, 150f, Vector3.zero, false);
            Assert.AreEqual(BossState.Defeated, boss.State);
            Assert.IsTrue(quests.IsBossDefeated, "击败 Boss 后 QuestSystem 应记录 IsBossDefeated=true！");
        }
    }
}
