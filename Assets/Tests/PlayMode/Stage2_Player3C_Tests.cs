using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using YanyunSJTU.Runtime;

namespace YanyunSJTU.Tests.PlayMode
{
    /// <summary>
    /// Stage 2 自动化 3C 试玩测试：通过 IPlayerInputSource 注入模拟按键，实机验证：
    /// 1. 地面走/跑移动与速度；
    /// 2. 弹反 0.25s 精准窗口与闪避无敌帧；
    /// 3. 一段跳(2.2m) + 二段轻功(3.8m) + 空中冲刺跨距；
    /// 4. 跳入思源湖触发 WaterReset 并安全复位至陆地；
    /// 5. TelemetryProvider 正常采集遥测数据。
    /// </summary>
    public class Stage2_Player3C_Tests
    {
        private sealed class ScriptedInputSource : IPlayerInputSource
        {
            public PlayerInputFrame CurrentFrame;
            public PlayerInputFrame SampleInput()
            {
                PlayerInputFrame frame = CurrentFrame;
                // 单帧触发信号在采样后自动清零
                CurrentFrame.JumpPressed = false;
                CurrentFrame.DodgePressed = false;
                CurrentFrame.AttackPressed = false;
                CurrentFrame.ParryPressed = false;
                return frame;
            }
        }

        private PlayerHFSM player;
        private TelemetryProvider telemetry;
        private ScriptedInputSource scriptedInput;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            SceneManager.LoadScene("SampleScene");
            yield return null;
            yield return null;

            player = Object.FindFirstObjectByType<PlayerHFSM>();
            Assert.IsNotNull(player, "SampleScene 中未找到 PlayerHFSM，请先执行 Stage2PlayerSetup。");

            telemetry = player.GetComponent<TelemetryProvider>();
            Assert.IsNotNull(telemetry, "Player_Yanyun 上未找到 TelemetryProvider。");

            scriptedInput = new ScriptedInputSource();
            player.SetInputSource(scriptedInput);

            // 等待几帧稳定落地
            for (int i = 0; i < 8; i++) yield return null;
        }

        [UnityTest]
        public IEnumerator T01_GroundWalkAndRun_MovesForwardAndTelemetrySamples()
        {
            Vector3 startPos = player.transform.position;
            scriptedInput.CurrentFrame.MoveAxis = new Vector2(0f, 1f);
            scriptedInput.CurrentFrame.SprintHeld = true;

            float elapsed = 0f;
            while (elapsed < 0.6f)
            {
                elapsed += Time.deltaTime;
                yield return null;
            }
            scriptedInput.CurrentFrame = default;

            float horizDist = Vector3.Distance(
                new Vector3(startPos.x, 0f, startPos.z),
                new Vector3(player.transform.position.x, 0f, player.transform.position.z));

            Debug.Log($"[Stage2Test] T01 疾跑 0.6s 水平位移={horizDist:F2}m, 遥测样本数={telemetry.SampleCount}");
            Assert.Greater(horizDist, 3.0f, "疾跑 0.6s 水平位移过短！");
            Assert.Greater(telemetry.SampleCount, 0, "TelemetryProvider 未采集到任何样本！");
        }

        [UnityTest]
        public IEnumerator T02_ParryAndDodge_TriggersWindowsAndStamina()
        {
            // 测试弹反 0.25s 窗口
            scriptedInput.CurrentFrame.ParryPressed = true;
            yield return null;
            yield return null;
            Assert.IsTrue(player.IsParrying, "按下弹反后应进入 IsParrying=true！");

            yield return new WaitForSeconds(0.32f);
            Assert.IsFalse(player.IsParrying, "弹反 0.25s 窗口结束后应恢复 IsParrying=false！");

            // 测试闪避无敌帧与体力消耗
            float staminaBefore = player.CurrentStamina;
            scriptedInput.CurrentFrame.MoveAxis = new Vector2(1f, 0f);
            scriptedInput.CurrentFrame.DodgePressed = true;
            yield return null;
            yield return null;
            Assert.IsTrue(player.IsInvincible, "闪避期间应触发无敌帧 IsInvincible=true！");
            Assert.Less(player.CurrentStamina, staminaBefore, "闪避应消耗体力！");

            yield return new WaitForSeconds(0.35f);
            Assert.IsFalse(player.IsInvincible, "闪避结束后应取消无敌帧！");
            scriptedInput.CurrentFrame = default;
        }

