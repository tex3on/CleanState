using System.Collections.Generic;
using System.IO;
using GS.Core;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace GS.Game
{
    // The map menu (week 1 batch, item 6): the flat political map IS the main menu. Six actions live on regions of the map
    // (StreamingAssets/Data/ui/menu_regions.json: region id -> action; Docs/UI_MAP.md). At rest every menu region has a thin ink
    // outline and an ink icon with its label (GameHud.MenuIcons.cs); hover = a thicker ink outline, the icon grows; a click plays the icon's
    // micro animation and slides the action's panel down from the top; Esc or a click outside slides it back up. The camera follows the mouse a little (at most 2 % of the screen, smoothed;
    // off with "Map animations" off). Cycles and Sandbox both lead to the country pick (GameState.GameMode remembers which).
    // The old button menu (GameHud.Menu.cs) is only the fallback when the menu file cannot be used.
    public sealed partial class GameHud
    {
        public static readonly string[] MenuActions = { "cycles", "sandbox", "load", "settings", "help", "quit" };

        sealed class MenuItem
        {
            public string Action;
            public readonly List<int> Regions = new List<int>(), Tiles = new List<int>();
            public Rect World;              // bounds of its tiles (world units)
            public Vector2 Label;           // world point of the label (centre of its tiles)
        }

        readonly Dictionary<string, MenuItem> menuItems = new Dictionary<string, MenuItem>();
        readonly Dictionary<int, string> menuByRegion = new Dictionary<int, string>();
        Simulation menuSim; string menuError;
        string menuHover, menuOpen; float menuOpenAt, menuFoldAt = -1f; Rect menuFrom;
        Vector2 parallax; bool menuFramed; Vector3 camBeforeMenu; float sizeBeforeMenu;
        float menuEnterAt = -10f;   // the menu (plate, outlines) fades in from here (0.4 s, ease-out): nothing pops in at the hand-over
        const float MenuAppearSeconds = 0.4f;
        float MenuAppear { get { return AnimClock.MapAnimations && (!AutoTestRunner.Active || AnimClock.Frozen) ? AnimClock.EaseOut((AnimClock.Now - menuEnterAt) / MenuAppearSeconds) : 1f; } }

        /// <summary>True when the map menu can be drawn (the file parsed and every action has at least one known region).</summary>
        public bool MapMenuReady { get { EnsureMenu(); return menuError == null; } }
        public string MenuHover { get { return menuHover; } }
        public string MenuOpenAction { get { return menuOpen; } }

        void EnsureMenu()
        {
            if (menuSim == Root.Sim) return;
            menuSim = Root.Sim; menuItems.Clear(); menuByRegion.Clear(); menuError = null;
            try
            {
                string path = Path.Combine(Root.DataRoot, "ui", "menu_regions.json");
                if (!File.Exists(path)) { menuError = "no " + path; return; }
                var regions = JObject.Parse(File.ReadAllText(path))["regions"] as JObject;
                if (regions == null) { menuError = "menu_regions.json has no \"regions\""; return; }
                var s = Root.Sim.State;
                var byId = new Dictionary<string, int>();
                for (int i = 0; i < s.Regions.Count; i++) byId[s.Regions[i].Id] = i;
                foreach (var kv in regions)
                {
                    string act = ((string)kv.Value ?? "").ToLowerInvariant(); int ri;
                    if (System.Array.IndexOf(MenuActions, act) < 0) { Debug.LogWarning("[Menu] unknown action " + act); continue; }
                    if (!byId.TryGetValue(kv.Key, out ri)) { Debug.LogWarning("[Menu] unknown region " + kv.Key); continue; }
                    MenuItem it; if (!menuItems.TryGetValue(act, out it)) menuItems[act] = it = new MenuItem { Action = act };
                    it.Regions.Add(ri); it.Tiles.AddRange(s.Regions[ri].Tiles); menuByRegion[ri] = act;
                }
                foreach (string a in MenuActions) if (!menuItems.ContainsKey(a)) { menuError = "no region for " + a; return; }
                foreach (var it in menuItems.Values)
                {
                    float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue; Vector2 sum = Vector2.zero;
                    foreach (int t in it.Tiles)
                    {
                        var c = MapSpace.Center(Root.Sim.Graph, t); sum += c;
                        x0 = Mathf.Min(x0, c.x); y0 = Mathf.Min(y0, c.y); x1 = Mathf.Max(x1, c.x); y1 = Mathf.Max(y1, c.y);
                    }
                    it.World = Rect.MinMaxRect(x0 - 1f, y0 - 1f, x1 + 1f, y1 + 1f);
                    // the label stands on the item's own tile nearest to the centre of its tiles (the centre of two islands can be sea)
                    Vector2 mid = sum / Mathf.Max(1, it.Tiles.Count); float best = float.MaxValue;
                    foreach (int t in it.Tiles) { var c = MapSpace.Center(Root.Sim.Graph, t); float d = (c - mid).sqrMagnitude; if (d < best) { best = d; it.Label = c; } }
                }
            }
            catch (System.Exception e) { menuError = e.Message; Debug.LogWarning("[Menu] " + e.Message); }
        }

        Vector2 WorldToCanvas(Vector2 w) { var p = Root.Cam.Cam.WorldToScreenPoint(new Vector3(w.x, w.y, 0f)); return new Vector2(p.x / scale, (Screen.height - p.y) / scale); }
        Rect WorldRectToCanvas(Rect r) { Vector2 a = WorldToCanvas(new Vector2(r.xMin, r.yMax)), b = WorldToCanvas(new Vector2(r.xMax, r.yMin)); return Rect.MinMaxRect(a.x, a.y, b.x, b.y); }

        /// <summary>The menu action under a canvas point (null = none, or a panel is in the way).</summary>
        string MenuActionAt(Vector2 canvas)
        {
            if (OverUi(canvas)) return null;
            string ia = MenuIconAt(canvas); if (ia != null) return ia;   // the icon and its label count as the island (they may stand over the sea)
            Vector2 screen = new Vector2(canvas.x * scale, Screen.height - canvas.y * scale);
            int tile = MapSpace.TileAt(Root.Sim.Graph, Root.Cam.Cam.ScreenToWorldPoint(screen));
            if (tile < 0) return null;
            string a; return menuByRegion.TryGetValue(Root.Sim.State.Tiles[tile].Region, out a) ? a : null;
        }

        /// <summary>The menu action under a canvas point, or null (the autotest reports it).</summary>
        public string MenuActionAtCanvas(Vector2 canvas) { EnsureMenu(); return MenuActionAt(canvas) ?? (OverUi(canvas) ? "(under a HUD block)" : null); }

        /// <summary>Opens an action's panel (unfolds from its region); the same as a click on the region. Returns false for an unknown action.</summary>
        public bool MenuOpen(string action)
        {
            EnsureMenu();
            MenuItem it; if (action == null || !menuItems.TryGetValue(action, out it)) return false;
            if (menuOpen != null && menuOpen != action) StartIconAnim(menuOpen, -1);
            menuOpen = action; menuOpenAt = AnimClock.Now; menuFoldAt = -1f; menuFrom = WorldRectToCanvas(it.World);
            StartIconAnim(action, +1);   // the icon plays its micro animation; the panel follows when it is done
            scroll = Vector2.zero;
            return true;
        }

        /// <summary>Folds the open panel back into its region (Esc, a click outside). Returns true when there was one.</summary>
        public bool MenuClose()
        {
            if (menuOpen == null) return false;
            if (menuFoldAt < 0f) { menuFoldAt = AnimClock.Now; StartIconAnim(menuOpen, -1); }   // the panel slides up, the icon plays back to rest
            return true;
        }

        /// <summary>Frames the whole world for the menu (remembering the game camera, so "Back to the game" puts it back).</summary>
        public void EnterMapMenu()
        {
            if (menuFramed) return;
            camBeforeMenu = Root.Cam.transform.position; sizeBeforeMenu = Root.Cam.Cam.orthographicSize;
            Root.Cam.Frame(MapSpace.Bounds(Root.Sim.Graph));
            menuFramed = true; parallax = Vector2.zero; menuHover = null; menuEnterAt = AnimClock.Now;
        }

        /// <summary>The intro's first frames (under the black sheet): the menu file, the outline mesh and the plate's glyphs are made now, not at the hand-over.</summary>
        public void PrewarmMenu()
        {
            if (!MapMenuReady) return;
            Root.Map.SetMenuOutline(MenuOutlineTiles(), null);
            Root.Map.SetMenuOutlineAlpha(0f);
            menuWarm = 0;
        }
        int menuWarm = 99;

        public void LeaveMapMenu(bool restoreCamera)
        {
            if (!menuFramed) return;
            menuFramed = false; menuOpen = null; menuHover = null;
            if (restoreCamera) { Root.Cam.FocusOn(camBeforeMenu); Root.Cam.SetSize(sizeBeforeMenu); Root.Cam.transform.position = camBeforeMenu; Root.Cam.Cam.orthographicSize = sizeBeforeMenu; }
            Root.Map.SetMenuOutline(null, null);
        }

        /// <summary>Every frame in the menu: camera parallax (at most 2 % of the screen, smoothed), hover outline.</summary>
        public void UpdateMapMenu()
        {
            if (!MapMenuReady) return;
            EnterMapMenu();
            var cam = Root.Cam; var b = MapSpace.Bounds(Root.Sim.Graph);
            Vector2 target = Vector2.zero;
            bool testStill = AutoTestRunner.Active;   // autotest: no parallax (its hover points are computed for the still camera; its real mouse is wherever the desktop left it)
            if (AnimClock.MapAnimations && Screen.width > 0 && !testStill)
            {
                Vector2 mv = MouseV();   // canvas units (the autotest's hover override included)
                Vector2 rel = new Vector2(Mathf.Clamp(mv.x * scale / Screen.width - 0.5f, -0.5f, 0.5f), Mathf.Clamp(0.5f - mv.y * scale / Screen.height, -0.5f, 0.5f));
                float viewH = 2f * cam.Cam.orthographicSize, viewW = viewH * cam.Cam.aspect;
                target = new Vector2(rel.x * 0.04f * viewW, rel.y * 0.04f * viewH);   // +-2 % of the screen
            }
            parallax = Vector2.Lerp(parallax, target, 1f - Mathf.Exp(-5f * Time.unscaledDeltaTime));
            cam.transform.position = new Vector3(b.center.x + parallax.x, b.center.y + parallax.y, -10f);
            MenuItem hit = null; if (menuHover != null) menuItems.TryGetValue(menuHover, out hit);
            Root.Map.SetMenuOutline(MenuOutlineTiles(), hit != null ? hit.Tiles : null);
            Root.Map.SetMenuOutlineAlpha(MenuAppear);
        }

        List<List<int>> outlineCache;
        List<List<int>> MenuOutlineTiles()
        {
            if (outlineCache != null && outlineCache.Count == menuItems.Count) return outlineCache;
            outlineCache = new List<List<int>>();
            foreach (string a in MenuActions) outlineCache.Add(menuItems[a].Tiles);
            return outlineCache;
        }

        // ------------------------------------------------------------------ drawing
        readonly Stack<KeyValuePair<Color, float>> fades = new Stack<KeyValuePair<Color, float>>();
        /// <summary>Everything drawn until EndFade is `a` times as opaque (text through GUI.color, panels through UiStyle.Fade). Nests.</summary>
        void BeginFade(float a)
        {
            fades.Push(new KeyValuePair<Color, float>(GUI.color, UiStyle.Fade));
            var c = GUI.color; c.a *= a; GUI.color = c; UiStyle.Fade *= a;
        }
        void EndFade() { if (fades.Count == 0) return; var f = fades.Pop(); GUI.color = f.Key; UiStyle.Fade = f.Value; }

        void DrawMapMenu(float W, float H)
        {
            if (!MapMenuReady) { DrawMainMenu(W, H); return; }   // fallback: the old button menu
            BeginFade(MenuAppear);   // the whole menu HUD fades in with the outlines (0.4 s after the intro hands over)
            DrawMapMenuBody(W, H);
            EndFade();
        }

        void DrawMapMenuBody(float W, float H)
        {
            // the logo (Intro polish, item 3) writes itself into the top-left corner; the plate (subtitle, hint, "Back to the game") stands under it.
            // Both on the paper margin left of the map (they must not lie over a menu region): as wide as the margin allows, the text wraps
            float margin = WorldRectToCanvas(Root.Map.OceanRect).x;
            if (!Suppressed) StartLogoReveal();   // not in the intro's invisible warm-up draw
            var logo = LogoPlace(margin);
            DrawLogo(logo, LogoReveal);
            float hw = Mathf.Clamp(margin - 28f, 180f, 360f), inner = hw - 32f;
            var subC = new GUIContent(Loc.T("ui_world_subtitle")); var hintC = new GUIContent(Loc.T("ui_menu_hint"));
            var wrapSmall = new GUIStyle(small) { wordWrap = true };
            float hs = wrapSmall.CalcHeight(subC, inner), hh = wrapSmall.CalcHeight(hintC, inner);
            float plateH = 10f + hs + 6f + hh + 14f + (Root.Player != null ? 44f : 0f);
            var head = Area(new Rect(14f, logo.yMax + 8f, hw, plateH));
            GUI.Label(new Rect(head.x + 16, head.y + 10, inner, hs), subC, wrapSmall);
            GUI.Label(new Rect(head.x + 16, head.y + 16 + hs, inner, hh), hintC, wrapSmall);
            if (Root.Player != null && Btn(new Rect(head.x + 16, head.yMax - 44, inner, 32), Loc.T("ui_menu_continue"), buttonC)) ContinueGame();

            // hover: the island's icon grows and its ink thickens (the label stands under every icon all the time)
            if (menuOpen == null) menuHover = MenuActionAt(MouseV());
            else menuHover = null;
            DrawMenuIcons();
            if (Event.current.type == EventType.MouseDown && Event.current.button == 0)
            {
                Vector2 m = Event.current.mousePosition;
                if (menuOpen != null && !menuPanelRect.Contains(m)) { MenuClose(); Event.current.Use(); }
                else if (menuOpen == null) { string a = MenuActionAt(m); if (a != null) { MenuOpen(a); Event.current.Use(); } }
            }
            if (menuOpen != null) DrawMenuPanel(W, H);
        }

        Rect menuPanelRect;

        /// <summary>As tall as the content: title, text (wrapped to the panel), and the big button when the action has one.</summary>
        float MenuPanelHeight(string action, float pw, float H)
        {
            float inner = pw - 64f, h = 14f + title.CalcHeight(new GUIContent("Ag"), inner) + 6f + 28f;
            switch (action)
            {
                case "settings": h += 400f; break;   // language, map animations, skip intro, last cycle's borders, frame rate
                case "help": h += wrap.CalcHeight(new GUIContent(Loc.T("ui_menu_help_text")), inner) + 12f; break;
                default:
                    string key = action == "load" ? (File.Exists(Root.SavePath) ? "ui_menu_load_text" : "ui_menu_no_save") : "ui_menu_" + action + "_text";
                    h += wrap.CalcHeight(new GUIContent(Loc.T(key)), inner) + 24f + 60f; break;
            }
            return Mathf.Min(h, H - 32f);
        }

        /// <summary>The panel of the open action: it grows out of the region's bounds (300 ms ease-out), folds back the same way (200 ms).</summary>
        void DrawMenuPanel(float W, float H)
        {
            var it = menuItems[menuOpen];
            float pw = menuOpen == "help" ? 560f : 440f;
            float ph = MenuPanelHeight(menuOpen, pw, H);
            var reg = WorldRectToCanvas(it.World);
            // beside the region: right of it when there is room, else left; vertically centred on it; always on the screen
            float x = reg.xMax + 24f + pw < W - 16f ? reg.xMax + 24f : reg.x - 24f - pw;
            x = Mathf.Clamp(x, 16f, W - pw - 16f);
            float y = Mathf.Clamp(reg.center.y - ph * 0.5f, 16f, H - ph - 16f);
            // Intro polish, item 5: the panel slides DOWN from above the screen to its place (0.35 s, ease-out) once the icon's animation is done;
            // folding, it slides back up (0.25 s, ease-in). Map animations off: it is simply there / gone.
            float above = -ph - 30f, py;
            if (menuFoldAt >= 0f)
            {
                float u = MenuMotion ? Mathf.Clamp01((AnimClock.Now - menuFoldAt) / PanelUpSeconds) : 1f;
                if (u >= 1f) { menuOpen = null; menuFoldAt = -1f; menuPanelRect = new Rect(); return; }
                py = Mathf.Lerp(y, above, u * u * u);
            }
            else
            {
                float start = menuOpenAt + (MenuMotion ? IconAnimSeconds : 0f);
                if (AnimClock.Now < start) { menuPanelRect = new Rect(); return; }   // the icon is still playing
                py = MenuMotion ? Mathf.Lerp(above, y, AnimClock.EaseOut((AnimClock.Now - start) / PanelSlideSeconds)) : y;
            }
            var r = new Rect(x, py, pw, ph);
            menuPanelRect = r;
            Area(r);
            tipBounds = r;
            var close = new Rect(r.xMax - 36, r.y + 10, 26, 26);
            if (Btn(close, "×", buttonC)) MenuClose();
            TipRoot(close, Loc.T("ui_tip_menu_close"));
            GUILayout.BeginArea(new Rect(r.x + 20, r.y + 14, r.width - 64, r.height - 28));
            GUILayout.Label(Loc.T("ui_menu_" + menuOpen), title);
            GUILayout.Space(6);
            switch (menuOpen)
            {
                case "cycles":
                    GUILayout.Label(Loc.T("ui_menu_cycles_text"), wrap);
                    GUILayout.FlexibleSpace();
                    if (LBtn(Loc.T("ui_menu_new_game"), buttonBig)) Root.NewGame(GameModes.Cycles);
                    break;
                case "sandbox":
                    GUILayout.Label(Loc.T("ui_menu_sandbox_text"), wrap);
                    GUILayout.FlexibleSpace();
                    if (LBtn(Loc.T("ui_menu_new_game"), buttonBig)) Root.NewGame(GameModes.Sandbox);
                    break;
                case "load":
                    bool has = File.Exists(Root.SavePath);
                    GUILayout.Label(Loc.T(has ? "ui_menu_load_text" : "ui_menu_no_save"), wrap);
                    GUILayout.FlexibleSpace();
                    GUI.enabled = has;
                    if (LBtn(Loc.T("ui_load"), buttonBig)) { LeaveMapMenu(false); Root.LoadGame(); }
                    GUI.enabled = true;
                    break;
                case "settings":
                    DrawSettingsBody(false);
                    break;
                case "help":
                    GUILayout.Label(Loc.T("ui_menu_help_text"), wrap);
                    break;
                case "quit":
                    GUILayout.Label(Loc.T("ui_menu_quit_text"), wrap);
                    GUILayout.FlexibleSpace();
                    if (LBtn(Loc.T("ui_quit"), buttonBig)) Application.Quit();
                    break;
            }
            GUILayout.EndArea();
        }

        /// <summary>Canvas point of an action's label (the autotest hovers it), null for an unknown action.</summary>
        public Vector2? MenuLabelCanvas(string action)
        {
            EnsureMenu(); MenuItem it;
            return action != null && menuItems.TryGetValue(action, out it) ? (Vector2?)WorldToCanvas(it.Label) : null;
        }

        /// <summary>Opens a panel already unfolded (the autotest's open_panel settings / help: no half-open sheet in the picture).</summary>
        public bool MenuOpenNow(string action) { if (!MenuOpen(action)) return false; menuOpenAt = AnimClock.Now - 1f; iconA0 = 1f; iconT0 = AnimClock.Now - 1f; return true; }

        /// <summary>"Back to the game": the menu over a game in progress closes and the camera goes back where it was.</summary>
        public void ContinueGame()
        {
            if (Root.Player == null) return;
            LeaveMapMenu(true);
            Root.Current = GameRoot.Phase.Playing;
        }
    }
}
