using System.Collections.Generic;
using UnityEngine;

namespace YanyunSJTU.Runtime
{
    public enum BossState { Idle, Phase1, Phase2, Stagger, Defeated }

    /// <summary>
    /// Stage 5：Boss_01 数理剑尊·微积散人（图书馆主馆顶楼天台）。
    /// - P1：剑气横扫（120° 扇形预警 0.8s）+ 极限突刺（直线红光 0.6s，可弹反触发 2.0s Stagger 硬直）
    /// - P2 (≤50% HP)：矩阵剑阵（3 个半径 4m 红圈 AOE，1.2s 延迟爆炸）
    /// - Defeated：关闭空气墙并通知 QuestSystem 推进至敲钟尾声。
    /// </summary>
    [RequireComponent(typeof(CombatActor))]
    public class BossMicroCalcAI : MonoBehaviour
    {
        private struct PendingAoeZone
        {
            public Vector3 Center;
            public float Radius;
            public float RemainingTime;
            public GameObject VisualMarker;
        }

        [SerializeField] private float aggroRadius = 15f;
        [SerializeField] private float staggerDuration = 2.0f;

        private CombatActor actor;
        private PlayerHFSM player;
        private CombatActor playerCombat;
        private readonly List<PendingAoeZone> activeAoes = new List<PendingAoeZone>(4);

        private float skillCooldown = 1.6f;
        private float staggerTimer;
        private int skillCounter;
        private bool airWallsLocked;

        public BossState State { get; private set; } = BossState.Idle;
        public int ActiveAoeCount => activeAoes.Count;

        private void Awake()
        {
            actor = GetComponent<CombatActor>();
            actor.OnParriedByTarget += HandleParried;
            actor.OnDamaged += HandleDamaged;
            actor.OnDied += HandleDefeated;
        }

        private void OnEnable()
        {
            EventBus.Subscribe<EnemyCommandEvent>(OnEnemyCommand);
        }

        private void OnDisable()
        {
            EventBus.Unsubscribe<EnemyCommandEvent>(OnEnemyCommand);
            ClearAoeMarkers();
        }

        private void OnEnemyCommand(EnemyCommandEvent evt)
        {
            if (evt.EnemyTag == "BossMicroCalc" && evt.Command == "StartBoss" && State == BossState.Idle)
            {
                EnterCombat();
            }
        }

        public void EnterCombat()
        {
            if (State != BossState.Idle) return;
            State = BossState.Phase1;
            // BUG FIX: 破封时玩家通常还在二楼，切勿此时开启天台空气墙把玩家关在外面！
            // 仅当玩家真正登上天台内部区域时，才在 Update() 中开启天台空气墙。
            if (IsPlayerInsideRooftopArena())
            {
                airWallsLocked = true;
                ToggleAirWalls(true);
            }
            Debug.Log("[BossMicroCalcAI] 数理剑尊·微积散人进入 Phase1 决战（等待玩家登台后激活天台空气墙）！");
        }

        private bool IsPlayerInsideRooftopArena()
        {
            if (player == null) player = FindFirstObjectByType<PlayerHFSM>();
            if (player == null) return false;
            Vector3 p = player.transform.position;
            Vector3 c = transform.position;
            return p.y >= 17.4f && Mathf.Abs(p.x - c.x) <= 13.5f && Mathf.Abs(p.z - c.z) <= 10.0f;
        }

        private void HandleDamaged(float dmg, Vector3 kb, string attackerId)
        {
            if (State == BossState.Idle) EnterCombat();
            if (State == BossState.Phase1 && actor.CurrentHp <= actor.MaxHp * 0.5f && actor.CurrentHp > 0f)
            {
                State = BossState.Phase2;
                SpawnMatrixAoeRing();
                Debug.Log("[BossMicroCalcAI] 血量 ≤50%，进入 Phase2 并释放《矩阵剑阵》(3×4m 红圈 AOE)！");
            }
        }

        private void HandleParried()
        {
            if (State == BossState.Defeated) return;
            State = BossState.Stagger;
            staggerTimer = staggerDuration;
            Debug.Log($"[BossMicroCalcAI] 极限突刺被玩家弹反！进入 Stagger({staggerDuration}s) 硬直！");
        }

        private void HandleDefeated()
        {
            State = BossState.Defeated;
            airWallsLocked = false;
            ClearAoeMarkers();
            ToggleAirWalls(false);
            if (QuestSystem.Instance != null)
            {
                QuestSystem.Instance.NotifyBossDefeated();
            }
            Debug.Log("[BossMicroCalcAI] 数理剑尊·微积散人已被击败，空气墙已解除！");
        }

        /// <summary>
        /// 主动触发一次可弹反的「极限突刺」（供战斗循环与自动化测试复用）。
        /// </summary>
        public void ExecuteLimitThrust()
        {
            if (playerCombat == null)
            {
                player = FindFirstObjectByType<PlayerHFSM>();
                if (player != null) playerCombat = player.GetComponent<CombatActor>();
            }
            if (playerCombat == null) return;

            Vector3 dir = (playerCombat.transform.position - transform.position);
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.01f) dir = transform.forward;
            dir.Normalize();

