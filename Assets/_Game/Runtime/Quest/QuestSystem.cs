using System;
using System.Collections.Generic;
using UnityEngine;

namespace YanyunSJTU.Runtime
{
    [Serializable]
    public class QuestDefinition
    {
        public string id;
        public string category; // Main / Lore / Encounter
        public string title;
        public string objective;
        public string requiredItem;
        public string rewardNote;
    }

    [Serializable]
    public class QuestConfigRoot
    {
        public List<QuestDefinition> quests = new List<QuestDefinition>();
    }

    /// <summary>
    /// Stage 4 核心：数据驱动任务状态机（读取 Resources/QuestConfig.json）。
    /// 完整驱动《思源无声》四幕残章、两条万事知、奇遇《墨羽霸王》、8 枚蹊跷收集、主馆天台破封与敲钟通关闭环。
    /// </summary>
    public class QuestSystem : MonoBehaviour
    {
        public static QuestSystem Instance { get; private set; }

        [SerializeField] private string configResourceName = "QuestConfig";
        public string LastPopupMessage => lastPopupMessage;
        public float PopupTimer => popupTimer;
        public int InventoryCount => inventory.Count;
        public bool TryGetActiveQuest(out QuestDefinition def)
        {
            if (HasDynamicQuestActive)
            {
                var cur = dynamicChain[dynamicStepIndex];
                def = new QuestDefinition
                {
                    id = cur.PoiId,
                    category = "Main",
                    title = $"{dynamicChainTitle} ({dynamicStepIndex + 1}/{dynamicChain.Count})",
                    objective = $"[{cur.ActTitle}] {cur.Objective}"
                };
                return true;
            }
            return questDefs.TryGetValue(activeMainQuestId, out def);
        }

        // Dynamic Agent-authored playable quest chain (wired directly into HUD, compass, 3D waypoint & [E] triggers!)
        public class DynamicQuestStepRuntime
        {
            public string PoiId;
            public string ActTitle;
            public string StepTitle;
            public string Objective;
            public string Landmark;
            public Vector3 WorldPos;
            public string DialogueSpeaker;
            public string DialogueLine;
            public string LoreId;
            public GameObject TriggerGo;
        }

        private string dynamicChainTitle = "";
        private readonly List<DynamicQuestStepRuntime> dynamicChain = new List<DynamicQuestStepRuntime>();
        private int dynamicStepIndex = -1;

        public bool HasDynamicQuestActive => dynamicStepIndex >= 0 && dynamicStepIndex < dynamicChain.Count;

        public bool TryGetDynamicTarget(out string displayName, out Vector3 worldPos)
        {
            if (HasDynamicQuestActive)
            {
                var st = dynamicChain[dynamicStepIndex];
                displayName = $"{st.StepTitle} · {st.Landmark}";
                worldPos = st.WorldPos;
                return true;
            }
            displayName = string.Empty;
            worldPos = Vector3.zero;
            return false;
        }

        public void ActivateDynamicQuestChain(string chainTitle, List<DynamicQuestStepRuntime> steps)
        {
            foreach (var old in dynamicChain)
            {
                if (old.TriggerGo != null) Destroy(old.TriggerGo);
            }
            dynamicChain.Clear();
            dynamicChainTitle = chainTitle ?? "《新章主线》";
            if (steps == null || steps.Count == 0)
            {
                dynamicStepIndex = -1;
                return;
            }
            dynamicChain.AddRange(steps);
            dynamicStepIndex = 0;
            UpdateDynamicStepTriggerVisibility();

            var first = dynamicChain[0];
            EventBus.Publish(new QuestUpdatedEvent { QuestId = first.PoiId, Title = dynamicChainTitle, Objective = first.Objective });
            ShowMessage($"【已接管主线】{dynamicChainTitle}（共 {dynamicChain.Count} 步）· 首步：{first.Objective}");
        }

        private void UpdateDynamicStepTriggerVisibility()
        {
            for (int i = 0; i < dynamicChain.Count; i++)
            {
                if (dynamicChain[i].TriggerGo != null)
                {
                    dynamicChain[i].TriggerGo.SetActive(i == dynamicStepIndex);
                }
            }
        }

        private readonly Dictionary<string, QuestDefinition> questDefs = new Dictionary<string, QuestDefinition>();
        private readonly HashSet<string> completedQuests = new HashSet<string>();
        private readonly HashSet<string> inventory = new HashSet<string>();
        private readonly HashSet<string> collectedOddities = new HashSet<string>();

        private string activeMainQuestId = "Q_Main_01";
        private string lastPopupMessage = "【序幕：雾锁南洋】前往思源门中轴线点亮界碑，或探索周边残铭。";
        private float popupTimer = 6f;

