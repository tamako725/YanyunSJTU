using UnityEngine;

namespace YanyunSJTU.Runtime
{
    /// <summary>
    /// 燕云/原神级立体多层月牙剑气刀光 & 弹反金环控制器：
    ///   - 彻底替代原先扁平蓝色方块，程序化构建 32 段弯曲月牙立体弧面 Mesh
    ///   - 3 层叠加（炽白核心刃芒 + 青金水墨主刀光 + 宽幅残影拖尾）
    ///   - 每次攻击自动轮换 3 段连招挥斩角度（右上斜劈 -> 左下逆撩 -> 水平横扫）
    ///   - 激活瞬间高速扫掠 + 弹性缩放 + 爆发青金剑气火星粒子，手感与打击感拉满！
    /// </summary>
    public class SwordSlashVfxController : MonoBehaviour
    {
        public enum VfxKind { SwordSlash, ParryBurst }

        [SerializeField] private VfxKind kind = VfxKind.SwordSlash;

        private Transform sweepPivot;
        private ParticleSystem slashSparks;
        private Material coreMat;
        private Material mainMat;
        private Material outerMat;
        private float activeElapsed;
        private int comboStep;
        private bool built;

        // 3段连招姿态（斜劈 / 逆撩 / 横扫）
        private static readonly Vector3[] ComboAngles =
        {
            new Vector3(14f, 0f, -24f),
            new Vector3(-12f, 0f, 152f),
            new Vector3(4f, 0f, 6f)
        };

        public void Configure(VfxKind vfxKind)
        {
            kind = vfxKind;
            // 仅在运行时动态构建程序化 Mesh 与材质，避免 EditMode 保存场景时产生未持久化资产告警
            if (Application.isPlaying)
            {
                EnsureBuilt();
            }
        }

        private void Awake()
        {
            EnsureBuilt();
        }

        private void OnEnable()
        {
            EnsureBuilt();
            activeElapsed = 0f;

            if (kind == VfxKind.SwordSlash)
            {
                comboStep = (comboStep + 1) % ComboAngles.Length;
                if (sweepPivot != null)
                {
                    sweepPivot.localRotation = Quaternion.Euler(ComboAngles[comboStep]) * Quaternion.Euler(0f, -72f, 0f);
                    sweepPivot.localScale = new Vector3(0.82f, 0.82f, 0.82f);
                }
            }
            else
            {
                if (sweepPivot != null)
                {
                    sweepPivot.localRotation = Quaternion.identity;
                    sweepPivot.localScale = Vector3.one * 0.45f;
                }
            }

            if (slashSparks != null)
            {
                slashSparks.Clear(true);
                slashSparks.Play(true);
            }
        }

        private void Update()
        {
            if (sweepPivot == null) return;
            activeElapsed += Time.deltaTime;

            if (kind == VfxKind.SwordSlash)
            {
                float t = Mathf.Clamp01(activeElapsed / 0.22f);
                float easeOut = 1f - Mathf.Pow(1f - t, 3f);
                float sweepYaw = Mathf.Lerp(-72f, 78f, easeOut);
                sweepPivot.localRotation = Quaternion.Euler(ComboAngles[comboStep]) * Quaternion.Euler(0f, sweepYaw, 0f);
                float scale = Mathf.Lerp(0.86f, 1.24f, easeOut);
                sweepPivot.localScale = new Vector3(scale, Mathf.Lerp(1.1f, 0.72f, t), scale);

                float alpha = Mathf.Clamp01(1f - Mathf.Pow(t, 1.8f));
                SetAlpha(coreMat, alpha);
                SetAlpha(mainMat, alpha * 0.92f);
                SetAlpha(outerMat, alpha * 0.56f);
            }
            else
            {
                float t = Mathf.Clamp01(activeElapsed / 0.28f);
                float easeOut = 1f - Mathf.Pow(1f - t, 3f);
                float s = Mathf.Lerp(0.55f, 1.38f, easeOut);
                sweepPivot.localScale = new Vector3(s, s, s);
                sweepPivot.localRotation = Quaternion.Euler(0f, activeElapsed * 420f, 0f);

                float alpha = Mathf.Clamp01(1f - t * t);
                SetAlpha(coreMat, alpha);
                SetAlpha(mainMat, alpha * 0.88f);
                SetAlpha(outerMat, alpha * 0.52f);
            }
        }

