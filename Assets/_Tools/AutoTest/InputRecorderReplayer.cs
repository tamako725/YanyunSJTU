using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using YanyunSJTU.Runtime;

namespace YanyunSJTU.AutoTest
{
    [Serializable]
    public struct RecordedInputFrame
    {
        public int FrameIndex;
        public Vector2 MoveAxis;
        public bool SprintHeld;
        public bool JumpPressed;
        public bool JumpHeld;
        public bool DodgePressed;
        public bool AttackPressed;
        public bool ParryPressed;
    }

    [Serializable]
    public class InputRecordingData
    {
        public string RecordedAtUtc;
        public List<RecordedInputFrame> Frames = new List<RecordedInputFrame>();
    }

    /// <summary>
    /// Stage 6：输入流 JSON 录制与确定性回放器（直接实现 IPlayerInputSource）。
    /// </summary>
    public class InputRecorderReplayer : IPlayerInputSource
    {
        private readonly IPlayerInputSource liveSource;
        private readonly InputRecordingData recording = new InputRecordingData();
        private int frameCounter;
        private int replayCursor;

        public bool IsRecording { get; private set; }
        public bool IsReplaying { get; private set; }
        public int RecordedFrameCount => recording.Frames.Count;
        public bool ReplayFinished => IsReplaying && replayCursor >= recording.Frames.Count;

        public InputRecorderReplayer(IPlayerInputSource source = null)
        {
            liveSource = source;
        }

        public void StartRecording()
        {
            recording.RecordedAtUtc = DateTime.UtcNow.ToString("O");
            recording.Frames.Clear();
            frameCounter = 0;
            IsRecording = true;
            IsReplaying = false;
        }

        public void StopRecording()
        {
            IsRecording = false;
        }

        public void SaveToJson(string filePath)
        {
            string dir = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(filePath, JsonUtility.ToJson(recording, true), Encoding.UTF8);
        }

        public void LoadAndStartReplay(string filePath)
        {
            string json = File.ReadAllText(filePath, Encoding.UTF8);
            InputRecordingData loaded = JsonUtility.FromJson<InputRecordingData>(json);
            recording.RecordedAtUtc = loaded != null ? loaded.RecordedAtUtc : string.Empty;
            recording.Frames = loaded != null && loaded.Frames != null ? loaded.Frames : new List<RecordedInputFrame>();
            replayCursor = 0;
            IsRecording = false;
            IsReplaying = true;
        }

        public PlayerInputFrame SampleInput()
        {
            if (IsReplaying)
            {
                if (replayCursor >= recording.Frames.Count) return default;
                RecordedInputFrame rf = recording.Frames[replayCursor++];
                return new PlayerInputFrame
                {
                    MoveAxis = rf.MoveAxis,
                    SprintHeld = rf.SprintHeld,
                    JumpPressed = rf.JumpPressed,
                    JumpHeld = rf.JumpHeld,
                    DodgePressed = rf.DodgePressed,
                    AttackPressed = rf.AttackPressed,
                    ParryPressed = rf.ParryPressed
                };
            }

            PlayerInputFrame frame = liveSource != null ? liveSource.SampleInput() : default;
            if (IsRecording)
            {
                recording.Frames.Add(new RecordedInputFrame
                {
                    FrameIndex = frameCounter++,
                    MoveAxis = frame.MoveAxis,
                    SprintHeld = frame.SprintHeld,
                    JumpPressed = frame.JumpPressed,
                    JumpHeld = frame.JumpHeld,
                    DodgePressed = frame.DodgePressed,
                    AttackPressed = frame.AttackPressed,
                    ParryPressed = frame.ParryPressed
                });
            }
            return frame;
        }
    }
}
