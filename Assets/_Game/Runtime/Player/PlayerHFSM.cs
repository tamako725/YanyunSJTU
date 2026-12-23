using UnityEngine;

namespace YanyunSJTU.Runtime
{
    public enum PlayerMainState
    {
        Grounded,
        Airborne,
        LedgeClimb,
        Swimming,
        WaterReset
    }

    public enum PlayerSubState
    {
        Idle,
        Walk,
        Run,
        Dodge,
        LightAttack,
        Parry,
        Jump1,
        DoubleJump,
        AirDash,
        Glide,
        Fall,
        Climbing,
        SwimIdle,
        SwimMove,
        WaterSprint,
        Resetting
    }

    /// <summary>
    /// Stage 2 核心：主角 3C 轻功层次有限状态机（HFSM）。
    /// - Grounded：走/跑/闪避(无敌帧)/轻击/弹反(0.25s 精准窗口)
    /// - Airborne：一段跳(2.2m)/二段轻功(3.8m)/空中冲刺(总跨距~16m)/长按缓降 + 土狼时间 & 跳跃预输入
    /// - LedgeClimb：双射线屋檐边缘检测与平滑翻越
    /// - WaterReset：落水检测并安全复位至最近陆地安全点
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class PlayerHFSM : MonoBehaviour
    {
        [Header("核心配置与引用")]
        [SerializeField] private MovementConfig config;
        [SerializeField] private Transform cameraTransform;
        [SerializeField] private Renderer visualBodyRenderer;
        [SerializeField] private GameObject parryRingVisual;
        [SerializeField] private GameObject attackArcVisual;

        private CharacterController controller;
        private IPlayerInputSource inputSource;
        private MaterialPropertyBlock mpb;

        private PlayerMainState mainState = PlayerMainState.Grounded;
        private PlayerSubState subState = PlayerSubState.Idle;

        private Vector3 velocity;
        private float turnSmoothVelocity;

        // 地面与跳跃辅助计时器
        private float coyoteTimer;
        private float jumpBufferTimer;
        private bool doubleJumpAvailable = true;
        private bool airDashAvailable = true;

        // 动作计时器与冷却
        private float actionTimer;
        private float dodgeCooldownTimer;
        private float attackCooldownTimer;
        private float parryCooldownTimer;
        private Vector3 actionDirection;

        // 屋檐翻越插值
        private Vector3 ledgeStartPos;
        private Vector3 ledgeTargetPos;
        private float ledgeTimer;

        // 落水游泳与 OOB 复位
        private Vector3 lastSafePosition;
        private float safePointTimer;
        private float waterResetTimer;
        private float currentWaterSurfaceY;
        private int waterTriggerCount;
        private float waterExitGraceTimer;

        // 遥测只读属性
        public PlayerMainState MainState => mainState;
        public PlayerSubState SubState => subState;
        public string CurrentStateName => $"{mainState}.{subState}";
        public Vector3 Velocity => velocity;
        public float CurrentStamina { get; private set; }
        public float MaxStamina => config != null ? config.MaxStamina : 100f;
        public bool IsInvincible { get; private set; }
        public bool IsParrying { get; private set; }
        public bool IsAttacking => mainState == PlayerMainState.Grounded && subState == PlayerSubState.LightAttack;
        public string GroundLayerName { get; private set; } = "None";
        public Vector3 LastSafePosition => lastSafePosition;
        public MovementConfig Config => config;

        public void Configure(MovementConfig movementConfig, Transform camTransform, Renderer bodyRenderer, GameObject parryRing, GameObject attackArc)
        {
            config = movementConfig;
            cameraTransform = camTransform;
            visualBodyRenderer = bodyRenderer;
            parryRingVisual = parryRing;
            attackArcVisual = attackArc;
        }

        public void SetInputSource(IPlayerInputSource customInput)
        {
            inputSource = customInput;
        }

        public void TeleportTo(Vector3 worldPos)
        {
            if (controller != null) controller.enabled = false;
            transform.position = worldPos;
            velocity = Vector3.zero;
            if (controller != null) controller.enabled = true;
        }

        /// <summary>
        /// 供轻功青风御风柱调用：瞬间垂直弹射腾空并刷新二段跳与空中冲刺！
        /// </summary>
        public void LaunchUpward(float velocityY)
        {
            mainState = PlayerMainState.Airborne;
            subState = PlayerSubState.Jump1;
            velocity.y = Mathf.Max(velocity.y, velocityY);
            doubleJumpAvailable = true;
            airDashAvailable = true;
            waterExitGraceTimer = 0.45f;
        }

        private void EnsureRuntimeBindings()
        {
            if (controller == null) controller = GetComponent<CharacterController>();
            if (mpb == null) mpb = new MaterialPropertyBlock();

            if (inputSource == null)
            {
                inputSource = GetComponent<IPlayerInputSource>();
                if (inputSource == null)
                {
                    inputSource = gameObject.AddComponent<KeyboardMouseInputSource>();
                }
            }

            if (cameraTransform == null && Camera.main != null)
            {
                cameraTransform = Camera.main.transform;
            }
        }

        private void Awake()
        {
            EnsureRuntimeBindings();

            CurrentStamina = config != null ? config.MaxStamina : 100f;
            lastSafePosition = transform.position;

            if (parryRingVisual != null) parryRingVisual.SetActive(false);
            if (attackArcVisual != null) attackArcVisual.SetActive(false);
        }

        private void OnEnable()
        {
            EnsureRuntimeBindings();
        }

        private void Update()
        {
            if (config == null) return;
            EnsureRuntimeBindings();

            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            PlayerInputFrame input = (NarrativeDirector.Instance != null && NarrativeDirector.Instance.IsModalBlockingInput)
                ? default
                : (inputSource != null ? inputSource.SampleInput() : default);

            UpdateTimers(dt, input);
            ProbeGroundLayer();

            switch (mainState)
            {
                case PlayerMainState.Grounded:
                    TickGrounded(dt, input);
                    break;
                case PlayerMainState.Airborne:
                    TickAirborne(dt, input);
                    break;
                case PlayerMainState.LedgeClimb:
                    TickLedgeClimb(dt);
                    break;
                case PlayerMainState.Swimming:
                    TickSwimming(dt, input);
                    break;
                case PlayerMainState.WaterReset:
                    TickWaterReset(dt);
                    break;
            }

            // 仅在真正掉出世界底部虚空时才触发 OOB 兜底（正常湖面游泳绝不强制传回界碑！）
            if (mainState != PlayerMainState.WaterReset && mainState != PlayerMainState.Swimming && transform.position.y < config.FallOOBThresholdY - 2.5f)
            {
                EnterWaterReset();
            }

            UpdateVisualFeedback();
        }

        private void UpdateTimers(float dt, PlayerInputFrame input)
        {
            if (dodgeCooldownTimer > 0f) dodgeCooldownTimer -= dt;
            if (attackCooldownTimer > 0f) attackCooldownTimer -= dt;
            if (parryCooldownTimer > 0f) parryCooldownTimer -= dt;
            if (waterExitGraceTimer > 0f) waterExitGraceTimer -= dt;

            if (input.JumpPressed)
            {
                jumpBufferTimer = config.JumpBufferTime;
            }
            else if (jumpBufferTimer > 0f)
            {
                jumpBufferTimer -= dt;
            }

            // 非冲刺/闪避期间恢复体力
            bool consumingStamina = subState == PlayerSubState.Dodge || subState == PlayerSubState.AirDash;
            if (!consumingStamina && CurrentStamina < config.MaxStamina)
            {
                CurrentStamina = Mathf.Min(config.MaxStamina, CurrentStamina + config.StaminaRegenPerSec * dt);
            }
        }

        private void ProbeGroundLayer()
        {
            Vector3 origin = transform.position + Vector3.up * 0.25f;
            if (Physics.SphereCast(origin, controller.radius * 0.75f, Vector3.down, out RaycastHit hit, 0.65f, config.GroundMask, QueryTriggerInteraction.Ignore))
            {
                GroundLayerName = LayerMask.LayerToName(hit.collider.gameObject.layer);
            }
            else
            {
                GroundLayerName = "Air";
            }
        }

        #region Grounded State

        private void EnterGrounded()
        {
            mainState = PlayerMainState.Grounded;
            subState = PlayerSubState.Idle;
            doubleJumpAvailable = true;
            airDashAvailable = true;
            IsInvincible = false;
            IsParrying = false;
            if (velocity.y < 0f) velocity.y = -2f;
        }

        private void TickGrounded(float dt, PlayerInputFrame input)
        {
            if (!controller.isGrounded)
            {
                coyoteTimer -= dt;
                if (coyoteTimer <= 0f)
                {
                    EnterAirborne(PlayerSubState.Fall);
                    return;
                }
            }
            else
            {
                coyoteTimer = config.CoyoteTime;
                RecordSafePointIfValid(dt);
            }

            // 1. 优先响应地面特殊动作（闪避 / 弹反 / 轻击 / 跳跃）
            if (subState == PlayerSubState.Dodge)
            {
                actionTimer -= dt;
                IsInvincible = actionTimer > (config.DodgeDuration - config.DodgeInvincibleWindow);
                velocity.x = actionDirection.x * config.DodgeSpeed;
                velocity.z = actionDirection.z * config.DodgeSpeed;
                velocity.y = -3f;
                controller.Move(velocity * dt);
                if (actionTimer <= 0f)
                {
                    IsInvincible = false;
                    subState = PlayerSubState.Idle;
                }
                return;
            }

            if (subState == PlayerSubState.Parry)
            {
                actionTimer -= dt;
                IsParrying = actionTimer > 0f;
                velocity.x = Mathf.MoveTowards(velocity.x, 0f, config.GroundAcceleration * dt);
                velocity.z = Mathf.MoveTowards(velocity.z, 0f, config.GroundAcceleration * dt);
                velocity.y = -3f;
                controller.Move(velocity * dt);
                if (actionTimer <= 0f)
                {
                    IsParrying = false;
                    subState = PlayerSubState.Idle;
                }
                return;
            }

            if (subState == PlayerSubState.LightAttack)
            {
                actionTimer -= dt;
                Vector3 fwd = transform.forward * (actionTimer > config.LightAttackDuration * 0.5f ? 2.5f : 0f);
                velocity.x = fwd.x;
                velocity.z = fwd.z;
                velocity.y = -3f;
                controller.Move(velocity * dt);
                if (actionTimer <= 0f)
                {
                    subState = PlayerSubState.Idle;
                }
                return;
            }

            // 触发跳跃（含预输入与土狼时间）
            if (jumpBufferTimer > 0f)
            {
                jumpBufferTimer = 0f;
                velocity.y = config.GetJumpVelocity(config.FirstJumpHeight);
                EnterAirborne(PlayerSubState.Jump1);
                controller.Move(velocity * dt);
                return;
            }

            // 触发闪避（无敌帧）
            if (input.DodgePressed && dodgeCooldownTimer <= 0f && CurrentStamina >= config.DodgeStaminaCost)
            {
                CurrentStamina -= config.DodgeStaminaCost;
                dodgeCooldownTimer = config.DodgeCooldown;
                actionTimer = config.DodgeDuration;
                IsInvincible = true;
                Vector3 moveDir = GetCameraRelativeDirection(input.MoveAxis);
                actionDirection = moveDir.sqrMagnitude > 0.01f ? moveDir : transform.forward;
                transform.rotation = Quaternion.LookRotation(actionDirection, Vector3.up);
                subState = PlayerSubState.Dodge;
                return;
            }

            // 触发弹反（0.25s 精准窗口）
            if (input.ParryPressed && parryCooldownTimer <= 0f)
            {
                parryCooldownTimer = config.ParryCooldown;
                actionTimer = config.ParryWindow;
                IsParrying = true;
                subState = PlayerSubState.Parry;
                return;
            }

            // 触发轻击
            if (input.AttackPressed && attackCooldownTimer <= 0f)
            {
                attackCooldownTimer = config.LightAttackCooldown;
                actionTimer = config.LightAttackDuration;
                subState = PlayerSubState.LightAttack;
                return;
            }

            // 2. 正常走/跑移动
            Vector3 desiredDir = GetCameraRelativeDirection(input.MoveAxis);
            bool hasMove = desiredDir.sqrMagnitude > 0.01f;
            float targetSpeed = hasMove ? (input.SprintHeld ? config.RunSpeed : config.WalkSpeed) : 0f;

            if (hasMove)
            {
                RotateTowards(desiredDir);
                subState = input.SprintHeld ? PlayerSubState.Run : PlayerSubState.Walk;
            }
            else
            {
                subState = PlayerSubState.Idle;
            }

            Vector3 targetHoriz = desiredDir * targetSpeed;
            Vector3 currentHoriz = new Vector3(velocity.x, 0f, velocity.z);
            currentHoriz = Vector3.MoveTowards(currentHoriz, targetHoriz, config.GroundAcceleration * dt);

            velocity.x = currentHoriz.x;
            velocity.z = currentHoriz.z;
            velocity.y = controller.isGrounded ? -2.5f : velocity.y + config.Gravity * dt;

            controller.Move(velocity * dt);
        }

        private void RecordSafePointIfValid(float dt)
        {
            safePointTimer -= dt;
            if (safePointTimer > 0f) return;
            safePointTimer = config.SafePointRecordInterval;

            // 仅在实体地面/屋顶上（非水体且非边缘悬空）记录安全复位点
            if (GroundLayerName == "Ground" || GroundLayerName == "Roof")
            {
                lastSafePosition = transform.position + Vector3.up * 0.1f;
            }
        }

        #endregion

        #region Airborne State (一段跳 / 二段轻功 / 空中冲刺 / 缓降 / 自动检测屋檐翻越)

        private void EnterAirborne(PlayerSubState initialSub)
        {
            mainState = PlayerMainState.Airborne;
            subState = initialSub;
            IsInvincible = false;
            IsParrying = false;
        }

        private void TickAirborne(float dt, PlayerInputFrame input)
        {
            // 1. 空中冲刺子态（平飞高机动，零重力，实现 ~16m 跨水轻功）
            if (subState == PlayerSubState.AirDash)
            {
                actionTimer -= dt;
                velocity = actionDirection * config.AirDashSpeed;
                velocity.y = 0.6f; // 轻微上扬防擦水面
                controller.Move(velocity * dt);

                if (TryDetectAndStartLedgeClimb()) return;

                if (actionTimer <= 0f)
                {
                    subState = PlayerSubState.Fall;
                }
                return;
            }

            // 2. 触发二段轻功（高度 3.8m）
            if (jumpBufferTimer > 0f && doubleJumpAvailable)
            {
                jumpBufferTimer = 0f;
                doubleJumpAvailable = false;
                velocity.y = config.GetJumpVelocity(config.DoubleJumpHeight);
                subState = PlayerSubState.DoubleJump;
                AudioManager.Instance?.PlaySfx("Audio/sfx_qinggong_whoosh", transform.position, 0.7f, 0.08f, spatial: false);
            }

            // 3. 触发空中冲刺（右键 / Ctrl / 空中按 Shift）
            bool triggerDash = input.DodgePressed || (input.SprintHeld && subState == PlayerSubState.DoubleJump && velocity.y < 2.5f);
            if (triggerDash && airDashAvailable && CurrentStamina >= config.AirDashStaminaCost)
            {
                airDashAvailable = false;
                CurrentStamina -= config.AirDashStaminaCost;
                actionTimer = config.AirDashDuration;
                Vector3 dashDir = GetCameraRelativeDirection(input.MoveAxis);
                actionDirection = dashDir.sqrMagnitude > 0.01f ? dashDir : transform.forward;
                transform.rotation = Quaternion.LookRotation(actionDirection, Vector3.up);
                subState = PlayerSubState.AirDash;
                AudioManager.Instance?.PlaySfx("Audio/sfx_qinggong_whoosh", transform.position, 0.85f, 0.06f, spatial: false);
                return;
            }

            // 4. 空中水平控制
            Vector3 moveDir = GetCameraRelativeDirection(input.MoveAxis);
            if (moveDir.sqrMagnitude > 0.01f)
            {
                RotateTowards(moveDir);
            }
            Vector3 targetHoriz = moveDir * (input.SprintHeld ? config.RunSpeed : config.WalkSpeed);
            Vector3 horiz = new Vector3(velocity.x, 0f, velocity.z);
            horiz = Vector3.MoveTowards(horiz, targetHoriz, config.AirControlAcceleration * dt);
            velocity.x = horiz.x;
            velocity.z = horiz.z;

            // 5. 重力与长按 Space 轻功缓降
            bool isGliding = velocity.y < 0f && input.JumpHeld;
            if (isGliding)
            {
                subState = PlayerSubState.Glide;
                velocity.y = Mathf.Max(velocity.y + config.Gravity * 0.4f * dt, config.GlideMaxFallSpeed);
            }
            else
            {
                float gMult = velocity.y < 0f ? config.FallGravityMultiplier : 1f;
                velocity.y += config.Gravity * gMult * dt;
                if (velocity.y < -0.5f && subState != PlayerSubState.DoubleJump)
                {
                    subState = PlayerSubState.Fall;
                }
            }

            controller.Move(velocity * dt);

            // 6. 落地判定
            if (controller.isGrounded && velocity.y <= 0f)
            {
                EnterGrounded();
                return;
            }

            // 7. 屋檐/挑台翻越检测
            if (velocity.y < 6f)
            {
                TryDetectAndStartLedgeClimb();
            }
        }

        private bool TryDetectAndStartLedgeClimb()
        {
            Vector3 fwd = transform.forward;
            Vector3 chestOrigin = transform.position + Vector3.up * config.LedgeMinHeight;

            // 射线 1：胸前向前探测墙面/飞檐立面
            if (!Physics.Raycast(chestOrigin, fwd, out RaycastHit wallHit, config.LedgeDetectDistance, config.ClimbableMask, QueryTriggerInteraction.Ignore))
            {
                return false;
            }

            // 射线 2：从墙面内侧上方垂直向下探测可站立屋檐顶面
            Vector3 topProbeStart = wallHit.point + fwd * 0.35f + Vector3.up * (config.LedgeMaxHeight - config.LedgeMinHeight + 0.35f);
            if (!Physics.Raycast(topProbeStart, Vector3.down, out RaycastHit topHit, config.LedgeMaxHeight + 0.3f, config.ClimbableMask, QueryTriggerInteraction.Ignore))
            {
                return false;
            }

            float climbDeltaY = topHit.point.y - transform.position.y;
            if (climbDeltaY < config.LedgeMinHeight || climbDeltaY > config.LedgeMaxHeight)
            {
                return false;
            }

            // 确保顶面有站立空间（避免穿入天花板）
            Vector3 candidateStand = topHit.point + fwd * 0.25f + Vector3.up * 0.08f;
            if (Physics.CheckCapsule(candidateStand + Vector3.up * 0.45f, candidateStand + Vector3.up * 1.35f, controller.radius * 0.85f, config.GroundMask, QueryTriggerInteraction.Ignore))
            {
                return false;
            }

            mainState = PlayerMainState.LedgeClimb;
            subState = PlayerSubState.Climbing;
            ledgeStartPos = transform.position;
            ledgeTargetPos = candidateStand;
            ledgeTimer = 0f;
            velocity = Vector3.zero;
            doubleJumpAvailable = true;
            airDashAvailable = true;
            return true;
        }

        #endregion

        #region LedgeClimb State

        private void TickLedgeClimb(float dt)
        {
            ledgeTimer += dt;
            float t = Mathf.Clamp01(ledgeTimer / Mathf.Max(0.05f, config.LedgeClimbDuration));

            // 先抬升 Y 再前移 XZ，呈现自然的武侠翻檐弧线
            Vector3 nextPos;
            if (t < 0.55f)
            {
                float upT = t / 0.55f;
                nextPos = new Vector3(
                    Mathf.Lerp(ledgeStartPos.x, ledgeTargetPos.x, upT * 0.35f),
                    Mathf.Lerp(ledgeStartPos.y, ledgeTargetPos.y + 0.15f, upT),
                    Mathf.Lerp(ledgeStartPos.z, ledgeTargetPos.z, upT * 0.35f));
            }
            else
            {
                float fwdT = (t - 0.55f) / 0.45f;
                nextPos = Vector3.Lerp(
                    new Vector3(Mathf.Lerp(ledgeStartPos.x, ledgeTargetPos.x, 0.35f), ledgeTargetPos.y + 0.15f, Mathf.Lerp(ledgeStartPos.z, ledgeTargetPos.z, 0.35f)),
                    ledgeTargetPos,
                    fwdT);
            }

            controller.enabled = false;
            transform.position = nextPos;
            controller.enabled = true;

            if (t >= 1f)
            {
                lastSafePosition = ledgeTargetPos;
                EnterGrounded();
            }
        }

        #endregion

        #region Swimming & OOB Reset State (燕云风格自由游泳 + 踏水轻功跃出水面)

        private void OnTriggerEnter(Collider other)
        {
            if (config == null) return;
            if (((1 << other.gameObject.layer) & config.WaterMask.value) != 0)
            {
                waterTriggerCount++;
                currentWaterSurfaceY = other.bounds.max.y;
                if (waterExitGraceTimer <= 0f && mainState != PlayerMainState.Swimming && mainState != PlayerMainState.WaterReset)
                {
                    EnterSwimming();
                }
            }
        }

        private void OnTriggerExit(Collider other)
        {
            if (config == null) return;
            if (((1 << other.gameObject.layer) & config.WaterMask.value) != 0)
            {
                waterTriggerCount = Mathf.Max(0, waterTriggerCount - 1);
                if (waterTriggerCount == 0 && mainState == PlayerMainState.Swimming)
                {
                    EnterAirborne(PlayerSubState.Fall);
                }
            }
        }

        private void EnterSwimming()
        {
            mainState = PlayerMainState.Swimming;
            subState = PlayerSubState.SwimIdle;
            doubleJumpAvailable = true;
            airDashAvailable = true;
            IsInvincible = false;
            IsParrying = false;
            velocity.y = 0f;
        }

        private void TickSwimming(float dt, PlayerInputFrame input)
        {
            // 按 Space 直接施展「踏水轻功」跃出水面，并重置二段跳与空中冲刺！
            if (jumpBufferTimer > 0f)
            {
                jumpBufferTimer = 0f;
                waterExitGraceTimer = 0.35f;
                doubleJumpAvailable = true;
                airDashAvailable = true;
                velocity.y = config.GetJumpVelocity(config.FirstJumpHeight * 1.15f);
                EnterAirborne(PlayerSubState.Jump1);
                controller.Move(velocity * dt);
                return;
            }

            Vector3 desiredDir = GetCameraRelativeDirection(input.MoveAxis);
            bool hasMove = desiredDir.sqrMagnitude > 0.01f;
            float swimSpeed = hasMove ? (input.SprintHeld ? 7.5f : 4.8f) : 0f;

            if (hasMove)
            {
                RotateTowards(desiredDir);
                subState = input.SprintHeld ? PlayerSubState.WaterSprint : PlayerSubState.SwimMove;
            }
            else
            {
                subState = PlayerSubState.SwimIdle;
            }

            Vector3 horiz = Vector3.MoveTowards(new Vector3(velocity.x, 0f, velocity.z), desiredDir * swimSpeed, 18f * dt);
            velocity.x = horiz.x;
            velocity.z = horiz.z;

            // 平滑浮力：让人物胸部/头部自然浮于水面之上
            float targetY = currentWaterSurfaceY - 0.85f;
            float deltaY = targetY - transform.position.y;
            velocity.y = Mathf.Clamp(deltaY * 6.5f, -4f, 4.5f);

            controller.Move(velocity * dt);

            // 若游到岸边/浅滩且脚下踩到实体岸坡，自动上岸切回 Grounded
            if (controller.isGrounded && transform.position.y >= currentWaterSurfaceY + 0.15f)
            {
                waterTriggerCount = 0;
                EnterGrounded();
            }
        }

        private void EnterWaterReset()
        {
            mainState = PlayerMainState.WaterReset;
            subState = PlayerSubState.Resetting;
            waterResetTimer = config.WaterResetDelay;
            velocity = Vector3.zero;
            IsInvincible = true;
            IsParrying = false;
            Debug.Log($"[PlayerHFSM] 检测到掉出世界虚空，{config.WaterResetDelay:0.00}s 后复位至安全点 {lastSafePosition}");
        }

        private void TickWaterReset(float dt)
        {
            waterResetTimer -= dt;
            if (waterResetTimer > 0f) return;

            controller.enabled = false;
            transform.position = lastSafePosition + Vector3.up * 0.25f;
            controller.enabled = true;

            velocity = Vector3.zero;
            EnterGrounded();
        }

        #endregion

        #region Helpers & Visual Feedback

        private Vector3 GetCameraRelativeDirection(Vector2 moveAxis)
        {
            if (moveAxis.sqrMagnitude < 0.001f) return Vector3.zero;

            if (cameraTransform != null)
            {
                Vector3 camFwd = cameraTransform.forward;
                Vector3 camRight = cameraTransform.right;
                camFwd.y = 0f;
                camRight.y = 0f;
                camFwd.Normalize();
                camRight.Normalize();
                return (camFwd * moveAxis.y + camRight * moveAxis.x).normalized;
            }
            return new Vector3(moveAxis.x, 0f, moveAxis.y).normalized;
        }

        private void RotateTowards(Vector3 direction)
        {
            float targetAngle = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
            float angle = Mathf.SmoothDampAngle(transform.eulerAngles.y, targetAngle, ref turnSmoothVelocity, config.RotationSmoothTime);
            transform.rotation = Quaternion.Euler(0f, angle, 0f);
        }

        private void UpdateVisualFeedback()
        {
            if (parryRingVisual != null) parryRingVisual.SetActive(IsParrying);
            if (attackArcVisual != null) attackArcVisual.SetActive(IsAttacking);

            if (visualBodyRenderer != null)
            {
                Color c = new Color(0.18f, 0.42f, 0.52f, 1f); // 默认青衫
                if (IsParrying) c = new Color(1.0f, 0.85f, 0.2f, 1f);
                else if (IsInvincible) c = new Color(0.55f, 0.90f, 1.0f, 1f);
                else if (subState == PlayerSubState.AirDash) c = new Color(0.35f, 0.95f, 0.70f, 1f);
                else if (mainState == PlayerMainState.LedgeClimb) c = new Color(0.95f, 0.62f, 0.22f, 1f);
                else if (mainState == PlayerMainState.WaterReset) c = new Color(0.92f, 0.28f, 0.28f, 1f);

                visualBodyRenderer.GetPropertyBlock(mpb);
                mpb.SetColor("_BaseColor", c);
                mpb.SetColor("_Color", c);
                visualBodyRenderer.SetPropertyBlock(mpb);
            }
        }

        #endregion
    }
}
