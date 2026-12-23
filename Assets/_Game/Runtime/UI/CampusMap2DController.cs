using System.Collections.Generic;
using UnityEngine;

namespace YanyunSJTU.Runtime
{
    /// <summary>
    /// 《燕云十六声》风格交互式 2D 闵行校区地图（[M] 唤起 / 菜单进入）：
    ///   - 支持无级缩放（鼠标滚轮以光标为中心 1.0x~5.5x）与平滑拖拽平移（右键/中键拖拽，或放大后左键拖动）
    ///   - 探索克制式图层筛选：默认仅显示「核心地标/界碑」与「AI 锚点」，NPC、蹊跷竹简、残卷道具、3D 远景标牌均由玩家按需勾选
    ///   - 同时联动 3D 世界标牌显隐，保留开放世界探索感
    ///   - 支持两种模式：探索/轻功传送模式 & 2D 打点注入 Agent 模式（右键红点直接删除锚点）
    /// </summary>
    public class CampusMap2DController : MonoBehaviour
    {
        public static CampusMap2DController Instance { get; private set; }

        // 全局图层筛选开关（2D 地图与 3D 探索视野联动）
        public static bool ShowLandmarksAndSteles = true;   // 必显核心：地标与界碑
        public static bool ShowNpcsOnMap = false;           // 可选：NPC 位置（默认关，保留探索感）
        public static bool ShowOdditiesOnMap = false;       // 可选：蹊跷 / 竹简（默认关）
        public static bool ShowItemsAndCluesOnMap = false;  // 可选：残卷 / 道具 / 机关（默认关）
        public static bool ShowAgentPinsOnMap = true;       // 可选：AI 造物锚点
        public static bool ShowDistant3DLabels = false;     // 可选：3D 远景浮空文字牌（默认关，仅近处显示）

        // 实时从场景中读取真实建筑标牌（Sign_* / Guangming_Stadium 等），100% 与 2D 俯视图像素级精确对齐！
        private struct CampusBuildingMarker { public string Name; public Vector3 Position; }
        private readonly List<CampusBuildingMarker> cachedBuildings = new List<CampusBuildingMarker>();

        // 与 ForgeBridgeServer.RenderViewportJpeg("topdown") 完全一致的世界投影参数
        private const float CampusMapScale = 1.8f;
        private const float CenterX = -3f * CampusMapScale;      // -5.4
        private const float CenterZ = 117f * CampusMapScale;     // +210.6
        private const float HalfHeight = 104f * CampusMapScale;  // 187.2
        private const float HalfWidth = HalfHeight * (16f / 9f); // 332.8

        // 缩放与平移状态
        private float zoom = 1.0f;
        private const float MinZoom = 1.0f;
        private const float MaxZoom = 5.5f;
        private Vector2 panOffset = Vector2.zero; // 像素偏移（相对于居中）
        private bool isDraggingMap;
        private Vector2 dragStartMouse;
        private Vector2 dragLastMouse;
        private bool dragMovedSignificantly;

        private Texture2D mapTex;
        private Texture2D bgTex;
        private Texture2D cardTex;
        private Texture2D sidebarTex;
        private Texture2D goldTex;
        private Texture2D btnTex;
        private Texture2D btnActiveTex;
        private Texture2D playerDotTex;
        private Texture2D steleDotTex;
        private Texture2D npcDotTex;
        private Texture2D oddityDotTex;
        private Texture2D itemDotTex;
        private Texture2D pinDotTex;

        private bool pinForAgentMode;
        private string hoverInfo = "滚轮缩放细看 · 右键拖拽平移 · 左侧勾选想显示的标点图层";
        private readonly List<POIAnchor> cachedPois = new List<POIAnchor>();
        private readonly List<NpcBubbleActor> cachedNpcs = new List<NpcBubbleActor>();
        private readonly List<TextMesh> cached3DLabels = new List<TextMesh>();
        private float cacheRefreshTimer;
        private float labelCullTimer;

