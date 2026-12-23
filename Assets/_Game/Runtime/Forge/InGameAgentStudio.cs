using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Networking;

namespace YanyunSJTU.Runtime
{
    /// <summary>
    /// YanyunForge 2.0 · Unity 引擎内 ReAct 多步 AI 造物中台（[F2] 呼出）：
    ///   - 两大核心创作域 + 独立 QA 工具：
    ///       1) 🗺 地图编辑（物件精摆 / 放置 NPC / 建筑地形扩展 / 天象氛围）
    ///       2) 📜 任务与叙事生成（主线扩写 / 燕云级多幕残章 / 剧本撰写 / 水墨 CG 动画合成）
    ///       3) 🧪 自动测试与修 Bug（实时物理贴地 / 零 MeshCollider / 校区边界校验与自愈）
    ///   - 真正的 ReAct 多轮循环（Thought -> MCP Tool Call -> Observation -> 主动向用户提问确认 -> 迭代落地）
    ///   - 3D 实景自由光标打锚点（支持正常游玩按住 Ctrl+左键随时打点，及 4 种一键删锚点方式）
    /// </summary>
    public class InGameAgentStudio : MonoBehaviour
    {
        public static InGameAgentStudio Instance { get; private set; }

        private const string ReActStartEndpoint = "http://127.0.0.1:17891/api/agent/react/start";
        private const string ReActJobEndpointPrefix = "http://127.0.0.1:17891/api/agent/react/job/";
        private const string ReActResetEndpoint = "http://127.0.0.1:17891/api/agent/react/reset";
        private const string PlaytestPlanEndpoint = "http://127.0.0.1:17891/api/agent/playtest/plan";
        private const string PlaytestEvalEndpoint = "http://127.0.0.1:17891/api/agent/playtest/evaluate";

        public readonly List<SpatialPin> Pins = new List<SpatialPin>();
        public readonly List<SpawnedArtifactRecord> SpawnedRecords = new List<SpawnedArtifactRecord>();
        public readonly List<string> CustomQuests = new List<string>();
        public int ReadyCinematicCount
        {
            get
            {
                if (lastCinematics == null) return 0;
                int c = 0;
                foreach (var b in lastCinematics)
                {
                    if (b != null && !string.IsNullOrEmpty(b.cg_file_path) && System.IO.File.Exists(b.cg_file_path)) c++;
                }
                return c;
            }
        }

        private AgentDomainTab currentTab = AgentDomainTab.MapEdit;
        private string sessionId = "";
        private string promptInput = "";
        private bool autoTestAfterExecute = true;
        private bool isBusy;
        private string statusBanner = "就绪 · 支持多轮 ReAct 自主工具调用";

        // Multi-turn ReAct conversation & artifacts
        private readonly List<AgentChatMessage> chatMessages = new List<AgentChatMessage>();
        private string pendingQuestion = "";
        private readonly List<string> pendingQuickOptions = new List<string>();
        private EpicQuestDto lastEpicQuest;
        private List<CinematicBeatDto> lastCinematics = new List<CinematicBeatDto>();
        private AutoTestReport lastReport;

        // Scroll states
        private Vector2 rightTraceScroll;
        private Vector2 rightPinListScroll;
        private Vector2 studioPinScroll;
        private Vector2 epicOutlineScroll;
        private bool showEpicOutlinePopup;

        // 3D raycast live preview (free cursor, ignores player collider, arbitrary height)
        private bool hasLiveHit;
        private RaycastHit liveHit;
        private Vector3 liveTargetPoint;
        private float pinHeightOffset;
        private GameObject reticleVisual;
        private Material pinOrbMat;
        private Material pinBeamMat;
        private int next3DIndex = 1;
        private int next2DIndex = 1;
        private Transform cachedPlayerRoot;
        private readonly List<Rect> activeOverlayUiRects = new List<Rect>();

        // UI assets
        private Texture2D bgTex;
        private Texture2D cardTex;
        private Texture2D panelInnerTex;
        private Texture2D bubbleUserTex;
        private Texture2D bubbleToolTex;
        private Texture2D bubbleAiTex;
        private Texture2D goldTex;
        private Texture2D btnTex;
        private Texture2D btnActiveTex;
        private Texture2D btnPrimaryTex;
        private Texture2D passTex;
        private Texture2D failTex;
        private GUIStyle headerStyle;
        private GUIStyle tabStyle;
        private GUIStyle tabActiveStyle;
        private GUIStyle btnStyle;
        private GUIStyle btnPrimaryStyle;
        private GUIStyle btnDangerStyle;
        private GUIStyle labelStyle;
        private GUIStyle smallStyle;
        private GUIStyle textAreaStyle;
        private GUIStyle pinHudStyle;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            EnsureVisualResources();
        }

        private void OnEnable()
        {
            if (Instance == null) Instance = this;
            EnsureVisualResources();
        }

