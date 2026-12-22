using System;
using System.Collections.Generic;
using UnityEngine;

namespace YanyunSJTU.Runtime
{
    /// <summary>
    /// 通用零 GC 泛型对象池（适用于纯 C# 数据对象、事件载荷、缓冲容器等）。
    /// 支持预热、容量上限保护与命中率统计，满足商业客户端 GC 优化规范。
    /// </summary>
    public class ObjectPool<T> where T : class
    {
        private readonly Stack<T> inactive;
        private readonly Func<T> createFunc;
        private readonly Action<T> onGet;
        private readonly Action<T> onRelease;
        private readonly int maxCapacity;

        public int CountInactive => inactive.Count;
        public int CountActive { get; private set; }
        public int TotalCreated { get; private set; }
        public int TotalReuseHits { get; private set; }
        public float ReuseHitRate => (TotalCreated + TotalReuseHits) > 0
            ? (float)TotalReuseHits / (TotalCreated + TotalReuseHits)
            : 0f;

        public ObjectPool(
            Func<T> createFunc,
            Action<T> onGet = null,
            Action<T> onRelease = null,
            int initialCapacity = 8,
            int maxCapacity = 128)
        {
            this.createFunc = createFunc ?? throw new ArgumentNullException(nameof(createFunc));
            this.onGet = onGet;
            this.onRelease = onRelease;
            this.maxCapacity = Mathf.Max(1, maxCapacity);
            inactive = new Stack<T>(Mathf.Clamp(initialCapacity, 1, this.maxCapacity));
        }

        public void Prewarm(int count)
        {
            int target = Mathf.Min(count, maxCapacity);
            while (inactive.Count < target)
            {
                T item = createFunc();
                TotalCreated++;
                onRelease?.Invoke(item);
                inactive.Push(item);
            }
        }

        public T Get()
        {
            T item;
            if (inactive.Count > 0)
            {
                item = inactive.Pop();
                TotalReuseHits++;
            }
            else
            {
                item = createFunc();
                TotalCreated++;
            }

            CountActive++;
            onGet?.Invoke(item);
            return item;
        }

        public void Release(T item)
        {
            if (item == null) return;
            CountActive = Mathf.Max(0, CountActive - 1);
            onRelease?.Invoke(item);
            if (inactive.Count < maxCapacity)
            {
                inactive.Push(item);
            }
        }

        public void Clear()
        {
            inactive.Clear();
            CountActive = 0;
        }
    }

    /// <summary>
    /// Unity Component 专用对象池（用于 AudioSource、粒子特效、伤害飘字、投射物等）。
    /// 自动管理父节点层级与 SetActive 显隐，避免频繁 Instantiate / Destroy 造成的卡顿与 GC 峰值。
    /// </summary>
    public class ComponentPool<T> where T : Component
    {
        private readonly Stack<T> inactive;
        private readonly Func<T> factory;
        private readonly Transform poolRoot;
        private readonly int maxCapacity;

        public int CountInactive => inactive.Count;
        public int CountActive { get; private set; }
        public int TotalCreated { get; private set; }
        public int TotalReuseHits { get; private set; }

        public ComponentPool(Func<T> factory, Transform poolRoot, int prewarmCount = 0, int maxCapacity = 64)
        {
            this.factory = factory ?? throw new ArgumentNullException(nameof(factory));
            this.poolRoot = poolRoot;
            this.maxCapacity = Mathf.Max(1, maxCapacity);
            inactive = new Stack<T>(Mathf.Clamp(Mathf.Max(prewarmCount, 8), 1, this.maxCapacity));

            if (prewarmCount > 0)
            {
                Prewarm(prewarmCount);
            }
        }

        public void Prewarm(int count)
        {
            int target = Mathf.Min(count, maxCapacity);
            while (inactive.Count < target)
            {
                T inst = factory();
                if (inst == null) break;
                TotalCreated++;
                if (poolRoot != null) inst.transform.SetParent(poolRoot, false);
                inst.gameObject.SetActive(false);
                inactive.Push(inst);
            }
        }

        public T Get(Vector3 worldPos, Quaternion rotation)
        {
            T inst = null;
            while (inactive.Count > 0 && inst == null)
            {
                inst = inactive.Pop();
            }

            if (inst != null)
            {
                TotalReuseHits++;
            }
            else
            {
                inst = factory();
                TotalCreated++;
                if (inst != null && poolRoot != null)
                {
                    inst.transform.SetParent(poolRoot, false);
                }
            }

            if (inst != null)
            {
                inst.transform.SetPositionAndRotation(worldPos, rotation);
                inst.gameObject.SetActive(true);
                CountActive++;
            }
            return inst;
        }

        public void Release(T inst)
        {
            if (inst == null) return;
            CountActive = Mathf.Max(0, CountActive - 1);
            inst.gameObject.SetActive(false);
            if (poolRoot != null) inst.transform.SetParent(poolRoot, false);

            if (inactive.Count < maxCapacity)
            {
                inactive.Push(inst);
            }
            else
            {
                UnityEngine.Object.Destroy(inst.gameObject);
            }
        }
    }
}
