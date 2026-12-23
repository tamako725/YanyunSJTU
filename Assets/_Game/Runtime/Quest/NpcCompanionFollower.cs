using UnityEngine;

namespace YanyunSJTU.Runtime
{
    /// <summary>
    /// 真实可同行 NPC 跟随组件：
    ///   - 平滑跟随主角（保持 2.6~3.2m 舒适距离，远距自动轻功瞬移跟上）
    ///   - 自动贴地、平滑转向与轻微步行起伏动画
    ///   - 记录 TotalDistanceFollowed 遥测指标，供独立玩家模拟测试 Agent 实测验证同行是否生效
    /// </summary>
    public class NpcCompanionFollower : MonoBehaviour
    {
        public string CompanionName = "同行伙伴";
        public float FollowDistance = 2.8f;
        public float MoveSpeed = 7.8f;
        public float TeleportThreshold = 28f;

        public float TotalDistanceFollowed { get; private set; }
        public bool IsFollowingActive => playerTarget != null;

        private Transform playerTarget;
        private float walkCycle;

        private void Start()
        {
            ResolvePlayer();
        }

        private void ResolvePlayer()
        {
            if (playerTarget != null) return;
            PlayerHFSM p = FindFirstObjectByType<PlayerHFSM>();
            if (p != null) playerTarget = p.transform;
        }

        private void Update()
        {
            StepFollow(Time.deltaTime);
        }

        /// <summary>可供正常 Update(Time.deltaTime) 与 [F2] 面板暂停期模拟测试(Time.unscaledDeltaTime) 共用。</summary>
        public void StepFollow(float dt)
        {
            if (dt <= 0.0001f) return;
            if (playerTarget == null)
            {
                ResolvePlayer();
                if (playerTarget == null) return;
            }

            Vector3 pPos = playerTarget.position;
            Vector3 myPos = transform.position;
            Vector3 delta = pPos - myPos;
            delta.y = 0f;
            float dist = delta.magnitude;

            if (dist > TeleportThreshold)
            {
                Vector3 catchUp = pPos - playerTarget.forward * FollowDistance + playerTarget.right * 1.1f;
                catchUp.y = CampusMap2DController.SampleGroundYIgnoring(catchUp.x, catchUp.z, transform);
                TotalDistanceFollowed += Vector3.Distance(myPos, catchUp);
                transform.position = catchUp;
                return;
            }

            if (dist > FollowDistance)
            {
                Vector3 dir = delta.normalized;
                float step = Mathf.Min(dist - FollowDistance * 0.85f, MoveSpeed * dt);
                Vector3 nextPos = myPos + dir * step;
                walkCycle += dt * 9.0f;
                float bob = Mathf.Abs(Mathf.Sin(walkCycle)) * 0.05f;
                nextPos.y = CampusMap2DController.SampleGroundYIgnoring(nextPos.x, nextPos.z, transform) + bob;

                TotalDistanceFollowed += step;
                transform.position = nextPos;

                Quaternion targetRot = Quaternion.LookRotation(dir, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, dt * 8f);
            }
            else if (dist > 0.35f)
            {
                Vector3 lookDir = delta.normalized;
                Quaternion targetRot = Quaternion.LookRotation(lookDir, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, dt * 4f);
            }
        }
    }
}
