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

        GUIStyle box, title, h2, label, small, wrap, button, buttonOn, buttonC, buttonOnC, buttonWrap, buttonBig, chipCap, chipVal, tipStyle, flat, tabOff;
        Texture2D bg, bgAmber, bgAmberHot, bgTip, white;
        static readonly Color Amber = new Color(0.95f, 0.78f, 0.30f), Muted = new Color(0.62f, 0.64f, 0.70f);

        static Texture2D Tex(Color c) { var t = new Texture2D(1, 1); t.SetPixel(0, 0, c); t.Apply(); return t; }

        void Styles()
        {
            if (box != null) return;
            bg = Tex(new Color(0.07f, 0.085f, 0.11f, 0.95f));
            bgAmber = Tex(Amber);
            bgAmberHot = Tex(new Color(1f, 0.86f, 0.45f));
            bgTip = Tex(new Color(0.02f, 0.02f, 0.03f, 0.98f));
            white = Tex(Color.white);
            box = new GUIStyle(GUI.skin.box) { padding = new RectOffset(14, 14, 10, 10) };
            box.normal.background = bg;
            title = new GUIStyle(GUI.skin.label) { fontSize = 22, fontStyle = FontStyle.Bold };
            title.normal.textColor = Color.white;
            label = new GUIStyle(GUI.skin.label) { fontSize = 16, richText = true, wordWrap = true };
            label.normal.textColor = new Color(0.92f, 0.92f, 0.94f);
            h2 = new GUIStyle(label) { fontStyle = FontStyle.Bold };
            h2.normal.textColor = Amber;
            small = new GUIStyle(label) { fontSize = 14, wordWrap = false };
            small.normal.textColor = new Color(0.78f, 0.79f, 0.83f);
            wrap = new GUIStyle(small) { wordWrap = true };
            button = new GUIStyle(GUI.skin.button) { fontSize = 15, alignment = TextAnchor.MiddleLeft, padding = new RectOffset(10, 10, 4, 4), richText = true };
            buttonWrap = new GUIStyle(button) { wordWrap = true };   // long captions grow the button instead of overflowing
            buttonOn = Highlighted(button);
            buttonC = new GUIStyle(button) { alignment = TextAnchor.MiddleCenter, padding = new RectOffset(4, 4, 4, 4) };
            buttonOnC = Highlighted(buttonC);
            tabOff = new GUIStyle(buttonC);
            buttonBig = new GUIStyle(GUI.skin.button) { fontSize = 24, fixedHeight = 56 };
            chipCap = new GUIStyle(small) { fontSize = 12, padding = new RectOffset(0, 0, 0, 0), alignment = TextAnchor.UpperLeft };
            chipCap.normal.textColor = Muted;
            chipVal = new GUIStyle(label) { fontSize = 17, wordWrap = false, padding = new RectOffset(0, 0, 0, 0), alignment = TextAnchor.MiddleLeft };
            tipStyle = new GUIStyle(wrap) { fontSize = 14, padding = new RectOffset(10, 10, 7, 7) };
            tipStyle.normal.textColor = new Color(0.95f, 0.95f, 0.97f);
            tipStyle.normal.background = bgTip;
            flat = new GUIStyle();
        }

        GUIStyle Highlighted(GUIStyle from)
        {
            var s = new GUIStyle(from);
            s.normal.background = bgAmber; s.hover.background = bgAmberHot; s.active.background = bgAmberHot; s.focused.background = bgAmber;
            var dark = new Color(0.08f, 0.08f, 0.09f);
            s.normal.textColor = dark; s.hover.textColor = dark; s.active.textColor = dark; s.focused.textColor = dark;
            return s;
        }

        Rect Area(Rect r) { uiRects.Add(r); GUI.Box(r, GUIContent.none, box); return r; }

        void Fill(Rect r, Color c)
        {
            var old = GUI.color; GUI.color = c;
            GUI.DrawTexture(r, white);
            GUI.color = old;
        }

        // ------------------------------------------------------------------ tooltips (own system: works on disabled controls and can be driven by the autotest)
        struct TipEntry { public Rect R; public string Text; public Rect Bounds; }
        readonly List<TipEntry> tips = new List<TipEntry>();
        Rect tipBounds = new Rect(0, 0, 100000, 100000);
        Vector2? hoverOverride;

        /// <summary>Autotest: pretend the mouse is at this point of the virtual canvas (VirtualHeight units tall); null = use the real mouse.</summary>
        public void SetHover(Vector2? virtualPoint) { hoverOverride = virtualPoint; }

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

        void DrawTooltip(float W, float H)
        {
            Vector2 m = MouseV();
            for (int i = tips.Count - 1; i >= 0; i--)
            {
                var t = tips[i];
                if (!t.R.Contains(m) || !t.Bounds.Contains(m)) continue;
                var content = new GUIContent(t.Text);
                float w = Mathf.Min(380f, tipStyle.CalcSize(content).x + 4f);
                float h = tipStyle.CalcHeight(content, w);
                float x = Mathf.Min(m.x + 16f, W - w - 6f), y = m.y + 22f;
                if (y + h > H - 6f) y = m.y - h - 10f;
                var r = new Rect(Mathf.Max(6f, x), Mathf.Max(6f, y), w, h);
                GUI.Box(r, content, tipStyle);
                return;
            }
        }

        // ------------------------------------------------------------------ layout helpers
        /// <summary>Slide-out panel frame (one at a time, left of the map, right of the side buttons). Returns the content rectangle to put a GUILayout area into.</summary>
        float reservedBottom = LogH + 16f;

        /// <summary>Slide-out panels stop above the army bar when it is shown (it stands at the bottom centre).</summary>
        void ReserveBottom()
        {
            int g = CurrentArmyGroup();
            bool bar = g != 0 && DeleteGroupCommand.FindGroup(Root.Player, g) != null;
            reservedBottom = Mathf.Max(LogH + 16f, bar ? ArmyBarH + 16f : (CanFormArmy(g) ? 64f : 0f));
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
            if (GUI.Button(close, "X", buttonC)) panel = Panel.None;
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
                if (GUILayout.Button(names[i], i == selected ? buttonOnC : tabOff, GUILayout.Height(30))) selected = i;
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
            Fill(r, new Color(1f, 1f, 1f, 0.12f));
            Fill(new Rect(r.x, r.y, r.width * Mathf.Clamp01(fraction), r.height), Amber);
        }

        void Section(string text) { GUILayout.Space(6); GUILayout.Label(text, h2); }

        // ------------------------------------------------------------------ formatting
        static string Signed(long fx) { return fx >= 0 ? " <color=#8fd18f>+" + Fx.Format(fx, 1) + "</color>" : " <color=#ff8a7a>" + Fx.Format(fx, 1) + "</color>"; }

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

        static Color FlagColor(CountryState c)
        {
            Color col;
            return !string.IsNullOrEmpty(c.Color) && ColorUtility.TryParseHtmlString(c.Color, out col) ? col : Color.gray;
        }

        /// <summary>Flag placeholder: the country colour in a frame (there is no flag art yet; the colour comes from the country definition).</summary>
        void DrawFlag(Rect r, CountryState c, bool withTag)
        {
            Color col = FlagColor(c);
            Fill(r, new Color(0.95f, 0.95f, 0.97f, 0.9f));
            var inner = new Rect(r.x + 2, r.y + 2, r.width - 4, r.height - 4);
            Fill(inner, col);
            Fill(new Rect(inner.x, inner.y + inner.height * 0.62f, inner.width, inner.height * 0.38f), new Color(0f, 0f, 0f, 0.22f));   // lower band: a flag-like split
            if (!withTag) return;
            float lum = 0.299f * col.r + 0.587f * col.g + 0.114f * col.b;
            var st = new GUIStyle(label) { fontSize = Mathf.RoundToInt(Mathf.Min(20f, r.height * 0.42f)), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, wordWrap = false };
            st.normal.textColor = lum > 0.55f ? new Color(0.08f, 0.08f, 0.1f) : Color.white;
            GUI.Label(r, c.Tag, st);
        }
    }
}
