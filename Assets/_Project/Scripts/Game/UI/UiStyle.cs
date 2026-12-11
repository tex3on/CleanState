using System.Collections.Generic;
using UnityEngine;

namespace GS.Game
{
    /// <summary>
    /// THE style definition of the HUD (spec: Docs/UI_STYLE.md). Colours, fonts, GUIStyles (built once per language) and the drawing helpers
    /// every panel uses: panel with hairline and shadow, pill button with its five states, chip, tab, progress bar, tooltip, toast.
    /// IMGUI only; no layout lives here. Nothing in the HUD should contain a colour literal: take it from here.
    /// Colour rule (Docs/UI_STYLE.md, "colour collision"): the interactive accent is the neutral paper cream, because yellow, green and red
    /// are country colours on the map. Yellow/green/red exist only as TEXT tints (Warn/Good/Bad) and a few small bar fills on panel ground.
    /// </summary>
    public static class UiStyle
    {
        // ------------------------------------------------------------------ colour tokens
        public static readonly Color Ink = Hex("#0B231A");          // ground: night bottle-green
        public static readonly Color Panel = Hex("#12342A");        // panel fill
        public static readonly Color Raised = Hex("#1A4539");       // chips, tooltips' inner rows, fields
        public static readonly Color Line = Hex("#24503F");         // hairlines of panels
        public static readonly Color LineStrong = Hex("#3A7560");   // outline of interactive elements
        public static readonly Color Paper = Hex("#F1ECD8");        // text, and THE interactive accent (neutral: no country is this colour)
        public static readonly Color Muted = Hex("#ADC5B7");        // secondary text (4.5:1 or better on every ground it is used on)
        public static readonly Color Sea = Hex("#0E2E2C");
        public static readonly Color Yellow = Hex("#F4C400");       // brand colour; text tint "warn" only
        public static readonly Color Green = Hex("#35B074");        // brand colour; not used on screen (collides with VAL / LAB)
        public static readonly Color Danger = Hex("#C2453A");       // fills of low bars only (2.7:1 as text: never text)
        public static readonly Color Good = Hex("#78DDA8");         // positive text
        public static readonly Color Bad = Hex("#FFA597");          // negative text
        public static readonly Color Warn = Hex("#F4C400");         // attention text (pending, caution)

        /// <summary>The same colours as rich-text hex, for "&lt;color=...&gt;" in strings.</summary>
        public const string HexMuted = "#ADC5B7", HexGood = "#78DDA8", HexBad = "#FFA597", HexWarn = "#F4C400", HexPaper = "#F1ECD8";

        // ------------------------------------------------------------------ geometry
        public const float RadiusPanel = 8f, RadiusSmall = 6f, RadiusPillMax = 20f, RadiusPillBig = 28f, Hairline = 1f, Underline = 2f;
        public const int Space1 = 4, Space2 = 8, Space3 = 12, Space4 = 16;
        /// <summary>Side of the icon box inside a button (canvas units): 24 on the side and map-mode buttons, never more than the button height minus 8.</summary>
        public const float IconBox = 22f;

        // ------------------------------------------------------------------ type scale (px on the 900-unit canvas; nothing is smaller than Caption)
        public const int Caption = 13, Small = 14, Body = 16, Lead = 18, TitleSize = 22, Display = 26, HandSize = 40;

        static Color Hex(string h) { Color c; ColorUtility.TryParseHtmlString(h, out c); return c; }
        static Color A(Color c, float a) { return new Color(c.r, c.g, c.b, a); }

        // ------------------------------------------------------------------ the style set
        public sealed class Set
        {
            public GUIStyle Title, H2, Label, Small, Wrap, Button, ButtonOn, ButtonC, ButtonOnC, ButtonWrap, ButtonBig, TabOff, TabOn,
                            ChipCap, ChipVal, Mono, Tip, Flat, Field, ButtonSide, ButtonSideOn, SectionHead,
                            Hand;   // the display face (Caveat SemiBold, SIL OFL; Latin and Cyrillic): the intro hint and the menu labels (Intro polish, items 2 and 5)
        }

        enum Kind { Pill, PillOn, Big, Tab, TabOn, Ghost }

        static Set current;
        static string builtFor;
        static readonly Dictionary<GUIStyle, Kind> kinds = new Dictionary<GUIStyle, Kind>();
        static readonly Dictionary<GUIStyle, GUIStyle> disabledTwins = new Dictionary<GUIStyle, GUIStyle>();

