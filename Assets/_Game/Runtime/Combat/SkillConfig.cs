using System;
using UnityEngine;

namespace YanyunSJTU.Runtime
{
    /// <summary>
    /// 技能帧数据与打击感配置条目（数据驱动战斗架构）。
    /// 策划可直接在 Inspector 调优前摇、判定窗口、后摇、顿帧（HitStop）与相机震屏参数，无需改代码。
    /// </summary>
    [Serializable]
    public struct SkillFrameData
    {
        public string skillId;
        public string displayName;
        public float windupSeconds;
        public float activeHitSeconds;
        public float recoverySeconds;
        public float damage;
        public float postureDamage;
        public float range;
        [Range(-1f, 1f)] public float minForwardDot;
        public float knockbackForce;
        public float hitStopSeconds;
        public float cameraShakeAmplitude;
        public float cameraShakeDuration;
        public string swingSfxPath;
    }

    /// <summary>
    /// 战斗技能表 ScriptableObject（与 MovementConfig 同属数据驱动设计）。
    /// </summary>
    [CreateAssetMenu(fileName = "DefaultSkillConfig", menuName = "YanyunSJTU/Combat Skill Config")]
    public class SkillConfig : ScriptableObject
    {
        [Header("玩家轻击三段连招（数据驱动）")]
        public SkillFrameData[] playerLightCombo = new SkillFrameData[]
        {
            new SkillFrameData
            {
                skillId = "Player_Light_01",
                displayName = "燕云初式·斜掠",
                windupSeconds = 0.06f,
                activeHitSeconds = 0.14f,
                recoverySeconds = 0.16f,
                damage = 25f,
                postureDamage = 20f,
                range = 3.3f,
                minForwardDot = 0.15f,
                knockbackForce = 3.2f,
                hitStopSeconds = 0.045f,
                cameraShakeAmplitude = 0.12f,
                cameraShakeDuration = 0.10f,
                swingSfxPath = "Audio/sfx_sword_swing"
            },
            new SkillFrameData
            {
                skillId = "Player_Light_02",
                displayName = "燕云二式·回风",
                windupSeconds = 0.05f,
                activeHitSeconds = 0.15f,
                recoverySeconds = 0.18f,
                damage = 30f,
                postureDamage = 26f,
                range = 3.5f,
                minForwardDot = 0.10f,
                knockbackForce = 4.0f,
                hitStopSeconds = 0.055f,
                cameraShakeAmplitude = 0.16f,
                cameraShakeDuration = 0.12f,
                swingSfxPath = "Audio/sfx_sword_swing"
            },
            new SkillFrameData
            {
                skillId = "Player_Light_03",
                displayName = "燕云三式·破浪斩",
                windupSeconds = 0.08f,
                activeHitSeconds = 0.18f,
                recoverySeconds = 0.24f,
                damage = 42f,
                postureDamage = 40f,
                range = 3.9f,
                minForwardDot = 0.0f,
                knockbackForce = 6.0f,
                hitStopSeconds = 0.085f,
                cameraShakeAmplitude = 0.26f,
                cameraShakeDuration = 0.16f,
                swingSfxPath = "Audio/sfx_sword_swing"
            }
        };

        [Header("弹反反制反馈参数")]
        public float parryHitStopSeconds = 0.095f;
        public float parryShakeAmplitude = 0.30f;
        public float parryShakeDuration = 0.18f;

        public SkillFrameData GetComboStep(int stepIndex)
        {
            if (playerLightCombo == null || playerLightCombo.Length == 0)
            {
                return new SkillFrameData
                {
                    skillId = "Fallback_Light",
                    damage = 25f,
                    range = 3.2f,
                    minForwardDot = 0.2f,
                    knockbackForce = 3.5f,
                    hitStopSeconds = 0.045f,
                    cameraShakeAmplitude = 0.12f,
                    cameraShakeDuration = 0.10f,
                    swingSfxPath = "Audio/sfx_sword_swing"
                };
            }
            int idx = Mathf.Abs(stepIndex) % playerLightCombo.Length;
            return playerLightCombo[idx];
        }
    }
}