        private GUIStyle headerStyle;
        private GUIStyle btnStyle;
        private GUIStyle btnActiveStyle;
        private GUIStyle labelStyle;
        private GUIStyle poiLabelStyle;
        private GUIStyle footerStyle;
        private GUIStyle toggleStyle;

        public void SetPinForAgentMode(bool enabled)
        {
            pinForAgentMode = enabled;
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
            mapTex = Resources.Load<Texture2D>("Map/minhang_topdown");
            bgTex = MakeTex(new Color(0.03f, 0.04f, 0.07f, 0.92f));
            cardTex = MakeTex(new Color(0.07f, 0.09f, 0.13f, 0.98f));
            sidebarTex = MakeTex(new Color(0.09f, 0.12f, 0.17f, 0.96f));
            goldTex = MakeTex(new Color(0.86f, 0.71f, 0.36f, 0.95f));
            btnTex = MakeTex(new Color(0.14f, 0.18f, 0.25f, 0.96f));
            btnActiveTex = MakeTex(new Color(0.72f, 0.48f, 0.14f, 0.98f));
            playerDotTex = MakeTex(new Color(0.20f, 0.92f, 0.98f, 1f));
            steleDotTex = MakeTex(new Color(1.0f, 0.85f, 0.36f, 1f));
            npcDotTex = MakeTex(new Color(0.36f, 0.92f, 0.56f, 1f));
            oddityDotTex = MakeTex(new Color(0.76f, 0.56f, 1.0f, 1f));
            itemDotTex = MakeTex(new Color(1.0f, 0.62f, 0.24f, 1f));
            pinDotTex = MakeTex(new Color(1.0f, 0.32f, 0.22f, 1f));
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            // 3D 探索视野克制：默认隐藏远处 3D 浮空文字牌，靠近 26m 才显现（除非玩家主动勾选“显示全部3D远景标牌”）
            labelCullTimer -= Time.unscaledDeltaTime;
            if (labelCullTimer <= 0f)
            {
                labelCullTimer = 0.25f;
                Update3DWorldLabelVisibility();
            }
        }

        private void Update3DWorldLabelVisibility()
        {
            if (cached3DLabels.Count == 0)
            {
                TextMesh[] all = FindObjectsByType<TextMesh>(FindObjectsSortMode.None);
                foreach (TextMesh tm in all)
                {
                    if (tm != null && !tm.gameObject.name.StartsWith("ForgePin_"))
                    {
                        cached3DLabels.Add(tm);
                    }
                }
            }

            PlayerHFSM player = FindFirstObjectByType<PlayerHFSM>();
            Vector3 pPos = player != null ? player.transform.position : Vector3.zero;
            const float nearExploreRadiusSqr = 26f * 26f;

            for (int i = cached3DLabels.Count - 1; i >= 0; i--)
            {
                TextMesh tm = cached3DLabels[i];
                if (tm == null)
                {
                    cached3DLabels.RemoveAt(i);
                    continue;
                }
                MeshRenderer mr = tm.GetComponent<MeshRenderer>();
                if (mr == null) continue;

                if (ShowDistant3DLabels)
                {
                    mr.enabled = true;
                }
                else
                {
                    float sqr = (tm.transform.position - pPos).sqrMagnitude;
                    mr.enabled = sqr <= nearExploreRadiusSqr;
                }
            }
        }

