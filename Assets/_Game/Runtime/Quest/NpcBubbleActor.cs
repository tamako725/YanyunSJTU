using UnityEngine;
using UnityEngine.InputSystem;

namespace YanyunSJTU.Runtime
{
    /// <summary>
    /// v3.0 升级：NPC 头顶气泡 + 近距离 [E] 分支剧情对话（联动 NarrativeDirector）+ 自动面向玩家。
    /// </summary>
    public class NpcBubbleActor : MonoBehaviour
    {
        [SerializeField] private string npcId;
        [SerializeField] private string npcName;
        [SerializeField] private string bubbleLine;
        [SerializeField] private float triggerRadius = 8.5f;
        [SerializeField] private float talkRadius = 4.2f;

        private Transform playerTransform;
        private bool isShowing;
        private bool canTalk;

        public string DisplayNameSafe => string.IsNullOrEmpty(npcName) ? gameObject.name : npcName;

        public void Configure(string id, string displayName, string line, float radius = 8.5f)
        {
            npcId = id;
            npcName = displayName;
            bubbleLine = line;
            triggerRadius = radius;
        }

        private void Update()
        {
            if (playerTransform == null)
            {
                PlayerHFSM p = FindFirstObjectByType<PlayerHFSM>();
                if (p != null) playerTransform = p.transform;
                return;
            }

            if (NarrativeDirector.Instance != null && NarrativeDirector.Instance.IsModalBlockingInput)
            {
                isShowing = false;
                canTalk = false;
                return;
            }

            Vector3 toPlayer = playerTransform.position - transform.position;
            float dist = toPlayer.magnitude;
            // 探索克制：默认靠近交谈距离 (4.5m) 才显现头顶气泡；若玩家开启了地图 NPC 显示则放宽到 triggerRadius
            float activeRadius = CampusMap2DController.ShowNpcsOnMap ? triggerRadius : Mathf.Min(triggerRadius, talkRadius + 0.6f);
            isShowing = dist <= activeRadius;
            canTalk = dist <= talkRadius;

            if (isShowing)
            {
                Vector3 flat = new Vector3(toPlayer.x, 0f, toPlayer.z);
                if (flat.sqrMagnitude > 0.05f)
                {
                    transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(flat), Time.deltaTime * 5f);
                }
            }

            if (canTalk && Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame)
            {
                if (NarrativeDirector.Instance != null)
                {
                    NarrativeDirector.Instance.StartNpcDialogue(npcId, npcName, bubbleLine);
                }
            }
        }

        private GUIStyle bubbleStyle;
        private Texture2D bubbleBgTex;
        private Texture2D bubbleBorderTex;

        private void OnGUI()
        {
            if (!isShowing || Camera.main == null) return;
            if (GameMenuController.ShouldHideDefaultHud) return;
            if (NarrativeDirector.Instance != null && NarrativeDirector.Instance.IsModalBlockingInput) return;

            if (bubbleStyle == null)
            {
                bubbleBgTex = new Texture2D(1, 1);
                bubbleBgTex.SetPixel(0, 0, new Color(0.05f, 0.07f, 0.11f, 0.90f));
                bubbleBgTex.Apply();
                bubbleBorderTex = new Texture2D(1, 1);
                bubbleBorderTex.SetPixel(0, 0, new Color(0.94f, 0.80f, 0.44f, 0.92f));
                bubbleBorderTex.Apply();

                bubbleStyle = new GUIStyle(GUI.skin.label)
                {
                    wordWrap = true,
                    richText = true,
                    alignment = TextAnchor.MiddleCenter,
                    fontSize = 19,
                    fontStyle = FontStyle.Bold,
                    padding = new RectOffset(14, 14, 8, 8)
                };
                bubbleStyle.normal.textColor = new Color(0.98f, 0.97f, 0.94f, 1f);
            }

            Vector3 worldPos = transform.position + Vector3.up * 2.35f;
            Vector3 screenPos = Camera.main.WorldToScreenPoint(worldPos);
            if (screenPos.z <= 0f) return;

            float w = 440f;
            float h = canTalk ? 112f : 82f;
            float x = screenPos.x - w * 0.5f;
            float y = Screen.height - screenPos.y - h;
            string prompt = canTalk ? $"\n<color=#FFE066>[E] 与 {npcName} 深入交谈</color>" : "";
            GUI.DrawTexture(new Rect(x - 2f, y - 2f, w + 4f, h + 4f), bubbleBorderTex);
            GUI.DrawTexture(new Rect(x, y, w, h), bubbleBgTex);
            GUI.Label(new Rect(x, y, w, h), $"<color=#F8D97C><b>{npcName}</b></color>\n{bubbleLine}{prompt}", bubbleStyle);
        }
    }
}
