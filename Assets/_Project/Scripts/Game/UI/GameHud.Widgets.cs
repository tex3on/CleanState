using System.Collections.Generic;
using System.Text;
using GS.Core;
using UnityEngine;

namespace GS.Game
{
    // Styles, tooltips, tabs and small drawing helpers shared by every panel.
    public sealed partial class GameHud
    {
        const string TextFieldName = "hud_text";

        // Styles come from UiStyle (Docs/UI_STYLE.md); the fields keep the old names so every panel file reads the same.
        GUIStyle title, h2, label, small, wrap, button, buttonOn, buttonC, buttonOnC, buttonWrap, buttonBig, chipCap, chipVal, mono, tipStyle, flat, field, tabOff, tabOn, buttonSide, buttonSideOn, sectionHead, hand;
        int styleVersion = -1;
        static Color Muted { get { return UiStyle.Muted; } }

        void Styles()
        {
            var s = UiStyle.Styles();
            if (styleVersion == UiStyle.Version) return;
            styleVersion = UiStyle.Version;
            title = s.Title; h2 = s.H2; label = s.Label; small = s.Small; wrap = s.Wrap; mono = s.Mono;
            button = s.Button; buttonOn = s.ButtonOn; buttonC = s.ButtonC; buttonOnC = s.ButtonOnC; buttonWrap = s.ButtonWrap; buttonBig = s.ButtonBig;
            tabOff = s.TabOff; tabOn = s.TabOn; chipCap = s.ChipCap; chipVal = s.ChipVal; tipStyle = s.Tip; flat = s.Flat; field = s.Field; buttonSide = s.ButtonSide; buttonSideOn = s.ButtonSideOn; sectionHead = s.SectionHead; hand = s.Hand;
        }

        // every button of the HUD goes through these two: the five states and the underline rule live in UiStyle.Button
        bool Btn(Rect r, string text, GUIStyle st, string icon = null) { return UiStyle.Button(r, new GUIContent(text), st, icon); }
        bool Btn(Rect r, GUIContent c, GUIStyle st, string icon = null) { return UiStyle.Button(r, c, st, icon); }
        bool LBtn(string text, GUIStyle st, params GUILayoutOption[] o) { return UiStyle.LayoutButton(new GUIContent(text), st, o); }
        /// <summary>Layout button with an icon at its left end (army panel orders).</summary>
        bool LBtn(string icon, string text, GUIStyle st, params GUILayoutOption[] o) { return UiStyle.LayoutButton(new GUIContent(text), st, icon, o); }

        Rect Area(Rect r) { uiRects.Add(r); UiStyle.DrawPanel(r); return r; }

        void Fill(Rect r, Color c) { UiStyle.Fill(r, c); }

        // ------------------------------------------------------------------ tooltips (own system: works on disabled controls and can be driven by the autotest)
        struct TipEntry { public Rect R; public string Text; public Rect Bounds; }
        readonly List<TipEntry> tips = new List<TipEntry>();
        Rect tipBounds = new Rect(0, 0, 100000, 100000);
        Vector2? hoverOverride;   // mirrored into UiStyle so button hover looks follow it

        /// <summary>Autotest: pretend the mouse is at this point of the virtual canvas (VirtualHeight units tall); null = use the real mouse.</summary>
        public void SetHover(Vector2? virtualPoint) { hoverOverride = virtualPoint; UiStyle.HoverOverride = virtualPoint; }

        Vector2 MouseV()
        {
            if (hoverOverride.HasValue) return hoverOverride.Value;
            Vector2 m = GInput.MousePosition;
            return new Vector2(m.x / scale, (Screen.height - m.y) / scale);
        }

        /// <summary>Tooltip for a rectangle given in canvas coordinates (top bar, side buttons).</summary>
        void TipRoot(Rect r, string text)
        {
            if (Event.current.type != EventType.Repaint || string.IsNullOrEmpty(text)) return;
            tips.Add(new TipEntry { R = r, Text = text, Bounds = tipBounds });
        }

        /// <summary>Tooltip for the control that was just drawn with GUILayout (any nesting of areas and scroll views).</summary>
        void Tip(string text)
        {
            if (Event.current.type != EventType.Repaint || string.IsNullOrEmpty(text)) return;
            Rect l = GUILayoutUtility.GetLastRect();
            // GUIToScreenPoint(zero) = offset of the enclosing areas / scroll views in canvas units: it applies the GUI.matrix scale only to the point it is given,
            // so the rectangle is that offset + the layout rect. (It used to be GUIToScreenPoint(l.position) / scale: wrong at every scale but 1, so tooltips of
            // GUILayout controls only worked at 1600x900 and were shifted at 1280x720 and 1920x1080.)
            Vector2 o = GUIUtility.GUIToScreenPoint(Vector2.zero);
            tips.Add(new TipEntry { R = new Rect(o.x + l.x, o.y + l.y, l.width, l.height), Text = text, Bounds = tipBounds });
        }