        public bool IsSealBroken { get; private set; }
        public bool IsBellRung { get; private set; }
        public bool IsBossDefeated { get; private set; }
        public int OddityCount => collectedOddities.Count;
        public int TotalOddities => 8;
        public string ActiveMainQuestId => activeMainQuestId;

        public bool HasItem(string itemId) => inventory.Contains(itemId);
        public bool IsQuestCompleted(string questId) => completedQuests.Contains(questId);

        private void Awake()
        {
            Instance = this;
            LoadQuestConfig();
        }

        private void OnEnable()
        {
            EventBus.Subscribe<POIInteractedEvent>(OnPoiInteracted);
        }

        private void OnDisable()
        {
            EventBus.Unsubscribe<POIInteractedEvent>(OnPoiInteracted);
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            if (popupTimer > 0f) popupTimer -= Time.deltaTime;
        }

        private void LoadQuestConfig()
        {
            questDefs.Clear();
            TextAsset jsonAsset = AssetManager.EnsureInstance().LoadSync<TextAsset>(configResourceName);
            if (jsonAsset != null && !string.IsNullOrEmpty(jsonAsset.text))
            {
                QuestConfigRoot root = JsonUtility.FromJson<QuestConfigRoot>(jsonAsset.text);
                if (root != null && root.quests != null)
                {
                    foreach (QuestDefinition q in root.quests)
                    {
                        if (!string.IsNullOrEmpty(q.id)) questDefs[q.id] = q;
                    }
                }
            }

            if (questDefs.Count == 0)
            {
                // 兜底默认配置，保证任何场景下不空指针
                questDefs["Q_Main_01"] = new QuestDefinition { id = "Q_Main_01", category = "Main", title = "序幕：雾锁南洋", objective = "点亮饮水思源界碑" };
                questDefs["Q_Main_02A"] = new QuestDefinition { id = "Q_Main_02A", category = "Main", title = "第一幕：湖心旧事", objective = "前往思源湖心岛取得《残卷一·湖畔手札》" };
                questDefs["Q_Main_02B"] = new QuestDefinition { id = "Q_Main_02B", category = "Main", title = "第二幕：飞檐寻真", objective = "攀登图书馆主馆二层东侧取得《残卷二·天元反证》" };
                questDefs["Q_Main_03"] = new QuestDefinition { id = "Q_Main_03", category = "Main", title = "第三幕：主馆问道", objective = "集齐两卷残卷解除天台封印，击败数理剑尊·微积散人" };
                questDefs["Q_Main_04"] = new QuestDefinition { id = "Q_Main_04", category = "Main", title = "尾声：钟鸣雾散", objective = "敲响思源古钟，见证雾散晴空" };
            }
        }

        public void NotifyBossDefeated()
        {
            if (IsBossDefeated) return;
            IsBossDefeated = true;
            CompleteQuest("Q_Main_03");
            RefreshActiveMainQuest();
            ShowMessage("【数理剑尊·微积散人】执念已解！请敲响顶楼「思源古钟」迎来雾散晴空。");
        }

        /// <summary>
        /// 开放世界防软锁核心：始终动态指向“尚未完成的第一个主线节点”，
        /// 无论玩家提前以任意顺序捡起残卷、道具或先击败 Boss，都不会导致任务链停滞！
        /// </summary>
        private void RefreshActiveMainQuest()
        {
            if (!IsQuestCompleted("Q_Main_01")) activeMainQuestId = "Q_Main_01";
            else if (!IsQuestCompleted("Q_Main_02A")) activeMainQuestId = "Q_Main_02A";
            else if (!IsQuestCompleted("Q_Main_02B")) activeMainQuestId = "Q_Main_02B";
            else if (!IsQuestCompleted("Q_Main_03")) activeMainQuestId = "Q_Main_03";
            else activeMainQuestId = "Q_Main_04";
        }

