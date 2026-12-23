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
            Color panelBg = new Color(0.04f, 0.06f, 0.09f, 0.84f);
            Color gold = new Color(0.92f, 0.78f, 0.42f, 0.92f);

            // 左上：侠客气血/体力条（高清晰放大版）
            ui.CreatePanel(
                staticRoot, "Static_VitalsFrame",
                new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(18f, -16f), new Vector2(360f, 90f),
                panelBg, gold);

            // 顶部中央：方向罗盘（大号醒目字）
            ui.CreatePanel(
                staticRoot, "Static_CompassFrame",
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -14f), new Vector2(600f, 56f),
                panelBg, gold);

            // 右上：残章任务追踪（大号清晰字）
            ui.CreatePanel(
                staticRoot, "Static_QuestFrame",
                new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-18f, -16f), new Vector2(450f, 118f),
                panelBg, gold);

            // 右下：菜单快捷提示条（清晰醒目）
            GameObject skillBar = ui.CreatePanel(
                staticRoot, "Static_SkillBar",
                new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(-18f, 16f), new Vector2(660f, 48f),
                panelBg, gold);
            Text keys = ui.CreateText(
                skillBar.transform, "SkillKeys",
                "[ESC]菜单  [M]地图  [F2]AI造物  [Ctrl+左键]自由光标打锚点",
                18, FontStyle.Bold, TextAnchor.MiddleCenter,
                new Color(1.0f, 0.92f, 0.62f, 1f));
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
            vrt.anchoredPosition = new Vector2(18f, -16f);
            vrt.sizeDelta = new Vector2(360f, 90f);

            hpFillImg = ui.CreateFillBar(
                vitalsDyn.transform, "HPBar",
                new Vector2(14f, -14f), new Vector2(332f, 18f),
                new Color(0.14f, 0.16f, 0.20f, 0.94f),
                new Color(0.86f, 0.22f, 0.20f, 0.98f));

            staminaFillImg = ui.CreateFillBar(
                vitalsDyn.transform, "StaminaBar",
                new Vector2(14f, -38f), new Vector2(332f, 12f),
                new Color(0.14f, 0.16f, 0.20f, 0.94f),
                new Color(0.24f, 0.84f, 0.78f, 0.98f));

            vitalsLabel = ui.CreateText(
                vitalsDyn.transform, "VitalsState",
                "南洋游侠", 18, FontStyle.Bold, TextAnchor.UpperLeft,
                new Color(0.96f, 0.97f, 0.98f, 0.98f));
            RectTransform slt = vitalsLabel.rectTransform;
            slt.anchorMin = new Vector2(0f, 1f);
            slt.anchorMax = new Vector2(1f, 1f);
            slt.pivot = new Vector2(0f, 1f);
            slt.anchoredPosition = new Vector2(14f, -56f);
            slt.sizeDelta = new Vector2(-28f, 28f);

            // 2. 顶部罗盘动态文本
            GameObject compassDyn = new GameObject("Dyn_Compass");
            compassDyn.transform.SetParent(dynRoot, false);
            RectTransform crt = compassDyn.AddComponent<RectTransform>();
            crt.anchorMin = new Vector2(0.5f, 1f);
            crt.anchorMax = new Vector2(0.5f, 1f);
            crt.pivot = new Vector2(0.5f, 1f);
            crt.anchoredPosition = new Vector2(0f, -14f);
            crt.sizeDelta = new Vector2(600f, 56f);

            compassText = ui.CreateText(
                compassDyn.transform, "CompassInfo",
                "北 N  ·  寻找饮水思源界碑", 23, FontStyle.Bold, TextAnchor.MiddleCenter,
                new Color(1.0f, 0.92f, 0.50f, 1f));
            UIManager.StretchFull(compassText.rectTransform, 12f, 4f);

            // 3. 右上精简任务提示
            GameObject questDyn = new GameObject("Dyn_Quest");
            questDyn.transform.SetParent(dynRoot, false);
            RectTransform qrt = questDyn.AddComponent<RectTransform>();
            qrt.anchorMin = new Vector2(1f, 1f);
            qrt.anchorMax = new Vector2(1f, 1f);
            qrt.pivot = new Vector2(1f, 1f);
            qrt.anchoredPosition = new Vector2(-18f, -16f);
            qrt.sizeDelta = new Vector2(450f, 118f);

            questTitleText = ui.CreateText(
                questDyn.transform, "QuestTitle",
                string.Empty, 22, FontStyle.Bold, TextAnchor.UpperLeft,
                new Color(1.0f, 0.88f, 0.46f, 1f));
            SetTopLeftRect(questTitleText.rectTransform, 14f, -12f, 422f, 32f);

            questObjectiveText = ui.CreateText(
                questDyn.transform, "QuestObjective",
                string.Empty, 19, FontStyle.Bold, TextAnchor.UpperLeft,
                new Color(0.95f, 0.97f, 0.96f, 0.98f));
            SetTopLeftRect(questObjectiveText.rectTransform, 14f, -48f, 422f, 62f);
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
            bool blockedByMenu = GameMenuController.ShouldHideDefaultHud;
            ui.SetHudVisible(!blockedByNarrative && !blockedByMenu);
            if (blockedByNarrative || blockedByMenu) return;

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

        private bool TryResolveCurrentObjective(out string targetName, out Vector3 targetPos)
        {
            if (quests != null && quests.TryGetDynamicTarget(out targetName, out targetPos))
            {
                return true;
            }
            POIAnchor target = ResolveCurrentObjectiveAnchor();
            if (target != null)
            {
                targetName = target.DisplayName;
                targetPos = target.transform.position;
                return true;
            }
            targetName = string.Empty;
            targetPos = Vector3.zero;
            return false;
        }

        private void UpdateCompassText()
        {
            if (compassText == null) return;
            float camYaw = Camera.main != null ? Camera.main.transform.eulerAngles.y : player.transform.eulerAngles.y;
            string cardinal = YawToCardinal(camYaw);

            string next;
            if (TryResolveCurrentObjective(out string targetName, out Vector3 targetPos))
            {
                Vector3 toTarget = targetPos - player.transform.position;
                float dist = toTarget.magnitude;
                string relDir = ComputeRelativeDirectionArrow(camYaw, toTarget);
                next = $"{cardinal}  ·  {relDir} ◆ {targetName} ({dist:F0}m)";
            }
            else
            {
                next = $"{cardinal}  ·  自由探索南洋交大";
            }

            if (next != lastCompassStr)
            {
                lastCompassStr = next;
                compassText.text = next;
            }
        }

        private GUIStyle waypointStyle;

        private void OnGUI()
        {
            if (player == null || Camera.main == null) return;
            if (GameMenuController.ShouldHideDefaultHud) return;
            if (NarrativeDirector.Instance != null && NarrativeDirector.Instance.IsModalBlockingInput) return;

            if (!TryResolveCurrentObjective(out string targetName, out Vector3 targetWorldBase)) return;

            if (waypointStyle == null)
            {
                waypointStyle = new GUIStyle(GUI.skin.box)
                {
                    fontSize = 12,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter,
                    richText = true,
                    normal = { textColor = new Color(1.0f, 0.90f, 0.45f, 1f) }
                };
            }

            Vector3 worldPos = targetWorldBase + Vector3.up * 2.6f;
            float dist = Vector3.Distance(player.transform.position, targetWorldBase);
            Vector3 sp = Camera.main.WorldToScreenPoint(worldPos);

            bool behind = sp.z < 0f;
            if (behind)
            {
                sp.x = Screen.width - sp.x;
                sp.y = Screen.height - sp.y;
            }

            float guiX = sp.x;
            float guiY = Screen.height - sp.y;
            bool offscreen = behind || guiX < 55f || guiX > Screen.width - 55f || guiY < 75f || guiY > Screen.height - 65f;

            float clampedX = Mathf.Clamp(guiX, 82f, Screen.width - 82f);
            float clampedY = Mathf.Clamp(guiY, 82f, Screen.height - 68f);

            string arrow = "◆";
            if (offscreen)
            {
                if (behind) arrow = "▼";
                else if (guiX < 55f) arrow = "◀";
                else if (guiX > Screen.width - 55f) arrow = "▶";
                else if (guiY < 75f) arrow = "▲";
                else arrow = "▼";
            }

            YanyunUiTheme.EnsureInitialized();
            string label = $"<color=#F6D98B>{arrow}</color>  {targetName}  <color=#8BE6D8>{dist:F0}m</color>";
            GUI.Box(new Rect(clampedX - 96f, clampedY - 14f, 192f, 28f), label, YanyunUiTheme.PillLabelStyle);
        }

        private static string ComputeRelativeDirectionArrow(float camYaw, Vector3 toTarget)
        {
            Vector2 flat = new Vector2(toTarget.x, toTarget.z);
            if (flat.sqrMagnitude < 0.01f) return "◎ 已抵达";
            float targetYaw = Mathf.Atan2(flat.x, flat.y) * Mathf.Rad2Deg;
            float delta = Mathf.DeltaAngle(camYaw, targetYaw);
            if (Mathf.Abs(delta) <= 22.5f) return "↑ 正前方";
            if (delta > 22.5f && delta <= 67.5f) return "↗ 右前方";
            if (delta > 67.5f && delta <= 112.5f) return "→ 右侧";
            if (delta > 112.5f && delta <= 157.5f) return "↘ 右后方";
            if (delta < -22.5f && delta >= -67.5f) return "↖ 左前方";
            if (delta < -67.5f && delta >= -112.5f) return "← 左侧";
            if (delta < -112.5f && delta >= -157.5f) return "↙ 左后方";
            return "↓ 后方";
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
