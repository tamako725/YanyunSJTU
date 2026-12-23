using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace YanyunSJTU.Runtime
{
    [Serializable]
    public class CutsceneBeat
    {
        public string cgResourceName; // null/empty = pure black screen narration
        public string cgFilePath;     // optional absolute disk path for runtime AI-synthesized CG
        public string speaker;
        public string subtitle;
        public float duration;
        public float zoomStart;
        public float zoomEnd;
        public Vector2 panStart;
        public Vector2 panEnd;
    }

    [Serializable]
    public class LoreScrollEntry
    {
        public string id;
        public string title;
        public string sealText;
        public string subtitle;
        public string body;
    }

    [Serializable]
    public class DialogueChoice
    {
        public string optionText;
        public string replySpeaker;
        public string replyLine;
        public string triggerQuestEvent; // optional
    }

    [Serializable]
    public class NpcDialogueScript
    {
        public string npcId;
        public string speakerName;
        public string speakerTitle;
        public string greetingLine;
        public List<DialogueChoice> choices = new List<DialogueChoice>();
    }

    /// <summary>
    /// v3.0 核心叙事导演系统：
    /// 1) 电影级水墨卷轴过场动画（开场/包图密室/终章敲钟：AI CG + Ken Burns 缓慢推镜 + 飘落金叶微粒 + 黑屏旁白 + 逐字电影字幕）
    /// 2) 拾取古籍/残卷/密信自动弹出宣纸卷轴阅读界面 + [L] 键随时打开《南洋奇闻图鉴》
    /// 3) NPC 交互式分支对话面板（带角色头衔、逐字台词、1/2/3 多选项分支回复）
    /// 4) 全局电影字幕队列（探索地标、进入室内、触发机关、御风轻功、Boss 放招实时播报台词）
    /// </summary>
    public class NarrativeDirector : MonoBehaviour
    {
        public static NarrativeDirector Instance { get; private set; }

        public bool IsCutscenePlaying => cutsceneQueue.Count > 0;
        public bool IsScrollOpen => activeScroll != null;
        public bool IsDialogueOpen => activeDialogue != null;
        public bool IsCodexOpen => codexOpen;
        public bool IsModalBlockingInput => IsCutscenePlaying || IsScrollOpen || IsDialogueOpen || IsCodexOpen;

        // Cutscene state
        private readonly Queue<CutsceneBeat> cutsceneQueue = new Queue<CutsceneBeat>();
        private CutsceneBeat currentBeat;
        private float beatElapsed;
        private Texture2D currentCgTex;
        private readonly List<Vector3> floatingMotes = new List<Vector3>();

        // Lore scroll reader state
        private readonly Dictionary<string, LoreScrollEntry> loreLibrary = new Dictionary<string, LoreScrollEntry>();
        private readonly List<string> unlockedLoreIds = new List<string>();
        private LoreScrollEntry activeScroll;
        private float scrollOpenElapsed;
        private bool codexOpen;
        private int codexSelectedIndex;

        // NPC Dialogue state
        private readonly Dictionary<string, NpcDialogueScript> npcScripts = new Dictionary<string, NpcDialogueScript>();
        private NpcDialogueScript activeDialogue;
        private string dialogueCurrentSpeaker;
        private string dialogueCurrentLine;
        private float dialogueTypingElapsed;
        private bool dialogueShowingReply;
        private readonly HashSet<string> talkedNpcs = new HashSet<string>();

        // Movie subtitle queue
        private struct SubtitleEntry { public string speaker; public string text; public float duration; }
        private readonly Queue<SubtitleEntry> subtitleQueue = new Queue<SubtitleEntry>();
        private SubtitleEntry activeSubtitle;
        private float subtitleTimer;

        // Cached GUI textures
        private Texture2D blackTex;
        private Texture2D darkPanelTex;
        private Texture2D paperTex;
        private Texture2D goldTex;
        private Texture2D crimsonTex;
        private Texture2D moteTex;

        private void Awake()
        {
            Instance = this;
            blackTex = MakeTex(Color.black);
            darkPanelTex = MakeTex(new Color(0.05f, 0.06f, 0.09f, 0.88f));
            paperTex = MakeTex(new Color(0.95f, 0.91f, 0.82f, 0.97f));
            goldTex = MakeTex(new Color(0.84f, 0.68f, 0.34f, 0.95f));
            crimsonTex = MakeTex(new Color(0.68f, 0.16f, 0.14f, 0.95f));
            moteTex = MakeTex(new Color(1.0f, 0.88f, 0.52f, 0.72f));

            var rng = new System.Random(2026);
            for (int i = 0; i < 36; i++)
            {
                floatingMotes.Add(new Vector3((float)rng.NextDouble(), (float)rng.NextDouble(), 0.4f + (float)rng.NextDouble() * 0.9f));
            }

            RegisterDefaultLoreAndDialogues();
        }

        private void OnEnable()
        {
            EventBus.Subscribe<POIInteractedEvent>(OnPoiInteracted);
            EventBus.Subscribe<BellRungEvent>(OnBellRung);
            EventBus.Subscribe<SealBrokenEvent>(OnSealBroken);
        }

        private void OnDisable()
        {
            EventBus.Unsubscribe<POIInteractedEvent>(OnPoiInteracted);
            EventBus.Unsubscribe<BellRungEvent>(OnBellRung);
            EventBus.Unsubscribe<SealBrokenEvent>(OnSealBroken);
            if (Instance == this) Instance = null;
        }

        private void Start()
        {
            // 非无头自动测试时，开场直接播放水墨卷轴开场动画 + 黑屏旁白！
            if (!Application.isBatchMode)
            {
                PlayOpeningCutscene();
            }
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;

            // 1. Cutscene playback
            if (currentBeat != null)
            {
                beatElapsed += dt;
                bool advance = beatElapsed >= currentBeat.duration;
                if (Keyboard.current != null)
                {
                    if (Keyboard.current.escapeKey.wasPressedThisFrame)
                    {
                        SkipCutscene();
                        return;
                    }
                    if (beatElapsed > 0.35f && (Keyboard.current.spaceKey.wasPressedThisFrame || Keyboard.current.enterKey.wasPressedThisFrame))
                    {
                        advance = true;
                    }
                }
                if (Mouse.current != null && beatElapsed > 0.35f && Mouse.current.leftButton.wasPressedThisFrame)
                {
                    advance = true;
                }
                if (advance) AdvanceCutsceneBeat();
                return;
            }

            // 2. Lore Scroll Reader input (0.28s debounce so [E] pickup doesn't immediately close it)
            if (activeScroll != null)
            {
                scrollOpenElapsed += dt;
                if (scrollOpenElapsed > 0.28f && Keyboard.current != null &&
                    (Keyboard.current.escapeKey.wasPressedThisFrame || Keyboard.current.spaceKey.wasPressedThisFrame || Keyboard.current.eKey.wasPressedThisFrame))
                {
                    activeScroll = null;
                }
                return;
            }

            // 3. NPC Dialogue input (instant-complete text on Space/Click, fast typing!)
            if (activeDialogue != null)
            {
                dialogueTypingElapsed += dt;
                if (Keyboard.current != null)
                {
                    if (Keyboard.current.escapeKey.wasPressedThisFrame)
                    {
                        CloseDialogue();
                        return;
                    }
                    if (dialogueShowingReply && (Keyboard.current.spaceKey.wasPressedThisFrame || Keyboard.current.eKey.wasPressedThisFrame || Keyboard.current.enterKey.wasPressedThisFrame))
                    {
                        CloseDialogue();
                        return;
                    }
                    if (!dialogueShowingReply)
                    {
                        if (Keyboard.current.digit1Key.wasPressedThisFrame && activeDialogue.choices.Count >= 1) SelectDialogueChoice(0);
                        else if (Keyboard.current.digit2Key.wasPressedThisFrame && activeDialogue.choices.Count >= 2) SelectDialogueChoice(1);
                        else if (Keyboard.current.digit3Key.wasPressedThisFrame && activeDialogue.choices.Count >= 3) SelectDialogueChoice(2);
                    }
                }
                return;
            }

            // 4. Codex toggle [L]
            if (Keyboard.current != null && Keyboard.current.lKey.wasPressedThisFrame)
            {
                codexOpen = !codexOpen;
                if (codexOpen)
                {
                    Cursor.lockState = CursorLockMode.None;
                    Cursor.visible = true;
                }
            }
            if (codexOpen && Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                codexOpen = false;
            }

            // 5. Subtitle queue
            if (subtitleTimer > 0f)
            {
                subtitleTimer -= dt;
                if (subtitleTimer <= 0f && subtitleQueue.Count > 0)
                {
                    activeSubtitle = subtitleQueue.Dequeue();
                    subtitleTimer = activeSubtitle.duration;
                }
            }
            else if (subtitleQueue.Count > 0)
            {
                activeSubtitle = subtitleQueue.Dequeue();
                subtitleTimer = activeSubtitle.duration;
            }
        }

        // ==================== PUBLIC API ====================

        public void ToggleCodexExternal()
        {
            codexOpen = !codexOpen;
            if (codexOpen)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
        }

        public void RegisterLoreEntry(LoreScrollEntry entry)
        {
            if (entry == null || string.IsNullOrEmpty(entry.id)) return;
            loreLibrary[entry.id] = entry;
            if (!unlockedLoreIds.Contains(entry.id)) unlockedLoreIds.Add(entry.id);
        }

        public void RegisterNpcScript(NpcDialogueScript script)
        {
            if (script == null || string.IsNullOrEmpty(script.npcId)) return;
            npcScripts[script.npcId] = script;
        }

        public void ShowSubtitle(string speaker, string text, float duration = 4.2f)
        {
            if (string.IsNullOrEmpty(text)) return;
            subtitleQueue.Enqueue(new SubtitleEntry { speaker = speaker, text = text, duration = duration });
        }

        public void PlayCutscene(params CutsceneBeat[] beats)
        {
            if (Application.isBatchMode || beats == null || beats.Length == 0) return;
            cutsceneQueue.Clear();
            foreach (var b in beats) cutsceneQueue.Enqueue(b);
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            AdvanceCutsceneBeat();
        }

        public void OpenLoreScroll(string loreId)
        {
            if (!loreLibrary.TryGetValue(loreId, out LoreScrollEntry entry)) return;
            if (!unlockedLoreIds.Contains(loreId)) unlockedLoreIds.Add(loreId);
            if (Application.isBatchMode) return;
            activeScroll = entry;
            scrollOpenElapsed = 0f;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        public void StartNpcDialogue(string npcId, string fallbackName, string fallbackLine)
        {
            talkedNpcs.Add(npcId);
            if (!npcScripts.TryGetValue(npcId, out NpcDialogueScript script))
            {
                script = new NpcDialogueScript
                {
                    npcId = npcId,
                    speakerName = fallbackName,
                    speakerTitle = "南洋学人",
                    greetingLine = fallbackLine,
                    choices = new List<DialogueChoice>
                    {
                        new DialogueChoice { optionText = "多谢前辈指点，告辞。", replySpeaker = fallbackName, replyLine = "江湖路远，东川风紧，少侠多保重。" }
                    }
                };
            }
            if (Application.isBatchMode)
            {
                ShowSubtitle(script.speakerName, script.greetingLine, 3f);
                return;
            }
            activeDialogue = script;
            dialogueCurrentSpeaker = $"{script.speakerName} · {script.speakerTitle}";
            dialogueCurrentLine = script.greetingLine;
            dialogueTypingElapsed = 0f;
            dialogueShowingReply = false;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        public void PlayOpeningCutscene()
        {
            PlayCutscene(
                new CutsceneBeat
                {
                    cgResourceName = null,
                    speaker = "旁白 · 前尘旧事",
                    subtitle = "三年前，你与大师兄「顾清源」同拜于交大镇阁剑尊「微积散人」门下。三月前，大师兄为赴江南治水与师尊决裂，临行前将半枚南洋玉佩托付于你。",
                    duration = 4.5f
                },
                new CutsceneBeat
                {
                    cgResourceName = "Cutscenes/CG_Opening_Siyuan",
                    speaker = "师姐 · 沈清音（急信传音）",
                    subtitle = "「师弟速归！师尊误以为清源师兄已殒命洪峰，心魔大发，以天元赤墨剑阵封锁图书馆主馆顶楼，敲断思源古钟，令大雾锁死整个闵行！」",
                    duration = 4.8f,
                    zoomStart = 1.00f, zoomEnd = 1.10f,
                    panStart = new Vector2(0f, 0f), panEnd = new Vector2(-18f, -10f)
                },
                new CutsceneBeat
                {
                    cgResourceName = "Cutscenes/CG_Opening_Siyuan",
                    speaker = "青衫侠客（你）",
                    subtitle = "大师兄临走前曾密留两卷亲笔手札于校园之中！唯有寻回《残卷一·湖畔手札》与《残卷二·天元反证》，方能破除师尊心魔剑阵，证明师兄尚在人间！",
                    duration = 4.8f,
                    zoomStart = 1.10f, zoomEnd = 1.18f,
                    panStart = new Vector2(-18f, -10f), panEnd = new Vector2(14f, -16f)
                }
            );
        }

        public void PlayBaoLibSecretCutscene()
        {
            PlayCutscene(
                new CutsceneBeat
                {
                    cgResourceName = "Cutscenes/CG_BaoLib_Secret",
                    speaker = "旁白",
                    subtitle = "推开包玉刚图书馆古籍大厅的重门，千百盏长明宫灯次第亮起，书香与墨气扑面而来。",
                    duration = 4.8f,
                    zoomStart = 1.00f, zoomEnd = 1.12f,
                    panStart = Vector2.zero, panEnd = new Vector2(0f, -14f)
                },
                new CutsceneBeat
                {
                    cgResourceName = "Cutscenes/CG_BaoLib_Secret",
                    speaker = "青衫侠客（你）",
                    subtitle = "好宏伟的藏书穹顶！这里定藏着顾清源留下的线索，不妨在书架之间仔细探查一番。",
                    duration = 4.5f,
                    zoomStart = 1.12f, zoomEnd = 1.04f,
                    panStart = new Vector2(0f, -14f), panEnd = new Vector2(12f, 0f)
                }
            );
        }

        private void AdvanceCutsceneBeat()
        {
            if (cutsceneQueue.Count == 0)
            {
                currentBeat = null;
                currentCgTex = null;
                return;
            }
            currentBeat = cutsceneQueue.Dequeue();
            beatElapsed = 0f;
            currentCgTex = null;

            if (!string.IsNullOrEmpty(currentBeat.cgFilePath) && System.IO.File.Exists(currentBeat.cgFilePath))
            {
                try
                {
                    byte[] bytes = System.IO.File.ReadAllBytes(currentBeat.cgFilePath);
                    Texture2D tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    if (tex.LoadImage(bytes))
                    {
                        currentCgTex = tex;
                    }
                }
                catch { }
            }
            if (currentCgTex == null && !string.IsNullOrEmpty(currentBeat.cgResourceName))
            {
                currentCgTex = Resources.Load<Texture2D>(currentBeat.cgResourceName);
            }
        }

        private void SkipCutscene()
        {
            cutsceneQueue.Clear();
            currentBeat = null;
            currentCgTex = null;
            ShowSubtitle("师姐 · 沈清音", "师弟莫急，先来前方找我 [E] 商议如何寻回清源师兄的两卷残卷！", 5.0f);
        }

        private void SelectDialogueChoice(int idx)
        {
            if (activeDialogue == null || idx < 0 || idx >= activeDialogue.choices.Count) return;
            DialogueChoice c = activeDialogue.choices[idx];
            dialogueCurrentSpeaker = c.replySpeaker;
            dialogueCurrentLine = c.replyLine;
            dialogueTypingElapsed = 0f;
            dialogueShowingReply = true;

            if (!string.IsNullOrEmpty(c.triggerQuestEvent))
            {
                ShowSubtitle("江湖传闻", c.triggerQuestEvent, 5.0f);
            }
        }

        private void CloseDialogue()
        {
            activeDialogue = null;
            dialogueShowingReply = false;
        }

        // ==================== EVENT HOOKS ====================

        private void OnPoiInteracted(POIInteractedEvent evt)
        {
            if (loreLibrary.ContainsKey(evt.PoiId))
            {
                OpenLoreScroll(evt.PoiId);
            }

            switch (evt.PoiId)
            {
                case "Boundary_Nanyang":
                    ShowSubtitle("师姐 · 沈清音（传音）", "太好了！饮水思源界碑已点亮。沿着思源湖向北去湖心亭找《残卷一》，也可以先走进【包玉刚图书馆】找温学姐聊聊！", 5.5f);
                    break;
                case "Scroll_01_Lake":
                    ShowSubtitle("师姐 · 沈清音（传音）", "你拿到《残卷一·湖畔手札》了！师兄果然把证明平安的《残卷二》藏在东区图书馆主馆二层东飞檐，快往东走！", 5.5f);
                    break;
                case "Scroll_02_Eaves":
                    ShowSubtitle("师姐 · 沈清音（传音）", "两卷手札齐聚，天台封印已碎！踩上二层东侧的青色御风柱就能直登顶楼，师弟小心师尊的微积分剑气！", 5.8f);
                    break;
                case "FoodBox_Cake":
                    ShowSubtitle("青衫侠客", "桂花清香四溢，思源湖那只墨羽霸王闻到定会喜不自胜。", 4.2f);
                    break;
                case "Oddity_01":
                case "Oddity_02":
                case "Oddity_03":
                case "Oddity_04":
                case "Oddity_05":
                case "Oddity_06":
                case "Oddity_07":
                case "Oddity_08":
                    ShowSubtitle("南洋蹊跷", $"拾得【{evt.DisplayName}】，竹简上隐约刻着交大百卅载的旧日星图。", 3.8f);
                    break;
            }
        }

        private void OnSealBroken(SealBrokenEvent evt)
        {
            ShowSubtitle("微积散人（千里传音）", "何人持清源手札破我天元剑阵？既已至此，便上主馆天台接我三式微积分剑法！", 6.0f);
        }

        private void OnBellRung(BellRungEvent evt)
        {
            PlayCutscene(
                new CutsceneBeat
                {
                    cgResourceName = "Cutscenes/CG_Ending_BellDawn",
                    speaker = "旁白",
                    subtitle = "咚——！思源古钟长鸣九霄，金光自图书馆主馆顶楼荡开，笼罩闵行的大雾寸寸消散。",
                    duration = 5.2f,
                    zoomStart = 1.00f, zoomEnd = 1.12f,
                    panStart = Vector2.zero, panEnd = new Vector2(0f, -12f)
                },
                new CutsceneBeat
                {
                    cgResourceName = "Cutscenes/CG_Ending_BellDawn",
                    speaker = "微积散人",
                    subtitle = "「江堤已固，纸上之算终归大地。」清源这孩子……终究比老夫看得透彻。多谢少侠！",
                    duration = 5.4f,
                    zoomStart = 1.12f, zoomEnd = 1.02f,
                    panStart = new Vector2(0f, -12f), panEnd = new Vector2(10f, 0f)
                },
                new CutsceneBeat
                {
                    cgResourceName = null,
                    speaker = "《燕云交大 · 终章》",
                    subtitle = "残章《思源无声》完。你仍可继续自由探索包玉刚图书馆、东中院、菁菁堂与交大闵行每一处飞檐！",
                    duration = 4.8f
                }
            );
        }

        // ==================== IMGUI RENDERING ====================

        private void OnGUI()
        {
            if (currentBeat != null)
            {
                DrawCutsceneOverlay();
                return;
            }

            if (activeScroll != null)
            {
                DrawLoreScrollModal();
                return;
            }

            if (activeDialogue != null)
            {
                DrawDialoguePanel();
                return;
            }

            if (codexOpen)
            {
                DrawCodexModal();
                return;
            }

            DrawMovieSubtitleBar();
        }

        private void DrawCutsceneOverlay()
        {
            float sw = Screen.width;
            float sh = Screen.height;
            GUI.DrawTexture(new Rect(0, 0, sw, sh), blackTex);

            float t = Mathf.Clamp01(beatElapsed / Mathf.Max(0.1f, currentBeat.duration));
            if (currentCgTex != null)
            {
                float zoom = Mathf.Lerp(currentBeat.zoomStart <= 0f ? 1f : currentBeat.zoomStart, currentBeat.zoomEnd <= 0f ? 1.08f : currentBeat.zoomEnd, t);
                Vector2 pan = Vector2.Lerp(currentBeat.panStart, currentBeat.panEnd, t);
                float fade = Mathf.Clamp01(beatElapsed / 0.7f);
                GUI.color = new Color(1f, 1f, 1f, fade);

                float rw = sw * zoom;
                float rh = sh * zoom;
                GUI.DrawTexture(new Rect((sw - rw) * 0.5f + pan.x, (sh - rh) * 0.5f + pan.y, rw, rh), currentCgTex, ScaleMode.ScaleAndCrop);
                GUI.color = Color.white;

                // Animated drifting golden ginkgo/dust motes
                for (int i = 0; i < floatingMotes.Count; i++)
                {
                    Vector3 m = floatingMotes[i];
                    float mx = ((m.x + Time.unscaledTime * 0.025f * m.z) % 1f) * sw;
                    float my = ((m.y + Time.unscaledTime * 0.04f * m.z) % 1f) * sh;
                    float sz = 4f + m.z * 5f;
                    GUI.DrawTexture(new Rect(mx, my, sz, sz), moteTex);
                }
            }

            // Cinema Letterbox bars (top & bottom)
            float barH = sh * 0.13f;
            GUI.DrawTexture(new Rect(0, 0, sw, barH), blackTex);
            GUI.DrawTexture(new Rect(0, sh - barH, sw, barH), blackTex);
            GUI.DrawTexture(new Rect(0, barH, sw, 2f), goldTex);
            GUI.DrawTexture(new Rect(0, sh - barH - 2f, sw, 2f), goldTex);

            // Fast, crisp subtitle (instant full display within ~0.8s)
            int chars = Mathf.Clamp(Mathf.FloorToInt(beatElapsed * 68f), 0, currentBeat.subtitle.Length);
            string shown = currentBeat.subtitle.Substring(0, chars);

            GUIStyle spkStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 17, fontStyle = FontStyle.Bold };
            spkStyle.normal.textColor = new Color(1f, 0.88f, 0.44f);
            GUI.Label(new Rect(60f, sh - barH + 4f, sw - 120f, 26f), $"—— {currentBeat.speaker} ——", spkStyle);

            GUIStyle subStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 20, fontStyle = FontStyle.Bold, wordWrap = true };
            subStyle.normal.textColor = Color.white;
            GUI.Label(new Rect(80f, sh - barH + 30f, sw - 160f, barH - 34f), shown, subStyle);

            GUIStyle skipStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleRight, fontSize = 15, fontStyle = FontStyle.Bold };
            skipStyle.normal.textColor = new Color(0.88f, 0.88f, 0.88f);
            GUI.Label(new Rect(sw - 420f, 16f, 400f, 28f), "[Space / 点击] 继续    [ESC] 跳过过场动画", skipStyle);
        }

        private void DrawLoreScrollModal()
        {
            float sw = Screen.width, sh = Screen.height;
            GUI.color = new Color(0f, 0f, 0f, 0.68f);
            GUI.DrawTexture(new Rect(0, 0, sw, sh), blackTex);
            GUI.color = Color.white;

            float w = Mathf.Min(780f, sw - 80f), h = Mathf.Min(560f, sh - 80f);
            float x = (sw - w) * 0.5f, y = (sh - h) * 0.5f;

            // Rice paper scroll panel with gold & crimson宋韵 trim
            GUI.DrawTexture(new Rect(x - 6, y - 6, w + 12, h + 12), goldTex);
            GUI.DrawTexture(new Rect(x, y, w, h), paperTex);
            GUI.DrawTexture(new Rect(x + 14, y + 14, w - 28, 3f), crimsonTex);
            GUI.DrawTexture(new Rect(x + 14, y + h - 18, w - 28, 3f), crimsonTex);

            // Red seal stamp on top-right
            GUI.DrawTexture(new Rect(x + w - 102, y + 28, 72, 72), crimsonTex);
            GUIStyle sealStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 17, fontStyle = FontStyle.Bold, wordWrap = true };
            sealStyle.normal.textColor = new Color(0.98f, 0.94f, 0.86f);
            GUI.Label(new Rect(x + w - 100, y + 30, 68, 68), activeScroll.sealText, sealStyle);

            GUIStyle titleStyle = new GUIStyle(GUI.skin.label) { fontSize = 28, fontStyle = FontStyle.Bold };
            titleStyle.normal.textColor = new Color(0.22f, 0.12f, 0.08f);
            GUI.Label(new Rect(x + 36, y + 28, w - 156, 40), activeScroll.title, titleStyle);

            GUIStyle subStyle = new GUIStyle(GUI.skin.label) { fontSize = 17, fontStyle = FontStyle.Italic };
            subStyle.normal.textColor = new Color(0.48f, 0.28f, 0.16f);
            GUI.Label(new Rect(x + 36, y + 72, w - 156, 28), activeScroll.subtitle, subStyle);

            GUIStyle bodyStyle = new GUIStyle(GUI.skin.label) { fontSize = 20, wordWrap = true };
            bodyStyle.normal.textColor = new Color(0.14f, 0.12f, 0.10f);
            GUI.Label(new Rect(x + 36, y + 114, w - 72, h - 196), activeScroll.body, bodyStyle);

            GUIStyle btnSt = new GUIStyle(GUI.skin.button) { fontSize = 18, fontStyle = FontStyle.Bold };
            if (GUI.Button(new Rect(x + (w - 260f) * 0.5f, y + h - 68f, 260f, 42f), "收卷入囊（Space / E）", btnSt))
            {
                activeScroll = null;
            }
        }

        private void DrawDialoguePanel()
        {
            float sw = Screen.width, sh = Screen.height;
            float w = Mathf.Min(940f, sw - 60f);
            float h = 300f;
            float x = (sw - w) * 0.5f;
            float y = sh - h - 26f;

            GUI.DrawTexture(new Rect(x - 3, y - 3, w + 6, h + 6), goldTex);
            GUI.DrawTexture(new Rect(x, y, w, h), darkPanelTex);

            GUIStyle nameStyle = new GUIStyle(GUI.skin.label) { fontSize = 24, fontStyle = FontStyle.Bold };
            nameStyle.normal.textColor = new Color(1f, 0.88f, 0.44f);
            GUI.Label(new Rect(x + 28, y + 14, w - 56, 34), dialogueCurrentSpeaker, nameStyle);

            // Instant crisp dialogue display (120 chars/sec so player never waits!)
            int chars = Mathf.Clamp(Mathf.FloorToInt(dialogueTypingElapsed * 120f), 0, dialogueCurrentLine.Length);
            string shown = dialogueCurrentLine.Substring(0, chars);
            GUIStyle lineStyle = new GUIStyle(GUI.skin.label) { fontSize = 21, wordWrap = true };
            lineStyle.normal.textColor = new Color(0.98f, 0.97f, 0.94f);
            GUI.Label(new Rect(x + 28, y + 54, w - 56, 94), shown, lineStyle);

            GUIStyle choiceBtnStyle = new GUIStyle(GUI.skin.button) { fontSize = 19, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft, padding = new RectOffset(14, 14, 4, 4) };
            if (!dialogueShowingReply)
            {
                for (int i = 0; i < activeDialogue.choices.Count; i++)
                {
                    Rect btn = new Rect(x + 28, y + 152 + i * 44f, w - 56, 38f);
                    if (GUI.Button(btn, $"[{i + 1}] {activeDialogue.choices[i].optionText}", choiceBtnStyle))
                    {
                        SelectDialogueChoice(i);
                    }
                }
            }
            else
            {
                GUIStyle endBtnStyle = new GUIStyle(GUI.skin.button) { fontSize = 19, fontStyle = FontStyle.Bold };
                if (GUI.Button(new Rect(x + w - 250, y + h - 54, 222, 40), "结束对话（Space / E）", endBtnStyle))
                {
                    CloseDialogue();
                }
            }
        }

        private void DrawCodexModal()
        {
            float sw = Screen.width, sh = Screen.height;
            float w = Mathf.Min(900f, sw - 80f), h = Mathf.Min(560f, sh - 80f);
            float x = (sw - w) * 0.5f, y = (sh - h) * 0.5f;
            GUI.DrawTexture(new Rect(x - 3, y - 3, w + 6, h + 6), goldTex);
            GUI.DrawTexture(new Rect(x, y, w, h), darkPanelTex);

            GUIStyle hdr = new GUIStyle(GUI.skin.label) { fontSize = 24, fontStyle = FontStyle.Bold };
            hdr.normal.textColor = new Color(1f, 0.88f, 0.46f);
            GUI.Label(new Rect(x + 24, y + 14, w - 48, 34), $"《南洋奇闻图鉴》  已收录 {unlockedLoreIds.Count}/{loreLibrary.Count} 卷  [L/ESC 关闭]", hdr);

            GUIStyle listBtn = new GUIStyle(GUI.skin.button) { fontSize = 17, fontStyle = FontStyle.Bold };
            // Left list
            for (int i = 0; i < unlockedLoreIds.Count; i++)
            {
                string id = unlockedLoreIds[i];
                if (loreLibrary.TryGetValue(id, out LoreScrollEntry e))
                {
                    if (GUI.Button(new Rect(x + 22, y + 62 + i * 42f, 250, 36), e.title, listBtn))
                    {
                        codexSelectedIndex = i;
                    }
                }
            }

            // Right detail
            GUIStyle detail = new GUIStyle(GUI.skin.label) { fontSize = 19, wordWrap = true };
            detail.normal.textColor = new Color(0.96f, 0.94f, 0.88f);
            if (unlockedLoreIds.Count == 0)
            {
                GUI.Label(new Rect(x + 292, y + 70, w - 314, h - 100), "尚未收录任何古籍残卷。\n\n提示：探索思源湖心亭、包玉刚图书馆古籍大厅、东中院阶梯教室、菁菁堂舞台与图书馆主馆飞檐，拾取发光卷轴即可自动收录！", detail);
            }
            else
            {
                codexSelectedIndex = Mathf.Clamp(codexSelectedIndex, 0, unlockedLoreIds.Count - 1);
                LoreScrollEntry sel = loreLibrary[unlockedLoreIds[codexSelectedIndex]];
                GUI.Label(new Rect(x + 292, y + 62, w - 314, h - 90), $"【{sel.title}】\n{sel.subtitle}\n\n{sel.body}", detail);
            }
        }

        private void DrawMovieSubtitleBar()
        {
            if (subtitleTimer <= 0f || string.IsNullOrEmpty(activeSubtitle.text)) return;
            float sw = Screen.width, sh = Screen.height;
            float w = Mathf.Min(880f, sw - 80f);
            float h = 88f;
            float x = (sw - w) * 0.5f;
            float y = sh - 182f;

            float alpha = Mathf.Clamp01(subtitleTimer * 1.5f);
            GUI.color = new Color(1f, 1f, 1f, alpha);
            GUI.DrawTexture(new Rect(x, y, w, h), darkPanelTex);
            GUI.DrawTexture(new Rect(x, y, w, 3f), goldTex);

            GUIStyle spk = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 15, fontStyle = FontStyle.Bold };
            spk.normal.textColor = new Color(1f, 0.88f, 0.44f);
            GUI.Label(new Rect(x + 14, y + 6, w - 28, 24), $"【{activeSubtitle.speaker}】", spk);

            GUIStyle txt = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 18, fontStyle = FontStyle.Bold, wordWrap = true };
            txt.normal.textColor = Color.white;
            GUI.Label(new Rect(x + 20, y + 30, w - 40, 52), activeSubtitle.text, txt);
            GUI.color = Color.white;
        }

        private void RegisterDefaultLoreAndDialogues()
        {
            // 1. Lore Scrolls (auto-popup when picked up!)
            AddLore("Scroll_01_Lake", "《残卷一·湖畔手札》", "清源\n手迹", "顾清源留于思源湖心亭的泛黄手札",
                "「九月初九，与师尊复辩于思源湖畔。\n\n" +
                "师尊执着于《天元微积剑谱》第九重之完美收敛，然江南连日暴雨，江堤危在旦夕。弟子以为，算学若只悬于纸墨高阁，而不能量一方水土、安百姓生计，纵得满分何益？\n\n" +
                "师尊震怒，闭门不见。弟子无奈，今夜便随工部南下治水。留此手札于湖心亭，又藏《天元反证》于主图二层东飞檐，盼有缘人代呈师尊。」");

            AddLore("Scroll_02_Eaves", "《残卷二·天元反证》", "天元\n秘录", "藏于主馆二层东侧飞檐的亲笔家书",
                "「师尊亲启：\n\n" +
                "弟子抵江南已逾百日，以师尊所授流体微积分重算泄洪闸口，今秋大汛安澜无恙！乡民皆称此乃南洋实学之功。\n\n" +
                "师尊莫再困于顶楼推演空算，且推窗一看——雾散之处，满园银杏正黄。待春归之时，弟子定回闵行，与师尊共饮思源湖畔。」");

            AddLore("Stele_Course", "《选课碑残铭》", "南洋\n轶事", "思源门东侧碎裂石碑拓片",
                "「每逢学期之交，数万学子寅时齐聚此碑，争抢『微积散人』与『体育太极』之名额。\n\n" +
                "某岁秋，因抢课真气过盛，石碑轰然中裂，至今犹留『海选落榜，补退选见』八字刻痕。江湖人称：一入交大深似海，从此早八是常态。」");

            AddLore("Jade_Morning8", "《早八玉简》", "傀儡\n口令", "刻有东区机关停机心法的青玉简",
                "「口令：『今日调休，全校停课』。\n\n" +
                "注：主馆一层巡逻之早八傀儡皆由历代怨念炼成，只需于控制石碑处念出此八字真言，傀儡便会瞬间陷入香甜休眠三十息。」");

            AddLore("Scroll_BaoLib_Secret", "《包图秘藏·建校星图》", "包图\n藏珍", "发现于包玉刚图书馆古籍密室大厅",
                "「包玉刚图书馆坐落思源湖正北，乃西区文脉所系。\n\n" +
                "密室残卷记载：昔年先贤规划闵行，以思源门为首、思源湖为眼、包图与主图为双翼，东通宣怀大道至紫气东来门。若借庭院【青风轻功柱】御风而起，可直上包图重檐，俯瞰全校风华！」");

            AddLore("Scroll_DongZhong_Note", "《东中院·高数秘籍》", "东中\n真传", "发现于东中院一楼阶梯教室讲台",
                "「东上、东中、东下三院南北纵列，乃交大江湖武学试炼之地。\n\n" +
                "前辈在黑板角落留下一行小字：『微积散人虽剑气凌厉，然其出招前必有红光闪烁——此时按 Q / F 施展卸势弹反，三招之内必破其定力！』」");

            AddLore("Scroll_JingJingTang_Playbill", "《菁菁堂·百年戏单》", "菁菁\n雅集", "发现于菁菁堂大礼堂红毯舞台之上",
                "「今夜剧目：《饮水思源》《江河万里》。\n\n" +
                "戏单背面记着一段批注：西区自思源门经老三院至菁菁堂，灯火通明；越过 S4 高架天堑，便见新行政楼与凯原法学院巍然屹立。江湖虽大，总有归处。」");

            // 2. Branching NPC Dialogues (7 lively interactive NPCs across exterior & enterable interiors!)
            npcScripts["NPC_01_ShenQingyin"] = new NpcDialogueScript
            {
                npcId = "NPC_01_ShenQingyin",
                speakerName = "沈清音",
                speakerTitle = "同门师姐 · 南洋书院",
                greetingLine = "师弟，你终于从江南赶回闵行了！师尊以为清源师兄殒命洪峰，心魔大作，用天元赤墨剑阵封锁了主馆顶楼！",
                choices = new List<DialogueChoice>
                {
                    new DialogueChoice
                    {
                        optionText = "师兄绝不会有事！我该如何破除师尊的剑阵？",
                        replySpeaker = "沈清音",
                        replyLine = "清源师兄离校前曾留下两卷手札：《残卷一·湖畔手札》藏在北边思源湖心亭，《残卷二·天元反证》藏在东区图书馆主馆二层东飞檐。集齐两卷，既能破除封印，也能让师尊亲眼看到师兄平安治水的铁证！",
                        triggerQuestEvent = "主线明晰：先点亮界碑，再寻回《残卷一》与《残卷二》以解师尊心魔！"
                    },
                    new DialogueChoice
                    {
                        optionText = "一路上有哪些建筑可以进去探索或打听线索？",
                        replySpeaker = "沈清音",
                        replyLine = "校园里五座地标建筑的大门都敞开着：【包玉刚图书馆】、【图书馆主馆一层大厅】、【东中院大教室】、【菁菁堂大礼堂】与【新行政楼】！里面都有同门师兄姐和珍贵秘籍，别只顾着赶路哦！",
                        triggerQuestEvent = "探索提示：五座宏伟地标均可直接步入室内探索，并与室内 NPC 互动！"
                    },
                    new DialogueChoice
                    {
                        optionText = "交给我吧师姐，我这就去把师兄的手札找回来！",
                        replySpeaker = "沈清音",
                        replyLine = "嗯！我会用南洋玉佩随时给你传音指路。路上遇到发红光的傀儡或师尊剑招，记得按 Q 或 F 卸势弹反！"
                    }
                }
            };

            npcScripts["NPC_05_DongZhongProf"] = new NpcDialogueScript
            {
                npcId = "NPC_05_DongZhongProf",
                speakerName = "陈子墨",
                speakerTitle = "高数助教 · 东中院阶梯教室",
                greetingLine = "同学你可算进教室了！微积散人当年就在这块黑板前创出《天元微积剑法》，我在讲台上留了一卷破招秘籍！",
                choices = new List<DialogueChoice>
                {
                    new DialogueChoice
                    {
                        optionText = "请教助教，如何破解师尊的微积分剑法？",
                        replySpeaker = "陈子墨",
                        replyLine = "记住两点：一阶段他突刺时会有红光预警，按 Q 或 F 完美弹反可直接打入硬直；半血进入二阶段矩阵剑阵时，躲开地上的红圈 AOE 再反击！",
                        triggerQuestEvent = "战斗要诀：红光弹反 [Q/F] 破架势，二阶段躲开红圈 AOE！"
                    },
                    new DialogueChoice
                    {
                        optionText = "讲台上的秘籍我可以拿走吗？",
                        replySpeaker = "陈子墨",
                        replyLine = "尽管拿去！读完之后自动收录进你的《南洋奇闻图鉴》（按 L 随时查看）。"
                    }
                }
            };

            npcScripts["NPC_06_MainLibGuard"] = new NpcDialogueScript
            {
                npcId = "NPC_06_MainLibGuard",
                speakerName = "秦朗",
                speakerTitle = "主馆守阁侠客 · 新图大厅",
                greetingLine = "嘘——你终于来到图书馆主馆一层大厅了！外面的早八傀儡没拦住你吧？",
                choices = new List<DialogueChoice>
                {
                    new DialogueChoice
                    {
                        optionText = "请问《残卷二》和上顶楼天台的路怎么走？",
                        replySpeaker = "秦朗",
                        replyLine = "从大厅正门出去踩广场上的【青色御风柱】或顺着南侧大石阶上二楼，《残卷二》就在二层东侧飞檐上！拿到两卷破封后，二层东侧还有一根直通天台的御风柱，一跃即可登顶决战！",
                        triggerQuestEvent = "登顶捷径：拿到两卷残卷后，直接踩主馆二层东侧【青色御风柱】直飞顶楼天台！"
                    },
                    new DialogueChoice
                    {
                        optionText = "这座新图大厅真气派，里面藏着什么？",
                        replySpeaker = "秦朗",
                        replyLine = "这座图书信息楼乃是交大东区中枢，抬头便是十米高的藏书挑空与长明宫灯。打完师尊敲响楼顶古钟后，大雾便会彻底散去！"
                    }
                }
            };

            npcScripts["NPC_07_JingJingActor"] = new NpcDialogueScript
            {
                npcId = "NPC_07_JingJingActor",
                speakerName = "苏晚晴",
                speakerTitle = "话剧社长 · 菁菁堂大礼堂",
                greetingLine = "欢迎来到菁菁堂大礼堂！虽然外面大雾弥漫，但舞台上的聚光灯从未熄灭过。",
                choices = new List<DialogueChoice>
                {
                    new DialogueChoice
                    {
                        optionText = "红毯尽头舞台上放着什么？",
                        replySpeaker = "苏晚晴",
                        replyLine = "那是我们排演《饮水思源》留下的百年纪念戏单，清源师兄当年还客串过灯光师呢！你走上舞台就能拾取收藏。"
                    },
                    new DialogueChoice
                    {
                        optionText = "师兄在这里也留下过回忆啊……",
                        replySpeaker = "苏晚晴",
                        replyLine = "是啊，清源师兄总说‘戏如人生，实学救世’。快去把他的手札带给微积散人吧，我们都盼着天晴那一天！"
                    }
                }
            };

            npcScripts["NPC_01_Sweeper"] = new NpcDialogueScript
            {
                npcId = "NPC_01_Sweeper",
                speakerName = "扫地老伯",
                speakerTitle = "思源门守碑人",
                greetingLine = "少侠面生得很，也是为这满园大雾与『微积散人』的剑阵而来？",
                choices = new List<DialogueChoice>
                {
                    new DialogueChoice
                    {
                        optionText = "请问老伯，这大雾因何而起？",
                        replySpeaker = "扫地老伯",
                        replyLine = "唉，主馆顶楼的微积散人与爱徒顾清源闹了别扭，一怒封锁天台。你得先点亮界碑，再寻回《残卷一·湖畔手札》和《残卷二·天元反证》，才能破除封印！",
                        triggerQuestEvent = "线索更新：残卷一在思源湖心岛，残卷二在图书馆主馆二层东侧飞檐。"
                    },
                    new DialogueChoice
                    {
                        optionText = "这校园里还有哪些值得进去探索的建筑？",
                        replySpeaker = "扫地老伯",
                        replyLine = "往北跨过思源湖就是【包玉刚图书馆】，大门敞开着，里面藏书密室宏伟得很！东边的【菁菁堂】、【东中院】与【图书馆主馆大厅】也都能直接走进去一探究竟！",
                        triggerQuestEvent = "探索提示：包玉刚图书馆、菁菁堂、东中院、图书馆主馆大厅均可进入室内探索！"
                    },
                    new DialogueChoice
                    {
                        optionText = "思源湖边那只黑天鹅怎么那么凶？",
                        replySpeaker = "扫地老伯",
                        replyLine = "哈哈，那是江湖人称『墨羽霸王』的湖畔大鹅！去西侧食盒拿块【桂花糕】，它闻见香味立马就变温顺啦！",
                        triggerQuestEvent = "奇遇提示：思源门西侧食盒可拾取【半块桂花糕】安抚黑天鹅。"
                    }
                }
            };

            npcScripts["NPC_02_Student"] = new NpcDialogueScript
            {
                npcId = "NPC_02_Student",
                speakerName = "焦虑学子",
                speakerTitle = "电院研一侠客",
                greetingLine = "救命啊！主馆一楼那两个早八傀儡见人就追，我连论文都没交上去！",
                choices = new List<DialogueChoice>
                {
                    new DialogueChoice
                    {
                        optionText = "有什么办法能避开或制服早八傀儡？",
                        replySpeaker = "焦虑学子",
                        replyLine = "听说思源湖心岛上落着一枚【早八玉简】，拿到主图控制石碑念出口令，傀儡就会瞬间睡着！或者直接踩广场上的【青色御风柱】飞檐走壁绕过去！",
                        triggerQuestEvent = "轻功提示：踩踏青色旋转御风柱可瞬间御风腾空！"
                    },
                    new DialogueChoice
                    {
                        optionText = "交给我来会会它们！",
                        replySpeaker = "焦虑学子",
                        replyLine = "少侠豪气！记得它们发红光时按 Q 或 F 卸势弹反，能直接打崩它们的架势！"
                    }
                }
            };

            npcScripts["NPC_03_CourseA"] = new NpcDialogueScript
            {
                npcId = "NPC_03_CourseA",
                speakerName = "选课学子甲",
                speakerTitle = "选课碑见证人",
                greetingLine = "你瞧这碎成两半的选课碑……去年抢微积分课的时候，连石碑都没扛住大家的剑气！",
                choices = new List<DialogueChoice>
                {
                    new DialogueChoice
                    {
                        optionText = "我能调查这块石碑吗？",
                        replySpeaker = "选课学子甲",
                        replyLine = "当然！走近按 E 拓印下来，就能收录进你的《南洋奇闻图鉴》（按 L 随时翻看）！"
                    },
                    new DialogueChoice
                    {
                        optionText = "听说东中院里藏着高数秘籍？",
                        replySpeaker = "选课学子甲",
                        replyLine = "嘘！确实在【东中院】一楼敞开的大教室讲台上！越过 S4 高架桥往东走就能看见！"
                    }
                }
            };

            npcScripts["NPC_04_CourseB"] = new NpcDialogueScript
            {
                npcId = "NPC_04_CourseB",
                speakerName = "守阁学姐",
                speakerTitle = "包图古籍守护者",
                greetingLine = "欢迎来到包玉刚图书馆！古籍大厅的门已为你敞开，切莫在书架间大声喧哗哦。",
                choices = new List<DialogueChoice>
                {
                    new DialogueChoice
                    {
                        optionText = "大厅深处似乎有一卷发光的古籍？",
                        replySpeaker = "守阁学姐",
                        replyLine = "好眼力！那是镇馆之宝《包图秘藏·建校星图》，记载着交大闵行东西两区的全部布局与轻功秘径，快进去看看吧！"
                    },
                    new DialogueChoice
                    {
                        optionText = "从包图怎么去东边的图书馆主馆？",
                        replySpeaker = "守阁学姐",
                        replyLine = "沿着光宪路一直向东，穿过 S4 沪金高速桥底，路过新行政楼与涵泽湖，最宏伟的那座红砖重楼便是主馆！"
                    }
                }
            };
        }

        private void AddLore(string id, string title, string seal, string subtitle, string body)
        {
            loreLibrary[id] = new LoreScrollEntry
            {
                id = id,
                title = title,
                sealText = seal,
                subtitle = subtitle,
                body = body
            };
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
