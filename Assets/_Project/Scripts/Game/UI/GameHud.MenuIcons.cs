using System.Collections.Generic;
using UnityEngine;

namespace GS.Game
{
    // The map menu's ink icons (Intro polish, item 5). Each of the six menu landmasses carries an ink icon (Tools/ui/icons/menu_icons.py ->
    // Resources/Ink/menu_<icon>_<layer>[_bold].png) with its label under it in the display face: Cycles = hourglass, Sandbox = compass,
    // Load = bookmark, Settings = gear, Help = question mark, Quit = door. Hover: the icon grows to 110 % and its ink thickens (the bold texture
    // fades in; no glow), the region outline highlight stays. Click: the icon plays its micro animation (0.4 s: the gear turns, the hourglass flips,
    // the needle swings, the bookmark drops, the question mark bounces, the door opens), then the panel slides down from the top (0.35 s, ease-out).
    // Esc or a click outside: the panel slides back up (0.25 s) and the icon returns (0.3 s). All from AnimClock, continuous; "Map animations" off = instant.
    public sealed partial class GameHud
    {
        public const float IconSize = 52f, IconAnimSeconds = 0.4f, IconReturnSeconds = 0.3f, PanelSlideSeconds = 0.35f, PanelUpSeconds = 0.25f, HoverSeconds = 0.15f;

        sealed class MenuIcon { public string Name; public string[] Layers; }
        static readonly Dictionary<string, MenuIcon> MenuIcons = new Dictionary<string, MenuIcon>
        {
            { "cycles", new MenuIcon { Name = "hourglass", Layers = new[] { "glass" } } },
            { "sandbox", new MenuIcon { Name = "compass", Layers = new[] { "body", "needle" } } },
            { "load", new MenuIcon { Name = "bookmark", Layers = new[] { "book", "ribbon" } } },
            { "settings", new MenuIcon { Name = "gear", Layers = new[] { "gear" } } },
            { "help", new MenuIcon { Name = "question", Layers = new[] { "ring", "mark" } } },
            { "quit", new MenuIcon { Name = "door", Layers = new[] { "frame", "door" } } },
        };

        readonly Dictionary<string, Texture2D> inkTex = new Dictionary<string, Texture2D>();
        Texture2D InkTex(string name)
        {
            Texture2D t;
            if (!inkTex.TryGetValue(name, out t)) { t = Resources.Load<Texture2D>("Ink/" + name); inkTex[name] = t; if (t == null) Debug.LogWarning("[Menu] Resources/Ink/" + name + " is missing"); }
            return t;
        }

        /// <summary>True when motion runs on the clock (off: "Map animations" off, or an autotest on the real clock: its screenshots want the end state).</summary>
        static bool MenuMotion { get { return AnimClock.MapAnimations && (!AutoTestRunner.Active || AnimClock.Frozen); } }

        // ---- hover: per action, eased from the value it had when the hover changed
        readonly Dictionary<string, float> hoverFrom = new Dictionary<string, float>(), hoverAt = new Dictionary<string, float>();
        readonly Dictionary<string, bool> hoverOn = new Dictionary<string, bool>();
        float HoverAmount(string a)
        {
            bool on; if (!hoverOn.TryGetValue(a, out on)) return 0f;
            float target = on ? 1f : 0f;
            if (!MenuMotion) return target;
            float from = hoverFrom[a];
            return from + (target - from) * AnimClock.EaseOut((AnimClock.Now - hoverAt[a]) / HoverSeconds);
        }
        void SetHoverState(string a, bool on)
        {
            bool was; hoverOn.TryGetValue(a, out was);
            if (hoverOn.ContainsKey(a) && was == on) return;
            float cur = HoverAmount(a);
            hoverOn[a] = on; hoverFrom[a] = cur; hoverAt[a] = AnimClock.Now;
        }

        // ---- the click animation: 0 = rest, 1 = played; it plays forward on a click and back when the panel folds
        string iconAct; float iconA0, iconT0; int iconDir;
        float IconAnim(string a)
        {
            if (a != iconAct) return 0f;
            if (!MenuMotion) return iconDir > 0 ? 1f : 0f;
            float dt = AnimClock.Now - iconT0;
            return iconDir > 0 ? Mathf.Clamp01(iconA0 + dt / IconAnimSeconds) : Mathf.Clamp01(iconA0 - dt / IconReturnSeconds);
        }
        void StartIconAnim(string a, int dir)
        {
            float cur = IconAnim(a);
            iconAct = a; iconA0 = cur; iconT0 = AnimClock.Now; iconDir = dir;
        }

        /// <summary>The icon's box and the label's box (canvas) of an action; the icon stands on the action's label tile, the label under it.</summary>
        void MenuIconBoxes(string action, out Rect icon, out Rect labelBox)
        {
            var it = menuItems[action]; var p = WorldToCanvas(it.Label);
            icon = new Rect(p.x - IconSize * 0.5f, p.y - IconSize * 0.75f, IconSize, IconSize);
            var st = MenuLabelStyle();
            float w = st.CalcSize(new GUIContent(Loc.T("ui_menu_" + action))).x + 18f;
            labelBox = new Rect(p.x - w * 0.5f, icon.yMax + 2f, w, 30f);
        }

