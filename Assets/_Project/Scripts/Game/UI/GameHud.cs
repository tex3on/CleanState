using System.Collections.Generic;
using GS.Core;
using UnityEngine;

namespace GS.Game
{
    /// <summary>
    /// PROTOTYPE UI in IMGUI (kept on purpose: fast to change, zero assets). Laid out like Hearts of Iron IV so any function is found in
    /// under a minute (map of the screen: Docs/UI_MAP.md):
    ///   top-left   country flag (click = Government panel)
    ///   top bar    hotbar: money, political power, stability, manpower, production, food, science (every chip has a tooltip)
    ///   top-right  Fronts summary button, date, pause, speed 1-5
    ///   left       five side buttons, each slides out ONE panel (Government, Research, Diplomacy, Construction &amp; Economy, Army); Esc closes
    ///   right      selected tile / region;  bottom-left event log;  bottom-right map modes
    /// Everything draws in a virtual canvas that is <see cref="VirtualHeight"/> units high and scaled to the window (Screen.height),
    /// so layout and fonts scale together (checked at 1280x720 and 1920x1080).
    /// The class is split into partial files by area: Widgets (tooltips, tabs, helpers), TopBar, Menu, Selection, Government,
    /// Panels (Research, Diplomacy, Economy), Army, Fronts.
    /// </summary>
    public sealed partial class GameHud : MonoBehaviour
    {
        public GameRoot Root;
        /// <summary>True = the HUD draws nothing (the intro owns the screen; the autotest globe pictures).</summary>
        public bool Suppressed;
        public enum Panel { None, Government, Research, Diplomacy, Economy, Army, Fronts }

        public const float VirtualHeight = 900f;
        const float TopH = 56f, SideX = 8f, SideW = 244f, PanelX = 264f, RightW = 432f, LogH = 84f, LogExpandedH = 300f, LogW = 400f, MapModesW = 616f;   // LogH = the log collapsed to its last 3 lines

        Panel panel = Panel.None;
        /// <summary>The Fronts summary panel is open: the map then shows every front line in full.</summary>
        public bool FrontsPanelOpen { get { return panel == Panel.Fronts; } }
        int tabGov, tabDip, tabEco, tabArmy;   // selected tab of each panel
        float slide = 1f;                       // 0 = panel just opened (off to the left), 1 = fully out
        bool showSettings, showHelp;
        string toast, toastIcon; float toastUntil;
        bool logPinned, logExpanded;   // the log shows 3 lines; hover or a click on it (pin) shows the history
        Vector2 logScrollV;
        float logTop;                  // top edge of the log as drawn this frame: the toast stands above it

        Vector2 scroll, scrollB, scrollF, logScroll;
        readonly List<Rect> uiRects = new List<Rect>();
        float scale = 1f;

        /// <summary>True while a text field has the keyboard: hotkeys (panels, speed) must not fire then.</summary>
        public bool Typing { get; private set; }

        void Update()
        {
            if (Root == null || Root.Sim == null) return;
            UpdateCycle();   // the erase and the page turn of the Great Coming (GameHud.Cycle.cs)
            TrackTrend();
            if (panel != Panel.None && slide < 1f) slide = Mathf.Min(1f, slide + Time.unscaledDeltaTime / 0.18f);
            if (Root.Current == GameRoot.Phase.MainMenu && GInput.Down(GKey.Escape) && !MenuClose() && Root.Player != null) ContinueGame();   // map menu: Esc folds the panel, then goes back to the game
            // hotkeys live here, not in OnGUI (OnGUI runs several times per frame)
            if (Root.Current != GameRoot.Phase.Playing || Typing) return;
            if (GInput.Down(GKey.G)) Toggle(Panel.Government);
            if (GInput.Down(GKey.R)) Toggle(Panel.Research);
            if (GInput.Down(GKey.P)) Toggle(Panel.Diplomacy);
            if (GInput.Down(GKey.E)) Toggle(Panel.Economy);
            if (GInput.Down(GKey.M)) Toggle(Panel.Army);
            if (GInput.Down(GKey.T)) Toggle(Panel.Fronts);
            if (GInput.Down(GKey.F)) StartFrontPick();   // Create front for the selected army: pick a border on the map
            if (GInput.Down(GKey.V)) Root.SetMapMode(Root.Map.Mode == MapMode.Supply ? MapMode.Political : MapMode.Supply);   // supply overlay
        }

        public void Toast(string msg, float seconds = 3f, string icon = null) { toast = msg; toastIcon = icon; toastUntil = Time.unscaledTime + seconds; }
        /// <summary>The toast text on screen right now ("" = none); read by the autotest.</summary>
        public string ToastText { get { return !string.IsNullOrEmpty(toast) && Time.unscaledTime < toastUntil ? toast : ""; } }