        private void RefreshSceneCachesIfNeeded()
        {
            cacheRefreshTimer -= Time.unscaledDeltaTime;
            if (cacheRefreshTimer > 0f && cachedPois.Count > 0) return;
            cacheRefreshTimer = 2.0f;

            cachedPois.Clear();
            foreach (POIAnchor p in FindObjectsByType<POIAnchor>(FindObjectsSortMode.None))
            {
                if (p != null && !string.IsNullOrEmpty(p.DisplayName))
                {
                    cachedPois.Add(p);
                }
            }

            cachedNpcs.Clear();
            foreach (NpcBubbleActor n in FindObjectsByType<NpcBubbleActor>(FindObjectsSortMode.None))
            {
                if (n != null) cachedNpcs.Add(n);
            }

            // 动态扫描场景里的真实建筑标牌，确保 2D 地图上的每个建筑名 100% 落在真实建筑屋顶上
            cachedBuildings.Clear();
            foreach (TextMesh tm in FindObjectsByType<TextMesh>(FindObjectsSortMode.None))
            {
                if (tm == null || string.IsNullOrWhiteSpace(tm.text)) continue;
                string goName = tm.gameObject.name;
                if (!goName.StartsWith("Sign_") && !goName.Contains("Label")) continue;
                string clean = tm.text.Replace("\n", " ").Trim();
                // 去掉冗长的括号说明让舆图文字更清爽
                int parenIdx = clean.IndexOf('（');
                if (parenIdx > 2) clean = clean.Substring(0, parenIdx).Trim();
                cachedBuildings.Add(new CampusBuildingMarker { Name = clean, Position = tm.transform.position });
            }
            GameObject stadium = GameObject.Find("Guangming_Stadium");
            if (stadium != null)
            {
                cachedBuildings.Add(new CampusBuildingMarker { Name = "光明体育场", Position = stadium.transform.position });
            }
            GameObject mainLib = GameObject.Find("MainLibrary_Complex") ?? GameObject.Find("ZoneC_MainLibrary");
            if (mainLib != null)
            {
                bool hasMainLib = false;
                foreach (var b in cachedBuildings) if (b.Name.Contains("主馆")) { hasMainLib = true; break; }
                if (!hasMainLib)
                {
                    cachedBuildings.Add(new CampusBuildingMarker { Name = "图书馆主馆", Position = mainLib.transform.position });
                }
            }
        }