        private void EnsureBuilt()
        {
            if (built) return;
            built = true;

            // 清除旧的方块/圆柱渲染器
            MeshRenderer oldMr = GetComponent<MeshRenderer>();
            if (oldMr != null) oldMr.enabled = false;

            GameObject pivotGo = new GameObject("Vfx_SweepPivot");
            pivotGo.transform.SetParent(transform, false);
            pivotGo.transform.localPosition = Vector3.zero;
            sweepPivot = pivotGo.transform;

            if (kind == VfxKind.SwordSlash)
            {
                coreMat = MakeUnlitGlowMat(new Color(1.0f, 0.98f, 0.90f, 0.98f));
                mainMat = MakeUnlitGlowMat(new Color(0.28f, 0.92f, 1.0f, 0.90f));
                outerMat = MakeUnlitGlowMat(new Color(0.96f, 0.78f, 0.30f, 0.58f));

                // 3层立体月牙剑气弧面（内炽白刃芒 + 中青玉剑弧 + 外鎏金水墨拖尾）
                AddCrescentLayer(sweepPivot, "Slash_CoreWhite", 1.15f, 1.62f, 138f, 0.055f, coreMat, Vector3.zero);
                AddCrescentLayer(sweepPivot, "Slash_MidCyan", 0.88f, 1.85f, 162f, 0.11f, mainMat, new Vector3(0f, 0.01f, 0f));
                AddCrescentLayer(sweepPivot, "Slash_OuterGold", 0.70f, 2.08f, 178f, 0.16f, outerMat, new Vector3(0f, -0.02f, 0f));
                // 立体纵切副剑气（增强 3D 体积感，绝不单薄）
                GameObject cross = AddCrescentLayer(sweepPivot, "Slash_CrossVolume", 1.05f, 1.75f, 135f, 0.08f, mainMat, Vector3.zero);
                cross.transform.localRotation = Quaternion.Euler(22f, 0f, 0f);

                slashSparks = CreateBurstSparks(sweepPivot, new Color(0.45f, 0.95f, 1.0f, 1f), new Color(1.0f, 0.88f, 0.40f, 1f), 20);
            }
            else
            {
                coreMat = MakeUnlitGlowMat(new Color(1.0f, 0.98f, 0.82f, 0.98f));
                mainMat = MakeUnlitGlowMat(new Color(1.0f, 0.80f, 0.22f, 0.90f));
                outerMat = MakeUnlitGlowMat(new Color(0.95f, 0.45f, 0.14f, 0.55f));

                // 3D 鎏金弹反双层光环 + 十字金芒
                AddCrescentLayer(sweepPivot, "Parry_InnerRing", 0.85f, 1.18f, 360f, 0.08f, coreMat, Vector3.zero);
                AddCrescentLayer(sweepPivot, "Parry_OuterRing", 1.12f, 1.68f, 360f, 0.14f, mainMat, Vector3.zero);
                GameObject tiltRing = AddCrescentLayer(sweepPivot, "Parry_TiltRing", 0.95f, 1.42f, 360f, 0.07f, outerMat, Vector3.zero);
                tiltRing.transform.localRotation = Quaternion.Euler(28f, 0f, 18f);

                slashSparks = CreateBurstSparks(sweepPivot, new Color(1.0f, 0.92f, 0.36f, 1f), new Color(1.0f, 0.56f, 0.18f, 1f), 26);
            }
        }

        private static GameObject AddCrescentLayer(
            Transform parent,
            string name,
            float innerRadius,
            float outerRadius,
            float arcDegrees,
            float heightThickness,
            Material mat,
            Vector3 localPos)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.layer = 0;

            Mesh mesh = BuildCrescentRibbonMesh(innerRadius, outerRadius, arcDegrees, heightThickness, 28);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return go;
        }