        /// <summary>Bumped on every rebuild (language change): the HUD re-reads the style set when this differs from its copy.</summary>
        public static int Version { get; private set; }

        /// <summary>Autotest: pretend the mouse is here (virtual canvas units); null = real mouse.</summary>
        public static Vector2? HoverOverride;

        /// <summary>The style set; built on first use and again when the UI language changes (Cyrillic needs another face).</summary>
        public static Set Styles()
        {
            if (current == null || builtFor != Loc.Language) Build();
            return current;
        }

        static Font Load(string name) { return Resources.Load<Font>(name); }

        static void Build()
        {
            builtFor = Loc.Language; Version++;
            kinds.Clear(); disabledTwins.Clear(); shrunk.Clear();
            // Bricolage Grotesque has no Cyrillic: Russian uses IBM Plex Sans (same family as the mono face, full Cyrillic)
            bool ru = Loc.Language == "ru";
            Font sans = Load(ru ? "IBMPlexSans-Medium" : "BricolageGrotesque12pt-Medium");
            Font sansStrong = Load(ru ? "IBMPlexSans-SemiBold" : "BricolageGrotesque12pt-SemiBold");
            Font mono = Load("IBMPlexMono-Medium");
            Font monoStrong = Load("IBMPlexMono-SemiBold");

            // The default skin's button / text field styles carry a grey plate in `background` AND in the high-DPI slot (`scaledBackgrounds`, used when the screen has more than one pixel per
            // point: Windows display scaling above 100 %, the editor Game view). Unity 6 does not let code clear the second slot, so no style of ours is a COPY of a default one: they are
            // built from an empty GUIStyle and have no plate of their own at all (batch item 3: the flat mid-grey plate over the icon of every button).
            Debug.Log("[UiStyle] styles are built from empty GUIStyles (no default skin plate); screen dpi " + Screen.dpi);

            // selection / cursor colours of text fields
            GUI.skin.settings.cursorColor = Paper;
            GUI.skin.settings.selectionColor = A(Paper, 0.30f);

            ThemeScrollbars();

            var s = new Set();
            // Bricolage / Plex lines are taller than the old default font: one pixel less vertical margin keeps the dense panels (template editor) inside their frame
            s.Label = new GUIStyle(GUI.skin.label) { font = sans, fontSize = Body, richText = true, wordWrap = true, margin = new RectOffset(4, 4, 1, 1) };
            Colors(s.Label, Paper);
            s.Title = new GUIStyle(GUI.skin.label) { font = sansStrong, fontSize = TitleSize };
            Colors(s.Title, Paper);
            s.H2 = new GUIStyle(s.Label) { font = sansStrong };
            Colors(s.H2, Paper);
            s.Small = new GUIStyle(s.Label) { fontSize = Small, wordWrap = false };
            Colors(s.Small, Muted);
            s.Wrap = new GUIStyle(s.Small) { wordWrap = true };
            s.Mono = new GUIStyle(s.Label) { font = mono, fontSize = Small, wordWrap = false };
            Colors(s.Mono, Paper);
            s.ChipCap = new GUIStyle(s.Mono) { fontSize = Caption, padding = new RectOffset(0, 0, 0, 0), alignment = TextAnchor.UpperLeft };
            Colors(s.ChipCap, Muted);
            s.ChipVal = new GUIStyle(s.Mono) { font = monoStrong, fontSize = 17, padding = new RectOffset(0, 0, 0, 0), alignment = TextAnchor.MiddleLeft };
            Colors(s.ChipVal, Paper);
            s.Tip = new GUIStyle(s.Wrap) { fontSize = Small, padding = new RectOffset(12, 12, 8, 8) };
            Colors(s.Tip, Paper);
            s.Hand = new GUIStyle { font = Load("Caveat-SemiBold"), fontSize = HandSize, alignment = TextAnchor.MiddleCenter, wordWrap = false, richText = false };
            Colors(s.Hand, Paper);
            s.Flat = new GUIStyle();
            Reg(s.Flat, Kind.Ghost);
            var tf = GUI.skin.textField;
            s.Field = new GUIStyle { font = sans, fontSize = Small + 1, padding = new RectOffset(10, 10, 4, 4), margin = new RectOffset(tf.margin.left, tf.margin.right, tf.margin.top, tf.margin.bottom), richText = false, wordWrap = false };
            Colors(s.Field, Paper);

            s.Button = ButtonStyle(sans, 15, TextAnchor.MiddleLeft, new RectOffset(12, 12, 4, 4), Paper);
            Reg(s.Button, Kind.Pill);
            s.ButtonWrap = new GUIStyle(s.Button) { wordWrap = true };
            Reg(s.ButtonWrap, Kind.Pill);
            s.ButtonOn = ButtonStyle(sansStrong, 15, TextAnchor.MiddleLeft, new RectOffset(12, 12, 4, 4), Paper);
            Reg(s.ButtonOn, Kind.PillOn);
            s.ButtonC = ButtonStyle(sans, 15, TextAnchor.MiddleCenter, new RectOffset(4, 4, 4, 4), Paper);
            Reg(s.ButtonC, Kind.Pill);
            s.ButtonOnC = ButtonStyle(sansStrong, 15, TextAnchor.MiddleCenter, new RectOffset(4, 4, 4, 4), Paper);
            Reg(s.ButtonOnC, Kind.PillOn);
            s.ButtonSide = ButtonStyle(sans, 15, TextAnchor.MiddleLeft, new RectOffset(12, 30, 4, 4), Paper);   // right padding: the slide-out arrow lives there (a long label shrinks before it touches the arrow)
            Reg(s.ButtonSide, Kind.Pill);
            s.ButtonSideOn = ButtonStyle(sansStrong, 15, TextAnchor.MiddleLeft, new RectOffset(12, 30, 4, 4), Paper);
            Reg(s.ButtonSideOn, Kind.PillOn);
            s.ButtonBig = ButtonStyle(sansStrong, 24, TextAnchor.MiddleCenter, new RectOffset(16, 16, 4, 4), Paper);
            s.ButtonBig.fixedHeight = 56;
            Reg(s.ButtonBig, Kind.Big);
            s.TabOff = ButtonStyle(sans, 15, TextAnchor.MiddleCenter, new RectOffset(4, 4, 4, 4), Muted);
            s.TabOff.hover.textColor = s.TabOff.active.textColor = Paper;
            Reg(s.TabOff, Kind.Tab);
            s.TabOn = ButtonStyle(sansStrong, 15, TextAnchor.MiddleCenter, new RectOffset(4, 4, 4, 4), Paper);
            Reg(s.TabOn, Kind.TabOn);
            s.SectionHead = ButtonStyle(sansStrong, 15, TextAnchor.MiddleLeft, new RectOffset(12, 4, 4, 4), Paper);   // a folding section header: a tab that reads left to right
            s.SectionHead.hover.textColor = s.SectionHead.active.textColor = Paper;
            Reg(s.SectionHead, Kind.Tab);
            current = s;
        }

