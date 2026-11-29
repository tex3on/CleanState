using System.Collections.Generic;
using System.Text;
using GS.Core;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace GS.Game
{
    /// <summary>
    /// PROTOTYPE UI in IMGUI: fast to change, zero assets, good enough to play-test the systems.
    /// The final UI (main menu, country cards, panels) is rebuilt in UI Toolkit in stage 3 — see design doc, section 7.
    /// All panels draw in a 1920x1080 virtual canvas scaled to the window.
    /// </summary>
    public sealed class GameHud : MonoBehaviour
    {
        public GameRoot Root;
        enum Panel { None, Research, Focus, Diplomacy, Laws, Queue, Divisions, Fronts }
        Panel panel = Panel.None;
        bool showSettings, showHelp;
        string toast; float toastUntil;

        // division designer draft + fronts panel state (IMGUI prototype; the real UI comes in stage O7)
        int draftId; string draftName = ""; readonly List<string> draftBat = new List<string>(); readonly List<string> draftSup = new List<string>();
        int dirWidth = 6; string newGroupName = "";
        Vector2 scrollB, scrollF;
        Vector2 scroll, logScroll;
        readonly List<Rect> uiRects = new List<Rect>();
        float scale = 1f;
        GUIStyle box, title, label, small, button, buttonWrap, buttonBig, wrap;
        Texture2D bg, bgDark, bgAccent;

        void Update()
        {
            // hotkeys live here, not in OnGUI (OnGUI runs several times per frame)
            if (Root == null || Root.Current != GameRoot.Phase.Playing) return;
            if (GInput.Down(GKey.R)) Toggle(Panel.Research);
            if (GInput.Down(GKey.F)) Toggle(Panel.Focus);
            if (GInput.Down(GKey.G)) Toggle(Panel.Diplomacy);
            if (GInput.Down(GKey.L)) Toggle(Panel.Laws);
            if (GInput.Down(GKey.Q)) Toggle(Panel.Queue);
        }

        public void Toast(string msg) { toast = msg; toastUntil = Time.unscaledTime + 3f; }

        /// <summary>True when the mouse is over any HUD rectangle drawn last frame (map clicks are ignored there).</summary>
        public bool PointerOverUi()
        {
            if (Root.Current == GameRoot.Phase.MainMenu) return true;
            Vector2 m = GInput.MousePosition;
            Vector2 gui = new Vector2(m.x / scale, (Screen.height - m.y) / scale);
            foreach (var r in uiRects) if (r.Contains(gui)) return true;
            return false;
        }

        static Texture2D Tex(Color c) { var t = new Texture2D(1, 1); t.SetPixel(0, 0, c); t.Apply(); return t; }

        void Styles()
        {
            if (box != null) return;
            bg = Tex(new Color(0.09f, 0.10f, 0.12f, 0.86f));
            bgDark = Tex(new Color(0.05f, 0.05f, 0.06f, 0.95f));
            bgAccent = Tex(new Color(0.95f, 0.78f, 0.30f, 1f));
            box = new GUIStyle(GUI.skin.box) { padding = new RectOffset(14, 14, 10, 10) };
            box.normal.background = bg;
            title = new GUIStyle(GUI.skin.label) { fontSize = 26, fontStyle = FontStyle.Bold };
            title.normal.textColor = Color.white;
            label = new GUIStyle(GUI.skin.label) { fontSize = 17, richText = true };
            label.normal.textColor = new Color(0.92f, 0.92f, 0.94f);
            small = new GUIStyle(label) { fontSize = 14 };
            small.normal.textColor = new Color(0.75f, 0.76f, 0.8f);
            wrap = new GUIStyle(small) { wordWrap = true };
            button = new GUIStyle(GUI.skin.button) { fontSize = 16, alignment = TextAnchor.MiddleLeft, padding = new RectOffset(10, 10, 4, 4), richText = true };
            buttonWrap = new GUIStyle(button) { wordWrap = true };   // long captions grow the button instead of overflowing
            buttonBig = new GUIStyle(GUI.skin.button) { fontSize = 24, fixedHeight = 56 };
        }

        Rect Area(Rect r) { uiRects.Add(r); GUI.Box(r, GUIContent.none, box); return r; }

        void OnGUI()
        {
            if (Root == null) return;
            Styles();
            scale = Screen.height / 1080f;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            if (Event.current.type == EventType.Layout) uiRects.Clear();
            float W = Screen.width / scale, H = 1080f;

            if (!string.IsNullOrEmpty(Root.LoadError)) { Area(new Rect(40, 40, W - 80, 200)); GUI.Label(new Rect(60, 60, W - 120, 160), "Data loading error:\n" + Root.LoadError, label); return; }
            if (Root.Sim == null) return;

            switch (Root.Current)
            {
                case GameRoot.Phase.MainMenu: DrawMainMenu(W, H); break;
                case GameRoot.Phase.PickCountry: DrawPickCountry(W, H); break;
                case GameRoot.Phase.Playing: DrawPlaying(W, H); break;
            }

            if (toast != null && Time.unscaledTime < toastUntil)
            {
                var r = new Rect(W / 2 - 300, 90, 600, 44);
                GUI.Box(r, GUIContent.none, box);
                GUI.Label(new Rect(r.x + 14, r.y + 10, r.width - 28, 30), toast, label);
            }
        }

        // ------------------------------------------------------------------ main menu (placeholder for the stage-3 design)
        void DrawMainMenu(float W, float H)
        {
            var r = Area(new Rect(80, H / 2 - 300, 460, 600));
            GUILayout.BeginArea(new Rect(r.x + 30, r.y + 30, r.width - 60, r.height - 60));
            GUILayout.Label("Clean State", title);
            GUILayout.Label(Loc.T("ui_world_subtitle"), small);
            GUILayout.Space(30);
            if (GUILayout.Button(Root.Player != null ? Loc.T("ui_continue") : Loc.T("ui_singleplayer"), buttonBig))
                Root.Current = Root.Player != null ? GameRoot.Phase.Playing : GameRoot.Phase.PickCountry;
            if (Root.Player != null && GUILayout.Button(Loc.T("ui_new_game"), buttonBig)) Root.NewGame();
            GUI.enabled = false;
            GUILayout.Button(Loc.T("ui_online") + "  (Photon, " + Loc.T("ui_stage") + " 4)", buttonBig);
            GUI.enabled = true;
            if (GUILayout.Button(Loc.T("ui_load"), buttonBig)) Root.LoadGame();
            if (GUILayout.Button(Loc.T("ui_settings"), buttonBig)) { showSettings = !showSettings; showHelp = false; }
            if (GUILayout.Button(Loc.T("ui_help"), buttonBig)) { showHelp = !showHelp; showSettings = false; }
            if (GUILayout.Button(Loc.T("ui_quit"), buttonBig)) Application.Quit();
            GUILayout.EndArea();

            if (showSettings)
            {
                var s = Area(new Rect(580, H / 2 - 300, 420, 220));
                GUILayout.BeginArea(new Rect(s.x + 20, s.y + 16, s.width - 40, s.height - 30));
                GUILayout.Label(Loc.T("ui_settings"), title);
                GUILayout.Label(Loc.T("ui_language"), label);
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Русский", button)) Root.SetLanguage("ru");
                if (GUILayout.Button("English", button)) Root.SetLanguage("en");
                GUILayout.EndHorizontal();
                GUILayout.EndArea();
            }
            if (showHelp)
            {
                var s = Area(new Rect(580, H / 2 - 300, 640, 300));
                GUILayout.BeginArea(new Rect(s.x + 20, s.y + 16, s.width - 40, s.height - 30));
                GUILayout.Label(Loc.T("ui_help"), title);
                GUILayout.Label(Loc.T("ui_hint"), wrap);
                GUILayout.EndArea();
            }
        }

        // ------------------------------------------------------------------ country pick with the lore card
        void DrawPickCountry(float W, float H)
        {
            Area(new Rect(W / 2 - 420, 16, 840, 50));
            GUI.Label(new Rect(W / 2 - 400, 28, 800, 30), Loc.T("ui_choose_country"), label);

            var s = Root.Sim.State;
            int c = Root.SelectedTile >= 0 ? s.Tiles[Root.SelectedTile].Owner : -1;
            if (c < 0) return;
            var cs = s.Countries[c];
            var r = Area(new Rect(W - 520, 90, 500, H - 180));
            GUILayout.BeginArea(new Rect(r.x + 20, r.y + 16, r.width - 40, r.height - 30));
            GUILayout.Label(Loc.T(cs.Tag), title);
            JObject lore;
            Root.LoreByTag.TryGetValue(cs.Tag, out lore);
            long pop = 0; int regions = 0;
            foreach (var reg in s.Regions) if (reg.Owner == c) { pop += reg.Population; regions++; }
            GUILayout.Label(Loc.T(cs.Ideology) + "  ·  " + Loc.T("ui_population") + ": " + pop.ToString("N0"), label);
            if (lore != null)
            {
                GUILayout.Label(Loc.T("ui_ranks") + ": " + Rank(lore, "eco", "ui_rank_eco") + "  " + Rank(lore, "army", "ui_rank_army") + "  " + Rank(lore, "tech", "ui_rank_tech") + "  " + Rank(lore, "area", "ui_rank_area") + "  " + Rank(lore, "living", "ui_rank_living"), small);
                GUILayout.Label("<i>" + (string)lore["flag"] + "</i>", wrap);
                scroll = GUILayout.BeginScrollView(scroll, GUILayout.Height(H - 520));
                GUILayout.Label((string)lore["text"], wrap);
                GUILayout.EndScrollView();
            }
            GUILayout.FlexibleSpace();
            if (cs.Alive && GUILayout.Button(Loc.T("ui_play_as") + " — " + Loc.T(cs.Tag), buttonBig)) Root.StartAs(c);
            GUILayout.EndArea();
        }

        static string Rank(JObject lore, string key, string locKey)
        {
            var v = lore[key];
            return Loc.T(locKey) + " " + (v == null || v.Type == JTokenType.Null ? "?" : "№" + (int)v);
        }

        // ------------------------------------------------------------------ in game
        void DrawPlaying(float W, float H)
        {
            var sim = Root.Sim; var s = sim.State; var me = Root.Player;
            if (me == null) return;

            // top bar
            Area(new Rect(0, 0, W, 46));
            var sb = new StringBuilder();
            sb.Append("<b>").Append(Loc.T(me.Tag)).Append("</b>   ").Append(s.Date).Append("   ");
            sb.Append(Root.Speed == 0 ? "<color=#ffcc55>" + Loc.T("ui_paused") + "</color>" : Loc.T("ui_speed") + " " + Root.Speed);
            sb.Append("    ").Append(Loc.T("ui_money")).Append(" ").Append(Fx.Format(me.Money, 0)).Append(Signed(me.MoneyRate));
            sb.Append("   ").Append(Loc.T("ui_pp")).Append(" ").Append(Fx.Format(me.PoliticalPower, 0)).Append(Signed(me.PoliticalPowerRate));
            sb.Append("   ").Append(Loc.T("ui_manpower")).Append(" ").Append(me.Manpower.ToString("N0"));
            sb.Append("   ").Append(Loc.T("ui_science")).Append(" ").Append(Fx.Format(me.ScienceRate, 1));
            sb.Append("   ").Append(Loc.T("ui_stability")).Append(" ").Append((me.Stability / 10)).Append("%");
            sb.Append("   ").Append(Loc.T("ui_era")).Append(": ").Append(Loc.T(sim.Db.Eras[me.Era].Id));
            GUI.Label(new Rect(14, 12, W - 580, 30), sb.ToString(), label);

            float bx = W - 560;
            if (GUI.Button(new Rect(bx, 8, 74, 30), Loc.T("ui_research"), button)) Toggle(Panel.Research);
            if (GUI.Button(new Rect(bx + 78, 8, 74, 30), Loc.T("ui_focus"), button)) Toggle(Panel.Focus);
            if (GUI.Button(new Rect(bx + 156, 8, 74, 30), Loc.T("ui_diplomacy"), button)) Toggle(Panel.Diplomacy);
            if (GUI.Button(new Rect(bx + 234, 8, 74, 30), Loc.T("ui_laws"), button)) Toggle(Panel.Laws);
            if (GUI.Button(new Rect(bx + 312, 8, 74, 30), Loc.T("ui_queue"), button)) Toggle(Panel.Queue);
            if (GUI.Button(new Rect(bx + 390, 8, 80, 30), Loc.T("ui_divisions"), button)) Toggle(Panel.Divisions);
            if (GUI.Button(new Rect(bx + 474, 8, 80, 30), Loc.T("ui_fronts"), button)) Toggle(Panel.Fronts);

            DrawSelection(W, H);
            switch (panel)
            {
                case Panel.Research: DrawResearch(); break;
                case Panel.Focus: DrawFocus(); break;
                case Panel.Diplomacy: DrawDiplomacy(); break;
                case Panel.Laws: DrawLaws(); break;
                case Panel.Queue: DrawQueue(); break;
                case Panel.Divisions: DrawDivisions(); break;
                case Panel.Fronts: DrawFronts(); break;
            }

            // map modes
            var mm = Area(new Rect(W - 560, H - 56, 546, 44));
            string[] names = { "ui_map_political", "ui_map_terrain", "ui_map_regions", "ui_map_supply", "ui_map_resources" };
            for (int i = 0; i < names.Length; i++)
                if (GUI.Button(new Rect(mm.x + 8 + i * 107, mm.y + 7, 103, 30), Loc.T(names[i]), button)) Root.SetMapMode((MapMode)i);

            // log
            var lg = Area(new Rect(14, H - 214, 560, 200));
            GUILayout.BeginArea(new Rect(lg.x + 10, lg.y + 8, lg.width - 20, lg.height - 16));
            logScroll = GUILayout.BeginScrollView(logScroll);
            for (int i = Root.Log.Count - 1; i >= 0 && i >= Root.Log.Count - 30; i--) GUILayout.Label(Root.Log[i], small);
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        void Toggle(Panel p) { panel = panel == p ? Panel.None : p; scroll = Vector2.zero; }

        /// <summary>Names accepted by <see cref="OpenPanel"/> (the autotest ui_tour walks this list).</summary>
        public static readonly string[] PanelNames = { "research", "focus", "diplomacy", "laws", "queue", "divisions", "fronts", "main_menu", "settings", "help", "none" };

        /// <summary>
        /// Opens a panel by name without a click (autotest). Playing panels need a chosen country; "main_menu"/"settings"/"help"
        /// go to the menu, anything else returns to the game. Returns false for an unknown name.
        /// </summary>
        public bool OpenPanel(string name)
        {
            name = (name ?? "").ToLowerInvariant();
            scroll = Vector2.zero;
            switch (name)
            {
                case "main_menu": Root.Current = GameRoot.Phase.MainMenu; showSettings = showHelp = false; return true;
                case "settings": Root.Current = GameRoot.Phase.MainMenu; showSettings = true; showHelp = false; return true;
                case "help": Root.Current = GameRoot.Phase.MainMenu; showHelp = true; showSettings = false; return true;
            }
            Panel p;
            switch (name)
            {
                case "none": p = Panel.None; break;
                case "research": p = Panel.Research; break;
                case "focus": p = Panel.Focus; break;
                case "diplomacy": p = Panel.Diplomacy; break;
                case "laws": p = Panel.Laws; break;
                case "queue": p = Panel.Queue; break;
                case "divisions": p = Panel.Divisions; break;
                case "fronts": p = Panel.Fronts; break;
                default: return false;
            }
            showSettings = showHelp = false;
            if (Root.Player != null) Root.Current = GameRoot.Phase.Playing;
            panel = p;
            return true;
        }

        static string Signed(long fx) { return fx >= 0 ? " <color=#8fd18f>+" + Fx.Format(fx, 1) + "</color>" : " <color=#ff8a7a>" + Fx.Format(fx, 1) + "</color>"; }

        void DrawSelection(float W, float H)
        {
            var sim = Root.Sim; var s = sim.State;
            if (Root.SelectedTile < 0) return;
            var tile = s.Tiles[Root.SelectedTile];
            var r = Area(new Rect(W - 440, 60, 426, H - 140));
            GUILayout.BeginArea(new Rect(r.x + 16, r.y + 12, r.width - 32, r.height - 24));
            GUILayout.Label(Loc.T(sim.Db.Terrains[tile.Terrain].Id) + (tile.Resource >= 0 ? "  ·  " + Loc.T(sim.Db.Resources[tile.Resource].Id) : ""), label);
            if (tile.Owner >= 0) GUILayout.Label(Loc.T("ui_owner") + ": " + Loc.T(s.Countries[tile.Owner].Tag) + (tile.Controller != tile.Owner && tile.Controller >= 0 ? "   " + Loc.T("ui_controller") + ": " + Loc.T(s.Countries[tile.Controller].Tag) : ""), small);

            int ri = Root.SelectedRegion;
            if (ri >= 0)
            {
                var reg = s.Regions[ri];
                GUILayout.Label(Loc.T("ui_region") + " " + reg.Id + "   " + Loc.T("ui_population") + ": " + reg.Population.ToString("N0"), small);
                GUILayout.Label(Loc.T("ui_food") + " " + Fx.Format(reg.FoodFx) + "   " + Loc.T("ui_production") + " " + Fx.Format(reg.ProductionFx) + "   " + Loc.T("ui_money") + " " + Fx.Format(reg.MoneyFx), small);
                var b = new StringBuilder();
                foreach (var kv in reg.Buildings) if (kv.Value > 0) b.Append(Loc.T(kv.Key)).Append(" ×").Append(kv.Value).Append("   ");
                GUILayout.Label(b.ToString(), wrap);
                GUILayout.Label(Loc.T("ui_development") + ": " + reg.Development + "/5" + (reg.BigCity ? "   <color=#ffcc55>" + Loc.T("ui_big_city") + "</color>" : ""), small);
                if (reg.BigCity && reg.CityTile >= 0)
                {
                    int need = (int)(sim.Db.Rules.SiegeBaseDays + sim.Db.Rules.SiegeDaysPerFort * Logistics.FortOf(sim, reg) + sim.Db.Rules.SiegeDaysPerDevelopment * reg.Development);
                    if (reg.SiegeProgress > 0) GUILayout.Label("<color=#ff8a7a>" + Loc.T("ui_siege") + ": " + Fx.Format(reg.SiegeProgress, 1) + " / " + need + " " + Loc.T("ui_days") + "</color>", small);
                    else GUILayout.Label(Loc.T("ui_siege_time") + ": " + need + " " + Loc.T("ui_days"), small);
                }

                scroll = GUILayout.BeginScrollView(scroll);
                DrawSupplyPoint(sim, Root.SelectedTile);
                if (reg.Owner == s.PlayerCountry && reg.Controller == s.PlayerCountry)
                {
                    GUILayout.Space(8);
                    GUILayout.Label("<b>" + Loc.T("ui_build") + "</b>", label);
                    foreach (var bd in sim.Db.Buildings)
                    {
                        var cmd = new BuildCommand { CountryIndex = s.PlayerCountry, Region = ri, Building = bd.Id };
                        string err = cmd.Validate(sim);
                        if (err == "locked" || err == "tech_required" || err == "era_required") continue;
                        GUI.enabled = err == null;
                        int have = reg.BuildingCount(bd.Id);
                        if (GUILayout.Button(Loc.T(bd.Id) + (bd.MaxPerRegion > 1 ? " " + have + "/" + bd.MaxPerRegion : "") + "  <color=#aaaaaa>" + Fx.Format(Logistics.BuildPoints(bd, have), 0) + " / $" + Fx.Format(Logistics.BuildMoney(bd, have), 0) + "</color>", button)) Root.Issue(cmd);
                        GUI.enabled = true;
                    }
                    GUILayout.Space(8);
                    GUILayout.Label("<b>" + Loc.T("ui_recruit") + "</b>", label);
                    foreach (var tpl in Root.Player.Templates)
                    {
                        var cmd = new RecruitCommand { CountryIndex = s.PlayerCountry, Region = ri, Template = tpl.Id };
                        var st = sim.Cache.Stats(s.PlayerCountry, tpl.Id, null);
                        GUI.enabled = cmd.Validate(sim) == null;
                        if (GUILayout.Button(TemplateName(tpl) + "  <color=#aaaaaa>" + Loc.T("ui_atk") + " " + Fx.Format(st.Attack, 0) + " / " + Loc.T("ui_def") + " " + Fx.Format(st.Defense, 0) + "  · " + st.Manpower + " " + Loc.T("ui_people") + "</color>", button)) Root.Issue(cmd);
                        GUI.enabled = true;
                    }
                }
                // links to neighbouring regions: roads and rails
                GUILayout.Space(8);
                GUILayout.Label("<b>" + Loc.T("ui_links") + "</b>", label);
                foreach (var l in s.Links)
                {
                    if (l.A != ri && l.B != ri) continue;
                    int other = l.A == ri ? l.B : l.A;
                    GUILayout.BeginHorizontal();
                    GUILayout.Label(s.Regions[other].Id + "  " + Loc.T("ui_road") + " " + l.Road + "  " + Loc.T("ui_rail") + " " + l.Rail + (l.Upgrading != 0 ? "  <color=#ffcc55>… " + l.DaysLeft + "</color>" : ""), small);
                    if (reg.Controller == s.PlayerCountry && s.Regions[other].Controller == s.PlayerCountry)
                    {
                        var up1 = new UpgradeLinkCommand { CountryIndex = s.PlayerCountry, RegionA = l.A, RegionB = l.B, Kind = 1 };
                        var up2 = new UpgradeLinkCommand { CountryIndex = s.PlayerCountry, RegionA = l.A, RegionB = l.B, Kind = 2 };
                        GUI.enabled = up1.Validate(sim) == null;
                        if (GUILayout.Button("+" + Loc.T("ui_road"), button, GUILayout.Width(90))) Root.Issue(up1);
                        GUI.enabled = up2.Validate(sim) == null;
                        if (GUILayout.Button("+" + Loc.T("ui_rail"), button, GUILayout.Width(90))) Root.Issue(up2);
                        GUI.enabled = true;
                    }
                    GUILayout.EndHorizontal();
                }
                GUILayout.Space(8);
                GUILayout.Label("<b>" + Loc.T("ui_units") + "</b>", label);
                foreach (var u in sim.Cache.UnitsAt(Root.SelectedTile))
                {
                    var ust = Divisions.StatsOf(sim, u);
                    var utpl = Divisions.Find(s.Countries[u.Owner], u.TemplateId);
                    GUILayout.Label((utpl != null ? TemplateName(utpl) : Loc.T(u.Def)) + " (" + Loc.T(s.Countries[u.Owner].Tag) + ")  " + Fx.Format(u.Strength, 0) + "/" + Fx.Format(ust.MaxStrength, 0) + "  org " + Fx.Format(u.Organization, 0) + "/" + Fx.Format(ust.MaxOrganization, 0)
                        + (u.Trench > 0 ? "  " + Loc.T("ui_trench") + " " + (u.Trench / 10) + "%" : "") + (u.Pinned ? "  📌" : ""), small);
                }
                GUILayout.EndScrollView();
            }
            GUILayout.EndArea();
        }

        /// <summary>Supply point of the selected tile: status + remove, or the build button (cost and days) with the limits. Every line is its own layout row, so nothing overlaps.</summary>
        void DrawSupplyPoint(Simulation sim, int tileIndex)
        {
            var s = sim.State; var rules = sim.Db.Rules;
            var tile = s.Tiles[tileIndex];
            int me = s.PlayerCountry;
            var sp = sim.Cache.SupplyPointAt(tileIndex);
            bool mine = me >= 0 && tile.Owner == me && tile.Controller == me && !sim.Db.Terrains[tile.Terrain].IsWater;
            if (sp == null && !mine) return;

            GUILayout.Space(6);
            GUILayout.Label("<b>" + Loc.T("ui_supply_point") + "</b>", label);
            if (sp != null)
            {
                string state = sp.DaysLeft > 0
                    ? "<color=#ffcc55>" + Loc.T("ui_under_construction") + " · " + sp.DaysLeft + " " + Loc.T("ui_days") + "</color>"
                    : "<color=#8fd18f>" + Loc.T("ui_supply_active") + "</color>";
                int range = SupplyPointSystem.EffectiveRange(sim, sp);
                GUILayout.Label(Loc.T(s.Countries[sp.Owner].Tag) + " · " + state + " · " + Loc.T("ui_supply_range") + ": " + range, wrap);
                if (sp.Owner == me && GUILayout.Button(Loc.T("ui_remove_supply_point"), buttonWrap))
                    Root.Issue(new RemoveSupplyPointCommand { CountryIndex = me, Tile = tileIndex });
            }
            else
            {
                var cmd = new BuildSupplyPointCommand { CountryIndex = me, Tile = tileIndex };
                string err = cmd.Validate(sim);
                GUI.enabled = err == null;
                if (GUILayout.Button(Loc.T("ui_build_supply_point") + "  <color=#aaaaaa>$" + Fx.Format(SupplyPointSystem.CostMoney(sim), 0) + " · " + rules.SupplyPointBuildDays + " " + Loc.T("ui_days") + "</color>", buttonWrap))
                    Root.Issue(cmd);
                GUI.enabled = true;
                if (err != null) GUILayout.Label("<color=#ff8a7a>" + Loc.T("err_" + err) + "</color>", wrap);
            }
            if (mine)
            {
                int inRegion = tile.Region >= 0 ? SupplyPointSystem.CountInRegion(sim, tile.Region) : 0;
                GUILayout.Label(string.Format(Loc.T("ui_supply_limits"), inRegion, rules.SupplyPointMaxPerRegion, SupplyPointSystem.CountOf(sim, me), rules.SupplyPointMaxPerCountry), wrap);
            }
        }

        Rect PanelRect() { return new Rect(20, 60, 640, 700); }

        void DrawResearch()
        {
            var sim = Root.Sim; var me = Root.Player;
            var r = Area(PanelRect());
            GUILayout.BeginArea(new Rect(r.x + 16, r.y + 12, r.width - 32, r.height - 24));
            GUILayout.Label(Loc.T("ui_research"), title);
            foreach (var slot in me.Research)
            {
                if (slot.Tech == null) { GUILayout.Label("— " + Loc.T("ui_free_slot"), small); continue; }
                var t = sim.Db.TechById[slot.Tech];
                long cost = t.Era > me.Era ? t.CostFx * 2 : t.CostFx;
                GUILayout.Label("▶ " + Loc.T(t.Id) + "  " + (slot.Progress * 100 / System.Math.Max(1, cost)) + "%", label);
            }
            var adv = new AdvanceEraCommand { CountryIndex = me.Index };
            string advErr = adv.Validate(sim);
            GUI.enabled = advErr == null;
            if (me.Era + 1 < sim.Db.Eras.Count && GUILayout.Button(Loc.T("ui_advance_era") + " → " + Loc.T(sim.Db.Eras[me.Era + 1].Id) + "  ($" + sim.Db.Eras[me.Era + 1].AdvanceMoney + ")", button)) Root.Issue(adv);
            GUI.enabled = true;
            GUILayout.Space(6);
            scroll = GUILayout.BeginScrollView(scroll);
            foreach (var t in sim.Db.Techs)
            {
                if (me.Techs.Contains(t.Id)) continue;
                if (!ResearchSystem.CanResearch(sim, me, t)) continue;
                var cmd = new StartResearchCommand { CountryIndex = me.Index, Tech = t.Id };
                GUI.enabled = cmd.Validate(sim) == null;
                if (GUILayout.Button(Loc.T(t.Id) + "  <color=#aaaaaa>" + Loc.T(sim.Db.Eras[t.Era].Id) + " · " + t.Cost + (t.Era > me.Era ? " ×2" : "") + "</color>", button)) Root.Issue(cmd);
                GUI.enabled = true;
            }
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        void DrawFocus()
        {
            var sim = Root.Sim; var me = Root.Player;
            var tree = sim.Db.FocusTreeFor(me.Tag, me.FocusTree);
            var r = Area(PanelRect());
            GUILayout.BeginArea(new Rect(r.x + 16, r.y + 12, r.width - 32, r.height - 24));
            GUILayout.Label(Loc.T("ui_focus"), title);
            if (me.CurrentFocus != null) GUILayout.Label("▶ " + Loc.T(me.CurrentFocus) + " — " + me.FocusDaysLeft + " " + Loc.T("ui_days"), label);
            scroll = GUILayout.BeginScrollView(scroll);
            if (tree != null)
                foreach (var f in tree.Focuses)
                {
                    bool done = me.CompletedFocuses.Contains(f.Id);
                    bool can = FocusSystem.CanTake(sim, me, f);
                    GUI.enabled = can;
                    string mark = done ? "✔ " : (can ? "○ " : "· ");
                    if (GUILayout.Button(mark + Loc.T(f.Id) + "  <color=#aaaaaa>" + f.Days + " " + Loc.T("ui_days") + "</color>", button)) Root.Issue(new StartFocusCommand { CountryIndex = me.Index, Focus = f.Id });
                    GUI.enabled = true;
                }
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        void DrawDiplomacy()
        {
            var sim = Root.Sim; var s = sim.State; var me = Root.Player;
            var r = Area(PanelRect());
            GUILayout.BeginArea(new Rect(r.x + 16, r.y + 12, r.width - 32, r.height - 24));
            GUILayout.Label(Loc.T("ui_diplomacy"), title);
            scroll = GUILayout.BeginScrollView(scroll);
            foreach (var c in s.Countries)
            {
                if (c.Index == me.Index || !c.Alive) continue;
                bool war = sim.AtWar(me.Index, c.Index), ally = sim.Allied(me.Index, c.Index);
                GUILayout.BeginHorizontal();
                GUILayout.Label((war ? "<color=#ff7a6a>[" + Loc.T("ui_war_short") + "] </color>" : (ally ? "<color=#8fd18f>[" + Loc.T("ui_ally_short") + "] </color>" : "")) + Loc.T(c.Tag) + "  <color=#aaaaaa>" + sim.Relation(me.Index, c.Index) + "</color>", label, GUILayout.Width(300));
                if (!war)
                {
                    if (GUILayout.Button(Loc.T("ui_declare_war"), button, GUILayout.Width(130))) Root.Issue(new DeclareWarCommand { CountryIndex = me.Index, Target = c.Index, Reason = "player" });
                    if (GUILayout.Button("+", button, GUILayout.Width(36))) Root.Issue(new ImproveRelationsCommand { CountryIndex = me.Index, Target = c.Index });
                    if (!ally && GUILayout.Button(Loc.T("ui_alliance"), button, GUILayout.Width(80))) Root.Issue(new FormAllianceCommand { CountryIndex = me.Index, Target = c.Index });
                }
                else if (GUILayout.Button(Loc.T("ui_peace"), button, GUILayout.Width(170))) Root.Issue(new ProposePeaceCommand { CountryIndex = me.Index, Target = c.Index });
                GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        void DrawLaws()
        {
            var sim = Root.Sim; var me = Root.Player;
            var r = Area(PanelRect());
            GUILayout.BeginArea(new Rect(r.x + 16, r.y + 12, r.width - 32, r.height - 24));
            GUILayout.Label(Loc.T("ui_laws"), title);
            string group = null;
            foreach (var l in sim.Db.Laws)
            {
                if (l.Group != group) { group = l.Group; GUILayout.Space(6); GUILayout.Label("<b>" + Loc.T(group) + "</b>", label); }
                string cur; me.Laws.TryGetValue(l.Group, out cur);
                bool active = cur == l.Id;
                GUI.enabled = !active;
                if (GUILayout.Button((active ? "● " : "○ ") + Loc.T(l.Id) + "  <color=#aaaaaa>" + l.PoliticalPowerCost + " " + Loc.T("ui_pp") + "</color>", button)) Root.Issue(new SetLawCommand { CountryIndex = me.Index, Law = l.Id });
                GUI.enabled = true;
            }
            GUILayout.EndArea();
        }

        void DrawQueue()
        {
            var sim = Root.Sim; var s = sim.State; var me = Root.Player;
            var r = Area(PanelRect());
            GUILayout.BeginArea(new Rect(r.x + 16, r.y + 12, r.width - 32, r.height - 24));
            GUILayout.Label(Loc.T("ui_queue"), title);
            GUILayout.Label(Loc.T("ui_construction") + ": " + Fx.Format(me.ConstructionRate) + "   " + Loc.T("ui_military") + ": " + Fx.Format(me.MilitaryProductionRate), small);
            scroll = GUILayout.BeginScrollView(scroll);
            foreach (var it in me.Construction)
            {
                var b = sim.Db.BuildingById[it.Building];
                GUILayout.Label(Loc.T(it.Building) + " — " + s.Regions[it.Region].Id + "  " + (it.Progress * 100 / System.Math.Max(1, it.Cost > 0 ? it.Cost : b.CostFx)) + "%", small);
            }
            foreach (var it in me.Recruitment)
            {
                var tpl = Divisions.Find(me, it.Template);
                var qst = sim.Cache.Stats(me.Index, it.Template, null);
                GUILayout.Label((tpl != null ? TemplateName(tpl) : "?") + "  " + (it.Progress * 100 / System.Math.Max(1, qst.CostProduction)) + "%", small);
            }
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        // ------------------------------------------------------------------ division designer
        static string TemplateName(DivisionTemplate t) { return t.Name != null && t.Name.StartsWith("tpl_") ? Loc.T(t.Name) : t.Name; }

        void LoadDraft(DivisionTemplate t)
        {
            draftId = t == null ? 0 : t.Id;
            draftName = t == null ? Loc.T("ui_new_template") : TemplateName(t);
            draftBat.Clear(); draftSup.Clear();
            if (t != null) { draftBat.AddRange(t.Battalions); draftSup.AddRange(t.Support); }
        }

        void DrawDivisions()
        {
            var sim = Root.Sim; var me = Root.Player; var rules = sim.Db.Rules;
            var r = Area(new Rect(20, 60, 1000, 800));
            GUILayout.BeginArea(new Rect(r.x + 16, r.y + 12, r.width - 32, r.height - 24));
            GUILayout.Label(Loc.T("ui_divisions"), title);
            GUILayout.BeginHorizontal();

            // left: my templates
            GUILayout.BeginVertical(GUILayout.Width(290));
            GUILayout.Label("<b>" + Loc.T("ui_templates") + "</b>", label);
            scroll = GUILayout.BeginScrollView(scroll, GUILayout.Height(560));
            foreach (var t in me.Templates)
            {
                int used = 0; foreach (var u in sim.State.Units) if (u.Owner == me.Index && u.TemplateId == t.Id) used++;
                if (GUILayout.Button((draftId == t.Id ? "▶ " : "") + TemplateName(t) + "  <color=#aaaaaa>×" + used + "</color>", button)) LoadDraft(t);
            }
            GUILayout.EndScrollView();
            if (GUILayout.Button("+ " + Loc.T("ui_new_template"), button)) LoadDraft(null);
            if (GUILayout.Button(Loc.T("ui_add_defaults"), button)) { Divisions.EnsureDefaults(sim, me); sim.Cache.InvalidateStats(); }
            GUILayout.EndVertical();

            // right: the draft
            GUILayout.BeginVertical();
            draftName = GUILayout.TextField(draftName, 40, button);
            var draft = new DivisionTemplate { Id = draftId, Name = draftName, Battalions = new List<string>(draftBat), Support = new List<string>(draftSup) };
            GUILayout.Label(Loc.T("ui_battalions") + " " + draftBat.Count + "/" + rules.DivisionMaxBattalions + "   (" + Loc.T("ui_click_remove") + ")", small);
            GUILayout.BeginHorizontal();
            for (int i = 0; i < draftBat.Count; i++)
                if (GUILayout.Button(Loc.T(draftBat[i]), button, GUILayout.Width(110))) { draftBat.RemoveAt(i); break; }
            GUILayout.EndHorizontal();
            GUILayout.Label(Loc.T("ui_support") + " " + draftSup.Count + "/" + rules.DivisionMaxSupport, small);
            GUILayout.BeginHorizontal();
            for (int i = 0; i < draftSup.Count; i++)
                if (GUILayout.Button(Loc.T(draftSup[i]), button, GUILayout.Width(150))) { draftSup.RemoveAt(i); break; }
            GUILayout.EndHorizontal();

            var st = Divisions.Compute(sim.Db, draft);
            if (st.Valid)
            {
                GUILayout.Label(Loc.T("ui_atk") + " " + Fx.Format(st.Attack, 1) + "   " + Loc.T("ui_def") + " " + Fx.Format(st.Defense, 1) + "   org " + Fx.Format(st.MaxOrganization, 0)
                    + "   " + Loc.T("ui_speed") + " " + Fx.Format(st.DaysPerHex, 1) + " " + Loc.T("ui_days") + "/hex   " + Loc.T("ui_category") + " " + Loc.T("cat_" + st.Category), label);
                var cost = new StringBuilder();
                cost.Append(Loc.T("ui_production")).Append(" ").Append(Fx.Format(st.CostProduction, 0)).Append("   $").Append(Fx.Format(st.CostMoney, 0)).Append("   ").Append(st.Manpower).Append(" ").Append(Loc.T("ui_people"));
                foreach (var kv in st.Resources) cost.Append("   ").Append(Loc.T(kv.Key)).Append(" ").Append(Fx.Format(kv.Value, 1));
                GUILayout.Label(cost.ToString(), small);
            }
            else GUILayout.Label("<color=#ff8a7a>" + Loc.T("err_tpl_no_battalions") + "</color>", small);

            GUILayout.BeginHorizontal();
            GUI.enabled = draftBat.Count < rules.DivisionMaxBattalions;
            GUILayout.Label("<b>" + Loc.T("ui_battalions") + "</b>", label, GUILayout.Width(150));
            GUI.enabled = true;
            GUILayout.EndHorizontal();
            scrollB = GUILayout.BeginScrollView(scrollB, GUILayout.Height(200));
            foreach (var u in sim.Db.Units)
            {
                if (u.Support || !RecruitCommand.UnitAvailable(sim, me, u)) continue;
                GUI.enabled = draftBat.Count < rules.DivisionMaxBattalions;
                if (GUILayout.Button("+ " + Loc.T(u.Id) + "  <color=#aaaaaa>" + Loc.T("cat_" + u.Category) + " · " + Loc.T("ui_atk") + " " + u.Attack + " / " + Loc.T("ui_def") + " " + u.Defense + "</color>", button)) draftBat.Add(u.Id);
            }
            GUI.enabled = true;
            GUILayout.EndScrollView();
            GUILayout.Label("<b>" + Loc.T("ui_support") + "</b>", label);
            foreach (var u in sim.Db.Units)
            {
                if (!u.Support || !RecruitCommand.UnitAvailable(sim, me, u)) continue;
                GUI.enabled = draftSup.Count < rules.DivisionMaxSupport;
                if (GUILayout.Button("+ " + Loc.T(u.Id) + "  <color=#aaaaaa>" + SupportText(u) + "</color>", button)) draftSup.Add(u.Id);
            }
            GUI.enabled = true;

            GUILayout.FlexibleSpace();
            GUILayout.BeginHorizontal();
            var save = new SaveTemplateCommand { CountryIndex = me.Index, TemplateId = draftId, Name = draftName, Battalions = new List<string>(draftBat), Support = new List<string>(draftSup) };
            GUI.enabled = save.Validate(sim) == null;
            if (GUILayout.Button(Loc.T("ui_save_template"), button)) { if (Root.Issue(save) && draftId == 0) LoadDraft(me.Templates[me.Templates.Count - 1]); }
            GUI.enabled = true;
            if (draftId != 0 && GUILayout.Button(Loc.T("ui_delete"), button)) { if (Root.Issue(new DeleteTemplateCommand { CountryIndex = me.Index, TemplateId = draftId })) LoadDraft(null); }
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();

            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        static string SupportText(UnitDef u)
        {
            var sb = new StringBuilder();
            if (u.AddAttack != 0) sb.Append(Loc.T("ui_atk")).Append(" +").Append((int)(u.AddAttack * 100)).Append("%  ");
            if (u.AddDefense != 0) sb.Append(Loc.T("ui_def")).Append(" +").Append((int)(u.AddDefense * 100)).Append("%  ");
            if (u.AddOrganization != 0) sb.Append("org +").Append((int)(u.AddOrganization * 100)).Append("%  ");
            if (u.AddSpeed != 0) sb.Append(Loc.T("ui_speed")).Append(" +").Append((int)(u.AddSpeed * 100)).Append("%  ");
            if (u.AddTrench != 0) sb.Append(Loc.T("ui_trench")).Append(" +").Append((int)(u.AddTrench * 100)).Append("%");
            return sb.ToString();
        }

        // ------------------------------------------------------------------ fronts, directions, army groups
        void DrawFronts()
        {
            var sim = Root.Sim; var s = sim.State; var me = Root.Player; var rules = sim.Db.Rules;
            var r = Area(new Rect(20, 60, 760, 900));
            GUILayout.BeginArea(new Rect(r.x + 16, r.y + 12, r.width - 32, r.height - 24));
            GUILayout.Label(Loc.T("ui_fronts"), title);
            GUILayout.Label(Loc.T("ui_fronts_hint"), wrap);
            scrollF = GUILayout.BeginScrollView(scrollF);

            // army groups
            GUILayout.Label("<b>" + Loc.T("ui_groups") + "</b>", label);
            foreach (var g in me.Groups)
            {
                int n = 0; foreach (var u in s.Units) if (u.Owner == me.Index && u.Group == g.Id) n++;
                GUILayout.BeginHorizontal();
                GUILayout.Label(g.Name + "  <color=#aaaaaa>×" + n + "</color>", label, GUILayout.Width(300));
                if (GUILayout.Button(Loc.T("ui_selected_in"), button, GUILayout.Width(220))) Root.Issue(new AssignGroupCommand { CountryIndex = me.Index, GroupId = g.Id, UnitIds = new List<int>(Root.Units.Selected) });
                if (GUILayout.Button("✕", button, GUILayout.Width(36))) Root.Issue(new DeleteGroupCommand { CountryIndex = me.Index, GroupId = g.Id });
                GUILayout.EndHorizontal();
            }
            GUILayout.BeginHorizontal();
            newGroupName = GUILayout.TextField(newGroupName, 30, button, GUILayout.Width(260));
            if (GUILayout.Button("+ " + Loc.T("ui_new_group"), button, GUILayout.Width(200)) && newGroupName.Length > 0) { Root.Issue(new CreateGroupCommand { CountryIndex = me.Index, Name = newGroupName }); newGroupName = ""; }
            if (GUILayout.Button(Loc.T("ui_release_selected"), button)) Root.Issue(new ReleaseUnitsCommand { CountryIndex = me.Index, UnitIds = new List<int>(Root.Units.Selected) });
            GUILayout.EndHorizontal();
            GUILayout.Space(8);

            bool any = false;
            foreach (var f in s.Fronts)
            {
                if (f.Owner != me.Index) continue;
                any = true;
                HashSet<int> border; sim.Cache.BorderOf.TryGetValue(f.Id, out border);
                GUILayout.Label("<b>" + Loc.T("ui_front") + ": " + Loc.T(s.Countries[f.Enemy].Tag) + "</b>  <color=#aaaaaa>" + (border == null ? 0 : border.Count) + " hex</color>", label);
                GUILayout.BeginHorizontal();
                var grp = DeleteGroupCommand.FindGroup(me, f.Group);
                if (GUILayout.Button(Loc.T("ui_group") + ": " + (grp == null ? "—" : grp.Name), button, GUILayout.Width(300)))
                {
                    int next = 0;
                    if (me.Groups.Count > 0) { int idx = me.Groups.FindIndex(g => g.Id == f.Group); next = idx + 1 < me.Groups.Count ? me.Groups[idx + 1].Id : 0; if (idx < 0) next = me.Groups[0].Id; }
                    Root.Issue(new SetFrontGroupCommand { CountryIndex = me.Index, Front = f.Id, GroupId = next });
                }
                if (GUILayout.Button(Loc.T("ui_auto_directions"), button, GUILayout.Width(220))) Root.Issue(new AutoDirectionsCommand { CountryIndex = me.Index, Front = f.Id });
                GUILayout.EndHorizontal();

                // new direction at the selected hex
                GUILayout.BeginHorizontal();
                GUILayout.Label(Loc.T("ui_width") + " " + dirWidth, small, GUILayout.Width(110));
                if (GUILayout.Button("−", button, GUILayout.Width(34)) && dirWidth > 1) dirWidth--;
                if (GUILayout.Button("+", button, GUILayout.Width(34)) && dirWidth < 20) dirWidth++;
                GUI.enabled = Root.SelectedTile >= 0 && border != null && border.Count > 0;
                if (GUILayout.Button(Loc.T("ui_new_direction_here"), button)) NewDirectionAtSelection(f, border);
                GUI.enabled = true;
                GUILayout.EndHorizontal();

                foreach (var d in f.Directions)
                {
                    int divs = 0; foreach (var u in s.Units) if (u.Owner == me.Index && u.Direction == d.Id) divs++;
                    var est = FrontSystem.EnemyEstimate(sim, f, d);
                    string enemies = est.Total + (est.Exact ? "" : "?");
                    string tgt = d.TargetRegion >= 0 ? s.Regions[d.TargetRegion].Id : "—";
                    GUILayout.Label((d.Main ? "<color=#ffcc55>★ </color>" : "") + (string.IsNullOrEmpty(d.Name) ? Loc.T("ui_direction") + " #" + d.Id : d.Name) + "   " + Loc.T("ui_width") + " " + FrontSystem.Width(Root.Sim, d) + "   → " + tgt
                        + "   " + Loc.T("ui_enemies") + " ~" + enemies + "   " + Loc.T("ui_divisions_short") + " " + divs, label);
                    GUILayout.BeginHorizontal();
                    if (GUILayout.Button(d.Mode == 1 ? "⚔ " + Loc.T("ui_attack") : "🛡 " + Loc.T("ui_hold"), button, GUILayout.Width(140))) Root.Issue(new SetDirectionModeCommand { CountryIndex = me.Index, Direction = d.Id, Mode = d.Mode == 1 ? 0 : 1 });
                    var mainCmd = new SetMainOperationCommand { CountryIndex = me.Index, Direction = d.Id, Main = !d.Main };
                    string mainErr = mainCmd.Validate(sim);
                    GUI.enabled = mainErr == null;
                    if (GUILayout.Button(d.Main ? Loc.T("ui_unset_main") : "★ " + Loc.T("ui_main_op"), button, GUILayout.Width(170))) Root.Issue(mainCmd);
                    GUI.enabled = true;
                    if (GUILayout.Button(Loc.T("ui_pin_selected"), button, GUILayout.Width(200))) Root.Issue(new AssignToDirectionCommand { CountryIndex = me.Index, Direction = d.Id, UnitIds = new List<int>(Root.Units.Selected) });
                    if (GUILayout.Button("✕", button, GUILayout.Width(36))) Root.Issue(new RemoveDirectionCommand { CountryIndex = me.Index, Direction = d.Id });
                    GUILayout.EndHorizontal();
                    if (!d.Main && mainErr != null) GUILayout.Label("<color=#888888>" + Loc.T("err_" + mainErr) + "</color>", small);
                }
                GUILayout.Space(10);
            }
            if (!any) GUILayout.Label(Loc.T("ui_no_fronts"), small);
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        /// <summary>Takes the border hexes nearest to the selected hex (BFS along the border) as a new direction; the target is the selected enemy region or the most common one next to the segment.</summary>
        void NewDirectionAtSelection(FrontState f, HashSet<int> border)
        {
            var sim = Root.Sim;
            int start = -1, best = int.MaxValue;
            foreach (int t in border) { int d = sim.Graph.Distance(t, Root.SelectedTile); if (d < best || (d == best && t < start)) { best = d; start = t; } }
            if (start < 0) return;
            var tiles = new List<int> { start };
            for (int i = 0; i < tiles.Count && tiles.Count < dirWidth; i++)
                for (int d = 0; d < TileGraph.MaxDegree && tiles.Count < dirWidth; d++)
                {
                    int nb = sim.Graph.Neighbor(tiles[i], d);
                    if (nb >= 0 && border.Contains(nb) && !tiles.Contains(nb)) tiles.Add(nb);
                }
            int target = Root.SelectedRegion >= 0 && sim.State.Regions[Root.SelectedRegion].Controller == f.Enemy ? Root.SelectedRegion : FrontSystem.MostCommonEnemyRegion(sim, f, tiles);
            Root.Issue(new CreateDirectionCommand { CountryIndex = f.Owner, Front = f.Id, Tiles = tiles, TargetRegion = target, Mode = 0 });
        }
    }
}
