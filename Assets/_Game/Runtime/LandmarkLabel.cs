using UnityEngine;

namespace YanyunSJTU.Runtime
{
    /// <summary>
    /// 轻量级地标牌匾组件：在 Scene 视图与 Game 视图清晰显示中文地标名称，
    /// 运行时/编辑态动态加载系统字体并标记 DontSave，避免场景保存序列化告警。
    /// </summary>
    [ExecuteAlways]
    public sealed class LandmarkLabel : MonoBehaviour
    {
        [SerializeField] private string landmarkTitle = "地标";
        [SerializeField] private Color textColor = Color.white;
        [SerializeField] private float characterSize = 0.6f;
        [SerializeField] private bool showSceneBadge = true;
        [SerializeField] private Vector3 badgeOffset = new Vector3(0f, 3.5f, 0f);

        private static Font _sharedOsFont;

        public void Configure(string title, Color color, float charSize, bool sceneBadge = true)
        {
            landmarkTitle = title;
            textColor = color;
            characterSize = charSize;
            showSceneBadge = sceneBadge;
            ApplyToTextMesh();
        }

        private void OnEnable()
        {
            ApplyToTextMesh();
        }

        private void ApplyToTextMesh()
        {
            TextMesh tm = GetComponent<TextMesh>();
            if (tm == null)
            {
                tm = gameObject.AddComponent<TextMesh>();
            }

            // 96px 超高清字形光栅化（比旧版 36px 锐利 2.7 倍，彻底告别远景糊字），同时略放大世界物理字号更显眼
            const int hiResFontSize = 96;
            float hiResCharSize = Mathf.Max(characterSize, 0.56f) * (44f / hiResFontSize);

            tm.text = landmarkTitle;
            tm.characterSize = hiResCharSize;
            tm.fontSize = hiResFontSize;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.color = textColor;
            tm.fontStyle = FontStyle.Bold;

            Font font = GetOrCreateOsFont();
            if (font != null)
            {
                tm.font = font;
                MeshRenderer mr = GetComponent<MeshRenderer>();
                if (mr != null && font.material != null)
                {
                    mr.sharedMaterial = font.material;
                }
            }

            // 仅在运行时创建深黑色立体投影字（EditMode 下不在持久化场景物体下挂 DontSave 子物体，避免保存场景报错！）
            if (!Application.isPlaying)
            {
                Transform stale = transform.Find("__LabelShadow");
                if (stale != null) DestroyImmediate(stale.gameObject);
                return;
            }

            Transform shadowTf = transform.Find("__LabelShadow");
            GameObject shadowGo = shadowTf != null ? shadowTf.gameObject : new GameObject("__LabelShadow");
            if (shadowTf == null)
            {
                shadowGo.transform.SetParent(transform, false);
            }
            shadowGo.transform.localPosition = new Vector3(0.08f, -0.08f, 0.08f);
            shadowGo.transform.localRotation = Quaternion.identity;
            shadowGo.transform.localScale = Vector3.one;

            TextMesh stm = shadowGo.GetComponent<TextMesh>();
            if (stm == null) stm = shadowGo.AddComponent<TextMesh>();
            stm.text = landmarkTitle;
            stm.characterSize = hiResCharSize;
            stm.fontSize = hiResFontSize;
            stm.anchor = TextAnchor.MiddleCenter;
            stm.alignment = TextAlignment.Center;
            stm.color = new Color(0.03f, 0.04f, 0.06f, 0.94f);
            stm.fontStyle = FontStyle.Bold;
            if (font != null)
            {
                stm.font = font;
                MeshRenderer smr = shadowGo.GetComponent<MeshRenderer>();
                if (smr != null && font.material != null)
                {
                    smr.sharedMaterial = font.material;
                }
            }
        }

        private static Font GetOrCreateOsFont()
        {
            if (_sharedOsFont != null)
            {
                return _sharedOsFont;
            }

            _sharedOsFont = Font.CreateDynamicFontFromOSFont(
                new[] { "Microsoft YaHei", "Microsoft YaHei UI", "SimHei", "PingFang SC", "Arial" }, 96);
            if (_sharedOsFont != null)
            {
                _sharedOsFont.hideFlags = HideFlags.DontSave;
                if (_sharedOsFont.material != null)
                {
                    _sharedOsFont.material.hideFlags = HideFlags.DontSave;
                }
            }
            return _sharedOsFont;
        }

#if UNITY_EDITOR
        private void OnDrawGizmos()
        {
            if (!showSceneBadge || string.IsNullOrEmpty(landmarkTitle))
            {
                return;
            }

            GUIStyle style = new GUIStyle(UnityEditor.EditorStyles.boldLabel)
            {
                fontSize = 13,
                alignment = TextAnchor.MiddleCenter
            };
            style.normal.textColor = textColor;
            UnityEditor.Handles.Label(transform.position + badgeOffset, $"【{landmarkTitle}】", style);
        }
#endif
    }
}
