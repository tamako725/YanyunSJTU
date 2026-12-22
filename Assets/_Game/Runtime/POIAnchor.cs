using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace YanyunSJTU.Runtime
{
    public enum POIType
    {
        BoundaryStele,
        Interactable,
        Collectible,
        Seal,
        Bell,
        Oddity
    }

    public enum MapZone
    {
        ZoneA_NanyangPlaza,
        ZoneB_SiyuanLake,
        ZoneC_MainLibrary,
        ZoneD_StargazingRooftop
    }

    /// <summary>
    /// Stage 1 场景锚点组件：标记核心交互点与 8 枚「蹊跷」，
    /// 为后续任务系统（Stage 4）与自动化巡检机器人（Stage 6）提供统一坐标与元数据入口。
    /// </summary>
    [DisallowMultipleComponent]
    public class POIAnchor : MonoBehaviour
    {
        [Header("Identity")]
        [SerializeField] private string anchorId;
        [SerializeField] private string displayName;
        [SerializeField] private POIType poiType = POIType.Interactable;
        [SerializeField] private MapZone zone = MapZone.ZoneA_NanyangPlaza;

        [Header("Spatial & Navigation")]
        [SerializeField] private float interactionRadius = 2.0f;
        [SerializeField] private bool isAutoBotTarget = true;
        [SerializeField] private string description;

        [Header("Editor Visualization")]
        [SerializeField] private Color gizmoColor = Color.cyan;
        [SerializeField] private float beaconHeight = 2.4f;

        public string AnchorId => anchorId;
        public string DisplayName => displayName;
        public POIType Type => poiType;
        public MapZone Zone => zone;
        public float InteractionRadius => interactionRadius;
        public bool IsAutoBotTarget => isAutoBotTarget;
        public string Description => description;

        public void Configure(
            string id,
            string label,
            POIType type,
            MapZone mapZone,
            float radius,
            Color color,
            string note,
            bool autoBotTarget = true)
        {
            anchorId = id;
            displayName = label;
            poiType = type;
            zone = mapZone;
            interactionRadius = radius;
            gizmoColor = color;
            description = note;
            isAutoBotTarget = autoBotTarget;
        }

        private void OnDrawGizmos()
        {
            Vector3 pos = transform.position;
            Gizmos.color = gizmoColor;

            // 锚点核心球体
            Gizmos.DrawSphere(pos + Vector3.up * 0.35f, 0.35f);

            // 垂直信标线
            Vector3 top = pos + Vector3.up * beaconHeight;
            Gizmos.DrawLine(pos, top);
            Gizmos.DrawWireCube(top, Vector3.one * 0.35f);

            // 交互半径圈（半透明）
            Color wireColor = gizmoColor;
            wireColor.a = 0.45f;
            Gizmos.color = wireColor;
            Gizmos.DrawWireSphere(pos, interactionRadius);

#if UNITY_EDITOR
            DrawSceneLabel(top + Vector3.up * 0.4f);
#endif
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.white;
            Gizmos.DrawWireSphere(transform.position, interactionRadius);
        }

#if UNITY_EDITOR
        private void DrawSceneLabel(Vector3 labelPos)
        {
            Camera cam = SceneView.currentDrawingSceneView != null
                ? SceneView.currentDrawingSceneView.camera
                : null;
            if (cam != null && Vector3.Distance(cam.transform.position, labelPos) > 140f)
            {
                return;
            }

            GUIStyle style = new GUIStyle(EditorStyles.boldLabel)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 11
            };
            style.normal.textColor = gizmoColor;

            string text = string.IsNullOrEmpty(displayName)
                ? anchorId
                : $"{anchorId}\n({displayName})";

            Handles.Label(labelPos, text, style);
        }
#endif
    }
}
