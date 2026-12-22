using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace YanyunSJTU.Runtime
{
    /// <summary>
    /// 统一资源管理器（带引用计数与异步加载封装）。
    /// 替代业务层散落的 Resources.Load，集中管理资源生命周期、缓存命中与按引用计数卸载，
    /// 后续接入 Addressables / AssetBundle 时仅需替换内部加载后端，业务层零改动。
    /// </summary>
    public class AssetManager : MonoBehaviour
    {
        public static AssetManager Instance { get; private set; }

        private class AssetEntry
        {
            public UnityEngine.Object Asset;
            public int RefCount;
        }

        private readonly Dictionary<string, AssetEntry> cache = new Dictionary<string, AssetEntry>(32);

        public int CachedAssetCount => cache.Count;
        public int CacheHitCount { get; private set; }
        public int CacheMissCount { get; private set; }

        public static AssetManager EnsureInstance()
        {
            if (Instance != null) return Instance;
            AssetManager existing = FindFirstObjectByType<AssetManager>();
            if (existing != null)
            {
                Instance = existing;
                return existing;
            }
            GameObject go = new GameObject("System_AssetManager");
            Instance = go.AddComponent<AssetManager>();
            return Instance;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            cache.Clear();
        }

        /// <summary>
        /// 同步加载并增加引用计数（用于启动期必要配置或测试兜底）。
        /// </summary>
        public T LoadSync<T>(string path) where T : UnityEngine.Object
        {
            if (string.IsNullOrEmpty(path)) return null;

            if (cache.TryGetValue(path, out AssetEntry entry) && entry.Asset is T cached)
            {
                entry.RefCount++;
                CacheHitCount++;
                return cached;
            }

            CacheMissCount++;
            T loaded = Resources.Load<T>(path);
            if (loaded != null)
            {
                cache[path] = new AssetEntry { Asset = loaded, RefCount = 1 };
            }
            return loaded;
        }

        /// <summary>
        /// 异步加载资源（Resources.LoadAsync 封装，支持回调与引用计数）。
        /// </summary>
        public Coroutine LoadAsync<T>(string path, Action<T> onCompleted) where T : UnityEngine.Object
        {
            return StartCoroutine(LoadAsyncRoutine(path, onCompleted));
        }

        private IEnumerator LoadAsyncRoutine<T>(string path, Action<T> onCompleted) where T : UnityEngine.Object
        {
            if (string.IsNullOrEmpty(path))
            {
                onCompleted?.Invoke(null);
                yield break;
            }

            if (cache.TryGetValue(path, out AssetEntry entry) && entry.Asset is T cached)
            {
                entry.RefCount++;
                CacheHitCount++;
                onCompleted?.Invoke(cached);
                yield break;
            }

            CacheMissCount++;
            ResourceRequest req = Resources.LoadAsync<T>(path);
            yield return req;

            T asset = req.asset as T;
            if (asset != null)
            {
                if (cache.TryGetValue(path, out AssetEntry existing))
                {
                    existing.RefCount++;
                }
                else
                {
                    cache[path] = new AssetEntry { Asset = asset, RefCount = 1 };
                }
            }
            onCompleted?.Invoke(asset);
        }

        /// <summary>
        /// 释放一次引用；当引用计数归零时从缓存移除并卸载非 GameObject 资源。
        /// </summary>
        public void Release(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            if (!cache.TryGetValue(path, out AssetEntry entry)) return;

            entry.RefCount--;
            if (entry.RefCount <= 0)
            {
                cache.Remove(path);
                if (entry.Asset != null && !(entry.Asset is GameObject) && !(entry.Asset is Component))
                {
                    Resources.UnloadAsset(entry.Asset);
                }
            }
        }

        public int GetRefCount(string path)
        {
            return cache.TryGetValue(path, out AssetEntry entry) ? entry.RefCount : 0;
        }
    }
}
