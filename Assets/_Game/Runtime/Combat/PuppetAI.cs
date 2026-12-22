using UnityEngine;

namespace YanyunSJTU.Runtime
{
    public enum PuppetState { SplinePatrol, Chase, Melee, Sleep, Dead }

    /// <summary>
    /// Stage 5：Mob_01 / Mob_02 早八巡逻傀儡（图书馆主馆连廊）。
    /// 状态机：SplinePatrol / Chase / Melee / Sleep(30s 口令休眠) / Dead；
    /// 支持 12m / 90° 扇形视野 + Raycast 遮挡检测。
    /// </summary>
    [RequireComponent(typeof(CombatActor))]
    public class PuppetAI : MonoBehaviour
    {
        [SerializeField] private float viewDistance = 12f;
        [SerializeField] private float viewHalfAngle = 45f;
        [SerializeField] private float patrolSpeed = 3.0f;
        [SerializeField] private float chaseSpeed = 5.2f;
        [SerializeField] private float meleeRange = 2.0f;
        [SerializeField] private float sleepDuration = 30f;

        private CombatActor actor;
        private PlayerHFSM player;
        private CombatActor playerCombat;
        private Vector3 patrolA;
        private Vector3 patrolB;
        private bool goingToB = true;
        private float stateTimer;

        public PuppetState State { get; private set; } = PuppetState.SplinePatrol;

        public void ConfigurePatrol(Vector3 pointA, Vector3 pointB)
        {
            patrolA = pointA;
            patrolB = pointB;
        }

        private void Awake()
        {
            actor = GetComponent<CombatActor>();
            if (patrolA == Vector3.zero && patrolB == Vector3.zero)
            {
                patrolA = transform.position + Vector3.left * 4f;
                patrolB = transform.position + Vector3.right * 4f;
            }
            actor.OnDied += () => State = PuppetState.Dead;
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
            if (evt.EnemyTag == "Puppet" && evt.Command == "SleepPuppets" && State != PuppetState.Dead)
            {
                State = PuppetState.Sleep;
                stateTimer = sleepDuration;
                Debug.Log($"[PuppetAI] {name} 收到早八玉简口令，进入 Sleep({sleepDuration}s) 休眠态！");
            }
        }

        private void Update()
        {
            if (State == PuppetState.Dead) return;

            float dt = Time.deltaTime;
            if (State == PuppetState.Sleep)
            {
                stateTimer -= dt;
                if (stateTimer <= 0f) State = PuppetState.SplinePatrol;
                return;
            }

            if (player == null)
            {
                player = FindFirstObjectByType<PlayerHFSM>();
                if (player != null) playerCombat = player.GetComponent<CombatActor>();
                return;
            }

            float distToPlayer = Vector3.Distance(transform.position, player.transform.position);

            switch (State)
            {
                case PuppetState.SplinePatrol:
                    Vector3 target = goingToB ? patrolB : patrolA;
                    MoveHoriz(target, patrolSpeed, dt);
                    if (Vector3.Distance(transform.position, target) < 0.4f) goingToB = !goingToB;

                    if (CanSeePlayer())
                    {
                        State = PuppetState.Chase;
                    }
                    break;

                case PuppetState.Chase:
                    MoveHoriz(player.transform.position, chaseSpeed, dt);
                    if (distToPlayer <= meleeRange)
                    {
                        State = PuppetState.Melee;
                        stateTimer = 0.65f;
                    }
                    else if (distToPlayer > viewDistance * 1.45f)
                    {
                        State = PuppetState.SplinePatrol;
                    }
                    break;

                case PuppetState.Melee:
                    stateTimer -= dt;
                    if (stateTimer <= 0f)
                    {
                        if (distToPlayer <= meleeRange + 0.5f && playerCombat != null)
                        {
                            Vector3 dir = (player.transform.position - transform.position).normalized;
                            playerCombat.ReceiveAttack(actor, 15f, dir * 5f, parryable: true);
                        }
                        State = PuppetState.Chase;
                    }
                    break;
            }
        }

        public bool CanSeePlayer()
        {
            if (player == null) return false;
            Vector3 toPlayer = player.transform.position - transform.position;
            if (toPlayer.magnitude > viewDistance) return false;
            if (Mathf.Abs(toPlayer.y) > 2.5f) return false;

            Vector3 flatDir = new Vector3(toPlayer.x, 0f, toPlayer.z).normalized;
            if (Vector3.Angle(transform.forward, flatDir) > viewHalfAngle) return false;

            Vector3 eye = transform.position + Vector3.up * 1.3f;
            if (Physics.Raycast(eye, (player.transform.position + Vector3.up - eye).normalized, out RaycastHit hit, toPlayer.magnitude))
            {
                if (hit.collider.gameObject != player.gameObject) return false;
            }
            return true;
        }

        private void MoveHoriz(Vector3 target, float speed, float dt)
        {
            Vector3 dest = new Vector3(target.x, transform.position.y, target.z);
            Vector3 dir = dest - transform.position;
            if (dir.sqrMagnitude > 0.01f)
            {
                transform.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up);
                transform.position = Vector3.MoveTowards(transform.position, dest, speed * dt);
            }
        }
    }
}
