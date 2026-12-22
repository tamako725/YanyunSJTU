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
            isShowing = dist <= triggerRadius;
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

        private void OnGUI()
        {
            if (!isShowing || Camera.main == null) return;
            if (NarrativeDirector.Instance != null && NarrativeDirector.Instance.IsModalBlockingInput) return;

            if (bubbleStyle == null)
            {
                bubbleStyle = new GUIStyle(GUI.skin.box)
                {
                    wordWrap = true,
                    richText = true,
                    alignment = TextAnchor.MiddleCenter,
                    fontSize = 13,
                    padding = new RectOffset(10, 10, 6, 6)
                };
            }

            Vector3 worldPos = transform.position + Vector3.up * 2.25f;
            Vector3 screenPos = Camera.main.WorldToScreenPoint(worldPos);
            if (screenPos.z <= 0f) return;

            float w = 310f;
            float h = canTalk ? 76f : 58f;
            float x = screenPos.x - w * 0.5f;
            float y = Screen.height - screenPos.y - h;
            string prompt = canTalk ? $"\n<color=#FFD966>[E] 与 {npcName} 深入交谈</color>" : "";
            GUI.Box(new Rect(x, y, w, h), $"<b>{npcName}</b>\n{bubbleLine}{prompt}", bubbleStyle);
        }
    }
}