        /// <summary>Esc: closes the open panel. Returns true when there was one (GameRoot then ignores that Esc).</summary>
        public bool ClosePanel()
        {
            if (dealWar != 0) { CloseDeal(); return true; }   // the deal screen is a sub-screen of Diplomacy > Wars: Esc goes back to the war list first
            if (naming || generalList || picking || disbandGroup != 0) { naming = false; generalList = false; disbandGroup = 0; CancelBorderPick(); return true; }   // modal bits first
            if (armyWindowOpen) { armyWindowOpen = false; return true; }   // the army window (batch item 11): Esc closes it before anything else
            if (panel == Panel.None) return false;
            panel = Panel.None;
            return true;
        }

        /// <summary>True when the mouse is over any HUD rectangle drawn last frame (map clicks are ignored there).</summary>
        public bool PointerOverUi()
        {
            if (Root.Current == GameRoot.Phase.MainMenu || Root.Current == GameRoot.Phase.Intro || Root.Current == GameRoot.Phase.CycleEnd) return true;
            return OverUi(MouseV());
        }

        bool OverUi(Vector2 virt)
        {
            foreach (var r in uiRects) if (r.Contains(virt)) return true;
            return false;
        }

        void Toggle(Panel p)
        {
            if (panel == p) { panel = Panel.None; return; }
            panel = p; slide = 0f; dealWar = 0;
            scroll = scrollB = scrollF = Vector2.zero;
        }

        void OnGUI()
        {
            if (Root == null) return;
            Styles();
            UiStyle.Fade = 1f; fades.Clear();   // a fade never leaks into the next frame
            scale = Screen.height / VirtualHeight;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            var ev = Event.current;
            bool repaint = ev.type == EventType.Repaint;
            if (ev.type == EventType.Layout) uiRects.Clear();
            if (repaint) tips.Clear();
            tipBounds = new Rect(0, 0, 100000, 100000);
            float W = Screen.width / scale, H = VirtualHeight;

            if (!string.IsNullOrEmpty(Root.LoadError)) { Area(new Rect(40, 40, W - 80, 200)); GUI.Label(new Rect(60, 60, W - 120, 160), "Data loading error:\n" + Root.LoadError, label); return; }
            if (Root.Sim == null) return;
            if (Suppressed) { DrawSuppressedOverlay(W, H); return; }

            switch (Root.Current)
            {
                case GameRoot.Phase.MainMenu: DrawMapMenu(W, H); break;   // the old button menu is its fallback
                case GameRoot.Phase.PickCountry: DrawPickCountry(W, H); break;
                case GameRoot.Phase.Playing: DrawPlaying(W, H); break;
                case GameRoot.Phase.CycleEnd: DrawCycleEnd(W, H); break;   // the Great Coming, the summary, the legacy cards
            }

            if (toast != null && Time.unscaledTime < toastUntil)
            {
                // In the game the toast stands in the free left rail above the event log: slide-out panels start at PanelX, so it never covers a panel title.
                // Menus have no such rail (the menu panel is there): the toast stays top centre.
                bool rail = Root.Current == GameRoot.Phase.Playing;
                float tw = rail ? SideW : Mathf.Min(760f, W - 520f);
                float iconW = toastIcon != null ? 34f : 0f;
                float th = Mathf.Max(label.CalcHeight(new GUIContent(toast), tw - 28f - iconW) + 20f, toastIcon != null ? 44f : 0f);   // long messages wrap instead of being cut
                var r = rail ? new Rect(SideX, logTop - 12f - th, tw, th) : new Rect(W / 2 - tw / 2, TopH + 12, tw, th);
                UiStyle.DrawToast(r);
                if (toastIcon != null) Icons.Draw(new Rect(r.x + 10, r.y + 8, 24, 24), toastIcon);
                GUI.Label(new Rect(r.x + 14 + iconW, r.y + 10, tw - 28 - iconW, th - 14), toast, label);
            }

            // a text field keeps the keyboard until the player clicks somewhere that is not a HUD rectangle
            if (ev.type == EventType.MouseDown && !OverUi(ev.mousePosition)) GUI.FocusControl(null);
            Typing = GUI.GetNameOfFocusedControl() == TextFieldName;
            if (repaint) DrawTooltip(W, H);
        }

