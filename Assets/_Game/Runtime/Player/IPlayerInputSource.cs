using UnityEngine;

namespace YanyunSJTU.Runtime
{
    /// <summary>
    /// 零 GC 单帧输入快照（同时供玩家键鼠、后续 Stage 6 AutoBot 与输入回放系统复用）。
    /// </summary>
    public struct PlayerInputFrame
    {
        public Vector2 MoveAxis;
        public Vector2 LookDelta;
        public float ZoomDelta;
        public bool SprintHeld;
        public bool JumpPressed;
        public bool JumpHeld;
        public bool DodgePressed;
        public bool AttackPressed;
        public bool ParryPressed;
    }

    public interface IPlayerInputSource
    {
        PlayerInputFrame SampleInput();
    }
}