        [UnityTest]
        public IEnumerator T03_DoubleJumpAndAirDash_ReachesTargetHeightAndDistance()
        {
            Vector3 startPos = player.transform.position;
            float maxHeight = startPos.y;

            // 一段跳 + 前进
            scriptedInput.CurrentFrame.MoveAxis = new Vector2(0f, 1f);
            scriptedInput.CurrentFrame.SprintHeld = true;
            scriptedInput.CurrentFrame.JumpPressed = true;
            scriptedInput.CurrentFrame.JumpHeld = true;

            float elapsed = 0f;
            bool doubleJumped = false;
            bool airDashed = false;

            while (elapsed < 1.35f)
            {
                elapsed += Time.deltaTime;
                if (player.transform.position.y > maxHeight) maxHeight = player.transform.position.y;

                // 0.32s 触发二段轻功
                if (!doubleJumped && elapsed >= 0.32f)
                {
                    doubleJumped = true;
                    scriptedInput.CurrentFrame.JumpPressed = true;
                }
                // 0.65s 触发空中冲刺
                if (!airDashed && elapsed >= 0.65f)
                {
                    airDashed = true;
                    scriptedInput.CurrentFrame.DodgePressed = true;
                }
                yield return null;
            }
            scriptedInput.CurrentFrame = default;

            float peakRise = maxHeight - startPos.y;
            float horizSpan = Vector3.Distance(
                new Vector3(startPos.x, 0f, startPos.z),
                new Vector3(player.transform.position.x, 0f, player.transform.position.z));

            Debug.Log($"[Stage2Test] T03 二段轻功峰值高度={peakRise:F2}m, 水平跨距={horizSpan:F2}m");
            Assert.Greater(peakRise, 4.5f, "二段轻功组合起跳高度不足！");
            Assert.Greater(horizSpan, 11.0f, "二段轻功+空中冲刺水平跨距不足！");
        }

        [UnityTest]
        public IEnumerator T04_FallIntoSiyuanLake_EntersSwimmingAndCanJumpOut()
        {
            // 动态定位思源湖水面中心（兼容任意地图比例尺）
            GameObject waterObj = GameObject.Find("SiyuanLake_WaterSurface");
            Vector3 lakePos = waterObj != null ? waterObj.transform.position : new Vector3(-205f, 0f, 124f);

            CharacterController cc = player.GetComponent<CharacterController>();
            cc.enabled = false;
            player.transform.position = new Vector3(lakePos.x, lakePos.y + 0.6f, lakePos.z);
            cc.enabled = true;

            bool enteredSwimming = false;
            float elapsed = 0f;
            while (elapsed < 1.2f)
            {
                elapsed += Time.deltaTime;
                if (player.MainState == PlayerMainState.Swimming)
                {
                    enteredSwimming = true;
                    break;
                }
                yield return null;
            }

            Assert.IsTrue(enteredSwimming, "落入思源湖后应进入 Swimming 自由游泳状态（不再强制传回界碑）！");

            // 测试在水中按 Space 施展踏水轻功跃出水面
            scriptedInput.CurrentFrame.JumpPressed = true;
            yield return null;
            yield return null;
            Assert.AreEqual(PlayerMainState.Airborne, player.MainState, "在水中按空格应能踏水轻功跃出水面进入 Airborne！");
            scriptedInput.CurrentFrame = default;
            Debug.Log($"[Stage2Test] T04 Swimming={enteredSwimming}, WaterLeapState={player.CurrentStateName}");
        }
    }
}