        private void OnPoiInteracted(POIInteractedEvent evt)
        {
            // 优先响应 Agent 动态注入的主线/残章可玩节点，按 [E] 自动一步步推进并切换罗盘指引！
            if (HasDynamicQuestActive && evt.PoiId == dynamicChain[dynamicStepIndex].PoiId)
            {
                var cur = dynamicChain[dynamicStepIndex];
                if (NarrativeDirector.Instance != null)
                {
                    if (!string.IsNullOrEmpty(cur.LoreId))
                    {
                        NarrativeDirector.Instance.OpenLoreScroll(cur.LoreId);
                    }
                    else if (!string.IsNullOrEmpty(cur.DialogueLine))
                    {
                        NarrativeDirector.Instance.ShowSubtitle(
                            string.IsNullOrEmpty(cur.DialogueSpeaker) ? cur.StepTitle : cur.DialogueSpeaker,
                            cur.DialogueLine, 5.2f);
                    }
                }
                dynamicStepIndex++;
                UpdateDynamicStepTriggerVisibility();
                if (HasDynamicQuestActive)
                {
                    var next = dynamicChain[dynamicStepIndex];
                    EventBus.Publish(new QuestUpdatedEvent { QuestId = next.PoiId, Title = dynamicChainTitle, Objective = next.Objective });
                    ShowMessage($"完成「{cur.StepTitle}」！下一步 ({dynamicStepIndex + 1}/{dynamicChain.Count})：{next.Objective}");
                }
                else
                {
                    EventBus.Publish(new QuestUpdatedEvent { QuestId = "DynamicDone", Title = dynamicChainTitle, Objective = "全部章节已通关！" });
                    ShowMessage($"🎉 恭喜通关 {dynamicChainTitle} 全部 {dynamicChain.Count} 步！");
                }
                return;
            }

            if (evt.Type == POIType.Oddity)
            {
                if (collectedOddities.Add(evt.PoiId))
                {
                    EventBus.Publish(new OddityCollectedEvent
                    {
                        OddityId = evt.PoiId,
                        CollectedCount = collectedOddities.Count,
                        TotalCount = TotalOddities
                    });
                    ShowMessage($"拾取蹊跷 [{evt.DisplayName}]（{collectedOddities.Count}/{TotalOddities}）");
                }
                return;
            }

            switch (evt.PoiId)
            {
                case "Boundary_Nanyang":
                    CompleteQuest("Q_Main_01");
                    RefreshActiveMainQuest();
                    ShowMessage(IsQuestCompleted("Q_Main_02A")
                        ? "已点亮【界碑·饮水思源】！系统已自动同步你提前收集的残卷进度。"
                        : "已点亮【界碑·饮水思源】！存档点已更新，可前往思源湖探寻残卷一。");
                    break;

                case "Stele_Course":
                    GrantItem("Rubbing_CourseStele", "碎碑拓片");
                    CompleteQuest("Q_Lore_CourseStele");
                    ShowMessage("万事知【选课碑残铭】达成：碑文记载历届学子抢课挤塌石碑的旧事。");
                    break;

                case "FoodBox_Cake":
                    GrantItem("Cake_Osmanthus", "半块桂花糕");
                    EventBus.Publish(new EnemyCommandEvent { EnemyTag = "BlackSwan", Command = "FeedSwan" });
                    CompleteQuest("Q_Encounter_BlackSwan");
                    ShowMessage("拾取【半块桂花糕】！已飘香安抚思源湖畔「墨羽霸王·黑天鹅」进入和平态。");
                    break;

                case "Scroll_01_Lake":
                    GrantItem("Scroll_01_Lake", "残卷一·湖畔手札");
                    CompleteQuest("Q_Main_02A");
                    RefreshActiveMainQuest();
                    ShowMessage("获得【残卷一·湖畔手札】：记载顾清源与师尊关于“纸上微分 vs 江堤实土”的争执。");
                    CheckAndBreakSeal();
                    break;

                case "Jade_Morning8":
                    GrantItem("Jade_Morning8", "早八玉简");
                    ShowMessage("获得【早八玉简】：刻有傀儡停机口令，可用于主图一层控制石碑。");
                    break;

                case "Stele_PuppetCtrl":
                    if (HasItem("Jade_Morning8"))
                    {
                        EventBus.Publish(new EnemyCommandEvent { EnemyTag = "Puppet", Command = "SleepPuppets" });
                        CompleteQuest("Q_Lore_Morning8Puppet");
                        ShowMessage("输入【早八玉简】口令！图书馆巡逻傀儡进入 30s 休眠，万事知《早八傀儡志》达成。");
                    }
                    else
                    {
                        ShowMessage("石碑需要【早八玉简】口令（可在思源湖心岛拾取），或直接轻功翻檐绕行！");
                    }
                    break;

                case "Scroll_02_Eaves":
                    GrantItem("Scroll_02_Eaves", "残卷二·天元反证");
                    CompleteQuest("Q_Main_02B");
                    RefreshActiveMainQuest();
                    ShowMessage("获得【残卷二·天元反证】：顾清源亲笔信——已平安南下治水，望师尊推窗见晴！");
                    CheckAndBreakSeal();
                    break;

                case "Seal_Rooftop":
                    if (!CheckAndBreakSeal())
                    {
                        ShowMessage("主馆天台封印紧闭：需集齐【残卷一】与【残卷二】方可破除！");
                    }
                    break;

                case "Scroll_BaoLib_Secret":
                    GrantItem("Scroll_BaoLib_Secret", "包图秘藏·建校星图");
                    ShowMessage("发现室内秘藏【包图秘藏·建校星图】！已自动收录进《南洋奇闻图鉴》[L]。");
                    break;

                case "Scroll_DongZhong_Note":
                    GrantItem("Scroll_DongZhong_Note", "东中院·高数秘籍");
                    ShowMessage("发现室内秘藏【东中院·高数秘籍】！领悟破招要诀，已收录进图鉴 [L]。");
                    break;

                case "Scroll_JingJingTang_Playbill":
                    GrantItem("Scroll_JingJingTang_Playbill", "菁菁堂·百年戏单");
                    ShowMessage("发现室内秘藏【菁菁堂·百年戏单】！已收录进《南洋奇闻图鉴》[L]。");
                    break;

                case "Bell_Siyuan":
                    if (!IsBellRung)
                    {
                        IsBellRung = true;
                        CompleteQuest("Q_Main_04");
                        RefreshActiveMainQuest();
                        EventBus.Publish(new BellRungEvent { TransitionDuration = 3.0f });
                        ShowMessage("【钟鸣雾散】思源古钟长鸣，3 秒内雾散晴空！《燕云交大》探索闭环达成！");
                    }
                    break;
            }
        }