        /// <summary>
        /// Where a tooltip of size (w, h) goes for the control `c` under the mouse `m` (Docs/UI_STYLE.md section 6). Rules, in this order:
        /// 1. never on the control it describes (a tip over its own button hides what the player is about to press);
        /// 2. as little as possible over ANY HUD block (side buttons, panels, the log, the army panel, the block that holds the control too): a tip that half covers a row of
        ///    text leaves fragments of it, so the candidate that covers the least HUD area wins (below the hotbar, beside or above a panel: on the bare map);
        /// 3. close to the mouse.
        /// Candidates: below / above / right / left of the control, and (for a control inside a panel) around the whole panel `bounds`.
        /// </summary>
        Rect PlaceTooltip(Rect c, Rect bounds, Vector2 m, float w, float h, float W, float H)
        {
            var avoid = new Rect(c.x - 2f, c.y - 2f, c.width + 4f, c.height + 4f);
            var cand = new List<Rect>();
            float[] xs = { Mathf.Clamp(m.x - 24f, 6f, Mathf.Max(6f, W - w - 6f)), c.x, c.xMax - w, PanelX, c.xMax + 8f, c.x - w - 8f };   // PanelX: just right of the side buttons; c.x - w - 8: left of a control in the right column (above / below it)
            foreach (float x in xs)
                for (float shift = 0f; shift <= 56f; shift += 28f)   // a little further away when the nearest spots are taken by text (a label on a front line)
                { cand.Add(new Rect(x, c.yMax + 6f + shift, w, h)); cand.Add(new Rect(x, c.y - h - 6f - shift, w, h)); }
            float cy = c.center.y - h * 0.5f;
            cand.Add(new Rect(c.xMax + 8f, cy, w, h)); cand.Add(new Rect(c.x - w - 8f, cy, w, h));
            if (bounds.width < W - 1f && bounds.height < H - 1f)   // a control inside a panel: beside the whole panel keeps its text rows whole
            {
                float bx = Mathf.Clamp(c.center.x - w * 0.5f, 6f, Mathf.Max(6f, W - w - 6f)), by = Mathf.Clamp(c.center.y - h * 0.5f, 6f, Mathf.Max(6f, H - h - 6f));
                cand.Add(new Rect(bx, bounds.y - h - 8f, w, h)); cand.Add(new Rect(bx, bounds.yMax + 8f, w, h));
                cand.Add(new Rect(bounds.xMax + 8f, by, w, h)); cand.Add(new Rect(bounds.x - w - 8f, by, w, h));
            }
            Rect best = new Rect(-1000, -1000, w, h); float bestScore = float.MaxValue; bool any = false;
            foreach (var r0 in cand)
            {
                var r = new Rect(Mathf.Clamp(r0.x, 6f, Mathf.Max(6f, W - w - 6f)), Mathf.Clamp(r0.y, 6f, Mathf.Max(6f, H - h - 6f)), w, h);
                if (r.Overlaps(avoid)) continue;
                float score = 0f;
                foreach (var o in uiRects)
                {
                    float ox = Mathf.Min(r.xMax, o.xMax) - Mathf.Max(r.x, o.x), oy = Mathf.Min(r.yMax, o.yMax) - Mathf.Max(r.y, o.y);
                    if (ox > 0f && oy > 0f) score += ox * oy;
                }
                foreach (var o in tagRects)   // the labels on the front lines of the map are text too
                {
                    float ox = Mathf.Min(r.xMax, o.xMax) - Mathf.Max(r.x, o.x), oy = Mathf.Min(r.yMax, o.yMax) - Mathf.Max(r.y, o.y);
                    if (ox > 0f && oy > 0f) score += ox * oy;
                }
                score += (Mathf.Abs(r.center.x - m.x) + Mathf.Abs(r.center.y - m.y)) * 0.05f;
                if (score < bestScore) { bestScore = score; best = r; any = true; }
            }
            if (any) return best;
            float fx = Mathf.Min(m.x + 16f, W - w - 6f), fy = m.y + 22f;   // a control as big as the screen: beside the mouse
            if (fy + h > H - 6f) fy = m.y - h - 10f;
            return new Rect(Mathf.Max(6f, fx), Mathf.Max(6f, fy), w, h);
        }

