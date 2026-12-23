using UnityEngine;

namespace YanyunSJTU.Runtime
{
    /// <summary>
    /// 《原神 / 崩坏：星穹铁道 / 燕云》级现代游戏 UI 视觉体系（真正 9-Slice 九宫格矢量级锐利边框）：
    ///   - 彻底解决 DrawTexture 拉伸圆角变形模糊的问题：所有卡片/按钮/气泡均通过 GUIStyle.border 9-Slice 渲染
    ///   - 配色：曜石深蓝灰 (#13161F) + 象牙香槟金 (#EDE3CE / #D8BC84) + 极细 1px 锐利描边 + 零土味 Emoji
    ///   - 主操作按钮采用原神/星铁经典「香槟象牙白底 + 深曜石黑字」高对比设计，高级感拉满
    ///   - 顶部 Tab 采用现代极简「无框底线高亮条」风格，告别笨重色块按钮
    /// </summary>
    public static class YanyunUiTheme
    {
        public static Texture2D BackdropDim { get; private set; }
        public static Texture2D HairlineGold { get; private set; }
        public static Texture2D HairlineSubtle { get; private set; }
        public static Texture2D AccentGold { get; private set; }
        public static Texture2D AccentBlue { get; private set; }
        public static Texture2D AccentJade { get; private set; }
        public static Texture2D AccentCrimson { get; private set; }

        public static GUIStyle CardBoxStyle { get; private set; }
        public static GUIStyle SubPanelStyle { get; private set; }
        public static GUIStyle BubbleUserStyle { get; private set; }
        public static GUIStyle BubbleToolStyle { get; private set; }
        public static GUIStyle BubbleAiStyle { get; private set; }
        public static GUIStyle ChipStyle { get; private set; }

        public static GUIStyle TitleStyle { get; private set; }
        public static GUIStyle SubtitleStyle { get; private set; }
        public static GUIStyle SectionStyle { get; private set; }
        public static GUIStyle BodyStyle { get; private set; }
        public static GUIStyle SmallStyle { get; private set; }
        public static GUIStyle PlaceholderStyle { get; private set; }

        public static GUIStyle BtnPrimaryStyle { get; private set; }   // 原神/星铁风：象牙香槟底 + 深墨黑字
        public static GUIStyle BtnSecondaryStyle { get; private set; } // 通透暗底 + 1px 细金/银边 + 亮白字
        public static GUIStyle BtnGoldStyle { get; private set; }      // 暖鎏金强调按钮
        public static GUIStyle BtnCrimsonStyle { get; private set; }   // 极简暗红删除按钮
        public static GUIStyle TabStyle { get; private set; }          // 极简透明下划线 Tab
        public static GUIStyle TabActiveStyle { get; private set; }
        public static GUIStyle TextAreaStyle { get; private set; }
        public static GUIStyle ToggleStyle { get; private set; }
        public static GUIStyle PillLabelStyle { get; private set; }

        // Compatibility aliases for existing call sites
        public static GUIStyle BtnStyle => BtnSecondaryStyle;
        public static GUIStyle BtnJadeStyle => BtnPrimaryStyle;
        public static Texture2D GoldHairline => HairlineGold;
        public static Texture2D CrimsonSeal => AccentCrimson;
        public static Texture2D BubbleUser => BubbleUserStyle.normal.background;
        public static Texture2D BubbleTool => BubbleToolStyle.normal.background;
        public static Texture2D BubbleAi => BubbleAiStyle.normal.background;