        private void EnsureVisualResources()
        {
            if (bgTex != null && pinOrbMat != null) return;

            bgTex = MakeTex(new Color(0.03f, 0.04f, 0.07f, 0.84f));
            cardTex = MakeTex(new Color(0.07f, 0.09f, 0.13f, 0.97f));
            panelInnerTex = MakeTex(new Color(0.10f, 0.13f, 0.19f, 0.96f));
            bubbleUserTex = MakeTex(new Color(0.14f, 0.24f, 0.36f, 0.94f));
            bubbleToolTex = MakeTex(new Color(0.13f, 0.15f, 0.22f, 0.94f));
            bubbleAiTex = MakeTex(new Color(0.11f, 0.22f, 0.20f, 0.94f));
            goldTex = MakeTex(new Color(0.86f, 0.71f, 0.36f, 0.95f));
            btnTex = MakeTex(new Color(0.15f, 0.19f, 0.27f, 0.96f));
            btnActiveTex = MakeTex(new Color(0.72f, 0.48f, 0.14f, 0.98f));
            btnPrimaryTex = MakeTex(new Color(0.16f, 0.56f, 0.44f, 0.98f));
            passTex = MakeTex(new Color(0.12f, 0.42f, 0.28f, 0.92f));
            failTex = MakeTex(new Color(0.56f, 0.16f, 0.16f, 0.92f));

            Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            pinOrbMat = new Material(lit);
            if (pinOrbMat.HasProperty("_BaseColor")) pinOrbMat.SetColor("_BaseColor", new Color(1f, 0.45f, 0.12f, 1f));
            pinOrbMat.EnableKeyword("_EMISSION");
            if (pinOrbMat.HasProperty("_EmissionColor")) pinOrbMat.SetColor("_EmissionColor", new Color(1f, 0.42f, 0.10f) * 1.8f);

            pinBeamMat = new Material(lit);
            if (pinBeamMat.HasProperty("_BaseColor")) pinBeamMat.SetColor("_BaseColor", new Color(1f, 0.82f, 0.30f, 0.85f));
            pinBeamMat.EnableKeyword("_EMISSION");
            if (pinBeamMat.HasProperty("_EmissionColor")) pinBeamMat.SetColor("_EmissionColor", new Color(1f, 0.78f, 0.25f) * 1.4f);
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public void Add2DMapPin(Vector3 worldPos, string landmarkName)
        {
            string id = "M" + next2DIndex++;
            SpatialPin pin = new SpatialPin
            {
                Id = id,
                Source = "2d",
                Label = landmarkName,
                HitObject = landmarkName,
                Position = worldPos,
                Normal = Vector3.up,
                MarkerVisual = Create3DPinVisual(id, worldPos)
            };
            Pins.Add(pin);
            InsertPinTagIntoPrompt(pin);
            if (UIManager.Instance != null)
            {
                UIManager.Instance.ShowToast($"已打 2D 坐标点 [{id} {landmarkName}] 并写入指令", 2.6f);
            }
        }

        private void Add3DWorldPin(RaycastHit hit, Vector3 finalPoint)
        {
            string id = "P" + next3DIndex++;
            string hitName = hit.collider != null ? hit.collider.gameObject.name : "地表";
            if (Mathf.Abs(pinHeightOffset) > 0.01f)
            {
                hitName += $"({(pinHeightOffset > 0 ? "+" : "")}{pinHeightOffset:F1}m)";
            }
            SpatialPin pin = new SpatialPin
            {
                Id = id,
                Source = "3d",
                Label = hitName,
                HitObject = hit.collider != null ? hit.collider.gameObject.name : "地表",
                Position = finalPoint,
                Normal = hit.normal,
                MarkerVisual = Create3DPinVisual(id, finalPoint)
            };
            Pins.Add(pin);
            InsertPinTagIntoPrompt(pin);
            statusBanner = $"已打 3D 锚点 [{id} {hitName}]！按 [F2] 返回中台发指令，点 [×] 或按 [Z] 可删除。";
            if (UIManager.Instance != null)
            {
                UIManager.Instance.ShowToast($"📍 已打锚点 [{id}] {hitName} ({finalPoint.x:F1}, {finalPoint.y:F1}, {finalPoint.z:F1})", 2.4f);
            }
        }

        public bool RemovePin(SpatialPin pin)
        {
            if (pin == null) return false;
            int idx = Pins.IndexOf(pin);
            if (idx < 0) return false;

            if (pin.MarkerVisual != null) Destroy(pin.MarkerVisual);
            Pins.RemoveAt(idx);
            RemovePinTagFromPrompt(pin.Id);

            if (Pins.Count == 0)
            {
                next3DIndex = 1;
                next2DIndex = 1;
            }
            statusBanner = $"已删除锚点 [{pin.Id}] {pin.Label}，剩余 {Pins.Count} 个。";
            if (UIManager.Instance != null)
            {
                UIManager.Instance.ShowToast($"🗑 已删除锚点 [{pin.Id}] {pin.Label}", 2.0f);
            }
            return true;
        }

        public void UndoLastPin()
        {
            if (Pins.Count == 0)
            {
                statusBanner = "当前没有可删除的锚点。";
                return;
            }
            RemovePin(Pins[Pins.Count - 1]);
        }

        private void RemovePinTagFromPrompt(string pinId)
        {
            if (string.IsNullOrEmpty(promptInput) || string.IsNullOrEmpty(pinId)) return;
            string pattern = @"\s*\[" + Regex.Escape(pinId) + @"(?:\s[^\]]*)?\]";
            promptInput = Regex.Replace(promptInput, pattern, "").Trim();
        }

        private void InsertPinTagIntoPrompt(SpatialPin pin)
        {
            string tag = $"[{pin.Id} {pin.Label} ({pin.Position.x:F1},{pin.Position.y:F1},{pin.Position.z:F1})]";
            if (string.IsNullOrWhiteSpace(promptInput))
            {
                promptInput = $"在 {tag} ";
            }
            else if (promptInput.Contains("[P1]") && pin.Id == "P1")
            {
                promptInput = promptInput.Replace("[P1]", tag);
            }
            else if (promptInput.Contains("[M1]") && pin.Id == "M1")
            {
                promptInput = promptInput.Replace("[M1]", tag);
            }
            else
            {
                promptInput = promptInput.TrimEnd() + " " + tag;
            }
        }

        private GameObject Create3DPinVisual(string id, Vector3 pos)
        {
            GameObject root = new GameObject("ForgePin_" + id);
            root.transform.position = pos;

            GameObject orb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            orb.transform.SetParent(root.transform, false);
            orb.transform.localPosition = new Vector3(0, 0.14f, 0);
            orb.transform.localScale = Vector3.one * 0.18f;
            Destroy(orb.GetComponent<Collider>());
            orb.GetComponent<Renderer>().sharedMaterial = pinOrbMat;

            GameObject beam = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            beam.transform.SetParent(root.transform, false);
            beam.transform.localPosition = new Vector3(0, 0.9f, 0);
            beam.transform.localScale = new Vector3(0.03f, 0.9f, 0.03f);
            Destroy(beam.GetComponent<Collider>());
            beam.GetComponent<Renderer>().sharedMaterial = pinBeamMat;

            return root;
        }

        private void EnsureReticleVisual()
        {
            if (reticleVisual != null) return;
            reticleVisual = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            reticleVisual.name = "__Forge3DReticle";
            reticleVisual.transform.localScale = new Vector3(0.26f, 0.015f, 0.26f);
            Destroy(reticleVisual.GetComponent<Collider>());
            reticleVisual.GetComponent<Renderer>().sharedMaterial = pinOrbMat;
        }

        private bool TryRaycastWorldFromMouse(Camera cam, Vector2 mouseScreenPos, out RaycastHit bestHit)
        {
            bestHit = default;
            if (cachedPlayerRoot == null)
            {
                PlayerHFSM p = FindFirstObjectByType<PlayerHFSM>();
                if (p != null) cachedPlayerRoot = p.transform;
            }

            Ray ray = cam.ScreenPointToRay(new Vector3(mouseScreenPos.x, mouseScreenPos.y, 0f));
            RaycastHit[] hits = Physics.RaycastAll(ray, 180f, ~0, QueryTriggerInteraction.Ignore);
            if (hits == null || hits.Length == 0) return false;

            Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (RaycastHit h in hits)
            {
                if (h.collider == null) continue;
                Transform t = h.collider.transform;
                if (cachedPlayerRoot != null && (t == cachedPlayerRoot || t.IsChildOf(cachedPlayerRoot)))
                    continue;
                string n = t.gameObject.name;
                if (n.StartsWith("ForgePin_", StringComparison.Ordinal) || n == "__Forge3DReticle")
                    continue;
                bestHit = h;
                return true;
            }
            return false;
        }

        private bool IsMouseOverOverlayUi(Vector2 mouseScreenPos)
        {
            Vector2 guiPos = new Vector2(mouseScreenPos.x, Screen.height - mouseScreenPos.y);
            foreach (Rect r in activeOverlayUiRects)
            {
                if (r.Contains(guiPos)) return true;
            }
            return false;
        }

        private SpatialPin FindNearestPinAtScreenPos(Camera cam, Vector2 mouseScreenPos, float maxPixelDist = 42f)
        {
            SpatialPin best = null;
            float bestDist = maxPixelDist;
            foreach (SpatialPin pin in Pins)
            {
                Vector3 sp = cam.WorldToScreenPoint(pin.Position + Vector3.up * 0.35f);
                if (sp.z <= 0f) continue;
                float d = Vector2.Distance(mouseScreenPos, new Vector2(sp.x, sp.y));
                if (d < bestDist)
                {
                    bestDist = d;
                    best = pin;
                }
            }
            return best;
        }

        private void Update()
        {
            if (GameMenuController.Instance == null) return;
            bool in3DPin = GameMenuController.Instance.CurrentMode == GameOverlayMode.Agent3DPinMode;
            bool ctrlQuickPin = GameMenuController.Instance.CurrentMode == GameOverlayMode.None &&
                                GameMenuController.IsFreeCursorModifierHeld;

            if (!in3DPin && !ctrlQuickPin)
            {
                if (reticleVisual != null) reticleVisual.SetActive(false);
                hasLiveHit = false;
                return;
            }

            Camera cam = Camera.main;
            Mouse mouse = Mouse.current;
            Keyboard kb = Keyboard.current;
            if (cam == null || mouse == null) return;

            if (in3DPin && kb != null)
            {
                if (kb.eKey.wasPressedThisFrame) pinHeightOffset = Mathf.Clamp(pinHeightOffset + 0.25f, -5f, 15f);
                if (kb.qKey.wasPressedThisFrame) pinHeightOffset = Mathf.Clamp(pinHeightOffset - 0.25f, -5f, 15f);
                if (kb.rKey.wasPressedThisFrame) pinHeightOffset = 0f;
                if (kb.zKey.wasPressedThisFrame || kb.backspaceKey.wasPressedThisFrame || kb.deleteKey.wasPressedThisFrame)
                {
                    UndoLastPin();
                }
            }
            else if (ctrlQuickPin)
            {
                pinHeightOffset = 0f;
            }

            Vector2 mousePos = mouse.position.ReadValue();
            bool overUi = IsMouseOverOverlayUi(mousePos);

            EnsureReticleVisual();
            if (!overUi && TryRaycastWorldFromMouse(cam, mousePos, out liveHit))
            {
                hasLiveHit = true;
                liveTargetPoint = liveHit.point + Vector3.up * pinHeightOffset;
                reticleVisual.SetActive(true);
                reticleVisual.transform.position = liveTargetPoint + liveHit.normal * 0.02f;
                reticleVisual.transform.up = Mathf.Abs(pinHeightOffset) > 0.01f ? Vector3.up : liveHit.normal;
            }
            else
            {
                hasLiveHit = false;
                reticleVisual.SetActive(false);
            }

            if (!overUi && mouse.leftButton.wasPressedThisFrame && hasLiveHit)
            {
                Add3DWorldPin(liveHit, liveTargetPoint);
            }
            else if (ctrlQuickPin && !overUi && mouse.rightButton.wasPressedThisFrame)
            {
                SpatialPin targetPin = FindNearestPinAtScreenPos(cam, mousePos, 48f);
                if (targetPin != null) RemovePin(targetPin);
            }
        }

        private void EnsureStyles()
        {
            if (headerStyle != null) return;
            headerStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 19,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft,
                normal = { textColor = new Color(0.98f, 0.87f, 0.50f, 1f) }
            };
            tabStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = 14,
                fontStyle = FontStyle.Bold,
                normal = { background = btnTex, textColor = new Color(0.86f, 0.90f, 0.94f, 1f) },
                hover = { background = btnActiveTex, textColor = Color.white }
            };
            tabActiveStyle = new GUIStyle(tabStyle)
            {
                normal = { background = btnActiveTex, textColor = Color.white }
            };
            btnStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = 13,
                fontStyle = FontStyle.Bold,
                normal = { background = btnTex, textColor = Color.white },
                hover = { background = btnActiveTex, textColor = Color.white }
            };
            btnPrimaryStyle = new GUIStyle(btnStyle)
            {
                fontSize = 15,
                normal = { background = btnPrimaryTex, textColor = Color.white }
            };
            btnDangerStyle = new GUIStyle(btnStyle)
            {
                fontSize = 12,
                normal = { background = failTex, textColor = Color.white },
                hover = { background = MakeTex(new Color(0.78f, 0.22f, 0.22f, 0.98f)), textColor = Color.white }
            };
            labelStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 14,
                wordWrap = true,
                richText = true,
                normal = { textColor = new Color(0.92f, 0.94f, 0.96f, 1f) }
            };
            smallStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 12,
                wordWrap = true,
                richText = true,
                normal = { textColor = new Color(0.80f, 0.86f, 0.92f, 0.96f) }
            };
            textAreaStyle = new GUIStyle(GUI.skin.textArea)
            {
                fontSize = 14,
                wordWrap = true,
                padding = new RectOffset(10, 10, 8, 8)
            };
            pinHudStyle = new GUIStyle(GUI.skin.box)
            {
                fontSize = 13,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                richText = true,
                normal = { textColor = new Color(1.0f, 0.92f, 0.56f, 1f) }
            };
        }

        private void OnGUI()
        {
            if (GameMenuController.Instance == null) return;
            EnsureStyles();

            if (Event.current.type == EventType.Repaint)
            {
                activeOverlayUiRects.Clear();
            }

            bool inGameplay = GameMenuController.Instance.CurrentMode == GameOverlayMode.None;
            bool in3DPin = GameMenuController.Instance.CurrentMode == GameOverlayMode.Agent3DPinMode;
            bool ctrlQuickPin = inGameplay && GameMenuController.IsFreeCursorModifierHeld;

            if (Pins.Count > 0 && Camera.main != null && (inGameplay || in3DPin))
            {
                DrawWorldPinLabels(allowDeleteButton: in3DPin || ctrlQuickPin);
            }

            if (in3DPin)
            {
                Draw3DPinModeHud();
                return;
            }

            if (ctrlQuickPin)
            {
                DrawCtrlQuickPinHint();
                return;
            }

            if (GameMenuController.Instance.CurrentMode != GameOverlayMode.AgentStudioPanel)
            {
                return;
            }

            GUI.depth = -24;
            DrawStudioPanel();
        }

        private void RegisterUiRect(Rect r)
        {
            if (Event.current.type == EventType.Repaint) activeOverlayUiRects.Add(r);
        }

        private void DrawWorldPinLabels(bool allowDeleteButton)
        {
            Camera cam = Camera.main;
            SpatialPin toDelete = null;
            foreach (SpatialPin pin in Pins)
            {
                Vector3 sp = cam.WorldToScreenPoint(pin.Position + Vector3.up * 0.55f);
                if (sp.z <= 0f) continue;
                float labelW = 148f;
                float totalW = allowDeleteButton ? labelW + 26f : labelW;
                float x = sp.x - totalW * 0.5f;
                float y = Screen.height - sp.y - 26f;

                Rect boxRect = new Rect(x, y, labelW, 24f);
                GUI.Box(boxRect, $"[{pin.Id}] {pin.Label}", pinHudStyle);
                if (allowDeleteButton)
                {
                    Rect delRect = new Rect(x + labelW + 2f, y, 24f, 24f);
                    RegisterUiRect(boxRect);
                    RegisterUiRect(delRect);
                    if (GUI.Button(delRect, "×", btnDangerStyle)) toDelete = pin;
                }
            }
            if (toDelete != null) RemovePin(toDelete);
        }

        private void DrawCtrlQuickPinHint()
        {
            GUI.depth = -15;
            float bw = Mathf.Min(780f, Screen.width - 40f);
            Rect bar = new Rect((Screen.width - bw) * 0.5f, 18f, bw, 52f);
            RegisterUiRect(bar);
            GUI.DrawTexture(new Rect(bar.x - 1, bar.y - 1, bar.width + 2, bar.height + 2), goldTex);
            GUI.DrawTexture(bar, cardTex);

            string hitTxt = hasLiveHit
                ? $"<color=#55EFC4>光标指向：{liveHit.collider.gameObject.name}</color> ({liveTargetPoint.x:F2}, {liveTargetPoint.y:F2}, {liveTargetPoint.z:F2})"
                : "<color=#FAB1A0>将鼠标移到任意物体表面（桌面/屋顶/地面）</color>";

            GUI.Label(new Rect(bar.x + 12, bar.y + 4, bar.width - 24, 22),
                "<b>🖱 自由光标模式 (按住 Ctrl)</b>  |  <b>[左键]</b> 直接打 3D 锚点  ·  <b>[点锚点 × / 右键]</b> 删锚点  ·  <b>[F2]</b> 打开 AI 中台",
                smallStyle);
            GUI.Label(new Rect(bar.x + 12, bar.y + 26, bar.width - 24, 20), hitTxt, smallStyle);
        }

        private void Draw3DPinModeHud()
        {
            GUI.depth = -15;
            float bw = Mathf.Min(980f, Screen.width - 40f);
            Rect topBar = new Rect((Screen.width - bw) * 0.5f, 16f, bw, 62f);
            RegisterUiRect(topBar);
            GUI.DrawTexture(new Rect(topBar.x - 1, topBar.y - 1, topBar.width + 2, topBar.height + 2), goldTex);
            GUI.DrawTexture(topBar, cardTex);

            string heightTag = Mathf.Abs(pinHeightOffset) > 0.01f
                ? $"  |  <color=#FFEAA7>高度偏移：{(pinHeightOffset > 0 ? "+" : "")}{pinHeightOffset:F2}m (Q/E调 R归零)</color>"
                : "  |  高度偏移：0m (Q/E调高/低)";
            string hitTxt = hasLiveHit
                ? $"<color=#55EFC4>光标命中：{liveHit.collider.gameObject.name}</color>  |  落点：({liveTargetPoint.x:F2}, {liveTargetPoint.y:F2}, {liveTargetPoint.z:F2}){heightTag}"
                : $"<color=#FAB1A0>将自由光标指到任意 3D 表面（桌面/屋顶/高墙/远处地面皆可）</color>{heightTag}";

            GUI.Label(new Rect(topBar.x + 14, topBar.y + 6, topBar.width - 178, 22),
                "<b>📍 3D 实景自由打锚点</b>  |  <b>[左键]</b> 指哪打哪 · <b>[右键拖拽]</b> 转视角 · <b>[Q/E]</b> 调高度 · <b>[Z]</b> 撤销",
                labelStyle);
            GUI.Label(new Rect(topBar.x + 14, topBar.y + 32, topBar.width - 178, 22), hitTxt, smallStyle);

            if (GUI.Button(new Rect(topBar.xMax - 156, topBar.y + 13, 144, 36), "✓ 完成返回 [F2]", btnPrimaryStyle))
            {
                GameMenuController.Instance.OpenAgentStudio();
                return;
            }

            float panelW = 286f;
            float panelH = Mathf.Min(420f, Screen.height - 130f);
            Rect pinDrawer = new Rect(Screen.width - panelW - 18f, 92f, panelW, panelH);
            RegisterUiRect(pinDrawer);
            GUI.DrawTexture(new Rect(pinDrawer.x - 1, pinDrawer.y - 1, pinDrawer.width + 2, pinDrawer.height + 2), goldTex);
            GUI.DrawTexture(pinDrawer, cardTex);

            GUI.Label(new Rect(pinDrawer.x + 12, pinDrawer.y + 8, panelW - 24, 24),
                $"<b>📌 已打锚点管理 ({Pins.Count})</b>", labelStyle);

            float listY = pinDrawer.y + 36f;
            float listH = pinDrawer.height - 84f;
            float contentH = Mathf.Max(listH, Pins.Count * 36f + 8f);
            rightPinListScroll = GUI.BeginScrollView(
                new Rect(pinDrawer.x + 8, listY, panelW - 16, listH),
                rightPinListScroll,
                new Rect(0, 0, panelW - 34, contentH));

            if (Pins.Count == 0)
            {
                GUI.Label(new Rect(6, 8, panelW - 44, 44),
                    "<color=#B2BEC3>尚无锚点。\n用鼠标直接点击任意桌面、屋顶或地面即可落点。</color>", smallStyle);
            }
            else
            {
                SpatialPin toDelete = null;
                for (int i = 0; i < Pins.Count; i++)
                {
                    SpatialPin p = Pins[i];
                    float ry = i * 36f + 2f;
                    GUI.DrawTexture(new Rect(2, ry, panelW - 38, 32f), panelInnerTex);
                    GUI.Label(new Rect(8, ry + 5, panelW - 86, 24f),
                        $"<color=#FFEAA7><b>[{p.Id}]</b></color> {p.Label} <color=#81ECEC>({p.Position.y:F1}m)</color>", smallStyle);
                    if (GUI.Button(new Rect(panelW - 72, ry + 4, 30, 24f), "×", btnDangerStyle)) toDelete = p;
                }
                if (toDelete != null) RemovePin(toDelete);
            }
            GUI.EndScrollView();

            float footY = pinDrawer.yMax - 40f;
            if (GUI.Button(new Rect(pinDrawer.x + 10, footY, 128, 30), "↩ 撤销上一个 [Z]", btnStyle)) UndoLastPin();
            if (GUI.Button(new Rect(pinDrawer.x + 146, footY, 128, 30), "🗑 清空全部", btnDangerStyle)) ClearAllPins();
        }

        private void DrawStudioPanel()
        {
            YanyunUiTheme.EnsureInitialized();
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), YanyunUiTheme.BackdropDim);

            float w = Mathf.Min(1160f, Screen.width - 44f);
            float h = Mathf.Min(720f, Screen.height - 44f);
            Rect card = new Rect((Screen.width - w) * 0.5f, (Screen.height - h) * 0.5f, w, h);
            YanyunUiTheme.DrawCard(card);

            // Top Nav Bar (Genshin / HSR clean borderless header + underline tabs)
            YanyunUiTheme.DrawSealHeader(card.x + 24, card.y + 12, 260, "YanyunForge", "AI 造物中台 · ReAct");

            string[] tabNames = { "地图编辑", "任务与叙事", "自动测试" };
            float tabStartX = card.x + 280f;
            float tabW = 142f;
            for (int i = 0; i < 3; i++)
            {
                bool active = (int)currentTab == i;
                Rect tr = new Rect(tabStartX + i * (tabW + 12f), card.y + 16f, tabW, 38f);
                if (GUI.Button(tr, tabNames[i], active ? YanyunUiTheme.TabActiveStyle : YanyunUiTheme.TabStyle))
                {
                    SwitchTab((AgentDomainTab)i);
                }
                if (active) YanyunUiTheme.DrawTabUnderline(tr);
            }

            if (GUI.Button(new Rect(card.xMax - 236, card.y + 18, 104, 34), "新建对话", YanyunUiTheme.BtnSecondaryStyle))
            {
                StartCoroutine(ResetSessionRoutine());
            }
            if (GUI.Button(new Rect(card.xMax - 122, card.y + 18, 100, 34), "关闭 [F2]", YanyunUiTheme.BtnSecondaryStyle))
            {
                GameMenuController.Instance.SetMode(GameOverlayMode.None);
                return;
            }

            YanyunUiTheme.DrawHairline(card.x + 20, card.y + 68f, card.width - 40f);

            // Clean Action Strip (generous width/height so zero text clipping)
            float toolY = card.y + 78f;
            if (GUI.Button(new Rect(card.x + 24, toolY, 148, 34), "◈ 3D 实景打点", YanyunUiTheme.BtnGoldStyle))
            {
                GameMenuController.Instance.Enter3DPinMode();
                return;
            }
            if (GUI.Button(new Rect(card.x + 180, toolY, 148, 34), "◇ 2D 舆图打点", YanyunUiTheme.BtnSecondaryStyle))
            {
                GameMenuController.Instance.OpenCampusMap(pinForAgent: true);
                return;
            }
            if (GUI.Button(new Rect(card.x + 336, toolY, 126, 34), "+ 测试木桌", YanyunUiTheme.BtnSecondaryStyle))
            {
                GameObject tbl = InGameAgentExecutor.SpawnTestTableInFrontOfPlayer(SpawnedRecords);
                statusBanner = $"已在脚前放置「{tbl.name}」，可按住 Ctrl+左键 对准桌面落点";
            }
            if (GUI.Button(new Rect(card.x + 470, toolY, 106, 34), "撤销造物", YanyunUiTheme.BtnSecondaryStyle)) UndoLastSpawned();
            if (GUI.Button(new Rect(card.x + 584, toolY, 106, 34), "传送查看", YanyunUiTheme.BtnSecondaryStyle)) TeleportToLatestArtifact();

            if (lastCinematics != null && lastCinematics.Count > 0)
            {
                if (GUI.Button(new Rect(card.xMax - 304, toolY, 160, 34), $"▸ 播放 CG ({lastCinematics.Count}幕)", YanyunUiTheme.BtnPrimaryStyle))
                {
                    InGameAgentExecutor.PlayCinematicBeats(lastCinematics);
                    return;
                }
            }
            if (lastEpicQuest != null)
            {
                if (GUI.Button(new Rect(card.xMax - 136, toolY, 114, 34), showEpicOutlinePopup ? "返回对话" : "查看大纲", YanyunUiTheme.BtnSecondaryStyle))
                {
                    showEpicOutlinePopup = !showEpicOutlinePopup;
                }
            }

            // Body Split: Left (Command & Anchors) | Right (Clean Timeline Feed)
            float bodyY = toolY + 46f;
            float bodyH = card.yMax - bodyY - 44f;
            float leftW = card.width * 0.42f;
            float rightX = card.x + 38f + leftW;
            float rightW = card.xMax - rightX - 24f;

            Rect leftBox = new Rect(card.x + 24, bodyY, leftW, bodyH);
            Rect rightBox = new Rect(rightX, bodyY, rightW, bodyH);
            YanyunUiTheme.DrawSubPanel(leftBox);
            YanyunUiTheme.DrawSubPanel(rightBox);

            if (currentTab == AgentDomainTab.AutoTest)
                DrawAutoTestTabLeft(leftBox);
            else
                DrawAuthoringTabLeft(leftBox);

            if (showEpicOutlinePopup && lastEpicQuest != null)
                DrawEpicQuestOutlinePane(rightBox);
            else
                DrawRightReActFeedPane(rightBox);

            GUI.Label(new Rect(card.x + 26, card.yMax - 34, card.width - 52, 28),
                $"<color=#D8BC84>状态</color>  {statusBanner}", YanyunUiTheme.SmallStyle);
        }

        private void DrawAuthoringTabLeft(Rect box)
        {
            float x = box.x + 16f;
            float w = box.width - 32f;
            float y = box.y + 14f;

            // Anchors strip (generous height for crisp larger fonts)
            GUI.Label(new Rect(x, y, w, 28f), $"空间锚点 ({Pins.Count})", YanyunUiTheme.SectionStyle);
            y += 30f;
            if (Pins.Count == 0)
            {
                GUI.Label(new Rect(x, y, w, 36f), "<color=#7E8694>未绑定锚点（游玩时按住 Ctrl+左键 可随时在 3D 表面打点）</color>", YanyunUiTheme.SmallStyle);
                y += 38f;
            }
            else
            {
                float chipAreaH = 42f;
                float totalChipW = Mathf.Max(w - 10f, Pins.Count * 176f);
                studioPinScroll = GUI.BeginScrollView(new Rect(x, y, w, chipAreaH), studioPinScroll, new Rect(0, 0, totalChipW, 30f));
                SpatialPin toDelete = null;
                float cx = 0f;
                foreach (SpatialPin p in Pins)
                {
                    float chipW = 168f;
                    GUI.Box(new Rect(cx, 1f, chipW - 26f, 28f), GUIContent.none, YanyunUiTheme.ChipStyle);
                    GUI.Label(new Rect(cx + 8f, 4f, chipW - 36f, 24f), $"<color=#E6CB88>[{p.Id}]</color> {p.Label}", YanyunUiTheme.SmallStyle);
                    if (GUI.Button(new Rect(cx + chipW - 26f, 1f, 26f, 28f), "×", YanyunUiTheme.BtnCrimsonStyle)) toDelete = p;
                    cx += chipW + 6f;
                }
                GUI.EndScrollView();
                if (toDelete != null) RemovePin(toDelete);
                y += chipAreaH + 8f;
            }

            // Agent clarification card (only when Agent explicitly asks)
            if (!string.IsNullOrEmpty(pendingQuestion))
            {
                Rect qRect = new Rect(x, y, w, 96f);
                YanyunUiTheme.DrawTimelineCard(qRect, "assistant");
                GUI.Label(new Rect(x + 12, y + 6, w - 22, 42f), $"<color=#F0D898>Agent 确认：</color>{pendingQuestion}", YanyunUiTheme.SmallStyle);
                float optY = y + 52f;
                int optCount = Mathf.Min(3, pendingQuickOptions.Count);
                if (optCount > 0)
                {
                    float ow = (w - 22f - (optCount - 1) * 6f) / optCount;
                    for (int i = 0; i < optCount; i++)
                    {
                        if (GUI.Button(new Rect(x + 12 + i * (ow + 6f), optY, ow, 34f), pendingQuickOptions[i], YanyunUiTheme.BtnGoldStyle))
                        {
                            StartCoroutine(SendReActTurnRoutine(pendingQuickOptions[i], forceExecute: true));
                            return;
                        }
                    }
                }
                y += 104f;
            }

            // Clean Prompt Input with real non-intrusive placeholder (NEVER auto-fills prompt text!)
            GUI.Label(new Rect(x, y, w, 28f), "指令输入", YanyunUiTheme.SectionStyle);
            y += 30f;
            float textH = Mathf.Max(140f, box.yMax - y - 92f);
            Rect textRect = new Rect(x, y, w, textH);
            promptInput = GUI.TextArea(textRect, promptInput, YanyunUiTheme.TextAreaStyle);
            if (string.IsNullOrEmpty(promptInput))
            {
                string ph = currentTab == AgentDomainTab.QuestGen
                    ? "输入你的叙事或任务想法，例如：在思源湖畔加一段结合民生疾苦的雨夜奇遇并配 CG……"
                    : "输入你的场景修改指令，例如：在 [P1] 桌子上放个橘子和一盏宋韵灯笼……";
                GUI.Label(textRect, ph, YanyunUiTheme.PlaceholderStyle);
            }
            y += textH + 10f;

            autoTestAfterExecute = GUI.Toggle(new Rect(x, y, w, 22f), autoTestAfterExecute,
                " 执行后自动运行物理与工程规范 QA 校验", YanyunUiTheme.ToggleStyle);
            y += 28f;

            GUI.enabled = !isBusy;
            float halfW = (w - 10f) * 0.5f;
            string sendLabel = isBusy ? "思考与执行中..." : "发送指令";
            if (GUI.Button(new Rect(x, y, halfW + 24f, 40f), sendLabel, YanyunUiTheme.BtnPrimaryStyle))
            {
                StartCoroutine(SendReActTurnRoutine(promptInput, forceExecute: false));
            }
            if (GUI.Button(new Rect(x + halfW + 34f, y, halfW - 24f, 40f), "直接执行", YanyunUiTheme.BtnSecondaryStyle))
            {
                StartCoroutine(SendReActTurnRoutine(promptInput, forceExecute: true));
            }
            GUI.enabled = true;
        }

        private void DrawAutoTestTabLeft(Rect box)
        {
            float x = box.x + 14f;
            float w = box.width - 28f;
            float y = box.y + 14f;

            GUI.Label(new Rect(x, y, w, 26f), "<b>🧪 引擎内自动化测试与 Bug 自愈闭环</b>", headerStyle);
            y += 34f;
            GUI.Label(new Rect(x, y, w, 66f),
                "对所有 AI 造物执行实时物理与工程规则校验：\n" +
                "1) 表面贴合精度（零悬空/零穿模）  2) 零 MeshCollider 规范\n" +
                "3) 闵行校区合法边界（防 OOB）      4) NPC 交互组件完整性",
                smallStyle);
            y += 74f;

            if (GUI.Button(new Rect(x, y, w, 44f), "🔍 运行全量自检 + 一键自动修 Bug", btnPrimaryStyle))
            {
                lastReport = InGameAutoTester.RunFullVerification(SpawnedRecords, autoFix: true);
                statusBanner = "自动测试与修 Bug 完成：" + lastReport.Summary;
                AppendChat("assistant", "🧪 QA 自愈报告", lastReport.Summary);
            }
            y += 54f;

            if (GUI.Button(new Rect(x, y, w, 40f), "🔎 仅巡检（不自动修复，查看原始 Bug）", btnStyle))
            {
                lastReport = InGameAutoTester.RunFullVerification(SpawnedRecords, autoFix: false);
                statusBanner = "巡检完成：" + lastReport.Summary;
                AppendChat("tool", "🔎 QA 巡检报告", lastReport.Summary);
            }
            y += 50f;

            if (GUI.Button(new Rect(x, y, w, 40f), "💉 故意注入悬空 +0.85m Bug（演示自愈闭环）", tabActiveStyle))
            {
                InGameAutoTester.InjectFloatingBug(SpawnedRecords, out string msg);
                statusBanner = msg;
                AppendChat("tool", "💉 故障注入", msg);
            }
            y += 56f;

            if (lastReport != null)
            {
                bool allPass = lastReport.PassedChecks == lastReport.TotalChecks;
                GUI.DrawTexture(new Rect(x, y, w, 30f), allPass ? passTex : failTex);
                GUI.Label(new Rect(x + 8, y + 5, w - 16, 22f), "<b>" + lastReport.Summary + "</b>", smallStyle);
                y += 38f;
            }

            GUI.Label(new Rect(x, y, w, 40f),
                $"<color=#81ECEC>当前托管 AI 造物：{SpawnedRecords.Count}  |  已打锚点：{Pins.Count}  |  自定义任务：{CustomQuests.Count}</color>",
                smallStyle);
        }

        private void DrawRightReActFeedPane(Rect box)
        {
            float x = box.x + 12f;
            float w = box.width - 24f;
            float y = box.y + 10f;

            GUI.Label(new Rect(x, y, w, 24f),
                "ReAct 思维链  ·  Thought → MCP Tool → Observation", YanyunUiTheme.SectionStyle);
            y += 28f;

            float scrollH = box.yMax - y - 10f;
            float totalH = 16f;
            foreach (AgentChatMessage m in chatMessages)
            {
                totalH += EstimateMessageHeight(m, w - 36f) + 10f;
            }
            if (chatMessages.Count == 0) totalH = scrollH;

            rightTraceScroll = GUI.BeginScrollView(
                new Rect(x, y, w, scrollH),
                rightTraceScroll,
                new Rect(0, 0, w - 20f, Mathf.Max(scrollH, totalH)));

            if (chatMessages.Count == 0)
            {
                GUI.Label(new Rect(10, 14, w - 40f, 100f),
                    "<color=#7E8694>等待指令输入。\n\nAgent 将在此实时流式展示每一步思考、MCP 工具调用、观察结果与多轮回复。</color>",
                    YanyunUiTheme.SmallStyle);
            }
            else
            {
                float cy = 4f;
                foreach (AgentChatMessage m in chatMessages)
                {
                    float mh = EstimateMessageHeight(m, w - 36f);
                    Rect mr = new Rect(2, cy, w - 26f, mh);
                    YanyunUiTheme.DrawTimelineCard(mr, m.Role);
                    GUI.Label(new Rect(16, cy + 7, w - 48f, mh - 12f), $"<b>{m.Title}</b>\n{m.Body}", YanyunUiTheme.SmallStyle);
                    cy += mh + 10f;
                }
            }

            GUI.EndScrollView();
        }

        private void DrawEpicQuestOutlinePane(Rect box)
        {
            float x = box.x + 12f;
            float w = box.width - 24f;
            float y = box.y + 10f;

            string scopeTag = lastEpicQuest.quest_scope == "main_quest" ? "[主线重构]" : "[大型残章]";
            GUI.Label(new Rect(x, y, w, 26f), $"<b>📖 {scopeTag} {lastEpicQuest.title}</b>", headerStyle);
            y += 28f;
            GUI.Label(new Rect(x, y, w, 34f), $"<color=#FFEAA7>{lastEpicQuest.tagline}</color>  |  {lastEpicQuest.estimated_playtime}", smallStyle);
            y += 38f;

            float scrollH = box.yMax - y - 10f;
            float estH = 40f;
            if (lastEpicQuest.acts != null)
            {
                foreach (EpicActDto act in lastEpicQuest.acts)
                {
                    estH += 56f + (act.steps != null ? act.steps.Count * 46f : 0f);
                }
            }

            epicOutlineScroll = GUI.BeginScrollView(
                new Rect(x, y, w, scrollH),
                epicOutlineScroll,
                new Rect(0, 0, w - 20f, Mathf.Max(scrollH, estH)));

            float cy = 4f;
            if (lastEpicQuest.acts != null)
            {
                foreach (EpicActDto act in lastEpicQuest.acts)
                {
                    GUI.DrawTexture(new Rect(2, cy, w - 26f, 48f), bubbleUserTex);
                    GUI.Label(new Rect(8, cy + 4, w - 38f, 42f),
                        $"<color=#FFD966><b>{act.act_title}</b></color>\n{act.synopsis}", smallStyle);
                    cy += 54f;

                    if (act.steps != null)
                    {
                        foreach (EpicStepDto st in act.steps)
                        {
                            GUI.DrawTexture(new Rect(10, cy, w - 34f, 40f), bubbleToolTex);
                            string extra = !string.IsNullOrEmpty(st.clue_scroll_title) ? $"  <color=#55EFC4>📜{st.clue_scroll_title}</color>" : "";
                            GUI.Label(new Rect(16, cy + 3, w - 46f, 36f),
                                $"<b>[{st.step_id}] {st.title}</b> <color=#81ECEC>@ {st.landmark}</color>{extra}\n{st.objective}",
                                smallStyle);
                            cy += 44f;
                        }
                    }
                }
            }
            GUI.EndScrollView();
        }

        private float EstimateMessageHeight(AgentChatMessage m, float width)
        {
            string full = $"{m.Title}\n{m.Body}";
            GUIContent content = new GUIContent(full);
            float h = smallStyle.CalcHeight(content, Mathf.Max(120f, width - 16f));
            return Mathf.Max(42f, h + 14f);
        }

        private void SwitchTab(AgentDomainTab tab)
        {
            currentTab = tab;
            showEpicOutlinePopup = false;
            // 绝不自动向 promptInput 塞入示例文本，完全由用户自主输入
        }

        private IEnumerator ResetSessionRoutine()
        {
            string oldId = sessionId;
            sessionId = "";
            chatMessages.Clear();
            pendingQuestion = "";
            pendingQuickOptions.Clear();
            statusBanner = "已开启全新 ReAct 多轮对话会话。";

            if (!string.IsNullOrEmpty(oldId))
            {
                string json = "{\"session_id\":\"" + EscapeJson(oldId) + "\"}";
                using (UnityWebRequest req = new UnityWebRequest(ReActResetEndpoint, "POST"))
                {
                    req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
                    req.downloadHandler = new DownloadHandlerBuffer();
                    req.SetRequestHeader("Content-Type", "application/json; charset=utf-8");
                    req.timeout = 5;
                    yield return req.SendWebRequest();
                }
            }
        }

        private IEnumerator SendReActTurnRoutine(string userMessage, bool forceExecute, int healRound = 0, string originalUserPrompt = "")
        {
            if (string.IsNullOrWhiteSpace(userMessage)) yield break;
            if (string.IsNullOrEmpty(originalUserPrompt)) originalUserPrompt = userMessage;
            isBusy = true;
            if (healRound == 0) promptInput = ""; // 发送后立刻自动清空输入框！
            pendingQuestion = "";
            pendingQuickOptions.Clear();
            AppendChat("user", healRound == 0 ? "你" : $"自愈闭环 #{healRound}（测试 Agent 回传工单）", userMessage);
            statusBanner = healRound == 0
                ? "正在启动异步 ReAct 智能体 (gpt-6-luna)..."
                : $"自愈第 {healRound} 轮：修改 Agent 正在根据玩家实测 Bug 自动修复...";

            string reqJson = BuildReActRequestJson(userMessage, forceExecute);
            ReActStartResponse startResp = null;

            using (UnityWebRequest req = new UnityWebRequest(ReActStartEndpoint, "POST"))
            {
                req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(reqJson));
                req.downloadHandler = new DownloadHandlerBuffer();
                req.SetRequestHeader("Content-Type", "application/json; charset=utf-8");
                req.timeout = 15;
                yield return req.SendWebRequest();

                if (req.result == UnityWebRequest.Result.Success && !string.IsNullOrEmpty(req.downloadHandler.text))
                {
                    try { startResp = JsonUtility.FromJson<ReActStartResponse>(req.downloadHandler.text); }
                    catch (Exception ex) { AppendChat("tool", "⚠ 启动解析异常", ex.Message); }
                }
                else
                {
                    AppendChat("tool", "⚠ 未连上 :17891 服务", $"请确认本地后端已启动 ({req.error})");
                }
            }

            if (startResp == null || !startResp.ok || string.IsNullOrEmpty(startResp.job_id))
            {
                if (currentTab == AgentDomainTab.MapEdit)
                {
                    var localPlan = BuildLocalFallbackPlan(userMessage);
                    InGameAgentExecutor.ExecutePlan(localPlan, Pins, SpawnedRecords, CustomQuests, out string execFb);
                    AppendChat("assistant", "🤖 本地地图编辑兜底", execFb);
                    statusBanner = "✅ " + execFb;
                }
                else
                {
                    statusBanner = "❌ 无法连接 :17891 AI 叙事服务，请稍后重试（不会误生成杂物）。";
                }
                isBusy = false;
                yield break;
            }

            if (!string.IsNullOrEmpty(startResp.session_id)) sessionId = startResp.session_id;

            // Live poll job progress every 0.75s — streams each Thought/Tool/Observation step in real time, never times out!
            int printedSteps = 0;
            ReActStepResponse resp = null;
            float elapsed = 0f;
            const float maxPollSeconds = 240f;

            while (elapsed < maxPollSeconds)
            {
                yield return new WaitForSecondsRealtime(0.75f);
                elapsed += 0.75f;

                using (UnityWebRequest poll = UnityWebRequest.Get(ReActJobEndpointPrefix + startResp.job_id))
                {
                    poll.timeout = 10;
                    yield return poll.SendWebRequest();
                    if (poll.result != UnityWebRequest.Result.Success || string.IsNullOrEmpty(poll.downloadHandler.text))
                    {
                        continue;
                    }

                    ReActJobPollResponse job = null;
                    try { job = JsonUtility.FromJson<ReActJobPollResponse>(poll.downloadHandler.text); }
                    catch { continue; }
                    if (job == null || !job.ok) continue;

                    if (!string.IsNullOrEmpty(job.current_stage))
                    {
                        statusBanner = $"{job.current_stage} ({elapsed:F0}s)";
                    }

                    if (job.steps != null && job.steps.Count > printedSteps)
                    {
                        for (int i = printedSteps; i < job.steps.Count; i++)
                        {
                            ReActStepDto st = job.steps[i];
                            string body =
                                $"<color=#FFEAA7>Thought:</color> {st.thought}\n" +
                                $"<color=#74B9FF>Action (MCP):</color> <b>{st.tool_name}</b> — {st.tool_args_summary}\n" +
                                $"<color=#55EFC4>Observation:</color> {st.observation}";
                            AppendChat("tool", $"Step #{st.step_index}  ·  {st.tool_name}", body);
                        }
                        printedSteps = job.steps.Count;
                    }

                    if (job.state == "done")
                    {
                        resp = job.result;
                        break;
                    }
                    if (job.state == "error")
                    {
                        AppendChat("tool", "❌ Agent 后端异常", job.error);
                        statusBanner = "❌ Agent 后端异常：" + job.error;
                        isBusy = false;
                        yield break;
                    }
                }
            }

            if (resp == null || !resp.ok)
            {
                statusBanner = "❌ 等待 Agent 响应超时，请点击「新建对话」后重试。";
                isBusy = false;
                yield break;
            }

            if (!string.IsNullOrEmpty(resp.session_id)) sessionId = resp.session_id;

            // Print any final steps not yet printed
            if (resp.steps != null && resp.steps.Count > printedSteps)
            {
                for (int i = printedSteps; i < resp.steps.Count; i++)
                {
                    ReActStepDto st = resp.steps[i];
                    string body =
                        $"<color=#FFEAA7>Thought:</color> {st.thought}\n" +
                        $"<color=#74B9FF>Action (MCP):</color> <b>{st.tool_name}</b> — {st.tool_args_summary}\n" +
                        $"<color=#55EFC4>Observation:</color> {st.observation}";
                    AppendChat("tool", $"🔧 ReAct Step #{st.step_index}", body);
                }
            }

            // If Agent paused to ask user clarification
            if (resp.status == "need_user_input")
            {
                pendingQuestion = !string.IsNullOrEmpty(resp.question) ? resp.question : resp.assistant_reply;
                if (resp.quick_options != null) pendingQuickOptions.AddRange(resp.quick_options);
                AppendChat("assistant", "❓ Agent 等待你的确认", pendingQuestion);
                statusBanner = "Agent 向你提出了确认问题，请点击左侧快捷选项或输入回复继续！";
                isBusy = false;
                yield break;
            }

            // Execute Unity actions + Epic Quest + Cinematic CGs
            var summaryList = new List<string>();
            List<SpawnedArtifactRecord> newlySpawned = new List<SpawnedArtifactRecord>();

            if (resp.actions != null && resp.actions.Count > 0)
            {
                var planWrap = new AgentPlanResponse { ok = true, actions = resp.actions };
                newlySpawned = InGameAgentExecutor.ExecutePlan(planWrap, Pins, SpawnedRecords, CustomQuests, out string actSum);
                summaryList.Add(actSum);
            }

            if (resp.epic_quest != null && !string.IsNullOrEmpty(resp.epic_quest.title))
            {
                lastEpicQuest = resp.epic_quest;
            }
            if (resp.cinematic_beats != null && resp.cinematic_beats.Count > 0)
            {
                lastCinematics = resp.cinematic_beats;
            }

            if (resp.epic_quest != null || (resp.cinematic_beats != null && resp.cinematic_beats.Count > 0))
            {
                string questSum = InGameAgentExecutor.ActivateEpicQuestAndCinematics(
                    resp.epic_quest,
                    resp.cinematic_beats,
                    SpawnedRecords,
                    CustomQuests,
                    playCinematicImmediately: false);
                if (!string.IsNullOrEmpty(questSum)) summaryList.Add(questSum);
            }

            string llmTag = resp.used_llm ? $"gpt-6-luna · {resp.latency_sec:F1}s" : $"本地多步管线 · {resp.latency_sec:F1}s";
            string finalText = resp.assistant_reply;
            if (summaryList.Count > 0) finalText += "\n<color=#55EFC4>【引擎落地】" + string.Join("；", summaryList) + "</color>";
            AppendChat("assistant", $"Agent 完成  ({llmTag})", finalText);

            int builderChangesCount = newlySpawned.Count
                + (resp.actions != null ? resp.actions.Count : 0)
                + (resp.epic_quest != null && resp.epic_quest.acts != null ? resp.epic_quest.acts.Count : 0)
                + (resp.cinematic_beats != null ? resp.cinematic_beats.Count : 0);
            if (resp.steps != null)
            {
                foreach (var st in resp.steps)
                {
                    if (st != null && (st.tool_name == "mcp.code.edit" || st.tool_name == "mcp.code.write"))
                        builderChangesCount++;
                }
            }

            // 无论修改 Agent 改没改，只要开启自动验收，独立测试 Agent 都必须收到用户的原始需求并实景跑图验收！
            if (autoTestAfterExecute)
            {
                string changeSummary = string.Join("；", summaryList);
                if (string.IsNullOrEmpty(changeSummary)) changeSummary = resp.assistant_reply;
                PlaytestVerdictResponse verdict = null;
                yield return StartCoroutine(RunIndependentPlayerSimTestRoutine(
                    originalUserPrompt,
                    changeSummary,
                    builderChangesCount,
                    newlySpawned,
                    resp.epic_quest,
                    v => verdict = v));

                if (verdict != null && !verdict.passed && healRound < 2 && !string.IsNullOrEmpty(verdict.autofix_prompt))
                {
                    statusBanner = $"独立测试 Agent 发现 {verdict.bugs?.Count ?? 1} 个问题，自动回传修改 Agent 执行第 {healRound + 1} 轮修复...";
                    yield return StartCoroutine(SendReActTurnRoutine(verdict.autofix_prompt, forceExecute: true, healRound: healRound + 1, originalUserPrompt: originalUserPrompt));
                    yield break;
                }
                if (verdict != null && !verdict.passed && healRound >= 2)
                {
                    AppendChat("tool", "闭环已达上限 (2/2 轮)", "已自动完成 2 轮修改与玩家模拟复测，流程已结束（未卡死）。可继续输入指令或按 [F2] 关闭面板直接游玩体验。");
                }
            }

            statusBanner = lastCinematics != null && lastCinematics.Count > 0
                ? "已落地并通过玩家模拟实测！点击上方「播放水墨CG」或「查看剧本大纲」即可体验。"
                : "已完成并验证：" + (summaryList.Count > 0 ? string.Join("；", summaryList) : resp.assistant_reply);

            if (UIManager.Instance != null)
            {
                UIManager.Instance.ShowToast(resp.assistant_reply, 4.0f);
            }
            isBusy = false;
        }

        private IEnumerator RunIndependentPlayerSimTestRoutine(
            string userRequirement,
            string changeSummary,
            int builderChangesCount,
            List<SpawnedArtifactRecord> newlySpawned,
            EpicQuestDto epicQuest,
            Action<PlaytestVerdictResponse> onDone)
        {
            statusBanner = "正在唤起独立【玩家模拟测试 Agent】对照你的原始需求规划跑图验收...";
            string planReqJson = BuildPlaytestPlanRequestJson(userRequirement, changeSummary, builderChangesCount, newlySpawned, epicQuest);
            PlaytestPlanResponse plan = null;

            using (UnityWebRequest req = new UnityWebRequest(PlaytestPlanEndpoint, "POST"))
            {
                req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(planReqJson));
                req.downloadHandler = new DownloadHandlerBuffer();
                req.SetRequestHeader("Content-Type", "application/json; charset=utf-8");
                req.timeout = 95;
                yield return req.SendWebRequest();

                if (req.result == UnityWebRequest.Result.Success && !string.IsNullOrEmpty(req.downloadHandler.text))
                {
                    try { plan = JsonUtility.FromJson<PlaytestPlanResponse>(req.downloadHandler.text); }
                    catch { plan = null; }
                }
            }

            if (plan == null || !plan.ok || plan.steps == null || plan.steps.Count == 0)
            {
                if (newlySpawned != null && newlySpawned.Count > 0)
                {
                    lastReport = InGameAutoTester.RunFullVerification(newlySpawned, autoFix: true);
                    AppendChat("tool", "独立测试兜底 · 本地校验", lastReport.Summary);
                }
                onDone?.Invoke(null);
                yield break;
            }

            AppendChat("tool",
                $"独立玩家模拟测试 · {plan.test_suite_name} ({plan.steps.Count} 步)",
                $"<color=#FFEAA7>测试策略（与修改 Agent 隔离）：</color>{plan.rationale}");

            List<PlaytestStepTelemetryDto> telemetry = null;
            List<string> runtimeExceptions = null;
            yield return StartCoroutine(InGamePlayerSimRunner.RunPlayerSimulation(
                plan,
                SpawnedRecords,
                prog => statusBanner = prog,
                (tel, exs) => { telemetry = tel; runtimeExceptions = exs; }));

            // Update local AutoTestReport UI card as well
            lastReport = new AutoTestReport { TotalChecks = telemetry != null ? telemetry.Count : 0 };
            if (telemetry != null)
            {
                foreach (var t in telemetry)
                {
                    bool stepOk = t.reached && t.stuck_events == 0 && t.ground_gap_m <= 0.06f && t.mesh_collider_count == 0 && !t.oob_detected && (t.action != "interact_e" || t.interact_triggered);
                    if (stepOk) lastReport.PassedChecks++;
                    lastReport.Results.Add(new AutoTestCheckResult
                    {
                        CheckName = $"玩家模拟[{t.action}]",
                        TargetName = t.target_name,
                        Passed = stepOk,
                        Detail = t.note
                    });
                }
            }

            statusBanner = "跑图完毕，正在将真实运行时遥测回传给独立测试 Agent 裁决...";
            string evalReqJson = BuildPlaytestEvaluateJson(plan.test_run_id, userRequirement, changeSummary, builderChangesCount, telemetry, runtimeExceptions);
            PlaytestVerdictResponse verdict = null;

            using (UnityWebRequest evalReq = new UnityWebRequest(PlaytestEvalEndpoint, "POST"))
            {
                evalReq.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(evalReqJson));
                evalReq.downloadHandler = new DownloadHandlerBuffer();
                evalReq.SetRequestHeader("Content-Type", "application/json; charset=utf-8");
                evalReq.timeout = 95;
                yield return evalReq.SendWebRequest();

                if (evalReq.result == UnityWebRequest.Result.Success && !string.IsNullOrEmpty(evalReq.downloadHandler.text))
                {
                    try { verdict = JsonUtility.FromJson<PlaytestVerdictResponse>(evalReq.downloadHandler.text); }
                    catch { verdict = null; }
                }
            }

            if (verdict != null && verdict.ok)
            {
                var sb = new StringBuilder();
                sb.Append(verdict.passed
                    ? $"<color=#55EFC4><b>[实测通过 · {verdict.score}/100]</b></color> {verdict.summary}"
                    : $"<color=#FF7675><b>[实测发现异常 · {verdict.score}/100]</b></color> {verdict.summary}");
                if (verdict.bugs != null && verdict.bugs.Count > 0)
                {
                    foreach (var b in verdict.bugs)
                    {
                        sb.Append($"\n• [{b.severity}] {b.target}: {b.symptom}");
                    }
                }
                AppendChat("assistant", $"独立玩家模拟测试裁决 ({verdict.passed_steps}/{verdict.total_steps})", sb.ToString());
            }

            onDone?.Invoke(verdict);
        }

        private string BuildPlaytestPlanRequestJson(string userRequirement, string changeSummary, int builderChangesCount, List<SpawnedArtifactRecord> newlySpawned, EpicQuestDto epicQuest)
        {
            PlayerHFSM player = FindFirstObjectByType<PlayerHFSM>();
            Vector3 pp = player != null ? player.transform.position : Vector3.zero;
            var sb = new StringBuilder();
            sb.Append("{\"session_id\":\"").Append(EscapeJson(sessionId)).Append("\",");
            sb.Append("\"user_requirement\":\"").Append(EscapeJson(userRequirement)).Append("\",");
            sb.Append("\"builder_changes_count\":").Append(builderChangesCount).Append(',');
            sb.Append("\"change_summary\":\"").Append(EscapeJson(changeSummary)).Append("\",");
            sb.Append("\"player_pos\":[").Append(pp.x.ToString("F2")).Append(',').Append(pp.y.ToString("F2")).Append(',').Append(pp.z.ToString("F2")).Append("],");
            sb.Append("\"targets\":[");
            int added = 0;

            var addedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (newlySpawned != null)
            {
                foreach (var r in newlySpawned)
                {
                    if (r == null || r.Root == null || added >= 5 || !addedNames.Add(r.Name)) continue;
                    if (added > 0) sb.Append(',');
                    Vector3 p = r.Root.transform.position;
                    sb.Append("{\"name\":\"").Append(EscapeJson(r.Name)).Append("\",\"kind\":\"").Append(EscapeJson(r.Kind)).Append("\",");
                    sb.Append("\"pos\":[").Append(p.x.ToString("F2")).Append(',').Append(p.y.ToString("F2")).Append(',').Append(p.z.ToString("F2")).Append("]}");
                    added++;
                }
            }
            // 自愈轮次可能只补了 CG 没重造 NPC/模型，补充全局已生成的同行 NPC 与复合模型给 Test Agent
            if (SpawnedRecords != null)
            {
                for (int i = SpawnedRecords.Count - 1; i >= 0 && added < 6; i--)
                {
                    var r = SpawnedRecords[i];
                    if (r == null || r.Root == null || !addedNames.Add(r.Name)) continue;
                    if (r.Kind != "companion_npc" && r.Kind != "custom_3d_model") continue;
                    if (added > 0) sb.Append(',');
                    Vector3 p = r.Root.transform.position;
                    sb.Append("{\"name\":\"").Append(EscapeJson(r.Name)).Append("\",\"kind\":\"").Append(EscapeJson(r.Kind)).Append("\",");
                    sb.Append("\"pos\":[").Append(p.x.ToString("F2")).Append(',').Append(p.y.ToString("F2")).Append(',').Append(p.z.ToString("F2")).Append("]}");
                    added++;
                }
            }
            if (epicQuest != null && epicQuest.acts != null)
            {
                var flatSteps = new List<EpicStepDto>();
                foreach (var act in epicQuest.acts)
                {
                    if (act?.steps != null) flatSteps.AddRange(act.steps);
                }
                if (flatSteps.Count > 0)
                {
                    int[] sampleIdxs = flatSteps.Count <= 3
                        ? new[] { 0, Mathf.Min(1, flatSteps.Count - 1), flatSteps.Count - 1 }
                        : new[] { 0, flatSteps.Count / 2, flatSteps.Count - 1 };
                    var used = new HashSet<int>();
                    foreach (int idx in sampleIdxs)
                    {
                        if (!used.Add(idx) || added >= 8) continue;
                        var st = flatSteps[idx];
                        if (st == null || st.world_pos == null || st.world_pos.Length < 3) continue;
                        if (added > 0) sb.Append(',');
                        sb.Append("{\"name\":\"").Append(EscapeJson(st.title ?? st.step_id)).Append("\",\"kind\":\"quest_step\",");
                        sb.Append("\"pos\":[").Append(st.world_pos[0].ToString("F2")).Append(',').Append(st.world_pos[1].ToString("F2")).Append(',').Append(st.world_pos[2].ToString("F2")).Append("]}");
                        added++;
                    }
                }
            }
            sb.Append("],\"live_game_state\":{\"ready_cg_count\":").Append(ReadyCinematicCount).Append(",\"spawned_total\":").Append(SpawnedRecords != null ? SpawnedRecords.Count : 0).Append("}}");
            return sb.ToString();
        }

        private string BuildPlaytestEvaluateJson(string testRunId, string userRequirement, string changeSummary, int builderChangesCount, List<PlaytestStepTelemetryDto> telemetry, List<string> runtimeExceptions)
        {
            var sb = new StringBuilder();
            sb.Append("{\"test_run_id\":\"").Append(EscapeJson(testRunId)).Append("\",");
            sb.Append("\"session_id\":\"").Append(EscapeJson(sessionId)).Append("\",");
            sb.Append("\"user_requirement\":\"").Append(EscapeJson(userRequirement)).Append("\",");
            sb.Append("\"builder_changes_count\":").Append(builderChangesCount).Append(',');
            sb.Append("\"change_summary\":\"").Append(EscapeJson(changeSummary)).Append("\",");
            sb.Append("\"step_results\":[");
            if (telemetry != null)
            {
                for (int i = 0; i < telemetry.Count; i++)
                {
                    var t = telemetry[i];
                    if (i > 0) sb.Append(',');
                    sb.Append("{\"step_id\":\"").Append(EscapeJson(t.step_id)).Append("\",");
                    sb.Append("\"action\":\"").Append(EscapeJson(t.action)).Append("\",");
                    sb.Append("\"target_name\":\"").Append(EscapeJson(t.target_name)).Append("\",");
                    sb.Append("\"reached\":").Append(t.reached ? "true" : "false").Append(',');
                    sb.Append("\"distance_to_target\":").Append(t.distance_to_target.ToString("F2")).Append(',');
                    sb.Append("\"stuck_events\":").Append(t.stuck_events).Append(',');
                    sb.Append("\"blocked_by\":\"").Append(EscapeJson(t.blocked_by)).Append("\",");
                    sb.Append("\"ground_gap_m\":").Append(t.ground_gap_m.ToString("F3")).Append(',');
                    sb.Append("\"mesh_collider_count\":").Append(t.mesh_collider_count).Append(',');
                    sb.Append("\"oob_detected\":").Append(t.oob_detected ? "true" : "false").Append(',');
                    sb.Append("\"interact_triggered\":").Append(t.interact_triggered ? "true" : "false").Append(',');
                    sb.Append("\"companion_followed\":").Append(t.companion_followed ? "true" : "false").Append(',');
                    sb.Append("\"visual_part_count\":").Append(t.visual_part_count).Append(',');
                    sb.Append("\"texture_bound\":").Append(t.texture_bound ? "true" : "false").Append(',');
                    sb.Append("\"cg_ready_count\":").Append(t.cg_ready_count).Append(',');
                    sb.Append("\"note\":\"").Append(EscapeJson(t.note)).Append("\"}");
                }
            }
            sb.Append("],\"runtime_exceptions\":[");
            if (runtimeExceptions != null)
            {
                for (int i = 0; i < runtimeExceptions.Count; i++)
                {
                    if (i > 0) sb.Append(',');
                    sb.Append('"').Append(EscapeJson(runtimeExceptions[i])).Append('"');
                }
            }
            sb.Append("],\"live_game_state\":{\"ready_cg_count\":").Append(ReadyCinematicCount).Append(",\"spawned_total\":").Append(SpawnedRecords != null ? SpawnedRecords.Count : 0).Append("}}");
            return sb.ToString();
        }

        private string BuildReActRequestJson(string msg, bool forceExecute)
        {
            string domainStr = currentTab == AgentDomainTab.QuestGen ? "quest_gen" : "map_edit";
            PlayerHFSM player = FindFirstObjectByType<PlayerHFSM>();
            Vector3 pp = player != null ? player.transform.position : Vector3.zero;

            var sb = new StringBuilder();
            sb.Append("{\"session_id\":\"").Append(EscapeJson(sessionId)).Append("\",");
            sb.Append("\"domain\":\"").Append(domainStr).Append("\",");
            sb.Append("\"message\":\"").Append(EscapeJson(msg)).Append("\",");
            sb.Append("\"force_execute\":").Append(forceExecute ? "true" : "false").Append(",");
            sb.Append("\"player_pos\":[").Append(pp.x.ToString("F2")).Append(',').Append(pp.y.ToString("F2")).Append(',').Append(pp.z.ToString("F2")).Append("],");
            sb.Append("\"anchors\":[");
            for (int i = 0; i < Pins.Count; i++)
            {
                SpatialPin p = Pins[i];
                if (i > 0) sb.Append(',');
                sb.Append("{\"id\":\"").Append(EscapeJson(p.Id)).Append("\",");
                sb.Append("\"source\":\"").Append(EscapeJson(p.Source)).Append("\",");
                sb.Append("\"label\":\"").Append(EscapeJson(p.Label)).Append("\",");
                sb.Append("\"hit_object\":\"").Append(EscapeJson(p.HitObject)).Append("\",");
                sb.Append("\"pos\":[").Append(p.Position.x.ToString("F3")).Append(',').Append(p.Position.y.ToString("F3")).Append(',').Append(p.Position.z.ToString("F3")).Append("],");
                sb.Append("\"normal\":[").Append(p.Normal.x.ToString("F2")).Append(',').Append(p.Normal.y.ToString("F2")).Append(',').Append(p.Normal.z.ToString("F2")).Append("]}");
            }
            sb.Append("],\"live_game_state\":{");
            QuestSystem qs = QuestSystem.Instance != null ? QuestSystem.Instance : FindFirstObjectByType<QuestSystem>();
            string activeQ = "";
            if (qs != null && qs.TryGetActiveQuest(out QuestDefinition qd))
            {
                activeQ = $"{qd.id} | {qd.title} | {qd.objective}";
            }
            sb.Append("\"active_quest\":\"").Append(EscapeJson(activeQ)).Append("\",");
            sb.Append("\"seal_broken\":").Append(qs != null && qs.IsSealBroken ? "true" : "false").Append(',');
            sb.Append("\"oddity_count\":").Append(qs != null ? qs.OddityCount : 0).Append(',');
            sb.Append("\"npcs\":[");
            NpcBubbleActor[] npcs = FindObjectsByType<NpcBubbleActor>(FindObjectsSortMode.None);
            int npcAdded = 0;
            foreach (NpcBubbleActor n in npcs)
            {
                if (n == null || npcAdded >= 12) break;
                if (npcAdded > 0) sb.Append(',');
                sb.Append("\"").Append(EscapeJson(n.DisplayNameSafe)).Append("\"");
                npcAdded++;
            }
            sb.Append("],\"nearby_and_key_objects\":[");
            int objAdded = 0;
            var seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Transform tr in FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (tr == null || objAdded >= 90) break;
                GameObject go = tr.gameObject;
                string gn = go.name;
                string low = gn.ToLowerInvariant();
                bool isKey = low.Contains("seal") || low.Contains("wall") || low.Contains("barrier") ||
                             low.Contains("boss") || low.Contains("scroll") || low.Contains("bell") ||
                             low.Contains("table") || low.Contains("boundary") || low.Contains("stele") ||
                             low.Contains("nanyang") || low.Contains("bao") || low.Contains("lib") ||
                             low.Contains("sign_") || low.Contains("pavilion") || low.Contains("monument") ||
                             low.Contains("forge") || low.Contains("npc") || low.Contains("gate");
                float dist = Vector3.Distance(pp, tr.position);
                if (!isKey && dist > 30f) continue;
                if (!seenNames.Add(gn)) continue;
                if (objAdded > 0) sb.Append(',');
                Vector3 gp = tr.position;
                sb.Append("{\"name\":\"").Append(EscapeJson(gn)).Append("\",\"active\":")
                  .Append(go.activeInHierarchy ? "true" : "false")
                  .Append(",\"pos\":[").Append(gp.x.ToString("F1")).Append(',').Append(gp.y.ToString("F1")).Append(',').Append(gp.z.ToString("F1")).Append("]}");
                objAdded++;
            }
            sb.Append("]}}");
            return sb.ToString();
        }

        private AgentPlanResponse BuildLocalFallbackPlan(string text)
        {
            string anchorId = Pins.Count > 0 ? Pins[Pins.Count - 1].Id : "";
            var act = new AgentActionSpec { anchor_id = anchorId, count = 1, color_hex = "#FF8C1A" };
            if (text.Contains("NPC") || text.Contains("老伯"))
            {
                act.type = "spawn_npc"; act.name = "卖橘老伯"; act.npc_title = "闵行奇人"; act.greeting = "少侠留步！";
            }
            else if (text.Contains("凉亭")) { act.type = "spawn_structure"; act.prefab_kind = "pavilion"; act.name = "宋韵凉亭"; }
            else if (text.Contains("灯笼")) { act.type = "spawn_prop"; act.prefab_kind = "lantern"; act.name = "宋韵宫灯"; }
            else { act.type = "spawn_prop"; act.prefab_kind = "orange"; act.name = "鲜橘"; }
            return new AgentPlanResponse { ok = true, actions = new List<AgentActionSpec> { act } };
        }

        private void AppendChat(string role, string title, string body)
        {
            chatMessages.Add(new AgentChatMessage { Role = role, Title = title, Body = body });
            if (chatMessages.Count > 60) chatMessages.RemoveAt(0);
            rightTraceScroll.y = 999999f;
        }

        private void ClearAllPins()
        {
            foreach (SpatialPin p in Pins)
            {
                if (p.MarkerVisual != null) Destroy(p.MarkerVisual);
                RemovePinTagFromPrompt(p.Id);
            }
            Pins.Clear();
            next3DIndex = 1;
            next2DIndex = 1;
            pinHeightOffset = 0f;
            statusBanner = "已清空全部 3D/2D 锚点。";
        }

        private void UndoLastSpawned()
        {
            if (SpawnedRecords.Count == 0)
            {
                statusBanner = "暂无可撤销的造物对象。";
                return;
            }
            var rec = SpawnedRecords[SpawnedRecords.Count - 1];
            SpawnedRecords.RemoveAt(SpawnedRecords.Count - 1);
            if (rec.Root != null) Destroy(rec.Root);
            statusBanner = $"已撤销最新造物：{rec.Name}";
        }

        private void TeleportToLatestArtifact()
        {
            PlayerHFSM player = FindFirstObjectByType<PlayerHFSM>();
            if (player == null || SpawnedRecords.Count == 0) return;
            var rec = SpawnedRecords[SpawnedRecords.Count - 1];
            if (rec.Root == null) return;
            Vector3 target = rec.Root.transform.position - player.transform.forward * 2.2f + Vector3.up * 0.5f;
            player.TeleportTo(target);
            GameMenuController.Instance.SetMode(GameOverlayMode.None);
        }

        private static string EscapeJson(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\r", "");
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