        private void EnsureStyles()
        {
            if (headerStyle != null) return;
            headerStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 20,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft,
                normal = { textColor = new Color(0.98f, 0.88f, 0.52f, 1f) }
            };
            btnStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = 13,
                fontStyle = FontStyle.Bold,
                normal = { background = btnTex, textColor = Color.white },
                hover = { background = btnActiveTex, textColor = Color.white }
            };
            btnActiveStyle = new GUIStyle(btnStyle)
            {
                normal = { background = btnActiveTex, textColor = Color.white }
            };
            labelStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 13,
                wordWrap = true,
                richText = true,
                normal = { textColor = new Color(0.88f, 0.92f, 0.96f, 1f) }
            };
            poiLabelStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 11,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                normal = { textColor = new Color(1.0f, 0.96f, 0.84f, 1f) }
            };
            footerStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 13,
                alignment = TextAnchor.MiddleLeft,
                normal = { textColor = new Color(0.68f, 0.92f, 0.82f, 1f) }
            };
            toggleStyle = new GUIStyle(GUI.skin.toggle)
            {
                fontSize = 13,
                normal = { textColor = new Color(0.92f, 0.94f, 0.96f, 1f) }
            };
        }

        private void OnGUI()
        {
            if (GameMenuController.Instance == null || GameMenuController.Instance.CurrentMode != GameOverlayMode.CampusMap2D)
            {
                isDraggingMap = false;
                return;
            }

            EnsureStyles();
            YanyunUiTheme.EnsureInitialized();
            RefreshSceneCachesIfNeeded();
            GUI.depth = -25;

            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), YanyunUiTheme.BackdropDim);

            float margin = 22f;
            Rect frame = new Rect(margin, margin, Screen.width - margin * 2f, Screen.height - margin * 2f);
            YanyunUiTheme.DrawCard(frame);

            // Top bar (clean HSR/Genshin nav bar)
            YanyunUiTheme.DrawSealHeader(frame.x + 22, frame.y + 10, 180, "闵行舆图");

            float btnY = frame.y + 12f;
            if (GUI.Button(new Rect(frame.x + 172, btnY, 118, 32), "探索 / 传送", pinForAgentMode ? YanyunUiTheme.BtnSecondaryStyle : YanyunUiTheme.BtnPrimaryStyle))
                pinForAgentMode = false;
            if (GUI.Button(new Rect(frame.x + 298, btnY, 134, 32), "2D 坐标打点", pinForAgentMode ? YanyunUiTheme.BtnPrimaryStyle : YanyunUiTheme.BtnSecondaryStyle))
                pinForAgentMode = true;
            if (GUI.Button(new Rect(frame.x + 440, btnY, 92, 32), "撤销锚点", YanyunUiTheme.BtnSecondaryStyle))
            {
                if (InGameAgentStudio.Instance != null) InGameAgentStudio.Instance.UndoLastPin();
            }

            // Zoom controls
            if (GUI.Button(new Rect(frame.x + 544, btnY, 32, 32), "+", YanyunUiTheme.BtnSecondaryStyle))
                AdjustZoom(0.5f, Vector2.zero, useCenter: true);
            if (GUI.Button(new Rect(frame.x + 580, btnY, 32, 32), "-", YanyunUiTheme.BtnSecondaryStyle))
                AdjustZoom(-0.5f, Vector2.zero, useCenter: true);
            if (GUI.Button(new Rect(frame.x + 616, btnY, 76, 32), $"{zoom:F1}x 重置", YanyunUiTheme.BtnSecondaryStyle))
            {
                zoom = 1.0f;
                panOffset = Vector2.zero;
            }

            if (GUI.Button(new Rect(frame.xMax - 266, btnY, 146, 32), "返回 AI 造物中台", YanyunUiTheme.BtnGoldStyle))
            {
                GameMenuController.Instance.OpenAgentStudio();
                return;
            }
            if (GUI.Button(new Rect(frame.xMax - 112, btnY, 90, 32), "关闭 [M]", YanyunUiTheme.BtnSecondaryStyle))
            {
                GameMenuController.Instance.SetMode(GameOverlayMode.None);
                return;
            }

            YanyunUiTheme.DrawHairline(frame.x + 16, frame.y + 49f, frame.width - 32f);

            // Left Layer Filter Sidebar (燕云风格可选图例)
            float sideW = 216f;
            float contentTop = frame.y + 58f;
            float contentH = frame.height - 100f;
            Rect sidebar = new Rect(frame.x + 14f, contentTop, sideW, contentH);
            YanyunUiTheme.DrawSubPanel(sidebar);
            DrawFilterSidebar(sidebar);

            // Viewport rect on the right of sidebar
            Rect viewport = new Rect(sidebar.xMax + 12f, contentTop, frame.xMax - sidebar.xMax - 26f, contentH);
            GUI.DrawTexture(new Rect(viewport.x - 1, viewport.y - 1, viewport.width + 2, viewport.height + 2), YanyunUiTheme.GoldHairline);

            // Compute base 16:9 size inside viewport, then apply zoom & pan
            float targetAspect = 16f / 9f;
            float baseW = viewport.width;
            float baseH = baseW / targetAspect;
            if (baseH > viewport.height)
            {
                baseH = viewport.height;
                baseW = baseH * targetAspect;
            }

            ClampPanOffset(baseW, baseH, viewport);
            float drawW = baseW * zoom;
            float drawH = baseH * zoom;
            Rect mapRectLocal = new Rect(
                (viewport.width - drawW) * 0.5f + panOffset.x,
                (viewport.height - drawH) * 0.5f + panOffset.y,
                drawW,
                drawH);

            // Handle mouse wheel zoom & drag inside viewport BEFORE clipped group
            HandleMapInput(viewport, mapRectLocal, baseW, baseH);

            // Clipped map drawing
            GUI.BeginGroup(viewport);
            GUI.DrawTexture(new Rect(0, 0, viewport.width, viewport.height), bgTex);
            if (mapTex != null)
            {
                GUI.DrawTexture(mapRectLocal, mapTex, ScaleMode.StretchToFill);
            }
            else
            {
                GUI.Box(mapRectLocal, "未找到 Resources/Map/minhang_topdown.jpg");
            }

            DrawFilteredMarkers(mapRectLocal, viewport);
            GUI.EndGroup();

            // Footer
            GUI.Label(new Rect(frame.x + 16, frame.yMax - 34, frame.width - 32, 24), hoverInfo, footerStyle);
        }

        private void DrawFilterSidebar(Rect r)
        {
            float x = r.x + 12f;
            float w = r.width - 24f;
            float y = r.y + 12f;

            GUI.Label(new Rect(x, y, w, 24f), "<b>🧭 舆图标点筛选</b>", labelStyle);
            y += 28f;
            GUI.Label(new Rect(x, y, w, 36f),
                "<color=#B2BEC3>默认仅显示核心地标/界碑，保留开放世界探索感，按需勾选：</color>", labelStyle);
            y += 42f;

            ShowLandmarksAndSteles = GUI.Toggle(new Rect(x, y, w, 24f), ShowLandmarksAndSteles, " 🟡 主要建筑 / 界碑（核心）", toggleStyle);
            y += 30f;
            ShowNpcsOnMap = GUI.Toggle(new Rect(x, y, w, 24f), ShowNpcsOnMap, " 🟢 NPC 人物位置", toggleStyle);
            y += 30f;
            ShowOdditiesOnMap = GUI.Toggle(new Rect(x, y, w, 24f), ShowOdditiesOnMap, " 🟣 蹊跷 / 南洋竹简", toggleStyle);
            y += 30f;
            ShowItemsAndCluesOnMap = GUI.Toggle(new Rect(x, y, w, 24f), ShowItemsAndCluesOnMap, " 🟠 残卷 / 道具 / 机关", toggleStyle);
            y += 30f;
            ShowAgentPinsOnMap = GUI.Toggle(new Rect(x, y, w, 24f), ShowAgentPinsOnMap, " 🔴 AI 造物锚点 [M#/P#]", toggleStyle);
            y += 36f;

            GUI.DrawTexture(new Rect(x, y, w, 1f), goldTex);
            y += 10f;
            GUI.Label(new Rect(x, y, w, 22f), "<b>👁 3D 实景探索视野</b>", labelStyle);
            y += 26f;
            bool next3D = GUI.Toggle(new Rect(x, y, w, 38f), ShowDistant3DLabels, " 显示全部 3D 远景牌匾\n（关闭时仅靠近显现）", toggleStyle);
            if (next3D != ShowDistant3DLabels)
            {
                ShowDistant3DLabels = next3D;
                Update3DWorldLabelVisibility();
            }
            y += 48f;

            GUI.DrawTexture(new Rect(x, y, w, 1f), goldTex);
            y += 10f;
            GUI.Label(new Rect(x, y, w, 110f),
                "<color=#FFEAA7><b>操作指南：</b></color>\n" +
                "• <b>滚轮</b>：放大/缩小细看\n" +
                "• <b>右键/中键拖动</b>：平移地图\n" +
                "• <b>左键点击</b>：传送或打 [M#] 点\n" +
                "• <b>右键红点</b>：删除 AI 锚点",
                labelStyle);
        }

        private void DrawFilteredMarkers(Rect mapRectLocal, Rect viewport)
        {
            // 0. 场景真实建筑地标（动态读取真实 Transform 坐标，100% 像素级精确对齐）
            if (ShowLandmarksAndSteles)
            {
                foreach (var b in cachedBuildings)
                {
                    Vector2 pt = WorldToMapPoint(b.Position, mapRectLocal);
                    if (pt.x < -60 || pt.x > viewport.width + 60 || pt.y < -30 || pt.y > viewport.height + 30) continue;
                    GUI.DrawTexture(new Rect(pt.x - 4, pt.y - 4, 8, 8), steleDotTex);
                    GUI.Label(new Rect(pt.x - 76, pt.y - 22, 152, 18), b.Name, poiLabelStyle);
                }
            }

            // 1. POIs filtered by category
            foreach (POIAnchor poi in cachedPois)
            {
                if (poi == null) continue;
                bool isSteleOrLandmark = poi.Type == POIType.BoundaryStele;
                bool isOddity = poi.Type == POIType.Oddity;
                bool isItemOrMechanism = poi.Type == POIType.Collectible || poi.Type == POIType.Interactable ||
                                         poi.Type == POIType.Seal || poi.Type == POIType.Bell;

                Texture2D dotTex = null;
                if (isSteleOrLandmark && ShowLandmarksAndSteles) dotTex = steleDotTex;
                else if (isOddity && ShowOdditiesOnMap) dotTex = oddityDotTex;
                else if (isItemOrMechanism && ShowItemsAndCluesOnMap) dotTex = itemDotTex;
                if (dotTex == null) continue;

                Vector2 pt = WorldToMapPoint(poi.transform.position, mapRectLocal);
                if (pt.x < -40 || pt.x > viewport.width + 40 || pt.y < -40 || pt.y > viewport.height + 40) continue;

                float sz = isSteleOrLandmark ? 11f : 8f;
                GUI.DrawTexture(new Rect(pt.x - sz * 0.5f, pt.y - sz * 0.5f, sz, sz), dotTex);
                if (isSteleOrLandmark || zoom >= 1.6f)
                {
                    GUI.Label(new Rect(pt.x - 66, pt.y - 22, 132, 18), poi.DisplayName, poiLabelStyle);
                }
            }

            // 2. NPCs (optional)
            if (ShowNpcsOnMap)
            {
                foreach (NpcBubbleActor npc in cachedNpcs)
                {
                    if (npc == null) continue;
                    Vector2 pt = WorldToMapPoint(npc.transform.position, mapRectLocal);
                    if (pt.x < -30 || pt.x > viewport.width + 30 || pt.y < -30 || pt.y > viewport.height + 30) continue;
                    GUI.DrawTexture(new Rect(pt.x - 5, pt.y - 5, 10, 10), npcDotTex);
                    GUI.Label(new Rect(pt.x - 54, pt.y - 20, 108, 18), npc.DisplayNameSafe, poiLabelStyle);
                }
            }

            // 3. Agent spatial anchors (both 3D P# and 2D M#)
            if (ShowAgentPinsOnMap && InGameAgentStudio.Instance != null)
            {
                foreach (SpatialPin pin in InGameAgentStudio.Instance.Pins)
                {
                    Vector2 pt = WorldToMapPoint(pin.Position, mapRectLocal);
                    if (pt.x < -30 || pt.x > viewport.width + 30 || pt.y < -30 || pt.y > viewport.height + 30) continue;
                    GUI.DrawTexture(new Rect(pt.x - 6, pt.y - 6, 12, 12), pinDotTex);
                    GUI.Label(new Rect(pt.x - 56, pt.y + 6, 112, 18), $"[{pin.Id}]", poiLabelStyle);
                }
            }

            // 4. Live Player (always visible)
            PlayerHFSM player = FindFirstObjectByType<PlayerHFSM>();
            if (player != null)
            {
                Vector2 pp = WorldToMapPoint(player.transform.position, mapRectLocal);
                GUI.DrawTexture(new Rect(pp.x - 7, pp.y - 7, 14, 14), playerDotTex);
                GUI.Label(new Rect(pp.x - 36, pp.y - 24, 72, 18), "★ 侠客", poiLabelStyle);
            }
        }

        private void HandleMapInput(Rect viewport, Rect mapRectLocal, float baseW, float baseH)
        {
            Event e = Event.current;
            if (!viewport.Contains(e.mousePosition) && !isDraggingMap) return;

            Vector2 localMouse = e.mousePosition - viewport.position;

            // Scroll wheel zoom anchored around cursor
            if (e.type == EventType.ScrollWheel && viewport.Contains(e.mousePosition))
            {
                float delta = -e.delta.y * 0.14f;
                AdjustZoom(delta, localMouse - new Vector2(viewport.width * 0.5f, viewport.height * 0.5f), useCenter: false);
                ClampPanOffset(baseW, baseH, viewport);
                e.Use();
                return;
            }

            // Drag start (Right / Middle button always pans; Left button pans when zoomed > 1.05 if dragged > 6px)
            if (e.type == EventType.MouseDown && viewport.Contains(e.mousePosition))
            {
                if (e.button == 1 || e.button == 2 || (e.button == 0 && zoom > 1.05f))
                {
                    isDraggingMap = true;
                    dragStartMouse = e.mousePosition;
                    dragLastMouse = e.mousePosition;
                    dragMovedSignificantly = false;
                }
            }
            else if (e.type == EventType.MouseDrag && isDraggingMap)
            {
                Vector2 step = e.mousePosition - dragLastMouse;
                dragLastMouse = e.mousePosition;
                if (Vector2.Distance(e.mousePosition, dragStartMouse) > 6f)
                {
                    dragMovedSignificantly = true;
                }
                panOffset += step;
                ClampPanOffset(baseW, baseH, viewport);
                e.Use();
                return;
            }
            else if (e.type == EventType.MouseUp && isDraggingMap)
            {
                bool wasDrag = dragMovedSignificantly;
                isDraggingMap = false;

                // Right click without drag -> delete pin under cursor
                if (e.button == 1 && !wasDrag && InGameAgentStudio.Instance != null)
                {
                    TryDeletePinAtLocalPos(localMouse, mapRectLocal);
                    e.Use();
                    return;
                }
                // Left click without drag (when zoomed) -> teleport or drop 2D pin
                if (e.button == 0 && !wasDrag && mapRectLocal.Contains(localMouse))
                {
                    ExecuteMapLeftClick(localMouse, mapRectLocal);
                    e.Use();
                    return;
                }
            }

            // Hover readout
            if (viewport.Contains(e.mousePosition) && mapRectLocal.Contains(localMouse))
            {
                Vector3 world = MapPointToWorld(localMouse, mapRectLocal);
                string nearest = FindNearestLandmarkName(world);
                string modeHint = pinForAgentMode
                    ? "左键打点 [M#] 注入 AI 提示词  |  滚轮放大细看  |  右键红点删锚点"
                    : "左键轻功传送  |  滚轮放大细看  |  右键拖拽平移";
                hoverInfo = $"缩放 {zoom:F1}x  |  坐标: ({world.x:F1}, {world.y:F1}, {world.z:F1})  |  附近: {nearest}  |  {modeHint}";

                // Unzoomed direct left click (since zoom <= 1.05 doesn't enter left-drag)
                if (e.type == EventType.MouseDown && e.button == 0 && zoom <= 1.05f)
                {
                    ExecuteMapLeftClick(localMouse, mapRectLocal);
                    e.Use();
                }
            }
        }

        private void ExecuteMapLeftClick(Vector2 localMouse, Rect mapRectLocal)
        {
            Vector3 world = MapPointToWorld(localMouse, mapRectLocal);
            string nearest = FindNearestLandmarkName(world);
            if (pinForAgentMode)
            {
                if (InGameAgentStudio.Instance != null)
                {
                    InGameAgentStudio.Instance.Add2DMapPin(world, nearest);
                }
            }
            else
            {
                PlayerHFSM player = FindFirstObjectByType<PlayerHFSM>();
                if (player != null)
                {
                    player.TeleportTo(world + Vector3.up * 1.2f);
                    if (UIManager.Instance != null)
                    {
                        UIManager.Instance.ShowToast($"已轻功传送至 {nearest} ({world.x:F0}, {world.z:F0})", 3f);
                    }
                    GameMenuController.Instance.SetMode(GameOverlayMode.None);
                }
            }
        }

        private void TryDeletePinAtLocalPos(Vector2 localMouse, Rect mapRectLocal)
        {
            SpatialPin hitPin = null;
            float bestPx = 24f;
            foreach (SpatialPin pin in InGameAgentStudio.Instance.Pins)
            {
                Vector2 pt = WorldToMapPoint(pin.Position, mapRectLocal);
                float d = Vector2.Distance(localMouse, pt);
                if (d < bestPx)
                {
                    bestPx = d;
                    hitPin = pin;
                }
            }
            if (hitPin != null)
            {
                InGameAgentStudio.Instance.RemovePin(hitPin);
            }
        }

        private void AdjustZoom(float delta, Vector2 cursorOffsetFromCenter, bool useCenter)
        {
            float prev = zoom;
            zoom = Mathf.Clamp(zoom + delta, MinZoom, MaxZoom);
            if (Mathf.Approximately(prev, zoom)) return;

            float ratio = zoom / prev;
            if (!useCenter)
            {
                panOffset = cursorOffsetFromCenter - (cursorOffsetFromCenter - panOffset) * ratio;
            }
            else
            {
                panOffset *= ratio;
            }
        }

        private void ClampPanOffset(float baseW, float baseH, Rect viewport)
        {
            float maxPanX = Mathf.Max(0f, (baseW * zoom - viewport.width) * 0.5f + 60f);
            float maxPanY = Mathf.Max(0f, (baseH * zoom - viewport.height) * 0.5f + 60f);
            if (zoom <= 1.01f)
            {
                panOffset = Vector2.zero;
            }
            else
            {
                panOffset.x = Mathf.Clamp(panOffset.x, -maxPanX, maxPanX);
                panOffset.y = Mathf.Clamp(panOffset.y, -maxPanY, maxPanY);
            }
        }

        private static Vector2 WorldToMapPoint(Vector3 worldPos, Rect mapRect)
        {
            float u = 0.5f + (worldPos.x - CenterX) / (2f * HalfWidth);
            float v = 0.5f + (worldPos.z - CenterZ) / (2f * HalfHeight);
            float px = mapRect.x + u * mapRect.width;
            float py = mapRect.y + (1f - v) * mapRect.height;
            return new Vector2(px, py);
        }

        private static Vector3 MapPointToWorld(Vector2 localPos, Rect mapRect)
        {
            float u = Mathf.Clamp01((localPos.x - mapRect.x) / mapRect.width);
            float v = Mathf.Clamp01(1f - (localPos.y - mapRect.y) / mapRect.height);
            float wx = CenterX + (u - 0.5f) * 2f * HalfWidth;
            float wz = CenterZ + (v - 0.5f) * 2f * HalfHeight;
            float wy = SampleGroundY(wx, wz);
            return new Vector3(wx, wy, wz);
        }

        public static float SampleGroundY(float wx, float wz)
        {
            return SampleGroundYIgnoring(wx, wz, null);
        }

        /// <summary>向下射线采样真实地面高度，自动忽略指定物体自身、玩家与 NPC 胶囊体，防止打到自己头顶导致 +1.8m 悬空。</summary>
        public static float SampleGroundYIgnoring(float wx, float wz, Transform ignoreRoot)
        {
            RaycastHit[] hits = Physics.RaycastAll(new Vector3(wx, 120f, wz), Vector3.down, 160f, ~0, QueryTriggerInteraction.Ignore);
            float bestY = float.MinValue;
            bool found = false;
            foreach (RaycastHit h in hits)
            {
                if (h.collider == null) continue;
                Transform tr = h.collider.transform;
                if (ignoreRoot != null && (tr == ignoreRoot || tr.IsChildOf(ignoreRoot))) continue;
                if (tr.GetComponentInParent<PlayerHFSM>() != null) continue;
                if (tr.GetComponentInParent<NpcBubbleActor>() != null) continue;
                if (h.point.y > bestY)
                {
                    bestY = h.point.y;
                    found = true;
                }
            }
            return found ? bestY : 0f;
        }

        private string FindNearestLandmarkName(Vector3 worldPos)
        {
            string bestName = "闵行校区广场";
            float bestDist = float.MaxValue;
            foreach (POIAnchor poi in cachedPois)
            {
                if (poi == null) continue;
                float d = Vector3.Distance(worldPos, poi.transform.position);
                if (d < bestDist)
                {
                    bestDist = d;
                    bestName = poi.DisplayName;
                }
            }
            return bestDist < 85f ? bestName + "附近" : bestName;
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
