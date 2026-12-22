using UnityEngine;

namespace YanyunSJTU.Runtime
{
    public enum BlackSwanState { Patrol, Alert, Charge, Eat, Dead }

    /// <summary>
    /// Stage 5：Elite_01 墨羽霸王·黑天鹅（思源湖畔）。
    /// 状态机：Patrol / Alert / Charge（红光前摇 0.6s + 直线强击退冲锋）/ Eat（投喂桂花糕永久和平）/ Dead。
    /// </summary>
    [RequireComponent(typeof(CombatActor))]
    public class BlackSwanAI : MonoBehaviour
    {
        [SerializeField] private float detectRadius = 9f;
        [SerializeField] private float chargeWindup = 0.6f;
        [SerializeField] private float chargeSpeed = 13f;
        [SerializeField] private float chargeDuration = 0.7f;
        [SerializeField] private float knockbackForce = 12f;

        private CombatActor actor;
        private PlayerHFSM player;
        private CombatActor playerCombat;
        private Vector3 homePos;
        private Vector3 chargeDir;
        private float stateTimer;
        private float patrolAngle;
        private bool hitDealtThisCharge;

        public BlackSwanState State { get; private set; } = BlackSwanState.Patrol;

        private void Awake()
        {
            actor = GetComponent<CombatActor>();
            homePos = transform.position;
            actor.OnDied += () => State = BlackSwanState.Dead;
        }

        private void OnEnable()
        {
            EventBus.Subscribe<EnemyCommandEvent>(OnEnemyCommand);
        }

        private void OnDisable()
        {
            EventBus.Unsubscribe<EnemyCommandEvent>(OnEnemyCommand);
        }

        private void OnEnemyCommand(EnemyCommandEvent evt)
        {
            if (evt.EnemyTag == "BlackSwan" && evt.Command == "FeedSwan" && State != BlackSwanState.Dead)
            {
                State = BlackSwanState.Eat;
                Debug.Log("[BlackSwanAI] 收到桂花糕投喂，墨羽霸王·黑天鹅永久切换至 Eat(和平) 态！");
            }
        }

        private void Update()
        {
            if (State == BlackSwanState.Dead || State == BlackSwanState.Eat) return;

            if (player == null)
            {
                player = FindFirstObjectByType<PlayerHFSM>();
                if (player != null) playerCombat = player.GetComponent<CombatActor>();
                return;
            }

            float dt = Time.deltaTime;
            float dist = Vector3.Distance(transform.position, player.transform.position);

            switch (State)
            {
                case BlackSwanState.Patrol:
                    patrolAngle += dt * 0.9f;
                    Vector3 target = homePos + new Vector3(Mathf.Cos(patrolAngle) * 3.0f, 0f, Mathf.Sin(patrolAngle) * 2.0f);
                    transform.position = Vector3.MoveTowards(transform.position, target, 2.5f * dt);
                    if (dist <= detectRadius)
                    {
                        State = BlackSwanState.Alert;
                        stateTimer = chargeWindup;
                        chargeDir = (player.transform.position - transform.position);
                        chargeDir.y = 0f;
                        chargeDir.Normalize();
                    }
                    break;

                case BlackSwanState.Alert:
                    stateTimer -= dt;
                    if (chargeDir.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(chargeDir, Vector3.up);
                    if (stateTimer <= 0f)
                    {
                        State = BlackSwanState.Charge;
                        stateTimer = chargeDuration;
                        hitDealtThisCharge = false;
                    }
                    break;

                case BlackSwanState.Charge:
                    stateTimer -= dt;
                    transform.position += chargeDir * (chargeSpeed * dt);
                    if (!hitDealtThisCharge && dist <= 1.8f && playerCombat != null)
                    {
                        hitDealtThisCharge = true;
                        playerCombat.ReceiveAttack(actor, 18f, chargeDir * knockbackForce, parryable: true);
                    }
                    if (stateTimer <= 0f)
                    {
                        State = BlackSwanState.Patrol;
                    }
                    break;
            }
        }
    }
}