        // ------------------------------------------------------------------ in game
        void DrawPlaying(float W, float H)
        {
            var me = Root.Player;
            if (me == null) return;

            DrawDragRect();
            DrawSupplyHud(W, H);
            RegisterMapHover();
            if (Event.current.type == EventType.Repaint) UpdateBorderPick();
            DrawFrontTags(W, H);
            ReserveBottom();
            DrawTopBar(W);
            DrawTension(W);
            DrawSideButtons();
            DrawSelection(W, H);
            switch (panel)
            {
                case Panel.Government: DrawGovernment(); break;
                case Panel.Research: DrawResearch(); break;
                case Panel.Diplomacy: DrawDiplomacy(); break;
                case Panel.Economy: DrawEconomy(); break;
                case Panel.Army: DrawArmy(); break;
                case Panel.Fronts: DrawFrontsSummary(); break;
            }
            DrawMapModes(W, H);
            DrawLog(H);
            DrawStartHint(W, H);
            DrawArmyStrip(W, H);
            DrawArmyBar(W, H);
            DrawArmyMap(W, H);
        }

        /// <summary>What the HUD still draws while suppressed (the intro hint; nothing else).</summary>
        partial void DrawIntroOverlay(float W, float H);
        void DrawSuppressedOverlay(float W, float H) { DrawIntroOverlay(W, H); }

        float mapModesNow = MapModesW;   // width of the map mode bar as drawn (the labels decide)

        void DrawMapModes(float W, float H)
        {
            string[] names = { "ui_map_political", "ui_map_terrain", "ui_map_regions", "ui_map_supply", "ui_map_resources" };
            // every button is as wide as its caption needs (icon box + text + padding, at least 112), the bar as wide as its buttons, 8 px from the right edge of the screen
            var widths = new float[names.Length]; float total = 8f;
            for (int i = 0; i < names.Length; i++) { widths[i] = Mathf.Max(112f, buttonC.CalcSize(new GUIContent(Loc.T(names[i]))).x + 22f + 5f + 12f); total += widths[i] + 6f; }
            total += 2f;
            mapModesNow = total;   // the army bar keeps clear of it
            var mm = Area(new Rect(W - total - 8, H - 56, total, 44));
            float bx = mm.x + 8f;
            for (int i = 0; i < names.Length; i++)
            {
                var br = new Rect(bx, mm.y + 7, widths[i], 30); bx += widths[i] + 6f;
                if (Btn(br, Loc.T(names[i]), Root.Map.Mode == (MapMode)i ? buttonOnC : buttonC, "map_" + new[] { "political", "terrain", "regions", "supply", "resources" }[i])) Root.SetMapMode((MapMode)i);
                TipRoot(br, Loc.T("ui_tip_map_mode"));
            }
        }

        /// <summary>
        /// Event log (Docs/UI_STYLE.md section 6): the last 3 lines; hovering it (or clicking = pin) opens the history. Each line has the icon of its kind.
        /// Events of commands issued while the clock is paused are logged by GameRoot.Issue, so a paused game keeps its history too.
        /// </summary>
        void DrawLog(float H)
        {
            var log = Root.Log;
            var collapsed = new Rect(SideX, H - LogH - 8, LogW, LogH);
            float expH = Mathf.Clamp(Root.Log.Count * 22f + 12f, LogH, LogExpandedH);   // as tall as its lines need, at most LogExpandedH
            var expanded = new Rect(SideX, H - expH - 8, LogW, expH);
            Vector2 m = MouseV();
            logExpanded = logPinned || (logExpanded ? expanded : collapsed).Contains(m);
            var box = logExpanded ? expanded : collapsed;
            logTop = box.y;
            Area(box); tipBounds = box;
            const float Row = 22f;
            var ev = Event.current;
            if (ev.type == EventType.MouseDown && ev.button == 0 && box.Contains(ev.mousePosition) && !(logExpanded && new Rect(box.xMax - 16, box.y, 16, box.height).Contains(ev.mousePosition))) { logPinned = !logPinned; ev.Use(); }
            if (log.Count == 0) { GUI.Label(new Rect(box.x + 14, box.y + 8, box.width - 28, Row), UiStyle.Ellipsize(Loc.T("ui_log_empty"), small, box.width - 28), small); return; }
            int shown = logExpanded ? log.Count : Mathf.Min(3, log.Count);
            var view = new Rect(box.x + 6, box.y + 6, box.width - 12, box.height - 12);
            var content = new Rect(0, 0, view.width - (logExpanded ? 14f : 0f), shown * Row);
            if (logExpanded) logScrollV = GUI.BeginScrollView(view, logScrollV, content); else GUI.BeginGroup(view);
            for (int k = 0; k < shown; k++)
            {
                int i = log.Count - 1 - k;   // newest first
                var row = new Rect(0, k * Row, content.width, Row);
                Icons.Draw(new Rect(row.x + 4, row.y + 2, 18, 18), Root.LogIcons[i]);
                var tr = new Rect(row.x + 28, row.y, row.width - 32, Row);
                string fit = UiStyle.Ellipsize(log[i], small, tr.width);
                GUI.Label(tr, fit, small);
                if (fit != log[i] && Event.current.type == EventType.Repaint)   // a cut line (a war declaration with long names) carries its full text as a tooltip
                    tips.Add(new TipEntry { R = new Rect(view.x + row.x - (logExpanded ? 0f : 0f), view.y + row.y - (logExpanded ? logScrollV.y : 0f), row.width, Row), Text = log[i], Bounds = box });
            }
            if (logExpanded) GUI.EndScrollView(); else GUI.EndGroup();
            TipRoot(box, logExpanded ? Loc.T(logPinned ? "ui_tip_log_unpin" : "ui_tip_log_pin") : Loc.T("ui_tip_log"));
        }

