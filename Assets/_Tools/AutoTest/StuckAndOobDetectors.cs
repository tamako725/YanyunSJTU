using System;
using System.Collections.Generic;
using UnityEngine;
using YanyunSJTU.Runtime;

namespace YanyunSJTU.AutoTest
{
    [Serializable]
    public struct StuckRecord
    {
        public float Timestamp;
        public Vector3 Position;
        public string PlayerState;
        public string TargetPoiId;
    }

    [Serializable]
    public struct OobRecord
    {
        public float Timestamp;
        public Vector3 Position;
        public string PlayerState;
    }

    /// <summary>
    /// Stage 6：卡死检测器（移动指令下连续 3.0s 水平位移 < 0.5m 触发卡死记录）。
    /// </summary>
    public class StuckDetector
    {
        private readonly float windowSeconds;
        private readonly float minHorizontalDelta;
        private Vector3 anchorPos;
        private float timer;
        private bool initialized;

        public readonly List<StuckRecord> Records = new List<StuckRecord>();

        public StuckDetector(float stuckWindowSec = 3.0f, float minDeltaMeters = 0.5f)
        {
            windowSeconds = stuckWindowSec;
            minHorizontalDelta = minDeltaMeters;
        }

        public void Reset(Vector3 currentPos)
        {
            anchorPos = currentPos;
            timer = 0f;
            initialized = true;
        }

        public bool Tick(PlayerHFSM player, bool hasMoveIntent, string currentTargetPoiId, float dt)
        {
            if (player == null) return false;
            Vector3 pos = player.transform.position;
            if (!initialized || !hasMoveIntent)
            {
                Reset(pos);
                return false;
            }

            float horizDist = Vector2.Distance(new Vector2(pos.x, pos.z), new Vector2(anchorPos.x, anchorPos.z));
            if (horizDist >= minHorizontalDelta)
            {
                Reset(pos);
                return false;
            }

            timer += dt;
            if (timer >= windowSeconds)
            {
                Records.Add(new StuckRecord
                {
                    Timestamp = Time.time,
                    Position = pos,
                    PlayerState = player.CurrentStateName,
                    TargetPoiId = currentTargetPoiId
                });
                Debug.LogWarning($"[StuckDetector] 检测到疑似卡死！Pos={pos}, State={player.CurrentStateName}, Target={currentTargetPoiId}");
                Reset(pos);
                return true;
            }
            return false;
        }
    }

    /// <summary>
    /// Stage 6：越界检测器（Y < -1.0m 且连续超过 1.0s 未复位则报警）。
    /// </summary>
    public class OOBDetector
    {
        private readonly float thresholdY;
        private readonly float graceSeconds;
        private float oobTimer;

        public readonly List<OobRecord> Records = new List<OobRecord>();

        public OOBDetector(float yThreshold = -1.0f, float graceSec = 1.0f)
        {
            thresholdY = yThreshold;
            graceSeconds = graceSec;
        }

        public bool Tick(PlayerHFSM player, float dt)
        {
            if (player == null) return false;
            if (player.transform.position.y < thresholdY)
            {
                oobTimer += dt;
                if (oobTimer >= graceSeconds)
                {
                    Records.Add(new OobRecord
                    {
                        Timestamp = Time.time,
                        Position = player.transform.position,
                        PlayerState = player.CurrentStateName
                    });
                    Debug.LogError($"[OOBDetector] 检测到持续越界未复位！Pos={player.transform.position}");
                    oobTimer = 0f;
                    return true;
                }
            }
            else
            {
                oobTimer = 0f;
            }
            return false;
        }
    }
}
