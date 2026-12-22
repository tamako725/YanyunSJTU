using UnityEngine;

namespace YanyunSJTU.Runtime
{
    /// <summary>
    /// Stage 2：主角 3C 轻功与动作参数配置（ScriptableObject 数据驱动，零魔法数字）。
    /// 尺度基准：身高 1.8m、半径 0.4m、一段跳 2.2m、二段轻功 3.8m、二段跳+空中冲刺最大水平跨距 ~16.0m。
    /// </summary>
    [CreateAssetMenu(fileName = "DefaultMovementConfig", menuName = "YanyunSJTU/Movement Config", order = 1)]
    public class MovementConfig : ScriptableObject
    {
        [Header("1. 地面移动 (Grounded)")]
        [Min(0.5f)] public float WalkSpeed = 5.5f;
        [Min(1.0f)] public float RunSpeed = 9.2f;
        [Min(1.0f)] public float GroundAcceleration = 48f;
        [Min(1.0f)] public float AirControlAcceleration = 22f;
        [Range(0.02f, 0.3f)] public float RotationSmoothTime = 0.08f;

        [Header("2. 轻功跳跃与缓降 (Airborne)")]
        public float Gravity = -28f;
        [Range(1.0f, 2.0f)] public float FallGravityMultiplier = 1.25f;
        [Min(0.5f)] public float FirstJumpHeight = 2.2f;
        [Min(1.0f)] public float DoubleJumpHeight = 3.8f;
        [Range(0f, 0.3f)] public float CoyoteTime = 0.12f;
        [Range(0f, 0.3f)] public float JumpBufferTime = 0.12f;
        public float GlideMaxFallSpeed = -3.0f;

        [Header("3. 空中冲刺 (AirDash)")]
        [Min(2.0f)] public float AirDashSpeed = 19.5f;
        [Range(0.1f, 0.6f)] public float AirDashDuration = 0.32f;
        [Min(0f)] public float AirDashStaminaCost = 22f;

        [Header("4. 闪避 / 轻击 / 弹反")]
        [Min(2.0f)] public float DodgeSpeed = 14.5f;
        [Range(0.1f, 0.6f)] public float DodgeDuration = 0.28f;
        [Range(0.05f, 0.5f)] public float DodgeInvincibleWindow = 0.22f;
        [Range(0.2f, 2.0f)] public float DodgeCooldown = 0.65f;
        [Min(0f)] public float DodgeStaminaCost = 18f;

        [Range(0.1f, 0.8f)] public float LightAttackDuration = 0.30f;
        [Range(0.1f, 1.0f)] public float LightAttackCooldown = 0.38f;
        [Range(0.1f, 0.5f)] public float ParryWindow = 0.25f;
        [Range(0.2f, 1.5f)] public float ParryCooldown = 0.55f;

        [Header("5. 屋檐翻越 (LedgeClimb)")]
        [Range(0.4f, 1.5f)] public float LedgeDetectDistance = 0.85f;
        [Range(0.5f, 1.2f)] public float LedgeMinHeight = 0.75f;
        [Range(1.5f, 3.0f)] public float LedgeMaxHeight = 2.35f;
        [Range(0.15f, 0.6f)] public float LedgeClimbDuration = 0.30f;

        [Header("6. 体力与落水复位 (WaterReset)")]
        [Min(20f)] public float MaxStamina = 100f;
        [Min(1f)] public float StaminaRegenPerSec = 25f;
        [Range(0.1f, 1.5f)] public float WaterResetDelay = 0.45f;
        [Range(0.1f, 2.0f)] public float SafePointRecordInterval = 0.5f;
        public float FallOOBThresholdY = -1.2f;

        [Header("7. 物理碰撞层配置")]
        public LayerMask GroundMask = ~0;
        public LayerMask ClimbableMask = ~0;
        public LayerMask WaterMask = 1 << 4;

        public float GetJumpVelocity(float height)
        {
            return Mathf.Sqrt(Mathf.Max(0.1f, -2f * Gravity * height));
        }
    }
}