        static void Reg(GUIStyle st, Kind k) { kinds[st] = k; }

        static Texture2D scrollTrack, scrollThumb, scrollThumbHot;

        /// <summary>Pill texture for a 9-slice (radius = half the size): scrollbar track and thumb.</summary>
        static Texture2D PillTexture(Color c)
        {
            const int n = 10;
            var t = new Texture2D(n, n) { hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var px = new Color[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = x + 0.5f - n * 0.5f, dy = y + 0.5f - n * 0.5f;
                    float a = Mathf.Clamp01(n * 0.5f - Mathf.Sqrt(dx * dx + dy * dy) + 0.5f);   // 1 px anti-aliased edge
                    px[y * n + x] = new Color(c.r, c.g, c.b, c.a * a);
                }
            t.SetPixels(px); t.Apply();
            return t;
        }

        /// <summary>Scrollbars in the palette: a quiet track and a rounded thumb (the default skin's grey bars are the old look).</summary>
        static void ThemeScrollbars()
        {
            if (scrollTrack == null)
            {
                scrollTrack = PillTexture(A(Ink, 0.55f));
                scrollThumb = PillTexture(LineStrong);
                scrollThumbHot = PillTexture(Muted);
            }
            // our own styles, not edited copies of the default ones (their high-DPI textures would show instead of ours on a scaled screen)
            var skin = GUI.skin;
            skin.verticalScrollbar = ScrollBar(true); skin.horizontalScrollbar = ScrollBar(false);
            skin.verticalScrollbarThumb = ScrollThumb(true); skin.horizontalScrollbarThumb = ScrollThumb(false);
        }

        static GUIStyle ScrollBar(bool vertical)
        {
            var st = new GUIStyle { border = new RectOffset(5, 5, 5, 5), stretchWidth = !vertical, stretchHeight = vertical };
            st.normal.background = st.hover.background = st.active.background = st.focused.background = scrollTrack;
            if (vertical) st.fixedWidth = 10f; else st.fixedHeight = 10f;
            return st;
        }

        static GUIStyle ScrollThumb(bool vertical)
        {
            var st = new GUIStyle { border = new RectOffset(5, 5, 5, 5) };
            st.normal.background = scrollThumb; st.focused.background = scrollThumb; st.hover.background = st.active.background = scrollThumbHot;
            if (vertical) st.fixedWidth = 10f; else st.fixedHeight = 10f;
            return st;
        }

        static readonly Dictionary<long, GUIStyle> shrunk = new Dictionary<long, GUIStyle>();

        /// <summary>A long caption on a single-line button gets a smaller size (never below Caption) instead of being cut off; wrapping styles are left alone.</summary>
        static GUIStyle FitStyle(GUIStyle st, GUIContent c, float width)
        {
            if (st.wordWrap || st.CalcSize(c).x <= width) return st;
            for (int size = st.fontSize - 1; size >= Caption; size--)
            {
                long key = ((long)System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(st) << 8) | (uint)size;
                GUIStyle t;
                if (!shrunk.TryGetValue(key, out t)) { t = new GUIStyle(st) { fontSize = size }; shrunk[key] = t; }
                if (size == Caption || t.CalcSize(c).x <= width) return t;
            }
            return st;
        }

        /// <summary>One line of text cut to a width with an ellipsis (plain text only); the full text belongs in a tooltip.</summary>
        public static string Ellipsize(string text, GUIStyle st, float width)
        {
            if (string.IsNullOrEmpty(text) || st.CalcSize(new GUIContent(text)).x <= width) return text;
            int lo = 0, hi = text.Length;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) / 2;
                if (st.CalcSize(new GUIContent(text.Substring(0, mid) + "…")).x <= width) lo = mid; else hi = mid - 1;
            }
            return text.Substring(0, lo).TrimEnd() + "…";
        }

