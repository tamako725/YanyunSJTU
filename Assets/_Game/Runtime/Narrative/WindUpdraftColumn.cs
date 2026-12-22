using UnityEngine;

namespace YanyunSJTU.Runtime
{
    /// <summary>
    /// 燕云轻功·青风御风柱：踏入后瞬间借风势腾空跃上宏伟建筑屋檐，并旋转发光特效！
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public class WindUpdraftColumn : MonoBehaviour
    {
        [SerializeField] private float launchVelocityY = 19.5f;
        [SerializeField] private float cooldown = 1.2f;
        private float lastLaunchTime = -10f;

        public void Configure(float velocityY)
        {
            launchVelocityY = velocityY;
        }

        private void Update()
        {
            transform.Rotate(0f, 110f * Time.deltaTime, 0f, Space.Self);
        }

        private void OnTriggerEnter(Collider other)
        {
            if (Time.time - lastLaunchTime < cooldown) return;
            if (other.TryGetComponent(out PlayerHFSM player))
            {
                lastLaunchTime = Time.time;
                player.LaunchUpward(launchVelocityY);
                if (NarrativeDirector.Instance != null)
                {
                    NarrativeDirector.Instance.ShowSubtitle("轻功 · 御风而行", "借青风之势扶摇直上！空中可连按 Space 滑翔或按右键空冲！", 3.2f);
                }
            }
        }
    }
}
