using UnityEditor;
using UnityEngine;

namespace YanyunSJTU.Editor
{
    /// <summary>
    /// v5.0 CG 级高精二次元骨骼角色装配器：
    /// 加载 CC0 VRoid 完整人体骨骼模型（AvatarSample_A/B/C.glb），
    /// 自动升级全部材质至 YanyunSJTU/URP_AnimeWuxiaLit（保留 2K 二次元五官/眼眸/发丝贴图，
    /// 正确开启发丝/睫毛 AlphaClip，并为服饰赋予宋韵武侠青衫/翠袖/玄甲色调），彻底告别“火柴小人”！
    /// </summary>
    public static class AnimeCharacterRigHelper
    {
        public const string MaleAvatarPath = "Assets/_Game/Art/Characters/AvatarSample_C.glb";
        public const string FemaleAvatarAPath = "Assets/_Game/Art/Characters/AvatarSample_A.glb";
        public const string FemaleAvatarBPath = "Assets/_Game/Art/Characters/AvatarSample_B.glb";

        public struct RigBones
        {
            public GameObject Root;
            public Renderer MainRenderer;
            public Transform Spine;
            public Transform UpperChest;
            public Transform LeftArm;
            public Transform RightArm;
            public Transform RightHand;
            public Transform LeftLeg;
            public Transform RightLeg;
        }