        static GUIStyle ButtonStyle(Font f, int size, TextAnchor align, RectOffset pad, Color text)
        {
            var d = GUI.skin.button;   // only the layout numbers are taken over from the default skin, never the object (it carries the grey plate)
            var b = new GUIStyle { font = f, fontSize = size, alignment = align, padding = pad, margin = new RectOffset(d.margin.left, d.margin.right, d.margin.top, d.margin.bottom), richText = true, wordWrap = false };
            Colors(b, text);
            return b;
        }

        static void ClearBackgrounds(GUIStyle st)
        {
            st.normal.background = st.hover.background = st.active.background = st.focused.background = null;
            st.onNormal.background = st.onHover.background = st.onActive.background = st.onFocused.background = null;
        }

        static void Colors(GUIStyle st, Color c)
        {
            st.normal.textColor = st.hover.textColor = st.active.textColor = st.focused.textColor = c;
            st.onNormal.textColor = st.onHover.textColor = st.onActive.textColor = st.onFocused.textColor = c;
        }

        static GUIStyle DisabledTwin(GUIStyle st)
        {
            GUIStyle t;
            if (disabledTwins.TryGetValue(st, out t)) return t;
            t = new GUIStyle(st);
            Colors(t, Muted);
            disabledTwins[st] = t;
            return t;
        }

        // ------------------------------------------------------------------ primitives
        /// <summary>Opacity applied to every primitive below (a whole block fading in or out: the map menu's plate, Intro polish item 1).
        /// GUI.DrawTexture with an explicit colour ignores GUI.color, so a fade sets both (GameHud.BeginFade / EndFade).</summary>
        public static float Fade = 1f;

