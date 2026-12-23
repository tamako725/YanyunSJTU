using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace YanyunSJTU.Runtime
{
    /// <summary>
    /// Stage 5 + v6.0 客户端性能优化版通用战斗组件：
    ///   - 零 GC 静态战斗单位注册表（彻底移除运行时 FindObjectsByType 扫描）
    ///   - 接入 SkillConfig（ScriptableObject 三段连招帧数据与打击感参数）
    ///   - 支持受击/弹反顿帧（HitStop）与 ThirdPersonCameraController 震屏
    ///   - 联动 CombatVfxPool 对象池火花与 AudioManager 挥剑音效
    /// </summary>
    public class CombatActor : MonoBehaviour
    {
        private static readonly List<CombatActor> ActiveActors = new List<CombatActor>(16);
        public static IReadOnlyList<CombatActor> RegisteredActors => ActiveActors;

        [SerializeField] private string actorId = "Actor";
        [SerializeField] private bool isPlayer;
        [SerializeField] private float maxHp = 100f;
        [SerializeField] private float lightAttackDamage = 25f;
        [SerializeField] private float lightAttackRange = 3.2f;
        [SerializeField] private SkillConfig skillConfig;

        private PlayerHFSM playerHfsm;
        private CharacterController playerCc;
        private ThirdPersonCameraController cachedCamera;
        private bool wasAttackingLastFrame;
        private int comboStepIndex;
        private float lastAttackTime;
        private Coroutine hitStopRoutine;

        public string ActorId => actorId;
        public bool IsPlayer => isPlayer;
        public float MaxHp => maxHp;
        public float CurrentHp { get; private set; }
        public bool IsDead => CurrentHp <= 0f;
        public int CurrentComboStep => comboStepIndex;
        public int HitStopTriggerCount { get; private set; }

        public event Action<float, Vector3, string> OnDamaged;
        public event Action OnDied;
        public event Action OnParriedByTarget;

        public void Configure(string id, bool playerFlag, float hp, SkillConfig config = null)
        {
            actorId = id;
            isPlayer = playerFlag;
            maxHp = hp;
            CurrentHp = hp;
            if (config != null) skillConfig = config;
        }

        public void SetCurrentHp(float hp)
        {
            CurrentHp = Mathf.Clamp(hp, 0f, maxHp);
        }

        public void ScaleAttackDamage(float mult)
        {
            lightAttackDamage = Mathf.Clamp(lightAttackDamage * Mathf.Clamp(mult, 0.2f, 5f), 5f, 500f);
        }

        private void Awake()
        {
            CurrentHp = maxHp;
            if (isPlayer)
            {
                playerHfsm = GetComponent<PlayerHFSM>();
                playerCc = GetComponent<CharacterController>();
            }
        }

        private void OnEnable()
        {
            if (!ActiveActors.Contains(this))
            {
                ActiveActors.Add(this);
            }
        }

        private void OnDisable()
        {
            ActiveActors.Remove(this);
            if (hitStopRoutine != null)
            {
                StopCoroutine(hitStopRoutine);
                hitStopRoutine = null;
                Time.timeScale = 1f;
            }
        }

        private void Update()
        {
            if (!isPlayer || playerHfsm == null || IsDead) return;

            bool attackingNow = playerHfsm.IsAttacking;
            if (attackingNow && !wasAttackingLastFrame)
            {
                PerformPlayerMeleeSweep();
            }
            wasAttackingLastFrame = attackingNow;
        }

        /// <summary>
        /// 零 GC 近战扇形判定：遍历静态 ActiveActors 注册表，彻底消除 FindObjectsByType 全场景扫描与数组分配。
        /// </summary>
        public int PerformPlayerMeleeSweep()
        {
            if (Time.time - lastAttackTime > 1.35f)
            {
                comboStepIndex = 0;
            }
            lastAttackTime = Time.time;

            SkillFrameData skill = ResolveCurrentSkill(comboStepIndex);
            comboStepIndex = (comboStepIndex + 1) % 3;

            if (!string.IsNullOrEmpty(skill.swingSfxPath) && AudioManager.Instance != null)
            {
                AudioManager.Instance.PlaySfx(skill.swingSfxPath, transform.position, 0.72f, 0.08f, spatial: false);
            }

            float rangeSq = skill.range * skill.range;
            int hitCount = 0;

            for (int i = ActiveActors.Count - 1; i >= 0; i--)
            {
                if (i >= ActiveActors.Count) continue;
                CombatActor target = ActiveActors[i];
                if (target == null || target == this || target.IsPlayer || target.IsDead) continue;

                Vector3 toTarget = target.transform.position - transform.position;
                toTarget.y = 0f;
                float distSq = toTarget.sqrMagnitude;
                if (distSq > rangeSq) continue;

                float dist = Mathf.Sqrt(distSq);
                Vector3 dir = dist > 0.001f ? toTarget / dist : transform.forward;
                if (Vector3.Dot(transform.forward, dir) >= skill.minForwardDot)
                {
                    if (target.ReceiveAttack(this, skill.damage, transform.forward * skill.knockbackForce, parryable: false))
                    {
                        hitCount++;
                        CombatVfxPool.Instance?.SpawnHitSpark(target.transform.position + Vector3.up * 1.15f, isParryGold: false);
                    }
                }
            }

            if (hitCount > 0)
            {
                TriggerHitFeedback(skill.hitStopSeconds, skill.cameraShakeAmplitude, skill.cameraShakeDuration);
            }
            return hitCount;
        }

        private SkillFrameData ResolveCurrentSkill(int step)
        {
            if (skillConfig != null)
            {
                return skillConfig.GetComboStep(step);
            }
            return new SkillFrameData
            {
                skillId = "Default_Light",
                damage = lightAttackDamage,
                range = lightAttackRange,
                minForwardDot = 0.2f,
                knockbackForce = 3.5f,
                hitStopSeconds = 0.045f,
                cameraShakeAmplitude = 0.14f,
                cameraShakeDuration = 0.10f,
                swingSfxPath = "Audio/sfx_sword_swing"
            };
        }

        /// <summary>
        /// 结算攻击：若目标为玩家且处于无敌帧则闪避；若处于 0.25s 弹反窗口且攻击可弹反，则反制攻击者触发硬直+顿帧+金光！
        /// </summary>
        public bool ReceiveAttack(CombatActor attacker, float damage, Vector3 knockback, bool parryable)
        {
            if (IsDead) return false;

            if (isPlayer && playerHfsm != null)
            {
                if (parryable && playerHfsm.IsParrying)
                {
                    EventBus.Publish(new CombatHitEvent
                    {
                        AttackerId = attacker != null ? attacker.ActorId : "Unknown",
                        TargetId = actorId,
                        Damage = 0f,
                        WasParried = true,
                        Knockback = Vector3.zero
                    });
                    attacker?.NotifyParried();

                    float parryStop = skillConfig != null ? skillConfig.parryHitStopSeconds : 0.09f;
                    float parryShake = skillConfig != null ? skillConfig.parryShakeAmplitude : 0.28f;
                    float parryDur = skillConfig != null ? skillConfig.parryShakeDuration : 0.16f;
                    TriggerHitFeedback(parryStop, parryShake, parryDur);
                    CombatVfxPool.Instance?.SpawnHitSpark(transform.position + transform.forward * 0.65f + Vector3.up * 1.2f, isParryGold: true);

                    Debug.Log($"[CombatActor] 精准弹反成功！反制 {attacker?.ActorId}");
                    return false;
                }

                if (playerHfsm.IsInvincible)
                {
                    Debug.Log("[CombatActor] 闪避无敌帧免疫伤害！");
                    return false;
                }

                if (playerCc != null && knockback.sqrMagnitude > 0.01f)
                {
                    playerCc.Move(knockback * 0.25f);
                }

                TriggerHitFeedback(0.03f, 0.18f, 0.12f);
            }

            CurrentHp = Mathf.Max(0f, CurrentHp - damage);
            EventBus.Publish(new CombatHitEvent
            {
                AttackerId = attacker != null ? attacker.ActorId : "Unknown",
                TargetId = actorId,
                Damage = damage,
                WasParried = false,
                Knockback = knockback
            });

            OnDamaged?.Invoke(damage, knockback, attacker != null ? attacker.ActorId : "Unknown");
            if (CurrentHp <= 0f)
            {
                OnDied?.Invoke();
            }
            return true;
        }

        private void TriggerHitFeedback(float hitStopSeconds, float shakeAmp, float shakeDur)
        {
            if (cachedCamera == null && Camera.main != null)
            {
                cachedCamera = Camera.main.GetComponent<ThirdPersonCameraController>();
            }
            cachedCamera?.TriggerShake(shakeAmp, shakeDur);

            if (hitStopSeconds > 0.005f)
            {
                HitStopTriggerCount++;
                // 无头批处理自动化测试时不修改 timeScale，避免干扰测试计时
                if (!Application.isBatchMode && gameObject.activeInHierarchy)
                {
                    if (hitStopRoutine != null) StopCoroutine(hitStopRoutine);
                    hitStopRoutine = StartCoroutine(HitStopCoroutine(hitStopSeconds));
                }
            }
        }

        private IEnumerator HitStopCoroutine(float duration)
        {
            Time.timeScale = 0.06f;
            yield return new WaitForSecondsRealtime(duration);
            Time.timeScale = 1f;
            hitStopRoutine = null;
        }

        public void NotifyParried()
        {
            OnParriedByTarget?.Invoke();
        }
    }
}