        public static RigBones SpawnAnimeAvatar(
            string glbAssetPath,
            Transform parent,
            string instanceName,
            Color clothTint,
            float uniformScale = 1.05f,
            bool relaxArmsForNpc = false)
        {
            RigBones result = default;
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(glbAssetPath);
            if (prefab == null)
            {
                Debug.LogWarning($"[AnimeCharacterRigHelper] 未找到高精角色资产：{glbAssetPath}");
                return result;
            }

            GameObject inst = Object.Instantiate(prefab, parent, false);
            inst.name = instanceName;
            inst.transform.localPosition = Vector3.zero;
            // glTFast 将 VRM 0.x 的 +Z 镜像转为 Unity -Z，因此必须绕 Y 轴旋转 180° 使角色正面朝向 +Z 前方！
            inst.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            inst.transform.localScale = Vector3.one * uniformScale;

            // 移除任何可能自带的 Collider，保证 0 MeshCollider
            foreach (Collider col in inst.GetComponentsInChildren<Collider>(true))
            {
                Object.DestroyImmediate(col);
            }

            Shader animeShader = Shader.Find("YanyunSJTU/URP_AnimeWuxiaLit");
            Shader fallbackUrp = Shader.Find("Universal Render Pipeline/Lit");
            Shader targetShader = animeShader != null ? animeShader : fallbackUrp;

            Renderer firstBodyRenderer = null;
            Renderer[] renderers = inst.GetComponentsInChildren<Renderer>(true);
            foreach (Renderer r in renderers)
            {
                r.gameObject.layer = 0;
                if (firstBodyRenderer == null || r.name.Contains("Body"))
                {
                    firstBodyRenderer = r;
                }

                Material[] srcMats = r.sharedMaterials;
                Material[] upgraded = new Material[srcMats.Length];
                for (int i = 0; i < srcMats.Length; i++)
                {
                    Material src = srcMats[i];
                    if (src == null)
                    {
                        upgraded[i] = null;
                        continue;
                    }

                    Texture mainTex = src.HasProperty("_BaseMap") ? src.GetTexture("_BaseMap") :
                                      (src.HasProperty("baseColorTexture") ? src.GetTexture("baseColorTexture") : src.mainTexture);
                    Texture bumpTex = src.HasProperty("_BumpMap") ? src.GetTexture("_BumpMap") :
                                      (src.HasProperty("normalTexture") ? src.GetTexture("normalTexture") : null);

                    Material m = new Material(targetShader) { name = $"{src.name}_WuxiaCG" };
                    if (mainTex != null)
                    {
                        mainTex.anisoLevel = 16;
                        mainTex.filterMode = FilterMode.Trilinear;
                        m.SetTexture("_BaseMap", mainTex);
                    }
                    if (bumpTex != null)
                    {
                        bumpTex.anisoLevel = 16;
                        m.SetTexture("_BumpMap", bumpTex);
                    }

                    string n = src.name;
                    bool isCutout = n.Contains("Hair") || n.Contains("HAIR") || n.Contains("Eyelash")
                                 || n.Contains("Eyeline") || n.Contains("Brow") || n.Contains("Mouth")
                                 || n.Contains("EyeExtra");
                    bool isCloth = n.Contains("CLOTH") || n.Contains("Tops") || n.Contains("Bottoms") || n.Contains("Shoes");
                    bool isSkinOrFace = n.Contains("SKIN") || n.Contains("FACE") || n.Contains("EYE");

                    Color baseCol = Color.white;
                    if (isCloth)
                    {
                        // 轻柔叠加宋韵服饰色调（0.34），完整保留 VRoid 2K 原生高清纹理细节与衣褶层次
                        baseCol = Color.Lerp(Color.white, clothTint, 0.34f);
                        baseCol.a = 1f;
                    }

                    m.SetColor("_BaseColor", baseCol);
                    if (m.HasProperty("_Cutoff")) m.SetFloat("_Cutoff", isCutout ? 0.36f : 0f);
                    if (m.HasProperty("_Smoothness"))
                    {
                        m.SetFloat("_Smoothness", n.Contains("HAIR") ? 0.68f : (isSkinOrFace ? 0.24f : 0.45f));
                    }
                    if (m.HasProperty("_RimStrength"))
                    {
                        m.SetFloat("_RimStrength", isSkinOrFace ? 0.42f : 0.72f);
                    }
                    if (m.HasProperty("_BumpScale"))
                    {
                        m.SetFloat("_BumpScale", bumpTex != null ? 0.90f : 0f);
                    }
                    if (m.HasProperty("_OutlineWidth"))
                    {
                        // 五官/睫毛不描边，头发和服饰使用细腻 0.0020m 二次元轮廓描边
                        m.SetFloat("_OutlineWidth", (isSkinOrFace || n.Contains("Eyelash") || n.Contains("Eyeline") || n.Contains("Brow")) ? 0.0005f : 0.0022f);
                    }

                    upgraded[i] = m;
                }
                r.sharedMaterials = upgraded;
            }

            result.Root = inst;
            result.MainRenderer = firstBodyRenderer;
            result.Spine = FindDeepChild(inst.transform, "J_Bip_C_Spine");
            result.UpperChest = FindDeepChild(inst.transform, "J_Bip_C_UpperChest") ?? FindDeepChild(inst.transform, "J_Bip_C_Chest");
            result.LeftArm = FindDeepChild(inst.transform, "J_Bip_L_UpperArm");
            result.RightArm = FindDeepChild(inst.transform, "J_Bip_R_UpperArm");
            result.RightHand = FindDeepChild(inst.transform, "J_Bip_R_Hand");
            result.LeftLeg = FindDeepChild(inst.transform, "J_Bip_L_UpperLeg");
            result.RightLeg = FindDeepChild(inst.transform, "J_Bip_R_UpperLeg");

            if (relaxArmsForNpc)
            {
                // VRoid glTF 坐标系：左臂 Z 为负值向下垂，右臂 Z 为正值向下垂！（之前正负号反了导致全员高举双手）
                if (result.LeftArm != null) result.LeftArm.localRotation *= Quaternion.Euler(4f, 0f, -68f);
                if (result.RightArm != null) result.RightArm.localRotation *= Quaternion.Euler(4f, 0f, 68f);
                Transform lElbow = FindDeepChild(inst.transform, "J_Bip_L_LowerArm");
                Transform rElbow = FindDeepChild(inst.transform, "J_Bip_R_LowerArm");
                if (lElbow != null) lElbow.localRotation *= Quaternion.Euler(0f, -12f, 0f);
                if (rElbow != null) rElbow.localRotation *= Quaternion.Euler(0f, 12f, 0f);
            }

            return result;
        }

        public static Transform FindDeepChild(Transform root, string exactName)
        {
            if (root == null) return null;
            if (root.name == exactName) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                Transform found = FindDeepChild(root.GetChild(i), exactName);
                if (found != null) return found;
            }
            return null;
        }
    }
}
