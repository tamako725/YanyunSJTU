using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace YanyunSJTU.Runtime
{
    /// <summary>
    /// 仿《燕云十六声》宋韵沉浸式 UGUI HUD 控制器（v6.0 动静分离架构）：
    ///   - 静态底框/键位栏构建于 UIManager.StaticCanvas（零 Rebuild）
    ///   - 气血/体力条、顶部方向罗盘、右侧任务追踪构建于 UIManager.DynamicCanvas
    ///   - 通过 EventBus 订阅任务/蹊跷/道具事件按需刷新文本，杜绝每帧字符串 GC 与 OnGUI 开销
    /// </summary>
    public class YanyunHudController : MonoBehaviour
    {
        private PlayerHFSM player;
        private CombatActor playerCombat;
        private QuestSystem quests;
        private UIManager ui;
        private readonly Dictionary<string, POIAnchor> anchorLookup = new Dictionary<string, POIAnchor>(24);

        // Dynamic UGUI references
        private Image hpFillImg;
        private Image staminaFillImg;
        private Text vitalsLabel;
        private Text compassText;
        private Text questTitleText;
        private Text questObjectiveText;
        private Text questStatsText;

        private float lastHpRatio = -1f;
        private float lastStaminaRatio = -1f;
        private string lastStateLabel = string.Empty;
        private string lastCompassStr = string.Empty;
        private string lastToastShown = string.Empty;
        private bool questDirty = true;
        private float compassRefreshTimer;

        private void Start()
        {
            player = FindFirstObjectByType<PlayerHFSM>();
            if (player != null) playerCombat = player.GetComponent<CombatActor>();
            quests = QuestSystem.Instance != null ? QuestSystem.Instance : FindFirstObjectByType<QuestSystem>();
            ui = UIManager.EnsureInstance();

            POIAnchor[] found = FindObjectsByType<POIAnchor>(FindObjectsSortMode.None);
            foreach (POIAnchor a in found)
            {
                if (a != null && !string.IsNullOrEmpty(a.AnchorId))
                {
                    anchorLookup[a.AnchorId] = a;
                }
            }

            BuildStaticLayer();
            BuildDynamicLayer();
            RefreshQuestPanel();

            if (!Application.isBatchMode)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
        }

        private void OnEnable()
        {
            EventBus.Subscribe<QuestUpdatedEvent>(OnQuestChanged);
            EventBus.Subscribe<OddityCollectedEvent>(OnOddityChanged);
            EventBus.Subscribe<ItemCollectedEvent>(OnItemChanged);
            EventBus.Subscribe<SealBrokenEvent>(OnSealChanged);
        }

        private void OnDisable()
        {
            EventBus.Unsubscribe<QuestUpdatedEvent>(OnQuestChanged);
            EventBus.Unsubscribe<OddityCollectedEvent>(OnOddityChanged);
            EventBus.Unsubscribe<ItemCollectedEvent>(OnItemChanged);
            EventBus.Unsubscribe<SealBrokenEvent>(OnSealChanged);
        }

        private void OnQuestChanged(QuestUpdatedEvent _) => questDirty = true;
        private void OnOddityChanged(OddityCollectedEvent _) => questDirty = true;
        private void OnItemChanged(ItemCollectedEvent _) => questDirty = true;
        private void OnSealChanged(SealBrokenEvent _) => questDirty = true;

        private void BuildStaticLayer()
        {
            Transform staticRoot = ui.StaticCanvas.transform;
            Color panelBg = new Color(0.06f, 0.08f, 0.11f, 0.80f);
            Color gold = new Color(0.85f, 0.70f, 0.36f, 0.92f);

            // 左上：侠客气血/体力静态底框
            GameObject vitalsFrame = ui.CreatePanel(
                staticRoot, "Static_VitalsFrame",
                new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(22f, -20f), new Vector2(360f, 108f),
                panelBg, gold);
            Text heroName = ui.CreateText(
                vitalsFrame.transform, "HeroTitle",
                "南洋游侠 · 思源问剑", 20, FontStyle.Bold, TextAnchor.UpperLeft,
                new Color(0.96f, 0.92f, 0.82f, 1f));
            RectTransform ht = heroName.rectTransform;
            ht.anchorMin = new Vector2(0f, 1f);
            ht.anchorMax = new Vector2(1f, 1f);
            ht.pivot = new Vector2(0f, 1f);
            ht.anchoredPosition = new Vector2(14f, -10f);
            ht.sizeDelta = new Vector2(-28f, 28f);

            // 顶部中央：罗盘底框
            ui.CreatePanel(
                staticRoot, "Static_CompassFrame",
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -18f), new Vector2(540f, 56f),
                panelBg, gold);

            // 右上：任务追踪底框
            GameObject questFrame = ui.CreatePanel(
                staticRoot, "Static_QuestFrame",
                new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-22f, -20f), new Vector2(400f, 168f),
                panelBg, gold);
            Text header = ui.CreateText(
                questFrame.transform, "QuestHeader",
                "《思源无声》· 残章追踪", 20, FontStyle.Bold, TextAnchor.UpperLeft,
                new Color(0.96f, 0.84f, 0.44f, 1f));
            RectTransform qht = header.rectTransform;
            qht.anchorMin = new Vector2(0f, 1f);
            qht.anchorMax = new Vector2(1f, 1f);
            qht.pivot = new Vector2(0f, 1f);
            qht.anchoredPosition = new Vector2(14f, -10f);
            qht.sizeDelta = new Vector2(-28f, 28f);

            // 右下：静态键位提示栏（零 Rebuild）
            GameObject skillBar = ui.CreatePanel(
                staticRoot, "Static_SkillBar",
                new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(-22f, 22f), new Vector2(520f, 64f),
                panelBg, gold);
            Text keys = ui.CreateText(
                skillBar.transform, "SkillKeys",
                "[左键/J] 连招   [Q/F] 卸势弹反   [Space] 二段轻功\n[Ctrl/右] 空冲   [E] 交互   [L] 图鉴   [F5/F9] 存读档   [F3] 性能",
                15, FontStyle.Normal, TextAnchor.MiddleCenter,
                new Color(0.90f, 0.88f, 0.82f, 0.95f));
            UIManager.StretchFull(keys.rectTransform, 10f, 4f);
        }

        private void BuildDynamicLayer()
        {
            Transform dynRoot = ui.DynamicCanvas.transform;

            // 1. 左上动态气血/体力条
            GameObject vitalsDyn = new GameObject("Dyn_Vitals");
            vitalsDyn.transform.SetParent(dynRoot, false);
            RectTransform vrt = vitalsDyn.AddComponent<RectTransform>();
            vrt.anchorMin = new Vector2(0f, 1f);
            vrt.anchorMax = new Vector2(0f, 1f);
            vrt.pivot = new Vector2(0f, 1f);
            vrt.anchoredPosition = new Vector2(22f, -20f);
            vrt.sizeDelta = new Vector2(360f, 108f);

            hpFillImg = ui.CreateFillBar(
                vitalsDyn.transform, "HPBar",
                new Vector2(14f, -44f), new Vector2(332f, 16f),
                new Color(0.14f, 0.16f, 0.20f, 0.92f),
                new Color(0.82f, 0.22f, 0.20f, 0.96f));

            staminaFillImg = ui.CreateFillBar(
                vitalsDyn.transform, "StaminaBar",
                new Vector2(14f, -66f), new Vector2(332f, 12f),
                new Color(0.14f, 0.16f, 0.20f, 0.92f),
                new Color(0.24f, 0.80f, 0.74f, 0.96f));

            vitalsLabel = ui.CreateText(
                vitalsDyn.transform, "VitalsState",
                "状态：Idle", 15, FontStyle.Normal, TextAnchor.UpperLeft,
                new Color(0.82f, 0.86f, 0.88f, 0.95f));
            RectTransform slt = vitalsLabel.rectTransform;
            slt.anchorMin = new Vector2(0f, 1f);
            slt.anchorMax = new Vector2(1f, 1f);
            slt.pivot = new Vector2(0f, 1f);
            slt.anchoredPosition = new Vector2(14f, -82f);
            slt.sizeDelta = new Vector2(-28f, 22f);

            // 2. 顶部罗盘动态文本
            GameObject compassDyn = new GameObject("Dyn_Compass");
            compassDyn.transform.SetParent(dynRoot, false);
            RectTransform crt = compassDyn.AddComponent<RectTransform>();
            crt.anchorMin = new Vector2(0.5f, 1f);
            crt.anchorMax = new Vector2(0.5f, 1f);
            crt.pivot = new Vector2(0.5f, 1f);
            crt.anchoredPosition = new Vector2(0f, -18f);
            crt.sizeDelta = new Vector2(540f, 56f);

            compassText = ui.CreateText(
                compassDyn.transform, "CompassInfo",
                "北 N  ·  寻找饮水思源界碑", 18, FontStyle.Bold, TextAnchor.MiddleCenter,
                new Color(1.0f, 0.88f, 0.44f, 1f));
            UIManager.StretchFull(compassText.rectTransform, 10f, 4f);

            // 3. 右上任务追踪动态文本
            GameObject questDyn = new GameObject("Dyn_Quest");
            questDyn.transform.SetParent(dynRoot, false);
            RectTransform qrt = questDyn.AddComponent<RectTransform>();
            qrt.anchorMin = new Vector2(1f, 1f);
            qrt.anchorMax = new Vector2(1f, 1f);
            qrt.pivot = new Vector2(1f, 1f);
            qrt.anchoredPosition = new Vector2(-22f, -20f);
            qrt.sizeDelta = new Vector2(400f, 168f);

            questTitleText = ui.CreateText(
                questDyn.transform, "QuestTitle",
                string.Empty, 18, FontStyle.Bold, TextAnchor.UpperLeft,
                new Color(0.98f, 0.96f, 0.90f, 1f));
            SetTopLeftRect(questTitleText.rectTransform, 14f, -44f, 372f, 28f);

            questObjectiveText = ui.CreateText(
                questDyn.transform, "QuestObjective",
                string.Empty, 16, FontStyle.Normal, TextAnchor.UpperLeft,
                new Color(0.84f, 0.90f, 0.88f, 0.96f));
            SetTopLeftRect(questObjectiveText.rectTransform, 14f, -74f, 372f, 52f);

            questStatsText = ui.CreateText(
                questDyn.transform, "QuestStats",
                string.Empty, 15, FontStyle.Normal, TextAnchor.UpperLeft,
                new Color(0.92f, 0.80f, 0.48f, 0.96f));
            SetTopLeftRect(questStatsText.rectTransform, 14f, -132f, 372f, 28f);
        }

        private static void SetTopLeftRect(RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(w, h);
        }

        private void Update()
        {
            if (player == null || ui == null) return;

            bool blockedByNarrative = NarrativeDirector.Instance != null &&
                (NarrativeDirector.Instance.IsCutscenePlaying || NarrativeDirector.Instance.IsScrollOpen || NarrativeDirector.Instance.IsCodexOpen);
            ui.SetHudVisible(!blockedByNarrative);
            if (blockedByNarrative) return;

            UpdateVitalsDirty();
            if (questDirty)
            {
                RefreshQuestPanel();
                questDirty = false;
            }

            // 罗盘以 10Hz 更新，避免每帧字符串分配与 Canvas Rebuild
            compassRefreshTimer += Time.unscaledDeltaTime;
            if (compassRefreshTimer >= 0.1f)
            {
                compassRefreshTimer = 0f;
                UpdateCompassText();
            }

            if (quests != null && quests.PopupTimer > 0f && !string.IsNullOrEmpty(quests.LastPopupMessage) && quests.LastPopupMessage != lastToastShown)
            {
                lastToastShown = quests.LastPopupMessage;
                ui.ShowToast(lastToastShown, Mathf.Max(3.5f, quests.PopupTimer));
            }
        }

        private void UpdateVitalsDirty()
        {
            float hpRatio = playerCombat != null && playerCombat.MaxHp > 0f
                ? Mathf.Clamp01(playerCombat.CurrentHp / playerCombat.MaxHp)
                : 1f;
            if (Mathf.Abs(hpRatio - lastHpRatio) > 0.002f && hpFillImg != null)
            {
                lastHpRatio = hpRatio;
                hpFillImg.rectTransform.anchorMax = new Vector2(hpRatio, 1f);
            }

            float stRatio = player.MaxStamina > 0f
                ? Mathf.Clamp01(player.CurrentStamina / player.MaxStamina)
                : 1f;
            if (Mathf.Abs(stRatio - lastStaminaRatio) > 0.002f && staminaFillImg != null)
            {
                lastStaminaRatio = stRatio;
                staminaFillImg.rectTransform.anchorMax = new Vector2(stRatio, 1f);
            }

            string stName = player.CurrentStateName;
            if (stName != lastStateLabel && vitalsLabel != null)
            {
                lastStateLabel = stName;
                vitalsLabel.text = $"身法状态：{stName}";
            }
        }

        private void RefreshQuestPanel()
        {
            if (quests == null) return;
            if (quests.TryGetActiveQuest(out QuestDefinition def))
            {
                if (questTitleText != null) questTitleText.text = def.title;
                if (questObjectiveText != null) questObjectiveText.text = def.objective;
            }
            if (questStatsText != null)
            {
                string sealTxt = quests.IsSealBroken ? "已破封" : "需两卷残卷";
                questStatsText.text = $"蹊跷 {quests.OddityCount}/{quests.TotalOddities}  |  行囊 {quests.InventoryCount}  |  天台：{sealTxt}";
            }
        }

        private void UpdateCompassText()
        {
            if (compassText == null) return;
            float camYaw = Camera.main != null ? Camera.main.transform.eulerAngles.y : player.transform.eulerAngles.y;
            string cardinal = YawToCardinal(camYaw);

            POIAnchor target = ResolveCurrentObjectiveAnchor();
            string next;
            if (target != null)
            {
                float dist = Vector3.Distance(player.transform.position, target.transform.position);
                next = $"{cardinal}   ◆ {target.DisplayName}  ({dist:F0}m)";
            }
            else
            {
                next = $"{cardinal}   ·  自由探索南洋交大";
            }

            if (next != lastCompassStr)
            {
                lastCompassStr = next;
                compassText.text = next;
            }
        }

        private static string YawToCardinal(float yaw)
        {
            float y = Mathf.Repeat(yaw, 360f);
            if (y < 45f || y >= 315f) return "北 N";
            if (y < 135f) return "东 E";
            if (y < 225f) return "南 S";
            return "西 W";
        }

        private POIAnchor ResolveCurrentObjectiveAnchor()
        {
            if (quests == null) return null;
            string targetId = "Boundary_Nanyang";
            switch (quests.ActiveMainQuestId)
            {
                case "Q_Main_01": targetId = "Boundary_Nanyang"; break;
                case "Q_Main_02A": targetId = "Scroll_01_Lake"; break;
                case "Q_Main_02B": targetId = "Scroll_02_Eaves"; break;
                case "Q_Main_03": targetId = quests.IsSealBroken ? "Bell_Siyuan" : "Seal_Rooftop"; break;
                case "Q_Main_04": targetId = "Bell_Siyuan"; break;
            }
            return anchorLookup.TryGetValue(targetId, out POIAnchor a) ? a : null;
        }
    }
}
