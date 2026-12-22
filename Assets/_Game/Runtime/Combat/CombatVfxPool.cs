using System.Collections.Generic;
using UnityEngine;

namespace YanyunSJTU.Runtime
{
    /// <summary>
    /// 战斗打击火花与弹反金光对象池（基于 ComponentPool，运行时零 Instantiate/Destroy GC）。
    /// </summary>
    public class CombatVfxPool : MonoBehaviour
    {
        public static CombatVfxPool Instance { get; private set; }

        private ComponentPool<ParticleSystem> sparkPool;
        private readonly List<ActiveVfx> activeList = new List<ActiveVfx>(16);

        private struct ActiveVfx
        {
            public ParticleSystem Ps;
            public float ReleaseTime;
        }

        public int PoolReuseHits => sparkPool != null ? sparkPool.TotalReuseHits : 0;
        public int PoolTotalCreated => sparkPool != null ? sparkPool.TotalCreated : 0;

        public static CombatVfxPool EnsureInstance()
        {
            if (Instance != null) return Instance;
            CombatVfxPool existing = FindFirstObjectByType<CombatVfxPool>();
            if (existing != null)
            {
                Instance = existing;
                return existing;
            }
            GameObject go = new GameObject("System_CombatVfxPool");
            Instance = go.AddComponent<CombatVfxPool>();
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

            Transform root = new GameObject("SparkPool").transform;
            root.SetParent(transform, false);
            sparkPool = new ComponentPool<ParticleSystem>(
                () => CreateSparkEmitter(root),
                root,
                prewarmCount: 6,
                maxCapacity: 24);
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            float now = Time.unscaledTime;
            for (int i = activeList.Count - 1; i >= 0; i--)
            {
                ActiveVfx item = activeList[i];
                if (item.Ps == null || now >= item.ReleaseTime)
                {
                    if (item.Ps != null)
                    {
                        item.Ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                        sparkPool.Release(item.Ps);
                    }
                    activeList.RemoveAt(i);
                }
            }
        }

        private ParticleSystem CreateSparkEmitter(Transform parent)
        {
            GameObject go = new GameObject("Pooled_HitSpark");
            go.transform.SetParent(parent, false);
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = 0.25f;
            main.startLifetime = 0.28f;
            main.startSpeed = new ParticleSystem.MinMaxCurve(3.5f, 8.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.14f);
            main.gravityModifier = 0.4f;
            main.maxParticles = 32;

            var emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 14) });

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.12f;

            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            if (shader != null)
            {
                Material mat = new Material(shader);
                mat.color = new Color(1f, 0.85f, 0.35f, 1f);
                renderer.sharedMaterial = mat;
            }
            return ps;
        }

        public void SpawnHitSpark(Vector3 worldPos, bool isParryGold)
        {
            if (sparkPool == null) return;
            ParticleSystem ps = sparkPool.Get(worldPos, Quaternion.identity);
            if (ps == null) return;

            var main = ps.main;
            main.startColor = isParryGold
                ? new Color(1.0f, 0.90f, 0.30f, 1f)
                : new Color(1.0f, 0.42f, 0.20f, 1f);
            main.startSize = isParryGold
                ? new ParticleSystem.MinMaxCurve(0.10f, 0.22f)
                : new ParticleSystem.MinMaxCurve(0.06f, 0.13f);

            ps.Clear(true);
            ps.Play(true);
            activeList.Add(new ActiveVfx { Ps = ps, ReleaseTime = Time.unscaledTime + 0.45f });
        }
    }
}