        // ------------------------------------------------------------------ autotest access
        /// <summary>Names accepted by <see cref="OpenPanel"/> (the autotest ui_tour walks this list). Old names stay as aliases.</summary>
        public static readonly string[] PanelNames = { "government", "research", "diplomacy", "economy", "army", "fronts", "main_menu", "settings", "help", "none",
                                                       "focus", "laws", "queue", "divisions", "peace_deal" };

        static readonly string[] GovTabs = { "overview", "focus", "laws" }, DipTabs = { "relations", "wars", "alliances" }, EcoTabs = { "queue", "regions" }, ArmyTabs = { "divisions", "doctrines", "armies" };

        /// <summary>
        /// Opens a panel by name without a click (autotest), optionally on a tab (government: overview|focus|laws, diplomacy: relations|wars|alliances,
        /// economy: queue|regions, army: divisions|doctrines|armies). Playing panels need a chosen country; "main_menu"/"settings"/"help"
        /// go to the menu. The slide-out is skipped so a screenshot never catches it half way. Returns false for an unknown name or tab.
        /// </summary>
        public bool OpenPanel(string name, string tab = null)
        {
            name = (name ?? "").ToLowerInvariant();
            tab = string.IsNullOrEmpty(tab) ? null : tab.ToLowerInvariant();
            scroll = scrollB = scrollF = Vector2.zero;
            switch (name)
            {
                case "main_menu": Root.Current = GameRoot.Phase.MainMenu; showSettings = showHelp = false; menuOpen = null; return true;
                case "settings": Root.Current = GameRoot.Phase.MainMenu; showSettings = true; showHelp = false; if (MapMenuReady) { EnterMapMenu(); MenuOpenNow("settings"); } return true;
                case "help": Root.Current = GameRoot.Phase.MainMenu; showHelp = true; showSettings = false; if (MapMenuReady) { EnterMapMenu(); MenuOpenNow("help"); } return true;
            }
            Panel p; string defTab = null;
            switch (name)
            {
                case "none": p = Panel.None; break;
                case "government": p = Panel.Government; break;
                case "focus": p = Panel.Government; defTab = "focus"; break;
                case "laws": p = Panel.Government; defTab = "laws"; break;
                case "research": p = Panel.Research; break;
                case "diplomacy": p = Panel.Diplomacy; break;
                case "economy": p = Panel.Economy; break;
                case "queue": p = Panel.Economy; defTab = "queue"; break;
                case "army": p = Panel.Army; break;
                case "divisions": p = Panel.Army; defTab = "divisions"; break;
                case "fronts": p = Panel.Fronts; break;
                case "peace_deal": showSettings = showHelp = false; if (Root.Player != null) Root.Current = GameRoot.Phase.Playing; return OpenDeal(0);   // the deal screen of the player's first war
                default: return false;
            }
            tab = tab ?? defTab;
            if (tab != null)
            {
                string[] tabs = p == Panel.Government ? GovTabs : p == Panel.Diplomacy ? DipTabs : p == Panel.Economy ? EcoTabs : p == Panel.Army ? ArmyTabs : null;
                int i = tabs == null ? -1 : System.Array.IndexOf(tabs, tab);
                if (i < 0) return false;
                if (p == Panel.Army && i == 1) return false;   // Doctrines is disabled (planned)
                if (p == Panel.Government) tabGov = i; else if (p == Panel.Diplomacy) tabDip = i; else if (p == Panel.Economy) tabEco = i; else tabArmy = i;
            }
            showSettings = showHelp = false;
            if (Root.Player != null) Root.Current = GameRoot.Phase.Playing;
            panel = p; slide = 1f;
            return true;
        }
    }
}
