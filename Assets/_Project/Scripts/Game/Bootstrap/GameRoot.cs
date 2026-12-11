using System;
using System.Collections.Generic;
using System.IO;
using GS.Core;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GS.Game
{
    /// <summary>
    /// The only MonoBehaviour that owns the game. Loads data, runs the simulation clock, routes input to commands,
    /// and tells the views what changed. Works without any scene setup: press Play in an empty scene.
    /// </summary>
    public sealed class GameRoot : MonoBehaviour
    {
        public enum Phase { MainMenu, PickCountry, Playing, Intro, CycleEnd }   // CycleEnd: the Great Coming, the cycle summary and the legacy cards (GameHud.Cycle.cs)

        public string ScenarioId = "zemlya";
        public string Language = "en";

        public Database Db;
        public ScenarioDef Scenario;
        public MapData MapData;
        public MapViewData ViewData;
        public Simulation Sim;
        public TileMapView Map;
        public UnitLayer Units;
        public FrontLayer FrontView;
        public GlobeView Globe;
        public IntroController Intro;
        public StrategyCamera Cam;
        public GameHud Hud;
        public Phase Current = Phase.MainMenu;

        /// <summary>0 = paused, 1..5 like HoI4.</summary>
        public int Speed;
        int lastSpeed = 2;
        float dayFrac;   // how much of the current game day has passed (0..1); kept while paused, so the clock hands stand still and a speed change keeps the hands where they are
        static readonly float[] SecondsPerDay = { 0f, 1.1f, 0.6f, 0.3f, 0.144f, 0.072f };

        /// <summary>Real seconds per game day at a speed 1..5 (0 = paused).</summary>
        public static float SecondsPerDayAt(int speed) { return speed >= 1 && speed < SecondsPerDay.Length ? SecondsPerDay[speed] : 0f; }

        /// <summary>Progress of the current game day, 0..1 (the analog clock in the top bar: 2 turns of the hour hand, 24 of the minute hand per day).</summary>
        public float DayProgress { get { return Mathf.Clamp01(dayFrac); } }

        public int SelectedTile = -1, SelectedRegion = -1;
        public readonly List<string> Log = new List<string>();
        /// <summary>Icon name of each log line (parallel to <see cref="Log"/>), null = none.</summary>
        public readonly List<string> LogIcons = new List<string>();
        int eventsDone;   // events of Sim.Events already logged: commands run between ticks (the clock paused) leave events too, and the next Tick clears them
        public readonly Dictionary<string, JObject> LoreByTag = new Dictionary<string, JObject>();
        public string LoadError;
        /// <summary>Error key returned by the last Issue() (null = it succeeded). Read by the autotest runner.</summary>
        public string LastCommandError;
        /// <summary>Upper bound on days simulated per frame. int.MaxValue = unlimited; the autotest runner lowers it to stop on an exact day.</summary>
        public int TickLimit = int.MaxValue;
        bool mapDirty;

        public string DataRoot { get { return Path.Combine(Application.streamingAssetsPath, "Data"); } }
        public string SavePath { get { return Path.Combine(Application.persistentDataPath, "saves", "quick.gsave"); } }
        public CountryState Player { get { return Sim != null && Sim.State.PlayerCountry >= 0 ? Sim.State.Countries[Sim.State.PlayerCountry] : null; } }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AutoStart()
        {
            if (FindFirstObjectByType<GameRoot>() != null) return;
            var scene = SceneManager.GetActiveScene();
            // auto-start only in an empty untitled scene or the Main scene, never in other scenes you make later
            if (!string.IsNullOrEmpty(scene.path) && scene.name != "Main") return;
            new GameObject("GameRoot").AddComponent<GameRoot>();
        }

        void Awake()
        {
            AnimClock.ApplyFrameRate();   // Settings > Frame rate: Monitor by default (vSync 1, no cap: the game follows the monitor's refresh rate)
            var camGo = Camera.main != null ? Camera.main.gameObject : new GameObject("Main Camera", typeof(Camera));
            camGo.tag = "MainCamera";
            var cam = camGo.GetComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = NotebookPalette.Paper;   // the page (the notebook map draws its own paper quad on top)
            cam.orthographic = true; cam.orthographicSize = 30f;
            camGo.transform.position = new Vector3(0, 0, -10);
            Cam = camGo.GetComponent<StrategyCamera>();
            if (Cam == null) Cam = camGo.AddComponent<StrategyCamera>();

            Map = new GameObject("Map").AddComponent<TileMapView>();
            Units = new GameObject("Units").AddComponent<UnitLayer>();
            FrontView = new GameObject("Fronts").AddComponent<FrontLayer>();
            Globe = new GameObject("Globe").AddComponent<GlobeView>();
            Intro = gameObject.AddComponent<IntroController>();
            Intro.Root = this;
            Hud = gameObject.AddComponent<GameHud>();
            Hud.Root = this;
        }

        void Start()
        {
            try
            {
                var mods = new List<string>();
                string modDir = Path.Combine(Application.persistentDataPath, "Mods");
                if (Directory.Exists(modDir)) mods.AddRange(Directory.GetDirectories(modDir));
                Db = DataLoader.LoadDatabase(DataRoot, mods);
                Loc.Set(DataLoader.LoadLocalization(DataRoot, Language), Language);
                NotebookPalette.Load(DataRoot);
                LoadLore();
                Scenario = DataLoader.LoadScenario(DataRoot, ScenarioId, out MapData);
                ViewData = MapData != null && MapData.Cx != null ? MapViewData.Load(Path.Combine(DataRoot, "scenarios/" + ScenarioId + "/view.json")) : null;   // null = synthesise hexagons
                foreach (var e in DataValidator.Validate(Db, Scenario)) Debug.LogWarning("[Data] " + e);
                NewGame(); // the world is visible behind the main menu
                Current = Phase.MainMenu;
                // the intro (globe): not with the setting "Skip intro", and in an autotest only when the script asks for it ("intro": true)
                if (!AnimClock.SkipIntro && (!AutoTestRunner.Active || AutoTestRunner.WantsIntro)) { Current = Phase.Intro; Intro.Begin(); }
            }
            catch (Exception e)
            {
                LoadError = e.Message;
                Debug.LogException(e);
            }
        }

        void LoadLore()
        {
            LoreByTag.Clear();
            string path = Path.Combine(DataRoot, "lore", ScenarioId + "_lore.json");
            if (!File.Exists(path)) return;
            var root = JObject.Parse(File.ReadAllText(path));
            var countries = root["countries"] as JArray;
            if (countries == null) return;
            foreach (JObject c in countries) LoreByTag[(string)c["tag"]] = c;
        }

        public void NewGame()
        {
            startHintPending = false; StartHintActive = false;
            var state = ScenarioBuilder.Build(Db, Scenario, MapData);
            AttachSimulation(ScenarioBuilder.StartGame(Db, state, Scenario));
            Current = Phase.PickCountry;
            Speed = 0;
        }

        /// <summary>A new game in a mode from the map menu (Cycles / Sandbox): the country pick follows; GameState.GameMode keeps the mode (saved with the game).</summary>
        public void NewGame(string mode)
        {
            Hud.LeaveMapMenu(false);
            NewGame();
            Sim.State.GameMode = mode == GameModes.Cycles ? GameModes.Cycles : GameModes.Sandbox;
        }

        void AttachSimulation(Simulation sim)
        {
            eventsDone = 0;
            Sim = sim;
            Map.PlayerCountry = sim.State.PlayerCountry;
            Map.ViewCamera = Cam.Cam;
            Map.Build(sim, ViewData);
            Units.Init(sim);
            FrontView.Init(sim, Map.View, this);
            Cam.Frame(MapSpace.Bounds(sim.Graph));
            SelectedTile = SelectedRegion = -1;
            Map.ShowSelection(-1, -1);
        }

        /// <summary>The intro has unrolled onto the map: the map menu takes over.</summary>
        public void EndIntro() { if (Current == Phase.Intro) Current = Phase.MainMenu; }

        public void StartAs(int country)
        {
            var s = Sim.State;
            if (country < 0 || !s.Countries[country].Alive) return;
            s.PlayerCountry = country;
            s.Countries[country].IsAI = false;
            s.Countries[country].AutoCover = false;   // the player decides; the toggle in the Army panel switches it on
            Map.PlayerCountry = country;
            Current = Phase.Playing;
            Speed = 0;
            var cap = s.Countries[country].CapitalRegion;
            if (cap >= 0) Cam.FocusOn(MapSpace.Center(Sim.Graph, s.Regions[cap].CityTile));
            AddLog(Loc.T("ui_play_as") + ": " + Loc.T(s.Countries[country].Tag));
            RearmStartHint();   // new game only (a load never calls StartAs)
        }

        // ---- start hint (batch item 5): shown while the human country has little supply on its border; persistent, not a toast that has to be seen in 8 seconds
        bool startHintPending;
        long startHintTick = -1; int startHintHubs0;
        /// <summary>The hint chip is up (the HUD draws it above the event log): under 30 % of the border tiles have supply, the player built no hub, did not dismiss it.</summary>
        public bool StartHintActive { get; private set; }
        public int StartHintSupplied { get; private set; }
        public int StartHintBorder { get; private set; }
        /// <summary>The own border stretch with the most tiles without supply (what the chip's button builds a hub for).</summary>
        public List<int> StartHintTiles { get; private set; }

        /// <summary>Checks the hint again from the next frame (new game; the autotest uses it after changing the supply on purpose).</summary>
        public void RearmStartHint()
        {
            startHintPending = true; StartHintActive = false; startHintTick = -1; StartHintTiles = null;
            startHintHubs0 = CountPlayerHubs();
        }

        public void DismissStartHint() { StartHintActive = false; startHintPending = false; }

        /// <summary>The player's hubs, finished or under construction.</summary>
        int CountPlayerHubs()
        {
            int n = 0; if (Sim == null || Sim.State.PlayerCountry < 0) return 0;
            foreach (var sp in Sim.State.SupplyPoints) if (sp.Owner == Sim.State.PlayerCountry) n++;
            return n;
        }

        /// <summary>Share of the border tiles with supply; false when the country has no border.</summary>
        bool BorderSupply(int pc, out int supplied, out int total, out List<int> worstTiles)
        {
            var border = new HashSet<int>(); worstTiles = null; int worstMissing = 0; supplied = 0;
            foreach (var st in BorderStretch.All(Sim, pc))
            {
                foreach (int t in st.Tiles) border.Add(t);
                int missing = st.Tiles.Count - StretchSupply.SuppliedCount(Sim, pc, st.Tiles);
                if (missing > worstMissing) { worstMissing = missing; worstTiles = st.Tiles; }
            }
            total = border.Count;
            if (total == 0) return false;
            supplied = StretchSupply.SuppliedCount(Sim, pc, new List<int>(border));
            return true;
        }

        /// <summary>Arms and keeps the hint: on until supply reaches 30 %, a hub is built (also one under construction), or the player dismisses it. Runs every frame, also while paused.</summary>
        void UpdateStartHint()
        {
            if (Sim == null || Current != Phase.Playing || (!startHintPending && !StartHintActive)) return;
            int pc = Sim.State.PlayerCountry; if (pc < 0) return;
            Sim.EnsureSupplyMap();   // a paused new game has not run its first day: the supply map is derived data, computed now
            if (!startHintPending && CountPlayerHubs() > startHintHubs0) { StartHintActive = false; return; }   // the player built a hub
            if (Sim.State.Tick == startHintTick) return;                                                       // once per game day
            startHintTick = Sim.State.Tick;
            int sup, total; List<int> worst;
            if (!StretchSupply.Known(Sim) || !BorderSupply(pc, out sup, out total, out worst)) return;
            bool little = sup * 100 < total * 30;
            if (startHintPending)
            {
                startHintPending = false;
                if (!little) return;
                StartHintActive = true;
                Hud.Toast(Loc.T("ui_start_hint_supply"), 8f, "warning");   // the toast once; the chip stays
            }
            StartHintSupplied = sup; StartHintBorder = total; StartHintTiles = worst;
            if (!little) StartHintActive = false;   // supply grew past 30 % (a hub finished, land conquered)
        }

        void Update()
        {
            if (Sim == null) return;
            bool overUi = Hud.PointerOverUi();
            if (Current == Phase.Intro) { Map.UpdateBorderZoom(); return; }   // the intro owns camera and input
            if (Current == Phase.CycleEnd) { Map.UpdateBorderZoom(); return; }   // the cycle pages own the screen: no clock, no map input
            if (Current == Phase.MainMenu) Hud.UpdateMapMenu(); else { Hud.LeaveMapMenu(false); Cam.Tick(overUi); }   // any way out of the menu drops its outlines   // the map menu holds the camera on the whole world (with a little parallax)
            Units.SetVisible(Cam.Cam.orthographicSize < 45f);

            if (Current != Phase.MainMenu) HandleInput(overUi);
            if (Current == Phase.Playing) RunClock();
            UpdateStartHint();
            if (Current == Phase.Playing) Map.RefreshSupplyOverlay(Sim.State.Tick, FirstSelectedUnit());
            Map.UpdateBorderZoom();
        }

        void HandleInput(bool overUi)
        {
            bool typing = Hud.Typing;   // a text field has the keyboard: no keyboard hotkeys (mouse input still works)
            if (!typing && GInput.Down(GKey.Escape))
            {
                if (Hud.ClosePanel()) { }   // Esc first closes the open side panel
                else if (Units.Selected.Count > 0 || SelectedTile >= 0) { Units.Selected.Clear(); Select(-1); Units.Sync(); }
                else Current = Phase.MainMenu;
            }
            if (Current == Phase.Playing && !typing)
            {
                if (GInput.Down(GKey.Space)) TogglePause();
                if (GInput.Down(GKey.D1)) Speed = 1; if (GInput.Down(GKey.D2)) Speed = 2; if (GInput.Down(GKey.D3)) Speed = 3;
                if (GInput.Down(GKey.D4)) Speed = 4; if (GInput.Down(GKey.D5)) Speed = 5;
                if (GInput.Down(GKey.Plus)) Speed = Mathf.Min(5, Speed + 1);
                if (GInput.Down(GKey.Minus)) Speed = Mathf.Max(0, Speed - 1);
                if (GInput.Down(GKey.F5)) SaveGame();
                if (GInput.Down(GKey.F9)) LoadGame();
            }
            if (GInput.RightClick && Hud.PickingBorder) { Hud.CancelBorderPick(); return; }   // right click leaves the border picking mode (it does not send divisions anywhere)
            HandleLeftMouse(overUi);
            if (overUi) return;

            if (GInput.RightClick && Current == Phase.Playing && Units.Selected.Count > 0)
            {
                Vector2 world = Cam.Cam.ScreenToWorldPoint(GInput.MousePosition);
                RightClickTile(MapSpace.TileAt(Sim.Graph, world));
            }
        }

        // ---- left mouse: click selects a tile, drag draws a selection rectangle (own divisions inside get selected, Shift adds)
        bool dragArmed;
        Vector2 dragStart;
        const float DragThresholdPx = 6f;
        /// <summary>True while a selection rectangle is being dragged (the HUD draws it from DragFrom/DragTo, screen pixels, origin bottom-left).</summary>
        public bool Dragging { get; private set; }
        public Vector2 DragFrom { get { return dragStart; } }
        public Vector2 DragTo { get; private set; }

        void HandleLeftMouse(bool overUi)
        {
            Vector2 mouse = GInput.MousePosition;
            if (GInput.LeftClick && !overUi)
            {
                dragArmed = true; dragStart = mouse; Dragging = false;
                if (Hud.PickingBorder) Hud.BorderPickPress(MapSpace.TileAt(Sim.Graph, Cam.Cam.ScreenToWorldPoint(mouse)));   // picking a border: no selection rectangle, the press starts a (possible) drag along the border
            }
            if (!dragArmed) return;
            DragTo = mouse;
            if (!Dragging && GInput.LeftHeld && Current == Phase.Playing && !Hud.PickingBorder && (mouse - dragStart).sqrMagnitude > DragThresholdPx * DragThresholdPx) Dragging = true;
            if (GInput.LeftHeld && !GInput.LeftReleased) return;
            // released
            bool shift = GInput.Held(GKey.Shift);
            if (Dragging)
            {
                Vector2 a = Cam.Cam.ScreenToWorldPoint(dragStart), b = Cam.Cam.ScreenToWorldPoint(mouse);
                BoxSelect(Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y)), shift);
            }
            else
            {
                int tile = MapSpace.TileAt(Sim.Graph, Cam.Cam.ScreenToWorldPoint(mouse));
                if (Hud.PickingBorder) Hud.BorderPickRelease(tile, (mouse - dragStart).sqrMagnitude > DragThresholdPx * DragThresholdPx, shift);
                else ClickTile(tile, shift);
            }
            dragArmed = false; Dragging = false;
        }

        UnitState FirstSelectedUnit()
        {
            UnitState best = null;
            foreach (int id in Units.Selected) { UnitState u; if (Sim.Cache.UnitById.TryGetValue(id, out u) && (best == null || u.Id < best.Id)) best = u; }
            return best;
        }

        /// <summary>Selects the player's divisions standing inside a world-space rectangle (their tile centre counts). Shift (additive) keeps the old selection. Also used by the autotest runner.</summary>
        public int BoxSelect(Rect world, bool additive)
        {
            if (Current != Phase.Playing) return 0;
            int me = Sim.State.PlayerCountry;
            if (!additive) Units.Selected.Clear();
            int n = 0;
            world = Rect.MinMaxRect(world.xMin - 0.4f, world.yMin - 0.4f, world.xMax + 0.4f, world.yMax + 0.4f);   // counters stand a little off the tile centre
            foreach (var u in Sim.State.Units)
                if (u.Owner == me && world.Contains(MapSpace.Center(Sim.Graph, u.Tile))) { Units.Selected.Add(u.Id); n++; }
            Units.Sync();
            return n;
        }

        /// <summary>Pause button / Space: pause, or resume at the speed it had.</summary>
        public void TogglePause() { if (Speed == 0) Speed = lastSpeed; else { lastSpeed = Speed; Speed = 0; } }

        /// <summary>Left click on a tile (-1 = open sea): select it and, while playing, select the player's units there. Also used by the autotest runner.</summary>
        public void ClickTile(int tile, bool additive)
        {
            Select(tile);
            if (Current != Phase.Playing) return;
            if (!additive) Units.Selected.Clear();
            if (tile >= 0) foreach (var u in Sim.Cache.UnitsAt(tile)) if (u.Owner == Sim.State.PlayerCountry) Units.Selected.Add(u.Id);
            Units.Sync();
        }

        /// <summary>Right click: send the selected units to the tile.</summary>
        public void RightClickTile(int tile)
        {
            if (tile >= 0) Issue(new MoveUnitsCommand { CountryIndex = Sim.State.PlayerCountry, UnitIds = new List<int>(Units.Selected), TargetTile = tile });
            Units.Sync();
        }

        public void Select(int tile)
        {
            SelectedTile = tile;
            SelectedRegion = tile >= 0 ? Sim.State.Tiles[tile].Region : -1;
            Map.ShowSelection(SelectedRegion, tile);
        }

        void RunClock()
        {
            if (Speed <= 0) return;
            int ticks = 0;
            float spd = SecondsPerDay[Speed];
            if (spd <= 0f) ticks = 10; // max speed: 10 days per frame
            else
            {
                dayFrac += Time.unscaledDeltaTime / spd;   // the accumulator counts days, not seconds: a speed change keeps the part of the day already gone
                while (dayFrac >= 1f && ticks < 10) { dayFrac -= 1f; ticks++; }
            }
            if (ticks > TickLimit) { ticks = TickLimit; if (dayFrac > 0.999f) dayFrac = 0.999f; }   // the autotest stops on an exact day: the clock waits at the end of it
            if (ticks <= 0) return;
            if (dayFrac > 1f) dayFrac = 0f;

            for (int i = 0; i < ticks; i++)
            {
                Sim.Tick();
                eventsDone = 0;   // Tick cleared the list
                ConsumeEvents();
                if (Player != null && !Player.Alive) { Speed = 0; break; }
            }
            if (mapDirty || Map.Mode == MapMode.Supply) Map.Recolor();
            if (mapDirty) { Map.RebuildBorders(true); Map.RebuildCities(); mapDirty = false; }   // borders: 20k polylines, only when something changed hands (changed chains draw themselves as ink strokes)
            Units.Sync();
        }

        void ConsumeEvents()
        {
            int me = Sim.State.PlayerCountry;
            for (int ei = eventsDone; ei < Sim.Events.Count; ei++)
            {
                var e = Sim.Events[ei];
                switch (e.Type)
                {
                    case SimEventType.TileControllerChanged: mapDirty = true; break;
                    case SimEventType.RegionOwnerChanged:
                        mapDirty = true;
                        if (e.Country >= 0) AddLog(string.Format(Loc.T("ui_region_changed"), e.Text, Loc.T(Sim.State.Countries[e.Country].Tag)), "region");
                        break;
                    case SimEventType.WarDeclared:
                        AddLog(Loc.T(Sim.State.Countries[e.Country].Tag) + " → " + Loc.T(Sim.State.Countries[e.Other].Tag) + ": " + Loc.T("ui_declare_war"), "war");
                        if (e.Other == me || e.Country == me) Speed = 0; // HoI4-style auto-pause on war
                        break;
                    case SimEventType.PeaceMade:
                        if (e.Country >= 0 && e.Other >= 0) AddLog(Loc.T(Sim.State.Countries[e.Country].Tag) + " ↔ " + Loc.T(Sim.State.Countries[e.Other].Tag) + ": " + Loc.T(e.Text == "deal" ? "ui_peace_deal_made" : "ui_peace_made"), "peace");
                        break;
                    case SimEventType.CountryDefeated: AddLog(Loc.T(e.Text) + ": " + Loc.T("ui_capitulated"), "warning"); mapDirty = true; break;
                    case SimEventType.TechResearched: if (e.Country == me) AddLog(Loc.T("ui_research") + ": " + Loc.T(e.Text), "research"); break;
                    case SimEventType.FocusCompleted: if (e.Country == me) AddLog(Loc.T("ui_focus") + ": " + Loc.T(e.Text), "government"); break;
                    case SimEventType.SupplyPointBuilt:
                        mapDirty = true;
                        if (e.Country == me) AddLog(Loc.T("ui_supply_point_built") + ": " + RegionIdOfTile(e.Other), "supply_point");
                        break;
                    case SimEventType.SupplyPointDestroyed:
                        mapDirty = true;
                        if (e.Country == me) AddLog(Loc.T("ui_supply_point_" + e.Text) + ": " + RegionIdOfTile(e.Other), "warning");
                        break;
                    case SimEventType.SupplyPointCaptured:   // a finished hub changed hands with its tile: Text = "captured|returned|annexed:<old holder>"
                    {
                        mapDirty = true;
                        int sep = e.Text != null ? e.Text.IndexOf(':') : -1, from = -1;
                        string how = sep > 0 ? e.Text.Substring(0, sep) : e.Text;
                        if (sep > 0) int.TryParse(e.Text.Substring(sep + 1), out from);
                        if (e.Country == me) AddLog(Loc.T(how == "returned" ? "ui_hub_returned" : (how == "annexed" ? "ui_hub_annexed" : "ui_hub_captured")) + ": " + RegionIdOfTile(e.Other), "supply_point");
                        else if (from == me) AddLog(Loc.T("ui_hub_lost") + ": " + RegionIdOfTile(e.Other), "warning");
                        break;
                    }
                    case SimEventType.Message:   // "enclave:<loser>" = a cut-off pocket collapsed (EnclaveSystem); Country = the side that took it, Other = a tile of it
                        if (e.Text != null && e.Text.StartsWith("retreat:"))   // RetreatSystem: Country = the division's owner; only our own divisions are logged
                        {
                            if (e.Country != me) break;
                            if (e.Text.StartsWith("retreat:auto") || e.Text.StartsWith("retreat:manual")) AddLog(Loc.T("ui_retreat_started"), "retreat");
                            else if (e.Text == "retreat:done") AddLog(Loc.T("ui_retreat_done"), "retreat");
                            else if (e.Text == "retreat:abort") AddLog(Loc.T("ui_retreat_abort"), "warning");
                            break;
                        }
                        if (e.Text != null && e.Text.StartsWith("reserve:"))   // CommandLimit (Commanders.EnforceLimit): "reserve:<group>:<n>", Country = the owner
                        {
                            if (e.Country != me) break;
                            var rp = e.Text.Split(':'); int moved; var cg = DeleteGroupCommand.FindGroup(Sim.State.Countries[me], e.Other); var cm = cg != null ? Commanders.OfArmy(Sim.State.Countries[me], e.Other) : null;
                            if (rp.Length == 3 && int.TryParse(rp[2], out moved))
                            {
                                AddLog(string.Format(Loc.T("ui_reserve_log"), moved, cm != null ? Commanders.DivisionLimit(Sim, cm) : 0), "warning");
                                Hud.Toast(string.Format(Loc.T("ui_reserve_moved"), moved), 5f, "warning");
                            }
                            break;
                        }
                        if (e.Text != null && e.Text.StartsWith("cycle:end:"))   // Cycles.EndCycle: the Great Coming
                        {
                            AddLog(Loc.T("ui_cycle_great_coming"), "warning");
                            BeginCycleEnd();
                            break;
                        }
                        if (e.Text != null && e.Text.StartsWith("legacy:")) break;   // a card taken (the cycle pages show it)
                        if (e.Text == "oaths_end") { if (e.Country == me || e.Other == me) AddLog(string.Format(Loc.T("ui_oaths_end"), Loc.T(Sim.State.Countries[e.Country == me ? e.Other : e.Country].Tag)), "alliance"); break; }
                        if (e.Text != null && e.Text.StartsWith("tension:"))   // TensionSystem: "tension:up:50" / "tension:down:50"
                        {
                            var tp = e.Text.Split(':');
                            if (tp.Length == 3) AddLog(string.Format(Loc.T(tp[1] == "up" ? "ui_tension_up" : "ui_tension_down"), tp[2]), "warning");
                            break;
                        }
                        if (e.Text != null && e.Text.StartsWith("enclave:"))
                        {
                            mapDirty = true;
                            int loser; if (int.TryParse(e.Text.Substring(8), out loser) && (loser == me || e.Country == me)) AddLog(Loc.T("ui_enclave_collapsed") + ": " + RegionIdOfTile(e.Other), "warning");
                        }
                        break;
                    case SimEventType.BuildingCompleted: if (e.Country == me) AddLog(Loc.T("ui_built") + ": " + Loc.T(e.Text), "build"); break;
                    case SimEventType.EraAdvanced: if (e.Country == me) AddLog(Loc.T("ui_era") + ": " + Loc.T(e.Text), "experience"); break;
                }
            }
            eventsDone = Sim.Events.Count;
        }

        /// <summary>Redraws everything that depends on tile control and hubs now (autotest debug steps change the state without a tick).</summary>
        public void RefreshMapNow(bool animate = false) { ConsumeEvents(); Map.Recolor(); Map.RebuildBorders(animate); Map.RebuildCities(); mapDirty = false; Units.Sync(); }

        string RegionIdOfTile(int tile)
        {
            int r = tile >= 0 && tile < Sim.State.Tiles.Length ? Sim.State.Tiles[tile].Region : -1;
            return r >= 0 ? Sim.State.Regions[r].Id : "#" + tile;
        }

        long logTick = -1; readonly HashSet<string> logThisTick = new HashSet<string>();

        public void AddLog(string line, string icon = null)
        {
            // an identical line produced in the same tick is one line ("Order: no supply at for_13" came twice for one order)
            long tick = Sim != null ? Sim.State.Tick : 0;
            if (tick != logTick) { logTick = tick; logThisTick.Clear(); }
            if (!logThisTick.Add(line)) return;
            Log.Add(Sim.State.Date + "  " + line); LogIcons.Add(icon);
            if (Log.Count > 60) { Log.RemoveAt(0); LogIcons.RemoveAt(0); }
        }

        /// <summary>UI -> simulation. Single player executes immediately; in multiplayer this becomes "send to host".</summary>
        public bool Issue(ICommand cmd)
        {
            string err = Sim.ExecuteNow(cmd);
            LastCommandError = err;
            if (err != null)
            {
                Hud.Toast(Loc.T("err_" + err), 3f, "warning");
                if (err == "no_access" || err.StartsWith("advance_")) AddLog(Loc.T("err_" + err), "warning");   // a closed border or a refused advance is worth a line in the log, not just a toast
                return false;
            }
            mapDirty = true;
            ConsumeEvents();   // events of a command run between ticks (the clock paused) go to the log now: the next Tick would clear them unseen
            if (cmd is FormAllianceCommand) Hud.Toast(Loc.T("ui_alliance_formed"), 3f, "alliance");
            if (cmd is PeaceDealCommand || cmd is ProposePeaceCommand) { Map.Recolor(); Map.RebuildBorders(true); Map.RebuildCities(); mapDirty = false; }   // land changed hands while the clock may be paused: redraw now
            if (cmd is BuildSupplyPointCommand || cmd is RemoveSupplyPointCommand) Map.RebuildCities();   // markers update at once, also while paused
            var mv = cmd as MoveUnitsCommand;
            if (mv != null) WarnUnsuppliedOrder(mv);
            return true;
        }

        /// <summary>A manual move order whose destination has no supply is not blocked, but the player is told what it costs and the tile is marked (OrderSupply).</summary>
        void WarnUnsuppliedOrder(MoveUnitsCommand mv)
        {
            if (mv.CountryIndex != Sim.State.PlayerCountry) return;
            var ends = OrderSupply.UnsuppliedEnds(Sim, mv.CountryIndex, mv.UnitIds);
            if (ends.Count == 0) return;
            string text = string.Format(Loc.T("ui_order_no_supply"), OrderSupply.OrgLossPerDay(Sim));
            Hud.Toast(text, 5f, "warning");
            AddLog(string.Format(Loc.T("ui_order_no_supply_log"), RegionIdOfTile(ends[0]) + (ends.Count > 1 ? " +" + (ends.Count - 1) : "")), "warning");   // short: the log line is cut at about 40 characters, the toast has the full sentence
            Map.ShowOrderWarning(ends);
        }

        public void SaveGame()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SavePath));
            SaveSystem.Save(Sim.State, SavePath);
            Hud.Toast(Loc.T("ui_saved"));
        }

        public void LoadGame()
        {
            if (!File.Exists(SavePath)) { Hud.Toast(Loc.T("ui_no_save")); return; }
            var state = SaveSystem.Load(SavePath);
            AttachSimulation(new Simulation(Db, state));
            Current = state.PlayerCountry >= 0 ? Phase.Playing : Phase.PickCountry;
            Speed = 0;
            if (state.CycleOver) { Current = Phase.CycleEnd; Hud.ShowCycleSummaryNow(); }   // saved while the legacy cards waited
            startHintPending = false; StartHintActive = false;   // the hint is for a new game, never for a loaded save
            Hud.Toast(Loc.T("ui_loaded"));
        }

        // ---- cycles (week 2 batch, items 4 and 7)
        /// <summary>The Great Coming: the clock stops, the cycle pages take the screen (erase, summary, cards).</summary>
        void BeginCycleEnd()
        {
            Speed = 0;
            Current = Phase.CycleEnd;
            Units.Sync();
            Hud.BeginCycleEnd();
        }

        /// <summary>Every card offer is answered: the world is rebuilt from the scenario (Cycles.Rebuild) and the blank page turns away.</summary>
        public void StartNextCycle()
        {
            if (Sim == null || !Cycles.ReadyToReset(Sim.State)) return;
            var next = Cycles.Rebuild(Db, Scenario, MapData, Sim.State);
            AttachSimulation(next);
            Current = Phase.CycleEnd;
            Speed = 0;
            Hud.BeginPageTurn();
        }

        /// <summary>The page has turned: play on in the new cycle with the same country (no country pick).</summary>
        public void EnterNewCycle()
        {
            var s = Sim.State;
            Current = s.PlayerCountry >= 0 ? Phase.Playing : Phase.PickCountry;
            Speed = 0;
            Map.PlayerCountry = s.PlayerCountry;
            if (Player != null && Player.CapitalRegion >= 0) Cam.FocusOn(MapSpace.Center(Sim.Graph, s.Regions[Player.CapitalRegion].CityTile));
            AddLog(string.Format(Loc.T("ui_cycle_started"), s.CycleNumber), "experience");
        }

        public void SetLanguage(string lang)
        {
            Language = lang;
            Loc.Set(DataLoader.LoadLocalization(DataRoot, lang), lang);
        }

        public void SetMapMode(MapMode m) { Map.SwitchMode(m); }   // erase and redraw (Docs/UI_STYLE.md section 10); instant when map animations are off
    }
}
