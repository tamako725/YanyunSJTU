using UnityEngine;

namespace YanyunSJTU.Runtime
{
    /// <summary>让可见同行者持续追随玩家；目标短暂丢失时保留当前位置并继续寻找。</summary>
    public sealed class PlayerCompanionFollow : MonoBehaviour
    {
        [SerializeField] private float moveSpeed = 3.2f;
        [SerializeField] private float followDistance = 2.0f;
        [SerializeField] private float turnSpeed = 8.0f;
        private Transform target;
        private float nextSearchTime;

        private void Update()
        {
            if (target == null && Time.time >= nextSearchTime)
            {
                nextSearchTime = Time.time + 1f;
                GameObject player = null;
                try { player = GameObject.FindGameObjectWithTag("Player"); }
                catch (UnityException) { }
                if (player == null) player = GameObject.Find("Player");
                if (player != null && player.transform != transform) target = player.transform;
            }
            if (target == null) return;

            Vector3 delta = target.position - transform.position;
            delta.y = 0f;
            float distance = delta.magnitude;
            if (distance <= followDistance) return;
            Vector3 direction = delta / distance;
            transform.position += direction * (moveSpeed * Time.deltaTime);
            if (direction.sqrMagnitude > 0.001f)
            {
                Quaternion facing = Quaternion.LookRotation(direction, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, facing, turnSpeed * Time.deltaTime);
            }
        }
    }
}