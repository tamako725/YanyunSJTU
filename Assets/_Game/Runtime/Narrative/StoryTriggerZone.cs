using UnityEngine;

namespace YanyunSJTU.Runtime
{
    /// <summary>
    /// 场景探索剧情触发器：玩家走入可探索建筑室内或关键地标时，自动触发电影字幕或过场动画。
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public class StoryTriggerZone : MonoBehaviour
    {
        [SerializeField] private string triggerId;
        [SerializeField] private string speaker = "青衫侠客";
        [SerializeField] private string subtitleLine;
        [SerializeField] private bool playBaoLibCutscene;

        private bool triggered;

        public void Configure(string id, string speakerName, string line, bool baoLibCg = false)
        {
            triggerId = id;
            speaker = speakerName;
            subtitleLine = line;
            playBaoLibCutscene = baoLibCg;
        }

        private void OnTriggerEnter(Collider other)
        {
            if (triggered || !other.CompareTag("Player")) return;
            triggered = true;

            if (NarrativeDirector.Instance == null) return;
            if (playBaoLibCutscene)
            {
                NarrativeDirector.Instance.PlayBaoLibSecretCutscene();
            }
            else if (!string.IsNullOrEmpty(subtitleLine))
            {
                NarrativeDirector.Instance.ShowSubtitle(speaker, subtitleLine, 4.8f);
            }
        }
    }
}
