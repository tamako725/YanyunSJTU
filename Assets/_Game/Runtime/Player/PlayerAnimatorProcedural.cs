using UnityEngine;

namespace YanyunSJTU.Runtime
{
    /// <summary>
    /// 宋韵侠客骨骼动画控制器（v5.0 支持完整 67 骨 VRoid 高精二次元 SkinnedMesh 骨骼 + 兼容旧枢轴模式）：
    /// 驱动双腿摆动、双臂挥动、拔剑横斩、举剑卸势弹反、轻功空中腾跃、水中游动与披风飘动。
    /// </summary>
    public class PlayerAnimatorProcedural : MonoBehaviour
    {
        [SerializeField] private PlayerHFSM hfsm;
        [SerializeField] private Transform leftLegPivot;
        [SerializeField] private Transform rightLegPivot;
        [SerializeField] private Transform leftArmPivot;
        [SerializeField] private Transform rightArmPivot;
        [SerializeField] private Transform capePivot;
        [SerializeField] private Transform torsoPivot;
        [SerializeField] private bool isHumanoidRig;

        private Quaternion initTorso = Quaternion.identity;
        private Quaternion initLLeg = Quaternion.identity;
        private Quaternion initRLeg = Quaternion.identity;
        private Quaternion initLArm = Quaternion.identity;
        private Quaternion initRArm = Quaternion.identity;
        private Quaternion initCape = Quaternion.identity;
        private bool capturedInit;
        private float runCycle;

        public void Configure(
            PlayerHFSM playerHfsm,
            Transform torso,
            Transform lLeg,
            Transform rLeg,
            Transform lArm,
            Transform rArm,
            Transform cape,
            bool humanoidRig = false)
        {
            hfsm = playerHfsm;
            torsoPivot = torso;
            leftLegPivot = lLeg;
            rightLegPivot = rLeg;
            leftArmPivot = lArm;
            rightArmPivot = rArm;
            capePivot = cape;
            isHumanoidRig = humanoidRig;
            CaptureRestPose();
        }

        private void Awake()
        {
            if (hfsm == null) hfsm = GetComponent<PlayerHFSM>();
            CaptureRestPose();
        }

        private void CaptureRestPose()
        {
            if (capturedInit) return;
            if (torsoPivot != null) initTorso = torsoPivot.localRotation;
            if (leftLegPivot != null) initLLeg = leftLegPivot.localRotation;
            if (rightLegPivot != null) initRLeg = rightLegPivot.localRotation;
            if (leftArmPivot != null) initLArm = leftArmPivot.localRotation;
            if (rightArmPivot != null) initRArm = rightArmPivot.localRotation;
            if (capePivot != null) initCape = capePivot.localRotation;
            capturedInit = true;
        }

