using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace YanyunSJTU.Runtime
{
    /// <summary>
    /// 客户端音频管理系统：
    ///   - 双通道 BGM 交叉淡入淡出（雾锁南洋古筝 -> 钟鸣雾散晨曦）
    ///   - 基于 ComponentPool&lt;AudioSource&gt; 的 2D/3D 空间音效池（零 Instantiate/Destroy GC）
    ///   - 通过 AssetManager 统一加载与缓存 AudioClip
    ///   - 订阅 EventBus 自动响应弹反、命中、拾取、敲钟等核心事件
    /// </summary>
    public class AudioManager : MonoBehaviour
    {
        public static AudioManager Instance { get; private set; }

        [SerializeField, Range(0f, 1f)] private float bgmVolume = 0.36f;
        [SerializeField, Range(0f, 1f)] private float sfxVolume = 0.78f;
        [SerializeField] private int sfxPoolPrewarm = 10;

        private AudioSource bgmA;
        private AudioSource bgmB;
        private bool usingA = true;
        private Coroutine crossfadeRoutine;

        private ComponentPool<AudioSource> sfxPool;
        private readonly List<ActiveSfx> activeSfxList = new List<ActiveSfx>(16);
        private readonly Dictionary<string, AudioClip> clipCache = new Dictionary<string, AudioClip>(16);

        private struct ActiveSfx
        {
            public AudioSource Source;
            public float ReleaseTime;
        }

        public int ActiveSfxCount => activeSfxList.Count;
        public int PoolReuseHits => sfxPool != null ? sfxPool.TotalReuseHits : 0;
        public int PoolTotalCreated => sfxPool != null ? sfxPool.TotalCreated : 0;

        public static AudioManager EnsureInstance()
        {
            if (Instance != null) return Instance;
            AudioManager existing = FindFirstObjectByType<AudioManager>();
            if (existing != null)
            {
                Instance = existing;
                return existing;
            }
            GameObject go = new GameObject("System_AudioManager");
            Instance = go.AddComponent<AudioManager>();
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

            bgmA = CreateBgmSource("BGM_Channel_A");
            bgmB = CreateBgmSource("BGM_Channel_B");

            Transform poolRoot = new GameObject("SFX_Pool").transform;
            poolRoot.SetParent(transform, false);
            sfxPool = new ComponentPool<AudioSource>(
                () => CreatePooledSfxSource(poolRoot),
                poolRoot,
                prewarmCount: sfxPoolPrewarm,
                maxCapacity: 32);
        }

        private void Start()
        {
            if (!Application.isBatchMode)
            {
                PlayBgm("Audio/bgm_fog_guzheng", 1.2f);
            }
        }

        private void OnEnable()
        {
            EventBus.Subscribe<CombatHitEvent>(OnCombatHit);
            EventBus.Subscribe<BellRungEvent>(OnBellRung);
            EventBus.Subscribe<OddityCollectedEvent>(OnOddityCollected);
            EventBus.Subscribe<ItemCollectedEvent>(OnItemCollected);
        }

        private void OnDisable()
        {
            EventBus.Unsubscribe<CombatHitEvent>(OnCombatHit);
            EventBus.Unsubscribe<BellRungEvent>(OnBellRung);
            EventBus.Unsubscribe<OddityCollectedEvent>(OnOddityCollected);
            EventBus.Unsubscribe<ItemCollectedEvent>(OnItemCollected);
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            float now = Time.unscaledTime;
            for (int i = activeSfxList.Count - 1; i >= 0; i--)
            {
                ActiveSfx item = activeSfxList[i];
                if (item.Source == null || now >= item.ReleaseTime || !item.Source.isPlaying)
                {
                    if (item.Source != null)
                    {
                        item.Source.Stop();
                        item.Source.clip = null;
                        sfxPool.Release(item.Source);
                    }
                    activeSfxList.RemoveAt(i);
                }
            }
        }

        private AudioSource CreateBgmSource(string goName)
        {
            GameObject go = new GameObject(goName);
            go.transform.SetParent(transform, false);
            AudioSource src = go.AddComponent<AudioSource>();
            src.loop = true;
            src.playOnAwake = false;
            src.spatialBlend = 0f;
            src.volume = 0f;
            return src;
        }

        private AudioSource CreatePooledSfxSource(Transform parent)
        {
            GameObject go = new GameObject("Pooled_SFX");
            go.transform.SetParent(parent, false);
            AudioSource src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.loop = false;
            src.minDistance = 2.5f;
            src.maxDistance = 35f;
            src.rolloffMode = AudioRolloffMode.Linear;
            return src;
        }

        private AudioClip LoadClip(string resourcePath)
        {
            if (string.IsNullOrEmpty(resourcePath)) return null;
            if (clipCache.TryGetValue(resourcePath, out AudioClip cached) && cached != null)
            {
                return cached;
            }
            AudioClip clip = AssetManager.EnsureInstance().LoadSync<AudioClip>(resourcePath);
            if (clip != null)
            {
                clipCache[resourcePath] = clip;
            }
            return clip;
        }

        public void PlayBgm(string resourcePath, float fadeSeconds = 1.5f)
        {
            AudioClip clip = LoadClip(resourcePath);
            if (clip == null) return;

            AudioSource next = usingA ? bgmB : bgmA;
            AudioSource prev = usingA ? bgmA : bgmB;
            usingA = !usingA;

            next.clip = clip;
            next.volume = 0f;
            next.Play();

            if (crossfadeRoutine != null) StopCoroutine(crossfadeRoutine);
            crossfadeRoutine = StartCoroutine(CrossfadeRoutine(prev, next, Mathf.Max(0.05f, fadeSeconds)));
        }

        private IEnumerator CrossfadeRoutine(AudioSource from, AudioSource to, float duration)
        {
            float elapsed = 0f;
            float fromStart = from != null ? from.volume : 0f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                if (from != null) from.volume = Mathf.Lerp(fromStart, 0f, t);
                if (to != null) to.volume = Mathf.Lerp(0f, bgmVolume, t);
                yield return null;
            }
            if (from != null)
            {
                from.volume = 0f;
                from.Stop();
            }
            if (to != null) to.volume = bgmVolume;
            crossfadeRoutine = null;
        }

        public AudioSource PlaySfx(string resourcePath, Vector3 worldPos, float volumeScale = 1f, float pitchJitter = 0.05f, bool spatial = true)
        {
            AudioClip clip = LoadClip(resourcePath);
            if (clip == null || sfxPool == null) return null;

            AudioSource src = sfxPool.Get(worldPos, Quaternion.identity);
            if (src == null) return null;

            src.clip = clip;
            src.volume = sfxVolume * Mathf.Clamp01(volumeScale);
            src.pitch = 1f + Random.Range(-pitchJitter, pitchJitter);
            src.spatialBlend = spatial ? 0.72f : 0f;
            src.Play();

            activeSfxList.Add(new ActiveSfx
            {
                Source = src,
                ReleaseTime = Time.unscaledTime + (clip.length / Mathf.Max(0.25f, src.pitch)) + 0.08f
            });
            return src;
        }

        public void PlayUiClick()
        {
            PlaySfx("Audio/sfx_ui_click", Vector3.zero, 0.55f, 0.03f, spatial: false);
        }

        private void OnCombatHit(CombatHitEvent evt)
        {
            Vector3 pos = Camera.main != null ? Camera.main.transform.position : Vector3.zero;
            if (evt.WasParried)
            {
                PlaySfx("Audio/sfx_parry_clang", pos, 1.0f, 0.04f, spatial: false);
            }
            else
            {
                PlaySfx("Audio/sfx_sword_hit", pos, 0.85f, 0.08f, spatial: false);
            }
        }

        private void OnBellRung(BellRungEvent evt)
        {
            Vector3 pos = Camera.main != null ? Camera.main.transform.position : Vector3.zero;
            PlaySfx("Audio/sfx_bronze_bell", pos, 1.0f, 0.01f, spatial: false);
            PlayBgm("Audio/bgm_dawn_clear", Mathf.Max(1.5f, evt.TransitionDuration));
        }

        private void OnOddityCollected(OddityCollectedEvent evt)
        {
            PlaySfx("Audio/sfx_pickup_jade", Vector3.zero, 0.8f, 0.04f, spatial: false);
        }

        private void OnItemCollected(ItemCollectedEvent evt)
        {
            PlaySfx("Audio/sfx_pickup_jade", Vector3.zero, 0.85f, 0.03f, spatial: false);
        }
    }
}
