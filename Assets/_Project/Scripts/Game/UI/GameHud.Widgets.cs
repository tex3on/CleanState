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
        GUIStyle title, h2, label, small, wrap, button, buttonOn, buttonC, buttonOnC, buttonWrap, buttonBig, chipCap, chipVal, mono, tipStyle, flat, field, tabOff, tabOn, buttonSide, buttonSideOn;
        int styleVersion = -1;
        static Color Muted { get { return UiStyle.Muted; } }

        void Styles()
        {
            var s = UiStyle.Styles();
            if (styleVersion == UiStyle.Version) return;
            styleVersion = UiStyle.Version;
            title = s.Title; h2 = s.H2; label = s.Label; small = s.Small; wrap = s.Wrap; mono = s.Mono;
            button = s.Button; buttonOn = s.ButtonOn; buttonC = s.ButtonC; buttonOnC = s.ButtonOnC; buttonWrap = s.ButtonWrap; buttonBig = s.ButtonBig;
            tabOff = s.TabOff; tabOn = s.TabOn; chipCap = s.ChipCap; chipVal = s.ChipVal; tipStyle = s.Tip; flat = s.Flat; field = s.Field; buttonSide = s.ButtonSide; buttonSideOn = s.ButtonSideOn;
        }

        // every button of the HUD goes through these two: the five states and the underline rule live in UiStyle.Button
        bool Btn(Rect r, string text, GUIStyle st) { return UiStyle.Button(r, new GUIContent(text), st); }
        bool Btn(Rect r, GUIContent c, GUIStyle st) { return UiStyle.Button(r, c, st); }
        bool LBtn(string text, GUIStyle st, params GUILayoutOption[] o) { return UiStyle.LayoutButton(new GUIContent(text), st, o); }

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
                float x = Mathf.Min(m.x + 16f, W - w - 6f), y = m.y + 22f;
                if (y + h > H - 6f) y = m.y - h - 10f;
                var r = new Rect(Mathf.Max(6f, x), Mathf.Max(6f, y), w, h);
                UiStyle.DrawTooltip(r);
                GUI.Label(r, content, tipStyle);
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

        static Color FlagColor(CountryState c)
        {
            Color col;
            return !string.IsNullOrEmpty(c.Color) && ColorUtility.TryParseHtmlString(c.Color, out col) ? col : Color.gray;
        }

        /// <summary>Flag placeholder: the country colour in a frame (there is no flag art yet; the colour comes from the country definition).</summary>
        void DrawFlag(Rect r, CountryState c, bool withTag)
        {
            Color col = FlagColor(c);
            UiStyle.Round(r, UiStyle.Paper, UiStyle.RadiusSmall);
            var inner = new Rect(r.x + 2, r.y + 2, r.width - 4, r.height - 4);
            UiStyle.Round(inner, col, UiStyle.RadiusSmall - 1f);
            Fill(new Rect(inner.x + 2, inner.y + inner.height * 0.62f, inner.width - 4, inner.height * 0.38f - 2), new Color(0f, 0f, 0f, 0.22f));   // lower band: a flag-like split
            if (!withTag) return;
            float lum = 0.299f * col.r + 0.587f * col.g + 0.114f * col.b;
            var st = new GUIStyle(label) { fontSize = Mathf.RoundToInt(Mathf.Min(20f, r.height * 0.42f)), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, wordWrap = false };
            st.normal.textColor = lum > 0.55f ? UiStyle.Ink : Color.white;
            GUI.Label(r, c.Tag, st);
        }
    }
}