        private void LateUpdate()
        {
            if (hfsm == null) return;
            if (!capturedInit) CaptureRestPose();

            float dt = Time.deltaTime;
            Vector3 horizVel = new Vector3(hfsm.Velocity.x, 0f, hfsm.Velocity.z);
            float speed = horizVel.magnitude;

            float legL = 0f, legR = 0f, armL = 0f, armR = 0f, armRYaw = 0f, capePitch = 10f, torsoPitch = 0f;
            // VRoid 骨骼：左臂 Z 为负值自然下垂，右臂 Z 为正值自然下垂！
            float armRelaxL = isHumanoidRig ? -68f : 0f;
            float armRelaxR = isHumanoidRig ? 68f : 0f;

            if (hfsm.IsAttacking)
            {
                // 拔剑横斩姿态
                torsoPitch = 12f;
                armR = -78f;
                armRYaw = Mathf.Sin(Time.time * 28f) * 65f;
                armL = -25f;
                armRelaxR = isHumanoidRig ? 22f : 0f;
                capePitch = 34f;
            }
            else if (hfsm.IsParrying)
            {
                // 举剑卸势弹反姿态
                torsoPitch = -5f;
                armR = -105f;
                armRYaw = -42f;
                armL = -55f;
                armRelaxR = isHumanoidRig ? 18f : 0f;
                capePitch = 22f;
            }
            else if (hfsm.MainState == PlayerMainState.Swimming)
            {
                float swimFreq = speed > 5.5f ? 8.5f : 4.2f;
                runCycle += dt * swimFreq;
                float s = Mathf.Sin(runCycle);
                torsoPitch = speed > 0.3f ? 32f : 10f;
                armL = -55f + s * 42f;
                armR = -55f - s * 42f;
                armRelaxL = isHumanoidRig ? -30f : 0f;
                armRelaxR = isHumanoidRig ? 30f : 0f;
                legL = 22f + s * 20f;
                legR = 22f - s * 20f;
                capePitch = 40f + s * 10f;
            }
            else if (hfsm.MainState == PlayerMainState.Airborne)
            {
                legL = -32f;
                legR = 22f;
                armL = -36f;
                armR = -32f;
                armRelaxL = isHumanoidRig ? -38f : 0f;
                armRelaxR = isHumanoidRig ? 38f : 0f;
                capePitch = 52f + Mathf.Sin(Time.time * 12f) * 8f;
                torsoPitch = hfsm.SubState == PlayerSubState.AirDash ? 20f : 8f;
            }
            else if (speed > 0.35f)
            {
                float freq = speed > 6.5f ? 11.5f : 7.5f;
                float amp = speed > 6.5f ? 38f : 24f;
                runCycle += dt * freq;
                float s = Mathf.Sin(runCycle);
                legL = s * amp;
                legR = -s * amp;
                armL = -s * amp * 0.78f;
                armR = s * amp * 0.68f;
                capePitch = 18f + speed * 2.4f + Mathf.Abs(s) * 8f;
                torsoPitch = speed > 6.5f ? 9f : 4f;
            }
            else
            {
                float breath = Mathf.Sin(Time.time * 2.2f);
                armL = breath * 2.5f;
                armR = -breath * 2.5f;
                capePitch = 8f + breath * 3f;
            }

            if (isHumanoidRig)
            {
                // VRoid glTF 骨骼（本体已绕 Y 旋转 180° 朝向 +Z）：叠加在 RestPose 上，双臂自然垂于身侧
                LerpBone(leftLegPivot, initLLeg * Quaternion.Euler(-legL, 0f, 0f), dt * 16f);
                LerpBone(rightLegPivot, initRLeg * Quaternion.Euler(-legR, 0f, 0f), dt * 16f);
                LerpBone(leftArmPivot, initLArm * Quaternion.Euler(-armL, 0f, armRelaxL), dt * 16f);
                LerpBone(rightArmPivot, initRArm * Quaternion.Euler(-armR, armRYaw, armRelaxR), dt * 18f);
                LerpBone(torsoPivot, initTorso * Quaternion.Euler(-torsoPitch, 0f, 0f), dt * 14f);
                // 披风挂在未旋转的 visualRoot 背后，向后飘扬为正 X 旋转
                LerpBone(capePivot, initCape * Quaternion.Euler(capePitch, 0f, 0f), dt * 12f);
            }
            else
            {
                LerpBone(leftLegPivot, Quaternion.Euler(legL, 0f, 0f), dt * 16f);
                LerpBone(rightLegPivot, Quaternion.Euler(legR, 0f, 0f), dt * 16f);
                LerpBone(leftArmPivot, Quaternion.Euler(armL, 0f, 0f), dt * 16f);
                LerpBone(rightArmPivot, Quaternion.Euler(armR, armRYaw, 0f), dt * 18f);
                LerpBone(torsoPivot, Quaternion.Euler(torsoPitch, 0f, 0f), dt * 14f);
                LerpBone(capePivot, Quaternion.Euler(capePitch, 0f, 0f), dt * 12f);
            }
        }

        private static void LerpBone(Transform t, Quaternion target, float step)
        {
            if (t == null) return;
            t.localRotation = Quaternion.Slerp(t.localRotation, target, step);
        }
    }
}