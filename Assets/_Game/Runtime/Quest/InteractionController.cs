using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace YanyunSJTU.Runtime
{
    /// <summary>
    /// Stage 4：玩家交互探测与触发器（靠近 POIAnchor 自动提示按 E 交互，也支持代码直接调用 ForceInteract 供自动化测试）。
    /// </summary>
    public class InteractionController : MonoBehaviour
    {
        private readonly List<POIAnchor> nearbyAnchors = new List<POIAnchor>(8);
        private readonly HashSet<string> consumedOneShotPois = new HashSet<string>();

        public POIAnchor NearestAnchor { get; private set; }

        private void OnTriggerEnter(Collider other)
        {
            if (other.TryGetComponent(out POIAnchor anchor) && !nearbyAnchors.Contains(anchor))
            {
                nearbyAnchors.Add(anchor);
            }
        }

        private void OnTriggerExit(Collider other)
        {
            if (other.TryGetComponent(out POIAnchor anchor))
            {
                nearbyAnchors.Remove(anchor);
            }
        }

        private void Update()
        {
            if (NarrativeDirector.Instance != null && NarrativeDirector.Instance.IsModalBlockingInput)
            {
                NearestAnchor = null;
                return;
            }
            // Trigger callbacks can be missed when an anchor has child colliders or its
            // trigger setup is incomplete. Reconcile the candidate list from the live scene
            // so nearby POIs remain interactable with E even without OnTriggerEnter.
            nearbyAnchors.Clear();
            POIAnchor[] sceneAnchors = FindObjectsOfType<POIAnchor>();
            for (int i = 0; i < sceneAnchors.Length; i++)
            {
                if (sceneAnchors[i] != null)
                {
                    nearbyAnchors.Add(sceneAnchors[i]);
                }
            }
            NearestAnchor = FindClosestValidAnchor();
            if (NearestAnchor != null && Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame)
            {
                ForceInteract(NearestAnchor);
            }
        }

        public bool ForceInteract(POIAnchor anchor)
        {
            if (anchor == null) return false;

            EventBus.Publish(new POIInteractedEvent
            {
                PoiId = anchor.AnchorId,
                DisplayName = anchor.DisplayName,
                Type = anchor.Type
            });

            if (anchor.Type == POIType.Collectible || anchor.Type == POIType.Oddity)
            {
                consumedOneShotPois.Add(anchor.AnchorId);
                nearbyAnchors.Remove(anchor);
                // 拾取后隐藏锚点上的发光视觉指示物（保留节点供统计）
                for (int i = 0; i < anchor.transform.childCount; i++)
                {
                    anchor.transform.GetChild(i).gameObject.SetActive(false);
                }
            }
            return true;
        }

        public bool ForceInteractById(string poiId)
        {
            POIAnchor[] all = FindObjectsByType<POIAnchor>(FindObjectsSortMode.None);
            foreach (POIAnchor a in all)
            {
                if (a.AnchorId == poiId)
                {
                    return ForceInteract(a);
                }
            }
            return false;
        }

        private POIAnchor FindClosestValidAnchor()
        {
            POIAnchor best = null;
            float bestSqr = float.MaxValue;
            Vector3 myPos = transform.position;

            for (int i = nearbyAnchors.Count - 1; i >= 0; i--)
            {
                POIAnchor a = nearbyAnchors[i];
                if (a == null || !a.gameObject.activeInHierarchy || consumedOneShotPois.Contains(a.AnchorId))
                {
                    nearbyAnchors.RemoveAt(i);
                    continue;
                }
                float sqr = (a.transform.position - myPos).sqrMagnitude;
                if (sqr < bestSqr)
                {
                    bestSqr = sqr;
                    best = a;
                }
            }
            return best;
        }

        private void LateUpdate()
        {
            if (UIManager.Instance == null) return;
            if (NearestAnchor != null)
            {
                UIManager.Instance.SetInteractPrompt($"[E] 交互：{NearestAnchor.DisplayName}");
            }
            else
            {
                UIManager.Instance.SetInteractPrompt(string.Empty);
            }
        }
    }
}