        private static Mesh BuildCrescentRibbonMesh(float innerR, float outerR, float arcDeg, float thickness, int segments)
        {
            Mesh m = new Mesh { name = "ProceduralCrescentSlash" };
            int ringVerts = (segments + 1) * 3; // inner-mid, outer-top, outer-bot -> 3D beveled blade arc!
            Vector3[] verts = new Vector3[ringVerts];
            Vector2[] uvs = new Vector2[ringVerts];
            int[] tris = new int[segments * 12];

            float halfRad = arcDeg * 0.5f * Mathf.Deg2Rad;
            bool fullCircle = arcDeg >= 359f;

            for (int i = 0; i <= segments; i++)
            {
                float t = (float)i / segments;
                float ang = Mathf.Lerp(-halfRad, halfRad, t);
                // 两端收尖形成锋利月牙刃形
                float taper = fullCircle ? 1f : Mathf.Sin(t * Mathf.PI);
                float curOuter = Mathf.Lerp(innerR + 0.04f, outerR, Mathf.Pow(taper, 0.55f));
                float curInner = Mathf.Lerp(innerR, innerR * 0.92f, taper);
                float curH = thickness * (fullCircle ? 1f : taper);

                float sinA = Mathf.Sin(ang);
                float cosA = Mathf.Cos(ang);

                int baseIdx = i * 3;
                verts[baseIdx + 0] = new Vector3(sinA * curInner, 0f, cosA * curInner);
                verts[baseIdx + 1] = new Vector3(sinA * curOuter, curH * 0.5f, cosA * curOuter);
                verts[baseIdx + 2] = new Vector3(sinA * curOuter, -curH * 0.5f, cosA * curOuter);

                uvs[baseIdx + 0] = new Vector2(t, 0f);
                uvs[baseIdx + 1] = new Vector2(t, 1f);
                uvs[baseIdx + 2] = new Vector2(t, 1f);
            }

            int ti = 0;
            for (int i = 0; i < segments; i++)
            {
                int a0 = i * 3;
                int b0 = (i + 1) * 3;
                // 上斜面
                tris[ti++] = a0; tris[ti++] = a0 + 1; tris[ti++] = b0 + 1;
                tris[ti++] = a0; tris[ti++] = b0 + 1; tris[ti++] = b0;
                // 下斜面（双面立体体积感）
                tris[ti++] = a0; tris[ti++] = b0 + 2; tris[ti++] = a0 + 2;
                tris[ti++] = a0; tris[ti++] = b0; tris[ti++] = b0 + 2;
            }

            m.vertices = verts;
            m.uv = uvs;
            m.triangles = tris;
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        private static ParticleSystem CreateBurstSparks(Transform parent, Color colA, Color colB, short burstCount)
        {
            GameObject go = new GameObject("Slash_Sparks");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0f, 0f, 1.1f);
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = 0.25f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.16f, 0.34f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(3.5f, 9.0f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.14f);
            main.startColor = new ParticleSystem.MinMaxGradient(colA, colB);
            main.maxParticles = 40;

            var emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, burstCount) });

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 38f;
            shape.radius = 0.35f;

            ParticleSystemRenderer pr = go.GetComponent<ParticleSystemRenderer>();
            Shader sh = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Sprites/Default");
            if (sh != null)
            {
                Material pm = new Material(sh);
                pm.SetColor("_BaseColor", colA);
                pm.color = colA;
                pr.sharedMaterial = pm;
            }
            return ps;
        }

        private static Material MakeUnlitGlowMat(Color col)
        {
            Shader sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            Material m = new Material(sh);
            m.SetColor("_BaseColor", col);
            m.color = col;
            // 开启透明混合 + 双面渲染
            if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 1f);
            if (m.HasProperty("_Blend")) m.SetFloat("_Blend", 0f);
            if (m.HasProperty("_SrcBlend")) m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (m.HasProperty("_DstBlend")) m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
            if (m.HasProperty("_ZWrite")) m.SetFloat("_ZWrite", 0f);
            if (m.HasProperty("_Cull")) m.SetFloat("_Cull", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = 3050;
            return m;
        }

        private static void SetAlpha(Material m, float a)
        {
            if (m == null) return;
            Color c = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : m.color;
            c.a = a;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            m.color = c;
        }
    }
}
