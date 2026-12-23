using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace YanyunSJTU.Runtime
{
    public enum GameOverlayMode
    {
        None,
        MainMenu,
        CampusMap2D,
        QuestAndBag,
        ControlsAndSettings,
        AgentStudioPanel,
        Agent3DPinMode
    }

    /// <summary>
    /// 统一游戏主菜单与覆盖层调度器（[ESC] 唤起主菜单 / [M] 2D校园地图 / [F2] 引擎内 AI 造物中台 / [J] 残章行囊）。
    /// 通过 RuntimeInitializeOnLoadMethod 自动挂载，无需手动改 .unity 场景 YAML。
    /// </summary>
    public class GameMenuController : MonoBehaviour
    {
        public static GameMenuController Instance { get; private set; }

        public GameOverlayMode CurrentMode { get; private set; } = GameOverlayMode.None;

        /// <summary>打开菜单、2D地图、残章面板或 AI 面板时屏蔽主角移动/攻击/相机锁鼠标。</summary>
        public static bool IsGameplayInputBlocked =>
            Instance != null &&
            Instance.CurrentMode != GameOverlayMode.None &&
            Instance.CurrentMode != GameOverlayMode.Agent3DPinMode;

        /// <summary>处于 3D 实景打锚点模式时：允许 WASD 走动、右键拖拽转视角，鼠标自由指哪打哪。</summary>
        public static bool Is3DPinningActive =>
            Instance != null && Instance.CurrentMode == GameOverlayMode.Agent3DPinMode;

        /// <summary>《燕云》风格自由光标键：正常游玩时按住 Ctrl 呼出自由光标，支持 Ctrl+左键实景打锚点 / Ctrl+右键删锚点。</summary>
        public static bool IsFreeCursorModifierHeld
        {
            get
            {
                if (IsGameplayInputBlocked) return false;
                Keyboard kb = Keyboard.current;
                return kb != null && (kb.leftCtrlKey.isPressed || kb.rightCtrlKey.isPressed);
            }
        }

        public static bool ShouldHideDefaultHud =>
            Instance != null &&
            Instance.CurrentMode != GameOverlayMode.None &&
            Instance.CurrentMode != GameOverlayMode.Agent3DPinMode;

        private Texture2D bgTex;
        private Texture2D cardTex;
        private Texture2D goldTex;
        private Texture2D btnTex;
        private Texture2D btnHoverTex;
        private GUIStyle titleStyle;
        private GUIStyle subtitleStyle;
        private GUIStyle bodyStyle;
        private GUIStyle btnStyle;
        private GUIStyle tagStyle;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoBootstrap()
        {
            if (Application.isBatchMode) return;
            if (FindFirstObjectByType<GameMenuController>() != null) return;

            GameObject root = new GameObject("System_YanyunMenuAndForge");
            DontDestroyOnLoad(root);
            root.AddComponent<GameMenuController>();
            root.AddComponent<CampusMap2DController>();
            root.AddComponent<InGameAgentStudio>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            EnsureTextures();
        }

        private void OnEnable()
        {
            if (Instance == null) Instance = this;
            EnsureTextures();
        }

        private void EnsureTextures()
        {
            if (bgTex != null) return;
            bgTex = MakeTex(new Color(0.04f, 0.05f, 0.08f, 0.86f));
            cardTex = MakeTex(new Color(0.08f, 0.10f, 0.14f, 0.96f));
            goldTex = MakeTex(new Color(0.86f, 0.71f, 0.36f, 0.95f));
            btnTex = MakeTex(new Color(0.13f, 0.17f, 0.24f, 0.96f));
            btnHoverTex = MakeTex(new Color(0.22f, 0.28f, 0.38f, 0.98f));
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public void SetMode(GameOverlayMode next)
        {
            CurrentMode = next;
            if (next == GameOverlayMode.None)
            {
                // Return to gameplay
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
            else if (next == GameOverlayMode.Agent3DPinMode)
            {
                // Keep free cursor visible so player can point & click ANY 3D surface at any height/distance
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
            else
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
        }

        public void OpenCampusMap(bool pinForAgent = false)
        {
            if (CampusMap2DController.Instance != null)
            {
                CampusMap2DController.Instance.SetPinForAgentMode(pinForAgent);
            }
            SetMode(GameOverlayMode.CampusMap2D);
        }

        public void OpenAgentStudio()
        {
            SetMode(GameOverlayMode.AgentStudioPanel);
        }

        public void Enter3DPinMode()
        {
            SetMode(GameOverlayMode.Agent3DPinMode);
        }

        private void Update()
        {
            if (Application.isBatchMode) return;
            if (NarrativeDirector.Instance != null && NarrativeDirector.Instance.IsModalBlockingInput)
            {
                return;
            }

            Keyboard kb = Keyboard.current;
            if (kb == null) return;

            // F2: 随时切换引擎内 AI 造物中台（从 3D 打点模式按 F2 也可回到面板）
            if (kb.f2Key.wasPressedThisFrame)
            {
                if (CurrentMode == GameOverlayMode.AgentStudioPanel)
                {
                    SetMode(GameOverlayMode.None);
                }
                else
                {
                    SetMode(GameOverlayMode.AgentStudioPanel);
                }
                return;
            }

            // 如果正在 AI 面板里打字，不要触发 M / J 快捷键
            bool typingInAgent = CurrentMode == GameOverlayMode.AgentStudioPanel;

            // M: 随时唤起/关闭 2D 闵行校区校园地图
            if (!typingInAgent && kb.mKey.wasPressedThisFrame)
            {
                if (CurrentMode == GameOverlayMode.CampusMap2D)
                {
                    SetMode(GameOverlayMode.None);
                }
                else
                {
                    OpenCampusMap(pinForAgent: false);
                }
                return;
            }

            // J: 唤起/关闭 残章任务与行囊面板
            if (!typingInAgent && kb.jKey.wasPressedThisFrame && CurrentMode != GameOverlayMode.None)
            {
                if (CurrentMode == GameOverlayMode.QuestAndBag)
                {
                    SetMode(GameOverlayMode.None);
                }
                else
                {
                    SetMode(GameOverlayMode.QuestAndBag);
                }
                return;
            }

            // ESC: 打开主菜单，或逐层退回游戏
            if (kb.escapeKey.wasPressedThisFrame)
            {
                if (CurrentMode == GameOverlayMode.None)
                {
                    SetMode(GameOverlayMode.MainMenu);
                }
                else if (CurrentMode == GameOverlayMode.Agent3DPinMode)
                {
                    SetMode(GameOverlayMode.AgentStudioPanel);
                }
                else if (CurrentMode == GameOverlayMode.MainMenu)
                {
                    SetMode(GameOverlayMode.None);
                }
                else
                {
                    SetMode(GameOverlayMode.MainMenu);
                }
            }
        }

        private void EnsureStyles()
        {
            if (titleStyle != null) return;
            titleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 30,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                normal = { textColor = new Color(1.0f, 0.90f, 0.54f, 1f) }
            };
            subtitleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 17,
                alignment = TextAnchor.MiddleCenter,
                normal = { textColor = new Color(0.84f, 0.89f, 0.94f, 0.96f) }
            };
            bodyStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 19,
                wordWrap = true,
                richText = true,
                normal = { textColor = new Color(0.96f, 0.97f, 0.98f, 0.98f) }
            };
            btnStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = 20,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                normal = { background = btnTex, textColor = new Color(0.98f, 0.96f, 0.92f, 1f) },
                hover = { background = btnHoverTex, textColor = new Color(1.0f, 0.92f, 0.56f, 1f) },
                active = { background = btnHoverTex, textColor = Color.white }
            };
            tagStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 13,
                alignment = TextAnchor.MiddleLeft,
                normal = { textColor = new Color(0.95f, 0.82f, 0.45f, 1f) }
            };
        }

        private void OnGUI()
        {
            if (CurrentMode != GameOverlayMode.MainMenu &&
                CurrentMode != GameOverlayMode.QuestAndBag &&
                CurrentMode != GameOverlayMode.ControlsAndSettings)
            {
                return;
            }

            EnsureStyles();
            YanyunUiTheme.EnsureInitialized();
            GUI.depth = -20;

            // Dimmed backdrop
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), YanyunUiTheme.BackdropDim);

            if (CurrentMode == GameOverlayMode.MainMenu)
            {
                DrawMainMenu();
            }
            else if (CurrentMode == GameOverlayMode.QuestAndBag)
            {
                DrawQuestAndBag();
            }
            else if (CurrentMode == GameOverlayMode.ControlsAndSettings)
            {
                DrawControlsAndSettings();
            }
        }

        private void DrawMainMenu()
        {
            float w = 440f;
            float h = 490f;
            Rect card = new Rect((Screen.width - w) * 0.5f, (Screen.height - h) * 0.5f, w, h);
            DrawGoldBorderCard(card);

            GUI.Label(new Rect(card.x + 20, card.y + 22, card.width - 40, 36), "《燕云交大》 · 游侠菜单", titleStyle);
            GUI.Label(new Rect(card.x + 20, card.y + 58, card.width - 40, 22), "上海交通大学 · 闵行校区实景开放世界", subtitleStyle);

            float bx = card.x + 48f;
            float bw = card.width - 96f;
            float bh = 46f;
            float y = card.y + 104f;
            float gap = 56f;

            if (GUI.Button(new Rect(bx, y, bw, bh), "继续探索江湖  [ESC]", YanyunUiTheme.BtnPrimaryStyle))
                SetMode(GameOverlayMode.None);

            if (GUI.Button(new Rect(bx, y + gap, bw, bh), "闵行校区舆图  [M]", YanyunUiTheme.BtnSecondaryStyle))
                OpenCampusMap(pinForAgent: false);

            if (GUI.Button(new Rect(bx, y + gap * 2, bw, bh), "YanyunForge · AI 造物中台  [F2]", YanyunUiTheme.BtnGoldStyle))
                OpenAgentStudio();

            if (GUI.Button(new Rect(bx, y + gap * 3, bw, bh), "残章任务与行囊", YanyunUiTheme.BtnSecondaryStyle))
                SetMode(GameOverlayMode.QuestAndBag);

            if (GUI.Button(new Rect(bx, y + gap * 4, bw, bh), "南洋奇闻图鉴  [L]", YanyunUiTheme.BtnSecondaryStyle))
            {
                SetMode(GameOverlayMode.None);
                if (NarrativeDirector.Instance != null)
                {
                    NarrativeDirector.Instance.ToggleCodexExternal();
                }
            }

            if (GUI.Button(new Rect(bx, y + gap * 5, bw, bh), "键位说明与设置", YanyunUiTheme.BtnSecondaryStyle))
                SetMode(GameOverlayMode.ControlsAndSettings);

            GUI.Label(
                new Rect(card.x + 24, card.yMax - 36, card.width - 48, 24),
                "提示：按 [F2] 可随时在 3D 实景打锚点并让 AI 自动造物 + 测试",
                subtitleStyle);
        }

        private void DrawQuestAndBag()
        {
            float w = 680f;
            float h = 460f;
            Rect card = new Rect((Screen.width - w) * 0.5f, (Screen.height - h) * 0.5f, w, h);
            DrawGoldBorderCard(card);

            GUI.Label(new Rect(card.x + 20, card.y + 18, card.width - 40, 34), "📜 残章任务与行囊", titleStyle);

            QuestSystem q = QuestSystem.Instance != null ? QuestSystem.Instance : FindFirstObjectByType<QuestSystem>();
            float y = card.y + 72f;
            if (q != null)
            {
                if (q.TryGetActiveQuest(out QuestDefinition def))
                {
                    GUI.Label(new Rect(card.x + 32, y, card.width - 64, 28), $"<b>当前主线残章：</b><color=#FFD966>{def.title}</color>", bodyStyle);
                    y += 34f;
                    GUI.Label(new Rect(card.x + 32, y, card.width - 64, 60), $"<b>当前目标：</b>{def.objective}", bodyStyle);
                    y += 66f;
                }

                string sealStr = q.IsSealBroken ? "<color=#55EFC4>已破封（可登图书馆天台）</color>" : "<color=#FAB1A0>未破封（需集齐两卷残卷）</color>";
                GUI.Label(new Rect(card.x + 32, y, card.width - 64, 30), $"<b>主馆天台封印：</b>{sealStr}", bodyStyle);
                y += 38f;
                GUI.Label(new Rect(card.x + 32, y, card.width - 64, 30), $"<b>南洋竹简 / 蹊跷收集：</b>{q.OddityCount} / {q.TotalOddities}", bodyStyle);
                y += 34f;
                GUI.Label(new Rect(card.x + 32, y, card.width - 64, 30), $"<b>行囊道具数：</b>{q.InventoryCount} 件", bodyStyle);
                y += 42f;
            }
            else
            {
                GUI.Label(new Rect(card.x + 32, y, card.width - 64, 30), "当前场景未检测到 QuestSystem。", bodyStyle);
                y += 40f;
            }

            if (InGameAgentStudio.Instance != null && InGameAgentStudio.Instance.CustomQuests.Count > 0)
            {
                GUI.Label(new Rect(card.x + 32, y, card.width - 64, 26), "<b>AI 造物中台生成的自定义残章：</b>", tagStyle);
                y += 28f;
                foreach (string cq in InGameAgentStudio.Instance.CustomQuests)
                {
                    GUI.Label(new Rect(card.x + 44, y, card.width - 80, 24), "• " + cq, bodyStyle);
                    y += 24f;
                }
            }

            if (GUI.Button(new Rect(card.x + 32, card.yMax - 64, 200, 42), "🗺 在地图中查看", btnStyle))
                OpenCampusMap(pinForAgent: false);
            if (GUI.Button(new Rect(card.xMax - 232, card.yMax - 64, 200, 42), "返回主菜单 [ESC]", btnStyle))
                SetMode(GameOverlayMode.MainMenu);
        }

        private void DrawControlsAndSettings()
        {
            float w = 680f;
            float h = 480f;
            Rect card = new Rect((Screen.width - w) * 0.5f, (Screen.height - h) * 0.5f, w, h);
            DrawGoldBorderCard(card);

            GUI.Label(new Rect(card.x + 20, card.y + 18, card.width - 40, 34), "⚙ 键位说明与系统快捷", titleStyle);

            string help =
                "<color=#FFD966><b>【基础轻功与战斗】</b></color>\n" +
                "  • <b>WASD</b>：移动   |   <b>Shift</b>：疾跑 / 空中冲刺   |   <b>Space</b>：跳跃 / 二段轻功 / 长按御风缓降\n" +
                "  • <b>左键 / J</b>：轻击连招   |   <b>C / 右键</b>：闪避无敌帧   |   <b>Q / F</b>：卸势弹反 (0.25s)\n" +
                "  • <b>按住 Ctrl</b>：呼出自由光标（<b>Ctrl+左键</b>实景任意高度打锚点 · <b>Ctrl+右键/点×</b>删锚点）\n" +
                "  • <b>E</b>：与 NPC 对话、拾取残卷、激活界碑与机关\n\n" +
                "<color=#FFD966><b>【菜单与探索】</b></color>\n" +
                "  • <b>ESC</b>：打开/关闭游戏主菜单   |   <b>M</b>：打开 2D 闵行校区校园地图（支持界碑传送与打点）\n" +
                "  • <b>L</b>：打开《南洋奇闻图鉴》   |   <b>F5 / F9</b>：快速存读档   |   <b>F3</b>：性能监控面板\n\n" +
                "<color=#55EFC4><b>【YanyunForge 引擎内 AI 造物中台】</b></color>\n" +
                "  • <b>F2</b>：随时呼出 AI 造物中台（物件精摆 / 地图修改 / NPC 设计 / 残章剧情 / 自动测试修 Bug）\n" +
                "  • <b>3D 实景自由打锚点</b>：自由光标指哪打哪（桌面/屋顶/远处皆可），右键拖拽转镜头，Q/E 微调高度，点 [×] 或按 Z 删除锚点！\n" +
                "  • <b>2D 地图打点</b>：左键打点注入世界坐标，右键红点即可删除锚点，适合残章与大地图修改。";

            GUI.Label(new Rect(card.x + 34, card.y + 68, card.width - 68, 330), help, bodyStyle);

            if (GUI.Button(new Rect(card.xMax - 232, card.yMax - 64, 200, 42), "返回主菜单 [ESC]", btnStyle))
                SetMode(GameOverlayMode.MainMenu);
        }

        private void DrawGoldBorderCard(Rect r)
        {
            YanyunUiTheme.DrawCard(r);
        }

        private static Texture2D MakeTex(Color c)
        {
            Texture2D t = new Texture2D(1, 1);
            t.SetPixel(0, 0, c);
            t.Apply();
            return t;
        }
    }
}
