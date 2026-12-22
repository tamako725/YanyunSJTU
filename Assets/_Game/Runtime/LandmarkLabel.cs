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

            tm.text = landmarkTitle;
            tm.characterSize = characterSize;
            tm.fontSize = 36;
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
        }

        private static Font GetOrCreateOsFont()
        {
            if (_sharedOsFont != null)
            {
                return _sharedOsFont;
            }

            _sharedOsFont = Font.CreateDynamicFontFromOSFont(
                new[] { "Microsoft YaHei", "SimHei", "PingFang SC", "Arial" }, 36);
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
