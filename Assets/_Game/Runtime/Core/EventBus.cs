using System;
using System.Collections.Generic;

namespace YanyunSJTU.Runtime
{
    public interface IGameEvent { }

    public struct POIInteractedEvent : IGameEvent
    {
        public string PoiId;
        public string DisplayName;
        public POIType Type;
    }

    public struct ItemCollectedEvent : IGameEvent
    {
        public string ItemId;
        public string DisplayName;
    }

    public struct OddityCollectedEvent : IGameEvent
    {
        public string OddityId;
        public int CollectedCount;
        public int TotalCount;
    }

    public struct QuestUpdatedEvent : IGameEvent
    {
        public string QuestId;
        public string Title;
        public string Objective;
        public bool IsCompleted;
    }

    public struct SealBrokenEvent : IGameEvent
    {
        public string SealId;
    }

    public struct BellRungEvent : IGameEvent
    {
        public float TransitionDuration;
    }

    public struct EnemyCommandEvent : IGameEvent
    {
        public string EnemyTag;
        public string Command;
    }

    public struct CombatHitEvent : IGameEvent
    {
        public string AttackerId;
        public string TargetId;
        public float Damage;
        public bool WasParried;
        public UnityEngine.Vector3 Knockback;
    }

    /// <summary>
    /// Stage 4 核心：零 GC 结构体事件总线（无装箱、泛型静态桶分派）。
    /// </summary>
    public static class EventBus
    {
        private static class Channel<T> where T : struct, IGameEvent
        {
            public static readonly List<Action<T>> Listeners = new List<Action<T>>(16);
        }

        public static void Subscribe<T>(Action<T> handler) where T : struct, IGameEvent
        {
            if (handler == null) return;
            var list = Channel<T>.Listeners;
            if (!list.Contains(handler)) list.Add(handler);
        }

        public static void Unsubscribe<T>(Action<T> handler) where T : struct, IGameEvent
        {
            if (handler == null) return;
            Channel<T>.Listeners.Remove(handler);
        }

        public static void Publish<T>(in T evt) where T : struct, IGameEvent
        {
            var list = Channel<T>.Listeners;
            for (int i = list.Count - 1; i >= 0; i--)
            {
                if (i < list.Count) list[i]?.Invoke(evt);
            }
        }

        public static void Clear<T>() where T : struct, IGameEvent
        {
            Channel<T>.Listeners.Clear();
        }
    }
}
