using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using YanyunSJTU.Runtime;

namespace YanyunSJTU.Tests.PlayMode.Forge
{
    /// <summary>
    /// PlayMode Regression Suite generated/maintained by YanyunForge QA Agent.
    /// Ensures zero MeshColliders, zero residual Fault objects, and grounded NPCs in SampleScene.
    /// </summary>
    public class ForgeAutoQaTests
    {
        [UnityTest]
        public IEnumerator Scene_HasZeroMeshColliders_AndZeroResidualFaults()
        {
            SceneManager.LoadScene("SampleScene", LoadSceneMode.Single);
            yield return null;
            yield return null;

            MeshCollider[] meshColliders = Object.FindObjectsByType<MeshCollider>(FindObjectsSortMode.None);
            Assert.AreEqual(0, meshColliders.Length, "Scene must contain 0 MeshColliders.");

            GameObject[] all = Object.FindObjectsByType<GameObject>(FindObjectsSortMode.None);
            int faultCount = 0;
            foreach (GameObject go in all)
            {
                if (go.name.StartsWith("ForgeFault_")) faultCount++;
            }
            Assert.AreEqual(0, faultCount, "Scene must not contain residual ForgeFault_ objects.");
        }

        [UnityTest]
        public IEnumerator AllNpcs_AreGrounded_WithinTolerance()
        {
            SceneManager.LoadScene("SampleScene", LoadSceneMode.Single);
            yield return null;
            yield return null;

            NpcBubbleActor[] npcs = Object.FindObjectsByType<NpcBubbleActor>(FindObjectsSortMode.None);
            Assert.Greater(npcs.Length, 0, "Expected at least 1 NPC in SampleScene.");

            int mask = LayerMask.GetMask("Ground", "Roof", "Default");
            foreach (NpcBubbleActor npc in npcs)
            {
                Vector3 origin = npc.transform.position + Vector3.up * 1.0f;
                if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit, 25f, mask, QueryTriggerInteraction.Ignore))
                {
                    float gap = npc.transform.position.y - hit.point.y;
                    Assert.LessOrEqual(gap, 0.75f, $"NPC '{npc.name}' is floating {gap:F2}m above ground.");
                }
            }
        }
    }
}