        void DrawTooltip(float W, float H)
        {
            Vector2 m = MouseV();
            for (int i = tips.Count - 1; i >= 0; i--)
            {
                var t = tips[i];
                if (!t.R.Contains(m) || !t.Bounds.Contains(m)) continue;
                var content = new GUIContent(t.Text);
                float w = Mathf.Min(380f, tipStyle.CalcSize(content).x + 4f);   // CalcSize includes the 12 px side padding of the tip style
                float h = tipStyle.CalcHeight(content, w);
                var r = PlaceTooltip(t.R, t.Bounds, m, w, h, W, H);
                UiStyle.DrawTooltip(r);
                GUI.Label(r, content, tipStyle);
                return;
            }
        }

        // ------------------------------------------------------------------ long names
        readonly Dictionary<int, GUIStyle> nameStyles = new Dictionary<int, GUIStyle>();

        /// <summary>
        /// A country name in a fixed-width list column (Docs/UI_STYLE.md section 6): the label size, else smaller sizes down to the 13 px floor, else two lines at the floor size
        /// (the row gets two lines of height). Never clipped: "Объединённые Провинции Акландии" fits the 300 px column of the diplomacy list at 15 px.
        /// `after` is rich text appended after the bold name (a "peace" tag).
        /// </summary>
        void NameLabel(string name, float width, string after = "")
        {
            string txt = "<b>" + name + "</b>" + after;
            for (int size = label.fontSize; size >= UiStyle.Caption; size--)
            {
                var st = NameStyle(size, false);
                if (st.CalcSize(new GUIContent(txt)).x <= width - 8f) { GUILayout.Label(txt, st, GUILayout.Width(width)); return; }
            }
            GUILayout.Label(txt, NameStyle(UiStyle.Caption, true), GUILayout.Width(width), GUILayout.Height(2f * (UiStyle.Caption + 6f)));
        }

        GUIStyle NameStyle(int size, bool wrapped)
        {
            int key = size * 2 + (wrapped ? 1 : 0);
            GUIStyle st;
            if (!nameStyles.TryGetValue(key, out st) || styleVersion != nameStylesVersion) { if (styleVersion != nameStylesVersion) { nameStyles.Clear(); nameStylesVersion = styleVersion; } st = new GUIStyle(label) { fontSize = size, wordWrap = wrapped }; nameStyles[key] = st; }
            return st;
        }
        int nameStylesVersion = -1;

        // ------------------------------------------------------------------ layout helpers
        /// <summary>Slide-out panel frame (one at a time, left of the map, right of the side buttons). Returns the content rectangle to put a GUILayout area into.</summary>
        float reservedBottom = LogH + 16f;

        /// <summary>Slide-out panels stop above the army bar when it is shown (it stands at the bottom centre).</summary>
        void ReserveBottom()
        {
            int g = CurrentArmyGroup();
            bool bar = g != 0 && DeleteGroupCommand.FindGroup(Root.Player, g) != null;
            reservedBottom = Mathf.Max(LogH + 16f, bar ? ArmyBarHeight(g) + 16f : (CanFormArmy(g) ? 64f : 0f));
        }

        Rect BeginPanel(string heading, float wantW)
        {
            float W = Screen.width / scale;
            float w = Mathf.Min(wantW, W - PanelX - RightW - 14f);
            float t = 1f - (1f - slide) * (1f - slide);   // ease out
            float x = PanelX - (1f - t) * (w + 40f);
            var r = new Rect(x, TopH + 8f, w, VirtualHeight - TopH - 8f - reservedBottom);
            Area(r);
            tipBounds = r;
            GUI.Label(new Rect(r.x + 16, r.y + 10, w - 90, 32), heading, title);
            var close = new Rect(r.xMax - 46, r.y + 10, 34, 30);
            if (Btn(close, "X", buttonC)) panel = Panel.None;
            TipRoot(close, Loc.T("ui_tip_close"));
            return new Rect(r.x + 16, r.y + 52, w - 32, r.height - 64);
        }

        /// <summary>A row of tab buttons. `enabled`/`tipTexts` may be null. Returns the selected index.</summary>
        int Tabs(int selected, string[] names, string[] tipTexts, bool[] enabled)
        {
            GUILayout.BeginHorizontal();
            for (int i = 0; i < names.Length; i++)
            {
                GUI.enabled = enabled == null || enabled[i];
                if (LBtn(names[i], i == selected ? tabOn : tabOff, GUILayout.Height(30))) selected = i;
                if (tipTexts != null) Tip(tipTexts[i]);
                GUI.enabled = true;
            }
            GUILayout.EndHorizontal();
            return selected;
        }