        GUIStyle menuLabelStyle; int menuLabelVersion = -1;
        GUIStyle MenuLabelStyle()
        {
            if (menuLabelStyle == null || menuLabelVersion != UiStyle.Version)
            {
                menuLabelVersion = UiStyle.Version;
                menuLabelStyle = new GUIStyle(hand) { fontSize = 28 };
                menuLabelStyle.normal.textColor = NotebookPalette.Ink;
            }
            return menuLabelStyle;
        }

        /// <summary>The action whose icon or label is under a canvas point (they may stand over the sea next to their island).</summary>
        string MenuIconAt(Vector2 canvas)
        {
            foreach (string a in MenuActions)
            {
                Rect ic, lb; MenuIconBoxes(a, out ic, out lb);
                if (ic.Contains(canvas) || lb.Contains(canvas)) return a;
            }
            return null;
        }

        static float BounceOut(float t)
        {
            t = Mathf.Clamp01(t);
            if (t < 1f / 2.75f) return 7.5625f * t * t;
            if (t < 2f / 2.75f) { t -= 1.5f / 2.75f; return 7.5625f * t * t + 0.75f; }
            if (t < 2.5f / 2.75f) { t -= 2.25f / 2.75f; return 7.5625f * t * t + 0.9375f; }
            t -= 2.625f / 2.75f; return 7.5625f * t * t + 0.984375f;
        }
        static float Smooth(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }

        /// <summary>The transform of one layer at animation value a (0..1): rotation (degrees), scale and offset (share of the icon size), about the pivot (share of the icon box).</summary>
        static void LayerMotion(string icon, string layer, float a, out float angle, out Vector2 scale, out Vector2 offset, out Vector2 pivot)
        {
            angle = 0f; scale = Vector2.one; offset = Vector2.zero; pivot = new Vector2(0.5f, 0.5f);
            switch (icon)
            {
                case "gear": angle = 90f * AnimClock.EaseOut(a); break;                                                   // turns two teeth
                case "hourglass": angle = 180f * Smooth(a); break;                                                        // flips
                case "compass": if (layer == "needle") angle = 30f * AnimClock.EaseOut(a) + 50f * Mathf.Sin(3f * Mathf.PI * a) * (1f - a); break;   // swings, settles
                case "bookmark": if (layer == "ribbon") offset = new Vector2(0f, 0.11f * BounceOut(a)); break;           // drops
                case "question": if (layer == "mark") offset = new Vector2(0f, -0.16f * Mathf.Abs(Mathf.Sin(2f * Mathf.PI * a)) * (1f - a * 0.5f) * (a < 1f ? 1f : 0f)); break;   // bounces twice
                case "door": if (layer == "door") { scale = new Vector2(1f - 0.62f * AnimClock.EaseOut(a), 1f); pivot = new Vector2(30f / 128f, 0.5f); } break;   // opens on its hinge
            }
        }

        /// <summary>Draws the six icons and their labels (under any open panel).</summary>
        void DrawMenuIcons()
        {
            bool repaint = Event.current.type == EventType.Repaint;
            foreach (string a in MenuActions)
            {
                SetHoverState(a, a == menuHover || a == menuOpen);
                if (!repaint) continue;
                Rect box, lb; MenuIconBoxes(a, out box, out lb);
                float hv = HoverAmount(a), anim = IconAnim(a), grow = 1f + 0.1f * hv;
                var ic = MenuIcons[a];
                Vector2 c = box.center;
                var r = new Rect(c.x - box.width * grow * 0.5f, c.y - box.height * grow * 0.5f, box.width * grow, box.height * grow);
                float fade = UiStyle.Fade * GUI.color.a;
                foreach (string layer in ic.Layers)
                {
                    float angle; Vector2 sc, off, piv;
                    LayerMotion(ic.Name, layer, anim, out angle, out sc, out off, out piv);
                    var lr = new Rect(r.x + off.x * r.width, r.y + off.y * r.height, r.width, r.height);
                    Vector2 p = new Vector2(lr.x + piv.x * lr.width, lr.y + piv.y * lr.height);
                    var keep = GUI.matrix;
                    if (angle != 0f || sc.x != 1f || sc.y != 1f)   // about the pivot p: T(p) R S T(-p), after the canvas scale
                        GUI.matrix = keep * Matrix4x4.TRS(new Vector3(p.x, p.y, 0f), Quaternion.Euler(0f, 0f, angle), new Vector3(sc.x, sc.y, 1f)) * Matrix4x4.TRS(new Vector3(-p.x, -p.y, 0f), Quaternion.identity, Vector3.one);
                    var tn = InkTex("menu_" + ic.Name + "_" + layer); var tb = InkTex("menu_" + ic.Name + "_" + layer + "_bold");
                    if (tn != null && hv < 0.999f) GUI.DrawTexture(lr, tn, ScaleMode.StretchToFill, true, 0f, new Color(1f, 1f, 1f, fade * (1f - hv)), 0f, 0f);
                    if (tb != null && hv > 0.001f) GUI.DrawTexture(lr, tb, ScaleMode.StretchToFill, true, 0f, new Color(1f, 1f, 1f, fade * hv), 0f, 0f);
                    GUI.matrix = keep;
                }
                // the label: ink on a paper tag with an ink hairline (readable on every country fill)
                UiStyle.Round(lb, NotebookPalette.Paper, 6f);
                UiStyle.Ring(lb, NotebookPalette.Ink, 6f, 1.2f + hv);
                GUI.Label(lb, Loc.T("ui_menu_" + a), MenuLabelStyle());
            }
        }
    }
}