        /// <summary>Filled rounded rectangle (radius 0 = square).</summary>
        public static void Round(Rect r, Color c, float radius)
        {
            if (r.width <= 0f || r.height <= 0f) return;
            c.a *= Fade;
            GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, c, 0f, Mathf.Min(radius, Mathf.Min(r.width, r.height) * 0.5f));
        }

        /// <summary>1 px outline of a rounded rectangle (inside the rectangle).</summary>
        public static void Ring(Rect r, Color c, float radius, float width = Hairline)
        {
            if (r.width <= 2f || r.height <= 2f) return;
            c.a *= Fade;
            GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, c, width, Mathf.Min(radius, Mathf.Min(r.width, r.height) * 0.5f));
        }

        /// <summary>Flat colour rectangle (bars, lines).</summary>
        public static void Fill(Rect r, Color c)
        {
            var old = GUI.color; c.a *= Fade; GUI.color = c;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = old;
        }

        /// <summary>The one shadow style: three stacked soft layers, a little lower than the element.</summary>
        public static void Shadow(Rect r, float radius)
        {
            for (int i = 0; i < 3; i++)
            {
                float grow = 2f + i * 3.5f;
                var s = new Rect(r.x - grow, r.y - grow + 3f, r.width + grow * 2f, r.height + grow * 2f);
                Round(s, new Color(0f, 0f, 0f, 0.11f - i * 0.03f), radius + grow);
            }
        }

        /// <summary>Panel: shadow, fill, 1 px hairline. `fill` defaults to the panel colour (slightly translucent so the map hints through).</summary>
        public static void DrawPanel(Rect r, Color? fill = null, float radius = RadiusPanel)
        {
            if (Event.current.type != EventType.Repaint) return;
            Shadow(r, radius);
            Round(r, fill ?? A(Panel, 0.97f), radius);
            Ring(r, Line, radius);
        }

        /// <summary>Chip: raised rounded plate with a hairline; hovered chips get the underline.</summary>
        public static void DrawChip(Rect r, bool hover)
        {
            if (Event.current.type != EventType.Repaint) return;
            Round(r, hover ? A(Raised, 1f) : A(Raised, 0.85f), RadiusSmall);
            Ring(r, hover ? LineStrong : Line, RadiusSmall);
            if (hover) DrawUnderline(r, 10f);
        }

        /// <summary>2 px accent underline along the bottom of a rectangle, inset from both ends.</summary>
        public static void DrawUnderline(Rect r, float inset)
        {
            inset = Mathf.Min(inset, r.width * 0.25f);
            Fill(new Rect(r.x + inset, r.yMax - 5f, r.width - inset * 2f, Underline), Paper);
        }

        /// <summary>Progress bar: pill track (hairline colour) and a fill; `fill` defaults to paper cream, low values pass Danger.</summary>
        public static void DrawBar(Rect r, float fraction, Color? fill = null)
        {
            if (Event.current.type != EventType.Repaint) return;
            float rad = r.height * 0.5f;
            Round(r, A(Ink, 0.85f), rad);
            fraction = Mathf.Clamp01(fraction);
            if (fraction > 0f) Round(new Rect(r.x, r.y, Mathf.Max(r.height, r.width * fraction), r.height), fill ?? Paper, rad);
            Ring(r, Line, rad);
        }

        /// <summary>Tooltip plate: darkest ground, hairline, shadow.</summary>
        public static void DrawTooltip(Rect r)
        {
            if (Event.current.type != EventType.Repaint) return;
            Shadow(r, RadiusSmall);
            Round(r, A(Ink, 0.985f), RadiusSmall);
            Ring(r, LineStrong, RadiusSmall);
        }

        /// <summary>Toast plate: raised panel with an accent underline.</summary>
        public static void DrawToast(Rect r)
        {
            if (Event.current.type != EventType.Repaint) return;
            Shadow(r, RadiusPanel);
            Round(r, Raised, RadiusPanel);
            Ring(r, LineStrong, RadiusPanel);
            Fill(new Rect(r.x + 14f, r.yMax - 5f, r.width - 28f, Underline), Paper);
        }

        /// <summary>Field plate under a text field (the field style itself draws no background).</summary>
        public static void DrawField(Rect r, bool focused)
        {
            if (Event.current.type != EventType.Repaint) return;
            Round(r, Ink, RadiusSmall);
            Ring(r, focused ? Paper : LineStrong, RadiusSmall);
        }

        /// <summary>Hairline across a rectangle (list-row separator).</summary>
        public static void DrawHairline(Rect r) { Fill(new Rect(r.x, r.y, r.width, Hairline), Line); }

        /// <summary>Uppercase for small labels (IMGUI cannot track letters out; the mono face carries the look).</summary>
        public static string Caps(string s) { return string.IsNullOrEmpty(s) ? s : s.ToUpperInvariant(); }

        // ------------------------------------------------------------------ mouse
        /// <summary>Mouse in the coordinates of the control being drawn (inside areas / scroll views too). Autotest hover overrides it.</summary>
        public static Vector2 LocalMouse()
        {
            if (HoverOverride.HasValue) return HoverOverride.Value - GUIUtility.GUIToScreenPoint(Vector2.zero);
            return Event.current.mousePosition;
        }

        public static bool IsHover(Rect r) { return GUI.enabled && r.Contains(LocalMouse()); }

        // ------------------------------------------------------------------ the button
        public static bool Button(Rect r, string text, GUIStyle st, string icon = null) { return Button(r, new GUIContent(text), st, icon); }

        /// <summary>
        /// A button on a notebook page (the cycle summary, the legacy cards; Docs/UI_STYLE.md section 10): an ink outline (1.5 px, hover 2.5 px: "hover = a slightly
        /// thicker ink line", pressed: a faint ink wash) with ink text in `inkText`; disabled = pencil grey. Same click rules as Button.
        /// </summary>
        public static bool PageButton(Rect r, string text, GUIStyle inkText)
        {
            var ev = Event.current;
            int id = GUIUtility.GetControlID(FocusType.Passive);
            bool enabled = GUI.enabled, clicked = false;
            switch (ev.type)
            {
                case EventType.MouseDown:
                    if (enabled && ev.button == 0 && r.Contains(ev.mousePosition)) { GUIUtility.hotControl = id; ev.Use(); }
                    break;
                case EventType.MouseUp:
                    if (GUIUtility.hotControl == id) { GUIUtility.hotControl = 0; ev.Use(); if (enabled && r.Contains(ev.mousePosition)) { clicked = true; GUI.changed = true; } }
                    break;
                case EventType.Repaint:
                {
                    bool hover = enabled && r.Contains(LocalMouse()) && (GUIUtility.hotControl == 0 || GUIUtility.hotControl == id);
                    bool pressed = enabled && GUIUtility.hotControl == id && r.Contains(LocalMouse());
                    Color ink = enabled ? PageInk : PagePencil;
                    if (pressed) Fill(r, new Color(ink.r, ink.g, ink.b, 0.10f));
                    float w = hover ? 2.5f : 1.5f;
                    Fill(new Rect(r.x, r.y, r.width, w), ink); Fill(new Rect(r.x, r.yMax - w, r.width, w), ink);
                    Fill(new Rect(r.x, r.y, w, r.height), ink); Fill(new Rect(r.xMax - w, r.y, w, r.height), ink);
                    var st = new GUIStyle(inkText) { alignment = TextAnchor.MiddleCenter, wordWrap = false };
                    st.normal.textColor = ink;
                    st.Draw(r, new GUIContent(text), false, false, false, false);
                    break;
                }
            }
            return clicked;
        }
        static readonly Color PageInk = Hex("#141414"), PagePencil = Hex("#575757");   // = NotebookPalette.HexInk / HexPencilText (pages are paper, not the HUD ground)

        /// <summary>
        /// Button with the five states of the spec (normal / hover / pressed / disabled / active) and the underline rule.
        /// The style passed in says which family it is (pill, active pill, big pill, tab, active tab, ghost).
        /// Returns true on the frame the mouse is released over it.
        /// </summary>
        public static bool Button(Rect r, GUIContent c, GUIStyle st, string icon = null)
        {
            var ev = Event.current;
            int id = GUIUtility.GetControlID(FocusType.Passive);
            bool enabled = GUI.enabled;
            Kind k;
            if (!kinds.TryGetValue(st, out k)) k = Kind.Pill;
            bool clicked = false;
            switch (ev.type)
            {
                case EventType.MouseDown:
                    if (enabled && ev.button == 0 && r.Contains(ev.mousePosition)) { GUIUtility.hotControl = id; ev.Use(); }
                    break;
                case EventType.MouseUp:
                    if (GUIUtility.hotControl == id)
                    {
                        GUIUtility.hotControl = 0; ev.Use();
                        if (enabled && r.Contains(ev.mousePosition)) { clicked = true; GUI.changed = true; }
                    }
                    break;
                case EventType.Repaint:
                {
                    bool hover = enabled && r.Contains(LocalMouse()) && (GUIUtility.hotControl == 0 || GUIUtility.hotControl == id);
                    bool pressed = enabled && GUIUtility.hotControl == id && r.Contains(LocalMouse());
                    PaintButton(r, c, st, k, enabled, hover, pressed, icon);
                    break;
                }
            }
            return clicked;
        }

        /// <summary>GUILayout version: reserves the rectangle the same way GUILayout.Button does.</summary>
        public static bool LayoutButton(string text, GUIStyle st, params GUILayoutOption[] options) { return LayoutButton(new GUIContent(text), st, options); }

        /// <summary>Layout button with an icon: the caller gives a width (GUILayout.Width), the icon box is added to the text width otherwise.</summary>
        public static bool LayoutButton(GUIContent c, GUIStyle st, string icon, params GUILayoutOption[] options)
        {
            Rect r = GUILayoutUtility.GetRect(c, st, options);
            return Button(r, c, st, icon);
        }

        public static bool LayoutButton(GUIContent c, GUIStyle st, params GUILayoutOption[] options)
        {
            Rect r = GUILayoutUtility.GetRect(c, st, options);
            return Button(r, c, st);
        }

        static void PaintButton(Rect r, GUIContent c, GUIStyle st, Kind k, bool enabled, bool hover, bool pressed, string icon)
        {
            if (k == Kind.Ghost) return;
            bool tab = k == Kind.Tab || k == Kind.TabOn;
            bool on = k == Kind.PillOn || k == Kind.TabOn;
            float rad = Mathf.Min(r.height * 0.5f, k == Kind.Big ? RadiusPillBig : RadiusPillMax);
            if (!tab)
            {
                if (!enabled) Ring(r, A(Line, 0.9f), rad);
                else
                {
                    Color fill = pressed ? A(Ink, 0.55f) : on ? A(Paper, hover ? 0.15f : 0.11f) : A(Paper, hover ? 0.09f : 0.05f);
                    Round(r, fill, rad);
                    Ring(r, on ? Paper : (hover || pressed) ? Muted : LineStrong, rad);
                }
            }
            var textR = r; Rect iconR = default(Rect); bool hasIcon = !string.IsNullOrEmpty(icon);
            if (hasIcon)
            {
                // icon at the left end (Docs/UI_STYLE.md section 9), the caption in what is left; a disabled button dims its icon like its text
                float ib = Mathf.Min(IconBox, r.height - 8f);
                iconR = new Rect(r.x + (tab ? 6f : Mathf.Max(8f, rad * 0.5f)), r.y + (r.height - ib) * 0.5f, ib, ib);
                textR = new Rect(r.x + ib + 5f, r.y, r.width - ib - 5f, r.height);
            }
            var drawSt = FitStyle(enabled ? st : DisabledTwin(st), c, textR.width);
            var drawC = c;
            if (!drawSt.wordWrap && c.text != null && c.text.IndexOf('<') < 0 && drawSt.CalcSize(c).x > textR.width)   // too long even at the smallest size: cut with an ellipsis (plain text only), never clipped mid-letter
                drawC = new GUIContent(Ellipsize(c.text, drawSt, textR.width - drawSt.padding.left - drawSt.padding.right), c.tooltip);
            drawSt.Draw(textR, drawC, hover, pressed, false, false);
            if (hasIcon) Icons.Draw(iconR, icon, enabled ? 1f : 0.45f);   // the icon is the last thing drawn on the button: nothing can cover (or cut) it
            if (enabled && (hover || on || pressed)) DrawUnderline(r, tab ? 6f : rad * 0.8f);
        }

        /// <summary>Text field with its plate: GUI.TextField with the Field style, the plate drawn first.</summary>
        public static string TextField(Rect r, string text, int maxLength, GUIStyle field)
        {
            DrawField(r, GUI.GetNameOfFocusedControl() == "hud_text");
            return GUI.TextField(r, text, maxLength, field);
        }

        public static string LayoutTextField(string text, int maxLength, GUIStyle field, params GUILayoutOption[] options)
        {
            Rect r = GUILayoutUtility.GetRect(new GUIContent(text), field, options);
            return TextField(r, text, maxLength, field);
        }
    }
}
