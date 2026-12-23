using UnityEngine;
using UnityEngine.InputSystem;

namespace YanyunSJTU.Runtime
{
    /// <summary>
    /// 基于 Unity New Input System (Keyboard & Mouse) 的默认输入源。
    /// 键位：WASD 移动 | Shift 疾跑/空中冲刺 | Space 跳跃/二段轻功/长按缓降 | Ctrl/右键 闪避 | 左键/J 轻击 | Q/F 弹反(0.25s)。
    /// </summary>
    public class KeyboardMouseInputSource : MonoBehaviour, IPlayerInputSource
    {
        [SerializeField] private float mouseSensitivity = 0.14f;
        [SerializeField] private float scrollSensitivity = 0.01f;

        public PlayerInputFrame SampleInput()
        {
            PlayerInputFrame frame = default;
            if (GameMenuController.IsGameplayInputBlocked) return frame;

            Keyboard kb = Keyboard.current;
            Mouse mouse = Mouse.current;
            bool pinning3D = GameMenuController.Is3DPinningActive;
            bool freeCursor = GameMenuController.IsFreeCursorModifierHeld;
            bool suppressCombatMouse = pinning3D || freeCursor;

            if (kb != null)
            {
                float x = (kb.dKey.isPressed ? 1f : 0f) - (kb.aKey.isPressed ? 1f : 0f);
                float y = (kb.wKey.isPressed ? 1f : 0f) - (kb.sKey.isPressed ? 1f : 0f);
                Vector2 move = new Vector2(x, y);
                if (move.sqrMagnitude > 1f) move.Normalize();
                frame.MoveAxis = move;

                frame.SprintHeld = kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed;
                frame.JumpPressed = kb.spaceKey.wasPressedThisFrame;
                frame.JumpHeld = kb.spaceKey.isPressed;
                if (!suppressCombatMouse)
                {
                    // Ctrl 专用于《燕云》式呼出自由光标与 Ctrl+左键打点；闪避使用 C / 右键
                    frame.DodgePressed = kb.cKey.wasPressedThisFrame;
                    frame.AttackPressed = kb.jKey.wasPressedThisFrame;
                    frame.ParryPressed = kb.qKey.wasPressedThisFrame || kb.fKey.wasPressedThisFrame;
                }
            }

            if (mouse != null)
            {
                if (Cursor.lockState == CursorLockMode.Locked || mouse.rightButton.isPressed)
                {
                    frame.LookDelta = mouse.delta.ReadValue() * mouseSensitivity;
                }
                frame.ZoomDelta = mouse.scroll.ReadValue().y * scrollSensitivity;

                if (!suppressCombatMouse)
                {
                    if (mouse.rightButton.wasPressedThisFrame) frame.DodgePressed = true;
                    if (mouse.leftButton.wasPressedThisFrame && Cursor.lockState == CursorLockMode.Locked)
                    {
                        frame.AttackPressed = true;
                    }
                }
            }

            return frame;
        }
    }
}