        private void GrantItem(string itemId, string displayName)
        {
            if (inventory.Add(itemId))
            {
                EventBus.Publish(new ItemCollectedEvent { ItemId = itemId, DisplayName = displayName });
            }
        }

        private void CompleteQuest(string questId)
        {
            if (!completedQuests.Add(questId)) return;
            questDefs.TryGetValue(questId, out QuestDefinition def);
            EventBus.Publish(new QuestUpdatedEvent
            {
                QuestId = questId,
                Title = def != null ? def.title : questId,
                Objective = def != null ? def.objective : string.Empty,
                IsCompleted = true
            });
        }

        private bool CheckAndBreakSeal()
        {
            if (IsSealBroken) return true;
            if (HasItem("Scroll_01_Lake") && HasItem("Scroll_02_Eaves"))
            {
                IsSealBroken = true;
                GameObject barrier = GameObject.Find("Seal_Rooftop_Barrier");
                if (barrier != null) barrier.SetActive(false);

                EventBus.Publish(new SealBrokenEvent { SealId = "Seal_Rooftop" });
                EventBus.Publish(new EnemyCommandEvent { EnemyTag = "BossMicroCalc", Command = "StartBoss" });
                ShowMessage("两卷残卷共鸣！图书馆主馆天台封印已破碎，可直上顶楼决战微积散人！");
                return true;
            }
            return false;
        }

        private void ShowMessage(string msg)
        {
            lastPopupMessage = msg;
            popupTimer = 5.5f;
            Debug.Log($"[QuestSystem] {msg}");
        }

        public void ShowExternalToast(string msg)
        {
            ShowMessage(msg);
        }

        public void ExportSaveState(GameSaveData data)
        {
            if (data == null) return;
            data.activeMainQuestId = activeMainQuestId;
            data.isSealBroken = IsSealBroken;
            data.isBossDefeated = IsBossDefeated;
            data.isBellRung = IsBellRung;
            data.completedQuests = new List<string>(completedQuests);
            data.inventoryItems = new List<string>(inventory);
            data.collectedOddities = new List<string>(collectedOddities);
        }

        public void ImportSaveState(GameSaveData data)
        {
            if (data == null) return;
            completedQuests.Clear();
            if (data.completedQuests != null)
            {
                foreach (string q in data.completedQuests) completedQuests.Add(q);
            }
            inventory.Clear();
            if (data.inventoryItems != null)
            {
                foreach (string item in data.inventoryItems) inventory.Add(item);
            }
            collectedOddities.Clear();
            if (data.collectedOddities != null)
            {
                foreach (string odd in data.collectedOddities) collectedOddities.Add(odd);
            }

            IsSealBroken = data.isSealBroken;
            IsBossDefeated = data.isBossDefeated;
            IsBellRung = data.isBellRung;
            if (!string.IsNullOrEmpty(data.activeMainQuestId))
            {
                activeMainQuestId = data.activeMainQuestId;
            }
            else
            {
                RefreshActiveMainQuest();
            }

            if (IsSealBroken)
            {
                GameObject barrier = GameObject.Find("Seal_Rooftop_Barrier");
                if (barrier != null) barrier.SetActive(false);
            }
        }
    }
}