        /// <summary>A thin progress bar as its own layout row.</summary>
        void Bar(float fraction, float height = 8f)
        {
            Rect r = GUILayoutUtility.GetRect(10f, height, GUILayout.ExpandWidth(true));
            UiStyle.DrawBar(r, fraction);
        }

        void Section(string text) { GUILayout.Space(4); UiStyle.DrawHairline(GUILayoutUtility.GetRect(10f, 1f, GUILayout.ExpandWidth(true))); GUILayout.Space(1); GUILayout.Label(text, h2); }   // 6 px in all, as before the style system

        // ------------------------------------------------------------------ formatting
        static string Signed(long fx) { return fx >= 0 ? " <color=" + UiStyle.HexGood + ">+" + Fx.Format(fx, 1) + "</color>" : " <color=" + UiStyle.HexBad + ">" + Fx.Format(fx, 1) + "</color>"; }

        /// <summary>Short number for the hotbar: 3,042 / 155K / 3.2M. The tooltip carries the exact value.</summary>
        static string Compact(long v)
        {
            long a = v < 0 ? -v : v;
            if (a < 100000) return v.ToString("N0");
            if (a < 1000000) return (v / 1000).ToString("N0") + "K";
            return (v / 1000000.0).ToString("0.0") + "M";
        }

        static string Pct(double fraction) { return (fraction >= 0 ? "+" : "") + (fraction * 100).ToString("0.#") + "%"; }

        string ModName(string key) { return Loc.T("ui_mod_" + key); }

        /// <summary>One line for an effect of a spirit, law or similar: "+20% Home defense".</summary>
        string EffectText(EffectDef e)
        {
            if (e.Type == "add_modifier") return Pct(e.Value) + " " + ModName(e.Key);
            return e.Type.Replace('_', ' ') + (string.IsNullOrEmpty(e.Key) ? "" : " " + Loc.T(e.Key)) + (e.Value != 0 ? " " + e.Value : "");
        }

        string EffectsText(List<EffectDef> effects)
        {
            if (effects == null || effects.Count == 0) return "";
            var sb = new StringBuilder();
            foreach (var e in effects) { if (sb.Length > 0) sb.Append('\n'); sb.Append(EffectText(e)); }
            return sb.ToString();
        }

        static string TemplateName(DivisionTemplate t) { return t.Name != null && t.Name.StartsWith("tpl_") ? Loc.T(t.Name) : t.Name; }

        static Color FlagColor(CountryState c) { return NotebookPalette.Of(c); }   // the same colour as the country's fill on the notebook map

        /// <summary>
        /// Flag placeholder. The hotbar flag (withTag): the country colour fills the window of the `flag_frame` icon, the frame is drawn over it and the country code stands in
        /// the window (real flags come later). Smaller flags in lists: a plain colour tile.
        /// </summary>
        void DrawFlag(Rect r, CountryState c, bool withTag)
        {
            Color col = FlagColor(c);
            if (withTag)
            {
                var box = new Rect(r.x, r.y, r.height, r.height);
                int px; Rect fr = Icons.Place(box, out px);
                float u = fr.width / 64f;                                               // the icon's window is x 14..49, y 18..45 of 64: the tint goes a little beyond it, the frame covers the edge
                var win = new Rect(fr.x + 12f * u, fr.y + 16f * u, 39f * u, 31f * u);
                Fill(win, col);                                                          // the upper half is the pure country colour: that is what identifies the country
                var band = new Rect(win.x, win.y + win.height * 0.48f, win.width, win.height * 0.52f);
                Fill(band, new Color(UiStyle.Ink.r, UiStyle.Ink.g, UiStyle.Ink.b, 0.9f));   // the code sits on a dark band: Paper on Ink is 12:1 whatever the country colour (on the raw tint LAB / TUG / TOM were 2.7-2.8:1)
                var st = new GUIStyle(mono) { fontSize = UiStyle.Caption, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, wordWrap = false };
                st.normal.textColor = UiStyle.Paper;
                GUI.Label(band, c.Tag, st);
                Icons.Draw(box, "flag_frame");
                return;
            }
            UiStyle.Round(r, UiStyle.Paper, UiStyle.RadiusSmall);
            var inner = new Rect(r.x + 2, r.y + 2, r.width - 4, r.height - 4);
            UiStyle.Round(inner, col, UiStyle.RadiusSmall - 1f);
            Fill(new Rect(inner.x + 2, inner.y + inner.height * 0.62f, inner.width - 4, inner.height * 0.38f - 2), new Color(0f, 0f, 0f, 0.22f));
        }
    }
}
