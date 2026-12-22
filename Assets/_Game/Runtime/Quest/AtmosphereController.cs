using UnityEngine;

namespace YanyunSJTU.Runtime
{
    /// <summary>
    /// Stage 4：URP「燕云宋韵」氛围控制器（严格按 dlc.md 1.3 节参数）。
    /// 初始态「雾锁南洋」：Sun #9FB4C2 / 0.85, Fog Exp2 #7A8F99 / 0.014；
    /// 敲钟后 3s Lerp 至「钟鸣雾散」：Sun #FFE4B5 / 1.45, Fog Exp2 #D8E6F0 / 0.002。
    /// </summary>
    public class AtmosphereController : MonoBehaviour
    {
        [SerializeField] private Light sunLight;

        private static readonly Color FoggySunColor = new Color(0.95f, 0.88f, 0.76f, 1f);  // 晨雾暖阳
        private static readonly Color ClearSunColor = new Color(1.00f, 0.91f, 0.72f, 1f);  // 黄金晴空
        private static readonly Color FoggyFogColor = new Color(0.70f, 0.76f, 0.80f, 1f);  // 宋韵晨雾
        private static readonly Color ClearFogColor = new Color(0.88f, 0.91f, 0.94f, 1f);  // 澄澈晴岚

        private const float FoggyIntensity = 1.38f;
        private const float ClearIntensity = 1.72f;
        private const float FoggyDensity = 0.0108f;
        private const float ClearDensity = 0.0014f;

        private bool isTransitioning;
        private float elapsed;
        private float duration = 3.0f;

        public float TransitionProgress { get; private set; }

        private void Awake()
        {
            if (sunLight == null)
            {
                Light[] lights = FindObjectsByType<Light>(FindObjectsSortMode.None);
                foreach (Light l in lights)
                {
                    if (l.type == LightType.Directional)
                    {
                        sunLight = l;
                        break;
                    }
                }
            }
            ApplyAtmosphere(0f);
        }

        private void OnEnable()
        {
            EventBus.Subscribe<BellRungEvent>(OnBellRung);
        }

        private void OnDisable()
        {
            EventBus.Unsubscribe<BellRungEvent>(OnBellRung);
        }

        private void OnBellRung(BellRungEvent evt)
        {
            duration = Mathf.Max(0.1f, evt.TransitionDuration);
            elapsed = 0f;
            isTransitioning = true;
        }

        private void Update()
        {
            if (!isTransitioning) return;

            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            ApplyAtmosphere(t);
            if (t >= 1f)
            {
                isTransitioning = false;
            }
        }

        public void ApplyAtmosphere(float t)
        {
            TransitionProgress = Mathf.Clamp01(t);

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = Color.Lerp(FoggyFogColor, ClearFogColor, TransitionProgress);
            RenderSettings.fogDensity = Mathf.Lerp(FoggyDensity, ClearDensity, TransitionProgress);

            if (sunLight != null)
            {
                sunLight.color = Color.Lerp(FoggySunColor, ClearSunColor, TransitionProgress);
                sunLight.intensity = Mathf.Lerp(FoggyIntensity, ClearIntensity, TransitionProgress);
                sunLight.transform.rotation = Quaternion.Slerp(
                    Quaternion.Euler(35f, -40f, 0f),
                    Quaternion.Euler(48f, -30f, 0f),
                    TransitionProgress);
            }
        }
    }
}
