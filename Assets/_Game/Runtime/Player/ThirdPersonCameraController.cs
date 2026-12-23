using UnityEngine;
using UnityEngine.InputSystem;

namespace YanyunSJTU.Runtime
{
    /// <summary>
    /// Stage 2：第三人称轻功跟拍相机（支持左键锁光标 / ESC 解锁 / 鼠标环绕 / 滚轮缩放 / SphereCast 防穿墙）。
    /// </summary>
    public class ThirdPersonCameraController : MonoBehaviour
    {
        [SerializeField] private Transform target;
        [SerializeField] private Vector3 pivotOffset = new Vector3(0f, 1.55f, 0f);
        [SerializeField] private float distance = 6.2f;
        [SerializeField] private float minDistance = 3.0f;
        [SerializeField] private float maxDistance = 14.0f;
        [SerializeField] private float minPitch = -30f;
        [SerializeField] private float maxPitch = 68f;
        [SerializeField] private float mouseSensitivity = 0.16f;
        [SerializeField] private float zoomSpeed = 0.008f;
        [SerializeField] private float positionSmoothTime = 0.04f;
        [SerializeField] private LayerMask collisionMask = ~0;

        private float yaw;
        private float pitch = 18f;
        private Vector3 currentPosVelocity;
        private float shakeTimer;
        private float shakeDuration;
        private float shakeAmplitude;

        public void TriggerShake(float amplitude, float duration)
        {
            if (amplitude <= 0f || duration <= 0f) return;
            if (amplitude >= shakeAmplitude || shakeTimer <= 0f)
            {
                shakeAmplitude = amplitude;
                shakeDuration = duration;
                shakeTimer = duration;
            }
        }

        public void Configure(Transform followTarget, LayerMask wallMask)
        {
            target = followTarget;
            collisionMask = wallMask;
            if (target != null)
            {
                yaw = target.eulerAngles.y;
            }
        }

        private void Start()
        {
            if (target != null)
            {
                yaw = target.eulerAngles.y;
            }
        }

        private void LateUpdate()
        {
            if (target == null) return;

            HandleCursorLock();
            HandleOrbitInput();

            Vector3 pivot = target.position + pivotOffset;
            Quaternion rotation = Quaternion.Euler(pitch, yaw, 0f);
            Vector3 desiredOffset = rotation * new Vector3(0f, 0f, -distance);

            float actualDist = distance;
            if (Physics.SphereCast(pivot, 0.25f, desiredOffset.normalized, out RaycastHit hit, distance, collisionMask, QueryTriggerInteraction.Ignore))
            {
                actualDist = Mathf.Max(1.0f, hit.distance - 0.15f);
            }

            Vector3 desiredPos = pivot + desiredOffset.normalized * actualDist;
            transform.position = Vector3.SmoothDamp(transform.position, desiredPos, ref currentPosVelocity, positionSmoothTime);

            Vector3 shakeOffset = Vector3.zero;
            if (shakeTimer > 0f)
            {
                shakeTimer -= Time.unscaledDeltaTime;
                float decay = Mathf.Clamp01(shakeTimer / Mathf.Max(0.001f, shakeDuration));
                float t = Time.unscaledTime * 38f;
                float sx = (Mathf.PerlinNoise(t, 0.37f) - 0.5f) * 2f * shakeAmplitude * decay;
                float sy = (Mathf.PerlinNoise(0.73f, t) - 0.5f) * 2f * shakeAmplitude * decay;
                shakeOffset = transform.right * sx + transform.up * sy;
                transform.position += shakeOffset;
            }
            transform.LookAt(pivot + shakeOffset * 0.4f);
        }

        private void HandleCursorLock()
        {
            if (GameMenuController.IsGameplayInputBlocked) return;

            // 3D 实景打锚点模式 或 按住 Ctrl（《燕云》式呼出自由光标）：始终解锁显示鼠标，指哪打哪
            if (GameMenuController.Is3DPinningActive || GameMenuController.IsFreeCursorModifierHeld)
            {
                if (Cursor.lockState != CursorLockMode.None)
                {
                    Cursor.lockState = CursorLockMode.None;
                    Cursor.visible = true;
                }
                return;
            }

            Keyboard kb = Keyboard.current;
            Mouse mouse = Mouse.current;

            if (kb != null && kb.escapeKey.wasPressedThisFrame)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
            else if (mouse != null && mouse.leftButton.wasPressedThisFrame && Cursor.lockState != CursorLockMode.Locked)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
        }

        private void HandleOrbitInput()
        {
            if (GameMenuController.IsGameplayInputBlocked) return;
            Mouse mouse = Mouse.current;
            if (mouse == null) return;

            if (Cursor.lockState == CursorLockMode.Locked || mouse.rightButton.isPressed)
            {
                Vector2 delta = mouse.delta.ReadValue();
                yaw += delta.x * mouseSensitivity;
                pitch = Mathf.Clamp(pitch - delta.y * mouseSensitivity, minPitch, maxPitch);
            }

            float scroll = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(scroll) > 0.01f)
            {
                distance = Mathf.Clamp(distance - scroll * zoomSpeed, minDistance, maxDistance);
            }
        }
    }
}