        public static void EnsureInitialized()
        {
            if (CardBoxStyle != null && TitleStyle != null) return;

            BackdropDim = MakeSolid(new Color(0.03f, 0.035f, 0.055f, 0.72f));
            HairlineGold = MakeSolid(new Color(0.85f, 0.74f, 0.50f, 0.42f));
            HairlineSubtle = MakeSolid(new Color(1f, 1f, 1f, 0.09f));
            AccentGold = MakeSolid(new Color(0.90f, 0.77f, 0.48f, 0.96f));
            AccentBlue = MakeSolid(new Color(0.42f, 0.72f, 0.98f, 0.92f));
            AccentJade = MakeSolid(new Color(0.32f, 0.84f, 0.72f, 0.92f));
            AccentCrimson = MakeSolid(new Color(0.82f, 0.28f, 0.25f, 0.94f));

            // 9-slice crisp textures (32x32 with 10px border -> corners NEVER stretch!)
            Texture2D cardTex = MakeCrisp9Slice(32, 8,
                new Color(0.085f, 0.095f, 0.130f, 0.96f),
                new Color(0.85f, 0.75f, 0.52f, 0.38f));
            Texture2D subTex = MakeCrisp9Slice(32, 6,
                new Color(0.115f, 0.128f, 0.172f, 0.82f),
                new Color(1.0f, 1.0f, 1.0f, 0.08f));
            Texture2D inputTex = MakeCrisp9Slice(32, 6,
                new Color(0.060f, 0.068f, 0.095f, 0.95f),
                new Color(0.85f, 0.75f, 0.52f, 0.26f));
            Texture2D inputFocusTex = MakeCrisp9Slice(32, 6,
                new Color(0.065f, 0.075f, 0.108f, 0.98f),
                new Color(0.92f, 0.80f, 0.52f, 0.78f));

            // Primary button: Genshin / HSR signature ivory-champagne pill with dark ink text
            Texture2D priNormal = MakeCrisp9Slice(32, 6,
                new Color(0.93f, 0.89f, 0.80f, 0.98f),
                new Color(1.0f, 0.98f, 0.92f, 0.85f));
            Texture2D priHover = MakeCrisp9Slice(32, 6,
                new Color(0.99f, 0.96f, 0.88f, 1.0f),
                new Color(1.0f, 0.95f, 0.76f, 1.0f));

            // Secondary button: sleek translucent slate with crisp 1px edge
            Texture2D secNormal = MakeCrisp9Slice(32, 6,
                new Color(0.155f, 0.172f, 0.228f, 0.88f),
                new Color(1.0f, 1.0f, 1.0f, 0.14f));
            Texture2D secHover = MakeCrisp9Slice(32, 6,
                new Color(0.21f, 0.235f, 0.305f, 0.96f),
                new Color(0.90f, 0.78f, 0.52f, 0.65f));

            // Gold accent button
            Texture2D goldNormal = MakeCrisp9Slice(32, 6,
                new Color(0.76f, 0.61f, 0.32f, 0.94f),
                new Color(0.96f, 0.85f, 0.58f, 0.72f));
            Texture2D goldHover = MakeCrisp9Slice(32, 6,
                new Color(0.86f, 0.71f, 0.40f, 0.98f),
                new Color(1.0f, 0.92f, 0.68f, 0.92f));

            // Crimson danger button
            Texture2D crimNormal = MakeCrisp9Slice(24, 5,
                new Color(0.58f, 0.18f, 0.18f, 0.88f),
                new Color(0.95f, 0.48f, 0.45f, 0.45f));
            Texture2D crimHover = MakeCrisp9Slice(24, 5,
                new Color(0.76f, 0.24f, 0.22f, 0.98f),
                new Color(1.0f, 0.65f, 0.60f, 0.85f));

            // Clean flat cards for chat/timeline items (no stretched oval corners!)
            Texture2D bubUser = MakeCrisp9Slice(24, 4,
                new Color(0.12f, 0.165f, 0.245f, 0.78f),
                new Color(0.45f, 0.72f, 0.98f, 0.16f));
            Texture2D bubTool = MakeCrisp9Slice(24, 4,
                new Color(0.105f, 0.115f, 0.155f, 0.76f),
                new Color(1.0f, 1.0f, 1.0f, 0.06f));
            Texture2D bubAi = MakeCrisp9Slice(24, 4,
                new Color(0.10f, 0.165f, 0.160f, 0.82f),
                new Color(0.36f, 0.84f, 0.74f, 0.22f));

            Texture2D pillTex = MakeCrisp9Slice(28, 12,
                new Color(0.075f, 0.088f, 0.125f, 0.88f),
                new Color(0.88f, 0.76f, 0.48f, 0.62f));

            CardBoxStyle = MakeSliceBoxStyle(cardTex, 10);
            SubPanelStyle = MakeSliceBoxStyle(subTex, 8);
            BubbleUserStyle = MakeSliceBoxStyle(bubUser, 6);
            BubbleToolStyle = MakeSliceBoxStyle(bubTool, 6);
            BubbleAiStyle = MakeSliceBoxStyle(bubAi, 6);
            ChipStyle = MakeSliceBoxStyle(secNormal, 7);

            TitleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 23,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft,
                normal = { textColor = new Color(0.98f, 0.95f, 0.88f, 1f) }
            };
            SubtitleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 14,
                alignment = TextAnchor.MiddleLeft,
                normal = { textColor = new Color(0.74f, 0.79f, 0.86f, 0.96f) }
            };
            SectionStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 16,
                fontStyle = FontStyle.Bold,
                richText = true,
                normal = { textColor = new Color(0.96f, 0.86f, 0.58f, 1f) }
            };
            BodyStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 16,
                wordWrap = true,
                richText = true,
                normal = { textColor = new Color(0.96f, 0.97f, 0.98f, 0.98f) }
            };
            SmallStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 14,
                wordWrap = true,
                richText = true,
                normal = { textColor = new Color(0.88f, 0.91f, 0.95f, 0.98f) }
            };
            PlaceholderStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 15,
                wordWrap = true,
                padding = new RectOffset(14, 14, 12, 12),
                normal = { textColor = new Color(0.62f, 0.66f, 0.74f, 0.90f) }
            };

            BtnPrimaryStyle = MakeSliceButtonStyle(priNormal, priHover, 8, 16, new Color(0.08f, 0.09f, 0.12f, 1f), new Color(0.04f, 0.05f, 0.07f, 1f));
            BtnSecondaryStyle = MakeSliceButtonStyle(secNormal, secHover, 8, 15, new Color(0.95f, 0.97f, 0.99f, 1f), Color.white);
            BtnGoldStyle = MakeSliceButtonStyle(goldNormal, goldHover, 8, 15, new Color(0.06f, 0.05f, 0.04f, 1f), Color.black);
            BtnCrimsonStyle = MakeSliceButtonStyle(crimNormal, crimHover, 6, 14, Color.white, Color.white);

            // Clean borderless tabs (Genshin / HSR top nav feel)
            Texture2D transparentTex = MakeSolid(Color.clear);
            Texture2D tabHoverBg = MakeSolid(new Color(1f, 1f, 1f, 0.05f));
            TabStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = 18,
                fontStyle = FontStyle.Normal,
                alignment = TextAnchor.MiddleCenter,
                normal = { background = transparentTex, textColor = new Color(0.74f, 0.78f, 0.85f, 0.98f) },
                hover = { background = tabHoverBg, textColor = new Color(0.98f, 0.95f, 0.88f, 1f) },
                active = { background = tabHoverBg, textColor = Color.white }
            };
            TabActiveStyle = new GUIStyle(TabStyle)
            {
                fontStyle = FontStyle.Bold,
                normal = { background = transparentTex, textColor = new Color(0.96f, 0.86f, 0.58f, 1f) },
                hover = { background = transparentTex, textColor = new Color(1.0f, 0.92f, 0.68f, 1f) }
            };

            TextAreaStyle = new GUIStyle(GUI.skin.textArea)
            {
                fontSize = 14,
                wordWrap = true,
                border = new RectOffset(8, 8, 8, 8),
                padding = new RectOffset(14, 14, 12, 12),
                normal = { background = inputTex, textColor = new Color(0.95f, 0.96f, 0.98f, 1f) },
                focused = { background = inputFocusTex, textColor = Color.white }
            };

            ToggleStyle = new GUIStyle(GUI.skin.toggle)
            {
                fontSize = 13,
                normal = { textColor = new Color(0.86f, 0.89f, 0.93f, 0.95f) }
            };

            PillLabelStyle = new GUIStyle(GUI.skin.box)
            {
                fontSize = 12,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                richText = true,
                border = new RectOffset(12, 12, 10, 10),
                padding = new RectOffset(12, 12, 4, 4),
                normal = { background = pillTex, textColor = new Color(0.96f, 0.91f, 0.74f, 1f) }
            };
        }

        /// <summary>使用真正的 9-Slice 九宫格绘制主面板，任意尺寸下圆角与 1px 描边均绝对锐利。</summary>
        public static void DrawCard(Rect r)
        {
            GUI.Box(r, GUIContent.none, CardBoxStyle);
        }

        public static void DrawSubPanel(Rect r)
        {
            GUI.Box(r, GUIContent.none, SubPanelStyle);
        }

        public static void DrawTimelineCard(Rect r, string role)
        {
            GUIStyle style = role == "user" ? BubbleUserStyle : (role == "assistant" ? BubbleAiStyle : BubbleToolStyle);
            Texture2D bar = role == "user" ? AccentBlue : (role == "assistant" ? AccentJade : AccentGold);
            GUI.Box(r, GUIContent.none, style);
            GUI.DrawTexture(new Rect(r.x + 1f, r.y + 6f, 3f, Mathf.Max(8f, r.height - 12f)), bar);
        }

        public static void DrawSealHeader(float x, float y, float width, string title, string subtitle = null)
        {
            GUI.DrawTexture(new Rect(x, y + 6f, 3f, 24f), AccentGold);
            GUI.Label(new Rect(x + 12f, y - 2f, width - 16f, 34f), title, TitleStyle);
            if (!string.IsNullOrEmpty(subtitle))
            {
                GUI.Label(new Rect(x + 12f, y + 30f, width - 16f, 22f), subtitle, SubtitleStyle);
            }
        }

        public static void DrawHairline(float x, float y, float width)
        {
            GUI.DrawTexture(new Rect(x, y, width, 1f), HairlineSubtle);
        }

        public static void DrawTabUnderline(Rect tabRect)
        {
            float uw = Mathf.Min(tabRect.width * 0.52f, 120f);
            float ux = tabRect.x + (tabRect.width - uw) * 0.5f;
            GUI.DrawTexture(new Rect(ux, tabRect.yMax - 2f, uw, 2f), AccentGold);
        }

        private static GUIStyle MakeSliceBoxStyle(Texture2D tex, int border)
        {
            return new GUIStyle(GUI.skin.box)
            {
                border = new RectOffset(border, border, border, border),
                normal = { background = tex }
            };
        }

        private static GUIStyle MakeSliceButtonStyle(Texture2D normalTex, Texture2D hoverTex, int border, int fontSize, Color normalText, Color hoverText)
        {
            return new GUIStyle(GUI.skin.button)
            {
                fontSize = fontSize,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                border = new RectOffset(border, border, border, border),
                padding = new RectOffset(12, 12, 4, 4),
                normal = { background = normalTex, textColor = normalText },
                hover = { background = hoverTex, textColor = hoverText },
                active = { background = hoverTex, textColor = hoverText }
            };
        }

        public static Texture2D MakeSolid(Color c)
        {
            Texture2D t = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            t.SetPixel(0, 0, c);
            t.Apply();
            return t;
        }

        private static Texture2D MakeCrisp9Slice(int size, float radius, Color fillCol, Color borderCol)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;

            float half = size * 0.5f;
            float inner = half - radius;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float px = Mathf.Abs(x + 0.5f - half) - inner;
                    float py = Mathf.Abs(y + 0.5f - half) - inner;
                    float dist = Mathf.Sqrt(Mathf.Max(px, 0f) * Mathf.Max(px, 0f) + Mathf.Max(py, 0f) * Mathf.Max(py, 0f))
                                 + Mathf.Min(Mathf.Max(px, py), 0f) - radius;

                    if (dist > 0.6f)
                    {
                        tex.SetPixel(x, y, Color.clear);
                    }
                    else
                    {
                        float aa = Mathf.Clamp01(0.6f - dist);
                        Color c = fillCol;
                        if (dist > -1.25f)
                        {
                            float bf = Mathf.Clamp01((dist + 1.25f) / 1.25f);
                            c = Color.Lerp(fillCol, new Color(borderCol.r, borderCol.g, borderCol.b, Mathf.Max(fillCol.a, borderCol.a)), bf * borderCol.a);
                        }
                        c.a *= aa;
                        tex.SetPixel(x, y, c);
                    }
                }
            }
            tex.Apply();
            return tex;
        }
    }
}
