using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace YanyunSJTU.Runtime
{
    /// <summary>
    /// 商业级 UGUI 框架核心管理器：
    ///   1. 严格动静分离三层 Canvas：
    ///      - Canvas_HUD_Static  (Order 10): 静态背景板/金边装饰/键位说明（构建后零 Rebuild）
    ///      - Canvas_HUD_Dynamic (Order 20): 高频变化数值（气血/体力条、罗盘、任务追踪、交互提示、字幕）
    ///      - Canvas_Popup_Stack (Order 40): 栈式弹窗层（PushPanel / PopPanel，支持 ESC 退栈）
    ///   2. 统一 CanvasScaler (1920x1080 ScaleWithScreenSize)，自适应任意分辨率。
    ///   3. 脏检查更新策略（内容未变不写 Text.text，避免无意义 Canvas Rebuild 与字符串 GC）。
    /// </summary>
    public class UIManager : MonoBehaviour
    {
        public static UIManager Instance { get; private set; }

        public Canvas StaticCanvas { get; private set; }
        public Canvas DynamicCanvas { get; private set; }
        public Canvas PopupCanvas { get; private set; }

        public Font DefaultFont { get; private set; }

        private readonly Stack<PanelEntry> popupStack = new Stack<PanelEntry>(8);
        private struct PanelEntry
        {
            public string Id;
            public GameObject Root;
        }

        private GameObject interactPromptGo;
        private Text interactPromptText;
        private string lastInteractText = string.Empty;

        private GameObject toastGo;
        private Text toastText;
        private float toastTimer;

        public int PopupStackDepth => popupStack.Count;
        public string TopPopupId => popupStack.Count > 0 ? popupStack.Peek().Id : string.Empty;

        public static UIManager EnsureInstance()
        {
            if (Instance != null) return Instance;
            UIManager existing = FindFirstObjectByType<UIManager>();
            if (existing != null)
            {
                Instance = existing;
                return existing;
            }
            GameObject go = new GameObject("System_UIManager");
            Instance = go.AddComponent<UIManager>();
            return Instance;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            DefaultFont = Font.CreateDynamicFontFromOSFont(
                new[] { "Microsoft YaHei", "Microsoft YaHei UI", "PingFang SC", "SimHei", "Arial" }, 28);
            if (DefaultFont == null)
            {
                DefaultFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            }

            StaticCanvas = CreateLayerCanvas("Canvas_HUD_Static", 10, withRaycaster: false);
            DynamicCanvas = CreateLayerCanvas("Canvas_HUD_Dynamic", 20, withRaycaster: false);
            PopupCanvas = CreateLayerCanvas("Canvas_Popup_Stack", 40, withRaycaster: true);

            BuildSharedDynamicWidgets();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            if (toastTimer > 0f)
            {
                toastTimer -= Time.unscaledDeltaTime;
                if (toastTimer <= 0f && toastGo != null)
                {
                    toastGo.SetActive(false);
                }
            }
        }

        private Canvas CreateLayerCanvas(string layerName, int sortOrder, bool withRaycaster)
        {
            GameObject go = new GameObject(layerName);
            go.transform.SetParent(transform, false);

            Canvas canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = sortOrder;
            canvas.pixelPerfect = false;

            CanvasScaler scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            if (withRaycaster)
            {
                go.AddComponent<GraphicRaycaster>();
            }
            return canvas;
        }

        private void BuildSharedDynamicWidgets()
        {
            // 底部居中交互提示条 [E] 交互：xxx（高对比大号醒目字体）
            interactPromptGo = CreatePanel(
                DynamicCanvas.transform,
                "InteractPrompt",
                new Vector2(0.5f, 0f),
                new Vector2(0.5f, 0f),
                new Vector2(0f, 126f),
                new Vector2(540f, 60f),
                new Color(0.04f, 0.06f, 0.09f, 0.92f),
                new Color(0.95f, 0.80f, 0.42f, 0.98f));
            interactPromptText = CreateText(
                interactPromptGo.transform,
                "PromptLabel",
                string.Empty,
                26,
                FontStyle.Bold,
                TextAnchor.MiddleCenter,
                new Color(1.0f, 0.93f, 0.56f, 1f));
            StretchFull(interactPromptText.rectTransform, 14f, 4f);
            interactPromptGo.SetActive(false);

            // 底部居中剧情/系统横幅 Toast（高对比大号醒目字体）
            toastGo = CreatePanel(
                DynamicCanvas.transform,
                "ToastBanner",
                new Vector2(0.5f, 0f),
                new Vector2(0.5f, 0f),
                new Vector2(0f, 198f),
                new Vector2(960f, 68f),
                new Color(0.04f, 0.06f, 0.09f, 0.92f),
                new Color(0.95f, 0.80f, 0.42f, 0.98f));
            toastText = CreateText(
                toastGo.transform,
                "ToastLabel",
                string.Empty,
                24,
                FontStyle.Bold,
                TextAnchor.MiddleCenter,
                new Color(1.0f, 0.96f, 0.86f, 1f));
            StretchFull(toastText.rectTransform, 18f, 8f);
            toastGo.SetActive(false);
        }

        public void SetInteractPrompt(string text)
        {
            if (interactPromptGo == null || interactPromptText == null) return;
            string safe = text ?? string.Empty;
            if (safe == lastInteractText) return;
            lastInteractText = safe;

            if (string.IsNullOrEmpty(safe))
            {
                interactPromptGo.SetActive(false);
            }
            else
            {
                interactPromptText.text = safe;
                interactPromptGo.SetActive(true);
            }
        }

        public void ShowToast(string message, float duration = 4.5f)
        {
            if (toastGo == null || toastText == null || string.IsNullOrEmpty(message)) return;
            toastText.text = message;
            toastGo.SetActive(true);
            toastTimer = Mathf.Max(0.5f, duration);
        }

        public void SetHudVisible(bool visible)
        {
            if (StaticCanvas != null) StaticCanvas.enabled = visible;
            if (DynamicCanvas != null) DynamicCanvas.enabled = visible;
        }

        /// <summary>
        /// 栈式弹窗入栈：新面板挂载至 PopupCanvas 并置顶显示，前一个栈顶面板自动暂停显隐。
        /// </summary>
        public void PushPanel(string panelId, GameObject panelRoot)
        {
            if (panelRoot == null) return;
            if (popupStack.Count > 0 && popupStack.Peek().Root != null)
            {
                popupStack.Peek().Root.SetActive(false);
            }
            panelRoot.transform.SetParent(PopupCanvas.transform, false);
            panelRoot.SetActive(true);
            popupStack.Push(new PanelEntry { Id = panelId, Root = panelRoot });
            AudioManager.Instance?.PlayUiClick();
        }

        /// <summary>
        /// 栈式弹窗退栈：关闭当前栈顶并恢复上一层弹窗。
        /// </summary>
        public bool PopPanel()
        {
            if (popupStack.Count == 0) return false;
            PanelEntry top = popupStack.Pop();
            if (top.Root != null) top.Root.SetActive(false);
            if (popupStack.Count > 0 && popupStack.Peek().Root != null)
            {
                popupStack.Peek().Root.SetActive(true);
            }
            AudioManager.Instance?.PlayUiClick();
            return true;
        }

        // === UGUI 工厂辅助方法 ===

        public GameObject CreatePanel(
            Transform parent,
            string name,
            Vector2 anchorMin,
            Vector2 anchorMax,
            Vector2 anchoredPos,
            Vector2 sizeDelta,
            Color bgColor,
            Color borderColor)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = anchorMin;
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = sizeDelta;

            Image bg = go.AddComponent<Image>();
            bg.color = bgColor;
            bg.raycastTarget = false;

            Outline outline = go.AddComponent<Outline>();
            outline.effectColor = borderColor;
            outline.effectDistance = new Vector2(1.5f, -1.5f);
            return go;
        }

        public Text CreateText(
            Transform parent,
            string name,
            string content,
            int fontSize,
            FontStyle style,
            TextAnchor align,
            Color color)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<RectTransform>();
            Text txt = go.AddComponent<Text>();
            txt.font = DefaultFont;
            txt.text = content;
            txt.fontSize = fontSize;
            txt.fontStyle = style;
            txt.alignment = align;
            txt.color = color;
            txt.raycastTarget = false;
            txt.horizontalOverflow = HorizontalWrapMode.Wrap;
            txt.verticalOverflow = VerticalWrapMode.Overflow;

            // 统一增加高对比度深墨描边与投影，确保任何光照/背景下文字都清晰锐利
            Outline textOutline = go.AddComponent<Outline>();
            textOutline.effectColor = new Color(0.02f, 0.03f, 0.05f, 0.92f);
            textOutline.effectDistance = new Vector2(1.4f, -1.4f);

            Shadow textShadow = go.AddComponent<Shadow>();
            textShadow.effectColor = new Color(0f, 0f, 0f, 0.80f);
            textShadow.effectDistance = new Vector2(2f, -2f);
            return txt;
        }

        public Image CreateFillBar(
            Transform parent,
            string name,
            Vector2 anchoredPos,
            Vector2 size,
            Color bgColor,
            Color fillColor)
        {
            GameObject bgGo = new GameObject(name + "_Bg");
            bgGo.transform.SetParent(parent, false);
            RectTransform bgRt = bgGo.AddComponent<RectTransform>();
            bgRt.anchorMin = new Vector2(0f, 1f);
            bgRt.anchorMax = new Vector2(0f, 1f);
            bgRt.pivot = new Vector2(0f, 1f);
            bgRt.anchoredPosition = anchoredPos;
            bgRt.sizeDelta = size;
            Image bgImg = bgGo.AddComponent<Image>();
            bgImg.color = bgColor;
            bgImg.raycastTarget = false;

            GameObject fillGo = new GameObject(name + "_Fill");
            fillGo.transform.SetParent(bgGo.transform, false);
            RectTransform fillRt = fillGo.AddComponent<RectTransform>();
            fillRt.anchorMin = Vector2.zero;
            fillRt.anchorMax = Vector2.one;
            fillRt.offsetMin = Vector2.zero;
            fillRt.offsetMax = Vector2.zero;
            fillRt.pivot = new Vector2(0f, 0.5f);

            Image fillImg = fillGo.AddComponent<Image>();
            fillImg.color = fillColor;
            fillImg.raycastTarget = false;
            return fillImg;
        }

        public static void StretchFull(RectTransform rt, float padX = 8f, float padY = 4f)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(padX, padY);
            rt.offsetMax = new Vector2(-padX, -padY);
        }
    }
}
