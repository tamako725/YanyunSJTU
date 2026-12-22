using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace YanyunSJTU.Editor
{
    /// <summary>
    /// Stage 1 工具：自动向 ProjectSettings/TagManager.asset 写入项目所需的自定义 Layer。
    /// 菜单路径：YanyunTools/Stage1/1. Setup Layers
    /// </summary>
    public static class ProjectLayerSetup
    {
        public static readonly string[] RequiredLayers =
        {
            "Ground",
            "Roof",
            "Water",
            "Climbable",
            "Interactable",
            "Enemy"
        };

        private const int FirstUserLayerIndex = 8;
        private const int MaxLayerCount = 32;

        [MenuItem("YanyunTools/Stage1/1. Setup Layers", false, 10)]
        public static void SetupLayersMenu()
        {
            EnsureRequiredLayers(logSummary: true);
        }

        /// <summary>
        /// 确保所有必需 Layer 存在。内置 Layer（如 Water=4）会被复用，不会重复写入。
        /// </summary>
        public static bool EnsureRequiredLayers(bool logSummary = false)
        {
            Object[] assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset");
            if (assets == null || assets.Length == 0)
            {
                Debug.LogError("[ProjectLayerSetup] 无法加载 ProjectSettings/TagManager.asset。");
                return false;
            }

            SerializedObject tagManager = new SerializedObject(assets[0]);
            SerializedProperty layersProp = tagManager.FindProperty("layers");
            if (layersProp == null || !layersProp.isArray)
            {
                Debug.LogError("[ProjectLayerSetup] TagManager.asset 中未找到 layers 属性。");
                return false;
            }

            var addedLayers = new List<string>();
            var existingLayers = new List<string>();
            var failedLayers = new List<string>();
            bool modified = false;

            foreach (string layerName in RequiredLayers)
            {
                int existingIndex = FindLayerIndex(layersProp, layerName);
                if (existingIndex >= 0)
                {
                    existingLayers.Add($"{layerName} (Layer {existingIndex})");
                    continue;
                }

                int emptyIndex = FindFirstEmptyUserLayerIndex(layersProp);
                if (emptyIndex < 0)
                {
                    failedLayers.Add(layerName);
                    continue;
                }

                SerializedProperty slot = layersProp.GetArrayElementAtIndex(emptyIndex);
                slot.stringValue = layerName;
                modified = true;
                addedLayers.Add($"{layerName} (Layer {emptyIndex})");
            }

            if (modified)
            {
                tagManager.ApplyModifiedProperties();
                AssetDatabase.SaveAssets();
            }

            if (failedLayers.Count > 0)
            {
                Debug.LogError($"[ProjectLayerSetup] Layer 槽位不足，未能写入：{string.Join(", ", failedLayers)}");
                return false;
            }

            if (logSummary)
            {
                Debug.Log(
                    $"[ProjectLayerSetup] Layer 配置完成。\n" +
                    $"  新增 ({addedLayers.Count})：{(addedLayers.Count > 0 ? string.Join(", ", addedLayers) : "无")}\n" +
                    $"  已存在 ({existingLayers.Count})：{(existingLayers.Count > 0 ? string.Join(", ", existingLayers) : "无")}");
            }

            return true;
        }

        public static int GetLayerOrDefault(string layerName)
        {
            int layer = LayerMask.NameToLayer(layerName);
            if (layer < 0)
            {
                Debug.LogWarning($"[ProjectLayerSetup] 未找到 Layer '{layerName}'，已回退为 Default(0)。请先运行 YanyunTools/Stage1/1. Setup Layers。");
                return 0;
            }
            return layer;
        }

        private static int FindLayerIndex(SerializedProperty layersProp, string layerName)
        {
            int count = Mathf.Min(layersProp.arraySize, MaxLayerCount);
            for (int i = 0; i < count; i++)
            {
                SerializedProperty prop = layersProp.GetArrayElementAtIndex(i);
                if (prop != null && prop.stringValue == layerName)
                {
                    return i;
                }
            }
            return -1;
        }

        private static int FindFirstEmptyUserLayerIndex(SerializedProperty layersProp)
        {
            int count = Mathf.Min(layersProp.arraySize, MaxLayerCount);
            for (int i = FirstUserLayerIndex; i < count; i++)
            {
                SerializedProperty prop = layersProp.GetArrayElementAtIndex(i);
                if (prop != null && string.IsNullOrEmpty(prop.stringValue))
                {
                    return i;
                }
            }
            return -1;
        }
    }
}