            playerCombat.ReceiveAttack(actor, 22f, dir * 8f, parryable: true);
        }

        public void SpawnMatrixAoeRing()
        {
            Vector3 centerBase = transform.position;
            for (int i = 0; i < 3; i++)
            {
                float rad = i * 120f * Mathf.Deg2Rad;
                Vector3 pos = centerBase + new Vector3(Mathf.Cos(rad) * 4.2f, 0.06f, Mathf.Sin(rad) * 4.2f);
                GameObject marker = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                marker.name = $"Boss_MatrixAOE_{i}";
                marker.transform.position = pos;
                marker.transform.localScale = new Vector3(8f, 0.03f, 8f); // 半径 4m
                Collider col = marker.GetComponent<Collider>();
                if (col != null) Destroy(col);

                Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
                Material mat = new Material(urpLit != null ? urpLit : Shader.Find("Standard"));
                mat.SetColor("_BaseColor", new Color(0.95f, 0.15f, 0.15f, 0.65f));
                marker.GetComponent<Renderer>().sharedMaterial = mat;

                activeAoes.Add(new PendingAoeZone
                {
                    Center = pos,
                    Radius = 4.0f,
                    RemainingTime = 1.2f,
                    VisualMarker = marker
                });
            }
        }

        private void Update()
        {
            if (State == BossState.Defeated) return;

            float dt = Time.deltaTime;
            TickPendingAoes(dt);

            if (player == null)
            {
                player = FindFirstObjectByType<PlayerHFSM>();
                if (player != null) playerCombat = player.GetComponent<CombatActor>();
                return;
            }

            if (State == BossState.Idle)
            {
                if (IsPlayerInsideRooftopArena() &&
                    Vector3.Distance(transform.position, player.transform.position) <= aggroRadius)
                {
                    EnterCombat();
                }
                return;
            }

            // 只有玩家真正登上主馆天台内部后，才激活天台决战空气墙（防止二楼破封时被空气墙关在外面！）
            if (!airWallsLocked && IsPlayerInsideRooftopArena())
            {
                airWallsLocked = true;
                ToggleAirWalls(true);
                if (NarrativeDirector.Instance != null)
                {
                    NarrativeDirector.Instance.ShowSubtitle("数理剑尊·微积散人", "好胆色！既已登台，便接老夫这三式《天元微积剑》！", 4.5f);
                }
            }

            if (State == BossState.Stagger)
            {
                staggerTimer -= dt;
                if (staggerTimer <= 0f)
                {
                    State = actor.CurrentHp <= actor.MaxHp * 0.5f ? BossState.Phase2 : BossState.Phase1;
                }
                return;
            }

            // 面向玩家并按节奏释放技能
            Vector3 toPlayer = player.transform.position - transform.position;
            toPlayer.y = 0f;
            if (toPlayer.sqrMagnitude > 0.01f)
            {
                transform.rotation = Quaternion.LookRotation(toPlayer.normalized, Vector3.up);
            }

            skillCooldown -= dt;
            if (skillCooldown <= 0f)
            {
                skillCounter++;
                if (State == BossState.Phase2 && skillCounter % 2 == 0)
                {
                    SpawnMatrixAoeRing();
                    skillCooldown = 2.6f;
                }
                else
                {
                    if (toPlayer.magnitude <= 5.5f) ExecuteLimitThrust();
                    skillCooldown = 2.0f;
                }
            }
        }

        private void TickPendingAoes(float dt)
        {
            for (int i = activeAoes.Count - 1; i >= 0; i--)
            {
                PendingAoeZone z = activeAoes[i];
                z.RemainingTime -= dt;
                if (z.RemainingTime <= 0f)
                {
                    if (playerCombat != null && Vector3.Distance(playerCombat.transform.position, z.Center) <= z.Radius)
                    {
                        playerCombat.ReceiveAttack(actor, 20f, Vector3.up * 2f, parryable: false);
                    }
                    if (z.VisualMarker != null) Destroy(z.VisualMarker);
                    activeAoes.RemoveAt(i);
                }
                else
                {
                    activeAoes[i] = z;
                }
            }
        }

        private void ClearAoeMarkers()
        {
            foreach (PendingAoeZone z in activeAoes)
            {
                if (z.VisualMarker != null) Destroy(z.VisualMarker);
            }
            activeAoes.Clear();
        }

        private static void ToggleAirWalls(bool active)
        {
            GameObject[] all = Resources.FindObjectsOfTypeAll<GameObject>();
            foreach (GameObject go in all)
            {
                if (go.scene.IsValid() && go.name == "BossArena_AirWalls")
                {
                    go.SetActive(active);
                }
            }
        }
    }
}
